using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace Chuvadi.Internal.OfficeArt;

/// <summary>MSOBLIPTYPE (MS-ODRAW 2.4.1).</summary>
internal enum OfficeArtBlipType : byte
{
    Error = 0x00,
    Unknown = 0x01,
    Emf = 0x02,
    Wmf = 0x03,
    Pict = 0x04,
    Jpeg = 0x05,
    Png = 0x06,
    Dib = 0x07,
    Tiff = 0x11,
    CmykJpeg = 0x12,
}

/// <summary>
/// One BLIP record (MS-ODRAW 2.2.23 to 2.2.30): EMF, WMF, PICT (with an OfficeArtMetafileHeader), or JPEG, PNG, DIB,
/// TIFF. Values and data are exactly as stored; <see cref="GetPictureBytes"/> inflates compressed metafiles.
/// </summary>
internal sealed class OfficeArtBlip
{
    internal OfficeArtBlip() { }

    public ushort RecType { get; internal init; }
    public ushort RecInstance { get; internal init; }

    /// <summary>The picture kind, from the record type (JPEG in CMYK is <see cref="OfficeArtBlipType.CmykJpeg"/>).</summary>
    public OfficeArtBlipType Kind { get; internal init; }

    public byte[] Uid1 { get; internal init; } = Array.Empty<byte>();

    /// <summary>The second UID (MD4 of the uncompressed data) when the record has two; empty otherwise.</summary>
    public byte[] Uid2 { get; internal init; } = Array.Empty<byte>();

    /// <summary>Raster BLIPs only: the application tag (0xFF for external files).</summary>
    public byte Tag { get; internal init; }

    public bool IsMetafile => Kind is OfficeArtBlipType.Emf or OfficeArtBlipType.Wmf or OfficeArtBlipType.Pict;

    // OfficeArtMetafileHeader (2.2.31), metafiles only.
    public uint MetafileSize { get; internal init; }
    public int BoundsLeft { get; internal init; }
    public int BoundsTop { get; internal init; }
    public int BoundsRight { get; internal init; }
    public int BoundsBottom { get; internal init; }
    /// <summary>The metafile's size in EMUs (ptSize).</summary>
    public int SizeXEmu { get; internal init; }
    public int SizeYEmu { get; internal init; }
    public uint CompressedSize { get; internal init; }
    /// <summary>0x00 DEFLATE (RFC 1950 zlib), 0xFE none.</summary>
    public byte Compression { get; internal init; }
    public byte Filter { get; internal init; }

    public bool IsCompressed => IsMetafile && Compression == 0x00;

    /// <summary>BLIPFileData exactly as stored (compressed for a compressed metafile).</summary>
    public ReadOnlyMemory<byte> StoredData { get; internal init; }

    /// <summary>The whole record's length, header included.</summary>
    public int RecordLength { get; internal init; }

    /// <summary>The offset of the record in the data it was read from.</summary>
    public long Offset { get; internal init; }

    /// <summary>"image/png", "image/jpeg", "image/emf", "image/wmf", "image/x-pict", "image/bmp" (for a DIB) or "image/tiff".</summary>
    public string ContentType => Kind switch
    {
        OfficeArtBlipType.Emf => "image/emf",
        OfficeArtBlipType.Wmf => "image/wmf",
        OfficeArtBlipType.Pict => "image/x-pict",
        OfficeArtBlipType.Jpeg or OfficeArtBlipType.CmykJpeg => "image/jpeg",
        OfficeArtBlipType.Png => "image/png",
        OfficeArtBlipType.Dib => "image/bmp",
        OfficeArtBlipType.Tiff => "image/tiff",
        _ => "application/octet-stream",
    };

    /// <summary>
    /// The picture's bytes: a compressed metafile inflated (checked against <see cref="MetafileSize"/> and the limit);
    /// anything else, the stored bytes. A DIB comes back as stored (no BMP file header): see <see cref="CreateBmpFile"/>.
    /// </summary>
    public byte[] GetPictureBytes(OfficeArtLimits? limits = null, CancellationToken cancellationToken = default)
    {
        limits ??= new OfficeArtLimits();
        limits.Validate();
        if (!IsCompressed) return StoredData.ToArray();
        if (limits.MaxDecompressedBytes is long max && MetafileSize > max)
            throw new OfficeArtLimitExceededException(OfficeArtLimit.DecompressedBytes, max, MetafileSize, Offset);
        if (MetafileSize > Array.MaxLength)
            throw new OfficeArtLimitExceededException(OfficeArtLimit.DecompressedBytes, Array.MaxLength, MetafileSize, Offset);
        // The buffer grows with the output, so a header that claims a large size costs nothing until the data delivers it.
        var output = new byte[Math.Min(MetafileSize, 1u << 20)];
        int total = 0;
        try
        {
            using var src = new ReadOnlyMemoryStream(StoredData);
            using var z = new ZLibStream(src, CompressionMode.Decompress);
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (total == MetafileSize)
                {
                    // Anything more is a size mismatch.
                    Span<byte> one = stackalloc byte[1];
                    if (z.Read(one) != 0)
                        throw new OfficeArtFormatException(OfficeArtError.InvalidCompression, "The metafile inflates to more than its header's " + MetafileSize + " bytes.", Offset);
                    break;
                }
                if (total == output.Length)
                    Array.Resize(ref output, (int)Math.Min(MetafileSize, (long)output.Length * 2));
                int n = z.Read(output, total, Math.Min(81_920, output.Length - total));
                if (n == 0) break;
                total += n;
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            // zlib reports some damage as InvalidDataException and some as ZLibException (an IOException); the input is in memory.
            throw new OfficeArtFormatException(OfficeArtError.InvalidCompression, "The metafile's DEFLATE data is damaged.", Offset, ex);
        }
        if (total != MetafileSize)
            throw new OfficeArtFormatException(OfficeArtError.InvalidCompression, "The metafile inflates to " + total + " bytes, not its header's " + MetafileSize + ".", Offset);
        return output;
    }

    /// <summary>
    /// A BMP file for DIB data: the 14-byte BITMAPFILEHEADER and then <paramref name="dib"/> unchanged. The pixel offset
    /// comes from the info header (BITMAPCOREHEADER or BITMAPINFOHEADER and later), its colour table and bit-field masks.
    /// Throws <see cref="OfficeArtFormatException"/> when the header does not fit the data.
    /// </summary>
    public static byte[] CreateBmpFile(ReadOnlySpan<byte> dib)
    {
        if (dib.Length < 12) throw new OfficeArtFormatException(OfficeArtError.Truncated, "The DIB is shorter than its header.", 0);
        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(dib);
        long colours;
        long paletteEntry;
        if (headerSize == 12)
        {
            ushort bits = BinaryPrimitives.ReadUInt16LittleEndian(dib.Slice(10));
            colours = bits <= 8 ? 1L << bits : 0;
            paletteEntry = 3;
        }
        else if (headerSize >= 40 && headerSize <= dib.Length)
        {
            ushort bits = BinaryPrimitives.ReadUInt16LittleEndian(dib.Slice(14));
            uint compression = BinaryPrimitives.ReadUInt32LittleEndian(dib.Slice(16));
            uint used = BinaryPrimitives.ReadUInt32LittleEndian(dib.Slice(32));
            colours = used != 0 ? used : bits <= 8 ? 1L << bits : 0;
            paletteEntry = 4;
            // BI_BITFIELDS (3) and BI_ALPHABITFIELDS (6) with a 40-byte header keep their masks after it.
            if (headerSize == 40 && compression == 3) headerSize += 12;
            else if (headerSize == 40 && compression == 6) headerSize += 16;
        }
        else
        {
            throw new OfficeArtFormatException(OfficeArtError.InvalidRecord, "The DIB header size " + headerSize + " is not valid.", 0);
        }
        long pixelOffset = 14 + headerSize + colours * paletteEntry;
        if (pixelOffset - 14 > dib.Length)
            throw new OfficeArtFormatException(OfficeArtError.Truncated, "The DIB's colour table runs past its data.", 0);
        var bmp = new byte[14 + dib.Length];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(2), (uint)bmp.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(10), (uint)pixelOffset);
        dib.CopyTo(bmp.AsSpan(14));
        return bmp;
    }

    private sealed class ReadOnlyMemoryStream : Stream
    {
        private readonly ReadOnlyMemory<byte> _m;
        private int _pos;
        public ReadOnlyMemoryStream(ReadOnlyMemory<byte> m) => _m = m;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _m.Length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            int n = Math.Min(buffer.Length, _m.Length - _pos);
            _m.Span.Slice(_pos, n).CopyTo(buffer);
            _pos += n;
            return n;
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

/// <summary>One block of a delay stream: a BLIP or an FBSE, and where it starts.</summary>
internal sealed record OfficeArtDelayBlock(long Offset, OfficeArtBlip? Blip, OfficeArtFbse? Fbse);

/// <summary>One File BLIP Store Entry, OfficeArtFBSE (MS-ODRAW 2.2.32). Values as stored.</summary>
internal sealed class OfficeArtFbse
{
    internal OfficeArtFbse() { }

    /// <summary>The 1-based BLIP index that shapes use (pib), in container order.</summary>
    public int Index { get; internal init; }
    public OfficeArtBlipType RecInstanceType { get; internal init; }
    public OfficeArtBlipType BlipTypeWin32 { get; internal init; }
    public OfficeArtBlipType BlipTypeMacOS { get; internal init; }
    public byte[] Uid { get; internal init; } = Array.Empty<byte>();
    public ushort Tag { get; internal init; }

    /// <summary>The BLIP's size in bytes (its whole record) in the delay stream, or embedded here.</summary>
    public uint Size { get; internal init; }

    /// <summary>References from shapes; 0 means the entry is empty (deleted) and has no BLIP.</summary>
    public uint RefCount { get; internal init; }

    /// <summary>
    /// The BLIP's offset in the delay stream (.doc: the WordDocument stream; .xls: the Workbook stream's delay data;
    /// .ppt: Pictures), or 0xFFFFFFFF when there is none. Read it with <see cref="OfficeArtBlipReader.ReadBlip"/>.
    /// </summary>
    public uint DelayOffset { get; internal init; }

    public string Name { get; internal init; } = "";

    /// <summary>The BLIP when it is embedded in this record (then <see cref="DelayOffset"/> does not apply).</summary>
    public OfficeArtBlip? EmbeddedBlip { get; internal init; }

    public long Offset { get; internal init; }
}

/// <summary>
/// Reads OfficeArt BLIPs from bytes in place (MS-ODRAW 2.2.20 to 2.2.32): the BStore container (FBSE records with
/// embedded BLIPs), a delay stream's BLIP at an offset, or a whole delay stream (.ppt Pictures). Shared by
/// Docs.Legacy (.doc) and Slides.Legacy (.ppt); Sheets.Legacy (.xls) may use it too.
///
/// <para>Every record length is checked against its data, every recType, recVer and recInstance against MS-ODRAW, and
/// the caller's <see cref="OfficeArtLimits"/>. Errors: <see cref="OfficeArtFormatException"/> (reason and offset),
/// <see cref="OfficeArtLimitExceededException"/>, <see cref="OperationCanceledException"/>. Nothing else escapes.</para>
/// </summary>
internal static class OfficeArtBlipReader
{
    public const ushort RecTypeBStoreContainer = 0xF001;
    public const ushort RecTypeFbse = 0xF007;

    /// <summary>Reads the OfficeArtBStoreContainer (0xF001) record at <paramref name="offset"/>.</summary>
    public static IReadOnlyList<OfficeArtFbse> ReadBStoreContainer(ReadOnlyMemory<byte> data, int offset = 0,
        OfficeArtLimits? limits = null, CancellationToken cancellationToken = default)
    {
        limits ??= new OfficeArtLimits();
        limits.Validate();
        var span = data.Span;
        Header(span, offset, out int ver, out int inst, out ushort type, out uint len);
        if (type != RecTypeBStoreContainer || ver != 0xF)
            throw Invalid("Not an OfficeArtBStoreContainer (recType 0x" + type.ToString("X4") + ", recVer " + ver + ").", offset);
        if (len > span.Length - offset - 8)
            throw new OfficeArtFormatException(OfficeArtError.Truncated, "The BStore container runs past its data.", offset);
        if (limits.MaxEntries is int me && inst > me)
            throw new OfficeArtLimitExceededException(OfficeArtLimit.Entries, me, inst, offset);
        var list = new List<OfficeArtFbse>(Math.Min(inst, 1024));
        int pos = offset + 8;
        int end = pos + (int)len;
        while (pos < end)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (limits.MaxEntries is int m && list.Count >= m)
                throw new OfficeArtLimitExceededException(OfficeArtLimit.Entries, m, list.Count + 1, pos);
            list.Add(ReadFbse(data, pos, end, list.Count + 1, limits, out int consumed));
            pos += consumed;
        }
        return list;
    }

    /// <summary>Reads one BLIP record at <paramref name="offset"/> (an FBSE's <see cref="OfficeArtFbse.DelayOffset"/> in the delay stream).</summary>
    public static OfficeArtBlip ReadBlip(ReadOnlyMemory<byte> data, long offset, OfficeArtLimits? limits = null)
    {
        limits ??= new OfficeArtLimits();
        limits.Validate();
        if (offset < 0 || offset > data.Length - 8)
            throw new OfficeArtFormatException(OfficeArtError.Truncated, "The BLIP offset is past the end of its stream.", offset);
        return ReadBlipAt(data, (int)offset, data.Length, limits);
    }

    /// <summary>
    /// Reads every block of a delay stream with no header of its own (OfficeArtBStoreDelay, 2.2.21: .ppt's Pictures
    /// stream): BLIP records (and any FBSE records) one after another. Reading stops, as MS-ODRAW says, at the first
    /// record whose type is neither 0xF007 nor 0xF018 to 0xF117; <paramref name="trailingOffset"/> gives where.
    /// </summary>
    public static IReadOnlyList<OfficeArtDelayBlock> ReadBStoreDelay(ReadOnlyMemory<byte> data, out int trailingOffset,
        OfficeArtLimits? limits = null, CancellationToken cancellationToken = default)
    {
        limits ??= new OfficeArtLimits();
        limits.Validate();
        var span = data.Span;
        var list = new List<OfficeArtDelayBlock>();
        int pos = 0;
        while (pos + 8 <= span.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ushort type = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(pos + 2));
            if (type != RecTypeFbse && (type < 0xF018 || type > 0xF117)) break;
            if (limits.MaxEntries is int m && list.Count >= m)
                throw new OfficeArtLimitExceededException(OfficeArtLimit.Entries, m, list.Count + 1, pos);
            if (type == RecTypeFbse)
            {
                list.Add(new OfficeArtDelayBlock(pos, null, ReadFbse(data, pos, span.Length, list.Count + 1, limits, out int c)));
                pos += c;
            }
            else
            {
                var blip = ReadBlipAt(data, pos, span.Length, limits);
                list.Add(new OfficeArtDelayBlock(pos, blip, null));
                pos += blip.RecordLength;
            }
        }
        trailingOffset = pos;
        return list;
    }

    private static OfficeArtFbse ReadFbse(ReadOnlyMemory<byte> data, int pos, int end, int index, OfficeArtLimits limits, out int consumed)
    {
        var span = data.Span;
        if (end - pos < 8) throw new OfficeArtFormatException(OfficeArtError.Truncated, "A record header is cut off.", pos);
        Header(span, pos, out int ver, out int inst, out ushort type, out uint len);
        if (type != RecTypeFbse) throw Invalid("Expected an OfficeArtFBSE (0xF007), found 0x" + type.ToString("X4") + ".", pos);
        if (ver != 0x2) throw Invalid("OfficeArtFBSE recVer is " + ver + ", not 2.", pos);
        if (len > end - pos - 8) throw new OfficeArtFormatException(OfficeArtError.Truncated, "An FBSE runs past its container.", pos);
        if (len < 36) throw Invalid("An FBSE is shorter than its 36 fixed bytes.", pos);
        var r = span.Slice(pos + 8, (int)len);
        int cbName = r[33];
        if ((cbName & 1) != 0 || cbName > 0xFE || 36 + cbName > len)
            throw Invalid("The FBSE name length " + cbName + " does not fit.", pos);
        string name = "";
        if (cbName > 0)
        {
            name = Encoding.Unicode.GetString(r.Slice(36, cbName));
            int nul = name.IndexOf('\0');
            if (nul >= 0) name = name.Substring(0, nul);
        }
        OfficeArtBlip? embedded = null;
        int blipStart = 36 + cbName;
        if (len > blipStart)
        {
            embedded = ReadBlipAt(data, pos + 8 + blipStart, pos + 8 + (int)len, limits);
            if (embedded.RecordLength != len - blipStart)
                throw Invalid("The FBSE's embedded BLIP does not fill the record.", pos);
        }
        consumed = 8 + (int)len;
        return new OfficeArtFbse
        {
            Index = index,
            RecInstanceType = (OfficeArtBlipType)inst,
            BlipTypeWin32 = (OfficeArtBlipType)r[0],
            BlipTypeMacOS = (OfficeArtBlipType)r[1],
            Uid = r.Slice(2, 16).ToArray(),
            Tag = BinaryPrimitives.ReadUInt16LittleEndian(r.Slice(18)),
            Size = BinaryPrimitives.ReadUInt32LittleEndian(r.Slice(20)),
            RefCount = BinaryPrimitives.ReadUInt32LittleEndian(r.Slice(24)),
            DelayOffset = BinaryPrimitives.ReadUInt32LittleEndian(r.Slice(28)),
            Name = name,
            EmbeddedBlip = embedded,
            Offset = pos,
        };
    }

    private static OfficeArtBlip ReadBlipAt(ReadOnlyMemory<byte> data, int pos, int end, OfficeArtLimits limits)
    {
        var span = data.Span;
        if (end - pos < 8) throw new OfficeArtFormatException(OfficeArtError.Truncated, "A BLIP header is cut off.", pos);
        Header(span, pos, out int ver, out int inst, out ushort type, out uint len);
        if (ver != 0) throw Invalid("BLIP recVer is " + ver + ", not 0.", pos);
        if (limits.MaxBlipBytes is long mb && len > mb)
            throw new OfficeArtLimitExceededException(OfficeArtLimit.BlipBytes, mb, len, pos);
        if (len > end - pos - 8) throw new OfficeArtFormatException(OfficeArtError.Truncated, "A BLIP runs past its data.", pos);

        OfficeArtBlipType kind;
        bool metafile;
        int oneUid;
        switch (type)
        {
            case 0xF01A: kind = OfficeArtBlipType.Emf; metafile = true; oneUid = 0x3D4; break;
            case 0xF01B: kind = OfficeArtBlipType.Wmf; metafile = true; oneUid = 0x216; break;
            case 0xF01C: kind = OfficeArtBlipType.Pict; metafile = true; oneUid = 0x542; break;
            case 0xF01D:
                metafile = false;
                if (inst is 0x46A or 0x46B) { kind = OfficeArtBlipType.Jpeg; oneUid = 0x46A; }
                else if (inst is 0x6E2 or 0x6E3) { kind = OfficeArtBlipType.CmykJpeg; oneUid = 0x6E2; }
                else throw Invalid("JPEG BLIP recInstance 0x" + inst.ToString("X") + " is not valid.", pos);
                break;
            case 0xF01E: kind = OfficeArtBlipType.Png; metafile = false; oneUid = 0x6E0; break;
            case 0xF01F: kind = OfficeArtBlipType.Dib; metafile = false; oneUid = 0x7A8; break;
            case 0xF029: kind = OfficeArtBlipType.Tiff; metafile = false; oneUid = 0x6E4; break;
            default: throw Invalid("BLIP recType 0x" + type.ToString("X4") + " is not a known picture type.", pos);
        }
        if (inst != oneUid && inst != oneUid + 1)
            throw Invalid("BLIP recInstance 0x" + inst.ToString("X") + " is not valid for recType 0x" + type.ToString("X4") + ".", pos);
        bool twoUids = inst == oneUid + 1;
        int fixedLen = (twoUids ? 32 : 16) + (metafile ? 34 : 1);
        if (len < fixedLen) throw Invalid("A BLIP is shorter than its fixed fields.", pos);
        var r = span.Slice(pos + 8, (int)len);
        int p = 0;
        var uid1 = r.Slice(0, 16).ToArray(); p = 16;
        byte[] uid2 = Array.Empty<byte>();
        if (twoUids) { uid2 = r.Slice(16, 16).ToArray(); p = 32; }
        if (metafile)
        {
            var m = r.Slice(p, 34);
            return new OfficeArtBlip
            {
                RecType = type, RecInstance = (ushort)inst, Kind = kind, Uid1 = uid1, Uid2 = uid2,
                MetafileSize = BinaryPrimitives.ReadUInt32LittleEndian(m),
                BoundsLeft = BinaryPrimitives.ReadInt32LittleEndian(m.Slice(4)),
                BoundsTop = BinaryPrimitives.ReadInt32LittleEndian(m.Slice(8)),
                BoundsRight = BinaryPrimitives.ReadInt32LittleEndian(m.Slice(12)),
                BoundsBottom = BinaryPrimitives.ReadInt32LittleEndian(m.Slice(16)),
                SizeXEmu = BinaryPrimitives.ReadInt32LittleEndian(m.Slice(20)),
                SizeYEmu = BinaryPrimitives.ReadInt32LittleEndian(m.Slice(24)),
                CompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(m.Slice(28)),
                Compression = m[32],
                Filter = m[33],
                StoredData = data.Slice(pos + 8 + p + 34, (int)len - p - 34),
                RecordLength = 8 + (int)len,
                Offset = pos,
            };
        }
        return new OfficeArtBlip
        {
            RecType = type, RecInstance = (ushort)inst, Kind = kind, Uid1 = uid1, Uid2 = uid2,
            Tag = r[p],
            StoredData = data.Slice(pos + 8 + p + 1, (int)len - p - 1),
            RecordLength = 8 + (int)len,
            Offset = pos,
        };
    }

    private static void Header(ReadOnlySpan<byte> span, int pos, out int ver, out int inst, out ushort type, out uint len)
    {
        if (pos < 0 || pos > span.Length - 8) throw new OfficeArtFormatException(OfficeArtError.Truncated, "A record header is cut off.", pos);
        ushort vi = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(pos));
        ver = vi & 0xF;
        inst = vi >> 4;
        type = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(pos + 2));
        len = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(pos + 4));
    }

    private static OfficeArtFormatException Invalid(string message, long offset) => new(OfficeArtError.InvalidRecord, message, offset);
}

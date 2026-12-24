using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chuvadi.Zip.Compression;

namespace Chuvadi.Zip.SevenZip;

/// <summary>
/// Reads the file list of a 7z archive. Listing only: it never decodes entry data. It reads the signature header, the
/// next header (plain, or packed with Copy or LZMA, which is how 7-Zip writes it) and the stream and file tables, under
/// Zip's limits, and reports what it cannot read as an <see cref="ArchiveListStatus"/> instead of guessing. Written from the
/// public 7z format description (7zFormat.txt in the LZMA SDK). Since 0.1.0.
/// </summary>
/// <remarks>
/// Not read: archives with the header encrypted (<see cref="ArchiveListStatus.EncryptedHeaders"/>), headers packed with another
/// method such as LZMA2 (<see cref="ArchiveListStatus.UnsupportedCoder"/>), a major version other than 0
/// (<see cref="ArchiveListStatus.UnsupportedVersion"/>), self-extracting stubs (the signature must be at the start of the stream),
/// and multi-volume sets. Sizes and CRCs are what the header declares; nothing is checked against data.
/// </remarks>
public sealed class SevenZipReader
{
    private static readonly byte[] Signature = { (byte)'7', (byte)'z', 0xBC, 0xAF, 0x27, 0x1C };
    private const int SignatureHeaderSize = 32;
    private const int MaxHeaderLevels = 4;

    private SevenZipReader(List<SevenZipEntryInfo> entries, int versionMinor)
    {
        Entries = entries;
        VersionMinor = versionMinor;
    }

    /// <summary>The entries in archive order.</summary>
    public IReadOnlyList<SevenZipEntryInfo> Entries { get; }
    public int Count => Entries.Count;
    /// <summary>The minor version byte of the format (the major version is always 0 here).</summary>
    public int VersionMinor { get; }

    /// <summary>The offset in the input at which the 7z archive starts: 0 for a plain .7z, the stub length for a self-extracting archive found with <see cref="SevenZipReaderOptions.SfxScanBytes"/>. Since 0.2.0.</summary>
    public long ArchiveOffset { get; private set; }

    // ---- opening ---------------------------------------------------------------------------------------------------

    /// <summary>Reads the file list of the archive in <paramref name="stream"/>, which must be seekable. Throws for anything <see cref="TryOpen(Stream, out SevenZipReader?, SevenZipReaderOptions?)"/> does not return as Ok.</summary>
    public static SevenZipReader Open(Stream stream, SevenZipReaderOptions? options = null)
    {
        var status = TryOpen(stream, out var reader, options, out var message);
        return reader ?? throw ForStatus(status, message);
    }

    public static SevenZipReader Open(byte[] data, SevenZipReaderOptions? options = null)
    {
        if (data is null) throw new ArgumentNullException(nameof(data));
        return Open(new MemoryStream(data, false), options);
    }

    public static SevenZipReader Open(string path, SevenZipReaderOptions? options = null)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Open(fs, options);
    }

    /// <summary>
    /// Like <see cref="Open(Stream, SevenZipReaderOptions?)"/>, but returns the reason instead of throwing when the archive cannot
    /// be listed. A limit that is exceeded still throws <see cref="ZipLimitExceededException"/>: that is the caller's own policy, not a property of the archive.
    /// </summary>
    public static ArchiveListStatus TryOpen(Stream stream, out SevenZipReader? reader, SevenZipReaderOptions? options = null)
        => TryOpen(stream, out reader, options, out _);

    public static ArchiveListStatus TryOpen(byte[] data, out SevenZipReader? reader, SevenZipReaderOptions? options = null)
    {
        if (data is null) throw new ArgumentNullException(nameof(data));
        return TryOpen(new MemoryStream(data, false), out reader, options, out _);
    }

    public static ArchiveListStatus TryOpen(string path, out SevenZipReader? reader, SevenZipReaderOptions? options = null)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return TryOpen(fs, out reader, options, out _);
    }

    private static Exception ForStatus(ArchiveListStatus status, string? message) => status switch
    {
        ArchiveListStatus.EncryptedHeaders => new ZipPasswordRequiredException(message ?? "The 7z header is encrypted.", false, null),
        ArchiveListStatus.UnsupportedVersion or ArchiveListStatus.UnsupportedCoder => new ZipUnsupportedException(message ?? "The 7z archive uses something this package does not read."),
        _ => new ZipFormatException(message ?? "The 7z archive is damaged."),
    };

    private sealed class Stop : Exception
    {
        public readonly ArchiveListStatus Status;
        public Stop(ArchiveListStatus status, string message) : base(message) { Status = status; }
    }

    private static Stop Damaged(string message) => new(ArchiveListStatus.Damaged, message);

    private static ArchiveListStatus TryOpen(Stream stream, out SevenZipReader? reader, SevenZipReaderOptions? options, out string? message)
    {
        if (stream is null) throw new ArgumentNullException(nameof(stream));
        if (!stream.CanRead || !stream.CanSeek) throw new ArgumentException("The stream must be readable and seekable.", nameof(stream));
        var opts = options ?? new SevenZipReaderOptions();
        if (opts.SfxScanBytes < 0) throw new ArgumentOutOfRangeException(nameof(options), "SfxScanBytes cannot be negative.");
        var limits = opts.Limits ?? ZipExtractionLimits.None;
        reader = null;
        message = null;
        try
        {
            long start = opts.SfxScanBytes > 0 ? FindArchiveStart(stream, opts.SfxScanBytes) : 0;
            if (start == 0) reader = Parse(stream, limits);
            else
            {
                using var view = new OffsetStream(stream, start);
                reader = Parse(view, limits);
                reader.ArchiveOffset = start;
            }
            return ArchiveListStatus.Ok;
        }
        catch (Stop s) { message = s.Message; return s.Status; }
        catch (ZipLimitExceededException) { throw; }
        catch (ZipUnsupportedException z) { message = z.Message; return ArchiveListStatus.UnsupportedCoder; }
        catch (ZipFormatException z) { message = z.Message; return ArchiveListStatus.Damaged; }
    }

    // ---- self-extracting archives --------------------------------------------------------------------------------------

    /// <summary>
    /// Where the 7z archive starts. 0 when the input begins with the signature (or none is found: the parse then reports the
    /// problem). Otherwise the first offset within <paramref name="scanBytes"/> where the signature is followed by a start header
    /// whose CRC-32 is right.
    /// </summary>
    private static long FindArchiveStart(Stream stream, long scanBytes)
    {
        long length = stream.Length;
        var head = new byte[Signature.Length];
        stream.Position = 0;
        if (ReadFully(stream, head, head.Length) == head.Length && head.AsSpan().SequenceEqual(Signature)) return 0;

        const int Block = 65536;
        var buf = new byte[Block + SignatureHeaderSize];
        var hdr = new byte[SignatureHeaderSize];
        long blockStart = 0;
        long lastStart = Math.Min(scanBytes, length - SignatureHeaderSize);       // the highest offset an archive may start at
        while (blockStart <= lastStart)
        {
            stream.Position = blockStart;
            int n = ReadFully(stream, buf, (int)Math.Min(buf.Length, length - blockStart));
            if (n < SignatureHeaderSize) break;
            int from = 0;
            while (from <= n - SignatureHeaderSize)
            {
                int i = buf.AsSpan(from, n - SignatureHeaderSize - from + Signature.Length).IndexOf(Signature);
                if (i < 0) break;
                int at = from + i;
                long cand = blockStart + at;
                if (cand > lastStart) return 0;
                if (cand > 0 && Crc32.Of(buf.AsSpan(at + 12, 20)) == BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(at + 8, 4)))
                    return cand;
                from = at + 1;
            }
            blockStart += Block;
        }
        return 0;
    }

    /// <summary>A read-only view of a seekable stream that starts at an offset, so every position the 7z format gives is relative to the archive.</summary>
    private sealed class OffsetStream : Stream
    {
        private readonly Stream _s; private readonly long _off;
        public OffsetStream(Stream s, long offset) { _s = s; _off = offset; }
        public override bool CanRead => true; public override bool CanSeek => true; public override bool CanWrite => false;
        public override long Length => _s.Length - _off;
        public override long Position { get => _s.Position - _off; set => _s.Position = _off + value; }
        public override int Read(byte[] b, int o, int c) => _s.Read(b, o, c);
        public override long Seek(long offset, SeekOrigin origin) => origin switch
        {
            SeekOrigin.Begin => Position = offset,
            SeekOrigin.Current => Position += offset,
            _ => Position = Length + offset,
        };
        public override void Flush() { }
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }

    // ---- structures ------------------------------------------------------------------------------------------------

    private sealed class Coder
    {
        public ulong Id;
        public int NumIn, NumOut;
        public byte[] Props = Array.Empty<byte>();
    }

    private sealed class Folder
    {
        public readonly List<Coder> Coders = new();
        public readonly List<(int In, int Out)> BindPairs = new();
        public readonly List<int> PackedStreams = new();
        public ulong[] UnpackSizes = Array.Empty<ulong>();      // one per out stream
        public uint? Crc;
        public int TotalIn, TotalOut;
        public int NumSubStreams = 1;

        public int MainOutStream()
        {
            for (int o = 0; o < TotalOut; o++)
            {
                bool bound = false;
                foreach (var bp in BindPairs) if (bp.Out == o) { bound = true; break; }
                if (!bound) return o;
            }
            return -1;
        }

        public ulong UnpackSize => MainOutStream() is int m && m >= 0 && m < UnpackSizes.Length ? UnpackSizes[m] : 0;
    }

    private sealed class StreamsInfo
    {
        public ulong PackPos;
        public ulong[] PackSizes = Array.Empty<ulong>();
        public readonly List<Folder> Folders = new();
        public readonly List<(ulong Size, uint? Crc)> SubStreams = new();
    }

    // ---- byte cursor -------------------------------------------------------------------------------------------------

    private sealed class Cursor
    {
        private readonly byte[] _b;
        public int Pos;
        public int End;
        public Cursor(byte[] b, int pos, int end) { _b = b; Pos = pos; End = end; }
        public int Remaining => End - Pos;

        public byte Byte()
        {
            if (Pos >= End) throw Damaged("The 7z header ends unexpectedly.");
            return _b[Pos++];
        }

        public ulong Number()
        {
            byte first = Byte();
            byte mask = 0x80;
            ulong value = 0;
            for (int i = 0; i < 8; i++)
            {
                if ((first & mask) == 0)
                {
                    ulong high = (ulong)(first & (mask - 1));
                    return value + (high << (8 * i));
                }
                value |= (ulong)Byte() << (8 * i);
                mask >>= 1;
            }
            return value;
        }

        /// <summary>A count whose items each need at least <paramref name="minBytesEach"/> bytes of the rest of the header.</summary>
        public int Count(string what, int minBytesEach = 1)
        {
            ulong n = Number();
            if (n > (ulong)(Remaining / Math.Max(1, minBytesEach)) && n > 0)
                throw Damaged($"The 7z header declares {n} {what}, more than it can hold.");
            return (int)n;
        }

        public uint UInt32()
        {
            if (Remaining < 4) throw Damaged("The 7z header ends unexpectedly.");
            var v = BinaryPrimitives.ReadUInt32LittleEndian(_b.AsSpan(Pos, 4));
            Pos += 4;
            return v;
        }

        public ulong UInt64()
        {
            if (Remaining < 8) throw Damaged("The 7z header ends unexpectedly.");
            var v = BinaryPrimitives.ReadUInt64LittleEndian(_b.AsSpan(Pos, 8));
            Pos += 8;
            return v;
        }

        public void Skip(ulong n)
        {
            if (n > (ulong)Remaining) throw Damaged("The 7z header ends unexpectedly.");
            Pos += (int)n;
        }

        public byte[] Bytes(int n)
        {
            if (n < 0 || n > Remaining) throw Damaged("The 7z header ends unexpectedly.");
            var r = new byte[n];
            Array.Copy(_b, Pos, r, 0, n);
            Pos += n;
            return r;
        }

        public bool[] BitVector(int count)
        {
            int bytes = (count + 7) / 8;
            if (bytes > Remaining) throw Damaged("The 7z header ends unexpectedly.");
            var r = new bool[count];
            byte mask = 0, cur = 0;
            for (int i = 0; i < count; i++)
            {
                if (mask == 0) { cur = Byte(); mask = 0x80; }
                r[i] = (cur & mask) != 0;
                mask >>= 1;
            }
            return r;
        }

        /// <summary>"AllAreDefined" byte, then a bit vector when it is 0.</summary>
        public bool[] OptionalBitVector(int count)
        {
            byte all = Byte();
            if (all != 0)
            {
                var r = new bool[count];
                Array.Fill(r, true);
                return r;
            }
            return BitVector(count);
        }

        public Cursor Slice(ulong size)
        {
            if (size > (ulong)Remaining) throw Damaged("A 7z property is larger than the rest of the header.");
            return new Cursor(_b, Pos, Pos + (int)size);
        }
    }

    // property ids
    private const byte IdEnd = 0x00, IdHeader = 0x01, IdArchiveProperties = 0x02, IdAdditionalStreamsInfo = 0x03, IdMainStreamsInfo = 0x04,
        IdFilesInfo = 0x05, IdPackInfo = 0x06, IdUnpackInfo = 0x07, IdSubStreamsInfo = 0x08, IdSize = 0x09, IdCrc = 0x0A, IdFolder = 0x0B,
        IdCodersUnpackSize = 0x0C, IdNumUnpackStream = 0x0D, IdEmptyStream = 0x0E, IdEmptyFile = 0x0F, IdAnti = 0x10, IdNames = 0x11,
        IdMTime = 0x14, IdWinAttributes = 0x15, IdEncodedHeader = 0x17;

    private const ulong CoderCopy = 0x00, CoderLzma = 0x030101, CoderLzma2 = 0x21, CoderAes = 0x06F10701;

    // ---- parsing -----------------------------------------------------------------------------------------------------

    private static SevenZipReader Parse(Stream stream, ZipExtractionLimits limits)
    {
        long length = stream.Length;
        stream.Position = 0;
        var sh = new byte[SignatureHeaderSize];
        int got = ReadFully(stream, sh, sh.Length);
        if (got < SignatureHeaderSize || !sh.AsSpan(0, 6).SequenceEqual(Signature))
            throw Damaged("The data does not start with the 7z signature.");
        if (sh[6] != 0) throw new Stop(ArchiveListStatus.UnsupportedVersion, $"7z major version {sh[6]} is not supported.");
        int minor = sh[7];
        uint startCrc = BinaryPrimitives.ReadUInt32LittleEndian(sh.AsSpan(8, 4));
        if (Crc32.Of(sh.AsSpan(12, 20)) != startCrc) throw Damaged("The 7z start header fails its CRC-32.");
        ulong nextOffset = BinaryPrimitives.ReadUInt64LittleEndian(sh.AsSpan(12, 8));
        ulong nextSize = BinaryPrimitives.ReadUInt64LittleEndian(sh.AsSpan(20, 8));
        uint nextCrc = BinaryPrimitives.ReadUInt32LittleEndian(sh.AsSpan(28, 4));

        long avail = length - SignatureHeaderSize;
        if (nextSize == 0) return new SevenZipReader(new List<SevenZipEntryInfo>(), minor);          // an empty archive
        if (nextOffset > (ulong)avail || nextSize > (ulong)(avail - (long)nextOffset))
            throw Damaged("The 7z header lies outside the file (the archive is cut short).");
        CheckHeaderSize(limits, nextSize);

        var header = new byte[(int)nextSize];
        stream.Position = SignatureHeaderSize + (long)nextOffset;
        if (ReadFully(stream, header, header.Length) < header.Length) throw Damaged("The 7z header is cut short.");
        if (Crc32.Of(header) != nextCrc) throw Damaged("The 7z header fails its CRC-32.");

        for (int level = 0; level < MaxHeaderLevels; level++)
        {
            var c = new Cursor(header, 0, header.Length);
            byte id = c.Byte();
            if (id == IdHeader) return ParseHeader(c, limits, minor);
            if (id != IdEncodedHeader) throw Damaged("The 7z header starts with an unknown property.");
            var si = ReadStreamsInfo(c, limits);
            header = DecodeHeaderFolder(stream, si, limits, length);
        }
        throw Damaged("The 7z header is packed too many times over.");
    }

    private static void CheckHeaderSize(ZipExtractionLimits limits, ulong size)
    {
        if (limits.MaxCentralDirectoryBytes is long max && size > (ulong)max)
            throw new ZipLimitExceededException(ZipLimit.CentralDirectoryBytes, max, $"The 7z header is {size} bytes, over the limit of {max}.");
    }

    private static int ReadFully(Stream s, byte[] buf, int count)
    {
        int got = 0;
        while (got < count)
        {
            int n = s.Read(buf, got, count - got);
            if (n <= 0) break;
            got += n;
        }
        return got;
    }

    private static byte[] DecodeHeaderFolder(Stream stream, StreamsInfo si, ZipExtractionLimits limits, long fileLength)
    {
        if (si.Folders.Count != 1) throw Damaged("A packed 7z header must have exactly one folder.");
        var f = si.Folders[0];
        foreach (var co in f.Coders)
            if (co.Id == CoderAes) throw new Stop(ArchiveListStatus.EncryptedHeaders, "The 7z header is encrypted; the file names cannot be read without the password.");
        if (f.Coders.Count != 1 || f.Coders[0].NumIn != 1 || f.Coders[0].NumOut != 1)
            throw new Stop(ArchiveListStatus.UnsupportedCoder, "The 7z header is packed with a chain of coders this package does not read.");
        var coder = f.Coders[0];
        if (si.PackSizes.Length < 1) throw Damaged("The packed 7z header has no pack stream.");
        ulong packSize = si.PackSizes[0];
        ulong unpackSize = f.UnpackSize;
        CheckHeaderSize(limits, unpackSize);
        CheckHeaderSize(limits, packSize);

        long avail = fileLength - SignatureHeaderSize;
        if (si.PackPos > (ulong)avail || packSize > (ulong)(avail - (long)si.PackPos))
            throw Damaged("The packed 7z header lies outside the file (the archive is cut short).");
        var packed = new byte[(int)packSize];
        stream.Position = SignatureHeaderSize + (long)si.PackPos;
        if (ReadFully(stream, packed, packed.Length) < packed.Length) throw Damaged("The packed 7z header is cut short.");

        byte[] result;
        switch (coder.Id)
        {
            case CoderCopy:
                if (packSize != unpackSize) throw Damaged("A stored 7z header has different packed and unpacked sizes.");
                result = packed;
                break;
            case CoderLzma:
                if (coder.Props.Length != LzmaDecoderStream.PropertiesLength) throw Damaged("The LZMA properties of the 7z header are not 5 bytes.");
                try
                {
                    using var lz = new LzmaDecoderStream(new MemoryStream(packed, false), coder.Props, (long)unpackSize,
                        new LzmaDecoderOptions { MaxDictionaryBytes = limits.MaxDictionaryBytes, MaxOutputBytes = (long)unpackSize });
                    result = new byte[(int)unpackSize];
                    int got = 0;
                    while (got < result.Length)
                    {
                        int n = lz.Read(result, got, result.Length - got);
                        if (n <= 0) throw Damaged("The LZMA data of the 7z header ends early.");
                        got += n;
                    }
                }
                catch (ZipIntegrityException z) { throw Damaged(z.Message); }
                break;
            case CoderLzma2:
                if (coder.Props.Length != Lzma2DecoderStream.PropertiesLength) throw Damaged("The LZMA2 properties of the 7z header are not 1 byte.");
                try
                {
                    using var lz = new Lzma2DecoderStream(new MemoryStream(packed, false), coder.Props, (long)unpackSize,
                        new LzmaDecoderOptions { MaxDictionaryBytes = limits.MaxDictionaryBytes, MaxOutputBytes = (long)unpackSize });
                    result = new byte[(int)unpackSize];
                    int got = 0;
                    while (got < result.Length)
                    {
                        int n = lz.Read(result, got, result.Length - got);
                        if (n <= 0) throw Damaged("The LZMA2 data of the 7z header ends early.");
                        got += n;
                    }
                }
                catch (ZipIntegrityException z) { throw Damaged(z.Message); }
                break;
            default:
                throw new Stop(ArchiveListStatus.UnsupportedCoder, $"The 7z header is packed with method {MethodName(coder.Id)}, which this package does not read (7-Zip packs the header with LZMA; LZMA2 is read too).");
        }
        if (f.Crc is uint crc && Crc32.Of(result) != crc) throw Damaged("The unpacked 7z header fails its CRC-32.");
        return result;
    }

    private static StreamsInfo ReadStreamsInfo(Cursor c, ZipExtractionLimits limits)
    {
        var si = new StreamsInfo();
        bool sawUnpack = false;
        while (true)
        {
            byte id = c.Byte();
            if (id == IdEnd) break;
            switch (id)
            {
                case IdPackInfo: ReadPackInfo(c, si); break;
                case IdUnpackInfo: ReadUnpackInfo(c, si); sawUnpack = true; break;
                case IdSubStreamsInfo:
                    // with no folders at all (an empty archive that some writers still give a SubStreamsInfo) it reads as empty
                    if (!sawUnpack && si.Folders.Count != 0) throw Damaged("The 7z sub-streams come before the folders.");
                    ReadSubStreamsInfo(c, si);
                    break;
                default: throw Damaged("The 7z stream table has an unknown property.");
            }
        }
        if (sawUnpack && si.SubStreams.Count == 0)
        {
            // no SubStreamsInfo: every folder is one stream
            foreach (var f in si.Folders) { f.NumSubStreams = 1; si.SubStreams.Add((f.UnpackSize, f.Crc)); }
        }
        return si;
    }

    private static void ReadPackInfo(Cursor c, StreamsInfo si)
    {
        si.PackPos = c.Number();
        int n = c.Count("pack streams");
        si.PackSizes = new ulong[n];
        while (true)
        {
            byte id = c.Byte();
            if (id == IdEnd) break;
            if (id == IdSize) { for (int i = 0; i < n; i++) si.PackSizes[i] = c.Number(); }
            else if (id == IdCrc) { ReadDigests(c, n); }
            else throw Damaged("The 7z pack information has an unknown property.");
        }
    }

    private static uint?[] ReadDigests(Cursor c, int count)
    {
        var defined = c.OptionalBitVector(count);
        var r = new uint?[count];
        for (int i = 0; i < count; i++) if (defined[i]) r[i] = c.UInt32();
        return r;
    }

    private static void ReadUnpackInfo(Cursor c, StreamsInfo si)
    {
        if (c.Byte() != IdFolder) throw Damaged("The 7z folder table is missing.");
        int numFolders = c.Count("folders", 2);
        if (c.Byte() != 0) throw new Stop(ArchiveListStatus.UnsupportedCoder, "The 7z folder table is stored outside the header.");
        for (int i = 0; i < numFolders; i++) si.Folders.Add(ReadFolder(c));
        if (c.Byte() != IdCodersUnpackSize) throw Damaged("The 7z unpack sizes are missing.");
        foreach (var f in si.Folders)
        {
            f.UnpackSizes = new ulong[f.TotalOut];
            for (int o = 0; o < f.TotalOut; o++) f.UnpackSizes[o] = c.Number();
        }
        while (true)
        {
            byte id = c.Byte();
            if (id == IdEnd) break;
            if (id == IdCrc)
            {
                var d = ReadDigests(c, numFolders);
                for (int i = 0; i < numFolders; i++) si.Folders[i].Crc = d[i];
            }
            else throw Damaged("The 7z unpack information has an unknown property.");
        }
    }

    private static Folder ReadFolder(Cursor c)
    {
        var f = new Folder();
        int numCoders = c.Count("coders", 2);
        if (numCoders == 0 || numCoders > 32) throw Damaged("A 7z folder has an impossible number of coders.");
        for (int i = 0; i < numCoders; i++)
        {
            byte flags = c.Byte();
            if ((flags & 0x80) != 0) throw new Stop(ArchiveListStatus.UnsupportedCoder, "A 7z coder uses an alternative-method flag this package does not read.");
            int idSize = flags & 0x0F;
            if (idSize > 8) throw Damaged("A 7z coder id is longer than 8 bytes.");
            var co = new Coder();
            ulong id = 0;
            for (int k = 0; k < idSize; k++) id = (id << 8) | c.Byte();
            co.Id = id;
            if ((flags & 0x10) != 0)
            {
                co.NumIn = c.Count("coder inputs");
                co.NumOut = c.Count("coder outputs");
                if (co.NumIn > 32 || co.NumOut > 32) throw Damaged("A 7z coder has too many streams.");
            }
            else { co.NumIn = 1; co.NumOut = 1; }
            if ((flags & 0x20) != 0)
            {
                int ps = c.Count("coder property bytes");
                co.Props = c.Bytes(ps);
            }
            f.Coders.Add(co);
            f.TotalIn += co.NumIn;
            f.TotalOut += co.NumOut;
        }
        if (f.TotalOut == 0) throw Damaged("A 7z folder has no output stream.");
        int numBind = f.TotalOut - 1;
        for (int i = 0; i < numBind; i++)
        {
            int inIdx = (int)c.Number(), outIdx = (int)c.Number();
            if (inIdx < 0 || inIdx >= f.TotalIn || outIdx < 0 || outIdx >= f.TotalOut) throw Damaged("A 7z bind pair points outside the folder.");
            f.BindPairs.Add((inIdx, outIdx));
        }
        int numPacked = f.TotalIn - numBind;
        if (numPacked < 1) throw Damaged("A 7z folder has no packed stream.");
        if (numPacked == 1)
        {
            for (int i = 0; i < f.TotalIn; i++)
            {
                bool bound = false;
                foreach (var bp in f.BindPairs) if (bp.In == i) { bound = true; break; }
                if (!bound) { f.PackedStreams.Add(i); break; }
            }
            if (f.PackedStreams.Count != 1) throw Damaged("A 7z folder has no unbound input.");
        }
        else
        {
            for (int i = 0; i < numPacked; i++) f.PackedStreams.Add((int)c.Number());
        }
        return f;
    }

    private static void ReadSubStreamsInfo(Cursor c, StreamsInfo si)
    {
        var folders = si.Folders;
        byte id = c.Byte();
        if (id == IdNumUnpackStream)
        {
            foreach (var f in folders) f.NumSubStreams = c.Count("sub-streams");
            id = c.Byte();
        }
        long total = 0;
        foreach (var f in folders) total += f.NumSubStreams;

        var sizes = new List<ulong>();
        if (id == IdSize)
        {
            foreach (var f in folders)
            {
                if (f.NumSubStreams == 0) continue;
                ulong sum = 0;
                for (int i = 0; i < f.NumSubStreams - 1; i++)
                {
                    ulong s = c.Number();
                    sizes.Add(s);
                    sum += s;
                    if (sum < s) throw Damaged("The 7z sub-stream sizes overflow.");
                }
                ulong whole = f.UnpackSize;
                if (sum > whole) throw Damaged("The 7z sub-stream sizes add up to more than the folder holds.");
                sizes.Add(whole - sum);
            }
            id = c.Byte();
        }
        else
        {
            foreach (var f in folders)
            {
                if (f.NumSubStreams == 0) continue;
                if (f.NumSubStreams != 1) throw Damaged("The 7z sub-stream sizes are missing.");
                sizes.Add(f.UnpackSize);
            }
        }
        if ((long)sizes.Count != total) throw Damaged("The 7z sub-stream count does not match the sizes.");

        // CRCs: a folder with one stream and a folder CRC already has it; every other stream is listed in the digest block
        int needed = 0;
        foreach (var f in folders)
            if (!(f.NumSubStreams == 1 && f.Crc.HasValue)) needed += f.NumSubStreams;
        uint?[]? digests = null;
        while (id != IdEnd)
        {
            if (id == IdCrc) digests = ReadDigests(c, needed);
            else throw Damaged("The 7z sub-streams have an unknown property.");
            id = c.Byte();
        }

        int si_ = 0, di = 0;
        foreach (var f in folders)
        {
            for (int i = 0; i < f.NumSubStreams; i++)
            {
                uint? crc;
                if (f.NumSubStreams == 1 && f.Crc.HasValue) crc = f.Crc;
                else { crc = digests is null ? null : digests[di]; di++; }
                si.SubStreams.Add((sizes[si_++], crc));
            }
        }
    }

    private static SevenZipReader ParseHeader(Cursor c, ZipExtractionLimits limits, int minor)
    {
        StreamsInfo? main = null;
        byte id = c.Byte();
        if (id == IdArchiveProperties)
        {
            while (true)
            {
                // the property type is a 7z number, like its size (a vendor may use an id above 255)
                ulong t = c.Number();
                if (t == IdEnd) break;
                c.Skip(c.Number());
            }
            id = c.Byte();
        }
        if (id == IdAdditionalStreamsInfo)
        {
            ReadStreamsInfo(c, limits);
            id = c.Byte();
        }
        if (id == IdMainStreamsInfo)
        {
            main = ReadStreamsInfo(c, limits);
            id = c.Byte();
        }
        var entries = new List<SevenZipEntryInfo>();
        if (id == IdFilesInfo)
        {
            ReadFilesInfo(c, limits, main, entries);
            id = c.Byte();
        }
        if (id != IdEnd) throw Damaged("The 7z header has unexpected data after the file table.");
        return new SevenZipReader(entries, minor);
    }

    private static void ReadFilesInfo(Cursor c, ZipExtractionLimits limits, StreamsInfo? main, List<SevenZipEntryInfo> entries)
    {
        ulong n64 = c.Number();
        if (limits.MaxEntries is int maxE && n64 > (ulong)maxE)
            throw new ZipLimitExceededException(ZipLimit.EntryCount, maxE, $"The 7z archive has {n64} entries, over the limit of {maxE}.");
        if (n64 > (ulong)(c.Remaining + 1)) throw Damaged("The 7z header declares more files than it can describe.");
        int numFiles = (int)n64;

        bool[] emptyStream = new bool[numFiles];
        bool[]? emptyFile = null, anti = null;
        string[]? names = null;
        long?[]? mtimes = null;
        uint?[]? attrs = null;
        int numEmpty = 0;

        while (true)
        {
            ulong type = c.Number();
            if (type == IdEnd) break;
            ulong size = c.Number();
            var p = c.Slice(size);
            c.Skip(size);
            switch (type)
            {
                case IdEmptyStream:
                    emptyStream = p.BitVector(numFiles);
                    numEmpty = 0;
                    foreach (var b in emptyStream) if (b) numEmpty++;
                    break;
                case IdEmptyFile: emptyFile = p.BitVector(numEmpty); break;
                case IdAnti: anti = p.BitVector(numEmpty); break;
                case IdNames: names = ReadNames(p, numFiles, limits); break;
                case IdMTime:
                {
                    var def = p.OptionalBitVector(numFiles);
                    if (p.Byte() != 0) throw Damaged("The 7z timestamps are stored outside the header.");
                    mtimes = new long?[numFiles];
                    for (int i = 0; i < numFiles; i++) if (def[i]) mtimes[i] = (long)p.UInt64();
                    break;
                }
                case IdWinAttributes:
                {
                    var def = p.OptionalBitVector(numFiles);
                    if (p.Byte() != 0) throw Damaged("The 7z attributes are stored outside the header.");
                    attrs = new uint?[numFiles];
                    for (int i = 0; i < numFiles; i++) if (def[i]) attrs[i] = p.UInt32();
                    break;
                }
                default: break;     // CTime, ATime, StartPos, Comment, Dummy and vendor properties: not needed
            }
        }
        // an archive with no names property still lists its entries; each one has an empty name and is marked unsafe
        bool namesMissing = numFiles > 0 && names is null;
        if (namesMissing) { names = new string[numFiles]; for (int n = 0; n < numFiles; n++) names[n] = ""; }

        // match files with data to the sub-streams, in order
        var subs = main?.SubStreams ?? new List<(ulong, uint?)>();
        var folderOfStream = new List<int>();
        if (main is not null)
            for (int fi = 0; fi < main.Folders.Count; fi++)
                for (int k = 0; k < main.Folders[fi].NumSubStreams; k++) folderOfStream.Add(fi);
        int withData = 0;
        foreach (var e in emptyStream) if (!e) withData++;
        if (withData != subs.Count) throw Damaged($"The 7z header lists {withData} files with data but {subs.Count} streams.");

        int stream = 0, emptyIdx = 0;
        for (int i = 0; i < numFiles; i++)
        {
            var e = new SevenZipEntryInfo { Index = i, Name = names![i] };
            if (!emptyStream[i])
            {
                var (size, crc) = subs[stream];
                e.Size = size > long.MaxValue ? long.MaxValue : (long)size;
                e.Crc32 = crc;
                int fi = folderOfStream[stream];
                stream++;
                e.FolderIndex = fi;
                var folder = main!.Folders[fi];
                e.Method = MethodChain(folder);
                foreach (var co in folder.Coders) if (co.Id == CoderAes) e.IsEncrypted = true;
            }
            else
            {
                bool isEmptyFile = emptyFile is not null && emptyIdx < emptyFile.Length && emptyFile[emptyIdx];
                e.IsDirectory = !isEmptyFile;
                e.IsAnti = anti is not null && emptyIdx < anti.Length && anti[emptyIdx];
                emptyIdx++;
            }
            if (mtimes is not null && mtimes[i] is long ft) e.LastModified = FromFileTime(ft);
            if (attrs is not null && attrs[i] is uint a)
            {
                e.Attributes = a;
                if ((a & 0x10) != 0 && e.FolderIndex < 0) e.IsDirectory = true;
                if ((a & 0x8000) != 0)
                {
                    int mode = (int)(a >> 16);
                    e.UnixMode = mode;
                    if ((mode & 0xF000) == 0xA000) e.IsSymlink = true;
                    if ((mode & 0xF000) == 0x4000 && e.FolderIndex < 0) e.IsDirectory = true;
                }
                if ((a & 0x400) != 0) e.IsSymlink = true;          // Windows reparse point
            }
            Classify(e, limits);
            if (namesMissing) { e.NormalizedName = null; e.UnsafeReason = "The archive stores no name for this entry."; }
            entries.Add(e);
        }
    }

    private static void Classify(SevenZipEntryInfo e, ZipExtractionLimits limits)
    {
        string name = e.Name;
        if (e.IsDirectory && name.Length > 0 && name[name.Length - 1] != '/' && name[name.Length - 1] != '\\') name += "/";
        if (ArchivePathSafety.TryNormalize(name, out var norm, out var err))
        {
            e.NormalizedName = norm;
            if (limits.MaxPathDepth is int maxD && ArchivePathSafety.Depth(norm) > maxD)
                throw new ZipLimitExceededException(ZipLimit.PathDepth, maxD, $"Entry '{Shorten(e.Name)}' is nested deeper than {maxD} levels.", Shorten(e.Name));
        }
        else e.UnsafeReason = err;
    }

    private static string Shorten(string s) => s.Length <= 200 ? s : s.Substring(0, 200) + "...";

    private static string[] ReadNames(Cursor p, int numFiles, ZipExtractionLimits limits)
    {
        if (p.Byte() != 0) throw Damaged("The 7z names are stored outside the header.");
        var names = new string[numFiles];
        for (int i = 0; i < numFiles; i++)
        {
            var sb = new StringBuilder();
            while (true)
            {
                if (p.Remaining < 2) throw Damaged("The 7z file names are cut short.");
                char ch = (char)(p.Byte() | (p.Byte() << 8));
                if (ch == 0) break;
                sb.Append(ch);
                if (limits.MaxNameLength is int maxN && sb.Length > maxN)
                    throw new ZipLimitExceededException(ZipLimit.NameLength, maxN, $"A 7z entry name is longer than {maxN} characters.", Shorten(sb.ToString()));
            }
            names[i] = sb.ToString();
        }
        return names;
    }

    private static DateTimeOffset? FromFileTime(long ft)
    {
        try { return new DateTimeOffset(DateTime.FromFileTimeUtc(ft), TimeSpan.Zero); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    // ---- method names ------------------------------------------------------------------------------------------------

    private static string MethodChain(Folder f)
    {
        var sb = new StringBuilder();
        foreach (var co in f.Coders)
        {
            if (sb.Length > 0) sb.Append('+');
            sb.Append(MethodName(co.Id));
        }
        return sb.ToString();
    }

    private static string MethodName(ulong id) => id switch
    {
        0x00 => "Copy",
        0x03 => "Delta",
        0x04 => "BCJ",
        0x05 => "PPC",
        0x06 => "IA64",
        0x07 => "ARM",
        0x08 => "ARMT",
        0x09 => "SPARC",
        0x0A => "ARM64",
        0x21 => "LZMA2",
        0x030101 => "LZMA",
        0x03030103 => "BCJ",
        0x0303011B => "BCJ2",
        0x03030205 => "PPC",
        0x03030401 => "IA64",
        0x03030501 => "ARM",
        0x03030701 => "ARMT",
        0x03030805 => "SPARC",
        0x030401 => "PPMD",
        0x040108 => "Deflate",
        0x040109 => "Deflate64",
        0x040202 => "BZip2",
        0x06F10701 => "AES",
        _ => "0x" + id.ToString("X"),
    };
}

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Chuvadi.Zip.Rar;

/// <summary>
/// Reads the file list of a RAR 5 archive. Listing only: it never decodes, decompresses or decrypts anything. It walks the
/// block headers from the signature to the end-of-archive header, verifies each header's CRC-32, and reports what it cannot
/// read as an <see cref="ArchiveListStatus"/> instead of guessing. Since 0.1.0.
/// </summary>
/// <remarks>
/// Written from the RARLAB "RAR 5.0 archive format" technote only (see docs/Chuvadi.Zip.Rar/CLEAN-ROOM.md). Every field parsed
/// below is cited to a section of that note as [technote: Section]. Anything the note does not describe is refused, not guessed.
/// Not read: RAR 4 and older (<see cref="ArchiveListStatus.UnsupportedVersion"/>), archives with encrypted headers
/// (<see cref="ArchiveListStatus.EncryptedHeaders"/>), self-extracting stubs (the signature must be at the start of the stream)
/// and multi-volume sets as a whole (each volume lists its own entries). Sizes, checksums and hashes are what the headers declare.
/// </remarks>
public sealed class RarLister
{
    // [technote: General archive structure] the 8-byte RAR 5.0 signature; the older format ends in 07 00 instead of 07 01 00
    private static readonly byte[] Signature5 = { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00 };
    private static readonly byte[] Signature4 = { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00 };

    // [technote: Archive blocks, General] header types
    private const ulong TypeMain = 1, TypeFile = 2, TypeService = 3, TypeEncryption = 4, TypeEnd = 5;
    // [technote: Archive blocks, General] common header flags
    private const ulong HfExtra = 0x0001, HfData = 0x0002, HfContinuedFromPrev = 0x0008, HfContinuesInNext = 0x0010;
    // [technote: Main archive header] archive flags
    private const ulong MfVolume = 0x0001, MfVolumeNumber = 0x0002, MfSolid = 0x0004, MfRecovery = 0x0008, MfLocked = 0x0010;
    // [technote: File header and service header] file flags
    private const ulong FfDirectory = 0x0001, FfUnixTime = 0x0002, FfCrc32 = 0x0004, FfUnknownSize = 0x0008;
    // [technote: File header extra area] record types
    private const ulong XEncryption = 0x01, XHash = 0x02, XTime = 0x03, XRedirection = 0x05;

    private RarLister(List<RarEntryInfo> entries, bool volume, bool solid, bool recovery, bool locked, long? volumeNumber)
    {
        Entries = entries;
        IsMultiVolume = volume; IsSolid = solid; HasRecoveryRecord = recovery; IsLocked = locked; VolumeNumber = volumeNumber;
    }

    public IReadOnlyList<RarEntryInfo> Entries { get; }
    public int Count => Entries.Count;
    /// <summary>The archive is one volume of a multi-volume set.</summary>
    public bool IsMultiVolume { get; }
    /// <summary>The archive is solid (the main header's solid flag).</summary>
    public bool IsSolid { get; }
    public bool HasRecoveryRecord { get; }
    public bool IsLocked { get; }
    /// <summary>The volume number, when the archive says so (the first volume does not).</summary>
    public long? VolumeNumber { get; }
    /// <summary>The offset in the input at which the RAR archive starts: 0 for a plain .rar, the stub length for a self-extracting archive found with <see cref="RarListerOptions.SfxScanBytes"/>. Since 0.2.0.</summary>
    public long ArchiveOffset { get; private set; }

    // ---- opening ---------------------------------------------------------------------------------------------------

    /// <summary>Lists the RAR 5 archive in <paramref name="stream"/>, which must be seekable. Throws for anything <see cref="TryOpen(Stream, out RarLister?, RarListerOptions?)"/> does not return as Ok.</summary>
    public static RarLister Open(Stream stream, RarListerOptions? options = null)
    {
        var status = TryOpen(stream, out var r, options, out var message);
        return r ?? throw ForStatus(status, message);
    }

    public static RarLister Open(byte[] data, RarListerOptions? options = null)
    {
        if (data is null) throw new ArgumentNullException(nameof(data));
        return Open(new MemoryStream(data, false), options);
    }

    public static RarLister Open(string path, RarListerOptions? options = null)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Open(fs, options);
    }

    /// <summary>
    /// Like <see cref="Open(Stream, RarListerOptions?)"/>, but returns the reason instead of throwing when the archive cannot be
    /// listed. A limit that is exceeded still throws <see cref="ZipLimitExceededException"/>: that is the caller's own policy.
    /// </summary>
    public static ArchiveListStatus TryOpen(Stream stream, out RarLister? lister, RarListerOptions? options = null)
        => TryOpen(stream, out lister, options, out _);

    public static ArchiveListStatus TryOpen(byte[] data, out RarLister? lister, RarListerOptions? options = null)
    {
        if (data is null) throw new ArgumentNullException(nameof(data));
        return TryOpen(new MemoryStream(data, false), out lister, options, out _);
    }

    public static ArchiveListStatus TryOpen(string path, out RarLister? lister, RarListerOptions? options = null)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return TryOpen(fs, out lister, options, out _);
    }

    private static Exception ForStatus(ArchiveListStatus status, string? message) => status switch
    {
        ArchiveListStatus.EncryptedHeaders => new ZipPasswordRequiredException(message ?? "The RAR headers are encrypted.", false, null),
        ArchiveListStatus.UnsupportedVersion or ArchiveListStatus.UnsupportedCoder => new ZipUnsupportedException(message ?? "The RAR archive uses something this package does not read."),
        _ => new ZipFormatException(message ?? "The RAR archive is damaged."),
    };

    private sealed class Stop : Exception
    {
        public readonly ArchiveListStatus Status;
        public Stop(ArchiveListStatus status, string message) : base(message) { Status = status; }
    }

    private static Stop Damaged(string message) => new(ArchiveListStatus.Damaged, message);

    private static ArchiveListStatus TryOpen(Stream stream, out RarLister? lister, RarListerOptions? options, out string? message)
    {
        if (stream is null) throw new ArgumentNullException(nameof(stream));
        if (!stream.CanRead || !stream.CanSeek) throw new ArgumentException("The stream must be readable and seekable.", nameof(stream));
        var opts = options ?? new RarListerOptions();
        if (opts.SfxScanBytes < 0) throw new ArgumentOutOfRangeException(nameof(options), "SfxScanBytes cannot be negative.");
        var limits = opts.Limits ?? ZipExtractionLimits.None;
        lister = null;
        message = null;
        try
        {
            long start = opts.SfxScanBytes > 0 ? FindArchiveStart(stream, opts.SfxScanBytes) : 0;
            if (start == 0) lister = Parse(stream, limits);
            else
            {
                using var view = new OffsetStream(stream, start);
                lister = Parse(view, limits);
                lister.ArchiveOffset = start;
            }
            return ArchiveListStatus.Ok;
        }
        catch (Stop s) { message = s.Message; return s.Status; }
    }

    // ---- self-extracting archives --------------------------------------------------------------------------------------

    /// <summary>
    /// Where the RAR archive starts. 0 when the input begins with a RAR signature (RAR 4 or 5) or none is found: the parse then
    /// reports the problem. Otherwise the first offset within <paramref name="scanBytes"/> where the RAR 5 signature is followed
    /// by a block header with a correct CRC-32.
    /// </summary>
    private static long FindArchiveStart(Stream stream, long scanBytes)
    {
        long length = stream.Length;
        var head = new byte[8];
        stream.Position = 0;
        int hn = ReadFully(stream, head, 8);
        if (hn >= 7 && (head.AsSpan(0, 7).SequenceEqual(Signature4) || (hn == 8 && head.AsSpan().SequenceEqual(Signature5)))) return 0;

        const int Block = 65536;
        var buf = new byte[Block + 8];
        long blockStart = 0;
        long lastStart = Math.Min(scanBytes, length - 8 - 5);                    // the signature plus the smallest block header
        while (blockStart <= lastStart)
        {
            stream.Position = blockStart;
            int n = ReadFully(stream, buf, (int)Math.Min(buf.Length, length - blockStart));
            if (n < 8) break;
            int from = 0;
            while (from <= n - 8)
            {
                int i = buf.AsSpan(from, n - from).IndexOf(Signature5);
                if (i < 0) break;
                long cand = blockStart + from + i;
                if (cand > lastStart) return 0;
                if (cand > 0 && FirstBlockChecks(stream, cand + 8, length)) return cand;
                from += i + 1;
            }
            blockStart += Block;
        }
        return 0;
    }

    /// <summary>Does a block header (CRC-32, size vint, header bytes) start at <paramref name="position"/> and pass its CRC-32?</summary>
    private static bool FirstBlockChecks(Stream stream, long position, long length)
    {
        var fixedPart = new byte[7];
        stream.Position = position;
        int n = ReadFully(stream, fixedPart, (int)Math.Min(fixedPart.Length, length - position));
        if (n < 5) return false;
        uint stored = BinaryPrimitives.ReadUInt32LittleEndian(fixedPart);
        int sizeLen = 0; ulong size = 0;
        while (true)
        {
            if (sizeLen >= 3 || 4 + sizeLen >= n) return false;
            byte b = fixedPart[4 + sizeLen];
            size |= (ulong)(b & 0x7F) << (7 * sizeLen);
            sizeLen++;
            if ((b & 0x80) == 0) break;
        }
        // a block header is small; do not read a large claimed size from random bytes
        if (size == 0 || size > 65536 || size > (ulong)(length - position - 4 - sizeLen)) return false;
        var body = new byte[(int)size];
        stream.Position = position + 4 + sizeLen;
        if (ReadFully(stream, body, body.Length) < body.Length) return false;
        uint crc = Crc32.Update(Crc32.Update(0, fixedPart.AsSpan(4, sizeLen)), body);
        return crc == stored;
    }

    /// <summary>A read-only view of a seekable stream that starts at an offset, so every position the RAR format gives is relative to the archive.</summary>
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

    // ---- byte cursor -------------------------------------------------------------------------------------------------

    private sealed class Cursor
    {
        private readonly byte[] _b;
        public int Pos;
        public readonly int End;
        public Cursor(byte[] b, int pos, int end) { _b = b; Pos = pos; End = end; }
        public int Remaining => End - Pos;

        public byte Byte()
        {
            if (Pos >= End) throw Damaged("A RAR header ends unexpectedly.");
            return _b[Pos++];
        }

        /// <summary>[technote: Data types] vint: 7 data bits per byte, high bit = more bytes follow, little-endian; at most 10 bytes for 64 bits.</summary>
        public ulong VInt()
        {
            ulong v = 0;
            for (int i = 0; i < 10; i++)
            {
                byte b = Byte();
                ulong bits = (ulong)(b & 0x7F);
                if (i == 9 && bits > 1) throw Damaged("A RAR variable-length integer does not fit in 64 bits.");
                v |= bits << (7 * i);
                if ((b & 0x80) == 0) return v;
            }
            throw Damaged("A RAR variable-length integer is longer than 10 bytes.");
        }

        public uint UInt32()
        {
            if (Remaining < 4) throw Damaged("A RAR header ends unexpectedly.");
            var v = BinaryPrimitives.ReadUInt32LittleEndian(_b.AsSpan(Pos, 4));
            Pos += 4;
            return v;
        }

        public ulong UInt64()
        {
            if (Remaining < 8) throw Damaged("A RAR header ends unexpectedly.");
            var v = BinaryPrimitives.ReadUInt64LittleEndian(_b.AsSpan(Pos, 8));
            Pos += 8;
            return v;
        }

        public byte[] Bytes(ulong n)
        {
            if (n > (ulong)Remaining) throw Damaged("A RAR header ends unexpectedly.");
            var r = new byte[(int)n];
            Array.Copy(_b, Pos, r, 0, (int)n);
            Pos += (int)n;
            return r;
        }

        public void Skip(ulong n)
        {
            if (n > (ulong)Remaining) throw Damaged("A RAR header ends unexpectedly.");
            Pos += (int)n;
        }
    }

    // ---- parsing -----------------------------------------------------------------------------------------------------

    private static RarLister Parse(Stream stream, ZipExtractionLimits limits)
    {
        long length = stream.Length;
        stream.Position = 0;
        var sig = new byte[8];
        int got = ReadFully(stream, sig, 8);
        if (got >= 7 && sig.AsSpan(0, 7).SequenceEqual(Signature4))
            throw new Stop(ArchiveListStatus.UnsupportedVersion, "This is a RAR 4 (or older) archive; only RAR 5 is listed.");
        if (got < 8 || !sig.AsSpan().SequenceEqual(Signature5))
            throw Damaged("The data does not start with the RAR 5 signature.");

        var entries = new List<RarEntryInfo>();
        bool volume = false, solid = false, recovery = false, locked = false, sawMain = false, sawEnd = false;
        long? volumeNumber = null;
        long position = 8, headerBytes = 0;

        while (position < length)
        {
            // [technote: Archive blocks, General] Header CRC32 (uint32), Header size (vint, at most 3 bytes), then Header size bytes
            stream.Position = position;
            var fixedPart = new byte[4 + 3];
            int n = ReadFully(stream, fixedPart, (int)Math.Min(fixedPart.Length, length - position));
            if (n < 5) throw Damaged("The RAR archive is cut short inside a block header.");
            uint storedCrc = BinaryPrimitives.ReadUInt32LittleEndian(fixedPart);
            int sizeLen = 0; ulong headerSize = 0;
            while (true)
            {
                if (sizeLen >= 3 || 4 + sizeLen >= n) throw Damaged("A RAR block header has an invalid size field.");
                byte b = fixedPart[4 + sizeLen];
                headerSize |= (ulong)(b & 0x7F) << (7 * sizeLen);
                sizeLen++;
                if ((b & 0x80) == 0) break;
            }
            if (headerSize == 0) throw Damaged("A RAR block header is empty.");
            if (limits.MaxCentralDirectoryBytes is long maxH && headerSize > (ulong)maxH)
                throw new ZipLimitExceededException(ZipLimit.CentralDirectoryBytes, maxH, $"A RAR header is {headerSize} bytes, over the limit of {maxH}.");
            long headerStart = position + 4 + sizeLen;
            if (headerSize > (ulong)(length - headerStart)) throw Damaged("The RAR archive is cut short inside a block header.");
            headerBytes += 4 + sizeLen + (long)headerSize;
            if (limits.MaxCentralDirectoryBytes is long maxAll && headerBytes > maxAll)
                throw new ZipLimitExceededException(ZipLimit.CentralDirectoryBytes, maxAll, $"The RAR headers add up to more than the limit of {maxAll} bytes.");

            var body = new byte[(int)headerSize];
            stream.Position = headerStart;
            if (ReadFully(stream, body, body.Length) < body.Length) throw Damaged("The RAR archive is cut short inside a block header.");
            // [technote: Archive blocks, General] the CRC32 covers the header from the Header size field to the end of the extra area
            uint crc = Crc32.Update(0, fixedPart.AsSpan(4, sizeLen));
            crc = Crc32.Update(crc, body);
            if (crc != storedCrc) throw Damaged("A RAR block header fails its CRC-32.");

            var c = new Cursor(body, 0, body.Length);
            ulong type = c.VInt();
            ulong flags = c.VInt();
            ulong extraSize = 0, dataSize = 0;
            if ((flags & HfExtra) != 0) extraSize = c.VInt();
            if ((flags & HfData) != 0) dataSize = c.VInt();
            if (extraSize > (ulong)c.Remaining) throw Damaged("A RAR header's extra area is larger than the header.");
            int extraStart = body.Length - (int)extraSize;       // the extra area is the last part of the header
            var fieldsEnd = extraStart;

            if (type == TypeEncryption)
                throw new Stop(ArchiveListStatus.EncryptedHeaders, "The RAR headers are encrypted; the file names cannot be read without the password.");

            if (type == TypeMain)
            {
                if (sawMain) throw Damaged("The RAR archive has two main headers.");
                sawMain = true;
                var f = new Cursor(body, c.Pos, fieldsEnd);
                ulong af = f.VInt();
                volume = (af & MfVolume) != 0; solid = (af & MfSolid) != 0; recovery = (af & MfRecovery) != 0; locked = (af & MfLocked) != 0;
                if ((af & MfVolumeNumber) != 0) { ulong vn = f.VInt(); volumeNumber = vn > long.MaxValue ? long.MaxValue : (long)vn; }
            }
            else if (type == TypeFile)
            {
                if (!sawMain) throw Damaged("A RAR file header comes before the main header.");
                if (limits.MaxEntries is int maxE && entries.Count + 1 > maxE)
                    throw new ZipLimitExceededException(ZipLimit.EntryCount, maxE, $"The RAR archive has more than {maxE} entries.");
                entries.Add(ReadFileHeader(body, c.Pos, fieldsEnd, extraStart, body.Length, flags, dataSize, entries.Count, limits));
            }
            else if (type == TypeEnd)
            {
                sawEnd = true;
            }
            // service headers (CMT, QO, ACL, STM, RR) and unknown block types: not listed, skipped with their data

            long next = headerStart + (long)headerSize;
            if (dataSize > 0)
            {
                if (dataSize > (ulong)(length - next)) throw Damaged("The RAR archive is cut short inside a data area.");
                next += (long)dataSize;
            }
            position = next;
            if (sawEnd) break;
        }
        if (!sawMain) throw Damaged("The RAR archive has no main header.");
        return new RarLister(entries, volume, solid, recovery, locked, volumeNumber);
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

    private static RarEntryInfo ReadFileHeader(byte[] body, int start, int fieldsEnd, int extraStart, int extraEnd, ulong headerFlags,
        ulong dataSize, int index, ZipExtractionLimits limits)
    {
        var f = new Cursor(body, start, fieldsEnd);
        var e = new RarEntryInfo { Index = index };
        // [technote: File header and service header] order of fields after the common header: File flags, Unpacked size, Attributes,
        // mtime (if 0x0002), Data CRC32 (if 0x0004), Compression information, Host OS, Name length, Name
        ulong fileFlags = f.VInt();
        ulong unpacked = f.VInt();
        e.Attributes = f.VInt();
        uint? mtime = null;
        if ((fileFlags & FfUnixTime) != 0) mtime = f.UInt32();
        if ((fileFlags & FfCrc32) != 0) e.Crc32 = f.UInt32();
        ulong comp = f.VInt();
        ulong host = f.VInt();
        ulong nameLen = f.VInt();
        if (limits.MaxNameLength is int maxN && nameLen > (ulong)maxN * 4)
            throw new ZipLimitExceededException(ZipLimit.NameLength, maxN, $"A RAR entry name is longer than {maxN} characters.");
        var nameBytes = f.Bytes(nameLen);
        e.Name = Encoding.UTF8.GetString(nameBytes);
        e.RawName = nameBytes;
        try { _ = new UTF8Encoding(false, true).GetCharCount(nameBytes); } catch (ArgumentException) { e.HasInvalidName = true; }
        if (limits.MaxNameLength is int maxN2 && e.Name.Length > maxN2)
            throw new ZipLimitExceededException(ZipLimit.NameLength, maxN2, $"A RAR entry name is longer than {maxN2} characters.", Shorten(e.Name));

        e.IsDirectory = (fileFlags & FfDirectory) != 0;
        e.UnpackedSizeUnknown = (fileFlags & FfUnknownSize) != 0;
        e.Size = unpacked > long.MaxValue ? long.MaxValue : (long)unpacked;
        e.PackedSize = dataSize > long.MaxValue ? long.MaxValue : (long)dataSize;
        e.CompressionInfo = comp;
        // [technote: File header and service header] Compression information: 0x003f version, 0x0040 solid, 0x0380 method, 0x7c00 dictionary power
        e.CompressionVersion = (int)(comp & 0x3F);
        e.IsSolid = (comp & 0x40) != 0;
        e.Method = (int)((comp >> 7) & 0x07);
        e.DictionaryPower = (int)((comp >> 10) & 0x1F);
        e.HostOsValue = host;
        e.HostOs = host == 0 ? RarHostOs.Windows : host == 1 ? RarHostOs.Unix : RarHostOs.Other;
        e.ContinuedFromPreviousVolume = (headerFlags & HfContinuedFromPrev) != 0;
        e.ContinuesInNextVolume = (headerFlags & HfContinuesInNext) != 0;
        if (mtime is uint mt) e.LastModified = FromUnix(mt);

        // [technote: File header extra area] records: Size (vint, counted from Type), Type (vint), Data; unknown types are skipped
        var x = new Cursor(body, extraStart, extraEnd);
        while (x.Remaining > 0)
        {
            ulong size = x.VInt();
            if (size == 0 || size > (ulong)x.Remaining) throw Damaged("A RAR extra record is larger than the extra area.");
            int recEnd = x.Pos + (int)size;
            var r = new Cursor(body, x.Pos, recEnd);
            ulong rtype = r.VInt();
            switch (rtype)
            {
                case XEncryption: e.IsEncrypted = true; break;
                case XHash:
                {
                    ulong htype = r.VInt();
                    if (htype == 0 && r.Remaining == 32) e.Blake2spHash = r.Bytes(32);     // [technote: File hash record] 0x00 = BLAKE2sp, 32 bytes
                    break;
                }
                case XTime: ReadTimeRecord(r, e); break;
                case XRedirection:
                {
                    ulong rt = r.VInt();
                    e.RedirectionTypeValue = rt;
                    e.Redirection = rt >= 1 && rt <= 5 ? (RarRedirectionType)(int)rt : RarRedirectionType.Other;
                    r.VInt();                                                                // flags (0x0001: the target is a directory)
                    ulong tl = r.VInt();
                    if (tl > (ulong)r.Remaining) throw Damaged("A RAR redirection name is larger than its record.");
                    e.RedirectionTarget = Encoding.UTF8.GetString(r.Bytes(tl));
                    break;
                }
                default: break;
            }
            x.Pos = recEnd;
        }

        string name = e.Name;
        if (e.IsDirectory && !name.EndsWith('/')) name += "/";
        if (ArchivePathSafety.TryNormalize(name, out var norm, out var err))
        {
            e.NormalizedName = norm;
            if (limits.MaxPathDepth is int maxD && ArchivePathSafety.Depth(norm) > maxD)
                throw new ZipLimitExceededException(ZipLimit.PathDepth, maxD, $"Entry '{Shorten(e.Name)}' is nested deeper than {maxD} levels.", Shorten(e.Name));
        }
        else e.UnsafeReason = err;
        return e;
    }

    // [technote: File time record] Flags: 0x0001 Unix time_t (else Windows FILETIME), 0x0002 mtime, 0x0004 ctime, 0x0008 atime,
    // 0x0010 Unix nanoseconds. Times follow in the order mtime, ctime, atime; each is 4 bytes (Unix) or 8 bytes (FILETIME).
    private static void ReadTimeRecord(Cursor r, RarEntryInfo e)
    {
        ulong fl = r.VInt();
        bool unix = (fl & 0x0001) != 0;
        int width = unix ? 4 : 8;
        int count = ((fl & 0x0002) != 0 ? 1 : 0) + ((fl & 0x0004) != 0 ? 1 : 0) + ((fl & 0x0008) != 0 ? 1 : 0);
        if (r.Remaining < count * width) return;               // not what the note describes: ignore the record rather than guess
        if ((fl & 0x0002) == 0) return;
        if (unix) e.LastModified = FromUnix(r.UInt32());
        else
        {
            try { e.LastModified = new DateTimeOffset(DateTime.FromFileTimeUtc((long)r.UInt64()), TimeSpan.Zero); }
            catch (ArgumentOutOfRangeException) { }
        }
    }

    private static DateTimeOffset? FromUnix(long seconds)
    {
        try { return DateTimeOffset.FromUnixTimeSeconds(seconds); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static string Shorten(string s) => s.Length <= 200 ? s : s.Substring(0, 200) + "...";
}

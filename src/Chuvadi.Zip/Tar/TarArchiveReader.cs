using System;
using System.Buffers;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Chuvadi.Zip.Internal;

namespace Chuvadi.Zip;

/// <summary>
/// Forward-only reader for tar archives (V7, ustar, GNU and pax), written for untrusted input. A tar has no index, so the
/// reader walks the entries in order: call <see cref="GetNextEntry"/>, then optionally <see cref="OpenEntryStream"/>.
/// Moving to the next entry skips whatever was not read. Since 1.1.0.
/// </summary>
/// <remarks>
/// Every header checksum is verified, numeric fields are range-checked, extended headers are read under
/// <see cref="TarReaderOptions.MaxExtendedHeaderBytes"/>, truncation is an error (<see cref="ZipIntegrityException"/>), and
/// sparse files are refused (<see cref="ZipUnsupportedException"/>). A pax <c>g</c> (global) header is validated and ignored.
/// Nothing is written to disk except by <see cref="ExtractTo"/>, which applies the same path rules as <see cref="ZipReader"/>.
/// </remarks>
public sealed partial class TarArchiveReader : IDisposable, IAsyncDisposable
{
    private const int BlockSize = 512;

    private Stream? _input;
    private readonly bool _leaveOpen;
    private readonly TarReaderOptions _options;
    private readonly ZipExtractionLimits _limits;
    private readonly byte[] _block = new byte[BlockSize];

    private int _index;
    private long _generation;
    private bool _ended;
    private long _remaining;        // data bytes of the current entry not yet read
    private long _padding;          // bytes after the data up to the next block boundary
    private long _totalCharged;
    private bool _entryStreamOpened;

    /// <summary>Reads from <paramref name="input"/>. It must be readable; it does not need to seek.</summary>
    public TarArchiveReader(Stream input, TarReaderOptions? options = null)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
        if (!input.CanRead) throw new ArgumentException("The stream must be readable.", nameof(input));
        _options = options ?? new TarReaderOptions();
        if (_options.MaxExtendedHeaderBytes < 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxExtendedHeaderBytes must not be negative.");
        _limits = _options.Limits ?? ZipExtractionLimits.None;
        _leaveOpen = _options.LeaveOpen;
        if (_options.Compression != TarCompression.None) _input = Decompress(input);
    }

    private Stream Decompress(Stream input)
    {
        Stream source = input;
        var head = new byte[2];
        int got = 0;
        if (input.CanSeek)
        {
            long p = input.Position;
            while (got < 2) { int n = input.Read(head, got, 2 - got); if (n <= 0) break; got += n; }
            input.Position = p;
        }
        else
        {
            while (got < 2) { int n = input.Read(head, got, 2 - got); if (n <= 0) break; got += n; }
            source = new PrefixedStream(head.AsSpan(0, got).ToArray(), input);
        }
        bool gzip = got == 2 && head[0] == 0x1F && head[1] == 0x8B;
        if (!gzip)
        {
            if (_options.Compression == TarCompression.Gzip) throw new ZipFormatException("The input is not gzip data (no 1F 8B signature).");
            return input.CanSeek ? input : source;
        }
        _gzip = new GzipDecoderStream(source, new GzipReaderOptions { Limits = _limits.ForWholeStream(), LeaveOpen = _leaveOpen });
        return _gzip;
    }

    private GzipDecoderStream? _gzip;

    /// <summary>A stream that first returns some bytes already read, then the rest of the underlying stream.</summary>
    private sealed class PrefixedStream : Stream
    {
        private readonly byte[] _prefix; private int _p; private readonly Stream _inner;
        public PrefixedStream(byte[] prefix, Stream inner) { _prefix = prefix; _inner = inner; }
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] b, int o, int c)
        {
            if (c == 0) return 0;
            if (_p < _prefix.Length) { int n = Math.Min(c, _prefix.Length - _p); Array.Copy(_prefix, _p, b, o, n); _p += n; return n; }
            return _inner.Read(b, o, c);
        }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin so) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) _inner.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>After the last tar block, read the rest of a gzip layer so its CRC-32 and size are verified.</summary>
    private async ValueTask FinishInput(bool async, CancellationToken ct)
    {
        if (_gzip is null) return;
        var buf = ArrayPool<byte>.Shared.Rent(16384);
        try { while ((async ? await _gzip.ReadAsync(buf.AsMemory(), ct).ConfigureAwait(false) : _gzip.Read(buf, 0, buf.Length)) > 0) { } }
        finally { ArrayPool<byte>.Shared.Return(buf); }
    }

    /// <summary>Opens a tar file for reading. The file is closed when the reader is disposed.</summary>
    public static TarArchiveReader Open(string path, TarReaderOptions? options = null)
    {
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);
        try
        {
            var o = options is null ? new TarReaderOptions() : new TarReaderOptions { Limits = options.Limits, MaxExtendedHeaderBytes = options.MaxExtendedHeaderBytes, Compression = options.Compression, LeaveOpen = false };
            return new TarArchiveReader(fs, o);
        }
        catch { fs.Dispose(); throw; }
    }

    /// <summary>The entry returned by the last call to <see cref="GetNextEntry"/>, or null before the first call and after the end.</summary>
    public TarEntryInfo? Current { get; private set; }

    /// <summary>Moves to the next entry. Returns null at the end of the archive.</summary>
    public TarEntryInfo? GetNextEntry() => NextCore(false, default).GetAwaiter().GetResult();

    /// <summary>Async version of <see cref="GetNextEntry"/>.</summary>
    public ValueTask<TarEntryInfo?> GetNextEntryAsync(CancellationToken ct = default) => NextCore(true, ct);

    /// <summary>
    /// Opens the data of the current entry as a read-only stream of exactly <see cref="TarEntryInfo.Size"/> bytes. It becomes
    /// invalid when you move to the next entry. It can be opened once per entry.
    /// </summary>
    public Stream OpenEntryStream()
    {
        var e = Current ?? throw new InvalidOperationException("There is no current entry. Call GetNextEntry first.");
        if (_entryStreamOpened) throw new InvalidOperationException("The data of this entry was already opened.");
        _entryStreamOpened = true;
        return new TarEntryStream(this, e);
    }

    /// <summary>Reads the whole data of the current entry into memory. Subject to <see cref="ZipExtractionLimits.MaxEntryBytes"/>.</summary>
    public byte[] ReadCurrentBytes()
    {
        var e = Current ?? throw new InvalidOperationException("There is no current entry. Call GetNextEntry first.");
        if (e.Size > Array.MaxLength) throw new ZipLimitExceededException(ZipLimit.EntryBytes, Array.MaxLength, $"Entry '{e.Name}' is too large for one array.", e.Name);
        using var s = OpenEntryStream();
        var result = new byte[e.Size];
        int got = 0;
        while (got < result.Length)
        {
            int n = s.Read(result, got, result.Length - got);
            if (n <= 0) throw new ZipIntegrityException($"Entry '{e.Name}' is cut short.", e.Name);
            got += n;
        }
        return result;
    }

    public void Dispose()
    {
        var s = _input;
        if (s is null) return;
        _input = null;
        Current = null;
        if (!_leaveOpen) s.Dispose();
    }

    public ValueTask DisposeAsync() { Dispose(); return default; }

    private Stream Input => _input ?? throw new ObjectDisposedException(nameof(TarArchiveReader));

    // ---- reading ------------------------------------------------------------------------------------------------

    private async ValueTask<int> ReadSome(byte[] buf, int off, int count, bool async, CancellationToken ct)
        => async ? await Input.ReadAsync(buf.AsMemory(off, count), ct).ConfigureAwait(false) : Input.Read(buf, off, count);

    private async ValueTask<int> ReadFully(byte[] buf, int off, int count, bool async, CancellationToken ct)
    {
        int got = 0;
        while (got < count)
        {
            int n = await ReadSome(buf, off + got, count - got, async, ct).ConfigureAwait(false);
            if (n <= 0) break;
            got += n;
        }
        return got;
    }

    private async ValueTask Skip(long count, bool async, CancellationToken ct)
    {
        if (count <= 0) return;
        var s = Input;
        if (s.CanSeek)
        {
            long left = s.Length - s.Position;
            if (count > left) throw new ZipIntegrityException("The archive is cut short.");
            s.Seek(count, SeekOrigin.Current);
            return;
        }
        var buf = ArrayPool<byte>.Shared.Rent((int)Math.Min(count, 65536));
        try
        {
            while (count > 0)
            {
                int n = await ReadSome(buf, 0, (int)Math.Min(count, buf.Length), async, ct).ConfigureAwait(false);
                if (n <= 0) throw new ZipIntegrityException("The archive is cut short.");
                count -= n;
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buf); }
    }

    // ---- entry stepping -------------------------------------------------------------------------------------------

    private async ValueTask<TarEntryInfo?> NextCore(bool async, CancellationToken ct)
    {
        _ = Input;
        if (_ended) return null;

        _generation++;
        Current = null;
        if (_remaining + _padding > 0)
        {
            long skip = _remaining + _padding;
            _remaining = 0; _padding = 0;
            await Skip(skip, async, ct).ConfigureAwait(false);
        }
        _entryStreamOpened = false;

        string? longName = null, longLink = null;
        string? paxPath = null, paxLink = null, paxUname = null, paxGname = null;
        long? paxSize = null, paxUid = null, paxGid = null;
        DateTimeOffset? paxMtime = null;

        while (true)
        {
            int got = await ReadFully(_block, 0, BlockSize, async, ct).ConfigureAwait(false);
            if (got == 0) { _ended = true; var pend = NoPending(longName, longLink, paxPath, paxLink, paxSize); await FinishInput(async, ct).ConfigureAwait(false); return pend; }   // clean end without end blocks
            if (got < BlockSize) throw new ZipIntegrityException("The archive is cut short inside a header block.");

            if (IsZeroBlock(_block)) { _ended = true; var pend = NoPending(longName, longLink, paxPath, paxLink, paxSize); await FinishInput(async, ct).ConfigureAwait(false); return pend; }
            VerifyChecksum(_block);

            char type = (char)_block[156];
            long size = ParseNumber(_block, 124, 12, "size");

            switch (type)
            {
                case 'x':
                case 'g':
                {
                    var payload = await ReadExtension(size, async, ct).ConfigureAwait(false);
                    if (type == 'x') ParsePax(payload, ref paxPath, ref paxLink, ref paxSize, ref paxMtime, ref paxUid, ref paxGid, ref paxUname, ref paxGname);
                    else CheckGlobalPax(payload);
                    continue;
                }
                case 'L':
                case 'K':
                {
                    var payload = await ReadExtension(size, async, ct).ConfigureAwait(false);
                    int n = Array.IndexOf(payload, (byte)0);
                    string text = Encoding.UTF8.GetString(payload, 0, n < 0 ? payload.Length : n);
                    if (type == 'L') longName = text; else longLink = text;
                    continue;
                }
                case 'S':
                    throw new ZipUnsupportedException("The archive contains a sparse file (tar type 'S'). Sparse files are not supported.");
            }

            var info = new TarEntryInfo { Index = _index, Generation = _generation, TypeFlag = type == '\0' ? '0' : type };
            if (paxSize is long ps) size = ps;
            switch (type)
            {
                case '\0': case '0': case '7': info.EntryType = TarEntryType.File; break;
                case '5': info.EntryType = TarEntryType.Directory; break;
                case '2': info.EntryType = TarEntryType.SymbolicLink; break;
                case '1': info.EntryType = TarEntryType.HardLink; break;
                case '3': info.EntryType = TarEntryType.CharacterDevice; break;
                case '4': info.EntryType = TarEntryType.BlockDevice; break;
                case '6': info.EntryType = TarEntryType.Fifo; break;
                default: info.EntryType = TarEntryType.Other; break;
            }
            // links, directories and devices carry no data whatever the size field says (POSIX and GNU tar both ignore it)
            bool hasData = info.EntryType == TarEntryType.File || info.EntryType == TarEntryType.Other;
            info.Size = hasData ? size : 0;

            bool ustar = Matches(_block, 257, "ustar\0") && _block[263] == (byte)'0' && _block[264] == (byte)'0';
            bool gnu = Matches(_block, 257, "ustar ");
            string name = ReadString(_block, 0, 100);
            if (ustar)
            {
                string prefix = ReadString(_block, 345, 155);
                if (prefix.Length > 0) name = prefix + "/" + name;
            }
            string link = ReadString(_block, 157, 100);
            info.Name = paxPath ?? longName ?? name;
            info.LinkName = info.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink ? (paxLink ?? longLink ?? link) : null;
            info.Mode = (int)(ParseNumber(_block, 100, 8, "mode") & 0xFFF);
            info.UserId = paxUid ?? ParseNumber(_block, 108, 8, "uid");
            info.GroupId = paxGid ?? ParseNumber(_block, 116, 8, "gid");
            info.UserName = paxUname ?? (ustar || gnu ? ReadString(_block, 265, 32) : null);
            info.GroupName = paxGname ?? (ustar || gnu ? ReadString(_block, 297, 32) : null);
            info.LastModified = paxMtime ?? FromUnix(ParseNumber(_block, 136, 12, "mtime"));

            Classify(info);
            ApplyEntryLimits(info);

            _index++;
            _remaining = info.Size;
            _padding = (BlockSize - (info.Size % BlockSize)) % BlockSize;
            Current = info;
            return info;
        }
    }

    // An extended header followed by the end of the archive is damage, not an end.
    private static TarEntryInfo? NoPending(string? a, string? b, string? c, string? d, long? e)
    {
        if (a != null || b != null || c != null || d != null || e != null)
            throw new ZipIntegrityException("The archive ends after an extended header, before the entry it describes.");
        return null;
    }

    private static void Classify(TarEntryInfo info)
    {
        string name = info.Name;
        if (info.IsDirectory && !name.EndsWith('/')) name += "/";
        if (PathSafety.TryNormalize(name, out var norm, out _, out var err)) info.NormalizedName = norm;
        else info.UnsafeReason = err;
    }

    private void ApplyEntryLimits(TarEntryInfo info)
    {
        var l = _limits;
        if (l.MaxEntries is int maxE && _index + 1 > maxE)
            throw new ZipLimitExceededException(ZipLimit.EntryCount, maxE, $"Archive has more than {maxE} entries.");
        if (l.MaxNameLength is int maxN && info.Name.Length > maxN)
            throw new ZipLimitExceededException(ZipLimit.NameLength, maxN, $"An entry name is longer than {maxN} characters.", Trim(info.Name));
        if (l.MaxPathDepth is int maxD && info.NormalizedName is string nn && PathSafety.Depth(nn) > maxD)
            throw new ZipLimitExceededException(ZipLimit.PathDepth, maxD, $"Entry '{Trim(info.Name)}' is nested deeper than {maxD} levels.", Trim(info.Name));
        if (l.MaxEntryBytes is long maxB && info.Size > maxB)
            throw new ZipLimitExceededException(ZipLimit.EntryBytes, maxB, $"Entry '{Trim(info.Name)}' declares {info.Size} bytes, over the limit of {maxB}.", Trim(info.Name));
    }

    private static string Trim(string s) => s.Length <= 200 ? s : s.Substring(0, 200) + "...";

    internal void Charge(long bytes)
    {
        if (_limits.MaxTotalBytes is long max)
        {
            _totalCharged += bytes;
            if (_totalCharged > max)
                throw new ZipLimitExceededException(ZipLimit.TotalBytes, max, $"The archive produced more than {max} bytes in total.");
        }
    }

    private async ValueTask<byte[]> ReadExtension(long size, bool async, CancellationToken ct)
    {
        if (size > _options.MaxExtendedHeaderBytes)
            throw new ZipLimitExceededException(ZipLimit.ExtendedHeaderBytes, _options.MaxExtendedHeaderBytes,
                $"A tar extended header declares {size} bytes, over the limit of {_options.MaxExtendedHeaderBytes}.");
        // grow as data arrives, so a tiny input that claims the cap never allocates the cap
        var ms = new MemoryStream();
        var chunk = new byte[(int)Math.Max(1, Math.Min(size, 16384))];
        long left = size;
        while (left > 0)
        {
            int n = await ReadSome(chunk, 0, (int)Math.Min(left, chunk.Length), async, ct).ConfigureAwait(false);
            if (n <= 0) throw new ZipIntegrityException("The archive is cut short inside an extended header.");
            ms.Write(chunk, 0, n);
            left -= n;
        }
        await Skip((BlockSize - (size % BlockSize)) % BlockSize, async, ct).ConfigureAwait(false);
        return ms.ToArray();
    }

    // ---- header fields ------------------------------------------------------------------------------------------

    private static bool IsZeroBlock(byte[] b)
    {
        for (int i = 0; i < BlockSize; i++) if (b[i] != 0) return false;
        return true;
    }

    private static bool Matches(byte[] b, int off, string ascii)
    {
        for (int i = 0; i < ascii.Length; i++) if (b[off + i] != (byte)ascii[i]) return false;
        return true;
    }

    private static string ReadString(byte[] b, int off, int len)
    {
        int n = 0;
        while (n < len && b[off + n] != 0) n++;
        return n == 0 ? "" : Encoding.UTF8.GetString(b, off, n);
    }

    private static void VerifyChecksum(byte[] b)
    {
        long stored = ParseNumber(b, 148, 8, "checksum");
        long unsignedSum = 0, signedSum = 0;
        for (int i = 0; i < BlockSize; i++)
        {
            byte v = (i >= 148 && i < 156) ? (byte)' ' : b[i];
            unsignedSum += v;
            signedSum += (sbyte)v;
        }
        if (stored != unsignedSum && stored != signedSum)
            throw new ZipFormatException("A tar header fails its checksum. The input is not a tar archive, or it is damaged.");
    }

    /// <summary>Octal (space/NUL padded) or GNU base-256. Throws on anything else, on a negative value, or on one that does not fit.</summary>
    internal static long ParseNumber(byte[] b, int off, int len, string field)
    {
        byte first = b[off];
        if ((first & 0x80) != 0)
        {
            if ((first & 0x40) != 0) throw new ZipFormatException($"A tar header has a negative {field}.");
            ulong v = (ulong)(first & 0x3F);
            for (int i = 1; i < len; i++)
            {
                if (v > (ulong)(long.MaxValue >> 8)) throw new ZipFormatException($"A tar header has a {field} that is too large.");
                v = (v << 8) | b[off + i];
            }
            return (long)v;
        }
        int p = off, end = off + len;
        while (p < end && (b[p] == ' ' || b[p] == 0)) p++;
        long r = 0;
        int digits = 0;
        while (p < end && b[p] >= '0' && b[p] <= '7')
        {
            if (r > (long.MaxValue >> 3)) throw new ZipFormatException($"A tar header has a {field} that is too large.");
            r = (r << 3) | (long)(b[p] - '0');
            p++; digits++;
        }
        while (p < end && (b[p] == ' ' || b[p] == 0)) p++;
        if (p != end) throw new ZipFormatException($"A tar header has an unreadable {field} field.");
        return digits == 0 ? 0 : r;
    }

    private static DateTimeOffset FromUnix(long seconds)
    {
        try { return DateTimeOffset.FromUnixTimeSeconds(seconds); }
        catch (ArgumentOutOfRangeException) { return DateTimeOffset.UnixEpoch; }
    }

    // ---- pax -----------------------------------------------------------------------------------------------------

    private static void ParsePax(byte[] data, ref string? path, ref string? link, ref long? size, ref DateTimeOffset? mtime,
        ref long? uid, ref long? gid, ref string? uname, ref string? gname)
    {
        int pos = 0;
        while (pos < data.Length)
        {
            // "<len> <key>=<value>\n", where len counts the whole record including itself
            int sp = pos, len = 0, digits = 0;
            while (sp < data.Length && data[sp] >= '0' && data[sp] <= '9')
            {
                if (++digits > 9) throw new ZipFormatException("A pax extended header has an invalid record length.");
                len = len * 10 + (data[sp] - '0');
                sp++;
            }
            if (digits == 0 || sp >= data.Length || data[sp] != ' ' || len < sp - pos + 4 || pos + len > data.Length || data[pos + len - 1] != '\n')
                throw new ZipFormatException("A pax extended header has an invalid record.");
            int kvStart = sp + 1, kvEnd = pos + len - 1;
            int eq = Array.IndexOf(data, (byte)'=', kvStart, kvEnd - kvStart);
            if (eq < 0) throw new ZipFormatException("A pax extended header has a record without '='.");
            string key = Encoding.UTF8.GetString(data, kvStart, eq - kvStart);
            string val = Encoding.UTF8.GetString(data, eq + 1, kvEnd - eq - 1);
            switch (key)
            {
                case "path": path = val; break;
                case "linkpath": link = val; break;
                case "uname": uname = val; break;
                case "gname": gname = val; break;
                case "size": size = ParseDecimal(val, key); break;
                case "uid": uid = ParseDecimal(val, key); break;
                case "gid": gid = ParseDecimal(val, key); break;
                case "mtime": mtime = ParseTime(val); break;
                default:
                    if (key.StartsWith("GNU.sparse.", StringComparison.Ordinal))
                        throw new ZipUnsupportedException("The archive contains a sparse file (pax GNU.sparse). Sparse files are not supported.");
                    break;      // atime, ctime, comment, vendor keys: not needed
            }
            pos += len;
        }
    }

    private static void CheckGlobalPax(byte[] data)
    {
        string? path = null, link = null, un = null, gn = null;
        long? size = null, uid = null, gid = null;
        DateTimeOffset? mt = null;
        ParsePax(data, ref path, ref link, ref size, ref mt, ref uid, ref gid, ref un, ref gn);   // validates and rejects sparse; values are not applied
    }

    private static long ParseDecimal(string s, string key)
    {
        if (s.Length == 0 || s.Length > 18) throw new ZipFormatException($"A pax '{key}' value is invalid.");
        long r = 0;
        foreach (char c in s)
        {
            if (c < '0' || c > '9') throw new ZipFormatException($"A pax '{key}' value is invalid.");
            r = r * 10 + (c - '0');
        }
        return r;
    }

    private static DateTimeOffset ParseTime(string s)
    {
        int dot = s.IndexOf('.');
        string whole = dot < 0 ? s : s.Substring(0, dot);
        bool neg = whole.StartsWith('-');
        if (neg) whole = whole.Substring(1);
        long secs = ParseDecimal(whole.Length == 0 ? "0" : whole, "mtime");
        return FromUnix(neg ? -secs : secs);
    }

    // ---- entry data ---------------------------------------------------------------------------------------------

    private sealed class TarEntryStream : Stream
    {
        private readonly TarArchiveReader _owner;
        private readonly TarEntryInfo _entry;
        public TarEntryStream(TarArchiveReader owner, TarEntryInfo entry) { _owner = owner; _entry = entry; }

        private void Check()
        {
            if (_owner._input is null) throw new ObjectDisposedException(nameof(TarArchiveReader));
            if (_entry.Generation != _owner._generation)
                throw new InvalidOperationException("The reader has moved on to another entry; this stream is no longer valid.");
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _entry.Size;
        public override long Position { get => _entry.Size - _owner._remaining; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (buffer is null) throw new ArgumentNullException(nameof(buffer));
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            Check();
            if (_owner._remaining == 0 || buffer.IsEmpty) return 0;
            int want = (int)Math.Min(buffer.Length, _owner._remaining);
            return After(_owner.Input.Read(buffer.Slice(0, want)));
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            Check();
            if (_owner._remaining == 0 || buffer.IsEmpty) return 0;
            int want = (int)Math.Min(buffer.Length, _owner._remaining);
            return After(await _owner.Input.ReadAsync(buffer.Slice(0, want), ct).ConfigureAwait(false));
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
            => ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

        private int After(int n)
        {
            if (n <= 0) throw new ZipIntegrityException($"Entry '{_entry.Name}' is cut short: the archive ends inside its data.", _entry.Name);
            _owner._remaining -= n;
            _owner.Charge(n);
            return n;
        }
    }
}

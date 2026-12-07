using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Chuvadi.Zip.Compression;
using Chuvadi.Zip.Internal;

namespace Chuvadi.Zip;

/// <summary>
/// Reads gzip data (RFC 1952) from a stream and yields the decompressed bytes. It decodes with its own inflater, so it can say
/// where each member ends: the CRC-32 and size of every member are checked, input that ends early is a
/// <see cref="ZipIntegrityException"/>, members are counted, header fields are capped, zero padding after the last member is
/// accepted, and any other trailing bytes are an error unless <see cref="GzipReaderOptions.AllowTrailingData"/> is set.
/// The same <see cref="ZipExtractionLimits"/> as zip apply. Since 1.1.0.
/// </summary>
/// <remarks>
/// The stream is forward-only. <c>ReadAsync</c> completes synchronously (the decoder reads its input with blocking reads), so
/// avoid it on a network stream you cannot afford to block on. Read to the end to have the last member's trailer verified:
/// stopping early verifies nothing about the data not read.
/// </remarks>
public sealed class GzipDecoderStream : Stream
{
    private Stream? _input;
    private readonly bool _leaveOpen;
    private readonly GzipReaderOptions _options;
    private readonly ZipExtractionLimits _limits;
    private readonly ByteSource _src;
    private readonly Inflater _inflater;

    private bool _inMember, _done;
    private int _members;
    private uint _crc;
    private long _memberOut, _totalOut;
    private string? _name, _comment;
    private byte[]? _extra;
    private DateTimeOffset? _mtime;
    private int _os = -1;

    /// <summary>Reads gzip data from <paramref name="input"/>, which must be readable. It does not need to seek.</summary>
    public GzipDecoderStream(Stream input, GzipReaderOptions? options = null)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
        if (!input.CanRead) throw new ArgumentException("The stream must be readable.", nameof(input));
        _options = options ?? new GzipReaderOptions();
        if (_options.MaxMembers < 1) throw new ArgumentOutOfRangeException(nameof(options), "MaxMembers must be at least 1.");
        if (_options.MaxHeaderFieldBytes < 0 || _options.MaxPaddingBytes < 0) throw new ArgumentOutOfRangeException(nameof(options), "Header and padding caps must not be negative.");
        _limits = _options.Limits;
        _leaveOpen = _options.LeaveOpen;
        _src = new ByteSource(input);
        _inflater = new Inflater(_src);
    }

    /// <summary>File name from the first member's header (decoded as ISO 8859-1, as RFC 1952 says), or null.</summary>
    public string? Name => _name;
    /// <summary>Comment from the first member's header, or null.</summary>
    public string? Comment => _comment;
    /// <summary>Extra field of the first member's header, or null.</summary>
    public byte[]? ExtraField => _extra;
    /// <summary>Modification time from the first member's header, or null when it is 0 (not set).</summary>
    public DateTimeOffset? LastModified => _mtime;
    /// <summary>The OS byte of the first member's header (3 = Unix, 0 = FAT, 11 = NTFS, 255 = unknown), or -1 before it is read.</summary>
    public int OperatingSystem => _os;
    /// <summary>Members read so far (a normal gzip file has one).</summary>
    public int MemberCount => _members;
    /// <summary>Compressed bytes taken from the input so far.</summary>
    public long CompressedBytesRead => _src.Consumed;
    /// <summary>Decompressed bytes produced so far.</summary>
    public long BytesProduced => _totalOut;

    /// <summary>True when the first two bytes are the gzip magic number (1F 8B).</summary>
    public static bool HasGzipMagic(ReadOnlySpan<byte> data) => data.Length >= 2 && data[0] == 0x1F && data[1] == 0x8B;

    public override bool CanRead => _input is not null;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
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
        if (_input is null) throw new ObjectDisposedException(nameof(GzipDecoderStream));
        if (buffer.IsEmpty) return 0;
        while (true)
        {
            if (_done) return 0;
            if (!_inMember)
            {
                if (!BeginMember()) { _done = true; return 0; }
                _inMember = true;
            }
            int n = _inflater.Read(buffer);
            if (n > 0)
            {
                _crc = Crc32.Update(_crc, buffer.Slice(0, n));
                _memberOut += n;
                _totalOut += n;
                CheckLimits();
                return n;
            }
            if (_inflater.Finished) { EndMember(); _inMember = false; continue; }
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<int>(cancellationToken);
        try { return Task.FromResult(Read(buffer, offset, count)); }
        catch (Exception ex) { return Task.FromException<int>(ex); }
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested) return ValueTask.FromCanceled<int>(cancellationToken);
        try { return new ValueTask<int>(Read(buffer.Span)); }
        catch (Exception ex) { return ValueTask.FromException<int>(ex); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _input is not null)
        {
            var s = _input;
            _input = null;
            if (!_leaveOpen) s.Dispose();
        }
        base.Dispose(disposing);
    }

    // ---- limits ---------------------------------------------------------------------------------------------------------

    private void CheckLimits()
    {
        var l = _limits;
        if (l.MaxEntryBytes is long me && _totalOut > me)
            throw new ZipLimitExceededException(ZipLimit.EntryBytes, me, $"The gzip data produced more than the limit of {me} bytes.");
        if (l.MaxTotalBytes is long mt && _totalOut > mt)
            throw new ZipLimitExceededException(ZipLimit.TotalBytes, mt, $"The gzip data produced more than {mt} bytes in total.");
        if (_totalOut > ZipExtractionLimits.RatioFloorBytes)
        {
            long consumed = Math.Max(1, _src.Consumed);
            double r = (double)_totalOut / consumed;
            if (l.MaxCompressionRatio is double mr && r > mr)
                throw new ZipLimitExceededException(ZipLimit.CompressionRatio, (long)mr, $"The gzip data has a compression ratio of {r:F0}:1, exceeding the limit of {mr:F0}:1.");
            if (l.MaxTotalCompressionRatio is double tr && r > tr)
                throw new ZipLimitExceededException(ZipLimit.TotalCompressionRatio, (long)tr, $"The gzip data has a compression ratio of {r:F0}:1, exceeding the limit of {tr:F0}:1.");
        }
    }

    // ---- members --------------------------------------------------------------------------------------------------------

    private uint _hdrCrc;

    private int HeaderByte()
    {
        int b = _src.ReadByte();
        if (b < 0) throw new ZipIntegrityException("The gzip header is cut short.");
        Span<byte> one = stackalloc byte[1];
        one[0] = (byte)b;
        _hdrCrc = Crc32.Update(_hdrCrc, one);
        return b;
    }

    /// <summary>Reads the next member's header. Returns false at the clean end of the data.</summary>
    private bool BeginMember()
    {
        int b0 = _src.ReadByte();
        if (b0 < 0)
        {
            if (_members == 0) throw new ZipFormatException("The data is empty; it is not gzip.");
            return false;
        }
        if (_members == 0)
        {
            int b1 = _src.ReadByte();
            if (b0 != 0x1F || b1 != 0x8B) throw new ZipFormatException("The data does not start with the gzip signature (1F 8B).");
        }
        else
        {
            // after a member: another member, zero padding to the end, or trailing bytes
            if (b0 == 0x1F)
            {
                int b1 = _src.ReadByte();
                if (b1 < 0) throw new ZipIntegrityException("The gzip data is cut short inside the signature of the next member.");
                if (b1 != 0x8B) return Trailing();
            }
            else if (b0 == 0)
            {
                long zeros = 1;
                int b;
                while ((b = _src.ReadByte()) >= 0)
                {
                    if (b != 0) return Trailing();
                    if (++zeros > _options.MaxPaddingBytes)
                        throw new ZipFormatException($"The gzip data is followed by more than {_options.MaxPaddingBytes} bytes of zero padding.");
                }
                return false;
            }
            else return Trailing();
        }

        if (_members + 1 > _options.MaxMembers)
            throw new ZipLimitExceededException(ZipLimit.MemberCount, _options.MaxMembers, $"The gzip data has more than {_options.MaxMembers} members.");

        // header: ID1 ID2 already read; the header CRC (FHCRC) covers every header byte from ID1
        _hdrCrc = Crc32.Update(0, new byte[] { 0x1F, 0x8B });
        int cm = HeaderByte();
        int flg = HeaderByte();
        if (cm != 8) throw new ZipUnsupportedException($"The gzip data uses compression method {cm}; only 8 (deflate) is supported.");
        if ((flg & 0xE0) != 0) throw new ZipFormatException("The gzip header has reserved flag bits set.");
        uint mtime = (uint)(HeaderByte() | HeaderByte() << 8 | HeaderByte() << 16 | HeaderByte() << 24);
        HeaderByte();                       // XFL
        int os = HeaderByte();

        byte[]? extra = null;
        if ((flg & 4) != 0)
        {
            int xlen = HeaderByte() | HeaderByte() << 8;
            if (xlen > _options.MaxHeaderFieldBytes)
                throw new ZipLimitExceededException(ZipLimit.HeaderFieldBytes, _options.MaxHeaderFieldBytes, $"A gzip extra field of {xlen} bytes is over the limit of {_options.MaxHeaderFieldBytes}.");
            extra = new byte[xlen];
            for (int i = 0; i < xlen; i++) extra[i] = (byte)HeaderByte();
        }
        string? name = (flg & 8) != 0 ? ReadZeroTerminated("name", _limits.MaxNameLength) : null;
        string? comment = (flg & 16) != 0 ? ReadZeroTerminated("comment", null) : null;
        if ((flg & 2) != 0)
        {
            uint expected = _hdrCrc & 0xFFFF;
            int stored = _src.ReadByte() | _src.ReadByte() << 8;
            if (stored < 0 || stored != (int)expected)
                throw new ZipIntegrityException("The gzip header fails its CRC-16.");
        }
        _members++;
        if (_members == 1)
        {
            _name = name; _comment = comment; _extra = extra; _os = os;
            _mtime = mtime == 0 ? null : DateTimeOffset.FromUnixTimeSeconds(mtime);
        }
        _inflater.Reset();
        _crc = 0;
        _memberOut = 0;
        return true;
    }

    private bool Trailing()
    {
        if (_options.AllowTrailingData) return false;
        throw new ZipFormatException("The gzip data is followed by bytes that are neither padding nor another gzip member.");
    }

    private string ReadZeroTerminated(string what, int? nameCharLimit)
    {
        var sb = new StringBuilder();
        while (true)
        {
            int b = HeaderByte();
            if (b == 0) break;
            sb.Append((char)b);                                   // ISO 8859-1
            if (sb.Length > _options.MaxHeaderFieldBytes)
                throw new ZipLimitExceededException(ZipLimit.HeaderFieldBytes, _options.MaxHeaderFieldBytes, $"A gzip {what} is longer than the limit of {_options.MaxHeaderFieldBytes} bytes.");
            if (nameCharLimit is int max && sb.Length > max)
                throw new ZipLimitExceededException(ZipLimit.NameLength, max, $"The gzip file name is longer than {max} characters.");
        }
        return sb.ToString();
    }

    private void EndMember()
    {
        Span<byte> t = stackalloc byte[8];
        if (_src.Read(t) < 8) throw new ZipIntegrityException("The gzip data is cut short before the end of a member.");
        uint crc = (uint)(t[0] | t[1] << 8 | t[2] << 16 | t[3] << 24);
        uint isize = (uint)(t[4] | t[5] << 8 | t[6] << 16 | t[7] << 24);
        if (crc != _crc) throw new ZipIntegrityException("A gzip member fails its CRC-32.");
        if (isize != (uint)(_memberOut & 0xFFFFFFFF)) throw new ZipIntegrityException("A gzip member's size does not match its header.");
    }
}

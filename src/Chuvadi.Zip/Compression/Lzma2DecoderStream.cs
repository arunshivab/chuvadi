using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Chuvadi.Zip.Compression;

/// <summary>
/// Decoder for raw LZMA2 data (the chunked container around LZMA used by 7z and xz). Written from the public LZMA2
/// description (chunk header layout) and built on <see cref="LzmaDecoderStream"/>. Every chunk is read whole (at most 64 KiB
/// packed, 2 MiB unpacked), the range coder must finish exactly at the end of its chunk, and a match cannot run past it.
/// Damaged or truncated input becomes <see cref="ZipFormatException"/> / <see cref="ZipIntegrityException"/>. Like LZMA, LZMA2
/// has no checksum of its own, so check a CRC around it. Since 1.2.0.
/// </summary>
public sealed class Lzma2DecoderStream : Stream
{
    /// <summary>The length of the LZMA2 properties: one byte that encodes the dictionary size.</summary>
    public const int PropertiesLength = 1;

    private Stream? _input;
    private readonly bool _leaveOpen;
    private readonly long _declared;
    private readonly long? _maxOutput;
    private readonly LzmaDecoderStream _engine;
    private readonly byte[] _chunk = new byte[65536];

    private bool _needDictReset = true, _needProps = true, _ended;
    private enum Mode { None, Raw, Lzma }
    private Mode _mode;
    private int _rawLeft;

    /// <summary>
    /// Creates a decoder. <paramref name="properties"/> is the one property byte (the dictionary size, 0 to 40).
    /// <paramref name="uncompressedSize"/> is the declared output size, or -1 when unknown (the data must then end with the
    /// LZMA2 end byte).
    /// </summary>
    public Lzma2DecoderStream(Stream input, ReadOnlySpan<byte> properties, long uncompressedSize = -1, LzmaDecoderOptions? options = null)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (!input.CanRead) throw new ArgumentException("The stream must be readable.", nameof(input));
        if (properties.Length != PropertiesLength) throw new ArgumentException("LZMA2 properties must be exactly 1 byte.", nameof(properties));
        if (uncompressedSize < -1) throw new ArgumentOutOfRangeException(nameof(uncompressedSize));
        options ??= new LzmaDecoderOptions();
        int b = properties[0];
        if (b > 40) throw new ZipFormatException("The LZMA2 dictionary size byte is invalid.");
        long dict = b == 40 ? 0xFFFFFFFFL : (long)(2 | (b & 1)) << (b / 2 + 11);
        _declared = uncompressedSize;
        _maxOutput = options.MaxOutputBytes;
        _engine = new LzmaDecoderStream(dict, uncompressedSize, options);
        _input = input;
        _leaveOpen = options.LeaveOpen;
    }

    public override bool CanRead => _input is not null;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => _engine.TotalProduced; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (buffer is null) throw new ArgumentNullException(nameof(buffer));
        return Read(buffer.AsSpan(offset, count));
    }

    /// <summary>Decoding is CPU-bound and reads the input synchronously; this completes synchronously.</summary>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested) return ValueTask.FromCanceled<int>(cancellationToken);
        try { return new ValueTask<int>(Read(buffer.Span)); }
        catch (Exception ex) { return ValueTask.FromException<int>(ex); }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(Span<byte> dest)
    {
        if (_input is null) throw new ObjectDisposedException(nameof(Lzma2DecoderStream));
        int written = 0;
        while (written < dest.Length)
        {
            if (_ended) break;
            if (_declared >= 0 && _engine.TotalProduced >= _declared) { FinishDeclared(); break; }
            if (_mode == Mode.None)
            {
                if (!BeginChunk()) { _ended = true; break; }
            }
            long room = _declared >= 0 ? _declared - _engine.TotalProduced : long.MaxValue;
            int want = (int)Math.Min(dest.Length - written, room);

            if (_mode == Mode.Raw)
            {
                int n = Math.Min(want, _rawLeft);
                if (_maxOutput is long mo && _engine.TotalProduced + n > mo) throw Limit(mo);
                FillExactly(dest.Slice(written, n));
                _engine.Lzma2AppendRaw(dest.Slice(written, n));
                written += n; _rawLeft -= n;
                if (_rawLeft == 0) _mode = Mode.None;
            }
            else
            {
                int n = _engine.Read(dest.Slice(written, want));
                written += n;
                if (_engine.Lzma2ChunkDone) { _engine.Lzma2EndChunk(); _mode = Mode.None; }
                else if (n == 0) throw new ZipIntegrityException("The LZMA2 data ends inside a chunk.");
            }
            // The declared size was just reached: check the end now, in this very Read, so a caller that reads exactly that many
            // bytes and stops still learns about a damaged stream (1.2.0).
            if (_declared >= 0 && _engine.TotalProduced >= _declared) FinishDeclared();
        }
        return written;
    }

    /// <summary>
    /// Called once the declared number of bytes has been produced. The stream must be at the end of a chunk and the next byte must
    /// be the end byte; anything else means the data is longer than declared or damaged.
    /// </summary>
    private void FinishDeclared()
    {
        if (_ended) return;
        if (_mode != Mode.None)
            throw new ZipIntegrityException($"The LZMA2 data continues past the declared size of {_declared} bytes.");
        int control = _input!.ReadByte();
        if (control < 0) throw new ZipIntegrityException("The LZMA2 data is cut short (no end byte).");
        if (control != 0)
            throw new ZipIntegrityException($"The LZMA2 data continues past the declared size of {_declared} bytes (no end byte after it).");
        _ended = true;
    }

    /// <summary>Reads the next chunk header. Returns false at the end byte.</summary>
    private bool BeginChunk()
    {
        int control = _input!.ReadByte();
        if (control < 0) throw new ZipIntegrityException("The LZMA2 data is cut short (no end byte).");
        if (control == 0)
        {
            if (_declared >= 0 && _engine.TotalProduced < _declared)
                throw new ZipIntegrityException($"The LZMA2 data ends after {_engine.TotalProduced} bytes, but {_declared} were declared.");
            return false;
        }
        if (control >= 0xE0 || control == 1) _needProps = true;     // a dictionary reset: it takes effect below
        else if (_needDictReset) throw new ZipFormatException("The LZMA2 data does not start with a dictionary reset.");

        if (control < 0x80)
        {
            if (control > 2) throw new ZipFormatException("The LZMA2 data has an invalid chunk control byte.");
            int size = ((NextInputByte() << 8) | NextInputByte()) + 1;
            if (control == 1) { _engine.Lzma2ResetDictionary(); _needDictReset = false; }
            _rawLeft = size; _mode = Mode.Raw;
            return true;
        }

        long unpacked = (((long)(control & 0x1F) << 16) | ((long)NextInputByte() << 8) | (long)NextInputByte()) + 1;
        int packed = ((NextInputByte() << 8) | NextInputByte()) + 1;
        int reset = (control >> 5) & 3;
        if (control >= 0xE0) { _engine.Lzma2ResetDictionary(); _needDictReset = false; }
        if (reset >= 2)
        {
            _engine.Lzma2SetProperties(NextInputByte());
            _needProps = false;
        }
        else if (_needProps) throw new ZipFormatException("The LZMA2 data has an LZMA chunk before its properties.");
        if (reset >= 1) _engine.Lzma2ResetState();
        FillExactly(_chunk.AsSpan(0, packed));
        _engine.Lzma2BeginChunk(_chunk, packed, unpacked);
        _mode = Mode.Lzma;
        return true;
    }

    private int NextInputByte()
    {
        int b = _input!.ReadByte();
        if (b < 0) throw new ZipIntegrityException("The LZMA2 data is cut short.");
        return b;
    }

    private void FillExactly(Span<byte> dest)
    {
        int got = 0;
        while (got < dest.Length)
        {
            int n = _input!.Read(dest.Slice(got));
            if (n <= 0) throw new ZipIntegrityException("The LZMA2 data is cut short.");
            got += n;
        }
    }

    private static ZipLimitExceededException Limit(long max)
        => new(ZipLimit.EntryBytes, max, $"The LZMA2 stream would produce more than the limit of {max} bytes.");

    protected override void Dispose(bool disposing)
    {
        if (disposing && _input is not null)
        {
            if (!_leaveOpen) _input.Dispose();
            _input = null;
            _engine.Dispose();
        }
        base.Dispose(disposing);
    }
}

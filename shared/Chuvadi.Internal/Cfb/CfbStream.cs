using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Chuvadi.Internal.Cfb;

/// <summary>A read-only, seekable view of one stream entry, read lazily in place from the <see cref="CfbReader"/>'s input.</summary>
internal sealed class CfbStream : Stream
{
    private const int CancelCheckBytes = 81_920;

    private readonly CfbReader _reader;
    private readonly CfbEntry _entry;
    private readonly CancellationToken _ct;
    private long _position;
    private long _sinceCheck;
    private bool _disposed;

    internal CfbStream(CfbReader reader, CfbEntry entry, CancellationToken ct)
    {
        _reader = reader;
        _entry = entry;
        _ct = ct;
    }

    /// <summary>The entry this stream reads.</summary>
    public CfbEntry Entry => _entry;

    public override bool CanRead => !_disposed;
    public override bool CanSeek => !_disposed;
    public override bool CanWrite => false;

    public override long Length
    {
        get { ThrowIfDisposed(); return _entry.Size; }
    }

    public override long Position
    {
        get { ThrowIfDisposed(); return _position; }
        set
        {
            ThrowIfDisposed();
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            _position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        ThrowIfDisposed();
        if (buffer.IsEmpty || _position >= _entry.Size) return 0;
        int total = 0;
        while (total < buffer.Length && _position < _entry.Size)
        {
            if (_sinceCheck >= CancelCheckBytes)
            {
                _ct.ThrowIfCancellationRequested();
                _sinceCheck = 0;
            }
            int n = _reader.ReadData(_entry, _position, buffer.Slice(total));
            _position += n;
            _sinceCheck += n;
            total += n;
        }
        return total;
    }

    public override int ReadByte()
    {
        Span<byte> b = stackalloc byte[1];
        return Read(b) == 1 ? b[0] : -1;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Read(buffer.AsSpan(offset, count)));
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<int>(Read(buffer.Span));
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        ThrowIfDisposed();
        long target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _entry.Size + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };
        if (target < 0) throw new IOException("Cannot seek before the start of the stream.");
        _position = target;
        return target;
    }

    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        _disposed = true;
        base.Dispose(disposing);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(CfbStream));
        _reader.ThrowIfDisposed();
    }
}

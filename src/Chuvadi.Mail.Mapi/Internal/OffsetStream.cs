using System;
using System.IO;

namespace Chuvadi.Mail.Mapi.Internal;

/// <summary>A read-only, seekable view of a seekable stream from a start offset to its end, so a file embedded in a
/// larger stream reads as if it started at position 0. The underlying stream is not disposed.</summary>
internal sealed class OffsetStream : Stream
{
    private readonly Stream _inner;
    private readonly long _start;
    private long _position;

    public OffsetStream(Stream inner, long start)
    {
        _inner = inner;
        _start = start;
    }

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => _inner.Length - _start;

    public override long Position
    {
        get => _position;
        set => _position = value < 0 ? throw new ArgumentOutOfRangeException(nameof(value)) : value;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        _inner.Position = _start + _position;
        int n = _inner.Read(buffer);
        _position += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            _ => Length + offset,
        };
        return _position;
    }

    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

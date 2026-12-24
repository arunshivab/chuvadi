using System;
using System.IO;

namespace Chuvadi.Zip.Compression;

/// <summary>A read-only stream over raw Deflate64 (or deflate) data, using the managed <see cref="Inflater"/>. Used for zip method 9.</summary>
internal sealed class InflaterStream : Stream
{
    private Stream? _input;
    private readonly Inflater _inflater;

    public InflaterStream(Stream input, bool deflate64)
    {
        _input = input;
        _inflater = new Inflater(new ByteSource(input), deflate64);
    }

    public override bool CanRead => _input is not null;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => _inflater.TotalOut; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (buffer is null) throw new ArgumentNullException(nameof(buffer));
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> destination)
    {
        if (_input is null) throw new ObjectDisposedException(nameof(InflaterStream));
        if (destination.IsEmpty || _inflater.Finished) return 0;
        return _inflater.Read(destination);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _input is not null) { _input.Dispose(); _input = null; }
        base.Dispose(disposing);
    }
}

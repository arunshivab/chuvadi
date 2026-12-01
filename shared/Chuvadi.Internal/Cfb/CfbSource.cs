using System;
using System.IO;

namespace Chuvadi.Internal.Cfb;

/// <summary>Random-access input for <see cref="CfbReader"/>: in-place memory, or a seekable stream read under a lock.</summary>
internal abstract class CfbSource : IDisposable
{
    public abstract long Length { get; }

    /// <summary>Fills <paramref name="destination"/> from <paramref name="offset"/>; the caller has checked the range.</summary>
    public abstract void ReadAt(long offset, Span<byte> destination);

    public virtual void Dispose() { }

    internal sealed class Memory : CfbSource
    {
        private readonly ReadOnlyMemory<byte> _data;
        public Memory(ReadOnlyMemory<byte> data) => _data = data;
        public override long Length => _data.Length;
        public override void ReadAt(long offset, Span<byte> destination) =>
            _data.Span.Slice(checked((int)offset), destination.Length).CopyTo(destination);
    }

    internal sealed class StreamInput : CfbSource
    {
        private readonly Stream _stream;
        private readonly bool _leaveOpen;
        private readonly long _length;
        private readonly object _gate = new();

        public StreamInput(Stream stream, bool leaveOpen)
        {
            _stream = stream;
            _leaveOpen = leaveOpen;
            _length = stream.Length;
        }

        public override long Length => _length;

        public override void ReadAt(long offset, Span<byte> destination)
        {
            lock (_gate)
            {
                _stream.Position = offset;
                try
                {
                    _stream.ReadExactly(destination);
                }
                catch (EndOfStreamException ex)
                {
                    throw new CfbFormatException(CfbError.Truncated, "The input became shorter while it was being read.", null, ex);
                }
            }
        }

        public override void Dispose()
        {
            if (!_leaveOpen) _stream.Dispose();
        }
    }
}

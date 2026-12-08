using System;
using System.IO;
using System.Threading;

namespace Chuvadi.Sheets.ManualTests;

/// <summary>
/// D-485: a read-only in-memory stream that cancels a token from inside the read, once the reader has consumed a
/// known number of bytes, and then counts what is read after that. A cancellation check built on it needs no timer
/// and no stopwatch: the cancel lands at a known point of the input on any CPU speed, and the counts show exactly
/// where reading stopped (D-465/D-466 applied to plain reads).
/// </summary>
internal sealed class CancelAtByteStream : MemoryStream
{
    private readonly long _cancelAt;
    private readonly CancellationTokenSource _cts;

    /// <param name="data">The file's bytes.</param>
    /// <param name="cancelAt">Cancel once this many bytes have been read in total (counted over every read).</param>
    /// <param name="cts">The token source to cancel.</param>
    public CancelAtByteStream(byte[] data, long cancelAt, CancellationTokenSource cts) : base(data, writable: false)
    {
        if (cancelAt <= 0 || cancelAt >= data.Length) throw new ArgumentOutOfRangeException(nameof(cancelAt));
        _cancelAt = cancelAt;
        _cts = cts;
    }

    /// <summary>Bytes read in total, before and after the cancel.</summary>
    public long BytesRead { get; private set; }

    /// <summary>The byte count at which the token was cancelled; -1 while it has not been.</summary>
    public long CancelledAtByte { get; private set; } = -1;

    /// <summary>Reads that returned data after the token was cancelled.</summary>
    public int ReadsAfterCancel { get; private set; }

    /// <summary>Bytes those reads returned.</summary>
    public long BytesAfterCancel { get; private set; }

    public override int Read(byte[] buffer, int offset, int count) => Note(base.Read(buffer, offset, count));

    public override int Read(Span<byte> buffer) => Note(base.Read(buffer));

    // MemoryStream.CopyTo writes straight from its buffer without calling Read; route it through Read so every byte
    // is counted and the cancel point holds whichever way a reader consumes the stream.
    public override void CopyTo(Stream destination, int bufferSize)
    {
        var buffer = new byte[bufferSize];
        int n;
        while ((n = Read(buffer, 0, buffer.Length)) > 0) destination.Write(buffer, 0, n);
    }

    public override int ReadByte()
    {
        int b = base.ReadByte();
        if (b >= 0) Note(1);
        return b;
    }

    private int Note(int n)
    {
        if (n <= 0) return n;
        if (CancelledAtByte >= 0)
        {
            ReadsAfterCancel++;
            BytesAfterCancel += n;
        }
        BytesRead += n;
        if (CancelledAtByte < 0 && BytesRead >= _cancelAt)
        {
            CancelledAtByte = BytesRead;
            _cts.Cancel();
        }
        return n;
    }
}

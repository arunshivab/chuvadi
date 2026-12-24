using System;

namespace Chuvadi.Zip;

/// <summary>Options for reading bzip2 data with BZip2Reader and <see cref="BZip2DecoderStream"/>.</summary>
public sealed class BZip2ReaderOptions
{
    private ZipExtractionLimits _limits = ZipExtractionLimits.Untrusted;

    /// <summary>
    /// Resource caps. Default <see cref="ZipExtractionLimits.Untrusted"/>. A bzip2 stream counts as one entry: MaxEntryBytes and
    /// MaxTotalBytes cap its decompressed size, and MaxCompressionRatio and MaxTotalCompressionRatio its ratio (once it passes
    /// 1 MiB). bzip2 can expand a few bytes into hundreds of megabytes, so keep a cap on. Cannot be null; use
    /// <see cref="ZipExtractionLimits.None"/> for no caps.
    /// </summary>
    public ZipExtractionLimits Limits
    {
        get => _limits;
        init => _limits = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Most streams (concatenated bzip2 streams, as pbzip2 writes them) accepted. Default 1,000. <see cref="ZipLimit.MemberCount"/>.</summary>
    public int MaxStreams { get; init; } = 1000;

    /// <summary>
    /// What to do with bytes after the last stream that are not another stream. Default false: they are an error
    /// (<see cref="ZipFormatException"/>). When true, reading stops there and the rest is ignored.
    /// </summary>
    public bool AllowTrailingData { get; init; }

    /// <summary>Leave the input stream open when the reader is disposed. Default false.</summary>
    public bool LeaveOpen { get; init; }

    internal BZip2ReaderOptions WithLeaveOpen(bool leaveOpen) => new()
    {
        Limits = Limits, MaxStreams = MaxStreams, AllowTrailingData = AllowTrailingData, LeaveOpen = leaveOpen,
    };
}

using System;

namespace Chuvadi.Zip;

/// <summary>Options for reading gzip data with <see cref="GzipReader"/> and <see cref="GzipDecoderStream"/>.</summary>
public sealed class GzipReaderOptions
{
    private ZipExtractionLimits _limits = ZipExtractionLimits.Untrusted;

    /// <summary>
    /// Resource caps. Default <see cref="ZipExtractionLimits.Untrusted"/>. A gzip stream counts as one entry: MaxEntryBytes and
    /// MaxTotalBytes cap its decompressed size, MaxCompressionRatio and MaxTotalCompressionRatio its ratio (once it passes 1 MiB),
    /// and MaxNameLength the file name in the header. Cannot be null; use <see cref="ZipExtractionLimits.None"/> for no caps.
    /// </summary>
    public ZipExtractionLimits Limits
    {
        get => _limits;
        init => _limits = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Most members (concatenated gzip streams) accepted. Default 1,000. <see cref="ZipLimit.MemberCount"/>.</summary>
    public int MaxMembers { get; init; } = 1000;

    /// <summary>Largest extra field, file name or comment accepted in a member header, in bytes. Default 64 KiB. <see cref="ZipLimit.HeaderFieldBytes"/>.</summary>
    public int MaxHeaderFieldBytes { get; init; } = 64 * 1024;

    /// <summary>Most zero bytes accepted as padding after the last member. Default 1 MiB.</summary>
    public int MaxPaddingBytes { get; init; } = 1024 * 1024;

    /// <summary>
    /// What to do with bytes after the last member that are neither zero padding nor another member. Default false: they are an
    /// error (<see cref="ZipFormatException"/>). When true, reading stops there and the rest is ignored.
    /// </summary>
    public bool AllowTrailingData { get; init; }

    /// <summary>Leave the input stream open when the reader is disposed. Default false.</summary>
    public bool LeaveOpen { get; init; }

    internal GzipReaderOptions WithLeaveOpen(bool leaveOpen) => new()
    {
        Limits = Limits, MaxMembers = MaxMembers, MaxHeaderFieldBytes = MaxHeaderFieldBytes, MaxPaddingBytes = MaxPaddingBytes,
        AllowTrailingData = AllowTrailingData, LeaveOpen = leaveOpen,
    };
}

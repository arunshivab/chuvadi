namespace Chuvadi.Zip;

/// <summary>
/// Resource caps for reading untrusted archives. Every cap is enforced against the bytes
/// actually produced (never only the sizes the archive declares). A null value means "no cap".
/// Violations throw <see cref="ZipLimitExceededException"/>.
/// </summary>
public sealed class ZipExtractionLimits
{
    /// <summary>Maximum number of entries. Checked when the archive is opened.</summary>
    public int? MaxEntries { get; init; }
    /// <summary>Maximum decompressed bytes of any single entry.</summary>
    public long? MaxEntryBytes { get; init; }
    /// <summary>Maximum decompressed bytes summed over all entries of one extraction/reader.</summary>
    public long? MaxTotalBytes { get; init; }
    /// <summary>Maximum uncompressed/compressed ratio per entry (entries under 1 MiB are exempt).</summary>
    public double? MaxCompressionRatio { get; init; }
    /// <summary>
    /// Maximum uncompressed/compressed ratio over all entries read from one reader, counted from the sizes the entries
    /// declare (an entry cannot produce more than it declares; a stream that does is refused). It closes the gap the
    /// per-entry ratio leaves: many entries that are each under 1 MiB are exempt one by one, but not together. The check
    /// starts once the entries read add up to more than 1 MiB. Since 1.1.0.
    /// </summary>
    public double? MaxTotalCompressionRatio { get; init; }
    /// <summary>
    /// Maximum size of the dictionary window an LZMA entry may need. The window is never larger than the entry's declared
    /// size, so this only matters for large entries. Since 1.1.0.
    /// </summary>
    public long? MaxDictionaryBytes { get; init; }
    /// <summary>Maximum directory depth of an entry name.</summary>
    public int? MaxPathDepth { get; init; }
    /// <summary>Maximum entry-name length in characters.</summary>
    public int? MaxNameLength { get; init; }
    /// <summary>Maximum size of the central directory in bytes.</summary>
    public long? MaxCentralDirectoryBytes { get; init; }

    /// <summary>No caps at all. Only for trusted archives: set it explicitly, it is not the default.</summary>
    public static ZipExtractionLimits None { get; } = new();

    /// <summary>Conservative preset for untrusted input. This is the default of <see cref="ZipReaderOptions.Limits"/> since 1.0.2.</summary>
    public static ZipExtractionLimits Untrusted { get; } = new()
    {
        MaxEntries = 10_000,
        MaxEntryBytes = 512L * 1024 * 1024,
        MaxTotalBytes = 2L * 1024 * 1024 * 1024,
        MaxCompressionRatio = 200,
        MaxTotalCompressionRatio = 200,
        MaxDictionaryBytes = 64L * 1024 * 1024,
        MaxPathDepth = 32,
        MaxNameLength = 1024,
        MaxCentralDirectoryBytes = 64L * 1024 * 1024,
    };

    /// <summary>The limits for a decompressor under a stream of many entries (a .tar.gz): its one output is the whole archive, so only the total cap applies (the single stream is the whole archive).</summary>
    internal ZipExtractionLimits ForWholeStream() => new()
    {
        MaxEntries = MaxEntries, MaxEntryBytes = null, MaxTotalBytes = MaxTotalBytes, MaxCompressionRatio = MaxCompressionRatio,
        MaxTotalCompressionRatio = MaxTotalCompressionRatio, MaxDictionaryBytes = MaxDictionaryBytes, MaxPathDepth = MaxPathDepth,
        MaxNameLength = MaxNameLength, MaxCentralDirectoryBytes = MaxCentralDirectoryBytes,
    };

    /// <summary>Sizes below this are exempt from the ratio checks (the per-entry check and the total check).</summary>
    internal const long RatioFloorBytes = 1024 * 1024;

    internal void ValidateEntryCount(long count)
    {
        if (MaxEntries is int max && count > max)
            throw new ZipLimitExceededException(ZipLimit.EntryCount, max,
                $"Archive has {count} entries, exceeding the limit of {max}.");
    }
}

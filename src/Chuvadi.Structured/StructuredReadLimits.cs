namespace Chuvadi.Structured;

/// <summary>
/// Resource limits for <see cref="StructuredReader"/> and <see cref="Reports.MailReports"/>. Every limit is a nullable
/// property; <c>null</c> turns that check off. The defaults are safe for input from anywhere (mail attachments,
/// uploads): <c>new StructuredReadLimits()</c> has them all on. <see cref="ForTrustedInput"/> turns every one off.
/// Exceeding a limit throws <see cref="StructuredLimitExceededException"/> naming the limit, the cap and the value
/// reached. The rules that make XML safe (no DTD, no entities, no resolver) are not limits: they always apply.
/// </summary>
public sealed class StructuredReadLimits
{
    /// <summary>Default for <see cref="MaxInputBytes"/>: 16 MiB.</summary>
    public const long DefaultMaxInputBytes = 16L * 1024 * 1024;
    /// <summary>Default for <see cref="MaxDecompressedBytes"/>: 64 MiB.</summary>
    public const long DefaultMaxDecompressedBytes = 64L * 1024 * 1024;
    /// <summary>Default for <see cref="MaxCompressionRatio"/>: 200 : 1 (the value Chuvadi.Zip and Chuvadi.Docs use).</summary>
    public const int DefaultMaxCompressionRatio = 200;
    /// <summary>Default for <see cref="MaxDepth"/>: 64 levels.</summary>
    public const int DefaultMaxDepth = 64;
    /// <summary>Default for <see cref="MaxNodes"/>: 1,000,000.</summary>
    public const int DefaultMaxNodes = 1_000_000;
    /// <summary>Default for <see cref="MaxStringChars"/>: 4 Mi characters.</summary>
    public const int DefaultMaxStringChars = 4 * 1024 * 1024;

    /// <summary>
    /// Compressed (gzip or zip) input whose decompressed size is below this many bytes is exempt from
    /// <see cref="MaxCompressionRatio"/>: small, highly repetitive reports compress very well and cannot cause harm.
    /// 1 MiB, as in Chuvadi.Zip and Chuvadi.Docs.
    /// </summary>
    public const long CompressionRatioThresholdBytes = 1L << 20;

    /// <summary>Maximum size of the input as given (before any decompression). Default 16 MiB.</summary>
    public long? MaxInputBytes { get; set; } = DefaultMaxInputBytes;

    /// <summary>Maximum size after gzip or zip decompression, counted against the bytes actually produced. Default 64 MiB.</summary>
    public long? MaxDecompressedBytes { get; set; } = DefaultMaxDecompressedBytes;

    /// <summary>
    /// Maximum decompressed : compressed ratio, checked while decompressing once at least
    /// <see cref="CompressionRatioThresholdBytes"/> have been produced. Default 200.
    /// </summary>
    public int? MaxCompressionRatio { get; set; } = DefaultMaxCompressionRatio;

    /// <summary>
    /// Maximum nesting depth: XML elements, or JSON objects and arrays. The root element (or the outermost
    /// object or array) is depth 1. Default 64.
    /// </summary>
    public int? MaxDepth { get; set; } = DefaultMaxDepth;

    /// <summary>
    /// Maximum number of nodes. XML: elements, attributes (namespace declarations included), text, CDATA, comments
    /// and processing instructions. JSON: every value and every property name. Default 1,000,000.
    /// </summary>
    public int? MaxNodes { get; set; } = DefaultMaxNodes;

    /// <summary>
    /// Maximum length, in UTF-16 characters, of one string: an XML text or CDATA node, attribute value, comment or
    /// name, or a JSON string or property name (after unescaping). Default 4 Mi.
    /// </summary>
    public int? MaxStringChars { get; set; } = DefaultMaxStringChars;

    /// <summary>
    /// No limits at all, for input you produced yourself or otherwise trust. The XML safety rules (no DTD, no
    /// entities, no resolver) still apply. Do not use this for mail attachments or uploads.
    /// </summary>
    public static StructuredReadLimits ForTrustedInput() => new()
    {
        MaxInputBytes = null,
        MaxDecompressedBytes = null,
        MaxCompressionRatio = null,
        MaxDepth = null,
        MaxNodes = null,
        MaxStringChars = null,
    };
}

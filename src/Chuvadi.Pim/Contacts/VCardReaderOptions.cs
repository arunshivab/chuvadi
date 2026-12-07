using System.Text;

namespace Chuvadi.Pim.Contacts;

/// <summary>
/// Options for <see cref="VCardReader"/>. Every limit is a nullable property; <c>null</c> turns that check off. The
/// defaults are safe for files from anywhere (D-427): <c>new VCardReaderOptions()</c> has them all on, and
/// <see cref="ForTrustedInput"/> turns every one off. A limit throws <see cref="PimLimitExceededException"/>, except
/// <see cref="MaxBinaryBytes"/> (that photo's data is left out with a warning, D-427 Q7) and <see cref="MaxWarnings"/>
/// (further warnings are counted, not stored).
/// </summary>
public sealed class VCardReaderOptions
{
    public const long DefaultMaxInputBytes = 64L * 1024 * 1024;
    public const int DefaultMaxCards = 100_000;
    public const int DefaultMaxPropertiesPerCard = 5_000;
    public const long DefaultMaxUnfoldedLineBytes = 8L * 1024 * 1024;
    public const int DefaultMaxParametersPerProperty = 64;
    public const int DefaultMaxParameterValues = 64;
    public const int DefaultMaxNestingDepth = 4;
    public const long DefaultMaxBinaryBytes = 2L * 1024 * 1024;
    public const int DefaultMaxWarnings = 1_000;

    /// <summary>
    /// The file's encoding when the caller knows it (for example the MIME charset of the attachment). A byte-order
    /// mark still wins. Null: detect (BOM; UTF-8 for 4.0; a strict UTF-8 check; else <see cref="FallbackEncoding"/>).
    /// </summary>
    public Encoding? Encoding { get; set; }

    /// <summary>Encoding for bytes that are not valid UTF-8 when nothing else says what they are. Null means Windows-1252 (D-427 Q5).</summary>
    public Encoding? FallbackEncoding { get; set; }

    /// <summary>When true, every problem that would be a <see cref="PimWarning"/> throws <see cref="PimFormatException"/> instead. Default false (lenient, D-427 Q6).</summary>
    public bool Strict { get; set; }

    /// <summary>Maximum input size in bytes (a string input is counted in UTF-8 bytes). Default 64 MiB.</summary>
    public long? MaxInputBytes { get; set; } = DefaultMaxInputBytes;
    /// <summary>Maximum number of cards, nested ones included. Default 100,000.</summary>
    public int? MaxCards { get; set; } = DefaultMaxCards;
    /// <summary>Maximum properties in one card. Default 5,000.</summary>
    public int? MaxPropertiesPerCard { get; set; } = DefaultMaxPropertiesPerCard;
    /// <summary>Maximum length of one unfolded line in bytes (room for a photo line). Default 8 MiB.</summary>
    public long? MaxUnfoldedLineBytes { get; set; } = DefaultMaxUnfoldedLineBytes;
    /// <summary>Maximum parameters on one property. Default 64.</summary>
    public int? MaxParametersPerProperty { get; set; } = DefaultMaxParametersPerProperty;
    /// <summary>Maximum values in one parameter. Default 64.</summary>
    public int? MaxParameterValues { get; set; } = DefaultMaxParameterValues;
    /// <summary>Maximum nesting of cards (a 2.1 AGENT holds a nested card). The outermost card is depth 1. Default 4.</summary>
    public int? MaxNestingDepth { get; set; } = DefaultMaxNestingDepth;
    /// <summary>
    /// Maximum decoded size of one inline binary value (PHOTO, LOGO, SOUND, KEY). Larger data is not decoded:
    /// <see cref="VCardProperty.DataOmitted"/> is set, its text is kept, and a warning is reported. Default 2 MiB.
    /// </summary>
    public long? MaxBinaryBytes { get; set; } = DefaultMaxBinaryBytes;
    /// <summary>Maximum warnings stored; further ones are only counted (<see cref="VCardReadResult.WarningsNotRecorded"/>). Default 1,000.</summary>
    public int? MaxWarnings { get; set; } = DefaultMaxWarnings;

    /// <summary>
    /// No limits at all, for files you produced yourself or otherwise trust. A hostile file can then use as much memory
    /// and time as it asks for; do not use this for mail attachments or uploads.
    /// </summary>
    public static VCardReaderOptions ForTrustedInput() => new()
    {
        MaxInputBytes = null,
        MaxCards = null,
        MaxPropertiesPerCard = null,
        MaxUnfoldedLineBytes = null,
        MaxParametersPerProperty = null,
        MaxParameterValues = null,
        MaxNestingDepth = null,
        MaxBinaryBytes = null,
        MaxWarnings = null,
    };
}

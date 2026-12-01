using System.Collections.Generic;

namespace Chuvadi.Pim.Contacts;

/// <summary>vCard version to write.</summary>
public enum VCardVersion
{
    /// <summary>vCard 3.0 (RFC 2426): imported most widely. Default (D-427 Q9).</summary>
    V30,
    /// <summary>vCard 4.0 (RFC 6350).</summary>
    V40,
}

/// <summary>
/// Options for <see cref="VCardWriter"/>. Output is always UTF-8 with CRLF line ends, folded at 75 octets without
/// splitting a character. Because <see cref="ConversionNotes"/> is filled by each call, use one options object per
/// call (or per thread).
/// </summary>
public sealed class VCardWriterOptions
{
    /// <summary>The version written. Default 3.0.</summary>
    public VCardVersion Version { get; set; } = VCardVersion.V30;

    /// <summary>
    /// Deepest nesting of cards written (a 2.1 AGENT holds a nested card; the outermost card is depth 1). Each level is
    /// escaped once more, so the text doubles its backslashes per level. A deeper card throws
    /// <see cref="PimWriteException"/> (<see cref="PimWriteProblem.NestingTooDeep"/>); nothing is blanked (D-431).
    /// Default 4, the reader's default. Raise it to write deeper cards; null means no limit (the output then grows as 2
    /// to the power of the depth).
    /// </summary>
    public int? MaxNestingDepth { get; set; } = 4;

    /// <summary>Write a UTF-8 byte-order mark at the start (byte output only). Default false.</summary>
    public bool WriteByteOrderMark { get; set; }

    /// <summary>
    /// Every change of form the writer made (D-427 Q10), and every property that has no counterpart in the version
    /// written (kept as written). Cleared at the start of each call. Values are never changed.
    /// </summary>
    public IList<PimWarning> ConversionNotes { get; } = new List<PimWarning>();
}

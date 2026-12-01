using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Pim.Contacts;

/// <summary>What <see cref="VCardReader"/> read.</summary>
public sealed class VCardReadResult
{
    internal VCardReadResult(IReadOnlyList<VCard> cards, IReadOnlyList<PimWarning> warnings, long warningsNotRecorded,
        IReadOnlyList<string> linesOutsideCards, Encoding? encoding, EncodingSource source, long replacements)
    {
        Cards = cards;
        Warnings = warnings;
        WarningsNotRecorded = warningsNotRecorded;
        LinesOutsideCards = linesOutsideCards;
        DetectedEncoding = encoding;
        EncodingSource = source;
        ReplacementCount = replacements;
    }

    /// <summary>The top-level cards, in file order (a nested 2.1 AGENT card is on its property).</summary>
    public IReadOnlyList<VCard> Cards { get; }
    /// <summary>Recoverable problems, with line numbers.</summary>
    public IReadOnlyList<PimWarning> Warnings { get; }
    /// <summary>Warnings beyond MaxWarnings, counted but not stored.</summary>
    public long WarningsNotRecorded { get; }
    /// <summary>Non-blank lines outside any BEGIN:VCARD … END:VCARD, as written.</summary>
    public IReadOnlyList<string> LinesOutsideCards { get; }
    /// <summary>The file's encoding (null for string input).</summary>
    public Encoding? DetectedEncoding { get; }
    /// <summary>Where the encoding came from.</summary>
    public EncodingSource EncodingSource { get; }
    /// <summary>How many invalid bytes were read as U+FFFD.</summary>
    public long ReplacementCount { get; }
}

namespace Chuvadi.Text.Shaping;

/// <summary>What a shaping diagnostic reports (D-246). Each kind is reported at most once per shaping call.</summary>
public enum ShapingDiagnosticKind
{
    /// <summary>A character has no glyph in the font; glyph 0 (.notdef) was used.</summary>
    MissingGlyph = 1,

    /// <summary>
    /// The font has layout tables but none for the requested script, so its default script system (or none) was used.
    /// </summary>
    ScriptNotInFont = 2,

    // 3 is not used here: Chuvadi.Pdf.Text.Shaping numbers its own FontReaderFallback 3 and copies these kinds across
    // by number (D-319 F2).

    /// <summary>
    /// A limit in <see cref="ShapingLimits"/> was reached (a font whose lookups nest too deeply or run too long); the run
    /// is returned as shaped so far (D-319, E12).
    /// </summary>
    LimitReached = 4,

    /// <summary>
    /// The run's script needs a shaping engine the shaper doesn't have (syllables, reordering or stacking: for example
    /// Sinhala, Khmer, Myanmar, Tibetan), so it was shaped by the default engine; signs written before a consonant stay
    /// after it (R-TS-0121).
    /// </summary>
    ScriptNotShaped = 5,

    /// <summary>
    /// The run's script is written right to left (for example Arabic, Hebrew) but the run was shaped left to right, in
    /// logical order and without Arabic joining; an explicit <see cref="TextDirection.RightToLeft"/> is refused
    /// (R-TS-0122).
    /// </summary>
    DirectionNotSupported = 6,

    // 7 is not used: MixedScriptRun was withdrawn before release, when Script.Detect began splitting mixed text into
    // script runs itself (D-520, R-TS-0131).

    /// <summary>
    /// A table the shaper reads ('cmap', 'GDEF', 'GSUB', 'GPOS') is damaged (<see cref="OpenType.OpenTypeFont.Damage"/>);
    /// the parts that could not be read were taken as empty (R-TS-0123).
    /// </summary>
    FontTableDamaged = 8,
}

/// <summary>A note about a shaping call that the caller may want to show or log (D-246).</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Message">A readable description, naming the first character or script concerned.</param>
public readonly record struct ShapingDiagnostic(ShapingDiagnosticKind Kind, string Message);

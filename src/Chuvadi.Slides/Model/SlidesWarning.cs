namespace Chuvadi.Slides;

/// <summary>What kind of thing a <see cref="SlidesWarning"/> reports.</summary>
public enum SlidesWarningCode
{
    /// <summary>A slide's own part is damaged; the slide is kept, empty, so the slide numbers stay true.</summary>
    DamagedSlide,
    /// <summary>A part the file refers to is missing (a layout, a picture, a notes page, a theme...).</summary>
    MissingPart,
    /// <summary>Content this library does not draw (a chart, an embedded object, ink...); it is an
    /// <see cref="UnsupportedShape"/>, with its stored preview picture when the file has one.</summary>
    ContentNotDrawn,
    /// <summary>A table refers to a table style the file does not contain; the table is shown without it.</summary>
    MissingTableStyle,
    /// <summary>A shape's outline could not be built (an unknown preset, a formula error); its bounding box is used.</summary>
    GeometryFallback,
    /// <summary>A style, colour or font reference could not be resolved; the default is used.</summary>
    UnresolvedReference,
    /// <summary>A document property could not be read (for example an unknown code page in a .ppt).</summary>
    PropertySkipped,
    /// <summary>A part, record or element is malformed and was skipped; the rest of the slide is kept.</summary>
    DamagedContent,
}

/// <summary>
/// Something in the file that was skipped or could not be shown as stored, and why. Warnings never change what is
/// read from the file; they say what is missing from the model.
/// </summary>
/// <param name="Code">The kind of warning.</param>
/// <param name="Message">A sentence for a log.</param>
/// <param name="SlideIndex">The slide concerned (0-based), or null for the presentation.</param>
/// <param name="PartName">The part, stream or record concerned, when there is one.</param>
public sealed record SlidesWarning(SlidesWarningCode Code, string Message, int? SlideIndex, string? PartName)
{
    /// <summary>
    /// A stable key naming what was not carried, one of the <see cref="SlidesWarningFeatures"/> values, so a renderer can
    /// act on a warning without reading its <see cref="Message"/>. Null for warnings that are not about one feature
    /// (a damaged part, a missing picture...).
    /// </summary>
    public string? Feature { get; init; }
}

/// <summary>
/// The values of <see cref="SlidesWarning.Feature"/>. Each names content that is in the file but not, or not fully, in
/// the model. The set grows as formats grow; a value is never renamed.
/// </summary>
public static class SlidesWarningFeatures
{
    /// <summary>A picture adjustment the model does not carry (artistic effects, an effect container).</summary>
    public const string PictureAdjustment = "picture-adjustment";
    /// <summary>Text drawn as an outline that the model cannot describe.</summary>
    public const string TextOutline = "text-outline";
    /// <summary>A text effect (shadow, glow, reflection, engraving) not in <see cref="TextFont"/>.</summary>
    public const string TextEffect = "text-effect";
    /// <summary>Another run, paragraph or body property not in the model (underline colour, kerning, line-break rules...).</summary>
    public const string TextProperty = "text-property";
    /// <summary>A shape effect: shadow, glow, reflection, soft edge.</summary>
    public const string ShapeEffect = "shape-effect";
    /// <summary>A 3-D scene, bevel or extrusion on a shape.</summary>
    public const string ThreeD = "3d";
    /// <summary>A font stored in the file that the model does not expose.</summary>
    public const string EmbeddedFont = "embedded-font";
    /// <summary>Animations or builds.</summary>
    public const string Animation = "animation";
    /// <summary>Slide transitions and automatic timings.</summary>
    public const string Transition = "transition";
    /// <summary>Sections that group the slides.</summary>
    public const string Section = "section";
    /// <summary>Custom slide shows.</summary>
    public const string CustomShow = "custom-show";
    /// <summary>The handout master, or the drawing of a notes page beyond its text.</summary>
    public const string HandoutOrNotesPage = "handout-or-notes-page";
    /// <summary>A footnote or endnote in text.</summary>
    public const string Footnote = "footnote";
    /// <summary>Document properties beyond <see cref="PresentationProperties"/>.</summary>
    public const string DocumentProperty = "document-property";
    /// <summary>A value outside its allowed range, used clamped or defaulted.</summary>
    public const string OutOfRange = "out-of-range";
    /// <summary>An element or record the format does not define in that place, skipped.</summary>
    public const string UnknownContent = "unknown-content";
    /// <summary>A chart, SmartArt diagram, embedded object, media, ink or control kept as an <see cref="UnsupportedShape"/>
    /// (its stored preview, if any, is drawn instead). 1.1.0 rev3 (audit F-6).</summary>
    public const string UnsupportedShape = "unsupported-shape";
}

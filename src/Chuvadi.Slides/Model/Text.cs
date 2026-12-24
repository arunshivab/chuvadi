using System;
using System.Collections.Generic;

namespace Chuvadi.Slides;

/// <summary>Where text sits vertically in its box.</summary>
public enum TextAnchor
{
    /// <summary>At the top.</summary>
    Top,
    /// <summary>In the middle.</summary>
    Middle,
    /// <summary>At the bottom.</summary>
    Bottom,
    /// <summary>Spread over the height (lines spaced out).</summary>
    Justified,
    /// <summary>Spread over the height, distributed.</summary>
    Distributed,
}

/// <summary>Text direction in a box (ECMA-376 ST_TextVerticalType).</summary>
public enum TextDirection
{
    /// <summary>Horizontal lines.</summary>
    Horizontal,
    /// <summary>Turned 90° clockwise.</summary>
    Vertical,
    /// <summary>Turned 270° clockwise.</summary>
    Vertical270,
    /// <summary>Stacked letters, one under another.</summary>
    WordArtVertical,
    /// <summary>East Asian vertical.</summary>
    EastAsianVertical,
    /// <summary>Mongolian vertical.</summary>
    MongolianVertical,
    /// <summary>Stacked letters, right to left.</summary>
    WordArtVerticalRtl,
}

/// <summary>How the file says text fits its box.</summary>
public enum TextAutoFit
{
    /// <summary>No fitting: text may overflow.</summary>
    None,
    /// <summary>Text shrinks: apply <see cref="TextBodyProperties.FontScale"/> and
    /// <see cref="TextBodyProperties.LineSpacingReduction"/> as stored (they are never recomputed here).</summary>
    ShrinkText,
    /// <summary>The shape grows to the text; the stored size already includes it.</summary>
    ResizeShape,
}

/// <summary>The layout properties of a text box.</summary>
public sealed record TextBodyProperties(
    EmuInsets Insets,
    TextAnchor Anchor,
    bool AnchorCenter,
    bool Wrap,
    TextDirection Direction,
    double Rotation,
    int Columns,
    long ColumnSpacing,
    TextAutoFit AutoFit,
    double FontScale,
    double LineSpacingReduction,
    bool RightToLeftColumns)
{
    /// <summary>The preset warp the file gives the text (a .pptx text effect such as text on an arch), exactly as stored,
    /// or null when there is none. This library does not bend the text: it is laid out flat, and a
    /// <see cref="SlidesWarningCode.ContentNotDrawn"/> warning says so for any warp other than "textNoShape".</summary>
    public TextWarp? Warp { get; init; }

    // ---- 1.2.0 (N5): as stored; null means "not stated" (the format's default applies). ----

    /// <summary>Text stays upright when the shape is rotated (.pptx <c>upright</c>; ECMA-376 default false), or null.</summary>
    public bool? Upright { get; init; }
    /// <summary>Vertical overflow as stored (.pptx <c>vertOverflow</c>: "overflow", "ellipsis", "clip"), or null.</summary>
    public string? VerticalOverflow { get; init; }
    /// <summary>Horizontal overflow as stored (.pptx <c>horzOverflow</c>: "overflow", "clip"), or null.</summary>
    public string? HorizontalOverflow { get; init; }
    /// <summary>Paragraph spacing applies before the first and after the last paragraph (.pptx <c>spcFirstLastPara</c>),
    /// or null.</summary>
    public bool? SpaceFirstLastParagraph { get; init; }
}

/// <summary>
/// A preset text warp as the file stores it (ECMA-376 a:prstTxWarp): its name (ST_TextShapeType, such as "textArchUp";
/// "textNoShape" means none) and its adjust values, the same way <see cref="ShapeGeometry"/> reports a shape's. The
/// warp's outline is not built here.
/// </summary>
public sealed record TextWarp(string PresetName, IReadOnlyDictionary<string, long> AdjustValues);

/// <summary>Horizontal alignment of a paragraph.</summary>
public enum TextAlignment
{
    /// <summary>Left (or start).</summary>
    Left,
    /// <summary>Centred.</summary>
    Center,
    /// <summary>Right (or end).</summary>
    Right,
    /// <summary>Justified.</summary>
    Justify,
    /// <summary>Justified, the last line too.</summary>
    Distributed,
    /// <summary>Justified with Kashida (low justify).</summary>
    JustifyLow,
    /// <summary>Thai distributed.</summary>
    ThaiDistributed,
}

/// <summary>Spacing as a percentage of the line (<see cref="Percent"/>, 100 = single) or a fixed size in points
/// (<see cref="Points"/>); exactly one is set.</summary>
public readonly record struct TextSpacing(double? Percent, double? Points)
{
    internal static TextSpacing Pct(double p) => new(p, null);
    internal static TextSpacing Pt(double p) => new(null, p);
}

/// <summary>What starts a paragraph.</summary>
public enum BulletKind
{
    /// <summary>Nothing.</summary>
    None,
    /// <summary>A character (<see cref="TextBullet.Text"/>).</summary>
    Character,
    /// <summary>A number or letter, already worked out for this paragraph (<see cref="TextBullet.Text"/>, such as "iv)").</summary>
    AutoNumber,
    /// <summary>A picture (<see cref="TextBullet.Image"/>).</summary>
    Picture,
}

/// <summary>A paragraph's bullet or number, resolved through the inheritance chain.</summary>
public sealed record TextBullet(
    BulletKind Kind,
    string Text,
    string? Typeface,
    SlideColor? Color,
    double? SizePercent,
    double? SizePoints,
    SlideImage? Image,
    string? NumberScheme,
    int StartAt)
{
    internal static readonly TextBullet None = new(BulletKind.None, "", null, null, null, null, null, null, 1);
}

/// <summary>Strike-through.</summary>
public enum TextStrike
{
    /// <summary>None.</summary>
    None,
    /// <summary>One line.</summary>
    Single,
    /// <summary>Two lines.</summary>
    Double,
}

/// <summary>Capitals.</summary>
public enum TextCaps
{
    /// <summary>As typed.</summary>
    None,
    /// <summary>Small capitals.</summary>
    Small,
    /// <summary>All capitals.</summary>
    All,
}

/// <summary>
/// The resolved character formatting of a run. Typeface names are as stored, with theme font references ("+mj-lt")
/// resolved to the theme's typeface. A null typeface means the file names none.
/// </summary>
public sealed record TextFont(
    string? Latin,
    string? EastAsian,
    string? ComplexScript,
    string? Symbol,
    double Size,
    bool Bold,
    bool Italic,
    string Underline,
    TextStrike Strike,
    double Baseline,
    TextCaps Caps,
    double Spacing,
    SlideFill Fill,
    SlideColor? Highlight,
    string? Language)
{
    /// <summary>True when the run is underlined (any style but "none").</summary>
    public bool IsUnderlined => Underline != "none";

    /// <summary>
    /// The outline drawn around each letter, as stored (.pptx a:ln in the run's properties), or null when the text has
    /// none. Outline-only ("hollow") text has a <see cref="NoFill"/> <see cref="Fill"/> and an outline here: draw the
    /// outline, or nothing shows. An outline whose own fill is <see cref="NoFill"/> draws nothing.
    /// </summary>
    public LineStyle? Outline { get; init; }

    /// <summary>The text has a shadow (.ppt character style, .odp fo:text-shadow, .pptx an outer or preset shadow in
    /// the run's effects). Its colour and distance are not in the model; a warning says so where the file gives them.</summary>
    public bool Shadow { get; init; }

    /// <summary>The text is embossed (.ppt character style, .odp style:font-relief="embossed").</summary>
    public bool Emboss { get; init; }

    // ---- 1.2.0 (N5; Rule 5 approved, D-529). Null means "not stated". ----

    /// <summary>The underline's own line (.pptx <c>a:uLn</c>), or null when the underline follows the text
    /// (<c>a:uLnTx</c>, or nothing stated): then draw it with the text's colour and a width from the font.</summary>
    public LineStyle? UnderlineLine { get; init; }
    /// <summary>The underline's own fill (.pptx <c>a:uFill</c>), or null when it follows the text (<c>a:uFillTx</c>, or
    /// nothing stated).</summary>
    public SlideFill? UnderlineFill { get; init; }
    /// <summary>A right-to-left override for the run (.pptx <c>a:rtl</c>, ECMA-376 §21.1.2.2.8: a bare element is true),
    /// or null when no level of the style hierarchy states it.</summary>
    public bool? RightToLeft { get; init; }
}

/// <summary>What a hyperlink does.</summary>
public enum HyperlinkKind
{
    /// <summary>Opens an address outside the file (<see cref="SlideHyperlink.Target"/>). It is never opened here.</summary>
    External,
    /// <summary>Goes to a slide of this presentation (<see cref="SlideHyperlink.SlideIndex"/>).</summary>
    Slide,
    /// <summary>A slide-show action ("ppaction://hlinkshowjump?jump=nextslide" and the like), kept in
    /// <see cref="SlideHyperlink.Action"/>.</summary>
    Action,
}

/// <summary>A hyperlink on text or a shape, as stored. Nothing here follows it.</summary>
public sealed record SlideHyperlink(HyperlinkKind Kind, string? Target, int? SlideIndex, string? Action, string? Tooltip);

/// <summary>What a <see cref="TextRun"/> is.</summary>
public enum TextRunKind
{
    /// <summary>Text.</summary>
    Text,
    /// <summary>A line break inside the paragraph (<see cref="TextRun.Text"/> is "\v").</summary>
    LineBreak,
    /// <summary>A field (slide number, date...): <see cref="TextRun.Text"/> is the text the file stored for it, and
    /// <see cref="TextRun.FieldType"/> its type.</summary>
    Field,
}

/// <summary>A piece of a paragraph with one formatting. <see cref="Text"/> is exactly what the file stores.</summary>
public sealed record TextRun(TextRunKind Kind, string Text, TextFont Font, SlideHyperlink? Hyperlink, string? FieldType)
{
    /// <summary>1.2.0 (N5): the link followed when the pointer is over the run (.pptx <c>a:hlinkMouseOver</c>), as
    /// stored, or null. It is never opened here; an external target is listed in ExternalReferences.</summary>
    public SlideHyperlink? HoverHyperlink { get; init; }
}

/// <summary>A tab stop: position in EMU from the paragraph's left margin and the alignment as stored ("l", "ctr", "r", "dec").</summary>
public readonly record struct TabStop(long Position, string Alignment);

/// <summary>A paragraph, with its formatting resolved through slide, layout, master and theme.</summary>
public sealed record TextParagraph(
    int Level,
    TextAlignment Alignment,
    bool RightToLeft,
    long MarginLeft,
    long MarginRight,
    long Indent,
    TextSpacing LineSpacing,
    TextSpacing SpaceBefore,
    TextSpacing SpaceAfter,
    TextBullet Bullet,
    IReadOnlyList<TabStop> TabStops,
    IReadOnlyList<TextRun> Runs,
    TextFont EndFont)
{
    /// <summary>1.2.0 (N5): how letters of different sizes line up on a line, as stored in each format's own
    /// vocabulary, or null: .pptx <c>fontAlgn</c> ("auto", "t", "ctr", "base", "b"); .odp paragraph
    /// <c>style:vertical-align</c> ("top", "middle", "bottom", "auto", "baseline"); .ppt TextPFException.fontAlign, the
    /// TextFontAlignmentEnum value as a decimal number. </summary>
    public string? FontAlignment { get; init; }

    /// <summary>The paragraph's text: the runs joined, line breaks as "\v".</summary>
    public string Text => string.Concat(System.Linq.Enumerable.Select(Runs, r => r.Text));
}

/// <summary>The text of a shape, table cell or notes page.</summary>
public sealed class TextBody
{
    internal TextBody(TextBodyProperties properties, IReadOnlyList<TextParagraph> paragraphs)
    {
        Properties = properties;
        Paragraphs = paragraphs;
    }

    /// <summary>How the text is laid out in its box.</summary>
    public TextBodyProperties Properties { get; }

    /// <summary>The paragraphs, in order.</summary>
    public IReadOnlyList<TextParagraph> Paragraphs { get; }

    /// <summary>The text, paragraphs separated by "\n" and line breaks inside a paragraph as "\v".</summary>
    public string Text => string.Join("\n", System.Linq.Enumerable.Select(Paragraphs, p => p.Text));

    /// <summary>True when no paragraph has any text.</summary>
    public bool IsEmpty
    {
        get
        {
            foreach (TextParagraph p in Paragraphs)
                foreach (TextRun r in p.Runs)
                    if (r.Text.Length > 0) return false;
            return true;
        }
    }
}

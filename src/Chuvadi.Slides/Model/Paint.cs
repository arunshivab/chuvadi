using System;
using System.Collections.Generic;

namespace Chuvadi.Slides;

/// <summary>How the file named a colour.</summary>
public enum ColorSource
{
    /// <summary>An sRGB value (srgbClr, an OpenDocument #rrggbb, a .ppt RGB).</summary>
    Rgb,
    /// <summary>A theme colour (schemeClr, or a .ppt scheme index); <see cref="SlideColor.SchemeName"/> says which.</summary>
    Scheme,
    /// <summary>A system colour (sysClr): the stored last-known value is used.</summary>
    System,
    /// <summary>A named preset colour (prstClr).</summary>
    Preset,
    /// <summary>An HSL value (hslClr).</summary>
    Hsl,
    /// <summary>A linear scRGB value (scrgbClr).</summary>
    ScRgb,
}

/// <summary>A colour modifier as stored (for example "lumMod" 75000, in thousandths of a percent).</summary>
public readonly record struct ColorTransform(string Name, int Value);

/// <summary>
/// A colour, resolved to sRGB with alpha (0 transparent to 255 opaque) after the theme and every stored modifier are
/// applied. <see cref="Source"/>, <see cref="SchemeName"/>, <see cref="StoredValue"/> and <see cref="Transforms"/> say
/// what the file stored.
/// </summary>
public sealed record SlideColor(byte R, byte G, byte B, byte A, ColorSource Source, string? SchemeName, string? StoredValue,
    IReadOnlyList<ColorTransform> Transforms)
{
    internal static readonly IReadOnlyList<ColorTransform> NoTransforms = Array.Empty<ColorTransform>();

    internal static SlideColor FromRgb(byte r, byte g, byte b, string? stored)
        => new(r, g, b, 255, ColorSource.Rgb, null, stored, NoTransforms);

    /// <summary>"#RRGGBB" (alpha not included).</summary>
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";
}

/// <summary>How an area is painted.</summary>
public abstract class SlideFill
{
    private protected SlideFill() { }
}

/// <summary>Not painted (noFill, or OpenDocument draw:fill="none").</summary>
public sealed class NoFill : SlideFill
{
    internal NoFill() { }
    internal static readonly NoFill Instance = new();
}

/// <summary>One colour.</summary>
public sealed class SolidFill : SlideFill
{
    internal SolidFill(SlideColor color) => Color = color;
    /// <summary>The colour.</summary>
    public SlideColor Color { get; }
}

/// <summary>A gradient stop: <see cref="Position"/> from 0 to 1 along the gradient.</summary>
public readonly record struct GradientStop(double Position, SlideColor Color);

/// <summary>The shape of a gradient.</summary>
public enum GradientKind
{
    /// <summary>Along a line at <see cref="GradientFill.Angle"/>.</summary>
    Linear,
    /// <summary>From the focus rectangle outwards in a circle.</summary>
    Circle,
    /// <summary>From the focus rectangle outwards in a rectangle.</summary>
    Rectangle,
    /// <summary>Following the shape's outline.</summary>
    Shape,
}

/// <summary>A gradient.</summary>
public sealed class GradientFill : SlideFill
{
    internal GradientFill(IReadOnlyList<GradientStop> stops, GradientKind kind, double angle, bool scaled,
        double focusLeft, double focusTop, double focusRight, double focusBottom, bool rotateWithShape)
    {
        Stops = stops;
        Kind = kind;
        Angle = angle;
        Scaled = scaled;
        FocusLeft = focusLeft;
        FocusTop = focusTop;
        FocusRight = focusRight;
        FocusBottom = focusBottom;
        RotateWithShape = rotateWithShape;
    }

    /// <summary>The stops, in the order stored.</summary>
    public IReadOnlyList<GradientStop> Stops { get; }
    /// <summary>The gradient's shape.</summary>
    public GradientKind Kind { get; }
    /// <summary>For <see cref="GradientKind.Linear"/>: the direction in degrees clockwise from left-to-right.</summary>
    public double Angle { get; }
    /// <summary>For <see cref="GradientKind.Linear"/>: true when the angle scales with the shape's aspect ratio.</summary>
    public bool Scaled { get; }
    /// <summary>For the other kinds: the focus rectangle as fractions inset from each side (0 to 1, may be negative).</summary>
    public double FocusLeft { get; }
    /// <summary>See <see cref="FocusLeft"/>.</summary>
    public double FocusTop { get; }
    /// <summary>See <see cref="FocusLeft"/>.</summary>
    public double FocusRight { get; }
    /// <summary>See <see cref="FocusLeft"/>.</summary>
    public double FocusBottom { get; }
    /// <summary>True when the gradient turns with the shape.</summary>
    public bool RotateWithShape { get; }
}

/// <summary>A picture painted into an area.</summary>
public sealed class PictureFill : SlideFill
{
    internal PictureFill(SlideImage? image, bool tile, CropRect crop, PictureTile? tileInfo, int alphaPercent)
    {
        Image = image;
        Tile = tile;
        Crop = crop;
        TileInfo = tileInfo;
        AlphaPercent = alphaPercent;
    }

    /// <summary>The picture; null when the file's picture is missing (a warning is recorded).</summary>
    public SlideImage? Image { get; }
    /// <summary>True when the picture is tiled; false when it is stretched over the area.</summary>
    public bool Tile { get; }
    /// <summary>The part of the picture that is used.</summary>
    public CropRect Crop { get; }
    /// <summary>The tiling, when <see cref="Tile"/> is true.</summary>
    public PictureTile? TileInfo { get; }
    /// <summary>Opacity of the picture in percent (100 = opaque), from the stored alpha modulation.</summary>
    public int AlphaPercent { get; }
    /// <summary>The picture's adjustments, in the file's order and as stored (see <see cref="PictureAdjustment"/>).</summary>
    public IReadOnlyList<PictureAdjustment> Adjustments { get; internal init; } = Array.Empty<PictureAdjustment>();
}

/// <summary>
/// One adjustment of a picture, exactly as the file states it, for a renderer to apply in order: brightness and
/// contrast ("washout"), greyscale, black and white, duotone, a colour made transparent or replaced, a tint. The values
/// are the stored strings, never converted, so nothing is lost; their meaning is the source format's.
/// <list type="bullet">
/// <item>.pptx: <see cref="Name"/> is the a:blip child's name ("lum", "grayscl", "biLevel", "duotone", "clrChange",
/// "clrRepl", "alphaBiLevel", "alphaCeiling", "alphaFloor", "alphaInv", "alphaRepl", "blur", "hsl", "tint");
/// <see cref="Values"/> are its attributes ("bright" = "70000", "contrast" = "-70000"; ECMA-376 Part 1 §20.1.8);
/// <see cref="Colors"/> are its colours in order (clrChange: from, to; duotone: the two colours; clrRepl: the colour).</item>
/// <item>.odp: "odf:" and the graphic property's name ("odf:luminance", "odf:contrast", "odf:gamma", "odf:red",
/// "odf:green", "odf:blue", "odf:color-mode", "odf:color-inversion"), with the stored value under "value".</item>
/// <item>.ppt: "ppt:pictureContrast", "ppt:pictureBrightness" (the signed 32-bit value under "value"),
/// "ppt:pictureTransparent" (the stored OfficeArtCOLORREF in hex under "value", and the colour), "ppt:pictureGray" and
/// "ppt:pictureBiLevel" (no values) ([MS-ODRAW] §2.3.23).</item>
/// </list>
/// </summary>
public sealed record PictureAdjustment(string Name, IReadOnlyDictionary<string, string> Values, IReadOnlyList<SlideColor> Colors);

/// <summary>How a tiled picture is placed: offsets in EMU, scales as fractions, the alignment and flip as stored.</summary>
public sealed record PictureTile(long OffsetX, long OffsetY, double ScaleX, double ScaleY, string? Alignment, string? Flip);

/// <summary>Cropping as fractions of the picture cut off each side (0 = none; negative values extend it).</summary>
public readonly record struct CropRect(double Left, double Top, double Right, double Bottom)
{
    /// <summary>No cropping.</summary>
    public static CropRect None => default;
}

/// <summary>A two-colour pattern (pattFill).</summary>
public sealed class PatternFill : SlideFill
{
    internal PatternFill(string pattern, SlideColor foreground, SlideColor background)
    {
        Pattern = pattern;
        Foreground = foreground;
        Background = background;
    }

    /// <summary>The preset pattern name as stored (ECMA-376 ST_PresetPatternVal, such as "dkDnDiag").</summary>
    public string Pattern { get; }
    /// <summary>The pattern's colour.</summary>
    public SlideColor Foreground { get; }
    /// <summary>The colour behind it.</summary>
    public SlideColor Background { get; }

    /// <summary>
    /// The pattern's own bitmap, as stored, when the file stores one: a .ppt pattern fill names an 8×8 two-colour bitmap
    /// ([MS-ODRAW] fillBlip) that is drawn in <see cref="Foreground"/> on <see cref="Background"/>, and
    /// <see cref="Pattern"/> is then "ppt-pattern". Null for preset patterns (.pptx) and hatches (.odp).
    /// </summary>
    public SlideImage? Image { get; internal init; }
}

/// <summary>How a line ends.</summary>
public enum LineCap
{
    /// <summary>Square end at the point.</summary>
    Flat,
    /// <summary>Rounded past the point.</summary>
    Round,
    /// <summary>Square past the point.</summary>
    Square,
}

/// <summary>How line segments meet.</summary>
public enum LineJoin
{
    /// <summary>Rounded.</summary>
    Round,
    /// <summary>Cut off.</summary>
    Bevel,
    /// <summary>Pointed, up to <see cref="LineStyle.MiterLimit"/>.</summary>
    Miter,
}

/// <summary>An arrowhead or other end decoration: the type ("triangle", "arrow", "stealth", "diamond", "oval") and
/// its width and length ("sm", "med", "lg"), as stored.</summary>
public sealed record LineEnd(string Type, string Width, string Length);

/// <summary>How an outline or line is drawn.</summary>
public sealed class LineStyle
{
    internal LineStyle(long width, SlideFill fill, string? dash, IReadOnlyList<double>? customDash, LineCap cap,
        LineJoin join, double miterLimit, string compound, LineEnd? head, LineEnd? tail)
    {
        Width = width;
        Fill = fill;
        Dash = dash;
        CustomDash = customDash;
        Cap = cap;
        Join = join;
        MiterLimit = miterLimit;
        Compound = compound;
        Head = head;
        Tail = tail;
    }

    /// <summary>Width in EMU (0 = the thinnest line the device can draw).</summary>
    public long Width { get; }
    /// <summary>The line's paint; <see cref="NoFill"/> when the line is not drawn.</summary>
    public SlideFill Fill { get; }
    /// <summary>The preset dash as stored ("solid", "dash", "sysDot"...), or null for a custom dash.</summary>
    public string? Dash { get; }
    /// <summary>A custom dash: alternating dash and space lengths, as multiples of the line width.</summary>
    public IReadOnlyList<double>? CustomDash { get; }
    /// <summary>The cap.</summary>
    public LineCap Cap { get; }
    /// <summary>The join.</summary>
    public LineJoin Join { get; }
    /// <summary>The miter limit, as a multiple of the width (for <see cref="LineJoin.Miter"/>).</summary>
    public double MiterLimit { get; }
    /// <summary>The compound type as stored ("sng", "dbl", "thickThin", "thinThick", "tri").</summary>
    public string Compound { get; }
    /// <summary>The decoration at the line's start, or null.</summary>
    public LineEnd? Head { get; }
    /// <summary>The decoration at the line's end, or null.</summary>
    public LineEnd? Tail { get; }

    /// <summary>True when the line is drawn at all.</summary>
    public bool IsVisible => Fill is not NoFill;

    internal static readonly LineStyle None = new(0, NoFill.Instance, "solid", null, LineCap.Flat, LineJoin.Round, 8, "sng", null, null);
}

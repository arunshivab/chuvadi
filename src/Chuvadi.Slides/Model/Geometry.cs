using System;
using System.Collections.Generic;

namespace Chuvadi.Slides;

/// <summary>Lengths in this library are English Metric Units (EMU), the unit of the files themselves.</summary>
public static class Emu
{
    /// <summary>EMU in one inch (914,400).</summary>
    public const long PerInch = 914_400;
    /// <summary>EMU in one point (12,700).</summary>
    public const long PerPoint = 12_700;
    /// <summary>EMU in one centimetre (360,000).</summary>
    public const long PerCentimetre = 360_000;
    /// <summary>EMU in one millimetre (36,000).</summary>
    public const long PerMillimetre = 36_000;
    /// <summary>EMU in one CSS pixel, 1/96 inch (9,525).</summary>
    public const long PerPixel = 9_525;

    /// <summary>EMU to points.</summary>
    public static double ToPoints(long emu) => emu / (double)PerPoint;

    /// <summary>EMU to points.</summary>
    public static double ToPoints(double emu) => emu / PerPoint;
}

/// <summary>A rectangle in EMU: <see cref="X"/>, <see cref="Y"/> are its top-left corner.</summary>
public readonly record struct EmuRect(long X, long Y, long Width, long Height)
{
    /// <summary>X + Width.</summary>
    public long Right => X + Width;
    /// <summary>Y + Height.</summary>
    public long Bottom => Y + Height;
}

/// <summary>A point in EMU.</summary>
public readonly record struct EmuPoint(long X, long Y);

/// <summary>The size of the slides, and the stored size kind (for example "screen16x9", or null).</summary>
public readonly record struct SlideSize(long Width, long Height, string? Kind);

/// <summary>Insets of a rectangle, in EMU.</summary>
public readonly record struct EmuInsets(long Left, long Top, long Right, long Bottom);

/// <summary>What a <see cref="PathCommand"/> does.</summary>
public enum PathCommandKind
{
    /// <summary>Starts a new subpath at (X1, Y1).</summary>
    MoveTo,
    /// <summary>A straight line to (X1, Y1).</summary>
    LineTo,
    /// <summary>A cubic Bézier curve with control points (X1, Y1), (X2, Y2) to (X3, Y3). Arcs and quadratic curves in
    /// the file are given as cubic curves.</summary>
    CubicTo,
    /// <summary>Closes the subpath back to its start.</summary>
    Close,
}

/// <summary>One step of a <see cref="ShapePath"/>, in EMU relative to the shape's top-left corner, before rotation
/// and flips.</summary>
public readonly record struct PathCommand(PathCommandKind Kind, double X1 = 0, double Y1 = 0, double X2 = 0, double Y2 = 0,
    double X3 = 0, double Y3 = 0);

/// <summary>How a path is filled (ECMA-376 ST_PathFillMode): the lighten and darken modes shade the shape's own fill.</summary>
public enum PathFillMode
{
    /// <summary>Filled with the shape's fill.</summary>
    Normal,
    /// <summary>Not filled.</summary>
    None,
    /// <summary>The fill, lightened.</summary>
    Lighten,
    /// <summary>The fill, lightened less.</summary>
    LightenLess,
    /// <summary>The fill, darkened.</summary>
    Darken,
    /// <summary>The fill, darkened less.</summary>
    DarkenLess,
}

/// <summary>One path of a shape's outline. A shape may have several (for example a cube's faces); each is filled and
/// stroked on its own, in order, with the even-odd rule within the path.</summary>
public sealed class ShapePath
{
    internal ShapePath(IReadOnlyList<PathCommand> commands, PathFillMode fill, bool stroke)
    {
        Commands = commands;
        Fill = fill;
        Stroke = stroke;
    }

    /// <summary>The path's steps.</summary>
    public IReadOnlyList<PathCommand> Commands { get; }
    /// <summary>How the path is filled.</summary>
    public PathFillMode Fill { get; }
    /// <summary>True when the path's outline is drawn with the shape's line.</summary>
    public bool Stroke { get; }
}

/// <summary>
/// A shape's outline, ready to draw: <see cref="Paths"/> in EMU relative to the shape's top-left corner (before
/// rotation and flips), for the shape's own size. <see cref="PresetName"/> and <see cref="AdjustValues"/> are what the
/// file stored, kept so "what the file says" stays visible.
/// </summary>
public sealed class ShapeGeometry
{
    internal ShapeGeometry(string? presetName, IReadOnlyDictionary<string, long> adjust, IReadOnlyList<ShapePath> paths,
        EmuRect textBounds)
    {
        PresetName = presetName;
        AdjustValues = adjust;
        Paths = paths;
        TextBounds = textBounds;
    }

    /// <summary>The preset outline the file named (ECMA-376 ST_ShapeType, such as "roundRect"), or for an OpenDocument
    /// shape its stored type; null for a custom outline.</summary>
    public string? PresetName { get; }

    /// <summary>The adjust values the file stored (for example "adj" = 16667), exactly; empty when none.</summary>
    public IReadOnlyDictionary<string, long> AdjustValues { get; }

    /// <summary>The paths to fill and stroke.</summary>
    public IReadOnlyList<ShapePath> Paths { get; }

    /// <summary>The rectangle text is laid out in, relative to the shape's top-left corner, before the text insets.</summary>
    public EmuRect TextBounds { get; }

    internal static readonly IReadOnlyDictionary<string, long> NoAdjust = new Dictionary<string, long>();
}

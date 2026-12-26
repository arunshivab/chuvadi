using System;
using System.Collections.Generic;

namespace Chuvadi.OpenType;

/// <summary>
/// Receives a glyph's outline from <see cref="OpenTypeFont.DrawGlyph(int, IGlyphOutlineSink, GlyphOutlineOptions?, System.Threading.CancellationToken)"/>.
/// Coordinates are in font units with y up, unhinted and unrounded.
/// </summary>
/// <remarks>
/// Each contour starts with <see cref="MoveTo"/> and ends with <see cref="ClosePath"/>; the closing segment back to
/// the start point is implied by <see cref="ClosePath"/>. The sink is called only when the whole outline was read
/// (status <see cref="GlyphOutlineStatus.Drawn"/> or <see cref="GlyphOutlineStatus.Repaired"/>), never with part of an
/// outline.
/// </remarks>
public interface IGlyphOutlineSink
{
    /// <summary>Starts a contour at (x, y).</summary>
    /// <param name="x">The x coordinate.</param>
    /// <param name="y">The y coordinate.</param>
    void MoveTo(double x, double y);

    /// <summary>A straight segment from the current point to (x, y).</summary>
    /// <param name="x">The x coordinate.</param>
    /// <param name="y">The y coordinate.</param>
    void LineTo(double x, double y);

    /// <summary>A quadratic Bézier segment (TrueType outlines).</summary>
    /// <param name="cx">The control point's x.</param>
    /// <param name="cy">The control point's y.</param>
    /// <param name="x">The end point's x.</param>
    /// <param name="y">The end point's y.</param>
    void QuadraticTo(double cx, double cy, double x, double y);

    /// <summary>A cubic Bézier segment (CFF and CFF2 outlines).</summary>
    /// <param name="c1x">The first control point's x.</param>
    /// <param name="c1y">The first control point's y.</param>
    /// <param name="c2x">The second control point's x.</param>
    /// <param name="c2y">The second control point's y.</param>
    /// <param name="x">The end point's x.</param>
    /// <param name="y">The end point's y.</param>
    void CubicTo(double c1x, double c1y, double c2x, double c2y, double x, double y);

    /// <summary>Closes the current contour.</summary>
    void ClosePath();
}

/// <summary>The result of reading a glyph's outline.</summary>
public enum GlyphOutlineStatus
{
    /// <summary>The outline was read in full and given to the sink.</summary>
    Drawn,

    /// <summary>The glyph exists and has no outline (a space, for example). Nothing was given to the sink.</summary>
    Empty,

    /// <summary>
    /// The glyph's data is damaged, or the glyph id is outside the font, or the outline would have a coordinate that
    /// isn't a finite number. Nothing was given to the sink.
    /// </summary>
    Malformed,

    /// <summary>
    /// A limit in <see cref="GlyphOutlineOptions"/> was reached (composite depth or count, subroutine depth, charstring
    /// operations), a TrueType glyph has more than 65,535 points or contours, or a composite refers back to itself.
    /// Nothing was given to the sink.
    /// </summary>
    LimitExceeded,

    /// <summary>
    /// The font has no outline table this version reads, or the request needs something this version doesn't do
    /// (a variable-font instance, a non-Type 2 charstring, a composite aligned on a phantom point). Nothing was given
    /// to the sink.
    /// </summary>
    NotSupported,

    /// <summary>
    /// The outline was read and given to the sink, as for <see cref="Drawn"/>, but the data needed a repair to be drawn:
    /// a CFF charstring that ends without endchar, or a CFF segment before the first moveto (started at the origin).
    /// Report it as a warning; the repair is never silent.
    /// </summary>
    Repaired,
}

/// <summary>Limits and instance selection for reading glyph outlines. Immutable once built.</summary>
public sealed class GlyphOutlineOptions
{
    private readonly int _maxCompositeDepth = 8;
    private readonly int _maxComponents = 256;
    private readonly int _maxSubroutineDepth = 10;
    private readonly int _maxCharStringOperations = 65_536;

    /// <summary>Gets the default options.</summary>
    public static GlyphOutlineOptions Default { get; } = new GlyphOutlineOptions();

    /// <summary>
    /// Gets the deepest nesting of TrueType composite glyphs (a composite inside a composite counts 2). Default 8, at
    /// most 64.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1 or more than 64.</exception>
    public int MaxCompositeDepth { get => _maxCompositeDepth; init => _maxCompositeDepth = InRange(value, 64); }

    /// <summary>
    /// Gets the most component records read for one TrueType glyph, at every depth together. Default 256, at most
    /// 65,535. Whatever it is, a glyph of more than 65,535 points or contours (the most 'maxp' can declare) gives
    /// LimitExceeded.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1 or more than 65,535.</exception>
    public int MaxComponents { get => _maxComponents; init => _maxComponents = InRange(value, 65_535); }

    /// <summary>Gets the deepest nesting of CFF subroutine calls. Default 10, the Type 2 charstring limit; at most 64.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1 or more than 64.</exception>
    public int MaxSubroutineDepth { get => _maxSubroutineDepth; init => _maxSubroutineDepth = InRange(value, 64); }

    /// <summary>
    /// Gets the most charstring operators and operands run for one CFF or CFF2 glyph, subroutines and seac parts
    /// included. Default 65,536, at most 10,000,000.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1 or more than 10,000,000.</exception>
    public int MaxCharStringOperations { get => _maxCharStringOperations; init => _maxCharStringOperations = InRange(value, 10_000_000); }

    /// <summary>
    /// Gets the normalized variation coordinates of the instance to draw, or null for the default instance. This
    /// version draws the default instance only: any other value gives <see cref="GlyphOutlineStatus.NotSupported"/>.
    /// </summary>
    public IReadOnlyList<float>? NormalizedCoordinates { get; init; }

    // TRACE R-OT-0070
    // Each limit has a ceiling: deeper nesting would risk the thread's stack, and more components or operations would
    // let one glyph take unbounded time or memory, none of which a status can report.
    private static int InRange(int value, int max) =>
        value >= 1 && value <= max ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, $"The limit must be from 1 to {max}.");
}

/// <summary>The kind of a <see cref="GlyphOutlineCommand"/>.</summary>
public enum GlyphOutlineVerb
{
    /// <summary>Starts a contour at (X, Y).</summary>
    MoveTo,

    /// <summary>A line to (X, Y).</summary>
    LineTo,

    /// <summary>A quadratic segment with control (X1, Y1) to (X, Y).</summary>
    QuadraticTo,

    /// <summary>A cubic segment with controls (X1, Y1) and (X2, Y2) to (X, Y).</summary>
    CubicTo,

    /// <summary>Closes the current contour.</summary>
    ClosePath,
}

/// <summary>
/// One command of an outline read with
/// <see cref="OpenTypeFont.GetGlyphOutline(int, out IReadOnlyList{GlyphOutlineCommand}, GlyphOutlineOptions?, System.Threading.CancellationToken)"/>.
/// Unused coordinates are 0.
/// </summary>
/// <param name="Verb">The kind of command.</param>
/// <param name="X1">The first control point's x (QuadraticTo, CubicTo).</param>
/// <param name="Y1">The first control point's y (QuadraticTo, CubicTo).</param>
/// <param name="X2">The second control point's x (CubicTo).</param>
/// <param name="Y2">The second control point's y (CubicTo).</param>
/// <param name="X">The end point's x (every verb but ClosePath).</param>
/// <param name="Y">The end point's y (every verb but ClosePath).</param>
public readonly record struct GlyphOutlineCommand(GlyphOutlineVerb Verb, double X1, double Y1, double X2, double Y2, double X, double Y);

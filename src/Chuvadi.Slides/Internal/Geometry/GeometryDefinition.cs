using System;
using System.Collections.Generic;

namespace Chuvadi.Slides.Internal.Geometry;

/// <summary>One guide: <c>name = formula</c>, the formula as ECMA-376 writes it ("*/ w adj 100000").</summary>
internal readonly record struct GuideDef(string Name, string Formula);

/// <summary>What a <see cref="PathStep"/> does (ECMA-376 §20.1.9: moveTo, lnTo, arcTo, quadBezTo, cubicBezTo, close).</summary>
internal enum StepKind : byte
{
    MoveTo,
    LineTo,
    ArcTo,
    QuadTo,
    CubicTo,
    Close,
}

/// <summary>One path step. Arguments are guide names or integer literals: x, y pairs; arcTo has wR, hR, stAng, swAng.</summary>
internal readonly record struct PathStep(StepKind Kind, string[] Args);

/// <summary>One path of a definition: its own coordinate space (w, h; 0 = the shape's), fill mode and stroke.</summary>
internal sealed record PathDef(long Width, long Height, PathFillMode Fill, bool Stroke, IReadOnlyList<PathStep> Steps);

/// <summary>
/// An outline definition in the form ECMA-376 uses for both preset shapes (presetShapeDefinitions.xml) and custom
/// geometry (a:custGeom): adjust values with their defaults, guides, a text rectangle and paths. The same evaluator
/// (<see cref="GeometryEvaluator"/>) reads both, and OpenDocument enhanced geometry maps onto the same output.
/// </summary>
internal sealed class GeometryDefinition
{
    public IReadOnlyList<GuideDef> Adjust { get; init; } = Array.Empty<GuideDef>();
    public IReadOnlyList<GuideDef> Guides { get; init; } = Array.Empty<GuideDef>();
    public IReadOnlyList<PathDef> Paths { get; init; } = Array.Empty<PathDef>();
    /// <summary>Text rectangle as guide names or literals (l, t, r, b); null = the whole shape.</summary>
    public string[]? TextRect { get; init; }

    /// <summary>The plain rectangle, used for "rect" and as the fallback outline.</summary>
    public static readonly GeometryDefinition Rect = new()
    {
        Paths = new[]
        {
            new PathDef(0, 0, PathFillMode.Normal, true, new[]
            {
                new PathStep(StepKind.MoveTo, new[] { "l", "t" }),
                new PathStep(StepKind.LineTo, new[] { "r", "t" }),
                new PathStep(StepKind.LineTo, new[] { "r", "b" }),
                new PathStep(StepKind.LineTo, new[] { "l", "b" }),
                new PathStep(StepKind.Close, Array.Empty<string>()),
            }),
        },
    };
}

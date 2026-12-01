using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using Chuvadi.Slides.Internal.Pptx;

namespace Chuvadi.Slides.Internal.Geometry;

/// <summary>Turns a shape's stored outline (a:prstGeom or a:custGeom) into a <see cref="ShapeGeometry"/>.</summary>
internal static class GeometryBuilder
{
    /// <summary>
    /// The outline of a shape of size <paramref name="w"/> × <paramref name="h"/> EMU from the first a:prstGeom or
    /// a:custGeom in <paramref name="spPrChain"/>; a rectangle when there is none. An unknown preset or an unusable
    /// definition gives the rectangle and a warning.
    /// </summary>
    public static ShapeGeometry Build(IReadOnlyList<XElement?> spPrChain, long w, long h, ReadContext ctx, string? part, int? slide)
    {
        foreach (XElement? spPr in spPrChain)
        {
            XElement? prst = X.Kid(spPr, "prstGeom");
            if (prst is not null) return FromPreset(X.A(prst, "prst") ?? "rect", ReadGuides(X.Kid(prst, "avLst")), w, h, ctx, part, slide);
            XElement? cust = X.Kid(spPr, "custGeom");
            if (cust is not null) return FromCustom(cust, w, h, ctx, part, slide);
        }
        return Evaluate(GeometryDefinition.Rect, "rect", Array.Empty<GuideDef>(), w, h, ctx, part, slide);
    }

    public static ShapeGeometry FromPreset(string name, IReadOnlyList<GuideDef> adjust, long w, long h, ReadContext ctx,
        string? part, int? slide)
    {
        GeometryDefinition? def = PresetShapes.Get(name);
        if (def is null)
        {
            ctx.Warn(SlidesWarningCode.GeometryFallback, $"The preset outline '{name}' is not available; the bounding box is drawn.", slide, part);
            def = GeometryDefinition.Rect;
        }
        return Evaluate(def, name, adjust, w, h, ctx, part, slide);
    }

    private static ShapeGeometry FromCustom(XElement cust, long w, long h, ReadContext ctx, string? part, int? slide)
    {
        GeometryDefinition def;
        try
        {
            def = ReadCustom(cust);
        }
        catch (GeometryException ex)
        {
            ctx.Warn(SlidesWarningCode.GeometryFallback, "A custom outline cannot be read (" + ex.Message + "); the bounding box is drawn.", slide, part);
            def = GeometryDefinition.Rect;
        }
        return Evaluate(def, null, Array.Empty<GuideDef>(), w, h, ctx, part, slide);
    }

    public static ShapeGeometry Evaluate(GeometryDefinition def, string? name, IReadOnlyList<GuideDef> adjust, long w, long h,
        ReadContext ctx, string? part, int? slide)
    {
        IReadOnlyDictionary<string, long> stored = StoredAdjust(adjust);
        try
        {
            (List<ShapePath> paths, EmuRect text) = GeometryEvaluator.Evaluate(def, w, h, adjust, ctx, part);
            return new ShapeGeometry(name, stored, paths, text);
        }
        catch (GeometryException ex)
        {
            ctx.Warn(SlidesWarningCode.GeometryFallback, $"The outline{(name is null ? "" : " '" + name + "'")} cannot be built ({ex.Message}); the bounding box is drawn.", slide, part);
            (List<ShapePath> paths, EmuRect text) = GeometryEvaluator.Evaluate(GeometryDefinition.Rect, w, h, Array.Empty<GuideDef>(), ctx, part);
            return new ShapeGeometry(name, stored, paths, text);
        }
    }

    internal static IReadOnlyDictionary<string, long> StoredAdjust(IReadOnlyList<GuideDef> adjust)
    {
        if (adjust.Count == 0) return ShapeGeometry.NoAdjust;
        var d = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (GuideDef g in adjust)
        {
            string[] p = g.Formula.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 2 && p[0] == "val" && long.TryParse(p[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long v))
                d[g.Name] = v;
        }
        return d;
    }

    /// <summary>a:avLst or a:gdLst → guides.</summary>
    public static List<GuideDef> ReadGuides(XElement? list)
    {
        var r = new List<GuideDef>();
        foreach (XElement gd in X.KidsNamed(list, "gd"))
        {
            string? n = X.A(gd, "name"), f = X.A(gd, "fmla");
            if (n is not null && f is not null) r.Add(new GuideDef(n, f));
        }
        return r;
    }

    /// <summary>a:custGeom → a definition (ECMA-376 §20.1.9.8).</summary>
    public static GeometryDefinition ReadCustom(XElement cust)
    {
        var paths = new List<PathDef>();
        foreach (XElement path in X.KidsNamed(X.Kid(cust, "pathLst"), "path"))
        {
            var steps = new List<PathStep>();
            foreach (XElement s in X.Kids(path))
            {
                switch (s.Name.LocalName)
                {
                    case "moveTo": steps.Add(new PathStep(StepKind.MoveTo, Points(s, 1))); break;
                    case "lnTo": steps.Add(new PathStep(StepKind.LineTo, Points(s, 1))); break;
                    case "quadBezTo": steps.Add(new PathStep(StepKind.QuadTo, Points(s, 2))); break;
                    case "cubicBezTo": steps.Add(new PathStep(StepKind.CubicTo, Points(s, 3))); break;
                    case "arcTo":
                        steps.Add(new PathStep(StepKind.ArcTo, new[]
                        {
                            X.A(s, "wR") ?? "0", X.A(s, "hR") ?? "0", X.A(s, "stAng") ?? "0", X.A(s, "swAng") ?? "0",
                        }));
                        break;
                    case "close": steps.Add(new PathStep(StepKind.Close, Array.Empty<string>())); break;
                }
            }
            paths.Add(new PathDef(Math.Max(0, X.Long(path, "w") ?? 0), Math.Max(0, X.Long(path, "h") ?? 0),
                FillMode(X.A(path, "fill")), X.Bool(path, "stroke") ?? true, steps));
        }
        XElement? rect = X.Kid(cust, "rect");
        return new GeometryDefinition
        {
            Adjust = ReadGuides(X.Kid(cust, "avLst")),
            Guides = ReadGuides(X.Kid(cust, "gdLst")),
            Paths = paths,
            TextRect = rect is null ? null : new[] { X.A(rect, "l") ?? "l", X.A(rect, "t") ?? "t", X.A(rect, "r") ?? "r", X.A(rect, "b") ?? "b" },
        };
    }

    public static PathFillMode FillMode(string? v) => v switch
    {
        "none" => PathFillMode.None,
        "lighten" => PathFillMode.Lighten,
        "lightenLess" => PathFillMode.LightenLess,
        "darken" => PathFillMode.Darken,
        "darkenLess" => PathFillMode.DarkenLess,
        _ => PathFillMode.Normal,
    };

    private static string[] Points(XElement s, int n)
    {
        var args = new List<string>(n * 2);
        foreach (XElement pt in X.KidsNamed(s, "pt"))
        {
            args.Add(X.A(pt, "x") ?? "0");
            args.Add(X.A(pt, "y") ?? "0");
            if (args.Count == n * 2) break;
        }
        if (args.Count < n * 2) throw new GeometryException($"A path step '{s.Name.LocalName}' has too few points.");
        return args.ToArray();
    }
}

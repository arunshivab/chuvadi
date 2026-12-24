using System;
using System.Collections.Generic;
using System.Globalization;

namespace Chuvadi.Slides.Internal.Geometry;

/// <summary>
/// Evaluates a <see cref="GeometryDefinition"/> for a shape size into drawable paths (ECMA-376 Part 1 §20.1.9 and the
/// guide formula language of §20.1.10.37 ST_GeomGuideFormula). Guides are evaluated once, in order, so a formula can
/// refer only to built-in values, adjust values and earlier guides: a reference to anything else is an error, and
/// there can be no cycle. Every evaluation counts against <see cref="SlidesReadOptions.MaxFormulaSteps"/> and every path
/// command against <see cref="SlidesReadOptions.MaxGeometryCommands"/>. Arithmetic is in double precision; a division by
/// zero gives 0 and non-finite results become 0, so a hostile formula cannot produce NaN or infinite coordinates.
/// Angles are in 60,000ths of a degree, as in the files.
/// </summary>
internal sealed class GeometryEvaluator
{
    private readonly Dictionary<string, double> _vars = new(StringComparer.Ordinal);
    private readonly ReadContext _ctx;
    private readonly string? _part;
    private int _steps;

    private GeometryEvaluator(ReadContext ctx, string? part)
    {
        _ctx = ctx;
        _part = part;
    }

    /// <summary>
    /// Builds the outline. <paramref name="adjustOverrides"/> are the shape's stored adjust guides (name → formula).
    /// Throws <see cref="GeometryException"/> for an unusable definition (the caller falls back to the bounding box),
    /// and <see cref="SlidesSecurityLimitException"/> past a limit.
    /// </summary>
    public static (List<ShapePath> Paths, EmuRect Text) Evaluate(GeometryDefinition def, double w, double h,
        IReadOnlyList<GuideDef> adjustOverrides, ReadContext ctx, string? part)
    {
        var ev = new GeometryEvaluator(ctx, part);
        ev.Builtins(w, h);
        foreach (GuideDef a in def.Adjust)
        {
            string formula = a.Formula;
            foreach (GuideDef o in adjustOverrides)
                if (o.Name == a.Name) formula = o.Formula;
            ev._vars[a.Name] = ev.Formula(formula);
        }
        // An adjust value the definition does not declare (custom geometry with gd in avLst only) is still a guide.
        foreach (GuideDef o in adjustOverrides)
            if (!ev._vars.ContainsKey(o.Name)) ev._vars[o.Name] = ev.Formula(o.Formula);
        foreach (GuideDef g in def.Guides) ev._vars[g.Name] = ev.Formula(g.Formula);

        var paths = new List<ShapePath>(def.Paths.Count);
        int commands = 0;
        foreach (PathDef p in def.Paths)
        {
            double sx = p.Width > 0 ? w / p.Width : 1;
            double sy = p.Height > 0 ? h / p.Height : 1;
            var cmds = new List<PathCommand>(p.Steps.Count + 4);
            double cx = 0, cy = 0, startX = 0, startY = 0;
            foreach (PathStep st in p.Steps)
            {
                if (ctx.Options.MaxGeometryCommands is int maxCmd && ++commands > maxCmd)
                    throw ctx.Limit(SlidesLimit.GeometryCommands, commands, maxCmd, part);
                switch (st.Kind)
                {
                    case StepKind.MoveTo:
                        Need(st, 2);
                        cx = ev.Value(st.Args[0]) * sx;
                        cy = ev.Value(st.Args[1]) * sy;
                        startX = cx;
                        startY = cy;
                        cmds.Add(new PathCommand(PathCommandKind.MoveTo, cx, cy));
                        break;
                    case StepKind.LineTo:
                        Need(st, 2);
                        cx = ev.Value(st.Args[0]) * sx;
                        cy = ev.Value(st.Args[1]) * sy;
                        cmds.Add(new PathCommand(PathCommandKind.LineTo, cx, cy));
                        break;
                    case StepKind.QuadTo:
                    {
                        Need(st, 4);
                        double x1 = ev.Value(st.Args[0]) * sx, y1 = ev.Value(st.Args[1]) * sy;
                        double x2 = ev.Value(st.Args[2]) * sx, y2 = ev.Value(st.Args[3]) * sy;
                        cmds.Add(new PathCommand(PathCommandKind.CubicTo,
                            cx + 2.0 / 3 * (x1 - cx), cy + 2.0 / 3 * (y1 - cy),
                            x2 + 2.0 / 3 * (x1 - x2), y2 + 2.0 / 3 * (y1 - y2), x2, y2));
                        cx = x2;
                        cy = y2;
                        break;
                    }
                    case StepKind.CubicTo:
                    {
                        Need(st, 6);
                        double x1 = ev.Value(st.Args[0]) * sx, y1 = ev.Value(st.Args[1]) * sy;
                        double x2 = ev.Value(st.Args[2]) * sx, y2 = ev.Value(st.Args[3]) * sy;
                        double x3 = ev.Value(st.Args[4]) * sx, y3 = ev.Value(st.Args[5]) * sy;
                        cmds.Add(new PathCommand(PathCommandKind.CubicTo, x1, y1, x2, y2, x3, y3));
                        cx = x3;
                        cy = y3;
                        break;
                    }
                    case StepKind.ArcTo:
                    {
                        Need(st, 4);
                        double wr = ev.Value(st.Args[0]) * sx, hr = ev.Value(st.Args[1]) * sy;
                        double st0 = ev.Value(st.Args[2]) / 60000.0, sw = ev.Value(st.Args[3]) / 60000.0;
                        Arc(cmds, ref cx, ref cy, wr, hr, st0, sw);
                        break;
                    }
                    case StepKind.Close:
                        cmds.Add(new PathCommand(PathCommandKind.Close));
                        cx = startX;
                        cy = startY;
                        break;
                }
            }
            paths.Add(new ShapePath(cmds, p.Fill, p.Stroke));
        }

        int built = 0;
        foreach (ShapePath sp in paths) built += sp.Commands.Count;
        ctx.CountGeometryCommands(built, part);

        EmuRect text = new(0, 0, Round(w), Round(h));
        if (def.TextRect is { Length: 4 } tr)
        {
            double l = ev.Value(tr[0]), t = ev.Value(tr[1]), r = ev.Value(tr[2]), b = ev.Value(tr[3]);
            text = new EmuRect(Round(l), Round(t), Round(Math.Max(0, r - l)), Round(Math.Max(0, b - t)));
        }
        return (paths, text);
    }

    private static long Round(double v) => (long)Math.Clamp(Math.Round(v), -Chuvadi.Slides.Internal.Pptx.X.MaxCoordinate * 4, Chuvadi.Slides.Internal.Pptx.X.MaxCoordinate * 4);

    private static void Need(PathStep st, int n)
    {
        if (st.Args.Length < n) throw new GeometryException($"A {st.Kind} step has {st.Args.Length} {Plural.Noun(st.Args.Length, "argument", "arguments")}; it needs {n}.");
    }

    /// <summary>
    /// arcTo: the current point lies on an ellipse with radii wR, hR at angle stAng; the arc sweeps swAng. Angles are
    /// visual (as drawn on the ellipse), converted to the ellipse's parametric angle. Emitted as cubic curves of at most
    /// 90 degrees each.
    /// </summary>
    private static void Arc(List<PathCommand> cmds, ref double cx, ref double cy, double wr, double hr, double stDeg, double swDeg)
    {
        if (wr == 0 || hr == 0 || swDeg == 0)
        {
            return;
        }
        // ST_AdjAngle sweeps are within one turn either way (ECMA-376 §20.1.10.3); larger stored values are clamped,
        // so a hostile angle cannot make the arc (or this arithmetic) unbounded.
        swDeg = Math.Clamp(swDeg, -360, 360);
        stDeg %= 360;
        double t0 = Parametric(stDeg, wr, hr);
        double t1 = Parametric(stDeg + swDeg, wr, hr);
        // Keep the sweep's direction and size: the parametric end follows the visual sweep's turns.
        double full = 2 * Math.PI;
        double visual = swDeg * Math.PI / 180;
        double sweep = t1 - t0;
        sweep += Math.Round((visual - sweep) / full) * full;
        double ox = cx - wr * Math.Cos(t0);
        double oy = cy - hr * Math.Sin(t0);
        int segs = (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 2) - 1e-9);
        segs = Math.Clamp(segs, 1, 64);
        double step = sweep / segs;
        double a = t0;
        for (int i = 0; i < segs; i++)
        {
            double b = a + step;
            double k = 4.0 / 3 * Math.Tan((b - a) / 4);
            double x1 = ox + wr * (Math.Cos(a) - k * Math.Sin(a)), y1 = oy + hr * (Math.Sin(a) + k * Math.Cos(a));
            double x2 = ox + wr * (Math.Cos(b) + k * Math.Sin(b)), y2 = oy + hr * (Math.Sin(b) - k * Math.Cos(b));
            double x3 = ox + wr * Math.Cos(b), y3 = oy + hr * Math.Sin(b);
            cmds.Add(new PathCommand(PathCommandKind.CubicTo, x1, y1, x2, y2, x3, y3));
            a = b;
        }
        cx = ox + wr * Math.Cos(t0 + sweep);
        cy = oy + hr * Math.Sin(t0 + sweep);
    }

    private static double Parametric(double deg, double wr, double hr)
    {
        double r = deg * Math.PI / 180;
        return Math.Atan2(wr * Math.Sin(r), hr * Math.Cos(r));
    }

    private void Builtins(double w, double h)
    {
        double ss = Math.Min(w, h), ls = Math.Max(w, h);
        void S(string n, double v) => _vars[n] = v;
        S("w", w); S("h", h); S("l", 0); S("t", 0); S("r", w); S("b", h);
        S("hc", w / 2); S("vc", h / 2);
        S("wd2", w / 2); S("wd3", w / 3); S("wd4", w / 4); S("wd5", w / 5); S("wd6", w / 6); S("wd8", w / 8);
        S("wd10", w / 10); S("wd12", w / 12); S("wd32", w / 32);
        S("hd2", h / 2); S("hd3", h / 3); S("hd4", h / 4); S("hd5", h / 5); S("hd6", h / 6); S("hd8", h / 8);
        S("hd10", h / 10); S("hd12", h / 12); S("hd32", h / 32);
        S("ss", ss); S("ls", ls);
        S("ssd2", ss / 2); S("ssd4", ss / 4); S("ssd6", ss / 6); S("ssd8", ss / 8); S("ssd16", ss / 16); S("ssd32", ss / 32);
        S("cd2", 10800000); S("cd4", 5400000); S("cd8", 2700000);
        S("3cd4", 16200000); S("3cd8", 8100000); S("5cd8", 13500000); S("7cd8", 18900000);
    }

    /// <summary>A guide name or an integer literal.</summary>
    private double Value(string token)
    {
        if (_vars.TryGetValue(token, out double v)) return v;
        if (double.TryParse(token, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v)
            && double.IsFinite(v)) return v;
        throw new GeometryException($"The outline refers to '{token}', which is not defined before it.");
    }

    private double Formula(string formula)
    {
        if (_ctx.Options.MaxFormulaSteps is int max && ++_steps > max)
            throw _ctx.Limit(SlidesLimit.FormulaSteps, _steps, max, _part);
        string[] p = formula.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length == 0) throw new GeometryException("An empty guide formula.");
        double A(int i) => i < p.Length ? Value(p[i]) : throw new GeometryException($"The formula '{formula}' has too few arguments.");
        const double Deg = Math.PI / 180 / 60000;
        double r = p[0] switch
        {
            "val" => A(1),
            "*/" => Div(A(1) * A(2), A(3)),
            "+-" => A(1) + A(2) - A(3),
            "+/" => Div(A(1) + A(2), A(3)),
            "?:" => A(1) > 0 ? A(2) : A(3),
            "abs" => Math.Abs(A(1)),
            "at2" => Math.Atan2(A(2), A(1)) / Deg,
            "cat2" => A(1) * Math.Cos(Math.Atan2(A(3), A(2))),
            "sat2" => A(1) * Math.Sin(Math.Atan2(A(3), A(2))),
            "cos" => A(1) * Math.Cos(A(2) * Deg),
            "sin" => A(1) * Math.Sin(A(2) * Deg),
            "tan" => A(1) * Math.Tan(A(2) * Deg),
            "max" => Math.Max(A(1), A(2)),
            "min" => Math.Min(A(1), A(2)),
            "mod" => Math.Sqrt(A(1) * A(1) + A(2) * A(2) + A(3) * A(3)),
            "pin" => Pin(A(1), A(2), A(3)),
            "sqrt" => Math.Sqrt(Math.Max(0, A(1))),
            _ => throw new GeometryException($"Unknown guide operator '{p[0]}'."),
        };
        return double.IsFinite(r) ? r : 0;
    }

    private static double Div(double a, double b) => b == 0 ? 0 : a / b;

    private static double Pin(double lo, double v, double hi) => v < lo ? lo : v > hi ? hi : v;
}

/// <summary>An outline that cannot be evaluated; the shape falls back to its bounding box with a warning.</summary>
internal sealed class GeometryException : Exception
{
    public GeometryException(string message) : base(message) { }
}

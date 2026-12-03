using System;
using System.Collections.Generic;
using System.Globalization;

namespace Chuvadi.Slides.Internal.Odp;

/// <summary>
/// Outlines of the OpenDocument basic shapes (ODF 1.3 Part 3 §10.3): rectangles with corner radii, ellipses and their
/// sections, cuts and arcs, polylines and polygons (draw:points), and SVG path data (svg:d, the SVG 1.1 path grammar).
/// Coordinates come in a source space (the svg:viewBox, or the shape's own size) and are scaled to the shape's size
/// in EMU. Every command counts against <see cref="SlidesReadOptions.MaxGeometryCommands"/>.
/// </summary>
internal sealed class OdfPaths
{
    private readonly ReadContext _ctx;
    private readonly string _part;
    private int _count;

    public OdfPaths(ReadContext ctx, string part)
    {
        _ctx = ctx;
        _part = part;
    }

    private void Add(List<PathCommand> cmds, PathCommand c)
    {
        if (_ctx.Options.MaxGeometryCommands is int max && ++_count > max)
            throw _ctx.Limit(SlidesLimit.GeometryCommands, _count, max, _part);
        _ctx.CountGeometryCommands(1, _part);
        cmds.Add(c);
    }

    public ShapeGeometry Rect(long w, long h, long radius, string? name)
    {
        var c = new List<PathCommand>();
        double r = Math.Min(Math.Max(0, radius), Math.Min(w, h) / 2.0);
        const double K = 0.5522847498;
        if (r <= 0)
        {
            Add(c, new PathCommand(PathCommandKind.MoveTo, 0, 0));
            Add(c, new PathCommand(PathCommandKind.LineTo, w, 0));
            Add(c, new PathCommand(PathCommandKind.LineTo, w, h));
            Add(c, new PathCommand(PathCommandKind.LineTo, 0, h));
        }
        else
        {
            Add(c, new PathCommand(PathCommandKind.MoveTo, r, 0));
            Add(c, new PathCommand(PathCommandKind.LineTo, w - r, 0));
            Add(c, new PathCommand(PathCommandKind.CubicTo, w - r + r * K, 0, w, r - r * K, w, r));
            Add(c, new PathCommand(PathCommandKind.LineTo, w, h - r));
            Add(c, new PathCommand(PathCommandKind.CubicTo, w, h - r + r * K, w - r + r * K, h, w - r, h));
            Add(c, new PathCommand(PathCommandKind.LineTo, r, h));
            Add(c, new PathCommand(PathCommandKind.CubicTo, r - r * K, h, 0, h - r + r * K, 0, h - r));
            Add(c, new PathCommand(PathCommandKind.LineTo, 0, r));
            Add(c, new PathCommand(PathCommandKind.CubicTo, 0, r - r * K, r - r * K, 0, r, 0));
        }
        Add(c, new PathCommand(PathCommandKind.Close));
        return Geometry(name, c, true, w, h);
    }

    /// <summary>draw:ellipse / draw:circle. <paramref name="kind"/>: full, section (pie), cut (chord) or arc;
    /// angles in degrees counter-clockwise from the positive x axis.</summary>
    public ShapeGeometry Ellipse(long w, long h, string kind, double start, double end, string? name)
    {
        var c = new List<PathCommand>();
        double rx = w / 2.0, ry = h / 2.0, cx = rx, cy = ry;
        if (kind == "full")
        {
            ArcPoints(c, cx, cy, rx, ry, 0, 360, move: true);
            Add(c, new PathCommand(PathCommandKind.Close));
            return Geometry(name, c, true, w, h);
        }
        double sweep = end - start;
        if (sweep <= 0) sweep += 360;
        if (kind == "section")
        {
            Add(c, new PathCommand(PathCommandKind.MoveTo, cx, cy));
            ArcPoints(c, cx, cy, rx, ry, start, sweep, move: false);
            Add(c, new PathCommand(PathCommandKind.Close));
            return Geometry(name, c, true, w, h);
        }
        ArcPoints(c, cx, cy, rx, ry, start, sweep, move: true);
        if (kind == "cut") Add(c, new PathCommand(PathCommandKind.Close));
        return Geometry(name, c, kind == "cut", w, h);
    }

    private void ArcPoints(List<PathCommand> c, double cx, double cy, double rx, double ry, double startDeg, double sweepDeg, bool move)
    {
        // Counter-clockwise on screen: y grows downwards, so the parametric angle is negated.
        double t0 = -startDeg * Math.PI / 180, sweep = -sweepDeg * Math.PI / 180;
        double x0 = cx + rx * Math.Cos(t0), y0 = cy + ry * Math.Sin(t0);
        Add(c, new PathCommand(move ? PathCommandKind.MoveTo : PathCommandKind.LineTo, x0, y0));
        int segs = Math.Clamp((int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 2) - 1e-9), 1, 8);
        double step = sweep / segs, a = t0;
        for (int i = 0; i < segs; i++)
        {
            double b = a + step, k = 4.0 / 3 * Math.Tan((b - a) / 4);
            Add(c, new PathCommand(PathCommandKind.CubicTo,
                cx + rx * (Math.Cos(a) - k * Math.Sin(a)), cy + ry * (Math.Sin(a) + k * Math.Cos(a)),
                cx + rx * (Math.Cos(b) + k * Math.Sin(b)), cy + ry * (Math.Sin(b) - k * Math.Cos(b)),
                cx + rx * Math.Cos(b), cy + ry * Math.Sin(b)));
            a = b;
        }
    }

    /// <summary>draw:points ("x,y x,y ...") in the viewBox space; <paramref name="closed"/> for a polygon.</summary>
    public ShapeGeometry Points(string? points, (double X, double Y, double W, double H) vb, long w, long h, bool closed, string? name)
    {
        var c = new List<PathCommand>();
        bool first = true;
        foreach (string pair in (points ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] xy = pair.Split(',');
            if (xy.Length != 2 || Odf.Number(xy[0]) is not double x || Odf.Number(xy[1]) is not double y) continue;
            Add(c, new PathCommand(first ? PathCommandKind.MoveTo : PathCommandKind.LineTo, Sx(x, vb, w), Sy(y, vb, h)));
            first = false;
        }
        if (closed && c.Count > 0) Add(c, new PathCommand(PathCommandKind.Close));
        return Geometry(name, c, closed, w, h);
    }

    private static double Sx(double x, (double X, double Y, double W, double H) vb, long w) => vb.W == 0 ? 0 : (x - vb.X) * w / vb.W;
    private static double Sy(double y, (double X, double Y, double W, double H) vb, long h) => vb.H == 0 ? 0 : (y - vb.Y) * h / vb.H;

    /// <summary>SVG path data (svg:d): M L H V C S Q T A Z, absolute and relative. Arcs become cubic curves.</summary>
    public ShapeGeometry SvgPath(string? d, (double X, double Y, double W, double H) vb, long w, long h, string? name)
    {
        var c = new List<PathCommand>();
        if (string.IsNullOrWhiteSpace(d)) return Geometry(name, c, true, w, h);
        var t = new SvgTokens(d);
        char cmd = 'M';
        double x = 0, y = 0, sx = 0, sy = 0, lcx = 0, lcy = 0;   // current, subpath start, last control (source units)
        char prev = ' ';
        double X(double v) => Sx(v, vb, w);
        double Y(double v) => Sy(v, vb, h);
        while (!t.End)
        {
            _ctx.ThrowIfCancelled();
            if (t.PeekCommand(out char next)) { cmd = next; t.Skip(); }
            else if (prev == ' ' || char.ToUpperInvariant(cmd) == 'Z') throw new Geometry.GeometryException("SVG path data has numbers without a command.");
            bool rel = char.IsLower(cmd);
            double ox = rel ? x : 0, oy = rel ? y : 0;
            switch (char.ToUpperInvariant(cmd))
            {
                case 'M':
                    x = ox + t.Num(); y = oy + t.Num(); sx = x; sy = y;
                    Add(c, new PathCommand(PathCommandKind.MoveTo, X(x), Y(y)));
                    cmd = rel ? 'l' : 'L';
                    break;
                case 'L':
                    x = ox + t.Num(); y = oy + t.Num();
                    Add(c, new PathCommand(PathCommandKind.LineTo, X(x), Y(y)));
                    break;
                case 'H':
                    x = ox + t.Num();
                    Add(c, new PathCommand(PathCommandKind.LineTo, X(x), Y(y)));
                    break;
                case 'V':
                    y = (rel ? y : 0) + t.Num();
                    Add(c, new PathCommand(PathCommandKind.LineTo, X(x), Y(y)));
                    break;
                case 'C':
                {
                    double x1 = ox + t.Num(), y1 = oy + t.Num(), x2 = ox + t.Num(), y2 = oy + t.Num();
                    x = ox + t.Num(); y = oy + t.Num();
                    Add(c, new PathCommand(PathCommandKind.CubicTo, X(x1), Y(y1), X(x2), Y(y2), X(x), Y(y)));
                    lcx = x2; lcy = y2;
                    break;
                }
                case 'S':
                {
                    bool smooth = char.ToUpperInvariant(prev) is 'C' or 'S';
                    double x1 = smooth ? 2 * x - lcx : x, y1 = smooth ? 2 * y - lcy : y;
                    double x2 = ox + t.Num(), y2 = oy + t.Num();
                    x = ox + t.Num(); y = oy + t.Num();
                    Add(c, new PathCommand(PathCommandKind.CubicTo, X(x1), Y(y1), X(x2), Y(y2), X(x), Y(y)));
                    lcx = x2; lcy = y2;
                    break;
                }
                case 'Q':
                {
                    double qx = ox + t.Num(), qy = oy + t.Num(), ex = ox + t.Num(), ey = oy + t.Num();
                    Quad(c, x, y, qx, qy, ex, ey, X, Y);
                    lcx = qx; lcy = qy; x = ex; y = ey;
                    break;
                }
                case 'T':
                {
                    bool smooth = char.ToUpperInvariant(prev) is 'Q' or 'T';
                    double qx = smooth ? 2 * x - lcx : x, qy = smooth ? 2 * y - lcy : y;
                    double ex = ox + t.Num(), ey = oy + t.Num();
                    Quad(c, x, y, qx, qy, ex, ey, X, Y);
                    lcx = qx; lcy = qy; x = ex; y = ey;
                    break;
                }
                case 'A':
                {
                    double rx = Math.Abs(t.Num()), ry = Math.Abs(t.Num()), rot = t.Num();
                    bool large = t.Num() != 0, sweep = t.Num() != 0;
                    double ex = ox + t.Num(), ey = oy + t.Num();
                    SvgArc(c, x, y, rx, ry, rot, large, sweep, ex, ey, X, Y);
                    x = ex; y = ey;
                    break;
                }
                case 'Z':
                    Add(c, new PathCommand(PathCommandKind.Close));
                    x = sx; y = sy;
                    break;
                default:
                    throw new Geometry.GeometryException($"Unknown SVG path command '{cmd}'.");
            }
            prev = cmd;
        }
        return Geometry(name, c, true, w, h);
    }

    private void Quad(List<PathCommand> c, double x0, double y0, double qx, double qy, double ex, double ey,
        Func<double, double> X, Func<double, double> Y)
        => Add(c, new PathCommand(PathCommandKind.CubicTo, X(x0 + 2.0 / 3 * (qx - x0)), Y(y0 + 2.0 / 3 * (qy - y0)),
            X(ex + 2.0 / 3 * (qx - ex)), Y(ey + 2.0 / 3 * (qy - ey)), X(ex), Y(ey)));

    /// <summary>SVG 1.1 Appendix F.6: endpoint arc to centre form, then cubic curves.</summary>
    private void SvgArc(List<PathCommand> c, double x1, double y1, double rx, double ry, double rotDeg, bool large, bool sweep,
        double x2, double y2, Func<double, double> X, Func<double, double> Y)
    {
        if (rx == 0 || ry == 0 || (x1 == x2 && y1 == y2))
        {
            Add(c, new PathCommand(PathCommandKind.LineTo, X(x2), Y(y2)));
            return;
        }
        double phi = rotDeg * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
        double dx = (x1 - x2) / 2, dy = (y1 - y2) / 2;
        double x1p = cos * dx + sin * dy, y1p = -sin * dx + cos * dy;
        double lambda = x1p * x1p / (rx * rx) + y1p * y1p / (ry * ry);
        if (lambda > 1) { double s = Math.Sqrt(lambda); rx *= s; ry *= s; }
        double num = rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p;
        double den = rx * rx * y1p * y1p + ry * ry * x1p * x1p;
        double coef = den == 0 ? 0 : Math.Sqrt(Math.Max(0, num / den)) * (large == sweep ? -1 : 1);
        double cxp = coef * rx * y1p / ry, cyp = -coef * ry * x1p / rx;
        double ccx = cos * cxp - sin * cyp + (x1 + x2) / 2, ccy = sin * cxp + cos * cyp + (y1 + y2) / 2;
        double Ang(double ux, double uy, double vx, double vy) => Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
        double t1 = Ang(1, 0, (x1p - cxp) / rx, (y1p - cyp) / ry);
        double dt = Ang((x1p - cxp) / rx, (y1p - cyp) / ry, (-x1p - cxp) / rx, (-y1p - cyp) / ry);
        if (!sweep && dt > 0) dt -= 2 * Math.PI;
        else if (sweep && dt < 0) dt += 2 * Math.PI;
        int segs = Math.Clamp((int)Math.Ceiling(Math.Abs(dt) / (Math.PI / 2) - 1e-9), 1, 8);
        double step = dt / segs, a = t1;
        for (int i = 0; i < segs; i++)
        {
            double b = a + step, k = 4.0 / 3 * Math.Tan((b - a) / 4);
            (double px, double py) P(double ex, double ey) => (cos * rx * ex - sin * ry * ey + ccx, sin * rx * ex + cos * ry * ey + ccy);
            var p1 = P(Math.Cos(a) - k * Math.Sin(a), Math.Sin(a) + k * Math.Cos(a));
            var p2 = P(Math.Cos(b) + k * Math.Sin(b), Math.Sin(b) - k * Math.Cos(b));
            var p3 = P(Math.Cos(b), Math.Sin(b));
            Add(c, new PathCommand(PathCommandKind.CubicTo, X(p1.px), Y(p1.py), X(p2.px), Y(p2.py), X(p3.px), Y(p3.py)));
            a = b;
        }
    }

    private static ShapeGeometry Geometry(string? name, List<PathCommand> cmds, bool fill, long w, long h)
        => new(name, ShapeGeometry.NoAdjust, new[] { new ShapePath(cmds, fill ? PathFillMode.Normal : PathFillMode.None, true) },
            new EmuRect(0, 0, w, h));

    /// <summary>Tokens of SVG path data: command letters and numbers ("1.5e-3", "-2", ".5.5" is two numbers).</summary>
    private sealed class SvgTokens
    {
        private readonly string _s;
        private int _i;

        public SvgTokens(string s) => _s = s;

        public bool End
        {
            get
            {
                SkipSeparators();
                return _i >= _s.Length;
            }
        }

        private void SkipSeparators()
        {
            while (_i < _s.Length && (char.IsWhiteSpace(_s[_i]) || _s[_i] == ',')) _i++;
        }

        public bool PeekCommand(out char c)
        {
            SkipSeparators();
            c = _i < _s.Length ? _s[_i] : '\0';
            return _i < _s.Length && "MmLlHhVvCcSsQqTtAaZz".IndexOf(c) >= 0;
        }

        public void Skip() => _i++;

        public double Num()
        {
            SkipSeparators();
            int st = _i;
            if (_i < _s.Length && (_s[_i] == '-' || _s[_i] == '+')) _i++;
            bool dot = false;
            while (_i < _s.Length && (char.IsDigit(_s[_i]) || (_s[_i] == '.' && !dot)))
            {
                if (_s[_i] == '.') dot = true;
                _i++;
            }
            if (_i < _s.Length && (_s[_i] == 'e' || _s[_i] == 'E'))
            {
                _i++;
                if (_i < _s.Length && (_s[_i] == '-' || _s[_i] == '+')) _i++;
                while (_i < _s.Length && char.IsDigit(_s[_i])) _i++;
            }
            if (_i == st || !double.TryParse(_s.AsSpan(st, _i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v))
                throw new Geometry.GeometryException("Bad number in SVG path data.");
            return v;
        }
    }
}

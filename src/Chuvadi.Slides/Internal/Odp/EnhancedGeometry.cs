using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using Chuvadi.Slides.Internal.Geometry;

namespace Chuvadi.Slides.Internal.Odp;

/// <summary>
/// OpenDocument custom-shape geometry (ODF 1.3 Part 3 §19.145 draw:enhanced-path, §19.171 draw:formula,
/// §20.39 draw:enhanced-geometry) evaluated into the same paths as the OOXML outlines. Equations may refer to each
/// other in any order: each is evaluated on demand and cached, a reference cycle is refused (the outline falls back to
/// the bounding box), and every evaluation counts against <see cref="SlidesReadOptions.MaxFormulaSteps"/>. Path
/// coordinates are in the svg:viewBox space and are scaled to the shape's size. Results that are not finite become 0.
/// </summary>
internal sealed class EnhancedGeometry
{
    private readonly ReadContext _ctx;
    private readonly string _part;
    private readonly Dictionary<string, string> _formulas = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _evaluating = new(StringComparer.Ordinal);
    private readonly List<double> _modifiers = new();
    private double _vx, _vy, _vw = 21600, _vh = 21600, _logW, _logH;
    private int _steps;

    private EnhancedGeometry(ReadContext ctx, string part)
    {
        _ctx = ctx;
        _part = part;
    }

    /// <summary>Builds the outline of a draw:custom-shape of size <paramref name="w"/> × <paramref name="h"/> EMU.
    /// Returns null when the element has no path (the caller then maps draw:type).</summary>
    public static ShapeGeometry? Build(XElement geo, long w, long h, ReadContext ctx, string part, int slide, out bool mirrorH, out bool mirrorV)
    {
        mirrorH = Odf.A(geo, Odf.Draw, "mirror-horizontal") == "true";
        mirrorV = Odf.A(geo, Odf.Draw, "mirror-vertical") == "true";
        string? path = Odf.A(geo, Odf.Draw, "enhanced-path");
        string? type = Odf.A(geo, Odf.Draw, "type");
        if (string.IsNullOrWhiteSpace(path)) return null;
        var g = new EnhancedGeometry(ctx, part);
        try
        {
            g.Setup(geo, w, h);
            List<ShapePath> paths = g.Paths(path, w, h);
            EmuRect text = g.TextArea(Odf.A(geo, Odf.Draw, "text-areas"), w, h);
            return new ShapeGeometry(type, ShapeGeometry.NoAdjust, paths, text);
        }
        catch (GeometryException ex)
        {
            ctx.Warn(SlidesWarningCode.GeometryFallback, "A custom shape's outline cannot be built (" + ex.Message + "); the bounding box is drawn.", slide, part);
            (List<ShapePath> rp, EmuRect rt) = GeometryEvaluator.Evaluate(GeometryDefinition.Rect, w, h, Array.Empty<GuideDef>(), ctx, part);
            return new ShapeGeometry(type, ShapeGeometry.NoAdjust, rp, rt);
        }
    }

    private void Setup(XElement geo, long w, long h)
    {
        string? vb = Odf.A(geo, Odf.Svg, "viewBox");
        if (vb is not null)
        {
            string[] p = vb.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 4 && Odf.Number(p[0]) is double x && Odf.Number(p[1]) is double y && Odf.Number(p[2]) is double vw && Odf.Number(p[3]) is double vh)
            {
                _vx = x;
                _vy = y;
                _vw = vw;
                _vh = vh;
            }
        }
        _logW = w / 360.0;   // 1/100 mm
        _logH = h / 360.0;
        string? mods = Odf.A(geo, Odf.Draw, "modifiers");
        if (mods is not null)
            foreach (string m in mods.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                _modifiers.Add(Odf.Number(m) ?? 0);
        foreach (XElement eq in geo.Elements(Odf.Draw + "equation"))
        {
            string? n = Odf.A(eq, Odf.Draw, "name"), f = Odf.A(eq, Odf.Draw, "formula");
            if (n is not null && f is not null) _formulas.TryAdd(n, f);
        }
    }

    private double Sx(double x, long w) => _vw == 0 ? 0 : (x - _vx) * w / _vw;
    private double Sy(double y, long h) => _vh == 0 ? 0 : (y - _vy) * h / _vh;

    private EmuRect TextArea(string? areas, long w, long h)
    {
        if (areas is null) return new EmuRect(0, 0, w, h);
        List<string> t = Tokens(areas);
        if (t.Count < 4) return new EmuRect(0, 0, w, h);
        double l = Sx(Param(t[0]), w), tp = Sy(Param(t[1]), h), r = Sx(Param(t[2]), w), b = Sy(Param(t[3]), h);
        return new EmuRect(R(l), R(tp), R(Math.Max(0, r - l)), R(Math.Max(0, b - tp)));
    }

    private static long R(double v) => (long)Math.Clamp(Math.Round(v), -(double)Pptx.X.MaxCoordinate * 4, (double)Pptx.X.MaxCoordinate * 4);

    // ---- Paths ------------------------------------------------------------------------------------------------

    private List<ShapePath> Paths(string path, long w, long h)
    {
        List<string> t = Tokens(path);
        var paths = new List<ShapePath>();
        var cmds = new List<PathCommand>();
        bool fill = true, stroke = true;
        double cx = 0, cy = 0, sx0 = 0, sy0 = 0;
        int count = 0;
        char cmd = 'M';
        int i = 0;
        bool quadrantX = true;

        double Next()
        {
            if (i >= t.Count) throw new GeometryException("The path ends in the middle of a command.");
            return Param(t[i++]);
        }
        void Emit(PathCommand c)
        {
            if (_ctx.Options.MaxGeometryCommands is int max && ++count > max)
                throw _ctx.Limit(SlidesLimit.GeometryCommands, count, max, _part);
            _ctx.CountGeometryCommands(1, _part);
            cmds.Add(c);
        }
        void Flush()
        {
            if (cmds.Count > 0) paths.Add(new ShapePath(cmds, fill ? PathFillMode.Normal : PathFillMode.None, stroke));
            cmds = new List<PathCommand>();
            fill = true;
            stroke = true;
        }

        while (i < t.Count)
        {
            _ctx.ThrowIfCancelled();
            string tok = t[i];
            if (IsCommand(tok))
            {
                cmd = tok[0];
                i++;
                switch (cmd)
                {
                    case 'Z': Emit(new PathCommand(PathCommandKind.Close)); cx = sx0; cy = sy0; continue;
                    case 'N': Flush(); continue;
                    case 'F': fill = false; continue;
                    case 'S': stroke = false; continue;
                    case 'X': quadrantX = true; break;
                    case 'Y': quadrantX = false; break;
                }
                if (i >= t.Count || IsCommand(t[i])) continue;
            }
            switch (cmd)
            {
                case 'M':
                    cx = Sx(Next(), w); cy = Sy(Next(), h); sx0 = cx; sy0 = cy;
                    Emit(new PathCommand(PathCommandKind.MoveTo, cx, cy));
                    cmd = 'L';
                    break;
                case 'L':
                    cx = Sx(Next(), w); cy = Sy(Next(), h);
                    Emit(new PathCommand(PathCommandKind.LineTo, cx, cy));
                    break;
                case 'C':
                {
                    double x1 = Sx(Next(), w), y1 = Sy(Next(), h), x2 = Sx(Next(), w), y2 = Sy(Next(), h);
                    cx = Sx(Next(), w); cy = Sy(Next(), h);
                    Emit(new PathCommand(PathCommandKind.CubicTo, x1, y1, x2, y2, cx, cy));
                    break;
                }
                case 'Q':
                {
                    double x1 = Sx(Next(), w), y1 = Sy(Next(), h), x2 = Sx(Next(), w), y2 = Sy(Next(), h);
                    Emit(new PathCommand(PathCommandKind.CubicTo, cx + 2.0 / 3 * (x1 - cx), cy + 2.0 / 3 * (y1 - cy),
                        x2 + 2.0 / 3 * (x1 - x2), y2 + 2.0 / 3 * (y1 - y2), x2, y2));
                    cx = x2; cy = y2;
                    break;
                }
                case 'T':
                case 'U':
                {
                    double ex = Sx(Next(), w), ey = Sy(Next(), h);
                    double rx = Math.Abs(Sx(Next() + _vx, w)), ry = Math.Abs(Sy(Next() + _vy, h));
                    double a0 = Next() % 360, a1 = Next() % 360;
                    double sweep = a1 - a0;
                    if (sweep <= 0) sweep += 360;
                    EllipseArc(Emit, ref cx, ref cy, ref sx0, ref sy0, ex, ey, rx, ry, a0, sweep, cmd == 'U' || cmds.Count == 0, counterClockwise: true);
                    break;
                }
                case 'A':
                case 'B':
                case 'W':
                case 'V':
                {
                    double x1 = Sx(Next(), w), y1 = Sy(Next(), h), x2 = Sx(Next(), w), y2 = Sy(Next(), h);
                    double x3 = Sx(Next(), w), y3 = Sy(Next(), h), x4 = Sx(Next(), w), y4 = Sy(Next(), h);
                    double ecx = (x1 + x2) / 2, ecy = (y1 + y2) / 2, rx = Math.Abs(x2 - x1) / 2, ry = Math.Abs(y2 - y1) / 2;
                    double a0 = Deg(Math.Atan2(-(y3 - ecy) * (rx == 0 ? 1 : rx), (x3 - ecx) * (ry == 0 ? 1 : ry)));
                    double a1 = Deg(Math.Atan2(-(y4 - ecy) * (rx == 0 ? 1 : rx), (x4 - ecx) * (ry == 0 ? 1 : ry)));
                    bool ccw = cmd is 'A' or 'B';
                    double sweep = ccw ? a1 - a0 : a0 - a1;
                    if (sweep <= 0) sweep += 360;
                    EllipseArc(Emit, ref cx, ref cy, ref sx0, ref sy0, ecx, ecy, rx, ry, a0, sweep, cmd is 'B' or 'V' || cmds.Count == 0, ccw);
                    break;
                }
                case 'G':
                {
                    double wr = Sx(Next() + _vx, w), hr = Sy(Next() + _vy, h), st = Next() % 360, sw = Math.Clamp(Next(), -360, 360);
                    // As OOXML arcTo: the current point lies on the ellipse at angle st (degrees, clockwise on screen).
                    double t0 = Math.Atan2(wr * Math.Sin(st * Math.PI / 180), hr * Math.Cos(st * Math.PI / 180));
                    double ocx = cx - wr * Math.Cos(t0), ocy = cy - hr * Math.Sin(t0);
                    EllipseArcParam(Emit, ref cx, ref cy, ocx, ocy, wr, hr, t0, sw * Math.PI / 180);
                    break;
                }
                case 'X':
                case 'Y':
                {
                    double x = Sx(Next(), w), y = Sy(Next(), h);
                    const double K = 0.5522847498;
                    if (quadrantX)
                        Emit(new PathCommand(PathCommandKind.CubicTo, cx + (x - cx) * K, cy, x, y - (y - cy) * K, x, y));
                    else
                        Emit(new PathCommand(PathCommandKind.CubicTo, cx, cy + (y - cy) * K, x - (x - cx) * K, y, x, y));
                    cx = x; cy = y;
                    quadrantX = !quadrantX;
                    break;
                }
                default:
                    throw new GeometryException($"Unknown path command '{cmd}'.");
            }
        }
        Flush();
        return paths;
    }

    private static double Deg(double rad) => rad * 180 / Math.PI;

    /// <summary>An elliptical arc in visual degrees (counter-clockwise on screen when <paramref name="counterClockwise"/>),
    /// with a move or line to its start.</summary>
    private static void EllipseArc(Action<PathCommand> emit, ref double cx, ref double cy, ref double sx0, ref double sy0,
        double ecx, double ecy, double rx, double ry, double startDeg, double sweepDeg, bool move, bool counterClockwise)
    {
        double sign = counterClockwise ? -1 : 1;   // screen y grows downwards
        double t0 = sign * startDeg * Math.PI / 180;
        double sweep = sign * sweepDeg * Math.PI / 180;
        double x0 = ecx + rx * Math.Cos(t0), y0 = ecy + ry * Math.Sin(t0);
        if (move)
        {
            emit(new PathCommand(PathCommandKind.MoveTo, x0, y0));
            sx0 = x0;
            sy0 = y0;
        }
        else
        {
            emit(new PathCommand(PathCommandKind.LineTo, x0, y0));
        }
        cx = x0;
        cy = y0;
        EllipseArcParam(emit, ref cx, ref cy, ecx, ecy, rx, ry, t0, sweep);
    }

    private static void EllipseArcParam(Action<PathCommand> emit, ref double cx, ref double cy, double ocx, double ocy,
        double rx, double ry, double t0, double sweep)
    {
        if (rx == 0 || ry == 0 || sweep == 0) return;
        int segs = Math.Clamp((int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 2) - 1e-9), 1, 64);
        double step = sweep / segs, a = t0;
        for (int s = 0; s < segs; s++)
        {
            double b = a + step, k = 4.0 / 3 * Math.Tan((b - a) / 4);
            emit(new PathCommand(PathCommandKind.CubicTo,
                ocx + rx * (Math.Cos(a) - k * Math.Sin(a)), ocy + ry * (Math.Sin(a) + k * Math.Cos(a)),
                ocx + rx * (Math.Cos(b) + k * Math.Sin(b)), ocy + ry * (Math.Sin(b) - k * Math.Cos(b)),
                ocx + rx * Math.Cos(b), ocy + ry * Math.Sin(b)));
            a = b;
        }
        cx = ocx + rx * Math.Cos(t0 + sweep);
        cy = ocy + ry * Math.Sin(t0 + sweep);
    }

    private const string Commands = "MLCZNFSTUAWBVXYQG";

    private static bool IsCommand(string tok) => tok.Length == 1 && Commands.IndexOf(tok[0]) >= 0;

    /// <summary>Splits an enhanced path or text-areas value: single-letter commands, numbers, ?equation and $modifier
    /// references, and keywords (left, top, ...). Separators are white space and commas; a command may touch a number.</summary>
    private static List<string> Tokens(string s)
    {
        var list = new List<string>();
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c) || c == ',') { i++; continue; }
            int start = i;
            if (c == '?' || c == '$')
            {
                i++;
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
            }
            else if (char.IsLetter(c))
            {
                while (i < s.Length && char.IsLetter(s[i])) i++;
            }
            else if (char.IsDigit(c) || c == '.' || c == '-' || c == '+')
            {
                i++;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.'
                    || ((s[i] == 'e' || s[i] == 'E') && i + 1 < s.Length && (char.IsDigit(s[i + 1]) || s[i + 1] == '-' || s[i + 1] == '+'))
                    || ((s[i] == '-' || s[i] == '+') && (s[i - 1] == 'e' || s[i - 1] == 'E')))) i++;
            }
            else
            {
                i++;
            }
            list.Add(s[start..i]);
        }
        return list;
    }

    // ---- Parameters and formulas ------------------------------------------------------------------------------

    private double Param(string tok)
    {
        if (tok.StartsWith('?')) return Equation(tok[1..]);
        if (tok.StartsWith('$')) return Modifier(tok[1..]);
        if (double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v)) return v;
        return Keyword(tok) ?? throw new GeometryException($"Unknown path parameter '{tok}'.");
    }

    private double Modifier(string index)
    {
        if (!int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out int i) || i < 0)
            throw new GeometryException($"Bad modifier reference '${index}'.");
        return i < _modifiers.Count ? _modifiers[i] : 0;
    }

    private double? Keyword(string k) => k switch
    {
        "left" => _vx,
        "top" => _vy,
        "right" => _vx + _vw,
        "bottom" => _vy + _vh,
        "width" => _vw,
        "height" => _vh,
        "logwidth" => _logW,
        "logheight" => _logH,
        "xstretch" or "ystretch" => 0,
        "hasstroke" or "hasfill" => 1,
        "pi" => Math.PI,
        _ => null,
    };

    private double Equation(string name)
    {
        if (_values.TryGetValue(name, out double v)) return v;
        if (!_formulas.TryGetValue(name, out string? f)) throw new GeometryException($"The equation '{name}' is not defined.");
        if (!_evaluating.Add(name)) throw new GeometryException($"The equation '{name}' refers to itself.");
        if (_ctx.Options.MaxFormulaSteps is int max && ++_steps > max) throw _ctx.Limit(SlidesLimit.FormulaSteps, _steps, max, _part);
        RuntimeHelpersGuard();
        try
        {
            var p = new FormulaParser(f, this);
            v = p.Parse();
            if (!double.IsFinite(v)) v = 0;
            _values[name] = v;
            return v;
        }
        finally
        {
            _evaluating.Remove(name);
        }
    }

    private void RuntimeHelpersGuard()
    {
        if (_evaluating.Count > 64) System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
    }

    /// <summary>A recursive-descent parser for draw:formula: + - * /, unary minus, parentheses, numbers, ?equation,
    /// $modifier, the keywords, and the functions abs, sqrt, sin, cos, tan, atan (radians), atan2, min, max, if.</summary>
    private sealed class FormulaParser
    {
        private readonly string _s;
        private readonly EnhancedGeometry _g;
        private int _i;
        private int _depth;

        public FormulaParser(string s, EnhancedGeometry g)
        {
            _s = s;
            _g = g;
        }

        public double Parse()
        {
            double v = Sum();
            Skip();
            if (_i < _s.Length) throw new GeometryException($"Unexpected '{_s[_i]}' in the formula '{_s}'.");
            return v;
        }

        private void Skip() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }

        private double Sum()
        {
            double v = Product();
            while (true)
            {
                Skip();
                if (_i < _s.Length && _s[_i] == '+') { _i++; v += Product(); }
                else if (_i < _s.Length && _s[_i] == '-') { _i++; v -= Product(); }
                else return v;
            }
        }

        private double Product()
        {
            double v = Unary();
            while (true)
            {
                Skip();
                if (_i < _s.Length && _s[_i] == '*') { _i++; v *= Unary(); }
                else if (_i < _s.Length && _s[_i] == '/') { _i++; double d = Unary(); v = d == 0 ? 0 : v / d; }
                else return v;
            }
        }

        private double Unary()
        {
            Skip();
            if (_i < _s.Length && _s[_i] == '-') { _i++; return -Unary(); }
            if (_i < _s.Length && _s[_i] == '+') { _i++; return Unary(); }
            return Primary();
        }

        private double Primary()
        {
            if (++_depth > 64) throw new GeometryException("A formula is nested too deeply.");
            try
            {
                Skip();
                if (_i >= _s.Length) throw new GeometryException($"The formula '{_s}' ends early.");
                char c = _s[_i];
                if (c == '(')
                {
                    _i++;
                    double v = Sum();
                    Expect(')');
                    return v;
                }
                if (c == '?' || c == '$')
                {
                    int st = _i++;
                    while (_i < _s.Length && (char.IsLetterOrDigit(_s[_i]) || _s[_i] == '_')) _i++;
                    return _g.Param(_s[st.._i]);
                }
                if (char.IsDigit(c) || c == '.')
                {
                    int st = _i;
                    while (_i < _s.Length && (char.IsDigit(_s[_i]) || _s[_i] == '.' || _s[_i] == 'e' || _s[_i] == 'E'
                        || ((_s[_i] == '-' || _s[_i] == '+') && (_s[_i - 1] == 'e' || _s[_i - 1] == 'E')))) _i++;
                    return double.TryParse(_s.AsSpan(st, _i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ? n
                        : throw new GeometryException($"Bad number in the formula '{_s}'.");
                }
                if (char.IsLetter(c))
                {
                    int st = _i;
                    while (_i < _s.Length && char.IsLetterOrDigit(_s[_i])) _i++;
                    string word = _s[st.._i];
                    Skip();
                    if (_i < _s.Length && _s[_i] == '(')
                    {
                        _i++;
                        var args = new List<double> { Sum() };
                        Skip();
                        while (_i < _s.Length && _s[_i] == ',') { _i++; args.Add(Sum()); Skip(); }
                        Expect(')');
                        return Function(word, args);
                    }
                    return _g.Keyword(word) ?? throw new GeometryException($"Unknown name '{word}' in the formula '{_s}'.");
                }
                throw new GeometryException($"Unexpected '{c}' in the formula '{_s}'.");
            }
            finally
            {
                _depth--;
            }
        }

        private void Expect(char c)
        {
            Skip();
            if (_i >= _s.Length || _s[_i] != c) throw new GeometryException($"Expected '{c}' in the formula '{_s}'.");
            _i++;
        }

        private double Function(string name, List<double> a)
        {
            double A(int i) => i < a.Count ? a[i] : throw new GeometryException($"Too few arguments to {name} in '{_s}'.");
            return name switch
            {
                "abs" => Math.Abs(A(0)),
                "sqrt" => Math.Sqrt(Math.Max(0, A(0))),
                "sin" => Math.Sin(A(0)),
                "cos" => Math.Cos(A(0)),
                "tan" => Math.Tan(A(0)),
                "atan" => Math.Atan(A(0)),
                "atan2" => Math.Atan2(A(0), A(1)),
                "min" => Math.Min(A(0), A(1)),
                "max" => Math.Max(A(0), A(1)),
                "if" => A(0) > 0 ? A(1) : A(2),
                _ => throw new GeometryException($"Unknown function '{name}' in '{_s}'."),
            };
        }
    }
}

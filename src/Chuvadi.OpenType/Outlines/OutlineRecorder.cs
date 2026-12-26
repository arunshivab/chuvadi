using System;

namespace Chuvadi.OpenType.Outlines;

/// <summary>
/// The per-thread buffer an outline is built into before it is given to a sink (all or nothing), with scratch space
/// for TrueType points and the CFF pen. One is rented per call and returned after it; a sink that draws another glyph
/// from inside a callback gets a buffer of its own.
/// </summary>
internal sealed class OutlineRecorder
{
    [ThreadStatic]
    private static OutlineRecorder? t_cached;

    // Recorded commands: one verb each, with 0, 2, 4 or 6 coordinates.
    private byte[] _verbs = new byte[64];
    private double[] _coords = new double[256];
    private int _verbCount;
    private int _coordCount;
    private bool _nonFinite;

    // CFF pen: a moveto is held until a segment follows it; a new moveto or the end closes an open contour.
    private double _penX;
    private double _penY;
    private bool _open;

    // CFF transform: the FontMatrix scaled to units per em, and the seac accent offset in charstring units.
    private bool _transform;
    private double _a = 1;
    private double _b;
    private double _c;
    private double _d = 1;
    private double _e;
    private double _f;
    private double _offsetX;
    private double _offsetY;

    // TrueType scratch: points, on-curve flags and contour end indices, absolute within the glyph.
    internal double[] Xs = new double[128];
    internal double[] Ys = new double[128];
    internal bool[] On = new bool[128];
    internal int PointCount;
    internal int[] Ends = new int[16];
    internal int EndCount;
    internal int[] Ancestors = new int[16];
    internal byte[] Flags = new byte[128];

    internal int VerbCount => _verbCount;

    /// <summary>Whether a recorded coordinate is infinite or NaN.</summary>
    internal bool HasNonFinite => _nonFinite;

    /// <summary>Why the last glyph read was Malformed, when the reader knows (internal; for build reports).</summary>
    internal string? FailureReason { get; set; }

    /// <summary>Why the last glyph read was Repaired, when the reader knows (internal; for build reports).</summary>
    // TRACE R-OT-0089
    internal string? RepairReason { get; set; }

    internal static OutlineRecorder Rent()
    {
        OutlineRecorder r = t_cached ?? new OutlineRecorder();
        t_cached = null;
        r.Reset();
        return r;
    }

    internal static void Return(OutlineRecorder r)
    {
        // A buffer grown by a very large glyph isn't kept.
        if (r._coords.Length <= 1 << 20 && r.Xs.Length <= 1 << 18)
        {
            t_cached = r;
        }
    }

    internal void Reset()
    {
        _verbCount = 0;
        _coordCount = 0;
        _nonFinite = false;
        _open = false;
        _penX = 0;
        _penY = 0;
        _transform = false;
        _a = 1;
        _b = 0;
        _c = 0;
        _d = 1;
        _e = 0;
        _f = 0;
        _offsetX = 0;
        _offsetY = 0;
        PointCount = 0;
        EndCount = 0;
        FailureReason = null;
        RepairReason = null;
    }

    // ---- CFF pen ----

    /// <summary>Sets the transform applied to CFF pen coordinates: x' = a x + c y + e, y' = b x + d y + f.</summary>
    internal void SetTransform(double a, double b, double c, double d, double e, double f)
    {
        _transform = true;
        _a = a;
        _b = b;
        _c = c;
        _d = d;
        _e = e;
        _f = f;
    }

    /// <summary>Sets the offset added to CFF pen coordinates before the transform (the seac accent's origin).</summary>
    internal void SetOffset(double x, double y)
    {
        _offsetX = x;
        _offsetY = y;
    }

    // TRACE R-OT-0064
    internal void PenMoveTo(double x, double y)
    {
        PenEnd();
        _penX = x;
        _penY = y;
    }

    internal void PenLineTo(double x, double y)
    {
        PenStart();
        Map(x, y, out double tx, out double ty);
        Add(GlyphOutlineVerb.LineTo, tx, ty);
        _penX = x;
        _penY = y;
    }

    internal void PenCurveTo(double x1, double y1, double x2, double y2, double x3, double y3)
    {
        PenStart();
        Map(x1, y1, out double ax, out double ay);
        Map(x2, y2, out double bx, out double by);
        Map(x3, y3, out double cx, out double cy);
        Add(GlyphOutlineVerb.CubicTo, ax, ay, bx, by, cx, cy);
        _penX = x3;
        _penY = y3;
    }

    /// <summary>Closes an open contour and drops a moveto that no segment followed.</summary>
    internal void PenEnd()
    {
        if (_open)
        {
            Add(GlyphOutlineVerb.ClosePath);
            _open = false;
        }

    }

    private void PenStart()
    {
        if (!_open)
        {
            // A segment with no moveto before it starts at the current point, (0, 0) at first.
            Map(_penX, _penY, out double x, out double y);
            Add(GlyphOutlineVerb.MoveTo, x, y);
            _open = true;
        }
    }

    private void Map(double x, double y, out double tx, out double ty)
    {
        x += _offsetX;
        y += _offsetY;
        if (_transform)
        {
            tx = (_a * x) + (_c * y) + _e;
            ty = (_b * x) + (_d * y) + _f;
        }
        else
        {
            tx = x;
            ty = y;
        }
    }

    // ---- Direct commands (TrueType) ----

    internal void MoveTo(double x, double y) => Add(GlyphOutlineVerb.MoveTo, x, y);

    internal void LineTo(double x, double y) => Add(GlyphOutlineVerb.LineTo, x, y);

    internal void QuadraticTo(double cx, double cy, double x, double y) => Add(GlyphOutlineVerb.QuadraticTo, cx, cy, x, y);

    internal void ClosePath() => Add(GlyphOutlineVerb.ClosePath);

    private void Add(GlyphOutlineVerb verb)
    {
        Reserve(0);
        _verbs[_verbCount++] = (byte)verb;
    }

    private void Add(GlyphOutlineVerb verb, double x, double y)
    {
        _nonFinite |= !double.IsFinite(x) || !double.IsFinite(y);
        Reserve(2);
        _verbs[_verbCount++] = (byte)verb;
        _coords[_coordCount++] = x;
        _coords[_coordCount++] = y;
    }

    private void Add(GlyphOutlineVerb verb, double x1, double y1, double x, double y)
    {
        _nonFinite |= !double.IsFinite(x1) || !double.IsFinite(y1) || !double.IsFinite(x) || !double.IsFinite(y);
        Reserve(4);
        _verbs[_verbCount++] = (byte)verb;
        _coords[_coordCount++] = x1;
        _coords[_coordCount++] = y1;
        _coords[_coordCount++] = x;
        _coords[_coordCount++] = y;
    }

    private void Add(GlyphOutlineVerb verb, double x1, double y1, double x2, double y2, double x, double y)
    {
        _nonFinite |= !double.IsFinite(x1) || !double.IsFinite(y1) || !double.IsFinite(x2) || !double.IsFinite(y2)
            || !double.IsFinite(x) || !double.IsFinite(y);
        Reserve(6);
        _verbs[_verbCount++] = (byte)verb;
        _coords[_coordCount++] = x1;
        _coords[_coordCount++] = y1;
        _coords[_coordCount++] = x2;
        _coords[_coordCount++] = y2;
        _coords[_coordCount++] = x;
        _coords[_coordCount++] = y;
    }

    private void Reserve(int coords)
    {
        if (_verbCount == _verbs.Length)
        {
            Array.Resize(ref _verbs, _verbs.Length * 2);
        }

        if (_coordCount + coords > _coords.Length)
        {
            Array.Resize(ref _coords, Math.Max(_coords.Length * 2, _coordCount + coords));
        }
    }

    // ---- TrueType scratch ----

    internal void AddPoint(double x, double y, bool on)
    {
        if (PointCount == Xs.Length)
        {
            int n = Xs.Length * 2;
            Array.Resize(ref Xs, n);
            Array.Resize(ref Ys, n);
            Array.Resize(ref On, n);
        }

        Xs[PointCount] = x;
        Ys[PointCount] = y;
        On[PointCount] = on;
        PointCount++;
    }

    internal void AddEnd(int index)
    {
        if (EndCount == Ends.Length)
        {
            Array.Resize(ref Ends, Ends.Length * 2);
        }

        Ends[EndCount++] = index;
    }

    // ---- Output ----

    /// <summary>Gives the recorded commands to a sink, in order.</summary>
    internal void Replay<TSink>(ref TSink sink)
        where TSink : IGlyphOutlineSink
    {
        int c = 0;
        for (int i = 0; i < _verbCount; i++)
        {
            switch ((GlyphOutlineVerb)_verbs[i])
            {
                case GlyphOutlineVerb.MoveTo:
                    sink.MoveTo(_coords[c], _coords[c + 1]);
                    c += 2;
                    break;
                case GlyphOutlineVerb.LineTo:
                    sink.LineTo(_coords[c], _coords[c + 1]);
                    c += 2;
                    break;
                case GlyphOutlineVerb.QuadraticTo:
                    sink.QuadraticTo(_coords[c], _coords[c + 1], _coords[c + 2], _coords[c + 3]);
                    c += 4;
                    break;
                case GlyphOutlineVerb.CubicTo:
                    sink.CubicTo(_coords[c], _coords[c + 1], _coords[c + 2], _coords[c + 3], _coords[c + 4], _coords[c + 5]);
                    c += 6;
                    break;
                default:
                    sink.ClosePath();
                    break;
            }
        }
    }

    /// <summary>The recorded commands as a new list.</summary>
    internal GlyphOutlineCommand[] ToCommands()
    {
        GlyphOutlineCommand[] list = new GlyphOutlineCommand[_verbCount];
        int c = 0;
        for (int i = 0; i < _verbCount; i++)
        {
            GlyphOutlineVerb v = (GlyphOutlineVerb)_verbs[i];
            switch (v)
            {
                case GlyphOutlineVerb.MoveTo:
                case GlyphOutlineVerb.LineTo:
                    list[i] = new GlyphOutlineCommand(v, 0, 0, 0, 0, _coords[c], _coords[c + 1]);
                    c += 2;
                    break;
                case GlyphOutlineVerb.QuadraticTo:
                    list[i] = new GlyphOutlineCommand(v, _coords[c], _coords[c + 1], 0, 0, _coords[c + 2], _coords[c + 3]);
                    c += 4;
                    break;
                case GlyphOutlineVerb.CubicTo:
                    list[i] = new GlyphOutlineCommand(v, _coords[c], _coords[c + 1], _coords[c + 2], _coords[c + 3], _coords[c + 4], _coords[c + 5]);
                    c += 6;
                    break;
                default:
                    list[i] = new GlyphOutlineCommand(v, 0, 0, 0, 0, 0, 0);
                    break;
            }
        }

        return list;
    }

    // TRACE R-OT-0066
    /// <summary>
    /// The exact box of the recorded outline: every contour start and segment end, and the extremes of each curve
    /// between its ends; rounded outwards to whole units.
    /// </summary>
    internal bool TryGetBounds(out GlyphBounds bounds)
    {
        double minX = double.MaxValue;
        double minY = double.MaxValue;
        double maxX = double.MinValue;
        double maxY = double.MinValue;
        double x0 = 0;
        double y0 = 0;
        bool any = false;
        int c = 0;
        for (int i = 0; i < _verbCount; i++)
        {
            switch ((GlyphOutlineVerb)_verbs[i])
            {
                case GlyphOutlineVerb.MoveTo:
                case GlyphOutlineVerb.LineTo:
                    x0 = _coords[c];
                    y0 = _coords[c + 1];
                    Include(x0, y0);
                    c += 2;
                    break;
                case GlyphOutlineVerb.QuadraticTo:
                    {
                        double cx = _coords[c];
                        double cy = _coords[c + 1];
                        double x = _coords[c + 2];
                        double y = _coords[c + 3];
                        QuadExtremes(x0, cx, x, true);
                        QuadExtremes(y0, cy, y, false);
                        x0 = x;
                        y0 = y;
                        Include(x, y);
                        c += 4;
                        break;
                    }

                case GlyphOutlineVerb.CubicTo:
                    {
                        double x1 = _coords[c];
                        double y1 = _coords[c + 1];
                        double x2 = _coords[c + 2];
                        double y2 = _coords[c + 3];
                        double x = _coords[c + 4];
                        double y = _coords[c + 5];
                        CubicExtremes(x0, x1, x2, x, true);
                        CubicExtremes(y0, y1, y2, y, false);
                        x0 = x;
                        y0 = y;
                        Include(x, y);
                        c += 6;
                        break;
                    }

                default:
                    break;
            }
        }

        if (!any)
        {
            bounds = default;
            return false;
        }

        bounds = new GlyphBounds((int)Math.Floor(minX), (int)Math.Floor(minY), (int)Math.Ceiling(maxX), (int)Math.Ceiling(maxY));
        return true;

        void Include(double x, double y)
        {
            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
            any = true;
        }

        void IncludeAxis(double v, bool isX)
        {
            if (isX)
            {
                minX = Math.Min(minX, v);
                maxX = Math.Max(maxX, v);
            }
            else
            {
                minY = Math.Min(minY, v);
                maxY = Math.Max(maxY, v);
            }
        }

        void QuadExtremes(double p0, double p1, double p2, bool isX)
        {
            double den = p0 - (2 * p1) + p2;
            if (Math.Abs(den) > 1e-12)
            {
                double t = (p0 - p1) / den;
                if (t > 0 && t < 1)
                {
                    double u = 1 - t;
                    IncludeAxis((u * u * p0) + (2 * u * t * p1) + (t * t * p2), isX);
                }
            }
        }

        void CubicExtremes(double p0, double p1, double p2, double p3, bool isX)
        {
            // The derivative's roots in (0, 1), as the CFF bounds reader finds them (R-OT-0029).
            double a = p3 - (3 * p2) + (3 * p1) - p0;
            double b = 2 * (p2 - (2 * p1) + p0);
            double cc = p1 - p0;
            if (Math.Abs(a) < 1e-12)
            {
                if (Math.Abs(b) > 1e-12)
                {
                    Root(-cc / b);
                }
            }
            else
            {
                double disc = (b * b) - (4 * a * cc);
                if (disc >= 0)
                {
                    double sq = Math.Sqrt(disc);
                    Root((-b + sq) / (2 * a));
                    Root((-b - sq) / (2 * a));
                }
            }

            void Root(double t)
            {
                if (t > 0 && t < 1)
                {
                    double u = 1 - t;
                    IncludeAxis((u * u * u * p0) + (3 * u * u * t * p1) + (3 * u * t * t * p2) + (t * t * t * p3), isX);
                }
            }
        }
    }
}

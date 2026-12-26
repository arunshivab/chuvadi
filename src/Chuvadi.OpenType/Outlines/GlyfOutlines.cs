using System;
using System.Threading;
using Chuvadi.OpenType.Internal;

namespace Chuvadi.OpenType.Outlines;

/// <summary>Reads TrueType outlines from 'glyf', located through 'loca': simple glyphs and composites.</summary>
internal static class GlyfOutlines
{
    private const int OnCurve = 0x01;
    private const int XShort = 0x02;
    private const int YShort = 0x04;
    private const int Repeat = 0x08;
    private const int XSameOrPositive = 0x10;
    private const int YSameOrPositive = 0x20;

    private const int ArgsAreWords = 0x0001;
    private const int ArgsAreXyValues = 0x0002;
    private const int WeHaveAScale = 0x0008;
    private const int MoreComponents = 0x0020;
    private const int WeHaveAnXAndYScale = 0x0040;
    private const int WeHaveATwoByTwo = 0x0080;
    private const int ScaledComponentOffset = 0x0800;
    private const int UnscaledComponentOffset = 0x1000;

    // The most points and contours 'maxp' can declare for a glyph (maxCompositePoints and maxCompositeContours are uint16).
    private const int MaxPoints = 65_535;

    // TRACE R-OT-0061
    internal static GlyphOutlineStatus Read(ReadOnlySpan<byte> glyf, ReadOnlySpan<byte> loca, int indexToLocFormat, int glyphCount,
        int glyphId, GlyphOutlineOptions options, CancellationToken cancellationToken, OutlineRecorder r)
    {
        Reader reader = new Reader(glyf, loca, indexToLocFormat, glyphCount, options, cancellationToken, r);
        GlyphOutlineStatus status = reader.Decode(glyphId, 0);
        if (status != GlyphOutlineStatus.Drawn)
        {
            return status;
        }

        if (r.PointCount == 0)
        {
            return GlyphOutlineStatus.Empty;
        }

        EmitContours(r);
        return GlyphOutlineStatus.Drawn;
    }

    // TRACE R-OT-0062
    /// <summary>Turns the points into commands: two off-curve points in a row imply an on-curve point midway.</summary>
    private static void EmitContours(OutlineRecorder r)
    {
        int first = 0;
        for (int c = 0; c < r.EndCount; c++)
        {
            int last = r.Ends[c];
            int n = last - first + 1;
            if (n > 0)
            {
                EmitContour(r, first, n);
            }

            first = last + 1;
        }
    }

    private static void EmitContour(OutlineRecorder r, int first, int n)
    {
        double[] xs = r.Xs;
        double[] ys = r.Ys;
        bool[] on = r.On;
        int last = first + n - 1;

        // The start point: the first point if it is on the curve, else the last if that is, else their midpoint.
        double sx;
        double sy;
        int from;
        int count;
        if (on[first])
        {
            sx = xs[first];
            sy = ys[first];
            from = first + 1;
            count = n - 1;
        }
        else if (on[last])
        {
            sx = xs[last];
            sy = ys[last];
            from = first;
            count = n - 1;
        }
        else
        {
            sx = (xs[last] + xs[first]) / 2;
            sy = (ys[last] + ys[first]) / 2;
            from = first;
            count = n;
        }

        r.MoveTo(sx, sy);
        bool pending = false;
        double px = 0;
        double py = 0;
        for (int k = 0; k < count; k++)
        {
            int i = from + k;
            double x = xs[i];
            double y = ys[i];
            if (on[i])
            {
                if (pending)
                {
                    r.QuadraticTo(px, py, x, y);
                    pending = false;
                }
                else
                {
                    r.LineTo(x, y);
                }
            }
            else
            {
                if (pending)
                {
                    r.QuadraticTo(px, py, (px + x) / 2, (py + y) / 2);
                }

                px = x;
                py = y;
                pending = true;
            }
        }

        // Back to the start: a curve when a control point is waiting; otherwise the close draws the line.
        if (pending)
        {
            r.QuadraticTo(px, py, sx, sy);
        }

        r.ClosePath();
    }

    private ref struct Reader
    {
        private readonly ReadOnlySpan<byte> _glyf;
        private readonly ReadOnlySpan<byte> _loca;
        private readonly int _locFormat;
        private readonly int _glyphCount;
        private readonly GlyphOutlineOptions _options;
        private readonly CancellationToken _cancellationToken;
        private readonly OutlineRecorder _r;
        private int _components;

        internal Reader(ReadOnlySpan<byte> glyf, ReadOnlySpan<byte> loca, int locFormat, int glyphCount, GlyphOutlineOptions options,
            CancellationToken cancellationToken, OutlineRecorder r)
        {
            _glyf = glyf;
            _loca = loca;
            _locFormat = locFormat;
            _glyphCount = glyphCount;
            _options = options;
            _cancellationToken = cancellationToken;
            _r = r;
            _components = 0;
        }

        // TRACE R-OT-0090
        // A Malformed glyph records why, for build reports.
        private readonly GlyphOutlineStatus Damaged(string reason)
        {
            _r.FailureReason ??= reason;
            return GlyphOutlineStatus.Malformed;
        }

        /// <summary>Appends the glyph's points and contours; <paramref name="depth"/> is the number of composites around it.</summary>
        internal GlyphOutlineStatus Decode(int glyphId, int depth)
        {
            if (!TryGetRange(glyphId, out int start, out int end))
            {
                return Damaged("the glyph's 'loca' entry points outside 'glyf'");
            }

            if (start == end)
            {
                return GlyphOutlineStatus.Drawn; // No outline: contributes nothing.
            }

            ReadOnlySpan<byte> g = _glyf.Slice(start, end - start);
            if (g.Length < 10)
            {
                return Damaged("the glyph header is cut off");
            }

            int contours = BigEndian.I16(g, 0);
            return contours >= 0 ? Simple(g, contours) : Composite(g, glyphId, depth);
        }

        // TRACE R-OT-0025
        private bool TryGetRange(int glyphId, out int start, out int end)
        {
            start = 0;
            end = 0;
            if ((uint)glyphId >= (uint)_glyphCount)
            {
                return false;
            }

            long s;
            long e;
            if (_locFormat == 0)
            {
                if (!BigEndian.Has(_loca, (glyphId + 1) * 2, 2))
                {
                    return false;
                }

                s = BigEndian.U16(_loca, glyphId * 2) * 2L;
                e = BigEndian.U16(_loca, (glyphId + 1) * 2) * 2L;
            }
            else
            {
                if (!BigEndian.Has(_loca, (glyphId + 1) * 4, 4))
                {
                    return false;
                }

                s = BigEndian.U32(_loca, glyphId * 4);
                e = BigEndian.U32(_loca, (glyphId + 1) * 4);
            }

            if (s > e || e > _glyf.Length)
            {
                return false;
            }

            start = (int)s;
            end = (int)e;
            return true;
        }

        // TRACE R-OT-0061
        private GlyphOutlineStatus Simple(ReadOnlySpan<byte> g, int contours)
        {
            int p = 10;
            if (!BigEndian.Has(g, p, (2 * contours) + 2))
            {
                return Damaged("the contour end points are cut off");
            }

            int baseIndex = _r.PointCount;
            int previous = -1;
            for (int c = 0; c < contours; c++)
            {
                int e = BigEndian.U16(g, p + (2 * c));
                if (e <= previous)
                {
                    return Damaged("the contour end points don't increase"); // End points must increase.
                }

                previous = e;
            }

            int points = previous + 1;

            // TRACE R-OT-0070
            if (_r.PointCount + points > MaxPoints || _r.EndCount + contours > MaxPoints)
            {
                return GlyphOutlineStatus.LimitExceeded;
            }

            p += 2 * contours;
            int instructionLength = BigEndian.U16(g, p);
            p += 2 + instructionLength;
            if (p > g.Length)
            {
                return Damaged("the instructions run past the glyph's data");
            }

            if (_r.Flags.Length < points)
            {
                _r.Flags = new byte[Math.Max(points, _r.Flags.Length * 2)];
            }

            byte[] flagBuffer = _r.Flags;

            // Flags, with repeats; they may not run past the point count.
            int n = 0;
            while (n < points)
            {
                if (p >= g.Length)
                {
                    return Damaged("the point flags are cut off");
                }

                byte f = g[p++];
                int times = 1;
                if ((f & Repeat) != 0)
                {
                    if (p >= g.Length)
                    {
                        return Damaged("a repeated point flag is cut off");
                    }

                    times += g[p++];
                }

                if (n + times > points)
                {
                    return Damaged("a repeated point flag runs past the last point");
                }

                for (int k = 0; k < times; k++)
                {
                    flagBuffer[n++] = f;
                }
            }

            // x coordinates, then y coordinates, each a delta from the previous point.
            int xStart = _r.PointCount;
            double v = 0;
            for (int i = 0; i < points; i++)
            {
                byte f = flagBuffer[i];
                if (!ReadDelta(g, ref p, f, XShort, XSameOrPositive, out int d))
                {
                    return Damaged("the x coordinates are cut off");
                }

                v += d;
                _r.AddPoint(v, 0, (f & OnCurve) != 0);
            }

            v = 0;
            for (int i = 0; i < points; i++)
            {
                if (!ReadDelta(g, ref p, flagBuffer[i], YShort, YSameOrPositive, out int d))
                {
                    return Damaged("the y coordinates are cut off");
                }

                v += d;
                _r.Ys[xStart + i] = v;
            }

            for (int c = 0; c < contours; c++)
            {
                _r.AddEnd(baseIndex + BigEndian.U16(g, 10 + (2 * c)));
            }

            return GlyphOutlineStatus.Drawn;
        }

        private static bool ReadDelta(ReadOnlySpan<byte> g, ref int p, byte f, int shortBit, int sameBit, out int d)
        {
            if ((f & shortBit) != 0)
            {
                if (p >= g.Length)
                {
                    d = 0;
                    return false;
                }

                d = (f & sameBit) != 0 ? g[p] : -g[p];
                p++;
                return true;
            }

            if ((f & sameBit) != 0)
            {
                d = 0;
                return true;
            }

            if (!BigEndian.Has(g, p, 2))
            {
                d = 0;
                return false;
            }

            d = BigEndian.I16(g, p);
            p += 2;
            return true;
        }

        // TRACE R-OT-0063
        private GlyphOutlineStatus Composite(ReadOnlySpan<byte> g, int glyphId, int depth)
        {
            if (depth + 1 > _options.MaxCompositeDepth)
            {
                return GlyphOutlineStatus.LimitExceeded;
            }

            if (_r.Ancestors.Length <= depth)
            {
                Array.Resize(ref _r.Ancestors, Math.Max(_r.Ancestors.Length * 2, depth + 1));
            }

            _r.Ancestors[depth] = glyphId;
            int compositeBase = _r.PointCount;
            int p = 10;
            int flags;
            do
            {
                _cancellationToken.ThrowIfCancellationRequested();
                if (++_components > _options.MaxComponents)
                {
                    return GlyphOutlineStatus.LimitExceeded;
                }

                if (!BigEndian.Has(g, p, 4))
                {
                    return Damaged("a composite component's header is cut off");
                }

                flags = BigEndian.U16(g, p);
                int child = BigEndian.U16(g, p + 2);
                p += 4;

                int arg1;
                int arg2;
                bool xy = (flags & ArgsAreXyValues) != 0;
                if ((flags & ArgsAreWords) != 0)
                {
                    if (!BigEndian.Has(g, p, 4))
                    {
                        return Damaged("a composite component's offsets are cut off");
                    }

                    arg1 = xy ? BigEndian.I16(g, p) : BigEndian.U16(g, p);
                    arg2 = xy ? BigEndian.I16(g, p + 2) : BigEndian.U16(g, p + 2);
                    p += 4;
                }
                else
                {
                    if (!BigEndian.Has(g, p, 2))
                    {
                        return Damaged("a composite component's offsets are cut off");
                    }

                    arg1 = xy ? BigEndian.I8(g, p) : BigEndian.U8(g, p);
                    arg2 = xy ? BigEndian.I8(g, p + 1) : BigEndian.U8(g, p + 1);
                    p += 2;
                }

                // The transform: x' = a x + c y, y' = b x + d y (xscale, scale01, scale10, yscale in that order).
                double a = 1;
                double b = 0;
                double c = 0;
                double d = 1;
                bool scaled = false;
                if ((flags & WeHaveAScale) != 0)
                {
                    if (!BigEndian.Has(g, p, 2))
                    {
                        return Damaged("a composite component's scale is cut off");
                    }

                    a = d = F2Dot14(g, p);
                    p += 2;
                    scaled = true;
                }
                else if ((flags & WeHaveAnXAndYScale) != 0)
                {
                    if (!BigEndian.Has(g, p, 4))
                    {
                        return Damaged("a composite component's scale is cut off");
                    }

                    a = F2Dot14(g, p);
                    d = F2Dot14(g, p + 2);
                    p += 4;
                    scaled = true;
                }
                else if ((flags & WeHaveATwoByTwo) != 0)
                {
                    if (!BigEndian.Has(g, p, 8))
                    {
                        return Damaged("a composite component's scale is cut off");
                    }

                    a = F2Dot14(g, p);
                    b = F2Dot14(g, p + 2);
                    c = F2Dot14(g, p + 4);
                    d = F2Dot14(g, p + 6);
                    p += 8;
                    scaled = true;
                }

                // A component that is the glyph itself or one around it would never end.
                for (int k = 0; k <= depth; k++)
                {
                    if (_r.Ancestors[k] == child)
                    {
                        return GlyphOutlineStatus.LimitExceeded;
                    }
                }

                int childStart = _r.PointCount;
                GlyphOutlineStatus status = Decode(child, depth + 1);
                if (status != GlyphOutlineStatus.Drawn)
                {
                    return status;
                }

                int childEnd = _r.PointCount;
                if (scaled)
                {
                    for (int i = childStart; i < childEnd; i++)
                    {
                        double x = _r.Xs[i];
                        double y = _r.Ys[i];
                        _r.Xs[i] = (a * x) + (c * y);
                        _r.Ys[i] = (b * x) + (d * y);
                    }
                }

                double dx;
                double dy;
                if (xy)
                {
                    dx = arg1;
                    dy = arg2;
                    // TRACE R-OT-0063
                    if (scaled && (flags & ScaledComponentOffset) != 0 && (flags & UnscaledComponentOffset) == 0)
                    {
                        double ox = dx;
                        dx = (a * ox) + (c * dy);
                        dy = (b * ox) + (d * dy);
                    }
                }
                else
                {
                    // Point matching: the parent's point arg1 (numbered from this composite's first point, among the
                    // components read so far) meets the child's point arg2 (numbered within the child).
                    int parentPoints = childStart - compositeBase;
                    int childPoints = childEnd - childStart;
                    if (arg1 >= parentPoints || arg2 >= childPoints)
                    {
                        bool phantom = (arg1 >= parentPoints && arg1 < parentPoints + 4) || (arg2 >= childPoints && arg2 < childPoints + 4);
                        bool outside = arg1 >= parentPoints + 4 || arg2 >= childPoints + 4;
                        return phantom && !outside ? GlyphOutlineStatus.NotSupported : Damaged("a composite component's anchor point doesn't exist");
                    }

                    dx = _r.Xs[compositeBase + arg1] - _r.Xs[childStart + arg2];
                    dy = _r.Ys[compositeBase + arg1] - _r.Ys[childStart + arg2];
                }

                if (dx != 0 || dy != 0)
                {
                    for (int i = childStart; i < childEnd; i++)
                    {
                        _r.Xs[i] += dx;
                        _r.Ys[i] += dy;
                    }
                }
            }
            while ((flags & MoreComponents) != 0);

            return GlyphOutlineStatus.Drawn;
        }

        private static double F2Dot14(ReadOnlySpan<byte> g, int p) => BigEndian.I16(g, p) / 16384.0;
    }
}

using System;
using System.Collections.Generic;
using Chuvadi.Pdf.Rendering.DisplayList;

namespace Chuvadi.Print.Pdf.Vector
{
    /// <summary>Shadings (V-14, C-6), tiling patterns (V-15, C-3) and Type 3 glyphs (V-12).</summary>
    internal sealed partial class PageConverter
    {
        internal const string TooManyTilesReason = "a tiling pattern needs more than 4,096 tiles";

        // The four-segment Bézier circle constant: 4/3 (√2 − 1).
        private const double Kappa = 0.5522847498307936;

        private void Type3Element(Type3UseOp glyph, int depth, List<VectorElement> made)
            => made.Add(SubList(glyph.Glyph, depth + 1, glyph.Composition));

        private void TilingElements(TilingPatternOp tiling, int depth, List<VectorElement> made)
        {
            // Chuvadi.Pdf lists the tiles itself up to 4,096; past that it gives the repetition (C-3, D-391).
            if (tiling.IsRepeating) throw new NotVectorException(TooManyTilesReason);
            if (tiling.Tiles.Count == 0) return;
            CheckDepth(depth + 1);
            var tiles = new VectorGroup();
            foreach (AffineMatrix tile in tiling.Tiles)
            {
                Step();
                Count();
                tiles.Children.Add(SubList(tiling.Cell, depth + 2, tile));
            }
            made.Add(tiles);
        }

        private void ShadingElement(ShadingOp op, Look look, PdfRectangleArea area, List<VectorElement> made)
        {
            if (!op.IsExpressible)
                throw new NotVectorException("a function-based or mesh shading (shading type " + op.ShadingType + ")");
            if (op.Stops.Count == 0) return;
            Note(StopsNote);

            VectorMatrix toList = op.ShadingToPage is AffineMatrix m ? Matrix(m) : VectorMatrix.Identity;
            if (!TryInvert(toList, out VectorMatrix toShading))
                throw new NotVectorException("a shading under a transform that is not invertible");

            // The area the shading may paint, in shading space, sets how far the extend clips reach.
            double reach = 0;
            foreach ((double x, double y) in new[] { (area.X1, area.Y1), (area.X2, area.Y1), (area.X2, area.Y2), (area.X1, area.Y2) })
            {
                VectorPoint p = toShading.Transform(new VectorPoint(x, y));
                reach = Math.Max(reach, Math.Max(Distance(p, op.X0, op.Y0), Distance(p, op.X1, op.Y1)));
            }
            reach = (reach * 2) + 1;

            List<VectorGradientStop> stops = Stops(op.Stops);
            VectorGradientBrush brush;
            VectorGeometry? clip = null;
            if (!op.IsRadial)
            {
                double dx = op.X1 - op.X0, dy = op.Y1 - op.Y0;
                double length = Math.Sqrt((dx * dx) + (dy * dy));
                if (!(length > 0)) throw new NotVectorException("an axial shading with no length");
                brush = new VectorLinearGradientBrush(new VectorPoint(op.X0, op.Y0), new VectorPoint(op.X1, op.Y1));
                if (!op.ExtendStart || !op.ExtendEnd) clip = Band(op, dx / length, dy / length, reach, toList);
            }
            else
            {
                var c0 = new VectorPoint(op.X0, op.Y0);
                var c1 = new VectorPoint(op.X1, op.Y1);
                if (op.R0 == 0)
                {
                    brush = new VectorRadialGradientBrush(c0, 0, c1, op.R1);
                    if (!op.ExtendEnd) clip = Circle(new VectorGeometry(), c1, op.R1, toList);
                }
                else if (c0 == c1 && op.R1 > op.R0)
                {
                    // Concentric circles: the same gradient from the centre, with the stops moved out to r0..r1 and the
                    // start colour filling the start circle (or a hole there when the start does not extend).
                    double r0 = op.R0, r1 = op.R1;
                    VectorColor first = stops[0].Color;
                    var moved = new List<VectorGradientStop> { new VectorGradientStop(0, first) };
                    foreach (VectorGradientStop s in stops) moved.Add(new VectorGradientStop((r0 + (s.Offset * (r1 - r0))) / r1, s.Color));
                    stops = moved;
                    brush = new VectorRadialGradientBrush(c0, 0, c1, r1);
                    if (!op.ExtendStart)
                    {
                        clip = new VectorGeometry { FillRule = VectorFillRule.EvenOdd };
                        if (op.ExtendEnd) Square(clip, c1, reach, toList);
                        else Circle(clip, c1, r1, toList);
                        Circle(clip, c0, r0, toList);
                    }
                    else if (!op.ExtendEnd)
                    {
                        clip = Circle(new VectorGeometry(), c1, r1, toList);
                    }
                }
                else
                {
                    throw new NotVectorException("a radial shading whose start circle is not a point");
                }
            }

            foreach (VectorGradientStop s in stops) brush.Stops.Add(s);
            brush.Transform = toList;
            brush.Opacity = Unit(look.Fill);
            made.Add(new VectorPath(VectorGeometry.FromRectangle(area.X1, area.Y1, area.Width, area.Height))
            {
                Fill = brush,
                Clip = clip,
            });
        }

        private static List<VectorGradientStop> Stops(IReadOnlyList<ShadingStop> stops)
        {
            var list = new List<VectorGradientStop>(stops.Count);
            double last = 0;
            foreach (ShadingStop s in stops)
            {
                double offset = Math.Max(last, Math.Clamp(double.IsNaN(s.Offset) ? 0 : s.Offset, 0, 1));
                list.Add(new VectorGradientStop(offset, VectorColor.FromUnit(s.R, s.G, s.B)));
                last = offset;
            }
            return list;
        }

        /// <summary>
        /// The part of the plane an axial shading paints when an end does not extend: the band between the lines square
        /// to the axis at the ends that do not extend (C-6).
        /// </summary>
        private static VectorGeometry Band(ShadingOp op, double ux, double uy, double reach, VectorMatrix toList)
        {
            double sx = op.ExtendStart ? op.X0 - (ux * reach) : op.X0, sy = op.ExtendStart ? op.Y0 - (uy * reach) : op.Y0;
            double ex = op.ExtendEnd ? op.X1 + (ux * reach) : op.X1, ey = op.ExtendEnd ? op.Y1 + (uy * reach) : op.Y1;
            double nx = -uy * reach, ny = ux * reach;
            var g = new VectorGeometry();
            Point(g, sx + nx, sy + ny, toList, move: true);
            Point(g, ex + nx, ey + ny, toList, move: false);
            Point(g, ex - nx, ey - ny, toList, move: false);
            Point(g, sx - nx, sy - ny, toList, move: false);
            g.Close();
            return g;
        }

        private static VectorGeometry Circle(VectorGeometry g, VectorPoint c, double r, VectorMatrix toList)
        {
            double k = r * Kappa;
            Point(g, c.X + r, c.Y, toList, move: true);
            Curve(g, c.X + r, c.Y + k, c.X + k, c.Y + r, c.X, c.Y + r, toList);
            Curve(g, c.X - k, c.Y + r, c.X - r, c.Y + k, c.X - r, c.Y, toList);
            Curve(g, c.X - r, c.Y - k, c.X - k, c.Y - r, c.X, c.Y - r, toList);
            Curve(g, c.X + k, c.Y - r, c.X + r, c.Y - k, c.X + r, c.Y, toList);
            g.Close();
            return g;
        }

        private static void Square(VectorGeometry g, VectorPoint c, double half, VectorMatrix toList)
        {
            Point(g, c.X - half, c.Y - half, toList, move: true);
            Point(g, c.X + half, c.Y - half, toList, move: false);
            Point(g, c.X + half, c.Y + half, toList, move: false);
            Point(g, c.X - half, c.Y + half, toList, move: false);
            g.Close();
        }

        private static void Point(VectorGeometry g, double x, double y, VectorMatrix m, bool move)
        {
            VectorPoint p = m.Transform(new VectorPoint(x, y));
            if (move) g.MoveTo(p.X, p.Y);
            else g.LineTo(p.X, p.Y);
        }

        private static void Curve(VectorGeometry g, double x1, double y1, double x2, double y2, double x3, double y3, VectorMatrix m)
        {
            VectorPoint a = m.Transform(new VectorPoint(x1, y1));
            VectorPoint b = m.Transform(new VectorPoint(x2, y2));
            VectorPoint c = m.Transform(new VectorPoint(x3, y3));
            g.CubicTo(a.X, a.Y, b.X, b.Y, c.X, c.Y);
        }

        private static double Distance(VectorPoint p, double x, double y)
            => Math.Sqrt(((p.X - x) * (p.X - x)) + ((p.Y - y) * (p.Y - y)));

        internal static bool TryInvert(VectorMatrix m, out VectorMatrix inverse)
        {
            double det = (m.M11 * m.M22) - (m.M12 * m.M21);
            if (det == 0 || !double.IsFinite(det))
            {
                inverse = VectorMatrix.Identity;
                return false;
            }
            double a = m.M22 / det, b = -m.M12 / det, c = -m.M21 / det, d = m.M11 / det;
            inverse = new VectorMatrix(a, b, c, d, -((m.OffsetX * a) + (m.OffsetY * c)), -((m.OffsetX * b) + (m.OffsetY * d)));
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using Chuvadi.Pdf.Rendering.DisplayList;
using GraphicsPath = Chuvadi.Pdf.Graphics.Path;
using GraphicsSegmentKind = Chuvadi.Pdf.Graphics.PathSegmentKind;

namespace Chuvadi.Print.Pdf.Vector
{
    /// <summary>Text (V-10, V-11, D-419): glyph runs, glyph outlines, the raster route's stand-in, and the refusals.</summary>
    internal sealed partial class PageConverter
    {
        internal const string StrokedTextReason =
            "stroked text (render modes 1, 2, 5 and 6), which goes to raster until Chuvadi.Pdf gives the text's CTM";

        internal const string MissingStandInGlyphReason =
            "a character the stand-in font has no outline for (the raster route draws it from another face)";

        private static bool StrokesText(TextRenderingMode mode) =>
            mode is TextRenderingMode.Stroke or TextRenderingMode.FillThenStroke
                or TextRenderingMode.StrokeAndClip or TextRenderingMode.FillStrokeAndClip;

        private void TextElements(TextOp text, Look look, List<VectorElement> made)
        {
            // Modes 3 (invisible) and 7 (clip only) paint nothing; the clip of modes 4 to 7 is the ClipOp at ET.
            if (text.RenderingMode is TextRenderingMode.Invisible or TextRenderingMode.Clip) return;
            if (StrokesText(text.RenderingMode)) throw new NotVectorException(StrokedTextReason);
            DisplayListFont font = text.Font ?? throw new NotVectorException("text in a font that cannot be found");
            if (text.Glyphs.Count == 0) return;

            VectorSolidBrush brush = Solid(text.FillColor, look.Fill);
            if (font.IsEmbedded && GlyphRun(text, font, brush) is VectorGlyphRun run)
            {
                made.Add(run);
                return;
            }

            VectorGeometry outlines = font.IsEmbedded ? EmbeddedOutlines(text, font) : StandInOutlines(text, font);
            if (outlines.IsEmpty) return;
            made.Add(new VectorPath(outlines) { Fill = brush });
        }

        /// <summary>
        /// The text as a glyph run with the embedded program, or null when it cannot be one: the program must be a
        /// complete TrueType sfnt that allows embedding (<see cref="SfntCheck"/>), the size and Tz positive, every glyph
        /// in the font, and no glyph placed before the one before it.
        /// </summary>
        private VectorGlyphRun? GlyphRun(TextOp text, DisplayListFont font, VectorBrush brush)
        {
            if (font.ProgramKind is not (FontProgramKind.TrueType or FontProgramKind.OpenType)) return null;
            double th = text.HorizontalScaling;
            if (!(text.FontSize > 0) || !(th > 0) || !double.IsFinite(text.FontSize) || !double.IsFinite(th)) return null;
            (VectorFont? vectorFont, int glyphCount) = SharedFont(font);
            if (vectorFont is null) return null;

            // Run space: x scaled by Tz, y up, so the glyphs stand upright in it; then the text's own transform.
            var run = new VectorGlyphRun(vectorFont, text.FontSize, brush)
            {
                Transform = VectorMatrix.Multiply(new VectorMatrix(th, 0, 0, -1, 0, 0), Matrix(text.Transform)),
            };
            double lastX = double.NegativeInfinity;
            foreach (DisplayListGlyph g in text.Glyphs)
            {
                if (g.CodeLength == 0) continue; // a space inserted for text extraction: not in the content stream
                int gid = font.GetGlyphId(g.GlyphId);
                if (gid < 0 || gid >= glyphCount) return null;
                double x = g.X / th;
                if (!double.IsFinite(x) || !double.IsFinite(g.Y) || x < lastX) return null;
                lastX = x;
                double advance = font.GetWidth(g.GlyphId) / 1000.0 * text.FontSize;
                run.Glyphs.Add(new VectorGlyph((ushort)gid, x, -g.Y, advance, g.Unicode));
            }
            return run.Glyphs.Count == 0 ? null : run;
        }

        private (VectorFont? Font, int GlyphCount) SharedFont(DisplayListFont font)
        {
            if (_shared.Fonts.TryGetValue(font.Dictionary, out (VectorFont? Font, int GlyphCount) known)) return known;
            byte[]? program = font.GetProgram();
            (VectorFont?, int) result = program is not null && SfntCheck.IsComplete(program, out int count)
                ? (new VectorFont(program, font.BaseFont.Length > 0 ? font.BaseFont : null), count)
                : (null, 0);
            _shared.Fonts[font.Dictionary] = result;
            return result;
        }

        /// <summary>Every glyph's outline from the embedded program (CFF, Type 1, incomplete TrueType, restricted fonts).</summary>
        private VectorGeometry EmbeddedOutlines(TextOp text, DisplayListFont font)
        {
            Note(OutlineNote);
            var geometry = new VectorGeometry();
            double unitsPerEm = font.UnitsPerEm;
            foreach (DisplayListGlyph g in text.Glyphs)
            {
                if (g.CodeLength == 0) continue;
                int gid = font.GetGlyphId(g.GlyphId);
                if (gid < 0) throw new NotVectorException("text in an embedded font whose program cannot be read");
                GraphicsPath? outline = font.GetGlyphOutline(gid)?.Outline;
                if (outline is null || outline.IsEmpty)
                {
                    // The raster route leaves such a glyph out too, so both routes print the same page; a visible
                    // character is reported rather than lost silently (D-514 PR-05).
                    if (!IsBlank(g.Unicode)) Note(GlyphLeftOutNote);
                    continue;
                }
                if (!(unitsPerEm > 0)) continue;
                Append(geometry, outline, Placement(text, g, unitsPerEm));
            }
            return geometry;
        }

        /// <summary>
        /// A font the PDF does not embed, standard 14 or not (D-419 1(b)): the outlines of the stand-in the raster route
        /// draws it with. A character the stand-in cannot draw that is not blank sends the page to raster.
        /// </summary>
        private VectorGeometry StandInOutlines(TextOp text, DisplayListFont font)
        {
            if (font.Substitute is null) throw new NotVectorException("text in a font that is neither embedded nor given a stand-in");
            Note(OutlineNote);
            Note(StandInNote);
            var geometry = new VectorGeometry();
            foreach (DisplayListGlyph g in text.Glyphs)
            {
                if (g.CodeLength == 0) continue;
                GraphicsPath? outline = font.GetSubstituteGlyphOutline(g.Code);
                if (outline is null || outline.IsEmpty)
                {
                    if (!IsBlank(g.Unicode)) throw new NotVectorException(MissingStandInGlyphReason);
                    continue;
                }
                Append(geometry, outline, Placement(text, g, 1000.0));
            }
            return geometry;
        }

        /// <summary>Glyph space to page space: the size and Tz, the glyph's position, then the text's transform (the builder's text-clip rule).</summary>
        private static AffineMatrix Placement(TextOp text, DisplayListGlyph g, double unitsPerEm)
        {
            double sx = text.FontSize * text.HorizontalScaling / unitsPerEm;
            double sy = text.FontSize / unitsPerEm;
            return new AffineMatrix(sx, 0, 0, sy, g.X, g.Y).Multiply(text.Transform);
        }

        internal static bool IsBlank(string? text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            foreach (char c in text)
            {
                UnicodeCategory cat = char.GetUnicodeCategory(c);
                if (!char.IsWhiteSpace(c) && cat is not (UnicodeCategory.Control or UnicodeCategory.Format)) return false;
            }
            return true;
        }

        /// <summary>Appends a Chuvadi.Pdf path under a transform; a figure that does not start with a move starts at the current point.</summary>
        internal static void Append(VectorGeometry target, GraphicsPath path, AffineMatrix place)
        {
            bool open = false;
            double cx = 0, cy = 0, sx = 0, sy = 0;
            foreach (Chuvadi.Pdf.Graphics.PathSegment s in path.Segments)
            {
                switch (s.Kind)
                {
                    case GraphicsSegmentKind.MoveTo:
                        (cx, cy) = place.Apply(s.P0.X, s.P0.Y);
                        target.MoveTo(cx, cy);
                        (sx, sy) = (cx, cy);
                        open = true;
                        break;
                    case GraphicsSegmentKind.LineTo:
                        {
                            if (!open) { target.MoveTo(cx, cy); (sx, sy) = (cx, cy); open = true; }
                            (double x, double y) = place.Apply(s.P0.X, s.P0.Y);
                            target.LineTo(x, y);
                            (cx, cy) = (x, y);
                            break;
                        }
                    case GraphicsSegmentKind.CubicBezierTo:
                        {
                            if (!open) { target.MoveTo(cx, cy); (sx, sy) = (cx, cy); open = true; }
                            (double x1, double y1) = place.Apply(s.P0.X, s.P0.Y);
                            (double x2, double y2) = place.Apply(s.P1.X, s.P1.Y);
                            (double x3, double y3) = place.Apply(s.P2.X, s.P2.Y);
                            target.CubicTo(x1, y1, x2, y2, x3, y3);
                            (cx, cy) = (x3, y3);
                            break;
                        }
                    case GraphicsSegmentKind.ClosePath:
                        if (!open) break;
                        target.Close();
                        (cx, cy) = (sx, sy);
                        open = false;
                        break;
                    default:
                        throw new NotVectorException("a glyph outline with a segment the vector page cannot draw (" + s.Kind + ")");
                }
            }
        }
    }
}

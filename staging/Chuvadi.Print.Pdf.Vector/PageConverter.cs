using System;
using System.Collections.Generic;
using System.Threading;
using Chuvadi.Pdf.Documents;
using Chuvadi.Pdf.Rendering.DisplayList;

namespace Chuvadi.Print.Pdf.Vector
{
    /// <summary>Fonts and images shared by the pages of one document, so each is stored once.</summary>
    internal sealed class SharedResources
    {
        /// <summary>Glyph-run fonts and their glyph counts by font dictionary; a null font when the program cannot be embedded.</summary>
        public Dictionary<object, (VectorFont? Font, int GlyphCount)> Fonts { get; } = new Dictionary<object, (VectorFont? Font, int GlyphCount)>(ReferenceEqualityComparer.Instance);

        /// <summary>Images by image XObject.</summary>
        public Dictionary<object, VectorImage> Images { get; } = new Dictionary<object, VectorImage>(ReferenceEqualityComparer.Instance);
    }

    /// <summary>
    /// Turns one page's display list into a <see cref="VectorPage"/> (V-6 to V-21). The list is built with its
    /// transform operations kept, so the bracket clip around a pattern fill keeps its scope.
    /// </summary>
    /// <remarks>
    /// Geometry in a display list is in its own space (page space for the page; glyph, cell or mask space for a
    /// sub-list), and the containers follow it: one group per clip and per transparency group, outermost first, shared
    /// by consecutive operations (C-4). The page's root group maps PDF space onto the vector page.
    /// </remarks>
    internal sealed partial class PageConverter
    {
        internal const string CmykNote = "CMYK colours converted to sRGB";
        internal const string IccNote = "ICC colour profiles not applied";
        internal const string HairlineNote = "lines of zero width drawn at the hairline width";
        internal const string OutlineNote = "glyphs drawn as outlines";
        internal const string StandInNote = "fonts that are not embedded drawn with the raster route's stand-in font";
        internal const string StopsNote = "shadings drawn from sampled colour stops";
        internal const string ImageLeftOutNote = "images the raster route does not draw were left out";
        internal const string GlyphLeftOutNote = "characters whose glyph in the embedded font has no outline were left out, as on the raster route";

        // A square this far out stands for "everywhere" in a sub-list (a pattern cell, a soft mask, a Type 3 glyph).
        private const double Far = 100_000;

        private readonly ConversionSettings _settings;
        private readonly SharedResources _shared;
        private readonly int _pageNumber;
        private readonly CancellationToken _cancellationToken;
        private readonly List<string> _notes = new List<string>();
        private readonly Dictionary<PageDisplayList, SubListContent> _subLists = new Dictionary<PageDisplayList, SubListContent>(ReferenceEqualityComparer.Instance);
        private int _elements;
        private int _steps;
        private int _deepest;

        public PageConverter(ConversionSettings settings, SharedResources shared, int pageNumber, CancellationToken cancellationToken)
        {
            _settings = settings;
            _shared = shared;
            _pageNumber = pageNumber;
            _cancellationToken = cancellationToken;
        }

        /// <summary>What was approximated so far, in the order first met.</summary>
        public IReadOnlyList<string> Approximations => _notes.ToArray();

        public VectorPage Convert(PageDisplayList list, PdfPage page)
        {
            PageDimensions size = PageGeometry.Upright(page, _settings.PageBox);
            (double x1, double y1, double x2, double y2) = PageGeometry.PrintedArea(page, _settings.PageBox);
            var result = new VectorPage(size.WidthPoints, size.HeightPoints);
            var root = new VectorGroup
            {
                Transform = PageGeometry.PageMatrix(page, _settings.PageBox),
                Clip = VectorGeometry.FromRectangle(x1, y1, x2 - x1, y2 - y1),
            };
            Count();
            PdfRectangleArea media = PdfRectangleArea.Of(list.MediaBox, x1, y1, x2, y2);
            ConvertList(list, root.Children, 1, media);
            if (root.Children.Count > 0) result.Elements.Add(root);
            return result;
        }

        // ------------------------------------------------------------------ the walk

        /// <summary>The state of one list being walked: its groups, clips and open containers.</summary>
        private sealed class Scope
        {
            public Scope(PageDisplayList list, IList<VectorElement> root, int baseDepth, PdfRectangleArea area)
            {
                List = list;
                Root = root;
                BaseDepth = baseDepth;
                Area = area;
                foreach (TransparencyGroup g in list.TransparencyGroups) Groups[g.Id] = g;
            }

            public PageDisplayList List { get; }
            public IList<VectorElement> Root { get; }
            public int BaseDepth { get; }
            public PdfRectangleArea Area { get; }
            public Dictionary<int, TransparencyGroup> Groups { get; } = new Dictionary<int, TransparencyGroup>();
            public Dictionary<int, int> Prefix { get; } = new Dictionary<int, int>();
            public Dictionary<PathGeometry, ClipOp> ClipOps { get; } = new Dictionary<PathGeometry, ClipOp>(ReferenceEqualityComparer.Instance);
            public List<(ChainItem Item, VectorGroup Group)> Open { get; } = new List<(ChainItem, VectorGroup)>();
            public HashSet<int> Closed { get; } = new HashSet<int>();
            public List<(int Depth, PathGeometry Clip)> Brackets { get; } = new List<(int, PathGeometry)>();
            public int TransformDepth { get; set; }
        }

        /// <summary>One container in an operation's chain: a clip, or a transparency group.</summary>
        private readonly record struct ChainItem(PathGeometry? Clip, int GroupId);

        private void ConvertList(PageDisplayList list, IList<VectorElement> target, int baseDepth, PdfRectangleArea area)
        {
            var scope = new Scope(list, target, baseDepth, area);
            int[] nextPaint = NextPaintingOps(list);
            ComputeGroupPrefixes(scope);

            for (int i = 0; i < list.Count; i++)
            {
                Step();
                RenderOp op = list[i];
                switch (op)
                {
                    case ClipOp clip:
                        scope.ClipOps[clip.Geometry] = clip;
                        // A clip the next painting operation does not carry is a bracket clip (a pattern fill's area): it
                        // holds until the matching transform pop.
                        int next = nextPaint[i];
                        if (next >= 0 && !Contains(list[next].Clips, clip.Geometry))
                            scope.Brackets.Add((scope.TransformDepth, clip.Geometry));
                        break;

                    case TransformOp transform:
                        if (transform.Push)
                        {
                            scope.TransformDepth++;
                        }
                        else
                        {
                            scope.TransformDepth--;
                            scope.Brackets.RemoveAll(b => b.Depth > scope.TransformDepth);
                        }
                        break;

                    case OpacityOp:
                    case BlendModeOp:
                        throw new NotVectorException("an opacity or blend-mode bracket in the display list");

                    default:
                        Paint(scope, op);
                        break;
                }
            }
        }

        private static bool IsPainting(RenderOp op) => op is PathOp or TextOp or ImageOp or ShadingOp or Type3UseOp or TilingPatternOp;

        private static int[] NextPaintingOps(PageDisplayList list)
        {
            var next = new int[list.Count];
            int found = -1;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                next[i] = found;
                if (IsPainting(list[i])) found = i;
            }
            return next;
        }

        private static bool Contains(IReadOnlyList<PathGeometry> clips, PathGeometry clip)
        {
            foreach (PathGeometry c in clips)
                if (ReferenceEquals(c, clip)) return true;
            return false;
        }

        /// <summary>
        /// For each transparency group, how many outer clips all of its painting operations share: the group sits inside
        /// those clips and outside the rest (clipping a group's content or its result gives the same pixels).
        /// </summary>
        private static void ComputeGroupPrefixes(Scope scope)
        {
            var first = new Dictionary<int, IReadOnlyList<PathGeometry>>();
            foreach (RenderOp op in scope.List)
            {
                if (!IsPainting(op)) continue;
                foreach (int id in op.GroupIds)
                {
                    if (!first.TryGetValue(id, out IReadOnlyList<PathGeometry>? reference))
                    {
                        first[id] = op.Clips;
                        scope.Prefix[id] = op.Clips.Count;
                        continue;
                    }
                    int p = scope.Prefix[id];
                    int k = 0;
                    while (k < p && k < op.Clips.Count && ReferenceEquals(reference[k], op.Clips[k])) k++;
                    scope.Prefix[id] = k;
                }
            }
        }

        private void Paint(Scope scope, RenderOp op)
        {
            // Drawing operations that paint nothing need no containers.
            if (op is TextOp { RenderingMode: TextRenderingMode.Invisible or TextRenderingMode.Clip }) return;

            List<ChainItem> chain = Chain(scope, op);
            IList<VectorElement> parent = Enter(scope, chain);
            int depth = scope.BaseDepth + scope.Open.Count;
            var made = new List<VectorElement>();
            Look look = LookOf(op);
            switch (op)
            {
                case PathOp path: PathElement(path, look, made); break;
                case TextOp text: TextElements(text, look, made); break;
                case ImageOp image: ImageElement(image, look, made); break;
                case ShadingOp shading: ShadingElement(shading, look, scope.Area, made); break;
                case Type3UseOp glyph: Type3Element(glyph, depth, made); break;
                case TilingPatternOp tiling: TilingElements(tiling, depth, made); break;
                default: throw new NotVectorException("a display-list operation of an unknown kind (" + op.Kind + ")");
            }

            if (made.Count == 0) return;
            VectorBlendMode blend = Blend(look.BlendMode);
            if (look.SoftMask is SoftMaskInfo mask)
            {
                CheckDepth(depth + 1);
                var masked = new VectorGroup { SoftMask = SoftMask(mask, depth + 1), BlendMode = blend };
                foreach (VectorElement e in made) masked.Children.Add(e);
                Add(parent, masked);
            }
            else
            {
                foreach (VectorElement e in made)
                {
                    e.BlendMode = blend;
                    Add(parent, e);
                }
            }
        }

        private List<ChainItem> Chain(Scope scope, RenderOp op)
        {
            IReadOnlyList<PathGeometry> clips = op.Clips;
            var chain = new List<ChainItem>(clips.Count + op.GroupIds.Count + scope.Brackets.Count);
            int ci = 0;
            foreach (int id in op.GroupIds)
            {
                if (!scope.Groups.ContainsKey(id))
                    throw new NotVectorException("a transparency group inside a pattern, soft mask or Type 3 glyph");
                int prefix = Math.Min(scope.Prefix[id], clips.Count);
                while (ci < prefix) chain.Add(new ChainItem(clips[ci++], 0));
                chain.Add(new ChainItem(null, id));
            }
            while (ci < clips.Count) chain.Add(new ChainItem(clips[ci++], 0));
            foreach ((int _, PathGeometry bracket) in scope.Brackets)
                if (!Contains(clips, bracket)) chain.Add(new ChainItem(bracket, 0));
            return chain;
        }

        /// <summary>Closes the containers the operation is outside of and opens the ones it needs; returns where it goes.</summary>
        private IList<VectorElement> Enter(Scope scope, List<ChainItem> chain)
        {
            List<(ChainItem Item, VectorGroup Group)> open = scope.Open;
            int keep = 0;
            while (keep < open.Count && keep < chain.Count && open[keep].Item == chain[keep]) keep++;
            for (int j = open.Count - 1; j >= keep; j--)
            {
                if (open[j].Item.Clip is null) scope.Closed.Add(open[j].Item.GroupId);
                open.RemoveAt(j);
            }

            for (int j = keep; j < chain.Count; j++)
            {
                ChainItem item = chain[j];
                int depth = scope.BaseDepth + j + 1;
                CheckDepth(depth);
                VectorGroup group = item.Clip is PathGeometry clip ? ClipGroup(scope, clip) : TransparencyGroupOf(scope, item.GroupId, depth);
                IList<VectorElement> parent = j == 0 ? scope.Root : open[j - 1].Group.Children;
                Add(parent, group);
                open.Add((item, group));
            }

            return open.Count == 0 ? scope.Root : open[^1].Group.Children;
        }

        private VectorGroup ClipGroup(Scope scope, PathGeometry clip)
        {
            if (!scope.ClipOps.TryGetValue(clip, out ClipOp? op))
                throw new NotVectorException("a clip with no clip operation in the display list");
            if (op.Stroke is not null)
                throw new NotVectorException("a clip made from a stroke's outline (a pattern stroke)");
            return new VectorGroup { Clip = Geometry(clip, op.FillRule) };
        }

        private VectorGroup TransparencyGroupOf(Scope scope, int id, int depth)
        {
            if (scope.Closed.Contains(id))
                throw new NotVectorException("a transparency group whose operations are not together");
            TransparencyGroup g = scope.Groups[id];
            return new VectorGroup
            {
                Isolated = g.Isolated,
                Knockout = g.Knockout,
                Opacity = Unit(g.Opacity),
                BlendMode = Blend(g.BlendMode),
                SoftMask = g.SoftMask is null ? null : SoftMask(g.SoftMask, depth),
            };
        }

        private VectorSoftMask SoftMask(SoftMaskInfo mask, int depth)
        {
            Count();
            VectorGroup content = SubList(mask.Group, depth + 1, mask.Composition);
            byte b = VectorColor.FromUnit(mask.Backdrop, mask.Backdrop, mask.Backdrop).R;
            return new VectorSoftMask(mask.IsLuminosity ? VectorSoftMaskKind.Luminosity : VectorSoftMaskKind.Alpha, content)
            {
                Backdrop = new VectorColor(b, b, b),
            };
        }

        /// <summary>
        /// A sub-list (soft mask, pattern cell, Type 3 glyph) as a group under <paramref name="transform"/>, placed at
        /// <paramref name="depth"/>. A list placed several times (a repeated glyph, the tiles of a pattern) is converted
        /// once and its content shared; it still counts in full towards the element and depth limits each time.
        /// </summary>
        private VectorGroup SubList(PageDisplayList list, int depth, AffineMatrix transform)
        {
            CheckDepth(depth);
            if (_subLists.TryGetValue(list, out SubListContent? known))
            {
                CheckDepth(depth + known.Depth);
                for (int i = 0; i < known.Elements; i++) Count();
            }
            else
            {
                int elementsBefore = _elements;
                int deepestBefore = _deepest;
                _deepest = depth + 1;
                Count();
                var content = new VectorGroup();
                ConvertList(list, content.Children, depth + 1, PdfRectangleArea.FarSquare(Far));
                known = new SubListContent(content, _elements - elementsBefore, _deepest - depth);
                _deepest = Math.Max(_deepest, deepestBefore);
                _subLists[list] = known;
            }
            var placed = new VectorGroup { Transform = Matrix(transform) };
            placed.Children.Add(known.Content);
            return placed;
        }

        private sealed record SubListContent(VectorGroup Content, int Elements, int Depth);

        // ------------------------------------------------------------------ how an op paints

        /// <summary>The opacity, blend mode and soft mask an op is drawn with (inside a group: its own values within it).</summary>
        private readonly record struct Look(double Fill, double Stroke, PdfBlendMode BlendMode, SoftMaskInfo? SoftMask);

        private static Look LookOf(RenderOp op)
        {
            (double fill, double stroke) = op switch
            {
                PathOp p => (p.FillOpacity, p.StrokeOpacity),
                TextOp t => (t.FillOpacity, t.StrokeOpacity),
                ImageOp i => (i.Alpha, i.Alpha),
                ShadingOp s => (s.Opacity, s.Opacity),
                _ => (1.0, 1.0)
            };
            if (op.GroupIds.Count > 0 && op.GroupTransparency is OpTransparency local)
                return new Look(local.FillOpacity, local.StrokeOpacity, local.BlendMode, local.SoftMask);
            return new Look(fill, stroke, op.BlendMode, op.SoftMask);
        }

        // ------------------------------------------------------------------ paths (V-7)

        private void PathElement(PathOp p, Look look, List<VectorElement> made)
        {
            bool fill = p.Mode != PaintMode.Stroke;
            bool stroke = p.Mode != PaintMode.Fill;
            PathGeometry geometry = p.Geometry;
            VectorMatrix transform = VectorMatrix.Identity;
            double scale = 1;
            if (p.RawGeometry is PathGeometry raw)
            {
                // The geometry as written, under its CTM: then the pen is in user space, as PDF defines it.
                AffineMatrix c = p.Ctm;
                double det = (c.A * c.D) - (c.B * c.C);
                if (det == 0 || !double.IsFinite(det)) return; // a singular CTM paints nothing
                scale = Math.Sqrt(Math.Abs(det));
                geometry = raw;
                transform = Matrix(c);
            }
            if (geometry.IsEmpty) return;

            var path = new VectorPath(Geometry(geometry, p.FillRule)) { Transform = transform };
            if (fill) path.Fill = Solid(p.FillColor, look.Fill);
            if (stroke)
            {
                StrokeStyle style = p.Stroke ?? throw new NotVectorException("a stroke without line attributes");
                path.Stroke = Stroke(style, scale, Solid(p.StrokeColor, look.Stroke));
            }
            made.Add(path);
        }

        /// <summary>A PDF stroke style, given in page units (scaled by <paramref name="scale"/>), in the path's own units.</summary>
        private VectorStroke Stroke(StrokeStyle style, double scale, VectorBrush brush)
        {
            double width = style.LineWidth / scale;
            if (!(width > 0))
            {
                width = _settings.HairlineWidth / scale;
                Note(HairlineNote);
            }
            var stroke = new VectorStroke(brush, width)
            {
                LineCap = style.Cap switch { LineCap.Round => VectorLineCap.Round, LineCap.Square => VectorLineCap.Square, _ => VectorLineCap.Butt },
                LineJoin = style.Join switch { LineJoin.Round => VectorLineJoin.Round, LineJoin.Bevel => VectorLineJoin.Bevel, _ => VectorLineJoin.Miter },
                MiterLimit = style.MiterLimit,
            };
            if (style.DashArray is { Length: > 0 } dashes)
            {
                double total = 0;
                foreach (double d in dashes) total += Math.Abs(d);
                if (total > 0)
                {
                    foreach (double d in dashes) stroke.DashArray.Add(d / scale);
                    stroke.DashOffset = style.DashPhase / scale;
                }
            }
            return stroke;
        }

        // ------------------------------------------------------------------ helpers

        private VectorSolidBrush Solid(PdfColor color, double opacity)
            => new VectorSolidBrush(Color(color)) { Opacity = Unit(opacity) };

        private VectorColor Color(PdfColor color)
        {
            if (color.Space == PdfColorSpace.DeviceCmyk) Note(CmykNote);
            (double r, double g, double b) = color.ToSrgb();
            return VectorColor.FromUnit(r, g, b);
        }

        private static double Unit(double v) => double.IsNaN(v) ? 1 : Math.Clamp(v, 0, 1);

        private static VectorBlendMode Blend(PdfBlendMode mode)
            => Enum.TryParse(mode.ToString(), out VectorBlendMode b) ? b
                : throw new NotVectorException("the blend mode " + mode + ", which the vector page cannot name");

        internal static VectorMatrix Matrix(AffineMatrix m) => new VectorMatrix(m.A, m.B, m.C, m.D, m.E, m.F);

        /// <summary>A display-list path as a vector geometry; a figure that does not start with a move starts at the current point.</summary>
        internal static VectorGeometry Geometry(PathGeometry path, FillRule rule)
        {
            var g = new VectorGeometry { FillRule = rule == FillRule.EvenOdd ? VectorFillRule.EvenOdd : VectorFillRule.NonZero };
            double cx = 0, cy = 0, sx = 0, sy = 0;
            bool open = false;
            foreach (PathSegment s in path.Segments)
            {
                switch (s.Command)
                {
                    case PathCommand.MoveTo:
                        g.MoveTo(s.X1, s.Y1);
                        cx = sx = s.X1;
                        cy = sy = s.Y1;
                        open = true;
                        break;
                    case PathCommand.LineTo:
                        if (!open) { g.MoveTo(cx, cy); sx = cx; sy = cy; open = true; }
                        g.LineTo(s.X1, s.Y1);
                        cx = s.X1;
                        cy = s.Y1;
                        break;
                    case PathCommand.CubicTo:
                        if (!open) { g.MoveTo(cx, cy); sx = cx; sy = cy; open = true; }
                        g.CubicTo(s.X1, s.Y1, s.X2, s.Y2, s.X3, s.Y3);
                        cx = s.X3;
                        cy = s.Y3;
                        break;
                    case PathCommand.Close:
                        if (!open) break;
                        g.Close();
                        cx = sx;
                        cy = sy;
                        open = false;
                        break;
                }
            }
            return g;
        }

        private void Note(string note)
        {
            if (!_notes.Contains(note)) _notes.Add(note);
        }

        private void Add(IList<VectorElement> parent, VectorElement element)
        {
            Count();
            parent.Add(element);
        }

        private void Count()
        {
            if (++_elements > _settings.MaxElements)
                throw new NotVectorException("the page has more than " + _settings.MaxElements + " elements (PdfVectorPageSource.MaxElements)");
        }

        private void CheckDepth(int depth)
        {
            if (depth > _deepest) _deepest = depth;
            if (depth > _settings.MaxNestingDepth)
                throw new NotVectorException("the page nests groups more than " + _settings.MaxNestingDepth + " deep (PdfVectorPageSource.MaxNestingDepth)");
        }

        private void Step()
        {
            if ((++_steps & 0xFF) == 0) _cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>The area a shading fills when nothing clips it: the media box on the page, or a far square in a sub-list.</summary>
    internal readonly record struct PdfRectangleArea(double X1, double Y1, double X2, double Y2)
    {
        public static PdfRectangleArea Of(Chuvadi.Pdf.Documents.PdfRectangle media, double x1, double y1, double x2, double y2)
        {
            double a = Math.Min(media.X1, media.X2), b = Math.Min(media.Y1, media.Y2);
            double c = Math.Max(media.X1, media.X2), d = Math.Max(media.Y1, media.Y2);
            return c - a > 0 && d - b > 0 ? new PdfRectangleArea(a, b, c, d) : new PdfRectangleArea(x1, y1, x2, y2);
        }

        public static PdfRectangleArea FarSquare(double far) => new PdfRectangleArea(-far, -far, far, far);

        public double Width => X2 - X1;
        public double Height => Y2 - Y1;
    }
}

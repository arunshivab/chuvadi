using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Chuvadi.Slides.Internal.Pptx;

namespace Chuvadi.Slides.Internal.Odp;

/// <summary>
/// Reads the shapes of a draw:page or style:master-page (ODF 1.3 Part 3 §10): frames (text boxes, pictures, tables,
/// embedded objects, media), custom shapes, the basic shapes and groups, with their graphic styles and text.
/// </summary>
internal sealed class OdpShapeReader
{
    private static readonly HashSet<string> MasterPlaceholderClasses = new(StringComparer.Ordinal)
    {
        "title", "outline", "subtitle", "text", "graphic", "object", "chart", "table", "orgchart", "page", "notes", "handout",
    };

    private readonly OdpDeck _deck;
    private readonly ReadContext _ctx;
    private readonly StyleScope _scope;
    private readonly ShapeOrigin _origin;
    private readonly PageContext _page;
    private readonly Func<int> _count;
    private readonly OdfPaths _paths;

    public OdpShapeReader(OdpDeck deck, StyleScope scope, ShapeOrigin origin, PageContext page, Func<int> count)
    {
        _deck = deck;
        _ctx = deck.Ctx;
        _scope = scope;
        _origin = origin;
        _page = page;
        _count = count;
        _paths = new OdfPaths(deck.Ctx, scope == StyleScope.Content ? "content.xml" : "styles.xml");
    }

    private string Part => _scope == StyleScope.Content ? "content.xml" : "styles.xml";

    /// <summary>
    /// The shape being read, for reports that name it: its label (a quoted stored name, or "an unnamed …"), and a number
    /// unique within this reader, so that two shapes with the same label are still two shapes (r6, D-662). Null outside a
    /// shape (a page background, say).
    /// </summary>
    private (string Label, int Id)? _shape;

    private int _shapeCount;

    /// <summary>
    /// r4 (D-616, N-1): fills that name a gradient, hatch or fill image this page cannot use, collected so that one
    /// missing name gives one warning naming the shapes it affects, not one warning per shape. Kind, then name.
    /// </summary>
    private readonly Dictionary<(string Kind, string? Name), List<(string Label, int Id)>> _missingFills = new();

    private void MissingFill(string kind, string? name)
    {
        // r5 (W-2): an empty name and no name read the same in the message (the grouping key only; no data is kept here).
        if (name is "") name = null;
        if (name is null && kind == "image-undefined") kind = "image-none";
        if (!_missingFills.TryGetValue((kind, name), out List<(string Label, int Id)>? who)) _missingFills[(kind, name)] = who = new();
        // r6 (D-662): one entry per shape, not per label. A page background or table cell is its own entry each time.
        (string Label, int Id) item = _shape ?? ("a page background or table cell", -(++_shapeCount));
        if (!who.Contains(item)) who.Add(item);
    }

    /// <summary>Reports the missing fills collected while reading one page (one warning per kind and name).</summary>
    public void FlushMissingFills()
    {
        foreach (((string kind, string? name), List<(string Label, int Id)> who) in _missingFills)
        {
            string items = Plural.Count(who.Count, "shape", "shapes");
            bool one = who.Count == 1;
            string keep = one ? "keeps" : "keep", use = one ? "uses" : "use";
            string list = ShapeList(who);
            string message = kind switch
            {
                "gradient" when name is null => $"A gradient fill names no gradient; {items} {keep} no fill: {list}.",
                "gradient" => $"A gradient fill names a gradient ('{name}') that is not defined; {items} {keep} no fill: {list}.",
                "hatch" when name is null => $"A hatch fill names no hatch; {items} {use} the default single hatch: {list}.",
                "hatch" => $"A hatch fill names a hatch ('{name}') that is not defined; {items} {use} the default single hatch: {list}.",
                "image-missing" when name is null => $"A picture fill's image names no file; {items} {keep} the fill without an image: {list}.",
                "image-none" => $"A picture fill names no fill image; {items} {keep} the fill without an image: {list}.",
                "image-undefined" => $"A picture fill names a fill image ('{name}') that is not defined; {items} {keep} the fill without an image: {list}.",
                _ => $"A picture fill's image file ('{name}') is missing from the package; {items} {keep} the fill without an image: {list}.",
            };
            _ctx.Warn(SlidesWarningCode.MissingPart, message, _page.Index, Part);
        }
        _missingFills.Clear();
    }

    /// <summary>
    /// r6 (D-662): the shapes a grouped warning names, by label in reading order, with "×n" when several shapes share a
    /// label. The first 20 shapes are named; the rest are counted.
    /// </summary>
    private static string ShapeList(List<(string Label, int Id)> who)
    {
        var shown = new List<(string Label, int N)>();
        foreach ((string label, _) in who.Take(20))
        {
            int i = shown.FindIndex(x => x.Label == label);
            if (i >= 0) shown[i] = (label, shown[i].N + 1);
            else shown.Add((label, 1));
        }
        string list = string.Join(", ", shown.Select(x => x.N == 1 ? x.Label : x.Label + " ×" + x.N.ToString(CultureInfo.InvariantCulture)));
        return who.Count > 20 ? list + " and " + (who.Count - 20).ToString("N0", CultureInfo.InvariantCulture) + " more" : list;
    }

    /// <summary>
    /// The label for a shape in a report: its stored name, quoted, else its id, else "an unnamed" and its element name.
    /// r6 (D-662): an empty name or id reads like a missing one. Only the report changes; the stored name is kept.
    /// </summary>
    private static string ShapeLabel(XElement e)
    {
        string? n = Odf.A(e, Odf.Draw, "name");
        if (string.IsNullOrEmpty(n)) n = Odf.A(e, Odf.Draw, "id");
        return string.IsNullOrEmpty(n) ? "an unnamed " + e.Name.LocalName : "'" + n + "'";
    }

    public List<SlideShape> ReadChildren(XElement container, bool masterPage)
    {
        var list = new List<SlideShape>();
        foreach (XElement e in container.Elements())
        {
            _ctx.ThrowIfCancelled();
            if (e.Name.Namespace != Odf.Draw)
            {
                if (NonDrawChild(e) is SlideShape other) list.Add(other);
                continue;
            }
            if (masterPage && !DrawnFromMaster(e)) continue;
            if (!masterPage && Odf.A(e, Odf.Presentation, "placeholder") == "true") continue;
            SlideShape? s;
            (string Label, int Id)? outer = _shape;
            _shape = (ShapeLabel(e), ++_shapeCount);
            try
            {
                s = Shape(e);
            }
            catch (Geometry.GeometryException ex)
            {
                _ctx.Warn(SlidesWarningCode.DamagedContent, "A shape was skipped: " + ex.Message, _page.Index, Part);
                _shape = outer;
                continue;
            }
            _shape = outer;
            if (s is not null) list.Add(s);
        }
        return list;
    }

    /// <summary>On a master page, layout placeholders are not drawn; footer, date and page-number frames are drawn
    /// when the page's style shows them (presentation:display-footer and alike, default true).</summary>
    private bool DrawnFromMaster(XElement e)
    {
        string? cls = Odf.A(e, Odf.Presentation, "class");
        if (cls is null) return true;
        if (MasterPlaceholderClasses.Contains(cls)) return false;
        string? flag = cls switch
        {
            "footer" => "display-footer",
            "date-time" => "display-date-time",
            "page-number" => "display-page-number",
            "header" => "display-header",
            _ => null,
        };
        if (flag is null) return true;
        return OdfStyles.Prop(_page.StyleChains, "drawing-page-properties", Odf.Presentation, flag) != "false";
    }

    private SlideShape? Shape(XElement e)
    {
        int n = _count();
        if (_ctx.Options.MaxShapesPerSlide is int max && n > max) throw _ctx.Limit(SlidesLimit.ShapesPerSlide, n, max, Part);
        return e.Name.LocalName switch
        {
            "frame" => Frame(e),
            "custom-shape" => Custom(e),
            "rect" => Basic(e, (w, h) => _paths.Rect(w, h, Odf.Length(e, Odf.Draw, "corner-radius") ?? 0, "rect")),
            "ellipse" or "circle" => Basic(e, (w, h) => _paths.Ellipse(w, h, Odf.A(e, Odf.Draw, "kind") ?? "full",
                Odf.Angle(Odf.A(e, Odf.Draw, "start-angle")) ?? 0, Odf.Angle(Odf.A(e, Odf.Draw, "end-angle")) ?? 360, e.Name.LocalName)),
            "polygon" => Basic(e, (w, h) => _paths.Points(Odf.A(e, Odf.Draw, "points"), ViewBox(e, w, h), w, h, true, "polygon")),
            "polyline" => Basic(e, (w, h) => _paths.Points(Odf.A(e, Odf.Draw, "points"), ViewBox(e, w, h), w, h, false, "polyline"), line: true),
            "path" => Basic(e, (w, h) => _paths.SvgPath(Odf.A(e, Odf.Svg, "d"), ViewBox(e, w, h), w, h, "path")),
            "regular-polygon" => Basic(e, (w, h) => Regular(e, w, h)),
            "caption" => Basic(e, (w, h) => _paths.Rect(w, h, Odf.Length(e, Odf.Draw, "corner-radius") ?? 0, "caption")),
            "line" or "connector" or "measure" => Line(e),
            "g" => Group(e),
            "control" => Unsupported(e, UnsupportedKind.Control, null, "A form control is not drawn."),
            "page-thumbnail" => Unsupported(e, UnsupportedKind.Unknown, null, "A page thumbnail is not drawn."),
            "a" => HyperlinkWrapper(e),
            "layer-set" or "glue-point" => null,
            _ => Unsupported(e, UnsupportedKind.Unknown, null, $"A draw:{e.Name.LocalName} element is not drawn.", SlidesWarningFeatures.UnknownContent),
        };
    }

    /// <summary>
    /// A child of a page or group outside the draw: namespace (D-505: nothing is skipped silently). A 3-D scene becomes an
    /// <see cref="UnsupportedShape"/>; animations are reported once per page; forms, notes, titles and descriptions are
    /// read elsewhere or carry nothing to draw; anything else is reported as unknown.
    /// </summary>
    private SlideShape? NonDrawChild(XElement e)
    {
        if (e.Name == Odf.Dr3d + "scene")
            return Unsupported(e, UnsupportedKind.Model3D, null, "A 3-D scene (dr3d:scene) is not drawn.", SlidesWarningFeatures.ThreeD);
        if (e.Name.Namespace == Odf.Anim || e.Name == Odf.Presentation + "animations")
        {
            _ctx.WarnOnce(SlidesWarningFeatures.Animation, SlidesWarningCode.ContentNotDrawn,
                "Animations are not part of the model; the page is shown as it is before any animation runs.", null, null);
            return null;
        }
        if (e.Name == Odf.Office + "forms" || e.Name == Odf.Presentation + "notes" || e.Name.Namespace == Odf.Svg) return null;
        // Read as comments (OdpReader): ODF's office:annotation and LibreOffice's officeooo:annotation (rev3, F-1; r4, Audit B).
        if (e.Name == Odf.Office + "annotation" || e.Name == Odf.Office + "annotation-end"
            || e.Name == Odf.OfficeOoo + "annotation" || e.Name == Odf.OfficeOoo + "annotation-end") return null;
        _ctx.WarnOnce(SlidesWarningFeatures.UnknownContent, SlidesWarningCode.DamagedContent,
            $"An element this reader does not know ({e.Name.LocalName}) was skipped.", _page.Index, Part);
        return null;
    }

    private SlideShape? HyperlinkWrapper(XElement a)
    {
        foreach (XElement c in a.Elements())
            if (c.Name.Namespace == Odf.Draw) return Shape(c);
        return null;
    }

    // ---- Common ---------------------------------------------------------------------------------------------

    private List<XElement>[] StyleChains(XElement e)
    {
        string? pres = Odf.A(e, Odf.Presentation, "style-name");
        string? draw = Odf.A(e, Odf.Draw, "style-name");
        var chains = new List<List<XElement>>();
        if (pres is not null) chains.Add(_deck.Styles.Chain(_scope, "presentation", pres));
        if (draw is not null) chains.Add(_deck.Styles.Chain(_scope, "graphic", draw));
        if (pres is null && draw is null) chains.Add(_deck.Styles.Chain(_scope, "graphic", null));
        return chains.ToArray();
    }

    /// <summary>Position, size, rotation and flips from svg:x/y/width/height and draw:transform (ODF 1.3 Part 3
    /// §19.229: rotate in radians counter-clockwise, translate, scale, skewX/Y, matrix, applied right to left).</summary>
    private static Placed Box(XElement e)
    {
        double w = Math.Max(0, Odf.Length(e, Odf.Svg, "width") ?? 0), h = Math.Max(0, Odf.Length(e, Odf.Svg, "height") ?? 0);
        double x = Odf.Length(e, Odf.Svg, "x") ?? 0, y = Odf.Length(e, Odf.Svg, "y") ?? 0;
        string? t = Odf.A(e, Odf.Draw, "transform");
        if (t is null) return new Placed(x, y, w, h, 0, false, false);
        // The matrix maps the shape's own coordinates (origin at svg:x/svg:y) to the page.
        double a = 1, b = 0, c = 0, d = 1, tx = 0, ty = 0;
        void Mul(double a2, double b2, double c2, double d2, double tx2, double ty2)
        {
            // new = m2 · current (the later function applies after the earlier ones)
            double na = a2 * a + c2 * b, nb = b2 * a + d2 * b, nc = a2 * c + c2 * d, nd = b2 * c + d2 * d;
            double ntx = a2 * tx + c2 * ty + tx2, nty = b2 * tx + d2 * ty + ty2;
            a = na; b = nb; c = nc; d = nd; tx = ntx; ty = nty;
        }
        foreach ((string fn, List<string> args) in TransformList(t))
        {
            double Arg(int i) => i < args.Count ? (Units.ParseLength(args[i]) is long l && args[i].Any(char.IsLetter) ? l : Odf.Number(args[i]) ?? 0) : 0;
            double Raw(int i) => i < args.Count ? Odf.Number(args[i]) ?? 0 : 0;
            switch (fn)
            {
                case "rotate":
                {
                    double r = Raw(0), cos = Math.Cos(r), sin = Math.Sin(r);
                    // Counter-clockwise on screen (y down): x' = x cos + y sin, y' = -x sin + y cos.
                    Mul(cos, -sin, sin, cos, 0, 0);
                    break;
                }
                case "translate": Mul(1, 0, 0, 1, Arg(0), Arg(1)); break;
                case "scale": Mul(Raw(0), 0, 0, args.Count > 1 ? Raw(1) : Raw(0), 0, 0); break;
                case "skewX": Mul(1, 0, Math.Tan(Raw(0)), 1, 0, 0); break;
                case "skewY": Mul(1, Math.Tan(Raw(0)), 0, 1, 0, 0); break;
                case "matrix": Mul(Raw(0), Raw(1), Raw(2), Raw(3), Arg(4), Arg(5)); break;
            }
        }
        double ccx = a * (w / 2) + c * (h / 2) + tx + x, ccy = b * (w / 2) + d * (h / 2) + ty + y;
        double det = a * d - b * c;
        double rot = Math.Atan2(b, a) * 180 / Math.PI;
        bool flip = det < 0;
        double sx = Math.Sqrt(a * a + b * b), sy = sx == 0 ? 0 : Math.Abs(det) / sx;
        double rw = w * (sx == 0 ? 1 : sx), rh = h * (sy == 0 ? 1 : sy);
        rot = ((rot % 360) + 360) % 360;
        return new Placed(ccx - rw / 2, ccy - rh / 2, rw, rh, rot, false, flip);
    }

    private static IEnumerable<(string, List<string>)> TransformList(string t)
    {
        int i = 0;
        while (i < t.Length)
        {
            while (i < t.Length && (char.IsWhiteSpace(t[i]) || t[i] == ',')) i++;
            int st = i;
            while (i < t.Length && char.IsLetter(t[i])) i++;
            string fn = t[st..i];
            while (i < t.Length && char.IsWhiteSpace(t[i])) i++;
            if (fn.Length == 0 || i >= t.Length || t[i] != '(') yield break;
            int close = t.IndexOf(')', i);
            if (close < 0) yield break;
            var args = new List<string>(t[(i + 1)..close].Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries));
            i = close + 1;
            yield return (fn, args);
        }
    }

    private static (double, double, double, double) ViewBox(XElement e, long w, long h)
    {
        string? vb = Odf.A(e, Odf.Svg, "viewBox");
        if (vb is not null)
        {
            string[] p = vb.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 4 && Odf.Number(p[0]) is double x && Odf.Number(p[1]) is double y && Odf.Number(p[2]) is double vw && Odf.Number(p[3]) is double vh)
                return (x, y, vw, vh);
        }
        return (0, 0, w, h);
    }

    private ShapeCommon Common(XElement e, Placed box)
    {
        ReportEffects(e);
        string? name = Odf.A(e, Odf.Draw, "name");
        string? title = e.Element(Odf.Svg + "title")?.Value;
        string? desc = e.Element(Odf.Svg + "desc")?.Value;
        if (name is not null) _ctx.CountText(name.Length, Part);
        if (desc is not null) _ctx.CountText(desc.Length, Part);
        string? cls = Odf.A(e, Odf.Presentation, "class");
        return new ShapeCommon
        {
            Id = Odf.A(e, Odf.Draw, "id") ?? e.Attribute(XNamespace.Xml + "id")?.Value,
            Name = name,
            AltText = desc,
            Title = title,
            // D-540 (S-5): a shape on a layer that is not shown on screen is hidden too (draw:layer, §19.189).
            Hidden = Display(e) is "none" or "printer" || _deck.Styles.LayerHidden(Odf.A(e, Odf.Draw, "layer")),
            Bounds = box.Rect,
            Rotation = box.Rot,
            FlipH = box.FlipH,
            FlipV = box.FlipV,
            Origin = _origin,
            Placeholder = cls is null ? null : new PlaceholderInfo(cls, null),
            Hyperlink = e.Parent?.Name == Odf.Draw + "a" ? Link(Odf.A(e.Parent, Odf.XLink, "href")) : null,
        };
    }

    // ---- Shapes ---------------------------------------------------------------------------------------------

    private SlideShape? Frame(XElement f)
    {
        Placed box = Box(f);
        List<XElement>[] chains = StyleChains(f);
        // A frame may hold several representations of one object; the first this reader can show is used.
        foreach (XElement c in f.Elements())
        {
            if (c.Name == Odf.Draw + "text-box")
            {
                TextBody text = Text(c, chains, f);
                if (_origin == ShapeOrigin.Slide && Odf.A(f, Odf.Presentation, "class") is not null && text.IsEmpty) return null;
                var geo = _paths.Rect((long)box.W, (long)box.H, Odf.Length(c, Odf.Draw, "corner-radius") ?? 0, null);
                return new AutoShape(Common(f, box), geo, Fill(chains), Stroke(chains), text, Odf.A(f, Odf.Presentation, "class") is null);
            }
            if (c.Name == Odf.Table + "table")
            {
                // D-540 (S-7), D-560: the frame's own fill is the background behind the cells.
                return new TableShape(Common(f, box), Table(c, box.W, Fill(chains)));
            }
            if (c.Name == Odf.Draw + "image")
            {
                SlideImage? img = ImageOf(c);
                if (img is null && Odf.A(c, Odf.XLink, "href") is not null)
                    _ctx.Warn(SlidesWarningCode.MissingPart, "A picture's file is missing from the package.", _page.Index, Part);
                var geo = _paths.Rect((long)box.W, (long)box.H, 0, null);
                // draw:image-opacity is a picture's own opacity (an ODF graphic property); draw:opacity is the fallback.
                int alpha = OdfStyles.Prop(chains, "graphic-properties", Odf.Draw, "image-opacity") is string io && Odf.Percent(io) is double iop
                    ? (int)_ctx.InRange((long)Math.Round(iop), 0, 100, "A picture opacity (draw:image-opacity)", _page.Index, Part) : Opacity(chains);
                if (OdfStyles.Prop(chains, "graphic-properties", Odf.Fo, "clip") is string clip && clip != "auto")
                    _ctx.WarnOnce(SlidesWarningFeatures.PictureAdjustment, SlidesWarningCode.ContentNotDrawn,
                        "A picture's cropping (fo:clip) is not applied: it is given in lengths of the picture, whose size the model does not read.", _page.Index, Part, "clip");
                return new PictureShape(Common(f, box), img, CropRect.None, geo, NoFill.Instance, Stroke(chains), alpha)
                {
                    Adjustments = PictureAdjustments(chains),
                };
            }
            if (c.Name == Odf.Draw + "object" || c.Name == Odf.Draw + "object-ole")
            {
                _deck.EmbeddedObjects++;
                SlideImage? preview = null;
                foreach (XElement alt in f.Elements(Odf.Draw + "image")) { preview = ImageOf(alt); break; }
                bool chart = Odf.A(c, Odf.Draw, "notify-on-update-of-ranges") is not null
                    || (Odf.A(c, Odf.XLink, "href") is string href && _deck.Zip.Contains(href.TrimStart('.', '/') + "/content.xml") && IsChart(href));
                return Unsupported(f, chart ? UnsupportedKind.Chart : UnsupportedKind.EmbeddedObject, preview,
                    chart ? "A chart is not drawn; its stored preview picture is kept." : "An embedded object is not opened; its stored preview picture is kept.");
            }
            if (c.Name == Odf.Draw + "plugin")
            {
                if (Odf.A(c, Odf.XLink, "href") is string href)
                    _deck.External.Add(new ExternalReference(ExternalReferenceKind.LinkedObject, href, Part));
                SlideImage? preview = null;
                foreach (XElement alt in f.Elements(Odf.Draw + "image")) { preview = ImageOf(alt); break; }
                return Unsupported(f, UnsupportedKind.Media, preview, "Audio or video is not played.");
            }
        }
        // D-505: a frame whose content none of the branches above reads is reported, not dropped. An empty frame (or
        // one with only a title, a description, a contour or an image map) has nothing to draw.
        foreach (XElement c in f.Elements())
        {
            if (c.Name == Odf.Svg + "title" || c.Name == Odf.Svg + "desc" || c.Name == Odf.Draw + "contour-polygon"
                || c.Name == Odf.Draw + "contour-path" || c.Name == Odf.Draw + "image-map" || c.Name == Odf.Draw + "glue-point")
                continue;
            SlideImage? preview = null;
            foreach (XElement alt in f.Elements(Odf.Draw + "image")) { preview = ImageOf(alt); break; }
            if (c.Name == Odf.Draw + "floating-frame")
            {
                if (Odf.A(c, Odf.XLink, "href") is string href)
                    _deck.External.Add(new ExternalReference(ExternalReferenceKind.LinkedObject, href, Part));
                return Unsupported(f, UnsupportedKind.EmbeddedObject, preview, "A floating frame (another document shown in a frame) is not drawn.");
            }
            if (c.Name == Odf.Draw + "applet")
                return Unsupported(f, UnsupportedKind.EmbeddedObject, preview, "An applet is not run or drawn.");
            return Unsupported(f, UnsupportedKind.Unknown, preview, $"A frame holding {c.Name.LocalName} is not drawn.", SlidesWarningFeatures.UnknownContent);
        }
        return null;
    }

    private bool IsChart(string href)
    {
        XDocument? man = SafeXml.Load(_deck.Zip, "META-INF/manifest.xml", _ctx);
        string want = href.TrimStart('.', '/').TrimEnd('/') + "/";
        foreach (XElement fe in man?.Root?.Elements(Odf.Manifest + "file-entry") ?? Array.Empty<XElement>())
            if (Odf.A(fe, Odf.Manifest, "full-path") == want)
                return Odf.A(fe, Odf.Manifest, "media-type")?.Contains("chart", StringComparison.Ordinal) ?? false;
        return false;
    }

    private SlideImage? ImageOf(XElement image)
    {
        XElement? bin = image.Element(Odf.Office + "binary-data");
        if (bin is not null) return _deck.InlineImage(bin.Value);
        return _deck.Image(Odf.A(image, Odf.XLink, "href"));
    }

    private SlideShape Custom(XElement e)
    {
        Placed box = Box(e);
        List<XElement>[] chains = StyleChains(e);
        XElement? geoEl = e.Element(Odf.Draw + "enhanced-geometry");
        ShapeGeometry? geo = null;
        bool mh = false, mv = false;
        if (geoEl is not null)
            geo = EnhancedGeometry.Build(geoEl, (long)box.W, (long)box.H, _ctx, Part, _page.Index, out mh, out mv);
        if (geo is null)
        {
            string? type = Odf.A(geoEl, Odf.Draw, "type");
            geo = TypeOnly(type, (long)box.W, (long)box.H);
        }
        if (mh || mv) box = box with { FlipH = box.FlipH ^ mh, FlipV = box.FlipV ^ mv };
        TextBody? text = HasText(e) ? Text(e, chains, e) : null;
        return new AutoShape(Common(e, box), geo, Fill(chains), Stroke(chains), text, false);
    }

    /// <summary>A custom shape that stores only its type: the types LibreOffice writes for OOXML shapes ("ooxml-…")
    /// map to the ECMA-376 presets; a few basic types are drawn directly; anything else is its bounding box.</summary>
    private ShapeGeometry TypeOnly(string? type, long w, long h)
    {
        switch (type)
        {
            case null:
            case "rectangle":
                return _paths.Rect(w, h, 0, type);
            case "ellipse":
                return _paths.Ellipse(w, h, "full", 0, 360, type);
        }
        if (type.StartsWith("ooxml-", StringComparison.Ordinal))
            return Geometry.GeometryBuilder.FromPreset(type[6..], Array.Empty<Geometry.GuideDef>(), w, h, _ctx, Part, _page.Index);
        _ctx.Warn(SlidesWarningCode.GeometryFallback, $"The custom shape type '{type}' has no stored outline; the bounding box is drawn.", _page.Index, Part);
        return _paths.Rect(w, h, 0, type);
    }

    private ShapeGeometry Regular(XElement e, long w, long h)
    {
        int corners = (int)_ctx.InRange(long.TryParse(Odf.A(e, Odf.Draw, "corners"), NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : 3, 3, 1000, "A polygon's corner count (draw:corners)", _page.Index, Part);
        bool star = Odf.A(e, Odf.Draw, "concave") == "true";
        double sharp = (Odf.Percent(Odf.A(e, Odf.Draw, "sharpness")) ?? 0) / 100;
        var pts = new StringBuilder();
        int count = star ? corners * 2 : corners;
        for (int i = 0; i < count; i++)
        {
            double a = -Math.PI / 2 + i * 2 * Math.PI / count;
            double r = star && i % 2 == 1 ? 1 - sharp : 1;
            pts.Append((w / 2.0 + w / 2.0 * r * Math.Cos(a)).ToString(CultureInfo.InvariantCulture)).Append(',')
               .Append((h / 2.0 + h / 2.0 * r * Math.Sin(a)).ToString(CultureInfo.InvariantCulture)).Append(' ');
        }
        return _paths.Points(pts.ToString(), (0, 0, w, h), w, h, true, "regular-polygon");
    }

    private SlideShape Basic(XElement e, Func<long, long, ShapeGeometry> geometry, bool line = false)
    {
        Placed box = Box(e);
        List<XElement>[] chains = StyleChains(e);
        ShapeGeometry geo = geometry((long)box.W, (long)box.H);
        TextBody? text = HasText(e) ? Text(e, chains, e) : null;
        return new AutoShape(Common(e, box), geo, line ? NoFill.Instance : Fill(chains), Stroke(chains), text, false);
    }

    private SlideShape Line(XElement e)
    {
        double x1 = Odf.Length(e, Odf.Svg, "x1") ?? 0, y1 = Odf.Length(e, Odf.Svg, "y1") ?? 0;
        double x2 = Odf.Length(e, Odf.Svg, "x2") ?? 0, y2 = Odf.Length(e, Odf.Svg, "y2") ?? 0;
        double l = Math.Min(x1, x2), t = Math.Min(y1, y2), w = Math.Abs(x2 - x1), h = Math.Abs(y2 - y1);
        var box = new Placed(l, t, w, h, 0, false, false);
        var cmds = new List<PathCommand>
        {
            new(PathCommandKind.MoveTo, x1 - l, y1 - t),
            new(PathCommandKind.LineTo, x2 - l, y2 - t),
        };
        if (Odf.A(e, Odf.Draw, "transform") is not null)
        {
            Placed tb = Box(e);
            box = box with { Rot = tb.Rot };
        }
        _deck.Ctx.CountGeometryCommands(cmds.Count, Part);
        var geo = new ShapeGeometry(e.Name.LocalName, ShapeGeometry.NoAdjust, new[] { new ShapePath(cmds, PathFillMode.None, true) }, new EmuRect(0, 0, (long)w, (long)h));
        return new ConnectorShape(Common(e, box), geo, Stroke(StyleChains(e)));
    }

    private SlideShape Group(XElement g)
    {
        _ctx.EnterGroup(Part);
        try
        {
            var children = new List<SlideShape>();
            foreach (XElement c in g.Elements())
            {
                if (c.Name.Namespace != Odf.Draw)
                {
                    if (NonDrawChild(c) is SlideShape other) children.Add(other);
                    continue;
                }
                if (Shape(c) is SlideShape s) children.Add(s);
            }
            long l = long.MaxValue, t = long.MaxValue, r = long.MinValue, b = long.MinValue;
            foreach (SlideShape s in children)
            {
                l = Math.Min(l, s.Bounds.X);
                t = Math.Min(t, s.Bounds.Y);
                r = Math.Max(r, s.Bounds.Right);
                b = Math.Max(b, s.Bounds.Bottom);
            }
            Placed box = children.Count == 0 ? new Placed(0, 0, 0, 0, 0, false, false) : new Placed(l, t, r - l, b - t, 0, false, false);
            return new GroupShape(Common(g, box), children);
        }
        finally
        {
            _ctx.ExitGroup();
        }
    }

    /// <summary>
    /// A shape's display setting as stored: ODF's draw:display ("none" and "printer" mean not shown on screen), or, when
    /// that is absent, the same attribute in LibreOffice's extension namespace (drawooo:display,
    /// http://openoffice.org/2010/draw), which LibreOffice writes on shapes (1.1.0 rev3, audit F-2).
    /// </summary>
    private static string? Display(XElement e) => Odf.A(e, Odf.Draw, "display") ?? Odf.A(e, Odf.DrawOoo, "display");

    private UnsupportedShape Unsupported(XElement e, UnsupportedKind kind, SlideImage? preview, string message, string? feature = null)
    {
        _ctx.Warn(SlidesWarningCode.ContentNotDrawn, message, _page.Index, Part, feature ?? SlidesWarningFeatures.UnsupportedShape);
        return new UnsupportedShape(Common(e, Box(e)), kind, preview, null);
    }

    private static bool HasText(XElement e)
    {
        foreach (XElement c in e.Elements())
            if (c.Name == Odf.Text + "p" || c.Name == Odf.Text + "h" || c.Name == Odf.Text + "list") return true;
        return false;
    }

    // ---- Fill and stroke --------------------------------------------------------------------------------------

    /// <summary>D-505: a shadow (draw:shadow="visible") and a 3-D extrusion (draw:extrusion on the enhanced geometry) are
    /// not in the model, so they are reported once per page part.</summary>
    private void ReportEffects(XElement e)
    {
        // r4 (D-616): LibreOffice extension properties on a graphic style (its glow, soft edge and shadow blur among
        // them) are outside ODF 1.3 and not read, so each one present is reported by its stored name.
        foreach (List<XElement> chain in StyleChains(e))
            foreach (XElement st in chain)
                foreach (XAttribute a in st.Element(Odf.Style + "graphic-properties")?.Attributes() ?? Enumerable.Empty<XAttribute>())
                    if (a.Name.Namespace == Odf.LoExt)
                        _ctx.WarnOnce(SlidesWarningFeatures.ShapeEffect, SlidesWarningCode.ContentNotDrawn,
                            $"A LibreOffice extension property (loext:{a.Name.LocalName}) is not part of ODF 1.3 and is not drawn.",
                            _page.Index, Part, "loext:" + a.Name.LocalName);
        if (OdfStyles.Prop(StyleChains(e), "graphic-properties", Odf.Draw, "shadow") == "visible")
            _ctx.WarnOnce(SlidesWarningFeatures.ShapeEffect, SlidesWarningCode.ContentNotDrawn,
                "Shape shadows are not in the model; the shapes are drawn without them.", _page.Index, Part);
        if (Odf.A(e.Element(Odf.Draw + "enhanced-geometry"), Odf.Draw, "extrusion") == "true")
            _ctx.WarnOnce(SlidesWarningFeatures.ThreeD, SlidesWarningCode.ContentNotDrawn,
                "3-D extrusion is not in the model; the shapes are drawn flat.", _page.Index, Part);
    }

    private static readonly string[] AdjustmentProperties =
        { "luminance", "contrast", "gamma", "red", "green", "blue", "color-mode", "color-inversion" };

    /// <summary>A picture's adjustments from its graphic style (the ODF graphic properties draw:luminance and alike), each as stored
    /// under "value" (D-505: they were not read).</summary>
    private IReadOnlyList<PictureAdjustment> PictureAdjustments(List<XElement>[] chains)
    {
        List<PictureAdjustment>? list = null;
        foreach (string name in AdjustmentProperties)
        {
            if (OdfStyles.Prop(chains, "graphic-properties", Odf.Draw, name) is not string v) continue;
            (list ??= new()).Add(new PictureAdjustment("odf:" + name,
                new Dictionary<string, string>(StringComparer.Ordinal) { ["value"] = v }, Array.Empty<SlideColor>()));
        }
        return list is null ? Array.Empty<PictureAdjustment>() : list;
    }

    private int Opacity(List<XElement>[] chains)
        => (int)_ctx.InRange((long)Math.Round(Odf.Percent(OdfStyles.Prop(chains, "graphic-properties", Odf.Draw, "opacity")) ?? 100), 0, 100, "An opacity (draw:opacity)", _page.Index, Part);

    private SlideFill Fill(List<XElement>[] chains) => FillFrom(chains, "graphic-properties") ?? NoFill.Instance;

    /// <summary>A page's background (drawing-page-properties), or null when the style sets none.</summary>
    public SlideFill? PageFill(List<XElement> chain, StyleScope scope)
    {
        _ = scope;
        return FillFrom(new[] { chain }, "drawing-page-properties");
    }

    private SlideFill? FillFrom(List<XElement>[] chains, string props)
    {
        string? kind = OdfStyles.Prop(chains, props, Odf.Draw, "fill");
        double opacity = Odf.Percent(OdfStyles.Prop(chains, props, Odf.Draw, "opacity")) ?? 100;
        switch (kind)
        {
            case null:
                return null;
            case "none":
                return NoFill.Instance;
            case "solid":
            {
                SlideColor? c = Odf.Color(OdfStyles.Prop(chains, props, Odf.Draw, "fill-color"), opacity);
                return c is null ? NoFill.Instance : new SolidFill(c);
            }
            case "gradient":
            {
                string? gname = OdfStyles.Prop(chains, props, Odf.Draw, "fill-gradient-name");
                XElement? g = _deck.Styles.DrawStyle("gradient", gname);
                // r3 (Checker P-1): a named gradient that is not defined is reported, not dropped silently.
                if (g is null) MissingFill("gradient", gname);
                return Gradient(g, opacity);
            }
            case "hatch":
            {
                string? hname = OdfStyles.Prop(chains, props, Odf.Draw, "fill-hatch-name");
                XElement? hatch = _deck.Styles.DrawStyle("hatch", hname);
                if (hatch is null) MissingFill("hatch", hname);
                SlideColor fg = Odf.Color(Odf.A(hatch, Odf.Draw, "color"), opacity) ?? SlideColor.FromRgb(0, 0, 0, null);
                bool solid = OdfStyles.Prop(chains, props, Odf.Draw, "fill-hatch-solid") == "true";
                SlideColor bg = solid ? Odf.Color(OdfStyles.Prop(chains, props, Odf.Draw, "fill-color"), opacity) ?? SlideColor.FromRgb(255, 255, 255, null)
                    : new SlideColor(255, 255, 255, 0, ColorSource.Rgb, null, null, SlideColor.NoTransforms);
                string pattern = "odf-hatch:" + (Odf.A(hatch, Odf.Draw, "style") ?? "single") + ":" + (Odf.A(hatch, Odf.Draw, "rotation") ?? "0");
                return new PatternFill(pattern, fg, bg);
            }
            case "bitmap":
            {
                string? iname = OdfStyles.Prop(chains, props, Odf.Draw, "fill-image-name");
                XElement? fi = _deck.Styles.DrawStyle("fill-image", iname);
                XElement? bin = fi?.Element(Odf.Office + "binary-data");
                SlideImage? img = bin is not null ? _deck.InlineImage(bin.Value) : _deck.Image(Odf.A(fi, Odf.XLink, "href"));
                // r4 (D-616): N-2, a fill naming no image is said so; N-3, inline data that is not valid was already
                // reported by InlineImage, so it is not reported again as a missing file.
                if (img is null && bin is null)
                    MissingFill(iname is null ? "image-none" : fi is null ? "image-undefined" : "image-missing",
                        iname is null ? null : fi is null ? iname : Odf.A(fi, Odf.XLink, "href"));
                string repeat = OdfStyles.Prop(chains, props, Odf.Style, "repeat") ?? "repeat";
                return new PictureFill(img, repeat == "repeat", CropRect.None, null, (int)_ctx.InRange((long)Math.Round(opacity), 0, 100, "A fill opacity", _page.Index, Part));
            }
            default:
                return null;
        }
    }

    /// <summary>draw:gradient (ODF 1.3 Part 3 §16.40.1). ODF angles turn counter-clockwise from a top-to-bottom gradient;
    /// the model's are clockwise from left-to-right, so angle = 90 − ODF angle. ODF 1.2 wrote tenths of a degree.</summary>
    private static SlideFill Gradient(XElement? g, double opacity)
    {
        if (g is null) return NoFill.Instance;
        SlideColor Mix(string? color, string? intensity)
        {
            SlideColor c = Odf.Color(color, opacity) ?? SlideColor.FromRgb(0, 0, 0, null);
            double k = (Odf.Percent(intensity) ?? 100) / 100;
            return k >= 1 ? c : c with { R = (byte)(c.R * k), G = (byte)(c.G * k), B = (byte)(c.B * k) };
        }
        SlideColor start = Mix(Odf.A(g, Odf.Draw, "start-color"), Odf.A(g, Odf.Draw, "start-intensity"));
        SlideColor end = Mix(Odf.A(g, Odf.Draw, "end-color"), Odf.A(g, Odf.Draw, "end-intensity"));
        string style = Odf.A(g, Odf.Draw, "style") ?? "linear";
        string? angleText = Odf.A(g, Odf.Draw, "angle");
        double angle = angleText is not null && angleText.All(ch => char.IsDigit(ch) || ch == '-') ? (Odf.Number(angleText) ?? 0) / 10 : Odf.Angle(angleText) ?? 0;
        double border = (Odf.Percent(Odf.A(g, Odf.Draw, "border")) ?? 0) / 100;
        var stops = new List<GradientStop>();
        if (style == "axial")
        {
            stops.Add(new GradientStop(0, end));
            stops.Add(new GradientStop(0.5, start));
            stops.Add(new GradientStop(1, end));
        }
        else
        {
            stops.Add(new GradientStop(ReadContext.StoredInRange(border, 0, 1, "A gradient border (draw:border)"), start));
            stops.Add(new GradientStop(1, end));
        }
        if (style is "linear" or "axial")
            return new GradientFill(stops, GradientKind.Linear, ((90 - angle) % 360 + 360) % 360, false, 0, 0, 0, 0, true);
        double cx = (Odf.Percent(Odf.A(g, Odf.Draw, "cx")) ?? 50) / 100, cy = (Odf.Percent(Odf.A(g, Odf.Draw, "cy")) ?? 50) / 100;
        // ODF radial styles run from the outside (start) to the centre (end); the model's run from the focus outwards.
        var outward = new List<GradientStop>();
        for (int i = stops.Count - 1; i >= 0; i--) outward.Add(new GradientStop(1 - stops[i].Position, stops[i].Color));
        GradientKind kind = style is "radial" or "ellipsoid" ? GradientKind.Circle : GradientKind.Rectangle;
        return new GradientFill(outward, kind, 0, false, cx, cy, 1 - cx, 1 - cy, true);
    }

    private LineStyle Stroke(List<XElement>[] chains)
    {
        string? stroke = OdfStyles.Prop(chains, "graphic-properties", Odf.Draw, "stroke");
        if (stroke is null or "none") return LineStyle.None;
        double opacity = Odf.Percent(OdfStyles.Prop(chains, "graphic-properties", Odf.Svg, "stroke-opacity")) ?? 100;
        SlideColor color = Odf.Color(OdfStyles.Prop(chains, "graphic-properties", Odf.Svg, "stroke-color"), opacity) ?? SlideColor.FromRgb(0, 0, 0, null);
        long width = Units.ParseLength(OdfStyles.Prop(chains, "graphic-properties", Odf.Svg, "stroke-width") ?? "0") ?? 0;
        LineCap cap = OdfStyles.Prop(chains, "graphic-properties", Odf.Svg, "stroke-linecap") switch { "round" => LineCap.Round, "square" => LineCap.Square, _ => LineCap.Flat };
        LineJoin join = OdfStyles.Prop(chains, "graphic-properties", Odf.Draw, "stroke-linejoin") switch { "miter" => LineJoin.Miter, "bevel" => LineJoin.Bevel, _ => LineJoin.Round };
        string? dash = stroke == "dash" ? "dash" : "solid";
        LineEnd? End(string attr, string widthAttr)
        {
            string? m = OdfStyles.Prop(chains, "graphic-properties", Odf.Draw, attr);
            return m is null || m.Length == 0 ? null : new LineEnd("marker:" + m, OdfStyles.Prop(chains, "graphic-properties", Odf.Draw, widthAttr) ?? "med", "med");
        }
        return new LineStyle(Math.Max(0, width), new SolidFill(color), dash, null, cap, join, 8, "sng",
            End("marker-start", "marker-start-width"), End("marker-end", "marker-end-width"));
    }

    // ---- Text -----------------------------------------------------------------------------------------------

    /// <summary>The text of a notes frame (its draw:text-box).</summary>
    public TextBody FrameText(XElement frame)
    {
        XElement? box = frame.Element(Odf.Draw + "text-box");
        return Text(box ?? frame, StyleChains(frame), frame);
    }

    private readonly HashSet<XElement> _annotations = new();

    /// <summary>Comments anchored inside this page's text (office:annotation in a paragraph), in document order. D-505:
    /// they were dropped before; now they join the page's own comments.</summary>
    public List<SlideComment> InlineComments { get; } = new();

    private void InlineAnnotation(XElement a)
    {
        if (!_annotations.Add(a)) return;   // the same paragraph can be walked twice (a text check, then the read)
        if (_origin != ShapeOrigin.Slide)
        {
            _ctx.WarnOnce("master-comment", SlidesWarningCode.ContentNotDrawn,
                "A comment in a master page's text is not part of the model.", _page.Index, Part);
            return;
        }
        InlineComments.Add(Comment(a));
    }

    /// <summary>An office:annotation as a comment: author, date, position and text as stored.</summary>
    public SlideComment Comment(XElement a)
    {
        var text = new StringBuilder();
        foreach (XElement p in a.Elements(Odf.Text + "p"))
        {
            if (text.Length > 0) text.Append('\n');
            text.Append(PlainText(p));
        }
        _ctx.CountText(text.Length, Part);
        string? date = a.Element(Odf.Dc + "date")?.Value;
        DateTimeOffset? created = date is not null && DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset d) ? d : null;
        long? x = Odf.Length(a, Odf.Svg, "x"), y = Odf.Length(a, Odf.Svg, "y");
        return new SlideComment(a.Element(Odf.Dc + "creator")?.Value, null, created, text.ToString(),
            x is long xv && y is long yv ? new EmuPoint(xv, yv) : null, false, Array.Empty<SlideComment>());
    }

    /// <summary>A paragraph's text with the ODF white-space rules, for comments.</summary>
    public string PlainText(XElement p)
    {
        var runs = new List<TextRun>();
        Runs(p, Array.Empty<List<XElement>>(), runs, null, DefaultFont, true);
        var sb = new StringBuilder();
        foreach (TextRun r in runs) sb.Append(r.Text);
        return sb.ToString();
    }

    private static readonly TextFont DefaultFont = new(null, null, null, null, 18, false, false, "none", TextStrike.None, 0,
        TextCaps.None, 0, new SolidFill(SlideColor.FromRgb(0, 0, 0, null)), null, null);

    private TextBody Text(XElement container, List<XElement>[] shapeChains, XElement shape)
    {
        TextBodyProperties props = BodyProps(shapeChains);
        var paragraphs = new List<TextParagraph>();
        var counters = new int[10];
        foreach (XElement c in container.Elements()) Block(c, shapeChains, paragraphs, 0, null, counters, shape);
        return new TextBody(props, paragraphs);
    }

    private TextBodyProperties BodyProps(List<XElement>[] chains)
    {
        long P(string side, long d) => Units.ParseLength(OdfStyles.Prop(chains, "graphic-properties", Odf.Fo, "padding-" + side)
            ?? OdfStyles.Prop(chains, "graphic-properties", Odf.Fo, "padding") ?? "") ?? d;
        TextAnchor anchor = OdfStyles.Prop(chains, "graphic-properties", Odf.Draw, "textarea-vertical-align") switch
        {
            "middle" => TextAnchor.Middle,
            "bottom" => TextAnchor.Bottom,
            "justify" => TextAnchor.Justified,
            _ => TextAnchor.Top,
        };
        string? mode = OdfStyles.Prop(chains, "paragraph-properties", Odf.Style, "writing-mode") ?? OdfStyles.Prop(chains, "graphic-properties", Odf.Style, "writing-mode");
        TextDirection dir = mode is "tb-rl" or "tb" ? TextDirection.EastAsianVertical : mode == "tb-lr" ? TextDirection.Vertical270 : TextDirection.Horizontal;
        string? fit = OdfStyles.Prop(chains, "graphic-properties", Odf.Draw, "fit-to-size");
        bool shrink = fit is "shrink-to-fit" or "true" || OdfStyles.Prop(chains, "graphic-properties", Odf.Style, "shrink-to-fit") == "true";
        bool grow = OdfStyles.Prop(chains, "graphic-properties", Odf.Draw, "auto-grow-height") == "true";
        bool wrap = OdfStyles.Prop(chains, "graphic-properties", Odf.Fo, "wrap-option") != "no-wrap";
        double scale = (Odf.Percent(OdfStyles.Prop(chains, "graphic-properties", Odf.Draw, "font-scale")) ?? 100) / 100;
        return new TextBodyProperties(new EmuInsets(Math.Max(0, P("left", 0)), Math.Max(0, P("top", 0)), Math.Max(0, P("right", 0)), Math.Max(0, P("bottom", 0))),
            anchor, false, wrap, dir, 0, 1, 0, shrink ? TextAutoFit.ShrinkText : grow ? TextAutoFit.ResizeShape : TextAutoFit.None, scale, 0, false);
    }

    private void Block(XElement c, List<XElement>[] shapeChains, List<TextParagraph> paragraphs, int level, XElement? listStyle,
        int[] counters, XElement shape)
    {
        if (c.Name == Odf.Text + "p" || c.Name == Odf.Text + "h")
        {
            paragraphs.Add(Paragraph(c, shapeChains, level, null, null));
        }
        else if (c.Name == Odf.Text + "list")
        {
            XElement? ls = _deck.Styles.ListStyle(_scope, Odf.A(c, Odf.Text, "style-name")) ?? listStyle
                ?? OdfStyles.PropChild(shapeChains, "graphic-properties", Odf.Text + "list-style");
            int lvl = c.Parent?.Name == Odf.Text + "list-item" || c.Parent?.Name == Odf.Text + "list-header" ? level + 1 : level;
            if (Odf.A(c, Odf.Text, "continue-numbering") != "true" && lvl < counters.Length) counters[Math.Min(lvl, 9)] = 0;
            foreach (XElement item in c.Elements())
            {
                bool header = item.Name == Odf.Text + "list-header";
                if (item.Name != Odf.Text + "list-item" && !header) continue;
                int? start = int.TryParse(Odf.A(item, Odf.Text, "start-value"), NumberStyles.None, CultureInfo.InvariantCulture, out int sv) ? sv : null;
                bool first = true;
                foreach (XElement inner in item.Elements())
                {
                    if (inner.Name == Odf.Text + "list") { Block(inner, shapeChains, paragraphs, lvl, ls, counters, shape); continue; }
                    if (inner.Name != Odf.Text + "p" && inner.Name != Odf.Text + "h") continue;
                    TextBullet? bullet = header || !first ? TextBullet.None : Bullet(ls, lvl, counters, start, inner);
                    paragraphs.Add(Paragraph(inner, shapeChains, Math.Min(lvl, 8), bullet, ListLevel(ls, lvl)));
                    first = false;
                }
            }
        }
    }

    private static XElement? ListLevel(XElement? ls, int level)
    {
        if (ls is null) return null;
        string want = (level + 1).ToString(CultureInfo.InvariantCulture);
        foreach (XElement l in ls.Elements())
            if (Odf.A(l, Odf.Text, "level") == want) return l;
        return null;
    }

    private TextBullet Bullet(XElement? ls, int level, int[] counters, int? start, XElement p)
    {
        XElement? l = ListLevel(ls, level);
        if (l is null) return TextBullet.None;
        XElement? tp = l.Element(Odf.Style + "text-properties");
        string? face = Odf.A(tp, Odf.Fo, "font-family") ?? (Odf.A(tp, Odf.Style, "font-name") is string fn ? _deck.Styles.FontFamily(fn) : null);
        SlideColor? color = Odf.Color(Odf.A(tp, Odf.Fo, "color"));
        double? pct = Odf.Percent(Odf.A(tp, Odf.Fo, "font-size"));
        bool hasText = PlainText(p).Length > 0;
        if (l.Name == Odf.Text + "list-level-style-bullet")
            return new TextBullet(BulletKind.Character, Odf.A(l, Odf.Text, "bullet-char") ?? "•", face, color, pct, null, null, null, 1);
        if (l.Name == Odf.Text + "list-level-style-image")
            return new TextBullet(BulletKind.Picture, "", face, color, pct, null, _deck.Image(Odf.A(l, Odf.XLink, "href")), null, 1);
        if (l.Name == Odf.Text + "list-level-style-number")
        {
            string format = Odf.A(l, Odf.Style, "num-format") ?? "1";
            if (format.Length == 0) return TextBullet.None;
            int startAt = int.TryParse(Odf.A(l, Odf.Text, "start-value"), NumberStyles.None, CultureInfo.InvariantCulture, out int s) ? s : 1;
            int lv = Math.Min(level, 9);
            if (start is int sv) counters[lv] = sv;
            else if (hasText) counters[lv] = counters[lv] == 0 ? startAt : counters[lv] + 1;
            for (int i = lv + 1; i < counters.Length; i++) counters[i] = 0;
            int n = Math.Max(1, counters[lv] == 0 ? startAt : counters[lv]);
            string number = format switch
            {
                "a" => Numbering.Label("alphaLcPlain", n),
                "A" => Numbering.Label("alphaUcPlain", n),
                "i" => Numbering.Roman(n).ToLowerInvariant(),
                "I" => Numbering.Roman(n),
                _ => n.ToString(CultureInfo.InvariantCulture),
            };
            string label = (Odf.A(l, Odf.Style, "num-prefix") ?? "") + number + (Odf.A(l, Odf.Style, "num-suffix") ?? "");
            return new TextBullet(BulletKind.AutoNumber, label, face, color, pct, null, null, "odf:" + format, startAt);
        }
        return TextBullet.None;
    }

    private TextParagraph Paragraph(XElement p, List<XElement>[] shapeChains, int level, TextBullet? bullet, XElement? listLevel)
    {
        var chains = new List<List<XElement>> { _deck.Styles.Chain(_scope, "paragraph", Odf.A(p, Odf.Text, "style-name")) };
        chains.AddRange(OutlineChains(shapeChains, level));
        chains.AddRange(shapeChains);
        List<XElement>[] all = chains.ToArray();
        string? Pp(XNamespace ns, string a) => OdfStyles.Prop(all, "paragraph-properties", ns, a);

        TextAlignment align = Pp(Odf.Fo, "text-align") switch
        {
            "center" => TextAlignment.Center,
            "end" or "right" => TextAlignment.Right,
            "justify" => TextAlignment.Justify,
            _ => TextAlignment.Left,
        };
        bool rtl = Pp(Odf.Style, "writing-mode") is "rl-tb" or "rl";
        long marL = Units.ParseLength(Pp(Odf.Fo, "margin-left") ?? "0") ?? 0;
        long marR = Units.ParseLength(Pp(Odf.Fo, "margin-right") ?? "0") ?? 0;
        long indent = Units.ParseLength(Pp(Odf.Fo, "text-indent") ?? "0") ?? 0;
        XElement? llp = listLevel?.Element(Odf.Style + "list-level-properties");
        // [ODF 1.3] §20.431: label-width-and-position is the default mode; label-alignment uses §17.20 instead.
        if (Odf.A(llp, Odf.Text, "list-level-position-and-space-mode") == "label-alignment")
        {
            if (llp!.Element(Odf.Style + "list-level-label-alignment") is XElement align2)
            {
                marL += Odf.Length(align2, Odf.Fo, "margin-left") ?? 0;
                indent = Odf.Length(align2, Odf.Fo, "text-indent") ?? indent;
            }
        }
        else if (llp is not null)
        {
            // D-540 (S-6), label-width-and-position: the label starts text:space-before after the paragraph's left
            // margin (§20.435) and the text text:min-label-width after the label's start (§20.433). In the model's
            // terms the text margin is margin + space-before + min-label-width and the first line, where the label
            // sits, starts min-label-width before it.
            long before = Odf.Length(llp, Odf.Text, "space-before") ?? 0;
            long width = Odf.Length(llp, Odf.Text, "min-label-width") ?? 0;
            if (before != 0 || width != 0)
            {
                marL += before + width;
                indent = -width;
            }
        }
        TextSpacing Space(string a)
        {
            string? v = Pp(Odf.Fo, a);
            return v is null ? TextSpacing.Pt(0) : Odf.Percent(v) is double pc ? TextSpacing.Pct(pc) : TextSpacing.Pt((Units.ParseLength(v) ?? 0) / 12700.0);
        }
        TextSpacing line = Pp(Odf.Fo, "line-height") is string lh
            ? (Odf.Percent(lh) is double lp ? TextSpacing.Pct(lp) : TextSpacing.Pt((Units.ParseLength(lh) ?? 0) / 12700.0))
            : Pp(Odf.Style, "line-height-at-least") is string la ? TextSpacing.Pt((Units.ParseLength(la) ?? 0) / 12700.0) : TextSpacing.Pct(100);

        TextFont baseFont = Font(all, null);
        var runs = new List<TextRun>();
        Runs(p, all, runs, null, baseFont, true);
        var tabs = new List<TabStop>();
        foreach (List<XElement> ch in all)
        {
            foreach (XElement s in ch)
            {
                XElement? ts = s.Element(Odf.Style + "paragraph-properties")?.Element(Odf.Style + "tab-stops");
                if (ts is null) continue;
                foreach (XElement t in ts.Elements(Odf.Style + "tab-stop"))
                    tabs.Add(new TabStop(Odf.Length(t, Odf.Style, "position") ?? 0, Odf.A(t, Odf.Style, "type") switch { "center" => "ctr", "right" => "r", "char" => "dec", _ => "l" }));
                goto doneTabs;
            }
        }
    doneTabs:
        return new TextParagraph(level, align, rtl, marL, marR, indent, line, Space("margin-top"), Space("margin-bottom"),
            bullet ?? TextBullet.None, tabs, runs, baseFont) { FontAlignment = Pp(Odf.Style, "vertical-align") };
    }

    /// <summary>For an outline placeholder, level n (from 1) of its text uses the master's "…-outline{n}" style.</summary>
    private IEnumerable<List<XElement>> OutlineChains(List<XElement>[] shapeChains, int level)
    {
        if (level == 0) yield break;
        foreach (List<XElement> chain in shapeChains)
        {
            foreach (XElement s in chain)
            {
                string? name = Odf.A(s, Odf.Style, "name");
                if (name is null || !name.EndsWith("-outline1", StringComparison.Ordinal)) continue;
                string want = name[..^1] + (level + 1).ToString(CultureInfo.InvariantCulture);
                yield return _deck.Styles.Chain(_scope, "presentation", want);
                yield break;
            }
        }
    }

    /// <summary>
    /// Runs of a paragraph or span. ODF white space (ODF 1.3 Part 3 §6.1.2): in a paragraph, every run of the space,
    /// tab, carriage-return and line-feed characters counts as one space, and white space at the start of the
    /// paragraph is ignored; text:s, text:tab and text:line-break stand for the characters they name. This is the
    /// format's definition of the stored text, so the model's text is what the file encodes.
    /// </summary>
    private void Runs(XElement container, List<XElement>[] chains, List<TextRun> runs, SlideHyperlink? link, TextFont font, bool paragraphStart)
    {
        bool afterSpace = paragraphStart;
        void Text(string raw, TextFont f, SlideHyperlink? l)
        {
            var sb = new StringBuilder(raw.Length);
            foreach (char ch in raw)
            {
                if (ch is ' ' or '\t' or '\r' or '\n')
                {
                    if (!afterSpace) sb.Append(' ');
                    afterSpace = true;
                }
                else
                {
                    sb.Append(ch);
                    afterSpace = false;
                }
            }
            if (sb.Length == 0) return;
            _ctx.CountText(sb.Length, Part);
            runs.Add(new TextRun(TextRunKind.Text, sb.ToString(), f, l, null));
        }
        void Walk(XElement el, TextFont f, SlideHyperlink? l)
        {
            foreach (XNode node in el.Nodes())
            {
                if (node is XText t) { Text(t.Value, f, l); continue; }
                if (node is not XElement c) continue;
                if (c.Name == Odf.Text + "s")
                {
                    int n = (int)_ctx.InRange(long.TryParse(Odf.A(c, Odf.Text, "c"), NumberStyles.None, CultureInfo.InvariantCulture, out long k) ? k : 1, 1, 100000, "A run of spaces (text:s text:c)", _page.Index, Part);
                    _ctx.CountText(n, Part);
                    runs.Add(new TextRun(TextRunKind.Text, new string(' ', n), f, l, null));
                    afterSpace = false;
                }
                else if (c.Name == Odf.Text + "tab")
                {
                    runs.Add(new TextRun(TextRunKind.Text, "\t", f, l, null));
                    afterSpace = false;
                }
                else if (c.Name == Odf.Text + "line-break")
                {
                    runs.Add(new TextRun(TextRunKind.LineBreak, "\v", f, null, null));
                    afterSpace = true;
                }
                else if (c.Name == Odf.Text + "span")
                {
                    var spanChains = new List<List<XElement>> { _deck.Styles.Chain(_scope, "text", Odf.A(c, Odf.Text, "style-name")) };
                    spanChains.AddRange(chains);
                    Walk(c, Font(spanChains.ToArray(), f), l);
                }
                else if (c.Name == Odf.Text + "a")
                {
                    Walk(c, f, Link(Odf.A(c, Odf.XLink, "href")));
                }
                else if (c.Name == Odf.Text + "page-number" || c.Name == Odf.Text + "page-count" || c.Name == Odf.Text + "date"
                    || c.Name == Odf.Text + "time" || c.Name == Odf.Text + "title" || c.Name == Odf.Text + "author-name")
                {
                    string stored = c.Value;
                    if (c.Name == Odf.Text + "page-number" && _origin == ShapeOrigin.Master) stored = (_page.Index + 1).ToString(CultureInfo.InvariantCulture);
                    _ctx.CountText(stored.Length, Part);
                    runs.Add(new TextRun(TextRunKind.Field, stored, f, l, c.Name.LocalName));
                    afterSpace = false;
                }
                else if (c.Name.Namespace == Odf.Presentation && c.Name.LocalName is "footer" or "header" or "date-time")
                {
                    string attr = "use-" + c.Name.LocalName + "-name";
                    string? declName = Odf.A(_page.Page, Odf.Presentation, attr);
                    Dictionary<string, string> decls = c.Name.LocalName switch { "footer" => _deck.FooterDecls, "header" => _deck.HeaderDecls, _ => _deck.DateDecls };
                    string text = declName is not null && decls.TryGetValue(declName, out string? v) ? v : "";
                    _ctx.CountText(text.Length, Part);
                    runs.Add(new TextRun(TextRunKind.Field, text, f, l, c.Name.LocalName));
                    afterSpace = false;
                }
                else if (c.Name == Odf.Office + "annotation" || c.Name == Odf.OfficeOoo + "annotation")
                {
                    InlineAnnotation(c);   // D-505: a comment anchored in the text becomes a slide comment
                }
                else if (c.Name == Odf.Text + "note")
                {
                    _ctx.WarnOnce(SlidesWarningFeatures.Footnote, SlidesWarningCode.ContentNotDrawn,
                        "A footnote or endnote (text:note) is not part of the model; its mark and its text are not shown.", _page.Index, Part);
                }
                else if (c.Name == Odf.Office + "annotation-end" || c.Name == Odf.OfficeOoo + "annotation-end" || c.Name.LocalName is "bookmark" or "bookmark-start" or "bookmark-end"
                    or "reference-mark" or "reference-mark-start" or "reference-mark-end" or "soft-page-break" or "change" or "change-start" or "change-end")
                {
                    // Markers: nothing to show.
                }
                else if (c.Name.Namespace == Odf.Text)
                {
                    Walk(c, f, l);   // other inline elements (text:sequence, text:meta...) keep their text
                }
                else
                {
                    _ctx.WarnOnce(SlidesWarningFeatures.UnknownContent, SlidesWarningCode.ContentNotDrawn,
                        $"An element inside text ({c.Name.LocalName}) is not shown.", _page.Index, Part);
                }
            }
        }
        Walk(container, font, link);
    }

    private SlideHyperlink? Link(string? href)
    {
        if (href is null) return null;
        if (href.StartsWith('#'))
        {
            string target = Pptx.Opc.Unescape(href[1..]);
            if (_deck.PageIndex.TryGetValue(target, out int idx)) return new SlideHyperlink(HyperlinkKind.Slide, null, idx, null, null);
            return new SlideHyperlink(HyperlinkKind.Action, null, null, href, null);
        }
        _deck.External.Add(new ExternalReference(ExternalReferenceKind.Hyperlink, href, Part));
        return new SlideHyperlink(HyperlinkKind.External, href, null, null, null);
    }

    /// <summary>Text formatting along the chains (span, paragraph, outline level, shape style, defaults). Relative font
    /// sizes ("120%") scale the size inherited from <paramref name="parent"/> or the next style that sets one.</summary>
    private TextFont Font(List<XElement>[] chains, TextFont? parent)
    {
        string? T(XNamespace ns, string a) => OdfStyles.Prop(chains, "text-properties", ns, a);
        string? Face(string fontNameAttr, string familyAttr)
        {
            if (T(Odf.Style, fontNameAttr) is string fn) return _deck.Styles.FontFamily(fn);
            return T(Odf.Fo, familyAttr)?.Trim('\'', '"') ?? (fontNameAttr == "font-name" ? parent?.Latin : null);
        }
        double size = parent?.Size ?? 18;
        foreach (List<XElement> ch in chains)
        {
            bool found = false;
            foreach (XElement s in ch)
            {
                string? v = s.Element(Odf.Style + "text-properties")?.Attribute(Odf.Fo + "font-size")?.Value;
                if (v is null) continue;
                if (Odf.Percent(v) is double pct) size = size * pct / 100;
                else if (Units.ParseLength(v) is long emu) size = emu / 12700.0;
                found = true;
                break;
            }
            if (found) break;
        }
        string? weight = T(Odf.Fo, "font-weight");
        bool bold = weight is not null ? weight == "bold" || (int.TryParse(weight, out int wv) && wv >= 600) : parent?.Bold ?? false;
        string? styleAttr = T(Odf.Fo, "font-style");
        bool italic = styleAttr is not null ? styleAttr is "italic" or "oblique" : parent?.Italic ?? false;
        string? ul = T(Odf.Style, "text-underline-style");
        string underline = ul is null ? parent?.Underline ?? "none" : ul == "none" ? "none"
            : T(Odf.Style, "text-underline-type") == "double" ? "dbl" : ul switch { "solid" => "sng", "dotted" => "dotted", "dash" => "dash", "wave" => "wavy", _ => "sng" };
        string? lt = T(Odf.Style, "text-line-through-style");
        TextStrike strike = lt is null ? parent?.Strike ?? TextStrike.None : lt == "none" ? TextStrike.None
            : T(Odf.Style, "text-line-through-type") == "double" ? TextStrike.Double : TextStrike.Single;
        double baseline = parent?.Baseline ?? 0;
        if (T(Odf.Style, "text-position") is string pos)
        {
            string first = pos.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            baseline = first == "super" ? 33 : first == "sub" ? -33 : Odf.Percent(first) ?? 0;
        }
        TextCaps caps = T(Odf.Fo, "font-variant") == "small-caps" ? TextCaps.Small : T(Odf.Fo, "text-transform") == "uppercase" ? TextCaps.All : parent?.Caps ?? TextCaps.None;
        double spacing = T(Odf.Fo, "letter-spacing") is string ls && ls != "normal" ? (Units.ParseLength(ls) ?? 0) / 12700.0 : parent?.Spacing ?? 0;
        SlideFill fill = Odf.Color(T(Odf.Fo, "color")) is SlideColor c ? new SolidFill(c) : parent?.Fill ?? DefaultFont.Fill;
        SlideColor? highlight = T(Odf.Fo, "background-color") is string bg && bg != "transparent" ? Odf.Color(bg) : parent?.Highlight;
        string? lang = T(Odf.Fo, "language") is string l ? (T(Odf.Fo, "country") is string co ? l + "-" + co : l) : parent?.Language;
        // D-505: shadow and relief are carried; an outline font and engraving are reported (ODF gives no outline width).
        string? shadowAttr = T(Odf.Fo, "text-shadow");
        bool shadow = shadowAttr is not null ? shadowAttr != "none" : parent?.Shadow ?? false;
        string? relief = T(Odf.Style, "font-relief");
        bool emboss = relief is not null ? relief == "embossed" : parent?.Emboss ?? false;
        if (relief == "engraved")
            _ctx.WarnOnce(SlidesWarningFeatures.TextEffect, SlidesWarningCode.ContentNotDrawn,
                "Engraved text (style:font-relief) is not in the model.", _page.Index, Part);
        if (T(Odf.Style, "text-outline") == "true")
            _ctx.WarnOnce(SlidesWarningFeatures.TextOutline, SlidesWarningCode.ContentNotDrawn,
                "Outline text (style:text-outline) is not in the model: ODF stores no outline width or colour, and the text is drawn filled.", _page.Index, Part);
        // 1.2.0 (N5): the underline's own colour and width (ODF 1.3 Part 3 §20.388, §20.392). "font-color" and the
        // automatic widths ("auto", "normal") follow the text: null. A length is a width; the keyword and relative widths
        // have no defined size, so they are reported and the underline keeps the default width.
        string? uColor = T(Odf.Style, "text-underline-color");
        SlideFill? uFill = uColor is null ? parent?.UnderlineFill
            : uColor == "font-color" ? null : Odf.Color(uColor) is SlideColor uc ? new SolidFill(uc) : null;
        string? uWidth = T(Odf.Style, "text-underline-width");
        LineStyle? uLine = parent?.UnderlineLine;
        if (uWidth is not null)
        {
            uLine = null;
            if (uWidth is "auto" or "normal") { }
            else if (Odf.Percent(uWidth) is null && Units.ParseLength(uWidth) is long uw)
                uLine = new LineStyle(Math.Max(0, uw), uFill ?? fill, null, null, LineCap.Flat, LineJoin.Miter, 8, "sng", null, null);
            else
                _ctx.WarnOnce(SlidesWarningFeatures.TextProperty, SlidesWarningCode.ContentNotDrawn,
                    "An underline width with no defined size (style:text-underline-width=" + uWidth + ") is drawn at the default width.", _page.Index, Part, "underline-width:" + uWidth);
        }
        return new TextFont(Face("font-name", "font-family"), Face("font-name-asian", "font-family-asian") ?? parent?.EastAsian,
            Face("font-name-complex", "font-family-complex") ?? parent?.ComplexScript, null, size, bold, italic, underline, strike,
            baseline, caps, spacing, fill, highlight, lang) { Shadow = shadow, Emboss = emboss, UnderlineFill = uFill, UnderlineLine = uLine };
    }

    // ---- Tables ---------------------------------------------------------------------------------------------

    private SlideTable Table(XElement t, double frameWidth, SlideFill background)
    {
        var widths = new List<long>();
        var rowsEl = new List<(XElement Row, int Repeat)>();
        long cells = 0;
        long columnCount = 0;
        foreach (XElement c in t.Elements())
        {
            if (c.Name == Odf.Table + "table-column")
            {
                int rep = Repeat(c, "number-columns-repeated");
                long w = Units.ParseLength(OdfStyles.Prop(new[] { _deck.Styles.Chain(_scope, "table-column", Odf.A(c, Odf.Table, "style-name")) },
                    "table-column-properties", Odf.Style, "column-width") ?? "0") ?? 0;
                columnCount += rep;
                if (_ctx.Options.MaxTableCells is int mc && columnCount > mc) throw _ctx.Limit(SlidesLimit.TableCells, columnCount, mc, Part);
                for (int i = 0; i < rep; i++) widths.Add(Math.Max(0, w));
            }
            else if (c.Name == Odf.Table + "table-row" || c.Name == Odf.Table + "table-rows" || c.Name == Odf.Table + "table-header-rows")
            {
                IEnumerable<XElement> rows = c.Name == Odf.Table + "table-row" ? new[] { c } : c.Elements(Odf.Table + "table-row");
                foreach (XElement r in rows)
                {
                    int rep = Repeat(r, "number-rows-repeated");
                    cells += (long)rep * Math.Max(1, columnCount);
                    if (_ctx.Options.MaxTableCells is int max && cells > max) throw _ctx.Limit(SlidesLimit.TableCells, cells, max, Part);
                    rowsEl.Add((r, rep));
                }
            }
        }
        if (widths.Count == 0) widths.Add((long)frameWidth);
        int cols = widths.Count;
        // The grid is only built once its full size is known to be within the limit (columns may follow rows).
        long totalRows = 0;
        foreach ((XElement _, int rep) in rowsEl) totalRows += rep;
        long gridCells = totalRows * cols;
        if (_ctx.Options.MaxTableCells is int maxGrid && gridCells > maxGrid) throw _ctx.Limit(SlidesLimit.TableCells, gridCells, maxGrid, Part);
        if (gridCells > int.MaxValue / 2) throw _ctx.Limit(SlidesLimit.TableCells, gridCells, int.MaxValue / 2, Part);
        XElement? template = null;
        string? tn = Odf.A(t, Odf.Table, "template-name");
        if (tn is not null && !_deck.Styles.TableTemplates.TryGetValue(tn, out template))
            _ctx.Warn(SlidesWarningCode.MissingTableStyle, $"The table template '{tn}' is not in the file.", _page.Index, Part);
        var opts = new TableOptions(Odf.A(t, Odf.Table, "use-first-row-styles") == "true", Odf.A(t, Odf.Table, "use-last-row-styles") == "true",
            Odf.A(t, Odf.Table, "use-first-column-styles") == "true", Odf.A(t, Odf.Table, "use-last-column-styles") == "true",
            Odf.A(t, Odf.Table, "use-banding-rows-styles") == "true", Odf.A(t, Odf.Table, "use-banding-columns-styles") == "true", false);

        var expanded = new List<(XElement Row, int Index)>();
        foreach ((XElement r, int rep) in rowsEl) for (int i = 0; i < rep; i++) expanded.Add((r, i));
        var rows2 = new List<TableRow>(expanded.Count);
        var covered = new bool[expanded.Count, cols];
        for (int ri = 0; ri < expanded.Count; ri++)
        {
            _ctx.ThrowIfCancelled();
            XElement row = expanded[ri].Row;
            long height = Units.ParseLength(OdfStyles.Prop(new[] { _deck.Styles.Chain(_scope, "table-row", Odf.A(row, Odf.Table, "style-name")) },
                "table-row-properties", Odf.Style, "row-height") ?? OdfStyles.Prop(new[] { _deck.Styles.Chain(_scope, "table-row", Odf.A(row, Odf.Table, "style-name")) },
                "table-row-properties", Odf.Style, "min-row-height") ?? "0") ?? 0;
            var rowCells = new List<TableCell>(cols);
            int ci = 0;
            foreach (XElement cell in row.Elements())
            {
                bool isCovered = cell.Name == Odf.Table + "covered-table-cell";
                if (!isCovered && cell.Name != Odf.Table + "table-cell") continue;
                int rep = Repeat(cell, "number-columns-repeated");
                for (int k = 0; k < rep && ci < cols; k++, ci++)
                {
                    int cs = (int)_ctx.InRange(Repeat(cell, "number-columns-spanned"), 1, cols - ci, "A cell's column span", _page.Index, Part);
                    int rs = (int)_ctx.InRange(Repeat(cell, "number-rows-spanned"), 1, expanded.Count - ri, "A cell's row span", _page.Index, Part);
                    if (!isCovered)
                        for (int a = 0; a < rs; a++) for (int b = 0; b < cs; b++) if (a > 0 || b > 0) covered[ri + a, ci + b] = true;
                    rowCells.Add(Cell(cell, template, opts, ri, ci, expanded.Count, cols, isCovered || covered[ri, ci], cs, rs));
                }
            }
            while (rowCells.Count < cols)
                rowCells.Add(new TableCell(new TextBody(TextReader.DefaultBody, Array.Empty<TextParagraph>()), NoFill.Instance,
                    new CellBorders(null, null, null, null, null, null), 1, 1, covered[ri, rowCells.Count]));
            rows2.Add(new TableRow(Math.Max(0, height), rowCells));
        }
        return new SlideTable(widths, rows2, tn, tn, opts) { Background = background };
    }

    private static int Repeat(XElement e, string attr)
        => int.TryParse(Odf.A(e, Odf.Table, attr), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? Math.Max(1, n) : 1;

    private TableCell Cell(XElement cell, XElement? template, TableOptions o, int r, int c, int rows, int cols, bool covered, int cs, int rs)
    {
        var chains = new List<List<XElement>> { _deck.Styles.Chain(_scope, "table-cell", Odf.A(cell, Odf.Table, "style-name")) };
        if (template is not null)
        {
            // Highest priority first: corner and edge parts, then bands, then the body.
            void Part(string name) { if (template.Element(Odf.Table + name) is XElement p) chains.Add(_deck.Styles.Chain(_scope, "table-cell", Odf.A(p, Odf.Text, "style-name") ?? Odf.A(p, Odf.Table, "style-name"))); }
            if (o.FirstRow && r == 0) Part("first-row");
            if (o.LastRow && r == rows - 1) Part("last-row");
            if (o.FirstColumn && c == 0) Part("first-column");
            if (o.LastColumn && c == cols - 1) Part("last-column");
            if (o.BandedRows) Part((o.FirstRow ? r - 1 : r) % 2 == 0 ? "odd-rows" : "even-rows");
            if (o.BandedColumns) Part((o.FirstColumn ? c - 1 : c) % 2 == 0 ? "odd-columns" : "even-columns");
            Part("body");
        }
        List<XElement>[] all = chains.ToArray();
        SlideFill fill = FillFrom(all, "graphic-properties")
            ?? (Odf.Color(OdfStyles.Prop(all, "table-cell-properties", Odf.Fo, "background-color")) is SlideColor bc ? new SolidFill(bc) : NoFill.Instance);
        LineStyle? Border(string side)
        {
            string? v = OdfStyles.Prop(all, "table-cell-properties", Odf.Fo, "border-" + side) ?? OdfStyles.Prop(all, "table-cell-properties", Odf.Fo, "border")
                ?? OdfStyles.Prop(all, "graphic-properties", Odf.Fo, "border-" + side) ?? OdfStyles.Prop(all, "graphic-properties", Odf.Fo, "border");
            return ParseBorder(v);
        }
        long Pad(string side) => Units.ParseLength(OdfStyles.Prop(all, "table-cell-properties", Odf.Fo, "padding-" + side)
            ?? OdfStyles.Prop(all, "table-cell-properties", Odf.Fo, "padding") ?? OdfStyles.Prop(all, "graphic-properties", Odf.Fo, "padding-" + side) ?? "") ?? 0;
        TextAnchor anchor = (OdfStyles.Prop(all, "table-cell-properties", Odf.Style, "vertical-align") ?? OdfStyles.Prop(all, "graphic-properties", Odf.Draw, "textarea-vertical-align")) switch
        {
            "middle" => TextAnchor.Middle,
            "bottom" => TextAnchor.Bottom,
            _ => TextAnchor.Top,
        };
        var props = new TextBodyProperties(new EmuInsets(Math.Max(0, Pad("left")), Math.Max(0, Pad("top")), Math.Max(0, Pad("right")), Math.Max(0, Pad("bottom"))),
            anchor, false, true, TextDirection.Horizontal, 0, 1, 0, TextAutoFit.None, 1, 0, false);
        var paragraphs = new List<TextParagraph>();
        var counters = new int[10];
        foreach (XElement b in cell.Elements()) Block(b, all, paragraphs, 0, null, counters, cell);
        return new TableCell(new TextBody(props, paragraphs), fill,
            new CellBorders(Border("left"), Border("top"), Border("right"), Border("bottom"), null, null), rs, cs, covered);
    }

    /// <summary>fo:border ("0.03pt solid #000000", "none").</summary>
    private static LineStyle? ParseBorder(string? v)
    {
        if (v is null || v == "none") return null;
        long width = 9525;
        SlideColor color = SlideColor.FromRgb(0, 0, 0, null);
        string dash = "solid";
        string compound = "sng";
        foreach (string part in v.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith('#') && Odf.Color(part) is SlideColor c) color = c;
            else if (part is "none" or "hidden") return null;
            else if (part is "dotted") dash = "sysDot";
            else if (part is "dashed") dash = "dash";
            else if (part is "double") compound = "dbl";
            else if (Units.ParseLength(part) is long l && part.Any(char.IsLetter)) width = l;
        }
        return new LineStyle(Math.Max(0, width), new SolidFill(color), dash, null, LineCap.Flat, LineJoin.Miter, 8, compound, null, null);
    }
}

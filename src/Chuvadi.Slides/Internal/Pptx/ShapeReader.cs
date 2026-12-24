using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Chuvadi.Slides.Internal.Geometry;

namespace Chuvadi.Slides.Internal.Pptx;

/// <summary>
/// Reads one shape tree (p:spTree of a slide, layout or master, or a SmartArt drawing) into model shapes. Placeholders
/// inherit position, outline, fill, line, body properties and list styles from the layout and master placeholders they
/// match. Every shape is counted against <see cref="SlidesReadOptions.MaxShapesPerSlide"/> and every group level
/// against <see cref="SlidesReadOptions.MaxGroupDepth"/>.
/// </summary>
internal sealed class ShapeReader
{
    private readonly PptxDeck _deck;
    private readonly ReadContext _ctx;
    private readonly string _part;
    private readonly int? _slide;
    private readonly ShapeOrigin _origin;
    private readonly LayoutInfo? _layout;
    private readonly MasterInfo _master;
    private readonly PaintScope _paint;
    private readonly Func<int> _countShape;

    public ShapeReader(PptxDeck deck, string part, int? slideIndex, ShapeOrigin origin, LayoutInfo? layout, MasterInfo master,
        PaintScope paint, Func<int> countShape)
    {
        _deck = deck;
        _ctx = deck.Ctx;
        _part = part;
        _slide = slideIndex;
        _origin = origin;
        _layout = layout;
        _master = master;
        _paint = paint;
        _countShape = countShape;
    }

    /// <summary>Reads the drawable shapes of a tree. <paramref name="skipPlaceholders"/> for layout and master trees,
    /// whose placeholders are not drawn on slides.</summary>
    public List<SlideShape> ReadTree(XElement? tree, bool skipPlaceholders, Placement placement, SlideFill? groupFill)
    {
        var list = new List<SlideShape>();
        foreach (XElement e in X.Kids(tree))
        {
            _ctx.ThrowIfCancelled();
            string n = e.Name.LocalName;
            if (n is not ("sp" or "pic" or "graphicFrame" or "grpSp" or "cxnSp" or "contentPart"))
            {
                // The group's own properties and extensions; anything else is not in the schema here (D-505: reported).
                if (n is not ("nvGrpSpPr" or "grpSpPr" or "extLst"))
                    _ctx.WarnOnce(SlidesWarningFeatures.UnknownContent, SlidesWarningCode.DamagedContent,
                        $"An element the shape tree does not define ({n}) was skipped.", _slide, _part, n);
                continue;
            }
            if (skipPlaceholders && LayoutInfo.PlaceholderOf(e) is not null) continue;
            SlideShape? s;
            try
            {
                s = Shape(e, placement, groupFill);
            }
            catch (GeometryException ex)
            {
                _ctx.Warn(SlidesWarningCode.DamagedContent, "A shape was skipped: " + ex.Message, _slide, _part);
                continue;
            }
            if (s is not null) list.Add(s);
        }
        return list;
    }

    private SlideShape? Shape(XElement e, Placement placement, SlideFill? groupFill)
    {
        int count = _countShape();
        if (_ctx.Options.MaxShapesPerSlide is int max && count > max)
            throw _ctx.Limit(SlidesLimit.ShapesPerSlide, count, max, _part);
        return e.Name.LocalName switch
        {
            "sp" => AutoShape(e, placement, groupFill),
            "cxnSp" => Connector(e, placement, groupFill),
            "pic" => Picture(e, placement, groupFill),
            "grpSp" => Group(e, placement, groupFill),
            "graphicFrame" => Frame(e, placement, groupFill),
            "contentPart" => Unsupported(e, placement, UnsupportedKind.Ink, null, null, "Ink is not drawn."),
            _ => null,
        };
    }

    // ---- Common --------------------------------------------------------------------------------------------------

    private sealed class Inherit
    {
        public XElement? Ph;
        public string? PhType;
        public long? PhIndex;
        public PlaceholderDef? LayoutPh;
        public PlaceholderDef? MasterPh;

        /// <summary>The spPr chain: own, layout placeholder's, master placeholder's.</summary>
        public List<XElement?> SpPr(XElement own) => new() { Pr(own), Pr(LayoutPh?.Shape), Pr(MasterPh?.Shape) };

        public static XElement? Pr(XElement? shape) => shape is null ? null : X.Kid(shape, "spPr") ?? X.Kid(shape, "grpSpPr");
    }

    private Inherit Placeholders(XElement e)
    {
        var inh = new Inherit { Ph = LayoutInfo.PlaceholderOf(e) };
        if (inh.Ph is null || _origin != ShapeOrigin.Slide) return inh;
        inh.PhType = X.A(inh.Ph, "type") ?? "obj";
        inh.PhIndex = X.Long(inh.Ph, "idx");
        inh.LayoutPh = _layout?.Find(inh.PhType, inh.PhIndex);
        string masterType = inh.LayoutPh?.Type ?? inh.PhType;
        inh.MasterPh = _master.Find(masterType);
        return inh;
    }

    /// <summary>Name, description, hidden, hyperlink: from the non-visual properties (p:nvSpPr/p:cNvPr and alike).</summary>
    private ShapeCommon Common(XElement e, Placed slideBox, Inherit inh)
    {
        XElement? cNvPr = null;
        foreach (XElement nv in X.Kids(e))
            if (nv.Name.LocalName.StartsWith("nv", StringComparison.Ordinal)) { cNvPr = X.Kid(nv, "cNvPr"); break; }
        string? name = X.A(cNvPr, "name");
        string? descr = X.A(cNvPr, "descr");
        string? title = X.A(cNvPr, "title");
        if (name is not null) _ctx.CountText(name.Length, _part);
        if (descr is not null) _ctx.CountText(descr.Length, _part);
        PlaceholderInfo? ph = inh.Ph is null ? null : new PlaceholderInfo(X.A(inh.Ph, "type") ?? "obj", X.Long(inh.Ph, "idx"));
        return new ShapeCommon
        {
            Id = X.A(cNvPr, "id"),
            Name = name,
            AltText = descr,
            Title = title,
            Hidden = X.Bool(cNvPr, "hidden") ?? false,
            Bounds = slideBox.Rect,
            Rotation = slideBox.Rot,
            FlipH = slideBox.FlipH,
            FlipV = slideBox.FlipV,
            Origin = _origin,
            Placeholder = ph,
            Hyperlink = _deck.Hyperlink(X.Kid(cNvPr, "hlinkClick"), _part),
        };
    }

    /// <summary>The first a:xfrm in the chain (own spPr, then the placeholders'), in the space of the shape's parent.</summary>
    private static Placed Box(IEnumerable<XElement?> chain)
    {
        foreach (XElement? pr in chain)
        {
            XElement? xfrm = X.Kid(pr, "xfrm");
            if (xfrm is null) continue;
            return FromXfrm(xfrm);
        }
        return new Placed(0, 0, 0, 0, 0, false, false);
    }

    private static Placed FromXfrm(XElement xfrm)
    {
        XElement? off = X.Kid(xfrm, "off"), ext = X.Kid(xfrm, "ext");
        return new Placed(X.Emu(off, "x") ?? 0, X.Emu(off, "y") ?? 0, Math.Max(0, X.Emu(ext, "cx") ?? 0), Math.Max(0, X.Emu(ext, "cy") ?? 0),
            Norm(X.Angle(xfrm, "rot") ?? 0), X.Bool(xfrm, "flipH") ?? false, X.Bool(xfrm, "flipV") ?? false);
    }

    private static double Norm(double d)
    {
        d %= 360;
        return d < 0 ? d + 360 : d;
    }

    /// <summary>The shape's p:style, from itself or the placeholders it inherits from.</summary>
    private static XElement? Style(XElement e, Inherit inh)
        => X.Kid(e, "style") ?? (inh.LayoutPh is null ? null : X.Kid(inh.LayoutPh.Shape, "style"))
            ?? (inh.MasterPh is null ? null : X.Kid(inh.MasterPh.Shape, "style"));

    /// <summary>
    /// D-505: shape effects and 3-D are not in the model, so they are reported, once per slide part: the spPr chain's
    /// effect list or effect container (the first that has either wins, as for fills), else the theme effect style the
    /// p:style's effectRef names (idx 1 to 3; 0 is none), and any 3-D scene or shape properties.
    /// </summary>
    private void ReportEffects(IReadOnlyList<XElement?> spPr, XElement? style)
    {
        bool own = false, effects = false, threeD = false;
        foreach (XElement? pr in spPr)
        {
            if (pr is null) continue;
            if (!own && X.Kid(pr, "effectLst") is XElement fx)
            {
                own = true;
                effects = fx.HasElements;
            }
            else if (!own && X.Kid(pr, "effectDag") is not null)
            {
                own = true;
                effects = true;
            }
            if (X.Kid(pr, "scene3d") is not null || X.Kid(pr, "sp3d") is not null) threeD = true;
        }
        if (!own && X.Kid(style, "effectRef") is XElement er && X.Int(er, "idx") is int idx && idx > 0
            && idx <= _paint.Theme.EffectStyles.Count && _paint.Theme.EffectStyles[idx - 1] is XElement es)
        {
            if (X.Kid(es, "effectLst") is XElement efx ? efx.HasElements : X.Kid(es, "effectDag") is not null) effects = true;
            if (X.Kid(es, "scene3d") is not null || X.Kid(es, "sp3d") is not null) threeD = true;
        }
        if (effects)
            _ctx.WarnOnce(SlidesWarningFeatures.ShapeEffect, SlidesWarningCode.ContentNotDrawn,
                "Shape effects (shadow, glow, reflection, soft edge) are not in the model; the shapes are drawn without them.", _slide, _part);
        if (threeD)
            _ctx.WarnOnce(SlidesWarningFeatures.ThreeD, SlidesWarningCode.ContentNotDrawn,
                "3-D effects (a scene, bevel or extrusion) are not in the model; the shapes are drawn flat.", _slide, _part);
    }

    /// <summary>Fill: the spPr chain, then the style's fill reference (theme fill style with phClr = the reference's colour).</summary>
    private SlideFill Fill(List<XElement?> spPr, XElement? style, SlideFill? groupFill)
    {
        PaintScope scope = _paint.With(group: groupFill);
        foreach (XElement? pr in spPr)
            if (Paint.FillIn(pr, scope) is SlideFill f) return f;
        return StyleFill(X.Kid(style, "fillRef"), scope) ?? NoFill.Instance;
    }

    /// <summary>A theme fill style by reference index (0: none; 1–999: fill styles; 1001 and up: background fills).</summary>
    public SlideFill? StyleFill(XElement? fillRef, PaintScope scope)
    {
        if (fillRef is null) return null;
        long idx = X.Long(fillRef, "idx") ?? 0;
        if (idx <= 0) return NoFill.Instance;
        List<XElement> list = idx >= 1000 ? _master.Theme.BackgroundFillStyles : _master.Theme.FillStyles;
        long i = idx >= 1000 ? idx - 1001 : idx - 1;
        if (i < 0 || i >= list.Count)
        {
            _ctx.Warn(SlidesWarningCode.UnresolvedReference, $"Fill style {idx} is not in the theme.", _slide, _part);
            return null;
        }
        PaintScope ps = scope.With(ph: Paint.ColorIn(fillRef, scope));
        return Paint.Fill(list[(int)i], ps);
    }

    private LineStyle Line(List<XElement?> spPr, XElement? style)
    {
        var chain = new List<XElement?>();
        foreach (XElement? pr in spPr) chain.Add(X.Kid(pr, "ln"));
        XElement? lnRef = X.Kid(style, "lnRef");
        PaintScope? styleScope = null;
        if (lnRef is not null)
        {
            long idx = X.Long(lnRef, "idx") ?? 0;
            if (idx >= 1 && idx <= _master.Theme.LineStyles.Count)
            {
                chain.Add(_master.Theme.LineStyles[(int)idx - 1]);
                styleScope = _paint.With(ph: Paint.ColorIn(lnRef, _paint));
            }
        }
        return Paint.Line(chain, _paint, styleScope);
    }

    // ---- Shapes --------------------------------------------------------------------------------------------------

    private SlideShape? AutoShape(XElement e, Placement placement, SlideFill? groupFill)
    {
        Inherit inh = Placeholders(e);
        List<XElement?> spPr = inh.SpPr(e);
        Placed box = placement.ToSlide(Box(spPr));
        XElement? style = Style(e, inh);
        ReportEffects(spPr, style);
        XElement? txBody = X.Kid(e, "txBody");

        TextBody? text = null;
        if (txBody is not null || inh.Ph is not null)
            text = ReadText(txBody, inh, style);
        // A placeholder with no text of its own is not drawn on a slide (its prompt text lives on the layout).
        if (inh.Ph is not null && _origin == ShapeOrigin.Slide && (text is null || text.IsEmpty)) return null;
        if (text is not null && text.Paragraphs.Count == 0) text = null;

        ShapeGeometry geo = GeometryBuilder.Build(spPr, (long)Math.Round(box.W), (long)Math.Round(box.H), _ctx, _part, _slide);
        bool isTextBox = X.Bool(X.Path(e, "nvSpPr", "cNvSpPr"), "txBox") ?? false;
        return new AutoShape(Common(e, box, inh), geo, Fill(spPr, style, groupFill), Line(spPr, style), text, isTextBox);
    }

    /// <summary>Text with its inheritance: the placeholders' list styles and body properties, the master's text style,
    /// the presentation's default text style, and the shape style's font reference.</summary>
    public TextBody ReadText(XElement? txBody, XElement? style)
        => ReadText(txBody, new Inherit(), style);

    private TextBody ReadText(XElement? txBody, Inherit inh, XElement? style)
    {
        var src = new TextSources();
        if (inh.LayoutPh is not null)
        {
            XElement? b = X.Kid(inh.LayoutPh.Shape, "txBody");
            src.ListStyles.Add(X.Kid(b, "lstStyle"));
            src.BodyProperties.Add(X.Kid(b, "bodyPr"));
        }
        if (inh.MasterPh is not null)
        {
            XElement? b = X.Kid(inh.MasterPh.Shape, "txBody");
            src.ListStyles.Add(X.Kid(b, "lstStyle"));
            src.BodyProperties.Add(X.Kid(b, "bodyPr"));
        }
        string? phType = inh.Ph is null ? null : X.A(inh.Ph, "type") ?? "obj";
        if (_origin != ShapeOrigin.Slide && inh.Ph is not null) phType = null;
        XElement? fontRef = X.Kid(style, "fontRef");
        if (fontRef is not null)
        {
            src.StyleFontRank = src.ListStyles.Count;
            src.StyleFontColor = Paint.ColorIn(fontRef, _paint);
            src.StyleFontFace = X.A(fontRef, "idx") switch
            {
                "major" => _master.Theme.MajorLatin,
                "minor" => _master.Theme.MinorLatin,
                _ => null,
            };
        }
        if (inh.Ph is not null) src.ListStyles.Add(_master.TextStyleFor(phType));
        src.ListStyles.Add(_deck.DefaultTextStyle);
        var reader = new TextReader(_paint, link => _deck.Hyperlink(link, _part));
        return reader.Read(txBody, src);
    }

    private SlideShape Connector(XElement e, Placement placement, SlideFill? groupFill)
    {
        var inh = new Inherit();
        List<XElement?> spPr = inh.SpPr(e);
        Placed box = placement.ToSlide(Box(spPr));
        XElement? style = X.Kid(e, "style");
        ReportEffects(spPr, style);
        ShapeGeometry geo = GeometryBuilder.Build(spPr, (long)Math.Round(box.W), (long)Math.Round(box.H), _ctx, _part, _slide);
        _ = groupFill;
        return new ConnectorShape(Common(e, box, inh), geo, Line(spPr, style));
    }

    private SlideShape? Picture(XElement e, Placement placement, SlideFill? groupFill)
    {
        Inherit inh = Placeholders(e);
        List<XElement?> spPr = inh.SpPr(e);
        Placed box = placement.ToSlide(Box(spPr));
        XElement? blipFill = X.Kid(e, "blipFill");
        XElement? blip = X.Kid(blipFill, "blip");
        SlideImage? img = Paint.BlipImage(blip, _paint);
        XElement? nvPr = X.Path(e, "nvPicPr", "nvPr");
        bool media = X.Kid(nvPr, "videoFile") is not null || X.Kid(nvPr, "audioFile") is not null
            || X.Kid(nvPr, "quickTimeFile") is not null || HasMediaExtension(nvPr);
        if (media)
        {
            _deck.NoteMedia(nvPr, _part);
            return Unsupported(e, placement, UnsupportedKind.Media, img, null, "Audio or video is not played; its poster picture is kept.");
        }
        if (blip is not null && img is null)
            _ctx.Warn(SlidesWarningCode.MissingPart, "A picture's image part is missing.", _slide, _part);
        XElement? style = X.Kid(e, "style");
        ReportEffects(spPr, style);
        ShapeGeometry geo = GeometryBuilder.Build(spPr, (long)Math.Round(box.W), (long)Math.Round(box.H), _ctx, _part, _slide);
        var scope = _paint.With(group: groupFill);
        SlideFill bg = NoFill.Instance;
        foreach (XElement? pr in spPr) if (Paint.FillIn(pr, scope) is SlideFill f) { bg = f; break; }
        return new PictureShape(Common(e, box, inh), img, Paint.Crop(X.Kid(blipFill, "srcRect")), geo, bg, Line(spPr, style), Paint.Alpha(blip))
        {
            Adjustments = Paint.Adjustments(blip, scope),
        };
    }

    private static bool HasMediaExtension(XElement? nvPr)
    {
        foreach (XElement ext in X.KidsNamed(X.Kid(nvPr, "extLst"), "ext"))
            foreach (XElement c in X.Kids(ext))
                if (c.Name.LocalName == "media") return true;
        return false;
    }

    private SlideShape Group(XElement e, Placement placement, SlideFill? groupFill)
    {
        _ctx.EnterGroup(_part);
        try
        {
            XElement? grpSpPr = X.Kid(e, "grpSpPr");
            ReportEffects(new[] { grpSpPr }, null);
            XElement? xfrm = X.Kid(grpSpPr, "xfrm");
            Placed own = xfrm is null ? new Placed(0, 0, 0, 0, 0, false, false) : FromXfrm(xfrm);
            XElement? chOff = X.Kid(xfrm, "chOff"), chExt = X.Kid(xfrm, "chExt");
            Placement inner = placement.Child(own, X.Emu(chOff, "x") ?? own.X, X.Emu(chOff, "y") ?? own.Y,
                X.Emu(chExt, "cx") ?? own.W, X.Emu(chExt, "cy") ?? own.H);
            SlideFill? fill = Paint.FillIn(grpSpPr, _paint.With(group: groupFill)) ?? groupFill;
            List<SlideShape> children = ReadTree(e, skipPlaceholders: false, inner, fill);
            Placed box = placement.ToSlide(own);
            return new GroupShape(Common(e, box, new Inherit()), children);
        }
        finally
        {
            _ctx.ExitGroup();
        }
    }

    private SlideShape? Frame(XElement e, Placement placement, SlideFill? groupFill)
    {
        Inherit inh = Placeholders(e);
        XElement? xfrm = X.Kid(e, "xfrm");
        Placed local = xfrm is not null ? FromXfrm(xfrm) : Box(new List<XElement?> { Inherit.Pr(inh.LayoutPh?.Shape), Inherit.Pr(inh.MasterPh?.Shape) });
        Placed box = placement.ToSlide(local);
        XElement? data = X.Path(e, "graphic", "graphicData");
        string uri = X.A(data, "uri") ?? "";
        XElement? tbl = X.Kid(data, "tbl");
        if (tbl is not null)
        {
            var reader = new TableReader(_deck, this, _paint, _part, _slide);
            return new TableShape(Common(e, box, inh), reader.Read(tbl, box.W));
        }
        if (uri.EndsWith("/chart", StringComparison.Ordinal) || X.Kid(data, "chart") is not null)
            return Unsupported(e, placement, UnsupportedKind.Chart, null, null, "A chart is not drawn.", local);
        if (uri.EndsWith("/diagram", StringComparison.Ordinal) || X.Kid(data, "relIds") is not null)
        {
            (string Part, XElement Tree)? drawing = _deck.DiagramDrawing(X.Kid(data, "relIds"), _part);
            if (drawing is null)
                return Unsupported(e, placement, UnsupportedKind.Diagram, null, null, "A SmartArt diagram without a stored drawing is not drawn.", local);
            // The stored drawing's shapes are placed relative to the diagram's frame.
            var reader = new ShapeReader(_deck, drawing.Value.Part, _slide, _origin, _layout, _master,
                _deck.Scope(drawing.Value.Part, _paint), _countShape);
            List<SlideShape> children = reader.ReadTree(drawing.Value.Tree, skipPlaceholders: false,
                placement.Child(local with { Rot = local.Rot }, 0, 0, local.W, local.H), groupFill);
            return new GroupShape(Common(e, box, inh), children);
        }
        XElement? ole = X.Kid(data, "oleObj");
        if (ole is not null)
        {
            _deck.NoteEmbeddedObject();
            SlideImage? preview = null;
            foreach (XElement d in ole.Descendants())
            {
                if (d.Name.LocalName != "blip") continue;
                preview = Paint.BlipImage(d, _paint);
                break;
            }
            return Unsupported(e, placement, UnsupportedKind.EmbeddedObject, preview, X.A(ole, "progId"),
                "An embedded object is not opened; its stored preview picture is kept.", local);
        }
        if (uri.Contains("/model3d", StringComparison.OrdinalIgnoreCase))
            return Unsupported(e, placement, UnsupportedKind.Model3D, null, null, "A 3-D model is not drawn.", local);
        if (uri.Contains("/control", StringComparison.OrdinalIgnoreCase))
            return Unsupported(e, placement, UnsupportedKind.Control, null, null, "A control is not drawn.", local);
        _ = groupFill;
        return Unsupported(e, placement, UnsupportedKind.Unknown, null, uri.Length > 0 ? uri : null, "A graphic frame of an unknown kind is not drawn.", local);
    }

    private UnsupportedShape Unsupported(XElement e, Placement placement, UnsupportedKind kind, SlideImage? preview,
        string? description, string message, Placed? local = null)
    {
        Placed box = placement.ToSlide(local ?? Box(new List<XElement?> { X.Kid(e, "spPr"), X.Kid(e, "xfrm") is XElement x ? new XElement("w", x) : null }));
        _ctx.Warn(SlidesWarningCode.ContentNotDrawn, message, _slide, _part,
            kind == UnsupportedKind.Model3D ? SlidesWarningFeatures.ThreeD : SlidesWarningFeatures.UnsupportedShape);
        return new UnsupportedShape(Common(e, box, new Inherit()), kind, preview, description);
    }
}

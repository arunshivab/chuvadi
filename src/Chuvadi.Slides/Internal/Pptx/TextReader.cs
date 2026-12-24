using System;
using System.Collections.Generic;
using System.Xml.Linq;

namespace Chuvadi.Slides.Internal.Pptx;

/// <summary>
/// The inheritance sources of one text body, highest priority first: the list styles (the shape's own a:lstStyle, then
/// the layout placeholder's, the master placeholder's, the master's text style for the placeholder's kind, and the
/// presentation's default text style), the body properties (shape, layout placeholder, master placeholder), and the
/// shape style's font reference (p:style/a:fontRef), which sits below the list styles of the shape and above the
/// master's and presentation's defaults.
/// </summary>
internal sealed class TextSources
{
    public List<XElement?> ListStyles { get; } = new();
    public List<XElement?> BodyProperties { get; } = new();
    /// <summary>The index in <see cref="ListStyles"/> from which the style's font reference outranks the list style.</summary>
    public int StyleFontRank { get; set; } = int.MaxValue;
    public SlideColor? StyleFontColor { get; set; }
    public string? StyleFontFace { get; set; }
}

/// <summary>Reads a:txBody (and p:txBody, a:tc/a:txBody, dsp:txBody) into a <see cref="TextBody"/>.</summary>
internal sealed class TextReader
{
    private readonly PaintScope _paint;
    private readonly ReadContext _ctx;
    private readonly Func<XElement?, SlideHyperlink?> _link;

    /// <summary>An unknown keyword: the default is used and reported (D-505).</summary>
    private T Unknown<T>(string value, string what, T used)
    {
        _ctx.UnknownValue(value, what, used!.ToString()!, _paint.SlideIndex, _paint.Part);
        return used;
    }

    public TextReader(PaintScope paint, Func<XElement?, SlideHyperlink?> link)
    {
        _paint = paint;
        _ctx = paint.Ctx;
        _link = link;
    }

    public TextBody Read(XElement? txBody, TextSources src, TextBodyProperties? defaults = null)
    {
        var bodyChain = new List<XElement?> { X.Kid(txBody, "bodyPr") };
        bodyChain.AddRange(src.BodyProperties);
        TextBodyProperties props = Body(bodyChain, defaults ?? DefaultBody);
        if (props.Warp is TextWarp warp && warp.PresetName != "textNoShape")
            _ctx.Warn(SlidesWarningCode.ContentNotDrawn, "The text has the warp '" + warp.PresetName
                + "'; it is reported in TextBodyProperties.Warp, and the text is laid out flat.", _paint.SlideIndex, _paint.Part);

        var sources = new List<XElement?> { X.Kid(txBody, "lstStyle") };
        sources.AddRange(src.ListStyles);

        var paragraphs = new List<TextParagraph>();
        var numbering = new AutoNumberCounter();
        foreach (XElement p in X.KidsNamed(txBody, "p"))
        {
            _ctx.ThrowIfCancelled();
            TextParagraph para = Paragraph(p, sources, src, numbering);
            paragraphs.Add(para);
        }
        return new TextBody(props, paragraphs);
    }

    public static readonly TextBodyProperties DefaultBody = new(new EmuInsets(91440, 45720, 91440, 45720), TextAnchor.Top,
        false, true, TextDirection.Horizontal, 0, 1, 0, TextAutoFit.None, 1, 0, false);

    private TextBodyProperties Body(List<XElement?> chain, TextBodyProperties d)
    {
        string? S(string n) { foreach (XElement? e in chain) if (X.A(e, n) is string v) return v; return null; }
        long L(string n, long dv) { foreach (XElement? e in chain) if (X.Emu(e, n) is long v) return _ctx.InRange(v, 0, X.MaxCoordinate, "A text inset (" + n + ")", _paint.SlideIndex, _paint.Part); return dv; }

        TextAutoFit fit = d.AutoFit;
        double scale = d.FontScale, reduce = d.LineSpacingReduction;
        foreach (XElement? e in chain)
        {
            if (e is null) continue;
            if (X.Kid(e, "noAutofit") is not null) { fit = TextAutoFit.None; break; }
            if (X.Kid(e, "spAutoFit") is not null) { fit = TextAutoFit.ResizeShape; break; }
            if (X.Kid(e, "normAutofit") is XElement n)
            {
                fit = TextAutoFit.ShrinkText;
                scale = (X.Pct(n, "fontScale") ?? 100000) / 100000.0;
                reduce = (X.Pct(n, "lnSpcReduction") ?? 0) / 100000.0;
                break;
            }
        }
        TextAnchor anchor = S("anchor") switch
        {
            "ctr" => TextAnchor.Middle,
            "b" => TextAnchor.Bottom,
            "just" => TextAnchor.Justified,
            "dist" => TextAnchor.Distributed,
            "t" => TextAnchor.Top,
            null => d.Anchor,
            string other => Unknown(other, "A text anchor (anchor)", d.Anchor),
        };
        TextDirection dir = S("vert") switch
        {
            "vert" => TextDirection.Vertical,
            "vert270" => TextDirection.Vertical270,
            "wordArtVert" => TextDirection.WordArtVertical,
            "eaVert" => TextDirection.EastAsianVertical,
            "mongolianVert" => TextDirection.MongolianVertical,
            "wordArtVertRtl" => TextDirection.WordArtVerticalRtl,
            "horz" => TextDirection.Horizontal,
            null => d.Direction,
            string other => Unknown(other, "A text direction (vert)", d.Direction),
        };
        string? wrap = S("wrap");
        double rot = 0;
        foreach (XElement? e in chain) if (X.Angle(e, "rot") is double r) { rot = r; break; }
        int cols = 1;
        foreach (XElement? e in chain) if (X.Int(e, "numCol") is int c) { cols = (int)_ctx.InRange(c, 1, 16, "The column count (numCol)", _paint.SlideIndex, _paint.Part); break; }
        bool? anchorCtr = null, rtlCol = null;
        foreach (XElement? e in chain) if (X.Bool(e, "anchorCtr") is bool b) { anchorCtr = b; break; }
        foreach (XElement? e in chain) if (X.Bool(e, "rtlCol") is bool b) { rtlCol = b; break; }
        // a:prstTxWarp (ECMA-376 Part 1 §20.1.9.19), from the nearest bodyPr that has one, as stored.
        TextWarp? warp = d.Warp;
        foreach (XElement? e in chain)
            if (X.Kid(e, "prstTxWarp") is XElement w)
            {
                warp = X.A(w, "prst") is string prst
                    ? new TextWarp(prst, Geometry.GeometryBuilder.StoredAdjust(Geometry.GeometryBuilder.ReadGuides(X.Kid(w, "avLst"))))
                    : null;
                break;
            }
        // 1.2.0 (N5): body properties carried as stored, first level of the chain that states each.
        string? BodyAttr(string name)
        {
            foreach (XElement? e in chain) if (X.A(e, name) is string v) return v;
            return null;
        }
        bool? BodyBool(string name) => BodyAttr(name) switch { "1" or "true" => true, "0" or "false" => false, _ => null };
        foreach (XElement? e in chain)
        {
            if (e is null) continue;
            if (X.Kid(e, "scene3d") is not null || X.Kid(e, "sp3d") is not null)
                _ctx.WarnOnce(SlidesWarningFeatures.ThreeD, SlidesWarningCode.ContentNotDrawn,
                    "3-D text (a scene or extrusion on the text body) is not drawn.", _paint.SlideIndex, _paint.Part);
        }
        return new TextBodyProperties(
            new EmuInsets(L("lIns", d.Insets.Left), L("tIns", d.Insets.Top), L("rIns", d.Insets.Right), L("bIns", d.Insets.Bottom)),
            anchor, anchorCtr ?? d.AnchorCenter, wrap is null ? d.Wrap : wrap != "none", dir, rot, cols, L("spcCol", 0), fit,
            scale, reduce, rtlCol ?? false)
        {
            Warp = warp,
            Upright = BodyBool("upright"),
            VerticalOverflow = BodyAttr("vertOverflow"),
            HorizontalOverflow = BodyAttr("horzOverflow"),
            SpaceFirstLastParagraph = BodyBool("spcFirstLastPara"),
        };
    }

    /// <summary>The paragraph-property elements for a level: the paragraph's own pPr, then lvlNpPr and defPPr of each
    /// list style. The index of each list style's first element is returned in <paramref name="ranks"/>.</summary>
    private static List<XElement?> LevelChain(XElement? pPr, List<XElement?> lists, int level, List<int> ranks)
    {
        var chain = new List<XElement?> { pPr };
        ranks.Add(0);
        string lvl = "lvl" + (level + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "pPr";
        foreach (XElement? list in lists)
        {
            ranks.Add(chain.Count);
            chain.Add(X.Kid(list, lvl));
            chain.Add(X.Kid(list, "defPPr"));
        }
        return chain;
    }

    private TextParagraph Paragraph(XElement p, List<XElement?> lists, TextSources src, AutoNumberCounter numbering)
    {
        XElement? pPr = X.Kid(p, "pPr");
        int level = (int)_ctx.InRange(X.Int(pPr, "lvl") ?? 0, 0, 8, "A paragraph level (lvl)", _paint.SlideIndex, _paint.Part);
        var ranks = new List<int>();
        List<XElement?> chain = LevelChain(pPr, lists, level, ranks);
        // ranks[0] is the paragraph's own pPr, ranks[1] the body's lstStyle, ranks[k + 2] src.ListStyles[k].
        int fontRank = src.StyleFontRank == int.MaxValue ? int.MaxValue - 1
            : src.StyleFontRank + 2 < ranks.Count ? ranks[src.StyleFontRank + 2] : chain.Count;

        string? S(string n) { foreach (XElement? e in chain) if (X.A(e, n) is string v) return v; return null; }
        long L(string n) { foreach (XElement? e in chain) if (X.Emu(e, n) is long v) return v; return 0; }
        XElement? Child(string n) { foreach (XElement? e in chain) if (X.Kid(e, n) is XElement c) return c; return null; }

        TextAlignment align = S("algn") switch
        {
            "ctr" => TextAlignment.Center,
            "r" => TextAlignment.Right,
            "just" => TextAlignment.Justify,
            "dist" => TextAlignment.Distributed,
            "justLow" => TextAlignment.JustifyLow,
            "thaiDist" => TextAlignment.ThaiDistributed,
            null or "l" => TextAlignment.Left,
            string other => Unknown(other, "A paragraph alignment (algn)", TextAlignment.Left),
        };
        bool rtl = S("rtl") is "1" or "true";
        TextSpacing line = Spacing(Child("lnSpc"), TextSpacing.Pct(100));
        TextSpacing before = Spacing(Child("spcBef"), TextSpacing.Pt(0));
        TextSpacing after = Spacing(Child("spcAft"), TextSpacing.Pt(0));

        var tabs = new List<TabStop>();
        XElement? tabLst = Child("tabLst");
        foreach (XElement t in X.KidsNamed(tabLst, "tab"))
            tabs.Add(new TabStop(X.Emu(t, "pos") ?? 0, X.A(t, "algn") ?? "l"));

        // Run property chain: the run's own rPr first, then each level element's defRPr.
        List<XElement?> RunChain(XElement? rPr)
        {
            var rc = new List<XElement?>(chain.Count + 1) { rPr };
            foreach (XElement? e in chain) rc.Add(X.Kid(e, "defRPr"));
            return rc;
        }

        var runs = new List<TextRun>();
        foreach (XElement r in X.Kids(p))
        {
            switch (r.Name.LocalName)
            {
                case "r":
                {
                    XElement? rPr = X.Kid(r, "rPr");
                    string text = X.Kid(r, "t")?.Value ?? "";
                    _ctx.CountText(text.Length, _paint.Part);
                    runs.Add(new TextRun(TextRunKind.Text, text, Font(RunChain(rPr), src, fontRank + 1), _link(X.Kid(rPr, "hlinkClick")), null)
                        { HoverHyperlink = _link(X.Kid(rPr, "hlinkMouseOver")) });
                    break;
                }
                case "br":
                {
                    XElement? rPr = X.Kid(r, "rPr");
                    runs.Add(new TextRun(TextRunKind.LineBreak, "\v", Font(RunChain(rPr), src, fontRank + 1), null, null));
                    break;
                }
                case "fld":
                {
                    XElement? rPr = X.Kid(r, "rPr");
                    string text = X.Kid(r, "t")?.Value ?? "";
                    _ctx.CountText(text.Length, _paint.Part);
                    runs.Add(new TextRun(TextRunKind.Field, text, Font(RunChain(rPr), src, fontRank + 1), _link(X.Kid(rPr, "hlinkClick")), X.A(r, "type"))
                        { HoverHyperlink = _link(X.Kid(rPr, "hlinkMouseOver")) });
                    break;
                }
                case "pPr" or "endParaRPr" or "extLst":
                    break;
                default:
                    // rev3 (audit F-5): an element a paragraph does not define here (an equation without a fallback,
                    // a14:m, or anything else) is skipped, and said so. Its text, if any, is not in the run list.
                    _ctx.WarnOnce(SlidesWarningFeatures.UnknownContent, SlidesWarningCode.ContentNotDrawn,
                        r.Name.LocalName == "m"
                            ? "An equation is not in the model; it is left out of the paragraph's text."
                            : $"An element this reader does not know inside a paragraph ({r.Name.LocalName}) was skipped.",
                        _paint.SlideIndex, _paint.Part, "p:" + r.Name.LocalName);
                    break;
            }
        }
        TextFont endFont = Font(RunChain(X.Kid(p, "endParaRPr")), src, fontRank + 1);

        TextBullet bullet = Bullet(chain, runs.Count > 0 ? runs[0].Font : endFont);
        bool hasText = false;
        foreach (TextRun run in runs) if (run.Text.Length > 0) { hasText = true; break; }
        bullet = numbering.Next(bullet, level, hasText);

        long marL = L("marL"), marR = L("marR"), indent = L("indent");
        return new TextParagraph(level, align, rtl, marL, marR, indent, line, before, after, bullet, tabs, runs, endFont) { FontAlignment = S("fontAlgn") };
    }

    private static TextSpacing Spacing(XElement? e, TextSpacing d)
    {
        if (e is null) return d;
        if (X.Kid(e, "spcPct") is XElement p) return TextSpacing.Pct((X.Pct(p, "val") ?? 100000) / 1000.0);
        if (X.Kid(e, "spcPts") is XElement t) return TextSpacing.Pt((X.Long(t, "val") ?? 0) / 100.0);
        return d;
    }

    private TextBullet Bullet(List<XElement?> chain, TextFont firstFont)
    {
        XElement? kind = null;
        foreach (XElement? e in chain)
        {
            foreach (XElement c in X.Kids(e))
            {
                if (c.Name.LocalName is "buNone" or "buChar" or "buAutoNum" or "buBlip") { kind = c; break; }
            }
            if (kind is not null) break;
        }
        if (kind is null || kind.Name.LocalName == "buNone") return TextBullet.None;

        string? face = null;
        SlideColor? color = null;
        double? pct = null, pts = null;
        bool faceDone = false, colorDone = false, sizeDone = false;
        foreach (XElement? e in chain)
        {
            if (e is null) continue;
            if (!faceDone)
            {
                if (X.Kid(e, "buFontTx") is not null) { face = firstFont.Latin; faceDone = true; }
                else if (X.Kid(e, "buFont") is XElement bf) { face = _paint.Theme.Font(X.A(bf, "typeface")); faceDone = true; }
            }
            if (!colorDone)
            {
                if (X.Kid(e, "buClrTx") is not null) { colorDone = true; }
                else if (X.Kid(e, "buClr") is XElement bc) { color = Paint.ColorIn(bc, _paint); colorDone = true; }
            }
            if (!sizeDone)
            {
                if (X.Kid(e, "buSzTx") is not null) { sizeDone = true; }
                else if (X.Kid(e, "buSzPct") is XElement sp) { pct = (X.Pct(sp, "val") ?? 100000) / 1000.0; sizeDone = true; }
                else if (X.Kid(e, "buSzPts") is XElement st) { pts = (X.Long(st, "val") ?? 0) / 100.0; sizeDone = true; }
            }
        }
        if (!faceDone) face = firstFont.Latin;
        if (color is null && firstFont.Fill is SolidFill sf) color = sf.Color;

        switch (kind.Name.LocalName)
        {
            case "buChar":
                return new TextBullet(BulletKind.Character, X.A(kind, "char") ?? "•", face, color, pct, pts, null, null, 1);
            case "buAutoNum":
            {
                int start = (int)_ctx.InRange(X.Int(kind, "startAt") ?? 1, 1, 32767, "A numbering start (startAt)", _paint.SlideIndex, _paint.Part);
                string scheme = X.A(kind, "type") ?? "arabicPeriod";
                return new TextBullet(BulletKind.AutoNumber, Numbering.Label(scheme, start), face, color, pct, pts, null, scheme, start);
            }
            default:
            {
                SlideImage? img = Paint.BlipImage(X.Kid(kind, "blip"), _paint);
                if (Paint.Adjustments(X.Kid(kind, "blip"), _paint).Count > 0)
                    _ctx.WarnOnce(SlidesWarningFeatures.PictureAdjustment, SlidesWarningCode.ContentNotDrawn,
                        "A picture bullet's adjustments are not in the model; the stored picture is used.", _paint.SlideIndex, _paint.Part, "bullet");
                return new TextBullet(BulletKind.Picture, "", face, color, pct, pts, img, null, 1);
            }
        }
    }

    /// <summary>Resolves a run's formatting from its chain (own rPr first). <paramref name="styleRank"/> is the chain
    /// index from which the shape style's font reference outranks what follows.</summary>
    private TextFont Font(List<XElement?> chain, TextSources src, int styleRank)
    {
        string? S(string n) { foreach (XElement? e in chain) if (X.A(e, n) is string v) return v; return null; }
        string? Face(string child)
        {
            for (int i = 0; i < chain.Count; i++)
            {
                if (child == "latin" && i == styleRank && src.StyleFontFace is not null) return src.StyleFontFace;
                if (X.Kid(chain[i], child) is XElement f && X.A(f, "typeface") is string tf && tf.Length > 0) return _paint.Theme.Font(tf);
            }
            return child == "latin" ? src.StyleFontFace : null;
        }

        SlideFill? fill = null;
        for (int i = 0; i < chain.Count && fill is null; i++)
        {
            if (i == styleRank && src.StyleFontColor is not null) { fill = new SolidFill(src.StyleFontColor); break; }
            fill = Paint.FillIn(chain[i], _paint);
        }
        if (fill is null && src.StyleFontColor is not null) fill = new SolidFill(src.StyleFontColor);
        fill ??= Paint.ColorIn(new XElement("x", new XElement("schemeClr", new XAttribute("val", "tx1"))), _paint) is SlideColor tx
            ? new SolidFill(tx) : new SolidFill(SlideColor.FromRgb(0, 0, 0, null));

        SlideColor? highlight = null;
        foreach (XElement? e in chain) if (X.Kid(e, "highlight") is XElement h) { highlight = Paint.ColorIn(h, _paint); break; }

        double size = 18;
        foreach (XElement? e in chain) if (X.Long(e, "sz") is long sz) { size = _ctx.InRange(sz, 100, 400000, "A font size (sz)", _paint.SlideIndex, _paint.Part) / 100.0; break; }
        double baseline = 0;
        foreach (XElement? e in chain) if (X.Pct(e, "baseline") is int bl) { baseline = bl / 1000.0; break; }
        double spacing = 0;
        foreach (XElement? e in chain) if (X.Long(e, "spc") is long sp) { spacing = sp / 100.0; break; }

        // D-505: the letters' outline (a:ln), the run's shadow, and what the model does not carry, reported.
        var outlineChain = new List<XElement?>();
        foreach (XElement? e in chain) if (X.Kid(e, "ln") is XElement ln) outlineChain.Add(ln);
        LineStyle? outline = outlineChain.Count > 0 ? Paint.Line(outlineChain, _paint) : null;
        bool shadow = false;
        foreach (XElement? e in chain)
        {
            if (X.Kid(e, "effectLst") is XElement fx)
            {
                shadow = X.Kid(fx, "outerShdw") is not null || X.Kid(fx, "prstShdw") is not null;
                if (fx.HasElements)
                    _ctx.WarnOnce(SlidesWarningFeatures.TextEffect, SlidesWarningCode.ContentNotDrawn,
                        "Text effects (shadow details, glow, reflection) are not in the model; a shadow is only flagged on the run.", _paint.SlideIndex, _paint.Part);
                break;
            }
            if (X.Kid(e, "effectDag") is not null)
            {
                _ctx.WarnOnce(SlidesWarningFeatures.TextEffect, SlidesWarningCode.ContentNotDrawn,
                    "Text effects (an effect container) are not in the model.", _paint.SlideIndex, _paint.Part);
                break;
            }
        }
        // 1.2.0 (N5): the underline's own line and fill (ECMA-376 §21.1.2.3.12 to §21.1.2.3.15: uLnTx/uFillTx mean
        // "follow the text", null here) and the run's right-to-left override (§21.1.2.2.8), first level that states each.
        LineStyle? uLine = null;
        foreach (XElement? e in chain)
        {
            if (X.Kid(e, "uLnTx") is not null) break;
            if (X.Kid(e, "uLn") is XElement ul) { uLine = Paint.Line(new XElement?[] { ul }, _paint); break; }
        }
        SlideFill? uFill = null;
        foreach (XElement? e in chain)
        {
            if (X.Kid(e, "uFillTx") is not null) break;
            if (X.Kid(e, "uFill") is XElement uf) { uFill = Paint.FillIn(uf, _paint); break; }
        }
        bool? runRtl = null;
        foreach (XElement? e in chain)
            if (X.Kid(e, "rtl") is XElement r) { runRtl = X.A(r, "val") is not ("0" or "false"); break; }

        return new TextFont(
            Face("latin") ?? _paint.Theme.MinorLatin,
            Face("ea"),
            Face("cs"),
            Face("sym"),
            size,
            S("b") is "1" or "true",
            S("i") is "1" or "true",
            S("u") ?? "none",
            S("strike") switch { "sngStrike" => TextStrike.Single, "dblStrike" => TextStrike.Double, _ => TextStrike.None },
            baseline,
            S("cap") switch { "small" => TextCaps.Small, "all" => TextCaps.All, _ => TextCaps.None },
            spacing,
            fill,
            highlight,
            S("lang"))
        {
            Outline = outline,
            Shadow = shadow,
            UnderlineLine = uLine,
            UnderlineFill = uFill,
            RightToLeft = runRtl,
        };
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace Chuvadi.Slides.Internal.Pptx;

/// <summary>
/// What colours and pictures resolve against while one part is read: the theme, the colour map in force (master
/// clrMap with any layout or slide override), the placeholder colour of a style reference (phClr), the fill of the
/// enclosing group (grpFill), and how a picture relationship becomes a <see cref="SlideImage"/>.
/// </summary>
internal sealed class PaintScope
{
    public required Theme Theme { get; init; }
    public required IReadOnlyDictionary<string, string> ColorMap { get; init; }
    public required Func<string?, bool, SlideImage?> Image { get; init; }
    public required ReadContext Ctx { get; init; }
    public required string Part { get; init; }
    public int? SlideIndex { get; init; }
    public SlideColor? PlaceholderColor { get; init; }
    public SlideFill? GroupFill { get; init; }

    public PaintScope With(SlideColor? ph = null, SlideFill? group = null) => new()
    {
        Theme = Theme,
        ColorMap = ColorMap,
        Image = Image,
        Ctx = Ctx,
        Part = Part,
        SlideIndex = SlideIndex,
        PlaceholderColor = ph ?? PlaceholderColor,
        GroupFill = group ?? GroupFill,
    };

    /// <summary>The default colour map (ECMA-376 §19.3.1.6 as written by every master): bg1→lt1, tx1→dk1, bg2→lt2, tx2→dk2.</summary>
    public static readonly IReadOnlyDictionary<string, string> DefaultColorMap = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["bg1"] = "lt1", ["tx1"] = "dk1", ["bg2"] = "lt2", ["tx2"] = "dk2",
        ["accent1"] = "accent1", ["accent2"] = "accent2", ["accent3"] = "accent3", ["accent4"] = "accent4",
        ["accent5"] = "accent5", ["accent6"] = "accent6", ["hlink"] = "hlink", ["folHlink"] = "folHlink",
    };

    /// <summary>A colour map from a p:clrMap or p:overrideClrMapping element, over <paramref name="basis"/>.</summary>
    public static IReadOnlyDictionary<string, string> ReadColorMap(XElement? map, IReadOnlyDictionary<string, string> basis)
    {
        if (map is null) return basis;
        var d = new Dictionary<string, string>(basis, StringComparer.Ordinal);
        foreach (XAttribute a in map.Attributes())
            if (a.Name.NamespaceName.Length == 0) d[a.Name.LocalName] = a.Value;
        return d;
    }
}

internal static class Paint
{
    private static readonly HashSet<string> ColorNames = new(StringComparer.Ordinal)
    {
        "srgbClr", "schemeClr", "sysClr", "prstClr", "hslClr", "scrgbClr",
    };

    /// <summary>The first colour child of <paramref name="parent"/>, resolved; null when there is none.</summary>
    public static SlideColor? ColorIn(XElement? parent, PaintScope s)
    {
        foreach (XElement c in X.Kids(parent))
            if (ColorNames.Contains(c.Name.LocalName)) return Color(c, s, 0);
        return null;
    }

    /// <summary>A colour element (one of the six DrawingML colour models), with its transforms applied.</summary>
    public static SlideColor? Color(XElement e, PaintScope s, int depth)
    {
        ColorMath m;
        ColorSource src;
        string? scheme = null;
        string? stored = X.A(e, "val");
        var transforms = new List<ColorTransform>();
        switch (e.Name.LocalName)
        {
            case "srgbClr":
                if (!TryHex(stored, out m)) return null;
                src = ColorSource.Rgb;
                break;
            case "sysClr":
                if (!TryHex(X.A(e, "lastClr"), out m)) m = new ColorMath(0, 0, 0);
                src = ColorSource.System;
                break;
            case "prstClr":
                if (stored is null || !PresetColors.TryGet(stored, out int rgb)) return null;
                m = new ColorMath(((rgb >> 16) & 255) / 255.0, ((rgb >> 8) & 255) / 255.0, (rgb & 255) / 255.0);
                src = ColorSource.Preset;
                break;
            case "hslClr":
            {
                double h = (X.Long(e, "hue") ?? 0) / 60000.0;
                double sat = (X.Pct(e, "sat") ?? 0) / 100000.0;
                double lum = (X.Pct(e, "lum") ?? 0) / 100000.0;
                ColorMath.HslToRgb(((h % 360) + 360) % 360, Math.Clamp(sat, 0, 1), Math.Clamp(lum, 0, 1), out double r, out double g, out double b);
                m = new ColorMath(r, g, b);
                src = ColorSource.Hsl;
                stored = $"{X.A(e, "hue")},{X.A(e, "sat")},{X.A(e, "lum")}";
                break;
            }
            case "scrgbClr":
            {
                double r = (X.Pct(e, "r") ?? 0) / 100000.0, g = (X.Pct(e, "g") ?? 0) / 100000.0, b = (X.Pct(e, "b") ?? 0) / 100000.0;
                m = new ColorMath(ColorMath.ToSrgb(r), ColorMath.ToSrgb(g), ColorMath.ToSrgb(b));
                src = ColorSource.ScRgb;
                stored = $"{X.A(e, "r")},{X.A(e, "g")},{X.A(e, "b")}";
                break;
            }
            case "schemeClr":
            {
                // phClr stands for the colour of the style reference; report that colour's own scheme name.
                scheme = stored == "phClr" && s.PlaceholderColor is SlideColor phc ? phc.SchemeName ?? stored : stored;
                src = ColorSource.Scheme;
                SlideColor? basis = Scheme(stored, s, depth);
                if (basis is null)
                {
                    s.Ctx.Warn(SlidesWarningCode.UnresolvedReference, $"The theme colour '{stored}' is not defined; black is used.", s.SlideIndex, s.Part);
                    m = new ColorMath(0, 0, 0);
                }
                else
                {
                    m = new ColorMath(basis.R / 255.0, basis.G / 255.0, basis.B / 255.0, basis.A / 255.0);
                }
                break;
            }
            default:
                return null;
        }
        foreach (XElement t in X.Kids(e))
        {
            int v = t.Name.LocalName is "hue" or "hueOff" ? (int)Math.Clamp(X.Long(t, "val") ?? 0, int.MinValue, int.MaxValue) : X.Pct(t, "val") ?? 0;
            transforms.Add(new ColorTransform(t.Name.LocalName, v));
            m.Apply(t.Name.LocalName, v);
        }
        return m.ToSlideColor(src, scheme, stored, transforms.Count == 0 ? SlideColor.NoTransforms : transforms);
    }

    private static SlideColor? Scheme(string? name, PaintScope s, int depth)
    {
        if (name is null) return null;
        if (name == "phClr") return s.PlaceholderColor ?? Scheme("tx1", s, depth);
        string key = s.ColorMap.TryGetValue(name, out string? mapped) ? mapped : name;
        if (!s.Theme.Colors.TryGetValue(key, out XElement? el)) return null;
        if (depth > 4 || el.Name.LocalName == "schemeClr") return null;   // a theme colour must be a value, not a reference
        return Color(el, s, depth + 1);
    }

    public static bool TryHex(string? hex, out ColorMath m)
    {
        m = default;
        if (hex is null || hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)) return false;
        m = new ColorMath(((v >> 16) & 255) / 255.0, ((v >> 8) & 255) / 255.0, (v & 255) / 255.0);
        return true;
    }

    private static readonly HashSet<string> FillNames = new(StringComparer.Ordinal)
    {
        "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill",
    };

    /// <summary>The fill child of <paramref name="parent"/> (an spPr, bgPr, tcPr, rPr...), or null when none is stored.</summary>
    public static SlideFill? FillIn(XElement? parent, PaintScope s)
    {
        foreach (XElement c in X.Kids(parent))
            if (FillNames.Contains(c.Name.LocalName)) return Fill(c, s);
        return null;
    }

    public static SlideFill? Fill(XElement e, PaintScope s)
    {
        switch (e.Name.LocalName)
        {
            case "noFill":
                return NoFill.Instance;
            case "solidFill":
            {
                SlideColor? c = ColorIn(e, s);
                return c is null ? NoFill.Instance : new SolidFill(c);
            }
            case "grpFill":
                return s.GroupFill ?? NoFill.Instance;
            case "gradFill":
                return Gradient(e, s);
            case "pattFill":
            {
                SlideColor fg = ColorIn(X.Kid(e, "fgClr"), s) ?? SlideColor.FromRgb(0, 0, 0, null);
                SlideColor bg = ColorIn(X.Kid(e, "bgClr"), s) ?? SlideColor.FromRgb(255, 255, 255, null);
                return new PatternFill(X.A(e, "prst") ?? "pct5", fg, bg);
            }
            case "blipFill":
                return Picture(e, s);
            default:
                return null;
        }
    }

    private static SlideFill Gradient(XElement e, PaintScope s)
    {
        var stops = new List<GradientStop>();
        foreach (XElement gs in X.KidsNamed(X.Kid(e, "gsLst"), "gs"))
        {
            SlideColor? c = ColorIn(gs, s);
            if (c is null) continue;
            stops.Add(new GradientStop(s.Ctx.InRange((X.Pct(gs, "pos") ?? 0) / 100000.0, 0, 1, "A gradient stop position (pos)", s.SlideIndex, s.Part), c));
        }
        stops.Sort((a, b) => a.Position.CompareTo(b.Position));
        bool rotate = X.Bool(e, "rotWithShape") ?? true;
        XElement? lin = X.Kid(e, "lin");
        XElement? path = X.Kid(e, "path");
        if (path is not null)
        {
            XElement? r = X.Kid(path, "fillToRect");
            GradientKind kind = X.A(path, "path") switch { "circle" => GradientKind.Circle, "rect" => GradientKind.Rectangle, _ => GradientKind.Shape };
            return new GradientFill(stops, kind, 0, false, Frac(r, "l"), Frac(r, "t"), Frac(r, "r"), Frac(r, "b"), rotate);
        }
        double angle = X.Angle(lin, "ang") ?? 0;
        return new GradientFill(stops, GradientKind.Linear, angle, X.Bool(lin, "scaled") ?? false, 0, 0, 0, 0, rotate);
    }

    private static double Frac(XElement? e, string n) => (X.Pct(e, n) ?? 0) / 100000.0;

    private static SlideFill Picture(XElement e, PaintScope s)
    {
        XElement? blip = X.Kid(e, "blip");
        SlideImage? img = BlipImage(blip, s);
        // r3 (Checker P-1): a fill that names a picture the package does not have is kept without its image, and
        // reported, as a picture shape already is.
        string? rid = X.R(blip, "embed") ?? X.R(blip, "link");
        if (img is null && rid is not null)
            s.Ctx.WarnOnce(SlidesWarningFeatures.UnknownContent, SlidesWarningCode.MissingPart,
                "A picture fill's image part is missing; the fill is kept without its image.", s.SlideIndex, s.Part, "blip:" + rid);
        // r4 (D-616, N-2): a picture fill that names no picture at all is reported too, as the .ppt reader does.
        else if (rid is null)
            s.Ctx.WarnOnce(SlidesWarningFeatures.UnknownContent, SlidesWarningCode.MissingPart,
                "A picture fill names no picture; the fill is kept without an image.", s.SlideIndex, s.Part, "blip:none");
        XElement? tile = X.Kid(e, "tile");
        PictureTile? info = tile is null ? null : new PictureTile(X.Emu(tile, "tx") ?? 0, X.Emu(tile, "ty") ?? 0,
            (X.Pct(tile, "sx") ?? 100000) / 100000.0, (X.Pct(tile, "sy") ?? 100000) / 100000.0, X.A(tile, "algn"), X.A(tile, "flip"));
        return new PictureFill(img, tile is not null, Crop(X.Kid(e, "srcRect")), info, Alpha(blip)) { Adjustments = Adjustments(blip, s) };
    }

    /// <summary>
    /// The adjustments of an a:blip (ECMA-376 Part 1 §20.1.8), as stored (D-505). a:alphaModFix is the picture's opacity
    /// and is carried there; extension lists hold save hints and Office's artistic effects, which are reported. An effect
    /// whose content is itself an effect tree or a fill (alphaMod, fillOverlay) is listed by name, its content reported.
    /// </summary>
    public static IReadOnlyList<PictureAdjustment> Adjustments(XElement? blip, PaintScope s)
    {
        if (blip is null || !blip.HasElements) return Array.Empty<PictureAdjustment>();
        var list = new List<PictureAdjustment>();
        foreach (XElement c in X.Kids(blip))
        {
            string name = c.Name.LocalName;
            if (name == "alphaModFix") continue;
            if (name == "extLst")
            {
                foreach (XElement ext in X.Kids(c))
                    if (X.Kids(ext).Any(k => k.Name.LocalName == "imgProps"))
                        s.Ctx.WarnOnce(SlidesWarningFeatures.PictureAdjustment, SlidesWarningCode.ContentNotDrawn,
                            "A picture's artistic effects or corrections (imgProps) are not in the model; the stored picture is shown.", s.SlideIndex, s.Part);
                continue;
            }
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (XAttribute a in c.Attributes())
                if (!a.IsNamespaceDeclaration) values[a.Name.LocalName] = a.Value;
            var colors = new List<SlideColor>();
            foreach (XElement k in X.Kids(c))
            {
                if (ColorNames.Contains(k.Name.LocalName))
                {
                    if (Color(k, s, 0) is SlideColor col) colors.Add(col);
                }
                else if (ColorIn(k, s) is SlideColor wrapped) colors.Add(wrapped);   // clrFrom, clrTo
            }
            if (name is "alphaMod" or "fillOverlay")
                s.Ctx.WarnOnce(SlidesWarningFeatures.PictureAdjustment, SlidesWarningCode.ContentNotDrawn,
                    "A picture's " + name + " effect is listed by name only; its content is not in the model.", s.SlideIndex, s.Part, name);
            list.Add(new PictureAdjustment(name, values, colors));
        }
        return list;
    }

    /// <summary>The picture a blip refers to (embedded or linked); null when missing.</summary>
    public static SlideImage? BlipImage(XElement? blip, PaintScope s)
    {
        if (blip is null) return null;
        string? embed = X.R(blip, "embed");
        if (embed is not null) return s.Image(embed, false);
        string? link = X.R(blip, "link");
        return link is null ? null : s.Image(link, true);
    }

    public static CropRect Crop(XElement? srcRect)
        => srcRect is null ? CropRect.None : new CropRect(Frac(srcRect, "l"), Frac(srcRect, "t"), Frac(srcRect, "r"), Frac(srcRect, "b"));

    /// <summary>The opacity of a blip in percent, from a:alphaModFix (the common case).</summary>
    public static int Alpha(XElement? blip)
    {
        XElement? a = X.Kid(blip, "alphaModFix");
        return a is null ? 100 : (int)ReadContext.StoredInRange((X.Pct(a, "amt") ?? 100000) / 1000, 0, 100, "A picture opacity (alphaModFix amt)");
    }

    /// <summary>
    /// A line from an inheritance chain of a:ln elements (highest priority first, then the theme line style of a style
    /// reference). Each attribute and each child kind is taken from the first element that has it.
    /// </summary>
    public static LineStyle Line(IReadOnlyList<XElement?> chain, PaintScope s, PaintScope? styleScope = null)
    {
        long? width = null;
        string? cap = null, cmpd = null;
        SlideFill? fill = null;
        string? dash = null;
        List<double>? custom = null;
        bool dashSet = false;
        LineJoin? join = null;
        double miter = 8;
        LineEnd? head = null, tail = null;
        bool headSet = false, tailSet = false;
        for (int i = 0; i < chain.Count; i++)
        {
            XElement? ln = chain[i];
            if (ln is null) continue;
            PaintScope ps = i == chain.Count - 1 && styleScope is not null ? styleScope : s;
            width ??= X.Emu(ln, "w");
            cap ??= X.A(ln, "cap");
            cmpd ??= X.A(ln, "cmpd");
            fill ??= FillIn(ln, ps);
            if (!dashSet)
            {
                XElement? pd = X.Kid(ln, "prstDash");
                XElement? cd = X.Kid(ln, "custDash");
                if (pd is not null)
                {
                    dash = X.A(pd, "val") ?? "solid";
                    dashSet = true;
                }
                else if (cd is not null)
                {
                    custom = new List<double>();
                    foreach (XElement ds in X.KidsNamed(cd, "ds"))
                    {
                        custom.Add((X.Pct(ds, "d") ?? 0) / 100000.0);
                        custom.Add((X.Pct(ds, "sp") ?? 0) / 100000.0);
                    }
                    dashSet = true;
                }
            }
            if (join is null)
            {
                if (X.Kid(ln, "round") is not null) join = LineJoin.Round;
                else if (X.Kid(ln, "bevel") is not null) join = LineJoin.Bevel;
                else if (X.Kid(ln, "miter") is XElement mi)
                {
                    join = LineJoin.Miter;
                    miter = (X.Pct(mi, "lim") ?? 800000) / 100000.0;
                }
            }
            if (!headSet && X.Kid(ln, "headEnd") is XElement he)
            {
                head = End(he);
                headSet = true;
            }
            if (!tailSet && X.Kid(ln, "tailEnd") is XElement te)
            {
                tail = End(te);
                tailSet = true;
            }
        }
        if (fill is null) return LineStyle.None;
        return new LineStyle(Math.Max(0, width ?? 9525), fill, custom is null ? dash ?? "solid" : null, custom,
            cap switch { "rnd" => LineCap.Round, "sq" => LineCap.Square, _ => LineCap.Flat },
            join ?? LineJoin.Round, miter, cmpd ?? "sng", head, tail);
    }

    private static LineEnd? End(XElement e)
    {
        string type = X.A(e, "type") ?? "none";
        return type == "none" ? null : new LineEnd(type, X.A(e, "w") ?? "med", X.A(e, "len") ?? "med");
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Internal.Odf;

/// <summary>Where an automatic style lives: content.xml (the body) or styles.xml (headers and footers).</summary>
internal enum OdfScope { Content, Styles }

/// <summary>One style:style or style:default-style, with its property groups as attribute dictionaries.</summary>
internal sealed class OdfStyle
{
    public required string Name { get; init; }
    public required string Family { get; init; }
    public string? Parent { get; init; }
    public string? DisplayName { get; init; }
    public bool Automatic { get; init; }
    public bool IsDefault { get; init; }
    public string? ListStyleName { get; init; }
    public string? MasterPageName { get; init; }
    public int? OutlineLevel { get; init; }
    public string? Next { get; init; }
    public OdfScope Scope { get; init; }
    public Dictionary<string, Dictionary<string, string>> Groups { get; } = new(StringComparer.Ordinal);
    public XElement? TabStops { get; set; }
    public XElement? Element { get; init; }

    /// <summary>The Docs style id this named style became; null for automatic styles.</summary>
    public string? DocsId { get; set; }

    public Dictionary<string, string>? Group(string group) => Groups.TryGetValue(group, out var g) ? g : null;
}

/// <summary>
/// The style sheet of an .odt: font faces, default styles, named styles (styles.xml office:styles), the automatic
/// styles of content.xml and of styles.xml (kept apart: the same name may mean different styles in the two),
/// list styles, the outline style, page layouts and master pages. Resolves inheritance (parent-style-name, then the
/// family's default style) per property group, with percentages of font size resolved against the parent.
/// </summary>
internal sealed class OdfStyleSheet
{
    public const string TextGroup = "text-properties", ParaGroup = "paragraph-properties", TableGroup = "table-properties",
        CellGroup = "table-cell-properties", RowGroup = "table-row-properties", ColumnGroup = "table-column-properties",
        GraphicGroup = "graphic-properties", SectionGroup = "section-properties";

    private readonly Dictionary<string, string> _fonts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OdfStyle> _defaults = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, string), OdfStyle> _named = new();
    private readonly Dictionary<(string, string), OdfStyle> _autoContent = new();
    private readonly Dictionary<(string, string), OdfStyle> _autoStyles = new();
    private readonly Dictionary<string, XElement> _listNamed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _listAutoContent = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _listAutoStyles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _pageLayouts = new(StringComparer.Ordinal);
    private readonly Dictionary<OdfStyle, Dictionary<string, Dictionary<string, string>>> _resolved = new(ReferenceEqualityComparer.Instance);

    public List<XElement> MasterPages { get; } = new();
    public XElement? OutlineStyle { get; private set; }
    public XElement? FootnoteConfig { get; private set; }
    public XElement? EndnoteConfig { get; private set; }
    public IEnumerable<OdfStyle> NamedStyles => _named.Values;
    public IReadOnlyDictionary<string, OdfStyle> Defaults => _defaults;

    public OdfStyleSheet(XElement? stylesRoot, XElement content)
    {
        // Font faces: from both parts (styles.xml first, content.xml may add).
        foreach (var root in new[] { stylesRoot, content })
        {
            if (root?.Element(OdfNs.Office + "font-face-decls") is not { } decls) continue;
            foreach (var ff in decls.Elements(OdfNs.Style + "font-face"))
            {
                var name = (string?)ff.Attribute(OdfNs.Style + "name");
                var family = (string?)ff.Attribute(OdfNs.Svg + "font-family") ?? name;
                if (name is null || family is null) continue;
                _fonts[name] = Unquote(family);
            }
        }
        if (stylesRoot is not null)
        {
            if (stylesRoot.Element(OdfNs.Office + "styles") is { } styles)
            {
                foreach (var e in styles.Elements())
                {
                    if (e.Name == OdfNs.Style + "style") Add(_named, Read(e, automatic: false, OdfScope.Styles));
                    else if (e.Name == OdfNs.Style + "default-style") { var s = Read(e, automatic: false, OdfScope.Styles, isDefault: true); _defaults[s.Family] = s; }
                    else if (e.Name == OdfNs.Text + "list-style") AddList(_listNamed, e);
                    else if (e.Name == OdfNs.Text + "outline-style") OutlineStyle = e;
                    else if (e.Name == OdfNs.Text + "notes-configuration")
                    {
                        if ((string?)e.Attribute(OdfNs.Text + "note-class") == "endnote") EndnoteConfig = e; else FootnoteConfig = e;
                    }
                }
            }
            if (stylesRoot.Element(OdfNs.Office + "automatic-styles") is { } autoStyles) ReadAutomatic(autoStyles, _autoStyles, _listAutoStyles, OdfScope.Styles);
            if (stylesRoot.Element(OdfNs.Office + "master-styles") is { } masters)
                foreach (var mp in masters.Elements(OdfNs.Style + "master-page")) MasterPages.Add(mp);
        }
        AddMissingParents();
        if (!ReferenceEquals(content, stylesRoot) && content.Element(OdfNs.Office + "automatic-styles") is { } autoContent)
            ReadAutomatic(autoContent, _autoContent, _listAutoContent, OdfScope.Content);
        else if (ReferenceEquals(content, stylesRoot))
        {
            // Flat XML: one office:automatic-styles serves body and headers alike.
            foreach (var kv in _autoStyles) _autoContent[kv.Key] = kv.Value;
            foreach (var kv in _listAutoStyles) _listAutoContent[kv.Key] = kv.Value;
        }
    }

    /// <summary>
    /// LibreOffice's own "Heading" and "Text body" styles, for a file whose styles name them as a parent without
    /// defining them (LibreOffice then uses its built-in ones; these are their properties in LibreOffice 7 and later).
    /// </summary>
    private void AddMissingParents()
    {
        bool Named(string n) => _named.ContainsKey(("paragraph", n));
        bool Referenced(string n)
        {
            foreach (var st in _named.Values) if (st.Family == "paragraph" && st.Parent == n) return true;
            return false;
        }
        if (!Named("Heading") && Referenced("Heading"))
        {
            var h = new OdfStyle { Name = "Heading", Family = "paragraph", Parent = "Standard", Next = "Text_20_body", Scope = OdfScope.Styles };
            h.Groups[ParaGroup] = new(StringComparer.Ordinal) { ["fo:margin-top"] = "0.423cm", ["fo:margin-bottom"] = "0.212cm", ["fo:keep-with-next"] = "always" };
            h.Groups[TextGroup] = new(StringComparer.Ordinal) { ["fo:font-family"] = "'Liberation Sans'", ["fo:font-size"] = "14pt" };
            _named[("paragraph", "Heading")] = h;
        }
        if (!Named("Text_20_body") && Referenced("Text_20_body"))
        {
            var b = new OdfStyle { Name = "Text_20_body", DisplayName = "Text body", Family = "paragraph", Parent = "Standard", Scope = OdfScope.Styles };
            b.Groups[ParaGroup] = new(StringComparer.Ordinal) { ["fo:margin-top"] = "0cm", ["fo:margin-bottom"] = "0.247cm", ["fo:line-height"] = "115%" };
            _named[("paragraph", "Text_20_body")] = b;
        }
    }

    private void ReadAutomatic(XElement auto, Dictionary<(string, string), OdfStyle> into, Dictionary<string, XElement> lists, OdfScope scope)
    {
        foreach (var e in auto.Elements())
        {
            if (e.Name == OdfNs.Style + "style") Add(into, Read(e, automatic: true, scope));
            else if (e.Name == OdfNs.Text + "list-style") AddList(lists, e);
            else if (e.Name == OdfNs.Style + "page-layout" && (string?)e.Attribute(OdfNs.Style + "name") is { } n) _pageLayouts.TryAdd(n, e);
        }
    }

    private static void Add(Dictionary<(string, string), OdfStyle> into, OdfStyle s) => into.TryAdd((s.Family, s.Name), s);

    private static void AddList(Dictionary<string, XElement> into, XElement e)
    {
        if ((string?)e.Attribute(OdfNs.Style + "name") is { } n) into.TryAdd(n, e);
    }

    private static OdfStyle Read(XElement e, bool automatic, OdfScope scope, bool isDefault = false)
    {
        var s = new OdfStyle
        {
            Name = (string?)e.Attribute(OdfNs.Style + "name") ?? "",
            Family = (string?)e.Attribute(OdfNs.Style + "family") ?? "",
            Parent = (string?)e.Attribute(OdfNs.Style + "parent-style-name"),
            DisplayName = (string?)e.Attribute(OdfNs.Style + "display-name"),
            Automatic = automatic,
            IsDefault = isDefault,
            ListStyleName = (string?)e.Attribute(OdfNs.Style + "list-style-name"),
            MasterPageName = (string?)e.Attribute(OdfNs.Style + "master-page-name"),
            OutlineLevel = OdfValues.Int((string?)e.Attribute(OdfNs.Style + "default-outline-level")),
            Next = (string?)e.Attribute(OdfNs.Style + "next-style-name"),
            Scope = scope,
            Element = e,
        };
        foreach (var g in e.Elements())
        {
            if (g.Name.Namespace != OdfNs.Style && g.Name.Namespace != OdfNs.LoExt) continue;
            var local = g.Name.LocalName;
            if (!local.EndsWith("-properties", StringComparison.Ordinal)) continue;
            if (!s.Groups.TryGetValue(local, out var dict)) s.Groups[local] = dict = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var a in g.Attributes())
                if (!a.IsNamespaceDeclaration) dict[OdfNs.Key(a.Name)] = a.Value;
            if (local == ParaGroup && g.Element(OdfNs.Style + "tab-stops") is { } tabs) s.TabStops = tabs;
        }
        return s;
    }

    public static string Unquote(string family)
    {
        var f = family.Trim();
        if (f.Length >= 2 && (f[0] == '\'' || f[0] == '"') && f[^1] == f[0]) f = f[1..^1];
        return f;
    }

    /// <summary>A font face's family name, or the name itself when it is not declared.</summary>
    public string Font(string faceName) => _fonts.TryGetValue(faceName, out var f) ? f : faceName;

    /// <summary>A style by family and name: the scope's automatic style first, then the named one.</summary>
    public OdfStyle? Get(string family, string? name, OdfScope scope)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var auto = scope == OdfScope.Content ? _autoContent : _autoStyles;
        if (auto.TryGetValue((family, name), out var a)) return a;
        return _named.TryGetValue((family, name), out var n) ? n : null;
    }

    public OdfStyle? Named(string family, string? name)
        => name is not null && _named.TryGetValue((family, name), out var n) ? n : null;

    public XElement? ListStyle(string? name, OdfScope scope)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var auto = scope == OdfScope.Content ? _listAutoContent : _listAutoStyles;
        if (auto.TryGetValue(name, out var a)) return a;
        return _listNamed.TryGetValue(name, out var n) ? n : null;
    }

    public XElement? PageLayout(string? name) => name is not null && _pageLayouts.TryGetValue(name, out var l) ? l : null;

    /// <summary>The style's parent: the named style it names, else the family's default style.</summary>
    public OdfStyle? ParentOf(OdfStyle s)
    {
        if (s.IsDefault) return null;
        if (s.Parent is { } p && _named.TryGetValue((s.Family, p), out var ps) && !ReferenceEquals(ps, s)) return ps;
        return _defaults.TryGetValue(s.Family, out var d) ? d : null;
    }

    /// <summary>The style's properties with everything it inherits, per group; font-size percentages made absolute.</summary>
    public Dictionary<string, Dictionary<string, string>> Resolve(OdfStyle s) => Resolve(s, 0);

    private Dictionary<string, Dictionary<string, string>> Resolve(OdfStyle s, int depth)
    {
        if (_resolved.TryGetValue(s, out var known)) return known;
        // A parent chain longer than the nesting limit (or a cycle) stops there: the rest is not inherited.
        Dictionary<string, Dictionary<string, string>> baseProps;
        var parent = depth < 64 ? ParentOf(s) : null;
        _resolved[s] = new(StringComparer.Ordinal); // a cycle back here sees an empty parent
        baseProps = parent is null ? new(StringComparer.Ordinal) : Resolve(parent, depth + 1);
        var merged = Merge(baseProps, s.Groups);
        _resolved[s] = merged;
        return merged;
    }

    /// <summary>Overlays <paramref name="top"/> on <paramref name="baseProps"/>, a new dictionary set.</summary>
    public static Dictionary<string, Dictionary<string, string>> Merge(Dictionary<string, Dictionary<string, string>> baseProps,
        Dictionary<string, Dictionary<string, string>> top)
    {
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var (g, d) in baseProps) result[g] = new Dictionary<string, string>(d, StringComparer.Ordinal);
        foreach (var (g, d) in top)
        {
            if (!result.TryGetValue(g, out var r)) result[g] = r = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (k, v) in d) r[k] = v;
            if (g == TextGroup && baseProps.TryGetValue(TextGroup, out var bt))
            {
                AbsoluteSize(r, bt, d, "fo:font-size", "style:font-size-rel");
                AbsoluteSize(r, bt, d, "style:font-size-asian", "style:font-size-rel-asian");
                AbsoluteSize(r, bt, d, "style:font-size-complex", "style:font-size-rel-complex");
            }
        }
        return result;
    }

    /// <summary>A percentage font size (or a relative one) becomes points against the inherited size.</summary>
    private static void AbsoluteSize(Dictionary<string, string> into, Dictionary<string, string> inherited, Dictionary<string, string> own, string key, string relKey)
    {
        double? parentPt = inherited.TryGetValue(key, out var pv) ? OdfValues.Length(pv) : null;
        if (own.TryGetValue(key, out var v) && OdfValues.Percent(v) is double pct)
        {
            if (parentPt is double p) into[key] = (p * pct).ToString("R", CultureInfo.InvariantCulture) + "pt";
            else into.Remove(key); // a percentage of nothing: left to the default
        }
        if (own.TryGetValue(relKey, out var rel) && OdfValues.Length(rel) is double add && parentPt is double pp && !own.ContainsKey(key))
            into[key] = (pp + add).ToString("R", CultureInfo.InvariantCulture) + "pt";
    }

    // ---- To Docs formats --------------------------------------------------------------------------

    /// <summary>A text-properties dictionary as a Docs run format; null when it sets nothing.</summary>
    public TextFormat? ToTextFormat(Dictionary<string, string>? t)
    {
        using var fileValues = ValueChecks.FromFile(); // colours from the file (or already in the model) are kept as they are (D-03)
        if (t is null || t.Count == 0) return null;
        string? western = FontOf(t, "style:font-name", "fo:font-family");
        string? asian = FontOf(t, "style:font-name-asian", "style:font-family-asian");
        string? complex = FontOf(t, "style:font-name-complex", "style:font-family-complex");
        var off = RunToggles.None;
        bool bold = false, italic = false, strike = false;
        bool? dstrike = null;
        if (Get(t, "fo:font-weight") is { } w) { if (IsBold(w)) bold = true; else off |= RunToggles.Bold; }
        bool? boldCs = Get(t, "style:font-weight-complex") is { } wc ? IsBold(wc) : null;
        if (Get(t, "fo:font-style") is { } it) { if (it is "italic" or "oblique") italic = true; else off |= RunToggles.Italic; }
        bool? italicCs = Get(t, "style:font-style-complex") is { } ic ? ic is "italic" or "oblique" : null;
        double size = OdfValues.Length(Get(t, "fo:font-size")) is double sz && sz > 0 ? Math.Clamp(Math.Round(sz * 2) / 2, 1, 1638) : 0;
        double sizeCs = OdfValues.Length(Get(t, "style:font-size-complex")) is double szc && szc > 0 ? Math.Clamp(Math.Round(szc * 2) / 2, 1, 1638) : 0;
        var (underline, ustyle, ucolor) = Underline(t);
        if (Get(t, "style:text-line-through-style") is { } st)
        {
            if (st == "none") off |= RunToggles.Strikethrough;
            else if (Get(t, "style:text-line-through-type") == "double") dstrike = true;
            else strike = true;
        }
        else if (Get(t, "style:text-line-through-type") is { } stt && stt != "none")
        {
            if (stt == "double") dstrike = true; else strike = true;
        }
        string? transform = Get(t, "fo:text-transform");
        string? relief = Get(t, "style:font-relief");
        string? ls = Get(t, "fo:letter-spacing");
        double? spacing = ls is null ? null : ls == "normal" ? 0 : OdfValues.Length(ls) is double sp ? Math.Clamp(sp, -1584, 1584) : null;
        bool noProof = Get(t, "fo:language") == "zxx";
        return new TextFormat
        {
            AsciiFont = western,
            HighAnsiFont = western,
            EastAsiaFont = asian,
            ComplexScriptFont = complex,
            Bold = bold,
            Italic = italic,
            BoldComplexScript = boldCs,
            ItalicComplexScript = italicCs,
            SizePt = size,
            SizeComplexScriptPt = sizeCs,
            Underline = underline,
            UnderlineStyle = ustyle,
            UnderlineColorHex = ucolor,
            Strikethrough = strike,
            DoubleStrikethrough = dstrike,
            ColorHex = OdfValues.Color(Get(t, "fo:color")),
            ShadingHex = OdfValues.Color(Get(t, "fo:background-color")),
            VerticalPosition = Get(t, "style:text-position") is { } pos ? Position(pos) : null,
            SmallCaps = Get(t, "fo:font-variant") is { } variant ? variant == "small-caps" : null,
            Caps = transform is "uppercase" or "none" ? transform == "uppercase" : null,
            Outline = Get(t, "style:text-outline") is { } outline ? outline == "true" : null,
            Shadow = Get(t, "fo:text-shadow") is { } shadow ? shadow != "none" : null,
            Emboss = relief is null ? null : relief == "embossed",
            Imprint = relief is null ? null : relief == "engraved",
            Hidden = Get(t, "text:display") is { } display ? display == "none" : null,
            CharacterSpacingPt = spacing,
            HorizontalScalePercent = OdfValues.Percent(Get(t, "style:text-scale")) is double scale ? (int)Math.Clamp(Math.Round(scale * 100), 1, 600) : null,
            Language = noProof ? null : Lang(Get(t, "fo:language"), Get(t, "fo:country")),
            EastAsiaLanguage = Lang(Get(t, "style:language-asian"), Get(t, "style:country-asian")),
            ComplexScriptLanguage = Lang(Get(t, "style:language-complex"), Get(t, "style:country-complex")),
            NoProof = noProof ? true : null,
            ExplicitlyOff = off,
        };
    }

    private string? FontOf(Dictionary<string, string> t, string nameKey, string familyKey)
    {
        if (Get(t, nameKey) is { Length: > 0 } n) return Font(n);
        if (Get(t, familyKey) is { Length: > 0 } fam)
        {
            int comma = fam.IndexOf(',');
            return Unquote(comma >= 0 ? fam[..comma] : fam);
        }
        return null;
    }

    private static string? Get(Dictionary<string, string> t, string key) => t.TryGetValue(key, out var v) ? v : null;

    private static bool IsBold(string w) => w == "bold" || (int.TryParse(w, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 600);

    private static string? Lang(string? lang, string? country)
    {
        if (string.IsNullOrEmpty(lang) || lang == "none" || lang == "zxx") return null;
        return string.IsNullOrEmpty(country) || country == "none" ? lang : lang + "-" + country;
    }

    private static VerticalTextPosition Position(string pos)
    {
        var first = pos.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (first.Length == 0) return VerticalTextPosition.Baseline;
        if (first[0] == "super") return VerticalTextPosition.Superscript;
        if (first[0] == "sub") return VerticalTextPosition.Subscript;
        if (OdfValues.Percent(first[0]) is double p)
            return p > 0 ? VerticalTextPosition.Superscript : p < 0 ? VerticalTextPosition.Subscript : VerticalTextPosition.Baseline;
        return VerticalTextPosition.Baseline;
    }

    private static (bool Single, UnderlineStyle? Style, string? Color) Underline(Dictionary<string, string> t)
    {
        var style = Get(t, "style:text-underline-style");
        var type = Get(t, "style:text-underline-type");
        if (style is null && type is null) return (false, null, null);
        if (style == "none" || type == "none") return (false, UnderlineStyle.None, null);
        style ??= "solid";
        bool dbl = type == "double";
        var width = Get(t, "style:text-underline-width");
        bool heavy = width is "bold" or "thick" || (width is not null && OdfValues.Length(width) is double wpt && wpt >= 1.5);
        UnderlineStyle u = style switch
        {
            "dotted" => heavy ? UnderlineStyle.DottedHeavy : UnderlineStyle.Dotted,
            "dash" => heavy ? UnderlineStyle.DashedHeavy : UnderlineStyle.Dash,
            "long-dash" => heavy ? UnderlineStyle.DashLongHeavy : UnderlineStyle.DashLong,
            "dot-dash" => heavy ? UnderlineStyle.DashDotHeavy : UnderlineStyle.DotDash,
            "dot-dot-dash" => heavy ? UnderlineStyle.DashDotDotHeavy : UnderlineStyle.DotDotDash,
            "wave" => dbl ? UnderlineStyle.WavyDouble : heavy ? UnderlineStyle.WavyHeavy : UnderlineStyle.Wave,
            _ => dbl ? UnderlineStyle.Double : heavy ? UnderlineStyle.Thick : UnderlineStyle.Single,
        };
        if (u == UnderlineStyle.Single && Get(t, "style:text-underline-mode") == "skip-white-space") u = UnderlineStyle.Words;
        var color = OdfValues.Color(Get(t, "style:text-underline-color"));
        return u == UnderlineStyle.Single ? (true, null, color) : (false, u, color);
    }

    /// <summary>
    /// Writes a paragraph-properties dictionary into a Docs paragraph format. <paramref name="tabBasePt"/> is added to
    /// tab positions (ODF measures them from the paragraph's left indent when TabsRelativeToIndent is on, Word from the margin).
    /// </summary>
    public void ApplyParagraph(Dictionary<string, string>? p, ParagraphFormat f, XElement? tabStops, double tabBasePt, bool rtlContext = false)
    {
        using var fileValues = ValueChecks.FromFile(); // colours from the file (or already in the model) are kept as they are (D-03)
        if (p is not null)
        {
            bool rtl = Get(p, "style:writing-mode") is { } own ? own is "rl-tb" or "rl" : rtlContext;
            if (Get(p, "style:writing-mode") is { } wm) f.RightToLeft = wm is "rl-tb" or "rl";
            if (Get(p, "fo:text-align") is { } align)
            {
                // In a right-to-left paragraph Word's left and right are swapped, as LibreOffice writes them in .docx:
                // left and start become right, right and end become left.
                f.Alignment = align switch
                {
                    "center" => ParagraphAlignment.Center,
                    "justify" => Get(p, "fo:text-align-last") == "justify" ? ParagraphAlignment.Distribute : ParagraphAlignment.Justify,
                    "end" or "right" => rtl ? ParagraphAlignment.Left : ParagraphAlignment.Right,
                    _ => rtl ? ParagraphAlignment.Right : ParagraphAlignment.Left,
                };
            }
            if (OdfValues.Length(Get(p, "fo:margin-left")) is double ml) f.IndentLeftPt = ml;
            if (OdfValues.Length(Get(p, "fo:margin-right")) is double mr) f.IndentRightPt = mr;
            if (OdfValues.Length(Get(p, "fo:text-indent")) is double ti)
            {
                if (ti >= 0) { f.FirstLineIndentPt = ti; f.HangingIndentPt = null; }
                else { f.HangingIndentPt = -ti; f.FirstLineIndentPt = null; }
            }
            if (OdfValues.Length(Get(p, "fo:margin-top")) is double mt) f.SpaceBeforePt = Math.Max(0, mt);
            if (OdfValues.Length(Get(p, "fo:margin-bottom")) is double mb) f.SpaceAfterPt = Math.Max(0, mb);
            if (Get(p, "fo:line-height") is { } lh)
            {
                if (lh == "normal") f.LineSpacing = LineSpacing.Single;
                else if (OdfValues.Percent(lh) is double pct && pct > 0) f.LineSpacing = LineSpacing.Multiple(Math.Min(pct, 132));
                else if (OdfValues.Length(lh) is double lpt && lpt > 0) f.LineSpacing = LineSpacing.Exactly(lpt);
            }
            else if (OdfValues.Length(Get(p, "style:line-height-at-least")) is double al && al > 0) f.LineSpacing = LineSpacing.AtLeast(al);
            if (Get(p, "fo:keep-with-next") is { } kn) f.KeepWithNext = kn == "always";
            if (Get(p, "fo:keep-together") is { } kt) f.KeepLinesTogether = kt == "always";
            if (Get(p, "fo:break-before") is { } bb) f.StartOnNewPage = bb == "page";
            var widows = OdfValues.Int(Get(p, "fo:widows"));
            var orphans = OdfValues.Int(Get(p, "fo:orphans"));
            if (widows is not null || orphans is not null) f.WidowControl = (widows ?? 0) > 0 || (orphans ?? 0) > 0;
            if (OdfValues.Color(Get(p, "fo:background-color")) is { } bg) f.Shading = new Shading { FillHex = bg };
            else if (Get(p, "fo:background-color") == "transparent") f.Shading = null;
            if (Get(p, "text:number-lines") is { } nl) f.SuppressLineNumbers = nl == "false";
            var borders = Borders(p);
            if (borders.Top is not null || borders.Bottom is not null || borders.Left is not null || borders.Right is not null)
                f.Borders = new ParagraphBorders { Top = borders.Top, Bottom = borders.Bottom, Left = borders.Left, Right = borders.Right };
        }
        if (tabStops is not null)
        {
            f.TabStops.Clear();
            foreach (var ts in tabStops.Elements(OdfNs.Style + "tab-stop"))
            {
                if (OdfValues.Length((string?)ts.Attribute(OdfNs.Style + "position")) is not double pos) continue;
                var type = (string?)ts.Attribute(OdfNs.Style + "type");
                var align = type switch { "center" => TabAlignment.Center, "right" => TabAlignment.Right, "char" => TabAlignment.Decimal, _ => TabAlignment.Left };
                var leaderText = (string?)ts.Attribute(OdfNs.Style + "leader-text");
                var leaderStyle = (string?)ts.Attribute(OdfNs.Style + "leader-style");
                var leader = leaderText switch
                {
                    "." => TabLeader.Dot,
                    "-" => TabLeader.Hyphen,
                    "_" => TabLeader.Underscore,
                    "·" => TabLeader.MiddleDot,
                    _ => leaderStyle switch { "dotted" => TabLeader.Dot, "dash" or "long-dash" => TabLeader.Hyphen, "solid" => TabLeader.Underscore, _ => TabLeader.None },
                };
                if (leaderStyle == "none" && leaderText is null) leader = TabLeader.None;
                double at = Math.Clamp(pos + tabBasePt, 0, OdfValues.MaxPt);
                f.TabStops.Add(new TabStop(at, align, leader));
            }
        }
    }

    /// <summary>True when the resolved paragraph properties say right to left.</summary>
    public static bool IsRtl(Dictionary<string, Dictionary<string, string>> resolved)
        => resolved.TryGetValue(ParaGroup, out var p) && p.TryGetValue("style:writing-mode", out var wm) && wm is "rl-tb" or "rl";

    /// <summary>fo:border / fo:border-top … ("0.5pt solid #000000") as Docs borders; fo:padding-* as the space.</summary>
    public static (BorderSpec? Top, BorderSpec? Bottom, BorderSpec? Left, BorderSpec? Right) Borders(Dictionary<string, string> p)
    {
        var all = Border(Get(p, "fo:border"));
        return (Border(Get(p, "fo:border-top")) ?? all, Border(Get(p, "fo:border-bottom")) ?? all,
                Border(Get(p, "fo:border-left")) ?? all, Border(Get(p, "fo:border-right")) ?? all);
    }

    public static BorderSpec? Border(string? value)
    {
        using var fileValues = ValueChecks.FromFile(); // colours from the file (or already in the model) are kept as they are (D-03)
        if (string.IsNullOrWhiteSpace(value)) return null;
        double width = 0.5;
        string? color = null;
        string style = "solid";
        foreach (var token in value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token == "none" || token == "hidden") return new BorderSpec { Style = BorderStyle.None, WidthPt = 0 };
            if (OdfValues.Color(token) is { } c) color = c;
            else if (OdfValues.Length(token) is double w) width = w;
            else if (token is "thin") width = 0.5;
            else if (token is "medium") width = 1.5;
            else if (token is "thick") width = 3;
            else style = token;
        }
        var bs = style switch
        {
            "double" => BorderStyle.Double,
            "dotted" => BorderStyle.Dotted,
            "dashed" => BorderStyle.Dashed,
            "dot-dash" => BorderStyle.DotDash,
            "dot-dot-dash" => BorderStyle.DotDotDash,
            "groove" => BorderStyle.ThreeDEngrave,
            "ridge" => BorderStyle.ThreeDEmboss,
            "inset" => BorderStyle.Inset,
            "outset" => BorderStyle.Outset,
            _ => BorderStyle.Single,
        };
        return new BorderSpec { Style = bs, WidthPt = Math.Clamp(width, 0.25, 12), ColorHex = color };
    }
}

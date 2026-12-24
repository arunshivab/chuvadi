using System;
using System.Collections.Generic;
using System.Xml.Linq;

namespace Chuvadi.Slides.Internal.Odp;

/// <summary>Where a style name is looked up: content.xml's automatic styles, or styles.xml's (used by master pages).
/// Common (named) styles and default styles are shared by both (ODF 1.3 Part 3 §16.2).</summary>
internal enum StyleScope
{
    Content,
    Styles,
}

/// <summary>
/// OpenDocument style resolution (ODF 1.3 Part 3 §16): a style, its parents (style:parent-style-name) and the default
/// style of its family. A property is taken from the first style in that chain that sets it. Chains longer than
/// <see cref="SlidesReadOptions.MaxStyleChainDepth"/> are refused; a chain that loops ends at the loop with a warning.
/// </summary>
internal sealed class OdfStyles
{
    private readonly ReadContext _ctx;
    private readonly Dictionary<(string Family, string Name), XElement> _common = new();
    private readonly Dictionary<(string Family, string Name), XElement> _autoContent = new();
    private readonly Dictionary<(string Family, string Name), XElement> _autoStyles = new();
    private readonly Dictionary<string, XElement> _defaults = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _listCommon = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _listContent = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _listStyles = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Kind, string Name), XElement> _drawStyles = new();
    private readonly Dictionary<string, string> _fontFaces = new(StringComparer.Ordinal);
    private readonly Dictionary<(StyleScope, string, string), List<XElement>> _chains = new();

    public Dictionary<string, XElement> MasterPages { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, XElement> PageLayouts { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, XElement> TableTemplates { get; } = new(StringComparer.Ordinal);

    /// <summary>D-540 (S-5): each layer's draw:display ([ODF 1.3] §10.2.2, §10.2.3, §19.132; default "always"), by
    /// draw:name, from every draw:layer-set in office:master-styles. The first layer of a name wins.</summary>
    private readonly Dictionary<string, string> _layerDisplay = new(StringComparer.Ordinal);

    /// <summary>True when shapes on the layer <paramref name="name"/> are not shown on screen: the layer's draw:display
    /// is "none" or "printer" (§19.132), as a shape's own display is read.</summary>
    public bool LayerHidden(string? name)
        => name is not null && _layerDisplay.TryGetValue(name, out string? d) && d is "none" or "printer";

    public OdfStyles(ReadContext ctx) => _ctx = ctx;

    public void AddStylesDocument(XElement? root)
    {
        if (root is null) return;
        FontFaces(root.Element(Odf.Office + "font-face-decls"));
        XElement? styles = root.Element(Odf.Office + "styles");
        if (styles is not null)
        {
            foreach (XElement s in styles.Elements())
            {
                string local = s.Name.LocalName;
                if (s.Name == Odf.Style + "style") Add(_common, s);
                else if (s.Name == Odf.Style + "default-style" && Odf.A(s, Odf.Style, "family") is string fam) _defaults.TryAdd(fam, s);
                else if (s.Name == Odf.Text + "list-style" && Odf.A(s, Odf.Style, "name") is string ln) _listCommon.TryAdd(ln, s);
                else if (s.Name.Namespace == Odf.Draw && Odf.A(s, Odf.Draw, "name") is string dn) _drawStyles.TryAdd((local, dn), s);
                else if (s.Name == Odf.Table + "table-template" && Odf.A(s, Odf.Text, "style-name") is string tn) TableTemplates.TryAdd(tn, s);
                else if (s.Name == Odf.Table + "table-template" && Odf.A(s, Odf.Table, "name") is string tn2) TableTemplates.TryAdd(tn2, s);
            }
        }
        Automatic(root.Element(Odf.Office + "automatic-styles"), _autoStyles, _listStyles);
        foreach (XElement mp in root.Element(Odf.Office + "master-styles")?.Elements(Odf.Style + "master-page") ?? Array.Empty<XElement>())
            if (Odf.A(mp, Odf.Style, "name") is string n) MasterPages.TryAdd(n, mp);
        foreach (XElement set in root.Element(Odf.Office + "master-styles")?.Elements(Odf.Draw + "layer-set") ?? Array.Empty<XElement>())
            foreach (XElement layer in set.Elements(Odf.Draw + "layer"))
                if (Odf.A(layer, Odf.Draw, "name") is string ln)
                    _layerDisplay.TryAdd(ln, Odf.A(layer, Odf.Draw, "display") ?? "always");
    }

    public void AddContentDocument(XElement? root)
    {
        if (root is null) return;
        FontFaces(root.Element(Odf.Office + "font-face-decls"));
        Automatic(root.Element(Odf.Office + "automatic-styles"), _autoContent, _listContent);
    }

    private void Automatic(XElement? auto, Dictionary<(string, string), XElement> into, Dictionary<string, XElement> lists)
    {
        if (auto is null) return;
        foreach (XElement s in auto.Elements())
        {
            if (s.Name == Odf.Style + "style") Add(into, s);
            else if (s.Name == Odf.Text + "list-style" && Odf.A(s, Odf.Style, "name") is string ln) lists.TryAdd(ln, s);
            else if (s.Name == Odf.Style + "page-layout" && Odf.A(s, Odf.Style, "name") is string pl) PageLayouts.TryAdd(pl, s);
        }
    }

    private static void Add(Dictionary<(string, string), XElement> into, XElement s)
    {
        string? name = Odf.A(s, Odf.Style, "name"), fam = Odf.A(s, Odf.Style, "family");
        if (name is not null && fam is not null) into.TryAdd((fam, name), s);
    }

    private void FontFaces(XElement? decls)
    {
        if (decls is null) return;
        foreach (XElement f in decls.Elements(Odf.Style + "font-face"))
        {
            string? name = Odf.A(f, Odf.Style, "name");
            string? family = Odf.A(f, Odf.Svg, "font-family");
            if (name is not null && family is not null) _fontFaces.TryAdd(name, family.Trim('\'', '"'));
        }
    }

    /// <summary>A style:font-name → its font family as declared; the name itself when undeclared.</summary>
    public string FontFamily(string fontName) => _fontFaces.TryGetValue(fontName, out string? f) ? f : fontName;

    /// <summary>The chain of a style: the style, its parents, then the family's default style.</summary>
    public List<XElement> Chain(StyleScope scope, string family, string? name)
    {
        if (name is null) return _defaults.TryGetValue(family, out XElement? d0) ? new List<XElement> { d0 } : new List<XElement>();
        if (_chains.TryGetValue((scope, family, name), out List<XElement>? cached)) return cached;
        var chain = new List<XElement>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? cur = name;
        bool automaticAllowed = true;
        while (cur is not null)
        {
            if (!seen.Add(cur))
            {
                _ctx.Warn(SlidesWarningCode.UnresolvedReference, $"The style '{name}' has a parent chain that loops; it ends at the loop.");
                break;
            }
            if (_ctx.Options.MaxStyleChainDepth is int max && chain.Count >= max)
                throw _ctx.Limit(SlidesLimit.StyleChainDepth, chain.Count + 1, max, "styles");
            XElement? s = null;
            if (automaticAllowed)
            {
                Dictionary<(string, string), XElement> auto = scope == StyleScope.Content ? _autoContent : _autoStyles;
                auto.TryGetValue((family, cur), out s);
            }
            if (s is null) _common.TryGetValue((family, cur), out s);
            if (s is null)
            {
                if (chain.Count == 0)
                    _ctx.Warn(SlidesWarningCode.UnresolvedReference, $"The style '{cur}' ({family}) is not defined; the default is used.");
                break;
            }
            chain.Add(s);
            automaticAllowed = false;   // a parent is always a common style (ODF 1.3 Part 3 §19.510)
            cur = Odf.A(s, Odf.Style, "parent-style-name");
        }
        if (_defaults.TryGetValue(family, out XElement? d)) chain.Add(d);
        _chains[(scope, family, name)] = chain;
        return chain;
    }

    /// <summary>The first value of an attribute on a properties element (style:graphic-properties,
    /// style:paragraph-properties, style:text-properties...) along the chains given, in order.</summary>
    public static string? Prop(IEnumerable<List<XElement>> chains, string properties, XNamespace ns, string attr)
    {
        foreach (List<XElement> chain in chains)
            foreach (XElement s in chain)
                if (s.Element(Odf.Style + properties)?.Attribute(ns + attr)?.Value is string v) return v;
        return null;
    }

    /// <summary>The first child element of a properties element along the chains (a list style inside
    /// graphic-properties, for example).</summary>
    public static XElement? PropChild(IEnumerable<List<XElement>> chains, string properties, XName child)
    {
        foreach (List<XElement> chain in chains)
            foreach (XElement s in chain)
                if (s.Element(Odf.Style + properties)?.Element(child) is XElement c) return c;
        return null;
    }

    public XElement? ListStyle(StyleScope scope, string? name)
    {
        if (name is null) return null;
        Dictionary<string, XElement> auto = scope == StyleScope.Content ? _listContent : _listStyles;
        return auto.TryGetValue(name, out XElement? s) ? s : _listCommon.TryGetValue(name, out s) ? s : null;
    }

    /// <summary>A drawing style (draw:gradient, draw:hatch, draw:fill-image, draw:stroke-dash, draw:marker, draw:opacity) by name.</summary>
    public XElement? DrawStyle(string kind, string? name)
        => name is not null && _drawStyles.TryGetValue((kind, name), out XElement? e) ? e
            : name is not null && _drawStyles.TryGetValue((kind, Decode(name)), out e) ? e : null;

    /// <summary>ODF style names may encode characters as _xx_ hexadecimal (style:display-name keeps the readable one).</summary>
    private static string Decode(string name) => name.Replace("_20_", " ", StringComparison.Ordinal);
}

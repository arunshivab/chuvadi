using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Internal.Odf;

internal sealed partial class OdtBuilder
{
    private readonly HashSet<string> _usedIds = new(StringComparer.OrdinalIgnoreCase);
    private string? _firstMaster, _currentMaster;

    // ---- Styles -----------------------------------------------------------------------------------

    private void CreateStyles()
    {
        // The default paragraph style's text and paragraph properties are the document defaults.
        // What the file does not state is LibreOffice's own default: Liberation Serif 12 pt (ODF leaves it to the application).
        var defaultText = new Dictionary<string, string>(StringComparer.Ordinal) { ["fo:font-family"] = "'Liberation Serif'", ["fo:font-size"] = "12pt" };
        if (_st.Defaults.TryGetValue("paragraph", out var dp0) && dp0.Group(OdfStyleSheet.TextGroup) is { } dt)
        {
            foreach (var (k, v) in dt) defaultText[k] = v;
            if (dt.ContainsKey("style:font-name")) defaultText.Remove("fo:font-family");
        }
        _doc.Defaults.RunFormat = _st.ToTextFormat(defaultText);
        if (_st.Defaults.TryGetValue("paragraph", out var dp))
        {
            var pf = new ParagraphFormat();
            _st.ApplyParagraph(dp.Group(OdfStyleSheet.ParaGroup), pf, dp.TabStops, 0);
            _doc.Defaults.ParagraphFormat = pf;
            if (dp.Group(OdfStyleSheet.ParaGroup) is { } dpp && OdfValues.Length(dpp.GetValueOrDefault("style:tab-stop-distance")) is double tsd && tsd > 0)
                _doc.DefaultTabStopPt = Math.Min(tsd, OdfValues.MaxPt);
        }

        var paragraphStyles = _st.NamedStyles.Where(s => s.Family == "paragraph").ToList();
        var textStyles = _st.NamedStyles.Where(s => s.Family == "text").ToList();
        // First every style gets its Docs id, so BasedOn and Next can name them.
        foreach (var s in paragraphStyles) s.DocsId = BuiltInParagraphId(s) ?? NewId(s);
        foreach (var s in textStyles) s.DocsId = BuiltInCharacterId(s) ?? NewId(s);
        foreach (var s in paragraphStyles) CreateStyle(s, StyleType.Paragraph);
        foreach (var s in textStyles) CreateStyle(s, StyleType.Character);
        // A link without a style of its own shows LibreOffice's "Internet Link": navy, underlined, when the file does not define it.
        if (!_usedIds.Contains("Hyperlink"))
            _doc.Styles.AddOrReplace(new StyleDefinition("Hyperlink", StyleType.Character)
            {
                Name = "Hyperlink",
                RunFormat = new TextFormat { ColorHex = "000080", Underline = true },
            });
    }

    private void CreateStyle(OdfStyle s, StyleType type)
    {
        var id = s.DocsId!;
        var def = new StyleDefinition(id, type)
        {
            Name = WordName(id) ?? Display(s),
            BasedOn = _st.Named(s.Family, s.Parent)?.DocsId,
            IsCustom = WordName(id) is null,
        };
        if (s.Next is { } next && _st.Named(s.Family, next)?.DocsId is { } nextId) def.Next = nextId;
        var resolved = _st.Resolve(s);
        def.RunFormat = _st.ToTextFormat(Own(s, OdfStyleSheet.TextGroup, resolved));
        if (type == StyleType.Paragraph)
        {
            double tabBase = _tabsRelative ? MarginLeft(resolved) : 0;
            _st.ApplyParagraph(s.Group(OdfStyleSheet.ParaGroup), def.ParagraphFormat, s.TabStops, tabBase, OdfStyleSheet.IsRtl(resolved));
            if (s.OutlineLevel is int ol && ol >= 1) def.ParagraphFormat.OutlineLevel = Math.Min(ol, 9) - 1;
            else if (id.StartsWith("Heading", StringComparison.Ordinal)) def.ParagraphFormat.OutlineLevel = null;
        }
        _doc.Styles.AddOrReplace(def);
    }

    /// <summary>A style's own properties of one group, with percentage font sizes taken from the resolved (absolute) values.</summary>
    private static Dictionary<string, string>? Own(OdfStyle s, string group, Dictionary<string, Dictionary<string, string>> resolved)
    {
        if (s.Group(group) is not { } own) return null;
        var d = new Dictionary<string, string>(own, StringComparer.Ordinal);
        if (group == OdfStyleSheet.TextGroup && resolved.TryGetValue(group, out var r))
            foreach (var key in new[] { "fo:font-size", "style:font-size-asian", "style:font-size-complex" })
            {
                bool rel = own.ContainsKey(key) || own.ContainsKey(key == "fo:font-size" ? "style:font-size-rel" : key.Replace("font-size", "font-size-rel", StringComparison.Ordinal));
                if (!rel) continue;
                if (r.TryGetValue(key, out var v)) d[key] = v; else d.Remove(key);
            }
        return d;
    }

    private static double MarginLeft(Dictionary<string, Dictionary<string, string>> resolved)
        => resolved.TryGetValue(OdfStyleSheet.ParaGroup, out var p) && p.TryGetValue("fo:margin-left", out var v) && OdfValues.Length(v) is double d ? d : 0;

    private static string Display(OdfStyle s) => s.DisplayName ?? Decode(s.Name);

    /// <summary>ODF style names encode characters that are not allowed in an NCName as _xx_ (hex): "Text_20_body" is "Text body".</summary>
    internal static string Decode(string name)
    {
        var sb = new StringBuilder(name.Length);
        for (int i = 0; i < name.Length; i++)
        {
            if (name[i] == '_')
            {
                int end = name.IndexOf('_', i + 1);
                if (end > i + 1 && end - i - 1 <= 4 && int.TryParse(name.AsSpan(i + 1, end - i - 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code)
                    && code >= 0x20 && !char.IsSurrogate((char)code))
                {
                    sb.Append((char)code);
                    i = end;
                    continue;
                }
            }
            sb.Append(name[i]);
        }
        return sb.ToString();
    }

    private string NewId(OdfStyle s)
    {
        var sb = new StringBuilder();
        foreach (var c in Display(s)) if (char.IsLetterOrDigit(c)) sb.Append(c);
        var id = sb.Length > 0 ? sb.ToString() : "OdfStyle";
        if (id.Length > 200) id = id[..200];
        var unique = id;
        for (int n = 2; _usedIds.Contains(unique) || _doc.Styles.Contains(unique); n++)
            unique = id + n.ToString(CultureInfo.InvariantCulture);
        _usedIds.Add(unique);
        return unique;
    }

    private string? BuiltInParagraphId(OdfStyle s)
    {
        var display = Display(s);
        string? id = s.Name switch
        {
            "Standard" => "Normal",
            "Title" => "Title",
            "List_20_Paragraph" => "ListParagraph",
            "Footnote" => "FootnoteText",
            "Endnote" => "EndnoteText",
            "Header" => "Header",
            "Footer" => "Footer",
            _ => null,
        };
        if (id is null && (display.StartsWith("Heading ", StringComparison.Ordinal) || s.Name.StartsWith("Heading_20_", StringComparison.Ordinal)))
        {
            var n = display.StartsWith("Heading ", StringComparison.Ordinal) ? display[8..] : s.Name[11..];
            if (n.Length == 1 && n[0] is >= '1' and <= '9') id = "Heading" + n;
        }
        if (id is null || !_usedIds.Add(id)) return null;
        return id;
    }

    private string? BuiltInCharacterId(OdfStyle s)
    {
        string? id = s.Name switch
        {
            "Footnote_20_anchor" => FootnoteRef,
            "Endnote_20_anchor" => EndnoteRef,
            "Internet_20_link" => "Hyperlink",
            _ => null,
        };
        if (id is null || !_usedIds.Add(id)) return null;
        return id;
    }

    private static string? WordName(string id) => id switch
    {
        "Normal" => "Normal",
        "Title" => "Title",
        "ListParagraph" => "List Paragraph",
        "FootnoteText" => "footnote text",
        "EndnoteText" => "endnote text",
        "Header" => "header",
        "Footer" => "footer",
        FootnoteRef => "footnote reference",
        EndnoteRef => "endnote reference",
        "Hyperlink" => "Hyperlink",
        _ when id.Length == 8 && id.StartsWith("Heading", StringComparison.Ordinal) => "heading " + id[7],
        _ => null,
    };

    // ---- Master pages: page setup, headers and footers -------------------------------------------

    /// <summary>The master page of the first block, else "Standard", else the first master page.</summary>
    private string? FirstMasterPage(XElement? text)
    {
        if (text is not null)
            foreach (var e in text.Elements())
            {
                if (e.Name == OdfNs.Text + "p" || e.Name == OdfNs.Text + "h")
                    return MasterOf(_st.Get("paragraph", (string?)e.Attribute(OdfNs.Text + "style-name"), OdfScope.Content)) ?? DefaultMaster();
                if (e.Name == OdfNs.Table + "table")
                    return MasterOf(_st.Get("table", (string?)e.Attribute(OdfNs.Table + "style-name"), OdfScope.Content)) ?? DefaultMaster();
                if (e.Name == OdfNs.Text + "list" || e.Name == OdfNs.Text + "section") break;
            }
        return DefaultMaster();
    }

    private string? DefaultMaster()
    {
        foreach (var mp in _st.MasterPages) if ((string?)mp.Attribute(OdfNs.Style + "name") == "Standard") return "Standard";
        return _st.MasterPages.Count > 0 ? (string?)_st.MasterPages[0].Attribute(OdfNs.Style + "name") : null;
    }

    private string? MasterOf(OdfStyle? s)
    {
        int guard = 0;
        while (s is not null && guard++ < 64)
        {
            if (s.MasterPageName is { } m) return m.Length > 0 ? m : null;
            s = s.IsDefault ? null : _st.Named(s.Family, s.Parent);
        }
        return null;
    }

    private XElement? Master(string? name)
    {
        if (name is null) return null;
        foreach (var mp in _st.MasterPages) if ((string?)mp.Attribute(OdfNs.Style + "name") == name) return mp;
        return null;
    }

    /// <summary>Applies a master page's layout and its headers and footers to a section.</summary>
    private void ApplyMasterPage(Section sec, string? masterName)
    {
        var mp = Master(masterName);
        if (mp is null) return;
        var layout = _st.PageLayout((string?)mp.Attribute(OdfNs.Style + "page-layout-name"));
        var props = layout?.Element(OdfNs.Style + "page-layout-properties");
        var page = sec.Page;
        double top = 0, bottom = 0;
        if (props is not null)
        {
            var w = OdfValues.Length((string?)props.Attribute(OdfNs.Fo + "page-width"));
            var h = OdfValues.Length((string?)props.Attribute(OdfNs.Fo + "page-height"));
            if (w is double pw && h is double ph && pw > 0 && ph > 0)
            {
                if (pw > ph) { page.SetCustomSize(ph, pw); page.Orientation = PageOrientation.Landscape; }
                else { page.SetCustomSize(pw, ph); page.Orientation = PageOrientation.Portrait; }
            }
            top = Pos(props, "margin-top") ?? 0;
            bottom = Pos(props, "margin-bottom") ?? 0;
            page.LeftMarginPt = Pos(props, "margin-left") ?? page.LeftMarginPt;
            page.RightMarginPt = Pos(props, "margin-right") ?? page.RightMarginPt;
            page.TopMarginPt = top;
            page.BottomMarginPt = bottom;
            if ((string?)props.Attribute(OdfNs.Style + "num-format") is { } nf && NumberFormatFor(nf) is { } fmt && nf != "1") sec.PageNumbering.Format = fmt;
            if (props.Element(OdfNs.Style + "columns") is { } cols && OdfValues.Int((string?)cols.Attribute(OdfNs.Fo + "column-count")) is int cc && cc > 1)
            {
                sec.Columns.Count = Math.Min(cc, 45);
                if (OdfValues.Length((string?)cols.Attribute(OdfNs.Fo + "column-gap")) is double gap) sec.Columns.SpacingPt = Math.Max(0, gap);
                if (cols.Element(OdfNs.Style + "column-sep") is { } sep && (string?)sep.Attribute(OdfNs.Style + "style") is { } ss && ss != "none") sec.Columns.Separator = true;
            }
        }
        // Word's top margin is where the body starts; ODF's is where the header starts, and the body follows the
        // header's height and spacing. So the header distance is ODF's margin and the top margin adds the header.
        var header = mp.Element(OdfNs.Style + "header");
        var footer = mp.Element(OdfNs.Style + "footer");
        if (Shown(header) && layout?.Element(OdfNs.Style + "header-style")?.Element(OdfNs.Style + "header-footer-properties") is { } hp)
        {
            page.HeaderDistancePt = top;
            page.TopMarginPt = Math.Min(OdfValues.MaxPt, top + (Pos(hp, "min-height") ?? Pos(hp, "height") ?? 0) + (Pos(hp, "margin-bottom") ?? 0));
        }
        else if (Shown(header)) page.HeaderDistancePt = top;
        if (Shown(footer) && layout?.Element(OdfNs.Style + "footer-style")?.Element(OdfNs.Style + "header-footer-properties") is { } fp)
        {
            page.FooterDistancePt = bottom;
            page.BottomMarginPt = Math.Min(OdfValues.MaxPt, bottom + (Pos(fp, "min-height") ?? Pos(fp, "height") ?? 0) + (Pos(fp, "margin-top") ?? 0));
        }
        else if (Shown(footer)) page.FooterDistancePt = bottom;

        Fill(sec.Header, header);
        Fill(sec.Footer, footer);
        var headerLeft = mp.Element(OdfNs.Style + "header-left");
        var footerLeft = mp.Element(OdfNs.Style + "footer-left");
        if (Shown(headerLeft) || Shown(footerLeft))
        {
            _doc.DifferentOddAndEvenPages = true;
            Fill(sec.EvenPageHeader, Shown(headerLeft) ? headerLeft : header);
            Fill(sec.EvenPageFooter, Shown(footerLeft) ? footerLeft : footer);
        }
        var headerFirst = mp.Element(OdfNs.Style + "header-first") ?? mp.Element(OdfNs.LoExt + "header-first");
        var footerFirst = mp.Element(OdfNs.Style + "footer-first") ?? mp.Element(OdfNs.LoExt + "footer-first");
        if (Shown(headerFirst) || Shown(footerFirst))
        {
            sec.TitlePage = true;
            Fill(sec.FirstPageHeader, Shown(headerFirst) ? headerFirst : header);
            Fill(sec.FirstPageFooter, Shown(footerFirst) ? footerFirst : footer);
        }
    }

    private static double? Pos(XElement props, string foName)
        => OdfValues.Length((string?)props.Attribute(OdfNs.Fo + foName)) is double v ? Math.Clamp(v, 0, OdfValues.MaxPt) : null;

    private static bool Shown(XElement? hf) => hf is not null && (string?)hf.Attribute(OdfNs.Style + "display") != "false";

    private void Fill(HeaderFooterContent into, XElement? hf)
    {
        into.Clear();
        if (!Shown(hf)) return;
        var story = new Story(new HeaderFooterSink(into), OdfScope.Styles);
        ReadBlocks(hf!, story, null);
        FlushPendingFrames(story);
    }

    /// <summary>A paragraph or table whose style names a master page other than the current one starts a section.</summary>
    private void MaybeStartSection(OdfStyle? style, Story story)
    {
        if (!story.IsBody || style is null) return;
        var name = style.MasterPageName;
        if (name is null && style.Automatic) name = _st.Named(style.Family, style.Parent)?.MasterPageName;
        if (string.IsNullOrEmpty(name) || Master(name) is null) return;
        if (_doc.Blocks.Count == 0) return; // the first block's master page is the first section's
        var next = _doc.AddSectionBreak();
        _currentMaster = name;
        // The new section's layout comes from its master page alone, not the one before it.
        next.Header.Clear(); next.Footer.Clear(); next.EvenPageHeader.Clear(); next.EvenPageFooter.Clear();
        next.FirstPageHeader.Clear(); next.FirstPageFooter.Clear();
        next.TitlePage = null;
        ApplyMasterPage(next, name);
        if (style.Group(OdfStyleSheet.ParaGroup) is { } pp && OdfValues.Int(pp.GetValueOrDefault("style:page-number")) is int start && start > 0)
            next.PageNumbering.Start = start;
    }

    private static NumberFormat? NumberFormatFor(string f) => f switch
    {
        "1" => NumberFormat.Decimal,
        "a" => NumberFormat.LowerLetter,
        "A" => NumberFormat.UpperLetter,
        "i" => NumberFormat.LowerRoman,
        "I" => NumberFormat.UpperRoman,
        "" => NumberFormat.None,
        _ => null,
    };
}

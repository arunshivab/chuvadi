using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Internal.Odf;

internal sealed partial class OdtBuilder
{
    /// <summary>One numbering sequence: a Docs definition and the list instance its paragraphs use now.</summary>
    private sealed class ListState
    {
        public required NumberingDefinition Definition;
        public required ListInstance Instance;
    }

    private sealed class ListCtx
    {
        public ListState? State;
        public int Level;
        public bool Header;        // text:list-header: paragraphs without a label
        public bool LabelPending;  // the item's first paragraph gets the label; the rest are continuations
    }

    private readonly Dictionary<XElement, NumberingDefinition> _definitions = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<NumberingDefinition, ListInstance> _firstInstance = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, ListState> _listsById = new(StringComparer.Ordinal);
    private readonly Dictionary<XElement, ListState> _lastListByStyle = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<XElement, ListInstance> _styleLists = new(ReferenceEqualityComparer.Instance);
    private ListState? _lastList;
    private ListInstance? _outline;
    private bool _outlineRead;
    private bool[]? _outlineNumbered;

    private void ReadList(XElement e, Story st, ListCtx? outer)
    {
        Enter("text:list");
        try
        {
            ListState? state;
            int level;
            if (outer is not null)
            {
                // A nested list continues its outer list, one level down (ODF: the outermost list style applies).
                state = outer.State;
                level = outer.Level + 1;
            }
            else
            {
                level = 0;
                var style = _st.ListStyle((string?)e.Attribute(OdfNs.Text + "style-name"), st.Scope);
                var continueList = (string?)e.Attribute(OdfNs.Text + "continue-list");
                bool continueNumbering = (string?)e.Attribute(OdfNs.Text + "continue-numbering") == "true";
                if (continueList is not null && _listsById.TryGetValue(continueList, out var byId)) state = byId;
                else if (continueNumbering && style is not null && _lastListByStyle.TryGetValue(style, out var last)) state = last;
                else if (continueNumbering && style is null && _lastList is not null) state = _lastList;
                else state = style is null ? null : NewListState(style, st.Scope);
                if (state is not null)
                {
                    if ((string?)e.Attribute(OdfNs.Xml + "id") is { } id) _listsById[id] = state;
                    if (style is not null) _lastListByStyle[style] = state;
                    _lastList = state;
                }
            }
            foreach (var item in e.Elements())
            {
                bool header = item.Name == OdfNs.Text + "list-header";
                if (!header && item.Name != OdfNs.Text + "list-item") continue;
                var ctx = new ListCtx { State = state, Level = level, Header = header, LabelPending = true };
                if (!header && state is not null && OdfValues.Int((string?)item.Attribute(OdfNs.Text + "start-value")) is int start && start >= 0)
                    state.Instance = _doc.Numbering.Restart(state.Instance, Math.Min(level, 8), start);
                ReadBlocks(item, st, ctx);
            }
        }
        finally { _nest.Exit(); }
    }

    /// <summary>A new numbering sequence of a list style: the definition's first list, or a restart of it.</summary>
    private ListState NewListState(XElement style, OdfScope scope)
    {
        var def = Definition(style, scope);
        ListInstance inst;
        if (!_firstInstance.TryGetValue(def, out var first))
        {
            inst = _doc.Numbering.AddList(def);
            _firstInstance[def] = inst;
        }
        else inst = _doc.Numbering.Restart(first, 0, null);
        return new ListState { Definition = def, Instance = inst };
    }

    /// <summary>The list a paragraph style names (style:list-style-name), one list for all its paragraphs.</summary>
    private ListInstance? StyleList(OdfStyle? ps, OdfScope scope)
    {
        int guard = 0;
        for (var s = ps; s is not null && guard++ < 64; s = s.IsDefault ? null : _st.Named(s.Family, s.Parent))
        {
            if (s.ListStyleName is not { } name) continue;
            if (name.Length == 0) return null; // an empty name switches the list off
            var style = _st.ListStyle(name, s.Automatic ? scope : OdfScope.Styles) ?? _st.ListStyle(name, scope);
            if (style is null) return null;
            if (_styleLists.TryGetValue(style, out var inst)) return inst;
            var def = Definition(style, scope);
            if (!_firstInstance.TryGetValue(def, out inst)) { inst = _doc.Numbering.AddList(def); _firstInstance[def] = inst; }
            _styleLists[style] = inst;
            return inst;
        }
        return null;
    }

    /// <summary>The outline numbering of headings (text:outline-style), when any level shows a number or text.</summary>
    private ListInstance? OutlineList()
    {
        if (_outlineRead) return _outline;
        _outlineRead = true;
        if (_st.OutlineStyle is not { } os) return null;
        _outlineNumbered = new bool[9];
        bool any = false;
        foreach (var lv in os.Elements(OdfNs.Text + "outline-level-style"))
        {
            int level = (OdfValues.Int((string?)lv.Attribute(OdfNs.Text + "level")) ?? 0) - 1;
            if (level is < 0 or > 8) continue;
            var nf = (string?)lv.Attribute(OdfNs.Style + "num-format");
            bool shows = !string.IsNullOrEmpty(nf) || !string.IsNullOrEmpty((string?)lv.Attribute(OdfNs.Style + "num-prefix"))
                || !string.IsNullOrEmpty((string?)lv.Attribute(OdfNs.Style + "num-suffix"));
            _outlineNumbered[level] = shows;
            any |= shows;
        }
        if (!any) return null;
        _outline = _doc.Numbering.AddList(Definition(os, OdfScope.Styles));
        return _outline;
    }

    private bool OutlineNumbered(int level) => _outlineNumbered is { } n && level >= 0 && level < n.Length && n[level];

    /// <summary>A list style (or the outline style) as a Docs numbering definition: nine levels.</summary>
    private NumberingDefinition Definition(XElement style, OdfScope scope)
    {
        if (_definitions.TryGetValue(style, out var known)) return known;
        var def = new NumberingDefinition { MultiLevelType = ListMultiLevelType.Multilevel };
        if ((string?)style.Attribute(OdfNs.Style + "display-name") is { Length: > 0 } dn) def.Name = dn;
        else if ((string?)style.Attribute(OdfNs.Style + "name") is { Length: > 0 } sn) def.Name = Decode(sn);
        foreach (var e in style.Elements())
        {
            int level = (OdfValues.Int((string?)e.Attribute(OdfNs.Text + "level")) ?? 0) - 1;
            if (level is < 0 or > 8) continue;
            ConfigureLevel(def.Level(level), e, level, scope);
        }
        SkipNoneLevels(def);
        _definitions[style] = def;
        return def;
    }

    /// <summary>
    /// A level without a number shows nothing in a deeper level's label, as LibreOffice shows it: its placeholder and the
    /// separator after it are left out ("%1.%2.%3" with level 2 unnumbered is "%1.%3", shown "1.1").
    /// </summary>
    private static void SkipNoneLevels(NumberingDefinition def)
    {
        var none = new bool[9];
        for (int i = 0; i < 9; i++) none[i] = def.Level(i).Format == NumberFormat.None;
        if (!none.Any(n => n)) return;
        for (int i = 0; i < 9; i++)
        {
            var lv = def.Level(i);
            if (lv.Format is NumberFormat.None or NumberFormat.Bullet || lv.Text is not { } text) continue;
            var sb = new StringBuilder(text.Length);
            for (int k = 0; k < text.Length; k++)
            {
                if (text[k] == '%' && k + 1 < text.Length && text[k + 1] is >= '1' and <= '9' && none[text[k + 1] - '1'] && text[k + 1] - '1' != i)
                {
                    k += 2;
                    while (k < text.Length && text[k] != '%') k++; // the separator up to the next placeholder
                    if (k >= text.Length) break;
                    k--;
                    continue;
                }
                sb.Append(text[k]);
            }
            lv.Text = sb.ToString();
        }
    }

    /// <summary>The literal text before the first and after the last placeholder of a list format: the label of a level without a number.</summary>
    internal static string AroundPlaceholders(string f)
    {
        int first = -1, lastEnd = -1;
        for (int i = 0; i + 2 < f.Length; i++)
            if (f[i] == '%' && char.IsAsciiDigit(f[i + 1]))
            {
                int j = i + 1;
                while (j < f.Length && char.IsAsciiDigit(f[j])) j++;
                if (j < f.Length && f[j] == '%') { if (first < 0) first = i; lastEnd = j + 1; i = j; }
            }
        return first < 0 ? f : f[..first] + f[lastEnd..];
    }

    /// <summary>"%1%.%2%" (a level's number between percent signs) as Word's "%1.%2"; a lone percent sign stays.</summary>
    internal static string LabelFromListFormat(string f)
    {
        var sb = new StringBuilder(f.Length);
        for (int i = 0; i < f.Length; i++)
        {
            if (f[i] == '%' && i + 2 < f.Length && f[i + 1] is >= '1' and <= '9' && f[i + 2] == '%')
            {
                sb.Append('%').Append(f[i + 1]);
                i += 2;
                continue;
            }
            if (f[i] == '%' && i + 3 < f.Length && f[i + 1] == '1' && f[i + 2] == '0' && f[i + 3] == '%') { i += 3; continue; } // level 10: Word has nine
            sb.Append(f[i]);
        }
        return sb.ToString();
    }

    /// <summary>ODF number formats (style:num-format) with a Word equivalent.</summary>
    private static NumberFormat? ListNumberFormat(string f) => f switch
    {
        "1" => NumberFormat.Decimal,
        "a" => NumberFormat.LowerLetter,
        "A" => NumberFormat.UpperLetter,
        "i" => NumberFormat.LowerRoman,
        "I" => NumberFormat.UpperRoman,
        "01, 02, 03, ..." => NumberFormat.DecimalZero,
        "1st, 2nd, 3rd, ..." => NumberFormat.Ordinal,
        "One, Two, Three, ..." => NumberFormat.CardinalText,
        "First, Second, Third, ..." => NumberFormat.OrdinalText,
        "①, ②, ③, ..." => NumberFormat.DecimalEnclosedCircle,
        "１, ２, ３, ..." => NumberFormat.DecimalFullWidth,
        _ => null,
    };

    private void ConfigureLevel(NumberingLevel lv, XElement e, int level, OdfScope scope)
    {
        var kind = e.Name.LocalName;
        if (kind is "list-level-style-number" or "outline-level-style")
        {
            var nf = (string?)e.Attribute(OdfNs.Style + "num-format");
            if (string.IsNullOrEmpty(nf)) lv.Format = NumberFormat.None;
            else if (ListNumberFormat(nf) is { } known) lv.Format = known;
            else if (nf.EndsWith(", ...", StringComparison.Ordinal))
            {
                // A sample sequence ("001, 002, 003, ...", "௧, ௨, ௩, ..."): Word's custom number format, written as given.
                lv.Format = NumberFormat.Custom;
                lv.CustomFormat = nf;
            }
            else lv.Format = NumberFormat.Decimal;
            lv.Start = Math.Max(0, OdfValues.Int((string?)e.Attribute(OdfNs.Text + "start-value")) ?? 1);
            int display = Math.Clamp(OdfValues.Int((string?)e.Attribute(OdfNs.Text + "display-levels")) ?? 1, 1, level + 1);
            var sb = new StringBuilder((string?)e.Attribute(OdfNs.Style + "num-prefix") ?? "");
            if (lv.Format != NumberFormat.None)
                for (int k = level - display + 1; k <= level; k++)
                {
                    sb.Append('%').Append((char)('1' + k));
                    if (k < level) sb.Append('.');
                }
            sb.Append((string?)e.Attribute(OdfNs.Style + "num-suffix") ?? "");
            lv.Text = sb.ToString();
            // ODF 1.4 (and LibreOffice's extension before it) states the whole label: "%1%.%2%" with each level's number.
            if (((string?)e.Attribute(OdfNs.Style + "num-list-format") ?? (string?)e.Attribute(OdfNs.LoExt + "num-list-format")) is { } listFormat)
                lv.Text = lv.Format == NumberFormat.None ? AroundPlaceholders(listFormat) : LabelFromListFormat(listFormat);
            if (((string?)e.Attribute(OdfNs.Style + "is-legal") ?? (string?)e.Attribute(OdfNs.LoExt + "is-legal")) == "true") lv.IsLegal = true;
        }
        else
        {
            lv.Format = NumberFormat.Bullet;
            var bullet = kind == "list-level-style-bullet" ? (string?)e.Attribute(OdfNs.Text + "bullet-char") : null;
            lv.Text = string.IsNullOrEmpty(bullet) ? "•" : bullet;
            lv.Start = null;
        }
        if (_st.Named("text", (string?)e.Attribute(OdfNs.Text + "style-name"))?.DocsId is { } cs) lv.RunStyleId = cs;
        if (e.Element(OdfNs.Style + "text-properties") is { } tp)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var a in tp.Attributes()) if (!a.IsNamespaceDeclaration) d[OdfNs.Key(a.Name)] = a.Value;
            d.Remove("fo:font-size"); // a bullet's relative size; percentages have no base here
            if (_st.ToTextFormat(d) is { } rf) lv.RunFormat = rf;
        }

        var props = e.Element(OdfNs.Style + "list-level-properties");
        if (props is null) return;
        if ((string?)props.Attribute(OdfNs.Fo + "text-align") is { } ta)
            lv.Alignment = ta switch { "center" => ListLabelAlignment.Center, "end" or "right" => ListLabelAlignment.Right, _ => ListLabelAlignment.Left };
        if ((string?)props.Attribute(OdfNs.Text + "list-level-position-and-space-mode") == "label-alignment"
            && props.Element(OdfNs.Style + "list-level-label-alignment") is { } la)
        {
            lv.Suffix = (string?)la.Attribute(OdfNs.Text + "label-followed-by") switch { "space" => ListSuffix.Space, "nothing" => ListSuffix.Nothing, _ => ListSuffix.Tab };
            if (OdfValues.Length((string?)la.Attribute(OdfNs.Fo + "margin-left")) is double ml) lv.ParagraphFormat.IndentLeftPt = ml;
            if (OdfValues.Length((string?)la.Attribute(OdfNs.Fo + "text-indent")) is double ti)
            {
                if (ti < 0) lv.ParagraphFormat.HangingIndentPt = -ti;
                else lv.ParagraphFormat.FirstLineIndentPt = ti;
            }
            if (lv.Suffix == ListSuffix.Tab && OdfValues.Length((string?)la.Attribute(OdfNs.Text + "list-tab-stop-position")) is double tab
                && Math.Abs(tab - (lv.ParagraphFormat.IndentLeftPt ?? 0)) > 0.01)
                lv.ParagraphFormat.TabStops.Add(new TabStop(Math.Clamp(tab, 0, OdfValues.MaxPt), TabAlignment.Number));
        }
        else
        {
            // ODF 1.1 positioning: space before the label, the label's minimum width, then the text.
            double before = OdfValues.Length((string?)props.Attribute(OdfNs.Text + "space-before")) ?? 0;
            double width = OdfValues.Length((string?)props.Attribute(OdfNs.Text + "min-label-width")) ?? 0;
            lv.ParagraphFormat.IndentLeftPt = Math.Max(0, before + width);
            if (width > 0) lv.ParagraphFormat.HangingIndentPt = width;
            lv.Suffix = ListSuffix.Tab;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using Chuvadi.Markup.Html;

namespace Chuvadi.Markup.Css
{
    /// <summary>
    /// G-CSS (Markup 2.2.0, D-580): matches parsed selectors against Markup's HTML tree, written from Selectors Level 4
    /// (§5-§15), HTML §4.16 (pseudo-classes) and HTML §4.10 (form controls, constraint validation), as for a static page:
    /// no user has hovered, focused, typed or played anything. Complex selectors are matched right to left, with a memo of
    /// (compound, element) results so descendant and sibling walks never repeat; nothing recurses on the tree's depth.
    /// One match call keeps its own caches, so a tree changed between calls is never matched against stale data.
    /// </summary>
    internal sealed class CssSelectorMatcher
    {
        private const string HtmlNs = "http://www.w3.org/1999/xhtml";
        private const string SvgNs = "http://www.w3.org/2000/svg";
        private const string MathNs = "http://www.w3.org/1998/Math/MathML";

        private readonly CssMatchOptions _o;
        private readonly CancellationToken _ct;
        private Dictionary<(CssSelector, int, HtmlElement), bool>? _memo;
        private Dictionary<(CssSelector, HtmlElement), bool>? _hasMemo;
        private int _poll;

        internal CssSelectorMatcher(CssMatchOptions? options)
        {
            _o = options ?? new CssMatchOptions();
            _ct = _o.CancellationToken;
        }

        private void Tick()
        {
            if ((++_poll & 1023) == 0) _ct.ThrowIfCancellationRequested();
        }

        // ------------------------------------------------------------------ lists and complex selectors

        public bool MatchesList(CssSelectorList list, HtmlElement e)
        {
            foreach (var s in list.Items) if (MatchesComplex(s, e)) return true;
            return false;
        }

        public bool MatchesComplex(CssSelector s, HtmlElement e) => MatchFrom(s, s.Compounds.Count - 1, e, null);

        /// <summary>
        /// True if compounds[0..index] match with compounds[index] on <paramref name="e"/>. For a relative selector in
        /// :has(), <paramref name="anchor"/> is the :has element, which the leading combinator must reach.
        /// </summary>
        private bool MatchFrom(CssSelector s, int index, HtmlElement e, HtmlElement? anchor)
        {
            Tick();
            if (!MatchesCompound(s.Compounds[index], e)) return false;
            if (index == 0) return MatchLeading(s, e, anchor);
            var comb = s.Combinators[index - 1];
            switch (comb)
            {
                case CssCombinator.Child:
                    return ParentElement(e) is HtmlElement p && Memo(s, index - 1, p, anchor);
                case CssCombinator.NextSibling:
                    return PreviousElement(e) is HtmlElement prev && Memo(s, index - 1, prev, anchor);
                case CssCombinator.Descendant:
                    for (var a = ParentElement(e); a is not null; a = ParentElement(a))
                    {
                        if (anchor is not null && ReferenceEquals(a, anchor)) return false;
                        if (Memo(s, index - 1, a, anchor)) return true;
                    }
                    return false;
                default:
                    for (var b = PreviousElement(e); b is not null; b = PreviousElement(b))
                        if (Memo(s, index - 1, b, anchor)) return true;
                    return false;
            }
        }

        private bool Memo(CssSelector s, int index, HtmlElement e, HtmlElement? anchor)
        {
            // anchored (relative) matches are cached by the :has memo instead
            if (anchor is not null) return MatchFrom(s, index, e, anchor);
            _memo ??= new Dictionary<(CssSelector, int, HtmlElement), bool>();
            if (_memo.TryGetValue((s, index, e), out bool r)) return r;
            r = MatchFrom(s, index, e, null);
            _memo[(s, index, e)] = r;
            return r;
        }

        /// <summary>The leftmost compound matched on <paramref name="e"/>: check the leading combinator, if any.</summary>
        private bool MatchLeading(CssSelector s, HtmlElement e, HtmlElement? anchor)
        {
            if (s.Leading is not CssCombinator lead) return true;
            if (s.IsInHas)
            {
                if (anchor is null) return false;
                return Related(anchor, e, lead);
            }
            // a nested relative selector: "& <lead> ..." with & = the parent list
            var parent = s.ImpliedParent;
            if (parent is null) return false;
            switch (lead)
            {
                case CssCombinator.Child:
                    return ParentElement(e) is HtmlElement p && MatchesList(parent, p);
                case CssCombinator.NextSibling:
                    return PreviousElement(e) is HtmlElement prev && MatchesList(parent, prev);
                case CssCombinator.Descendant:
                    for (var a = ParentElement(e); a is not null; a = ParentElement(a)) if (MatchesList(parent, a)) return true;
                    return false;
                default:
                    for (var b = PreviousElement(e); b is not null; b = PreviousElement(b)) if (MatchesList(parent, b)) return true;
                    return false;
            }
        }

        /// <summary>True when <paramref name="right"/> stands in relation <paramref name="c"/> to <paramref name="left"/>.</summary>
        private static bool Related(HtmlElement left, HtmlElement right, CssCombinator c)
        {
            switch (c)
            {
                case CssCombinator.Child: return ReferenceEquals(right.Parent, left);
                case CssCombinator.NextSibling: return ReferenceEquals(PreviousElement(right), left);
                case CssCombinator.Descendant:
                    for (var a = right.Parent; a is not null; a = a.Parent) if (ReferenceEquals(a, left)) return true;
                    return false;
                default:
                    for (var b = PreviousElement(right); b is not null; b = PreviousElement(b)) if (ReferenceEquals(b, left)) return true;
                    return false;
            }
        }

        // ------------------------------------------------------------------ :has() (Selectors 4 §4.5)

        private bool Has(CssSelectorList list, HtmlElement anchor)
        {
            foreach (var rel in list.Items) if (HasOne(rel, anchor)) return true;
            return false;
        }

        private bool HasOne(CssSelector rel, HtmlElement anchor)
        {
            _hasMemo ??= new Dictionary<(CssSelector, HtmlElement), bool>();
            if (_hasMemo.TryGetValue((rel, anchor), out bool cached)) return cached;
            bool found = false;
            var lead = rel.Leading ?? CssCombinator.Descendant;
            // every candidate lies in the anchor's subtree (descendant, child) or in its following siblings' subtrees
            if (lead is CssCombinator.Descendant or CssCombinator.Child)
            {
                found = AnyInSubtree(rel, anchor, anchor, includeRoot: false);
            }
            else
            {
                for (var sib = NextElement(anchor); sib is not null && !found; sib = NextElement(sib))
                {
                    found = AnyInSubtree(rel, sib, anchor, includeRoot: true);
                    if (lead == CssCombinator.NextSibling && !RelHasLaterSteps(rel)) break;
                }
            }
            _hasMemo[(rel, anchor)] = found;
            return found;
        }

        // a ":has(+ x)" with no further combinators can only match the next sibling itself
        private static bool RelHasLaterSteps(CssSelector rel) => rel.Combinators.Count > 0;

        /// <summary>
        /// True when an element in <paramref name="root"/>'s subtree (with <paramref name="root"/> itself when
        /// <paramref name="includeRoot"/>) matches <paramref name="rel"/> anchored at <paramref name="anchor"/>. An
        /// iterative pre-order walk, so a deep tree can't overflow the stack. Template content is a separate fragment, not
        /// children, so it is never walked.
        /// </summary>
        private bool AnyInSubtree(CssSelector rel, HtmlElement root, HtmlElement anchor, bool includeRoot)
        {
            HtmlNode n = root;
            while (true)
            {
                Tick();
                if ((includeRoot || !ReferenceEquals(n, root)) && n is HtmlElement el && MatchFrom(rel, rel.Compounds.Count - 1, el, anchor))
                    return true;
                if (n.FirstChild is not null)
                {
                    n = n.FirstChild;
                    continue;
                }
                while (!ReferenceEquals(n, root) && n.NextSibling is null) n = n.Parent!;
                if (ReferenceEquals(n, root)) return false;
                n = n.NextSibling!;
            }
        }

        // ------------------------------------------------------------------ compounds and simple selectors

        private bool MatchesCompound(CssCompound c, HtmlElement e)
        {
            foreach (var p in c.Parts) if (!MatchesSimple(p, e)) return false;
            return true;
        }

        private bool MatchesSimple(CssSimpleSelector p, HtmlElement e)
        {
            switch (p)
            {
                case CssTypeSelector t: return MatchesType(t, e);
                case CssIdSelector id: return MatchesId(id.Name, e);
                case CssClassSelector cl: return MatchesClass(cl.Name, e);
                case CssAttributeSelector a: return MatchesAttribute(a, e);
                case CssNestingSelector n: return n.Parent is null ? IsScope(e) : MatchesList(n.Parent, e);
                case CssPseudoClassSelector pc: return MatchesPseudoClass(pc, e);
                case CssPseudoElementSelector pe: return MatchesPseudoElement(pe);
            }
            return false;
        }

        private static string NamespaceUrl(HtmlElement e) => e.Namespace switch
        {
            HtmlNamespace.Svg => SvgNs,
            HtmlNamespace.MathML => MathNs,
            _ => HtmlNs,
        };

        private static bool MatchesType(CssTypeSelector t, HtmlElement e)
        {
            switch (t.Mode)
            {
                case CssNamespaceMode.None:
                    return false; // every element in Markup's tree has a namespace
                case CssNamespaceMode.Prefixed:
                    if (!string.Equals(t.NamespaceUrl, NamespaceUrl(e), StringComparison.Ordinal)) return false;
                    break;
                case CssNamespaceMode.Default:
                    if (t.NamespaceUrl is not null && !string.Equals(t.NamespaceUrl, NamespaceUrl(e), StringComparison.Ordinal)) return false;
                    break;
            }
            if (t.LocalName is null) return true;
            // Selectors 4 §5.1 with HTML: for an HTML element the selector's name is compared in ASCII lower case;
            // a foreign element's name is compared as written
            return e.Namespace == HtmlNamespace.Html
                ? string.Equals(AsciiLower(t.LocalName), e.LocalName, StringComparison.Ordinal)
                : string.Equals(t.LocalName, e.LocalName, StringComparison.Ordinal);
        }

        private static bool IsQuirks(HtmlElement e)
        {
            HtmlNode n = e;
            while (n.Parent is not null) n = n.Parent;
            return n is HtmlDocument d && d.QuirksMode == HtmlQuirksMode.Quirks;
        }

        private static bool MatchesId(string name, HtmlElement e)
        {
            string? id = e.GetAttribute("id");
            if (id is null || id.Length == 0) return false;
            return IsQuirks(e) ? AsciiEqualsIgnoreCase(id, name) : string.Equals(id, name, StringComparison.Ordinal);
        }

        private static bool MatchesClass(string name, HtmlElement e)
        {
            string? cls = e.GetAttribute("class");
            if (cls is null) return false;
            bool quirks = IsQuirks(e);
            foreach (var c in SplitWhitespace(cls))
                if (quirks ? AsciiEqualsIgnoreCase(c, name) : string.Equals(c, name, StringComparison.Ordinal)) return true;
            return false;
        }

        // HTML §4.16.2: attribute values compared ASCII case-insensitively on HTML elements, unless the selector says 's'
        private static readonly HashSet<string> s_caseInsensitiveAttributes = new HashSet<string>(StringComparer.Ordinal)
        {
            "accept", "accept-charset", "align", "alink", "axis", "bgcolor", "charset", "checked", "clear", "codetype", "color",
            "compact", "declare", "defer", "dir", "direction", "disabled", "enctype", "face", "frame", "hreflang", "http-equiv",
            "lang", "language", "link", "media", "method", "multiple", "nohref", "noresize", "noshade", "nowrap", "readonly",
            "rel", "rev", "rules", "scope", "scrolling", "selected", "shape", "target", "text", "type", "valign", "valuetype",
            "vlink",
        };

        private static HtmlAttributeNamespace? AttributeNamespace(string? url) => url switch
        {
            "http://www.w3.org/1999/xlink" => HtmlAttributeNamespace.XLink,
            "http://www.w3.org/XML/1998/namespace" => HtmlAttributeNamespace.Xml,
            "http://www.w3.org/2000/xmlns/" => HtmlAttributeNamespace.Xmlns,
            "" => HtmlAttributeNamespace.None,
            _ => null,
        };

        private static bool MatchesAttribute(CssAttributeSelector a, HtmlElement e)
        {
            bool html = e.Namespace == HtmlNamespace.Html;
            string want = html ? AsciiLower(a.LocalName) : a.LocalName;
            foreach (var attr in e.Attributes)
            {
                switch (a.Mode)
                {
                    case CssNamespaceMode.Default:
                    case CssNamespaceMode.None:
                        // no prefix: the attribute's qualified name (an HTML element's attribute names are matched in lower case)
                        if (attr.Namespace != HtmlAttributeNamespace.None) continue;
                        if (!string.Equals(html ? AsciiLower(attr.Name) : attr.Name, want, StringComparison.Ordinal)) continue;
                        break;
                    case CssNamespaceMode.Any:
                        if (!string.Equals(html && attr.Namespace == HtmlAttributeNamespace.None ? AsciiLower(attr.LocalName) : attr.LocalName, want, StringComparison.Ordinal)) continue;
                        break;
                    case CssNamespaceMode.Prefixed:
                        if (AttributeNamespace(a.NamespaceUrl) is not HtmlAttributeNamespace ns || attr.Namespace != ns) continue;
                        if (!string.Equals(attr.LocalName, a.LocalName, StringComparison.Ordinal)) continue;
                        break;
                }
                if (a.Operator == CssAttributeOperator.Exists) return true;
                bool ci = a.Flag == 'i' || (a.Flag != 's' && html && s_caseInsensitiveAttributes.Contains(want));
                if (ValueMatches(a.Operator, attr.Value, a.Value, ci)) return true;
            }
            return false;
        }

        private static bool ValueMatches(CssAttributeOperator op, string v, string w, bool ci)
        {
            var cmp = ci ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (ci && (!IsAscii(v) || !IsAscii(w)))
            {
                // only ASCII letters fold: compare the folded forms ordinally
                v = AsciiLower(v);
                w = AsciiLower(w);
                cmp = StringComparison.Ordinal;
            }
            switch (op)
            {
                case CssAttributeOperator.Equals:
                    return string.Equals(v, w, cmp);
                case CssAttributeOperator.Includes:
                    if (w.Length == 0 || HasWhitespace(w)) return false;
                    foreach (var part in SplitWhitespace(v)) if (string.Equals(part, w, cmp)) return true;
                    return false;
                case CssAttributeOperator.DashMatch:
                    return string.Equals(v, w, cmp) || (v.Length > w.Length && v[w.Length] == '-' && v.StartsWith(w, cmp));
                case CssAttributeOperator.Prefix:
                    return w.Length > 0 && v.StartsWith(w, cmp);
                case CssAttributeOperator.Suffix:
                    return w.Length > 0 && v.EndsWith(w, cmp);
                case CssAttributeOperator.Substring:
                    return w.Length > 0 && v.Contains(w, cmp);
            }
            return false;
        }

        private static bool MatchesPseudoElement(CssPseudoElementSelector pe)
        {
            // Matches tests the originating element. A pseudo-element that needs a shadow tree (::slotted, ::part) or that
            // only a browser engine has (an unknown ::-webkit-*, reported when parsed) never matches.
            if (pe.Name is "slotted" or "part") return false;
            if (pe.Name.StartsWith("-webkit-", StringComparison.Ordinal)) return false;
            return true;
        }

        // ------------------------------------------------------------------ pseudo-classes

        private bool MatchesPseudoClass(CssPseudoClassSelector pc, HtmlElement e)
        {
            switch (pc.Name)
            {
                // logical (§4)
                case "is":
                case "where":
                    return pc.List is not null && MatchesList(pc.List, e);
                case "not":
                    return pc.List is not null && !MatchesList(pc.List, e);
                case "has":
                    return pc.List is not null && Has(pc.List, e);

                // tree-structural (§14)
                case "root": return IsRoot(e);
                case "scope": return IsScope(e);
                case "empty": return IsEmpty(e);
                case "first-child": return PreviousElement(e) is null;
                case "last-child": return NextElement(e) is null;
                case "only-child": return PreviousElement(e) is null && NextElement(e) is null;
                case "first-of-type": return PreviousOfType(e) is null;
                case "last-of-type": return NextOfType(e) is null;
                case "only-of-type": return PreviousOfType(e) is null && NextOfType(e) is null;
                case "nth-child":
                case "nth-last-child":
                case "nth-of-type":
                case "nth-last-of-type":
                    return MatchesNth(pc, e);

                // location (§9)
                case "link":
                case "any-link":
                    return IsLink(e);
                case "visited":
                case "local-link":
                    return false; // no history and no document URL
                case "target":
                    return _o.TargetId is string tid && tid.Length > 0 && string.Equals(e.GetAttribute("id"), tid, StringComparison.Ordinal);
                case "target-within":
                    return _o.TargetId is string tw && tw.Length > 0 && ContainsTarget(e, tw);

                // language and direction (§7)
                case "lang": return MatchesLang(pc, e);
                case "dir":
                {
                    string d = AsciiLower(pc.Ident ?? string.Empty);
                    if (d != "ltr" && d != "rtl") return false;
                    return Directionality(e) == d;
                }

                // input (§13; HTML §4.16.3)
                case "enabled": return IsFormDisableable(e) && !IsActuallyDisabled(e);
                case "disabled": return IsFormDisableable(e) && IsActuallyDisabled(e);
                case "checked": return IsChecked(e);
                case "default": return IsDefault(e);
                case "indeterminate": return IsIndeterminate(e);
                case "required": return IsRequiredCapable(e) && e.HasAttribute("required") && RequiredApplies(e);
                case "optional": return IsRequiredCapable(e) && !(e.HasAttribute("required") && RequiredApplies(e));
                case "read-write": return IsReadWrite(e);
                case "read-only": return !IsReadWrite(e);
                case "placeholder-shown": return IsPlaceholderShown(e);
                case "blank": return IsBlank(e);
                case "valid": return Validity(e) == true;
                case "invalid": return Validity(e) == false;
                case "in-range": return RangeState(e) == true;
                case "out-of-range": return RangeState(e) == false;
                case "user-valid":
                case "user-invalid":
                case "autofill":
                    return false; // no user has touched the form

                // element state (HTML §4.16.3)
                case "defined": return IsDefined(e);
                case "open": return (e.IsHtml("details") || e.IsHtml("dialog")) && e.HasAttribute("open");
                case "closed": return (e.IsHtml("details") || e.IsHtml("dialog")) && !e.HasAttribute("open");
                case "paused": return e.IsHtml("audio") || e.IsHtml("video");
                case "muted": return (e.IsHtml("audio") || e.IsHtml("video")) && e.HasAttribute("muted");

                // a static page has no user or playback state, and Markup's tree has no shadow trees
                case "hover":
                case "active":
                case "focus":
                case "focus-visible":
                case "focus-within":
                case "current":
                case "past":
                case "future":
                case "playing":
                case "seeking":
                case "buffering":
                case "stalled":
                case "volume-locked":
                case "modal":
                case "fullscreen":
                case "picture-in-picture":
                case "popover-open":
                case "host":
                case "host-context":
                    return false;
            }
            return false;
        }

        private static bool IsRoot(HtmlElement e) => e.Parent is HtmlDocument || e.Parent is null;

        private bool IsScope(HtmlElement e) => _o.Scope is HtmlElement s ? ReferenceEquals(s, e) : IsRoot(e);

        private static bool IsEmpty(HtmlElement e)
        {
            for (var c = e.FirstChild; c is not null; c = c.NextSibling)
            {
                if (c is HtmlComment) continue;
                if (c is HtmlText t && t.Data.Length == 0) continue;
                return false;
            }
            return true;
        }

        private static bool IsLink(HtmlElement e) => (e.IsHtml("a") || e.IsHtml("area") || e.IsHtml("link")) && e.HasAttribute("href");

        private static bool ContainsTarget(HtmlElement e, string id)
        {
            if (string.Equals(e.GetAttribute("id"), id, StringComparison.Ordinal)) return true;
            foreach (var d in e.DescendantElements()) if (string.Equals(d.GetAttribute("id"), id, StringComparison.Ordinal)) return true;
            return false;
        }

        private static bool IsDefined(HtmlElement e)
        {
            // an autonomous custom element (an HTML element whose name holds '-') is not defined: there is no registry
            return !(e.Namespace == HtmlNamespace.Html && e.LocalName.IndexOf('-') > 0);
        }

        // ------------------------------------------------------------------ nth (§14.3)

        private bool MatchesNth(CssPseudoClassSelector pc, HtmlElement e)
        {
            bool last = pc.Name.StartsWith("nth-last-", StringComparison.Ordinal);
            bool ofType = pc.Name.EndsWith("-of-type", StringComparison.Ordinal);
            if (pc.List is not null && !MatchesList(pc.List, e)) return false;
            long index = 1;
            for (var s = last ? NextElement(e) : PreviousElement(e); s is not null; s = last ? NextElement(s) : PreviousElement(s))
            {
                Tick();
                if (ofType ? SameType(s, e) : (pc.List is null || MatchesList(pc.List, s))) index++;
            }
            return NthMatches(pc.A, pc.B, index);
        }

        private static bool NthMatches(long a, long b, long index)
        {
            if (a == 0) return index == b;
            long diff = index - b;
            return diff % a == 0 && diff / a >= 0;
        }

        private static bool SameType(HtmlElement x, HtmlElement y) => x.Namespace == y.Namespace && string.Equals(x.LocalName, y.LocalName, StringComparison.Ordinal);

        private static HtmlElement? PreviousOfType(HtmlElement e)
        {
            for (var s = PreviousElement(e); s is not null; s = PreviousElement(s)) if (SameType(s, e)) return s;
            return null;
        }

        private static HtmlElement? NextOfType(HtmlElement e)
        {
            for (var s = NextElement(e); s is not null; s = NextElement(s)) if (SameType(s, e)) return s;
            return null;
        }

        // ------------------------------------------------------------------ :lang (§7.2; RFC 4647 §3.3.2 extended filtering)

        private bool MatchesLang(CssPseudoClassSelector pc, HtmlElement e)
        {
            string? lang = Language(e);
            if (lang is null) return false;
            foreach (var (range, _) in pc.Languages!)
                if (ExtendedFilter(range, lang)) return true;
            return false;
        }

        /// <summary>HTML §3.2.6.2: the nearest xml:lang or (on an HTML element) lang attribute, else the default language.</summary>
        private string? Language(HtmlElement e)
        {
            for (HtmlNode? n = e; n is HtmlElement el; n = n.Parent)
            {
                foreach (var a in el.Attributes)
                    if (a.Namespace == HtmlAttributeNamespace.Xml && a.LocalName == "lang") return a.Value;
                if (el.Namespace == HtmlNamespace.Html && el.GetAttribute("lang") is string l) return l;
            }
            return _o.DefaultLanguage;
        }

        private static bool ExtendedFilter(string range, string tag)
        {
            if (range.Length == 0 || tag.Length == 0) return false;
            var r = range.Split('-');
            var t = tag.Split('-');
            if (r[0] != "*" && !AsciiEqualsIgnoreCase(r[0], t[0])) return false;
            int i = 1, j = 1;
            while (i < r.Length)
            {
                if (r[i] == "*") { i++; continue; }
                if (j >= t.Length) return false;
                if (AsciiEqualsIgnoreCase(r[i], t[j])) { i++; j++; continue; }
                if (t[j].Length == 1) return false;
                j++;
            }
            return true;
        }

        // ------------------------------------------------------------------ directionality (HTML §3.2.6.4)

        private Dictionary<HtmlElement, string>? _dirMemo;

        private string Directionality(HtmlElement e)
        {
            // walk up to the nearest element whose directionality doesn't come from its parent, then fill in downwards
            var chain = new List<HtmlElement>();
            string? dir = null;
            for (HtmlElement? x = e; x is not null; x = ParentElement(x))
            {
                if (_dirMemo is not null && _dirMemo.TryGetValue(x, out var known)) { dir = known; break; }
                string? own = OwnDirectionality(x);
                if (own is not null) { dir = own; _dirMemo ??= new Dictionary<HtmlElement, string>(); _dirMemo[x] = own; break; }
                chain.Add(x);
            }
            dir ??= "ltr";
            _dirMemo ??= new Dictionary<HtmlElement, string>();
            foreach (var x in chain) _dirMemo[x] = dir;
            return dir;
        }

        /// <summary>The element's directionality when it doesn't inherit it, else null.</summary>
        private static string? OwnDirectionality(HtmlElement e)
        {
            string? attr = e.GetAttribute("dir");
            string? d = attr is null ? null : AsciiLower(attr);
            bool isHtml = e.Namespace == HtmlNamespace.Html;
            if (d == "ltr" || d == "rtl") return d;
            if (isHtml && e.LocalName == "input")
            {
                string type = InputType(e);
                if (d == "auto" && type is "text" or "search" or "tel" or "url" or "email")
                    return FirstStrong(e.GetAttribute("value") ?? string.Empty) ?? "ltr";
                if (type == "tel" && d is null) return "ltr";
            }
            if (isHtml && e.LocalName == "textarea" && d == "auto")
                return FirstStrong(e.TextContent) ?? "ltr";
            if (d == "auto" || (isHtml && e.LocalName == "bdi" && d is null))
                return AutoDirectionality(e) ?? "ltr";
            if (ParentElement(e) is null) return "ltr";
            return null;
        }

        /// <summary>The first strong character in the element's text, skipping elements that set their own direction.</summary>
        private static string? AutoDirectionality(HtmlElement root)
        {
            HtmlNode? n = root.FirstChild;
            while (n is not null)
            {
                bool skip = false;
                if (n is HtmlText t)
                {
                    if (FirstStrong(t.Data) is string s) return s;
                }
                else if (n is HtmlElement el)
                {
                    string? dirAttr = el.GetAttribute("dir");
                    skip = (el.Namespace == HtmlNamespace.Html && (el.LocalName is "bdi" or "script" or "style" or "textarea"))
                        || (dirAttr is not null && AsciiLower(dirAttr) is "ltr" or "rtl" or "auto");
                }
                if (!skip && n.FirstChild is not null) { n = n.FirstChild; continue; }
                while (n is not null && n.NextSibling is null)
                {
                    n = n.Parent;
                    if (ReferenceEquals(n, root)) return null;
                }
                if (n is null) return null;
                n = n.NextSibling;
            }
            return null;
        }

        /// <summary>"ltr" or "rtl" for the first character of bidi class L, R or AL, or null.</summary>
        internal static string? FirstStrong(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                int cp = s[i];
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    cp = char.ConvertToUtf32(s[i], s[i + 1]);
                    i++;
                }
                if (IsRightToLeft(cp)) return "rtl";
                if (IsLeftToRightLetter(cp)) return "ltr";
            }
            return null;
        }

        // Bidi classes R and AL, as ranges from the Unicode Character Database's DerivedBidiClass.txt (the default R and
        // AL blocks and the assigned R/AL letters in them); marks and digits inside them (NSM, AN, EN) are excluded below.
        private static readonly (int Lo, int Hi)[] s_rtl =
        {
            (0x0590, 0x05FF), (0x0600, 0x07BF), (0x07C0, 0x085F), (0x0860, 0x08FF), (0xFB1D, 0xFDFF), (0xFE70, 0xFEFF),
            (0x10800, 0x10FFF), (0x1E800, 0x1EFFF),
        };

        private static bool IsRightToLeft(int cp)
        {
            foreach (var (lo, hi) in s_rtl)
            {
                if (cp < lo || cp > hi) continue;
                // within these blocks only letters (and the R/AL punctuation like U+05BE, U+05C0, U+05C3, U+05C6, U+061B,
                // U+061F, U+06D4) are strong; marks, digits and other neutrals are not
                var cat = CharUnicodeInfo.GetUnicodeCategory(cp);
                return cat is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                        or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter
                    || cp is 0x05BE or 0x05C0 or 0x05C3 or 0x05C6 or 0x061B or 0x061C or 0x061F or 0x06D4 or 0x0608 or 0x060B or 0x060D;
            }
            return false;
        }

        private static bool IsLeftToRightLetter(int cp)
        {
            // bidi class L is mostly letters outside the RTL blocks; letters in Unicode's LTR scripts are all class L
            var cat = CharUnicodeInfo.GetUnicodeCategory(cp);
            if (cat is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.LetterNumber)
                return true;
            return false;
        }

        // ------------------------------------------------------------------ form controls (HTML §4.10, §4.16.3)

        private static readonly HashSet<string> s_inputTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "hidden", "text", "search", "tel", "url", "email", "password", "date", "month", "week", "time", "datetime-local",
            "number", "range", "color", "checkbox", "radio", "file", "submit", "image", "reset", "button",
        };

        /// <summary>The input's type state: the type attribute in lower case when it is a known type, else "text".</summary>
        private static string InputType(HtmlElement e)
        {
            string? t = e.GetAttribute("type");
            if (t is null) return "text";
            t = AsciiLower(t);
            return s_inputTypes.Contains(t) ? t : "text";
        }

        private static bool IsInput(HtmlElement e, out string type)
        {
            type = string.Empty;
            if (!e.IsHtml("input")) return false;
            type = InputType(e);
            return true;
        }

        /// <summary>Elements :enabled and :disabled apply to (HTML §4.16.3).</summary>
        private static bool IsFormDisableable(HtmlElement e)
            => e.Namespace == HtmlNamespace.Html && e.LocalName is "button" or "input" or "select" or "textarea" or "optgroup" or "option" or "fieldset";

        /// <summary>HTML §4.10.18.5 and §4.10.10: "actually disabled".</summary>
        private static bool IsActuallyDisabled(HtmlElement e)
        {
            switch (e.LocalName)
            {
                case "optgroup":
                    return e.HasAttribute("disabled");
                case "option":
                    return e.HasAttribute("disabled") || (ParentElement(e) is HtmlElement og && og.IsHtml("optgroup") && og.HasAttribute("disabled"));
                default:
                    return e.HasAttribute("disabled") || InDisabledFieldset(e);
            }
        }

        /// <summary>A descendant of a disabled fieldset, other than inside that fieldset's first legend child.</summary>
        private static bool InDisabledFieldset(HtmlElement e)
        {
            HtmlElement child = e;
            for (var a = ParentElement(e); a is not null; child = a, a = ParentElement(a))
            {
                if (!a.IsHtml("fieldset") || !a.HasAttribute("disabled")) continue;
                if (child.IsHtml("legend") && ReferenceEquals(FirstLegend(a), child)) continue;
                return true;
            }
            return false;
        }

        private static HtmlElement? FirstLegend(HtmlElement fieldset)
        {
            for (var c = fieldset.FirstChild; c is not null; c = c.NextSibling) if (c is HtmlElement el && el.IsHtml("legend")) return el;
            return null;
        }

        /// <summary>HTML §4.10.17.3: the form owner (the form attribute's form, else the nearest ancestor form).</summary>
        private static HtmlElement? FormOwner(HtmlElement e)
        {
            if (e.GetAttribute("form") is string formId)
            {
                if (formId.Length == 0) return null;
                var root = Root(e);
                foreach (var d in root.DescendantElements())
                    if (string.Equals(d.GetAttribute("id"), formId, StringComparison.Ordinal)) return d.IsHtml("form") ? d : null;
                return null;
            }
            for (var a = ParentElement(e); a is not null; a = ParentElement(a)) if (a.IsHtml("form")) return a;
            return null;
        }

        private static HtmlNode Root(HtmlNode e)
        {
            var n = e;
            while (n.Parent is not null) n = n.Parent;
            return n;
        }

        private bool IsChecked(HtmlElement e)
        {
            if (IsInput(e, out var type))
            {
                if (type == "checkbox") return e.HasAttribute("checked");
                if (type == "radio") return RadioChecked(e);
                return false;
            }
            if (e.IsHtml("option")) return OptionSelected(e);
            return false;
        }

        /// <summary>
        /// HTML §4.10.5.1.18: when a radio button's checkedness becomes true, the others in its group become false, so of
        /// the checked radios in a group (as parsed, in tree order) the last one is checked.
        /// </summary>
        private static bool RadioChecked(HtmlElement e)
        {
            if (!e.HasAttribute("checked")) return false;
            foreach (var other in RadioGroup(e))
            {
                if (ReferenceEquals(other, e)) continue;
                if (other.HasAttribute("checked") && IsAfter(other, e)) return false;
            }
            return true;
        }

        private static bool IsAfter(HtmlElement a, HtmlElement b)
        {
            // true when a comes after b in tree order
            foreach (var d in Root(b) is HtmlNode r ? r.DescendantElements() : Array.Empty<HtmlElement>())
            {
                if (ReferenceEquals(d, b)) return true;
                if (ReferenceEquals(d, a)) return false;
            }
            return false;
        }

        /// <summary>HTML §4.10.5.1.18: radios with the same form owner and the same non-empty name, in the same tree.</summary>
        private static List<HtmlElement> RadioGroup(HtmlElement e)
        {
            var group = new List<HtmlElement>();
            string? name = e.GetAttribute("name");
            if (string.IsNullOrEmpty(name)) { group.Add(e); return group; }
            var owner = FormOwner(e);
            foreach (var d in Root(e).DescendantElements())
            {
                if (!IsInput(d, out var t) || t != "radio") continue;
                if (!string.Equals(d.GetAttribute("name"), name, StringComparison.Ordinal)) continue;
                if (!ReferenceEquals(FormOwner(d), owner)) continue;
                group.Add(d);
            }
            return group;
        }

        /// <summary>The select element an option belongs to (its parent, or its optgroup's parent), or null.</summary>
        private static HtmlElement? OptionSelect(HtmlElement option)
        {
            var p = ParentElement(option);
            if (p is null) return null;
            if (p.IsHtml("select")) return p;
            if (p.IsHtml("optgroup") && ParentElement(p) is HtmlElement s && s.IsHtml("select")) return s;
            return null;
        }

        private static List<HtmlElement> ListOfOptions(HtmlElement select)
        {
            var list = new List<HtmlElement>();
            for (var c = select.FirstChild; c is not null; c = c.NextSibling)
            {
                if (c is not HtmlElement el) continue;
                if (el.IsHtml("option")) list.Add(el);
                else if (el.IsHtml("optgroup"))
                    for (var g = el.FirstChild; g is not null; g = g.NextSibling)
                        if (g is HtmlElement o && o.IsHtml("option")) list.Add(o);
            }
            return list;
        }

        private static int DisplaySize(HtmlElement select)
        {
            if (select.GetAttribute("size") is string s && int.TryParse(s.Trim(' ', '\t', '\n', '\f', '\r'), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0) return n;
            return select.HasAttribute("multiple") ? 4 : 1;
        }

        /// <summary>HTML §4.10.7's selectedness setting algorithm, applied to the options as parsed.</summary>
        private static bool OptionSelected(HtmlElement option)
        {
            var select = OptionSelect(option);
            if (select is null || select.HasAttribute("multiple")) return option.HasAttribute("selected");
            var options = ListOfOptions(select);
            HtmlElement? lastSelected = null;
            foreach (var o in options) if (o.HasAttribute("selected")) lastSelected = o;
            if (lastSelected is not null) return ReferenceEquals(lastSelected, option);
            if (DisplaySize(select) != 1) return false;
            foreach (var o in options) if (!IsActuallyDisabled(o)) return ReferenceEquals(o, option);
            return false;
        }

        private static bool IsDefault(HtmlElement e)
        {
            if (IsInput(e, out var type))
            {
                if (type is "checkbox" or "radio") return e.HasAttribute("checked");
                if (type is "submit" or "image") return IsDefaultButton(e);
                return false;
            }
            if (e.IsHtml("button")) return ButtonType(e) == "submit" && IsDefaultButton(e);
            if (e.IsHtml("option")) return e.HasAttribute("selected");
            return false;
        }

        private static string ButtonType(HtmlElement button)
        {
            string t = AsciiLower(button.GetAttribute("type") ?? string.Empty);
            return t is "reset" or "button" ? t : "submit";
        }

        private static bool IsSubmitButton(HtmlElement e)
        {
            if (e.IsHtml("button")) return ButtonType(e) == "submit";
            return IsInput(e, out var t) && t is "submit" or "image";
        }

        /// <summary>HTML §4.10.21.2: the first submit button in tree order whose form owner is the form.</summary>
        private static bool IsDefaultButton(HtmlElement e)
        {
            var form = FormOwner(e);
            if (form is null) return false;
            foreach (var d in Root(e).DescendantElements())
                if (IsSubmitButton(d) && ReferenceEquals(FormOwner(d), form)) return ReferenceEquals(d, e);
            return false;
        }

        private static bool IsIndeterminate(HtmlElement e)
        {
            if (IsInput(e, out var type) && type == "radio")
            {
                foreach (var r in RadioGroup(e)) if (RadioChecked(r)) return false;
                return true;
            }
            if (e.IsHtml("progress")) return !e.HasAttribute("value");
            return false; // a checkbox's indeterminate state is only set by script
        }

        private static bool IsRequiredCapable(HtmlElement e)
            => e.Namespace == HtmlNamespace.Html && e.LocalName is "input" or "select" or "textarea";

        /// <summary>The required attribute does not apply to these input types (HTML §4.10.5.3.4).</summary>
        private static bool RequiredApplies(HtmlElement e)
            => !IsInput(e, out var t) || t is not ("hidden" or "range" or "color" or "submit" or "image" or "reset" or "button");

        private static bool ReadonlyApplies(string type)
            => type is "text" or "search" or "url" or "tel" or "email" or "password" or "date" or "month" or "week" or "time" or "datetime-local" or "number";

        private static bool IsReadWrite(HtmlElement e)
        {
            if (IsInput(e, out var type))
                return ReadonlyApplies(type) && !e.HasAttribute("readonly") && !IsActuallyDisabled(e);
            if (e.IsHtml("textarea"))
                return !e.HasAttribute("readonly") && !IsActuallyDisabled(e);
            return IsEditable(e);
        }

        /// <summary>HTML §6.8.1: an editing host, or inside one with no contenteditable="false" in between.</summary>
        private static bool IsEditable(HtmlElement e)
        {
            for (HtmlElement? x = e; x is not null; x = ParentElement(x))
            {
                if (x.Namespace != HtmlNamespace.Html) continue;
                if (x.GetAttribute("contenteditable") is string ce)
                {
                    string v = AsciiLower(ce);
                    if (v is "" or "true" or "plaintext-only") return true;
                    if (v == "false") return false;
                }
            }
            return false;
        }

        private static bool PlaceholderApplies(string type)
            => type is "text" or "search" or "url" or "tel" or "email" or "password" or "number";

        private static bool IsPlaceholderShown(HtmlElement e)
        {
            if (!e.HasAttribute("placeholder")) return false;
            if (IsInput(e, out var type)) return PlaceholderApplies(type) && InputValue(e, type).Length == 0;
            if (e.IsHtml("textarea")) return e.TextContent.Length == 0;
            return false;
        }

        private static bool IsBlank(HtmlElement e)
        {
            if (IsInput(e, out var type)) return PlaceholderApplies(type) && InputValue(e, type).Length == 0;
            if (e.IsHtml("textarea")) return e.TextContent.Length == 0;
            return false;
        }

        // ------------------------------------------------------------------ input values (HTML §4.10.5.1: value sanitization)

        private static readonly char[] s_ws = { ' ', '\t', '\n', '\f', '\r' };

        /// <summary>The input's value as a page shows it before any user input: the value attribute, sanitized for its type.</summary>
        private static string InputValue(HtmlElement e, string type)
        {
            string v = e.GetAttribute("value") ?? string.Empty;
            switch (type)
            {
                case "text":
                case "search":
                case "tel":
                case "password":
                    return v.Replace("\r", string.Empty).Replace("\n", string.Empty);
                case "url":
                    return v.Replace("\r", string.Empty).Replace("\n", string.Empty).Trim(s_ws);
                case "email":
                    if (e.HasAttribute("multiple"))
                    {
                        var parts = v.Split(',');
                        for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim(s_ws);
                        return string.Join(",", parts);
                    }
                    return v.Replace("\r", string.Empty).Replace("\n", string.Empty).Trim(s_ws);
                case "number":
                    return ParseFloat(v) is null ? string.Empty : v;
                case "date": return ParseDate(v) is null ? string.Empty : v;
                case "month": return ParseMonth(v) is null ? string.Empty : v;
                case "week": return ParseWeek(v) is null ? string.Empty : v;
                case "time": return ParseTime(v) is null ? string.Empty : v;
                case "datetime-local": return ParseDateTimeLocal(v) is null ? string.Empty : v;
                default:
                    return v;
            }
        }

        // ------------------------------------------------------------------ constraint validation (HTML §4.10.21)

        /// <summary>
        /// :valid is true, :invalid is false, neither is null. Form controls that are candidates for constraint validation
        /// use their static validity; a form is invalid when a control it owns is; a fieldset when a descendant control is.
        /// </summary>
        private bool? Validity(HtmlElement e)
        {
            if (e.IsHtml("form"))
            {
                foreach (var d in Root(e).DescendantElements())
                    if (IsCandidate(d) && ReferenceEquals(FormOwner(d), e) && !SatisfiesConstraints(d)) return false;
                return true;
            }
            if (e.IsHtml("fieldset"))
            {
                foreach (var d in e.DescendantElements())
                    if (IsCandidate(d) && !SatisfiesConstraints(d)) return false;
                return true;
            }
            if (!IsCandidate(e)) return null;
            return SatisfiesConstraints(e);
        }

        /// <summary>HTML §4.10.21.1: submittable elements that are not barred from constraint validation.</summary>
        private static bool IsCandidate(HtmlElement e)
        {
            if (e.Namespace != HtmlNamespace.Html) return false;
            switch (e.LocalName)
            {
                case "input":
                {
                    string t = InputType(e);
                    if (t is "hidden" or "reset" or "button") return false;
                    if (ReadonlyApplies(t) && e.HasAttribute("readonly")) return false;
                    break;
                }
                case "button":
                    if (ButtonType(e) != "submit") return false;
                    break;
                case "textarea":
                    if (e.HasAttribute("readonly")) return false;
                    break;
                case "select":
                    break;
                default:
                    return false; // object and output are never candidates; fieldset and form are handled apart
            }
            if (IsActuallyDisabled(e)) return false;
            for (var a = ParentElement(e); a is not null; a = ParentElement(a)) if (a.IsHtml("datalist")) return false;
            return true;
        }

        private bool SatisfiesConstraints(HtmlElement e)
        {
            switch (e.LocalName)
            {
                case "button":
                    return true;
                case "textarea":
                    // tooLong/tooShort apply only to a value the user changed (§4.10.11); only valueMissing remains
                    return !(e.HasAttribute("required") && e.TextContent.Length == 0);
                case "select":
                    return !SelectValueMissing(e);
                case "input":
                    return InputSatisfies(e, InputType(e));
            }
            return true;
        }

        private static bool SelectValueMissing(HtmlElement select)
        {
            if (!select.HasAttribute("required")) return false;
            var options = ListOfOptions(select);
            HtmlElement? placeholder = null;
            if (!select.HasAttribute("multiple") && DisplaySize(select) == 1 && options.Count > 0
                && ReferenceEquals(ParentElement(options[0]), select) && OptionValue(options[0]).Length == 0)
                placeholder = options[0];
            foreach (var o in options)
                if (OptionSelected(o) && !ReferenceEquals(o, placeholder)) return false;
            return true;
        }

        private static string OptionValue(HtmlElement option)
            => option.GetAttribute("value") ?? CollapseWhitespace(option.TextContent);

        private static string CollapseWhitespace(string s)
        {
            var parts = s.Split(s_ws, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", parts);
        }

        private bool InputSatisfies(HtmlElement e, string type)
        {
            string value = InputValue(e, type);
            bool required = e.HasAttribute("required") && RequiredApplies(e);
            switch (type)
            {
                case "checkbox":
                    return !(required && !e.HasAttribute("checked"));
                case "radio":
                {
                    var group = RadioGroup(e);
                    bool anyRequired = false, anyChecked = false;
                    foreach (var r in group)
                    {
                        if (r.HasAttribute("required")) anyRequired = true;
                        if (RadioChecked(r)) anyChecked = true;
                    }
                    return !(anyRequired && !anyChecked);
                }
                case "file":
                    return !required; // no file is ever selected on a static page
                case "range":
                case "color":
                case "submit":
                case "image":
                    return true; // range and color values are always sanitized into a valid value
            }
            if (required && value.Length == 0) return false;
            if (value.Length == 0) return true;
            if (type == "email" && !EmailOk(value, e.HasAttribute("multiple"))) return false;
            if (type == "url" && !Uri.TryCreate(value, UriKind.Absolute, out _)) return false;
            if (type is "text" or "search" or "url" or "tel" or "email" or "password" && !PatternOk(e, value)) return false;
            if (RangeLimited(type) && (Underflow(e, type, value) || Overflow(e, type, value) || StepMismatch(e, type, value))) return false;
            return true;
        }

        /// <summary>:in-range true, :out-of-range false, neither null (HTML §4.16.3).</summary>
        private bool? RangeState(HtmlElement e)
        {
            if (!IsInput(e, out var type) || !RangeLimited(type) && type != "range") return null;
            if (!IsCandidate(e)) return null;
            if (type == "range") return true; // its value is clamped into range
            bool hasMin = ParseFor(type, e.GetAttribute("min")) is not null;
            bool hasMax = ParseFor(type, e.GetAttribute("max")) is not null;
            if (!hasMin && !hasMax) return null;
            string value = InputValue(e, type);
            if (value.Length == 0) return true;
            return !(Underflow(e, type, value) || Overflow(e, type, value));
        }

        private static bool RangeLimited(string type)
            => type is "number" or "date" or "month" or "week" or "time" or "datetime-local";

        private static double? ParseFor(string type, string? s)
        {
            if (s is null) return null;
            return type switch
            {
                "number" => ParseFloat(s),
                "date" => ParseDate(s),
                "month" => ParseMonth(s),
                "week" => ParseWeek(s),
                "time" => ParseTime(s),
                "datetime-local" => ParseDateTimeLocal(s),
                _ => null,
            };
        }

        private static bool Underflow(HtmlElement e, string type, string value)
        {
            var v = ParseFor(type, value);
            var min = ParseFor(type, e.GetAttribute("min"));
            var max = ParseFor(type, e.GetAttribute("max"));
            if (v is null || min is null) return false;
            // a time range with max < min is a reversed (wrapping) range: out of range only between max and min
            if (type == "time" && max is not null && max < min) return v > max && v < min;
            return v < min;
        }

        private static bool Overflow(HtmlElement e, string type, string value)
        {
            var v = ParseFor(type, value);
            var min = ParseFor(type, e.GetAttribute("min"));
            var max = ParseFor(type, e.GetAttribute("max"));
            if (v is null || max is null) return false;
            if (type == "time" && min is not null && max < min) return false; // reported once, by Underflow
            return v > max;
        }

        // HTML §4.10.5.4: default step and step scale factor for each type; step base is min, else value attribute, else default
        private static bool StepMismatch(HtmlElement e, string type, string value)
        {
            double defaultStep, scale, defaultBase = 0;
            switch (type)
            {
                case "number": defaultStep = 1; scale = 1; break;
                case "date": defaultStep = 1; scale = 86400000; break;
                case "month": defaultStep = 1; scale = 1; break;
                case "week": defaultStep = 1; scale = 604800000; defaultBase = -259200000; break;
                case "time": defaultStep = 60; scale = 1000; break;
                case "datetime-local": defaultStep = 60; scale = 1000; break;
                default: return false;
            }
            string? stepAttr = e.GetAttribute("step");
            double step = defaultStep;
            if (stepAttr is not null)
            {
                if (AsciiLower(stepAttr.Trim(s_ws)) == "any") return false;
                var parsed = ParseFloat(stepAttr);
                if (parsed is double p && p > 0) step = p;
            }
            double allowed = step * scale;
            double? stepBase = ParseFor(type, e.GetAttribute("min")) ?? ParseFor(type, e.GetAttribute("value")) ?? defaultBase;
            var v = ParseFor(type, value);
            if (v is null) return false;
            double q = (v.Value - stepBase.Value) / allowed;
            return Math.Abs(q - Math.Round(q)) > 1e-9 * Math.Max(1, Math.Abs(q));
        }

        private static readonly Regex s_email = new Regex(
            "^[a-zA-Z0-9.!#$%&'*+/=?^_`{|}~-]+@[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(?:\\.[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)*$",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        /// <summary>HTML §4.10.5.1.5: a valid email address (or, with multiple, a comma-separated list of them).</summary>
        private static bool EmailOk(string value, bool multiple)
        {
            if (!multiple) return s_email.IsMatch(value);
            foreach (var part in value.Split(',')) if (!s_email.IsMatch(part)) return false;
            return true;
        }

        /// <summary>
        /// HTML §4.10.5.3.6: the value must match the pattern attribute as a whole. The pattern is compiled as an ECMAScript
        /// regular expression would be (.NET's ECMAScript option, anchored); a pattern that doesn't compile is ignored, as the
        /// spec says. The 'v' flag's set notation is not in .NET, so a pattern using it doesn't compile and is ignored.
        /// </summary>
        private static bool PatternOk(HtmlElement e, string value)
        {
            if (e.GetAttribute("pattern") is not string pattern) return true;
            Regex re;
            try { re = new Regex("^(?:" + pattern + ")$", RegexOptions.ECMAScript | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)); }
            catch (ArgumentException) { return true; }
            try
            {
                if (e.HasAttribute("multiple") && InputType(e) == "email")
                {
                    foreach (var part in value.Split(',')) if (!re.IsMatch(part)) return false;
                    return true;
                }
                return re.IsMatch(value);
            }
            catch (RegexMatchTimeoutException) { return true; }
        }

        // ------------------------------------------------------------------ microsyntaxes (HTML §2.3.4, §2.3.5)

        /// <summary>HTML §2.3.4.3: a valid floating-point number, or null.</summary>
        internal static double? ParseFloat(string s)
        {
            if (!Regex.IsMatch(s, "^-?(?:[0-9]+(?:\\.[0-9]+)?|\\.[0-9]+)(?:[eE][-+]?[0-9]+)?$", RegexOptions.CultureInvariant)) return null;
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || double.IsInfinity(d)) return null;
            return d;
        }

        private static readonly int[] s_days = { 31, 29, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 };

        private static bool IsLeap(int y) => (y % 4 == 0 && y % 100 != 0) || y % 400 == 0;

        private static int DaysIn(int y, int m) => m == 2 ? (IsLeap(y) ? 29 : 28) : s_days[m - 1];

        /// <summary>Milliseconds from 1970-01-01T00:00Z, proleptic Gregorian (also for years before 1 and after 9999).</summary>
        private static double DayMs(long y, int m, int d)
        {
            // days from civil (Howard Hinnant's well-known formula, from the calendar arithmetic itself)
            long yy = m <= 2 ? y - 1 : y;
            long era = (yy >= 0 ? yy : yy - 399) / 400;
            long yoe = yy - era * 400;
            long doy = (153 * (m + (m > 2 ? -3 : 9)) + 2) / 5 + d - 1;
            long doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
            long days = era * 146097 + doe - 719468;
            return days * 86400000.0;
        }

        private static readonly Regex s_date = new Regex("^([0-9]{4,})-([0-9]{2})-([0-9]{2})$", RegexOptions.CultureInvariant);
        private static readonly Regex s_month = new Regex("^([0-9]{4,})-([0-9]{2})$", RegexOptions.CultureInvariant);
        private static readonly Regex s_week = new Regex("^([0-9]{4,})-W([0-9]{2})$", RegexOptions.CultureInvariant);
        private static readonly Regex s_time = new Regex("^([0-9]{2}):([0-9]{2})(?::([0-9]{2})(?:\\.([0-9]{1,3}))?)?$", RegexOptions.CultureInvariant);

        private static bool YearOk(string s, out long y) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out y) && y > 0;

        internal static double? ParseDate(string s)
        {
            var m = s_date.Match(s);
            if (!m.Success || !YearOk(m.Groups[1].Value, out long y)) return null;
            int mo = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), d = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            if (mo < 1 || mo > 12 || y > int.MaxValue || d < 1 || d > DaysIn((int)y, mo)) return null;
            return DayMs(y, mo, d);
        }

        /// <summary>A month's value is months since January 1970 (HTML §4.10.5.1.9).</summary>
        internal static double? ParseMonth(string s)
        {
            var m = s_month.Match(s);
            if (!m.Success || !YearOk(m.Groups[1].Value, out long y)) return null;
            int mo = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (mo < 1 || mo > 12) return null;
            return (y - 1970) * 12 + (mo - 1);
        }

        internal static double? ParseWeek(string s)
        {
            var m = s_week.Match(s);
            if (!m.Success || !YearOk(m.Groups[1].Value, out long y) || y > int.MaxValue) return null;
            int w = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            // a year has 53 weeks if Jan 1 is a Thursday, or a Wednesday in a leap year (HTML §2.3.5.8)
            int jan1 = DayOfWeek((int)y, 1, 1); // 0 = Monday
            int maxWeek = jan1 == 3 || (jan1 == 2 && IsLeap((int)y)) ? 53 : 52;
            if (w < 1 || w > maxWeek) return null;
            // Monday of week 1: the week holding the year's first Thursday
            double jan1Ms = DayMs(y, 1, 1);
            double week1Monday = jan1 <= 3 ? jan1Ms - jan1 * 86400000.0 : jan1Ms + (7 - jan1) * 86400000.0;
            return week1Monday + (w - 1) * 604800000.0;
        }

        private static int DayOfWeek(int y, int m, int d)
        {
            double days = DayMs(y, m, d) / 86400000.0;
            // 1970-01-01 was a Thursday (3 with Monday = 0)
            long dow = ((long)Math.Floor(days) + 3) % 7;
            return (int)(dow < 0 ? dow + 7 : dow);
        }

        internal static double? ParseTime(string s)
        {
            var m = s_time.Match(s);
            if (!m.Success) return null;
            int h = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), mi = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            int sec = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
            double frac = m.Groups[4].Success ? double.Parse("0." + m.Groups[4].Value, CultureInfo.InvariantCulture) : 0;
            if (h > 23 || mi > 59 || sec > 59) return null;
            return ((h * 60 + mi) * 60 + sec + frac) * 1000;
        }

        internal static double? ParseDateTimeLocal(string s)
        {
            int sep = s.IndexOfAny(new[] { 'T', ' ' });
            if (sep < 0) return null;
            var d = ParseDate(s.Substring(0, sep));
            var t = ParseTime(s.Substring(sep + 1));
            if (d is null || t is null) return null;
            return d + t;
        }

        // ------------------------------------------------------------------ tree helpers

        private static HtmlElement? ParentElement(HtmlElement e) => e.Parent as HtmlElement;

        private static HtmlElement? PreviousElement(HtmlElement e)
        {
            for (var s = e.PreviousSibling; s is not null; s = s.PreviousSibling) if (s is HtmlElement el) return el;
            return null;
        }

        private static HtmlElement? NextElement(HtmlElement e)
        {
            for (var s = e.NextSibling; s is not null; s = s.NextSibling) if (s is HtmlElement el) return el;
            return null;
        }

        // ------------------------------------------------------------------ text helpers

        private static string AsciiLower(string s)
        {
            int i = 0;
            while (i < s.Length && !(s[i] is >= 'A' and <= 'Z')) i++;
            if (i == s.Length) return s;
            var chars = s.ToCharArray();
            for (; i < chars.Length; i++) if (chars[i] is >= 'A' and <= 'Z') chars[i] = (char)(chars[i] + 32);
            return new string(chars);
        }

        private static bool AsciiEqualsIgnoreCase(string a, string b)
            => a.Length == b.Length && string.Equals(AsciiLower(a), AsciiLower(b), StringComparison.Ordinal);

        private static bool IsAscii(string s)
        {
            foreach (char c in s) if (c > 0x7F) return false;
            return true;
        }

        private static bool HasWhitespace(string s) => s.IndexOfAny(s_ws) >= 0;

        private static string[] SplitWhitespace(string s) => s.Split(s_ws, StringSplitOptions.RemoveEmptyEntries);
    }
}

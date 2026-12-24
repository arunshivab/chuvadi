using System;
using System.Collections.Generic;

namespace Chuvadi.Markup.Css
{
    /// <summary>
    /// G-CSS (Markup 2.2.0, D-555/D-569): reads a selector list from CSS component values, as Selectors Level 4 §18 gives
    /// the grammar, with CSS Nesting §3 for <c>&amp;</c> and relative nested selectors, and CSS Syntax 3 §6 for An+B. Any
    /// error makes the whole list invalid (null), except inside the forgiving lists of <c>:is()</c> and <c>:where()</c>,
    /// where an invalid complex selector is dropped. Nothing is changed: names and values are kept as written (escapes
    /// resolved by the tokenizer); only pseudo-class and pseudo-element names are kept in ASCII lower case, as they are
    /// matched without regard to case.
    /// </summary>
    internal sealed class CssSelectorParser
    {
        private static readonly HashSet<string> s_pseudoClasses = new HashSet<string>(StringComparer.Ordinal)
        {
            // tree-structural (§14)
            "root", "empty", "first-child", "last-child", "only-child", "first-of-type", "last-of-type", "only-of-type", "scope",
            // location (§9)
            "link", "any-link", "visited", "local-link", "target", "target-within",
            // user action (§10)
            "hover", "active", "focus", "focus-visible", "focus-within",
            // time-dimensional and resource state (§11, §12)
            "current", "past", "future", "playing", "paused", "seeking", "buffering", "stalled", "muted", "volume-locked",
            // input (§13) and HTML §4.16
            "enabled", "disabled", "read-only", "read-write", "placeholder-shown", "default", "checked", "indeterminate",
            "valid", "invalid", "in-range", "out-of-range", "required", "optional", "user-valid", "user-invalid", "blank", "autofill",
            // element state (HTML §4.16, Fullscreen, Popover)
            "defined", "modal", "fullscreen", "picture-in-picture", "popover-open", "open", "closed",
            // shadow DOM (CSS Scoping)
            "host",
        };

        private static readonly HashSet<string> s_functionalPseudoClasses = new HashSet<string>(StringComparer.Ordinal)
        {
            "is", "where", "not", "has", "nth-child", "nth-last-child", "nth-of-type", "nth-last-of-type", "lang", "dir", "host", "host-context", "current",
        };

        // the user-action pseudo-classes may follow a pseudo-element (§3.6.3)
        private static readonly HashSet<string> s_afterPseudoElement = new HashSet<string>(StringComparer.Ordinal)
        {
            "hover", "active", "focus", "focus-visible", "focus-within",
        };

        private static readonly HashSet<string> s_pseudoElements = new HashSet<string>(StringComparer.Ordinal)
        {
            "before", "after", "first-line", "first-letter", "marker", "placeholder", "selection", "backdrop",
            "file-selector-button", "target-text", "spelling-error", "grammar-error", "cue", "cue-region", "details-content",
        };

        // the four pseudo-elements CSS 2 wrote with one colon (§3.6.2)
        private static readonly HashSet<string> s_legacyPseudoElements = new HashSet<string>(StringComparer.Ordinal)
        {
            "before", "after", "first-line", "first-letter",
        };

        private readonly CssSelectorParseOptions _o;
        private int _depth;

        private CssSelectorParser(CssSelectorParseOptions options) => _o = options;

        public static CssSelectorList? ParseList(IReadOnlyList<CssComponentValue> values, CssSelectorParseOptions options)
            => new CssSelectorParser(options).List(values, Kind.Top, inHas: false);

        private enum Kind
        {
            /// <summary>A style rule's list: relative selectors only when nested (a parent is given).</summary>
            Top,
            /// <summary>:not() and nth-child's "of S": complex selectors, no pseudo-elements.</summary>
            Inner,
            /// <summary>:is() and :where(): forgiving; invalid entries are dropped.</summary>
            Forgiving,
            /// <summary>:has(): relative selectors.</summary>
            Relative,
        }

        // ------------------------------------------------------------------ lists

        private CssSelectorList? List(IReadOnlyList<CssComponentValue> values, Kind kind, bool inHas)
        {
            if (++_depth > _o.Limits.MaxNestingDepth) { _depth--; return null; }
            try
            {
                var list = new CssSelectorList();
                foreach (var part in SplitOnCommas(values))
                {
                    var sel = Complex(part, kind, inHas);
                    if (sel is null)
                    {
                        if (kind == Kind.Forgiving) continue;
                        return null;
                    }
                    list.Items.Add(sel);
                }
                if (list.Count == 0 && kind != Kind.Forgiving) return null;
                return list;
            }
            finally
            {
                _depth--;
            }
        }

        private static List<List<CssComponentValue>> SplitOnCommas(IReadOnlyList<CssComponentValue> values)
        {
            var parts = new List<List<CssComponentValue>>();
            var current = new List<CssComponentValue>();
            foreach (var v in values)
            {
                if (v is CssToken { Type: CssTokenType.Comma })
                {
                    parts.Add(current);
                    current = new List<CssComponentValue>();
                }
                else current.Add(v);
            }
            parts.Add(current);
            // a list that is only whitespace has no entries (":is()"), but "p," has an empty second one
            if (parts.Count == 1 && IsBlank(parts[0])) parts.Clear();
            return parts;
        }

        private static bool IsBlank(List<CssComponentValue> part)
        {
            foreach (var v in part) if (!IsWs(v)) return false;
            return true;
        }

        private static bool IsWs(CssComponentValue v) => v is CssToken { Type: CssTokenType.Whitespace };

        private static bool IsDelim(CssComponentValue? v, char c) => v is CssToken { Type: CssTokenType.Delim } t && t.Value.Length == 1 && t.Value[0] == c;

        private static CssCombinator? CombinatorAt(CssComponentValue? v)
        {
            if (IsDelim(v, '>')) return CssCombinator.Child;
            if (IsDelim(v, '+')) return CssCombinator.NextSibling;
            if (IsDelim(v, '~')) return CssCombinator.SubsequentSibling;
            return null;
        }

        // ------------------------------------------------------------------ complex selectors

        private CssSelector? Complex(List<CssComponentValue> v, Kind kind, bool inHas)
        {
            int i = 0;
            SkipWs(v, ref i);
            var sel = new CssSelector();
            bool nested = kind == Kind.Top && _o.Parent is not null;
            bool relative = kind == Kind.Relative || nested;
            if (CombinatorAt(At(v, i)) is CssCombinator lead)
            {
                if (!relative) return null;
                sel.Leading = lead;
                sel.LeadingWritten = true;
                i++;
                SkipWs(v, ref i);
            }
            while (true)
            {
                var compound = Compound(v, ref i, kind, inHas);
                if (compound is null) return null;
                sel.Compounds.Add(compound);
                bool ws = SkipWs(v, ref i);
                if (i >= v.Count) break;
                // nothing may follow a pseudo-element (§3.6.3)
                if (compound.PseudoElement is not null) return null;
                CssCombinator comb;
                if (CombinatorAt(At(v, i)) is CssCombinator c)
                {
                    comb = c;
                    i++;
                    SkipWs(v, ref i);
                    if (i >= v.Count) return null;
                }
                else if (ws) comb = CssCombinator.Descendant;
                else return null;
                sel.Combinators.Add(comb);
            }
            if (kind != Kind.Top)
            {
                // pseudo-elements are not allowed in :is/:where/:not/:has or "of S" (§3.6.3)
                foreach (var c in sel.Compounds) if (c.PseudoElement is not null) return null;
            }
            if (kind == Kind.Relative)
            {
                sel.IsInHas = true;
                sel.Leading ??= CssCombinator.Descendant;
            }
            else if (nested)
            {
                // CSS Nesting §3.1: a nested selector that starts with a combinator, or has no '&', is relative to the
                // parent: "& " (or "& > " ...) is implied in front
                if (sel.Leading is not null) sel.ImpliedParent = _o.Parent;
                else if (!ContainsNesting(sel))
                {
                    sel.Leading = CssCombinator.Descendant;
                    sel.ImpliedParent = _o.Parent;
                }
            }
            return sel;
        }

        private static bool ContainsNesting(CssSelector sel)
        {
            foreach (var c in sel.Compounds)
                foreach (var p in c.Parts)
                {
                    if (p is CssNestingSelector) return true;
                    if (p is CssPseudoClassSelector pc && pc.List is not null)
                        foreach (var inner in pc.List) if (ContainsNesting(inner)) return true;
                }
            return false;
        }

        private static CssComponentValue? At(List<CssComponentValue> v, int i) => i < v.Count ? v[i] : null;

        private static bool SkipWs(List<CssComponentValue> v, ref int i)
        {
            bool any = false;
            while (i < v.Count && IsWs(v[i])) { i++; any = true; }
            return any;
        }

        // ------------------------------------------------------------------ compound selectors

        private CssCompound? Compound(List<CssComponentValue> v, ref int i, Kind kind, bool inHas)
        {
            var compound = new CssCompound();
            var type = TypeSelector(v, ref i);
            if (type is false) return null;
            if (type is CssTypeSelector t) compound.Parts.Add(t);
            bool afterPseudoElement = false;
            while (i < v.Count)
            {
                var x = v[i];
                if (IsWs(x) || CombinatorAt(x) is not null) break;
                CssSimpleSelector? s = null;
                if (x is CssToken { Type: CssTokenType.Hash } h)
                {
                    if (!h.IsIdHash) return null;
                    s = new CssIdSelector { Name = h.Value };
                    i++;
                }
                else if (IsDelim(x, '.'))
                {
                    if (At(v, i + 1) is not CssToken { Type: CssTokenType.Ident } name) return null;
                    s = new CssClassSelector { Name = name.Value };
                    i += 2;
                }
                else if (x is CssSimpleBlock { Open: '[' } block)
                {
                    s = Attribute(block.Values);
                    if (s is null) return null;
                    i++;
                }
                else if (IsDelim(x, '&'))
                {
                    s = new CssNestingSelector { Parent = _o.Parent };
                    i++;
                }
                else if (x is CssToken { Type: CssTokenType.Colon })
                {
                    if (At(v, i + 1) is CssToken { Type: CssTokenType.Colon })
                    {
                        s = PseudoElement(At(v, i + 2), inHas);
                        if (s is null) return null;
                        i += 3;
                    }
                    else
                    {
                        var next = At(v, i + 1);
                        string? name = next switch
                        {
                            CssToken { Type: CssTokenType.Ident } id => Lower(id.Value),
                            CssFunction f => Lower(f.Name),
                            _ => null,
                        };
                        if (name is null) return null;
                        if (next is CssToken && s_legacyPseudoElements.Contains(name)) s = new CssPseudoElementSelector { Name = name };
                        else s = PseudoClass(next!, name, inHas);
                        if (s is null) return null;
                        i += 2;
                    }
                }
                else return null;

                if (afterPseudoElement && !(s is CssPseudoClassSelector { Argument: CssPseudoArgument.None } pc && s_afterPseudoElement.Contains(pc.Name)))
                    return null;
                if (s is CssPseudoElementSelector)
                {
                    if (afterPseudoElement) return null;
                    afterPseudoElement = true;
                }
                compound.Parts.Add(s);
            }
            return compound.Parts.Count == 0 ? null : compound;
        }

        private static string Lower(string s) => AsciiLower(s);

        private static string AsciiLower(string s)
        {
            var chars = s.ToCharArray();
            for (int k = 0; k < chars.Length; k++) if (chars[k] is >= 'A' and <= 'Z') chars[k] = (char)(chars[k] + 32);
            return new string(chars);
        }

        /// <summary>A type or universal selector at <paramref name="i"/>: the selector, null when there is none, or false when it is not valid.</summary>
        private object? TypeSelector(List<CssComponentValue> v, ref int i)
        {
            int j = i;
            var mode = CssNamespaceMode.Default;
            string? prefix = null;
            var first = At(v, j);
            // a namespace prefix: "ns|", "*|" or "|"
            if (IsDelim(first, '|') && IsNameOrStar(At(v, j + 1)))
            {
                mode = CssNamespaceMode.None;
                j++;
            }
            else if (IsNameOrStar(first) && IsDelim(At(v, j + 1), '|') && IsNameOrStar(At(v, j + 2)))
            {
                if (IsDelim(first, '*')) mode = CssNamespaceMode.Any;
                else
                {
                    mode = CssNamespaceMode.Prefixed;
                    prefix = ((CssToken)first!).Value;
                }
                j += 2;
            }
            var nameToken = At(v, j);
            if (!IsNameOrStar(nameToken))
            {
                if (mode != CssNamespaceMode.Default) return false;
                return null;
            }
            var t = new CssTypeSelector { Mode = mode, Prefix = prefix, LocalName = IsDelim(nameToken, '*') ? null : ((CssToken)nameToken!).Value };
            if (!ResolveNamespace(mode, prefix, forAttribute: false, out t.NamespaceUrl)) return false;
            i = j + 1;
            return t;
        }

        private static bool IsNameOrStar(CssComponentValue? v) => v is CssToken { Type: CssTokenType.Ident } || IsDelim(v, '*');

        private bool ResolveNamespace(CssNamespaceMode mode, string? prefix, bool forAttribute, out string? url)
        {
            url = null;
            switch (mode)
            {
                case CssNamespaceMode.Default:
                    if (!forAttribute) url = _o.DefaultNamespace;
                    return true;
                case CssNamespaceMode.Prefixed:
                    // §6.1: a prefix not declared makes the selector invalid
                    return _o.Namespaces is not null && _o.Namespaces.TryGetValue(prefix!, out url);
                default:
                    return true;
            }
        }

        // ------------------------------------------------------------------ attribute selectors (§6)

        private CssAttributeSelector? Attribute(List<CssComponentValue> v)
        {
            int i = 0;
            SkipWs(v, ref i);
            var a = new CssAttributeSelector();
            var first = At(v, i);
            if (IsDelim(first, '|') && At(v, i + 1) is CssToken { Type: CssTokenType.Ident })
            {
                a.Mode = CssNamespaceMode.None;
                i++;
            }
            else if ((first is CssToken { Type: CssTokenType.Ident } || IsDelim(first, '*')) && IsDelim(At(v, i + 1), '|') && At(v, i + 2) is CssToken { Type: CssTokenType.Ident })
            {
                if (IsDelim(first, '*')) a.Mode = CssNamespaceMode.Any;
                else
                {
                    a.Mode = CssNamespaceMode.Prefixed;
                    a.Prefix = ((CssToken)first!).Value;
                }
                i += 2;
            }
            if (At(v, i) is not CssToken { Type: CssTokenType.Ident } name) return null;
            a.LocalName = name.Value;
            if (!ResolveNamespace(a.Mode, a.Prefix, forAttribute: true, out a.NamespaceUrl)) return null;
            i++;
            SkipWs(v, ref i);
            if (i >= v.Count) return a;
            if (IsDelim(At(v, i), '=')) { a.Operator = CssAttributeOperator.Equals; i++; }
            else if (At(v, i) is CssToken { Type: CssTokenType.Delim } d && d.Value.Length == 1 && IsDelim(At(v, i + 1), '='))
            {
                switch (d.Value[0])
                {
                    case '~': a.Operator = CssAttributeOperator.Includes; break;
                    case '|': a.Operator = CssAttributeOperator.DashMatch; break;
                    case '^': a.Operator = CssAttributeOperator.Prefix; break;
                    case '$': a.Operator = CssAttributeOperator.Suffix; break;
                    case '*': a.Operator = CssAttributeOperator.Substring; break;
                    default: return null;
                }
                i += 2;
            }
            else return null;
            SkipWs(v, ref i);
            if (At(v, i) is CssToken { Type: CssTokenType.Ident or CssTokenType.String } value) a.Value = value.Value;
            else return null;
            i++;
            SkipWs(v, ref i);
            if (At(v, i) is CssToken { Type: CssTokenType.Ident } flag)
            {
                string f = Lower(flag.Value);
                if (f == "i") a.Flag = 'i';
                else if (f == "s") a.Flag = 's';
                else return null;
                i++;
                SkipWs(v, ref i);
            }
            return i >= v.Count ? a : null;
        }

        // ------------------------------------------------------------------ pseudo-classes

        private CssPseudoClassSelector? PseudoClass(CssComponentValue token, string name, bool inHas)
        {
            if (token is CssToken)
            {
                if (!s_pseudoClasses.Contains(name)) return null;
                return new CssPseudoClassSelector { Name = name };
            }
            var f = (CssFunction)token;
            if (!s_functionalPseudoClasses.Contains(name)) return null;
            var pc = new CssPseudoClassSelector { Name = name };
            switch (name)
            {
                case "is":
                case "where":
                    pc.Argument = CssPseudoArgument.SelectorList;
                    pc.List = List(f.Arguments, Kind.Forgiving, inHas);
                    return pc.List is null ? null : pc;
                case "not":
                case "current":
                    pc.Argument = CssPseudoArgument.SelectorList;
                    pc.List = List(f.Arguments, Kind.Inner, inHas);
                    return pc.List is null ? null : pc;
                case "has":
                    // :has() can't be nested in :has() (§4.5)
                    if (inHas) return null;
                    pc.Argument = CssPseudoArgument.RelativeList;
                    pc.List = List(f.Arguments, Kind.Relative, inHas: true);
                    return pc.List is null ? null : pc;
                case "nth-child":
                case "nth-last-child":
                case "nth-of-type":
                case "nth-last-of-type":
                    return Nth(pc, f.Arguments, allowOf: name is "nth-child" or "nth-last-child", inHas) ? pc : null;
                case "lang":
                    pc.Argument = CssPseudoArgument.Languages;
                    pc.Languages = new List<(string, bool)>();
                    foreach (var part in SplitOnCommas(f.Arguments))
                    {
                        int i = 0;
                        SkipWs(part, ref i);
                        if (At(part, i) is not CssToken { Type: CssTokenType.Ident or CssTokenType.String } lang) return null;
                        i++;
                        SkipWs(part, ref i);
                        if (i < part.Count) return null;
                        pc.Languages.Add((lang.Value, lang.Type == CssTokenType.String));
                    }
                    return pc.Languages.Count == 0 ? null : pc;
                case "dir":
                {
                    // §7.1: any identifier is valid; only ltr and rtl ever match
                    pc.Argument = CssPseudoArgument.Ident;
                    var a = f.Arguments;
                    int i = 0;
                    SkipWs(a, ref i);
                    if (At(a, i) is not CssToken { Type: CssTokenType.Ident } dir) return null;
                    i++;
                    SkipWs(a, ref i);
                    if (i < a.Count) return null;
                    pc.Ident = dir.Value;
                    return pc;
                }
                case "host":
                case "host-context":
                {
                    pc.Argument = CssPseudoArgument.Compound;
                    pc.Compound = SingleCompound(f.Arguments, inHas);
                    return pc.Compound is null ? null : pc;
                }
            }
            return null;
        }

        private CssCompound? SingleCompound(List<CssComponentValue> a, bool inHas)
        {
            if (++_depth > _o.Limits.MaxNestingDepth) { _depth--; return null; }
            try
            {
                int i = 0;
                SkipWs(a, ref i);
                var c = Compound(a, ref i, Kind.Inner, inHas);
                SkipWs(a, ref i);
                if (c is null || i < a.Count || c.PseudoElement is not null) return null;
                return c;
            }
            finally
            {
                _depth--;
            }
        }

        // ------------------------------------------------------------------ An+B (CSS Syntax 3 §6.2)

        private bool Nth(CssPseudoClassSelector pc, List<CssComponentValue> v, bool allowOf, bool inHas)
        {
            pc.Argument = CssPseudoArgument.Nth;
            int i = 0;
            SkipWs(v, ref i);
            if (!AnB(v, ref i, out pc.A, out pc.B)) return false;
            SkipWs(v, ref i);
            if (i >= v.Count) return true;
            if (!allowOf || At(v, i) is not CssToken { Type: CssTokenType.Ident } of || Lower(of.Value) != "of") return false;
            i++;
            if (!SkipWs(v, ref i)) return false;
            var rest = v.GetRange(i, v.Count - i);
            pc.List = List(rest, Kind.Inner, inHas);
            return pc.List is not null;
        }

        private static bool AnB(List<CssComponentValue> v, ref int i, out int a, out int b)
        {
            a = 0;
            b = 0;
            var t = At(v, i) as CssToken;
            if (t is null) return false;
            string? nPart = null;   // the "n", "n-", "n-<digits>" part after A
            switch (t.Type)
            {
                case CssTokenType.Ident:
                {
                    string s = Lower(t.Value);
                    if (s == "odd") { a = 2; b = 1; i++; return true; }
                    if (s == "even") { a = 2; b = 0; i++; return true; }
                    if (s.StartsWith("-n", StringComparison.Ordinal)) { a = -1; nPart = s.Substring(1); }
                    else if (s.StartsWith('n')) { a = 1; nPart = s; }
                    else return false;
                    i++;
                    break;
                }
                case CssTokenType.Number:
                    if (!t.IsInteger) return false;
                    b = Clamp(t.Number);
                    i++;
                    return true;
                case CssTokenType.Dimension:
                    if (!t.IsInteger) return false;
                    a = Clamp(t.Number);
                    nPart = Lower(t.Unit);
                    if (!nPart.StartsWith('n')) return false;
                    i++;
                    break;
                case CssTokenType.Delim when t.Value == "+":
                {
                    // '+' then (no whitespace) an ident "n..."
                    if (At(v, i + 1) is not CssToken { Type: CssTokenType.Ident } id) return false;
                    string s = Lower(id.Value);
                    if (!s.StartsWith('n')) return false;
                    a = 1;
                    nPart = s;
                    i += 2;
                    break;
                }
                default:
                    return false;
            }
            // nPart is "n", "n-", or "n-<digits>"
            if (nPart == "n")
            {
                int j = i;
                SkipWs(v, ref j);
                var x = At(v, j) as CssToken;
                if (x is { Type: CssTokenType.Number, IsInteger: true } && (x.Value.StartsWith('+') || x.Value.StartsWith('-')))
                {
                    b = Clamp(x.Number);
                    i = j + 1;
                }
                else if (x is { Type: CssTokenType.Delim } && (x.Value == "+" || x.Value == "-"))
                {
                    int k = j + 1;
                    SkipWs(v, ref k);
                    if (At(v, k) is not CssToken { Type: CssTokenType.Number, IsInteger: true } num || num.Value.StartsWith('+') || num.Value.StartsWith('-')) return false;
                    b = x.Value == "-" ? -Clamp(num.Number) : Clamp(num.Number);
                    i = k + 1;
                }
                return true;
            }
            if (nPart == "n-")
            {
                int k = i;
                SkipWs(v, ref k);
                if (At(v, k) is not CssToken { Type: CssTokenType.Number, IsInteger: true } num || num.Value.StartsWith('+') || num.Value.StartsWith('-')) return false;
                b = -Clamp(num.Number);
                i = k + 1;
                return true;
            }
            if (nPart.Length > 2 && nPart[1] == '-')
            {
                for (int k = 2; k < nPart.Length; k++) if (nPart[k] is < '0' or > '9') return false;
                b = -(int)Math.Min(int.MaxValue, double.Parse(nPart.Substring(2), System.Globalization.CultureInfo.InvariantCulture));
                return true;
            }
            return false;
        }

        private static int Clamp(double d) => d >= int.MaxValue ? int.MaxValue : d <= int.MinValue ? int.MinValue : (int)d;

        // ------------------------------------------------------------------ pseudo-elements

        private CssPseudoElementSelector? PseudoElement(CssComponentValue? token, bool inHas)
        {
            switch (token)
            {
                case CssToken { Type: CssTokenType.Ident } id:
                {
                    string name = Lower(id.Value);
                    // vendor pseudo-elements: Chrome keeps "-webkit-" ones (never matching); question 4 of the design
                    if (s_pseudoElements.Contains(name) || name.StartsWith("-webkit-", StringComparison.Ordinal))
                        return new CssPseudoElementSelector { Name = name };
                    return null;
                }
                case CssFunction f:
                {
                    string name = Lower(f.Name);
                    switch (name)
                    {
                        case "slotted":
                        {
                            var c = SingleCompound(f.Arguments, inHas);
                            return c is null ? null : new CssPseudoElementSelector { Name = name, Compound = c };
                        }
                        case "part":
                        case "highlight":
                        {
                            var idents = new List<string>();
                            int i = 0;
                            while (true)
                            {
                                SkipWs(f.Arguments, ref i);
                                if (i >= f.Arguments.Count) break;
                                if (At(f.Arguments, i) is not CssToken { Type: CssTokenType.Ident } id) return null;
                                idents.Add(id.Value);
                                i++;
                            }
                            if (idents.Count == 0 || (name == "highlight" && idents.Count != 1)) return null;
                            return new CssPseudoElementSelector { Name = name, Idents = idents };
                        }
                    }
                    return null;
                }
            }
            return null;
        }
    }
}

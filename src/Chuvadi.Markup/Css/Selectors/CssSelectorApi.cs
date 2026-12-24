using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Chuvadi.Markup.Html;

namespace Chuvadi.Markup.Css
{
    // G-CSS (Markup 2.2.0), D-555/D-569/D-580: parsing, specificity, serialization and matching, written from the W3C and
    // WHATWG specs only (Arun, D-580: clean room, with the Checker's similarity check at audit).
    // Design: markup-2.2.0-gcss-design-d555-2026-12-15.md.

    /// <summary>The specificity of a selector (A, B, C), Selectors Level 4 §16. Compared A first, then B, then C.</summary>
    public readonly struct CssSpecificity : IComparable<CssSpecificity>, IEquatable<CssSpecificity>
    {
        /// <summary>Creates a specificity.</summary>
        public CssSpecificity(int ids, int classes, int types)
        {
            Ids = ids;
            Classes = classes;
            Types = types;
        }

        /// <summary>A: id selectors.</summary>
        public int Ids { get; }

        /// <summary>B: class, attribute and pseudo-class selectors.</summary>
        public int Classes { get; }

        /// <summary>C: type and pseudo-element selectors.</summary>
        public int Types { get; }

        /// <inheritdoc />
        public int CompareTo(CssSpecificity other)
            => Ids != other.Ids ? Ids.CompareTo(other.Ids) : Classes != other.Classes ? Classes.CompareTo(other.Classes) : Types.CompareTo(other.Types);

        /// <inheritdoc />
        public bool Equals(CssSpecificity other) => Ids == other.Ids && Classes == other.Classes && Types == other.Types;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is CssSpecificity s && Equals(s);

        /// <inheritdoc />
        public override int GetHashCode() => HashCode.Combine(Ids, Classes, Types);

        /// <inheritdoc />
        public override string ToString() => "(" + Ids + "," + Classes + "," + Types + ")";
    }

    /// <summary>One complex selector of a <see cref="CssSelectorList"/>.</summary>
    public sealed class CssSelector
    {
        // compounds[0] combinators[0] compounds[1] ... ; for a relative selector (in :has, or nested), Leading is the
        // combinator written (or implied) before compounds[0]
        internal readonly List<CssCompound> Compounds = new List<CssCompound>();
        internal readonly List<CssCombinator> Combinators = new List<CssCombinator>();
        internal CssCombinator? Leading;
        /// <summary>True when the leading combinator was written (">"), false when it was implied (a nested "span").</summary>
        internal bool LeadingWritten;

        internal CssSelector() { }

        /// <summary>The selector's specificity (Selectors Level 4 §16).</summary>
        public CssSpecificity Specificity
        {
            get
            {
                var s = default(CssSpecificity);
                foreach (var c in Compounds) s = CssPseudoClassSelector.Add(s, c.Specificity);
                // a nested relative selector is "& <combinator> ...": the implied & counts as :is(parent)
                if (Leading is not null && !IsInHas && ImpliedParent is not null) s = CssPseudoClassSelector.Add(s, ImpliedParent.MaxSpecificity);
                return s;
            }
        }

        /// <summary>For a nested relative selector: the parent list the implied <c>&amp;</c> stands for.</summary>
        internal CssSelectorList? ImpliedParent;

        /// <summary>True for a relative selector inside <c>:has()</c> (its anchor is the :has element, not a parent rule).</summary>
        internal bool IsInHas;

        /// <summary>The pseudo-element at its end, in lower case without colons ("before", "marker"), or null.</summary>
        public string? PseudoElement => Compounds[Compounds.Count - 1].PseudoElement?.Name;

        /// <summary>True if the selector matches <paramref name="element"/> (for a pseudo-element: its originating element).</summary>
        public bool Matches(HtmlElement element, CssMatchOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(element);
            return new CssSelectorMatcher(options).MatchesComplex(this, element);
        }

        internal void Serialize(StringBuilder sb)
        {
            if (Leading is CssCombinator lead && LeadingWritten)
            {
                sb.Append(Symbol(lead).TrimStart());
            }
            for (int i = 0; i < Compounds.Count; i++)
            {
                if (i > 0) sb.Append(Symbol(Combinators[i - 1]));
                Compounds[i].Serialize(sb);
            }
        }

        private static string Symbol(CssCombinator c) => c switch
        {
            CssCombinator.Descendant => " ",
            CssCombinator.Child => " > ",
            CssCombinator.NextSibling => " + ",
            _ => " ~ ",
        };

        /// <summary>The selector serialized as CSSOM serializes a selector.</summary>
        public override string ToString()
        {
            var sb = new StringBuilder();
            Serialize(sb);
            return sb.ToString();
        }
    }

    /// <summary>A selector list, parsed from a style rule's prelude or from text.</summary>
    public sealed class CssSelectorList : IReadOnlyList<CssSelector>
    {
        internal readonly List<CssSelector> Items = new List<CssSelector>();

        internal CssSelectorList() { }

        /// <summary>Parses a selector list; null when it is not valid (a browser drops such a rule).</summary>
        public static CssSelectorList? Parse(string text, CssSelectorParseOptions? options = null) => ParseDetailed(text, options).Selectors;

        /// <summary>
        /// Parses a selector list and says what could not be kept: <see cref="MarkupWarningCode.CssSelectorInvalid"/> when
        /// the list is not valid (its span covers the text).
        /// </summary>
        public static CssSelectorParseResult ParseDetailed(string text, CssSelectorParseOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(text);
            options ??= new CssSelectorParseOptions();
            var values = CssParser.ParseComponentValues(text, options.Limits, CancellationToken.None, out var cssWarnings);
            bool cut = false;
            foreach (var w in cssWarnings) if (w.Code == MarkupWarningCode.CssNestingLimitReached) cut = true;
            var list = cut ? null : CssSelectorParser.ParseList(values, options);
            return Result(list, new SourceSpan(0, text.Length));
        }

        /// <summary>Parses a style rule's prelude (<see cref="CssRule.Prelude"/>); a warning has no span.</summary>
        public static CssSelectorParseResult ParseDetailed(IReadOnlyList<CssComponentValue> prelude, CssSelectorParseOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(prelude);
            return Result(CssSelectorParser.ParseList(prelude, options ?? new CssSelectorParseOptions()), null);
        }

        private static CssSelectorParseResult Result(CssSelectorList? list, SourceSpan? span)
        {
            var w = new MarkupWarningCollector();
            if (list is null) w.Report(MarkupWarningCode.CssSelectorInvalid, span);
            else
            {
                // D-580 (Arun): an unknown ::-webkit-* pseudo-element is valid, as in Chrome, but never matches here, so
                // it carries a remark rather than going unnoticed
                foreach (var s in list.Items)
                    foreach (var c in s.Compounds)
                        if (c.PseudoElement is CssPseudoElementSelector pe && pe.Name.StartsWith("-webkit-", StringComparison.Ordinal))
                            w.Report(MarkupWarningCode.CssSelectorUnsupported, span);
            }
            return new CssSelectorParseResult(list, w.ToList());
        }

        /// <summary>True if any selector of the list matches <paramref name="element"/>.</summary>
        public bool Matches(HtmlElement element, CssMatchOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(element);
            return new CssSelectorMatcher(options).MatchesList(this, element);
        }

        /// <summary>
        /// The highest specificity among the selectors that match, or null when none does (Selectors 4 §16: a list's
        /// specificity for an element is that of its most specific selector that matches).
        /// </summary>
        public CssSpecificity? MatchSpecificity(HtmlElement element, CssMatchOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(element);
            var m = new CssSelectorMatcher(options);
            CssSpecificity? best = null;
            foreach (var s in Items)
            {
                if (!m.MatchesComplex(s, element)) continue;
                var x = s.Specificity;
                if (best is null || x.CompareTo(best.Value) > 0) best = x;
            }
            return best;
        }

        /// <summary>The highest specificity of the list's selectors (zero for an empty list).</summary>
        internal CssSpecificity MaxSpecificity
        {
            get
            {
                var m = default(CssSpecificity);
                foreach (var s in Items) { var x = s.Specificity; if (x.CompareTo(m) > 0) m = x; }
                return m;
            }
        }

        /// <inheritdoc />
        public int Count => Items.Count;

        /// <inheritdoc />
        public CssSelector this[int index] => Items[index];

        /// <inheritdoc />
        public IEnumerator<CssSelector> GetEnumerator() => Items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        internal void Serialize(StringBuilder sb)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                Items[i].Serialize(sb);
            }
        }

        /// <summary>The list serialized as CSSOM serializes a group of selectors.</summary>
        public override string ToString()
        {
            var sb = new StringBuilder();
            Serialize(sb);
            return sb.ToString();
        }
    }

    /// <summary>The result of <see cref="CssSelectorList.ParseDetailed(string, CssSelectorParseOptions?)"/>.</summary>
    public sealed class CssSelectorParseResult
    {
        internal CssSelectorParseResult(CssSelectorList? selectors, IReadOnlyList<MarkupWarning> warnings)
        {
            Selectors = selectors;
            Warnings = warnings;
        }

        /// <summary>The list, or null when it is not valid.</summary>
        public CssSelectorList? Selectors { get; }

        /// <summary>What could not be kept: <see cref="MarkupWarningCode"/> values for invalid or unsupported selectors.</summary>
        public IReadOnlyList<MarkupWarning> Warnings { get; }
    }

    /// <summary>Options for parsing selectors.</summary>
    public sealed class CssSelectorParseOptions
    {
        /// <summary>The parent rule's selectors, for CSS nesting (<c>&amp;</c> and relative nested selectors).</summary>
        public CssSelectorList? Parent { get; set; }

        /// <summary>Namespace prefixes declared by <c>@namespace</c> rules (prefix to namespace URL).</summary>
        public IReadOnlyDictionary<string, string>? Namespaces { get; set; }

        /// <summary>The default namespace declared by <c>@namespace</c>, or null.</summary>
        public string? DefaultNamespace { get; set; }

        /// <summary>Limits (nesting depth of selectors). Default <see cref="MarkupLimits.Strict"/>.</summary>
        public MarkupLimits Limits { get; set; } = MarkupLimits.Strict();
    }

    /// <summary>Options for matching selectors.</summary>
    public sealed class CssMatchOptions
    {
        /// <summary>The element <c>:scope</c> matches (default: the root element).</summary>
        public HtmlElement? Scope { get; set; }

        /// <summary>The id <c>:target</c> matches (default: none).</summary>
        public string? TargetId { get; set; }

        /// <summary>The language <c>:lang()</c> uses when no <c>lang</c> attribute is set up the tree.</summary>
        public string? DefaultLanguage { get; set; }

        /// <summary>Cancels a long match (<c>:has()</c> over a large tree).</summary>
        public CancellationToken CancellationToken { get; set; }
    }
}

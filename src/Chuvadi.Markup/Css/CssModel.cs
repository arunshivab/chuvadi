using System.Collections.Generic;

namespace Chuvadi.Markup.Css
{
    /// <summary>A parsed style sheet.</summary>
    public sealed class CssStyleSheet
    {
        /// <summary>Top-level rules.</summary>
        public List<CssRule> Rules { get; } = new List<CssRule>();

        /// <summary>
        /// What reading the CSS could not keep exactly: invalid declarations and rules that were dropped, malformed
        /// <c>url()</c> values, invalid escapes, NUL characters, and blocks past the nesting limit, which are dropped (D-509, G15). Empty
        /// for a sheet built in code.
        /// </summary>
        public IReadOnlyList<Chuvadi.Markup.MarkupWarning> Warnings { get; internal set; } = System.Array.Empty<Chuvadi.Markup.MarkupWarning>();

        /// <summary>Serializes back to CSS text.</summary>
        public override string ToString() => CssSerializer.Serialize(this);
    }

    /// <summary>The result of <see cref="CssParser.ParseDeclarationsDetailed"/>: the declarations and what reading them could not keep.</summary>
    public sealed class CssDeclarationsResult
    {
        internal CssDeclarationsResult(List<CssDeclaration> declarations, IReadOnlyList<Chuvadi.Markup.MarkupWarning> warnings)
        {
            Declarations = declarations;
            Warnings = warnings;
        }

        /// <summary>The declarations, as <see cref="CssParser.ParseDeclarations"/> returns them.</summary>
        public List<CssDeclaration> Declarations { get; }

        /// <summary>What reading could not keep (see <see cref="CssStyleSheet.Warnings"/>), including nested rules, which a declaration list can't hold.</summary>
        public IReadOnlyList<Chuvadi.Markup.MarkupWarning> Warnings { get; }
    }

    /// <summary>Base class of rules.</summary>
    public abstract class CssRule
    {
        /// <summary>Prelude component values (selector list for style rules, condition for at-rules).</summary>
        public List<CssComponentValue> Prelude { get; } = new List<CssComponentValue>();

        /// <summary>Declarations in the rule's block.</summary>
        public List<CssDeclaration> Declarations { get; } = new List<CssDeclaration>();

        /// <summary>Nested rules in the rule's block (CSS nesting, @media contents, keyframes).</summary>
        public List<CssRule> Rules { get; } = new List<CssRule>();

        /// <summary>The prelude serialized as text.</summary>
        public string PreludeText => CssSerializer.Serialize(Prelude).Trim();
    }

    /// <summary>A style rule (selector list plus block).</summary>
    public sealed class CssStyleRule : CssRule
    {
        /// <summary>The selector list as text.</summary>
        public string SelectorText => PreludeText;

        /// <summary>
        /// The selector list parsed (G-CSS, 2.2.0): null when it is not valid, as a browser drops such a rule. Parsed from
        /// <see cref="CssRule.Prelude"/> on each access, with no parent and no namespaces; for a rule nested in another
        /// style rule, or a sheet with <c>@namespace</c> rules, use
        /// <see cref="CssSelectorList.ParseDetailed(System.Collections.Generic.IReadOnlyList{CssComponentValue}, CssSelectorParseOptions?)"/>
        /// with those options.
        /// </summary>
        public CssSelectorList? Selectors => CssSelectorList.ParseDetailed(Prelude).Selectors;
    }

    /// <summary>An at-rule (@media, @font-face, @import...).</summary>
    public sealed class CssAtRule : CssRule
    {
        /// <summary>Creates an at-rule.</summary>
        public CssAtRule(string name) => Name = name;

        /// <summary>Name without '@' (escapes resolved, original case).</summary>
        public string Name { get; }

        /// <summary>True if the rule had a {} block (false for statement rules like @import).</summary>
        public bool HasBlock { get; set; }
    }

    /// <summary>A declaration (<c>name: value !important</c>).</summary>
    public sealed class CssDeclaration
    {
        /// <summary>Creates a declaration.</summary>
        public CssDeclaration(string name) => Name = name;

        /// <summary>Property name (ASCII-lowercased unless it is a custom property starting with "--").</summary>
        public string Name { get; set; }

        /// <summary>Value component values (whitespace trimmed, without !important).</summary>
        public List<CssComponentValue> Value { get; } = new List<CssComponentValue>();

        /// <summary>The !important flag.</summary>
        public bool Important { get; set; }

        /// <summary>True for custom properties (names starting with "--").</summary>
        public bool IsCustomProperty => Name.StartsWith("--", System.StringComparison.Ordinal);

        /// <summary>The value serialized as text.</summary>
        public string ValueText => CssSerializer.Serialize(Value).Trim();

        /// <inheritdoc />
        public override string ToString() => Name + ": " + ValueText + (Important ? " !important" : string.Empty);
    }
}

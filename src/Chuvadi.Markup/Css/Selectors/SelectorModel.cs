using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Chuvadi.Markup.Css
{
    // G-CSS (Markup 2.2.0, D-555/D-569): the parsed form of a selector, written from Selectors Level 4 (§4-§16), CSS Nesting
    // (§3) and CSSOM (§6.7.2, "serialize a selector"). Specificity is computed once, at parse time.

    internal enum CssCombinator
    {
        Descendant,
        Child,
        NextSibling,
        SubsequentSibling,
    }

    /// <summary>Namespace part of a type or attribute selector.</summary>
    internal enum CssNamespaceMode
    {
        /// <summary>No prefix written: the default namespace for a type selector (any if none declared); no namespace for an attribute.</summary>
        Default,
        /// <summary><c>*|</c>: any namespace.</summary>
        Any,
        /// <summary><c>|</c>: no namespace.</summary>
        None,
        /// <summary><c>prefix|</c>: the namespace declared for the prefix.</summary>
        Prefixed,
    }

    internal abstract class CssSimpleSelector
    {
        public abstract CssSpecificity Specificity { get; }
        public abstract void Serialize(StringBuilder sb);
    }

    /// <summary>A type or universal selector (<c>LocalName</c> is null for <c>*</c>).</summary>
    internal sealed class CssTypeSelector : CssSimpleSelector
    {
        public CssNamespaceMode Mode;
        public string? Prefix;
        public string? NamespaceUrl;   // resolved for Prefixed, or the default namespace for Default (null: any)
        public string? LocalName;

        public override CssSpecificity Specificity => LocalName is null ? default : new CssSpecificity(0, 0, 1);

        public bool WritesPrefix => Mode != CssNamespaceMode.Default;

        public override void Serialize(StringBuilder sb)
        {
            switch (Mode)
            {
                case CssNamespaceMode.Any: sb.Append("*|"); break;
                case CssNamespaceMode.None: sb.Append('|'); break;
                case CssNamespaceMode.Prefixed: sb.Append(CssSerializer.Ident(Prefix!)).Append('|'); break;
            }
            sb.Append(LocalName is null ? "*" : CssSerializer.Ident(LocalName));
        }
    }

    internal sealed class CssIdSelector : CssSimpleSelector
    {
        public string Name = string.Empty;
        public override CssSpecificity Specificity => new CssSpecificity(1, 0, 0);
        public override void Serialize(StringBuilder sb) => sb.Append('#').Append(CssSerializer.Ident(Name));
    }

    internal sealed class CssClassSelector : CssSimpleSelector
    {
        public string Name = string.Empty;
        public override CssSpecificity Specificity => new CssSpecificity(0, 1, 0);
        public override void Serialize(StringBuilder sb) => sb.Append('.').Append(CssSerializer.Ident(Name));
    }

    internal enum CssAttributeOperator
    {
        Exists,
        Equals,        // =
        Includes,      // ~=
        DashMatch,     // |=
        Prefix,        // ^=
        Suffix,        // $=
        Substring,     // *=
    }

    internal sealed class CssAttributeSelector : CssSimpleSelector
    {
        public CssNamespaceMode Mode;
        public string? Prefix;
        public string? NamespaceUrl;
        public string LocalName = string.Empty;
        public CssAttributeOperator Operator;
        public string Value = string.Empty;
        /// <summary>'i', 's', or '\0' when no flag was written.</summary>
        public char Flag;

        public override CssSpecificity Specificity => new CssSpecificity(0, 1, 0);

        public override void Serialize(StringBuilder sb)
        {
            sb.Append('[');
            switch (Mode)
            {
                case CssNamespaceMode.Any: sb.Append("*|"); break;
                case CssNamespaceMode.None: sb.Append('|'); break;
                case CssNamespaceMode.Prefixed: sb.Append(CssSerializer.Ident(Prefix!)).Append('|'); break;
            }
            sb.Append(CssSerializer.Ident(LocalName));
            if (Operator != CssAttributeOperator.Exists)
            {
                sb.Append(Operator switch
                {
                    CssAttributeOperator.Equals => "=",
                    CssAttributeOperator.Includes => "~=",
                    CssAttributeOperator.DashMatch => "|=",
                    CssAttributeOperator.Prefix => "^=",
                    CssAttributeOperator.Suffix => "$=",
                    _ => "*=",
                });
                sb.Append(CssSerializer.String(Value));
                if (Flag != '\0') sb.Append(' ').Append(Flag);
            }
            sb.Append(']');
        }
    }

    /// <summary>What a pseudo-class's argument is.</summary>
    internal enum CssPseudoArgument
    {
        None,
        SelectorList,       // :is :where :not
        RelativeList,       // :has
        Nth,                // :nth-child(An+B [of S]) and the -of-type forms
        Languages,          // :lang
        Ident,              // :dir
        Compound,           // :host() :host-context()
    }

    internal sealed class CssPseudoClassSelector : CssSimpleSelector
    {
        /// <summary>The name in ASCII lower case.</summary>
        public string Name = string.Empty;
        public CssPseudoArgument Argument;
        public CssSelectorList? List;                 // SelectorList, RelativeList, Nth "of S"
        public CssCompound? Compound;                 // Compound
        public int A, B;                              // Nth
        public List<(string Text, bool Quoted)>? Languages;
        public string? Ident;                         // :dir argument as written
        /// <summary>For :is from a forgiving list: the number of complex selectors dropped as invalid.</summary>
        public int Dropped;

        public override CssSpecificity Specificity
        {
            get
            {
                switch (Name)
                {
                    case "where": return default;
                    case "is":
                    case "not":
                    case "has":
                        return List is null ? default : List.MaxSpecificity;
                    case "nth-child":
                    case "nth-last-child":
                        return List is null ? new CssSpecificity(0, 1, 0) : Add(new CssSpecificity(0, 1, 0), List.MaxSpecificity);
                    case "host":
                    case "host-context":
                        return Compound is null ? new CssSpecificity(0, 1, 0) : Add(new CssSpecificity(0, 1, 0), Compound.Specificity);
                    default:
                        return new CssSpecificity(0, 1, 0);
                }
            }
        }

        public override void Serialize(StringBuilder sb)
        {
            sb.Append(':').Append(Name);
            switch (Argument)
            {
                case CssPseudoArgument.None:
                    return;
                case CssPseudoArgument.SelectorList:
                case CssPseudoArgument.RelativeList:
                    sb.Append('(');
                    List?.Serialize(sb);
                    sb.Append(')');
                    return;
                case CssPseudoArgument.Nth:
                    sb.Append('(').Append(SerializeAnB(A, B));
                    if (List is not null) { sb.Append(" of "); List.Serialize(sb); }
                    sb.Append(')');
                    return;
                case CssPseudoArgument.Languages:
                    sb.Append('(');
                    for (int i = 0; i < Languages!.Count; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        sb.Append(Languages[i].Quoted ? CssSerializer.String(Languages[i].Text) : CssSerializer.Ident(Languages[i].Text));
                    }
                    sb.Append(')');
                    return;
                case CssPseudoArgument.Ident:
                    sb.Append('(').Append(CssSerializer.Ident(Ident!)).Append(')');
                    return;
                case CssPseudoArgument.Compound:
                    sb.Append('(');
                    Compound!.Serialize(sb);
                    sb.Append(')');
                    return;
            }
        }

        /// <summary>CSS Syntax 3 §6.3, "serialize an &lt;an+b&gt; value".</summary>
        internal static string SerializeAnB(int a, int b)
        {
            if (a == 0) return b.ToString(CultureInfo.InvariantCulture);
            var sb = new StringBuilder();
            if (a == 1) sb.Append('n');
            else if (a == -1) sb.Append("-n");
            else sb.Append(a.ToString(CultureInfo.InvariantCulture)).Append('n');
            if (b > 0) sb.Append('+').Append(b.ToString(CultureInfo.InvariantCulture));
            else if (b < 0) sb.Append(b.ToString(CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        internal static CssSpecificity Add(CssSpecificity x, CssSpecificity y)
            => new CssSpecificity(Sat(x.Ids, y.Ids), Sat(x.Classes, y.Classes), Sat(x.Types, y.Types));

        private static int Sat(int p, int q) => (int)Math.Min(int.MaxValue, (long)p + q);
    }

    internal sealed class CssPseudoElementSelector : CssSimpleSelector
    {
        /// <summary>The name in ASCII lower case.</summary>
        public string Name = string.Empty;
        public CssCompound? Compound;         // ::slotted()
        public List<string>? Idents;          // ::part(), ::highlight()

        public override CssSpecificity Specificity
            => Compound is null ? new CssSpecificity(0, 0, 1) : CssPseudoClassSelector.Add(new CssSpecificity(0, 0, 1), Compound.Specificity);

        public override void Serialize(StringBuilder sb)
        {
            sb.Append("::").Append(Name);
            if (Compound is not null) { sb.Append('('); Compound.Serialize(sb); sb.Append(')'); }
            else if (Idents is not null)
            {
                sb.Append('(');
                for (int i = 0; i < Idents.Count; i++) { if (i > 0) sb.Append(' '); sb.Append(CssSerializer.Ident(Idents[i])); }
                sb.Append(')');
            }
        }
    }

    /// <summary>
    /// The nesting selector <c>&amp;</c> (CSS Nesting §3). With a parent list it stands for <c>:is(parent)</c>; in a rule
    /// that is not nested it stands for <c>:scope</c>.
    /// </summary>
    internal sealed class CssNestingSelector : CssSimpleSelector
    {
        public CssSelectorList? Parent;

        public override CssSpecificity Specificity => Parent is null ? new CssSpecificity(0, 1, 0) : Parent.MaxSpecificity;

        public override void Serialize(StringBuilder sb) => sb.Append('&');
    }

    /// <summary>A compound selector: an optional type selector first, then the others, in the order written.</summary>
    internal sealed class CssCompound
    {
        public readonly List<CssSimpleSelector> Parts = new List<CssSimpleSelector>();

        public CssSpecificity Specificity
        {
            get
            {
                var s = default(CssSpecificity);
                foreach (var p in Parts) s = CssPseudoClassSelector.Add(s, p.Specificity);
                return s;
            }
        }

        public CssPseudoElementSelector? PseudoElement
        {
            get
            {
                foreach (var p in Parts) if (p is CssPseudoElementSelector pe) return pe;
                return null;
            }
        }

        /// <summary>CSSOM: a universal selector with no namespace prefix is left out when other simple selectors follow.</summary>
        public void Serialize(StringBuilder sb)
        {
            for (int i = 0; i < Parts.Count; i++)
            {
                if (i == 0 && Parts.Count > 1 && Parts[0] is CssTypeSelector { LocalName: null, WritesPrefix: false }) continue;
                Parts[i].Serialize(sb);
            }
        }
    }
}

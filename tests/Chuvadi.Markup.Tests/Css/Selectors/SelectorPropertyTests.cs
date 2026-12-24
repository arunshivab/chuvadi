using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Chuvadi.Markup.Css;
using Chuvadi.Markup.Html;

namespace Chuvadi.Markup.Tests.Css.Selectors
{
    /// <summary>
    /// G-CSS (Markup 2.2.0, D-555): random selectors over random built trees. The expected answer comes from a brute-force
    /// reference kept here in the tests: it evaluates a complex selector left to right over every element pair, with
    /// none of the matcher's shortcuts, from the selector's structure rather than its text. The matcher must agree with it
    /// exactly. CHUVADI_GUARD_SEED sets the base seed, as for the no-silent-drop guard.
    /// </summary>
    public class SelectorPropertyTests
    {
        private static readonly string[] s_tags = { "div", "p", "span", "li", "b" };
        private static readonly string[] s_classes = { "x", "y", "z" };
        private static readonly string[] s_values = { "a", "ab", "b-a", "" };

        // ------------------------------------------------------------ the selector model of the reference

        private abstract class Simple
        {
            public abstract bool Test(HtmlElement e);
            public abstract string Text { get; }
            /// <summary>Selectors 4 §16: type C; class, attribute, pseudo-class B; :not/:is the most specific argument.</summary>
            public virtual (int A, int B, int C) Spec => (0, 1, 0);
        }

        private sealed class TypeSel : Simple
        {
            public string Name = "";
            public override bool Test(HtmlElement e) => e.LocalName == Name;
            public override string Text => Name;
            public override (int A, int B, int C) Spec => (0, 0, 1);
        }

        private sealed class ClassSel : Simple
        {
            public string Name = "";
            public override bool Test(HtmlElement e) => e.ClassList.Contains(Name);
            public override string Text => "." + Name;
        }

        private sealed class AttrSel : Simple
        {
            public string Op = "";
            public string Value = "";
            public override bool Test(HtmlElement e)
            {
                string? v = e.GetAttribute("t");
                if (v is null) return false;
                return Op switch
                {
                    "" => true,
                    "=" => v == Value,
                    "^=" => Value.Length > 0 && v.StartsWith(Value, StringComparison.Ordinal),
                    "$=" => Value.Length > 0 && v.EndsWith(Value, StringComparison.Ordinal),
                    "*=" => Value.Length > 0 && v.Contains(Value, StringComparison.Ordinal),
                    "|=" => v == Value || v.StartsWith(Value + "-", StringComparison.Ordinal),
                    _ => throw new InvalidOperationException(),
                };
            }

            public override string Text => Op.Length == 0 ? "[t]" : "[t" + Op + "\"" + Value + "\"]";
        }

        private sealed class NthSel : Simple
        {
            public int A, B;
            public bool Last;
            public override bool Test(HtmlElement e)
            {
                var sibs = Siblings(e);
                int pos = Last ? sibs.Count - sibs.IndexOf(e) : sibs.IndexOf(e) + 1;
                for (int n = 0; n <= sibs.Count + Math.Abs(B) + 1; n++)
                    if (A * n + B == pos) return true;
                return false;
            }

            public override string Text => ":nth-" + (Last ? "last-" : "") + "child(" + A + "n" + (B < 0 ? "-" + (-B) : "+" + B) + ")";
        }

        private sealed class EmptySel : Simple
        {
            public override bool Test(HtmlElement e) => e.FirstChild is null;
            public override string Text => ":empty";
        }

        private sealed class NotSel : Simple
        {
            public Compound Inner = new Compound();
            public override bool Test(HtmlElement e) => !Inner.Test(e);
            public override string Text => ":not(" + Inner.Text + ")";
            public override (int A, int B, int C) Spec => Inner.Spec;
        }

        private sealed class IsSel : Simple
        {
            public List<Compound> Inner = new List<Compound>();
            public override bool Test(HtmlElement e) => Inner.Any(c => c.Test(e));
            public override string Text => ":is(" + string.Join(", ", Inner.Select(c => c.Text)) + ")";
            public override (int A, int B, int C) Spec => Inner.Select(c => c.Spec).Max();
        }

        private sealed class Compound
        {
            public List<Simple> Parts = new List<Simple>();
            public bool Test(HtmlElement e) => Parts.All(p => p.Test(e));
            public string Text => Parts.Count == 0 ? "*" : string.Concat(Parts.Select(p => p.Text));
            public (int A, int B, int C) Spec => Parts.Aggregate((0, 0, 0), (s, p) => (s.Item1 + p.Spec.A, s.Item2 + p.Spec.B, s.Item3 + p.Spec.C));
        }

        private sealed class Complex
        {
            public List<Compound> Compounds = new List<Compound>();
            public List<char> Combinators = new List<char>();   // ' ', '>', '+', '~'

            public string Text
            {
                get
                {
                    var sb = new StringBuilder(Compounds[0].Text);
                    for (int i = 0; i < Combinators.Count; i++)
                        sb.Append(Combinators[i] == ' ' ? " " : " " + Combinators[i] + " ").Append(Compounds[i + 1].Text);
                    return sb.ToString();
                }
            }

            /// <summary>Left to right over all element pairs: the set matching the prefix, then the next compound.</summary>
            public HashSet<HtmlElement> Evaluate(List<HtmlElement> all)
            {
                var set = new HashSet<HtmlElement>(all.Where(Compounds[0].Test));
                for (int i = 0; i < Combinators.Count; i++)
                {
                    var next = new HashSet<HtmlElement>();
                    foreach (var e in all)
                    {
                        if (!Compounds[i + 1].Test(e)) continue;
                        foreach (var s in set)
                            if (Related(s, e, Combinators[i])) { next.Add(e); break; }
                    }
                    set = next;
                }
                return set;
            }
        }

        private static List<HtmlElement> Siblings(HtmlElement e)
        {
            var list = new List<HtmlElement>();
            if (e.Parent is null) { list.Add(e); return list; }
            for (var c = e.Parent.FirstChild; c is not null; c = c.NextSibling) if (c is HtmlElement ce) list.Add(ce);
            return list;
        }

        private static bool IsAncestor(HtmlNode a, HtmlNode d)
        {
            for (var p = d.Parent; p is not null; p = p.Parent) if (ReferenceEquals(p, a)) return true;
            return false;
        }

        private static bool Related(HtmlElement left, HtmlElement right, char combinator)
        {
            switch (combinator)
            {
                case ' ': return IsAncestor(left, right);
                case '>': return ReferenceEquals(right.Parent, left);
                case '+':
                {
                    var sibs = Siblings(right);
                    int i = sibs.IndexOf(right);
                    return right.Parent is not null && ReferenceEquals(right.Parent, left.Parent) && i > 0 && ReferenceEquals(sibs[i - 1], left);
                }
                case '~':
                {
                    if (right.Parent is null || !ReferenceEquals(right.Parent, left.Parent)) return false;
                    var sibs = Siblings(right);
                    return sibs.IndexOf(left) < sibs.IndexOf(right);
                }
            }
            throw new InvalidOperationException();
        }

        // ------------------------------------------------------------ random trees and selectors

        private static HtmlElement RandomElement(Random r)
        {
            var e = new HtmlElement(s_tags[r.Next(s_tags.Length)]);
            var cls = s_classes.Where(_ => r.Next(3) == 0).ToList();
            if (cls.Count > 0) e.SetAttribute("class", string.Join(" ", cls));
            if (r.Next(2) == 0) e.SetAttribute("t", s_values[r.Next(s_values.Length)]);
            return e;
        }

        private static HtmlElement RandomTree(Random r)
        {
            var root = new HtmlElement("div");
            var open = new List<(HtmlElement El, int Depth)> { (root, 0) };
            int count = 10 + r.Next(30);
            for (int i = 0; i < count; i++)
            {
                var (parent, depth) = open[r.Next(open.Count)];
                if (r.Next(5) == 0) parent.AppendChild(new HtmlText("t"));
                var e = RandomElement(r);
                parent.AppendChild(e);
                if (depth < 6) open.Add((e, depth + 1));
            }
            return root;
        }

        private static Simple RandomSimple(Random r, int depth)
        {
            switch (r.Next(depth > 0 ? 6 : 8))
            {
                case 0: return new TypeSel { Name = s_tags[r.Next(s_tags.Length)] };
                case 1: case 2: return new ClassSel { Name = s_classes[r.Next(s_classes.Length)] };
                case 3: return new AttrSel { Op = new[] { "", "=", "^=", "$=", "*=", "|=" }[r.Next(6)], Value = s_values[r.Next(s_values.Length - 1)] };
                case 4: return new NthSel { A = r.Next(-2, 3), B = r.Next(-1, 4), Last = r.Next(2) == 0 };
                case 5: return new EmptySel();
                case 6: return new NotSel { Inner = RandomCompound(r, depth + 1) };
                default: return new IsSel { Inner = Enumerable.Range(0, 1 + r.Next(2)).Select(_ => RandomCompound(r, depth + 1)).ToList() };
            }
        }

        private static Compound RandomCompound(Random r, int depth)
        {
            var c = new Compound();
            int n = r.Next(3);
            for (int i = 0; i < n; i++) c.Parts.Add(RandomSimple(r, depth));
            // a type selector must come first in a compound
            c.Parts = c.Parts.OrderBy(p => p is TypeSel ? 0 : 1).ToList();
            if (c.Parts.Count(p => p is TypeSel) > 1) c.Parts.RemoveAll(p => p is TypeSel && !ReferenceEquals(p, c.Parts[0]));
            return c;
        }

        private static Complex RandomComplex(Random r)
        {
            var x = new Complex();
            x.Compounds.Add(RandomCompound(r, 0));
            int n = r.Next(4);
            for (int i = 0; i < n; i++)
            {
                x.Combinators.Add(" >+~"[r.Next(4)]);
                x.Compounds.Add(RandomCompound(r, 0));
            }
            return x;
        }

        private static int Seed(int fallback)
            => int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_GUARD_SEED"), out int s) ? s : fallback;

        [Fact]
        public void Random_selectors_parse_with_the_reference_specificity()
        {
            var failures = new List<string>();
            int baseSeed = Seed(55);
            for (int i = 0; i < 3000 && failures.Count < 20; i++)
            {
                var r = new Random(baseSeed + i);
                var sel = RandomComplex(r);
                var list = CssSelectorList.Parse(sel.Text);
                if (list is null) { failures.Add("seed " + (baseSeed + i) + ": did not parse: " + sel.Text); continue; }
                var spec = sel.Compounds.Aggregate((0, 0, 0), (s, c) => (s.Item1 + c.Spec.A, s.Item2 + c.Spec.B, s.Item3 + c.Spec.C));
                var got = list[0].Specificity;
                if ((got.Ids, got.Classes, got.Types) != spec) failures.Add("seed " + (baseSeed + i) + ": " + sel.Text + " specificity " + got + ", reference " + spec);
                var again = CssSelectorList.Parse(list.ToString());
                if (again is null || again.ToString() != list.ToString()) failures.Add("seed " + (baseSeed + i) + ": " + list + " does not read back the same");
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }

        [Fact]
        public void Matcher_agrees_with_the_brute_force_reference()
        {
            var failures = new List<string>();
            int baseSeed = Seed(55);
            for (int i = 0; i < 300 && failures.Count < 20; i++)
            {
                var r = new Random(baseSeed + i);
                var tree = RandomTree(r);
                var all = new List<HtmlElement> { tree };
                all.AddRange(tree.Descendants().OfType<HtmlElement>());
                for (int k = 0; k < 20; k++)
                {
                    var sel = RandomComplex(r);
                    var expected = sel.Evaluate(all);
                    var list = CssSelectorList.Parse(sel.Text);
                    if (list is null) { failures.Add("seed " + (baseSeed + i) + ": did not parse: " + sel.Text); continue; }
                    // the tree is detached, so the root div has no parent: combinators never leave it
                    for (int j = 0; j < all.Count; j++)
                        if (list.Matches(all[j]) != expected.Contains(all[j]))
                        {
                            failures.Add("seed " + (baseSeed + i) + ": " + sel.Text + " on element " + j + " <" + all[j].LocalName + ">: reference " + expected.Contains(all[j]));
                            break;
                        }
                }
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }
    }
}

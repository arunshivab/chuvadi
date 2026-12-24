using System.Linq;
using Chuvadi.Markup.Css;

namespace Chuvadi.Markup.Tests.Css.Selectors
{
    /// <summary>G-CSS (Markup 2.2.0, D-555): parsing, specificity (Selectors 4 §16 and its examples), serialization (CSSOM), warnings.</summary>
    public class SelectorParseTests
    {
        [Theory]
        [InlineData("*", 0, 0, 0)]
        [InlineData("li", 0, 0, 1)]
        [InlineData("ul li", 0, 0, 2)]
        [InlineData("ul ol+li", 0, 0, 3)]
        [InlineData("h1 + *[rel=up]", 0, 1, 1)]
        [InlineData("ul ol li.red", 0, 1, 3)]
        [InlineData("li.red.level", 0, 2, 1)]
        [InlineData("#x34y", 1, 0, 0)]
        [InlineData("#s12:not(FOO)", 1, 0, 1)]
        [InlineData(".foo :is(.bar, #baz)", 1, 1, 0)]
        [InlineData(":where(#a) b", 0, 0, 1)]
        [InlineData("p::before", 0, 0, 2)]
        [InlineData("p:before", 0, 0, 2)]
        [InlineData("li:nth-child(2 of .x)", 0, 2, 1)]
        [InlineData("li:nth-child(2 of #a, .x)", 1, 1, 1)]
        [InlineData(":has(#a, .b)", 1, 0, 0)]
        [InlineData(":not(.a, #b, c)", 1, 0, 0)]
        [InlineData("a:hover", 0, 1, 1)]
        [InlineData("[a]", 0, 1, 0)]
        [InlineData("*|*", 0, 0, 0)]
        public void Specificity_follows_selectors_level_4(string selector, int a, int b, int c)
        {
            var list = CssSelectorList.Parse(selector);
            Assert.NotNull(list);
            Assert.Single(list!);
            Assert.Equal(new CssSpecificity(a, b, c), list![0].Specificity);
        }

        [Fact]
        public void Specificity_orders_by_ids_then_classes_then_types()
        {
            Assert.True(new CssSpecificity(1, 0, 0).CompareTo(new CssSpecificity(0, 99, 99)) > 0);
            Assert.True(new CssSpecificity(0, 1, 0).CompareTo(new CssSpecificity(0, 0, 99)) > 0);
            Assert.True(new CssSpecificity(0, 0, 2).CompareTo(new CssSpecificity(0, 0, 1)) > 0);
            Assert.Equal(0, new CssSpecificity(1, 2, 3).CompareTo(new CssSpecificity(1, 2, 3)));
        }

        [Theory]
        [InlineData("p:unknown")]
        [InlineData("p::unknown")]
        [InlineData("p::before span")]
        [InlineData("p::before:first-child")]
        [InlineData("p::before::after")]
        [InlineData("a || b")]
        [InlineData(":has(:has(a))")]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("p,")]
        [InlineData(",p")]
        [InlineData("p,,a")]
        [InlineData("ns|p")]
        [InlineData("[a=b c]")]
        [InlineData("[a~]")]
        [InlineData("[]")]
        [InlineData(":nth-child(2n+)")]
        [InlineData(":nth-child(n-)")]
        [InlineData(":nth-child()")]
        [InlineData(":not()")]
        [InlineData(":lang()")]
        [InlineData("> p")]
        [InlineData("p >")]
        [InlineData("p > > a")]
        [InlineData("#1a")]
        [InlineData(".1a")]
        [InlineData("p:hover(")]
        [InlineData("{}")]
        [InlineData("p;")]
        [InlineData("&div")]
        public void An_invalid_list_is_null_and_reported(string selector)
        {
            Assert.Null(CssSelectorList.Parse(selector));
            var r = CssSelectorList.ParseDetailed(selector);
            Assert.Null(r.Selectors);
            Assert.Contains(r.Warnings, w => w.Code == MarkupWarningCode.CssSelectorInvalid && w.Severity == MarkupWarningSeverity.ContentLoss);
        }

        [Theory]
        [InlineData("p, a")]
        [InlineData(":is()")]
        [InlineData(":where(:unknown, p)")]
        [InlineData("p:hover::before")]
        [InlineData("a\\:b")]
        [InlineData("#\\31 a")]
        [InlineData("[data-x=\"a b\"]")]
        [InlineData("svg|*")]
        [InlineData(":host")]
        [InlineData("::slotted(p)")]
        [InlineData("li:nth-child(+5)")]
        [InlineData("li:nth-child(-n + 3)")]
        [InlineData("p:not(:has(a))")]
        [InlineData("*")]
        [InlineData("p:first-letter")]
        [InlineData("p::before:hover")]
        [InlineData(":dir(up)")]
        [InlineData("&")]
        [InlineData("div&")]
        public void A_valid_list_parses_without_warnings(string selector)
        {
            var opts = new CssSelectorParseOptions { Namespaces = new System.Collections.Generic.Dictionary<string, string> { ["svg"] = "http://www.w3.org/2000/svg" } };
            var r = CssSelectorList.ParseDetailed(selector, opts);
            Assert.NotNull(r.Selectors);
            Assert.Empty(r.Warnings);
        }

        [Theory]
        [InlineData("p>a", "p > a")]
        [InlineData("p  a", "p a")]
        [InlineData("a+b~c", "a + b ~ c")]
        [InlineData("[a=b]", "[a=\"b\"]")]
        [InlineData("[a='b' i]", "[a=\"b\" i]")]
        [InlineData("#x,.y", "#x, .y")]
        [InlineData(":NOT(p)", ":not(p)")]
        [InlineData("li:nth-child(odd)", "li:nth-child(2n+1)")]
        [InlineData("li:nth-child(even)", "li:nth-child(2n)")]
        [InlineData("li:nth-child(+5)", "li:nth-child(5)")]
        [InlineData("p:before", "p::before")]
        [InlineData("p::BEFORE", "p::before")]
        [InlineData("#\\31 a", "#\\31 a")]
        public void Serialization_follows_cssom(string selector, string expected)
        {
            var list = CssSelectorList.Parse(selector)!;
            Assert.Equal(expected, list.ToString());
            // and it reads back as the same list
            Assert.Equal(expected, CssSelectorList.Parse(list.ToString())!.ToString());
        }

        [Fact]
        public void Pseudo_element_is_exposed_in_lower_case()
        {
            Assert.Equal("before", CssSelectorList.Parse("p::BEFORE")![0].PseudoElement);
            Assert.Equal("first-line", CssSelectorList.Parse("p:first-line")![0].PseudoElement);
            Assert.Null(CssSelectorList.Parse("p:hover")![0].PseudoElement);
        }

        [Fact]
        public void A_style_rule_offers_its_parsed_selectors()
        {
            var sheet = CssParser.ParseStyleSheet("p > a { color: red } p:bogus { color: blue } .x .y { }");
            var rules = sheet.Rules.OfType<CssStyleRule>().ToList();
            Assert.Equal("p > a", rules[0].Selectors!.ToString());
            Assert.Null(rules[1].Selectors);
            Assert.Equal(".x .y", rules[2].Selectors!.ToString());
        }

        [Fact]
        public void Selector_nesting_past_the_limit_is_invalid_and_reported()
        {
            string deep = string.Concat(Enumerable.Repeat(":is(", 40)) + "p" + new string(')', 40);
            var limits = MarkupLimits.Strict();
            limits.MaxNestingDepth = 32;
            var r = CssSelectorList.ParseDetailed(deep, new CssSelectorParseOptions { Limits = limits });
            Assert.Null(r.Selectors);
            Assert.Contains(r.Warnings, w => w.Code == MarkupWarningCode.CssSelectorInvalid);
            Assert.NotNull(CssSelectorList.Parse(deep));
        }

        // CSS Syntax 3 §6.2: every token form of An+B, and its CSSOM serialization
        [Theory]
        [InlineData("odd", "2n+1")]
        [InlineData("EVEN", "2n")]
        [InlineData("7", "7")]
        [InlineData("-3", "-3")]
        [InlineData("+0", "0")]
        [InlineData("n", "n")]
        [InlineData("-n", "-n")]
        [InlineData("+n", "n")]
        [InlineData("N", "n")]
        [InlineData("3n", "3n")]
        [InlineData("-3n", "-3n")]
        [InlineData("0n", "0")]
        [InlineData("1n", "n")]
        [InlineData("-1n", "-n")]
        [InlineData("2n+1", "2n+1")]
        [InlineData("2n-1", "2n-1")]
        [InlineData("2n- 1", "2n-1")]
        [InlineData("2n -1", "2n-1")]
        [InlineData("2n - 1", "2n-1")]
        [InlineData("2n + 1", "2n+1")]
        [InlineData("n-1", "n-1")]
        [InlineData("-n-1", "-n-1")]
        [InlineData("+n-1", "n-1")]
        [InlineData("n- 1", "n-1")]
        [InlineData("-n+ 6", "-n+6")]
        [InlineData("  3n+0  ", "3n")]
        public void An_plus_b_reads_every_form(string anb, string expected)
        {
            Assert.Equal(":nth-child(" + expected + ")", CssSelectorList.Parse(":nth-child(" + anb + ")")!.ToString());
        }

        [Theory]
        [InlineData("2n+ +1")]
        [InlineData("2n - -1")]
        [InlineData("+ n")]
        [InlineData("n -")]
        [InlineData("1.5n")]
        [InlineData("2.0")]
        [InlineData("2n+1.5")]
        [InlineData("odd 1")]
        [InlineData("n-1a")]
        [InlineData("3x")]
        [InlineData("- n")]
        [InlineData("2n 1")]
        public void An_plus_b_rejects_malformed_forms(string anb)
        {
            Assert.Null(CssSelectorList.Parse(":nth-child(" + anb + ")"));
        }

        [Fact]
        public void Of_is_only_for_nth_child_and_nth_last_child()
        {
            Assert.NotNull(CssSelectorList.Parse(":nth-last-child(2 of p, .x)"));
            Assert.Null(CssSelectorList.Parse(":nth-of-type(2 of p)"));
            Assert.Null(CssSelectorList.Parse(":nth-child(2 of)"));
            Assert.Null(CssSelectorList.Parse(":nth-child(2 of p::before)"));
        }

        [Fact]
        public void Forgiving_lists_drop_only_their_invalid_entries()
        {
            Assert.Equal(":is(p, a)", CssSelectorList.Parse(":is(p, :bogus, a, )")!.ToString());
            Assert.Equal(":where()", CssSelectorList.Parse(":where(:bogus)")!.ToString());
            Assert.Null(CssSelectorList.Parse(":not(p, :bogus)"));
            Assert.Null(CssSelectorList.Parse(":has(> p, :bogus)"));
            // pseudo-elements are not allowed inside: dropped from :is, invalid in :not
            Assert.Equal(":is(a)", CssSelectorList.Parse(":is(p::before, a)")!.ToString());
            Assert.Null(CssSelectorList.Parse(":not(p::before)"));
        }

        [Fact]
        public void Has_takes_relative_selectors()
        {
            Assert.Equal("p:has(> a, + b, ~ c, d)", CssSelectorList.Parse("p:has(>a,+b,~c,d)")!.ToString());
            Assert.Null(CssSelectorList.Parse("p:has()"));
            Assert.Null(CssSelectorList.Parse("p:has(> )"));
            // :has inside :has: the forgiving :is drops it; the unforgiving :not makes the list invalid
            Assert.Equal("p:is(:has(a)):has(:is())", CssSelectorList.Parse("p:is(:has(a)):has(:is(:has(b)))")!.ToString());
            Assert.Null(CssSelectorList.Parse("p:has(:not(:has(b)))"));
        }

        [Fact]
        public void Namespaces_follow_the_declared_prefixes()
        {
            var ns = new System.Collections.Generic.Dictionary<string, string> { ["svg"] = "http://www.w3.org/2000/svg" };
            var o = new CssSelectorParseOptions { Namespaces = ns };
            Assert.Equal("svg|rect", CssSelectorList.Parse("svg|rect", o)!.ToString());
            Assert.Equal("*|rect", CssSelectorList.Parse("*|rect", o)!.ToString());
            Assert.Equal("|rect", CssSelectorList.Parse("|rect", o)!.ToString());
            Assert.Equal("[svg|href]", CssSelectorList.Parse("[svg|href]", o)!.ToString());
            Assert.Equal("[*|href=\"x\"]", CssSelectorList.Parse("[*|href=x]", o)!.ToString());
            Assert.Equal("[a|=\"en\"]", CssSelectorList.Parse("[a|=en]", o)!.ToString());
            Assert.Null(CssSelectorList.Parse("math|mi", o));
            Assert.Null(CssSelectorList.Parse("[math|x]", o));
            // CSSOM: a universal selector with no prefix is left out before other simple selectors
            Assert.Equal(".x", CssSelectorList.Parse("*.x")!.ToString());
            Assert.Equal("*|*.x", CssSelectorList.Parse("*|*.x", o)!.ToString());
            Assert.Equal("*", CssSelectorList.Parse("*")!.ToString());
        }

        [Fact]
        public void Nesting_specificity_counts_the_parent()
        {
            var parent = CssSelectorList.Parse("#a, .b")!;
            var o = new CssSelectorParseOptions { Parent = parent };
            Assert.Equal(new CssSpecificity(1, 0, 1), CssSelectorList.Parse("& p", o)![0].Specificity);
            // relative nested selectors imply "& " in front
            Assert.Equal(new CssSpecificity(1, 0, 1), CssSelectorList.Parse("p", o)![0].Specificity);
            Assert.Equal(new CssSpecificity(1, 0, 1), CssSelectorList.Parse("> p", o)![0].Specificity);
            Assert.Equal("> p", CssSelectorList.Parse("> p", o)!.ToString());
            Assert.Equal(new CssSpecificity(2, 0, 1), CssSelectorList.Parse("> p &", o)![0].Specificity);
            // without a parent, & is :scope and a leading combinator is not valid
            Assert.Equal(new CssSpecificity(0, 1, 0), CssSelectorList.Parse("&")![0].Specificity);
            Assert.Null(CssSelectorList.Parse("> p"));
        }

        [Fact]
        public void Names_and_values_are_kept_exactly_as_written()
        {
            var list = CssSelectorList.Parse("DIV.MyClass#Some_Id[Data-X=\"  Mixed  Case \"]")!;
            Assert.Equal("DIV.MyClass#Some_Id[Data-X=\"  Mixed  Case \"]", list.ToString());
        }

        [Fact]
        public void Serialization_escapes_so_that_it_reads_back_the_same()
        {
            foreach (var s in new[] { ".a\\.b", "#\\@x", "[x=\"a\\\"b\"]", ".\\31 23", "p:lang(\"en\", de)", ":dir(rtl)", "::part(a b)", "::slotted(.x)", ":host(.y)" })
            {
                var once = CssSelectorList.Parse(s)!;
                var twice = CssSelectorList.Parse(once.ToString())!;
                Assert.Equal(once.ToString(), twice.ToString());
                Assert.Equal(once[0].Specificity, twice[0].Specificity);
            }
        }

        [Theory]
        [InlineData("::-webkit-scrollbar")]
        [InlineData("div::-webkit-scrollbar-thumb:hover")]
        [InlineData("p, input::-webkit-inner-spin-button")]
        public void An_unknown_webkit_pseudo_element_is_valid_and_carries_a_remark(string selector)
        {
            // D-580 (Arun): valid and never matching, as in Chrome, with a remark so nothing is silent
            var r = CssSelectorList.ParseDetailed(selector);
            Assert.NotNull(r.Selectors);
            var w = Assert.Single(r.Warnings);
            Assert.Equal(MarkupWarningCode.CssSelectorUnsupported, w.Code);
            Assert.Equal(MarkupWarningSeverity.Approximation, w.Severity);
        }

        [Fact]
        public void Other_vendor_pseudo_elements_are_invalid()
        {
            Assert.Null(CssSelectorList.Parse("::-moz-selection"));
            Assert.Null(CssSelectorList.Parse("p:-webkit-any(a)"));
        }
    }
}

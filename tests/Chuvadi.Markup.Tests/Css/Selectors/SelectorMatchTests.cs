using System;
using System.Collections.Generic;
using System.Linq;
using Chuvadi.Markup.Css;
using Chuvadi.Markup.Html;

namespace Chuvadi.Markup.Tests.Css.Selectors
{
    /// <summary>
    /// G-CSS (Markup 2.2.0, D-555) match table, written before the matcher from Selectors Level 4 and HTML §4.16. Each row:
    /// a selector and the ids, among the document's elements that have one, it must match (in document order).
    /// </summary>
    public class SelectorMatchTests
    {
        internal const string Doc = "<!DOCTYPE html><body><div id=\"root\">"
            + "<p id=\"p1\" class=\"a b\" title=\"hello world\" lang=\"en-US\">one <span id=\"s1\" class=\"B\">x</span></p>"
            + "<p id=\"p2\" class=\"a\" data-x=\"foo-bar\"><a id=\"l1\" href=\"/x\">link</a><a id=\"l2\">nolink</a></p>"
            + "<ul id=\"u\"><li id=\"i1\">1</li><li id=\"i2\" class=\"odd\">2</li><li id=\"i3\">3</li><li id=\"i4\">4</li><li id=\"i5\">5</li></ul>"
            + "<div id=\"e1\"></div><div id=\"e2\"><!--c--></div><div id=\"e3\"> </div>"
            + "<form id=\"f\"><input id=\"c1\" type=\"checkbox\" checked><input id=\"c2\" type=\"checkbox\"><input id=\"t1\" required>"
            + "<input id=\"t2\" type=\"text\" readonly><input id=\"t3\" disabled>"
            + "<fieldset id=\"fs\" disabled><legend id=\"lg\"><input id=\"in-legend\"></legend><input id=\"in-fs\"></fieldset>"
            + "<select id=\"sel\"><option id=\"o1\">a</option><option id=\"o2\">b</option></select>"
            + "<select id=\"sel2\"><option id=\"o3\">a</option><option id=\"o4\" selected>b</option></select>"
            + "<input id=\"ph\" placeholder=\"type\"><input id=\"ph2\" placeholder=\"type\" value=\"v\"></form>"
            + "<section id=\"sec\" dir=\"rtl\"><p id=\"rtlp\">שלום</p><p id=\"ltrp\" dir=\"ltr\">hi</p><p id=\"autop\" dir=\"auto\">שלום</p></section>"
            + "<div id=\"lang\" lang=\"de-CH\"><p id=\"dep\">x</p></div>"
            + "</div></body>";

        private static readonly Lazy<HtmlDocument> s_doc = new Lazy<HtmlDocument>(() => HtmlParser.Parse(Doc));

        internal static IEnumerable<HtmlElement> WithIds(HtmlNode root)
            => root.Descendants().OfType<HtmlElement>().Where(e => e.Id.Length > 0);

        public static IEnumerable<object[]> Rows() => new[]
        {
            // type, id, class (HTML: type names case-insensitive; id and class case-sensitive outside quirks mode)
            R("p", "p1 p2 rtlp ltrp autop dep"),
            R("P", "p1 p2 rtlp ltrp autop dep"),
            R("#p1", "p1"),
            R("#P1", ""),
            R(".a", "p1 p2"),
            R(".A", ""),
            R(".b", "p1"),
            R(".B", "s1"),
            R("p.a.b", "p1"),
            R("*#s1", "s1"),
            R("li.odd", "i2"),
            // attributes
            R("[title]", "p1"),
            R("[TITLE]", "p1"),
            R("[title='hello world']", "p1"),
            R("[title=hello]", ""),
            R("[title~=world]", "p1"),
            R("[title~='hello world']", ""),
            R("[lang|=en]", "p1"),
            R("[lang|=EN]", "p1"),
            R("[data-x^=foo]", "p2"),
            R("[data-x$=bar]", "p2"),
            R("[data-x*='o-b']", "p2"),
            R("[data-x^='']", ""),
            R("[data-x$='']", ""),
            R("[data-x*='']", ""),
            R("[data-x='FOO-BAR' i]", "p2"),
            R("[data-x='FOO-BAR']", ""),
            R("[type=CHECKBOX]", "c1 c2"),
            R("[type=CHECKBOX s]", ""),
            R("[href]", "l1"),
            R("input[type]", "c1 c2 t2"),
            // combinators
            R("#root > p", "p1 p2"),
            R("div p", "p1 p2 rtlp ltrp autop dep"),
            R("div > p", "p1 p2 dep"),
            R("p + p", "p2 ltrp autop"),
            R("#p1 ~ p", "p2"),
            R("#i2 + li", "i3"),
            R("#i2 ~ li", "i3 i4 i5"),
            R("ul > li > span", ""),
            R("p > span.B", "s1"),
            R("form fieldset input", "in-legend in-fs"),
            R("legend + input", "in-fs"),
            R("section p + p + p", "autop"),
            // tree-structural
            R("li:first-child", "i1"),
            R("li:last-child", "i5"),
            R("li:only-child", ""),
            R("span:only-child", "s1"),
            R("li:nth-child(odd)", "i1 i3 i5"),
            R("li:nth-child(even)", "i2 i4"),
            R("li:nth-child(2n)", "i2 i4"),
            R("li:nth-child(2n+1)", "i1 i3 i5"),
            R("li:nth-child(-n+2)", "i1 i2"),
            R("li:nth-child(n+4)", "i4 i5"),
            R("li:nth-child(3)", "i3"),
            R("li:nth-child(0)", ""),
            R("li:nth-child( 3n - 1 )", "i2 i5"),
            R("li:nth-last-child(1)", "i5"),
            R("li:nth-last-child(-n+2)", "i4 i5"),
            R("li:nth-child(1 of .odd)", "i2"),
            R("li:nth-child(2 of .odd)", ""),
            R("p:first-of-type", "p1 rtlp dep"),
            R("p:last-of-type", "p2 autop dep"),
            R("p:only-of-type", "dep"),
            R("a:nth-of-type(2)", "l2"),
            R("a:nth-last-of-type(2)", "l1"),
            R("div:empty", "e1 e2"),
            R("li:empty", ""),
            // logical
            R(":is(#p1, #p2) > a", "l1 l2"),
            R(":not(li):is(.odd, .a)", "p1 p2"),
            R("li:not(.odd)", "i1 i3 i4 i5"),
            R("li:not(:nth-child(odd))", "i2 i4"),
            R("li:not(.odd, :first-child)", "i3 i4 i5"),
            R(":where(#p1)", "p1"),
            R(":is(#p1, :unknown-thing)", "p1"),
            R(":is()", ""),
            R("p:has(> a)", "p2"),
            R("p:has(a[href])", "p2"),
            R("div:has(p)", "root lang"),
            R("div:has(> p)", "root lang"),
            R("p:has(+ p)", "p1 rtlp ltrp"),
            R("p:has(~ p)", "p1 rtlp ltrp"),
            R("ul:has(.odd)", "u"),
            R("li:has(span)", ""),
            R(":is(:hover, #p1)", "p1"),
            R("p:not(:has(a))", "p1 rtlp ltrp autop dep"),
            // links
            R(":link", "l1"),
            R(":any-link", "l1"),
            R("a:visited", ""),
            R("a:not(:any-link)", "l2"),
            // forms (HTML §4.16.3)
            R(":checked", "c1 o1 o4"),
            R("input:checked", "c1"),
            R("option:checked", "o1 o4"),
            R(":default", "c1 o4"),
            R(":disabled", "t3 fs in-fs"),
            R("input:enabled", "c1 c2 t1 t2 in-legend ph ph2"),
            R("option:enabled", "o1 o2 o3 o4"),
            R(":required", "t1"),
            R("input:optional", "c1 c2 t2 t3 in-legend in-fs ph ph2"),
            R("input:read-only", "c1 c2 t2 t3 in-fs"),
            R("input:read-write", "t1 in-legend ph ph2"),
            R(":placeholder-shown", "ph"),
            R("input:indeterminate", ""),
            // language and direction
            R(":lang(en)", "p1 s1"),
            R("p:lang(en-US)", "p1"),
            R(":lang(de)", "lang dep"),
            R(":lang('*-CH')", "lang dep"),
            R(":lang(fr)", ""),
            R(":lang(fr, de)", "lang dep"),
            R(":dir(rtl)", "sec rtlp autop"),
            R("p:dir(ltr)", "p1 p2 ltrp dep"),
            // user state: a static page has none
            R("p:hover", ""),
            R(":focus", ""),
            R(":focus-within", ""),
            R("a:active", ""),
            R(":target", ""),
            // :defined: every element here is a built-in one
            R("li:defined", "i1 i2 i3 i4 i5"),
            // pseudo-elements: Matches tests the originating element
            R("p::before", "p1 p2 rtlp ltrp autop dep"),
            R("li::marker", "i1 i2 i3 i4 i5"),
            R("p:first-line", "p1 p2 rtlp ltrp autop dep"),
            // lists
            R("#s1, #l2", "s1 l2"),
            R("#l2, #s1", "s1 l2"),
            R("li:nth-child(2), li:nth-child(4)", "i2 i4"),
        };

        private static object[] R(string selector, string ids) => new object[] { selector, ids };

        [Theory]
        [MemberData(nameof(Rows))]
        public void Matches_exactly_the_expected_elements(string selector, string ids)
        {
            var list = CssSelectorList.Parse(selector);
            Assert.NotNull(list);
            var got = WithIds(s_doc.Value).Where(e => list!.Matches(e)).Select(e => e.Id);
            Assert.Equal(ids, string.Join(" ", got));
        }

        [Theory]
        [MemberData(nameof(Rows))]
        public void MatchSpecificity_agrees_with_Matches(string selector, string ids)
        {
            _ = ids;
            var list = CssSelectorList.Parse(selector)!;
            foreach (var e in WithIds(s_doc.Value))
            {
                var spec = list.MatchSpecificity(e);
                Assert.Equal(list.Matches(e), spec.HasValue);
                if (spec is CssSpecificity s)
                    Assert.Equal(list.Where(x => x.Matches(e)).Max(x => x.Specificity), s);
            }
        }

        [Fact]
        public void Class_and_id_are_case_insensitive_in_quirks_mode()
        {
            var doc = HtmlParser.Parse(Doc.Substring("<!DOCTYPE html>".Length));
            Assert.Equal(HtmlQuirksMode.Quirks, doc.QuirksMode);
            Assert.Equal("p1", string.Join(" ", WithIds(doc).Where(e => CssSelectorList.Parse("#P1")!.Matches(e)).Select(e => e.Id)));
            Assert.Equal("p1 p2", string.Join(" ", WithIds(doc).Where(e => CssSelectorList.Parse(".A")!.Matches(e)).Select(e => e.Id)));
        }

        [Fact]
        public void Root_scope_and_target_come_from_the_tree_and_the_options()
        {
            var doc = s_doc.Value;
            var html = doc.Descendants().OfType<HtmlElement>().First();
            Assert.True(CssSelectorList.Parse(":root")!.Matches(html));
            Assert.True(CssSelectorList.Parse(":scope")!.Matches(html));
            var root = WithIds(doc).First(e => e.Id == "root");
            var p1 = WithIds(doc).First(e => e.Id == "p1");
            Assert.True(CssSelectorList.Parse(":scope > p")!.Matches(p1, new CssMatchOptions { Scope = root }));
            Assert.False(CssSelectorList.Parse(":target")!.Matches(p1));
            Assert.True(CssSelectorList.Parse(":target")!.Matches(p1, new CssMatchOptions { TargetId = "p1" }));
            Assert.True(CssSelectorList.Parse("p:lang(ta)")!.Matches(WithIds(doc).First(e => e.Id == "rtlp"), new CssMatchOptions { DefaultLanguage = "ta-IN" }));
        }

        [Fact]
        public void Foreign_elements_keep_their_case_and_namespace()
        {
            var doc = HtmlParser.Parse("<!DOCTYPE html><svg><foreignObject id=\"fo\"></foreignObject><rect id=\"r\"/></svg>");
            var fo = WithIds(doc).First(e => e.Id == "fo");
            Assert.True(CssSelectorList.Parse("foreignObject")!.Matches(fo));
            Assert.False(CssSelectorList.Parse("foreignobject")!.Matches(fo));
            var ns = new Dictionary<string, string> { ["svg"] = "http://www.w3.org/2000/svg", ["h"] = "http://www.w3.org/1999/xhtml" };
            var opts = new CssSelectorParseOptions { Namespaces = ns };
            Assert.True(CssSelectorList.Parse("svg|rect", opts)!.Matches(WithIds(doc).First(e => e.Id == "r")));
            Assert.False(CssSelectorList.Parse("h|rect", opts)!.Matches(WithIds(doc).First(e => e.Id == "r")));
            Assert.True(CssSelectorList.Parse("*|rect", opts)!.Matches(WithIds(doc).First(e => e.Id == "r")));
        }

        [Fact]
        public void Nested_rules_resolve_against_their_parent()
        {
            var parent = CssSelectorList.Parse(".a")!;
            var opts = new CssSelectorParseOptions { Parent = parent };
            string Match(string s) => string.Join(" ", WithIds(s_doc.Value).Where(e => CssSelectorList.Parse(s, opts)!.Matches(e)).Select(e => e.Id));
            Assert.Equal("s1", Match("& > span"));
            Assert.Equal("s1 l1 l2", Match("span, a"));
            Assert.Equal("p1", Match("&.b"));
            Assert.Equal("", Match("&.odd"));
            Assert.Equal("i2", Match("& ~ ul > .odd"));
        }

        [Fact]
        public void Has_on_a_deep_tree_finishes_and_does_not_overflow_the_stack()
        {
            var sb = new System.Text.StringBuilder("<!DOCTYPE html><body><div id=\"top\">");
            for (int i = 0; i < 20000; i++) sb.Append("<div>");
            sb.Append("<b id=\"deep\">x</b>");
            var doc = HtmlParser.Parse(sb.ToString(), new HtmlParserOptions { Limits = new MarkupLimits { MaxNestingDepth = 30000 } });
            var top = WithIds(doc).First(e => e.Id == "top");
            Assert.True(CssSelectorList.Parse("div:has(b)")!.Matches(top));
            Assert.True(CssSelectorList.Parse("#top div div b")!.Matches(WithIds(doc).First(e => e.Id == "deep")));
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chuvadi.Markup.Html;
using Chuvadi.Markup.Tests.Sanitization;

namespace Chuvadi.Markup.Tests.Html
{
    /// <summary>
    /// D-555 (Arun's Q3, Coordinator's lean pending his confirmation): SerializeDetailed reads its own output back and
    /// reports ContentNotSerializable whenever the tree read back differs. Serialize itself is unchanged.
    /// </summary>
    public class HtmlSerializerReadBackTests
    {
        private static int ContentNotSerializable(IEnumerable<MarkupWarning> warnings)
            => warnings.Where(w => w.Code == MarkupWarningCode.ContentNotSerializable).Sum(w => w.Count);

        private static string CorpusData(string id)
        {
            if (id.StartsWith("xss#", StringComparison.Ordinal)) return XssVectors.All[int.Parse(id.Substring(4))];
            string file = id.Substring(0, id.IndexOf('#'));
            var path = Path.Combine(SpecFile.ConformancePath("html5lib", "tree-construction"), file);
            return TreeDump.Load(path).Single(t => t.ToString() == id).Data;
        }

        // the ten documents the D-516 guard listed as silent parser-recovery differences
        [Theory]
        [InlineData("template.dat#108")]
        [InlineData("tests1.dat#102")]
        [InlineData("tests1.dat#31")]
        [InlineData("tests1.dat#78")]
        [InlineData("tests1.dat#91")]
        [InlineData("tests16.dat#197")]
        [InlineData("tests20.dat#42")]
        [InlineData("tests26.dat#3")]
        [InlineData("xss#80")]
        [InlineData("xss#81")]
        public void A_tree_only_error_recovery_builds_is_reported(string id)
        {
            var doc = HtmlParser.Parse(CorpusData(id));
            var r = HtmlSerializer.SerializeDetailed(doc);
            Assert.Equal(HtmlSerializer.Serialize(doc), r.Text);
            Assert.Equal(1, ContentNotSerializable(r.Warnings));
            // and the difference is real
            Assert.NotEqual(TreeDump.Dump(doc), TreeDump.Dump(HtmlParser.Parse(r.Text)));
        }

        private static HtmlElement El(string name, params HtmlNode[] children)
        {
            var e = new HtmlElement(name);
            foreach (var c in children) e.AppendChild(c);
            return e;
        }

        private static HtmlText T(string s) => new HtmlText(s);

        public static IEnumerable<object[]> BuiltTreesHtmlCantCarry()
        {
            // a block in a paragraph: <p><div> reads back as two siblings
            yield return new object[] { "div in p", (Func<HtmlNode>)(() => El("p", El("div", T("x")))) };
            // a link in a link: the second <a> closes the first
            yield return new object[] { "a in a", (Func<HtmlNode>)(() => El("div", El("a", T("x"), El("a", T("y"))))) };
            // text straight in a table is foster-parented before it
            yield return new object[] { "text in table", (Func<HtmlNode>)(() => El("div", El("table", T("x")))) };
            // a document with no html element reads back with one
            yield return new object[] { "document without html", (Func<HtmlNode>)(() => { var d = new HtmlDocument(); d.AppendChild(El("p", T("x"))); return d; }) };
            // a table row in a div: the parser ignores <tr> there (the parent is the context)
            yield return new object[] { "tr in div", (Func<HtmlNode>)(() => { var tr = El("tr", El("td", T("x"))); El("div", tr); return tr; }) };
            // an attribute name holding a space reads back as two attributes
            yield return new object[] { "attribute name with a space", (Func<HtmlNode>)(() => { var e = El("span", T("x")); e.Attributes.Add(new HtmlAttribute("a b", "v")); return El("div", e); }) };
        }

        [Theory]
        [MemberData(nameof(BuiltTreesHtmlCantCarry))]
        public void A_built_tree_html_cant_carry_is_reported(string what, Func<HtmlNode> build)
        {
            var node = build();
            var r = HtmlSerializer.SerializeDetailed(node);
            Assert.Equal(HtmlSerializer.Serialize(node), r.Text);
            Assert.True(ContentNotSerializable(r.Warnings) == 1, what + ": " + r.Text);
        }

        [Theory]
        [MemberData(nameof(BuiltTreesHtmlCantCarry))]
        public void The_writer_form_checks_the_copy_it_keeps(string what, Func<HtmlNode> build)
        {
            var node = build();
            var sw = new StringWriter();
            var warnings = HtmlSerializer.SerializeDetailed(node, sw);
            Assert.Equal(HtmlSerializer.Serialize(node), sw.ToString());
            Assert.True(ContentNotSerializable(warnings) == 1, what);
        }

        [Fact]
        public void The_children_form_reads_back_in_the_context_of_the_node()
        {
            var div = El("div", El("a", T("x"), El("a", T("y"))));
            var r = HtmlSerializer.SerializeChildrenDetailed(div);
            Assert.Equal(HtmlSerializer.SerializeChildren(div), r.Text);
            Assert.Equal(1, ContentNotSerializable(r.Warnings));

            // <tr> children of a tbody read back as they are in that context, though not in body
            var tbody = El("tbody", El("tr", El("td", T("x"))));
            Assert.Empty(HtmlSerializer.SerializeChildrenDetailed(tbody).Warnings);
            Assert.Empty(HtmlSerializer.SerializeDetailed(tbody.FirstChild!).Warnings);
        }

        [Theory]
        [InlineData("<p>one <b>two</b> <i>three</i></p><ul><li>a<li>b</ul>")]
        [InlineData("<table><tbody><tr><td>x</td></tr></tbody></table>")]
        [InlineData("<pre>\nkept</pre><textarea>\nkept</textarea>")]
        [InlineData("<svg><circle r=\"1\"></circle></svg><math><mi>x</mi></math>")]
        [InlineData("<template><td>cell</td></template>")]
        [InlineData("<!-- c --><script>if (a < b) {}</script><style>p{}</style>")]
        public void A_parsed_tree_that_reads_back_is_not_reported(string html)
        {
            var doc = HtmlParser.Parse("<!DOCTYPE html>" + html);
            Assert.Empty(HtmlSerializer.SerializeDetailed(doc).Warnings);
            var frag = HtmlParser.ParseFragment(html);
            Assert.Empty(HtmlSerializer.SerializeDetailed(frag).Warnings);
            foreach (var e in frag.Descendants().OfType<HtmlElement>())
            {
                Assert.Empty(HtmlSerializer.SerializeDetailed(e).Warnings);
                Assert.Empty(HtmlSerializer.SerializeChildrenDetailed(e).Warnings);
            }
        }

        [Fact]
        public void Adjacent_and_empty_text_nodes_are_not_a_difference()
        {
            var p = El("p", T("a"), T(""), T("b"), El("b", T("")), T("c"));
            Assert.Empty(HtmlSerializer.SerializeDetailed(El("div", p)).Warnings);
        }

        [Fact]
        public void When_the_walk_already_reported_the_read_back_adds_nothing()
        {
            // comment data that would end the comment: reported once by the walk; the read-back is skipped
            var div = El("div", new HtmlComment("x-->y"), El("p", El("div", T("z"))));
            var r = HtmlSerializer.SerializeDetailed(div);
            Assert.Equal(1, ContentNotSerializable(r.Warnings));
        }

        [Fact]
        public void A_tree_deeper_than_the_strict_limits_is_not_reported_for_its_depth()
        {
            HtmlElement inner = El("span", T("deep"));
            for (int i = 0; i < 1000; i++) inner = El("span", inner);
            var r = HtmlSerializer.SerializeDetailed(El("div", inner));
            Assert.Empty(r.Warnings);
        }
    }
}

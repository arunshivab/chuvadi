using System.Collections.Generic;
using System.Linq;
using Chuvadi.Markup.Css;
using Chuvadi.Markup.Html;

namespace Chuvadi.Markup.Tests.Css
{
    /// <summary>
    /// D-580 (Arun, Q4 option A): the serializer writes a '-->' token as it is, so it reads back as '-->' (before 2.1.0 r4
    /// it was written "--\3e ", which read back as an identifier). Whatever stands before it stays a separate token, and a
    /// serialized sheet still can't end a &lt;style&gt; element.
    /// </summary>
    public class CssCdcTests
    {
        private static List<string> Kinds(List<CssComponentValue> values)
            => values.Select(v => v is CssToken t ? t.Type + ":" + t.Value : v is CssFunction f ? "fn:" + f.Name : "block").ToList();

        private static List<CssComponentValue> FirstValue(CssStyleSheet sheet)
            => ((CssStyleRule)sheet.Rules[0]).Declarations[0].Value;

        [Theory]
        [InlineData("1")]
        [InlineData("1px")]
        [InlineData("50%")]
        [InlineData("#a")]
        [InlineData("a")]
        [InlineData("--")]
        [InlineData("@x")]
        [InlineData("-")]
        [InlineData("#")]
        [InlineData("@")]
        [InlineData(".")]
        [InlineData("+")]
        [InlineData("'s'")]
        [InlineData("f(1)")]
        [InlineData("-->")]
        // '<' and '<!--' are not here: they are still written with the escape \3c (the safety escape Arun keeps, D-580),
        // which reads back as an identifier, by design since D-516
        public void A_cdc_token_reads_back_as_itself_whatever_stands_before_it(string before)
        {
            var sheet = CssParser.ParseStyleSheet("p{x:" + before + "/**/-->/**/a}");
            var kinds = Kinds(FirstValue(sheet));
            Assert.Contains("Cdc:-->", kinds);
            string css = CssSerializer.Serialize(sheet);
            var again = Kinds(FirstValue(CssParser.ParseStyleSheet(css)));
            Assert.Equal(kinds, again);
        }

        [Fact]
        public void A_cdc_token_is_written_as_it_is()
        {
            var sheet = CssParser.ParseStyleSheet("p { x: a --> b }");
            Assert.Equal("p { x: a --> b; }", CssSerializer.Serialize(sheet).Trim().Replace("\n", " ").Replace("  ", " "));
        }

        [Theory]
        [InlineData("p{x:'</style><script>alert(1)</script>'} -->")]
        [InlineData("p{x:\\3c/style>} --> </style>")]
        [InlineData("--> <!-- </STYLE> -->")]
        [InlineData("p{x:-->}</style><b>")]
        public void A_serialized_sheet_still_cannot_end_its_style_element(string css)
        {
            string written = CssSerializer.Serialize(CssParser.ParseStyleSheet(css));
            Assert.DoesNotContain("</style", written, System.StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<", written);
            // and inside <style> it reads back as one style element holding exactly that text
            var doc = HtmlParser.Parse("<style>" + written + "</style><p>after</p>");
            var style = doc.Descendants().OfType<HtmlElement>().Single(e => e.IsHtml("style"));
            Assert.Equal(written, style.TextContent);
        }
    }
}

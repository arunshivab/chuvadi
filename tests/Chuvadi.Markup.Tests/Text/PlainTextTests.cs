using Chuvadi.Markup.Sanitization;
using Chuvadi.Markup.Text;

namespace Chuvadi.Markup.Tests.Text
{
    public class PlainTextTests
    {
        [Fact]
        public void EscapesAndPreservesWhitespace()
        {
            string html = PlainText.ToHtml("a <b> & \"c\"\n  indented\ttab", new TextToHtmlOptions { Autolink = false });
            Assert.Equal("<div class=\"chuvadi-text\" style=\"white-space: pre-wrap; tab-size: 8\">a &lt;b&gt; &amp; &quot;c&quot;\n  indented\ttab</div>", html);
        }

        [Fact]
        public void Autolinks()
        {
            string html = PlainText.ToHtml("see https://x.example/a_(b). www.y.example, z@w.example!", new TextToHtmlOptions { Links = LinkHandling.Active, LinksOpenInNewWindow = false, WrapperClass = null, Layout = TextLayout.Preformatted });
            Assert.Equal("<pre style=\"tab-size: 8\">see <a href=\"https://x.example/a_(b)\">https://x.example/a_(b)</a>. <a href=\"http://www.y.example\">www.y.example</a>, <a href=\"mailto:z@w.example\">z@w.example</a>!</pre>", html);
        }

        [Fact]
        public void InertLinksForMail()
        {
            string html = PlainText.ToHtml("https://x.example", new TextToHtmlOptions { Links = LinkHandling.Inert, WrapperClass = null });
            Assert.Contains("<a data-chuvadi-href=\"https://x.example\" title=\"https://x.example\">https://x.example</a>", html);
            Assert.DoesNotContain("href=\"https", html.Replace("data-chuvadi-href", ""));
        }

        [Fact]
        public void QuoteLevelsAndFlowed()
        {
            string html = PlainText.ToHtml("top\n> one\n>> two\n> back\nend", new TextToHtmlOptions { WrapperClass = null });
            Assert.Contains("top<blockquote>one<blockquote>two</blockquote>back</blockquote>end", html);
            string flowed = PlainText.ToHtml("soft \nline\n> q \n> r\n-- \nsig", new TextToHtmlOptions { FormatFlowed = true, WrapperClass = null });
            Assert.Contains("soft line<blockquote>q r</blockquote>-- \nsig", flowed);
            string delsp = PlainText.ToHtml("soft \nline", new TextToHtmlOptions { FormatFlowed = true, DelSp = true, WrapperClass = null });
            Assert.Contains(">softline<", delsp);
        }

        [Fact]
        public void ParagraphLayout()
        {
            // D-509 (G17): the second blank line is kept as a <br> between the paragraphs, not dropped
            string html = PlainText.ToHtml("one\ntwo   three\n\n\nfour", new TextToHtmlOptions { Layout = TextLayout.Paragraphs, WrapperClass = null });
            Assert.Equal("<div><p>one<br>two &nbsp;&nbsp;three</p><br><p>four</p></div>", html);
        }

        [Fact]
        public void ParagraphLayoutKeepsEveryBlankLineAndTab()
        {
            var o = new TextToHtmlOptions { Layout = TextLayout.Paragraphs, WrapperClass = null, Autolink = false };
            Assert.Equal("<div><p>a</p><p>b</p></div>", PlainText.ToHtml("a\n\nb", o));
            Assert.Equal("<div><br><br><p>a</p><br><br><p>b</p><br></div>", PlainText.ToHtml("\n\na\n\n\n\nb\n\n", o));
            Assert.Equal("<div><p>a<span style=\"white-space:pre\">\t</span>b</p></div>", PlainText.ToHtml("a\tb", o));
        }

        [Fact]
        public void NulIsWrittenAsReplacementCharacterAndReported()
        {
            var r = PlainText.ToHtmlDetailed("x\0y\0", new TextToHtmlOptions { WrapperClass = null, Autolink = false });
            Assert.Contains("x\uFFFDy\uFFFD", r.Text);
            var w = Assert.Single(r.Warnings);
            Assert.Equal(MarkupWarningCode.NullCharacterReplaced, w.Code);
            Assert.Equal(2, w.Count);
            Assert.Equal(new SourceSpan(1, 1), w.Span);
        }

        [Fact]
        public void LongInputIsLinear()
        {
            var sw = CpuWatch.StartNew();
            PlainText.ToHtml(string.Concat(System.Linq.Enumerable.Repeat("a@b c www http:/ x.example@ ", 50_000)));
            Assert.True(sw.Elapsed.TotalSeconds < 3);
        }
    
        [Fact]
        public void LinksAreInertByDefaultLikeTheSanitizer()
        {
            Assert.Equal(LinkHandling.Inert, new TextToHtmlOptions().Links);
            Assert.Equal(new SanitizerPolicy().Links, new TextToHtmlOptions().Links);
            string html = PlainText.ToHtml("see https://x.example/a and mail z@w.example", new TextToHtmlOptions { WrapperClass = null });
            Assert.DoesNotContain(" href=", html, System.StringComparison.Ordinal);
            Assert.Contains("data-chuvadi-href=\"https://x.example/a\"", html, System.StringComparison.Ordinal);
            Assert.Contains("data-chuvadi-href=\"mailto:z@w.example\"", html, System.StringComparison.Ordinal);
            Assert.Equal(PlainText.ToHtml("see https://x.example/a", new TextToHtmlOptions()), PlainText.ToHtml("see https://x.example/a", null));
        }

        [Theory]
        [InlineData(LinkHandling.Active, " href=\"https://x.example/a\"")]
        [InlineData(LinkHandling.Inert, " data-chuvadi-href=\"https://x.example/a\"")]
        [InlineData(LinkHandling.Rewrite, " href=\"#https%3A%2F%2Fx.example%2Fa\"")]
        public void EveryLinkHandlingValueIsAvailable(LinkHandling mode, string expected)
        {
            string html = PlainText.ToHtml("https://x.example/a", new TextToHtmlOptions { Links = mode, WrapperClass = null });
            Assert.Contains(expected, html, System.StringComparison.Ordinal);
        }
    }
}

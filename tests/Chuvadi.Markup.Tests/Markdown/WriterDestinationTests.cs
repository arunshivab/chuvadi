using Chuvadi.Markup.Markdown;

namespace Chuvadi.Markup.Tests.Markdown
{
    /// <summary>D-431 (Audit B M-04): the writer's link destinations.</summary>
    public class WriterDestinationTests
    {
        private static string RoundTrip(string md, out string written)
        {
            var doc = MarkdownParser.Parse(md);
            written = MarkdownWriter.Write(doc);
            Assert.Equal(MarkdownHtmlRenderer.Render(doc), MarkdownConverter.ToHtml(written));
            return written;
        }

        [Theory]
        [InlineData("[l](https://x.example)", "[l](https://x.example)")]
        [InlineData("[l](/a/b?c=d#e \"t\")", "[l](/a/b?c=d#e \"t\")")]
        [InlineData("![i](p.png)", "![i](p.png)")]
        [InlineData("[l](https://en.wikipedia.org/wiki/A_(b))", "[l](https://en.wikipedia.org/wiki/A_(b))")]
        [InlineData("[l](a&b)", "[l](a&b)")]
        [InlineData("[l](a&amp;b)", "[l](a&b)")]
        public void BareFormWhenSafe(string md, string expected)
        {
            Assert.Equal(expected, RoundTrip(md, out _).TrimEnd('\n'));
        }

        [Theory]
        [InlineData("[l](</a b>)", "[l](</a b>)")]
        [InlineData("[l](<>)", "[l](<>)")]
        [InlineData("[l](<a(b>)", "[l](<a(b>)")]
        [InlineData("[l](<a)b>)", "[l](<a)b>)")]
        [InlineData("[l](a(((b))))", "[l](a(((b))))")]
        [InlineData("[l](<a((((b))))>)", "[l](<a((((b))))>)")]
        public void PointyFormWhenNeeded(string md, string expected)
        {
            Assert.Equal(expected, RoundTrip(md, out _).TrimEnd('\n'));
        }

        [Theory]
        [InlineData("[l](a\\&amp;b)")]
        [InlineData("[l](a\\&#35;b)")]
        [InlineData("[l](a\\&#x22;b)")]
        public void LiteralTextThatLooksLikeAReference_StaysEscaped(string md)
        {
            string written = RoundTrip(md, out _);
            Assert.Contains("\\&", written);
        }

        [Fact]
        public void BackslashesAreEscaped()
        {
            string written = RoundTrip("[l](a\\\\b)", out _);
            Assert.Contains("(a\\\\b)", written);
        }

        [Theory]
        [InlineData("note:[a](b) end")]
        [InlineData("me@[a](b) end")]
        [InlineData("x.www.[a](b) end")]
        [InlineData("*x[a](b)*")]
        [InlineData("[go to https://x.y](https://x.y)")]
        public void NextToAnAutolinkCandidate_KeepsThePointyForm(string md)
        {
            string written = RoundTrip(md, out _);
            Assert.Contains("](<", written);
        }

        [Fact]
        public void WwwInLinkTextIsEscaped_SoTheBareFormIsSafe()
        {
            // D-509 (MK-05): text never starts an extended autolink, so "www." in link text is written "www\." and the
            // destination needs no pointy brackets; the HTML is unchanged (RoundTrip checks it)
            string written = RoundTrip("[www.x.y](https://x.y) z", out _);
            Assert.Contains("[www\\.x.y](https://x.y)", written);
        }

        [Fact]
        public void Definitions_UseTheBareFormToo()
        {
            var doc = MarkdownParser.Parse("[a][r]\n\n[r]: /u \"t\"\n");
            string md = MarkdownWriter.Write(doc, new MarkdownWriterOptions { PreserveReferenceLinks = true });
            Assert.Contains("[r]: /u \"t\"", md);
            Assert.Equal(MarkdownHtmlRenderer.Render(doc), MarkdownConverter.ToHtml(md));
        }

        [Fact]
        public void LongRunsBeforeALink_StayLinear()
        {
            string md = string.Concat(Enumerable.Repeat("x[a](b)", 50_000));
            var sw = CpuWatch.StartNew();
            RoundTrip(md, out _);
            Assert.True(sw.Elapsed.TotalSeconds < 10, "took " + sw.Elapsed.TotalSeconds);
        }
    }
}

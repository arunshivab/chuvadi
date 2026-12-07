using Chuvadi.Markup.Markdown;

namespace Chuvadi.Markup.Tests.Markdown
{
    /// <summary>T4a (D-429): a leading U+FEFF in Markdown is an encoding signature, not content.</summary>
    public class BomTests
    {
        private const string Bom = "\uFEFF";

        [Fact]
        public void LeadingBom_IsNotContent()
        {
            Assert.Equal(MarkdownConverter.ToHtml("# Heading\n\ntext"), MarkdownConverter.ToHtml(Bom + "# Heading\n\ntext"));
            Assert.Equal("<h1>Heading</h1>\n", MarkdownConverter.ToHtml(Bom + "# Heading"));
        }

        [Fact]
        public void Source_IsTheCallersString_AndSpansIndexIntoIt()
        {
            string input = Bom + "# Hi\n\n[x]: /u\n\n*a* [x]";
            var doc = MarkdownParser.Parse(input);
            Assert.Same(input, doc.Source);
            Assert.Equal(new SourceSpan(0, input.Length), doc.Span);
            var plain = MarkdownParser.Parse(input.Substring(1));
            var a = doc.Descendants().ToList();
            var b = plain.Descendants().ToList();
            Assert.Equal(b.Count, a.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.Equal(b[i].Kind, a[i].Kind);
                Assert.Equal(b[i].Span.Start + 1, a[i].Span.Start);
                Assert.Equal(b[i].Span.Length, a[i].Span.Length);
                Assert.Equal(input.Substring(a[i].Span.Start, a[i].Span.Length), plain.Source.Substring(b[i].Span.Start, b[i].Span.Length));
            }
            var def = doc.LinkDefinitions.Values.Single();
            Assert.Equal(plain.LinkDefinitions.Values.Single().Span.Start + 1, def.Span.Start);
            Assert.StartsWith("[x]: /u", input.Substring(def.Span.Start));
        }

        [Fact]
        public void SecondBom_IsContent()
        {
            Assert.Equal("<p>\uFEFF# x</p>\n", MarkdownConverter.ToHtml(Bom + Bom + "# x"));
            Assert.Equal("<p>a\uFEFF</p>\n", MarkdownConverter.ToHtml("a\uFEFF"));
        }

        [Fact]
        public void BomOnly_IsAnEmptyDocument()
        {
            var doc = MarkdownParser.Parse(Bom);
            Assert.Empty(doc.Children);
            Assert.Equal(string.Empty, MarkdownConverter.ToHtml(Bom));
        }

        [Fact]
        public void TextReader_WithBom_IsTheSame()
        {
            var a = MarkdownConverter.ToHtml(Bom + "- a\n- b");
            using var r = new StringReader(Bom + "- a\n- b");
            Assert.Equal(a, MarkdownHtmlRenderer.Render(MarkdownParser.Parse(r)));
        }

        [Fact]
        public void Bom_CountsTowardsTheInputLimit()
        {
            var o = new MarkdownOptions { Limits = new MarkupLimits { MaxInputChars = 3 } };
            Assert.Single(MarkdownParser.Parse("abc", o).Children);
            Assert.Throws<MarkupLimitExceededException>(() => MarkdownParser.Parse(Bom + "abc", o));
        }

        [Fact]
        public void Writer_DoesNotWriteTheBom()
        {
            string md = MarkdownWriter.Write(MarkdownParser.Parse(Bom + "# T"));
            Assert.False(md.StartsWith(Bom, StringComparison.Ordinal));
            Assert.Contains("# T", md);
        }

        [Fact]
        public void SourcePositions_CountTheBomAsColumnOne()
        {
            string html = MarkdownHtmlRenderer.Render(MarkdownParser.Parse(Bom + "# T"), new MarkdownHtmlOptions { SourcePositions = true });
            Assert.Contains("data-sourcepos=\"1:2-1:4\"", html);
        }
    }
}

using System.Text.RegularExpressions;
using Chuvadi.Markup.Html;
using Chuvadi.Markup.Markdown;
using Chuvadi.Markup.Text;

namespace Chuvadi.Markup.Tests
{
    /// <summary>T4b (D-429): every options class defaults to MarkupLimits.Strict(); new MarkupLimits() is the trusted-input set.</summary>
    public class StrictDefaultsTests
    {
        private static void AssertStrict(MarkupLimits l)
        {
            var s = MarkupLimits.Strict();
            Assert.Equal(s.MaxInputChars, l.MaxInputChars);
            Assert.Equal(s.MaxNodes, l.MaxNodes);
            Assert.Equal(s.MaxNestingDepth, l.MaxNestingDepth);
            Assert.Equal(s.MaxParserWorkPerChar, l.MaxParserWorkPerChar);
            Assert.Equal(s.MaxAttributesPerElement, l.MaxAttributesPerElement);
            Assert.Equal(s.MaxAttributeValueChars, l.MaxAttributeValueChars);
            Assert.Equal(s.MaxOutputChars, l.MaxOutputChars);
            Assert.Equal(s.MaxDataUriBytes, l.MaxDataUriBytes);
            Assert.Equal(s.MaxTableColumns, l.MaxTableColumns);
            Assert.Equal(s.MaxTableCells, l.MaxTableCells);
            Assert.Equal(s.MaxLinkReferenceDefinitions, l.MaxLinkReferenceDefinitions);
            Assert.Equal(s.MaxRecordedErrors, l.MaxRecordedErrors);
            Assert.Equal(s.MaxLines, l.MaxLines);
            Assert.Equal(s.MaxLineChars, l.MaxLineChars);
        }

        [Fact] public void MarkdownOptions_DefaultIsStrict() => AssertStrict(new MarkdownOptions().Limits);
        [Fact] public void MarkdownOptions_Gfm_IsStrict() => AssertStrict(MarkdownOptions.Gfm().Limits);
        [Fact] public void MarkdownOptions_CommonMark_IsStrict() => AssertStrict(MarkdownOptions.CommonMark().Limits);
        [Fact] public void MarkdownHtmlOptions_DefaultIsStrict() => AssertStrict(new MarkdownHtmlOptions().Limits);
        [Fact] public void HtmlParserOptions_DefaultIsStrict() => AssertStrict(new HtmlParserOptions().Limits);
        [Fact] public void TextToHtmlOptions_DefaultIsStrict() => AssertStrict(new TextToHtmlOptions().Limits);
        [Fact] public void PlainTextReadOptions_DefaultIsStrict() => AssertStrict(new PlainTextReadOptions().Limits);

        [Fact]
        public void EachOptionsObject_HasItsOwnLimits()
        {
            var a = new MarkdownOptions();
            var b = new MarkdownOptions();
            a.Limits.MaxNodes = 5;
            Assert.NotEqual(5, b.Limits.MaxNodes);
        }

        [Fact]
        public void TrustedSet_IsUnchangedFrom12()
        {
            var t = new MarkupLimits();
            Assert.Equal(32 * 1024 * 1024, t.MaxInputChars);
            Assert.Equal(4 * 1024 * 1024, t.MaxNodes);
            Assert.Equal(512, t.MaxNestingDepth);
            Assert.Equal(64, t.MaxParserWorkPerChar);
            Assert.Equal(128L * 1024 * 1024, t.MaxOutputChars);
        }

        [Fact]
        public void Markdown_Over8MiChars_ThrowsByDefault_AndParsesWithTrustedLimits()
        {
            string big = new string('a', 8 * 1024 * 1024 + 1);
            var ex = Assert.Throws<MarkupLimitExceededException>(() => MarkdownParser.Parse(big));
            Assert.Equal(nameof(MarkupLimits.MaxInputChars), ex.LimitName);
            Assert.Throws<MarkupLimitExceededException>(() => MarkdownConverter.ToHtml(big));
            var doc = MarkdownParser.Parse(big, new MarkdownOptions { Limits = new MarkupLimits() });
            Assert.Single(doc.Children);
        }

        [Fact]
        public void Markdown_DepthDegradesAt256ByDefault()
        {
            string html = MarkdownConverter.ToHtml(string.Concat(Enumerable.Repeat("> ", 1000)) + "a");
            int depth = Regex.Matches(html, "<blockquote>").Count;
            Assert.InRange(depth, 250, 256);
            Assert.Contains("&gt; &gt;", html);
        }

        [Fact]
        public void Html_DepthIs256ByDefault()
        {
            var doc = HtmlParser.Parse(string.Concat(Enumerable.Repeat("<div>", 1000)) + "x");
            int max = 0;
            foreach (var n in doc.Descendants())
            {
                int d = 0;
                for (var p = n.Parent; p is not null; p = p.Parent) d++;
                if (d > max) max = d;
            }
            Assert.InRange(max, 250, 260);
        }

        [Fact]
        public void PlainTextToHtml_Over8MiChars_ThrowsByDefault()
        {
            string big = new string('a', 8 * 1024 * 1024 + 1);
            Assert.Throws<MarkupLimitExceededException>(() => PlainText.ToHtml(big));
            Assert.NotNull(PlainText.ToHtml(big, new TextToHtmlOptions { Limits = new MarkupLimits() }));
        }
    }
}

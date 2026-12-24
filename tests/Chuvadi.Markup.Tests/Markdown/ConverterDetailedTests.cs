using System.Linq;
using Chuvadi.Markup.Markdown;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Tests.Markdown
{
    /// <summary>D-509: MarkdownConverter.ToHtmlDetailed and SanitizeResult.ConversionWarnings.</summary>
    public class ConverterDetailedTests
    {
        [Theory]
        [InlineData("# Title\n\nSome *text* and [a link](http://x.y).\n")]
        [InlineData("[^1] note\n\n[^1]: the note\n")]
        [InlineData("```py title=\"a.py\"\nx\n```\n")]
        [InlineData("")]
        public void Text_is_exactly_what_ToHtml_returns(string md)
        {
            Assert.Equal(MarkdownConverter.ToHtml(md), MarkdownConverter.ToHtmlDetailed(md).Text);
        }

        [Fact]
        public void Clean_markdown_has_no_warnings()
        {
            Assert.Empty(MarkdownConverter.ToHtmlDetailed("# Title\n\nSome *text*.\n").Warnings);
        }

        [Fact]
        public void Parse_and_render_warnings_are_both_given()
        {
            // a duplicate footnote definition is found when parsing; a truncated info string when rendering
            var r = MarkdownConverter.ToHtmlDetailed("x[^a]\n\n[^a]: one\n\n[^a]: two\n\n```py title=\"a.py\"\nx\n```\n");
            Assert.Contains(r.Warnings, w => w.Code == MarkupWarningCode.DuplicateFootnoteDefinition);
            Assert.Contains(r.Warnings, w => w.Code == MarkupWarningCode.CodeInfoTruncated && w.Severity == MarkupWarningSeverity.ContentLoss);
        }

        [Fact]
        public void One_entry_per_code_with_the_counts_added()
        {
            var r = MarkdownConverter.ToHtmlDetailed("[x](javascript:a) [y](javascript:b)\n");
            var w = Assert.Single(r.Warnings, x => x.Code == MarkupWarningCode.UnsafeUrlRemoved);
            Assert.Equal(2, w.Count);
        }

        [Fact]
        public void ToSafeHtml_carries_the_markdown_stage_warnings()
        {
            var r = MarkdownConverter.ToSafeHtml("hello <b>raw</b>\n\n```py title=\"a.py\"\nx\n```\n");
            Assert.Contains(r.ConversionWarnings, w => w.Code == MarkupWarningCode.RawHtmlStripped);
            Assert.Contains(r.ConversionWarnings, w => w.Code == MarkupWarningCode.CodeInfoTruncated);
            Assert.Empty(HtmlSanitizer.Sanitize("<p>x</p>").ConversionWarnings);
        }
    }
}

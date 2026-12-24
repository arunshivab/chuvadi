using System.Linq;
using Chuvadi.Markup.Markdown;

namespace Chuvadi.Markup.Tests.Markdown
{
    /// <summary>
    /// D-544: two block quotes side by side in a tight list item (only a built tree has them: when parsed, their lines run
    /// together into one quote). The no-silent-drop guard found the case (seed 792517): written without a blank line, the
    /// second quote's code read back as more of the first quote's paragraph, and its text was lost.
    /// </summary>
    public class WriterAdjacentQuoteTests
    {
        private static MarkdownDocument Tree()
        {
            var first = new BlockQuote();
            var p = new Paragraph();
            p.AppendChild(new TextInline("quoted words"));
            first.AppendChild(p);
            var second = new BlockQuote();
            second.AppendChild(new CodeBlock { IsFenced = false, Code = "]\n&amp;[\n" });
            var item = new ListItem();
            item.AppendChild(first);
            item.AppendChild(second);
            var list = new ListBlock { ListKind = ListKind.Bullet, IsTight = true };
            list.AppendChild(item);
            var doc = new MarkdownDocument();
            doc.AppendChild(list);
            return doc;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void The_second_quote_keeps_its_code_and_the_join_is_reported(bool preserveStyle)
        {
            var r = MarkdownWriter.WriteDetailed(Tree(), new MarkdownWriterOptions { PreserveSourceStyle = preserveStyle });
            var back = MarkdownParser.Parse(r.Text);
            // the code block comes back, with its text, inside a quote inside the (still tight) list item
            var code = Assert.Single(back.Descendants().OfType<CodeBlock>());
            Assert.Equal("]\n&amp;[\n", code.Code);
            Assert.IsType<BlockQuote>(code.Parent);
            var list = Assert.Single(back.Descendants().OfType<ListBlock>());
            Assert.True(list.IsTight);
            Assert.Equal("quoted words", Assert.Single(back.Descendants().OfType<TextInline>()).Text);
            // the two quotes are written as one, which is reported
            Assert.Contains(r.Warnings, w => w.Code == MarkupWarningCode.FormattingNotExpressible);
        }

        [Fact]
        public void Quotes_apart_in_a_loose_list_stay_two()
        {
            var doc = Tree();
            ((ListBlock)doc.Children[0]).IsTight = false;
            var r = MarkdownWriter.WriteDetailed(doc);
            Assert.Equal(2, MarkdownParser.Parse(r.Text).Descendants().OfType<BlockQuote>().Count());
            Assert.DoesNotContain(r.Warnings, w => w.Code == MarkupWarningCode.FormattingNotExpressible);
        }
    }
}

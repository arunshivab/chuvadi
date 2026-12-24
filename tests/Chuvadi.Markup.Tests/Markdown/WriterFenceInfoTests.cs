using System.Linq;
using Chuvadi.Markup.Markdown;

namespace Chuvadi.Markup.Tests.Markdown
{
    /// <summary>
    /// D-580 (Auditor-2's r2 check, M-01): a code block whose info string starts with the fence character keeps its info
    /// string and its code. Before 2.1.0 r4 the info's tildes joined a tilde fence, the info lost them, and the shorter
    /// closing fence no longer closed, so the code gained a "~~~" line, with no warning.
    /// </summary>
    public class WriterFenceInfoTests
    {
        [Theory]
        [InlineData("```~~~py\nx = 1\n```\n", '~', false)]
        [InlineData("```~~~py\nx = 1\n```\n", '~', true)]
        [InlineData("```~\nx\n```\n", '~', false)]
        [InlineData("~~~~ ~~~~~~ a~b\nx\n~~~~\n", '~', true)]
        [InlineData("~~~~ ~~~~~~ a~b\nx\n~~~~\n", '`', false)]
        [InlineData("~~~ `x`\ny\n~~~\n", '`', false)]
        [InlineData("``` ~~~\n~~~~\n```\n", '~', false)]
        public void Info_string_and_code_read_back_the_same(string markdown, char fence, bool preserve)
        {
            var doc = MarkdownParser.Parse(markdown);
            var before = (CodeBlock)doc.Children.Single();
            var r = MarkdownWriter.WriteDetailed(doc, new MarkdownWriterOptions { FenceChar = fence, PreserveSourceStyle = preserve });
            var after = MarkdownParser.Parse(r.Text).Children.OfType<CodeBlock>().ToList();
            Assert.Single(after);
            Assert.Equal(before.Info, after[0].Info);
            Assert.Equal(before.Code, after[0].Code);
            Assert.Empty(r.Warnings);
            Assert.Equal(MarkdownHtmlRenderer.Render(doc), MarkdownHtmlRenderer.Render(MarkdownParser.Parse(r.Text)));
        }
    }
}

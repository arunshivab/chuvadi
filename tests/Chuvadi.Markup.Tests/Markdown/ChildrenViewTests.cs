using Chuvadi.Markup.Markdown;

namespace Chuvadi.Markup.Tests.Markdown
{
    /// <summary>T5 (D-429): Children is a live view, including one taken from an empty container.</summary>
    public class ChildrenViewTests
    {
        [Fact]
        public void ViewOfEmptyContainer_SeesLaterChildren()
        {
            var p = new Paragraph();
            var view = p.Children;
            Assert.Empty(view);
            p.AppendChild(new TextInline("a"));
            Assert.Single(view);
            p.AppendChild(new TextInline("b"));
            Assert.Equal(2, view.Count);
            Assert.Same(view, p.Children);
        }

        [Fact]
        public void ViewOfEmptyDocument_SeesLaterBlocks()
        {
            var doc = MarkdownParser.Parse(string.Empty);
            var view = doc.Children;
            doc.AppendChild(new Paragraph());
            Assert.Single(view);
        }

        [Fact]
        public void ViewSurvivesRemovalToEmpty()
        {
            var p = new Paragraph();
            var t = new TextInline("a");
            p.AppendChild(t);
            var view = p.Children;
            Assert.True(p.RemoveChild(t));
            Assert.Empty(view);
            p.AppendChild(new TextInline("b"));
            Assert.Single(view);
        }

        [Fact]
        public void LeafNode_ChildrenIsEmptyAndCannotGrow()
        {
            var t = new TextInline("a");
            Assert.False(t.CanHaveChildren);
            Assert.Empty(t.Children);
            Assert.ThrowsAny<InvalidOperationException>(() => t.AppendChild(new TextInline("b")));
            Assert.Empty(t.Children);
        }

        [Fact]
        public void ParsedEmptyContainers_GiveLiveViews()
        {
            var doc = MarkdownParser.Parse("- \n\n| a |\n|---|\n|  |\n");
            foreach (var n in doc.Descendants().Where(n => n.CanHaveChildren && n.Children.Count == 0).ToList())
            {
                var view = n.Children;
                n.AppendChild(new TextInline("x"));
                Assert.Single(view);
            }
        }
    }
}

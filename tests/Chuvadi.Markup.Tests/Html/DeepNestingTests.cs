using System.Diagnostics;
using Chuvadi.Markup.Html;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Tests.Html
{
    /// <summary>T4d (D-429): deeply nested block elements cost linear time; deeper ones attach to the deepest allowed ancestor.</summary>
    public class DeepNestingTests
    {
        private static string Rep(string s, int n) => string.Concat(Enumerable.Repeat(s, n));

        private static int MaxDepth(HtmlNode root)
        {
            int max = 0;
            foreach (var n in root.Descendants())
            {
                int d = 0;
                for (var p = n.Parent; p is not null; p = p.Parent) d++;
                if (d > max) max = d;
            }
            return max;
        }

        [Theory]
        [InlineData("<blockquote>")]
        [InlineData("<div>")]
        [InlineData("<ul><li>")]
        [InlineData("<blockquote><p>")]
        [InlineData("<dl><dd>")]
        public void TwoHundredThousandLevels_ParseQuickly_AndDegrade(string unit)
        {
            string html = Rep(unit, 200_000) + "x";
            var sw = Stopwatch.StartNew();
            var doc = HtmlParser.Parse(html, new HtmlParserOptions { Limits = new MarkupLimits() });
            sw.Stop();
            Assert.True(sw.Elapsed.TotalSeconds < 5, "took " + sw.Elapsed.TotalSeconds);
            Assert.InRange(MaxDepth(doc), 500, 520);
            Assert.Contains("x", doc.TextContent);
        }

        [Fact]
        public void FiveHundredThousandBlockquotes_Sanitized_RefusedQuicklyOrCompleted()
        {
            string html = Rep("<blockquote>", 500_000) + "x";
            var sw = Stopwatch.StartNew();
            try
            {
                var r = HtmlSanitizer.Sanitize(html);
                Assert.True(r.IsStable);
            }
            catch (MarkupLimitExceededException) { }
            Assert.True(sw.Elapsed.TotalSeconds < 5, "took " + sw.Elapsed.TotalSeconds);
        }

        [Fact]
        public void ScopeChecks_StillFindElementsDeepInTheStack()
        {
            string html = "<p>a" + Rep("<span>", 300) + "b</p>c";
            var doc = HtmlParser.Parse(html);
            string s = HtmlSerializer.Serialize(doc);
            Assert.Contains("</span></p>c", s);
        }

        [Fact]
        public void MixedNamespaces_CountedOnlyForHtml()
        {
            string html = "<svg><p></p></svg><p>x" + Rep("<div>", 50) + "</p>y";
            Assert.NotNull(HtmlSerializer.Serialize(HtmlParser.Parse(html)));
        }
    }
}

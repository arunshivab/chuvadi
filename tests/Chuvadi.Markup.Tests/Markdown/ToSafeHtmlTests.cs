using Chuvadi.Markup.Html;
using Chuvadi.Markup.Markdown;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Tests.Markdown
{
    /// <summary>T4c (D-429, Audit B M-01): the one safe path for untrusted Markdown.</summary>
    public class ToSafeHtmlTests
    {
        [Fact]
        public void AuditB_M01_RemoteImageIsBlockedAndReported()
        {
            string md = "![i](http://tracker.example/p.png) [x](javascript:alert(1))";
            Assert.Contains("src=\"http://tracker.example/p.png\"", MarkdownConverter.ToHtml(md));
            SanitizeResult r = MarkdownConverter.ToSafeHtml(md);
            Assert.DoesNotContain("tracker.example/p.png\"", r.Html.Replace("data-chuvadi-href", "x"));
            Assert.DoesNotContain("<img src=", r.Html);
            Assert.Contains(r.BlockedResources, b => b.Url == "http://tracker.example/p.png");
            Assert.DoesNotContain("javascript", r.Html);
        }

        [Fact]
        public void LinksAreInertByDefault()
        {
            SanitizeResult r = MarkdownConverter.ToSafeHtml("[site](https://x.example/a)");
            Assert.DoesNotContain("href=\"https://x.example/a\"", r.Html.Replace("data-chuvadi-href", "x"));
            Assert.Contains("data-chuvadi-href=\"https://x.example/a\"", r.Html);
        }

        [Fact]
        public void RawHtml_IsStrippedByDefault()
        {
            SanitizeResult r = MarkdownConverter.ToSafeHtml("a <b>bold</b> <script>alert(1)</script> c");
            Assert.DoesNotContain("<script", r.Html);
            Assert.DoesNotContain("<b>", r.Html);
            Assert.DoesNotContain("&lt;b&gt;", r.Html);
        }

        [Fact]
        public void Passthrough_KeepsWhatThePolicyAllows_AndStillSanitizes()
        {
            SanitizeResult r = MarkdownConverter.ToSafeHtml("a <b>bold</b> <img src=x onerror=alert(1)> <script>alert(1)</script>",
                htmlOptions: new MarkdownHtmlOptions { RawHtml = RawHtmlMode.Passthrough, UnsafeUrls = UnsafeUrlPolicy.Keep });
            Assert.Contains("<b>bold</b>", r.Html);
            Assert.DoesNotContain("onerror", r.Html);
            Assert.DoesNotContain("<script", r.Html);
        }

        [Fact]
        public void PolicyCanMakeLinksActive()
        {
            SanitizeResult r = MarkdownConverter.ToSafeHtml("[site](https://x.example/a)", new SanitizerPolicy { Links = LinkHandling.Active });
            Assert.Contains("href=\"https://x.example/a\"", r.Html);
        }

        [Fact]
        public void OutputIsStable_AndParsesWithoutActiveContent()
        {
            SanitizeResult r = MarkdownConverter.ToSafeHtml("# T\n\n| a | b |\n|---|---|\n| <iframe src=x> | ![](cid:abc) |\n\n- [ ] task\n\n```js\nalert(1)\n```");
            Assert.True(r.IsStable);
            var doc = HtmlParser.Parse(r.Html);
            Assert.DoesNotContain(doc.Descendants().OfType<HtmlElement>(), e => e.LocalName is "script" or "iframe" || e.Attributes.Any(a => a.LocalName.StartsWith("on", StringComparison.Ordinal)));
            Assert.Contains(r.BlockedResources, b => b.Url == "cid:abc");
        }

        [Fact]
        public void LimitsAreStrictByDefault()
        {
            Assert.Throws<MarkupLimitExceededException>(() => MarkdownConverter.ToSafeHtml(new string('a', 8 * 1024 * 1024 + 1)));
        }

        [Fact]
        public void NullAndCancellation()
        {
            Assert.Throws<ArgumentNullException>(() => MarkdownConverter.ToSafeHtml(null!));
            using var c = new CancellationTokenSource();
            c.Cancel();
            Assert.Throws<OperationCanceledException>(() => MarkdownConverter.ToSafeHtml("a", cancellationToken: c.Token));
        }
    }
}

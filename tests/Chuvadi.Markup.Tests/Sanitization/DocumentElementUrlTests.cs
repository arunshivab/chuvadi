using System.Collections.Generic;
using System.Linq;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Tests.Sanitization
{
    /// <summary>
    /// D-1437: the attributes of the document's own &lt;html&gt;, &lt;head&gt; and &lt;body&gt; that don't reach the output list
    /// their addresses in <see cref="SanitizeResult.BlockedResources"/>, as D-1418 does for any other dropped attribute.
    /// The HTML written is unchanged.
    /// </summary>
    public class DocumentElementUrlTests
    {
        private static List<(string Url, ResourceKind Kind, string Element, string? Attribute)> Blocked(SanitizeResult r)
            => r.BlockedResources.Select(b => (b.Url, b.Kind, b.Element, b.Attribute)).ToList();

        private static void SameHtmlAs(string html, string without, SanitizerPolicy policy)
            => Assert.Equal(HtmlSanitizer.Sanitize(without, policy).Html, HtmlSanitizer.Sanitize(html, policy).Html);

        [Fact]
        public void Head_profile_is_listed()
        {
            string html = "<html><head profile=\"https://x.test/profile\"><title>t</title></head><body><p>b</p></body></html>";
            var r = HtmlSanitizer.Sanitize(html, new SanitizerPolicy());
            Assert.Equal(new[] { ("https://x.test/profile", ResourceKind.Other, "head", (string?)"profile") }, Blocked(r));
            SameHtmlAs(html, "<html><head><title>t</title></head><body><p>b</p></body></html>", new SanitizerPolicy());
        }

        [Fact]
        public void Head_profile_with_several_addresses_lists_each()
        {
            var r = HtmlSanitizer.Sanitize("<html><head profile=\"https://x.test/p1 https://x.test/p2\"></head><body>b</body></html>", new SanitizerPolicy());
            Assert.Equal(new[]
            {
                ("https://x.test/p1", ResourceKind.Other, "head", (string?)"profile"),
                ("https://x.test/p2", ResourceKind.Other, "head", "profile"),
            }, Blocked(r));
        }

        [Fact]
        public void Html_manifest_is_listed_and_still_recorded_as_a_removed_attribute()
        {
            string html = "<html manifest=\"https://x.test/app.appcache\"><head></head><body><p>b</p></body></html>";
            var r = HtmlSanitizer.Sanitize(html, new SanitizerPolicy());
            Assert.Equal(new[] { ("https://x.test/app.appcache", ResourceKind.Other, "html", (string?)"manifest") }, Blocked(r));
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedAttribute && a.Element == "html" && a.Attribute == "manifest");
            SameHtmlAs(html, "<html><head></head><body><p>b</p></body></html>", new SanitizerPolicy());
        }

        [Fact]
        public void Body_background_not_carried_is_listed_as_an_image()
        {
            var p = new SanitizerPolicy { TransferBodyStyle = false };
            string html = "<body background=\"https://x.test/bg.png\"><p>b</p></body>";
            var r = HtmlSanitizer.Sanitize(html, p);
            Assert.Equal(new[] { ("https://x.test/bg.png", ResourceKind.Image, "body", (string?)"background") }, Blocked(r));
            SameHtmlAs(html, "<body><p>b</p></body>", p);
        }

        [Fact]
        public void Body_background_carried_as_style_is_listed_once_as_before()
        {
            var r = HtmlSanitizer.Sanitize("<body background=\"https://x.test/bg.png\"><p>b</p></body>", new SanitizerPolicy());
            Assert.Equal(new[] { ("https://x.test/bg.png", ResourceKind.Image, "body", (string?)"style") }, Blocked(r));
        }

        [Fact]
        public void Document_attributes_without_addresses_list_nothing()
        {
            var r = HtmlSanitizer.Sanitize("<html lang=\"ta\" dir=\"ltr\" class=\"x\"><head id=\"h\"></head><body onload=\"x()\"><p>b</p></body></html>", new SanitizerPolicy());
            Assert.Empty(r.BlockedResources);
        }
    }
}

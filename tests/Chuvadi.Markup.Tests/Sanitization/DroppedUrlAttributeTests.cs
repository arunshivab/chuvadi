using System.Collections.Generic;
using System.Linq;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Tests.Sanitization
{
    /// <summary>
    /// D-1418: every address that a kept or unwrapped element carried, and that the sanitizer drops, is listed in
    /// <see cref="SanitizeResult.BlockedResources"/> (the list Docs and Layout read), the way a blocked <c>img src</c> is.
    /// The HTML written is unchanged: the only difference is the report.
    /// </summary>
    public class DroppedUrlAttributeTests
    {
        private static SanitizerPolicy Default() => new SanitizerPolicy();

        private static List<(string Url, ResourceKind Kind, string Element, string? Attribute)> Blocked(SanitizeResult r)
            => r.BlockedResources.Select(b => (b.Url, b.Kind, b.Element, b.Attribute)).ToList();

        /// <summary>The HTML must be exactly what the same input gives without the attribute: only the report grows.</summary>
        private static void SameHtmlAs(string html, string withoutAttribute, SanitizerPolicy policy)
            => Assert.Equal(HtmlSanitizer.Sanitize(withoutAttribute, policy).Html, HtmlSanitizer.Sanitize(html, policy).Html);

        // ---------------- the finding: img srcset ----------------

        [Fact]
        public void Img_srcset_addresses_are_listed_like_a_blocked_src()
        {
            string html = "<img src=\"https://x.test/a.png\" srcset=\"https://x.test/a1.png 1x, https://x.test/a2.png 2x\" alt=\"a\">";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[]
            {
                ("https://x.test/a.png", ResourceKind.Image, "img", (string?)"src"),
                ("https://x.test/a1.png", ResourceKind.Image, "img", "srcset"),
                ("https://x.test/a2.png", ResourceKind.Image, "img", "srcset"),
            }, Blocked(r));
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.BlockedResource && a.Attribute == "srcset" && a.Detail == "https://x.test/a2.png");
            SameHtmlAs(html, "<img src=\"https://x.test/a.png\" alt=\"a\">", Default());
        }

        [Fact]
        public void An_img_with_only_srcset_reports_every_candidate()
        {
            string html = "<img srcset=\"https://x.test/only1.png 1x, https://x.test/only2.png 2x\" alt=\"b\">";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[] { "https://x.test/only1.png", "https://x.test/only2.png" }, r.BlockedResources.Select(b => b.Url));
            Assert.All(r.BlockedResources, b => Assert.Equal(ResourceKind.Image, b.Kind));
            SameHtmlAs(html, "<img alt=\"b\">", Default());
        }

        // WHATWG HTML, "parse a srcset attribute": a URL is a run of non-whitespace; trailing commas end it; commas inside
        // parentheses in descriptors don't split candidates.
        [Theory]
        [InlineData("a.png", new[] { "a.png" })]
        [InlineData("a.png 1x,b.png 2x", new[] { "a.png", "b.png" })]
        [InlineData("a.png,b.png", new[] { "a.png,b.png" })]
        [InlineData("a.png, b.png", new[] { "a.png", "b.png" })]
        [InlineData("a.png,, ,b.png 2x", new[] { "a.png", "b.png" })]
        [InlineData(" ,\t\n a.png 100w (x, y), b.png 2x", new[] { "a.png", "b.png" })]
        [InlineData("a.png 1x (unclosed, b.png 2x", new[] { "a.png" })]
        [InlineData("", new string[0])]
        [InlineData(" , , ", new string[0])]
        public void Srcset_is_split_as_the_html_spec_parses_it(string srcset, string[] urls)
        {
            Assert.Equal(urls, SrcsetUrls.Parse(srcset));
        }

        [Fact]
        public void A_data_url_with_commas_in_srcset_is_one_candidate_shortened_like_a_blocked_data_src()
        {
            string data = "data:image/png;base64," + new string('A', 100);
            var r = HtmlSanitizer.Sanitize("<img srcset=\"" + data + " 2x, https://x.test/c.png 1x\" alt=\"c\">", Default());
            Assert.Equal(new[] { data.Substring(0, 64) + "...", "https://x.test/c.png" }, r.BlockedResources.Select(b => b.Url));
        }

        [Fact]
        public void Srcset_allowed_by_a_policy_is_still_removed_but_now_recorded_and_listed()
        {
            var p = Default();
            p.AllowAttributes("img", "srcset");
            string html = "<img src=\"data:image/png;base64,iVBORw0KGgo=\" srcset=\"https://x.test/hi.png 2x\" alt=\"d\">";
            var r = HtmlSanitizer.Sanitize(html, p);
            Assert.Equal(new[] { ("https://x.test/hi.png", ResourceKind.Image, "img", (string?)"srcset") }, Blocked(r));
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedAttribute && a.Element == "img" && a.Attribute == "srcset");
            SameHtmlAs(html, "<img src=\"data:image/png;base64,iVBORw0KGgo=\" alt=\"d\">", p);
        }

        [Fact]
        public void Picture_source_srcset_is_listed_when_media_is_allowed()
        {
            var p = new SanitizerPolicy { AllowMedia = true };
            string html = "<picture><source srcset=\"https://x.test/p1.webp 1x, https://x.test/p2.webp 2x\" type=\"image/webp\"><img src=\"https://x.test/p.png\" alt=\"e\"></picture>";
            var r = HtmlSanitizer.Sanitize(html, p);
            Assert.Contains(("https://x.test/p1.webp", ResourceKind.Image, "source", (string?)"srcset"), Blocked(r));
            Assert.Contains(("https://x.test/p2.webp", ResourceKind.Image, "source", (string?)"srcset"), Blocked(r));
            SameHtmlAs(html, "<picture><source type=\"image/webp\"><img src=\"https://x.test/p.png\" alt=\"e\"></picture>", p);
        }

        // ---------------- other address attributes the sanitizer drops ----------------

        [Fact]
        public void Lowsrc_dynsrc_and_longdesc_are_listed()
        {
            string html = "<img src=\"https://x.test/l.png\" lowsrc=\"https://x.test/low.png\" dynsrc=\"https://x.test/dyn.avi\" longdesc=\"https://x.test/desc.html\" alt=\"f\">";
            var r = HtmlSanitizer.Sanitize(html, Default());
            var b = Blocked(r);
            Assert.Contains(("https://x.test/low.png", ResourceKind.Image, "img", (string?)"lowsrc"), b);
            Assert.Contains(("https://x.test/dyn.avi", ResourceKind.Media, "img", (string?)"dynsrc"), b);
            Assert.Contains(("https://x.test/desc.html", ResourceKind.Other, "img", (string?)"longdesc"), b);
            SameHtmlAs(html, "<img src=\"https://x.test/l.png\" alt=\"f\">", Default());
        }

        [Fact]
        public void Ping_addresses_are_listed_one_by_one()
        {
            string html = "<p><a href=\"https://x.test/\" ping=\"https://t.test/p1 https://t.test/p2\">t</a></p>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[]
            {
                ("https://t.test/p1", ResourceKind.Other, "a", (string?)"ping"),
                ("https://t.test/p2", ResourceKind.Other, "a", "ping"),
            }, Blocked(r));
            SameHtmlAs(html, "<p><a href=\"https://x.test/\">t</a></p>", Default());
        }

        [Fact]
        public void A_cite_that_is_dropped_is_listed_and_a_kept_one_is_not()
        {
            string html = "<blockquote cite=\"cid:abc\">q</blockquote><del cite=\"https://x.test/ok\">d</del>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[] { ("cid:abc", ResourceKind.Other, "blockquote", (string?)"cite") }, Blocked(r));
            SameHtmlAs(html, "<blockquote>q</blockquote><del cite=\"https://x.test/ok\">d</del>", Default());
        }

        [Fact]
        public void A_link_with_an_unsafe_scheme_is_listed()
        {
            string html = "<p><a href=\"javascript:alert(1)\">j</a></p>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[] { ("javascript:alert(1)", ResourceKind.Link, "a", (string?)"href") }, Blocked(r));
            SameHtmlAs(html, "<p><a>j</a></p>", Default());
        }

        [Fact]
        public void A_neutralized_link_is_not_listed_its_address_is_kept()
        {
            var r = HtmlSanitizer.Sanitize("<p><a href=\"https://x.test/\">t</a></p>", Default());
            Assert.Empty(r.BlockedResources);
            Assert.Contains("https://x.test/", r.Html);
        }

        [Fact]
        public void Formaction_on_kept_controls_and_action_on_an_unwrapped_form_are_listed()
        {
            var p = new SanitizerPolicy { AllowFormControls = true };
            string html = "<form action=\"https://x.test/post\"><button formaction=\"https://x.test/f\">b</button></form>";
            var b = Blocked(HtmlSanitizer.Sanitize(html, p));
            Assert.Contains(("https://x.test/post", ResourceKind.Other, "form", (string?)"action"), b);
            Assert.Contains(("https://x.test/f", ResourceKind.Other, "button", (string?)"formaction"), b);
            SameHtmlAs(html, "<form><button>b</button></form>", p);
        }

        [Fact]
        public void An_unwrapped_object_lists_its_data()
        {
            string html = "<object data=\"https://x.test/o.swf\">fallback</object>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[] { ("https://x.test/o.swf", ResourceKind.Other, "object", (string?)"data") }, Blocked(r));
            SameHtmlAs(html, "<object>fallback</object>", Default());
        }

        [Fact]
        public void A_src_on_an_element_with_no_resource_rule_is_listed()
        {
            var p = Default();
            p.AllowAttributes("span", "src");
            string html = "<span src=\"https://x.test/s\">s</span>";
            var r = HtmlSanitizer.Sanitize(html, p);
            Assert.Equal(new[] { ("https://x.test/s", ResourceKind.Other, "span", (string?)"src") }, Blocked(r));
            SameHtmlAs(html, "<span>s</span>", p);
        }

        [Fact]
        public void Attributes_that_carry_no_address_report_nothing()
        {
            var r = HtmlSanitizer.Sanitize("<p onclick=\"x()\" foo=\"https://x.test/not-a-url-attribute\">p</p>", Default());
            Assert.Empty(r.BlockedResources);
        }

        [Fact]
        public void An_empty_address_attribute_reports_nothing()
        {
            var r = HtmlSanitizer.Sanitize("<img srcset=\"  \" lowsrc=\"\" alt=\"g\">", Default());
            Assert.Empty(r.BlockedResources);
        }

        [Fact]
        public void The_same_address_twice_is_listed_once()
        {
            var r = HtmlSanitizer.Sanitize("<img src=\"https://x.test/same.png\" srcset=\"https://x.test/same.png 1x\" alt=\"h\">", Default());
            Assert.Single(r.BlockedResources);
        }
    }
}

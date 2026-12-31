using System.Collections.Generic;
using System.Linq;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Tests.Sanitization
{
    /// <summary>
    /// D-1447: how <see cref="SanitizeResult.BlockedResources"/> and its actions are filled.
    /// F-1: a fragment-only address (<c>#x</c>) is never listed, on the HTML path as on the SVG and MathML path.
    /// F-2: one <see cref="SanitizerActionKind.BlockedResource"/> action per listed entry, not per occurrence, so repeated
    /// addresses can't push other actions off the <see cref="MarkupLimits.MaxRecordedErrors"/> cap.
    /// The HTML written is unchanged.
    /// </summary>
    public class BlockedResourceReportTests
    {
        private static SanitizerPolicy Default() => new SanitizerPolicy();

        private static List<(string Url, ResourceKind Kind, string Element, string? Attribute)> Blocked(SanitizeResult r)
            => r.BlockedResources.Select(b => (b.Url, b.Kind, b.Element, b.Attribute)).ToList();

        private static int BlockedActions(SanitizeResult r) => r.Actions.Count(a => a.Kind == SanitizerActionKind.BlockedResource);

        private static void SameHtmlAs(string html, string without, SanitizerPolicy policy)
            => Assert.Equal(HtmlSanitizer.Sanitize(without, policy).Html, HtmlSanitizer.Sanitize(html, policy).Html);

        // ---------------- F-1: fragments ----------------

        [Fact]
        public void A_fragment_link_inside_a_removed_element_is_not_listed()
        {
            string html = "<p>a</p><video><a href=\"#v\">x</a></video>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Empty(r.BlockedResources);
            Assert.Equal(0, BlockedActions(r));
            SameHtmlAs(html, "<p>a</p>", Default());
        }

        [Fact]
        public void A_fragment_src_on_a_removed_iframe_is_not_listed()
        {
            var r = HtmlSanitizer.Sanitize("<p>a</p><iframe src=\" #i \"></iframe>", Default());
            Assert.Empty(r.BlockedResources);
        }

        [Fact]
        public void A_dropped_fragment_cite_is_not_listed_but_a_dropped_script_cite_still_is()
        {
            string html = "<blockquote cite=\"#c\">q</blockquote><p><q cite=\"javascript:x\">r</q></p>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[] { ("javascript:x", ResourceKind.Other, "q", (string?)"cite") }, Blocked(r));
        }

        [Fact]
        public void A_fragment_in_a_ping_list_is_skipped_and_the_address_beside_it_is_listed()
        {
            var r = HtmlSanitizer.Sanitize("<p><a href=\"https://x.test/\" ping=\"#p https://t.test/p\">t</a></p>", Default());
            Assert.Equal(new[] { ("https://t.test/p", ResourceKind.Other, "a", (string?)"ping") }, Blocked(r));
        }

        [Fact]
        public void A_fragment_on_object_data_is_not_listed()
        {
            var r = HtmlSanitizer.Sanitize("<p>a</p><object data=\"#o\"></object>", Default());
            Assert.Empty(r.BlockedResources);
        }

        // ---------------- F-2: one action per entry ----------------

        [Fact]
        public void A_repeated_address_in_a_removed_element_gives_one_action_and_keeps_the_later_actions()
        {
            string links = string.Concat(Enumerable.Repeat("<a href=\"javascript:x\">j</a>", 250));
            var r = HtmlSanitizer.Sanitize("<video>" + links + "</video><p onclick=\"y()\">b</p><script>z</script>", Default());
            Assert.Single(r.BlockedResources);
            Assert.Equal(1, BlockedActions(r));
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedElement && a.Element == "script");
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedAttribute && a.Attribute == "onclick");
            Assert.Equal(r.ActionCount, r.Actions.Count);
        }

        [Fact]
        public void A_repeated_blocked_image_gives_one_action()
        {
            string img = "<img src=\"https://x.test/a.png\" alt=\"a\">";
            var r = HtmlSanitizer.Sanitize("<p>" + img + img + img + "</p>", Default());
            Assert.Equal(new[] { ("https://x.test/a.png", ResourceKind.Image, "img", (string?)"src") }, Blocked(r));
            Assert.Equal(1, BlockedActions(r));
        }

        [Fact]
        public void A_repeated_dropped_link_gives_one_action()
        {
            string a = "<a href=\"javascript:x\">j</a>";
            var r = HtmlSanitizer.Sanitize("<p>" + a + a + "</p>", Default());
            Assert.Single(r.BlockedResources);
            Assert.Equal(1, BlockedActions(r));
        }

        [Fact]
        public void One_address_under_two_kinds_is_two_entries_with_two_actions()
        {
            var r = HtmlSanitizer.Sanitize("<video><source src=\"https://x.test/m\"></video><img src=\"https://x.test/m\" alt=\"\">", Default());
            Assert.Equal(2, r.BlockedResources.Count);
            Assert.Equal(2, BlockedActions(r));
        }

        [Fact]
        public void Each_listed_entry_has_its_action_in_order()
        {
            var r = HtmlSanitizer.Sanitize("<p>a</p><video src=\"https://x.test/v\" poster=\"https://x.test/p\"></video><img src=\"https://x.test/i\" alt=\"\">", Default());
            var fromActions = r.Actions.Where(a => a.Kind == SanitizerActionKind.BlockedResource).Select(a => a.Detail).ToList();
            Assert.Equal(r.BlockedResources.Select(b => (string?)b.Url).ToList(), fromActions);
        }

        [Fact]
        public void The_list_holds_at_most_MaxRecordedErrors_entries_and_is_full_when_cut()
        {
            var p = new SanitizerPolicy();
            p.Limits.MaxRecordedErrors = 5;
            string imgs = string.Concat(Enumerable.Range(0, 12).Select(i => $"<img src=\"https://x.test/{i}.png\">"));
            var r = HtmlSanitizer.Sanitize("<template>" + imgs + "</template>", p);
            Assert.Equal(5, r.BlockedResources.Count);
            Assert.Equal("https://x.test/0.png", r.BlockedResources[0].Url);
            Assert.True(r.ActionCount > r.Actions.Count);
        }
    }
}

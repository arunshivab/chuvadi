using System.Collections.Generic;
using System.Linq;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Tests.Sanitization
{
    /// <summary>
    /// D-1423: an element the sanitizer removes whole (with everything inside it) lists the addresses it and its
    /// descendants carried in <see cref="SanitizeResult.BlockedResources"/>, as D-1418 does for dropped attributes. The HTML
    /// written is unchanged: it is exactly what the same input gives without the removed element.
    /// </summary>
    public class RemovedElementUrlTests
    {
        private static SanitizerPolicy Default() => new SanitizerPolicy();

        private static List<(string Url, ResourceKind Kind, string Element, string? Attribute)> Blocked(SanitizeResult r)
            => r.BlockedResources.Select(b => (b.Url, b.Kind, b.Element, b.Attribute)).ToList();

        private static void SameHtmlAs(string html, string without, SanitizerPolicy policy)
            => Assert.Equal(HtmlSanitizer.Sanitize(without, policy).Html, HtmlSanitizer.Sanitize(html, policy).Html);

        [Fact]
        public void An_iframe_lists_its_src()
        {
            string html = "<p>a</p><iframe src=\"https://x.test/frame\"></iframe><p>b</p>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[] { ("https://x.test/frame", ResourceKind.Other, "iframe", (string?)"src") }, Blocked(r));
            SameHtmlAs(html, "<p>a</p><p>b</p>", Default());
        }

        [Fact]
        public void An_embed_lists_its_src()
        {
            string html = "<p>a</p><embed src=\"https://x.test/e.swf\"><p>b</p>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[] { ("https://x.test/e.swf", ResourceKind.Other, "embed", (string?)"src") }, Blocked(r));
            SameHtmlAs(html, "<p>a</p><p>b</p>", Default());
        }

        [Fact]
        public void A_video_without_AllowMedia_lists_its_own_and_its_childrens_addresses()
        {
            string html = "<p>a</p><video src=\"https://x.test/v.mp4\" poster=\"https://x.test/poster.png\"><source src=\"https://x.test/s.webm\"><track src=\"https://x.test/t.vtt\"></video><p>b</p>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[]
            {
                ("https://x.test/v.mp4", ResourceKind.Media, "video", (string?)"src"),
                ("https://x.test/poster.png", ResourceKind.Media, "video", "poster"),
                ("https://x.test/s.webm", ResourceKind.Media, "source", "src"),
                ("https://x.test/t.vtt", ResourceKind.Media, "track", "src"),
            }, Blocked(r));
            SameHtmlAs(html, "<p>a</p><p>b</p>", Default());
        }

        [Fact]
        public void An_audio_without_AllowMedia_lists_its_src()
        {
            string html = "<p>a</p><audio src=\"https://x.test/a.mp3\"></audio>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[] { ("https://x.test/a.mp3", ResourceKind.Media, "audio", (string?)"src") }, Blocked(r));
            SameHtmlAs(html, "<p>a</p>", Default());
        }

        [Fact]
        public void With_AllowMedia_a_kept_video_is_reported_once_as_before()
        {
            var p = new SanitizerPolicy { AllowMedia = true };
            var r = HtmlSanitizer.Sanitize("<video src=\"https://x.test/v.mp4\" poster=\"https://x.test/poster.png\"></video>", p);
            Assert.Equal(new[]
            {
                ("https://x.test/v.mp4", ResourceKind.Media, "video", (string?)"src"),
                ("https://x.test/poster.png", ResourceKind.Media, "video", "poster"),
            }, Blocked(r));
        }

        [Fact]
        public void A_removed_element_lists_the_addresses_of_everything_inside_it()
        {
            string html = "<p>a</p><video><p>Fallback <a href=\"javascript:x()\">j</a><img src=\"https://x.test/in.png\"></p></video>";
            var b = Blocked(HtmlSanitizer.Sanitize(html, Default()));
            Assert.Contains(("javascript:x()", ResourceKind.Link, "a", (string?)"href"), b);
            Assert.Contains(("https://x.test/in.png", ResourceKind.Image, "img", (string?)"src"), b);
            SameHtmlAs(html, "<p>a</p>", Default());
        }

        [Fact]
        public void A_template_lists_the_addresses_in_its_content()
        {
            string html = "<p>a</p><template><img src=\"https://x.test/tpl.png\"></template>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[] { ("https://x.test/tpl.png", ResourceKind.Image, "img", (string?)"src") }, Blocked(r));
            SameHtmlAs(html, "<p>a</p>", Default());
        }

        [Fact]
        public void Head_elements_list_their_addresses()
        {
            string html = "<html><head><link rel=\"stylesheet\" href=\"https://x.test/s.css\"><script src=\"https://x.test/s.js\"></script><base href=\"https://x.test/\"></head><body><p>b</p></body></html>";
            var b = Blocked(HtmlSanitizer.Sanitize(html, Default()));
            Assert.Equal(new[]
            {
                ("https://x.test/s.css", ResourceKind.Other, "link", (string?)"href"),
                ("https://x.test/s.js", ResourceKind.Other, "script", "src"),
                ("https://x.test/", ResourceKind.Other, "base", "href"),
            }, b);
            SameHtmlAs(html, "<html><head></head><body><p>b</p></body></html>", Default());
        }

        [Fact]
        public void A_frameset_document_lists_its_frames()
        {
            string html = "<html><head></head><frameset><frame src=\"https://x.test/f1\"><frame src=\"https://x.test/f2\"></frameset></html>";
            var b = Blocked(HtmlSanitizer.Sanitize(html, Default()));
            Assert.Equal(new[]
            {
                ("https://x.test/f1", ResourceKind.Other, "frame", (string?)"src"),
                ("https://x.test/f2", ResourceKind.Other, "frame", "src"),
            }, b);
        }

        [Fact]
        public void A_removed_svg_lists_its_image_and_link_addresses_but_not_fragments()
        {
            string html = "<p>a</p><svg><image href=\"https://x.test/i.png\"/><a xlink:href=\"https://x.test/l\"><text>t</text></a><use href=\"#u\"/></svg>";
            var b = Blocked(HtmlSanitizer.Sanitize(html, Default()));
            Assert.Equal(new[]
            {
                ("https://x.test/i.png", ResourceKind.Image, "image", (string?)"href"),
                ("https://x.test/l", ResourceKind.Link, "a", "xlink:href"),
            }, b);
            SameHtmlAs(html, "<p>a</p>", Default());
        }

        [Fact]
        public void A_removed_math_lists_its_href_as_a_link()
        {
            string html = "<p>a</p><math href=\"https://x.test/m\"><mi>x</mi></math>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[] { ("https://x.test/m", ResourceKind.Link, "math", (string?)"href") }, Blocked(r));
            SameHtmlAs(html, "<p>a</p>", Default());
        }

        [Fact]
        public void An_image_input_without_form_controls_lists_its_src()
        {
            string html = "<p>a <input type=\"image\" src=\"https://x.test/btn.png\" alt=\"go\"></p>";
            var r = HtmlSanitizer.Sanitize(html, Default());
            Assert.Equal(new[] { ("https://x.test/btn.png", ResourceKind.Image, "input", (string?)"src") }, Blocked(r));
            SameHtmlAs(html, "<p>a </p>", Default());
        }

        [Fact]
        public void Form_values_as_text_lists_the_addresses_of_the_controls_it_replaces()
        {
            var p = new SanitizerPolicy { FormValuesAsText = true };
            var r = HtmlSanitizer.Sanitize("<p><button formaction=\"https://x.test/f\">Send</button></p>", p);
            Assert.Equal(new[] { ("https://x.test/f", ResourceKind.Other, "button", (string?)"formaction") }, Blocked(r));
        }

        [Fact]
        public void A_removed_element_without_addresses_reports_nothing()
        {
            var r = HtmlSanitizer.Sanitize("<p>a</p><script>var x = 1;</script><iframe></iframe><video></video>", Default());
            Assert.Empty(r.BlockedResources);
        }

        [Fact]
        public void An_address_in_a_removed_element_and_a_kept_one_is_listed_once()
        {
            var r = HtmlSanitizer.Sanitize("<img src=\"https://x.test/same.png\" alt=\"a\"><template><img src=\"https://x.test/same.png\"></template>", Default());
            Assert.Single(r.BlockedResources);
        }
    }
}

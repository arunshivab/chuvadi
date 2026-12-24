using System.Linq;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Tests.Sanitization
{
    /// <summary>
    /// D-509 (MK-01, MK-02, G5, G6, G20): the sanitizer keeps what the page shows, or records what it removes.
    /// </summary>
    public class D509SanitizerTests
    {
        private static SanitizerPolicy FormText() => new SanitizerPolicy { FormValuesAsText = true };

        // ---------------- MK-01: form values as text ----------------

        [Theory]
        [InlineData("<input value=\"INPUTVAL01\">", "INPUTVAL01")]
        [InlineData("<input type=\"email\" value=\"a@b.c\">", "a@b.c")]
        [InlineData("<textarea>line one\nTEXTAREA35</textarea>", "line one\nTEXTAREA35")]
        [InlineData("<select><option>a</option><option selected>OPTION01</option></select>", "OPTION01")]
        [InlineData("<select><option>FIRST</option><option>b</option></select>", "FIRST")]
        [InlineData("<select multiple><option selected>x</option><option>y</option><option selected>z</option></select>", "x, z")]
        [InlineData("<select><option label=\"L\">text</option></select>", "L")]
        [InlineData("<input type=\"checkbox\" checked>", "☑")]
        [InlineData("<input type=\"checkbox\">", "☐")]
        [InlineData("<input type=\"radio\" checked>", "◉")]
        [InlineData("<input type=\"radio\">", "○")]
        [InlineData("<button>Send</button>", "Send")]
        public void Form_values_are_kept_as_inert_text(string html, string text)
        {
            var r = HtmlSanitizer.Sanitize("<p>" + html + "</p>", FormText());
            var p = r.Fragment.Descendants().OfType<Chuvadi.Markup.Html.HtmlElement>().First(e => e.LocalName == "p");
            Assert.Equal(text, p.TextContent);
            Assert.DoesNotContain(r.Fragment.Descendants(), n => n is Chuvadi.Markup.Html.HtmlElement { LocalName: "input" or "select" or "textarea" or "option" or "button" });
        }

        [Theory]
        [InlineData("<input type=\"password\" value=\"secret\">")]
        [InlineData("<input type=\"hidden\" value=\"token\">")]
        [InlineData("<input type=\"file\">")]
        public void Hidden_password_and_file_inputs_are_still_dropped_and_recorded(string html)
        {
            var r = HtmlSanitizer.Sanitize("<p>a" + html + "</p>", FormText());
            Assert.DoesNotContain("secret", r.Html);
            Assert.DoesNotContain("token", r.Html);
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedElement && a.Element == "input");
        }

        [Fact]
        public void Form_values_as_text_is_recorded_and_off_by_default()
        {
            var on = HtmlSanitizer.Sanitize("<p><input value=\"V\"></p>", FormText());
            Assert.Contains(on.Actions, a => a.Kind == SanitizerActionKind.UnwrappedElement && a.Element == "input" && a.Detail == "form value as text");
            var off = HtmlSanitizer.Sanitize("<p><input value=\"V\"></p>", new SanitizerPolicy());
            Assert.DoesNotContain("V", off.Html.Replace("<div", "").Replace("class", ""));
            Assert.Contains(off.Actions, a => a.Kind == SanitizerActionKind.RemovedElement && a.Element == "input");
        }

        [Fact]
        public void Form_values_as_text_writes_markup_as_text()
        {
            var r = HtmlSanitizer.Sanitize("<p><input value=\"<b>x</b>\"><textarea><script>y</script></textarea></p>", FormText());
            Assert.DoesNotContain(r.Fragment.Descendants(), n => n is Chuvadi.Markup.Html.HtmlElement { LocalName: "b" or "script" });
            Assert.Contains("&lt;b&gt;x&lt;/b&gt;", r.Html);
        }

        // ---------------- MK-02: open dialog and object fallback ----------------

        [Fact]
        public void Open_dialog_and_object_fallback_keep_their_text()
        {
            var r = HtmlSanitizer.Sanitize("<dialog open><p>DIALOG18</p></dialog><object data=\"x.swf\"><param name=\"a\" value=\"PARAM\"><p>OBJFALLBACK06</p></object>", new SanitizerPolicy());
            Assert.Contains("DIALOG18", r.Html);
            Assert.Contains("OBJFALLBACK06", r.Html);
            Assert.DoesNotContain("x.swf", r.Html);
            Assert.DoesNotContain("PARAM", r.Html);
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.UnwrappedElement && a.Element == "object");
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.UnwrappedElement && a.Element == "dialog");
        }

        [Fact]
        public void A_closed_dialog_is_dropped_and_recorded()
        {
            var r = HtmlSanitizer.Sanitize("<dialog><p>HIDDEN</p></dialog><p>x</p>", new SanitizerPolicy());
            Assert.DoesNotContain("HIDDEN", r.Html);
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedElement && a.Element == "dialog");
        }

        [Fact]
        public void A_caller_can_still_drop_objects()
        {
            var p = new SanitizerPolicy();
            p.DroppedElements.Add("object");
            var r = HtmlSanitizer.Sanitize("<object><p>FALLBACK</p></object>", p);
            Assert.DoesNotContain("FALLBACK", r.Html);
        }

        // ---------------- G5: the document's lang and dir ----------------

        [Fact]
        public void Lang_and_dir_move_to_the_wrapper_body_first()
        {
            var r = HtmlSanitizer.Sanitize("<html lang=\"en\" dir=\"ltr\"><body lang=\"ar\" dir=\"rtl\"><p>s</p></body></html>", new SanitizerPolicy());
            Assert.Contains("lang=\"ar\"", r.Html);
            Assert.Contains("dir=\"rtl\"", r.Html);
            Assert.DoesNotContain("lang=\"en\"", r.Html);
            // the html element's own values were not carried: recorded
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedAttribute && a.Element == "html" && a.Attribute == "lang");
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedAttribute && a.Element == "html" && a.Attribute == "dir");
            Assert.DoesNotContain(r.Actions, a => a.Element == "body" && a.Attribute is "lang" or "dir");
        }

        [Fact]
        public void Lang_and_dir_from_html_when_body_has_none()
        {
            var r = HtmlSanitizer.Sanitize("<html lang=\"ta\" dir=\"ltr\"><body><p>s</p></body></html>", new SanitizerPolicy());
            Assert.Contains("lang=\"ta\"", r.Html);
            Assert.DoesNotContain(r.Actions, a => a.Element == "html" && a.Attribute is "lang" or "dir");
        }

        [Fact]
        public void Document_attributes_the_policy_does_not_allow_are_recorded()
        {
            var p = new SanitizerPolicy();
            p.GlobalAttributes.Remove("dir");
            var r = HtmlSanitizer.Sanitize("<body dir=\"rtl\" class=\"k\"><p>s</p></body>", p);
            Assert.DoesNotContain("dir=", r.Html);
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedAttribute && a.Element == "body" && a.Attribute == "dir");
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedAttribute && a.Element == "body" && a.Attribute == "class");
        }

        // ---------------- G6, G20 ----------------

        [Fact]
        public void Dropped_style_sheet_and_cleared_font_face_rule_are_recorded()
        {
            var drop = HtmlSanitizer.Sanitize("<style>p{color:red}</style><p>x</p>", new SanitizerPolicy { StyleSheets = StyleSheetHandling.Drop });
            Assert.Contains(drop.Actions, a => a.Kind == SanitizerActionKind.RemovedElement && a.Element == "style");
            var font = HtmlSanitizer.Sanitize("<style>@font-face{font-family:x;src:local(Arial);@media print{a{color:red}}}</style><p>x</p>",
                new SanitizerPolicy { StyleSheets = StyleSheetHandling.Sanitize, AllowEmbeddedFonts = true });
            Assert.Contains(font.Actions, a => a.Kind == SanitizerActionKind.RemovedCssRule);
        }

        // ---------------- G18 ----------------

        [Fact]
        public void Replaced_bytes_are_counted_on_the_document_and_the_result()
        {
            byte[] bytes = System.Text.Encoding.ASCII.GetBytes("<meta charset=\"utf-8\"><p>a").Concat(new byte[] { 0xFF, 0xFE }).Concat(System.Text.Encoding.ASCII.GetBytes("b")).ToArray();
            Assert.True(Chuvadi.Markup.Html.HtmlParser.Parse(bytes).ReplacementCount >= 1);
            Assert.True(HtmlSanitizer.Sanitize(bytes).ReplacementCount >= 1);
            Assert.Equal(0, HtmlSanitizer.Sanitize("<p>a�b</p>").ReplacementCount);
        }
    }
}

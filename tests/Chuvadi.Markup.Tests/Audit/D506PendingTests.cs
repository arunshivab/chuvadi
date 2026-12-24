using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Chuvadi.Markup.Css;
using Chuvadi.Markup.Html;
using Chuvadi.Markup.Markdown;
using Chuvadi.Markup.Sanitization;
using Chuvadi.Markup.Text;
using Xunit;

namespace Chuvadi.Markup.Tests.Audit
{
    /// <summary>
    /// D-506: the merged fix plan as tests (the Markup chat's inventory G1-G20 and the Checker's MK findings that
    /// live in Chuvadi.Markup). Every test in the "D506-Pending" category fails on 9d6bafd and asserts the lean in
    /// the plan; each goes green when its item is built. The controls (category "D506-Control") pass today and show
    /// the checks see real output.
    /// Run the pending set alone with: dotnet test --filter "Category=D506-Pending".
    /// The existing suite stays green with: dotnet test --filter "Category!=D506-Pending".
    /// Warning checks go through <see cref="W"/>, the one place that knows the proposed API shape (plan section W).
    /// </summary>
    public class D506PendingTests
    {
        private const string Cat = "Category";
        private const string Pending = "D506-Pending";
        private const string Control = "D506-Control";

        // ------------------------------------------------------------------ data values (plan group A)

        [Fact, Trait(Cat, Pending)]
        public void G1_private_use_character_survives_the_paragraph_layout()
        {
            string pua = ((char)0xE000).ToString();
            string html = PlainText.ToHtml("a" + pua + "b", new TextToHtmlOptions { Layout = TextLayout.Paragraphs, Autolink = false });
            Assert.Contains(pua, html);
            Assert.DoesNotContain("&nbsp;", html);
        }

        [Fact, Trait(Cat, Pending)]
        public void G2_hard_break_in_a_table_cell_does_not_become_a_backslash()
        {
            var doc = MarkdownParser.Parse("| a |\n|---|\n| x |");
            var cell = doc.Descendants().OfType<TableCell>().Last();
            cell.AppendChild(new HardBreak());
            cell.AppendChild(new TextInline("y"));
            string html = MarkdownConverter.ToHtml(MarkdownWriter.Write(doc));
            Assert.Contains("y", html);
            Assert.DoesNotContain("\\", html);
        }

        [Fact, Trait(Cat, Pending)]
        public void G2_hard_break_in_an_atx_heading_does_not_become_a_backslash()
        {
            var doc = new MarkdownDocument();
            var h = new Heading { Level = 3 };
            h.AppendChild(new TextInline("a"));
            h.AppendChild(new HardBreak());
            h.AppendChild(new TextInline("b"));
            doc.AppendChild(h);
            string html = MarkdownConverter.ToHtml(MarkdownWriter.Write(doc));
            Assert.DoesNotContain("\\", html);
        }

        [Fact, Trait(Cat, Pending)]
        public void G3_every_quote_marker_is_kept_past_the_depth_limit()
        {
            string html = PlainText.ToHtml(new string('>', 300) + " x", new TextToHtmlOptions { Autolink = false });
            int quotes = Count(html, "<blockquote");
            int literal = Count(html, "&gt;");
            Assert.Equal(300, quotes + literal);
        }

        [Fact, Trait(Cat, Pending)]
        public void G3_quote_markers_past_the_limit_are_reported_with_the_line_in_the_callers_text()
        {
            string text = "ok\r\n" + new string('>', 300) + " x\r\nnext";
            var r = PlainText.ToHtmlDetailed(text, new TextToHtmlOptions { Autolink = false });
            var w = Assert.Single(r.Warnings);
            Assert.Equal(MarkupWarningCode.NestingLimitReached, w.Code);
            Assert.Equal(MarkupWarningSeverity.Approximation, w.Severity);
            Assert.Equal(new SourceSpan(4, 302), w.Span);
            Assert.Equal(PlainText.ToHtml(text, new TextToHtmlOptions { Autolink = false }), r.Text);
        }

        // ------------------------------------------------------------------ preserve or record (plan group B)

        [Fact, Trait(Cat, Pending)]
        public void G4_doctype_public_id_survives_serialization_so_quirks_mode_is_kept()
        {
            var d = HtmlParser.Parse("<!DOCTYPE html PUBLIC \"-//W3C//DTD HTML 4.01 Transitional//EN\"><p>x");
            Assert.Equal(HtmlQuirksMode.Quirks, d.QuirksMode);
            Assert.Equal(d.QuirksMode, HtmlParser.Parse(HtmlSerializer.Serialize(d)).QuirksMode);
        }

        [Fact, Trait(Cat, Pending)]
        public void G5_document_lang_and_dir_are_kept_or_recorded()
        {
            var r = HtmlSanitizer.Sanitize("<html lang=\"ar\" dir=\"rtl\"><body dir=\"rtl\"><p>s</p></body></html>", new SanitizerPolicy());
            bool kept = r.Html.Contains("dir=\"rtl\"") && r.Html.Contains("lang=\"ar\"");
            bool recorded = r.Actions.Any(a => a.Kind == SanitizerActionKind.RemovedAttribute && a.Attribute == "dir")
                && r.Actions.Any(a => a.Kind == SanitizerActionKind.RemovedAttribute && a.Attribute == "lang");
            Assert.True(kept || recorded, r.Html);
        }

        [Fact, Trait(Cat, Pending)]
        public void G6_style_sheet_dropped_by_policy_is_recorded()
        {
            var p = new SanitizerPolicy { StyleSheets = StyleSheetHandling.Drop };
            var r = HtmlSanitizer.Sanitize("<style>p{color:red}</style><p>x</p>", p);
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedElement && a.Element == "style");
        }

        [Fact, Trait(Cat, Pending)]
        public void G7_writer_keeps_a_non_item_child_of_a_list()
        {
            var doc = MarkdownParser.Parse("- a");
            var para = new Paragraph();
            para.AppendChild(new TextInline("orphan"));
            ((ListBlock)doc.Children[0]).AppendChild(para);
            Assert.Contains("orphan", MarkdownWriter.Write(doc));
        }

        [Fact, Trait(Cat, Pending)]
        public void G8_preserving_writer_keeps_unused_link_definitions()
        {
            var doc = MarkdownParser.Parse("[a]: /one\n[unused]: /three\n\n[x][a]");
            string md = MarkdownWriter.Write(doc, new MarkdownWriterOptions { PreserveReferenceLinks = true });
            Assert.Contains("/three", md);
        }

        [Fact, Trait(Cat, Pending)]
        public void G8_duplicate_link_definition_is_reported()
        {
            var doc = MarkdownParser.Parse("[a]: /one\n[a]: /two\n\n[x][a]");
            Assert.True(W.Has(W.Of(doc), "DuplicateLinkDefinition"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G19_comment_data_cannot_inject_markup()
        {
            var frag = HtmlParser.ParseFragment("<p>a</p>");
            frag.AppendChild(new HtmlComment("x-->y<b>bold</b>"));
            var again = HtmlParser.ParseFragment(HtmlSerializer.Serialize(frag));
            Assert.DoesNotContain(again.Descendants(), n => n is HtmlElement e && e.LocalName == "b");
        }

        [Fact, Trait(Cat, Pending)]
        public void G19_script_text_cannot_inject_markup()
        {
            var frag = HtmlParser.ParseFragment("<script></script>");
            ((HtmlElement)frag.FirstChild!).AppendChild(new HtmlText("a</script><b>x</b>"));
            var again = HtmlParser.ParseFragment(HtmlSerializer.Serialize(frag));
            Assert.DoesNotContain(again.Descendants(), n => n is HtmlElement e && e.LocalName == "b");
        }

        [Fact, Trait(Cat, Pending)]
        public void G19_children_of_a_void_element_are_reported()
        {
            var frag = HtmlParser.ParseFragment("<br>");
            ((HtmlElement)frag.FirstChild!).AppendChild(new HtmlText("lost"));
            Assert.True(W.Has(W.Sink(typeof(HtmlSerializer), "Serialize", frag), "ContentNotSerializable"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G20_nested_rule_cleared_from_font_face_is_recorded()
        {
            // the face itself is kept (AllowEmbeddedFonts, a usable src), so only the nested rule is removed
            var p = new SanitizerPolicy { StyleSheets = StyleSheetHandling.Sanitize, AllowEmbeddedFonts = true };
            var r = HtmlSanitizer.Sanitize("<style>@font-face{font-family:x;src:local(Arial);@media print{a{color:red}}}</style><p>x</p>", p);
            Assert.Contains("@font-face", r.Html);
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedCssRule);
        }

        // ------------------------------------------------------------------ warnings (plan group C, needs W)

        [Fact, Trait(Cat, Pending)]
        public void G2_writer_reports_the_flattened_hard_break()
        {
            var doc = MarkdownParser.Parse("| a |\n|---|\n| x |");
            var cell = doc.Descendants().OfType<TableCell>().Last();
            cell.AppendChild(new HardBreak());
            cell.AppendChild(new TextInline("y"));
            Assert.True(W.Has(W.Sink(typeof(MarkdownWriter), "Write", doc), "HardBreakFlattened"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G9_writer_reports_raw_html_newlines_flattened_in_a_table_cell()
        {
            // a comment has no lossless one-line form: reported
            var doc = MarkdownParser.Parse("| a |\n|---|\n| x |");
            doc.Descendants().OfType<TableCell>().Last().AppendChild(new HtmlInline("<!--a\nb-->"));
            Assert.True(W.Has(W.Sink(typeof(MarkdownWriter), "Write", doc), "RawHtmlNewlineFlattened"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G9_writer_keeps_a_tag_with_line_breaks_in_a_table_cell_exactly()
        {
            // inside a tag a line break is whitespace (a space is the same) and inside a quoted value it is &#10; (the same value)
            var doc = MarkdownParser.Parse("| a |\n|---|\n| x |");
            doc.Descendants().OfType<TableCell>().Last().AppendChild(new HtmlInline("<span\ntitle=\"t\nu\">"));
            var r = MarkdownWriter.WriteDetailed(doc);
            Assert.Contains("<span title=\"t&#10;u\">", r.Text);
            Assert.Empty(r.Warnings);
        }

        [Fact, Trait(Cat, Pending)]
        public void G10_table_cells_beyond_the_header_are_reported()
        {
            var doc = MarkdownParser.Parse("| a | b |\n|---|---|\n| 1 | 2 | 3 |");
            Assert.True(W.Has(W.Of(doc), "TableCellsDiscarded"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G11_removed_unsafe_url_is_reported()
        {
            var doc = MarkdownParser.Parse("[a](javascript:alert(1))");
            Assert.True(W.Has(W.Sink(typeof(MarkdownHtmlRenderer), "Render", doc), "UnsafeUrlRemoved"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G12_stripped_raw_html_is_reported()
        {
            var doc = MarkdownParser.Parse("<div>hi</div>\n\ntext <b>bold</b>");
            var opts = new MarkdownHtmlOptions { RawHtml = RawHtmlMode.Strip };
            Assert.True(W.Has(W.Sink(typeof(MarkdownHtmlRenderer), "Render", doc, opts), "RawHtmlStripped"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G13_truncated_code_info_string_is_reported()
        {
            var doc = MarkdownParser.Parse("```python title=\"x.py\"\ncode\n```");
            Assert.True(W.Has(W.Sink(typeof(MarkdownHtmlRenderer), "Render", doc), "CodeInfoTruncated"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G15_invalid_css_declaration_is_reported()
        {
            var sheet = CssParser.ParseStyleSheet("a { color red; width: 1px }");
            Assert.True(W.Has(W.Of(sheet), "InvalidCssDeclaration"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G15_css_nested_past_the_depth_limit_is_reported()
        {
            var sb = new StringBuilder("a{");
            for (int i = 0; i < 600; i++) sb.Append("b{");
            sb.Append("c:d");
            Assert.True(W.Has(W.Of(CssParser.ParseStyleSheet(sb.ToString())), "CssNestingLimitReached"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G16_html_past_the_depth_limit_records_a_parse_error()
        {
            var d = HtmlParser.Parse(string.Concat(Enumerable.Repeat("<div>", 600)) + "x");
            Assert.Contains(d.ParseErrors, e => e.Code == "chuvadi-depth-limit");
        }

        [Fact, Trait(Cat, Pending)]
        public void G16_markdown_quotes_past_the_depth_limit_are_reported()
        {
            var doc = MarkdownParser.Parse(string.Concat(Enumerable.Repeat("> ", 600)) + "deep");
            Assert.True(W.Has(W.Of(doc), "NestingLimitReached"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G16_markdown_table_past_the_column_limit_is_reported()
        {
            string md = "|" + string.Concat(Enumerable.Repeat(" a |", 1001)) + "\n|" + string.Concat(Enumerable.Repeat("---|", 1001));
            Assert.True(W.Has(W.Of(MarkdownParser.Parse(md)), "TableLimitReached"));
        }

        [Fact, Trait(Cat, Pending)]
        public void G18_html_bytes_replaced_while_decoding_are_counted()
        {
            byte[] bytes = Encoding.ASCII.GetBytes("<meta charset=\"utf-8\"><p>a").Concat(new byte[] { 0xFF }).Concat(Encoding.ASCII.GetBytes("b")).ToArray();
            var d = HtmlParser.Parse(bytes);
            Assert.Equal(1, W.Int(d, "ReplacementCount"));
        }

        // ------------------------------------------------------------------ the Checker's Markup findings

        [Fact, Trait(Cat, Pending)]
        public void MK02_open_dialog_and_object_fallback_text_are_kept_by_the_sanitizer()
        {
            var r = HtmlSanitizer.Sanitize("<dialog open><p>DIALOG18</p></dialog><object data=\"x.swf\"><p>OBJFALLBACK06</p></object>", new SanitizerPolicy());
            Assert.Contains("DIALOG18", r.Html);
            Assert.Contains("OBJFALLBACK06", r.Html);
        }

        [Fact, Trait(Cat, Pending)]
        public void MK03_table_with_an_all_empty_header_row_is_a_table()
        {
            Assert.Contains("<table>", MarkdownConverter.ToHtml("| | |\n|---|---|\n| Name | Rohan |\n| Bed | 12 |"));
        }

        [Fact, Trait(Cat, Pending)]
        public void MK04_one_word_footnote_text_is_visible()
        {
            string html = MarkdownConverter.ToHtml("Text[^1]\n\n[^1]: FOOTNOTE01");
            Assert.Contains("FOOTNOTE01", VisibleText(html));
        }

        [Theory, Trait(Cat, Pending)]
        [InlineData("Call me@mail.com today")]
        [InlineData("see www.example.com for details")]
        [InlineData("source: http://x.io/a")]
        [InlineData("<https://y.io>")]
        public void MK05_writer_keeps_url_looking_text_as_text(string text)
        {
            var doc = new MarkdownDocument();
            var p = new Paragraph();
            p.AppendChild(new TextInline(text));
            doc.AppendChild(p);
            var written = MarkdownWriter.WriteDetailed(doc);
            var back = MarkdownParser.Parse(written.Text, MarkdownOptions.Gfm());
            // every character comes back; an email address is the one case GFM always links (D-513: kept and reported)
            Assert.Equal(text, string.Concat(back.Descendants().OfType<TextInline>().Select(t => t.Text)));
            bool reported = written.Warnings.Any(w => w.Code == MarkupWarningCode.TextReadsAsLink);
            Assert.True(!back.Descendants().Any(n => n is Link) || reported);
        }

        [Fact, Trait(Cat, Pending)]
        public void MK06_writer_keeps_emphasis_that_starts_with_a_no_break_space()
        {
            var doc = new MarkdownDocument();
            var p = new Paragraph();
            var em = new Emphasis();
            em.AppendChild(new TextInline((char)0xA0 + "Rs 500"));
            p.AppendChild(em);
            doc.AppendChild(p);
            var back = MarkdownParser.Parse(MarkdownWriter.Write(doc));
            Assert.Contains(back.Descendants(), n => n is Emphasis);
        }

        [Fact, Trait(Cat, Pending)]
        public void MK09_css_backslash_at_the_end_of_input_is_kept_and_reported()
        {
            // D-513: the backslash is kept as written (no U+FFFD) and an InvalidEscape warning says so
            var sheet = CssParser.ParseStyleSheet("a{b:c\\");
            Assert.Contains("\\", CssSerializer.Serialize(sheet));
            Assert.True(W.Has(W.Of(sheet), "InvalidEscape"));
        }

        [Fact, Trait(Cat, Pending)]
        public void MK10_utf16le_without_a_bom_is_decoded_or_flagged()
        {
            const string text = "Hello UTF16 world\r\n";
            var doc = PlainText.Read(Encoding.Unicode.GetBytes(text));
            Assert.True(doc.Text == text || doc.ReplacementCount > 0 || W.Has(W.OfOrEmpty(doc), "LikelyUtf16"), doc.EncodingSource.ToString());
        }

        [Fact, Trait(Cat, Pending)]
        public void MK11_writer_keeps_a_task_item_that_starts_with_a_heading_or_reports_it()
        {
            var doc = new MarkdownDocument();
            var list = new ListBlock();
            var item = new ListItem { TaskState = TaskState.Checked };
            var h = new Heading { Level = 3 };
            h.AppendChild(new TextInline("Done"));
            item.AppendChild(h);
            list.AppendChild(item);
            doc.AppendChild(list);
            var back = MarkdownParser.Parse(MarkdownWriter.Write(doc));
            bool kept = back.Descendants().OfType<ListItem>().Any(i => i.TaskState == TaskState.Checked);
            Assert.True(kept || W.Has(W.Sink(typeof(MarkdownWriter), "Write", doc), "TaskStateNotExpressible"));
        }

        // ------------------------------------------------------------------ controls (pass on 9d6bafd)

        [Fact, Trait(Cat, Control)]
        public void Control_ordinary_table_and_the_n7_bare_pipe_case()
        {
            Assert.Contains("<table>", MarkdownConverter.ToHtml("| a | b |\n|---|---|\n| 1 | 2 |"));
            Assert.DoesNotContain("<table", MarkdownConverter.ToHtml("|\n-:"));
        }

        [Fact, Trait(Cat, Control)]
        public void Control_writer_round_trips_plain_text_and_hard_breaks_in_paragraphs()
        {
            var doc = MarkdownParser.Parse("plain words\\\nnext line");
            string md = MarkdownWriter.Write(doc);
            Assert.Equal(MarkdownHtmlRenderer.Render(doc), MarkdownConverter.ToHtml(md));
        }

        [Fact, Trait(Cat, Control)]
        public void Control_sanitizer_actions_and_parse_errors_are_visible()
        {
            var r = HtmlSanitizer.Sanitize("<script>x</script><p>y</p>");
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RemovedElement && a.Element == "script");
            Assert.NotEmpty(HtmlParser.Parse("<p>x").ParseErrors);
        }

        [Fact, Trait(Cat, Control)]
        public void Control_paragraph_layout_keeps_ordinary_text_and_quotes_within_the_limit()
        {
            Assert.Contains("a b", PlainText.ToHtml("a b", new TextToHtmlOptions { Layout = TextLayout.Paragraphs, Autolink = false }));
            string html = PlainText.ToHtml(new string('>', 5) + " x", new TextToHtmlOptions { Autolink = false });
            Assert.Equal(5, Count(html, "<blockquote"));
        }

        // ------------------------------------------------------------------ helpers

        private static int Count(string s, string what)
        {
            int n = 0;
            for (int i = s.IndexOf(what, StringComparison.Ordinal); i >= 0; i = s.IndexOf(what, i + what.Length, StringComparison.Ordinal)) n++;
            return n;
        }

        private static string VisibleText(string html) => Regex.Replace(html, "<[^>]*>", "");

        /// <summary>
        /// The one place that knows the proposed warnings API (plan section W), found by reflection so this file
        /// compiles today. Readers: a public <c>Warnings</c> property. String sinks: a public static
        /// <c>&lt;Name&gt;Detailed</c> method returning a result with <c>Warnings</c>. A warning has a <c>Code</c>
        /// whose name is checked exactly, so an unrelated warning never satisfies a test.
        /// </summary>
        private static class W
        {
            public static IEnumerable<object> Of(object model)
            {
                var prop = model.GetType().GetProperty("Warnings", BindingFlags.Public | BindingFlags.Instance);
                Assert.True(prop is not null, model.GetType().Name + ".Warnings is not built yet (D-506 W)");
                return ((IEnumerable)prop!.GetValue(model)!).Cast<object>();
            }

            public static IEnumerable<object> OfOrEmpty(object model)
            {
                var prop = model.GetType().GetProperty("Warnings", BindingFlags.Public | BindingFlags.Instance);
                return prop is null ? Array.Empty<object>() : ((IEnumerable)prop.GetValue(model)!).Cast<object>();
            }

            public static IEnumerable<object> Sink(Type type, string name, params object[] args)
            {
                string detailed = name + "Detailed";
                var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .Where(m => m.Name == detailed)
                    .FirstOrDefault(m => Fits(m.GetParameters(), args));
                Assert.True(method is not null, type.Name + "." + detailed + " is not built yet (D-506 W)");
                var ps = method!.GetParameters();
                var call = new object?[ps.Length];
                for (int i = 0; i < ps.Length; i++) call[i] = i < args.Length ? args[i] : Type.Missing;
                object result = method.Invoke(null, BindingFlags.OptionalParamBinding, null, call, null)!;
                return Of(result);
            }

            public static bool Has(IEnumerable<object> warnings, string code) =>
                warnings.Any(w => w.GetType().GetProperty("Code")?.GetValue(w)?.ToString() == code);

            public static int Int(object model, string property)
            {
                var prop = model.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance);
                Assert.True(prop is not null, model.GetType().Name + "." + property + " is not built yet (D-506)");
                return (int)prop!.GetValue(model)!;
            }

            private static bool Fits(ParameterInfo[] ps, object[] args)
            {
                if (args.Length > ps.Length) return false;
                for (int i = 0; i < ps.Length; i++)
                {
                    if (i < args.Length) { if (!ps[i].ParameterType.IsInstanceOfType(args[i])) return false; }
                    else if (!ps[i].IsOptional) return false;
                }
                return true;
            }
        }
    }
}

using System.Linq;
using System.Text;
using Chuvadi.Markup.Css;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Tests.Css
{
    /// <summary>D-509 (G15) and D-513 (MK-09): the CSS reader says what it could not keep.</summary>
    public class CssWarningTests
    {
        private static MarkupWarning One(System.Collections.Generic.IReadOnlyList<MarkupWarning> ws, MarkupWarningCode code) =>
            Assert.Single(ws, w => w.Code == code);

        [Fact]
        public void Clean_css_has_no_warnings()
        {
            Assert.Empty(CssParser.ParseStyleSheet("a { color: red; background: url(x.png) } @media print { b { c: d } }").Warnings);
            Assert.Empty(CssParser.ParseDeclarationsDetailed("color: red; font: 12px \"A B\"").Warnings);
            Assert.Empty(new CssStyleSheet().Warnings);
        }

        [Fact]
        public void Invalid_declaration_is_reported_with_its_place()
        {
            const string css = "a { color red; width: 1px }";
            var sheet = CssParser.ParseStyleSheet(css);
            var w = One(sheet.Warnings, MarkupWarningCode.InvalidCssDeclaration);
            Assert.Equal(css.IndexOf("color", System.StringComparison.Ordinal), w.Span!.Value.Start);
            Assert.Equal(MarkupWarningSeverity.ContentLoss, w.Severity);
            Assert.Equal("width", Assert.Single(((CssStyleRule)sheet.Rules[0]).Declarations).Name);
        }

        [Fact]
        public void Spans_point_into_the_original_input_after_crlf()
        {
            const string css = "a{x:1}\r\n\r\nb{ bad }";
            var w = One(CssParser.ParseStyleSheet(css).Warnings, MarkupWarningCode.InvalidCssDeclaration);
            Assert.Equal(css.IndexOf("bad", System.StringComparison.Ordinal), w.Span!.Value.Start);
        }

        [Fact]
        public void Rule_without_a_block_is_reported()
        {
            Assert.Contains(CssParser.ParseStyleSheet("a { b: c } trailing words").Warnings, w => w.Code == MarkupWarningCode.InvalidCssDeclaration);
        }

        [Fact]
        public void Repeats_fold_into_one_entry_with_a_count()
        {
            var w = One(CssParser.ParseStyleSheet("a { x y; z w; v u }").Warnings, MarkupWarningCode.InvalidCssDeclaration);
            Assert.Equal(3, w.Count);
        }

        [Fact]
        public void Bad_url_is_reported()
        {
            var sheet = CssParser.ParseStyleSheet("a { background: url(x y.png) }");
            One(sheet.Warnings, MarkupWarningCode.CssBadUrl);
        }

        [Fact]
        public void Nesting_past_the_limit_is_reported_as_dropped()
        {
            var sb = new StringBuilder("a{");
            for (int i = 0; i < 600; i++) sb.Append("b{");
            sb.Append("c:d");
            var w = One(CssParser.ParseStyleSheet(sb.ToString()).Warnings, MarkupWarningCode.CssNestingLimitReached);
            Assert.Equal(MarkupWarningSeverity.ContentLoss, w.Severity);
            Assert.Contains(CssParser.ParseDeclarationsDetailed("x: " + new string('(', 600)).Warnings, x => x.Code == MarkupWarningCode.CssNestingLimitReached);
        }

        [Fact]
        public void Rules_in_a_declaration_list_are_reported()
        {
            var r = CssParser.ParseDeclarationsDetailed("color: red; a { b: c } @media print { d: e }");
            Assert.Equal("color", Assert.Single(r.Declarations).Name);
            Assert.Equal(2, One(r.Warnings, MarkupWarningCode.InvalidCssDeclaration).Count);
            // the plain form is unchanged
            Assert.Equal("color", Assert.Single(CssParser.ParseDeclarations("color: red; a { b: c }")).Name);
        }

        // ---------------- MK-09 (D-513): keep the backslash, and say so ----------------

        [Fact]
        public void Backslash_at_the_end_is_kept_and_reported()
        {
            var sheet = CssParser.ParseStyleSheet("a{b:c\\");
            Assert.Contains("\\", CssSerializer.Serialize(sheet));
            var w = One(sheet.Warnings, MarkupWarningCode.InvalidEscape);
            Assert.Equal(5, w.Span!.Value.Start);
            Assert.Equal(MarkupWarningSeverity.Approximation, w.Severity);
        }

        [Fact]
        public void Backslash_at_the_end_of_a_string_is_kept_in_its_value()
        {
            var r = CssParser.ParseDeclarationsDetailed("content: \"ab\\");
            var t = Assert.IsType<CssToken>(Assert.Single(r.Declarations).Value.Single());
            Assert.Equal("ab\\", t.Value);
            One(r.Warnings, MarkupWarningCode.InvalidEscape);
            // a backslash before a newline in a string is a line continuation (CSS Syntax 3): not reported
            Assert.Empty(CssParser.ParseDeclarationsDetailed("content: \"ab\\\ncd\"").Warnings);
        }

        [Theory]
        [InlineData("content: \"\\0\"")]
        [InlineData("content: \"\\D800\"")]
        [InlineData("content: \"\\110000\"")]
        public void Escape_for_an_invalid_code_point_is_reported(string css)
        {
            var r = CssParser.ParseDeclarationsDetailed(css);
            Assert.Equal("\uFFFD", ((CssToken)r.Declarations[0].Value[0]).Value);
            One(r.Warnings, MarkupWarningCode.InvalidEscape);
        }

        [Fact]
        public void Nul_is_replaced_and_reported()
        {
            var r = CssParser.ParseDeclarationsDetailed("content: \"a\0b\"");
            Assert.Equal("a\uFFFDb", ((CssToken)r.Declarations[0].Value[0]).Value);
            Assert.Equal(11, One(r.Warnings, MarkupWarningCode.NullCharacterReplaced).Span!.Value.Start);
        }

        // ---------------- the sanitizer records what the reader dropped ----------------

        [Fact]
        public void Sanitizer_records_unreadable_css_in_a_style_attribute_and_sheet()
        {
            var attr = HtmlSanitizer.Sanitize("<p style=\"color red; width: 1px\">x</p>", new SanitizerPolicy());
            Assert.Contains(attr.Actions, a => a.Kind == SanitizerActionKind.RemovedCssDeclaration && a.Element == "p" && a.Detail!.StartsWith("unreadable CSS", System.StringComparison.Ordinal));
            var sheet = HtmlSanitizer.Sanitize("<style>p { color red }</style><p>x</p>", new SanitizerPolicy { StyleSheets = StyleSheetHandling.Sanitize });
            Assert.Contains(sheet.Actions, a => a.Kind == SanitizerActionKind.RemovedCssDeclaration && a.Element == "style");
            var clean = HtmlSanitizer.Sanitize("<p style=\"color: red\">x</p>", new SanitizerPolicy());
            Assert.DoesNotContain(clean.Actions, a => a.Detail?.StartsWith("unreadable CSS", System.StringComparison.Ordinal) == true);
        }
    }
}

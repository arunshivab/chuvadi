using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Chuvadi.Markup.Css;
using Chuvadi.Markup.Html;

namespace Chuvadi.Markup.Tests.Css
{
    /// <summary>
    /// D-627 (Audit B's r5 re-check, finding 3): what a serialized sheet reads back as.
    /// (a) '&lt;' then '(' read back as a function named '&lt;': now separated, so it reads back as the other escaped '&lt;'
    ///     do (a name, then the block), and SerializeDetailed reports it.
    /// (b) A bad string was written as a valid string, so an invalid declaration read back as valid: now written as a bad
    ///     string, so it reads back exactly.
    /// (c) A lone backslash at the end of input gains the newline it must be followed by: SerializeDetailed reports it.
    /// SerializeDetailed (new) reads its output back and reports ContentNotSerializable whenever it differs.
    /// </summary>
    public class CssReadBackTests
    {
        // url(x) and url("x") are the same <url> (CSS Values 4 §4.5): both are listed as Url:x
        private static List<string> Kinds(IEnumerable<CssComponentValue> values)
            => values.Select(v => v is CssToken t ? t.Type + ":" + t.Value
                : v is CssFunction { Arguments: [CssToken { Type: CssTokenType.String } s] } uf && uf.Name.Equals("url", StringComparison.OrdinalIgnoreCase) ? "Url:" + s.Value
                : v is CssFunction f ? "fn:" + f.Name + "(" + string.Join(",", Kinds(f.Arguments)) + ")"
                : v is CssSimpleBlock b ? "block" + b.Open + "(" + string.Join(",", Kinds(b.Values)) + ")" : "?").ToList();

        private static List<CssComponentValue> Value(CssStyleSheet sheet, int decl = 0)
            => ((CssStyleRule)sheet.Rules[0]).Declarations[decl].Value;

        private static bool Reported(MarkupTextResult r) => r.Warnings.Any(w => w.Code == MarkupWarningCode.ContentNotSerializable);

        // (a)
        [Theory]
        [InlineData("p{x:</**/(a)}")]
        [InlineData("p{x:a </**/(b)}")]
        public void A_less_than_before_a_paren_no_longer_reads_back_as_a_function(string css)
        {
            var sheet = CssParser.ParseStyleSheet(css);
            string written = CssSerializer.Serialize(sheet);
            var back = Kinds(Value(CssParser.ParseStyleSheet(written)));
            Assert.DoesNotContain(back, k => k.StartsWith("fn:<", StringComparison.Ordinal));
            Assert.Contains(back, k => k.StartsWith("block(", StringComparison.Ordinal));
            Assert.DoesNotContain("<", written);
            Assert.True(Reported(CssSerializer.SerializeDetailed(sheet)));
        }

        // (b)
        [Theory]
        [InlineData("p{x:\"ab\n;y:1}")]
        [InlineData("p{x:'a\"b\n;y:1}")]
        [InlineData("p{x:f(\"ab\n)}")]
        [InlineData("p{x:a \"b\n}")]
        [InlineData("p{x:\"\n}")]
        [InlineData("@m \"ab\n{p{x:1}}")]
        [InlineData("p\"ab\n{x:1}")]
        [InlineData("p{x:\"ab\n!important}")]
        public void A_bad_string_reads_back_as_a_bad_string(string css)
        {
            var sheet = CssParser.ParseStyleSheet(css);
            var r = CssSerializer.SerializeDetailed(sheet);
            Assert.Equal(CssSerializer.Serialize(sheet), r.Text);
            Assert.False(Reported(r), r.Text);
            // the same rules, declarations and tokens read back, including the bad string
            var back = CssParser.ParseStyleSheet(r.Text);
            Assert.Equal(CssSerializer.Serialize(sheet), CssSerializer.Serialize(back));
            Assert.Contains("BadString", string.Join(" ", AllKinds(back)));
        }

        private static IEnumerable<string> AllKinds(CssStyleSheet s)
        {
            foreach (var r in s.Rules) foreach (var k in RuleKinds(r)) yield return k;
        }

        private static IEnumerable<string> RuleKinds(CssRule r)
        {
            foreach (var k in Kinds(r.Prelude)) yield return k;
            foreach (var d in r.Declarations) foreach (var k in Kinds(d.Value)) yield return k;
            foreach (var n in r.Rules) foreach (var k in RuleKinds(n)) yield return k;
        }

        [Fact]
        public void A_bad_string_cannot_end_a_style_element()
        {
            var sheet = CssParser.ParseStyleSheet("p{x:\"</style><script>x</script>\n}");
            string written = CssSerializer.Serialize(sheet);
            Assert.DoesNotContain("<", written);
            var doc = HtmlParser.Parse("<style>" + written + "</style><p>after</p>");
            Assert.Equal(written, doc.Descendants().OfType<HtmlElement>().Single(e => e.IsHtml("style")).TextContent);
        }

        // (c)
        [Theory]
        [InlineData("p{x:f(a\\")]
        [InlineData("p{x:[a\\")]
        [InlineData("p{x:f(\\")]
        public void A_lone_backslash_at_the_end_of_input_is_reported(string css)
        {
            Assert.True(Reported(CssSerializer.SerializeDetailed(CssParser.ParseStyleSheet(css))));
        }

        [Theory]
        [InlineData("p{x:a\\\n b}")]
        [InlineData("p{x:f(a\\\n)}")]
        [InlineData("p{x:a\\")]
        public void A_lone_backslash_that_reads_back_the_same_is_not_reported(string css)
        {
            Assert.False(Reported(CssSerializer.SerializeDetailed(CssParser.ParseStyleSheet(css))));
        }

        [Theory]
        [InlineData("p { color: red; margin: 0 auto !important }")]
        [InlineData("@media screen and (min-width: 10px) { a:hover { color: #fff } }")]
        [InlineData("a { b: url(x.png) \"s\" 1.5em 50% -2 f(1, [2]) }")]
        [InlineData("p { --x: { a: b } ; y: -->; }")]
        [InlineData("@import \"a.css\";")]
        public void Ordinary_sheets_are_not_reported(string css)
        {
            var sheet = CssParser.ParseStyleSheet(css);
            var r = CssSerializer.SerializeDetailed(sheet);
            Assert.Empty(r.Warnings);
            foreach (var rule in sheet.Rules) Assert.Empty(CssSerializer.SerializeDetailed(rule).Warnings);
            foreach (var rule in sheet.Rules.OfType<CssStyleRule>())
            {
                Assert.Empty(CssSerializer.SerializeDetailed(rule.Declarations).Warnings);
                foreach (var d in rule.Declarations) Assert.Empty(CssSerializer.SerializeDetailed(d.Value).Warnings);
            }
        }

        [Fact]
        public void An_escaped_less_than_and_a_bad_url_are_reported()
        {
            Assert.True(Reported(CssSerializer.SerializeDetailed(CssParser.ParseStyleSheet("p{x:a < b}"))));
            Assert.True(Reported(CssSerializer.SerializeDetailed(CssParser.ParseStyleSheet("p{x:<!-- a}"))));
            Assert.True(Reported(CssSerializer.SerializeDetailed(CssParser.ParseStyleSheet("p{x:url(a b)}"))));
            Assert.True(Reported(CssSerializer.SerializeDetailed(CssParser.ParseStyleSheet("p{x:a < b}").Rules[0])));
        }

        [Fact]
        public void The_warning_fires_exactly_when_what_reads_back_differs()
        {
            // checked independently of the library's comparer: a sheet reads back the same when serializing what read
            // back gives the same text and the same token kinds as the original's, declaration by declaration
            string[] bits = { "\\", "\n", " ", "a", "1", "-", "#", "@", "{", "}", ";", ":", "(", ")", "'", "\"", "/**/", ",", "\t", "x", "%", ".", "+", "<", "!", "\\\n", "url(", "<!--", "-->", "[", "]" };
            int seed = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_GUARD_SEED"), out int s) ? s : 627;
            var failures = new List<string>();
            int reported = 0, clean = 0;
            for (int i = 0; i < 40000 && failures.Count < 10; i++)
            {
                var r = new Random(seed + i);
                var sb = new StringBuilder("p{x:");
                int n = 1 + r.Next(8);
                for (int k = 0; k < n; k++) sb.Append(bits[r.Next(bits.Length)]);
                string css = sb.ToString();
                CssStyleSheet sheet;
                try { sheet = CssParser.ParseStyleSheet(css); }
                catch (MarkupLimitExceededException) { continue; }
                var res = CssSerializer.SerializeDetailed(sheet);
                var back = CssParser.ParseStyleSheet(res.Text);
                bool differs = !SameText(sheet, back);
                if (Reported(res)) reported++; else clean++;
                if (differs && !Reported(res)) failures.Add("silent: seed " + (seed + i) + ": " + css.Replace("\n", "\\n"));
                if (!differs && Reported(res)) failures.Add("false alarm: seed " + (seed + i) + ": " + css.Replace("\n", "\\n"));
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
            Assert.True(reported > 100 && clean > 1000, reported + " reported, " + clean + " clean");
        }

        private static bool SameText(CssStyleSheet a, CssStyleSheet b)
        {
            // the same rule shapes and, for each declaration and prelude, the same tokens apart from edge whitespace
            if (a.Rules.Count != b.Rules.Count) return false;
            for (int i = 0; i < a.Rules.Count; i++)
                if (!string.Equals(string.Join("|", RuleKindsTrimmed(a.Rules[i])), string.Join("|", RuleKindsTrimmed(b.Rules[i])), StringComparison.Ordinal)) return false;
            return true;
        }

        private static IEnumerable<string> RuleKindsTrimmed(CssRule r)
        {
            yield return r.GetType().Name + (r is CssAtRule at ? "@" + at.Name + (at.HasBlock ? "{}" : ";") : "");
            yield return "pre:" + string.Join(",", Kinds(Trim(r.Prelude)));
            foreach (var d in r.Declarations) yield return "d:" + d.Name + (d.Important ? "!" : "") + "=" + string.Join(",", Kinds(Trim(d.Value)));
            foreach (var n in r.Rules) foreach (var k in RuleKindsTrimmed(n)) yield return k;
            yield return "end";
        }

        private static List<CssComponentValue> Trim(List<CssComponentValue> v)
        {
            int s = 0, e = v.Count;
            while (s < e && v[s] is CssToken { Type: CssTokenType.Whitespace }) s++;
            while (e > s && v[e - 1] is CssToken { Type: CssTokenType.Whitespace }) e--;
            return v.GetRange(s, e - s);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Chuvadi.Markup.Css;

namespace Chuvadi.Markup.Tests.Css
{
    /// <summary>
    /// D-609 (Audit B on r4): serializing a sheet twice gives the same text. Before 2.1.0 r5 a lone backslash was followed
    /// by a newline and then a space for the whitespace token after it, and two whitespace tokens that a comment had kept
    /// apart were written as two spaces; on reading back, both became one whitespace token more or less, so a second pass
    /// differed. Now the newline stands for that whitespace, and a second whitespace token is written "/**/ ".
    /// </summary>
    public class CssWhitespaceStabilityTests
    {
        private static string Twice(string css, out string once)
        {
            once = CssSerializer.Serialize(CssParser.ParseStyleSheet(css));
            return CssSerializer.Serialize(CssParser.ParseStyleSheet(once));
        }

        private static List<string> Kinds(IEnumerable<CssComponentValue> values)
            => values.Select(v => v is CssToken t ? t.Type + ":" + t.Value : v is CssFunction f ? "fn:" + f.Name + "(" + string.Join(",", Kinds(f.Arguments)) + ")" : "block").ToList();

        [Theory]
        [InlineData("{@url(\\\n\\")]
        [InlineData("@url(é,,}\\")]
        [InlineData("p{x:(:\\\n/**/\f}")]
        [InlineData("p{x:u\\\n/**/\r\n\\\n}")]
        [InlineData("p{x:a /**/ \\}")]
        [InlineData("p{x:: \n/**/\t\\@:}")]
        [InlineData("p{x:\\\n/**/ -{}")]
        [InlineData("@a\\\n<%\n/**/\f")]
        public void A_second_pass_writes_the_same_text(string css)
        {
            string twice = Twice(css, out string once);
            Assert.Equal(once, twice);
        }

        [Theory]
        [InlineData("p{x:f(a /**/ b)}")]
        [InlineData("p{x:f(a /**/ /**/ b)}")]
        [InlineData("p{x:f(\\\n b)}")]
        [InlineData("p{x:f(\\\n/**/ b)}")]
        [InlineData("p{x:f(a /**/ )}")]
        [InlineData("p{x:f( /**/ a)}")]
        [InlineData("p{x:[a /**/ b]}")]
        public void Whitespace_inside_a_function_or_block_reads_back_as_the_same_tokens(string css)
        {
            var before = Kinds(((CssStyleRule)CssParser.ParseStyleSheet(css).Rules[0]).Declarations[0].Value);
            string written = CssSerializer.Serialize(CssParser.ParseStyleSheet(css));
            var after = Kinds(((CssStyleRule)CssParser.ParseStyleSheet(written).Rules[0]).Declarations[0].Value);
            Assert.Equal(before, after);
        }

        [Fact]
        public void Random_sheets_serialize_the_same_on_a_second_pass()
        {
            string[] bits = { "\\", "\\", "\n", " ", "a", "1", "-", "#", "@", "{", "}", ";", ":", "(", ")", "'", "\"", "/**/", ",", "\t", "\r\n", "\f", "x", "%", ".", "+", "<", "!", "\\\n", "u", "url(", "\0", "\u00e9", "-->", "<!--" };
            int seed = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_GUARD_SEED"), out int s) ? s : 609;
            var failures = new List<string>();
            for (int i = 0; i < 100000 && failures.Count < 10; i++)
            {
                var r = new Random(seed + i);
                var sb = new StringBuilder(r.Next(2) == 0 ? "p{x:" : "");
                int n = 1 + r.Next(9);
                for (int k = 0; k < n; k++) sb.Append(bits[r.Next(bits.Length)]);
                if (sb.Length > 0 && sb[0] == 'p') sb.Append('}');
                string css = sb.ToString();
                string twice = Twice(css, out string once);
                if (once != twice) failures.Add("seed " + (seed + i) + ": " + css.Replace("\n", "\\n") + " => " + once.Replace("\n", "\\n") + " => " + twice.Replace("\n", "\\n"));
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }
    }
}

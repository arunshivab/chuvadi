using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Chuvadi.Markup.Css;
using Chuvadi.Markup.Html;
using Chuvadi.Markup.Tests.Html;
using Chuvadi.Markup.Tests.Sanitization;

namespace Chuvadi.Markup.Tests.Css.Selectors
{
    /// <summary>G-CSS (Markup 2.2.0, D-569): parse-side checks over the match table, real style sheets and random text.</summary>
    public class SelectorCorpusTests
    {
        private static void AssertStable(CssSelectorList list, string what)
        {
            string once = list.ToString();
            var again = CssSelectorList.Parse(once);
            Assert.True(again is not null, what + ": serialized form does not parse: " + once);
            Assert.Equal(once, again!.ToString());
            Assert.Equal(list.Count, again.Count);
            for (int i = 0; i < list.Count; i++)
            {
                Assert.Equal(list[i].Specificity, again[i].Specificity);
                Assert.Equal(list[i].PseudoElement, again[i].PseudoElement);
            }
        }

        [Fact]
        public void Every_match_table_selector_parses_and_reads_back_the_same()
        {
            foreach (var row in SelectorMatchTests.Rows())
            {
                string sel = (string)row[0];
                var list = CssSelectorList.Parse(sel);
                Assert.True(list is not null, sel);
                AssertStable(list!, sel);
            }
        }

        private static IEnumerable<(string Id, string Css)> StyleSheets()
        {
            var sources = new List<(string, string)>();
            foreach (var file in Directory.GetFiles(SpecFile.ConformancePath("html5lib", "tree-construction"), "*.dat").OrderBy(f => f, StringComparer.Ordinal))
                foreach (var t in TreeDump.Load(file))
                    if (t.Fragment is null) sources.Add((t.ToString(), t.Data));
            for (int i = 0; i < XssVectors.All.Length; i++) sources.Add(("xss#" + i, XssVectors.All[i]));
            foreach (var (id, html) in sources)
            {
                if (html.IndexOf("<style", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var doc = HtmlParser.Parse(html);
                int k = 0;
                foreach (var e in doc.Descendants().OfType<HtmlElement>().Where(e => e.IsHtml("style")))
                    yield return (id + "/style" + k++, e.TextContent);
            }
        }

        private static IEnumerable<(CssStyleRule Rule, CssSelectorList? Parent)> StyleRules(IEnumerable<CssRule> rules, CssSelectorList? parent)
        {
            foreach (var r in rules)
            {
                if (r is CssStyleRule sr)
                {
                    yield return (sr, parent);
                    var mine = CssSelectorList.ParseDetailed(sr.Prelude, new CssSelectorParseOptions { Parent = parent }).Selectors;
                    if (mine is not null) foreach (var x in StyleRules(sr.Rules, mine)) yield return x;
                }
                else foreach (var x in StyleRules(r.Rules, parent)) yield return x;
            }
        }

        [Fact]
        public void Real_style_sheets_parse_or_are_reported()
        {
            int rules = 0, valid = 0;
            foreach (var (id, css) in StyleSheets())
            {
                var sheet = CssParser.ParseStyleSheet(css);
                foreach (var (rule, parent) in StyleRules(sheet.Rules, null))
                {
                    rules++;
                    var r = CssSelectorList.ParseDetailed(rule.Prelude, new CssSelectorParseOptions { Parent = parent });
                    if (r.Selectors is null)
                    {
                        Assert.Contains(r.Warnings, w => w.Code == MarkupWarningCode.CssSelectorInvalid);
                        continue;
                    }
                    valid++;
                    Assert.Empty(r.Warnings);
                    if (parent is null) AssertStable(r.Selectors, id + " " + rule.SelectorText);
                }
            }
            Assert.True(rules > 0);
            Assert.True(valid > 0);
        }

        private static readonly string[] s_bits =
        {
            "p", "div", "*", "|", "*|", "svg|", ".", "#", "a", "1", "-", "_", "\\", "\\31 ", "[", "]", "=", "~=", "|=", "^=", "$=", "*=",
            "\"x\"", "'y'", " i", " s", ":", "::", "(", ")", ",", " ", " > ", "+", "~", "&", "is(", "where(", "not(", "has(",
            "nth-child(", "nth-of-type(", "2n+1", "odd", " of ", "lang(", "dir(", "hover", "before", "first-line", "-webkit-x",
            "root", "empty", "host", "slotted(", "part(", "{", "}", ";", "/*c*/", "é", "�", "\0", "\n", "@", "!",
        };

        [Fact]
        public void Random_text_never_throws_and_valid_lists_read_back_the_same()
        {
            var ns = new Dictionary<string, string> { ["svg"] = "http://www.w3.org/2000/svg" };
            var parent = CssSelectorList.Parse(".parent")!;
            var failures = new List<string>();
            int seed = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_GUARD_SEED"), out int s) ? s : 569;
            int valid = 0;
            for (int i = 0; i < 20000 && failures.Count < 20; i++)
            {
                var r = new Random(seed + i);
                var sb = new StringBuilder();
                int n = 1 + r.Next(12);
                for (int k = 0; k < n; k++) sb.Append(s_bits[r.Next(s_bits.Length)]);
                string text = sb.ToString();
                foreach (var opts in new[] { new CssSelectorParseOptions { Namespaces = ns }, new CssSelectorParseOptions { Parent = parent } })
                {
                    try
                    {
                        var res = CssSelectorList.ParseDetailed(text, opts);
                        if (res.Selectors is null)
                        {
                            if (!res.Warnings.Any(w => w.Code == MarkupWarningCode.CssSelectorInvalid)) failures.Add("seed " + (seed + i) + ": null without a warning: " + text);
                            continue;
                        }
                        valid++;
                        string once = res.Selectors.ToString();
                        var again = CssSelectorList.Parse(once, opts);
                        if (again is null) failures.Add("seed " + (seed + i) + ": " + text + " serialized as " + once + ", which does not parse");
                        else if (again.ToString() != once) failures.Add("seed " + (seed + i) + ": " + once + " reads back as " + again);
                        else if (!again.Select(x => x.Specificity).SequenceEqual(res.Selectors.Select(x => x.Specificity)))
                            failures.Add("seed " + (seed + i) + ": " + once + " changes specificity when read back");
                    }
                    catch (Exception ex)
                    {
                        failures.Add("seed " + (seed + i) + ": " + text + " threw " + ex.GetType().Name + ": " + ex.Message);
                    }
                }
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
            Assert.True(valid > 500, "only " + valid + " valid lists; the generator needs a look");
        }
    }
}

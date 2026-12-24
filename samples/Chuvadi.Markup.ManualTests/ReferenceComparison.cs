using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using Chuvadi.Markup.Markdown;

namespace Chuvadi.Markup.ManualTests
{
    /// <summary>
    /// M-06 (D-197 a, D-429 T7): Markdown output compared with two reference implementations, commonmark.js 0.31.2
    /// (CommonMark) and cmark-gfm through the cmarkgfm wheel (GFM). The references run only in CI, never in this program
    /// and never in a package. Three steps, see tests/Chuvadi.Markup.Tests/Compare/README.md:
    /// <list type="number">
    /// <item><c>--compare-export &lt;dir&gt;</c> writes <c>inputs.jsonl</c>: every frozen gate input plus 20,000 seeded
    /// generated inputs.</item>
    /// <item>CI runs <c>commonmark-js.mjs</c> and <c>cmark-gfm.py</c> on it.</item>
    /// <item><c>--compare-check &lt;dir&gt;</c> renders each input with Markup (CommonMark and GFM, the spec renderer options)
    /// and compares with the references. A difference that is not in <c>known-differences.txt</c>, or a listed one that
    /// no longer differs, fails the run. <c>--compare-update &lt;dir&gt;</c> rewrites the list instead.</item>
    /// </list>
    /// The report shows output snippets from the references; it is for the Markup chat and the checker only (firewall).
    /// </summary>
    internal static class ReferenceComparison
    {
        internal const int GeneratedCount = 20_000;
        private const int MaxReferenceInput = 200_000;

        internal static int Run(string mode, string dir)
        {
            string root = FindRepoRoot();
            string compare = Path.Combine(root, "tests", "Chuvadi.Markup.Tests", "Compare");
            Directory.CreateDirectory(dir);
            switch (mode)
            {
                case "--compare-export":
                    {
                        var inputs = Inputs(root);
                        using var w = new StreamWriter(Path.Combine(dir, "inputs.jsonl"), false, new UTF8Encoding(false));
                        foreach (var (id, text) in inputs)
                            w.Write(JsonSerializer.Serialize(new Dictionary<string, string> { ["id"] = id, ["input"] = text }) + "\n");
                        Console.WriteLine("compare: " + inputs.Count + " inputs written to " + Path.Combine(dir, "inputs.jsonl"));
                        return 0;
                    }
                case "--compare-check":
                case "--compare-update":
                    return Check(root, compare, dir, update: mode == "--compare-update");
                default:
                    Console.WriteLine("unknown mode " + mode);
                    return 2;
            }
        }

        private static int Check(string root, string compare, string dir, bool update)
        {
            var inputs = Inputs(root).ToDictionary(x => x.Id, x => x.Text, StringComparer.Ordinal);
            var engines = new (string Name, string File, Func<string, string> Render)[]
            {
                ("commonmark.js", "commonmark-js.jsonl", s => MarkdownConverter.ToHtml(s, Trusted(MarkdownOptions.CommonMark()), SpecHtml(tagFilter: false))),
                ("cmark-gfm", "cmark-gfm.jsonl", s => MarkdownConverter.ToHtml(s, Trusted(MarkdownOptions.Gfm()), SpecHtml(tagFilter: true))),
            };
            string knownPath = Path.Combine(compare, "known-differences.txt");
            var known = File.Exists(knownPath)
                ? new HashSet<string>(File.ReadAllLines(knownPath).Where(l => l.Length > 0 && l[0] != '#'), StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            var differing = new SortedSet<string>(StringComparer.Ordinal);
            var report = new StringBuilder();
            int compared = 0;
            foreach (var e in engines)
            {
                var reference = ReadOutputs(Path.Combine(dir, e.File));
                int same = 0, diff = 0, gate = 0, generated = 0;
                foreach (var (id, html) in reference)
                {
                    if (!inputs.TryGetValue(id, out string? text)) throw new InvalidDataException(e.File + ": unknown id " + id);
                    string mine = e.Render(text);
                    compared++;
                    if (string.Equals(mine, html, StringComparison.Ordinal)) { same++; continue; }
                    diff++;
                    if (id.StartsWith("gen-", StringComparison.Ordinal)) generated++; else gate++;
                    string key = e.Name + " " + id;
                    differing.Add(key);
                    if (!known.Contains(key)) report.Append("NEW ").Append(key).Append('\n').Append(Snippet(text, mine, html));
                }
                Console.WriteLine($"compare {e.Name}: {reference.Count} inputs, {same} same, {diff} differ ({gate} gate inputs, {generated} generated)");
            }

            var added = differing.Where(k => !known.Contains(k)).ToList();
            var gone = known.Where(k => !differing.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
            foreach (var k in gone) report.Append("NO LONGER DIFFERS ").Append(k).Append('\n');
            File.WriteAllText(Path.Combine(dir, "report.txt"), report.ToString(), new UTF8Encoding(false));
            if (update)
            {
                var lines = new List<string>
                {
                    "# M-06 known differences: \"<engine> <case id>\" for every input whose Markup output differs from the reference.",
                    "# Generated by: Chuvadi.Markup.ManualTests --compare-update <dir>. Triage: docs/Chuvadi.Markup/reference-comparison.md.",
                    "# References: commonmark.js " + ReferenceVersions.CommonmarkJs + " (CommonMark 0.31.2) and cmarkgfm " + ReferenceVersions.CmarkGfm + " (cmark-gfm, GFM 0.29 on CommonMark 0.29).",
                };
                lines.AddRange(differing);
                File.WriteAllText(knownPath, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
                Console.WriteLine("compare: known-differences.txt rewritten, " + differing.Count + " entries");
                return 0;
            }
            Console.WriteLine($"compare: {compared} comparisons, {differing.Count} known differences, {added.Count} new, {gone.Count} no longer differ; report in {Path.Combine(dir, "report.txt")}");
            return added.Count == 0 && gone.Count == 0 ? 0 : 1;
        }

        private static MarkdownOptions Trusted(MarkdownOptions o)
        {
            o.Limits = new MarkupLimits();
            return o;
        }

        private static MarkdownHtmlOptions SpecHtml(bool tagFilter) =>
            new MarkdownHtmlOptions { RawHtml = RawHtmlMode.Passthrough, TagFilter = tagFilter, UnsafeUrls = UnsafeUrlPolicy.Keep, Limits = new MarkupLimits() };

        /// <summary>Every frozen gate input except the pathological set and inputs over 200,000 chars (one reference is
        /// super-linear on some of them), then the generated inputs, in a fixed order.</summary>
        internal static List<(string Id, string Text)> Inputs(string root)
        {
            var list = new List<(string, string)>();
            string gz = Path.Combine(root, "tests", "Chuvadi.Markup.Tests", "Gate", "Data", "expected.jsonl.gz");
            using (var f = File.OpenRead(gz))
            using (var z = new GZipStream(f, CompressionMode.Decompress))
            using (var r = new StreamReader(z, Encoding.UTF8))
            {
                string? line;
                while ((line = r.ReadLine()) is not null)
                {
                    using var doc = JsonDocument.Parse(line);
                    string set = doc.RootElement.GetProperty("Set").GetString()!;
                    string input = doc.RootElement.GetProperty("Input").GetString()!;
                    if (set == "pathological" || input.Length > MaxReferenceInput) continue;
                    list.Add((doc.RootElement.GetProperty("Id").GetString()!, input));
                }
            }
            list.AddRange(Generated(GeneratedCount));
            for (int i = 0; i < s_probes.Length; i++)
                list.Add(("probe-" + (i + 1).ToString("D4", CultureInfo.InvariantCulture), s_probes[i]));
            return list;
        }

        /// <summary>
        /// MK-14 (D-509): fixed inputs for the classes the feature-output audit found the corpus could not see: headerless
        /// tables, footnotes, URL, www. and email text, whitespace at emphasis edges, '~' next to emphasis, nested task items
        /// and the tag filter inside HTML that is not a tag. Written for this list; appended after the generated inputs so
        /// no existing id changes.
        /// </summary>
        private static readonly string[] s_probes =
        {
            "| | |\n|---|---|\n| Name | Rohan |\n| Bed | 12 |\n", "||\n|-|\n| x |\n", "| |\n|---|\n| a |\n", "| | |\n|:-|-:|\n",
            "|\n-:\n", "| a | b |\n|---|---|\n| 1 | 2 | 3 |\n", "| a | b |\n|---|---|\n| 1 |\n", "x\n| | |\n|---|---|\n",
            "Text[^1]\n\n[^1]: Note\n", "A[^a] B[^b]\n\n[^a]: one\n[^b]: two\n", "x[^1] y[^1]\n\n[^1]: again\n",
            "[^unused]: not referenced\n", "t[^n]\n\n[^n]:\n    > a quote\n\n    and more\n", "t[^A]\n\n[^a]: case\n",
            "> t[^q]\n>\n> [^q]: in a quote\n", "t[^x]\n[^x]: right after\n", "[^1]: first\n\nt[^1]\n",
            "Call me@mail.com today\n", "see www.example.com today\n", "source: http://x.io/a\n", "<https://y.io>\n",
            "HTTP://UPPER.CASE/x\n", "www.a.b_c\n", "http://a.b_\n", "xmpp:a@b.c/d\n", "mailto:a@b.c?x\n",
            "*\u00A0Rs 500*\n", "**\u00A0b**\n", "_u_~e\n", "~a~ *b*\n", "~~*x*~~\n", "a~*b*~c\n",
            "- [ ] a\n- [x] b\n", "- - [X] ](/u)\n", "1. [x] done\n", "- [ ]\n", "- [x]\n  ### Done\n",
            "<!-- <script>x</script> -->\n", "<div>\n<title>t</title>\n</div>\n", "a <textarea>b</textarea>\n",
            "<!-- <xmp> --> after\n", "a <!-- c --!> <script>b</script>\n",
        };

        private static readonly string[] s_fragments =
        {
            "*", "**", "***", "_", "__", "`", "``", "```", "~~", "~~~", "[", "]", "(", ")", "<", ">", "!", "\\", "&", "#",
            "# ", "## ", "###### ", "- ", "* ", "+ ", "1. ", "2) ", "> ", ">", "|", "| --- |", "|-|", ":-:", "---", "===", "***\n",
            "\n", "\n", "\n", "\n\n", "\r\n", "    ", "  ", " ", "\t", "  \n", "\\\n",
            "&amp;", "&nbsp;", "&#35;", "&#x22;", "&bogus;", "&copy", "http://a.b", "<http://a.b>", "www.c.d/e).", "https://x.y/z?a=b",
            "a@b.c", "<a@b.c>", "mailto:a@b.c", "<div>", "</div>", "<b>", "</b>", "<a href=\"x\">", "</a>", "<!-- c -->", "<!--",
            "-->", "<?php ?>", "<!DOCTYPE x>", "<![CDATA[x]]>", "<script>", "</script>", "<pre>", "</pre>", "<textarea>", "<xmp>",
            "[foo]: /url \"t\"", "[foo]", "[foo][]", "[foo][bar]", "[bar]: <u v> 'w'", "](/u)", "](</u v>)", "(u \"t\")", "![", "[ ] ",
            "[x] ", "[X] ", "x", "a", "b", "c", "foo", "bar", "word", "x_y", "a*b", "é", "ß", "İ", "ẞ", " ", "\u2028", "\U0001F600", "́",
            "javascript:x", "data:image/png;base64,AA", "data:text/html,x", "\u000B", "\u000C", "\0",
        };

        /// <summary>Deterministic on every platform and .NET version: a fixed xorshift generator, not System.Random.</summary>
        internal static IEnumerable<(string Id, string Text)> Generated(int count)
        {
            ulong state = 0x9E3779B97F4A7C15UL;
            ulong Next()
            {
                state ^= state << 13;
                state ^= state >> 7;
                state ^= state << 17;
                return state;
            }
            var sb = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                sb.Clear();
                int parts = 1 + (int)(Next() % (i % 10 == 9 ? 200UL : 40UL));
                for (int k = 0; k < parts; k++) sb.Append(s_fragments[Next() % (ulong)s_fragments.Length]);
                yield return ("gen-" + i.ToString("D5", CultureInfo.InvariantCulture), sb.ToString());
            }
        }

        private static List<(string Id, string Html)> ReadOutputs(string path)
        {
            var list = new List<(string, string)>();
            foreach (var line in File.ReadLines(path, Encoding.UTF8))
            {
                if (line.Length == 0) continue;
                using var doc = JsonDocument.Parse(line);
                list.Add((doc.RootElement.GetProperty("id").GetString()!, doc.RootElement.GetProperty("html").GetString()!));
            }
            return list;
        }

        private static string Snippet(string input, string mine, string reference)
        {
            int n = Math.Min(mine.Length, reference.Length), k = 0;
            while (k < n && mine[k] == reference[k]) k++;
            string Cut(string s) => JsonSerializer.Serialize(s.Substring(Math.Max(0, k - 60), Math.Min(s.Length - Math.Max(0, k - 60), 140)));
            return "  input     " + JsonSerializer.Serialize(input.Length > 200 ? input.Substring(0, 200) + "…" : input) + "\n"
                + "  markup    " + Cut(mine) + "\n"
                + "  reference " + Cut(reference) + "\n";
        }

        private static string FindRepoRoot()
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "Chuvadi.slnx"))) return d.FullName;
            for (var d = new DirectoryInfo(Directory.GetCurrentDirectory()); d is not null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "Chuvadi.slnx"))) return d.FullName;
            throw new DirectoryNotFoundException("Chuvadi.slnx not found above " + AppContext.BaseDirectory);
        }
    }

    /// <summary>The pinned reference versions; the same pins are in tests/Chuvadi.Markup.Tests/Compare.</summary>
    internal static class ReferenceVersions
    {
        internal const string CommonmarkJs = "0.31.2";
        internal const string CmarkGfm = "2025.10.22";
    }
}

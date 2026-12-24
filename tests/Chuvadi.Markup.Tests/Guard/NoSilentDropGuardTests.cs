using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Chuvadi.Markdown.Gate;
using Chuvadi.Markup.Css;
using Chuvadi.Markup.Html;
using Chuvadi.Markup.Markdown;
using Chuvadi.Markup.Sanitization;
using Chuvadi.Markup.Tests.Html;
using Chuvadi.Markup.Tests.Sanitization;
using Chuvadi.Markup.Text;

namespace Chuvadi.Markup.Tests.Guard
{
    /// <summary>
    /// D-509 GD, the no-silent-drop guard (D-516): every Markup sink either keeps what it is given or says what it did
    /// not keep. Each test runs a corpus through one sink and compares what went in with what came out:
    /// <list type="bullet">
    /// <item>a <b>census</b> of the visible characters (every character except ASCII whitespace, counted with
    /// repeats): a character that is missing afterwards must be named by a ContentLoss warning or a sanitizer action;</item>
    /// <item>a <b>differential</b> where the sink has an inverse (Markdown writer: render(tree) against
    /// render(parse(Write(tree))); HTML serializer: the tree against parse(Serialize(tree)); CSS serializer: a fixed
    /// point): a difference must be warned, or be listed in a reviewed known-differences file.</item>
    /// </list>
    /// The corpora: the frozen gate's inputs, the html5lib tree-construction inputs, the XSS vectors, and seeded
    /// generated inputs (CHUVADI_GUARD_SEED changes the seed for a longer campaign).
    /// </summary>
    public class NoSilentDropGuardTests
    {
        // ================================================================ shared

        private static readonly Lazy<List<GateCase>> s_gate = new(() =>
            CaseFile.Read(Path.Combine(AppContext.BaseDirectory, "Gate", "Data", "expected.jsonl.gz")).Where(c => c.Set != "pathological").ToList());

        private static int Seed(int stream) =>
            (int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_GUARD_SEED"), out int s) ? s : 0) * 7919 + stream;

        /// <summary>The census: every character except ASCII whitespace, with its count (whitespace is layout here).</summary>
        internal static void Count(Dictionary<string, int> census, string? text)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (var r in text.EnumerateRunes())
            {
                if (r.Value is ' ' or '\t' or '\n' or '\r' or '\f' or '\v') continue;
                string k = r.ToString();
                census[k] = census.GetValueOrDefault(k) + 1;
            }
        }

        /// <summary>What <paramref name="before"/> has more of than <paramref name="after"/>; empty when nothing is missing.</summary>
        internal static string Missing(Dictionary<string, int> before, Dictionary<string, int> after)
        {
            var sb = new StringBuilder();
            foreach (var kv in before.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                int n = kv.Value - after.GetValueOrDefault(kv.Key);
                if (n <= 0) continue;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(Show(kv.Key)).Append('x').Append(n);
            }
            return sb.ToString();
        }

        private static string Show(string s) => s.Length == 1 && (s[0] < 0x20 || s[0] > 0x7E) ? "U+" + ((int)s[0]).ToString("X4") : s;

        /// <summary>Text nodes of HTML (and alt/title values when asked), read with the library's own HTML parser.</summary>
        private static Dictionary<string, int> HtmlTextCensus(string html, bool altAndTitle)
        {
            var census = new Dictionary<string, int>();
            foreach (var n in HtmlParser.ParseFragment(html).Descendants())
            {
                if (n is HtmlText t) Count(census, t.Data);
                else if (altAndTitle && n is HtmlElement e)
                {
                    Count(census, e.GetAttribute("alt"));
                    Count(census, e.GetAttribute("title"));
                }
            }
            return census;
        }

        private static void AssertNone(List<string> failures, string what)
        {
            Assert.True(failures.Count == 0, failures.Count + " " + what + ":\n" + string.Join("\n", failures.Take(int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_GUARD_SHOW"), out int show) ? show : 25)));
        }

        private static string J(string s) => System.Text.Json.JsonSerializer.Serialize(s);

        // ================================================================ Markdown writer

        public static IEnumerable<object[]> WriterConfigs()
        {
            yield return new object[] { "P-CM", "W-Default" };
            foreach (var w in GateCore.WriterConfigs) yield return new object[] { "P-GFM", w };
        }

        private static MarkdownHtmlOptions Escaped() =>
            GateCore.Trusted(new MarkdownHtmlOptions { RawHtml = RawHtmlMode.Escape, UnsafeUrls = UnsafeUrlPolicy.Keep });

        [Theory]
        [MemberData(nameof(WriterConfigs))]
        public void Writer_keeps_every_character_or_reports_the_loss(string parse, string writer)
        {
            var failures = new List<string>();
            var po = GateCore.Parse(parse);
            foreach (var c in s_gate.Value)
            {
                var doc = MarkdownParser.Parse(c.Input, po);
                var r = MarkdownWriter.WriteDetailed(doc, GateCore.Writer(writer));
                // raw HTML is rendered escaped, so its characters are counted as text
                var before = HtmlTextCensus(MarkdownHtmlRenderer.Render(doc, Escaped()), altAndTitle: true);
                var after = HtmlTextCensus(MarkdownHtmlRenderer.Render(MarkdownParser.Parse(r.Text, po), Escaped()), altAndTitle: true);
                string miss = Missing(before, after);
                if (miss.Length > 0 && !r.Warnings.Any(w => w.Severity == MarkupWarningSeverity.ContentLoss))
                    failures.Add(c.Id + ": lost " + miss + " | written " + J(r.Text));
            }
            AssertNone(failures, "writer outputs lost characters without a ContentLoss warning (" + parse + "/" + writer + ")");
        }

        private const string KnownFile = "writer-known-differences.txt";

        /// <summary>
        /// The writer differential over the gate corpus: Markdown written from a parsed document must render as the
        /// document does (H-Spec), unless the writer warned. The silent differences left are listed, each with a class,
        /// in Guard/writer-known-differences.txt (see <see cref="CheckKnown"/>).
        /// </summary>
        [Fact]
        public void Writer_round_trip_renders_the_same_unless_warned_or_known()
        {
            var silent = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var h = GateCore.Html("H-Spec");
            foreach (var cfg in WriterConfigs())
            {
                string parse = (string)cfg[0], writer = (string)cfg[1];
                var po = GateCore.Parse(parse);
                foreach (var c in s_gate.Value)
                {
                    var doc = MarkdownParser.Parse(c.Input, po);
                    var r = MarkdownWriter.WriteDetailed(doc, GateCore.Writer(writer));
                    if (r.Warnings.Count > 0) continue;
                    string h1 = MarkdownHtmlRenderer.Render(doc, h);
                    string h2 = MarkdownHtmlRenderer.Render(MarkdownParser.Parse(r.Text, po), h);
                    if (h1 != h2) silent[parse + "/" + writer + "\t" + c.Id] = ClassOf(h1, h2);
                }
            }
            CheckKnown(KnownFile, silent);
        }

        /// <summary>
        /// Compares silent differences with a reviewed list in Guard/: a new one fails, and so does one that no longer
        /// differs (so a list only shrinks on purpose). On failure the list as it is now is written next to the test
        /// assembly as &lt;name&gt;.now.txt, to review and copy over the source file.
        /// </summary>
        private static void CheckKnown(string fileName, SortedDictionary<string, string> silent)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Guard", fileName);
            var known = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var p = line.Split('\t');
                known[p[0] + "\t" + p[1]] = p[2];
            }
            var added = silent.Keys.Where(k => !known.ContainsKey(k)).ToList();
            var gone = known.Keys.Where(k => !silent.ContainsKey(k)).ToList();
            if (added.Count > 0 || gone.Count > 0)
            {
                var sb = new StringBuilder();
                foreach (var line in File.ReadAllLines(path, Encoding.UTF8).TakeWhile(l => l.Length == 0 || l[0] == '#')) sb.Append(line).Append('\n');
                foreach (var kv in silent) sb.Append(kv.Key).Append('\t').Append(kv.Value).Append('\n');
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(fileName) + ".now.txt"), sb.ToString(), new UTF8Encoding(false));
            }
            Assert.True(added.Count == 0 && gone.Count == 0,
                added.Count + " new silent differences (" + fileName + "): " + string.Join(", ", added.Take(20).Select(k => k.Replace('\t', ' ') + " (" + silent[k] + ")"))
                + "\n" + gone.Count + " listed differences are gone: " + string.Join(", ", gone.Take(20).Select(k => k.Replace('\t', ' '))));
        }

        /// <summary>
        /// The class of a writer difference, by rule: "whitespace" (the two HTML strings are equal without whitespace),
        /// "emphasis" (equal once emphasis and strong tags and '*' and '_' are removed), "raw-html" (one side has more raw
        /// HTML block or inline text at the same place: equal once '&lt;p&gt;' tags and whitespace are removed),
        /// "structure" otherwise.
        /// </summary>
        internal static string ClassOf(string h1, string h2)
        {
            static string NoWs(string s) => new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray());
            if (NoWs(h1) == NoWs(h2)) return "whitespace";
            static string NoEm(string s) => NoWs(s).Replace("<em>", "").Replace("</em>", "").Replace("<strong>", "").Replace("</strong>", "").Replace("*", "").Replace("_", "");
            if (NoEm(h1) == NoEm(h2)) return "emphasis";
            static string NoP(string s) => NoWs(s).Replace("<p>", "").Replace("</p>", "");
            if (NoP(h1) == NoP(h2)) return "raw-html";
            return "structure";
        }

        // ---------------- built trees

        private static readonly string[] s_words =
        {
            "a", "word", "ß", "é", "😀", "x_y", "a*b", "1.", "2)", "#", "-", "+", ">", "=", "*", "_", "~~", "`", "``", "\\", "[", "]", "(", ")",
            "<", ">", "&", "&amp;", "&#35;", "!", "|", ":", ":-", "http://x.y", "www.a.b", "a@b.c", "\u00A0", "\u2028", "\t", "  ", "\v", "\f",
            "<b>", "<div>", "-->", "[foo]", "[^1]", "---", "===", "1.", "*a*", "\"", "'",
        };

        private static string Words(Random r, int max)
        {
            var sb = new StringBuilder();
            int n = 1 + r.Next(max);
            for (int i = 0; i < n; i++)
            {
                if (i > 0 && r.Next(3) > 0) sb.Append(' ');
                sb.Append(s_words[r.Next(s_words.Length)]);
            }
            return sb.ToString();
        }

        private static void AddInlines(MarkdownNode parent, Random r, int depth)
        {
            int n = 1 + r.Next(4);
            for (int i = 0; i < n; i++)
            {
                int k = depth > 2 ? r.Next(3) : r.Next(12);
                MarkdownInline node = k switch
                {
                    0 or 1 or 2 => new TextInline(Words(r, 4)),
                    3 => new Emphasis { Delimiter = r.Next(2) == 0 ? '*' : '_' },
                    4 => new Strong { Delimiter = r.Next(2) == 0 ? '*' : '_' },
                    5 => new Strikethrough(),
                    6 => new CodeSpan(Words(r, 3).Replace("\n", " ")),
                    7 => new Link { Destination = r.Next(2) == 0 ? "/u" : "http://x.y/" + Words(r, 1).Trim(), Title = r.Next(2) == 0 ? null : Words(r, 2) },
                    8 => new Image { Destination = "/i.png", Title = r.Next(3) == 0 ? Words(r, 2) : null },
                    9 => i > 0 && i < n - 1 ? new HardBreak { IsBackslash = r.Next(2) == 0 } : new TextInline(Words(r, 2)),
                    10 => i > 0 && i < n - 1 ? new SoftBreak() : new TextInline(Words(r, 2)),
                    _ => new HtmlInline(r.Next(3) switch { 0 => "<b>", 1 => "</b>", _ => "<!-- c -->" }),
                };
                parent.AppendChild(node);
                if (node is Emphasis or Strong or Strikethrough or Link or Image) AddInlines(node, r, depth + 1);
            }
        }

        private static void AddBlocks(MarkdownNode parent, Random r, int depth)
        {
            int n = 1 + r.Next(3);
            for (int i = 0; i < n; i++)
            {
                int k = depth > 2 ? r.Next(3) : r.Next(9);
                switch (k)
                {
                    case 0:
                    case 1:
                    case 2:
                    {
                        var p = new Paragraph();
                        AddInlines(p, r, 0);
                        parent.AppendChild(p);
                        break;
                    }
                    case 3:
                    {
                        var hd = new Heading { Level = 1 + r.Next(6), IsSetext = r.Next(3) == 0 };
                        AddInlines(hd, r, 1);
                        parent.AppendChild(hd);
                        break;
                    }
                    case 4:
                    {
                        var q = new BlockQuote();
                        AddBlocks(q, r, depth + 1);
                        parent.AppendChild(q);
                        break;
                    }
                    case 5:
                    {
                        var l = new ListBlock { ListKind = r.Next(2) == 0 ? ListKind.Bullet : ListKind.Ordered, IsTight = r.Next(2) == 0 };
                        int items = 1 + r.Next(3);
                        for (int j = 0; j < items; j++)
                        {
                            var it = new ListItem { TaskState = (TaskState)r.Next(3) };
                            AddBlocks(it, r, depth + 1);
                            l.AppendChild(it);
                        }
                        parent.AppendChild(l);
                        break;
                    }
                    case 6:
                        parent.AppendChild(new CodeBlock { IsFenced = r.Next(3) > 0, Info = r.Next(2) == 0 ? "" : "cs x", Code = Words(r, 6).Replace(' ', '\n') + "\n" });
                        break;
                    case 7:
                        parent.AppendChild(new ThematicBreak());
                        break;
                    default:
                        parent.AppendChild(new HtmlBlock { Html = "<div>\n" + Words(r, 3).Replace("\n", " ") + "\n</div>\n" });
                        break;
                }
            }
        }

        internal static MarkdownDocument BuiltTree(int seed)
        {
            var r = new Random(seed);
            var doc = new MarkdownDocument();
            AddBlocks(doc, r, 0);
            return doc;
        }

        [Theory]
        [MemberData(nameof(WriterConfigs))]
        public void Writer_keeps_every_character_of_a_built_tree_or_reports_the_loss(string parse, string writer)
        {
            var failures = new List<string>();
            var po = GateCore.Parse(parse);
            int baseSeed = Seed(31);
            for (int i = 0; i < 3000; i++)
            {
                var doc = BuiltTree(baseSeed + i);
                var r = MarkdownWriter.WriteDetailed(doc, GateCore.Writer(writer));
                var before = HtmlTextCensus(MarkdownHtmlRenderer.Render(doc, Escaped()), altAndTitle: true);
                var after = HtmlTextCensus(MarkdownHtmlRenderer.Render(MarkdownParser.Parse(r.Text, po), Escaped()), altAndTitle: true);
                string miss = Missing(before, after);
                if (miss.Length > 0 && !r.Warnings.Any(w => w.Severity == MarkupWarningSeverity.ContentLoss))
                    failures.Add("seed " + (baseSeed + i) + ": lost " + miss + " | written " + J(r.Text));
            }
            AssertNone(failures, "built trees lost characters in writing without a ContentLoss warning (" + parse + "/" + writer + ")");
        }

        /// <summary>
        /// The built trees longer campaigns (CHUVADI_GUARD_SEED) found losing text, each fixed in the writer (D-520, D-544):
        /// they stay in the standing run so none can come back.
        /// </summary>
        [Theory]
        [InlineData(255386)]
        [InlineData(303326)]
        [InlineData(319410)]
        [InlineData(461906)]
        [InlineData(530830)]
        [InlineData(792517)]
        [InlineData(1244269)]
        [InlineData(1671706)]
        public void Writer_keeps_every_character_of_the_trees_campaigns_found(int seed)
        {
            foreach (var cfg in WriterConfigs())
            {
                string parse = (string)cfg[0], writer = (string)cfg[1];
                var doc = BuiltTree(seed);
                var r = MarkdownWriter.WriteDetailed(doc, GateCore.Writer(writer));
                var before = HtmlTextCensus(MarkdownHtmlRenderer.Render(doc, Escaped()), altAndTitle: true);
                var after = HtmlTextCensus(MarkdownHtmlRenderer.Render(MarkdownParser.Parse(r.Text, GateCore.Parse(parse)), Escaped()), altAndTitle: true);
                string miss = Missing(before, after);
                Assert.True(miss.Length == 0 || r.Warnings.Any(w => w.Severity == MarkupWarningSeverity.ContentLoss),
                    "seed " + seed + " " + parse + "/" + writer + ": lost " + miss);
            }
        }

        // ================================================================ HTML serializer

        private static IEnumerable<(string Id, string Html)> HtmlCorpus()
        {
            foreach (var file in Directory.GetFiles(SpecFile.ConformancePath("html5lib", "tree-construction"), "*.dat").OrderBy(f => f, StringComparer.Ordinal))
                foreach (var t in TreeDump.Load(file))
                    if (t.Fragment is null) yield return (t.ToString(), t.Data);
            for (int i = 0; i < XssVectors.All.Length; i++) yield return ("xss#" + i, XssVectors.All[i]);
            var h = GateCore.Html("H-Spec");
            var po = GateCore.Parse("P-GFM");
            foreach (var c in s_gate.Value) yield return ("gate:" + c.Id, MarkdownHtmlRenderer.Render(MarkdownParser.Parse(c.Input, po), h));
        }

        [Fact]
        public void Html_serializer_reads_back_the_same_tree_unless_warned()
        {
            var silent = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var (id, html) in HtmlCorpus())
            {
                var d1 = HtmlParser.Parse(html);
                var r = HtmlSerializer.SerializeDetailed(d1);
                if (r.Warnings.Count > 0) continue;
                var d2 = HtmlParser.Parse(r.Text);
                if (TreeDump.Dump(d1) != TreeDump.Dump(d2)) silent["document\t" + id] = "parser-recovery";
            }
            CheckKnown("serializer-known-differences.txt", silent);
        }

        // ================================================================ plain text

        private static readonly string[] s_textBits =
        {
            "a", "word", " ", "  ", "\t", "\n", "\r\n", "\r", "\n\n", "\n\n\n", "> ", ">> ", ">", "\0", "\uE000", "\u00A0", "ß", "😀",
            "<", ">", "&", "&amp;", "\"", "http://x.y/z", "www.a.b", "a@b.c", "mailto:a@b.c", "(", ")", ".", "-- ", " \n", "\u2028", "\uFEFF",
        };

        private static string RandomText(Random r)
        {
            var sb = new StringBuilder();
            int n = r.Next(30);
            for (int i = 0; i < n; i++) sb.Append(s_textBits[r.Next(s_textBits.Length)]);
            return sb.ToString();
        }

        private static IEnumerable<TextToHtmlOptions> TextOptions()
        {
            foreach (var layout in new[] { TextLayout.PreWrap, TextLayout.Preformatted, TextLayout.Paragraphs })
                foreach (bool quotes in new[] { false, true })
                    foreach (bool flowed in new[] { false, true })
                        foreach (bool tabs in new[] { false, true })
                            foreach (var links in new[] { LinkHandling.Inert, LinkHandling.Active, LinkHandling.Rewrite })
                                yield return GateCore.Trusted(new TextToHtmlOptions { Layout = layout, QuoteLevels = quotes, FormatFlowed = flowed, DelSp = flowed, ExpandTabs = tabs, Links = links });
        }

        [Fact]
        public void Plain_text_keeps_every_character_or_reports_it()
        {
            var failures = new List<string>();
            var options = TextOptions().ToList();
            int baseSeed = Seed(37);
            for (int i = 0; i < 1500; i++)
            {
                var rnd = new Random(baseSeed + i);
                string text = RandomText(rnd);
                foreach (var o in options)
                {
                    var r = PlainText.ToHtmlDetailed(text, o);
                    var root = HtmlParser.ParseFragment(r.Text);
                    var before = new Dictionary<string, int>();
                    Count(before, text);
                    var after = new Dictionary<string, int>();
                    foreach (var n in root.Descendants()) if (n is HtmlText t) Count(after, t.Data);
                    // NUL is written as U+FFFD and reported (D-513)
                    if (before.TryGetValue("\0", out int nul) && r.Warnings.Any(w => w.Code == MarkupWarningCode.NullCharacterReplaced))
                    {
                        before.Remove("\0");
                        before["\uFFFD"] = before.GetValueOrDefault("\uFFFD") + nul;
                    }
                    // quote markers become blockquote levels (QuoteLevels): a '>' may become structure, never anything else
                    if (o.QuoteLevels) before.Remove(">");
                    string miss = Missing(before, after);
                    string where = "seed " + (baseSeed + i) + " " + o.Layout + (o.QuoteLevels ? " quotes" : "") + (o.FormatFlowed ? " flowed" : "") + (o.ExpandTabs ? " tabs" : "") + " " + o.Links;
                    if (miss.Length > 0) failures.Add(where + ": lost " + miss + " | " + J(text));
                    // without quote levels and flowed text, the two pre-wrapped layouts keep the text exactly (line ends
                    // read as LF, as HTML reads them)
                    if (!o.QuoteLevels && !o.FormatFlowed && !o.ExpandTabs && o.Layout != TextLayout.Paragraphs)
                    {
                        string expect = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\0', '\uFFFD');
                        // PlainText ends the last line at its line feed, so one final line feed is not written (by design
                        // since 1.0; whether to keep it is an open question for Arun, D-516)
                        if (expect.EndsWith('\n')) expect = expect.Substring(0, expect.Length - 1);
                        string got = root.TextContent;
                        if (got != expect) failures.Add(where + ": text " + J(got) + " is not " + J(expect));
                    }
                }
            }
            AssertNone(failures, "plain-text conversions lost characters");
        }

        // ================================================================ sanitizer

        private static IEnumerable<(string Name, SanitizerPolicy Policy)> Policies()
        {
            yield return ("default", new SanitizerPolicy());
            yield return ("form-text", new SanitizerPolicy { FormValuesAsText = true });
            yield return ("sheets", new SanitizerPolicy { StyleSheets = StyleSheetHandling.Sanitize, AllowEmbeddedFonts = true });
        }

        [Fact]
        public void Sanitizer_keeps_text_and_attributes_or_records_their_removal()
        {
            var failures = new List<string>();
            var corpus = HtmlCorpus().ToList();
            foreach (var (pname, policy) in Policies())
            {
                foreach (var (id, html) in corpus)
                {
                    var r = HtmlSanitizer.Sanitize(html, policy);
                    var removed = new HashSet<string>(r.Actions.Where(a => a.Kind == SanitizerActionKind.RemovedElement).Select(a => a.Element), StringComparer.Ordinal);
                    var inputDoc = HtmlParser.Parse(html);
                    // text the sanitizer did not record removing: everything outside the elements it recorded
                    var before = new Dictionary<string, int>();
                    var after = new Dictionary<string, int>();
                    CountOutside(inputDoc, removed, before);
                    foreach (var n in r.Fragment.Descendants()) if (n is HtmlText t && !InStyle(t)) Count(after, t.Data);
                    // the document's title is carried on the result
                    Count(after, r.Title);
                    // style sheet text is CSS, which sanitizing rewrites (the CSS guard checks it): here a style sheet
                    // must be kept or recorded
                    bool hadStyle = inputDoc.Descendants().Any(n => n is HtmlElement { LocalName: "style" } st && !Inside(st, removed) && InputTokens(st.TextContent).Count > 0);
                    bool keptStyle = r.Fragment.Descendants().Any(n => n is HtmlElement { LocalName: "style" });
                    if (hadStyle && !keptStyle && !r.Actions.Any(a => a.Element == "style" && a.Kind is SanitizerActionKind.RemovedElement or SanitizerActionKind.RemovedCssRule or SanitizerActionKind.RemovedCssDeclaration))
                        failures.Add(pname + " " + id + ": a style sheet gone without a record");
                    string miss = Missing(before, after);
                    if (miss.Length > 0) failures.Add(pname + " " + id + ": text lost without a record: " + miss + " | " + J(html.Length > 160 ? html.Substring(0, 160) : html));

                    // attributes: each element/attribute pair of the input is in the output, or the sanitizer recorded it
                    var outPairs = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var n in r.Fragment.Descendants())
                        if (n is HtmlElement e) foreach (var a in e.Attributes) outPairs.Add(e.LocalName + "@" + a.Name);
                    foreach (var n in inputDoc.Descendants())
                    {
                        if (n is not HtmlElement e || Inside(e, removed)) continue;
                        foreach (var a in e.Attributes)
                        {
                            if (outPairs.Contains(e.LocalName + "@" + a.Name)) continue;
                            // a URL that moved into the wrapper's style and was blocked is recorded with that URL
                            bool recorded = r.Actions.Any(x => x.Attribute == a.Name || (x.Element == e.LocalName && x.Kind is SanitizerActionKind.RemovedElement or SanitizerActionKind.UnwrappedElement)
                                || (x.Kind == SanitizerActionKind.BlockedResource && x.Element == e.LocalName && x.Detail == a.Value));
                            if (!recorded) failures.Add(pname + " " + id + ": attribute " + e.LocalName + "@" + a.Name + " gone without a record");
                        }
                    }
                }
            }
            AssertNone(failures, "sanitizer removals without a record");
        }

        private static bool Inside(HtmlNode n, HashSet<string> removed)
        {
            for (var p = n; p is not null; p = p.Parent)
                if (p is HtmlElement e && removed.Contains(e.LocalName)) return true;
            return false;
        }

        private static void CountOutside(HtmlNode root, HashSet<string> removed, Dictionary<string, int> census)
        {
            foreach (var n in root.Descendants())
                if (n is HtmlText t && !Inside(t, removed) && !InStyle(t)) Count(census, t.Data);
        }

        private static bool InStyle(HtmlNode n) => n.Parent is HtmlElement { LocalName: "style" };

        // ================================================================ CSS

        private static readonly string[] s_cssBits =
        {
            "a", "b", "p", ".k", "#i", " ", "{", "}", ";", ":", "color", "red", "1px", "50%", "2.5em", "\"s t\"", "'q'", "url(x.png)", "url(x y)",
            "rgb(1,2,3)", "!important", "@media print", "@font-face", "@keyframes k", "from", "to", "/* c */", "\\41", "\\", "\n", "<!--", "-->",
            ",", ">", "+", "~", "*", "[x=y]", "(", ")", "--v", "var(--v)", "calc(1px + 2%)", "\"bad\nstring", "@import 'x'", "&", "\0",
        };

        private static string RandomCss(Random r)
        {
            var sb = new StringBuilder();
            int n = r.Next(40);
            for (int i = 0; i < n; i++) sb.Append(s_cssBits[r.Next(s_cssBits.Length)]);
            return sb.ToString();
        }

        /// <summary>
        /// The content tokens of CSS (names, values, strings, numbers, hashes and delimiters other than '!'), counted;
        /// structure (whitespace, ':', ';', commas, brackets) and comments are not content.
        /// </summary>
        private static void CssTokens(IEnumerable<CssComponentValue> values, Dictionary<string, int> census)
        {
            foreach (var v in values)
            {
                switch (v)
                {
                    case CssToken t:
                        AddToken(t, census);
                        break;
                    case CssFunction f:
                        // url("x") (a function with one string) is the same value as the token url(x), which is how the
                        // serializer writes a URL token
                        var args = f.Arguments.Where(x => x is not CssToken { Type: CssTokenType.Whitespace }).ToList();
                        if (f.Name.Equals("url", StringComparison.OrdinalIgnoreCase) && args.Count == 1 && args[0] is CssToken { Type: CssTokenType.String } us)
                        {
                            Bump(census, "url:" + us.Value);
                            break;
                        }
                        Bump(census, "fn:" + f.Name.ToLowerInvariant());
                        CssTokens(f.Arguments, census);
                        break;
                    case CssSimpleBlock b:
                        CssTokens(b.Values, census);
                        break;
                }
            }
        }

        private static void Bump(Dictionary<string, int> c, string k) => c[k] = c.GetValueOrDefault(k) + 1;

        private static void AddToken(CssToken t, Dictionary<string, int> census)
        {
            switch (t.Type)
            {
                case CssTokenType.Ident: Bump(census, "id:" + t.Value.ToLowerInvariant()); break;
                case CssTokenType.AtKeyword: Bump(census, "at:" + t.Value.ToLowerInvariant()); break;
                case CssTokenType.Hash: Bump(census, "#" + t.Value); break;
                case CssTokenType.String:
                case CssTokenType.BadString: Bump(census, "s:" + t.Value); break;
                case CssTokenType.Url: Bump(census, "url:" + t.Value); break;
                case CssTokenType.Number:
                case CssTokenType.Percentage:
                case CssTokenType.Dimension: Bump(census, "n:" + t.Value + t.Unit.ToLowerInvariant() + (t.Type == CssTokenType.Percentage ? "%" : "")); break;
                case CssTokenType.Delim when t.Value != "!": Bump(census, "d:" + t.Value); break;
            }
        }

        private static void SheetTokens(IEnumerable<CssRule> rules, Dictionary<string, int> census)
        {
            foreach (var rule in rules)
            {
                if (rule is CssAtRule at) Bump(census, "at:" + at.Name.ToLowerInvariant());
                CssTokens(rule.Prelude, census);
                DeclarationTokens(rule.Declarations, census);
                SheetTokens(rule.Rules, census);
            }
        }

        private static void DeclarationTokens(IEnumerable<CssDeclaration> decls, Dictionary<string, int> census)
        {
            foreach (var d in decls)
            {
                Bump(census, "id:" + d.Name.ToLowerInvariant());
                CssTokens(d.Value, census);
                if (d.Important) Bump(census, "id:important");
            }
        }

        private static Dictionary<string, int> InputTokens(string css)
        {
            var census = new Dictionary<string, int>();
            var tokens = new CssTokenizer(css).TokenizeAll();
            foreach (var t in tokens)
            {
                if (t.Type == CssTokenType.Function) Bump(census, "fn:" + t.Value.ToLowerInvariant());
                else AddToken(t, census);
            }
            return census;
        }

        private static readonly MarkupWarningCode[] s_cssLoss = { MarkupWarningCode.InvalidCssDeclaration, MarkupWarningCode.CssBadUrl, MarkupWarningCode.CssNestingLimitReached };

        [Fact]
        public void Css_reader_keeps_every_token_or_reports_it_and_the_serializer_is_a_fixed_point()
        {
            var failures = new List<string>();
            int baseSeed = Seed(41);
            for (int i = 0; i < 6000; i++)
            {
                string css = RandomCss(new Random(baseSeed + i));
                var input = InputTokens(css);

                var sheet = CssParser.ParseStyleSheet(css);
                var kept = new Dictionary<string, int>();
                SheetTokens(sheet.Rules, kept);
                string miss = Missing(input, kept);
                if (miss.Length > 0 && !sheet.Warnings.Any(w => s_cssLoss.Contains(w.Code)))
                    failures.Add("sheet seed " + (baseSeed + i) + ": lost " + miss + " | " + J(css));

                var decl = CssParser.ParseDeclarationsDetailed(css);
                var keptDecl = new Dictionary<string, int>();
                DeclarationTokens(decl.Declarations, keptDecl);
                string missDecl = Missing(input, keptDecl);
                if (missDecl.Length > 0 && !decl.Warnings.Any(w => s_cssLoss.Contains(w.Code)))
                    failures.Add("declarations seed " + (baseSeed + i) + ": lost " + missDecl + " | " + J(css));

                // the serializer writes what reads back as the same sheet
                string once = CssSerializer.Serialize(sheet);
                var again = CssParser.ParseStyleSheet(once);
                string twice = CssSerializer.Serialize(again);
                var keptAgain = new Dictionary<string, int>();
                SheetTokens(again.Rules, keptAgain);
                // whitespace may settle in the second round (a lone backslash is written with a newline after it, which
                // reads back as one more whitespace token; two whitespace tokens read back as one): the runs of whitespace
                // must then match, and the third round must be stable
                string thrice = CssSerializer.Serialize(CssParser.ParseStyleSheet(twice));
                static string Ws(string x) => System.Text.RegularExpressions.Regex.Replace(x, @"\s+", " ");
                bool fixedPoint = once == twice || (Ws(once).Replace(" ", "") == Ws(twice).Replace(" ", "") && twice == thrice);
                string why = !fixedPoint ? "not a fixed point: " + J(twice)
                    : Missing(kept, keptAgain) is { Length: > 0 } m ? "reads back without " + m
                    : again.Warnings.FirstOrDefault(w => s_cssLoss.Contains(w.Code)) is MarkupWarning lw ? "reads back with " + lw.Code
                    : string.Empty;
                if (why.Length > 0) failures.Add("serializer seed " + (baseSeed + i) + ": " + J(once) + " " + why);
            }
            AssertNone(failures, "CSS tokens lost without a warning");
        }

        // ================================================================ Markdown to HTML (needs revision 11)

        /// <summary>
        /// The renderer keeps every character of the document's text, code, raw HTML (escaped here so it is counted),
        /// image descriptions and titles, or reports the loss (the parser's warnings and RenderDetailed's).
        /// </summary>
        [Fact]
        public void Renderer_keeps_every_character_of_the_document_or_reports_it()
        {
            var detailed = typeof(MarkdownHtmlRenderer).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m => m.Name == "RenderDetailed" && m.ReturnType == typeof(MarkupTextResult));
            Assert.True(detailed is not null, "MarkdownHtmlRenderer.RenderDetailed is not built yet (revision 11)");
            var failures = new List<string>();
            var po = GateCore.Parse("P-GFM");
            // the configurations that escape or strip raw HTML: raw HTML passed through is markup a reader acts on (an open
            // comment hides the text after it), so its output can't be counted as text; the frozen gate pins it
            foreach (var hname in new[] { "H-Default", "H-Strip", "H-Alt2" })
            {
                foreach (var c in s_gate.Value)
                {
                    var doc = MarkdownParser.Parse(c.Input, po);
                    var o = GateCore.Html(hname);
                    var args = detailed!.GetParameters().Select((p, k) => k == 0 ? doc : k == 1 ? o : p.HasDefaultValue ? p.DefaultValue : null).ToArray();
                    var r = (MarkupTextResult)detailed.Invoke(null, args)!;
                    var before = new Dictionary<string, int>();
                    foreach (var n in doc.Descendants())
                    {
                        switch (n)
                        {
                            case TextInline t: Count(before, t.Text); break;
                            case CodeSpan cs: Count(before, cs.Code); break;
                            case CodeBlock cb: Count(before, cb.Code); Count(before, cb.Info); break;
                            case HtmlInline hi: Count(before, hi.Html); break;
                            case HtmlBlock hb: Count(before, hb.Html); break;
                            case LinkBase l: Count(before, l.Title); break;
                        }
                    }
                    var after = new Dictionary<string, int>();
                    foreach (var n in HtmlParser.ParseFragment(r.Text).Descendants())
                    {
                        if (n is HtmlText t) Count(after, t.Data);
                        else if (n is HtmlElement e) foreach (var a in e.Attributes) Count(after, a.Value);
                        else if (n is HtmlComment cm) Count(after, "<!--" + cm.Data + "-->");
                    }
                    string miss = Missing(before, after);
                    // the parser's warnings count too (a duplicate footnote definition is found when parsing)
                    if (miss.Length > 0 && !r.Warnings.Concat(doc.Warnings).Any(w => w.Severity == MarkupWarningSeverity.ContentLoss))
                        failures.Add(hname + " " + c.Id + ": lost " + miss);
                }
            }
            AssertNone(failures, "rendered documents lost characters without a ContentLoss warning");
        }
    }
}

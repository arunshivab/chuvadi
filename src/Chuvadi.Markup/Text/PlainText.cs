using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Chuvadi.Markup.Internal;
using Chuvadi.Markup.Markdown.Parsing;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Text
{
    /// <summary>How plain text is laid out in HTML.</summary>
    public enum TextLayout
    {
        /// <summary>A <c>div</c> with <c>white-space: pre-wrap</c>: every space and line break kept, long lines wrap. Default.</summary>
        PreWrap,
        /// <summary>A <c>pre</c> element (monospace, no wrapping unless styled).</summary>
        Preformatted,
        /// <summary>Paragraphs at blank lines, <c>&lt;br&gt;</c> for single line breaks, runs of spaces kept with <c>&amp;nbsp;</c>.</summary>
        Paragraphs,
    }

    /// <summary>Options for <see cref="PlainText.ToHtml"/>.</summary>
    public sealed class TextToHtmlOptions
    {
        /// <summary>Layout. Default <see cref="TextLayout.PreWrap"/>.</summary>
        public TextLayout Layout { get; set; } = TextLayout.PreWrap;

        /// <summary>Replace tabs with spaces up to the next multiple of <see cref="TabSize"/>. Default false (the CSS <c>tab-size</c> is set instead).</summary>
        public bool ExpandTabs { get; set; }

        /// <summary>Tab stop width. Default 8.</summary>
        public int TabSize { get; set; } = 8;

        /// <summary>Turn <c>http(s)://</c>, <c>ftp://</c>, <c>www.</c> addresses and email addresses into links. Default true.</summary>
        public bool Autolink { get; set; } = true;

        /// <summary>How detected links are emitted (as in the sanitizer). Default <see cref="LinkHandling.Inert"/>, the same safe default as <see cref="Sanitization.SanitizerPolicy.Links"/>; set <see cref="LinkHandling.Active"/> for live links.</summary>
        public LinkHandling Links { get; set; } = LinkHandling.Inert;

        /// <summary>Attribute holding the destination of inert or rewritten links. Default <c>data-chuvadi-href</c>.</summary>
        public string? InertLinkAttribute { get; set; } = "data-chuvadi-href";

        /// <summary>Template for <see cref="LinkHandling.Rewrite"/>; <c>{url}</c> is the percent-encoded destination.</summary>
        public string LinkRewriteTemplate { get; set; } = "#{url}";

        /// <summary>Add <c>target="_blank" rel="noopener noreferrer"</c> to kept links. Default true.</summary>
        public bool LinksOpenInNewWindow { get; set; } = true;

        /// <summary>Render mail quoting (lines starting with <c>&gt;</c>) as nested <c>blockquote</c>s. Default true.</summary>
        public bool QuoteLevels { get; set; } = true;

        /// <summary>Decode RFC 3676 format=flowed (soft line breaks joined, space-stuffing removed). Default false.</summary>
        public bool FormatFlowed { get; set; }

        /// <summary>RFC 3676 DelSp=yes: remove the trailing space of soft-broken lines when joining. Default false.</summary>
        public bool DelSp { get; set; }

        /// <summary>Class of the wrapper element (null for none). Default <c>chuvadi-text</c>.</summary>
        public string? WrapperClass { get; set; } = "chuvadi-text";

        /// <summary>Limits (input length, output size). Default <see cref="MarkupLimits.Strict"/>, safe for untrusted input (D-429); set <c>new MarkupLimits()</c> for the larger trusted-input limits.</summary>
        public MarkupLimits Limits { get; set; } = MarkupLimits.Strict();
    }

    /// <summary>
    /// Plain text (TXT files, text/plain mail): <see cref="Read(ReadOnlySpan{byte}, PlainTextReadOptions?, CancellationToken)"/>
    /// decodes bytes to the exact text, and <see cref="ToHtml"/> converts text to safe HTML. All text is escaped; the only
    /// markup produced is structural.
    /// </summary>
    public static partial class PlainText
    {
        private readonly record struct Line(int Depth, string Text, bool Flowed);

        /// <summary>Converts plain text to HTML.</summary>
        public static string ToHtml(string text, TextToHtmlOptions? options = null, CancellationToken cancellationToken = default)
            => ToHtmlCore(text, options, null, cancellationToken);

        /// <summary>
        /// Converts plain text to HTML, and says what the HTML approximates: <see cref="MarkupWarningCode.NestingLimitReached"/>
        /// when quote levels pass <c>MaxNestingDepth / 2</c> (the extra <c>&gt;</c> markers are kept as text), and
        /// <see cref="MarkupWarningCode.NullCharacterReplaced"/> for each U+0000, which HTML can't carry. The text is
        /// exactly what <see cref="ToHtml"/> returns; warning spans index into <paramref name="text"/>.
        /// </summary>
        public static MarkupTextResult ToHtmlDetailed(string text, TextToHtmlOptions? options = null, CancellationToken cancellationToken = default)
        {
            var warnings = new MarkupWarningCollector();
            string html = ToHtmlCore(text, options, warnings, cancellationToken);
            return new MarkupTextResult(html, warnings.ToList());
        }

        private static string ToHtmlCore(string text, TextToHtmlOptions? options, MarkupWarningCollector? warnings, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(text);
            options ??= new TextToHtmlOptions();
            options.Limits.Validate();
            Guard.InputLength(text.Length, options.Limits);
            var poll = new CancellationPoll(cancellationToken);
            string original = text;
            if (warnings is not null)
            {
                // D-513 (item 4): HTML can't carry U+0000; each one is written as U+FFFD, and reported
                int first = original.IndexOf('\0');
                if (first >= 0) warnings.Report(MarkupWarningCode.NullCharacterReplaced, new SourceSpan(first, 1), original.AsSpan().Count('\0'));
            }
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            if (text.EndsWith('\n')) text = text.Substring(0, text.Length - 1);

            var lines = SplitLines(text, options, ref poll, warnings, original);
            var o = new OutputSink(options.Limits.MaxOutputChars, text.Length + 256);
            bool pre = options.Layout != TextLayout.Paragraphs;
            string tag = options.Layout == TextLayout.Preformatted ? "pre" : "div";
            o.Write('<');
            o.Write(tag);
            if (!string.IsNullOrEmpty(options.WrapperClass) && SanitizerEngine.IsValidClass(options.WrapperClass))
            {
                o.Write(" class=\"");
                o.Write(options.WrapperClass);
                o.Write('"');
            }
            if (options.Layout == TextLayout.PreWrap)
            {
                o.Write(" style=\"white-space: pre-wrap");
                if (!options.ExpandTabs) o.Write("; tab-size: " + Math.Max(1, options.TabSize));
                o.Write('"');
            }
            else if (options.Layout == TextLayout.Preformatted && !options.ExpandTabs)
            {
                o.Write(" style=\"tab-size: " + Math.Max(1, options.TabSize) + "\"");
            }
            o.Write('>');
            // D-516 guard: an HTML parser drops a line feed right after <pre>, so a text that starts with one needs a
            // second (what HTML serializers write)
            if (options.Layout == TextLayout.Preformatted && text.Length > 0 && text[0] == '\n') o.Write('\n');

            int depth = 0;
            int i = 0;
            while (i < lines.Count)
            {
                poll.Tick();
                int d = lines[i].Depth;
                while (depth < d) { o.Write("<blockquote>"); depth++; }
                while (depth > d) { o.Write("</blockquote>"); depth--; }
                // collect the run at this depth
                int j = i;
                var run = new StringBuilder();
                while (j < lines.Count && lines[j].Depth == d)
                {
                    if (j > i && !lines[j - 1].Flowed) run.Append('\n');
                    run.Append(lines[j].Text);
                    j++;
                }
                string block = run.ToString();
                if (pre)
                {
                    // newlines around blockquotes are implied by the block boundary
                    WriteText(o, block, options);
                }
                else
                {
                    WriteParagraphs(o, block, options);
                }
                i = j;
            }
            while (depth > 0) { o.Write("</blockquote>"); depth--; }
            o.Write("</");
            o.Write(tag);
            o.Write('>');
            return o.ToString();
        }

        private static List<Line> SplitLines(string text, TextToHtmlOptions options, ref CancellationPoll poll, MarkupWarningCollector? warnings, string original)
        {
            var result = new List<Line>();
            int maxDepth = Math.Max(1, options.Limits.MaxNestingDepth / 2);
            int originalLineStart = 0;
            foreach (var raw in text.Split('\n'))
            {
                poll.Tick();
                string line = raw;
                int depth = 0;
                if (options.QuoteLevels || options.FormatFlowed)
                {
                    int k = 0;
                    int kAtMax = -1;
                    while (k < line.Length && line[k] == '>')
                    {
                        depth++;
                        k++;
                        if (!options.FormatFlowed && k < line.Length && line[k] == ' ' && k + 1 < line.Length && line[k + 1] == '>') k++;
                        if (depth == maxDepth) kAtMax = k;
                    }
                    if (!options.QuoteLevels && !options.FormatFlowed) { depth = 0; k = 0; }
                    // D-509 (G3): past the depth limit the extra markers stay in the line as text, so no character is lost.
                    if (options.QuoteLevels && depth > maxDepth)
                    {
                        k = kAtMax;
                        depth = maxDepth;
                        warnings?.Report(MarkupWarningCode.NestingLimitReached, new SourceSpan(originalLineStart, LineLength(original, originalLineStart)));
                    }
                    line = line.Substring(k);
                    if (depth > 0 && line.StartsWith(' ')) line = line.Substring(1);
                    else if (depth == 0 && options.FormatFlowed && line.StartsWith(' ')) line = line.Substring(1); // space-stuffing
                    if (!options.QuoteLevels)
                    {
                        line = raw;
                        depth = 0;
                    }
                }
                bool flowed = false;
                if (options.FormatFlowed && line.EndsWith(' ') && line != "-- ")
                {
                    flowed = true;
                    if (options.DelSp) line = line.Substring(0, line.Length - 1);
                }
                if (options.ExpandTabs && line.IndexOf('\t') >= 0) line = ExpandTabs(line, Math.Max(1, options.TabSize));
                result.Add(new Line(depth, line, flowed));
                originalLineStart = NextLineStart(original, originalLineStart);
            }
            return result;
        }

        /// <summary>The length of the line starting at <paramref name="start"/> in the caller's text, without its line ending.</summary>
        private static int LineLength(string s, int start)
        {
            int i = start;
            while (i < s.Length && s[i] != '\n' && s[i] != '\r') i++;
            return i - start;
        }

        /// <summary>Where the next line starts in the caller's text (LF, CR or CR LF end a line).</summary>
        private static int NextLineStart(string s, int start)
        {
            int i = start + LineLength(s, start);
            if (i < s.Length && s[i] == '\r' && i + 1 < s.Length && s[i + 1] == '\n') return i + 2;
            return i < s.Length ? i + 1 : i;
        }

        private static string ExpandTabs(string s, int size)
        {
            var sb = new StringBuilder(s.Length + 16);
            int col = 0;
            foreach (char c in s)
            {
                if (c == '\t')
                {
                    int n = size - col % size;
                    sb.Append(' ', n);
                    col += n;
                }
                else
                {
                    sb.Append(c);
                    col++;
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Paragraph layout: lines separated by one blank line form paragraphs. D-509 (G17): no blank line is lost; each one
        /// past the first between two paragraphs, and each before the first or after the last, is written as <c>&lt;br&gt;</c>.
        /// </summary>
        private static void WriteParagraphs(OutputSink o, string block, TextToHtmlOptions options)
        {
            var lines = block.Split('\n');
            int i = 0;
            bool any = false;
            while (i < lines.Length)
            {
                int blanks = 0;
                while (i < lines.Length && lines[i].Length == 0) { blanks++; i++; }
                if (i == lines.Length)
                {
                    for (int k = 0; k < blanks; k++) o.Write("<br>");
                    break;
                }
                int extra = any ? blanks - 1 : blanks;
                for (int k = 0; k < extra; k++) o.Write("<br>");
                o.Write("<p>");
                bool firstLine = true;
                while (i < lines.Length && lines[i].Length > 0)
                {
                    if (!firstLine) o.Write("<br>");
                    WriteText(o, lines[i], options, keepSpaces: true);
                    firstLine = false;
                    i++;
                }
                o.Write("</p>");
                any = true;
            }
        }

        private static void WriteText(OutputSink o, string text, TextToHtmlOptions options, bool keepSpaces = false)
        {
            int pos = 0;
            if (options.Autolink)
            {
                foreach (var (start, length, href) in FindLinks(text))
                {
                    if (start > pos) Escape(o, text, pos, start, keepSpaces);
                    WriteLink(o, href, text.Substring(start, length), options);
                    pos = start + length;
                }
            }
            if (pos < text.Length) Escape(o, text, pos, text.Length, keepSpaces);
        }

        /// <summary>
        /// Escapes <paramref name="text"/>[<paramref name="from"/>..<paramref name="to"/>). With <paramref name="keepSpaces"/>
        /// (paragraph layout), a space at the start of the line or right after another space is written as
        /// <c>&amp;nbsp;</c> so HTML does not collapse it. Every other character is written as it is (D-509, G1: no
        /// character of the input stands in for anything else).
        /// </summary>
        private static void Escape(OutputSink o, string text, int from, int to, bool keepSpaces)
        {
            int start = from;
            for (int i = from; i < to; i++)
            {
                char c = text[i];
                string? rep = c switch
                {
                    '&' => "&amp;",
                    '<' => "&lt;",
                    '>' => "&gt;",
                    '"' => "&quot;",
                    '\0' => "\uFFFD",
                    ' ' when keepSpaces && (i == 0 || text[i - 1] == ' ') => "&nbsp;",
                    // D-509 (G17): HTML collapses a tab in a paragraph; keep the tab itself, rendered where it stands
                    '\t' when keepSpaces => "<span style=\"white-space:pre\">\t</span>",
                    _ => null,
                };
                if (rep is null) continue;
                if (i > start) o.Write(text.AsSpan(start, i - start));
                o.Write(rep);
                start = i + 1;
            }
            if (start < to) o.Write(text.AsSpan(start, to - start));
        }

        private static void Escape(OutputSink o, string text, bool keepSpaces) => Escape(o, text, 0, text.Length, keepSpaces);

        private static void WriteLink(OutputSink o, string href, string text, TextToHtmlOptions options)
        {
            switch (options.Links)
            {
                case LinkHandling.Inert:
                    o.Write("<a");
                    if (options.InertLinkAttribute is not null)
                    {
                        o.Write(' ');
                        o.Write(options.InertLinkAttribute);
                        o.Write("=\"");
                        Escape(o, href, false);
                        o.Write('"');
                    }
                    o.Write(" title=\"");
                    Escape(o, href, false);
                    o.Write("\">");
                    break;
                case LinkHandling.Rewrite:
                    o.Write("<a href=\"");
                    Escape(o, options.LinkRewriteTemplate.Replace("{url}", Uri.EscapeDataString(href), StringComparison.Ordinal), false);
                    o.Write('"');
                    if (options.InertLinkAttribute is not null)
                    {
                        o.Write(' ');
                        o.Write(options.InertLinkAttribute);
                        o.Write("=\"");
                        Escape(o, href, false);
                        o.Write('"');
                    }
                    o.Write('>');
                    break;
                default:
                    o.Write("<a href=\"");
                    Escape(o, href, false);
                    o.Write('"');
                    if (options.LinksOpenInNewWindow) o.Write(" target=\"_blank\" rel=\"noopener noreferrer\"");
                    o.Write('>');
                    break;
            }
            Escape(o, text, false);
            o.Write("</a>");
        }

        /// <summary>Finds URLs and email addresses (start, length, destination).</summary>
        internal static IEnumerable<(int Start, int Length, string Href)> FindLinks(string s)
        {
            string[] prefixes = { "https://", "http://", "ftp://", "www.", "mailto:" };
            var next = new int[prefixes.Length];
            for (int p = 0; p < prefixes.Length; p++) next[p] = -2;
            int nextAt = -2;
            int i = 0;
            while (i < s.Length)
            {
                // cached next occurrences keep the scan linear
                int best = -1;
                string? kind = null;
                for (int p = 0; p < prefixes.Length; p++)
                {
                    if (next[p] != -1 && next[p] < i) next[p] = s.IndexOf(prefixes[p], i, StringComparison.OrdinalIgnoreCase);
                    if (next[p] >= 0 && (best < 0 || next[p] < best)) { best = next[p]; kind = prefixes[p]; }
                }
                if (nextAt != -1 && nextAt < i) nextAt = s.IndexOf('@', i);
                int at = nextAt;
                int emailStart = -1, emailLen = 0;
                if (at > 0 && (best < 0 || at < best + 2048))
                {
                    int a = at;
                    while (a > i && at - a < 256 && (CharUtil.IsAsciiAlnum(s[a - 1]) || ".+-_".IndexOf(s[a - 1]) >= 0)) a--;
                    int b = at + 1;
                    int dots = 0;
                    while (b < s.Length && b - at < 256 && (CharUtil.IsAsciiAlnum(s[b]) || s[b] == '-' || s[b] == '.' || s[b] == '_'))
                    {
                        if (s[b] == '.' && b + 1 < s.Length && CharUtil.IsAsciiAlnum(s[b + 1])) dots++;
                        b++;
                    }
                    while (b > at + 1 && (s[b - 1] == '.' || s[b - 1] == '-' || s[b - 1] == '_')) b--;
                    if (a < at && b > at + 1 && dots > 0 && CharUtil.IsAsciiAlpha(s[b - 1]) && (a == 0 || !CharUtil.IsAsciiAlnum(s[a - 1])))
                    {
                        emailStart = a;
                        emailLen = b - a;
                    }
                }
                if (best < 0 && at < 0) yield break;
                if (emailStart >= 0 && (best < 0 || emailStart < best) && !(best >= 0 && best < emailStart + emailLen))
                {
                    yield return (emailStart, emailLen, "mailto:" + s.Substring(emailStart, emailLen));
                    i = emailStart + emailLen;
                    continue;
                }
                if (best < 0 || (at >= 0 && at < best && emailStart < 0))
                {
                    if (best < 0 || at < best)
                    {
                        i = at + 1;
                        continue;
                    }
                }
                // must start at a word boundary
                if (best > 0 && (CharUtil.IsAsciiAlnum(s[best - 1]) || s[best - 1] == '/' || s[best - 1] == '@'))
                {
                    i = best + kind!.Length;
                    continue;
                }
                int end = best + kind!.Length;
                while (end < s.Length && !char.IsWhiteSpace(s[end]) && s[end] != '<' && s[end] != '>' && s[end] != '"' && s[end] != '\uFFFD')
                    end++;
                int len = MarkdownSyntax.TrimExtendedAutolink(s, best, end - best);
                if (len <= kind.Length)
                {
                    i = best + kind.Length;
                    continue;
                }
                string text = s.Substring(best, len);
                string href = kind == "www." ? "http://" + text : text;
                yield return (best, len, href);
                i = best + len;
            }
        }
    }
}

using System.Collections.Generic;

namespace Chuvadi.Markup.Markdown.Parsing
{
    /// <summary>
    /// Reads link reference definitions from the start of a paragraph's raw content
    /// (CommonMark "Link reference definitions").
    /// </summary>
    internal static class LinkReferenceReader
    {
        /// <summary>
        /// Reads as many definitions as possible from the first lines of <paramref name="lines"/>, adds the
        /// new ones to the document (the first definition of a label wins) and returns how many lines they used.
        /// </summary>
        public static int Read(string source, List<ContentLine> lines, MarkdownDocument document, DefinitionBudget budget, bool footnotes = false)
        {
            if (lines.Count == 0 || source[lines[0].Start] != '[') return 0;
            var content = Join(source, lines, out int[] textStarts);
            string text = content;
            int used = 0;
            int pos = 0;
            while (pos < text.Length && used < lines.Count)
            {
                // TRACE R-MD-0037
                if (lines[used].Indent > 3 || text[pos] != '[') break;
                int defEnd = Scan(text, pos, footnotes, out int labelEnd, out int destStart, out int destStop, out int ts, out int te);
                if (defEnd < 0) break;
                // the definition covers whole lines: find the line that holds defEnd
                int lastLine = LineOf(textStarts, used, defEnd);
                int nextLine = lastLine + 1;
                var firstLine = lines[used];
                var endLine = lines[lastLine];
                // TRACE R-MD-0042
                // TRACE R-MD-0269
                // the span runs to where the next line's content enters: its first non-space char, or for a lazy line
                // where the container markers stopped (D-232, N3)
                int spanEnd = nextLine < lines.Count ? lines[nextLine].RawStart : endLine.Next;
                var span = MarkdownEngine.ClampSpan(new SourceSpan(firstLine.Start, spanEnd - firstLine.Start), source.Length);
                if (!budget.CanAdd)
                {
                    // TRACE R-MD-0285
                    // past the budget a definition stays paragraph text, and so does everything after it: count each
                    // definition that would have been read (D-509, G16); no line is taken
                    while (true)
                    {
                        document.ReportWarning(MarkupWarningCode.LinkDefinitionLimitReached, span);
                        if (nextLine >= lines.Count || lines[nextLine].Indent > 3) break;
                        pos = textStarts[nextLine];
                        if (text[pos] != '[') break;
                        int nextEnd = Scan(text, pos, footnotes, out _, out _, out _, out _, out _);
                        if (nextEnd < 0) break;
                        int from = nextLine;
                        lastLine = LineOf(textStarts, from, nextEnd);
                        nextLine = lastLine + 1;
                        spanEnd = nextLine < lines.Count ? lines[nextLine].RawStart : lines[lastLine].Next;
                        span = MarkdownEngine.ClampSpan(new SourceSpan(lines[from].Start, spanEnd - lines[from].Start), source.Length);
                    }
                    break;
                }

                // TRACE R-MD-0108
                string label = text.Substring(pos + 1, labelEnd - 1 - (pos + 1));
                string destination = CharacterReferences.Resolve(text, destStart, destStop);
                string? title = ts >= 0 ? CharacterReferences.Resolve(text, ts, te) : null;
                string key = LinkReferenceDefinition.NormalizeLabel(label);
                // TRACE R-MD-0043
                if (!document.MutableDefinitions.ContainsKey(key))
                {
                    document.MutableDefinitions[key] = new LinkReferenceDefinition(CharacterReferences.Safe(label), destination, title) { Span = span };
                    budget.Added();
                }
                // TRACE R-MD-0285
                // a later definition of a defined label is not used (D-509, G8)
                else document.ReportWarning(MarkupWarningCode.DuplicateLinkDefinition, span);
                used = nextLine;
                pos = nextLine < textStarts.Length ? textStarts[nextLine] : text.Length;
            }
            return used;
        }

        /// <summary>
        /// The syntax of one definition at <paramref name="pos"/> (a "["): the index where it ends (its last line's
        /// end), or -1 when there is none. The title range is (-1, -1) when there is no title.
        /// </summary>
        private static int Scan(string text, int pos, bool footnotes, out int labelEnd, out int destStart, out int destStop, out int ts, out int te)
        {
            destStart = destStop = -1;
            ts = te = -1;
            labelEnd = LinkSyntax.Label(text, pos, text.Length);
            // TRACE R-MD-0038
            if (labelEnd < 0 || labelEnd >= text.Length || text[labelEnd] != ':') return -1;
            // TRACE R-MD-0287
            // with footnotes on, a "[^label]:" line is a footnote definition, never a link reference definition: where
            // it could not start one (a limit, a blank label "[^]:") it stays text (D-509, MK-04)
            if (footnotes && pos + 1 < labelEnd && text[pos + 1] == '^') return -1;
            int k = SkipSpaceAndOneLineEnding(text, labelEnd + 1);
            int destEnd = LinkSyntax.Destination(text, k, text.Length, out destStart, out destStop);
            if (destEnd < 0) return -1;
            // TRACE R-MD-0039
            if (text[k] != '<' && destStop == destStart) return -1;
            // TRACE R-MD-0040
            int t = SkipSpaceAndOneLineEnding(text, destEnd);
            if (t > destEnd && t < text.Length)
            {
                int titleEnd = LinkSyntax.Title(text, t, text.Length, out int s1, out int e1);
                if (titleEnd > 0)
                {
                    int after = SkipSpacesAndTabs(text, titleEnd);
                    if (after >= text.Length || text[after] == '\n')
                    {
                        ts = s1;
                        te = e1;
                        return after;
                    }
                }
            }
            // TRACE R-MD-0041
            int end = SkipSpacesAndTabs(text, destEnd);
            if (end < text.Length && text[end] != '\n') return -1;
            return end;
        }

        // TRACE R-MD-0045
        private static int LineOf(int[] textStarts, int from, int index)
        {
            int line = from;
            while (line + 1 < textStarts.Length && textStarts[line + 1] <= index) line++;
            return line;
        }

        private static string Join(string source, List<ContentLine> lines, out int[] textStarts)
        {
            var sb = new System.Text.StringBuilder();
            textStarts = new int[lines.Count];
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                textStarts[i] = sb.Length;
                sb.Append(source, lines[i].Start, lines[i].End - lines[i].Start);
            }
            return sb.ToString();
        }

        private static int SkipSpacesAndTabs(string s, int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t')) i++;
            return i;
        }

        private static int SkipSpaceAndOneLineEnding(string s, int i)
        {
            i = SkipSpacesAndTabs(s, i);
            if (i < s.Length && s[i] == '\n') i = SkipSpacesAndTabs(s, i + 1);
            return i;
        }
    }

    // TRACE R-MD-0044
    /// <summary>Counts kept link reference definitions against <see cref="MarkupLimits.MaxLinkReferenceDefinitions"/>.</summary>
    internal sealed class DefinitionBudget
    {
        private readonly int _max;
        private int _count;

        public DefinitionBudget(int max) => _max = max;

        public bool CanAdd => _count < _max;

        public void Added() => _count++;
    }
}

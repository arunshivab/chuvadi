using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Chuvadi.Markup.Internal;
using Chuvadi.Markup.Markdown.Parsing;

namespace Chuvadi.Markup.Markdown
{
    /// <summary>
    /// Parses Markdown (CommonMark 0.31.2, plus the GFM table, task list, strikethrough and extended
    /// autolink extensions when enabled) into a <see cref="MarkdownDocument"/>.
    /// </summary>
    /// <remarks>
    /// Safe for untrusted input: the parser is linear apart from bounded rescans, honours the
    /// <see cref="CancellationToken"/>, and enforces <see cref="MarkupLimits"/>
    /// (<see cref="MarkupLimitExceededException"/> for input length and node count; graceful degradation
    /// for nesting depth, table size and link definition count).
    /// </remarks>
    public static class MarkdownParser
    {
        /// <summary>
        /// Parses Markdown text. One leading U+FEFF (a byte order mark left by a decoder) is not content: it is not
        /// parsed, <see cref="MarkdownDocument.Source"/> is still exactly <paramref name="markdown"/>, and spans index into
        /// it (so the first block starts at offset 1). A second U+FEFF, or one later in the text, is content.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="markdown"/> is null.</exception>
        /// <exception cref="MarkupLimitExceededException">A hard limit was exceeded.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public static MarkdownDocument Parse(string markdown, MarkdownOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(markdown);
            options ??= new MarkdownOptions();
            var limits = options.Limits ?? throw new ArgumentException("Options.Limits must not be null.", nameof(options));
            limits.Validate();
            Guard.InputLength(markdown.Length, limits);
            cancellationToken.ThrowIfCancellationRequested();

            var doc = new MarkdownDocument { Source = markdown };
            // D-429 (T4a): one leading U+FEFF is a byte order mark, an encoding signature and not content.
            int start = markdown.Length > 0 && markdown[0] == '\uFEFF' ? 1 : 0;
            // D-509 (G14): optional front matter, kept byte for byte and not parsed.
            if (options.FrontMatter && TryReadFrontMatter(markdown, start, out string? frontMatter, out int bodyStart))
            {
                doc.FrontMatter = frontMatter;
                start = bodyStart;
            }
            if (start == 0)
            {
                MarkdownEngine.Parse(markdown, options, doc, cancellationToken);
            }
            else
            {
                // The text after the signature (and front matter) is parsed; Source stays exactly the caller's string,
                // so every span, and every warning span, is moved to index into it.
                MarkdownEngine.Parse(markdown.Substring(start), options, doc, cancellationToken);
                ShiftSpans(doc, start, cancellationToken);
            }
            doc.Span = new SourceSpan(0, markdown.Length);
            if (!options.Footnotes) ReportFootnoteLikeDefinitions(doc);
            return doc;
        }

        /// <summary>
        /// Front matter: the text at <paramref name="start"/> begins with a line that is <c>---</c> (spaces and tabs may
        /// follow), and a later line is <c>---</c> or <c>...</c> (spaces and tabs may follow). The front matter is the text
        /// between those two lines, line endings included; the body starts after the closing line's line ending.
        /// Without a closing line there is no front matter.
        /// </summary>
        internal static bool TryReadFrontMatter(string text, int start, out string? frontMatter, out int bodyStart)
        {
            frontMatter = null;
            bodyStart = start;
            int contentStart = DelimiterLineEnd(text, start, "---");
            if (contentStart < 0 || contentStart == text.Length && !EndsWithLineBreak(text, contentStart)) return false;
            int line = contentStart;
            while (line < text.Length)
            {
                int after = DelimiterLineEnd(text, line, "---");
                if (after < 0) after = DelimiterLineEnd(text, line, "...");
                if (after >= 0)
                {
                    frontMatter = text.Substring(contentStart, line - contentStart);
                    bodyStart = after;
                    return true;
                }
                line = NextLine(text, line);
            }
            return false;
        }

        private static bool EndsWithLineBreak(string text, int index) => index > 0 && (text[index - 1] == '\n' || text[index - 1] == '\r');

        /// <summary>When the line at <paramref name="i"/> is exactly <paramref name="marker"/> plus optional spaces and tabs, the index after its line ending (or the text's end); otherwise -1.</summary>
        private static int DelimiterLineEnd(string text, int i, string marker)
        {
            if (string.CompareOrdinal(text, i, marker, 0, marker.Length) != 0 || i + marker.Length > text.Length) return -1;
            int j = i + marker.Length;
            while (j < text.Length && (text[j] == ' ' || text[j] == '\t')) j++;
            if (j == text.Length) return j;
            if (text[j] == '\n') return j + 1;
            if (text[j] == '\r') return j + 1 < text.Length && text[j + 1] == '\n' ? j + 2 : j + 1;
            return -1;
        }

        private static int NextLine(string text, int i)
        {
            while (i < text.Length && text[i] != '\n' && text[i] != '\r') i++;
            if (i < text.Length && text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') return i + 2;
            return i < text.Length ? i + 1 : i;
        }

        /// <summary>D-509 (MK-04): with footnotes off, a <c>[^label]:</c> line became a link reference definition, whose text is never shown.</summary>
        private static void ReportFootnoteLikeDefinitions(MarkdownDocument doc)
        {
            foreach (var kv in doc.LinkDefinitions)
                if (kv.Value.Label.Length > 0 && kv.Value.Label[0] == '^')
                    doc.ReportWarning(MarkupWarningCode.FootnoteNotSupported, kv.Value.Span);
        }

        private static void ShiftSpans(MarkdownDocument doc, int offset, CancellationToken cancellationToken)
        {
            var poll = new CancellationPoll(cancellationToken);
            foreach (var node in doc.Descendants())
            {
                poll.Tick();
                var span = node.Span;
                node.Span = new SourceSpan(span.Start + offset, span.Length);
            }
            doc.WarningCollector?.Shift(offset);
            var defs = doc.MutableDefinitions;
            if (defs.Count == 0) return;
            foreach (var key in new List<string>(defs.Keys))
            {
                poll.Tick();
                var d = defs[key];
                defs[key] = new LinkReferenceDefinition(d.Label, d.Destination, d.Title) { Span = new SourceSpan(d.Span.Start + offset, d.Span.Length) };
            }
        }

        /// <summary>Reads all text from a reader (up to <see cref="MarkupLimits.MaxInputChars"/>) and parses it.</summary>
        public static MarkdownDocument Parse(TextReader reader, MarkdownOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(reader);
            options ??= new MarkdownOptions();
            string text = TextInput.ReadAll(reader, options.Limits.MaxInputChars, cancellationToken);
            return Parse(text, options, cancellationToken);
        }
    }
}

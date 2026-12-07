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
            if (markdown.Length > 0 && markdown[0] == '\uFEFF')
            {
                // D-429 (T4a): one leading U+FEFF is a byte order mark, an encoding signature and not content. The text
                // after it is parsed; Source stays exactly the caller's string, so every span is moved by one to index
                // into it.
                MarkdownEngine.Parse(markdown.Substring(1), options, doc, cancellationToken);
                ShiftSpans(doc, cancellationToken);
            }
            else
            {
                MarkdownEngine.Parse(markdown, options, doc, cancellationToken);
            }
            doc.Span = new SourceSpan(0, markdown.Length);
            return doc;
        }

        private static void ShiftSpans(MarkdownDocument doc, CancellationToken cancellationToken)
        {
            var poll = new CancellationPoll(cancellationToken);
            foreach (var node in doc.Descendants())
            {
                poll.Tick();
                var span = node.Span;
                node.Span = new SourceSpan(span.Start + 1, span.Length);
            }
            var defs = doc.MutableDefinitions;
            if (defs.Count == 0) return;
            foreach (var key in new List<string>(defs.Keys))
            {
                poll.Tick();
                var d = defs[key];
                defs[key] = new LinkReferenceDefinition(d.Label, d.Destination, d.Title) { Span = new SourceSpan(d.Span.Start + 1, d.Span.Length) };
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

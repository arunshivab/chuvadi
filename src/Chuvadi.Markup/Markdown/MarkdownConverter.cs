using System.Collections.Generic;
using System.Threading;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Markdown
{
    /// <summary>One-call conveniences over <see cref="MarkdownParser"/>, <see cref="MarkdownHtmlRenderer"/> and <see cref="HtmlSanitizer"/>.</summary>
    public static class MarkdownConverter
    {
        /// <summary>
        /// Parses Markdown and renders it to HTML, as the CommonMark and GFM specifications describe. With the default
        /// options raw HTML is escaped and <c>javascript:</c>-style link targets are removed, but <c>http(s)</c> links stay
        /// live and remote images keep their <c>src</c>: the output is for content you trust. To show Markdown from
        /// anyone else (mail, comments, files), use <see cref="ToSafeHtml"/>.
        /// </summary>
        public static string ToHtml(string markdown, MarkdownOptions? parseOptions = null, MarkdownHtmlOptions? htmlOptions = null, CancellationToken cancellationToken = default)
        {
            var doc = MarkdownParser.Parse(markdown, parseOptions, cancellationToken);
            return MarkdownHtmlRenderer.Render(doc, htmlOptions, cancellationToken);
        }

        /// <summary>
        /// Parses Markdown and renders it to HTML as <see cref="ToHtml"/> does (the same text), and says what the HTML does
        /// not carry exactly: the parser's warnings (<see cref="MarkdownDocument.Warnings"/>) and the renderer's
        /// (<see cref="MarkdownHtmlRenderer.RenderDetailed(MarkdownNode, MarkdownHtmlOptions?, CancellationToken)"/>), one
        /// entry per code (D-509).
        /// </summary>
        public static MarkupTextResult ToHtmlDetailed(string markdown, MarkdownOptions? parseOptions = null, MarkdownHtmlOptions? htmlOptions = null, CancellationToken cancellationToken = default)
        {
            var doc = MarkdownParser.Parse(markdown, parseOptions, cancellationToken);
            var r = MarkdownHtmlRenderer.RenderDetailed(doc, htmlOptions, cancellationToken);
            return new MarkupTextResult(r.Text, Merge(doc.Warnings, r.Warnings));
        }

        /// <summary>Folds two warning lists into one, one entry per code (the first place, the counts added).</summary>
        internal static IReadOnlyList<MarkupWarning> Merge(IReadOnlyList<MarkupWarning> first, IReadOnlyList<MarkupWarning> second)
        {
            if (second.Count == 0) return first;
            if (first.Count == 0) return second;
            var c = new MarkupWarningCollector();
            foreach (var w in first) c.Report(w.Code, w.Span, w.Count);
            foreach (var w in second) c.Report(w.Code, w.Span, w.Count);
            return c.ToList();
        }

        /// <summary>
        /// Converts untrusted Markdown to HTML that is safe to show: it parses (default <see cref="MarkdownOptions"/>, with
        /// <see cref="MarkupLimits.Strict"/> limits), renders (default: raw HTML stripped, <see cref="RawHtmlMode.Strip"/>)
        /// and then runs <see cref="HtmlSanitizer.Sanitize(string, SanitizerPolicy?, CancellationToken)"/> with
        /// <paramref name="policy"/>. With the default <see cref="SanitizerPolicy"/> links are inert and remote and
        /// <c>cid:</c> images are removed and listed in <see cref="SanitizeResult.BlockedResources"/>, so nothing is
        /// fetched when the HTML is shown. The sanitizer always runs, whatever the options say.
        /// </summary>
        /// <param name="markdown">The Markdown text.</param>
        /// <param name="policy">The sanitizer policy; null is <c>new SanitizerPolicy()</c>, the strictest.</param>
        /// <param name="parseOptions">Parser options; null is <c>new MarkdownOptions()</c> (GFM, Strict limits).</param>
        /// <param name="htmlOptions">Renderer options; null is <c>new MarkdownHtmlOptions { RawHtml = RawHtmlMode.Strip }</c>.
        /// Set <see cref="RawHtmlMode.Passthrough"/> to keep the raw HTML the policy allows.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The sanitizer's result: <see cref="SanitizeResult.Html"/>, plus what was changed and blocked, and in
        /// <see cref="SanitizeResult.ConversionWarnings"/> what the Markdown stage did not carry exactly.</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="markdown"/> is null.</exception>
        /// <exception cref="MarkupLimitExceededException">A hard limit was exceeded.</exception>
        /// <exception cref="System.OperationCanceledException">The token was cancelled.</exception>
        public static SanitizeResult ToSafeHtml(string markdown, SanitizerPolicy? policy = null, MarkdownOptions? parseOptions = null, MarkdownHtmlOptions? htmlOptions = null, CancellationToken cancellationToken = default)
        {
            var doc = MarkdownParser.Parse(markdown, parseOptions, cancellationToken);
            var rendered = MarkdownHtmlRenderer.RenderDetailed(doc, htmlOptions ?? new MarkdownHtmlOptions { RawHtml = RawHtmlMode.Strip }, cancellationToken);
            var result = HtmlSanitizer.Sanitize(rendered.Text, policy, cancellationToken);
            // D-509: the Markdown stage's warnings travel with the result; the sanitizer's removals stay in Actions
            result.ConversionWarnings = Merge(doc.Warnings, rendered.Warnings);
            return result;
        }
    }
}

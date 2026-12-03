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
        /// <returns>The sanitizer's result: <see cref="SanitizeResult.Html"/>, plus what was changed and blocked.</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="markdown"/> is null.</exception>
        /// <exception cref="MarkupLimitExceededException">A hard limit was exceeded.</exception>
        /// <exception cref="System.OperationCanceledException">The token was cancelled.</exception>
        public static SanitizeResult ToSafeHtml(string markdown, SanitizerPolicy? policy = null, MarkdownOptions? parseOptions = null, MarkdownHtmlOptions? htmlOptions = null, CancellationToken cancellationToken = default)
        {
            var doc = MarkdownParser.Parse(markdown, parseOptions, cancellationToken);
            string html = MarkdownHtmlRenderer.Render(doc, htmlOptions ?? new MarkdownHtmlOptions { RawHtml = RawHtmlMode.Strip }, cancellationToken);
            return HtmlSanitizer.Sanitize(html, policy, cancellationToken);
        }
    }
}

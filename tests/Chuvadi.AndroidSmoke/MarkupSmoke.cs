using System.Linq;
using Chuvadi.Markup;
using Chuvadi.Markup.Html;
using Chuvadi.Markup.Markdown;
using Chuvadi.Markup.Sanitization;
using Chuvadi.Markup.Text;

namespace Chuvadi.AndroidSmoke;

/// <summary>
/// Uses Chuvadi.Markup so that compiling this assembly proves the Android target can reference it (D-429 T8). Like the
/// rest of this project, nothing runs. Written by the Markup chat; the Integrator adds the project reference.
/// </summary>
public static class MarkupSmoke
{
    /// <summary>Markdown to safe HTML, HTML sanitizing, plain-text reading and HTML parsing from bytes.</summary>
    public static int Build(byte[] textFile, byte[] htmlBytes, string markdown)
    {
        SanitizeResult md = MarkdownConverter.ToSafeHtml(markdown);
        SanitizeResult html = HtmlSanitizer.Sanitize(htmlBytes, new SanitizerPolicy(), null, default);
        PlainTextDocument txt = PlainText.Read(textFile, new PlainTextReadOptions { Limits = MarkupLimits.Strict() });
        string txtHtml = PlainText.ToHtml(txt.Text);
        HtmlDocument dom = HtmlParser.Parse(htmlBytes);
        MarkdownDocument doc = MarkdownParser.Parse(markdown);
        return md.Html.Length + html.BlockedResources.Count + txtHtml.Length + txt.ReplacementCount
            + dom.Descendants().Count() + doc.Descendants().Count() + (int)txt.EncodingSource;
    }
}

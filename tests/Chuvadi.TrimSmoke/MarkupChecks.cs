using System;
using System.Linq;
using System.Text;
using Chuvadi.Markup;
using Chuvadi.Markup.Css;
using Chuvadi.Markup.Html;
using Chuvadi.Markup.Markdown;
using Chuvadi.Markup.Sanitization;
using Chuvadi.Markup.Text;

/// <summary>
/// Chuvadi.Markup in the trim, NativeAOT and ReadyToRun publishes (D-217 "a CI job for it comes later", D-429 T8).
/// Every check compares exact output, so a trimmed-away table (entities, case folding, code pages) shows up as a
/// wrong result, not only as a crash. Written by the Markup chat; the Integrator wires it into Program.cs.
/// </summary>
internal static class MarkupChecks
{
    internal static string Run()
    {
        int n = 0;

        // Markdown -> HTML, GFM: table, task list, strikethrough, extended autolink, entities, emphasis.
        Same(MarkdownConverter.ToHtml("# T &amp; &copy;\n\n| a | b |\n|---|:-:|\n| ~~x~~ | **y** |\n\n- [x] done\n\nwww.example.com"),
            "<h1>T &amp; ©</h1>\n<table>\n<thead>\n<tr>\n<th>a</th>\n<th align=\"center\">b</th>\n</tr>\n</thead>\n<tbody>\n<tr>\n<td><del>x</del></td>\n<td align=\"center\"><strong>y</strong></td>\n</tr>\n</tbody>\n</table>\n<ul>\n<li><input type=\"checkbox\" checked=\"\" disabled=\"\" /> done</li>\n</ul>\n<p><a href=\"http://www.example.com\">www.example.com</a></p>\n",
            "markdown gfm"); n++;

        // Unicode case folding for link labels (the generated case-folding table must survive trimming).
        Same(MarkdownConverter.ToHtml("[ẞ]\n\n[SS]: /u"), "<p><a href=\"/u\">ẞ</a></p>\n", "case folding"); n++;

        // The AST, spans, the writer, a leading BOM.
        var doc = MarkdownParser.Parse("\uFEFF## Hi *there*\n");
        var h = doc.Descendants().OfType<Heading>().Single();
        Require(h.Level == 2 && h.Span.Start == 1 && doc.Source[0] == '\uFEFF' && doc.Source.Length == 15, "AST and BOM spans");
        Same(MarkdownWriter.Write(doc).TrimEnd('\n'), "## Hi *there*", "writer"); n++;

        // The one safe path for untrusted Markdown.
        var safe = MarkdownConverter.ToSafeHtml("![p](http://t.example/p.png) [l](https://x.example) <script>x</script>");
        Require(!safe.Html.Contains("src=", StringComparison.Ordinal) && !safe.Html.Contains("<script", StringComparison.Ordinal), "ToSafeHtml output");
        Require(safe.BlockedResources.Any(b => b.Url == "http://t.example/p.png"), "ToSafeHtml blocked image");
        Require(safe.Html.Contains("data-chuvadi-href=\"https://x.example\"", StringComparison.Ordinal), "ToSafeHtml inert link"); n++;

        // HTML parser from bytes: BOM, meta prescan with a code page from the BCL provider, windows-1252 fallback.
        var sjis = HtmlParser.Parse(Concat(Encoding.ASCII.GetBytes("<meta charset=shift_jis><p>"), new byte[] { 0x82, 0xA0 }));
        Require(sjis.Encoding!.CodePage == 932 && sjis.EncodingSource == HtmlEncodingSource.MetaPrescan, "shift_jis prescan");
        Same(sjis.Body!.TextContent, "あ", "shift_jis text");
        var w1252 = HtmlParser.Parse(Concat(Encoding.ASCII.GetBytes("<p>"), new byte[] { 0x80, 0xE9 }));
        Require(w1252.Encoding!.CodePage == 1252 && w1252.EncodingSource == HtmlEncodingSource.Fallback, "1252 fallback");
        Same(w1252.Body!.TextContent, "€é", "1252 text");
        Require(HtmlEncoding.GetEncoding("koi8-r")!.CodePage == 20866 && HtmlEncoding.GetEncoding("nonsense") is null, "labels"); n++;

        // HTML5 tree construction: adoption agency, foster parenting, named character references.
        Same(HtmlSerializer.Serialize(HtmlParser.Parse("<b>1<p>2</b>3</p><table><tr><td>x</td></tr>y</table>&hearts;&notin;").Body!),
            "<body><b>1</b><p><b>2</b>3</p>y<table><tbody><tr><td>x</td></tr></tbody></table>♥∉</body>", "tree builder"); n++;

        // Deep nesting stays linear and degrades (T4d).
        var deep = HtmlParser.Parse(string.Concat(Enumerable.Repeat("<blockquote>", 50_000)) + "x", new HtmlParserOptions { Limits = new MarkupLimits() });
        Require(deep.Body!.TextContent == "x", "deep nesting"); n++;

        // Sanitizer: scripts, events, javascript: URLs, CSS, remote images, ids.
        var s = HtmlSanitizer.Sanitize("<p id=a onclick=x() style=\"color:red;position:fixed;background:url(http://t/x)\">t<script>x</script><a href=\"javascript:alert(1)\">j</a><img src=\"http://t/p.png\"></p>");
        Require(s.IsStable, "sanitizer stable");
        Require(!s.Html.Contains("onclick", StringComparison.Ordinal) && !s.Html.Contains("script", StringComparison.Ordinal) && !s.Html.Contains("javascript", StringComparison.Ordinal), "sanitizer active content");
        Require(s.Html.Contains("user-content-a", StringComparison.Ordinal) && s.Html.Contains("color: red", StringComparison.Ordinal) && s.Html.Contains("background: none", StringComparison.Ordinal) && !s.Html.Contains("fixed", StringComparison.Ordinal), "sanitizer attributes and CSS");
        Require(s.BlockedResources.Count == 2, "sanitizer blocked resources"); n++;

        // CSS syntax.
        var sheet = CssParser.ParseStyleSheet("a{color:red}@media print{b{x:1}}");
        Require(sheet.Rules.Count == 2, "css rules"); n++;

        // Plain text: the reader (UTF-16 BOM, windows-1252, bad UTF-8) and safe HTML.
        var t16 = PlainText.Read(new byte[] { 0xFF, 0xFE, 0x41, 0x00, 0x0A, 0x00 });
        Require(t16.Text == "A\n" && t16.EncodingSource == TextEncodingSource.ByteOrderMark && t16.LineCount == 1, "plain text UTF-16");
        var t1252 = PlainText.Read(new byte[] { 0x93, 0x61, 0x94 });
        Require(t1252.Text == "“a”" && t1252.EncodingSource == TextEncodingSource.Fallback, "plain text 1252");
        var bad = PlainText.Read(new byte[] { 0xEF, 0xBB, 0xBF, 0xC3, 0x28 });
        Require(bad.ReplacementCount == 1 && bad.Text == "�(", "plain text replacement");
        string txtHtml = PlainText.ToHtml("a <b> https://x.example");
        Require(txtHtml.Contains("a &lt;b&gt; ", StringComparison.Ordinal) && txtHtml.Contains("data-chuvadi-href=\"https://x.example\"", StringComparison.Ordinal) && !txtHtml.Contains("<b>", StringComparison.Ordinal), "plain text html: " + txtHtml); n++;

        // Limits are Strict by default and throw the documented exception.
        try
        {
            MarkdownParser.Parse(new string('a', 8 * 1024 * 1024 + 1));
            throw new InvalidOperationException("strict default limit");
        }
        catch (MarkupLimitExceededException e) when (e.LimitName == nameof(MarkupLimits.MaxInputChars)) { }
        n++;

        return "markup " + n + " checks";
    }

    private static byte[] Concat(byte[] a, byte[] b)
    {
        var r = new byte[a.Length + b.Length];
        a.CopyTo(r, 0);
        b.CopyTo(r, a.Length);
        return r;
    }

    private static void Same(string actual, string expected, string what)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw new InvalidOperationException(what + ": expected <" + expected + "> but got <" + actual + ">");
    }

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }
}

using System.Text;

namespace Chuvadi.Layout.Tests;

/// <summary>
/// D-436, Audit B L-05: <see cref="DocumentLayout.Sniff"/> recognises HTML by the WHATWG MIME Sniffing signatures
/// (section 7.1), after leading white space and an optional UTF-8 byte-order mark, each followed by a space or '>'.
/// The engine then gives its "use Chuvadi.Layout.Markup" error instead of drawing the tags as text.
/// </summary>
public class HtmlSniffTests
{
    [Theory]
    [InlineData("<!DOCTYPE html><html><body>x</body></html>")]
    [InlineData("<!doctype HTML>")]
    [InlineData("<html>")]
    [InlineData("<HTML lang=\"ta\">")]
    [InlineData("<head><title>t</title></head>")]
    [InlineData("<script>")]
    [InlineData("<iframe src=x>")]
    [InlineData("<h1>Title</h1>")]
    [InlineData("<div class=a>")]
    [InlineData("<font face=Arial>")]
    [InlineData("<table>")]
    [InlineData("<a href=\"x\">link</a>")]
    [InlineData("<style>")]
    [InlineData("<title>")]
    [InlineData("<b>bold</b>")]
    [InlineData("<body>")]
    [InlineData("<br>")]
    [InlineData("<p>para</p>")]
    [InlineData("<!-- comment -->")]
    [InlineData("   \r\n\t<p>after white space")]
    [InlineData("﻿<html>")]
    public void Html_is_recognised(string text)
    {
        Assert.Equal(LayoutSourceFormat.Html, DocumentLayout.Sniff(Encoding.UTF8.GetBytes(text)));
    }

    [Theory]
    [InlineData("plain text")]
    [InlineData("<abc>")]
    [InlineData("<pre>code</pre>")]       // not a WHATWG signature
    [InlineData("<html")]                 // no terminating byte
    [InlineData("<p")]
    [InlineData("<!--x-->")]               // the comment signature needs a space or '>' after "<!--"
    [InlineData("x <p>later</p>")]
    [InlineData("# Markdown heading")]
    [InlineData("<?xml version=\"1.0\"?>")]
    [InlineData("")]
    public void Other_text_is_not_html(string text)
    {
        Assert.Equal(LayoutSourceFormat.Text, DocumentLayout.Sniff(Encoding.UTF8.GetBytes(text)));
    }

    [Fact]
    public void A_UTF_16_html_file_is_not_recognised()
    {
        // Stated limitation: the signatures are matched on bytes as ASCII, as the standard does.
        Assert.Equal(LayoutSourceFormat.Text, DocumentLayout.Sniff(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("<html>")).ToArray()));
    }

    [Fact]
    public void The_engine_refuses_html_with_the_markup_message()
    {
        byte[] html = Encoding.UTF8.GetBytes("<!DOCTYPE html><p>Hello</p>");
        LayoutFormatException ex = Assert.Throws<LayoutFormatException>(() => DocumentLayout.Open(new MemoryStream(html)));
        Assert.Contains("Chuvadi.Layout.Markup", ex.Message);
    }

    [Fact]
    public void The_engine_still_lays_out_text_that_merely_contains_tags()
    {
        using LaidOutDocument d = DocumentLayout.Open(new MemoryStream(Encoding.UTF8.GetBytes("Use <p> for paragraphs.")));
        Assert.Equal(LayoutSourceFormat.Text, d.Source.Format);
    }
}

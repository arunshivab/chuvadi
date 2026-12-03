using System.Text;
using Chuvadi.Docs.Model;
using Chuvadi.Layout.Documents;
using Chuvadi.Layout.Engine;
using Chuvadi.Layout.Import;
using Chuvadi.Layout.Markup;
using Chuvadi.Layout.Tests;

namespace Chuvadi.Layout.Documents.Tests;

/// <summary>
/// D-436 (Audit B L-05, and the 0.3.2 detector list's A5): AutoDetectLayout lays out HTML (recognised by its bytes or
/// named .html/.htm) and Markdown (named .md/.markdown) through Chuvadi.Layout.Markup, and <see cref="AutoDetectOptions"/>
/// carries the file name and the text, HTML and Markdown options.
/// </summary>
public class AutoDetectRoutingTests
{
    private static LayoutOptions Options() => Flow.Options();

    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void Html_is_recognised_and_laid_out_sanitized_not_as_tags()
    {
        byte[] html = Utf8("<!DOCTYPE html><html><body><h1>Report</h1><p>Hello <b>world</b></p><script>alert(1)</script></body></html>");
        foreach (LaidOutDocument d in new[]
        {
            AutoDetectLayout.Open(html, LayoutSourceFormat.Auto, Options()),
            AutoDetectLayout.Open(new MemoryStream(html), (AutoDetectOptions?)null, Options()),
        })
        {
            using (d)
            {
                Assert.Equal(LayoutSourceFormat.Html, d.Source.Format);
                string text = d.GetPage(0).GetText();
                Assert.Contains("Report", text);
                Assert.Contains("Hello world", text);
                Assert.DoesNotContain("<p>", text);
                Assert.DoesNotContain("alert", text);
            }
        }
    }

    [Fact]
    public void Markdown_is_laid_out_when_the_file_name_says_so()
    {
        byte[] md = Utf8("# Title\n\nSome *emphasis* and a list:\n\n- one\n- two\n");
        using LaidOutDocument named = AutoDetectLayout.Open(md, new AutoDetectOptions { FileName = "notes/README.md" }, Options());
        Assert.Equal(LayoutSourceFormat.Markdown, named.Source.Format);
        Assert.DoesNotContain("# Title", named.GetPage(0).GetText());
        using LaidOutDocument markdown = AutoDetectLayout.Open(md, new AutoDetectOptions { FileName = "X.MARKDOWN" }, Options());
        Assert.Equal(LayoutSourceFormat.Markdown, markdown.Source.Format);
        // Without a name Markdown cannot be told from text.
        using LaidOutDocument unnamed = AutoDetectLayout.Open(md, new AutoDetectOptions(), Options());
        Assert.Equal(LayoutSourceFormat.Text, unnamed.Source.Format);
        Assert.Contains("# Title", unnamed.GetPage(0).GetText());
    }

    [Fact]
    public void A_text_file_name_keeps_text_that_starts_like_html()
    {
        byte[] bytes = Utf8("<p> is the paragraph tag.");
        using LaidOutDocument sniffed = AutoDetectLayout.Open(bytes, (AutoDetectOptions?)null, Options());
        Assert.Equal(LayoutSourceFormat.Html, sniffed.Source.Format);
        using LaidOutDocument named = AutoDetectLayout.Open(bytes, new AutoDetectOptions { FileName = "tags.txt" }, Options());
        Assert.Equal(LayoutSourceFormat.Text, named.Source.Format);
        Assert.Contains("<p> is the paragraph tag.", named.GetPage(0).GetText());
    }

    [Fact]
    public void An_html_file_name_lays_out_html_without_a_signature()
    {
        using LaidOutDocument d = AutoDetectLayout.Open(Utf8("Just <em>text</em> here"), new AutoDetectOptions { FileName = "mail.htm" }, Options());
        Assert.Equal(LayoutSourceFormat.Html, d.Source.Format);
        Assert.Contains("Just text here", d.GetPage(0).GetText());
    }

    [Fact]
    public void Package_bytes_win_over_the_file_name()
    {
        Document doc = new Document();
        doc.AddParagraph("A real document");
        using MemoryStream ms = new MemoryStream();
        doc.SaveTo(ms);
        using LaidOutDocument d = AutoDetectLayout.Open(ms.ToArray(), new AutoDetectOptions { FileName = "looks-like.md" }, Options());
        Assert.Equal(LayoutSourceFormat.Docx, d.Source.Format);
    }

    [Fact]
    public void The_text_options_reach_plain_text()
    {
        byte[] cyrillic = { 0xCF, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2 }; // "Привет" in windows-1251, no BOM
        AutoDetectOptions detect = new AutoDetectOptions { Text = new TextImportOptions { Encoding = TextImporter.GetEncoding("windows-1251") } };
        using LaidOutDocument d = AutoDetectLayout.Open(cyrillic, detect, Options());
        Assert.Equal(LayoutSourceFormat.Text, d.Source.Format);
        Assert.Contains("Привет", d.GetPage(0).GetText());
        Assert.DoesNotContain(d.Warnings, w => w.Code == LayoutWarningCodes.TextDecodedWithFallback);

        using LaidOutDocument fallback = AutoDetectLayout.Open(cyrillic, (AutoDetectOptions?)null, Options());
        Assert.Contains(fallback.Warnings, w => w.Code == LayoutWarningCodes.TextDecodedWithFallback);
    }

    [Fact]
    public void The_text_encoding_also_reaches_html_and_markdown()
    {
        Encoding cp1251 = TextImporter.GetEncoding("windows-1251")!;
        byte[] html = cp1251.GetBytes("<p>Привет</p>");
        AutoDetectOptions detect = new AutoDetectOptions { Text = new TextImportOptions { Encoding = cp1251 } };
        using LaidOutDocument h = AutoDetectLayout.Open(html, detect, Options());
        Assert.Contains("Привет", h.GetPage(0).GetText());

        byte[] md = cp1251.GetBytes("# Привет");
        detect.FileName = "a.md";
        using LaidOutDocument m = AutoDetectLayout.Open(md, detect, Options());
        Assert.Contains("Привет", m.GetPage(0).GetText());

        // The HTML options' own encoding wins over the text one.
        AutoDetectOptions both = new AutoDetectOptions { Text = new TextImportOptions { Encoding = Encoding.Latin1 }, Html = new HtmlImportOptions { Encoding = cp1251 } };
        using LaidOutDocument w = AutoDetectLayout.Open(html, both, Options());
        Assert.Contains("Привет", w.GetPage(0).GetText());
    }

    [Fact]
    public void The_old_overloads_are_unchanged_for_docx_and_text()
    {
        using LaidOutDocument t = AutoDetectLayout.Open(Utf8("plain"), LayoutSourceFormat.Auto, Options());
        Assert.Equal(LayoutSourceFormat.Text, t.Source.Format);
        using LaidOutDocument t2 = AutoDetectLayout.Open(new MemoryStream(Utf8("plain")));
        Assert.Equal(LayoutSourceFormat.Text, t2.Source.Format);
    }
}

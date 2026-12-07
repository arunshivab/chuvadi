using System.Text;
using Chuvadi.Layout;
using Chuvadi.Layout.Documents;
using Chuvadi.Layout.Drawing;
using Chuvadi.Layout.Import;

namespace Chuvadi.AndroidSmoke;

/// <summary>
/// Uses Chuvadi.Layout and Chuvadi.Layout.Documents (and through it Layout.Docs, Layout.Sheets and Layout.Markup) so that
/// compiling this assembly proves the Android target can reference them (D-436, IQ13). Like the rest of this project,
/// nothing runs.
/// </summary>
public static class LayoutSmoke
{
    /// <summary>Lays out windows-1252 text and a named Markdown file, and renders a page to SVG.</summary>
    public static int Build()
    {
        byte[] ansi = { 0x48, 0x69, 0x20, 0x93, 0x6F, 0x6B, 0x94 };
        using LaidOutDocument text = AutoDetectLayout.Open(ansi, new AutoDetectOptions
        {
            Text = new TextImportOptions { FallbackEncoding = TextImporter.GetEncoding("windows-1252") },
        });
        using LaidOutDocument md = AutoDetectLayout.Open(Encoding.UTF8.GetBytes("# Title"), new AutoDetectOptions { FileName = "a.md" });
        string svg = LayoutSvg.ToSvg(text.GetPage(0));
        return svg.Length + md.PageCount + (DocumentLayout.Sniff(ansi) == LayoutSourceFormat.Text ? 1 : 0);
    }
}

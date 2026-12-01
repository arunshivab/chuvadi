using System;
using System.IO;
using System.Linq;
using System.Text;
using Chuvadi.Layout;
using Chuvadi.Layout.Documents;
using Chuvadi.Layout.Drawing;
using Chuvadi.Layout.Engine;
using Chuvadi.Layout.Import;

// Chuvadi.Layout and Chuvadi.Layout.Documents in the trim and NativeAOT smoke app (D-436, IQ13): plain text decoded by
// the shared detector (windows-1252 fallback and a charset label, both from the BCL's code pages), the HTML sniff, a
// long paragraph of combining marks (SEC-04), monospaced plain text with the built-in Liberation Mono (L-03), and one
// page to SVG. Nothing here touches the disk or the network.
internal static class LayoutChecks
{
    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Layout: " + what);
    }

    public static string Run()
    {
        int checks = 0;

        // 1. windows-1252 fallback: 0x93 0x94 are curly quotes, with the fallback warning.
        byte[] ansi = { 0x48, 0x69, 0x20, 0x93, 0x6F, 0x6B, 0x94 };
        using (LaidOutDocument d = AutoDetectLayout.Open(ansi, (AutoDetectOptions?)null))
        {
            Require(d.Source.Format == LayoutSourceFormat.Text, "text format");
            Require(d.GetPage(0).GetText().Contains("Hi “ok”", StringComparison.Ordinal), "windows-1252 quotes");
            Require(d.Warnings.Any(w => w.Code == LayoutWarningCodes.TextDecodedWithFallback), "fallback warning");
            checks += 3;
        }

        // 2. A charset label resolves to a code page without registering a provider.
        Encoding? cp1251 = TextImporter.GetEncoding("windows-1251");
        Require(cp1251 is not null && cp1251.CodePage == 1251, "windows-1251 label");
        string ru = TextImporter.Decode(new byte[] { 0xCF, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2 }, cp1251);
        Require(ru == "Привет", "windows-1251 decode");
        checks += 2;

        // 3. HTML is recognised by its bytes.
        Require(DocumentLayout.Sniff(Encoding.ASCII.GetBytes("<!DOCTYPE html><p>x</p>")) == LayoutSourceFormat.Html, "HTML sniff");
        Require(DocumentLayout.Sniff(Encoding.ASCII.GetBytes("plain")) == LayoutSourceFormat.Text, "text sniff");
        checks += 2;

        // 4. A long paragraph of combining marks lays out (linear since 0.3.2).
        using (LaidOutDocument d = DocumentLayout.OpenText("a" + new string('́', 50_000)))
        {
            Require(d.PageCount >= 1, "combining marks");
            checks++;
        }

        // 5. Plain text is monospaced with the built-in Liberation Mono (L-03): "iiii" and "WWWW" are equally wide.
        static double Width(string t)
        {
            using LaidOutDocument d = DocumentLayout.OpenText(t);
            return d.GetPage(0).DisplayList.OfType<GlyphRunOp>().First().Glyphs.Sum(g => g.Advance);
        }
        Require(Math.Abs(Width("iiii") - Width("WWWW")) < 0.001, "monospaced plain text");
        checks++;

        // 6. One page to SVG.
        using (LaidOutDocument d = DocumentLayout.OpenText("Chuvadi.Layout trim check"))
        {
            string svg = LayoutSvg.ToSvg(d.GetPage(0));
            Require(svg.StartsWith("<svg", StringComparison.Ordinal) || svg.Contains("<svg", StringComparison.Ordinal), "SVG");
            Require(svg.Contains("trim check", StringComparison.Ordinal), "SVG text");
            checks += 2;
        }

        return "layout " + checks + " checks";
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Chuvadi.Docs.Model;
using static Chuvadi.Docs.ManualTests.Program;

namespace Chuvadi.Docs.ManualTests;

/// <summary>
/// Docs 2.5.0, D-S4: <see cref="DocxReaderOptions.MaxAttributesPerElement"/>. The attributes of each start tag are
/// counted on the raw bytes of every part, before the XML reader parses them, so one element with millions of
/// attributes is refused without the gigabyte the XML reader would take (measured 1,029 MB for 3,000,000 attributes
/// on one paragraph). Covers the presets, the exact boundary, every entry point (Load, DocxReader, DocxTemplate,
/// LoadOdt, the theme part), the memory taken by a refusal, and the counting rules (quoted values, comments, UTF-16).
/// All fixtures are built here from fictional data.
/// </summary>
public static class AttributeLimitTests
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static void Run(string outDir)
    {
        Presets();
        Boundary();
        EntryPoints();
        Memory();
        CountingRules();
    }

    private static void Presets()
    {
        Check("D-S4 presets: default 1,000, ForUntrustedInput 256, ForTrustedInput 10,000, CreateUnrestricted no limit", () =>
        {
            AssertTrue(DocxReaderOptions.DefaultMaxAttributesPerElement == 1_000, "the constant");
            AssertTrue(new DocxReaderOptions().MaxAttributesPerElement == 1_000, "default");
            AssertTrue(DocxReaderOptions.ForUntrustedInput().MaxAttributesPerElement == 256, "untrusted");
            AssertTrue(DocxReaderOptions.ForTrustedInput().MaxAttributesPerElement == 10_000, "trusted");
            AssertTrue(DocxReaderOptions.CreateUnrestricted().MaxAttributesPerElement is null, "unrestricted");
        });
    }

    private static void Boundary()
    {
        Check("D-S4: 1,000 attributes on one element load; 1,001 are refused, naming the limit, the part and the way out", () =>
        {
            // The limit is per element: the root's own namespace declarations do not add to the paragraph's count.
            var at = Docx(Para(1_000));
            var d = Document.Load(new MemoryStream(at));
            AssertTrue(d.GetText().Contains("x"), "the paragraph's text is read");
            var ex = Catch(() => Document.Load(new MemoryStream(Docx(Para(1_001)))));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.AttributesPerElement, Allowed: 1_000 } s && s.PartName == "/word/document.xml",
                "AttributesPerElement in /word/document.xml: " + ex?.GetType().Name + " " + ex?.Message);
            AssertContains(ex!.Message, "more than 1,000 attributes", "the message");
            AssertContains(ex.Message, "DocxReaderOptions.ForTrustedInput()", "the way out");
            AssertTrue(ex is DocxFormatException, "a DocxFormatException, as every security limit");
        });

        Check("D-S4: namespace declarations count as attributes (as the XML reader counts them)", () =>
        {
            var ns = string.Concat(Enumerable.Range(0, 1_000).Select(i => $" xmlns:n{i}=\"urn:n{i}\""));
            var ex = Catch(() => Document.Load(new MemoryStream(DocxRaw($"<w:document xmlns:w=\"{W}\"{ns}><w:body><w:p/></w:body></w:document>"))));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.AttributesPerElement }, "1,001 declarations on the root: " + ex?.Message);
        });

        Check("D-S4: the option is honoured both ways: null reads 5,000; 50 refuses 51; ForUntrustedInput refuses 257", () =>
        {
            Document.Load(new MemoryStream(Docx(Para(5_000))), null, new DocxReaderOptions { MaxAttributesPerElement = null });
            var ex = Catch(() => Document.Load(new MemoryStream(Docx(Para(51))), null, new DocxReaderOptions { MaxAttributesPerElement = 50 }));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.AttributesPerElement, Allowed: 50 }, "50: " + ex?.Message);
            Document.Load(new MemoryStream(Docx(Para(256))), null, DocxReaderOptions.ForUntrustedInput());
            ex = Catch(() => Document.Load(new MemoryStream(Docx(Para(257))), null, DocxReaderOptions.ForUntrustedInput()));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.AttributesPerElement, Allowed: 256 }, "untrusted: " + ex?.Message);
        });
    }

    private static void EntryPoints()
    {
        var bad = Docx(Para(1_001));

        Check("D-S4: every way in is covered: DocxReader (Paragraphs, FormattedParagraphs, ExtractText), templates, a header, the theme, LoadOdt", () =>
        {
            void Refused(string what, Action a, string part = "/word/document.xml")
            {
                var ex = Catch(a);
                AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.AttributesPerElement } s && s.PartName?.TrimStart('/') == part.TrimStart('/'), // templates name parts without the leading '/', as for their other limits
                    what + ": " + ex?.GetType().Name + " " + ex?.Message);
            }
            Refused("Paragraphs", () => { using var r = DocxReader.Open(new MemoryStream(bad)); r.Paragraphs().Count(); });
            Refused("FormattedParagraphs", () => { using var r = DocxReader.Open(new MemoryStream(bad)); r.FormattedParagraphs().Count(); });
            Refused("ExtractText", () => { using var r = DocxReader.Open(new MemoryStream(bad)); r.ExtractText(); });
            Refused("GetPlaceholders", () => DocxTemplate.GetPlaceholders(new MemoryStream(bad)));
            Refused("Fill", () => DocxTemplate.Fill(new MemoryStream(bad), new MemoryStream(), new TemplateData().Set("a", "b")));
            var header = Docx("<w:p><w:r><w:t>body</w:t></w:r></w:p><w:sectPr><w:headerReference w:type=\"default\" r:id=\"rIdH\"/></w:sectPr>",
                ("word/header1.xml", $"<w:hdr xmlns:w=\"{W}\">{Para(1_001)}</w:hdr>", "header", "header+xml"));
            Refused("a header", () => Document.Load(new MemoryStream(header)), "/word/header1.xml");
            var theme = Docx("<w:p/>", ("word/theme/theme1.xml",
                "<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" name=\"T\"><a:themeElements><a:clrScheme name=\"c\"" +
                string.Concat(Enumerable.Range(0, 1_000).Select(i => $" x{i}=\"1\"")) + "/></a:themeElements></a:theme>", "theme", "theme+xml"));
            Refused("the theme, at Load (it is kept verbatim and read later)", () => Document.Load(new MemoryStream(theme)), "/word/theme/theme1.xml");
            Refused("the theme, at FormattedParagraphs", () => { using var r = DocxReader.Open(new MemoryStream(theme)); r.FormattedParagraphs().Count(); }, "/word/theme/theme1.xml");
            var odt = OdtImportTests.Odt("<text:p text:style-name=\"P\"" + string.Concat(Enumerable.Range(0, 1_000).Select(i => $" x{i}=\"1\"")) + ">x</text:p>");
            var ex = Catch(() => Document.LoadOdt(new MemoryStream(odt)));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.AttributesPerElement } s2 && s2.PartName!.Contains("content.xml"),
                "LoadOdt: " + ex?.GetType().Name + " " + ex?.Message);
        });
    }

    private static void Memory()
    {
        Check("D-S4: 1,000,000 attributes on one paragraph are refused without the XML reader's gigabyte (under 64 MB allocated)", () =>
        {
            var bomb = Docx(Para(1_000_000));
            GC.Collect();
            long before = GC.GetTotalAllocatedBytes(precise: true);
            var ex = Catch(() => Document.Load(new MemoryStream(bomb)));
            long allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.AttributesPerElement }, "refused: " + ex?.Message);
            AssertTrue(allocated < 64L * 1024 * 1024, $"allocated {allocated:N0} bytes");
        });
    }

    private static void CountingRules()
    {
        Check("D-S4 counting: '=' inside quoted values, comments, CDATA and the XML declaration does not count", () =>
        {
            // 600 attributes whose values each hold '=' twice: 600 counted, not 1,800.
            var tricky = "<w:p" + string.Concat(Enumerable.Range(0, 600).Select(i => $" x{i}='a=b=c'")) + ">"
                + "<!--" + string.Concat(Enumerable.Range(0, 2_000).Select(i => $" c{i}=\"1\"")) + "-->"
                + "<w:r><w:t><![CDATA[" + string.Concat(Enumerable.Range(0, 2_000).Select(i => $" d{i}=\"1\"")) + "]]></w:t></w:r></w:p>";
            Document.Load(new MemoryStream(Docx(tricky)));
        });

        Check("D-S4 counting: a UTF-16 part is counted the same as UTF-8 (1,000 load, 1,001 refused)", () =>
        {
            byte[] Utf16(int n) => DocxRaw($"<?xml version=\"1.0\" encoding=\"UTF-16\"?><w:document xmlns:w=\"{W}\"><w:body>{Para(n)}</w:body></w:document>", new UnicodeEncoding(false, true));
            Document.Load(new MemoryStream(Utf16(1_000)));
            var ex = Catch(() => Document.Load(new MemoryStream(Utf16(1_001))));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.AttributesPerElement }, "UTF-16: " + ex?.Message);
        });
    }

    // ---- Fixtures --------------------------------------------------------------------------------------------------

    /// <summary>A paragraph with exactly <paramref name="n"/> attributes (one is w:rsidR) and the text "x".</summary>
    private static string Para(int n)
    {
        var sb = new StringBuilder("<w:p w:rsidR=\"00A1B2C3\"");
        for (int i = 1; i < n; i++) sb.Append(" x").Append(i).Append("=\"1\"");
        return sb.Append("><w:r><w:t>x</w:t></w:r></w:p>").ToString();
    }

    private static byte[] Docx(string body, params (string Name, string Xml, string RelType, string ContentType)[] extra)
        => DocxRaw($"<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document xmlns:w=\"{W}\" xmlns:r=\"{Rel}\"><w:body>{body}</w:body></w:document>", null, extra);

    private static byte[] DocxRaw(string documentXml, Encoding? documentEncoding = null, params (string Name, string Xml, string RelType, string ContentType)[] extra)
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var overrides = string.Concat(extra.Select(e =>
                $"<Override PartName=\"/{e.Name}\" ContentType=\"application/vnd.openxmlformats-officedocument.{(e.RelType == "theme" ? "" : "wordprocessingml.")}{e.ContentType}\"/>"));
            Add(z, "[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>" + overrides + "</Types>");
            Add(z, "_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"" + Rel + "/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
            if (extra.Length > 0)
                Add(z, "word/_rels/document.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                    + string.Concat(extra.Select(e => $"<Relationship Id=\"{(e.RelType == "header" ? "rIdH" : "rId" + e.RelType)}\" Type=\"{Rel}/{e.RelType}\" Target=\"{e.Name["word/".Length..]}\"/>"))
                    + "</Relationships>");
            Add(z, "word/document.xml", documentXml, documentEncoding);
            foreach (var e in extra) Add(z, e.Name, "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + e.Xml);
        }
        return ms.ToArray();
    }

    private static void Add(ZipArchive z, string name, string text, Encoding? encoding = null)
    {
        using var w = new StreamWriter(z.CreateEntry(name, CompressionLevel.Fastest).Open(), encoding ?? new UTF8Encoding(false));
        w.Write(text);
    }

    private static Exception? Catch(Action a)
    {
        try { a(); return null; }
        catch (Exception e) { return e; }
    }
}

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
/// Docs 2.5.0, the items Arun approved on 27 Nov (D-436): D-01 (b) (Font for Tamil and other complex-script text),
/// D-17b (text-box text set apart from its anchor), D-13 (the ThemeXml setter), D-11 (the eight public members the
/// audit found no caller for, each through a saved and reloaded file), and S3's Docs side (encryption Docs does not read
/// is reported as such). All fixtures are built here from fictional data.
/// </summary>
public static class SmallItems250bTests
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Tamil = "நோயாளி அறிக்கை";

    public static void Run(string outDir)
    {
        FontForComplexScript(outDir);
        TextBoxText(outDir);
        ThemeSetter(outDir);
        UnusedMembers(outDir);
        EncryptionNotSupported(outDir);
    }

    // ---- D-01 (b) ----------------------------------------------------------------------------------------------------

    private static string Rpr(Document d)
    {
        var ms = new MemoryStream();
        d.SaveTo(ms);
        using var z = new ZipArchive(new MemoryStream(ms.ToArray()));
        using var r = new StreamReader(z.GetEntry("word/document.xml")!.Open());
        return r.ReadToEnd();
    }

    private static Document Reload(Document d)
    {
        var ms = new MemoryStream();
        d.SaveTo(ms);
        ms.Position = 0;
        return Document.Load(ms);
    }

    private static void FontForComplexScript(string outDir)
    {
        Check("D-01 (b): Font on a built run with Tamil text is written to the complex-script slot too, and the run is marked w:cs", () =>
        {
            var d = new Document();
            var f = new TextFormat { Font = "Latha" };
            d.AddParagraph().Text(Tamil, f);
            var xml = Rpr(d);
            AssertContains(xml, "<w:rFonts w:ascii=\"Latha\" w:hAnsi=\"Latha\" w:cs=\"Latha\" />", "all three slots");
            AssertContains(xml, "<w:cs />", "the complex-script flag");
            AssertTrue(f.ComplexScriptFont is null, "the model is not changed: ComplexScriptFont still reads null");
            var back = Reload(d).Blocks.OfType<Paragraph>().First().Runs.First(r => r.TextContent == Tamil).Format;
            AssertTrue(back.ComplexScriptFont == "Latha" && back.ComplexScript == true, "read back: the file carries it");
            d.SaveTo(Path.Combine(outDir, "d01b-font-tamil.docx"));
        });

        Check("D-01 (b): Latin-only text, an explicit complex-script font, ComplexScript = false and a theme font are left as before", () =>
        {
            var d = new Document();
            d.AddParagraph().Text("English only", new TextFormat { Font = "Latha" });
            var xml = Rpr(d);
            AssertContains(xml, "<w:rFonts w:ascii=\"Latha\" w:hAnsi=\"Latha\" />", "Latin text: the Latin slots only");
            AssertTrue(!xml.Contains("<w:cs />"), "no flag for Latin text");

            d = new Document();
            d.AddParagraph().Text(Tamil, new TextFormat { Font = "Latha", ComplexScriptFont = "Nirmala UI" });
            AssertContains(Rpr(d), "w:cs=\"Nirmala UI\"", "the caller's own complex-script font wins");

            d = new Document();
            d.AddParagraph().Text(Tamil, new TextFormat { Font = "Latha", ComplexScript = false });
            xml = Rpr(d);
            AssertContains(xml, "w:cs=\"Latha\"", "the font is still written");
            AssertTrue(!xml.Contains("<w:cs />"), "ComplexScript = false writes no flag");

            d = new Document();
            d.AddParagraph().Text(Tamil, new TextFormat { Font = "Latha", ComplexScriptThemeFont = ThemeFont.MinorBidi });
            xml = Rpr(d);
            AssertTrue(!xml.Contains("w:cs=\"Latha\""), "a complex-script theme font is not overridden");
        });

        Check("D-01 (b): a loaded document is saved as it was, and a template run's own complex-script font is kept", () =>
        {
            // A file whose run has only the Latin slots and Tamil text: loaded formats never qualify.
            var src = DocxWith($"<w:p><w:r><w:rPr><w:rFonts w:ascii=\"Latha\" w:hAnsi=\"Latha\"/></w:rPr><w:t>{Tamil}</w:t></w:r></w:p>");
            var loaded = Document.Load(new MemoryStream(src));
            var xml = Rpr(loaded);
            AssertTrue(!xml.Contains("w:cs=\"Latha\"") && !xml.Contains("<w:cs />"), "loaded: nothing added");

            var tpl = new Document();
            tpl.AddParagraph().Text("{{Name}}", new TextFormat { ComplexScriptFont = "Nirmala UI" });
            var tms = new MemoryStream(); tpl.SaveTo(tms); tms.Position = 0;
            var outMs = new MemoryStream();
            DocxTemplate.Fill(tms, outMs, new TemplateData().Set("Name", TemplateValue.Formatted(Tamil, new TextFormat { Font = "Latha" })));
            using var z = new ZipArchive(new MemoryStream(outMs.ToArray()));
            using var r = new StreamReader(z.GetEntry("word/document.xml")!.Open());
            var filled = r.ReadToEnd();
            AssertContains(filled, "w:cs=\"Nirmala UI\"", "the template's complex-script font is kept");
            AssertContains(filled, "w:ascii=\"Latha\"", "the value's Latin font is applied");

            var tpl2 = new Document();
            tpl2.AddParagraph("{{Name}}");
            tms = new MemoryStream(); tpl2.SaveTo(tms); tms.Position = 0;
            outMs = new MemoryStream();
            DocxTemplate.Fill(tms, outMs, new TemplateData().Set("Name", TemplateValue.Formatted(Tamil, new TextFormat { Font = "Latha" })));
            using var z2 = new ZipArchive(new MemoryStream(outMs.ToArray()));
            using var r2 = new StreamReader(z2.GetEntry("word/document.xml")!.Open());
            filled = r2.ReadToEnd();
            AssertContains(filled, "w:cs=\"Latha\"", "a template run with no complex-script font gets the value's Font");
        });
    }

    // ---- D-17b -------------------------------------------------------------------------------------------------------

    private static void TextBoxText(string outDir)
    {
        Check("D-17b: text-box text is set apart from its anchor paragraph in ExtractText and Paragraphs(), not glued to it", () =>
        {
            var d = new Document();
            var box = new TextBox();
            box.Paragraphs.Add(new Paragraph("BOXTEXT"));
            box.Paragraphs.Add(new Paragraph("SECOND"));
            d.AddParagraph().Text("Body").TextBox(box).Text("after");
            d.AddParagraph("Next paragraph");
            var ms = new MemoryStream(); d.SaveTo(ms);
            File.WriteAllBytes(Path.Combine(outDir, "d17b-textbox.docx"), ms.ToArray());

            using var r = DocxReader.Open(new MemoryStream(ms.ToArray()));
            var text = r.ExtractText().Replace("\r\n", "\n");
            AssertContains(text, "Body\nBOXTEXT\nSECOND\nafter\nNext paragraph", "ExtractText: " + text.Replace("\n", "|"));
            AssertTrue(!text.Contains("BodyBOXTEXT") && !text.Contains("SECONDafter"), "no glued words");
            using var r2 = DocxReader.Open(new MemoryStream(ms.ToArray()));
            var first = r2.Paragraphs().First();
            AssertTrue(first.Text == "Body\nBOXTEXT\nSECOND\nafter", "Paragraphs(): " + first.Text.Replace("\n", "|"));
        });

        Check("D-17b: paragraphs without text boxes read exactly as before", () =>
        {
            var d = new Document();
            d.AddParagraph().Text("A").Break(BreakType.Line).Text("B").Tab().Text("C");
            var ms = new MemoryStream(); d.SaveTo(ms);
            using var r = DocxReader.Open(new MemoryStream(ms.ToArray()));
            AssertTrue(r.Paragraphs().First().Text == "A\nB\tC", "unchanged");
        });
    }

    // ---- D-13 --------------------------------------------------------------------------------------------------------

    private static void ThemeSetter(string outDir)
    {
        Check("D-13: ThemeXml refuses bytes that are not a DrawingML theme, at the setter; null and a real theme are accepted", () =>
        {
            var d = new Document();
            var good = Encoding.UTF8.GetBytes($"<a:theme xmlns:a=\"{A}\" name=\"T\"><a:themeElements/></a:theme>");
            d.ThemeXml = good;
            AssertTrue(ReferenceEquals(d.ThemeXml, good), "kept as given");
            foreach (var (bad, why) in new[]
            {
                ("not xml at all", "not well-formed"),
                ($"<w:document xmlns:w=\"{W}\"/>", "a theme part's root is <a:theme>"),
                ("<a:theme xmlns:a=\"urn:other\"/>", "a theme part's root is <a:theme>"),
                ($"<!DOCTYPE a [<!ENTITY e \"x\">]><a:theme xmlns:a=\"{A}\"/>", "not well-formed"),
                ($"<a:theme xmlns:a=\"{A}\"><a:themeElements>", "not well-formed"),
            })
            {
                var ex = Catch(() => d.ThemeXml = Encoding.UTF8.GetBytes(bad));
                AssertTrue(ex is ArgumentException { ParamName: "ThemeXml" }, why + ": " + ex?.GetType().Name);
                AssertContains(ex!.Message, why, "message");
                AssertTrue(ReferenceEquals(d.ThemeXml, good), "a refused value changes nothing");
            }
            d.ThemeXml = null;
            AssertTrue(d.ThemeXml is null, "null allowed");
        });

        Check("D-13: a loaded file's theme is kept byte for byte, even when it would be refused at the setter", () =>
        {
            var odd = "<x:notATheme xmlns:x=\"urn:x\"/>";
            var src = DocxWith("<w:p><w:r><w:t>t</w:t></w:r></w:p>", theme: odd);
            var d = Document.Load(new MemoryStream(src));
            AssertTrue(d.ThemeXml is not null && Encoding.UTF8.GetString(d.ThemeXml).Contains(odd), "kept");
            var back = Reload(d);
            AssertTrue(back.ThemeXml is not null && Encoding.UTF8.GetString(back.ThemeXml).Contains(odd), "saved and read back unchanged");
        });
    }

    // ---- D-11 --------------------------------------------------------------------------------------------------------

    private static void UnusedMembers(string outDir)
    {
        Check("D-11: Paragraph.NoteMark starts a note built from AddEmpty; the mark is written and read back", () =>
        {
            var d = new Document();
            var note = d.Footnotes.AddEmpty();
            note.Paragraphs.Add(new Paragraph { StyleId = "FootnoteText" }.NoteMark().Text(" A note of my own."));
            d.AddParagraph().Text("Body").NoteReference(note);
            var ms = new MemoryStream(); d.SaveTo(ms);
            using var z = new ZipArchive(new MemoryStream(ms.ToArray()));
            using var r = new StreamReader(z.GetEntry("word/footnotes.xml")!.Open());
            AssertContains(r.ReadToEnd(), "<w:footnoteRef />", "the note's own mark");
            ms.Position = 0;
            var back = Document.Load(ms);
            var text = back.Footnotes.Cast<Note>().Last().Paragraphs[0].GetText();
            AssertTrue(text.EndsWith("A note of my own."), "read back: " + text);
        });

        Check("D-11: ImageSpec.AsFloating makes an inline spec floating at the position given; it reads back floating", () =>
        {
            var d = new Document();
            var spec = ImageSpec.Inline(ErrorContractMatrix.Png1x1, "image/png", 20, 20)
                .AsFloating(new FloatingPosition { HorizontalOffsetPt = 36, VerticalOffsetPt = 18 });
            AssertTrue(spec.Placement == ImagePlacement.Floating, "the spec");
            d.AddParagraph().Image(spec);
            var back = Reload(d);
            var img = back.Images.Single();
            AssertTrue(img.Placement == ImagePlacement.Floating && img.Position is { } p && Math.Abs(p.HorizontalOffsetPt - 36) < 0.1 && Math.Abs(p.VerticalOffsetPt - 18) < 0.1,
                $"read back floating at 36, 18: {img.Placement} {img.Position?.HorizontalOffsetPt} {img.Position?.VerticalOffsetPt}");
            AssertThrows<ArgumentNullException>(() => spec.AsFloating(null!), "a null position");
        });

        Check("D-11: CommentCollection.RepliesTo lists a comment's replies, in a built document and after a save and load", () =>
        {
            var d = new Document();
            var c = d.Comments.Add("Reviewer A", "Check the dose.");
            var r1 = d.Comments.Reply(c, "Reviewer B", "Checked.");
            var r2 = d.Comments.Reply(c, "Reviewer C", "Agreed.");
            var other = d.Comments.Add("Reviewer A", "Unrelated.");
            d.AddParagraph().Commented("Dose 2 Gy", c);
            d.AddParagraph().Commented("Other", other);
            AssertTrue(d.Comments.RepliesTo(c).SequenceEqual(new[] { r1, r2 }), "built");
            AssertTrue(d.Comments.RepliesTo(other).Count == 0, "no replies");
            var back = Reload(d);
            var bc = back.Comments.First(x => x.GetText() == "Check the dose.");
            var replies = back.Comments.RepliesTo(bc);
            AssertTrue(replies.Select(x => x.GetText()).SequenceEqual(new[] { "Checked.", "Agreed." }), "read back: " + string.Join("|", replies.Select(x => x.GetText())));
        });

        Check("D-11: NumberingCollection.TryGetDefinition finds a definition by its id, before and after a save and load", () =>
        {
            var d = new Document();
            var list = d.Numbering.AddNumberedList();
            d.AddParagraph("One").SetList(list);
            var ms = new MemoryStream(); d.SaveTo(ms); ms.Position = 0; // ids are assigned on save
            int id = list.Definition.Id;
            AssertTrue(d.Numbering.TryGetDefinition(id, out var def) && ReferenceEquals(def, list.Definition), "built: id " + id);
            AssertTrue(!d.Numbering.TryGetDefinition(9999, out _), "unknown id");
            var back = Document.Load(ms);
            var bid = back.Numbering.Lists.Single().Definition.Id;
            AssertTrue(back.Numbering.TryGetDefinition(bid, out var bdef) && ReferenceEquals(bdef, back.Numbering.Lists.Single().Definition), "read back");
        });

        Check("D-11: StyleDefinition.RemoveConditional removes a table style's region, and the saved style has no w:tblStylePr for it", () =>
        {
            var d = new Document();
            var s = new StyleDefinition("ReportTable", StyleType.Table) { Name = "Report Table" };
            s.Conditional(TableRegion.FirstRow).RunFormat = new TextFormat { Bold = true };
            s.Conditional(TableRegion.LastRow).RunFormat = new TextFormat { Italic = true };
            d.Styles.Add(s);
            AssertTrue(s.RemoveConditional(TableRegion.LastRow) && !s.RemoveConditional(TableRegion.LastRow), "removed once");
            var back = Reload(d);
            AssertTrue(back.Styles.TryGet("ReportTable", out var bs) && bs.ConditionalFormats.ContainsKey(TableRegion.FirstRow)
                && !bs.ConditionalFormats.ContainsKey(TableRegion.LastRow), "read back: first row only");
        });

        Check("D-11: TableBorders.NoBorders writes every edge as none, and reads back as none", () =>
        {
            var b = TableBorders.NoBorders();
            AssertTrue(b.Top?.Style == BorderStyle.None && b.InsideHorizontal?.Style == BorderStyle.None, "every edge none");
            var d = new Document();
            var t = d.AddTable(2);
            t.AddRow("a", "b");
            t.Format.Borders = b;
            var xml = Rpr(d);
            AssertContains(xml, "<w:top w:val=\"none\"", "top none");
            AssertContains(xml, "<w:insideV w:val=\"none\"", "insideV none");
            var back = Reload(d).Blocks.OfType<DocTable>().First().Format.Borders;
            AssertTrue(back?.Top?.Style == BorderStyle.None && back.InsideVertical?.Style == BorderStyle.None, "read back");
        });

        Check("D-11: DocxExternalReference.SourcePart and RelationshipType name where a link is and what kind", () =>
        {
            var d = new Document();
            d.AddParagraph().Hyperlink("Example", "https://example.com/report");
            var ms = new MemoryStream(); d.SaveTo(ms);
            using var r = DocxReader.Open(new MemoryStream(ms.ToArray()));
            var e = r.GetActiveContent().ExternalReferences.Single();
            AssertTrue(e.SourcePart == "/word/document.xml", "SourcePart: " + e.SourcePart);
            AssertTrue(e.RelationshipType == "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", "RelationshipType: " + e.RelationshipType);
            AssertTrue(e.Target == "https://example.com/report" && e.IsHyperlink, "target");
        });
    }

    // ---- S3, Docs' side ----------------------------------------------------------------------------------------------

    private static void EncryptionNotSupported(string outDir)
    {
        Check("S3 (D-436): encryption Docs does not read is DocxPasswordRequiredException \"The document's encryption is not supported\"", () =>
        {
            // Standard encryption (Office 2007): the EncryptionInfo header says version 4.2.
            var info = new byte[] { 4, 0, 2, 0, 0x24, 0, 0, 0 }.Concat(new byte[64]).ToArray();
            var file = Cfb(info, new byte[64]);
            var ex = Catch(() => Document.Load(new MemoryStream(file), "pw"));
            AssertTrue(ex is DocxPasswordRequiredException, "the type: " + ex?.GetType().Name + " " + ex?.Message);
            AssertContains(ex!.Message, "The document's encryption is not supported: The file uses Standard encryption", "the message");
            var ex2 = Catch(() => { using var r = DocxReader.Open(new MemoryStream(file), "pw"); });
            AssertTrue(ex2 is DocxPasswordRequiredException && ex2.Message.StartsWith("The document's encryption is not supported"), "DocxReader too");
        });

        Check("S3: an AES-128 / SHA-1 file (as Office 2010 writes) opens with its password; a wrong one is still \"Incorrect password.\"", () =>
        {
            var plain = new MemoryStream();
            var d = new Document(); d.AddParagraph("Office 2010 style");
            d.SaveTo(plain);
            var bytes = plain.ToArray();
            var alg = new Chuvadi.Internal.Crypto.AgileAlgorithm("SHA1", 128, 16);
            var package = new MemoryStream();
            var p = Chuvadi.Internal.Crypto.AgileEncryption.Encrypt(new MemoryStream(bytes), bytes.Length, "Chuvadi-Fixture-1", package, 1000, alg, alg, default);
            var info = new MemoryStream();
            Chuvadi.Internal.Crypto.EncryptionInfoXml.Write(info, p);
            var file = Cfb(info.ToArray(), package.ToArray());
            AssertTrue(Document.Load(new MemoryStream(file), "Chuvadi-Fixture-1").GetText().Contains("Office 2010 style"), "opens");
            var ex = Catch(() => Document.Load(new MemoryStream(file), "wrong"));
            AssertTrue(ex is DocxPasswordRequiredException && ex.Message == "Incorrect password.", "wrong password: " + ex?.Message);
        });
    }

    // ---- Fixtures ----------------------------------------------------------------------------------------------------

    private static byte[] Cfb(byte[] info, byte[] package)
    {
        var ms = new MemoryStream();
        Chuvadi.Internal.Crypto.CfbContainer.Write(ms, new List<Chuvadi.Internal.Crypto.CfbContainer.Node>
        {
            new() { Name = "EncryptionInfo", Type = Chuvadi.Internal.Crypto.CfbContainer.TypeStream, Data = info },
            new() { Name = "EncryptedPackage", Type = Chuvadi.Internal.Crypto.CfbContainer.TypeStream, Data = package },
        });
        return ms.ToArray();
    }

    private static byte[] DocxWith(string body, string? theme = null)
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string n, string t) { using var w = new StreamWriter(z.CreateEntry(n).Open(), new UTF8Encoding(false)); w.Write(t); }
            Add("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>"
                + (theme is null ? "" : "<Override PartName=\"/word/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>") + "</Types>");
            Add("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
            if (theme is not null)
            {
                Add("word/_rels/document.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rIdT\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme\" Target=\"theme/theme1.xml\"/></Relationships>");
                Add("word/theme/theme1.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + theme);
            }
            Add("word/document.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document xmlns:w=\"{W}\"><w:body>{body}</w:body></w:document>");
        }
        return ms.ToArray();
    }

    private static Exception? Catch(Action a)
    {
        try { a(); return null; }
        catch (Exception e) { return e; }
    }
}

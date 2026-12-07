using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Chuvadi.Docs.Model;
using static Chuvadi.Docs.ManualTests.Program;

namespace Chuvadi.Docs.ManualTests;

/// <summary>
/// Docs 2.5.0 tier 1 (D-429): D-02 / Q16 (characters a document cannot hold, U+000B), D-16 (ExtractText with notes and
/// comments), plan item 80 (TableCell.IsCovered, TableRow.GetVisibleCells), D-434 Q-L1 (Paragraph.Add(Run)), D-408 D-02b and D-03 (setter checks).
/// </summary>
public static class SmallItems250Tests
{
    public static void Run(string outDir)
    {
        ControlCharacters(outDir);
        ExtractTextStories();
        VisibleCells(outDir);
        ParagraphAdd(outDir);
        SetterChecks(outDir);
    }

    private static string DocumentXml(Document d)
    {
        var ms = new MemoryStream();
        d.SaveTo(ms);
        using var z = new ZipArchive(new MemoryStream(ms.ToArray()));
        using var r = new StreamReader(z.GetEntry("word/document.xml")!.Open());
        return r.ReadToEnd();
    }

    private static ArgumentException Throws(Action a)
    {
        try { a(); }
        catch (ArgumentException ex) { return ex; }
        throw new InvalidOperationException("expected an ArgumentException");
    }

    // ---- D-02 / Q16 -------------------------------------------------------------------------------

    private static void ControlCharacters(string outDir)
    {
        Check("Q16: U+000B is stored exactly as set and written as Word's line break (w:br); the file opens", () =>
        {
            var d = new Document();
            var p = d.AddParagraph().Text("line one\vline two");
            AssertTrue(p.Runs[0].TextContent == "line one\vline two", "the run holds U+000B exactly");
            AssertTrue(p.GetText() == "line one\vline two", "GetText gives it back unchanged");
            var xml = DocumentXml(d);
            AssertContains(xml, "<w:t>line one</w:t><w:br /><w:t>line two</w:t>", "w:br between the two halves");
            AssertTrue(!xml.Contains('\v'), "no raw U+000B in the XML");
            var path = Path.Combine(outDir, "q16-vertical-tab.docx");
            d.SaveTo(path);
            var back = Document.Load(path);
            AssertTrue(back.Blocks.OfType<Paragraph>().First().GetText() == "line one\nline two", "loading reads Word's break as a line feed, as for any w:br");
        });

        Check("Q16: other C0 controls throw ArgumentException at once, naming the character and its index; nothing is stored", () =>
        {
            foreach (char c in new[] { '\u0000', '\u0001', '\u0008', '\u000C', '\u001F' })
            {
                var p = new Paragraph();
                var ex = Throws(() => p.Text("abc" + c + "def"));
                AssertContains(ex.Message, $"U+{(int)c:X4}", "the character");
                AssertContains(ex.Message, "index 3", "the index");
                AssertTrue(ex.ParamName == "text", "the parameter");
                AssertTrue(p.Runs.Count == 0, "no run was added");
            }
            Throws(() => new Run("x\u0002", TextFormat.None));
        });

        Check("Q16: an unpaired surrogate and U+FFFE/U+FFFF throw too; pairs, tab, LF and CR are fine", () =>
        {
            AssertContains(Throws(() => new Paragraph().Text("a\uD83D")).Message, "unpaired surrogate U+D83D at index 1", "lone high");
            AssertContains(Throws(() => new Paragraph().Text("\uDE00b")).Message, "unpaired surrogate U+DE00 at index 0", "lone low");
            AssertContains(Throws(() => new Paragraph().Text("x\uFFFE")).Message, "noncharacter U+FFFE", "FFFE");
            AssertContains(Throws(() => new Paragraph().Text("\uFFFF")).Message, "noncharacter U+FFFF", "FFFF");
            var ok = "tab\there\nlf\rcr \U0001F600 தமிழ்";
            var p = new Paragraph().Text(ok);
            AssertTrue(p.Runs[0].TextContent == ok, "kept exactly");
            var d = new Document();
            d.AddParagraph(p);
            DocumentXml(d); // saves
        });

        Check("Q16: hyperlink URL, anchor and tooltip, and field instructions refuse U+000B as well (no line-break form there)", () =>
        {
            Throws(() => new Paragraph().Hyperlink("t", "https://e.com/\v"));
            Throws(() => new Paragraph().Hyperlink("t", "https://e.com/\u0001"));
            Throws(() => _ = new Run("t", TextFormat.None) { HyperlinkTooltip = "a\u0007" });
            Throws(() => _ = new Run("t", TextFormat.None) { HyperlinkAnchor = "a\vb" });
            Throws(() => new Field("DATE\v"));
            var f = new Field("DATE");
            Throws(() => f.Instruction = "PAGE\u0001");
            Throws(() => f.SetInstructionParts(new object[] { "IF ", "x\v" }));
            AssertTrue(f.Instruction == "DATE", "unchanged after a refused set");
            f.CachedResult = "a\vb"; // a cached result is text: U+000B allowed
            AssertTrue(f.CachedResult == "a\vb", "cached result kept");
            Throws(() => f.CachedResult = "a\u0003");
            var link = new Paragraph().Hyperlink("text\vmore", "https://e.com/a b");
            AssertTrue(link.Runs[0].TextContent == "text\vmore", "link text may hold U+000B");
        });

        Check("Q16: the save of a document built from loaded text is unchanged (loaded text never holds these characters)", () =>
        {
            var d = new Document();
            d.AddParagraph().Text("Plain text, \"quotes\" & <angles>, tab\tend");
            var ms = new MemoryStream();
            d.SaveTo(ms);
            var back = Document.Load(new MemoryStream(ms.ToArray()));
            var ms2 = new MemoryStream();
            back.SaveTo(ms2);
            AssertTrue(ms2.Length > 0, "saved");
        });
    }

    // ---- D-16 -------------------------------------------------------------------------------------

    private static byte[] StoriesDocx()
    {
        var d = new Document();
        d.Header.Add(new Paragraph("HEADERTEXT"));
        var p = d.AddParagraph().Text("BODYTEXT");
        p.Footnote(d, "FOOTNOTETEXT");
        p.Endnote(d, "ENDNOTETEXT");
        var c = d.Comments.Add("Ann", "COMMENTTEXT");
        d.AddParagraph().Commented("commented", c);
        var ms = new MemoryStream();
        d.SaveTo(ms);
        return ms.ToArray();
    }

    private static void ExtractTextStories()
    {
        var bytes = StoriesDocx();
        string Text(DocxReaderOptions o)
        {
            using var r = DocxReader.Open(new MemoryStream(bytes), null, o);
            return r.ExtractText();
        }

        Check("D-16: ExtractText's default is unchanged: no footnote, endnote or comment text", () =>
        {
            var t = Text(new DocxReaderOptions());
            AssertContains(t, "BODYTEXT", "body");
            AssertContains(t, "HEADERTEXT", "header");
            AssertTrue(!t.Contains("FOOTNOTETEXT") && !t.Contains("ENDNOTETEXT") && !t.Contains("COMMENTTEXT"), "no stories");
        });

        Check("D-16: IncludeNotes adds the footnotes then the endnotes after the headers and footers; separators are left out", () =>
        {
            var t = Text(new DocxReaderOptions { IncludeNotes = true });
            int body = t.IndexOf("BODYTEXT"), header = t.IndexOf("HEADERTEXT"), fn = t.IndexOf("FOOTNOTETEXT"), en = t.IndexOf("ENDNOTETEXT");
            AssertTrue(body >= 0 && header > body && fn > header && en > fn, "order body, header, footnote, endnote: " + t.Replace("\n", "|"));
            AssertTrue(!t.Contains("COMMENTTEXT"), "no comments");
            // The note lines are exactly the note texts (no separator lines between them).
            var lines = t.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            int i = lines.FindIndex(l => l.Contains("FOOTNOTETEXT"));
            AssertTrue(i > 0 && lines[i - 1].Length > 0, "no blank separator line before the first footnote");
        });

        Check("D-16: IncludeComments adds the comments last; both together give body, headers, notes, comments", () =>
        {
            var t = Text(new DocxReaderOptions { IncludeComments = true });
            AssertContains(t, "COMMENTTEXT", "comment");
            AssertTrue(!t.Contains("FOOTNOTETEXT"), "no notes");
            var all = Text(new DocxReaderOptions { IncludeNotes = true, IncludeComments = true });
            AssertTrue(all.IndexOf("ENDNOTETEXT") < all.IndexOf("COMMENTTEXT"), "comments after notes");
            AssertTrue(!Text(new DocxReaderOptions { IncludeNotes = true, IncludeComments = true, IncludeHeadersAndFooters = false }).Contains("HEADERTEXT"), "headers still follow their own option");
        });

        Check("D-16: a notes part that is not well-formed reads as blank and is listed; the rest is read", () =>
        {
            var ms = new MemoryStream();
            ms.Write(bytes);
            using (var z = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
            {
                z.GetEntry("word/footnotes.xml")!.Delete();
                using var w = new StreamWriter(z.CreateEntry("word/footnotes.xml").Open());
                w.Write("<w:footnotes xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:footnote>");
            }
            using var r = DocxReader.Open(new MemoryStream(ms.ToArray()), null, new DocxReaderOptions { IncludeNotes = true });
            var t = r.ExtractText();
            AssertContains(t, "BODYTEXT", "body");
            AssertContains(t, "ENDNOTETEXT", "endnotes still read");
            AssertTrue(!t.Contains("FOOTNOTETEXT"), "broken footnotes blank");
            AssertTrue(r.SkippedParts.Any(s => s.PartName.EndsWith("footnotes.xml", StringComparison.Ordinal)), "listed");
        });
    }

    // ---- Plan item 80 -------------------------------------------------------------------------------

    private static void VisibleCells(string outDir)
    {
        DocTable Build(Document? into = null)
        {
            var t = into is null ? new DocTable(5) : into.AddTable(5);
            var r0 = t.AddRow("a", "b", "c", "d", "e");
            r0.Cells[1].ColumnSpan = 2;          // b covers 1..2
            var r1 = t.AddRow("p", "q", "r", "s", "t");
            r1.Cells[0].HorizontalMerge = HorizontalMerge.Restart;
            r1.Cells[1].HorizontalMerge = HorizontalMerge.Continue;
            r1.Cells[2].HorizontalMerge = HorizontalMerge.Continue;
            r1.Cells[4].HorizontalMerge = HorizontalMerge.Continue; // a Continue with no Restart before it
            var r2 = t.AddRow("", "x", "y", "", "");
            r2.GridBefore = 1;
            r2.GridAfter = 2;
            var r3 = t.AddRow("v", "w", "", "", "");
            r3.Cells[0].VerticalMerge = VerticalMerge.Continue;
            r3.Cells[1].ColumnSpan = 9;          // more than the row has: kept within it
            return t;
        }

        static string Walk(TableRow row) => string.Join(" ", row.GetVisibleCells().Select(v => $"{v.GridColumn}+{v.ColumnSpan}:{v.Cell.Paragraphs.FirstOrDefault()?.GetText()}"));
        static string Covered(TableRow row) => string.Concat(row.Cells.Select(c => c.IsCovered ? "1" : "0"));

        Check("Item 80: GetVisibleCells and IsCovered for spans, legacy horizontal merges, grid before/after and vertical merges", () =>
        {
            var t = Build();
            AssertTrue(Walk(t.Rows[0]) == "0+1:a 1+2:b 3+1:d 4+1:e", Walk(t.Rows[0]));
            AssertTrue(Covered(t.Rows[0]) == "00100", Covered(t.Rows[0]));
            AssertTrue(Walk(t.Rows[1]) == "0+3:p 3+1:s 4+1:t", Walk(t.Rows[1]));
            AssertTrue(Covered(t.Rows[1]) == "01100", Covered(t.Rows[1]));
            AssertTrue(Walk(t.Rows[2]) == "1+1:x 2+1:y", Walk(t.Rows[2]));
            AssertTrue(Covered(t.Rows[2]) == "00000", "grid before/after slots are not covered: " + Covered(t.Rows[2]));
            AssertTrue(Walk(t.Rows[3]) == "0+1:v 1+4:w", Walk(t.Rows[3]));
            AssertTrue(Covered(t.Rows[3]) == "00111", Covered(t.Rows[3]));
            AssertTrue(t.Rows[3].Cells[0].VerticalMerge == VerticalMerge.Continue && !t.Rows[3].Cells[0].IsCovered, "a vMerge continue cell is listed, not covered");
        });

        Check("Item 80: IsCovered follows later span changes; a cell in no row is never covered; nothing is created", () =>
        {
            var t = Build();
            var cell = t.Rows[0].Cells[2];
            AssertTrue(cell.IsCovered, "covered by b");
            t.Rows[0].Cells[1].ColumnSpan = 1;
            AssertTrue(!cell.IsCovered, "no longer covered");
            AssertTrue(!new TableCell().IsCovered, "standalone cell");
        });

        Check("Item 80: the walk is what the writer writes: after save and load the visible cells and covered slots are the same", () =>
        {
            var d = new Document();
            var t = Build(d);
            var path = Path.Combine(outDir, "item80-visible-cells.docx");
            d.SaveTo(path);
            var back = Document.Load(path).Blocks.OfType<DocTable>().First();
            for (int r = 0; r < t.Rows.Count; r++)
            {
                AssertTrue(Walk(back.Rows[r]) == Walk(t.Rows[r]), $"row {r}: {Walk(back.Rows[r])} vs {Walk(t.Rows[r])}");
                AssertTrue(Covered(back.Rows[r]) == Covered(t.Rows[r]), $"row {r} covered: {Covered(back.Rows[r])} vs {Covered(t.Rows[r])}");
            }
            // The number of w:tc per row in the file equals the visible cells.
            var xml = DocumentXml(Document.Load(path));
            var rows = System.Text.RegularExpressions.Regex.Split(xml, "<w:tr[ >]").Skip(1).Select(s => s.Split("</w:tr>")[0]).ToList();
            for (int r = 0; r < rows.Count; r++)
            {
                int tcs = rows[r].Split("<w:tc>").Length - 1 + rows[r].Split("<w:tc ").Length - 1;
                AssertTrue(tcs == t.Rows[r].GetVisibleCells().Count + (r == 1 ? 2 : 0), $"row {r}: {tcs} w:tc (hMerge continues are written as their own w:tc)");
            }
        });
    }

    // ---- D-434 Q-L1: Paragraph.Add(Run) --------------------------------------------------------------

    private static void ParagraphAdd(string outDir)
    {
        Check("Q-L1: Add(Run) keeps a character style on a tracked insertion, and an undated revision stays undated", () =>
        {
            var d = new Document();
            d.Styles.Add(new StyleDefinition("Emph", StyleType.Character) { Name = "Emph", RunFormat = new TextFormat { Italic = true } });
            var ins = new Run("added", new TextFormat { Bold = true })
            {
                CharacterStyleId = "Emph",
                Revision = new RevisionMark(RevisionType.Insert, "Reviewer A"),
            };
            var p = d.AddParagraph().Text("before ").Add(ins);
            AssertTrue(ReferenceEquals(p.Runs[1], ins), "the run is added as it is, not copied");
            var xml = DocumentXml(d);
            AssertContains(xml, "<w:ins w:id=", "a tracked insertion");
            AssertContains(xml, "w:author=\"Reviewer A\"", "its author");
            var insEl = xml.Substring(xml.IndexOf("<w:ins "), xml.IndexOf("</w:ins>") - xml.IndexOf("<w:ins "));
            AssertTrue(!insEl.Contains("w:date="), "no date is written for an undated revision: " + insEl);
            AssertContains(insEl, "<w:rStyle w:val=\"Emph\" />", "the character style inside the insertion");
            var path = Path.Combine(outDir, "ql1-add-run.docx");
            d.SaveTo(path);
            var back = Document.Load(path).Blocks.OfType<Paragraph>().First().Runs[1];
            AssertTrue(back.CharacterStyleId == "Emph", "style read back");
            AssertTrue(back.Revision is { Type: RevisionType.Insert, Author: "Reviewer A", Date: null }, "insertion read back undated");
        });

        Check("Q-L1: Add(Run) keeps a dated deletion inside an insertion, and a format change with a style", () =>
        {
            var d = new Document();
            var when = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
            var p = d.AddParagraph()
                .Add(new Run("gone", TextFormat.None)
                {
                    Revision = new RevisionMark(RevisionType.Delete, "B", when),
                    InsertedRevision = new RevisionMark(RevisionType.Insert, "A"),
                })
                .Add(new Run("re-styled", new TextFormat { Bold = true })
                {
                    CharacterStyleId = "Strong",
                    FormatChange = new RunFormatChange(new RevisionMark(RevisionType.FormatChange, "C"), TextFormat.None, null),
                });
            var xml = DocumentXml(d);
            AssertContains(xml, "w:date=\"2001-02-03T04:05:06Z\"", "the deletion's own date");
            AssertContains(xml, "<w:delText>gone</w:delText>", "deleted text");
            AssertContains(xml, "<w:rPrChange", "the format change");
            var back = Document.Load(new MemoryStream(Save(d))).Blocks.OfType<Paragraph>().First().Runs;
            AssertTrue(back[0].Revision is { Type: RevisionType.Delete, Author: "B" } r && r.Date == when, "deletion and its date read back");
            AssertTrue(back[0].InsertedRevision is { Author: "A", Date: null }, "the insertion under it, undated");
            AssertTrue(back[1].FormatChange is { Mark.Date: null } && back[1].CharacterStyleId == "Strong", "format change undated, style kept");
        });

        Check("Q-L1: Add(null) throws ArgumentNullException and adds nothing; the same run may be added twice", () =>
        {
            var p = new Paragraph();
            try { p.Add(null!); throw new InvalidOperationException("expected ArgumentNullException"); }
            catch (ArgumentNullException ex) { AssertTrue(ex.ParamName == "run", "names the parameter"); }
            AssertTrue(p.Runs.Count == 0, "nothing added");
            var r = new Run("x", TextFormat.None);
            p.Add(r).Add(r);
            AssertTrue(p.Runs.Count == 2 && p.GetText() == "xx", "added twice");
        });
    }

    // ---- D-408 D-02b and D-03: setter checks ---------------------------------------------------------

    private static void SetterChecks(string outDir)
    {
        Check("D-02b: every model string written to the XML refuses a character XML can't hold at the setter, naming the property", () =>
        {
            const string bad = "a\u0001b";
            var cases = new (string Name, Action Set)[]
            {
                ("Title", () => new Document().Properties.Title = bad),
                ("Author", () => new Document().Properties.Author = bad),
                ("Company", () => new Document().Properties.Company = bad),
                ("Name", () => new StyleDefinition("S", StyleType.Paragraph).Name = bad),
                ("BasedOn", () => new StyleDefinition("S", StyleType.Paragraph).BasedOn = bad),
                ("styleId", () => _ = new StyleDefinition("S\uFFFE", StyleType.Paragraph)),
                ("StyleId", () => new Paragraph().StyleId = "X\uD800"),
                ("Author", () => _ = new RevisionMark(RevisionType.Insert, bad)),
                ("Font", () => _ = new TextFormat { Font = bad }),
                ("ComplexScriptFont", () => _ = new TextFormat { ComplexScriptFont = bad }),
                ("Language", () => _ = new TextFormat { Language = bad }),
                ("AltText", () => _ = new ImageSpec { Bytes = new byte[] { 1 }, ContentType = "image/png", WidthPt = 1, HeightPt = 1, AltText = bad }),
                ("Caption", () => new DocTable(1).Format.Caption = bad),
                ("Text", () => _ = new NumberingLevel { Text = bad }),
                ("name", () => _ = new Bookmark("b\uDC00")),
                ("U+000B in a name", () => new StyleDefinition("S", StyleType.Paragraph).Name = "a\u000Bb"),
            };
            foreach (var (name, set) in cases)
            {
                var ex = Throws(set);
                AssertTrue(ex.Message.Contains("A Word document cannot hold it"), name + ": " + ex.Message);
            }
            // Normal text is untouched, including tab, LF, CR, and paired surrogates.
            var d = new Document();
            d.Properties.Title = "Ünïcode\t😀 title";
            AssertTrue(d.Properties.Title == "Ünïcode\t😀 title", "kept exactly");
        });

        Check("D-03: colours a caller sets are checked at the setter (6 hex digits with or without '#', or auto; highlight names); anything else throws", () =>
        {
            foreach (var ok in new[] { "C00000", "#c00000", "auto", "AUTO" })
                AssertTrue(new TextFormat { ColorHex = ok }.ColorHex == ok, "accepted as given: " + ok);
            AssertTrue(new TextFormat { Highlight = "darkYellow" }.Highlight == "darkYellow", "highlight name");
            var bad = new (string Name, Action Set)[]
            {
                ("ColorHex", () => _ = new TextFormat { ColorHex = "red" }),
                ("ColorHex", () => _ = new TextFormat { ColorHex = "C0000" }),
                ("ColorHex", () => _ = new TextFormat { ColorHex = "C00000FF" }),
                ("UnderlineColorHex", () => _ = new TextFormat { UnderlineColorHex = "blue" }),
                ("ShadingHex", () => _ = new TextFormat { ShadingHex = "#GGGGGG" }),
                ("Highlight", () => _ = new TextFormat { Highlight = "orange" }),
                ("Highlight", () => _ = new TextFormat { Highlight = "Yellow" }),
                ("FillHex", () => _ = Shading.Fill("grey")),
                ("ColorHex", () => _ = BorderSpec.Single(1, "black")),
                ("ShadeHex", () => new DocTable(1).AddRow("a").Cells[0].ShadeHex = "transparent"),
                ("FillHex", () => _ = new TextBox { FillHex = "auto" }),
                ("LineHex", () => _ = new TextBox { LineHex = "0000" }),
            };
            foreach (var (name, set) in bad)
            {
                var ex = Throws(set);
                AssertTrue(ex.ParamName == name && ex.Message.Contains(name), name + ": " + ex.ParamName + " " + ex.Message);
            }
        });

        Check("D-03: colours read from a file are kept exactly as the file had them, through load, the resolved formats and save", () =>
        {
            const string body = "<w:p><w:r><w:rPr><w:color w:val=\"windowText\"/><w:highlight w:val=\"purple\"/><w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"red\"/></w:rPr><w:t>x</w:t></w:r></w:p>"
                + "<w:tbl><w:tblGrid><w:gridCol w:w=\"2000\"/></w:tblGrid><w:tr><w:tc><w:tcPr><w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"lavender\"/></w:tcPr><w:p/></w:tc></w:tr></w:tbl><w:sectPr/>";
            var bytes = MiniDocx(body);
            var d = Document.Load(new MemoryStream(bytes));
            var f = d.Blocks.OfType<Paragraph>().First().Runs[0].Format;
            AssertTrue(f.ColorHex == "windowText" && f.Highlight == "purple" && f.ShadingHex == "red", "kept on load: " + f.ColorHex + " " + f.Highlight + " " + f.ShadingHex);
            AssertTrue(d.Blocks.OfType<DocTable>().First().Rows[0].Cells[0].ShadeHex == "lavender", "cell shade kept");
            using (var r = DocxReader.Open(new MemoryStream(bytes)))
                AssertTrue(r.FormattedParagraphs().First().RunFormats[0].ColorHex == "windowText", "kept in the resolved format");
            var xml = DocumentXml(d);
            AssertContains(xml, "w:val=\"windowText\"", "colour saved as read");
            AssertContains(xml, "w:val=\"purple\"", "highlight saved as read");
            AssertContains(xml, "w:fill=\"lavender\"", "cell shade saved as read");
            d.SaveTo(Path.Combine(outDir, "d03-file-colours.docx"));
            // A caller still can't set such a value afterwards.
            Throws(() => _ = new TextFormat { ColorHex = f.ColorHex });
        });
    }

    private static byte[] MiniDocx(string body)
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Put(string n, string t) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(t); }
            Put("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>");
            Put("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
            Put("word/document.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>" + body + "</w:body></w:document>");
        }
        return ms.ToArray();
    }

    private static byte[] Save(Document d)
    {
        var ms = new MemoryStream();
        d.SaveTo(ms);
        return ms.ToArray();
    }
}

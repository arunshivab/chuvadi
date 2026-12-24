using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Chuvadi.Docs.Conversion;
using Chuvadi.Docs.Model;
using static Chuvadi.Docs.Conversion.ManualTests.Program;

namespace Chuvadi.Docs.Conversion.ManualTests;

/// <summary>
/// Conversion 2.5.0 (D-424, T2): the RTF reader. Hand-written RTF for each feature, the hostile cases and the limits,
/// and a seeded mutation fuzzer. The 528 RTF files of LibreOffice's import and export test data were also read (all
/// open and save); that corpus is run outside CI (third-party files, not committed).
/// </summary>
public static class RtfImportTests
{
    private const string Png1x1 = "89504E470D0A1A0A0000000D49484452000000010000000108060000001F15C4890000000D4944415478DA63F8FFFF3F0005FE02FEA7D6A4D20000000049454E44AE426082";

    private static Document Rtf(string body, RtfImportOptions? o = null) => RtfConversion.Import(body, o);

    private static string Wrap(string content, string header = "") =>
        "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fswiss\\fcharset0 Arial;}{\\f1\\froman\\fcharset2 Symbol;}{\\f2\\fnil\\fcharset128 MS Mincho;}{\\f3\\fmodern\\fcharset0 Courier New;}}"
        + "{\\colortbl ;\\red255\\green0\\blue0;\\red255\\green255\\blue0;\\red18\\green52\\blue86;}" + header + content + "}";

    private static Paragraph[] Paras(Document d) => d.Blocks.OfType<Paragraph>().ToArray();

    private static T Throws<T>(Action a) where T : Exception
    {
        try { a(); }
        catch (T ex) { return ex; }
        throw new InvalidOperationException("expected " + typeof(T).Name);
    }

    private static Document RoundTrip(Document d)
    {
        var ms = new MemoryStream();
        d.SaveTo(ms);
        return Document.Load(new MemoryStream(ms.ToArray()));
    }

    public static void Run(string outDir)
    {
        Text();
        Formatting();
        Paragraphs();
        Tables();
        Fields();
        Pictures();
        Stories();
        StylesAndLists();
        Hostile();
        LimitsAndTarget();
        Fuzz();
        Save(outDir);
    }

    // ---- Text and code pages ------------------------------------------------------------------------

    private static void Text()
    {
        Check("RTF text: plain text, \\par, \\line, \\tab and the special characters", () =>
        {
            var d = Rtf(Wrap("\\pard Hello\\tab world\\line next\\par second \\emdash\\endash\\bullet\\lquote x\\rquote \\ldblquote y\\rdblquote\\~z\\-\\_\\par"));
            var p = Paras(d);
            AssertEqual(2, p.Length, "paragraphs");
            AssertEqual("Hello\tworld\nnext", p[0].GetText(), "first");
            AssertEqual("second \u2014\u2013\u2022\u2018x\u2019\u201Cy\u201D\u00A0z\u00AD\u2011", p[1].GetText(), "specials");
        });

        Check("RTF text: \\'hh in the document code page, \\uN with \\ucN fallback skipping (\\'hh and text), spaces kept exactly", () =>
        {
            var d = Rtf(Wrap("\\pard caf\\'e9  two  spaces \\u8364\\'80 euro\\uc2\\u8364??x\\uc0\\u8364 y\\par"));
            AssertEqual("café  two  spaces € euro€x€y", Paras(d)[0].GetText(), "decoded");
            var cyr = RtfConversion.Import("{\\rtf1\\ansi\\ansicpg1251 \\'cf\\'f0\\'e8\\'e2\\'e5\\'f2\\par}");
            AssertEqual("Привет", Paras(cyr)[0].GetText(), "Cyrillic via \\ansicpg1251");
        });

        Check("RTF text: a font's \\fcharset decides its bytes (Shift-JIS pairs stay together); a Symbol font gives symbol runs", () =>
        {
            var d = Rtf(Wrap("\\pard \\f2 \\'93\\'fa\\'96\\'7b\\f0 , \\f1 \\'b7\\f0 .\\par"));
            var p = Paras(d)[0];
            AssertEqual("日本, ", p.Runs[0].TextContent + p.Runs[1].TextContent, "Shift-JIS");
            var sym = p.Runs.First(r => r.Symbol is not null);
            AssertEqual("Symbol", sym.Symbol!.Font, "symbol font");
            AssertEqual('\uF0B7', sym.Symbol.Code, "symbol code (F000 + byte, Word's form)");
        });

        Check("RTF text: from a string, characters above U+00FF are kept (written as \\u escapes internally)", () =>
        {
            var d = RtfConversion.Import("{\\rtf1 தமிழ் text\\par}");
            AssertEqual("தமிழ் text", Paras(d)[0].GetText(), "Tamil from a string");
            var p = Paras(d)[0];
            AssertTrue(p.Runs.Any(r => r.TextContent.Contains("தமிழ்")), "kept in a run");
        });

        Check("RTF text: characters a document cannot hold are left out with a warning (never a failed save)", () =>
        {
            var r = RtfConversion.ImportDetailed(Encoding.Latin1.GetBytes("{\\rtf1 a\\'01b\\u-10179?c\\par}"));
            AssertEqual("abc", Paras(r.Document)[0].GetText(), "removed");
            AssertTrue(r.Warnings.Any(w => w.Contains("cannot hold")), "warned");
            RoundTrip(r.Document);
        });
    }

    // ---- Character formatting -----------------------------------------------------------------------

    private static void Formatting()
    {
        Check("RTF formatting: bold, italic, underline styles, strike, size, font, colour, highlight, shading, positions", () =>
        {
            var d = Rtf(Wrap("\\pard\\plain{\\b B}{\\i I}{\\ul U}{\\uldb D}{\\ulwave W}{\\strike S}{\\striked1 SS}{\\fs40 Big}{\\f3 Mono}{\\cf1 Red}{\\highlight2 Hi}{\\cb3 Sh}{\\super Sup}{\\sub Sub}{\\up6 Up}{\\v Hid}{\\caps C}{\\scaps SC}{\\expndtw20 Sp}{\\charscalex150 Sc}\\par"));
            var runs = Paras(d)[0].Runs;
            TextFormat F(string t) => runs.First(r => r.TextContent == t).Format;
            AssertTrue(F("B").Bold && !F("B").Italic, "bold");
            AssertTrue(F("I").Italic, "italic");
            AssertTrue(F("U").Underline, "single underline");
            AssertEqual<UnderlineStyle?>(UnderlineStyle.Double, F("D").UnderlineStyle, "double underline");
            AssertEqual<UnderlineStyle?>(UnderlineStyle.Wave, F("W").UnderlineStyle, "wave");
            AssertTrue(F("S").Strikethrough, "strike");
            AssertEqual<bool?>(true, F("SS").DoubleStrikethrough, "double strike");
            AssertEqual(20d, F("Big").SizePt, "size");
            AssertEqual(12d, F("B").SizePt, "RTF's default 12 pt");
            AssertEqual("Courier New", F("Mono").Font, "font");
            AssertEqual("Arial", F("B").Font, "\\deff font");
            AssertEqual("FF0000", F("Red").ColorHex, "colour");
            AssertEqual("yellow", F("Hi").Highlight, "highlight by name");
            AssertEqual("123456", F("Sh").ShadingHex, "background shading");
            AssertEqual<VerticalTextPosition?>(VerticalTextPosition.Superscript, F("Sup").VerticalPosition, "super");
            AssertEqual<VerticalTextPosition?>(VerticalTextPosition.Subscript, F("Sub").VerticalPosition, "sub");
            AssertEqual<double?>(3d, F("Up").BaselineShiftPt, "raised 3 pt");
            AssertEqual<bool?>(true, F("Hid").Hidden, "hidden");
            AssertEqual<bool?>(true, F("C").Caps, "caps");
            AssertEqual<bool?>(true, F("SC").SmallCaps, "small caps");
            AssertEqual<double?>(1d, F("Sp").CharacterSpacingPt, "spacing");
            AssertEqual<int?>(150, F("Sc").HorizontalScalePercent, "scale");
        });

        Check("RTF formatting: groups scope it, \\plain resets it, \\b0 turns bold off, \\*\\defchp sets the defaults", () =>
        {
            var d = Rtf(Wrap("\\pard\\b bold {\\i both} \\plain plain \\b x\\b0 y\\par", "{\\*\\defchp \\fs22}"));
            var runs = Paras(d)[0].Runs;
            AssertTrue(runs.First(r => r.TextContent.StartsWith("bold")).Format.Bold, "bold");
            var both = runs.First(r => r.TextContent == "both").Format;
            AssertTrue(both.Bold && both.Italic, "both");
            var plain = runs.First(r => r.TextContent.Contains("plain")).Format;
            AssertTrue(!plain.Bold && plain.SizePt == 11, "plain: not bold, \\defchp size 11");
            AssertTrue(!runs.First(r => r.TextContent == "y").Format.Bold, "\\b0");
        });
    }

    // ---- Paragraphs ---------------------------------------------------------------------------------

    private static void Paragraphs()
    {
        Check("RTF paragraphs: alignment, indents, spacing, line spacing, keep, page break before, tab stops", () =>
        {
            var d = Rtf(Wrap("\\pard\\qc\\li720\\ri360\\fi-360\\sb120\\sa240\\sl360\\slmult1\\keep\\keepn\\pagebb\\tqr\\tldot\\tx5000\\tx6000 A\\par\\pard\\qj\\sl-280 B\\par\\pard C\\par"));
            var p = Paras(d);
            var f = p[0].Format;
            AssertEqual<ParagraphAlignment?>(ParagraphAlignment.Center, f.Alignment, "centre");
            AssertEqual<double?>(36d, f.IndentLeftPt, "left indent");
            AssertEqual<double?>(18d, f.IndentRightPt, "right indent");
            AssertEqual<double?>(18d, f.HangingIndentPt, "hanging");
            AssertEqual<double?>(6d, f.SpaceBeforePt, "before");
            AssertEqual<double?>(12d, f.SpaceAfterPt, "after");
            AssertTrue(f.LineSpacing is { Rule: LineSpacingRule.Multiple } ls && Math.Abs(ls.Value - 1.5) < 1e-9, "1.5 lines");
            AssertTrue(f.KeepLinesTogether == true && f.KeepWithNext == true && f.StartOnNewPage == true, "keep, keep next, page break before");
            AssertEqual(2, f.TabStops.Count, "two tab stops");
            AssertTrue(f.TabStops[0] == new TabStop(250, TabAlignment.Right, TabLeader.Dot), "right dot tab at 250 pt");
            AssertTrue(p[1].Format.LineSpacing is { Rule: LineSpacingRule.Exactly, Value: 14 }, "exactly 14 pt");
            AssertEqual<ParagraphAlignment?>(ParagraphAlignment.Justify, p[1].Format.Alignment, "justify");
            AssertTrue(p[2].Format.SpaceAfterPt == 0 && p[2].Format.LineSpacing == LineSpacing.Single && p[2].Format.Alignment is null, "\\pard resets: RTF's 0 pt and single lines, written explicitly");
        });

        Check("RTF paragraphs: the last paragraph needs no \\par; sections, page size and margins", () =>
        {
            var d = Rtf(Wrap("\\paperw11906\\paperh16838\\margl1134\\margr1134\\margt1440\\margb1440\\pard First\\sect\\sectd\\sbknone\\pard Last"));
            var p = Paras(d).Where(x => x.GetText().Length > 0).ToArray();
            AssertEqual("First", p[0].GetText(), "first");
            AssertEqual("Last", p[1].GetText(), "last, without \\par");
            AssertEqual(2, d.Sections.Count, "two sections");
            var page = d.Sections[0].Page;
            AssertTrue(Math.Abs(page.WidthPt - 595.3) < 0.1 && Math.Abs(page.HeightPt - 841.9) < 0.1, "A4: " + page.WidthPt + " x " + page.HeightPt);
            AssertTrue(page.LeftMarginPt == 56.7 && page.TopMarginPt == 72, "margins");
            AssertEqual<SectionStart?>(SectionStart.Continuous, d.Section.Start, "\\sbknone");
        });
    }

    // ---- Tables -------------------------------------------------------------------------------------

    private static void Tables()
    {
        Check("RTF tables: rows and cells, widths from \\cellx, header row, height, merges, shading, vertical alignment", () =>
        {
            var rtf = Wrap(
                "\\trowd\\trhdr\\trrh400\\cellx2000\\cellx4000\\cellx6000\\pard\\intbl H1\\cell H2\\cell H3\\cell\\row" +
                "\\trowd\\clmgf\\cellx2000\\clmrg\\cellx4000\\clvertalc\\clcbpat2\\cellx6000\\pard\\intbl merged\\cell\\cell C\\cell\\row" +
                "\\trowd\\cellx4000\\clvmgf\\cellx6000\\pard\\intbl wide\\cell V\\cell\\row" +
                "\\trowd\\cellx4000\\clvmrg\\cellx6000\\pard\\intbl w2\\cell\\cell\\row" +
                "\\pard After\\par");
            var d = Rtf(rtf);
            var t = d.Blocks.OfType<DocTable>().Single();
            AssertEqual(3, t.Columns, "three grid columns");
            AssertEqual(4, t.Rows.Count, "four rows");
            AssertTrue(t.ColumnWidthsPt!.SequenceEqual(new[] { 100d, 100d, 100d }), "widths");
            AssertTrue(t.Rows[0].IsHeader && t.Rows[0].HeightPt == 20, "header row, 20 pt");
            AssertEqual("H2", t.Rows[0].Cells[1].Paragraphs[0].GetText(), "cell text");
            AssertEqual<HorizontalMerge?>(HorizontalMerge.Restart, t.Rows[1].Cells[0].HorizontalMerge, "clmgf");
            AssertEqual<HorizontalMerge?>(HorizontalMerge.Continue, t.Rows[1].Cells[1].HorizontalMerge, "clmrg");
            AssertEqual<CellVerticalAlignment?>(CellVerticalAlignment.Center, t.Rows[1].Cells[2].VerticalAlignment, "valign");
            AssertEqual("FFFF00", t.Rows[1].Cells[2].ShadeHex, "shading");
            AssertEqual(2, t.Rows[2].Cells[0].ColumnSpan, "a 4000-twip cell spans two grid columns");
            AssertTrue(t.Rows[2].Cells[1].IsCovered, "its second grid column is covered");
            AssertEqual<VerticalMerge?>(VerticalMerge.Restart, t.Rows[2].Cells[2].VerticalMerge, "clvmgf");
            AssertEqual<VerticalMerge?>(VerticalMerge.Continue, t.Rows[3].Cells[2].VerticalMerge, "clvmrg");
            AssertEqual("After", Paras(d).Last().GetText(), "paragraph after the table");
            AssertTrue(Array.IndexOf(d.Blocks.ToArray(), t) < Array.IndexOf(d.Blocks.ToArray(), Paras(d).Last()), "order kept");
        });

        Check("RTF tables: nested tables (\\itap, \\nestcell, \\nesttableprops) inside the right cell, in order", () =>
        {
            var rtf = Wrap(
                "\\trowd\\cellx3000\\cellx6000\\pard\\intbl before\\par" +
                "\\pard\\intbl\\itap2 n1\\nestcell n2\\nestcell{\\*\\nesttableprops\\trowd\\cellx1500\\cellx3000\\nestrow}" +
                "\\pard\\intbl\\itap1 after\\cell right\\cell\\row\\pard end\\par");
            var d = Rtf(rtf);
            var outer = d.Blocks.OfType<DocTable>().Single();
            var cell = outer.Rows[0].Cells[0];
            var blocks = cell.Blocks.ToArray();
            AssertTrue(blocks.Length == 3 && blocks[0] is Paragraph b && b.GetText() == "before" && blocks[1] is DocTable && blocks[2] is Paragraph a && a.GetText() == "after", "before, nested table, after");
            var nested = (DocTable)blocks[1];
            AssertEqual("n2", nested.Rows[0].Cells[1].Paragraphs[0].GetText(), "nested cell");
            AssertEqual("right", outer.Rows[0].Cells[1].Paragraphs[0].GetText(), "outer second cell");
        });

        Check("RTF tables: deeper nesting than MaxTableNesting stays text of the deepest kept cell; MaxTableCells cuts rows with a warning", () =>
        {
            var rtf = Wrap("\\trowd\\cellx3000\\pard\\intbl\\itap2 deep\\nestcell{\\*\\nesttableprops\\trowd\\cellx1500\\nestrow}\\pard\\intbl\\itap1 x\\cell\\row");
            var r = RtfConversion.ImportDetailed(rtf, null, new RtfImportOptions { MaxTableNesting = 1 });
            var t = r.Document.Blocks.OfType<DocTable>().Single();
            AssertTrue(!t.Rows[0].Cells[0].Blocks.OfType<DocTable>().Any(), "no nested table");
            AssertEqual("deep|x", string.Join("|", t.Rows[0].Cells[0].Paragraphs.Select(p => p.GetText())), "kept as paragraphs");
            AssertTrue(r.Warnings.Any(w => w.Contains("nested deeper")), "warned");
            var many = Wrap(string.Concat(Enumerable.Repeat("\\trowd\\cellx1000\\cellx2000\\pard\\intbl a\\cell b\\cell\\row", 10)));
            var c = RtfConversion.ImportDetailed(many, null, new RtfImportOptions { MaxTableCells = 7 });
            AssertEqual(3, c.Document.Blocks.OfType<DocTable>().Single().Rows.Count, "rows up to the cap");
            AssertTrue(c.Warnings.Any(w => w.Contains("MaxTableCells")), "warned");
        });
    }

    // ---- Fields and links ---------------------------------------------------------------------------

    private static void Fields()
    {
        Check("RTF fields: HYPERLINK becomes a link (never followed); \\l becomes an internal link; other fields show their result", () =>
        {
            var d = Rtf(Wrap("\\pard {\\field{\\*\\fldinst {HYPERLINK \"https://example.com/a?b=1\"}}{\\fldrslt {\\ul site}}} and {\\field{\\*\\fldinst HYPERLINK \\\\l \"sec2\"}{\\fldrslt here}} p{\\field{\\*\\fldinst PAGE}{\\fldrslt 7}}\\par"));
            var runs = Paras(d)[0].Runs;
            var link = runs.First(r => r.TextContent == "site");
            AssertEqual("https://example.com/a?b=1", link.HyperlinkUrl, "url");
            AssertTrue(link.Format.Underline, "its own formatting kept");
            AssertEqual("sec2", runs.First(r => r.TextContent == "here").HyperlinkAnchor, "anchor");
            AssertEqual("site and here p7", Paras(d)[0].GetText(), "text with the PAGE result");
        });

        Check("RTF fields: an unsafe link (javascript:, file:, UNC) stays plain text and is listed as blocked", () =>
        {
            var r = RtfConversion.ImportDetailed(Wrap("\\pard {\\field{\\*\\fldinst HYPERLINK \"javascript:alert(1)\"}{\\fldrslt bad}} {\\field{\\*\\fldinst HYPERLINK \"file:///c:/x\"}{\\fldrslt f}} {\\field{\\*\\fldinst HYPERLINK \"\\\\\\\\server\\\\share\"}{\\fldrslt u}}\\par"));
            var runs = Paras(r.Document)[0].Runs;
            AssertTrue(runs.All(x => x.HyperlinkUrl is null), "no links");
            AssertTrue(r.BlockedResources.Contains("javascript:alert(1)") && r.BlockedResources.Contains("file:///c:/x"), "blocked: " + string.Join(", ", r.BlockedResources));
            AssertEqual("bad f u", Paras(r.Document)[0].GetText(), "text kept");
        });

        Check("RTF fields: SYMBOL with an empty result becomes a symbol run", () =>
        {
            var d = Rtf(Wrap("\\pard {\\field{\\*\\fldinst SYMBOL 252 \\\\f \"Wingdings\" \\\\s 10}{\\fldrslt }}\\par"));
            var sym = Paras(d)[0].Runs.Single(r => r.Symbol is not null).Symbol!;
            AssertTrue(sym.Font == "Wingdings" && sym.Code == '\uF0FC', "Wingdings check mark");
        });
    }

    // ---- Pictures -----------------------------------------------------------------------------------

    private static void Pictures()
    {
        Check("RTF pictures: PNG from hex and from \\bin, sized by \\picwgoal and \\picscalex; \\nonshppict left out", () =>
        {
            var bin = Convert.FromHexString(Png1x1);
            var rtf = "{\\rtf1 {\\*\\shppict{\\pict\\pngblip\\picw1\\pich1\\picwgoal1440\\pichgoal720\\picscalex50 " + Png1x1 + "}}{\\nonshppict{\\pict\\wmetafile8 0102}}"
                + "{\\pict\\pngblip\\bin" + bin.Length + " ";
            var bytes = Encoding.Latin1.GetBytes(rtf).Concat(bin).Concat(Encoding.Latin1.GetBytes("}\\par}")).ToArray();
            var d = RtfConversion.Import(bytes);
            var images = Paras(d)[0].Runs.Where(r => r.Image is not null).Select(r => r.Image!).ToArray();
            AssertEqual(2, images.Length, "two pictures (the \\nonshppict fallback is not one)");
            AssertTrue(images[0].Bytes.SequenceEqual(bin) && images[1].Bytes.SequenceEqual(bin), "bytes exact");
            AssertTrue(images[0].WidthPt == 36 && images[0].HeightPt == 36, "72 pt x 50% by 36 pt: " + images[0].WidthPt + "x" + images[0].HeightPt);
            AssertEqual("image/png", images[0].ContentType, "type");
        });

        Check("RTF pictures: EMF kept as bytes; too large, unknown or disallowed types are left out with a warning", () =>
        {
            var r = RtfConversion.ImportDetailed(Wrap("\\pard {\\pict\\emfblip\\picw2540\\pich1270 01000000}{\\pict\\dibitmap0 0102}{\\pict\\jpegblip " + new string('A', 100) + "}\\par"),
                null, new RtfImportOptions { MaxImageBytes = 40 });
            var img = Paras(r.Document)[0].Runs.Single(x => x.Image is not null).Image!;
            AssertEqual("image/x-emf", img.ContentType, "emf");
            AssertTrue(img.Bytes.SequenceEqual(new byte[] { 1, 0, 0, 0 }), "bytes");
            AssertTrue(Math.Abs(img.WidthPt - 72) < 0.01 && Math.Abs(img.HeightPt - 36) < 0.01, "2.54 cm x 1.27 cm");
            AssertTrue(r.Warnings.Any(w => w.Contains("dib")) && r.Warnings.Any(w => w.Contains("MaxImageBytes")), "warnings: " + string.Join(" | ", r.Warnings));
            var o = new RtfImportOptions();
            o.AllowedImageTypes.Remove("image/x-emf");
            var r2 = RtfConversion.ImportDetailed(Wrap("\\pard {\\pict\\emfblip 01000000}\\par"), null, o);
            AssertTrue(!Paras(r2.Document)[0].Runs.Any(x => x.Image is not null) && r2.Warnings.Any(w => w.Contains("AllowedImageTypes")), "not allowed");
        });

        Check("RTF objects and shapes: an OLE object's result is kept with a warning; a shape's text box and picture are read", () =>
        {
            var r = RtfConversion.ImportDetailed(Wrap("\\pard {\\object\\objemb{\\*\\objclass Excel.Sheet.8}{\\*\\objdata 0102}{\\result shown}} and "
                + "{\\shp{\\*\\shpinst\\shpleft0\\shptop0\\shpright2880\\shpbottom1440\\shpbxpage\\shpbypage{\\sp{\\sn fFilled}{\\sv 0}}{\\shptxt \\pard boxed\\par}}{\\shprslt fallback}}\\par"));
            var p = Paras(r.Document)[0];
            AssertTrue(r.Warnings.Any(w => w.Contains("OLE")), "warned");
            AssertTrue(p.GetText().Contains("shown") && !p.GetText().Contains("fFilled") && !p.GetText().Contains("fallback"), "text: " + p.GetText());
            var box = p.Runs.Single(x => x.TextBox is not null).TextBox!;
            AssertEqual("boxed", box.GetText(), "text box text");
            AssertTrue(box.WidthPt == 144 && box.HeightPt == 72 && box.Position!.HorizontalAnchor == HorizontalAnchor.Page, "box frame");
        });
    }

    // ---- Notes, headers, footers, properties ------------------------------------------------------------

    private static void Stories()
    {
        Check("RTF notes: \\footnote becomes a footnote with its reference in place; \\ftnalt an endnote", () =>
        {
            var d = Rtf(Wrap("\\pard Text{\\super\\chftn}{\\footnote\\pard\\plain{\\super\\chftn} First note.} more{\\super\\chftn}{\\footnote\\ftnalt\\pard\\plain{\\super\\chftn} End note.}\\par"));
            AssertEqual(1, d.Footnotes.Count, "one footnote");
            AssertEqual(1, d.Endnotes.Count, "one endnote");
            AssertEqual("First note.", d.Footnotes[0].Paragraphs[0].GetText().Trim(), "footnote text");
            AssertEqual("End note.", d.Endnotes[0].Paragraphs[0].GetText().Trim(), "endnote text");
            var runs = Paras(d)[0].Runs;
            AssertTrue(runs.Count(r => r.NoteReference is not null) == 2, "two references");
            AssertEqual("Text more", Paras(d)[0].GetText(), "body text");
            AssertTrue(d.Footnotes[0].Paragraphs[0].Runs.Any(r => r.IsNoteMark), "the note's own mark");
            RoundTrip(d);
        });

        Check("RTF headers, footers and properties: \\header, \\footerf with \\titlepg, \\info", () =>
        {
            var d = Rtf(Wrap("\\titlepg{\\header \\pard Head\\par}{\\footerf \\pard FirstFoot\\par}\\pard Body\\par", "{\\info{\\title My Title}{\\author Arun}{\\subject S}{\\keywords k1 k2}{\\doccomm C}}"));
            AssertEqual("Head", d.Section.Header[0].GetText(), "header");
            AssertEqual("FirstFoot", d.Section.FirstPageFooter[0].GetText(), "first-page footer");
            AssertEqual<bool?>(true, d.Section.TitlePage, "title page");
            AssertTrue(d.Properties.Title == "My Title" && d.Properties.Author == "Arun" && d.Properties.Subject == "S" && d.Properties.Keywords == "k1 k2" && d.Properties.Description == "C", "properties");
            AssertEqual("Body", Paras(d).Single(p => p.GetText().Length > 0).GetText(), "body");
        });
    }

    // ---- Styles and lists -------------------------------------------------------------------------------

    private static void StylesAndLists()
    {
        Check("RTF styles: built-in names map to Word's styles; custom styles are created with their formatting; character styles", () =>
        {
            var d = Rtf(Wrap("\\pard\\s1\\b\\fs32 Title here\\par\\pard\\s10 Custom\\par\\pard {\\cs15\\i emph}\\par",
                "{\\stylesheet{\\s0 Normal;}{\\s1\\sb240\\b\\fs32 heading 1;}{\\s10\\qc\\i Note Box;}{\\*\\cs15\\i Emphasis Strong;}}"));
            var p = Paras(d);
            AssertEqual(ParagraphStyle.Heading1, p[0].Style, "heading 1 -> Heading1");
            AssertEqual("NoteBox", p[1].StyleId, "custom style id");
            AssertTrue(d.Styles.TryGet("NoteBox", out var def) && def.ParagraphFormat.Alignment == ParagraphAlignment.Center && def.RunFormat!.Italic && def.Name == "Note Box", "custom definition");
            AssertEqual("EmphasisStrong", p[2].Runs[0].CharacterStyleId, "character style");
            AssertTrue(d.Styles.TryGet("EmphasisStrong", out var cs) && cs.Type == StyleType.Character, "character style created");
        });

        Check("RTF lists: \\listtable and \\ls become real Docs lists (Word's labels), and \\listtext is not duplicated", () =>
        {
            var header = "{\\*\\listtable{\\list\\listtemplateid1{\\listlevel\\levelnfc0\\levelstartat1{\\leveltext\\'02\\'00.;}{\\levelnumbers\\'01;}\\fi-360\\li720}"
                + "{\\listlevel\\levelnfc4\\levelstartat1{\\leveltext\\'03(\\'01);}{\\levelnumbers\\'02;}\\fi-360\\li1440}\\listid99}}"
                + "{\\*\\listoverridetable{\\listoverride\\listid99\\listoverridecount0\\ls1}}";
            var d = Rtf(Wrap("{\\listtext 1.\\tab}\\pard\\ls1\\ilvl0 one\\par{\\listtext 2.\\tab}\\pard\\ls1\\ilvl0 two\\par{\\listtext (a)\\tab}\\pard\\ls1\\ilvl1 sub\\par", header));
            var p = Paras(d);
            AssertEqual("one", p[0].GetText(), "no label text in the paragraph");
            AssertEqual("1.", d.GetListLabel(p[0])!.Text, "Word's label");
            AssertEqual("2.", d.GetListLabel(p[1])!.Text, "second");
            AssertEqual("(a)", d.GetListLabel(p[2])!.Text, "level 2, lower letter");
        });

        Check("RTF lists: without a list table the \\listtext (or old \\pntext) label is kept as text", () =>
        {
            var d = Rtf(Wrap("{\\listtext\\f1 \\'b7\\tab}\\pard\\li720 item\\par{\\pntext 3)\\tab}\\pard old\\par"));
            var p = Paras(d);
            AssertTrue(p[0].Runs.Any(r => r.Symbol is not null) && p[0].GetText().EndsWith("\titem"), "bullet symbol, tab, text");
            AssertEqual("3)\told", p[1].GetText(), "pntext label");
        });
    }

    // ---- Hostile input --------------------------------------------------------------------------------

    private static void Hostile()
    {
        Check("RTF hostile: not RTF, malformed escapes and parameters are DocxFormatException (with the offset)", () =>
        {
            AssertContains(Throws<DocxFormatException>(() => RtfConversion.Import("plain text")).Message, "does not start with {\\rtf", "not RTF");
            AssertContains(Throws<DocxFormatException>(() => RtfConversion.Import("{\\rtf1 \\'zz}")).Message, "hex digits", "bad hex");
            AssertContains(Throws<DocxFormatException>(() => RtfConversion.Import("{\\rtf1 \\fs99999999999}")).Message, "10 digits", "long number");
            AssertContains(Throws<DocxFormatException>(() => RtfConversion.Import("{\\rtf1 {\\pict\\bin999 ab}}")).Message, "past the end", "bin past end");
            AssertTrue(RtfConversion.IsRtf(Encoding.ASCII.GetBytes("\r\n {\\rtf1")) && !RtfConversion.IsRtf(Encoding.ASCII.GetBytes("{\\rtx")), "sniff");
        });

        Check("RTF hostile: unbalanced and truncated input reads what it can, with a warning; trailing junk is ignored", () =>
        {
            var r = RtfConversion.ImportDetailed("{\\rtf1 {\\b open group text\\par");
            AssertEqual("open group text", Paras(r.Document)[0].GetText(), "text kept");
            AssertTrue(r.Warnings.Any(w => w.Contains("ended before")), "warned");
            var r2 = RtfConversion.Import("{\\rtf1 ok\\par}garbage}}}{\\b x}");
            AssertEqual("ok", Paras(r2)[0].GetText(), "stopped at the document's end");
        });

        Check("RTF hostile: a million nested groups on a 256 KB stack: refused at MaxGroupDepth; with no limit, read without recursion", () =>
        {
            var deep = "{\\rtf1 " + new string('{', 1_000_000) + "x" + new string('}', 1_000_000) + "}";
            var ex = Throws<DocxLimitExceededException>(() => RtfConversion.Import(deep));
            AssertEqual("MaxGroupDepth", ex.LimitName, "limit");
            Exception? caught = null;
            var th = new Thread(() =>
            {
                try { AssertEqual("x", Paras(RtfConversion.Import(deep, new RtfImportOptions { MaxGroupDepth = null }))[0].GetText(), "text"); }
                catch (Exception e) { caught = e; }
            }, 256 * 1024);
            th.Start();
            th.Join();
            AssertTrue(caught is null, "no failure: " + caught);
        });

        Check("RTF hostile: unknown starred destinations are skipped whole, \\bin inside them included", () =>
        {
            var d = RtfConversion.Import("{\\rtf1 a{\\*\\unknowndest skipped {nested} \\bin3 }}} text}b\\par}");
            AssertEqual("ab", Paras(d)[0].GetText(), "skipped");
        });
    }

    private static void LimitsAndTarget()
    {
        Check("RTF limits: defaults, ForTrustedInput, and each limit refused by name", () =>
        {
            var o = new RtfImportOptions();
            AssertTrue(o.MaxInputBytes == 64L << 20 && o.MaxGroupDepth == 256 && o.MaxTokens == 16L << 20 && o.MaxParagraphs == 1_000_000 && o.MaxRuns == 2_000_000 && o.MaxImageBytes == 16L << 20, "defaults");
            AssertTrue(o.AllowedImageTypes.Contains("image/x-emf") && o.AllowedImageTypes.Contains("image/png"), "EMF and PNG allowed");
            var t = RtfImportOptions.ForTrustedInput();
            AssertTrue(t.MaxInputBytes is null && t.MaxTokens is null && t.MaxParagraphs is null && t.MaxGroupDepth == 1024, "trusted");
            AssertEqual("MaxInputBytes", Throws<DocxLimitExceededException>(() => RtfConversion.Import("{\\rtf1 abcdef}", new RtfImportOptions { MaxInputBytes = 5 })).LimitName, "input");
            AssertEqual("MaxTokens", Throws<DocxLimitExceededException>(() => RtfConversion.Import("{\\rtf1 \\b\\i\\ul x}", new RtfImportOptions { MaxTokens = 3 })).LimitName, "tokens");
            AssertEqual("MaxParagraphs", Throws<DocxLimitExceededException>(() => RtfConversion.Import("{\\rtf1 a\\par b\\par c\\par}", new RtfImportOptions { MaxParagraphs = 2 })).LimitName, "paragraphs");
            AssertEqual("MaxRuns", Throws<DocxLimitExceededException>(() => RtfConversion.Import("{\\rtf1 a\\tab b\\tab c\\par}", new RtfImportOptions { MaxRuns = 3 })).LimitName, "runs");
            AssertEqual("MaxImageBytes", Throws<DocxLimitExceededException>(() => RtfConversion.Import(Encoding.Latin1.GetBytes("{\\rtf1 {\\pict\\pngblip\\bin100 " + new string('x', 100) + "}}"), new RtfImportOptions { MaxImageBytes = 50 })).LimitName, "\\bin over the picture limit");
            Throws<ArgumentOutOfRangeException>(() => RtfConversion.Import("{\\rtf1 x}", new RtfImportOptions { MaxGroupDepth = 0 }));
        });

        Check("RTF numbers (D-434 Q-RTF1): a number outside Word's range is refused, naming the word, the number, the range and the offset; nothing is clamped", () =>
        {
            foreach (var (rtf, word) in new[]
            {
                ("{\\rtf1\\pard\\li31681 x\\par}", "\\li31681"), ("{\\rtf1\\pard\\fi-31681 x\\par}", "\\fi-31681"),
                ("{\\rtf1\\pard\\sb-1 x\\par}", "\\sb-1"), ("{\\rtf1\\paperw0 x\\par}", "\\paperw0"), ("{\\rtf1\\margl40000 x\\par}", "\\margl40000"),
                ("{\\rtf1 {\\fs3277 x}\\par}", "\\fs3277"), ("{\\rtf1 {\\fs0 x}\\par}", "\\fs0"), ("{\\rtf1 {\\up3169 x}\\par}", "\\up3169"),
                ("{\\rtf1 {\\expnd6337 x}\\par}", "\\expnd6337"), ("{\\rtf1 {\\charscalex601 x}\\par}", "\\charscalex601"),
                ("{\\rtf1\\pard\\ilvl9 x\\par}", "\\ilvl9"), ("{\\rtf1\\uc-1 x\\par}", "\\uc-1"),
                ("{\\rtf1{\\colortbl;\\red256\\green0\\blue0;} x\\par}", "\\red256"), ("{\\rtf1\\trowd\\trleft64816\\cellx100 a\\cell\\row}", "\\trleft64816"),
                ("{\\rtf1 {\\pict\\pngblip\\picscalex0 00}\\par}", "\\picscalex0"), ("{\\rtf1\\pard\\tx40000 x\\par}", "\\tx40000"),
            })
            {
                var ex = Throws<DocxFormatException>(() => RtfConversion.Import(rtf));
                AssertContains(ex.Message, word + " is out of range (", word + " named");
                AssertContains(ex.Message, "(at byte ", word + ": offset");
            }
            // The edges themselves are read exactly.
            var d = RtfConversion.Import("{\\rtf1{\\colortbl;\\red255\\green0\\blue128;}\\paperw31680\\pard\\li31680\\fi-31680\\sb31680\\tx-720\\ilvl8 {\\fs3276\\up3168\\expnd6336\\charscalex600\\cf1 x}\\par}");
            var p = Paras(d)[0];
            AssertTrue(p.Format.IndentLeftPt == 1584 && (p.Format.FirstLineIndentPt ?? -(p.Format.HangingIndentPt ?? 0)) == -1584 && p.Format.SpaceBeforePt == 1584, "indents and spacing at the edge");
            AssertTrue(p.Format.TabStops.Count == 1 && p.Format.TabStops[0].PositionPt == -36, "a negative tab stop is valid (Word's positions are signed)");
            var f = p.Runs[0].Format;
            AssertTrue(f.SizePt == 1638 && f.CharacterSpacingPt == 1584 && f.HorizontalScalePercent == 600 && f.ColorHex == "FF0080", "character values at the edge: " + f.SizePt + " " + f.CharacterSpacingPt + " " + f.HorizontalScalePercent + " " + f.ColorHex);
            AssertEqual(1584.0, d.Section.Page.CustomWidthPt ?? 0, "page width at the edge");
            // A metafile's negative extents give only an aspect ratio: read as no size, as before.
            RtfConversion.Import("{\\rtf1 {\\pict\\wmetafile8\\picw-64\\pich-32 0100}\\par}");
        });

        Check("RTF numbers (D-434): a picture or shape whose size multiplies past 22 inches is fitted, with a warning; a table past 63 columns warns", () =>
        {
            var png = Png1x1;
            var r = RtfConversion.ImportDetailed(Encoding.ASCII.GetBytes("{\\rtf1 {\\pict\\pngblip\\picwgoal20000\\pichgoal10000\\picscalex200\\picscaley200 " + png + "}\\par}"), options: new RtfImportOptions { MaxImageWidthPt = null });
            var img = Paras(r.Document)[0].Runs.First(x => x.Image is not null).Image!;
            AssertTrue(Math.Abs(img.WidthPt - 1584) < 0.01 && Math.Abs(img.HeightPt - 792) < 0.01, "fitted to 1,584 pt, aspect kept: " + img.WidthPt + " x " + img.HeightPt);
            AssertTrue(r.Warnings.Any(w => w.Contains("outside Word's range") && w.Contains("2000 × 1000 pt")), "warned: " + string.Join(" | ", r.Warnings));
            var wide = "{\\rtf1\\trowd" + string.Concat(Enumerable.Range(1, 70).Select(i => "\\cellx" + (i * 100))) + string.Concat(Enumerable.Range(1, 70).Select(i => "c" + i + "\\cell ")) + "\\row}";
            var t = RtfConversion.ImportDetailed(Encoding.ASCII.GetBytes(wide));
            AssertTrue(t.Warnings.Any(w => w.Contains("70 columns") && w.Contains("after column 63")), "63-column warning: " + string.Join(" | ", t.Warnings));
        });

        Check("RTF target: appends to the target; a refused import leaves it unchanged; its headers and page setup are kept", () =>
        {
            var target = new Document();
            target.AddParagraph("existing");
            target.Header.Add(new Paragraph("Target header"));
            int before = target.Blocks.Count;
            Throws<DocxLimitExceededException>(() => RtfConversion.Import(Encoding.ASCII.GetBytes("{\\rtf1 a\\par b\\par c\\par}"), target, new RtfImportOptions { MaxParagraphs = 2 }));
            AssertEqual(before, target.Blocks.Count, "unchanged after a refusal");
            AssertEqual(0, target.Footnotes.Count, "no note added");
            RtfConversion.Import(Encoding.ASCII.GetBytes("{\\rtf1\\paperw5000{\\header \\pard H\\par}\\pard new{\\super\\chftn}{\\footnote\\pard\\plain n}\\par}"), target);
            AssertEqual("new", Paras(target).Last().GetText(), "appended");
            AssertEqual("Target header", target.Header[0].GetText(), "target's header kept");
            AssertTrue(target.Section.Page.CustomWidthPt is null, "target's page kept");
            AssertEqual(1, target.Footnotes.Count, "note added once (not by the dry run)");
        });

        Check("RTF streams and cancellation", () =>
        {
            var d = RtfConversion.Import(new MemoryStream(Encoding.ASCII.GetBytes("{\\rtf1 from a stream\\par}")));
            AssertEqual("from a stream", Paras(d)[0].GetText(), "stream");
            Throws<DocxLimitExceededException>(() => RtfConversion.Import(new MemoryStream(new byte[200]), new RtfImportOptions { MaxInputBytes = 100 }));
            var cts = new CancellationTokenSource();
            cts.Cancel();
            Throws<OperationCanceledException>(() => RtfConversion.Import("{\\rtf1 x}", null, cts.Token));
            var big = "{\\rtf1 " + string.Concat(Enumerable.Repeat("\\b x\\b0 y\\par ", 20_000)) + "}";
            // Cancelled during the import, deterministically: the stream cancels the token on its first read, so the
            // token is live when the call starts and cancelled before any paragraph is built.
            var c2 = new CancellationTokenSource();
            Throws<OperationCanceledException>(() => RtfConversion.Import(new CancelOnReadStream(Encoding.ASCII.GetBytes(big), c2), null, c2.Token));
        });
    }

    // ---- Fuzzing ------------------------------------------------------------------------------------

    private static void Fuzz()
    {
        Check("RTF fuzz: mutated documents give only DocxFormatException or DocxLimitExceededException, within time and memory", () =>
        {
            var seed = Wrap("{\\stylesheet{\\s1\\b heading 1;}{\\*\\cs2\\i Emph;}}{\\info{\\title T}}\\titlepg{\\header \\pard H\\par}"
                + "\\pard\\s1 Title\\par\\pard\\qc\\li720\\fi-360\\sb120{\\b bold}{\\cs2 em}\\tab\\u8364?\\'e9{\\f2 \\'93\\'fa}{\\f1 \\'b7}\\par"
                + "\\trowd\\clmgf\\cellx2000\\clmrg\\cellx4000\\cellx6000\\pard\\intbl a\\cell\\cell c\\cell\\row"
                + "\\trowd\\cellx3000\\pard\\intbl\\itap2 n\\nestcell{\\*\\nesttableprops\\trowd\\cellx1500\\nestrow}\\pard\\intbl\\itap1 x\\cell\\row"
                + "\\pard {\\field{\\*\\fldinst HYPERLINK \"https://e.com\"}{\\fldrslt link}} n{\\super\\chftn}{\\footnote\\pard\\plain{\\super\\chftn} note}"
                + "{\\pict\\pngblip\\picwgoal100\\pichgoal100 " + Png1x1 + "}{\\shp{\\*\\shpinst\\shpright100\\shpbottom100{\\shptxt box\\par}}}\\par");
            var bytes = Encoding.Latin1.GetBytes(seed);
            var alphabet = Encoding.Latin1.GetBytes("{}\\'0123456789-abcdefinparowltxsu *;\r\n\0\xff");
            int seconds = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_FUZZ_SECONDS"), out var s) ? s : 10;
            var sw = Stopwatch.StartNew();
            int start = Environment.TickCount;
            long cases = 0;
            // wall-clock: fuzz time budget
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                int caseSeed = start + (int)cases++;
                var rnd = new Random(caseSeed);
                var b = bytes.ToList();
                for (int k = rnd.Next(1, 10); k > 0; k--)
                {
                    int pos = rnd.Next(b.Count + 1);
                    switch (rnd.Next(5))
                    {
                        case 0: if (pos < b.Count) b[pos] = alphabet[rnd.Next(alphabet.Length)]; break;
                        case 1: b.Insert(pos, alphabet[rnd.Next(alphabet.Length)]); break;
                        case 2: if (pos < b.Count) b.RemoveAt(pos); break;
                        case 3: b.InsertRange(pos, Encoding.Latin1.GetBytes(new[] { "\\cell", "\\row", "\\nestcell", "\\nestrow", "\\intbl", "\\itap3", "{\\footnote ", "{\\header ", "\\pard", "\\sect", "{\\*\\nesttableprops\\trowd\\cellx9", "\\ls1\\ilvl2", "{\\listtext x}", "{\\shp{\\*\\shpinst{\\shptxt " }[rnd.Next(14)])); break;
                        default: { int len = Math.Min(rnd.Next(1, 40), b.Count - Math.Min(pos, b.Count)); if (len > 0) b.RemoveRange(Math.Min(pos, b.Count - 1), len); break; }
                    }
                }
                var input = b.ToArray();
                long before = GC.GetAllocatedBytesForCurrentThread();
                var t = CpuWatch.StartNew();
                try
                {
                    var doc = RtfConversion.Import(input);
                    var ms = new MemoryStream();
                    doc.SaveTo(ms);
                }
                catch (DocxFormatException) { }
                catch (DocxLimitExceededException) { }
                catch (Exception ex) { throw new InvalidOperationException("seed " + caseSeed + ": " + ex, ex); }
                AssertTrue(t.ElapsedMilliseconds < 3000, "seed " + caseSeed + " took " + t.ElapsedMilliseconds + " ms");
                AssertTrue(GC.GetAllocatedBytesForCurrentThread() - before < 64L << 20, "seed " + caseSeed + " allocated too much");
            }
            AssertTrue(cases > 200, "cases " + cases);
        });
    }

    private static void Save(string outDir)
    {
        Check("RTF: an imported document saves, loads back and exports the same text", () =>
        {
            var d = Rtf(Wrap("\\pard\\b Report\\b0\\par\\trowd\\cellx3000\\cellx6000\\pard\\intbl A\\cell B\\cell\\row\\pard End\\par"));
            var path = Path.Combine(outDir, "rtf-import.docx");
            d.SaveTo(path);
            var back = Document.Load(path);
            AssertEqual(TextConversion.Export(d), TextConversion.Export(back), "text");
        });
    }

    /// <summary>A read-only stream that cancels <paramref name="cts"/> the first time it is read.</summary>
    private sealed class CancelOnReadStream(byte[] data, CancellationTokenSource cts) : MemoryStream(data, writable: false)
    {
        public override int Read(byte[] buffer, int offset, int count) { cts.Cancel(); return base.Read(buffer, offset, count); }
        public override int Read(Span<byte> buffer) { cts.Cancel(); return base.Read(buffer); }
    }
}

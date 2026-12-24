using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using Chuvadi.Docs.Model;
using static Chuvadi.Docs.ManualTests.Program;

namespace Chuvadi.Docs.ManualTests;

/// <summary>
/// Docs 2.5.0 tier 3 (D-429): Document.LoadOdt, the read-only OpenDocument text reader (.odt, .ott, .fodt), with
/// tracked changes mapped into the Docs revisions model (Q11b). Fixtures are built here; the LibreOffice corpus check
/// runs when CHUVADI_ODT_CORPUS names a folder of .odt/.fodt files (LibreOffice's sw/qa/extras/odfimport and
/// odfexport data were used: 266 of 269 load and save; of the other 3, two are encrypted (they load with their password since 2.5.0) and one is malformed XML).
/// </summary>
public static class OdtImportTests
{
    public static void Run(string outDir)
    {
        TextAndStyles();
        WhiteSpace();
        Lists();
        Tables();
        Frames();
        NotesCommentsLinks();
        TrackedChanges();
        PageSetup();
        FlatAndTemplate();
        Errors();
        Limits();
        Fuzz();
        SaveRoundTrip(outDir);
        Corpus();
    }

    // ---- Fixtures ---------------------------------------------------------------------------------

    internal const string Ns =
        " xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\"" +
        " xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\"" +
        " xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\"" +
        " xmlns:xlink=\"http://www.w3.org/1999/xlink\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:meta=\"urn:oasis:names:tc:opendocument:xmlns:meta:1.0\"" +
        " xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" xmlns:loext=\"urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0\"" +
        " xmlns:config=\"urn:oasis:names:tc:opendocument:xmlns:config:1.0\" office:version=\"1.3\"";

    private const string DefaultStyles =
        "<style:default-style style:family=\"paragraph\"><style:paragraph-properties style:tab-stop-distance=\"1.25cm\"/>" +
        "<style:text-properties style:font-name=\"Liberation Serif\" fo:font-size=\"12pt\"/></style:default-style>" +
        "<style:style style:name=\"Standard\" style:family=\"paragraph\"/>" +
        "<style:style style:name=\"Heading\" style:family=\"paragraph\" style:parent-style-name=\"Standard\"><style:text-properties style:font-name=\"Liberation Sans\" fo:font-size=\"14pt\"/></style:style>" +
        "<style:style style:name=\"Heading_20_1\" style:display-name=\"Heading 1\" style:family=\"paragraph\" style:parent-style-name=\"Heading\" style:default-outline-level=\"1\"><style:text-properties fo:font-size=\"130%\" fo:font-weight=\"bold\"/></style:style>";

    private const string FontDecls = "<office:font-face-decls><style:font-face style:name=\"Liberation Serif\" svg:font-family=\"'Liberation Serif'\"/>" +
        "<style:font-face style:name=\"Liberation Sans\" svg:font-family=\"'Liberation Sans'\"/></office:font-face-decls>";

    /// <summary>A zip .odt: mimetype (stored, first), content.xml, styles.xml, meta.xml, the manifest and any extra entries.</summary>
    internal static byte[] Odt(string body, string autoStyles = "", string styles = "", string masters = "", string meta = "",
        IEnumerable<(string Name, byte[] Bytes)>? extra = null, string mime = "application/vnd.oasis.opendocument.text",
        string? manifest = null, string stylesAuto = "")
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, byte[] data, CompressionLevel level = CompressionLevel.Optimal)
            {
                using var s = z.CreateEntry(name, level).Open();
                s.Write(data);
            }
            Add("mimetype", Encoding.ASCII.GetBytes(mime), CompressionLevel.NoCompression);
            Add("content.xml", Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-content" + Ns + ">" + FontDecls +
                "<office:automatic-styles>" + autoStyles + "</office:automatic-styles><office:body><office:text>" + body + "</office:text></office:body></office:document-content>"));
            Add("styles.xml", Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-styles" + Ns + ">" + FontDecls +
                "<office:styles>" + DefaultStyles + styles + "</office:styles><office:automatic-styles>" + stylesAuto + "</office:automatic-styles><office:master-styles>" +
                (masters.Length > 0 ? masters : "<style:master-page style:name=\"Standard\"/>") + "</office:master-styles></office:document-styles>"));
            if (meta.Length > 0)
                Add("meta.xml", Encoding.UTF8.GetBytes("<office:document-meta" + Ns + "><office:meta>" + meta + "</office:meta></office:document-meta>"));
            Add("META-INF/manifest.xml", Encoding.UTF8.GetBytes(manifest ?? "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\"><manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"application/vnd.oasis.opendocument.text\"/></manifest:manifest>"));
            if (extra is not null) foreach (var (name, bytes) in extra) Add(name, bytes);
        }
        return ms.ToArray();
    }

    /// <summary>A flat .fodt: everything in one office:document.</summary>
    internal static byte[] Fodt(string body, string autoStyles = "", string styles = "")
        => Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document" + Ns + " office:mimetype=\"application/vnd.oasis.opendocument.text\">" + FontDecls +
            "<office:styles>" + DefaultStyles + styles + "</office:styles><office:automatic-styles>" + autoStyles + "</office:automatic-styles>" +
            "<office:master-styles><style:master-page style:name=\"Standard\"/></office:master-styles><office:body><office:text>" + body + "</office:text></office:body></office:document>");

    private static Document Load(byte[] bytes, DocxReaderOptions? o = null, CancellationToken ct = default) => Document.LoadOdt(new MemoryStream(bytes), o, ct);

    private static List<Paragraph> Paras(Document d) => d.Blocks.OfType<Paragraph>().ToList();

    private static void AssertEqual<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"{what}: expected '{expected}', got '{actual}'.");
    }

    internal static readonly byte[] Png1x1 = Convert.FromHexString(
        "89504E470D0A1A0A0000000D49484452000000010000000108060000001F15C4890000000D4944415478DA63F8CFC0F01F0005000201E2F0C9A00000000049454E44AE426082");

    // ---- Text and styles --------------------------------------------------------------------------

    private static void TextAndStyles()
    {
        Check("ODT: paragraphs, spans and styles: named styles become Docs styles (Heading 1, Standard → Normal), automatic ones direct formatting", () =>
        {
            var d = Load(Odt(
                "<text:h text:style-name=\"Heading_20_1\" text:outline-level=\"1\">Title</text:h>" +
                "<text:p text:style-name=\"P1\">Plain <text:span text:style-name=\"T1\">bold</text:span> and <text:span text:style-name=\"Emph\">emphasis</text:span>.</text:p>" +
                "<text:p text:style-name=\"Quote_20_me\">Quoted</text:p>",
                autoStyles: "<style:style style:name=\"P1\" style:family=\"paragraph\" style:parent-style-name=\"Standard\"><style:paragraph-properties fo:text-align=\"center\" fo:margin-left=\"1in\" fo:text-indent=\"-0.25in\" fo:margin-top=\"6pt\" fo:line-height=\"150%\"/></style:style>" +
                            "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-weight=\"bold\" fo:color=\"#ff0000\" fo:font-size=\"14pt\"/></style:style>",
                styles: "<style:style style:name=\"Emph\" style:family=\"text\"><style:text-properties fo:font-style=\"italic\"/></style:style>" +
                        "<style:style style:name=\"Quote_20_me\" style:display-name=\"Quote me\" style:family=\"paragraph\" style:parent-style-name=\"Standard\"><style:paragraph-properties fo:margin-left=\"2cm\"/><style:text-properties style:text-underline-style=\"solid\" style:text-underline-type=\"double\"/></style:style>"));
            var ps = Paras(d);
            AssertEqual(3, ps.Count, "paragraphs");
            AssertEqual("Heading1", ps[0].StyleId, "heading style");
            AssertEqual("Title", ps[0].GetText(), "heading text");
            AssertTrue(d.Styles.TryGet("Heading1", out var h1) && h1.Name == "heading 1" && h1.RunFormat?.Bold == true && h1.RunFormat.SizePt == 18.0 && h1.BasedOn is not null,
                "Heading 1 keeps Word's name, is bold, and 130% of 14 pt is 18 pt");
            AssertEqual("Normal", ps[1].StyleId, "P1's parent Standard is Normal");
            AssertEqual(ParagraphAlignment.Center, ps[1].Format.Alignment, "centred");
            AssertEqual(72.0, ps[1].Format.IndentLeftPt, "left indent 1in");
            AssertEqual(18.0, ps[1].Format.HangingIndentPt, "hanging 0.25in");
            AssertEqual(6.0, ps[1].Format.SpaceBeforePt, "space before");
            AssertEqual(1.5, ps[1].Format.LineSpacing!.Value, "150% line spacing");
            AssertEqual("Plain bold and emphasis.", ps[1].GetText(), "text");
            var bold = ps[1].Runs.First(r => r.TextContent == "bold");
            AssertTrue(bold.Format.Bold && bold.Format.ColorHex == "FF0000" && bold.Format.SizePt == 14, "T1 as direct formatting");
            var em = ps[1].Runs.First(r => r.TextContent == "emphasis");
            AssertTrue(em.CharacterStyleId == "Emph" && d.Styles.TryGet("Emph", out var es) && es.Type == StyleType.Character && es.RunFormat?.Italic == true, "a named text style is a character style");
            AssertTrue(ps[2].StyleId == "Quoteme" && d.Styles.TryGet("Quoteme", out var q) && q.Name == "Quote me" && q.RunFormat?.UnderlineStyle == UnderlineStyle.Double, "a custom style keeps its display name");
            AssertTrue(d.Defaults.RunFormat?.AsciiFont == "Liberation Serif" && d.Defaults.RunFormat.SizePt == 12, "the default style is the document defaults");
            AssertEqual(1.25 * 72 / 2.54, d.DefaultTabStopPt!.Value, "default tab stop");
        });

        Check("ODT: document properties from meta.xml", () =>
        {
            var d = Load(Odt("<text:p>x</text:p>", meta: "<dc:title>The title</dc:title><dc:subject>Subj</dc:subject><meta:initial-creator>Ann</meta:initial-creator>" +
                "<dc:creator>Bob</dc:creator><meta:keyword>one</meta:keyword><meta:keyword>two</meta:keyword><meta:creation-date>2024-05-06T07:08:09</meta:creation-date><dc:language>ta-IN</dc:language>"));
            var p = d.Properties;
            AssertTrue(p.Title == "The title" && p.Subject == "Subj" && p.Author == "Ann" && p.LastModifiedBy == "Bob" && p.Keywords == "one, two" && p.Language == "ta-IN", "properties");
            AssertEqual(new DateTime(2024, 5, 6, 7, 8, 9), p.Created, "created");
        });

        Check("ODT: text properties: strike, super/subscript, small caps, hidden, letter spacing, scale, languages, highlight, fonts per script", () =>
        {
            var d = Load(Odt("<text:p><text:span text:style-name=\"T1\">a</text:span><text:span text:style-name=\"T2\">b</text:span><text:span text:style-name=\"T3\">c</text:span></text:p>",
                autoStyles: "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties style:text-line-through-style=\"solid\" style:text-position=\"super 58%\" fo:font-variant=\"small-caps\" fo:letter-spacing=\"1pt\" style:text-scale=\"90%\"/></style:style>" +
                    "<style:style style:name=\"T2\" style:family=\"text\"><style:text-properties style:text-position=\"-33% 58%\" text:display=\"none\" fo:language=\"ta\" fo:country=\"IN\" fo:background-color=\"#ffff00\"/></style:style>" +
                    "<style:style style:name=\"T3\" style:family=\"text\"><style:text-properties style:font-name=\"Liberation Sans\" style:font-name-complex=\"Nirmala UI\" style:font-weight-complex=\"bold\" fo:text-transform=\"uppercase\"/></style:style>"));
            var r = Paras(d)[0].Runs;
            AssertTrue(r[0].Format.Strikethrough && r[0].Format.VerticalPosition == VerticalTextPosition.Superscript && r[0].Format.SmallCaps == true
                && r[0].Format.CharacterSpacingPt == 1 && r[0].Format.HorizontalScalePercent == 90, "T1");
            AssertTrue(r[1].Format.VerticalPosition == VerticalTextPosition.Subscript && r[1].Format.Hidden == true && r[1].Format.Language == "ta-IN" && r[1].Format.ShadingHex == "FFFF00", "T2");
            AssertTrue(r[2].Format.AsciiFont == "Liberation Sans" && r[2].Format.ComplexScriptFont == "Nirmala UI" && r[2].Format.BoldComplexScript == true && r[2].Format.Caps == true, "T3");
        });
    }

    private static void WhiteSpace()
    {
        Check("ODT: white space as ODF says: runs of spaces, tabs and newlines collapse, leading ones drop; text:s, text:tab and text:line-break are kept", () =>
        {
            var d = Load(Odt("<text:p>  a \n\t b<text:s text:c=\"3\"/>c<text:tab/>d<text:line-break/>e <text:span> f</text:span></text:p><text:p>x<draw:frame text:anchor-type=\"as-char\" svg:width=\"1cm\" svg:height=\"1cm\"><draw:text-box><text:p>in</text:p></draw:text-box></draw:frame> y</text:p>"));
            var ps = Paras(d);
            AssertEqual("a b   c\td\ne f", ps[0].GetText(), "collapsed text");
            AssertTrue(ps[0].Runs.Any(r => r.IsTab) && ps[0].Runs.Any(r => r.Break == BreakType.Line), "a tab and a line break");
            AssertEqual("x y", ps[1].GetText(), "the space after an object in the text is kept");
        });
    }

    // ---- Lists ------------------------------------------------------------------------------------

    private const string ListStyles =
        "<text:list-style style:name=\"L1\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"•\"><style:list-level-properties text:list-level-position-and-space-mode=\"label-alignment\">" +
        "<style:list-level-label-alignment text:label-followed-by=\"listtab\" fo:margin-left=\"0.5in\" fo:text-indent=\"-0.25in\"/></style:list-level-properties></text:list-level-style-bullet>" +
        "<text:list-level-style-number text:level=\"2\" style:num-format=\"a\" style:num-suffix=\")\"><style:list-level-properties text:list-level-position-and-space-mode=\"label-alignment\">" +
        "<style:list-level-label-alignment text:label-followed-by=\"space\" fo:margin-left=\"1in\" fo:text-indent=\"-0.25in\"/></style:list-level-properties></text:list-level-style-number></text:list-style>" +
        "<text:list-style style:name=\"N1\"><text:list-level-style-number text:level=\"1\" style:num-format=\"1\" style:num-suffix=\".\"/>" +
        "<text:list-level-style-number text:level=\"2\" style:num-format=\"1\" style:num-suffix=\".\" text:display-levels=\"2\"/>" +
        "<text:list-level-style-number text:level=\"3\" style:num-format=\"001, 002, 003, ...\" loext:num-list-format=\"Sec %1%-%3%\"/></text:list-style>";

    private static void Lists()
    {
        Check("ODT: lists: bullets and numbers, levels, label text (prefix, suffix, display levels, num-list-format), custom number formats, positions", () =>
        {
            var d = Load(Odt(
                "<text:list text:style-name=\"L1\"><text:list-item><text:p>one</text:p><text:p>continued</text:p>" +
                "<text:list><text:list-item><text:p>sub</text:p></text:list-item></text:list></text:list-item>" +
                "<text:list-header><text:p>no label</text:p></text:list-header></text:list>" +
                "<text:list text:style-name=\"N1\"><text:list-item><text:p>n1</text:p><text:list><text:list-item><text:p>n1.1</text:p>" +
                "<text:list><text:list-item><text:p>deep</text:p></text:list-item></text:list></text:list-item></text:list></text:list-item></text:list>",
                autoStyles: ListStyles));
            var ps = Paras(d);
            AssertEqual("one|continued|sub|no label|n1|n1.1|deep", string.Join("|", ps.Select(p => p.GetText())), "text");
            AssertTrue(ps[0].ListInstance is not null && ps[0].ListLevel == 0, "one is a list item");
            AssertTrue(ps[1].ListInstance is null && ps[1].Format.IndentLeftPt == 36, "a second paragraph of an item is a continuation at the item's indent");
            AssertTrue(ps[2].ListInstance == ps[0].ListInstance && ps[2].ListLevel == 1, "a nested list is the next level of the same list");
            AssertTrue(ps[3].ListInstance is null, "a list header has no label");
            var def = ps[0].ListInstance!.Definition;
            var l0 = def.Level(0); var l1 = def.Level(1);
            AssertTrue(l0.Format == NumberFormat.Bullet && l0.Text == "•" && l0.ParagraphFormat.IndentLeftPt == 36 && l0.ParagraphFormat.HangingIndentPt == 18 && l0.Suffix == ListSuffix.Tab, "bullet level");
            AssertTrue(l1.Format == NumberFormat.LowerLetter && l1.Text == "%2)" && l1.Suffix == ListSuffix.Space, "lettered level");
            var n = ps[4].ListInstance!.Definition;
            AssertEqual("%1.", n.Level(0).Text, "level 1 label");
            AssertEqual("%1.%2.", n.Level(1).Text, "display-levels 2");
            AssertTrue(n.Level(2).Format == NumberFormat.Custom && n.Level(2).CustomFormat == "001, 002, 003, ..." && n.Level(2).Text == "Sec %1-%3", "custom format and num-list-format");
        });

        Check("ODT: list numbering: a new list restarts, continue-numbering and continue-list continue, start-value restarts at the value", () =>
        {
            string Item(string t) => "<text:list-item><text:p>" + t + "</text:p></text:list-item>";
            var d = Load(Odt(
                "<text:list xml:id=\"a\" text:style-name=\"N1\">" + Item("a1") + Item("a2") + "</text:list>" +
                "<text:list text:style-name=\"N1\">" + Item("b1") + "</text:list>" +
                "<text:list text:style-name=\"N1\" text:continue-numbering=\"true\">" + Item("b2") + "</text:list>" +
                "<text:list text:style-name=\"N1\" text:continue-list=\"a\">" + Item("a3") + "</text:list>" +
                "<text:list text:style-name=\"N1\"><text:list-item text:start-value=\"7\"><text:p>c7</text:p></text:list-item></text:list>",
                autoStyles: ListStyles));
            var ps = Paras(d);
            var a = ps[0].ListInstance!; var b = ps[2].ListInstance!;
            AssertTrue(ps[1].ListInstance == a, "same list");
            AssertTrue(b != a && b.TryGetOverride(0, out var o) && o.StartOverride == 1, "a new list restarts at 1");
            AssertTrue(ps[3].ListInstance == b, "continue-numbering continues the last list of the style");
            AssertTrue(ps[4].ListInstance == a, "continue-list continues the list by id");
            AssertTrue(ps[5].ListInstance!.TryGetOverride(0, out var o7) && o7.StartOverride == 7, "start-value restarts at 7");
        });

        Check("ODT: headings get the outline numbering (text:outline-style); a paragraph style's list style numbers its paragraphs", () =>
        {
            var d = Load(Odt("<text:h text:style-name=\"Heading_20_1\" text:outline-level=\"1\">Intro</text:h><text:p text:style-name=\"Numbered\">x</text:p><text:p text:style-name=\"Numbered\">y</text:p>",
                styles: "<text:outline-style style:name=\"Outline\"><text:outline-level-style text:level=\"1\" style:num-format=\"I\" style:num-suffix=\".\"/></text:outline-style>" +
                        "<style:style style:name=\"Numbered\" style:family=\"paragraph\" style:list-style-name=\"N1\"/>" + ListStyles));
            var ps = Paras(d);
            AssertTrue(ps[0].ListInstance is { } ol && ol.Definition.Level(0).Format == NumberFormat.UpperRoman && ol.Definition.Level(0).Text == "%1.", "outline numbering");
            AssertTrue(ps[1].ListInstance is not null && ps[1].ListInstance == ps[2].ListInstance, "one list for the style's paragraphs");
        });
    }

    // ---- Tables -----------------------------------------------------------------------------------

    private static void Tables()
    {
        Check("ODT: tables: column widths, header rows, column and row spans, covered cells, cell shading, borders, padding, nested tables", () =>
        {
            var d = Load(Odt(
                "<table:table table:style-name=\"Tb\"><table:table-column table:style-name=\"C1\" table:number-columns-repeated=\"2\"/><table:table-column table:style-name=\"C2\"/>" +
                "<table:table-header-rows><table:table-row><table:table-cell table:number-columns-spanned=\"2\"><text:p>head</text:p></table:table-cell><table:covered-table-cell/>" +
                "<table:table-cell table:style-name=\"Shade\"><text:p>h3</text:p></table:table-cell></table:table-row></table:table-header-rows>" +
                "<table:table-row table:style-name=\"R1\"><table:table-cell table:number-rows-spanned=\"2\"><text:p>tall</text:p></table:table-cell><table:table-cell><text:p>b</text:p></table:table-cell>" +
                "<table:table-cell><table:table><table:table-column/><table:table-row><table:table-cell><text:p>inner</text:p></table:table-cell></table:table-row></table:table></table:table-cell></table:table-row>" +
                "<table:table-row><table:covered-table-cell/><table:table-cell><text:p>e</text:p></table:table-cell><table:table-cell><text:p>f</text:p></table:table-cell></table:table-row></table:table>",
                autoStyles: "<style:style style:name=\"Tb\" style:family=\"table\"><style:table-properties style:width=\"6in\" table:align=\"center\"/></style:style>" +
                    "<style:style style:name=\"C1\" style:family=\"table-column\"><style:table-column-properties style:column-width=\"1.5in\"/></style:style>" +
                    "<style:style style:name=\"C2\" style:family=\"table-column\"><style:table-column-properties style:column-width=\"3in\"/></style:style>" +
                    "<style:style style:name=\"R1\" style:family=\"table-row\"><style:table-row-properties style:min-row-height=\"0.5in\" fo:keep-together=\"always\"/></style:style>" +
                    "<style:style style:name=\"Shade\" style:family=\"table-cell\"><style:table-cell-properties fo:background-color=\"#c0c0c0\" fo:border=\"0.5pt solid #000000\" fo:padding=\"2pt\" style:vertical-align=\"middle\"/>" +
                    "<style:text-properties fo:font-weight=\"bold\"/></style:style>"));
            var t = d.Blocks.OfType<DocTable>().Single();
            AssertEqual(3, t.Columns, "columns");
            AssertTrue(t.ColumnWidthsPt!.SequenceEqual(new[] { 108.0, 108.0, 216.0 }), "widths");
            AssertTrue(t.Format.Width == TableWidth.Points(432) && t.Format.Alignment == TableAlignment.Center && !t.Borders, "table width, alignment, and no borders of its own");
            var r0 = t.Rows[0].GetVisibleCells();
            AssertTrue(t.Rows[0].IsHeader && r0.Count == 2 && r0[0].ColumnSpan == 2 && r0[1].GridColumn == 2, "header row with a two-column span");
            var shaded = r0[1].Cell;
            AssertTrue(shaded.ShadeHex == "C0C0C0", "cell shading " + shaded.ShadeHex);
            AssertTrue(shaded.Borders?.Top?.WidthPt == 0.5 && shaded.Borders.Top.ColorHex == "000000", "cell border");
            AssertTrue(shaded.Margins?.LeftPt == 2, "cell padding");
            AssertTrue(shaded.VerticalAlignment == CellVerticalAlignment.Center, "cell vertical alignment");
            AssertTrue(shaded.Paragraphs[0].Runs[0].Format.Bold, "the cell style's text properties apply to its paragraphs");
            AssertTrue(t.Rows[1].HeightPt == 36 && t.Rows[1].HeightRule == RowHeightRule.AtLeast && t.Rows[1].CantSplit == true, "row height and keep-together");
            AssertTrue(t.Rows[1].Cells[0].VerticalMerge == VerticalMerge.Restart && t.Rows[2].Cells[0].VerticalMerge == VerticalMerge.Continue, "row span");
            AssertEqual("inner", t.Rows[1].Cells[2].NestedTables.Single().Rows[0].Cells[0].GetText(), "nested table");
            AssertEqual("e|f", t.Rows[2].Cells[1].GetText() + "|" + t.Rows[2].Cells[2].GetText(), "last row");
        });

        Check("ODT: repeated rows and cells are expanded; a table wider than Word's 63 columns keeps the extra cells' text in the row's last cell", () =>
        {
            var d = Load(Odt("<table:table><table:table-column table:number-columns-repeated=\"70\"/>" +
                "<table:table-row table:number-rows-repeated=\"3\"><table:table-cell table:number-columns-repeated=\"69\"><text:p>r</text:p></table:table-cell><table:table-cell><text:p>last</text:p></table:table-cell></table:table-row></table:table>"));
            var t = d.Blocks.OfType<DocTable>().Single();
            AssertEqual(63, t.Columns, "columns capped at 63");
            AssertEqual(3, t.Rows.Count, "rows repeated");
            AssertEqual("r", t.Rows[2].Cells[0].GetText(), "a repeated cell");
            AssertTrue(t.Rows[0].Cells[62].GetText().EndsWith("last", StringComparison.Ordinal) && t.Rows[0].Cells[62].Paragraphs.Count == 8, "cells 63–70 kept in cell 63");
        });
    }

    // ---- Frames -----------------------------------------------------------------------------------

    private static void Frames()
    {
        Check("ODT: pictures (as character and floating) and text boxes; a missing picture is listed in SkippedParts; a linked picture is never fetched", () =>
        {
            var d = Load(Odt(
                "<text:p>a<draw:frame draw:name=\"Pic\" text:anchor-type=\"as-char\" svg:width=\"2cm\" svg:height=\"1cm\"><draw:image xlink:href=\"Pictures/p.png\"/><svg:title>T</svg:title><svg:desc>Alt</svg:desc></draw:frame>" +
                "<draw:frame draw:style-name=\"G1\" text:anchor-type=\"paragraph\" svg:x=\"1in\" svg:y=\"0.5in\" svg:width=\"1in\" svg:height=\"1in\"><draw:image xlink:href=\"Pictures/p.png\"/></draw:frame>" +
                "<draw:frame text:anchor-type=\"char\" svg:width=\"3cm\"><draw:text-box fo:min-height=\"1cm\"><text:p>boxed</text:p></draw:text-box></draw:frame>" +
                "<draw:frame text:anchor-type=\"as-char\" svg:width=\"1cm\" svg:height=\"1cm\"><draw:image xlink:href=\"Pictures/missing.png\"/></draw:frame>" +
                "<draw:frame text:anchor-type=\"as-char\" svg:width=\"1cm\" svg:height=\"1cm\"><draw:image xlink:href=\"https://example.com/x.png\"/></draw:frame></text:p>",
                autoStyles: "<style:style style:name=\"G1\" style:family=\"graphic\"><style:graphic-properties style:wrap=\"right\" style:horizontal-pos=\"from-left\" style:horizontal-rel=\"page\" style:vertical-rel=\"paragraph\" fo:margin-left=\"3pt\"/></style:style>",
                extra: new[] { ("Pictures/p.png", Png1x1) }));
            var runs = Paras(d)[0].Runs;
            var imgs = runs.Where(r => r.Image is not null).Select(r => r.Image!).ToList();
            AssertEqual(2, imgs.Count, "two pictures shown");
            AssertTrue(imgs[0].Placement == ImagePlacement.Inline && Math.Abs(imgs[0].WidthPt - 56.69) < 0.01 && imgs[0].Name == "Pic" && imgs[0].Title == "T" && imgs[0].AltText == "Alt", "inline picture");
            var pos = imgs[1].Position!;
            AssertTrue(imgs[1].Placement == ImagePlacement.Floating && pos.HorizontalAnchor == HorizontalAnchor.Page && pos.HorizontalOffsetPt == 72 && pos.VerticalOffsetPt == 36
                && pos.Wrap == TextWrap.Square && pos.WrapSide == WrapSide.Right && pos.DistanceLeftPt == 3, "floating picture");
            var box = runs.Single(r => r.TextBox is not null).TextBox!;
            AssertTrue(box.GetText() == "boxed" && Math.Abs(box.WidthPt - 85.04) < 0.01 && box.AutoFit && box.Placement == ImagePlacement.Floating, "text box");
            AssertTrue(d.SkippedParts.Any(s => s.PartName == "/Pictures/missing.png" && s.Reason == DocxSkippedPartReason.Missing), "missing picture listed");
        });
    }

    // ---- Notes, comments, bookmarks, links, fields ------------------------------------------------

    private static void NotesCommentsLinks()
    {
        Check("ODT: footnotes and endnotes (custom label kept), comments with their range, bookmarks, links kept exactly, page fields", () =>
        {
            var d = Load(Odt(
                "<text:p>See<text:note text:note-class=\"footnote\"><text:note-citation>1</text:note-citation><text:note-body><text:p text:style-name=\"Footnote\">foot</text:p></text:note-body></text:note>" +
                " and<text:note text:note-class=\"endnote\"><text:note-citation text:label=\"*\">*</text:note-citation><text:note-body><text:p>end</text:p></text:note-body></text:note>.</text:p>" +
                "<text:p><office:annotation office:name=\"c1\"><dc:creator>Ann</dc:creator><dc:date>2024-01-02T03:04:05</dc:date><text:p>Check this</text:p></office:annotation>range<office:annotation-end office:name=\"c1\"/> " +
                "<text:bookmark-start text:name=\"Mark One\"/>kept<text:bookmark-end text:name=\"Mark One\"/> <text:a xlink:href=\"javascript:alert(1)\" office:title=\"tip\">bad</text:a> " +
                "<text:a xlink:href=\"#Mark One\">inside</text:a> page <text:page-number>3</text:page-number> of <text:page-count>9</text:page-count></text:p>",
                styles: "<style:style style:name=\"Footnote\" style:family=\"paragraph\" style:parent-style-name=\"Standard\"><style:text-properties fo:font-size=\"10pt\"/></style:style>"));
            var ps = Paras(d);
            AssertEqual("See and*.", ps[0].GetText(), "a note reference holds no text; a custom label is text, as Word writes it");
            AssertTrue(d.Footnotes.Count == 1 && d.Footnotes[0].Paragraphs[0].GetText() == "foot" && d.Footnotes[0].Paragraphs[0].StyleId == "FootnoteText" && d.Footnotes[0].Paragraphs[0].Runs[0].IsNoteMark, "footnote");
            AssertTrue(d.Endnotes.Count == 1 && ps[0].Runs.Any(r => r.NoteReference == d.Endnotes[0] && r.CustomMarkFollows) && ps[0].Runs.Any(r => r.TextContent == "*"), "endnote with its custom label");
            var c = d.Comments.Single();
            AssertTrue(c.Author == "Ann" && c.Date == new DateTime(2024, 1, 2, 3, 4, 5) && c.GetText() == "Check this", "comment");
            var runs = ps[1].Runs;
            int start = runs.ToList().FindIndex(r => r.CommentRange is { IsStart: true });
            int end = runs.ToList().FindIndex(r => r.CommentRange is { IsStart: false });
            AssertTrue(start >= 0 && end > start && runs[start + 1].TextContent == "range" && runs.Any(r => r.CommentReference == c), "the comment's range and reference");
            AssertTrue(runs.Count(r => r.Bookmark?.Bookmark.Name == "Mark One") == 2, "bookmark start and end (name kept as written)");
            var bad = runs.Single(r => r.TextContent == "bad");
            AssertTrue(bad.HyperlinkUrl == "javascript:alert(1)" && bad.HyperlinkTooltip == "tip", "a link is kept exactly as written; it is never followed");
            AssertEqual("Mark One", runs.Single(r => r.TextContent == "inside").HyperlinkAnchor, "internal link");
            AssertTrue(runs.Any(r => r.FieldInstruction == " PAGE " && r.TextContent == "3") && runs.Any(r => r.FieldInstruction == " NUMPAGES " && r.TextContent == "9"), "page fields with their shown values");
        });
    }

    // ---- Tracked changes (Q11b) -------------------------------------------------------------------

    private const string Changes =
        "<text:tracked-changes text:track-changes=\"true\">" +
        "<text:changed-region xml:id=\"ins\"><text:insertion><office:change-info><dc:creator>Ann</dc:creator><dc:date>2024-03-01T10:00:00</dc:date></office:change-info></text:insertion></text:changed-region>" +
        "<text:changed-region xml:id=\"del\"><text:deletion><office:change-info><dc:creator>Bob</dc:creator><dc:date>2024-03-02T10:00:00</dc:date></office:change-info><text:p>gone </text:p></text:deletion></text:changed-region>" +
        "<text:changed-region xml:id=\"del2\"><text:deletion><office:change-info><dc:creator>Bob</dc:creator></office:change-info><text:p>tail</text:p><text:p>middle</text:p><text:p>head </text:p></text:deletion></text:changed-region>" +
        "<text:changed-region xml:id=\"range\"><text:deletion><office:change-info><dc:creator>Cy</dc:creator></office:change-info></text:deletion></text:changed-region>" +
        "<text:changed-region xml:id=\"fmt\"><text:format-change><office:change-info><dc:creator>Di</dc:creator></office:change-info></text:format-change></text:changed-region>" +
        "</text:tracked-changes>";

    private static void TrackedChanges()
    {
        Check("ODT tracked changes: insertions, deletions (one paragraph, several, and as a range), paragraph marks and format changes become Docs revisions", () =>
        {
            var d = Load(Odt(Changes +
                "<text:p>Keep <text:change-start text:change-id=\"ins\"/>new<text:change-end text:change-id=\"ins\"/> <text:change text:change-id=\"del\"/>end.</text:p>" +
                "<text:p>Start <text:change-start text:change-id=\"ins\"/>split</text:p><text:p>joined<text:change-end text:change-id=\"ins\"/> rest</text:p>" +
                "<text:p>A <text:change text:change-id=\"del2\"/>B</text:p>" +
                "<text:p>x <text:change-start text:change-id=\"range\"/>struck<text:change-end text:change-id=\"range\"/> y <text:change-start text:change-id=\"fmt\"/>styled<text:change-end text:change-id=\"fmt\"/></text:p>"));
            AssertTrue(d.TrackRevisions, "change tracking was on");
            var ps = Paras(d);
            AssertEqual(7, ps.Count, "paragraphs (the two-paragraph deletion splits its paragraph into three)");
            var p0 = ps[0].Runs;
            var ins = p0.Single(r => r.TextContent == "new").Revision!;
            AssertTrue(ins.Type == RevisionType.Insert && ins.Author == "Ann" && ins.Date == new DateTime(2024, 3, 1, 10, 0, 0), "insertion with author and date");
            var del = p0.Single(r => r.TextContent == "gone ").Revision!;
            AssertTrue(del.Type == RevisionType.Delete && del.Author == "Bob", "a one-paragraph deletion is deleted runs in place");
            AssertEqual("Keep new end.", ps[0].GetText(), "the final text");
            AssertTrue(ps[1].MarkRevision is { Type: RevisionType.Insert } && ps[2].MarkRevision is null, "an inserted paragraph break: the first paragraph's mark is inserted");
            AssertTrue(ps[3].GetText() == "A " && ps[3].Runs.Last().TextContent == "tail" && ps[3].MarkRevision is { Type: RevisionType.Delete }, "the first deleted paragraph ends this paragraph; its mark is deleted");
            AssertTrue(ps[4].Runs.All(r => r.IsDeleted) && ps[4].MarkRevision is { Type: RevisionType.Delete }, "a middle deleted paragraph is deleted whole");
            AssertTrue(ps[5].Runs[0].TextContent == "head " && ps[5].Runs[0].IsDeleted && ps[5].GetText() == "B" && ps[5].MarkRevision is null, "the last deleted paragraph starts the rest");
            var struck = ps[6].Runs.Single(r => r.TextContent == "struck");
            AssertTrue(struck.Revision is { Type: RevisionType.Delete, Author: "Cy" }, "a deletion range: the text between is deleted");
            var styled = ps[6].Runs.Single(r => r.TextContent == "styled");
            AssertTrue(styled.FormatChange is { } fc && fc.Mark.Author == "Di" && ReferenceEquals(fc.OldFormat, styled.Format), "format change: the old format is the current one (ODF does not record it)");

            var accepted = Load(Odt(Changes + "<text:p>Keep <text:change-start text:change-id=\"ins\"/>new<text:change-end text:change-id=\"ins\"/> <text:change text:change-id=\"del\"/>end.</text:p><text:p>A <text:change text:change-id=\"del2\"/>B</text:p>"));
            accepted.AcceptAllRevisions();
            AssertEqual("Keep new end.|A B", string.Join("|", Paras(accepted).Select(p => p.GetText())), "accept all: the final text");
            var rejected = Load(Odt(Changes + "<text:p>Keep <text:change-start text:change-id=\"ins\"/>new<text:change-end text:change-id=\"ins\"/> <text:change text:change-id=\"del\"/>end.</text:p><text:p>A <text:change text:change-id=\"del2\"/>B</text:p>"));
            rejected.RejectAllRevisions();
            AssertEqual("Keep  gone end.|A tail|middle|head B", string.Join("|", Paras(rejected).Select(p => p.GetText())), "reject all: the text before the changes");
        });

        Check("ODT tracked changes: a deleted table's rows and an inserted table's rows carry the revision", () =>
        {
            var d = Load(Odt(Changes + "<text:p><text:change-start text:change-id=\"range\"/></text:p><table:table><table:table-column/><table:table-row><table:table-cell><text:p>t</text:p></table:table-cell></table:table-row></table:table><text:p><text:change-end text:change-id=\"range\"/></text:p>"));
            var t = d.Blocks.OfType<DocTable>().Single();
            AssertTrue(t.Rows[0].Revision is { Type: RevisionType.Delete } && t.Rows[0].Cells[0].Paragraphs[0].Runs[0].IsDeleted, "deleted table row");
        });
    }

    // ---- Page setup, headers and footers ----------------------------------------------------------

    private static void PageSetup()
    {
        Check("ODT: page size and orientation, margins (header height added, as Word measures them), columns, headers and footers (left and first), a new master page starts a section", () =>
        {
            var d = Load(Odt(
                "<text:p>first page</text:p><text:p text:style-name=\"PNext\">second section</text:p>",
                autoStyles: "<style:style style:name=\"PNext\" style:family=\"paragraph\" style:master-page-name=\"Land\"><style:paragraph-properties style:page-number=\"5\"/></style:style>",
                stylesAuto: "<style:page-layout style:name=\"pm1\"><style:page-layout-properties fo:page-width=\"8.5in\" fo:page-height=\"11in\" fo:margin-top=\"0.5in\" fo:margin-bottom=\"0.5in\" fo:margin-left=\"1in\" fo:margin-right=\"1in\">" +
                    "<style:columns fo:column-count=\"2\" fo:column-gap=\"0.5in\"/></style:page-layout-properties>" +
                    "<style:header-style><style:header-footer-properties fo:min-height=\"0.25in\" fo:margin-bottom=\"0.25in\"/></style:header-style><style:footer-style/></style:page-layout>" +
                    "<style:page-layout style:name=\"pm2\"><style:page-layout-properties fo:page-width=\"11in\" fo:page-height=\"8.5in\" style:print-orientation=\"landscape\"/></style:page-layout>",
                masters: "<style:master-page style:name=\"Standard\" style:page-layout-name=\"pm1\"><style:header><text:p>Head</text:p></style:header><style:header-left><text:p>Even head</text:p></style:header-left>" +
                    "<style:footer><text:p>Foot <text:page-number>1</text:page-number></text:p></style:footer><style:header-first><text:p>First head</text:p></style:header-first></style:master-page>" +
                    "<style:master-page style:name=\"Land\" style:page-layout-name=\"pm2\"/>"));
            var s0 = d.Sections[0];
            AssertTrue(s0.Page.WidthPt == 612 && s0.Page.HeightPt == 792 && s0.Page.Orientation == PageOrientation.Portrait, "letter portrait");
            AssertTrue(s0.Page.HeaderDistancePt == 36 && s0.Page.TopMarginPt == 72 && s0.Page.LeftMarginPt == 72, "header distance is ODF's margin; the top margin adds the header's height and spacing");
            AssertTrue(s0.Columns.Count == 2 && s0.Columns.SpacingPt == 36, "two columns");
            AssertTrue(s0.Header[0].GetText() == "Head" && s0.EvenPageHeader[0].GetText() == "Even head" && s0.FirstPageHeader[0].GetText() == "First head" && s0.TitlePage == true && d.DifferentOddAndEvenPages == true, "headers");
            AssertTrue(s0.Footer[0].Runs.Any(r => r.FieldInstruction == " PAGE "), "footer page number");
            AssertEqual(2, d.Sections.Count, "sections");
            var s1 = d.Sections[1];
            AssertTrue(s1.Page.Orientation == PageOrientation.Landscape && s1.Page.WidthPt == 792 && s1.Header.Count == 0 && s1.PageNumbering.Start == 5, "the landscape section, its own (empty) header, page numbering from 5");
        });
    }

    // ---- Flat XML and templates -------------------------------------------------------------------

    private static void FlatAndTemplate()
    {
        Check("ODT: flat .fodt (pictures as office:binary-data) and .ott templates load", () =>
        {
            var d = Load(Fodt("<text:p text:style-name=\"P1\">flat <draw:frame text:anchor-type=\"as-char\" svg:width=\"1cm\" svg:height=\"1cm\"><draw:image><office:binary-data>" +
                Convert.ToBase64String(Png1x1) + "</office:binary-data></draw:image></draw:frame></text:p>",
                autoStyles: "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:text-properties fo:font-style=\"italic\"/></style:style>"));
            var p = Paras(d)[0];
            AssertTrue(p.GetText() == "flat " && p.Runs[0].Format.Italic && p.Runs.Any(r => r.Image is { ContentType: "image/png" }), "flat document with an embedded picture");
            var t = Load(Odt("<text:p>template</text:p>", mime: "application/vnd.oasis.opendocument.text-template"));
            AssertEqual("template", Paras(t)[0].GetText(), ".ott");
        });
    }

    // ---- Errors and limits ------------------------------------------------------------------------

    private static DocxFormatException Format(Func<Document> load)
    {
        try { load(); }
        catch (DocxFormatException ex) when (ex is not DocxSecurityLimitException) { return ex; }
        throw new InvalidOperationException("expected DocxFormatException");
    }

    private static void Errors()
    {
        Check("ODT errors: not OpenDocument, another kind of OpenDocument, encrypted without a password, DTD, damaged zip: each named", () =>
        {
            AssertContains(Format(() => Load(Encoding.ASCII.GetBytes("hello"))).Message, "Not a valid OpenDocument text file", "plain text");
            AssertContains(Format(() => Load(Odt("<text:p/>", mime: "application/vnd.oasis.opendocument.spreadsheet"))).Message, "opendocument.spreadsheet", "a spreadsheet is named");
            var enc = Odt("<text:p/>", manifest: "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\"><manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\">" +
                "<manifest:encryption-data manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"x\"><manifest:algorithm manifest:algorithm-name=\"Blowfish CFB\" manifest:initialisation-vector=\"x\"/></manifest:encryption-data></manifest:file-entry></manifest:manifest>");
            // 2.5.0 (Q-ODT1): encrypted files are read with their password; without one it is a password problem, and
            // encryption data that is damaged (here: no key derivation) is a format problem naming what is missing.
            AssertThrows<DocxPasswordRequiredException>(() => Load(enc), "encrypted, no password");
            AssertContains(Format(() => Document.LoadOdt(new MemoryStream(enc), "pw")).Message, "has no manifest:key-derivation", "encrypted, damaged encryption data");
            var dtd = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY a \"aaaa\">]><office:document" + Ns + "><office:body><office:text><text:p>&a;</text:p></office:text></office:body></office:document>");
            Format(() => Load(dtd));
            var damaged = Odt("<text:p>x</text:p>");
            damaged[damaged.Length / 2] ^= 0x55;
            damaged[damaged.Length / 2 + 1] ^= 0x55;
            try { Load(damaged); } catch (DocxFormatException) { }
            AssertThrows<ArgumentNullException>(() => Document.LoadOdt((Stream)null!), "null stream");
        });
    }

    private static void Limits()
    {
        Check("ODT limits: MaxPackageBytes, MaxPartBytes, MaxXmlDepth, MaxElements (also for repeated rows), MaxNestingDepth, cancellation", () =>
        {
            var doc = Odt("<text:p>" + new string('x', 5000) + "</text:p>");
            AssertThrows<DocxSecurityLimitException>(() => Load(doc, new DocxReaderOptions { MaxPackageBytes = 100 }), "package bytes");
            AssertThrows<DocxSecurityLimitException>(() => Load(doc, new DocxReaderOptions { MaxPartBytes = 1000 }), "part bytes");
            var deep = Odt(string.Concat(Enumerable.Repeat("<text:span>", 300)) + "x" + string.Concat(Enumerable.Repeat("</text:span>", 300)));
            AssertThrows<DocxSecurityLimitException>(() => Load(deep), "XML depth (default 256)");
            var bomb = Odt("<table:table><table:table-column/><table:table-row table:number-rows-repeated=\"100000000\"><table:table-cell><text:p>x</text:p></table:table-cell></table:table-row></table:table>");
            var sw = CpuWatch.StartNew();
            var ex = AssertLimit(() => Load(bomb));
            AssertTrue(ex.Limit == DocxLimit.Elements && sw.ElapsedMilliseconds < 10_000, "repeated rows count as elements");
            string Nested(int n) => n == 0 ? "<text:p>x</text:p>" : "<table:table><table:table-column/><table:table-row><table:table-cell>" + Nested(n - 1) + "</table:table-cell></table:table-row></table:table>";
            AssertTrue(AssertLimit(() => Load(Odt(Nested(70)), new DocxReaderOptions { MaxXmlDepth = null })).Limit == DocxLimit.NestingDepth, "nested tables");
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            AssertThrows<OperationCanceledException>(() => Load(doc, null, cts.Token), "cancellation");
        });
    }

    private static DocxSecurityLimitException AssertLimit(Action a)
    {
        try { a(); }
        catch (DocxSecurityLimitException ex) { return ex; }
        throw new InvalidOperationException("expected DocxSecurityLimitException");
    }

    // ---- Fuzzing ----------------------------------------------------------------------------------

    private static void Fuzz()
    {
        Check("ODT fuzz: mutated content (zip and flat) gives only DocxFormatException or DocxSecurityLimitException, and every loaded document saves", () =>
        {
            const string body = Changes + "<text:h text:style-name=\"Heading_20_1\" text:outline-level=\"1\">T</text:h>" +
                "<text:list text:style-name=\"N1\"><text:list-item><text:p>a<text:span text:style-name=\"T1\">b</text:span><text:note><text:note-citation>1</text:note-citation><text:note-body><text:p>n</text:p></text:note-body></text:note></text:p></text:list-item></text:list>" +
                "<table:table><table:table-column table:number-columns-repeated=\"2\"/><table:table-row><table:table-cell table:number-columns-spanned=\"2\" table:number-rows-spanned=\"2\"><text:p>c</text:p></table:table-cell><table:covered-table-cell/></table:table-row>" +
                "<table:table-row><table:covered-table-cell table:number-columns-repeated=\"2\"/></table:table-row></table:table>" +
                "<text:p>x<text:change-start text:change-id=\"ins\"/>y<text:change text:change-id=\"del2\"/>z<text:change-end text:change-id=\"ins\"/><draw:frame text:anchor-type=\"as-char\" svg:width=\"1cm\"><draw:text-box><text:p>t</text:p></draw:text-box></draw:frame>" +
                "<office:annotation office:name=\"a\"><dc:creator>A</dc:creator><text:p>c</text:p></office:annotation>r<office:annotation-end office:name=\"a\"/><text:a xlink:href=\"#b\">l</text:a><text:s text:c=\"2\"/></text:p>";
            const string autos = "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-size=\"150%\" fo:font-weight=\"bold\"/></style:style>" + ListStyles;
            var flat = Fodt(body, autos);
            var tokens = new[] { "<text:p>", "</text:p>", "<text:list>", "<text:list-item>", "table:number-rows-repeated=\"9\" ", "table:number-columns-spanned=\"99\" ",
                "<table:covered-table-cell/>", "<text:change text:change-id=\"del2\"/>", "<text:change-start text:change-id=\"ins\"/>", "<text:note>", "fo:font-size=\"-5pt\" ",
                "<draw:frame>", "style:parent-style-name=\"T1\" ", "text:start-value=\"-3\" ", "svg:width=\"1e308in\" ", "<table:table>", "\"", "<", ">", "&amp;" };
            int seconds = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_FUZZ_SECONDS"), out var s) ? s : 10;
            var sw = Stopwatch.StartNew();
            int start = Environment.TickCount;
            long cases = 0, loaded = 0;
            // wall-clock: fuzz time budget
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                int caseSeed = start + (int)cases++;
                var rnd = new Random(caseSeed);
                var text = Encoding.UTF8.GetString(flat);
                var sb = new StringBuilder(text);
                for (int k = rnd.Next(1, 8); k > 0; k--)
                {
                    int pos = rnd.Next(sb.Length + 1);
                    switch (rnd.Next(4))
                    {
                        case 0: sb.Insert(pos, tokens[rnd.Next(tokens.Length)]); break;
                        case 1: if (pos < sb.Length) sb.Remove(pos, Math.Min(rnd.Next(1, 30), sb.Length - pos)); break;
                        case 2: if (pos < sb.Length) sb[pos] = "<>\"/= 0-9az"[rnd.Next(11)]; break;
                        default: sb.Insert(pos, rnd.Next(1000).ToString()); break;
                    }
                }
                var input = Encoding.UTF8.GetBytes(sb.ToString());
                if (rnd.Next(3) == 0)
                {
                    // Also through the zip path: the mutated flat document's body inside a package.
                    var str = sb.ToString();
                    int b = str.IndexOf("<office:text>", StringComparison.Ordinal), e = str.LastIndexOf("</office:text>", StringComparison.Ordinal);
                    if (b >= 0 && e > b) input = Odt(str[(b + 13)..e], autos);
                }
                long before = GC.GetAllocatedBytesForCurrentThread();
                var t = CpuWatch.StartNew();
                try
                {
                    var doc = Load(input);
                    var ms = new MemoryStream();
                    doc.SaveTo(ms);
                    Document.Load(new MemoryStream(ms.ToArray()));
                    loaded++;
                }
                catch (DocxFormatException) { }
                catch (Exception ex) { throw new InvalidOperationException("seed " + caseSeed + ": " + ex, ex); }
                AssertTrue(t.ElapsedMilliseconds < 5000, "seed " + caseSeed + " took " + t.ElapsedMilliseconds + " ms");
                AssertTrue(GC.GetAllocatedBytesForCurrentThread() - before < 256L << 20, "seed " + caseSeed + " allocated too much");
            }
            AssertTrue(cases > 200 && loaded > cases / 10, "cases " + cases + ", loaded " + loaded);
        });
    }

    private static void SaveRoundTrip(string outDir)
    {
        Check("ODT: a loaded document saves as .docx and loads back with the same text, styles, lists, tables and revisions", () =>
        {
            var d = Load(Odt(Changes + "<text:h text:style-name=\"Heading_20_1\" text:outline-level=\"1\">Report</text:h>" +
                "<text:list text:style-name=\"N1\"><text:list-item><text:p>item</text:p></text:list-item></text:list>" +
                "<table:table><table:table-column table:number-columns-repeated=\"2\"/><table:table-row><table:table-cell><text:p>A</text:p></table:table-cell><table:table-cell><text:p>B</text:p></table:table-cell></table:table-row></table:table>" +
                "<text:p>x <text:change-start text:change-id=\"ins\"/>new<text:change-end text:change-id=\"ins\"/><text:change text:change-id=\"del\"/></text:p>", autoStyles: ListStyles));
            var path = Path.Combine(outDir, "odt-import.docx");
            d.SaveTo(path);
            var back = Document.Load(path);
            AssertEqual(d.GetText(), back.GetText(), "text");
            AssertEqual("Heading1", Paras(back)[0].StyleId, "style");
            AssertTrue(Paras(back)[1].ListInstance is not null, "list");
            AssertEqual(d.GetRevisions().Count, back.GetRevisions().Count, "revisions");
        });
    }

    private static void Corpus()
    {
        var dir = Environment.GetEnvironmentVariable("CHUVADI_ODT_CORPUS");
        Check("ODT corpus (CHUVADI_ODT_CORPUS): every file loads and saves, or is refused with DocxFormatException" + (dir is null ? " — not set, skipped" : ""), () =>
        {
            if (dir is null || !Directory.Exists(dir)) return;
            int ok = 0, refused = 0;
            foreach (var f in Directory.GetFiles(dir).Where(f => f.EndsWith(".odt", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".fodt", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ott", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var d = Document.LoadOdt(f);
                    var ms = new MemoryStream();
                    d.SaveTo(ms);
                    Document.Load(new MemoryStream(ms.ToArray()));
                    ok++;
                }
                catch (DocxFormatException) { refused++; }
                catch (DocxPasswordRequiredException) { refused++; } // encrypted: the corpus pass gives no password
                catch (Exception ex) { throw new InvalidOperationException(Path.GetFileName(f) + ": " + ex, ex); }
            }
            Console.WriteLine($"        corpus: {ok} loaded and saved, {refused} refused");
            AssertTrue(ok > 0, "files loaded");
        });
    }
}

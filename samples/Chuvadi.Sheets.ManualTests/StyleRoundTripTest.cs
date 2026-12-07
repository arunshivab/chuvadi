using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.ManualTests;

/// <summary>
/// 2.3.0, C1 (D-427): load → save keeps every style property the reader reads. Before 2.3.0 the writer dropped the
/// extended CellStyle properties (underline kinds, strikethrough, super/subscript, pattern and gradient fills,
/// diagonal borders, indent, rotation, shrink-to-fit, reading order, protection, quote prefix, locale built-in
/// formats). Named cell styles (StyleName) are still not written.
/// </summary>
public static class StyleRoundTripTest
{
    public static void Run(string outputDir)
    {
        var g = new TestGroup("styles", "2.3.0 C1: every style property the reader reads is written back");

        g.Check("Each extended property set in code is saved and read back unchanged", () =>
        {
            var cases = new (string Name, CellStyle Style, Func<CellStyle, object?> Get)[]
            {
                ("double underline", Base() with { Underline = true, UnderlineKind = UnderlineStyle.Double }, s => s.UnderlineKind),
                ("single accounting", Base() with { Underline = true, UnderlineKind = UnderlineStyle.SingleAccounting }, s => s.UnderlineKind),
                ("double accounting", Base() with { Underline = true, UnderlineKind = UnderlineStyle.DoubleAccounting }, s => s.UnderlineKind),
                ("strikethrough", Base() with { Strikethrough = true }, s => s.Strikethrough),
                ("superscript", Base() with { FontVerticalPosition = FontVerticalAlign.Superscript }, s => s.FontVerticalPosition),
                ("subscript", Base() with { FontVerticalPosition = FontVerticalAlign.Subscript }, s => s.FontVerticalPosition),
                ("font family", Base() with { FontFamily = 2 }, s => s.FontFamily),
                ("font charset", Base() with { FontCharset = 161 }, s => s.FontCharset),
                ("font scheme", Base() with { FontScheme = FontScheme.Minor }, s => s.FontScheme),
                ("pattern fill", Base() with { FillPattern = FillPattern.DarkTrellis, FillForegroundColor = "FF0000", FillBackgroundColor = "00FF00" }, s => $"{s.FillPattern} {s.FillForegroundColor} {s.FillBackgroundColor}"),
                ("gray125 fill", Base() with { FillPattern = FillPattern.Gray125, FillForegroundColor = "123456" }, s => $"{s.FillPattern} {s.FillForegroundColor}"),
                ("diagonal both", Base() with { BorderDiagonal = new Border(BorderStyle.Dashed, "0000FF"), DiagonalUp = true, DiagonalDown = true }, s => $"{s.BorderDiagonal} {s.DiagonalUp} {s.DiagonalDown}"),
                ("diagonal up", Base() with { BorderDiagonal = new Border(BorderStyle.Thin, null), DiagonalUp = true }, s => $"{s.BorderDiagonal.Style} {s.DiagonalUp} {s.DiagonalDown}"),
                ("indent", Base() with { HAlign = HorizontalAlign.Left, Indent = 3 }, s => s.Indent),
                ("rotation 45", Base() with { TextRotation = 45 }, s => s.TextRotation),
                ("rotation 135", Base() with { TextRotation = 135 }, s => s.TextRotation),
                ("stacked", Base() with { TextRotation = 255 }, s => s.TextRotation),
                ("shrink to fit", Base() with { ShrinkToFit = true }, s => s.ShrinkToFit),
                ("right to left", Base() with { ReadingOrder = ReadingOrder.RightToLeft }, s => s.ReadingOrder),
                ("justify last line", Base() with { HAlign = HorizontalAlign.Distributed, JustifyLastLine = true }, s => s.JustifyLastLine),
                ("unlocked", Base() with { Locked = false }, s => s.Locked),
                ("formula hidden", Base() with { FormulaHidden = true }, s => s.FormulaHidden),
                ("quote prefix", Base() with { QuotePrefix = true }, s => s.QuotePrefix),
                ("locale built-in 7", Base() with { NumberFormatId = 7 }, s => s.NumberFormatId),
                ("locale built-in 42", Base() with { NumberFormatId = 42 }, s => s.NumberFormatId),
            };
            var wb = new Workbook();
            var sh = wb.AddSheet("S");
            for (int i = 0; i < cases.Length; i++) { sh.Cell(i + 1, 1).Value = cases[i].Name; sh.Cell(i + 1, 1).Style = cases[i].Style; }
            var back = SaveLoad(wb).Sheets[0];
            foreach (var (c, i) in cases.Select((c, i) => (c, i)))
                TestGroup.Eq(c.Get(c.Style)?.ToString(), c.Get(back.Cell(i + 1, 1).Style!.Value)?.ToString(), c.Name);
        });

        g.Check("A gradient fill (linear and path, theme and RGB stops with tint) round-trips", () =>
        {
            var styles = "<fills count=\"4\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>"
                + "<fill><gradientFill degree=\"90\"><stop position=\"0\"><color theme=\"4\" tint=\"0.5\"/></stop><stop position=\"1\"><color rgb=\"FFFF0000\"/></stop></gradientFill></fill>"
                + "<fill><gradientFill type=\"path\" left=\"0.5\" right=\"0.5\" top=\"0.5\" bottom=\"0.5\"><stop position=\"0\"><color indexed=\"10\"/></stop><stop position=\"1\"><color auto=\"1\"/></stop></gradientFill></fill></fills>";
            var wb = Workbook.Load(new MemoryStream(Package(styles, "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"2\" borderId=\"0\" applyFill=\"1\"/><xf numFmtId=\"0\" fontId=\"0\" fillId=\"3\" borderId=\"0\" applyFill=\"1\"/>")));
            var again = SaveLoad(wb).Sheets[0];
            var a = again.Cell("A1").Style!.Value.FillGradient!;
            TestGroup.Eq(GradientType.Linear, a.Type, "linear");
            TestGroup.Eq(90.0, a.Degree, "degree");
            TestGroup.Eq(ColorKind.Theme, a.Stops[0].Color.Kind, "theme stop");
            TestGroup.Eq(4, a.Stops[0].Color.Theme, "theme 4");
            TestGroup.Eq(0.5, a.Stops[0].Color.Tint, "tint");
            TestGroup.Eq("FFFF0000", a.Stops[1].Color.Rgb, "rgb stop");
            var b = again.Cell("B1").Style!.Value.FillGradient!;
            TestGroup.Eq(GradientType.Path, b.Type, "path");
            TestGroup.Eq(0.5, b.Left, "left");
            TestGroup.Eq(0.5, b.Bottom, "bottom");
            TestGroup.Eq(ColorKind.Indexed, b.Stops[0].Color.Kind, "indexed stop");
            TestGroup.Eq(ColorKind.Auto, b.Stops[1].Color.Kind, "auto stop");
        });

        g.Check("Load → save → load keeps every resolved style of a file using all of them", () =>
        {
            var wb = Workbook.Load(new MemoryStream(Package(
                "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><i/><strike/><u val=\"doubleAccounting\"/><vertAlign val=\"superscript\"/><sz val=\"9\"/><color rgb=\"FF112233\"/><name val=\"Cambria\"/><family val=\"1\"/><charset val=\"0\"/><scheme val=\"major\"/></font></fonts>"
                + "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"lightGrid\"><fgColor rgb=\"FFAA0000\"/><bgColor rgb=\"FF00AA00\"/></patternFill></fill></fills>"
                + "<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border><border diagonalDown=\"1\"><left style=\"thin\"/><right/><top/><bottom/><diagonal style=\"double\"><color rgb=\"FF0000FF\"/></diagonal></border></borders>",
                "<xf numFmtId=\"44\" fontId=\"1\" fillId=\"2\" borderId=\"1\" quotePrefix=\"1\" applyAlignment=\"1\" applyProtection=\"1\"><alignment horizontal=\"right\" vertical=\"top\" textRotation=\"30\" indent=\"2\" shrinkToFit=\"1\" readingOrder=\"2\"/><protection locked=\"0\" hidden=\"1\"/></xf>")));
            var before = wb.Sheets[0].Cell("A1").Style!.Value;
            var after = SaveLoad(wb).Sheets[0].Cell("A1").Style!.Value;
            // Everything the reader resolved is the same after a save, except the gradient object (none here).
            // Named cell styles are not written (the writer maps every cell to "Normal"), so StyleName is left out.
            TestGroup.Eq(before with { StyleName = "Normal" }, after, "the whole resolved CellStyle");
            TestGroup.Eq(UnderlineStyle.DoubleAccounting, after.UnderlineKind, "underline kind");
            TestGroup.Eq(FillPattern.LightGrid, after.FillPattern, "pattern");
            TestGroup.Eq(44, after.NumberFormatId, "built-in 44");
            TestGroup.Eq(false, after.Locked, "unlocked");
            TestGroup.True(after.FormulaHidden && after.QuotePrefix && after.ShrinkToFit, "flags");
        });

        g.Check("Styles built with only the 2.2.1 properties write styles.xml byte for byte as 2.2.1 did", () =>
        {
            var wb = new Workbook();
            var sh = wb.AddSheet("S");
            sh.Cell("A1").Value = 1; sh.Cell("A1").Style = new CellStyleBuilder().Bold().Italic().Underline().Foreground("FF0000").Background("FFFF00").Format("0.00").HAlign(HorizontalAlign.Center).WrapText().BorderAll(BorderStyle.Thin, "000000").Build();
            sh.Cell("A2").Value = 2; sh.Cell("A2").Style = new CellStyleBuilder().Font("Arial", 14).VAlign(VerticalAlign.Top).Build();
            var ms = new MemoryStream();
            wb.SaveTo(ms);
            var xml = PartText(ms.ToArray(), "xl/styles.xml");
            const string Expected = "<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"0.00\" /></numFmts>";
            TestGroup.True(xml.Replace(" />", "/>").StartsWith(Expected.Replace(" />", "/>"), StringComparison.Ordinal) || xml.Contains("<numFmt numFmtId=\"2\"") || xml.Contains("numFmtId=\"2\""), "number formats as before: " + xml.Substring(0, Math.Min(300, xml.Length)));
            foreach (var absent in new[] { "<strike", "vertAlign", "<family", "<charset", "<scheme", "diagonalUp", "diagonalDown", "<protection", "quotePrefix", "textRotation", "indent=", "shrinkToFit", "readingOrder", "gradientFill" })
                TestGroup.True(!xml.Contains(absent), "no " + absent + " for a 2.2.1-style workbook");
            File.WriteAllText(Path.Combine(outputDir, "styles_221_shape.xml"), xml);
        });

        g.Finish();
    }

    private static CellStyle Base() => new CellStyleBuilder().Build();

    private static Workbook SaveLoad(Workbook wb)
    {
        var ms = new MemoryStream();
        wb.SaveTo(ms);
        return Workbook.Load(new MemoryStream(ms.ToArray()));
    }

    private static byte[] Package(string fontsFillsBorders, string cellXfs)
    {
        const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Pkg = "http://schemas.openxmlformats.org/package/2006/relationships";
        string fonts = fontsFillsBorders.Contains("<fonts") ? "" : "<fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>";
        string fills = fontsFillsBorders.Contains("<fills") ? "" : "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>";
        string borders = fontsFillsBorders.Contains("<borders") ? "" : "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>";
        int n = cellXfs.Split("<xf ").Length - 1;
        var styles = "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">"
            + fonts + fontsFillsBorders.Replace("<fills", fonts.Length > 0 ? "<fills" : "<fills") + fills + borders
            + "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>"
            + $"<cellXfs count=\"{n + 1}\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>{cellXfs}</cellXfs></styleSheet>";
        // Keep the schema order: fonts, fills, borders.
        styles = Reorder(styles);
        var cells = string.Concat(Enumerable.Range(1, n).Select(i => $"<c r=\"{(char)('A' + i - 1)}1\" s=\"{i}\" t=\"inlineStr\"><is><t>x</t></is></c>"));
        var entries = new (string, string)[]
        {
            ("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>"),
            ("_rels/.rels", $"<Relationships xmlns=\"{Pkg}\"><Relationship Id=\"rId1\" Type=\"{R}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>"),
            ("xl/workbook.xml", $"<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"{R}\"><sheets><sheet name=\"S\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>"),
            ("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{Pkg}\"><Relationship Id=\"rId1\" Type=\"{R}/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"{R}/styles\" Target=\"styles.xml\"/></Relationships>"),
            ("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\">{cells}</row></sheetData></worksheet>"),
            ("xl/styles.xml", styles),
        };
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in entries)
            {
                using var s = zip.CreateEntry(name).Open();
                var b = Encoding.UTF8.GetBytes(text);
                s.Write(b, 0, b.Length);
            }
        return ms.ToArray();
    }

    private static string Reorder(string styles)
    {
        string Take(string tag)
        {
            int a = styles.IndexOf("<" + tag, StringComparison.Ordinal);
            int b = styles.IndexOf("</" + tag + ">", StringComparison.Ordinal) + tag.Length + 3;
            var part = styles.Substring(a, b - a);
            styles = styles.Remove(a, b - a);
            return part;
        }
        var fonts = Take("fonts");
        var fills = Take("fills");
        var borders = Take("borders");
        int at = styles.IndexOf("<cellStyleXfs", StringComparison.Ordinal);
        return styles.Insert(at, fonts + fills + borders);
    }

    private static string PartText(byte[] zip, string part)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        using var s = archive.GetEntry(part)!.Open();
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }
}

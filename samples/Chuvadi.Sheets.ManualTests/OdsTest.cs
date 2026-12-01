using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.ManualTests;

/// <summary>
/// 2.3.0, R5 (D-424, D-427): .ods read-only. Values, never formulas. The oracle is the fixture workbook
/// (Fixtures/sheets-fixture-source.xlsx) saved by LibreOffice (and, once Arun's files are in, by Excel). Hostile
/// packages are built here in memory. All data is fictional (D-60).
/// </summary>
public static class OdsTest
{
    private const string Head = "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" xmlns:calcext=\"urn:org:documentfoundation:names:experimental:calc:xmlns:calcext:1.0\" xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\">";

    public static void Run(string outputDir)
    {
        var g = new TestGroup("ods", "2.3.0 R5: .ods read-only (values, never formulas; limits on by default)");
        Fixtures(g, outputDir);
        Content(g);
        Hostile(g);
        g.Finish();
    }

    internal static string FixturePath(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    // ---- The fixture workbook saved by LibreOffice --------------------------------------------------------------------

    private static void Fixtures(TestGroup g, string outputDir)
    {
        g.Check("LibreOffice-saved: every value as the source workbook holds it, and the text the file shows", () =>
        {
            var wb = Workbook.LoadOds(FixturePath("ods/libre-saved.ods"));
            var v = wb.Sheets[0];
            TestGroup.Eq("Values", v.Name, "sheet 1");
            TestGroup.Eq(42.0, v.Cell("B2").Value, "integer");
            TestGroup.Eq(-7.0, v.Cell("B3").Value, "negative");
            TestGroup.Eq(1234.5, v.Cell("B4").Value, "decimal");
            TestGroup.Eq("1,234.50", v.Cell("B4").DisplayText, "decimal as shown");
            TestGroup.Eq(123456789012345.0, v.Cell("B6").Value, "15 digits");
            TestGroup.Eq(1.5E-10, v.Cell("B7").Value, "tiny");
            TestGroup.Eq(0.125, v.Cell("B8").Value, "percent value");
            TestGroup.Eq("12.5%", v.Cell("B8").DisplayText, "percent as shown");
            TestGroup.Eq("₹250,000.00", v.Cell("B9").DisplayText, "rupee as shown");
            TestGroup.Eq(new DateTime(2026, 3, 15), v.Cell("B10").Value, "date");
            TestGroup.Eq("15-03-2026", v.Cell("B10").DisplayText, "date as shown");
            TestGroup.Eq(new DateTime(2026, 3, 15, 14, 30, 5), v.Cell("B11").Value, "date and time");
            TestGroup.Eq(new DateTime(1899, 12, 30, 18, 0, 0), v.Cell("B12").Value, "time only (as an xlsx time-only cell loads)");
            TestGroup.Eq(new DateTime(1900, 3, 1), v.Cell("B13").Value, "early date");
            TestGroup.Eq(true, v.Cell("B14").Value, "true");
            TestGroup.Eq(false, v.Cell("B15").Value, "false");
            TestGroup.True(v.FindCell("B16") is null, "empty cell");
            TestGroup.Eq("007", v.Cell("B18").Value, "leading zeros stay text");
            TestGroup.Eq("12345", v.Cell("B19").Value, "digits stay text");
            TestGroup.Eq("  two  spaces  ", v.Cell("B20").Value, "spaces kept exactly");
            TestGroup.Eq("சுவடி தமிழ்", v.Cell("B21").Value, "Tamil");
            TestGroup.Eq("Ward 3 – நோயாளி ₹500", v.Cell("B22").Value, "mixed script");
            TestGroup.Eq("OK 👍", v.Cell("B23").Value, "emoji");
            TestGroup.Eq("line one\nline two", v.Cell("B24").Value, "line break");
            TestGroup.Eq("He said \"fine\"", v.Cell("B26").Value, "quote");
            TestGroup.Eq("a\tb", v.Cell("B28").Value, "tab");
            TestGroup.Eq("=SUM(1,2)", v.Cell("B29").Value, "formula-like text stays text");
            TestGroup.True(v.Cell("B29").Formula is null, "and has no formula");
            TestGroup.Eq("+91 98765 43210", v.Cell("B30").Value, "+ text");
            TestGroup.Eq(new string('x', 300), v.Cell("B33").Value, "300 characters");
            TestGroup.True(v.PopulatedCells.All(c => c.Formula is null), "no formulas anywhere on the sheet");
        });

        g.Check("LibreOffice-saved Formulas sheet: each result, never the formula; errors as their text", () =>
        {
            var f = Workbook.LoadOds(FixturePath("ods/libre-saved.ods")).Sheets[1];
            TestGroup.Eq(42.0, f.Cell("B4").Value, "sum");
            TestGroup.Eq("Total: 42", f.Cell("B5").Value, "text result");
            TestGroup.Eq(true, f.Cell("B6").Value, "boolean result");
            TestGroup.Eq("#DIV/0!", f.Cell("B7").Value, "division by zero");
            TestGroup.Eq("#N/A", f.Cell("B8").Value, "N/A");
            TestGroup.Eq(new DateTime(2026, 11, 27), f.Cell("B9").Value, "date result");
            TestGroup.Eq(84.0, f.Cell("B10").Value, "other-sheet result");
            TestGroup.True(f.PopulatedCells.All(c => c.Formula is null), "no formulas");
        });

        g.Check("LibreOffice-saved layout: merges, widths, a tall row, a hidden row, a hidden sheet, a Tamil sheet name", () =>
        {
            var wb = Workbook.LoadOds(FixturePath("ods/libre-saved.ods"));
            TestGroup.True(wb.Sheets.Select(s => s.Name).SequenceEqual(new[] { "Values", "Formulas", "Layout", "Hidden sheet", "தரவு 2026" }), "sheet names");
            var l = wb.Sheets[2];
            TestGroup.True(l.MergeRanges.SequenceEqual(new[] { "A1:C1", "A6:A8" }), "merges: " + string.Join(",", l.MergeRanges));
            TestGroup.Eq(40.0, l.Rows[2].Height, "tall row (40 pt)");
            TestGroup.True(l.Rows[2].CustomHeight, "custom height");
            TestGroup.True(l.Rows[3].Hidden, "hidden row");
            TestGroup.Eq("E5 after gap", l.Cell("E5").Value, "after a gap");
            TestGroup.True(Math.Abs(l.Columns[2].Width - 40) < 2.5, $"column B about 40 characters (got {l.Columns[2].Width})");
            TestGroup.Eq(SheetVisibility.Hidden, wb.Sheets[3].Visibility, "hidden sheet");
            TestGroup.Eq(1500.75, wb.Sheets[4].Cell("C2").Value, "Tamil-named sheet");
            TestGroup.Eq(0, wb.LoadWarnings.Count, "no warnings");
            TestGroup.True(!wb.HasMacros, "no macros");
        });

        g.Check("LibreOffice-saved, then saved as xlsx: the values carry over", () =>
        {
            var wb = Workbook.LoadOds(FixturePath("ods/libre-saved.ods"));
            var p = Path.Combine(outputDir, "ods_to_xlsx.xlsx");
            wb.SaveTo(p);
            var back = Workbook.Load(p);
            TestGroup.Eq("  two  spaces  ", back.Sheets[0].Cell("B20").Value, "text");
            TestGroup.Eq(1234.5, back.Sheets[0].Cell("B4").Value, "number");
            TestGroup.Eq("#DIV/0!", back.Sheets[1].Cell("B7").Value, "error text");
        });

        g.Check("A password-protected .ods (LibreOffice) gives a clear OdsFormatException, not a crash", () =>
        {
            var ex = TestGroup.Throws<OdsFormatException>(() => Workbook.LoadOds(FixturePath("ods/libre-saved-password.ods")), "encrypted");
            TestGroup.True(ex.Message.Contains("password-protected"), ex.Message);
            TestGroup.True(ex is SpreadsheetFormatException, "base type");
        });

        foreach (var name in new[] { "excel-saved.ods", "excel-saved-password.ods" })
        {
            var path = FixturePath("ods/" + name);
            if (!File.Exists(path)) { Console.WriteLine($"    SKIP: {name} (Arun's Excel-saved file, not in Fixtures yet)"); continue; }
            if (name.Contains("password"))
                g.Check("Excel-saved, password-protected: a clear OdsFormatException", () => TestGroup.Throws<OdsFormatException>(() => Workbook.LoadOds(path), name));
            else
                g.Check("Excel-saved: the same values as the source workbook", () => SameValuesAsSource(Workbook.LoadOds(path)));
        }
    }

    /// <summary>Every value on the Values sheet equals the source xlsx's (B column), and no formula is kept.</summary>
    internal static void SameValuesAsSource(Workbook wb)
    {
        var src = Workbook.Load(FixturePath("sheets-fixture-source.xlsx")).Sheets[0];
        var v = wb.Sheets[0];
        foreach (var c in src.PopulatedCells.Where(c => c.Column == 2 && c.Row > 1))
        {
            var got = v.FindCell(c.Row, 2)?.Value;
            var want = c.Value;
            if (c.Row == 5) continue;   // 0.1 + 0.2: a writer may keep fewer digits; checked on its own
            if (want is double dw && got is double dg) TestGroup.True(Math.Abs(dw - dg) <= Math.Abs(dw) * 1e-15, $"B{c.Row}: {dw} vs {dg}");
            else TestGroup.Eq(want, got, $"B{c.Row}");
        }
        TestGroup.True(wb.Sheets.SelectMany(s => s.PopulatedCells).All(c => c.Formula is null), "no formulas");
    }

    // ---- Content rules, on small hand-made files ------------------------------------------------------------------

    private static void Content(TestGroup g)
    {
        g.Check("ODF white space: runs count as one space, ends are dropped, text:s / tab / line-break kept exactly", () =>
        {
            var wb = Load(Table("<table:table-row>"
                + Str("<text:p>  a   b  </text:p>")
                + Str("<text:p><text:s text:c=\"3\"/>x<text:tab/>y<text:line-break/>z<text:s/></text:p>")
                + Str("<text:p>one</text:p><text:p>two</text:p>")
                + Str("<text:p>a <text:span>  b</text:span></text:p>")
                + "</table:table-row>"));
            var s = wb.Sheets[0];
            TestGroup.Eq("a b", s.Cell("A1").Value, "collapsed");
            TestGroup.Eq("   x\ty\nz ", s.Cell("B1").Value, "kept exactly");
            TestGroup.Eq("one\ntwo", s.Cell("C1").Value, "two paragraphs");
            TestGroup.Eq("a b", s.Cell("D1").Value, "collapsed across a span");
        });

        g.Check("office:string-value wins over the paragraph text; types: currency, time durations, no type", () =>
        {
            var wb = Load(Table("<table:table-row>"
                + "<table:table-cell office:value-type=\"string\" office:string-value=\"exact  value\"><text:p>shown</text:p></table:table-cell>"
                + "<table:table-cell office:value-type=\"currency\" office:currency=\"INR\" office:value=\"1500.5\"><text:p>₹1,500.50</text:p></table:table-cell>"
                + "<table:table-cell office:value-type=\"time\" office:time-value=\"PT30H15M00.5S\"><text:p>30:15</text:p></table:table-cell>"
                + "<table:table-cell office:value-type=\"time\" office:time-value=\"-PT1H\"><text:p>-01:00</text:p></table:table-cell>"
                + "<table:table-cell><text:p>no type</text:p></table:table-cell>"
                + "<table:table-cell office:value-type=\"float\" office:value=\"oops\"><text:p>shown text</text:p></table:table-cell>"
                + "</table:table-row>"));
            var s = wb.Sheets[0];
            TestGroup.Eq("exact  value", s.Cell("A1").Value, "string-value");
            TestGroup.Eq(1500.5, s.Cell("B1").Value, "currency");
            TestGroup.Eq("₹1,500.50", s.Cell("B1").DisplayText, "currency shown");
            TestGroup.Eq(new DateTime(1899, 12, 31, 6, 15, 0, 500), s.Cell("C1").Value, "30:15:00.5 as a serial time");
            TestGroup.Eq(TimeSpan.FromHours(-1), s.Cell("D1").Value, "negative duration as a TimeSpan");
            TestGroup.Eq("no type", s.Cell("E1").Value, "no type: the text");
            TestGroup.Eq("shown text", s.Cell("F1").Value, "a bad number: the text, never a guess");
        });

        g.Check("Comments, hyperlinks (stored, never followed), covered cells keep their content, macros flagged", () =>
        {
            var content = Table("<table:table-row>"
                + "<table:table-cell office:value-type=\"float\" office:value=\"5\"><office:annotation><dc:creator>Asha Demo</dc:creator><dc:date>2026-03-15T10:00:00</dc:date><text:p>check</text:p><text:p>this</text:p></office:annotation><text:p>5</text:p></table:table-cell>"
                + "<table:table-cell office:value-type=\"string\"><text:p><text:a xlink:href=\"https://example.com/ward\">Ward page</text:a></text:p></table:table-cell>"
                + "<table:table-cell office:value-type=\"string\"><text:p><text:a xlink:href=\"#Sheet1.A1\">top</text:a></text:p></table:table-cell>"
                + "<table:table-cell table:number-columns-spanned=\"2\" office:value-type=\"string\"><text:p>merged</text:p></table:table-cell>"
                + "<table:covered-table-cell office:value-type=\"string\"><text:p>under the merge</text:p></table:covered-table-cell>"
                + "</table:table-row>");
            var wb = Load(Package(content, extra: new Dictionary<string, string> { ["Basic/Standard/Module1.xml"] = "<x/>" }));
            var s = wb.Sheets[0];
            TestGroup.Eq(5.0, s.Cell("A1").Value, "value under a comment");
            var cm = s.Comments.Single();
            TestGroup.Eq("Asha Demo", cm.Author, "comment author");
            TestGroup.Eq("check\nthis", cm.Text, "comment text");
            TestGroup.Eq("5", s.Cell("A1").DisplayText, "the comment is not the cell text");
            TestGroup.Eq("https://example.com/ward", s.Hyperlinks.Single(h => h.Reference == "B1").Target, "external link");
            TestGroup.Eq("Sheet1.A1", s.Hyperlinks.Single(h => h.Reference == "C1").Location, "internal link");
            TestGroup.Eq("Ward page", s.Cell("B1").Value, "link text");
            TestGroup.True(s.MergeRanges.SequenceEqual(new[] { "D1:E1" }), "merge");
            TestGroup.Eq("under the merge", s.Cell("E1").Value, "covered cell content kept (never dropped)");
            TestGroup.True(wb.HasMacros, "macros flagged, never run");
        });

        g.Check("A non-seekable stream works and is left open; DisplayCulture carries over", () =>
        {
            var bytes = File.ReadAllBytes(FixturePath("ods/libre-saved.ods"));
            var ms = new MemoryStream(bytes);
            var wb = Workbook.LoadOds(new OneWay(ms), new XlsxReaderOptions { DisplayCulture = new System.Globalization.CultureInfo("en-IN") });
            TestGroup.Eq("en-IN", wb.DisplayCulture.Name, "culture");
            TestGroup.True(ms.CanRead, "left open");
        });
    }

    // ---- Hostile files ---------------------------------------------------------------------------------------------

    private static void Hostile(TestGroup g)
    {
        g.Check("Repeat bombs: a billion repeated rows or 16,384 × 1,000,000 cells stop at MaxCells before expanding", () =>
        {
            var rows = Table("<table:table-row table:number-rows-repeated=\"1000000000\"><table:table-cell office:value-type=\"float\" office:value=\"1\"/></table:table-row>");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var ex = TestGroup.Throws<OdsLimitExceededException>(() => Load(rows), "rows");
            TestGroup.True(ex.LimitName is "MaxRowsPerSheet" or "MaxCells", ex.LimitName);
            var cells = Table("<table:table-row table:number-rows-repeated=\"1000\"><table:table-cell table:number-columns-repeated=\"16384\" office:value-type=\"float\" office:value=\"1\"/></table:table-row>");
            TestGroup.Eq("MaxCells", TestGroup.Throws<OdsLimitExceededException>(() => Load(cells), "cells").LimitName, "cells");
            TestGroup.True(sw.Elapsed.TotalSeconds < 5, "stopped before expanding: " + sw.Elapsed);
            TestGroup.True(ex is SpreadsheetLimitExceededException and IOException, "base types");
        });

        g.Check("Empty filler rows and cells (as LibreOffice writes a million of them) cost nothing", () =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var wb = Load(Table("<table:table-row><table:table-cell office:value-type=\"string\"><text:p>a</text:p></table:table-cell><table:table-cell table:number-columns-repeated=\"2000000000\"/></table:table-row>"
                + "<table:table-row table:number-rows-repeated=\"2000000000\"><table:table-cell table:number-columns-repeated=\"2000000000\"/></table:table-row>"));
            TestGroup.Eq(1, wb.Sheets[0].PopulatedCells.Count(), "one cell");
            TestGroup.True(sw.Elapsed.TotalSeconds < 2, "fast: " + sw.Elapsed);
        });

        g.Check("Cells beyond Excel's grid are left out and reported (with the limits off)", () =>
        {
            var o = XlsxReaderOptions.ForTrustedInput();
            var wb = Workbook.LoadOds(new MemoryStream(Package(Table(
                "<table:table-row table:number-rows-repeated=\"1048575\"><table:table-cell/></table:table-row>"
                + "<table:table-row table:number-rows-repeated=\"3\"><table:table-cell office:value-type=\"float\" office:value=\"1\"/><table:table-cell table:number-columns-repeated=\"16382\"/><table:table-cell table:number-columns-repeated=\"2\" office:value-type=\"float\" office:value=\"2\"/></table:table-row>"))), o);
            var s = wb.Sheets[0];
            TestGroup.Eq(1.0, s.Cell(1_048_576, 1).Value, "last grid row kept");
            TestGroup.Eq(2.0, s.Cell(1_048_576, 16_384).Value, "last grid column kept");
            var w = wb.LoadWarnings.Single();
            TestGroup.Eq(LoadWarningKind.CellsOutsideGrid, w.Kind, "warning");
            TestGroup.Eq(7L, w.Count, "2 rows × 3 cells beyond the last row + 1 cell beyond the last column");
        });

        g.Check("Zip limits apply (entries, ratio); a DTD is refused; deep nesting stops at 1,000 levels", () =>
        {
            var many = new Dictionary<string, string>();
            for (int i = 0; i < 20_001; i++) many["junk/" + i] = "";   // the default MaxPackageEntries is 20,000
            TestGroup.Eq("MaxPackageEntries", TestGroup.Throws<OdsLimitExceededException>(() => Load(Package(Table(""), many)), "entries").LimitName, "entries");
            var bomb = Package(Table("<table:table-row>" + Str("<text:p>" + new string('a', 4 * 1024 * 1024) + "</text:p>") + "</table:table-row>"));
            TestGroup.Eq("MaxCompressionRatio", TestGroup.Throws<OdsLimitExceededException>(() => Load(bomb), "ratio").LimitName, "ratio");
            var dtd = Package("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY e \"boom\">]>" + Head + "<office:body/></office:document-content>", raw: true);
            TestGroup.Throws<OdsFormatException>(() => Load(dtd), "DTD");
            var deep = new StringBuilder();
            for (int i = 0; i < 5000; i++) deep.Append("<text:span>");
            var nested = Package(Table("<table:table-row>" + Str("<text:p>" + deep + "</text:p>") + "</table:table-row>"));
            TestGroup.Throws<OdsFormatException>(() => Load(nested), "deep nesting");
        });

        g.Check("Not an .ods: an xlsx (with a hint), a text document, no content.xml, not a zip — each a clear OdsFormatException", () =>
        {
            var xlsx = File.ReadAllBytes(FixturePath("sheets-fixture-source.xlsx"));
            TestGroup.True(TestGroup.Throws<OdsFormatException>(() => Load(xlsx), "xlsx").Message.Contains("Workbook.Load"), "hint");
            TestGroup.True(TestGroup.Throws<OdsFormatException>(() => Load(Package(Table(""), mimetype: "application/vnd.oasis.opendocument.text")), "odt").Message.Contains("not a spreadsheet"), "odt");
            TestGroup.Throws<OdsFormatException>(() => Load(Package(null)), "no content.xml");
            TestGroup.Throws<OdsFormatException>(() => Load(Encoding.UTF8.GetBytes("not a zip at all")), "not a zip");
            TestGroup.Throws<OdsFormatException>(() => Load(Package(Head + "<office:body><office:spreadsheet/></office:body></office:document-content>", raw: true)), "no sheets");
            TestGroup.Throws<OdsFormatException>(() => Load(Package(Table("<table:table-row>").Replace("</table:table></office:spreadsheet>", ""), raw: true)), "malformed XML");
        });

        g.Check("Fuzz: 1,500 mutated copies of the LibreOffice file give a workbook or a documented exception", () =>
        {
            var good = File.ReadAllBytes(FixturePath("ods/libre-saved.ods"));
            var rnd = new Random(2301);
            for (int i = 0; i < 1500; i++)
            {
                var b = (byte[])good.Clone();
                int n = rnd.Next(1, 8);
                for (int k = 0; k < n; k++) b[rnd.Next(b.Length)] = (byte)rnd.Next(256);
                if (i % 5 == 0) Array.Resize(ref b, rnd.Next(b.Length));
                try { Load(b); }
                catch (OdsFormatException) { }
                catch (OdsLimitExceededException) { }
            }
        });

        g.Check("Cancellation", () =>
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            TestGroup.Throws<OperationCanceledException>(() => Workbook.LoadOds(FixturePath("ods/libre-saved.ods"), new XlsxReaderOptions { CancellationToken = cts.Token }), "cancelled");
        });
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------------

    private static Workbook Load(byte[] package) => Workbook.LoadOds(new MemoryStream(package));
    private static Workbook Load(string content) => Load(Package(content, raw: true));

    private static string Str(string paragraphs) => "<table:table-cell office:value-type=\"string\">" + paragraphs + "</table:table-cell>";

    private static string Table(string rows)
        => Head + "<office:body><office:spreadsheet><table:table table:name=\"Sheet1\">" + rows + "</table:table></office:spreadsheet></office:body></office:document-content>";

    private static byte[] Package(string? content, Dictionary<string, string>? extra = null, string mimetype = "application/vnd.oasis.opendocument.spreadsheet", bool raw = false)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "mimetype", mimetype, CompressionLevel.NoCompression);
            Add(zip, "META-INF/manifest.xml", "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\"><manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + mimetype + "\"/></manifest:manifest>", CompressionLevel.Optimal);
            if (content is not null) Add(zip, "content.xml", content, CompressionLevel.Optimal);
            if (extra is not null) foreach (var (k, v) in extra) Add(zip, k, v, CompressionLevel.Fastest);
        }
        return ms.ToArray();
    }

    private static void Add(ZipArchive zip, string name, string text, CompressionLevel level)
    {
        var e = zip.CreateEntry(name, level);
        using var s = e.Open();
        var b = new UTF8Encoding(false).GetBytes(text);
        s.Write(b, 0, b.Length);
    }

    private sealed class OneWay : Stream
    {
        private readonly Stream _s;
        public OneWay(Stream s) { _s = s; }
        public override int Read(byte[] buffer, int offset, int count) => _s.Read(buffer, offset, count);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

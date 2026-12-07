using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Chuvadi.Sheets.Csv;
using Chuvadi.Sheets.Internal;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.ManualTests;

/// <summary>
/// 2.3.0, D-436 (Arun, 27 Nov): the Excel-check fixes (en-GB "Sep", the time-only format), Audit B's re-check items
/// (SEC-01 pre-count, NEW-B limit errors, NEW-A text cap, NEW-E sheet names) and F2 (the element and attribute budget
/// for XML parts loaded as trees); D-437 (30 Nov): the password to modify (&lt;fileSharing&gt;). All data is fictional (D-60).
/// </summary>
public static class Fixes230Test
{
    public static void Run(string outputDir)
    {
        var g = new TestGroup("fixes230", "2.3.0 D-436/D-437: en-GB Sep, time-only format, SEC-01, NEW-A, NEW-B, NEW-E, F2, MaxAttributesPerElement, F1, password to modify");
        ExcelChecks(g, outputDir);
        LimitErrors(g);
        PreCount(g);
        TextCap(g);
        SheetNames(g);
        TreeBudget(g);
        AttributesPerElement(g);
        EncryptedPackages(g);
        WriteProtectionChecks(g);
        g.Finish();
    }

    // ---- The Excel-check decisions -------------------------------------------------------------------------------------

    private static void ExcelChecks(TestGroup g, string outputDir)
    {
        g.Check("en-GB: mmm shows Excel's 'Sep' (not .NET's 'Sept'); the other months and en-US are unchanged", () =>
        {
            var gb = CultureInfo.GetCultureInfo("en-GB");
            var sep = new DateTime(2023, 9, 5);
            TestGroup.Eq("05-Sep-23", NumberFormatter.Format(sep, "dd-mmm-yy", new NumberFormatOptions { Culture = gb }), "en-GB September");
            TestGroup.Eq("05-Sep-2023", NumberFormatter.Format(sep, "dd-mmm-yyyy", new NumberFormatOptions { Culture = gb }), "en-GB September, 4-digit year");
            TestGroup.Eq("September", NumberFormatter.Format(sep, "mmmm", new NumberFormatOptions { Culture = gb }), "en-GB full name unchanged");
            TestGroup.Eq("05-Mar-23", NumberFormatter.Format(new DateTime(2023, 3, 5), "dd-mmm-yy", new NumberFormatOptions { Culture = gb }), "en-GB March");
            TestGroup.Eq("05-Sep-23", NumberFormatter.Format(sep, "dd-mmm-yy", new NumberFormatOptions { Culture = CultureInfo.GetCultureInfo("en-US") }), "en-US unchanged");
        });

        g.Check("time-only values: TimeOnly and dates on 30 Dec 1899 are written with DefaultTimeFormat (hh:mm:ss), so Excel shows just the time", () =>
        {
            var wb = new Workbook();
            var s = wb.AddSheet("Times");
            s.Cell("A1").Value = new TimeOnly(18, 0, 0);
            s.Cell("A2").Value = new DateTime(1899, 12, 30, 18, 0, 0);              // how Excel and the .ods reader hold a time
            s.Cell("A3").Value = new DateTimeOffset(1899, 12, 30, 9, 30, 0, TimeSpan.Zero);
            s.Cell("A4").Value = new DateTime(2026, 11, 27, 18, 0, 0);              // a date and time: unchanged
            s.Cell("A5").Value = new DateTime(2026, 11, 27);                        // a date: unchanged
            s.Cell("A6").Value = new TimeOnly(7, 5, 0);
            s.Cell("A6").Style = new CellStyleBuilder().Format("h:mm AM/PM").Build();   // an explicit style wins
            var path = Path.Combine(outputDir, "d436-time-only.xlsx");
            wb.SaveTo(path);
            var back = Workbook.Load(path).Sheets[0];
            TestGroup.Eq("hh:mm:ss", back.Cell("A1").Style?.NumberFormat, "TimeOnly format");
            TestGroup.Eq("18:00:00", back.Cell("A1").DisplayText, "TimeOnly shows");
            TestGroup.Eq("hh:mm:ss", back.Cell("A2").Style?.NumberFormat, "day-0 DateTime format");
            TestGroup.Eq("18:00:00", back.Cell("A2").DisplayText, "day-0 DateTime shows (was 1900-01-00 18:00:00)");
            TestGroup.Eq("09:30:00", back.Cell("A3").DisplayText, "day-0 DateTimeOffset shows");
            TestGroup.Eq("yyyy-mm-dd hh:mm:ss", back.Cell("A4").Style?.NumberFormat, "date and time unchanged");
            TestGroup.Eq("yyyy-mm-dd", back.Cell("A5").Style?.NumberFormat, "date unchanged");
            TestGroup.Eq("7:05 AM", back.Cell("A6").DisplayText, "explicit style wins");

            // The option, through the streaming writer too.
            var ms = new MemoryStream();
            using (var w = XlsxWriter.Create(ms, new XlsxWriterOptions { DefaultTimeFormat = "h:mm" }))
            {
                using (var ws = w.AddSheet("S")) ws.WriteRow(new TimeOnly(18, 0), new DateTime(1899, 12, 30, 6, 15, 0));
                w.Save();
            }
            var st = Workbook.Load(new MemoryStream(ms.ToArray())).Sheets[0];
            TestGroup.Eq("18:00", st.Cell("A1").DisplayText, "DefaultTimeFormat = h:mm, TimeOnly");
            TestGroup.Eq("6:15", st.Cell("B1").DisplayText, "DefaultTimeFormat = h:mm, day-0 DateTime");
        });

        g.Check("the .ods time cell from Arun's check: .ods → xlsx shows 18:00:00 (it showed 1900-01-00 18:00:00)", () =>
        {
            var wb = Workbook.LoadOds(OdsTest.FixturePath("ods/libre-saved.ods"));
            var path = Path.Combine(outputDir, "d436-from-ods.xlsx");
            wb.SaveTo(path);
            var back = Workbook.Load(path);
            var times = back.Sheets.SelectMany(s => s.PopulatedCells).Where(c => c.Value is DateTime dt && dt.Date == new DateTime(1899, 12, 30)).ToList();
            TestGroup.True(times.Count > 0, "the fixture has a time-only cell");
            foreach (var c in times)
            {
                TestGroup.Eq("hh:mm:ss", c.Style?.NumberFormat, $"{c.Address} format");
                TestGroup.True(!c.DisplayText.StartsWith("1900", StringComparison.Ordinal), $"{c.Address} shows {c.DisplayText}");
            }
        });
    }

    // ---- NEW-B: every limit error names its option, the value and how to raise it -------------------------------------

    private static void LimitErrors(TestGroup g)
    {
        g.Check("NEW-B: MaxPartBytes is XlsxLimitExceededException (was InvalidDataException), from Workbook.Load and XlsxReader", () =>
        {
            var bytes = SmallWorkbook();
            var o = new XlsxReaderOptions { MaxPartBytes = 100 };
            foreach (var (name, act) in new (string, Action)[]
            {
                ("Workbook.Load", () => Workbook.Load(new MemoryStream(bytes), null, o)),
                ("XlsxReader.Open", () => { using var r = XlsxReader.Open(new MemoryStream(bytes), null, o); foreach (var _ in r.Sheet(1).Rows) { } }),
            })
            {
                var ex = TestGroup.Throws<XlsxLimitExceededException>(act, name);
                TestGroup.Eq("MaxPartBytes", ex.LimitName, name + " LimitName");
                TestGroup.Eq(100d, ex.Limit, name + " Limit");
                TestGroup.True(ex.Actual > 100, name + " Actual");
                TestGroup.True(ex is IOException, name + " still an IOException");
                Message(ex, "XlsxReaderOptions.MaxPartBytes", "XlsxReaderOptions.ForTrustedInput()");
            }
        });

        g.Check("NEW-B: every format's limit message names the option class, the value found, the limit and how to raise it", () =>
        {
            var cells = TestGroup.Throws<XlsxLimitExceededException>(() => Workbook.Load(new MemoryStream(SmallWorkbook()), null, new XlsxReaderOptions { MaxCells = 1 }), "MaxCells");
            Message(cells, "XlsxReaderOptions.MaxCells exceeded (2 > 1)", "raise XlsxReaderOptions.MaxCells", "ForTrustedInput()");
            var csv = TestGroup.Throws<CsvLimitExceededException>(() => Workbook.LoadCsv(new MemoryStream(Encoding.UTF8.GetBytes("a\nb\nc\n")), new CsvReaderOptions { MaxRows = 2 }), "CSV");
            Message(csv, "CsvReaderOptions.MaxRows exceeded (3 > 2)", "CsvReaderOptions.ForTrustedInput()");
            var ods = TestGroup.Throws<OdsLimitExceededException>(() => Workbook.LoadOds(OdsTest.FixturePath("ods/libre-saved.ods"), new XlsxReaderOptions { MaxPartBytes = 200 }), "ods MaxPartBytes");
            TestGroup.Eq("MaxPartBytes", ods.LimitName, "ods LimitName");
            Message(ods, "XlsxReaderOptions.MaxPartBytes exceeded", "ForTrustedInput()");
            TestGroup.True(ods.Message.IndexOf("exceeded", StringComparison.Ordinal) == ods.Message.LastIndexOf("exceeded", StringComparison.Ordinal),
                "ods: the message is not repeated inside itself: " + ods.Message);
            var ratio = new XlsxLimitExceededException("MaxCompressionRatio", 500, 512.34, "entry 'x' looks like a decompression bomb.");
            Message(ratio, "(512.34 > 500)", "entry 'x' looks like a decompression bomb. To read");
        });
    }

    private static void Message(Exception ex, params string[] parts)
    {
        foreach (var p in parts)
            TestGroup.True(ex.Message.Contains(p, StringComparison.Ordinal), $"message has '{p}': {ex.Message}");
    }

    // ---- SEC-01: the pre-count ------------------------------------------------------------------------------------------

    private static void PreCount(TestGroup g)
    {
        g.Check("SEC-01 xlsx: a workbook over MaxCells is refused before its cells are kept; at the limit it loads", () =>
        {
            var over = NumbersWorkbook(rows: 40_000, cols: 10);    // 400,000 cells, about 8 MB of sheet XML
            var at = NumbersWorkbook(rows: 20_000, cols: 10);      // 200,000 cells
            var o = new XlsxReaderOptions { MaxCells = 200_000 };
            long before = GC.GetAllocatedBytesForCurrentThread();
            var ex = TestGroup.Throws<XlsxLimitExceededException>(() => Workbook.Load(new MemoryStream(over), null, o), "over");
            long refused = GC.GetAllocatedBytesForCurrentThread() - before;
            TestGroup.Eq("MaxCells", ex.LimitName, "LimitName");
            Message(ex, "counted before loading", "XlsxReaderOptions.MaxCells exceeded (200,001 > 200,000)");
            before = GC.GetAllocatedBytesForCurrentThread();
            var wb = Workbook.Load(new MemoryStream(at), null, o);
            long loaded = GC.GetAllocatedBytesForCurrentThread() - before;
            TestGroup.Eq(200_000, wb.Sheets[0].PopulatedCells.Count(), "at the limit: every cell loads");
            Console.WriteLine($"          refused after {refused / 1048576.0:F1} MB allocated; loading 200,000 cells allocates {loaded / 1048576.0:F1} MB");
            TestGroup.True(refused < loaded / 2, $"refused before keeping cells ({refused:N0} bytes against {loaded:N0} to load the cells)");
        });

        g.Check("SEC-01 xlsx: the count takes only cells Load keeps (empty <c/>, duplicates, out-of-grid), so it never refuses a file Load accepts", () =>
        {
            var sb = new StringBuilder();
            for (int r = 1; r <= 3_000; r++)
            {
                sb.Append($"<row r=\"{r}\">");
                sb.Append($"<c r=\"A{r}\"><v>{r}</v></c>");                                   // kept
                for (int k = 0; k < 40; k++) sb.Append($"<c r=\"{Col(k + 2)}{r}\" s=\"0\"/>");   // empty: not kept
                sb.Append($"<c r=\"XFE{r}\"><v>7</v></c>");                                  // outside the grid: not kept
                sb.Append($"<c r=\"A{r}\"><v>{r}</v></c>");                                   // the same position again: kept once
                sb.Append("</row>");
            }
            var bytes = ZipWorkbook(sb.ToString());
            var wb = Workbook.Load(new MemoryStream(bytes), null, new XlsxReaderOptions { MaxCells = 3_000 });
            TestGroup.Eq(3_000, wb.Sheets[0].PopulatedCells.Count(), "exactly at the limit, with ~45 bytes of empty cells per kept one");
        });

        g.Check("SEC-01 xlsx: a small workbook doesn't run the count (the parts can't hold MaxCells cells)", () =>
        {
            TestGroup.True(CellPreCount.MinBytesPerCell == 10, "minimum bytes per cell");
            var wb = Workbook.Load(new MemoryStream(NumbersWorkbook(rows: 100, cols: 10)), null, new XlsxReaderOptions { MaxCells = 1_000 });
            TestGroup.Eq(1_000, wb.Sheets[0].PopulatedCells.Count(), "loads");
            TestGroup.Throws<XlsxLimitExceededException>(() => Workbook.Load(new MemoryStream(NumbersWorkbook(rows: 101, cols: 10)), null, new XlsxReaderOptions { MaxCells = 1_000 }), "still refused while loading");
        });

        g.Check("SEC-01 .ods: 6,000,000 cells from a tiny content.xml (repeat counts) are refused before any is kept", () =>
        {
            var rows = new StringBuilder();
            for (int r = 0; r < 6_000; r++)
                rows.Append("<table:table-row><table:table-cell office:value-type=\"float\" office:value=\"1\" table:number-columns-repeated=\"1000\"/></table:table-row>");
            var ods = OdsPackage(rows.ToString());
            long before = GC.GetAllocatedBytesForCurrentThread();
            var ex = TestGroup.Throws<OdsLimitExceededException>(() => Workbook.LoadOds(new MemoryStream(ods)), "default MaxCells");
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            TestGroup.Eq("MaxCells", ex.LimitName, "LimitName");
            Message(ex, "counted before loading");
            Console.WriteLine($"          .ods file {ods.Length:N0} bytes: refused after {used / 1048576.0:F1} MB allocated (2.2.1's way kept 4,000,000 cells first)");
            TestGroup.True(used < 64L * 1024 * 1024, $"allocated {used / 1048576.0:F0} MB");
            var ok = Workbook.LoadOds(new MemoryStream(OdsPackage(rows.ToString(0, rows.Length / 6_000 * 40))), new XlsxReaderOptions { MaxCells = 40_000 });
            TestGroup.Eq(40_000, ok.Sheets[0].PopulatedCells.Count(), "40 rows of 1,000 with MaxCells = 40,000: exactly the limit, loads");
            TestGroup.Throws<OdsLimitExceededException>(() => Workbook.LoadOds(new MemoryStream(OdsPackage(rows.ToString(0, rows.Length / 6_000 * 41))), new XlsxReaderOptions { MaxCells = 40_000 }), "41 rows: refused");
        });
    }

    // ---- NEW-A: text joining ---------------------------------------------------------------------------------------------

    private static void TextCap(TestGroup g)
    {
        g.Check("NEW-A: the audit's rule (A1 of 30,000 characters joined 2,000 times) gives #VALUE! at once, as Excel does past 32,767 characters", () =>
        {
            var formula = "LEN(" + string.Join("&", Enumerable.Repeat("$A$1", 2_000)) + ")>0";
            var rule = new ConditionalRule(ConditionalRuleType.Expression) { Style = new DifferentialStyle { Bold = true } };
            rule.Formulas.Add(formula);
            var src = new DictSource(new Dictionary<(int, int), object?> { [(1, 1)] = new string('a', 30_000) });
            var sw = Stopwatch.StartNew();
            long before = GC.GetAllocatedBytesForCurrentThread();
            var res = new ConditionalFormatEvaluator(new[] { new ConditionalFormatting(new[] { "A1" }, new[] { rule }) }, null, src).Evaluate(1, 1);
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine($"          {sw.ElapsedMilliseconds} ms, {used / 1048576.0:F1} MB allocated (2.2.1: 36 s, 1.3 GB)");
            TestGroup.True(sw.ElapsedMilliseconds < 2_000, "quick");
            TestGroup.True(used < 32L * 1024 * 1024, "small");
            TestGroup.True(res is null || !res.Bold.GetValueOrDefault(), "the rule does not apply (#VALUE! is not TRUE)");
        });

        g.Check("NEW-A: joining up to 32,767 characters works; one more is #VALUE!", () =>
        {
            var src = new DictSource(new Dictionary<(int, int), object?> { [(1, 1)] = new string('a', 32_766) });
            TestGroup.Eq(32_767d, Eval("LEN(A1&\"b\")", src), "32,767 characters");
            TestGroup.Eq(new FormulaError("#VALUE!"), Eval("A1&\"bc\"", src), "32,768 characters");
            TestGroup.Eq(true, Eval("ISERROR(A1&A1)", src), "ISERROR sees it");
            TestGroup.Eq("ab", Eval("\"a\"&\"b\"", src), "ordinary joining unchanged");
        });
    }

    private static object? Eval(string formula, ICellValueSource src)
        => MiniFormula.Parse(formula).Evaluate(new MiniFormula.EvalContext
        {
            Source = src, Row = 1, Column = 2, AnchorRow = 1, AnchorColumn = 2, Today = new DateTime(2026, 11, 27),
        });

    // ---- NEW-E: sheet names ----------------------------------------------------------------------------------------------

    private static void SheetNames(TestGroup g)
    {
        g.Check("NEW-E: a sheet name the writer refuses is refused at load (xlsx and .ods), so a loaded workbook always saves", () =>
        {
            foreach (var bad in new[] { "a:b", "a/b", "a?b", "a*b", "[a]", "'quoted'", new string('x', 32) })
            {
                var x = TestGroup.Throws<XlsxFormatException>(() => Workbook.Load(new MemoryStream(ZipWorkbook("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>", sheetName: bad))), "xlsx " + bad);
                TestGroup.True(x.Message.Contains(bad, StringComparison.Ordinal), "xlsx message names it: " + x.Message);
                var escaped = System.Security.SecurityElement.Escape(bad);
                var o = TestGroup.Throws<OdsFormatException>(() => Workbook.LoadOds(new MemoryStream(OdsPackage("<table:table-row><table:table-cell office:value-type=\"float\" office:value=\"1\"/></table:table-row>", escaped))), "ods " + bad);
                TestGroup.True(o.Message.Contains(bad, StringComparison.Ordinal), "ods message names it: " + o.Message);
            }
            // Names Excel allows still load and save.
            foreach (var good in new[] { "தரவு 2026", "Q1 (draft)", "a'b", new string('x', 31) })
            {
                var wb = Workbook.Load(new MemoryStream(ZipWorkbook("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>", sheetName: good)));
                TestGroup.Eq(good, wb.Sheets[0].Name, "loads " + good);
                wb.SaveTo(new MemoryStream());
            }
        });
    }

    // ---- F2: elements and attributes of the parts loaded as trees ------------------------------------------------------

    private static void TreeBudget(TestGroup g)
    {
        g.Check("F2: MaxElements and MaxAttributes bound styles.xml (and every part loaded as a tree), with defaults; ForTrustedInput lifts them", () =>
        {
            var o = new XlsxReaderOptions();
            TestGroup.Eq(2_000_000L, o.MaxElements, "default MaxElements");
            TestGroup.Eq(4_000_000L, o.MaxAttributes, "default MaxAttributes");
            var t = XlsxReaderOptions.ForTrustedInput();
            TestGroup.True(t.MaxElements is null && t.MaxAttributes is null, "ForTrustedInput lifts both");
            TestGroup.Throws<ArgumentOutOfRangeException>(() => new XlsxReaderOptions { MaxElements = 0 }, "MaxElements 0");
            TestGroup.Throws<ArgumentOutOfRangeException>(() => new XlsxReaderOptions { MaxAttributes = -1 }, "MaxAttributes -1");

            var styles = new StringBuilder("<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            for (int e = 0; e < 300; e++)
            {
                styles.Append("<extLst");
                for (int a = 0; a < 100; a++) styles.Append($" a{a}=\"{e}\"");
                styles.Append("/>");
            }
            styles.Append("</styleSheet>");
            var bytes = ZipWorkbook("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>", styles: styles.ToString());
            Workbook.Load(new MemoryStream(bytes));   // 30,000 attributes: well under the defaults
            var ea = TestGroup.Throws<XlsxLimitExceededException>(() => Workbook.Load(new MemoryStream(bytes), null, new XlsxReaderOptions { MaxAttributes = 20_000 }), "MaxAttributes");
            TestGroup.Eq("MaxAttributes", ea.LimitName, "LimitName");
            Message(ea, "XlsxReaderOptions.MaxAttributes exceeded (20,", "styles.xml", "ForTrustedInput()");
            var ee = TestGroup.Throws<XlsxLimitExceededException>(() => Workbook.Load(new MemoryStream(bytes), null, new XlsxReaderOptions { MaxElements = 100 }), "MaxElements");
            TestGroup.Eq("MaxElements", ee.LimitName, "LimitName");
            var sr = TestGroup.Throws<XlsxLimitExceededException>(() => XlsxReader.Open(new MemoryStream(bytes), null, new XlsxReaderOptions { MaxElements = 100 }).Dispose(), "XlsxReader too");
            TestGroup.Eq("MaxElements", sr.LimitName, "streaming LimitName");
            Workbook.Load(new MemoryStream(bytes), null, new XlsxReaderOptions { MaxElements = null, MaxAttributes = null });
        });

        g.Check("F2: sheet data is not counted (it is read in one pass): 300,000 cells load with MaxElements = 1,000", () =>
        {
            var wb = Workbook.Load(new MemoryStream(NumbersWorkbook(rows: 30_000, cols: 10)), null, new XlsxReaderOptions { MaxElements = 1_000 });
            TestGroup.Eq(300_000, wb.Sheets[0].PopulatedCells.Count(), "cells");
        });
    }

    // ---- MaxAttributesPerElement (train-base 5, layer 1e: the shared raw-text scanner) ----------------------------------

    private static string Tag(string name, int attributes, string inner = "")
    {
        var sb = new StringBuilder("<").Append(name);
        for (int i = 0; i < attributes; i++) sb.Append(" x").Append(i).Append("=\"1\"");
        return inner.Length == 0 ? sb.Append("/>").ToString() : sb.Append('>').Append(inner).Append("</").Append(name).Append('>').ToString();
    }

    private static void AttributesPerElement(TestGroup g)
    {
        g.Check("MaxAttributesPerElement: default 1,000 (the family's), ForTrustedInput lifts it; 1,000 on one tag loads, 1,001 is refused, in the sheet, styles and .ods", () =>
        {
            TestGroup.Eq(1_000, new XlsxReaderOptions().MaxAttributesPerElement, "default");
            TestGroup.True(XlsxReaderOptions.ForTrustedInput().MaxAttributesPerElement is null, "ForTrustedInput");
            TestGroup.Throws<ArgumentOutOfRangeException>(() => new XlsxReaderOptions { MaxAttributesPerElement = 0 }, "0");

            // A <c> with r and 999 more attributes: 1,000 in all.
            string Cell(int extra) => "<row r=\"1\">" + Tag("c", extra, "<v>1</v>").Replace("<c x0=", "<c r=\"A1\" x0=") + "</row>";
            var ok = ZipWorkbook(Cell(999));
            TestGroup.Eq(1d, Workbook.Load(new MemoryStream(ok)).Sheets[0].Cell("A1").Value, "1,000 attributes load");
            var over = ZipWorkbook(Cell(1_000));
            var ex = TestGroup.Throws<XlsxLimitExceededException>(() => Workbook.Load(new MemoryStream(over)), "1,001 in the sheet");
            TestGroup.Eq("MaxAttributesPerElement", ex.LimitName, "LimitName");
            Message(ex, "XlsxReaderOptions.MaxAttributesPerElement exceeded (1,001 > 1,000)", "sheet1.xml", "ForTrustedInput()");
            var st = TestGroup.Throws<XlsxLimitExceededException>(() =>
            {
                using var r = XlsxReader.Open(new MemoryStream(over));
                foreach (var _ in r.Sheet(1).Rows) { }
            }, "the streaming reader too");
            TestGroup.Eq("MaxAttributesPerElement", st.LimitName, "streaming LimitName");
            TestGroup.Eq(1d, Workbook.Load(new MemoryStream(over), null, new XlsxReaderOptions { MaxAttributesPerElement = null }).Sheets[0].Cell("A1").Value, "null: loads");
            TestGroup.Eq(1d, Workbook.Load(new MemoryStream(over), null, new XlsxReaderOptions { MaxAttributesPerElement = 2_000 }).Sheets[0].Cell("A1").Value, "raised: loads");

            var styles = $"<styleSheet xmlns=\"{Main}\">" + Tag("extLst", 1_001) + "</styleSheet>";
            var sx = TestGroup.Throws<XlsxLimitExceededException>(() => Workbook.Load(new MemoryStream(ZipWorkbook("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>", styles: styles))), "styles.xml");
            Message(sx, "styles.xml");

            var ods = OdsPackage("<table:table-row>" + Tag("table:table-cell", 1_001).Replace("<table:table-cell x0=", "<table:table-cell office:value-type=\"float\" office:value=\"1\" x0=") + "</table:table-row>");
            var ox = TestGroup.Throws<OdsLimitExceededException>(() => Workbook.LoadOds(new MemoryStream(ods)), ".ods");
            TestGroup.Eq("MaxAttributesPerElement", ox.LimitName, ".ods LimitName");
        });

        g.Check("MaxAttributesPerElement: one tag of 3,000,000 attributes is refused before the XML reader holds it (it took about 1 GB)", () =>
        {
            var row = "<row r=\"1\">" + Tag("c", 3_000_000) + "</row>";
            var bytes = ZipWorkbook(row);
            long before = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            var ex = TestGroup.Throws<XlsxLimitExceededException>(() => Workbook.Load(new MemoryStream(bytes)), "huge tag");
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine($"          {bytes.Length:N0}-byte file: refused in {sw.ElapsedMilliseconds} ms after {used / 1048576.0:F1} MB allocated");
            TestGroup.Eq("MaxAttributesPerElement", ex.LimitName, "LimitName");
            TestGroup.True(used < 64L * 1024 * 1024, $"allocated {used / 1048576.0:F0} MB");
        });

        g.Check("MaxAttributesPerElement on: a part that declares an encoding other than UTF-8 or UTF-16 is refused, as OPC requires (null turns the check off)", () =>
        {
            var bytes = ZipWorkbook("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>", sheetPrefix: "<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>");
            var ex = TestGroup.Throws<XlsxFormatException>(() => Workbook.Load(new MemoryStream(bytes)), "ISO-8859-1");
            Message(ex, "ISO-8859-1");
            TestGroup.Eq(1d, Workbook.Load(new MemoryStream(bytes), null, new XlsxReaderOptions { MaxAttributesPerElement = null }).Sheets[0].Cell("A1").Value, "null: the 2.2.1 behaviour");
            var utf8 = ZipWorkbook("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>", sheetPrefix: "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            TestGroup.Eq(1d, Workbook.Load(new MemoryStream(utf8)).Sheets[0].Cell("A1").Value, "UTF-8 declared: loads");
        });
    }

    // ---- F1: encrypted .xlsx on the shared S1–S3 fix (train-base 5, layer 1f) ------------------------------------------

    private static void EncryptedPackages(TestGroup g)
    {
        g.Check("F1 (S1): an encrypted file with a self-pointing DIFAT sector is refused at once, with any password (it took 4.1 GB)", () =>
        {
            var wb = new Workbook();
            wb.AddSheet("S").Cell("A1").Value = "x";
            var ms = new MemoryStream();
            wb.SaveTo(ms, new XlsxWriterOptions { Encryption = new EncryptionOptions { Password = "pw" } });
            var b = ms.ToArray();
            int k = (b.Length - 512) / 512 - 1;   // the last sector becomes a DIFAT sector that points to itself
            BitConverter.GetBytes((uint)k).CopyTo(b, 68);
            BitConverter.GetBytes(0xFFFFFFEFu).CopyTo(b, 72);
            int so = 512 + k * 512;
            Array.Clear(b, so, 508);
            BitConverter.GetBytes((uint)k).CopyTo(b, so + 508);
            foreach (var pw in new[] { "pw", "anything" })
            {
                var sw = Stopwatch.StartNew();
                long before = GC.GetAllocatedBytesForCurrentThread();
                TestGroup.Throws<XlsxFormatException>(() => Workbook.Load(new MemoryStream(b), pw, null), "password " + pw);
                long used = GC.GetAllocatedBytesForCurrentThread() - before;
                TestGroup.True(sw.ElapsedMilliseconds < 2_000 && used < 64L * 1024 * 1024, $"{sw.ElapsedMilliseconds} ms, {used / 1048576.0:F1} MB");
            }
        });

        g.Check("F1 (S3): an encryption Chuvadi doesn't read is a clear 'not supported' XlsxFormatException, not a wrong password", () =>
        {
            var wb = new Workbook();
            wb.AddSheet("S").Cell("A1").Value = "x";
            var ms = new MemoryStream();
            wb.SaveTo(ms, new XlsxWriterOptions { Encryption = new EncryptionOptions { Password = "pw" } });
            var b = ms.ToArray();
            // The EncryptionInfo XML names the cipher twice (keyData and the password key encryptor): make it RC2.
            var from = Encoding.ASCII.GetBytes("cipherAlgorithm=\"AES\"");
            var to = Encoding.ASCII.GetBytes("cipherAlgorithm=\"RC2\"");
            int n = 0;
            for (int i = 0; i + from.Length <= b.Length; i++)
                if (b.AsSpan(i, from.Length).SequenceEqual(from)) { to.CopyTo(b, i); n++; }
            TestGroup.True(n >= 1, $"patched {n} cipher names");
            var ex = TestGroup.Throws<XlsxFormatException>(() => Workbook.Load(new MemoryStream(b), "pw", null), "RC2");
            Message(ex, "doesn't read");
        });

        g.Check("F1: real files from msoffcrypto-tool when CHUVADI_MSOFFCRYPTO_INPUTS is set (agile SHA-512 and SHA-1 open; Standard is 'not supported')", () =>
        {
            // CHUVADI_MSOFFCRYPTO_INPUTS names msoffcrypto-tool's tests folder (the family meaning, as the Internal tests).
            var tests = Environment.GetEnvironmentVariable("CHUVADI_MSOFFCRYPTO_INPUTS");
            if (string.IsNullOrEmpty(tests) || !Directory.Exists(tests)) { Console.WriteLine("          (skipped: CHUVADI_MSOFFCRYPTO_INPUTS not set)"); return; }
            var dir = Path.Combine(tests, "inputs");
            var plain = Workbook.Load(Path.Combine(tests, "outputs", "example.xlsx"));
            foreach (var f in new[] { "example_password.xlsx", "ecma376agile_sha1_password.xlsx" })
            {
                var wb = Workbook.Load(Path.Combine(dir, f), "Password1234_");
                foreach (var c in plain.Sheets[0].PopulatedCells)
                    TestGroup.Eq(c.Value, wb.Sheets[0].Cell(c.Row, c.Column).Value, $"{f} {c.Address}");
                TestGroup.Throws<XlsxPasswordRequiredException>(() => Workbook.Load(Path.Combine(dir, f), "wrong"), f + " wrong password");
            }
            var std = TestGroup.Throws<XlsxFormatException>(() => Workbook.Load(Path.Combine(dir, "ecma376standard_password.docx"), "Password1234_"), "Standard encryption");
            Message(std, "doesn't read");
        });
    }

    // ---- D-437: the password to modify (<fileSharing>) ------------------------------------------------------------------

    private static void WriteProtectionChecks(TestGroup g)
    {
        g.Check("D-437: SetWriteProtection writes <fileSharing> first in workbook.xml with Office's SHA-512 hash (random 16-byte salt, 100,000 spins), and the password checks", () =>
        {
            var wb = new Workbook();
            wb.AddSheet("Ward").Cell("A1").Value = "Bed 12";
            wb.SetWriteProtection("Ward-Plan-26", true, "Priya Nair");   // D-440: (password, readOnlyRecommended, userName)
            var ms = new MemoryStream();
            wb.SaveTo(ms);
            var xml = PartText(ms.ToArray(), "xl/workbook.xml");
            var el = FileSharing(xml);
            TestGroup.True(xml.IndexOf("<fileSharing", StringComparison.Ordinal) < xml.IndexOf("<sheets>", StringComparison.Ordinal), "fileSharing before sheets");
            TestGroup.True(el.StartsWith("<fileSharing readOnlyRecommended=\"1\" userName=\"Priya Nair\" algorithmName=\"SHA-512\" hashValue=\"", StringComparison.Ordinal), "schema order: " + el);
            TestGroup.True(el.EndsWith("spinCount=\"100000\" />", StringComparison.Ordinal), "spinCount: " + el);
            var wp = Workbook.Load(new MemoryStream(ms.ToArray())).WriteProtection!;
            TestGroup.Eq(16, Convert.FromBase64String(wp.SaltValue!).Length, "salt bytes");
            // The hash worked out here independently ([MS-OFFCRYPTO] 2.4.2.4): H0 = SHA-512(salt + UTF-16LE password), Hn = SHA-512(Hn-1 + LE32 n).
            var salt = Convert.FromBase64String(wp.SaltValue!);
            using var sha = System.Security.Cryptography.SHA512.Create();
            var h = sha.ComputeHash(salt.Concat(Encoding.Unicode.GetBytes("Ward-Plan-26")).ToArray());
            for (int i = 0; i < 100_000; i++) h = sha.ComputeHash(h.Concat(BitConverter.GetBytes(i)).ToArray());
            TestGroup.Eq(Convert.ToBase64String(h), wp.HashValue, "hash");
            var loaded = Workbook.Load(new MemoryStream(ms.ToArray()));
            TestGroup.True(loaded.CheckWriteProtection("Ward-Plan-26"), "right password");
            TestGroup.True(!loaded.CheckWriteProtection("ward-plan-26"), "passwords are case-sensitive");
            TestGroup.True(!loaded.CheckWriteProtection(""), "empty password");
            TestGroup.True(wp.ReadOnlyRecommended && wp.HasPassword && wp.UserName == "Priya Nair" && wp.SpinCount == 100_000, "typed values");
            var again = new Workbook().SetWriteProtection("Ward-Plan-26");
            again.AddSheet("Ward");
            var salt2 = Workbook.Load(new MemoryStream(Save(again))).WriteProtection!.SaltValue;
            TestGroup.True(salt2 != wp.SaltValue, "a new salt each time");
        });

        g.Check("D-437: a loaded <fileSharing> is written back exactly as the file had it (every attribute's text: 'true', non-ASCII names, odd spin counts)", () =>
        {
            foreach (var original in new[]
            {
                "<fileSharing readOnlyRecommended=\"true\" userName=\"Ravi Kumar ரவி\" algorithmName=\"SHA-512\" hashValue=\"kGrwqJ9QR9+rZHTPrbhnEw6hHgGo5ptcqo2cXGKHcPC6VIlrA0w5ytPnUIlOOZh3nIX1ElzPh3+jnGzZqMB5Sg==\" saltValue=\"bCcDnTWwcTZ10BfvMqx9ZQ==\" spinCount=\"100000\" />",
                "<fileSharing userName=\"Asha &amp; Co\" reservationPassword=\"83AF\" />",
                "<fileSharing readOnlyRecommended=\"1\" />",
                "<fileSharing readOnlyRecommended=\"0\" algorithmName=\"SHA-1\" hashValue=\"AAAA\" saltValue=\"AAAA\" spinCount=\"007\" />",
            })
            {
                var file = ZipWorkbook("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>", workbookInner: original);
                var once = Save(Workbook.Load(new MemoryStream(file)));
                TestGroup.Eq(original, FileSharing(PartText(once, "xl/workbook.xml")), "load -> save");
                var twice = Save(Workbook.Load(new MemoryStream(once)));
                TestGroup.Eq(original, FileSharing(PartText(twice, "xl/workbook.xml")), "load -> save -> load -> save");
            }
            var path = Path.Combine(Path.GetTempPath(), "chuvadi-d437-" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                File.WriteAllBytes(path, ZipWorkbook("", workbookInner: "<fileSharing readOnlyRecommended=\"1\" userName=\"Asha\" reservationPassword=\"83AF\"/>"));
                using var r = XlsxReader.Open(path);
                TestGroup.True(r.WriteProtection is { ReadOnlyRecommended: true, UserName: "Asha", ReservationPassword: "83AF" }, "the streaming reader exposes it");
                TestGroup.True(r.WriteProtection!.Matches("password") && !r.WriteProtection.Matches("Password"), "the 16-bit hash of older files checks ('password' is 83AF)");
            }
            finally { File.Delete(path); }
        });

        g.Check("D-440: RemoveWriteProtection writes none; SetWriteProtection(null, true) is read-only recommended alone; a prepared or another workbook's setting is written exactly", () =>
        {
            var original = "<fileSharing readOnlyRecommended=\"true\" userName=\"Asha\" reservationPassword=\"83AF\" />";
            var wb = Workbook.Load(new MemoryStream(ZipWorkbook("", workbookInner: original)));
            var copy = new Workbook().SetWriteProtection(wb.WriteProtection!);
            copy.AddSheet("Copy");
            TestGroup.Eq(original, FileSharing(PartText(Save(copy), "xl/workbook.xml")), "another workbook's setting, exactly");
            TestGroup.True(ReferenceEquals(wb, wb.RemoveWriteProtection()) && wb.WriteProtection is null, "removed (and chains)");
            TestGroup.True(!PartText(Save(wb), "xl/workbook.xml").Contains("fileSharing"), "removed: none written");
            wb.RemoveWriteProtection();
            TestGroup.True(wb.WriteProtection is null, "removing when there is none does nothing");
            var w2 = new Workbook().SetWriteProtection(null, readOnlyRecommended: true);
            w2.AddSheet("S");
            TestGroup.True(w2.WriteProtection is { ReadOnlyRecommended: true, HasPassword: false } && !w2.CheckWriteProtection("anything"), "read-only recommended only");
            TestGroup.Eq("<fileSharing readOnlyRecommended=\"1\" />", FileSharing(PartText(Save(w2), "xl/workbook.xml")), "written");
            var nothing = TestGroup.Throws<ArgumentException>(() => new Workbook().SetWriteProtection((string?)null), "null password without read-only recommended: nothing to set");
            TestGroup.True(nothing.GetType() == typeof(ArgumentException) && nothing.Message.Contains("RemoveWriteProtection()"), "the message points to RemoveWriteProtection: " + nothing.Message);
            TestGroup.Throws<ArgumentNullException>(() => new Workbook().SetWriteProtection((WriteProtection)null!), "null prepared setting");
            var spin = new Workbook().SetWriteProtection(WriteProtection.Create("Ward-Plan-26", spinCount: 50_000));
            TestGroup.True(spin.WriteProtection!.SpinCount == 50_000 && spin.CheckWriteProtection("Ward-Plan-26"), "a prepared setting with another spin count");
            var ro = WriteProtection.ReadOnlyRecommendedOnly("Ravi");
            TestGroup.True(ro.ReadOnlyRecommended && !ro.HasPassword && !ro.Matches("anything") && ro.UserName == "Ravi", "ReadOnlyRecommendedOnly");
            TestGroup.Eq(null, Workbook.Load(new MemoryStream(ZipWorkbook(""))).WriteProtection, "none");
            TestGroup.True(!new Workbook().CheckWriteProtection("x"), "no protection: false");
        });

        g.Check("D-437/D-449: a crafted file can't stall the check (a spin count over maxSpinCount, 500,000 by default, throws before hashing); damaged base64, a negative spin count or an unknown algorithm is 'no match'; Create checks its arguments", () =>
        {
            var huge = Workbook.Load(new MemoryStream(ZipWorkbook("", workbookInner: "<fileSharing algorithmName=\"SHA-512\" hashValue=\"AAAA\" saltValue=\"AAAA\" spinCount=\"2000000000\"/>")));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var limit = TestGroup.Throws<SpreadsheetLimitExceededException>(() => huge.CheckWriteProtection("x"), "huge spin count");
            TestGroup.True(sw.ElapsedMilliseconds < 1000, "refused before hashing: " + sw.ElapsedMilliseconds + " ms");
            TestGroup.True(limit.LimitName == "MaxSpinCount" && limit.Limit == 500_000 && limit.Actual == 2_000_000_000 && limit.OptionsTypeName is null, "limit values");
            Message(limit, "maxSpinCount");
            TestGroup.True(limit is IOException, "an IOException, as every Sheets limit");
            TestGroup.Throws<SpreadsheetLimitExceededException>(() => huge.WriteProtection!.Matches("x"), "Matches has the same default");
            TestGroup.Throws<ArgumentOutOfRangeException>(() => huge.CheckWriteProtection("x", -1), "a negative bound");

            // 600,000 spins (over the default): refused by default, checks with a higher bound or none.
            var wp600 = WriteProtection.Create("Ward-Plan-26", spinCount: 600_000);
            var made600 = new Workbook().SetWriteProtection(wp600);
            made600.AddSheet("S");
            var w600 = Workbook.Load(new MemoryStream(Save(made600)));
            TestGroup.Throws<SpreadsheetLimitExceededException>(() => w600.CheckWriteProtection("Ward-Plan-26"), "600,000 by default");
            TestGroup.True(w600.CheckWriteProtection("Ward-Plan-26", 600_000), "600,000 with maxSpinCount 600,000 (the bound is inclusive)");
            TestGroup.True(w600.CheckWriteProtection("Ward-Plan-26", maxSpinCount: null) && !w600.CheckWriteProtection("ward-plan-26", null), "no bound");
            var wp500 = new Workbook().SetWriteProtection(WriteProtection.Create("Ward-Plan-26", spinCount: 500_000));
            TestGroup.True(wp500.CheckWriteProtection("Ward-Plan-26"), "exactly 500,000 checks by default");
            var neg = Workbook.Load(new MemoryStream(ZipWorkbook("", workbookInner: "<fileSharing algorithmName=\"SHA-512\" hashValue=\"AAAA\" saltValue=\"AAAA\" spinCount=\"-5\"/>")));
            TestGroup.True(!neg.CheckWriteProtection("x"), "a negative spin count in the file: no match");
            TestGroup.True(WriteProtection.DefaultCheckMaxSpinCount == 500_000, "the default, as Chuvadi.Docs");
            var bad = Workbook.Load(new MemoryStream(ZipWorkbook("", workbookInner: "<fileSharing algorithmName=\"SHA-512\" hashValue=\"not base64!\" saltValue=\"AAAA\" spinCount=\"10\"/>")));
            TestGroup.True(!bad.CheckWriteProtection("x"), "damaged base64");
            var odd = Workbook.Load(new MemoryStream(ZipWorkbook("", workbookInner: "<fileSharing algorithmName=\"WHIRLPOOL\" hashValue=\"AAAA\" saltValue=\"AAAA\" spinCount=\"10\"/>")));
            TestGroup.True(!odd.CheckWriteProtection("x"), "unknown algorithm");
            TestGroup.Eq("<fileSharing algorithmName=\"WHIRLPOOL\" hashValue=\"AAAA\" saltValue=\"AAAA\" spinCount=\"10\" />", FileSharing(PartText(Save(odd), "xl/workbook.xml")), "still kept exactly");
            TestGroup.Throws<ArgumentException>(() => WriteProtection.Create(""), "empty password");
            TestGroup.Throws<ArgumentException>(() => WriteProtection.Create(new string('x', 256)), "256 characters");
            TestGroup.Throws<ArgumentOutOfRangeException>(() => WriteProtection.Create("x", spinCount: 0), "spin 0");
            TestGroup.Throws<ArgumentException>(() => WriteProtection.Create("x", userName: new string('n', 55)), "user name over 54");
            var fast = WriteProtection.Create(new string('x', 255), spinCount: 1);
            TestGroup.True(fast.Matches(new string('x', 255)) && fast.SpinCount == 1, "255 characters, spin 1");
        });
    }

    private static byte[] Save(Workbook wb)
    {
        var ms = new MemoryStream();
        wb.SaveTo(ms);
        return ms.ToArray();
    }

    private static string PartText(byte[] package, string part)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var sr = new StreamReader(zip.GetEntry(part)!.Open(), Encoding.UTF8);
        return sr.ReadToEnd();
    }

    private static string FileSharing(string workbookXml)
    {
        var m = System.Text.RegularExpressions.Regex.Match(workbookXml, "<fileSharing[^>]*/>");
        return m.Success ? m.Value : "";
    }

    // ---- Builders --------------------------------------------------------------------------------------------------------

    private static byte[] SmallWorkbook()
    {
        var wb = new Workbook();
        var s = wb.AddSheet("Ward");
        s.Cell("A1").Value = "Bed";
        s.Cell("A2").Value = 12;
        var ms = new MemoryStream();
        wb.SaveTo(ms);
        return ms.ToArray();
    }

    private static byte[] NumbersWorkbook(int rows, int cols)
    {
        var ms = new MemoryStream();
        using (var w = XlsxWriter.Create(ms))
        {
            using (var s = w.AddSheet("Data"))
            {
                var row = new object[cols];
                for (int r = 0; r < rows; r++)
                {
                    for (int c = 0; c < cols; c++) row[c] = r * cols + c;
                    s.WriteRow(row);
                }
            }
            w.Save();
        }
        return ms.ToArray();
    }

    private static string Col(int n)
    {
        var s = "";
        for (; n > 0; n = (n - 1) / 26) s = (char)('A' + (n - 1) % 26) + s;
        return s;
    }

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>A minimal xlsx with one sheet holding <paramref name="sheetData"/>, and optionally a styles part.</summary>
    private static byte[] ZipWorkbook(string sheetData, string sheetName = "Sheet1", string? styles = null, string sheetPrefix = "", string workbookInner = "")
    {
        var parts = new Dictionary<string, string>
        {
            ["[Content_Types].xml"] = "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                + "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>"
                + "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>"
                + (styles is null ? "" : "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>")
                + "</Types>",
            ["_rels/.rels"] = $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{R}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>",
            ["xl/workbook.xml"] = $"<workbook xmlns=\"{Main}\" xmlns:r=\"{R}\">{workbookInner}<sheets><sheet name=\"{System.Security.SecurityElement.Escape(sheetName)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
            ["xl/_rels/workbook.xml.rels"] = $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{R}/worksheet\" Target=\"worksheets/sheet1.xml\"/>"
                + (styles is null ? "" : $"<Relationship Id=\"rId2\" Type=\"{R}/styles\" Target=\"styles.xml\"/>") + "</Relationships>",
            ["xl/worksheets/sheet1.xml"] = $"{sheetPrefix}<worksheet xmlns=\"{Main}\"><sheetData>{sheetData}</sheetData></worksheet>",
        };
        if (styles is not null) parts["xl/styles.xml"] = styles;
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in parts)
            {
                using var es = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
                var b = new UTF8Encoding(false).GetBytes(text);
                es.Write(b, 0, b.Length);
            }
        return ms.ToArray();
    }

    private const string OdsHead = "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\">";

    private static byte[] OdsPackage(string rows, string tableName = "Sheet1")
    {
        var content = OdsHead + $"<office:body><office:spreadsheet><table:table table:name=\"{tableName}\">" + rows
                      + "</table:table></office:spreadsheet></office:body></office:document-content>";
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string text, CompressionLevel level)
            {
                using var es = zip.CreateEntry(name, level).Open();
                var b = new UTF8Encoding(false).GetBytes(text);
                es.Write(b, 0, b.Length);
            }
            Add("mimetype", "application/vnd.oasis.opendocument.spreadsheet", CompressionLevel.NoCompression);
            Add("content.xml", content, CompressionLevel.Optimal);
        }
        return ms.ToArray();
    }

    private sealed class DictSource : ICellValueSource
    {
        private readonly Dictionary<(int, int), object?> _v;
        public DictSource(Dictionary<(int, int), object?> v) { _v = v; }
        public object? GetValue(int row, int column) => _v.TryGetValue((row, column), out var x) ? x : null;
        public IEnumerable<(int Row, int Column, object? Value)> GetValues(int firstRow, int firstColumn, int lastRow, int lastColumn)
        {
            foreach (var ((r, c), v) in _v)
                if (r >= firstRow && r <= lastRow && c >= firstColumn && c <= lastColumn && v is not null) yield return (r, c, v);
        }
    }
}

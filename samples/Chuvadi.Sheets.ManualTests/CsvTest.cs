using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Chuvadi.Sheets.Csv;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.ManualTests;

/// <summary>2.3.0, R3 and R4 (D-424, D-425, D-427): the CSV reader and writer. All data is fictional (D-60).</summary>
public static class CsvTest
{
    public static void Run(string outputDir)
    {
        var g = new TestGroup("csv", "2.3.0 R3/R4: CSV reader and writer (values only, data never changed)");
        Reader(g);
        Detection(g);
        Encodings(g);
        Limits(g, outputDir);
        Writer(g, outputDir);
        SheetExport(g, outputDir);
        g.Finish();
    }

    // ---- Reader ----------------------------------------------------------------------------------------------------

    private static void Reader(TestGroup g)
    {
        g.Check("RFC 4180: quoted delimiters, line breaks and doubled quotes; CRLF, LF and CR records", () =>
        {
            var rows = Read("a,\"b,c\",\"he said \"\"hi\"\"\"\r\n\"line1\nline2\",x\nlast,\"cr\rinside\"\rz");
            Rows(rows, new[] { "a", "b,c", "he said \"hi\"" }, new[] { "line1\nline2", "x" }, new[] { "last", "cr\rinside" }, new[] { "z" });
            TestGroup.Eq(1L, rows[0].LineNumber, "line of record 1");
            TestGroup.Eq(2L, rows[1].LineNumber, "line of record 2");
            TestGroup.Eq(4L, rows[2].LineNumber, "line of record 3 (record 2 spans two lines)");
            TestGroup.Eq(6L, rows[3].LineNumber, "line of record 4 (a CR alone is a line break for counting, also inside quotes, where it stays data)");
        });

        g.Check("Records keep their own length; an empty line is one empty field; a final line break adds no record", () =>
        {
            Rows(Read("a,b,c\n\nd\ne,,\n"), new[] { "a", "b", "c" }, new[] { "" }, new[] { "d" }, new[] { "e", "", "" });
            TestGroup.Eq(0, Read("").Count, "empty input: no records");
            Rows(Read("only"), new[] { "only" });
        });

        g.Check("Fields are text exactly as written: spaces, leading zeros, formula-like text, dates", () =>
        {
            Rows(Read("  two  spaces  , 007,=SUM(A1),+91 98765 43210,-5,@ward,15/03/2026,1.50,TRUE"),
                new[] { "  two  spaces  ", " 007", "=SUM(A1)", "+91 98765 43210", "-5", "@ward", "15/03/2026", "1.50", "TRUE" });
            Rows(Read(" \"a\",b"), new[] { " \"a\"", "b" });   // a quote after a space is an ordinary character, as in Excel
        });

        g.Check("Lenient (default): Excel's reading of broken quotes, each one recorded", () =>
        {
            using var r = CsvReader.Open(Bytes("\"ab\"cd,e\nab\"cd,f\n\"open,g"));
            var rows = r.Rows.ToList();
            Rows(rows, new[] { "abcd", "e" }, new[] { "ab\"cd", "f" }, new[] { "open,g" });
            TestGroup.Eq(3L, r.IrregularityCount, "irregularities");
            TestGroup.Eq(CsvIrregularityKind.TextAfterClosingQuote, r.Irregularities[0].Kind, "first kind");
            TestGroup.Eq(CsvIrregularityKind.QuoteInUnquotedField, r.Irregularities[1].Kind, "second kind");
            TestGroup.Eq(2L, r.Irregularities[1].LineNumber, "second line");
            TestGroup.Eq(CsvIrregularityKind.UnclosedQuote, r.Irregularities[2].Kind, "third kind");
        });

        g.Check("Strict: the same inputs throw CsvFormatException with the line", () =>
        {
            foreach (var (text, line) in new[] { ("ok\n\"ab\"cd", 2L), ("ok\nok\nab\"cd", 3L), ("\"open", 1L) })
            {
                var ex = TestGroup.Throws<CsvFormatException>(() => Read(text, new CsvReaderOptions { QuoteMode = CsvQuoteMode.Strict }), "strict " + text);
                TestGroup.Eq(line, ex.LineNumber, "line for " + text);
                TestGroup.True(ex is SpreadsheetFormatException, "a SpreadsheetFormatException");
            }
        });

        g.Check("Header row: read into HeaderNames, not returned, ragged records still exact", () =>
        {
            using var r = CsvReader.Open(Bytes("Name,Ward\nAsha Demo,3\nRavi Sample\n"), new CsvReaderOptions { HasHeaderRow = true });
            TestGroup.True(r.HeaderNames!.SequenceEqual(new[] { "Name", "Ward" }), "header names");
            Rows(r.Rows.ToList(), new[] { "Asha Demo", "3" }, new[] { "Ravi Sample" });
            TestGroup.Eq(2L, r.RowsRead, "RowsRead counts data records");
            using var plain = CsvReader.Open(Bytes("a"));
            TestGroup.True(plain.HeaderNames is null, "no header when not asked");
        });

        g.Check("Rows can be enumerated once; the stream is left open; a non-seekable stream works", () =>
        {
            var ms = new MemoryStream(Encoding.UTF8.GetBytes("a,b\nc,d"));
            using (var r = CsvReader.Open(new OneWay(ms)))
            {
                TestGroup.Eq(2, r.Rows.Count(), "records");
                TestGroup.Throws<InvalidOperationException>(() => r.Rows.ToList(), "second enumeration");
            }
            TestGroup.True(ms.CanRead, "stream left open");
        });

        g.Check("Workbook.LoadCsv: every non-empty field a text cell as written; the sheet named after the file", () =>
        {
            var wb = Workbook.LoadCsv(new MemoryStream(Encoding.UTF8.GetBytes("007,\"=SUM(1,2)\",1.50\n,x,\n15/03/2026")), null, "Data");
            var s = wb.Sheets[0];
            TestGroup.Eq("Data", s.Name, "sheet name");
            TestGroup.Eq("007", s.Cell("A1").Value, "A1");
            TestGroup.Eq("=SUM(1,2)", s.Cell("B1").Value, "B1 is text");
            TestGroup.True(s.Cell("B1").Formula is null, "B1 has no formula");
            TestGroup.Eq("1.50", s.Cell("C1").Value, "C1 is text");
            TestGroup.True(s.FindCell("A2") is null, "empty field: no cell");
            TestGroup.Eq("x", s.Cell("B2").Value, "B2");
            TestGroup.Eq("15/03/2026", s.Cell("A3").Value, "A3 is text, not a date");
            TestGroup.Eq("Ward_3 report_", Workbook.SheetNameFromPath("/tmp/Ward:3 report?.csv"), "sheet name from a path");
            TestGroup.Eq("Sheet1", Workbook.SheetNameFromPath("/tmp/.csv"), "empty stem");
            TestGroup.Eq(31, Workbook.SheetNameFromPath("/tmp/" + new string('n', 40) + ".csv").Length, "31 characters");
        });

        g.Check("Fuzz: 3,000 random inputs give records or a documented exception, never anything else", () =>
        {
            var rnd = new Random(2300);
            var alphabet = new byte[] { (byte)'a', (byte)',', (byte)';', (byte)'"', (byte)'\r', (byte)'\n', (byte)'\t', (byte)' ', 0xC3, 0xA9, 0xFF, 0xE0, 0x80, (byte)'=' };
            for (int i = 0; i < 3000; i++)
            {
                var b = new byte[rnd.Next(0, 300)];
                for (int k = 0; k < b.Length; k++) b[k] = rnd.Next(4) == 0 ? (byte)rnd.Next(256) : alphabet[rnd.Next(alphabet.Length)];
                var mode = i % 2 == 0 ? CsvQuoteMode.Lenient : CsvQuoteMode.Strict;
                try
                {
                    using var r = CsvReader.Open(new MemoryStream(b), new CsvReaderOptions { QuoteMode = mode, MaxFieldLength = 100 });
                    foreach (var row in r.Rows) _ = row.Count;
                }
                catch (CsvFormatException) when (mode == CsvQuoteMode.Strict) { }
                catch (CsvLimitExceededException) { }
            }
        });
    }

    // ---- Detection -------------------------------------------------------------------------------------------------

    private static void Detection(TestGroup g)
    {
        g.Check("Delimiter detection: comma, semicolon (as Excel saves in de-DE), TAB, bar; one column stays comma", () =>
        {
            foreach (var (text, want) in new[] { ("a,b,c\n1,2,3", ','), ("a;b;c\n1,5;2;3", ';'), ("a\tb\n1\t2", '\t'), ("a|b\n1|2", '|'), ("single\ncolumn", ',') })
            {
                using var r = CsvReader.Open(Bytes(text));
                TestGroup.Eq(want, r.Delimiter, "delimiter of " + text.Replace("\n", "\\n").Replace("\t", "\\t"));
            }
            using var q = CsvReader.Open(Bytes("\"a;b\",c\n\"d;e\",f"));
            TestGroup.Eq(',', q.Delimiter, "a ; inside quotes doesn't count");
        });

        g.Check("Excel's sep= line sets the delimiter and is not data; an explicit Delimiter wins but the line is still skipped", () =>
        {
            using (var r = CsvReader.Open(Bytes("sep=;\r\na;b,c\r\n")))
            {
                TestGroup.True(r.HadSepLine, "sep line seen");
                TestGroup.Eq(';', r.Delimiter, "delimiter");
                Rows(r.Rows.ToList(), new[] { "a", "b,c" });
            }
            using (var r = CsvReader.Open(Bytes("sep=;\na;b,c"), new CsvReaderOptions { Delimiter = ',' }))
                Rows(r.Rows.ToList(), new[] { "a;b", "c" });
            using (var r = CsvReader.Open(Bytes("sep=;\na;b"), new CsvReaderOptions { HonourSepLine = false }))
                Rows(r.Rows.ToList(), new[] { "sep=", "" }, new[] { "a", "b" });   // kept as data when not honoured
        });

        g.Check("A .tsv or .tab path reads TAB-separated", () =>
        {
            var p = Path.Combine(Path.GetTempPath(), "chuvadi-csv-" + Guid.NewGuid().ToString("N") + ".tsv");
            File.WriteAllText(p, "a,b\tc\n", new UTF8Encoding(false));
            try
            {
                using var r = CsvReader.Open(p);
                TestGroup.Eq('\t', r.Delimiter, "tsv");
                Rows(r.Rows.ToList(), new[] { "a,b", "c" });
            }
            finally { File.Delete(p); }
        });
    }

    // ---- Encodings -------------------------------------------------------------------------------------------------

    private static void Encodings(TestGroup g)
    {
        const string tamil = "சுவடி,₹500,naïve,😀";
        g.Check("Byte-order marks decide: UTF-8, UTF-16 LE and BE, UTF-32 LE and BE; the mark is not data", () =>
        {
            foreach (var enc in new Encoding[] { new UTF8Encoding(true), new UnicodeEncoding(false, true), new UnicodeEncoding(true, true), new UTF32Encoding(false, true), new UTF32Encoding(true, true) })
            {
                var bytes = enc.GetPreamble().Concat(enc.GetBytes(tamil + "\r\nx")).ToArray();
                using var r = CsvReader.Open(new MemoryStream(bytes));
                TestGroup.True(r.HadByteOrderMark, enc.WebName + ": mark seen");
                TestGroup.Eq(enc.CodePage, r.Encoding.CodePage, enc.WebName + ": encoding");
                Rows(r.Rows.ToList(), tamil.Split(','), new[] { "x" });
            }
        });

        g.Check("No mark: valid UTF-8 is UTF-8; anything else is Windows-1252 (Excel's \"CSV (Comma delimited)\")", () =>
        {
            using (var r = CsvReader.Open(new MemoryStream(new UTF8Encoding(false).GetBytes(tamil))))
            {
                TestGroup.Eq(65001, r.Encoding.CodePage, "utf-8 detected");
                Rows(r.Rows.ToList(), tamil.Split(','));
            }
            var ansi = new byte[] { (byte)'c', (byte)'a', (byte)'f', 0xE9, (byte)',', 0x80, (byte)'5' };   // "café,€5"
            using (var r = CsvReader.Open(new MemoryStream(ansi)))
            {
                TestGroup.Eq(1252, r.Encoding.CodePage, "fallback");
                Rows(r.Rows.ToList(), new[] { "café", "€5" });
                TestGroup.Eq(0L, r.InvalidBytes, "nothing invalid in 1252");
            }
        });

        g.Check("Bad bytes after the first 64 KB become U+FFFD and are counted; a second mark inside the data is kept", () =>
        {
            var ms = new MemoryStream();
            var head = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(new string('a', 99) + "\n", 700)));
            ms.Write(head);
            ms.Write(new byte[] { (byte)'x', 0xFF, (byte)'y', (byte)'\n', 0xEF, 0xBB, 0xBF, (byte)'z' });
            ms.Position = 0;
            using var r = CsvReader.Open(ms);
            var rows = r.Rows.ToList();
            TestGroup.Eq("x\uFFFDy", rows[700][0], "replacement");
            TestGroup.Eq("\uFEFFz", rows[701][0], "a mark inside the data is data");
            TestGroup.Eq(1L, r.InvalidBytes, "counted");
        });

        g.Check("An encoding you give is used, and its mark skipped when present", () =>
        {
            var enc = new UnicodeEncoding(false, true);
            using var r = CsvReader.Open(new MemoryStream(enc.GetPreamble().Concat(enc.GetBytes("a\tb")).ToArray()), new CsvReaderOptions { Encoding = enc });
            TestGroup.True(r.HadByteOrderMark, "mark");
            Rows(r.Rows.ToList(), new[] { "a", "b" });
        });
    }

    // ---- Limits ----------------------------------------------------------------------------------------------------

    private static void Limits(TestGroup g, string outputDir)
    {
        g.Check("On by default: an unclosed quote over a large input stops at MaxFieldLength", () =>
        {
            var ex = TestGroup.Throws<CsvLimitExceededException>(() => Read("\"" + new string('x', 40_000)), "unclosed");
            TestGroup.Eq("MaxFieldLength", ex.LimitName, "limit");
            TestGroup.True(ex is SpreadsheetLimitExceededException and IOException, "base types");
        });

        g.Check("MaxColumns, MaxRows, MaxInputBytes, MaxCells each stop their bomb", () =>
        {
            TestGroup.Eq("MaxColumns", TestGroup.Throws<CsvLimitExceededException>(() => Read(new string(',', 20_000)), "columns").LimitName, "columns");
            TestGroup.Eq("MaxRows", TestGroup.Throws<CsvLimitExceededException>(() => Read("a\nb\nc", new CsvReaderOptions { MaxRows = 2 }), "rows").LimitName, "rows");
            TestGroup.Eq("MaxRows", TestGroup.Throws<CsvLimitExceededException>(() => Read("h\na\nb", new CsvReaderOptions { MaxRows = 2, HasHeaderRow = true }), "rows with header").LimitName, "header counts");
            TestGroup.Eq("MaxInputBytes", TestGroup.Throws<CsvLimitExceededException>(() => Read(new string('a', 100_000), new CsvReaderOptions { MaxInputBytes = 50_000, MaxFieldLength = null }), "bytes").LimitName, "bytes");
            TestGroup.Eq("MaxCells", TestGroup.Throws<CsvLimitExceededException>(() => Workbook.LoadCsv(Bytes("a,b\nc,d\ne"), new CsvReaderOptions { MaxCells = 4 }), "cells").LimitName, "cells");
        });

        g.Check("ForTrustedInput turns every limit off; LoadCsv still refuses more columns than a worksheet holds", () =>
        {
            var o = CsvReaderOptions.ForTrustedInput();
            TestGroup.True(o.MaxInputBytes is null && o.MaxRows is null && o.MaxColumns is null && o.MaxFieldLength is null && o.MaxCells is null, "all null");
            TestGroup.Eq(40_001, Read("\"" + new string('x', 40_000) + "\"y", o)[0][0].Length, "long field read");
            TestGroup.Throws<CsvFormatException>(() => Workbook.LoadCsv(Bytes(new string(',', 16_384)), o), "16,385 columns");
            _ = Workbook.LoadCsv(Bytes(new string(',', 16_383)), o);   // exactly 16,384 fits
        });

        g.Check("Cancellation is honoured inside a long record", () =>
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            TestGroup.Throws<OperationCanceledException>(() => Read("a,b", new CsvReaderOptions { CancellationToken = cts.Token }), "cancelled");
        });

        g.Check("Linear time: 200,000 records of 10 fields, and a 30 MB single field, each in seconds", () =>
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 200_000; i++) sb.Append("a,\"b,c\",d,e,f,g,h,i,j,k\r\n");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            TestGroup.Eq(200_000, Read(sb.ToString()).Count, "records");
            var t1 = sw.Elapsed;
            sw.Restart();
            var one = Read("\"" + new string('q', 30_000_000) + "\"", CsvReaderOptions.ForTrustedInput());
            TestGroup.Eq(30_000_000, one[0][0].Length, "field length");
            Console.WriteLine($"          (200k records {t1.TotalSeconds:F2} s, 30 MB field {sw.Elapsed.TotalSeconds:F2} s)");
            TestGroup.True(t1.TotalSeconds < 20 && sw.Elapsed.TotalSeconds < 20, "too slow");
        });
    }

    // ---- Writer ----------------------------------------------------------------------------------------------------

    private static void Writer(TestGroup g, string outputDir)
    {
        g.Check("Quoting only when needed, and everything reads back exactly", () =>
        {
            var values = new[] { "plain", "a,b", "he said \"hi\"", "line1\nline2", "cr\r", "crlf\r\n", " lead", "trail ", "", "சுவடி ₹500 😀", "tab\tinside", "x;y" };
            var text = Write(w => w.WriteRow(values), new CsvWriterOptions { WriteByteOrderMark = false });
            TestGroup.Eq("plain,\"a,b\",\"he said \"\"hi\"\"\",\"line1\nline2\",\"cr\r\",\"crlf\r\n\",\" lead\",\"trail \",,சுவடி ₹500 😀,tab\tinside,x;y\r\n", text, "bytes");
            Rows(Read(text), values);
        });

        g.Check("Raw values: exact numbers (never rounded), ISO dates, TRUE/FALSE, culture-independent", () =>
        {
            var saved = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            try
            {
                var text = Write(w => w.WriteRow(0.1 + 0.2, 1.5E-10, 123456789012345.0, 1234.5m, -7, 42L, true, false,
                    new DateTime(2026, 3, 15), new DateTime(2026, 3, 15, 14, 30, 5), new DateTime(2026, 3, 15, 14, 30, 5, 123),
                    new DateTime(1899, 12, 30, 18, 0, 0), new DateOnly(2026, 11, 27), new TimeOnly(9, 5), TimeSpan.FromHours(30.5),
                    new DateTimeOffset(2026, 3, 15, 14, 30, 0, TimeSpan.FromHours(5.5)), null, DBNull.Value, 3.0f), new CsvWriterOptions { WriteByteOrderMark = false });
                TestGroup.Eq("0.30000000000000004,1.5E-10,123456789012345,1234.5,-7,42,TRUE,FALSE,2026-03-15,2026-03-15 14:30:05,2026-03-15 14:30:05.123,18:00:00,2026-11-27,09:05:00,1.06:30:00,2026-03-15T14:30:00+05:30,,,3\r\n", text, "raw");
            }
            finally { Thread.CurrentThread.CurrentCulture = saved; }
        });

        g.Check("Formula-like text (= + - @ TAB CR): written exactly as is by default, and listed; numbers never", () =>
        {
            var ms = new MemoryStream();
            CsvWriteReport report;
            using (var w = CsvWriter.Create(ms, new CsvWriterOptions { WriteByteOrderMark = false }))
            {
                w.WriteRow("=SUM(1,2)", "+91 98765 43210", "-not", "@ward", "\tTab", "\rCR", -5, "#DIV/0!", "a=b", "");
                report = w.Save();
            }
            var text = Encoding.UTF8.GetString(ms.ToArray());
            TestGroup.Eq("\"=SUM(1,2)\",+91 98765 43210,-not,@ward,\tTab,\"\rCR\",-5,#DIV/0!,a=b,\r\n", text, "written as is");
            TestGroup.Eq(6L, report.FormulaLikeCount, "count");
            TestGroup.True(report.FormulaLikeCells.Select(c => c.Column).SequenceEqual(new[] { 1, 2, 3, 4, 5, 6 }), "columns 1 to 6");
            TestGroup.Eq(new CsvCellRef(1, 1, "=SUM(1,2)"), report.FormulaLikeCells[0], "first cell");
        });

        g.Check("PrefixApostrophe (off by default) writes ' before them; the report keeps the original text", () =>
        {
            var ms = new MemoryStream();
            CsvWriteReport report;
            using (var w = CsvWriter.Create(ms, new CsvWriterOptions { WriteByteOrderMark = false, FormulaLikeText = FormulaLikeText.PrefixApostrophe }))
            {
                w.WriteRow("=1+1", "ok", -5);
                report = w.Save();
            }
            TestGroup.Eq("'=1+1,ok,-5\r\n", Encoding.UTF8.GetString(ms.ToArray()), "prefixed");
            TestGroup.Eq("=1+1", report.FormulaLikeCells[0].Text, "original text in the report");
            TestGroup.Eq(FormulaLikeText.AsWritten, new CsvWriterOptions().FormulaLikeText, "default");
        });

        g.Check("The report lists the first 1,000 and counts them all", () =>
        {
            var ms = new MemoryStream();
            using var w = CsvWriter.Create(ms);
            for (int i = 0; i < 1500; i++) w.WriteRow("=" + i);
            var report = w.Save();
            TestGroup.Eq(1500L, report.FormulaLikeCount, "count");
            TestGroup.Eq(1000, report.FormulaLikeCells.Count, "listed");
            TestGroup.Eq(1500L, report.RowsWritten, "rows");
        });

        g.Check("BOM: UTF-8 with EF BB BF by default, none when off, the right mark for UTF-16", () =>
        {
            TestGroup.True(Raw(w => w.WriteRow("a")).Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }), "utf-8 mark");
            TestGroup.Eq((byte)'a', Raw(w => w.WriteRow("a"), new CsvWriterOptions { WriteByteOrderMark = false })[0], "no mark");
            TestGroup.True(Raw(w => w.WriteRow("a"), new CsvWriterOptions { Encoding = new UnicodeEncoding(false, false) }).Take(2).SequenceEqual(new byte[] { 0xFF, 0xFE }), "utf-16 mark");
            using var r = CsvReader.Open(new MemoryStream(Raw(w => w.WriteRow("சுவடி", "₹"))));
            Rows(r.Rows.ToList(), new[] { "சுவடி", "₹" });
        });

        g.Check("A character the encoding can't hold throws, naming the row and column; never written as ?", () =>
        {
            var o = new CsvWriterOptions { Encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)! };
            var ex = TestGroup.Throws<ArgumentException>(() => Raw(w => { w.WriteRow("café", "€"); w.WriteRow("ok", "சுவடி"); }, o), "tamil in 1252");
            TestGroup.True(ex.Message.Contains("Row 2, column 2"), ex.Message);
            TestGroup.True(Raw(w => w.WriteRow("café", "€"), o).SequenceEqual(new byte[] { (byte)'c', (byte)'a', (byte)'f', 0xE9, (byte)',', 0x80, (byte)'\r', (byte)'\n' }), "1252 bytes");
            TestGroup.Throws<ArgumentException>(() => Raw(w => w.WriteRow("lone \uD800 surrogate")), "lone surrogate in UTF-8");
        });

        g.Check("NewLine, QuoteAll, a semicolon delimiter", () =>
        {
            TestGroup.Eq("\"a\";\"b;c\";\"\"\n", Write(w => w.WriteRow("a", "b;c", null), new CsvWriterOptions { WriteByteOrderMark = false, Delimiter = ';', QuoteAll = true, NewLine = "\n" }), "options");
            TestGroup.Throws<ArgumentException>(() => new CsvWriterOptions { NewLine = "\r\n\r\n" }, "bad newline");
            TestGroup.Throws<ArgumentException>(() => CsvWriter.Create(new MemoryStream(), new CsvWriterOptions { Delimiter = '"' }), "delimiter = quote");
        });

        g.Check("A surrogate pair across the writer's buffer edge is written whole", () =>
        {
            var s = new string('a', 8191) + "😀" + new string('b', 10);
            var text = Write(w => w.WriteRow(s), new CsvWriterOptions { WriteByteOrderMark = false });
            TestGroup.Eq(s + "\r\n", text, "round trip");
        });

        g.Check("A path save replaces the file only on Save; disposed without Save, or a failed row, keeps the old file", () =>
        {
            var p = Path.Combine(outputDir, "csv_atomic.csv");
            File.WriteAllText(p, "old");
            using (var w = CsvWriter.Create(p)) w.WriteRow("new");
            TestGroup.Eq("old", File.ReadAllText(p), "disposed without Save");
            try
            {
                using var w = CsvWriter.Create(p, new CsvWriterOptions { Encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)! });
                w.WriteRow("ok");
                w.WriteRow("சுவடி");
                w.Save();
            }
            catch (ArgumentException) { }
            TestGroup.Eq("old", File.ReadAllText(p), "after a failed row");
            TestGroup.Eq(0, Directory.GetFiles(outputDir, ".csv_atomic.csv.*.tmp").Length + Directory.GetFiles(outputDir, "*csv_atomic*.tmp").Length, "no temp file left");
            using (var w = CsvWriter.Create(p)) { w.WriteRow("new"); TestGroup.True(!w.IsSaved, "not saved yet"); w.Save(); TestGroup.True(w.IsSaved, "saved"); }
            TestGroup.True(File.ReadAllBytes(p).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'n', (byte)'e', (byte)'w', (byte)'\r', (byte)'\n' }), "replaced");
        });

        g.Check("ToCsv for a sequence and a DataTable: header row, then values", () =>
        {
            var items = new[] { new Patient { Name = "Asha Demo", Ward = 3, Bill = 1500.75m, Admitted = new DateTime(2026, 3, 15) }, new Patient { Name = "=HYPERLINK(\"x\")", Ward = 5 } };
            var ms = new MemoryStream();
            var report = items.ToCsv(ms, new CsvWriterOptions { WriteByteOrderMark = false });
            TestGroup.Eq("Name,Ward,Bill,Admitted\r\nAsha Demo,3,1500.75,2026-03-15\r\n\"=HYPERLINK(\"\"x\"\")\",5,,\r\n", Encoding.UTF8.GetString(ms.ToArray()), "sequence");
            TestGroup.Eq(1L, report.FormulaLikeCount, "formula-like name reported");
            var t = new DataTable();
            t.Columns.Add("Code", typeof(string));
            t.Columns.Add("Qty", typeof(int));
            t.Rows.Add("007", 2);
            t.Rows.Add(DBNull.Value, 3);
            var ms2 = new MemoryStream();
            t.ToCsv(ms2, new CsvWriterOptions { WriteByteOrderMark = false, WriteHeaderRow = false });
            TestGroup.Eq("007,2\r\n,3\r\n", Encoding.UTF8.GetString(ms2.ToArray()), "datatable");
        });
    }

    // ---- Sheet export ----------------------------------------------------------------------------------------------

    private static void SheetExport(TestGroup g, string outputDir)
    {
        g.Check("A sheet: values, the saved result for a formula (never the formula), empty + reported when none", () =>
        {
            var wb = new Workbook();
            var s = wb.AddSheet("S");
            s.Cell("A1").Value = "Name";
            s.Cell("C1").Value = 2.5;
            s.Cell("A3").Formula = "SUM(C1,1)";
            s.Cell("A3").CachedValue = 3.5;
            s.Cell("B3").Formula = "NOW()";
            var ms = new MemoryStream();
            var report = s.ToCsv(ms, new CsvWriterOptions { WriteByteOrderMark = false });
            TestGroup.Eq("Name,,2.5\r\n,,\r\n3.5,,\r\n", Encoding.UTF8.GetString(ms.ToArray()), "padded to the sheet width");
            TestGroup.Eq(1L, report.NoValueCount, "no value");
            TestGroup.Eq(new CsvCellRef(3, 2, "NOW()"), report.NoValueCells[0], "the cell and its formula");
            var ms2 = new MemoryStream();
            s.ToCsv(ms2, new CsvWriterOptions { WriteByteOrderMark = false, PadRowsToSheetWidth = false });
            TestGroup.Eq("Name,,2.5\r\n\r\n3.5,\r\n", Encoding.UTF8.GetString(ms2.ToArray()), "not padded (B3 holds a formula, so row 3 ends there)");
        });

        g.Check("The fixture workbook: Raw keeps exact values, Displayed writes what Excel shows", () =>
        {
            var wb = BuildFixture();
            var raw = Encoding.UTF8.GetString(Raw(w => w.WriteSheet(wb.Sheets[0]), new CsvWriterOptions { WriteByteOrderMark = false }));
            var disp = Encoding.UTF8.GetString(Raw(w => w.WriteSheet(wb.Sheets[0]), new CsvWriterOptions { WriteByteOrderMark = false, Values = CsvValueMode.Displayed, Culture = System.Globalization.CultureInfo.InvariantCulture }));
            var rawRows = Read(raw);
            var dispRows = Read(disp);
            TestGroup.Eq("1234.5", rawRows[0][1], "raw number");
            TestGroup.Eq("1,234.50", dispRows[0][1], "displayed number");
            TestGroup.Eq("2026-03-15", rawRows[1][1], "raw date");
            TestGroup.Eq("15-03-2026", dispRows[1][1], "displayed date");
            TestGroup.Eq("0.125", rawRows[2][1], "raw percent");
            TestGroup.Eq("12.5%", dispRows[2][1], "displayed percent");
            TestGroup.Eq("=SUM(1,2)", rawRows[3][1], "formula-like text as is");
            File.WriteAllText(Path.Combine(outputDir, "csv_fixture_raw.csv"), raw, new UTF8Encoding(true));
        });
    }

    private static Workbook BuildFixture()
    {
        var wb = new Workbook();
        var s = wb.AddSheet("Values");
        s.Cell("A1").Value = "Decimal"; s.Cell("B1").Value = 1234.5; s.Cell("B1").Style = new CellStyleBuilder().Format("#,##0.00").Build();
        s.Cell("A2").Value = "Date"; s.Cell("B2").Value = new DateTime(2026, 3, 15); s.Cell("B2").Style = new CellStyleBuilder().Format("dd-mm-yyyy").Build();
        s.Cell("A3").Value = "Percent"; s.Cell("B3").Value = 0.125; s.Cell("B3").Style = new CellStyleBuilder().Format("0.0%").Build();
        s.Cell("A4").Value = "Formula-like"; s.Cell("B4").Value = "=SUM(1,2)";
        var ms = new MemoryStream();
        wb.SaveTo(ms);
        return Workbook.Load(new MemoryStream(ms.ToArray()));
    }

    public sealed class Patient
    {
        public string? Name { get; set; }
        public int Ward { get; set; }
        public decimal? Bill { get; set; }
        public DateTime? Admitted { get; set; }
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------------

    private static MemoryStream Bytes(string s) => new(new UTF8Encoding(false).GetBytes(s));

    private static List<CsvRow> Read(string text, CsvReaderOptions? o = null)
    {
        using var r = CsvReader.Open(Bytes(text), o);
        return r.Rows.ToList();
    }

    private static string Write(Action<CsvWriter> body, CsvWriterOptions? o = null) => Encoding.UTF8.GetString(Raw(body, o));

    private static byte[] Raw(Action<CsvWriter> body, CsvWriterOptions? o = null)
    {
        var ms = new MemoryStream();
        using (var w = CsvWriter.Create(ms, o))
        {
            body(w);
            w.Save();
        }
        return ms.ToArray();
    }

    private static void Rows(IReadOnlyList<CsvRow> rows, params string[][] want)
    {
        TestGroup.Eq(want.Length, rows.Count, "record count");
        for (int i = 0; i < want.Length; i++)
        {
            var got = rows[i].ToArray();
            if (!got.SequenceEqual(want[i]))
                throw new Exception($"record {i + 1}: expected [{Show(want[i])}] got [{Show(got)}]");
        }
    }

    private static string Show(string[] f) => string.Join(" | ", f.Select(x => x.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t")));

    private sealed class OneWay : Stream
    {
        private readonly Stream _s;
        public OneWay(Stream s) { _s = s; }
        public override int Read(byte[] buffer, int offset, int count) => _s.Read(buffer, offset, Math.Min(count, 7));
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

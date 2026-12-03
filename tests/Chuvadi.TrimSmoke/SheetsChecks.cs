using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Chuvadi.Sheets.Csv;
using Chuvadi.Sheets.Legacy;
using Chuvadi.Sheets.Model;

// For tests/Chuvadi.TrimSmoke/SheetsChecks.cs (placed and wired by the Integrator, D-428; the Sheets chat does not edit
// TrimSmoke). Chuvadi.Sheets 2.3.0 and Chuvadi.Sheets.Legacy 0.1.0 in the trim and NativeAOT smoke app: an xlsx round
// trip with a carriage return, the typed CSV export (reflection on T) and the CSV reader with code-page detection
// (Windows-1252 from CodePagesEncodingProvider), an .ods built in memory, and the .xls reader's sniff and error path.
internal static class SheetsChecks
{
    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Sheets: " + what);
    }

    public sealed class Patient
    {
        public string? Name { get; set; }
        public int Ward { get; set; }
        public DateTime Admitted { get; set; }
    }

    public static string Run()
    {
        var wb = new Workbook();
        wb.AddSheet("S").Cell("A1").Value = "a\rb";
        var xlsx = new MemoryStream();
        wb.SaveTo(xlsx);
        Require((string?)Workbook.Load(new MemoryStream(xlsx.ToArray())).Sheets[0].Cell("A1").Value == "a\rb", "xlsx \\r round trip");

        var csv = new MemoryStream();
        var report = new[] { new Patient { Name = "=1+1", Ward = 3, Admitted = new DateTime(2026, 3, 15) } }.ToCsv(csv);
        Require(report.FormulaLikeCount == 1, "formula-like report");
        using (var r = CsvReader.Open(new MemoryStream(csv.ToArray()), new CsvReaderOptions { HasHeaderRow = true }))
        {
            var row = r.Rows.Single();
            Require(row[0] == "=1+1" && row[1] == "3" && row[2] == "2026-03-15", "csv values");
        }
        using (var r = CsvReader.Open(new MemoryStream(new byte[] { (byte)'c', 0xE9 })))
            Require(r.Rows.Single()[0] == "cé" && r.Encoding.CodePage == 1252, "Windows-1252 fallback");

        var ods = Workbook.LoadOds(new MemoryStream(Ods()));
        var cell = ods.Sheets[0].Cell("A1");
        Require(Equals(cell.Value, 1234.5) && cell.DisplayText == "1,234.50" && cell.Formula is null, "ods value");

        Require(!LegacyWorkbook.IsLegacyWorkbook(new MemoryStream(xlsx.ToArray())), "xls sniff");
        try
        {
            LegacyWorkbook.Load(new MemoryStream(xlsx.ToArray()));
            Require(false, "xls error path");
        }
        catch (XlsFormatException) { }

        return $"Sheets xlsx {xlsx.Length} bytes, CSV {csv.Length} bytes, ods, xls sniff";
    }

    private static byte[] Ods()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string text)
            {
                using var s = zip.CreateEntry(name).Open();
                var b = Encoding.UTF8.GetBytes(text);
                s.Write(b, 0, b.Length);
            }
            Add("mimetype", "application/vnd.oasis.opendocument.spreadsheet");
            Add("content.xml", "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
                + "xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\">"
                + "<office:body><office:spreadsheet><table:table table:name=\"S\"><table:table-row>"
                + "<table:table-cell office:value-type=\"float\" office:value=\"1234.5\" table:formula=\"of:=1+1\"><text:p>1,234.50</text:p></table:table-cell>"
                + "</table:table-row></table:table></office:spreadsheet></office:body></office:document-content>");
        }
        return ms.ToArray();
    }
}

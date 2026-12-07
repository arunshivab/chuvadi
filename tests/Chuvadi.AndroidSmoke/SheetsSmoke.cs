using System;
using System.IO;
using System.Linq;
using Chuvadi.Sheets.Csv;
using Chuvadi.Sheets.Legacy;
using Chuvadi.Sheets.Model;

namespace Chuvadi.AndroidSmoke;

// For tests/Chuvadi.AndroidSmoke/SheetsSmoke.cs (placed and wired by the Integrator, D-428). Compiles Chuvadi.Sheets
// 2.3.0 (xlsx, CSV, .ods) and Chuvadi.Sheets.Legacy 0.1.0 for net10.0-android.
public static class SheetsSmoke
{
    public static bool RoundTrip()
    {
        var wb = new Workbook();
        wb.AddSheet("S").Cell("A1").Value = "a\rb";
        var xlsx = new MemoryStream();
        wb.SaveTo(xlsx);
        bool ok = (string?)Workbook.Load(new MemoryStream(xlsx.ToArray())).Sheets[0].Cell("A1").Value == "a\rb";

        var csv = new MemoryStream();
        using (var w = CsvWriter.Create(csv))
        {
            w.WriteRow("=1+1", 3);
            ok &= w.Save().FormulaLikeCount == 1;
        }
        using (var r = CsvReader.Open(new MemoryStream(csv.ToArray())))
            ok &= r.Rows.Single()[0] == "=1+1";

        try { Workbook.LoadOds(new MemoryStream(xlsx.ToArray())); ok = false; }
        catch (OdsFormatException) { }
        try { LegacyWorkbook.Load(new MemoryStream(xlsx.ToArray())); ok = false; }
        catch (XlsFormatException) { }
        return ok && !LegacyWorkbook.IsLegacyWorkbook(new MemoryStream(xlsx.ToArray()));
    }
}

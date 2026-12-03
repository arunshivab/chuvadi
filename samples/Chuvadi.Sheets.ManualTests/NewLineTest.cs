using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.ManualTests;

/// <summary>
/// 2.3.0, R1 (D-427, replacing D-414's narrower fix): every Sheets writer uses NewLineHandling.Entitize with
/// NewLineChars "\n". A carriage return in any text node is written as &amp;#xD; and reads back unchanged; a line
/// feed is written as "\n" whatever Environment.NewLine is, so the bytes are the same on Windows and Linux.
/// </summary>
public static class NewLineTest
{
    private static readonly string[] Samples = { "a\rb", "a\r\nb", "a\nb", "\r", "end\r" };

    public static void Run(string outputDir)
    {
        var g = new TestGroup("newlines", "2.3.0 R1: carriage returns round-trip, and the output is the same on every OS");

        g.Check("Workbook model: cell text, rich runs, comments, header/footer, validation, hyperlinks, formula text", () =>
        {
            var bytes = SaveModel();
            var wb = Workbook.Load(new MemoryStream(bytes));
            var s = wb.Sheets[0];
            for (int i = 0; i < Samples.Length; i++)
            {
                var want = Samples[i];
                int r = i + 1;
                TestGroup.Eq(want, s.Cell(r, 1).Value, $"cell text A{r}");
                TestGroup.Eq(want, s.Cell(r, 2).RichText!.Runs[1].Text, $"rich run B{r}");
                TestGroup.Eq(want, s.Cell(r, 3).CachedValue, $"cached formula text C{r}");
                TestGroup.Eq("\"x" + want + "\"", s.Cell(r, 3).Formula, $"formula text C{r}");
                TestGroup.Eq(want, s.Comments.Single(c => c.Reference == $"D{r}").Text, $"comment D{r}");
                var h = s.Hyperlinks.Single(l => l.Reference == $"E{r}");
                TestGroup.Eq(want, h.Tooltip, $"hyperlink tooltip E{r}");
                TestGroup.Eq(want, h.Display, $"hyperlink display E{r}");
            }
            TestGroup.Eq("&Chead\rer", s.PageSetup.HeaderFooter.OddHeader, "header");
            TestGroup.Eq("&Cfoot\r\ner", s.PageSetup.HeaderFooter.OddFooter, "footer");
            var dv = s.DataValidations.Single().Validation;
            TestGroup.Eq("prompt\rtitle", dv.PromptTitle, "validation prompt title");
            TestGroup.Eq("prompt\r\nmessage", dv.PromptMessage, "validation prompt message");
            TestGroup.Eq("error\rmessage", dv.ErrorMessage, "validation error message");
        });

        g.Check("Workbook model: no part holds a CR byte, and a CR is written as &#xD;", () =>
        {
            var bytes = SaveModel();
            NoCarriageReturnByte(bytes);
            var sst = PartText(bytes, "xl/sharedStrings.xml");
            TestGroup.True(sst.Contains("a&#xD;b"), "a\\rb written as a&#xD;b");
            TestGroup.True(sst.Contains("a&#xD;\nb"), "a\\r\\nb written as a&#xD;\\nb");
            TestGroup.True(sst.Contains("<t>a\nb</t>"), "a\\nb written with a bare \\n");
        });

        g.Check("XlsxWriter (streaming): text and formula text round-trip, no CR byte in any part", () =>
        {
            var ms = new MemoryStream();
            using (var w = XlsxWriter.Create(ms))
            {
                using var sh = w.AddSheet("S");
                foreach (var t in Samples)
                    sh.WriteRow(r => r.Cell(t).Formula("\"x" + t + "\"", t).Comment(t, "Author", t));
                w.Save();
            }
            var bytes = ms.ToArray();
            NoCarriageReturnByte(bytes);
            using var reader = XlsxReader.Open(new MemoryStream(bytes), new XlsxReaderOptions { TreatFirstRowAsHeaders = false });
            int i = 0;
            foreach (var row in reader.Sheet(1).Rows)
            {
                TestGroup.Eq(Samples[i], row.GetString(0), $"row {i + 1} text");
                TestGroup.Eq("\"x" + Samples[i] + "\"", row.GetFormula(1), $"row {i + 1} formula");
                TestGroup.Eq(Samples[i], row.GetString(2), $"row {i + 1} comment cell");
                i++;
            }
            TestGroup.Eq(Samples.Length, i, "rows read");
            var wb = Workbook.Load(new MemoryStream(bytes));
            for (int r = 1; r <= Samples.Length; r++)
                TestGroup.Eq(Samples[r - 1], wb.Sheets[0].Comments.Single(c => c.Reference == $"C{r}").Text, $"comment C{r}");
        });

        g.Check("Load and save again: the carriage returns survive a second round trip", () =>
        {
            var wb = Workbook.Load(new MemoryStream(SaveModel()));
            var ms = new MemoryStream();
            wb.SaveTo(ms);
            NoCarriageReturnByte(ms.ToArray());
            var again = Workbook.Load(new MemoryStream(ms.ToArray()));
            for (int i = 0; i < Samples.Length; i++)
                TestGroup.Eq(Samples[i], again.Sheets[0].Cell(i + 1, 1).Value, $"A{i + 1} after a second save");
        });

        g.Check("Text without a CR is written exactly as 2.2.1 wrote it on Linux", () =>
        {
            var ms = new MemoryStream();
            using (var w = XlsxWriter.Create(ms))
            {
                w.AddSheet("S").WriteRow("plain", " lead", "tab\there", "line\nbreak", "naïve ✓ 😀");
                w.Save();
            }
            var xml = PartText(ms.ToArray(), "xl/sharedStrings.xml");
            foreach (var t in new[] { "<t>plain</t>", "<t xml:space=\"preserve\"> lead</t>", "<t>tab\there</t>", "<t>line\nbreak</t>", "<t>naïve ✓ 😀</t>" })
                TestGroup.True(xml.Contains(t), "unchanged: " + t.Replace("\n", "\\n"));
        });

        g.Check("D-459: the parts written from fixed text (the built-in theme, docProps/core.xml) are the same bytes whatever the source checkout's line endings: the declaration, then a bare \\n", () =>
        {
            const string decl = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
            var bytes = SaveModel();
            var theme = PartText(bytes, "xl/theme/theme1.xml");
            var core = PartText(bytes, "docProps/core.xml");
            TestGroup.True(theme.StartsWith(decl + "<a:theme ", StringComparison.Ordinal), "theme1.xml: declaration + \\n + <a:theme");
            TestGroup.True(core.StartsWith(decl + "<cp:coreProperties ", StringComparison.Ordinal), "core.xml: declaration + \\n + <cp:coreProperties");
            TestGroup.Eq(1, theme.Count(c => c == '\n'), "theme1.xml has exactly one line break");
            TestGroup.Eq(1, core.Count(c => c == '\n'), "core.xml has exactly one line break");
        });

        g.Check("D-459: no CR byte in any part from every writer path: a protected workbook with a password to modify, styles and defined names (model and streaming), encrypted and decrypted again, and every xlsx/.ods fixture loaded and saved", () =>
        {
            var wb = Workbook.Load(new MemoryStream(SaveModel()));
            wb.Sheets[0].Cell("G1").Value = 1.5;
            wb.Sheets[0].Cell("G1").Style = new CellStyleBuilder().Bold().Build();
            wb.Sheets[0].Protect("sheet-pw");
            wb.Protect("book-pw");
            wb.SetWriteProtection("modify-pw", true, "Asha");
            var ms = new MemoryStream();
            wb.SaveTo(ms);
            NoCarriageReturnByte(ms.ToArray());

            var sms = new MemoryStream();
            using (var w = XlsxWriter.Create(sms))
            {
                w.ProtectWorkbook("book-pw", true, false);
                w.WriteProtection = WriteProtection.Create("modify-pw", true, "Asha", 1_000);
                using (var sh = w.AddSheet("S"))
                    sh.WriteRow("x\ry", 2.5, true);
                w.AddDefinedName("Total", "S!$B$1");
                w.Save();
            }
            NoCarriageReturnByte(sms.ToArray());

            // Encrypted: decrypt with the library's own loader, save plain, and check that package.
            var ems = new MemoryStream();
            wb.SaveTo(ems, new EncryptionOptions { Password = "open-pw", SpinCount = 1_000 });
            var dec = new MemoryStream();
            Workbook.Load(new MemoryStream(ems.ToArray()), "open-pw", null).SaveTo(dec);
            NoCarriageReturnByte(dec.ToArray());

            int fixtures = 0;
            foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext is not (".xlsx" or ".ods")) continue;
                if (Path.GetFileName(path).Contains("password", StringComparison.OrdinalIgnoreCase)) continue;
                var src = File.ReadAllBytes(path);
                var outMs = new MemoryStream();
                (ext == ".ods" ? Workbook.LoadOds(path) : Workbook.Load(new MemoryStream(src))).SaveTo(outMs);
                NoNewCarriageReturnByte(ext == ".xlsx" ? src : null, outMs.ToArray());
                fixtures++;
            }
            TestGroup.True(fixtures >= 2, "fixtures checked: " + fixtures);
        });

        g.Finish();
    }

    private static byte[] SaveModel()
    {
        var wb = new Workbook();
        var s = wb.AddSheet("S");
        for (int i = 0; i < Samples.Length; i++)
        {
            var t = Samples[i];
            int r = i + 1;
            s.Cell(r, 1).Value = t;
            s.Cell(r, 2).RichText = new RichText(new RichTextRun("bold ", new RichTextFont { Bold = true }), new RichTextRun(t));
            s.Cell(r, 3).Formula = "\"x" + t + "\"";
            s.Cell(r, 3).CachedValue = t;
            s.AddComment($"D{r}", "Author", t);
            s.AddHyperlink($"E{r}", "https://example.com/", null, t, t);
        }
        s.SetHeaderFooter("&Chead\rer", "&Cfoot\r\ner");
        var dv = DataValidation.WholeNumber(1, 10);
        dv.PromptTitle = "prompt\rtitle";
        dv.PromptMessage = "prompt\r\nmessage";
        dv.ErrorMessage = "error\rmessage";
        s.AddDataValidation("F1:F5", dv);
        var ms = new MemoryStream();
        wb.SaveTo(ms);
        return ms.ToArray();
    }

    /// <summary>Fails naming every part that holds a CR byte (D-459: all of them, not only the first).</summary>
    private static void NoCarriageReturnByte(byte[] zip) => NoNewCarriageReturnByte(null, zip);

    /// <summary>
    /// Fails naming every part of <paramref name="output"/> that holds a CR byte, except a part the
    /// <paramref name="source"/> package already had with a CR (kept exactly as loaded, by design).
    /// </summary>
    private static void NoNewCarriageReturnByte(byte[]? source, byte[] output)
    {
        var allowed = new HashSet<string>(StringComparer.Ordinal);
        if (source is not null)
            foreach (var (name, data) in Parts(source))
                if (Array.IndexOf(data, (byte)'\r') >= 0) allowed.Add(name);
        var bad = Parts(output).Where(p => Array.IndexOf(p.Data, (byte)'\r') >= 0 && !allowed.Contains(p.Name))
                               .Select(p => p.Name).ToList();
        TestGroup.True(bad.Count == 0, string.Join(", ", bad) + " hold(s) a CR byte");
    }

    private static List<(string Name, byte[] Data)> Parts(byte[] zip)
    {
        var list = new List<(string, byte[])>();
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        foreach (var e in archive.Entries)
        {
            using var s = e.Open();
            var buf = new MemoryStream();
            s.CopyTo(buf);
            list.Add((e.FullName, buf.ToArray()));
        }
        return list;
    }

    private static string PartText(byte[] zip, string part)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        using var s = archive.GetEntry(part)!.Open();
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }
}

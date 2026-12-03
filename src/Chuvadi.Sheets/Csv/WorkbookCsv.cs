using System;
using System.IO;
using System.Text;
using Chuvadi.Sheets.Csv;

namespace Chuvadi.Sheets.Model;

public sealed partial class Workbook
{
    private const int GridRows = 1_048_576;
    private const int GridColumns = 16_384;

    /// <summary>
    /// Since 2.3.0: loads a CSV or TSV file as a workbook with one sheet, named after the file (characters a sheet
    /// name can't hold become <c>_</c>; at most 31 characters). Every non-empty field becomes a text cell holding the
    /// field exactly as written: nothing is converted to a number or date, trimmed or evaluated, so "007", "1/2" and
    /// "=SUM(A1)" stay text. Empty fields make no cell. Every record is a row, the first one too
    /// (<see cref="CsvReaderOptions.HasHeaderRow"/> is ignored here).
    /// </summary>
    /// <exception cref="CsvLimitExceededException">A <see cref="CsvReaderOptions"/> limit was exceeded.</exception>
    /// <exception cref="CsvFormatException">More rows or columns than a worksheet holds, or a quote error under
    /// <see cref="CsvQuoteMode.Strict"/>.</exception>
    public static Workbook LoadCsv(string path, CsvReaderOptions? options = null)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        using var reader = CsvReader.Open(path, WithoutHeader(options));
        return FromCsv(reader, SheetNameFromPath(path), options);
    }

    /// <summary>Since 2.3.0: as <see cref="LoadCsv(string, CsvReaderOptions?)"/>, from a stream (left open), into a
    /// sheet with the name given.</summary>
    public static Workbook LoadCsv(Stream input, CsvReaderOptions? options = null, string sheetName = "Sheet1")
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (string.IsNullOrEmpty(sheetName)) throw new ArgumentException("Sheet name required.", nameof(sheetName));
        using var reader = CsvReader.Open(input, WithoutHeader(options));
        return FromCsv(reader, sheetName, options);
    }

    private static CsvReaderOptions WithoutHeader(CsvReaderOptions? options)
    {
        var o = options?.Clone() ?? new CsvReaderOptions();
        o.HasHeaderRow = false;
        return o;
    }

    private static Workbook FromCsv(CsvReader reader, string sheetName, CsvReaderOptions? options)
    {
        long? maxCells = (options ?? new CsvReaderOptions()).MaxCells;
        var wb = new Workbook();
        var sheet = wb.AddSheet(sheetName);
        long cells = 0;
        int r = 0;
        foreach (var row in reader.Rows)
        {
            r++;
            if (r > GridRows)
                throw new CsvFormatException($"The file has more than {GridRows:N0} records, more than a worksheet holds (line {row.LineNumber}).", row.LineNumber);
            if (row.Count > GridColumns)
                throw new CsvFormatException($"The record at line {row.LineNumber} has {row.Count:N0} fields, more than a worksheet's {GridColumns:N0} columns.", row.LineNumber);
            for (int c = 0; c < row.Count; c++)
            {
                var text = row[c];
                if (text.Length == 0) continue;
                cells++;
                if (maxCells is long max && cells > max)
                    throw new CsvLimitExceededException(nameof(CsvReaderOptions.MaxCells), max, cells, $"the record at line {row.LineNumber}");
                sheet.Cell(r, c + 1).Value = text;
            }
        }
        return wb;
    }

    internal static string SheetNameFromPath(string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        var sb = new StringBuilder(stem.Length);
        foreach (var ch in stem) sb.Append(ch is ':' or '\\' or '/' or '?' or '*' or '[' or ']' || char.IsControl(ch) ? '_' : ch);
        var name = sb.ToString();
        if (name.Length > 31) name = name.Substring(0, char.IsHighSurrogate(name[30]) ? 30 : 31);
        name = name.Trim('\'');
        return name.Length == 0 ? "Sheet1" : name;
    }
}

using System;
using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Sheets.Csv;

/// <summary>What <see cref="CsvWriter"/> does with text that a spreadsheet app may run as a formula.</summary>
public enum FormulaLikeText
{
    /// <summary>
    /// Write it exactly as it is (the default): data is never changed. Each such cell is listed in
    /// <see cref="CsvWriteReport.FormulaLikeCells"/> so the app can warn. For a file meant to be opened in Excel,
    /// export .xlsx instead, where text always stays text.
    /// </summary>
    AsWritten = 0,

    /// <summary>
    /// Write an apostrophe (<c>'</c>) before it, OWASP's CSV-injection advice: Excel then shows it as text and doesn't
    /// run it. The apostrophe stays visible in the cell (checked in Excel 2021 opening the CSV), and it is in the file for
    /// every other program too, so this changes the data and is off by default. The cells are still listed in the report.
    /// </summary>
    PrefixApostrophe = 1,
}

/// <summary>Which form of a value <see cref="CsvWriter"/> writes.</summary>
public enum CsvValueMode
{
    /// <summary>
    /// The value itself (the default), exact and culture-independent: numbers in the shortest form that reads back
    /// to the same number (never rounded), dates as ISO 8601 (<see cref="CsvWriterOptions.DateFormat"/> and
    /// relatives), booleans as TRUE and FALSE, text as it is.
    /// </summary>
    Raw = 0,

    /// <summary>
    /// The text a spreadsheet shows, as Excel's "Save as CSV" writes it: a cell's number format applied (a value
    /// shown as 1.23 is written 1.23 even when it is 1.23456). For values that aren't sheet cells, the value formatted
    /// with <see cref="CsvWriterOptions.Culture"/>. Loses precision; use only when the shown text is what's wanted.
    /// </summary>
    Displayed = 1,
}

/// <summary>Options for <see cref="CsvWriter"/> and the <c>ToCsv</c> one-liners (since 2.3.0).</summary>
public sealed class CsvWriterOptions
{
    private string _newLine = "\r\n";
    private Encoding _encoding = new UTF8Encoding(false);

    /// <summary>The field separator. Default comma. Can't be the quote character, CR or LF.</summary>
    public char Delimiter { get; set; } = ',';

    /// <summary>The quote character. Default <c>"</c>.</summary>
    public char Quote { get; set; } = '"';

    /// <summary>
    /// When true, every field is quoted. When false (the default), a field is quoted only when it must be: it holds the
    /// delimiter, the quote, CR or LF, or starts or ends with a space (so no reader trims it). A quote inside a quoted
    /// field is written twice.
    /// </summary>
    public bool QuoteAll { get; set; }

    /// <summary>The record separator: "\r\n" (the default; RFC 4180 and Excel), "\n" or "\r".</summary>
    public string NewLine
    {
        get => _newLine;
        set => _newLine = value is "\r\n" or "\n" or "\r" ? value : throw new ArgumentException("NewLine must be \"\\r\\n\", \"\\n\" or \"\\r\".", nameof(value));
    }

    /// <summary>
    /// The text encoding. Default UTF-8. A character the encoding can't hold throws <see cref="ArgumentException"/>
    /// naming the row and column; it is never replaced by "?".
    /// </summary>
    public Encoding Encoding
    {
        get => _encoding;
        set => _encoding = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// When true (the default), the encoding's byte-order mark is written first (for UTF-8: EF BB BF). Excel needs it
    /// to read UTF-8 (Tamil, ₹, accents) instead of the system code page. Encodings with no mark write none.
    /// </summary>
    public bool WriteByteOrderMark { get; set; } = true;

    /// <summary>
    /// What happens to text starting with <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, TAB or CR (see
    /// <see cref="CsvWriteReport.FormulaLikeCells"/>). Default <see cref="Csv.FormulaLikeText.AsWritten"/>.
    /// </summary>
    public FormulaLikeText FormulaLikeText { get; set; } = FormulaLikeText.AsWritten;

    /// <summary>Raw values (the default) or the displayed text.</summary>
    public CsvValueMode Values { get; set; } = CsvValueMode.Raw;

    /// <summary>The culture for <see cref="CsvValueMode.Displayed"/>. Null (the default) = the current culture.
    /// Raw values never use a culture.</summary>
    public IFormatProvider? Culture { get; set; }

    /// <summary>Raw dates with no time of day (and <see cref="DateOnly"/>). Default <c>yyyy-MM-dd</c>.</summary>
    public string DateFormat { get; set; } = "yyyy-MM-dd";

    /// <summary>Raw dates with a time of day. Default <c>yyyy-MM-dd HH:mm:ss.FFFFFFF</c>: fractions of a second only
    /// when there are some, so nothing is rounded away.</summary>
    public string DateTimeFormat { get; set; } = "yyyy-MM-dd HH:mm:ss.FFFFFFF";

    /// <summary>Raw times: a <see cref="TimeOnly"/>, and a date on 30 December 1899 (a time-only cell in a
    /// spreadsheet). Default <c>HH:mm:ss.FFFFFFF</c>.</summary>
    public string TimeFormat { get; set; } = "HH:mm:ss.FFFFFFF";

    /// <summary>Raw <see cref="DateTimeOffset"/> values. Default <c>yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz</c>.</summary>
    public string DateTimeOffsetFormat { get; set; } = "yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz";

    /// <summary>The ToCsv one-liners for a sequence or a DataTable write the column names first. Default true.</summary>
    public bool WriteHeaderRow { get; set; } = true;

    /// <summary>
    /// When writing a sheet: true (the default) pads every row with empty fields to the sheet's widest row, as Excel
    /// does; false ends each row at its last non-empty cell.
    /// </summary>
    public bool PadRowsToSheetWidth { get; set; } = true;

    internal CsvWriterOptions Clone() => (CsvWriterOptions)MemberwiseClone();
}

/// <summary>A cell named in a <see cref="CsvWriteReport"/>: 1-based row and column in the file, and its text.</summary>
public readonly record struct CsvCellRef(long Row, int Column, string Text);

/// <summary>What <see cref="CsvWriter.Save"/> wrote, and the cells an app may want to warn about.</summary>
public sealed class CsvWriteReport
{
    internal const int MaxListed = 1_000;
    internal readonly List<CsvCellRef> FormulaLike = new();
    internal readonly List<CsvCellRef> NoValue = new();

    /// <summary>Records written (a header row included).</summary>
    public long RowsWritten { get; internal set; }

    /// <summary>
    /// The first 1,000 text cells starting with <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, TAB or CR: a spreadsheet app may
    /// run them as formulas when the file is opened (CSV injection). <see cref="CsvCellRef.Text"/> is the text as it
    /// is, before any apostrophe. Numbers are never listed.
    /// </summary>
    public IReadOnlyList<CsvCellRef> FormulaLikeCells => FormulaLike;

    /// <summary>How many formula-like cells there were in all.</summary>
    public long FormulaLikeCount { get; internal set; }

    /// <summary>The first 1,000 sheet cells holding a formula with no saved result: written empty, since a formula is
    /// never written and never evaluated.</summary>
    public IReadOnlyList<CsvCellRef> NoValueCells => NoValue;

    /// <summary>How many such cells there were in all.</summary>
    public long NoValueCount { get; internal set; }
}

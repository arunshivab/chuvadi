using System;
using System.Text;
using System.Threading;

namespace Chuvadi.Sheets.Csv;

/// <summary>How strictly <see cref="CsvReader"/> treats quotes that break RFC 4180.</summary>
public enum CsvQuoteMode
{
    /// <summary>
    /// As Excel reads them (the default): text after a closing quote is kept as part of the field, a quote inside an
    /// unquoted field is an ordinary character, and a quote left open runs to the end of the input. Each case is kept
    /// in <see cref="CsvReader.Irregularities"/>, so nothing changes without a record of it.
    /// </summary>
    Lenient = 0,

    /// <summary>Any of those cases throws <see cref="CsvFormatException"/> with the line and field.</summary>
    Strict = 1,
}

/// <summary>
/// Options for <see cref="CsvReader"/> and <c>Workbook.LoadCsv</c> (since 2.3.0). The defaults are safe for files from
/// anywhere: every limit is on. <see cref="ForTrustedInput"/> turns the limits off. Nothing in a field is ever
/// trimmed, converted or guessed: every field is the text exactly as written.
/// </summary>
public sealed class CsvReaderOptions
{
    private Encoding? _fallback;

    /// <summary>
    /// The field separator, or null (the default) to detect it: a first line <c>sep=X</c> (Excel's own hint, see
    /// <see cref="HonourSepLine"/>) decides; else a path ending in .tsv or .tab means TAB; else the first of comma,
    /// TAB, semicolon and vertical bar that splits the first lines into the same number of fields; else comma.
    /// </summary>
    public char? Delimiter { get; set; }

    /// <summary>The quote character. Default <c>"</c>. A quote inside a quoted field is written twice.</summary>
    public char Quote { get; set; } = '"';

    /// <summary>
    /// When true, the first record is the header: it is read by <see cref="CsvReader.Open(string, CsvReaderOptions?)"/>
    /// into <see cref="CsvReader.HeaderNames"/> and not returned by <see cref="CsvReader.Rows"/>. Default false.
    /// <c>Workbook.LoadCsv</c> ignores it and keeps every record as a row.
    /// </summary>
    public bool HasHeaderRow { get; set; }

    /// <summary>
    /// When true (the default), a first line that is exactly <c>sep=X</c> (one character), as Excel writes and
    /// reads, sets the delimiter (unless <see cref="Delimiter"/> is set) and is not returned as data.
    /// </summary>
    public bool HonourSepLine { get; set; } = true;

    /// <summary>
    /// The text encoding, or null (the default) to detect it: a byte-order mark decides (UTF-8, UTF-16 LE or BE,
    /// UTF-32 LE or BE); else UTF-8 when the first 64 KB are valid UTF-8; else <see cref="FallbackEncoding"/>.
    /// </summary>
    public Encoding? Encoding { get; set; }

    /// <summary>
    /// The encoding used when there is no byte-order mark and the start of the file is not valid UTF-8. Default
    /// Windows-1252, what Excel's "CSV (Comma delimited)" writes on Western Windows systems. Must be set to a non-null
    /// encoding.
    /// </summary>
    public Encoding FallbackEncoding
    {
        get => _fallback ??= CsvEncodings.Windows1252;
        set => _fallback = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>How quotes that break RFC 4180 are treated. Default <see cref="CsvQuoteMode.Lenient"/>.</summary>
    public CsvQuoteMode QuoteMode { get; set; } = CsvQuoteMode.Lenient;

    /// <summary>The most bytes read from the input. Default 256 MB; null = no limit.</summary>
    public long? MaxInputBytes { get; set; } = 256L * 1024 * 1024;

    /// <summary>The most records, the header record included. Default 1,048,576 (Excel's rows); null = no limit.</summary>
    public long? MaxRows { get; set; } = 1_048_576;

    /// <summary>The most fields in one record. Default 16,384 (Excel's columns); null = no limit.</summary>
    public int? MaxColumns { get; set; } = 16_384;

    /// <summary>
    /// The most characters in one field. Default 32,767 (Excel's cell limit); this also stops a quote left open from
    /// swallowing the rest of a large file. Null = no limit.
    /// </summary>
    public int? MaxFieldLength { get; set; } = 32_767;

    /// <summary>The most cells <c>Workbook.LoadCsv</c> builds. Default 4,000,000; null = no limit. Not used by
    /// <see cref="CsvReader"/> itself, which holds one record at a time.</summary>
    public long? MaxCells { get; set; } = 4_000_000;

    /// <summary>Checked at least every 16,384 characters and every record.</summary>
    public CancellationToken CancellationToken { get; set; }

    /// <summary>Options with every limit off, for files you trust. Everything else as the defaults.</summary>
    public static CsvReaderOptions ForTrustedInput() => new()
    {
        MaxInputBytes = null,
        MaxRows = null,
        MaxColumns = null,
        MaxFieldLength = null,
        MaxCells = null,
    };

    internal CsvReaderOptions Clone() => (CsvReaderOptions)MemberwiseClone();
}

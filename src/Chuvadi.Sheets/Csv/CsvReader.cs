using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Chuvadi.Sheets.Csv;

/// <summary>The kind of an <see cref="CsvIrregularity"/>: a quote that breaks RFC 4180, read the way Excel reads it.</summary>
public enum CsvIrregularityKind
{
    /// <summary>Text followed a closing quote (<c>"ab"cd</c>); it was kept as part of the field (<c>abcd</c>).</summary>
    TextAfterClosingQuote,

    /// <summary>A quote inside a field that did not start with one (<c>ab"cd</c>); it was kept as an ordinary character.</summary>
    QuoteInUnquotedField,

    /// <summary>A quoted field was never closed; it ran to the end of the input.</summary>
    UnclosedQuote,
}

/// <summary>One place where <see cref="CsvQuoteMode.Lenient"/> read a quote that breaks RFC 4180.</summary>
public sealed class CsvIrregularity
{
    internal CsvIrregularity(long lineNumber, int fieldIndex, CsvIrregularityKind kind)
    {
        LineNumber = lineNumber;
        FieldIndex = fieldIndex;
        Kind = kind;
    }

    /// <summary>The 1-based line the field starts on.</summary>
    public long LineNumber { get; }

    /// <summary>The 0-based index of the field in its record, as in <see cref="CsvRow"/>.</summary>
    public int FieldIndex { get; }

    public CsvIrregularityKind Kind { get; }

    public override string ToString() => $"line {LineNumber}, field {FieldIndex}: {Kind}";
}

/// <summary>One record of a CSV file: its fields, each the text exactly as written (quotes removed, doubled quotes
/// made single, nothing else changed).</summary>
public sealed class CsvRow : IReadOnlyList<string>
{
    private readonly string[] _fields;

    internal CsvRow(long lineNumber, string[] fields)
    {
        LineNumber = lineNumber;
        _fields = fields;
    }

    /// <summary>The 1-based line the record starts on (a quoted field can span lines).</summary>
    public long LineNumber { get; }

    /// <summary>The number of fields. Records keep their own length: a short record is not padded.</summary>
    public int Count => _fields.Length;

    /// <summary>The field at a 0-based index.</summary>
    public string this[int index] => _fields[index];

    /// <summary>A copy of the fields.</summary>
    public string[] ToArray() => (string[])_fields.Clone();

    public IEnumerator<string> GetEnumerator() => ((IEnumerable<string>)_fields).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _fields.GetEnumerator();
}

/// <summary>
/// A streaming CSV and TSV reader (since 2.3.0): RFC 4180, with Excel's tolerance (see <see cref="CsvQuoteMode"/>).
/// One pass, linear time, one record in memory at a time. Fields are text exactly as written: never trimmed, never
/// converted to numbers or dates, never evaluated. A field that looks like a formula is just text.
/// </summary>
/// <example><code>
/// using var csv = CsvReader.Open("patients.csv", new CsvReaderOptions { HasHeaderRow = true });
/// foreach (var row in csv.Rows)
///     Console.WriteLine($"{row.LineNumber}: {row[0]}");
/// </code></example>
public sealed class CsvReader : IDisposable
{
    private const int SniffBytes = 64 * 1024;
    private const int MaxListedIrregularities = 1_000;

    private readonly CsvReaderOptions _o;
    private readonly Stream _owned;
    private readonly bool _ownsStream;
    private readonly CharSource _src;
    private readonly CountingDecoderFallback _fallback = new();
    private readonly List<CsvIrregularity> _irregularities = new();
    private readonly StringBuilder _sb = new();
    private readonly List<string> _fields = new();
    private long _line = 1;
    private long _rows;
    private long _records;   // every record, the header included (MaxRows counts these)
    private long _irregularityCount;
    private bool _rowsTaken;
    private bool _disposed;

    private CsvReader(Stream stream, bool ownsStream, CsvReaderOptions options, string? path)
    {
        _o = options;
        _owned = stream;
        _ownsStream = ownsStream;
        var limited = new LimitedReadStream(stream, options.MaxInputBytes);

        // Sniff the start: the byte-order mark, the encoding, Excel's sep= line and the delimiter.
        var sniff = new byte[SniffBytes];
        int n = 0;
        while (n < sniff.Length)
        {
            int got = limited.Read(sniff, n, sniff.Length - n);
            if (got <= 0) break;
            n += got;
        }
        bool wholeInput = n < sniff.Length;
        var head = new ReadOnlySpan<byte>(sniff, 0, n);

        Encoding chosen;
        int skip = 0;
        if (options.Encoding is { } given)
        {
            chosen = given;
            var pre = given.GetPreamble();
            if (pre.Length > 0 && head.StartsWith(pre)) { skip = pre.Length; HadByteOrderMark = true; }
        }
        else
        {
            var (bom, len) = CsvEncodings.DetectBom(head);
            if (bom is not null) { chosen = bom; skip = len; HadByteOrderMark = true; }
            else chosen = CsvEncodings.IsValidUtf8(head, wholeInput) ? CsvEncodings.Utf8NoBom : options.FallbackEncoding;
        }
        Encoding = chosen;

        var sample = chosen.GetString(sniff, skip, n - skip);   // replacement chars here are not counted
        int sampleStart = 0;
        char? fromSepLine = null;
        if (options.HonourSepLine && sample.Length >= 5 && sample.StartsWith("sep=", StringComparison.Ordinal)
            && (sample.Length == 5 || sample[5] == '\r' || sample[5] == '\n'))
        {
            HadSepLine = true;
            fromSepLine = sample[4];
            sampleStart = 5;
            if (sampleStart < sample.Length && sample[sampleStart] == '\r') sampleStart++;
            if (sampleStart < sample.Length && sample[sampleStart] == '\n') sampleStart++;
        }

        if (options.Delimiter is { } d) Delimiter = d;
        else if (fromSepLine is { } s) Delimiter = s;
        else if (path is not null && (path.EndsWith(".tsv", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".tab", StringComparison.OrdinalIgnoreCase))) Delimiter = '\t';
        else Delimiter = DetectDelimiter(sample.AsSpan(sampleStart), options.Quote, wholeInput);

        if (Delimiter == options.Quote || Delimiter is '\r' or '\n')
            throw new ArgumentException($"The delimiter {Show(Delimiter)} can't be the quote character or a line break.", nameof(options));

        _src = new CharSource(sniff, skip, n, limited, CsvEncodings.Counting(chosen, _fallback), options);

        if (HadSepLine)
        {
            // Consume the sep= line exactly as the sample saw it.
            for (int i = 0; i < 5; i++) _src.Read();
            if (_src.Peek() == '\r') { _src.Read(); if (_src.Peek() == '\n') _src.Read(); }
            else if (_src.Peek() == '\n') _src.Read();
            _line++;
        }

        if (options.HasHeaderRow)
        {
            var header = ReadRecord();
            HeaderNames = header is null ? Array.Empty<string>() : header.ToArray();
        }
    }

    /// <summary>Opens a file. A path ending in .tsv or .tab reads TAB-separated unless a delimiter is set or found
    /// on a <c>sep=</c> line.</summary>
    public static CsvReader Open(string path, CsvReaderOptions? options = null)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan);
        try { return new CsvReader(fs, ownsStream: true, (options ?? new CsvReaderOptions()).Clone(), path); }
        catch { fs.Dispose(); throw; }
    }

    /// <summary>Reads from a stream (it need not be seekable). The stream is left open when the reader is disposed.</summary>
    public static CsvReader Open(Stream stream, CsvReaderOptions? options = null)
    {
        if (stream is null) throw new ArgumentNullException(nameof(stream));
        return new CsvReader(stream, ownsStream: false, (options ?? new CsvReaderOptions()).Clone(), null);
    }

    /// <summary>The field separator in use (given, from a <c>sep=</c> line, or detected).</summary>
    public char Delimiter { get; }

    /// <summary>The text encoding in use (given or detected).</summary>
    public Encoding Encoding { get; }

    /// <summary>True when the input started with a byte-order mark (not returned as data).</summary>
    public bool HadByteOrderMark { get; }

    /// <summary>True when the first line was Excel's <c>sep=X</c> hint (not returned as data).</summary>
    public bool HadSepLine { get; }

    /// <summary>The header record's fields when <see cref="CsvReaderOptions.HasHeaderRow"/> is set (empty for an empty
    /// input), else null.</summary>
    public IReadOnlyList<string>? HeaderNames { get; }

    /// <summary>Bytes that could not be decoded in <see cref="Encoding"/> so far; each bad sequence became U+FFFD.
    /// Zero for a clean file. Final once <see cref="Rows"/> has been read to the end.</summary>
    public long InvalidBytes => _fallback.Count;

    /// <summary>The first 1,000 places <see cref="CsvQuoteMode.Lenient"/> read a quote that breaks RFC 4180, so far.</summary>
    public IReadOnlyList<CsvIrregularity> Irregularities => _irregularities;

    /// <summary>How many such places there were in all, so far.</summary>
    public long IrregularityCount => _irregularityCount;

    /// <summary>Records returned so far (the header record not counted).</summary>
    public long RowsRead => _rows;

    /// <summary>The records, in order. Can be enumerated once.</summary>
    public IEnumerable<CsvRow> Rows
    {
        get
        {
            if (_rowsTaken) throw new InvalidOperationException("Rows can be enumerated only once.");
            _rowsTaken = true;
            return Enumerate();
        }
    }

    private IEnumerable<CsvRow> Enumerate()
    {
        while (ReadRow() is { } row) yield return row;
    }

    /// <summary>The next record, or null at the end of the input. Use this or <see cref="Rows"/>, not both.</summary>
    public CsvRow? ReadRow()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(CsvReader));
        var row = ReadRecord();
        if (row is not null) _rows++;
        return row;
    }

    private CsvRow? ReadRecord()
    {
        _o.CancellationToken.ThrowIfCancellationRequested();
        if (_src.Peek() < 0) return null;
        long recordLine = _line;
        if (_o.MaxRows is long maxRows && _records + 1 > maxRows)
            throw new CsvLimitExceededException(nameof(CsvReaderOptions.MaxRows), maxRows, _records + 1, $"the record at line {recordLine}");
        _records++;
        _fields.Clear();
        char delim = Delimiter, quote = _o.Quote;
        while (true)
        {
            _sb.Clear();
            int fieldIndex = _fields.Count;
            if (_o.MaxColumns is int maxCols && fieldIndex + 1 > maxCols)
                throw new CsvLimitExceededException(nameof(CsvReaderOptions.MaxColumns), maxCols, fieldIndex + 1, $"record at line {recordLine}");
            long fieldLine = _line;
            int c = _src.Peek();
            bool endOfRecord;
            if (c == quote)
            {
                _src.Read();
                while (true)
                {
                    c = _src.Read();
                    if (c < 0)
                    {
                        Irregular(fieldLine, fieldIndex, CsvIrregularityKind.UnclosedQuote, "a quoted field is never closed");
                        break;
                    }
                    if (c == quote)
                    {
                        if (_src.Peek() == quote) { _src.Read(); Append(quote, recordLine); continue; }
                        break;
                    }
                    if (c == '\n' || (c == '\r' && _src.Peek() != '\n')) _line++;
                    Append((char)c, recordLine);
                }
                c = _src.Peek();
                if (c >= 0 && c != delim && c != '\r' && c != '\n')
                {
                    Irregular(fieldLine, fieldIndex, CsvIrregularityKind.TextAfterClosingQuote, "text follows a closing quote");
                    endOfRecord = ReadUnquoted(delim, quote, fieldLine, fieldIndex, recordLine, reportQuotes: false);
                }
                else endOfRecord = Terminator(delim);
            }
            else endOfRecord = ReadUnquoted(delim, quote, fieldLine, fieldIndex, recordLine, reportQuotes: true);

            _fields.Add(_sb.ToString());
            if (endOfRecord) break;
        }
        return new CsvRow(recordLine, _fields.ToArray());
    }

    /// <summary>Reads an unquoted field (or the rest of one after a closing quote) up to and including its
    /// terminator. True when the record ends there.</summary>
    private bool ReadUnquoted(char delim, char quote, long fieldLine, int fieldIndex, long recordLine, bool reportQuotes)
    {
        bool reported = !reportQuotes;
        while (true)
        {
            int c = _src.Peek();
            if (c < 0 || c == delim || c == '\r' || c == '\n') return Terminator(delim);
            _src.Read();
            if (c == quote && !reported)
            {
                Irregular(fieldLine, fieldIndex, CsvIrregularityKind.QuoteInUnquotedField, "a quote inside an unquoted field");
                reported = true;
            }
            Append((char)c, recordLine);
        }
    }

    /// <summary>Consumes the delimiter or line break after a field. True at the end of a record.</summary>
    private bool Terminator(char delim)
    {
        int c = _src.Peek();
        if (c < 0) return true;
        if (c == delim) { _src.Read(); return false; }
        _src.Read();
        if (c == '\r' && _src.Peek() == '\n') _src.Read();
        _line++;
        return true;
    }

    private void Append(char c, long recordLine)
    {
        if (_o.MaxFieldLength is int max && _sb.Length + 1 > max)
            throw new CsvLimitExceededException(nameof(CsvReaderOptions.MaxFieldLength), max, _sb.Length + 1, $"a field in the record at line {recordLine}");
        _sb.Append(c);
    }

    private void Irregular(long line, int field, CsvIrregularityKind kind, string what)
    {
        if (_o.QuoteMode == CsvQuoteMode.Strict)
            throw new CsvFormatException($"Line {line}, field {field}: {what} (QuoteMode is Strict).", line);
        _irregularityCount++;
        if (_irregularities.Count < MaxListedIrregularities) _irregularities.Add(new CsvIrregularity(line, field, kind));
    }

    /// <summary>The first of comma, TAB, semicolon and bar that splits the first records into the same number
    /// (more than one) of fields; among those, the one giving the most fields. Comma when none does.</summary>
    internal static char DetectDelimiter(ReadOnlySpan<char> sample, char quote, bool wholeInput)
    {
        ReadOnlySpan<char> candidates = stackalloc char[] { ',', '\t', ';', '|' };
        char best = ',';
        int bestFields = 1;
        foreach (var cand in candidates)
        {
            int fields = ConsistentFieldCount(sample, cand, quote, wholeInput);
            if (fields > bestFields) { best = cand; bestFields = fields; }
        }
        return best;
    }

    private static int ConsistentFieldCount(ReadOnlySpan<char> s, char delim, char quote, bool wholeInput)
    {
        const int MaxRecords = 20;
        int expected = -1, records = 0, fields = 1, i = 0;
        bool inQuotes = false, atFieldStart = true;
        while (i < s.Length && records < MaxRecords)
        {
            char c = s[i++];
            if (inQuotes)
            {
                if (c == quote) { if (i < s.Length && s[i] == quote) i++; else inQuotes = false; }
                continue;
            }
            if (c == quote && atFieldStart) { inQuotes = true; atFieldStart = false; continue; }
            if (c == delim) { fields++; atFieldStart = true; continue; }
            if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i < s.Length && s[i] == '\n') i++;
                if (expected < 0) expected = fields;
                else if (fields != expected) return 0;
                records++;
                fields = 1;
                atFieldStart = true;
                continue;
            }
            atFieldStart = false;
        }
        // The last record counts only when the sample is the whole input (else it may be cut off).
        if (records < MaxRecords && wholeInput && !inQuotes && (i > 0 && s[i - 1] != '\n' && s[i - 1] != '\r'))
        {
            if (expected < 0) expected = fields;
            else if (fields != expected) return 0;
        }
        return expected > 1 ? expected : 0;
    }

    private static string Show(char c) => c switch { '\t' => "TAB", '\r' => "CR", '\n' => "LF", _ => $"'{c}'" };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_ownsStream) _owned.Dispose();
    }

    /// <summary>Decodes the sniffed bytes, then the rest of the stream, one buffer at a time.</summary>
    private sealed class CharSource
    {
        private readonly byte[] _prefix;
        private int _prefixPos;
        private readonly int _prefixEnd;
        private readonly Stream _rest;
        private readonly Decoder _decoder;
        private readonly CsvReaderOptions _o;
        private readonly byte[] _bytes = new byte[16 * 1024];
        private readonly char[] _chars;
        private int _pos, _len;
        private bool _eof;

        public CharSource(byte[] prefix, int start, int end, Stream rest, Encoding encoding, CsvReaderOptions o)
        {
            _prefix = prefix;
            _prefixPos = start;
            _prefixEnd = end;
            _rest = rest;
            _decoder = encoding.GetDecoder();
            _o = o;
            _chars = new char[encoding.GetMaxCharCount(_bytes.Length) + 2];
        }

        public int Peek() => _pos < _len || Fill() ? _chars[_pos] : -1;

        public int Read() => _pos < _len || Fill() ? _chars[_pos++] : -1;

        private bool Fill()
        {
            while (true)
            {
                if (_eof) return false;
                _o.CancellationToken.ThrowIfCancellationRequested();
                int n;
                bool flush = false;
                if (_prefixPos < _prefixEnd)
                {
                    n = Math.Min(_bytes.Length, _prefixEnd - _prefixPos);
                    Buffer.BlockCopy(_prefix, _prefixPos, _bytes, 0, n);
                    _prefixPos += n;
                }
                else
                {
                    n = _rest.Read(_bytes, 0, _bytes.Length);
                    if (n <= 0) { n = 0; flush = true; _eof = true; }
                }
                _len = _decoder.GetChars(_bytes, 0, n, _chars, 0, flush);
                _pos = 0;
                if (_len > 0) return true;
            }
        }
    }

    /// <summary>Counts the bytes read and stops at <see cref="CsvReaderOptions.MaxInputBytes"/>.</summary>
    private sealed class LimitedReadStream : Stream
    {
        private readonly Stream _inner;
        private readonly long? _max;
        private long _read;

        public LimitedReadStream(Stream inner, long? max) { _inner = inner; _max = max; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = _inner.Read(buffer, offset, count);
            _read += n;
            if (_max is long max && _read > max)
                throw new CsvLimitExceededException(nameof(CsvReaderOptions.MaxInputBytes), max, _read, "the input is larger");
            return n;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _read; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

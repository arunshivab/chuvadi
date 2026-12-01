using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Chuvadi.Internal;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.Csv;

/// <summary>
/// A streaming CSV writer (since 2.3.0). Writes values, never formulas: a sheet cell holding a formula is written as its
/// saved result. Data is never changed: text that looks like a formula is written exactly as it is by default and
/// listed in the <see cref="CsvWriteReport"/> (see <see cref="FormulaLikeText"/>). For a file meant to be opened in
/// Excel, export .xlsx instead, where text stays text.
/// </summary>
/// <example><code>
/// using var csv = CsvWriter.Create("out.csv");
/// csv.WriteRow("Name", "Ward", "Bill");
/// csv.WriteRow("Asha Demo", 3, 1500.75);
/// var report = csv.Save();
/// if (report.FormulaLikeCount > 0) { /* warn the user before they open it in Excel */ }
/// </code></example>
public sealed class CsvWriter : IDisposable
{
    private static readonly DateTime TimeOnlyDate = new(1899, 12, 30);

    private readonly CsvWriterOptions _o;
    private readonly Stream _out;
    private readonly bool _ownsStream;
    private readonly string? _target, _temp;
    private readonly Encoder _encoder;
    private readonly Encoding _strict;
    private readonly char[] _chars = new char[8 * 1024];
    private readonly byte[] _bytes;
    private int _charCount;
    private readonly CsvWriteReport _report = new();
    private readonly List<string> _row = new();
    private bool _saved, _disposed;

    private CsvWriter(Stream output, bool ownsStream, CsvWriterOptions options, string? target, string? temp)
    {
        _o = options;
        if (_o.Delimiter == _o.Quote || _o.Delimiter is '\r' or '\n' || _o.Quote is '\r' or '\n')
            throw new ArgumentException("The delimiter and the quote must differ and can't be CR or LF.", nameof(options));
        _out = output;
        _ownsStream = ownsStream;
        _target = target;
        _temp = temp;
        _strict = (Encoding)_o.Encoding.Clone();
        _strict.EncoderFallback = EncoderFallback.ExceptionFallback;
        _encoder = _strict.GetEncoder();
        _bytes = new byte[_strict.GetMaxByteCount(_chars.Length) + 16];
        if (_o.WriteByteOrderMark)
        {
            var pre = ByteOrderMark(_o.Encoding);
            _out.Write(pre, 0, pre.Length);
        }
    }

    /// <summary>
    /// Writes to a file. The file is created or replaced only when <see cref="Save"/> succeeds: until then the output
    /// goes to a temporary file beside it, so a failed save, or a writer disposed without Save, leaves an existing file
    /// untouched (as <see cref="XlsxWriter"/> does).
    /// </summary>
    public static CsvWriter Create(string path, CsvWriterOptions? options = null)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        var target = TempFiles.ResolveTarget(Path.GetFullPath(path));
        TempFiles.ProbeWritable(target);
        var temp = TempFiles.BesideTarget(target);
        var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024);
        try { return new CsvWriter(fs, true, (options ?? new CsvWriterOptions()).Clone(), target, temp); }
        catch { fs.Dispose(); TempFiles.TryDelete(temp); throw; }
    }

    /// <summary>Writes to a stream (it need not be seekable). The stream is left open.</summary>
    public static CsvWriter Create(Stream output, CsvWriterOptions? options = null)
    {
        if (output is null) throw new ArgumentNullException(nameof(output));
        return new CsvWriter(output, false, (options ?? new CsvWriterOptions()).Clone(), null, null);
    }

    /// <summary>True once <see cref="Save"/> has succeeded.</summary>
    public bool IsSaved => _saved;

    /// <summary>Writes one record. Null and <see cref="DBNull"/> write an empty field.</summary>
    public void WriteRow(params object?[] values)
    {
        if (values is null) throw new ArgumentNullException(nameof(values));
        WriteRow((IEnumerable<object?>)values);
    }

    /// <summary>Writes one record. Null and <see cref="DBNull"/> write an empty field.</summary>
    public void WriteRow(IEnumerable<object?> values)
    {
        if (values is null) throw new ArgumentNullException(nameof(values));
        Ready();
        long rowNumber = _report.RowsWritten + 1;
        int col = 0;
        _row.Clear();
        foreach (var v in values)
        {
            col++;
            _row.Add(Field(v, rowNumber, col));
        }
        Emit();
    }

    /// <summary>Writes several records.</summary>
    public void WriteRows(IEnumerable<IEnumerable<object?>> rows)
    {
        if (rows is null) throw new ArgumentNullException(nameof(rows));
        foreach (var r in rows) WriteRow(r);
    }

    /// <summary>
    /// Writes a sheet's rows from row 1 to its last row holding a value, each from column A (empty rows and cells
    /// write empty fields; see <see cref="CsvWriterOptions.PadRowsToSheetWidth"/>). A cell holding a formula writes its
    /// saved result, never the formula; one with no saved result writes empty and is listed in
    /// <see cref="CsvWriteReport.NoValueCells"/>. Hidden rows and columns are written: they are data.
    /// </summary>
    public void WriteSheet(Sheet sheet)
    {
        if (sheet is null) throw new ArgumentNullException(nameof(sheet));
        Ready();
        var rows = new SortedDictionary<int, SortedDictionary<int, Cell>>();
        int maxCol = 0;
        foreach (var c in sheet.PopulatedCells)
        {
            if (c.Value is null && c.Formula is null) continue;
            if (!rows.TryGetValue(c.Row, out var cols)) rows[c.Row] = cols = new SortedDictionary<int, Cell>();
            cols[c.Column] = c;
            if (c.Column > maxCol) maxCol = c.Column;
        }
        int next = 1;
        foreach (var (r, cols) in rows)
        {
            for (; next < r; next++) WritePadding(maxCol);
            long rowNumber = _report.RowsWritten + 1;
            int last = _o.PadRowsToSheetWidth ? maxCol : LastColumn(cols);
            _row.Clear();
            for (int col = 1; col <= last; col++)
                _row.Add(cols.TryGetValue(col, out var cell) ? CellField(cell, rowNumber, col) : "");
            Emit();
            next = r + 1;
        }
    }

    private static int LastColumn(SortedDictionary<int, Cell> cols)
    {
        int last = 0;
        foreach (var k in cols.Keys) last = k;
        return last;
    }

    private void WritePadding(int maxCol)
    {
        _row.Clear();
        int n = _o.PadRowsToSheetWidth ? maxCol : 1;
        for (int i = 0; i < n; i++) _row.Add("");
        Emit();
    }

    /// <summary>Flushes everything and, for a file, replaces the target. Returns what was written.</summary>
    public CsvWriteReport Save()
    {
        Ready();
        FlushChars(flush: true);
        _out.Flush();
        if (_target is not null)
        {
            _out.Dispose();
            TempFiles.Commit(_temp!, _target);
        }
        _saved = true;
        return _report;
    }

    /// <summary>Without <see cref="Save"/>: a file target is left as it was and the temporary file is removed; a
    /// stream gets what was written so far, flushed.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_saved) return;
        if (_target is not null)
        {
            try { _out.Dispose(); } finally { TempFiles.TryDelete(_temp); }
        }
        else
        {
            try { FlushChars(flush: true); _out.Flush(); } catch (IOException) { }
            if (_ownsStream) _out.Dispose();
        }
    }

    private void Ready()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(CsvWriter));
        if (_saved) throw new InvalidOperationException("The writer has been saved.");
    }

    // ---- Values ----------------------------------------------------------------------------------------------------

    private string CellField(Cell cell, long row, int col)
    {
        if (cell.Formula is not null)
        {
            var cached = cell.CachedValue;
            if (cached is null)
            {
                _report.NoValueCount++;
                if (_report.NoValue.Count < CsvWriteReport.MaxListed) _report.NoValue.Add(new CsvCellRef(row, col, cell.Formula));
                return "";
            }
            if (_o.Values == CsvValueMode.Displayed) return Text(cell.GetDisplayText(DisplayOptions()), cached is string, row, col);
            return Field(cached, row, col);
        }
        if (_o.Values == CsvValueMode.Displayed) return Text(cell.GetDisplayText(DisplayOptions()), cell.Value is string, row, col);
        return Field(cell.Value, row, col);
    }

    private NumberFormatOptions DisplayOptions()
        => new() { Culture = _o.Culture as CultureInfo ?? CultureInfo.CurrentCulture };

    private string Field(object? value, long row, int col)
    {
        switch (value)
        {
            case null: return "";
            case DBNull: return "";
            case string s: return Text(s, true, row, col);
            case char ch: return Text(ch.ToString(), true, row, col);
            case RichText rt: return Text(string.Concat(System.Linq.Enumerable.Select(rt.Runs, x => x.Text)), true, row, col);
        }
        string text = _o.Values == CsvValueMode.Displayed ? Displayed(value) : Raw(value);
        return Text(text, false, row, col);
    }

    private string Raw(object value) => value switch
    {
        bool b => b ? "TRUE" : "FALSE",
        DateTime dt => dt.Date == TimeOnlyDate
            ? dt.ToString(_o.TimeFormat, CultureInfo.InvariantCulture)
            : dt.TimeOfDay == TimeSpan.Zero
                ? dt.ToString(_o.DateFormat, CultureInfo.InvariantCulture)
                : dt.ToString(_o.DateTimeFormat, CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString(_o.DateTimeOffsetFormat, CultureInfo.InvariantCulture),
        DateOnly d => d.ToString(_o.DateFormat, CultureInfo.InvariantCulture),
        TimeOnly t => t.ToString(_o.TimeFormat, CultureInfo.InvariantCulture),
        TimeSpan ts => ts.ToString("c", CultureInfo.InvariantCulture),
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        float f => f.ToString("R", CultureInfo.InvariantCulture),
        IFormattable fm => fm.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    private string Displayed(object value)
    {
        var culture = _o.Culture ?? CultureInfo.CurrentCulture;
        return value switch
        {
            bool b => b ? "TRUE" : "FALSE",
            IFormattable fm => fm.ToString(null, culture),
            _ => value.ToString() ?? "",
        };
    }

    /// <summary>Applies the formula-like rule (text only) and checks the encoding can hold every character.</summary>
    private string Text(string text, bool isText, long row, int col)
    {
        if (isText && text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            _report.FormulaLikeCount++;
            if (_report.FormulaLike.Count < CsvWriteReport.MaxListed) _report.FormulaLike.Add(new CsvCellRef(row, col, text));
            if (_o.FormulaLikeText == FormulaLikeText.PrefixApostrophe) text = "'" + text;
        }
        if (HasNonAscii(text))
        {
            try { _strict.GetByteCount(text); }
            catch (EncoderFallbackException ex)
            {
                throw new ArgumentException(
                    $"Row {row}, column {col}: the text holds a character {_o.Encoding.WebName} can't write (U+{(int)ex.CharUnknown:X4}" +
                    (ex.CharUnknownHigh != 0 ? $" U+{(int)ex.CharUnknownHigh:X4} U+{(int)ex.CharUnknownLow:X4}" : "") +
                    "). Use UTF-8, or remove the character yourself: the writer never replaces it.", ex);
            }
        }
        return text;
    }

    /// <summary>The encoding's own mark, or the standard one for its code page when the object carries none.</summary>
    private static byte[] ByteOrderMark(Encoding e)
    {
        var pre = e.GetPreamble();
        if (pre.Length > 0) return pre;
        return e.CodePage switch
        {
            65001 => new byte[] { 0xEF, 0xBB, 0xBF },
            1200 => new byte[] { 0xFF, 0xFE },
            1201 => new byte[] { 0xFE, 0xFF },
            12000 => new byte[] { 0xFF, 0xFE, 0, 0 },
            12001 => new byte[] { 0, 0, 0xFE, 0xFF },
            _ => Array.Empty<byte>(),
        };
    }

    private static bool HasNonAscii(string s)
    {
        foreach (var c in s) if (c >= 0x80) return true;
        return false;
    }

    // ---- Output ----------------------------------------------------------------------------------------------------

    private void Emit()
    {
        for (int i = 0; i < _row.Count; i++)
        {
            if (i > 0) Put(_o.Delimiter);
            var f = _row[i];
            if (_o.QuoteAll || NeedsQuotes(f))
            {
                Put(_o.Quote);
                foreach (var c in f) { if (c == _o.Quote) Put(_o.Quote); Put(c); }
                Put(_o.Quote);
            }
            else foreach (var c in f) Put(c);
        }
        foreach (var c in _o.NewLine) Put(c);
        _report.RowsWritten++;
    }

    private bool NeedsQuotes(string f)
    {
        if (f.Length == 0) return false;
        if (f[0] == ' ' || f[^1] == ' ') return true;
        foreach (var c in f) if (c == _o.Delimiter || c == _o.Quote || c == '\r' || c == '\n') return true;
        return false;
    }

    private void Put(char c)
    {
        if (_charCount == _chars.Length) FlushChars(flush: false);
        _chars[_charCount++] = c;
    }

    private void FlushChars(bool flush)
    {
        // Keep a high surrogate at the end of the buffer for the next call, so a pair is never split.
        int n = _charCount;
        if (!flush && n > 0 && char.IsHighSurrogate(_chars[n - 1])) n--;
        int bytes = _encoder.GetBytes(_chars, 0, n, _bytes, 0, flush);
        _out.Write(_bytes, 0, bytes);
        int rest = _charCount - n;
        if (rest > 0) _chars[0] = _chars[n];
        _charCount = rest;
    }
}

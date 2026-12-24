using System;
using System.Collections.Generic;
using System.Threading;

namespace Chuvadi.Pim.Internal;

/// <summary>A logical content line: physical lines joined by unfolding, quoted-printable soft breaks and 2.1 base64 runs.</summary>
internal readonly struct LogicalLine
{
    public LogicalLine(byte[] bytes, int lineNumber, List<FoldPoint>? folds = null)
    {
        Bytes = bytes;
        LineNumber = lineNumber;
        Folds = folds;
    }

    public byte[] Bytes { get; }

    /// <summary>One-based number of the first physical line.</summary>
    public int LineNumber { get; }

    /// <summary>
    /// The folds removed inside the value (not in base64 data), in order, or null when there were none. vCard 2.1 folds
    /// by RFC 822, which keeps the whitespace; the vCard reader puts it back for 2.1 cards (D-507, PV-02).
    /// </summary>
    public List<FoldPoint>? Folds { get; }
}

/// <summary>
/// A fold removed from a value: the whitespace byte that began the continuation line, where it was in
/// <see cref="LogicalLine.Bytes"/>, and whether it came right after a quoted-printable "=" (a soft break followed by a
/// folded line: RFC 2045 and RFC 822 keep the whitespace as text, RFC 2425 unfolding joins "=" to what follows).
/// </summary>
internal readonly record struct FoldPoint(int Offset, byte Whitespace, int LineNumber, bool AfterQuotedPrintableEquals);

/// <summary>
/// Turns bytes (in an ASCII-compatible encoding: UTF-8, Windows-1252, Shift_JIS …) into logical lines. Rules:
/// <list type="bullet">
/// <item>Physical lines end at CRLF, LF or CR.</item>
/// <item>Folding (RFC 6350 §3.2, RFC 5545 §3.1): a line that starts with one space or tab continues the previous
/// one, without that one character. Folds inside a value are recorded (<see cref="LogicalLine.Folds"/>): vCard 2.1
/// folds by RFC 822, which keeps the character, and the vCard reader puts it back for 2.1 cards.</item>
/// <item>Quoted-printable (vCard 2.1, RFC 2045): a value with ENCODING=QUOTED-PRINTABLE that ends in "=" continues on
/// the next physical line; the line break is kept, so the decoder sees a standard soft break.</item>
/// <item>vCard 2.1 base64: a base64 value continues over following lines made only of base64 characters, up to a
/// blank line (which is consumed) or any other line.</item>
/// </list>
/// No recursion; time linear in the input; one logical line is held at a time.
/// </summary>
internal sealed class LineReader
{
    private readonly byte[] _data;
    private readonly long? _maxLineBytes;
    private readonly CancellationToken _ct;
    private int _pos;
    private int _lineNo;
    private readonly ByteBuffer _buffer = new();

    // One physical line of lookahead.
    private bool _hasPeek;
    private int _peekStart, _peekLength, _peekTermStart, _peekTermLength, _peekLineNo;

    public LineReader(byte[] data, long? maxLineBytes, CancellationToken ct)
    {
        _data = data;
        _maxLineBytes = maxLineBytes;
        _ct = ct;
    }

    private bool NextPhysical(out int start, out int length, out int termStart, out int termLength, out int lineNo)
    {
        if (_hasPeek)
        {
            _hasPeek = false;
            start = _peekStart; length = _peekLength; termStart = _peekTermStart; termLength = _peekTermLength; lineNo = _peekLineNo;
            return true;
        }
        if (_pos >= _data.Length)
        {
            start = length = termStart = termLength = lineNo = 0;
            return false;
        }
        start = _pos;
        int i = _data.AsSpan(_pos).IndexOfAny((byte)'\r', (byte)'\n');
        if (i < 0)
        {
            length = _data.Length - _pos;
            termStart = _data.Length;
            termLength = 0;
            _pos = _data.Length;
        }
        else
        {
            length = i;
            termStart = _pos + i;
            termLength = _data[termStart] == '\r' && termStart + 1 < _data.Length && _data[termStart + 1] == '\n' ? 2 : 1;
            _pos = termStart + termLength;
        }
        lineNo = ++_lineNo;
        if ((lineNo & 0x3FF) == 0) _ct.ThrowIfCancellationRequested();
        return true;
    }

    private void Unread(int start, int length, int termStart, int termLength, int lineNo)
    {
        _hasPeek = true;
        _peekStart = start; _peekLength = length; _peekTermStart = termStart; _peekTermLength = termLength; _peekLineNo = lineNo;
    }

    public bool Read(out LogicalLine line)
    {
        if (!NextPhysical(out int s, out int len, out _, out int tl, out int first))
        {
            line = default;
            return false;
        }
        _buffer.Clear();
        Append(s, len, first);
        _ = tl;
        HeaderInfo header = default;
        bool headerKnown = false;
        List<FoldPoint>? folds = null;

        while (NextPhysical(out int ns, out int nlen, out int nts, out int ntl, out int nno))
        {
            if (!headerKnown) headerKnown = ContentLineParser.ScanHeader(_buffer.Span, out header);

            if (nlen > 0 && (_data[ns] == ' ' || _data[ns] == '\t'))
            {
                if (headerKnown && _buffer.Length >= header.ValueStart && header.Transfer != TransferEncoding.Base64)
                {
                    bool afterQp = header.Transfer == TransferEncoding.QuotedPrintable
                        && _buffer.Length > header.ValueStart && _buffer.Span[^1] == '=';
                    (folds ??= new List<FoldPoint>()).Add(new FoldPoint(_buffer.Length, _data[ns], nno, afterQp));
                }
                Append(ns + 1, nlen - 1, first);
                continue;
            }
            if (headerKnown && header.Transfer == TransferEncoding.QuotedPrintable
                && _buffer.Length > header.ValueStart && _buffer.Span[^1] == '=')
            {
                // Keep the soft break as CRLF so the decoder removes "=" plus the break.
                _buffer.Append("\r\n"u8);
                Append(ns, nlen, first);
                continue;
            }
            if (headerKnown && header.Transfer == TransferEncoding.Base64 && nlen > 0 && IsBase64Line(ns, nlen))
            {
                Append(ns, nlen, first);
                continue;
            }
            if (headerKnown && header.Transfer == TransferEncoding.Base64 && nlen == 0)
                break; // the blank line that ends a 2.1 base64 value is consumed

            Unread(ns, nlen, nts, ntl, nno);
            break;
        }
        line = new LogicalLine(_buffer.ToArray(), first, folds);
        return true;
    }

    private bool IsBase64Line(int start, int length)
    {
        foreach (byte b in _data.AsSpan(start, length))
            if (!(b is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9'
                or (byte)'+' or (byte)'/' or (byte)'=' or (byte)' ' or (byte)'\t'))
                return false;
        return true;
    }

    private void Append(int start, int length, int lineNo)
    {
        if (_maxLineBytes is long max && _buffer.Length + (long)length > max)
            throw new PimLimitExceededException("MaxUnfoldedLineBytes", max, _buffer.Length + (long)length, lineNo);
        _buffer.Append(_data.AsSpan(start, length));
    }
}

/// <summary>
/// RFC 822 unfolding for vCard 2.1 and vCalendar 1.0 (D-511, D-514, D-516): puts back the whitespace the line reader
/// removed from a value, and a quoted-printable soft break as the CRLF it is, so the decoder keeps the space.
/// </summary>
internal static class Rfc822Fold
{
    /// <summary>The line with each recorded fold's whitespace put back (CRLF + whitespace after a quoted-printable "=").</summary>
    internal static byte[] Restore(byte[] line, List<FoldPoint> folds)
    {
        int extra = 0;
        foreach (FoldPoint f in folds) extra += f.AfterQuotedPrintableEquals ? 3 : 1;
        var bytes = new byte[(long)line.Length + extra];
        int from = 0, to = 0;
        foreach (FoldPoint f in folds)
        {
            int n = f.Offset - from;
            Array.Copy(line, from, bytes, to, n);
            to += n;
            from = f.Offset;
            if (f.AfterQuotedPrintableEquals) { bytes[to++] = (byte)'\r'; bytes[to++] = (byte)'\n'; }
            bytes[to++] = f.Whitespace;
        }
        Array.Copy(line, from, bytes, to, line.Length - from);
        return bytes;
    }

    /// <summary>The restored size, for the MaxUnfoldedLineBytes check.</summary>
    internal static long RestoredLength(byte[] line, List<FoldPoint> folds)
    {
        long n = line.Length;
        foreach (FoldPoint f in folds) n += f.AfterQuotedPrintableEquals ? 3 : 1;
        return n;
    }

    /// <summary>
    /// The first fold whose kept whitespace looks added by the producer (next to other whitespace, or at the very start
    /// of the value), or null.
    /// </summary>
    internal static FoldPoint? Unusual(byte[] line, int valueStart, List<FoldPoint> folds)
    {
        foreach (FoldPoint f in folds)
        {
            if (f.AfterQuotedPrintableEquals) continue;
            bool atStart = f.Offset <= valueStart;
            bool besideSpace = (f.Offset > 0 && line[f.Offset - 1] is (byte)' ' or (byte)'\t')
                || (f.Offset < line.Length && line[f.Offset] is (byte)' ' or (byte)'\t');
            if (atStart || besideSpace) return f;
        }
        return null;
    }

    internal static string UnusualMessage(byte[] line, int valueStart, FoldPoint f, string spec)
        => $"{spec} folds by RFC 822, so the {(f.Whitespace == '\t' ? "tab" : "space")} that begins this line is kept in the value; here it {(f.Offset <= valueStart ? "starts the value" : "stands next to other whitespace")}, which a producer that added its own fold space would also give.";
}

/// <summary>A growable byte buffer (no LINQ, no per-byte calls).</summary>
internal sealed class ByteBuffer
{
    private byte[] _array = new byte[256];
    public int Length { get; private set; }
    public ReadOnlySpan<byte> Span => _array.AsSpan(0, Length);
    public void Clear() => Length = 0;

    public void Append(ReadOnlySpan<byte> bytes)
    {
        if (Length + bytes.Length > _array.Length)
        {
            long want = Math.Max((long)_array.Length * 2, (long)Length + bytes.Length);
            Array.Resize(ref _array, (int)Math.Min(want, Array.MaxLength));
        }
        bytes.CopyTo(_array.AsSpan(Length));
        Length += bytes.Length;
    }

    public byte[] ToArray() => _array.AsSpan(0, Length).ToArray();
}

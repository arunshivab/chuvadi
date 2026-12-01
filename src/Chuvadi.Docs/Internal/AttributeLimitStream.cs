using System;
using System.IO;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Internal;

/// <summary>
/// A read-only stream over a part's raw XML bytes that counts the attributes of each start tag as the bytes go by
/// and throws <see cref="DocxSecurityLimitException"/> with <see cref="DocxLimit.AttributesPerElement"/> as soon as one
/// tag passes <see cref="DocxReaderOptions.MaxAttributesPerElement"/> (D-S4, 2.5.0).
///
/// <para>The check has to come before the <see cref="System.Xml.XmlReader"/>: the BCL reader parses every attribute of
/// a start tag before <c>Read</c> returns, so a single element with millions of attributes takes about a gigabyte
/// (measured: 3,000,000 attributes on one w:p, a 9.5 MB file, peaked at 1,029 MB) before any check after the reader
/// could run. Counting here, the reader never sees more than one buffer of the offending tag.</para>
///
/// <para>How it counts: an attribute is the <c>=</c> between its name and its value, so every <c>=</c> outside quotes
/// inside a start tag is one attribute (namespace declarations included, as the XML reader counts them). Comments,
/// CDATA sections, processing instructions (the XML declaration among them), declarations and end tags are skipped,
/// and quoted values are skipped whatever they hold. The scan works on code units: one byte for UTF-8 and the
/// single-byte and East Asian multi-byte encodings (in which the bytes of <c>&lt; &gt; = " '</c> never occur inside
/// another character), two bytes for UTF-16 and four for UTF-32, detected from the first bytes as the XML
/// specification's appendix F describes. Malformed XML is left to the XML reader, which refuses it.</para>
/// </summary>
internal sealed class AttributeLimitStream : Stream
{
    private enum State : byte { Text, AfterLt, Bang, BangDash, Comment, CData, Decl, Pi, EndTag, Tag, DoubleQuoted, SingleQuoted }

    private readonly Stream _inner;
    private readonly int _max;
    private readonly string _partName;

    private State _state = State.Text;
    private int _count;
    private char _prev1, _prev2;     // the two code units before the current one, for "-->", "]]>" and "?>"

    // Code-unit framing, decided from the first bytes.
    private int _unit;               // 0 = not decided yet; else 1, 2 or 4
    private bool _bigEndian;
    private readonly byte[] _pending = new byte[4];
    private int _pendingCount;
    private readonly byte[] _head = new byte[4];
    private int _headCount;

    private AttributeLimitStream(Stream inner, int max, string partName)
    {
        _inner = inner;
        _max = max;
        _partName = partName;
    }

    /// <summary>Wraps <paramref name="input"/>, or returns it unchanged when <paramref name="max"/> is null. The inner stream is not closed.</summary>
    public static Stream Wrap(Stream input, int? max, string partName)
        => max is int m ? new AttributeLimitStream(input, m, partName) : input;

    /// <summary>Scans a whole part held in memory (one that is kept verbatim and parsed later, the theme for one).</summary>
    public static void Check(byte[] xml, int? max, string partName)
    {
        if (max is not int m || xml.Length == 0) return;
        new AttributeLimitStream(Stream.Null, m, partName).Scan(xml, 0, xml.Length);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int n = _inner.Read(buffer, offset, count);
        if (n > 0) Scan(buffer, offset, n);
        return n;
    }

    public override int Read(Span<byte> buffer)
    {
        int n = _inner.Read(buffer);
        if (n > 0)
        {
            // The span overload is what XmlReader uses on .NET; copy through a small window to share Scan.
            Span<byte> read = buffer[..n];
            byte[] window = System.Buffers.ArrayPool<byte>.Shared.Rent(Math.Min(n, 8192));
            try
            {
                for (int at = 0; at < n; at += window.Length)
                {
                    int len = Math.Min(window.Length, n - at);
                    read.Slice(at, len).CopyTo(window);
                    Scan(window, 0, len);
                }
            }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(window); }
        }
        return n;
    }

    private void Scan(byte[] b, int offset, int count)
    {
        int i = offset, end = offset + count;
        if (_unit == 0)
        {
            // The framing is decided from the first four bytes; a part shorter than that holds no attribute.
            while (_headCount < 4 && i < end) _head[_headCount++] = b[i++];
            if (_headCount < 4) return;
            DecideUnit();
            for (int h = 0; h < 4; h++) Feed(_head[h]);
        }
        for (; i < end; i++) Feed(b[i]);
    }

    private void DecideUnit()
    {
        byte b0 = _head[0], b1 = _head[1], b2 = _head[2], b3 = _head[3];
        if (b0 == 0 && b1 == 0 && (b2 == 0xFE && b3 == 0xFF || b2 == 0 && b3 == 0x3C)) { _unit = 4; _bigEndian = true; }
        else if (b2 == 0 && b3 == 0 && (b0 == 0xFF && b1 == 0xFE || b0 == 0x3C && b1 == 0)) { _unit = 4; _bigEndian = false; }
        else if (b0 == 0xFE && b1 == 0xFF || b0 == 0 && b1 == 0x3C) { _unit = 2; _bigEndian = true; }
        else if (b0 == 0xFF && b1 == 0xFE || b0 == 0x3C && b1 == 0) { _unit = 2; _bigEndian = false; }
        else _unit = 1;
    }

    private void Feed(byte value)
    {
        if (_unit == 1) { Step((char)value); return; }
        _pending[_pendingCount++] = value;
        if (_pendingCount < _unit) return;
        _pendingCount = 0;
        uint u = 0;
        if (_bigEndian) for (int k = 0; k < _unit; k++) u = (u << 8) | _pending[k];
        else for (int k = _unit - 1; k >= 0; k--) u = (u << 8) | _pending[k];
        // Only the ASCII delimiters matter; anything else is an ordinary character.
        Step(u < 0x80 ? (char)u : 'x');
    }

    private void Step(char c)
    {
        switch (_state)
        {
            case State.Text:
                if (c == '<') _state = State.AfterLt;
                break;
            case State.AfterLt:
                if (c == '!') _state = State.Bang;
                else if (c == '?') _state = State.Pi;
                else if (c == '/') _state = State.EndTag;
                else { _state = State.Tag; _count = 0; Tag(c); }
                break;
            case State.Bang:
                _state = c == '-' ? State.BangDash : c == '[' ? State.CData : c == '>' ? State.Text : State.Decl;
                break;
            case State.BangDash:
                _state = c == '-' ? State.Comment : c == '>' ? State.Text : State.Decl;
                // "<!--" itself must not count as the start of "-->".
                if (_state == State.Comment) { _prev1 = _prev2 = '\0'; return; }
                break;
            case State.Comment:
                if (c == '>' && _prev1 == '-' && _prev2 == '-') _state = State.Text;
                break;
            case State.CData:
                if (c == '>' && _prev1 == ']' && _prev2 == ']') _state = State.Text;
                break;
            case State.Pi:
                if (c == '>' && _prev1 == '?') _state = State.Text;
                break;
            case State.Decl:
            case State.EndTag:
                if (c == '>') _state = State.Text;
                break;
            case State.Tag:
                Tag(c);
                break;
            case State.DoubleQuoted:
                if (c == '"') _state = State.Tag;
                break;
            case State.SingleQuoted:
                if (c == '\'') _state = State.Tag;
                break;
        }
        _prev2 = _prev1;
        _prev1 = c;
    }

    private void Tag(char c)
    {
        if (c == '>') { _state = State.Text; return; }
        if (c == '"') { _state = State.DoubleQuoted; return; }
        if (c == '\'') { _state = State.SingleQuoted; return; }
        if (c == '=' && ++_count > _max)
            throw new DocxSecurityLimitException(DocxLimit.AttributesPerElement, _count, _max, _partName);
    }

    // ---- Read-only, forward-only stream plumbing ------------------------------------------------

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

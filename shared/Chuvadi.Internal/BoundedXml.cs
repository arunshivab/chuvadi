using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml;

namespace Chuvadi.Internal;

/// <summary>
/// An <see cref="XmlReader"/> for one part of an untrusted package: DTDs prohibited, no resolver, no entity expansion,
/// only UTF-8 and UTF-16 accepted (the encodings OPC Part 2 §8.1.4 and ODF 1.3 Part 2 allow), element nesting capped by
/// <see cref="PackageReadLimits.MaxXmlDepth"/>, every element counted against the shared
/// <see cref="PackageReadLimits.Elements"/> budget, every attribute against the shared
/// <see cref="PackageReadLimits.Attributes"/> budget, the attributes of one start tag capped by
/// <see cref="PackageReadLimits.MaxXmlAttributesPerElement"/> on the raw text before the runtime reader holds the tag,
/// and cancellation observed on every node. Comments and processing
/// instructions are skipped; whitespace is kept, so text made only of spaces is read exactly.
/// Breaches throw <see cref="PackageReadLimitException"/>; a refused encoding throws <see cref="InvalidDataException"/>;
/// malformed XML surfaces as <see cref="XmlException"/> from <see cref="XmlReader.Read"/>.
/// </summary>
internal static class BoundedXml
{
    /// <summary>The settings every bounded reader uses.</summary>
    private static XmlReaderSettings Settings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreWhitespace = false,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        CloseInput = true,
        MaxCharactersFromEntities = 0,
    };

    /// <summary>
    /// A bounded reader over <paramref name="input"/> (already capped in size by the caller, for instance a
    /// <see cref="BoundedZip"/> entry stream). The reader owns and closes the stream.
    /// </summary>
    public static XmlReader Create(Stream input, string partName, int? maxDepth, XmlElementBudget? elements, CancellationToken ct)
        => Create(input, partName, maxDepth, elements, attributes: null, maxAttributesPerElement: null, ct);

    /// <summary>
    /// As <see cref="Create(Stream, string, int?, XmlElementBudget?, CancellationToken)"/>, with the attribute limits:
    /// <paramref name="attributes"/> (the load's total; null: not counted) and <paramref name="maxAttributesPerElement"/>
    /// (one start tag, counted on the raw text; null: not counted).
    /// </summary>
    public static XmlReader Create(Stream input, string partName, int? maxDepth, XmlElementBudget? elements,
        XmlAttributeBudget? attributes, int? maxAttributesPerElement, CancellationToken ct)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (maxAttributesPerElement is < 0) throw new ArgumentOutOfRangeException(nameof(maxAttributesPerElement));
        var buffered = new PeekStream(input);
        TextUnits units = CheckEncoding(buffered, partName);
        Stream source = maxAttributesPerElement is int perTag ? new StartTagScanStream(buffered, units, perTag, partName) : buffered;
        XmlReader inner = XmlReader.Create(source, Settings());
        return new GuardedReader(inner, partName, maxDepth, elements, attributes, ct);
    }

    /// <summary>The longest XML declaration accepted (a real one is under 100 bytes).</summary>
    private const int MaxDeclarationBytes = 1024;

    /// <summary>How the part's text is laid out in bytes, for <see cref="StartTagScanStream"/>.</summary>
    private enum TextUnits { Utf8, Utf16LittleEndian, Utf16BigEndian }

    /// <summary>
    /// Refuses an XML declaration that names an encoding other than UTF-8 or UTF-16. A byte order mark wins over the
    /// declaration, as in XML 1.0 Appendix F; the runtime reader does the same and then decodes.
    /// </summary>
    private static TextUnits CheckEncoding(PeekStream s, string partName)
    {
        ReadOnlySpan<byte> head = s.Peek(MaxDeclarationBytes);
        // UTF-32, with or without a byte order mark, before the UTF-16 checks: FF FE 00 00 also starts like a UTF-16LE BOM.
        if (head.Length >= 4 && ((head[0] == 0 && head[1] == 0 && head[2] == 0xFE && head[3] == 0xFF)
                || (head[0] == 0xFF && head[1] == 0xFE && head[2] == 0 && head[3] == 0)
                || (head[0] == 0 && head[1] == 0 && head[2] == 0 && head[3] == 0x3C)
                || (head[0] == 0x3C && head[1] == 0 && head[2] == 0 && head[3] == 0)))
            throw new InvalidDataException("XML part '" + partName + "' is in UTF-32; package parts allow only UTF-8 and UTF-16.");
        if (head.Length >= 2 && head[0] == 0xFE && head[1] == 0xFF) return TextUnits.Utf16BigEndian;                     // UTF-16BE BOM
        if (head.Length >= 2 && head[0] == 0xFF && head[1] == 0xFE) return TextUnits.Utf16LittleEndian;                  // UTF-16LE BOM
        if (head.Length >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF) return TextUnits.Utf8;           // UTF-8 BOM
        if (head.Length >= 4 && head[0] == 0 && head[1] == 0x3C && head[2] == 0 && head[3] == 0x3F) return TextUnits.Utf16BigEndian;    // no BOM
        if (head.Length >= 4 && head[0] == 0x3C && head[1] == 0 && head[2] == 0x3F && head[3] == 0) return TextUnits.Utf16LittleEndian; // no BOM
        string ascii = Encoding.Latin1.GetString(head);   // one char per byte, so a high byte never reads as "?"
        if (!ascii.StartsWith("<?xml", StringComparison.Ordinal)) return TextUnits.Utf8;   // no declaration: UTF-8
        int end = ascii.IndexOf("?>", StringComparison.Ordinal);
        // The whole declaration must be seen, or an encoding padded past the peek would not be checked.
        if (end < 0)
            throw new InvalidDataException("XML part '" + partName + "' has an XML declaration that does not end within "
                + MaxDeclarationBytes.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bytes.");
        string decl = ascii[..end];
        int at = decl.IndexOf("encoding", StringComparison.Ordinal);
        if (at < 0) return TextUnits.Utf8;
        int q = decl.IndexOfAny(new[] { '"', '\'' }, at);
        if (q < 0) return TextUnits.Utf8;
        int q2 = decl.IndexOf(decl[q], q + 1);
        if (q2 < 0) return TextUnits.Utf8;
        string enc = decl.Substring(q + 1, q2 - q - 1).Trim();
        // A one-byte layout that declares UTF-16 is refused by the runtime reader (it cannot switch without a BOM),
        // so the scan's UTF-8 reading of these bytes is the only one that is ever parsed.
        if (enc.Equals("UTF-8", StringComparison.OrdinalIgnoreCase) || enc.Equals("UTF8", StringComparison.OrdinalIgnoreCase)
            || enc.Equals("UTF-16", StringComparison.OrdinalIgnoreCase)) return TextUnits.Utf8;
        throw new InvalidDataException("XML part '" + partName + "' declares the encoding '" + enc
            + "'; package parts allow only UTF-8 and UTF-16.");
    }

    /// <summary>
    /// Counts the attributes of each start tag on the part's raw text as the runtime reader pulls it, and throws
    /// <see cref="PackageReadLimitException"/> (<see cref="PackageReadLimit.XmlAttributesPerElement"/>) as soon as one tag
    /// passes the cap: the reader then never holds more than the cap's worth of attributes. An attribute is an '=' outside
    /// quotes inside a start tag. Comments, CDATA sections, processing instructions, declarations and end tags are skipped,
    /// so an '=' there is not counted. Text is read in UTF-8 bytes or UTF-16 code units: every character the count looks
    /// at is ASCII, and in UTF-8 no byte of a multi-byte character is below 0x80. Malformed markup can only make the count
    /// higher than the reader's, and the reader refuses such markup anyway.
    /// </summary>
    private sealed class StartTagScanStream : Stream
    {
        private enum State { Text, TagOpen, StartTag, Quoted, EndTag, BangOpen, BangDash, Comment, CData, Declaration, Pi }

        private readonly Stream _inner;
        private readonly TextUnits _units;
        private readonly int _max;
        private readonly string _part;
        private State _state = State.Text;
        private char _quote;
        private int _count;
        private int _run;            // Comment: '-' seen in a row; CData: ']' seen in a row; Pi: 1 after '?'
        private int _pendingByte = -1;   // UTF-16: the first byte of a code unit split across two reads

        public StartTagScanStream(Stream inner, TextUnits units, int max, string part)
        {
            _inner = inner;
            _units = units;
            _max = max;
            _part = part;
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int n = _inner.Read(buffer);
            ReadOnlySpan<byte> data = buffer[..n];
            if (_units == TextUnits.Utf8)
            {
                // Text and quoted values are most of a part: skip them with a vectorised search, then step byte by byte.
                int at = 0;
                while (at < data.Length)
                {
                    if (_state == State.Text || _state == State.Quoted)
                    {
                        int hit = data[at..].IndexOf(_state == State.Text ? (byte)'<' : (byte)_quote);
                        if (hit < 0) break;
                        at += hit;
                    }
                    Step((char)data[at]);
                    at++;
                }
                return n;
            }
            int i = 0;
            if (_pendingByte >= 0 && n > 0)
            {
                Step(Unit((byte)_pendingByte, data[0]));
                _pendingByte = -1;
                i = 1;
            }
            for (; i + 1 < n; i += 2) Step(Unit(data[i], data[i + 1]));
            if (i < n) _pendingByte = data[i];
            return n;
        }

        private char Unit(byte first, byte second)
            => _units == TextUnits.Utf16LittleEndian ? (char)(first | (second << 8)) : (char)((first << 8) | second);

        private void Step(char c)
        {
            switch (_state)
            {
                case State.Text:
                    if (c == '<') _state = State.TagOpen;
                    break;
                case State.TagOpen:
                    if (c == '/') _state = State.EndTag;
                    else if (c == '!') _state = State.BangOpen;
                    else if (c == '?') { _state = State.Pi; _run = 0; }
                    else { _state = State.StartTag; _count = 0; }
                    break;
                case State.StartTag:
                    if (c == '"' || c == '\'') { _quote = c; _state = State.Quoted; }
                    else if (c == '>') _state = State.Text;
                    else if (c == '=' && ++_count > _max)
                        throw new PackageReadLimitException(PackageReadLimit.XmlAttributesPerElement, _count, _max, _part);
                    break;
                case State.Quoted:
                    if (c == _quote) _state = State.StartTag;
                    break;
                case State.EndTag:
                    if (c == '>') _state = State.Text;
                    break;
                case State.BangOpen:
                    if (c == '-') _state = State.BangDash;
                    else if (c == '[') { _state = State.CData; _run = 0; }
                    else _state = c == '>' ? State.Text : State.Declaration;
                    break;
                case State.BangDash:
                    if (c == '-') { _state = State.Comment; _run = 0; }
                    else _state = c == '>' ? State.Text : State.Declaration;
                    break;
                case State.Comment:
                    if (c == '-') _run++;
                    else { if (c == '>' && _run >= 2) _state = State.Text; _run = 0; }
                    break;
                case State.CData:
                    if (c == ']') _run++;
                    else { if (c == '>' && _run >= 2) _state = State.Text; _run = 0; }
                    break;
                case State.Declaration:
                    if (c == '>') _state = State.Text;
                    break;
                case State.Pi:
                    if (c == '>' && _run == 1) _state = State.Text;
                    _run = c == '?' ? 1 : 0;
                    break;
            }
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) _inner.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>The <see cref="XmlReader"/> decorator that applies the depth, element, attribute and cancellation checks.</summary>
    private sealed class GuardedReader : XmlReader, IXmlLineInfo
    {
        private readonly XmlReader _inner;
        private readonly string _part;
        private readonly int? _maxDepth;
        private readonly XmlElementBudget? _elements;
        private readonly XmlAttributeBudget? _attributes;
        private readonly CancellationToken _ct;

        public GuardedReader(XmlReader inner, string part, int? maxDepth, XmlElementBudget? elements,
            XmlAttributeBudget? attributes, CancellationToken ct)
        {
            _inner = inner;
            _part = part;
            _maxDepth = maxDepth;
            _elements = elements;
            _attributes = attributes;
            _ct = ct;
        }

        public override bool Read()
        {
            _ct.ThrowIfCancellationRequested();
            bool ok = _inner.Read();
            if (!ok) return false;
            if (_maxDepth is int max && _inner.Depth > max)
                throw new PackageReadLimitException(PackageReadLimit.XmlDepth, _inner.Depth, max, _part);
            if (_inner.NodeType == XmlNodeType.Element && _elements is not null && !_elements.TryAdd())
                throw new PackageReadLimitException(PackageReadLimit.XmlElements, _elements.Count, _elements.Max ?? 0, _part);
            if (_inner.NodeType == XmlNodeType.Element && _attributes is not null && _inner.AttributeCount > 0
                && !_attributes.TryAdd(_inner.AttributeCount))
                throw new PackageReadLimitException(PackageReadLimit.XmlAttributes, _attributes.Count, _attributes.Max ?? 0, _part);
            return true;
        }

        public override int AttributeCount => _inner.AttributeCount;
        public override string BaseURI => _inner.BaseURI;
        public override int Depth => _inner.Depth;
        public override bool EOF => _inner.EOF;
        public override bool IsEmptyElement => _inner.IsEmptyElement;
        public override string LocalName => _inner.LocalName;
        public override string Name => _inner.Name;
        public override string NamespaceURI => _inner.NamespaceURI;
        public override XmlNameTable NameTable => _inner.NameTable;
        public override XmlNodeType NodeType => _inner.NodeType;
        public override string Prefix => _inner.Prefix;
        public override ReadState ReadState => _inner.ReadState;
        public override string Value => _inner.Value;
        public override bool HasValue => _inner.HasValue;
        public override bool IsDefault => _inner.IsDefault;
        public override string XmlLang => _inner.XmlLang;
        public override XmlSpace XmlSpace => _inner.XmlSpace;
        public override string GetAttribute(int i) => _inner.GetAttribute(i);
        public override string? GetAttribute(string name) => _inner.GetAttribute(name);
        public override string? GetAttribute(string name, string? namespaceURI) => _inner.GetAttribute(name, namespaceURI);
        public override string? LookupNamespace(string prefix) => _inner.LookupNamespace(prefix);
        public override bool MoveToAttribute(string name) => _inner.MoveToAttribute(name);
        public override bool MoveToAttribute(string name, string? ns) => _inner.MoveToAttribute(name, ns);
        public override void MoveToAttribute(int i) => _inner.MoveToAttribute(i);
        public override bool MoveToElement() => _inner.MoveToElement();
        public override bool MoveToFirstAttribute() => _inner.MoveToFirstAttribute();
        public override bool MoveToNextAttribute() => _inner.MoveToNextAttribute();
        public override bool ReadAttributeValue() => _inner.ReadAttributeValue();
        public override void ResolveEntity() => _inner.ResolveEntity();
        bool IXmlLineInfo.HasLineInfo() => _inner is IXmlLineInfo li && li.HasLineInfo();
        int IXmlLineInfo.LineNumber => _inner is IXmlLineInfo li ? li.LineNumber : 0;
        int IXmlLineInfo.LinePosition => _inner is IXmlLineInfo li ? li.LinePosition : 0;

        protected override void Dispose(bool disposing)
        {
            if (disposing) _inner.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>A forward-only stream that can show its first bytes before they are read.</summary>
    private sealed class PeekStream : Stream
    {
        private readonly Stream _inner;
        private byte[] _head = Array.Empty<byte>();
        private int _headPos;
        private bool _peeked;

        public PeekStream(Stream inner) => _inner = inner;

        public ReadOnlySpan<byte> Peek(int count)
        {
            if (!_peeked)
            {
                _peeked = true;
                byte[] buf = new byte[count];
                int n = _inner.ReadAtLeast(buf, count, throwOnEndOfStream: false);
                _head = buf.AsSpan(0, n).ToArray();
            }
            return _head;
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_headPos < _head.Length)
            {
                int n = Math.Min(buffer.Length, _head.Length - _headPos);
                _head.AsSpan(_headPos, n).CopyTo(buffer);
                _headPos += n;
                return n;
            }
            return _inner.Read(buffer);
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) _inner.Dispose();
            base.Dispose(disposing);
        }
    }
}

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Text;
using System.Threading;

namespace Chuvadi.Print.Ipp
{
    /// <summary>Thrown when bytes are not a well-formed IPP message.</summary>
    /// <summary>How <see cref="IppMessage.Parse(ReadOnlySpan{byte}, IppReadOptions?, out int)"/> reads (1.0.0, D-625).</summary>
    public sealed class IppReadOptions
    {
        /// <summary>
        /// Refuse a string value whose bytes aren't valid text for its type (not strict UTF-8 for text and name; a byte
        /// at 0x80 or above for keyword, uri and the other US-ASCII types) with <see cref="IppFormatException"/>, naming
        /// the attribute and the byte offset. Default false: such a value is kept as its exact bytes and flagged by
        /// <see cref="IppValue.IsValidText"/>, so one odd string in a printer's reply doesn't fail a whole job. Either
        /// way, nothing is ever replaced.
        /// </summary>
        public bool RejectInvalidText { get; init; }

        /// <summary>
        /// Refuse every value whose bytes aren't a valid encoding of its type (<see cref="IppValue.IsWellFormed"/>): text
        /// that isn't valid, as <see cref="RejectInvalidText"/>, and also a boolean other than 0x00 or 0x01 and a dateTime
        /// out of range (1.0.0, D-663). Default false: such a value is kept as its exact bytes and flagged.
        /// </summary>
        public bool RejectMalformedValues { get; init; }
    }

    /// <summary>How strictly values are read: refuse nothing, text that isn't valid, or every malformed value.</summary>
    internal enum IppStrictness
    {
        None,
        Text,
        All
    }

    public sealed class IppFormatException : Exception
    {
        public IppFormatException(string message) : base(message) { }
        public IppFormatException(string message, Exception innerException) : base(message, innerException) { }
    }

    /// <summary>
    /// An IPP request or response (RFC 8010 binary encoding): version, operation or status code, request id
    /// and attribute groups. Any document data follows the message on the wire and is not part of it.
    /// </summary>
    public sealed class IppMessage
    {
        /// <summary>
        /// How deep collections may nest, for reading and writing (rc.6, SEC-09). Printers nest 2 to 4 deep
        /// (media-col, media-size, media-col-database); deeper input is refused instead of exhausting the stack.
        /// </summary>
        internal const int MaxCollectionDepth = 32;

        private static readonly string TooDeep = "IPP collections are nested more than " + MaxCollectionDepth + " deep.";

        private readonly List<IppAttributeGroup> _groups = new();

        public IppMessage(short code, int requestId, byte versionMajor = 2, byte versionMinor = 0)
        {
            Code = code;
            RequestId = requestId;
            VersionMajor = versionMajor;
            VersionMinor = versionMinor;
        }

        public byte VersionMajor { get; set; }
        public byte VersionMinor { get; set; }

        /// <summary>The operation id (requests) or status code (responses).</summary>
        public short Code { get; set; }

        public int RequestId { get; set; }

        public IppOperation Operation => (IppOperation)Code;
        public IppStatusCode StatusCode => (IppStatusCode)Code;
        public bool IsSuccess => IppStatus.IsSuccess(Code);

        public IReadOnlyList<IppAttributeGroup> Groups => _groups;

        /// <summary>Appends a new group. Groups of the same tag may repeat (e.g. one job group per job in Get-Jobs).</summary>
        public IppAttributeGroup AddGroup(IppTag tag)
        {
            var group = new IppAttributeGroup(tag);
            _groups.Add(group);
            return group;
        }

        /// <summary>The first group with this tag, or null.</summary>
        public IppAttributeGroup? Group(IppTag tag)
        {
            foreach (IppAttributeGroup g in _groups) if (g.Tag == tag) return g;
            return null;
        }

        /// <summary>The first group with this tag, creating it if absent.</summary>
        public IppAttributeGroup GetOrAddGroup(IppTag tag) => Group(tag) ?? AddGroup(tag);

        /// <summary>Every group with this tag.</summary>
        public IEnumerable<IppAttributeGroup> GroupsOf(IppTag tag)
        {
            foreach (IppAttributeGroup g in _groups) if (g.Tag == tag) yield return g;
        }

        /// <summary>A new request with the operation attributes every IPP request starts with.</summary>
        public static IppMessage CreateRequest(IppOperation operation, int requestId, string printerUri,
                                               string? requestingUserName = null, string naturalLanguage = "en")
        {
            if (printerUri is null) throw new ArgumentNullException(nameof(printerUri));
            var message = new IppMessage((short)operation, requestId);
            IppAttributeGroup op = message.AddGroup(IppTag.OperationAttributes);
            op.Add("attributes-charset", IppValue.Charset("utf-8"));
            op.Add("attributes-natural-language", IppValue.NaturalLanguage(naturalLanguage));
            op.Add("printer-uri", IppValue.Uri(printerUri));
            if (!string.IsNullOrEmpty(requestingUserName))
                op.Add("requesting-user-name", IppValue.Name(requestingUserName));
            return message;
        }

        // ------------------------------------------------------------------ encoding

        public byte[] ToArray()
        {
            using var ms = new MemoryStream();
            WriteTo(ms);
            return ms.ToArray();
        }

        public void WriteTo(Stream output)
        {
            if (output is null) throw new ArgumentNullException(nameof(output));
            var w = new Writer(output);
            w.Byte(VersionMajor);
            w.Byte(VersionMinor);
            w.Int16(Code);
            w.Int32(RequestId);
            foreach (IppAttributeGroup group in _groups)
            {
                w.Byte((byte)group.Tag);
                foreach (IppAttribute attribute in group.Attributes) WriteAttribute(w, attribute.Name, attribute.Values);
            }
            w.Byte((byte)IppTag.EndOfAttributes);
        }

        private static void WriteAttribute(Writer w, string name, IReadOnlyList<IppValue> values)
        {
            for (int i = 0; i < values.Count; i++) WriteValue(w, i == 0 ? name : string.Empty, values[i], 0);
        }

        // depth: how many collections enclose this value. A collection that contains itself, or nests past the
        // limit, is refused rather than recursing until the stack runs out.
        private static void WriteValue(Writer w, string name, IppValue value, int depth)
        {
            byte[] nameBytes = IppValue.Ascii("attribute name", name, nameof(name)); // checked by IppAttribute too (D-625)
            if (value.Value is IppCollection collection)
            {
                if (depth >= MaxCollectionDepth) throw new InvalidOperationException(TooDeep);
                w.Header(IppTag.BeginCollection, nameBytes);
                w.Length(0);
                foreach (IppAttribute member in collection.Members)
                {
                    w.Header(IppTag.MemberAttrName, Array.Empty<byte>());
                    w.Blob(IppValue.Ascii("attribute name", member.Name, nameof(name)));
                    foreach (IppValue memberValue in member.Values) WriteValue(w, string.Empty, memberValue, depth + 1);
                }
                w.Header(IppTag.EndCollection, Array.Empty<byte>());
                w.Length(0);
                return;
            }

            w.Header(value.Tag, nameBytes);
            if (value.WireBytes is byte[] fixedBytes)
            {
                // A boolean or dateTime read from the wire (or built from bytes) goes back as it came (D-663).
                w.Blob(fixedBytes);
                return;
            }
            if (value.TextBytes is byte[] textBytes)
            {
                // A string-typed value is written from its exact bytes, as received or as built: never re-encoded,
                // so nothing is replaced on the way out (D-625).
                if (value.LanguageBytes is byte[] languageBytes)
                {
                    w.Length(4 + languageBytes.Length + textBytes.Length);
                    w.Blob(languageBytes);
                    w.Blob(textBytes);
                }
                else
                {
                    w.Blob(textBytes);
                }
                return;
            }
            switch (value.Value)
            {
                case null:
                    w.Length(0);
                    break;
                case int i when value.Tag is IppTag.Integer or IppTag.Enum:
                    w.Length(4);
                    w.Int32(i);
                    break;
                case bool b:
                    w.Length(1);
                    w.Byte(b ? (byte)1 : (byte)0);
                    break;
                case IppResolution r:
                    w.Length(9);
                    w.Int32(r.CrossFeed);
                    w.Int32(r.Feed);
                    w.Byte((byte)r.Units);
                    break;
                case IppRange r:
                    w.Length(8);
                    w.Int32(r.Lower);
                    w.Int32(r.Upper);
                    break;
                case DateTimeOffset d:
                    w.Blob(IppValue.EncodeDateTime(d));
                    break;
                case byte[] raw when value.Tag == IppTag.Extension:
                    w.Length(4 + raw.Length);
                    w.Int32(value.ExtensionTag);
                    w.Raw(raw);
                    break;
                case byte[] raw:
                    w.Blob(raw);
                    break;
                default:
                    throw new InvalidOperationException("Cannot encode IPP value of type " + value.Value.GetType().Name + ".");
            }
        }

        // ------------------------------------------------------------------ decoding

        /// <summary>
        /// Decodes a message from the start of <paramref name="data"/>. Collections nested more than 32 deep are refused
        /// with <see cref="IppFormatException"/>.
        /// </summary>
        public static IppMessage Parse(ReadOnlySpan<byte> data) => Parse(data, null, out _);

        /// <summary>Decodes a message; <paramref name="length"/> is where any trailing document data begins.</summary>
        public static IppMessage Parse(ReadOnlySpan<byte> data, out int length) => Parse(data, null, out length);

        /// <summary>
        /// Decodes a message with <paramref name="options"/> (1.0.0, D-625); <paramref name="length"/> is where any trailing
        /// document data begins.
        /// </summary>
        /// <remarks>
        /// Text is never altered: a string value whose bytes aren't valid for its type is kept as its bytes and flagged
        /// (<see cref="IppValue.IsValidText"/>), or refused with <see cref="IppReadOptions.RejectInvalidText"/>. An
        /// attribute or member name that isn't US-ASCII is refused in every mode: names are keywords (RFC 8011).
        /// </remarks>
        public static IppMessage Parse(ReadOnlySpan<byte> data, IppReadOptions? options, out int length)
        {
            IppStrictness strict = options?.RejectMalformedValues == true ? IppStrictness.All
                : options?.RejectInvalidText == true ? IppStrictness.Text : IppStrictness.None;
            var r = new Reader(data);
            var message = new IppMessage(0, 0, r.Byte(), r.Byte())
            {
                Code = r.Int16(),
                RequestId = r.Int32()
            };

            IppAttributeGroup? group = null;
            IppAttribute? current = null;
            while (true)
            {
                byte tag = r.Byte();
                if (tag == (byte)IppTag.EndOfAttributes) break;
                if (tag < 0x10)
                {
                    // 0x00 is no delimiter (RFC 8010 §3.5.1); 0x0B to 0x0F are reserved delimiters and are kept as
                    // before. Refused here rather than by IppAttributeGroup's argument check (rc.6, P-04).
                    if (tag == 0x00) throw new IppFormatException("Unknown IPP attribute-group tag 0x" + tag.ToString("X2", CultureInfo.InvariantCulture) + ".");
                    group = message.AddGroup((IppTag)tag);
                    current = null;
                    continue;
                }
                if (group is null) throw new IppFormatException("Attribute before any attribute group.");

                string name = ReadName(ref r, "attribute name");
                IppValue value = ReadValue(ref r, (IppTag)tag, 0, strict, name.Length != 0 ? name : current?.Name ?? string.Empty);
                if (name.Length == 0)
                {
                    if (current is null) throw new IppFormatException("Additional value without an attribute.");
                    current.Add(value);
                }
                else
                {
                    current = new IppAttribute(name, value);
                    group.Add(current);
                }
            }
            length = r.Position;
            return message;
        }

        /// <summary>
        /// Reads a whole stream (an IPP response, or a small request) and decodes the message;
        /// <paramref name="trailingData"/> receives any bytes after it (document data). The whole stream is read
        /// into memory, however long it is: for input from outside, use the overload with a size limit.
        /// </summary>
        public static IppMessage ReadFrom(Stream input, out byte[] trailingData)
        {
            if (input is null) throw new ArgumentNullException(nameof(input));
            using var buffer = new MemoryStream();
            input.CopyTo(buffer);
            byte[] all = buffer.ToArray();
            IppMessage message = Parse(all, out int length);
            trailingData = length < all.Length ? all.AsSpan(length).ToArray() : Array.Empty<byte>();
            return message;
        }

        /// <summary>
        /// Reads a stream of at most <paramref name="maxBytes"/> bytes (the message and any document data after it)
        /// and decodes the message; <paramref name="trailingData"/> receives any bytes after it. A longer stream is
        /// refused with <see cref="IppFormatException"/> once the limit is passed, before the rest is read.
        /// </summary>
        /// <param name="input">The stream to read to its end.</param>
        /// <param name="maxBytes">The most bytes read: 1 to <see cref="Array.MaxLength"/>.</param>
        /// <param name="trailingData">The bytes after the message (document data), or empty.</param>
        public static IppMessage ReadFrom(Stream input, long maxBytes, out byte[] trailingData)
            => ReadFrom(input, maxBytes, null, out trailingData);

        /// <summary>
        /// <see cref="ReadFrom(Stream, long, out byte[])"/> with <paramref name="options"/> (1.0.0, D-625): for example
        /// <see cref="IppReadOptions.RejectInvalidText"/>, which a server uses to refuse text that isn't valid.
        /// </summary>
        public static IppMessage ReadFrom(Stream input, long maxBytes, IppReadOptions? options, out byte[] trailingData)
        {
            if (input is null) throw new ArgumentNullException(nameof(input));
            if (maxBytes < 1 || maxBytes > Array.MaxLength)
                throw new ArgumentOutOfRangeException(nameof(maxBytes), maxBytes, "The limit must be 1 to " + Array.MaxLength + " bytes.");
            byte[]? all = ReadAtMost(input, maxBytes, CancellationToken.None);
            if (all is null) throw new IppFormatException("The IPP message is longer than " + maxBytes.ToString(CultureInfo.InvariantCulture) + " bytes.");
            IppMessage message = Parse(all, options, out int length);
            trailingData = length < all.Length ? all.AsSpan(length).ToArray() : Array.Empty<byte>();
            return message;
        }

        /// <summary>The whole stream, or null as soon as it is longer than <paramref name="maxBytes"/>.</summary>
        internal static byte[]? ReadAtMost(Stream input, long maxBytes, CancellationToken cancellationToken)
        {
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[81920];
            while (true)
            {
                int read = cancellationToken.CanBeCanceled
                    ? input.ReadAsync(chunk.AsMemory(), cancellationToken).AsTask().GetAwaiter().GetResult()
                    : input.Read(chunk, 0, chunk.Length);
                if (read == 0) return buffer.ToArray();
                if (buffer.Length + read > maxBytes) return null;
                buffer.Write(chunk, 0, read);
            }
        }

        // depth: how many collections enclose this value.
        private static IppValue ReadValue(ref Reader r, IppTag tag, int depth, IppStrictness strict, string attribute)
        {
            if (tag == IppTag.BeginCollection)
            {
                if (depth >= MaxCollectionDepth) throw new IppFormatException(TooDeep);
                r.Skip(r.Int16Length()); // begCollection carries an empty value
                return IppValue.Collection(ReadCollection(ref r, depth + 1, strict, attribute));
            }

            int length = r.Int16Length();
            int at = r.Position;
            if (IppValue.IsPlainStringTag(tag))
            {
                // Exact bytes, never decoded with replacement (D-625).
                return Checked(IppValue.FromWire(tag, r.Bytes(length)), strict, attribute, at);
            }
            switch (tag)
            {
                case IppTag.Integer:
                case IppTag.Enum:
                    Expect(length, 4, tag);
                    return tag == IppTag.Integer ? IppValue.Integer(r.Int32()) : IppValue.Enum(r.Int32());
                case IppTag.Boolean:
                    Expect(length, 1, tag);
                    return Checked(IppValue.FromWireFixed(tag, r.Bytes(1)), strict, attribute, at); // exact (D-663)
                case IppTag.Resolution:
                    Expect(length, 9, tag);
                    return IppValue.Resolution(r.Int32(), r.Int32(), (IppResolutionUnits)r.Byte());
                case IppTag.RangeOfInteger:
                    Expect(length, 8, tag);
                    return IppValue.Range(r.Int32(), r.Int32());
                case IppTag.DateTime:
                    Expect(length, 11, tag);
                    return Checked(IppValue.FromWireFixed(tag, r.Bytes(11)), strict, attribute, at); // exact (D-663)
                case IppTag.TextWithLanguage:
                case IppTag.NameWithLanguage:
                {
                    int end = r.Position + length;
                    byte[] lang = r.Bytes(r.Int16Length());
                    byte[] text = r.Bytes(r.Int16Length());
                    if (r.Position != end) throw new IppFormatException("Malformed " + tag + " value.");
                    return Checked(IppValue.FromWire(tag, lang, text), strict, attribute, at);
                }
                case IppTag.OctetString: return IppValue.OctetString(r.Bytes(length));
                case IppTag.Extension:
                {
                    if (length < 4) throw new IppFormatException("Malformed extension value.");
                    int extensionTag = r.Int32();
                    return IppValue.RawFromWire(IppTag.Extension, r.Bytes(length - 4), extensionTag);
                }
                default:
                    if ((byte)tag >= 0x10 && (byte)tag <= 0x1F)
                    {
                        // An out-of-band value is empty; one carrying data keeps it, flagged (D-691), instead of losing it.
                        if (length == 0) return IppValue.OutOfBand(tag);
                        return Checked(IppValue.FromWireOutOfBandWithData(tag, r.Bytes(length)), strict, attribute, at);
                    }
                    return IppValue.RawFromWire(tag, r.Bytes(length));
            }
        }

        /// <summary>The value, or (strict) IppFormatException when its bytes aren't valid text for its type.</summary>
        private static IppValue Checked(IppValue value, IppStrictness strict, string attribute, int offset)
        {
            if (!value.IsValidText && strict != IppStrictness.None)
                throw new IppFormatException("Attribute '" + attribute + "': the " + value.Tag + " value at byte "
                    + offset.ToString(CultureInfo.InvariantCulture) + " is not valid "
                    + (IppValue.IsUtf8Tag(value.Tag) ? "UTF-8" : "US-ASCII") + " text.");
            if (!value.IsWellFormed && strict == IppStrictness.All)
                throw new IppFormatException("Attribute '" + attribute + "': the " + value.Tag + " value at byte "
                    + offset.ToString(CultureInfo.InvariantCulture) + " is not a valid " + value.Tag + " ("
                    + Convert.ToHexString((byte[])value.Value!) + ").");
            return value;
        }

        /// <summary>An attribute or member name: US-ASCII, refused otherwise in every mode (D-625).</summary>
        private static string ReadName(ref Reader r, string what)
        {
            int length = r.Int16Length();
            int at = r.Position;
            byte[] bytes = r.Bytes(length);
            if (!IppValue.TryAscii(bytes, out string? name))
                throw new IppFormatException("The " + what + " at byte " + at.ToString(CultureInfo.InvariantCulture)
                    + " is not US-ASCII; IPP names are keywords.");
            return name!;
        }

        private static IppCollection ReadCollection(ref Reader r, int depth, IppStrictness strict, string attribute)
        {
            var collection = new IppCollection();
            IppAttribute? member = null;
            while (true)
            {
                var tag = (IppTag)r.Byte();
                int nameLength = r.Int16Length();
                if (nameLength != 0) throw new IppFormatException("Collection member values must have empty names.");
                if (tag == IppTag.EndCollection)
                {
                    r.Skip(r.Int16Length());
                    return collection;
                }
                if (tag == IppTag.MemberAttrName)
                {
                    member = null;
                    string memberName = ReadName(ref r, "collection member name");
                    if (memberName.Length == 0) throw new IppFormatException("Collection member with an empty name.");
                    IppValue first = ReadMemberValue(ref r, depth, strict, attribute + "." + memberName);
                    member = new IppAttribute(memberName, first);
                    collection.Add(member);
                    continue;
                }
                if (member is null) throw new IppFormatException("Collection value without a member name.");
                member.Add(ReadValue(ref r, tag, depth, strict, attribute + "." + member.Name));
            }
        }

        private static IppValue ReadMemberValue(ref Reader r, int depth, IppStrictness strict, string attribute)
        {
            var tag = (IppTag)r.Byte();
            if (r.Int16Length() != 0) throw new IppFormatException("Collection member values must have empty names.");
            if (tag is IppTag.EndCollection or IppTag.MemberAttrName)
                throw new IppFormatException("Collection member without a value.");
            return ReadValue(ref r, tag, depth, strict, attribute);
        }

        private static void Expect(int actual, int expected, IppTag tag)
        {
            if (actual != expected) throw new IppFormatException(tag + " value must be " + expected + " bytes, not " + actual + ".");
        }

        // ------------------------------------------------------------------ primitives

        private sealed class Writer
        {
            private readonly Stream _s;
            private readonly byte[] _buf = new byte[11];

            public Writer(Stream s) => _s = s;

            public void Byte(byte b) => _s.WriteByte(b);

            public void Int16(short v)
            {
                BinaryPrimitives.WriteInt16BigEndian(_buf, v);
                _s.Write(_buf, 0, 2);
            }

            public void Int32(int v)
            {
                BinaryPrimitives.WriteInt32BigEndian(_buf, v);
                _s.Write(_buf, 0, 4);
            }

            public void Length(int length)
            {
                if (length > short.MaxValue) throw new InvalidOperationException("IPP value longer than 32767 bytes.");
                Int16((short)length);
            }

            public void Header(IppTag tag, byte[] name)
            {
                Byte((byte)tag);
                Blob(name);
            }

            public void Blob(byte[] bytes)
            {
                Length(bytes.Length);
                _s.Write(bytes, 0, bytes.Length);
            }

            public void Raw(byte[] bytes) => _s.Write(bytes, 0, bytes.Length);
        }

        private ref struct Reader
        {
            private readonly ReadOnlySpan<byte> _data;

            public Reader(ReadOnlySpan<byte> data)
            {
                _data = data;
                Position = 0;
            }

            public int Position { get; private set; }

            private ReadOnlySpan<byte> Take(int count)
            {
                if (count < 0 || Position + count > _data.Length)
                    throw new IppFormatException("Truncated IPP message at offset " + Position + ".");
                ReadOnlySpan<byte> slice = _data.Slice(Position, count);
                Position += count;
                return slice;
            }

            public byte Byte() => Take(1)[0];
            public short Int16() => BinaryPrimitives.ReadInt16BigEndian(Take(2));
            public int Int32() => BinaryPrimitives.ReadInt32BigEndian(Take(4));

            public int Int16Length()
            {
                int length = BinaryPrimitives.ReadUInt16BigEndian(Take(2));
                if (length > short.MaxValue) throw new IppFormatException("Invalid IPP length " + length + ".");
                return length;
            }

            public void Skip(int count) => Take(count);
            public byte[] Bytes(int count) => Take(count).ToArray();
        }
    }
}

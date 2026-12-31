using System.Buffers.Binary;
using System;
using System.Text;
using System.Collections.Generic;
using System.Globalization;

namespace Chuvadi.Print.Ipp
{
    /// <summary>An IPP resolution (cross-feed x feed, with units).</summary>
    public readonly struct IppResolution : IEquatable<IppResolution>
    {
        public IppResolution(int crossFeed, int feed, IppResolutionUnits units = IppResolutionUnits.DotsPerInch)
        {
            CrossFeed = crossFeed;
            Feed = feed;
            Units = units;
        }

        public int CrossFeed { get; }
        public int Feed { get; }
        public IppResolutionUnits Units { get; }

        /// <summary>Cross-feed resolution in dots per inch, whatever the units.</summary>
        public double CrossFeedDpi => Units == IppResolutionUnits.DotsPerCentimetre ? CrossFeed * 2.54 : CrossFeed;

        /// <summary>Feed resolution in dots per inch, whatever the units.</summary>
        public double FeedDpi => Units == IppResolutionUnits.DotsPerCentimetre ? Feed * 2.54 : Feed;

        public bool Equals(IppResolution other) => CrossFeed == other.CrossFeed && Feed == other.Feed && Units == other.Units;
        public override bool Equals(object? obj) => obj is IppResolution r && Equals(r);
        public override int GetHashCode() => HashCode.Combine(CrossFeed, Feed, Units);
        public override string ToString()
            => CrossFeed.ToString(CultureInfo.InvariantCulture) + "x" + Feed.ToString(CultureInfo.InvariantCulture)
               + (Units == IppResolutionUnits.DotsPerInch ? "dpi" : "dpcm");
    }

    /// <summary>An IPP rangeOfInteger (inclusive).</summary>
    public readonly struct IppRange : IEquatable<IppRange>
    {
        public IppRange(int lower, int upper)
        {
            Lower = lower;
            Upper = upper;
        }

        public int Lower { get; }
        public int Upper { get; }

        public bool Contains(int value) => value >= Lower && value <= Upper;
        public bool Equals(IppRange other) => Lower == other.Lower && Upper == other.Upper;
        public override bool Equals(object? obj) => obj is IppRange r && Equals(r);
        public override int GetHashCode() => HashCode.Combine(Lower, Upper);
        public override string ToString() => Lower.ToString(CultureInfo.InvariantCulture) + "-" + Upper.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>An IPP textWithLanguage / nameWithLanguage value.</summary>
    public readonly struct IppStringWithLanguage : IEquatable<IppStringWithLanguage>
    {
        public IppStringWithLanguage(string language, string text)
        {
            Language = language ?? throw new ArgumentNullException(nameof(language));
            Text = text ?? throw new ArgumentNullException(nameof(text));
        }

        public string Language { get; }
        public string Text { get; }

        public bool Equals(IppStringWithLanguage other) => Language == other.Language && Text == other.Text;
        public override bool Equals(object? obj) => obj is IppStringWithLanguage s && Equals(s);
        public override int GetHashCode() => HashCode.Combine(Language, Text);
        public override string ToString() => Text;
    }

    /// <summary>
    /// One IPP attribute value: its tag plus a typed payload. Unknown tags are kept as their raw bytes, so a
    /// decoded message re-encodes to the same bytes.
    /// </summary>
    /// <remarks>
    /// <para><b>Text is never altered (1.0.0, D-625).</b> Every string-typed value (text, name, keyword, uri, uriScheme,
    /// charset, naturalLanguage, mimeMediaType, and the with-language forms) keeps the exact bytes it came with, or will
    /// be sent as: <see cref="GetBytes"/>. Bytes that aren't valid for the type (UTF-8 for text and name, US-ASCII for
    /// the rest) are kept as they are and flagged by <see cref="IsValidText"/>; nothing is replaced with U+FFFD or '?'.
    /// Such a value's <see cref="Value"/> is the byte[], and <see cref="AsString"/> throws (use <see cref="TryGetString"/>
    /// or <see cref="GetBytes"/>).</para>
    /// <para>String-typed values compare by tag and bytes, so two different wire values are never equal.</para>
    /// <para>The string factories refuse what the type can't carry exactly: a character at U+0080 or above for the
    /// US-ASCII types, and a lone surrogate for the UTF-8 types (<see cref="ArgumentException"/>).
    /// <see cref="FromBytes(IppTag, byte[])"/> builds a value from exact bytes.</para>
    /// <para><b>Booleans and dateTimes keep their bytes too (1.0.0, D-663).</b> A value read from the wire writes back
    /// exactly as it came, so "-00:00" stays "-", and a boolean byte stays as it was. A boolean other than 0x00 or 0x01, or
    /// a dateTime whose fields are out of range (RFC 2579) or aren't a real date, is kept as its byte[] and flagged by
    /// <see cref="IsWellFormed"/>. A leap second (seconds = 60) is valid: its <see cref="Value"/> is the instant one second
    /// after :59, and its bytes are kept.</para>
    /// </remarks>
    public sealed class IppValue : IEquatable<IppValue>
    {
        private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        // String-typed values: the exact bytes (the text part for the with-language forms), and the language bytes.
        private readonly byte[]? _text;
        private readonly byte[]? _language;

        // Booleans and dateTimes read from the wire (or built from bytes): their exact bytes (D-663).
        private readonly byte[]? _wire;

        private IppValue(IppTag tag, object? value, int extensionTag = 0)
        {
            Tag = tag;
            Value = value;
            ExtensionTag = extensionTag;
            IsValidText = true;
            IsWellFormed = true;
        }

        /// <summary>A boolean or dateTime from its exact bytes: decoded when well formed, else kept as the byte[].</summary>
        private IppValue(IppTag tag, byte[] wire, bool exactFixed)
        {
            _ = exactFixed; // distinguishes this constructor from (tag, object?) for a byte[] value
            Tag = tag;
            _wire = wire;
            IsValidText = true;
            // An out-of-band value carries no data (RFC 8010): one with data is kept as it is and flagged (D-691).
            object? decoded = tag == IppTag.Boolean ? DecodeBoolean(wire) : tag == IppTag.DateTime ? DecodeDateTime(wire) : null;
            IsWellFormed = decoded is not null;
            Value = decoded ?? (byte[])wire.Clone();
        }

        private IppValue(IppTag tag, byte[]? language, byte[] text)
        {
            Tag = tag;
            _language = language;
            _text = text;
            bool textOk = TryDecode(tag, text, out string? decoded);
            string? lang = null;
            bool langOk = language is null || TryAscii(language, out lang);
            IsValidText = textOk && langOk;
            IsWellFormed = IsValidText;
            Value = !IsValidText ? (byte[])text.Clone()
                : language is null ? decoded
                : new IppStringWithLanguage(lang!, decoded!);
        }

        public IppTag Tag { get; }

        /// <summary>
        /// int (integer, enum), bool, string (text, name, keyword, uri, uriScheme, charset, naturalLanguage,
        /// mimeMediaType, memberAttrName), byte[] (octetString, unknown tags, and string-typed values whose bytes
        /// aren't valid text), DateTimeOffset, IppResolution, IppRange, IppStringWithLanguage, IppCollection, or null
        /// (out-of-band).
        /// </summary>
        public object? Value { get; }

        /// <summary>The 32-bit tag carried by an <see cref="IppTag.Extension"/> value.</summary>
        public int ExtensionTag { get; }

        /// <summary>
        /// False for a string-typed value whose bytes aren't valid for its type: not strict UTF-8 (text, name and the
        /// with-language text), or a byte at 0x80 or above (keyword, uri, uriScheme, charset, naturalLanguage,
        /// mimeMediaType, and the with-language language). True for every other value (1.0.0, D-625).
        /// </summary>
        public bool IsValidText { get; }

        /// <summary>
        /// False for a value whose bytes aren't a valid encoding of its type, or can't be represented here: text that isn't
        /// valid (as <see cref="IsValidText"/>), a boolean other than 0x00 or 0x01, a dateTime whose fields are out of
        /// range, aren't a real date or fall outside what <see cref="DateTimeOffset"/> holds (year 0, year 10000), and an
        /// out-of-band value that carries data (1.0.0, D-663, D-691). Such a value keeps its bytes, writes them back
        /// unchanged, and its <see cref="Value"/> is the byte[]. True for every other value.
        /// </summary>
        public bool IsWellFormed { get; }

        /// <summary>True for the string-typed tags (the with-language forms included).</summary>
        public bool IsStringTyped => _text is not null;

        public static IppValue Integer(int value) => new(IppTag.Integer, value);
        public static IppValue Boolean(bool value) => new(IppTag.Boolean, value);
        public static IppValue Enum(int value) => new(IppTag.Enum, value);
        public static IppValue Keyword(string value) => FromString(IppTag.Keyword, value);
        public static IppValue Text(string value) => FromString(IppTag.TextWithoutLanguage, value);
        public static IppValue Name(string value) => FromString(IppTag.NameWithoutLanguage, value);
        public static IppValue TextWithLanguage(string language, string text) => FromString(IppTag.TextWithLanguage, language, text);
        public static IppValue NameWithLanguage(string language, string name) => FromString(IppTag.NameWithLanguage, language, name);
        public static IppValue Uri(string value) => FromString(IppTag.Uri, value);
        public static IppValue UriScheme(string value) => FromString(IppTag.UriScheme, value);
        public static IppValue Charset(string value) => FromString(IppTag.Charset, value);
        public static IppValue NaturalLanguage(string value) => FromString(IppTag.NaturalLanguage, value);
        public static IppValue MimeMediaType(string value) => FromString(IppTag.MimeMediaType, value);
        public static IppValue OctetString(byte[] value) => new(IppTag.OctetString, (byte[])Required(value).Clone());
        /// <summary>
        /// A dateTime (RFC 2579): whole tenths of a second, the precision the type carries. A value with a finer part
        /// (10:00:00.123) is refused with <see cref="ArgumentException"/>, rather than sent as 10:00:00.1 (1.0.0, D-691);
        /// round it first if that is what you mean. To echo a value read from the wire (a leap second included), reuse
        /// it or use <see cref="FromBytes(IppTag, byte[])"/>: rebuilding it from <see cref="AsDateTime"/> sends the
        /// instant, not the bytes.
        /// </summary>
        public static IppValue DateTime(DateTimeOffset value)
        {
            long finer = value.Ticks % (TimeSpan.TicksPerMillisecond * 100);
            if (finer != 0)
                throw new ArgumentException("An IPP dateTime carries tenths of a second; " + value.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture)
                    + " has " + finer.ToString(CultureInfo.InvariantCulture) + " ticks below that. Round it first.", nameof(value));
            if (value.Year > 65535) throw new ArgumentException("An IPP dateTime's year is 0 to 65535.", nameof(value));
            return new(IppTag.DateTime, value);
        }
        public static IppValue Resolution(IppResolution value) => new(IppTag.Resolution, value);
        public static IppValue Resolution(int crossFeed, int feed, IppResolutionUnits units = IppResolutionUnits.DotsPerInch)
            => new(IppTag.Resolution, new IppResolution(crossFeed, feed, units));
        public static IppValue Range(int lower, int upper) => new(IppTag.RangeOfInteger, new IppRange(lower, upper));
        public static IppValue Collection(IppCollection value) => new(IppTag.BeginCollection, Required(value));

        /// <summary>
        /// A string-typed value from its exact bytes (text, name, keyword, uri, uriScheme, charset, naturalLanguage or
        /// mimeMediaType), kept as given and flagged by <see cref="IsValidText"/> when they aren't valid for the type. For
        /// echoing a value unchanged (1.0.0, D-625).
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="tag"/> isn't one of those tags (for the with-language forms,
        /// use <see cref="FromBytes(IppTag, byte[], byte[])"/>).</exception>
        public static IppValue FromBytes(IppTag tag, byte[] bytes)
        {
            Required(bytes);
            if (tag is IppTag.Boolean or IppTag.DateTime)
            {
                int size = tag == IppTag.Boolean ? 1 : 11;
                if (bytes.Length != size) throw new ArgumentException("An IPP " + tag + " value is " + size + " bytes, not " + bytes.Length + ".", nameof(bytes));
                return new IppValue(tag, (byte[])bytes.Clone(), exactFixed: true);
            }
            if (!IsPlainStringTag(tag))
                throw new ArgumentException("FromBytes(tag, bytes) is for text, name, keyword, uri, uriScheme, charset, naturalLanguage, mimeMediaType, boolean and dateTime, not " + tag + ".", nameof(tag));
            return new IppValue(tag, null, (byte[])bytes.Clone());
        }

        /// <summary>A textWithLanguage or nameWithLanguage value from the exact bytes of its language and text (1.0.0, D-625).</summary>
        /// <exception cref="ArgumentException"><paramref name="tag"/> isn't textWithLanguage or nameWithLanguage.</exception>
        public static IppValue FromBytes(IppTag tag, byte[] language, byte[] text)
        {
            if (tag is not (IppTag.TextWithLanguage or IppTag.NameWithLanguage))
                throw new ArgumentException("FromBytes(tag, language, text) is for textWithLanguage and nameWithLanguage, not " + tag + ".", nameof(tag));
            return new IppValue(tag, (byte[])Required(language).Clone(), (byte[])Required(text).Clone());
        }

        /// <summary>An out-of-band value (unsupported, unknown, no-value, not-settable, delete-attribute, admin-define).</summary>
        public static IppValue OutOfBand(IppTag tag)
        {
            if ((byte)tag < 0x10 || (byte)tag > 0x1F) throw new ArgumentOutOfRangeException(nameof(tag), "Not an out-of-band tag.");
            return new IppValue(tag, null);
        }

        /// <summary>A value with a tag this library does not interpret, kept as raw bytes.</summary>
        /// <exception cref="ArgumentException"><paramref name="tag"/> is one this library interprets (1.0.0, D-663): use its
        /// factory, <see cref="FromBytes(IppTag, byte[])"/> for exact bytes, or <see cref="OctetString"/>.</exception>
        public static IppValue Raw(IppTag tag, byte[] bytes, int extensionTag = 0)
        {
            if (IsInterpretedTag(tag))
                throw new ArgumentException("IPP " + tag + " is a tag this library interprets; build it with its own factory, or FromBytes for exact bytes.", nameof(tag));
            return new(tag, (byte[])Required(bytes).Clone(), extensionTag);
        }

        /// <summary>The tags with a meaning here: Raw is for every other tag (reserved and unknown ones, and extension).</summary>
        internal static bool IsInterpretedTag(IppTag tag)
            => IsPlainStringTag(tag) || tag is IppTag.TextWithLanguage or IppTag.NameWithLanguage or IppTag.Integer or IppTag.Enum
                   or IppTag.Boolean or IppTag.DateTime or IppTag.Resolution or IppTag.RangeOfInteger or IppTag.OctetString
                   or IppTag.BeginCollection or IppTag.EndCollection or IppTag.MemberAttrName
               || ((byte)tag >= 0x10 && (byte)tag <= 0x1F);

        /// <summary>The decoder's way in for a tag it found where it has no meaning (a stray endCollection or memberAttrName): kept raw, as before D-663.</summary>
        internal static IppValue RawFromWire(IppTag tag, byte[] bytes, int extensionTag = 0) => new(tag, bytes, extensionTag);

        /// <summary>The decoder's way in for an out-of-band value that carries data, which it shouldn't: kept and flagged (D-691).</summary>
        internal static IppValue FromWireOutOfBandWithData(IppTag tag, byte[] bytes) => new(tag, bytes, exactFixed: true);

        /// <summary>The decoder's way in for a boolean or dateTime: exact wire bytes (D-663).</summary>
        internal static IppValue FromWireFixed(IppTag tag, byte[] bytes) => new(tag, bytes, exactFixed: true);

        /// <summary>The decoder's way in: exact wire bytes, never altered.</summary>
        internal static IppValue FromWire(IppTag tag, byte[] text) => new(tag, null, text);
        internal static IppValue FromWire(IppTag tag, byte[] language, byte[] text) => new(tag, language, text);

        public bool IsOutOfBand => (byte)Tag >= 0x10 && (byte)Tag <= 0x1F;

        public int AsInteger() => Value is int i ? i : throw Mismatch("integer");
        public bool AsBoolean() => Value is bool b ? b : throw Mismatch("boolean");

        /// <summary>The text of a string-typed value.</summary>
        /// <exception cref="InvalidOperationException">The value isn't string-typed, or its bytes aren't valid text for
        /// its type (see <see cref="IsValidText"/>; <see cref="GetBytes"/> gives them as they are).</exception>
        public string AsString()
        {
            if (TryGetString(out string? s)) return s!;
            if (_text is not null)
                throw new InvalidOperationException("IPP " + Tag + " value is not valid " + (IsUtf8Tag(Tag) ? "UTF-8" : "US-ASCII")
                    + " text (" + _text.Length.ToString(CultureInfo.InvariantCulture) + " bytes); its bytes are kept as they are: use GetBytes().");
            throw Mismatch("string");
        }

        /// <summary>The text of a string-typed value whose bytes are valid text; false otherwise.</summary>
        public bool TryGetString(out string? value)
        {
            value = Value switch
            {
                string s => s,
                IppStringWithLanguage w => w.Text,
                _ => null
            };
            return value is not null;
        }

        /// <summary>
        /// The exact bytes of a string-typed, boolean or dateTime value (the text part for the with-language forms): as
        /// received, or as they will be sent. A copy.
        /// </summary>
        /// <exception cref="InvalidOperationException">The value isn't string-typed, boolean or dateTime.</exception>
        public byte[] GetBytes()
        {
            if (_text is not null) return (byte[])_text.Clone();
            if (FixedBytes() is byte[] fixedBytes) return fixedBytes;
            throw Mismatch("string, boolean or dateTime");
        }

        /// <summary>A boolean's or dateTime's bytes: kept ones, or encoded from the value (a new array); null for other values.</summary>
        internal byte[]? FixedBytes()
        {
            if (_wire is not null) return (byte[])_wire.Clone();
            if (Value is bool b && Tag == IppTag.Boolean) return new[] { b ? (byte)1 : (byte)0 };
            if (Value is DateTimeOffset d && Tag == IppTag.DateTime) return EncodeDateTime(d);
            return null;
        }

        /// <summary>The bytes the encoder writes for a value read from the wire as boolean or dateTime; never copied.</summary>
        internal byte[]? WireBytes => _wire;

        /// <summary>0x00 false, 0x01 true; null for any other byte.</summary>
        private static object? DecodeBoolean(byte[] b) => b[0] switch { 0 => false, 1 => true, _ => null };

        /// <summary>
        /// RFC 2579 DateAndTime (11 bytes): fields in range, a real date, direction '+' or '-'. A leap second (60) is the
        /// instant one second after :59. Null when not well formed.
        /// </summary>
        private static object? DecodeDateTime(byte[] b)
        {
            int year = BinaryPrimitives.ReadUInt16BigEndian(b);
            int month = b[2], day = b[3], hour = b[4], minute = b[5], second = b[6], deci = b[7], offHours = b[9], offMinutes = b[10];
            if (month < 1 || month > 12 || day < 1 || day > 31 || hour > 23 || minute > 59 || second > 60 || deci > 9
                || (b[8] != '+' && b[8] != '-') || offHours > 14 || offMinutes > 59)
                return null;
            var offset = new TimeSpan(offHours, offMinutes, 0);
            if (b[8] == '-') offset = -offset;
            try
            {
                var d = new DateTimeOffset(year, month, day, hour, minute, Math.Min(second, 59), deci * 100, offset);
                return second == 60 ? d.AddSeconds(1) : d;
            }
            catch (ArgumentException)
            {
                return null; // not a real date (31 February, year 0), or an offset DateTimeOffset can't hold
            }
        }

        /// <summary>RFC 2579 DateAndTime for <paramref name="d"/> (to a tenth of a second).</summary>
        internal static byte[] EncodeDateTime(DateTimeOffset d)
        {
            var b = new byte[11];
            TimeSpan offset = d.Offset;
            BinaryPrimitives.WriteUInt16BigEndian(b, (ushort)d.Year);
            b[2] = (byte)d.Month;
            b[3] = (byte)d.Day;
            b[4] = (byte)d.Hour;
            b[5] = (byte)d.Minute;
            b[6] = (byte)d.Second;
            b[7] = (byte)(d.Millisecond / 100);
            b[8] = offset < TimeSpan.Zero ? (byte)'-' : (byte)'+';
            TimeSpan abs = offset.Duration();
            b[9] = (byte)abs.Hours;
            b[10] = (byte)abs.Minutes;
            return b;
        }

        /// <summary>The exact bytes of the language of a textWithLanguage or nameWithLanguage value. A copy.</summary>
        /// <exception cref="InvalidOperationException">The value isn't textWithLanguage or nameWithLanguage.</exception>
        public byte[] GetLanguageBytes() => _language is not null ? (byte[])_language.Clone() : throw Mismatch("textWithLanguage or nameWithLanguage");

        /// <summary>The bytes the encoder writes; never copied.</summary>
        internal byte[]? TextBytes => _text;
        internal byte[]? LanguageBytes => _language;

        public IppResolution AsResolution() => Value is IppResolution r ? r : throw Mismatch("resolution");
        public IppRange AsRange() => Value is IppRange r ? r : throw Mismatch("rangeOfInteger");
        public IppCollection AsCollection() => Value is IppCollection c ? c : throw Mismatch("collection");
        public DateTimeOffset AsDateTime() => Value is DateTimeOffset d ? d : throw Mismatch("dateTime");
        public byte[] AsBytes() => Value is byte[] b ? (byte[])b.Clone() : throw Mismatch("octetString");

        public bool Equals(IppValue? other)
        {
            if (other is null || other.Tag != Tag || other.ExtensionTag != ExtensionTag) return false;
            if (_text is not null || other._text is not null)
            {
                // String-typed: the bytes decide, never a decoded (or replaced) string.
                if (_text is null || other._text is null) return false;
                return _text.AsSpan().SequenceEqual(other._text)
                    && (_language ?? Array.Empty<byte>()).AsSpan().SequenceEqual(other._language ?? Array.Empty<byte>());
            }
            if (Tag is IppTag.Boolean or IppTag.DateTime && FixedBytes() is byte[] mine && other.FixedBytes() is byte[] theirs)
                return mine.AsSpan().SequenceEqual(theirs); // the bytes decide: "+00:00" and "-00:00" differ (D-663)
            return (Value, other.Value) switch
            {
                (null, null) => true,
                (byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b),
                (IppCollection a, IppCollection b) => a.Equals(b),
                var (a, b) => Equals(a, b)
            };
        }

        public override bool Equals(object? obj) => obj is IppValue v && Equals(v);

        public override int GetHashCode()
        {
            if (_text is not null)
            {
                var h = new HashCode();
                h.Add(Tag);
                h.AddBytes(_text);
                if (_language is not null) h.AddBytes(_language);
                return h.ToHashCode();
            }
            if (Tag is IppTag.Boolean or IppTag.DateTime && FixedBytes() is byte[] fixedBytes)
            {
                var h = new HashCode();
                h.Add(Tag);
                h.AddBytes(fixedBytes);
                return h.ToHashCode();
            }
            return HashCode.Combine(Tag, Value is byte[] or IppCollection ? 0 : Value?.GetHashCode() ?? 0);
        }

        public override string ToString() => Value switch
        {
            null => Tag.ToString(),
            byte[] b when _text is not null => "<" + b.Length.ToString(CultureInfo.InvariantCulture) + " bytes, not valid text>",
            byte[] b when !IsWellFormed => "<" + b.Length.ToString(CultureInfo.InvariantCulture) + " bytes, not a valid " + Tag + ">",
            byte[] b => "<" + b.Length.ToString(CultureInfo.InvariantCulture) + " bytes>",
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => Value.ToString() ?? string.Empty
        };

        // ------------------------------------------------------------------ text rules

        /// <summary>The UTF-8 types: text and name (and the text of the with-language forms).</summary>
        internal static bool IsUtf8Tag(IppTag tag)
            => tag is IppTag.TextWithoutLanguage or IppTag.NameWithoutLanguage or IppTag.TextWithLanguage or IppTag.NameWithLanguage;

        /// <summary>The string-typed tags without a language part.</summary>
        internal static bool IsPlainStringTag(IppTag tag)
            => tag is IppTag.TextWithoutLanguage or IppTag.NameWithoutLanguage or IppTag.Keyword or IppTag.Uri or IppTag.UriScheme
                   or IppTag.Charset or IppTag.NaturalLanguage or IppTag.MimeMediaType;

        private static bool TryDecode(IppTag tag, byte[] bytes, out string? text)
        {
            if (!IsUtf8Tag(tag)) return TryAscii(bytes, out text);
            try
            {
                text = StrictUtf8.GetString(bytes);
                return true;
            }
            catch (DecoderFallbackException)
            {
                text = null;
                return false;
            }
        }

        /// <summary>US-ASCII: every byte below 0x80.</summary>
        internal static bool TryAscii(byte[] bytes, out string? text)
        {
            foreach (byte b in bytes)
                if (b >= 0x80)
                {
                    text = null;
                    return false;
                }
            text = Encoding.ASCII.GetString(bytes);
            return true;
        }

        private static IppValue FromString(IppTag tag, string value) => new(tag, null, Encode(tag, Required(value), nameof(value)));

        private static IppValue FromString(IppTag tag, string language, string text)
            => new(tag, Encode(IppTag.NaturalLanguage, Required(language), nameof(language)), Encode(tag, Required(text), nameof(text)));

        /// <summary>The exact bytes of <paramref name="value"/> for <paramref name="tag"/>, or ArgumentException when the type can't carry it.</summary>
        internal static byte[] Encode(IppTag tag, string value, string parameter)
        {
            if (IsUtf8Tag(tag))
            {
                try
                {
                    return StrictUtf8.GetBytes(value);
                }
                catch (EncoderFallbackException ex)
                {
                    throw new ArgumentException("An IPP " + tag + " value can't hold a lone surrogate (U+"
                        + ((int)ex.CharUnknown).ToString("X4", CultureInfo.InvariantCulture) + " at index "
                        + ex.Index.ToString(CultureInfo.InvariantCulture) + "); UTF-8 can't carry it.", parameter, ex);
                }
            }
            return Ascii(tag.ToString(), value, parameter);
        }

        /// <summary>US-ASCII bytes, or ArgumentException naming the first character that isn't.</summary>
        internal static byte[] Ascii(string what, string value, string parameter, string lead = "An IPP ")
        {
            for (int i = 0; i < value.Length; i++)
                if (value[i] >= 0x80)
                    throw new ArgumentException(lead + what + " is US-ASCII; character U+"
                        + ((int)value[i]).ToString("X4", CultureInfo.InvariantCulture) + " at index "
                        + i.ToString(CultureInfo.InvariantCulture) + " isn't.", parameter);
            return Encoding.ASCII.GetBytes(value);
        }

        private InvalidOperationException Mismatch(string wanted)
            => new("IPP value with tag " + Tag + " is not a " + wanted + ".");

        private static T Required<T>(T value) where T : class
            => value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>An IPP attribute: a name and one or more values (1setOf).</summary>
    public sealed class IppAttribute : IEquatable<IppAttribute>
    {
        private readonly List<IppValue> _values;

        /// <exception cref="ArgumentException"><paramref name="name"/> is empty or not US-ASCII: IPP attribute names are
        /// keywords (1.0.0, D-625).</exception>
        public IppAttribute(string name, params IppValue[] values)
        {
            Name = CheckName(name);
            if (values is null) throw new ArgumentNullException(nameof(values));
            if (values.Length == 0) throw new ArgumentException("An attribute needs at least one value.", nameof(values));
            _values = new List<IppValue>(values);
        }

        /// <exception cref="ArgumentException"><paramref name="name"/> is empty or not US-ASCII.</exception>
        public IppAttribute(string name, IEnumerable<IppValue> values)
        {
            Name = CheckName(name);
            _values = new List<IppValue>(values ?? throw new ArgumentNullException(nameof(values)));
            if (_values.Count == 0) throw new ArgumentException("An attribute needs at least one value.", nameof(values));
        }

        public string Name { get; }
        public IReadOnlyList<IppValue> Values => _values;

        private static string CheckName(string name)
        {
            if (name is null) throw new ArgumentNullException(nameof(name));
            if (name.Length == 0) throw new ArgumentException("An IPP attribute name can't be empty.", nameof(name));
            IppValue.Ascii("attribute name", name, nameof(name));
            return name;
        }

        /// <summary>The first value.</summary>
        public IppValue Value => _values[0];

        public void Add(IppValue value) => _values.Add(value ?? throw new ArgumentNullException(nameof(value)));

        public bool Equals(IppAttribute? other)
        {
            if (other is null || other.Name != Name || other._values.Count != _values.Count) return false;
            for (int i = 0; i < _values.Count; i++) if (!_values[i].Equals(other._values[i])) return false;
            return true;
        }

        public override bool Equals(object? obj) => obj is IppAttribute a && Equals(a);
        public override int GetHashCode() => HashCode.Combine(Name, _values.Count);
        public override string ToString() => Name + "=" + string.Join(",", _values);
    }

    /// <summary>An IPP collection value: an ordered set of member attributes.</summary>
    public sealed class IppCollection : IEquatable<IppCollection>
    {
        private readonly List<IppAttribute> _members = new();

        public IppCollection() { }

        public IppCollection(IEnumerable<IppAttribute> members)
        {
            foreach (IppAttribute m in members ?? throw new ArgumentNullException(nameof(members))) Add(m);
        }

        public IReadOnlyList<IppAttribute> Members => _members;

        public IppCollection Add(IppAttribute member)
        {
            _members.Add(member ?? throw new ArgumentNullException(nameof(member)));
            return this;
        }

        public IppCollection Add(string name, params IppValue[] values) => Add(new IppAttribute(name, values));

        public IppAttribute? this[string name]
        {
            get
            {
                foreach (IppAttribute m in _members) if (m.Name == name) return m;
                return null;
            }
        }

        public bool Equals(IppCollection? other)
        {
            if (other is null || other._members.Count != _members.Count) return false;
            for (int i = 0; i < _members.Count; i++) if (!_members[i].Equals(other._members[i])) return false;
            return true;
        }

        public override bool Equals(object? obj) => obj is IppCollection c && Equals(c);
        public override int GetHashCode() => _members.Count;
        public override string ToString() => "{" + string.Join(" ", _members) + "}";
    }

    /// <summary>A group of attributes introduced by a delimiter tag (operation, job, printer, ...).</summary>
    public sealed class IppAttributeGroup
    {
        private readonly List<IppAttribute> _attributes = new();

        public IppAttributeGroup(IppTag tag)
        {
            if ((byte)tag == 0 || (byte)tag > 0x0F || tag == IppTag.EndOfAttributes)
                throw new ArgumentOutOfRangeException(nameof(tag), "Not an attribute-group delimiter.");
            Tag = tag;
        }

        public IppTag Tag { get; }
        public IReadOnlyList<IppAttribute> Attributes => _attributes;

        public IppAttributeGroup Add(IppAttribute attribute)
        {
            _attributes.Add(attribute ?? throw new ArgumentNullException(nameof(attribute)));
            return this;
        }

        public IppAttributeGroup Add(string name, params IppValue[] values) => Add(new IppAttribute(name, values));

        /// <summary>Replaces the attribute with this name (keeping its position), or appends it.</summary>
        public IppAttributeGroup Set(string name, params IppValue[] values)
        {
            var attribute = new IppAttribute(name, values);
            int index = _attributes.FindIndex(a => a.Name == name);
            if (index < 0) _attributes.Add(attribute);
            else
            {
                _attributes[index] = attribute;
                _attributes.RemoveAll(a => a.Name == name && !ReferenceEquals(a, attribute));
            }
            return this;
        }

        /// <summary>Removes every attribute with this name. Returns true if any was removed.</summary>
        public bool Remove(string name) => _attributes.RemoveAll(a => a.Name == name) > 0;

        /// <summary>
        /// The attributes holding a value whose bytes aren't valid text for its type (<see cref="IppValue.IsValidText"/>),
        /// collection members included as "attribute.member" (1.0.0, D-625). Their values are kept as bytes; typed readers
        /// such as <see cref="IppPrinterCapabilities"/> leave them out of their string properties and list them here.
        /// </summary>
        public IReadOnlyList<string> InvalidTextAttributes()
        {
            var names = new List<string>();
            foreach (IppAttribute a in _attributes) Collect(a, a.Name, names, 0, static v => !v.IsValidText);
            return names;
        }

        /// <summary>
        /// The attributes holding a value whose bytes aren't a valid encoding of its type (<see cref="IppValue.IsWellFormed"/>:
        /// invalid text, a boolean other than 0 or 1, a dateTime out of range), collection members included as
        /// "attribute.member" (1.0.0, D-663). A superset of <see cref="InvalidTextAttributes"/>.
        /// </summary>
        public IReadOnlyList<string> MalformedAttributes()
        {
            var names = new List<string>();
            foreach (IppAttribute a in _attributes) Collect(a, a.Name, names, 0, static v => !v.IsWellFormed);
            return names;
        }

        private static void Collect(IppAttribute attribute, string path, List<string> names, int depth, Func<IppValue, bool> bad)
        {
            bool listed = false;
            foreach (IppValue v in attribute.Values)
            {
                if (bad(v) && !listed) { names.Add(path); listed = true; }
                if (v.Value is IppCollection c && depth < 32)
                    foreach (IppAttribute m in c.Members) Collect(m, path + "." + m.Name, names, depth + 1, bad);
            }
        }

        public IppAttribute? this[string name]
        {
            get
            {
                foreach (IppAttribute a in _attributes) if (a.Name == name) return a;
                return null;
            }
        }
    }
}

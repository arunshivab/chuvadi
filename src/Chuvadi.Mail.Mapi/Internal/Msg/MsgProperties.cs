using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Chuvadi.Internal.Cfb;

namespace Chuvadi.Mail.Mapi.Internal.Msg;

/// <summary>The property stream of one .msg storage, parsed ([MS-OXMSG] 2.4), with lazy value sources.</summary>
internal sealed class MsgProperties
{
    public const int TopLevelHeader = 32;
    public const int EmbeddedHeader = 24;
    public const int ObjectHeader = 8;
    private const int EntrySize = 16;

    public MapiPropertyBag Bag { get; }
    public StringContext Strings { get; }
    /// <summary>The children of the storage that the property stream names (D-505, M1): the property stream itself and
    /// every value stream and object storage its entries point to.</summary>
    public HashSet<string> Referenced { get; }
    /// <summary>The header's recipient and attachment fields ([MS-OXMSG] 2.4.1.1 and 2.4.1.2); null for the 8-byte
    /// header of a recipient or attachment storage.</summary>
    public MsgHeaderValues? Header { get; }

    private MsgProperties(MapiPropertyBag bag, StringContext strings, HashSet<string> referenced, MsgHeaderValues? header)
    {
        Bag = bag;
        Strings = strings;
        Referenced = referenced;
        Header = header;
    }

    /// <summary>
    /// Reads the property stream of <paramref name="storage"/>. 8-bit strings use <paramref name="inherited"/> when
    /// given (recipients and attachments use their message's code page), otherwise the storage's own
    /// PidTagMessageCodepage, then PidTagInternetCodepage, then the fallback (approved Q9).
    /// </summary>
    public static MsgProperties Read(CfbReader reader, CfbEntry storage, int headerSize, StringContext? inherited,
        MsgNameMap names, MapiReaderOptions o, bool isAttachment, List<MapiWarning> warnings, ReservedTally reserved, CancellationToken ct)
    {
        string path = "/" + storage.Path;
        CfbEntry? stream = storage.GetChild("__properties_version1.0");
        if (stream is null || !stream.IsStream)
            throw new MapiFormatException(headerSize == TopLevelHeader
                ? "The input is a compound file but not a stored message: it has no __properties_version1.0 stream."
                : "A message, recipient or attachment storage has no __properties_version1.0 stream.", path);

        long size = stream.Size;
        if (size < headerSize)
            throw new MapiFormatException($"The property stream is {size} bytes, shorter than its {headerSize}-byte header.", path);
        if ((size - headerSize) % EntrySize != 0)
            throw new MapiFormatException($"The property stream holds {size - headerSize} bytes of entries, not a whole number of 16-byte entries.", path);
        long count = (size - headerSize) / EntrySize;
        if (o.MaxPropertiesPerObject is int max && count > max)
            throw new MapiLimitExceededException(MapiLimit.PropertiesPerObject, max, count,
                $"The object has {count} properties, over the limit of {max}.", path);

        byte[] data = CfbBoundary.Call(() => reader.ReadAll(stream, o.MaxPropertyBytes, ct));
        string streamPath = "/" + stream.Path;

        // The header ([MS-OXMSG] 2.4.1): reserved bytes, which a reader ignores and a writer sets to zero, and for a
        // message the next ids and the recipient and attachment counts.
        MsgHeaderValues? header = null;
        if (headerSize >= MsgProperties.EmbeddedHeader)
            header = new MsgHeaderValues(
                BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8)),
                BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12)),
                BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16)),
                BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(20)));
        int reservedHeader = NonZero(data.AsSpan(0, 8)) + (headerSize == TopLevelHeader ? NonZero(data.AsSpan(24, 8)) : 0);
        if (reservedHeader > 0)
            reserved.Add(headers: 1, entries: 0);

        var entries = new (uint Tag, uint Flags, byte[] Value)[count];
        int? messageCp = null, internetCp = null;
        for (int i = 0; i < count; i++)
        {
            int at = headerSize + i * EntrySize;
            uint tag = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at));
            uint flags = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at + 4));
            byte[] value = data.AsSpan(at + 8, 8).ToArray();
            entries[i] = (tag, flags, value);
            if (tag == ((uint)PropIds.MessageCodepage << 16 | 0x0003)) messageCp = BinaryPrimitives.ReadInt32LittleEndian(value);
            if (tag == ((uint)PropIds.InternetCodepage << 16 | 0x0003)) internetCp = BinaryPrimitives.ReadInt32LittleEndian(value);
        }

        StringContext single = inherited ?? StringContext.Resolve(messageCp, internetCp, o.FallbackCodePage, terminatorExpected: false);
        // Multi-valued strings MUST end with a terminator ([MS-OXMSG] 2.1.4.2.2); single-valued streams hold none (2.4.2.2).
        var multi = new StringContext(single.String8Encoding, single.CodePageIsFallback, terminatorExpected: true);

        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "__properties_version1.0" };
        var props = new MapiProperty[count];
        int reservedEntries = 0;
        for (int i = 0; i < count; i++)
        {
            if ((i & 0x3F) == 0)
                ct.ThrowIfCancellationRequested();
            var (tag, flags, value) = entries[i];
            ushort id = (ushort)(tag >> 16);
            var type = (MapiPropertyType)(ushort)tag;
            MapiNamedProperty? name = id >= 0x8000 ? names.Lookup(id) : null;
            PropertyValueSource source = Source(reader, storage, tag, type, value, single, multi, o, isAttachment, path, referenced);
            props[i] = new MapiProperty(id, type, name, flags, source);

            if (NonZero(value.AsSpan(UsedValueBytes(type))) > 0)
                reservedEntries++;
            if (type == MapiPropertyType.Object && !(isAttachment && id == PropIds.AttachData))
                warnings.Add(new MapiWarning(MapiWarningCode.ObjectStorageProperty, path, null,
                    $"Property 0x{tag:X8} is an object storage the message model has no slot for; MapiProperty.GetObjectStorageEntries lists it."));
        }
        if (reservedEntries > 0)
            reserved.Add(headers: 0, entries: reservedEntries);
        return new MsgProperties(new MapiPropertyBag(props), single, referenced, header);
    }

    /// <summary>How many of an entry's 8 value bytes carry the value ([MS-OXMSG] 2.4.2.1.1 and 2.4.2.2); the rest are
    /// reserved.</summary>
    private static int UsedValueBytes(MapiPropertyType type)
    {
        bool isMulti = PropertyDecoder.IsMultiValued(type);
        MapiPropertyType element = PropertyDecoder.ElementType(type);
        int fixedSize = PropertyDecoder.FixedSize(element);
        if (!isMulti && fixedSize > 0 && element != MapiPropertyType.Guid)
            return fixedSize;
        if (!isMulti && (element is MapiPropertyType.Null or MapiPropertyType.Unspecified))
            return 0;
        return 4; // the Size field
    }

    private static int NonZero(ReadOnlySpan<byte> bytes)
    {
        int n = 0;
        foreach (byte b in bytes)
            if (b != 0) n++;
        return n;
    }

    /// <summary>
    /// The one other size form accepted (D-437, R1): some writers record a PtypString8 entry's size as the stream's own
    /// size, without [MS-OXMSG] 2.4.2.2's extra byte, and put the terminating NUL in the stream instead. That form is
    /// read exactly as stored; the NUL stays in the value and is flagged <see cref="MapiValueWarnings.TrailingNull"/>, as
    /// for any stored NUL. Every other mismatch is still refused.
    /// </summary>
    private static bool IsSelfTerminatedString8(CfbReader reader, CfbEntry s, MapiPropertyType element, uint declared)
    {
        if (element != MapiPropertyType.String8 || s.Size == 0 || s.Size != declared)
            return false;
        return CfbBoundary.Call(() =>
        {
            using Stream stream = reader.OpenStream(s);
            if (stream.CanSeek)
            {
                stream.Seek(-1, SeekOrigin.End);
                return stream.ReadByte() == 0;
            }
            int last = -1, b;
            while ((b = stream.ReadByte()) >= 0) last = b;
            return last == 0;
        });
    }

    private static PropertyValueSource Source(CfbReader reader, CfbEntry storage, uint tag, MapiPropertyType type, byte[] value,
        StringContext single, StringContext multi, MapiReaderOptions o, bool isAttachment, string path, HashSet<string> referenced)
    {
        bool isMulti = PropertyDecoder.IsMultiValued(type);
        MapiPropertyType element = PropertyDecoder.ElementType(type);
        int fixedSize = PropertyDecoder.FixedSize(element);
        uint declared = BinaryPrimitives.ReadUInt32LittleEndian(value);
        string streamName = "__substg1.0_" + tag.ToString("X8", CultureInfo.InvariantCulture);

        // Fixed-length single values live in the entry itself ([MS-OXMSG] 2.4.2.1), except PtypGuid (a stream, 2.1.3).
        if (!isMulti && fixedSize > 0 && element != MapiPropertyType.Guid)
            return new InlineValueSource(value.AsSpan(0, fixedSize).ToArray(), single);
        if (!isMulti && (element is MapiPropertyType.Null or MapiPropertyType.Unspecified))
            return new InlineValueSource(Array.Empty<byte>(), single);

        // PtypObject is a storage (an embedded message or a custom attachment storage), not a stream. Its entries are
        // reachable through MapiProperty.GetObjectStorageEntries (D-505, M3).
        if (!isMulti && element == MapiPropertyType.Object)
        {
            CfbEntry? objectStorage = storage.GetChild(streamName) is { IsStorage: true } os ? os : null;
            if (objectStorage is not null)
                referenced.Add(streamName);
            return new MsgObjectSource(reader, objectStorage, single, o);
        }

        bool attachmentData = isAttachment && (ushort)(tag >> 16) == PropIds.AttachData;
        long? cap = attachmentData ? o.MaxAttachmentBytes : o.MaxPropertyBytes;
        MapiLimit capLimit = attachmentData ? MapiLimit.AttachmentBytes : MapiLimit.PropertyBytes;

        CfbEntry? s = storage.GetChild(streamName);
        if (s is null || !s.IsStream)
            throw new MapiFormatException($"Property 0x{tag:X8} has an entry but no {streamName} stream.", path);
        referenced.Add(streamName);

        if (!isMulti)
        {
            // [MS-OXMSG] 2.4.2.2: the entry's size is the stream's size, plus 2 for PtypString and 1 for PtypString8.
            long expected = element switch
            {
                MapiPropertyType.String => declared - 2L,
                MapiPropertyType.String8 => declared - 1L,
                _ => declared,
            };
            if (s.Size != expected && !(s.Size == 0 && expected < 0) && !IsSelfTerminatedString8(reader, s, element, declared))
                throw new MapiFormatException(
                    $"Property 0x{tag:X8}'s entry gives a size of {declared}, so its stream should hold {Math.Max(expected, 0)} bytes, but it holds {s.Size}.",
                    "/" + s.Path);
            return new MsgStreamSource(reader, s, single, cap, capLimit);
        }

        if (s.Size != declared)
            throw new MapiFormatException(
                $"Multi-valued property 0x{tag:X8}'s entry gives a size of {declared}, so its stream should hold {declared} bytes, but it holds {s.Size}.",
                "/" + s.Path);

        if (fixedSize > 0)
        {
            if (s.Size % fixedSize != 0)
                throw new MapiFormatException($"Multi-valued property 0x{tag:X8} holds {s.Size} bytes, not a whole number of {fixedSize}-byte values.", "/" + s.Path);
            CheckCount(s.Size / fixedSize, o, tag, path);
            return new MsgFixedArraySource(reader, s, fixedSize, single, cap, capLimit);
        }

        // Variable-length multi-valued: a length stream, then one stream per value ([MS-OXMSG] 2.1.4.2).
        int lengthEntry = element == MapiPropertyType.Binary ? 8 : 4;
        if (s.Size % lengthEntry != 0)
            throw new MapiFormatException($"The length stream of 0x{tag:X8} is {s.Size} bytes, not a whole number of {lengthEntry}-byte entries.", "/" + s.Path);
        long n = s.Size / lengthEntry;
        CheckCount(n, o, tag, path);
        var valueStreams = new CfbEntry[n];
        for (int i = 0; i < n; i++)
        {
            string vn = streamName + "-" + i.ToString("X8", CultureInfo.InvariantCulture);
            valueStreams[i] = storage.GetChild(vn) is { IsStream: true } v ? v
                : throw new MapiFormatException($"Multi-valued property 0x{tag:X8} has no {vn} stream for value {i}.", path);
            referenced.Add(vn);
        }
        return new MsgMultiVariableSource(reader, s, valueStreams, lengthEntry,
            element is MapiPropertyType.String or MapiPropertyType.String8 ? multi : single, cap, capLimit);
    }

    private static void CheckCount(long count, MapiReaderOptions o, uint tag, string path)
    {
        if (o.MaxMultiValueElements is int max && count > max)
            throw new MapiLimitExceededException(MapiLimit.MultiValueElements, max, count,
                $"Property 0x{tag:X8} has {count} values, over the limit of {max}.", path);
    }
}

/// <summary>A single value in its own stream, read when asked for and bounded by its cap.</summary>
internal sealed class MsgStreamSource : PropertyValueSource
{
    private readonly CfbReader _reader;
    private readonly CfbEntry _entry;
    private readonly long? _cap;
    private readonly MapiLimit _capLimit;

    public MsgStreamSource(CfbReader reader, CfbEntry entry, StringContext strings, long? cap, MapiLimit capLimit) : base(strings)
    {
        _reader = reader;
        _entry = entry;
        _cap = cap;
        _capLimit = capLimit;
    }

    public CfbEntry Entry => _entry;
    public override long DeclaredLength => _entry.Size;

    public override byte[] ReadRaw(CancellationToken ct) => Read(_reader, _entry, _cap, _capLimit, ct);

    public override IReadOnlyList<ReadOnlyMemory<byte>> ReadRawElements(CancellationToken ct) =>
        new ReadOnlyMemory<byte>[] { ReadRaw(ct) };

    internal static byte[] Read(CfbReader reader, CfbEntry entry, long? cap, MapiLimit capLimit, CancellationToken ct)
    {
        if (cap is long max && entry.Size > max)
            throw new MapiLimitExceededException(capLimit, max, entry.Size,
                $"The stream is {entry.Size} bytes, over the limit of {max}.", "/" + entry.Path);
        return CfbBoundary.Call(() => reader.ReadAll(entry, null, ct), capLimit);
    }
}

/// <summary>A fixed-length multi-valued property: one stream holding the values as an array.</summary>
internal sealed class MsgFixedArraySource : PropertyValueSource
{
    private readonly CfbReader _reader;
    private readonly CfbEntry _entry;
    private readonly int _size;
    private readonly long? _cap;
    private readonly MapiLimit _capLimit;

    public MsgFixedArraySource(CfbReader reader, CfbEntry entry, int size, StringContext strings, long? cap, MapiLimit capLimit) : base(strings)
    {
        _reader = reader;
        _entry = entry;
        _size = size;
        _cap = cap;
        _capLimit = capLimit;
    }

    public override long DeclaredLength => _entry.Size;
    public override byte[] ReadRaw(CancellationToken ct) => MsgStreamSource.Read(_reader, _entry, _cap, _capLimit, ct);

    public override IReadOnlyList<ReadOnlyMemory<byte>> ReadRawElements(CancellationToken ct)
    {
        byte[] all = ReadRaw(ct);
        var result = new ReadOnlyMemory<byte>[all.Length / _size];
        for (int i = 0; i < result.Length; i++)
            result[i] = new ReadOnlyMemory<byte>(all, i * _size, _size);
        return result;
    }
}

/// <summary>A variable-length multi-valued property: a length stream and one stream per value.</summary>
internal sealed class MsgMultiVariableSource : PropertyValueSource
{
    private readonly CfbReader _reader;
    private readonly CfbEntry _lengths;
    private readonly CfbEntry[] _values;
    private readonly int _lengthEntry;
    private readonly long? _cap;
    private readonly MapiLimit _capLimit;

    public MsgMultiVariableSource(CfbReader reader, CfbEntry lengths, CfbEntry[] values, int lengthEntry, StringContext strings, long? cap, MapiLimit capLimit)
        : base(strings)
    {
        _reader = reader;
        _lengths = lengths;
        _values = values;
        _lengthEntry = lengthEntry;
        _cap = cap;
        _capLimit = capLimit;
    }

    public override long DeclaredLength
    {
        get
        {
            long total = 0;
            foreach (var v in _values) total += v.Size;
            return total;
        }
    }

    public override IReadOnlyList<ReadOnlyMemory<byte>> ReadRawElements(CancellationToken ct)
    {
        if (_cap is long max && DeclaredLength > max)
            throw new MapiLimitExceededException(_capLimit, max, DeclaredLength,
                $"The values of the multi-valued property total {DeclaredLength} bytes, over the limit of {max}.", "/" + _lengths.Path);
        byte[] lengths = MsgStreamSource.Read(_reader, _lengths, _cap, _capLimit, ct);
        var result = new ReadOnlyMemory<byte>[_values.Length];
        for (int i = 0; i < _values.Length; i++)
        {
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(lengths.AsSpan(i * _lengthEntry));
            if (length != _values[i].Size)
                throw new MapiFormatException(
                    $"Value {i} of a multi-valued property is declared as {length} bytes but its stream holds {_values[i].Size}.", "/" + _values[i].Path);
            result[i] = MsgStreamSource.Read(_reader, _values[i], _cap, _capLimit, ct);
        }
        return result;
    }

    public override byte[] ReadRaw(CancellationToken ct)
    {
        var elements = ReadRawElements(ct);
        long total = 0;
        foreach (var e in elements) total += e.Length;
        var all = new byte[total];
        int at = 0;
        foreach (var e in elements) { e.Span.CopyTo(all.AsSpan(at)); at += e.Length; }
        return all;
    }
}

/// <summary>The recipient and attachment fields of a message's property-stream header ([MS-OXMSG] 2.4.1.1, 2.4.1.2).</summary>
internal sealed record MsgHeaderValues(uint NextRecipientId, uint NextAttachmentId, uint RecipientCount, uint AttachmentCount);

/// <summary>A PtypObject property: no bytes of its own; its storage's entries are listed on request (D-505, M3).</summary>
internal sealed class MsgObjectSource : PropertyValueSource
{
    private readonly CfbReader _reader;
    private readonly CfbEntry? _storage;
    private readonly MapiReaderOptions _options;

    public MsgObjectSource(CfbReader reader, CfbEntry? storage, StringContext strings, MapiReaderOptions options) : base(strings)
    {
        _reader = reader;
        _storage = storage;
        _options = options;
    }

    public override byte[] ReadRaw(CancellationToken cancellationToken) => Array.Empty<byte>();
    public override IReadOnlyList<ReadOnlyMemory<byte>> ReadRawElements(CancellationToken cancellationToken) =>
        new[] { ReadOnlyMemory<byte>.Empty };
    public override long DeclaredLength => 0;
    public override IReadOnlyList<MapiStorageEntry>? ObjectStorageEntries(CancellationToken cancellationToken) =>
        _storage is null ? null : MapiStorageEntry.List(_reader, _storage, _options, cancellationToken);
}

/// <summary>
/// D-505, M4, and D-518 (Q1): non-zero reserved bytes, counted over a message, its recipients and its attachments.
/// Real writers fill these bytes routinely (33 of the 38 real files in the test corpus), so they are a count on
/// <see cref="MapiMessage.NonZeroReservedCount"/>, not a warning.
/// </summary>
internal sealed class ReservedTally
{
    /// <summary>Property-stream headers plus property entries whose reserved bytes are not zero.</summary>
    public int Count { get; private set; }

    public void Add(int headers, int entries) => Count += headers + entries;
}

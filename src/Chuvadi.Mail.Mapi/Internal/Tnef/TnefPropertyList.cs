using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Threading;

namespace Chuvadi.Mail.Mapi.Internal.Tnef;

/// <summary>One encapsulated property before decoding: its tag, name and exact stored bytes.</summary>
internal sealed class RawTnefProperty
{
    public ushort Id { get; init; }
    public MapiPropertyType Type { get; init; }
    public MapiNamedProperty? Name { get; init; }
    /// <summary>The value bytes without padding (multi-valued: the elements one after another).</summary>
    public required byte[] Raw { get; init; }
    /// <summary>Each value's bytes, without padding.</summary>
    public required ReadOnlyMemory<byte>[] Elements { get; init; }
    /// <summary>For PtypObject, the content (interface identifier + object data) as a slice of the stream.</summary>
    public ReadOnlyMemory<byte> ObjectContent { get; init; }
}

/// <summary>
/// Reads an encapsulated property list (attMsgProps, attAttachment, each attRecipTable row) as [MS-OXTNEF] 2.1.3.4
/// defines it. Every count and size is checked against the bytes present and against the limits before memory is
/// allocated.
/// </summary>
internal ref struct TnefPropertyList
{
    private readonly ReadOnlyMemory<byte> _memory;
    private readonly ReadOnlySpan<byte> _span;
    private readonly MapiReaderOptions _options;
    private readonly string _path;
    private int _pos;
    private int _nonZeroPads;
    private int _firstNonZeroPad;

    private TnefPropertyList(ReadOnlyMemory<byte> data, MapiReaderOptions options, string path)
    {
        _memory = data;
        _span = data.Span;
        _options = options;
        _path = path;
        _pos = 0;
        _nonZeroPads = 0;
        _firstNonZeroPad = 0;
    }

    /// <summary>D-505, T2: one warning per property list for padding bytes that aren't zero.</summary>
    private readonly void ReportPadding(List<MapiWarning>? warnings)
    {
        if (_nonZeroPads > 0)
            warnings?.Add(new MapiWarning(MapiWarningCode.NonZeroPadding, _path, _firstNonZeroPad,
                $"{_nonZeroPads} padding run(s) in a TNEF property list hold non-zero bytes (first at byte {_firstNonZeroPad} of the list)."));
    }

    /// <summary>Reads one property list from the start of <paramref name="data"/>.</summary>
    public static List<RawTnefProperty> Read(ReadOnlyMemory<byte> data, MapiReaderOptions options, string path, bool isAttachment, CancellationToken ct,
        List<MapiWarning>? warnings = null)
    {
        var reader = new TnefPropertyList(data, options, path);
        var list = reader.ReadList(isAttachment, ct);
        reader.ReportPadding(warnings);
        return list;
    }

    /// <summary>Reads an attRecipTable: a row count, then one property list per row.</summary>
    public static List<List<RawTnefProperty>> ReadRecipientTable(ReadOnlyMemory<byte> data, MapiReaderOptions options, string path, CancellationToken ct,
        List<MapiWarning>? warnings = null)
    {
        var reader = new TnefPropertyList(data, options, path);
        uint rows = reader.UInt32();
        if (options.MaxRecipients is int max && rows > (uint)max)
            throw new MapiLimitExceededException(MapiLimit.Recipients, max, rows,
                $"The TNEF recipient table declares {rows} recipients, over the limit of {max}.", path);
        // Each row needs at least its 4-byte property count, so a count beyond the bytes left is a lie.
        if (rows > (uint)(reader.Remaining / 4))
            throw reader.Error($"The TNEF recipient table declares {rows} rows, more than its {reader.Remaining} bytes can hold.");
        var result = new List<List<RawTnefProperty>>((int)rows);
        for (uint i = 0; i < rows; i++)
            result.Add(reader.ReadList(isAttachment: false, ct));
        reader.ReportPadding(warnings);
        return result;
    }

    private int Remaining => _span.Length - _pos;

    private List<RawTnefProperty> ReadList(bool isAttachment, CancellationToken ct)
    {
        uint count = UInt32();
        if (_options.MaxPropertiesPerObject is int max && count > (uint)max)
            throw new MapiLimitExceededException(MapiLimit.PropertiesPerObject, max, count,
                $"The TNEF property list declares {count} properties, over the limit of {max}.", _path);
        if (count > (uint)(Remaining / 4)) // every property takes at least its 4-byte tag
            throw Error($"The TNEF property list declares {count} properties, more than its {Remaining} bytes can hold.");

        var list = new List<RawTnefProperty>((int)count);
        int named = 0;
        for (uint i = 0; i < count; i++)
        {
            if ((i & 0x3F) == 0)
                ct.ThrowIfCancellationRequested();
            var type = (MapiPropertyType)UInt16();
            ushort id = UInt16();
            MapiNamedProperty? name = null;
            if (id >= 0x8000)
            {
                named++;
                if (_options.MaxNamedProperties is int maxNamed && named > maxNamed)
                    throw new MapiLimitExceededException(MapiLimit.NamedProperties, maxNamed, named,
                        $"The TNEF property list has more than {maxNamed} named properties, over the limit.", _path);
                name = ReadName();
            }
            list.Add(ReadValue(id, type, name, isAttachment));
        }
        return list;
    }

    private MapiNamedProperty ReadName()
    {
        var set = new Guid(Take(16));
        uint kind = UInt32();
        switch (kind)
        {
            case 0:
                return new MapiNamedProperty(set, UInt32(), null);
            case 1:
            {
                uint bytes = UInt32();
                if (bytes > (uint)Remaining)
                    throw Error($"A TNEF property name declares {bytes} bytes but only {Remaining} remain.");
                ReadOnlySpan<byte> s = Take((int)bytes);
                SkipPadding(Pad((int)bytes));
                var w = MapiValueWarnings.None;
                // The length includes the 2-byte terminator ([MS-OXTNEF] 2.1.3.4); exactly one is removed.
                string text = PropertyDecoder.DecodeUnicode(s, terminatorExpected: true, ref w);
                return new MapiNamedProperty(set, null, text);
            }
            default:
                throw Error($"A TNEF property name has an unknown kind {kind} (0 is a number, 1 a string).");
        }
    }

    private RawTnefProperty ReadValue(ushort id, MapiPropertyType type, MapiNamedProperty? name, bool isAttachment)
    {
        bool multi = PropertyDecoder.IsMultiValued(type);
        MapiPropertyType element = PropertyDecoder.ElementType(type);
        int fixedSize = PropertyDecoder.FixedSize(element);

        if (fixedSize > 0)
        {
            // [MS-OXTNEF]: PtypBoolean is a 16-bit value in TNEF; every scalar is padded to 4 bytes.
            int contentSize = element == MapiPropertyType.Boolean ? 2 : fixedSize;
            int count = 1;
            if (multi)
                count = CheckedCount(UInt32(), contentSize + Pad(contentSize));
            var elements = new ReadOnlyMemory<byte>[count];
            var raw = new byte[count * contentSize];
            for (int i = 0; i < count; i++)
            {
                int start = _pos;
                Take(contentSize).CopyTo(raw.AsSpan(i * contentSize));
                elements[i] = _memory.Slice(start, contentSize);
                SkipPadding(Pad(contentSize));
            }
            return new RawTnefProperty { Id = id, Type = type, Name = name, Raw = raw, Elements = elements };
        }

        switch (element)
        {
            case MapiPropertyType.String:
            case MapiPropertyType.String8:
            case MapiPropertyType.Binary:
            case MapiPropertyType.Object when !multi: // TNEF defines no multi-valued object type (found by fuzzing)
            {
                uint valueCount = UInt32();
                if (!multi && valueCount != 1)
                    throw Error($"The single-valued TNEF property 0x{id:X4}{(ushort)type:X4} declares {valueCount} values.");
                int count = CheckedCount(valueCount, 4);
                var elements = new ReadOnlyMemory<byte>[count];
                long total = 0;
                for (int i = 0; i < count; i++)
                {
                    uint size = UInt32();
                    CheckValueSize(id, type, size, isAttachment);
                    if (size > (uint)Remaining)
                        throw Error($"The TNEF property 0x{id:X4}{(ushort)type:X4} declares a {size}-byte value but only {Remaining} bytes remain.");
                    elements[i] = _memory.Slice(_pos, (int)size);
                    Skip((int)size);
                    SkipPadding(Pad((int)size));
                    total += size;
                }
                byte[] raw;
                if (count == 1)
                    raw = elements[0].ToArray();
                else
                {
                    raw = new byte[total];
                    int at = 0;
                    foreach (var e in elements) { e.Span.CopyTo(raw.AsSpan(at)); at += e.Length; }
                }
                return new RawTnefProperty
                {
                    Id = id, Type = type, Name = name, Raw = raw, Elements = elements,
                    ObjectContent = element == MapiPropertyType.Object && count > 0 ? elements[0] : default,
                };
            }
            default:
                // [MS-OXTNEF] 2.1.3.4 lists the types a TNEF stream can hold; for any other type the size of the value is
                // unknown, so the rest of the list cannot be read.
                throw Error($"The TNEF property 0x{id:X4}{(ushort)type:X4} has a type TNEF does not define, so its size is unknown.");
        }
    }

    private void CheckValueSize(ushort id, MapiPropertyType type, uint size, bool isAttachment)
    {
        bool attachmentData = isAttachment && id == PropIds.AttachData;
        long? max = attachmentData ? _options.MaxAttachmentBytes : _options.MaxPropertyBytes;
        if (max is long m && size > m)
            throw new MapiLimitExceededException(attachmentData ? MapiLimit.AttachmentBytes : MapiLimit.PropertyBytes, m, size,
                $"The TNEF property 0x{id:X4}{(ushort)type:X4} is {size} bytes, over the limit of {m}.", _path);
    }

    private int CheckedCount(uint count, int minBytesEach)
    {
        if (_options.MaxMultiValueElements is int max && count > (uint)max)
            throw new MapiLimitExceededException(MapiLimit.MultiValueElements, max, count,
                $"A TNEF property declares {count} values, over the limit of {max}.", _path);
        if (count > (uint)(Remaining / Math.Max(1, minBytesEach)))
            throw Error($"A TNEF property declares {count} values, more than its {Remaining} bytes can hold.");
        return (int)count;
    }

    private static int Pad(int size) => (4 - (size & 3)) & 3;

    private uint UInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
    private ushort UInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));

    private ReadOnlySpan<byte> Take(int n)
    {
        if (n < 0 || n > Remaining)
            throw Error($"The TNEF property data ends early: {n} bytes needed at offset {_pos}, {Remaining} remain.");
        var s = _span.Slice(_pos, n);
        _pos += n;
        return s;
    }

    // Padding at the very end of the data may be missing; the reader accepts that ([MS-OXTNEF] permits non-zero
    // padding, and a missing final pad loses no data).
    private void Skip(int n) => _pos += Math.Min(n, Remaining);

    /// <summary>Skips padding; padding is not data, but non-zero padding is reported (D-505, T2).</summary>
    private void SkipPadding(int n)
    {
        int k = Math.Min(n, Remaining);
        foreach (byte b in _span.Slice(_pos, k))
            if (b != 0)
            {
                if (_nonZeroPads++ == 0) _firstNonZeroPad = _pos;
                break;
            }
        _pos += k;
    }

    private MapiFormatException Error(string message) => new(message, _path);
}

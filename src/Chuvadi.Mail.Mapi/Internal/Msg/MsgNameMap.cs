using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Threading;
using Chuvadi.Internal.Cfb;

namespace Chuvadi.Mail.Mapi.Internal.Msg;

/// <summary>
/// The named property mapping storage "__nameid_version1.0" ([MS-OXMSG] 2.2.3), read once for the whole file:
/// the GUID stream, the entry stream and the string stream. Property id 0x8000 + n is the n-th entry.
/// </summary>
internal sealed class MsgNameMap
{
    private static readonly Guid PsMapi = new("00020328-0000-0000-C000-000000000046");
    private static readonly Guid PsPublicStrings = new("00020329-0000-0000-C000-000000000046");

    private readonly MapiNamedProperty?[] _names;

    public static MsgNameMap Empty { get; } = new(Array.Empty<MapiNamedProperty?>());

    private MsgNameMap(MapiNamedProperty?[] names) => _names = names;

    public MapiNamedProperty? Lookup(ushort id)
    {
        int index = id - 0x8000;
        return index >= 0 && index < _names.Length ? _names[index] : null;
    }

    public static MsgNameMap Read(CfbReader reader, MapiReaderOptions o, CancellationToken ct)
    {
        CfbEntry? storage = reader.Root.GetChild("__nameid_version1.0");
        if (storage is null || !storage.IsStorage)
            return Empty;
        string path = "/" + storage.Path;

        byte[] guids = ReadStream(reader, storage, "__substg1.0_00020102", o, ct);
        byte[] entries = ReadStream(reader, storage, "__substg1.0_00030102", o, ct);
        byte[] strings = ReadStream(reader, storage, "__substg1.0_00040102", o, ct);

        if (entries.Length % 8 != 0)
            throw new MapiFormatException($"The named-property entry stream is {entries.Length} bytes, not a whole number of 8-byte entries.", path);
        if (guids.Length % 16 != 0)
            throw new MapiFormatException($"The named-property GUID stream is {guids.Length} bytes, not a whole number of GUIDs.", path);
        int count = entries.Length / 8;
        if (o.MaxNamedProperties is int max && count > max)
            throw new MapiLimitExceededException(MapiLimit.NamedProperties, max, count,
                $"The file maps {count} named properties, over the limit of {max}.", path);

        var names = new MapiNamedProperty?[count];
        for (int i = 0; i < count; i++)
        {
            if ((i & 0xFF) == 0)
                ct.ThrowIfCancellationRequested();
            uint nameOrOffset = BinaryPrimitives.ReadUInt32LittleEndian(entries.AsSpan(8 * i));
            uint info = BinaryPrimitives.ReadUInt32LittleEndian(entries.AsSpan(8 * i + 4));
            // [MS-OXMSG] 2.2.3.1.2.1 and its example in 3.2.1.1.1: kind in bit 0, GUID index in bits 1-15,
            // property index in the high 16 bits.
            bool isString = (info & 1) != 0;
            int guidIndex = (int)((info >> 1) & 0x7FFF);
            Guid set;
            if (guidIndex == 1) set = PsMapi;
            else if (guidIndex == 2) set = PsPublicStrings;
            else if (guidIndex >= 3 && (guidIndex - 3) * 16 + 16 <= guids.Length) set = new Guid(guids.AsSpan((guidIndex - 3) * 16, 16));
            else throw new MapiFormatException($"Named property 0x{0x8000 + i:X4} names GUID index {guidIndex}, which the GUID stream does not hold.", path);

            if (!isString)
            {
                names[i] = new MapiNamedProperty(set, nameOrOffset, null);
                continue;
            }
            if ((long)nameOrOffset + 4 > strings.Length)
                throw new MapiFormatException($"Named property 0x{0x8000 + i:X4} points past the end of the string stream.", path);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(strings.AsSpan((int)nameOrOffset));
            if (nameOrOffset + 4L + length > strings.Length)
                throw new MapiFormatException($"Named property 0x{0x8000 + i:X4} has a name longer than the string stream.", path);
            var w = MapiValueWarnings.None;
            // The names are stored without a terminator ([MS-OXMSG] 2.2.3.1.3): read exactly.
            string text = PropertyDecoder.DecodeUnicode(strings.AsSpan((int)nameOrOffset + 4, (int)length), terminatorExpected: false, ref w);
            names[i] = new MapiNamedProperty(set, null, text);
        }
        return new MsgNameMap(names);
    }

    private static byte[] ReadStream(CfbReader reader, CfbEntry storage, string name, MapiReaderOptions o, CancellationToken ct)
    {
        CfbEntry? e = storage.GetChild(name);
        if (e is null || !e.IsStream)
            return Array.Empty<byte>();
        return CfbBoundary.Call(() => reader.ReadAll(e, o.MaxPropertyBytes, ct));
    }
}

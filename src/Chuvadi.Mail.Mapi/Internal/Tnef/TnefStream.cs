using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Threading;

namespace Chuvadi.Mail.Mapi.Internal.Tnef;

/// <summary>The attributes of one TNEF stream, split into message attributes and one group per attachment.</summary>
internal sealed class TnefStream
{
    public ushort Key { get; private init; }
    public List<MapiTnefAttribute> All { get; } = new();
    public List<MapiTnefAttribute> Message { get; } = new();
    public List<List<MapiTnefAttribute>> Attachments { get; } = new();
    public bool HasTrailingData { get; private set; }
    /// <summary>The offset of the first byte after the last complete attribute, when <see cref="HasTrailingData"/>.</summary>
    public long? TrailingDataOffset { get; private set; }

    private const int HeaderSize = 6;          // signature + key
    private const int AttributeOverhead = 11;  // level 1 + id 4 + length 4 + checksum 2

    /// <summary>
    /// Splits <paramref name="data"/> into attributes ([MS-OXTNEF] 2.1.3.2). Every length is checked against the
    /// bytes present before anything is sliced; slices share the input, nothing is copied.
    /// </summary>
    public static TnefStream Parse(ReadOnlyMemory<byte> data, ReadContext context, string path, CancellationToken ct)
    {
        MapiReaderOptions o = context.Options;
        ReadOnlySpan<byte> span = data.Span;
        if (span.Length < HeaderSize || BinaryPrimitives.ReadUInt32LittleEndian(span) != 0x223E9F78)
            throw new MapiFormatException("The input does not start with the TNEF signature.", path);

        var result = new TnefStream { Key = BinaryPrimitives.ReadUInt16LittleEndian(span[4..]) };
        List<MapiTnefAttribute>? currentAttachment = null;
        int pos = HeaderSize;

        while (pos < span.Length)
        {
            if ((result.All.Count & 0xFF) == 0)
                ct.ThrowIfCancellationRequested();

            int remaining = span.Length - pos;
            if (remaining < AttributeOverhead)
            {
                result.HasTrailingData = true; // too short to be an attribute (approved T8)
                result.TrailingDataOffset = pos;
                break;
            }

            byte level = span[pos];
            uint id = BinaryPrimitives.ReadUInt32LittleEndian(span[(pos + 1)..]);
            int length = BinaryPrimitives.ReadInt32LittleEndian(span[(pos + 5)..]);
            bool knownLevel = level is 0x01 or 0x02;

            if (length < 0 || (long)length + AttributeOverhead > remaining)
            {
                // An attribute that cannot fit: a real (known-level) attribute cut short is an error; anything else is
                // bytes after the stream (approved T8).
                if (knownLevel && remaining >= AttributeOverhead && IsKnownId(id))
                    throw new MapiFormatException(
                        $"The TNEF attribute 0x{id:X8} at offset {pos} declares {length} bytes but only {remaining - AttributeOverhead} follow.", path);
                result.HasTrailingData = true;
                result.TrailingDataOffset = pos;
                break;
            }

            if (o.MaxTnefAttributes is int maxCount && result.All.Count + 1 > maxCount)
                throw new MapiLimitExceededException(MapiLimit.TnefAttributes, maxCount, result.All.Count + 1,
                    $"The TNEF stream has more than {maxCount} attributes, over the limit.", path);
            if (o.MaxTnefAttributeBytes is long maxBytes && length > maxBytes)
                throw new MapiLimitExceededException(MapiLimit.TnefAttributeBytes, maxBytes, length,
                    $"The TNEF attribute 0x{id:X8} at offset {pos} is {length} bytes, over the limit of {maxBytes}.", path);

            ReadOnlyMemory<byte> attrData = data.Slice(pos + 9, length);
            ushort stored = BinaryPrimitives.ReadUInt16LittleEndian(span[(pos + 9 + length)..]);
            ushort computed = Checksum(attrData.Span);
            bool valid = stored == computed;
            var attribute = new MapiTnefAttribute((MapiTnefLevel)level, id, attrData, stored, valid, pos);

            // [MS-OXTNEF] 2.3.3.4: the reader SHOULD ignore the checksum of message-class attributes, because some
            // legacy writers wrote wrong ones. Their result is still reported on the attribute.
            bool exempt = id is TnefIds.MessageClass or TnefIds.OriginalMessageClass;
            if (!valid && o.VerifyTnefChecksums && !exempt)
                throw new MapiIntegrityException(
                    $"The TNEF attribute 0x{id:X8} at offset {pos} fails its checksum (stored 0x{stored:X4}, computed 0x{computed:X4}).", path);

            if (id == TnefIds.TnefVersion && level == 0x01)
            {
                if (length != 4 || BinaryPrimitives.ReadUInt32LittleEndian(attrData.Span) != TnefIds.RequiredVersion)
                    throw new MapiUnsupportedException(
                        "The TNEF stream has an attTnefVersion other than 0x00010000, which [MS-OXTNEF] 2.3.3.1 says a reader must reject.", path);
            }

            result.All.Add(attribute);
            if (level == 0x02)
            {
                if (id == TnefIds.AttachRendData)
                {
                    currentAttachment = new List<MapiTnefAttribute>();
                    result.Attachments.Add(currentAttachment);
                }
                if (currentAttachment is null)
                    throw new MapiFormatException(
                        $"The TNEF attachment attribute 0x{id:X8} at offset {pos} comes before any attAttachRendData, which must start each attachment.", path);
                currentAttachment.Add(attribute);
            }
            else
            {
                result.Message.Add(attribute); // message level, and unknown levels (kept, approved T7)
            }

            pos += AttributeOverhead + length;
        }
        return result;
    }

    internal static ushort Checksum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        foreach (byte b in data)
            sum += b;
        return (ushort)sum;
    }

    private static bool IsKnownId(uint id) => id switch
    {
        TnefIds.TnefVersion or TnefIds.OemCodepage or TnefIds.MessageClass or TnefIds.From or TnefIds.Subject
            or TnefIds.DateSent or TnefIds.DateRecd or TnefIds.MessageStatus or TnefIds.MessageId or TnefIds.Body
            or TnefIds.Priority or TnefIds.DateModified or TnefIds.MsgProps or TnefIds.RecipTable
            or TnefIds.OriginalMessageClass or TnefIds.Owner or TnefIds.SentFor or TnefIds.Delegate
            or TnefIds.DateStart or TnefIds.DateEnd or TnefIds.AidOwner or TnefIds.RequestRes
            or TnefIds.AttachData or TnefIds.AttachTitle or TnefIds.AttachMetaFile or TnefIds.AttachCreateDate
            or TnefIds.AttachModifyDate or TnefIds.AttachTransportFilename or TnefIds.AttachRendData
            or TnefIds.Attachment => true,
        _ => false,
    };
}

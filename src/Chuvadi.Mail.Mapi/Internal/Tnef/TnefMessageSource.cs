using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace Chuvadi.Mail.Mapi.Internal.Tnef;

/// <summary>A message read from a TNEF stream ([MS-OXTNEF]). The stream is held in memory; values are slices of it.</summary>
internal sealed class TnefMessageSource : MessageSource
{
    private readonly TnefStream _stream;
    private readonly MapiPropertyBag _properties;
    private readonly List<MapiPropertyBag> _recipients = new();
    private readonly List<AttachmentSource> _attachments = new();
    private readonly LegacyMessageValues _legacy;

    public override MapiFileFormat Format => MapiFileFormat.Tnef;
    public override MapiPropertyBag Properties => _properties;
    public override IReadOnlyList<MapiPropertyBag> RecipientBags => _recipients;
    public override IReadOnlyList<AttachmentSource> Attachments => _attachments;
    public override LegacyMessageValues? Legacy => _legacy;
    public override IReadOnlyList<MapiTnefAttribute>? TnefAttributes => _stream.All;
    public override ushort? TnefKey => _stream.Key;
    public override bool HasTrailingData => _stream.HasTrailingData;
    public override long? TrailingDataOffset => _stream.TrailingDataOffset;
    public override string Path { get; }

    public static TnefMessageSource Open(ReadOnlyMemory<byte> data, ReadContext context, string path, CancellationToken ct) =>
        new(data, context, path, ct);

    private TnefMessageSource(ReadOnlyMemory<byte> data, ReadContext context, string path, CancellationToken ct)
    {
        Path = path;
        MapiReaderOptions o = context.Options;
        _stream = TnefStream.Parse(data, context, path, ct);

        // Message properties: every attMsgProps attribute, in stream order (normally one).
        var rawMessage = new List<RawTnefProperty>();
        foreach (var a in _stream.Message)
            if (a.Id == TnefIds.MsgProps)
                rawMessage.AddRange(TnefPropertyList.Read(a.DataMemory, o, path, isAttachment: false, ct, Warnings));

        StringContext strings = ResolveStrings(_stream, rawMessage, o);
        _properties = Bag(rawMessage, strings, o, path);
        BagChecks.Duplicates(_properties, path, Warnings);
        if (_stream.TrailingDataOffset is long trailing)
            Warnings.Add(new MapiWarning(MapiWarningCode.TnefTrailingData, path, trailing,
                $"{data.Length - trailing} byte(s) follow the last complete TNEF attribute; they are not read (MapiMessage.TrailingDataOffset)."));

        foreach (var a in _stream.Message)
        {
            if (a.Id != TnefIds.RecipTable)
                continue;
            foreach (var row in TnefPropertyList.ReadRecipientTable(a.DataMemory, o, path, ct, Warnings))
            {
                if (o.MaxRecipients is int maxR && _recipients.Count + 1 > maxR)
                    throw new MapiLimitExceededException(MapiLimit.Recipients, maxR, _recipients.Count + 1,
                        $"The message has more than {maxR} recipients, over the limit.", path);
                _recipients.Add(Bag(row, strings, o, path));
                BagChecks.Duplicates(_recipients[^1], $"{path}recipient[{_recipients.Count - 1}]", Warnings);
            }
        }

        if (o.MaxAttachments is int maxA && _stream.Attachments.Count > maxA)
            throw new MapiLimitExceededException(MapiLimit.Attachments, maxA, _stream.Attachments.Count,
                $"The message has {_stream.Attachments.Count} attachments, over the limit of {maxA}.", path);
        context.CountAttachments(_stream.Attachments.Count, path);
        for (int i = 0; i < _stream.Attachments.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            _attachments.Add(new TnefAttachmentSource(_stream.Attachments[i], strings, o, $"{path}attachment[{i}]", ct, Warnings));
        }

        _legacy = LegacyValues(_stream.Message, strings, path, Warnings);
    }

    /// <summary>
    /// The code page for 8-bit strings, in [MS-OXTNEF] 2.3.3.2's order (approved B10): the outer MIME part's charset
    /// when the caller gives it (<see cref="MapiReaderOptions.TnefMimeCodePage"/>), then attOemCodepage if present and
    /// non-zero, then PidTagInternetCodepage, then the fallback. TNEF strings carry their terminator ([MS-OXTNEF]
    /// 2.1.3.4), which is removed (exactly one).
    /// </summary>
    private static StringContext ResolveStrings(TnefStream stream, List<RawTnefProperty> props, MapiReaderOptions o)
    {
        if (o.TnefMimeCodePage is int mime && CodePages.TryGet(mime) is System.Text.Encoding mimeEncoding)
            return new StringContext(mimeEncoding, codePageIsFallback: false, terminatorExpected: true);
        int? oem = null;
        foreach (var a in stream.Message)
            if (a.Id == TnefIds.OemCodepage && a.Length >= 4)
            {
                uint cp = BinaryPrimitives.ReadUInt32LittleEndian(a.Data);
                if (cp != 0 && cp <= int.MaxValue) oem = (int)cp;
                break;
            }
        int? internet = null;
        foreach (var p in props)
            if (p.Id == PropIds.InternetCodepage && p.Type == MapiPropertyType.Integer32 && p.Raw.Length >= 4)
            {
                internet = BinaryPrimitives.ReadInt32LittleEndian(p.Raw);
                break;
            }
        return StringContext.Resolve(oem, internet, o.FallbackCodePage, terminatorExpected: true);
    }

    internal static MapiPropertyBag Bag(List<RawTnefProperty> raw, StringContext strings, MapiReaderOptions o, string path)
    {
        var props = new MapiProperty[raw.Count];
        for (int i = 0; i < raw.Count; i++)
        {
            RawTnefProperty r = raw[i];
            props[i] = new MapiProperty(r.Id, r.Type, r.Name, 0, new InlineValueSource(r.Raw, strings, r.Elements));
        }
        return new MapiPropertyBag(props);
    }

    // ---- Legacy attributes (approved T2, T3): used only where the encapsulated properties lack the value ----------

    private static LegacyMessageValues LegacyValues(List<MapiTnefAttribute> attributes, StringContext strings, string path, List<MapiWarning> warnings)
    {
        MapiTnefAttribute? Find(uint id)
        {
            foreach (var a in attributes)
                if (a.Id == id) return a;
            return null;
        }

        MapiTnefAttribute? body = Find(TnefIds.Body);
        return new LegacyMessageValues
        {
            Subject = Find(TnefIds.Subject) is { } s ? String8(s.Data, strings) : null,
            MessageClass = Find(TnefIds.MessageClass) is { } mc ? MapMessageClass(String8(mc.Data, strings)) : null,
            StoredMessageClass = Find(TnefIds.MessageClass) is { } smc ? String8(smc.Data, strings) : null,
            From = Find(TnefIds.From) is { } f ? Checked(ParseTrp(f.Data, strings), f, "attFrom", path, warnings) : null,
            SentTime = Find(TnefIds.DateSent) is { } ds ? Checked(ParseDate(ds.Data), ds, "attDateSent", path, warnings) : null,
            ReceivedTime = Find(TnefIds.DateRecd) is { } dr ? Checked(ParseDate(dr.Data), dr, "attDateRecd", path, warnings) : null,
            LastModificationTime = Find(TnefIds.DateModified) is { } dm ? Checked(ParseDate(dm.Data), dm, "attDateModified", path, warnings) : null,
            // attPriority is 1 (high), 2 (normal) or 3 (low) ([MS-OXTNEF] 2.1.3.3.9); anything else is reported (T3).
            Importance = Find(TnefIds.Priority) is { } pr
                ? Checked(pr.Length >= 2
                    ? BinaryPrimitives.ReadUInt16LittleEndian(pr.Data) switch { 3 => MapiImportance.Low, 2 => MapiImportance.Normal, 1 => MapiImportance.High, _ => (MapiImportance?)null }
                    : null, pr, "attPriority", path, warnings)
                : null,
            Flags = Find(TnefIds.MessageStatus) is { } st ? Checked(st.Length >= 1 ? MapStatus(st.Data) : (MapiMessageFlags?)null, st, "attMessageStatus", path, warnings) : null,
            TextBody = body is null ? null : _ => String8(body.Data, strings),
        };
    }

    /// <summary>D-505, T3: an old-style attribute that is present but can't be read gives null, with a warning.</summary>
    internal static T? Checked<T>(T? value, MapiTnefAttribute attribute, string name, string path, List<MapiWarning> warnings)
    {
        if (value is null)
            warnings.Add(new MapiWarning(MapiWarningCode.LegacyValueUnreadable, path, attribute.Offset,
                $"The {name} attribute ({attribute.Length} bytes) can't be read as its type; its typed value is null and the attribute keeps the bytes."));
        return value;
    }

    internal static string String8(ReadOnlySpan<byte> data, StringContext strings)
    {
        var w = MapiValueWarnings.None;
        return PropertyDecoder.DecodeString8(data, strings.String8Encoding, terminatorExpected: true, ref w);
    }

    // [MS-OXTNEF] 2.3.3.4: legacy class names the reader MUST return as the newer value; a "Microsoft Mail v3.0 "
    // prefix is ignored for the match. Any other value is returned exactly as stored. The attribute keeps the original.
    private static string MapMessageClass(string stored)
    {
        string key = stored.StartsWith("Microsoft Mail v3.0 ", StringComparison.Ordinal) ? stored["Microsoft Mail v3.0 ".Length..] : stored;
        return key switch
        {
            "IPM.Microsoft Mail.Note" => "IPM.Note",
            "IPM.Microsoft Mail.Read Receipt" => "Report.IPM.Note.IPNRN",
            "IPM.Microsoft Mail.Non-Delivery" => "Report.IPM.Note.NDR",
            "IPM.Microsoft Schedule.MtgRespP" => "IPM.Schedule.Meeting.Resp.Pos",
            "IPM.Microsoft Schedule.MtgRespN" => "IPM.Schedule.Meeting.Resp.Neg",
            "IPM.Microsoft Schedule.MtgRespA" => "IPM.Schedule.Meeting.Resp.Tent",
            "IPM.Microsoft Schedule.MtgReq" => "IPM.Schedule.Meeting.Request",
            "IPM.Microsoft Schedule.MtgCncl" => "IPM.Schedule.Meeting.Canceled",
            _ => stored,
        };
    }

    // [MS-OXTNEF] 2.1.3.3.8: attribute bits mapped to PidTagMessageFlags; fmsModified is the inverse of
    // MSGFLAG_UNMODIFIED.
    private static MapiMessageFlags MapStatus(ReadOnlySpan<byte> data)
    {
        uint v = data.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(data) : data[0];
        var f = MapiMessageFlags.None;
        if ((v & 0x20) != 0) f |= MapiMessageFlags.Read;
        if ((v & 0x01) == 0) f |= MapiMessageFlags.Unmodified;
        if ((v & 0x04) != 0) f |= MapiMessageFlags.Submitted;
        if ((v & 0x02) != 0) f |= MapiMessageFlags.Unsent;
        if ((v & 0x80) != 0) f |= MapiMessageFlags.HasAttachments;
        return f;
    }

    /// <summary>
    /// A Date Time Record ([MS-OXTNEF] 2.1.3.3.4). The record has no time zone and the spec leaves the encoding to the
    /// writer; it is read as UTC (open point, to be checked against real files). A record that is not a valid date
    /// reads as null; the attribute keeps the bytes.
    /// </summary>
    internal static DateTimeOffset? ParseDate(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12)
            return null;
        int y = BinaryPrimitives.ReadUInt16LittleEndian(data);
        int mo = BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
        int d = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
        int h = BinaryPrimitives.ReadUInt16LittleEndian(data[6..]);
        int mi = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]);
        int s = BinaryPrimitives.ReadUInt16LittleEndian(data[10..]);
        if (y < 1 || y > 9999 || mo < 1 || mo > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo) || h > 23 || mi > 59 || s > 59)
            return null;
        return new DateTimeOffset(y, mo, d, h, mi, s, TimeSpan.Zero);
    }

    /// <summary>attFrom's TRP structure ([MS-OXTNEF] 2.1.3.3.3). A malformed structure reads as null; the attribute
    /// keeps the bytes.</summary>
    private static MapiAddress? ParseTrp(ReadOnlySpan<byte> data, StringContext strings)
    {
        if (data.Length < 8 || BinaryPrimitives.ReadUInt16LittleEndian(data) != 0x0004)
            return null;
        int nameLen = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
        int emailLen = BinaryPrimitives.ReadUInt16LittleEndian(data[6..]);
        if (8L + nameLen + emailLen > data.Length)
            return null;
        string name = String8(data.Slice(8, nameLen), strings);
        string email = String8(data.Slice(8 + nameLen, emailLen), strings);
        int colon = email.IndexOf(':');
        return colon < 0
            ? new MapiAddress(name, null, email, null)
            : new MapiAddress(name, email[..colon], email[(colon + 1)..], null);
    }
}

/// <summary>One attachment of a TNEF stream.</summary>
internal sealed class TnefAttachmentSource : AttachmentSource
{
    private readonly List<MapiTnefAttribute> _attributes;
    private readonly MapiPropertyBag _properties;
    private readonly LegacyAttachmentValues _legacy;
    private readonly MapiReaderOptions _options;
    private readonly ReadOnlyMemory<byte>? _data;          // by-value data or OLE object data (after the IID)
    private readonly ReadOnlyMemory<byte>? _embeddedTnef;  // an attached message's nested TNEF stream
    private readonly bool _dataIsStorage;                   // the object's interface id is IID_IStorage

    public override MapiPropertyBag Properties => _properties;
    public override LegacyAttachmentValues? Legacy => _legacy;
    public override IReadOnlyList<MapiTnefAttribute>? TnefAttributes => _attributes;
    public override string Path { get; }
    public override long? DataLength => _data?.Length;
    public override bool HasEmbeddedMessage => _embeddedTnef is not null;

    public TnefAttachmentSource(List<MapiTnefAttribute> attributes, StringContext strings, MapiReaderOptions o, string path, CancellationToken ct,
        List<MapiWarning> warnings)
    {
        _attributes = attributes;
        _options = o;
        Path = path;

        var raw = new List<RawTnefProperty>();
        foreach (var a in attributes)
            if (a.Id == TnefIds.Attachment)
                raw.AddRange(TnefPropertyList.Read(a.DataMemory, o, path, isAttachment: true, ct, warnings));
        _properties = TnefMessageSource.Bag(raw, strings, o, path);
        BagChecks.Duplicates(_properties, path, warnings);

        MapiTnefAttribute? Find(uint id)
        {
            foreach (var a in attributes)
                if (a.Id == id) return a;
            return null;
        }

        // PidTagAttachDataBinary or PidTagAttachDataObject from the encapsulated properties first (approved T2).
        foreach (var r in raw)
        {
            if (r.Id != PropIds.AttachData) continue;
            if (r.Type == MapiPropertyType.Binary)
            {
                _data = r.Elements[0];
                break;
            }
            if (r.Type == MapiPropertyType.Object && r.ObjectContent.Length >= 16)
            {
                var iid = new Guid(r.ObjectContent.Span[..16]);
                ReadOnlyMemory<byte> body = r.ObjectContent[16..];
                if (iid == ObjectIids.Message)
                    _embeddedTnef = body;
                else
                {
                    _data = body;
                    _dataIsStorage = iid == ObjectIids.Storage;
                }
                break;
            }
        }
        MapiTnefAttribute? attachData = Find(TnefIds.AttachData);
        if (_data is null && _embeddedTnef is null && attachData is not null)
        {
            if (o.MaxAttachmentBytes is long max && attachData.Length > max)
                throw new MapiLimitExceededException(MapiLimit.AttachmentBytes, max, attachData.Length,
                    $"The attachment's data is {attachData.Length} bytes, over the limit of {max}.", path);
            _data = attachData.DataMemory;
        }

        MapiTnefAttribute? rend = Find(TnefIds.AttachRendData);
        _legacy = new LegacyAttachmentValues
        {
            FileName = Find(TnefIds.AttachTitle) is { } t ? TnefMessageSource.String8(t.Data, strings) : null,
            CreationTime = Find(TnefIds.AttachCreateDate) is { } c ? TnefMessageSource.Checked(TnefMessageSource.ParseDate(c.Data), c, "attAttachCreateDate", path, warnings) : null,
            LastModificationTime = Find(TnefIds.AttachModifyDate) is { } m ? TnefMessageSource.Checked(TnefMessageSource.ParseDate(m.Data), m, "attAttachModifyDate", path, warnings) : null,
            RendAttachType = rend is { Length: >= 2 } ? BinaryPrimitives.ReadUInt16LittleEndian(rend.Data) : null,
            RenderingPosition = rend is { Length: >= 6 } ? BinaryPrimitives.ReadInt32LittleEndian(rend.Data[2..]) : null,
            HasData = _data is not null,
        };
    }

    public override byte[] ReadData(CancellationToken cancellationToken)
    {
        if (_data is not ReadOnlyMemory<byte> d)
            throw new InvalidOperationException("This attachment has no stored data.");
        if (_options.MaxAttachmentBytes is long max && d.Length > max)
            throw new MapiLimitExceededException(MapiLimit.AttachmentBytes, max, d.Length,
                $"The attachment's data is {d.Length} bytes, over the limit of {max}.", Path);
        cancellationToken.ThrowIfCancellationRequested();
        return d.ToArray();
    }

    public override IReadOnlyList<MapiStorageEntry>? OleStorageEntries(CancellationToken cancellationToken)
    {
        if (!_dataIsStorage || _data is not ReadOnlyMemory<byte> d)
            return null;
        // The object's bytes are a compound file ([MS-OXTNEF] 2.1.3.4, IID_IStorage), read in place with the same limits.
        var reader = Msg.CfbBoundary.Call(() => Chuvadi.Internal.Cfb.CfbReader.Open(d, Msg.CfbBoundary.Limits(_options), cancellationToken));
        return MapiStorageEntry.List(reader, reader.Root, _options, cancellationToken);
    }

    public override MessageSource OpenEmbedded(ReadContext context, int depth, CancellationToken cancellationToken)
    {
        if (_embeddedTnef is not ReadOnlyMemory<byte> nested)
            throw new InvalidOperationException("This attachment is not an embedded message.");
        return TnefMessageSource.Open(nested, context, Path + "/message/", cancellationToken);
    }
}

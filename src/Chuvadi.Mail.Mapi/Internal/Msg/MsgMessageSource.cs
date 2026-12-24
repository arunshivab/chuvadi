using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Chuvadi.Internal.Cfb;

namespace Chuvadi.Mail.Mapi.Internal.Msg;

/// <summary>A message read from an Outlook item file ([MS-OXMSG]) through the shared compound-file reader.</summary>
internal sealed class MsgMessageSource : MessageSource, IDisposable
{
    private const string RecipientPrefix = "__recip_version1.0_#";
    private const string AttachmentPrefix = "__attach_version1.0_#";
    internal const string ObjectStorage = "__substg1.0_3701000D";

    private const string NameMapStorage = "__nameid_version1.0";

    private readonly CfbReader _reader;
    private readonly bool _ownsReader;
    private readonly CfbEntry _storage;
    private readonly MapiReaderOptions _options;
    private readonly MsgProperties _props;
    private readonly List<MapiPropertyBag> _recipients = new();
    private readonly List<AttachmentSource> _attachments = new();

    public override MapiFileFormat Format => MapiFileFormat.Msg;
    public override MapiPropertyBag Properties => _props.Bag;
    public override IReadOnlyList<MapiPropertyBag> RecipientBags => _recipients;
    public override IReadOnlyList<AttachmentSource> Attachments => _attachments;
    public override string Path { get; }
    public override MsgHeaderValues? Header => _props.Header;
    public override int? NonZeroReservedCount => _nonZeroReserved;
    private readonly int _nonZeroReserved;

    public override IReadOnlyList<MapiStorageEntry>? StorageEntries(CancellationToken cancellationToken) =>
        MapiStorageEntry.List(_reader, _storage, _options, cancellationToken);

    /// <summary>Opens the top-level message. The reader is owned and disposed with the message.</summary>
    public static MsgMessageSource OpenTop(CfbReader reader, ReadContext context, CancellationToken ct)
    {
        try
        {
            MsgNameMap names = MsgNameMap.Read(reader, context.Options, ct);
            return new MsgMessageSource(reader, owns: true, reader.Root, MsgProperties.TopLevelHeader, names, context, ct);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    private MsgMessageSource(CfbReader reader, bool owns, CfbEntry storage, int headerSize, MsgNameMap names, ReadContext context, CancellationToken ct)
    {
        _reader = reader;
        _ownsReader = owns;
        _storage = storage;
        Path = "/" + storage.Path;
        MapiReaderOptions o = context.Options;
        _options = o;
        var reserved = new ReservedTally();
        _props = MsgProperties.Read(reader, storage, headerSize, inherited: null, names, o, isAttachment: false, Warnings, reserved, ct);
        BagChecks.Duplicates(_props.Bag, Path, Warnings);

        List<CfbEntry> recipients = Numbered(storage, RecipientPrefix);
        if (o.MaxRecipients is int maxR && recipients.Count > maxR)
            throw new MapiLimitExceededException(MapiLimit.Recipients, maxR, recipients.Count,
                $"The message has {recipients.Count} recipients, over the limit of {maxR}.", Path);
        foreach (var r in recipients)
        {
            ct.ThrowIfCancellationRequested();
            var rp = MsgProperties.Read(reader, r, MsgProperties.ObjectHeader, _props.Strings, names, o, isAttachment: false, Warnings, reserved, ct);
            BagChecks.Duplicates(rp.Bag, "/" + r.Path, Warnings);
            Unreferenced(r, rp.Referenced, null);
            _recipients.Add(rp.Bag);
        }

        List<CfbEntry> attachments = Numbered(storage, AttachmentPrefix);
        if (o.MaxAttachments is int maxA && attachments.Count > maxA)
            throw new MapiLimitExceededException(MapiLimit.Attachments, maxA, attachments.Count,
                $"The message has {attachments.Count} attachments, over the limit of {maxA}.", Path);
        context.CountAttachments(attachments.Count, Path);
        foreach (var a in attachments)
        {
            ct.ThrowIfCancellationRequested();
            var props = MsgProperties.Read(reader, a, MsgProperties.ObjectHeader, _props.Strings, names, o, isAttachment: true, Warnings, reserved, ct);
            BagChecks.Duplicates(props.Bag, "/" + a.Path, Warnings);
            // The attachment's data stream and object storage are modelled (ReadData, OpenEmbeddedMessage,
            // GetOleStorageEntries) even without an entry naming them.
            props.Referenced.Add("__substg1.0_37010102");
            props.Referenced.Add(ObjectStorage);
            Unreferenced(a, props.Referenced, null);
            _attachments.Add(new MsgAttachmentSource(reader, a, props.Bag, names, o));
        }

        // D-505, M1: anything else in the message's own storage; M2: the header's counts.
        var modelled = new HashSet<CfbEntry>(recipients);
        modelled.UnionWith(attachments);
        Unreferenced(storage, _props.Referenced, modelled, headerSize == MsgProperties.TopLevelHeader);
        _nonZeroReserved = reserved.Count;
        if (_props.Header is MsgHeaderValues h)
        {
            if (h.RecipientCount != (uint)recipients.Count)
                Warnings.Add(new MapiWarning(MapiWarningCode.CountMismatch, Path, null,
                    $"The header gives {h.RecipientCount} recipient(s); {recipients.Count} recipient storage(s) were found."));
            if (h.AttachmentCount != (uint)attachments.Count)
                Warnings.Add(new MapiWarning(MapiWarningCode.CountMismatch, Path, null,
                    $"The header gives {h.AttachmentCount} attachment(s); {attachments.Count} attachment storage(s) were found."));
        }
    }

    /// <summary>D-505, M1: children of <paramref name="storage"/> that no entry names and the model doesn't use.</summary>
    private void Unreferenced(CfbEntry storage, HashSet<string> referenced, HashSet<CfbEntry>? modelled, bool isTop = false)
    {
        foreach (var c in storage.Children)
        {
            if (referenced.Contains(c.Name) || (modelled is not null && modelled.Contains(c)))
                continue;
            if (isTop && c.IsStorage && string.Equals(c.Name, NameMapStorage, StringComparison.OrdinalIgnoreCase))
                continue; // the named-property map ([MS-OXMSG] 2.2.3), read by MsgNameMap
            Warnings.Add(new MapiWarning(MapiWarningCode.UnreferencedEntry, "/" + c.Path, null,
                $"The {(c.IsStorage ? "storage" : "stream")} {c.Name} is named by no property entry and is not read; MapiMessage.GetStorageEntries lists it."));
        }
    }

    internal static MsgMessageSource OpenEmbedded(CfbReader reader, CfbEntry storage, MsgNameMap names, ReadContext context, CancellationToken ct) =>
        new(reader, owns: false, storage, MsgProperties.EmbeddedHeader, names, context, ct);

    /// <summary>Children named prefix + 8 hex digits, in the order of their numbers. Other names are not objects.</summary>
    private static List<CfbEntry> Numbered(CfbEntry storage, string prefix)
    {
        var found = new List<(uint N, CfbEntry E)>();
        foreach (var c in storage.Children)
        {
            if (!c.IsStorage || c.Name.Length != prefix.Length + 8 || !c.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;
            if (uint.TryParse(c.Name.AsSpan(prefix.Length), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint n))
                found.Add((n, c));
        }
        found.Sort((a, b) => a.N.CompareTo(b.N));
        var result = new List<CfbEntry>(found.Count);
        foreach (var f in found) result.Add(f.E);
        return result;
    }

    public void Dispose()
    {
        if (_ownsReader)
            _reader.Dispose();
    }
}

/// <summary>One attachment storage of a .msg file.</summary>
internal sealed class MsgAttachmentSource : AttachmentSource
{
    private readonly CfbReader _reader;
    private readonly CfbEntry _storage;
    private readonly MapiPropertyBag _properties;
    private readonly MsgNameMap _names;
    private readonly MapiReaderOptions _options;
    private readonly CfbEntry? _data;       // __substg1.0_37010102
    private readonly CfbEntry? _object;     // __substg1.0_3701000D (embedded message or custom storage)

    public override MapiPropertyBag Properties => _properties;
    public override string Path => "/" + _storage.Path;
    public override long? DataLength => _data?.Size;
    public override bool HasEmbeddedMessage =>
        _object is not null && BagValues.Int32(_properties, PropIds.AttachMethod, default) == 5;

    public MsgAttachmentSource(CfbReader reader, CfbEntry storage, MapiPropertyBag properties, MsgNameMap names, MapiReaderOptions o)
    {
        _reader = reader;
        _storage = storage;
        _properties = properties;
        _names = names;
        _options = o;
        _data = storage.GetChild("__substg1.0_37010102") is { IsStream: true } d ? d : null;
        _object = storage.GetChild(MsgMessageSource.ObjectStorage) is { IsStorage: true } s ? s : null;
    }

    public override byte[] ReadData(CancellationToken cancellationToken)
    {
        if (_data is null)
            throw new InvalidOperationException("This attachment has no stored data.");
        return MsgStreamSource.Read(_reader, _data, _options.MaxAttachmentBytes, MapiLimit.AttachmentBytes, cancellationToken);
    }

    public override MessageSource OpenEmbedded(ReadContext context, int depth, CancellationToken cancellationToken)
    {
        if (_object is null)
            throw new InvalidOperationException("This attachment is not an embedded message.");
        return MsgMessageSource.OpenEmbedded(_reader, _object, _names, context, cancellationToken);
    }

    public override IReadOnlyList<MapiStorageEntry>? OleStorageEntries(CancellationToken cancellationToken)
    {
        if (_object is null || HasEmbeddedMessage)
            return null;
        return MapiStorageEntry.List(_reader, _object, _options, cancellationToken);
    }
}

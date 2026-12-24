using System;
using System.Collections.Generic;
using System.Threading;

namespace Chuvadi.Mail.Mapi.Internal;

/// <summary>State shared by a message and every message nested in it.</summary>
internal sealed class ReadContext
{
    public MapiReaderOptions Options { get; }
    public object Gate { get; } = new();
    private int _totalAttachments;

    public ReadContext(MapiReaderOptions options) => Options = options;

    /// <summary>Counts attachments across the whole tree against <see cref="MapiReaderOptions.MaxTotalAttachments"/>.</summary>
    public void CountAttachments(int count, string? storagePath)
    {
        lock (Gate)
        {
            _totalAttachments += count;
            if (Options.MaxTotalAttachments is int max && _totalAttachments > max)
                throw new MapiLimitExceededException(MapiLimit.TotalAttachments, max, _totalAttachments,
                    $"The message and the messages nested in it have {_totalAttachments} attachments, over the limit of {max}.", storagePath);
        }
    }

    public void CheckNesting(int depth, string? storagePath)
    {
        if (Options.MaxNestingDepth is int max && depth > max)
            throw new MapiLimitExceededException(MapiLimit.NestingDepth, max, depth,
                $"An embedded message is nested {depth} levels deep, over the limit of {max}.", storagePath);
    }
}

/// <summary>Values a container holds outside its property lists (TNEF legacy attributes), used only when the
/// properties lack them (approved T2 and T3). Null members mean "not stored".</summary>
internal sealed class LegacyMessageValues
{
    public string? Subject { get; init; }
    public string? MessageClass { get; init; }
    /// <summary>attMessageClass as stored, before [MS-OXTNEF] 2.3.3.4's mapping.</summary>
    public string? StoredMessageClass { get; init; }
    public MapiAddress? From { get; init; }
    public DateTimeOffset? SentTime { get; init; }
    public DateTimeOffset? ReceivedTime { get; init; }
    public DateTimeOffset? LastModificationTime { get; init; }
    public MapiImportance? Importance { get; init; }
    public MapiMessageFlags? Flags { get; init; }
    public Func<CancellationToken, string?>? TextBody { get; init; }
}

internal sealed class LegacyAttachmentValues
{
    public string? FileName { get; init; }
    public DateTimeOffset? CreationTime { get; init; }
    public DateTimeOffset? LastModificationTime { get; init; }
    public int? RenderingPosition { get; init; }
    /// <summary>attAttachRendData AttachType: 1 file, 2 OLE.</summary>
    public int? RendAttachType { get; init; }
    public bool HasData { get; init; }
}

/// <summary>A container's view of one message.</summary>
internal abstract class MessageSource
{
    public abstract MapiFileFormat Format { get; }
    public abstract MapiPropertyBag Properties { get; }
    public abstract IReadOnlyList<MapiPropertyBag> RecipientBags { get; }
    public abstract IReadOnlyList<AttachmentSource> Attachments { get; }
    public virtual LegacyMessageValues? Legacy => null;
    public virtual IReadOnlyList<MapiTnefAttribute>? TnefAttributes => null;
    public virtual ushort? TnefKey => null;
    public virtual bool HasTrailingData => false;
    /// <summary>TNEF: the offset of the first byte after the last complete attribute, when there is one.</summary>
    public virtual long? TrailingDataOffset => null;
    /// <summary>The storage path of this message inside the file ("/" for the top message).</summary>
    public abstract string Path { get; }
    /// <summary>.msg: the header's recipient and attachment fields.</summary>
    public virtual Msg.MsgHeaderValues? Header => null;
    /// <summary>.msg: headers plus entries with non-zero reserved bytes (D-518, Q1).</summary>
    public virtual int? NonZeroReservedCount => null;
    /// <summary>.msg: every entry of the message's own storage.</summary>
    public virtual IReadOnlyList<MapiStorageEntry>? StorageEntries(CancellationToken cancellationToken) => null;
    /// <summary>What the container read but has no slot for, or read with a loss (D-505). Filled while opening.</summary>
    public List<MapiWarning> Warnings { get; } = new();
}

/// <summary>Checks shared by both containers (D-505).</summary>
internal static class BagChecks
{
    /// <summary>M5: a property id that appears more than once in one object.</summary>
    public static void Duplicates(MapiPropertyBag bag, string path, List<MapiWarning> warnings)
    {
        var seen = new Dictionary<ushort, List<MapiPropertyType>>();
        foreach (var p in bag)
        {
            if (!seen.TryGetValue(p.Id, out var types))
                seen[p.Id] = types = new List<MapiPropertyType>();
            types.Add(p.Type);
        }
        foreach (var kv in seen)
            if (kv.Value.Count > 1)
                warnings.Add(new MapiWarning(MapiWarningCode.DuplicateProperty, path, null,
                    $"Property id 0x{kv.Key:X4} appears {kv.Value.Count} times (types {string.Join(", ", kv.Value.ConvertAll(t => "0x" + ((ushort)t).ToString("X4")))}); typed members use the first, and every one is in the property bag."));
    }
}

/// <summary>A container's view of one attachment.</summary>
internal abstract class AttachmentSource
{
    public abstract MapiPropertyBag Properties { get; }
    public virtual LegacyAttachmentValues? Legacy => null;
    public virtual IReadOnlyList<MapiTnefAttribute>? TnefAttributes => null;
    public abstract string Path { get; }

    /// <summary>The length of the stored data, without reading it; null if there is none.</summary>
    public abstract long? DataLength { get; }

    /// <summary>The attachment's data bytes (by-value data, or the stored bytes of an OLE object), bounded by
    /// <see cref="MapiReaderOptions.MaxAttachmentBytes"/>.</summary>
    public abstract byte[] ReadData(CancellationToken cancellationToken);

    /// <summary>True when the stored data holds an attached message.</summary>
    public abstract bool HasEmbeddedMessage { get; }

    /// <summary>Opens the attached message, one level deeper.</summary>
    public abstract MessageSource OpenEmbedded(ReadContext context, int depth, CancellationToken cancellationToken);

    /// <summary>For an OLE storage object, its entries; null when the attachment holds no storage.</summary>
    public virtual IReadOnlyList<MapiStorageEntry>? OleStorageEntries(CancellationToken cancellationToken) => null;
}

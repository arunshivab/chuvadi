using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Chuvadi.Mail.Mapi.Internal;

namespace Chuvadi.Mail.Mapi;

/// <summary>
/// One attachment of a message. Names and types are exactly as stored: they are never cleaned or rewritten.
/// <see cref="FileNameWarnings"/> says what is worth showing to a user about the name. The data is read only when
/// asked for, and only into memory.
/// </summary>
public sealed class MapiAttachment
{
    private readonly MapiMessage _owner;
    private readonly AttachmentSource _source;

    internal MapiAttachment(MapiMessage owner, AttachmentSource source, int index, CancellationToken ct)
    {
        _owner = owner;
        _source = source;
        Index = index;
        MapiPropertyBag p = source.Properties;
        LegacyAttachmentValues? legacy = source.Legacy;

        FileName = BagValues.String(p, PropIds.AttachLongFilename, ct) ?? legacy?.FileName;
        ShortFileName = BagValues.String(p, PropIds.AttachFilename, ct);
        DisplayName = BagValues.String(p, PropIds.DisplayName, ct);
        Extension = BagValues.String(p, PropIds.AttachExtension, ct);
        MimeType = BagValues.String(p, PropIds.AttachMimeTag, ct);
        ContentId = BagValues.String(p, PropIds.AttachContentId, ct);
        ContentLocation = BagValues.String(p, PropIds.AttachContentLocation, ct);
        IsHidden = BagValues.Boolean(p, PropIds.AttachmentHidden, ct) ?? false;
        RenderingPosition = BagValues.Int32(p, PropIds.RenderingPosition, ct) ?? legacy?.RenderingPosition;
        CreationTime = BagValues.Time(p, PropIds.CreationTime, ct) ?? legacy?.CreationTime;
        LastModificationTime = BagValues.Time(p, PropIds.LastModificationTime, ct) ?? legacy?.LastModificationTime;
        DeclaredSize = BagValues.Int32(p, PropIds.AttachSize, ct);

        int? method = BagValues.Int32(p, PropIds.AttachMethod, ct);
        Kind = method switch
        {
            0 => MapiAttachmentKind.None,
            1 => MapiAttachmentKind.ByValue,
            2 or 4 or 7 => MapiAttachmentKind.ByReference,
            5 => MapiAttachmentKind.EmbeddedMessage,
            6 => MapiAttachmentKind.OleStorage,
            null => KindWithoutMethod(source, legacy),
            _ => MapiAttachmentKind.Unknown,
        };
        if (Kind == MapiAttachmentKind.ByReference)
            ReferencePath = BagValues.String(p, PropIds.AttachLongPathname, ct) ?? BagValues.String(p, PropIds.AttachPathname, ct);

        StoredMethod = method;
        FileNameWarnings = FileNameChecks.Check(FileName, ShortFileName, MimeType, DisplayName);
    }

    // With no PidTagAttachMethod (legacy TNEF): the stored data and attAttachRendData decide ([MS-OXTNEF] 2.1.3.3.15).
    private static MapiAttachmentKind KindWithoutMethod(AttachmentSource source, LegacyAttachmentValues? legacy)
    {
        if (source.HasEmbeddedMessage) return MapiAttachmentKind.EmbeddedMessage;
        if (legacy?.RendAttachType == 2) return MapiAttachmentKind.OleStorage;
        if (source.DataLength is not null) return MapiAttachmentKind.ByValue;
        return MapiAttachmentKind.None;
    }

    public int Index { get; }
    public MapiAttachmentKind Kind { get; }
    /// <summary>PidTagAttachLongFilename (for legacy TNEF, attAttachTitle), exactly as stored.</summary>
    public string? FileName { get; }
    /// <summary>PidTagAttachFilename (the 8.3 name), exactly as stored.</summary>
    public string? ShortFileName { get; }
    public string? DisplayName { get; }
    /// <summary>PidTagAttachMethod as stored (for <see cref="MapiWarningCode.TypedValueOutOfRange"/>).</summary>
    internal int? StoredMethod { get; }
    public string? Extension { get; }
    /// <summary>PidTagAttachMimeTag, exactly as stored (never guessed from the name or the data).</summary>
    public string? MimeType { get; }
    public string? ContentId { get; }
    public string? ContentLocation { get; }
    /// <summary>For a by-reference attachment, the stored path or URL. It is never opened.</summary>
    public string? ReferencePath { get; }
    public bool IsHidden { get; }
    public int? RenderingPosition { get; }
    public DateTimeOffset? CreationTime { get; }
    public DateTimeOffset? LastModificationTime { get; }
    /// <summary>PidTagAttachSize: the size the file declares (which covers more than the data).</summary>
    public long? DeclaredSize { get; }
    /// <summary>The length of the stored data, as found in the file; null if there is none.</summary>
    public long? DataLength => _source.DataLength;
    public MapiFileNameWarnings FileNameWarnings { get; }
    public MapiPropertyBag Properties => _source.Properties;
    /// <summary>For a TNEF stream, this attachment's attributes exactly as stored; null for a .msg file.</summary>
    public IReadOnlyList<MapiTnefAttribute>? TnefAttributes => _source.TnefAttributes;

    /// <summary>The data bytes, exactly as stored. For an OLE object these are the object's stored bytes.</summary>
    public byte[] ReadAllBytes(CancellationToken cancellationToken = default)
    {
        _owner.ThrowIfDisposed();
        if (Kind == MapiAttachmentKind.EmbeddedMessage)
            throw new InvalidOperationException("This attachment is an embedded message; open it with OpenEmbeddedMessage.");
        if (_source.DataLength is null)
            throw new InvalidOperationException("This attachment has no stored data" + (Kind == MapiAttachmentKind.ByReference ? " (it is a reference: see ReferencePath)." : "."));
        return _source.ReadData(cancellationToken);
    }

    /// <summary>A read-only stream over the data bytes.</summary>
    public Stream OpenRead(CancellationToken cancellationToken = default) =>
        new MemoryStream(ReadAllBytes(cancellationToken), writable: false);

    /// <summary>Copies the data bytes to <paramref name="destination"/>.</summary>
    public void CopyTo(Stream destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        byte[] data = ReadAllBytes(cancellationToken);
        const int chunk = 81920;
        for (int i = 0; i < data.Length; i += chunk)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destination.Write(data, i, Math.Min(chunk, data.Length - i));
        }
    }

    /// <summary>
    /// For an OLE object attachment (<see cref="MapiAttachmentKind.OleStorage"/>) stored as a compound storage, every
    /// storage and stream inside it, depth first. Names exactly as stored; stream data is read only when asked for.
    /// </summary>
    public IReadOnlyList<MapiStorageEntry> GetOleStorageEntries(CancellationToken cancellationToken = default)
    {
        _owner.ThrowIfDisposed();
        if (Kind != MapiAttachmentKind.OleStorage)
            throw new InvalidOperationException("This attachment is not an OLE object.");
        return _source.OleStorageEntries(cancellationToken)
            ?? throw new InvalidOperationException("This OLE object is not stored as a compound storage; read it with ReadAllBytes.");
    }

    /// <summary>Opens the attached message, within <see cref="MapiReaderOptions.MaxNestingDepth"/>. The child is
    /// disposed with this message.</summary>
    public MapiMessage OpenEmbeddedMessage(CancellationToken cancellationToken = default)
    {
        _owner.ThrowIfDisposed();
        if (Kind != MapiAttachmentKind.EmbeddedMessage || !_source.HasEmbeddedMessage)
            throw new InvalidOperationException("This attachment is not an embedded message.");
        return _owner.OpenChild(_source, cancellationToken);
    }

    public override string ToString() => FileName ?? ShortFileName ?? DisplayName ?? $"attachment {Index}";
}

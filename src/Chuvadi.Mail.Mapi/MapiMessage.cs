using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Chuvadi.Mail.Mapi.Internal;
using Chuvadi.Mail.Mapi.Internal.Tnef;

namespace Chuvadi.Mail.Mapi;

/// <summary>
/// A stored mail message read from an Outlook item file (.msg, .oft) or a TNEF stream (winmail.dat). Read-only.
///
/// <para>The common properties, recipients and the attachment list are read when the message is opened, within the
/// limits of <see cref="MapiReaderOptions"/>. Bodies and attachment data are read when asked for. Every value is
/// returned exactly as stored; nothing is cleaned, trimmed or sanitised. An HTML body in particular must go through
/// an HTML sanitiser before it is shown.</para>
///
/// <para>Nothing is fetched or opened: no network, no links, no referenced files, no disk access except reading the
/// path given to <see cref="Open(string, MapiReaderOptions?, CancellationToken)"/>.</para>
/// </summary>
public sealed class MapiMessage : IDisposable
{
    private static readonly byte[] TnefSignature = { 0x78, 0x9F, 0x3E, 0x22 };
    private static readonly byte[] CfbSignature = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };

    private readonly MessageSource _source;
    private readonly ReadContext _context;
    private readonly MapiMessage? _parent;
    private readonly List<MapiMessage> _children = new();
    private bool _disposed;

    // ---- Opening ------------------------------------------------------------------------------------------------

    /// <summary>Reads a message from bytes in memory. The array is not copied; do not change it while the message is open.</summary>
    public static MapiMessage Open(byte[] data, MapiReaderOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Open(new ReadOnlyMemory<byte>(data), options, cancellationToken);
    }

    /// <summary>Reads a message from bytes in memory. The memory is not copied; do not change it while the message is open.</summary>
    public static MapiMessage Open(ReadOnlyMemory<byte> data, MapiReaderOptions? options = null, CancellationToken cancellationToken = default)
    {
        var context = new ReadContext((options ?? new MapiReaderOptions()).Clone());
        InputBuffer.CheckSize(data.Length, context.Options);
        return new MapiMessage(OpenSource(data, context, cancellationToken), context, null, 0, cancellationToken);
    }

    /// <summary>
    /// Reads a message from a stream, from its current position. A seekable stream holding a .msg file is read in place
    /// as values are asked for, so it must stay open, unchanged, until the message is disposed (the message does not
    /// dispose it). A TNEF stream, or any non-seekable stream, is read once into memory, up to
    /// <see cref="MapiReaderOptions.MaxInputBytes"/>.
    /// </summary>
    public static MapiMessage Open(Stream stream, MapiReaderOptions? options = null, CancellationToken cancellationToken = default) =>
        Open(stream, ownsStream: false, options, cancellationToken);

    /// <summary>Reads a message from a file, opened read-only and shared for reading. A .msg file stays open until the
    /// message is disposed; a TNEF file is read into memory and closed at once.</summary>
    public static MapiMessage Open(string path, MapiReaderOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.RandomAccess);
        try
        {
            return Open(fs, ownsStream: true, options, cancellationToken);
        }
        catch
        {
            fs.Dispose();
            throw;
        }
    }

    private static MapiMessage Open(Stream stream, bool ownsStream, MapiReaderOptions? options, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var context = new ReadContext((options ?? new MapiReaderOptions()).Clone());
        if (stream.CanSeek && stream.CanRead)
        {
            long start = stream.Position;
            Span<byte> head = stackalloc byte[8];
            int n = stream.ReadAtLeast(head, 8, throwOnEndOfStream: false);
            stream.Position = start;
            if (n == 8 && head.SequenceEqual(CfbSignature))
            {
                InputBuffer.CheckSize(stream.Length - start, context.Options);
                Stream input = start == 0 ? stream : new OffsetStream(stream, start);
                var reader = Internal.Msg.CfbBoundary.Call(() =>
                    Chuvadi.Internal.Cfb.CfbReader.Open(input, Internal.Msg.CfbBoundary.Limits(context.Options), leaveOpen: !ownsStream, ct));
                var source = Internal.Msg.MsgMessageSource.OpenTop(reader, context, ct);
                try
                {
                    return new MapiMessage(source, context, null, 0, ct);
                }
                catch
                {
                    source.Dispose();
                    throw;
                }
            }
        }
        byte[] data = InputBuffer.ReadAll(stream, context.Options, ct);
        if (ownsStream)
            stream.Dispose();
        return new MapiMessage(OpenSource(data, context, ct), context, null, 0, ct);
    }

    /// <summary>True if <paramref name="firstBytes"/> starts with the TNEF signature (0x223E9F78). A sniff only.</summary>
    public static bool IsTnef(ReadOnlySpan<byte> firstBytes) => firstBytes.StartsWith(TnefSignature);

    /// <summary>
    /// True if <paramref name="data"/> is a compound file whose root holds a __properties_version1.0 stream, that is,
    /// an Outlook item file (.msg, .oft). The compound-file structure is read (with the default limits) to answer;
    /// no property is decoded. A file this returns true for can still fail to open if its properties are damaged.
    /// </summary>
    public static bool IsMsg(ReadOnlySpan<byte> data)
    {
        if (!data.StartsWith(CfbSignature))
            return false;
        try
        {
            using var reader = Chuvadi.Internal.Cfb.CfbReader.Open(data.ToArray(), Internal.Msg.CfbBoundary.Limits(new MapiReaderOptions()));
            return reader.Root.GetChild("__properties_version1.0") is { IsStream: true };
        }
        catch (Chuvadi.Internal.Cfb.CfbFormatException)
        {
            return false;
        }
    }

    private static MessageSource OpenSource(ReadOnlyMemory<byte> data, ReadContext context, CancellationToken ct)
    {
        ReadOnlySpan<byte> span = data.Span;
        if (span.StartsWith(TnefSignature))
            return Internal.Tnef.TnefMessageSource.Open(data, context, "/", ct);
        if (span.StartsWith(CfbSignature))
        {
            var reader = Internal.Msg.CfbBoundary.Call(() =>
                Chuvadi.Internal.Cfb.CfbReader.Open(data, Internal.Msg.CfbBoundary.Limits(context.Options), ct));
            return Internal.Msg.MsgMessageSource.OpenTop(reader, context, ct);
        }
        throw new MapiFormatException("The input is neither a TNEF stream nor a compound file (.msg).");
    }

    private MapiMessage(MessageSource source, ReadContext context, MapiMessage? parent, int depth, CancellationToken ct)
    {
        try
        {
            _source = source;
            _context = context;
            _parent = parent;
            Depth = depth;
            Init(source, ct, out var recipients, out var attachments);
            Recipients = recipients;
            Attachments = attachments;
        }
        catch
        {
            if (parent is null && source is IDisposable d)
                d.Dispose();
            throw;
        }
    }

    private void Init(MessageSource source, CancellationToken ct, out MapiRecipient[] recipientsOut, out MapiAttachment[] attachmentsOut)
    {
        MapiPropertyBag p = source.Properties;
        LegacyMessageValues? legacy = source.Legacy;
        ct.ThrowIfCancellationRequested();

        var warnings = new List<MapiWarning>(source.Warnings);
        string? storedClass = BagValues.String(p, PropIds.MessageClass, ct);
        MessageClass = storedClass ?? legacy?.MessageClass;
        // D-505, T4: the approved [MS-OXTNEF] 2.3.3.4 mapping changes the typed value; say so.
        if (storedClass is null && legacy?.StoredMessageClass is string oldClass && !string.Equals(oldClass, legacy.MessageClass, StringComparison.Ordinal))
            warnings.Add(new MapiWarning(MapiWarningCode.LegacyClassMapped, source.Path, null,
                $"MessageClass is \"{legacy.MessageClass}\", the newer name for the stored attMessageClass \"{oldClass}\"."));
        Warnings = warnings;
        Subject = BagValues.String(p, PropIds.Subject, ct) ?? legacy?.Subject;
        SubjectPrefix = BagValues.String(p, PropIds.SubjectPrefix, ct);
        NormalizedSubject = BagValues.String(p, PropIds.NormalizedSubject, ct);
        From = Address(p, PropIds.SenderName, PropIds.SenderAddressType, PropIds.SenderEmailAddress, PropIds.SenderSmtpAddress, ct) ?? legacy?.From;
        SentRepresenting = Address(p, PropIds.SentRepresentingName, PropIds.SentRepresentingAddressType,
            PropIds.SentRepresentingEmailAddress, PropIds.SentRepresentingSmtpAddress, ct);
        // D-518 (Q3): exactly as stored, a writer's trailing NUL included; TypedValueTrailingNul says so.
        DisplayTo = BagValues.String(p, PropIds.DisplayTo, ct);
        DisplayCc = BagValues.String(p, PropIds.DisplayCc, ct);
        DisplayBcc = BagValues.String(p, PropIds.DisplayBcc, ct);
        SentTime = BagValues.Time(p, PropIds.ClientSubmitTime, ct) ?? legacy?.SentTime;
        ReceivedTime = BagValues.Time(p, PropIds.MessageDeliveryTime, ct) ?? legacy?.ReceivedTime;
        CreationTime = BagValues.Time(p, PropIds.CreationTime, ct);
        LastModificationTime = BagValues.Time(p, PropIds.LastModificationTime, ct) ?? legacy?.LastModificationTime;
        InternetMessageId = BagValues.String(p, PropIds.InternetMessageId, ct);
        InReplyTo = BagValues.String(p, PropIds.InReplyToId, ct);
        TransportMessageHeaders = BagValues.String(p, PropIds.TransportMessageHeaders, ct);
        foreach (var (member, value) in new (string, string?)[]
                 {
                     ("MessageClass", MessageClass), ("Subject", Subject), ("SubjectPrefix", SubjectPrefix),
                     ("NormalizedSubject", NormalizedSubject), ("DisplayTo", DisplayTo), ("DisplayCc", DisplayCc),
                     ("DisplayBcc", DisplayBcc), ("InternetMessageId", InternetMessageId), ("InReplyTo", InReplyTo),
                     ("TransportMessageHeaders", TransportMessageHeaders),
                 })
            TrailingNul(warnings, source.Path, member, value);
        TrailingNul(warnings, source.Path, "From", From);
        TrailingNul(warnings, source.Path, "SentRepresenting", SentRepresenting);
        // D-529 (Q4 (a), the r4 check's O-1): the old-style "on behalf of" attributes stay raw; say so when nothing typed holds it.
        if (SentRepresenting is null && source.TnefAttributes is { } tnefAttributes)
            foreach (var g in tnefAttributes.Where(a => a.Level == MapiTnefLevel.Message && a.Id is TnefIds.Owner or TnefIds.SentFor)
                                            .GroupBy(a => a.Id).OrderBy(g => g.Key))
                warnings.Add(new MapiWarning(MapiWarningCode.LegacyAttributeNotMapped, source.Path, g.First().Offset,
                    $"{(g.Key == TnefIds.Owner ? "attOwner" : "attSentFor")} ({g.First().Length} bytes{(g.Count() > 1 ? $", {g.Count()} times" : "")}) "
                    + "is kept raw in TnefAttributes and not mapped to SentRepresenting, which is null."));
        // D-511, MP-03: a stored value outside the enum reads null, and says so.
        void OutOfRange(string member, ushort id, int stored, string what) =>
            warnings.Add(new MapiWarning(MapiWarningCode.TypedValueOutOfRange, source.Path, null,
                $"{member} is {what}: the stored property 0x{id:X4} is {stored}, which the spec doesn't define. Properties keeps it."));
        int? storedImportance = BagValues.Int32(p, PropIds.Importance, ct);
        Importance = storedImportance is int imp
            ? (imp is >= 0 and <= 2 ? (MapiImportance)imp : null)
            : legacy?.Importance;
        if (storedImportance is int badImp and not (>= 0 and <= 2)) OutOfRange("Importance", PropIds.Importance, badImp, "null");
        int? storedSensitivity = BagValues.Int32(p, PropIds.Sensitivity, ct);
        Sensitivity = storedSensitivity is int sens && sens is >= 0 and <= 3 ? (MapiSensitivity)sens : null;
        if (storedSensitivity is int badSens and not (>= 0 and <= 3)) OutOfRange("Sensitivity", PropIds.Sensitivity, badSens, "null");
        if (BagValues.Int32(p, PropIds.NativeBody, ct) is int badNb and not (>= 0 and <= 4)) OutOfRange("Body.NativeBody", PropIds.NativeBody, badNb, "null");
        Flags = BagValues.Int32(p, PropIds.MessageFlags, ct) is int fl ? (MapiMessageFlags)fl : legacy?.Flags;
        Security = SecurityOf(MessageClass);

        Body = new MapiBodyInfo(
            hasText: BagValues.FindString(p, PropIds.Body) is not null || legacy?.TextBody is not null,
            hasHtml: HtmlProperty(p) is not null,
            hasRtf: p.Find(PropIds.RtfCompressed, MapiPropertyType.Binary) is not null,
            nativeBody: BagValues.Int32(p, PropIds.NativeBody, ct) is int nb && nb is >= 0 and <= 4 ? (MapiNativeBody)nb : null,
            rtfInSync: BagValues.Boolean(p, PropIds.RtfInSync, ct));

        var recipients = new MapiRecipient[source.RecipientBags.Count];
        for (int i = 0; i < recipients.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            MapiPropertyBag r = source.RecipientBags[i];
            int? rawType = BagValues.Int32(r, PropIds.RecipientType, ct);
            // The resend flags 0x10000000 and 0x80000000 may be combined with the type ([MS-OXOMSG] 2.2.3.1).
            int? baseType = rawType & ~unchecked((int)0x90000000);
            var type = baseType is >= 0 and <= 3 ? (MapiRecipientType)baseType.Value : MapiRecipientType.Unknown;
            if (rawType is int badType && baseType is not (>= 0 and <= 3))
                OutOfRange($"Recipients[{i}].Type", PropIds.RecipientType, badType, "Unknown");
            var address = Address(r, PropIds.DisplayName, PropIds.AddressType, PropIds.EmailAddress, PropIds.SmtpAddress, ct)
                          ?? new MapiAddress(null, null, null, null);
            recipients[i] = new MapiRecipient(i, type, address, r);
            TrailingNul(warnings, source.Path, $"Recipients[{i}].Address", address);
        }
        recipientsOut = recipients;

        var attachments = new MapiAttachment[source.Attachments.Count];
        for (int i = 0; i < attachments.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            attachments[i] = new MapiAttachment(this, source.Attachments[i], i, ct);
            if (attachments[i].Kind == MapiAttachmentKind.Unknown && attachments[i].StoredMethod is int badMethod)
                OutOfRange($"Attachments[{i}].Kind", PropIds.AttachMethod, badMethod, "Unknown");
            MapiAttachment at = attachments[i];
            foreach (var (member, value) in new (string, string?)[]
                     {
                         ("FileName", at.FileName), ("ShortFileName", at.ShortFileName), ("DisplayName", at.DisplayName),
                         ("Extension", at.Extension), ("MimeType", at.MimeType), ("ContentId", at.ContentId),
                         ("ContentLocation", at.ContentLocation), ("ReferencePath", at.ReferencePath),
                     })
                TrailingNul(warnings, source.Path, $"Attachments[{i}].{member}", value);
        }
        attachmentsOut = attachments;
    }

    // ---- Properties ---------------------------------------------------------------------------------------------

    /// <summary>Which container the message was read from.</summary>
    public MapiFileFormat Format => _source.Format;
    /// <summary>0 for the top message; n for a message nested n levels deep.</summary>
    public int Depth { get; private set; }
    public string? MessageClass { get; private set; }
    public string? Subject { get; private set; }
    public string? SubjectPrefix { get; private set; }
    public string? NormalizedSubject { get; private set; }
    /// <summary>The sender (PidTagSender*).</summary>
    public MapiAddress? From { get; private set; }
    /// <summary>Whom the message was sent on behalf of (PidTagSentRepresenting*).</summary>
    public MapiAddress? SentRepresenting { get; private set; }
    /// <summary>
    /// PidTagDisplayTo exactly as stored. Many .msg writers store it with its terminating NUL; that NUL is kept, and
    /// <see cref="Warnings"/> has a <see cref="MapiWarningCode.TypedValueTrailingNul"/> for it (D-518), as for every
    /// typed text member.
    /// </summary>
    public string? DisplayTo { get; private set; }
    /// <summary>PidTagDisplayCc exactly as stored, as for <see cref="DisplayTo"/>.</summary>
    public string? DisplayCc { get; private set; }
    /// <summary>PidTagDisplayBcc exactly as stored, as for <see cref="DisplayTo"/>.</summary>
    public string? DisplayBcc { get; private set; }

    // D-518 (Q3): a typed text member that ends in U+0000 keeps it and is reported.
    private static void TrailingNul(List<MapiWarning> warnings, string path, string member, string? value)
    {
        if (value is { Length: > 0 } && value[^1] == '\0')
            warnings.Add(new MapiWarning(MapiWarningCode.TypedValueTrailingNul, path, null,
                $"{member} ends in U+0000, kept exactly as stored (most likely the writer's terminator)."));
    }

    private static void TrailingNul(List<MapiWarning> warnings, string path, string member, MapiAddress? a)
    {
        if (a is null) return;
        TrailingNul(warnings, path, member + ".DisplayName", a.DisplayName);
        TrailingNul(warnings, path, member + ".AddressType", a.AddressType);
        TrailingNul(warnings, path, member + ".EmailAddress", a.EmailAddress);
        TrailingNul(warnings, path, member + ".SmtpAddress", a.SmtpAddress);
    }
    public IReadOnlyList<MapiRecipient> Recipients { get; private set; }
    /// <summary>PidTagClientSubmitTime, UTC.</summary>
    public DateTimeOffset? SentTime { get; private set; }
    /// <summary>PidTagMessageDeliveryTime, UTC.</summary>
    public DateTimeOffset? ReceivedTime { get; private set; }
    public DateTimeOffset? CreationTime { get; private set; }
    public DateTimeOffset? LastModificationTime { get; private set; }
    public string? InternetMessageId { get; private set; }
    public string? InReplyTo { get; private set; }
    /// <summary>The raw RFC 5322 header block (PidTagTransportMessageHeaders), exactly as stored.</summary>
    public string? TransportMessageHeaders { get; private set; }
    /// <summary>An unknown stored value reads as null; it stays in <see cref="Properties"/>.</summary>
    public MapiImportance? Importance { get; private set; }
    public MapiSensitivity? Sensitivity { get; private set; }
    /// <summary>PidTagMessageFlags, all bits as stored.</summary>
    public MapiMessageFlags? Flags { get; private set; }
    public MapiSecurityKind Security { get; private set; }
    public MapiBodyInfo Body { get; private set; } = null!;
    public IReadOnlyList<MapiAttachment> Attachments { get; private set; }
    /// <summary>Every stored property of the message.</summary>
    public MapiPropertyBag Properties => _source.Properties;

    /// <summary>For a TNEF stream, every attribute exactly as stored (message level and attachment level, in stream
    /// order); null for a .msg file.</summary>
    public IReadOnlyList<MapiTnefAttribute>? TnefAttributes => _source.TnefAttributes;
    /// <summary>For a TNEF stream, the 16-bit key from its header (stored, never checked); null for a .msg file.</summary>
    public ushort? TnefKey => _source.TnefKey;
    /// <summary>True when bytes follow the last complete TNEF attribute. They are not read.</summary>
    public bool HasTrailingData => _source.HasTrailingData;
    /// <summary>For a TNEF stream with trailing data, the offset of its first byte in the input; otherwise null.</summary>
    public long? TrailingDataOffset => _source.TrailingDataOffset;

    /// <summary>
    /// What this message's container held that the model has no slot for, or that was read with a loss (D-505): a
    /// stream no entry names, a count the header disagrees on, a duplicate property, an
    /// unreadable old-style TNEF value, and so on. Found while opening, for this message, its recipients and its
    /// attachments (a nested message has its own list). The values stay exactly as stored. Empty when there is nothing
    /// to report.
    /// </summary>
    public IReadOnlyList<MapiWarning> Warnings { get; private set; } = Array.Empty<MapiWarning>();

    /// <summary>.msg: the recipient count in the property stream's header ([MS-OXMSG] 2.4.1); null for TNEF. The
    /// recipients are the storages found; a difference is a <see cref="MapiWarningCode.CountMismatch"/> warning.</summary>
    public uint? StoredRecipientCount => _source.Header?.RecipientCount;
    /// <summary>.msg: the attachment count in the property stream's header; null for TNEF.</summary>
    public uint? StoredAttachmentCount => _source.Header?.AttachmentCount;
    /// <summary>.msg: the next recipient id in the property stream's header; null for TNEF.</summary>
    public uint? StoredNextRecipientId => _source.Header?.NextRecipientId;
    /// <summary>.msg: the next attachment id in the property stream's header; null for TNEF.</summary>
    public uint? StoredNextAttachmentId => _source.Header?.NextAttachmentId;
    /// <summary>
    /// .msg: how many places hold non-zero reserved bytes, which [MS-OXMSG] 2.4 says a reader ignores: property-stream
    /// headers plus property entries (the unused part of an entry's 8-byte value), over this message, its recipients
    /// and its attachments (a nested message has its own count). 0 when every reserved byte is zero; null for TNEF.
    /// Real writers fill these bytes routinely, so this is a count, not a warning (D-518). The bytes stay in the file.
    /// </summary>
    public int? NonZeroReservedCount => _source.NonZeroReservedCount;

    /// <summary>
    /// .msg: every stream and storage in this message's own storage, read-only, with bounded reads, including any that
    /// no property entry names (<see cref="MapiWarningCode.UnreferencedEntry"/>). Null for TNEF.
    /// </summary>
    public IReadOnlyList<MapiStorageEntry>? GetStorageEntries(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        return _source.StorageEntries(cancellationToken);
    }

    // ---- Bodies -------------------------------------------------------------------------------------------------

    /// <summary>The plain-text body (PidTagBody), exactly as stored; null if there is none.</summary>
    public string? GetTextBody(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (BagValues.FindString(Properties, PropIds.Body) is MapiProperty p)
            return p.GetValue(cancellationToken) as string;
        return _source.Legacy?.TextBody?.Invoke(cancellationToken);
    }

    /// <summary>The HTML body (PidTagHtml), exactly as stored, with its code-page hint; null if there is none.
    /// It is not sanitised: sanitise it before showing it.</summary>
    public MapiHtmlBody? GetHtmlBody(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        MapiProperty? p = HtmlProperty(Properties);
        if (p is null)
            return null;
        byte[] bytes = p.GetRawBytes(cancellationToken).ToArray();
        int? codePage = p.Type switch
        {
            MapiPropertyType.String => 1200, // stored as UTF-16LE
            _ => BagValues.Int32(Properties, PropIds.InternetCodepage, cancellationToken),
        };
        return new MapiHtmlBody(bytes, codePage);
    }

    /// <summary>The RTF body (PidTagRtfCompressed, decompressed), exactly as produced; null if there is none.</summary>
    public byte[]? GetRtfBody(CancellationToken cancellationToken = default) => RtfBody(null, cancellationToken);

    /// <summary>As <see cref="GetRtfBody(CancellationToken)"/>, with what was not part of the RTF reported
    /// (<see cref="MapiWarningCode.CompressedRtfTrailingBytes"/>).</summary>
    public byte[]? GetRtfBody(out IReadOnlyList<MapiWarning> warnings, CancellationToken cancellationToken = default)
    {
        var list = new List<MapiWarning>();
        byte[]? rtf = RtfBody(list, cancellationToken);
        warnings = list;
        return rtf;
    }

    private byte[]? RtfBody(List<MapiWarning>? warnings, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        MapiProperty? p = Properties.Find(PropIds.RtfCompressed, MapiPropertyType.Binary);
        if (p is null)
            return null;
        ReadOnlyMemory<byte> compressed = p.GetRawBytes(cancellationToken);
        return CompressedRtf.Decompress(compressed.Span, _context.Options, _source.Path, cancellationToken, warnings);
    }

    /// <summary>
    /// The HTML encapsulated in the RTF body ([MS-OXRTFEX]: an RTF body marked <c>\fromhtml1</c>, as Outlook writes for
    /// HTML mail it stores only as RTF), as UTF-8 bytes with <see cref="MapiHtmlBody.CodePage"/> 65001. Null if there is no
    /// RTF body or it doesn't encapsulate HTML. Characters are kept exactly as the RTF gives them; a lone surrogate, which
    /// UTF-8 cannot hold, becomes U+FFFD. Not sanitised: sanitise it before showing it.
    /// </summary>
    public MapiHtmlBody? GetHtmlFromRtf(CancellationToken cancellationToken = default) => HtmlFromRtf(null, cancellationToken);

    /// <summary>
    /// As <see cref="GetHtmlFromRtf(CancellationToken)"/>, with everything the RTF held that is not in the HTML reported:
    /// pictures, objects and <c>\bin</c> data outside <c>\htmlrtf</c>, field instructions (with their text), text
    /// destinations such as annotations, page and table breaks, skipped <c>\*\mhtmltag</c> groups, bytes that became
    /// U+FFFD, and a truncated or over-long RTF. Empty when nothing was left out.
    /// </summary>
    public MapiHtmlBody? GetHtmlFromRtf(out IReadOnlyList<MapiWarning> warnings, CancellationToken cancellationToken = default)
    {
        var list = new List<MapiWarning>();
        MapiHtmlBody? html = HtmlFromRtf(list, cancellationToken);
        warnings = list;
        return html;
    }

    private MapiHtmlBody? HtmlFromRtf(List<MapiWarning>? warnings, CancellationToken cancellationToken)
    {
        byte[]? rtf = RtfBody(warnings, cancellationToken);
        if (rtf is null || RtfDeencapsulator.Detect(rtf, _context.Options, _source.Path, cancellationToken) != RtfEncapsulation.Html)
            return null;
        string html = RtfDeencapsulator.Extract(rtf, html: true, _context.Options, _source.Path, cancellationToken, warnings);
        if (warnings is not null && LoneSurrogates(html) is int lone and > 0)
            warnings.Add(new MapiWarning(MapiWarningCode.LoneSurrogateReplaced, _source.Path, null,
                $"{lone} lone surrogate(s) from \\u escapes became U+FFFD; UTF-8 cannot hold them."));
        return new MapiHtmlBody(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(html), 65001);
    }

    private static int LoneSurrogates(string s)
    {
        int n = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { i++; continue; }
            if (char.IsSurrogate(s[i])) n++;
        }
        return n;
    }

    /// <summary>
    /// The original plain text of an RTF body produced from plain text ([MS-OXRTFEX]: marked <c>\fromtext</c>). Null if
    /// there is no RTF body or it wasn't produced from plain text.
    /// </summary>
    public string? GetTextFromRtf(CancellationToken cancellationToken = default) => TextFromRtf(null, cancellationToken);

    /// <summary>As <see cref="GetTextFromRtf(CancellationToken)"/>, with everything the RTF held that is not in the text
    /// reported, as for <see cref="GetHtmlFromRtf(out IReadOnlyList{MapiWarning}, CancellationToken)"/>.</summary>
    public string? GetTextFromRtf(out IReadOnlyList<MapiWarning> warnings, CancellationToken cancellationToken = default)
    {
        var list = new List<MapiWarning>();
        string? text = TextFromRtf(list, cancellationToken);
        warnings = list;
        return text;
    }

    private string? TextFromRtf(List<MapiWarning>? warnings, CancellationToken cancellationToken)
    {
        byte[]? rtf = RtfBody(warnings, cancellationToken);
        if (rtf is null || RtfDeencapsulator.Detect(rtf, _context.Options, _source.Path, cancellationToken) != RtfEncapsulation.Text)
            return null;
        return RtfDeencapsulator.Extract(rtf, html: false, _context.Options, _source.Path, cancellationToken, warnings);
    }

    /// <summary>The attachment whose content id (PidTagAttachContentId) is <paramref name="contentId"/>, for
    /// resolving "cid:" references in the HTML body. Compared exactly (ordinal); surrounding angle brackets, if
    /// either side has them, are ignored.</summary>
    public MapiAttachment? FindAttachmentByContentId(string contentId)
    {
        ArgumentNullException.ThrowIfNull(contentId);
        string wanted = StripAngles(contentId);
        foreach (var a in Attachments)
            if (a.ContentId is string id && string.Equals(StripAngles(id), wanted, StringComparison.Ordinal))
                return a;
        return null;
    }

    // ---- Nesting and disposal -----------------------------------------------------------------------------------

    internal ReadContext Context => _context;

    internal MapiMessage OpenChild(AttachmentSource attachment, CancellationToken ct)
    {
        ThrowIfDisposed();
        int depth = Depth + 1;
        _context.CheckNesting(depth, attachment.Path);
        MessageSource source = attachment.OpenEmbedded(_context, depth, ct);
        var child = new MapiMessage(source, _context, this, depth, ct);
        lock (_children)
            _children.Add(child);
        return child;
    }

    internal void ThrowIfDisposed()
    {
        if (_disposed || (_parent is not null && _parent._disposed))
            throw new ObjectDisposedException(nameof(MapiMessage));
    }

    /// <summary>Releases the message and every message opened from its attachments.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        MapiMessage[] children;
        lock (_children)
            children = _children.ToArray();
        foreach (var c in children)
            c.Dispose();
        if (_parent is null && _source is IDisposable d)
            d.Dispose();
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static MapiProperty? HtmlProperty(MapiPropertyBag p) =>
        p.Find(PropIds.Html, MapiPropertyType.Binary) ?? p.Find(PropIds.Html, MapiPropertyType.String);

    private static MapiAddress? Address(MapiPropertyBag p, ushort name, ushort type, ushort email, ushort smtp, CancellationToken ct)
    {
        var a = new MapiAddress(BagValues.String(p, name, ct), BagValues.String(p, type, ct),
            BagValues.String(p, email, ct), BagValues.String(p, smtp, ct));
        return a.IsEmpty ? null : a;
    }

    private static MapiSecurityKind SecurityOf(string? messageClass)
    {
        if (messageClass is null)
            return MapiSecurityKind.None;
        if (messageClass.EndsWith(".SMIME.MultipartSigned", StringComparison.OrdinalIgnoreCase))
            return MapiSecurityKind.SmimeSigned;
        if (messageClass.EndsWith(".SMIME", StringComparison.OrdinalIgnoreCase))
            return MapiSecurityKind.SmimeEncrypted;
        if (messageClass.StartsWith("IPM.Note.rpmsg", StringComparison.OrdinalIgnoreCase))
            return MapiSecurityKind.RightsManaged;
        return MapiSecurityKind.None;
    }

    private static string StripAngles(string s) => s.Length >= 2 && s[0] == '<' && s[^1] == '>' ? s[1..^1] : s;
}

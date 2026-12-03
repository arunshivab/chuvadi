using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Chuvadi.Mail.Mapi.Internal;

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

        MessageClass = BagValues.String(p, PropIds.MessageClass, ct) ?? legacy?.MessageClass;
        Subject = BagValues.String(p, PropIds.Subject, ct) ?? legacy?.Subject;
        SubjectPrefix = BagValues.String(p, PropIds.SubjectPrefix, ct);
        NormalizedSubject = BagValues.String(p, PropIds.NormalizedSubject, ct);
        From = Address(p, PropIds.SenderName, PropIds.SenderAddressType, PropIds.SenderEmailAddress, PropIds.SenderSmtpAddress, ct) ?? legacy?.From;
        SentRepresenting = Address(p, PropIds.SentRepresentingName, PropIds.SentRepresentingAddressType,
            PropIds.SentRepresentingEmailAddress, PropIds.SentRepresentingSmtpAddress, ct);
        // D-437, R2: most real .msg files store these two with a terminating NUL; the typed values drop exactly one, as
        // TNEF does. The property itself (Properties) keeps the stored value, flagged TrailingNull.
        DisplayTo = DropOneTrailingNul(BagValues.String(p, PropIds.DisplayTo, ct));
        DisplayCc = DropOneTrailingNul(BagValues.String(p, PropIds.DisplayCc, ct));
        DisplayBcc = BagValues.String(p, PropIds.DisplayBcc, ct);
        SentTime = BagValues.Time(p, PropIds.ClientSubmitTime, ct) ?? legacy?.SentTime;
        ReceivedTime = BagValues.Time(p, PropIds.MessageDeliveryTime, ct) ?? legacy?.ReceivedTime;
        CreationTime = BagValues.Time(p, PropIds.CreationTime, ct);
        LastModificationTime = BagValues.Time(p, PropIds.LastModificationTime, ct) ?? legacy?.LastModificationTime;
        InternetMessageId = BagValues.String(p, PropIds.InternetMessageId, ct);
        InReplyTo = BagValues.String(p, PropIds.InReplyToId, ct);
        TransportMessageHeaders = BagValues.String(p, PropIds.TransportMessageHeaders, ct);
        Importance = BagValues.Int32(p, PropIds.Importance, ct) is int imp
            ? (imp is >= 0 and <= 2 ? (MapiImportance)imp : null)
            : legacy?.Importance;
        Sensitivity = BagValues.Int32(p, PropIds.Sensitivity, ct) is int sens && sens is >= 0 and <= 3 ? (MapiSensitivity)sens : null;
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
            var address = Address(r, PropIds.DisplayName, PropIds.AddressType, PropIds.EmailAddress, PropIds.SmtpAddress, ct)
                          ?? new MapiAddress(null, null, null, null);
            recipients[i] = new MapiRecipient(i, type, address, r);
        }
        recipientsOut = recipients;

        var attachments = new MapiAttachment[source.Attachments.Count];
        for (int i = 0; i < attachments.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            attachments[i] = new MapiAttachment(this, source.Attachments[i], i, ct);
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
    /// PidTagDisplayTo as stored, less one trailing NUL if the value ends in one (many .msg writers store it with its
    /// terminator). The property in <see cref="Properties"/> keeps the stored value and flags
    /// <see cref="MapiValueWarnings.TrailingNull"/>.
    /// </summary>
    public string? DisplayTo { get; private set; }
    /// <summary>PidTagDisplayCc as stored, less one trailing NUL, as for <see cref="DisplayTo"/>.</summary>
    public string? DisplayCc { get; private set; }
    public string? DisplayBcc { get; private set; }

    private static string? DropOneTrailingNul(string? value) =>
        value is { Length: > 0 } && value[^1] == '\0' ? value[..^1] : value;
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
    public byte[]? GetRtfBody(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        MapiProperty? p = Properties.Find(PropIds.RtfCompressed, MapiPropertyType.Binary);
        if (p is null)
            return null;
        ReadOnlyMemory<byte> compressed = p.GetRawBytes(cancellationToken);
        return CompressedRtf.Decompress(compressed.Span, _context.Options, _source.Path, cancellationToken);
    }

    /// <summary>
    /// The HTML encapsulated in the RTF body ([MS-OXRTFEX]: an RTF body marked <c>\fromhtml1</c>, as Outlook writes for
    /// HTML mail it stores only as RTF), as UTF-8 bytes with <see cref="MapiHtmlBody.CodePage"/> 65001. Null if there is no
    /// RTF body or it doesn't encapsulate HTML. Characters are kept exactly as the RTF gives them; a lone surrogate, which
    /// UTF-8 cannot hold, becomes U+FFFD. Not sanitised: sanitise it before showing it.
    /// </summary>
    public MapiHtmlBody? GetHtmlFromRtf(CancellationToken cancellationToken = default)
    {
        byte[]? rtf = GetRtfBody(cancellationToken);
        if (rtf is null || RtfDeencapsulator.Detect(rtf, _context.Options, _source.Path, cancellationToken) != RtfEncapsulation.Html)
            return null;
        string html = RtfDeencapsulator.Extract(rtf, html: true, _context.Options, _source.Path, cancellationToken);
        return new MapiHtmlBody(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(html), 65001);
    }

    /// <summary>
    /// The original plain text of an RTF body produced from plain text ([MS-OXRTFEX]: marked <c>\fromtext</c>). Null if
    /// there is no RTF body or it wasn't produced from plain text.
    /// </summary>
    public string? GetTextFromRtf(CancellationToken cancellationToken = default)
    {
        byte[]? rtf = GetRtfBody(cancellationToken);
        if (rtf is null || RtfDeencapsulator.Detect(rtf, _context.Options, _source.Path, cancellationToken) != RtfEncapsulation.Text)
            return null;
        return RtfDeencapsulator.Extract(rtf, html: false, _context.Options, _source.Path, cancellationToken);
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

using System;
using System.Threading;

namespace Chuvadi.Mail.Mapi;

/// <summary>Which container a message was read from.</summary>
public enum MapiFileFormat
{
    /// <summary>An Outlook item file (.msg or .oft): a compound file ([MS-OXMSG]).</summary>
    Msg,
    /// <summary>A TNEF stream (winmail.dat, application/ms-tnef) ([MS-OXTNEF]).</summary>
    Tnef,
}

/// <summary>PidTagRecipientType. An unknown value reads as <see cref="Unknown"/>; the stored number stays in the
/// recipient's properties.</summary>
public enum MapiRecipientType
{
    Unknown = -1,
    Originator = 0,
    To = 1,
    Cc = 2,
    Bcc = 3,
}

/// <summary>PidTagAttachMethod ([MS-OXCMSG] 2.2.2.9). An unknown value reads as <see cref="Unknown"/>.</summary>
public enum MapiAttachmentKind
{
    Unknown = -1,
    /// <summary>afNone (0): no data.</summary>
    None = 0,
    /// <summary>afByValue (1): the file's bytes are in the message.</summary>
    ByValue = 1,
    /// <summary>afByReference (2), afByReferenceOnly (4) or afByWebReference (7): only a path or URL is stored
    /// (<see cref="MapiAttachment.ReferencePath"/>); this library never opens it.</summary>
    ByReference = 2,
    /// <summary>afEmbeddedMessage (5): a message attached as an item.</summary>
    EmbeddedMessage = 5,
    /// <summary>afStorage (6): an OLE object (for example a document pasted into an RTF mail).</summary>
    OleStorage = 6,
}

/// <summary>PidTagImportance.</summary>
public enum MapiImportance
{
    Low = 0,
    Normal = 1,
    High = 2,
}

/// <summary>PidTagSensitivity.</summary>
public enum MapiSensitivity
{
    Normal = 0,
    Personal = 1,
    Private = 2,
    Confidential = 3,
}

/// <summary>PidTagMessageFlags bits ([MS-OXCMSG] 2.2.1.6). Bits this enum does not name are kept in the value.</summary>
[Flags]
public enum MapiMessageFlags
{
    None = 0,
    Read = 0x0001,
    Unmodified = 0x0002,
    Submitted = 0x0004,
    Unsent = 0x0008,
    HasAttachments = 0x0010,
    FromMe = 0x0020,
    Associated = 0x0040,
    Resend = 0x0080,
    ReadNotificationPending = 0x0100,
    NonReadNotificationPending = 0x0200,
    EverRead = 0x0400,
    Internet = 0x2000,
    Untrusted = 0x8000,
}

/// <summary>PidTagNativeBody: which body the sender wrote ([MS-OXCMSG] 2.2.1.58.7).</summary>
public enum MapiNativeBody
{
    Undefined = 0,
    PlainText = 1,
    Rtf = 2,
    Html = 3,
    ClearSigned = 4,
}

/// <summary>Whether the message is signed, encrypted or rights-protected, from its message class. The library never
/// decodes or verifies these; their content is an ordinary attachment (smime.p7m, message.rpmsg).</summary>
public enum MapiSecurityKind
{
    None,
    /// <summary>"IPM.Note.SMIME.MultipartSigned" (or a class ending in ".SMIME.MultipartSigned").</summary>
    SmimeSigned,
    /// <summary>"IPM.Note.SMIME" (or a class ending in ".SMIME"): encrypted or opaque-signed.</summary>
    SmimeEncrypted,
    /// <summary>"IPM.Note.rpmsg..." (Information Rights Management).</summary>
    RightsManaged,
}

/// <summary>A sender or recipient address, exactly as stored.</summary>
public sealed class MapiAddress
{
    public string? DisplayName { get; }
    /// <summary>"SMTP", "EX" (then <see cref="EmailAddress"/> is an X.500 distinguished name), or another type.</summary>
    public string? AddressType { get; }
    public string? EmailAddress { get; }
    /// <summary>The SMTP address from PidTag*SmtpAddress, when the file has it (useful when <see cref="AddressType"/> is "EX").</summary>
    public string? SmtpAddress { get; }

    internal MapiAddress(string? displayName, string? addressType, string? emailAddress, string? smtpAddress)
    {
        DisplayName = displayName;
        AddressType = addressType;
        EmailAddress = emailAddress;
        SmtpAddress = smtpAddress;
    }

    internal bool IsEmpty => DisplayName is null && AddressType is null && EmailAddress is null && SmtpAddress is null;

    // D-511, MP-07: the SMTP address is preferred with or without a display name (an Exchange sender's EmailAddress
    // is an X.500 DN).
    public override string ToString() => DisplayName is null ? SmtpAddress ?? EmailAddress ?? "" : $"{DisplayName} <{SmtpAddress ?? EmailAddress}>";
}

/// <summary>One recipient of a message.</summary>
public sealed class MapiRecipient
{
    public int Index { get; }
    public MapiRecipientType Type { get; }
    public MapiAddress Address { get; }
    public MapiPropertyBag Properties { get; }

    internal MapiRecipient(int index, MapiRecipientType type, MapiAddress address, MapiPropertyBag properties)
    {
        Index = index;
        Type = type;
        Address = address;
        Properties = properties;
    }
}

/// <summary>Which bodies a message has. Nothing is read to answer these.</summary>
public sealed class MapiBodyInfo
{
    public bool HasText { get; }
    public bool HasHtml { get; }
    public bool HasRtf { get; }
    /// <summary>PidTagNativeBody, if stored. An unknown number reads as null; it stays in the properties.</summary>
    public MapiNativeBody? NativeBody { get; }
    /// <summary>PidTagRtfInSync, if stored.</summary>
    public bool? RtfInSync { get; }

    internal MapiBodyInfo(bool hasText, bool hasHtml, bool hasRtf, MapiNativeBody? nativeBody, bool? rtfInSync)
    {
        HasText = hasText;
        HasHtml = hasHtml;
        HasRtf = hasRtf;
        NativeBody = nativeBody;
        RtfInSync = rtfInSync;
    }
}

/// <summary>
/// An HTML body exactly as stored, with the code page the file gives for it. The library never decodes or
/// sanitises it: pass both to an HTML sanitiser (for example Chuvadi.Markup's <c>HtmlSanitizer.Sanitize(bytes,
/// encoding)</c>) before showing it.
/// </summary>
public sealed class MapiHtmlBody
{
    private readonly byte[] _bytes;

    /// <summary>The HTML bytes, exactly as stored.</summary>
    public ReadOnlyMemory<byte> Bytes => _bytes;
    /// <summary>The code page the file gives for the HTML (PidTagInternetCodepage; 1200 for an HTML body stored as a
    /// Unicode string), or null if it gives none. The HTML's own &lt;meta charset&gt; may also say.</summary>
    public int? CodePage { get; }

    internal MapiHtmlBody(byte[] bytes, int? codePage)
    {
        _bytes = bytes;
        CodePage = codePage;
    }
}

/// <summary>TNEF attribute level.</summary>
public enum MapiTnefLevel : byte
{
    Message = 0x01,
    Attachment = 0x02,
}

/// <summary>One attribute of a TNEF stream, exactly as stored ([MS-OXTNEF] 2.1.3.2).</summary>
public sealed class MapiTnefAttribute
{
    private readonly ReadOnlyMemory<byte> _data;

    /// <summary>The stored level. A level other than 1 or 2 holds its raw value.</summary>
    public MapiTnefLevel Level { get; }
    /// <summary>The full 32-bit attribute id as stored: the type in the high 16 bits, the id in the low 16 bits
    /// (attSubject is 0x00018004).</summary>
    public uint Id { get; }
    /// <summary>The low 16 bits of <see cref="Id"/>.</summary>
    public ushort AttributeId => (ushort)Id;
    /// <summary>The high 16 bits of <see cref="Id"/> (atpString 1, atpText 2, atpDate 3, atpShort 4, atpLong 5,
    /// atpByte 6, atpWord 7, atpDword 8).</summary>
    public ushort AttributeType => (ushort)(Id >> 16);
    /// <summary>The length of the data in bytes.</summary>
    public int Length => _data.Length;
    /// <summary>The stored checksum.</summary>
    public ushort Checksum { get; }
    /// <summary>True if the stored checksum equals the sum of the data bytes modulo 65,536.</summary>
    public bool ChecksumValid { get; }
    /// <summary>The byte offset of the attribute (its level byte) in its TNEF stream.</summary>
    public long Offset { get; }

    internal MapiTnefAttribute(MapiTnefLevel level, uint id, ReadOnlyMemory<byte> data, ushort checksum, bool checksumValid, long offset)
    {
        Level = level;
        Id = id;
        _data = data;
        Checksum = checksum;
        ChecksumValid = checksumValid;
        Offset = offset;
    }

    /// <summary>The attribute's data bytes, exactly as stored.</summary>
    public ReadOnlyMemory<byte> GetRawBytes() => _data.ToArray();

    internal ReadOnlySpan<byte> Data => _data.Span;
    internal ReadOnlyMemory<byte> DataMemory => _data;

    public override string ToString() => $"{Level} 0x{Id:X8} ({Length} bytes)";
}

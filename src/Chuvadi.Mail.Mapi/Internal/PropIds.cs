namespace Chuvadi.Mail.Mapi.Internal;

/// <summary>Property ids used by the typed members ([MS-OXPROPS], checked against the May 2025 release).</summary>
internal static class PropIds
{
    // Message
    public const ushort MessageClass = 0x001A;
    public const ushort Importance = 0x0017;
    public const ushort Sensitivity = 0x0036;
    public const ushort Subject = 0x0037;
    public const ushort ClientSubmitTime = 0x0039;
    public const ushort SubjectPrefix = 0x003D;
    public const ushort SentRepresentingName = 0x0042;
    public const ushort SentRepresentingAddressType = 0x0064;
    public const ushort SentRepresentingEmailAddress = 0x0065;
    public const ushort TransportMessageHeaders = 0x007D;
    public const ushort SenderName = 0x0C1A;
    public const ushort SenderAddressType = 0x0C1E;
    public const ushort SenderEmailAddress = 0x0C1F;
    public const ushort DisplayBcc = 0x0E02;
    public const ushort DisplayCc = 0x0E03;
    public const ushort DisplayTo = 0x0E04;
    public const ushort MessageDeliveryTime = 0x0E06;
    public const ushort MessageFlags = 0x0E07;
    public const ushort NormalizedSubject = 0x0E1D;
    public const ushort RtfInSync = 0x0E1F;
    public const ushort Body = 0x1000;
    public const ushort RtfCompressed = 0x1009;
    public const ushort Html = 0x1013;
    public const ushort NativeBody = 0x1016;
    public const ushort InternetMessageId = 0x1035;
    public const ushort InReplyToId = 0x1042;
    public const ushort CreationTime = 0x3007;
    public const ushort LastModificationTime = 0x3008;
    public const ushort StoreSupportMask = 0x340D;
    public const ushort InternetCodepage = 0x3FDE;
    public const ushort MessageCodepage = 0x3FFD;
    public const ushort SenderSmtpAddress = 0x5D01;
    public const ushort SentRepresentingSmtpAddress = 0x5D02;

    // Recipient
    public const ushort RecipientType = 0x0C15;
    public const ushort DisplayName = 0x3001;
    public const ushort AddressType = 0x3002;
    public const ushort EmailAddress = 0x3003;
    public const ushort SmtpAddress = 0x39FE;

    // Attachment
    public const ushort AttachSize = 0x0E20;
    public const ushort AttachData = 0x3701; // PidTagAttachDataBinary (0102) or PidTagAttachDataObject (000D)
    public const ushort AttachExtension = 0x3703;
    public const ushort AttachFilename = 0x3704;
    public const ushort AttachMethod = 0x3705;
    public const ushort AttachLongFilename = 0x3707;
    public const ushort AttachPathname = 0x3708;
    public const ushort RenderingPosition = 0x370B;
    public const ushort AttachLongPathname = 0x370D;
    public const ushort AttachMimeTag = 0x370E;
    public const ushort AttachContentId = 0x3712;
    public const ushort AttachContentLocation = 0x3713;
    public const ushort AttachmentHidden = 0x7FFE;
}

/// <summary>Interface identifiers that prefix PtypObject values in TNEF ([MS-OXTNEF] 2.1.3.4).</summary>
internal static class ObjectIids
{
    /// <summary>IID_IMessage {00020307-0000-0000-C000-000000000046}: an attached message, as a nested TNEF stream.</summary>
    public static readonly System.Guid Message = new("00020307-0000-0000-C000-000000000046");
    /// <summary>IID_IStorage {0000000B-0000-0000-C000-000000000046}: an OLE storage (a compound file).</summary>
    public static readonly System.Guid Storage = new("0000000B-0000-0000-C000-000000000046");
    /// <summary>IID_IStream {0000000C-0000-0000-C000-000000000046}: a plain stream of bytes.</summary>
    public static readonly System.Guid Stream = new("0000000C-0000-0000-C000-000000000046");
}

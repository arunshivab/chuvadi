namespace Chuvadi.Mail.Mapi.Internal.Tnef;

/// <summary>TNEF attribute ids, full 32 bits (type in the high word), from [MS-OXTNEF] 2.1.3.2 (May 2025 release).</summary>
internal static class TnefIds
{
    public const uint TnefVersion = 0x00089006;
    public const uint OemCodepage = 0x00069007;
    public const uint MessageClass = 0x00078008;
    public const uint From = 0x00008000;
    public const uint Subject = 0x00018004;
    public const uint DateSent = 0x00038005;
    public const uint DateRecd = 0x00038006;
    public const uint MessageStatus = 0x00068007;
    public const uint MessageId = 0x00018009;
    public const uint Body = 0x0002800C;
    public const uint Priority = 0x0004800D;
    public const uint DateModified = 0x00038020;
    public const uint MsgProps = 0x00069003;
    public const uint RecipTable = 0x00069004;
    public const uint OriginalMessageClass = 0x00070600;
    public const uint Owner = 0x00060000;
    public const uint SentFor = 0x00060001;
    public const uint Delegate = 0x00060002;
    public const uint DateStart = 0x00030006;
    public const uint DateEnd = 0x00030007;
    public const uint AidOwner = 0x00050008;
    public const uint RequestRes = 0x00040009;

    public const uint AttachData = 0x0006800F;
    public const uint AttachTitle = 0x00018010;
    public const uint AttachMetaFile = 0x00068011;
    public const uint AttachCreateDate = 0x00038012;
    public const uint AttachModifyDate = 0x00038013;
    public const uint AttachTransportFilename = 0x00069001;
    public const uint AttachRendData = 0x00069002;
    public const uint Attachment = 0x00069005;

    /// <summary>attTnefVersion's only value the reader accepts ([MS-OXTNEF] 2.3.3.1): bytes 00 00 01 00.</summary>
    public const uint RequiredVersion = 0x00010000;
}

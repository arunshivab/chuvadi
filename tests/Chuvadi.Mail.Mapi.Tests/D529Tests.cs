using Chuvadi.Mail.Mapi.Tests.TestSupport;
using static Chuvadi.Mail.Mapi.Tests.TestSupport.TnefBuilder;

namespace Chuvadi.Mail.Mapi.Tests;

/// <summary>
/// D-529: Arun chose Q4 (a). TNEF's old-style attOwner and attSentFor stay raw (nothing mapped), and the r4 check's O-1
/// is closed: when SentRepresenting is null beside them, a LegacyAttributeNotMapped warning says why. Fails on 9d6bafd.
/// </summary>
public class D529Tests
{
    private const uint AttOwner = 0x00060000, AttSentFor = 0x00060001;
    private static readonly byte[] OwnerBytes = { 5, 0, (byte)'A', (byte)'l', (byte)'i', (byte)'c', 0, 3, 0, (byte)'S', (byte)'M', 0 };
    private static readonly byte[] SentForBytes = { 0, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 };

    private static MapiWarning[] NotMapped(MapiMessage m) =>
        m.Warnings.Where(w => w.Code == MapiWarningCode.LegacyAttributeNotMapped).ToArray();

    [Fact]
    public void Owner_and_sent_for_stay_raw_and_are_warned_when_nothing_typed_holds_them()
    {
        byte[] tnef = new TnefBuilder().MessageString(0x00078008, "IPM.Microsoft Schedule.MtgReq")
            .Message(AttOwner, OwnerBytes).Message(AttSentFor, SentForBytes).MessageString(Subject, "Review").ToArray();
        using var m = MapiMessage.Open(tnef);

        Assert.Null(m.SentRepresenting); // Q4 (a): not mapped
        Assert.Equal(OwnerBytes, m.TnefAttributes!.Single(a => a.Id == AttOwner).GetRawBytes().ToArray());
        Assert.Equal(SentForBytes, m.TnefAttributes!.Single(a => a.Id == AttSentFor).GetRawBytes().ToArray());

        var w = NotMapped(m);
        Assert.Equal(2, w.Length);
        Assert.StartsWith("attOwner (12 bytes) is kept raw in TnefAttributes", w[0].Detail);
        Assert.StartsWith("attSentFor (12 bytes) is kept raw in TnefAttributes", w[1].Detail);
        Assert.Equal(m.TnefAttributes!.Single(a => a.Id == AttOwner).Offset, w[0].Offset);
        Assert.Equal("/", w[0].Path);
    }

    [Fact]
    public void No_warning_when_the_mapi_property_gives_sent_representing_and_none_for_attachment_level_or_msg()
    {
        // The MAPI property is what Outlook writes; the old attribute beside it then adds nothing.
        byte[] withProp = new TnefBuilder().Message(AttSentFor, SentForBytes)
            .MessageProps(Prop.Unicode(0x0042, "Alice Example")).ToArray();
        using (var m = MapiMessage.Open(withProp))
        {
            Assert.Equal("Alice Example", m.SentRepresenting!.DisplayName);
            Assert.Empty(NotMapped(m));
        }

        // attOwner at attachment level is not the message's sender: not this warning.
        byte[] attachmentLevel = new TnefBuilder().MessageString(Subject, "x").Message(AttOwner, OwnerBytes)
            .BeginAttachment().AttachmentAttr(AttOwner, OwnerBytes).ToArray();
        using (var m = MapiMessage.Open(attachmentLevel))
            Assert.Equal("attOwner", Assert.Single(NotMapped(m)).Detail.Split(' ')[0]); // the message-level one only

        using (var msg = MapiMessage.Open(new MsgBuilder().Unicode(0x001A, "IPM.Note").ToArray()))
            Assert.Empty(NotMapped(msg));
    }
}

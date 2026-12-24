using Chuvadi.Mail.Mapi.Tests.TestSupport;
using static Chuvadi.Mail.Mapi.Tests.TestSupport.TnefBuilder;

namespace Chuvadi.Mail.Mapi.Tests;

/// <summary>
/// D-514 (the stage-5 audit's differential design D5): whenever a stored value gives a typed member of null or Unknown,
/// a warning says so. Every value from -2 to 20, and the extremes, for every typed enum in .msg and old-style TNEF.
/// </summary>
public class TypedValueInvariantTests
{
    private static readonly int[] Values = Enumerable.Range(-2, 23).Concat(new[] { int.MinValue, int.MaxValue, 0x10000001 }).ToArray();

    private static bool Warned(MapiMessage m, string startsWith) =>
        m.Warnings.Any(w => w.Code is MapiWarningCode.TypedValueOutOfRange or MapiWarningCode.LegacyValueUnreadable && w.Detail.StartsWith(startsWith, StringComparison.Ordinal));

    [Fact]
    public void Msg_typed_enums_are_either_set_or_warned_for_every_stored_value()
    {
        var silent = new List<string>();
        foreach (int v in Values)
        {
            var b = new MsgBuilder().Unicode(0x001A, "IPM.Note").Int32(0x0017, v).Int32(0x0036, v).Int32(0x1016, v);
            b.Recipients.Add(new MsgBuilder().Unicode(0x3001, "R").Int32(0x0C15, v));
            var a = new MsgBuilder.Attachment();
            a.Props.Int32(0x3705, v);
            b.Attachments.Add(a);
            using var m = MapiMessage.Open(b.ToArray());
            if (m.Importance is null && !Warned(m, "Importance")) silent.Add($"Importance {v}");
            if (m.Sensitivity is null && !Warned(m, "Sensitivity")) silent.Add($"Sensitivity {v}");
            if (m.Body.NativeBody is null && !Warned(m, "Body.NativeBody")) silent.Add($"NativeBody {v}");
            if (m.Recipients[0].Type == MapiRecipientType.Unknown && !Warned(m, "Recipients[0].Type")) silent.Add($"RecipientType {v}");
            if (m.Attachments[0].Kind == MapiAttachmentKind.Unknown && !Warned(m, "Attachments[0].Kind")) silent.Add($"AttachMethod {v}");
        }
        Assert.Empty(silent);
    }

    [Fact]
    public void Tnef_legacy_priority_and_status_are_either_set_or_warned()
    {
        var silent = new List<string>();
        foreach (int v in Values)
        {
            byte[] priority = BitConverter.GetBytes((ushort)v);
            using var m = MapiMessage.Open(new TnefBuilder().MessageString(Subject, "x").Message(0x0004800D, priority).ToArray());
            if (m.Importance is null && !m.Warnings.Any(w => w.Code == MapiWarningCode.LegacyValueUnreadable && w.Detail.Contains("attPriority")))
                silent.Add($"attPriority {(ushort)v}");
        }
        using (var shortPriority = MapiMessage.Open(new TnefBuilder().MessageString(Subject, "x").Message(0x0004800D, new byte[] { 1 }).ToArray()))
            if (shortPriority.Importance is null && !shortPriority.Warnings.Any(w => w.Detail.Contains("attPriority")))
                silent.Add("attPriority of 1 byte");
        using (var emptyStatus = MapiMessage.Open(new TnefBuilder().MessageString(Subject, "x").Message(0x00068007, Array.Empty<byte>()).ToArray()))
            if (emptyStatus.Flags is null && !emptyStatus.Warnings.Any(w => w.Detail.Contains("attMessageStatus")))
                silent.Add("attMessageStatus of 0 bytes");
        Assert.Empty(silent);
    }
}

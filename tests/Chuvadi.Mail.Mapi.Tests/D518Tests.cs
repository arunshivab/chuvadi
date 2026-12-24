using Chuvadi.Mail.Mapi.Tests.TestSupport;
using static Chuvadi.Mail.Mapi.Tests.TestSupport.TnefBuilder;

namespace Chuvadi.Mail.Mapi.Tests;

/// <summary>
/// D-518: Arun's answers Q1 to Q3 for 0.2.0. Q1 non-zero reserved bytes are a count, not a warning; Q2 a display name
/// with no extension over an executable file is flagged; Q3 typed text members keep a stored trailing NUL exactly and
/// say so. Each test fails on 9d6bafd.
/// </summary>
public class D518Tests
{
    private static IEnumerable<MapiWarning> Of(IEnumerable<MapiWarning> ws, MapiWarningCode code) => ws.Where(w => w.Code == code);

    // ---- Q1 -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Reserved_count_is_null_for_tnef_and_counts_every_place_in_msg()
    {
        using (var t = MapiMessage.Open(new TnefBuilder().MessageString(Subject, "x").ToArray()))
            Assert.Null(t.NonZeroReservedCount);

        var b = new MsgBuilder().Unicode(0x001A, "IPM.Note")
            .Fixed(0x0E07, 0x0003, new byte[] { 1, 0, 0, 0, 1, 0, 0, 0 })
            .Fixed(0x0017, 0x0003, new byte[] { 1, 0, 0, 0, 0, 0, 2, 0 });
        var a = new MsgBuilder.Attachment();
        a.Props.Int32(0x3705, 1).Binary(0x3701, new byte[] { 1 }).Fixed(0x0E21, 0x0003, new byte[] { 0, 0, 0, 0, 0, 0, 0, 9 });
        b.Attachments.Add(a);
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Equal(3, m.NonZeroReservedCount); // two message entries, one attachment entry
        Assert.DoesNotContain(m.Warnings, w => w.Detail.Contains("Reserved", StringComparison.Ordinal));
    }

    // ---- Q2 -------------------------------------------------------------------------------------------------------

    private static MapiAttachment Attachment(string fileName, string? displayName)
    {
        var b = new MsgBuilder().Unicode(0x001A, "IPM.Note");
        var a = new MsgBuilder.Attachment();
        a.Props.Int32(0x3705, 1).Binary(0x3701, new byte[] { 1 }).Unicode(0x3707, fileName);
        if (displayName is not null) a.Props.Unicode(0x3001, displayName);
        b.Attachments.Add(a);
        return MapiMessage.Open(b.ToArray()).Attachments[0];
    }

    [Theory]
    [InlineData("invoice.exe", "invoice")]
    [InlineData("invoice.SCR", "Invoice")]
    [InlineData("setup.msi", "Setup")]
    [InlineData("run.ps1", "Monthly report")]
    [InlineData("link.lnk", "Mr. Narayana Murthy's speech")] // no real extension shown
    public void Display_name_without_extension_over_an_executable_is_flagged(string file, string display)
    {
        var a = Attachment(file, display);
        Assert.True(a.FileNameWarnings.HasFlag(MapiFileNameWarnings.DisplayNameDiffers), a.FileNameWarnings.ToString());
        Assert.Equal(display, a.DisplayName);
        Assert.Equal(file, a.FileName);
    }

    [Fact]
    public void Display_name_without_extension_over_a_document_or_message_is_not_flagged()
    {
        (string File, string? Display)[] cases =
        {
            ("invoice.pdf", "invoice"),
            ("Re_ budget.msg", "Re: budget"),
            ("Fwd_ Read Original Extract of Mr. Narayana Murthy's Speech during Mentor session.eml",
             "Fwd: Read Original Extract of Mr. Narayana Murthy's Speech during Mentor session"),
            ("invoice.exe", null),
            ("invoice.exe", ""),
            ("invoice.exe", "invoice.exe"),
            ("invoice.exe", "invoice.pdf"), // flagged, by the D-511 rule
        };
        var flagged = cases.Where(c => Attachment(c.File, c.Display).FileNameWarnings.HasFlag(MapiFileNameWarnings.DisplayNameDiffers))
                           .Select(c => c.File + " / " + c.Display).ToArray();
        Assert.Equal(new[] { "invoice.exe / invoice.pdf" }, flagged);
    }

    // ---- Q3 -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Typed_text_keeps_a_stored_trailing_nul_and_warns_once_per_member()
    {
        var b = new MsgBuilder().String8(0x001A, "IPM.Note\0").Unicode(0x0037, "Budget\0")
            .Unicode(0x0E04, "Alice Example\0").Unicode(0x0E03, "Bob Example\0").Unicode(0x0E02, "Carol Example\0")
            .Unicode(0x0C1A, "Sender\0").Unicode(0x1035, "<id@example.com>");
        var r = new MsgBuilder().Int32(0x0C15, 1).Unicode(0x3001, "Alice Example\0").Unicode(0x39FE, "alice@example.com");
        b.Recipients.Add(r);
        var a = new MsgBuilder.Attachment();
        a.Props.Int32(0x3705, 1).Binary(0x3701, new byte[] { 1 }).Unicode(0x3707, "notes.txt\0").Unicode(0x370E, "text/plain");
        b.Attachments.Add(a);
        using var m = MapiMessage.Open(b.ToArray());

        Assert.Equal("IPM.Note\0", m.MessageClass);
        Assert.Equal("Budget\0", m.Subject);
        Assert.Equal("Alice Example\0", m.DisplayTo);
        Assert.Equal("Bob Example\0", m.DisplayCc);
        Assert.Equal("Carol Example\0", m.DisplayBcc);
        Assert.Equal("Sender\0", m.From!.DisplayName);
        Assert.Equal("Alice Example\0", m.Recipients[0].Address.DisplayName);
        Assert.Equal("notes.txt\0", m.Attachments[0].FileName);

        var members = Of(m.Warnings, MapiWarningCode.TypedValueTrailingNul).Select(w => w.Detail.Split(' ')[0]).ToArray();
        Assert.Equal(new[]
        {
            "MessageClass", "Subject", "DisplayTo", "DisplayCc", "DisplayBcc", "From.DisplayName",
            "Recipients[0].Address.DisplayName", "Attachments[0].FileName",
        }, members);
        Assert.All(Of(m.Warnings, MapiWarningCode.TypedValueTrailingNul), w => Assert.Equal("/", w.Path));
    }

    [Fact]
    public void Only_a_trailing_nul_is_reported_and_tnef_terminators_are_not()
    {
        using (var m = MapiMessage.Open(new MsgBuilder().Unicode(0x001A, "IPM.Note").Unicode(0x0037, "a\0b").Unicode(0x0E04, "To\0").ToArray()))
        {
            Assert.Equal("a\0b", m.Subject); // an inner NUL is data, kept, and not a trailing one
            Assert.Equal("To\0", m.DisplayTo);
            var w = Assert.Single(Of(m.Warnings, MapiWarningCode.TypedValueTrailingNul));
            Assert.StartsWith("DisplayTo ", w.Detail);
        }
        // TNEF stores a terminator by definition ([MS-OXTNEF] 2.1.3.3.7); it is not part of the value.
        using (var t = MapiMessage.Open(new TnefBuilder().MessageString(Subject, "Hello").ToArray()))
        {
            Assert.Equal("Hello", t.Subject);
            Assert.Empty(Of(t.Warnings, MapiWarningCode.TypedValueTrailingNul));
        }
    }
}

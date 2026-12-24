using Chuvadi.Mail.Mapi.Tests.TestSupport;

namespace Chuvadi.Mail.Mapi.Tests;

/// <summary>
/// D-511: the new Mail.Mapi findings of Auditor 2's stage-5 audit (mail-pim-feature-output-audit), folded into the D-505
/// PR. Each test fails on 9d6bafd.
/// </summary>
public class AuditStage5Tests
{
    private static MapiAttachment Attachment(string? fileName, string? displayName)
    {
        var b = new MsgBuilder().Unicode(0x001A, "IPM.Note");
        var a = new MsgBuilder.Attachment();
        a.Props.Int32(0x3705, 1).Binary(0x3701, new byte[] { 1 });
        if (fileName is not null) a.Props.Unicode(0x3707, fileName);
        if (displayName is not null) a.Props.Unicode(0x3001, displayName);
        b.Attachments.Add(a);
        var m = MapiMessage.Open(b.ToArray());
        return m.Attachments[0];
    }

    // ---- MP-01: a name padded to hide its extension -----------------------------------------------------------

    [Theory]
    [InlineData("invoice.pdf                                                            .exe")] // 60 spaces, the audit's probe
    [InlineData("invoice.pdf        .exe")]                                                      // 8 spaces
    [InlineData("invoice.pdf　　　　　　　　.exe")]             // ideographic spaces
    [InlineData("invoice.pdf​​​​ ​​​.scr")]                  // zero-width and a space
    public void Name_padded_before_its_real_extension_is_flagged_and_kept_exactly(string name)
    {
        var a = Attachment(name, null);
        Assert.True(a.FileNameWarnings.HasFlag(MapiFileNameWarnings.PaddedName), a.FileNameWarnings.ToString());
        Assert.Equal(name, a.FileName);
    }

    [Fact]
    public void Padding_flags_exactly_the_padded_names()
    {
        string[] names =
        {
            "invoice.pdf",
            "invoice.pdf       .exe",                        // 7 spaces: below the threshold
            "invoice.pdf        .exe",                       // 8 spaces
            "  spaced  name.docx",
            "long        gap in the middle of a name.txt",   // the run isn't right before the last dot
        };
        var flagged = names.Where(n => Attachment(n, null).FileNameWarnings.HasFlag(MapiFileNameWarnings.PaddedName)).ToArray();
        Assert.Equal(new[] { "invoice.pdf        .exe" }, flagged);
    }

    // ---- MP-02: a display name with another extension ---------------------------------------------------------

    [Fact]
    public void Display_name_showing_another_extension_is_flagged()
    {
        var a = Attachment("invoice.exe", "invoice.pdf");
        Assert.True(a.FileNameWarnings.HasFlag(MapiFileNameWarnings.DisplayNameDiffers), a.FileNameWarnings.ToString());
        Assert.Equal("invoice.pdf", a.DisplayName);
    }

    [Fact]
    public void Display_name_flags_only_a_different_real_extension()
    {
        (string File, string? Display)[] cases =
        {
            ("invoice.exe", "invoice.pdf"),                  // flagged
            ("invoice.pdf", "invoice.pdf"),
            ("invoice.pdf", "Invoice.PDF"),
            ("invoice.pdf", ""),
            ("invoice.pdf", null),
            // Outlook shows an attached message's subject; real case: Apache POI's lots-of-recipients.msg.
            ("Fwd_ Read Original Extract of Mr. Narayana Murthy's Speech during Mentor session.eml",
             "Fwd: Read Original Extract of Mr. Narayana Murthy's Speech during Mentor session"),
            ("Untitled Attachment", "Test mail attachment"),
        };
        var flagged = cases.Where(c => Attachment(c.File, c.Display).FileNameWarnings.HasFlag(MapiFileNameWarnings.DisplayNameDiffers))
                           .Select(c => c.File).ToArray();
        Assert.Equal(new[] { "invoice.exe" }, flagged);
    }

    // ---- MP-03: typed values outside their enum ----------------------------------------------------------------

    [Fact]
    public void Stored_values_outside_the_enums_are_reported_and_kept()
    {
        var b = new MsgBuilder().Unicode(0x001A, "IPM.Note").Int32(0x0017, 3).Int32(0x0036, 7).Int32(0x1016, 9);
        b.Recipients.Add(new MsgBuilder().Unicode(0x3001, "Ravi").Int32(0x0C15, 9));
        var a = new MsgBuilder.Attachment();
        a.Props.Int32(0x3705, 3); // PidTagAttachMethod 3 is not defined ([MS-OXCMSG] 2.2.2.9)
        b.Attachments.Add(a);
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Null(m.Importance);
        Assert.Null(m.Sensitivity);
        Assert.Null(m.Body.NativeBody);
        Assert.Equal(MapiRecipientType.Unknown, m.Recipients[0].Type);
        Assert.Equal(MapiAttachmentKind.Unknown, m.Attachments[0].Kind);
        var details = m.Warnings.Where(w => w.Code == MapiWarningCode.TypedValueOutOfRange).Select(w => w.Detail).ToArray();
        Assert.Equal(5, details.Length);
        Assert.Contains(details, d => d.StartsWith("Importance is null: the stored property 0x0017 is 3"));
        Assert.Contains(details, d => d.StartsWith("Sensitivity is null: the stored property 0x0036 is 7"));
        Assert.Contains(details, d => d.StartsWith("Body.NativeBody is null: the stored property 0x1016 is 9"));
        Assert.Contains(details, d => d.StartsWith("Recipients[0].Type is Unknown: the stored property 0x0C15 is 9"));
        Assert.Contains(details, d => d.StartsWith("Attachments[0].Kind is Unknown: the stored property 0x3705 is 3"));
        Assert.Equal(3, m.Properties.Find(0x0017)!.GetValue()); // the stored number stays
    }

    [Fact]
    public void In_range_values_and_missing_values_report_nothing_and_one_bad_value_reports_one()
    {
        var b = new MsgBuilder().Unicode(0x001A, "IPM.Note").Int32(0x0017, 2).Int32(0x0036, 3);
        b.Recipients.Add(new MsgBuilder().Unicode(0x3001, "Ravi")); // no type stored: Unknown, but nothing to report
        using (var m = MapiMessage.Open(b.ToArray()))
            Assert.Empty(m.Warnings);
        using var one = MapiMessage.Open(new MsgBuilder().Unicode(0x001A, "IPM.Note").Int32(0x0017, -1).ToArray());
        Assert.Equal(MapiWarningCode.TypedValueOutOfRange, Assert.Single(one.Warnings).Code);
    }

    // ---- MP-07: typed views ----------------------------------------------------------------------------------------

    [Fact]
    public void Display_bcc_is_exactly_as_stored_as_to_and_cc_are()
    {
        // MP-07 asked for To, Cc and Bcc to agree; D-518 (Q3) made all three exact, with a warning.
        using var m = MapiMessage.Open(new MsgBuilder().Unicode(0x0E02, "Bcc Example\0").ToArray());
        Assert.Equal("Bcc Example\0", m.DisplayBcc);
        Assert.Equal("DisplayBcc", Assert.Single(m.Warnings, x => x.Code == MapiWarningCode.TypedValueTrailingNul).Detail.Split(' ')[0]);
        Assert.Equal("Bcc Example\0", m.Properties.Find(0x0E02)!.GetValue()); // the property keeps it
    }

    [Fact]
    public void Address_without_a_display_name_prefers_the_smtp_address()
    {
        // An Exchange sender with no name: EmailAddress is an X.500 DN, SmtpAddress is the address people know.
        var b = new MsgBuilder().Unicode(0x0C1E, "EX")
            .Unicode(0x0C1F, "/O=EXAMPLE/OU=EXCHANGE ADMINISTRATIVE GROUP/CN=RECIPIENTS/CN=RAVI")
            .Unicode(0x5D01, "ravi@example.org");
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Equal("ravi@example.org", m.From!.ToString());
        Assert.Equal("/O=EXAMPLE/OU=EXCHANGE ADMINISTRATIVE GROUP/CN=RECIPIENTS/CN=RAVI", m.From.EmailAddress); // kept
    }
}

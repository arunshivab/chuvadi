using System.Text;
using Chuvadi.Mail.Mapi.Tests.TestSupport;
using static Chuvadi.Mail.Mapi.Tests.TestSupport.TnefBuilder;

namespace Chuvadi.Mail.Mapi.Tests;

public class TnefTests
{
    private static readonly Guid PsPublicStrings = new("00020329-0000-0000-C000-000000000046");
    private static readonly Guid IidMessage = new("00020307-0000-0000-C000-000000000046");
    private static readonly Guid IidStorage = new("0000000B-0000-0000-C000-000000000046");

    private static byte[] TestFile(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", name));

    // ---- The spec's own sample ([MS-OXTNEF] 3.1) -------------------------------------------------------------

    [Fact]
    public void Spec_sample_legacy_attributes_read_as_the_spec_maps_them()
    {
        using var m = MapiMessage.Open(TestFile("spec-sample-legacy.tnef"));
        Assert.Equal(MapiFileFormat.Tnef, m.Format);
        Assert.Equal((ushort)1, m.TnefKey);
        Assert.Equal(8, m.TnefAttributes!.Count);
        Assert.All(m.TnefAttributes, a => Assert.True(a.ChecksumValid));
        Assert.Equal("Simple subject", m.Subject);
        Assert.Equal("IPM.Note", m.MessageClass); // "IPM.Microsoft Mail.Note", mapped per 2.3.3.4
        Assert.Equal(MapiImportance.Normal, m.Importance);
        Assert.Equal(new DateTimeOffset(2004, 2, 17, 11, 25, 35, TimeSpan.Zero), m.SentTime);
        Assert.Equal(new DateTimeOffset(2004, 2, 17, 12, 26, 9, TimeSpan.Zero), m.LastModificationTime);
        Assert.False(m.HasTrailingData);
        Assert.Empty(m.Properties);
        Assert.Empty(m.Attachments);
    }

    [Fact]
    public void Spec_sample_raw_attribute_keeps_the_stored_message_class()
    {
        using var m = MapiMessage.Open(TestFile("spec-sample-legacy.tnef"));
        var cls = m.TnefAttributes!.Single(a => a.Id == MessageClass);
        Assert.Equal("IPM.Microsoft Mail.Note\0", Encoding.ASCII.GetString(cls.GetRawBytes().Span));
        Assert.Equal(MapiTnefLevel.Message, cls.Level);
        Assert.Equal((ushort)0x8008, cls.AttributeId);
        Assert.Equal((ushort)0x0007, cls.AttributeType);
        Assert.Equal((ushort)0x0831, cls.Checksum);
    }

    [Fact]
    public void Spec_sample_properties_decode_and_its_compressed_rtf_body_decompresses()
    {
        using var m = MapiMessage.Open(TestFile("spec-sample-props38.tnef"));
        Assert.Equal(38, m.Properties.Count);
        Assert.Equal("Simple subject", m.NormalizedSubject);
        Assert.Equal("Test21uw2", m.From!.DisplayName);
        Assert.Equal(1252, m.Properties.Find(0x3FDE)!.GetValue());
        Assert.True(m.Body.HasRtf);
        byte[] rtf = m.GetRtfBody()!;   // the sample's own LZFu data, CRC checked
        string text = Encoding.ASCII.GetString(rtf);
        Assert.StartsWith("{\\rtf1", text);
        Assert.Equal(0xAB, rtf.Length); // RAWSIZE in the sample's header
        // The subject property is String8 with a terminator, exactly one removed:
        Assert.Equal("Test21uw2", m.Properties.Find(0x0040)!.GetValue());
    }

    // ---- Typed members, MAPI properties first (T2) -------------------------------------------------------------

    [Fact]
    public void Encapsulated_properties_win_over_legacy_attributes_and_both_stay_readable()
    {
        byte[] tnef = new TnefBuilder()
            .MessageString(Subject, "legacy subject")
            .MessageProps(Prop.Unicode(0x0037, "  MAPI subject "), Prop.Int32(0x0017, 2))
            .Message(Priority, U16(3))
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal("  MAPI subject ", m.Subject);
        Assert.Equal(MapiImportance.High, m.Importance);
        Assert.Contains(m.TnefAttributes!, a => a.Id == Subject);
    }

    [Fact]
    public void Legacy_only_values_fill_the_typed_members()
    {
        var sent = new DateTime(2026, 11, 27, 8, 30, 15);
        byte[] tnef = new TnefBuilder()
            .MessageString(MessageClass, "IPM.Note")
            .Message(From, Trp("Asha Example", "SMTP:asha@example.org"))
            .MessageString(Subject, "Résumé review", 1252)
            .Message(DateSent, Dtr(sent))
            .Message(DateRecd, Dtr(sent.AddMinutes(1)))
            .Message(Priority, U16(1))
            .Message(MessageStatus, new byte[] { 0x20 | 0x80 })
            .MessageString(Body, "Line one\r\nLine two")
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal("Résumé review", m.Subject);
        Assert.Equal("Asha Example", m.From!.DisplayName);
        Assert.Equal("SMTP", m.From.AddressType);
        Assert.Equal("asha@example.org", m.From.EmailAddress);
        Assert.Equal(new DateTimeOffset(sent, TimeSpan.Zero), m.SentTime);
        Assert.Equal(MapiImportance.High, m.Importance);
        // fmsRead, fmsHasAttach, and fmsModified clear means MSGFLAG_UNMODIFIED set ([MS-OXTNEF] 2.1.3.3.8).
        Assert.Equal(MapiMessageFlags.Read | MapiMessageFlags.HasAttachments | MapiMessageFlags.Unmodified, m.Flags);
        Assert.True(m.Body.HasText);
        Assert.Equal("Line one\r\nLine two", m.GetTextBody());
    }

    [Fact]
    public void Legacy_strings_use_the_oem_code_page()
    {
        byte[] tnef = new TnefBuilder(codePage: 1251).MessageString(Subject, "Отчёт", 1251).ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal("Отчёт", m.Subject);
    }

    [Fact]
    public void Mime_code_page_from_the_caller_comes_first()
    {
        // attOemCodepage says 1252, but the outer MIME part said windows-1251 (B10).
        byte[] tnef = new TnefBuilder(codePage: 1252).MessageString(Subject, "Отчёт", 1251)
            .MessageProps(Prop.String8(0x0E1D, "Отчёт", 1251)).ToArray();
        using (var plain = MapiMessage.Open(tnef))
            Assert.NotEqual("Отчёт", plain.Subject);
        using var m = MapiMessage.Open(tnef, new MapiReaderOptions { TnefMimeCodePage = 1251 });
        Assert.Equal("Отчёт", m.Subject);
        Assert.Equal("Отчёт", m.NormalizedSubject);
        m.Properties.Find(0x0E1D)!.GetValue(out var w);
        Assert.Equal(MapiValueWarnings.None, w);
    }

    [Fact]
    public void Mime_code_page_does_not_apply_to_msg_files()
    {
        byte[] msg = new MsgBuilder().Int32(0x3FFD, 1252).String8(0x0037, "caf\u00e9", 1252).ToArray();
        using var m = MapiMessage.Open(msg, new MapiReaderOptions { TnefMimeCodePage = 1251 });
        Assert.Equal("caf\u00e9", m.Subject);
    }

    [Fact]
    public void String8_properties_use_the_oem_code_page_and_unicode_is_exact()
    {
        byte[] tnef = new TnefBuilder(codePage: 932)
            .MessageProps(Prop.String8(0x0E1D, "会議の件", 932), Prop.Unicode(0x0037, "சுவடி  "))
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal("会議の件", m.NormalizedSubject);
        Assert.Equal("சுவடி  ", m.Subject);
    }

    [Fact]
    public void Unknown_legacy_class_is_returned_exactly()
    {
        byte[] tnef = new TnefBuilder().MessageString(MessageClass, "IPM.Note.Custom ").ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal("IPM.Note.Custom ", m.MessageClass);
    }

    [Fact]
    public void Microsoft_mail_v3_prefix_is_ignored_for_the_class_match()
    {
        byte[] tnef = new TnefBuilder().MessageString(MessageClass, "Microsoft Mail v3.0 IPM.Microsoft Schedule.MtgReq").ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal("IPM.Schedule.Meeting.Request", m.MessageClass);
    }

    [Fact]
    public void Security_kind_comes_from_the_message_class()
    {
        foreach (var (cls, kind) in new[] {
            ("IPM.Note.SMIME.MultipartSigned", MapiSecurityKind.SmimeSigned),
            ("IPM.Note.SMIME", MapiSecurityKind.SmimeEncrypted),
            ("IPM.Note.rpmsg.Microsoft.Voicemail", MapiSecurityKind.RightsManaged),
            ("IPM.Note", MapiSecurityKind.None) })
        {
            using var m = MapiMessage.Open(new TnefBuilder().MessageProps(Prop.Unicode(0x001A, cls)).ToArray());
            Assert.Equal(kind, m.Security);
        }
    }

    // ---- Recipients --------------------------------------------------------------------------------------------

    [Fact]
    public void Recipient_table_rows_become_recipients()
    {
        byte[] tnef = new TnefBuilder()
            .Recipients(
                new[] { Prop.Unicode(0x3001, "Ravi Example"), Prop.Unicode(0x3002, "SMTP"), Prop.Unicode(0x3003, "ravi@example.org"), Prop.Int32(0x0C15, 1) },
                new[] { Prop.Unicode(0x3001, "Mei Example"), Prop.Unicode(0x3002, "EX"), Prop.Unicode(0x3003, "/o=Example/cn=mei"),
                        Prop.Unicode(0x39FE, "mei@example.org"), Prop.Int32(0x0C15, 2 | unchecked((int)0x10000000)) },
                new[] { Prop.Int32(0x0C15, 9) })
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal(3, m.Recipients.Count);
        Assert.Equal(MapiRecipientType.To, m.Recipients[0].Type);
        Assert.Equal("ravi@example.org", m.Recipients[0].Address.EmailAddress);
        Assert.Equal(MapiRecipientType.Cc, m.Recipients[1].Type); // resend flag ignored for the type
        Assert.Equal("mei@example.org", m.Recipients[1].Address.SmtpAddress);
        Assert.Equal(MapiRecipientType.Unknown, m.Recipients[2].Type);
        Assert.Equal(9, m.Recipients[2].Properties.Find(0x0C15)!.GetValue());
    }

    // ---- Attachments -------------------------------------------------------------------------------------------

    [Fact]
    public void By_value_attachment_from_properties_is_byte_identical()
    {
        byte[] file = Enumerable.Range(0, 70_000).Select(i => (byte)(i * 31)).ToArray();
        byte[] tnef = new TnefBuilder()
            .BeginAttachment()
            .AttachmentProps(Prop.Int32(0x3705, 1), Prop.Unicode(0x3707, "Quarterly report.pdf"), Prop.Unicode(0x3704, "QUARTE~1.PDF"),
                Prop.Unicode(0x370E, "application/pdf"), Prop.Binary(0x3701, file), Prop.Unicode(0x3712, "img001@example"))
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        var a = Assert.Single(m.Attachments);
        Assert.Equal(MapiAttachmentKind.ByValue, a.Kind);
        Assert.Equal("Quarterly report.pdf", a.FileName);
        Assert.Equal(MapiFileNameWarnings.None, a.FileNameWarnings);
        Assert.Equal(file.Length, a.DataLength);
        Assert.Equal(file, a.ReadAllBytes());
        using var copy = new MemoryStream();
        a.CopyTo(copy);
        Assert.Equal(file, copy.ToArray());
        using var s = a.OpenRead();
        Assert.False(s.CanWrite);
        Assert.Same(a, m.FindAttachmentByContentId("<img001@example>"));
        Assert.Null(m.FindAttachmentByContentId("other"));
    }

    [Fact]
    public void Legacy_attachment_attributes_are_used_when_there_are_no_properties()
    {
        byte[] data = Encoding.ASCII.GetBytes("legacy data");
        var created = new DateTime(2025, 1, 2, 3, 4, 5);
        byte[] tnef = new TnefBuilder()
            .BeginAttachment(position: 42)
            .AttachmentAttr(AttachTitle, Str8("old name.txt"))
            .AttachmentAttr(AttachCreateDate, Dtr(created))
            .AttachmentAttr(AttachData, data)
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        var a = Assert.Single(m.Attachments);
        Assert.Equal(MapiAttachmentKind.ByValue, a.Kind);
        Assert.Equal("old name.txt", a.FileName);
        Assert.Equal(42, a.RenderingPosition);
        Assert.Equal(new DateTimeOffset(created, TimeSpan.Zero), a.CreationTime);
        Assert.Equal(data, a.ReadAllBytes());
        Assert.Equal(4, a.TnefAttributes!.Count);
    }

    [Fact]
    public void Spoofed_attachment_name_is_kept_and_flagged()
    {
        string name = "..\\invoice‮fdp.exe";
        byte[] tnef = new TnefBuilder().BeginAttachment()
            .AttachmentProps(Prop.Int32(0x3705, 1), Prop.Unicode(0x3707, name), Prop.Unicode(0x370E, "application/pdf"), Prop.Binary(0x3701, new byte[] { 1 }))
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        var a = m.Attachments[0];
        Assert.Equal(name, a.FileName);
        Assert.True(a.FileNameWarnings.HasFlag(MapiFileNameWarnings.BidiControl));
        Assert.True(a.FileNameWarnings.HasFlag(MapiFileNameWarnings.DotDotSegment));
        Assert.True(a.FileNameWarnings.HasFlag(MapiFileNameWarnings.ExtensionDiffersFromMimeType));
    }

    [Fact]
    public void Reference_attachment_exposes_the_path_and_has_no_data()
    {
        byte[] tnef = new TnefBuilder().BeginAttachment()
            .AttachmentProps(Prop.Int32(0x3705, 2), Prop.Unicode(0x370D, "\\\\files.example\\share\\plan.xlsx"))
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        var a = m.Attachments[0];
        Assert.Equal(MapiAttachmentKind.ByReference, a.Kind);
        Assert.Equal("\\\\files.example\\share\\plan.xlsx", a.ReferencePath);
        Assert.Null(a.DataLength);
        Assert.Throws<InvalidOperationException>(() => a.ReadAllBytes());
    }

    [Fact]
    public void Ole_storage_attachment_returns_the_object_bytes_after_the_interface_id()
    {
        byte[] storage = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 9, 9 };
        byte[] tnef = new TnefBuilder().BeginAttachment(attachType: 2)
            .AttachmentProps(Prop.Int32(0x3705, 6), Prop.Object(0x3701, IidStorage, storage))
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        var a = m.Attachments[0];
        Assert.Equal(MapiAttachmentKind.OleStorage, a.Kind);
        Assert.Equal(storage, a.ReadAllBytes());
        // The property itself keeps the exact stored content, interface id included.
        Assert.Equal(IidStorage.ToByteArray().Concat(storage).ToArray(), a.Properties.Find(0x3701)!.GetRawBytes().ToArray());
    }

    [Fact]
    public void Ole_storage_object_in_tnef_lists_its_entries()
    {
        var ms = new MemoryStream();
        Chuvadi.Internal.Crypto.CfbContainer.Write(ms, new[] { MsgBuilder.Node("\u0001CompObj", new byte[] { 4, 5, 6 }), MsgBuilder.Node("Contents", new byte[6000]) });
        byte[] tnef = new TnefBuilder().BeginAttachment(attachType: 2)
            .AttachmentProps(Prop.Int32(0x3705, 6), Prop.Object(0x3701, IidStorage, ms.ToArray()))
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        var entries = m.Attachments[0].GetOleStorageEntries();
        Assert.Equal(new byte[] { 4, 5, 6 }, entries.Single(e => e.Name == "\u0001CompObj").ReadAllBytes());
        Assert.Equal(6000, entries.Single(e => e.Name == "Contents").Size);
    }

    [Fact]
    public void Embedded_message_opens_as_a_nested_tnef_stream()
    {
        byte[] inner = new TnefBuilder().MessageProps(Prop.Unicode(0x0037, "Inner subject")).ToArray();
        byte[] tnef = new TnefBuilder().MessageProps(Prop.Unicode(0x0037, "Outer"))
            .BeginAttachment()
            .AttachmentProps(Prop.Int32(0x3705, 5), Prop.Object(0x3701, IidMessage, inner))
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        var a = m.Attachments[0];
        Assert.Equal(MapiAttachmentKind.EmbeddedMessage, a.Kind);
        Assert.Throws<InvalidOperationException>(() => a.ReadAllBytes());
        var child = a.OpenEmbeddedMessage();
        Assert.Equal(1, child.Depth);
        Assert.Equal("Inner subject", child.Subject);
        m.Dispose();
        Assert.Throws<ObjectDisposedException>(() => child.GetTextBody());
    }

    [Fact]
    public void Opening_a_non_message_attachment_as_message_throws()
    {
        byte[] tnef = new TnefBuilder().BeginAttachment().AttachmentProps(Prop.Int32(0x3705, 1), Prop.Binary(0x3701, new byte[] { 1 })).ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Throws<InvalidOperationException>(() => m.Attachments[0].OpenEmbeddedMessage());
    }

    [Fact]
    public void Nesting_beyond_the_limit_throws()
    {
        byte[] current = new TnefBuilder().MessageProps(Prop.Unicode(0x0037, "deepest")).ToArray();
        for (int i = 0; i < 4; i++)
            current = new TnefBuilder().BeginAttachment().AttachmentProps(Prop.Int32(0x3705, 5), Prop.Object(0x3701, IidMessage, current)).ToArray();
        using var m = MapiMessage.Open(current, new MapiReaderOptions { MaxNestingDepth = 3 });
        MapiMessage level = m;
        for (int i = 0; i < 3; i++)
            level = level.Attachments[0].OpenEmbeddedMessage();
        var ex = Assert.Throws<MapiLimitExceededException>(() => level.Attachments[0].OpenEmbeddedMessage());
        Assert.Equal(MapiLimit.NestingDepth, ex.Limit);
        Assert.Equal(4, ex.Actual);
    }

    // ---- Bodies ------------------------------------------------------------------------------------------------

    [Fact]
    public void Html_body_is_returned_exactly_with_the_internet_code_page()
    {
        byte[] html = Encoding.Latin1.GetBytes("<html><body onload=x()>café</body></html>");
        byte[] tnef = new TnefBuilder().MessageProps(Prop.Binary(0x1013, html), Prop.Int32(0x3FDE, 28591)).ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.True(m.Body.HasHtml);
        var body = m.GetHtmlBody()!;
        Assert.Equal(html, body.Bytes.ToArray()); // not sanitised, not decoded
        Assert.Equal(28591, body.CodePage);
    }

    [Fact]
    public void Html_body_stored_as_unicode_string_reports_code_page_1200()
    {
        byte[] tnef = new TnefBuilder().MessageProps(Prop.Unicode(0x1013, "<p>x</p>")).ToArray();
        using var m = MapiMessage.Open(tnef);
        var body = m.GetHtmlBody()!;
        Assert.Equal(1200, body.CodePage);
        Assert.Equal(Encoding.Unicode.GetBytes("<p>x</p>\0"), body.Bytes.ToArray());
    }

    [Fact]
    public void Body_info_without_bodies()
    {
        using var m = MapiMessage.Open(new TnefBuilder().ToArray());
        Assert.False(m.Body.HasText);
        Assert.False(m.Body.HasHtml);
        Assert.False(m.Body.HasRtf);
        Assert.Null(m.GetTextBody());
        Assert.Null(m.GetHtmlBody());
        Assert.Null(m.GetRtfBody());
    }

    [Fact]
    public void Native_body_and_rtf_in_sync()
    {
        using var m = MapiMessage.Open(new TnefBuilder().MessageProps(Prop.Int32(0x1016, 3), Prop.Bool(0x0E1F, true)).ToArray());
        Assert.Equal(MapiNativeBody.Html, m.Body.NativeBody);
        Assert.True(m.Body.RtfInSync);
    }

    // ---- Property encoding -------------------------------------------------------------------------------------

    [Fact]
    public void Named_properties_by_number_and_by_string()
    {
        byte[] tnef = new TnefBuilder().MessageProps(
            Prop.NamedNumber(PsPublicStrings, 0x8580, Prop.Int32(0, 7)),
            Prop.NamedString(PsPublicStrings, "Keywords", Prop.MultiUnicode(0, "red", " blue")))
            .ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal(7, m.Properties.FindNamed(PsPublicStrings, 0x8580u)!.GetValue());
        var kw = m.Properties.FindNamed(PsPublicStrings, "Keywords")!;
        Assert.Equal(new[] { "red", " blue" }, kw.GetValue());
        Assert.Null(m.Properties.FindNamed(PsPublicStrings, "keywords")); // exact, ordinal
    }

    [Fact]
    public void Multi_valued_fixed_and_int16_padding()
    {
        byte[] tnef = new TnefBuilder().MessageProps(Prop.MultiInt32(0x6800, 1, -2, 3), Prop.Int16(0x6801, -5), Prop.Int32(0x6802, 99)).ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal(new[] { 1, -2, 3 }, m.Properties.Find(0x6800)!.GetValue());
        Assert.Equal((short)-5, m.Properties.Find(0x6801)!.GetValue());
        Assert.Equal(99, m.Properties.Find(0x6802)!.GetValue());
    }

    [Fact]
    public void Unicode_property_terminator_removed_exactly_once()
    {
        byte[] tnef = new TnefBuilder().MessageProps(Prop.Unicode(0x0037, "x\0")).ToArray(); // stored "x\0\0"
        using var m = MapiMessage.Open(tnef);
        Assert.Equal("x\0", m.Subject);
    }

    // ---- Hostile input -----------------------------------------------------------------------------------------

    [Fact]
    public void Bad_checksum_throws_integrity_exception_by_default()
    {
        byte[] tnef = new TnefBuilder().Attr(1, Subject, Str8("s"), checksum: 0x1234).ToArray();
        var ex = Assert.Throws<MapiIntegrityException>(() => MapiMessage.Open(tnef));
        Assert.Contains("checksum", ex.Message);
    }

    [Fact]
    public void Bad_checksum_with_verification_off_opens_and_is_reported()
    {
        byte[] tnef = new TnefBuilder().Attr(1, Subject, Str8("s"), checksum: 0x1234).ToArray();
        using var m = MapiMessage.Open(tnef, new MapiReaderOptions { VerifyTnefChecksums = false });
        Assert.Equal("s", m.Subject);
        Assert.False(m.TnefAttributes!.Single(a => a.Id == Subject).ChecksumValid);
    }

    [Fact]
    public void Message_class_checksum_is_not_enforced_but_is_reported()
    {
        byte[] tnef = new TnefBuilder().Attr(1, MessageClass, Str8("IPM.Note"), checksum: 0).ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal("IPM.Note", m.MessageClass);
        Assert.False(m.TnefAttributes!.Single(a => a.Id == MessageClass).ChecksumValid);
    }

    [Fact]
    public void Wrong_tnef_version_is_refused()
    {
        byte[] tnef = new TnefBuilder(header: false).Attr(1, TnefVersion, U32(0x00020000)).ToArray();
        Assert.Throws<MapiUnsupportedException>(() => MapiMessage.Open(tnef));
    }

    [Fact]
    public void Trailing_bytes_are_flagged_reachable_and_warned()
    {
        byte[] head = new TnefBuilder().MessageString(Subject, "ok").ToArray();
        byte[] tnef = new TnefBuilder().MessageString(Subject, "ok").Raw(new byte[] { 0, 0, 0, 0, 0 }).ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.True(m.HasTrailingData);
        Assert.Equal("ok", m.Subject);
        Assert.Equal(head.Length, m.TrailingDataOffset); // D-505: where the unread bytes start
        Assert.Equal(MapiWarningCode.TnefTrailingData, Assert.Single(m.Warnings).Code);
    }

    [Fact]
    public void Known_attribute_cut_short_is_a_format_error()
    {
        byte[] tnef = new TnefBuilder().Attr(1, Subject, Str8("abc"), lengthOverride: 5000).ToArray();
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(tnef));
    }

    [Fact]
    public void Attachment_attribute_before_rend_data_is_a_format_error()
    {
        byte[] tnef = new TnefBuilder().AttachmentAttr(AttachTitle, Str8("x")).ToArray();
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(tnef));
    }

    [Fact]
    public void Unknown_attribute_id_and_level_are_kept()
    {
        byte[] tnef = new TnefBuilder().Attr(7, 0x0006ABCD, new byte[] { 1, 2, 3 }).MessageString(Subject, "after").ToArray();
        using var m = MapiMessage.Open(tnef);
        var odd = m.TnefAttributes!.Single(a => a.Id == 0x0006ABCD);
        Assert.Equal((MapiTnefLevel)7, odd.Level);
        Assert.Equal("after", m.Subject);
    }

    [Fact]
    public void Not_tnef_and_not_cfb_is_a_format_error()
    {
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(Encoding.ASCII.GetBytes("From: someone\r\n")));
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(new byte[] { 0x78, 0x9F, 0x3E }));
    }

    [Fact]
    public void Property_count_lie_is_a_format_error()
    {
        byte[] list = U32(1_000_000).ToArray();
        byte[] tnef = new TnefBuilder().Message(MsgProps, list).ToArray();
        var ex = Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(tnef));
        Assert.Equal(MapiLimit.PropertiesPerObject, ex.Limit);
        byte[] tnef2 = new TnefBuilder().Message(MsgProps, U32(500)).ToArray();
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(tnef2));
    }

    [Fact]
    public void Value_size_lie_is_a_format_error()
    {
        var p = Prop.Binary(0x1013, new byte[] { 1, 2, 3 });
        p.SizeOverride = 9999;
        byte[] tnef = new TnefBuilder().MessageProps(p).ToArray();
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(tnef));
    }

    [Fact]
    public void Single_valued_property_with_two_values_is_a_format_error()
    {
        var p = Prop.Binary(0x1013, new byte[] { 1 });
        p.Values = new[] { new byte[] { 1 }, new byte[] { 2 } };
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(new TnefBuilder().MessageProps(p).ToArray()));
    }

    [Fact]
    public void Undefined_property_type_is_a_format_error()
    {
        var p = new Prop { Id = 0x6000, Type = 0x0099, Values = new[] { new byte[] { 1 } } };
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(new TnefBuilder().MessageProps(p).ToArray()));
    }

    [Fact]
    public void Multi_valued_object_type_is_a_format_error()
    {
        // Fuzz seed 35144046: type 0x100D with no values reached past the end of the value list.
        var p = new Prop { Id = 0x3701, Type = 0x100D, Values = Array.Empty<byte[]>() };
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(new TnefBuilder().BeginAttachment().AttachmentProps(p).ToArray()));
    }

    [Fact]
    public void Multi_value_count_over_the_limit_throws()
    {
        var p = Prop.MultiInt32(0x6800, 1, 2, 3);
        byte[] tnef = new TnefBuilder().MessageProps(p).ToArray();
        var ex = Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(tnef, new MapiReaderOptions { MaxMultiValueElements = 2 }));
        Assert.Equal(MapiLimit.MultiValueElements, ex.Limit);
    }

    [Fact]
    public void Attribute_count_limit()
    {
        var b = new TnefBuilder();
        for (int i = 0; i < 20; i++) b.MessageString(0x00068888, "x");
        var ex = Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(b.ToArray(), new MapiReaderOptions { MaxTnefAttributes = 10 }));
        Assert.Equal(MapiLimit.TnefAttributes, ex.Limit);
    }

    [Fact]
    public void Attribute_size_limit()
    {
        byte[] tnef = new TnefBuilder().Message(Body, new byte[2000]).ToArray();
        var ex = Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(tnef, new MapiReaderOptions { MaxTnefAttributeBytes = 1000 }));
        Assert.Equal(MapiLimit.TnefAttributeBytes, ex.Limit);
    }

    [Fact]
    public void Attachment_count_limits_per_message_and_total()
    {
        var b = new TnefBuilder();
        for (int i = 0; i < 5; i++) b.BeginAttachment();
        Assert.Equal(MapiLimit.Attachments, Assert.Throws<MapiLimitExceededException>(() =>
            MapiMessage.Open(b.ToArray(), new MapiReaderOptions { MaxAttachments = 4 })).Limit);
        Assert.Equal(MapiLimit.TotalAttachments, Assert.Throws<MapiLimitExceededException>(() =>
            MapiMessage.Open(b.ToArray(), new MapiReaderOptions { MaxTotalAttachments = 4 })).Limit);
    }

    [Fact]
    public void Recipient_limit()
    {
        var rows = Enumerable.Range(0, 5).Select(_ => new[] { Prop.Int32(0x0C15, 1) }).ToArray();
        var ex = Assert.Throws<MapiLimitExceededException>(() =>
            MapiMessage.Open(new TnefBuilder().Recipients(rows).ToArray(), new MapiReaderOptions { MaxRecipients = 4 }));
        Assert.Equal(MapiLimit.Recipients, ex.Limit);
    }

    [Fact]
    public void Attachment_data_limit()
    {
        byte[] tnef = new TnefBuilder().BeginAttachment().AttachmentProps(Prop.Int32(0x3705, 1), Prop.Binary(0x3701, new byte[5000])).ToArray();
        var ex = Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(tnef, new MapiReaderOptions { MaxAttachmentBytes = 4096 }));
        Assert.Equal(MapiLimit.AttachmentBytes, ex.Limit);
    }

    [Fact]
    public void Property_size_limit()
    {
        byte[] tnef = new TnefBuilder().MessageProps(Prop.Binary(0x1013, new byte[5000])).ToArray();
        var ex = Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(tnef, new MapiReaderOptions { MaxPropertyBytes = 4096 }));
        Assert.Equal(MapiLimit.PropertyBytes, ex.Limit);
    }

    [Fact]
    public void Input_size_limit_for_bytes_and_non_seekable_stream()
    {
        byte[] tnef = new TnefBuilder().Message(Body, new byte[3000]).ToArray();
        var o = new MapiReaderOptions { MaxInputBytes = 1000 };
        Assert.Equal(MapiLimit.InputBytes, Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(tnef, o)).Limit);
        Assert.Equal(MapiLimit.InputBytes, Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(new NonSeekable(tnef), o)).Limit);
        using var ok = MapiMessage.Open(new NonSeekable(tnef));
        Assert.Equal(MapiFileFormat.Tnef, ok.Format);
    }

    [Fact]
    public void Stream_and_path_overloads()
    {
        byte[] tnef = new TnefBuilder().MessageString(Subject, "via stream").ToArray();
        using (var ms = new MemoryStream(tnef))
        using (var m = MapiMessage.Open(ms))
            Assert.Equal("via stream", m.Subject);
        string path = Path.Combine(Path.GetTempPath(), "chuvadi-mapi-" + Guid.NewGuid().ToString("N") + ".dat");
        File.WriteAllBytes(path, tnef);
        try
        {
            using var m = MapiMessage.Open(path);
            Assert.Equal("via stream", m.Subject);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Cancellation_before_open()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => MapiMessage.Open(new TnefBuilder().ToArray(), cancellationToken: cts.Token));
    }

    [Fact]
    public void IsTnef_sniffs_the_signature()
    {
        Assert.True(MapiMessage.IsTnef(new TnefBuilder().ToArray()));
        Assert.False(MapiMessage.IsTnef(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }));
        Assert.False(MapiMessage.IsTnef(ReadOnlySpan<byte>.Empty));
    }

    private sealed class NonSeekable : Stream
    {
        private readonly MemoryStream _inner;
        public NonSeekable(byte[] data) => _inner = new MemoryStream(data);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, Math.Min(count, 7));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public void Typed_display_to_keeps_a_nul_stored_inside_a_tnef_string()
    {
        // TNEF strings carry their terminator, which the reader drops ([MS-OXTNEF] 2.1.3.4); a NUL stored inside the value
        // is data, and the typed DisplayTo keeps it, with a warning (D-518, Q3), as for .msg.
        byte[] tnef = new TnefBuilder().MessageProps(Prop.Unicode(0x0E04, "Ravi Example\0"), Prop.Unicode(0x0E03, "Mei Example")).ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal("Ravi Example\0", m.DisplayTo);
        Assert.Equal("Mei Example", m.DisplayCc);
        Assert.Equal("DisplayTo", Assert.Single(m.Warnings, x => x.Code == MapiWarningCode.TypedValueTrailingNul).Detail.Split(' ')[0]);
        Assert.Equal("Ravi Example\0", m.Properties.Find(0x0E04)!.GetValue());
    }
}

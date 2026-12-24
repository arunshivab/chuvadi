using System.Text;
using Chuvadi.Mail.Mapi.Tests.TestSupport;

namespace Chuvadi.Mail.Mapi.Tests;

public class MsgTests
{
    private static MsgBuilder Note(string subject = "Ward rota", string? body = null)
    {
        var b = new MsgBuilder()
            .Unicode(0x001A, "IPM.Note")
            .Unicode(0x0037, subject)
            .Unicode(0x0C1A, "Asha Example").Unicode(0x0C1E, "SMTP").Unicode(0x0C1F, "asha@example.org")
            .Unicode(0x0E04, "Ravi Example; Mei Example")
            .Time(0x0039, new DateTimeOffset(2026, 11, 26, 9, 15, 0, TimeSpan.Zero))
            .Time(0x0E06, new DateTimeOffset(2026, 11, 26, 9, 16, 30, TimeSpan.Zero))
            .Int32(0x0017, 2).Int32(0x0036, 3).Int32(0x0E07, 0x11)
            .Unicode(0x1035, "<abc@example.org>")
            .Int32(0x3FDE, 65001);
        if (body is not null) b.Unicode(0x1000, body);
        return b;
    }

    [Fact]
    public void Common_properties_read_exactly()
    {
        using var m = MapiMessage.Open(Note("  Ward  rota ", "Line 1\r\nLine 2  ").ToArray());
        Assert.Equal(MapiFileFormat.Msg, m.Format);
        Assert.Equal("IPM.Note", m.MessageClass);
        Assert.Equal("  Ward  rota ", m.Subject);
        Assert.Equal("Asha Example", m.From!.DisplayName);
        Assert.Equal("asha@example.org", m.From.EmailAddress);
        Assert.Equal("Ravi Example; Mei Example", m.DisplayTo);
        Assert.Equal(new DateTimeOffset(2026, 11, 26, 9, 15, 0, TimeSpan.Zero), m.SentTime);
        Assert.Equal(new DateTimeOffset(2026, 11, 26, 9, 16, 30, TimeSpan.Zero), m.ReceivedTime);
        Assert.Equal(MapiImportance.High, m.Importance);
        Assert.Equal(MapiSensitivity.Confidential, m.Sensitivity);
        Assert.Equal(MapiMessageFlags.Read | MapiMessageFlags.HasAttachments, m.Flags);
        Assert.Equal("<abc@example.org>", m.InternetMessageId);
        Assert.Equal("Line 1\r\nLine 2  ", m.GetTextBody());
        Assert.Null(m.TnefAttributes);
        Assert.Null(m.TnefKey);
        Assert.Equal((uint)6, m.Properties.Find(0x0037)!.Flags);
    }

    [Fact]
    public void Single_valued_unicode_stream_has_no_terminator_and_a_stored_nul_is_kept_and_flagged()
    {
        using var m = MapiMessage.Open(Note().Unicode(0x0E1D, "x\0").ToArray());
        var p = m.Properties.Find(0x0E1D)!;
        Assert.Equal("x\0", p.GetValue(out var w));
        Assert.True(w.HasFlag(MapiValueWarnings.TrailingNull));
    }

    [Fact]
    public void Ansi_message_uses_its_code_page()
    {
        var b = new MsgBuilder().Int32(0x3FFD, 1251).String8(0x0037, "Отчёт за ноябрь", 1251).String8(0x001A, "IPM.Note", 1251);
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Equal("Отчёт за ноябрь", m.Subject);
        var p = m.Properties.Find(0x0037)!;
        Assert.Equal(MapiPropertyType.String8, p.Type);
        p.GetValue(out var w);
        Assert.Equal(MapiValueWarnings.None, w);
    }

    [Fact]
    public void Zero_length_string_stream_reads_as_empty()
    {
        using var m = MapiMessage.Open(Note().Stream(0x003D, 0x001F, Array.Empty<byte>()).ToArray());
        Assert.Equal("", m.SubjectPrefix);
    }

    [Fact]
    public void Html_and_rtf_bodies()
    {
        byte[] html = Encoding.UTF8.GetBytes("<html><script>x()</script><p>Tamil: சுவடி</p></html>");
        byte[] rtf = Encoding.ASCII.GetBytes("{\\rtf1\\ansi\\ansicpg1252 hello}");
        var b = Note().Binary(0x1013, html).Binary(0x1009, LzfuEncoder.Compress(rtf)).Int32(0x1016, 3).Bool(0x0E1F, true);
        using var m = MapiMessage.Open(b.ToArray());
        Assert.True(m.Body.HasHtml);
        Assert.True(m.Body.HasRtf);
        Assert.False(m.Body.HasText);
        Assert.Equal(MapiNativeBody.Html, m.Body.NativeBody);
        Assert.True(m.Body.RtfInSync);
        var h = m.GetHtmlBody()!;
        Assert.Equal(html, h.Bytes.ToArray());
        Assert.Equal(65001, h.CodePage);
        Assert.Equal(rtf, m.GetRtfBody());
    }

    [Fact]
    public void Recipients_in_storage_order_with_types()
    {
        var b = Note();
        b.Recipients.Add(new MsgBuilder().Unicode(0x3001, "Ravi Example").Unicode(0x3002, "SMTP").Unicode(0x3003, "ravi@example.org").Int32(0x0C15, 1));
        b.Recipients.Add(new MsgBuilder().Unicode(0x3001, "Mei Example").Unicode(0x3002, "EX").Unicode(0x3003, "/o=Example/cn=mei")
            .Unicode(0x39FE, "mei@example.org").Int32(0x0C15, 2));
        b.Recipients.Add(new MsgBuilder().Unicode(0x3001, "Audit").Int32(0x0C15, 3));
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Equal(3, m.Recipients.Count);
        Assert.Equal(new[] { MapiRecipientType.To, MapiRecipientType.Cc, MapiRecipientType.Bcc }, m.Recipients.Select(r => r.Type));
        Assert.Equal("EX", m.Recipients[1].Address.AddressType);
        Assert.Equal("mei@example.org", m.Recipients[1].Address.SmtpAddress);
    }

    [Fact]
    public void Recipient_strings_use_the_message_code_page()
    {
        var b = new MsgBuilder().Int32(0x3FFD, 932).String8(0x0037, "件名", 932);
        b.Recipients.Add(new MsgBuilder().String8(0x3001, "田中", 932).Int32(0x0C15, 1));
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Equal("田中", m.Recipients[0].Address.DisplayName);
    }

    [Fact]
    public void By_value_attachment_large_and_small_are_byte_identical()
    {
        byte[] big = Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7 + 3)).ToArray();
        byte[] small = Encoding.ASCII.GetBytes("tiny file in the mini stream");
        var b = Note();
        foreach (var (name, data) in new[] { ("scan.pdf", big), ("note.txt", small) })
        {
            var a = new MsgBuilder.Attachment();
            a.Props.Int32(0x3705, 1).Unicode(0x3707, name).Unicode(0x3704, name.ToUpperInvariant()).Binary(0x3701, data)
                .Unicode(0x370E, name.EndsWith("pdf") ? "application/pdf" : "text/plain").Int32(0x0E20, data.Length + 400);
            b.Attachments.Add(a);
        }
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Equal(2, m.Attachments.Count);
        Assert.Equal(big, m.Attachments[0].ReadAllBytes());
        Assert.Equal(small, m.Attachments[1].ReadAllBytes());
        Assert.Equal(big.Length, m.Attachments[0].DataLength);
        Assert.Equal(big.Length + 400, m.Attachments[0].DeclaredSize);
        Assert.Equal(MapiFileNameWarnings.None, m.Attachments[0].FileNameWarnings);
    }

    [Fact]
    public void Embedded_message_two_levels_with_its_own_attachment()
    {
        var inner2 = new MsgBuilder().Unicode(0x0037, "Level 2");
        var inner1 = new MsgBuilder().Unicode(0x0037, "Level 1");
        var a2 = new MsgBuilder.Attachment { Embedded = inner2 };
        a2.Props.Int32(0x3705, 5).Unicode(0x3001, "Level 2 item");
        inner1.Attachments.Add(a2);
        var b = Note("Top");
        var a1 = new MsgBuilder.Attachment { Embedded = inner1 };
        a1.Props.Int32(0x3705, 5).Unicode(0x3001, "Level 1 item");
        b.Attachments.Add(a1);
        using var m = MapiMessage.Open(b.ToArray());
        var att = m.Attachments[0];
        Assert.Equal(MapiAttachmentKind.EmbeddedMessage, att.Kind);
        var l1 = att.OpenEmbeddedMessage();
        Assert.Equal("Level 1", l1.Subject);
        Assert.Equal(1, l1.Depth);
        var l2 = l1.Attachments[0].OpenEmbeddedMessage();
        Assert.Equal("Level 2", l2.Subject);
        Assert.Equal(2, l2.Depth);
        Assert.Throws<MapiLimitExceededException>(() =>
        {
            using var limited = MapiMessage.Open(b.ToArray(), new MapiReaderOptions { MaxNestingDepth = 1 });
            limited.Attachments[0].OpenEmbeddedMessage().Attachments[0].OpenEmbeddedMessage();
        });
    }

    [Fact]
    public void Ole_storage_attachment_lists_its_entries()
    {
        var a = new MsgBuilder.Attachment
        {
            CustomStorage = new() { MsgBuilder.Node("\u0001CompObj", new byte[] { 1, 2, 3 }), MsgBuilder.Node("WordDocument", new byte[5000]),
                MsgBuilder.Storage("ObjectPool", new() { MsgBuilder.Node("inner", new byte[] { 9 }) }) },
        };
        a.Props.Int32(0x3705, 6).Unicode(0x3001, "Picture (Device Independent Bitmap)");
        var b = Note();
        b.Attachments.Add(a);
        using var m = MapiMessage.Open(b.ToArray());
        var att = m.Attachments[0];
        Assert.Equal(MapiAttachmentKind.OleStorage, att.Kind);
        Assert.Null(att.DataLength);
        var entries = att.GetOleStorageEntries();
        Assert.Contains(entries, e => e.Name == "\u0001CompObj" && e.ReadAllBytes().SequenceEqual(new byte[] { 1, 2, 3 }));
        Assert.Contains(entries, e => e.Path == "ObjectPool/inner" && !e.IsStorage);
        Assert.Contains(entries, e => e.Name == "ObjectPool" && e.IsStorage);
        Assert.Equal(5000, entries.Single(e => e.Name == "WordDocument").Size);
        Assert.Throws<InvalidOperationException>(() => m.Attachments[0].OpenEmbeddedMessage());
    }

    [Fact]
    public void Named_properties_by_number_and_string_and_custom_guid()
    {
        var custom = new Guid("11112222-3333-4444-5555-666677778888");
        var b = Note();
        ushort idNum = b.Name(MsgBuilder.PsPublicStrings, lid: 0x8580);
        ushort idStr = b.Name(custom, name: "x-mailer-note ");
        ushort idMapi = b.Name(MsgBuilder.PsMapi, lid: 0x0001);
        b.Int32(idNum, 42).Unicode(idStr, "value").Int32(idMapi, 7);
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Equal(42, m.Properties.FindNamed(MsgBuilder.PsPublicStrings, 0x8580u)!.GetValue());
        Assert.Equal("value", m.Properties.FindNamed(custom, "x-mailer-note ")!.GetValue());
        Assert.Equal(7, m.Properties.FindNamed(MsgBuilder.PsMapi, 1u)!.GetValue());
    }

    [Fact]
    public void Multi_valued_strings_binaries_and_integers()
    {
        var b = Note().MultiUnicode(0x6800, "first", " second ", "").MultiBinary(0x6801, new byte[] { 1 }, new byte[] { 2, 3 }).MultiInt32(0x6802, 5, -6);
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Equal(new[] { "first", " second ", "" }, m.Properties.Find(0x6800)!.GetValue());
        var bins = (byte[][])m.Properties.Find(0x6801)!.GetValue()!;
        Assert.Equal(new byte[] { 2, 3 }, bins[1]);
        Assert.Equal(new[] { 5, -6 }, m.Properties.Find(0x6802)!.GetValue());
        Assert.Equal(2, m.Properties.Find(0x6802)!.GetRawElements().Count);
    }

    [Fact]
    public void Read_from_seekable_stream_in_place_and_from_a_path()
    {
        byte[] file = Note("from a stream").ToArray();
        var ms = new MemoryStream(file);
        using (var m = MapiMessage.Open(ms))
            Assert.Equal("from a stream", m.Subject);
        Assert.True(ms.CanRead); // left open by the message

        // A .msg inside a larger stream, starting at its current position.
        var prefixed = new MemoryStream(new byte[] { 7, 7, 7 }.Concat(file).ToArray()) { Position = 3 };
        using (var m = MapiMessage.Open(prefixed))
            Assert.Equal("from a stream", m.Subject);

        string path = Path.Combine(Path.GetTempPath(), "chuvadi-mapi-" + Guid.NewGuid().ToString("N") + ".msg");
        File.WriteAllBytes(path, file);
        try
        {
            using (var m = MapiMessage.Open(path))
                Assert.Equal("from a stream", m.Subject);
            File.Delete(path); // the file is closed once the message is disposed
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void IsMsg_sniffs_structure()
    {
        Assert.True(MapiMessage.IsMsg(Note().ToArray()));
        var notMsg = new MemoryStream();
        Chuvadi.Internal.Crypto.CfbContainer.Write(notMsg, new[] { MsgBuilder.Node("WordDocument", new byte[10]) });
        Assert.False(MapiMessage.IsMsg(notMsg.ToArray()));
        Assert.False(MapiMessage.IsMsg(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0 }));
        Assert.False(MapiMessage.IsMsg(new byte[] { 0x78, 0x9F, 0x3E, 0x22 }));
    }

    // ---- Hostile structure -------------------------------------------------------------------------------------

    [Fact]
    public void Compound_file_that_is_not_a_message_names_what_was_found()
    {
        var ms = new MemoryStream();
        Chuvadi.Internal.Crypto.CfbContainer.Write(ms, new[] { MsgBuilder.Node("WordDocument", new byte[10]) });
        var ex = Assert.Throws<MapiFormatException>(() => MapiMessage.Open(ms.ToArray()));
        Assert.Contains("not a stored message", ex.Message);
    }

    [Fact]
    public void Broken_compound_file_maps_to_format_exception()
    {
        byte[] file = Note().ToArray();
        file[0x30] = 0xFF; file[0x31] = 0xFF; file[0x32] = 0xFF; file[0x33] = 0x7F; // first directory sector out of range
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(file));
    }

    [Fact]
    public void Property_stream_not_whole_entries_is_a_format_error()
    {
        var b = Note();
        b.HeaderSizeOverride = 28;
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(b.ToArray()));
    }

    [Fact]
    public void Declared_size_disagreeing_with_stream_is_a_format_error()
    {
        var ex = Assert.Throws<MapiFormatException>(() => MapiMessage.Open(Note().Stream(0x0E1D, 0x001F, Encoding.Unicode.GetBytes("abc"), declaredSize: 99).ToArray()));
        Assert.Contains("entry gives a size of 99, so its stream should hold 97 bytes, but it holds 6", ex.Message);
    }

    // ---- D-437, R1: 8-bit strings that carry their own NUL, the entry giving the stream's size ---------------------

    private static byte[] Latin1(string s) => Encoding.Latin1.GetBytes(s);

    [Fact]
    public void String8_with_its_own_nul_and_the_streams_size_is_read_as_stored()
    {
        byte[] stored = Latin1("IPM.Note\0");
        var b = new MsgBuilder().Stream(0x001A, 0x001E, stored, declaredSize: (uint)stored.Length)
                                .Stream(0x0E1D, 0x001E, Latin1("\0"), declaredSize: 1); // an empty value, as written by that writer
        using var m = MapiMessage.Open(b.ToArray());
        var p = m.Properties.Find(0x001A)!;
        Assert.Equal("IPM.Note\0", p.GetValue(out MapiValueWarnings w)); // exactly as stored
        Assert.True(w.HasFlag(MapiValueWarnings.TrailingNull));
        Assert.Equal(stored, p.GetRawBytes().ToArray());
        Assert.Equal("\0", m.Properties.Find(0x0E1D)!.GetValue());
    }

    [Theory]
    [InlineData("abc", 3)]   // same size, but no NUL at the end: refused
    [InlineData("ab\0", 2)] // a NUL, but the entry gives neither form
    [InlineData("ab\0", 5)]
    public void Other_string8_size_mismatches_are_still_refused(string stored, uint declared)
    {
        var ex = Assert.Throws<MapiFormatException>(() => MapiMessage.Open(Note().Stream(0x0E1D, 0x001E, Latin1(stored), declaredSize: declared).ToArray()));
        Assert.Contains($"entry gives a size of {declared}, so its stream should hold {Math.Max(declared - 1, 0)} bytes, but it holds {stored.Length}", ex.Message);
    }

    [Fact]
    public void Unicode_strings_do_not_get_the_extra_form()
    {
        byte[] stored = Encoding.Unicode.GetBytes("abc\0");
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(Note().Stream(0x0E1D, 0x001F, stored, declaredSize: (uint)stored.Length).ToArray()));
    }

    // ---- D-518 (Q3, replacing D-437 R2): typed DisplayTo, DisplayCc and DisplayBcc are exactly as stored -----------

    [Fact]
    public void Typed_display_lines_keep_a_stored_trailing_nul_and_warn()
    {
        var b = new MsgBuilder().Unicode(0x001A, "IPM.Note").Unicode(0x0E04, "Ravi Example\0").Unicode(0x0E03, "Mei Example\0\0")
                                .Unicode(0x0E02, "Bcc Example\0");
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Equal("Ravi Example\0", m.DisplayTo);
        Assert.Equal("Mei Example\0\0", m.DisplayCc);
        Assert.Equal("Bcc Example\0", m.DisplayBcc);
        Assert.Equal(new[] { "DisplayTo", "DisplayCc", "DisplayBcc" },
            m.Warnings.Where(x => x.Code == MapiWarningCode.TypedValueTrailingNul).Select(x => x.Detail.Split(' ')[0]));
        Assert.Equal("Ravi Example\0", m.Properties.Find(0x0E04)!.GetValue(out MapiValueWarnings w));
        Assert.True(w.HasFlag(MapiValueWarnings.TrailingNull));
        Assert.Equal(Encoding.Unicode.GetBytes("Ravi Example\0"), m.Properties.Find(0x0E04)!.GetRawBytes().ToArray());
    }

    [Fact]
    public void Typed_display_to_without_a_nul_is_unchanged()
    {
        using var m = MapiMessage.Open(new MsgBuilder().Unicode(0x0E04, "").Unicode(0x0E03, "x").ToArray());
        Assert.Equal("", m.DisplayTo);
        Assert.Equal("x", m.DisplayCc);
    }

    [Fact]
    public void Missing_value_stream_is_a_format_error()
    {
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(Note().Stream(0x0E1D, 0x001F, Encoding.Unicode.GetBytes("abc"), omitStream: true).ToArray()));
    }

    [Fact]
    public void Missing_properties_stream_in_attachment_is_a_format_error()
    {
        var b = Note();
        var a = new MsgBuilder.Attachment();
        a.Props.OmitPropertiesStream = true;
        b.Attachments.Add(a);
        Assert.Throws<MapiFormatException>(() => MapiMessage.Open(b.ToArray()));
    }

    [Fact]
    public void Limits_on_properties_recipients_attachments_and_named_properties()
    {
        var b = Note();
        for (int i = 0; i < 6; i++) b.Recipients.Add(new MsgBuilder().Int32(0x0C15, 1));
        for (int i = 0; i < 6; i++) { var a = new MsgBuilder.Attachment(); a.Props.Int32(0x3705, 0); b.Attachments.Add(a); }
        for (int i = 0; i < 6; i++) b.Name(MsgBuilder.PsPublicStrings, lid: (uint)i);
        byte[] file = b.ToArray();
        Assert.Equal(MapiLimit.Recipients, Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(file, new MapiReaderOptions { MaxRecipients = 5 })).Limit);
        Assert.Equal(MapiLimit.Attachments, Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(file, new MapiReaderOptions { MaxAttachments = 5 })).Limit);
        Assert.Equal(MapiLimit.TotalAttachments, Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(file, new MapiReaderOptions { MaxTotalAttachments = 5 })).Limit);
        Assert.Equal(MapiLimit.NamedProperties, Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(file, new MapiReaderOptions { MaxNamedProperties = 5 })).Limit);
        Assert.Equal(MapiLimit.PropertiesPerObject, Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(file, new MapiReaderOptions { MaxPropertiesPerObject = 5 })).Limit);
        using var ok = MapiMessage.Open(file);
        Assert.Equal(6, ok.Recipients.Count);
    }

    [Fact]
    public void Attachment_and_property_size_limits_apply_when_read()
    {
        var b = Note().Binary(0x1013, new byte[10_000]);
        var a = new MsgBuilder.Attachment();
        a.Props.Int32(0x3705, 1).Binary(0x3701, new byte[20_000]);
        b.Attachments.Add(a);
        using var m = MapiMessage.Open(b.ToArray(), new MapiReaderOptions { MaxPropertyBytes = 5_000, MaxAttachmentBytes = 15_000 });
        Assert.Equal(MapiLimit.PropertyBytes, Assert.Throws<MapiLimitExceededException>(() => m.GetHtmlBody()).Limit);
        Assert.Equal(MapiLimit.AttachmentBytes, Assert.Throws<MapiLimitExceededException>(() => m.Attachments[0].ReadAllBytes()).Limit);
    }

    [Fact]
    public void Directory_entry_and_input_limits_map_from_the_shared_reader()
    {
        byte[] file = Note().ToArray();
        Assert.Equal(MapiLimit.DirectoryEntries, Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(file, new MapiReaderOptions { MaxDirectoryEntries = 2 })).Limit);
        Assert.Equal(MapiLimit.InputBytes, Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(file, new MapiReaderOptions { MaxInputBytes = 1000 })).Limit);
        Assert.Equal(MapiLimit.InputBytes, Assert.Throws<MapiLimitExceededException>(() => MapiMessage.Open(new MemoryStream(file), new MapiReaderOptions { MaxInputBytes = 1000 })).Limit);
    }

    [Fact]
    public void Multi_valued_length_disagreeing_with_value_stream_is_a_format_error()
    {
        var b = Note();
        b.ExtraNodes.Clear();
        b.MultiUnicode(0x6800, "ab");
        // Rewrite the value stream with a different length than the length stream says.
        var file = b.ToArray();
        using var ok = MapiMessage.Open(file);
        Assert.Equal(new[] { "ab" }, ok.Properties.Find(0x6800)!.GetValue());

        var bad = new MsgBuilder().Stream(0x6800, 0x101F, BitConverter.GetBytes(100));
        bad.ExtraNodes.Add(MsgBuilder.Node("__substg1.0_6800101F-00000000", Encoding.Unicode.GetBytes("ab\0")));
        using var m = MapiMessage.Open(bad.ToArray());
        Assert.Throws<MapiFormatException>(() => m.Properties.Find(0x6800)!.GetValue());
    }

    [Fact]
    public void Dispose_closes_and_blocks_further_reads()
    {
        var b = Note(body: "text");
        var a = new MsgBuilder.Attachment();
        a.Props.Int32(0x3705, 1).Binary(0x3701, new byte[10]);
        b.Attachments.Add(a);
        var m = MapiMessage.Open(b.ToArray());
        var att = m.Attachments[0];
        m.Dispose();
        Assert.Throws<ObjectDisposedException>(() => m.GetTextBody());
        Assert.Throws<ObjectDisposedException>(() => att.ReadAllBytes());
        m.Dispose(); // twice is fine
    }
}

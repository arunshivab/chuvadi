using System.Text;
using Chuvadi.Mail.Mapi.Tests.TestSupport;
using static Chuvadi.Mail.Mapi.Tests.TestSupport.TnefBuilder;

namespace Chuvadi.Mail.Mapi.Tests;

/// <summary>
/// D-505 (approved D-507): nothing a file holds is skipped, approximated or dropped without a warning, and whatever the
/// model has no slot for stays reachable. One test (or more) per gap in the self-inventory, in its order.
/// </summary>
public class WarningsTests
{
    private static byte[] A(string rtf) => Encoding.Latin1.GetBytes(rtf);
    private static MapiWarning[] Of(IEnumerable<MapiWarning> w, MapiWarningCode code) => w.Where(x => x.Code == code).ToArray();
    private static MsgBuilder Note() => new MsgBuilder().Unicode(0x001A, "IPM.Note").Unicode(0x0037, "s");

    private static MapiMessage MsgWithRtf(string rtf, byte[]? afterCompressed = null)
    {
        byte[] compressed = LzfuEncoder.Compress(A(rtf));
        if (afterCompressed is not null)
            compressed = compressed.Concat(afterCompressed).ToArray();
        return MapiMessage.Open(Note().Binary(0x1009, compressed).ToArray());
    }

    private static (string Html, IReadOnlyList<MapiWarning> Warnings) Html(string rtf)
    {
        using var m = MsgWithRtf(rtf);
        var h = m.GetHtmlFromRtf(out var w);
        return (Encoding.UTF8.GetString(h!.Bytes.Span), w);
    }

    private static (string Text, IReadOnlyList<MapiWarning> Warnings) Text(string rtf)
    {
        using var m = MsgWithRtf(rtf);
        string t = m.GetTextFromRtf(out var w)!;
        return (t, w);
    }

    // ---- A clean file reports nothing ---------------------------------------------------------------------------

    [Fact]
    public void A_clean_msg_reports_nothing_and_one_unnamed_stream_reports_exactly_one()
    {
        var b = Note();
        b.Recipients.Add(new MsgBuilder().Unicode(0x3001, "Ravi").Int32(0x0C15, 1));
        var att = new MsgBuilder.Attachment();
        att.Props.Int32(0x3705, 5).Fixed(0x3701, 0x000D, BitConverter.GetBytes(0xFFFFFFFFu));
        att.Embedded = new MsgBuilder().Unicode(0x001A, "IPM.Note").Unicode(0x0037, "inner");
        b.Attachments.Add(att);
        var file = new MsgBuilder.Attachment();
        file.Props.Int32(0x3705, 1).Binary(0x3701, new byte[] { 1, 2, 3 });
        b.Attachments.Add(file);
        ushort named = b.Name(MsgBuilder.PsPublicStrings, name: "X-Custom");
        b.Unicode(named, "v");
        using (var m = MapiMessage.Open(b.ToArray()))
        {
            Assert.Empty(m.Warnings);
            using var inner = m.Attachments[0].OpenEmbeddedMessage();
            Assert.Empty(inner.Warnings);
        }
        // The same file with one stream no entry names reports exactly that one thing.
        b.ExtraNodes.Add(MsgBuilder.Node("side", new byte[] { 1 }));
        using var extra = MapiMessage.Open(b.ToArray());
        Assert.Equal(MapiWarningCode.UnreferencedEntry, Assert.Single(extra.Warnings).Code);
    }

    // ---- M1: streams and storages no entry names --------------------------------------------------------------

    [Fact]
    public void Unreferenced_stream_is_warned_and_reachable()
    {
        byte[] side = { 9, 8, 7, 6 };
        var b = Note();
        b.ExtraNodes.Add(MsgBuilder.Node("Olk10SideProps_0001", side));
        using var m = MapiMessage.Open(b.ToArray());
        var w = Assert.Single(Of(m.Warnings, MapiWarningCode.UnreferencedEntry));
        Assert.Equal("/Olk10SideProps_0001", w.Path);
        var entry = Assert.Single(m.GetStorageEntries()!, e => e.Name == "Olk10SideProps_0001");
        Assert.Equal(side, entry.ReadAllBytes());
        using var tnef = MapiMessage.Open(new TnefBuilder().MessageString(Subject, "x").ToArray());
        Assert.Null(tnef.GetStorageEntries()); // a TNEF stream has no storage
    }

    [Fact]
    public void Stream_beside_an_inline_value_and_a_badly_numbered_storage_are_unreferenced()
    {
        var b = Note().Int32(0x0E07, 1);
        b.ExtraNodes.Add(MsgBuilder.Node("__substg1.0_0E070003", new byte[] { 1 }));              // an Int32 is stored inline
        b.ExtraNodes.Add(MsgBuilder.Storage("__recip_version1.0_#ZZZZZZZZ", new List<Chuvadi.Internal.Crypto.CfbContainer.Node>()));
        using var m = MapiMessage.Open(b.ToArray());
        var paths = Of(m.Warnings, MapiWarningCode.UnreferencedEntry).Select(x => x.Path).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "/__recip_version1.0_#ZZZZZZZZ", "/__substg1.0_0E070003" }, paths);
        Assert.Empty(m.Recipients);
    }

    [Fact]
    public void Unreferenced_stream_in_a_recipient_or_attachment_storage_is_warned()
    {
        var b = Note();
        var r = new MsgBuilder().Unicode(0x3001, "Ravi");
        r.ExtraNodes.Add(MsgBuilder.Node("extra", new byte[] { 1 }));
        b.Recipients.Add(r);
        var a = new MsgBuilder.Attachment();
        a.Props.Int32(0x3705, 1);
        a.Props.ExtraNodes.Add(MsgBuilder.Node("__substg1.0_7FFF0102", new byte[] { 2 }));
        b.Attachments.Add(a);
        using var m = MapiMessage.Open(b.ToArray());
        var paths = Of(m.Warnings, MapiWarningCode.UnreferencedEntry).Select(x => x.Path).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "/__attach_version1.0_#00000000/__substg1.0_7FFF0102", "/__recip_version1.0_#00000000/extra" }, paths);
    }

    // ---- M2: the header's counts -------------------------------------------------------------------------------

    [Fact]
    public void Header_counts_are_exposed_and_a_mismatch_is_warned()
    {
        var b = Note();
        b.Recipients.Add(new MsgBuilder().Unicode(0x3001, "Ravi"));
        b.PatchHeader = h => { BitConverter.GetBytes(7u).CopyTo(h, 8); BitConverter.GetBytes(3u).CopyTo(h, 16); };
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Equal(3u, m.StoredRecipientCount);
        Assert.Equal(0u, m.StoredAttachmentCount);
        Assert.Equal(7u, m.StoredNextRecipientId);
        Assert.Equal(0u, m.StoredNextAttachmentId);
        Assert.Single(m.Recipients);
        var w = Assert.Single(Of(m.Warnings, MapiWarningCode.CountMismatch));
        Assert.Contains("3 recipient(s); 1 recipient storage(s)", w.Detail);
        using var tnef = MapiMessage.Open(new TnefBuilder().MessageString(Subject, "x").ToArray());
        Assert.Null(tnef.StoredRecipientCount);
        Assert.Null(tnef.StoredAttachmentCount);
    }

    // ---- M3: object storages the model has no slot for ---------------------------------------------------------

    [Fact]
    public void Object_property_on_a_message_is_reachable_and_warned()
    {
        byte[] contents = { 5, 4, 3 };
        var b = Note().Fixed(0x6789, 0x000D, BitConverter.GetBytes(0xFFFFFFFFu));
        b.ExtraNodes.Add(MsgBuilder.Storage("__substg1.0_6789000D",
            new List<Chuvadi.Internal.Crypto.CfbContainer.Node> { MsgBuilder.Node("Contents", contents) }));
        using var m = MapiMessage.Open(b.ToArray());
        var w = Assert.Single(m.Warnings);
        Assert.Equal(MapiWarningCode.ObjectStorageProperty, w.Code);
        Assert.Contains("0x6789000D", w.Detail);
        var entries = m.Properties.Find(0x6789)!.GetObjectStorageEntries()!;
        Assert.Equal(contents, Assert.Single(entries, e => e.Name == "Contents").ReadAllBytes());
        Assert.Null(m.Properties.Find(0x0037)!.GetObjectStorageEntries()); // not an object
        byte[] tnef = new TnefBuilder().MessageProps(Prop.Object(0x6789, Guid.NewGuid(), new byte[] { 1 })).ToArray();
        using var t = MapiMessage.Open(tnef);
        var p = t.Properties.Find(0x6789)!;
        Assert.Null(p.GetObjectStorageEntries());
        Assert.False(p.GetRawBytes().IsEmpty); // a TNEF object's bytes are its raw bytes
    }

    // ---- M4: reserved bytes ---------------------------------------------------------------------------------------

    [Fact]
    public void Non_zero_reserved_bytes_are_counted_not_warned()
    {
        // D-518 (Q1): a count on the message (1 header + 2 entries), not a warning.
        var b = Note().Fixed(0x0E07, 0x0003, new byte[] { 1, 0, 0, 0, 0xEE, 0, 0, 0 });
        b.PatchHeader = h => h[0] = 0x55;
        var r = new MsgBuilder().Fixed(0x0C15, 0x0003, new byte[] { 1, 0, 0, 0, 0, 0, 0, 0x77 });
        b.Recipients.Add(r);
        using var m = MapiMessage.Open(b.ToArray());
        Assert.Equal(3, m.NonZeroReservedCount);
        Assert.Empty(m.Warnings);
        Assert.Equal(1, m.Properties.Find(0x0E07)!.GetValue()); // the value itself is unaffected
        using (var clean = MapiMessage.Open(Note().ToArray())) Assert.Equal(0, clean.NonZeroReservedCount);
    }

    // ---- M5: duplicate property ids ------------------------------------------------------------------------------

    [Fact]
    public void Duplicate_property_is_warned_in_msg_and_tnef()
    {
        using (var m = MapiMessage.Open(Note().Int32(0x0017, 2).Int32(0x0017, 0).ToArray()))
        {
            var w = Assert.Single(Of(m.Warnings, MapiWarningCode.DuplicateProperty));
            Assert.Contains("0x0017 appears 2 times", w.Detail);
            Assert.Equal(MapiImportance.High, m.Importance); // the first
            Assert.Equal(2, m.Properties.Count(p => p.Id == 0x0017));
        }
        byte[] tnef = new TnefBuilder().MessageProps(Prop.Int32(0x0017, 0), Prop.Unicode(0x0017, "x")).ToArray();
        using var t = MapiMessage.Open(tnef);
        Assert.Single(Of(t.Warnings, MapiWarningCode.DuplicateProperty));
    }

    // ---- T1: trailing TNEF bytes ---------------------------------------------------------------------------------

    [Fact]
    public void Tnef_trailing_data_offset_is_exposed_and_warned()
    {
        byte[] head = new TnefBuilder().MessageString(Subject, "ok").ToArray();
        byte[] tnef = head.Concat(new byte[] { 1, 2, 3 }).ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal(head.Length, m.TrailingDataOffset);
        var w = Assert.Single(Of(m.Warnings, MapiWarningCode.TnefTrailingData));
        Assert.Equal(head.Length, w.Offset);
        Assert.Equal(new byte[] { 1, 2, 3 }, tnef.AsSpan((int)m.TrailingDataOffset!.Value).ToArray());
    }

    // ---- T2: TNEF padding ----------------------------------------------------------------------------------------

    [Fact]
    public void Non_zero_tnef_padding_is_warned_and_zero_padding_is_not()
    {
        var odd = Prop.Binary(0x3FFE, new byte[] { 1, 2, 3 });
        using (var clean = MapiMessage.Open(new TnefBuilder().MessageProps(odd).ToArray()))
            Assert.Empty(clean.Warnings);
        var dirty = Prop.Binary(0x3FFE, new byte[] { 1, 2, 3 });
        dirty.PadFill = 0xAB;
        using var m = MapiMessage.Open(new TnefBuilder().MessageProps(dirty).ToArray());
        Assert.Single(Of(m.Warnings, MapiWarningCode.NonZeroPadding));
        Assert.Equal(new byte[] { 1, 2, 3 }, m.Properties.Find(0x3FFE)!.GetRawBytes().ToArray());
    }

    // ---- T3: old-style values that can't be read -------------------------------------------------------------

    [Fact]
    public void Unreadable_legacy_date_and_from_are_warned()
    {
        byte[] badDate = Dtr(new DateTime(2024, 1, 2, 3, 4, 5));
        badDate[2] = 13; // month 13
        byte[] tnef = new TnefBuilder().Message(DateSent, badDate).Message(From, new byte[] { 9, 9, 9, 9, 9, 9, 9, 9 }).ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Null(m.SentTime);
        Assert.Null(m.From);
        var w = Of(m.Warnings, MapiWarningCode.LegacyValueUnreadable).Select(x => x.Detail).ToArray();
        Assert.Equal(2, w.Length);
        Assert.Contains(w, d => d.Contains("attDateSent"));
        Assert.Contains(w, d => d.Contains("attFrom"));
    }

    // ---- T4: the old-style class mapping -------------------------------------------------------------------------

    [Fact]
    public void Mapped_legacy_class_is_warned_only_when_the_typed_value_uses_it()
    {
        using (var m = MapiMessage.Open(new TnefBuilder().MessageString(MessageClass, "IPM.Microsoft Mail.Note").ToArray()))
        {
            Assert.Equal("IPM.Note", m.MessageClass);
            var w = Assert.Single(Of(m.Warnings, MapiWarningCode.LegacyClassMapped));
            Assert.Contains("\"IPM.Microsoft Mail.Note\"", w.Detail);
        }
        byte[] withProperty = new TnefBuilder().MessageString(MessageClass, "IPM.Microsoft Mail.Note")
            .MessageProps(Prop.Unicode(0x001A, "IPM.Note.Custom")).ToArray();
        using var p = MapiMessage.Open(withProperty);
        Assert.Equal("IPM.Note.Custom", p.MessageClass);
        Assert.Empty(Of(p.Warnings, MapiWarningCode.LegacyClassMapped));
    }

    // ---- R1: bytes after COMPSIZE ---------------------------------------------------------------------------------

    [Fact]
    public void Bytes_after_the_compressed_rtf_are_warned()
    {
        using var m = MsgWithRtf("{\\rtf1 x}", afterCompressed: new byte[] { 0xCC, 0xDD });
        byte[] rtf = m.GetRtfBody(out var w)!;
        Assert.Equal(A("{\\rtf1 x}"), rtf);
        var one = Assert.Single(w);
        Assert.Equal(MapiWarningCode.CompressedRtfTrailingBytes, one.Code);
        Assert.Contains("2 byte(s)", one.Detail);
    }

    // ---- D1: pictures, objects, binary data ---------------------------------------------------------------------

    [Fact]
    public void Pictures_objects_and_binary_outside_htmlrtf_are_warned_and_inside_are_not()
    {
        var (html, w) = Html("{\\rtf1\\fromhtml1 a{\\pict\\pngblip 89}{\\*\\shppict{\\pict 00}}{\\object{\\*\\objdata 01}}\\bin2 xyb"
                             + "{\\htmlrtf {\\pict 00}\\htmlrtf0 }c}");
        Assert.Equal("abc", html);
        Assert.Contains("2 picture group(s)", Assert.Single(Of(w, MapiWarningCode.PictureOmitted)).Detail);
        Assert.Contains("1 embedded object", Assert.Single(Of(w, MapiWarningCode.ObjectOmitted)).Detail);
        Assert.Contains("1 \\bin data block", Assert.Single(Of(w, MapiWarningCode.BinaryOmitted)).Detail);
    }

    // ---- D2: field instructions ----------------------------------------------------------------------------------

    [Fact]
    public void Field_instruction_is_warned_with_its_exact_text()
    {
        var (text, w) = Text("{\\rtf1\\fromtext {\\field{\\*\\fldinst {HYPERLINK \"https://example.org/a  b\" }}{\\fldrslt link}} after}");
        Assert.Equal("link after", text);
        var one = Assert.Single(Of(w, MapiWarningCode.FieldInstructionOmitted));
        Assert.EndsWith("The instruction as stored: HYPERLINK \"https://example.org/a  b\" ", one.Detail); // double space kept
    }

    // ---- D3: destinations with readable text ----------------------------------------------------------------------

    [Fact]
    public void Text_destinations_are_warned_by_name()
    {
        var (text, w) = Text("{\\rtf1\\fromtext body{\\header Head}{\\*\\annotation note}{\\footer F1}{\\footer F2}}");
        Assert.Equal("body", text);
        var details = Of(w, MapiWarningCode.TextDestinationOmitted).Select(x => x.Detail).ToArray();
        Assert.Equal(3, details.Length); // \*\annotation too: \* lets a reader skip it, but its text is not in the output
        Assert.Contains(details, d => d.StartsWith("1 \\annotation"));
        Assert.Contains(details, d => d.StartsWith("1 \\header"));
        Assert.Contains(details, d => d.StartsWith("2 \\footer"));
    }

    // ---- D4: character control words are rendered; breaks are warned ------------------------------------------------

    [Fact]
    public void Joiners_and_direction_marks_become_their_characters()
    {
        var (text, w) = Text("{\\rtf1\\fromtext a\\zwj b\\zwnj c\\zwbo d\\zwnbo e\\ltrmark f\\rtlmark g}");
        Assert.Equal("a‍b‌c​d﻿e‎f‏g", text);
        Assert.Empty(w);
    }

    [Fact]
    public void Malayalam_chillu_keeps_its_zero_width_joiner_in_html()
    {
        // ന + ് + ZWJ (the old chillu n): without the joiner the text reads differently.
        var (html, _) = Html("{\\rtf1\\fromhtml1 \\u3368?\\u3405?\\zwj x}");
        Assert.Equal("ന്‍x", html);
    }

    [Fact]
    public void Page_section_column_cell_and_row_breaks_are_warned()
    {
        var (text, w) = Text("{\\rtf1\\fromtext a\\page b\\sect c\\column d\\cell e\\row f}");
        Assert.Equal("abcdef", text);
        Assert.Contains("5 page, section", Assert.Single(Of(w, MapiWarningCode.StructureOmitted)).Detail);
    }

    // ---- D5: \*\mhtmltag -------------------------------------------------------------------------------------------

    [Fact]
    public void Mhtmltag_groups_are_counted()
    {
        var (html, w) = Html("{\\rtf1\\fromhtml1 {\\*\\mhtmltag84 <img src=\"cid:x\">}{\\*\\htmltag84 <img src=\"x.png\">}{\\*\\mhtmltag84 y}}");
        Assert.Equal("<img src=\"x.png\">", html);
        Assert.Contains("2 \\*\\mhtmltag", Assert.Single(Of(w, MapiWarningCode.MhtmlTagSkipped)).Detail);
    }

    // ---- D6: replacement characters -------------------------------------------------------------------------------

    [Fact]
    public void Undecodable_bytes_and_lone_surrogates_are_warned()
    {
        var (html, w) = Html("{\\rtf1\\ansicpg932\\fromhtml1 a{\\'81}b\\u-10179?c}"); // a lead byte alone; U+D83D alone
        Assert.Equal("a�b�c", html);
        Assert.Single(Of(w, MapiWarningCode.InvalidBytesReplaced));
        Assert.Contains("1 lone surrogate", Assert.Single(Of(w, MapiWarningCode.LoneSurrogateReplaced)).Detail);
    }

    [Fact]
    public void Text_in_a_font_whose_charset_names_no_code_page_is_warned()
    {
        // \fcharset 2 is the symbol set: no code page, so its bytes are decoded with the default code page.
        var (text, w) = Text("{\\rtf1\\fromtext {\\fonttbl{\\f0\\fcharset0 Arial;}{\\f1\\fcharset2 Symbol;}{\\f2\\fcharset1 Any;}}\\f0 x\\f2 y\\f1 \\'61}");
        Assert.Equal("xya", text);
        var one = Assert.Single(Of(w, MapiWarningCode.RtfCharsetWithoutCodePage)); // font 2 (DEFAULT_CHARSET) is not reported
        Assert.Contains("font 1, whose \\fcharset 2", one.Detail);
    }

    // ---- D7: truncated and over-long RTF -------------------------------------------------------------------------

    [Fact]
    public void Truncated_and_trailing_rtf_are_warned()
    {
        var (a, wa) = Html("{\\rtf1\\fromhtml1 partial");
        Assert.Equal("partial", a);
        Assert.Single(Of(wa, MapiWarningCode.RtfTruncated));
        var (b, wb) = Html("{\\rtf1\\fromhtml1 x}garbage");
        Assert.Equal("x", b);
        Assert.Single(Of(wb, MapiWarningCode.RtfTrailingBytes));
    }

    // ---- The spec's own example reports nothing it shouldn't ----------------------------------------------------------

    [Fact]
    public void The_spec_example_reports_nothing_and_a_picture_added_to_it_is_reported()
    {
        byte[] rtf = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "spec-oxrtfex-3.1.rtf"));
        using (var m = MapiMessage.Open(new MsgBuilder().Binary(0x1009, LzfuEncoder.Compress(rtf)).ToArray()))
        {
            m.GetHtmlFromRtf(out var w);
            Assert.Empty(w);
        }
        byte[] withPicture = rtf[..^1].Concat(A("{\\pict 00}}")).ToArray(); // before the final "}"
        using var p = MapiMessage.Open(new MsgBuilder().Binary(0x1009, LzfuEncoder.Compress(withPicture)).ToArray());
        p.GetHtmlFromRtf(out var pw);
        Assert.Equal(MapiWarningCode.PictureOmitted, Assert.Single(pw).Code);
    }
}

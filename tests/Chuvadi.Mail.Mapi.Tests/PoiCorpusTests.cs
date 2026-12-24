using System.Security.Cryptography;
using System.Text;

namespace Chuvadi.Mail.Mapi.Tests;

/// <summary>
/// Real .msg files from Apache POI's test-data (Apache-2.0), used as test-only data: never committed, never shipped, no
/// code taken. They run when CHUVADI_POI_TEST_DATA names POI's <c>test-data</c> folder (the files are read from its
/// <c>hsmf</c> subfolder); without it each test returns at once, as the Docs chat's POI tests do. Every file is pinned by
/// its SHA-256, so a changed POI file fails loudly instead of silently testing something else. The source commit and
/// the per-file hashes are recorded in docs/Chuvadi.Mail.Mapi/TRACE.md.
/// </summary>
public class PoiCorpusTests
{
    private static string? Root => Environment.GetEnvironmentVariable("CHUVADI_POI_TEST_DATA");

    private static byte[] Load(string name, string sha256)
    {
        byte[] data = File.ReadAllBytes(Path.Combine(Root!, "hsmf", name));
        Assert.Equal(sha256, Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant());
        return data;
    }

    /// <summary>Reads everything: every property of every object, the bodies, attachments' data and nested messages.</summary>
    private static int ReadEverything(MapiMessage m)
    {
        int trailingNul = 0;
        void Bag(MapiPropertyBag bag)
        {
            foreach (var p in bag)
            {
                p.GetValue(out MapiValueWarnings w);
                p.GetRawElements();
                if ((w & MapiValueWarnings.TrailingNull) != 0) trailingNul++;
            }
        }
        void Walk(MapiMessage x)
        {
            Bag(x.Properties);
            x.GetTextBody(); x.GetHtmlBody(); x.GetRtfBody(); x.GetHtmlFromRtf(); x.GetTextFromRtf();
            foreach (var r in x.Recipients) Bag(r.Properties);
            foreach (var a in x.Attachments)
            {
                Bag(a.Properties);
                if (a.Kind == MapiAttachmentKind.EmbeddedMessage) { using var e = a.OpenEmbeddedMessage(); Walk(e); }
                else if (a.Kind == MapiAttachmentKind.OleStorage) { foreach (var s in a.GetOleStorageEntries()) if (!s.IsStorage) s.ReadAllBytes(); }
                else if (a.DataLength is not null) a.ReadAllBytes();
            }
        }
        Walk(m);
        return trailingNul;
    }

    [Theory]
        [InlineData("51873.msg", "21ccc86ef46abbacfbb9b49a7e5e510fa65befdf2116cd34cd4de8bdd57087a8", "IPM.Note", 0, 1, 1)]
        [InlineData("53784_fails.msg", "5b587479a3df9ee9026b600136d77d963224d834771d43b51aaa3149a96f5709", "IPM.Note", 0, 1, 1)]
        [InlineData("53784_succeeds.msg", "b464f0bbaa8cb9b40b4d0a52f4f9e326344702cad195550c7e189194ca6dd831", "IPM.Note", 0, 2, 2)]
        [InlineData("58214_extracted_attachment.msg", "f442583a3aae625d2255063558ee9057c6d9b06419aa74d204dce5f20cb23926", "IPM.Note", 0, 1, 1)]
        [InlineData("58214_with_attachment.msg", "06a7b97925615e2296fa166db26da8b57d14f2eb3332da36dd6dd23a7a259517", "IPM.Note", 1, 1, 2)]
        [InlineData("ASCII_CP1251_LCID1049.msg", "591eb7aab7d3a16dc64845fec7c211c245eaa6489ba6df39602df5ca93180649", "IPM.Note", 0, 0, 0)]
        [InlineData("ASCII_UTF-8_CP1252_LCID1031.msg", "ddbbbdfa745caf868120d3847a408beb08d441b8f4baf8b86b081e8dd1b7c27d", "IPM.Note", 0, 0, 0)]
        [InlineData("ASCII_UTF-8_CP1252_LCID1031_HTML.msg", "da9c8731ac16dde690493a8ca0d96323d36ea4300dc7d34614292f18d9b58eb8", "IPM.Note", 0, 0, 0)]
        [InlineData("HTMLBodyBinary_CP1251.msg", "fbab3d7d2ba92ad8cd917c3ce220f5efec19f5a21afab823ed1f9cf1d584792c", "IPM.Note", 0, 0, 0)]
        [InlineData("HTMLBodyBinary_UTF-8.msg", "6e6a9b5ad0045dae5477608bc67827741f074f61c80d6f005466ae931894d336", "IPM.Note", 0, 0, 0)]
        [InlineData("attachment_msg_inlineImg.msg", "b693cff4adde108a8067c8e3f16b1f7056963f415be09713ef26579434babd3e", "IPM.Note", 4, 1, 1)]
        [InlineData("attachment_msg_pdf.msg", "439a1fb117edd4c84b780fcf44bf1d5167166694130ced5743a70132a83c6970", "IPM.Note", 2, 1, 2)]
        [InlineData("attachment_test_msg.msg", "4f5ab34d4e6bbb04945319dc0decdcfce785779bda618c89ca2eb0fe82e9caf0", "IPM.Note", 2, 1, 1)]
        [InlineData("blank.msg", "b9e5b5d8fac07e7be9604a3f9b039b9f824978d8b59cdeb2768d5182a03825c0", "IPM.Note\0", 0, 0, 8)] // R1 writer; the typed MessageClass keeps its stored NUL (D-437 covers To and Cc only)
        [InlineData("bug66335.msg", "1c62deaa6d13dbc521668a7c6c12a689c2fba3d8be290b194e76933938106a26", "IPM.Note", 0, 1, 2)]
        [InlineData("chinese-traditional.msg", "b84c12748155dc57b41de02c6d43aa47e82b879020df070290633e9fd5ce7fdd", "IPM.Note", 0, 1, 1)]
        [InlineData("cyrillic_message.msg", "8378273915639c4affdbe74a07105a653e3da752cd61882444deb5df771562c8", "IPM.Note", 0, 2, 2)]
        [InlineData("example_received_regular.msg", "d6da9ebf3cd20ea23df5fbc2225681269e67f6808e93c68bf6a0162ccb642b4c", "IPM.Note", 1, 6, 2)]
        [InlineData("example_received_unicode.msg", "d1aa06234247d23f1ebe0338488c02c20b98cb2e164c38c2aeef28820bfe95da", "IPM.Note", 1, 6, 2)]
        [InlineData("example_sent_regular.msg", "2f3abc72e5a1da955b06256fb0e20078ad517b029d07edf4f4346941700e78af", "IPM.Note", 1, 8, 3)]
        [InlineData("example_sent_unicode.msg", "04e1aad4a057823127641739614561769efcfc28487efe1e7e96148c6debb91a", "IPM.Note", 1, 8, 3)]
        [InlineData("keywords.msg", "19c1ac9753cc1ee7eab1ebece51d97de64343567dec02cda7bedc30b8511a13a", "IPM.Note", 0, 0, 0)]
        [InlineData("logsat.com_signatures_valid.msg", "c32b01dcae2f347d10b94a560d16d055007c492ac92d174e080e5c97201fda65", "IPM.Note.SMIME.MultipartSigned", 1, 1, 1)]
        [InlineData("lots-of-recipients.msg", "c61024922279357818481b141e8f1155f8eb33344217a9a12428b4a48e63b319", "IPM.Note", 1, 1321, 2)]
        [InlineData("message_1979.msg", "33b1251e344a411f69bed26b92bc44f720f38bb5b7fcb3ebeba44cb25f4d54b1", "IPM.Note.EnterpriseVault.Shortcut", 0, 1, 1)]
        [InlineData("message_1980.msg", "e964500f60c1e46f575acd12494cb469cdd4d256dccb64824bad733ec5272a74", "IPM.Note.EnterpriseVault.Shortcut", 0, 1, 1)]
        [InlineData("message_1981.msg", "5939211e998be8607bba13525ba84ae016d3fc57a658a39282fb63cd8c89aaa5", "IPM.Note.EnterpriseVault.Shortcut", 0, 1, 1)]
        [InlineData("message_extra_hyphen_submission_chunk.msg", "bd83053da11041b656b6627d36d5cb76d6cbff8ddfbc97f3eec9500010e921f8", "IPM.Note", 0, 2, 1)]
        [InlineData("message_normal_submission_chunk.msg", "e1f7944b6163672b23d0bd39ff6a5f64ec5644aa8c2f838efdbdb884810d7bbe", "IPM.Note", 0, 2, 1)]
        [InlineData("msgClassAppointment.msg", "e0a8fb568bc837c4f835a9e85e70280beb1b604b6223a3fa547b22c4860f3eb9", "IPM.Appointment", 0, 1, 1)]
        [InlineData("msgClassContact.msg", "ce4f7a28959ec6bbe95bdd3459ea7d805d1fec3ae8ab5673b79b6d29ff72dad0", "IPM.Contact", 0, 0, 0)]
        [InlineData("msgClassPost.msg", "2129a9a2b9d984319c7996bece611b7a9a59b5bc4a69e233685f6170d2737512", "IPM.Post", 0, 0, 0)]
        [InlineData("msgClassStickyNote.msg", "eda4bdadbb24f1b46fce385653c2519c79b944e5724180208541639dcd813525", "IPM.StickyNote", 0, 0, 0)]
        [InlineData("msgClassTask.msg", "3cd593624de75119a0b7d30ad40c62aa19e3b5444c59fece0155dd43a414e31c", "IPM.Task", 0, 0, 0)]
        [InlineData("no_recipient_address.msg", "ba3c378c3612a1a72a030f3c198ddede9304ffe466f871585956cb87b553d0b3", "IPM.Note", 11, 1, 1)]
        [InlineData("outlook_30_msg.msg", "4ca32fdfeba6317ad0c818e4c12948bdbb385465e4665430b10751e13ea2adeb", "IPM.Note", 0, 18, 1)]
        [InlineData("quick.msg", "5cf6dd0bd15c07b8b221f070f7d69590ee6803a6b64358b9deb93a147cf4611b", "IPM.Note", 0, 1, 1)]
        [InlineData("simple_test_msg.msg", "2f33c79450c7b4fee53d2020ec142cbf762f94cbaf46600b0037bb071b502a22", "IPM.Note\0", 0, 1, 32)] // as blank.msg
    public void Real_file_reads_completely(string name, string sha256, string messageClass, int attachments, int recipients, int trailingNulStrings)
    {
        if (Root is null) return;
        using var m = MapiMessage.Open(Load(name, sha256));
        Assert.Equal(messageClass, m.MessageClass);
        Assert.Equal(attachments, m.Attachments.Count);
        Assert.Equal(recipients, m.Recipients.Count);
        Assert.Equal(trailingNulStrings, ReadEverything(m)); // B5: stored NULs are kept and flagged
        // D-518 (Q3): the typed To and Cc lines are exactly the stored values, and a kept trailing NUL is reported.
        Assert.Equal(m.Properties.Find(0x0E04)?.GetValue() as string, m.DisplayTo);
        Assert.Equal(m.Properties.Find(0x0E03)?.GetValue() as string, m.DisplayCc);
        if (m.DisplayTo?.EndsWith('\0') ?? false)
            Assert.Contains(m.Warnings, w => w.Code == MapiWarningCode.TypedValueTrailingNul && w.Detail.StartsWith("DisplayTo ", StringComparison.Ordinal));
    }

    /// <summary>D-505: what each real file reports, pinned (message, nested messages, and both RTF conversions), so a
    /// change in what the reader reports fails here. The header's stored recipient and attachment counts, then the codes
    /// with counts, ordinal order; "Nested." and "Rtf." prefixes. D-518: the header counts are followed by the
    /// message's NonZeroReservedCount (a count, not a warning).</summary>
    [Theory]
        [InlineData("51873.msg", "21ccc86ef46abbacfbb9b49a7e5e510fa65befdf2116cd34cd4de8bdd57087a8", "header 1/0; reserved 24; TypedValueTrailingNulx1 UnreferencedEntryx1")]
        [InlineData("53784_fails.msg", "5b587479a3df9ee9026b600136d77d963224d834771d43b51aaa3149a96f5709", "header 1/0; reserved 52; TypedValueTrailingNulx1")]
        [InlineData("53784_succeeds.msg", "b464f0bbaa8cb9b40b4d0a52f4f9e326344702cad195550c7e189194ca6dd831", "header 2/0; reserved 78; TypedValueTrailingNulx2")]
        [InlineData("58214_extracted_attachment.msg", "f442583a3aae625d2255063558ee9057c6d9b06419aa74d204dce5f20cb23926", "header 1/0; reserved 47; TypedValueTrailingNulx1")]
        [InlineData("58214_with_attachment.msg", "06a7b97925615e2296fa166db26da8b57d14f2eb3332da36dd6dd23a7a259517", "header 1/1; reserved 62; Nested.TypedValueTrailingNulx1 TypedValueTrailingNulx1")]
        [InlineData("ASCII_CP1251_LCID1049.msg", "591eb7aab7d3a16dc64845fec7c211c245eaa6489ba6df39602df5ca93180649", "header 0/0; reserved 0; ")]
        [InlineData("ASCII_UTF-8_CP1252_LCID1031.msg", "ddbbbdfa745caf868120d3847a408beb08d441b8f4baf8b86b081e8dd1b7c27d", "header 0/0; reserved 0; ")]
        [InlineData("ASCII_UTF-8_CP1252_LCID1031_HTML.msg", "da9c8731ac16dde690493a8ca0d96323d36ea4300dc7d34614292f18d9b58eb8", "header 0/0; reserved 0; ")]
        [InlineData("HTMLBodyBinary_CP1251.msg", "fbab3d7d2ba92ad8cd917c3ce220f5efec19f5a21afab823ed1f9cf1d584792c", "header 0/0; reserved 0; ")]
        [InlineData("HTMLBodyBinary_UTF-8.msg", "6e6a9b5ad0045dae5477608bc67827741f074f61c80d6f005466ae931894d336", "header 0/0; reserved 0; ")]
        [InlineData("attachment_msg_inlineImg.msg", "b693cff4adde108a8067c8e3f16b1f7056963f415be09713ef26579434babd3e", "header 1/4; reserved 122; Rtf.MhtmlTagSkippedx1 TypedValueTrailingNulx1")]
        [InlineData("attachment_msg_pdf.msg", "439a1fb117edd4c84b780fcf44bf1d5167166694130ced5743a70132a83c6970", "header 1/2; reserved 82; Nested.TypedValueTrailingNulx1 TypedValueTrailingNulx1")]
        [InlineData("attachment_test_msg.msg", "4f5ab34d4e6bbb04945319dc0decdcfce785779bda618c89ca2eb0fe82e9caf0", "header 1/2; reserved 65; TypedValueTrailingNulx1")]
        [InlineData("blank.msg", "b9e5b5d8fac07e7be9604a3f9b039b9f824978d8b59cdeb2768d5182a03825c0", "header 0/0; reserved 12; TypedValueTrailingNulx7")]
        [InlineData("bug66335.msg", "1c62deaa6d13dbc521668a7c6c12a689c2fba3d8be290b194e76933938106a26", "header 1/0; reserved 107; TypedValueTrailingNulx2")]
        [InlineData("chinese-traditional.msg", "b84c12748155dc57b41de02c6d43aa47e82b879020df070290633e9fd5ce7fdd", "header 1/0; reserved 66; TypedValueTrailingNulx1")]
        [InlineData("cyrillic_message.msg", "8378273915639c4affdbe74a07105a653e3da752cd61882444deb5df771562c8", "header 2/0; reserved 70; TypedValueTrailingNulx2")]
        [InlineData("example_received_regular.msg", "d6da9ebf3cd20ea23df5fbc2225681269e67f6808e93c68bf6a0162ccb642b4c", "header 6/1; reserved 112; TypedValueTrailingNulx2")]
        [InlineData("example_received_unicode.msg", "d1aa06234247d23f1ebe0338488c02c20b98cb2e164c38c2aeef28820bfe95da", "header 6/1; reserved 114; TypedValueTrailingNulx2")]
        [InlineData("example_sent_regular.msg", "2f3abc72e5a1da955b06256fb0e20078ad517b029d07edf4f4346941700e78af", "header 8/1; reserved 108; TypedValueTrailingNulx3")]
        [InlineData("example_sent_unicode.msg", "04e1aad4a057823127641739614561769efcfc28487efe1e7e96148c6debb91a", "header 8/1; reserved 109; TypedValueTrailingNulx3")]
        [InlineData("keywords.msg", "19c1ac9753cc1ee7eab1ebece51d97de64343567dec02cda7bedc30b8511a13a", "header 0/0; reserved 22; ")]
        [InlineData("logsat.com_signatures_valid.msg", "c32b01dcae2f347d10b94a560d16d055007c492ac92d174e080e5c97201fda65", "header 1/1; reserved 56; TypedValueTrailingNulx1")]
        [InlineData("lots-of-recipients.msg", "c61024922279357818481b141e8f1155f8eb33344217a9a12428b4a48e63b319", "header 1321/1; reserved 6632; TypedValueTrailingNulx2")]
        [InlineData("message_1979.msg", "33b1251e344a411f69bed26b92bc44f720f38bb5b7fcb3ebeba44cb25f4d54b1", "header 1/0; reserved 42; TypedValueTrailingNulx1")]
        [InlineData("message_1980.msg", "e964500f60c1e46f575acd12494cb469cdd4d256dccb64824bad733ec5272a74", "header 1/0; reserved 55; TypedValueTrailingNulx1")]
        [InlineData("message_1981.msg", "5939211e998be8607bba13525ba84ae016d3fc57a658a39282fb63cd8c89aaa5", "header 1/0; reserved 55; TypedValueTrailingNulx1")]
        [InlineData("message_extra_hyphen_submission_chunk.msg", "bd83053da11041b656b6627d36d5cb76d6cbff8ddfbc97f3eec9500010e921f8", "header 2/0; reserved 67; TypedValueTrailingNulx1")]
        [InlineData("message_normal_submission_chunk.msg", "e1f7944b6163672b23d0bd39ff6a5f64ec5644aa8c2f838efdbdb884810d7bbe", "header 2/0; reserved 67; TypedValueTrailingNulx1")]
        [InlineData("msgClassAppointment.msg", "e0a8fb568bc837c4f835a9e85e70280beb1b604b6223a3fa547b22c4860f3eb9", "header 1/0; reserved 54; TypedValueTrailingNulx1")]
        [InlineData("msgClassContact.msg", "ce4f7a28959ec6bbe95bdd3459ea7d805d1fec3ae8ab5673b79b6d29ff72dad0", "header 0/0; reserved 83; ")]
        [InlineData("msgClassPost.msg", "2129a9a2b9d984319c7996bece611b7a9a59b5bc4a69e233685f6170d2737512", "header 0/0; reserved 33; ")]
        [InlineData("msgClassStickyNote.msg", "eda4bdadbb24f1b46fce385653c2519c79b944e5724180208541639dcd813525", "header 0/0; reserved 21; ")]
        [InlineData("msgClassTask.msg", "3cd593624de75119a0b7d30ad40c62aa19e3b5444c59fece0155dd43a414e31c", "header 0/0; reserved 35; ")]
        [InlineData("no_recipient_address.msg", "ba3c378c3612a1a72a030f3c198ddede9304ffe466f871585956cb87b553d0b3", "header 1/11; reserved 161; TypedValueTrailingNulx1")]
        [InlineData("outlook_30_msg.msg", "4ca32fdfeba6317ad0c818e4c12948bdbb385465e4665430b10751e13ea2adeb", "header 18/0; reserved 302; TypedValueTrailingNulx1")]
        [InlineData("quick.msg", "5cf6dd0bd15c07b8b221f070f7d69590ee6803a6b64358b9deb93a147cf4611b", "header 1/0; reserved 53; TypedValueTrailingNulx1")]
        [InlineData("simple_test_msg.msg", "2f33c79450c7b4fee53d2020ec142cbf762f94cbaf46600b0037bb071b502a22", "header 1/0; reserved 46; TypedValueTrailingNulx18")]
    public void Real_file_warnings_are_pinned(string name, string sha256, string expected)
    {
        if (Root is null) return;
        using var m = MapiMessage.Open(Load(name, sha256));
        var codes = new List<string>();
        void Walk(MapiMessage x, string pre)
        {
            foreach (var w in x.Warnings) codes.Add(pre + w.Code);
            x.GetHtmlFromRtf(out var hw); foreach (var w in hw) codes.Add(pre + "Rtf." + w.Code);
            x.GetTextFromRtf(out var tw); foreach (var w in tw) codes.Add(pre + "RtfText." + w.Code);
            foreach (var a in x.Attachments)
                if (a.Kind == MapiAttachmentKind.EmbeddedMessage) { using var e = a.OpenEmbeddedMessage(); Walk(e, pre + "Nested."); }
        }
        Walk(m, "");
        string actual = $"header {m.StoredRecipientCount}/{m.StoredAttachmentCount}; reserved {m.NonZeroReservedCount}; " + string.Join(" ", codes.GroupBy(c => c).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key + "x" + g.Count()));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void The_unreferenced_outlook_stream_in_51873_is_reachable()
    {
        if (Root is null) return;
        using var m = MapiMessage.Open(Load("51873.msg", "21ccc86ef46abbacfbb9b49a7e5e510fa65befdf2116cd34cd4de8bdd57087a8"));
        var w = Assert.Single(m.Warnings, x => x.Code == MapiWarningCode.UnreferencedEntry);
        Assert.Equal("/Olk10SideProps_0001", w.Path);
        var e = Assert.Single(m.GetStorageEntries()!, x => x.Path == "Olk10SideProps_0001");
        Assert.Equal(e.Size, e.ReadAllBytes().Length);
    }

    [Theory]
        [InlineData("clusterfuzz-testcase-minimized-POIHSMFFuzzer-4735011465854976.msg", "56a323fbcf78dfc31b50735ed708721f85763e429df89db2f532157eca5040a0", "reaches entry 0 twice")]
        [InlineData("clusterfuzz-testcase-minimized-POIHSMFFuzzer-4848576776503296.msg", "88678d46b49bd6022482cf915b17a4032469460b45063c7a3e26a5c93756e573", "has an entry but no __substg1.0_00710102 stream")]
        [InlineData("clusterfuzz-testcase-minimized-POIHSMFFuzzer-5336473854148608.msg", "134d86d865dabae10bd8ce2dbd8cdd8c02d261de69b47cece7102aa29ad735b7", "A directory link points to entry 16646183")]
    public void Fuzzer_made_file_is_refused_cleanly(string name, string sha256, string message)
    {
        if (Root is null) return;
        var ex = Assert.ThrowsAny<MapiFormatException>(() => { using var m = MapiMessage.Open(Load(name, sha256)); ReadEverything(m); });
        Assert.Contains(message, ex.Message);
    }

    [Fact]
    public void Self_terminated_8bit_strings_are_read_exactly_as_stored()
    {
        // D-437, R1: this writer records each PtypString8 entry's size as the stream's own size and stores the NUL.
        if (Root is null) return;
        using var m = MapiMessage.Open(Load("simple_test_msg.msg", "2f33c79450c7b4fee53d2020ec142cbf762f94cbaf46600b0037bb071b502a22"));
        var p = m.Properties.Find(0x001A)!;
        Assert.Equal(MapiPropertyType.String8, p.Type);
        Assert.Equal("IPM.Note\0", p.GetValue(out MapiValueWarnings w));
        Assert.True(w.HasFlag(MapiValueWarnings.TrailingNull));
        Assert.Equal(Encoding.ASCII.GetBytes("IPM.Note\0"), p.GetRawBytes().ToArray());
    }

    [Fact]
    public void Display_to_and_cc_keep_the_stored_nul_and_warn()
    {
        // D-518 (Q3, replacing D-437 R2): the typed values equal the stored ones, NUL included, and each is reported.
        if (Root is null) return;
        using var m = MapiMessage.Open(Load("53784_succeeds.msg", "b464f0bbaa8cb9b40b4d0a52f4f9e326344702cad195550c7e189194ca6dd831"));
        foreach (ushort id in new ushort[] { 0x0E04, 0x0E03 })
        {
            string stored = (string)m.Properties.Find(id)!.GetValue(out MapiValueWarnings w)!;
            Assert.EndsWith("\0", stored);
            Assert.True(w.HasFlag(MapiValueWarnings.TrailingNull));
            Assert.Equal(stored, id == 0x0E04 ? m.DisplayTo : m.DisplayCc);
        }
        Assert.Equal(new[] { "DisplayTo", "DisplayCc" },
            m.Warnings.Where(x => x.Code == MapiWarningCode.TypedValueTrailingNul).Select(x => x.Detail.Split(' ')[0]));
    }
}

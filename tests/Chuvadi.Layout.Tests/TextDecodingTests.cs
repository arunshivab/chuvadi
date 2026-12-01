using System.Text;
using Chuvadi.Layout.Drawing;
using Chuvadi.Layout.Engine;
using Chuvadi.Layout.Import;

namespace Chuvadi.Layout.Tests;

/// <summary>
/// D-431 / D-436: plain text is decoded by the family's shared encoding detector. Order: byte-order mark, the caller's
/// encoding, strict UTF-8, then the fallback (windows-1252 unless <see cref="TextImportOptions.FallbackEncoding"/>).
/// Bad bytes become U+FFFD and decoding never throws; a fallback or replaced bytes are reported as warnings.
/// </summary>
public class TextDecodingTests
{
    private static readonly Encoding Cp1252 =
        CodePagesEncodingProvider.Instance.GetEncoding(1252, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback)!;

    // ---------- B1: windows-1252 instead of Latin-1 ----------

    [Fact]
    public void Bytes_0x80_to_0x9F_follow_windows_1252()
    {
        int changed = 0;
        for (int b = 0x80; b <= 0x9F; b++)
        {
            byte[] bytes = { (byte)'a', (byte)b };
            string text = TextImporter.Decode(bytes);
            Assert.Equal(Cp1252.GetString(bytes), text);
            if (text[1] != (char)b)
            {
                changed++;
            }
        }
        // 27 bytes become real characters; 0x81, 0x8D, 0x8F, 0x90 and 0x9D stay C1 controls, as before.
        Assert.Equal(27, changed);
        foreach (int b in new[] { 0x81, 0x8D, 0x8F, 0x90, 0x9D })
        {
            Assert.Equal((char)b, TextImporter.Decode(new[] { (byte)'a', (byte)b })[1]);
        }
        Assert.Equal("a“hi” – €", TextImporter.Decode(new byte[] { 0x61, 0x93, 0x68, 0x69, 0x94, 0x20, 0x96, 0x20, 0x80 }));
    }

    [Fact]
    public void Bytes_0xA0_to_0xFF_and_ASCII_are_unchanged()
    {
        for (int b = 0; b <= 0xFF; b++)
        {
            if (b is >= 0x80 and <= 0x9F)
            {
                continue;
            }
            byte[] bytes = { 0xC0, (byte)b }; // 0xC0 is never valid UTF-8 (and starts no byte-order mark), so the fallback decides
            Assert.Equal(Encoding.Latin1.GetString(bytes), TextImporter.Decode(bytes));
        }
    }

    [Fact]
    public void Valid_UTF_8_is_read_as_UTF_8()
    {
        string s = "தமிழ் café — ok";
        string text = TextImporter.DecodeWithInfo(Encoding.UTF8.GetBytes(s), null, null, out TextDecodingInfo info);
        Assert.Equal(s, text);
        Assert.Equal(TextDecodingSource.Utf8Check, info.Source);
        Assert.Equal(0, info.ReplacementCount);
    }

    [Fact]
    public void Fallback_Latin1_gives_the_0_3_1_result()
    {
        byte[] bytes = { 0x61, 0x93, 0x96, 0x81 };
        string text = TextImporter.DecodeWithInfo(bytes, null, Encoding.Latin1, out TextDecodingInfo info);
        Assert.Equal("a\u0093\u0096\u0081", text);
        Assert.Equal(TextDecodingSource.Fallback, info.Source);
        Assert.Equal("iso-8859-1", info.Encoding.WebName);
    }

    [Fact]
    public void A_UTF_8_file_with_one_bad_byte_falls_back_as_a_whole()
    {
        // The detector's rule (unchanged from 0.3.1 in kind): not valid UTF-8 means the fallback for the whole file.
        byte[] bytes = Encoding.UTF8.GetBytes("é").Concat(new byte[] { 0x92 }).ToArray();
        string text = TextImporter.DecodeWithInfo(bytes, null, null, out TextDecodingInfo info);
        Assert.Equal("Ã©’", text);
        Assert.Equal(TextDecodingSource.Fallback, info.Source);
    }

    // ---------- B2: the caller's encoding never throws ----------

    [Fact]
    public void A_strict_caller_encoding_gives_U_FFFD_not_an_exception()
    {
        Encoding strict = new UTF8Encoding(false, true);
        string text = TextImporter.DecodeWithInfo(new byte[] { 0x61, 0xFF, 0x62 }, strict, null, out TextDecodingInfo info);
        Assert.Equal("a�b", text);
        Assert.Equal(TextDecodingSource.Caller, info.Source);
        Assert.Equal(1, info.ReplacementCount);
        Assert.Equal("a�b", TextImporter.Decode(new byte[] { 0x61, 0xFF, 0x62 }, strict));
    }

    [Fact]
    public void A_custom_replacement_in_the_caller_encoding_becomes_U_FFFD()
    {
        Encoding ascii = Encoding.GetEncoding("us-ascii", EncoderFallback.ReplacementFallback, new DecoderReplacementFallback("?"));
        Assert.Equal("a�", TextImporter.Decode(new byte[] { 0x61, 0xE9 }, ascii));
    }

    // ---------- B3: byte-order marks, unchanged ----------

    [Theory]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x61 }, "a", 3, "utf-8")]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x61, 0x00 }, "a", 2, "utf-16")]
    [InlineData(new byte[] { 0xFE, 0xFF, 0x00, 0x61 }, "a", 2, "utf-16BE")]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x00, 0x00, 0x61, 0x00, 0x00, 0x00 }, "a", 4, "utf-32")]
    [InlineData(new byte[] { 0x00, 0x00, 0xFE, 0xFF, 0x00, 0x00, 0x00, 0x61 }, "a", 4, "utf-32BE")]
    public void A_byte_order_mark_wins(byte[] bytes, string expected, int bomLength, string webName)
    {
        string text = TextImporter.DecodeWithInfo(bytes, Encoding.Latin1, null, out TextDecodingInfo info);
        Assert.Equal(expected, text);
        Assert.Equal(TextDecodingSource.Bom, info.Source);
        Assert.Equal(bomLength, info.BomLength);
        Assert.Equal(webName, info.Encoding.WebName);
    }

    [Fact]
    public void A_partial_byte_order_mark_is_not_one()
    {
        string text = TextImporter.DecodeWithInfo(new byte[] { 0xEF, 0xBB }, null, null, out TextDecodingInfo info);
        Assert.Equal(TextDecodingSource.Fallback, info.Source);
        Assert.Equal("ï»", text);
    }

    [Fact]
    public void Bad_bytes_after_a_BOM_become_U_FFFD()
    {
        string text = TextImporter.DecodeWithInfo(new byte[] { 0xEF, 0xBB, 0xBF, 0x61, 0xFF }, null, null, out TextDecodingInfo info);
        Assert.Equal("a�", text);
        Assert.Equal(1, info.ReplacementCount);
    }

    // ---------- A1: warnings ----------

    [Fact]
    public void Windows_ANSI_text_is_laid_out_with_the_fallback_warning_and_real_quotes()
    {
        byte[] bytes = { 0x48, 0x65, 0x20, 0x73, 0x61, 0x69, 0x64, 0x20, 0x93, 0x68, 0x69, 0x94, 0x20, 0x96, 0x20, 0x6F, 0x6B };
        using LaidOutDocument d = DocumentLayout.OpenText(new MemoryStream(bytes));
        LayoutWarning w = Assert.Single(d.Warnings, x => x.Code == LayoutWarningCodes.TextDecodedWithFallback);
        Assert.Equal(LayoutWarningSeverity.Info, w.Severity);
        Assert.Contains("windows-1252", w.Message);
        Assert.DoesNotContain(d.Warnings, x => x.Code == LayoutWarningCodes.TextDecodingReplaced);
        string svg = LayoutSvg.ToSvg(d.GetPage(0));
        Assert.Contains("He said “hi” – ok", svg);
    }

    [Fact]
    public void Clean_UTF_8_gives_no_decoding_warning()
    {
        using LaidOutDocument d = DocumentLayout.OpenText(new MemoryStream(Encoding.UTF8.GetBytes("plain — text")));
        d.GetPage(0);
        Assert.DoesNotContain(d.Warnings, x => x.Code is LayoutWarningCodes.TextDecodedWithFallback or LayoutWarningCodes.TextDecodingReplaced);
    }

    [Fact]
    public void Replaced_bytes_are_reported_with_their_count()
    {
        TextImportOptions o = new TextImportOptions { Encoding = Encoding.UTF8 };
        using LaidOutDocument d = DocumentLayout.OpenText(new MemoryStream(new byte[] { 0x61, 0xFF, 0x62, 0xC3 }), o);
        LayoutWarning w = Assert.Single(d.Warnings, x => x.Code == LayoutWarningCodes.TextDecodingReplaced);
        Assert.Equal(LayoutWarningSeverity.ContentLoss, w.Severity);
        Assert.StartsWith("2 invalid byte sequence(s)", w.Message);
    }

    [Fact]
    public void FallbackEncoding_is_honoured_by_the_engine_through_the_page_default()
    {
        // The page default copies the options (D-30); FallbackEncoding must survive that copy.
        TextImportOptions o = new TextImportOptions { FallbackEncoding = Encoding.Latin1 };
        using LaidOutDocument d = DocumentLayout.OpenText(new MemoryStream(new byte[] { 0x61, 0x93 }), o);
        LayoutWarning w = Assert.Single(d.Warnings, x => x.Code == LayoutWarningCodes.TextDecodedWithFallback);
        Assert.Contains("iso-8859-1", w.Message);
    }

    // ---------- A4: charset labels ----------

    [Theory]
    [InlineData("utf-8", 65001)]
    [InlineData("UTF8", 65001)]
    [InlineData("windows-1251", 1251)]
    [InlineData("shift_jis", 932)]
    [InlineData("gb2312", 936)]
    [InlineData("big5", 950)]
    [InlineData("koi8-r", 20866)]
    [InlineData(" latin1 ", 1252)]
    public void Charset_labels_resolve_without_registering_a_provider(string label, int codePage)
    {
        Encoding? e = TextImporter.GetEncoding(label);
        Assert.NotNull(e);
        Assert.Equal(codePage, e!.CodePage);
    }

    [Fact]
    public void An_unknown_label_is_null()
    {
        Assert.Null(TextImporter.GetEncoding("no-such-charset"));
        Assert.Throws<ArgumentNullException>(() => TextImporter.GetEncoding(null!));
    }

    [Fact]
    public void A_label_encoding_decodes_through_the_options()
    {
        byte[] cyrillic = { 0xCF, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2 }; // "Привет" in windows-1251
        string text = TextImporter.DecodeWithInfo(cyrillic, TextImporter.GetEncoding("windows-1251"), null, out TextDecodingInfo info);
        Assert.Equal("Привет", text);
        Assert.Equal(TextDecodingSource.Caller, info.Source);
    }
}

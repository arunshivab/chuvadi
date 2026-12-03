using System.Text;
using Chuvadi.Pim.Contacts;
using static Chuvadi.Pim.Tests.Helpers;

namespace Chuvadi.Pim.Tests;

/// <summary>Byte input through the shared encoding detector (D-427 §5).</summary>
public class VCardEncodingTests
{
    private static readonly Encoding W1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
    private static readonly Encoding ShiftJis = CodePagesEncodingProvider.Instance.GetEncoding(932)!;

    private static byte[] U8(string s) => new UTF8Encoding(false).GetBytes(Crlf(s));

    [Fact]
    public void Utf8_without_bom_is_found_by_the_utf8_check()
    {
        VCardReadResult r = VCardReader.Read(U8("BEGIN:VCARD\nVERSION:3.0\nFN:அன்பு Zoë\nEND:VCARD"));
        Assert.Equal("அன்பு Zoë", r.Cards.Single().FormattedName);
        Assert.Equal(EncodingSource.Utf8Check, r.EncodingSource);
    }

    [Fact]
    public void Non_utf8_bytes_fall_back_to_windows_1252()
    {
        VCardReadResult r = VCardReader.Read(W1252.GetBytes(Crlf("BEGIN:VCARD\nVERSION:3.0\nFN:Jos\u00e9 \u20ac 5\nEND:VCARD")));
        Assert.Equal("José € 5", r.Cards.Single().FormattedName);
        Assert.Equal(EncodingSource.Fallback, r.EncodingSource);
        Assert.Equal(0, r.ReplacementCount);
    }

    [Fact]
    public void A_v40_card_is_utf8_by_specification_and_bad_bytes_become_replacement_characters()
    {
        byte[] b = W1252.GetBytes(Crlf("BEGIN:VCARD\nVERSION:4.0\nFN:Jos\u00e9\nEND:VCARD"));
        VCardReadResult r = VCardReader.Read(b);
        Assert.Equal(EncodingSource.Specification, r.EncodingSource);
        Assert.Equal("Jos\uFFFD", r.Cards.Single().FormattedName);
        Assert.Equal(1, r.ReplacementCount);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.ReplacementCharacters && w.LineNumber == 3);
    }

    [Fact]
    public void Bom_wins_over_the_caller()
    {
        byte[] b = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(Crlf("BEGIN:VCARD\nVERSION:3.0\nFN:அன்பு\nEND:VCARD"))).ToArray();
        VCardReadResult r = VCardReader.Read(b, new VCardReaderOptions { Encoding = W1252 });
        Assert.Equal("அன்பு", r.Cards.Single().FormattedName);
        Assert.Equal(EncodingSource.ByteOrderMark, r.EncodingSource);
        byte[] u8bom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(U8("BEGIN:VCARD\nVERSION:3.0\nFN:Zoë\nEND:VCARD")).ToArray();
        Assert.Equal("Zoë", VCardReader.Read(u8bom).Cards.Single().FormattedName);
    }

    [Fact]
    public void Caller_encoding_is_used_when_there_is_no_bom()
    {
        byte[] b = Encoding.Latin1.GetBytes(Crlf("BEGIN:VCARD\nVERSION:3.0\nFN:M\u00fcller\nEND:VCARD"));
        VCardReadResult r = VCardReader.Read(b, new VCardReaderOptions { Encoding = Encoding.Latin1 });
        Assert.Equal("Müller", r.Cards.Single().FormattedName);
        Assert.Equal(EncodingSource.Caller, r.EncodingSource);
    }

    [Fact]
    public void Charset_parameters_use_the_whatwg_labels()
    {
        // A "3.0" Outlook-style file in UTF-8 with one property written in ISO-8859-1 (read as windows-1252, as browsers do)
        // and one in quoted-printable windows-1251.
        var ms = new MemoryStream();
        void W(byte[] x) => ms.Write(x);
        W(Encoding.ASCII.GetBytes("BEGIN:VCARD\r\nVERSION:3.0\r\nN;CHARSET=ISO-8859-1:"));
        W(W1252.GetBytes("Gar\u00e7on \u20ac"));
        W(Encoding.ASCII.GetBytes(";;;;\r\nFN;CHARSET=windows-1251;ENCODING=QUOTED-PRINTABLE:=C8=E2=E0=ED\r\nNOTE:caf"));
        W(new UTF8Encoding(false).GetBytes("é"));
        W(Encoding.ASCII.GetBytes("\r\nEND:VCARD\r\n"));
        VCardReadResult r = VCardReader.Read(ms.ToArray());
        VCard c = r.Cards.Single();
        Assert.Equal(new[] { "Garçon €" }, c.Name!.Family);
        Assert.Equal("Иван", c.FormattedName);
        Assert.DoesNotContain(r.Warnings, w => w.Code == PimWarningCode.UnknownCharset);
    }

    [Fact]
    public void Shift_jis_trail_byte_0x5C_is_not_an_escape()
    {
        // 表 is 0x95 0x5C in Shift_JIS: its second byte is the backslash byte. Decoding before unescaping keeps it.
        byte[] b = Encoding.ASCII.GetBytes("BEGIN:VCARD\r\nVERSION:2.1\r\nFN;CHARSET=SHIFT_JIS:")
            .Concat(ShiftJis.GetBytes("表示;テスト")).Concat(Encoding.ASCII.GetBytes("\r\nEND:VCARD\r\n")).ToArray();
        VCard c = VCardReader.Read(b, new VCardReaderOptions { Encoding = Encoding.ASCII }).Cards.Single();
        Assert.Equal("表示;テスト", c.FormattedName);
    }

    [Fact]
    public void Stream_input_is_capped_and_left_open()
    {
        var ms = new MemoryStream(U8("BEGIN:VCARD\nVERSION:3.0\nFN:A\nEND:VCARD"));
        Assert.Equal("A", VCardReader.Read(ms).Cards.Single().FormattedName);
        Assert.True(ms.CanRead);
        Assert.Equal("MaxInputBytes", Assert.Throws<PimLimitExceededException>(
            () => VCardReader.Read(new MemoryStream(new byte[100]), new VCardReaderOptions { MaxInputBytes = 10 })).LimitName);
    }
}

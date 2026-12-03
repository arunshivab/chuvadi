using System.Text;
using Chuvadi.Pim.Contacts;
using static Chuvadi.Pim.Tests.Helpers;

namespace Chuvadi.Pim.Tests;

/// <summary>vCard reading. Every person and company is fictional (D-60).</summary>
public class VCardReadTests
{
    // Shaped after RFC 6350 §8 (names and numbers fictional).
    internal static readonly string V40 = Helpers.Lf("""
        BEGIN:VCARD
        VERSION:4.0
        FN:Asha Menon
        N:Menon;Asha;;Dr.;ing. jr,M.Sc.
        BDAY:--0203
        ANNIVERSARY:20090808T1430-0500
        GENDER:F
        LANG;PREF=1:ta
        LANG;PREF=2:en
        ORG;TYPE=work:Example Labs;Radiation Physics
        ADR;TYPE=work;LABEL="Suite 4^n12 Lake Road ^'North^'":;Suite 4;12 Lake Road;Pune;MH;411045;India
        TEL;VALUE=uri;TYPE="work,voice";PREF=1:tel:+91-20-5550-1234;ext=102
        TEL;VALUE=uri;TYPE="work,cell,voice,video,text":tel:+91-98-5550-6789
        EMAIL;TYPE=work:asha.menon@example.com
        GEO;TYPE=work:geo:18.5596,73.7799
        KEY;TYPE=work;VALUE=uri:https://example.com/asha.asc
        TZ:+0530
        URL;TYPE=home:https://asha.example.org
        X-CUSTOM;X-PARAM=one:Keep me\, as written
        END:VCARD
        """);

    [Fact]
    public void Reads_a_v40_card()
    {
        VCard c = One(V40);
        Assert.Equal("4.0", c.Version);
        Assert.Equal("Asha Menon", c.FormattedName);
        Assert.Equal(new[] { "Menon" }, c.Name!.Family);
        Assert.Equal(new[] { "Dr." }, c.Name.Prefixes);
        Assert.Equal(new[] { "ing. jr", "M.Sc." }, c.Name.Suffixes);
        Assert.Equal("Example Labs", c.Organization!.Name);
        Assert.Equal(new[] { "Radiation Physics" }, c.Organization.Units);
        VCardAddress a = c.Addresses.Single();
        Assert.Equal(new[] { "12 Lake Road" }, a.Street);
        Assert.Equal(new[] { "411045" }, a.PostalCode);
        Assert.Equal("Suite 4\n12 Lake Road \"North\"", a.Label); // RFC 6868 decoded in 4.0
        Assert.Equal(2, c.Phones.Count);
        Assert.Equal("tel:+91-20-5550-1234;ext=102", c.Phones[0].Number);
        Assert.Equal(new[] { "work", "voice" }, c.Phones[0].Types);
        Assert.Equal(1, c.Phones[0].Preference);
        Assert.True(c.Phones[0].IsPreferred);
        Assert.False(c.Phones[1].IsPreferred);
        Assert.Equal(5, c.Phones[1].Types.Count);
        Assert.Equal("asha.menon@example.com", c.Emails.Single().Address);
        Assert.Equal("F", c.Gender);
        Assert.Equal(2, c.Birthday!.Month);
        Assert.Equal(3, c.Birthday.Day);
        Assert.Null(c.Birthday.Year);
        Assert.Equal(TimeSpan.FromHours(-5), c.Anniversary!.UtcOffset);
        Assert.Equal(14, c.Anniversary.Hour);
        VCardProperty custom = c.Find("X-CUSTOM")!;
        Assert.Equal("Keep me\\, as written", custom.EscapedValue);
        Assert.Equal("Keep me, as written", custom.Value);
        Assert.Equal("one", custom.GetParameter("x-param"));
        Assert.Equal(18, c.Properties.Count); // every line kept, VERSION included
    }

    [Fact]
    public void Reads_a_v30_card_with_apple_groups_and_google_url_escape()
    {
        VCard c = One(Helpers.Lf("""
            BEGIN:VCARD
            VERSION:3.0
            PRODID:-//Example//Contacts 1.0//EN
            N:Iyer;Ravi;K.;;
            FN:Ravi K. Iyer
            item1.EMAIL;type=INTERNET;type=pref:ravi@example.net
            item1.X-ABLabel:_$!<Other>!$_
            TEL;type=CELL;type=VOICE;type=pref:+91 98450 12345
            URL:http\://www.example.net/ravi
            NOTE:Line one\nLine two\, with comma\; and semicolon\\backslash
            CATEGORIES:Friends,Work
            NICKNAME:Ravi,RK
            ADR;TYPE=HOME:;;7 Hill St;Chennai;TN;600001;India
            LABEL;TYPE=HOME:7 Hill St\nChennai
            BDAY:1990-04-15
            END:VCARD
            """));
        VCardEmail e = c.Emails.Single();
        Assert.Equal("item1", e.Property.Group);
        Assert.Equal(new[] { "INTERNET", "pref" }, e.Types);
        Assert.True(e.IsPreferred);
        Assert.Null(e.Preference);
        Assert.Equal("_$!<Other>!$_", c.Find("X-ABLabel")!.Value);
        Assert.Equal("http://www.example.net/ravi", c.Urls.Single().Url);
        Assert.Equal("Line one\nLine two, with comma; and semicolon\\backslash", c.Notes.Single());
        Assert.Equal(new[] { "Friends", "Work" }, c.Categories);
        Assert.Equal(new[] { "Ravi", "RK" }, c.Nicknames);
        Assert.Equal(new[] { "K." }, c.Name!.Additional);
        Assert.Equal(1990, c.Birthday!.Year);
        Assert.Equal("7 Hill St\nChennai", c.Find("LABEL")!.Value);
    }

    [Fact]
    public void Reads_a_v21_phone_export_with_quoted_printable_and_photo()
    {
        string text = Helpers.Lf("""
            BEGIN:VCARD
            VERSION:2.1
            N;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:=E0=AE=95=E0=AE=AE=E0=AE=B2=E0=AF=8D;;;;
            FN;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:=E0=AE=95=E0=AE=AE=
            =E0=AE=B2=E0=AF=8D
            NOTE;ENCODING=QUOTED-PRINTABLE:a=3Db=0D=0Anext line
            TEL;CELL;PREF:+91 98450 00000
            TEL;HOME;VOICE:020 5550 0000
            PHOTO;ENCODING=BASE64;JPEG:/9j/4AAQ
              SkZJRgAB

            ORG:Kovai Traders, Pvt; Accounts
            END:VCARD
            """);
        VCardReadResult r = VCardReader.Read(Crlf(text));
        Assert.Empty(r.Warnings);
        VCard c = r.Cards.Single();
        Assert.Equal("கமல்", c.FormattedName);
        Assert.Equal(new[] { "கமல்" }, c.Name!.Family);
        Assert.Equal("a=b\r\nnext line", c.Notes.Single());
        Assert.Equal(new[] { "CELL", "PREF" }, c.Phones[0].Types);
        Assert.True(c.Phones[0].IsPreferred);
        Assert.Equal(new[] { "HOME", "VOICE" }, c.Phones[1].Types);
        VCardPhoto photo = c.Photo!;
        Assert.Equal("JPEG", photo.MediaType);
        Assert.Equal(Convert.FromBase64String("/9j/4AAQSkZJRgAB"), photo.Data!.Value.ToArray());
        // 2.1: ',' is not a separator
        Assert.Equal("Kovai Traders, Pvt", c.Organization!.Name);
        Assert.Equal(new[] { " Accounts" }, c.Organization.Units);
    }

    [Fact]
    public void V21_base64_without_indentation()
    {
        VCard c = One(Helpers.Lf("""
            BEGIN:VCARD
            VERSION:2.1
            FN:Mira
            PHOTO;ENCODING=BASE64;TYPE=PNG:iVBORw0K
            GgoAAAAN
            SUhEUg==

            TEL:1
            END:VCARD
            """));
        Assert.Equal(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUg=="), c.Photo!.Data!.Value.ToArray());
        Assert.Equal("1", c.Phones.Single().Number);
    }

    [Fact]
    public void Quoted_printable_charset_applies_even_to_string_input_but_plain_values_are_already_text()
    {
        // The text is already decoded by the caller: CHARSET does not apply to plain values...
        VCard c = One("BEGIN:VCARD\nVERSION:3.0\nFN;CHARSET=X-NOPE:Zoë\nEND:VCARD");
        Assert.Equal("Zoë", c.FormattedName);
    }

    [Fact]
    public void Unknown_charset_is_a_warning_and_the_file_encoding_is_used()
    {
        VCardReadResult r = VCardReader.Read(Crlf("BEGIN:VCARD\nVERSION:2.1\nFN;CHARSET=X-NOPE;ENCODING=QUOTED-PRINTABLE:Zo=C3=AB\nEND:VCARD"));
        Assert.Equal("Zoë", r.Cards.Single().FormattedName);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.UnknownCharset && w.LineNumber == 3);
    }

    [Fact]
    public void Byte_input_with_a_legacy_file_encoding()
    {
        byte[] latin = Encoding.Latin1.GetBytes(Crlf("BEGIN:VCARD\nVERSION:3.0\nFN:Jos\u00e9 M\u00fcller\nEND:VCARD"));
        Assert.Equal("José Müller", ReadBytes(latin, Encoding.Latin1).Cards.Single().FormattedName);
    }

    [Fact]
    public void Utf16_bytes_are_converted_first()
    {
        byte[] u16 = Encoding.Unicode.GetBytes(Crlf("BEGIN:VCARD\nVERSION:4.0\nFN:அன்பு\nEND:VCARD"));
        VCardReadResult r = ReadBytes(u16, Encoding.Unicode);
        Assert.Equal("அன்பு", r.Cards.Single().FormattedName);
    }

    [Fact]
    public void Invalid_utf8_bytes_are_counted_and_reported()
    {
        byte[] b = Encoding.UTF8.GetBytes(Crlf("BEGIN:VCARD\nVERSION:4.0\nFN:ab\nEND:VCARD"));
        int at = Array.IndexOf(b, (byte)'a');
        b[at] = 0xFF;
        VCardReadResult r = ReadBytes(b, new UTF8Encoding(false, false));
        Assert.Equal("\uFFFDb", r.Cards.Single().FormattedName);
        Assert.Equal(1, r.ReplacementCount);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.ReplacementCharacters);
    }

    [Fact]
    public void Caret_encoding_is_not_applied_in_v30()
    {
        VCard c = One("BEGIN:VCARD\nVERSION:3.0\nFN:x\nEMAIL;X-NOTE=\"a^nb\":x@example.com\nEND:VCARD");
        Assert.Equal("a^nb", c.Emails.Single().Property.GetParameter("X-NOTE"));
    }

    [Fact]
    public void Unknown_escapes_are_kept_and_raw_value_is_as_in_the_file()
    {
        VCard c = One("BEGIN:VCARD\nVERSION:3.0\nFN:C:\\temp\\x\nNOTE;ENCODING=QUOTED-PRINTABLE:caf=C3=A9\nEND:VCARD");
        Assert.Equal("C:\\temp\\x", c.FormattedName);
        Assert.Equal("caf=C3=A9", c.Find("NOTE")!.RawValue);
        Assert.Equal("café", c.Notes.Single());
    }

    [Fact]
    public void Folding_with_space_and_tab_and_mixed_line_ends()
    {
        VCard c = VCardReader.Read("BEGIN:VCARD\nVERSION:4.0\rFN:Ka\r\n ma\n\tla\r\nEND:VCARD").Cards.Single();
        Assert.Equal("Kamala", c.FormattedName);
    }

    [Fact]
    public void Several_cards_and_lines_outside()
    {
        VCardReadResult r = VCardReader.Read(Crlf("junk before\nBEGIN:VCARD\nVERSION:3.0\nFN:A\nEND:VCARD\n\nbegin:vcard\nversion:3.0\nfn:B\nend:vcard\nEND:VCARD\n"));
        Assert.Equal(new[] { "A", "B" }, r.Cards.Select(c => c.FormattedName));
        Assert.Equal(new[] { "junk before", "END:VCARD" }, r.LinesOutsideCards);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.LineOutsideComponent && w.LineNumber == 1);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.UnmatchedEnd);
    }

    [Fact]
    public void Malformed_lines_are_kept_and_strict_mode_throws()
    {
        string text = Crlf("BEGIN:VCARD\nVERSION:3.0\nFN:A\nthis line has no colon\nEMAIL;TYPE=\"unterminated:x@example.com\nEND:VCARD");
        VCardReadResult r = VCardReader.Read(text);
        VCard c = r.Cards.Single();
        Assert.Equal(2, c.Properties.Count(p => p.IsMalformed));
        Assert.Equal("this line has no colon", c.Properties[2].RawValue);
        Assert.Empty(c.Emails);
        Assert.Equal(2, r.Warnings.Count(w => w.Code == PimWarningCode.MalformedLine));
        var ex = Assert.Throws<PimFormatException>(() => VCardReader.Read(text, new VCardReaderOptions { Strict = true }));
        Assert.Equal(4, ex.LineNumber);
    }

    [Fact]
    public void Missing_end_keeps_the_card()
    {
        VCardReadResult r = VCardReader.Read(Crlf("BEGIN:VCARD\nVERSION:3.0\nFN:A"));
        Assert.Equal("A", r.Cards.Single().FormattedName);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.MissingEnd && w.LineNumber == 1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("FN:no card here")]
    [InlineData("BEGIN:VCALENDAR\r\nEND:VCALENDAR")]
    public void No_vcard_is_a_format_error(string text)
        => Assert.Throws<PimFormatException>(() => VCardReader.Read(text));

    [Fact]
    public void Nested_agent_card_v21()
    {
        VCard c = One(Helpers.Lf("""
            BEGIN:VCARD
            VERSION:2.1
            FN:Boss
            AGENT:
            BEGIN:VCARD
            VERSION:2.1
            FN:Assistant
            END:VCARD
            TEL:1
            END:VCARD
            """));
        VCardProperty agent = c.Find("AGENT")!;
        Assert.Equal("Assistant", agent.EmbeddedCard!.FormattedName);
        Assert.Equal("1", c.Phones.Single().Number);
    }

    [Fact]
    public void A_nested_card_without_a_host_becomes_a_top_level_card()
    {
        VCardReadResult r = VCardReader.Read(Crlf("BEGIN:VCARD\nVERSION:2.1\nFN:Boss\nTEL:1\nBEGIN:VCARD\nVERSION:2.1\nFN:Stray\nEND:VCARD\nEMAIL:b@example.com\nEND:VCARD\nBEGIN:VCARD\nVERSION:2.1\nFN:Next\nEND:VCARD"));
        Assert.Equal(new[] { "Boss", "Stray", "Next" }, r.Cards.Select(c => c.FormattedName));
        VCard boss = r.Cards[0];
        Assert.DoesNotContain(boss.Properties, p => p.NameIs("AGENT")); // nothing added to the outer card
        Assert.Equal(4, boss.Properties.Count);                         // VERSION, FN, TEL, EMAIL as in the file
        PimWarning w = r.Warnings.Single(x => x.Code == PimWarningCode.MalformedLine);
        Assert.Equal(5, w.LineNumber);
        Assert.Contains("FN \"Stray\"", w.Message);
        Assert.Contains("line 1 (FN \"Boss\")", w.Message);
        Assert.Throws<PimFormatException>(() => VCardReader.Read(Crlf("BEGIN:VCARD\nFN:Boss\nTEL:1\nBEGIN:VCARD\nFN:Stray\nEND:VCARD\nEND:VCARD"), new VCardReaderOptions { Strict = true }));
    }

    [Fact]
    public void Property_and_parameter_names_are_kept_as_written()
    {
        VCard c = One("BEGIN:VCARD\nVERSION:3.0\nFN :Spaced\nEMAIL ; TYPE = work :a@example.com\nEND:VCARD");
        Assert.Equal("Spaced", c.FormattedName);
        VCardProperty email = c.Emails.Single().Property;
        Assert.Equal("EMAIL ", email.Name);
        Assert.Equal(" TYPE ", email.Parameters.Single().Name);
        Assert.Equal(new[] { " work " }, email.Types); // a value: as written too
        Assert.Equal("FN ", c.Find("fn")!.Name);
    }

    [Fact]
    public void Binary_over_the_cap_is_omitted_with_a_warning()
    {
        string b64 = Convert.ToBase64String(new byte[3000]);
        var o = new VCardReaderOptions { MaxBinaryBytes = 1000 };
        VCardReadResult r = VCardReader.Read(Crlf($"BEGIN:VCARD\nVERSION:3.0\nFN:A\nPHOTO;ENCODING=b;TYPE=JPEG:{b64}\nEND:VCARD"), o);
        VCardPhoto p = r.Cards.Single().Photo!;
        Assert.True(p.DataOmitted);
        Assert.Null(p.Data);
        Assert.Equal(b64, p.Property.EscapedValue);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.BinaryOmitted);
    }

    [Fact]
    public void Data_uri_photo_v40_and_photo_uri_is_never_fetched()
    {
        VCard c = One("BEGIN:VCARD\nVERSION:4.0\nFN:A\nPHOTO:data:image/png;base64,iVBORw0KGgo=\nLOGO:https://example.com/logo.png\nEND:VCARD");
        Assert.Equal("image/png", c.Photo!.MediaType);
        Assert.Equal(Convert.FromBase64String("iVBORw0KGgo="), c.Photo.Data!.Value.ToArray());
        Assert.Null(c.Logo!.Data);
        Assert.Equal("https://example.com/logo.png", c.Logo.Uri);
    }

    [Fact]
    public void Invalid_base64_and_quoted_printable_are_warnings()
    {
        VCardReadResult r = VCardReader.Read(Crlf("BEGIN:VCARD\nVERSION:3.0\nFN;ENCODING=QUOTED-PRINTABLE:a=ZZb\nPHOTO;ENCODING=b:!!!\nEND:VCARD"));
        Assert.Equal("a=ZZb", r.Cards.Single().FormattedName);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.InvalidQuotedPrintable);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.InvalidBase64);
    }

    [Fact]
    public void Partial_dates()
    {
        VCardDate D(string s) => VCardDate.Parse(s, false);
        Assert.Equal((1985, 4, 12), (D("19850412").Year, D("19850412").Month, D("19850412").Day));
        Assert.Equal((1985, 4, (int?)null), (D("1985-04").Year, D("1985-04").Month, D("1985-04").Day));
        Assert.Equal(1985, D("1985").Year);
        Assert.Equal((4, 12), (D("--0412").Month!.Value, D("--0412").Day!.Value));
        Assert.Equal(12, D("---12").Day);
        VCardDate t = D("1953-10-15T23:10:00Z");
        Assert.Equal((23, 10, 0), (t.Hour!.Value, t.Minute!.Value, t.Second!.Value));
        Assert.Equal(TimeSpan.Zero, t.UtcOffset);
        Assert.Equal(TimeSpan.FromMinutes(330), D("T102200+0530").UtcOffset);
        Assert.False(D("circa 1800").IsParsed);
        Assert.Equal("circa 1800", D("circa 1800").Text);
        Assert.False(D("2026-13-01").IsParsed);
        VCard c = One("BEGIN:VCARD\nVERSION:4.0\nFN:A\nBDAY;VALUE=text:circa 1800\nEND:VCARD");
        Assert.True(c.Birthday!.IsText);
    }
}

using System.Text;
using Chuvadi.Pim.Contacts;
using static Chuvadi.Pim.Tests.Helpers;

namespace Chuvadi.Pim.Tests;

public class VCardWriteTests
{
    private static void AssertSameProperties(VCard a, VCard b)
    {
        var pa = a.Properties.Where(p => !p.NameIs("VERSION")).ToList();
        var pb = b.Properties.Where(p => !p.NameIs("VERSION")).ToList();
        Assert.Equal(pa.Count, pb.Count);
        for (int i = 0; i < pa.Count; i++)
        {
            Assert.Equal(pa[i].Group, pb[i].Group);
            Assert.Equal(pa[i].Name, pb[i].Name);
            Assert.Equal(pa[i].EscapedValue, pb[i].EscapedValue);
            Assert.Equal(pa[i].Parameters.Select(x => x.ToString()), pb[i].Parameters.Select(x => x.ToString()));
        }
    }

    [Fact]
    public void Same_version_round_trip_v40()
    {
        VCard a = One(VCardReadTests.V40);
        var o = new VCardWriterOptions { Version = VCardVersion.V40 };
        string written = VCardWriter.WriteToString(new[] { a }, o);
        VCard b = VCardReader.Read(written).Cards.Single();
        AssertSameProperties(a, b);
        Assert.Empty(o.ConversionNotes);
    }

    [Fact]
    public void Same_version_round_trip_v30_keeps_parameters_exactly()
    {
        string text = "BEGIN:VCARD\nVERSION:3.0\nN:Iyer;Ravi;;;\nFN:Ravi\nitem1.EMAIL;type=INTERNET;type=pref:ravi@example.net\nTEL;TYPE=work,voice:1\nPHOTO;ENCODING=b;TYPE=JPEG:/9j/4AAQ\nX-Y;Z=\"a:b\":v\\,w\nEND:VCARD";
        VCard a = One(text);
        var o = new VCardWriterOptions();
        string written = VCardWriter.WriteToString(new[] { a }, o);
        Assert.Contains("item1.EMAIL;type=INTERNET;type=pref:ravi@example.net\r\n", written);
        Assert.Contains("PHOTO;ENCODING=b;TYPE=JPEG:/9j/4AAQ\r\n", written);
        Assert.Contains("X-Y;Z=\"a:b\":v\\,w\r\n", written);
        AssertSameProperties(a, VCardReader.Read(written).Cards.Single());
        Assert.Empty(o.ConversionNotes);
    }

    [Fact]
    public void From_v21_to_v30()
    {
        VCard a = One(Helpers.Lf("""
            BEGIN:VCARD
            VERSION:2.1
            N;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:=E0=AE=95=E0=AE=AE=E0=AE=B2=E0=AF=8D;;;;
            FN;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:=E0=AE=95=E0=AE=AE=E0=AE=B2=E0=AF=8D
            TEL;CELL;PREF:+91 98450 00000
            ORG:Kovai Traders, Pvt; Accounts
            PHOTO;ENCODING=BASE64;JPEG:/9j/4AAQ
            END:VCARD
            """));
        var o = new VCardWriterOptions();
        string w = VCardWriter.WriteToString(new[] { a }, o);
        Assert.Contains("VERSION:3.0\r\n", w);
        Assert.Contains("FN:கமல்\r\n", w);
        Assert.Contains("TEL;TYPE=CELL,PREF:+91 98450 00000\r\n", w);
        Assert.Contains("ORG:Kovai Traders\\, Pvt; Accounts\r\n", w); // the 2.1 comma is literal, escaped in 3.0
        Assert.Contains("PHOTO;ENCODING=b;TYPE=JPEG:/9j/4AAQ\r\n", w);
        Assert.DoesNotContain("CHARSET", w);
        Assert.DoesNotContain("QUOTED-PRINTABLE", w);
        VCard b = VCardReader.Read(w).Cards.Single();
        Assert.Equal(a.FormattedName, b.FormattedName);
        Assert.Equal(a.Organization!.Name, b.Organization!.Name);
        Assert.Equal(a.Photo!.Data!.Value.ToArray(), b.Photo!.Data!.Value.ToArray());
        Assert.Contains(o.ConversionNotes, n => n.Code == PimWarningCode.FormChanged);
    }

    [Fact]
    public void From_v30_to_v40()
    {
        VCard a = One(Helpers.Lf("""
            BEGIN:VCARD
            VERSION:3.0
            N:Iyer;Ravi;;;
            FN:Ravi
            EMAIL;TYPE=INTERNET,pref:ravi@example.net
            ADR;TYPE=HOME:;;7 Hill St;Chennai;TN;600001;India
            LABEL;TYPE=HOME:7 Hill St\nChennai
            PHOTO;ENCODING=b;TYPE=JPEG:/9j/4AAQ
            MAILER:Example Mail
            END:VCARD
            """));
        var o = new VCardWriterOptions { Version = VCardVersion.V40 };
        string w = VCardWriter.WriteToString(new[] { a }, o);
        Assert.Contains("EMAIL;TYPE=INTERNET;PREF=1:ravi@example.net\r\n", w);
        Assert.Contains("ADR;TYPE=HOME;LABEL=7 Hill St^nChennai:;;7 Hill St;Chennai;TN;600001;India\r\n", w);
        Assert.DoesNotContain("\r\nLABEL", w);
        Assert.Contains("PHOTO:data:image/jpeg;base64,/9j/4AAQ\r\n", w);
        Assert.Contains("MAILER:Example Mail\r\n", w);
        Assert.Contains(o.ConversionNotes, n => n.Code == PimWarningCode.NotInTargetVersion && n.Message.Contains("MAILER"));
        VCard b = VCardReader.Read(w).Cards.Single();
        Assert.Equal("7 Hill St\nChennai", b.Addresses.Single().Label);
        Assert.Equal(1, b.Emails.Single().Preference);
        Assert.Equal(a.Photo!.Data!.Value.ToArray(), b.Photo!.Data!.Value.ToArray());
    }

    [Fact]
    public void From_v40_to_v30_refuses_a_quote_in_a_parameter()
    {
        // The 4.0 card's ADR LABEL holds a double quote (^') and a line break (^n): 3.0 cannot carry them (D-431 H4).
        VCard a = One(VCardReadTests.V40);
        var ex = Assert.Throws<PimWriteException>(() => VCardWriter.WriteToString(new[] { a }));
        Assert.Equal(PimWriteProblem.CharacterNotWritable, ex.Problem);
        Assert.Equal(("ADR", "LABEL", 11, 1), (ex.PropertyName, ex.ParameterName, ex.LineNumber!.Value, ex.CardNumber));
        Assert.Equal("line break", ex.Character); // the first one in the value: "Suite 4\n12 …"
        Assert.Contains("vCard 4.0", ex.Message);
        Assert.NotNull(VCardWriter.WriteToString(new[] { a }, new VCardWriterOptions { Version = VCardVersion.V40 })); // 4.0 can
    }

    [Fact]
    public void From_v40_to_v30()
    {
        VCard a = One(VCardReadTests.V40.Replace("ADR;TYPE=work;LABEL=\"Suite 4^n12 Lake Road ^'North^'\":", "ADR;TYPE=work:")
            .Replace("END:VCARD", "PHOTO:data:image/png;base64,iVBORw0KGgo=\nKIND:individual\nEND:VCARD"));
        var o = new VCardWriterOptions();
        string w = VCardWriter.WriteToString(new[] { a }, o);
        Assert.Contains("TEL;VALUE=uri;TYPE=work,voice,pref:tel:+91-20-5550-1234;ext=102\r\n", w);
        Assert.Contains("PHOTO;ENCODING=b;TYPE=PNG:iVBORw0KGgo=\r\n", w);
        Assert.Contains("LANG;PREF=2:en\r\n", w); // PREF=2 has no 3.0 counterpart: kept
        Assert.Contains(o.ConversionNotes, n => n.Code == PimWarningCode.NotInTargetVersion && n.Message.Contains("KIND"));
        Assert.DoesNotContain(o.ConversionNotes, n => n.Code == PimWarningCode.RequiredPropertyMissing); // FN and N are there
    }

    [Fact]
    public void Folding_never_splits_a_character_and_unfolds_back()
    {
        var c = new VCard();
        c.FormattedName = string.Concat(Enumerable.Repeat("தமிழ் 🎉 é ", 40));
        c.SetName("Family", "Given");
        string w = VCardWriter.WriteToString(new[] { c });
        foreach (string line in w.Split("\r\n"))
            Assert.True(Encoding.UTF8.GetByteCount(line) <= 75, line);
        Assert.Equal(c.FormattedName, VCardReader.Read(w).Cards.Single().FormattedName);
        byte[] bytes = VCardWriter.Write(new[] { c });
        Assert.Equal(w, Encoding.UTF8.GetString(bytes));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, VCardWriter.Write(new[] { c }, new VCardWriterOptions { WriteByteOrderMark = true })[..3]);
    }

    [Fact]
    public void Built_cards_are_escaped_and_required_properties_reported()
    {
        var c = new VCard();
        c.FormattedName = "A, B; C\\D\nE";
        c.AddEmail("a@example.com", "work");
        c.AddAddress("", "", "1 Road, Block; 2", "Pune", "MH", "411045", "India", "home");
        var o = new VCardWriterOptions();
        string w = VCardWriter.WriteToString(new[] { c }, o);
        Assert.Contains("FN:A\\, B\\; C\\\\D\\nE\r\n", w);
        Assert.Contains("ADR;TYPE=home:;;1 Road\\, Block\\; 2;Pune;MH;411045;India\r\n", w);
        Assert.Contains(o.ConversionNotes, n => n.Code == PimWarningCode.RequiredPropertyMissing && n.Message.Contains("N is required"));
        VCard b = VCardReader.Read(w).Cards.Single();
        Assert.Equal(c.FormattedName, b.FormattedName);
        Assert.Equal(new[] { "1 Road, Block; 2" }, b.Addresses.Single().Street);
    }

    [Fact]
    public void Nested_agent_is_written_as_an_escaped_value()
    {
        VCard a = One("BEGIN:VCARD\nVERSION:2.1\nFN:Boss\nAGENT:\nBEGIN:VCARD\nVERSION:2.1\nFN:Assistant\nEND:VCARD\nEND:VCARD");
        string w = VCardWriter.WriteToString(new[] { a });
        Assert.Contains("AGENT:BEGIN:VCARD\\nVERSION:3.0\\nFN:Assistant\\nEND:VCARD\r\n", w.Replace("\r\n ", ""));
    }

    [Fact]
    public void Malformed_lines_are_refused_not_dropped()
    {
        VCard a = One("BEGIN:VCARD\nVERSION:3.0\nN:A;B;;;\nFN:A\nbroken line\nEND:VCARD");
        var ex = Assert.Throws<PimWriteException>(() => VCardWriter.WriteToString(new[] { a }));
        Assert.Equal(PimWriteProblem.MalformedProperty, ex.Problem);
        Assert.Equal(5, ex.LineNumber);
        Assert.Contains("broken line", ex.Message);
        // Removing it on purpose is the caller's choice:
        a.Properties.Remove(a.Properties.Single(p => p.IsMalformed));
        Assert.DoesNotContain("broken", VCardWriter.WriteToString(new[] { a }));
    }

    [Fact]
    public void A_nested_card_and_a_value_on_one_property_are_refused()
    {
        var c = new VCard { FormattedName = "Boss" };
        c.Properties.Add(new VCardProperty("AGENT", "some text") { EmbeddedCard = new VCard { FormattedName = "Assistant" } });
        var ex = Assert.Throws<PimWriteException>(() => VCardWriter.WriteToString(new[] { new VCard { FormattedName = "First" }, c }));
        Assert.Equal((PimWriteProblem.EmbeddedCardWithValue, 2, "AGENT"), (ex.Problem, ex.CardNumber, ex.PropertyName));
    }

    [Fact]
    public void Nothing_is_written_to_the_stream_when_the_writer_refuses()
    {
        VCard bad = One("BEGIN:VCARD\nVERSION:3.0\nFN:A\nbroken\nEND:VCARD");
        var ms = new MemoryStream();
        Assert.Throws<PimWriteException>(() => VCardWriter.Write(ms, new[] { new VCard { FormattedName = "ok" }, bad }));
        Assert.Equal(0, ms.Length);
    }

    [Fact]
    public void Names_are_written_back_exactly_as_read()
    {
        VCard a = One("BEGIN:VCARD\nVERSION:3.0\nFN:A\nTEL ; TYPE=work:1\nEND:VCARD");
        Assert.Equal("TEL ", a.Phones.Single().Property.Name);
        Assert.Equal(" TYPE", a.Phones.Single().Property.Parameters.Single().Name);
        Assert.Equal(new[] { "work" }, a.Phones.Single().Types);
        Assert.Contains("TEL ; TYPE=work:1\r\n", VCardWriter.WriteToString(new[] { a }));
    }
}

public class VCardWriteNestingTests
{
    [Fact]
    public void Deep_nesting_is_refused_unless_the_limit_is_raised_and_a_loop_always_is()
    {
        VCard Chain(int depth)
        {
            var root = new VCard { FormattedName = "1" };
            VCard cur = root;
            for (int i = 2; i <= depth; i++)
            {
                var next = new VCard { FormattedName = i.ToString() };
                cur.Properties.Add(new VCardProperty("AGENT", "") { EmbeddedCard = next });
                cur = next;
            }
            return root;
        }
        var ex = Assert.Throws<PimWriteException>(() => VCardWriter.WriteToString(new[] { Chain(5) }));
        Assert.Equal((PimWriteProblem.NestingTooDeep, 5, "AGENT", 1), (ex.Problem, ex.Depth!.Value, ex.PropertyName, ex.CardNumber));
        Assert.Contains("MaxNestingDepth", ex.Message);
        VCardWriter.WriteToString(new[] { Chain(4) }); // the default allows 4
        string w = VCardWriter.WriteToString(new[] { Chain(8) }, new VCardWriterOptions { MaxNestingDepth = 8 });
        Assert.Contains("FN:8", w.Replace("\r\n ", "").Replace("\\\\", "\\").Replace("\\n", "\n").Replace("\\", ""));

        // 10,000 deep with no limit and a loop at the bottom: no stack overflow, and the loop is refused.
        VCard deep = Chain(10_000);
        VCard last = deep;
        while (last.Find("AGENT")?.EmbeddedCard is VCard n) last = n;
        last.Properties.Add(new VCardProperty("AGENT", "") { EmbeddedCard = deep });
        Exception? caught = null;
        var t = new Thread(() =>
        {
            try { VCardWriter.WriteToString(new[] { deep }, new VCardWriterOptions { MaxNestingDepth = null }); }
            catch (Exception e) { caught = e; }
        }, 256 * 1024);
        t.Start();
        t.Join();
        Assert.Equal(PimWriteProblem.NestingLoop, Assert.IsType<PimWriteException>(caught).Problem);
        var self = new VCard { FormattedName = "self" };
        self.Properties.Add(new VCardProperty("AGENT", "") { EmbeddedCard = self });
        Assert.Equal(PimWriteProblem.NestingLoop, Assert.Throws<PimWriteException>(() => VCardWriter.WriteToString(new[] { self }, new VCardWriterOptions { MaxNestingDepth = null })).Problem);
    }
}

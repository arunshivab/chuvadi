using System.Text;
using System.Xml.Linq;
using static Chuvadi.Structured.Tests.TestData;

namespace Chuvadi.Structured.Tests;

public class XmlTests
{
    [Fact]
    public void Keeps_everything_as_written()
    {
        string xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<!-- top -->\n<a xmlns=\"urn:x\" xmlns:p=\"urn:p\" p:k=\" v  \">  <b>Text  with  spaces </b><![CDATA[<raw>&]]><?pi data?></a>";
        XDocument d = StructuredReader.ReadXml(Utf8(xml));
        Assert.Equal("1.0", d.Declaration!.Version);
        Assert.Equal("utf-8", d.Declaration.Encoding);
        Assert.Equal("\n", ((XText)d.Nodes().First()).Value); // whitespace between top-level nodes kept
        Assert.Equal(" top ", d.Nodes().OfType<XComment>().Single().Value);
        XElement a = d.Root!;
        Assert.Equal(XName.Get("a", "urn:x"), a.Name);
        Assert.Equal(" v  ", a.Attribute(XName.Get("k", "urn:p"))!.Value);
        Assert.Equal("  ", ((XText)a.Nodes().First()).Value);
        Assert.Equal("Text  with  spaces ", a.Element(XName.Get("b", "urn:x"))!.Value);
        Assert.Contains(a.Nodes(), n => n is XCData c && c.Value == "<raw>&");
        Assert.Contains(a.Nodes(), n => n is XProcessingInstruction p && p.Target == "pi" && p.Data == "data");
        Assert.Equal("urn:p", a.Attribute(XNamespace.Xmlns + "p")!.Value);
    }

    [Fact]
    public void Mixed_content_keeps_document_order()
    {
        string xml = "<!--c0--><r>t1<a>x<b/>y</a>t2<!--c1--><c><d>z</d></c>t3</r><!--c2-->";
        XDocument d = StructuredReader.ReadXml(Utf8(xml));
        Assert.Equal(xml.Replace("<b/>", "<b />"), d.ToString(SaveOptions.DisableFormatting)); // XLinq writes empty elements as <b />
    }

    [Fact]
    public void Predefined_entities_and_character_references_work()
    {
        XDocument d = StructuredReader.ReadXml(Utf8("<a>&amp;&lt;&gt;&quot;&apos;&#233;&#x20AC;" + string.Concat(Enumerable.Repeat("&amp;", 5000)) + "</a>"));
        Assert.StartsWith("&<>\"'é€", d.Root!.Value);
        Assert.Equal(7 + 5000, d.Root.Value.Length);
    }

    [Fact]
    public void Dtd_is_refused()
    {
        var ex = Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Utf8("<!DOCTYPE a><a/>")));
        Assert.Contains("DTD", ex.Message);
    }

    [Fact]
    public void Billion_laughs_is_refused()
    {
        string bomb = TestData.Lf("""
            <?xml version="1.0"?>
            <!DOCTYPE lolz [
             <!ENTITY lol "lol">
             <!ENTITY lol2 "&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;">
             <!ENTITY lol3 "&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;">
            ]>
            <lolz>&lol3;</lolz>
            """);
        Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Utf8(bomb)));
        Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Utf8(bomb), StructuredReadLimits.ForTrustedInput()));
    }

    [Fact]
    public void External_entities_are_refused_and_nothing_is_read()
    {
        string path = Path.Combine(Path.GetTempPath(), "chuvadi-structured-secret.txt");
        File.WriteAllText(path, "SECRET");
        try
        {
            string xxe = $"<?xml version=\"1.0\"?><!DOCTYPE a [<!ENTITY x SYSTEM \"file://{path}\">]><a>&x;</a>";
            Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Utf8(xxe), StructuredReadLimits.ForTrustedInput()));
            string http = "<?xml version=\"1.0\"?><!DOCTYPE a SYSTEM \"http://192.0.2.1/x.dtd\"><a/>";
            Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Utf8(http)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Undeclared_entity_is_a_format_error()
        => Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Utf8("<a>&nbsp;</a>")));

    [Fact]
    public void Malformed_xml_reports_line_and_position()
    {
        var ex = Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Utf8("<a>\n<b></a>")));
        Assert.Equal(2, ex.LineNumber);
        Assert.NotNull(ex.LinePosition);
        Assert.IsType<System.Xml.XmlException>(ex.InnerException);
    }

    [Fact]
    public void Depth_limit()
    {
        string Nest(int n) => string.Concat(Enumerable.Repeat("<a>", n)) + string.Concat(Enumerable.Repeat("</a>", n));
        StructuredReader.ReadXml(Utf8(Nest(64)));
        var ex = Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadXml(Utf8(Nest(65))));
        Assert.Equal("MaxDepth", ex.LimitName);
        Assert.Equal(64, ex.Limit);
        Assert.Equal(65, ex.Actual);
    }

    [Fact]
    public void Very_deep_trusted_input_reads_on_a_small_stack()
    {
        string deep = string.Concat(Enumerable.Repeat("<a>", 100_000)) + string.Concat(Enumerable.Repeat("</a>", 100_000));
        Exception? failure = null;
        var t = new Thread(() =>
        {
            try { StructuredReader.ReadXml(Utf8(deep), StructuredReadLimits.ForTrustedInput()); }
            catch (Exception e) { failure = e; }
        }, 256 * 1024);
        t.Start();
        t.Join();
        Assert.Null(failure);
    }

    [Fact]
    public void Node_limit_counts_attributes()
    {
        var limits = new StructuredReadLimits { MaxNodes = 3 };
        StructuredReader.ReadXml(Utf8("<a x='1'><b/></a>"), limits);
        var ex = Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadXml(Utf8("<a x='1' y='2'><b/></a>"), limits));
        Assert.Equal("MaxNodes", ex.LimitName);
    }

    [Theory]
    [InlineData("<a>12345</a>")]
    [InlineData("<a x='12345'/>")]
    [InlineData("<a><!--12345--></a>")]
    [InlineData("<a><![CDATA[12345]]></a>")]
    [InlineData("<abcde/>")]
    public void String_limit(string xml)
    {
        var ex = Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadXml(Utf8(xml), new StructuredReadLimits { MaxStringChars = 4 }));
        Assert.Equal("MaxStringChars", ex.LimitName);
    }

    [Fact]
    public void Input_limit_for_span_and_stream()
    {
        var limits = new StructuredReadLimits { MaxInputBytes = 10 };
        byte[] data = Utf8("<a>0123456789</a>");
        Assert.Equal("MaxInputBytes", Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadXml(data, limits)).LimitName);
        Assert.Equal("MaxInputBytes", Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadXml(new MemoryStream(data), limits)).LimitName);
        Assert.Equal("MaxInputBytes", Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadXml(new NonSeekable(data), limits)).LimitName);
    }

    [Fact]
    public void Stream_is_left_open()
    {
        var ms = new MemoryStream(Utf8("<a/>"));
        StructuredReader.ReadXml(ms);
        Assert.True(ms.CanRead);
    }

    [Fact]
    public void Utf8_bom_and_utf16_are_read()
    {
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?><a>é€𝄞</a>";
        byte[] le = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(xml)).ToArray();
        byte[] beNoBom = Encoding.BigEndianUnicode.GetBytes(xml);
        byte[] leNoBom = Encoding.Unicode.GetBytes(xml);
        foreach (byte[] b in new[] { le, beNoBom, leNoBom })
            Assert.Equal("é€𝄞", StructuredReader.ReadXml(b).Root!.Value);
        byte[] u8bom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Utf8("<a>é</a>")).ToArray();
        Assert.Equal("é", StructuredReader.ReadXml(u8bom).Root!.Value);
    }

    [Fact]
    public void Invalid_utf8_is_refused_with_its_offset()
    {
        byte[] b = Utf8("<a>ok</a>");
        b[4] = 0xFF;
        var ex = Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(b));
        Assert.Contains("offset 4", ex.Message);
    }

    [Fact]
    public void Bom_and_declaration_that_disagree_are_refused()
    {
        byte[] b = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Utf8("<?xml version=\"1.0\" encoding=\"UTF-16\"?><a/>")).ToArray();
        Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(b));
        Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Utf8("<?xml version=\"1.0\" encoding=\"utf-16\"?><a/>")));
    }

    [Fact]
    public void Legacy_declared_encodings_use_the_whatwg_labels_strictly()
    {
        var w1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        byte[] b = w1252.GetBytes("<?xml version=\"1.0\" encoding=\"windows-1252\"?><a>caf\u00e9 \u20ac</a>");
        Assert.Equal("café €", StructuredReader.ReadXml(b).Root!.Value);
        // iso-8859-1 reads as windows-1252 (WHATWG), so 0x80 is the euro sign
        byte[] l1 = Encoding.ASCII.GetBytes("<?xml version='1.0' encoding='ISO-8859-1'?><a>").Concat(new byte[] { 0x80 }).Concat(Encoding.ASCII.GetBytes("</a>")).ToArray();
        Assert.Equal("€", StructuredReader.ReadXml(l1).Root!.Value);
        var sjis = CodePagesEncodingProvider.Instance.GetEncoding(932)!;
        Assert.Equal("表示", StructuredReader.ReadXml(sjis.GetBytes("<?xml version=\"1.0\" encoding=\"Shift_JIS\"?><a>表示</a>")).Root!.Value);
    }

    [Fact]
    public void Legacy_encoding_with_an_invalid_byte_or_unknown_label_is_refused()
    {
        // 0x81 0x20 is not valid Shift_JIS
        byte[] bad = Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"shift_jis\"?><a>").Concat(new byte[] { 0x81, 0x20 }).Concat(Encoding.ASCII.GetBytes("</a>")).ToArray();
        Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(bad));
        Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"x-no-such\"?><a/>")));
        Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"iso-2022-kr\"?><a/>")));
    }

    [Fact]
    public void Control_characters_are_refused()
        => Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Utf8("<a>\u0001</a>")));

    [Fact]
    public void Empty_input_is_a_format_error()
        => Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(Array.Empty<byte>()));

    [Fact]
    public void Cancelled_token_throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => StructuredReader.ReadXml(Utf8("<a/>"), null, cts.Token));
    }

    internal sealed class NonSeekable(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

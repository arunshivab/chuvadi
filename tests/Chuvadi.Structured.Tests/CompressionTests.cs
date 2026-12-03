using System.Xml.Linq;
using static Chuvadi.Structured.Tests.TestData;

namespace Chuvadi.Structured.Tests;

public class CompressionTests
{
    [Fact]
    public void Gzip_and_zip_are_unwrapped()
    {
        byte[] xml = Utf8("<a>x</a>");
        Assert.Equal("x", StructuredReader.ReadXml(Gzip(xml)).Root!.Value);
        Assert.Equal("x", StructuredReader.ReadXml(ZipOf(("r.xml", xml))).Root!.Value);
        using var j = StructuredReader.ReadJson(Gzip(Utf8("[7]")));
        Assert.Equal(7, j.RootElement[0].GetInt32());
    }

    [Fact]
    public void Concatenated_gzip_members_are_read()
    {
        byte[] both = Gzip(Utf8("<a>1")).Concat(Gzip(Utf8("2</a>"))).ToArray();
        Assert.Equal("12", StructuredReader.ReadXml(both).Root!.Value);
    }

    [Fact]
    public void Gzip_bomb_hits_the_ratio_limit()
    {
        byte[] zeros = Gzip(new byte[32 * 1024 * 1024]);
        var ex = Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadXml(zeros));
        Assert.Equal("MaxCompressionRatio", ex.LimitName);
    }

    [Fact]
    public void Decompressed_size_limit()
    {
        var rnd = new Random(1);
        byte[] data = new byte[3 * 1024 * 1024];
        rnd.NextBytes(data);
        var limits = new StructuredReadLimits { MaxDecompressedBytes = 1024 * 1024 };
        Assert.Equal("MaxDecompressedBytes", Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadXml(Gzip(data), limits)).LimitName);
        Assert.Equal("MaxDecompressedBytes", Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadXml(ZipOf(("r.xml", data)), limits)).LimitName);
    }

    [Fact]
    public void Zip_bomb_hits_the_ratio_limit()
    {
        var ex = Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadXml(ZipOf(("r.xml", new byte[32 * 1024 * 1024]))));
        Assert.Equal("MaxCompressionRatio", ex.LimitName);
    }

    [Fact]
    public void Zip_must_hold_exactly_one_file()
    {
        Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(ZipOf(("a.xml", Utf8("<a/>")), ("b.xml", Utf8("<b/>")))));
        Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(ZipOf()));
    }

    [Fact]
    public void Encrypted_zip_is_a_format_error()
    {
        var ex = Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadXml(ZipWith("pw", ("a.xml", Utf8("<a/>")))));
        Assert.Contains("encrypted", ex.Message);
    }

    [Fact]
    public void Damaged_gzip_and_zip_are_format_errors()
    {
        byte[] gz = Gzip(Utf8("<a>hello hello hello</a>"));
        gz[12] ^= 0xFF;
        Assert.ThrowsAny<StructuredFormatException>(() => StructuredReader.ReadXml(gz));
        byte[] zip = ZipOf(("a.xml", Utf8("<a>hello</a>")));
        Array.Resize(ref zip, zip.Length - 10);
        Assert.ThrowsAny<StructuredFormatException>(() => StructuredReader.ReadXml(zip));
    }

    [Fact]
    public void Trusted_input_turns_the_caps_off()
    {
        XDocument d = StructuredReader.ReadXml(Gzip(Utf8("<a>" + new string(' ', 8 * 1024 * 1024) + "</a>")), StructuredReadLimits.ForTrustedInput());
        Assert.Equal(8 * 1024 * 1024, d.Root!.Value.Length);
    }
}

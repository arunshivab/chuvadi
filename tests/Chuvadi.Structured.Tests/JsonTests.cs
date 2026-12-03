using System.Text;
using System.Text.Json;
using static Chuvadi.Structured.Tests.TestData;

namespace Chuvadi.Structured.Tests;

public class JsonTests
{
    [Fact]
    public void Reads_values_exactly()
    {
        using JsonDocument d = StructuredReader.ReadJson(Utf8("{\"n\":1.000,\"big\":123456789012345678901234567890,\"s\":\" x \"}"));
        Assert.Equal("1.000", d.RootElement.GetProperty("n").GetRawText());
        Assert.Equal("123456789012345678901234567890", d.RootElement.GetProperty("big").GetRawText());
        Assert.Equal(" x ", d.RootElement.GetProperty("s").GetString());
    }

    [Fact]
    public void Duplicate_names_are_kept()
    {
        using JsonDocument d = StructuredReader.ReadJson(Utf8("{\"a\":1,\"a\":2}"));
        Assert.Equal(new[] { "1", "2" }, d.RootElement.EnumerateObject().Select(p => p.Value.GetRawText()));
    }

    [Fact]
    public void Utf8_bom_is_skipped_utf16_and_utf32_are_refused()
    {
        using (JsonDocument d = StructuredReader.ReadJson(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Utf8("[1]")).ToArray()))
            Assert.Equal(1, d.RootElement.GetArrayLength());
        Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadJson(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("[1]")).ToArray()));
        Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadJson(Encoding.UTF32.GetPreamble().Concat(Encoding.UTF32.GetBytes("[1]")).ToArray()));
    }

    [Fact]
    public void Invalid_utf8_is_refused_with_its_offset()
    {
        byte[] b = Utf8("[\"ab\"]");
        b[3] = 0xC0;
        var ex = Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadJson(b));
        Assert.Contains("offset 3", ex.Message);
    }

    [Theory]
    [InlineData("[1,]")]
    [InlineData("{\"a\":1,}")]
    [InlineData("[1] // c")]
    [InlineData("/* c */ [1]")]
    [InlineData("[1] [2]")]
    [InlineData("{'a':1}")]
    [InlineData("")]
    [InlineData("NaN")]
    public void Not_strict_json_is_refused(string s)
        => Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadJson(Utf8(s)));

    [Fact]
    public void Depth_limit()
    {
        string Nest(int n) => new string('[', n) + new string(']', n);
        StructuredReader.ReadJson(Utf8(Nest(64))).Dispose();
        var ex = Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadJson(Utf8(Nest(65))));
        Assert.Equal(("MaxDepth", 64L, 65L), (ex.LimitName, ex.Limit, ex.Actual));
    }

    [Fact]
    public void Very_deep_trusted_input_reads_on_a_small_stack()
    {
        string deep = new string('[', 100_000) + new string(']', 100_000);
        Exception? failure = null;
        var t = new Thread(() =>
        {
            try { StructuredReader.ReadJson(Utf8(deep), StructuredReadLimits.ForTrustedInput()).Dispose(); }
            catch (Exception e) { failure = e; }
        }, 256 * 1024);
        t.Start();
        t.Join();
        Assert.Null(failure);
    }

    [Fact]
    public void Node_limit_counts_names_and_values()
    {
        var limits = new StructuredReadLimits { MaxNodes = 3 };
        StructuredReader.ReadJson(Utf8("{\"a\":1}"), limits).Dispose();
        Assert.Equal("MaxNodes", Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadJson(Utf8("{\"a\":1,\"b\":2}"), limits)).LimitName);
    }

    [Fact]
    public void String_limit_counts_characters_after_unescaping()
    {
        var limits = new StructuredReadLimits { MaxStringChars = 4 };
        // 24 bytes of escapes, 4 characters: allowed.
        StructuredReader.ReadJson(Utf8("[\"\\u0041\\u0042\\u0043\\u0044\"]"), limits).Dispose();
        Assert.Equal("MaxStringChars", Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadJson(Utf8("[\"12345\"]"), limits)).LimitName);
        Assert.Equal("MaxStringChars", Assert.Throws<StructuredLimitExceededException>(() => StructuredReader.ReadJson(Utf8("{\"12345\":1}"), limits)).LimitName);
    }

    [Fact]
    public void Error_reports_line()
    {
        var ex = Assert.Throws<StructuredFormatException>(() => StructuredReader.ReadJson(Utf8("{\n\"a\":\n}")));
        Assert.Equal(3, ex.LineNumber);
    }
}

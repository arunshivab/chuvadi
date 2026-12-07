using System.Security.Cryptography;
using System.Text;
using Chuvadi.Internal.Text;

namespace Chuvadi.Internal.Tests.Text;

/// <summary>The WHATWG label table moved from Chuvadi.Markup 1.2.0's HtmlEncoding (D-429): same labels, same code pages.</summary>
public class WhatwgEncodingsTests
{
    /// <summary>217 labels; SHA-256 of "label=codepage" lines (lower case, ordinal order, LF between) taken from
    /// Chuvadi.Markup 1.2.0's src/Chuvadi.Markup/Html/HtmlEncoding.cs (tag markup-v1.2.0).</summary>
    private const int Markup120LabelCount = 217;
    private const string Markup120TableSha256 = "8f9b6d65201aa66d6cf7cfc0917c0ed41efad9196d34c1733f5e8113c6307eec";

    [Fact]
    public void Table_IsExactlyMarkup120s()
    {
        Assert.Equal(Markup120LabelCount, WhatwgEncodings.LabelCount);
        string lines = string.Join("\n", WhatwgEncodings.Labels
            .Select(kv => kv.Key.ToLowerInvariant() + "=" + kv.Value)
            .OrderBy(l => l.Split('=')[0], StringComparer.Ordinal));
        string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(lines)));
        Assert.Equal(Markup120TableSha256, hash);
    }

    [Theory]
    [InlineData("utf-8", 65001)]
    [InlineData("UTF8", 65001)]
    [InlineData("  \t\nUtF-8\f\r ", 65001)]
    [InlineData("latin1", 1252)]
    [InlineData("iso-8859-1", 1252)]
    [InlineData("us-ascii", 1252)]
    [InlineData("windows-1252", 1252)]
    [InlineData("utf-16", 1200)]
    [InlineData("utf-16le", 1200)]
    [InlineData("utf-16be", 1201)]
    [InlineData("shift_jis", 932)]
    [InlineData("gbk", 936)]
    [InlineData("gb18030", 54936)]
    [InlineData("koi8-r", 20866)]
    [InlineData("iso-8859-2", 28592)]
    public void GetEncoding_KnownLabels(string label, int codePage)
    {
        Encoding? e = WhatwgEncodings.GetEncoding(label);
        Assert.NotNull(e);
        Assert.Equal(codePage, e!.CodePage);
    }

    [Theory]
    [InlineData("")]
    [InlineData("utf-7")]
    [InlineData("utf-32")]
    [InlineData("nonsense")]
    [InlineData("utf 8")]
    [InlineData(" utf-8")]
    public void GetEncoding_UnknownLabels_AreNull(string label) => Assert.Null(WhatwgEncodings.GetEncoding(label));

    [Fact]
    public void GetEncoding_Null_Throws() => Assert.Throws<ArgumentNullException>(() => WhatwgEncodings.GetEncoding(null!));

    [Fact]
    public void ReplacementLabels_DecodeToOneReplacementCharacter()
    {
        foreach (string label in new[] { "replacement", "iso-2022-kr", "hz-gb-2312", "iso-2022-cn", "iso-2022-cn-ext", "csiso2022kr" })
        {
            Encoding e = WhatwgEncodings.GetEncoding(label)!;
            Assert.Equal("replacement", e.WebName);
            Assert.Equal("�", e.GetString(new byte[] { 0x41, 0x42, 0x43 }));
            Assert.Equal(string.Empty, e.GetString(Array.Empty<byte>()));
        }
    }

    [Fact]
    public void UserDefined_MapsHighBytesToPrivateUse()
    {
        Encoding e = WhatwgEncodings.GetEncoding("x-user-defined")!;
        Assert.Equal("A", e.GetString(new byte[] { 0x41, 0x80, 0xFF }));
    }

    [Fact]
    public void EveryLabel_GivesAnEncodingThatDoesNotThrowOnAnyByte()
    {
        byte[] all = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        foreach (var kv in WhatwgEncodings.Labels)
        {
            Encoding? e = WhatwgEncodings.GetEncoding(kv.Key);
            Assert.True(e is not null, "no encoding for label " + kv.Key);
            _ = e!.GetString(all);
        }
    }

    [Fact]
    public void Windows1252_IsTheRealCodePage()
    {
        Encoding e = WhatwgEncodings.Windows1252;
        Assert.Equal(1252, e.CodePage);
        Assert.Equal("€‘’“”…", e.GetString(new byte[] { 0x80, 0x91, 0x92, 0x93, 0x94, 0x85 }));
        Assert.Equal("é", e.GetString(new byte[] { 0xE9 }));
    }

    [Fact]
    public void TryGetCodePage_TrimsLikeGetEncoding()
    {
        Assert.True(WhatwgEncodings.TryGetCodePage(" Shift_JIS ", out int cp));
        Assert.Equal(932, cp);
        Assert.False(WhatwgEncodings.TryGetCodePage("x", out _));
    }

    [Theory]
    [InlineData(1252)]
    [InlineData(437)]
    [InlineData(850)]
    [InlineData(932)]
    [InlineData(65001)]
    public void FromCodePage_KnownPages(int cp) => Assert.Equal(cp, WhatwgEncodings.FromCodePage(cp)!.CodePage);

    [Fact]
    public void FromCodePage_Unknown_IsNull() => Assert.Null(WhatwgEncodings.FromCodePage(12345));
}

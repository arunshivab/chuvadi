using System.Linq;
using Chuvadi.OpenType;
using Chuvadi.OpenType.Tests;
using Xunit;

namespace Chuvadi.Text.Shaping.Tests;

/// <summary>Language.FromBcp47 (R-TS-0059) and the language system it selects.</summary>
public class LanguageTests
{
    [Theory]
    [InlineData("hi", "HIN ")]
    [InlineData("mr-IN", "MAR ")]
    [InlineData("bn-Beng-BD", "BEN ")]
    [InlineData("or", "ORI ")]
    [InlineData("gu", "GUJ ")]
    [InlineData("pa-Guru", "PAN ")]
    [InlineData("ta", "TAM ")]
    [InlineData("en", "ENG ")]
    [InlineData("EN_us", "ENG ")]
    [InlineData("  de-DE  ", "DEU ")]
    [InlineData("tr", "TRK ")]
    [InlineData("tur", "TRK ")]
    [InlineData("dv", "DIV ")]
    [InlineData("hin-x-private", "HIN ")]
    [InlineData("en-abq", "ABA ")]
    public void MapsALanguageWithOneRegistryTag(string bcp47, string expected)
    {
        Assert.Equal(Tag.Parse(expected), Language.FromBcp47(bcp47).OpenTypeTag);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("zh")]
    [InlineData("zh-Hant-TW")]
    [InlineData("zh-yue")]
    [InlineData("ml")]
    [InlineData("und")]
    [InlineData("x-klingon")]
    [InlineData("i-klingon")]
    [InlineData("qaa")]
    [InlineData("toolongtag")]
    [InlineData("e1")]
    [InlineData("-")]
    public void GivesTheDefaultForSeveralTagsUnknownOrMalformed(string? bcp47)
    {
        Assert.Equal(Language.Default, Language.FromBcp47(bcp47));
    }

    [Fact]
    public void TheMappedLanguageSelectsItsLanguageSystem()
    {
        // latn: the default language system has no features; TRK has locl a -> b.
        const int A = 1, B = 2;
        Node locl = L.Lookup(1, 0, 0, L.N().U16(2).O16(L.Cov1(A)).U16(1, B));
        Node trk = L.LangSys(0xFFFF, 0);
        Node latn = L.N().O16(L.LangSys(0xFFFF)).U16(1).TagField("TRK ").O16(trk);
        Node scripts = L.N().U16(1).TagField("latn").O16(latn);
        Node features = L.N().U16(1).TagField("locl").O16(L.Feature(0));
        Node gsub = L.LayoutTable(scripts, features, L.List(locl));
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12, (0x61, 0x62, A))));
        ShapingFont font = ShapingFont.Get(OpenTypeFont.Load(FontBuilder.Basic(3, unitsPerEm: 1000, advances: new[] { 500, 500, 500 })
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build()));

        int Glyph(Language language) => TextShaper.Shape(font, "a", new ShapeOptions { Language = language }).Select(g => g.GlyphId).Single();

        Assert.Equal(A, Glyph(Language.Default));
        Assert.Equal(B, Glyph(Language.FromBcp47("tr-TR")));
        Assert.Equal(A, Glyph(Language.FromBcp47("de")));
    }
}

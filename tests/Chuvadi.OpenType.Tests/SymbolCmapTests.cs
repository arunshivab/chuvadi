using System.Collections.Generic;
using Xunit;

namespace Chuvadi.OpenType.Tests;

/// <summary>Symbol fonts: single-byte text maps to the font's F0xx range (R-OT-0060, superseding R-OT-0016 in part).</summary>
public class SymbolCmapTests
{
    private static byte[] SymbolCmap(int encoding) => FontBuilder.Cmap((3, encoding, FontBuilder.CmapFormat4(
        new Dictionary<int, int> { [0xF020] = 1, [0xF021] = 2, [0xF041] = 3, [0xF0FF] = 4, [0xF141] = 5 }, useArray: false)));

    /// <summary>A 78-byte OS/2 table (version 0) with only usFirstCharIndex set.</summary>
    private static byte[] Os2(int firstChar)
    {
        byte[] t = new byte[78];
        t[64] = (byte)(firstChar >> 8);
        t[65] = (byte)firstChar;
        return t;
    }

    private static CharacterMap Map(int encoding, byte[]? os2 = null)
    {
        FontBuilder b = FontBuilder.Basic(6).Table("cmap", SymbolCmap(encoding));
        if (os2 is not null)
        {
            b.Table("OS/2", os2);
        }

        return OpenTypeFont.Load(b.Build()).CharacterMap;
    }

    [Fact]
    public void SingleByteTextMapsToTheF0Range()
    {
        // TRACE R-OT-0060
        // No OS/2 table: 0x20 maps to U+F020 (the spec's "code positions beginning with 0xF020").
        CharacterMap map = Map(0);
        Assert.Equal(1, map.GetGlyph(0x20));
        Assert.Equal(2, map.GetGlyph(0x21));
        Assert.Equal(3, map.GetGlyph('A'));
        Assert.Equal(4, map.GetGlyph(0xFF));
        Assert.True(map.HasGlyph('A'));

        // The code points themselves still map, and nothing outside U+0020 to U+00FF is shifted.
        Assert.Equal(3, map.GetGlyph(0xF041));
        Assert.Equal(0, map.GetGlyph(0x1F));
        Assert.Equal(0, map.GetGlyph(0x141));
    }

    [Fact]
    public void OS2FirstCharIndexSetsTheBase()
    {
        // TRACE R-OT-0060
        // "map 0x20 to the OS/2.usFirstCharIndex value": with F121, 'A' (0x41) is looked up at U+F142.
        Assert.Equal(0, Map(0, Os2(0xF121)).GetGlyph('A'));
        Assert.Equal(5, Map(0, Os2(0xF120)).GetGlyph('A'));
        Assert.Equal(3, Map(0, Os2(0xF020)).GetGlyph('A'));
    }

    [Fact]
    public void AUnicodeSubtableIsNotShifted()
    {
        // The same mappings under (3, 1) Unicode: 'A' has no glyph.
        Assert.Equal(0, Map(1).GetGlyph('A'));
        Assert.Equal(3, Map(1).GetGlyph(0xF041));
    }
}

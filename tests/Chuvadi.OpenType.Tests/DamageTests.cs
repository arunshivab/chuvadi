using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Chuvadi.OpenType.Tests;

/// <summary>OpenTypeFont.Damage (R-OT-0059): tables the font lists that can't be read in full.</summary>
public class DamageTests
{
    private static byte[] Gsub() => L.LayoutTable(
        L.N().U16(1).TagField("latn").O16(L.N().O16(L.LangSys(0xFFFF, 0)).U16(0)),
        L.N().U16(1).TagField("liga").O16(L.Feature(0)),
        L.List(L.Lookup(1, 0, 0, L.N().U16(1).O16(L.Cov1(1)).U16(1)))).Build();

    private static byte[] Cmap() => FontBuilder.Cmap((3, 1, FontBuilder.CmapFormat4(new Dictionary<int, int> { [0x41] = 1, [0x42] = 2 }, useArray: false)));

    private static FontBuilder Font(byte[]? gsub = null, byte[]? cmap = null, byte[]? gdef = null)
    {
        FontBuilder b = FontBuilder.Basic(4).Table("cmap", cmap ?? Cmap()).Table("GSUB", gsub ?? Gsub());
        if (gdef is not null)
        {
            b.Table("GDEF", gdef);
        }

        return b;
    }

    private static IReadOnlyList<TableDamage> DamageOf(byte[] font) => OpenTypeFont.Load(font).Damage;

    private static void U16(byte[] b, int at, int v)
    {
        b[at] = (byte)(v >> 8);
        b[at + 1] = (byte)v;
    }

    [Fact]
    public void AnIntactFontHasNone()
    {
        Assert.Empty(DamageOf(Font().Build()));
        Assert.Same(DamageOf(Font().Build()).GetType(), Array.Empty<TableDamage>().GetType());
    }

    [Fact]
    public void ADirectoryRecordOutsideTheDataIsListed()
    {
        byte[] font = Font().Build();
        int numTables = (font[4] << 8) | font[5];
        for (int i = 0; i < numTables; i++)
        {
            int r = 12 + (16 * i);
            if (font[r] == 'G' && font[r + 1] == 'S')
            {
                font[r + 12] = 0x7F;
            }
        }

        OpenTypeFont f = OpenTypeFont.Load(font);
        TableDamage d = Assert.Single(f.Damage);
        Assert.Equal("GSUB", d.Table.ToString());
        Assert.Contains("points outside the font data", d.Reason, StringComparison.Ordinal);
        Assert.Null(f.Gsub);
    }

    [Fact]
    public void ALayoutTableCutToItsHeaderIsListed()
    {
        byte[] cut = { 0, 1, 0, 0, 0, 10, 0, 12, 0, 14 };
        OpenTypeFont f = OpenTypeFont.Load(Font(gsub: cut).Build());
        TableDamage d = Assert.Single(f.Damage);
        Assert.Equal("GSUB", d.Table.ToString());
        Assert.Equal("the script list at offset 10 lies outside the table (10 bytes)", d.Reason);

        // Reading is unchanged: the table is there, its lists empty.
        Assert.NotNull(f.Gsub);
        Assert.Equal(0, f.Gsub!.Lookups.Count);
    }

    [Fact]
    public void ALookupSubtableOffsetPastTheEndIsListed()
    {
        byte[] gsub = Gsub();
        int lookupList = (gsub[8] << 8) | gsub[9];
        int lookup = lookupList + ((gsub[lookupList + 2] << 8) | gsub[lookupList + 3]);
        U16(gsub, lookup + 6, 0xFFF0);
        TableDamage d = Assert.Single(DamageOf(Font(gsub: gsub).Build()));
        Assert.StartsWith("subtable 0 of lookup 0 at offset", d.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ACmapSubtableLongerThanTheTableIsListed()
    {
        byte[] cmap = Cmap();
        int sub = (cmap[8] << 24) | (cmap[9] << 16) | (cmap[10] << 8) | cmap[11];
        U16(cmap, sub + 2, 0xFFFF);
        TableDamage d = Assert.Single(DamageOf(Font(cmap: cmap).Build()));
        Assert.Equal("cmap", d.Table.ToString());
        Assert.Contains("gives a length of 65535", d.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void AGdefOffsetPastTheEndIsListed()
    {
        byte[] gdef = { 0, 1, 0, 0, 0, 0x40, 0, 0, 0, 0, 0, 0 };
        TableDamage d = Assert.Single(DamageOf(Font(gdef: gdef).Build()));
        Assert.Equal("GDEF", d.Table.ToString());
        Assert.Equal("the glyph class definition at offset 64 lies outside the table (12 bytes)", d.Reason);
    }

    [Fact]
    public void TheLiPiFontsAreIntact()
    {
        string dir = System.IO.Path.Combine(Chuvadi.TestSupport.TraceLogCheck.FindRepositoryRoot(), "src", "Chuvadi.Fonts", "Fonts");
        foreach (string file in System.IO.Directory.GetFiles(dir, "*.ttf").Concat(System.IO.Directory.GetFiles(dir, "*.otf")))
        {
            Assert.True(OpenTypeFont.Load(System.IO.File.ReadAllBytes(file)).Damage.Count == 0, System.IO.Path.GetFileName(file));
        }
    }
}

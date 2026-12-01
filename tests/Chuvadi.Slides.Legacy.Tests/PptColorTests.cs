using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>OfficeArtCOLORREF system indices ([MS-ODRAW] §2.2.2): references to the shape's own colours and the
/// modifications, each checked by hand against the specification's definitions.</summary>
public class PptColorTests
{
    private static SlideColor Fill(params (ushort Pid, uint Value)[] props)
    {
        byte[] shape = Shape(1, 2001, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt(props));
        using Presentation p = Load(Build(new[] { (new[] { shape }, Array.Empty<string>()) }));
        return ((SolidFill)((AutoShape)p.Slides[0].Shapes[0]).Fill).Color;
    }

    private static SlideColor Back(params (ushort Pid, uint Value)[] props)
    {
        byte[] shape = Shape(1, 2001, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt(props));
        using Presentation p = Load(Build(new[] { (new[] { shape }, Array.Empty<string>()) }));
        return ((PatternFill)((AutoShape)p.Slides[0].Shapes[0]).Fill).Background;
    }

    [Fact]
    public void Line_colour_reference_and_modifiers()
    {
        // fill = the line colour (0xF2), darkened by 0x80: 0x40 * 128/255 = 32.13 → 0x20; 0xC0 → 96.38 → 0x60.
        SlideColor c = Fill((0x01C0, 0x00C08040), (0x0181, 0x108001F2));
        Assert.Equal("#204060", c.ToHex());
        Assert.Equal("108001F2", c.StoredValue);
        Assert.Equal(new ColorTransform("ppt-darken", 0x80), Assert.Single(c.Transforms));

        // The line colour is #4080C0. Lighten by 0x00 is full white; add and subtract grey 0x40 clamp; reverse subtract
        // from 0xA0; threshold at 0x80.
        Assert.Equal("#FFFFFF", Fill((0x01C0, 0x00C08040), (0x0181, 0x100002F2)).ToHex());
        Assert.Equal("#80C0FF", Fill((0x01C0, 0x00C08040), (0x0181, 0x104003F2)).ToHex());
        Assert.Equal("#004080", Fill((0x01C0, 0x00C08040), (0x0181, 0x104004F2)).ToHex());
        Assert.Equal("#602000", Fill((0x01C0, 0x00C08040), (0x0181, 0x10A005F2)).ToHex());
        Assert.Equal("#00FFFF", Fill((0x01C0, 0x00C08040), (0x0181, 0x108006F2)).ToHex());
    }

    [Fact]
    public void Invert_high_bit_and_grey()
    {
        Assert.Equal("#BF7F3F", Fill((0x01C0, 0x00C08040), (0x0181, 0x100020F2)).ToHex());
        Assert.Equal("#C000C0", Fill((0x01C0, 0x00408040), (0x0181, 0x100040F2)).ToHex());
        // grey (Rec. 601) of #408040: 0.299*64 + 0.587*128 + 0.114*64 = 101.57 → 0x66, then inverted → 0x99.
        Assert.Equal("#999999", Fill((0x01C0, 0x00408040), (0x0181, 0x1000A0F2)).ToHex());
    }

    [Fact]
    public void Defaults_and_the_fill_or_line_choices()
    {
        Assert.Equal("#808080", Fill((0x0181, 0x100000F3)).ToHex());                     // shadow default
        Assert.Equal("#000000", Fill((0x0181, 0x100000F1)).ToHex());                     // has a line: its default black
        // no line: 0xF1 on the pattern background names the fill colour (#FF0000).
        Assert.Equal("#FF0000", Back((0x0180, 1), (0x01FF, 0x00080000), (0x0181, 0x000000FF), (0x0183, 0x100000F1)).ToHex());
        // pattern fill whose background is the fill colour lightened by 0x80.
        SlideColor back = Back((0x0180, 1), (0x0181, 0x00000080), (0x0183, 0x108002F0));
        Assert.Equal("#BF7F7F", back.ToHex());   // #800000 lightened: 255 - 127 * 128/255 = 191.25, 255 - 255 * 128/255 = 127
    }

    [Fact]
    public void Self_reference_and_os_colours_stay_bounded()
    {
        SlideColor loop = Fill((0x0181, 0x100000F0));
        Assert.Equal(ColorSource.System, loop.Source);
        SlideColor os = Fill((0x0181, 0x10000005));
        Assert.Equal("#000000", os.ToHex());
        Assert.Equal("10000005", os.StoredValue);
    }
}

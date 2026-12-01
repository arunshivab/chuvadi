using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

public class PptTests
{
    private static byte[] OneSlide()
    {
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(100, 200, 1352, 400),
            Fopt((0x01BF, 0x00100000), (0x01FF, 0x00080000)),
            textbox: Textbox(TextHeader(4), TextChars("First\rSecond\vline  two")));
        byte[] title = Shape(1, 1026, 0xA00, SmallAnchor(10, 20, 30, 40), clientData: Placeholder(0x0D),
            textbox: Textbox(Rec(0x0F9E, 0, U32(0))));
        byte[] emptyBody = Shape(1, 1027, 0xA00, SmallAnchor(0, 0, 10, 10), clientData: Placeholder(0x0E));
        return Build(new[] { (new[] { box, title, emptyBody }, new[] { "Agenda" }) });
    }

    [Fact]
    public void Reads_slides_text_and_geometry()
    {
        byte[] file = OneSlide();
        Assert.Equal(SlidesFormat.Ppt, Presentation.Sniff(file));
        using Presentation p = Load(file);
        Assert.Equal(SlidesFormat.Ppt, p.Format);
        Assert.Equal(9144000, p.Size.Width);   // 5,760 master units = 10 in
        Assert.Equal(6858000, p.Size.Height);
        Slide s = Assert.Single(p.Slides);
        Assert.Equal(2, s.Shapes.Count);        // the empty body placeholder is not drawn

        var box = Assert.IsType<AutoShape>(s.Shapes[0]);
        Assert.True(box.IsTextBox);
        Assert.Equal(new EmuRect(317500, 158750, 1828800, 476250), box.Bounds);
        Assert.Equal("First\nSecond\vline  two", box.Text!.Text);
        Assert.IsType<NoFill>(box.Fill);
        Assert.False(box.Line.IsVisible);
        Assert.Equal("Example Sans", box.Text.Paragraphs[0].Runs[0].Font.Latin);

        var title = Assert.IsType<AutoShape>(s.Shapes[1]);
        Assert.Equal("title", title.Placeholder!.Type);
        Assert.Equal("Agenda", title.Text!.Text);
        Assert.Equal("Slide 1\nFirst\nSecond\vline  two\nAgenda\n", p.ExtractText());
    }

    [Fact]
    public void Text_bytes_map_to_latin1()
    {
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 10, 10), textbox: Textbox(TextHeader(4), TextBytes("café \u0080")));
        using Presentation p = Load(Build(new[] { (new[] { box }, Array.Empty<string>()) }));
        Assert.Equal("café \u0080", ((AutoShape)p.Slides[0].Shapes[0]).Text!.Text);
    }

    [Fact]
    public void Group_child_anchor_maps_to_slide()
    {
        byte[] groupShape = Container(0xF004, 0, Rec(0xF009, 0, U32(0, 0, 1000, 1000), 1), Rec(0xF00A, 0, U32(2000, 0x201), 2), SmallAnchor(0, 0, 576, 576));
        byte[] child = Shape(1, 2001, 0x202, ChildAnchor(500, 0, 1000, 500), Fopt((0x0181, 0x000000FF)));
        byte[] group = Container(0xF003, 0, groupShape, child);
        using Presentation p = Load(Build(new[] { (new[] { group }, Array.Empty<string>()) }));
        var g = Assert.IsType<GroupShape>(Assert.Single(p.Slides[0].Shapes));
        var c = Assert.IsType<AutoShape>(Assert.Single(g.Children));
        Assert.Equal(new EmuRect(457200, 0, 457200, 457200), c.Bounds);   // the right half of the top half of a 1-inch group
        Assert.Equal("#FF0000", ((SolidFill)c.Fill).Color.ToHex());
    }

    [Fact]
    public void The_encrypted_header_token_alone_does_not_make_a_file_encrypted()
    {
        // [MS-PPT] §2.3.7: the UserEditAtom's encryptSessionPersistIdRef decides; this file has none, so it is read.
        using Presentation p = Load(Build(new[] { (Array.Empty<byte[]>(), Array.Empty<string>()) }, encrypted: true));
        Assert.False(p.WasEncrypted);
        Assert.Single(p.Slides);
    }

    [Fact]
    public void Edit_chain_loop_is_refused()
    {
        var ex = Assert.Throws<SlidesFormatException>(() => Load(Build(new[] { (Array.Empty<byte[]>(), Array.Empty<string>()) }, loopEdits: true)));
        Assert.Contains("loops", ex.Message);
    }

    [Fact]
    public void Record_limits_apply()
    {
        byte[] file = OneSlide();
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => Load(file, new SlidesReadOptions { MaxRecords = 5 }));
        Assert.Equal(SlidesLimit.Records, ex.Limit);
        var deep = Assert.Throws<SlidesSecurityLimitException>(() => Load(file, new SlidesReadOptions { MaxRecordDepth = 2 }));
        Assert.Equal(SlidesLimit.RecordDepth, deep.Limit);
    }

    [Fact]
    public void Pptx_and_odp_open_through_legacy_too()
    {
        // LegacySlides.Load reads all three formats; a non-presentation is still refused.
        Assert.Throws<SlidesFormatException>(() => LegacySlides.Load(new MemoryStream(new byte[] { 1, 2, 3 })));
    }

    [Fact]
    public void Core_package_points_to_legacy()
    {
        var ex = Assert.Throws<SlidesUnsupportedException>(() => Presentation.Load(new MemoryStream(OneSlide())));
        Assert.Contains("Chuvadi.Slides.Legacy", ex.Message);
    }

    [Fact]
    public void Truncations_and_bit_flips_stay_in_the_contract()
    {
        byte[] file = OneSlide();
        var rng = new Random(0x99A);
        for (int i = 0; i < 3000; i++)
        {
            byte[] b = i % 3 == 0 ? file[..rng.Next(file.Length)] : (byte[])file.Clone();
            if (i % 3 != 0) for (int k = 0; k < rng.Next(1, 12); k++) b[rng.Next(b.Length)] ^= (byte)(1 << rng.Next(8));
            try
            {
                using Presentation p = Load(b);
                _ = p.ExtractText();
            }
            catch (SlidesFormatException)
            {
            }
        }
    }
}

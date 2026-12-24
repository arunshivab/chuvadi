using System.Text;
using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

public class PptPhase2Tests
{
    // CF exception: masks bold(0) | typeface(16) | size(17) | color(18); fontStyle, fontRef, fontSize, color.
    private static byte[] Cf(bool bold, ushort font, ushort size, byte r, byte g, byte b, byte index = 0xFE)
        => Concat(U32((1u << 0) | (1u << 16) | (1u << 17) | (1u << 18)), BitConverter.GetBytes((ushort)(bold ? 1 : 0)),
            BitConverter.GetBytes(font), BitConverter.GetBytes(size), new[] { r, g, b, index });

    // PF exception: hasBullet + bulletChar + align.
    private static byte[] PfBullet(char bullet, ushort align)
        => Concat(U32((1u << 0) | (1u << 7) | (1u << 11)), BitConverter.GetBytes((ushort)1), BitConverter.GetBytes((ushort)bullet), BitConverter.GetBytes(align));

    private static byte[] EmptyPf => U32(0);

    [Fact]
    public void Character_runs_and_paragraph_formatting()
    {
        string text = "Bold red plain";
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288), textbox: Textbox(TextHeader(4), TextChars(text),
            StyleRuns(text.Length, PfBullet('*', 1), (8, Cf(true, 1, 24, 255, 0, 0)), (7, Cf(false, 0, 12, 0, 0, 0)))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }));
        TextParagraph para = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0];
        Assert.Equal(TextAlignment.Center, para.Alignment);
        Assert.Equal(BulletKind.Character, para.Bullet.Kind);
        Assert.Equal("*", para.Bullet.Text);
        Assert.Equal(2, para.Runs.Count);
        Assert.Equal("Bold red", para.Runs[0].Text);
        Assert.True(para.Runs[0].Font.Bold);
        Assert.Equal(24, para.Runs[0].Font.Size);
        Assert.Equal("Example Serif", para.Runs[0].Font.Latin);
        Assert.Equal("#FF0000", ((SolidFill)para.Runs[0].Font.Fill).Color.ToHex());
        Assert.Equal(" plain", para.Runs[1].Text);
        Assert.False(para.Runs[1].Font.Bold);
        Assert.Equal(12, para.Runs[1].Font.Size);
    }

    [Fact]
    public void Master_text_style_scheme_and_shapes()
    {
        // The master's body style: 32 pt, scheme colour 3 (title text). The master draws a logo box.
        byte[] masterStyle = Rec(0x0FA3, 4, Concat(BitConverter.GetBytes((ushort)1), EmptyPf,
            U32((1u << 17) | (1u << 18)), BitConverter.GetBytes((ushort)32), new byte[] { 0, 0, 0, 3 }));
        byte[] logo = Shape(1, 2050, 0xA00, SmallAnchor(500, 0, 100, 576), Fopt((0x0181, 0x08000004)));
        var master = new MasterSpec
        {
            ColorScheme = Scheme(0xFFFFFF, 0x000000, 0x808080, 0x1F2A44, 0x336699, 0xCC6633, 0x0000EE, 0x551A8B),
            TextStyles = new[] { masterStyle },
            Shapes = new[] { logo },
            Background = Container(0xF004, 0, Rec(0xF00A, 1, U32(1030, 0x400), 2), Fopt((0x0181, 0x08000000))),
        };
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288), textbox: Textbox(TextHeader(4), TextChars("styled")));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }, master));
        Slide s = p.Slides[0];
        Assert.Equal(2, s.Shapes.Count);
        Assert.Equal(ShapeOrigin.Master, s.Shapes[0].Origin);
        Assert.Equal("#336699", ((SolidFill)((AutoShape)s.Shapes[0]).Fill).Color.ToHex());   // scheme index 4: fills
        Assert.Equal("fill", ((SolidFill)((AutoShape)s.Shapes[0]).Fill).Color.SchemeName);
        TextRun run = ((AutoShape)s.Shapes[1]).Text!.Paragraphs[0].Runs[0];
        Assert.Equal(32, run.Font.Size);
        Assert.Equal("#1F2A44", ((SolidFill)run.Font.Fill).Color.ToHex());
        Assert.Equal("#FFFFFF", ((SolidFill)s.Background!).Color.ToHex());

        using Presentation q = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box }, Flags = 0x6 } }, master));
        Assert.Single(q.Slides[0].Shapes);   // not following the master's objects
    }

    [Fact]
    public void A_slide_background_is_used_only_when_the_slide_does_not_follow_the_master_background()
    {
        var master = new MasterSpec
        {
            ColorScheme = Scheme(0xFFFFFF, 0x000000, 0x808080, 0x1F2A44, 0x336699, 0xCC6633, 0x0000EE, 0x551A8B),
            Background = Container(0xF004, 0, Rec(0xF00A, 1, U32(1030, 0x400), 2), Fopt((0x0181, 0x08000000))),
        };
        // The slide's own background: plain red (OfficeArtCOLORREF keeps red in the low byte).
        byte[] own = Container(0xF004, 0, Rec(0xF00A, 1, U32(1031, 0x400), 2), Fopt((0x0181, 0x000000FF)));

        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Background = own, Flags = 0x3 } }, master));
        Assert.Equal("#FF0000", ((SolidFill)p.Slides[0].Background!).Color.ToHex());

        using Presentation q = Load(BuildFull(new[] { new SlideSpec { Background = own, Flags = 0x7 } }, master));
        Assert.Equal("#FFFFFF", ((SolidFill)q.Slides[0].Background!).Color.ToHex());   // follows the master's background
    }

    [Fact]
    public void Notes_hidden_slide_and_fields()
    {
        byte[] notesBody = Shape(1, 3000, 0xA00, SmallAnchor(0, 0, 100, 100), clientData: Placeholder(0x0C),
            textbox: Textbox(TextHeader(2), TextChars("Speaker  notes")));
        byte[] number = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 100, 100), textbox: Textbox(TextHeader(4), TextChars("Page *"), Rec(0x0FD8, 0, U32(5))));
        byte[] info = Rec(0x03F9, 0, Concat(U32(0, 0), new byte[] { 0, 0 }, BitConverter.GetBytes((ushort)0x4), new byte[4]));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { number }, NotesShapes = new[] { notesBody }, Extra = new[] { info } } }));
        Slide s = p.Slides[0];
        Assert.True(s.Hidden);
        Assert.Equal("Speaker  notes", s.Notes!.Text);
        var runs = ((AutoShape)s.Shapes[0]).Text!.Paragraphs[0].Runs;
        Assert.Equal(TextRunKind.Field, runs[^1].Kind);
        Assert.Equal("slidenum", runs[^1].FieldType);
        Assert.Equal("*", runs[^1].Text);
    }

    [Fact]
    public void Hyperlinks_external_and_slide()
    {
        byte[] link1 = Container(0x0FD7, 0, Rec(0x0FD3, 0, U32(1)), Rec(0x0FBA, 1, Encoding.Unicode.GetBytes("https://example.invalid/")));
        byte[] link2 = Container(0x0FD7, 0, Rec(0x0FD3, 0, U32(2)), Rec(0x0FBA, 3, Encoding.Unicode.GetBytes("257,2,Second")));
        byte[] objs = Container(0x0409, 0, Rec(0x040A, 0, U32(2)), link1, link2);
        byte[] Info(uint id) => Container(0x0FF2, 0, Rec(0x0FF3, 0, Concat(U32(0, id), new byte[] { 4, 0, 0, 0, 8, 0, 0, 0 })));
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 100, 100), textbox: Textbox(TextHeader(4), TextChars("site next"),
            Info(1), Rec(0x0FDF, 0, U32(0, 4)), Info(2), Rec(0x0FDF, 0, U32(5, 9))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } }, new SlideSpec() }, docExtras: new[] { objs }));
        var runs = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs;
        Assert.Equal("site", runs[0].Text);
        Assert.Equal(HyperlinkKind.External, runs[0].Hyperlink!.Kind);
        Assert.Equal("https://example.invalid/", runs[0].Hyperlink!.Target);
        Assert.Null(runs[1].Hyperlink);
        Assert.Equal(HyperlinkKind.Slide, runs[2].Hyperlink!.Kind);
        Assert.Equal(1, runs[2].Hyperlink!.SlideIndex);
        Assert.Contains(p.ActiveContent.ExternalReferences, r => r.Target == "https://example.invalid/");
    }

    [Fact]
    public void Table_group_becomes_a_table()
    {
        byte[] groupShape = Container(0xF004, 0, Rec(0xF009, 0, U32(0, 0, 200, 100), 1), Rec(0xF00A, 0, U32(2000, 0x201), 2),
            Fopt((0x03A0, 1)), SmallAnchor(0, 0, 200, 100));
        byte[] Cell(int x, int y, string t) => Shape(1, (uint)(2001 + x + y), 0x202, ChildAnchor(x, y, x + 100, y + 50), textbox: Textbox(TextHeader(4), TextChars(t)));
        byte[] line = Shape(20, 2100, 0x302, ChildAnchor(0, 50, 200, 50));
        byte[] group = Container(0xF003, 0, groupShape, Cell(0, 0, "a"), Cell(100, 0, "b"), Cell(0, 50, "c"), Cell(100, 50, "d"), line);
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { group } } }));
        SlideTable t = Assert.IsType<TableShape>(p.Slides[0].Shapes[0]).Table;
        Assert.Equal(2, t.Rows.Count);
        Assert.Equal(2, t.ColumnWidths.Count);
        Assert.Equal("d", t.Rows[1].Cells[1].Text.Text);
        Assert.NotNull(t.Rows[0].Cells[0].Borders.Bottom);
        Assert.NotNull(t.Rows[1].Cells[0].Borders.Top);
        Assert.Null(t.Rows[0].Cells[0].Borders.Top);
    }

    [Fact]
    public void Summary_information_with_code_page()
    {
        byte[] title = Encoding.Latin1.GetBytes("Café  plan");
        byte[] author = Encoding.ASCII.GetBytes("Jane Example");
        using Presentation p = Load(BuildFull(new[] { new SlideSpec() }, summary: Summary(1252, title, author)));
        Assert.Equal("Café  plan", p.Properties.Title);
        Assert.Equal("Jane Example", p.Properties.Creator);
    }

    [Fact]
    public void Placeholder_inherits_master_anchor()
    {
        byte[] masterTitle = Shape(1, 2001, 0xA00, SmallAnchor(0, 0, 576, 100), Fopt((0x0087, 1)), clientData: Placeholder(0x01));
        byte[] title = Shape(1, 1025, 0xA20, SmallAnchor(0, 0, 576, 100), clientData: Placeholder(0x0D), textbox: Textbox(Rec(0x0F9E, 0, U32(0))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { title }, OutlineTexts = new[] { "Title" } } },
            new MasterSpec { Shapes = new[] { masterTitle } }));
        var t = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal(TextAnchor.Middle, t.Text!.Properties.Anchor);
        Assert.Equal("Title", t.Text.Text);
    }

    [Fact]
    public void Adjust_value_maps_to_preset()
    {
        byte[] rr = Shape(2, 1025, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt((0x0147, 5400)));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { rr } } }));
        var s = (AutoShape)p.Slides[0].Shapes[0];
        Assert.Equal("roundRect", s.Geometry.PresetName);
        Assert.Equal(25000, s.Geometry.AdjustValues["adj"]);
    }

    [Fact]
    public void Fuzzed_full_decks_stay_in_the_contract()
    {
        byte[] masterStyle = Rec(0x0FA3, 1, Concat(BitConverter.GetBytes((ushort)2), EmptyPf, U32(0), EmptyPf, U32(0)));
        string text = "Some text here";
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288), textbox: Textbox(TextHeader(4), TextChars(text),
            StyleRuns(text.Length, PfBullet('-', 2), (15, Cf(true, 1, 24, 255, 0, 0)))));
        byte[] file = BuildFull(new[] { new SlideSpec { Shapes = new[] { box }, NotesShapes = Array.Empty<byte[]>() } },
            new MasterSpec { TextStyles = new[] { masterStyle }, ColorScheme = Scheme(1, 2, 3) });
        var rng = new Random(0x51DE);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int cases = 0;
        // wall-clock: fuzz time budget
        while (sw.Elapsed.TotalSeconds < 15)
        {
            byte[] b = (byte[])file.Clone();
            for (int k = 0; k < rng.Next(1, 16); k++) b[rng.Next(b.Length)] = (byte)rng.Next(256);
            if (rng.Next(4) == 0) b = b[..rng.Next(b.Length)];
            cases++;
            try
            {
                using Presentation p = Load(b);
                _ = p.ExtractText(new TextExtractOptions { IncludeNotes = true, IncludeMasterAndLayoutShapes = true });
            }
            catch (SlidesFormatException)
            {
            }
        }
        Assert.True(cases > 100);
    }
}

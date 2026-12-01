using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

public class PptxBasicsTests
{
    [Fact]
    public void Reads_slide_count_size_and_properties()
    {
        using Presentation p = new DeckBuilder().Slide("").Slide("").Load();
        Assert.Equal(SlidesFormat.Pptx, p.Format);
        Assert.Equal(2, p.Slides.Count);
        Assert.Equal(12192000, p.Size.Width);
        Assert.Equal(6858000, p.Size.Height);
        Assert.Equal(1, p.Slides[0].Number);
        Assert.Equal(2, p.Slides[1].Number);
        // Data exactly as stored: the double space and trailing space stay.
        Assert.Equal("Quarterly  review ", p.Properties.Title);
        Assert.Equal("Example Author", p.Properties.Creator);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), p.Properties.Created);
    }

    [Fact]
    public void Text_is_kept_exactly_as_stored()
    {
        string text = "  Two  spaces, a tab\there, Tamil தமிழ், emoji 🙂  ";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, Para(System.Security.SecurityElement.Escape(text)))).Load();
        var shape = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal(text, shape.Text!.Paragraphs[0].Runs[0].Text);
        Assert.True(shape.IsTextBox);
    }

    [Fact]
    public void Whitespace_only_run_is_kept()
    {
        using Presentation p = new DeckBuilder().Slide(TextBox(2, "<a:p><a:r><a:t>   </a:t></a:r></a:p>")).Load();
        var shape = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal("   ", shape.Text!.Paragraphs[0].Runs[0].Text);
    }

    [Fact]
    public void Line_break_and_field_are_runs()
    {
        string paras = "<a:p><a:r><a:t>One</a:t></a:r><a:br/><a:r><a:t>Two</a:t></a:r>"
            + "<a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"slidenum\"><a:t>7</a:t></a:fld></a:p>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, paras)).Load();
        var runs = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs;
        Assert.Equal(TextRunKind.LineBreak, runs[1].Kind);
        Assert.Equal("\v", runs[1].Text);
        Assert.Equal(TextRunKind.Field, runs[3].Kind);
        Assert.Equal("slidenum", runs[3].FieldType);
        Assert.Equal("7", runs[3].Text);
        Assert.Equal("One\vTwo7", ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Text);
    }

    [Fact]
    public void Placeholder_inherits_position_and_master_text_style()
    {
        using Presentation p = new DeckBuilder().Slide(Placeholder(2, "title", Para("Hello"))).Load();
        var title = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal(new EmuRect(838200, 365125, 10515600, 1325563), title.Bounds);
        TextRun run = title.Text!.Paragraphs[0].Runs[0];
        Assert.Equal(44, run.Font.Size);
        Assert.Equal("Heading Sans", run.Font.Latin);
        Assert.Equal(TextAnchor.Middle, title.Text.Properties.Anchor);
        Assert.Equal("title", title.Placeholder!.Type);
        var fill = Assert.IsType<SolidFill>(run.Font.Fill);
        Assert.Equal("#000000", fill.Color.ToHex());
        Assert.Equal("tx1", fill.Color.SchemeName);
    }

    [Fact]
    public void Body_placeholder_by_index_gets_bullets_and_levels()
    {
        string paras = Para("First") + Para("Second", pPr: "<a:pPr lvl=\"1\"/>");
        using Presentation p = new DeckBuilder().Slide(Placeholder(3, "body", paras, idx: "1")).Load();
        var body = (AutoShape)p.Slides[0].Shapes[0];
        Assert.Equal(new EmuRect(838200, 1825625, 10515600, 4351338), body.Bounds);
        TextParagraph p0 = body.Text!.Paragraphs[0], p1 = body.Text.Paragraphs[1];
        Assert.Equal(BulletKind.Character, p0.Bullet.Kind);
        Assert.Equal("•", p0.Bullet.Text);
        Assert.Equal("Arial", p0.Bullet.Typeface);
        Assert.Equal(28, p0.Runs[0].Font.Size);
        Assert.Equal(1, p1.Level);
        Assert.Equal("–", p1.Bullet.Text);
        Assert.Equal(24, p1.Runs[0].Font.Size);
        Assert.Equal(685800, p1.MarginLeft);
        Assert.Equal("Body Sans", p1.Runs[0].Font.Latin);
    }

    [Fact]
    public void Empty_placeholder_is_not_drawn()
    {
        using Presentation p = new DeckBuilder().Slide(Placeholder(2, "title", "<a:p><a:endParaRPr lang=\"en-US\"/></a:p>")).Load();
        Assert.Empty(p.Slides[0].Shapes);
    }

    [Fact]
    public void Run_formatting_overrides_inherited()
    {
        string paras = Para("Bold red", rPr: " b=\"1\" i=\"1\" sz=\"1200\" u=\"sng\" strike=\"sngStrike\" baseline=\"30000\" cap=\"small\"")
            .Replace("/><a:t>", "><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill><a:latin typeface=\"Mono Sans\"/></a:rPr><a:t>");
        using Presentation p = new DeckBuilder().Slide(TextBox(2, paras)).Load();
        TextFont f = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs[0].Font;
        Assert.True(f.Bold);
        Assert.True(f.Italic);
        Assert.Equal(12, f.Size);
        Assert.Equal("sng", f.Underline);
        Assert.Equal(TextStrike.Single, f.Strike);
        Assert.Equal(30, f.Baseline);
        Assert.Equal(TextCaps.Small, f.Caps);
        Assert.Equal("Mono Sans", f.Latin);
        Assert.Equal("#FF0000", ((SolidFill)f.Fill).Color.ToHex());
    }

    [Fact]
    public void Autonumbering_counts_and_restarts()
    {
        string pPr = "<a:pPr><a:buAutoNum type=\"romanLcParenR\" startAt=\"3\"/></a:pPr>";
        string paras = Para("a", pPr: pPr) + Para("b", pPr: pPr) + "<a:p>" + pPr + "</a:p>" + Para("c", pPr: pPr)
            + Para("plain") + Para("d", pPr: pPr);
        using Presentation p = new DeckBuilder().Slide(TextBox(2, paras)).Load();
        var ps = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs;
        Assert.Equal("iii)", ps[0].Bullet.Text);
        Assert.Equal("iv)", ps[1].Bullet.Text);
        Assert.Equal("v)", ps[3].Bullet.Text);   // the empty paragraph is not counted
        Assert.Equal(BulletKind.None, ps[4].Bullet.Kind);
        Assert.Equal("iii)", ps[5].Bullet.Text);  // restarted by the plain paragraph
    }

    [Fact]
    public void Theme_colour_with_transforms_and_style_reference()
    {
        string style = "<p:style><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"1\"><a:schemeClr val=\"accent2\"/></a:fillRef>"
            + "<a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef><a:fontRef idx=\"minor\"><a:schemeClr val=\"lt1\"/></a:fontRef></p:style>";
        string sp = TextBox(2, Para("x"), style: style).Replace("txBox=\"1\"", "");
        using Presentation p = new DeckBuilder().Slide(sp).Load();
        var s = (AutoShape)p.Slides[0].Shapes[0];
        Assert.Equal("#CC6633", ((SolidFill)s.Fill).Color.ToHex());
        Assert.Equal(12700, s.Line.Width);
        Assert.Equal("#336699", ((SolidFill)s.Line.Fill).Color.ToHex());
        Assert.Equal("#FFFFFF", ((SolidFill)s.Text!.Paragraphs[0].Runs[0].Font.Fill).Color.ToHex());
        Assert.Equal("Body Sans", s.Text.Paragraphs[0].Runs[0].Font.Latin);
    }

    [Fact]
    public void LumMod_and_lumOff_follow_hsl()
    {
        string fill = "<a:solidFill><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\"/></a:schemeClr></a:solidFill>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, Para("x"), extraSpPr: fill)).Load();
        SlideColor c = ((SolidFill)((AutoShape)p.Slides[0].Shapes[0]).Fill).Color;
        // 336699: H 210, S 50%, L 40% → L 30% → #264D73.
        Assert.Equal("#264D73", c.ToHex());
        Assert.Equal("lumMod", c.Transforms[0].Name);
        Assert.Equal(75000, c.Transforms[0].Value);
    }

    [Fact]
    public void Background_comes_from_master_style_reference()
    {
        using Presentation p = new DeckBuilder().Slide("").Load();
        SlideColor bg = ((SolidFill)p.Slides[0].Background!).Color;
        Assert.Equal("#FFFFFF", bg.ToHex());
        Assert.Equal("bg1", bg.SchemeName);   // the style reference's colour, not the phClr stand-in
    }

    [Fact]
    public void Hidden_slide_is_kept_and_marked()
    {
        using Presentation p = new DeckBuilder().Slide("", slideAttrs: "show=\"0\"").Load();
        Assert.True(p.Slides[0].Hidden);
    }

    [Fact]
    public void Group_transform_maps_children_to_slide()
    {
        string group = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"10\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
            + "<p:grpSpPr><a:xfrm><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"2000\" cy=\"2000\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"1000\" cy=\"1000\"/></a:xfrm></p:grpSpPr>"
            + TextBox(11, Para("in"), x: 500, y: 0, cx: 500, cy: 1000) + "</p:grpSp>";
        using Presentation p = new DeckBuilder().Slide(group).Load();
        var g = Assert.IsType<GroupShape>(Assert.Single(p.Slides[0].Shapes));
        var child = Assert.IsType<AutoShape>(Assert.Single(g.Children));
        Assert.Equal(new EmuRect(2000, 2000, 1000, 2000), child.Bounds);
    }

    [Fact]
    public void Rotated_group_rotates_child_centre()
    {
        string group = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"10\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
            + "<p:grpSpPr><a:xfrm rot=\"5400000\"><a:off x=\"0\" y=\"0\"/><a:ext cx=\"2000\" cy=\"2000\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"2000\" cy=\"2000\"/></a:xfrm></p:grpSpPr>"
            + TextBox(11, Para("in"), x: 0, y: 0, cx: 1000, cy: 1000) + "</p:grpSp>";
        using Presentation p = new DeckBuilder().Slide(group).Load();
        var child = (AutoShape)((GroupShape)p.Slides[0].Shapes[0]).Children[0];
        // The child's centre (500, 500) turns 90° about (1000, 1000) to (1500, 500).
        Assert.Equal(new EmuRect(1000, 0, 1000, 1000), child.Bounds);
        Assert.Equal(90, child.Rotation, 6);
    }

    [Fact]
    public void Extract_text_in_shape_order()
    {
        using Presentation p = new DeckBuilder()
            .Slide(Placeholder(2, "title", Para("Agenda")) + TextBox(3, Para("Point one") + Para("Point two")))
            .Slide(TextBox(2, Para("Second slide")))
            .Load();
        Assert.Equal("Slide 1\nAgenda\nPoint one\nPoint two\n\nSlide 2\nSecond slide\n", p.ExtractText());
    }
}

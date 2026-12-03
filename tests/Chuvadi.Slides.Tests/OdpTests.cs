namespace Chuvadi.Slides.Tests;

public class OdpTests
{
    private const string Frame = "<draw:frame draw:name=\"Box\" svg:x=\"1cm\" svg:y=\"2cm\" svg:width=\"10cm\" svg:height=\"3cm\"><draw:text-box>{0}</draw:text-box></draw:frame>";

    [Fact]
    public void Reads_pages_size_meta_and_text()
    {
        using Presentation p = new OdpBuilder().Page(string.Format(Frame, "<text:p>Hello <text:s text:c=\"2\"/>world</text:p>")).Page("").Load();
        Assert.Equal(SlidesFormat.Odp, p.Format);
        Assert.Equal(2, p.Slides.Count);
        Assert.Equal(10080000, p.Size.Width);
        Assert.Equal(5670000, p.Size.Height);
        Assert.Equal("Plan  A", p.Properties.Title);
        Assert.Equal("Jane Example", p.Properties.Creator);
        var s = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal(new EmuRect(360000, 720000, 3600000, 1080000), s.Bounds);
        Assert.Equal("Hello   world", s.Text!.Text);
        Assert.Equal("Body Serif", s.Text.Paragraphs[0].Runs[0].Font.Latin);
        Assert.Equal(18, s.Text.Paragraphs[0].Runs[0].Font.Size);
        Assert.Equal("#FAFAFA", ((SolidFill)p.Slides[0].Background!).Color.ToHex());
    }

    [Fact]
    public void Odf_white_space_rules()
    {
        using Presentation p = new OdpBuilder().Page(string.Format(Frame, "<text:p>  a  \n b<text:tab/>c<text:line-break/>d</text:p>")).Load();
        var runs = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs;
        Assert.Equal("a b\tc\vd", string.Concat(runs.Select(r => r.Text)));
        Assert.Equal(TextRunKind.LineBreak, runs.Single(r => r.Text == "\v").Kind);
    }

    [Fact]
    public void Span_and_paragraph_styles()
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-weight=\"bold\" fo:color=\"#ff0000\" fo:font-size=\"150%\"/></style:style>"
                + "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:paragraph-properties fo:text-align=\"center\" fo:margin-top=\"6pt\"/></style:style>",
        };
        using Presentation p = b.Page(string.Format(Frame, "<text:p text:style-name=\"P1\">plain <text:span text:style-name=\"T1\">bold</text:span></text:p>")).Load();
        TextParagraph para = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0];
        Assert.Equal(TextAlignment.Center, para.Alignment);
        Assert.Equal(6, para.SpaceBefore.Points!.Value, 3);
        Assert.False(para.Runs[0].Font.Bold);
        Assert.True(para.Runs[1].Font.Bold);
        Assert.Equal("#FF0000", ((SolidFill)para.Runs[1].Font.Fill).Color.ToHex());
        Assert.Equal(27, para.Runs[1].Font.Size, 3);
    }

    [Fact]
    public void Lists_give_bullets_numbers_and_levels()
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = "<text:list-style style:name=\"L1\"><text:list-level-style-number text:level=\"1\" style:num-format=\"1\" style:num-suffix=\".\"/>"
                + "<text:list-level-style-bullet text:level=\"2\" text:bullet-char=\"–\"/></text:list-style>",
        };
        string list = "<text:list text:style-name=\"L1\"><text:list-item><text:p>one</text:p></text:list-item><text:list-item><text:p>two</text:p>"
            + "<text:list><text:list-item><text:p>sub</text:p></text:list-item></text:list></text:list-item><text:list-item><text:p>three</text:p></text:list-item></text:list>";
        using Presentation p = b.Page(string.Format(Frame, list)).Load();
        var ps = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs;
        Assert.Equal(new[] { "1.", "2.", "–", "3." }, ps.Select(x => x.Bullet.Text));
        Assert.Equal(new[] { 0, 0, 1, 0 }, ps.Select(x => x.Level));
    }

    [Fact]
    public void Custom_shape_enhanced_geometry_and_fill()
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"solid\" draw:fill-color=\"#336699\" draw:stroke=\"solid\" svg:stroke-color=\"#000000\" svg:stroke-width=\"0.1cm\"/></style:style>",
        };
        string shape = "<draw:custom-shape draw:style-name=\"gr1\" svg:x=\"0cm\" svg:y=\"0cm\" svg:width=\"2cm\" svg:height=\"1cm\">"
            + "<draw:enhanced-geometry svg:viewBox=\"0 0 21600 21600\" draw:type=\"diamond\" draw:enhanced-path=\"M 10800 0 L 21600 ?f0 10800 21600 0 10800 Z N\">"
            + "<draw:equation draw:name=\"f0\" draw:formula=\"?f1 / 2\"/><draw:equation draw:name=\"f1\" draw:formula=\"bottom\"/></draw:enhanced-geometry></draw:custom-shape>";
        using Presentation p = b.Page(shape).Load();
        var s = Assert.IsType<AutoShape>(p.Slides[0].Shapes[0]);
        Assert.Equal("diamond", s.Geometry.PresetName);
        var cmds = s.Geometry.Paths[0].Commands;
        Assert.Equal(PathCommandKind.MoveTo, cmds[0].Kind);
        Assert.Equal(360000, cmds[0].X1, 3);
        Assert.Equal(720000, cmds[1].X1, 3);
        Assert.Equal(180000, cmds[1].Y1, 3);   // ?f0 = bottom / 2 = 10800 → half the height
        Assert.Equal(PathCommandKind.Close, cmds[^1].Kind);
        Assert.Equal("#336699", ((SolidFill)s.Fill).Color.ToHex());
        Assert.Equal(36000, s.Line.Width);
    }

    [Fact]
    public void Equation_cycle_falls_back_to_box()
    {
        string shape = "<draw:custom-shape svg:x=\"0cm\" svg:y=\"0cm\" svg:width=\"2cm\" svg:height=\"1cm\">"
            + "<draw:enhanced-geometry svg:viewBox=\"0 0 100 100\" draw:enhanced-path=\"M ?a 0 L 100 100 Z\">"
            + "<draw:equation draw:name=\"a\" draw:formula=\"?b + 1\"/><draw:equation draw:name=\"b\" draw:formula=\"?a * 2\"/></draw:enhanced-geometry></draw:custom-shape>";
        using Presentation p = new OdpBuilder().Page(shape).Load();
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.GeometryFallback);
        Assert.Single(((AutoShape)p.Slides[0].Shapes[0]).Geometry.Paths);
    }

    [Fact]
    public void Rotated_frame_from_transform()
    {
        // rotate(π/2) counter-clockwise, then translate: the 2 × 1 cm box ends with its top-left at (1 cm, 3 cm).
        string f = "<draw:frame svg:width=\"2cm\" svg:height=\"1cm\" draw:transform=\"rotate (1.5707963267949) translate (1cm 3cm)\"><draw:text-box><text:p>x</text:p></draw:text-box></draw:frame>";
        using Presentation p = new OdpBuilder().Page(f).Load();
        SlideShape s = p.Slides[0].Shapes[0];
        Assert.Equal(270, s.Rotation, 3);
        Assert.Equal(720000, s.Bounds.Width);
        // Centre: rotate (1 cm, 0.5 cm) ccw by 90° → (0.5 cm, -1 cm), plus (1, 3) → (1.5 cm, 2 cm).
        Assert.Equal(540000 - 360000, s.Bounds.X);
        Assert.Equal(720000 - 180000, s.Bounds.Y);
    }

    [Fact]
    public void Table_with_spans_and_repeats()
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = "<style:style style:name=\"co1\" style:family=\"table-column\"><style:table-column-properties style:column-width=\"2cm\"/></style:style>"
                + "<style:style style:name=\"ce1\" style:family=\"table-cell\"><style:graphic-properties draw:fill=\"solid\" draw:fill-color=\"#eeeeee\"/><style:table-cell-properties fo:border=\"0.05pt solid #000000\"/></style:style>",
        };
        string table = "<draw:frame svg:x=\"0cm\" svg:y=\"0cm\" svg:width=\"6cm\" svg:height=\"2cm\"><table:table><table:table-column table:style-name=\"co1\" table:number-columns-repeated=\"3\"/>"
            + "<table:table-row><table:table-cell table:style-name=\"ce1\" table:number-columns-spanned=\"2\"><text:p>wide</text:p></table:table-cell><table:covered-table-cell/><table:table-cell><text:p>c</text:p></table:table-cell></table:table-row>"
            + "<table:table-row table:number-rows-repeated=\"2\"><table:table-cell table:number-columns-repeated=\"3\"><text:p>r</text:p></table:table-cell></table:table-row></table:table></draw:frame>";
        using Presentation p = b.Page(table).Load();
        SlideTable t = ((TableShape)p.Slides[0].Shapes[0]).Table;
        Assert.Equal(3, t.ColumnWidths.Count);
        Assert.Equal(720000, t.ColumnWidths[0]);
        Assert.Equal(3, t.Rows.Count);
        Assert.Equal(2, t.Rows[0].Cells[0].ColumnSpan);
        Assert.True(t.Rows[0].Cells[1].IsCovered);
        Assert.Equal("#EEEEEE", ((SolidFill)t.Rows[0].Cells[0].Fill).Color.ToHex());
        Assert.NotNull(t.Rows[0].Cells[0].Borders.Left);
        Assert.Equal("r", t.Rows[2].Cells[2].Text.Text);
    }

    [Fact]
    public void Repeat_bomb_is_refused()
    {
        string table = "<draw:frame svg:width=\"6cm\" svg:height=\"2cm\"><table:table><table:table-column table:number-columns-repeated=\"16384\"/>"
            + "<table:table-row table:number-rows-repeated=\"1048576\"><table:table-cell/></table:table-row></table:table></draw:frame>";
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => new OdpBuilder().Page(table).Load());
        Assert.Equal(SlidesLimit.TableCells, ex.Limit);
    }

    [Fact]
    public void Style_parent_cycle_is_cut_with_warning()
    {
        var b = new OdpBuilder
        {
            CommonStyles = "<style:style style:name=\"A\" style:family=\"graphic\" style:parent-style-name=\"B\"/><style:style style:name=\"B\" style:family=\"graphic\" style:parent-style-name=\"A\"/>",
        };
        using Presentation p = b.Page("<draw:frame draw:style-name=\"A\" svg:width=\"1cm\" svg:height=\"1cm\"><draw:text-box><text:p>x</text:p></draw:text-box></draw:frame>").Load();
        Assert.Contains(p.Warnings, w => w.Message.Contains("loops"));
    }

    [Fact]
    public void Picture_and_inline_picture()
    {
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==");
        string pics = "<draw:frame svg:width=\"1cm\" svg:height=\"1cm\"><draw:image xlink:href=\"Pictures/a.png\"/></draw:frame>"
            + $"<draw:frame svg:width=\"1cm\" svg:height=\"1cm\"><draw:image><office:binary-data>{Convert.ToBase64String(png)}</office:binary-data></draw:image></draw:frame>";
        using Presentation p = new OdpBuilder().Page(pics).File("Pictures/a.png", png).Load();
        Assert.Equal(png, ((PictureShape)p.Slides[0].Shapes[0]).Image!.ReadAllBytes());
        Assert.Equal(png, ((PictureShape)p.Slides[0].Shapes[1]).Image!.ReadAllBytes());
    }

    [Fact]
    public void Encrypted_odf_is_refused()
    {
        var b = new OdpBuilder { ManifestExtra = "<manifest:file-entry manifest:full-path=\"styles.xml\" manifest:media-type=\"text/xml\"><manifest:encryption-data/></manifest:file-entry>" };
        var ex = Assert.Throws<SlidesUnsupportedException>(() => b.Page("").Load());
        Assert.Contains("password", ex.Message);
    }

    [Fact]
    public void Master_footer_with_declaration_and_empty_placeholder_skipped()
    {
        var b = new OdpBuilder
        {
            MasterShapes = "<draw:frame presentation:class=\"title\" svg:width=\"1cm\" svg:height=\"1cm\"><draw:text-box/></draw:frame>"
                + "<draw:frame presentation:class=\"footer\" svg:x=\"0cm\" svg:y=\"14cm\" svg:width=\"10cm\" svg:height=\"1cm\"><draw:text-box><text:p><presentation:footer/></text:p></draw:text-box></draw:frame>",
            PresentationDecls = "<presentation:footer-decl presentation:name=\"ftr1\">Example Clinic</presentation:footer-decl>",
        };
        string page = "<draw:frame presentation:class=\"outline\" presentation:placeholder=\"true\" svg:width=\"1cm\" svg:height=\"1cm\"><draw:text-box/></draw:frame>";
        using Presentation p = b.Page(page, "presentation:use-footer-name=\"ftr1\"").Load();
        var s = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal(ShapeOrigin.Master, s.Origin);
        Assert.Equal("Example Clinic", s.Text!.Text);
    }

    [Fact]
    public void Svg_path_and_polygon()
    {
        string shapes = "<draw:path svg:width=\"1cm\" svg:height=\"1cm\" svg:viewBox=\"0 0 100 100\" svg:d=\"M0 0 L100 0 A50 50 0 0 1 100 100 z\"/>"
            + "<draw:polygon svg:width=\"1cm\" svg:height=\"1cm\" svg:viewBox=\"0 0 10 10\" draw:points=\"0,0 10,0 5,10\"/>";
        using Presentation p = new OdpBuilder().Page(shapes).Load();
        var path = ((AutoShape)p.Slides[0].Shapes[0]).Geometry.Paths[0].Commands;
        Assert.Equal(PathCommandKind.CubicTo, path[2].Kind);
        Assert.Equal(360000, path[^2].X3, 1);
        Assert.Equal(360000, path[^2].Y3, 1);
        var poly = ((AutoShape)p.Slides[0].Shapes[1]).Geometry.Paths[0].Commands;
        Assert.Equal(4, poly.Count);
        Assert.Equal(180000, poly[2].X1, 3);
    }
}

using Chuvadi.Slides;
using Chuvadi.Slides.Internal.Geometry;
using Xunit;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// 1.2.0 r3 (D-574, D-585). Each test fails on r2, except the controls. All data is fictional.
/// </summary>
public class R3SlidesTests
{
    // ---- upArrow: derived from the standard's downArrow (SOURCES.md) -------------------------------------------

    private static (AutoShape Up, AutoShape Down) Arrows(string av)
    {
        string Geom(string prst) => $"<a:prstGeom prst=\"{prst}\"><a:avLst>{av}</a:avLst></a:prstGeom>";
        using Presentation p = new DeckBuilder().Slide(
            DeckBuilder.TextBox(2, DeckBuilder.Para("Up"), cx: 2000000, cy: 3000000, geom: Geom("upArrow"))
            + DeckBuilder.TextBox(3, DeckBuilder.Para("Down"), cx: 2000000, cy: 3000000, geom: Geom("downArrow"))).Load();
        Assert.DoesNotContain(p.Warnings, w => w.Code == SlidesWarningCode.GeometryFallback);
        return ((AutoShape)p.Slides[0].Shapes[0], (AutoShape)p.Slides[0].Shapes[1]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<a:gd name=\"adj1\" fmla=\"val 30000\"/><a:gd name=\"adj2\" fmla=\"val 70000\"/>")]
    public void UpArrow_is_downArrow_turned_upside_down(string av)
    {
        (AutoShape up, AutoShape down) = Arrows(av);
        Assert.Equal("upArrow", up.Geometry.PresetName);
        double h = up.Bounds.Height;
        ShapePath u = Assert.Single(up.Geometry.Paths), d = Assert.Single(down.Geometry.Paths);
        Assert.Equal(d.Commands.Count, u.Commands.Count);
        // The same corners, mirrored top to bottom (r4: compared as a set, because the order now runs the other way).
        static (double, double)[] Points(ShapePath p, Func<double, double> y)
            => p.Commands.Where(c => c.Kind != PathCommandKind.Close).Select(c => (Math.Round(c.X1, 3), Math.Round(y(c.Y1), 3))).OrderBy(t => t).ToArray();
        Assert.Equal(Points(d, y => h - y), Points(u, y => y));
        // r4 (D-616, N-4): it winds the same way round as the standard's downArrow.
        Assert.Equal(Math.Sign(Area(d)), Math.Sign(Area(u)));
        // The text rectangle is mirrored too.
        Assert.Equal(down.Geometry.TextBounds.X, up.Geometry.TextBounds.X);
        Assert.Equal(down.Geometry.TextBounds.Width, up.Geometry.TextBounds.Width);
        Assert.Equal(down.Geometry.TextBounds.Height, up.Geometry.TextBounds.Height);
        Assert.Equal((long)h - (down.Geometry.TextBounds.Y + down.Geometry.TextBounds.Height), up.Geometry.TextBounds.Y);
    }

    /// <summary>Twice the signed area of a path's polygon (the shoelace sum): its sign is the winding direction.</summary>
    private static double Area(ShapePath p)
    {
        var pts = p.Commands.Where(c => c.Kind != PathCommandKind.Close).Select(c => (c.X1, c.Y1)).ToList();
        double sum = 0;
        for (int i = 0; i < pts.Count; i++)
        {
            var (x1, y1) = pts[i];
            var (x2, y2) = pts[(i + 1) % pts.Count];
            sum += x1 * y2 - x2 * y1;
        }
        return sum;
    }

    [Fact]
    public void UpArrow_is_in_the_table_and_the_generated_table_is_unchanged()
    {
        Assert.NotNull(PresetShapes.Get("upArrow"));
        Assert.Equal(186, PresetShapes.GeneratedCount);   // the standard's file, untouched
        Assert.Equal(187, PresetShapes.Count);            // plus the derived upArrow: every ST_ShapeType name
    }

    // ---- P-1: a fill whose picture or named style is missing is reported -----------------------------------------

    [Fact]
    public void Pptx_picture_fill_with_a_missing_relationship_is_reported()
    {
        string fill = "<a:blipFill><a:blip r:embed=\"rId977\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>";
        using Presentation p = new DeckBuilder().Slide(DeckBuilder.TextBox(2, DeckBuilder.Para("Fictional"), extraSpPr: fill)).Load();
        var pf = Assert.IsType<PictureFill>(((AutoShape)p.Slides[0].Shapes[0]).Fill);
        Assert.Null(pf.Image);
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart && w.Message.Contains("picture fill"));
    }

    private static Presentation OdpFill(string graphicProps, string officeStyles = "")
    {
        var b = new OdpBuilder
        {
            CommonStyles = officeStyles,
            AutomaticStyles = "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties " + graphicProps + "/></style:style>",
        };
        b.Page("<draw:custom-shape draw:style-name=\"gr1\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"2cm\">"
            + "<draw:enhanced-geometry draw:type=\"rectangle\"/></draw:custom-shape>");
        return b.Load();
    }

    [Fact]
    public void Odp_bitmap_fill_with_an_undefined_name_is_reported()
    {
        using Presentation p = OdpFill("draw:fill=\"bitmap\" draw:fill-image-name=\"Fictional_Missing\"");
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart && w.Message.Contains("picture fill"));
    }

    [Fact]
    public void Odp_bitmap_fill_whose_file_is_missing_is_reported()
    {
        using Presentation p = OdpFill("draw:fill=\"bitmap\" draw:fill-image-name=\"Pic1\"",
            "<draw:fill-image draw:name=\"Pic1\" xlink:href=\"Pictures/fictional-missing.png\" xlink:type=\"simple\"/>");
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart && w.Message.Contains("picture fill"));
    }

    [Fact]
    public void Odp_gradient_fill_with_an_undefined_name_is_reported()
    {
        using Presentation p = OdpFill("draw:fill=\"gradient\" draw:fill-gradient-name=\"Fictional_Missing\"");
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart && w.Message.Contains("gradient"));
    }

    [Fact]
    public void Odp_hatch_fill_with_an_undefined_name_is_reported()
    {
        using Presentation p = OdpFill("draw:fill=\"hatch\" draw:fill-hatch-name=\"Fictional_Missing\"");
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart && w.Message.Contains("hatch"));
    }

    [Fact]
    public void Odp_control_defined_gradient_is_not_reported()
    {
        using Presentation p = OdpFill("draw:fill=\"gradient\" draw:fill-gradient-name=\"G1\"",
            "<draw:gradient draw:name=\"G1\" draw:style=\"linear\" draw:start-color=\"#000000\" draw:end-color=\"#ffffff\" draw:angle=\"0\"/>");
        Assert.IsType<GradientFill>(((AutoShape)p.Slides[0].Shapes[0]).Fill);
        Assert.DoesNotContain(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart);
    }

    [Theory]
    [InlineData("<a:effectLst><a:outerShdw blurRad=\"40000\"><a:srgbClr val=\"000000\"/></a:outerShdw></a:effectLst>")]
    [InlineData("<a:effectDag/>")]
    public void Pptx_table_background_effect_list_or_dag_is_reported(string effect)
    {
        // r2 looked for an "effect" element, which the schema does not have, so these went unreported.
        using Presentation p = TableWithBackground("<a:solidFill><a:srgbClr val=\"729FCF\"/></a:solidFill>" + effect);
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.ShapeEffect && w.Message.Contains("table background"));
    }

    // ---- N-3: a table background this reader does not recognise is reported ---------------------------------------

    private static Presentation TableWithBackground(string tblBgContent)
    {
        const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        const string Id = "{11111111-AAAA-BBBB-CCCC-000000000585}";
        string styles = $"<a:tblStyleLst xmlns:a=\"{A}\" def=\"{Id}\"><a:tblStyle styleId=\"{Id}\" styleName=\"Fictional\">"
            + "<a:tblBg>" + tblBgContent + "</a:tblBg><a:wholeTbl><a:tcStyle><a:tcBdr/></a:tcStyle></a:wholeTbl></a:tblStyle></a:tblStyleLst>";
        string tbl = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"Table\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"2000\" cy=\"1000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">"
            + $"<a:tbl><a:tblPr><a:tableStyleId>{Id}</a:tableStyleId></a:tblPr><a:tblGrid><a:gridCol w=\"2000\"/></a:tblGrid>"
            + "<a:tr h=\"370840\"><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Fictional cell</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc></a:tr>"
            + "</a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        return new DeckBuilder { TableStylesXml = styles }.Slide(tbl).Load();
    }

    [Fact]
    public void Pptx_table_background_with_an_unknown_fill_is_reported()
    {
        using Presentation p = TableWithBackground("<a:fictionalFill/>");
        Assert.IsType<NoFill>(((TableShape)p.Slides[0].Shapes[0]).Table.Background);
        Assert.Contains(p.Warnings, w => w.Message.Contains("table background") && w.Message.Contains("fictionalFill"));
    }

    [Fact]
    public void Pptx_control_group_fill_background_is_no_fill_without_a_warning()
    {
        using Presentation p = TableWithBackground("<a:grpFill/>");
        Assert.IsType<NoFill>(((TableShape)p.Slides[0].Shapes[0]).Table.Background);
        Assert.DoesNotContain(p.Warnings, w => w.Message.Contains("table background"));
    }
}

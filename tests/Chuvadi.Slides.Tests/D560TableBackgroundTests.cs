using Chuvadi.Slides;
using Xunit;

namespace Chuvadi.Slides.Tests;

/// <summary>D-560 (1.2.0 r2): SlideTable.Background. Fails on 1.2.0, which has no such member.</summary>
public class D560TableBackgroundTests
{
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string StyleId = "{11111111-AAAA-BBBB-CCCC-000000000560}";

    private static Presentation PptxTable(string tblBg)
    {
        string styles = $"<a:tblStyleLst xmlns:a=\"{A}\" def=\"{StyleId}\"><a:tblStyle styleId=\"{StyleId}\" styleName=\"Fictional Style\">"
            + tblBg + "<a:wholeTbl><a:tcStyle><a:tcBdr/></a:tcStyle></a:wholeTbl></a:tblStyle></a:tblStyleLst>";
        string tbl = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"Table\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"2000\" cy=\"1000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">"
            + $"<a:tbl><a:tblPr><a:tableStyleId>{StyleId}</a:tableStyleId></a:tblPr><a:tblGrid><a:gridCol w=\"2000\"/></a:tblGrid>"
            + "<a:tr h=\"370840\"><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Fictional cell</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc></a:tr>"
            + "</a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        return new DeckBuilder { TableStylesXml = styles }.Slide(tbl).Load();
    }

    [Fact]
    public void Pptx_table_style_background_fill_is_the_table_background()
    {
        using Presentation p = PptxTable("<a:tblBg><a:solidFill><a:srgbClr val=\"729FCF\"/></a:solidFill></a:tblBg>");
        SlideTable t = Assert.IsType<TableShape>(Assert.Single(p.Slides[0].Shapes)).Table;
        Assert.Equal("#729FCF", Assert.IsType<SolidFill>(t.Background).Color.ToHex());
        Assert.IsType<NoFill>(t.Rows[0].Cells[0].Fill);   // the cell keeps its own (no) fill
    }

    [Fact]
    public void Pptx_table_background_effect_is_reported()
    {
        using Presentation p = PptxTable("<a:tblBg><a:solidFill><a:srgbClr val=\"729FCF\"/></a:solidFill><a:effectRef idx=\"1\"/></a:tblBg>");
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.ShapeEffect && w.Message.Contains("table background"));
    }

    [Fact]
    public void Pptx_control_no_table_background_is_no_fill()
    {
        using Presentation p = PptxTable("");
        Assert.IsType<NoFill>(Assert.IsType<TableShape>(Assert.Single(p.Slides[0].Shapes)).Table.Background);
    }

    private static Presentation OdpTable(string frameStyle)
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties " + frameStyle + "/></style:style>",
        };
        b.Page("<draw:frame draw:style-name=\"gr1\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"8cm\" svg:height=\"4cm\"><table:table>"
            + "<table:table-column/><table:table-row><table:table-cell><text:p>Fictional cell</text:p></table:table-cell></table:table-row></table:table></draw:frame>");
        return b.Load();
    }

    [Fact]
    public void Odp_table_frame_fill_is_the_table_background()
    {
        using Presentation p = OdpTable("draw:fill=\"solid\" draw:fill-color=\"#729fcf\"");
        SlideTable t = Assert.IsType<TableShape>(Assert.Single(p.Slides[0].Shapes)).Table;
        Assert.Equal("#729FCF", Assert.IsType<SolidFill>(t.Background).Color.ToHex());
        Assert.IsType<NoFill>(t.Rows[0].Cells[0].Fill);
        Assert.DoesNotContain(p.Warnings, w => w.Message.Contains("frame fill"));
    }

    [Fact]
    public void Odp_control_frame_without_fill_is_no_fill()
    {
        using Presentation p = OdpTable("draw:fill=\"none\"");
        Assert.IsType<NoFill>(Assert.IsType<TableShape>(Assert.Single(p.Slides[0].Shapes)).Table.Background);
    }
}

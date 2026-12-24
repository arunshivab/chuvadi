using Chuvadi.Slides;
using Xunit;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// 1.2.0 r4 (D-616): the Checker's notes on r3 and Audit B. Each test fails on r3, except the controls. All data is
/// fictional.
/// </summary>
public class R4SlidesTests
{
    private const string LoExt = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";

    private static string Custom(string name, string style = "gr1")
        => $"<draw:custom-shape draw:name=\"{name}\" draw:style-name=\"{style}\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"2cm\">"
            + "<draw:enhanced-geometry draw:type=\"rectangle\"/></draw:custom-shape>";

    private static Presentation OdpPage(string graphicProps, string shapes, string commonStyles = "", string styleAttrs = "")
    {
        var b = new OdpBuilder
        {
            CommonStyles = commonStyles,
            AutomaticStyles = $"<style:style style:name=\"gr1\" style:family=\"graphic\" {styleAttrs}><style:graphic-properties {graphicProps}/></style:style>",
        };
        b.Page(shapes);
        return b.Load();
    }

    // ---- N-1: one missing gradient used by many shapes gives one warning naming them -------------------------------

    [Fact]
    public void N1_one_missing_gradient_gives_one_warning_naming_the_shapes()
    {
        using Presentation p = OdpPage("draw:fill=\"gradient\" draw:fill-gradient-name=\"Fictional_Missing\"",
            Custom("First fictional") + Custom("Second fictional") + Custom("Third fictional"));
        SlidesWarning w = Assert.Single(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart);
        Assert.Contains("Fictional_Missing", w.Message);
        Assert.Contains("3 shapes", w.Message);
        foreach (string n in new[] { "First fictional", "Second fictional", "Third fictional" })
            Assert.Contains(n, w.Message);
    }

    [Fact]
    public void N1_two_different_missing_names_give_two_warnings()
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"gradient\" draw:fill-gradient-name=\"Missing_A\"/></style:style>"
                + "<style:style style:name=\"gr2\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"hatch\" draw:fill-hatch-name=\"Missing_B\"/></style:style>",
        };
        b.Page(Custom("One") + Custom("Two", "gr2"));
        using Presentation p = b.Load();
        Assert.Equal(2, p.Warnings.Count(w => w.Code == SlidesWarningCode.MissingPart));
    }

    // ---- N-2: a picture fill that names no picture at all ----------------------------------------------------------

    [Fact]
    public void N2_odp_bitmap_fill_naming_no_image_is_reported_as_such()
    {
        using Presentation p = OdpPage("draw:fill=\"bitmap\"", Custom("Fictional"));
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart && w.Message.Contains("names no fill image"));
    }

    [Theory]
    [InlineData("<a:blipFill><a:stretch><a:fillRect/></a:stretch></a:blipFill>")]
    [InlineData("<a:blipFill><a:blip/><a:stretch><a:fillRect/></a:stretch></a:blipFill>")]
    public void N2_pptx_picture_fill_naming_no_picture_is_reported(string fill)
    {
        using Presentation p = new DeckBuilder().Slide(DeckBuilder.TextBox(2, DeckBuilder.Para("Fictional"), extraSpPr: fill)).Load();
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart && w.Message.Contains("names no picture"));
    }

    // ---- N-3: an invalid inline image is reported once, as invalid -------------------------------------------------

    [Fact]
    public void N3_invalid_inline_fill_image_is_reported_once_and_not_as_missing()
    {
        using Presentation p = OdpPage("draw:fill=\"bitmap\" draw:fill-image-name=\"Pic1\"", Custom("Fictional"),
            "<draw:fill-image draw:name=\"Pic1\"><office:binary-data>!!not base64!!</office:binary-data></draw:fill-image>");
        Assert.Contains(p.Warnings, w => w.Message.Contains("not valid base64"));
        Assert.DoesNotContain(p.Warnings, w => w.Message.Contains("missing from the package"));
    }

    // ---- Audit B: a comment placed directly on a page -------------------------------------------------------------

    [Fact]
    public void AuditB_page_level_office_annotation_is_a_comment_and_not_an_unknown_element()
    {
        var b = new OdpBuilder();
        b.Page(Custom("Fictional") + "<office:annotation svg:x=\"1cm\" svg:y=\"1cm\"><dc:creator>Fictional Reviewer</dc:creator>"
            + "<dc:date>2026-01-02T03:04:05</dc:date><text:p>Fictional remark</text:p></office:annotation>");
        using Presentation p = b.Load();
        SlideComment c = Assert.Single(p.Slides[0].Comments);
        Assert.Equal("Fictional Reviewer", c.Author);
        Assert.DoesNotContain(p.Warnings, w => w.Message.Contains("does not know (annotation)"));
    }

    // ---- LibreOffice extension effects are reported, not dropped silently ------------------------------------------

    [Fact]
    public void LibreOffice_extension_graphic_properties_are_reported_by_name()
    {
        using Presentation p = OdpPage("loext:glow-radius=\"0.2cm\" loext:softedge-radius=\"0.1cm\"", Custom("Fictional"),
            styleAttrs: $"xmlns:loext=\"{LoExt}\"");
        Assert.Contains(p.Warnings, w => w.Message.Contains("loext:glow-radius"));
        Assert.Contains(p.Warnings, w => w.Message.Contains("loext:softedge-radius"));
    }

    [Fact]
    public void Control_no_extension_properties_no_extension_warning()
    {
        using Presentation p = OdpPage("draw:fill=\"none\"", Custom("Fictional"));
        Assert.DoesNotContain(p.Warnings, w => w.Message.Contains("loext:"));
    }
}

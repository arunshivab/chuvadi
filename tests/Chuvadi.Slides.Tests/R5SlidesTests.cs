using Chuvadi.Slides;
using Chuvadi.Slides.Internal;
using Xunit;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// 1.2.0 r5 (D-643): the Checker's wording notes on r4 (W-1, W-2), and the same singular/plural check across the other
/// count messages. Each test fails on r4. All data is fictional.
/// </summary>
public class R5SlidesTests
{
    private static string Custom(string name, string style = "gr1")
        => $"<draw:custom-shape draw:name=\"{name}\" draw:style-name=\"{style}\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"2cm\">"
            + "<draw:enhanced-geometry draw:type=\"rectangle\"/></draw:custom-shape>";

    private static Presentation OdpPage(string graphicProps, string shapes)
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = $"<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties {graphicProps}/></style:style>",
        };
        b.Page(shapes);
        return b.Load();
    }

    private static string FillWarning(Presentation p) => Assert.Single(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart).Message;

    // ---- W-1: one shape takes the singular verb, more take the plural --------------------------------------------

    [Theory]
    [InlineData("draw:fill=\"gradient\" draw:fill-gradient-name=\"Missing_A\"", "1 shape keeps no fill")]
    [InlineData("draw:fill=\"hatch\" draw:fill-hatch-name=\"Missing_B\"", "1 shape uses the default single hatch")]
    [InlineData("draw:fill=\"bitmap\"", "1 shape keeps the fill without an image")]
    [InlineData("draw:fill=\"bitmap\" draw:fill-image-name=\"Missing_C\"", "1 shape keeps the fill without an image")]
    public void W1_one_shape_reads_in_the_singular(string props, string expected)
    {
        using Presentation p = OdpPage(props, Custom("Fictional one"));
        Assert.Contains(expected, FillWarning(p));
    }

    [Theory]
    [InlineData("draw:fill=\"gradient\" draw:fill-gradient-name=\"Missing_A\"", "2 shapes keep no fill")]
    [InlineData("draw:fill=\"hatch\" draw:fill-hatch-name=\"Missing_B\"", "2 shapes use the default single hatch")]
    public void W1_control_two_shapes_read_in_the_plural(string props, string expected)
    {
        using Presentation p = OdpPage(props, Custom("Fictional one") + Custom("Fictional two"));
        Assert.Contains(expected, FillWarning(p));
    }

    // ---- W-2: a fill with an empty or absent name says it names none ----------------------------------------------

    [Theory]
    [InlineData("draw:fill=\"gradient\" draw:fill-gradient-name=\"\"", "names no gradient")]
    [InlineData("draw:fill=\"gradient\"", "names no gradient")]
    [InlineData("draw:fill=\"hatch\" draw:fill-hatch-name=\"\"", "names no hatch")]
    [InlineData("draw:fill=\"bitmap\" draw:fill-image-name=\"\"", "names no fill image")]
    public void W2_a_fill_without_a_name_says_it_names_none(string props, string expected)
    {
        using Presentation p = OdpPage(props, Custom("Fictional"));
        string m = FillWarning(p);
        Assert.Contains(expected, m);
        Assert.DoesNotContain("('')", m);
    }

    [Fact]
    public void W2_an_empty_and_an_absent_picture_name_give_one_warning()
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"bitmap\" draw:fill-image-name=\"\"/></style:style>"
                + "<style:style style:name=\"gr2\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"bitmap\"/></style:style>",
        };
        b.Page(Custom("Fictional one", "gr1") + Custom("Fictional two", "gr2"));
        using Presentation p = b.Load();
        Assert.Contains("names no fill image; 2 shapes keep the fill without an image: 'Fictional one', 'Fictional two'.", FillWarning(p));
    }

    // ---- The same check on the other count messages ----------------------------------------------------------------

    [Fact]
    public void Count_helper_reads_one_in_the_singular()
    {
        Assert.Equal("1 shape", Plural.Count(1, "shape", "shapes"));
        Assert.Equal("0 shapes", Plural.Count(0, "shape", "shapes"));
        Assert.Equal(1000.ToString("N0") + " shapes", Plural.Count(1000, "shape", "shapes"));
    }

    [Fact]
    public void Limit_of_one_shape_reads_in_the_singular()
    {
        var b = new DeckBuilder();
        b.Slide(DeckBuilder.TextBox(2, DeckBuilder.Para("One")) + DeckBuilder.TextBox(3, DeckBuilder.Para("Two")));
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => b.Load(new SlidesReadOptions { MaxShapesPerSlide = 1 }));
        Assert.Contains("more than 1 shape.", ex.Message);
    }

    [Fact]
    public void Limit_of_one_custom_property_reads_in_the_singular()
    {
        string custom = "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\" "
            + "xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">"
            + "<property fmtid=\"{D5CDD505-2E9C-101B-9397-08002B2CF9AE}\" pid=\"2\" name=\"A\"><vt:lpwstr>x</vt:lpwstr></property>"
            + "<property fmtid=\"{D5CDD505-2E9C-101B-9397-08002B2CF9AE}\" pid=\"3\" name=\"B\"><vt:lpwstr>y</vt:lpwstr></property></Properties>";
        var b = new DeckBuilder { CustomXml = custom };
        b.Slide(DeckBuilder.TextBox(2, DeckBuilder.Para("Fictional")));
        using Presentation p = b.Load(new SlidesReadOptions { MaxCustomProperties = 1 });
        Assert.Contains(p.Warnings, w => w.Message.StartsWith("More than 1 user-defined property;", StringComparison.Ordinal));
    }
}

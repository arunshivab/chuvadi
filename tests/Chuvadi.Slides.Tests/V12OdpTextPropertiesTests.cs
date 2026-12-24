using System.Linq;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// 1.2.0, N5 text properties for .odp, written before the reader change. Names pending Arun's Rule 5
/// approval. Spec: ODF 1.3 Part 3 §20.388 style:text-underline-color ("font-color" or a colour), §20.392
/// style:text-underline-width (auto, normal, bold, thin, medium, thick, integer, percent, length; the keyword widths are
/// implementation-defined), §20.396.1 style:vertical-align on paragraph properties (top, middle, bottom, auto, baseline).
/// </summary>
public class V12OdpTextPropertiesTests
{
    private static Presentation Deck(string textProps, string paraProps = "")
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = $"<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties style:text-underline-style=\"solid\" style:text-underline-type=\"single\" {textProps}/></style:style>"
                + $"<style:style style:name=\"P1\" style:family=\"paragraph\"><style:paragraph-properties {paraProps}/></style:style>",
        };
        b.Page("<draw:frame draw:name=\"F\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"6cm\" svg:height=\"2cm\"><draw:text-box>"
            + "<text:p text:style-name=\"P1\"><text:span text:style-name=\"T1\">under</text:span></text:p></draw:text-box></draw:frame>");
        return b.Load();
    }

    private static TextRun Run(Presentation p) => ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs[0];

    [Fact]
    public void Underline_colour_is_the_underline_fill()
    {
        using Presentation p = Deck("style:text-underline-color=\"#ff0000\"");
        Assert.Equal("#FF0000", ((SolidFill)Run(p).Font.UnderlineFill!).Color.ToHex());
    }

    [Fact]
    public void Underline_colour_font_color_follows_the_text()
    {
        using Presentation p = Deck("style:text-underline-color=\"font-color\"");
        Assert.Null(Run(p).Font.UnderlineFill);
    }

    [Fact]
    public void Underline_width_as_a_length_is_the_underline_line()
    {
        using Presentation p = Deck("style:text-underline-width=\"0.1cm\" style:text-underline-color=\"#00ff00\"");
        LineStyle line = Run(p).Font.UnderlineLine!;
        Assert.Equal(36000, line.Width);   // 0.1 cm in EMU
        Assert.Equal("#00FF00", ((SolidFill)line.Fill).Color.ToHex());
    }

    [Theory]
    [InlineData("auto")]
    [InlineData("normal")]
    public void Underline_width_auto_follows_the_font(string w)
    {
        using Presentation p = Deck($"style:text-underline-width=\"{w}\"");
        Assert.Null(Run(p).Font.UnderlineLine);
        Assert.DoesNotContain(p.Warnings, x => x.Feature == SlidesWarningFeatures.TextProperty);
    }

    [Theory]
    [InlineData("bold")]
    [InlineData("thick")]
    [InlineData("50%")]
    public void Underline_width_with_no_defined_size_is_reported(string w)
    {
        using Presentation p = Deck($"style:text-underline-width=\"{w}\"");
        Assert.Null(Run(p).Font.UnderlineLine);
        Assert.Contains(p.Warnings, x => x.Feature == SlidesWarningFeatures.TextProperty && x.Message.Contains(w));
    }

    [Fact]
    public void Paragraph_vertical_align_is_the_font_alignment_as_stored()
    {
        using Presentation p = Deck("", "style:vertical-align=\"middle\"");
        Assert.Equal("middle", ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].FontAlignment);
    }

    [Fact]
    public void Not_stated_is_null()
    {
        using Presentation p = Deck("");
        Assert.Null(Run(p).Font.UnderlineFill);
        Assert.Null(Run(p).Font.UnderlineLine);
        Assert.Null(((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].FontAlignment);
    }
}

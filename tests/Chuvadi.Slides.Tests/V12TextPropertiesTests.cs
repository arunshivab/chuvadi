using System.Linq;
using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// 1.2.0, N5 text properties for .pptx. Fictional data only.
/// Spec checks: ECMA-376 Part 1 CT_TextCharacterProperties children uLnTx/uLn, uFillTx/uFill (§21.1.2.3.12 to
/// §21.1.2.3.15), hlinkMouseOver (§21.1.2.3.6), rtl (§21.1.2.2.8: absent = inherit; a bare element is on); bodyPr
/// upright (default false), vertOverflow (overflow, ellipsis, clip), horzOverflow, spcFirstLastPara; pPr fontAlgn
/// (auto, t, ctr, base, b).
/// </summary>
public class V12TextPropertiesTests
{
    private static bool Warned(Presentation p, string feature) => p.Warnings.Any(w => w.Feature == feature);

    private static TextBody Body(Presentation p) => ((AutoShape)p.Slides[0].Shapes[0]).Text!;

    [Fact]
    public void Underline_line_and_fill_are_carried()
    {
        string para = "<a:p><a:r><a:rPr lang=\"en-US\" u=\"sng\"><a:uLn w=\"12700\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></a:uLn>"
            + "<a:uFill><a:solidFill><a:srgbClr val=\"00FF00\"/></a:solidFill></a:uFill></a:rPr><a:t>x</a:t></a:r></a:p>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, para)).Load();
        TextFont f = Body(p).Paragraphs[0].Runs[0].Font;
        Assert.Equal(12700, f.UnderlineLine!.Width);
        Assert.Equal("#FF0000", ((SolidFill)f.UnderlineLine.Fill).Color.ToHex());
        Assert.Equal("#00FF00", ((SolidFill)f.UnderlineFill!).Color.ToHex());
        Assert.False(Warned(p, "text-property"));
    }

    [Fact]
    public void Underline_that_follows_the_text_is_null()
    {
        string para = "<a:p><a:r><a:rPr lang=\"en-US\" u=\"sng\"><a:uLnTx/><a:uFillTx/></a:rPr><a:t>x</a:t></a:r></a:p>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, para)).Load();
        TextFont f = Body(p).Paragraphs[0].Runs[0].Font;
        Assert.Null(f.UnderlineLine);
        Assert.Null(f.UnderlineFill);
    }

    [Theory]
    [InlineData("<a:rtl/>", true)]
    [InlineData("<a:rtl val=\"1\"/>", true)]
    [InlineData("<a:rtl val=\"0\"/>", false)]
    [InlineData("", null)]
    public void Run_right_to_left_override_is_carried(string rtl, bool? expected)
    {
        string para = $"<a:p><a:r><a:rPr lang=\"ar-SA\">{rtl}</a:rPr><a:t>x</a:t></a:r></a:p>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, para)).Load();
        Assert.Equal(expected, Body(p).Paragraphs[0].Runs[0].Font.RightToLeft);
    }

    [Fact]
    public void Hover_hyperlink_is_carried_and_never_opened()
    {
        string para = "<a:p><a:r><a:rPr lang=\"en-US\"><a:hlinkMouseOver r:id=\"rIdH\"/></a:rPr><a:t>x</a:t></a:r></a:p>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, para), rels: new[] {
            ("rIdH", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", "https://example.invalid/hover", true) }).Load();
        TextRun run = Body(p).Paragraphs[0].Runs[0];
        Assert.Null(run.Hyperlink);
        Assert.Equal("https://example.invalid/hover", run.HoverHyperlink!.Target);
        Assert.Contains(p.ActiveContent.ExternalReferences, r => r.Target == "https://example.invalid/hover");
        Assert.False(Warned(p, "text-property"));
    }

    [Fact]
    public void Body_properties_are_carried_as_stored()
    {
        string shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"T\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"
            + "<p:txBody><a:bodyPr upright=\"1\" vertOverflow=\"ellipsis\" horzOverflow=\"clip\" spcFirstLastPara=\"1\"/><a:lstStyle/>"
            + "<a:p><a:pPr fontAlgn=\"base\"/><a:r><a:rPr lang=\"en-US\"/><a:t>x</a:t></a:r></a:p></p:txBody></p:sp>";
        using Presentation p = new DeckBuilder().Slide(shape).Load();
        TextBody body = Body(p);
        Assert.True(body.Properties.Upright);
        Assert.Equal("ellipsis", body.Properties.VerticalOverflow);
        Assert.Equal("clip", body.Properties.HorizontalOverflow);
        Assert.True(body.Properties.SpaceFirstLastParagraph);
        Assert.Equal("base", body.Paragraphs[0].FontAlignment);
        Assert.False(Warned(p, "text-property"));
    }

    [Fact]
    public void Not_stated_is_null()
    {
        using Presentation p = new DeckBuilder().Slide(TextBox(2, Para("x"))).Load();
        TextBody body = Body(p);
        Assert.Null(body.Properties.Upright);
        Assert.Null(body.Properties.VerticalOverflow);
        Assert.Null(body.Properties.HorizontalOverflow);
        Assert.Null(body.Properties.SpaceFirstLastParagraph);
        Assert.Null(body.Paragraphs[0].FontAlignment);
        TextRun run = body.Paragraphs[0].Runs[0];
        Assert.Null(run.HoverHyperlink);
        Assert.Null(run.Font.UnderlineLine);
        Assert.Null(run.Font.UnderlineFill);
        Assert.Null(run.Font.RightToLeft);
    }
}

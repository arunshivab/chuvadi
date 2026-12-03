using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

/// <summary>A .pptx text warp (a:prstTxWarp) is reported as stored and not applied (D-436, point 20).</summary>
public class TextWarpTests
{
    private static Presentation WithBodyPr(string bodyPr)
        => new DeckBuilder().Slide(TextBox(2, Para("Arched")).Replace("<a:bodyPr/>", bodyPr)).Load();

    [Fact]
    public void A_warp_is_reported_as_stored_with_a_warning_that_it_is_not_applied()
    {
        using Presentation p = WithBodyPr("<a:bodyPr><a:prstTxWarp prst=\"textArchUp\"><a:avLst><a:gd name=\"adj\" fmla=\"val 10800000\"/>"
            + "<a:gd name=\"adj2\" fmla=\"*/ w 1 2\"/></a:avLst></a:prstTxWarp></a:bodyPr>");
        TextBody text = ((AutoShape)p.Slides[0].Shapes[0]).Text!;
        Assert.Equal("Arched", text.Text);
        TextWarp warp = Assert.IsType<TextWarp>(text.Properties.Warp);
        Assert.Equal("textArchUp", warp.PresetName);
        Assert.Equal(10_800_000, warp.AdjustValues["adj"]);
        Assert.False(warp.AdjustValues.ContainsKey("adj2"));   // not a stored value: skipped, as for shapes
        SlidesWarning w = Assert.Single(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn);
        Assert.Contains("textArchUp", w.Message);
        Assert.Equal(0, w.SlideIndex);
    }

    [Fact]
    public void The_no_warp_preset_is_reported_without_a_warning()
    {
        using Presentation p = WithBodyPr("<a:bodyPr><a:prstTxWarp prst=\"textNoShape\"><a:avLst/></a:prstTxWarp></a:bodyPr>");
        TextWarp warp = Assert.IsType<TextWarp>(((AutoShape)p.Slides[0].Shapes[0]).Text!.Properties.Warp);
        Assert.Equal("textNoShape", warp.PresetName);
        Assert.Empty(warp.AdjustValues);
        Assert.DoesNotContain(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn);
    }

    [Fact]
    public void Text_without_a_warp_has_none()
    {
        using Presentation p = WithBodyPr("<a:bodyPr/>");
        Assert.Null(((AutoShape)p.Slides[0].Shapes[0]).Text!.Properties.Warp);
        Assert.DoesNotContain(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn);
    }
}

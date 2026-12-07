using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// Measures the claim on <see cref="SlidesReadOptions.MaxGroupDepth"/>: groups nested to the trusted maximum (64),
/// with text in the innermost group, are read and text-extracted on a thread with a 256 KB stack. A stack overflow
/// would end the test process, so a pass is the measurement.
/// </summary>
public class StackTests
{
    private static void OnSmallStack(Action body)
    {
        Exception? error = null;
        var t = new Thread(() => { try { body(); } catch (Exception ex) { error = ex; } }, 256 * 1024);
        t.Start();
        t.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException("Failed on the 256 KB thread: " + error);
    }

    private static int Depth(SlideShape s) => s is GroupShape g && g.Children.Count > 0 ? 1 + Depth(g.Children[0]) : 0;

    [Fact]
    public void Pptx_groups_at_trusted_depth_fit_a_256_KB_stack()
    {
        int depth = SlidesReadOptions.ForTrustedInput().MaxGroupDepth!.Value;
        string open = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"9\" name=\"g\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>";
        string tree = string.Concat(Enumerable.Repeat(open, depth)) + TextBox(2, Para("Deep")) + string.Concat(Enumerable.Repeat("</p:grpSp>", depth));
        byte[] file = new DeckBuilder().Slide(tree).Build();
        OnSmallStack(() =>
        {
            using Presentation p = Presentation.Load(new MemoryStream(file), SlidesReadOptions.ForTrustedInput());
            Assert.Equal(depth, Depth(p.Slides[0].Shapes[0]));
            Assert.Contains("Deep", p.ExtractText(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Odp_groups_at_trusted_depth_fit_a_256_KB_stack()
    {
        int depth = SlidesReadOptions.ForTrustedInput().MaxGroupDepth!.Value;
        string box = "<draw:frame svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"1cm\"><draw:text-box><text:p>Deep</text:p></draw:text-box></draw:frame>";
        string tree = string.Concat(Enumerable.Repeat("<draw:g>", depth)) + box + string.Concat(Enumerable.Repeat("</draw:g>", depth));
        byte[] file = new OdpBuilder().Page(tree).Build();
        OnSmallStack(() =>
        {
            using Presentation p = Presentation.Load(new MemoryStream(file), SlidesReadOptions.ForTrustedInput());
            Assert.Equal(depth, Depth(p.Slides[0].Shapes[0]));
            Assert.Contains("Deep", p.ExtractText(), StringComparison.Ordinal);
        });
    }
}

using Chuvadi.Pdf.Graphics;

namespace Chuvadi.Print.Pdf.Vector.Tests;

/// <summary>The pixel comparison itself: it must see a real difference, or every other test proves nothing.</summary>
public class HarnessTests
{
    [Fact]
    public void A_moved_page_is_seen_as_different()
    {
        byte[] pdf = TestPdf.OnePage(100, 100, "1 0 0 rg 20 30 50 40 re f\n");
        VectorPage page = Harness.Convert(pdf);
        var root = (VectorGroup)page.Elements[0];
        root.Transform = VectorMatrix.Multiply(root.Transform, VectorMatrix.Translation(3, 0));
        int diff = Harness.Difference(Harness.Render(pdf), Harness.Render(VectorPdf.Write(page)));
        Assert.True(diff > 200, diff.ToString());
    }

    [Fact]
    public void A_recoloured_page_is_seen_as_different()
    {
        byte[] pdf = TestPdf.OnePage(100, 100, "1 0 0 rg 20 30 50 40 re f\n");
        VectorPage page = Harness.Convert(pdf);
        Harness.All(page).OfType<VectorPath>().Single().Fill = new VectorSolidBrush(new VectorColor(230, 0, 0));
        Assert.True(Harness.Difference(Harness.Render(pdf), Harness.Render(VectorPdf.Write(page))) == 0);
        Harness.All(page).OfType<VectorPath>().Single().Fill = new VectorSolidBrush(new VectorColor(120, 0, 0));
        Assert.True(Harness.Difference(Harness.Render(pdf), Harness.Render(VectorPdf.Write(page))) > 1000);
    }

    [Fact]
    public void The_renderer_draws_something()
    {
        PixelBuffer b = Harness.Render(TestPdf.OnePage(100, 100, "1 0 0 rg 20 30 50 40 re f\n"));
        Assert.Equal((255, 0, 0), Harness.Pixel(b, 40, 50));
        Assert.Equal((255, 255, 255), Harness.Pixel(b, 5, 5));
    }
}

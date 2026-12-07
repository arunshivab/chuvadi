using System;
using System.Threading;
using Chuvadi.Print;
using Chuvadi.Print.Pdf.Raster;
using Xunit;

namespace Chuvadi.Print.Pdf.Raster.Tests;

/// <summary>0.2.2 (D-436, Audit B P-13): the per-page pixel budget, checked before anything is allocated.</summary>
public class PixelBudgetTests
{
    private static RasterPage Render(byte[] pdf, RasterRequest request, Action<PdfPageRasterizer>? configure = null)
    {
        var rasterizer = new PdfPageRasterizer();
        configure?.Invoke(rasterizer);
        using IRasterDocument doc = rasterizer.Open(pdf);
        return doc.Render(1, request, CancellationToken.None);
    }

    private static RasterRequest At(double dpi) => new RasterRequest { DpiX = dpi, DpiY = dpi, PixelFormat = RasterPixelFormat.Gray8 };

    [Fact]
    public void The_default_is_documented()
    {
        Assert.Equal(300_000_000, new PdfPageRasterizer().MaxPagePixels);
        Assert.Equal(300_000_000, PdfPageRasterizer.DefaultMaxPagePixels);
        Assert.Equal(536_870_911, PdfPageRasterizer.MaxPagePixelsLimit);
    }

    [Fact]
    public void A_huge_page_box_is_refused_before_rendering()
    {
        // 14,400 pt square (the largest box PDF allows without UserUnit) at 600 dpi is 120,000 x 120,000 pixels.
        byte[] pdf = new MiniPdf().Add(14400, 14400, 0, null, new MiniPdf.Box(10, 10, 50, 50)).ToArray();
        long before = GC.GetTotalAllocatedBytes(precise: true);
        NotSupportedException ex = Assert.Throws<NotSupportedException>(() => Render(pdf, At(600)));
        long allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
        Assert.Equal("Page 1 needs 14,400,000,000 pixels to render, more than PdfPageRasterizer.MaxPagePixels (300,000,000).", ex.Message);
        Assert.True(allocated < 50_000_000, "allocated " + allocated + " bytes before refusing");
    }

    [Fact]
    public void An_ordinary_page_renders_as_before()
    {
        byte[] pdf = new MiniPdf().Add(595, 842, 0, null, new MiniPdf.Box(10, 10, 50, 50)).ToArray();
        using RasterPage page = Render(pdf, At(300));
        Assert.Equal(2479, page.PixelWidth);
    }

    [Fact]
    public void The_budget_counts_super_sampling()
    {
        // 200 x 100 pt at 72 dpi is 20,000 pixels; with SuperSample 2 the renderer draws 80,000.
        byte[] pdf = new MiniPdf().Add(200, 100, 0, null, new MiniPdf.Box(10, 10, 50, 50)).ToArray();
        using (Render(pdf, At(72), r => r.MaxPagePixels = 20_000)) { }
        Assert.Throws<NotSupportedException>(() => Render(pdf, At(72), r => { r.MaxPagePixels = 79_999; r.SuperSample = 2; }));
        using (Render(pdf, At(72), r => { r.MaxPagePixels = 80_000; r.SuperSample = 2; })) { }
    }

    [Fact]
    public void The_budget_counts_the_page_handed_on()
    {
        // The render is capped at MaxRenderDpi, but the page handed to the target is at the requested resolution.
        byte[] pdf = new MiniPdf().Add(200, 100, 0, null, new MiniPdf.Box(10, 10, 50, 50)).ToArray();
        Assert.Throws<NotSupportedException>(() => Render(pdf, At(144), r => { r.MaxRenderDpi = 72; r.MaxPagePixels = 79_999; }));
        using (Render(pdf, At(144), r => { r.MaxRenderDpi = 72; r.MaxPagePixels = 80_000; })) { }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(536_870_912)]
    public void A_budget_out_of_range_is_refused_at_open(long value)
    {
        byte[] pdf = new MiniPdf().Add(200, 100).ToArray();
        Assert.Throws<InvalidOperationException>(() => new PdfPageRasterizer { MaxPagePixels = value }.Open(pdf));
    }

    [Fact]
    public void Through_a_print_job_the_refusal_is_a_failed_result()
    {
        byte[] pdf = new MiniPdf().Add(14400, 14400, 0, null, new MiniPdf.Box(10, 10, 50, 50)).ToArray();
        var target = new Chuvadi.Print.ImageFileTarget(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "chuvadi-budget-" + Guid.NewGuid().ToString("N")));
        PrintResult result = new PrintJob(pdf).WithRasterizer(new PdfPageRasterizer()).WithScale(ScaleMode.ActualSize).WithRenderDpi(600).PrintTo(target);
        Assert.Equal(PrintJobStatus.Failed, result.Status);
        Assert.Contains("MaxPagePixels", result.Error);
    }
}

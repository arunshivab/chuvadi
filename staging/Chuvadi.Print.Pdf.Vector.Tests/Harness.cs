using Chuvadi.Pdf.Documents;
using Chuvadi.Pdf.Graphics;
using Chuvadi.Pdf.Rendering;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Pdf.Vector.Tests;

/// <summary>Converts test PDFs and compares the result with the raster route, pixel by pixel.</summary>
public static class Harness
{
    public const double Dpi = 144;

    public static PdfVectorDocument Open(byte[] pdf, Action<PdfVectorPageSource>? configure = null)
    {
        var source = new PdfVectorPageSource();
        configure?.Invoke(source);
        return source.Open(pdf);
    }

    public static VectorPage Convert(byte[] pdf, int page = 1, Action<PdfVectorPageSource>? configure = null)
    {
        using PdfVectorDocument doc = Open(pdf, configure);
        return doc.GetPage(page, CancellationToken.None);
    }

    public static (VectorPage Page, PdfVectorPageReport Report) ConvertWithReport(byte[] pdf, int page = 1, Action<PdfVectorPageSource>? configure = null)
    {
        using PdfVectorDocument doc = Open(pdf, configure);
        VectorPage result = doc.GetPage(page, CancellationToken.None);
        return (result, doc.GetReport(page)!);
    }

    /// <summary>The reason the page is refused (the NotSupportedException message).</summary>
    public static string Refusal(byte[] pdf, int page = 1, Action<PdfVectorPageSource>? configure = null)
        => Assert.Throws<NotSupportedException>(() => Convert(pdf, page, configure)).Message;

    /// <summary>Renders page 1 of a PDF the way the raster route does (crop box, page rotation, no hinting).</summary>
    public static PixelBuffer Render(byte[] pdf, double dpi = Dpi, int page = 1)
    {
        using PdfDocument doc = PdfDocument.Open(new MemoryStream(pdf));
        var options = new RenderOptions
        {
            Dpi = dpi,
            Background = ColorF.White,
            Hinting = HintingMode.Off,
            AutohintUnhintedFonts = false,
            ApplyPageRotation = true,
            AnnotationMode = AnnotationMode.None,
        };
        return new PageRasterizer(doc.Objects, options).Rasterize(doc.Pages[page - 1]);
    }

    /// <summary>How many pixels differ by more than <paramref name="tolerance"/> in any channel; -1 when the sizes differ.</summary>
    public static int Difference(PixelBuffer a, PixelBuffer b, int tolerance = 48)
    {
        if (a.Width != b.Width || a.Height != b.Height) return -1;
        int count = 0;
        for (int y = 0; y < a.Height; y++)
        {
            for (int x = 0; x < a.Width; x++)
            {
                (byte b1, byte g1, byte r1, byte _) = a.GetPixelBgra(x, y);
                (byte b2, byte g2, byte r2, byte _) = b.GetPixelBgra(x, y);
                if (Math.Abs(b1 - b2) > tolerance || Math.Abs(g1 - g2) > tolerance || Math.Abs(r1 - r2) > tolerance) count++;
            }
        }
        return count;
    }

    /// <summary>
    /// Converts page 1, writes the vector page back to PDF, renders both, and asserts they match to within
    /// <paramref name="maxPixels"/> pixels (anti-aliased edges differ by a few). Returns the converted page.
    /// </summary>
    public static VectorPage AssertSameAsRaster(byte[] pdf, int maxPixels = 20, Action<PdfVectorPageSource>? configure = null, bool checkXps = true)
    {
        VectorPage page = Convert(pdf, 1, configure);
        if (checkXps) Assert.True(XpsWriter.CanWrite(page, out string? why), why);
        byte[] back = VectorPdf.Write(page);
        PixelBuffer expected = Render(pdf);
        PixelBuffer actual = Render(back);
        int diff = Difference(expected, actual);
        if (Environment.GetEnvironmentVariable("CHUVADI_VECTOR_DIFFLOG") is string log)
            File.AppendAllText(log, (new System.Diagnostics.StackTrace().GetFrame(1)?.GetMethod()?.Name ?? "?") + " " + diff + " / " + maxPixels + "\n");
        Assert.True(diff >= 0, "Sizes differ: " + expected.Width + "x" + expected.Height + " against " + actual.Width + "x" + actual.Height);
        Assert.True(diff <= maxPixels, diff + " pixels differ (at most " + maxPixels + " allowed).");
        return page;
    }

    /// <summary>The pixel at a point given in points from the top left of the rendered page.</summary>
    public static (byte R, byte G, byte B) Pixel(PixelBuffer buffer, double xPoints, double yPoints)
    {
        (byte b, byte g, byte r, byte _) = buffer.GetPixelBgra((int)(xPoints / 72 * Dpi), (int)(yPoints / 72 * Dpi));
        return (r, g, b);
    }

    public static IEnumerable<VectorElement> All(VectorPage page)
    {
        foreach (VectorElement e in page.Elements)
            foreach (VectorElement d in All(e)) yield return d;
    }

    public static IEnumerable<VectorElement> All(VectorElement e)
    {
        yield return e;
        if (e is VectorGroup g)
        {
            foreach (VectorElement c in g.Children)
                foreach (VectorElement d in All(c)) yield return d;
            if (g.SoftMask is VectorSoftMask m)
                foreach (VectorElement d in All(m.Content)) yield return d;
        }
    }
}

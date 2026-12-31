using System.Text;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Pdf.Vector.Tests;

/// <summary>
/// The sample for Arun's Windows check (WINDOWS-VERIFICATION, section D5): one PDF with every kind of content the
/// vector route handles, written as XPS (and back to PDF) into print-pdf-vector-preview, and printed through a real
/// Windows queue when CHUVADI_VECTOR_QUEUE names one.
/// </summary>
public class PreviewTests
{
    public static byte[] Sample()
    {
        var pdf = new TestPdf();
        int sans = pdf.TrueTypeFont(Sfnt.Sans, "ABCDEF+LiberationSans");
        int subset = pdf.TrueTypeFont(Sfnt.Without(Sfnt.Sans, "name", "post"), "GHIJKL+LiberationSans", metrics: Sfnt.Sans);
        int helvetica = pdf.StandardFont("Helvetica");
        int image = pdf.Stream("/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8",
                               new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0 }, deflate: true);
        int group = pdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 595 842] /Group << /S /Transparency /I true >> /Resources << >>",
                               "1 0 0 rg 330 250 120 80 re f 0 0 1 rg 390 290 120 80 re f\n");
        string page1 =
            "BT /F1 20 Tf 50 780 Td (Embedded TrueType: a glyph run, selectable) Tj ET\n" +
            "BT /F2 20 Tf 50 750 Td (Subset without name and post: outlines) Tj ET\n" +
            "BT /F3 20 Tf 50 720 Td (Helvetica, not embedded: the stand-in) Tj ET\n" +
            "BT /F1 14 Tf 150 Tz 50 690 Td (Horizontal scaling 150 %) Tj ET\n" +
            "q 0.9659 0.2588 -0.2588 0.9659 60 560 cm BT /F1 16 Tf 0 0 Td (Rotated 15 degrees) Tj ET Q\n" +
            "0 0 0 RG 0 w 50 520 m 545 520 l S\n" +
            "0 0 0 RG 3 w [12 6] 0 d 50 500 m 545 500 l S [] 0 d\n" +
            "0 0.5 0 RG 6 w 1 J 1 j 50 400 m 120 480 l 190 400 l S\n" +
            "0.1 0.2 0.7 0.1 k 220 400 100 80 re f\n" +
            "q 50 250 250 120 re W n /Sh1 sh Q\n" +
            "q /A gs /Fm1 Do Q\n" +
            "q 160 0 0 120 50 80 cm /Im1 Do Q\n" +
            "q 330 80 m 545 80 l 437 230 l h W n /Sh2 sh Q\n";
        string resources = "/Font << /F1 " + sans + " 0 R /F2 " + subset + " 0 R /F3 " + helvetica + " 0 R >> " +
                           "/XObject << /Im1 " + image + " 0 R /Fm1 " + group + " 0 R >> /ExtGState << /A << /ca 0.6 >> >> " +
                           "/Shading << /Sh1 << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [50 0 300 0] /Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> /Extend [true true] >> " +
                           "/Sh2 << /ShadingType 3 /ColorSpace /DeviceRGB /Coords [437 140 0 437 140 80] /Function << /FunctionType 2 /Domain [0 1] /C0 [1 1 0] /C1 [0 0.5 0] /N 1 >> /Extend [true true] >> >>";
        pdf.Page(595, 842, page1, resources);
        pdf.Page(595, 842, "BT /F1 28 Tf 50 500 Td (Page 2: /Rotate 90, prints landscape) Tj ET 0 0 0 RG 2 w 20 20 555 802 re S\n",
                 "/Font << /F1 " + sans + " 0 R >>", "/Rotate 90");
        return pdf.ToArray();
    }

    [Fact]
    public void The_preview_is_written_as_xps_and_pdf()
    {
        byte[] sample = Sample();
        using PdfVectorDocument doc = Harness.Open(sample);
        var pages = new List<VectorPage> { doc.GetPage(1, CancellationToken.None), doc.GetPage(2, CancellationToken.None) };
        Assert.True(XpsWriter.CanWrite(pages, out string? why), why);
        string dir = System.IO.Path.Combine(AppContext.BaseDirectory, "print-pdf-vector-preview");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(System.IO.Path.Combine(dir, "sample.pdf"), sample);
        XpsWriter.Write(pages, System.IO.Path.Combine(dir, "sample-vector.xps"));
        File.WriteAllBytes(System.IO.Path.Combine(dir, "sample-vector-page1.pdf"), VectorPdf.Write(pages[0]));
        var report = new StringBuilder();
        foreach (int n in new[] { 1, 2 })
        {
            PdfVectorPageReport r = doc.GetReport(n)!;
            report.Append("page ").Append(n).Append(": ").AppendLine(r.Approximations.Count == 0 ? "exact" : string.Join("; ", r.Approximations));
        }
        File.WriteAllText(System.IO.Path.Combine(dir, "report.txt"), report.ToString());
        Assert.Equal(842, pages[1].Width, 6);
        Assert.Contains(Harness.All(pages[0]).OfType<VectorGlyphRun>(), r => r.Font.Name == "ABCDEF+LiberationSans");
        Harness.AssertSameAsRaster(Sample(), maxPixels: 200);
    }

    /// <summary>
    /// 1.0.0 N1 (Pdf.Vector 0.2.0): a page with a blue square and a green square comment, printed through the queue in
    /// CHUVADI_VECTOR_QUEUE with the job's annotations turned off. The vector route takes it (the source honours the
    /// switch) and the printout shows the blue square only. Runs only on Windows with the variable set.
    /// </summary>
    [Fact]
    public void A_job_without_comments_prints_without_them_through_the_queue_in_CHUVADI_VECTOR_QUEUE()
    {
        string? queue = Environment.GetEnvironmentVariable("CHUVADI_VECTOR_QUEUE");
        if (string.IsNullOrEmpty(queue) || !OperatingSystem.IsWindows()) return;
        var pdf = new TestPdf();
        int ap = pdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 200 200] /Resources << >>", "0 0.6 0 rg 0 0 200 200 re f\n");
        int annot = pdf.Add("<< /Type /Annot /Subtype /Square /F 4 /Rect [320 500 520 700] /AP << /N " + ap + " 0 R >> >>");
        pdf.Page(595, 842, "0 0 1 rg 80 500 200 200 re f\n", "", "/Annots [" + annot + " 0 R]");
        var job = new PrintJob(pdf.ToArray()).WithTitle("Chuvadi 1.0.0 N1: no comments").WithAnnotations(false);
        using var router = new PrintRouter(new WindowsQueueRoute(new WindowsXpsPrinterTarget(queue, new PdfVectorPageSource())));
        PrintRouteResult result = router.Print(job);
        Assert.Equal(PrintRouteKind.WindowsQueue, result.Route);
        Assert.Null(result.Result.Error);
        Assert.Equal(1, result.Result.PagesPrinted);
    }

    /// <summary>
    /// Prints the sample through a real Windows queue with the vector route first and raster as the fallback. Runs only
    /// on Windows with CHUVADI_VECTOR_QUEUE set to a queue name; otherwise it does nothing.
    /// </summary>
    [Fact]
    public void The_sample_prints_through_the_queue_named_in_CHUVADI_VECTOR_QUEUE()
    {
        string? queue = Environment.GetEnvironmentVariable("CHUVADI_VECTOR_QUEUE");
        if (string.IsNullOrEmpty(queue) || !OperatingSystem.IsWindows()) return;
        var job = new PrintJob(Sample());
        using var router = new PrintRouter(new WindowsQueueRoute(new WindowsXpsPrinterTarget(queue, new PdfVectorPageSource())));
        PrintRouteResult result = router.Print(job);
        Assert.Equal(PrintRouteKind.WindowsQueue, result.Route);
        Assert.Null(result.Result.Error);
        Assert.Equal(2, result.Result.PagesPrinted);
    }
}

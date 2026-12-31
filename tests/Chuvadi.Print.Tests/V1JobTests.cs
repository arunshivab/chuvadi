using System.Net;
using System.Net.Sockets;
using Chuvadi.Print.Ipp;
using Chuvadi.Print.ManualTests;
using Chuvadi.Print.Remote;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Tests;

#pragma warning disable CA1416 // the Windows targets are only checked for what they refuse before touching Windows
/// <summary>
/// 1.0.0, G1 (a job that is not a PDF) and N1 (the annotation and form-field switches reach every route and target).
/// </summary>
public class V1JobTests
{
    private static readonly PageDimensions A4 = PageDimensions.FromPaper(PaperSize.A4);

    private static byte[] ThreePages() => FakeDocument.Uniform(3, A4);

    /// <summary>A rasteriser for a made-up format: the fake document format, declared as text/x-fake.</summary>
    private sealed class FakeFormatRasterizer : IPageRasterizer
    {
        private readonly FakeRasterizer _inner = new();
        public IRasterDocument Open(ReadOnlyMemory<byte> document) => _inner.Open(document);
        public bool CanOpen(string mediaType) => MediaTypes.Same(mediaType, "text/x-fake");
    }

    /// <summary>A vector source that keeps the defaults of every new interface member.</summary>
    private sealed class PlainSource : IVectorPageSource
    {
        public IVectorDocument Open(ReadOnlyMemory<byte> document) => new VectorPageList(new[] { new VectorPage(100, 100) });
    }

    private sealed class RecordingDocumentTarget2 : IDocumentTarget
    {
        public string Name => "record";
        public DocumentSubmission? Last { get; private set; }
        public void Submit(DocumentSubmission submission, CancellationToken cancellationToken) => Last = submission;
    }

    // ------------------------------------------------------------------ G1: media types

    [Theory]
    [InlineData("application/pdf", true)]
    [InlineData("text/plain; charset=utf-8", true)]
    [InlineData("application/vnd.openxmlformats-officedocument.wordprocessingml.document", true)]
    [InlineData("", false)]
    [InlineData("pdf", false)]
    [InlineData("text/", false)]
    [InlineData("/html", false)]
    [InlineData("text/html/x", false)]
    [InlineData("text /html", false)]
    public void Media_types_must_be_type_and_subtype(string value, bool valid) => Assert.Equal(valid, MediaTypes.IsValid(value));

    [Fact]
    public void Media_types_compare_without_case_or_parameters()
    {
        Assert.True(MediaTypes.Same("Text/HTML; charset=utf-8", "text/html"));
        Assert.True(MediaTypes.IsPdf("APPLICATION/PDF"));
        Assert.False(MediaTypes.Same("text/html", "text/plain"));
        Assert.Equal("Text/HTML", MediaTypes.Essence(" Text/HTML ; charset=utf-8"));
    }

    [Fact]
    public void A_job_made_from_pdf_bytes_is_a_pdf_and_from_document_keeps_its_media_type_as_given()
    {
        byte[] bytes = ThreePages();
        var pdf = new PrintJob(bytes);
        Assert.Equal("application/pdf", pdf.MediaType);
        Assert.True(pdf.IsPdf);
        Assert.Same(bytes, pdf.DocumentBytes);

        PrintJob html = PrintJob.FromDocument(bytes, "Text/HTML; charset=UTF-8");
        Assert.Equal("Text/HTML; charset=UTF-8", html.MediaType);
        Assert.False(html.IsPdf);
        Assert.Same(bytes, html.DocumentBytes);
        Assert.Same(bytes, html.PdfBytes);
        Assert.Throws<ArgumentException>(() => PrintJob.FromDocument(bytes, "html"));
        Assert.Throws<ArgumentNullException>(() => PrintJob.FromDocument(bytes, null!));
        Assert.Throws<ArgumentNullException>(() => PrintJob.FromDocument((byte[])null!, "text/html"));

        using var stream = new MemoryStream(bytes);
        Assert.Equal(bytes, PrintJob.FromDocument(stream, "text/plain").DocumentBytes);
        string path = Path.Combine(Path.GetTempPath(), "chuvadi-v1-" + Guid.NewGuid().ToString("N") + ".fake");
        try
        {
            File.WriteAllBytes(path, bytes);
            PrintJob fromFile = PrintJob.FromDocument(path, "text/x-fake");
            Assert.Equal(Path.GetFileName(path), fromFile.DocumentTitle);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_rasteriser_must_say_it_opens_the_media_type()
    {
        var target = new RecordingTarget();
        PrintResult refused = PrintJob.FromDocument(ThreePages(), "text/x-fake").WithRasterizer(new FakeRasterizer()).PrintTo(target);
        Assert.Equal(PrintJobStatus.Failed, refused.Status);
        Assert.Equal("The rasteriser cannot open text/x-fake documents.", refused.Error);
        Assert.Empty(target.Pages);
        Assert.Throws<NotSupportedException>(() => PrintJob.FromDocument(ThreePages(), "text/x-fake").WithRasterizer(new FakeRasterizer()).Plan());

        PrintResult printed = PrintJob.FromDocument(ThreePages(), "TEXT/X-FAKE").WithRasterizer(new FakeFormatRasterizer()).PrintTo(target);
        Assert.True(printed.Status == PrintJobStatus.Printed, printed.Error);
        Assert.Equal(3, printed.PagesPrinted);
        // The default is PDF only.
        Assert.True(((IPageRasterizer)new FakeRasterizer()).CanOpen("application/pdf"));
        Assert.False(((IPageRasterizer)new FakeRasterizer()).CanOpen("text/html"));
    }

    [Fact]
    public void Submit_hands_the_media_type_and_counts_only_with_a_rasteriser_that_opens_it()
    {
        var target = new RecordingDocumentTarget2();
        PrintJob.FromDocument(ThreePages(), "text/x-fake").WithRasterizer(new FakeRasterizer()).SubmitTo(target);
        Assert.Equal("text/x-fake", target.Last!.ContentType);
        Assert.Null(target.Last.PageCount);

        PrintJob.FromDocument(ThreePages(), "text/x-fake").WithRasterizer(new FakeFormatRasterizer()).SubmitTo(target);
        Assert.Equal(3, target.Last!.PageCount);
        new PrintJob(ThreePages()).SubmitTo(target);
        Assert.Equal("application/pdf", target.Last!.ContentType);
    }

    private sealed class CountingInspector : IPdfFontInspector
    {
        public int Calls { get; private set; }
        public FontEmbedding Inspect(ReadOnlyMemory<byte> pdf)
        {
            Calls++;
            return FontEmbedding.AllEmbedded;
        }
    }

    [Fact]
    public void Routes_pass_on_a_job_they_cannot_open()
    {
        using var printer = new FakeIppPrinter(a => a.Set("document-format-supported", IppValue.MimeMediaType("application/pdf"),
                                                           IppValue.MimeMediaType("image/pwg-raster")));
        var inspector = new CountingInspector();
        using var pdfRoute = new IppPdfRoute(new IppDocumentTarget(printer.Uri), ownsTarget: true);
        using var rasterRoute = new RasterRoute(new RecordingTarget());
        using var router = new PrintRouter(pdfRoute, rasterRoute) { FontInspector = inspector };

        PrintRouteDecision noRaster = router.Choose(PrintJob.FromDocument(ThreePages(), "text/x-fake").WithRasterizer(new FakeRasterizer()));
        Assert.Null(noRaster.Route);
        Assert.Contains("the document is not a PDF (text/x-fake)", noRaster.AuditText);
        Assert.Contains("the rasteriser cannot open text/x-fake documents", noRaster.AuditText);
        Assert.Equal(0, inspector.Calls); // the font inspector reads PDFs only

        PrintRouteDecision raster = router.Choose(PrintJob.FromDocument(ThreePages(), "text/x-fake").WithRasterizer(new FakeFormatRasterizer()));
        Assert.Equal(PrintRouteKind.Raster, raster.Route!.Kind);

        // A PDF job chooses exactly as before.
        PrintRouteDecision pdf = router.Choose(new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()));
        Assert.Equal(PrintRouteKind.PdfAsIs, pdf.Route!.Kind);
        Assert.Equal(1, inspector.Calls);
    }

    [Fact]
    public void The_ipp_raster_route_needs_a_rasteriser_that_opens_the_document()
    {
        using var printer = new FakeIppPrinter();
        using var route = new IppRasterRoute(new IppPrinterTarget(printer.Uri), ownsTarget: true);
        using var router = new PrintRouter(route);
        PrintRouteDecision d = router.Choose(PrintJob.FromDocument(ThreePages(), "text/x-fake").WithRasterizer(new FakeRasterizer()));
        Assert.Null(d.Route);
        Assert.Contains("the rasteriser cannot open text/x-fake documents", d.AuditText);
        PrintRouteResult printed = router.Print(PrintJob.FromDocument(ThreePages(), "text/x-fake").WithRasterizer(new FakeFormatRasterizer()));
        Assert.True(printed.Result.Status == PrintJobStatus.Printed, printed.Result.Error);
    }

    // ------------------------------------------------------------------ G1 + N1: the spool envelope

    [Fact]
    public void Envelope_version_5_carries_the_media_type_and_the_switches_and_only_when_needed()
    {
        Assert.Equal(5, SpoolEnvelope.CurrentVersion);
        Assert.Equal(2, new PrintJob(ThreePages()).ToSpoolArray()[4]); // a plain PDF job, as before

        byte[] html = PrintJob.FromDocument(ThreePages(), "text/html; charset=utf-8").ToSpoolArray();
        Assert.Equal(5, html[4]);
        PrintJob back = PrintJob.LoadSpool(html);
        Assert.Equal("text/html; charset=utf-8", back.MediaType);
        Assert.True(back.Options.IncludeAnnotations);

        byte[] noComments = new PrintJob(ThreePages()).WithAnnotations(false).ToSpoolArray();
        Assert.Equal(5, noComments[4]);
        PrintJob back2 = PrintJob.LoadSpool(noComments);
        Assert.True(back2.IsPdf);
        Assert.False(back2.Options.IncludeAnnotations);
        Assert.True(back2.Options.IncludeFormFields);
        Assert.False(PrintJob.LoadSpool(new PrintJob(ThreePages()).WithFormFields(false).ToSpoolArray()).Options.IncludeFormFields);

        // A private job that leaves comments out is version 5 and still private.
        PrintJob both = PrintJob.LoadSpool(new PrintJob(ThreePages()).WithAnnotations(false).WithSettings(new PrintSettings { Private = true }).ToSpoolArray());
        Assert.True(both.Settings.Private);
        Assert.False(both.Options.IncludeAnnotations);
    }

    [Fact]
    public void An_older_version_cannot_hold_a_version_5_job()
    {
        SpoolEnvelope envelope = PrintJob.FromDocument(ThreePages(), "text/html").ToEnvelope();
        using var ms = new MemoryStream();
        Assert.Throws<InvalidOperationException>(() => envelope.Serialize(ms, 4));
        Assert.Throws<ArgumentException>(() => new SpoolEnvelope(ThreePages(), new PrintSettings()) { MediaType = "html" });
    }

    [Fact]
    public void A_damaged_version_5_body_is_refused()
    {
        byte[] good = PrintJob.FromDocument(ThreePages(), "text/x-fake").WithAnnotations(false).ToSpoolArray();
        // Find the switches byte just after the media type and set an unknown bit; recompute the CRC.
        byte[] body = good.AsSpan(14).ToArray();
        int at = IndexOf(body, System.Text.Encoding.UTF8.GetBytes("text/x-fake")) + "text/x-fake".Length;
        Assert.Equal(1, body[at]);
        body[at] = 4;
        Assert.Throws<InvalidDataException>(() => SpoolEnvelope.FromArray(Rewrap(good, body)));
        body[at] = 1;
        body[at - "text/x-fake".Length + 4] = (byte)' '; // "text x-fake": not a media type
        Assert.Throws<InvalidDataException>(() => SpoolEnvelope.FromArray(Rewrap(good, body)));
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (int i = 0; i + needle.Length <= haystack.Length; i++)
            if (haystack.AsSpan(i, needle.Length).SequenceEqual(needle)) return i;
        return -1;
    }

    private static byte[] Rewrap(byte[] original, byte[] body)
    {
        byte[] result = (byte[])original.Clone();
        Buffer.BlockCopy(body, 0, result, 14, body.Length);
        uint crc = Crc32.Compute(body);
        BitConverter.GetBytes(crc).CopyTo(result, 6);
        return result;
    }

    [Fact]
    public async Task The_hub_keeps_the_media_type_and_switches_and_the_agent_prints_with_them()
    {
        using var rig = new RemoteRig();
        PrintJob job = PrintJob.FromDocument(FakeDocument.Uniform(2, A4), "text/x-fake").WithAnnotations(false).WithTitle("t");
        StoredJob queued = rig.Hub.Submit(RemoteRig.AgentId, RemoteRig.PrinterName, job);
        var seen = new RecordingDocumentTarget2();
        await rig.NewAgent(o => o.DocumentTargetResolver = name => name == RemoteRig.PrinterName ? seen : null).RunOnceAsync();
        Assert.Equal(HubJobState.Printed, rig.Hub.GetJob(queued.JobId)!.State);
        Assert.Equal("text/x-fake", seen.Last!.ContentType);
        Assert.False(seen.Last.IncludeAnnotations);
        Assert.True(seen.Last.IncludeFormFields);
    }

    // ------------------------------------------------------------------ N1: the switches reach document targets

    [Fact]
    public void The_submission_carries_the_switches_and_vector_options()
    {
        var target = new RecordingDocumentTarget2();
        PrintJob.FromDocument(ThreePages(), "text/x-fake").WithAnnotations(false).SubmitTo(target);
        DocumentSubmission s = target.Last!;
        Assert.False(s.IncludeAnnotations);
        Assert.True(s.IncludeFormFields);
        VectorOpenOptions o = s.VectorOpenOptions;
        Assert.Equal("text/x-fake", o.MediaType);
        Assert.True(o.LeavesContentOut);
        Assert.Equal("X sends the document as it is, so it cannot leave out annotations; print the job through a raster or vector route instead.",
                     Assert.Throws<NotSupportedException>(() => s.RequireAllContent("X")).Message);
        new PrintJob(ThreePages()).SubmitTo(target);
        target.Last!.RequireAllContent("X"); // both on: nothing to refuse
    }

    [Fact]
    public void Targets_that_send_the_document_as_it_is_refuse_a_job_that_leaves_content_out()
    {
        using var printer = new FakeIppPrinter();
        using var ipp = new IppDocumentTarget(printer.Uri);
        PrintResult r = new PrintJob(ThreePages()).WithFormFields(false).SubmitTo(ipp);
        Assert.Equal(PrintJobStatus.Failed, r.Status);
        Assert.Contains("cannot leave out form fields", r.Error);
        Assert.Empty(printer.PrintJobs);
        Assert.Equal(PrintJobStatus.Printed, new PrintJob(ThreePages()).SubmitTo(ipp).Status);

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            PrintResult raw = new PrintJob(ThreePages()).WithAnnotations(false).WithFormFields(false)
                .SubmitTo(new RawSocketTarget("127.0.0.1", port) { DrainTimeout = TimeSpan.Zero });
            Assert.Equal(PrintJobStatus.Failed, raw.Status);
            Assert.Contains("cannot leave out annotations and form fields", raw.Error);
            Assert.False(listener.Pending()); // nothing was sent
        }
        finally
        {
            listener.Stop();
        }

        PrintResult windowsRaw = new PrintJob(ThreePages()).WithAnnotations(false).SubmitTo(new WindowsRawPrinterTarget("No such queue"));
        Assert.Contains("cannot leave out annotations", windowsRaw.Error);
    }

    [Fact]
    public void The_pdf_as_is_route_passes_on_a_job_that_leaves_content_out()
    {
        using var printer = new FakeIppPrinter(a => a.Set("document-format-supported", IppValue.MimeMediaType("application/pdf")));
        using var route = new IppPdfRoute(new IppDocumentTarget(printer.Uri), ownsTarget: true);
        using var router = new PrintRouter(route);
        PrintRouteDecision d = router.Choose(new PrintJob(ThreePages()).WithAnnotations(false).WithFontsEmbedded());
        Assert.Null(d.Route);
        Assert.Contains("annotations or form fields are turned off; the PDF would be sent with them", d.AuditText);
        Assert.Equal(PrintRouteKind.PdfAsIs, router.Choose(new PrintJob(ThreePages()).WithFontsEmbedded()).Route!.Kind);
    }

    [Fact]
    public void A_vector_source_with_the_defaults_never_prints_what_a_job_leaves_out()
    {
        IVectorPageSource source = new PlainSource();
        Assert.False(source.SupportsContentOptions);
        Assert.True(source.CanOpen("application/pdf"));
        Assert.False(source.CanOpen("text/html"));
        using (IVectorDocument d = source.Open(ThreePages(), new VectorOpenOptions())) Assert.Equal(1, d.PageCount);
        Assert.Throws<NotSupportedException>(() => source.Open(ThreePages(), new VectorOpenOptions { IncludeFormFields = false }));
        Assert.Throws<ArgumentNullException>(() => source.Open(ThreePages(), null!));
        Assert.Throws<ArgumentException>(() => new VectorOpenOptions { MediaType = "nope" });
    }

    [Fact]
    public void The_windows_queue_route_passes_on_what_its_source_cannot_open_or_leave_out()
    {
        IVectorPageSource source = new PlainSource();
        Assert.Equal("the vector page source cannot open text/html documents",
                     WindowsXpsPrinterTarget.CannotOpen(source, new VectorOpenOptions { MediaType = "text/html" }));
        Assert.Equal("the vector page source cannot leave out annotations or form fields",
                     WindowsXpsPrinterTarget.CannotOpen(source, new VectorOpenOptions { IncludeAnnotations = false }));
        Assert.Null(WindowsXpsPrinterTarget.CannotOpen(source, new VectorOpenOptions()));

        var target = new WindowsXpsPrinterTarget("No such queue", source);
        Assert.False(target.CanPrint(ThreePages(), new PrintSettings(), new VectorOpenOptions { IncludeAnnotations = false }, out string? reason));
        Assert.Equal("the vector page source cannot leave out annotations or form fields", reason);
        Assert.True(target.CanPrint(ThreePages(), new PrintSettings(), new VectorOpenOptions(), out reason), reason);
    }
}
#pragma warning restore CA1416

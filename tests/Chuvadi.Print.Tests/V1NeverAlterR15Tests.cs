using Chuvadi.Print.ManualTests;
using Chuvadi.Print.Remote;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0 r15 (D-719, the coordinator's lean): a job the router prints after passing over earlier routes carries a
/// <see cref="PrintWarningCode.RouteFallback"/> warning, first in the result, the audit event and the hub record; a private
/// job names the routes only.
/// </summary>
public class V1NeverAlterR15Tests
{
    private static readonly PageDimensions A4 = PageDimensions.FromPaper(PaperSize.A4);

    private sealed class SkippingRoute : IPrintRoute
    {
        private readonly string _reason;
        public SkippingRoute(PrintRouteKind kind, string reason) { Kind = kind; _reason = reason; }
        public PrintRouteKind Kind { get; }
        public string Name => "skips";
        public PrintRouteCheck Check(PrintRouteContext context, CancellationToken cancellationToken) => PrintRouteCheck.Skip(_reason);
        public PrintResult Print(PrintJob job, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>A document route that reports a warning of its own through the submission.</summary>
    private sealed class DocumentRoute : IPrintRoute, IDocumentTarget
    {
        public PrintRouteKind Kind => PrintRouteKind.PageDescription;
        public string Name => "document";
        public PrintRouteCheck Check(PrintRouteContext context, CancellationToken cancellationToken) => PrintRouteCheck.Usable;
        public PrintResult Print(PrintJob job, CancellationToken cancellationToken) => job.SubmitTo(this, cancellationToken);
        public void Submit(DocumentSubmission submission, CancellationToken cancellationToken)
        {
            submission.ReportPrinted(2, 2, 2);
            submission.ReportWarning(PrintWarning.DuplexNotSupported(Duplex.Horizontal));
        }
    }

    /// <summary>A route that builds its result itself, without PrintTo or SubmitTo.</summary>
    private sealed class OwnResultRoute : IPrintRoute
    {
        public PrintRouteKind Kind => PrintRouteKind.Raster;
        public string Name => "own";
        public PrintRouteCheck Check(PrintRouteContext context, CancellationToken cancellationToken) => PrintRouteCheck.Usable;
        public PrintResult Print(PrintJob job, CancellationToken cancellationToken)
            => new() { JobId = job.JobId, Status = PrintJobStatus.Printed, PagesPrinted = 2, Warnings = new[] { "its own" },
                       WarningDetails = new[] { new PrintWarning(PrintWarningCode.ContentApproximated, "its own") } };
    }

    private static PrintJob Job(MemoryAuditSink sink) => new PrintJob(FakeDocument.Uniform(2, A4)).WithTitle("Routed job")
        .WithAuditSink(sink).WithRasterizer(new FakeRasterizer());

    private static RasterRoute Raster() => new(new ImageFileTarget(Path.Combine(Path.GetTempPath(), "chuvadi-r15-" + Guid.NewGuid().ToString("N"))));

    private const string XpsReason = "Page 2: font Synthetic has CFF outlines that could not be converted to TrueType: glyph 2: its outline data is damaged (the charstring ends without endchar)";

    [Fact]
    public void A_raster_fallback_is_the_first_warning_in_the_result_the_audit_and_the_hub_record()
    {
        var sink = new MemoryAuditSink();
        var router = new PrintRouter(new SkippingRoute(PrintRouteKind.PageDescription, XpsReason), Raster());
        PrintRouteResult routed = router.Print(Job(sink));
        Assert.Equal(PrintJobStatus.Printed, routed.Result.Status);
        Assert.True(routed.IsFallback);
        string expected = "Sent to the Raster route; the earlier route couldn't print the job: PageDescription: " + XpsReason + ".";
        PrintWarning w = routed.Result.WarningDetails[0];
        Assert.Equal((PrintWarningCode.RouteFallback, PrintWarningSeverity.Approximation, expected), (w.Code, w.Severity, w.Message));
        Assert.Empty(w.Pages);
        Assert.Equal(expected, routed.Result.Warnings[0]);
        PrintAuditEvent e = Assert.Single(sink.Events);
        Assert.Equal(expected, e.Warnings[0]);
        Assert.Equal(PrintWarningCode.RouteFallback, e.WarningDetails[0].Code);
        Assert.Equal("Raster (fallback: PageDescription: " + XpsReason + ")", e.Route);   // the route column, as before
        // The hub's record keeps the code, by name.
        AuditRecord record = AuditRecord.From(e);
        Assert.Equal("RouteFallback", record.WarningCodes![0]);
        Assert.Equal(PrintWarningCode.RouteFallback, record.ToEvent().WarningDetails[0].Code);
    }

    [Fact]
    public void A_private_job_names_the_routes_only()
    {
        var sink = new MemoryAuditSink();
        var router = new PrintRouter(new SkippingRoute(PrintRouteKind.PdfAsIs, "printer said: Routed job is too big"),
                                     new SkippingRoute(PrintRouteKind.PageDescription, XpsReason), Raster());
        PrintRouteResult routed = router.Print(Job(sink).WithPrivate());
        const string expected = "Sent to the Raster route; the earlier routes PdfAsIs, PageDescription couldn't print the job (the reasons are withheld for a private job).";
        Assert.Equal(expected, routed.Result.Warnings[0]);
        Assert.Equal(expected, sink.Events[0].Warnings[0]);
        Assert.DoesNotContain("Routed job", string.Join(" ", sink.Events[0].Warnings));
        Assert.Equal("Raster (fallback: PdfAsIs; PageDescription)", sink.Events[0].Route);
    }

    [Fact]
    public void Several_routes_passed_over_are_all_named_with_their_reasons()
    {
        var router = new PrintRouter(new SkippingRoute(PrintRouteKind.PdfAsIs, "fonts not known to be embedded"),
                                     new SkippingRoute(PrintRouteKind.Cups, "no CUPS server"), Raster());
        Assert.Equal("Sent to the Raster route; the earlier routes couldn't print the job: PdfAsIs: fonts not known to be embedded; Cups: no CUPS server.",
                     router.Print(Job(new MemoryAuditSink())).Result.Warnings[0]);
    }

    [Fact]
    public void A_job_printed_on_the_first_route_has_no_fallback_warning_and_a_direct_print_never_has_one()
    {
        var sink = new MemoryAuditSink();
        PrintRouteResult routed = new PrintRouter(Raster()).Print(Job(sink));
        Assert.False(routed.IsFallback);
        Assert.DoesNotContain(routed.Result.WarningDetails, w => w.Code == PrintWarningCode.RouteFallback);
        Assert.DoesNotContain(sink.Events[0].WarningDetails, w => w.Code == PrintWarningCode.RouteFallback);
        // The router's setting doesn't stay on the job: printed again directly, it has no fallback warning.
        PrintJob job = Job(sink);
        new PrintRouter(new SkippingRoute(PrintRouteKind.PdfAsIs, "x"), Raster()).Print(job);
        PrintResult direct = job.PrintTo(new ImageFileTarget(Path.Combine(Path.GetTempPath(), "chuvadi-r15-" + Guid.NewGuid().ToString("N"))));
        Assert.DoesNotContain(direct.WarningDetails, w => w.Code == PrintWarningCode.RouteFallback);
    }

    [Fact]
    public void A_document_route_puts_the_fallback_before_the_targets_own_warnings()
    {
        var sink = new MemoryAuditSink();
        var router = new PrintRouter(new SkippingRoute(PrintRouteKind.PdfAsIs, "fonts not known to be embedded"), new DocumentRoute());
        PrintRouteResult routed = router.Print(Job(sink).WithDuplex(Duplex.Horizontal));
        Assert.Equal(new[] { PrintWarningCode.RouteFallback, PrintWarningCode.DuplexNotSupported },
                     routed.Result.WarningDetails.Select(w => w.Code).ToArray());
        Assert.Equal(routed.Result.Warnings, sink.Events[0].Warnings);
    }

    [Fact]
    public void A_route_that_builds_its_own_result_still_gets_the_warning_once()
    {
        var router = new PrintRouter(new SkippingRoute(PrintRouteKind.PdfAsIs, "fonts not known to be embedded"), new OwnResultRoute());
        PrintResult result = router.Print(Job(new MemoryAuditSink())).Result;
        Assert.Equal(new[] { PrintWarningCode.RouteFallback, PrintWarningCode.ContentApproximated }, result.WarningDetails.Select(w => w.Code).ToArray());
        Assert.Equal(new[] { "Sent to the Raster route; the earlier route couldn't print the job: PdfAsIs: fonts not known to be embedded.", "its own" },
                     result.Warnings);
        Assert.Equal((PrintJobStatus.Printed, 2), (result.Status, result.PagesPrinted));
    }
}

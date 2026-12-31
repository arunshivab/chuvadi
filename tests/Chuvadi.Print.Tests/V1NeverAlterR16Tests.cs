using Chuvadi.Print.ManualTests;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0 r16 (D-749, Audit B's re-check of r15): the fallback warning says where the job was sent, which stays true
/// when that route then fails.
/// </summary>
public class V1NeverAlterR16Tests
{
    private sealed class SkippingRoute : IPrintRoute
    {
        public PrintRouteKind Kind => PrintRouteKind.PdfAsIs;
        public string Name => "skips";
        public PrintRouteCheck Check(PrintRouteContext context, CancellationToken cancellationToken) => PrintRouteCheck.Skip("the printer does not list application/pdf");
        public PrintResult Print(PrintJob job, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>A route that is chosen and then fails, as a device failure would.</summary>
    private sealed class FailingRoute : IPrintRoute
    {
        public PrintRouteKind Kind => PrintRouteKind.Raster;
        public string Name => "fails";
        public PrintRouteCheck Check(PrintRouteContext context, CancellationToken cancellationToken) => PrintRouteCheck.Usable;
        public PrintResult Print(PrintJob job, CancellationToken cancellationToken)
            => new() { JobId = job.JobId, Status = PrintJobStatus.Failed, Error = "the device went away" };
    }

    [Fact]
    public void A_fallback_whose_route_then_fails_says_sent_to_not_printed_by()
    {
        var job = new PrintJob(FakeDocument.Uniform(1, PageDimensions.FromPaper(PaperSize.A4))).WithAuditSink(new MemoryAuditSink());
        PrintRouteResult routed = new PrintRouter(new SkippingRoute(), new FailingRoute()).Print(job);
        Assert.Equal(PrintJobStatus.Failed, routed.Result.Status);
        PrintWarning w = Assert.Single(routed.Result.WarningDetails);
        Assert.Equal(PrintWarningCode.RouteFallback, w.Code);
        Assert.Equal("Sent to the Raster route; the earlier route couldn't print the job: PdfAsIs: the printer does not list application/pdf.", w.Message);
        Assert.DoesNotContain("Printed", w.Message);
    }
}

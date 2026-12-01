using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Chuvadi.Print.Ipp;
using Chuvadi.Print.ManualTests;
using Chuvadi.Print.Remote;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Tests;

#pragma warning disable CA1416 // the Windows targets are checked off Windows too (they fail inside Submit); Windows calls are guarded
/// <summary>
/// 1.0.0-rc.8 (D-451): every route reports what it really sent, and "not known" as null, never 0. A document target
/// reports through <see cref="DocumentSubmission.ReportPrinted"/>; the XPS target counts from the plan that built the XPS.
/// </summary>
public class Rc8Tests
{
    private static readonly PageDimensions A4Page = PageDimensions.FromPaper(PaperSize.A4);

    private static byte[] ThreePages() => FakeDocument.Uniform(3, A4Page);

    /// <summary>A document target that reports fixed counts, optionally throwing after the report.</summary>
    private sealed class ReportingTarget : IDocumentTarget
    {
        public string Name => "reporting";
        public (int? Pages, int? Impressions, int? Sheets)? Report { get; init; }
        public Exception? ThrowAfter { get; init; }
        public DocumentSubmission? Last { get; private set; }

        public void Submit(DocumentSubmission submission, CancellationToken cancellationToken)
        {
            Last = submission;
            if (Report is { } r) submission.ReportPrinted(r.Pages, r.Impressions, r.Sheets);
            if (ThrowAfter is not null) throw ThrowAfter;
        }
    }

    // ------------------------------------------------------------------ the report itself

    [Fact]
    public void ReportPrinted_refuses_negative_counts_and_the_last_call_wins()
    {
        var target = new ReportingTarget();
        new PrintJob(ThreePages()).SubmitTo(target);
        DocumentSubmission s = target.Last!;
        Assert.False(s.Reported);
        Assert.Throws<ArgumentOutOfRangeException>(() => s.ReportPrinted(-1, null, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.ReportPrinted(null, -1, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.ReportPrinted(null, null, -1));
        Assert.False(s.Reported);
        s.ReportPrinted(1, 2, 3);
        s.ReportPrinted(4, null, 5);
        Assert.True(s.Reported);
        Assert.Equal(4, s.ReportedPages);
        Assert.Null(s.ReportedImpressions);
        Assert.Equal(5, s.ReportedSheets);
    }

    [Fact]
    public void SelectedPageCount_needs_the_page_count()
    {
        var target = new ReportingTarget();
        new PrintJob(ThreePages()).WithPages(PageSelection.Range("2-9")).SubmitTo(target);
        Assert.Null(target.Last!.SelectedPageCount);
        new PrintJob(ThreePages()).WithPages(PageSelection.Range("2-9")).WithRasterizer(new FakeRasterizer()).SubmitTo(target);
        Assert.Equal(2, target.Last!.SelectedPageCount);
    }

    // ------------------------------------------------------------------ SubmitTo

    [Fact]
    public void A_reporting_target_sets_the_result_and_the_audit()
    {
        var sink = new MemoryAuditSink();
        PrintResult r = new PrintJob(ThreePages()).WithAuditSink(sink)
            .SubmitTo(new ReportingTarget { Report = (2, 4, 3) });
        Assert.Equal(PrintJobStatus.Printed, r.Status);
        Assert.Equal(2, r.PagesPrinted);
        Assert.Equal(4, r.ImpressionsPrinted);
        Assert.Equal(3, r.SheetsPrinted);
        Assert.Equal(2, Assert.Single(sink.Events).PageCount);
    }

    [Fact]
    public void The_targets_report_wins_over_the_rasterisers_count()
    {
        PrintResult r = new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).WithPages(PageSelection.Range("1"))
            .SubmitTo(new ReportingTarget { Report = (3, null, null) });
        Assert.Equal(3, r.PagesPrinted);
        Assert.Null(r.ImpressionsPrinted);
    }

    [Fact]
    public void A_silent_target_leaves_the_counted_selection_or_unknown()
    {
        var sink = new MemoryAuditSink();
        PrintResult counted = new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).WithPages(PageSelection.Range("2-3"))
            .WithAuditSink(sink).SubmitTo(new ReportingTarget());
        Assert.Equal(2, counted.PagesPrinted);
        Assert.Null(counted.ImpressionsPrinted);
        Assert.Null(counted.SheetsPrinted);
        Assert.Equal(2, sink.Events[0].PageCount);

        PrintResult unknown = new PrintJob(ThreePages()).WithAuditSink(sink).SubmitTo(new ReportingTarget());
        Assert.Equal(PrintJobStatus.Printed, unknown.Status);
        Assert.Null(unknown.PagesPrinted);
        Assert.Null(unknown.ImpressionsPrinted);
        Assert.Null(unknown.SheetsPrinted);
        Assert.Null(sink.Events[1].PageCount);
    }

    [Fact]
    public void A_failure_inside_the_target_keeps_its_report_or_is_unknown()
    {
        var sink = new MemoryAuditSink();
        PrintResult reported = new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).WithAuditSink(sink)
            .SubmitTo(new ReportingTarget { Report = (1, 1, 1), ThrowAfter = new IOException("paper jam") });
        Assert.Equal(PrintJobStatus.Failed, reported.Status);
        Assert.Equal(1, reported.PagesPrinted);
        Assert.Equal(1, reported.SheetsPrinted);
        Assert.Equal(1, sink.Events[0].PageCount);

        // The rasteriser counted 3 pages, but the job failed inside the target: what reached it is not known.
        PrintResult silent = new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).WithAuditSink(sink)
            .SubmitTo(new ReportingTarget { ThrowAfter = new IOException("paper jam") });
        Assert.Equal(PrintJobStatus.Failed, silent.Status);
        Assert.Null(silent.PagesPrinted);
        Assert.Null(silent.ImpressionsPrinted);
        Assert.Null(silent.SheetsPrinted);
        Assert.Null(sink.Events[1].PageCount);
    }

    [Fact]
    public void A_job_stopped_before_the_target_sent_nothing()
    {
        var sink = new MemoryAuditSink();
        var target = new ReportingTarget { Report = (9, 9, 9) };
        PrintResult bad = new PrintJob(ThreePages()).WithSettings(new PrintSettings { Copies = 0 }).WithAuditSink(sink).SubmitTo(target);
        Assert.Equal(PrintJobStatus.Failed, bad.Status);
        Assert.Null(target.Last);
        Assert.Equal(0, bad.PagesPrinted);
        Assert.Equal(0, bad.ImpressionsPrinted);
        Assert.Equal(0, bad.SheetsPrinted);
        Assert.Equal(0, sink.Events[0].PageCount);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        PrintResult cancelled = new PrintJob(ThreePages()).WithAuditSink(sink).SubmitTo(target, cts.Token);
        Assert.Equal(PrintJobStatus.Cancelled, cancelled.Status);
        Assert.Equal(0, cancelled.PagesPrinted);
        Assert.Equal(0, sink.Events[1].PageCount);
    }

    [Fact]
    public void The_factories_leave_unknown_counts_null()
    {
        Guid id = Guid.NewGuid();
        PrintResult printed = PrintResult.Printed(id, 5);
        Assert.Equal(5, printed.PagesPrinted);
        Assert.Null(printed.ImpressionsPrinted);
        Assert.Null(printed.SheetsPrinted);
        Assert.Null(PrintResult.Failed(id, "x").PagesPrinted);
        Assert.Null(PrintResult.Cancelled(id).SheetsPrinted);
        Assert.Null(new PrintAuditEvent().PageCount);
    }

    // ------------------------------------------------------------------ raster PrintTo (exact, unchanged)

    [Fact]
    public void Raster_route_counts_exactly_and_the_audit_matches_what_was_sent()
    {
        var sink = new MemoryAuditSink();
        PrintResult full = new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).WithAuditSink(sink)
            .WithSettings(new PrintSettings { Copies = 2, Duplex = Duplex.Vertical }).PrintTo(new RecordingTarget { Capabilities = new() { DpiX = 72, DpiY = 72, SupportsDuplex = true } });
        Assert.Equal(PrintJobStatus.Printed, full.Status);
        Assert.Equal(3, full.PagesPrinted);
        Assert.NotNull(full.ImpressionsPrinted);
        Assert.NotNull(full.SheetsPrinted);
        Assert.Equal(full.PagesPrinted, sink.Events[0].PageCount);

        // A failure on the second side: the audit names the one page that went, not the three selected (D-451).
        PrintResult failed = new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).WithAuditSink(sink)
            .PrintTo(new RecordingTarget { FailOnImpression = 1 });
        Assert.Equal(PrintJobStatus.Failed, failed.Status);
        Assert.Equal(1, failed.PagesPrinted);
        Assert.Equal(1, failed.ImpressionsPrinted);
        Assert.Equal(1, sink.Events[1].PageCount);
    }

    // ------------------------------------------------------------------ XPS (Windows queue / vector route)

    private static XpsSheetSet Counted(int pages, Action<PrintSettings> configure, bool targetCopies, bool skipBlanks = false)
    {
        var list = new List<VectorPage>();
        for (int i = 1; i <= pages; i++) list.Add(new VectorPage(595.28, 841.89));
        var settings = new PrintSettings();
        configure(settings);
        return XpsSheetBuilder.BuildCounted(new VectorPageList(list), settings, PrintTargetCapabilities.Default, MarginReference.SheetEdge,
                                            targetCopies, skipBlanks, CancellationToken.None);
    }

    [Theory]
    // pages, selection, copies, collate, duplex, targetCopies, skipBlanks => pages, impressions, sheets, sides
    [InlineData(3, "1-2", 1, true, false, false, false, 2, 2, 2, 2)]
    [InlineData(4, "all", 2, true, false, false, false, 4, 8, 8, 8)]
    [InlineData(2, "all", 3, true, false, true, false, 2, 2, 2, 2)]
    [InlineData(3, "all", 2, true, true, false, false, 3, 6, 4, 7)]
    [InlineData(3, "all", 2, true, true, false, true, 3, 6, 6, 6)]
    [InlineData(3, "all", 1, true, true, true, false, 3, 3, 2, 3)]
    [InlineData(5, "2,4", 2, false, false, false, false, 2, 4, 4, 4)]
    public void Xps_counts_follow_the_plan_that_built_the_sheets(int pages, string selection, int copies, bool collate, bool duplex,
                                                                 bool targetCopies, bool skipBlanks,
                                                                 int expectedPages, int expectedImpressions, int expectedSheets, int expectedSides)
    {
        XpsSheetSet set = Counted(pages, s =>
        {
            s.Pages = selection == "all" ? PageSelection.All : PageSelection.Range(selection);
            s.Copies = copies;
            s.Collate = collate;
            s.Duplex = duplex ? Duplex.Vertical : Duplex.Simplex;
        }, targetCopies, skipBlanks);
        Assert.Equal(expectedPages, set.Pages);
        Assert.Equal(expectedImpressions, set.Impressions);
        Assert.Equal(expectedSheets, set.PhysicalSheets);
        Assert.Equal(expectedSides, set.Sheets.Count);
    }

    /// <summary>A vector source whose documents are A4 pages with one black bar each (lower on each page), whatever the bytes.</summary>
    private sealed class BarPages : IVectorPageSource
    {
        private readonly int _pages;
        public BarPages(int pages) => _pages = pages;

        public IVectorDocument Open(ReadOnlyMemory<byte> document)
        {
            var list = new List<VectorPage>();
            for (int i = 0; i < _pages; i++)
            {
                var page = new VectorPage(595.28, 841.89);
                page.Elements.Add(new VectorPath(VectorGeometry.FromRectangle(72, 72 + i * 20, 200, 20))
                {
                    Fill = new VectorSolidBrush(new VectorColor(0, 0, 0))
                });
                list.Add(page);
            }
            return new VectorPageList(list);
        }
    }

    [Fact]
    public void Xps_queue_failing_before_it_sends_reports_unknown_not_zero()
    {
        if (OperatingSystem.IsWindows()) return; // on Windows the queue may exist; the end-to-end test below covers it
        var sink = new MemoryAuditSink();
        var target = new WindowsXpsPrinterTarget("No such queue", new BarPages(3));
        PrintResult r = new PrintJob(ThreePages()).WithAuditSink(sink).SubmitTo(target);
        Assert.Equal(PrintJobStatus.Failed, r.Status);
        Assert.Null(r.PagesPrinted);
        Assert.Null(r.ImpressionsPrinted);
        Assert.Null(r.SheetsPrinted);
        Assert.Null(sink.Events[0].PageCount);
    }

    /// <summary>
    /// D-451, as Pdf.Vector's 11s: prints pages 1-2 of a three-page document through the real Windows queue named in
    /// CHUVADI_VECTOR_QUEUE, by the Windows queue (XPS) route, and checks the counts and the audit. Runs only on Windows
    /// with the variable set; otherwise it does nothing.
    /// </summary>
    [Fact]
    public void The_queue_named_in_CHUVADI_VECTOR_QUEUE_reports_the_pages_it_printed()
    {
        string? queue = Environment.GetEnvironmentVariable("CHUVADI_VECTOR_QUEUE");
        if (string.IsNullOrEmpty(queue) || !OperatingSystem.IsWindows()) return;
        var sink = new MemoryAuditSink();
        var job = new PrintJob(ThreePages()).WithTitle("Chuvadi rc.8 D-451 count check").WithPages(PageSelection.Range("1-2"))
            .WithAuditSink(sink);
        using var router = new PrintRouter(new WindowsQueueRoute(new WindowsXpsPrinterTarget(queue, new BarPages(3))));
        PrintRouteResult result = router.Print(job);
        Assert.Equal(PrintRouteKind.WindowsQueue, result.Route);
        Assert.Null(result.Result.Error);
        Assert.Equal(2, result.Result.PagesPrinted);
        Assert.Equal(2, result.Result.ImpressionsPrinted);
        Assert.Equal(2, result.Result.SheetsPrinted);
        Assert.Equal(2, Assert.Single(sink.Events).PageCount);
    }

    // ------------------------------------------------------------------ IPP as-is

    [Fact]
    public void Ipp_as_is_reports_the_selected_pages_when_counted()
    {
        using var printer = new FakeIppPrinter();
        using var target = new IppDocumentTarget(printer.Uri);
        var sink = new MemoryAuditSink();
        PrintResult some = new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).WithPages(PageSelection.Range("2-3"))
            .WithAuditSink(sink).SubmitTo(target);
        Assert.True(some.Status == PrintJobStatus.Printed, some.Error);
        Assert.Equal(2, some.PagesPrinted);
        Assert.Null(some.ImpressionsPrinted); // the printer lays the PDF out itself
        Assert.Null(some.SheetsPrinted);
        Assert.Equal(2, sink.Events[0].PageCount);

        PrintResult all = new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).SubmitTo(target);
        Assert.Equal(3, all.PagesPrinted);
    }

    [Fact]
    public void Ipp_as_is_without_page_ranges_support_does_not_claim_the_selection()
    {
        using var printer = new FakeIppPrinter(g => g.Remove("page-ranges-supported"));
        using var target = new IppDocumentTarget(printer.Uri);
        PrintResult some = new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).WithPages(PageSelection.Range("2-3"))
            .SubmitTo(target);
        Assert.True(some.Status == PrintJobStatus.Printed, some.Error);
        Assert.Null(some.PagesPrinted);
        // Every page wanted needs no page-ranges.
        Assert.Equal(3, new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).SubmitTo(target).PagesPrinted);
    }

    // ------------------------------------------------------------------ raw

    private static byte[] ReadOneConnection(TcpListener listener)
    {
        using Socket socket = listener.AcceptSocket();
        var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = socket.Receive(chunk)) > 0) buffer.Write(chunk, 0, read);
        socket.Shutdown(SocketShutdown.Both);
        return buffer.ToArray();
    }

    [Fact]
    public async Task Raw_reports_the_whole_document_because_it_ignores_the_selection()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var sink = new MemoryAuditSink();
            Task<byte[]> first = Task.Run(() => ReadOneConnection(listener));
            PrintResult counted = new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).WithPages(PageSelection.Range("1"))
                .WithAuditSink(sink).SubmitTo(new RawSocketTarget("127.0.0.1", port) { DrainTimeout = TimeSpan.Zero });
            await first.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.True(counted.Status == PrintJobStatus.Printed, counted.Error);
            Assert.Equal(3, counted.PagesPrinted);
            Assert.Null(counted.ImpressionsPrinted);
            Assert.Null(counted.SheetsPrinted);
            Assert.Equal(3, sink.Events[0].PageCount);

            Task<byte[]> second = Task.Run(() => ReadOneConnection(listener));
            PrintResult unknown = new PrintJob(ThreePages()).SubmitTo(new RawSocketTarget("127.0.0.1", port) { DrainTimeout = TimeSpan.Zero });
            await second.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.True(unknown.Status == PrintJobStatus.Printed, unknown.Error);
            Assert.Null(unknown.PagesPrinted);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void Windows_raw_target_needs_windows_and_then_reports_unknown()
    {
        if (OperatingSystem.IsWindows()) return;
        PrintResult r = new PrintJob(ThreePages()).WithRasterizer(new FakeRasterizer()).SubmitTo(new WindowsRawPrinterTarget("No such queue"));
        Assert.Equal(PrintJobStatus.Failed, r.Status);
        Assert.Null(r.PagesPrinted); // failed inside the target before it reported
    }

    // ------------------------------------------------------------------ audit file and remote JSON

    [Fact]
    public void The_audit_file_leaves_an_unknown_page_count_empty()
    {
        string path = Path.Combine(Path.GetTempPath(), "chuvadi-rc8-audit-" + Guid.NewGuid().ToString("N") + ".tsv");
        try
        {
            var sink = new FileAuditSink(path);
            sink.Record(new PrintAuditEvent { DocumentTitle = "known", PageCount = 0 });
            sink.Record(new PrintAuditEvent { DocumentTitle = "unknown", PageCount = null });
            string[] lines = File.ReadAllLines(path);
            string[] known = lines[^2].Split('\t');
            string[] unknown = lines[^1].Split('\t');
            Assert.Equal("known", known[1]);
            Assert.Equal("0", known[2]);
            Assert.Equal("unknown", unknown[1]);
            Assert.Equal("", unknown[2]);
            Assert.Equal(known.Length, unknown.Length);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Remote_json_leaves_unknown_counts_out_and_reads_old_numbers()
    {
        var report = new StatusReport { State = HubJobState.Printed, PagesPrinted = 2, Audit = AuditRecord.From(new PrintAuditEvent { PageCount = null }) };
        string json = Encoding.UTF8.GetString(JsonSerializer.SerializeToUtf8Bytes(report, RemoteProtocol.Json.StatusReport));
        Assert.Contains("\"pagesPrinted\":2", json);
        Assert.DoesNotContain("impressionsPrinted", json);
        Assert.DoesNotContain("sheetsPrinted", json);
        Assert.DoesNotContain("pageCount", json);
        StatusReport back = JsonSerializer.Deserialize(json, RemoteProtocol.Json.StatusReport)!;
        Assert.Equal(2, back.PagesPrinted);
        Assert.Null(back.SheetsPrinted);
        Assert.Null(back.Audit!.ToEvent().PageCount);

        // rc.7 and earlier always wrote numbers: they read back as known numbers.
        StatusReport old = JsonSerializer.Deserialize("{\"state\":\"Printed\",\"pagesPrinted\":0,\"impressionsPrinted\":0,\"sheetsPrinted\":0,\"audit\":{\"pageCount\":0}}",
                                                      RemoteProtocol.Json.StatusReport)!;
        Assert.Equal(0, old.PagesPrinted);
        Assert.Equal(0, old.SheetsPrinted);
        Assert.Equal(0, old.Audit!.PageCount);
    }

    /// <summary>A document target for the agent that reports two pages and nothing else.</summary>
    private sealed class TwoPageTarget : IDocumentTarget
    {
        public string Name => "two pages";
        public void Submit(DocumentSubmission submission, CancellationToken cancellationToken) => submission.ReportPrinted(2, null, null);
    }

    [Fact]
    public async Task Remote_carries_the_targets_counts_and_unknowns_to_the_hub()
    {
        using var rig = new RemoteRig();
        StoredJob queued = rig.Submit(pages: 3);
        await rig.NewAgent(o => o.DocumentTargetResolver = name => name == RemoteRig.PrinterName ? new TwoPageTarget() : null)
            .RunOnceAsync();
        StoredJob job = rig.Hub.GetJob(queued.JobId)!;
        Assert.Equal(HubJobState.Printed, job.State);
        Assert.Equal(2, job.PagesPrinted);
        Assert.Null(job.ImpressionsPrinted);
        Assert.Null(job.SheetsPrinted);
        Assert.Equal(2, Assert.Single(rig.HubAudit.Events).PageCount);
        Assert.Equal(2, Assert.Single(rig.AgentAudit.Events).PageCount);
    }
}
#pragma warning restore CA1416

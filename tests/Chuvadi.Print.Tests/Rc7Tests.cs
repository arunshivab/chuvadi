using System.Text;
using System.Text.Json;
using Chuvadi.Print.Ipp;
using Chuvadi.Print.ManualTests;
using Chuvadi.Print.Remote;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0-rc.7 (D-436, Audit B's D-408 re-check): defaults that print like a viewer (P-01, P-02), pages past the last
/// page reported (P-10), and <see cref="PrintResult.EnsureSuccess"/> (P-05).
/// </summary>
public class Rc7Tests
{
    private static readonly PageDimensions A4Page = PageDimensions.FromPaper(PaperSize.A4);

    private static byte[] FakePdf() => Encoding.ASCII.GetBytes("%PDF-1.7\n% Chuvadi rc.7 test\n%%EOF\n");

    // ------------------------------------------------------------------ P-01, P-02: the defaults

    [Fact]
    public void The_defaults_are_the_printers_margins_and_auto_rotate()
    {
        var s = new PrintSettings();
        Assert.Equal(Margins.None, s.Margins);
        Assert.True(s.AutoRotate);
        Assert.Equal(ScaleMode.FitToPage, s.Scale);
        Assert.Equal(36.0, Margins.Default.Left, 9); // the named preset keeps its value
        PrintSettings clone = s.Clone();
        Assert.Equal(Margins.None, clone.Margins);
        Assert.True(clone.AutoRotate);
    }

    [Fact]
    public void A4_on_A4_prints_at_full_size_on_a_target_with_no_edge()
    {
        var target = new RecordingTarget();
        new PrintJob(FakeDocument.Uniform(1, A4Page)).WithRasterizer(new FakeRasterizer()).PrintTo(target);
        PagePlacement p = target.Pages[0].Placement!;
        Assert.Equal(1.0, p.ScaleFactor, 9);
        Assert.Equal(PageRotation.None, p.Rotation);
    }

    [Fact]
    public void A_landscape_page_on_portrait_paper_is_turned_by_default()
    {
        var target = new RecordingTarget();
        new PrintJob(FakeDocument.Uniform(1, A4Page.Swap())).WithRasterizer(new FakeRasterizer()).PrintTo(target);
        PagePlacement p = target.Pages[0].Placement!;
        Assert.Equal(PageRotation.Clockwise90, p.Rotation);
        Assert.Equal(1.0, p.ScaleFactor, 9);
    }

    [Fact]
    public void The_printers_edge_is_kept_clear()
    {
        var target = new RecordingTarget { Capabilities = new PrintTargetCapabilities { DpiX = 72, DpiY = 72, HardMargins = new Margins(12, 14, 12, 16) } };
        new PrintJob(FakeDocument.Uniform(1, A4Page)).WithRasterizer(new FakeRasterizer()).PrintTo(target);
        PagePlacement p = target.Pages[0].Placement!;
        Assert.Equal(new Margins(12, 14, 12, 16), p.EffectiveMargins);
        Assert.Equal(Math.Min((A4Page.WidthPoints - 24) / A4Page.WidthPoints, (A4Page.HeightPoints - 30) / A4Page.HeightPoints), p.ScaleFactor, 9);
    }

    [Fact]
    public void Settings_set_explicitly_print_exactly_as_before()
    {
        var target = new RecordingTarget();
        new PrintJob(FakeDocument.Uniform(1, A4Page.Swap())).WithRasterizer(new FakeRasterizer())
            .WithMargins(Margins.Default).WithAutoRotate(false).PrintTo(target);
        PagePlacement p = target.Pages[0].Placement!;
        Assert.Equal(PageRotation.None, p.Rotation);
        Assert.Equal(0.6215, p.ScaleFactor, 4); // Audit B's figure for the old defaults
        Assert.Equal(Margins.Default, p.EffectiveMargins);
    }

    [Fact]
    public void A_version_1_spool_keeps_auto_rotate_off()
    {
        var envelope = new SpoolEnvelope(new byte[] { 1, 2, 3 }, new PrintSettings { Margins = Margins.Default, AutoRotate = false });
        using var ms = new MemoryStream();
        envelope.Serialize(ms, 1);
        SpoolEnvelope back = SpoolEnvelope.FromArray(ms.ToArray());
        Assert.False(back.Settings.AutoRotate);
        Assert.Equal(Margins.Default, back.Settings.Margins);
    }

    [Fact]
    public void A_spool_written_before_rc7_keeps_its_margins_and_auto_rotate()
    {
        // A version 2 envelope as rc.6 wrote it with its defaults: margins 0.5 inch, AutoRotate false.
        var old = new PrintSettings { Margins = Margins.Default, AutoRotate = false };
        byte[] bytes = new SpoolEnvelope(FakePdf(), old).ToArray();
        Assert.Equal(2, bytes[4]);
        SpoolEnvelope back = SpoolEnvelope.FromArray(bytes);
        Assert.Equal(Margins.Default, back.Settings.Margins);
        Assert.False(back.Settings.AutoRotate);

        // And a new default job round-trips its new defaults.
        SpoolEnvelope fresh = SpoolEnvelope.FromArray(new PrintJob(FakePdf()).ToSpoolArray());
        Assert.Equal(Margins.None, fresh.Settings.Margins);
        Assert.True(fresh.Settings.AutoRotate);
    }

    private static (IppAttributeGroup Job, List<string> Approx) Ticket(PrintSettings s, IppJobOptions? options = null)
    {
        var approx = new List<string>();
        IppAttributeGroup job = IppJobTicket.Build(s, new IppPrinterCapabilities(FakeIppPrinter.DefaultAttributes("ipp://x/y")),
                                                   options, true, true, null, new IppResolution(300, 300), approx);
        return (job, approx);
    }

    [Fact]
    public void A_default_job_on_the_as_is_route_has_no_notes_even_when_strict()
    {
        (IppAttributeGroup job, List<string> approx) = Ticket(new PrintSettings());
        Assert.Empty(approx);
        Assert.Null(job["orientation-requested"]); // the printer turns landscape pages itself (D-289)
        Ticket(new PrintSettings(), new IppJobOptions { Strict = true }); // does not throw
    }

    [Fact]
    public void Margins_asked_for_explicitly_are_still_noted_on_the_as_is_route()
    {
        Assert.Contains("margins are chosen by the printer", Ticket(new PrintSettings { Margins = Margins.Default }).Approx);
        Assert.Throws<NotSupportedException>(() => Ticket(new PrintSettings { Margins = Margins.Default }, new IppJobOptions { Strict = true }));
    }

    [Fact]
    public void A_default_strict_job_prints_through_a_real_ipp_document_target()
    {
        using var printer = new FakeIppPrinter();
        using var target = new IppDocumentTarget(printer.Uri).WithJobOptions(o => o.Strict = true);
        PrintResult result = new PrintJob(FakePdf()).SubmitTo(target);
        Assert.True(result.Status == PrintJobStatus.Printed, result.Error);
        Assert.Empty(target.LastApproximations);
    }

    [Fact]
    public void The_paper_check_prints_three_jobs_to_an_ipp_printer()
    {
        using var printer = new FakeIppPrinter();
        string report = Rc7Scenarios.DefaultsPaper(printer.Uri.ToString(), acceptAnyCertificate: false);
        Assert.Equal(3, printer.PrintJobs.Count);
        Assert.Contains("13-defaults-a4-landscape: job", report);
        Assert.Contains("turned Clockwise90", report);
        Assert.Contains("14-old-defaults-a4-portrait", report);
        Assert.Contains("printer hard margins", report);
    }

    // ------------------------------------------------------------------ P-10: pages past the last page

    [Theory]
    [InlineData("1-4, 7", 3, "Pages 4, 7 are past the last page (3) and were not printed.")]
    [InlineData("7", 3, "Page 7 is past the last page (3) and was not printed.")]
    [InlineData("2-9", 3, "Pages 4-9 are past the last page (3) and were not printed.")]
    [InlineData("1-3", 3, null)]
    [InlineData("5-9", 3, "Pages 5-9 are past the last page (3) and were not printed.")]
    [InlineData("1-2147483647", 3, "Pages 4-2147483647 are past the last page (3) and were not printed.")]
    [InlineData("4-5, 5", 3, "Pages 4-5, 5 are past the last page (3) and were not printed.")]
    public void A_range_names_its_missing_pages(string range, int pages, string? expected)
        => Assert.Equal(expected, PageSelection.Range(range).DescribeMissing(pages));

    [Fact]
    public void Lists_and_the_current_page_name_their_missing_pages()
    {
        Assert.Equal("Pages 5, 9 are past the last page (3) and were not printed.", PageSelection.Explicit(9, 2, 5, 9).DescribeMissing(3));
        Assert.Equal("Page 4 is past the last page (3) and was not printed.", PageSelection.Explicit(3, 4).DescribeMissing(3));
        Assert.Null(PageSelection.Explicit(1, 3).DescribeMissing(3));
        Assert.Equal("Page 4 is past the last page (3) and was not printed.", PageSelection.Current(4).DescribeMissing(3));
        Assert.Null(PageSelection.Current(2).DescribeMissing(3));
    }

    [Fact]
    public void Selections_that_name_no_page_never_warn()
    {
        foreach (PageSelection s in new[] { PageSelection.All, PageSelection.Odd, PageSelection.Even, PageSelection.First(10), PageSelection.Last(10) })
            Assert.Null(s.DescribeMissing(3));
    }

    [Fact]
    public void Many_missing_pieces_are_cut_short()
    {
        string spec = string.Join(",", Enumerable.Range(10, 20));
        string? w = PageSelection.Range(spec).DescribeMissing(3);
        Assert.StartsWith("Pages 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, ... are past", w);
    }

    [Fact]
    public void PrintTo_reports_missing_pages_in_the_result_and_the_audit()
    {
        var sink = new MemoryAuditSink();
        var target = new RecordingTarget();
        PrintResult result = new PrintJob(FakeDocument.Uniform(3, A4Page)).WithRasterizer(new FakeRasterizer())
            .WithPages(PageSelection.Range("1-4, 7")).WithAuditSink(sink).PrintTo(target);
        Assert.Equal(PrintJobStatus.Printed, result.Status);
        Assert.Equal(3, result.PagesPrinted);
        Assert.Equal(new[] { "Pages 4, 7 are past the last page (3) and were not printed." }, result.Warnings);
        Assert.Equal(result.Warnings, Assert.Single(sink.Events).Warnings);
    }

    [Fact]
    public void A_job_with_nothing_to_report_has_no_warnings()
    {
        var sink = new MemoryAuditSink();
        PrintResult result = new PrintJob(FakeDocument.Uniform(3, A4Page)).WithRasterizer(new FakeRasterizer())
            .WithAuditSink(sink).PrintTo(new RecordingTarget());
        Assert.Empty(result.Warnings);
        Assert.Empty(sink.Events[0].Warnings);
        Assert.Empty(new PrintResult().Warnings);
        Assert.Empty(new PrintAuditEvent().Warnings);
    }

    [Fact]
    public void SubmitTo_reports_missing_pages_when_the_page_count_is_known()
    {
        var target = new RecordingDocumentTarget();
        PrintResult counted = new PrintJob(FakeDocument.Uniform(3, A4Page)).WithRasterizer(new FakeRasterizer())
            .WithPages(PageSelection.Range("2-5")).SubmitTo(target);
        Assert.Equal(new[] { "Pages 4-5 are past the last page (3) and were not printed." }, counted.Warnings);

        // Without a rasteriser the page count is not known here; the printer selects the pages itself.
        PrintResult uncounted = new PrintJob(FakePdf()).WithPages(PageSelection.Range("2-5")).SubmitTo(new RecordingDocumentTarget());
        Assert.Empty(uncounted.Warnings);
    }

    [Fact]
    public void A_private_job_keeps_its_page_warning()
    {
        // The warning holds page numbers only, so a private job keeps it too.
        var sink = new MemoryAuditSink();
        PrintResult result = new PrintJob(FakeDocument.Uniform(1, A4Page)).WithRasterizer(new FakeRasterizer()).WithPrivate()
            .WithTitle("Secret").WithPages(PageSelection.Range("2")).WithAuditSink(sink).PrintTo(new RecordingTarget());
        Assert.Equal("Page 2 is past the last page (1) and was not printed.", Assert.Single(result.Warnings));
        Assert.DoesNotContain("Secret", sink.Events[0].Warnings[0]);
    }

    [Fact]
    public void The_file_sink_writes_warnings_in_their_own_column()
    {
        string path = Path.Combine(Path.GetTempPath(), "chuvadi-rc7-audit-" + Guid.NewGuid().ToString("N") + ".log");
        try
        {
            var sink = new FileAuditSink(path);
            sink.Record(new PrintAuditEvent { Route = "Raster" });
            sink.Record(new PrintAuditEvent { Route = "Raster", Warnings = new[] { "a", "b" } });
            sink.Record(new PrintAuditEvent { Route = "Raster", PrinterDefaults = "paper: x", Warnings = new[] { "c" } });
            string[] lines = File.ReadAllLines(path);
            Assert.Equal(13, lines[0].Split('\t').Length);       // unchanged from earlier versions
            string[] two = lines[1].Split('\t');
            Assert.Equal(15, two.Length);
            Assert.Equal("", two[13]);                            // printer defaults column, empty
            Assert.Equal("a; b", two[14]);
            string[] three = lines[2].Split('\t');
            Assert.Equal("paper: x", three[13]);
            Assert.Equal("c", three[14]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_remote_audit_record_carries_warnings_and_omits_none()
    {
        var withWarning = new PrintAuditEvent { JobId = Guid.NewGuid(), Warnings = new[] { "Page 2 is past the last page (1) and was not printed." } };
        AuditRecord record = AuditRecord.From(withWarning);
        Assert.Equal(withWarning.Warnings, record.ToEvent().Warnings);
        Assert.Null(AuditRecord.From(new PrintAuditEvent()).Warnings);
        Assert.Empty(new AuditRecord().ToEvent().Warnings);
    }

    // ------------------------------------------------------------------ P-05: EnsureSuccess

    [Fact]
    public void EnsureSuccess_returns_a_printed_result()
    {
        var printed = PrintResult.Printed(Guid.NewGuid(), 2);
        Assert.Same(printed, printed.EnsureSuccess());
    }

    [Fact]
    public void EnsureSuccess_throws_for_a_failed_result_with_its_error()
    {
        var failed = PrintResult.Failed(Guid.NewGuid(), "The printer is offline.");
        PrintFailedException ex = Assert.Throws<PrintFailedException>(() => failed.EnsureSuccess());
        Assert.Equal("The printer is offline.", ex.Message);
        Assert.Same(failed, ex.Result);
    }

    [Fact]
    public void EnsureSuccess_throws_cancelled_for_a_cancelled_result()
        => Assert.Throws<OperationCanceledException>(() => PrintResult.Cancelled(Guid.NewGuid()).EnsureSuccess());

    [Fact]
    public void EnsureSuccess_throws_for_a_job_that_never_printed()
    {
        var created = new PrintResult();
        PrintFailedException ex = Assert.Throws<PrintFailedException>(() => created.EnsureSuccess());
        Assert.Contains("did not print (status Created)", ex.Message);
        Assert.Throws<ArgumentNullException>(() => new PrintFailedException(null!));
    }

    [Fact]
    public void A_real_failure_comes_through_EnsureSuccess()
    {
        PrintResult result = new PrintJob(FakeDocument.Uniform(1, A4Page)).WithRasterizer(new FakeRasterizer())
            .PrintTo(new RecordingTarget { FailOnImpression = 0 });
        Assert.Equal(PrintJobStatus.Failed, result.Status);
        Assert.Throws<PrintFailedException>(() => result.EnsureSuccess());
    }
}

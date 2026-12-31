using System.Text;
using Chuvadi.Print.Ipp;
using Chuvadi.Print.ManualTests;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0 r6 (D-525, the independent check of r5): the job's user reaches an IPP printer (PR-A), also for a private job
/// (PR-B); rendering options a document target can't apply are warned (PR-C); a selection that picks no page fails
/// rather than reporting Printed (PR-D); and the XPS vector route reports pages past the end too. r7 (D-527, the re-check
/// of r6): the status poll goes out as the job's user (N-1), and PageSelection.None is refused without a page count (N-2).
/// r8 (D-529, Arun's decision): a private job sends no user name to the printer; the audit keeps it.
/// </summary>
public class V1SettingsReachTests
{
    private static readonly PageDimensions A4 = PageDimensions.FromPaper(PaperSize.A4);
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n% Chuvadi r6 test\n%%EOF\n");

    private static FakeIppPrinter PdfPrinter() => new(a => a.Set("document-format-supported", IppValue.MimeMediaType("application/pdf")));

    private static string? SentUser(FakeIppPrinter printer)
        => Assert.Single(printer.PrintJobs).Request.Group(IppTag.OperationAttributes)!["requesting-user-name"]?.Value.AsString();

    private static string? SentJobName(FakeIppPrinter printer)
        => Assert.Single(printer.PrintJobs).Request.Group(IppTag.OperationAttributes)!["job-name"]?.Value.AsString();

    // ------------------------------------------------------------------ PR-A: the job's user

    [Fact]
    public void The_document_route_sends_the_jobs_user()
    {
        using var printer = PdfPrinter();
        using var target = new IppDocumentTarget(printer.Uri, new IppClientOptions { UserName = "service-account" });
        PrintResult r = new PrintJob(Pdf).WithUser("arun").SubmitTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Equal("arun", SentUser(printer));
    }

    [Fact]
    public void The_raster_route_sends_the_jobs_user()
    {
        using var printer = new FakeIppPrinter();
        using var target = new IppPrinterTarget(printer.Uri, new IppClientOptions { UserName = "service-account" }).WithMaxRasterDpi(72);
        PrintResult r = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).WithUser("arun").PrintTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Equal("arun", SentUser(printer));
    }

    [Fact]
    public void Without_a_job_user_the_clients_user_is_sent_or_none()
    {
        using var printer = PdfPrinter();
        using var target = new IppDocumentTarget(printer.Uri, new IppClientOptions { UserName = "desk-7" });
        new PrintJob(Pdf).SubmitTo(target);
        Assert.Equal("desk-7", SentUser(printer));

        using var printer2 = PdfPrinter();
        using var target2 = new IppDocumentTarget(printer2.Uri, new IppClientOptions { UserName = null });
        new PrintJob(Pdf).SubmitTo(target2);
        Assert.Null(SentUser(printer2));
    }

    [Fact]
    public void The_client_takes_a_user_for_one_job()
    {
        using var printer = PdfPrinter();
        using var client = new IppClient(printer.Uri, new IppClientOptions { UserName = "desk-7" });
        client.PrintJobWithReply(new MemoryStream(Pdf), "application/pdf", null, "j", requestingUserName: "arun");
        Assert.Equal("arun", SentUser(printer));
        var ops = printer.PrintJobs[0].Request.Group(IppTag.OperationAttributes)!.Attributes;
        Assert.Single(ops, a => a.Name == "requesting-user-name");
    }

    // ------------------------------------------------------------------ PR-B (D-529, Arun's decision): a private job

    private static bool UserSent(IppMessage request) => request.Group(IppTag.OperationAttributes)!["requesting-user-name"] is not null;

    [Fact]
    public void A_private_job_sends_no_user_but_the_audit_keeps_it()
    {
        using var printer = PdfPrinter();
        printer.JobState = IppJobState.Completed;
        using var target = new IppDocumentTarget(printer.Uri, new IppClientOptions { UserName = "service-account" })
        {
            WaitForCompletion = TimeSpan.FromSeconds(10),
            PollInterval = TimeSpan.FromMilliseconds(20)
        };
        var audit = new MemoryAuditSink();
        PrintResult r = new PrintJob(Pdf).WithTitle("Biopsy report").WithUser("arun").WithPrivate().WithAuditSink(audit).SubmitTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Equal(PrintSettings.PrivateJobName, SentJobName(printer));
        Assert.False(UserSent(Assert.Single(printer.PrintJobs).Request)); // neither "arun" nor the service account
        Assert.NotEmpty(PollUsers(printer));
        Assert.All(PollUsers(printer), u => Assert.Null(u));
        PrintAuditEvent e = Assert.Single(audit.Events);
        Assert.Null(e.DocumentTitle);
        Assert.Equal("arun", e.UserName);
    }

    [Fact]
    public void A_private_raster_job_sends_no_user_either()
    {
        using var printer = new FakeIppPrinter { JobState = IppJobState.Completed };
        using var target = new IppPrinterTarget(printer.Uri, new IppClientOptions { UserName = "service-account" }).WithMaxRasterDpi(72);
        target.WaitForCompletion = TimeSpan.FromSeconds(10);
        target.PollInterval = TimeSpan.FromMilliseconds(20);
        var audit = new MemoryAuditSink();
        PrintResult r = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).WithUser("arun")
                                                                 .WithPrivate().WithAuditSink(audit).PrintTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.False(UserSent(Assert.Single(printer.PrintJobs).Request));
        Assert.All(PollUsers(printer), u => Assert.Null(u));
        Assert.Equal("arun", Assert.Single(audit.Events).UserName);
    }

    [Fact]
    public void A_private_job_without_a_user_sends_none_and_an_ordinary_job_is_unchanged()
    {
        using var printer = PdfPrinter();
        using var target = new IppDocumentTarget(printer.Uri, new IppClientOptions { UserName = "service-account" });
        new PrintJob(Pdf).WithPrivate().SubmitTo(target);
        Assert.False(UserSent(Assert.Single(printer.PrintJobs).Request));

        using var printer2 = PdfPrinter();
        using var target2 = new IppDocumentTarget(printer2.Uri, new IppClientOptions { UserName = "service-account" });
        new PrintJob(Pdf).WithUser("arun").SubmitTo(target2);
        Assert.Equal("arun", SentUser(printer2));
    }

    [Fact]
    public void The_client_sends_no_user_when_asked_for_an_anonymous_job()
    {
        var op = new IppAttributeGroup(IppTag.OperationAttributes);
        op.Add("requesting-user-name", IppValue.Name("service-account"));
        IppClient.SetUser(op, "arun", anonymous: true);
        Assert.Null(op["requesting-user-name"]);
        IppClient.SetUser(op, "arun", anonymous: false);
        Assert.Equal("arun", op["requesting-user-name"]!.Value.AsString());
    }

    // ------------------------------------------------------------------ PR-C: rendering options on a document target

    private const string Why = " is not applied: the document goes to the target as it is, so the printer or its driver renders it.";

    [Fact]
    public void Rendering_options_a_document_target_cant_apply_are_warned()
    {
        using var printer = PdfPrinter();
        using var target = new IppDocumentTarget(printer.Uri);
        PrintJob job = new PrintJob(Pdf).WithColor(ColorMode.Monochrome);
        job.Options.RenderDpiX = 300;
        job.Options.AntiAlias = false;
        job.Options.Monochrome = MonochromeConversion.ErrorDiffusion;
        PrintResult r = job.SubmitTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Equal(new[]
        {
            "The render resolution (RenderDpiX, RenderDpiY)" + Why,
            "Turning anti-aliasing off (AntiAlias)" + Why,
            "The black-and-white conversion ErrorDiffusion (Monochrome)" + Why,
        }, r.WarningDetails.Where(w => w.Code == PrintWarningCode.SettingApproximated).Select(w => w.Message));
    }

    [Fact]
    public void A_changed_threshold_is_warned_for_a_black_and_white_job()
    {
        using var printer = PdfPrinter();
        using var target = new IppDocumentTarget(printer.Uri);
        PrintJob job = new PrintJob(Pdf).WithColor(ColorMode.Monochrome);
        job.Options.MonochromeThreshold = 90;
        job.Options.RenderDpiY = 600;
        PrintResult r = job.SubmitTo(target);
        Assert.Equal(new[] { "The render resolution (RenderDpiX, RenderDpiY)" + Why, "The black-and-white threshold 90 (MonochromeThreshold)" + Why },
                     r.Warnings);
    }

    [Fact]
    public void Defaults_and_monochrome_options_on_a_colour_job_are_not_warned()
    {
        using var printer = PdfPrinter();
        using var target = new IppDocumentTarget(printer.Uri);
        PrintJob job = new PrintJob(Pdf);
        job.Options.Monochrome = MonochromeConversion.OrderedDither;
        job.Options.MonochromeThreshold = 10;
        Assert.Empty(job.SubmitTo(target).WarningDetails);
    }

    [Fact]
    public void The_raster_route_applies_them_so_it_does_not_warn()
    {
        using var printer = new FakeIppPrinter();
        using var target = new IppPrinterTarget(printer.Uri).WithMaxRasterDpi(72);
        PrintJob job = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).WithColor(ColorMode.Monochrome);
        job.Options.AntiAlias = false;
        job.Options.Monochrome = MonochromeConversion.OrderedDither;
        PrintResult r = job.PrintTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.DoesNotContain(r.Warnings, w => w.EndsWith(Why, StringComparison.Ordinal));
    }

    private sealed class ApproximatingTarget : IDocumentTarget
    {
        public string Name => "approximating";
        public void Submit(DocumentSubmission submission, CancellationToken cancellationToken)
        {
            submission.ReportWarning(new PrintWarning(PrintWarningCode.SettingApproximated, "tray 1 used"));
            submission.ReportWarning(new PrintWarning(PrintWarningCode.SettingApproximated, "Turning anti-aliasing off (AntiAlias)" + Why));
        }
    }

    [Fact]
    public void A_targets_own_approximations_are_kept_beside_the_jobs()
    {
        PrintJob job = new PrintJob(Pdf);
        job.Options.AntiAlias = false;
        PrintResult r = job.SubmitTo(new ApproximatingTarget());
        // The job's anti-aliasing warning and the target's tray note; the target's exact repeat is dropped.
        Assert.Equal(new[] { "Turning anti-aliasing off (AntiAlias)" + Why, "tray 1 used" }, r.Warnings);
    }

    [Fact]
    public void The_collector_keeps_different_approximations_and_drops_exact_repeats()
    {
        var c = new PrintWarningCollector();
        c.Add(new PrintWarning(PrintWarningCode.SettingApproximated, "a"));
        c.AddReported(new PrintWarning(PrintWarningCode.SettingApproximated, "b"));
        c.AddReported(new PrintWarning(PrintWarningCode.SettingApproximated, "a"));
        c.AddReported(new PrintWarning(PrintWarningCode.SettingApproximated, "b"));
        c.Add(new PrintWarning(PrintWarningCode.DuplexNotSupported, "job"));
        c.AddReported(new PrintWarning(PrintWarningCode.DuplexNotSupported, "target"));
        Assert.Equal(new[] { "a", "b", "job" }, c.ToArray().Select(w => w.Message));
    }

    // ------------------------------------------------------------------ PR-D: a selection that picks nothing

    [Fact]
    public void A_raster_job_whose_range_is_all_past_the_end_fails_and_sends_nothing()
    {
        using var printer = new FakeIppPrinter();
        using var target = new IppPrinterTarget(printer.Uri).WithMaxRasterDpi(72);
        PrintResult r = new PrintJob(FakeDocument.Uniform(3, A4)).WithRasterizer(new FakeRasterizer())
                                                                 .WithPages(PageSelection.Range("5-9")).PrintTo(target);
        Assert.Equal(PrintJobStatus.Failed, r.Status);
        Assert.Equal("The page selection picks no page of the document (3 pages), so there is nothing to print.", r.Error);
        Assert.Equal("Pages 5-9 are past the last page (3) and were not printed.", Assert.Single(r.WarningDetails).Message);
        Assert.Empty(printer.PrintJobs);
        Assert.Equal(0, r.SheetsPrinted);
    }

    private sealed class CountingTarget : IDocumentTarget
    {
        public int Calls;
        public string Name => "counting";
        public void Submit(DocumentSubmission submission, CancellationToken cancellationToken) => Calls++;
    }

    [Fact]
    public void A_document_job_whose_range_is_all_past_the_end_fails_before_the_target()
    {
        var target = new CountingTarget();
        PrintResult r = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer())
                                                                 .WithPages(PageSelection.Range("2-3")).SubmitTo(target);
        Assert.Equal(PrintJobStatus.Failed, r.Status);
        Assert.Equal("The page selection picks no page of the document (1 page), so there is nothing to print.", r.Error);
        Assert.Equal(PrintWarningCode.PagesMissing, Assert.Single(r.WarningDetails).Code);
        Assert.Equal(0, target.Calls);
    }

    [Fact]
    public void A_range_partly_past_the_end_still_prints_what_exists()
    {
        var target = new CountingTarget();
        PrintResult r = new PrintJob(FakeDocument.Uniform(3, A4)).WithRasterizer(new FakeRasterizer())
                                                                 .WithPages(PageSelection.Range("2-5")).SubmitTo(target);
        Assert.Equal(PrintJobStatus.Printed, r.Status);
        Assert.Equal(1, target.Calls);
        Assert.Equal("Pages 4-5 are past the last page (3) and were not printed.", Assert.Single(r.WarningDetails).Message);
    }

    // ------------------------------------------------------------------ the XPS vector route's missing pages

    [Fact]
    public void The_xps_sheet_plan_reports_pages_past_the_end()
    {
        var pages = new List<VectorPage> { new(595.28, 841.89), new(595.28, 841.89), new(595.28, 841.89) };
        var warnings = new PrintWarningCollector();
        var settings = new PrintSettings { Pages = PageSelection.Range("2-5") };
        XpsSheetSet set = XpsSheetBuilder.BuildCounted(new VectorPageList(pages), settings, PrintTargetCapabilities.Default,
                                                       MarginReference.SheetEdge, false, false, CancellationToken.None, warnings);
        Assert.Equal(2, set.Sheets.Count);
        Assert.Equal("Pages 4-5 are past the last page (3) and were not printed.", Assert.Single(warnings.ToArray()).Message);
        Assert.False(new PrintWarningCollector().AddMissingPages(PageSelection.Range("1-3"), 3));
    }

    // ------------------------------------------------------------------ r7, N-1: the status poll

    private static IEnumerable<string?> PollUsers(FakeIppPrinter printer)
        => printer.Requests.Where(r => r.Request.Operation == IppOperation.GetJobAttributes)
                           .Select(r => r.Request.Group(IppTag.OperationAttributes)!["requesting-user-name"]?.Value.AsString());

    [Fact]
    public void The_document_route_polls_the_job_as_its_user()
    {
        using var printer = PdfPrinter();
        printer.JobState = IppJobState.Completed;
        using var target = new IppDocumentTarget(printer.Uri, new IppClientOptions { UserName = "service-account" })
        {
            WaitForCompletion = TimeSpan.FromSeconds(10),
            PollInterval = TimeSpan.FromMilliseconds(20)
        };
        PrintResult r = new PrintJob(Pdf).WithUser("arun").SubmitTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.NotEmpty(PollUsers(printer));
        Assert.All(PollUsers(printer), u => Assert.Equal("arun", u));
    }

    [Fact]
    public void The_raster_route_polls_the_job_as_its_user()
    {
        using var printer = new FakeIppPrinter { JobState = IppJobState.Completed };
        using var target = new IppPrinterTarget(printer.Uri, new IppClientOptions { UserName = "service-account" }).WithMaxRasterDpi(72);
        target.WaitForCompletion = TimeSpan.FromSeconds(10);
        target.PollInterval = TimeSpan.FromMilliseconds(20);
        PrintResult r = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).WithUser("arun").PrintTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.NotEmpty(PollUsers(printer));
        Assert.All(PollUsers(printer), u => Assert.Equal("arun", u));
    }

    [Fact]
    public void Without_a_job_user_the_poll_goes_as_the_client()
    {
        using var printer = PdfPrinter();
        printer.JobState = IppJobState.Completed;
        using var target = new IppDocumentTarget(printer.Uri, new IppClientOptions { UserName = "desk-7" })
        {
            WaitForCompletion = TimeSpan.FromSeconds(10),
            PollInterval = TimeSpan.FromMilliseconds(20)
        };
        new PrintJob(Pdf).SubmitTo(target);
        Assert.All(PollUsers(printer), u => Assert.Equal("desk-7", u));
        Assert.NotEmpty(PollUsers(printer));
    }

    // ------------------------------------------------------------------ r7, N-2: PageSelection.None

    [Fact]
    public void None_is_refused_on_a_document_target_without_a_page_count()
    {
        using var printer = PdfPrinter();
        using var target = new IppDocumentTarget(printer.Uri);
        PrintResult r = new PrintJob(Pdf).WithPages(PageSelection.None).SubmitTo(target);
        Assert.Equal(PrintJobStatus.Failed, r.Status);
        Assert.Equal("The page selection picks no page (PageSelection.None), so there is nothing to print.", r.Error);
        Assert.Empty(printer.PrintJobs);
        Assert.Empty(r.WarningDetails);

        var counting = new CountingTarget();
        Assert.Equal(PrintJobStatus.Failed, new PrintJob(Pdf).WithPages(PageSelection.None).SubmitTo(counting).Status);
        Assert.Equal(0, counting.Calls);
    }

    [Fact]
    public void Other_selections_without_a_page_count_still_go_to_the_printer()
    {
        using var printer = PdfPrinter();
        using var target = new IppDocumentTarget(printer.Uri);
        PrintResult r = new PrintJob(Pdf).WithPages(PageSelection.Range("2-3")).SubmitTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Single(printer.PrintJobs);
    }

    [Fact]
    public void The_ipp_ticket_never_sends_none_as_all_pages()
    {
        var approximations = new List<string>();
        var ex = Assert.Throws<InvalidOperationException>(() => IppJobTicket.Build(
            new PrintSettings { Pages = PageSelection.None }, new IppPrinterCapabilities(new IppAttributeGroup(IppTag.PrinterAttributes)),
            new IppJobOptions(), documentMode: true, printerMakesCopies: true, null, null, approximations));
        Assert.Equal("The page selection selects no pages.", ex.Message);
        Assert.Empty(approximations);
    }
}

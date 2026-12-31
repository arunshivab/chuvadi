using System.Text;
using Chuvadi.Print.Ipp;
using Chuvadi.Print.ManualTests;
using Chuvadi.Print.Remote;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0 r5 (D-520, Auditor 2's stage 8): what the printer ignored is reported (IPP-01); a tray, media type or quality it
/// doesn't list is left out and reported, and refused with Strict (IPP-02); the pages agree with the sides the ticket
/// sends (IPP-04); and the hub's job record keeps the job's warnings (RM-01).
/// </summary>
public class V1IppAuditTests
{
    private static readonly PageDimensions A4 = PageDimensions.FromPaper(PaperSize.A4);
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n% Chuvadi r5 test\n%%EOF\n");

    private static FakeIppPrinter PdfPrinter(Action<IppAttributeGroup>? more = null) => new(a =>
    {
        a.Set("document-format-supported", IppValue.MimeMediaType("application/pdf"));
        more?.Invoke(a);
    });

    private static IppAttributeGroup JobGroup(FakeIppPrinter printer) => Assert.Single(printer.PrintJobs).Request.Group(IppTag.JobAttributes)!;

    // ------------------------------------------------------------------ IPP-01

    [Fact]
    public void Attributes_the_printer_says_it_ignored_are_reported()
    {
        using var printer = PdfPrinter();
        printer.IgnoreInNextJob.Add("print-quality");
        using var target = new IppDocumentTarget(printer.Uri) { JobOptions = new IppJobOptions { Quality = IppPrintQuality.Normal } };
        var audit = new MemoryAuditSink();
        PrintResult r = new PrintJob(Pdf).WithAuditSink(audit).SubmitTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Contains("the printer ignored or substituted print-quality", target.LastApproximations);
        PrintWarning w = Assert.Single(r.WarningDetails);
        Assert.Equal(PrintWarningCode.SettingApproximated, w.Code);
        Assert.Equal("The IPP printer takes this differently from what was asked: the printer ignored or substituted print-quality.", w.Message);
        Assert.Equal(r.Warnings, Assert.Single(audit.Events).Warnings);
    }

    [Fact]
    public void The_raster_route_reports_what_the_printer_ignored_too()
    {
        using var printer = new FakeIppPrinter();
        printer.IgnoreInNextJob.Add("sides");
        using var target = new IppPrinterTarget(printer.Uri).WithMaxRasterDpi(72);
        PrintResult r = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).PrintTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Contains("the printer ignored or substituted sides", target.LastApproximations);
        Assert.Contains(r.WarningDetails, w => w.Code == PrintWarningCode.SettingApproximated
            && w.Message.EndsWith("the printer ignored or substituted sides.", StringComparison.Ordinal));
    }

    [Fact]
    public void The_client_returns_the_printers_whole_answer()
    {
        using var printer = PdfPrinter();
        using var client = new IppClient(printer.Uri);
        var job = new IppAttributeGroup(IppTag.JobAttributes);
        job.Add("print-quality", IppValue.Enum(5));
        job.Add("copies", IppValue.Integer(1));
        printer.IgnoreInNextJob.Add("print-quality");
        IppJobReply reply = client.PrintJobWithReply(new MemoryStream(Pdf), "application/pdf", job);
        Assert.True(reply.JobId > 0);
        Assert.Equal((IppStatusCode)1, reply.Status);
        Assert.Equal("print-quality", Assert.Single(reply.UnsupportedAttributes).Name);

        IppJobReply plain = client.PrintJobWithReply(new MemoryStream(Pdf), "application/pdf", job);
        Assert.Equal(IppStatusCode.SuccessfulOk, plain.Status);
        Assert.Empty(plain.UnsupportedAttributes);
        Assert.True(client.PrintJob(new MemoryStream(Pdf), "application/pdf", job) > plain.JobId);
    }

    // ------------------------------------------------------------------ IPP-02

    [Theory]
    [InlineData("tray-2", null, null, "media-source tray-2 is not listed by the printer; its default is used")]
    [InlineData(null, "transparency", null, "media-type transparency is not listed by the printer; its default is used")]
    public void An_unlisted_tray_or_media_type_is_left_out_and_reported(string? tray, string? type, string? unused, string note)
    {
        _ = unused;
        using var printer = PdfPrinter();
        using var target = new IppDocumentTarget(printer.Uri) { JobOptions = new IppJobOptions { MediaSource = tray, MediaType = type } };
        PrintResult r = new PrintJob(Pdf).SubmitTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Equal(new[] { note }, target.LastApproximations);
        Assert.Equal(PrintWarningCode.SettingApproximated, Assert.Single(r.WarningDetails).Code);
        IppAttributeGroup job = JobGroup(printer);
        IppCollection? col = job["media-col"]?.Value.AsCollection();
        Assert.Null(col?["media-source"]);
        Assert.Null(col?["media-type"]);
    }

    [Fact]
    public void An_unlisted_quality_is_left_out_and_reported_and_a_listed_one_is_sent()
    {
        using var printer = PdfPrinter(a => a.Set("print-quality-supported", IppValue.Enum(4)));
        using var target = new IppDocumentTarget(printer.Uri) { JobOptions = new IppJobOptions { Quality = IppPrintQuality.High } };
        PrintResult r = new PrintJob(Pdf).SubmitTo(target);
        Assert.Equal(new[] { "print-quality high (5) is not listed by the printer; its default is used" }, target.LastApproximations);
        Assert.Null(JobGroup(printer)["print-quality"]);
        Assert.Single(r.WarningDetails);

        using var printer2 = PdfPrinter();
        using var target2 = new IppDocumentTarget(printer2.Uri) { JobOptions = new IppJobOptions { Quality = IppPrintQuality.High, MediaSource = "tray-1", MediaType = "labels" } };
        PrintResult ok = new PrintJob(Pdf).SubmitTo(target2);
        Assert.Empty(target2.LastApproximations);
        Assert.Empty(ok.WarningDetails);
        IppAttributeGroup job = JobGroup(printer2);
        Assert.Equal(5, job["print-quality"]!.Value.AsInteger());
        Assert.Equal("tray-1", job["media-col"]!.Value.AsCollection()["media-source"]!.Value.AsString());
        Assert.Equal("labels", job["media-col"]!.Value.AsCollection()["media-type"]!.Value.AsString());
    }

    [Fact]
    public void A_printer_without_the_lists_gets_the_options_as_asked()
    {
        using var printer = PdfPrinter(a => { a.Remove("media-source-supported"); a.Remove("print-quality-supported"); });
        using var target = new IppDocumentTarget(printer.Uri) { JobOptions = new IppJobOptions { Quality = IppPrintQuality.Draft, MediaSource = "tray-9" } };
        new PrintJob(Pdf).SubmitTo(target);
        Assert.Empty(target.LastApproximations);
        Assert.Equal(3, JobGroup(printer)["print-quality"]!.Value.AsInteger());
    }

    [Fact]
    public void Strict_refuses_an_unlisted_tray_before_anything_is_sent()
    {
        using var printer = PdfPrinter();
        using var target = new IppDocumentTarget(printer.Uri) { JobOptions = new IppJobOptions { Strict = true, MediaSource = "tray-2" } };
        PrintResult r = new PrintJob(Pdf).SubmitTo(target);
        Assert.Equal(PrintJobStatus.Failed, r.Status);
        Assert.Contains("media-source tray-2 is not listed by the printer", r.Error);
        Assert.Empty(printer.PrintJobs);
    }

    // ------------------------------------------------------------------ IPP-04

    private static IReadOnlyList<(PwgPageHeader Header, byte[] Pixels)> Pages(FakeIppPrinter printer)
        => new PwgRasterReader(new MemoryStream(Assert.Single(printer.PrintJobs).Document)).ReadAll();

    [Fact]
    public void Short_edge_on_a_long_edge_only_printer_is_planned_and_sent_one_sided()
    {
        using var printer = new FakeIppPrinter(a =>
        {
            a.Set("sides-supported", IppValue.Keyword("one-sided"), IppValue.Keyword("two-sided-long-edge"));
            a.Set("pwg-raster-document-sheet-back", IppValue.Keyword("rotated"));
        });
        using var target = new IppPrinterTarget(printer.Uri).WithMaxRasterDpi(72);
        PrintResult r = new PrintJob(FakeDocument.Uniform(3, A4)).WithRasterizer(new FakeRasterizer()).WithDuplex(Duplex.Horizontal).PrintTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Equal("one-sided", JobGroup(printer)["sides"]!.Value.AsString());
        var pages = Pages(printer);
        Assert.Equal(3, pages.Count); // no blank back inserted
        Assert.All(pages, p => Assert.False(p.Header.Duplex));
        Assert.All(pages, p => Assert.Equal((1, 1), (p.Header.CrossFeedTransform, p.Header.FeedTransform)));
        Assert.Equal(PrintWarning.DuplexNotSupported(Duplex.Horizontal).Message,
                     Assert.Single(r.WarningDetails, w => w.Code == PrintWarningCode.DuplexNotSupported).Message);
        Assert.Equal(3, r.SheetsPrinted);
    }

    [Fact]
    public void A_printer_that_lists_no_sides_gets_two_sided_as_asked_with_matching_pages()
    {
        using var printer = new FakeIppPrinter(a =>
        {
            a.Remove("sides-supported");
            a.Set("pwg-raster-document-sheet-back", IppValue.Keyword("rotated"));
        });
        using var target = new IppPrinterTarget(printer.Uri).WithMaxRasterDpi(72);
        PrintResult r = new PrintJob(FakeDocument.Uniform(2, A4)).WithRasterizer(new FakeRasterizer()).WithDuplex(Duplex.Vertical).PrintTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Equal("two-sided-long-edge", JobGroup(printer)["sides"]!.Value.AsString());
        var pages = Pages(printer);
        Assert.Equal(2, pages.Count);
        Assert.All(pages, p => Assert.True(p.Header.Duplex && !p.Header.Tumble));
        Assert.Equal((1, 1), (pages[0].Header.CrossFeedTransform, pages[0].Header.FeedTransform));
        Assert.Equal((-1, -1), (pages[1].Header.CrossFeedTransform, pages[1].Header.FeedTransform));
        Assert.DoesNotContain(r.WarningDetails, w => w.Code == PrintWarningCode.DuplexNotSupported);
    }

    [Fact]
    public void The_page_headers_carry_the_quality_and_media_type_actually_sent()
    {
        using var printer = new FakeIppPrinter(a => a.Set("print-quality-supported", IppValue.Enum(4)));
        using var target = new IppPrinterTarget(printer.Uri).WithMaxRasterDpi(72);
        target.JobOptions = new IppJobOptions { Quality = IppPrintQuality.High, MediaType = "labels" };
        new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).PrintTo(target);
        PwgPageHeader h = Assert.Single(Pages(printer)).Header;
        Assert.Equal(0, h.PrintQuality);      // high was not listed, so not sent
        Assert.Equal("labels", h.MediaType);  // listed, so sent
    }

    [Theory]
    [InlineData("two-sided-long-edge", true, false)]
    [InlineData("two-sided-short-edge", true, true)]
    [InlineData("one-sided", false, false)]
    public void Sides_sent_decide_the_header(string sides, bool duplex, bool tumble)
    {
        var ticket = new IppAttributeGroup(IppTag.JobAttributes);
        ticket.Add("sides", IppValue.Keyword(sides));
        Assert.Equal((duplex, tumble), IppPrinterTarget.SentSides(ticket, new PrintSettings { Duplex = Duplex.Vertical }));
        var none = new IppAttributeGroup(IppTag.JobAttributes);
        Assert.Equal((true, true), IppPrinterTarget.SentSides(none, new PrintSettings { Duplex = Duplex.Horizontal }));
    }

    // ------------------------------------------------------------------ RM-01

    [Fact]
    public async Task The_hubs_job_record_keeps_the_jobs_warnings()
    {
        using var rig = new RemoteRig();
        PrintJob job = new PrintJob(FakeDocument.Uniform(2, A4)).WithPages(PageSelection.Range("1-3"));
        StoredJob queued = rig.Hub.Submit(RemoteRig.AgentId, RemoteRig.PrinterName, job);
        Assert.Null(rig.Hub.GetJob(queued.JobId)!.Warnings);
        await rig.NewAgent().RunOnceAsync();
        StoredJob done = rig.Hub.GetJob(queued.JobId)!;
        Assert.Equal(HubJobState.Printed, done.State);
        Assert.Equal(new[] { "PagesMissing" }, done.WarningCodes);
        Assert.Equal(rig.HubAudit.Events.Last(e => e.JobId == queued.JobId).Warnings, done.Warnings);
        StoredJob copy = done.Clone();
        copy.Warnings![0] = "changed";
        Assert.NotEqual("changed", rig.Hub.GetJob(queued.JobId)!.Warnings![0]);
    }
}

using System.Text;
using Chuvadi.Print.Ipp;
using Chuvadi.Print.ManualTests;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0 (D-516, I1): the IPP job ticket's approximations reach <see cref="PrintResult.WarningDetails"/> and the audit, not only
/// <c>LastApproximations</c>; a target's warning whose code the job already raised is not reported twice.
/// </summary>
public class V1IppWarningTests
{
    private static readonly PageDimensions A4 = PageDimensions.FromPaper(PaperSize.A4);
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n% Chuvadi 1.1 test\n%%EOF\n");

    private static FakeIppPrinter OneSidedGrey(bool acceptsPdf = false) => new(a =>
    {
        a.Set("sides-supported", IppValue.Keyword("one-sided"));
        a.Set("print-color-mode-supported", IppValue.Keyword("monochrome"));
        if (acceptsPdf) a.Set("document-format-supported", IppValue.MimeMediaType("application/pdf"));
    });

    [Fact]
    public void A_document_sent_as_is_reports_the_printers_approximations()
    {
        using var printer = OneSidedGrey(acceptsPdf: true);
        using var target = new IppDocumentTarget(printer.Uri);
        var sink = new MemoryAuditSink();
        PrintResult r = new PrintJob(Pdf).WithDuplex(Duplex.Vertical).WithColor(ColorMode.Color)
                                         .WithAlignment(ContentAlignment.TopLeft).WithAuditSink(sink).SubmitTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);

        Assert.Contains(r.WarningDetails, w => w.Code == PrintWarningCode.DuplexNotSupported
            && w.Message == "The IPP printer takes this differently from what was asked: sides two-sided-long-edge not supported; printing one-sided.");
        Assert.Contains(r.WarningDetails, w => w.Code == PrintWarningCode.ColorNotSupported);
        PrintWarning alignment = Assert.Single(r.WarningDetails, w => w.Message.Contains("alignment"));
        Assert.Equal(PrintWarningCode.SettingApproximated, alignment.Code);
        Assert.Equal(PrintWarningSeverity.Approximation, alignment.Severity);
        // Every ticket note is reported, in order, and the audit holds the same list.
        Assert.Equal(target.LastApproximations.Count, r.WarningDetails.Count);
        Assert.Equal(r.Warnings, Assert.Single(sink.Events).Warnings);
        Assert.Equal(r.WarningDetails, sink.Events[0].WarningDetails);
    }

    [Fact]
    public void A_raster_job_reports_one_sided_and_grey_once_and_keeps_the_jobs_own_words()
    {
        using var printer = OneSidedGrey();
        using var target = new IppPrinterTarget(printer.Uri).WithMaxRasterDpi(72);
        PrintResult r = new PrintJob(FakeDocument.Uniform(3, A4)).WithRasterizer(new FakeRasterizer())
                                                                 .WithDuplex(Duplex.Vertical).WithColor(ColorMode.Color).PrintTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Contains(target.LastApproximations, a => a.StartsWith("sides two-sided-long-edge"));
        Assert.Equal(PrintWarning.DuplexNotSupported(Duplex.Vertical).Message,
                     Assert.Single(r.WarningDetails, w => w.Code == PrintWarningCode.DuplexNotSupported).Message);
        Assert.Equal(PrintWarning.ColorNotSupported().Message,
                     Assert.Single(r.WarningDetails, w => w.Code == PrintWarningCode.ColorNotSupported).Message);
    }

    [Fact]
    public void A_raster_target_reports_its_other_notes_too()
    {
        using var printer = new FakeIppPrinter(a => a.Set("media-supported", IppValue.Keyword("na_letter_8.5x11in")));
        using var target = new IppPrinterTarget(printer.Uri).WithMaxRasterDpi(72);
        PrintResult r = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).WithPaper(PaperSize.A4).PrintTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        string note = Assert.Single(target.LastApproximations, a => a.StartsWith("media "));
        PrintWarning w = Assert.Single(r.WarningDetails, x => x.Code == PrintWarningCode.SettingApproximated);
        Assert.Equal("The IPP printer takes this differently from what was asked: " + note + ".", w.Message);
    }

    private sealed class RepeatingDocumentTarget : IDocumentTarget
    {
        public string Name => "repeating";
        public void Submit(DocumentSubmission submission, CancellationToken cancellationToken)
        {
            submission.ReportWarning(new PrintWarning(PrintWarningCode.PagesMissing, "the target's copy"));
            submission.ReportWarning(new PrintWarning(PrintWarningCode.SettingApproximated, "tray 1 used"));
        }
    }

    [Fact]
    public void A_document_targets_repeat_of_a_job_code_is_left_out()
    {
        PrintResult r = new PrintJob(FakeDocument.Uniform(2, A4)).WithRasterizer(new FakeRasterizer())
                                                                 .WithPages(PageSelection.Range("1-3")).SubmitTo(new RepeatingDocumentTarget());
        Assert.Equal(new[] { PrintWarningCode.PagesMissing, PrintWarningCode.SettingApproximated }, r.WarningDetails.Select(w => w.Code));
        Assert.NotEqual("the target's copy", r.Warnings[0]);
    }

    [Fact]
    public void A_printer_that_takes_everything_adds_no_warning()
    {
        using var printer = new FakeIppPrinter();
        using var target = new IppPrinterTarget(printer.Uri).WithMaxRasterDpi(72);
        PrintResult r = new PrintJob(FakeDocument.Uniform(2, A4)).WithRasterizer(new FakeRasterizer())
                                                                 .WithDuplex(Duplex.Vertical).PrintTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Empty(target.LastApproximations);
        Assert.Empty(r.WarningDetails);
    }

    [Theory]
    [InlineData("sides two-sided-short-edge not supported; printing one-sided", PrintWarningCode.DuplexNotSupported)]
    [InlineData("sides one-sided not supported; printing one-sided", PrintWarningCode.SettingApproximated)]
    [InlineData("print-color-mode color not supported; using monochrome", PrintWarningCode.ColorNotSupported)]
    [InlineData("print-color-mode bi-level not supported; using monochrome", PrintWarningCode.SettingApproximated)]
    [InlineData("print-scaling fill not supported by the printer", PrintWarningCode.SettingApproximated)]
    [InlineData("margins are chosen by the printer", PrintWarningCode.SettingApproximated)]
    public void Ticket_notes_keep_the_jobs_codes_only_for_two_sided_and_colour(string note, PrintWarningCode code)
        => Assert.Equal(code, IppApproximations.ToWarning(note).Code);

    private sealed class ReportingTarget : IPrintTarget
    {
        public string Name => "reporting";
        public PrintTargetCapabilities GetCapabilities(PrintSettings settings) => new() { DpiX = 36, DpiY = 36, SupportsDuplex = false };
        public void StartJob(PrintJobContext context)
        {
            Assert.Throws<ArgumentNullException>(() => context.ReportWarning(null!));
            context.ReportWarning(new PrintWarning(PrintWarningCode.DuplexNotSupported, "the target's own words"));
            context.ReportWarning(new PrintWarning(PrintWarningCode.SettingApproximated, "tray 2 is empty; tray 1 used"));
            Assert.Equal(2, context.ReportedWarnings.Count);
        }
        public void PrintPage(PrintedPage page) { }
        public void EndJob() { }
        public void AbortJob(Exception? reason) { }
    }

    [Fact]
    public void A_raster_targets_warnings_follow_the_jobs_own_without_repeating_a_code()
    {
        var sink = new MemoryAuditSink();
        PrintResult r = new PrintJob(FakeDocument.Uniform(2, A4)).WithRasterizer(new FakeRasterizer()).WithDuplex(Duplex.Vertical)
                                                                 .WithAuditSink(sink).PrintTo(new ReportingTarget());
        Assert.Equal(new[] { PrintWarningCode.DuplexNotSupported, PrintWarningCode.SettingApproximated }, r.WarningDetails.Select(w => w.Code));
        Assert.Equal(PrintWarning.DuplexNotSupported(Duplex.Vertical).Message, r.Warnings[0]);
        Assert.Equal("tray 2 is empty; tray 1 used", r.Warnings[1]);
        Assert.Equal(r.WarningDetails, Assert.Single(sink.Events).WarningDetails);
    }

    [Fact]
    public void The_collector_drops_a_reported_code_the_job_already_holds()
    {
        var c = new PrintWarningCollector();
        c.Add(PrintWarning.ColorNotSupported());
        c.AddReported(new PrintWarning(PrintWarningCode.ColorNotSupported, "again"));
        c.AddReported(new PrintWarning(PrintWarningCode.SettingApproximated, "a"));
        c.AddReported(new PrintWarning(PrintWarningCode.SettingApproximated, "b"));
        Assert.Equal(new[] { "Colour was asked for, but the printer prints grey only, so the job was printed in grey.", "a", "b" },
                     c.ToArray().Select(w => w.Message));
        Assert.Throws<ArgumentNullException>(() => c.AddReported(null!));
    }
}

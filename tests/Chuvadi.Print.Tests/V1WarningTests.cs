using System.Reflection;
using Chuvadi.Print.ManualTests;
using Chuvadi.Print.Remote;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0, D-514 (Auditor 2's PR-01 to PR-06): what the job could not do is reported with a stable code; two-sided printing on
/// a one-sided target is planned one-sided; the spool envelope carries the options that change the printed page; and a page
/// source's notes reach the result and the audit.
/// </summary>
public class V1WarningTests
{
    private static readonly PageDimensions A4 = PageDimensions.FromPaper(PaperSize.A4);
    private static readonly PageDimensions Letter = new(612, 792);

    /// <summary>The A4 size most PDF producers write: rounded up past A4 paper by a few thousandths of a point.</summary>
    private static readonly PageDimensions RoundedA4 = new(595.28, 841.89);

    private static PrintTargetCapabilities Caps(bool duplex = true, bool color = true, Margins? hard = null)
        => new() { DpiX = 36, DpiY = 36, SupportsDuplex = duplex, SupportsColor = color, HardMargins = hard ?? Margins.None };

    private static (PrintResult Result, RecordingTarget Target, PrintAuditEvent Audit) Print(PrintJob job, PrintTargetCapabilities caps, IPageRasterizer? rasterizer = null)
    {
        var target = new RecordingTarget { Capabilities = caps };
        var audit = new MemoryAuditSink();
        PrintResult result = job.WithRasterizer(rasterizer ?? new FakeRasterizer()).WithAuditSink(audit).PrintTo(target);
        Assert.True(result.Status == PrintJobStatus.Printed, result.Error);
        return (result, target, Assert.Single(audit.Events));
    }

    private static void SameInBoth(PrintResult result, PrintAuditEvent audit)
    {
        Assert.Equal(result.WarningDetails.Select(w => w.Message), result.Warnings);
        Assert.Equal(result.Warnings, audit.Warnings);
        Assert.Equal(result.WarningDetails, audit.WarningDetails);
    }

    // ------------------------------------------------------------------ PR-01: cut-off pages

    [Fact]
    public void A_letter_page_at_actual_size_on_A4_is_reported_cut_off_with_its_pages_and_amount()
    {
        byte[] doc = FakeDocument.Create(Letter, A4, Letter);
        var (result, _, audit) = Print(new PrintJob(doc).WithPaper(PaperSize.A4).WithMargins(Margins.None)
                                                        .WithScale(ScaleMode.ActualSize).WithCopies(2, collate: true), Caps());
        PrintWarning w = Assert.Single(result.WarningDetails);
        Assert.Equal(PrintWarningCode.PageClipped, w.Code);
        Assert.Equal(PrintWarningSeverity.ContentLoss, w.Severity);
        Assert.Equal(new[] { 1, 3 }, w.Pages);
        // 612 pt centred on 595.28 pt: 8.4 pt past each side.
        Assert.Equal("Pages 1 and 3 extend past the printable area and are cut off, by up to 8.4 pt at an edge; "
                     + "choose a scale that fits (ShrinkToFit or FitToPage) or smaller margins.", w.Message);
        SameInBoth(result, audit);
    }

    [Fact]
    public void Hard_margins_cut_off_an_actual_size_page_and_shrink_to_fit_does_not()
    {
        var hard = Caps(hard: Margins.Uniform(18));
        var cut = Print(new PrintJob(FakeDocument.Uniform(1, A4)).WithPaper(PaperSize.A4).WithMargins(Margins.None).WithScale(ScaleMode.ActualSize), hard);
        Assert.Equal("Page 1 extends past the printable area and is cut off, by up to 18 pt at an edge; "
                     + "choose a scale that fits (ShrinkToFit or FitToPage) or smaller margins.", Assert.Single(cut.Result.Warnings));
        var fits = Print(new PrintJob(FakeDocument.Uniform(1, A4)).WithPaper(PaperSize.A4).WithMargins(Margins.None).WithScale(ScaleMode.ShrinkToFit), hard);
        Assert.Empty(fits.Result.WarningDetails);
    }

    [Fact]
    public void A_page_only_rounded_past_its_paper_is_not_reported()
    {
        var (result, target, _) = Print(new PrintJob(FakeDocument.Uniform(2, RoundedA4)).WithPaper(PaperSize.A4)
                                             .WithMargins(Margins.None).WithScale(ScaleMode.ActualSize), Caps());
        Assert.True(target.Pages[0].Placement!.IsClipped, "IsClipped itself stays strict");
        Assert.Empty(result.WarningDetails);
        Assert.Empty(result.Warnings);
    }

    // ------------------------------------------------------------------ PR-02: two-sided on a one-sided target

    [Fact]
    public void Two_sided_on_a_one_sided_target_is_planned_one_sided_and_reported()
    {
        PrintJob Job() => new PrintJob(FakeDocument.Uniform(3, A4)).WithDuplex(Duplex.Vertical).WithCopies(2, collate: true)
                                                                    .WithCopyHandling(CopyHandling.Software);
        var simplex = Print(Job(), Caps(duplex: false));
        Assert.DoesNotContain(simplex.Target.Pages, p => p.Impression.IsBackSide || p.Impression.IsBlank);
        Assert.Equal(6, simplex.Result.SheetsPrinted);
        Assert.Equal(6, simplex.Result.ImpressionsPrinted);
        PrintWarning w = Assert.Single(simplex.Result.WarningDetails);
        Assert.Equal(PrintWarningCode.DuplexNotSupported, w.Code);
        Assert.Equal(PrintWarningSeverity.Approximation, w.Severity);
        Assert.Empty(w.Pages);
        Assert.Equal("Two-sided printing (Vertical) was asked for, but the printer prints one side only, so the job was printed one-sided.", w.Message);
        SameInBoth(simplex.Result, simplex.Audit);
        // The target still sees what was asked, so a strict target can refuse it.
        Assert.Equal(Duplex.Vertical, simplex.Target.Context!.Settings.Duplex);
        Assert.False(simplex.Target.Context.Plan.IsDuplex);

        var duplex = Print(Job(), Caps(duplex: true));
        Assert.Contains(duplex.Target.Pages, p => p.Impression.IsBackSide);
        Assert.Equal(4, duplex.Result.SheetsPrinted);
        Assert.Empty(duplex.Result.WarningDetails);
    }

    [Fact]
    public void Uncollated_copies_on_a_one_sided_target_keep_page_order()
    {
        var r = Print(new PrintJob(FakeDocument.Uniform(3, A4)).WithDuplex(Duplex.Horizontal).WithCopies(2, collate: false)
                                                               .WithCopyHandling(CopyHandling.Software), Caps(duplex: false));
        Assert.Equal("caps,start,page1,page1,page2,page2,page3,page3,end", string.Join(",", r.Target.Events));
    }

    [Fact]
    public void Plan_goes_one_sided_only_for_capabilities_given()
    {
        PrintJob job = new PrintJob(FakeDocument.Uniform(3, A4)).WithDuplex(Duplex.Vertical).WithRasterizer(new FakeRasterizer());
        Assert.True(job.Plan().IsDuplex);
        Assert.True(job.Plan(Caps(duplex: true)).IsDuplex);
        Assert.False(job.Plan(Caps(duplex: false)).IsDuplex);
    }

    // ------------------------------------------------------------------ PR-06: colour on a grey target

    [Fact]
    public void Colour_on_a_grey_target_is_reported_and_grey_or_printer_default_is_not()
    {
        var grey = Print(new PrintJob(FakeDocument.Uniform(1, A4)).WithColor(ColorMode.Color), Caps(color: false));
        Assert.Equal(RasterPixelFormat.Gray8, grey.Target.Context!.OutputPixelFormat);
        PrintWarning w = Assert.Single(grey.Result.WarningDetails);
        Assert.Equal(PrintWarningCode.ColorNotSupported, w.Code);
        Assert.Equal("Colour was asked for, but the printer prints grey only, so the job was printed in grey.", w.Message);

        Assert.Empty(Print(new PrintJob(FakeDocument.Uniform(1, A4)).WithColor(ColorMode.Grayscale), Caps(color: false)).Result.WarningDetails);
        Assert.Empty(Print(new PrintJob(FakeDocument.Uniform(1, A4)).WithColor(ColorMode.Color), Caps(color: true)).Result.WarningDetails);
        var mono = new PrintTargetCapabilities { DpiX = 36, DpiY = 36, SupportsColor = false, DefaultColor = ColorMode.Grayscale };
        Assert.Empty(Print(new PrintJob(FakeDocument.Uniform(1, A4)).WithPrinterDefaults(PrinterDefault.Color), mono).Result.WarningDetails);
    }

    [Fact]
    public void Warnings_keep_their_order_job_level_then_cut_off_pages_then_page_notes()
    {
        var notes = new NotingRasterizer(p => p == 2
            ? new[] { new PrintWarning(PrintWarningCode.ContentLeftOut, "an image could not be decoded and was left out") }
            : new[] { new PrintWarning(PrintWarningCode.ContentApproximated, "CMYK colours converted to sRGB") });
        var r = Print(new PrintJob(FakeDocument.Create(A4, Letter, A4)).WithPages(PageSelection.Range("1-4")).WithPaper(PaperSize.A4)
                          .WithScale(ScaleMode.ActualSize).WithMargins(Margins.None).WithDuplex(Duplex.Vertical).WithColor(ColorMode.Color),
                      Caps(duplex: false, color: false), notes);
        Assert.Equal(new[]
        {
            PrintWarningCode.PagesMissing, PrintWarningCode.DuplexNotSupported, PrintWarningCode.ColorNotSupported,
            PrintWarningCode.PageClipped, PrintWarningCode.ContentApproximated, PrintWarningCode.ContentLeftOut
        }, r.Result.WarningDetails.Select(w => w.Code));
        Assert.Equal("Pages 1 and 3: CMYK colours converted to sRGB", r.Result.Warnings[4]);
        Assert.Equal(new[] { 1, 3 }, r.Result.WarningDetails[4].Pages);
        Assert.Equal("Page 2: an image could not be decoded and was left out", r.Result.Warnings[5]);
        Assert.Equal(PrintWarningSeverity.ContentLoss, r.Result.WarningDetails[5].Severity);
        SameInBoth(r.Result, r.Audit);
    }

    /// <summary>The fake rasteriser, with notes per page (PR-04's raster half).</summary>
    private sealed class NotingRasterizer : IPageRasterizer
    {
        private readonly FakeRasterizer _inner = new();
        private readonly Func<int, PrintWarning[]> _notes;
        public NotingRasterizer(Func<int, PrintWarning[]> notes) => _notes = notes;
        public IRasterDocument Open(ReadOnlyMemory<byte> document) => new Doc(_inner.Open(document), _notes);

        private sealed class Doc : IRasterDocument
        {
            private readonly IRasterDocument _inner;
            private readonly Func<int, PrintWarning[]> _notes;
            public Doc(IRasterDocument inner, Func<int, PrintWarning[]> notes) { _inner = inner; _notes = notes; }
            public int PageCount => _inner.PageCount;
            public PageDimensions GetPageSize(int pageNumber) => _inner.GetPageSize(pageNumber);
            public RasterPage Render(int pageNumber, RasterRequest request, CancellationToken cancellationToken) => _inner.Render(pageNumber, request, cancellationToken);
            public IReadOnlyList<PrintWarning> GetPageWarnings(int pageNumber) => _notes(pageNumber);
            public void Dispose() => _inner.Dispose();
        }
    }

    // ------------------------------------------------------------------ the warning types

    [Fact]
    public void A_warning_checks_its_arguments_and_names_many_pages_briefly()
    {
        Assert.Throws<ArgumentNullException>(() => new PrintWarning(PrintWarningCode.PageClipped, null!));
        Assert.Throws<ArgumentException>(() => new PrintWarning(PrintWarningCode.PageClipped, ""));
        Assert.Throws<ArgumentException>(() => new PrintWarning((PrintWarningCode)99, "x"));
        Assert.Throws<ArgumentException>(() => new PrintWarning(PrintWarningCode.PageClipped, "x", new[] { 0 }));
        var pages = new List<int> { 5 };
        var w = new PrintWarning(PrintWarningCode.ContentApproximated, "note", pages);
        pages.Add(6);
        Assert.Equal(new[] { 5 }, w.Pages);
        Assert.Equal("note", w.ToString());

        var c = new PrintWarningCollector();
        for (int p = 1; p <= 25; p++) c.AddPageNote(p, new PrintWarning(PrintWarningCode.ContentApproximated, "n", new[] { 99 }));
        PrintWarning folded = Assert.Single(c.ToArray());
        Assert.Equal(25, folded.Pages.Count);
        Assert.Equal("Pages 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20 and 5 more: n", folded.Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => c.AddPageNote(0, w));
        Assert.Throws<ArgumentNullException>(() => c.Add(null!));
    }

    [Fact]
    public void Every_code_has_a_fixed_severity()
    {
        foreach (PrintWarningCode code in Enum.GetValues<PrintWarningCode>())
            Assert.Equal(code is PrintWarningCode.PageClipped or PrintWarningCode.ContentLeftOut
                             ? PrintWarningSeverity.ContentLoss : PrintWarningSeverity.Approximation,
                         PrintWarning.SeverityOf(code));
        // Names are part of the contract (switching on them, the remote audit's code names).
        Assert.Equal(new[] { "PagesMissing", "PageClipped", "DuplexNotSupported", "ColorNotSupported", "ContentApproximated", "ContentLeftOut", "SettingApproximated", "RouteFallback" },
                     Enum.GetNames<PrintWarningCode>());
        Assert.Equal(7, (int)PrintWarningCode.RouteFallback);   // added at the end (D-719): earlier values unchanged
    }

    // ------------------------------------------------------------------ document targets report through the submission

    private sealed class ReportingTarget : IDocumentTarget
    {
        public string Name => "reporting";
        public void Submit(DocumentSubmission submission, CancellationToken cancellationToken)
        {
            submission.ReportPrinted(2, 2, 2);
            submission.ReportWarning(PrintWarning.DuplexNotSupported(Duplex.Horizontal));
            Assert.Throws<ArgumentNullException>(() => submission.ReportWarning(null!));
        }
    }

    [Fact]
    public void A_document_targets_warnings_follow_the_jobs_own()
    {
        var audit = new MemoryAuditSink();
        PrintResult r = new PrintJob(FakeDocument.Uniform(2, A4)).WithRasterizer(new FakeRasterizer()).WithAuditSink(audit)
                            .WithPages(PageSelection.Range("1-3")).SubmitTo(new ReportingTarget());
        Assert.Equal(new[] { PrintWarningCode.PagesMissing, PrintWarningCode.DuplexNotSupported }, r.WarningDetails.Select(w => w.Code));
        SameInBoth(r, Assert.Single(audit.Events));
    }

    // ------------------------------------------------------------------ the XPS route (pure part; the queue is Windows-only)

    [Fact]
    public void The_xps_sheet_builder_reports_cut_off_pages_and_the_sources_notes()
    {
        var pages = new[] { new VectorPage(612, 792), new VectorPage(A4.WidthPoints, A4.HeightPoints) };
        var doc = new NotingVectorDocument(pages);
        var s = new PrintSettings { Paper = PaperSize.A4, Margins = Margins.None, Scale = ScaleMode.ActualSize };
        var c = new PrintWarningCollector();
        XpsSheetBuilder.BuildCounted(doc, s, Caps(), MarginReference.SheetEdge, targetMakesCopies: false, skipBlankSides: false,
                                     CancellationToken.None, c);
        PrintWarning[] w = c.ToArray();
        Assert.Equal(new[] { PrintWarningCode.PageClipped, PrintWarningCode.ContentApproximated }, w.Select(x => x.Code));
        Assert.Equal(new[] { 1 }, w[0].Pages);
        Assert.Equal("Pages 1 and 2: glyphs drawn as outlines", w[1].Message);
    }

    private sealed class NotingVectorDocument : IVectorDocument
    {
        private readonly VectorPage[] _pages;
        public NotingVectorDocument(VectorPage[] pages) => _pages = pages;
        public int PageCount => _pages.Length;
        public PageDimensions GetPageSize(int pageNumber) => new(_pages[pageNumber - 1].Width, _pages[pageNumber - 1].Height);
        public VectorPage GetPage(int pageNumber, CancellationToken cancellationToken) => _pages[pageNumber - 1];
        public IReadOnlyList<PrintWarning> GetPageWarnings(int pageNumber) => new[] { new PrintWarning(PrintWarningCode.ContentApproximated, "glyphs drawn as outlines") };
        public void Dispose() { }
    }

    // ------------------------------------------------------------------ PR-03: the spool envelope keeps the page-changing options

    /// <summary>Job options that belong to whoever prints, and so are not carried (D-514).</summary>
    private static readonly string[] HostOnly = { "Rasterizer", "AuditSink", "ThrowOnFailure", "Progress" };

    [Fact]
    public void Every_job_option_that_changes_the_page_survives_the_spool_or_is_named_host_only()
    {
        PrintJob job = new PrintJob(FakeDocument.Uniform(1, A4))
            .WithMarginReference(MarginReference.PrintableArea)
            .WithMonochromeThreshold(200)
            .WithMonochrome(MonochromeConversion.ErrorDiffusion)
            .WithAntiAlias(false)
            .WithCopyHandling(CopyHandling.Software)
            .WithRenderDpi(150, 75)
            .WithAnnotations(false)
            .WithFormFields(false);
        job.Options.DocumentFonts = FontEmbedding.AllEmbedded;
        PrintJobOptions back = PrintJob.LoadSpool(job.ToSpoolArray()).Options;

        var defaults = new PrintJobOptions();
        foreach (PropertyInfo p in typeof(PrintJobOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!p.CanWrite || HostOnly.Contains(p.Name)) continue;
            object? set = p.GetValue(job.Options);
            Assert.False(Equals(set, p.GetValue(defaults)), p.Name + ": the test must set every carried option off its default");
            Assert.True(Equals(set, p.GetValue(back)), p.Name + " did not survive the spool envelope");
        }
        Assert.Equal(5, SpoolEnvelope.FromArray(job.ToSpoolArray()).ToArray()[4]);
    }

    public static TheoryData<string> CarriedOptions() => new()
    {
        "MarginReference", "RenderDpiX", "RenderDpiY", "Monochrome", "MonochromeThreshold", "AntiAlias", "CopyHandling", "DocumentFonts"
    };

    [Theory]
    [MemberData(nameof(CarriedOptions))]
    public void Each_carried_option_alone_needs_version_5_and_survives(string name)
    {
        PrintJob job = new PrintJob(FakeDocument.Uniform(1, A4));
        PrintJobOptions o = job.Options;
        switch (name)
        {
            case "MarginReference": o.MarginReference = MarginReference.PrintableArea; break;
            case "RenderDpiX": o.RenderDpiX = 123; break;
            case "RenderDpiY": o.RenderDpiY = 45; break;
            case "Monochrome": o.Monochrome = MonochromeConversion.OrderedDither; break;
            case "MonochromeThreshold": o.MonochromeThreshold = 7; break;
            case "AntiAlias": o.AntiAlias = false; break;
            case "CopyHandling": o.CopyHandling = CopyHandling.Target; break;
            case "DocumentFonts": o.DocumentFonts = FontEmbedding.NotAllEmbedded; break;
        }
        byte[] spool = job.ToSpoolArray();
        Assert.Equal(5, spool[4]);
        PropertyInfo p = typeof(PrintJobOptions).GetProperty(name)!;
        Assert.Equal(p.GetValue(o), p.GetValue(PrintJob.LoadSpool(spool).Options));
    }

    [Fact]
    public void A_job_with_default_options_writes_the_same_bytes_as_before()
    {
        PrintJob job = new PrintJob(FakeDocument.Uniform(1, A4)).WithJobId(Guid.Parse("8f2a4c9e-0000-4000-8000-000000000001"));
        byte[] now = job.ToSpoolArray();
        Assert.Equal(2, now[4]);
        // One option off its default needs version 5, and an older version cannot hold it.
        SpoolEnvelope dither = new PrintJob(FakeDocument.Uniform(1, A4)).WithMonochrome(MonochromeConversion.OrderedDither).ToEnvelope();
        Assert.Equal(5, dither.ToArray()[4]);
        var ex = Assert.Throws<InvalidOperationException>(() => dither.Serialize(new MemoryStream(), 4));
        Assert.Contains("job option", ex.Message);
    }

    [Fact]
    public void Envelope_options_are_checked_when_set_and_when_read()
    {
        var pdf = FakeDocument.Uniform(1, A4);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpoolEnvelope(pdf, new PrintSettings()) { Monochrome = (MonochromeConversion)9 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpoolEnvelope(pdf, new PrintSettings()) { RenderDpiX = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpoolEnvelope(pdf, new PrintSettings()) { RenderDpiY = double.NaN });

        byte[] good = new SpoolEnvelope(pdf, new PrintSettings()) { CopyHandling = CopyHandling.Target, RenderDpiX = 300 }.ToArray();
        // The options sit right after the content switches; corrupt each enum byte and the resolution, re-sealing the CRC.
        SpoolEnvelope ok = SpoolEnvelope.FromArray(good);
        Assert.Equal(CopyHandling.Target, ok.CopyHandling);
        Assert.Equal(300, ok.RenderDpiX);
        Assert.Null(ok.RenderDpiY);
        int body = 4 + 1 + 1 + 4 + 4;
        int options = good.Length - pdf.Length - 8 - 1 - 9 - 6; // the pdf, its length, dpi Y (1), dpi X (1 + 8), then 6 option bytes
        Assert.Equal((byte)MarginReference.SheetEdge, good[options]);
        foreach (int at in new[] { options, options + 1, options + 4, options + 5 })
            Assert.Throws<InvalidDataException>(() => SpoolEnvelope.FromArray(Reseal(good, at, 0x7F, body)));
        Assert.Throws<InvalidDataException>(() => SpoolEnvelope.FromArray(Reseal(good, options + 3, 0x02, body)));
        byte[] negative = (byte[])good.Clone();
        BitConverter.GetBytes(-1.0).CopyTo(negative, options + 7);
        Assert.Throws<InvalidDataException>(() => SpoolEnvelope.FromArray(Reseal(negative, options + 7, negative[options + 7], body)));
    }

    private static byte[] Reseal(byte[] envelope, int at, byte value, int bodyStart)
    {
        byte[] copy = (byte[])envelope.Clone();
        copy[at] = value;
        uint crc = Crc32.Compute(copy.AsSpan(bodyStart));
        BitConverter.GetBytes(crc).CopyTo(copy, 6);
        return copy;
    }

    [Fact]
    public void The_hub_keeps_every_envelope_property()
    {
        var pdf = FakeDocument.Uniform(1, A4);
        var sent = new SpoolEnvelope(pdf, new PrintSettings())
        {
            JobId = Guid.NewGuid(),
            DocumentTitle = "t",
            UserName = "u",
            TenantId = "x",
            MediaType = "text/x-fake",
            IncludeAnnotations = false,
            IncludeFormFields = false,
            MarginReference = MarginReference.PrintableArea,
            RenderDpiX = 200,
            RenderDpiY = 100,
            Monochrome = MonochromeConversion.OrderedDither,
            MonochromeThreshold = 9,
            AntiAlias = false,
            CopyHandling = CopyHandling.Software,
            DocumentFonts = FontEmbedding.NotAllEmbedded
        };
        using var rig = new RemoteRig();
        StoredJob stored = rig.Hub.Submit(RemoteRig.AgentId, RemoteRig.PrinterName, sent);
        using Stream payload = rig.Store.OpenPayload(stored.JobId)!;
        SpoolEnvelope kept = SpoolEnvelope.Deserialize(payload);
        foreach (PropertyInfo p in typeof(SpoolEnvelope).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.Name is nameof(SpoolEnvelope.PdfBytes) or nameof(SpoolEnvelope.Settings)) continue;
            Assert.True(Equals(p.GetValue(sent), p.GetValue(kept)), p.Name + " was not kept by the hub");
        }
    }

    [Fact]
    public async Task The_agent_prints_with_the_carried_options_and_the_hub_audit_gets_the_codes()
    {
        using var rig = new RemoteRig();
        PrintJob job = new PrintJob(FakeDocument.Uniform(2, A4)).WithAntiAlias(false).WithRenderDpi(50, 40).WithPages(PageSelection.Range("1-3"));
        StoredJob queued = rig.Hub.Submit(RemoteRig.AgentId, RemoteRig.PrinterName, job);
        await rig.NewAgent().RunOnceAsync();
        Assert.Equal(HubJobState.Printed, rig.Hub.GetJob(queued.JobId)!.State);
        RasterRequest first = rig.Rasterizer.Renders[0].Request;
        Assert.False(first.AntiAlias);
        Assert.Equal(50, first.DpiX);
        Assert.Equal(40, first.DpiY);
        PrintAuditEvent hub = rig.HubAudit.Events.Last(e => e.JobId == queued.JobId && e.Status == PrintJobStatus.Printed);
        PrintWarning missing = Assert.Single(hub.WarningDetails);
        Assert.Equal(PrintWarningCode.PagesMissing, missing.Code);
        Assert.Equal(hub.Warnings, new[] { missing.Message });
    }

    [Fact]
    public void The_remote_audit_record_keeps_codes_and_pages_and_drops_details_it_cannot_read()
    {
        var e = new PrintAuditEvent
        {
            JobId = Guid.NewGuid(),
            Warnings = new[] { "a", "b" },
            WarningDetails = new[]
            {
                new PrintWarning(PrintWarningCode.PageClipped, "a", new[] { 2, 4 }),
                PrintWarning.ColorNotSupported()
            }
        };
        AuditRecord record = AuditRecord.From(e);
        Assert.Equal(new[] { "PageClipped", "ColorNotSupported" }, record.WarningCodes);
        PrintAuditEvent back = record.ToEvent();
        Assert.Equal(new[] { 2, 4 }, back.WarningDetails[0].Pages);
        Assert.Equal(PrintWarningCode.ColorNotSupported, back.WarningDetails[1].Code);
        Assert.Equal("b", back.WarningDetails[1].Message); // the message is the one in Warnings, as recorded

        record.WarningCodes = new[] { "PageClipped", "SomethingNewer" };
        Assert.Empty(record.ToEvent().WarningDetails);
        Assert.Equal(new[] { "a", "b" }, record.ToEvent().Warnings);
        record.WarningCodes = null;
        Assert.Empty(record.ToEvent().WarningDetails);
    }

    // ------------------------------------------------------------------ Windows: a one-sided queue (WINDOWS-VERIFICATION 11y)

    /// <summary>Pages drawn as large page numbers, for checking order by eye.</summary>
    private sealed class NumberedSource : IVectorPageSource
    {
        public bool CanOpen(string mediaType) => MediaTypes.Same(mediaType, "application/x-chuvadi-numbered");
        public IVectorDocument Open(ReadOnlyMemory<byte> document) => new NotingVectorDocument(Numbered(document.Span[0]));

        private static VectorPage[] Numbered(int count)
        {
            var pages = new VectorPage[count];
            for (int n = 1; n <= count; n++)
            {
                var page = new VectorPage(A4.WidthPoints, A4.HeightPoints);
                var g = new VectorGeometry();
                for (int bar = 0; bar < n; bar++) g.Rectangle(150 + bar * 90, 300, 50, 250);
                page.Elements.Add(new VectorPath(g) { Fill = new VectorSolidBrush(VectorColor.Black) });
                pages[n - 1] = page;
            }
            return pages;
        }
    }

    [Fact]
    public void The_one_sided_queue_named_in_CHUVADI_ONE_SIDED_QUEUE_prints_two_sided_jobs_one_sided_in_page_order()
    {
        string? queue = Environment.GetEnvironmentVariable("CHUVADI_ONE_SIDED_QUEUE");
        if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(queue)) return;
        var target = new WindowsXpsPrinterTarget(queue) { Source = new NumberedSource() };
        PrintResult r = PrintJob.FromDocument(new byte[] { 3 }, "application/x-chuvadi-numbered")
                                .WithDuplex(Duplex.Vertical).WithCopies(2, collate: false).WithCopyHandling(CopyHandling.Software)
                                .WithTitle("Chuvadi 1.0.0 D-514 one-sided").SubmitTo(target);
        Assert.True(r.Status == PrintJobStatus.Printed, r.Error);
        Assert.Equal(PrintWarningCode.DuplexNotSupported, r.WarningDetails[0].Code);
        Assert.Equal(6, r.SheetsPrinted);
        // By eye: six pages with 1, 1, 2, 2, 3, 3 bars, and no blank page.
    }
}

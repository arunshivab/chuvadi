using System.Diagnostics;
using Chuvadi.Print.Ipp;
using Chuvadi.Print.ManualTests;

namespace Chuvadi.Print.Tests;

/// <summary>
/// D-456, from Arun's rc.8 paper check on an HP Ink Tank: (a) the IPP raster route lays pages out inside the margins the
/// printer reports for the paper, and asks for those margins in the job, instead of the smallest listed value (0, the
/// borderless one); borderless only when asked. (b) A busy printer is waited for, within AcceptJobsTimeout.
/// </summary>
public class Rc8PaperTests
{
    private static readonly PageDimensions A4 = PageDimensions.FromPaper(PaperSize.A4);

    private static IppCollection Col(int w, int h, int l, int r, int t, int b, string? source = null, string? type = null, string? name = null)
    {
        var col = new IppCollection();
        col.Add("media-size", IppValue.Collection(new IppCollection().Add("x-dimension", IppValue.Integer(w)).Add("y-dimension", IppValue.Integer(h))));
        if (name is not null) col.Add("media-size-name", IppValue.Keyword(name));
        if (source is not null) col.Add("media-source", IppValue.Keyword(source));
        if (type is not null) col.Add("media-type", IppValue.Keyword(type));
        col.Add("media-left-margin", IppValue.Integer(l));
        col.Add("media-right-margin", IppValue.Integer(r));
        col.Add("media-top-margin", IppValue.Integer(t));
        col.Add("media-bottom-margin", IppValue.Integer(b));
        return col;
    }

    private static IppCollection A4Col(int l, int r, int t, int b, string? source = null, string? type = null)
        => Col(21000, 29700, l, r, t, b, source, type, "iso_a4_210x297mm");

    private static void Lists(IppAttributeGroup g, params int[] values)
    {
        IppValue[] v = values.Select(IppValue.Integer).ToArray();
        g.Set("media-left-margin-supported", v);
        g.Set("media-right-margin-supported", v);
        g.Set("media-top-margin-supported", v);
        g.Set("media-bottom-margin-supported", v);
    }

    private static void MarginMembers(IppAttributeGroup g)
        => g.Set("media-col-supported", IppValue.Keyword("media-size"), IppValue.Keyword("media-size-name"), IppValue.Keyword("media-source"),
                 IppValue.Keyword("media-type"), IppValue.Keyword("media-left-margin"), IppValue.Keyword("media-right-margin"),
                 IppValue.Keyword("media-top-margin"), IppValue.Keyword("media-bottom-margin"));

    /// <summary>Like Arun's HP: 0 and 3 mm listed, an A4 bordered and an A4 borderless entry, margins accepted in a job.</summary>
    private static void HpLike(IppAttributeGroup g)
    {
        Lists(g, 0, 300);
        MarginMembers(g);
        g.Set("media-col-database", IppValue.Collection(A4Col(300, 300, 300, 300)), IppValue.Collection(A4Col(0, 0, 0, 0)),
              IppValue.Collection(Col(21590, 27940, 640, 640, 300, 300, name: "na_letter_8.5x11in")));
    }

    private static IppPrinterCapabilities Caps(Action<IppAttributeGroup> configure)
    {
        var g = new IppAttributeGroup(IppTag.PrinterAttributes);
        configure(g);
        return new IppPrinterCapabilities(g);
    }

    private static Margins Mm100(int l, int t, int r, int b)
        => new(l / 100.0 / 25.4 * 72.0, t / 100.0 / 25.4 * 72.0, r / 100.0 / 25.4 * 72.0, b / 100.0 / 25.4 * 72.0);

    private static void AssertChoice(IppMarginChoice c, int l, int t, int r, int b, IppMarginOrigin origin, bool note = false)
    {
        Assert.Equal((l, t, r, b), (c.Left, c.Top, c.Right, c.Bottom));
        Assert.Equal(origin, c.Origin);
        Assert.Equal(note, c.Note is not null);
    }

    // ------------------------------------------------------------------ (a) which margins

    [Fact]
    public void A_printer_listing_0_and_3mm_lays_out_with_3mm_not_0()
    {
        IppPrinterCapabilities caps = Caps(g => Lists(g, 0, 300));
        Assert.Equal(Margins.None, caps.MinimumMargins); // what rc.7 used: the borderless 0
        AssertChoice(caps.MarginsFor(PaperSize.A4), 300, 300, 300, 300, IppMarginOrigin.SupportedValues);
        AssertChoice(caps.MarginsFor(PaperSize.A4, borderless: true), 0, 0, 0, 0, IppMarginOrigin.SupportedValues);
        Assert.Equal(Mm100(300, 300, 300, 300), caps.MarginsFor(PaperSize.A4).Margins);
    }

    [Fact]
    public void Supported_lists_alone_give_the_smallest_non_zero_per_edge()
    {
        IppPrinterCapabilities caps = Caps(g =>
        {
            g.Set("media-left-margin-supported", IppValue.Integer(423), IppValue.Integer(0));
            g.Set("media-right-margin-supported", IppValue.Integer(0), IppValue.Integer(500), IppValue.Integer(423));
            g.Set("media-top-margin-supported", IppValue.Integer(423));
            g.Set("media-bottom-margin-supported", IppValue.Integer(1270));
        });
        AssertChoice(caps.MarginsFor(PaperSize.A4), 423, 423, 423, 1270, IppMarginOrigin.SupportedValues);
        // Borderless needs 0 on every edge: top and bottom have none.
        AssertChoice(caps.MarginsFor(PaperSize.A4, borderless: true), 423, 423, 423, 1270, IppMarginOrigin.SupportedValues, note: true);
    }

    [Fact]
    public void Only_zero_listed_keeps_zero_with_a_note_and_nothing_listed_is_zero_without_one()
    {
        AssertChoice(Caps(g => Lists(g, 0)).MarginsFor(PaperSize.A4), 0, 0, 0, 0, IppMarginOrigin.SupportedValues, note: true);
        AssertChoice(Caps(_ => { }).MarginsFor(PaperSize.A4), 0, 0, 0, 0, IppMarginOrigin.NotReported);
    }

    [Fact]
    public void The_default_media_margins_come_before_the_lists()
    {
        IppPrinterCapabilities caps = Caps(g =>
        {
            Lists(g, 0, 300);
            g.Set("media-col-default", IppValue.Collection(A4Col(296, 296, 296, 296)));
        });
        AssertChoice(caps.MarginsFor(PaperSize.A4), 296, 296, 296, 296, IppMarginOrigin.MediaDefault);
        // A borderless default says nothing about the edge: the lists decide.
        IppPrinterCapabilities borderlessDefault = Caps(g =>
        {
            Lists(g, 0, 300);
            g.Set("media-col-default", IppValue.Collection(A4Col(0, 0, 0, 0)));
        });
        AssertChoice(borderlessDefault.MarginsFor(PaperSize.A4), 300, 300, 300, 300, IppMarginOrigin.SupportedValues);
    }

    [Fact]
    public void The_media_database_gives_the_papers_own_bordered_and_borderless_entries()
    {
        IppPrinterCapabilities caps = Caps(g =>
        {
            Lists(g, 0, 300, 640);
            g.Set("media-col-default", IppValue.Collection(A4Col(100, 100, 100, 100)));
            g.Set("media-col-database", IppValue.Collection(A4Col(300, 310, 320, 500)), IppValue.Collection(A4Col(0, 0, 0, 0)),
                  IppValue.Collection(Col(21590, 27940, 640, 640, 640, 640, name: "na_letter_8.5x11in")));
        });
        AssertChoice(caps.MarginsFor(PaperSize.A4), 300, 320, 310, 500, IppMarginOrigin.MediaDatabase);
        AssertChoice(caps.MarginsFor(PaperSize.FromMillimetres(297, 210)), 300, 320, 310, 500, IppMarginOrigin.MediaDatabase);
        AssertChoice(caps.MarginsFor(PaperSize.A4, borderless: true), 0, 0, 0, 0, IppMarginOrigin.MediaDatabase);
        AssertChoice(caps.MarginsFor(PaperSize.Letter), 640, 640, 640, 640, IppMarginOrigin.MediaDatabase);
        // A5 is not in the database: the default media's margins.
        AssertChoice(caps.MarginsFor(PaperSize.A5), 100, 100, 100, 100, IppMarginOrigin.MediaDefault);
    }

    [Fact]
    public void Trays_and_types_narrow_the_entries_and_otherwise_the_widest_edge_is_kept()
    {
        IppPrinterCapabilities caps = Caps(g =>
        {
            g.Set("media-col-database", IppValue.Collection(A4Col(300, 300, 300, 300, source: "main", type: "stationery")),
                  IppValue.Collection(A4Col(600, 600, 500, 900, source: "manual", type: "stationery")),
                  IppValue.Collection(A4Col(0, 0, 0, 0, source: "main", type: "photographic-glossy")));
        });
        AssertChoice(caps.MarginsFor(PaperSize.A4), 600, 500, 600, 900, IppMarginOrigin.MediaDatabase);
        AssertChoice(caps.MarginsFor(PaperSize.A4, source: "main"), 300, 300, 300, 300, IppMarginOrigin.MediaDatabase);
        AssertChoice(caps.MarginsFor(PaperSize.A4, source: "MAIN", type: "photographic-glossy", borderless: true), 0, 0, 0, 0, IppMarginOrigin.MediaDatabase);
        // Borderless on plain paper is not offered: the bordered entry, with a note.
        AssertChoice(caps.MarginsFor(PaperSize.A4, source: "main", type: "stationery", borderless: true), 300, 300, 300, 300,
                     IppMarginOrigin.MediaDatabase, note: true);
    }

    [Fact]
    public void Only_borderless_entries_say_nothing_about_the_edge_and_the_widest_edge_wins_in_any_order()
    {
        IppPrinterCapabilities onlyBorderless = Caps(g =>
        {
            Lists(g, 0, 300);
            g.Set("media-col-database", IppValue.Collection(A4Col(0, 0, 0, 0)));
        });
        AssertChoice(onlyBorderless.MarginsFor(PaperSize.A4), 300, 300, 300, 300, IppMarginOrigin.SupportedValues);
        AssertChoice(onlyBorderless.MarginsFor(PaperSize.A4, borderless: true), 0, 0, 0, 0, IppMarginOrigin.MediaDatabase);

        IppPrinterCapabilities widestFirst = Caps(g => g.Set("media-col-database",
            IppValue.Collection(A4Col(600, 200, 500, 900)), IppValue.Collection(A4Col(300, 400, 300, 300))));
        AssertChoice(widestFirst.MarginsFor(PaperSize.A4), 600, 500, 400, 900, IppMarginOrigin.MediaDatabase);
    }

    [Fact]
    public void A_document_job_on_a_printer_listing_only_zero_asks_for_nothing()
    {
        IppPrinterCapabilities caps = Caps(g => { Lists(g, 0); MarginMembers(g); });
        var notes = new List<string>();
        IppAttributeGroup ticket = IppJobTicket.Build(new PrintSettings(), caps, null, documentMode: true, true, 1, null, notes);
        Assert.Null(ticket["media-col"]);
        Assert.Empty(notes); // the printer lays the document out itself
    }

    [Fact]
    public void Loaded_media_comes_before_the_database()
    {
        IppPrinterCapabilities caps = Caps(g =>
        {
            g.Set("media-col-database", IppValue.Collection(A4Col(300, 300, 300, 300)));
            g.Set("media-col-ready", IppValue.Collection(A4Col(350, 350, 350, 350, source: "main")));
        });
        AssertChoice(caps.MarginsFor(PaperSize.A4), 350, 350, 350, 350, IppMarginOrigin.MediaReady);
        Assert.Single(caps.MediaColReady);
        Assert.Equal("main", caps.MediaColReady[0].Source);
        Assert.Equal(210, caps.MediaColReady[0].WidthMillimetres);
        Assert.Contains("margins left 3.5, top 3.5, right 3.5, bottom 3.5 mm", caps.MediaColReady[0].ToString());
    }

    [Fact]
    public void A_custom_size_range_entry_is_not_used_for_a_fixed_paper()
    {
        var range = new IppCollection();
        range.Add("media-size", IppValue.Collection(new IppCollection().Add("x-dimension", IppValue.Range(7620, 21590))
                                                                       .Add("y-dimension", IppValue.Range(12700, 35560))));
        range.Add("media-left-margin", IppValue.Integer(900)).Add("media-right-margin", IppValue.Integer(900))
             .Add("media-top-margin", IppValue.Integer(900)).Add("media-bottom-margin", IppValue.Integer(900));
        IppPrinterCapabilities caps = Caps(g =>
        {
            Lists(g, 0, 300);
            g.Set("media-col-database", IppValue.Collection(range));
        });
        Assert.Null(caps.MediaColDatabase[0].WidthMillimetres);
        AssertChoice(caps.MarginsFor(PaperSize.A4), 300, 300, 300, 300, IppMarginOrigin.SupportedValues);
    }

    [Theory]
    [InlineData("paused", true)]
    [InlineData("paused-report", true)]
    [InlineData("moving-to-paused-warning", true)]
    [InlineData("shutdown", true)]
    [InlineData("deactivated-error", true)]
    [InlineData("none", false)]
    [InlineData("media-empty-error", false)]
    [InlineData("other", false)]
    public void Only_paused_shut_down_or_deactivated_needs_an_operator(string reason, bool expected)
        => Assert.Equal(expected, Caps(g => g.Set("printer-state-reasons", IppValue.Keyword(reason))).RequiresOperator);

    // ------------------------------------------------------------------ (a) what the job asks for

    private static IppCollection? MediaCol(IppAttributeGroup ticket) => ticket["media-col"]?.Value.Value as IppCollection;

    private static int Member(IppCollection col, string name) => (int)col[name]!.Value.Value!;

    [Fact]
    public void A_raster_job_asks_for_the_margins_it_was_laid_out_with()
    {
        IppPrinterCapabilities caps = Caps(HpLike);
        var notes = new List<string>();
        IppAttributeGroup ticket = IppJobTicket.Build(new PrintSettings(), caps, null, documentMode: false, printerMakesCopies: false, null, null, notes);
        IppCollection col = MediaCol(ticket)!;
        Assert.Null(ticket["media"]);
        Assert.Equal("iso_a4_210x297mm", col["media-size-name"]!.Value.AsString());
        Assert.Equal(300, Member(col, "media-left-margin"));
        Assert.Equal(300, Member(col, "media-right-margin"));
        Assert.Equal(300, Member(col, "media-top-margin"));
        Assert.Equal(300, Member(col, "media-bottom-margin"));
        Assert.Empty(notes);

        IppAttributeGroup borderless = IppJobTicket.Build(new PrintSettings(), caps, new IppJobOptions { Borderless = true }, false, false, null, null, notes);
        Assert.Equal(0, Member(MediaCol(borderless)!, "media-top-margin"));
        Assert.Empty(notes);
    }

    [Fact]
    public void A_printer_that_takes_no_margins_in_a_job_gets_media_as_before()
    {
        IppPrinterCapabilities caps = Caps(g => Lists(g, 0, 300));
        var notes = new List<string>();
        IppAttributeGroup ticket = IppJobTicket.Build(new PrintSettings(), caps, null, false, false, null, null, notes);
        Assert.Null(ticket["media-col"]);
        Assert.Equal("iso_a4_210x297mm", ticket["media"]!.Value.AsString());
        Assert.Empty(notes);

        // Borderless cannot be asked for: laid out inside the edge, and said so (refused when strict).
        IppMarginChoice layout = IppJobTicket.LayoutMargins(new PrintSettings(), caps, new IppJobOptions { Borderless = true });
        AssertChoice(layout, 300, 300, 300, 300, IppMarginOrigin.SupportedValues, note: true);
        IppJobTicket.Build(new PrintSettings(), caps, new IppJobOptions { Borderless = true }, false, false, null, null, notes);
        Assert.Contains(notes, n => n.Contains("borderless", StringComparison.Ordinal));
        Assert.Throws<NotSupportedException>(() => IppJobTicket.Build(new PrintSettings(), caps, new IppJobOptions { Borderless = true, Strict = true },
                                                                      false, false, null, null, new List<string>()));
    }

    [Fact]
    public void A_document_job_asks_for_margins_only_when_borderless()
    {
        IppPrinterCapabilities caps = Caps(HpLike);
        var notes = new List<string>();
        IppAttributeGroup plain = IppJobTicket.Build(new PrintSettings(), caps, null, documentMode: true, true, 1, null, notes);
        Assert.Null(plain["media-col"]);
        Assert.NotNull(plain["media"]);
        IppAttributeGroup borderless = IppJobTicket.Build(new PrintSettings(), caps, new IppJobOptions { Borderless = true }, true, true, 1, null, notes);
        IppCollection col = MediaCol(borderless)!;
        Assert.Equal(0, Member(col, "media-left-margin"));
        Assert.Equal(0, Member(col, "media-bottom-margin"));
    }

    [Fact]
    public void Tray_and_type_go_with_the_margins_in_one_media_col()
    {
        IppPrinterCapabilities caps = Caps(g =>
        {
            MarginMembers(g);
            g.Set("media-col-database", IppValue.Collection(A4Col(300, 300, 300, 300, source: "main")),
                  IppValue.Collection(A4Col(500, 500, 500, 500, source: "manual")));
        });
        IppAttributeGroup ticket = IppJobTicket.Build(new PrintSettings(), caps, new IppJobOptions { MediaSource = "manual", MediaType = "stationery" },
                                                      false, false, null, null, new List<string>());
        IppCollection col = MediaCol(ticket)!;
        Assert.Equal("manual", col["media-source"]!.Value.AsString());
        Assert.Equal("stationery", col["media-type"]!.Value.AsString());
        Assert.Equal(500, Member(col, "media-left-margin"));
    }

    [Fact]
    public void A_printer_reporting_only_zero_is_noted_and_refused_when_strict()
    {
        IppPrinterCapabilities caps = Caps(g => { Lists(g, 0); MarginMembers(g); });
        var notes = new List<string>();
        IppJobTicket.Build(new PrintSettings(), caps, null, false, false, null, null, notes);
        Assert.Contains(notes, n => n.Contains("no bordered margins", StringComparison.Ordinal));
        Assert.Throws<NotSupportedException>(() => IppJobTicket.Build(new PrintSettings(), caps, new IppJobOptions { Strict = true },
                                                                      false, false, null, null, new List<string>()));
    }

    [Fact]
    public void The_raster_target_lays_out_inside_the_reported_edge_and_sends_it()
    {
        using var printer = new FakeIppPrinter(HpLike);
        using var target = new IppPrinterTarget(printer.Uri);
        PrintResult result = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).PrintTo(target);
        Assert.True(result.Status == PrintJobStatus.Printed, result.Error);
        AssertChoice(target.LastMargins!, 300, 300, 300, 300, IppMarginOrigin.MediaDatabase);
        Assert.Equal(Mm100(300, 300, 300, 300), target.GetCapabilities(new PrintSettings()).HardMargins);
        IppCollection col = MediaCol(printer.PrintJobs[0].Request.Group(IppTag.JobAttributes)!)!;
        Assert.Equal(300, Member(col, "media-top-margin"));

        // Defaults (Margins.None): the page is scaled to fit inside the 3 mm edge, not to the sheet.
        PagePlacement placement = PageLayout.Compute(A4, new PrintSettings(), target.GetCapabilities(new PrintSettings()));
        Assert.True(placement.ContentBounds.X >= Mm100(300, 0, 0, 0).Left - 0.01);
        Assert.True(placement.ScaleFactor < 1);

        using var borderless = new IppPrinterTarget(printer.Uri).WithJobOptions(o => o.Borderless = true);
        Assert.Equal(Margins.None, borderless.GetCapabilities(new PrintSettings()).HardMargins);
    }

    // ------------------------------------------------------------------ (b) a busy printer

    private static void NotAcceptingUntil(FakeIppPrinter printer, int read, string reason = "none")
        => printer.EachAttributesRead = (n, g) =>
        {
            if (n > read) return;
            g.Set("printer-is-accepting-jobs", IppValue.Boolean(false));
            g.Set("printer-state", IppValue.Enum((int)IppPrinterState.Processing));
            g.Set("printer-state-reasons", IppValue.Keyword(reason));
        };

    private static int AttributeReads(FakeIppPrinter printer)
        => printer.Requests.Count(r => r.Request.Operation == IppOperation.GetPrinterAttributes);

    [Fact]
    public void The_raster_target_waits_for_a_busy_printer()
    {
        using var printer = new FakeIppPrinter();
        NotAcceptingUntil(printer, 3);
        using var target = new IppPrinterTarget(printer.Uri) { PollInterval = TimeSpan.FromMilliseconds(20) };
        Assert.Equal(TimeSpan.FromMinutes(5), target.AcceptJobsTimeout);
        PrintResult result = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).PrintTo(target);
        Assert.True(result.Status == PrintJobStatus.Printed, result.Error);
        Assert.Equal(4, AttributeReads(printer)); // capabilities, then two polls while busy, then accepting
        Assert.Single(printer.PrintJobs);
    }

    [Fact]
    public void The_document_target_waits_for_a_busy_printer()
    {
        using var printer = new FakeIppPrinter();
        NotAcceptingUntil(printer, 2);
        using var target = new IppDocumentTarget(printer.Uri) { PollInterval = TimeSpan.FromMilliseconds(20) };
        PrintResult result = new PrintJob(FakeDocument.Uniform(1, A4)).SubmitTo(target);
        Assert.True(result.Status == PrintJobStatus.Printed, result.Error);
        Assert.Equal(3, AttributeReads(printer));
        Assert.Single(printer.PrintJobs);
    }

    [Fact]
    public void A_paused_printer_fails_at_once_whatever_the_timeout()
    {
        using var printer = new FakeIppPrinter();
        NotAcceptingUntil(printer, int.MaxValue, "paused");
        using var target = new IppPrinterTarget(printer.Uri);
        var clock = Stopwatch.StartNew();
        PrintResult result = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).PrintTo(target);
        Assert.Equal(PrintJobStatus.Failed, result.Status);
        Assert.Equal("The printer is not accepting jobs (printer-state-reasons: paused).", result.Error);
        // wall-clock: a printer wait over the network
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30));
        Assert.Empty(printer.PrintJobs);

        using var document = new IppDocumentTarget(printer.Uri);
        Assert.Equal(PrintJobStatus.Failed, new PrintJob(FakeDocument.Uniform(1, A4)).SubmitTo(document).Status);
    }

    [Fact]
    public void A_zero_timeout_fails_at_once_as_before()
    {
        using var printer = new FakeIppPrinter();
        NotAcceptingUntil(printer, int.MaxValue);
        using var target = new IppPrinterTarget(printer.Uri).WithAcceptJobsTimeout(TimeSpan.Zero);
        PrintResult result = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).PrintTo(target);
        Assert.Equal("The printer is not accepting jobs.", result.Error);
        Assert.Equal(1, AttributeReads(printer));
    }

    [Fact]
    public void A_printer_that_stays_busy_fails_after_the_timeout()
    {
        using var printer = new FakeIppPrinter();
        NotAcceptingUntil(printer, int.MaxValue);
        using var target = new IppDocumentTarget(printer.Uri) { PollInterval = TimeSpan.FromMilliseconds(20) }
            .WithAcceptJobsTimeout(TimeSpan.FromMilliseconds(300));
        var clock = Stopwatch.StartNew();
        PrintResult result = new PrintJob(FakeDocument.Uniform(1, A4)).SubmitTo(target);
        Assert.Equal(PrintJobStatus.Failed, result.Status);
        Assert.StartsWith("The printer did not accept jobs within 0.3 seconds", result.Error);
        // wall-clock: a printer wait over the network
        Assert.True(clock.Elapsed >= TimeSpan.FromMilliseconds(250));
        // The first query plus at least one poll while busy. How many polls fit in 300 ms depends on loopback round-trip
        // time, so more than that is not asserted (test-only, D-925 / D-963).
        Assert.True(AttributeReads(printer) > 1);
        Assert.Empty(printer.PrintJobs);
    }

    [Fact]
    public async Task Cancelling_stops_the_wait()
    {
        using var printer = new FakeIppPrinter();
        NotAcceptingUntil(printer, int.MaxValue);
        using var target = new IppPrinterTarget(printer.Uri) { PollInterval = TimeSpan.FromMilliseconds(50) };
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var clock = Stopwatch.StartNew();
        PrintResult result = await Task.Run(() => new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).PrintTo(target, cts.Token));
        Assert.Equal(PrintJobStatus.Cancelled, result.Status);
        // wall-clock: a printer wait over the network
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30));
        Assert.Empty(printer.PrintJobs);
    }

    [Theory]
    [InlineData(IppStatusCode.ServerErrorBusy)]
    [InlineData(IppStatusCode.ServerErrorNotAcceptingJobs)]
    public void A_busy_answer_to_the_job_is_sent_again(IppStatusCode answer)
    {
        using var printer = new FakeIppPrinter { FailNextJobWith = answer };
        using var target = new IppPrinterTarget(printer.Uri) { PollInterval = TimeSpan.FromMilliseconds(20) };
        PrintResult result = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).PrintTo(target);
        Assert.True(result.Status == PrintJobStatus.Printed, result.Error);
        Assert.Equal(2, printer.PrintJobs.Count);
        Assert.Equal(printer.PrintJobs[0].Document, printer.PrintJobs[1].Document); // the whole spool, from its start

        using var document = new IppDocumentTarget(printer.Uri) { PollInterval = TimeSpan.FromMilliseconds(20) };
        printer.FailNextJobWith = answer;
        Assert.Equal(PrintJobStatus.Printed, new PrintJob(FakeDocument.Uniform(1, A4)).SubmitTo(document).Status);
        Assert.Equal(4, printer.PrintJobs.Count);
        Assert.Equal(printer.PrintJobs[2].Document, printer.PrintJobs[3].Document);
    }

    [Fact]
    public void A_busy_answer_with_a_zero_timeout_or_a_paused_printer_fails()
    {
        using var printer = new FakeIppPrinter { FailNextJobWith = IppStatusCode.ServerErrorBusy };
        using var target = new IppPrinterTarget(printer.Uri).WithAcceptJobsTimeout(TimeSpan.Zero);
        PrintResult zero = new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).PrintTo(target);
        Assert.Equal(PrintJobStatus.Failed, zero.Status);
        Assert.Contains("simulated failure", zero.Error);

        printer.FailNextJobWith = IppStatusCode.ServerErrorNotAcceptingJobs;
        printer.EachAttributesRead = (n, g) =>
        {
            if (n < 2) return; // the target's own read, then paused when it asks again after the refusal
            g.Set("printer-is-accepting-jobs", IppValue.Boolean(false));
            g.Set("printer-state-reasons", IppValue.Keyword("paused"));
        };
        using var waiting = new IppDocumentTarget(printer.Uri) { PollInterval = TimeSpan.FromMilliseconds(20) };
        PrintResult paused = new PrintJob(FakeDocument.Uniform(1, A4)).SubmitTo(waiting);
        Assert.Equal(PrintJobStatus.Failed, paused.Status);
        Assert.Contains("paused", paused.Error);
    }

    [Fact]
    public void The_timeout_is_checked()
    {
        using var target = new IppPrinterTarget("ipp://localhost/ipp/print");
        Assert.Throws<ArgumentOutOfRangeException>(() => target.AcceptJobsTimeout = TimeSpan.FromSeconds(-1));
        target.AcceptJobsTimeout = Timeout.InfiniteTimeSpan;
        using var document = new IppDocumentTarget("ipp://localhost/ipp/print");
        Assert.Equal(TimeSpan.FromMinutes(5), document.AcceptJobsTimeout);
        Assert.Throws<ArgumentOutOfRangeException>(() => document.WithAcceptJobsTimeout(TimeSpan.FromMilliseconds(-5)));
    }

    [Fact]
    public void Routes_no_longer_skip_a_printer_that_is_only_busy()
    {
        using var printer = new FakeIppPrinter();
        NotAcceptingUntil(printer, 1);
        using var raster = new IppPrinterTarget(printer.Uri) { PollInterval = TimeSpan.FromMilliseconds(20) };
        using var router = new PrintRouter(new IppRasterRoute(raster));
        PrintRouteResult result = router.Print(new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()));
        Assert.Equal(PrintRouteKind.Raster, result.Route);
        Assert.True(result.Result.Status == PrintJobStatus.Printed, result.Result.Error);

        // With the wait switched off, a busy printer is skipped as before.
        using var printer2 = new FakeIppPrinter();
        NotAcceptingUntil(printer2, int.MaxValue);
        using var noWait = new IppPrinterTarget(printer2.Uri).WithAcceptJobsTimeout(TimeSpan.Zero);
        using var router2 = new PrintRouter(new IppRasterRoute(noWait));
        PrintRouteDecision decision = router2.Choose(new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()));
        Assert.Null(decision.Route);
        Assert.Contains("the printer is not accepting jobs", decision.AuditText);
    }

    private sealed class TokenTarget : IPrintTarget
    {
        public CancellationToken Seen { get; private set; }
        public string Name => "token";
        public PrintTargetCapabilities GetCapabilities(PrintSettings settings) => new() { DpiX = 72, DpiY = 72 };
        public void StartJob(PrintJobContext context) => Seen = context.CancellationToken;
        public void PrintPage(PrintedPage page) { }
        public void EndJob() { }
        public void AbortJob(Exception? reason) { }
    }

    [Fact]
    public void The_job_context_carries_the_print_token()
    {
        using var cts = new CancellationTokenSource();
        var target = new TokenTarget();
        new PrintJob(FakeDocument.Uniform(1, A4)).WithRasterizer(new FakeRasterizer()).PrintTo(target, cts.Token);
        Assert.Equal(cts.Token, target.Seen);
    }

    // ------------------------------------------------------------------ the sample's report

    [Fact]
    public void The_paper_check_waits_for_the_printer_between_jobs_and_names_the_margins()
    {
        using var printer = new FakeIppPrinter(HpLike);
        // Busy when the second job asks (its capabilities read), as Arun's HP was while it printed sheet 12.
        printer.EachAttributesRead = (n, g) =>
        {
            if (n != 3) return;
            g.Set("printer-is-accepting-jobs", IppValue.Boolean(false));
            g.Set("printer-state", IppValue.Enum((int)IppPrinterState.Processing));
        };
        string report = Rc7Scenarios.DefaultsPaper(printer.Uri, acceptAnyCertificate: false);
        Assert.Equal(3, printer.PrintJobs.Count);
        Assert.Contains("printer hard margins left 3, top 3, right 3, bottom 3 mm (MediaDatabase)", report);
        Assert.Contains("13-defaults-a4-landscape: job", report);
        IppCollection col = MediaCol(printer.PrintJobs[0].Request.Group(IppTag.JobAttributes)!)!;
        Assert.Equal(300, Member(col, "media-left-margin"));
    }

    [Fact]
    public void The_printer_report_shows_the_lists_the_entries_and_the_chosen_margins()
    {
        using var printer = new FakeIppPrinter(HpLike);
        string report = Rc7Scenarios.PrinterReport(printer.Uri, false);
        Assert.Contains("media-left-margin-supported 0, 3 mm", report);
        Assert.Contains("media-col margins in a job: supported", report);
        Assert.Contains("media-col-database (A4): iso_a4_210x297mm, margins left 3, top 3, right 3, bottom 3 mm", report);
        Assert.Contains("media-col-database (A4): iso_a4_210x297mm, margins left 0, top 0, right 0, bottom 0 mm", report);
        Assert.Contains("Chuvadi lays A4 out with: left 3, top 3, right 3, bottom 3 mm (MediaDatabase)", report);
        Assert.Contains("with Borderless: left 0, top 0, right 0, bottom 0 mm (MediaDatabase)", report);
        Assert.Contains("accepting jobs yes", report);
        Assert.Empty(printer.PrintJobs);
    }
}

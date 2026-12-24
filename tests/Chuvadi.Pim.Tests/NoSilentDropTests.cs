using Chuvadi.Pim.Calendars;
using Chuvadi.Pim.Contacts;
using static Chuvadi.Pim.Tests.Helpers;

namespace Chuvadi.Pim.Tests;

/// <summary>
/// D-507: the gaps found by the D-505 self-inventory. Each test here fails on 9d6bafd (0.1.0): by its assertion where
/// the behaviour changed (SKIP, RDATE periods, BEGIN/END lines in a card, a moved override past MaxOccurrences), or by
/// not compiling where it reads a member 0.2.0 adds (warning codes, OccurrenceResult.Warnings, ExtraPeriods).
/// </summary>
public class NoSilentDropTests
{
    private static readonly DateTimeOffset Ever = DateTimeOffset.MinValue;
    private static readonly DateTimeOffset Never = DateTimeOffset.MaxValue;

    private static CalendarReadResult Read(string body)
        => CalendarReader.Read(Crlf("BEGIN:VCALENDAR\nVERSION:2.0\nPRODID:-//test//EN\n" + body + "\nEND:VCALENDAR"));

    private static CalendarEvent Event(string body) => Read(body).Calendars.Single().Events.Single(e => e.RecurrenceId is null);

    private static OccurrenceResult Expand(CalendarEvent e, CalendarTimeOptions? o = null, DateTimeOffset? from = null, DateTimeOffset? to = null)
        => e.Recurrence!.Expand(from ?? Ever, to ?? Never, new CalendarTimeResolver((CalendarObject)e.Owner!, o ?? new CalendarTimeOptions { UseSystemTimeZones = false }));

    private static string[] Starts(OccurrenceResult r) => r.Occurrences.Select(x => x.Start.Value.Value.ToString("yyyy-MM-dd")).ToArray();

    private static CalendarEvent Monthly31(string rule)
        => Event("BEGIN:VEVENT\nUID:m31\nDTSTART:20260131T090000\nRRULE:" + rule + "\nEND:VEVENT");

    // ---- B1: SKIP (RFC 7529 §4.1) ---------------------------------------------------------------------------

    [Fact]
    public void Skip_backward_moves_a_missing_31st_to_the_month_end()
    {
        string[] backward = Starts(Expand(Monthly31("FREQ=MONTHLY;COUNT=4;RSCALE=GREGORIAN;SKIP=BACKWARD")));
        Assert.Equal(new[] { "2026-01-31", "2026-02-28", "2026-03-31", "2026-04-30" }, backward);
        // OMIT, written or by default, stays as 0.1.0 had it.
        string[] omit = Starts(Expand(Monthly31("FREQ=MONTHLY;COUNT=4;RSCALE=GREGORIAN;SKIP=OMIT")));
        Assert.Equal(new[] { "2026-01-31", "2026-03-31", "2026-05-31", "2026-07-31" }, omit);
        Assert.Equal(omit, Starts(Expand(Monthly31("FREQ=MONTHLY;COUNT=4;RSCALE=GREGORIAN"))));
    }

    [Fact]
    public void Skip_forward_moves_a_missing_31st_to_the_next_month_first()
        => Assert.Equal(new[] { "2026-01-31", "2026-03-01", "2026-03-31", "2026-05-01" },
            Starts(Expand(Monthly31("FREQ=MONTHLY;COUNT=4;RSCALE=GREGORIAN;SKIP=FORWARD"))));

    [Fact]
    public void Skip_forward_on_the_rfc7529_leap_day_example()
    {
        // RFC 7529 §4.3.4: yearly from 29 February; FORWARD gives 1 March in the years with no 29 February.
        CalendarEvent e = Event("BEGIN:VEVENT\nUID:leap\nDTSTART;VALUE=DATE:20120229\nRRULE:RSCALE=GREGORIAN;FREQ=YEARLY;COUNT=5;SKIP=FORWARD\nEND:VEVENT");
        Assert.Equal(new[] { "2012-02-29", "2013-03-01", "2014-03-01", "2015-03-01", "2016-02-29" }, Starts(Expand(e)));
    }

    [Fact]
    public void Skip_with_bymonthday_gives_each_day_once_and_count_counts_the_moved_dates()
    {
        // 30 and 31 February both move back to 28 February: one occurrence. COUNT=5 counts it once.
        CalendarEvent e = Event("BEGIN:VEVENT\nUID:b\nDTSTART:20260130T090000\nRRULE:FREQ=MONTHLY;BYMONTHDAY=30,31;COUNT=5;RSCALE=GREGORIAN;SKIP=BACKWARD\nEND:VEVENT");
        Assert.Equal(new[] { "2026-01-30", "2026-01-31", "2026-02-28", "2026-03-30", "2026-03-31" }, Starts(Expand(e)));
    }

    [Fact]
    public void Skip_then_byday_limits_the_moved_date()
    {
        // RFC 7529 order: BYMONTHDAY, then SKIP, then BYDAY. 28 Feb 2026 is a Saturday, 1 Mar a Sunday.
        CalendarEvent back = Event("BEGIN:VEVENT\nUID:d\nDTSTART:20260131T090000\nRRULE:FREQ=MONTHLY;BYMONTHDAY=31;BYDAY=SA;COUNT=2;RSCALE=GREGORIAN;SKIP=BACKWARD\nEND:VEVENT");
        Assert.Contains("2026-02-28", Starts(Expand(back)));
    }

    [Fact]
    public void Skip_without_rscale_and_unknown_rule_parts_are_warned()
    {
        CalendarReadResult r = Read("BEGIN:VEVENT\nUID:w\nDTSTART:20260131T090000\nRRULE:FREQ=MONTHLY;COUNT=3;SKIP=BACKWARD;X-VENDOR=1\nEND:VEVENT");
        PimWarning[] w = r.Warnings.Where(x => x.Code == PimWarningCode.RecurrencePartIgnored).ToArray();
        Assert.Equal(2, w.Length);
        Assert.Contains(w, x => x.Message.Contains("SKIP=BACKWARD") && x.Message.Contains("without RSCALE"));
        Assert.Contains(w, x => x.Message.Contains("X-VENDOR=1"));
        Assert.All(w, x => Assert.Equal(7, x.LineNumber));
        // As RFC 7529 says, SKIP without RSCALE is not used: OMIT.
        Assert.Equal(new[] { "2026-01-31", "2026-03-31", "2026-05-31" }, Starts(Expand(r.Calendars.Single().Events.Single())));
    }

    [Fact]
    public void Display_text_mentions_skip_wkst_and_other_parts()
    {
        Assert.Equal("Every month, a date that doesn't exist moves to the day before, 4 times",
            Monthly31("FREQ=MONTHLY;COUNT=4;RSCALE=GREGORIAN;SKIP=BACKWARD").Recurrence!.ToDisplayText());
        Assert.Equal("Every 2 weeks on Monday, weeks start on Sunday, other rule parts not described: X-A and X-B",
            Monthly31("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO;WKST=SU;X-A=1;X-B=2").Recurrence!.ToDisplayText());
    }

    // ---- B2: RDATE;VALUE=PERIOD ------------------------------------------------------------------------------

    private const string PeriodEvent = "BEGIN:VEVENT\nUID:p\nDTSTART:20261201T090000Z\nDTEND:20261201T100000Z\nRDATE;VALUE=PERIOD:{0}\nEND:VEVENT";

    private static CalendarOccurrence PeriodOccurrence(string period)
        => Expand(Event(string.Format(PeriodEvent, period))).Occurrences.Single(o => o.Start.Value.Value.Day == 5);

    [Fact]
    public void An_rdate_period_ends_at_its_own_end()
    {
        CalendarOccurrence o = PeriodOccurrence("20261205T090000Z/20261205T150000Z");
        Assert.Equal(new DateTime(2026, 12, 5, 15, 0, 0), o.End!.Value.Value.Value);
    }

    [Fact]
    public void An_rdate_period_with_a_duration_ends_after_it()
    {
        CalendarOccurrence o = PeriodOccurrence("20261205T090000Z/PT6H");
        Assert.Equal(new DateTime(2026, 12, 5, 15, 0, 0), o.End!.Value.Value.Value);
    }

    [Fact]
    public void Rdate_periods_are_listed_and_their_starts_stay_in_extra_dates()
    {
        CalendarRecurrence rec = Event(string.Format(PeriodEvent, "20261205T090000Z/20261205T150000Z,20261206T090000Z/PT2H")).Recurrence!;
        Assert.Equal(2, rec.ExtraDates.Count);
        Assert.Equal(2, rec.ExtraPeriods.Count);
        Assert.Equal(new DateTime(2026, 12, 5, 15, 0, 0), rec.ExtraPeriods[0].End!.Value.Value);
        Assert.Null(rec.ExtraPeriods[0].Duration);
        Assert.Equal(2, rec.ExtraPeriods[1].Duration!.Hours);
        Assert.Equal("20261206T090000Z/PT2H", rec.ExtraPeriods[1].Raw);
    }

    [Fact]
    public void A_zoned_rdate_period_and_an_excluded_one()
    {
        CalendarEvent e = Event("BEGIN:VEVENT\nUID:z\nDTSTART;TZID=Asia/Kolkata:20261201T090000\nDTEND;TZID=Asia/Kolkata:20261201T100000\n"
            + "RDATE;VALUE=PERIOD;TZID=Asia/Kolkata:20261205T090000/20261205T150000,20261206T090000/20261206T170000\n"
            + "EXDATE;TZID=Asia/Kolkata:20261206T090000\nEND:VEVENT");
        OccurrenceResult r = Expand(e, new CalendarTimeOptions());
        Assert.Equal(new[] { "2026-12-01", "2026-12-05" }, Starts(r));
        Assert.Equal(new DateTimeOffset(2026, 12, 5, 15, 0, 0, TimeSpan.FromHours(5.5)), r.Occurrences[1].End!.Value.Instant);
    }

    [Fact]
    public void An_rdate_period_end_that_cannot_be_read_is_warned_and_the_series_length_used()
    {
        CalendarReadResult read = Read(string.Format(PeriodEvent, "20261205T090000Z/soon"));
        PimWarning w = Assert.Single(read.Warnings, x => x.Code == PimWarningCode.InvalidValue);
        Assert.Contains("period", w.Message);
        CalendarOccurrence o = Expand(read.Calendars.Single().Events.Single()).Occurrences.Single(x => x.Start.Value.Value.Day == 5);
        Assert.Equal(new DateTime(2026, 12, 5, 10, 0, 0), o.End!.Value.Value.Value);
    }

    // ---- Expansion warnings ----------------------------------------------------------------------------------

    private const string Daily = "BEGIN:VEVENT\nUID:s\nDTSTART:20261201T090000Z\nDTEND:20261201T100000Z\nRRULE:FREQ=DAILY;COUNT=5\n{0}END:VEVENT\n{1}";

    [Fact]
    public void Expansion_reasons_are_in_warnings_too()
    {
        OccurrenceResult r = Expand(Event(string.Format(Daily, "", "")), new CalendarTimeOptions { UseSystemTimeZones = false, MaxOccurrences = 2 });
        Assert.True(r.Truncated);
        PimWarning w = Assert.Single(r.Warnings);
        Assert.Equal(PimWarningCode.ExpansionIncomplete, w.Code);
        Assert.Equal(r.Reason, w.Message);
        Assert.Equal(0, r.WarningsNotRecorded);
    }

    [Fact]
    public void A_thisandfuture_override_is_applied_to_its_own_occurrence_and_warned()
    {
        CalendarEvent e = Event(string.Format(Daily, "", "BEGIN:VEVENT\nUID:s\nRECURRENCE-ID;RANGE=THISANDFUTURE:20261203T090000Z\nDTSTART:20261203T140000Z\nDTEND:20261203T150000Z\nEND:VEVENT"));
        // 0.3.0 renders the range (ThisAndFutureTests); this is the reading the REPLY writer's lookup still uses (renderRange: false).
        OccurrenceResult r = e.Recurrence!.ExpandCore(Ever, Never, new CalendarTimeResolver((CalendarObject)e.Owner!, new CalendarTimeOptions { UseSystemTimeZones = false }),
            renderRange: false);
        Assert.Equal(new DateTime(2026, 12, 3, 14, 0, 0), r.Occurrences[2].Start.Value.Value);
        Assert.Equal(new DateTime(2026, 12, 4, 9, 0, 0), r.Occurrences[3].Start.Value.Value); // as 0.1.0: later ones unchanged
        PimWarning w = Assert.Single(r.Warnings);
        Assert.Equal(PimWarningCode.RangeNotApplied, w.Code);
        Assert.Equal(10, w.LineNumber);
    }

    [Fact]
    public void An_override_of_an_excluded_occurrence_is_warned()
    {
        CalendarEvent e = Event(string.Format(Daily, "EXDATE:20261203T090000Z\n", "BEGIN:VEVENT\nUID:s\nRECURRENCE-ID:20261203T090000Z\nDTSTART:20261203T140000Z\nEND:VEVENT"));
        OccurrenceResult r = Expand(e);
        Assert.Equal(4, r.Occurrences.Count);
        Assert.Equal(PimWarningCode.OverrideExcluded, Assert.Single(r.Warnings).Code);
    }

    [Fact]
    public void Two_overrides_for_one_occurrence_are_warned_and_the_later_used()
    {
        string two = "BEGIN:VEVENT\nUID:s\nRECURRENCE-ID:20261203T090000Z\nDTSTART:20261203T140000Z\nSUMMARY:first\nEND:VEVENT\n"
            + "BEGIN:VEVENT\nUID:s\nRECURRENCE-ID:20261203T090000Z\nDTSTART:20261203T160000Z\nSUMMARY:second\nEND:VEVENT";
        CalendarReadResult read = Read(string.Format(Daily, "", two));
        PimWarning w = Assert.Single(read.Warnings, x => x.Code == PimWarningCode.DuplicateOverride);
        Assert.Equal(16, w.LineNumber);
        OccurrenceResult r = Expand(read.Calendars.Single().Events.Single(x => x.RecurrenceId is null));
        Assert.Equal("second", r.Occurrences[2].Override!.Summary);
        Assert.Equal(5, r.Occurrences.Count);
    }

    [Fact]
    public void A_leap_second_in_bysecond_is_warned()
    {
        CalendarEvent e = Event("BEGIN:VEVENT\nUID:l\nDTSTART:20261231T235900Z\nRRULE:FREQ=MINUTELY;BYSECOND=0,60;COUNT=3\nEND:VEVENT");
        OccurrenceResult r = Expand(e);
        Assert.Equal(3, r.Occurrences.Count);
        Assert.Equal(PimWarningCode.LeapSecondSkipped, Assert.Single(r.Warnings).Code);
    }

    [Fact]
    public void An_end_past_year_9999_is_warned()
    {
        CalendarEvent e = Event("BEGIN:VEVENT\nUID:y\nDTSTART:99991230T090000\nDURATION:P3D\nRRULE:FREQ=DAILY;COUNT=2\nEND:VEVENT");
        OccurrenceResult r = Expand(e);
        Assert.Equal(2, r.Occurrences.Count);
        Assert.Null(r.Occurrences[1].End);
        Assert.Equal(PimWarningCode.OccurrenceEndOutOfRange, Assert.Single(r.Warnings).Code);
    }

    [Fact]
    public void A_moved_override_left_out_by_max_occurrences_sets_truncated()
    {
        // Window 29–31 Dec holds three occurrences; MaxOccurrences 3. The 5 Jan occurrence is moved to 30 Dec 14:00.
        CalendarEvent e = Event("BEGIN:VEVENT\nUID:t\nDTSTART:20261201T090000Z\nDTEND:20261201T100000Z\nRRULE:FREQ=DAILY\nEND:VEVENT\n"
            + "BEGIN:VEVENT\nUID:t\nRECURRENCE-ID:20270105T090000Z\nDTSTART:20261230T140000Z\nDTEND:20261230T150000Z\nEND:VEVENT");
        OccurrenceResult r = Expand(e, new CalendarTimeOptions { UseSystemTimeZones = false, MaxOccurrences = 3 },
            new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(3, r.Occurrences.Count);
        Assert.True(r.Truncated);
        Assert.Equal("MaxOccurrences (3) reached.", r.Reason);
    }

    // ---- VTIMEZONE observances -------------------------------------------------------------------------------

    [Fact]
    public void An_incomplete_observance_and_an_unsupported_observance_rule_are_warned()
    {
        CalendarReadResult r = Read("BEGIN:VTIMEZONE\nTZID:Test\nBEGIN:STANDARD\nDTSTART:19701025T030000\nTZOFFSETTO:+0100\nEND:STANDARD\n"
            + "BEGIN:DAYLIGHT\nDTSTART:19700329T020000\nTZOFFSETFROM:+0100\nTZOFFSETTO:+0200\nRRULE:FREQ=YEARLY;RSCALE=HEBREW;BYMONTH=7\nEND:DAYLIGHT\nEND:VTIMEZONE");
        PimWarning a = Assert.Single(r.Warnings, x => x.Code == PimWarningCode.TimeZoneObservanceIncomplete);
        Assert.Equal(6, a.LineNumber);
        Assert.Contains("TZOFFSETFROM", a.Message);
        PimWarning b = Assert.Single(r.Warnings, x => x.Code == PimWarningCode.TimeZoneRuleIgnored);
        Assert.Equal(14, b.LineNumber);
    }

    // ---- Scheduling -------------------------------------------------------------------------------------------

    [Fact]
    public void A_journal_or_free_busy_in_a_scheduling_message_is_a_problem()
    {
        CalendarObject c = CalendarReader.Read(Crlf("BEGIN:VCALENDAR\nVERSION:2.0\nPRODID:-//t//EN\nMETHOD:PUBLISH\nBEGIN:VJOURNAL\nUID:j\nEND:VJOURNAL\n"
            + "BEGIN:VFREEBUSY\nUID:f\nEND:VFREEBUSY\nEND:VCALENDAR")).Calendars.Single();
        SchedulingMessage m = SchedulingMessage.From(c)!;
        Assert.Empty(m.Items);
        // 0.3.0: PUBLISH is checked too, so "no VEVENT or VTODO" is a third problem.
        Assert.Equal(3, m.Problems.Count);
        Assert.Contains(m.Problems, p => p.LineNumber == 5 && p.Message.StartsWith("VJOURNAL"));
        Assert.Contains(m.Problems, p => p.LineNumber == 8 && p.Message.StartsWith("VFREEBUSY"));
    }

    // ---- vCard -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(VCardVersion.V30)]
    [InlineData(VCardVersion.V40)]
    public void Begin_and_end_lines_inside_a_card_are_written(VCardVersion version)
    {
        VCard card = One("BEGIN:VCARD\nVERSION:3.0\nFN:Asha\nN:;Asha;;;\nBEGIN:X-NOTE\nX-TEXT:kept\nEND:X-NOTE\nEND:VCARD");
        var o = new VCardWriterOptions { Version = version };
        string written = VCardWriter.WriteToString(new[] { card }, o);
        Assert.Contains("\r\nBEGIN:X-NOTE\r\nX-TEXT:kept\r\nEND:X-NOTE\r\nEND:VCARD", written);
    }

    [Fact]
    public void A_second_version_line_is_warned_when_read_and_written()
    {
        VCardReadResult r = VCardReader.Read(Crlf("BEGIN:VCARD\nVERSION:3.0\nFN:Asha\nN:;Asha;;;\nVERSION:4.0\nEND:VCARD"));
        PimWarning w = Assert.Single(r.Warnings);
        Assert.Equal(PimWarningCode.DuplicateProperty, w.Code);
        Assert.Equal(5, w.LineNumber);
        var o = new VCardWriterOptions();
        string written = VCardWriter.WriteToString(r.Cards, o);
        Assert.Single(written.Split("\r\n"), l => l.StartsWith("VERSION:"));
        Assert.Contains(o.ConversionNotes, n => n.Code == PimWarningCode.DuplicateProperty && n.Message.Contains("VERSION"));
    }
    // ---- D-511: Auditor-2 stage 5 (PV-01, PV-02, PV-07) and the all-day EXDATE in the moved-overrides pass -----------

    private static VCardReadResult Vcf(string version, string lines)
        => VCardReader.Read(Crlf("BEGIN:VCARD\nVERSION:" + version + "\nN:Audit;Probe;;;\nFN:Probe Audit\n" + lines + "\nEND:VCARD"));

    [Fact]
    public void A_qp_soft_break_before_a_folded_line_keeps_the_space_in_a_21_card()
    {
        // RFC 2045 (and Python's quopri): "Ward=" CRLF " 41" is a soft break, then " 41". 0.1.0 read "WardA bed 12".
        VCardReadResult r = Vcf("2.1", "NOTE;ENCODING=QUOTED-PRINTABLE:Ward=\n 41 bed 12\nTEL;ENCODING=QUOTED-PRINTABLE:line2=\n continued");
        Assert.Equal("Ward 41 bed 12", r.Cards[0].Find("NOTE")!.Value);
        Assert.Equal("line2 continued", r.Cards[0].Find("TEL")!.Value);
        Assert.Empty(r.Warnings);
        string written = VCardWriter.WriteToString(r.Cards, new VCardWriterOptions());
        Assert.Contains("\r\nNOTE:Ward 41 bed 12\r\n", written);
    }

    [Fact]
    public void A_qp_soft_break_before_a_folded_line_is_warned_in_a_30_card()
    {
        // RFC 2425 unfolding (the space goes) is this version's rule, so the value stays as 0.1.0 read it, with a warning.
        VCardReadResult r = Vcf("3.0", "NOTE;ENCODING=QUOTED-PRINTABLE:Ward=\n 41 bed 12");
        Assert.Equal("WardA bed 12", r.Cards[0].Find("NOTE")!.Value);
        PimWarning w = Assert.Single(r.Warnings);
        Assert.Equal(PimWarningCode.QuotedPrintableFolded, w.Code);
        Assert.Equal(6, w.LineNumber);
    }

    [Fact]
    public void A_21_fold_keeps_its_space_and_other_versions_do_not()
    {
        // vCard 2.1 §2.1.3 folds by RFC 822, whose unfolding keeps the whitespace (RFC 822 §3.1.1).
        VCard c21 = Vcf("2.1", "ADR;HOME:;;12 MG Road;Pune;;411045;\n India\nNOTE:Allergic to\n penicillin\nX-TAB:a\n\tb").Cards[0];
        Assert.Equal("Allergic to penicillin", c21.Find("NOTE")!.Value);
        Assert.Equal(";;12 MG Road;Pune;;411045; India", c21.Find("ADR")!.Value);
        Assert.Equal("a\tb", c21.Find("X-TAB")!.Value);
        Assert.Equal("Allergic topenicillin", Vcf("3.0", "NOTE:Allergic to\n penicillin").Cards[0].Find("NOTE")!.Value); // RFC 2425
        Assert.Equal("Allergic topenicillin", Vcf("4.0", "NOTE:Allergic to\n penicillin").Cards[0].Find("NOTE")!.Value); // RFC 6350
    }

    [Fact]
    public void An_unusual_kept_21_fold_space_is_warned()
    {
        // D-514: kept, never altered; warned when it is next to other whitespace or starts the value.
        VCardReadResult r = Vcf("2.1", "NOTE:Allergic to \n penicillin\nX-A:\n lead\nX-B:plain\n fold");
        Assert.Equal("Allergic to  penicillin", r.Cards[0].Find("NOTE")!.Value);
        Assert.Equal(" lead", r.Cards[0].Find("X-A")!.Value);
        Assert.Equal("plain fold", r.Cards[0].Find("X-B")!.Value);
        PimWarning[] w = r.Warnings.Where(x => x.Code == PimWarningCode.FoldWhitespaceKept).ToArray();
        Assert.Equal(new int?[] { 6, 8 }, w.Select(x => x.LineNumber).ToArray()); // not the ordinary fold at line 10
        Assert.Empty(Vcf("2.1", "NOTE:Allergic to\n penicillin").Warnings);
    }

    [Fact]
    public void A_21_base64_photo_on_indented_lines_still_decodes()
    {
        VCard c = Vcf("2.1", "PHOTO;ENCODING=BASE64;TYPE=GIF:\n R0lG\n ODlh\n").Cards[0];
        // The fold record skips base64 data, so a 2.1 photo on indented lines decodes as before.
        Assert.Equal(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, c.Find("PHOTO")!.Binary!.Value.ToArray());
        // In the same card, a folded text value keeps its space (this line fails on 0.1.0).
        Assert.Equal("Allergic to penicillin", Vcf("2.1", "PHOTO;ENCODING=BASE64;TYPE=GIF:\n R0lG\n ODlh\n\nNOTE:Allergic to\n penicillin").Cards[0].Find("NOTE")!.Value);
    }

    // 0.3.0: the 0.2.0 test "An_rfc5546_method_that_is_not_described_is_a_problem" is replaced by Rfc5546MethodTests,
    // which checks those methods against the RFC 5546 §3.2 tables.

    [Fact]
    public void A_moved_override_of_a_day_excluded_by_an_all_day_exdate_is_left_out()
    {
        // EXDATE;VALUE=DATE on a date-time series excludes the whole day. The 5 Jan occurrence (outside the window) is
        // moved into it; 0.1.0's moved-overrides pass ignored the all-day EXDATE and showed it.
        CalendarEvent e = Event("BEGIN:VEVENT\nUID:x\nDTSTART:20261201T090000Z\nDTEND:20261201T100000Z\nRRULE:FREQ=DAILY\nEXDATE;VALUE=DATE:20270105\nEND:VEVENT\n"
            + "BEGIN:VEVENT\nUID:x\nRECURRENCE-ID:20270105T090000Z\nDTSTART:20261230T140000Z\nDTEND:20261230T150000Z\nEND:VEVENT");
        OccurrenceResult r = Expand(e, null, new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(new[] { "2026-12-29", "2026-12-30", "2026-12-31" }, Starts(r));
        Assert.DoesNotContain(r.Occurrences, o => o.Override is not null);
        Assert.Equal(PimWarningCode.OverrideExcluded, Assert.Single(r.Warnings).Code);
    }
    // ---- D-516 F-2: the same RFC 822 rule in vCalendar 1.0 (the calendar reader shares the line reader) -------------

    private static CalendarReadResult VCal(string version, string eventLines)
        => CalendarReader.Read(Crlf("BEGIN:VCALENDAR\nVERSION:" + version + "\nBEGIN:VEVENT\nUID:v1\n" + eventLines + "\nEND:VEVENT\nEND:VCALENDAR"));

    [Fact]
    public void A_qp_soft_break_before_a_folded_line_keeps_the_space_in_a_vcalendar_10()
    {
        // vCalendar 1.0 folds by RFC 822; RFC 2045 (and Python's quopri) read "Ward=" CRLF " 41" as "Ward 41". r1 read "WardA bed 12".
        CalendarReadResult r = VCal("1.0", "DESCRIPTION;ENCODING=QUOTED-PRINTABLE:Ward=\n 41 bed 12\nSUMMARY:Ward round\n review");
        CalendarEvent e = r.Calendars.Single().Events.Single();
        Assert.Equal("Ward 41 bed 12", e.Description);
        Assert.Equal("Ward round review", e.Summary);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void A_qp_soft_break_before_a_folded_line_is_warned_in_icalendar_20()
    {
        // RFC 5545 §3.1 unfolding (the space goes) is 2.0's rule, so the value stays as read, with a warning. r1 was silent.
        CalendarReadResult r = VCal("2.0", "DESCRIPTION;ENCODING=QUOTED-PRINTABLE:Ward=\n 41 bed 12");
        Assert.Equal("WardA bed 12", r.Calendars.Single().Events.Single().Description);
        PimWarning w = Assert.Single(r.Warnings);
        Assert.Equal(PimWarningCode.QuotedPrintableFolded, w.Code);
        Assert.Equal(6, w.LineNumber);
        Assert.Contains("VERSION:2.0", w.Message);
        // A plain 2.0 fold is unchanged and not warned.
        CalendarReadResult plain = VCal("2.0", "SUMMARY:Ward round\n review");
        Assert.Equal("Ward roundreview", plain.Calendars.Single().Events.Single().Summary);
        Assert.Empty(plain.Warnings);
    }

    [Fact]
    public void An_unusual_kept_vcalendar_10_fold_space_is_warned()
    {
        CalendarReadResult r = VCal("1.0", "SUMMARY:Ward round \n review");
        Assert.Equal("Ward round  review", r.Calendars.Single().Events.Single().Summary);
        Assert.Equal(PimWarningCode.FoldWhitespaceKept, Assert.Single(r.Warnings).Code);
    }
    // ---- D-518 R-1: the calendar's VERSION decides even when it comes after the events -----------------------------

    [Fact]
    public void A_vcalendar_10_whose_version_comes_after_the_event_still_keeps_fold_spaces()
    {
        // r2 read "Allergic topenicillin" here with no warning (the 2.0 rule, because VERSION had not been read yet).
        CalendarReadResult r = CalendarReader.Read(Crlf("BEGIN:VCALENDAR\nPRODID:-//t//EN\nBEGIN:VEVENT\nUID:v1\nSUMMARY:Allergic to\n penicillin\n"
            + "DESCRIPTION;ENCODING=QUOTED-PRINTABLE:Ward=\n 41 bed 12\nEND:VEVENT\nVERSION:1.0\nEND:VCALENDAR"));
        CalendarEvent e = r.Calendars.Single().Events.Single();
        Assert.Equal("Allergic to penicillin", e.Summary);
        Assert.Equal("Ward 41 bed 12", e.Description);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void Each_calendar_in_a_file_unfolds_by_its_own_version_even_after_a_missing_end()
    {
        // The first calendar (2.0) leaves a VALARM unclosed; the second (1.0, VERSION last) must still be read as 1.0.
        CalendarReadResult r = CalendarReader.Read(Crlf("BEGIN:VCALENDAR\nVERSION:2.0\nBEGIN:VEVENT\nUID:a\nSUMMARY:Allergic to\n penicillin\n"
            + "BEGIN:VALARM\nACTION:DISPLAY\nEND:VEVENT\nEND:VCALENDAR\n"
            + "BEGIN:VCALENDAR\nBEGIN:VEVENT\nUID:b\nSUMMARY:Allergic to\n penicillin\nEND:VEVENT\nVERSION:1.0\nEND:VCALENDAR"));
        Assert.Equal("Allergic topenicillin", r.Calendars[0].Events.Single().Summary); // RFC 5545
        Assert.Equal("Allergic to penicillin", r.Calendars[1].Events.Single().Summary); // RFC 822 (vCalendar 1.0)
    }

    [Fact]
    public void A_calendar_with_no_version_unfolds_as_20_and_says_so_for_a_soft_break()
    {
        CalendarReadResult r = CalendarReader.Read(Crlf("BEGIN:VCALENDAR\nBEGIN:VEVENT\nUID:n\nDESCRIPTION;ENCODING=QUOTED-PRINTABLE:Ward=\n 41 bed 12\nEND:VEVENT\nEND:VCALENDAR"));
        Assert.Equal("WardA bed 12", r.Calendars.Single().Events.Single().Description);
        PimWarning w = Assert.Single(r.Warnings);
        Assert.Equal(PimWarningCode.QuotedPrintableFolded, w.Code);
        Assert.Contains("the calendar has no VERSION", w.Message);
    }
}

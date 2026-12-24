using System.Text;
using Chuvadi.Pim.Calendars;
using static Chuvadi.Pim.Tests.Helpers;

namespace Chuvadi.Pim.Tests;

public class CalendarReadTests
{
    internal static CalendarObject Cal(string text, CalendarReaderOptions? o = null) => CalendarReader.Read(Crlf(text), o).Calendars.Single();

    [Fact]
    public void Reads_an_outlook_invite()
    {
        CalendarObject c = Cal(CalendarTestData.OutlookInvite);
        Assert.Equal("REQUEST", c.Method);
        Assert.Single(c.TimeZones);
        Assert.Equal(2, c.Events.Count);
        CalendarEvent master = c.Events.Single(e => e.RecurrenceId is null);
        Assert.Equal("Weekly review", master.Summary);
        Assert.Equal("Agenda:\n1. Budget, plan\n2. Next steps\n", master.Description);
        Assert.Equal("<html><body><p>Agenda</p></body></html>", master.HtmlDescription);
        Assert.Equal("Room 4", master.Location);
        Assert.Equal(1, master.Sequence);
        Assert.Equal(5, master.Priority);
        Assert.Equal("priya.nair@example.com", master.Organizer!.Address);
        Assert.Equal("Priya Nair", master.Organizer.CommonName);
        CalendarAddress a = master.Attendees.Single();
        Assert.Equal("REQ-PARTICIPANT", a.Role);
        Assert.Equal("NEEDS-ACTION", a.ParticipationStatus);
        Assert.True(a.Rsvp);
        Assert.Equal(CalendarDateTimeKind.Zoned, master.Start!.Value.Kind);
        Assert.Equal("Eastern Standard Time", master.Start.Value.TimeZoneId);
        Assert.Equal(new DateTime(2026, 11, 3, 10, 0, 0), master.Start.Value.Value);
        CalendarAlarm alarm = master.Alarms.Single();
        Assert.Equal("DISPLAY", alarm.Action);
        Assert.True(alarm.TriggerOffset!.IsNegative);
        Assert.Equal(15, alarm.TriggerOffset.Minutes);
        Assert.Single(master.Overrides);
        Assert.Equal("Rao, Meena", master.Overrides[0].Attendees[1].CommonName);
        Assert.Equal("TENTATIVE", master.Overrides[0].FindProperty("X-MICROSOFT-CDO-BUSYSTATUS")!.Value);
        Assert.Equal("Every week on Tuesday, until 29 Dec 2026 15:00 UTC, weeks start on Sunday; except 1 date", master.Recurrence!.ToDisplayText()); // D-507: WKST is described
    }

    [Fact]
    public void Outlook_series_expands_with_the_file_time_zone_override_and_exdate()
    {
        CalendarObject c = Cal(CalendarTestData.OutlookInvite);
        CalendarEvent master = c.Events.Single(e => e.RecurrenceId is null);
        var resolver = new CalendarTimeResolver(c, new CalendarTimeOptions { UseSystemTimeZones = false });
        OccurrenceResult r = master.Recurrence!.Expand(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero), resolver);
        Assert.False(r.Truncated);
        string[] got = r.Occurrences.Select(o => o.Start.Instant!.Value.ToString("yyyy-MM-dd HH:mm zzz")).ToArray();
        Assert.Equal(new[]
        {
            "2026-11-03 10:00 -05:00", // DST ended on 1 Nov 2026
            "2026-11-10 10:00 -05:00",
            "2026-11-17 10:00 -05:00",
            "2026-11-24 10:00 -05:00",
            "2026-12-01 10:00 -05:00",
            "2026-12-09 15:00 -05:00", // 8 Dec moved to 9 Dec 15:00 by the override
            "2026-12-15 10:00 -05:00",
            "2026-12-29 10:00 -05:00", // 22 Dec excluded; UNTIL 15:00Z includes 29 Dec 10:00 -05:00
        }, got);
        Assert.Equal(TimeSource.FileTimeZone, r.Occurrences[0].Start.Source);
        Assert.Equal("Weekly review (moved)", r.Occurrences[5].Override!.Summary);
        Assert.Equal(TimeSpan.FromHours(1), r.Occurrences[0].End!.Value.Instant!.Value - r.Occurrences[0].Start.Instant!.Value);
    }

    [Fact]
    public void File_time_zone_daylight_offset_gap_and_overlap()
    {
        CalendarObject c = Cal(CalendarTestData.OutlookInvite);
        var res = new CalendarTimeResolver(c, new CalendarTimeOptions { UseSystemTimeZones = false });
        ResolvedTime R(int y, int mo, int d, int h, int mi)
            => res.Resolve(new CalendarDateTime(CalendarDateTimeKind.Zoned, new DateTime(y, mo, d, h, mi, 0), "Eastern Standard Time", "x"));
        Assert.Equal(TimeSpan.FromHours(-4), R(2026, 7, 1, 12, 0).Instant!.Value.Offset);
        // 8 Mar 2026 02:30 does not exist: the offset before the gap (-05:00) is used, so it is 07:30 UTC.
        Assert.Equal(new DateTime(2026, 3, 8, 7, 30, 0), R(2026, 3, 8, 2, 30).Instant!.Value.UtcDateTime);
        // 1 Nov 2026 01:30 happens twice: the first one (-04:00).
        Assert.Equal(TimeSpan.FromHours(-4), R(2026, 11, 1, 1, 30).Instant!.Value.Offset);
        Assert.Equal(TimeSpan.FromHours(-5), R(2026, 11, 1, 2, 30).Instant!.Value.Offset);
    }

    [Fact]
    public void Google_invite_conference_all_day_and_weekdays()
    {
        CalendarObject c = Cal(CalendarTestData.GoogleInvite);
        CalendarEvent standup = c.Events[0];
        Assert.Equal(new[] { "https://meet.example.com/abc-defg-hij" }, standup.Conferences);
        Assert.Equal("Every week on weekdays", standup.Recurrence!.ToDisplayText());
        var res = new CalendarTimeResolver(c);
        OccurrenceResult r = standup.Recurrence.Expand(new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), res);
        Assert.Equal(5, r.Occurrences.Count);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 9, 30, 0, TimeSpan.FromMinutes(330)), r.Occurrences[0].Start.Instant);
        CalendarEvent holiday = c.Events[1];
        Assert.True(holiday.Start!.Value.IsDate);
        OccurrenceResult h = holiday.Recurrence!.Expand(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2029, 1, 1, 0, 0, 0, TimeSpan.Zero), res);
        Assert.Equal(new[] { 2026, 2027, 2028 }, h.Occurrences.Select(o => o.Start.Value.Value.Year));
        Assert.Equal(TimeSource.Date, h.Occurrences[0].Start.Source);
        Assert.Equal(new DateTime(2026, 12, 26), h.Occurrences[0].End!.Value.Value.Value);
        Assert.Equal("Every year", holiday.Recurrence.ToDisplayText());
    }

    [Fact]
    public void System_time_zone_fallback_and_switching_it_off()
    {
        CalendarObject c = Cal("BEGIN:VCALENDAR\nVERSION:2.0\nBEGIN:VEVENT\nUID:1\nDTSTART;TZID=Asia/Kolkata:20261130T093000\nEND:VEVENT\nEND:VCALENDAR");
        CalendarDateTime start = c.Events.Single().Start!.Value;
        ResolvedTime on = new CalendarTimeResolver(c).Resolve(start);
        Assert.Equal(TimeSource.SystemTimeZone, on.Source);
        Assert.Equal(TimeSpan.FromMinutes(330), on.Instant!.Value.Offset);
        ResolvedTime off = new CalendarTimeResolver(c, new CalendarTimeOptions { UseSystemTimeZones = false }).Resolve(start);
        Assert.Equal(TimeSource.Unresolved, off.Source);
        Assert.Null(off.Instant);
        Assert.Contains("switched off", off.Problem);
        ResolvedTime unknown = new CalendarTimeResolver(c).Resolve(new CalendarDateTime(CalendarDateTimeKind.Zoned, start.Value, "Nowhere/Never", "x"));
        Assert.Equal(TimeSource.Unresolved, unknown.Source);
        ResolvedTime moz = new CalendarTimeResolver(c).Resolve(new CalendarDateTime(CalendarDateTimeKind.Zoned, start.Value, "/mozilla.org/20050126_1/Asia/Kolkata", "x"));
        Assert.Equal(TimeSource.SystemTimeZone, moz.Source);
    }

    [Fact]
    public void Floating_times_have_no_instant_unless_a_zone_is_given()
    {
        CalendarObject c = Cal("BEGIN:VCALENDAR\nVERSION:2.0\nBEGIN:VEVENT\nUID:1\nDTSTART:20261130T093000\nEND:VEVENT\nEND:VCALENDAR");
        CalendarDateTime s = c.Events.Single().Start!.Value;
        Assert.Equal(CalendarDateTimeKind.Floating, s.Kind);
        Assert.Null(new CalendarTimeResolver(c).Resolve(s).Instant);
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        Assert.Equal(TimeSpan.FromMinutes(330), new CalendarTimeResolver(c, new CalendarTimeOptions { FloatingTimeZone = tz }).Resolve(s).Instant!.Value.Offset);
    }

    [Fact]
    public void Utc_rdate_and_exdate_and_count()
    {
        CalendarObject c = Cal(Helpers.Lf("""
            BEGIN:VCALENDAR
            VERSION:2.0
            BEGIN:VEVENT
            UID:x
            DTSTART:20260105T090000Z
            DURATION:PT30M
            RRULE:FREQ=DAILY;COUNT=5
            EXDATE:20260107T090000Z
            RDATE:20260120T140000Z,20260121T140000Z
            END:VEVENT
            END:VCALENDAR
            """));
        CalendarEvent e = c.Events.Single();
        OccurrenceResult r = e.Recurrence!.Expand(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, new CalendarTimeResolver(c));
        Assert.Equal(new[] { 5, 6, 8, 9, 20, 21 }, r.Occurrences.Select(o => o.Start.Instant!.Value.Day));
        Assert.Equal(TimeSpan.FromMinutes(30), r.Occurrences[0].End!.Value.Instant!.Value - r.Occurrences[0].Start.Instant!.Value);
        Assert.Equal("Every day, 5 times; also 2 more dates; except 1 date", e.Recurrence.ToDisplayText());
    }

    [Fact]
    public void Window_keeps_an_occurrence_that_started_before_it()
    {
        CalendarObject c = Cal("BEGIN:VCALENDAR\nVERSION:2.0\nBEGIN:VEVENT\nUID:x\nDTSTART:20260105T220000Z\nDTEND:20260106T020000Z\nRRULE:FREQ=DAILY\nEND:VEVENT\nEND:VCALENDAR");
        OccurrenceResult r = c.Events.Single().Recurrence!.Expand(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero), new CalendarTimeResolver(c));
        Assert.Equal(new DateTime(2026, 2, 28, 22, 0, 0), r.Occurrences.Single().Start.Instant!.Value.UtcDateTime);
    }

    [Fact]
    public void Caps_stop_expansion_and_say_so()
    {
        CalendarObject never = Cal("BEGIN:VCALENDAR\nVERSION:2.0\nBEGIN:VEVENT\nUID:x\nDTSTART:20260105T090000Z\nRRULE:FREQ=SECONDLY;BYMONTH=2;BYMONTHDAY=30\nEND:VEVENT\nEND:VCALENDAR");
        var sw = CpuWatch.StartNew();
        OccurrenceResult r = never.Events.Single().Recurrence!.Expand(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, new CalendarTimeResolver(never));
        Assert.True(r.Truncated);
        Assert.Contains("MaxRecurrenceIterations", r.Reason);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), sw.Elapsed.ToString());
        CalendarObject daily = Cal("BEGIN:VCALENDAR\nVERSION:2.0\nBEGIN:VEVENT\nUID:x\nDTSTART:20260105T090000Z\nRRULE:FREQ=DAILY\nEND:VEVENT\nEND:VCALENDAR");
        OccurrenceResult d = daily.Events.Single().Recurrence!.Expand(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, new CalendarTimeResolver(daily, new CalendarTimeOptions { MaxOccurrences = 10 }));
        Assert.Equal(10, d.Occurrences.Count);
        Assert.True(d.Truncated);
    }

    [Fact]
    public void Far_window_on_an_old_minutely_rule_jumps_ahead()
    {
        CalendarObject c = Cal("BEGIN:VCALENDAR\nVERSION:2.0\nBEGIN:VEVENT\nUID:x\nDTSTART:20000101T000000Z\nRRULE:FREQ=MINUTELY;INTERVAL=15\nEND:VEVENT\nEND:VCALENDAR");
        OccurrenceResult r = c.Events.Single().Recurrence!.Expand(new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 27, 1, 0, 0, TimeSpan.Zero), new CalendarTimeResolver(c));
        Assert.False(r.Truncated);
        Assert.Equal(new[] { 0, 15, 30, 45 }, r.Occurrences.Select(o => o.Start.Instant!.Value.Minute));
    }

    [Fact]
    public void Rscale_and_invalid_rules_are_kept_not_expanded()
    {
        CalendarObject c = Cal("BEGIN:VCALENDAR\nVERSION:2.0\nBEGIN:VEVENT\nUID:x\nDTSTART:20260105T090000Z\nRRULE:RSCALE=HIJRI;FREQ=YEARLY;BYMONTH=9\nEND:VEVENT\nBEGIN:VEVENT\nUID:y\nDTSTART:20260105T090000Z\nRRULE:FREQ=DAILY;COUNT=2;UNTIL=20260110T000000Z\nEND:VEVENT\nEND:VCALENDAR");
        RecurrenceRule h = c.Events[0].Recurrence!.Rules.Single();
        Assert.False(h.IsSupported);
        Assert.Contains("HIJRI", h.ToDisplayText());
        OccurrenceResult r = c.Events[0].Recurrence!.Expand(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, new CalendarTimeResolver(c));
        Assert.Single(r.Occurrences); // DTSTART only
        Assert.Contains("HIJRI", r.Reason);
        Assert.False(c.Events[1].Recurrence!.Rules.Single().IsValid);
    }

    [Theory]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;UNTIL=20261231", "Every 2 weeks on Monday and Wednesday, until 31 Dec 2026")]
    [InlineData("FREQ=MONTHLY;BYDAY=-1FR", "Every month on the last Friday")]
    [InlineData("FREQ=YEARLY;BYMONTH=4;BYDAY=1SU;COUNT=10", "Every year on the first Sunday of April, 10 times")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=15", "Every month on day 15")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=-1", "Every month on the last day")]
    [InlineData("FREQ=YEARLY;BYMONTH=7;BYMONTHDAY=4", "Every year on 4 July")]
    [InlineData("FREQ=DAILY;BYHOUR=9,17;BYMINUTE=0", "Every day at 09:00 and 17:00")]
    [InlineData("FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1", "Every month on weekdays, only the last of those in each month")]
    [InlineData("FREQ=MINUTELY;INTERVAL=15;COUNT=1", "Every 15 minutes, once")]
    public void Display_text(string rule, string text)
        => Assert.Equal(text, RecurrenceRule.Parse(rule, null).ToDisplayText());

    [Fact]
    public void Calendar_names_are_kept_as_written()
    {
        CalendarObject c = Cal("BEGIN:VCALENDAR\nBEGIN: VEVENT \nSUMMARY ;LANGUAGE =en:Spaced\nEND:VEVENT\nEND:VCALENDAR");
        CalendarEvent e = c.Events.Single();
        Assert.Equal(" VEVENT ", e.Name);
        Assert.Equal("Spaced", e.Summary);
        Assert.Equal("SUMMARY ", e.Properties.Single().Name);
        Assert.Equal("LANGUAGE ", e.Properties.Single().Parameters.Single().Name);
        Assert.Equal("en", e.Properties.Single().GetParameter("language"));
    }

    [Fact]
    public void Vcalendar_10_with_quoted_printable_and_fallback_encoding()
    {
        var w1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        byte[] b = w1252.GetBytes(Crlf("BEGIN:VCALENDAR\nVERSION:1.0\nBEGIN:VEVENT\nSUMMARY;ENCODING=QUOTED-PRINTABLE:Caf=E9 =\nmeeting\nLOCATION:Café\nDTSTART:20261201T100000\nEND:VEVENT\nEND:VCALENDAR"));
        CalendarReadResult r = CalendarReader.Read(b);
        Assert.Equal(EncodingSource.Fallback, r.EncodingSource);
        Assert.Equal("Café meeting", r.Calendars.Single().Events.Single().Summary);
        Assert.Equal("Café", r.Calendars.Single().Events.Single().Location);
    }

    [Fact]
    public void Icalendar_bytes_are_utf8_by_specification()
    {
        CalendarReadResult r = CalendarReader.Read(new UTF8Encoding(false).GetBytes(Crlf("BEGIN:VCALENDAR\nVERSION:2.0\nBEGIN:VEVENT\nSUMMARY:தேநீர்\nEND:VEVENT\nEND:VCALENDAR")));
        Assert.Equal(EncodingSource.Specification, r.EncodingSource);
        Assert.Equal("தேநீர்", r.Calendars.Single().Events.Single().Summary);
    }

    [Fact]
    public void Lenient_structure_and_warnings()
    {
        CalendarReadResult r = CalendarReader.Read(Crlf("junk\nBEGIN:VEVENT\nSUMMARY:no calendar around me\nDTSTART:2026-12-01\nbroken\nEND:VEVENT\nEND:VTODO\nBEGIN:VCALENDAR\nBEGIN:VEVENT\nSUMMARY:unclosed\nEND:VCALENDAR"));
        Assert.Equal(2, r.Calendars.Count);
        Assert.Equal("no calendar around me", r.Calendars[0].Events.Single().Summary);
        Assert.Equal("unclosed", r.Calendars[1].Events.Single().Summary);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.LineOutsideComponent && w.LineNumber == 1);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.InvalidValue && w.LineNumber == 4);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.MalformedLine && w.LineNumber == 5);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.UnmatchedEnd && w.LineNumber == 7);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.MissingEnd && w.LineNumber == 9);
        Assert.Throws<PimFormatException>(() => CalendarReader.Read(Crlf("BEGIN:VCALENDAR\nbroken\nEND:VCALENDAR"), new CalendarReaderOptions { Strict = true }));
        Assert.Throws<PimFormatException>(() => CalendarReader.Read("nothing"));
    }

    [Fact]
    public void Limits_and_binary_attachment_cap()
    {
        void L(string name, string text, CalendarReaderOptions o) => Assert.Equal(name, Assert.Throws<PimLimitExceededException>(() => CalendarReader.Read(Crlf(text), o)).LimitName);
        L("MaxComponents", "BEGIN:VCALENDAR\nBEGIN:VEVENT\nEND:VEVENT\nEND:VCALENDAR", new CalendarReaderOptions { MaxComponents = 1 });
        L("MaxNestingDepth", string.Concat(Enumerable.Repeat("BEGIN:X\n", 9)), new CalendarReaderOptions());
        L("MaxPropertiesPerComponent", "BEGIN:VCALENDAR\nA:1\nB:2\nEND:VCALENDAR", new CalendarReaderOptions { MaxPropertiesPerComponent = 1 });
        L("MaxRuleListValues", "BEGIN:VCALENDAR\nBEGIN:VEVENT\nRRULE:FREQ=DAILY;BYHOUR=1,2,3\nEND:VEVENT\nEND:VCALENDAR", new CalendarReaderOptions { MaxRuleListValues = 2 });
        L("MaxInputBytes", "BEGIN:VCALENDAR\nEND:VCALENDAR", new CalendarReaderOptions { MaxInputBytes = 5 });
        string b64 = Convert.ToBase64String(new byte[5000]);
        CalendarReadResult r = CalendarReader.Read(Crlf($"BEGIN:VCALENDAR\nBEGIN:VEVENT\nATTACH;ENCODING=BASE64;VALUE=BINARY;FMTTYPE=application/pdf;X-FILENAME=a.pdf:{b64}\nATTACH:https://example.com/agenda.pdf\nEND:VEVENT\nEND:VCALENDAR"), new CalendarReaderOptions { MaxBinaryBytes = 1000 });
        var atts = r.Calendars.Single().Events.Single().Attachments;
        Assert.True(atts[0].DataOmitted);
        Assert.Equal("a.pdf", atts[0].FileName);
        Assert.Null(atts[0].Uri);
        Assert.Equal("https://example.com/agenda.pdf", atts[1].Uri);
        Assert.Contains(r.Warnings, w => w.Code == PimWarningCode.BinaryOmitted);
        var t = CalendarReaderOptions.ForTrustedInput();
        Assert.True(t.MaxInputBytes is null && t.MaxComponents is null && t.MaxNestingDepth is null && t.MaxBinaryBytes is null && t.MaxRuleListValues is null);
    }

    [Fact]
    public void Deep_components_with_trusted_input_need_no_stack()
    {
        string deep = Crlf("BEGIN:VCALENDAR\n" + string.Concat(Enumerable.Repeat("BEGIN:X\n", 20_000)) + string.Concat(Enumerable.Repeat("END:X\n", 20_000)) + "END:VCALENDAR");
        Exception? failure = null;
        var th = new Thread(() =>
        {
            try { CalendarReader.Read(deep, CalendarReaderOptions.ForTrustedInput()); }
            catch (Exception e) { failure = e; }
        }, 256 * 1024);
        th.Start();
        th.Join();
        Assert.Null(failure);
    }
}

public class CalendarRegressionTests
{
    /// <summary>Found by the long fuzz run: a VTIMEZONE observance with FREQ=SECONDLY made every lookup re-run the budget (21 s).</summary>
    [Fact]
    public void A_zone_that_cannot_be_evaluated_is_tried_once()
    {
        string ics = CalendarTestData.GoogleInvite.Replace("TZOFFSETFROM:+0530", "TZOFFSETFROM:+0530\nRRULE:FREQ=SECONDLY;BYSETPOS=-1").Replace("\n", "\r\n");
        CalendarObject cal = CalendarReader.Read(ics).Calendars.Single();
        var res = new CalendarTimeResolver(cal, new CalendarTimeOptions { MaxRecurrenceIterations = 200_000, MaxOccurrences = 200 });
        var sw = CpuWatch.StartNew();
        OccurrenceResult r = cal.Events[0].Recurrence!.Expand(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2028, 1, 1, 0, 0, 0, TimeSpan.Zero), res);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3), sw.Elapsed.ToString());
        Assert.Equal(200, r.Occurrences.Count);
        Assert.Equal(TimeSource.SystemTimeZone, r.Occurrences[0].Start.Source); // the file's zone failed; the OS zone of that name is used
    }
}

public class CalendarEdgeOfTimeTests
{
    [Theory]
    [InlineData("99981229T000000Z", "FREQ=YEARLY;BYWEEKNO=1,-1;BYDAY=MO")]
    [InlineData("99990101T000000Z", "FREQ=YEARLY;BYYEARDAY=-1")]
    [InlineData("99991231T235959Z", "FREQ=SECONDLY")]
    [InlineData("00010101T000000Z", "FREQ=WEEKLY;WKST=SU;BYDAY=SU,SA")]
    [InlineData("99991201T000000Z", "FREQ=MONTHLY;INTERVAL=7;BYMONTHDAY=-1")]
    public void Rules_at_the_edges_of_the_date_range_stop_cleanly(string dtstart, string rule)
    {
        string ics = $"BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:e\r\nDTSTART:{dtstart}\r\nDTEND:{dtstart}\r\nRRULE:{rule}\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        CalendarObject cal = CalendarReader.Read(ics).Calendars.Single();
        OccurrenceResult r = cal.Events.Single().Recurrence!.Expand(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, new CalendarTimeResolver(cal));
        Assert.NotEmpty(r.Occurrences);
    }

    [Theory]
    [InlineData("+053012", 5 * 3600 + 30 * 60 + 12)] // seconds: allowed by RFC 5545, not by DateTimeOffset
    [InlineData("+1500", 15 * 3600)]                  // beyond ±14 hours
    [InlineData("-1430", -(14 * 3600 + 30 * 60))]
    public void Offsets_that_DateTimeOffset_cannot_carry_give_the_same_instant_in_utc(string offset, int seconds)
    {
        CalendarObject c = CalendarReadTests.Cal($"BEGIN:VCALENDAR\nVERSION:2.0\nBEGIN:VTIMEZONE\nTZID:Odd\nBEGIN:STANDARD\nDTSTART:19700101T000000\nTZOFFSETFROM:{offset}\nTZOFFSETTO:{offset}\nEND:STANDARD\nEND:VTIMEZONE\nBEGIN:VEVENT\nUID:1\nDTSTART;TZID=Odd:20261201T120000\nRRULE:FREQ=DAILY;COUNT=2\nEND:VEVENT\nEND:VCALENDAR\n");
        var resolver = new CalendarTimeResolver(c, new CalendarTimeOptions { UseSystemTimeZones = false });
        ResolvedTime t = resolver.Resolve(c.Events[0].Start!.Value);
        Assert.Equal(TimeSource.FileTimeZone, t.Source);
        Assert.Equal(new DateTime(2026, 12, 1, 12, 0, 0) - TimeSpan.FromSeconds(seconds), t.Instant!.Value.UtcDateTime);
        Assert.Equal(2, c.Events[0].Recurrence!.Expand(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, resolver).Occurrences.Count);
    }
}

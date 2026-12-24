using Chuvadi.Pim.Calendars;
using static Chuvadi.Pim.Tests.Helpers;

namespace Chuvadi.Pim.Tests;

/// <summary>
/// 0.3.0 r4 (D-566): Audit B's findings on 0.3.0 (D-553, CHECK-pim-0.3.0-d553.md), P-1 to P-8. Every test here fails
/// on 0.3.0 (zip 4dc7ffaa…1ab1). Expected values come from the RFCs and the IANA zone rules, not from the code.
/// </summary>
public class OrganizerAuditR4Tests
{
    private static CalendarInviteOptions Options() => new("-//Test//Organiser//EN", new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero));
    private static PimWriteProblem Refused(Action a) => Assert.Throws<PimWriteException>(a).Problem;
    private static string Unfold(string text) => text.Replace("\r\n ", "");

    private static CalendarInvite Rich(int sequence = 1)
    {
        CalendarInvite inv = OrganizerWriterTests.Weekly(sequence);
        inv.Description = "Agenda: cases 1-4";
        inv.Location = "Room 4, Block B";
        inv.Url = "https://example.org/m/1";
        inv.Transparency = "OPAQUE";
        inv.Classification = "PRIVATE";
        inv.Priority = 5;
        inv.Categories.Add("Oncology");
        inv.Conferences.Add(new InviteConference("https://meet.example.org/j/123") { Label = "Join" });
        inv.AdditionalProperties.Add(InviteProperty.Text("CONTACT", "Desk, ext 4100"));
        inv.AdditionalProperties.Add(new InviteProperty("ATTACH", "https://example.org/agenda.pdf"));
        inv.AdditionalProperties.Add(InviteProperty.Text("COMMENT", "Bring films"));
        inv.AdditionalProperties.Add(InviteProperty.Text("X-APP-ROOM", "R4"));
        var xc = new InviteComponent("X-APP-NOTE");
        xc.Properties.Add(InviteProperty.Text("X-KIND", "prep"));
        inv.AdditionalComponents.Add(xc);
        inv.Alarms.Add(InviteAlarm.Before(TimeSpan.FromMinutes(15)));
        return inv;
    }

    private static readonly string[] RichLines =
    {
        "DESCRIPTION:Agenda: cases 1-4", "LOCATION:Room 4\\, Block B", "URL:https://example.org/m/1", "TRANSP:OPAQUE", "CLASS:PRIVATE",
        "PRIORITY:5", "CATEGORIES:Oncology", "CONFERENCE;VALUE=URI;LABEL=Join:https://meet.example.org/j/123",
        "CONTACT:Desk\\, ext 4100", "ATTACH:https://example.org/agenda.pdf", "COMMENT:Bring films", "X-APP-ROOM:R4",
        "BEGIN:X-APP-NOTE", "X-KIND:prep", "END:X-APP-NOTE",
    };

    // ---------- P-1: the cancels carry what a CANCEL may carry, and note the rest ----------

    [Fact]
    public void P1_a_cancelled_occurrence_carries_the_meetings_fields_and_notes_what_it_leaves_out()
    {
        CalendarInvite inv = Rich();
        CalendarDateTime rid = CalendarDateTime.Zoned(new DateTime(2027, 1, 19, 9, 0, 0), "Asia/Kolkata");
        CalendarMessage m = CalendarInviteWriter.CancelOccurrence(inv, rid, false, Options());
        string text = Unfold(m.Text);
        foreach (string line in RichLines) Assert.Contains(line, text);
        Assert.DoesNotContain("BEGIN:VALARM", text);
        Assert.DoesNotContain("RRULE", text);
        Assert.Contains(m.Notes, n => n.Code == PimWarningCode.LeftOutOfMessage && n.Message.Contains("RRULE"));
        Assert.Contains(m.Notes, n => n.Code == PimWarningCode.LeftOutOfMessage && n.Message.Contains("1 alarm(s)"));
    }

    [Fact]
    public void P1_a_cancelled_changed_occurrence_is_written_from_its_own_copy()
    {
        CalendarInvite inv = Rich();
        CalendarDateTime rid = CalendarDateTime.Zoned(new DateTime(2027, 1, 12, 9, 0, 0), "Asia/Kolkata");
        var ov = new CalendarInvite(inv.Uid)
        {
            Sequence = 1, RecurrenceId = rid, Summary = "Moved board", Location = "Hall 2", Organizer = inv.Organizer,
            Start = CalendarDateTime.Zoned(new DateTime(2027, 1, 13, 14, 0, 0), "Asia/Kolkata"),
            End = CalendarDateTime.Zoned(new DateTime(2027, 1, 13, 15, 0, 0), "Asia/Kolkata"),
        };
        ov.Attendees.Add(new InviteAttendee("c@example.org"));
        inv.Overrides.Add(ov);
        string text = Unfold(CalendarInviteWriter.CancelOccurrence(inv, rid, false, Options()).Text);
        Assert.Contains("SUMMARY:Moved board", text);
        Assert.Contains("LOCATION:Hall 2", text);
        Assert.DoesNotContain("Tumour board", text);
        Assert.Contains("ATTENDEE:mailto:c@example.org", text);
        Assert.Contains("DTSTART;TZID=Asia/Kolkata:20270113T140000", text);
    }

    [Fact]
    public void P1_removing_attendees_carries_the_meetings_fields_and_notes_what_it_leaves_out()
    {
        CalendarInvite inv = Rich();
        inv.Status = "CONFIRMED";
        inv.Overrides.Add(new CalendarInvite(inv.Uid) { RecurrenceId = CalendarDateTime.Zoned(new DateTime(2027, 1, 12, 9, 0, 0), "Asia/Kolkata"), Summary = "x", Organizer = inv.Organizer });
        CalendarMessage m = CalendarInviteWriter.RemoveAttendees(inv, new[] { "b@example.org" }, Options());
        string text = Unfold(m.Text);
        foreach (string line in RichLines) Assert.Contains(line, text);
        Assert.Contains("RRULE:FREQ=WEEKLY;COUNT=10", text); // the whole meeting: its recurrence goes with it
        Assert.DoesNotContain("STATUS", text);
        Assert.DoesNotContain("BEGIN:VALARM", text);
        Assert.Single(CalendarReader.Read(m.Text).Calendars[0].Events);
        Assert.Contains(m.Notes, n => n.Message.Contains("STATUS:CONFIRMED"));
        Assert.Contains(m.Notes, n => n.Message.Contains("alarm(s)"));
        Assert.Contains(m.Notes, n => n.Message.Contains("1 changed occurrence(s)"));
    }

    [Fact]
    public void P1_the_whole_meeting_cancel_notes_its_changed_occurrences_and_a_replaced_status()
    {
        CalendarInvite inv = Rich();
        inv.Status = "CONFIRMED";
        inv.Overrides.Add(new CalendarInvite(inv.Uid) { RecurrenceId = CalendarDateTime.Zoned(new DateTime(2027, 1, 12, 9, 0, 0), "Asia/Kolkata"), Summary = "x", Organizer = inv.Organizer });
        CalendarMessage m = CalendarInviteWriter.Cancel(inv, Options());
        string text = Unfold(m.Text);
        foreach (string line in RichLines) Assert.Contains(line, text);
        Assert.Contains("STATUS:CANCELLED", text);
        Assert.Contains(m.Notes, n => n.Message.Contains("1 changed occurrence(s)"));
        Assert.Contains(m.Notes, n => n.Message.Contains("STATUS:CONFIRMED"));
    }

    // ---------- P-2: a lone surrogate is refused, never turned into U+FFFD ----------

    [Fact]
    public void P2_a_lone_surrogate_is_refused_everywhere_it_could_be_written()
    {
        foreach (Action<CalendarInvite> set in new Action<CalendarInvite>[]
                 {
                     i => i.Summary = "a\uD800b",
                     i => i.Description = "end\uDC00",
                     i => i.Attendees[0].CommonName = "A \uD83D",
                     i => i.AdditionalProperties.Add(new InviteProperty("X-RAW", "v\uDFFF")),
                     i => i.Conferences.Add(new InviteConference("https://x.example/j") { Label = "\uD801" }),
                     i => i.Categories.Add("c\uD800"),
                 })
        {
            CalendarInvite inv = OrganizerWriterTests.Meeting();
            set(inv);
            Assert.Equal(PimWriteProblem.CharacterNotWritable, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        }
        Assert.Throws<ArgumentException>(() => InviteProperty.Text("X-T", "a\uD800"));
        CalendarInvite ok = OrganizerWriterTests.Meeting();
        ok.Summary = "a😀b"; // a proper pair is fine
        Assert.Equal("a😀b", CalendarReader.Read(CalendarInviteWriter.Request(ok, Options()).Text).Calendars[0].Events[0].FindProperty("SUMMARY")!.Value);
    }

    // ---------- P-3: a lone CR is refused; CRLF is written as a line break, with a note ----------

    [Fact]
    public void P3_a_lone_carriage_return_is_refused_and_CRLF_is_noted()
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.Summary = "a\rb";
        Assert.Equal(PimWriteProblem.CharacterNotWritable, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv.Summary = "a\r";
        Assert.Equal(PimWriteProblem.CharacterNotWritable, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = OrganizerWriterTests.Meeting();
        inv.Attendees[0].CommonName = "x\ry";
        Assert.Equal(PimWriteProblem.CharacterNotWritable, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = OrganizerWriterTests.Meeting();
        inv.Description = "line 1\r\nline 2";
        CalendarMessage m = CalendarInviteWriter.Request(inv, Options());
        Assert.Equal("line 1\nline 2", CalendarReader.Read(m.Text).Calendars[0].Events[0].FindProperty("DESCRIPTION")!.Value);
        Assert.Contains(m.Notes, n => n.Code == PimWarningCode.UnusualValueWritten && n.Message.StartsWith("DESCRIPTION"));
    }

    // ---------- P-4: what RFC 5545 does not allow is refused; what it allows but is odd is noted ----------

    [Fact]
    public void P4_an_empty_uid_is_refused_and_spaces_around_one_are_noted()
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.Uid = "";
        Assert.Equal(PimWriteProblem.RequiredPropertyMissing, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv.Uid = "   ";
        Assert.Equal(PimWriteProblem.RequiredPropertyMissing, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv.Uid = " u-1 ";
        CalendarMessage m = CalendarInviteWriter.Request(inv, Options());
        Assert.Contains("UID: u-1 \r\n", m.Text);
        Assert.Contains(m.Notes, n => n.Code == PimWarningCode.UnusualValueWritten && n.Message.Contains("UID"));
    }

    [Fact]
    public void P4_an_end_that_is_not_later_than_the_start_is_refused_also_across_zones()
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting(); // 09:00–10:00 Asia/Kolkata
        inv.End = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 8, 0, 0), "Asia/Kolkata");
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv.End = inv.Start; // equal: RFC 5545 §3.8.2.2 says later
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv.End = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 3, 0, 0), "Europe/London"); // 03:00Z, before 03:30Z
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv.End = CalendarDateTime.Utc(new DateTime(2027, 1, 5, 3, 0, 0, DateTimeKind.Utc));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv.End = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 4, 0, 0), "Europe/London"); // 04:00Z, after 03:30Z
        CalendarInviteWriter.Request(inv, Options());
        CalendarInvite day = OrganizerWriterTests.Meeting();
        day.Start = CalendarDateTime.Date(new DateOnly(2027, 1, 5));
        day.End = CalendarDateTime.Date(new DateOnly(2027, 1, 5));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(day, Options())));
        day.End = CalendarDateTime.Date(new DateOnly(2027, 1, 6));
        CalendarInviteWriter.Request(day, Options());
    }

    [Fact]
    public void P4_start_and_end_of_different_value_types_are_refused()
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.End = CalendarDateTime.Date(new DateOnly(2027, 1, 6));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv.End = CalendarDateTime.Floating(new DateTime(2027, 1, 5, 11, 0, 0));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
    }

    [Fact]
    public void P4_a_negative_duration_or_a_timed_duration_on_a_date_is_refused()
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.End = null;
        inv.Duration = CalendarDuration.Create(0, 1, negative: true);
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv.Duration = CalendarDuration.Create(0, 0);
        CalendarInviteWriter.Request(inv, Options()); // zero is a valid duration
        inv.Start = CalendarDateTime.Date(new DateOnly(2027, 1, 5));
        inv.Duration = CalendarDuration.Create(0, 1);
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv.Duration = CalendarDuration.Create(1);
        CalendarInviteWriter.Request(inv, Options());
    }

    [Fact]
    public void P4_addresses_parameters_attendees_and_components_that_cannot_be_valid_are_refused()
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.Attendees[0].Address = "a b@example.org";
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = OrganizerWriterTests.Meeting();
        inv.Attendees[0].AdditionalParameters.Add(new InviteParameter("CN", "Other"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = OrganizerWriterTests.Meeting();
        inv.Attendees.Add(new InviteAttendee("mailto:A@example.org"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = OrganizerWriterTests.Meeting();
        inv.AdditionalComponents.Add(new InviteComponent("VEVENT"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = OrganizerWriterTests.Meeting();
        inv.Categories.Add("");
        inv.Categories.Add("b");
        CalendarMessage m = CalendarInviteWriter.Request(inv, Options());
        Assert.Contains("CATEGORIES:,b", m.Text);
        Assert.Contains(m.Notes, n => n.Code == PimWarningCode.UnusualValueWritten && n.Message.Contains("empty category"));
    }

    // ---------- P-5 (reader): RECURRENCE-IDs that are not occurrences, and RANGE values RFC 5545 does not define ----------

    private static OccurrenceResult Expand(string body)
    {
        CalendarObject cal = CalendarReader.Read(Crlf("BEGIN:VCALENDAR\nVERSION:2.0\nPRODID:-//t//EN\n" + body + "\nEND:VCALENDAR")).Calendars.Single();
        CalendarEvent e = cal.Events.Single(x => x.RecurrenceId is null);
        return e.Recurrence!.Expand(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, new CalendarTimeResolver(cal, new CalendarTimeOptions { UseSystemTimeZones = false }));
    }

    private const string Daily = "BEGIN:VEVENT\nUID:s\nDTSTART:20270104T090000Z\nDTEND:20270104T100000Z\nRRULE:FREQ=DAILY;COUNT=5\nEND:VEVENT\n";

    [Fact]
    public void P5_a_thisandfuture_change_whose_recurrence_id_is_not_an_occurrence_is_warned()
    {
        OccurrenceResult r = Expand(Daily + "BEGIN:VEVENT\nUID:s\nRECURRENCE-ID;RANGE=THISANDFUTURE:20270106T093000Z\nDTSTART:20270106T110000Z\nDTEND:20270106T120000Z\nEND:VEVENT");
        PimWarning w = Assert.Single(r.Warnings, x => x.Code == PimWarningCode.OverrideNotAnOccurrence);
        Assert.Contains("20270106T093000Z", w.Message);
        Assert.Contains("THISANDFUTURE", w.Message);
    }

    [Fact]
    public void P5_a_plain_override_that_is_not_an_occurrence_is_warned_but_one_that_is_is_not()
    {
        OccurrenceResult stray = Expand(Daily + "BEGIN:VEVENT\nUID:s\nRECURRENCE-ID:20270106T093000Z\nDTSTART:20270106T110000Z\nDTEND:20270106T120000Z\nEND:VEVENT");
        Assert.Contains(stray.Warnings, x => x.Code == PimWarningCode.OverrideNotAnOccurrence);
        OccurrenceResult fine = Expand(Daily + "BEGIN:VEVENT\nUID:s\nRECURRENCE-ID:20270106T090000Z\nDTSTART:20270106T110000Z\nDTEND:20270106T120000Z\nEND:VEVENT");
        Assert.DoesNotContain(fine.Warnings, x => x.Code == PimWarningCode.OverrideNotAnOccurrence);
        OccurrenceResult beyond = Expand(Daily + "BEGIN:VEVENT\nUID:s\nRECURRENCE-ID:20270120T090000Z\nDTSTART:20270120T110000Z\nDTEND:20270120T120000Z\nEND:VEVENT");
        Assert.Contains(beyond.Warnings, x => x.Code == PimWarningCode.OverrideNotAnOccurrence); // after COUNT ends: not an occurrence
    }

    [Fact]
    public void P5_thisandprior_is_read_as_a_single_change_and_warned()
    {
        OccurrenceResult r = Expand(Daily + "BEGIN:VEVENT\nUID:s\nRECURRENCE-ID;RANGE=THISANDPRIOR:20270106T090000Z\nDTSTART:20270106T110000Z\nDTEND:20270106T120000Z\nEND:VEVENT");
        Assert.Contains(r.Warnings, x => x.Code == PimWarningCode.RangeNotSupported && x.Message.Contains("THISANDPRIOR"));
        Assert.Equal(new DateTime(2027, 1, 5, 9, 0, 0), r.Occurrences[1].Start.Instant!.Value.UtcDateTime); // earlier ones unchanged
        Assert.Equal(new DateTime(2027, 1, 7, 9, 0, 0), r.Occurrences[3].Start.Instant!.Value.UtcDateTime); // later ones unchanged
    }

    // ---------- P-6: a zone whose system rule cannot be trusted is refused, never written a day out ----------

    /// <summary>
    /// Instants from the IANA rules (tzdata 2025b), worked out by hand. Cairo: DST ends the last Thursday of October at
    /// 24:00 (Friday 00:00). Jerusalem: starts the Friday before the last Sunday of March at 02:00 ("4th Thursday at
    /// 26:00"). Nuuk: starts the last Sunday of March at −1:00 (Saturday 23:00). Santiago: starts the first Saturday of
    /// September at 24:00 (Sunday 00:00).
    /// </summary>
    [Theory]
    [InlineData("Africa/Cairo", "2038-10-28T05:00", "2038-10-28T02:00Z")]     // still +03:00 on the Thursday
    [InlineData("Asia/Jerusalem", "2038-03-25T12:00", "2038-03-25T10:00Z")]   // still +02:00 on the Thursday
    [InlineData("Asia/Tel_Aviv", "2038-03-25T12:00", "2038-03-25T10:00Z")]
    [InlineData("America/Nuuk", "2038-03-28T12:00", "2038-03-28T13:00Z")]     // already −01:00 on the Sunday
    [InlineData("America/Santiago", "2038-09-04T12:00", "2038-09-04T16:00Z")] // still −04:00 on the Saturday
    public void P6_a_zone_is_refused_or_right_after_2037(string tzid, string local, string utc)
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.Start = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 9, 0, 0), tzid);
        inv.End = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 10, 0, 0), tzid);
        CalendarMessage m;
        try { m = CalendarInviteWriter.Request(inv, Options()); }
        catch (PimWriteException ex) when (ex.Problem == PimWriteProblem.TimeZoneNotWritable)
        {
            Assert.Contains(tzid, ex.Message);
            return; // refused, loudly: the app can give its own VTIMEZONE
        }
        CalendarObject cal = CalendarReader.Read(m.Text).Calendars[0];
        var resolver = new CalendarTimeResolver(cal, new CalendarTimeOptions { UseSystemTimeZones = false });
        DateTime l = DateTime.ParseExact(local, "yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        DateTime u = DateTime.SpecifyKind(DateTime.ParseExact(utc, "yyyy-MM-dd'T'HH:mm'Z'", System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc);
        Assert.Equal(u, resolver.Resolve(CalendarDateTime.Zoned(l, tzid)).Instant!.Value.UtcDateTime);
    }

    [Fact]
    public void P6_an_apps_own_vtimezone_is_still_accepted_for_such_a_zone()
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.Start = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 9, 0, 0), "Africa/Cairo");
        inv.End = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 10, 0, 0), "Africa/Cairo");
        inv.TimeZoneDefinitions["Africa/Cairo"] = "BEGIN:VTIMEZONE\r\nTZID:Africa/Cairo\r\nBEGIN:STANDARD\r\nDTSTART:19700101T000000\r\nTZOFFSETFROM:+0200\r\nTZOFFSETTO:+0200\r\nEND:STANDARD\r\nEND:VTIMEZONE\r\n";
        Assert.Contains("TZID:Africa/Cairo", CalendarInviteWriter.Request(inv, Options()).Text);
    }

    // ---------- P-7: false refusals of the zone self-check ----------

    [Theory]
    [InlineData("America/Vancouver", 2027)] // a change of base offset in 2026: its gap is not one .NET reports
    [InlineData("America/Vancouver", 2005)]
    [InlineData("Asia/Khandyga", 2005)]     // a change between local and UTC midnight, 1 Jan 2004
    [InlineData("Asia/Amman", 2005)]
    [InlineData("Pacific/Apia", 2005)]
    public void P7_zones_the_self_check_refused_by_mistake_are_written_and_agree_with_the_system(string tzid, int year)
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.Start = CalendarDateTime.Zoned(new DateTime(year, 1, 5, 9, 0, 0), tzid);
        inv.End = CalendarDateTime.Zoned(new DateTime(year, 1, 5, 10, 0, 0), tzid);
        CalendarObject cal = CalendarReader.Read(CalendarInviteWriter.Request(inv, Options()).Text).Calendars[0];
        var resolver = new CalendarTimeResolver(cal, new CalendarTimeOptions { UseSystemTimeZones = false });
        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById(tzid);
        // Every 5 hours for the next 25 years, from UTC: the written zone's local time maps back to the same instant.
        for (DateTime u = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc); u.Year < year + 25; u = u.AddHours(5))
        {
            TimeSpan o = zone.GetUtcOffset(u);
            DateTime local = DateTime.SpecifyKind(u + o, DateTimeKind.Unspecified);
            if (zone.GetUtcOffset(u.AddHours(-26)) != zone.GetUtcOffset(u.AddHours(26))) continue; // near a change: gaps and overlaps have their own rule
            Assert.Equal(u, resolver.Resolve(CalendarDateTime.Zoned(local, tzid)).Instant!.Value.UtcDateTime);
        }
    }

    // ---------- P-8: FromEvent keeps spellings, and calendar-level properties can be carried ----------

    private const string Received = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Other//EN\r\nX-WR-CALNAME:Board\r\nMETHOD:REQUEST\r\n" +
        "BEGIN:VEVENT\r\nUID:r-1\r\nSEQUENCE:2\r\nDTSTAMP:20270101T000000Z\r\nDTSTART:20270105T090000Z\r\nDTEND:20270105T100000Z\r\n" +
        "RRULE:FREQ=DAILY;COUNT=5\r\nEXDATE:20270106T090000Z,20270107T090000Z\r\nSUMMARY:Board\r\nORGANIZER:mailto:chair@example.org\r\n" +
        "ATTENDEE;RSVP=true;PARTSTAT=ACCEPTED:mailto:a@example.org\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";

    [Fact]
    public void P8_a_received_invite_keeps_its_spellings_and_lines()
    {
        CalendarObject cal = CalendarReader.Read(Received).Calendars[0];
        CalendarInvite inv = CalendarInvite.FromEvent(cal.Events[0]);
        inv.Sequence = 3;
        var o = Options();
        o.CalendarProperties.Add(InviteProperty.From(cal.FindProperty("X-WR-CALNAME")!));
        CalendarMessage m = CalendarInviteWriter.Request(inv, o);
        string text = Unfold(m.Text);
        Assert.Contains("RSVP=true", text);
        Assert.Contains("EXDATE:20270106T090000Z,20270107T090000Z\r\n", text);
        Assert.Contains("X-WR-CALNAME:Board\r\n", text);
        var bad = Options();
        bad.CalendarProperties.Add(new InviteProperty("VERSION", "1.0"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, bad)));
    }

    [Fact]
    public void P8_decline_counter_echoes_the_attendee_line_as_read()
    {
        string counter = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//x//EN\r\nMETHOD:COUNTER\r\nBEGIN:VEVENT\r\nUID:meet-1@example.org\r\nSEQUENCE:0\r\n" +
            "DTSTAMP:20270103T000000Z\r\nDTSTART:20270105T050000Z\r\nDTEND:20270105T060000Z\r\nSUMMARY:x\r\nORGANIZER:mailto:chair@example.org\r\n" +
            "ATTENDEE;X-Z=1;PARTSTAT=TENTATIVE;CN=Ann;ROLE=REQ-PARTICIPANT:mailto:a@example.org\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        SchedulingMessage s = SchedulingMessage.From(CalendarReader.Read(counter).Calendars[0])!;
        string text = Unfold(CalendarInviteWriter.DeclineCounter(s, OrganizerWriterTests.Meeting(), Options()).Text);
        Assert.Contains("ATTENDEE;X-Z=1;PARTSTAT=TENTATIVE;CN=Ann;ROLE=REQ-PARTICIPANT:mailto:a@example.org\r\n", text);
    }
}

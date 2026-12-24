using Chuvadi.Pim.Calendars;

namespace Chuvadi.Pim.Tests;

/// <summary>
/// 0.3.0 r5 (D-614): Auditor-2's findings on r4 (pim-0.3.0-r4-auditor2-check.md), PIM-1 to PIM-4, and the note wording
/// for a THISANDFUTURE cancel found while making the client-check files (D-590). Every test here fails on r4
/// (zip 453e1751…e8fc).
/// </summary>
public class OrganizerAuditR5Tests
{
    private static CalendarInviteOptions Options() => new("-//Test//Organiser//EN", new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero));
    private static PimWriteProblem Refused(Action a) => Assert.Throws<PimWriteException>(a).Problem;
    private static string Unfold(string text) => text.Replace("\r\n ", "");
    private static CalendarDateTime Ist(int month, int day) => CalendarDateTime.Zoned(new DateTime(2027, month, day, 9, 0, 0), "Asia/Kolkata");

    private static string[] Attendees(CalendarMessage m)
        => CalendarReader.Read(m.Text).Calendars[0].Events[0].FindProperties("ATTENDEE").Select(p => p.Value).OrderBy(x => x, StringComparer.Ordinal).ToArray();

    /// <summary>Weekly from Tue 5 Jan 2027 09:00 IST, 10 times, with a@ and b@; the 26 Jan occurrence changed, with its own attendees.</summary>
    private static CalendarInvite WithChanged26Jan(params string[] attendeesOf26Jan)
    {
        CalendarInvite inv = OrganizerWriterTests.Weekly(1);
        var ov = new CalendarInvite(inv.Uid)
        {
            Sequence = 1, RecurrenceId = Ist(1, 26), Organizer = inv.Organizer, Summary = "Changed 26 Jan",
            Start = CalendarDateTime.Zoned(new DateTime(2027, 1, 27, 9, 0, 0), "Asia/Kolkata"),
            End = CalendarDateTime.Zoned(new DateTime(2027, 1, 27, 10, 0, 0), "Asia/Kolkata"),
        };
        foreach (string a in attendeesOf26Jan) ov.Attendees.Add(new InviteAttendee(a));
        inv.Overrides.Add(ov);
        return inv;
    }

    // ---------- PIM-1: a THISANDFUTURE cancel tells everyone it cancels ----------

    [Fact]
    public void PIM1_a_range_cancel_lists_the_attendees_of_a_later_changed_occurrence_and_notes_it()
    {
        CalendarInvite inv = WithChanged26Jan("a@example.org", "b@example.org", "d@example.org");
        CalendarMessage m = CalendarInviteWriter.CancelOccurrence(inv, Ist(1, 12), true, Options());
        Assert.Equal(new[] { "mailto:a@example.org", "mailto:b@example.org", "mailto:d@example.org" }, Attendees(m));
        Assert.Contains(m.Notes, n => n.Code == PimWarningCode.LeftOutOfMessage && n.Message.Contains("1 later changed occurrence(s) (20270126T090000)"));
        Assert.Contains(m.Notes, n => n.Code == PimWarningCode.AddedToMessage && n.Message.Contains("d@example.org"));
    }

    [Fact]
    public void PIM1_a_range_starting_on_a_changed_occurrence_also_tells_the_series_attendees_of_the_later_plain_ones()
    {
        CalendarInvite inv = WithChanged26Jan("a@example.org", "d@example.org"); // b@ is not on 26 Jan, but is on 2 Feb onwards
        CalendarMessage m = CalendarInviteWriter.CancelOccurrence(inv, Ist(1, 26), true, Options());
        Assert.Equal(new[] { "mailto:a@example.org", "mailto:b@example.org", "mailto:d@example.org" }, Attendees(m));
        Assert.Contains(m.Notes, n => n.Code == PimWarningCode.AddedToMessage && n.Message.Contains("b@example.org"));
    }

    [Fact]
    public void PIM1_a_single_occurrence_cancel_still_lists_only_that_occurrences_attendees()
    {
        CalendarInvite inv = WithChanged26Jan("a@example.org", "b@example.org", "d@example.org");
        CalendarMessage m = CalendarInviteWriter.CancelOccurrence(inv, Ist(1, 12), false, Options());
        Assert.Equal(new[] { "mailto:a@example.org", "mailto:b@example.org" }, Attendees(m));
        Assert.DoesNotContain(m.Notes, n => n.Code == PimWarningCode.AddedToMessage);
        // and the range form of the same cancel names d@ (the difference is the range, not the data)
        Assert.Contains("mailto:d@example.org", Attendees(CalendarInviteWriter.CancelOccurrence(inv, Ist(1, 12), true, Options())));
    }

    [Fact]
    public void PIM1_the_note_for_a_range_cancel_says_every_later_occurrence_not_one()
    {
        CalendarMessage m = CalendarInviteWriter.CancelOccurrence(OrganizerWriterTests.Weekly(1), Ist(3, 2), true, Options());
        PimWarning note = Assert.Single(m.Notes, n => n.Message.StartsWith("RRULE"));
        Assert.Contains("every later one (RANGE=THISANDFUTURE)", note.Message);
        Assert.DoesNotContain("one occurrence", note.Message);
        PimWarning single = Assert.Single(CalendarInviteWriter.CancelOccurrence(OrganizerWriterTests.Weekly(1), Ist(3, 2), false, Options()).Notes, n => n.Message.StartsWith("RRULE"));
        Assert.Contains("one occurrence (20270302T090000)", single.Message);
    }

    // ---------- PIM-2: raw properties are checked with the typed fields ----------

    [Fact]
    public void PIM2_a_raw_duration_beside_a_typed_end_is_refused_like_the_typed_pair()
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.AdditionalProperties.Add(new InviteProperty("DURATION", "PT1H"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = OrganizerWriterTests.Meeting();
        inv.End = null;
        inv.Duration = CalendarDuration.Create(0, 1);
        inv.AdditionalProperties.Add(new InviteProperty("DTEND", "20270105T040000Z"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
    }

    [Fact]
    public void PIM2_a_raw_attendee_repeating_a_typed_or_raw_one_is_refused()
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.AdditionalProperties.Add(new InviteProperty("ATTENDEE", "mailto:A@example.org"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = OrganizerWriterTests.Meeting();
        inv.AdditionalProperties.Add(new InviteProperty("ATTENDEE", "mailto:c@example.org"));
        inv.AdditionalProperties.Add(new InviteProperty("ATTENDEE", "mailto:c@example.org"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = OrganizerWriterTests.Meeting();
        inv.AdditionalProperties.Add(new InviteProperty("ATTENDEE", "mailto:c@example.org"));
        Assert.Contains("ATTENDEE:mailto:c@example.org", CalendarInviteWriter.Request(inv, Options()).Text); // a new one is fine
    }

    [Fact]
    public void PIM2_calendar_level_properties_are_refused_inside_the_event()
    {
        foreach (string name in new[] { "VERSION", "PRODID", "METHOD", "CALSCALE" })
        {
            CalendarInvite inv = OrganizerWriterTests.Meeting();
            inv.AdditionalProperties.Add(new InviteProperty(name, "x"));
            Assert.True(Refused(() => CalendarInviteWriter.Request(inv, Options())) == PimWriteProblem.InvalidValue, name);
        }
    }

    [Fact]
    public void PIM2_a_second_rrule_is_written_as_given_with_a_note()
    {
        CalendarInvite inv = OrganizerWriterTests.Weekly();
        inv.AdditionalProperties.Add(new InviteProperty("RRULE", "FREQ=DAILY;COUNT=2"));
        CalendarMessage m = CalendarInviteWriter.Request(inv, Options());
        Assert.Contains("RRULE:FREQ=DAILY;COUNT=2", m.Text);
        Assert.Contains(m.Notes, n => n.Code == PimWarningCode.UnusualValueWritten && n.Message.Contains("RRULE is given 2 times"));
    }

    // ---------- PIM-3: a calendar component is refused at any depth ----------

    [Fact]
    public void PIM3_a_vevent_nested_in_an_x_component_or_an_alarm_is_refused()
    {
        var wrap = new InviteComponent("X-WRAP");
        wrap.Components.Add(new InviteComponent("VEVENT"));
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.AdditionalComponents.Add(wrap);
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));

        var alarm = new InviteComponent("VALARM");
        alarm.Properties.Add(new InviteProperty("ACTION", "AUDIO"));
        alarm.Properties.Add(new InviteProperty("TRIGGER", "-PT5M"));
        var deep = new InviteComponent("X-DEEP");
        deep.Components.Add(new InviteComponent("VTODO"));
        alarm.Components.Add(deep);
        inv = OrganizerWriterTests.Meeting();
        inv.AdditionalComponents.Add(alarm);
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));

        var okWrap = new InviteComponent("X-WRAP");
        var inner = new InviteComponent("X-INNER");
        inner.Properties.Add(InviteProperty.Text("X-K", "v"));
        okWrap.Components.Add(inner);
        inv = OrganizerWriterTests.Meeting();
        inv.AdditionalComponents.Add(okWrap);
        Assert.Contains("BEGIN:X-INNER", CalendarInviteWriter.Request(inv, Options()).Text); // X- inside X- is fine
        var withVersion = new InviteComponent("X-WRAP");
        withVersion.Properties.Add(new InviteProperty("VERSION", "2.0"));
        inv = OrganizerWriterTests.Meeting();
        inv.AdditionalComponents.Add(withVersion);
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
    }

    // ---------- PIM-4: DECLINECOUNTER echoes the attendee line exactly, optional quotes included ----------

    [Fact]
    public void PIM4_decline_counter_keeps_the_attendee_line_as_read_quotes_and_all()
    {
        const string attendee = "ATTENDEE;x-z=\"a:b;c\";PARTSTAT=TENTATIVE;CN=\"Ann ^'Q^' Lee\";DELEGATED-FROM=\"mailto:x@example.org\":MAILTO:Ann@Example.org";
        string counter = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//x//EN\r\nMETHOD:COUNTER\r\nBEGIN:VEVENT\r\nUID:meet-1@example.org\r\nSEQUENCE:0\r\n" +
            "DTSTAMP:20270103T000000Z\r\nDTSTART:20270105T050000Z\r\nDTEND:20270105T060000Z\r\nSUMMARY:x\r\nORGANIZER:mailto:chair@example.org\r\n" +
            attendee + "\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        SchedulingMessage s = SchedulingMessage.From(CalendarReader.Read(counter).Calendars[0])!;
        string text = Unfold(CalendarInviteWriter.DeclineCounter(s, OrganizerWriterTests.Meeting(), Options()).Text);
        Assert.Contains("\r\n" + attendee + "\r\n", text);
    }
}

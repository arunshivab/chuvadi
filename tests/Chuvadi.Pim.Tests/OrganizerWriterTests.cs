using System.Text.Json;
using Chuvadi.Pim.Calendars;

namespace Chuvadi.Pim.Tests;

/// <summary>
/// 0.3.0 organiser side (D-520, D-529): REQUEST, CANCEL, DECLINECOUNTER, PUBLISH and calendar files written from a
/// <see cref="CalendarInvite"/>. The required/forbidden rows come from Oracle/rfc5546-organizer-tables.json
/// (hand-written from RFC 5546 §3.2, not from the code); every message is checked by reading it back.
/// </summary>
public class OrganizerWriterTests
{
    private static readonly DateTimeOffset Stamp = new(2027, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static CalendarInviteOptions Options() => new("-//Test//Organiser//EN", Stamp);

    private static JsonElement Table()
        => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Oracle", "rfc5546-organizer-tables.json"))).RootElement;

    private static string[] Rfc(string method, string list)
        => Table().GetProperty("VEVENT").GetProperty(method).GetProperty(list).EnumerateArray().Select(e => e.GetString()!).ToArray();

    internal static CalendarInvite Meeting(int sequence = 0)
    {
        var inv = new CalendarInvite("meet-1@example.org")
        {
            Sequence = sequence,
            Start = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 9, 0, 0), "Asia/Kolkata"),
            End = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 10, 0, 0), "Asia/Kolkata"),
            Summary = "Tumour board; weekly, review",
            Organizer = new InviteAddress("chair@example.org") { CommonName = "Dr. Chair, MD" },
        };
        inv.Attendees.Add(new InviteAttendee("a@example.org") { CommonName = "A \"Quoted\" Name", Role = "REQ-PARTICIPANT", ParticipationStatus = "NEEDS-ACTION", Rsvp = true });
        inv.Attendees.Add(new InviteAttendee("b@example.org") { Role = "OPT-PARTICIPANT" });
        return inv;
    }

    internal static CalendarInvite Weekly(int sequence = 0)
    {
        CalendarInvite inv = Meeting(sequence);
        inv.Rules.Add(RecurrenceRule.FromText("FREQ=WEEKLY;COUNT=10"));
        return inv;
    }

    private static CalendarEvent ReadBack(CalendarMessage m, out SchedulingMessage? s)
    {
        CalendarReadResult r = CalendarReader.Read(m.Text);
        Assert.Empty(r.Warnings);
        s = SchedulingMessage.From(r.Calendars[0]);
        if (s is not null) Assert.Empty(s.Problems);
        return r.Calendars[0].Components.OfType<CalendarEvent>().First();
    }

    private static PimWriteProblem Refused(Action a) => Assert.Throws<PimWriteException>(a).Problem;

    // ---------- oracle-driven tables ----------

    [Fact]
    public void Request_has_every_property_RFC_5546_requires()
    {
        CalendarMessage m = CalendarInviteWriter.Request(Meeting(), Options());
        CalendarEvent e = ReadBack(m, out SchedulingMessage? s);
        Assert.Equal(SchedulingMethod.Request, s!.Method);
        foreach (string p in Rfc("REQUEST", "required")) Assert.NotEmpty(e.FindProperties(p));
        foreach (string p in Rfc("REQUEST", "forbidden")) Assert.Empty(e.FindProperties(p));
        Assert.Equal("text/calendar; method=REQUEST; charset=UTF-8", m.ContentType);
    }

    [Theory]
    [InlineData("ATTENDEE")]
    [InlineData("DTSTART")]
    [InlineData("ORGANIZER")]
    [InlineData("SUMMARY")]
    public void Request_without_a_required_property_is_refused(string property)
    {
        Assert.Contains(property, Rfc("REQUEST", "required"));
        CalendarInvite inv = Meeting();
        switch (property)
        {
            case "ATTENDEE": inv.Attendees.Clear(); break;
            case "DTSTART": inv.Start = null; break;
            case "ORGANIZER": inv.Organizer = null; break;
            case "SUMMARY": inv.Summary = null; break;
        }
        var ex = Assert.Throws<PimWriteException>(() => CalendarInviteWriter.Request(inv, Options()));
        Assert.Equal(PimWriteProblem.RequiredPropertyMissing, ex.Problem);
        Assert.Equal(property, ex.PropertyName);
    }

    [Fact]
    public void Every_forbidden_property_is_refused_not_dropped()
    {
        foreach (string method in new[] { "REQUEST", "CANCEL", "PUBLISH" })
            foreach (string p in Rfc(method, "forbidden"))
            {
                if (p == "VALARM") continue; // alarms are left out of a CANCEL with a note (tested below)
                CalendarInvite inv = method == "PUBLISH" ? Published() : Meeting(1);
                if (p == "ATTENDEE") inv.Attendees.Add(new InviteAttendee("x@example.org"));
                else inv.AdditionalProperties.Add(new InviteProperty(p, "2.0;Success"));
                Action write = method switch
                {
                    "REQUEST" => () => CalendarInviteWriter.Request(inv, Options()),
                    "CANCEL" => () => CalendarInviteWriter.Cancel(inv, Options()),
                    _ => () => CalendarFileWriter.Publish(new[] { inv }, Options()),
                };
                Assert.True(Refused(write) == PimWriteProblem.PropertyNotAllowed, method + " " + p);
            }
    }

    [Fact]
    public void Cancel_has_the_required_properties_and_no_alarm()
    {
        CalendarInvite inv = Meeting(1);
        inv.Alarms.Add(InviteAlarm.Before(TimeSpan.FromMinutes(15)));
        CalendarMessage m = CalendarInviteWriter.Cancel(inv, Options(), previous: Meeting(0));
        CalendarEvent e = ReadBack(m, out _);
        foreach (string p in Rfc("CANCEL", "required")) Assert.NotEmpty(e.FindProperties(p));
        Assert.Empty(e.Alarms);
        Assert.Equal("CANCELLED", e.FindProperty("STATUS")!.Value);
        Assert.Equal(2, e.FindProperties("ATTENDEE").Count);
        Assert.Contains(m.Notes, n => n.Message.Contains("VALARM"));
    }

    [Fact]
    public void Decline_counter_has_the_required_properties_and_echoes_sequence_and_attendee()
    {
        CalendarInvite inv = Meeting(3);
        string counter = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//x//EN\r\nMETHOD:COUNTER\r\nBEGIN:VEVENT\r\nUID:meet-1@example.org\r\nSEQUENCE:3\r\n" +
            "DTSTAMP:20270103T000000Z\r\nDTSTART:20270105T050000Z\r\nDTEND:20270105T060000Z\r\nSUMMARY:x\r\nORGANIZER:mailto:chair@example.org\r\n" +
            "ATTENDEE;PARTSTAT=TENTATIVE;X-OWN=keep:mailto:a@example.org\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        SchedulingMessage s = SchedulingMessage.From(CalendarReader.Read(counter).Calendars[0])!;
        var o = Options();
        o.Comment = "That slot is taken.";
        CalendarMessage m = CalendarInviteWriter.DeclineCounter(s, inv, o);
        CalendarEvent e = ReadBack(m, out SchedulingMessage? back);
        Assert.Equal(SchedulingMethod.DeclineCounter, back!.Method);
        foreach (string p in Rfc("DECLINECOUNTER", "required")) Assert.NotEmpty(e.FindProperties(p));
        Assert.Equal("3", e.FindProperty("SEQUENCE")!.Value);
        Assert.Contains("X-OWN=keep", m.Text);
        Assert.Equal("That slot is taken.", e.FindProperty("COMMENT")!.Value);
    }

    [Fact]
    public void Decline_counter_refuses_a_counter_for_another_meeting()
    {
        string counter = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//x//EN\r\nMETHOD:COUNTER\r\nBEGIN:VEVENT\r\nUID:other\r\nSEQUENCE:0\r\n" +
            "DTSTAMP:20270103T000000Z\r\nDTSTART:20270105T050000Z\r\nSUMMARY:x\r\nORGANIZER:mailto:chair@example.org\r\nATTENDEE:mailto:a@example.org\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        SchedulingMessage s = SchedulingMessage.From(CalendarReader.Read(counter).Calendars[0])!;
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.DeclineCounter(s, Meeting(), Options())));
    }

    private static CalendarInvite Published()
    {
        CalendarInvite inv = Meeting();
        inv.Attendees.Clear();
        return inv;
    }

    [Fact]
    public void Publish_has_the_required_properties_and_refuses_attendees()
    {
        CalendarMessage m = CalendarFileWriter.Publish(new[] { Published() }, Options());
        CalendarEvent e = ReadBack(m, out SchedulingMessage? s);
        Assert.Equal(SchedulingMethod.Publish, s!.Method);
        foreach (string p in Rfc("PUBLISH", "required")) Assert.NotEmpty(e.FindProperties(p));
        Assert.Equal(PimWriteProblem.PropertyNotAllowed, Refused(() => CalendarFileWriter.Publish(new[] { Meeting() }, Options())));
    }

    [Fact]
    public void A_calendar_file_has_no_method_and_carries_several_meetings()
    {
        CalendarInvite second = Meeting();
        second.Uid = "meet-2@example.org";
        CalendarMessage m = CalendarFileWriter.Write(new[] { Meeting(), second }, Options());
        Assert.Null(m.Method);
        Assert.Equal("text/calendar; charset=UTF-8", m.ContentType);
        CalendarReadResult r = CalendarReader.Read(m.Text);
        Assert.Empty(r.Warnings);
        Assert.Null(r.Calendars[0].Method);
        Assert.Equal(2, r.Calendars[0].Components.OfType<CalendarEvent>().Count());
        Assert.Single(r.Calendars[0].TimeZones); // one VTIMEZONE for the TZID both use
    }

    // ---------- SEQUENCE (oracle "sequence") ----------

    [Fact]
    public void Each_significant_change_needs_a_higher_sequence()
    {
        foreach (string p in Table().GetProperty("sequence").GetProperty("incrementWhenChanged").EnumerateArray().Select(x => x.GetString()!))
        {
            if (p == "DUE") continue; // VTODO only; to-dos are later (Q-F5)
            CalendarInvite before = Weekly(), after = Weekly();
            switch (p)
            {
                case "DTSTART": after.Start = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 9, 30, 0), "Asia/Kolkata"); break;
                case "DTEND": after.End = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 10, 30, 0), "Asia/Kolkata"); break;
                case "DURATION": after.End = null; after.Duration = CalendarDuration.Create(0, 1); break;
                case "RRULE": after.Rules[0] = RecurrenceRule.FromText("FREQ=WEEKLY;COUNT=12"); break;
                case "RDATE": after.ExtraDates.Add(CalendarDateTime.Zoned(new DateTime(2027, 1, 7, 9, 0, 0), "Asia/Kolkata")); break;
                case "EXDATE": after.ExceptionDates.Add(CalendarDateTime.Zoned(new DateTime(2027, 1, 12, 9, 0, 0), "Asia/Kolkata")); break;
                case "STATUS": after.Status = "TENTATIVE"; break;
            }
            InviteComparison c = InviteChanges.Compare(before, after);
            Assert.True(c.SignificantChanges.Contains(p), p);
            Assert.Equal(1, c.MinimumSequence);
            var ex = Assert.Throws<PimWriteException>(() => CalendarInviteWriter.Request(after, Options(), before));
            Assert.Equal(PimWriteProblem.SequenceNotIncremented, ex.Problem);
            after.Sequence = 1;
            ReadBack(CalendarInviteWriter.Request(after, Options(), before), out _);
        }
    }

    [Fact]
    public void A_change_that_is_not_significant_keeps_the_sequence()
    {
        CalendarInvite before = Meeting(2), after = Meeting(2);
        after.Location = "Room 4";
        after.Description = "Agenda attached";
        InviteComparison c = InviteChanges.Compare(before, after);
        Assert.Empty(c.SignificantChanges);
        Assert.Equal(2, c.MinimumSequence);
        ReadBack(CalendarInviteWriter.Request(after, Options(), before), out _);
        after.Sequence = 1;
        Assert.Equal(PimWriteProblem.SequenceNotIncremented, Refused(() => CalendarInviteWriter.Request(after, Options(), before)));
    }

    [Fact]
    public void A_cancel_always_raises_the_sequence()
    {
        Assert.Contains("CANCEL", Table().GetProperty("sequence").GetProperty("incrementFor").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(PimWriteProblem.SequenceNotIncremented, Refused(() => CalendarInviteWriter.Cancel(Meeting(0), Options())));
        Assert.Equal(PimWriteProblem.SequenceNotIncremented, Refused(() => CalendarInviteWriter.Cancel(Meeting(2), Options(), Meeting(2))));
    }

    [Fact]
    public void Reset_answers_sets_needs_action_and_rsvp_but_not_for_the_organiser()
    {
        CalendarInvite inv = Meeting();
        inv.Attendees[0].ParticipationStatus = "ACCEPTED";
        inv.Attendees.Add(new InviteAttendee("mailto:CHAIR@example.org") { Role = "CHAIR", ParticipationStatus = "ACCEPTED" });
        InviteChanges.ResetAnswers(inv);
        Assert.Equal("NEEDS-ACTION", inv.Attendees[0].ParticipationStatus);
        Assert.True(inv.Attendees[1].Rsvp);
        Assert.Equal("ACCEPTED", inv.Attendees[2].ParticipationStatus);
    }

    [Fact]
    public void A_request_with_a_different_uid_from_the_previous_is_refused()
    {
        CalendarInvite after = Meeting(1);
        after.Uid = "other";
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(after, Options(), Meeting())));
    }

    // ---------- other REQUEST rules ----------

    [Fact]
    public void Request_status_must_be_tentative_or_confirmed()
    {
        CalendarInvite inv = Meeting();
        inv.Status = "CONFIRMED";
        ReadBack(CalendarInviteWriter.Request(inv, Options()), out _);
        inv.Status = "CANCELLED";
        Assert.Equal(PimWriteProblem.PropertyNotAllowed, Refused(() => CalendarInviteWriter.Request(inv, Options())));
    }

    [Fact]
    public void End_and_duration_together_are_refused()
    {
        CalendarInvite inv = Meeting();
        inv.Duration = CalendarDuration.Create(0, 1);
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
    }

    [Fact]
    public void Every_TZID_has_a_VTIMEZONE_and_an_unknown_zone_is_refused()
    {
        CalendarInvite inv = Meeting();
        inv.End = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 5, 30, 0), "Europe/London");
        CalendarReadResult r = CalendarReader.Read(CalendarInviteWriter.Request(inv, Options()).Text);
        Assert.Equal(new[] { "Asia/Kolkata", "Europe/London" }, r.Calendars[0].TimeZones.Select(t => t.TimeZoneId).ToArray());
        inv.End = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 10, 0, 0), "Nowhere/Atlantis");
        Assert.Equal(PimWriteProblem.TimeZoneNotWritable, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv.TimeZoneDefinitions["Nowhere/Atlantis"] = "BEGIN:VTIMEZONE\r\nTZID:Nowhere/Atlantis\r\nBEGIN:STANDARD\r\nDTSTART:19700101T000000\r\nTZOFFSETFROM:+0300\r\nTZOFFSETTO:+0300\r\nEND:STANDARD\r\nEND:VTIMEZONE\r\n";
        CalendarMessage m = CalendarInviteWriter.Request(inv, Options());
        Assert.Contains("TZOFFSETTO:+0300", m.Text);
        inv.TimeZoneDefinitions["Nowhere/Atlantis"] = "BEGIN:VTIMEZONE\r\nTZID:Elsewhere\r\nEND:VTIMEZONE\r\n";
        Assert.Equal(PimWriteProblem.TimeZoneNotWritable, Refused(() => CalendarInviteWriter.Request(inv, Options())));
    }

    [Fact]
    public void The_written_zone_resolves_to_the_same_instant_as_the_system()
    {
        CalendarInvite inv = Meeting();
        inv.Start = CalendarDateTime.Zoned(new DateTime(2027, 3, 28, 9, 0, 0), "Europe/Berlin"); // the day clocks go forward
        inv.End = CalendarDateTime.Zoned(new DateTime(2027, 3, 28, 10, 0, 0), "Europe/Berlin");
        CalendarReadResult r = CalendarReader.Read(CalendarInviteWriter.Request(inv, Options()).Text);
        var resolver = new CalendarTimeResolver(r.Calendars[0], new CalendarTimeOptions { UseSystemTimeZones = false });
        CalendarEvent e = r.Calendars[0].Components.OfType<CalendarEvent>().First();
        DateTime expected = TimeZoneInfo.ConvertTimeToUtc(new DateTime(2027, 3, 28, 9, 0, 0), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));
        Assert.Equal(expected, resolver.Resolve(e.Start!.Value).Instant!.Value.UtcDateTime);
    }

    // ---------- round trip ----------

    [Fact]
    public void Every_field_round_trips_through_the_reader()
    {
        CalendarInvite inv = Weekly(4);
        inv.Description = "Line 1\nLine 2, with; marks\\";
        inv.Location = "Room 4, Block B";
        inv.Url = "https://example.org/m/1";
        inv.Status = "CONFIRMED";
        inv.Transparency = "OPAQUE";
        inv.Classification = "PRIVATE";
        inv.Priority = 5;
        inv.Categories.Add("Oncology");
        inv.Categories.Add("Board, weekly");
        inv.Organizer!.SentBy = "pa@example.org";
        inv.Attendees[0].CalendarUserType = "INDIVIDUAL";
        inv.Attendees[0].DelegatedFrom.Add("c@example.org");
        inv.Attendees[0].AdditionalParameters.Add(new InviteParameter("X-TEAM", "Rad;Onc"));
        inv.ExceptionDates.Add(CalendarDateTime.Zoned(new DateTime(2027, 1, 19, 9, 0, 0), "Asia/Kolkata"));
        inv.ExtraDates.Add(CalendarDateTime.Zoned(new DateTime(2027, 1, 21, 9, 0, 0), "Asia/Kolkata"));
        inv.Alarms.Add(InviteAlarm.Before(TimeSpan.FromMinutes(15)));
        inv.Alarms.Add(new InviteAlarm { Action = InviteAlarmAction.Audio, AtUtc = new DateTime(2027, 1, 5, 3, 0, 0, DateTimeKind.Utc) });
        var conf = new InviteConference("https://meet.example.org/j/123") { Label = "Join: video, audio", Language = "en" };
        conf.Features.Add("VIDEO");
        conf.Features.Add("AUDIO");
        inv.Conferences.Add(conf);
        inv.Conferences.Add(new InviteConference("tel:+91-20-5555-0100,,123#") { Label = "Dial-in" });
        inv.AdditionalProperties.Add(InviteProperty.Text("X-APP-NOTE", "kept; as given"));

        CalendarMessage m = CalendarInviteWriter.Request(inv, Options());
        CalendarEvent e = ReadBack(m, out _);
        CalendarInvite back = CalendarInvite.FromEvent(e);
        Assert.Equal(inv.Uid, back.Uid);
        Assert.Equal(4, back.Sequence);
        Assert.Equal(inv.Start, back.Start);
        Assert.Equal(inv.End, back.End);
        Assert.Equal(inv.Summary, back.Summary);
        Assert.Equal(inv.Description, back.Description);
        Assert.Equal(inv.Location, back.Location);
        Assert.Equal(inv.Url, back.Url);
        Assert.Equal(5, back.Priority);
        Assert.Equal("Dr. Chair, MD", back.Organizer!.CommonName);
        Assert.Equal("mailto:pa@example.org", back.Organizer.SentBy);
        Assert.Equal("A \"Quoted\" Name", back.Attendees[0].CommonName);
        Assert.Equal("Rad;Onc", back.Attendees[0].AdditionalParameters.Single().Values.Single());
        Assert.Equal("mailto:c@example.org", back.Attendees[0].DelegatedFrom.Single());
        Assert.True(back.Attendees[0].Rsvp);
        Assert.Equal(inv.Rules[0].Raw, back.Rules[0].Raw);
        Assert.Equal(new[] { "Oncology", "Board, weekly" }, e.FindProperty("CATEGORIES") is { } cp ? SplitCategories(m.Text) : null);
        Assert.Equal(2, e.Alarms.Count);
        Assert.Contains("CONFERENCE;VALUE=URI;FEATURE=VIDEO,AUDIO;LABEL=\"Join: video, audio\";LANGUAGE=en:https://meet.example.org/j/123", Unfold(m.Text));
        Assert.Equal("kept; as given", e.FindProperty("X-APP-NOTE")!.Value);
        // Writing what was read back gives the same lines (what the model does not type is carried raw, so the order may differ).
        static string[] Lines(string t) => Unfold(t).Split("\r\n").OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(Lines(m.Text), Lines(CalendarInviteWriter.Request(back, Options()).Text));
    }

    private static string Unfold(string text) => text.Replace("\r\n ", "");

    private static string[] SplitCategories(string text)
    {
        string line = Unfold(text).Split("\r\n").Single(l => l.StartsWith("CATEGORIES:"));
        return line["CATEGORIES:".Length..].Replace("\\,", "\u0001").Split(',').Select(s => s.Replace("\u0001", ",")).ToArray();
    }

    [Fact]
    public void A_received_invite_is_written_back_with_nothing_dropped()
    {
        string received = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Other//EN\r\nMETHOD:REQUEST\r\n" +
            "BEGIN:VTIMEZONE\r\nTZID:Custom/Zone\r\nBEGIN:STANDARD\r\nDTSTART:19700101T000000\r\nTZOFFSETFROM:+0530\r\nTZOFFSETTO:+0530\r\nEND:STANDARD\r\nEND:VTIMEZONE\r\n" +
            "BEGIN:VEVENT\r\nUID:r-1\r\nSEQUENCE:2\r\nDTSTAMP:20270101T000000Z\r\nDTSTART;TZID=Custom/Zone:20270105T090000\r\nDURATION:PT45M\r\n" +
            "SUMMARY;LANGUAGE=en:Board\r\nORGANIZER;CN=Chair:mailto:chair@example.org\r\nATTENDEE;PARTSTAT=ACCEPTED;X-Y=z:mailto:a@example.org\r\n" +
            "X-VENDOR-ID:abc\r\nGEO:18.5;73.8\r\nBEGIN:VALARM\r\nACTION:DISPLAY\r\nTRIGGER:-PT5M\r\nDESCRIPTION:soon\r\nEND:VALARM\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        CalendarEvent e = CalendarReader.Read(received).Calendars[0].Components.OfType<CalendarEvent>().Single();
        CalendarInvite inv = CalendarInvite.FromEvent(e);
        Assert.Null(inv.Summary); // it has a parameter the typed field cannot carry: kept raw
        inv.Sequence = 3;
        string text = Unfold(CalendarInviteWriter.Request(inv, Options()).Text);
        foreach (string line in new[] { "SUMMARY;LANGUAGE=en:Board", "X-VENDOR-ID:abc", "GEO:18.5;73.8", "TRIGGER:-PT5M", "DESCRIPTION:soon",
                     "ATTENDEE;PARTSTAT=ACCEPTED;X-Y=z:mailto:a@example.org", "TZOFFSETTO:+0530", "DURATION:PT45M", "DTSTART;TZID=Custom/Zone:20270105T090000" })
            Assert.Contains(line, text);
    }

    // ---------- occurrences (W7) ----------

    [Fact]
    public void A_changed_occurrence_is_written_with_the_series_and_must_be_an_occurrence()
    {
        CalendarInvite inv = Weekly(1);
        var ov = new CalendarInvite(inv.Uid)
        {
            Sequence = 1, RecurrenceId = CalendarDateTime.Zoned(new DateTime(2027, 1, 12, 9, 0, 0), "Asia/Kolkata"),
            Start = CalendarDateTime.Zoned(new DateTime(2027, 1, 13, 9, 0, 0), "Asia/Kolkata"),
            End = CalendarDateTime.Zoned(new DateTime(2027, 1, 13, 10, 0, 0), "Asia/Kolkata"),
            Summary = "Moved", Organizer = inv.Organizer,
        };
        foreach (InviteAttendee a in inv.Attendees) ov.Attendees.Add(a);
        inv.Overrides.Add(ov);
        CalendarMessage m = CalendarInviteWriter.Request(inv, Options());
        CalendarReadResult r = CalendarReader.Read(m.Text);
        Assert.Equal(2, r.Calendars[0].Components.OfType<CalendarEvent>().Count());
        ReadBack(CalendarInviteWriter.RequestOccurrence(inv, ov.RecurrenceId!.Value, Options()), out _);

        ov.RecurrenceId = CalendarDateTime.Zoned(new DateTime(2027, 1, 13, 9, 0, 0), "Asia/Kolkata"); // a Wednesday: not an occurrence
        Assert.Equal(PimWriteProblem.NotAnOccurrence, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        ov.RecurrenceId = CalendarDateTime.Utc(new DateTime(2027, 1, 12, 3, 30, 0, DateTimeKind.Utc)); // not DTSTART's form
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
    }

    [Fact]
    public void Cancel_one_occurrence_and_this_and_future()
    {
        CalendarInvite inv = Weekly(1);
        CalendarDateTime rid = CalendarDateTime.Zoned(new DateTime(2027, 1, 19, 9, 0, 0), "Asia/Kolkata");
        CalendarMessage one = CalendarInviteWriter.CancelOccurrence(inv, rid, false, Options(), Weekly(0));
        CalendarEvent e = ReadBack(one, out _);
        Assert.Equal(rid, e.RecurrenceId);
        Assert.Contains("DTSTART;TZID=Asia/Kolkata:20270119T090000", one.Text);
        Assert.Contains("DTEND;TZID=Asia/Kolkata:20270119T100000", one.Text);
        Assert.DoesNotContain("RRULE", one.Text);
        Assert.Contains("STATUS:CANCELLED", one.Text);

        CalendarMessage future = CalendarInviteWriter.CancelOccurrence(inv, rid, true, Options());
        Assert.Contains("RECURRENCE-ID;TZID=Asia/Kolkata;RANGE=THISANDFUTURE:20270119T090000", future.Text);
        ReadBack(future, out SchedulingMessage? s);
        Assert.True(s!.Items[0].IsThisAndFuture);

        Assert.Equal(PimWriteProblem.NotAnOccurrence, Refused(() => CalendarInviteWriter.CancelOccurrence(inv,
            CalendarDateTime.Zoned(new DateTime(2027, 1, 20, 9, 0, 0), "Asia/Kolkata"), false, Options())));
        Assert.Equal(PimWriteProblem.NotAnOccurrence, Refused(() => CalendarInviteWriter.CancelOccurrence(Meeting(1), rid, false, Options())));
    }

    [Fact]
    public void Remove_attendees_sends_a_cancel_to_them_only_with_no_status()
    {
        CalendarMessage m = CalendarInviteWriter.RemoveAttendees(Meeting(1), new[] { "mailto:B@example.org" }, Options());
        CalendarEvent e = ReadBack(m, out _);
        Assert.Equal("mailto:b@example.org", e.FindProperties("ATTENDEE").Single().Value);
        Assert.Null(e.FindProperty("STATUS"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.RemoveAttendees(Meeting(1), new[] { "z@example.org" }, Options())));
    }

    // ---------- values written as given or refused ----------

    [Fact]
    public void Bad_values_are_refused_not_cleaned()
    {
        CalendarInvite inv = Meeting();
        inv.Summary = "bell\u0007";
        Assert.Equal(PimWriteProblem.CharacterNotWritable, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = Meeting();
        inv.Url = "not a uri";
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = Meeting();
        inv.Attendees[0].Address = " a@example.org";
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = Meeting();
        inv.AdditionalProperties.Add(new InviteProperty("X BAD", "v"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = Meeting();
        inv.AdditionalProperties.Add(new InviteProperty("UID", "other"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = Meeting();
        inv.AdditionalProperties.Add(new InviteProperty("SUMMARY", "twice"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = Meeting();
        inv.Priority = 10;
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        inv = Meeting();
        inv.Conferences.Add(new InviteConference("meet.example.org/j/1"));
        Assert.Equal(PimWriteProblem.InvalidValue, Refused(() => CalendarInviteWriter.Request(inv, Options())));
        Assert.Throws<ArgumentException>(() => CalendarDateTime.Utc(new DateTime(2027, 1, 1, 0, 0, 0, 5, DateTimeKind.Utc)));
    }

    [Fact]
    public void Long_and_non_ascii_lines_are_folded_at_75_octets_and_read_back_exactly()
    {
        CalendarInvite inv = Meeting();
        inv.Summary = string.Concat(Enumerable.Repeat("சுவடி ப்ரோடான் சிகிச்சை ", 12));
        CalendarMessage m = CalendarInviteWriter.Request(inv, Options());
        foreach (string line in m.Text.Split("\r\n")) Assert.True(System.Text.Encoding.UTF8.GetByteCount(line) <= 75, line);
        Assert.Equal(inv.Summary, ReadBack(m, out _).FindProperty("SUMMARY")!.Value);
    }

    [Fact]
    public void Random_text_values_either_round_trip_or_are_refused()
    {
        var rng = new Random(20271214);
        const string pool = "ab ,;:\\\"\n\r\tசு^é€😀\u0001\u007f";
        for (int n = 0; n < 1500; n++)
        {
            int len = rng.Next(0, 40);
            var chars = new char[len];
            for (int i = 0; i < len; i++) chars[i] = pool[rng.Next(pool.Length)];
            string s = new string(chars);
            if (char.IsHighSurrogate(s.LastOrDefault()) || s.Any(c => char.IsSurrogate(c))) s = s.Replace("\uD83D", "").Replace("\uDE00", "");
            CalendarInvite inv = Meeting();
            inv.Summary = s;
            inv.Attendees[0].CommonName = s;
            CalendarMessage m;
            try { m = CalendarInviteWriter.Request(inv, Options()); }
            catch (PimWriteException ex) { Assert.Equal(PimWriteProblem.CharacterNotWritable, ex.Problem); continue; }
            CalendarEvent e = ReadBack(m, out _);
            string expected = s.Replace("\r\n", "\n").Replace("\r", "\n");
            Assert.Equal(expected, e.FindProperty("SUMMARY")!.Value.Replace("\r\n", "\n"));
        }
    }

    [Fact]
    public void The_guide_example_writes_a_clean_request()
    {
        var invite = new CalendarInvite("board-2027@hospital.example")
        {
            Start = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 9, 0, 0), "Asia/Kolkata"),
            End = CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 10, 0, 0), "Asia/Kolkata"),
            Summary = "Tumour board",
            Organizer = new InviteAddress("chair@hospital.example") { CommonName = "Dr. Chair" },
        };
        invite.Attendees.Add(new InviteAttendee("a@hospital.example") { Role = "REQ-PARTICIPANT", ParticipationStatus = "NEEDS-ACTION", Rsvp = true });
        invite.Rules.Add(new RecurrenceRuleBuilder(RecurrenceFrequencyValue.Weekly) { Count = 10 }.Build());
        invite.Alarms.Add(InviteAlarm.Before(TimeSpan.FromMinutes(15)));
        invite.Conferences.Add(new InviteConference("https://meet.example/j/123") { Label = "Join" });
        var options = new CalendarInviteOptions("-//Hospital//Scheduler 1.0//EN", DateTimeOffset.UtcNow);
        CalendarMessage request = CalendarInviteWriter.Request(invite, options);
        ReadBack(request, out _);
        Assert.Equal("text/calendar; method=REQUEST; charset=UTF-8", request.ContentType);
    }
}

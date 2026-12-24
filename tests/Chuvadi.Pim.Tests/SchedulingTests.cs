using System.Text;
using Chuvadi.Pim.Calendars;
using static Chuvadi.Pim.Tests.Helpers;

namespace Chuvadi.Pim.Tests;

/// <summary>iTIP (RFC 5546): reading REQUEST, CANCEL and REPLY, and writing a REPLY with exact echo (D-435, D-436).</summary>
public class SchedulingTests
{
    // A group meeting request after the example in RFC 5546 §4.2.2 (addresses and values written for this test).
    internal static readonly string GroupRequest = Helpers.Lf("""
        BEGIN:VCALENDAR
        PRODID:-//Example/ExampleCalendarClient//EN
        METHOD:REQUEST
        VERSION:2.0
        BEGIN:VEVENT
        ORGANIZER:mailto:a@example.com
        ATTENDEE;ROLE=CHAIR;PARTSTAT=ACCEPTED:mailto:a@example.com
        ATTENDEE;RSVP=TRUE;CUTYPE=INDIVIDUAL:mailto:b@example.com
        ATTENDEE;RSVP=TRUE;CUTYPE=INDIVIDUAL:mailto:c@example.com
        DTSTAMP:19970611T190000Z
        DTSTART:19970701T200000Z
        DTEND:19970701T210000Z
        SUMMARY:Conference
        UID:calsrv.example.com-873970198738777@example.com
        SEQUENCE:0
        STATUS:CONFIRMED
        END:VEVENT
        END:VCALENDAR
        """);

    private static readonly string GroupReply = Helpers.Lf("""
        BEGIN:VCALENDAR
        PRODID:-//Example/ExampleCalendarClient//EN
        METHOD:REPLY
        VERSION:2.0
        BEGIN:VEVENT
        ATTENDEE;PARTSTAT=ACCEPTED;CN=Bea Bose:mailto:b@example.com
        ORGANIZER:mailto:a@example.com
        UID:calsrv.example.com-873970198738777@example.com
        SEQUENCE:0
        COMMENT:See you there
        DTSTAMP:19970612T190000Z
        END:VEVENT
        END:VCALENDAR
        """);

    private static readonly DateTimeOffset At = new(2026, 11, 28, 9, 30, 15, TimeSpan.FromHours(5.5));
    private static CalendarReplyOptions Opt(string? comment = null) => new("-//Test//Reply 1.0//EN") { Comment = comment };
    private static CalendarObject Cal(string text) => CalendarReadTests.Cal(text);
    private static CalendarEvent Only(string text) => Cal(text).Events.Single();
    private static string Unfold(string s) => s.Replace("\r\n ", "");
    private static string[] Lines(CalendarReply r) => Unfold(r.Text).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    /// <summary>The lines of the VEVENT only (an echoed VTIMEZONE has DTSTART and RRULE lines of its own).</summary>
    private static string[] EventLines(CalendarReply r)
    {
        var l = Lines(r).ToList();
        return l.GetRange(l.IndexOf("BEGIN:VEVENT") + 1, l.IndexOf("END:VEVENT") - l.IndexOf("BEGIN:VEVENT") - 1).ToArray();
    }

    // ---------------------------------------------------------------- reading

    [Fact]
    public void Reads_a_request()
    {
        SchedulingMessage m = SchedulingMessage.From(Cal(GroupRequest))!;
        Assert.Equal(SchedulingMethod.Request, m.Method);
        Assert.Equal("REQUEST", m.MethodText);
        SchedulingItem i = m.Items.Single();
        Assert.Equal("calsrv.example.com-873970198738777@example.com", i.Uid);
        Assert.Equal(0, i.Sequence);
        Assert.Equal("0", i.SequenceText);
        Assert.False(i.IsSingleOccurrence);
        Assert.Null(i.RecurrenceId);
        Assert.Equal(new DateTime(1997, 6, 11, 19, 0, 0), i.Stamp!.Value.Value);
        Assert.Empty(i.Responses);
        Assert.Empty(m.Problems);
    }

    [Fact]
    public void Reads_a_reply_and_shows_who_answered()
    {
        SchedulingMessage m = SchedulingMessage.From(Cal(GroupReply))!;
        Assert.Equal(SchedulingMethod.Reply, m.Method);
        SchedulingResponse r = m.Items.Single().Responses.Single();
        Assert.Equal(ParticipationStatus.Accepted, r.Status);
        Assert.Equal("ACCEPTED", r.StatusText);
        Assert.Equal("b@example.com", r.Attendee.Address);
        Assert.Equal("See you there", r.Comment);
        Assert.Equal("Bea Bose accepted", r.ToDisplayText());
        Assert.Empty(m.Problems);
    }

    [Theory]
    [InlineData("DECLINED", ParticipationStatus.Declined, "b@example.com declined")]
    [InlineData("tentative", ParticipationStatus.Tentative, "b@example.com tentatively accepted")]
    [InlineData("NEEDS-ACTION", ParticipationStatus.NeedsAction, "b@example.com has not answered yet")]
    [InlineData("DELEGATED", ParticipationStatus.Delegated, "b@example.com delegated")]
    [InlineData("X-MAYBE", ParticipationStatus.Other, "b@example.com replied X-MAYBE")]
    public void Display_text_for_each_status(string partstat, ParticipationStatus expected, string text)
    {
        string reply = GroupReply.Replace("PARTSTAT=ACCEPTED;CN=Bea Bose", "PARTSTAT=" + partstat);
        SchedulingResponse r = SchedulingMessage.From(Cal(reply))!.Items.Single().Responses.Single();
        Assert.Equal(expected, r.Status);
        Assert.Equal(text, r.ToDisplayText());
    }

    [Fact]
    public void A_reply_with_two_attendees_lists_both_and_reports_it()
    {
        string reply = GroupReply.Replace("ORGANIZER:", "ATTENDEE;PARTSTAT=DECLINED:mailto:c@example.com\nORGANIZER:");
        SchedulingMessage m = SchedulingMessage.From(Cal(reply))!;
        Assert.Equal(2, m.Items.Single().Responses.Count);
        Assert.Contains(m.Problems, p => p.Code == PimWarningCode.SchedulingProblem && p.Message.Contains("2 ATTENDEEs"));
    }

    [Fact]
    public void Reads_the_outlook_series_and_its_changed_occurrence()
    {
        SchedulingMessage m = SchedulingMessage.From(Cal(CalendarTestData.OutlookInvite))!;
        Assert.Equal(2, m.Items.Count);
        SchedulingItem changed = m.Items.Single(i => i.IsSingleOccurrence);
        Assert.Equal(2, changed.Sequence);
        Assert.Equal(new DateTime(2026, 12, 8, 10, 0, 0), changed.RecurrenceId!.Value.Value);
        Assert.Equal("Eastern Standard Time", changed.RecurrenceId.Value.TimeZoneId);
        Assert.False(changed.IsThisAndFuture);
        Assert.Equal(1, m.Items.Single(i => !i.IsSingleOccurrence).Sequence);
    }

    [Fact]
    public void Reads_a_cancel_of_one_occurrence_and_of_the_series()
    {
        string one = CalendarTestData.OutlookInvite.Replace("METHOD:REQUEST", "METHOD:CANCEL");
        SchedulingMessage m = SchedulingMessage.From(Cal(one))!;
        Assert.Equal(SchedulingMethod.Cancel, m.Method);
        Assert.False(m.Items.Single(i => i.IsSingleOccurrence).CancelsWholeSeries);
        SchedulingItem series = m.Items.Single(i => !i.IsSingleOccurrence);
        Assert.True(series.CancelsWholeSeries);
        Assert.Equal("arjun.rao@example.org", series.CancelledAttendees.Single().Address);
    }

    [Fact]
    public void A_cancel_without_sequence_is_a_problem()
    {
        string cancel = GroupRequest.Replace("METHOD:REQUEST", "METHOD:CANCEL").Replace("SEQUENCE:0\n", "");
        Assert.Contains(SchedulingMessage.From(Cal(cancel))!.Problems, p => p.Message.Contains("CANCEL has no SEQUENCE"));
    }

    [Fact]
    public void A_request_without_organizer_or_attendee_is_a_problem_not_an_error()
    {
        string bad = GroupRequest.Replace("ORGANIZER:mailto:a@example.com\n", "");
        bad = string.Join("\n", bad.Split('\n').Where(l => !l.TrimStart().StartsWith("ATTENDEE")));
        SchedulingMessage m = SchedulingMessage.From(Cal(bad))!;
        Assert.Contains(m.Problems, p => p.Message.Contains("has no ORGANIZER"));
        Assert.Contains(m.Problems, p => p.Message.Contains("has no ATTENDEE"));
        Assert.All(m.Problems, p => Assert.NotNull(p.LineNumber));
    }

    [Fact]
    public void Sequence_is_kept_as_written_and_a_bad_one_is_a_problem()
    {
        SchedulingItem i = SchedulingMessage.From(Cal(GroupRequest.Replace("SEQUENCE:0", "SEQUENCE:02")))!.Items.Single();
        Assert.Equal(2, i.Sequence);
        Assert.Equal("02", i.SequenceText);
        SchedulingMessage bad = SchedulingMessage.From(Cal(GroupRequest.Replace("SEQUENCE:0", "SEQUENCE:two")))!;
        Assert.Equal(0, bad.Items.Single().Sequence);
        Assert.Contains(bad.Problems, p => p.Message.Contains("\"two\" is not a number"));
    }

    [Fact]
    public void No_method_gives_null_and_other_methods_are_shown_only()
    {
        Assert.Null(SchedulingMessage.From(Cal(GroupRequest.Replace("METHOD:REQUEST\n", ""))));
        CalendarObject pub = Cal(GroupRequest.Replace("METHOD:REQUEST", "METHOD:PUBLISH"));
        // 0.3.0 (D-518 Q-B): PUBLISH is its own member and is checked; this one lists attendees, which a PUBLISH must not.
        SchedulingMessage m = SchedulingMessage.From(pub)!;
        Assert.Equal(SchedulingMethod.Publish, m.Method);
        Assert.Equal("PUBLISH", m.MethodText);
        Assert.Contains(m.Problems, p => p.Message.Contains("in a PUBLISH has") && p.Message.Contains("ATTENDEE"));
        // An unknown method is still Other, and not checked.
        SchedulingMessage x = SchedulingMessage.From(Cal(GroupRequest.Replace("METHOD:REQUEST", "METHOD:X-ANNOUNCE")))!;
        Assert.Equal(SchedulingMethod.Other, x.Method);
        Assert.Empty(x.Problems);
    }

    [Fact]
    public void Range_this_and_future_is_shown()
    {
        string text = CalendarTestData.OutlookInvite.Replace("RECURRENCE-ID;TZID=", "RECURRENCE-ID;RANGE=THISANDFUTURE;TZID=");
        Assert.True(SchedulingMessage.From(Cal(text))!.Items.Single(i => i.IsSingleOccurrence).IsThisAndFuture);
    }

    [Fact]
    public void Compare_follows_sequence_then_dtstamp()
    {
        SchedulingItem i = SchedulingMessage.From(Cal(GroupRequest.Replace("SEQUENCE:0", "SEQUENCE:3")))!.Items.Single();
        var stamp = new DateTimeOffset(1997, 6, 11, 19, 0, 0, TimeSpan.Zero);
        Assert.Equal(SchedulingOrder.Newer, SchedulingItem.Compare(i, 2, stamp.AddDays(5)));
        Assert.Equal(SchedulingOrder.Older, SchedulingItem.Compare(i, 4, stamp.AddDays(-5)));
        Assert.Equal(SchedulingOrder.Same, SchedulingItem.Compare(i, 3, stamp));
        Assert.Equal(SchedulingOrder.Same, SchedulingItem.Compare(i, 3, stamp.ToOffset(TimeSpan.FromHours(5.5))));
        Assert.Equal(SchedulingOrder.Newer, SchedulingItem.Compare(i, 3, stamp.AddMinutes(-1)));
        Assert.Equal(SchedulingOrder.Older, SchedulingItem.Compare(i, 3, stamp.AddMinutes(1)));
        Assert.Equal(SchedulingOrder.Same, SchedulingItem.Compare(i, 3, null));
    }

    // ---------------------------------------------------------------- writing: exact echo

    [Fact]
    public void Writes_the_reply_to_the_group_request()
    {
        CalendarReply r = CalendarReplyWriter.Write(Only(GroupRequest), "b@example.com", ReplyStatus.Accepted,
            new DateTimeOffset(1997, 6, 12, 19, 0, 0, TimeSpan.Zero), new CalendarReplyOptions("-//Example/ExampleCalendarClient//EN"));
        string expected = Crlf(Helpers.Lf("""
            BEGIN:VCALENDAR
            PRODID:-//Example/ExampleCalendarClient//EN
            VERSION:2.0
            METHOD:REPLY
            BEGIN:VEVENT
            UID:calsrv.example.com-873970198738777@example.com
            SEQUENCE:0
            ORGANIZER:mailto:a@example.com
            ATTENDEE;RSVP=TRUE;CUTYPE=INDIVIDUAL;PARTSTAT=ACCEPTED:mailto:b@example.com
            DTSTAMP:19970612T190000Z
            DTSTART:19970701T200000Z
            DTEND:19970701T210000Z
            SUMMARY:Conference
            END:VEVENT
            END:VCALENDAR

            """));
        Assert.Equal(expected, r.Text);
        Assert.Empty(r.Notes);
        Assert.Equal(Encoding.UTF8.GetBytes(expected), r.ToUtf8());
    }

    [Fact]
    public void Replies_to_an_outlook_series_with_every_echoed_line_exact()
    {
        CalendarObject cal = Cal(CalendarTestData.OutlookInvite);
        CalendarEvent series = cal.Events.Single(e => e.RecurrenceId is null);
        CalendarReply r = CalendarReplyWriter.Write(series, "MAILTO:Arjun.Rao@Example.org", ReplyStatus.Tentative, At, Opt());
        string[] l = Lines(r);
        string[] src = Crlf(CalendarTestData.OutlookInvite).Split("\r\n");
        string Src(string start, int skip = 0) => src.Where(x => x.StartsWith(start)).Skip(skip).First();

        Assert.Equal(new[] { "BEGIN:VCALENDAR", "PRODID:-//Test//Reply 1.0//EN", "VERSION:2.0", "METHOD:REPLY" }, l[..4]);
        // The VTIMEZONE, whole, as received.
        int tzStart = Array.IndexOf(src, "BEGIN:VTIMEZONE"), tzEnd = Array.IndexOf(src, "END:VTIMEZONE");
        Assert.Equal(src[tzStart..(tzEnd + 1)], l[4..(4 + tzEnd - tzStart + 1)]);
        string[] ev = l[(l.ToList().IndexOf("BEGIN:VEVENT") + 1)..l.ToList().IndexOf("END:VEVENT")];
        Assert.Equal(new[]
        {
            Src("UID:", 1),
            Src("SEQUENCE:", 1),
            Src("ORGANIZER", 1),
            "ATTENDEE;ROLE=REQ-PARTICIPANT;PARTSTAT=TENTATIVE;RSVP=TRUE;CN=Arjun Rao:mailto:arjun.rao@example.org",
            "DTSTAMP:20261128T040015Z",
            Src("DTSTART;TZID=Eastern Standard Time:20261103"),
            Src("DTEND;TZID=Eastern Standard Time:20261103"),
            Src("SUMMARY;LANGUAGE=en-US:Weekly review", 1),
        }, ev);
        Assert.DoesNotContain(EventLines(r), x => x.StartsWith("RECURRENCE-ID") || x.StartsWith("RRULE") || x.Contains("meena"));
        Assert.Empty(r.Notes);
    }

    [Fact]
    public void Replies_to_a_changed_occurrence_echoing_its_recurrence_id()
    {
        CalendarObject cal = Cal(CalendarTestData.OutlookInvite);
        CalendarEvent changed = cal.Events.Single(e => e.RecurrenceId is not null);
        string[] l = Lines(CalendarReplyWriter.Write(changed, "meena.rao@example.org", ReplyStatus.Declined, At, Opt()));
        Assert.Contains("RECURRENCE-ID;TZID=Eastern Standard Time:20261208T100000", l);
        Assert.Contains("SEQUENCE:2", l);
        Assert.Contains("ATTENDEE;ROLE=OPT-PARTICIPANT;PARTSTAT=DECLINED;RSVP=TRUE;CN=\"Rao, Meena\":mailto:meena.rao@example.org", l);
        Assert.Contains("DTSTART;TZID=Eastern Standard Time:20261209T150000", l);
        Assert.Contains("SUMMARY;LANGUAGE=en-US:Weekly review (moved)", l);
        Assert.Single(l, x => x == "BEGIN:VTIMEZONE");
    }

    [Fact]
    public void Echo_keeps_quotes_case_x_parameters_and_escapes_as_received()
    {
        string text = GroupRequest
            .Replace("ORGANIZER:mailto:a@example.com", "ORGANIZER;CN=\"Anand, A.\";SENT-BY=\"mailto:Desk@Example.com\";X-ORG=1:MAILTO:A@Example.COM")
            .Replace("ATTENDEE;RSVP=TRUE;CUTYPE=INDIVIDUAL:mailto:b@example.com", "ATTENDEE;X-NUM-GUESTS=0;RSVP=TRUE;CN=\"Bose; B\";PARTSTAT=NEEDS-ACTION;ROLE=REQ-PARTICIPANT:MailTo:B@Example.com")
            .Replace("UID:calsrv", "UID: Calsrv")
            .Replace("SUMMARY:Conference", "SUMMARY;LANGUAGE=en:Q4\\, plan\\; budget\\nreview")
            .Replace("SEQUENCE:0", "SEQUENCE;X-A=b:02");
        string[] l = Lines(CalendarReplyWriter.Write(Only(text), "b@example.com", ReplyStatus.Accepted, At, Opt()));
        Assert.Contains("ORGANIZER;CN=\"Anand, A.\";SENT-BY=\"mailto:Desk@Example.com\";X-ORG=1:MAILTO:A@Example.COM", l);
        Assert.Contains("ATTENDEE;X-NUM-GUESTS=0;RSVP=TRUE;CN=\"Bose; B\";PARTSTAT=ACCEPTED;ROLE=REQ-PARTICIPANT:MailTo:B@Example.com", l);
        Assert.Contains("UID: Calsrv.example.com-873970198738777@example.com", l);
        Assert.Contains("SUMMARY;LANGUAGE=en:Q4\\, plan\\; budget\\nreview", l);
        Assert.Contains("SEQUENCE;X-A=b:02", l);
    }

    [Fact]
    public void A_line_without_partstat_gets_it_after_the_last_parameter_and_a_bare_line_gets_it_too()
    {
        string[] l = Lines(CalendarReplyWriter.Write(Only(GroupRequest), "c@example.com", ReplyStatus.Declined, At, Opt()));
        Assert.Contains("ATTENDEE;RSVP=TRUE;CUTYPE=INDIVIDUAL;PARTSTAT=DECLINED:mailto:c@example.com", l);
        string bare = GroupRequest.Replace("ATTENDEE;RSVP=TRUE;CUTYPE=INDIVIDUAL:mailto:c@example.com", "ATTENDEE:mailto:c@example.com");
        Assert.Contains("ATTENDEE;PARTSTAT=DECLINED:mailto:c@example.com", Lines(CalendarReplyWriter.Write(Only(bare), "c@example.com", ReplyStatus.Declined, At, Opt())));
    }

    [Fact]
    public void Absent_sequence_stays_absent()
    {
        string text = GroupRequest.Replace("SEQUENCE:0\n", "");
        Assert.DoesNotContain(Lines(CalendarReplyWriter.Write(Only(text), "b@example.com", ReplyStatus.Accepted, At, Opt())), x => x.StartsWith("SEQUENCE"));
    }

    [Fact]
    public void Calscale_is_echoed_and_dtstamp_is_never_the_requests()
    {
        string text = GroupRequest.Replace("VERSION:2.0", "VERSION:2.0\nCALSCALE:GREGORIAN");
        string[] l = Lines(CalendarReplyWriter.Write(Only(text), "b@example.com", ReplyStatus.Accepted, At, Opt()));
        Assert.Contains("CALSCALE:GREGORIAN", l);
        Assert.Single(l, x => x.StartsWith("DTSTAMP"));
        Assert.Contains("DTSTAMP:20261128T040015Z", l);
    }

    [Fact]
    public void Comment_and_product_id_are_written_as_escaped_text()
    {
        var o = new CalendarReplyOptions("-//Acme, Inc//Mail; 2//EN") { Comment = "Running late, sorry; see\r\nyou \\ soon" };
        string[] l = Lines(CalendarReplyWriter.Write(Only(GroupRequest), "b@example.com", ReplyStatus.Accepted, At, o));
        Assert.Contains("PRODID:-//Acme\\, Inc//Mail\\; 2//EN", l);
        Assert.Contains("COMMENT:Running late\\, sorry\\; see\\nyou \\\\ soon", l);
        // And it reads back as the note.
        CalendarReply r = CalendarReplyWriter.Write(Only(GroupRequest), "b@example.com", ReplyStatus.Accepted, At, o);
        SchedulingResponse back = SchedulingMessage.From(Cal(r.Text))!.Items.Single().Responses.Single();
        Assert.Equal("Running late, sorry; see\nyou \\ soon", back.Comment);
        Assert.Equal(ParticipationStatus.Accepted, back.Status);
    }

    [Fact]
    public void Long_lines_fold_at_75_octets_and_unfold_to_the_received_line()
    {
        string cn = string.Concat(Enumerable.Repeat("Ārjun Rāo ", 12));
        string line = $"ATTENDEE;CN=\"{cn}\";RSVP=TRUE:mailto:b@example.com";
        string text = GroupRequest.Replace("ATTENDEE;RSVP=TRUE;CUTYPE=INDIVIDUAL:mailto:b@example.com", line);
        CalendarReply r = CalendarReplyWriter.Write(Only(text), "b@example.com", ReplyStatus.Accepted, At, Opt());
        foreach (string physical in r.Text.Split("\r\n")) Assert.True(Encoding.UTF8.GetByteCount(physical) <= 75, physical);
        Assert.Contains($"ATTENDEE;CN=\"{cn}\";RSVP=TRUE;PARTSTAT=ACCEPTED:mailto:b@example.com", Lines(r));
        Assert.DoesNotContain('�', r.Text);
    }

    [Fact]
    public void A_folded_request_line_is_echoed_unfolded_then_refolded()
    {
        string folded = GroupRequest.Replace("SUMMARY:Conference", "SUMMARY:Confer\n ence about the \n plan");
        Assert.Contains("SUMMARY:Conference about the plan", Lines(CalendarReplyWriter.Write(Only(folded), "b@example.com", ReplyStatus.Accepted, At, Opt())));
    }

    // ---------------------------------------------------------------- Q4, Q5, D6 notes

    [Fact]
    public void A_tzid_without_vtimezone_is_echoed_with_a_note_and_no_zone_is_made_up()
    {
        string text = GroupRequest.Replace("DTSTART:19970701T200000Z", "DTSTART;TZID=Asia/Kolkata:19970701T200000")
                                  .Replace("DTEND:19970701T210000Z", "DTEND;TZID=Asia/Kolkata:19970701T210000");
        CalendarReply r = CalendarReplyWriter.Write(Only(text), "b@example.com", ReplyStatus.Accepted, At, Opt());
        Assert.DoesNotContain("VTIMEZONE", r.Text);
        Assert.Contains("DTSTART;TZID=Asia/Kolkata:19970701T200000", Lines(r));
        Assert.Single(r.Notes, n => n.Code == PimWarningCode.TimeZoneNotInRequest && n.Message.Contains("Asia/Kolkata"));
    }

    [Fact]
    public void A_replier_not_on_the_list_gets_an_added_line_and_a_note()
    {
        var o = Opt();
        o.AttendeeName = "Dev \"D\" Das";
        CalendarReply r = CalendarReplyWriter.Write(Only(GroupRequest), " dev@example.com ", ReplyStatus.Accepted, At, o);
        Assert.Contains("ATTENDEE;CN=\"Dev ^'D^' Das\";PARTSTAT=ACCEPTED:mailto:dev@example.com", Lines(r));
        Assert.Single(r.Notes, n => n.Code == PimWarningCode.AttendeeAdded);
        Assert.Single(Lines(r), x => x.StartsWith("ATTENDEE"));
        Assert.Equal("Dev \"D\" Das", SchedulingMessage.From(Cal(r.Text))!.Items.Single().Responses.Single().Attendee.CommonName);

        CalendarReply sip = CalendarReplyWriter.Write(Only(GroupRequest), "sip:dev@example.com", ReplyStatus.Declined, At, Opt());
        Assert.Contains("ATTENDEE;PARTSTAT=DECLINED:sip:dev@example.com", Lines(sip));
    }

    [Fact]
    public void Two_matching_lines_answer_the_first_with_a_note()
    {
        string text = GroupRequest.Replace("ATTENDEE;RSVP=TRUE;CUTYPE=INDIVIDUAL:mailto:c@example.com", "ATTENDEE;ROLE=OPT-PARTICIPANT:mailto:B@example.com");
        CalendarReply r = CalendarReplyWriter.Write(Only(text), "b@example.com", ReplyStatus.Accepted, At, Opt());
        Assert.Contains("ATTENDEE;RSVP=TRUE;CUTYPE=INDIVIDUAL;PARTSTAT=ACCEPTED:mailto:b@example.com", Lines(r));
        Assert.Single(r.Notes, n => n.Code == PimWarningCode.AttendeeMatchedTwice);
    }

    [Fact]
    public void A_duplicate_uid_echoes_the_first_with_a_note()
    {
        string text = GroupRequest.Replace("STATUS:CONFIRMED", "STATUS:CONFIRMED\nUID:second");
        CalendarReply r = CalendarReplyWriter.Write(Only(text), "b@example.com", ReplyStatus.Accepted, At, Opt());
        Assert.DoesNotContain("UID:second", Lines(r));
        Assert.Single(r.Notes, n => n.Code == PimWarningCode.DuplicateProperty && n.Message.Contains("UID"));
    }

    // ---------------------------------------------------------------- refusals

    private static PimWriteException Refused(string text, string attendee = "b@example.com", CalendarReplyOptions? o = null)
        => Assert.Throws<PimWriteException>(() => CalendarReplyWriter.Write(Only(text), attendee, ReplyStatus.Accepted, At, o ?? Opt()));

    [Fact]
    public void Refuses_what_is_not_a_request()
    {
        Assert.Equal(PimWriteProblem.NotARequest, Refused(GroupReply, "b@example.com").Problem);
        Assert.Equal(PimWriteProblem.NotARequest, Refused(GroupRequest.Replace("METHOD:REQUEST", "METHOD:CANCEL")).Problem);
        Assert.Equal(PimWriteProblem.NotARequest, Refused(GroupRequest.Replace("METHOD:REQUEST\n", "")).Problem);
    }

    [Fact]
    public void Refuses_without_uid_or_organizer()
    {
        PimWriteException e = Refused(GroupRequest.Replace("UID:calsrv.example.com-873970198738777@example.com\n", ""));
        Assert.Equal(PimWriteProblem.MissingUid, e.Problem);
        Assert.Equal("UID", e.PropertyName);
        Assert.Equal(PimWriteProblem.MissingOrganizer, Refused(GroupRequest.Replace("ORGANIZER:mailto:a@example.com\n", "")).Problem);
    }

    [Fact]
    public void Refuses_vcalendar_10_and_quoted_printable_lines()
    {
        Assert.Equal(PimWriteProblem.NotICalendar20, Refused(GroupRequest.Replace("VERSION:2.0", "VERSION:1.0")).Problem);
        string qp = GroupRequest.Replace("SUMMARY:Conference", "SUMMARY;ENCODING=QUOTED-PRINTABLE:Conf=C3=A9rence");
        PimWriteException e = Refused(qp);
        Assert.Equal(PimWriteProblem.NotICalendar20, e.Problem);
        Assert.Equal("SUMMARY", e.PropertyName);
        Assert.NotNull(e.LineNumber);
    }

    [Fact]
    public void Refuses_two_partstat_parameters()
    {
        string text = GroupRequest.Replace("ATTENDEE;RSVP=TRUE;CUTYPE=INDIVIDUAL:mailto:b@example.com", "ATTENDEE;PARTSTAT=NEEDS-ACTION;PARTSTAT=TENTATIVE:mailto:b@example.com");
        Assert.Equal(PimWriteProblem.MalformedProperty, Refused(text).Problem);
    }

    [Fact]
    public void Refuses_to_echo_bytes_that_are_not_utf8()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Crlf(GroupRequest).Replace("SUMMARY:Conference", "SUMMARY:Conf\u0001rence"));
        int at = Array.IndexOf(bytes, (byte)1);
        bytes[at] = 0xE9; // a lone Latin-1 byte
        CalendarEvent e = CalendarReader.Read(bytes).Calendars.Single().Events.Single();
        PimWriteException x = Assert.Throws<PimWriteException>(() => CalendarReplyWriter.Write(e, "b@example.com", ReplyStatus.Accepted, At, Opt()));
        Assert.Equal(PimWriteProblem.MalformedProperty, x.Problem);
        Assert.Equal("SUMMARY", x.PropertyName);
    }

    [Fact]
    public void Refuses_control_characters_in_the_text_it_writes()
    {
        Assert.Equal(PimWriteProblem.CharacterNotWritable, Refused(GroupRequest, o: Opt("bad\u0007bell")).Problem);
        var o = Opt();
        o.AttendeeName = "A\u0000B";
        PimWriteException e = Refused(GroupRequest, "new@example.com", o);
        Assert.Equal(PimWriteProblem.CharacterNotWritable, e.Problem);
        Assert.Equal("CN", e.ParameterName);
        Assert.Equal("U+0000", e.Character);
    }

    [Fact]
    public void Arguments_are_checked()
    {
        CalendarEvent ev = Only(GroupRequest);
        Assert.Throws<ArgumentException>(() => CalendarReplyWriter.Write(ev, "b@example.com", ReplyStatus.Accepted, At, new CalendarReplyOptions(" ")));
        Assert.Throws<ArgumentException>(() => CalendarReplyWriter.Write(ev, " ", ReplyStatus.Accepted, At, Opt()));
        Assert.Throws<ArgumentNullException>(() => CalendarReplyWriter.Write(ev, "b@example.com", ReplyStatus.Accepted, At, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => CalendarReplyWriter.Write(ev, "b@example.com", (ReplyStatus)9, At, Opt()));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => CalendarReplyWriter.Write(ev, "b@example.com", ReplyStatus.Accepted, At, Opt(), cts.Token));
    }

    // ---------------------------------------------------------------- Q7: one occurrence with no changed copy

    private static CalendarEvent OutlookSeries() => Cal(CalendarTestData.OutlookInvite).Events.Single(e => e.RecurrenceId is null);

    [Fact]
    public void Replies_to_one_occurrence_with_a_recurrence_id_from_the_rule()
    {
        CalendarReply r = CalendarReplyWriter.Write(OutlookSeries(), new DateTime(2026, 11, 10, 10, 0, 0), "arjun.rao@example.org", ReplyStatus.Declined, At, Opt());
        string[] l = Lines(r);
        Assert.Contains("RECURRENCE-ID;TZID=Eastern Standard Time:20261110T100000", l);
        // D-438: DTSTART and DTEND of that occurrence, in the invite's own form (Outlook refuses the reply without DTSTART).
        string[] ev = EventLines(r);
        Assert.Single(ev, x => x == "DTSTART;TZID=Eastern Standard Time:20261110T100000");
        Assert.Single(ev, x => x == "DTEND;TZID=Eastern Standard Time:20261110T110000");
        Assert.Contains("SUMMARY;LANGUAGE=en-US:Weekly review", l);
        Assert.Contains("SEQUENCE:1", l);
        Assert.Single(l, x => x == "BEGIN:VTIMEZONE");
        Assert.Empty(r.Notes);
        // It reads back as a reply about that one occurrence.
        SchedulingItem back = SchedulingMessage.From(Cal(r.Text))!.Items.Single();
        Assert.True(back.IsSingleOccurrence);
        Assert.Equal(new DateTime(2026, 11, 10, 10, 0, 0), back.RecurrenceId!.Value.Value);
    }

    [Fact]
    public void The_occurrence_overload_takes_what_expand_gives()
    {
        CalendarEvent series = OutlookSeries();
        var resolver = new CalendarTimeResolver(series.Owner!);
        CalendarOccurrence occ = series.Recurrence!.Expand(new DateTimeOffset(2026, 11, 17, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 18, 0, 0, 0, TimeSpan.Zero), resolver).Occurrences.Single();
        Assert.Contains("RECURRENCE-ID;TZID=Eastern Standard Time:20261117T100000", Lines(CalendarReplyWriter.Write(series, occ, "arjun.rao@example.org", ReplyStatus.Accepted, At, Opt())));
    }

    [Fact]
    public void An_occurrence_with_a_changed_copy_answers_the_copy()
    {
        CalendarReply r = CalendarReplyWriter.Write(OutlookSeries(), new DateTime(2026, 12, 8, 10, 0, 0), "arjun.rao@example.org", ReplyStatus.Accepted, At, Opt());
        string[] l = Lines(r);
        Assert.Contains("RECURRENCE-ID;TZID=Eastern Standard Time:20261208T100000", l);
        Assert.Contains("SEQUENCE:2", l);
        Assert.Contains("DTSTART;TZID=Eastern Standard Time:20261209T150000", l);
        Assert.Single(r.Notes, n => n.Code == PimWarningCode.OverrideUsed);
    }

    [Theory]
    [InlineData(2026, 11, 11, 10)] // a Wednesday: not in the rule
    [InlineData(2026, 11, 10, 11)] // right day, wrong time
    [InlineData(2026, 12, 22, 10)] // removed by EXDATE
    [InlineData(2027, 1, 5, 10)]   // after UNTIL
    [InlineData(2026, 10, 27, 10)] // before DTSTART
    public void Refuses_what_is_not_an_occurrence(int y, int m, int d, int h)
    {
        PimWriteException e = Assert.Throws<PimWriteException>(() =>
            CalendarReplyWriter.Write(OutlookSeries(), new DateTime(y, m, d, h, 0, 0), "arjun.rao@example.org", ReplyStatus.Accepted, At, Opt()));
        Assert.Equal(PimWriteProblem.NotAnOccurrence, e.Problem);
    }

    [Fact]
    public void Refuses_an_occurrence_of_an_event_that_does_not_repeat_or_of_a_changed_copy()
    {
        Assert.Equal(PimWriteProblem.NotAnOccurrence, Assert.Throws<PimWriteException>(() =>
            CalendarReplyWriter.Write(Only(GroupRequest), new DateTime(1997, 7, 1, 20, 0, 0), "b@example.com", ReplyStatus.Accepted, At, Opt())).Problem);
        CalendarEvent changed = Cal(CalendarTestData.OutlookInvite).Events.Single(e => e.RecurrenceId is not null);
        Assert.Equal(PimWriteProblem.NotAnOccurrence, Assert.Throws<PimWriteException>(() =>
            CalendarReplyWriter.Write(changed, new DateTime(2026, 12, 8, 10, 0, 0), "arjun.rao@example.org", ReplyStatus.Accepted, At, Opt())).Problem);
    }

    [Fact]
    public void All_day_and_utc_series_keep_dtstart_form()
    {
        string allDay = GroupRequest.Replace("DTSTART:19970701T200000Z", "DTSTART;VALUE=DATE:19970701").Replace("DTEND:19970701T210000Z\n", "RRULE:FREQ=WEEKLY;COUNT=5\n");
        string[] a = EventLines(CalendarReplyWriter.Write(Only(allDay), new DateTime(1997, 7, 15), "b@example.com", ReplyStatus.Accepted, At, Opt()));
        Assert.Contains("RECURRENCE-ID;VALUE=DATE:19970715", a);
        Assert.Contains("DTSTART;VALUE=DATE:19970715", a);
        Assert.DoesNotContain(a, x => x.StartsWith("DTEND") || x.StartsWith("DURATION")); // the invite has neither
        string allDayEnd = allDay.Replace("RRULE:", "DTEND;VALUE=DATE:19970702\nRRULE:");
        string[] a2 = EventLines(CalendarReplyWriter.Write(Only(allDayEnd), new DateTime(1997, 7, 15), "b@example.com", ReplyStatus.Accepted, At, Opt()));
        Assert.Contains("DTEND;VALUE=DATE:19970716", a2);
        string utc = GroupRequest.Replace("DTEND:19970701T210000Z\n", "DTEND:19970701T210000Z\nRRULE:FREQ=DAILY;COUNT=10\n");
        string[] u = EventLines(CalendarReplyWriter.Write(Only(utc), new DateTime(1997, 7, 3, 20, 0, 0), "b@example.com", ReplyStatus.Accepted, At, Opt()));
        Assert.Equal(new[] { "RECURRENCE-ID:19970703T200000Z", "DTSTART:19970703T200000Z", "DTEND:19970703T210000Z" },
            u.Where(x => x.StartsWith("RECURRENCE-ID") || x.StartsWith("DTSTART") || x.StartsWith("DTEND")).ToArray());
        string rdate = utc.Replace("RRULE:FREQ=DAILY;COUNT=10", "RDATE:19970801T090000Z");
        string[] rd = EventLines(CalendarReplyWriter.Write(Only(rdate), new DateTime(1997, 8, 1, 9, 0, 0), "b@example.com", ReplyStatus.Accepted, At, Opt()));
        Assert.Contains("RECURRENCE-ID:19970801T090000Z", rd);
        Assert.Contains("DTSTART:19970801T090000Z", rd);
        Assert.Contains("DTEND:19970801T100000Z", rd);
    }

    // The live Outlook test of 30 Nov 2026 (D-438), with example addresses: a weekly series with UNTIL, Outlook's form.
    private static readonly string OutlookWeekly = Helpers.Lf("""
        BEGIN:VCALENDAR
        METHOD:REQUEST
        PRODID:Microsoft Exchange Server 2010
        VERSION:2.0
        BEGIN:VTIMEZONE
        TZID:India Standard Time
        BEGIN:STANDARD
        DTSTART:16010101T000000
        TZOFFSETFROM:+0530
        TZOFFSETTO:+0530
        END:STANDARD
        BEGIN:DAYLIGHT
        DTSTART:16010101T000000
        TZOFFSETFROM:+0530
        TZOFFSETTO:+0530
        END:DAYLIGHT
        END:VTIMEZONE
        BEGIN:VEVENT
        ORGANIZER;CN=Organiser Example:mailto:organiser@example.com
        ATTENDEE;ROLE=REQ-PARTICIPANT;PARTSTAT=NEEDS-ACTION;RSVP=TRUE;CN=attendee@
         example.org:mailto:attendee@example.org
        RRULE:FREQ=WEEKLY;UNTIL=20270112T103000Z;INTERVAL=1;BYDAY=TU;WKST=SU
        UID:040000008200E00074C5B7101A82E00800000000EXAMPLE
        SUMMARY;LANGUAGE=en-IN:Chuvadi test – weekly plant watering
        DTSTART;TZID=India Standard Time:20261208T160000
        DTEND;TZID=India Standard Time:20261208T163000
        DTSTAMP:20261130T181251Z
        SEQUENCE:1
        END:VEVENT
        END:VCALENDAR
        """);

    [Fact]
    public void The_live_outlook_decline_of_one_occurrence_has_the_times_outlook_needs()
    {
        CalendarReply r = CalendarReplyWriter.Write(Only(OutlookWeekly), new DateTime(2026, 12, 29, 16, 0, 0), "attendee@example.org", ReplyStatus.Declined, At, Opt());
        string[] ev = EventLines(r);
        Assert.Equal(new[]
        {
            "UID:040000008200E00074C5B7101A82E00800000000EXAMPLE",
            "SEQUENCE:1",
            "RECURRENCE-ID;TZID=India Standard Time:20261229T160000",
            "ORGANIZER;CN=Organiser Example:mailto:organiser@example.com",
            "ATTENDEE;ROLE=REQ-PARTICIPANT;PARTSTAT=DECLINED;RSVP=TRUE;CN=attendee@example.org:mailto:attendee@example.org",
            "DTSTAMP:20261128T040015Z",
            "DTSTART;TZID=India Standard Time:20261229T160000",
            "DTEND;TZID=India Standard Time:20261229T163000",
            "SUMMARY;LANGUAGE=en-IN:Chuvadi test – weekly plant watering",
        }, ev);
        Assert.Empty(r.Notes);
    }

    private const string TestEastern = "BEGIN:VTIMEZONE\nTZID:Test Eastern\nBEGIN:STANDARD\nDTSTART:19701101T020000\nRRULE:FREQ=YEARLY;BYMONTH=11;BYDAY=1SU\nTZOFFSETFROM:-0400\nTZOFFSETTO:-0500\nEND:STANDARD\nBEGIN:DAYLIGHT\nDTSTART:19700308T020000\nRRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=2SU\nTZOFFSETFROM:-0500\nTZOFFSETTO:-0400\nEND:DAYLIGHT\nEND:VTIMEZONE\n";

    private static string Weekly(string start, string end) => "BEGIN:VCALENDAR\nPRODID:-//T//EN\nMETHOD:REQUEST\nVERSION:2.0\n" + TestEastern
        + $"BEGIN:VEVENT\nUID:dst\nORGANIZER:mailto:o@example.com\nATTENDEE:mailto:a@example.com\nDTSTART;TZID=Test Eastern:{start}\nDTEND;TZID=Test Eastern:{end}\nRRULE:FREQ=WEEKLY;COUNT=6\nEND:VEVENT\nEND:VCALENDAR\n";

    [Fact]
    public void Across_a_clock_change_dtend_keeps_the_exact_length_of_the_series()
    {
        // 01:30–03:30 EST (2 h). On 14 Mar 2027 clocks go forward at 02:00: the occurrence starts 01:30 EST and ends 2 h later, 04:30 EDT.
        string[] ev = EventLines(CalendarReplyWriter.Write(Only(Weekly("20270307T013000", "20270307T033000")), new DateTime(2027, 3, 14, 1, 30, 0), "a@example.com", ReplyStatus.Declined, At, Opt()));
        Assert.Contains("DTSTART;TZID=Test Eastern:20270314T013000", ev);
        Assert.Contains("DTEND;TZID=Test Eastern:20270314T043000", ev);
        Assert.Single(ev, x => x.StartsWith("RECURRENCE-ID;TZID=Test Eastern:20270314T013000"));
    }

    [Fact]
    public void An_end_in_the_repeated_hour_is_written_as_the_wall_clock_end()
    {
        // 00:30–02:30 EDT. On 7 Nov 2027 clocks go back at 02:00: 2 h after 00:30 EDT is the second 01:30, which a TZID time
        // cannot name; the wall-clock end (00:30 + 2 h = 02:30) is written, as calendar clients do.
        string[] ev = EventLines(CalendarReplyWriter.Write(Only(Weekly("20271031T003000", "20271031T023000")), new DateTime(2027, 11, 7, 0, 30, 0), "a@example.com", ReplyStatus.Declined, At, Opt()));
        Assert.Contains("DTSTART;TZID=Test Eastern:20271107T003000", ev);
        Assert.Contains("DTEND;TZID=Test Eastern:20271107T023000", ev);
    }

    [Fact]
    public void Duration_is_echoed_and_floating_times_stay_floating()
    {
        string dur = GroupRequest.Replace("DTEND:19970701T210000Z\n", "DURATION;X-A=1:PT45M\nRRULE:FREQ=DAILY;COUNT=3\n");
        string[] d = EventLines(CalendarReplyWriter.Write(Only(dur), new DateTime(1997, 7, 2, 20, 0, 0), "b@example.com", ReplyStatus.Accepted, At, Opt()));
        Assert.Contains("DTSTART:19970702T200000Z", d);
        Assert.Contains("DURATION;X-A=1:PT45M", d);
        Assert.DoesNotContain(d, x => x.StartsWith("DTEND"));
        string floating = GroupRequest.Replace("DTSTART:19970701T200000Z", "DTSTART;X-KEEP=yes:19970701T090000").Replace("DTEND:19970701T210000Z", "DTEND:19970701T093000\nRRULE:FREQ=DAILY;COUNT=5");
        string[] f = EventLines(CalendarReplyWriter.Write(Only(floating), new DateTime(1997, 7, 3, 9, 0, 0), "b@example.com", ReplyStatus.Accepted, At, Opt()));
        Assert.Contains("RECURRENCE-ID:19970703T090000", f);
        Assert.Contains("DTSTART;X-KEEP=yes:19970703T090000", f); // every DTSTART parameter as written; only the value changes
        Assert.Contains("DTEND:19970703T093000", f);
    }

    [Fact]
    public void An_unreadable_dtend_is_refused_not_guessed()
    {
        string bad = GroupRequest.Replace("DTEND:19970701T210000Z\n", "DTEND:soon\nRRULE:FREQ=DAILY;COUNT=3\n");
        PimWriteException e = Assert.Throws<PimWriteException>(() =>
            CalendarReplyWriter.Write(Only(bad), new DateTime(1997, 7, 2, 20, 0, 0), "b@example.com", ReplyStatus.Accepted, At, Opt()));
        Assert.Equal(PimWriteProblem.MalformedProperty, e.Problem);
        Assert.Equal("DTEND", e.PropertyName);
    }

    [Fact]
    public void Running_out_of_budget_is_its_own_refusal()
    {
        string text = GroupRequest.Replace("DTEND:19970701T210000Z\n", "DTEND:19970701T210000Z\nRRULE:FREQ=DAILY;COUNT=100000\n");
        var o = Opt();
        o.TimeOptions = new CalendarTimeOptions { MaxRecurrenceIterations = 50 };
        PimWriteException e = Assert.Throws<PimWriteException>(() =>
            CalendarReplyWriter.Write(Only(text), new DateTime(2000, 1, 1, 20, 0, 0), "b@example.com", ReplyStatus.Accepted, At, o));
        Assert.Equal(PimWriteProblem.OccurrenceBeyondLimit, e.Problem);
        Assert.Contains("RECURRENCE-ID:20000101T200000Z", Lines(CalendarReplyWriter.Write(Only(text), new DateTime(2000, 1, 1, 20, 0, 0), "b@example.com", ReplyStatus.Accepted, At, Opt())));
    }

    [Fact]
    public void Echoing_a_deeply_nested_vtimezone_does_not_recurse()
    {
        var sb = new StringBuilder("BEGIN:VCALENDAR\r\nMETHOD:REQUEST\r\nVERSION:2.0\r\nBEGIN:VTIMEZONE\r\nTZID:Deep\r\n");
        for (int i = 0; i < 20_000; i++) sb.Append("BEGIN:X-N\r\n");
        for (int i = 0; i < 20_000; i++) sb.Append("END:X-N\r\n");
        sb.Append("END:VTIMEZONE\r\nBEGIN:VEVENT\r\nUID:u\r\nORGANIZER:mailto:o@example.com\r\nDTSTART;TZID=Deep:20260101T090000\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n");
        CalendarEvent e = CalendarReader.Read(sb.ToString(), CalendarReaderOptions.ForTrustedInput()).Calendars.Single().Events.Single();
        string? text = null;
        var t = new Thread(() => text = CalendarReplyWriter.Write(e, "x@example.com", ReplyStatus.Accepted, At, Opt()).Text, 256 * 1024);
        t.Start();
        t.Join();
        Assert.NotNull(text);
        Assert.Equal(20_000, Unfold(text!).Split("\r\n").Count(l => l == "BEGIN:X-N"));
    }
}

using System.Text.Json;
using Chuvadi.Pim.Calendars;
using static Chuvadi.Pim.Tests.Helpers;

namespace Chuvadi.Pim.Tests;

/// <summary>
/// 0.3.0 (D-515, D-518): PUBLISH, ADD, REFRESH, COUNTER and DECLINECOUNTER recognised and checked against RFC 5546
/// §3.2, driven by Oracle/rfc5546-vevent-required.json (hand-written from the RFC text, not from the code), and the
/// COUNTER proposal model.
/// </summary>
public class Rfc5546MethodTests
{
    private static readonly string[] Methods = { "PUBLISH", "ADD", "REFRESH", "COUNTER", "DECLINECOUNTER" };
    private static readonly string[] Kinds = { "VEVENT", "VTODO" };

    private static JsonElement Table()
        => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Oracle", "rfc5546-vevent-required.json"))).RootElement;

    private static string[] Rfc(string kind, string method, string list)
        => Table().GetProperty(kind).GetProperty(method).GetProperty(list).EnumerateArray().Select(e => e.GetString()!).OrderBy(x => x, StringComparer.Ordinal).ToArray();

    private static string Line(string p) => p switch
    {
        "UID" => "UID:u1",
        "DTSTAMP" => "DTSTAMP:20270101T000000Z",
        "DTSTART" => "DTSTART:20270105T100000Z",
        "ORGANIZER" => "ORGANIZER:mailto:o@example.org",
        "SUMMARY" => "SUMMARY:Tumour board",
        "SEQUENCE" => "SEQUENCE:1",
        "ATTENDEE" => "ATTENDEE:mailto:a@example.org",
        "PRIORITY" => "PRIORITY:5",
        "VALARM" => "BEGIN:VALARM\nACTION:DISPLAY\nTRIGGER:-PT15M\nEND:VALARM",
        "RRULE" => "RRULE:FREQ=DAILY;COUNT=2",
        "RDATE" or "EXDATE" or "DTEND" or "DUE" or "COMPLETED" or "CREATED" or "LAST-MODIFIED" or "RECURRENCE-ID" => p + ":20270106T100000Z",
        "DURATION" => "DURATION:PT1H",
        "GEO" => "GEO:18.5;73.8",
        "PERCENT-COMPLETE" => "PERCENT-COMPLETE:10",
        "REQUEST-STATUS" => "REQUEST-STATUS:2.0;Success",
        _ => p + ":x",
    };

    /// <summary>A component with exactly the RFC's required properties for the method, plus <paramref name="extra"/>.</summary>
    private static string Message(string kind, string method, string? leaveOut = null, string? extra = null)
    {
        var lines = Rfc(kind, method, "required").Where(p => p != leaveOut).Select(Line).ToList();
        if (extra is not null) lines.Add(Line(extra));
        return "BEGIN:VCALENDAR\nVERSION:2.0\nPRODID:-//t//EN\nMETHOD:" + method + "\nBEGIN:" + kind + "\n" + string.Join("\n", lines)
            + "\nEND:" + kind + "\nEND:VCALENDAR";
    }

    private static SchedulingMessage Msg(string ics)
        => SchedulingMessage.From(CalendarReader.Read(Crlf(ics)).Calendars.Single())!;

    [Fact]
    public void The_library_tables_are_the_rfc_tables()
    {
        foreach (string kind in Kinds)
            foreach (string method in Methods)
            {
                SchedulingMessage.MethodRule rule = SchedulingMessage.Rules[(SchedulingMessage.MethodOf(method), kind == "VTODO")];
                Assert.Equal(Rfc(kind, method, "required"), rule.Required.OrderBy(x => x, StringComparer.Ordinal).ToArray());
                Assert.Equal(Rfc(kind, method, "forbidden"), rule.Forbidden.OrderBy(x => x, StringComparer.Ordinal).ToArray());
            }
    }

    [Theory]
    [InlineData("PUBLISH", SchedulingMethod.Publish)]
    [InlineData("ADD", SchedulingMethod.Add)]
    [InlineData("REFRESH", SchedulingMethod.Refresh)]
    [InlineData("COUNTER", SchedulingMethod.Counter)]
    [InlineData("DECLINECOUNTER", SchedulingMethod.DeclineCounter)]
    [InlineData(" counter ", SchedulingMethod.Counter)]
    [InlineData("X-PROPOSE", SchedulingMethod.Other)]
    public void Each_method_is_recognised_and_its_text_kept(string text, SchedulingMethod expected)
    {
        SchedulingMessage m = Msg(Message("VEVENT", "PUBLISH").Replace("METHOD:PUBLISH", "METHOD:" + text));
        Assert.Equal(expected, m.Method);
        Assert.Equal(text, m.MethodText);
    }

    [Fact]
    public void A_message_with_exactly_the_rfc_properties_has_no_problems()
    {
        foreach (string kind in Kinds)
            foreach (string method in Methods)
            {
                SchedulingMessage m = Msg(Message(kind, method));
                Assert.True(m.Problems.Count == 0, kind + " " + method + ": " + string.Join(" | ", m.Problems));
            }
    }

    [Fact]
    public void Each_missing_required_property_is_one_problem()
    {
        foreach (string kind in Kinds)
            foreach (string method in Methods)
                foreach (string p in Rfc(kind, method, "required"))
                {
                    PimWarning w = Assert.Single(Msg(Message(kind, method, leaveOut: p)).Problems);
                    Assert.Equal(PimWarningCode.SchedulingProblem, w.Code);
                    Assert.EndsWith(" has no " + p + ".", w.Message);
                    Assert.StartsWith(kind + " in a", w.Message);
                    Assert.Equal(5, w.LineNumber);
                }
    }

    [Fact]
    public void Each_forbidden_property_or_alarm_is_one_problem_and_is_kept()
    {
        foreach (string kind in Kinds)
            foreach (string method in Methods)
                foreach (string p in Rfc(kind, method, "forbidden"))
                {
                    CalendarReadResult read = CalendarReader.Read(Crlf(Message(kind, method, extra: p)));
                    SchedulingMessage m = SchedulingMessage.From(read.Calendars.Single())!;
                    PimWarning w = Assert.Single(m.Problems, x => x.Message.Contains(" has 1 " + p));
                    Assert.Contains("RFC 5546 says it has none (kept as read)", w.Message);
                    CalendarItem item = (CalendarItem)read.Calendars.Single().Components.Single();
                    Assert.True(p == "VALARM" ? item.Alarms.Count == 1 : item.FindProperty(p) is not null, p + " was not kept");
                }
    }

    [Fact]
    public void Add_needs_a_sequence_above_0_and_declinecounter_may_list_many_attendees()
    {
        foreach (string kind in Kinds)
        {
            Assert.Contains("SEQUENCE 0", Assert.Single(Msg(Message(kind, "ADD").Replace("SEQUENCE:1", "SEQUENCE:0")).Problems).Message);
            Assert.Empty(Msg(Message(kind, "DECLINECOUNTER").Replace("ATTENDEE:mailto:a@example.org", "ATTENDEE:mailto:a@example.org\nATTENDEE:mailto:b@example.org")).Problems);
        }
    }

    // ---- the COUNTER model --------------------------------------------------------------------------------------

    private const string Held = "BEGIN:VCALENDAR\nVERSION:2.0\nPRODID:-//t//EN\nBEGIN:VEVENT\nUID:u1\nDTSTAMP:20270101T000000Z\nSEQUENCE:1\n"
        + "DTSTART;TZID=Asia/Kolkata:20270105T100000\nDTEND;TZID=Asia/Kolkata:20270105T110000\nLOCATION:Room 4\nSUMMARY:Tumour board\n"
        + "ORGANIZER:mailto:o@example.org\nEND:VEVENT\nEND:VCALENDAR";

    private const string Counter = "BEGIN:VCALENDAR\nVERSION:2.0\nPRODID:-//t//EN\nMETHOD:COUNTER\nBEGIN:VEVENT\nUID:u1\nDTSTAMP:20270102T080000Z\n"
        + "SEQUENCE:1\nDTSTART;TZID=Asia/Kolkata:20270105T143000\nDTEND;TZID=Asia/Kolkata:20270105T153000\nLOCATION:Room 4\nSUMMARY:Tumour board\n"
        + "ORGANIZER:mailto:o@example.org\nATTENDEE;CN=Asha Menon;PARTSTAT=TENTATIVE:mailto:asha@example.org\nCOMMENT:Clinic runs late; can we start at 14:30?\n"
        + "END:VEVENT\nEND:VCALENDAR";

    [Fact]
    public void A_counter_shows_its_proposal_as_written()
    {
        SchedulingMessage m = Msg(Counter);
        Assert.Empty(m.Problems);
        SchedulingProposal p = Assert.Single(m.Items).Proposal!;
        Assert.Equal(new DateTime(2027, 1, 5, 14, 30, 0), p.Start!.Value.Value);
        Assert.Equal("Asia/Kolkata", p.Start.Value.TimeZoneId);
        Assert.Equal(new DateTime(2027, 1, 5, 15, 30, 0), p.End!.Value.Value);
        Assert.Equal("Room 4", p.Location);
        Assert.Equal("Asha Menon", Assert.Single(p.Attendees).CommonName);
        Assert.Equal("Clinic runs late; can we start at 14:30?", p.Comment);
        Assert.Null(p.Duration);
    }

    [Fact]
    public void A_counter_compared_with_the_held_event_lists_only_what_changed()
    {
        CalendarEvent held = CalendarReader.Read(Crlf(Held)).Calendars.Single().Events.Single();
        IReadOnlyList<SchedulingChange> changes = Msg(Counter).Items.Single().Proposal!.Changes(held);
        Assert.Equal(new[] { "DTSTART", "DTEND" }, changes.Select(c => c.Name).ToArray());
        Assert.Equal("20270105T100000", changes[0].Held!.Value);
        Assert.Equal("20270105T143000", changes[0].Proposed!.Value);
        // Nothing is resolved or normalised: the same instant written in another zone is a change.
        string utc = Counter.Replace("DTSTART;TZID=Asia/Kolkata:20270105T143000", "DTSTART:20270105T043000Z");
        Assert.Contains(Msg(utc).Items.Single().Proposal!.Changes(held), c => c.Name == "DTSTART");
        // A property on one side only is a change.
        string dur = Counter.Replace("DTEND;TZID=Asia/Kolkata:20270105T153000", "DURATION:PT90M");
        Assert.Equal(new[] { "DTSTART", "DTEND", "DURATION" }, Msg(dur).Items.Single().Proposal!.Changes(held).Select(c => c.Name).ToArray());
        Assert.Null(Msg(dur).Items.Single().Proposal!.Changes(held)[2].Held);
    }

    [Fact]
    public void Only_a_counter_has_a_proposal_and_a_todo_counter_needs_no_dtstart()
    {
        Assert.Null(Msg(Message("VEVENT", "REFRESH")).Items.Single().Proposal);
        Assert.Null(Msg(Message("VEVENT", "DECLINECOUNTER")).Items.Single().Proposal);
        SchedulingMessage t = Msg(Message("VTODO", "COUNTER")); // RFC 5546 §3.4.7: no DTSTART needed
        Assert.Empty(t.Problems);
        Assert.NotNull(t.Items.Single().Proposal);
        Assert.Null(t.Items.Single().Proposal!.Start);
    }
}

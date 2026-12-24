using System.Globalization;
using System.Text.Json;
using Chuvadi.Pim.Calendars;
using static Chuvadi.Pim.Tests.Helpers;

namespace Chuvadi.Pim.Tests;

/// <summary>
/// 0.3.0 (D-515, D-518): RANGE=THISANDFUTURE moves the later instances and gives them the override's length
/// (RFC 5545 §3.8.4.4). Expected times come from Oracle/rfc5545-thisandfuture.json, written by hand from the RFC text.
/// Arun's choices: a Range mark (Q-C1), REPLY at the moved times (Q-C2), the same clock time across DST (Q-C3).
/// </summary>
public class ThisAndFutureTests
{
    private static CalendarEvent Series(string body)
        => CalendarReader.Read(Crlf("BEGIN:VCALENDAR\nVERSION:2.0\nPRODID:-//t//EN\nMETHOD:REQUEST\n" + body + "\nEND:VCALENDAR"))
            .Calendars.Single().Events.Single(e => e.RecurrenceId is null);

    private static CalendarTimeResolver Resolver(CalendarEvent e) => new((CalendarObject)e.Owner!, new CalendarTimeOptions { UseSystemTimeZones = false });

    private static OccurrenceResult Expand(CalendarEvent e, DateTimeOffset? from = null, DateTimeOffset? to = null)
        => e.Recurrence!.Expand(from ?? DateTimeOffset.MinValue, to ?? DateTimeOffset.MaxValue, Resolver(e));

    /// <summary>"2027-01-04T09:00Z/10:00Z" for each occurrence, in UTC.</summary>
    private static string[] Shown(OccurrenceResult r) => r.Occurrences.Select(o =>
        o.Start.Instant!.Value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm'Z'", CultureInfo.InvariantCulture) + "/"
        + o.End!.Value.Instant!.Value.UtcDateTime.ToString("HH:mm'Z'", CultureInfo.InvariantCulture)).ToArray();

    private static string[] Oracle(string name)
    {
        JsonElement root = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Oracle", "rfc5545-thisandfuture.json"))).RootElement;
        foreach (JsonElement c in root.GetProperty("cases").EnumerateArray())
            if (c.GetProperty("name").GetString() == name) return c.GetProperty("expect").EnumerateArray().Select(x => x.GetString()!).ToArray();
        throw new InvalidOperationException(name);
    }

    private const string Head = "BEGIN:VEVENT\nUID:s\nDTSTART:20270104T090000Z\nDTEND:20270104T100000Z\n";

    private static string Override(string rid, string start, string end, bool range = false)
        => "BEGIN:VEVENT\nUID:s\nRECURRENCE-ID" + (range ? ";RANGE=THISANDFUTURE" : "") + ":" + rid + "\nDTSTART:" + start + "\nDTEND:" + end + "\nSUMMARY:moved\nEND:VEVENT";

    // ---- the RFC 5545 §3.8.4.4 table --------------------------------------------------------------------------

    [Fact]
    public void Two_hours_later()
    {
        CalendarEvent e = Series(Head + "RRULE:FREQ=DAILY;COUNT=5\nEND:VEVENT\n" + Override("20270106T090000Z", "20270106T110000Z", "20270106T120000Z", range: true));
        OccurrenceResult r = Expand(e);
        Assert.Equal(Oracle("two hours later"), Shown(r));
        Assert.Empty(r.Warnings);
        Assert.Null(r.Occurrences[3].Override);
        Assert.Equal("moved", r.Occurrences[3].Range!.Summary);
        Assert.Equal(new DateTime(2027, 1, 7, 9, 0, 0), r.Occurrences[3].OriginalStart); // the RECURRENCE-ID that names it
    }

    [Fact]
    public void Longer_duration_only()
    {
        CalendarEvent e = Series(Head + "RRULE:FREQ=DAILY;COUNT=3\nEND:VEVENT\n" + Override("20270105T090000Z", "20270105T090000Z", "20270105T113000Z", range: true));
        Assert.Equal(Oracle("longer duration only"), Shown(Expand(e)));
    }

    [Fact]
    public void A_later_instance_with_its_own_override_is_not_affected()
    {
        CalendarEvent e = Series(Head + "RRULE:FREQ=DAILY;COUNT=4\nEND:VEVENT\n"
            + Override("20270105T090000Z", "20270105T100000Z", "20270105T110000Z", range: true) + "\n"
            + Override("20270107T090000Z", "20270107T150000Z", "20270107T160000Z"));
        Assert.Equal(Oracle("a later instance with its own override is not affected"), Shown(Expand(e)));
    }

    [Fact]
    public void Exdate_still_removes()
    {
        CalendarEvent e = Series(Head + "RRULE:FREQ=DAILY;COUNT=4\nEXDATE:20270106T090000Z\nEND:VEVENT\n"
            + Override("20270105T090000Z", "20270105T100000Z", "20270105T110000Z", range: true));
        Assert.Equal(Oracle("EXDATE still removes"), Shown(Expand(e)));
    }

    [Fact]
    public void Two_ranges_the_later_governs_and_rdates_follow_too()
    {
        CalendarEvent e = Series(Head + "RRULE:FREQ=DAILY;COUNT=5\nRDATE:20270110T090000Z\nEND:VEVENT\n"
            + Override("20270105T090000Z", "20270105T100000Z", "20270105T110000Z", range: true) + "\n"
            + Override("20270107T090000Z", "20270107T120000Z", "20270107T130000Z", range: true));
        Assert.Equal(new[] { "2027-01-04T09:00Z/10:00Z", "2027-01-05T10:00Z/11:00Z", "2027-01-06T10:00Z/11:00Z",
            "2027-01-07T12:00Z/13:00Z", "2027-01-08T12:00Z/13:00Z", "2027-01-10T12:00Z/13:00Z" }, Shown(Expand(e)));
    }

    [Fact]
    public void Moved_instances_cross_the_window_edges()
    {
        // Moved 3 days later: the 3 Jan instance (before the window) lands in it. Moved 2 days earlier: 10 Jan lands in it.
        CalendarEvent later = Series(Head.Replace("20270104T", "20270101T") + "RRULE:FREQ=DAILY;COUNT=6\nEND:VEVENT\n"
            + Override("20270102T090000Z", "20270105T090000Z", "20270105T100000Z", range: true));
        OccurrenceResult a = Expand(later, new DateTimeOffset(2027, 1, 6, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 1, 7, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(new[] { "2027-01-06T09:00Z/10:00Z" }, Shown(a));
        Assert.Equal(new DateTime(2027, 1, 3, 9, 0, 0), a.Occurrences[0].OriginalStart);

        CalendarEvent earlier = Series(Head + "RRULE:FREQ=DAILY;COUNT=8\nEND:VEVENT\n" + Override("20270105T090000Z", "20270103T090000Z", "20270103T100000Z", range: true));
        OccurrenceResult b = Expand(earlier, new DateTimeOffset(2027, 1, 8, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 1, 9, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(new[] { "2027-01-08T09:00Z/10:00Z" }, Shown(b));
        Assert.Equal(new DateTime(2027, 1, 10, 9, 0, 0), b.Occurrences[0].OriginalStart);
    }

    // ---- the flips ---------------------------------------------------------------------------------------------

    [Fact]
    public void The_reply_lookup_reading_is_0_2_0s()
    {
        CalendarEvent e = Series(Head + "RRULE:FREQ=DAILY;COUNT=5\nEND:VEVENT\n" + Override("20270106T090000Z", "20270106T110000Z", "20270106T120000Z", range: true));
        OccurrenceResult r = e.Recurrence!.ExpandCore(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, Resolver(e), renderRange: false);
        Assert.Equal("2027-01-07T09:00Z/10:00Z", Shown(r)[3]);
        Assert.Equal(PimWarningCode.RangeNotApplied, Assert.Single(r.Warnings).Code);
        Assert.Empty(Expand(e).Warnings);
    }

    [Fact]
    public void Q_C1_a_moved_occurrence_has_range_set_and_override_null()
    {
        CalendarEvent e = Series(Head + "RRULE:FREQ=DAILY;COUNT=3\nEND:VEVENT\n" + Override("20270105T090000Z", "20270105T100000Z", "20270105T110000Z", range: true));
        CalendarOccurrence a = Expand(e).Occurrences[2];
        Assert.Equal("moved", a.Range!.Summary);
        Assert.Null(a.Override);
        Assert.Null(Expand(e).Occurrences[0].Range);
        Assert.Equal("moved", Expand(e).Occurrences[1].Override!.Summary); // its own instance: the override itself
    }

    private const string Zone = "BEGIN:VTIMEZONE\nTZID:Test/Central\nBEGIN:STANDARD\nDTSTART:19701025T030000\nTZOFFSETFROM:+0200\nTZOFFSETTO:+0100\n"
        + "RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU\nEND:STANDARD\nBEGIN:DAYLIGHT\nDTSTART:19700329T020000\nTZOFFSETFROM:+0100\nTZOFFSETTO:+0200\n"
        + "RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU\nEND:DAYLIGHT\nEND:VTIMEZONE\n";

    [Fact]
    public void Q_C3_a_move_across_a_clock_change_keeps_the_clock_time()
    {
        // The 26 Mar 2027 instance (before the change on 28 Mar) moves to Mon 29 Mar 09:00, after it: 3 days on the wall
        // clock (3 days minus 1 hour exactly). The 2 Apr instance then lands on 5 Apr at 09:00, not 08:00.
        CalendarEvent e = Series(Zone + "BEGIN:VEVENT\nUID:s\nDTSTART;TZID=Test/Central:20270319T090000\nDTEND;TZID=Test/Central:20270319T100000\n"
            + "RRULE:FREQ=WEEKLY;COUNT=3\nEND:VEVENT\nBEGIN:VEVENT\nUID:s\nRECURRENCE-ID;RANGE=THISANDFUTURE;TZID=Test/Central:20270326T090000\n"
            + "DTSTART;TZID=Test/Central:20270329T090000\nDTEND;TZID=Test/Central:20270329T100000\nEND:VEVENT");
        CalendarOccurrence wall = Expand(e).Occurrences[2];
        Assert.Equal(new DateTime(2027, 4, 5, 9, 0, 0), wall.Start.Value.Value);
        Assert.Equal(new DateTimeOffset(2027, 4, 5, 7, 0, 0, TimeSpan.Zero), wall.Start.Instant);
        Assert.Equal(new DateTime(2027, 4, 2, 9, 0, 0), wall.OriginalStart);
    }

    // ---- the REPLY (Q-C2) --------------------------------------------------------------------------------------

    private const string Invite = "BEGIN:VEVENT\nUID:s\nDTSTAMP:20270101T000000Z\nSEQUENCE:0\nDTSTART:20270104T090000Z\nDTEND:20270104T100000Z\n"
        + "RRULE:FREQ=DAILY;COUNT=5\nSUMMARY:Board\nORGANIZER:mailto:o@example.org\nATTENDEE;RSVP=TRUE:mailto:a@example.org\nEND:VEVENT\n"
        + "BEGIN:VEVENT\nUID:s\nDTSTAMP:20270101T000000Z\nSEQUENCE:0\nRECURRENCE-ID;RANGE=THISANDFUTURE:20270106T090000Z\nDTSTART:20270106T110000Z\n"
        + "DTEND:20270106T123000Z\nSUMMARY:Board (later)\nORGANIZER:mailto:o@example.org\nATTENDEE;RSVP=TRUE:mailto:a@example.org\nEND:VEVENT";

    private static CalendarReply Reply(int day)
        => CalendarReplyWriter.Write(Series(Invite), new DateTime(2027, 1, day, 9, 0, 0), "a@example.org", ReplyStatus.Accepted,
            new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero), new CalendarReplyOptions("-//t//EN"));

    [Fact]
    public void Q_C2_a_reply_to_a_moved_occurrence_gives_the_moved_times()
    {
        CalendarReply r = Reply(8);
        Assert.Contains("\r\nRECURRENCE-ID:20270108T090000Z\r\n", r.Text);
        Assert.Contains("\r\nDTSTART:20270108T110000Z\r\n", r.Text);
        Assert.Contains("\r\nDTEND:20270108T123000Z\r\n", r.Text);
        Assert.Contains(r.Notes, n => n.Code == PimWarningCode.OverrideUsed && n.Message.Contains("RANGE=THISANDFUTURE"));
    }

    [Fact]
    public void A_reply_before_the_range_is_unchanged()
    {
        string r = Reply(5).Text;
        Assert.Contains("\r\nDTSTART:20270105T090000Z\r\n", r);
        Assert.Contains("\r\nDTEND:20270105T100000Z\r\n", r);
    }
}

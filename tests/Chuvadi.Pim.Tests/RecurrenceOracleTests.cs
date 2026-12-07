using System.Globalization;
using System.Text.Json;
using Chuvadi.Pim.Calendars;

namespace Chuvadi.Pim.Tests;

/// <summary>
/// 1,600 rules (41 shaped after RFC 5545 §3.8.5.3, the rest random) against the instances python-dateutil gives,
/// run as a black box and pinned in Oracle/rrule-oracle.jsonl (test-only, D-163/D-164; generator beside it).
/// </summary>
public class RecurrenceOracleTests
{
    /// <summary>
    /// Where the oracle and RFC 5545 part ways, the RFC wins (clean room). dateutil builds the first WEEKLY period from
    /// DTSTART onwards, so BYSETPOS counts from DTSTART; RFC 5545 §3.3.10 applies BYSETPOS to the whole week (from
    /// WKST) that holds DTSTART and only then drops instances before DTSTART. Exactly these generated rules show it.
    /// </summary>
    private static readonly HashSet<string> KnownOracleDifferences = new()
    {
        "20040206T011500 FREQ=WEEKLY;BYDAY=FR,TU,SA,TH;BYSETPOS=2,1",
        "20110128T051500 FREQ=WEEKLY;BYDAY=FR,WE,TU,SU;BYSETPOS=2,1",
        "20271027T210000 FREQ=WEEKLY;WKST=TU;BYDAY=SA,WE,MO,TU;BYSETPOS=3,1",
    };

    [Fact]
    public void Weekly_bysetpos_counts_the_whole_first_week_as_rfc5545_says()
    {
        string ics = "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:o\r\nDTSTART:20040206T011500\r\nRRULE:FREQ=WEEKLY;BYDAY=FR,TU,SA,TH;BYSETPOS=2,1;COUNT=3\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        CalendarObject cal = CalendarReader.Read(ics).Calendars.Single();
        OccurrenceResult r = cal.Events.Single().Recurrence!.Expand(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, new CalendarTimeResolver(cal));
        // Week of 2 Feb: Tue 3 and Thu 5 are the first two, both before DTSTART; DTSTART counts as the first instance.
        Assert.Equal(new[] { 6, 10, 12 }, r.Occurrences.Select(o => o.Start.Value.Value.Day));
    }

    [Fact]
    public void Expansion_matches_the_oracle()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Oracle", "rrule-oracle.jsonl");
        var failures = new List<string>();
        int cases = 0;
        foreach (string line in File.ReadLines(path))
        {
            cases++;
            using JsonDocument d = JsonDocument.Parse(line);
            string dtstart = d.RootElement.GetProperty("dtstart").GetString()!;
            string rule = d.RootElement.GetProperty("rule").GetString()!;
            string[] expected = d.RootElement.GetProperty("expected").EnumerateArray().Select(e => e.GetString()!).ToArray();
            string ics = $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:o\r\nDTSTART:{dtstart}\r\nRRULE:{rule}\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
            CalendarObject cal = CalendarReader.Read(ics).Calendars.Single();
            DateTime start = DateTime.ParseExact(dtstart, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
            var from = new DateTimeOffset(start, TimeSpan.Zero);
            var to = new DateTimeOffset(start.AddYears(15), TimeSpan.Zero);
            var res = new CalendarTimeResolver(cal, new CalendarTimeOptions { MaxOccurrences = 40, MaxRecurrenceIterations = 50_000_000 });
            OccurrenceResult r = cal.Events.Single().Recurrence!.Expand(from, to, res);
            string[] got = r.Occurrences.Select(o => o.Start.Value.Value.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture)).ToArray();
            bool known = KnownOracleDifferences.Contains(dtstart + " " + rule);
            if (got.SequenceEqual(expected) == known)
            {
                int at = 0;
                while (at < got.Length && at < expected.Length && got[at] == expected[at]) at++;
                failures.Add(known ? $"{dtstart} {rule}: listed as a known difference but matches now" : $"{dtstart} {rule}: first difference at {at}: got {(at < got.Length ? got[at] : "(end)")}, expected {(at < expected.Length ? expected[at] : "(end)")}");
            }
        }
        Assert.Equal(1600, cases);
        Assert.True(failures.Count == 0, $"{failures.Count} of {cases} differ:\n" + string.Join("\n", failures.Take(40)));
    }
}

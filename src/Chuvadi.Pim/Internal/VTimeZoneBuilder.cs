using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Chuvadi.Pim.Calendars;

namespace Chuvadi.Pim.Internal;

/// <summary>
/// Writes a VTIMEZONE (RFC 5545 §3.6.5) for a TZID from the system's zone data (D-529 W5, Q-F4), pure BCL.
/// The zone's real transitions from the year before the first date written are listed as observances (DTSTART and
/// RDATEs in local time); its open-ended rule, when it has daylight saving, becomes a yearly RRULE (BYMONTH with
/// BYDAY or BYMONTHDAY). The result is read back by this library's own resolver and compared with
/// <see cref="TimeZoneInfo"/> on many dates either side of every transition; any difference refuses the zone.
/// Nothing is approximated.
/// </summary>
internal static class VTimeZoneBuilder
{
    private const int ScanLimitYear = 2100;

    /// <summary>The VTIMEZONE's content lines (unfolded), or null with the reason.</summary>
    internal static List<string>? TryBuild(string tzid, int fromYear, out string? problem)
    {
        problem = null;
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(tzid); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            problem = $"the system has no time zone \"{tzid}\" ({e.GetType().Name})";
            return null;
        }
        int startYear = Math.Max(1971, fromYear - 1);

        // The open-ended daylight-saving rule, if any: written as a yearly RRULE from the first year it alone covers.
        TimeZoneInfo.AdjustmentRule? open = null;
        foreach (TimeZoneInfo.AdjustmentRule r in zone.GetAdjustmentRules())
            if (r.DateEnd.Date == DateTime.MaxValue.Date && r.DaylightDelta != TimeSpan.Zero) open = r;
        int ruleYear = open is null ? ScanLimitYear : Math.Max(startYear, open.DateStart.Year + 1);
        if (open is not null && RuleDisagrees(zone, open, out string? why))
        {
            problem = why;
            return null;
        }

        var lines = new List<string> { "BEGIN:VTIMEZONE", "TZID:" + tzid };
        // The offset in force when the scan starts. The first observance and the scan share one UTC instant, a day before
        // the start year, so a change between local and UTC midnight is not missed (Asia/Khandyga, 1 Jan 2004).
        DateTime t = new DateTime(startYear, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(-1);
        TimeSpan first = zone.GetUtcOffset(t);
        DateTime startLocal = DateTime.SpecifyKind(t + first, DateTimeKind.Unspecified);
        Observance(lines, zone.IsDaylightSavingTime(t), startLocal, first, first, null, null);

        // Real transitions [startYear, ruleYear), grouped by (from, to, daylight).
        var groups = new Dictionary<(TimeSpan From, TimeSpan To, bool Dst), List<DateTime>>();
        var order = new List<(TimeSpan, TimeSpan, bool)>();
        DateTime end = new DateTime(ruleYear, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        TimeSpan current = first;
        while (t < end)
        {
            DateTime next = t.AddHours(12);
            TimeSpan o = zone.GetUtcOffset(next);
            if (o != current)
            {
                DateTime lo = t, hi = next; // the change is in (lo, hi]: to the second
                while ((hi - lo).Ticks > TimeSpan.TicksPerSecond)
                {
                    DateTime mid = lo.AddTicks((hi - lo).Ticks / 2 / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond);
                    if (mid == lo) break;
                    if (zone.GetUtcOffset(mid) == current) lo = mid; else hi = mid;
                }
                DateTime localBefore = DateTime.SpecifyKind(hi + current, DateTimeKind.Unspecified);
                var key = (current, o, zone.IsDaylightSavingTime(hi));
                if (!groups.TryGetValue(key, out List<DateTime>? list)) { groups[key] = list = new List<DateTime>(); order.Add(key); }
                list.Add(localBefore);
                current = o;
            }
            t = next;
        }
        foreach (var key in order)
        {
            List<DateTime> at = groups[key];
            Observance(lines, key.Item3, at[0], key.Item1, key.Item2, null, at.Count > 1 ? at.GetRange(1, at.Count - 1) : null);
        }

        // The open-ended rule: two yearly observances from ruleYear.
        if (open is not null && ruleYear < ScanLimitYear)
        {
            TimeSpan std = zone.BaseUtcOffset + open.BaseUtcOffsetDelta, dst = std + open.DaylightDelta;
            if (!Yearly(lines, open.DaylightTransitionStart, ruleYear, std, dst, true, out problem)
                || !Yearly(lines, open.DaylightTransitionEnd, ruleYear, dst, std, false, out problem))
                return null;
        }
        lines.Add("END:VTIMEZONE");

        if (!Verify(tzid, zone, lines, startYear, out problem)) return null;
        return lines;
    }

    /// <summary>
    /// D-566 P-6: the system's open-ended rule, applied to the last year whose transitions the system lists one by one,
    /// must give those same transitions. Zone files can state a rule time of 24:00 or later, or below 00:00 (Cairo,
    /// Jerusalem, Nuuk, Santiago); .NET on Linux reads such a rule a day out, which shows here as a disagreement. Then
    /// the rule cannot be trusted for the years it alone covers, and the zone is refused rather than written a day out
    /// once a year. Where the system has no explicit year to compare with (it gives rules only), nothing is compared.
    /// </summary>
    private static bool RuleDisagrees(TimeZoneInfo zone, TimeZoneInfo.AdjustmentRule open, out string? why)
    {
        why = null;
        int y = open.DateStart.Year - 1;
        if (y < 1971) return false;
        bool listed = false;
        foreach (TimeZoneInfo.AdjustmentRule r in zone.GetAdjustmentRules())
            if (!ReferenceEquals(r, open) && r.DateStart.Year <= y && r.DateEnd.Year >= y && r.DaylightTransitionStart.IsFixedDateRule) listed = true;
        if (!listed) return false;

        // The year's real transitions (wall clock before each), from the system's listed data.
        var actual = new List<(DateTime LocalBefore, TimeSpan To)>();
        DateTime t = new DateTime(y, 1, 1, 0, 0, 0, DateTimeKind.Utc), end = t.AddYears(1);
        TimeSpan cur = zone.GetUtcOffset(t);
        for (; t < end; t = t.AddHours(1))
        {
            TimeSpan o = zone.GetUtcOffset(t.AddHours(1));
            if (o == cur) continue;
            DateTime lo = t, hi = t.AddHours(1);
            while ((hi - lo).Ticks > TimeSpan.TicksPerSecond)
            {
                DateTime mid = lo.AddTicks((hi - lo).Ticks / 2 / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond);
                if (mid == lo) break;
                if (zone.GetUtcOffset(mid) == cur) lo = mid; else hi = mid;
            }
            actual.Add((DateTime.SpecifyKind(hi + cur, DateTimeKind.Unspecified), o));
            cur = o;
        }
        TimeSpan std = zone.BaseUtcOffset + open.BaseUtcOffsetDelta, dst = std + open.DaylightDelta;
        if (actual.Count != 2) return false; // not a plain two-change year: nothing to compare with
        foreach ((DateTime at, TimeSpan to) in actual)
        {
            bool toDst = to == dst;
            if (!toDst && to != std) return false;
            TimeZoneInfo.TransitionTime tt = toDst ? open.DaylightTransitionStart : open.DaylightTransitionEnd;
            DateTime day = tt.IsFixedDateRule
                ? new DateTime(y, tt.Month, Math.Min(tt.Day, DateTime.DaysInMonth(y, tt.Month)))
                : NthWeekday(y, tt.Month, tt.DayOfWeek, tt.Week == 5 ? -1 : tt.Week);
            DateTime ruled = day + tt.TimeOfDay.TimeOfDay;
            if (ruled != at)
            {
                why = $"the system's rule for the years after {open.DateStart.Year} puts the change to {Offset(to)} on {ruled.ToString("yyyy-MM-dd HH:mm (dddd)", CultureInfo.InvariantCulture)} in {y}, "
                    + $"but the system's own listed change that year is on {at.ToString("yyyy-MM-dd HH:mm (dddd)", CultureInfo.InvariantCulture)}; the rule cannot be trusted "
                    + "(a zone rule at 24:00 or later, or before 00:00, is read a day out on some systems), so a VTIMEZONE built from it would be a day out once a year";
                return true;
            }
        }
        return false;
    }

    private static bool Yearly(List<string> lines, TimeZoneInfo.TransitionTime tt, int year, TimeSpan from, TimeSpan to, bool dst, out string? problem)
    {
        problem = null;
        DateTime day;
        string rule;
        if (tt.IsFixedDateRule)
        {
            day = new DateTime(year, tt.Month, Math.Min(tt.Day, DateTime.DaysInMonth(year, tt.Month)));
            rule = $"FREQ=YEARLY;BYMONTH={tt.Month};BYMONTHDAY={tt.Day}";
        }
        else
        {
            int ord = tt.Week == 5 ? -1 : tt.Week;
            day = NthWeekday(year, tt.Month, tt.DayOfWeek, ord);
            rule = $"FREQ=YEARLY;BYMONTH={tt.Month};BYDAY={ord}{Day(tt.DayOfWeek)}";
        }
        DateTime start = day + tt.TimeOfDay.TimeOfDay;
        Observance(lines, dst, start, from, to, rule, null);
        return true;
    }

    private static void Observance(List<string> lines, bool dst, DateTime start, TimeSpan from, TimeSpan to, string? rrule, List<DateTime>? rdates)
    {
        string kind = dst ? "DAYLIGHT" : "STANDARD";
        lines.Add("BEGIN:" + kind);
        lines.Add("DTSTART:" + start.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture));
        lines.Add("TZOFFSETFROM:" + Offset(from));
        lines.Add("TZOFFSETTO:" + Offset(to));
        if (rrule is not null) lines.Add("RRULE:" + rrule);
        if (rdates is not null)
        {
            var sb = new StringBuilder("RDATE:");
            for (int i = 0; i < rdates.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(rdates[i].ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture));
            }
            lines.Add(sb.ToString());
        }
        lines.Add("END:" + kind);
    }

    internal static string Offset(TimeSpan o)
    {
        TimeSpan a = o.Duration();
        string s = (o < TimeSpan.Zero ? "-" : "+") + a.Hours.ToString("00", CultureInfo.InvariantCulture) + a.Minutes.ToString("00", CultureInfo.InvariantCulture);
        return a.Seconds != 0 ? s + a.Seconds.ToString("00", CultureInfo.InvariantCulture) : s;
    }

    private static DateTime NthWeekday(int year, int month, DayOfWeek day, int ord)
    {
        if (ord > 0)
        {
            var d = new DateTime(year, month, 1);
            while (d.DayOfWeek != day) d = d.AddDays(1);
            return d.AddDays(7 * (ord - 1));
        }
        var last = new DateTime(year, month, DateTime.DaysInMonth(year, month));
        while (last.DayOfWeek != day) last = last.AddDays(-1);
        return last;
    }

    /// <summary>The one UTC instant whose local time in <paramref name="zone"/> is <paramref name="local"/>, or null in a gap or an overlap.</summary>
    private static DateTime? OnlyInstant(TimeZoneInfo zone, DateTime local)
    {
        var offsets = new HashSet<TimeSpan>();
        DateTime u = DateTime.SpecifyKind(local, DateTimeKind.Utc);
        foreach (int h in new[] { -36, -14, 0, 14, 36 })
            offsets.Add(zone.GetUtcOffset(u.AddHours(h)));
        DateTime? found = null;
        foreach (TimeSpan o in offsets)
        {
            DateTime candidate = u - o;
            if (zone.GetUtcOffset(candidate) != o) continue;
            if (found is not null && found != candidate) return null; // an overlap
            found = candidate;
        }
        return found;
    }

    private static string Day(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "MO", DayOfWeek.Tuesday => "TU", DayOfWeek.Wednesday => "WE", DayOfWeek.Thursday => "TH",
        DayOfWeek.Friday => "FR", DayOfWeek.Saturday => "SA", _ => "SU",
    };

    /// <summary>
    /// Reads the VTIMEZONE back with this library and compares local → UTC with <see cref="TimeZoneInfo"/>: twice a
    /// month and an hour, a day either side of each transition, over the 30 years from <paramref name="startYear"/>.
    /// Local times in a gap or an overlap are skipped (each library has its documented rule there).
    /// </summary>
    private static bool Verify(string tzid, TimeZoneInfo zone, List<string> lines, int startYear, out string? problem)
    {
        problem = null;
        var sb = new StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//check//EN\r\n");
        foreach (string l in lines) LineFolder.AppendLine(sb, true, l);
        sb.Append("END:VCALENDAR\r\n");
        CalendarReadResult read = CalendarReader.Read(sb.ToString());
        if (read.Warnings.Count > 0) { problem = $"the written VTIMEZONE does not read back cleanly ({read.Warnings[0].Message})"; return false; }
        CalendarObject cal = read.Calendars[0];
        var resolver = new CalendarTimeResolver(cal, new CalendarTimeOptions { UseSystemTimeZones = false });
        var samples = new List<DateTime>();
        for (int y = startYear; y < startYear + 30 && y < 9999; y++)
            for (int m = 1; m <= 12; m++) { samples.Add(new DateTime(y, m, 1, 0, 30, 0)); samples.Add(new DateTime(y, m, 15, 12, 0, 0)); }
        DateTime u = new DateTime(startYear, 1, 1, 0, 0, 0, DateTimeKind.Utc), stop = u.AddYears(30);
        TimeSpan cur = zone.GetUtcOffset(u);
        for (; u < stop; u = u.AddHours(6))
        {
            TimeSpan o = zone.GetUtcOffset(u);
            if (o == cur) continue;
            cur = o;
            DateTime l = DateTime.SpecifyKind(u + o, DateTimeKind.Unspecified);
            foreach (int h in new[] { -30, -12, -3, 3, 12, 30 }) samples.Add(l.AddHours(h));
        }
        foreach (DateTime local in samples)
        {
            // The UTC instant(s) the system gives this wall-clock time, from UTC offsets alone. A time in a gap (none) or
            // an overlap (two) is skipped: each side has its documented rule there. .NET's own gap test misses a gap
            // made by a change of base offset (America/Vancouver, 2026), so it is not used (P-7).
            if (OnlyInstant(zone, local) is not DateTime expected) continue;
            var v = CalendarDateTime.Zoned(local, tzid);
            ResolvedTime r = resolver.Resolve(v);
            if (r.Instant is not DateTimeOffset got || got.UtcDateTime != expected)
            {
                problem = $"the written VTIMEZONE gives {(r.Instant is DateTimeOffset g ? g.UtcDateTime.ToString("u", CultureInfo.InvariantCulture) : "no time")} for {local:yyyy-MM-dd HH:mm}, the system {expected.ToString("u", CultureInfo.InvariantCulture)}";
                return false;
            }
        }
        return true;
    }
}

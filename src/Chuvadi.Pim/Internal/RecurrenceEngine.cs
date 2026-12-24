using System;
using System.Collections.Generic;
using System.Threading;
using Chuvadi.Pim.Calendars;

namespace Chuvadi.Pim.Internal;

/// <summary>A shared work budget for one expansion: every period and every candidate costs one step.</summary>
internal sealed class Budget
{
    private long _left;

    public Budget(long? steps) { _left = steps ?? long.MaxValue; }

    public bool Exhausted { get; private set; }

    public bool Take(long n)
    {
        if (Exhausted) return false;
        if (n > _left) { Exhausted = true; _left = 0; return false; }
        _left -= n;
        return true;
    }
}

/// <summary>
/// Generates the instances of one recurrence rule as wall-clock values (RFC 5545 §3.3.10), in order, starting with the
/// first instance at or after DTSTART. COUNT, UNTIL, RDATE, EXDATE and DTSTART-as-first-instance are the caller's.
/// <para>Per period (the year, month, week, day, hour, minute or second the frequency steps through, every INTERVAL):
/// the candidate days come from the BYxxx parts that expand or limit at that frequency (the RFC's table), the
/// candidate times from BYHOUR, BYMINUTE, BYSECOND (or DTSTART's), BYSETPOS picks from the sorted set, and dates that
/// do not exist (30 February) are skipped. No recursion; the work is bounded by <see cref="Budget"/>.</para>
/// <para>Hourly, minutely and secondly rules step through wall-clock time (a clock change does not shift them).</para>
/// </summary>
internal static class RecurrenceEngine
{
    internal static IEnumerable<DateTime> Instances(RecurrenceRule rule, DateTime start, bool isDate, DateTime? notBefore,
        Budget budget, CancellationToken ct)
    {
        int interval = rule.Interval;
        long k = notBefore is DateTime nb && rule.Count is null ? FirstPeriod(rule, start, nb) : 0;
        DateTime? lastYielded = null;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (!budget.Take(1)) yield break;
            if (!PeriodStart(rule, start, k * interval, out DateTime period)) yield break;
            List<DateTime>? set = SafeCandidates(rule, start, isDate, period, budget, out bool outOfRange);
            if (set is null || outOfRange) yield break; // budget exhausted, or the period reaches past year 9999
            if (rule.BySetPos.Count > 0) set = SetPos(set, rule.BySetPos);
            foreach (DateTime d in set)
            {
                if (d < start) continue;
                // SKIP=FORWARD can move a date into the next period, where the same date may come again: once only.
                if (lastYielded is DateTime ly && d <= ly) continue;
                if (rule.SkipMode != RecurrenceSkip.Omit) lastYielded = d;
                yield return d;
            }
            // A rule whose periods keep coming out empty (BYMONTH=2;BYMONTHDAY=30) is stopped by the budget, or at year 9999.
            k++;
        }
    }

    /// <summary>The first period index (in steps of 1, a multiple of INTERVAL) that can reach <paramref name="notBefore"/>.</summary>
    private static long FirstPeriod(RecurrenceRule r, DateTime start, DateTime notBefore)
    {
        if (notBefore <= start) return 0;
        long units = r.Frequency switch
        {
            RecurrenceFrequency.Yearly => notBefore.Year - start.Year,
            RecurrenceFrequency.Monthly => (notBefore.Year - start.Year) * 12L + notBefore.Month - start.Month,
            RecurrenceFrequency.Weekly => (notBefore.Date - WeekStartOf(start.Date, r.WeekStart)).Days / 7,
            RecurrenceFrequency.Daily => (notBefore.Date - start.Date).Days,
            RecurrenceFrequency.Hourly => (long)(notBefore - Floor(start, TimeSpan.TicksPerHour)).TotalHours,
            RecurrenceFrequency.Minutely => (long)(notBefore - Floor(start, TimeSpan.TicksPerMinute)).TotalMinutes,
            _ => (long)(notBefore - Floor(start, TimeSpan.TicksPerSecond)).TotalSeconds,
        };
        units -= 1; // one period of slack
        return units <= 0 ? 0 : units / r.Interval;
    }

    private static DateTime Floor(DateTime d, long ticks) => new(d.Ticks - d.Ticks % ticks);

    private static bool PeriodStart(RecurrenceRule r, DateTime start, long steps, out DateTime period)
    {
        period = default;
        try
        {
            switch (r.Frequency)
            {
                case RecurrenceFrequency.Yearly:
                    if (start.Year + steps > 9999) return false;
                    period = new DateTime(start.Year + (int)steps, 1, 1);
                    return true;
                case RecurrenceFrequency.Monthly:
                {
                    long m = start.Month - 1 + steps;
                    long y = start.Year + m / 12;
                    if (y > 9999) return false;
                    period = new DateTime((int)y, (int)(m % 12) + 1, 1);
                    return true;
                }
                case RecurrenceFrequency.Weekly:
                    if (steps > 3_700_000L / 7) return false;
                    period = WeekStartOf(start.Date, r.WeekStart).AddDays(steps * 7);
                    return true;
                case RecurrenceFrequency.Daily:
                    if (steps > 3_700_000L) return false;
                    period = start.Date.AddDays(steps);
                    return true;
                case RecurrenceFrequency.Hourly:
                    period = Floor(start, TimeSpan.TicksPerHour).AddTicks(checked(steps * TimeSpan.TicksPerHour));
                    return true;
                case RecurrenceFrequency.Minutely:
                    period = Floor(start, TimeSpan.TicksPerMinute).AddTicks(checked(steps * TimeSpan.TicksPerMinute));
                    return true;
                default:
                    period = Floor(start, TimeSpan.TicksPerSecond).AddTicks(checked(steps * TimeSpan.TicksPerSecond));
                    return true;
            }
        }
        catch (ArgumentOutOfRangeException) { return false; }
        catch (OverflowException) { return false; }
    }

    internal static DateTime WeekStartOf(DateTime day, DayOfWeek wkst)
    {
        int back = ((int)day.DayOfWeek - (int)wkst + 7) % 7;
        return day.Ticks < TimeSpan.TicksPerDay * 7 ? day.Date : day.AddDays(-back); // clamped at 1 Jan 0001
    }

    /// <summary>Candidates, stopping cleanly when a period reaches the edge of the representable dates (year 1 or 9999).</summary>
    private static List<DateTime>? SafeCandidates(RecurrenceRule r, DateTime start, bool isDate, DateTime period, Budget budget, out bool outOfRange)
    {
        outOfRange = false;
        try { return Candidates(r, start, isDate, period, budget); }
        catch (ArgumentOutOfRangeException) { outOfRange = true; return null; }
    }

    /// <summary>The sorted candidates of one period, or null when the budget runs out.</summary>
    private static List<DateTime>? Candidates(RecurrenceRule r, DateTime start, bool isDate, DateTime period, Budget budget)
    {
        List<DateTime> days = Days(r, start, period);
        if (days.Count == 0) return days;

        // times
        int[] hours, minutes, seconds;
        if (isDate)
        {
            hours = new[] { 0 }; minutes = new[] { 0 }; seconds = new[] { 0 };
        }
        else
        {
            hours = Part(r.Frequency <= RecurrenceFrequency.Hourly, period.Hour, r.ByHour, start.Hour);
            minutes = Part(r.Frequency <= RecurrenceFrequency.Minutely, period.Minute, r.ByMinute, start.Minute);
            seconds = Part(r.Frequency == RecurrenceFrequency.Secondly, period.Second, r.BySecond, start.Second);
        }
        long total = (long)days.Count * hours.Length * minutes.Length * seconds.Length;
        if (!budget.Take(total)) return null;
        var result = new List<DateTime>((int)Math.Min(total, 4096));
        foreach (DateTime d in days)
            foreach (int h in hours)
                foreach (int m in minutes)
                    foreach (int s in seconds)
                    {
                        if (s == 60) continue; // a leap second cannot be represented: skipped
                        result.Add(d.Date.AddHours(h).AddMinutes(m).AddSeconds(s));
                    }
        return result;
    }

    /// <summary>The values of one time part: the period's own (limited by BYxxx) when the frequency is that fine, else BYxxx or DTSTART's.</summary>
    private static int[] Part(bool periodOwns, int periodValue, IReadOnlyList<int> by, int startValue)
    {
        if (periodOwns)
        {
            if (by.Count == 0) return new[] { periodValue };
            foreach (int v in by) if (v == periodValue) return new[] { periodValue };
            return Array.Empty<int>();
        }
        if (by.Count == 0) return new[] { startValue };
        var s = new SortedSet<int>(by);
        var a = new int[s.Count];
        s.CopyTo(a);
        return a;
    }

    private static List<DateTime> Days(RecurrenceRule r, DateTime start, DateTime period)
    {
        var days = new List<DateTime>();
        switch (r.Frequency)
        {
            case RecurrenceFrequency.Yearly:
            {
                int y = period.Year;
                bool dayRules = r.ByWeekNo.Count > 0 || r.ByYearDay.Count > 0 || r.ByMonthDay.Count > 0 || r.ByDay.Count > 0;
                if (!dayRules)
                {
                    if (r.ByMonth.Count == 0) Add(days, y, start.Month, start.Day, r.SkipMode);
                    else foreach (int m in Sorted(r.ByMonth)) Add(days, y, m, start.Day, r.SkipMode);
                    return Tidy(days, r);
                }
                DateTime first, last;
                if (r.ByWeekNo.Count > 0)
                {
                    first = WeekOneStart(y, r.WeekStart);
                    last = WeekOneStart(y + 1, r.WeekStart).AddDays(-1);
                }
                else
                {
                    first = new DateTime(y, 1, 1);
                    last = new DateTime(y, 12, 31);
                }
                int weeksInYear = (int)((WeekOneStart(y + 1, r.WeekStart) - WeekOneStart(y, r.WeekStart)).Days / 7);
                int span = (last - first).Days;
                for (int di = 0; di <= span; di++)
                {
                    DateTime d = first.AddDays(di); // counted, so the loop never steps past 31 Dec 9999
                    if (r.ByMonth.Count > 0 && !Has(r.ByMonth, d.Month)) continue;
                    if (r.ByWeekNo.Count > 0)
                    {
                        int wn = (d - first).Days / 7 + 1;
                        if (!HasSigned(r.ByWeekNo, wn, weeksInYear)) continue;
                    }
                    if (r.ByYearDay.Count > 0 && !HasSigned(r.ByYearDay, d.DayOfYear, DateTime.IsLeapYear(d.Year) ? 366 : 365)) continue;
                    if (r.ByMonthDay.Count > 0 && !HasSigned(r.ByMonthDay, d.Day, DateTime.DaysInMonth(d.Year, d.Month))) continue;
                    if (r.ByDay.Count > 0)
                    {
                        bool limitOnly = r.ByYearDay.Count > 0 || r.ByMonthDay.Count > 0 || r.ByWeekNo.Count > 0;
                        if (limitOnly ? !HasWeekday(r.ByDay, d.DayOfWeek)
                            : r.ByMonth.Count > 0 ? !MatchesInMonth(r.ByDay, d) : !MatchesInYear(r.ByDay, d))
                            continue;
                    }
                    days.Add(d);
                }
                if (r.SkipMode != RecurrenceSkip.Omit && r.ByMonthDay.Count > 0 && r.ByWeekNo.Count == 0 && r.ByYearDay.Count == 0)
                {
                    // BYMONTHDAY values that do not exist in a month: moved by SKIP, then limited by BYDAY (RFC 7529 §4.1 order).
                    IEnumerable<int> months = r.ByMonth.Count > 0 ? Sorted(r.ByMonth) : AllMonths;
                    foreach (int m in months)
                        foreach (int v in r.ByMonthDay)
                            if (Moved(y, m, v, r.SkipMode) is DateTime md && (r.ByDay.Count == 0 || HasWeekday(r.ByDay, md.DayOfWeek)))
                                days.Add(md);
                    return Tidy(days, r);
                }
                return days;
            }
            case RecurrenceFrequency.Monthly:
            {
                if (r.ByMonth.Count > 0 && !Has(r.ByMonth, period.Month)) return days;
                if (r.ByMonthDay.Count == 0 && r.ByDay.Count == 0)
                {
                    Add(days, period.Year, period.Month, start.Day, r.SkipMode);
                    return Tidy(days, r);
                }
                int dim = DateTime.DaysInMonth(period.Year, period.Month);
                if (r.SkipMode != RecurrenceSkip.Omit && r.ByMonthDay.Count > 0)
                {
                    // BYMONTHDAY first, a day that does not exist moved by SKIP, then BYDAY limits (RFC 7529 §4.1 order).
                    foreach (int v in r.ByMonthDay)
                    {
                        int day = v > 0 ? v : dim + 1 + v;
                        DateTime? d = day >= 1 && day <= dim ? new DateTime(period.Year, period.Month, day) : Moved(period.Year, period.Month, v, r.SkipMode);
                        if (d is DateTime dd && (r.ByDay.Count == 0 || HasWeekday(r.ByDay, dd.DayOfWeek))) days.Add(dd);
                    }
                    return Tidy(days, r);
                }
                for (int i = 1; i <= dim; i++)
                {
                    var d = new DateTime(period.Year, period.Month, i);
                    if (r.ByMonthDay.Count > 0 && !HasSigned(r.ByMonthDay, i, dim)) continue;
                    if (r.ByDay.Count > 0 && (r.ByMonthDay.Count > 0 ? !HasWeekday(r.ByDay, d.DayOfWeek) : !MatchesInMonth(r.ByDay, d))) continue;
                    days.Add(d);
                }
                return days;
            }
            case RecurrenceFrequency.Weekly:
            {
                for (int i = 0; i < 7; i++)
                {
                    DateTime d;
                    try { d = period.AddDays(i); } catch (ArgumentOutOfRangeException) { break; }
                    if (r.ByMonth.Count > 0 && !Has(r.ByMonth, d.Month)) continue;
                    if (r.ByDay.Count > 0 ? !HasWeekday(r.ByDay, d.DayOfWeek) : d.DayOfWeek != start.DayOfWeek) continue;
                    days.Add(d);
                }
                return days;
            }
            default:
            {
                DateTime d = period.Date;
                if (r.ByMonth.Count > 0 && !Has(r.ByMonth, d.Month)) return days;
                if (r.ByYearDay.Count > 0 && !HasSigned(r.ByYearDay, d.DayOfYear, DateTime.IsLeapYear(d.Year) ? 366 : 365)) return days;
                if (r.ByMonthDay.Count > 0 && !HasSigned(r.ByMonthDay, d.Day, DateTime.DaysInMonth(d.Year, d.Month))) return days;
                if (r.ByDay.Count > 0 && !HasWeekday(r.ByDay, d.DayOfWeek)) return days;
                days.Add(d);
                return days;
            }
        }
    }

    /// <summary>The first day of week 1: the week (starting on WKST) that holds at least four days of the year (RFC 5545 BYWEEKNO).</summary>
    private static DateTime WeekOneStart(int year, DayOfWeek wkst)
    {
        if (year > 9999) return DateTime.MaxValue.Date;
        var jan1 = new DateTime(year, 1, 1);
        DateTime ws = WeekStartOf(jan1, wkst);
        return (jan1 - ws).Days >= 4 ? ws.AddDays(7) : ws;
    }

    private static readonly int[] AllMonths = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };

    /// <summary>Day <paramref name="d"/> of a month; when it does not exist, moved by SKIP or left out (OMIT).</summary>
    private static void Add(List<DateTime> days, int y, int m, int d, RecurrenceSkip skip)
    {
        if (d <= DateTime.DaysInMonth(y, m)) days.Add(new DateTime(y, m, d));
        else if (Moved(y, m, d, skip) is DateTime md) days.Add(md);
    }

    /// <summary>
    /// Where SKIP puts BYMONTHDAY value <paramref name="v"/> of a month in which it does not exist (RFC 7529 §4.1), or
    /// null when it exists, SKIP is OMIT, or the date is outside the representable range. BACKWARD: the previous valid
    /// day (the month's last day; for a negative value, the last day of the month before). FORWARD: the next valid day
    /// (the 1st of the next month; for a negative value, the 1st of this month).
    /// </summary>
    private static DateTime? Moved(int y, int m, int v, RecurrenceSkip skip)
    {
        if (skip == RecurrenceSkip.Omit) return null;
        int dim = DateTime.DaysInMonth(y, m);
        int day = v > 0 ? v : dim + 1 + v;
        if (day >= 1 && day <= dim) return null;
        try
        {
            var first = new DateTime(y, m, 1);
            if (v > 0) return skip == RecurrenceSkip.Backward ? new DateTime(y, m, dim) : first.AddMonths(1);
            return skip == RecurrenceSkip.Backward ? first.AddDays(-1) : first;
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    /// <summary>With SKIP moving dates, two candidates can be the same day: sorted, each day once (RFC 5545 §3.8.5.3 set).</summary>
    private static List<DateTime> Tidy(List<DateTime> days, RecurrenceRule r)
    {
        if (r.SkipMode == RecurrenceSkip.Omit || days.Count < 2) return days;
        return new List<DateTime>(new SortedSet<DateTime>(days));
    }

    private static IEnumerable<int> Sorted(IReadOnlyList<int> v) => new SortedSet<int>(v);

    private static bool Has(IReadOnlyList<int> list, int v)
    {
        foreach (int x in list) if (x == v) return true;
        return false;
    }

    private static bool HasSigned(IReadOnlyList<int> list, int value, int count)
    {
        foreach (int x in list)
            if (x > 0 ? x == value : count + 1 + x == value) return true;
        return false;
    }

    private static bool HasWeekday(IReadOnlyList<RecurrenceWeekday> list, DayOfWeek day)
    {
        foreach (RecurrenceWeekday w in list) if (w.Day == day) return true;
        return false;
    }

    private static bool MatchesInMonth(IReadOnlyList<RecurrenceWeekday> list, DateTime d)
    {
        int dim = DateTime.DaysInMonth(d.Year, d.Month);
        int fromStart = (d.Day - 1) / 7 + 1;
        int fromEnd = -((dim - d.Day) / 7 + 1);
        foreach (RecurrenceWeekday w in list)
            if (w.Day == d.DayOfWeek && (w.Ordinal is null || w.Ordinal == fromStart || w.Ordinal == fromEnd)) return true;
        return false;
    }

    private static bool MatchesInYear(IReadOnlyList<RecurrenceWeekday> list, DateTime d)
    {
        int diy = DateTime.IsLeapYear(d.Year) ? 366 : 365;
        int fromStart = (d.DayOfYear - 1) / 7 + 1;
        int fromEnd = -((diy - d.DayOfYear) / 7 + 1);
        foreach (RecurrenceWeekday w in list)
            if (w.Day == d.DayOfWeek && (w.Ordinal is null || w.Ordinal == fromStart || w.Ordinal == fromEnd)) return true;
        return false;
    }

    private static List<DateTime> SetPos(List<DateTime> set, IReadOnlyList<int> positions)
    {
        var picked = new SortedSet<DateTime>();
        foreach (int p in positions)
        {
            int i = p > 0 ? p - 1 : set.Count + p;
            if (i >= 0 && i < set.Count) picked.Add(set[i]);
        }
        return new List<DateTime>(picked);
    }
}

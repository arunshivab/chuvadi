using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Chuvadi.Pim.Calendars;

/// <summary>The FREQ of a recurrence rule (RFC 5545 §3.3.10).</summary>
public enum RecurrenceFrequencyValue { Secondly, Minutely, Hourly, Daily, Weekly, Monthly, Yearly }

/// <summary>What happens to a date that does not exist in a month (RFC 7529 SKIP, Gregorian only).</summary>
public enum RecurrenceSkipValue { Omit, Backward, Forward }

/// <summary>
/// Builds a recurrence rule part by part, every part RFC 5545 §3.3.10 defines, plus RSCALE=GREGORIAN and SKIP
/// (RFC 7529), for the writers (0.3.0, D-529 W6). <see cref="ToText"/> gives the canonical text (parts in RFC order);
/// <see cref="Build"/> gives the rule, read back by this library so that it is one it can expand. Nothing is guessed:
/// a value outside its RFC range is refused when it is set or built.
/// </summary>
public sealed class RecurrenceRuleBuilder
{
    public RecurrenceRuleBuilder(RecurrenceFrequencyValue frequency) { Frequency = frequency; }

    public RecurrenceFrequencyValue Frequency { get; set; }
    /// <summary>UNTIL: a date for all-day items, otherwise a UTC date-time (RFC 5545 requires UTC when DTSTART has a zone). Not with <see cref="Count"/>.</summary>
    public CalendarDateTime? Until { get; set; }
    /// <summary>COUNT. Not with <see cref="Until"/>.</summary>
    public int? Count { get; set; }
    /// <summary>INTERVAL (1 is the default and is not written).</summary>
    public int Interval { get; set; } = 1;
    public IList<int> BySecond { get; } = new List<int>();
    public IList<int> ByMinute { get; } = new List<int>();
    public IList<int> ByHour { get; } = new List<int>();
    /// <summary>BYDAY: a weekday with an optional ordinal (2MO, -1FR); 0 means none.</summary>
    public IList<(int Ordinal, DayOfWeek Day)> ByDay { get; } = new List<(int, DayOfWeek)>();
    public IList<int> ByMonthDay { get; } = new List<int>();
    public IList<int> ByYearDay { get; } = new List<int>();
    public IList<int> ByWeekNo { get; } = new List<int>();
    public IList<int> ByMonth { get; } = new List<int>();
    public IList<int> BySetPos { get; } = new List<int>();
    /// <summary>WKST, or null for the default (Monday, not written).</summary>
    public DayOfWeek? WeekStart { get; set; }
    /// <summary>
    /// SKIP (RFC 7529). Anything other than null writes RSCALE=GREGORIAN with it, which RFC 7529 requires; null writes
    /// neither (a date that does not exist is left out, as plain RFC 5545 says).
    /// </summary>
    public RecurrenceSkipValue? Skip { get; set; }

    /// <summary>The rule text, parts in RFC 5545 order. Refuses a value outside its range (ArgumentOutOfRangeException).</summary>
    public string ToText()
    {
        if (Interval < 1) throw new ArgumentOutOfRangeException(nameof(Interval), "INTERVAL is 1 or more.");
        if (Count is int c && c < 1) throw new ArgumentOutOfRangeException(nameof(Count), "COUNT is 1 or more.");
        if (Count is not null && Until is not null) throw new ArgumentException("A rule has COUNT or UNTIL, not both (RFC 5545).");
        if (Until is CalendarDateTime u && u.Kind is CalendarDateTimeKind.Zoned)
            throw new ArgumentException("UNTIL is a date, a UTC date-time or a floating date-time; a zoned value is not allowed (RFC 5545).", nameof(Until));
        Check(BySecond, 0, 60, "BYSECOND", allowNegative: false);
        Check(ByMinute, 0, 59, "BYMINUTE", allowNegative: false);
        Check(ByHour, 0, 23, "BYHOUR", allowNegative: false);
        Check(ByMonthDay, 1, 31, "BYMONTHDAY", allowNegative: true);
        Check(ByYearDay, 1, 366, "BYYEARDAY", allowNegative: true);
        Check(ByWeekNo, 1, 53, "BYWEEKNO", allowNegative: true);
        Check(ByMonth, 1, 12, "BYMONTH", allowNegative: false);
        Check(BySetPos, 1, 366, "BYSETPOS", allowNegative: true);
        foreach ((int ord, DayOfWeek _) in ByDay)
            if (ord != 0 && (Math.Abs(ord) > 53)) throw new ArgumentOutOfRangeException(nameof(ByDay), "A BYDAY ordinal is -53 to 53 (not 0).");

        var sb = new StringBuilder("FREQ=").Append(Frequency.ToString().ToUpperInvariant());
        if (Until is CalendarDateTime until) sb.Append(";UNTIL=").Append(until.Raw);
        if (Count is int count) sb.Append(";COUNT=").Append(count.ToString(CultureInfo.InvariantCulture));
        if (Interval != 1) sb.Append(";INTERVAL=").Append(Interval.ToString(CultureInfo.InvariantCulture));
        Append(sb, "BYSECOND", BySecond);
        Append(sb, "BYMINUTE", ByMinute);
        Append(sb, "BYHOUR", ByHour);
        if (ByDay.Count > 0)
        {
            sb.Append(";BYDAY=");
            for (int i = 0; i < ByDay.Count; i++)
            {
                if (i > 0) sb.Append(',');
                if (ByDay[i].Ordinal != 0) sb.Append(ByDay[i].Ordinal.ToString(CultureInfo.InvariantCulture));
                sb.Append(Day(ByDay[i].Day));
            }
        }
        Append(sb, "BYMONTHDAY", ByMonthDay);
        Append(sb, "BYYEARDAY", ByYearDay);
        Append(sb, "BYWEEKNO", ByWeekNo);
        Append(sb, "BYMONTH", ByMonth);
        Append(sb, "BYSETPOS", BySetPos);
        if (WeekStart is DayOfWeek w) sb.Append(";WKST=").Append(Day(w));
        if (Skip is RecurrenceSkipValue skip) sb.Append(";RSCALE=GREGORIAN;SKIP=").Append(skip.ToString().ToUpperInvariant());
        return sb.ToString();
    }

    /// <summary>The rule, through <see cref="RecurrenceRule.FromText"/>: read back by this library before it is handed out.</summary>
    public RecurrenceRule Build() => RecurrenceRule.FromText(ToText());

    public override string ToString() => ToText();

    private static void Check(IList<int> values, int min, int max, string name, bool allowNegative)
    {
        foreach (int v in values)
        {
            int a = allowNegative ? Math.Abs(v) : v;
            if (v == 0 && min > 0 || a < min || a > max || (!allowNegative && v < 0))
                throw new ArgumentOutOfRangeException(name, $"{name} value {v} is outside {(allowNegative ? "±" : "")}{min}–{max} (RFC 5545).");
        }
    }

    private static void Append(StringBuilder sb, string name, IList<int> values)
    {
        if (values.Count == 0) return;
        sb.Append(';').Append(name).Append('=');
        for (int i = 0; i < values.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(values[i].ToString(CultureInfo.InvariantCulture));
        }
    }

    private static string Day(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "MO", DayOfWeek.Tuesday => "TU", DayOfWeek.Wednesday => "WE", DayOfWeek.Thursday => "TH",
        DayOfWeek.Friday => "FR", DayOfWeek.Saturday => "SA", _ => "SU",
    };
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Chuvadi.Pim.Calendars;

/// <summary>FREQ of a recurrence rule.</summary>
public enum RecurrenceFrequency { Secondly, Minutely, Hourly, Daily, Weekly, Monthly, Yearly }

/// <summary>A BYDAY entry: a weekday with an optional ordinal ("2TU", "-1FR", "MO").</summary>
public readonly record struct RecurrenceWeekday(DayOfWeek Day, int? Ordinal);

/// <summary>
/// An RRULE (or EXRULE) value (RFC 5545 §3.3.10), parsed. <see cref="Raw"/> keeps the text as written. A rule that
/// breaks the RFC (no FREQ, a value out of range, both COUNT and UNTIL) has <see cref="IsValid"/> false and
/// <see cref="Problem"/> says why; it is not expanded. RSCALE (RFC 7529) is kept but not expanded (D-427 Q14).
/// </summary>
public sealed class RecurrenceRule
{
    private RecurrenceRule(string raw) { Raw = raw; }

    public string Raw { get; }
    public bool IsValid => Problem is null;
    public string? Problem { get; private set; }
    public RecurrenceFrequency Frequency { get; private set; }
    public int Interval { get; private set; } = 1;
    public int? Count { get; private set; }
    public CalendarDateTime? Until { get; private set; }
    public IReadOnlyList<int> BySecond { get; private set; } = Array.Empty<int>();
    public IReadOnlyList<int> ByMinute { get; private set; } = Array.Empty<int>();
    public IReadOnlyList<int> ByHour { get; private set; } = Array.Empty<int>();
    public IReadOnlyList<RecurrenceWeekday> ByDay { get; private set; } = Array.Empty<RecurrenceWeekday>();
    public IReadOnlyList<int> ByMonthDay { get; private set; } = Array.Empty<int>();
    public IReadOnlyList<int> ByYearDay { get; private set; } = Array.Empty<int>();
    public IReadOnlyList<int> ByWeekNo { get; private set; } = Array.Empty<int>();
    public IReadOnlyList<int> ByMonth { get; private set; } = Array.Empty<int>();
    public IReadOnlyList<int> BySetPos { get; private set; } = Array.Empty<int>();
    /// <summary>WKST, Monday when absent.</summary>
    public DayOfWeek WeekStart { get; private set; } = DayOfWeek.Monday;
    /// <summary>RSCALE (RFC 7529), or null. A non-Gregorian rule is not expanded (<see cref="IsSupported"/> false).</summary>
    public string? Scale { get; private set; }
    /// <summary>SKIP (RFC 7529), or null.</summary>
    public string? Skip { get; private set; }
    /// <summary>False when the rule uses RSCALE with a calendar other than GREGORIAN, or leap months ("5L").</summary>
    public bool IsSupported { get; private set; } = true;

    internal static RecurrenceRule Parse(string text, int? maxListValues)
    {
        var r = new RecurrenceRule(text);
        bool freq = false;
        foreach (string partRaw in text.Split(';'))
        {
            string part = partRaw.Trim();
            if (part.Length == 0) continue;
            int eq = part.IndexOf('=');
            if (eq <= 0) { r.Fail($"\"{part}\" is not NAME=VALUE"); continue; }
            string name = part[..eq].Trim().ToUpperInvariant();
            string value = part[(eq + 1)..].Trim();
            switch (name)
            {
                case "FREQ":
                    freq = true;
                    switch (value.ToUpperInvariant())
                    {
                        case "SECONDLY": r.Frequency = RecurrenceFrequency.Secondly; break;
                        case "MINUTELY": r.Frequency = RecurrenceFrequency.Minutely; break;
                        case "HOURLY": r.Frequency = RecurrenceFrequency.Hourly; break;
                        case "DAILY": r.Frequency = RecurrenceFrequency.Daily; break;
                        case "WEEKLY": r.Frequency = RecurrenceFrequency.Weekly; break;
                        case "MONTHLY": r.Frequency = RecurrenceFrequency.Monthly; break;
                        case "YEARLY": r.Frequency = RecurrenceFrequency.Yearly; break;
                        default: r.Fail($"FREQ={value} is not a frequency"); break;
                    }
                    break;
                case "INTERVAL":
                    if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int iv) && iv >= 1) r.Interval = iv;
                    else r.Fail($"INTERVAL={value} must be a positive integer");
                    break;
                case "COUNT":
                    if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int c) && c >= 1) r.Count = c;
                    else r.Fail($"COUNT={value} must be a positive integer");
                    break;
                case "UNTIL":
                    if (CalendarDateTime.TryParse(value, null, false, out CalendarDateTime u)) r.Until = u;
                    else r.Fail($"UNTIL={value} is not a date or date-time");
                    break;
                case "BYSECOND": r.BySecond = r.Ints(name, value, 0, 60, false, maxListValues); break;
                case "BYMINUTE": r.ByMinute = r.Ints(name, value, 0, 59, false, maxListValues); break;
                case "BYHOUR": r.ByHour = r.Ints(name, value, 0, 23, false, maxListValues); break;
                case "BYMONTHDAY": r.ByMonthDay = r.Ints(name, value, 1, 31, true, maxListValues); break;
                case "BYYEARDAY": r.ByYearDay = r.Ints(name, value, 1, 366, true, maxListValues); break;
                case "BYWEEKNO": r.ByWeekNo = r.Ints(name, value, 1, 53, true, maxListValues); break;
                case "BYSETPOS": r.BySetPos = r.Ints(name, value, 1, 366, true, maxListValues); break;
                case "BYMONTH":
                    if (value.Contains('L', StringComparison.OrdinalIgnoreCase)) { r.IsSupported = false; break; }
                    r.ByMonth = r.Ints(name, value, 1, 12, false, maxListValues);
                    break;
                case "BYDAY": r.ByDay = r.Days(value, maxListValues); break;
                case "WKST":
                    if (Weekday(value) is DayOfWeek w) r.WeekStart = w;
                    else r.Fail($"WKST={value} is not a weekday");
                    break;
                case "RSCALE":
                    r.Scale = value;
                    if (!value.Equals("GREGORIAN", StringComparison.OrdinalIgnoreCase)) r.IsSupported = false;
                    break;
                case "SKIP": r.Skip = value; break;
                default:
                    // An x-name or a later extension: kept in Raw, ignored for expansion.
                    break;
            }
        }
        if (!freq) r.Fail("FREQ is missing");
        if (r.Count is not null && r.Until is not null) r.Fail("COUNT and UNTIL cannot both be given");
        if (r.ByWeekNo.Count > 0 && r.Frequency != RecurrenceFrequency.Yearly) r.Fail("BYWEEKNO is only allowed with FREQ=YEARLY");
        if (r.ByYearDay.Count > 0 && r.Frequency is RecurrenceFrequency.Daily or RecurrenceFrequency.Weekly or RecurrenceFrequency.Monthly)
            r.Fail("BYYEARDAY is not allowed with FREQ=DAILY, WEEKLY or MONTHLY");
        if (r.ByMonthDay.Count > 0 && r.Frequency == RecurrenceFrequency.Weekly) r.Fail("BYMONTHDAY is not allowed with FREQ=WEEKLY");
        foreach (RecurrenceWeekday d in r.ByDay)
            if (d.Ordinal is not null && r.Frequency is not (RecurrenceFrequency.Monthly or RecurrenceFrequency.Yearly))
                r.Fail("A numbered BYDAY (\"2TU\") is only allowed with FREQ=MONTHLY or YEARLY");
            else if (d.Ordinal is not null && r.Frequency == RecurrenceFrequency.Yearly && r.ByWeekNo.Count > 0)
                r.Fail("A numbered BYDAY is not allowed with BYWEEKNO");
        return r;
    }

    private void Fail(string why) => Problem ??= why;

    private IReadOnlyList<int> Ints(string name, string value, int min, int max, bool signed, int? maxListValues)
    {
        string[] parts = value.Split(',');
        if (maxListValues is int m && parts.Length > m) throw new PimLimitExceededException("MaxRuleListValues", m, parts.Length);
        var r = new List<int>(parts.Length);
        foreach (string p in parts)
        {
            if (!int.TryParse(p.Trim(), signed ? NumberStyles.AllowLeadingSign : NumberStyles.None, CultureInfo.InvariantCulture, out int n)
                || Math.Abs(n) < min || Math.Abs(n) > max || (!signed && n < 0) || (min > 0 && n == 0))
            {
                Fail($"{name} value \"{p}\" is out of range");
                continue;
            }
            r.Add(n);
        }
        return r;
    }

    private IReadOnlyList<RecurrenceWeekday> Days(string value, int? maxListValues)
    {
        string[] parts = value.Split(',');
        if (maxListValues is int m && parts.Length > m) throw new PimLimitExceededException("MaxRuleListValues", m, parts.Length);
        var r = new List<RecurrenceWeekday>(parts.Length);
        foreach (string p0 in parts)
        {
            string p = p0.Trim();
            if (p.Length < 2) { Fail($"BYDAY value \"{p}\" is not a weekday"); continue; }
            DayOfWeek? day = Weekday(p[^2..]);
            string ord = p[..^2];
            int? n = null;
            if (ord.Length > 0)
            {
                if (!int.TryParse(ord, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int o) || o == 0 || Math.Abs(o) > 53)
                { Fail($"BYDAY value \"{p}\" has a bad number"); continue; }
                n = o;
            }
            if (day is null) { Fail($"BYDAY value \"{p}\" is not a weekday"); continue; }
            r.Add(new RecurrenceWeekday(day.Value, n));
        }
        return r;
    }

    internal static DayOfWeek? Weekday(string s) => s.Trim().ToUpperInvariant() switch
    {
        "SU" => DayOfWeek.Sunday, "MO" => DayOfWeek.Monday, "TU" => DayOfWeek.Tuesday, "WE" => DayOfWeek.Wednesday,
        "TH" => DayOfWeek.Thursday, "FR" => DayOfWeek.Friday, "SA" => DayOfWeek.Saturday, _ => null,
    };

    // ---- plain-English description (D-427 Q13): culture-independent -------------------------------------------

    private static readonly string[] MonthNames = { "", "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };
    private static readonly string[] MonthShort = { "", "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };

    /// <summary>
    /// The rule in plain English, e.g. "Every 2 weeks on Monday and Wednesday, until 31 Dec 2026", "Every month on the
    /// last Friday", "Every year on the first Sunday of April, 10 times". English only; the parsed parts are public so
    /// an app can write its own text in another language.
    /// </summary>
    public string ToDisplayText()
    {
        if (!IsSupported) return $"Repeats by a {(Scale ?? "non-Gregorian")} calendar rule ({Raw}); dates are not worked out.";
        if (!IsValid) return $"Repeats by a rule that cannot be read ({Problem}).";
        var sb = new StringBuilder("Every ");
        string unit = Frequency switch
        {
            RecurrenceFrequency.Secondly => "second", RecurrenceFrequency.Minutely => "minute", RecurrenceFrequency.Hourly => "hour",
            RecurrenceFrequency.Daily => "day", RecurrenceFrequency.Weekly => "week", RecurrenceFrequency.Monthly => "month", _ => "year",
        };
        sb.Append(Interval == 1 ? unit : $"{Interval} {unit}s");

        bool monthsDone = false;
        if (Frequency == RecurrenceFrequency.Yearly && ByMonth.Count > 0 && ByMonthDay.Count > 0 && ByDay.Count == 0 && ByYearDay.Count == 0 && ByWeekNo.Count == 0
            && ByMonth.Count == 1 && ByMonthDay.Count == 1 && ByMonthDay[0] > 0)
        {
            sb.Append(" on ").Append(ByMonthDay[0].ToString(CultureInfo.InvariantCulture)).Append(' ').Append(MonthNames[ByMonth[0]]);
            monthsDone = true;
        }
        else
        {
            if (ByWeekNo.Count > 0) sb.Append(" in week").Append(ByWeekNo.Count > 1 ? "s " : " ").Append(List(ByWeekNo, n => Signed(n, "week")));
            if (ByYearDay.Count > 0) sb.Append(" on day").Append(ByYearDay.Count > 1 ? "s " : " ").Append(List(ByYearDay, n => Signed(n, "day"))).Append(" of the year");
            if (ByMonthDay.Count > 0) sb.Append(" on ").Append(List(ByMonthDay, MonthDayText));
            if (ByDay.Count > 0) sb.Append(" on ").Append(DaysText());
        }
        if (ByMonth.Count > 0 && !monthsDone)
            sb.Append(ByDay.Count > 0 && ByDay[0].Ordinal is not null && ByMonth.Count == 1 ? " of " : " in ").Append(List(ByMonth, m => MonthNames[m]));
        if (BySetPos.Count > 0) sb.Append(", only the ").Append(List(BySetPos, n => Ordinal(n))).Append(" of those in each ").Append(unit);
        if (ByHour.Count > 0 || ByMinute.Count > 0 || BySecond.Count > 0) sb.Append(TimesText());
        if (Count is int c) sb.Append(", ").Append(c == 1 ? "once" : c.ToString(CultureInfo.InvariantCulture) + " times");
        if (Until is CalendarDateTime u)
        {
            DateTime v = u.Value;
            sb.Append(", until ").Append(v.Day.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(MonthShort[v.Month]).Append(' ')
              .Append(v.Year.ToString(CultureInfo.InvariantCulture));
            if (!u.IsDate) sb.Append(' ').Append(v.ToString("HH:mm", CultureInfo.InvariantCulture)).Append(u.Kind == CalendarDateTimeKind.Utc ? " UTC" : "");
        }
        return sb.ToString();
    }

    private string DaysText()
    {
        bool numbered = false;
        foreach (RecurrenceWeekday d in ByDay) if (d.Ordinal is not null) numbered = true;
        if (!numbered)
        {
            var set = new HashSet<DayOfWeek>();
            foreach (RecurrenceWeekday d in ByDay) set.Add(d.Day);
            if (set.Count == 5 && !set.Contains(DayOfWeek.Saturday) && !set.Contains(DayOfWeek.Sunday)) return "weekdays";
            if (set.Count == 7) return "every day of the week";
        }
        return List(ByDay, d => d.Ordinal is int o ? "the " + Ordinal(o) + " " + d.Day : d.Day.ToString());
    }

    private string TimesText()
    {
        if (BySecond.Count == 0 && ByHour.Count > 0 && ByMinute.Count <= 1 && ByHour.Count <= 6)
        {
            int min = ByMinute.Count == 1 ? ByMinute[0] : -1;
            return " at " + List(ByHour, h => min >= 0 ? $"{h:00}:{min:00}" : $"{h:00}:xx");
        }
        var sb = new StringBuilder();
        if (ByHour.Count > 0) sb.Append(" at hour").Append(ByHour.Count > 1 ? "s " : " ").Append(List(ByHour, h => h.ToString(CultureInfo.InvariantCulture)));
        if (ByMinute.Count > 0) sb.Append(sb.Length > 0 ? ", minute" : " at minute").Append(ByMinute.Count > 1 ? "s " : " ").Append(List(ByMinute, m => m.ToString(CultureInfo.InvariantCulture)));
        if (BySecond.Count > 0) sb.Append(sb.Length > 0 ? ", second" : " at second").Append(BySecond.Count > 1 ? "s " : " ").Append(List(BySecond, s => s.ToString(CultureInfo.InvariantCulture)));
        return sb.ToString();
    }

    private static string MonthDayText(int n) => n > 0 ? "day " + n.ToString(CultureInfo.InvariantCulture) : "the " + Ordinal(n) + " day";

    private static string Signed(int n, string what) => n > 0 ? n.ToString(CultureInfo.InvariantCulture) : "the " + Ordinal(n) + " " + what;

    internal static string Ordinal(int n)
    {
        if (n == -1) return "last";
        if (n < 0) return Ordinal(-n) + "-to-last";
        string[] words = { "", "first", "second", "third", "fourth", "fifth" };
        if (n < words.Length) return words[n];
        int mod100 = n % 100;
        string suffix = mod100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return n.ToString(CultureInfo.InvariantCulture) + suffix;
    }

    private static string List<T>(IReadOnlyList<T> items, Func<T, string> text)
    {
        if (items.Count == 1) return text(items[0]);
        var sb = new StringBuilder();
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0) sb.Append(i == items.Count - 1 ? " and " : ", ");
            sb.Append(text(items[i]));
        }
        return sb.ToString();
    }

    public override string ToString() => Raw;
}

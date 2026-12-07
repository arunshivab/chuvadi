using System;
using System.Globalization;

namespace Chuvadi.Pim.Calendars;

/// <summary>What kind of date or time a <see cref="CalendarDateTime"/> is (RFC 5545 §3.3.4, §3.3.5).</summary>
public enum CalendarDateTimeKind
{
    /// <summary>A date with no time (an all-day value, VALUE=DATE).</summary>
    Date,
    /// <summary>A local time with no zone: the same wall-clock time wherever the reader is.</summary>
    Floating,
    /// <summary>A UTC time (ends in "Z").</summary>
    Utc,
    /// <summary>A local time in the zone named by <see cref="CalendarDateTime.TimeZoneId"/> (TZID).</summary>
    Zoned,
}

/// <summary>
/// A DATE or DATE-TIME value exactly as written: <see cref="Value"/> is the wall-clock value (unspecified kind) and
/// <see cref="TimeZoneId"/> the TZID as written. To get an instant, use <see cref="CalendarTimeResolver"/>.
/// </summary>
public readonly struct CalendarDateTime : IEquatable<CalendarDateTime>
{
    internal CalendarDateTime(CalendarDateTimeKind kind, DateTime value, string? timeZoneId, string raw)
    {
        Kind = kind;
        Value = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
        TimeZoneId = timeZoneId;
        Raw = raw;
    }

    public CalendarDateTimeKind Kind { get; }
    /// <summary>The value as written (for <see cref="CalendarDateTimeKind.Utc"/>, the UTC time).</summary>
    public DateTime Value { get; }
    /// <summary>The TZID parameter as written, for <see cref="CalendarDateTimeKind.Zoned"/>; otherwise null.</summary>
    public string? TimeZoneId { get; }
    /// <summary>The text of the value as written.</summary>
    public string Raw { get; }
    /// <summary>True for an all-day value.</summary>
    public bool IsDate => Kind == CalendarDateTimeKind.Date;

    /// <summary>Parses "19970714", "19970714T133000", "19970714T173000Z" (RFC 5545 §3.3.4, §3.3.5).</summary>
    internal static bool TryParse(string text, string? tzid, bool dateOnly, out CalendarDateTime result)
    {
        result = default;
        string s = text.Trim();
        if (s.Length == 8 || dateOnly)
        {
            if (s.Length != 8 || !Date(s, out DateTime d)) return false;
            result = new CalendarDateTime(CalendarDateTimeKind.Date, d, null, text);
            return true;
        }
        bool utc = s.EndsWith('Z') || s.EndsWith('z');
        if (utc) s = s[..^1];
        if (s.Length != 15 || s[8] != 'T' && s[8] != 't') return false;
        if (!Date(s[..8], out DateTime day)) return false;
        if (!Digits(s, 9, 6)) return false;
        int h = N(s, 9), m = N(s, 11), sec = N(s, 13);
        if (h > 23 || m > 59 || sec > 59) return false;
        DateTime v = day.AddHours(h).AddMinutes(m).AddSeconds(sec);
        if (utc) result = new CalendarDateTime(CalendarDateTimeKind.Utc, v, null, text);
        else if (tzid is not null) result = new CalendarDateTime(CalendarDateTimeKind.Zoned, v, tzid, text);
        else result = new CalendarDateTime(CalendarDateTimeKind.Floating, v, null, text);
        return true;
    }

    private static bool Date(string s, out DateTime d)
    {
        d = default;
        if (!Digits(s, 0, 8)) return false;
        int y = int.Parse(s.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture);
        int mo = N(s, 4), da = N(s, 6);
        if (y < 1 || mo < 1 || mo > 12 || da < 1 || da > DateTime.DaysInMonth(y, mo)) return false;
        d = new DateTime(y, mo, da);
        return true;
    }

    private static int N(string s, int at) => (s[at] - '0') * 10 + (s[at + 1] - '0');

    private static bool Digits(string s, int at, int count)
    {
        if (at + count > s.Length) return false;
        for (int i = at; i < at + count; i++) if (s[i] is < '0' or > '9') return false;
        return true;
    }

    public bool Equals(CalendarDateTime other) => Kind == other.Kind && Value == other.Value && TimeZoneId == other.TimeZoneId;
    public override bool Equals(object? obj) => obj is CalendarDateTime o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(Kind, Value, TimeZoneId);
    public static bool operator ==(CalendarDateTime a, CalendarDateTime b) => a.Equals(b);
    public static bool operator !=(CalendarDateTime a, CalendarDateTime b) => !a.Equals(b);
    public override string ToString() => Raw;
}

/// <summary>
/// A DURATION value (RFC 5545 §3.3.6), as its parts: weeks and days are nominal (calendar days, so a day across a
/// clock change stays one day), hours, minutes and seconds are exact.
/// </summary>
public sealed class CalendarDuration
{
    private CalendarDuration(string raw) { Raw = raw; }

    public string Raw { get; }
    /// <summary>True for a negative duration ("-PT15M", an alarm before the start).</summary>
    public bool IsNegative { get; private set; }
    public long Weeks { get; private set; }
    public long Days { get; private set; }
    public long Hours { get; private set; }
    public long Minutes { get; private set; }
    public long Seconds { get; private set; }

    /// <summary>The nominal days (weeks × 7 + days).</summary>
    public long TotalDays => Weeks * 7 + Days;

    /// <summary>The exact part (hours, minutes, seconds), or null when it does not fit a <see cref="TimeSpan"/>.</summary>
    public TimeSpan? ExactPart
    {
        get
        {
            try { return TimeSpan.FromSeconds(checked(Hours * 3600 + Minutes * 60 + Seconds)); }
            catch (OverflowException) { return null; }
            catch (ArgumentException) { return null; }
        }
    }

    /// <summary>Parses "P15DT5H0M20S", "P7W", "-PT15M", "PT1H".</summary>
    internal static CalendarDuration? Parse(string text)
    {
        string s = text.Trim();
        var d = new CalendarDuration(text);
        int i = 0;
        if (i < s.Length && (s[i] == '+' || s[i] == '-')) { d.IsNegative = s[i] == '-'; i++; }
        if (i >= s.Length || (s[i] != 'P' && s[i] != 'p')) return null;
        i++;
        bool inTime = false, any = false;
        while (i < s.Length)
        {
            if (s[i] is 'T' or 't') { if (inTime) return null; inTime = true; i++; continue; }
            int start = i;
            while (i < s.Length && s[i] is >= '0' and <= '9') i++;
            if (i == start || i >= s.Length || i - start > 12) return null;
            long n = long.Parse(s.AsSpan(start, i - start), NumberStyles.None, CultureInfo.InvariantCulture);
            char u = char.ToUpperInvariant(s[i++]);
            any = true;
            switch (u)
            {
                case 'W' when !inTime: d.Weeks = n; break;
                case 'D' when !inTime: d.Days = n; break;
                case 'H' when inTime: d.Hours = n; break;
                case 'M' when inTime: d.Minutes = n; break;
                case 'S' when inTime: d.Seconds = n; break;
                default: return null;
            }
        }
        return any ? d : null;
    }

    public override string ToString() => Raw;
}

/// <summary>A UTC offset value (TZOFFSETFROM, TZOFFSETTO: "+0530", "-0800", "+013045").</summary>
internal static class UtcOffsetValue
{
    internal static TimeSpan? Parse(string text)
    {
        string s = text.Trim();
        if (s.Length is not (5 or 7) || (s[0] != '+' && s[0] != '-')) return null;
        for (int i = 1; i < s.Length; i++) if (s[i] is < '0' or > '9') return null;
        int h = (s[1] - '0') * 10 + (s[2] - '0');
        int m = (s[3] - '0') * 10 + (s[4] - '0');
        int sec = s.Length == 7 ? (s[5] - '0') * 10 + (s[6] - '0') : 0;
        if (h > 23 || m > 59 || sec > 59) return null;
        var t = new TimeSpan(h, m, sec);
        return s[0] == '-' ? -t : t;
    }
}

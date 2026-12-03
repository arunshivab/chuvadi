using System;
using System.Globalization;

namespace Chuvadi.Pim.Contacts;

/// <summary>
/// A vCard date, time or date-time, which may be partial (RFC 6350 §4.3): "1985-04-12", "19850412", "1985-04",
/// "1985", "--0412", "--04", "---12", optionally with "T" and a time "10", "1022", "102200", "10:22:00", a fraction,
/// and "Z" or an offset. A value the parser does not recognise, or VALUE=text, keeps only <see cref="Text"/>.
/// Nothing is forced into a <see cref="DateTime"/>.
/// </summary>
public sealed class VCardDate
{
    private VCardDate(string text) { Text = text; }

    /// <summary>The value as written.</summary>
    public string Text { get; }
    /// <summary>True when the value was read as a date/time (false for VALUE=text or an unrecognised value).</summary>
    public bool IsParsed { get; private set; }
    /// <summary>True when the property says VALUE=text (4.0), such as "circa 1800".</summary>
    public bool IsText { get; private set; }
    public int? Year { get; private set; }
    public int? Month { get; private set; }
    public int? Day { get; private set; }
    public int? Hour { get; private set; }
    public int? Minute { get; private set; }
    public int? Second { get; private set; }
    /// <summary>"Z" is zero; null when no zone was written.</summary>
    public TimeSpan? UtcOffset { get; private set; }

    internal static VCardDate Parse(string text, bool isText)
    {
        var d = new VCardDate(text) { IsText = isText };
        if (!isText) d.IsParsed = d.TryParse(text.Trim());
        if (!d.IsParsed) { d.Year = d.Month = d.Day = d.Hour = d.Minute = d.Second = null; d.UtcOffset = null; }
        return d;
    }

    private bool TryParse(string s)
    {
        if (s.Length == 0) return false;
        int t = s.IndexOf('T');
        string date = t < 0 ? s : s[..t];
        string? time = t < 0 ? null : s[(t + 1)..];
        if (date.Length > 0 && !ParseDate(date)) return false;
        if (time is not null && !ParseTime(time)) return false;
        return date.Length > 0 || time is not null;
    }

    private bool ParseDate(string s)
    {
        if (s.StartsWith("---", StringComparison.Ordinal)) return Num(s[3..], 2, out int dd) && SetDay(dd);
        if (s.StartsWith("--", StringComparison.Ordinal))
        {
            string r = s[2..].Replace("-", "", StringComparison.Ordinal);
            if (r.Length == 2) return Num(r, 2, out int m) && SetMonth(m);
            if (r.Length == 4) return Num(r[..2], 2, out int m) && Num(r[2..], 2, out int dd) && SetMonth(m) && SetDay(dd);
            return false;
        }
        string c = s.Replace("-", "", StringComparison.Ordinal);
        bool extended = s.Contains('-');
        if (c.Length == 4) { if (!Num(c, 4, out int y)) return false; Year = y; return !extended; }
        if (c.Length == 6 && extended)
        {
            if (!Num(c[..4], 4, out int y6) || !Num(c[4..], 2, out int m6)) return false;
            Year = y6;
            return SetMonth(m6);
        }
        if (c.Length == 8)
        {
            if (!Num(c[..4], 4, out int y) || !Num(c.Substring(4, 2), 2, out int m) || !Num(c[6..], 2, out int dd)) return false;
            Year = y;
            return SetMonth(m) && SetDay(dd);
        }
        return false;
    }

    private bool ParseTime(string s)
    {
        int z = s.IndexOfAny(new[] { 'Z', 'z', '+', '-' });
        string clock = z < 0 ? s : s[..z];
        string? zone = z < 0 ? null : s[z..];
        int dot = clock.IndexOfAny(new[] { '.', ',' });
        if (dot >= 0)
        {
            if (!Digits(clock[(dot + 1)..])) return false;
            clock = clock[..dot];
        }
        clock = clock.Replace(":", "", StringComparison.Ordinal);
        if (clock.Length is not (2 or 4 or 6) || !Digits(clock)) return false;
        Hour = int.Parse(clock[..2], CultureInfo.InvariantCulture);
        if (clock.Length >= 4) Minute = int.Parse(clock.Substring(2, 2), CultureInfo.InvariantCulture);
        if (clock.Length == 6) Second = int.Parse(clock.Substring(4, 2), CultureInfo.InvariantCulture);
        if (Hour > 24 || Minute > 59 || Second > 60) return false;
        if (zone is null) return true;
        if (zone is "Z" or "z") { UtcOffset = TimeSpan.Zero; return true; }
        int sign = zone[0] == '-' ? -1 : 1;
        string o = zone[1..].Replace(":", "", StringComparison.Ordinal);
        if (o.Length is not (2 or 4) || !Digits(o)) return false;
        int oh = int.Parse(o[..2], CultureInfo.InvariantCulture);
        int om = o.Length == 4 ? int.Parse(o[2..], CultureInfo.InvariantCulture) : 0;
        if (oh > 23 || om > 59) return false;
        UtcOffset = TimeSpan.FromMinutes(sign * (oh * 60 + om));
        return true;
    }

    private bool SetMonth(int m) { Month = m; return m is >= 1 and <= 12; }
    private bool SetDay(int d) { Day = d; return d is >= 1 and <= 31; }

    private static bool Num(string s, int length, out int value)
    {
        value = 0;
        return s.Length == length && Digits(s) && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static bool Digits(string s)
    {
        if (s.Length == 0) return false;
        foreach (char c in s) if (c is < '0' or > '9') return false;
        return true;
    }

    public override string ToString() => Text;
}

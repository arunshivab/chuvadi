using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Chuvadi.Pim.Calendars;

namespace Chuvadi.Pim.Internal;

/// <summary>
/// Building iCalendar content lines for the organiser writers (0.3.0). Each method refuses what it cannot write as
/// given (<see cref="PimWriteException"/> with <see cref="PimWriteProblem.InvalidValue"/> or
/// <see cref="PimWriteProblem.CharacterNotWritable"/>); nothing is cleaned or changed.
/// </summary>
internal static class IcsLines
{
    /// <summary>An iana-token or x-name (RFC 5545 §3.1): letters, digits and "-".</summary>
    internal static bool IsName(string s)
    {
        if (s.Length == 0) return false;
        foreach (char c in s) if (!(char.IsAsciiLetterOrDigit(c) || c == '-')) return false;
        return true;
    }

    internal static string Bare(string address)
    {
        string s = address.Trim();
        if (s.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) s = s[7..].Trim();
        return s;
    }

    /// <summary>True when the text starts with a URI scheme ("mailto:", "https:" …).</summary>
    internal static bool HasScheme(string s)
    {
        int colon = s.IndexOf(':');
        if (colon <= 0) return false;
        if (!char.IsAsciiLetter(s[0])) return false;
        for (int i = 1; i < colon; i++)
        {
            char c = s[i];
            if (!(char.IsAsciiLetterOrDigit(c) || c == '+' || c == '-' || c == '.')) return false;
        }
        return true;
    }

    internal static PimWriteException Refuse(PimWriteProblem problem, string message, string? property = null, string? parameter = null, string? character = null)
        => new(problem, message, 1, property, parameterName: parameter, character: character);

    internal static string Describe(char c) => "U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture);

    /// <summary>
    /// The character checks every written value shares (D-566 P-2, P-3): a lone UTF-16 surrogate (it has no UTF-8 form;
    /// writing it would put U+FFFD in its place) and a lone CR (iCalendar has no way to carry one: it would become a
    /// line break) are refused. Null when the value is fine, else the refusal.
    /// </summary>
    internal static PimWriteException? Unwritable(string value, string what, string? property, string? parameter = null)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) { i++; continue; }
            if (char.IsSurrogate(c))
                return Refuse(PimWriteProblem.CharacterNotWritable, $"{what} holds a lone UTF-16 surrogate at position {i}; it has no UTF-8 form, so it cannot be written as given.", property, parameter, Describe(c));
            if (c == '\r' && (i + 1 >= value.Length || value[i + 1] != '\n'))
                return Refuse(PimWriteProblem.CharacterNotWritable, $"{what} holds a carriage return (CR) not followed by a line feed at position {i}; iCalendar cannot carry a lone CR (it would become a line break).", property, parameter, Describe(c));
        }
        return null;
    }

    /// <summary>A note that the value's CRLF pairs go on the wire as iCalendar line breaks and read back as LF.</summary>
    internal static void NoteCrLf(string value, string what, List<PimWarning>? notes)
    {
        if (notes is null || value.IndexOf("\r\n", StringComparison.Ordinal) < 0) return;
        string m = $"{what}: its CRLF line breaks are written as iCalendar line breaks and read back as LF (RFC 5545 §3.3.11 has one line-break form).";
        foreach (PimWarning n in notes) if (n.Message == m) return;
        notes.Add(new PimWarning(PimWarningCode.UnusualValueWritten, null, m));
    }

    /// <summary>A TEXT value (RFC 5545 §3.3.11), escaped. Control characters other than line breaks and tab, a lone CR and a lone surrogate are refused.</summary>
    internal static string Text(string value, string property, List<PimWarning>? notes = null)
    {
        foreach (char c in value)
            if ((c < 0x20 && c != '\r' && c != '\n' && c != '\t') || c == 0x7F)
                throw Refuse(PimWriteProblem.CharacterNotWritable, $"The {property} text holds a control character, which an iCalendar TEXT value cannot carry.", property, character: Describe(c));
        if (Unwritable(value, $"The {property} text", property) is PimWriteException ex) throw ex;
        NoteCrLf(value, property, notes);
        return TextCodec.Escape(value, Dialect.ICalendar);
    }

    /// <summary>A value written as given (URI, raw property value): no control character at all (a line break would end the line), no lone surrogate.</summary>
    internal static string Raw(string value, string property)
    {
        foreach (char c in value)
            if ((c < 0x20 && c != '\t') || c == 0x7F)
                throw Refuse(PimWriteProblem.CharacterNotWritable, $"The {property} value holds a control character, which cannot be written on one content line as given.", property, character: Describe(c));
        if (Unwritable(value, $"The {property} value", property) is PimWriteException ex) throw ex;
        return value;
    }

    /// <summary>A URI value: it must have a scheme; written as given.</summary>
    internal static string Uri(string value, string property)
    {
        if (!HasScheme(value.Trim()) || value.Trim() != value || value.IndexOf(' ') >= 0)
            throw Refuse(PimWriteProblem.InvalidValue, $"The {property} value \"{value}\" is not a URI (it needs a scheme such as https: and no spaces); it is written as given or not at all.", property);
        return Raw(value, property);
    }

    /// <summary>A calendar-user address: a value with no scheme gets "mailto:" (the address itself is not changed).</summary>
    internal static string Address(string value, string property)
    {
        if (string.IsNullOrWhiteSpace(value)) throw Refuse(PimWriteProblem.InvalidValue, $"The {property} address is empty.", property);
        foreach (char c in value)
            if (char.IsWhiteSpace(c))
                throw Refuse(PimWriteProblem.InvalidValue, $"The {property} address \"{value}\" holds whitespace; a calendar address is a URI, which cannot (RFC 5545 §3.3.3). It is written as given or not at all.", property);
        return Raw(HasScheme(value) ? value : "mailto:" + value, property);
    }

    /// <summary>";NAME=value[,value]": each value RFC 6868 encoded and quoted when it holds ":", ";" or ",".</summary>
    internal static void Parameter(StringBuilder sb, string name, IList<string> values, string property, List<PimWarning>? notes = null)
    {
        if (!IsName(name)) throw Refuse(PimWriteProblem.InvalidValue, $"\"{name}\" is not a valid parameter name (letters, digits and \"-\").", property, name);
        if (values.Count == 0) throw Refuse(PimWriteProblem.InvalidValue, $"The {name} parameter of {property} has no value.", property, name);
        sb.Append(';').Append(name).Append('=');
        for (int i = 0; i < values.Count; i++)
        {
            if (i > 0) sb.Append(',');
            string v = values[i] ?? throw Refuse(PimWriteProblem.InvalidValue, $"The {name} parameter of {property} has a null value.", property, name);
            foreach (char c in v)
                if ((c < 0x20 && c != '\t' && c != '\r' && c != '\n') || c == 0x7F)
                    throw Refuse(PimWriteProblem.CharacterNotWritable, $"The {name} parameter of {property} holds a control character.", property, name, Describe(c));
            if (Unwritable(v, $"The {name} parameter of {property}", property, name) is PimWriteException ex) throw ex;
            NoteCrLf(v, $"{property} {name}", notes);
            string enc = TextCodec.CaretEncode(v);
            if (enc.IndexOfAny(new[] { ':', ';', ',' }) >= 0 || enc.Length == 0) sb.Append('"').Append(enc).Append('"');
            else sb.Append(enc);
        }
    }

    internal static void Parameter(StringBuilder sb, string name, string value, string property) => Parameter(sb, name, new[] { value }, property);

    /// <summary>A date-time property: "NAME[;TZID=…][;VALUE=DATE]:value" (plus extra parameters before the colon).</summary>
    internal static string DateTime(string name, CalendarDateTime v, string? extra = null)
    {
        var sb = new StringBuilder(name);
        if (v.Kind == CalendarDateTimeKind.Date) sb.Append(";VALUE=DATE");
        if (v.TimeZoneId is string tz) Parameter(sb, "TZID", tz, name);
        if (extra is not null) sb.Append(extra);
        sb.Append(':').Append(v.Raw);
        return sb.ToString();
    }

    /// <summary>Every TZID a value uses.</summary>
    internal static void Zone(CalendarDateTime? v, Dictionary<string, int> zones)
    {
        if (v is not CalendarDateTime x || x.TimeZoneId is not string tz) return;
        int year = x.Value.Year;
        zones[tz] = zones.TryGetValue(tz, out int y) ? Math.Min(y, year) : year;
    }

    internal static string Property(InviteProperty p)
    {
        if (!IsName(p.Name)) throw Refuse(PimWriteProblem.InvalidValue, $"\"{p.Name}\" is not a valid property name (letters, digits and \"-\").", p.Name);
        var sb = new StringBuilder(p.Name);
        foreach (InviteParameter x in p.Parameters) Parameter(sb, x.Name, x.Values, p.Name);
        sb.Append(':').Append(Raw(p.Value, p.Name));
        return sb.ToString();
    }

    internal static void Component(List<string> lines, InviteComponent c)
    {
        if (!IsName(c.Name)) throw Refuse(PimWriteProblem.InvalidValue, $"\"{c.Name}\" is not a valid component name.", c.Name);
        lines.Add("BEGIN:" + c.Name);
        foreach (InviteProperty p in c.Properties) lines.Add(Property(p));
        foreach (InviteComponent s in c.Components) Component(lines, s);
        lines.Add("END:" + c.Name);
    }

    /// <summary>A whole VTIMEZONE given as text: its lines unfolded (CRLF or LF; a line starting with a space or tab continues the one before).</summary>
    internal static List<string> Unfold(string text)
    {
        var lines = new List<string>();
        foreach (string piece in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (piece.Length > 0 && (piece[0] == ' ' || piece[0] == '\t') && lines.Count > 0) lines[^1] += piece[1..];
            else if (piece.Length > 0) lines.Add(piece);
        }
        return lines;
    }
}

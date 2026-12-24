using System;
using System.Collections.Generic;
using System.Globalization;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Calendars;

/// <summary>A property parameter as written (RFC 6868 escapes decoded). Comma lists are split into <see cref="Values"/>.</summary>
public sealed class CalendarParameter
{
    internal CalendarParameter(string name, IReadOnlyList<string> values)
    {
        Name = name;
        Values = values;
    }

    public string Name { get; }
    public IReadOnlyList<string> Values { get; }
    public override string ToString() => Name + "=" + string.Join(",", Values);
}

internal readonly struct ParameterSpan
{
    public ParameterSpan(string name, bool bare, int start, int end) { Name = name; Bare = bare; Start = start; End = end; }
    public string Name { get; }
    public bool Bare { get; }
    public int Start { get; }
    public int End { get; }
}

/// <summary>One iCalendar property (content line), exactly as read.</summary>
public sealed class CalendarProperty
{
    internal CalendarProperty(string name) { Name = name; }

    /// <summary>The name as written (case kept).</summary>
    public string Name { get; }
    public IReadOnlyList<CalendarParameter> Parameters { get; internal set; } = Array.Empty<CalendarParameter>();
    /// <summary>The value as in the file, after unfolding. For a malformed line, the whole line.</summary>
    public string RawValue { get; internal set; } = string.Empty;
    /// <summary>The value with escapes still in (same as <see cref="RawValue"/> unless an encoding parameter applied).</summary>
    public string EscapedValue { get; internal set; } = string.Empty;
    /// <summary>
    /// The value: for TEXT values (SUMMARY, DESCRIPTION, LOCATION, X- properties …) with the escapes removed (an escaped
    /// newline becomes "\n"); for other value types (dates, URIs, rules) exactly as written.
    /// </summary>
    public string Value => IsText ? TextCodec.Unescape(EscapedValue, Dialect.ICalendar) : EscapedValue;
    /// <summary>The value split on unescaped commas (CATEGORIES, EXDATE, RDATE lists), TEXT values unescaped.</summary>
    public IReadOnlyList<string> Values
    {
        get
        {
            if (IsText) return TextCodec.SplitList(EscapedValue, Dialect.ICalendar);
            return EscapedValue.Split(',');
        }
    }
    public int LineNumber { get; internal set; }
    /// <summary>True when the line had no colon (or an unterminated quote).</summary>
    public bool IsMalformed { get; internal set; }
    /// <summary>Decoded inline binary data (ENCODING=BASE64;VALUE=BINARY), or null.</summary>
    public ReadOnlyMemory<byte>? Binary { get; internal set; }
    /// <summary>True when inline binary data was larger than MaxBinaryBytes and was not decoded.</summary>
    public bool DataOmitted { get; internal set; }
    internal bool IsText { get; set; }

    // The received line, for the iTIP reply writer's exact echo (D-435): the unfolded bytes, where the value starts,
    // and each parameter's span in the line (aligned with the parser's parameter list, bare tokens included).
    internal byte[] Line { get; set; } = Array.Empty<byte>();
    internal int ValueStart { get; set; }
    internal ParameterSpan[] Spans { get; set; } = Array.Empty<ParameterSpan>();
    internal bool QuotedPrintable { get; set; }

    /// <summary>Every value of the parameters named <paramref name="name"/> (case-insensitive).</summary>
    public IReadOnlyList<string> GetParameterValues(string name)
    {
        var r = new List<string>();
        foreach (CalendarParameter p in Parameters)
            if (ContentLine.NameMatch(p.Name, name)) r.AddRange(p.Values);
        return r;
    }

    /// <summary>The first value of the parameter named <paramref name="name"/>, or null.</summary>
    public string? GetParameter(string name)
    {
        foreach (CalendarParameter p in Parameters)
            if (ContentLine.NameMatch(p.Name, name) && p.Values.Count > 0) return p.Values[0];
        return null;
    }

    internal bool NameIs(string n) => ContentLine.NameMatch(Name, n);
    public override string ToString() => Name + ":" + EscapedValue;
}

/// <summary>
/// A component (VCALENDAR, VEVENT, VTODO, VJOURNAL, VFREEBUSY, VTIMEZONE, STANDARD, DAYLIGHT, VALARM, or any other)
/// with every property and sub-component as read. The typed classes derive from it.
/// </summary>
public class CalendarComponent
{
    internal CalendarComponent(string name) { Name = name; }

    /// <summary>The name as written after BEGIN (case kept).</summary>
    public string Name { get; }
    public IReadOnlyList<CalendarProperty> Properties => PropertyList;
    public IReadOnlyList<CalendarComponent> Components => ComponentList;
    /// <summary>The one-based line of BEGIN.</summary>
    public int LineNumber { get; internal set; }
    /// <summary>The calendar this component belongs to (null for a VCALENDAR).</summary>
    public CalendarObject? Owner { get; internal set; }

    internal List<CalendarProperty> PropertyList { get; } = new();
    internal List<CalendarComponent> ComponentList { get; } = new();

    /// <summary>The first property named <paramref name="name"/>, or null.</summary>
    public CalendarProperty? FindProperty(string name)
    {
        foreach (CalendarProperty p in PropertyList) if (!p.IsMalformed && p.NameIs(name)) return p;
        return null;
    }

    /// <summary>Every property named <paramref name="name"/>, in order.</summary>
    public IReadOnlyList<CalendarProperty> FindProperties(string name)
    {
        var r = new List<CalendarProperty>();
        foreach (CalendarProperty p in PropertyList) if (!p.IsMalformed && p.NameIs(name)) r.Add(p);
        return r;
    }

    protected IReadOnlyList<T> Children<T>() where T : CalendarComponent
    {
        var r = new List<T>();
        foreach (CalendarComponent c in ComponentList) if (c is T t) r.Add(t);
        return r;
    }

    protected string? Text(string name) => FindProperty(name)?.Value;

    protected int? Integer(string name)
        => FindProperty(name) is CalendarProperty p && int.TryParse(p.Value.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ? n : null;

    protected CalendarDateTime? DateTimeValue(string name) => FindProperty(name) is CalendarProperty p ? ParseDateTime(p) : null;

    internal static CalendarDateTime? ParseDateTime(CalendarProperty p)
    {
        bool dateOnly = string.Equals(p.GetParameter("VALUE"), "DATE", StringComparison.OrdinalIgnoreCase);
        return CalendarDateTime.TryParse(p.Value, p.GetParameter("TZID"), dateOnly, out CalendarDateTime d) ? d : null;
    }

    /// <summary>A comma list of DATE / DATE-TIME values (EXDATE, RDATE); PERIOD values give their start.</summary>
    internal static List<CalendarDateTime> ParseDateList(CalendarProperty p, out int invalid)
    {
        invalid = 0;
        var r = new List<CalendarDateTime>();
        string? value = p.GetParameter("VALUE");
        bool dateOnly = string.Equals(value, "DATE", StringComparison.OrdinalIgnoreCase);
        bool period = string.Equals(value, "PERIOD", StringComparison.OrdinalIgnoreCase);
        string? tzid = p.GetParameter("TZID");
        foreach (string part in p.EscapedValue.Split(','))
        {
            string s = period || part.Contains('/') ? part.Split('/')[0] : part;
            if (CalendarDateTime.TryParse(s, tzid, dateOnly, out CalendarDateTime d)) r.Add(d);
            else invalid++;
        }
        return r;
    }

    /// <summary>
    /// The values of an RDATE written as periods ("start/end" or "start/duration"; VALUE=PERIOD, or a "/" in the value),
    /// in order. <paramref name="badEnds"/> counts periods whose second half cannot be read; they are kept with no end.
    /// </summary>
    internal static List<CalendarPeriod> ParsePeriods(CalendarProperty p, out int badEnds)
    {
        badEnds = 0;
        var r = new List<CalendarPeriod>();
        string? value = p.GetParameter("VALUE");
        bool dateOnly = string.Equals(value, "DATE", StringComparison.OrdinalIgnoreCase);
        string? tzid = p.GetParameter("TZID");
        foreach (string part in p.EscapedValue.Split(','))
        {
            int slash = part.IndexOf('/');
            if (slash < 0) continue;
            if (!CalendarDateTime.TryParse(part[..slash], tzid, dateOnly, out CalendarDateTime start)) continue; // counted by ParseDateList
            string second = part[(slash + 1)..].Trim();
            CalendarDateTime? end = null;
            CalendarDuration? dur = null;
            if (second.Length > 0 && (second[0] is 'P' or 'p' or '+' or '-')) dur = CalendarDuration.Parse(second);
            else if (CalendarDateTime.TryParse(second, tzid, dateOnly, out CalendarDateTime e)) end = e;
            if (end is null && dur is null) badEnds++;
            r.Add(new CalendarPeriod(start, end, dur, part));
        }
        return r;
    }

    public override string ToString() => Name;
}

/// <summary>
/// A VCALENDAR: RFC 5545 calls it an "iCalendar object" (named so to stay clear of <see cref="System.Globalization.Calendar"/>, D-431).
/// </summary>
public sealed class CalendarObject : CalendarComponent
{
    internal CalendarObject(string name) : base(name) { }

    /// <summary>The encoding the lines were read in, for the reply writer's exact echo.</summary>
    internal System.Text.Encoding LineEncoding { get; set; } = System.Text.Encoding.UTF8;

    /// <summary>METHOD (RFC 5546: REQUEST, CANCEL, REPLY, PUBLISH …), as written.</summary>
    public string? Method => Text("METHOD");
    public string? ProductId => Text("PRODID");
    public string? Version => Text("VERSION");
    /// <summary>CALSCALE, or null (GREGORIAN when absent).</summary>
    public string? CalendarScale => Text("CALSCALE");
    public IReadOnlyList<CalendarEvent> Events => Children<CalendarEvent>();
    public IReadOnlyList<CalendarToDo> ToDos => Children<CalendarToDo>();
    public IReadOnlyList<CalendarJournal> Journals => Children<CalendarJournal>();
    public IReadOnlyList<CalendarFreeBusy> FreeBusy => Children<CalendarFreeBusy>();
    public IReadOnlyList<CalendarTimeZone> TimeZones => Children<CalendarTimeZone>();

    /// <summary>The VTIMEZONE with this TZID (exact, then case-insensitive), or null.</summary>
    public CalendarTimeZone? FindTimeZone(string tzid)
    {
        foreach (CalendarTimeZone z in TimeZones) if (z.TimeZoneId == tzid) return z;
        foreach (CalendarTimeZone z in TimeZones) if (string.Equals(z.TimeZoneId, tzid, StringComparison.OrdinalIgnoreCase)) return z;
        return null;
    }
}

/// <summary>A calendar user (ORGANIZER, ATTENDEE): the address and its parameters as written.</summary>
public sealed class CalendarAddress
{
    internal CalendarAddress(CalendarProperty p) { Property = p; }

    /// <summary>The value as written, usually "mailto:…".</summary>
    public string Uri => Property.Value;
    /// <summary>The address without a "mailto:" prefix (case-insensitive), or the value as written.</summary>
    public string Address => Uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? Uri[7..] : Uri;
    public string? CommonName => Property.GetParameter("CN");
    /// <summary>ROLE (CHAIR, REQ-PARTICIPANT, OPT-PARTICIPANT, NON-PARTICIPANT).</summary>
    public string? Role => Property.GetParameter("ROLE");
    /// <summary>PARTSTAT (NEEDS-ACTION, ACCEPTED, DECLINED, TENTATIVE, DELEGATED …).</summary>
    public string? ParticipationStatus => Property.GetParameter("PARTSTAT");
    /// <summary>RSVP=TRUE / FALSE, or null.</summary>
    public bool? Rsvp => Property.GetParameter("RSVP") is string s ? s.Equals("TRUE", StringComparison.OrdinalIgnoreCase) : null;
    /// <summary>CUTYPE (INDIVIDUAL, GROUP, RESOURCE, ROOM, UNKNOWN).</summary>
    public string? CalendarUserType => Property.GetParameter("CUTYPE");
    public IReadOnlyList<string> DelegatedTo => Property.GetParameterValues("DELEGATED-TO");
    public IReadOnlyList<string> DelegatedFrom => Property.GetParameterValues("DELEGATED-FROM");
    public string? SentBy => Property.GetParameter("SENT-BY");
    public CalendarProperty Property { get; }
}

/// <summary>ATTACH: a URI (never fetched) or inline data.</summary>
public sealed class CalendarAttachment
{
    internal CalendarAttachment(CalendarProperty p) { Property = p; }

    /// <summary>The URI, or null for inline data.</summary>
    public string? Uri => Property.Binary is null && !Property.DataOmitted ? Property.Value : null;
    public ReadOnlyMemory<byte>? Data => Property.Binary;
    public bool DataOmitted => Property.DataOmitted;
    /// <summary>FMTTYPE, e.g. "application/pdf".</summary>
    public string? MediaType => Property.GetParameter("FMTTYPE");
    /// <summary>FILENAME or X-FILENAME, when the writer gave one.</summary>
    public string? FileName => Property.GetParameter("FILENAME") ?? Property.GetParameter("X-FILENAME");
    public CalendarProperty Property { get; }
}

/// <summary>Properties shared by VEVENT, VTODO and VJOURNAL.</summary>
public abstract class CalendarItem : CalendarComponent
{
    internal CalendarItem(string name) : base(name) { }

    public string? Uid => Text("UID");
    public int? Sequence => Integer("SEQUENCE");
    /// <summary>RECURRENCE-ID: set when this item replaces one occurrence of a repeating item.</summary>
    public CalendarDateTime? RecurrenceId => DateTimeValue("RECURRENCE-ID");
    public string? Summary => Text("SUMMARY");
    public string? Description => Text("DESCRIPTION");
    /// <summary>
    /// An HTML description (Outlook's X-ALT-DESC;FMTTYPE=text/html), raw. Pass it through Chuvadi.Markup's sanitizer
    /// before showing it.
    /// </summary>
    public string? HtmlDescription
    {
        get
        {
            foreach (CalendarProperty p in FindProperties("X-ALT-DESC"))
                if (string.Equals(p.GetParameter("FMTTYPE"), "text/html", StringComparison.OrdinalIgnoreCase)) return p.Value;
            return null;
        }
    }
    public string? Location => Text("LOCATION");
    public string? Status => Text("STATUS");
    public string? Classification => Text("CLASS");
    public int? Priority => Integer("PRIORITY");
    public string? Url => Text("URL");
    public IReadOnlyList<string> Categories
    {
        get
        {
            var r = new List<string>();
            foreach (CalendarProperty p in FindProperties("CATEGORIES")) r.AddRange(p.Values);
            return r;
        }
    }
    public IReadOnlyList<string> Comments
    {
        get
        {
            var r = new List<string>();
            foreach (CalendarProperty p in FindProperties("COMMENT")) r.Add(p.Value);
            return r;
        }
    }
    public CalendarDateTime? Created => DateTimeValue("CREATED");
    public CalendarDateTime? LastModified => DateTimeValue("LAST-MODIFIED");
    public CalendarDateTime? Stamp => DateTimeValue("DTSTAMP");
    /// <summary>DTSTART, or null.</summary>
    public CalendarDateTime? Start => DateTimeValue("DTSTART");
    public CalendarAddress? Organizer => FindProperty("ORGANIZER") is CalendarProperty p ? new CalendarAddress(p) : null;
    public IReadOnlyList<CalendarAddress> Attendees
    {
        get
        {
            var r = new List<CalendarAddress>();
            foreach (CalendarProperty p in FindProperties("ATTENDEE")) r.Add(new CalendarAddress(p));
            return r;
        }
    }
    public IReadOnlyList<CalendarAttachment> Attachments
    {
        get
        {
            var r = new List<CalendarAttachment>();
            foreach (CalendarProperty p in FindProperties("ATTACH")) r.Add(new CalendarAttachment(p));
            return r;
        }
    }
    /// <summary>CONFERENCE values (RFC 7986), as written; never opened.</summary>
    public IReadOnlyList<string> Conferences
    {
        get
        {
            var r = new List<string>();
            foreach (CalendarProperty p in FindProperties("CONFERENCE")) r.Add(p.Value);
            return r;
        }
    }
    /// <summary>COLOR (RFC 7986), or null.</summary>
    public string? Color => Text("COLOR");
    /// <summary>VALARMs: shown only, never acted on.</summary>
    public IReadOnlyList<CalendarAlarm> Alarms => Children<CalendarAlarm>();

    /// <summary>RRULE, RDATE, EXDATE (and the old EXRULE) parsed, or null when the item does not repeat.</summary>
    public CalendarRecurrence? Recurrence { get; internal set; }

    /// <summary>Other items in the same calendar with this UID and a RECURRENCE-ID: the occurrences they replace.</summary>
    public IReadOnlyList<CalendarItem> Overrides => OverrideList;
    internal List<CalendarItem> OverrideList { get; } = new();

    /// <summary>The length of one occurrence, or null: DTEND/DUE minus DTSTART (exact), or DURATION.</summary>
    internal abstract CalendarDateTime? EndValue { get; }
}

/// <summary>VEVENT.</summary>
public sealed class CalendarEvent : CalendarItem
{
    internal CalendarEvent(string name) : base(name) { }

    /// <summary>DTEND, or null.</summary>
    public CalendarDateTime? End => DateTimeValue("DTEND");
    /// <summary>DURATION, or null.</summary>
    public CalendarDuration? Duration => FindProperty("DURATION") is CalendarProperty p ? CalendarDuration.Parse(p.Value) : null;
    /// <summary>TRANSP (OPAQUE or TRANSPARENT).</summary>
    public string? Transparency => Text("TRANSP");
    internal override CalendarDateTime? EndValue => End;
}

/// <summary>VTODO.</summary>
public sealed class CalendarToDo : CalendarItem
{
    internal CalendarToDo(string name) : base(name) { }

    public CalendarDateTime? Due => DateTimeValue("DUE");
    public CalendarDuration? Duration => FindProperty("DURATION") is CalendarProperty p ? CalendarDuration.Parse(p.Value) : null;
    public CalendarDateTime? Completed => DateTimeValue("COMPLETED");
    public int? PercentComplete => Integer("PERCENT-COMPLETE");
    internal override CalendarDateTime? EndValue => Due;
}

/// <summary>VJOURNAL.</summary>
public sealed class CalendarJournal : CalendarItem
{
    internal CalendarJournal(string name) : base(name) { }
    internal override CalendarDateTime? EndValue => null;
}

/// <summary>VFREEBUSY: shown as written.</summary>
public sealed class CalendarFreeBusy : CalendarComponent
{
    internal CalendarFreeBusy(string name) : base(name) { }

    public CalendarDateTime? Start => DateTimeValue("DTSTART");
    public CalendarDateTime? End => DateTimeValue("DTEND");
    public CalendarAddress? Organizer => FindProperty("ORGANIZER") is CalendarProperty p ? new CalendarAddress(p) : null;
    /// <summary>Every FREEBUSY period, as written ("19970308T160000Z/PT8H30M").</summary>
    public IReadOnlyList<string> Periods
    {
        get
        {
            var r = new List<string>();
            foreach (CalendarProperty p in FindProperties("FREEBUSY")) r.AddRange(p.EscapedValue.Split(','));
            return r;
        }
    }
}

/// <summary>VALARM: shown only; the library never schedules or runs anything.</summary>
public sealed class CalendarAlarm : CalendarComponent
{
    internal CalendarAlarm(string name) : base(name) { }

    /// <summary>ACTION (AUDIO, DISPLAY, EMAIL).</summary>
    public string? Action => Text("ACTION");
    public string? Description => Text("DESCRIPTION");
    public string? Summary => Text("SUMMARY");
    /// <summary>TRIGGER as a duration (relative to the start, or to the end when RELATED=END), or null.</summary>
    public CalendarDuration? TriggerOffset
        => FindProperty("TRIGGER") is CalendarProperty p && !string.Equals(p.GetParameter("VALUE"), "DATE-TIME", StringComparison.OrdinalIgnoreCase)
            ? CalendarDuration.Parse(p.Value) : null;
    /// <summary>TRIGGER as an absolute time (VALUE=DATE-TIME), or null.</summary>
    public CalendarDateTime? TriggerTime
        => FindProperty("TRIGGER") is CalendarProperty p && string.Equals(p.GetParameter("VALUE"), "DATE-TIME", StringComparison.OrdinalIgnoreCase)
            ? ParseDateTime(p) : null;
    /// <summary>True when the trigger is relative to the end (RELATED=END).</summary>
    public bool TriggerRelatedToEnd => string.Equals(FindProperty("TRIGGER")?.GetParameter("RELATED"), "END", StringComparison.OrdinalIgnoreCase);
    public int? Repeat => Integer("REPEAT");
}

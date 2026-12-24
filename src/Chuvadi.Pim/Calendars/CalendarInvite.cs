using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Calendars;

/// <summary>
/// A meeting the app organises (0.3.0, D-529 W1): everything <see cref="CalendarInviteWriter"/> and
/// <see cref="CalendarFileWriter"/> write for one VEVENT and its changed occurrences. Mutable; the writers never
/// change it, and never change a value in it: what cannot be written as given is refused
/// (<see cref="PimWriteException"/>).
/// <para>Room for later layers (a meeting platform): <see cref="Conferences"/> (RFC 7986 CONFERENCE),
/// <see cref="Description"/>, <see cref="Location"/>, <see cref="Url"/> and <see cref="AdditionalProperties"/> take
/// join links, dial-ins and any X- property without a change to this model.</para>
/// </summary>
public sealed class CalendarInvite
{
    public CalendarInvite(string uid)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("A UID is needed (RFC 5545).", nameof(uid));
        Uid = uid;
    }

    /// <summary>UID: the same for every message about this meeting.</summary>
    public string Uid { get; set; }
    /// <summary>SEQUENCE, set by the app (D-529 Q-F2): raise it for a reschedule or a cancel; the writers check it when given the previous version.</summary>
    public int Sequence { get; set; }
    /// <summary>DTSTART.</summary>
    public CalendarDateTime? Start { get; set; }
    /// <summary>DTEND (not with <see cref="Duration"/>).</summary>
    public CalendarDateTime? End { get; set; }
    /// <summary>DURATION (not with <see cref="End"/>).</summary>
    public CalendarDuration? Duration { get; set; }
    /// <summary>For a changed occurrence (an item in <see cref="Overrides"/>): RECURRENCE-ID, the occurrence's start as the series gives it.</summary>
    public CalendarDateTime? RecurrenceId { get; set; }

    public string? Summary { get; set; }
    public string? Description { get; set; }
    public string? Location { get; set; }
    /// <summary>URL (a URI, written as given).</summary>
    public string? Url { get; set; }
    /// <summary>STATUS: TENTATIVE, CONFIRMED or CANCELLED (written as given; a REQUEST allows only the first two).</summary>
    public string? Status { get; set; }
    /// <summary>TRANSP: OPAQUE or TRANSPARENT.</summary>
    public string? Transparency { get; set; }
    /// <summary>CLASS: PUBLIC, PRIVATE or CONFIDENTIAL.</summary>
    public string? Classification { get; set; }
    /// <summary>PRIORITY 0–9.</summary>
    public int? Priority { get; set; }
    public IList<string> Categories { get; } = new List<string>();

    public InviteAddress? Organizer { get; set; }
    public IList<InviteAttendee> Attendees { get; } = new List<InviteAttendee>();

    /// <summary>RRULEs (normally one); see <see cref="RecurrenceRule.FromText"/> and <see cref="RecurrenceRuleBuilder"/>.</summary>
    public IList<RecurrenceRule> Rules { get; } = new List<RecurrenceRule>();
    public IList<CalendarDateTime> ExtraDates { get; } = new List<CalendarDateTime>();
    public IList<CalendarDateTime> ExceptionDates { get; } = new List<CalendarDateTime>();

    /// <summary>Reminders (VALARM, W9). Never written in a CANCEL (RFC 5546 §3.2.5).</summary>
    public IList<InviteAlarm> Alarms { get; } = new List<InviteAlarm>();
    /// <summary>RFC 7986 CONFERENCE entries: join links and dial-ins (W8).</summary>
    public IList<InviteConference> Conferences { get; } = new List<InviteConference>();
    /// <summary>Any other property, written as given after a syntax check (X- properties, properties this model does not name).</summary>
    public IList<InviteProperty> AdditionalProperties { get; } = new List<InviteProperty>();
    /// <summary>Sub-components other than the typed alarms, written as given (from <see cref="FromEvent"/>: alarms and X- components exactly as received).</summary>
    public IList<InviteComponent> AdditionalComponents { get; } = new List<InviteComponent>();

    /// <summary>Changed occurrences: each with <see cref="RecurrenceId"/> set and the same UID; written with the series.</summary>
    public IList<CalendarInvite> Overrides { get; } = new List<CalendarInvite>();

    /// <summary>
    /// VTIMEZONEs given by the app (D-529 Q-F4), by TZID: a whole "BEGIN:VTIMEZONE … END:VTIMEZONE" text, written as
    /// given. A TZID used without one here gets a VTIMEZONE built from the system's zone data.
    /// </summary>
    public IDictionary<string, string> TimeZoneDefinitions { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// An invite from one held or received (to start an update). Every property this model names is copied when it has
    /// no parameter the model cannot carry; every other property, and every sub-component (alarms included), goes into
    /// <see cref="AdditionalProperties"/> / <see cref="AdditionalComponents"/> exactly as read, so nothing is dropped.
    /// Changed occurrences come along in <see cref="Overrides"/>, and the calendar's VTIMEZONEs in
    /// <see cref="TimeZoneDefinitions"/>. DTSTAMP is not carried: it is the time each message is made
    /// (RFC 5545 §3.8.7.2), which the writer takes from <see cref="CalendarInviteOptions.Timestamp"/>. The calendar's
    /// own properties (X-WR-CALNAME, CALSCALE, other lines outside the event) are not the event's: to write them again,
    /// add them to <see cref="CalendarInviteOptions.CalendarProperties"/> with <see cref="InviteProperty.From"/>.
    /// Typed fields are written in this library's order and spelling (the values are the same); what stays in the raw
    /// slots is written exactly as read.
    /// </summary>
    public static CalendarInvite FromEvent(CalendarEvent e)
    {
        if (e is null) throw new ArgumentNullException(nameof(e));
        CalendarInvite inv = Copy(e);
        foreach (CalendarItem ov in e.Overrides)
            if (ov is CalendarEvent oe) inv.Overrides.Add(Copy(oe));
        if (e.Owner is CalendarObject cal)
            foreach (CalendarTimeZone tz in cal.TimeZones)
                if (tz.TimeZoneId is string id && !inv.TimeZoneDefinitions.ContainsKey(id))
                    inv.TimeZoneDefinitions[id] = InviteComponent.FromComponent(tz).ToText();
        return inv;
    }

    private static CalendarInvite Copy(CalendarEvent e)
    {
        var inv = new CalendarInvite(e.Uid ?? throw new ArgumentException("The event has no UID.", nameof(e)));
        foreach (CalendarProperty p in e.Properties)
        {
            string n = p.Name.ToUpperInvariant();
            bool bare = p.Parameters.Count == 0;
            bool done = n switch
            {
                "UID" => true,
                "DTSTAMP" => true, // the time of each message: the writer sets it from CalendarInviteOptions.Timestamp
                "SEQUENCE" when bare && int.TryParse(p.EscapedValue.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int seq) => Set(() => inv.Sequence = seq),
                "DTSTART" when e.Start is CalendarDateTime s && OnlyDateParams(p) => Set(() => inv.Start = s),
                "DTEND" when e.EndValue is CalendarDateTime en && OnlyDateParams(p) => Set(() => inv.End = en),
                "DURATION" when bare && CalendarDuration.Parse(p.Value) is CalendarDuration d => Set(() => inv.Duration = d),
                "RECURRENCE-ID" when OnlyDateParams(p) && e.RecurrenceId is CalendarDateTime rid => Set(() => inv.RecurrenceId = rid),
                "SUMMARY" when bare => Set(() => inv.Summary = p.Value),
                "DESCRIPTION" when bare => Set(() => inv.Description = p.Value),
                "LOCATION" when bare => Set(() => inv.Location = p.Value),
                "URL" when bare => Set(() => inv.Url = p.Value),
                "STATUS" when bare => Set(() => inv.Status = p.Value),
                "TRANSP" when bare => Set(() => inv.Transparency = p.Value),
                "CLASS" when bare => Set(() => inv.Classification = p.Value),
                "PRIORITY" when bare && int.TryParse(p.EscapedValue.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int pr) => Set(() => inv.Priority = pr),
                "ORGANIZER" => Set(() => inv.Organizer = InviteAddress.FromProperty(p)),
                "ATTENDEE" => Set(() => inv.Attendees.Add(InviteAttendee.FromProperty(p))),
                "RDATE" when Dates(p, inv.ExtraDates) => true,
                "EXDATE" when Dates(p, inv.ExceptionDates) => true,
                "RRULE" when bare && RecurrenceRule.Parse(p.EscapedValue, null) is { IsValid: true, IsSupported: true } r && r.IgnoredList.Count == 0 => Set(() => inv.Rules.Add(r)),
                _ => false,
            };
            if (!done) inv.AdditionalProperties.Add(InviteProperty.FromProperty(p));
        }
        foreach (CalendarComponent c in e.Components) inv.AdditionalComponents.Add(InviteComponent.FromComponent(c));
        return inv;

        static bool Set(Action a) { a(); return true; }
    }

    /// <summary>RDATE / EXDATE of dates or date-times only (no PERIOD, no other parameter): every value, or none (then the line stays raw).</summary>
    private static bool Dates(CalendarProperty p, IList<CalendarDateTime> into)
    {
        if (!OnlyDateParams(p)) return false;
        string? tzid = null;
        bool dateOnly = false;
        foreach (CalendarParameter a in p.Parameters)
        {
            if (a.Name.Equals("TZID", StringComparison.OrdinalIgnoreCase)) { if (a.Values.Count != 1) return false; tzid = a.Values[0]; }
            else dateOnly = a.Values[0].Equals("DATE", StringComparison.OrdinalIgnoreCase);
        }
        if (p.EscapedValue.IndexOf(',') >= 0) return false; // several dates on one line: kept raw, so the line is written as read
        var found = new List<CalendarDateTime>();
        foreach (string piece in p.EscapedValue.Split(','))
        {
            if (!CalendarDateTime.TryParse(piece, tzid, dateOnly, out CalendarDateTime v) || v.Raw != piece.Trim() || piece != piece.Trim()) return false;
            if (dateOnly != v.IsDate) return false;
            found.Add(v);
        }
        foreach (CalendarDateTime v in found) into.Add(v);
        return true;
    }

    /// <summary>Only TZID or VALUE=DATE / VALUE=DATE-TIME: the typed value carries everything.</summary>
    private static bool OnlyDateParams(CalendarProperty p)
    {
        foreach (CalendarParameter a in p.Parameters)
        {
            string n = a.Name.ToUpperInvariant();
            if (n == "TZID") continue;
            if (n == "VALUE" && a.Values.Count == 1 && (a.Values[0].Equals("DATE", StringComparison.OrdinalIgnoreCase) || a.Values[0].Equals("DATE-TIME", StringComparison.OrdinalIgnoreCase))) continue;
            return false;
        }
        return true;
    }
}

/// <summary>A calendar user (ORGANIZER): the address ("mailto:" optional; written as mailto:) and the optional parameters.</summary>
public class InviteAddress
{
    public InviteAddress(string address) { Address = address ?? throw new ArgumentNullException(nameof(address)); }

    /// <summary>The address; a value with no URI scheme is written as "mailto:" + it (as the REPLY writer does, D-436).</summary>
    public string Address { get; set; }
    /// <summary>CN, the display name.</summary>
    public string? CommonName { get; set; }
    /// <summary>SENT-BY (an address), for someone sending on the user's behalf.</summary>
    public string? SentBy { get; set; }
    /// <summary>Other parameters, written as given (X- parameters, LANGUAGE, DIR …).</summary>
    public IList<InviteParameter> AdditionalParameters { get; } = new List<InviteParameter>();

    internal static InviteAddress FromProperty(CalendarProperty p)
    {
        var a = new InviteAddress(p.Value);
        Fill(a, p);
        return a;
    }

    internal static void Fill(InviteAddress a, CalendarProperty p)
    {
        foreach (CalendarParameter x in p.Parameters)
        {
            string n = x.Name.ToUpperInvariant();
            string one = string.Join(",", x.Values);
            if (n == "CN" && x.Values.Count == 1) a.CommonName = one;
            else if (n == "SENT-BY" && x.Values.Count == 1) a.SentBy = one;
            else if (a is InviteAttendee at && at.Take(n, x)) { }
            else a.AdditionalParameters.Add(new InviteParameter(x.Name, x.Values));
        }
    }
}

/// <summary>An ATTENDEE: the address and its RFC 5545 parameters (written as the app sets them, D-529 Q-F3).</summary>
public sealed class InviteAttendee : InviteAddress
{
    public InviteAttendee(string address) : base(address) { }

    /// <summary>ROLE: CHAIR, REQ-PARTICIPANT, OPT-PARTICIPANT, NON-PARTICIPANT.</summary>
    public string? Role { get; set; }
    /// <summary>PARTSTAT: NEEDS-ACTION, ACCEPTED, DECLINED, TENTATIVE, DELEGATED.</summary>
    public string? ParticipationStatus { get; set; }
    /// <summary>RSVP=TRUE / FALSE, or null for none.</summary>
    public bool? Rsvp { get; set; }
    /// <summary>CUTYPE: INDIVIDUAL, GROUP, RESOURCE, ROOM, UNKNOWN.</summary>
    public string? CalendarUserType { get; set; }
    public IList<string> DelegatedTo { get; } = new List<string>();
    public IList<string> DelegatedFrom { get; } = new List<string>();
    public IList<string> MemberOf { get; } = new List<string>();

    /// <summary>
    /// The attendee as read, for an exact echo (DECLINECOUNTER, D-614 PIM-4): the received line itself (name, every
    /// parameter in its order and quoting, the value's spelling) is written; the typed fields are for the checks only.
    /// </summary>
    internal static InviteAttendee AsRead(CalendarProperty p, string echoedLine)
    {
        var a = new InviteAttendee(p.Value) { EchoedLine = echoedLine };
        foreach (CalendarParameter x in p.Parameters) a.AdditionalParameters.Add(new InviteParameter(x.Name, x.Values));
        return a;
    }

    /// <summary>The received line, written exactly as read (set only by <see cref="AsRead"/>).</summary>
    internal string? EchoedLine { get; private set; }

    internal static new InviteAttendee FromProperty(CalendarProperty p)
    {
        var a = new InviteAttendee(p.Value);
        Fill(a, p);
        return a;
    }

    internal bool Take(string name, CalendarParameter x)
    {
        string one = string.Join(",", x.Values);
        switch (name)
        {
            case "ROLE" when x.Values.Count == 1: Role = one; return true;
            case "PARTSTAT" when x.Values.Count == 1: ParticipationStatus = one; return true;
            case "CUTYPE" when x.Values.Count == 1: CalendarUserType = one; return true;
            case "RSVP" when x.Values.Count == 1 && (one == "TRUE" || one == "FALSE"):
                Rsvp = one == "TRUE"; return true; // another spelling ("true") stays an additional parameter, written as read
            case "DELEGATED-TO": foreach (string v in x.Values) DelegatedTo.Add(v); return true;
            case "DELEGATED-FROM": foreach (string v in x.Values) DelegatedFrom.Add(v); return true;
            case "MEMBER": foreach (string v in x.Values) MemberOf.Add(v); return true;
            default: return false;
        }
    }
}

/// <summary>A parameter written as given: its name and values (quoted and RFC 6868-escaped by the writer when needed).</summary>
public sealed class InviteParameter
{
    public InviteParameter(string name, IEnumerable<string> values)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Values = new List<string>(values ?? throw new ArgumentNullException(nameof(values)));
    }

    public InviteParameter(string name, string value) : this(name, new[] { value }) { }

    public string Name { get; }
    public IList<string> Values { get; }
}

/// <summary>
/// A property written as given (W8): name, parameters and the value text exactly as it goes on the line. Use
/// <see cref="Text"/> for a TEXT value the writer should escape.
/// </summary>
public sealed class InviteProperty
{
    public InviteProperty(string name, string value)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Value = value ?? throw new ArgumentNullException(nameof(value));
    }

    public string Name { get; }
    /// <summary>The value as it is written on the line (already escaped where its type needs it).</summary>
    public string Value { get; }
    public IList<InviteParameter> Parameters { get; } = new List<InviteParameter>();

    /// <summary>A TEXT property: <paramref name="text"/> is escaped as RFC 5545 §3.3.11 says.</summary>
    public static InviteProperty Text(string name, string text)
    {
        foreach (char c in text ?? throw new ArgumentNullException(nameof(text)))
            if ((c < 0x20 && c != '\r' && c != '\n' && c != '\t') || c == 0x7F) throw new ArgumentException("TEXT cannot hold a control character.", nameof(text));
        if (IcsLines.Unwritable(text, "The text", name) is PimWriteException ex) throw new ArgumentException(ex.Message, nameof(text));
        return new InviteProperty(name, TextCodec.Escape(text, Dialect.ICalendar));
    }

    /// <summary>A property exactly as read (name, parameters in order, value as on the line): for example a calendar-level X-WR-CALNAME for <see cref="CalendarInviteOptions.CalendarProperties"/>.</summary>
    public static InviteProperty From(CalendarProperty property)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        return FromProperty(property);
    }

    internal static InviteProperty FromProperty(CalendarProperty p)
    {
        var r = new InviteProperty(p.Name, p.EscapedValue);
        foreach (CalendarParameter x in p.Parameters) r.Parameters.Add(new InviteParameter(x.Name, x.Values));
        return r;
    }
}

/// <summary>A sub-component written as given (an alarm or an X- component received in an invite).</summary>
public sealed class InviteComponent
{
    public InviteComponent(string name) { Name = name ?? throw new ArgumentNullException(nameof(name)); }

    public string Name { get; }
    public IList<InviteProperty> Properties { get; } = new List<InviteProperty>();
    public IList<InviteComponent> Components { get; } = new List<InviteComponent>();

    internal static InviteComponent FromComponent(CalendarComponent c)
    {
        var r = new InviteComponent(c.Name);
        foreach (CalendarProperty p in c.Properties) r.Properties.Add(InviteProperty.FromProperty(p));
        foreach (CalendarComponent s in c.Components) r.Components.Add(FromComponent(s));
        return r;
    }

    internal string ToText()
    {
        var lines = new List<string>();
        IcsLines.Component(lines, this);
        return string.Join("\r\n", lines) + "\r\n";
    }
}

/// <summary>What a reminder does (RFC 5545 §3.8.6.1).</summary>
public enum InviteAlarmAction { Display, Audio }

/// <summary>A reminder (VALARM, W9): a TRIGGER relative to the start (or end), or at a UTC time.</summary>
public sealed class InviteAlarm
{
    /// <summary>A reminder <paramref name="before"/> the start (a positive span means before).</summary>
    public static InviteAlarm Before(TimeSpan before, InviteAlarmAction action = InviteAlarmAction.Display, string? description = null)
        => new() { Action = action, Offset = before.Negate(), Description = description };

    public InviteAlarmAction Action { get; set; } = InviteAlarmAction.Display;
    /// <summary>TRIGGER as an offset (negative: before). Not with <see cref="AtUtc"/>.</summary>
    public TimeSpan? Offset { get; set; }
    /// <summary>The offset is from the end (RELATED=END), not the start.</summary>
    public bool RelatedToEnd { get; set; }
    /// <summary>TRIGGER at a UTC date-time (VALUE=DATE-TIME). Not with <see cref="Offset"/>.</summary>
    public DateTime? AtUtc { get; set; }
    /// <summary>DESCRIPTION, which a DISPLAY alarm requires (RFC 5545); the event's SUMMARY is written when this is null.</summary>
    public string? Description { get; set; }
}

/// <summary>An RFC 7986 CONFERENCE entry (W8): how to join, written with VALUE=URI.</summary>
public sealed class InviteConference
{
    public InviteConference(string uri) { Uri = uri ?? throw new ArgumentNullException(nameof(uri)); }

    /// <summary>The URI ("https:…", "tel:…", "sip:…"); it must have a scheme.</summary>
    public string Uri { get; set; }
    /// <summary>FEATURE values: AUDIO, CHAT, FEED, MODERATOR, PHONE, SCREEN, VIDEO, or an x-name.</summary>
    public IList<string> Features { get; } = new List<string>();
    /// <summary>LABEL, shown to the user.</summary>
    public string? Label { get; set; }
    /// <summary>LANGUAGE of the label.</summary>
    public string? Language { get; set; }
}

/// <summary>A comparison of two versions of an invite (D-529 W3, W4).</summary>
public sealed class InviteComparison
{
    internal InviteComparison(IReadOnlyList<string> significant, int minimumSequence)
    {
        SignificantChanges = significant;
        MinimumSequence = minimumSequence;
    }

    /// <summary>
    /// The properties whose change needs a higher SEQUENCE (RFC 5546 §2.1.4: DTSTART, DTEND, DURATION, RRULE, RDATE,
    /// EXDATE, STATUS), of the series or of a changed occurrence (then "RECURRENCE-ID 20270105T090000Z: DTSTART").
    /// </summary>
    public IReadOnlyList<string> SignificantChanges { get; }
    /// <summary>The lowest SEQUENCE the updated version may carry: the previous one, plus 1 when there is a significant change.</summary>
    public int MinimumSequence { get; }
}

/// <summary>Helpers for updates (D-529 W3, W4). Nothing here is applied by the writers on their own.</summary>
public static class InviteChanges
{
    /// <summary>The significant changes between <paramref name="previous"/> and <paramref name="updated"/>, compared as written.</summary>
    public static InviteComparison Compare(CalendarInvite previous, CalendarInvite updated)
    {
        if (previous is null) throw new ArgumentNullException(nameof(previous));
        if (updated is null) throw new ArgumentNullException(nameof(updated));
        var r = new List<string>();
        Diff(previous, updated, "", r);
        var before = new Dictionary<string, CalendarInvite>(StringComparer.Ordinal);
        foreach (CalendarInvite o in previous.Overrides) if (o.RecurrenceId is CalendarDateTime id) before[Key(id)] = o;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (CalendarInvite o in updated.Overrides)
        {
            if (o.RecurrenceId is not CalendarDateTime id) continue;
            string k = Key(id);
            seen.Add(k);
            if (before.TryGetValue(k, out CalendarInvite? b)) Diff(b, o, "RECURRENCE-ID " + id.Raw + ": ", r);
            else r.Add("RECURRENCE-ID " + id.Raw + ": added");
        }
        foreach (KeyValuePair<string, CalendarInvite> kv in before)
            if (!seen.Contains(kv.Key)) r.Add("RECURRENCE-ID " + kv.Value.RecurrenceId!.Value.Raw + ": removed");
        return new InviteComparison(r, previous.Sequence + (r.Count > 0 ? 1 : 0));
    }

    /// <summary>
    /// Sets every attendee other than the organiser to PARTSTAT=NEEDS-ACTION and RSVP=TRUE, for the app to call after a
    /// reschedule when it wants answers again (D-529 Q-F3). The series and every changed occurrence.
    /// </summary>
    public static void ResetAnswers(CalendarInvite invite)
    {
        if (invite is null) throw new ArgumentNullException(nameof(invite));
        Reset(invite);
        foreach (CalendarInvite o in invite.Overrides) Reset(o);

        static void Reset(CalendarInvite i)
        {
            string? org = i.Organizer is InviteAddress o ? IcsLines.Bare(o.Address) : null;
            foreach (InviteAttendee a in i.Attendees)
            {
                if (org is not null && string.Equals(IcsLines.Bare(a.Address), org, StringComparison.OrdinalIgnoreCase)) continue;
                a.ParticipationStatus = "NEEDS-ACTION";
                a.Rsvp = true;
            }
        }
    }

    private static string Key(CalendarDateTime v) => v.Kind + "|" + v.TimeZoneId + "|" + v.Raw;

    private static void Diff(CalendarInvite a, CalendarInvite b, string prefix, List<string> r)
    {
        if (Text(a.Start) != Text(b.Start)) r.Add(prefix + "DTSTART");
        if (Text(a.End) != Text(b.End)) r.Add(prefix + "DTEND");
        if (a.Duration?.Raw != b.Duration?.Raw) r.Add(prefix + "DURATION");
        if (List(a.Rules, x => x.Raw) != List(b.Rules, x => x.Raw)) r.Add(prefix + "RRULE");
        if (List(a.ExtraDates, Text) != List(b.ExtraDates, Text)) r.Add(prefix + "RDATE");
        if (List(a.ExceptionDates, Text) != List(b.ExceptionDates, Text)) r.Add(prefix + "EXDATE");
        if (a.Status != b.Status) r.Add(prefix + "STATUS");
        foreach (string name in new[] { "RRULE", "RDATE", "EXDATE", "EXRULE", "DTSTART", "DTEND", "DURATION", "STATUS" })
            if (Raw(a, name) != Raw(b, name) && !r.Contains(prefix + name)) r.Add(prefix + name);
    }

    /// <summary>The raw-slot lines of one name, compared as written (a received PERIOD RDATE, a DTSTART with an X- parameter …).</summary>
    private static string Raw(CalendarInvite i, string name)
    {
        var parts = new List<string>();
        foreach (InviteProperty p in i.AdditionalProperties)
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) parts.Add(IcsLines.Property(p));
        parts.Sort(StringComparer.Ordinal);
        return string.Join("\n", parts);
    }

    private static string Text(CalendarDateTime? v) => v is CalendarDateTime x ? x.Kind + "|" + x.TimeZoneId + "|" + x.Raw : "";
    private static string Text(CalendarDateTime v) => v.Kind + "|" + v.TimeZoneId + "|" + v.Raw;
    private static string List<T>(IList<T> items, Func<T, string> f)
    {
        var parts = new List<string>();
        foreach (T i in items) parts.Add(f(i));
        parts.Sort(StringComparer.Ordinal);
        return string.Join("\n", parts);
    }
}

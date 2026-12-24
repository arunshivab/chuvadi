using System;
using System.Collections.Generic;
using System.Globalization;

namespace Chuvadi.Pim.Calendars;

/// <summary>The METHOD of a scheduling message (RFC 5546 §1.4).</summary>
public enum SchedulingMethod
{
    /// <summary>REQUEST: a new or updated invitation.</summary>
    Request,
    /// <summary>CANCEL: the event (or one occurrence of it) is cancelled, for everyone or for the attendees it names.</summary>
    Cancel,
    /// <summary>REPLY: an attendee's answer, sent to the organiser.</summary>
    Reply,
    /// <summary>Any other METHOD (an X- method, or one this library does not know): shown, not acted on.</summary>
    Other,
    /// <summary>PUBLISH: the organiser posts an event; no replies are expected (RFC 5546 §3.2.1). New in 0.3.0; 0.2.0 read it as Other.</summary>
    Publish,
    /// <summary>ADD: the organiser adds instances to an existing recurring event (§3.2.4). New in 0.3.0.</summary>
    Add,
    /// <summary>REFRESH: an attendee asks the organiser for the latest version (§3.2.6). New in 0.3.0.</summary>
    Refresh,
    /// <summary>COUNTER: an attendee proposes a change, such as a new time; see <see cref="SchedulingItem.Proposal"/> (§3.2.7). New in 0.3.0.</summary>
    Counter,
    /// <summary>DECLINECOUNTER: the organiser turns down an attendee's COUNTER (§3.2.8). New in 0.3.0.</summary>
    DeclineCounter,
}

/// <summary>How a scheduling item compares with the version the app already holds (RFC 5546 §2.1.5).</summary>
public enum SchedulingOrder
{
    /// <summary>The message is newer: apply it.</summary>
    Newer,
    /// <summary>The same version (equal SEQUENCE and DTSTAMP, or a DTSTAMP missing on either side with an equal SEQUENCE).</summary>
    Same,
    /// <summary>The message is older: RFC 5546 says to ignore it.</summary>
    Older,
}

/// <summary>An attendee's PARTSTAT (RFC 5545 §3.2.12).</summary>
public enum ParticipationStatus
{
    NeedsAction,
    Accepted,
    Declined,
    Tentative,
    Delegated,
    /// <summary>Any other value (COMPLETED, IN-PROCESS for to-dos, X- values), or no PARTSTAT where one was expected; see <see cref="SchedulingResponse.StatusText"/>.</summary>
    Other,
}

/// <summary>
/// What a calendar received in a mail (iMIP) means as a scheduling message (RFC 5546): its METHOD, and for each event
/// or to-do the UID, SEQUENCE, RECURRENCE-ID and, for a REPLY, the attendee's answer. It only describes the message:
/// the library keeps no calendar store, so the app decides what to do with it.
/// </summary>
public sealed class SchedulingMessage
{
    private SchedulingMessage(CalendarObject calendar, SchedulingMethod method, string methodText,
        IReadOnlyList<SchedulingItem> items, IReadOnlyList<PimWarning> problems)
    {
        Calendar = calendar;
        Method = method;
        MethodText = methodText;
        Items = items;
        Problems = problems;
    }

    /// <summary>The calendar the message was read from.</summary>
    public CalendarObject Calendar { get; }
    public SchedulingMethod Method { get; }
    /// <summary>METHOD exactly as written.</summary>
    public string MethodText { get; }
    /// <summary>One per VEVENT and VTODO, in file order. A series and its changed occurrences each have one.</summary>
    public IReadOnlyList<SchedulingItem> Items { get; }
    /// <summary>
    /// Where the message breaks RFC 5546 §3.2 for its METHOD (a REQUEST with no ORGANIZER, a REPLY with two
    /// ATTENDEEs …), as <see cref="PimWarningCode.SchedulingProblem"/> warnings with the line of the component. Never thrown.
    /// </summary>
    public IReadOnlyList<PimWarning> Problems { get; }

    /// <summary>The calendar as a scheduling message, or null when it has no METHOD (a plain calendar file).</summary>
    public static SchedulingMessage? From(CalendarObject calendar)
    {
        if (calendar is null) throw new ArgumentNullException(nameof(calendar));
        if (calendar.Method is not string text) return null;
        SchedulingMethod method = MethodOf(text);
        var problems = new List<PimWarning>();
        void Problem(int line, string message) => problems.Add(new PimWarning(PimWarningCode.SchedulingProblem, line, message));

        if (method != SchedulingMethod.Other)
        {
            if (calendar.FindProperty("PRODID") is null) Problem(calendar.LineNumber, "The calendar has no PRODID (RFC 5545 requires one).");
            if (calendar.Version?.Trim() != "2.0") Problem(calendar.LineNumber, "VERSION is not 2.0, so this is not an iCalendar (RFC 5545) scheduling message.");
        }

        var items = new List<SchedulingItem>();
        foreach (CalendarComponent c in calendar.Components)
        {
            if (c is CalendarJournal or CalendarFreeBusy)
            {
                // D-507: shown, not hidden. The component is still in Calendar; this message has no item for it.
                Problem(c.LineNumber, $"{c.Name.Trim().ToUpperInvariant()} is not described as a scheduling item (only VEVENT and VTODO are); it is kept in the calendar.");
                continue;
            }
            if (c is not (CalendarEvent or CalendarToDo)) continue;
            var item = (CalendarItem)c;
            var own = new List<string>();
            items.Add(new SchedulingItem(item, method, own));
            foreach (string m in own) Problem(item.LineNumber, m);
            if (method != SchedulingMethod.Other) Check(item, method, Problem);
        }
        if (items.Count == 0 && method != SchedulingMethod.Other)
            Problem(calendar.LineNumber, $"METHOD:{text.Trim()} with no VEVENT or VTODO.");
        return new SchedulingMessage(calendar, method, text, items, problems);
    }

    /// <summary>METHOD as a <see cref="SchedulingMethod"/> (case and surrounding spaces ignored; <see cref="MethodText"/> keeps it as written).</summary>
    internal static SchedulingMethod MethodOf(string text) => text.Trim().ToUpperInvariant() switch
    {
        "REQUEST" => SchedulingMethod.Request,
        "CANCEL" => SchedulingMethod.Cancel,
        "REPLY" => SchedulingMethod.Reply,
        "PUBLISH" => SchedulingMethod.Publish,
        "ADD" => SchedulingMethod.Add,
        "REFRESH" => SchedulingMethod.Refresh,
        "COUNTER" => SchedulingMethod.Counter,
        "DECLINECOUNTER" => SchedulingMethod.DeclineCounter,
        _ => SchedulingMethod.Other,
    };

    /// <summary>One method's restriction table: what a VEVENT or VTODO must carry, and what it must not.</summary>
    internal sealed record MethodRule(string[] Required, string[] Forbidden, bool SequenceAboveZero = false);

    private static readonly string[] RefreshEventForbidden = { "ATTACH", "CATEGORIES", "CLASS", "CONTACT", "CREATED", "DESCRIPTION", "DTEND", "DTSTART",
        "DURATION", "EXDATE", "GEO", "LAST-MODIFIED", "LOCATION", "PRIORITY", "RDATE", "RELATED-TO", "REQUEST-STATUS", "RESOURCES", "RRULE", "SEQUENCE",
        "STATUS", "SUMMARY", "TRANSP", "URL", "VALARM" };
    private static readonly string[] RefreshToDoForbidden = { "ATTACH", "CATEGORIES", "CLASS", "COMMENT", "COMPLETED", "CONTACT", "CREATED", "DESCRIPTION",
        "DTSTART", "DUE", "DURATION", "EXDATE", "GEO", "LAST-MODIFIED", "LOCATION", "ORGANIZER", "PERCENT-COMPLETE", "PRIORITY", "RDATE", "RELATED-TO",
        "REQUEST-STATUS", "RESOURCES", "RRULE", "SEQUENCE", "STATUS", "URL", "VALARM" };
    private static readonly string[] AddForbidden = { "EXDATE", "RDATE", "RECURRENCE-ID", "REQUEST-STATUS", "RRULE" };

    /// <summary>
    /// RFC 5546 restriction tables for the methods added in 0.3.0: §3.2 for VEVENT (key false) and §3.4 for VTODO (key
    /// true). Required: presence 1 or 1+ (ATTENDEE may repeat; the others once). Forbidden: presence 0 (properties, and
    /// the VALARM component where the table lists it).
    /// </summary>
    internal static readonly Dictionary<(SchedulingMethod Method, bool ToDo), MethodRule> Rules = new()
    {
        [(SchedulingMethod.Publish, false)] = new(new[] { "DTSTAMP", "DTSTART", "ORGANIZER", "SUMMARY", "UID" }, new[] { "ATTENDEE", "REQUEST-STATUS" }),
        [(SchedulingMethod.Add, false)] = new(new[] { "DTSTAMP", "DTSTART", "ORGANIZER", "SEQUENCE", "SUMMARY", "UID" }, AddForbidden, SequenceAboveZero: true),
        [(SchedulingMethod.Refresh, false)] = new(new[] { "ATTENDEE", "DTSTAMP", "ORGANIZER", "UID" }, RefreshEventForbidden),
        [(SchedulingMethod.Counter, false)] = new(new[] { "DTSTAMP", "DTSTART", "ORGANIZER", "SEQUENCE", "SUMMARY", "UID" }, Array.Empty<string>()),
        [(SchedulingMethod.DeclineCounter, false)] = new(new[] { "ATTENDEE", "DTSTAMP", "ORGANIZER", "SEQUENCE", "UID" }, new[] { "VALARM" }),
        [(SchedulingMethod.Publish, true)] = new(new[] { "DTSTAMP", "DTSTART", "ORGANIZER", "PRIORITY", "SUMMARY", "UID" }, new[] { "ATTENDEE", "REQUEST-STATUS" }),
        [(SchedulingMethod.Add, true)] = new(new[] { "DTSTAMP", "ORGANIZER", "PRIORITY", "SEQUENCE", "SUMMARY", "UID" }, AddForbidden, SequenceAboveZero: true),
        [(SchedulingMethod.Refresh, true)] = new(new[] { "ATTENDEE", "DTSTAMP", "UID" }, RefreshToDoForbidden),
        [(SchedulingMethod.Counter, true)] = new(new[] { "ATTENDEE", "DTSTAMP", "ORGANIZER", "PRIORITY", "SUMMARY", "UID" }, Array.Empty<string>()),
        [(SchedulingMethod.DeclineCounter, true)] = new(new[] { "ATTENDEE", "DTSTAMP", "ORGANIZER", "SEQUENCE", "UID" }, new[] { "VALARM" }),
    };

    /// <summary>The required properties of RFC 5546 §3.2 (VEVENT) and §3.4 (VTODO).</summary>
    private static void Check(CalendarItem item, SchedulingMethod method, Action<int, string> problem)
    {
        string kind = item.Name.Trim().ToUpperInvariant();
        string methodName = method == SchedulingMethod.DeclineCounter ? "DECLINECOUNTER" : method.ToString().ToUpperInvariant();
        string article = methodName[0] is 'A' or 'E' or 'I' or 'O' or 'U' ? "an" : "a";
        void Need(string name)
        {
            int n = item.FindProperties(name).Count;
            if (n == 0) problem(item.LineNumber, $"{kind} in {article} {methodName} has no {name}.");
            else if (n > 1 && name != "ATTENDEE") problem(item.LineNumber, $"{kind} in {article} {methodName} has {n} {name} properties; RFC 5546 allows one.");
        }
        if (Rules.TryGetValue((method, item is CalendarToDo), out MethodRule? rule))
        {
            // 0.3.0: the whole table for the method (RFC 5546 §3.2 / §3.4).
            foreach (string name in rule.Required) Need(name);
            foreach (string name in rule.Forbidden)
            {
                int n = name == "VALARM" ? item.Alarms.Count : item.FindProperties(name).Count;
                if (n > 0) problem(item.LineNumber, $"{kind} in {article} {methodName} has {n} {name}{(name == "VALARM" ? "" : " propert" + (n == 1 ? "y" : "ies"))}; RFC 5546 says it has none (kept as read).");
            }
            if (rule.SequenceAboveZero && item.FindProperty("SEQUENCE") is CalendarProperty sq
                && int.TryParse(sq.EscapedValue.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int seq) && seq == 0)
                problem(item.LineNumber, $"{kind} in {article} {methodName} has SEQUENCE 0; RFC 5546 requires it to be greater than 0.");
            return;
        }
        Need("UID");
        Need("DTSTAMP");
        Need("ORGANIZER");
        int attendees = item.FindProperties("ATTENDEE").Count;
        switch (method)
        {

            case SchedulingMethod.Request:
                if (item is CalendarEvent) { Need("DTSTART"); }
                if (item.FindProperty("SUMMARY") is null) problem(item.LineNumber, $"{kind} in a REQUEST has no SUMMARY.");
                if (attendees == 0) problem(item.LineNumber, $"{kind} in a REQUEST has no ATTENDEE.");
                break;
            case SchedulingMethod.Reply:
                if (attendees == 0) problem(item.LineNumber, $"{kind} in a REPLY has no ATTENDEE: it does not say who answered.");
                else if (attendees > 1) problem(item.LineNumber, $"{kind} in a REPLY has {attendees} ATTENDEEs; RFC 5546 allows one (all are listed).");
                break;
            case SchedulingMethod.Cancel:
                if (item.FindProperty("SEQUENCE") is null) problem(item.LineNumber, $"{kind} in a CANCEL has no SEQUENCE.");
                break;
        }
    }
}

/// <summary>One VEVENT or VTODO of a scheduling message.</summary>
public sealed class SchedulingItem
{
    internal SchedulingItem(CalendarItem item, SchedulingMethod method, List<string> problems)
    {
        Item = item;
        Uid = item.Uid;
        if (item.FindProperty("SEQUENCE") is CalendarProperty seq)
        {
            SequenceText = seq.EscapedValue;
            if (int.TryParse(seq.EscapedValue.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n)) Sequence = n;
            else problems.Add($"SEQUENCE \"{seq.EscapedValue}\" is not a number; it is taken as 0.");
        }
        if (item.FindProperty("RECURRENCE-ID") is CalendarProperty rid)
        {
            RecurrenceId = CalendarComponent.ParseDateTime(rid);
            IsThisAndFuture = string.Equals(rid.GetParameter("RANGE")?.Trim(), "THISANDFUTURE", StringComparison.OrdinalIgnoreCase);
            if (RecurrenceId is null) problems.Add($"RECURRENCE-ID \"{rid.Value}\" cannot be read.");
        }
        IsSingleOccurrence = item.FindProperty("RECURRENCE-ID") is not null;
        Stamp = item.Stamp;
        var responses = new List<SchedulingResponse>();
        var cancelled = new List<CalendarAddress>();
        if (method == SchedulingMethod.Reply)
            foreach (CalendarAddress a in item.Attendees) responses.Add(new SchedulingResponse(a, item.Comments));
        else if (method == SchedulingMethod.Cancel)
            cancelled.AddRange(item.Attendees);
        Responses = responses;
        CancelledAttendees = cancelled;
        CancelsWholeSeries = method == SchedulingMethod.Cancel && !IsSingleOccurrence;
        Proposal = method == SchedulingMethod.Counter ? new SchedulingProposal(item) : null;
    }

    /// <summary>
    /// For a COUNTER: what the attendee proposes (0.3.0). Null for other methods. The library never applies it:
    /// the organiser's app decides, and answers with a new REQUEST or a DECLINECOUNTER (RFC 5546 §3.2.7).
    /// </summary>
    public SchedulingProposal? Proposal { get; }

    /// <summary>The VEVENT or VTODO as read.</summary>
    public CalendarItem Item { get; }
    public string? Uid { get; }
    /// <summary>SEQUENCE, or 0 when it is absent (RFC 5545 §3.8.7.4) or not a number (with a Problem).</summary>
    public int Sequence { get; }
    /// <summary>SEQUENCE as written, or null when absent.</summary>
    public string? SequenceText { get; }
    /// <summary>RECURRENCE-ID: the message is about one occurrence, the one starting there. Null for the whole item.</summary>
    public CalendarDateTime? RecurrenceId { get; }
    /// <summary>True when the item has a RECURRENCE-ID (even one that cannot be read).</summary>
    public bool IsSingleOccurrence { get; }
    /// <summary>RANGE=THISANDFUTURE on the RECURRENCE-ID: this and later occurrences. Shown; it is not expanded.</summary>
    public bool IsThisAndFuture { get; }
    /// <summary>DTSTAMP: when the organiser (or, for a REPLY, the attendee) made the message.</summary>
    public CalendarDateTime? Stamp { get; }
    /// <summary>For a REPLY: each ATTENDEE's answer (RFC 5546 expects exactly one). Empty for other methods.</summary>
    public IReadOnlyList<SchedulingResponse> Responses { get; }
    /// <summary>
    /// For a CANCEL: the attendees it names, as written. When it is sent to some attendees only, these are the ones
    /// removed; when the whole event is cancelled it usually names everyone. Compare with the list you hold. Empty for
    /// other methods.
    /// </summary>
    public IReadOnlyList<CalendarAddress> CancelledAttendees { get; }
    /// <summary>For a CANCEL with no RECURRENCE-ID: the whole series (or the single event) is cancelled.</summary>
    public bool CancelsWholeSeries { get; }

    /// <summary>
    /// Whether <paramref name="candidate"/> is newer than the version the app holds for the same UID (and RECURRENCE-ID),
    /// per RFC 5546 §2.1.5: a higher SEQUENCE is newer; with an equal SEQUENCE, the later DTSTAMP is newer. Pass 0 for
    /// <paramref name="knownSequence"/> when the held version had none. When either DTSTAMP is missing, equal SEQUENCEs
    /// are <see cref="SchedulingOrder.Same"/>. It only answers; it never changes anything.
    /// </summary>
    public static SchedulingOrder Compare(SchedulingItem candidate, int knownSequence, DateTimeOffset? knownStamp)
    {
        if (candidate is null) throw new ArgumentNullException(nameof(candidate));
        if (candidate.Sequence > knownSequence) return SchedulingOrder.Newer;
        if (candidate.Sequence < knownSequence) return SchedulingOrder.Older;
        if (knownStamp is not DateTimeOffset known || candidate.StampUtc is not DateTime stamp) return SchedulingOrder.Same;
        int c = stamp.CompareTo(known.UtcDateTime);
        return c > 0 ? SchedulingOrder.Newer : c < 0 ? SchedulingOrder.Older : SchedulingOrder.Same;
    }

    /// <summary>DTSTAMP as UTC (RFC 5545 requires UTC; a value without "Z" is taken as UTC too).</summary>
    internal DateTime? StampUtc => Stamp is CalendarDateTime s ? DateTime.SpecifyKind(s.Value, DateTimeKind.Utc) : null;
}

/// <summary>
/// What a COUNTER proposes (RFC 5546 §3.2.7), as written: the times, length, place and title the attendee sends back.
/// Compare it with the event you hold with <see cref="Changes"/>. New in 0.3.0.
/// </summary>
public sealed class SchedulingProposal
{
    /// <summary>The properties a proposal is compared on, in this order.</summary>
    internal static readonly string[] Compared = { "DTSTART", "DTEND", "DUE", "DURATION", "LOCATION", "SUMMARY", "DESCRIPTION" };

    internal SchedulingProposal(CalendarItem item)
    {
        Item = item;
        Start = item.Start;
        End = item.EndValue;
        Location = item.FindProperty("LOCATION")?.Value;
        Summary = item.FindProperty("SUMMARY")?.Value;
        Duration = item.FindProperty("DURATION") is CalendarProperty d ? CalendarDuration.Parse(d.Value) : null;
        Attendees = item.Attendees;
        Comment = item.Comments.Count == 0 ? null : string.Join("\n", item.Comments);
    }

    /// <summary>The COUNTER's VEVENT or VTODO as read.</summary>
    public CalendarItem Item { get; }
    /// <summary>The proposed DTSTART, as written.</summary>
    public CalendarDateTime? Start { get; }
    /// <summary>The proposed DTEND (or a to-do's DUE), as written.</summary>
    public CalendarDateTime? End { get; }
    /// <summary>The proposed DURATION, when the counter gives one instead of an end.</summary>
    public CalendarDuration? Duration { get; }
    /// <summary>The proposed LOCATION text.</summary>
    public string? Location { get; }
    /// <summary>The proposed SUMMARY text.</summary>
    public string? Summary { get; }
    /// <summary>The ATTENDEE lines of the counter, as written (the mail's sender says who sent it; that is the app's).</summary>
    public IReadOnlyList<CalendarAddress> Attendees { get; }
    /// <summary>The counter's COMMENT text (the attendee's note), several joined with a line break, or null.</summary>
    public string? Comment { get; }

    /// <summary>
    /// Every compared property (DTSTART, DTEND, DUE, DURATION, LOCATION, SUMMARY, DESCRIPTION) whose value or TZID
    /// differs between <paramref name="held"/> and the counter, compared exactly as written (no time zone is
    /// resolved and nothing is normalised: "10:00 Z" and "15:30 Asia/Kolkata" are reported as different). A property
    /// present on one side only is a change. Nothing is changed.
    /// </summary>
    public IReadOnlyList<SchedulingChange> Changes(CalendarItem held)
    {
        if (held is null) throw new ArgumentNullException(nameof(held));
        var r = new List<SchedulingChange>();
        foreach (string name in Compared)
        {
            CalendarProperty? a = held.FindProperty(name), b = Item.FindProperty(name);
            if (a is null && b is null) continue;
            if (a is not null && b is not null && a.EscapedValue == b.EscapedValue && a.GetParameter("TZID") == b.GetParameter("TZID")
                && a.GetParameter("VALUE") == b.GetParameter("VALUE")) continue;
            r.Add(new SchedulingChange(name, a, b));
        }
        return r;
    }
}

/// <summary>One property a COUNTER proposes to change: the held line and the proposed line, as read (either may be absent).</summary>
public sealed record SchedulingChange(string Name, CalendarProperty? Held, CalendarProperty? Proposed);

/// <summary>One attendee's answer in a REPLY.</summary>
public sealed class SchedulingResponse
{
    internal SchedulingResponse(CalendarAddress attendee, IReadOnlyList<string> comments)
    {
        Attendee = attendee;
        StatusText = attendee.ParticipationStatus;
        Status = (StatusText?.Trim().ToUpperInvariant()) switch
        {
            "NEEDS-ACTION" => ParticipationStatus.NeedsAction,
            "ACCEPTED" => ParticipationStatus.Accepted,
            "DECLINED" => ParticipationStatus.Declined,
            "TENTATIVE" => ParticipationStatus.Tentative,
            "DELEGATED" => ParticipationStatus.Delegated,
            _ => ParticipationStatus.Other,
        };
        Comment = comments.Count == 0 ? null : string.Join("\n", comments);
    }

    /// <summary>The ATTENDEE as read: address, CN and every parameter.</summary>
    public CalendarAddress Attendee { get; }
    public ParticipationStatus Status { get; }
    /// <summary>PARTSTAT as written, or null when the line has none.</summary>
    public string? StatusText { get; }
    /// <summary>The item's COMMENT text (the attendee's note), several joined with a line break, or null.</summary>
    public string? Comment { get; }

    /// <summary>
    /// "Arjun Rao accepted", "… declined", "… tentatively accepted", "… delegated", "… has not answered yet",
    /// "… replied X-CUSTOM". The name is CN, else the address. English only; the parts are public for other languages.
    /// </summary>
    public string ToDisplayText()
    {
        string who = string.IsNullOrWhiteSpace(Attendee.CommonName) ? Attendee.Address : Attendee.CommonName!;
        string what = Status switch
        {
            ParticipationStatus.Accepted => "accepted",
            ParticipationStatus.Declined => "declined",
            ParticipationStatus.Tentative => "tentatively accepted",
            ParticipationStatus.Delegated => "delegated",
            ParticipationStatus.NeedsAction => "has not answered yet",
            _ => StatusText is null ? "replied without a status" : "replied " + StatusText,
        };
        return who + " " + what;
    }

    public override string ToString() => ToDisplayText();
}

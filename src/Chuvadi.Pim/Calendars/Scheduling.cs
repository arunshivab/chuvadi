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
    /// <summary>Any other METHOD (PUBLISH, ADD, COUNTER, DECLINECOUNTER, REFRESH, X- methods): shown, not acted on.</summary>
    Other,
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
        SchedulingMethod method = text.Trim().ToUpperInvariant() switch
        {
            "REQUEST" => SchedulingMethod.Request,
            "CANCEL" => SchedulingMethod.Cancel,
            "REPLY" => SchedulingMethod.Reply,
            _ => SchedulingMethod.Other,
        };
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

    /// <summary>The required properties of RFC 5546 §3.2 (VEVENT) and §3.4 (VTODO) for REQUEST, REPLY and CANCEL.</summary>
    private static void Check(CalendarItem item, SchedulingMethod method, Action<int, string> problem)
    {
        string kind = item.Name.Trim().ToUpperInvariant();
        void Need(string name)
        {
            int n = item.FindProperties(name).Count;
            if (n == 0) problem(item.LineNumber, $"{kind} in a {method.ToString().ToUpperInvariant()} has no {name}.");
            else if (n > 1) problem(item.LineNumber, $"{kind} in a {method.ToString().ToUpperInvariant()} has {n} {name} properties; RFC 5546 allows one.");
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
    }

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

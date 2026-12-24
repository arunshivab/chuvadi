using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Calendars;

/// <summary>Options for <see cref="CalendarInviteWriter"/> and <see cref="CalendarFileWriter"/>.</summary>
public sealed class CalendarInviteOptions
{
    /// <param name="productId">PRODID (required): the app that writes the message.</param>
    /// <param name="timestamp">When the message is made; DTSTAMP in UTC (there is no hidden clock).</param>
    public CalendarInviteOptions(string productId, DateTimeOffset timestamp)
    {
        ProductId = productId;
        Timestamp = timestamp;
    }

    public string ProductId { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    /// <summary>The organiser's note, written as one COMMENT (TEXT, escaped) in each item of the message, or null.</summary>
    public string? Comment { get; set; }
    /// <summary>
    /// Properties of the calendar itself (X-WR-CALNAME, CALSCALE, X- lines), written after METHOD as given. VERSION,
    /// PRODID and METHOD are the writer's and are refused here.
    /// </summary>
    public IList<InviteProperty> CalendarProperties { get; } = new List<InviteProperty>();
    /// <summary>Recurrence budget for the occurrence checks (<see cref="CalendarTimeOptions.MaxRecurrenceIterations"/>). Null: the defaults.</summary>
    public CalendarTimeOptions? TimeOptions { get; set; }
}

/// <summary>An iCalendar object written by <see cref="CalendarInviteWriter"/> or <see cref="CalendarFileWriter"/>.</summary>
public sealed class CalendarMessage
{
    internal CalendarMessage(string text, string? method, IReadOnlyList<PimWarning> notes)
    {
        Text = text;
        Method = method;
        Notes = notes;
    }

    /// <summary>The iCalendar object: CRLF line ends, folded at 75 UTF-8 octets.</summary>
    public string Text { get; }
    /// <summary>METHOD (REQUEST, CANCEL, DECLINECOUNTER, PUBLISH), or null for a plain calendar file.</summary>
    public string? Method { get; }
    /// <summary>The MIME type of the body (RFC 6047 for a message; RFC 5545 for a file).</summary>
    public string ContentType => Method is null ? "text/calendar; charset=UTF-8" : $"text/calendar; method={Method}; charset=UTF-8";
    /// <summary>What the writer reports without refusing (for example the alarms a CANCEL does not carry).</summary>
    public IReadOnlyList<PimWarning> Notes { get; }
    /// <summary><see cref="Text"/> as UTF-8 without a byte-order mark.</summary>
    public byte[] ToUtf8() => new UTF8Encoding(false).GetBytes(Text);
    public override string ToString() => Text;
}

/// <summary>
/// Writes the organiser's iTIP messages (RFC 5546) for a <see cref="CalendarInvite"/>: REQUEST (new meeting, update,
/// one changed occurrence), CANCEL (whole meeting, one occurrence, this and later occurrences, some attendees) and
/// DECLINECOUNTER. 0.3.0, D-520/D-529.
/// <para>The writer refuses rather than fixes (D-431): a missing required property, a property the method does not
/// allow, an update whose SEQUENCE is not raised, a RECURRENCE-ID that is not an occurrence, a TZID with no VTIMEZONE
/// it can write exactly, a value it cannot write as given — each throws <see cref="PimWriteException"/> and nothing is
/// written. Every message is read back with <see cref="CalendarReader"/> and checked against the RFC 5546 table for
/// its METHOD before it is returned.</para>
/// <para>Each VTIMEZONE is the app's own (<see cref="CalendarInvite.TimeZoneDefinitions"/>) or built from the system's
/// zone data and checked against it (Q-F4). SEQUENCE is the app's (Q-F2); given the previous version, the writer
/// refuses an update that needs a higher one (<see cref="InviteChanges.Compare"/>).</para>
/// </summary>
public static class CalendarInviteWriter
{
    /// <summary>
    /// A REQUEST for the whole meeting: the series and every changed occurrence (<see cref="CalendarInvite.Overrides"/>).
    /// With <paramref name="previous"/>, the UID must match and SEQUENCE must be at least
    /// <see cref="InviteChanges.Compare"/>'s minimum.
    /// </summary>
    public static CalendarMessage Request(CalendarInvite invite, CalendarInviteOptions options, CalendarInvite? previous = null, CancellationToken cancellationToken = default)
    {
        Check(invite, options);
        CheckUpdate(invite, previous, needsHigher: false);
        var notes = new List<PimWarning>();
        var items = new List<Item> { new(invite, Shape.Request) };
        CalendarEvent? series = invite.Overrides.Count > 0 ? ReadSeries(invite, options, cancellationToken) : null;
        foreach (CalendarInvite ov in invite.Overrides)
        {
            CheckOverride(invite, ov, series!, options, cancellationToken);
            items.Add(new(ov, Shape.Request));
        }
        return Emit("REQUEST", items, invite, options, notes, cancellationToken);
    }

    /// <summary>A REQUEST for one changed occurrence only: the override in <see cref="CalendarInvite.Overrides"/> whose RECURRENCE-ID is <paramref name="recurrenceId"/>.</summary>
    public static CalendarMessage RequestOccurrence(CalendarInvite invite, CalendarDateTime recurrenceId, CalendarInviteOptions options, CalendarInvite? previous = null, CancellationToken cancellationToken = default)
    {
        Check(invite, options);
        CheckUpdate(invite, previous, needsHigher: false);
        CalendarInvite ov = FindOverride(invite, recurrenceId)
            ?? throw IcsLines.Refuse(PimWriteProblem.NotAnOccurrence, $"The invite has no changed occurrence with RECURRENCE-ID {recurrenceId.Raw}; add it to Overrides first.", "RECURRENCE-ID");
        CheckOverride(invite, ov, ReadSeries(invite, options, cancellationToken), options, cancellationToken);
        return Emit("REQUEST", new List<Item> { new(ov, Shape.Request) }, invite, options, new List<PimWarning>(), cancellationToken);
    }

    /// <summary>
    /// A CANCEL of the whole meeting: STATUS:CANCELLED, every attendee, and every other field of the invite that a
    /// CANCEL may carry. SEQUENCE must be raised: above 0, and above <paramref name="previous"/>'s when given.
    /// Left out, each with a note in <see cref="CalendarMessage.Notes"/>: alarms (RFC 5546 forbids VALARM in a CANCEL),
    /// a STATUS other than CANCELLED, and the changed occurrences (cancelling the UID cancels them too).
    /// </summary>
    public static CalendarMessage Cancel(CalendarInvite invite, CalendarInviteOptions options, CalendarInvite? previous = null, CancellationToken cancellationToken = default)
    {
        Check(invite, options);
        CheckUpdate(invite, previous, needsHigher: true);
        var notes = new List<PimWarning>();
        if (invite.Overrides.Count > 0)
            Note(notes, $"{invite.Overrides.Count} changed occurrence(s) not written: cancelling the meeting's UID cancels them too (RFC 5546 §3.2.5).");
        var items = new List<Item> { new(invite, Shape.CancelAll) };
        return Emit("CANCEL", items, invite, options, notes, cancellationToken);
    }

    /// <summary>
    /// A CANCEL of one occurrence (or, with <paramref name="thisAndFuture"/>, that one and every later one:
    /// RANGE=THISANDFUTURE). The occurrence must be one of the series'. What is written is that occurrence: its changed
    /// copy in <see cref="CalendarInvite.Overrides"/> when there is one (its own summary, times, attendees and
    /// everything else), else the series' fields with the occurrence's DTSTART and DTEND (or DURATION), which some
    /// clients need. SEQUENCE must be raised as for <see cref="Cancel"/>. Left out, each with a note: the series'
    /// RRULE, RDATE, EXDATE and EXRULE (they describe the series, not one occurrence), alarms, and a STATUS other than
    /// CANCELLED.
    /// </summary>
    public static CalendarMessage CancelOccurrence(CalendarInvite invite, CalendarDateTime recurrenceId, bool thisAndFuture, CalendarInviteOptions options,
        CalendarInvite? previous = null, CancellationToken cancellationToken = default)
    {
        Check(invite, options);
        CheckUpdate(invite, previous, needsHigher: true);
        if (invite.Start is not CalendarDateTime start)
            throw IcsLines.Refuse(PimWriteProblem.RequiredPropertyMissing, "The invite has no DTSTART, so its occurrences cannot be worked out.", "DTSTART");
        if (invite.Rules.Count == 0 && invite.ExtraDates.Count == 0 && !HasRaw(invite, "RRULE") && !HasRaw(invite, "RDATE"))
            throw IcsLines.Refuse(PimWriteProblem.NotAnOccurrence, "The meeting does not repeat (no RRULE or RDATE); cancel it with Cancel.", "RECURRENCE-ID");
        CheckSameForm(start, recurrenceId);

        CalendarEvent series = ReadSeries(invite, options, cancellationToken);
        var resolver = new CalendarTimeResolver(series.Owner!, options.TimeOptions);
        CalendarOccurrence occ = FindOccurrence(series, recurrenceId, resolver, cancellationToken);

        var notes = new List<PimWarning>();
        CalendarInvite? changed = FindOverride(invite, recurrenceId);
        CalendarInvite source = changed ?? invite;
        CalendarInvite cancel = CopyForCancel(source, invite, recurrenceId, notes, occurrence: true, range: thisAndFuture);
        if (changed is not null && changed.Start is not null)
        {
            cancel.Start = changed.Start;
            cancel.End = changed.End;
            cancel.Duration = changed.Duration;
        }
        else
        {
            if (changed is not null)
                Note(notes, $"The changed occurrence {recurrenceId.Raw} has no DTSTART; the occurrence's own times from the series are written.");
            cancel.Start = recurrenceId;
            cancel.End = null;
            cancel.Duration = null;
            if (invite.Duration is CalendarDuration d) cancel.Duration = d;
            else if (invite.End is CalendarDateTime end)
            {
                string? text = occ.End is ResolvedTime oe ? CalendarReplyWriter.EndInForm(oe, end, start, recurrenceId.Value, resolver) : null;
                if (text is null)
                    throw IcsLines.Refuse(PimWriteProblem.NotAnOccurrence, $"The end of the occurrence {recurrenceId.Raw} cannot be written exactly in DTEND's time zone.", "DTEND");
                DateTime endValue = end.IsDate ? DateTime.ParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture)
                    : DateTime.ParseExact(text.TrimEnd('Z'), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
                cancel.End = new CalendarDateTime(end.Kind, endValue, end.TimeZoneId, text);
            }
        }
        if (thisAndFuture) AddRangeAttendees(cancel, invite, source, series, recurrenceId, resolver, notes, cancellationToken);
        var shape = thisAndFuture ? Shape.CancelRange : Shape.CancelOne;
        return Emit("CANCEL", new List<Item> { new(cancel, shape) }, cancel, options, notes, cancellationToken);
    }

    /// <summary>
    /// A CANCEL to attendees taken off the meeting (RFC 5546 §3.2.5): their ATTENDEE lines (only theirs: the message is
    /// for them) and no STATUS; every other field of the invite that a CANCEL may carry is written. Each address must
    /// be on <see cref="CalendarInvite.Attendees"/> of <paramref name="invite"/> (the version they were invited with is
    /// fine). SEQUENCE must be raised as for <see cref="Cancel"/>. Left out, each with a note: alarms, STATUS, and the
    /// changed occurrences (the message is about the whole UID).
    /// </summary>
    public static CalendarMessage RemoveAttendees(CalendarInvite invite, IEnumerable<string> addresses, CalendarInviteOptions options,
        CalendarInvite? previous = null, CancellationToken cancellationToken = default)
    {
        Check(invite, options);
        if (addresses is null) throw new ArgumentNullException(nameof(addresses));
        CheckUpdate(invite, previous, needsHigher: true);
        var removed = new List<InviteAttendee>();
        foreach (string address in addresses)
        {
            InviteAttendee? found = null;
            foreach (InviteAttendee a in invite.Attendees)
                if (string.Equals(IcsLines.Bare(a.Address), IcsLines.Bare(address ?? ""), StringComparison.OrdinalIgnoreCase)) { found = a; break; }
            removed.Add(found ?? throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"\"{address}\" is not an attendee of the invite.", "ATTENDEE"));
        }
        if (removed.Count == 0) throw IcsLines.Refuse(PimWriteProblem.RequiredPropertyMissing, "No attendee to remove was given.", "ATTENDEE");
        var notes = new List<PimWarning>();
        CalendarInvite cancel = CopyForCancel(invite, invite, null, notes, occurrence: false, range: false);
        cancel.Attendees.Clear();
        foreach (InviteAttendee a in removed) cancel.Attendees.Add(a);
        if (invite.Overrides.Count > 0)
            Note(notes, $"{invite.Overrides.Count} changed occurrence(s) not written: the attendees are taken off the whole meeting (its UID).");
        return Emit("CANCEL", new List<Item> { new(cancel, Shape.CancelSome) }, cancel, options, notes, cancellationToken);
    }

    /// <summary>
    /// A copy of <paramref name="source"/> (the series or a changed occurrence) for a CANCEL: every field, with the
    /// series' UID, SEQUENCE and time zones. STATUS is left to the writer (a note when it was set to something other
    /// than CANCELLED). For one occurrence the series' recurrence (typed or raw) is left out with a note.
    /// </summary>
    private static CalendarInvite CopyForCancel(CalendarInvite source, CalendarInvite series, CalendarDateTime? recurrenceId, List<PimWarning> notes, bool occurrence, bool range)
    {
        var c = new CalendarInvite(series.Uid)
        {
            Sequence = series.Sequence, RecurrenceId = recurrenceId,
            Start = source.Start, End = source.End, Duration = source.Duration,
            Summary = source.Summary, Description = source.Description, Location = source.Location, Url = source.Url,
            Transparency = source.Transparency, Classification = source.Classification, Priority = source.Priority,
            Organizer = source.Organizer ?? series.Organizer, Status = source.Status,
        };
        foreach (string x in source.Categories) c.Categories.Add(x);
        foreach (InviteAttendee x in source.Attendees) c.Attendees.Add(x);
        foreach (InviteAlarm x in source.Alarms) c.Alarms.Add(x);
        foreach (InviteConference x in source.Conferences) c.Conferences.Add(x);
        foreach (InviteComponent x in source.AdditionalComponents) c.AdditionalComponents.Add(x);
        var leftOut = new List<string>();
        if (occurrence)
        {
            if (source.Rules.Count > 0) leftOut.Add("RRULE");
            if (source.ExtraDates.Count > 0) leftOut.Add("RDATE");
            if (source.ExceptionDates.Count > 0) leftOut.Add("EXDATE");
        }
        else
        {
            foreach (RecurrenceRule x in source.Rules) c.Rules.Add(x);
            foreach (CalendarDateTime x in source.ExtraDates) c.ExtraDates.Add(x);
            foreach (CalendarDateTime x in source.ExceptionDates) c.ExceptionDates.Add(x);
        }
        foreach (InviteProperty p in source.AdditionalProperties)
        {
            if (occurrence && IsRecurrenceName(p.Name)) { string n = p.Name.ToUpperInvariant(); if (!leftOut.Contains(n)) leftOut.Add(n); continue; }
            c.AdditionalProperties.Add(p);
        }
        if (leftOut.Count > 0)
            Note(notes, $"{string.Join(", ", leftOut)} not written: they describe the series, and this CANCEL is for "
                + (range ? $"the occurrence {recurrenceId?.Raw} and every later one (RANGE=THISANDFUTURE)." : $"one occurrence ({recurrenceId?.Raw})."));
        foreach (KeyValuePair<string, string> kv in series.TimeZoneDefinitions) c.TimeZoneDefinitions[kv.Key] = kv.Value;
        foreach (KeyValuePair<string, string> kv in source.TimeZoneDefinitions) c.TimeZoneDefinitions[kv.Key] = kv.Value;
        return c;
    }

    /// <summary>
    /// D-614 PIM-1: a RANGE=THISANDFUTURE cancel cancels the starting occurrence, every later occurrence of the rule and
    /// every later changed occurrence. RFC 5546 §3.2.5 sends a CANCEL to all the attendees of what it cancels, so the
    /// attendees of each later changed occurrence are listed, and the series' attendees when a later occurrence that is
    /// not changed remains (or the rule could not be followed far enough to tell). Each addition is noted.
    /// </summary>
    private static void AddRangeAttendees(CalendarInvite cancel, CalendarInvite invite, CalendarInvite source, CalendarEvent series,
        CalendarDateTime rid, CalendarTimeResolver resolver, List<PimWarning> notes, CancellationToken ct)
    {
        DateTimeOffset? from = resolver.Resolve(rid).Instant;
        bool Later(CalendarDateTime x)
            => from is DateTimeOffset f && resolver.Resolve(x).Instant is DateTimeOffset xi ? xi > f : x.Value > rid.Value;

        var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (InviteAttendee a in cancel.Attendees) have.Add(IcsLines.Bare(a.Address));
        var added = new List<string>();
        void Add(InviteAttendee a)
        {
            if (have.Add(IcsLines.Bare(a.Address))) { cancel.Attendees.Add(a); added.Add(a.Address); }
        }

        var later = new List<CalendarInvite>();
        var changed = new HashSet<DateTime>();
        foreach (CalendarInvite ov in invite.Overrides)
            if (ov.RecurrenceId is CalendarDateTime r)
            {
                changed.Add(r.IsDate ? r.Value.Date : r.Value);
                if (Later(r)) later.Add(ov);
            }
        later.Sort((a, b) => a.RecurrenceId!.Value.Value.CompareTo(b.RecurrenceId!.Value.Value));

        // A later occurrence of the rule that is not changed: its attendees are the series'.
        bool plainLater = false;
        if (!ReferenceEquals(source, invite) && series.Recurrence is CalendarRecurrence rec)
        {
            DateTimeOffset start = (from ?? new DateTimeOffset(DateTime.SpecifyKind(rid.Value, DateTimeKind.Unspecified), TimeSpan.Zero)).AddTicks(1);
            OccurrenceResult found;
            try { found = rec.ExpandCore(start, start.AddYears(100), resolver, renderRange: false, ct); }
            catch (ArgumentOutOfRangeException) { found = rec.ExpandCore(start, DateTimeOffset.MaxValue.AddYears(-1), resolver, renderRange: false, ct); }
            foreach (CalendarOccurrence o in found.Occurrences)
                if (!changed.Contains(rid.IsDate ? o.OriginalStart.Date : o.OriginalStart)) { plainLater = true; break; }
            if (found.Truncated) plainLater = true; // could not tell: tell them rather than leave anyone out
        }
        if (plainLater) foreach (InviteAttendee a in invite.Attendees) Add(a);
        foreach (CalendarInvite ov in later) foreach (InviteAttendee a in ov.Attendees) Add(a);

        if (later.Count > 0)
        {
            var ids = new List<string>();
            foreach (CalendarInvite ov in later) ids.Add(ov.RecurrenceId!.Value.Raw);
            Note(notes, $"This RANGE=THISANDFUTURE CANCEL also cancels {later.Count} later changed occurrence(s) ({string.Join(", ", ids)}); they are not written separately.");
        }
        if (added.Count > 0)
            Note(notes, $"Attendees of the later occurrences this range cancels are listed too (RFC 5546 §3.2.5): {string.Join(", ", added)}.", PimWarningCode.AddedToMessage);
    }

    private static bool IsRecurrenceName(string name)
        => name.Equals("RRULE", StringComparison.OrdinalIgnoreCase) || name.Equals("RDATE", StringComparison.OrdinalIgnoreCase)
        || name.Equals("EXDATE", StringComparison.OrdinalIgnoreCase) || name.Equals("EXRULE", StringComparison.OrdinalIgnoreCase);

    private static bool HasRaw(CalendarInvite i, string name)
    {
        foreach (InviteProperty p in i.AdditionalProperties) if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>A note in <see cref="CalendarMessage.Notes"/> (once per text).</summary>
    internal static void Note(List<PimWarning> notes, string message, PimWarningCode code = PimWarningCode.LeftOutOfMessage)
    {
        foreach (PimWarning n in notes) if (n.Message == message) return;
        notes.Add(new PimWarning(code, null, message));
    }

    /// <summary>
    /// A DECLINECOUNTER to an attendee's COUNTER (RFC 5546 §3.2.8): UID, SEQUENCE and the ORGANIZER of the
    /// <paramref name="invite"/> (SEQUENCE is not raised), the counter's ATTENDEE line(s) and RECURRENCE-ID as read.
    /// The organiser's reason goes in <see cref="CalendarInviteOptions.Comment"/>.
    /// </summary>
    public static CalendarMessage DeclineCounter(SchedulingMessage counter, CalendarInvite invite, CalendarInviteOptions options, CancellationToken cancellationToken = default)
    {
        if (counter is null) throw new ArgumentNullException(nameof(counter));
        Check(invite, options);
        if (counter.Method != SchedulingMethod.Counter)
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"The message is METHOD:{counter.MethodText}, not COUNTER.", "METHOD");
        SchedulingItem? item = null;
        foreach (SchedulingItem i in counter.Items) if (i.Item is CalendarEvent) { item = i; break; }
        if (item is null) throw IcsLines.Refuse(PimWriteProblem.InvalidValue, "The COUNTER has no VEVENT.", "VEVENT");
        if (!string.Equals(item.Uid, invite.Uid, StringComparison.Ordinal))
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"The COUNTER is about UID \"{item.Uid}\", not this invite's \"{invite.Uid}\".", "UID");
        var decline = new CalendarInvite(invite.Uid) { Sequence = invite.Sequence, Organizer = invite.Organizer, RecurrenceId = item.RecurrenceId };
        CalendarObject counterCalendar = item.Item.Owner as CalendarObject ?? throw IcsLines.Refuse(PimWriteProblem.InvalidValue, "The COUNTER's VEVENT has no calendar.", "VEVENT");
        foreach (CalendarProperty p in item.Item.FindProperties("ATTENDEE"))
            decline.Attendees.Add(InviteAttendee.AsRead(p, CalendarReplyWriter.EchoLine(counterCalendar, p, item.Item))); // the line exactly as read (D-614 PIM-4)
        if (decline.Attendees.Count == 0) throw IcsLines.Refuse(PimWriteProblem.RequiredPropertyMissing, "The COUNTER has no ATTENDEE, so there is no one to decline.", "ATTENDEE");
        foreach (KeyValuePair<string, string> kv in invite.TimeZoneDefinitions) decline.TimeZoneDefinitions[kv.Key] = kv.Value;
        if (item.Item.Owner is CalendarObject cal)
            foreach (CalendarTimeZone tz in cal.TimeZones)
                if (tz.TimeZoneId is string id && !decline.TimeZoneDefinitions.ContainsKey(id))
                    decline.TimeZoneDefinitions[id] = InviteComponent.FromComponent(tz).ToText();
        return Emit("DECLINECOUNTER", new List<Item> { new(decline, Shape.DeclineCounter) }, decline, options, new List<PimWarning>(), cancellationToken);
    }

    // ---- shared with CalendarFileWriter ----

    internal enum Shape { File, Publish, Request, CancelAll, CancelOne, CancelRange, CancelSome, DeclineCounter }

    internal sealed record Item(CalendarInvite Invite, Shape Shape);

    internal static void Check(CalendarInvite invite, CalendarInviteOptions options)
    {
        if (invite is null) throw new ArgumentNullException(nameof(invite));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (string.IsNullOrWhiteSpace(options.ProductId)) throw new ArgumentException("CalendarInviteOptions.ProductId is required (RFC 5545 PRODID).", nameof(options));
    }

    private static void CheckUpdate(CalendarInvite invite, CalendarInvite? previous, bool needsHigher)
    {
        if (invite.Sequence < 0) throw IcsLines.Refuse(PimWriteProblem.InvalidValue, "SEQUENCE cannot be negative.", "SEQUENCE");
        if (needsHigher && invite.Sequence == 0)
            throw IcsLines.Refuse(PimWriteProblem.SequenceNotIncremented, "A CANCEL raises SEQUENCE (RFC 5546 §2.1.4), so it cannot be 0.", "SEQUENCE");
        if (previous is null) return;
        if (!string.Equals(previous.Uid, invite.Uid, StringComparison.Ordinal))
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"The previous version has UID \"{previous.Uid}\", this one \"{invite.Uid}\"; an update keeps the UID.", "UID");
        if (needsHigher)
        {
            if (invite.Sequence <= previous.Sequence)
                throw IcsLines.Refuse(PimWriteProblem.SequenceNotIncremented, $"A CANCEL raises SEQUENCE (RFC 5546 §2.1.4): it is {invite.Sequence}, the previous {previous.Sequence}.", "SEQUENCE");
            return;
        }
        InviteComparison c = InviteChanges.Compare(previous, invite);
        if (invite.Sequence < c.MinimumSequence)
            throw IcsLines.Refuse(PimWriteProblem.SequenceNotIncremented,
                $"SEQUENCE is {invite.Sequence} but must be at least {c.MinimumSequence}: " + (c.SignificantChanges.Count > 0 ? "changed " + string.Join(", ", c.SignificantChanges) + " (RFC 5546 §2.1.4)." : "it cannot go down."), "SEQUENCE");
    }

    private static void CheckSameForm(CalendarDateTime start, CalendarDateTime rid)
    {
        if (start.Kind != rid.Kind || start.TimeZoneId != rid.TimeZoneId)
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"RECURRENCE-ID {rid.Raw} is not in DTSTART's form ({start.Kind}{(start.TimeZoneId is null ? "" : " " + start.TimeZoneId)}); RFC 5545 §3.8.4.4 requires the same.", "RECURRENCE-ID");
    }

    private static CalendarInvite? FindOverride(CalendarInvite invite, CalendarDateTime rid)
    {
        foreach (CalendarInvite ov in invite.Overrides) if (ov.RecurrenceId is CalendarDateTime x && x.Equals(rid)) return ov;
        return null;
    }

    private static void CheckOverride(CalendarInvite series, CalendarInvite ov, CalendarEvent read, CalendarInviteOptions options, CancellationToken ct)
    {
        if (ov.RecurrenceId is not CalendarDateTime rid)
            throw IcsLines.Refuse(PimWriteProblem.RequiredPropertyMissing, "A changed occurrence in Overrides has no RecurrenceId.", "RECURRENCE-ID");
        if (!string.Equals(ov.Uid, series.Uid, StringComparison.Ordinal))
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"The changed occurrence {rid.Raw} has UID \"{ov.Uid}\", not the series' \"{series.Uid}\".", "UID");
        if (ov.Overrides.Count > 0)
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"The changed occurrence {rid.Raw} has overrides of its own.", "RECURRENCE-ID");
        if (series.Start is not CalendarDateTime start)
            throw IcsLines.Refuse(PimWriteProblem.RequiredPropertyMissing, "The series has no DTSTART.", "DTSTART");
        CheckSameForm(start, rid);
        var resolver = new CalendarTimeResolver(read.Owner!, options.TimeOptions);
        FindOccurrence(read, rid, resolver, ct);
    }

    /// <summary>The series alone, written and read back, for the occurrence checks (its VTIMEZONEs included).</summary>
    private static CalendarEvent ReadSeries(CalendarInvite invite, CalendarInviteOptions options, CancellationToken ct)
    {
        string text = Build(null, new List<Item> { new(invite, Shape.File) }, invite, options, new List<PimWarning>(), ct);
        CalendarReadResult read = CalendarReader.Read(text);
        foreach (CalendarComponent c in read.Calendars[0].Components)
            if (c is CalendarEvent e) return e;
        throw new InvalidOperationException("The series did not read back.");
    }

    private static CalendarOccurrence FindOccurrence(CalendarEvent series, CalendarDateTime rid, CalendarTimeResolver resolver, CancellationToken ct)
    {
        if (series.Recurrence is not CalendarRecurrence recurrence)
            throw IcsLines.Refuse(PimWriteProblem.NotAnOccurrence, "The meeting does not repeat (no RRULE or RDATE), so it has no occurrence " + rid.Raw + ".", "RECURRENCE-ID");
        DateTimeOffset from;
        if (resolver.Resolve(rid).Instant is DateTimeOffset at) from = at;
        else from = new DateTimeOffset(DateTime.SpecifyKind(rid.Value, DateTimeKind.Unspecified), TimeSpan.Zero);
        OccurrenceResult found;
        try { found = recurrence.ExpandCore(from, from.AddTicks(1), resolver, renderRange: false, ct); }
        catch (ArgumentOutOfRangeException) { throw IcsLines.Refuse(PimWriteProblem.NotAnOccurrence, $"{rid.Raw} is outside the dates the calendar can represent.", "RECURRENCE-ID"); }
        foreach (CalendarOccurrence occ in found.Occurrences)
            if ((rid.IsDate ? occ.OriginalStart.Date : occ.OriginalStart) == rid.Value) return occ;
        if (found.Truncated)
            throw IcsLines.Refuse(PimWriteProblem.OccurrenceBeyondLimit, $"The recurrence check stopped before reaching {rid.Raw} ({found.Reason}). Raise CalendarTimeOptions.MaxRecurrenceIterations to check further.", "RRULE");
        throw IcsLines.Refuse(PimWriteProblem.NotAnOccurrence, $"{rid.Raw} is not an occurrence of the meeting" + (found.Reason is null ? "." : $" ({found.Reason})."), "RECURRENCE-ID");
    }

    /// <summary>Writes, reads back and checks a message.</summary>
    internal static CalendarMessage Emit(string? method, List<Item> items, CalendarInvite root, CalendarInviteOptions options, List<PimWarning> notes, CancellationToken ct)
    {
        string text = Build(method, items, root, options, notes, ct);
        SelfCheck(text, method);
        return new CalendarMessage(text, method, notes);
    }

    private static void SelfCheck(string text, string? method)
    {
        CalendarReadResult read = CalendarReader.Read(text);
        string? problem = null;
        if (read.Calendars.Count != 1) problem = $"{read.Calendars.Count} calendars";
        else if (read.Warnings.Count > 0) problem = read.Warnings[0].Message;
        else if (method is not null && SchedulingMessage.From(read.Calendars[0]) is SchedulingMessage m && m.Problems.Count > 0) problem = m.Problems[0].Message;
        if (problem is not null)
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, "The message written does not read back cleanly (" + problem + "); nothing is returned.");

        // RFC 5545 §3.8.2.2: DTEND later than DTSTART. Compared as instants with the message's own VTIMEZONEs, so a
        // DTEND in another zone is checked too (P-4).
        var resolver = new CalendarTimeResolver(read.Calendars[0], new CalendarTimeOptions { UseSystemTimeZones = false });
        foreach (CalendarComponent c in read.Calendars[0].Components)
        {
            if (c is not CalendarEvent e || e.Start is not CalendarDateTime s || e.FindProperty("DTEND") is null || e.EndValue is not CalendarDateTime en) continue;
            bool notLater;
            if (resolver.Resolve(s).Instant is DateTimeOffset a && resolver.Resolve(en).Instant is DateTimeOffset b) notLater = b <= a;
            else if (s.Kind == en.Kind && s.TimeZoneId == en.TimeZoneId) notLater = en.Value <= s.Value;
            else continue;
            if (notLater)
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue,
                    $"DTEND {en.Raw}{(en.TimeZoneId is null ? "" : " " + en.TimeZoneId)} is not later than DTSTART {s.Raw}{(s.TimeZoneId is null ? "" : " " + s.TimeZoneId)}{(e.RecurrenceId is CalendarDateTime r ? " (changed occurrence " + r.Raw + ")" : "")}; RFC 5545 §3.8.2.2 requires it to be later.", "DTEND");
        }
    }

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase) { "UID", "DTSTAMP", "SEQUENCE", "RECURRENCE-ID", "METHOD", "BEGIN", "END" };
    private static readonly HashSet<string> Single = new(StringComparer.OrdinalIgnoreCase)
    {
        "DTSTART", "DTEND", "DURATION", "SUMMARY", "DESCRIPTION", "LOCATION", "URL", "STATUS", "TRANSP", "CLASS", "PRIORITY", "ORGANIZER",
        "GEO", "CREATED", "LAST-MODIFIED", "COLOR",
    };

    private static string MethodName(Shape s) => s switch
    {
        Shape.File => "calendar file",
        Shape.Publish => "PUBLISH",
        Shape.Request => "REQUEST",
        Shape.DeclineCounter => "DECLINECOUNTER",
        _ => "CANCEL",
    };

    /// <summary>The typed field's value, or the raw slot holds it.</summary>
    private static bool Has(CalendarInvite i, string name)
    {
        bool typed = name switch
        {
            "DTSTART" => i.Start is not null,
            "SUMMARY" => i.Summary is not null,
            "ORGANIZER" => i.Organizer is not null,
            "ATTENDEE" => i.Attendees.Count > 0,
            "STATUS" => i.Status is not null,
            _ => false,
        };
        if (typed) return true;
        foreach (InviteProperty p in i.AdditionalProperties) if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static string? StatusOf(CalendarInvite i)
    {
        if (i.Status is string s) return s;
        foreach (InviteProperty p in i.AdditionalProperties) if (p.Name.Equals("STATUS", StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    /// <summary>The RFC 5546 checks for one item, before anything is written.</summary>
    private static readonly HashSet<string> NotInsideEvent = new(StringComparer.OrdinalIgnoreCase)
    {
        "VCALENDAR", "VEVENT", "VTODO", "VJOURNAL", "VFREEBUSY", "VTIMEZONE", "STANDARD", "DAYLIGHT", "VAVAILABILITY", "AVAILABLE",
    };

    private static readonly HashSet<string> CalendarLevel = new(StringComparer.OrdinalIgnoreCase) { "VERSION", "PRODID", "METHOD", "CALSCALE" };

    /// <summary>D-614 PIM-3: no calendar component and no calendar-level property at any depth inside the event.</summary>
    /// <summary>"A" or "An" before a word, by its first letter (D-635 R5-2).</summary>
    private static string Article(string word, bool capital = true)
    {
        bool vowel = word.Length > 0 && "AEIOUaeiou".IndexOf(word[0]) >= 0;
        return capital ? (vowel ? "An " : "A ") + word : (vowel ? "an " : "a ") + word;
    }

    private static void Nested(InviteComponent c, string path, string where)
    {
        string name = c.Name.ToUpperInvariant();
        string here = path + " > " + name;
        if (NotInsideEvent.Contains(c.Name))
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"{Article(name)} cannot be inside a VEVENT, at any depth (RFC 5545 §3.6.1){where}: {here}.", c.Name);
        // D-635 R5-1: RFC 5545 §3.6.6 gives an alarm no sub-components; an alarm inside an alarm would be read as an
        // extra alarm by some clients and dropped by others. An alarm inside an X- component stays allowed.
        if (path.EndsWith(" > VALARM", StringComparison.Ordinal) && name == "VALARM")
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"A VALARM cannot be inside a VALARM (RFC 5545 §3.6.6 gives an alarm no sub-components){where}: {here}.", c.Name);
        foreach (InviteProperty p in c.Properties)
            if (CalendarLevel.Contains(p.Name))
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"{p.Name.ToUpperInvariant()} is a property of the calendar and cannot be inside {here}{where}.", p.Name);
        foreach (InviteComponent s in c.Components) Nested(s, here, where);
    }

    private static void Validate(CalendarInvite i, Shape shape, List<PimWarning> notes)
    {
        string where = i.RecurrenceId is CalendarDateTime r ? $" (changed occurrence {r.Raw})" : "";
        string m = MethodName(shape);
        void Need(string name)
        {
            if (!Has(i, name)) throw IcsLines.Refuse(PimWriteProblem.RequiredPropertyMissing, $"{Article(m)} needs {name}{where} (RFC 5546).", name);
        }
        void Forbid(string name)
        {
            if (Has(i, name)) throw IcsLines.Refuse(PimWriteProblem.PropertyNotAllowed, $"{Article(m)} cannot carry {name}{where} (RFC 5546); it is never removed silently.", name);
        }

        if (i.Sequence < 0) throw IcsLines.Refuse(PimWriteProblem.InvalidValue, "SEQUENCE cannot be negative.", "SEQUENCE");
        if (string.IsNullOrWhiteSpace(i.Uid))
            throw IcsLines.Refuse(PimWriteProblem.RequiredPropertyMissing, "The UID is empty; RFC 5545 requires one that identifies the meeting.", "UID");
        if (i.Uid.Trim() != i.Uid)
            Note(notes, $"The UID \"{i.Uid}\" starts or ends with spaces; it is written as given, but some clients trim it.", PimWarningCode.UnusualValueWritten);
        if (i.Start is CalendarDateTime st0 && i.End is CalendarDateTime en0)
        {
            if (st0.IsDate != en0.IsDate)
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"DTSTART is a {(st0.IsDate ? "DATE" : "DATE-TIME")} and DTEND a {(en0.IsDate ? "DATE" : "DATE-TIME")}{where}; RFC 5545 §3.8.2.2 requires the same value type.", "DTEND");
            if ((st0.Kind == CalendarDateTimeKind.Floating) != (en0.Kind == CalendarDateTimeKind.Floating))
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"One of DTSTART and DTEND is a floating (local) time and the other is not{where}; RFC 5545 §3.8.2.2 requires both or neither.", "DTEND");
            if (st0.Kind == en0.Kind && st0.TimeZoneId == en0.TimeZoneId && en0.Value <= st0.Value)
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"DTEND {en0.Raw} is not later than DTSTART {st0.Raw}{where}; RFC 5545 §3.8.2.2 requires it to be later.", "DTEND");
        }
        if (i.Duration is CalendarDuration du)
        {
            if (du.IsNegative)
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"DURATION {du.Raw} is negative{where}; an event's duration runs forward from DTSTART (RFC 5545 §3.8.2.5).", "DURATION");
            if (i.Start is CalendarDateTime sd && sd.IsDate && (du.Hours != 0 || du.Minutes != 0 || du.Seconds != 0))
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"DURATION {du.Raw} has a time part but DTSTART is a DATE{where}; RFC 5545 §3.6.1 requires days or weeks.", "DURATION");
        }
        var who = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (InviteAttendee a in i.Attendees)
            if (!who.Add(IcsLines.Bare(a.Address)))
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"The attendee {a.Address} is given twice{where}.", "ATTENDEE");
        foreach (string cat in i.Categories)
            if (cat.Length == 0)
                Note(notes, $"An empty category is written as given{where} (CATEGORIES allows an empty value, but some clients drop it).", PimWarningCode.UnusualValueWritten);
        foreach (InviteComponent c in i.AdditionalComponents) Nested(c, "VEVENT", where);

        // D-614 PIM-2: the raw slots are checked with the typed fields, not beside them.
        foreach (InviteProperty p in i.AdditionalProperties)
        {
            if (CalendarLevel.Contains(p.Name))
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"{p.Name.ToUpperInvariant()} is a property of the calendar, not of an event{where}; give CALSCALE and X- calendar lines in CalendarInviteOptions.CalendarProperties.", p.Name);
            if (p.Name.Equals("ATTENDEE", StringComparison.OrdinalIgnoreCase) && !who.Add(IcsLines.Bare(p.Value)))
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"The attendee {p.Value} is given twice{where} (an additional property repeats an attendee).", "ATTENDEE");
        }
        if ((i.End is not null || HasRaw(i, "DTEND")) && (i.Duration is not null || HasRaw(i, "DURATION")))
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"Both DTEND and DURATION are given{where} (one of them as an additional property); RFC 5545 §3.6.1 allows one.", "DURATION");
        int rules = i.Rules.Count;
        foreach (InviteProperty p in i.AdditionalProperties) if (p.Name.Equals("RRULE", StringComparison.OrdinalIgnoreCase)) rules++;
        if (rules > 1)
            Note(notes, $"RRULE is given {rules} times{where}; it is written as given, but RFC 5545 §3.8.5.3 says it SHOULD NOT occur more than once and some clients use only the first.", PimWarningCode.UnusualValueWritten);
        if (i.End is not null && i.Duration is not null)
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"Both DTEND and DURATION are set{where}; RFC 5545 allows one.", "DTEND");
        if (i.Priority is int pr && (pr < 0 || pr > 9)) throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"PRIORITY {pr} is not 0–9.", "PRIORITY");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (InviteProperty p in i.AdditionalProperties)
        {
            if (Reserved.Contains(p.Name))
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"{p.Name.ToUpperInvariant()} is written by the writer from the invite's own field; it cannot be an additional property.", p.Name);
            if (Single.Contains(p.Name))
            {
                bool typed = p.Name.ToUpperInvariant() switch
                {
                    "DTSTART" => i.Start is not null, "DTEND" => i.End is not null, "DURATION" => i.Duration is not null,
                    "SUMMARY" => i.Summary is not null, "DESCRIPTION" => i.Description is not null, "LOCATION" => i.Location is not null,
                    "URL" => i.Url is not null, "STATUS" => i.Status is not null, "TRANSP" => i.Transparency is not null,
                    "CLASS" => i.Classification is not null, "PRIORITY" => i.Priority is not null, "ORGANIZER" => i.Organizer is not null,
                    _ => false,
                };
                if (typed || !seen.Add(p.Name))
                    throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"{p.Name.ToUpperInvariant()} is given twice{where}; RFC 5545 allows it once.", p.Name);
            }
        }

        switch (shape)
        {
            case Shape.File:
                if (i.RecurrenceId is null) Need("DTSTART"); // RFC 5545 §3.6.1: required when there is no METHOD
                break;
            case Shape.Publish:
                Need("DTSTART"); Need("ORGANIZER"); Need("SUMMARY");
                Forbid("ATTENDEE"); Forbid("REQUEST-STATUS");
                break;
            case Shape.Request:
                Need("ATTENDEE"); Need("DTSTART"); Need("ORGANIZER"); Need("SUMMARY");
                Forbid("REQUEST-STATUS");
                if (StatusOf(i) is string st && !st.Equals("TENTATIVE", StringComparison.OrdinalIgnoreCase) && !st.Equals("CONFIRMED", StringComparison.OrdinalIgnoreCase))
                    throw IcsLines.Refuse(PimWriteProblem.PropertyNotAllowed, $"STATUS:{st} is not allowed in a REQUEST{where} (only TENTATIVE or CONFIRMED; cancel with Cancel).", "STATUS");
                break;
            case Shape.CancelAll:
            case Shape.CancelOne:
            case Shape.CancelRange:
                Need("ORGANIZER"); Forbid("REQUEST-STATUS");
                break;
            case Shape.CancelSome:
                Need("ORGANIZER"); Need("ATTENDEE"); Forbid("REQUEST-STATUS");
                break;
            case Shape.DeclineCounter:
                Need("ORGANIZER"); Need("ATTENDEE");
                break;
        }
    }

    internal static string Build(string? method, List<Item> items, CalendarInvite root, CalendarInviteOptions options, List<PimWarning> notes, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string uid = items[0].Invite.Uid;
        foreach (Item it in items)
        {
            if (!string.Equals(it.Invite.Uid, uid, StringComparison.Ordinal) && method is not null)
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"Every item in one message has the same UID (RFC 5546): \"{uid}\" and \"{it.Invite.Uid}\".", "UID");
            Validate(it.Invite, it.Shape, notes);
        }

        var body = new List<string>();
        var zones = new Dictionary<string, int>(StringComparer.Ordinal);
        var defs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Item it in items)
            foreach (KeyValuePair<string, string> kv in it.Invite.TimeZoneDefinitions)
                if (!defs.ContainsKey(kv.Key)) defs[kv.Key] = kv.Value;
        foreach (KeyValuePair<string, string> kv in root.TimeZoneDefinitions)
            if (!defs.ContainsKey(kv.Key)) defs[kv.Key] = kv.Value;
        foreach (Item it in items) Event(body, it.Invite, it.Shape, options, zones, notes);

        var lines = new List<string> { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:" + IcsLines.Text(options.ProductId, "PRODID") };
        if (method is not null) lines.Add("METHOD:" + method);
        foreach (InviteProperty cp in options.CalendarProperties)
        {
            string n = cp.Name.ToUpperInvariant();
            if (n is "VERSION" or "PRODID" or "METHOD" or "BEGIN" or "END")
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"{n} is written by the writer; it cannot be a calendar property.", n);
            lines.Add(IcsLines.Property(cp));
        }
        var names = new List<string>(zones.Keys);
        names.Sort(StringComparer.Ordinal);
        foreach (string tz in names) lines.AddRange(TimeZone(tz, zones[tz], defs));
        lines.AddRange(body);
        lines.Add("END:VCALENDAR");

        var sb = new StringBuilder();
        foreach (string l in lines) LineFolder.AppendLine(sb, true, l);
        return sb.ToString();
    }

    private static List<string> TimeZone(string tzid, int year, Dictionary<string, string> defs)
    {
        if (defs.TryGetValue(tzid, out string? given))
        {
            List<string> lines = IcsLines.Unfold(given ?? "");
            bool ok = lines.Count >= 3 && lines[0].Equals("BEGIN:VTIMEZONE", StringComparison.OrdinalIgnoreCase)
                && lines[^1].Equals("END:VTIMEZONE", StringComparison.OrdinalIgnoreCase);
            bool named = false;
            foreach (string l in lines)
                if (l.StartsWith("TZID", StringComparison.OrdinalIgnoreCase) && l.IndexOf(':') is int c && c > 0 && l[(c + 1)..] == tzid) named = true;
            if (!ok || !named)
                throw IcsLines.Refuse(PimWriteProblem.TimeZoneNotWritable, $"The VTIMEZONE given for \"{tzid}\" is not one whole BEGIN:VTIMEZONE … END:VTIMEZONE with TZID:{tzid}.", "VTIMEZONE");
            foreach (string l in lines) IcsLines.Raw(l, "VTIMEZONE");
            return lines;
        }
        return VTimeZoneBuilder.TryBuild(tzid, year, out string? problem)
            ?? throw IcsLines.Refuse(PimWriteProblem.TimeZoneNotWritable, $"No VTIMEZONE can be written for \"{tzid}\": {problem}. Give one in TimeZoneDefinitions.", "VTIMEZONE");
    }

    private static void Event(List<string> lines, CalendarInvite i, Shape shape, CalendarInviteOptions o, Dictionary<string, int> zones, List<PimWarning> notes)
    {
        bool decline = shape == Shape.DeclineCounter;
        bool cancel = shape is Shape.CancelAll or Shape.CancelOne or Shape.CancelRange or Shape.CancelSome;
        string of = i.RecurrenceId is CalendarDateTime rr ? " of " + rr.Raw : "";
        lines.Add("BEGIN:VEVENT");
        lines.Add("UID:" + IcsLines.Text(i.Uid, "UID", notes));
        lines.Add("SEQUENCE:" + i.Sequence.ToString(CultureInfo.InvariantCulture));
        lines.Add("DTSTAMP:" + o.Timestamp.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture));
        if (i.RecurrenceId is CalendarDateTime rid)
        {
            lines.Add(IcsLines.DateTime("RECURRENCE-ID", rid, shape == Shape.CancelRange ? ";RANGE=THISANDFUTURE" : null));
            IcsLines.Zone(rid, zones);
        }
        if (!decline)
        {
            if (i.Start is CalendarDateTime s) { lines.Add(IcsLines.DateTime("DTSTART", s)); IcsLines.Zone(s, zones); }
            if (i.End is CalendarDateTime e) { lines.Add(IcsLines.DateTime("DTEND", e)); IcsLines.Zone(e, zones); }
            if (i.Duration is CalendarDuration d) lines.Add("DURATION:" + IcsLines.Raw(d.Raw, "DURATION"));
            foreach (RecurrenceRule r in i.Rules) lines.Add("RRULE:" + IcsLines.Raw(r.Raw, "RRULE"));
            foreach (CalendarDateTime x in i.ExtraDates) { lines.Add(IcsLines.DateTime("RDATE", x)); IcsLines.Zone(x, zones); }
            foreach (CalendarDateTime x in i.ExceptionDates) { lines.Add(IcsLines.DateTime("EXDATE", x)); IcsLines.Zone(x, zones); }
            if (i.Summary is string sum) lines.Add("SUMMARY:" + IcsLines.Text(sum, "SUMMARY", notes));
            if (i.Description is string desc) lines.Add("DESCRIPTION:" + IcsLines.Text(desc, "DESCRIPTION", notes));
            if (i.Location is string loc) lines.Add("LOCATION:" + IcsLines.Text(loc, "LOCATION", notes));
            if (i.Url is string url) lines.Add("URL:" + IcsLines.Uri(url, "URL"));
            // STATUS: a cancel of the meeting or of occurrences says CANCELLED; a cancel to removed attendees has none (RFC 5546 §3.2.5).
            if (cancel)
            {
                if (shape != Shape.CancelSome) lines.Add("STATUS:CANCELLED");
                if (i.Status is string was && (shape == Shape.CancelSome || !was.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase)))
                    Note(notes, $"STATUS:{was}{of} not written: " + (shape == Shape.CancelSome ? "a CANCEL to removed attendees carries no STATUS (RFC 5546 §3.2.5)." : "a CANCEL says STATUS:CANCELLED."));
            }
            else if (i.Status is string st) lines.Add("STATUS:" + Name(st, "STATUS"));
            if (i.Transparency is string tr) lines.Add("TRANSP:" + Name(tr, "TRANSP"));
            if (i.Classification is string cl) lines.Add("CLASS:" + Name(cl, "CLASS"));
            if (i.Priority is int pr) lines.Add("PRIORITY:" + pr.ToString(CultureInfo.InvariantCulture));
            if (i.Categories.Count > 0)
            {
                var parts = new List<string>();
                foreach (string c in i.Categories) parts.Add(IcsLines.Text(c, "CATEGORIES", notes));
                lines.Add("CATEGORIES:" + string.Join(",", parts));
            }
        }
        if (i.Organizer is InviteAddress org) lines.Add(Address("ORGANIZER", org, notes));
        foreach (InviteAttendee a in i.Attendees) lines.Add(a.EchoedLine is string echoed ? IcsLines.Raw(echoed, "ATTENDEE") : Address("ATTENDEE", a, notes));
        if (!decline)
            foreach (InviteConference c in i.Conferences) lines.Add(Conference(c, notes));
        if (o.Comment is string comment) lines.Add("COMMENT:" + IcsLines.Text(comment, "COMMENT", notes));
        if (!decline)
        {
            foreach (InviteProperty p in i.AdditionalProperties)
            {
                if (cancel && p.Name.Equals("STATUS", StringComparison.OrdinalIgnoreCase))
                {
                    Note(notes, $"STATUS:{p.Value}{of} (an additional property) not written: " + (shape == Shape.CancelSome ? "a CANCEL to removed attendees carries no STATUS (RFC 5546 §3.2.5)." : "a CANCEL says STATUS:CANCELLED."));
                    continue;
                }
                lines.Add(IcsLines.Property(p));
                foreach (InviteParameter x in p.Parameters)
                    if (x.Name.Equals("TZID", StringComparison.OrdinalIgnoreCase) && x.Values.Count == 1)
                    {
                        // The earliest year in the value ("20270105T090000,…"), so the zone covers it; else the message's year.
                        int year = o.Timestamp.Year;
                        foreach (string piece in p.Value.Split(','))
                            if (piece.Length >= 4 && int.TryParse(piece.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out int y) && y > 0) year = Math.Min(year, y);
                        zones[x.Values[0]] = zones.TryGetValue(x.Values[0], out int had) ? Math.Min(had, year) : year;
                    }
            }
            int skipped = 0;
            if (!cancel) foreach (InviteAlarm al in i.Alarms) Alarm(lines, al, i, notes);
            else skipped += i.Alarms.Count;
            foreach (InviteComponent c in i.AdditionalComponents)
            {
                if (cancel && c.Name.Equals("VALARM", StringComparison.OrdinalIgnoreCase)) { skipped++; continue; }
                IcsLines.Component(lines, c);
            }
            if (skipped > 0)
                Note(notes, $"{skipped} alarm(s){of} not written: RFC 5546 §3.2.5 does not allow VALARM in a CANCEL.");
        }
        lines.Add("END:VEVENT");
    }

    private static string Name(string value, string property)
    {
        if (!IcsLines.IsName(value)) throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"{property} \"{value}\" is not a valid value (letters, digits and \"-\").", property);
        return value;
    }

    private static string Address(string name, InviteAddress a, List<PimWarning> notes)
    {
        var sb = new StringBuilder(name);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void P(string pn, IList<string> vals) { used.Add(pn); IcsLines.Parameter(sb, pn, vals, name, notes); }
        void P1(string pn, string val) => P(pn, new[] { val });
        if (a is InviteAttendee at)
        {
            if (at.CalendarUserType is string cu) P1("CUTYPE", Name(cu, "CUTYPE"));
            if (at.MemberOf.Count > 0) P("MEMBER", Addresses(at.MemberOf, "MEMBER"));
            if (at.Role is string role) P1("ROLE", Name(role, "ROLE"));
            if (at.ParticipationStatus is string ps) P1("PARTSTAT", Name(ps, "PARTSTAT"));
            if (at.Rsvp is bool rsvp) P1("RSVP", rsvp ? "TRUE" : "FALSE");
            if (at.DelegatedTo.Count > 0) P("DELEGATED-TO", Addresses(at.DelegatedTo, "DELEGATED-TO"));
            if (at.DelegatedFrom.Count > 0) P("DELEGATED-FROM", Addresses(at.DelegatedFrom, "DELEGATED-FROM"));
        }
        if (a.SentBy is string sent) P1("SENT-BY", IcsLines.Address(sent, "SENT-BY"));
        if (a.CommonName is string cn) P1("CN", cn);
        foreach (InviteParameter x in a.AdditionalParameters)
        {
            if (used.Contains(x.Name))
                throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"The {x.Name.ToUpperInvariant()} parameter of {name} {a.Address} is given twice (a typed field and an additional parameter, or two additional parameters); RFC 5545 allows it once.", name, x.Name);
            P(x.Name, x.Values);
        }
        sb.Append(':').Append(IcsLines.Address(a.Address, name));
        return sb.ToString();
    }

    private static List<string> Addresses(IList<string> values, string parameter)
    {
        var r = new List<string>();
        foreach (string v in values) r.Add(IcsLines.Address(v, parameter));
        return r;
    }

    private static string Conference(InviteConference c, List<PimWarning> notes)
    {
        var sb = new StringBuilder("CONFERENCE;VALUE=URI");
        if (c.Features.Count > 0)
        {
            foreach (string f in c.Features) Name(f, "FEATURE");
            IcsLines.Parameter(sb, "FEATURE", c.Features, "CONFERENCE", notes);
        }
        if (c.Label is string label) IcsLines.Parameter(sb, "LABEL", new[] { label }, "CONFERENCE", notes);
        if (c.Language is string lang) IcsLines.Parameter(sb, "LANGUAGE", new[] { Name(lang, "LANGUAGE") }, "CONFERENCE", notes);
        sb.Append(':').Append(IcsLines.Uri(c.Uri, "CONFERENCE"));
        return sb.ToString();
    }

    private static void Alarm(List<string> lines, InviteAlarm a, CalendarInvite i, List<PimWarning> notes)
    {
        if ((a.Offset is null) == (a.AtUtc is null))
            throw IcsLines.Refuse(PimWriteProblem.InvalidValue, "An alarm needs exactly one of Offset and AtUtc.", "TRIGGER");
        lines.Add("BEGIN:VALARM");
        lines.Add("ACTION:" + (a.Action == InviteAlarmAction.Audio ? "AUDIO" : "DISPLAY"));
        if (a.Offset is TimeSpan off)
        {
            CalendarDuration d;
            try { d = CalendarDuration.FromTimeSpan(off); }
            catch (ArgumentException) { throw IcsLines.Refuse(PimWriteProblem.InvalidValue, "An alarm offset carries whole seconds only.", "TRIGGER"); }
            lines.Add((a.RelatedToEnd ? "TRIGGER;RELATED=END:" : "TRIGGER:") + d.Raw);
        }
        else
        {
            DateTime at = a.AtUtc!.Value;
            if (at.Kind == DateTimeKind.Local) throw IcsLines.Refuse(PimWriteProblem.InvalidValue, "An alarm's AtUtc is a local time; give UTC.", "TRIGGER");
            if (at.Ticks % TimeSpan.TicksPerSecond != 0) throw IcsLines.Refuse(PimWriteProblem.InvalidValue, "An alarm's AtUtc carries whole seconds only.", "TRIGGER");
            if (a.RelatedToEnd) throw IcsLines.Refuse(PimWriteProblem.InvalidValue, "RELATED=END goes with an offset, not an absolute time.", "TRIGGER");
            lines.Add("TRIGGER;VALUE=DATE-TIME:" + at.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture));
        }
        if (a.Action == InviteAlarmAction.Display)
        {
            string desc = a.Description ?? i.Summary
                ?? throw IcsLines.Refuse(PimWriteProblem.RequiredPropertyMissing, "A display alarm needs a DESCRIPTION (RFC 5545); set Description or the invite's Summary.", "DESCRIPTION");
            lines.Add("DESCRIPTION:" + IcsLines.Text(desc, "DESCRIPTION", notes));
        }
        else if (a.Description is string ad) lines.Add("DESCRIPTION:" + IcsLines.Text(ad, "DESCRIPTION", notes));
        lines.Add("END:VALARM");
    }
}

/// <summary>
/// Writes plain calendar files (no METHOD, RFC 5545) and PUBLISH messages (RFC 5546 §3.2.1) from invites (0.3.0,
/// D-529 Q-F6). The same refusals and read-back check as <see cref="CalendarInviteWriter"/>.
/// </summary>
public static class CalendarFileWriter
{
    /// <summary>A calendar file (.ics) with every invite and its changed occurrences. DTSTART is required (no METHOD).</summary>
    public static CalendarMessage Write(IEnumerable<CalendarInvite> invites, CalendarInviteOptions options, CancellationToken cancellationToken = default)
        => Many(null, CalendarInviteWriter.Shape.File, invites, options, cancellationToken);

    /// <summary>A PUBLISH: the invites with no attendees (RFC 5546 forbids ATTENDEE; one is refused, never removed).</summary>
    public static CalendarMessage Publish(IEnumerable<CalendarInvite> invites, CalendarInviteOptions options, CancellationToken cancellationToken = default)
        => Many("PUBLISH", CalendarInviteWriter.Shape.Publish, invites, options, cancellationToken);

    private static CalendarMessage Many(string? method, CalendarInviteWriter.Shape shape, IEnumerable<CalendarInvite> invites, CalendarInviteOptions options, CancellationToken ct)
    {
        if (invites is null) throw new ArgumentNullException(nameof(invites));
        var items = new List<CalendarInviteWriter.Item>();
        CalendarInvite? root = null;
        foreach (CalendarInvite inv in invites)
        {
            CalendarInviteWriter.Check(inv, options);
            root ??= inv;
            items.Add(new(inv, shape));
            foreach (CalendarInvite ov in inv.Overrides)
            {
                if (ov.RecurrenceId is null)
                    throw IcsLines.Refuse(PimWriteProblem.RequiredPropertyMissing, "A changed occurrence in Overrides has no RecurrenceId.", "RECURRENCE-ID");
                if (!string.Equals(ov.Uid, inv.Uid, StringComparison.Ordinal))
                    throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"A changed occurrence has UID \"{ov.Uid}\", not the series' \"{inv.Uid}\".", "UID");
                foreach (KeyValuePair<string, string> kv in inv.TimeZoneDefinitions) ov.TimeZoneDefinitions.TryAdd(kv.Key, kv.Value);
                items.Add(new(ov, shape));
            }
        }
        if (root is null) throw new ArgumentException("No invite was given.", nameof(invites));
        if (method is not null)
        {
            // One message is about one UID (RFC 5546 §1.4 per component); a PUBLISH of several meetings is several messages.
            foreach (CalendarInviteWriter.Item it in items)
                if (!string.Equals(it.Invite.Uid, root.Uid, StringComparison.Ordinal))
                    throw IcsLines.Refuse(PimWriteProblem.InvalidValue, $"A PUBLISH carries one meeting (UID \"{root.Uid}\"); write \"{it.Invite.Uid}\" in its own message, or as a calendar file with Write.", "UID");
        }
        return CalendarInviteWriter.Emit(method, items, root, options, new List<PimWarning>(), ct);
    }
}

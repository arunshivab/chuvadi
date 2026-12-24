using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Calendars;

/// <summary>The answer a REPLY carries (RFC 5546 §3.2.3; PARTSTAT of RFC 5545 §3.2.12).</summary>
public enum ReplyStatus
{
    Accepted,
    Tentative,
    Declined,
}

/// <summary>Options for <see cref="CalendarReplyWriter"/>.</summary>
public sealed class CalendarReplyOptions
{
    /// <summary>Use <see cref="CalendarReplyOptions(string)"/>.</summary>
    public CalendarReplyOptions(string productId) { ProductId = productId; }

    /// <summary>
    /// PRODID of the reply (RFC 5545 requires one): the app that sends it, e.g. "-//Example Corp//Mail 2.0//EN".
    /// Required; written as TEXT (escaped).
    /// </summary>
    public string ProductId { get; set; }

    /// <summary>The replier's note ("add a note"), written as one COMMENT (TEXT, escaped), or null for none.</summary>
    public string? Comment { get; set; }

    /// <summary>
    /// The replier's name, used only when the replier is not on the invite's ATTENDEE list and their ATTENDEE line has
    /// to be added (it becomes CN, RFC 6868 escaped and quoted). An ATTENDEE line found in the invite is echoed as
    /// received and never gets this name.
    /// </summary>
    public string? AttendeeName { get; set; }

    /// <summary>
    /// For replying to one occurrence: the time-zone and recurrence options used to check that the occurrence is one of
    /// the event's (system time zones, <see cref="CalendarTimeOptions.MaxRecurrenceIterations"/>). Null: the defaults.
    /// </summary>
    public CalendarTimeOptions? TimeOptions { get; set; }
}

/// <summary>A REPLY written by <see cref="CalendarReplyWriter"/>.</summary>
public sealed class CalendarReply
{
    internal CalendarReply(string text, IReadOnlyList<PimWarning> notes)
    {
        Text = text;
        Notes = notes;
    }

    /// <summary>The iCalendar object: CRLF line ends, folded at 75 UTF-8 octets.</summary>
    public string Text { get; }

    /// <summary>
    /// <see cref="Text"/> as UTF-8 without a byte-order mark: the body of the
    /// <c>text/calendar; method=REPLY; charset=UTF-8</c> part (RFC 6047), which the app writes itself.
    /// </summary>
    public byte[] ToUtf8() => new UTF8Encoding(false).GetBytes(Text);

    /// <summary>
    /// What the writer reports without refusing: the replier's line added (<see cref="PimWarningCode.AttendeeAdded"/>),
    /// a TZID with no VTIMEZONE in the request, an override answered, a duplicate property, and so on.
    /// </summary>
    public IReadOnlyList<PimWarning> Notes { get; }

    public override string ToString() => Text;
}

/// <summary>
/// Writes an iTIP REPLY (RFC 5546 §3.2.3) to an invitation (METHOD:REQUEST): ACCEPTED, TENTATIVE or DECLINED for the
/// one replying attendee. UID, SEQUENCE, RECURRENCE-ID, ORGANIZER, the replier's ATTENDEE, DTSTART, DTEND or DURATION,
/// SUMMARY, CALSCALE and every VTIMEZONE those lines use are echoed exactly as received: each is the received line,
/// unfolded, written back with the same name, parameters (order and quotes) and value text; only the folding and the
/// line ends may differ. On the replier's ATTENDEE line only PARTSTAT is set. DTSTAMP is the time of the reply. The
/// writer never makes up a value it has to echo: when it cannot write the reply that way it throws
/// <see cref="PimWriteException"/> and writes nothing.
/// </summary>
public static class CalendarReplyWriter
{
    /// <summary>
    /// Replies to <paramref name="invite"/>: the whole event or series (a VEVENT without RECURRENCE-ID), or one changed
    /// occurrence (a VEVENT with RECURRENCE-ID, whose RECURRENCE-ID is echoed).
    /// </summary>
    /// <param name="invite">A VEVENT of a calendar read with <see cref="CalendarReader"/>, whose METHOD is REQUEST.</param>
    /// <param name="attendee">The replying user's address; "mailto:" optional. Matched without "mailto:" and ignoring case.</param>
    /// <param name="status">The answer.</param>
    /// <param name="replyTime">When the reply is made; written as DTSTAMP in UTC (there is no hidden clock).</param>
    /// <param name="options">PRODID (required), the note, and the name for an added ATTENDEE line.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public static CalendarReply Write(CalendarEvent invite, string attendee, ReplyStatus status, DateTimeOffset replyTime,
        CalendarReplyOptions options, CancellationToken cancellationToken = default)
    {
        CalendarObject calendar = Prepare(invite, attendee, options, cancellationToken);
        return Build(calendar, invite, attendee, status, replyTime, options, null, new List<PimWarning>(), cancellationToken);
    }

    /// <summary>
    /// Replies to one occurrence of a repeating event, named by the start its rule gives it
    /// (<see cref="CalendarOccurrence.OriginalStart"/>: the wall-clock time in DTSTART's zone). When the request has a
    /// changed copy of that occurrence, that copy is answered (as with the other overload, plus a
    /// <see cref="PimWarningCode.OverrideUsed"/> note). Otherwise RECURRENCE-ID is computed from the event's own DTSTART,
    /// RRULE and RDATE (minus EXDATE and EXRULE), in DTSTART's form (its TZID and VALUE parameters as written, the value
    /// in the same form); it is never made up. DTSTART and DTEND are written for that occurrence too (D-438; Outlook
    /// refuses a reply to one occurrence without DTSTART): each is the invite's own line with only its value changed,
    /// DTSTART to the occurrence's start and DTEND to its end as the rule gives it (DTSTART plus the series' length, as
    /// <see cref="CalendarRecurrence.Expand"/> works it out), in the same form. A DURATION line is echoed as received.
    /// </summary>
    /// <param name="series">The repeating VEVENT (no RECURRENCE-ID) of a calendar whose METHOD is REQUEST.</param>
    /// <param name="originalStart">The occurrence's start as the rule gives it; for an all-day event, the date.</param>
    /// <param name="attendee">The replying user's address; "mailto:" optional.</param>
    /// <param name="status">The answer.</param>
    /// <param name="replyTime">When the reply is made; written as DTSTAMP in UTC.</param>
    /// <param name="options">PRODID (required), the note, the name for an added ATTENDEE line, and the time options for the check.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="PimWriteException">
    /// <see cref="PimWriteProblem.NotAnOccurrence"/> when that start is not one of the event's occurrences (or the event
    /// does not repeat, or is itself a changed occurrence); <see cref="PimWriteProblem.OccurrenceBeyondLimit"/> when the
    /// recurrence budget ran out before reaching it.
    /// </exception>
    public static CalendarReply Write(CalendarEvent series, DateTime originalStart, string attendee, ReplyStatus status,
        DateTimeOffset replyTime, CalendarReplyOptions options, CancellationToken cancellationToken = default)
    {
        CalendarObject calendar = Prepare(series, attendee, options, cancellationToken);
        var notes = new List<PimWarning>();
        if (series.FindProperty("RECURRENCE-ID") is not null)
            throw Refuse(PimWriteProblem.NotAnOccurrence, "The event is itself one changed occurrence (it has a RECURRENCE-ID); reply to it with the overload that takes no occurrence.", "RECURRENCE-ID", series);
        if (series.Recurrence is not CalendarRecurrence recurrence)
            throw Refuse(PimWriteProblem.NotAnOccurrence, "The event does not repeat (it has no RRULE or RDATE), so it has no occurrence to reply to on its own.", null, series);
        if (series.FindProperty("DTSTART") is not CalendarProperty startLine || series.Start is not CalendarDateTime start)
            throw Refuse(PimWriteProblem.NotAnOccurrence, "The event has no DTSTART that can be read, so its occurrences cannot be worked out.", "DTSTART", series);

        DateTime target = start.IsDate ? originalStart.Date : originalStart;
        var resolver = new CalendarTimeResolver(calendar, options.TimeOptions);
        string targetText = CalendarRecurrence.Format(target, start);
        ResolvedTime startResolved = resolver.Resolve(start);
        DateTimeOffset from;
        if (startResolved.Instant is not null)
        {
            ResolvedTime t = resolver.Resolve(new CalendarDateTime(start.Kind, target, start.TimeZoneId, targetText));
            if (t.Instant is not DateTimeOffset ti)
                throw Refuse(PimWriteProblem.NotAnOccurrence, $"{targetText} cannot be placed in DTSTART's time zone.", "DTSTART", series);
            from = ti;
        }
        else from = new DateTimeOffset(DateTime.SpecifyKind(target, DateTimeKind.Unspecified), TimeSpan.Zero);

        // A changed copy names its occurrence by RECURRENCE-ID, wherever it was moved to: match that first.
        foreach (CalendarItem ov in series.Overrides)
        {
            if (ov is not CalendarEvent changedCopy || ov.RecurrenceId is not CalendarDateTime ovId) continue;
            bool same = start.IsDate || ovId.IsDate
                ? ovId.Value.Date == target.Date
                : ovId.Kind == start.Kind && ovId.TimeZoneId == start.TimeZoneId
                    ? ovId.Value == target
                    : resolver.Resolve(ovId).Instant is DateTimeOffset ri && ri.UtcDateTime == from.UtcDateTime && startResolved.Instant is not null;
            if (!same) continue;
            notes.Add(Note(PimWarningCode.OverrideUsed, $"The request has a changed copy of the occurrence {targetText} (line {changedCopy.LineNumber}); the reply answers it and echoes its RECURRENCE-ID."));
            return Build(calendar, changedCopy, attendee, status, replyTime, options, null, notes, cancellationToken);
        }

        OccurrenceResult found;
        try { found = recurrence.ExpandCore(from, from.AddTicks(1), resolver, renderRange: false, cancellationToken); }
        catch (ArgumentOutOfRangeException) { throw Refuse(PimWriteProblem.NotAnOccurrence, $"{targetText} is outside the dates the calendar can represent.", "DTSTART", series); }
        CalendarOccurrence? match = null;
        foreach (CalendarOccurrence occ in found.Occurrences)
            if ((start.IsDate ? occ.OriginalStart.Date : occ.OriginalStart) == target) { match = occ; break; }
        if (match is null)
        {
            if (found.Truncated)
                throw Refuse(PimWriteProblem.OccurrenceBeyondLimit, $"The recurrence check stopped before reaching {targetText} ({found.Reason}). Raise CalendarTimeOptions.MaxRecurrenceIterations to check further.", "RRULE", series);
            throw Refuse(PimWriteProblem.NotAnOccurrence, $"{targetText} is not an occurrence of the event" + (found.Reason is null ? "." : $" ({found.Reason})."), "RRULE", series);
        }
        if (match.Override is CalendarEvent changed)
        {
            notes.Add(Note(PimWarningCode.OverrideUsed, $"The request has a changed copy of the occurrence {targetText} (line {changed.LineNumber}); the reply answers it and echoes its RECURRENCE-ID."));
            return Build(calendar, changed, attendee, status, replyTime, options, null, notes, cancellationToken);
        }

        // RECURRENCE-ID in DTSTART's form (RFC 5545 §3.8.4.4): DTSTART's TZID and VALUE parameters as written.
        CheckEchoable(startLine, series);
        var rid = new StringBuilder("RECURRENCE-ID");
        foreach (ParameterSpan span in startLine.Spans)
            if (!span.Bare && (ContentLine.NameMatch(span.Name, "TZID") || ContentLine.NameMatch(span.Name, "VALUE")))
                rid.Append(';').Append(Decode(calendar, startLine, span.Start, span.End - span.Start, series));
        rid.Append(':').Append(targetText);

        // D-518 Q-C2: an occurrence a THISANDFUTURE override has moved is answered at its moved times; RECURRENCE-ID
        // stays the rule's start, which names it (RFC 5545 §3.8.4.4).
        DateTime written = target;
        if (recurrence.MovedByRange(target, resolver) is CalendarOccurrence moved)
        {
            written = moved.Start.Value.Value;
            match = moved;
            notes.Add(Note(PimWarningCode.OverrideUsed, $"The occurrence {targetText} follows the change made from line {moved.Range!.LineNumber} for this and later occurrences (RANGE=THISANDFUTURE); the reply gives its moved times."));
        }
        string writtenText = CalendarRecurrence.Format(written, start);

        // DTSTART and DTEND of that occurrence (D-438): the invite's lines, parameters as written, only the value changed.
        var times = new List<string> { Decode(calendar, startLine, 0, startLine.ValueStart, series) + writtenText };
        var zones = new List<string>();
        if (start.TimeZoneId is string startZone) zones.Add(startZone);
        if (series.FindProperty("DTEND") is CalendarProperty endLine)
        {
            CheckEchoable(endLine, series);
            if (series.EndValue is not CalendarDateTime seriesEnd)
                throw Refuse(PimWriteProblem.MalformedProperty, $"DTEND (line {endLine.LineNumber}) cannot be read, so the occurrence's end cannot be written.", "DTEND", series, endLine.LineNumber);
            string endText = match.End is ResolvedTime occurrenceEnd ? EndInForm(occurrenceEnd, seriesEnd, start, written, resolver) ?? ""
                : "";
            if (endText.Length == 0)
                throw Refuse(PimWriteProblem.NotAnOccurrence, $"The end of the occurrence {targetText} cannot be written exactly in DTEND's time zone.", "DTEND", series, endLine.LineNumber);
            times.Add(Decode(calendar, endLine, 0, endLine.ValueStart, series) + endText);
            if (seriesEnd.TimeZoneId is string endZone) zones.Add(endZone);
        }
        if (series.FindProperty("DURATION") is CalendarProperty durationLine)
        {
            // A moved occurrence takes the range override's length: its DURATION line when it has one.
            CalendarItem? rangeItem = match.Range;
            if (rangeItem?.FindProperty("DURATION") is CalendarProperty rangeDuration)
            {
                CheckEchoable(rangeDuration, rangeItem);
                times.Add(EchoLine(calendar, rangeDuration, rangeItem));
            }
            else
            {
                times.Add(EchoLine(calendar, durationLine, series));
                if (rangeItem is not null && rangeItem.FindProperty("DTEND") is not null)
                    notes.Add(Note(PimWarningCode.OverrideUsed, $"The change from line {rangeItem.LineNumber} gives this occurrence a DTEND, but the invite uses DURATION; the invite's DURATION is echoed, so the reply's length may differ from the moved occurrence's."));
            }
        }
        var constructed = new Occurrence(rid.ToString(), times, zones);
        return Build(calendar, series, attendee, status, replyTime, options, constructed, notes, cancellationToken);
    }

    /// <summary>Replies to one occurrence from <see cref="CalendarRecurrence.Expand"/>; see the overload with <c>originalStart</c>.</summary>
    public static CalendarReply Write(CalendarEvent series, CalendarOccurrence occurrence, string attendee, ReplyStatus status,
        DateTimeOffset replyTime, CalendarReplyOptions options, CancellationToken cancellationToken = default)
    {
        if (occurrence is null) throw new ArgumentNullException(nameof(occurrence));
        return Write(series, occurrence.OriginalStart, attendee, status, replyTime, options, cancellationToken);
    }

    private sealed class Occurrence
    {
        public Occurrence(string recurrenceId, List<string> times, List<string> zones) { RecurrenceId = recurrenceId; Times = times; Zones = zones; }
        public string RecurrenceId { get; }
        /// <summary>DTSTART, then DTEND and/or DURATION, ready to write.</summary>
        public List<string> Times { get; }
        public List<string> Zones { get; }
    }

    /// <summary>
    /// The occurrence's end in the invite's DTEND form: UTC "Z", a wall-clock time in DTEND's zone (checked by resolving it
    /// back to the same instant), or, for floating and all-day values, the wall-clock end. Null only when DTEND names
    /// another zone than DTSTART and the end cannot be written there exactly.
    /// </summary>
    internal static string? EndInForm(ResolvedTime end, CalendarDateTime seriesEnd, CalendarDateTime start, DateTime target, CalendarTimeResolver resolver)
    {
        if (end.Instant is DateTimeOffset e)
        {
            DateTime u = e.UtcDateTime;
            if (seriesEnd.Kind == CalendarDateTimeKind.Utc) return CalendarRecurrence.Format(u, seriesEnd);
            if (seriesEnd.Kind == CalendarDateTimeKind.Zoned && resolver.Resolve(seriesEnd).Instant is DateTimeOffset known)
            {
                DateTime candidate = u + (seriesEnd.Value - known.UtcDateTime);
                for (int step = 0; step < 4; step++)
                {
                    var c = new CalendarDateTime(CalendarDateTimeKind.Zoned, candidate, seriesEnd.TimeZoneId, CalendarRecurrence.Format(candidate, seriesEnd));
                    if (resolver.Resolve(c).Instant is not DateTimeOffset back) return null;
                    TimeSpan off = u - back.UtcDateTime;
                    if (off == TimeSpan.Zero) return CalendarRecurrence.Format(candidate, seriesEnd);
                    candidate += off;
                }
                // The end falls in a repeated hour (clocks going back), which a TZID wall-clock time cannot name exactly:
                // with the same zone as DTSTART, write the wall-clock end (start plus the series' wall-clock length), as
                // calendar clients do. With another zone there is no form to write it in.
                return seriesEnd.TimeZoneId == start.TimeZoneId
                    ? CalendarRecurrence.Format(target + (seriesEnd.Value - start.Value), seriesEnd)
                    : null;
            }
            // Mixed forms (a floating DTEND with a zoned DTSTART …): the series' wall-clock length.
            return CalendarRecurrence.Format(target + (seriesEnd.Value - start.Value), seriesEnd);
        }
        return CalendarRecurrence.Format(end.Value.Value, seriesEnd);
    }

    private static readonly string[] Once = { "UID", "SEQUENCE", "RECURRENCE-ID", "ORGANIZER", "DTSTART", "DTEND", "DURATION", "SUMMARY" };

    private static CalendarObject Prepare(CalendarEvent invite, string attendee, CalendarReplyOptions options, CancellationToken ct)
    {
        if (invite is null) throw new ArgumentNullException(nameof(invite));
        if (attendee is null) throw new ArgumentNullException(nameof(attendee));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (string.IsNullOrWhiteSpace(attendee)) throw new ArgumentException("The replying attendee's address is empty.", nameof(attendee));
        if (string.IsNullOrWhiteSpace(options.ProductId)) throw new ArgumentException("CalendarReplyOptions.ProductId is required (RFC 5545 PRODID).", nameof(options));
        ct.ThrowIfCancellationRequested();
        CalendarObject calendar = invite.Owner ?? throw new ArgumentException("The event does not belong to a calendar read with CalendarReader.", nameof(invite));
        if (calendar.Version?.Trim() != "2.0")
            throw Refuse(PimWriteProblem.NotICalendar20, $"The calendar's VERSION is \"{calendar.Version}\", not 2.0; a REPLY is written for iCalendar (RFC 5545) invites only.", "VERSION", invite);
        string? method = calendar.Method?.Trim();
        if (!string.Equals(method, "REQUEST", StringComparison.OrdinalIgnoreCase))
            throw Refuse(PimWriteProblem.NotARequest, method is null ? "The calendar has no METHOD, so it is not an invitation." : $"The calendar's METHOD is {method}; a REPLY answers a REQUEST only.", "METHOD", invite);
        if (invite.FindProperty("UID") is null) throw Refuse(PimWriteProblem.MissingUid, "The event has no UID, so the organiser could not match the reply.", "UID", invite);
        if (invite.FindProperty("ORGANIZER") is null) throw Refuse(PimWriteProblem.MissingOrganizer, "The event has no ORGANIZER, so there is no one to reply to.", "ORGANIZER", invite);
        return calendar;
    }

    private static CalendarReply Build(CalendarObject calendar, CalendarEvent item, string attendee, ReplyStatus status,
        DateTimeOffset replyTime, CalendarReplyOptions options, Occurrence? constructed, List<PimWarning> notes, CancellationToken ct)
    {
        if (item.FindProperty("UID") is null) throw Refuse(PimWriteProblem.MissingUid, "The event has no UID, so the organiser could not match the reply.", "UID", item);
        if (item.FindProperty("ORGANIZER") is null) throw Refuse(PimWriteProblem.MissingOrganizer, "The event has no ORGANIZER, so there is no one to reply to.", "ORGANIZER", item);
        foreach (string name in Once)
        {
            int n = item.FindProperties(name).Count;
            if (n > 1) notes.Add(Note(PimWarningCode.DuplicateProperty, $"The event has {n} {name} lines; the first (line {item.FindProperty(name)!.LineNumber}) is echoed."));
        }
        string partstat = status switch
        {
            ReplyStatus.Accepted => "ACCEPTED",
            ReplyStatus.Tentative => "TENTATIVE",
            ReplyStatus.Declined => "DECLINED",
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };
        string productId = TextValue(options.ProductId, "PRODID", item);
        string? comment = options.Comment is null ? null : TextValue(options.Comment, "COMMENT", item);

        var lines = new List<string>();
        var zones = new List<string>();
        void Echo(string name)
        {
            if (item.FindProperty(name) is CalendarProperty p)
            {
                lines.Add(EchoLine(calendar, p, item));
                if (p.GetParameter("TZID") is string tz) zones.Add(tz);
            }
        }

        Echo("UID");
        Echo("SEQUENCE");
        if (constructed is not null)
        {
            lines.Add(constructed.RecurrenceId);
            zones.AddRange(constructed.Zones);
        }
        else Echo("RECURRENCE-ID");
        Echo("ORGANIZER");
        lines.Add(AttendeeLine(calendar, item, attendee, partstat, options, notes));
        lines.Add("DTSTAMP:" + replyTime.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture));
        if (comment is not null) lines.Add("COMMENT:" + comment);
        if (constructed is null)
        {
            Echo("DTSTART");
            Echo("DTEND");
            Echo("DURATION");
        }
        else lines.AddRange(constructed.Times);
        Echo("SUMMARY");
        ct.ThrowIfCancellationRequested();

        var sb = new StringBuilder();
        LineFolder.AppendLine(sb, true, "BEGIN:VCALENDAR");
        LineFolder.AppendLine(sb, true, "PRODID:" + productId);
        LineFolder.AppendLine(sb, true, "VERSION:2.0");
        LineFolder.AppendLine(sb, true, "METHOD:REPLY");
        if (calendar.FindProperty("CALSCALE") is CalendarProperty scale) LineFolder.AppendLine(sb, true, EchoLine(calendar, scale, item));

        var written = new HashSet<CalendarTimeZone>();
        var missing = new HashSet<string>(StringComparer.Ordinal);
        foreach (string tzid in zones)
        {
            if (calendar.FindTimeZone(tzid) is CalendarTimeZone zone)
            {
                if (written.Add(zone)) EchoComponent(sb, calendar, zone, item, ct);
            }
            else if (missing.Add(tzid))
                notes.Add(Note(PimWarningCode.TimeZoneNotInRequest, $"The request has no VTIMEZONE for TZID \"{tzid}\"; the reply has none either (none is made up)."));
        }

        LineFolder.AppendLine(sb, true, "BEGIN:VEVENT");
        foreach (string line in lines) LineFolder.AppendLine(sb, true, line);
        LineFolder.AppendLine(sb, true, "END:VEVENT");
        LineFolder.AppendLine(sb, true, "END:VCALENDAR");
        return new CalendarReply(sb.ToString(), notes);
    }

    /// <summary>The replier's line: the received one with only PARTSTAT set, or (RFC 5546 allows it) a new one.</summary>
    private static string AttendeeLine(CalendarObject calendar, CalendarEvent item, string attendee, string partstat,
        CalendarReplyOptions options, List<PimWarning> notes)
    {
        string wanted = Bare(attendee);
        CalendarProperty? found = null;
        int matches = 0;
        foreach (CalendarProperty p in item.FindProperties("ATTENDEE"))
        {
            if (!string.Equals(Bare(p.Value), wanted, StringComparison.OrdinalIgnoreCase)) continue;
            matches++;
            found ??= p;
        }
        if (matches > 1) notes.Add(Note(PimWarningCode.AttendeeMatchedTwice, $"{matches} ATTENDEE lines match \"{attendee.Trim()}\"; the first (line {found!.LineNumber}) is answered."));

        if (found is null)
        {
            string uri = attendee.Trim();
            if (!HasScheme(uri)) uri = "mailto:" + uri;
            foreach (char c in uri)
                if (c < 0x20 || c == 0x7F)
                    throw Refuse(PimWriteProblem.CharacterNotWritable, "The replier's address holds a control character, which an ATTENDEE value cannot carry.", "ATTENDEE", item, character: Describe(c));
            var line = new StringBuilder("ATTENDEE");
            if (options.AttendeeName is string name)
            {
                foreach (char c in name)
                    if ((c < 0x20 && c != '\r' && c != '\n') || c == 0x7F)
                        throw Refuse(PimWriteProblem.CharacterNotWritable, "CalendarReplyOptions.AttendeeName holds a control character, which a CN parameter cannot carry.", "ATTENDEE", item, parameter: "CN", character: Describe(c));
                line.Append(";CN=\"").Append(TextCodec.CaretEncode(name)).Append('"');
            }
            line.Append(";PARTSTAT=").Append(partstat).Append(':').Append(uri);
            notes.Add(Note(PimWarningCode.AttendeeAdded, $"\"{attendee.Trim()}\" is not on the invite's ATTENDEE list (for example, invited through a group); an ATTENDEE line was added for the reply, as RFC 5546 allows."));
            return line.ToString();
        }

        CheckEchoable(found, item);
        ParameterSpan? partstatSpan = null;
        foreach (ParameterSpan span in found.Spans)
        {
            if (span.Bare || !ContentLine.NameMatch(span.Name, "PARTSTAT")) continue;
            if (partstatSpan is not null)
                throw Refuse(PimWriteProblem.MalformedProperty, $"The replier's ATTENDEE line (line {found.LineNumber}) has PARTSTAT twice; which one to set is not clear.", "ATTENDEE", item, found.LineNumber);
            partstatSpan = span;
        }
        byte[] b = found.Line;
        if (partstatSpan is ParameterSpan ps)
            return Decode(calendar, found, 0, ps.Start, item) + "PARTSTAT=" + partstat + Decode(calendar, found, ps.End, b.Length - ps.End, item);
        int colon = found.ValueStart - 1;
        return Decode(calendar, found, 0, colon, item) + ";PARTSTAT=" + partstat + Decode(calendar, found, colon, b.Length - colon, item);
    }

    /// <summary>A received component (a VTIMEZONE) line by line: its properties, then its sub-components, in received order.</summary>
    private static void EchoComponent(StringBuilder sb, CalendarObject calendar, CalendarComponent root, CalendarItem item, CancellationToken ct)
    {
        var todo = new Stack<(CalendarComponent Component, bool End)>();
        todo.Push((root, false));
        while (todo.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (c, end) = todo.Pop();
            if (end) { LineFolder.AppendLine(sb, true, "END:" + c.Name); continue; }
            LineFolder.AppendLine(sb, true, "BEGIN:" + c.Name);
            foreach (CalendarProperty p in c.Properties) LineFolder.AppendLine(sb, true, EchoLine(calendar, p, item));
            todo.Push((c, true));
            for (int i = c.Components.Count - 1; i >= 0; i--) todo.Push((c.Components[i], false));
        }
    }

    internal static string EchoLine(CalendarObject calendar, CalendarProperty p, CalendarItem item)
    {
        CheckEchoable(p, item);
        return Decode(calendar, p, 0, p.Line.Length, item);
    }

    private static void CheckEchoable(CalendarProperty p, CalendarItem item)
    {
        if (p.IsMalformed)
            throw Refuse(PimWriteProblem.MalformedProperty, $"Line {p.LineNumber} has no colon; it cannot be echoed as a valid line.", p.Name, item, p.LineNumber);
        if (p.QuotedPrintable)
            throw Refuse(PimWriteProblem.NotICalendar20, $"{p.Name} (line {p.LineNumber}) is quoted-printable (a vCalendar 1.0 form); echoing it would not be valid iCalendar.", p.Name, item, p.LineNumber);
    }

    /// <summary>Part of the received line as text; refused when the bytes are not valid in the file's encoding (never echoed as U+FFFD).</summary>
    private static string Decode(CalendarObject calendar, CalendarProperty p, int start, int length, CalendarItem item)
    {
        Encoding e = calendar.LineEncoding;
        string s = e.GetString(p.Line, start, length);
        if (s.IndexOf('�') >= 0)
        {
            byte[] back = e.GetBytes(s);
            if (!p.Line.AsSpan(start, length).SequenceEqual(back))
                throw Refuse(PimWriteProblem.MalformedProperty, $"{p.Name} (line {p.LineNumber}) holds bytes that are not valid {e.WebName}; it cannot be echoed exactly.", p.Name, item, p.LineNumber);
        }
        return s;
    }

    /// <summary>A TEXT value for PRODID or COMMENT: escaped; control characters other than line breaks and tabs are refused.</summary>
    private static string TextValue(string value, string property, CalendarItem item)
    {
        foreach (char c in value)
            if ((c < 0x20 && c != '\r' && c != '\n' && c != '\t') || c == 0x7F)
                throw Refuse(PimWriteProblem.CharacterNotWritable, $"The {property} text holds a control character, which an iCalendar TEXT value cannot carry.", property, item, character: Describe(c));
        return TextCodec.Escape(value, Dialect.ICalendar);
    }

    private static string Bare(string address)
    {
        string s = address.Trim();
        if (s.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) s = s[7..].Trim();
        return s;
    }

    /// <summary>True when the text starts with a URI scheme ("mailto:", "sip:" …).</summary>
    private static bool HasScheme(string s)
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

    private static string Describe(char c) => c switch { '\0' => "U+0000", _ => "U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) };

    private static PimWarning Note(PimWarningCode code, string message) => new(code, null, message);

    private static PimWriteException Refuse(PimWriteProblem problem, string message, string? property, CalendarItem item,
        int? line = null, string? parameter = null, string? character = null)
        => new(problem, message, 1, property, line ?? item.LineNumber, parameterName: parameter, character: character);
}

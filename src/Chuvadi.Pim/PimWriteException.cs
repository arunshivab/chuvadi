using System;

namespace Chuvadi.Pim;

/// <summary>
/// Why <see cref="Contacts.VCardWriter"/> or <see cref="Calendars.CalendarReplyWriter"/> refused to write (D-431: a writer
/// never blanks, skips or drops data, and the reply writer never makes up a value it has to echo).
/// </summary>
public enum PimWriteProblem
{
    /// <summary>A nested card (2.1 AGENT) is deeper than <c>VCardWriterOptions.MaxNestingDepth</c>. Raise the limit to write it.</summary>
    NestingTooDeep,
    /// <summary>A card is nested inside itself (directly or through other cards). It can never be written.</summary>
    NestingLoop,
    /// <summary>
    /// A property read from a malformed line (no colon) cannot be written as a valid line. For the reply writer: a line
    /// it must echo is malformed, holds bytes that are not UTF-8, or (an ATTENDEE) has PARTSTAT twice.
    /// </summary>
    MalformedProperty,
    /// <summary>A parameter value holds a character the version written cannot carry (a double quote or a line break in vCard 3.0). Write vCard 4.0, or change the value.</summary>
    CharacterNotWritable,
    /// <summary>A property has both a nested card and a text value; one property cannot carry both.</summary>
    EmbeddedCardWithValue,
    /// <summary>Reply writer: the calendar's METHOD is not REQUEST. A REPLY answers a REQUEST only (not a CANCEL, REPLY or PUBLISH).</summary>
    NotARequest,
    /// <summary>Reply writer: the event has no UID, so there is nothing to echo.</summary>
    MissingUid,
    /// <summary>Reply writer: the event has no ORGANIZER, so there is no one to reply to.</summary>
    MissingOrganizer,
    /// <summary>Reply writer: VERSION is not 2.0 (a vCalendar 1.0 file), or a line to echo is quoted-printable; echoing it would not be valid iCalendar.</summary>
    NotICalendar20,
    /// <summary>Reply writer: the date-time asked for is not an occurrence of the event (not in its RRULE/RDATE set, or removed by EXDATE), the event does not repeat, or the event is itself one changed occurrence.</summary>
    NotAnOccurrence,
    /// <summary>Reply writer: the recurrence budget (<c>CalendarTimeOptions.MaxRecurrenceIterations</c>) ran out before the date-time asked for was reached. Raise it to check further.</summary>
    OccurrenceBeyondLimit,
    /// <summary>Invite writer (0.3.0): a property RFC 5546 requires for this message is missing (named in the message).</summary>
    RequiredPropertyMissing,
    /// <summary>Invite writer: a property RFC 5546 does not allow in this message is set (for example ATTENDEE in a PUBLISH); it is never removed silently.</summary>
    PropertyNotAllowed,
    /// <summary>Invite writer: the update changes DTSTART, DTEND, DURATION, RRULE, RDATE, EXDATE or STATUS (or is a CANCEL) but SEQUENCE is not higher than the previous one (RFC 5546 §2.1.4).</summary>
    SequenceNotIncremented,
    /// <summary>Invite writer: no VTIMEZONE could be written for a TZID: the zone is unknown to the system, or its rules could not be written so that they read back exactly. Nothing is approximated.</summary>
    TimeZoneNotWritable,
    /// <summary>Invite writer: a value cannot be written as given (a control character, a bad name, both DTEND and DURATION, a value of the wrong kind); the message names it.</summary>
    InvalidValue,
}

/// <summary>
/// The writer could not write a card without losing or changing data, so it wrote nothing (D-431). The properties say
/// where: the card (one-based, in the order given), the property and its line when it was read from a file, and the
/// depth or character involved. This is a problem with the data given to the writer, not with a file.
/// </summary>
public sealed class PimWriteException : InvalidOperationException
{
    public PimWriteException(PimWriteProblem problem, string message, int cardNumber, string? propertyName = null,
        int? lineNumber = null, int? depth = null, string? parameterName = null, string? character = null)
        : base(message)
    {
        Problem = problem;
        CardNumber = cardNumber;
        PropertyName = propertyName;
        LineNumber = lineNumber;
        Depth = depth;
        ParameterName = parameterName;
        Character = character;
    }

    public PimWriteProblem Problem { get; }
    /// <summary>The top-level card, one-based, in the order the cards were given. For the reply writer, always 1 (the one event).</summary>
    public int CardNumber { get; }
    /// <summary>The property involved, as named, or null.</summary>
    public string? PropertyName { get; }
    /// <summary>The property's line in the file it was read from, or null.</summary>
    public int? LineNumber { get; }
    /// <summary>For <see cref="PimWriteProblem.NestingTooDeep"/>: the depth reached (the outermost card is 1).</summary>
    public int? Depth { get; }
    /// <summary>For <see cref="PimWriteProblem.CharacterNotWritable"/>: the parameter.</summary>
    public string? ParameterName { get; }
    /// <summary>For <see cref="PimWriteProblem.CharacterNotWritable"/>: the character, as "\"" or "line break".</summary>
    public string? Character { get; }
}

namespace Chuvadi.Pim;

/// <summary>What a <see cref="PimWarning"/> is about.</summary>
public enum PimWarningCode
{
    /// <summary>A line has no colon (or an unterminated quoted parameter). It is kept as a malformed property.</summary>
    MalformedLine,
    /// <summary>A component (VCARD, VEVENT …) was not closed before the end of the input or of its parent.</summary>
    MissingEnd,
    /// <summary>An END that matches no open BEGIN.</summary>
    UnmatchedEnd,
    /// <summary>Text outside any BEGIN … END. It is kept in the result's <c>LinesOutsideCards</c> / <c>LinesOutsideCalendars</c>.</summary>
    LineOutsideComponent,
    /// <summary>A base64 value could not be decoded. The text is kept; there is no binary data.</summary>
    InvalidBase64,
    /// <summary>A quoted-printable value has a bad "=XX" sequence. Those characters are kept as written.</summary>
    InvalidQuotedPrintable,
    /// <summary>A CHARSET parameter names an encoding that is not known. The file's encoding is used instead.</summary>
    UnknownCharset,
    /// <summary>Binary data (a photo, a logo, an attachment) is larger than the limit and was not decoded.</summary>
    BinaryOmitted,
    /// <summary>Bytes that are invalid in their encoding were read as U+FFFD.</summary>
    ReplacementCharacters,
    /// <summary>A value that should be a date, time, number or duration could not be read. Its text is kept.</summary>
    InvalidValue,
    /// <summary>Writer: a property or parameter has no counterpart in the version written and is kept as written.</summary>
    NotInTargetVersion,
    /// <summary>Writer: the form of a value or parameter was changed to the version written (the value is the same).</summary>
    FormChanged,
    /// <summary>Writer: a property the version written requires is missing. Nothing is invented.</summary>
    RequiredPropertyMissing,
    /// <summary>Scheduling (RFC 5546): a message breaks a rule for its METHOD, e.g. a REQUEST with no ORGANIZER. Shown, never acted on.</summary>
    SchedulingProblem,
    /// <summary>Reply writer: the replier was not on the invite's ATTENDEE list, so their ATTENDEE line was added (RFC 5546 allows this).</summary>
    AttendeeAdded,
    /// <summary>Reply writer: two or more ATTENDEE lines matched the replier; the first one is answered.</summary>
    AttendeeMatchedTwice,
    /// <summary>Reply writer: an echoed line names a TZID that has no VTIMEZONE in the request; none is written (none is made up).</summary>
    TimeZoneNotInRequest,
    /// <summary>Reply writer: the occurrence asked for has its own changed copy (an override) in the request; the reply answers that copy.</summary>
    OverrideUsed,
    /// <summary>
    /// A property is given more than once where one is allowed. Reply writer: the invite's first is echoed. vCard reader
    /// and writer: a second VERSION (the first is used; one VERSION line is written). vCard writer: a program-made
    /// BEGIN:VCARD or END:VCARD property, which the writer's own lines replace.
    /// </summary>
    DuplicateProperty,
    /// <summary>
    /// A recurrence rule part is kept in the rule text but does not change the dates: an x-name or a part this library
    /// does not know, SKIP without RSCALE, or a SKIP value that is not OMIT, BACKWARD or FORWARD (D-507).
    /// </summary>
    RecurrencePartIgnored,
    /// <summary>
    /// Expansion: an override has RANGE=THISANDFUTURE. It replaces its own occurrence; the later occurrences are not
    /// changed by it (D-507).
    /// </summary>
    RangeNotApplied,
    /// <summary>Expansion: an override's RECURRENCE-ID is also an EXDATE, so that occurrence and its override are left out, as EXDATE says.</summary>
    OverrideExcluded,
    /// <summary>Two overrides of the same item have the same RECURRENCE-ID; the later one is used.</summary>
    DuplicateOverride,
    /// <summary>Expansion: BYSECOND=60 (a leap second) cannot be represented; those instances are left out.</summary>
    LeapSecondSkipped,
    /// <summary>Expansion: an occurrence's end would be past the last representable date (year 9999); it has no end.</summary>
    OccurrenceEndOutOfRange,
    /// <summary>A VTIMEZONE observance (STANDARD or DAYLIGHT) has no DTSTART, TZOFFSETFROM or TZOFFSETTO; it is kept but not used to work out times.</summary>
    TimeZoneObservanceIncomplete,
    /// <summary>A VTIMEZONE observance's RRULE cannot be read or is not supported; only the observance's DTSTART (and RDATEs) are used.</summary>
    TimeZoneRuleIgnored,
    /// <summary>
    /// Expansion: the occurrences are not complete, or could not be worked out: a limit was reached, the item has no
    /// DTSTART, or a rule cannot be read or uses a calendar scale that is not expanded. The same text is in
    /// <c>OccurrenceResult.Reason</c> for the first one.
    /// </summary>
    ExpansionIncomplete,
    /// <summary>
    /// vCard 3.0 or 4.0, or iCalendar 2.0: a quoted-printable soft break ("=" at the end of a line) is followed by a
    /// folded line. It is unfolded as the version says (the space is removed, so "=" joins the next characters);
    /// quoted-printable alone (RFC 2045) would keep the space as text (D-511 PV-01, D-516 F-2). vCard 2.1 and
    /// vCalendar 1.0 read it as RFC 2045 does.
    /// </summary>
    QuotedPrintableFolded,
    /// <summary>
    /// vCard 2.1 or vCalendar 1.0: a fold's whitespace is kept in the value, as RFC 822 folding says, and here it is unusual: next to
    /// other whitespace, or at the very start of the value. A producer that added its own fold space would leave that
    /// shape. The value is kept as read (D-514).
    /// </summary>
    FoldWhitespaceKept,
    /// <summary>
    /// Organiser writers (0.3.0): something the app gave is not in the message, because the message type does not
    /// carry it: alarms in a CANCEL, the series' recurrence in a CANCEL of one occurrence, a STATUS a CANCEL replaces,
    /// changed occurrences in a CANCEL of the whole UID.
    /// </summary>
    LeftOutOfMessage,
    /// <summary>
    /// Organiser writers (0.3.0): a value is written as given, and is unusual enough that a client may treat it
    /// differently: CRLF line breaks (they read back as LF), a UID with spaces around it, an empty category.
    /// </summary>
    UnusualValueWritten,
    /// <summary>
    /// Expansion (0.3.0): an override's RECURRENCE-ID is not an occurrence of the series (RFC 5545 §3.8.4.4 requires
    /// one). The override is still shown, as written; with RANGE=THISANDFUTURE its change is still applied to the later
    /// occurrences.
    /// </summary>
    OverrideNotAnOccurrence,
    /// <summary>
    /// Expansion (0.3.0): an override's RECURRENCE-ID has a RANGE other than THISANDFUTURE (THISANDPRIOR was in RFC 2445
    /// and is not in RFC 5545). It is read as a change to that one occurrence.
    /// </summary>
    RangeNotSupported,
    /// <summary>
    /// Organiser writers (0.3.0): something not on the item itself is written because the message needs it: the
    /// attendees of the later occurrences a RANGE=THISANDFUTURE cancel covers (RFC 5546 §3.2.5, D-614 PIM-1).
    /// </summary>
    AddedToMessage,
}

/// <summary>A recoverable problem, reported instead of being hidden. Nothing is silently dropped or changed.</summary>
public sealed class PimWarning
{
    public PimWarning(PimWarningCode code, int? lineNumber, string message)
    {
        Code = code;
        LineNumber = lineNumber;
        Message = message;
    }

    /// <summary>What kind of problem.</summary>
    public PimWarningCode Code { get; }

    /// <summary>One-based physical line, when known (readers only).</summary>
    public int? LineNumber { get; }

    /// <summary>A plain-English description.</summary>
    public string Message { get; }

    public override string ToString() => LineNumber is int l ? $"Line {l}: {Code}: {Message}" : $"{Code}: {Message}";
}

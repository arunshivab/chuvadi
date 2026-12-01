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
    /// <summary>Reply writer: the invite has a property more than once where RFC 5545 allows one; the first is echoed.</summary>
    DuplicateProperty,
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

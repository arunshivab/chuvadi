using System;
using System.IO;

namespace Chuvadi.Pim;

/// <summary>
/// The input cannot be read as a vCard or iCalendar file: there is no <c>BEGIN:VCARD</c> / <c>BEGIN:VCALENDAR</c> at
/// all, or (with <c>Strict</c>) any problem the lenient reader would otherwise report as a <see cref="PimWarning"/>.
/// Base of <see cref="PimLimitExceededException"/>, so one catch handles both.
/// </summary>
public class PimFormatException : IOException
{
    /// <summary>One-based physical line of the problem, when known.</summary>
    public int? LineNumber { get; }

    public PimFormatException(string message) : base(message) { }

    public PimFormatException(string message, Exception? innerException) : base(message, innerException) { }

    public PimFormatException(string message, int? lineNumber, Exception? innerException = null)
        : base(lineNumber is int l ? $"Line {l}: {message}" : message, innerException)
    {
        LineNumber = lineNumber;
    }
}

/// <summary>A reader limit was exceeded. Nothing is returned.</summary>
public sealed class PimLimitExceededException : PimFormatException
{
    /// <summary>The options property that was exceeded, e.g. "MaxCards".</summary>
    public string LimitName { get; }

    /// <summary>The configured limit.</summary>
    public long Limit { get; }

    /// <summary>The value reached when the limit was detected.</summary>
    public long Actual { get; }

    public PimLimitExceededException(string limitName, long limit, long actual, int? lineNumber = null)
        : base($"{limitName} exceeded ({actual} > {limit}).", lineNumber)
    {
        LimitName = limitName;
        Limit = limit;
        Actual = actual;
    }
}

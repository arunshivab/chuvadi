using System;
using System.IO;

namespace Chuvadi.Structured;

/// <summary>
/// The input is not well-formed XML or JSON, is in an encoding that is not allowed (or has bytes that are invalid in
/// its encoding), holds a DTD, is a compressed container that cannot be read, or (for <see cref="Reports.MailReports"/>) is not
/// a report of the expected kind. The lower-level exception (<see cref="System.Xml.XmlException"/>,
/// <see cref="System.Text.Json.JsonException"/>, a Chuvadi.Zip exception, <see cref="InvalidDataException"/>), when
/// there is one, is the <see cref="Exception.InnerException"/>. Base of <see cref="StructuredLimitExceededException"/>,
/// so one catch handles both.
/// </summary>
public class StructuredFormatException : IOException
{
    /// <summary>One-based line of the problem in the decoded text, when known.</summary>
    public int? LineNumber { get; }

    /// <summary>One-based position within <see cref="LineNumber"/>, when known.</summary>
    public int? LinePosition { get; }

    public StructuredFormatException(string message) : base(message) { }

    public StructuredFormatException(string message, Exception? innerException) : base(message, innerException) { }

    public StructuredFormatException(string message, int? lineNumber, int? linePosition, Exception? innerException = null)
        : base(message, innerException)
    {
        LineNumber = lineNumber;
        LinePosition = linePosition;
    }
}

/// <summary>A <see cref="StructuredReadLimits"/> limit was exceeded. Nothing is returned.</summary>
public sealed class StructuredLimitExceededException : StructuredFormatException
{
    /// <summary>The <see cref="StructuredReadLimits"/> property that was exceeded, e.g. "MaxDepth".</summary>
    public string LimitName { get; }

    /// <summary>The configured limit.</summary>
    public long Limit { get; }

    /// <summary>The value reached when the limit was detected (at least <see cref="Limit"/> + 1, or the ratio reached).</summary>
    public long Actual { get; }

    public StructuredLimitExceededException(string limitName, long limit, long actual)
        : this(limitName, limit, actual, null) { }

    public StructuredLimitExceededException(string limitName, long limit, long actual, Exception? innerException)
        : base($"{limitName} exceeded ({actual} > {limit}).", innerException)
    {
        LimitName = limitName;
        Limit = limit;
        Actual = actual;
    }
}

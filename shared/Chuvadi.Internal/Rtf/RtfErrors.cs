using System;

namespace Chuvadi.Internal.Rtf;

/// <summary>Why <see cref="RtfTokenizer"/> stopped. Each library maps these to its own public exceptions.</summary>
internal enum RtfError
{
    /// <summary>A <c>\'</c> escape not followed by two hex digits.</summary>
    InvalidHexEscape = 1,
    /// <summary>A control word longer than 32 letters (RTF 1.9.1's maximum).</summary>
    ControlWordTooLong,
    /// <summary>A numeric parameter with more than 10 digits or outside the 32-bit range.</summary>
    InvalidParameter,
    /// <summary><c>\binN</c> with a negative N, or N past the end of the input.</summary>
    InvalidBinary,
    /// <summary>A <c>}</c> with no open group.</summary>
    UnbalancedGroupEnd,
    /// <summary>A <see cref="RtfLimits"/> value was exceeded (see <see cref="RtfLimitExceededException"/>).</summary>
    LimitExceeded,
}

/// <summary>The limit named by an <see cref="RtfLimitExceededException"/>.</summary>
internal enum RtfLimit
{
    InputBytes = 1,
    GroupDepth,
    Tokens,
    BinaryBytes,
}

/// <summary>RTF that <see cref="RtfTokenizer"/> cannot read safely. Internal: callers map it at their package boundary.</summary>
internal class RtfFormatException : Exception
{
    public RtfFormatException(RtfError error, string message, long offset)
        : base(message + " (at byte " + offset + ")")
    {
        Error = error;
        Offset = offset;
    }

    public RtfError Error { get; }

    /// <summary>The byte offset in the input where the problem starts.</summary>
    public long Offset { get; }
}

/// <summary>An <see cref="RtfLimits"/> value was exceeded. <see cref="RtfFormatException.Error"/> is <see cref="RtfError.LimitExceeded"/>.</summary>
internal sealed class RtfLimitExceededException : RtfFormatException
{
    public RtfLimitExceededException(RtfLimit limit, long maximum, long actual, long offset)
        : base(RtfError.LimitExceeded, "The RTF exceeds the " + limit + " limit: " + actual + " against a maximum of " + maximum + ".", offset)
    {
        Limit = limit;
        Maximum = maximum;
        Actual = actual;
    }

    public RtfLimit Limit { get; }
    public long Maximum { get; }
    public long Actual { get; }
}

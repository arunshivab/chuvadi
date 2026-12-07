namespace Chuvadi.Pim;

/// <summary>Where the file's encoding came from.</summary>
public enum EncodingSource
{
    /// <summary>A byte-order mark.</summary>
    ByteOrderMark,
    /// <summary>The caller's <c>Encoding</c> option (for example the MIME charset).</summary>
    Caller,
    /// <summary>The format requires UTF-8 (vCard 4.0, iCalendar).</summary>
    Specification,
    /// <summary>The bytes are valid UTF-8.</summary>
    Utf8Check,
    /// <summary>The bytes are not valid UTF-8, so the fallback encoding (default Windows-1252) was used.</summary>
    Fallback,
    /// <summary>The input was a string, already decoded by the caller.</summary>
    Text,
}

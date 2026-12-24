using System;

namespace Chuvadi.Mail.Mapi;

/// <summary>
/// Property value types ([MS-OXCDATA] 2.11.1). A type this enum does not name is still read and kept: the
/// property's <see cref="MapiPropertyType"/> then holds the raw number.
/// </summary>
public enum MapiPropertyType : ushort
{
    Unspecified = 0x0000,
    Null = 0x0001,
    Integer16 = 0x0002,
    Integer32 = 0x0003,
    Floating32 = 0x0004,
    Floating64 = 0x0005,
    Currency = 0x0006,
    FloatingTime = 0x0007,
    ErrorCode = 0x000A,
    Boolean = 0x000B,
    Object = 0x000D,
    Integer64 = 0x0014,
    String8 = 0x001E,
    String = 0x001F,
    Time = 0x0040,
    Guid = 0x0048,
    ServerId = 0x00FB,
    Restriction = 0x00FD,
    RuleAction = 0x00FE,
    Binary = 0x0102,
    MultipleInteger16 = 0x1002,
    MultipleInteger32 = 0x1003,
    MultipleFloating32 = 0x1004,
    MultipleFloating64 = 0x1005,
    MultipleCurrency = 0x1006,
    MultipleFloatingTime = 0x1007,
    MultipleInteger64 = 0x1014,
    MultipleString8 = 0x101E,
    MultipleString = 0x101F,
    MultipleTime = 0x1040,
    MultipleGuid = 0x1048,
    MultipleBinary = 0x1102,
}

/// <summary>
/// Notes about how a property value was read. They only describe; the value is never changed to hide them, and the
/// exact stored bytes are always available from <c>GetRawBytes</c>.
/// </summary>
[Flags]
public enum MapiValueWarnings
{
    None = 0,
    /// <summary>A Unicode string had an odd number of bytes; the last byte is not part of the string.</summary>
    OddByteCount = 1,
    /// <summary>An 8-bit string was decoded with <see cref="MapiReaderOptions.FallbackCodePage"/>, because the file
    /// names no code page or names one this platform cannot decode.</summary>
    CodePageFallback = 2,
    /// <summary>Bytes of an 8-bit string did not decode in its code page and show as U+FFFD in the string.</summary>
    InvalidBytesReplaced = 4,
    /// <summary>The stored string ends with a NUL character that the format does not define as a terminator. It is
    /// kept in the string.</summary>
    TrailingNull = 8,
    /// <summary>A time value is outside the range .NET can represent; the typed value is null.</summary>
    TimeOutOfRange = 16,
}

/// <summary>Things about an attachment's file name worth showing to a user. The name itself is never changed.</summary>
[Flags]
public enum MapiFileNameWarnings
{
    None = 0,
    /// <summary>The name contains '/' or '\'.</summary>
    PathSeparator = 1,
    /// <summary>A path segment of the name is "..".</summary>
    DotDotSegment = 2,
    /// <summary>The name is rooted: it starts with a separator, a drive letter and colon, or "\\".</summary>
    Rooted = 4,
    /// <summary>The name contains a control character (U+0000 to U+001F, U+007F to U+009F).</summary>
    ControlCharacter = 8,
    /// <summary>The name contains a bidirectional control character (for example U+202E RIGHT-TO-LEFT OVERRIDE),
    /// which can make "report‮fdp.exe" display as "reportexe.pdf".</summary>
    BidiControl = 16,
    /// <summary>The name, or its part before the first dot, is a Windows device name (CON, PRN, AUX, NUL, COM0 to
    /// COM9, LPT0 to LPT9, also with superscript digits).</summary>
    WindowsDeviceName = 32,
    /// <summary>The name ends with a dot or a space.</summary>
    TrailingDotOrSpace = 64,
    /// <summary>The long name and the short (8.3) name have different extensions.</summary>
    LongAndShortNameDiffer = 128,
    /// <summary>The attachment's MIME type is a well-known type whose usual extensions do not include the name's
    /// extension (for example "application/pdf" with "invoice.exe").</summary>
    ExtensionDiffersFromMimeType = 256,
    /// <summary>The attachment has no file name, or an empty one.</summary>
    Empty = 512,
    /// <summary>The name contains a character Windows does not allow in file names: ':', '*', '?', '"', '&lt;',
    /// '&gt;' or '|'. (A ':' can also name an NTFS alternate data stream.)</summary>
    WindowsInvalidCharacter = 1024,
    /// <summary>The name hides its real extension behind a run of 8 or more blank characters before the last dot (spaces,
    /// other Unicode spaces, or zero-width characters), as in "invoice.pdf" + 60 spaces + ".exe": a client that shows
    /// the start of the name shows "invoice.pdf" (D-511, MP-01). From D-523 also a run further left when the text before it
    /// already ends in an extension ("invoice.pdf" + 60 spaces + "a.exe"); the Braille blank (U+2800), the soft hyphen
    /// (U+00AD) and other invisible characters count as blanks. A gap inside an ordinary name is not flagged.</summary>
    PaddedName = 2048,
    /// <summary>The attachment's display name (PidTagDisplayName), which many clients list, ends in a different
    /// extension than its file name: "invoice.pdf" over "invoice.exe" (D-511, MP-02). A display name with no extension
    /// is flagged only when the file name's extension is one Windows runs or installs, such as "invoice" over
    /// "invoice.exe" (D-518); so the subject Outlook shows for an attached message (.msg, .eml) is not flagged.</summary>
    DisplayNameDiffers = 4096,
}

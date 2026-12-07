using System;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.Legacy;

/// <summary>
/// An .xls file that can't be read: damaged, not an Excel 97-2003 (BIFF8) workbook (an Excel 5.0/95 file, a Word or
/// PowerPoint file, an encrypted xlsx), or password-protected in a way this version can't open (<see cref="IsPasswordProtected"/>). See
/// <see cref="SpreadsheetFormatException"/>, its base, shared with the xlsx, .ods and CSV readers.
/// </summary>
[Serializable]
public sealed class XlsFormatException : SpreadsheetFormatException
{
    public XlsFormatException(string message) : base(message) { }
    public XlsFormatException(string message, Exception innerException) : base(message, innerException) { }

    /// <summary>True when the file is password-protected (it has a FILEPASS record) but can't be opened: it uses XOR
    /// obfuscation, which this version doesn't read, or its encryption header is damaged. (A missing or wrong password
    /// for a file that can be opened is <see cref="XlsxPasswordRequiredException"/> instead.)</summary>
    public bool IsPasswordProtected { get; init; }
}

/// <summary>An .xls file exceeded a read limit. See <see cref="SpreadsheetLimitExceededException"/>.</summary>
[Serializable]
public sealed class XlsLimitExceededException : SpreadsheetLimitExceededException
{
    public XlsLimitExceededException(string limitName, double limit, double actual, string detail)
        : base("XlsxReaderOptions", limitName, limit, actual, detail, null) { }
    public XlsLimitExceededException(string limitName, double limit, double actual, string detail, Exception innerException)
        : base("XlsxReaderOptions", limitName, limit, actual, detail, innerException) { }
}

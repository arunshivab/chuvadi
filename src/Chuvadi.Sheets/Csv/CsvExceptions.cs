using System;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.Csv;

/// <summary>
/// Since 2.3.0: a CSV file that can't be read as asked: a quote that breaks RFC 4180 under
/// <see cref="CsvQuoteMode.Strict"/>, or more records or fields than a worksheet holds in <c>Workbook.LoadCsv</c>.
/// See <see cref="SpreadsheetFormatException"/>.
/// </summary>
[Serializable]
public sealed class CsvFormatException : SpreadsheetFormatException
{
    /// <summary>The 1-based line the problem is on, or 0 when it is not tied to a line.</summary>
    public long LineNumber { get; }

    public CsvFormatException(string message, long lineNumber = 0) : base(message) { LineNumber = lineNumber; }
    public CsvFormatException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>Since 2.3.0: a CSV file exceeded a <see cref="CsvReaderOptions"/> limit. See
/// <see cref="SpreadsheetLimitExceededException"/>.</summary>
[Serializable]
public sealed class CsvLimitExceededException : SpreadsheetLimitExceededException
{
    public CsvLimitExceededException(string limitName, double limit, double actual, string detail)
        : base("CsvReaderOptions", limitName, limit, actual, detail, null) { }
    public CsvLimitExceededException(string limitName, double limit, double actual, string detail, Exception innerException)
        : base("CsvReaderOptions", limitName, limit, actual, detail, innerException) { }
}

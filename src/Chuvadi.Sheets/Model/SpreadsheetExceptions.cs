using System;
using System.IO;

namespace Chuvadi.Sheets.Model;

/// <summary>
/// Since 2.3.0: the base of every "this file is not a valid spreadsheet of its kind" error the Sheets packages throw,
/// whatever the format: <see cref="XlsxFormatException"/>, <c>CsvFormatException</c>, <see cref="OdsFormatException"/>
/// and, in Chuvadi.Sheets.Legacy, <c>XlsFormatException</c>. Catch this to handle a malformed file of any format in one
/// place; catch the format's own type to tell them apart. The lower-level error, when there is one, is the
/// <see cref="Exception.InnerException"/>.
/// </summary>
[Serializable]
public class SpreadsheetFormatException : Exception
{
    public SpreadsheetFormatException(string message) : base(message) { }
    public SpreadsheetFormatException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// Since 2.3.0: the base of every "a read limit was exceeded" error the Sheets packages throw, whatever the format:
/// <see cref="XlsxLimitExceededException"/>, <c>CsvLimitExceededException</c>, <see cref="OdsLimitExceededException"/>
/// and, in Chuvadi.Sheets.Legacy, <c>XlsLimitExceededException</c>. Derives from <see cref="IOException"/>, as
/// <see cref="XlsxLimitExceededException"/> always has.
/// </summary>
[Serializable]
public class SpreadsheetLimitExceededException : IOException
{
    /// <summary>The option that was exceeded, e.g. "MaxRowsPerSheet".</summary>
    public string LimitName { get; }

    /// <summary>The configured limit.</summary>
    public double Limit { get; }

    /// <summary>The value that exceeded it (as far as known when the check failed).</summary>
    public double Actual { get; }

    /// <summary>The options class the limit is set on, e.g. "XlsxReaderOptions" (null when not known).</summary>
    public string? OptionsTypeName { get; }

    public SpreadsheetLimitExceededException(string limitName, double limit, double actual, string detail)
        : this(null, limitName, limit, actual, detail, null) { }

    public SpreadsheetLimitExceededException(string limitName, double limit, double actual, string detail, Exception innerException)
        : this(null, limitName, limit, actual, detail, innerException) { }

    /// <summary>
    /// For the format exceptions: the message names the option on <paramref name="optionsTypeName"/>, its value, the
    /// value found, and how to raise it, e.g. "XlsxReaderOptions.MaxCells exceeded (4,000,001 &gt; 4,000,000): sheet
    /// 'Data'. To read this file, raise XlsxReaderOptions.MaxCells, or set it to null; for a file you trust, use
    /// XlsxReaderOptions.ForTrustedInput(), which lifts every limit."
    /// </summary>
    protected SpreadsheetLimitExceededException(string? optionsTypeName, string limitName, double limit, double actual,
        string detail, Exception? innerException)
        : base(BuildMessage(optionsTypeName, limitName, limit, actual, detail), innerException)
    {
        OptionsTypeName = optionsTypeName;
        Detail = detail;
        LimitName = limitName;
        Limit = limit;
        Actual = actual;
    }

    /// <summary>The detail part of the message (where the limit was met), for re-wrapping in another format's type.</summary>
    internal string Detail { get; }

    private static string BuildMessage(string? optionsType, string limitName, double limit, double actual, string detail)
    {
        string option = optionsType is null ? limitName : optionsType + "." + limitName;
        string text = $"{option} exceeded ({Number(actual)} > {Number(limit)}): {detail.TrimEnd().TrimEnd('.')}.";
        if (optionsType is null) return text;
        return text + $" To read this file, raise {option}, or set it to null; for a file you trust, use "
                    + $"{optionsType}.ForTrustedInput(), which lifts every limit.";
    }

    private static string Number(double v) =>
        v == Math.Floor(v) && Math.Abs(v) < 1e15
            ? v.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture)
            : v.ToString("#,0.##", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Since 2.3.0: an OpenDocument spreadsheet (.ods) that can't be read. See <see cref="SpreadsheetFormatException"/>.</summary>
[Serializable]
public sealed class OdsFormatException : SpreadsheetFormatException
{
    public OdsFormatException(string message) : base(message) { }
    public OdsFormatException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>Since 2.3.0: an .ods file exceeded a read limit. See <see cref="SpreadsheetLimitExceededException"/>.</summary>
[Serializable]
public sealed class OdsLimitExceededException : SpreadsheetLimitExceededException
{
    public OdsLimitExceededException(string limitName, double limit, double actual, string detail)
        : base("XlsxReaderOptions", limitName, limit, actual, detail, null) { }
    public OdsLimitExceededException(string limitName, double limit, double actual, string detail, Exception innerException)
        : base("XlsxReaderOptions", limitName, limit, actual, detail, innerException) { }
}

using System;
using System.IO;
using System.Xml;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.Internal;

/// <summary>
/// Since 2.0.0, every error caused by a malformed file reaches the caller as one type,
/// <see cref="XlsxFormatException"/>, with the original exception as its InnerException.
/// The public read entry points (XlsxReader.Open, row enumeration, the SheetReader part readers,
/// ReadChartSheet, Workbook.Load and the lazy image loaders) pass their errors through here.
/// Limits, passwords, cancellation and caller mistakes keep their own exception types.
/// </summary>
internal static class MalformedInput
{
    /// <summary>True for the exceptions a malformed file produces.</summary>
    internal static bool Is(Exception ex) => ex switch
    {
        XlsxFormatException => false,                       // already the public type
        XmlException => true,                               // malformed XML in a part
        InvalidDataException => true,                       // corrupt zip, missing part, corrupt encrypted package (since 2.3.0 MaxPartBytes is XlsxLimitExceededException)
        EndOfStreamException => true,                       // truncated data
        FormatException => true,                            // 2.2.1 (S-16): a value the file stores in the wrong form (base64, number)
        InsufficientExecutionStackException => true,        // 2.2.1 (P1): nesting the stack cannot hold (see FreshStack)
        _ => false,
    };

    internal static XlsxFormatException Wrap(Exception ex)
        => new("The file is not a valid xlsx workbook: " + ex.Message, ex);


    internal static T Run<T>(Func<T> body)
    {
        try { return body(); }
        catch (Exception ex) when (Is(ex)) { throw Wrap(ex); }
    }
}

using System;
using System.IO;
using Chuvadi.Sheets.Internal;

namespace Chuvadi.Sheets.Model;

public sealed partial class Workbook
{
    /// <summary>
    /// Since 2.3.0: loads an OpenDocument spreadsheet (.ods, also .ots), as LibreOffice, Excel and others save it.
    /// <para>
    /// <b>Values, never formulas.</b> A cell holds the result the file stores (a number, date, time, boolean, text or
    /// error text); its formula is not read and nothing is evaluated, so <see cref="Cell.Formula"/> stays null.
    /// <see cref="Cell.DisplayText"/> is the text the file itself shows for the cell ("1,234.50", "15-03-2026").
    /// </para>
    /// <para>
    /// Also read: sheet names and hidden sheets, merges, column widths (in Excel's character units, converted from the
    /// file's lengths), custom row heights, hidden rows and columns, comments and hyperlinks (stored, never followed),
    /// and whether the file holds macros (<see cref="HasMacros"/>; never run). Not read: styles other than widths and
    /// heights (fonts, fills, borders, number formats), charts, images and pivot tables.
    /// </para>
    /// <para>
    /// The <see cref="XlsxReaderOptions"/> limits apply as for xlsx (the zip limits, <see cref="XlsxReaderOptions.MaxCells"/>
    /// and <see cref="XlsxReaderOptions.MaxRowsPerSheet"/>, both counting repeated rows and cells), and are on by default;
    /// repeat counts are checked before anything is expanded. Cells beyond Excel's grid are left out and reported in
    /// <see cref="LoadWarnings"/>.
    /// </para>
    /// </summary>
    /// <exception cref="OdsFormatException">Not an OpenDocument spreadsheet, damaged, or password-protected (encrypted
    /// .ods files are not supported).</exception>
    /// <exception cref="OdsLimitExceededException">A read limit was exceeded.</exception>
    public static Workbook LoadOds(string path, XlsxReaderOptions? options = null)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return LoadOds(fs, options);
    }

    /// <summary>Since 2.3.0: as <see cref="LoadOds(string, XlsxReaderOptions?)"/>, from a stream (left open; it need
    /// not be seekable).</summary>
    public static Workbook LoadOds(Stream input, XlsxReaderOptions? options = null)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        var o = options?.Clone() ?? new XlsxReaderOptions();
        var wb = OdsLoader.Load(input, o);
        if (o.DisplayCulture is not null) wb.DisplayCulture = o.DisplayCulture;
        return wb;
    }
}

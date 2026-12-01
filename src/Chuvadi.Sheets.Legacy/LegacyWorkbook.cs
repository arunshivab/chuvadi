using System;
using System.IO;
using Chuvadi.Internal.Cfb;
using Chuvadi.Sheets.Legacy.Internal;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.Legacy;

/// <summary>
/// Reads Excel 97-2003 workbooks (.xls, BIFF8) into the Chuvadi.Sheets <see cref="Workbook"/> model, so everything
/// downstream (display text, the renderers, saving as .xlsx) works unchanged. An opt-in package: an app that never
/// sees .xls files doesn't carry the code.
/// <para>
/// <b>Values, never formulas.</b> A formula cell holds the result Excel saved with the file (a number, text, boolean
/// or error text); the formula is not read and nothing is evaluated, so <see cref="Cell.Formula"/> stays null.
/// </para>
/// <para>
/// Also read: sheet names and hidden sheets, number formats (so <see cref="Cell.DisplayText"/> shows what Excel
/// shows), dates (as <see cref="DateTime"/> when the format is a date, in either date system), merged cells, column
/// widths, custom row heights, hidden rows and columns, and whether the file holds macros
/// (<see cref="Workbook.HasMacros"/>; never run). Not read in this version: fonts, fills and borders, comments,
/// hyperlinks, pictures, charts, data validation and conditional formats.
/// </para>
/// <para>
/// <b>Passwords.</b> A password-protected file opens with its password (<see cref="Load(string, string?)"/>): RC4 and
/// RC4 CryptoAPI, the two schemes of Excel 97-2003 files, through Chuvadi's shared decryptor. XOR obfuscation is not read.
/// </para>
/// <para>
/// The <see cref="XlsxReaderOptions"/> limits apply and are on by default: <see cref="XlsxReaderOptions.MaxTotalUncompressedBytes"/>
/// bounds the file, <see cref="XlsxReaderOptions.MaxPartBytes"/> the workbook stream,
/// <see cref="XlsxReaderOptions.MaxPackageEntries"/> the compound file's directory, plus
/// <see cref="XlsxReaderOptions.MaxCells"/>, <see cref="XlsxReaderOptions.MaxRowsPerSheet"/> and the
/// <see cref="XlsxReaderOptions.CancellationToken"/>. The compound file is checked by the shared hardened reader
/// before any stream is read.
/// </para>
/// </summary>
public static class LegacyWorkbook
{
    /// <summary>Loads an .xls file with the default limits. (The overloads mirror <see cref="Workbook.Load(string)"/>.)</summary>
    /// <exception cref="XlsFormatException">Damaged, or not a BIFF8 workbook (the message names what it is); also, with
    /// <see cref="XlsFormatException.IsPasswordProtected"/> set, a protected file whose scheme isn't supported (XOR
    /// obfuscation) or whose encryption header is damaged.</exception>
    /// <exception cref="XlsxPasswordRequiredException">The file is password-protected and no password was given, or the
    /// password is wrong (the same exception as for an encrypted .xlsx).</exception>
    /// <exception cref="XlsLimitExceededException">A read limit was exceeded.</exception>
    public static Workbook Load(string path) => Load(path, null, null);

    /// <summary>
    /// Loads an .xls file that may be password-protected. Both encryption schemes of Excel 97-2003 files are read: RC4
    /// (Office 97-2000, and LibreOffice today) and RC4 CryptoAPI (Excel 2002 and later), 40 to 128-bit keys. The password
    /// is used exactly as given, up to 255 characters; a password over 15 characters is then also tried cut to its first
    /// 15, because LibreOffice (like Word 97-2003) keys a long password from those only. Excel's built-in default
    /// password, which Excel uses for some
    /// write-protected workbooks, is tried too, so those open without a password, as in Excel. XOR obfuscation, the
    /// oldest scheme, is not supported. A password given for a file that isn't protected is ignored, as for .xlsx.
    /// </summary>
    public static Workbook Load(string path, string? password) => Load(path, password, null);

    /// <summary>As <see cref="Load(string, string?)"/>, with read limits.</summary>
    public static Workbook Load(string path, string? password, XlsxReaderOptions? options)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        CheckPassword(password);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Load(fs, password, options);
    }

    /// <summary>Loads an .xls file from a stream (left open; it need not be seekable, in which case it is copied into
    /// memory within <see cref="XlsxReaderOptions.MaxTotalUncompressedBytes"/>).</summary>
    public static Workbook Load(Stream input) => Load(input, null, null);

    /// <summary>As <see cref="Load(Stream)"/>, with read limits.</summary>
    public static Workbook Load(Stream input, XlsxReaderOptions? options) => Load(input, null, options);

    /// <summary>As <see cref="Load(string, string?)"/>, from a stream (left open), with read limits.</summary>
    public static Workbook Load(Stream input, string? password, XlsxReaderOptions? options)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        CheckPassword(password);
        return XlsLoader.Load(input, password, options ?? new XlsxReaderOptions());   // read only, never changed
    }

    private static void CheckPassword(string? password)
    {
        if (password is { Length: > 255 })
            throw new ArgumentException("An .xls password has at most 255 characters.", nameof(password));
    }

    /// <summary>
    /// True when the first bytes of a seekable stream are a compound file with a "Workbook" stream (an Excel 97-2003
    /// workbook, possibly password-protected). Reads only the header and the directory; the position is restored.
    /// False for anything else, including a damaged file.
    /// </summary>
    public static bool IsLegacyWorkbook(Stream input)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (!input.CanSeek) throw new ArgumentException("The stream must be seekable.", nameof(input));
        long start = input.Position;
        try
        {
            if (!CfbReader.IsCompoundFile(input)) return false;
            input.Position = start;
            using var cfb = CfbReader.Open(input, new CfbLimits(), leaveOpen: true);
            return cfb.Find("Workbook") is { IsStream: true };
        }
        catch (CfbFormatException) { return false; }
        catch (EndOfStreamException) { return false; }
        finally { input.Position = start; }
    }

    /// <summary>As <see cref="IsLegacyWorkbook(Stream)"/>, for a file.</summary>
    public static bool IsLegacyWorkbook(string path)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return IsLegacyWorkbook(fs);
    }
}

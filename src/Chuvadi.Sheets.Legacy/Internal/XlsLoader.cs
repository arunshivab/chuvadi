using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Chuvadi.Internal.Cfb;
using Chuvadi.Internal.Crypto.Binary;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.Legacy.Internal;

/// <summary>
/// Reads the BIFF8 "Workbook" stream of an .xls file into a <see cref="Workbook"/>, through Chuvadi.Sheets' public
/// API only. Values only: a FORMULA record gives its cached result, the formula is never read and nothing is evaluated.
/// Also read: sheet names and visibility, number formats (so DisplayText shows what Excel shows), merges, column widths,
/// custom row heights, hidden rows and columns, the 1904 date system, and whether the file holds macros.
/// </summary>
internal sealed class XlsLoader
{
    private const int MaxColInfoPerSheet = 1024;   // Excel writes at most one per column (256)

    /// <summary>Excel's built-in password: it encrypts some write-protected workbooks with it and opens them without
    /// asking ([MS-OFFCRYPTO] 2.3.6.2). Tried when no password is given, or after the given one.</summary>
    internal const string DefaultPassword = "VelvetSweatshop";

    /// <summary>The binary formats' old password length: LibreOffice (and Word 97-2003) key a longer password from its first
    /// 15 characters only, so a longer password is tried in full first, then cut to this.</summary>
    internal const int LegacyPasswordLength = 15;

    private readonly XlsxReaderOptions _o;
    private readonly string? _password;
    private readonly CancellationToken _ct;
    private BiffStream _biff = null!;
    private readonly List<string> _sst = new();
    private readonly Dictionary<int, string> _formats = new();
    private readonly List<int> _xfFormat = new();          // XF index → number format id
    private readonly Dictionary<int, (CellStyle? Style, bool IsDate)> _xfCache = new();
    private bool _date1904;
    private long _cells;
    private long _bytesProcessed;
    private Workbook _wb = null!;

    private XlsLoader(XlsxReaderOptions o, string? password)
    {
        _o = o;
        _password = password;
        _ct = o.CancellationToken;
    }

    public static Workbook Load(Stream input, string? password, XlsxReaderOptions options)
    {
        var loader = new XlsLoader(options, password);
        try
        {
            return loader.Run(input);
        }
        catch (CfbLimitExceededException ex)
        {
            var (name, limit) = loader.MapLimit(ex.Limit, ex.Maximum);
            throw new XlsLimitExceededException(name, limit, ex.Actual, ex.Message, ex);
        }
        catch (OfficeBinaryEncryptionException ex)
        {
            throw new XlsFormatException("The file's encryption header can't be read: " + ex.Message, ex) { IsPasswordProtected = true };
        }
        catch (CfbFormatException ex)
        {
            throw new XlsFormatException("The file is not a valid compound file: " + ex.Message, ex);
        }
        catch (EndOfStreamException ex)
        {
            throw new XlsFormatException("The file is truncated: " + ex.Message, ex);
        }
        catch (ArgumentException ex)
        {
            // A value the workbook model can't hold (found by fuzzing); the file is damaged, not the caller wrong.
            throw new XlsFormatException("The file holds a value a workbook can't take: " + ex.Message, ex);
        }
    }

    private (string Name, double Limit) MapLimit(CfbLimit limit, long maximum) => limit switch
    {
        CfbLimit.InputBytes => (nameof(XlsxReaderOptions.MaxTotalUncompressedBytes), maximum),
        CfbLimit.StreamBytes => (nameof(XlsxReaderOptions.MaxPartBytes), maximum),
        CfbLimit.DirectoryEntries => (nameof(XlsxReaderOptions.MaxPackageEntries), maximum),
        _ => ("Cfb" + limit, maximum),
    };

    private Workbook Run(Stream input)
    {
        _ct.ThrowIfCancellationRequested();
        Stream s = input;
        if (!input.CanSeek)
        {
            // The compound-file reader needs random access: copy, bounded by the total-size limit.
            var ms = new MemoryStream();
            var buffer = new byte[81920];
            int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                _ct.ThrowIfCancellationRequested();
                ms.Write(buffer, 0, n);
                if (_o.MaxTotalUncompressedBytes is long cap && ms.Length > cap)
                    throw new XlsLimitExceededException(nameof(XlsxReaderOptions.MaxTotalUncompressedBytes), cap, ms.Length, "the file is larger than the limit.");
            }
            ms.Position = 0;
            s = ms;
        }

        var head = new byte[8];
        long start = s.Position;
        int got = s.Read(head, 0, 8);
        s.Position = start;
        if (got < 8 || !CfbReader.IsCompoundFile(head))
        {
            if (got >= 2 && head[0] == (byte)'P' && head[1] == (byte)'K')
                throw new XlsFormatException("This is a zip package (an .xlsx or .ods file), not an Excel 97-2003 workbook: use Workbook.Load or Workbook.LoadOds.");
            throw new XlsFormatException("The file is not an Excel 97-2003 workbook (.xls): it is not a compound file.");
        }

        using var cfb = CfbReader.Open(s, Limits(), leaveOpen: true, _ct);
        var book = cfb.Find("Workbook");
        if (book is null || !book.IsStream)
        {
            if (cfb.Find("Book") is { IsStream: true })
                throw new XlsFormatException("This is an Excel 5.0/95 workbook (BIFF5), which this version doesn't read: open it in Excel and save it as .xlsx or as an Excel 97-2003 workbook.");
            if (cfb.Find("EncryptedPackage") is not null)
                throw new XlsFormatException("This is a password-encrypted Office Open XML file (an .xlsx), not an .xls: use Workbook.Load(path, password).");
            if (cfb.Find("WordDocument") is not null)
                throw new XlsFormatException("This is a Word 97-2003 document (.doc), not a workbook.");
            if (cfb.Find("PowerPoint Document") is not null)
                throw new XlsFormatException("This is a PowerPoint 97-2003 presentation (.ppt), not a workbook.");
            throw new XlsFormatException("The compound file has no Workbook stream, so it is not an Excel 97-2003 workbook.");
        }

        var data = cfb.ReadAll(book, _o.MaxPartBytes, _ct);
        _wb = new Workbook();
        if (cfb.Find("_VBA_PROJECT_CUR") is not null) _wb.HasMacros = true;
        if (_o.DisplayCulture is not null) _wb.DisplayCulture = _o.DisplayCulture;
        _biff = new BiffStream(data);
        var sheets = ReadGlobals();
        if (_o.MaxCells is long maxCells) PreCountCells(sheets, maxCells);
        foreach (var sh in sheets) ReadSheet(sh);
        if (_wb.Sheets.Count == 0)
            throw new XlsFormatException("The workbook has no worksheets that can be read (only chart, macro or module sheets).");
        return _wb;
    }

    private CfbLimits Limits() => new()
    {
        MaxInputBytes = _o.MaxTotalUncompressedBytes,
        MaxStreamBytes = _o.MaxPartBytes,
        MaxDirectoryEntries = _o.MaxPackageEntries,
    };

    private void Budget(int bytes)
    {
        _bytesProcessed += bytes;
        // Each sheet substream is read once; overlapping or repeated sheet offsets would make the work grow without
        // the file doing so. Twice the stream is far more than any real workbook needs.
        if (_bytesProcessed > 2L * _biff.Length + 65_536)
            throw new XlsFormatException("The sheets' records overlap in the workbook stream (the file is damaged or crafted).");
        if ((_bytesProcessed & 0xFFFF) < bytes) _ct.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// 2.3.0 (SEC-01, D-436): counts the cells the load would keep, by walking the record headers of every worksheet
    /// (the stream is already in memory, so this costs little), and refuses a workbook over MaxCells before any cell
    /// is kept. Only records that certainly keep a cell count, once per position in row-major order and inside the
    /// grid, so the count is never higher than what the load keeps. The walk has the same overlap budget as the load.
    /// </summary>
    private void PreCountCells(List<SheetEntry> sheets, long maxCells)
    {
        long count = 0, walked = 0, budget = 2L * _biff.Length + 65_536;
        foreach (var e in sheets)
        {
            if (e.Type != 0x00 || e.Offset < 0 || e.Offset >= _biff.Length) continue;   // the load reports these
            int pos = e.Offset;
            if (!_biff.TryRead(pos, out var type, out var bs, out var bl) || type != Rt.Bof) continue;
            pos = bs + bl;
            int nested = 0;
            long last = -1;   // row * 16384 + column of the last counted position
            while (_biff.TryRead(pos, out type, out bs, out bl))
            {
                walked += bl + 4;
                if (walked > budget)
                    throw new XlsFormatException("The sheets' records overlap in the workbook stream (the file is damaged or crafted).");
                if ((walked & 0xFFFF) < bl + 4) _ct.ThrowIfCancellationRequested();
                pos = bs + bl;
                if (nested > 0)
                {
                    if (type == Rt.Bof) nested++;
                    else if (type == Rt.Eof) nested--;
                    continue;
                }
                if (type == Rt.Eof) break;
                if (type == Rt.Bof) { nested = 1; continue; }
                int cells;
                switch (type)
                {
                    case Rt.Number when bl >= 14:
                    case Rt.Rk when bl >= 10:
                    case Rt.LabelSst when bl >= 10:
                    case Rt.Label when bl >= 9:
                    case Rt.RString when bl >= 9:
                    case Rt.BoolErr when bl >= 8:
                        cells = 1;
                        break;
                    case Rt.Formula when bl >= 20:
                        // A string result counts only when its STRING record is read; the others always keep a cell.
                        var v = _biff.Data.AsSpan(bs + 6, 8);
                        cells = v[6] != 0xFF || v[7] != 0xFF || v[0] is 1 or 2 ? 1 : 0;   // a number, a bool or an error
                        break;
                    case Rt.MulRk when bl >= 6:
                        cells = (bl - 6) / 6;
                        break;
                    default:
                        continue;
                }
                long row = U16(bs), col = U16(bs + 2);
                for (int i = 0; i < cells; i++, col++)
                {
                    if (col > 16_383) break;
                    long at = row * 16_384 + col;
                    if (at <= last) continue;
                    last = at;
                    if (++count > maxCells)
                        throw new XlsLimitExceededException(nameof(XlsxReaderOptions.MaxCells), maxCells, count,
                            $"the workbook has more cells than allowed in memory (counted before loading; sheet '{e.Name}', "
                            + $"cell {CellReference.ToA1((int)row + 1, (int)col + 1)})");
                }
            }
        }
    }

    /// <summary>2.3.0 (NEW-E): Excel's sheet-name rules, the same as Chuvadi.Sheets' writer applies, so a workbook that
    /// loads can be saved as xlsx. (Kept here rather than reached through InternalsVisibleTo, which D-431 limits to three
    /// members.)</summary>
    private static string? SheetNameProblem(string name)
    {
        if (name.Length > 31) return $"Sheet name must be 1-31 characters (got {name.Length}).";
        if (name[0] == '\'' || name[^1] == '\'') return "Sheet name cannot begin or end with a single quote.";
        foreach (var c in name)
            if (c is ':' or '\\' or '/' or '?' or '*' or '[' or ']') return $"Sheet name cannot contain '{c}'.";
        return null;
    }

    // ---- Workbook globals --------------------------------------------------------------------------------------------

    private sealed record SheetEntry(string Name, int Offset, byte State, byte Type);

    private List<SheetEntry> ReadGlobals()
    {
        var sheets = new List<SheetEntry>();
        int pos = 0;
        if (!_biff.TryRead(pos, out var type, out var bs, out var bl) || type != Rt.Bof || bl < 4)
            throw new XlsFormatException("The workbook stream does not start with a BOF record.");
        ushort version = U16(bs), dt = U16(bs + 2);
        if (version != 0x0600)
            throw new XlsFormatException(version == 0x0500
                ? "This is an Excel 5.0/95 workbook (BIFF5), which this version doesn't read: open it in Excel and save it as .xlsx."
                : $"The workbook stream is BIFF version 0x{version:X4}, not BIFF8 (Excel 97-2003).");
        if (dt != 0x0005) throw new XlsFormatException("The workbook stream does not start with the workbook globals.");
        pos = bs + bl;
        Budget(bl + 4);

        while (_biff.TryRead(pos, out type, out bs, out bl))
        {
            int next = bs + bl;
            Budget(bl + 4);
            switch (type)
            {
                case Rt.Eof:
                    return sheets;
                case Rt.FilePass:
                    Decrypt(bs, bl, next);
                    break;
                case Rt.DateMode:
                    _date1904 = bl >= 2 && U16(bs) == 1;
                    break;
                case Rt.FileSharing when bl >= 4 && _wb.WriteProtection is null:
                {
                    // 2.3.0 (D-437): the password to modify ([MS-XLS] 2.4.118): read-only recommended, the 16-bit
                    // password hash, the user name. Kept as Excel keeps it when it saves an .xls as .xlsx
                    // (reservationPassword), so Workbook.SaveTo writes it back and CheckWriteProtection checks it.
                    var r = _biff.ReadContinued(bs, bl, out next);
                    bool readOnly = r.ReadUInt16() != 0;
                    int resPass = r.ReadUInt16();
                    string? user = null;
                    if (!r.AtEnd)
                    {
                        try { user = r.ReadUnicodeString(); }
                        catch (XlsFormatException) { user = null; }   // a damaged name never stops the load
                    }
                    _wb.SetWriteProtection(new Chuvadi.Sheets.Model.WriteProtection
                    {
                        ReadOnlyRecommended = readOnly,
                        ReservationPassword = resPass != 0 ? resPass.ToString("X4", System.Globalization.CultureInfo.InvariantCulture) : null,
                        UserName = string.IsNullOrEmpty(user) ? null : user,
                    });
                    break;
                }
                case Rt.BoundSheet:
                {
                    var r = _biff.ReadContinued(bs, bl, out next);
                    int offset = (int)Math.Min(r.ReadUInt32(), int.MaxValue);
                    byte state = (byte)(r.ReadByte() & 0x03);
                    byte sheetType = r.ReadByte();
                    var name = r.ReadShortUnicodeString();
                    sheets.Add(new SheetEntry(name, offset, state, sheetType));
                    break;
                }
                case Rt.Sst:
                {
                    var r = _biff.ReadContinued(bs, bl, out next);
                    r.ReadUInt32();                // total references
                    long unique = r.ReadUInt32();  // unique strings: never trusted for an allocation
                    for (long i = 0; i < unique && !r.AtEnd; i++)
                    {
                        if ((i & 0xFFF) == 0) _ct.ThrowIfCancellationRequested();
                        _sst.Add(r.ReadRichExtendedString());
                    }
                    break;
                }
                case Rt.Format:
                {
                    var r = _biff.ReadContinued(bs, bl, out next);
                    int id = r.ReadUInt16();
                    _formats[id] = r.ReadUnicodeString();
                    break;
                }
                case Rt.Xf:
                    if (bl >= 4) _xfFormat.Add(U16(bs + 2));
                    break;
            }
            pos = next;
        }
        throw new XlsFormatException("The workbook globals have no EOF record (the file is truncated).");
    }

    // ---- Password-protected files ([MS-XLS] 2.2.10, [MS-OFFCRYPTO] 2.3.5 and 2.3.6) --------------------------------

    /// <summary>
    /// Decrypts, in place, every record body after FILEPASS to the end of the stream (the worksheets included). Record
    /// headers stay in the clear, as do the bodies of BOF, FILEPASS, INTERFACEHDR, USREXCL, FILELOCK, RRDINFO and RRDHEAD,
    /// and BOUNDSHEET's first four bytes (the sheet's offset). The key stream runs by the byte's offset in the stream,
    /// 1,024-byte blocks, so clear bytes still use it up.
    /// </summary>
    private void Decrypt(int bodyStart, int bodyLength, int from)
    {
        var data = _biff.Data;
        if (bodyLength < 2) throw new XlsFormatException("The FILEPASS record is truncated.") { IsPasswordProtected = true };
        ushort kind = U16(bodyStart);
        if (kind == 0)
            throw new XlsFormatException("The .xls file uses Excel's XOR obfuscation (an old, weak password scheme), which is not supported: open it in Excel and save it again with a password, or without one.")
            { IsPasswordProtected = true };
        if (kind != 1)
            throw new XlsFormatException($"The .xls file uses an unknown encryption type ({kind}).") { IsPasswordProtected = true };

        var info = OfficeBinaryEncryptionInfo.Parse(data.AsSpan(bodyStart + 2, bodyLength - 2));
        OfficeBinaryDecryptor? decryptor = null;
        // The given password exactly as typed; then, if it is longer than 15 characters, its first 15 (UTF-16 code
        // units, as LibreOffice cuts it); then Excel's default password.
        bool opened = (_password is { Length: > 0 } p
                       && (OfficeBinaryDecryptor.TryCreate(info, p, out decryptor)
                           || (p.Length > LegacyPasswordLength
                               && OfficeBinaryDecryptor.TryCreate(info, p.Substring(0, LegacyPasswordLength), out decryptor))))
                      || OfficeBinaryDecryptor.TryCreate(info, DefaultPassword, out decryptor);
        if (!opened || decryptor is null)
            throw new XlsxPasswordRequiredException(_password is { Length: > 0 }
                ? "The password is wrong for this .xls file."
                : "This .xls file is password-protected: pass its password to LegacyWorkbook.Load.");

        using (decryptor)
        {
            int pos = from;
            Span<byte> plyPos = stackalloc byte[4];
            while (pos + 4 <= data.Length)
            {
                ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos));
                int len = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 2));
                int body = pos + 4;
                if (len > BiffStream.MaxRecordLength || body + len > data.Length) break;   // the parser reports it
                if ((pos & 0xFFFF) < 8) _ct.ThrowIfCancellationRequested();
                if (len > 0 && type is not (Rt.Bof or Rt.FilePass or Rt.InterfaceHdr or Rt.UsrExcl or Rt.FileLock or Rt.RrdInfo or Rt.RrdHead))
                {
                    bool boundSheet = type == Rt.BoundSheet && len >= 4;
                    if (boundSheet) data.AsSpan(body, 4).CopyTo(plyPos);
                    decryptor.DecryptAt(data.AsSpan(body, len), body, 1024);
                    if (boundSheet) plyPos.CopyTo(data.AsSpan(body, 4));
                }
                pos = body + len;
            }
        }
    }

    // ---- Worksheets --------------------------------------------------------------------------------------------------

    private void ReadSheet(SheetEntry e)
    {
        switch (e.Type)
        {
            case 0x00: break;                                  // worksheet or dialog sheet
            case 0x01: _wb.HasMacros = true; return;           // Excel 4.0 macro sheet: flagged, never read or run
            case 0x06: _wb.HasMacros = true; return;           // VBA module
            default: return;                                   // chart sheets are not read in this version
        }
        if (string.IsNullOrEmpty(e.Name)) throw new XlsFormatException("A sheet has an empty name.");
        if (SheetNameProblem(e.Name) is string problem)
            throw new XlsFormatException($"The sheet '{e.Name}' has a name a worksheet can't have. {problem}");
        if (e.Offset < 0 || e.Offset >= _biff.Length) throw new XlsFormatException($"Sheet '{e.Name}' starts outside the workbook stream.");

        Sheet sheet;
        try { sheet = _wb.AddSheet(e.Name); }
        catch (InvalidOperationException) { throw new XlsFormatException($"Two sheets are named '{e.Name}'."); }
        sheet.Visibility = e.State switch { 1 => SheetVisibility.Hidden, 2 => SheetVisibility.VeryHidden, _ => SheetVisibility.Visible };

        int pos = e.Offset;
        if (!_biff.TryRead(pos, out var type, out var bs, out var bl) || type != Rt.Bof || bl < 4)
            throw new XlsFormatException($"Sheet '{e.Name}' does not start with a BOF record.");
        pos = bs + bl;
        Budget(bl + 4);

        int nested = 0;           // an embedded chart's substream inside the sheet: skipped
        int colInfos = 0;
        int maxRowSeen = 0;
        long outsideGrid = 0;
        (int Row, int Col, CellStyle? Style)? pendingString = null;   // a FORMULA whose string result is in the next STRING record

        while (_biff.TryRead(pos, out type, out bs, out bl))
        {
            int next = bs + bl;
            Budget(bl + 4);
            if (nested > 0)
            {
                if (type == Rt.Bof) nested++;
                else if (type == Rt.Eof) nested--;
                pos = next;
                continue;
            }
            switch (type)
            {
                case Rt.Eof:
                    if (outsideGrid > 0)
                        _wb.AddLoadWarning(new LoadWarning(LoadWarningKind.CellsOutsideGrid, sheet.Name, outsideGrid, null,
                            $"{outsideGrid:N0} cell(s) beyond column XFD were left out: a worksheet can't hold them."));
                    return;
                case Rt.Bof:
                    nested = 1;
                    break;
                case Rt.Number when bl >= 14:
                    Number(sheet, U16(bs), U16(bs + 2), U16(bs + 4), BinaryPrimitives.ReadDoubleLittleEndian(_biff.Data.AsSpan(bs + 6)), ref maxRowSeen, ref outsideGrid);
                    break;
                case Rt.Rk when bl >= 10:
                    Number(sheet, U16(bs), U16(bs + 2), U16(bs + 4), RkValue(BinaryPrimitives.ReadUInt32LittleEndian(_biff.Data.AsSpan(bs + 6))), ref maxRowSeen, ref outsideGrid);
                    break;
                case Rt.MulRk when bl >= 6:
                {
                    int row = U16(bs), first = U16(bs + 2);
                    int count = (bl - 6) / 6;
                    for (int i = 0; i < count; i++)
                    {
                        int at = bs + 4 + 6 * i;
                        Number(sheet, row, first + i, U16(at), RkValue(BinaryPrimitives.ReadUInt32LittleEndian(_biff.Data.AsSpan(at + 2))), ref maxRowSeen, ref outsideGrid);
                    }
                    break;
                }
                case Rt.LabelSst when bl >= 10:
                {
                    long index = BinaryPrimitives.ReadUInt32LittleEndian(_biff.Data.AsSpan(bs + 6));
                    if (index >= _sst.Count)
                        throw new XlsFormatException($"Sheet '{sheet.Name}' refers to shared string {index}, but the file has {_sst.Count}.");
                    Put(sheet, U16(bs), U16(bs + 2), _sst[(int)index], Style(U16(bs + 4)).Style, ref maxRowSeen, ref outsideGrid);
                    break;
                }
                case Rt.Label:
                case Rt.RString:
                {
                    if (bl < 9) break;
                    var r = _biff.ReadContinued(bs, bl, out next);
                    int row = r.ReadUInt16(), col = r.ReadUInt16(), xf = r.ReadUInt16();
                    Put(sheet, row, col, r.ReadUnicodeString(), Style(xf).Style, ref maxRowSeen, ref outsideGrid);
                    break;
                }
                case Rt.BoolErr when bl >= 8:
                {
                    byte v = _biff.Data[bs + 6];
                    bool isError = _biff.Data[bs + 7] != 0;
                    Put(sheet, U16(bs), U16(bs + 2), isError ? ErrorText(v) : v != 0, Style(U16(bs + 4)).Style, ref maxRowSeen, ref outsideGrid);
                    break;
                }
                case Rt.Formula when bl >= 20:
                {
                    // The cached result only (D-424): the formula itself is never read.
                    int row = U16(bs), col = U16(bs + 2), xf = U16(bs + 4);
                    pendingString = null;
                    var v = _biff.Data.AsSpan(bs + 6, 8);
                    if (v[6] == 0xFF && v[7] == 0xFF)
                    {
                        switch (v[0])
                        {
                            case 0: pendingString = (row, col, Style(xf).Style); break;         // the STRING record follows
                            case 1: Put(sheet, row, col, v[2] != 0, Style(xf).Style, ref maxRowSeen, ref outsideGrid); break;
                            case 2: Put(sheet, row, col, ErrorText(v[2]), Style(xf).Style, ref maxRowSeen, ref outsideGrid); break;
                            // 3: an empty string; nothing to keep
                        }
                    }
                    else Number(sheet, row, col, xf, BinaryPrimitives.ReadDoubleLittleEndian(v), ref maxRowSeen, ref outsideGrid);
                    break;
                }
                case Rt.String:
                {
                    var r = _biff.ReadContinued(bs, bl, out next);
                    var text = r.ReadUnicodeString();
                    if (pendingString is { } p) Put(sheet, p.Row, p.Col, text, p.Style, ref maxRowSeen, ref outsideGrid);
                    pendingString = null;
                    break;
                }
                case Rt.Row when bl >= 16:
                {
                    int row = U16(bs) + 1;
                    int height = U16(bs + 6) & 0x7FFF;
                    int flags = U16(bs + 12);
                    // Excel's rows are 0 to 409.5 points; a height outside that is not a real one and is ignored.
                    if ((flags & 0x40) != 0 && height > 0 && height <= 8190) { var rr = sheet.Rows[row]; rr.Height = height / 20.0; rr.CustomHeight = true; }
                    if ((flags & 0x20) != 0) sheet.Rows[row].Hidden = true;
                    break;
                }
                case Rt.ColInfo when bl >= 10:
                {
                    if (++colInfos > MaxColInfoPerSheet)
                        throw new XlsFormatException($"Sheet '{sheet.Name}' has more than {MaxColInfoPerSheet} column records (the file is damaged or crafted).");
                    int first = U16(bs), last = Math.Min((int)U16(bs + 2), 16_383);
                    int width = U16(bs + 4), flags = U16(bs + 8);
                    for (int c = first; c <= last; c++)
                    {
                        var col = sheet.Columns[c + 1];
                        if (width > 0) col.Width = Math.Min(width / 256.0, 255);   // Excel's widest column is 255 characters
                        if ((flags & 0x01) != 0) col.Hidden = true;
                    }
                    break;
                }
                case Rt.MergeCells when bl >= 2:
                {
                    int count = Math.Min(U16(bs), (bl - 2) / 8);
                    for (int i = 0; i < count; i++)
                    {
                        int at = bs + 2 + 8 * i;
                        int r1 = U16(at), r2 = U16(at + 2), c1 = U16(at + 4), c2 = U16(at + 6);
                        if (r2 < r1 || c2 < c1 || c2 > 16_383 || (r1 == r2 && c1 == c2)) continue;
                        try { sheet.MergeCells(CellReference.ToA1(r1 + 1, c1 + 1) + ":" + CellReference.ToA1(r2 + 1, c2 + 1)); }
                        catch (ArgumentException) { }
                        catch (InvalidOperationException) { }   // an overlapping merge: the first one stands, as in Excel
                    }
                    break;
                }
            }
            // A formula's string result is in the STRING record that follows it, after any SHRFMLA, ARRAY or TABLE
            // record; anything else in between means there is none.
            if (type is not (Rt.Formula or Rt.String or 0x04BC or 0x0221 or 0x0236)) pendingString = null;
            pos = next;
        }
        throw new XlsFormatException($"Sheet '{sheet.Name}' has no EOF record (the file is truncated).");
    }

    private void Number(Sheet sheet, int row, int col, int xf, double value, ref int maxRowSeen, ref long outsideGrid)
    {
        var (style, isDate) = Style(xf);
        object v = value;
        if (isDate && _o.AutoDetectDates && NumberFormatter.FromSerial(value, _date1904) is DateTime dt) v = dt;
        Put(sheet, row, col, v, style, ref maxRowSeen, ref outsideGrid);
    }

    private void Put(Sheet sheet, int row0, int col0, object value, CellStyle? style, ref int maxRowSeen, ref long outsideGrid)
    {
        if (col0 > 16_383) { outsideGrid++; return; }
        int row = row0 + 1;
        if (row > maxRowSeen)
        {
            maxRowSeen = row;
            if (_o.MaxRowsPerSheet is int maxRows && row > maxRows)
                throw new XlsLimitExceededException(nameof(XlsxReaderOptions.MaxRowsPerSheet), maxRows, row, $"sheet '{sheet.Name}' has a cell in row {row}.");
        }
        var cell = sheet.Cell(row, col0 + 1);
        if (cell.Value is null)
        {
            _cells++;
            if (_o.MaxCells is long maxCells && _cells > maxCells)
                throw new XlsLimitExceededException(nameof(XlsxReaderOptions.MaxCells), maxCells, _cells, $"sheet '{sheet.Name}'.");
        }
        cell.Value = value;
        if (style is not null) cell.Style = style;
    }

    /// <summary>The style that carries an XF's number format, and whether that format shows a date or time.</summary>
    private (CellStyle? Style, bool IsDate) Style(int xf)
    {
        if (_xfCache.TryGetValue(xf, out var cached)) return cached;
        int fmt = xf >= 0 && xf < _xfFormat.Count ? _xfFormat[xf] : 0;
        (CellStyle? Style, bool IsDate) result;
        if (fmt == 0) result = (null, false);
        else
        {
            string? code = _formats.TryGetValue(fmt, out var c) ? c
                : CellStyleTable.BuiltInNumberFormats.TryGetValue(fmt, out var b) ? b : null;
            var style = new CellStyleBuilder().Build() with { NumberFormat = code, NumberFormatId = fmt };
            bool isDate = code is not null && NumberFormatter.FormatDetailed(45000.25, code).IsDateTime;
            result = (style, isDate);
        }
        if (_xfCache.Count < 65_536) _xfCache[xf] = result;
        return result;
    }

    /// <summary>An RK number ([MS-XLS] 2.5.217): 30 bits of an integer or the high bits of a double, optionally ÷ 100.</summary>
    internal static double RkValue(uint rk)
    {
        double d = (rk & 0x02) != 0
            ? (int)rk >> 2
            : BitConverter.Int64BitsToDouble((long)(rk & 0xFFFFFFFC) << 32);
        return (rk & 0x01) != 0 ? d / 100 : d;
    }

    internal static string ErrorText(byte code) => code switch
    {
        0x00 => "#NULL!",
        0x07 => "#DIV/0!",
        0x0F => "#VALUE!",
        0x17 => "#REF!",
        0x1D => "#NAME?",
        0x24 => "#NUM!",
        0x2A => "#N/A",
        0x2B => "#GETTING_DATA",
        _ => "#N/A",
    };

    private ushort U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(_biff.Data.AsSpan(at));
}

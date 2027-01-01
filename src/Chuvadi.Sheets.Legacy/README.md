# Chuvadi.Sheets.Legacy

Reads Excel 97-2003 workbooks (**.xls**, BIFF8) into the Chuvadi.Sheets `Workbook`
model, so everything downstream works unchanged: display text, the Chuvadi.Layout renderers, and saving as .xlsx.
Pure BCL; its only dependency is Chuvadi.Sheets (2.3.0 or later). An opt-in package: apps that never see .xls files
don't carry the code.

> சுவடி (Chuvadi) — palm-leaf manuscript, the original document format of South India.

```csharp
using Chuvadi.Sheets.Legacy;
using Chuvadi.Sheets.Model;

if (LegacyWorkbook.IsLegacyWorkbook("old-budget.xls"))
{
    Workbook wb = LegacyWorkbook.Load("old-budget.xls");          // limits on by default
    Console.WriteLine(wb.Sheets[0].Cell("B4").DisplayText);        // "1,234.50", as Excel shows it
    wb.SaveTo("old-budget.xlsx");                                  // values and layout carry over
}

Workbook locked = LegacyWorkbook.Load("locked-budget.xls", "the password");   // a password-protected file
```

## Values, never formulas

A formula cell holds the result Excel saved in the file (a number, text, boolean or error text such as `#DIV/0!`).
The formula is not read and nothing is evaluated: `Cell.Formula` stays null.

## What is read

| Read | Not read in 0.1.0 |
|---|---|
| Every cell value: numbers (NUMBER, RK, MULRK), text (shared strings split across CONTINUE records, inline labels), booleans, errors, formula results | Formulas (by design) |
| Dates as `DateTime` when the cell's format is a date, in the 1900 or 1904 date system (`AutoDetectDates`) | Fonts, fills, borders, alignment |
| Number formats, so `DisplayText` is what Excel shows | Comments, hyperlinks, pictures, charts, chart sheets |
| Sheet names, hidden and very hidden sheets | Data validation, conditional formats |
| Merged cells, column widths, custom row heights, hidden rows and columns | Excel 5.0/95 (BIFF5) files: a clear error |
| Whether the file holds macros (a VBA project, Excel 4.0 macro sheets): `Workbook.HasMacros`. Macros are never run. | XOR obfuscation, the oldest password scheme: a clear error (`XlsFormatException.IsPasswordProtected`) |
| Password-protected files, with their password: RC4 (Office 97-2000, LibreOffice) and RC4 CryptoAPI (Excel 2002 and later), 40 to 128-bit | |
| The password to modify and "read-only recommended" (`Workbook.WriteProtection`; check a password with `CheckWriteProtection`), kept when the workbook is saved as .xlsx | Sheet and workbook-structure protection |

## Password-protected files

`LegacyWorkbook.Load(path, password)` (and the stream form) opens a file saved with a password to open, in either of
the two schemes Excel 97-2003 files use. The password is used exactly as typed (case and spaces count), up to 255
characters. A password over 15 characters is tried in full and then cut to its first 15: LibreOffice keys a long
password from its first 15 characters only, so its files open with the password as typed, as in LibreOffice. Excel's built-in default password, which Excel uses for some write-protected workbooks, is tried too, so
those open without a password, as in Excel. A missing or wrong password is `XlsxPasswordRequiredException`, the same
exception as for an encrypted .xlsx. A password given for a file that isn't protected is ignored. The decryption is
Chuvadi's shared RC4 code (`shared/Chuvadi.Internal/Crypto/Binary`, the same as for Word 97-2003 files): BCL MD5,
SHA-1 and an RC4 written for Chuvadi; nothing is written to disk.

RC4 and RC4 CryptoAPI are weak by today's standards: they keep a file from casual reading, not from a determined
attacker. Chuvadi.Sheets saves as .xlsx with AES (`EncryptionOptions`) when a file must stay protected.

## Untrusted files

The same `XlsxReaderOptions` as xlsx, with every limit on by default (`ForTrustedInput()` turns them off):

| Option | Bounds |
|---|---|
| `MaxTotalUncompressedBytes` (1 GB) | the file |
| `MaxPartBytes` (256 MB) | the workbook stream |
| `MaxPackageEntries` (20,000) | the compound file's directory |
| `MaxCells` (4,000,000), `MaxRowsPerSheet` (1,048,576) | the cells kept; the cells are counted from the record headers before any is kept, so a workbook over `MaxCells` costs almost nothing to refuse |
| `CancellationToken` | checked while the file is opened and read |

The compound file is checked by Chuvadi's shared hardened reader before any stream is read (chains, cycles, sector
ownership, sizes, the directory tree, with no recursion). Every BIFF record is bounds-checked; a shared-string count is
never trusted for an allocation; sheets whose records overlap are refused; nested chart substreams are skipped. A
sheet name a worksheet can't have (over 31 characters, a leading or trailing `'`, or one of `: \ / ? * [ ]`) is
refused, so a workbook that loads can always be saved as xlsx.

## Errors

| Exception | When |
|---|---|
| `XlsFormatException` | Damaged, or not an Excel 97-2003 workbook: the message names what it is (an .xlsx or .ods, an encrypted .xlsx, a Word or PowerPoint file, an Excel 5.0/95 file). `IsPasswordProtected` is true for a protected file this version can't open (XOR obfuscation) or whose encryption header is damaged. |
| `XlsxPasswordRequiredException` | The file is password-protected and no password, or the wrong one, was given. |
| `XlsLimitExceededException` (an `IOException`) | A limit was exceeded: `LimitName` names the `XlsxReaderOptions` property, and the message names the option, the value found, the limit and how to raise it. |

They derive from Chuvadi.Sheets' `SpreadsheetFormatException` and `SpreadsheetLimitExceededException`, so one `catch`
covers xlsx, .ods, CSV and .xls.

See chapter 36 of the Chuvadi.Sheets guide (`docs/Chuvadi.Sheets/GUIDE.md`) for more.

## License

Proprietary. Copyright (c) 2026 Sthraas Intelligence Pvt Ltd. All rights reserved. See the LICENSE file in the package.

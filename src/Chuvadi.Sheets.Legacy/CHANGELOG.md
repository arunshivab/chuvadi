# Changelog

## 0.1.0 (2026-12-04)

The first version (D-424, D-427): Excel 97-2003 workbooks (.xls, BIFF8), read-only, into the Chuvadi.Sheets
`Workbook` model. Depends on Chuvadi.Sheets 2.3.0 or later. It builds the workbook through Sheets' public API, except
three internal members it reaches through `InternalsVisibleTo` (D-431): `HasMacros`' setter, `Workbook.AddLoadWarning`
and the `LoadWarning` constructor. It compiles its own copy of the shared compound-file reader and of the shared RC4
decryptor.

### New

- `LegacyWorkbook.Load`, with the same overloads as `Workbook.Load`: `(path)`, `(path, password)`,
  `(path, password, options)`, `(stream)`, `(stream, options)`, `(stream, password, options)`. And
  `LegacyWorkbook.IsLegacyWorkbook(path or stream)`.
- Password-protected files (D-429): RC4 (Office 97-2000, LibreOffice) and RC4 CryptoAPI (Excel 2002 and later),
  40 to 128-bit, with the shared decryptor (`shared/Chuvadi.Internal/Crypto/Binary`, Docs chat drop). Excel's
  built-in default password is tried too, as Excel does. A password over 15 characters is tried in full, then cut to
  its first 15, as LibreOffice keys it (its 15-character limit for binary formats; Docs chat heads-up, checked with a
  LibreOffice 24.2 file). A missing or wrong password is `XlsxPasswordRequiredException`,
  as for .xlsx. XOR obfuscation is a clear error (`XlsFormatException.IsPasswordProtected`).
- Values only (D-424): formula results, never formulas; nothing is evaluated.
- The password to modify (FILESHARING, D-437): read-only recommended, the 16-bit password hash and the user name, as
  `Workbook.WriteProtection`. `CheckWriteProtection` checks a password, and a save as .xlsx writes it as Excel does
  (`reservationPassword`).
- Read: cell values (NUMBER, RK, MULRK, LABELSST with the shared strings across CONTINUE records, LABEL, RSTRING,
  BOOLERR, FORMULA results with STRING), dates by format in the 1900 and 1904 systems, number formats (built-in and
  custom) for `DisplayText`, sheet names and visibility, merged cells, column widths, custom row heights, hidden rows
  and columns, and macro detection (VBA project, Excel 4.0 macro sheets; never run).
- Not read in this version: fonts, fills, borders, comments, hyperlinks, pictures, charts and chart sheets, data
  validation, conditional formats, BIFF5 (a clear error), XOR-obfuscated files (a clear error).
- Limits from `XlsxReaderOptions`, on by default: the file, the workbook stream, the compound-file directory, cells,
  rows, cancellation. The cells are counted from the record headers before any is kept (SEC-01, D-436), so a workbook
  over `MaxCells` is refused before it costs memory; the count takes only cells the load keeps. Every limit message
  names the option, the value found, the limit and how to raise it (NEW-B).
- A sheet name a worksheet can't have is refused (NEW-E, D-436), with Chuvadi.Sheets' writer rules, so a workbook
  that loads can always be saved as xlsx. The compound file is read with the shared hardened reader (`shared/Chuvadi.Internal/Cfb`,
  drop `docs-shared-cfb-drop1`).
- `XlsFormatException` and `XlsLimitExceededException`, derived from Chuvadi.Sheets 2.3.0's shared bases.

### Tests

- `tests/Chuvadi.Sheets.Legacy.Tests`: 41 tests: the password to modify (a LibreOffice 24.2 file, and a hand-built
  hash checked and saved as xlsx), the MaxCells pre-count (refused before cells are kept; only kept
  cells counted), the sheet-name rules (6 cases), the test workbook saved by LibreOffice 24.2 (plain, and with a
  password, which opens to the same cells, and with a 26-character password; Excel-saved files run when present), RC4 CryptoAPI at 40, 56 and 128 bits
  from the test's own independent encryptor (records across key-stream block edges), Excel's default password, missing
  and wrong passwords, XOR and damaged encryption headers, a fuzzer on the encrypted file (3,000 runs), Excel's own
  RC4 CryptoAPI file from msoffcrypto-tool when `CHUVADI_MSOFFCRYPTO_INPUTS` names its `tests` folder (not committed;
  third-party files), every record type, CONTINUE string splits, both date
  systems, sheet kinds, the wrong kinds of file, damaged and hostile files, limits, cancellation, a non-seekable
  stream, and a mutation fuzzer (20,000 runs; `CHUVADI_FUZZ_SECONDS` for a timed run; 3 minutes clean).

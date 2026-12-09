# Changelog

## Unreleased

Tests only; no change to the package.

### Tests

- The last timer-based cancellation checks are now deterministic (D-485, following D-465/D-466). Before, they raced a
  timer against the work, and a fast or busy runner could finish first:
  - `readsafety` C4 used a 150 ms timer on a 300,000-row model load;
  - `formulaprint` C4 used a 50 ms timer on a slowed encrypted read.
- Now a test stream, `CancelAtByteStream`, cancels the token from inside the read once a quarter of the file has been
  read. Each check asserts the cancel exception, at most one further read after the cancel, and that the file was
  never read to the end.
- The streaming half of `readsafety` C4 already cancelled inside its own row loop. It now asserts that no row after
  row 1,000 was yielded, in place of a 1-second stopwatch limit.
- No timers or stopwatch limits remain in any Sheets cancellation check.

## 2.3.0 (2026-12-08)

Two new formats and two fixes to what a save keeps (D-424, D-425, D-427), Audit B's re-check items and the Excel-check
fixes (D-436), and the password to modify (D-437). Additive API; existing calls compile. The behaviour changes are listed first. Sheets folders only; the
shared temp-file helper is used as it is.

### Behaviour change

Read this section before upgrading.

- **Line breaks round-trip and are the same on every OS** (R1, replacing D-414's narrower fix). Every writer now uses
  `NewLineHandling.Entitize` with `NewLineChars = "\n"`:
  - a carriage return in any text node (cell text, rich runs, comments, headers and footers, validation texts,
    hyperlink texts, table columns, formula text) is written `&#xD;` and reads back unchanged; `"a\rb"` and
    `"a\r\nb"` read back as `"a\nb"` in 2.2.1 and earlier;
  - a line feed is written `\n` on every OS. 2.2.1 wrote `Environment.NewLine`, so a file saved on Windows had
    `\r\n`; values were the same either way.
  - Text without a carriage return writes the same bytes as 2.2.1 on Linux (21 parts of two test workbooks compared).
  - **The fixed parts no longer depend on the source checkout** (D-459). The built-in theme (`xl/theme/theme1.xml`)
    and `docProps/core.xml` were written from multi-line C# string literals, which take the source file's own line
    ending: a build from a CRLF checkout (GitHub's Windows runner) wrote a CR byte into both parts. They now put an
    explicit `\n` after the XML declaration, so every build writes the same bytes. The packages built on Linux, as
    every released one is, are byte-identical to before; only a build from a CRLF checkout changes (its CR is gone).
    A new test (`SourceLineEndingTests`) fails on any checkout if a multi-line string literal appears in the Sheets
    or Sheets.Legacy source, and the `newlines` group now checks every part from every writer path.
- **Load → save keeps every style it reads** (C1). The writer now writes the `CellStyle` properties added in 1.2.0
  for reading, which it dropped before: underline kind, strikethrough, super/subscript, font family, charset and
  scheme, pattern and gradient fills, diagonal borders, indent, text rotation, shrink-to-fit, reading order,
  justify-last-line, cell protection (unlocked, formula hidden), quote prefix, and built-in number formats with no
  code (`NumberFormatId`, e.g. 44). Styles set in code with these properties are written too (they were silently
  dropped). Styles that use only the 2.2.1 properties write the same bytes as before. Named cell styles
  (`StyleName`) are still not written.
- **`MaxPartBytes` is `XlsxLimitExceededException`** (NEW-B and S-03, Audit B D-408; D-436). It was a bare
  `InvalidDataException`, the only limit with its own type, which callers (Chuvadi.Layout.Sheets among them) took for
  a damaged file. Both derive from `IOException`, so `catch (IOException)` is unchanged; code that catches
  `InvalidDataException` for this limit must catch `XlsxLimitExceededException` (`LimitName` "MaxPartBytes"). The
  `Data["Chuvadi.Sheets.ReadLimit"]` marker is gone with it. In .ods it is `OdsLimitExceededException`.
- **Every read-limit message names the option, the value found, the limit and how to raise it**, for xlsx, .ods,
  CSV and .xls, e.g. "XlsxReaderOptions.MaxCells exceeded (4,000,001 > 4,000,000): ... To read this file, raise
  XlsxReaderOptions.MaxCells, or set it to null; for a file you trust, use XlsxReaderOptions.ForTrustedInput(), which
  lifts every limit." (`LimitName`, `Limit` and `Actual` are unchanged.)
- **A workbook over `MaxCells` is refused before its cells are kept** (SEC-01). `Workbook.Load` counts the cells it
  would keep in one forward pass with flat memory when the sheet XML could hold more than `MaxCells` cells (at 10
  bytes for the smallest cell; with the default, sheets of about 40 MB of XML or more), so smaller files cost nothing
  more. A 6-million-cell file is refused in 2 s with a 183 MB peak (2.2.1: 4.1 s and 699 MB). `LoadOds` counts first
  whenever `MaxCells` is set, because repeat counts let a few KB stand for millions of cells (a 6 KB file of 6 million
  cells: refused after 1.2 MB). The count takes only cells the load certainly keeps, so it never refuses a file the
  load would accept.
- **A conditional-format formula's text is capped at 32,767 characters** (NEW-A), Excel's limit per cell: a `&` that
  would build longer text gives `#VALUE!`, as in Excel, and the text built counts against `MaxCellsVisited`. Audit B's
  rule (a 30,000-character cell joined 2,000 times) took 36 s and 1.3 GB; it now takes 44 ms. Rules that build shorter
  text are unchanged.
- **A sheet name a worksheet can't have is refused at load** (NEW-E): `Workbook.Load` and `LoadOds` throw their
  format exception for a name over 31 characters, starting or ending with `'`, or holding `: \ / ? * [ ]`. Such a
  file loaded and then failed at `SaveTo` with an `ArgumentException`; Excel and LibreOffice refuse these names too.
- **New tree limits `MaxElements` and `MaxAttributes`** (F2, the Sheets side of the Slides review's S4; D-436) are on
  by default: see New API.
- **`MaxAttributesPerElement` (default 1,000) is on**: one start tag with more attributes, in any part, is
  `XlsxLimitExceededException` (`OdsLimitExceededException` for .ods). It is counted on the raw text by the shared
  `BoundedXml` reader (train-base 5, layer 1e) before the XML reader holds the tag: a 12 MB file with 3,000,000
  attributes on one tag is refused after 0.3 MB (it took about 1 GB). With it on, a part whose XML declaration names
  an encoding other than UTF-8 or UTF-16 is refused (`XlsxFormatException`), as OPC requires; .NET already refused
  most such encodings. It costs about 8 % on a million-cell load. Null turns it off; `ForTrustedInput()` lifts it.
- **Encrypted xlsx on the shared S1–S3 fix** (F1; train-base 5, layer 1f, Docs chat's patch):
  - The container is read by the hardened compound-file reader, and the declared content size is checked before
    anything is allocated. A 9.7 KB file with a self-pointing DIFAT sector, with any password, took 4.1 GB and 6.8 s;
    it is now `XlsxFormatException` at once.
  - Agile encryption with AES-128/192/256 and SHA-1, SHA-256, SHA-384, SHA-512 or MD5 opens (some Office 2010 saves
    use AES-128 with SHA-1; they were reported as a wrong password).
  - An encryption Chuvadi doesn't read (Standard encryption as Office 2007 wrote it, another cipher, a key encrypted
    only for a certificate) is `XlsxFormatException` saying so, not `XlsxPasswordRequiredException`. A damaged
    encryption header is `XlsxFormatException` too.
- **Time-only values are written so Excel shows just the time** (Arun's Excel check, D-436). An unstyled `TimeOnly`
  (written as text before) and a `DateTime` or `DateTimeOffset` on 30 December 1899 (how Excel and the .ods reader hold a
  time with no date) get the new `XlsxWriterOptions.DefaultTimeFormat`, `hh:mm:ss`; they got `DefaultDateTimeFormat`,
  which Excel shows as `1900-01-00 18:00:00`.
- **en-GB shows `Sep`** for September in `mmm`, as Excel does (Arun's Excel check, D-436); .NET says `Sept`. The same
  table as en-IN (2.2.0). Display text only, en-GB only.

### New: CSV and TSV (`Chuvadi.Sheets.Csv`, R3, R4)

- **`CsvReader`**: a streaming reader, one pass and linear time. RFC 4180, with Excel's reading of broken quotes
  (`CsvQuoteMode.Lenient`, each case listed in `Irregularities`) or `Strict`. Fields are text exactly as written:
  never trimmed, converted or evaluated.
  - The delimiter is detected: Excel's `sep=` line, `.tsv` and `.tab` paths, then comma, TAB, semicolon or bar.
  - So is the encoding: a byte-order mark, else valid UTF-8, else `FallbackEncoding` (Windows-1252). Bad bytes become
    U+FFFD and are counted in `InvalidBytes`.
  - Limits on by default: `MaxInputBytes` 256 MB, `MaxRows` 1,048,576, `MaxColumns` 16,384, `MaxFieldLength` 32,767,
    `MaxCells` 4,000,000; `ForTrustedInput()`; `CancellationToken`.
- **`Workbook.LoadCsv`**: a CSV file as a one-sheet workbook, every non-empty field a text cell as written.
- **`CsvWriter`** and the one-liners `items.ToCsv`, `dataTable.ToCsv`, `sheet.ToCsv`, each returning a
  `CsvWriteReport`. Values, never formulas: a formula cell writes its saved result.
  - Raw values by default (D-427): exact numbers (shortest round-trip form, never rounded), ISO 8601 dates, TRUE and
    FALSE; `CsvValueMode.Displayed` writes the shown text instead.
  - Formula-like text (D-425, D-427): text starting with `=`, `+`, `-`, `@`, TAB or CR is written exactly as it is
    and listed in `FormulaLikeCells` (first 1,000; `FormulaLikeCount`). `FormulaLikeText.PrefixApostrophe` writes an
    apostrophe before it; off by default, because it changes the data.
  - UTF-8 with a byte-order mark by default (Excel needs it for Tamil and ₹). A character the encoding can't hold
    throws `ArgumentException` naming the row and column; it is never written as `?`.
  - A path is replaced only when `Save` succeeds.

### New: .ods read-only (R5)

- **`Workbook.LoadOds(path or stream, XlsxReaderOptions)`**: OpenDocument spreadsheets as LibreOffice, Excel and
  others save them. Values only (D-424): the stored result of each cell, never the formula, nothing evaluated.
  Also read:
  - the text the file shows (`DisplayText`), sheet names and hidden sheets;
  - merges, keeping the content of covered cells;
  - column widths, custom row heights, hidden rows and columns;
  - comments, hyperlinks (stored, never followed), and `HasMacros` (never run).
- The `XlsxReaderOptions` limits apply and are on by default. Repeat counts are checked against `MaxCells` and
  `MaxRowsPerSheet` before anything is expanded, and empty repeats are never expanded. Cells beyond the grid are left
  out and reported in `LoadWarnings`.
- A password-protected .ods is a clear `OdsFormatException` (not supported in this version).

### New API

- **Exception bases (R7):** `SpreadsheetFormatException` (an `Exception`) and `SpreadsheetLimitExceededException` (an
  `IOException`, with `LimitName`, `Limit`, `Actual`). `XlsxFormatException` and `XlsxLimitExceededException` now
  derive from them (binary compatible; their own members are unchanged). New: `OdsFormatException`,
  `OdsLimitExceededException`, `CsvFormatException` (with `LineNumber`), `CsvLimitExceededException`.
- `Chuvadi.Sheets.Csv`: `CsvReader`, `CsvRow`, `CsvReaderOptions`, `CsvQuoteMode`, `CsvIrregularity`,
  `CsvIrregularityKind`, `CsvWriter`, `CsvWriterOptions`, `CsvValueMode`, `FormulaLikeText`, `CsvWriteReport`,
  `CsvCellRef`, `CsvExtensions`.
- `Workbook.LoadCsv`, `Workbook.LoadOds`.
- `NumberFormatter.FromSerial(serial, date1904)`, the reverse of `ToSerial`: an Excel date serial as a `DateTime`, as
  the readers convert date cells.
- `XlsxReaderOptions.MaxAttributesPerElement` (default 1,000; the family's name and default, D-436).
- `XlsxReaderOptions.MaxElements` (default 2,000,000) and `MaxAttributes` (default 4,000,000): the elements and
  attributes (namespace declarations included) of the XML parts one load builds into trees: styles, theme, drawings,
  charts and the sheet extras kept as elements. One budget per load, as Chuvadi.Docs' `MaxElements` and Chuvadi.Slides'
  `MaxAttributes` (the family's names, D-436). Parts read in one pass (sheet data, shared strings) are not counted.
  `ForTrustedInput()` lifts both. A 66 MB styles.xml with 3,000,000 attributes loaded at 878 MB before.
- `XlsxWriterOptions.DefaultTimeFormat` (default `hh:mm:ss`), and `TimeOnly` values in the writers.
- `SpreadsheetLimitExceededException.OptionsTypeName` (e.g. "XlsxReaderOptions"), and a protected constructor that
  takes it, which builds the message with the option, the values and how to raise it.
- **The password to modify** (D-437): Excel's `<fileSharing>` (File > Save As > Tools > General Options: "Password
  to modify" and "Read-only recommended"). 2.2.1 and earlier dropped it on load, so a load -> save removed the
  protection. Now:
  - a loaded workbook keeps it exactly as the file has it, every attribute's text, and saving writes it back (first in
    workbook.xml, as the schema orders it);
  - the same names and first two parameters as Chuvadi.Docs' `Document` (D-440): `Workbook.WriteProtection`
    (read-only; null when none), `Workbook.SetWriteProtection(password, readOnlyRecommended = false, userName =
    null)` (a null password with `readOnlyRecommended` sets the read-only suggestion alone; `userName` is Excel's
    "reserved by" name, which Word doesn't have), `Workbook.CheckWriteProtection(password, maxSpinCount =
    500,000)` and
    `Workbook.RemoveWriteProtection()`; plus `Workbook.SetWriteProtection(WriteProtection)` for a prepared setting
    or another workbook's, written exactly;
  - `WriteProtection`: `ReadOnlyRecommended`, `UserName`, `AlgorithmName`, `HashValue`, `SaltValue`, `SpinCount`,
    `ReservationPassword`, `HasPassword`, `Create(password, readOnlyRecommended, userName, spinCount)`,
    `ReadOnlyRecommendedOnly(userName)`, `Matches(password, maxSpinCount = 500,000)` and
    `DefaultCheckMaxSpinCount` (500,000);
  - the hash is Office's: SHA-512, a random 16-byte salt, 100,000 iterations ([MS-OFFCRYPTO] 2.4.2.4, as sheet
    protection). `Matches` also checks SHA-1, SHA-256, SHA-384 and MD5 when a file names them, and the 16-bit
    `reservationPassword` hash of older files;
  - **the check is bounded (D-449, as Chuvadi.Docs):** a file that declares a spin count over `maxSpinCount` (500,000
    by default; Office writes 100,000) throws `SpreadsheetLimitExceededException` ("MaxSpinCount", an `IOException`)
    before any hashing, so a crafted file can't stall the check. Pass a higher `maxSpinCount`, or null for no bound,
    to check such a file you trust. A damaged hash, a negative spin count or an unknown algorithm is "no match";
  - `XlsxReader.WriteProtection` and `XlsxWriter.WriteProtection` for the streaming reader and writer.
  It is not encryption: the content stays readable and Chuvadi.Sheets itself reads and writes such files freely.
- **Chuvadi.Sheets.Legacy may use three internal members** (D-431, through `InternalsVisibleTo`, a recorded exception
  to "public API only" under Rule 6): `HasMacros`' setter, `Workbook.AddLoadWarning` and the `LoadWarning` constructor.
  They stay internal, so nothing callers shouldn't use is public.

### Tests

- New manual groups (also xUnit facts): `newlines` (7), `csv` (34), `ods` (16), `styles` (4), `fixes230` (24, D-436, D-437, D-440 and D-449; its msoffcrypto-tool check runs when `CHUVADI_MSOFFCRYPTO_INPUTS` names msoffcrypto-tool's `tests` folder, as the Internal tests read it). The
  D-437 checks work out Office's hash independently, keep four `<fileSharing>` shapes byte for byte through two
  load -> save rounds, and check the 16-bit hash against Excel's known value ("password" is 83AF).
- The groups that expected `InvalidDataException` for `MaxPartBytes` (`ErrorsTest`, `ReadSafetyTest`,
  `HardeningTest`, `FormulaPrintTest`, `security`) now expect `XlsxLimitExceededException`; the regional group's en-GB
  rows expect `Sep`.
- The `security` group's byte-for-byte check now expects `\n` on every OS.
- The key-derivation cancellation checks in `layout17` (D-465, D-466) no longer use a timer. Before, they cancelled
  after a fixed 100 ms and assumed the derivation was still running, and the macOS arm64 runner finished 3,000,000
  rounds first. Now they use the shared derivation's test seam `AgileEncryption.SpinCheckHook`, an internal
  `AsyncLocal<Action<int>?>` called at every 4,096-round cancellation check. They cancel at round 8,192 and prove that
  `SaveAsync`, `Workbook.Load` and `XlsxReader.Open` stop at the very next check: no later round runs, and the
  derivation never completes. This holds on any CPU speed. A new check shows the seam is scoped to the flow that sets
  it. No library behaviour, output or public API changes.
- Fixtures: the test workbook saved by LibreOffice 24.2 as .ods, plain and password-protected, under
  `samples/Chuvadi.Sheets.ManualTests/Fixtures` (README there); Excel-saved files are added when Arun sends them.

### Documentation

- Guide: 4.13, 8.1, 9.2, 20.2, 24.3 (the password to modify), 27.1, 31.3, 32, and a new Part VI: 34 CSV and TSV, 35 OpenDocument spreadsheets, 36
  Excel 97-2003 workbooks with the new Chuvadi.Sheets.Legacy package ("About this guide" is now 37). All 66 examples
  pass.
- README: capabilities, examples, errors, what round-trips.

## 2.2.1 (2026-11-25)

A security patch (D-406, D-410), from Audit B's security pass. Reading a hostile file could kill the process, hang
it or use gigabytes of memory; it now gets a clean exception or a "not evaluated" rule instead. Five additive members
(below) and safer defaults; existing calls compile. Sheets folders only; no shared change.

### Behaviour change (security)

Read this section before upgrading.

- **The read limits are on by default** (P4, S-02). `new XlsxReaderOptions()`, and so every one-line reader
  (`Workbook.Load(path)`, `ReadXlsx`, `XlsxReader.Open(path)`), now has the limits `ForUntrustedInput()` always had:

  | Option | 2.2.0 default | 2.2.1 default |
  |---|---|---|
  | `MaxPartBytes` | none | 256 MB |
  | `MaxTotalUncompressedBytes` | none | 1 GB |
  | `MaxCompressionRatio` | none | 500 |
  | `MaxPackageEntries` | none | 20,000 |
  | `MaxRowsPerSheet` | none | 1,048,576 (Excel's maximum) |
  | `MaxSpinCount` | 500,000 | 500,000 |
  | `MaxCells` (new) | none | 4,000,000 |

  Every real workbook under 1 GB uncompressed, 1,048,576 rows per sheet and 4 million cells loads as before. A file
  over a limit throws `XlsxLimitExceededException` (`InvalidDataException` for `MaxPartBytes`, unchanged until 3.0).
  To open bigger files you trust, pass **`XlsxReaderOptions.ForTrustedInput()`** (new), which turns every limit off,
  as in 2.2.0. `ForUntrustedInput()` stays, and returns the same values as the defaults.
  - S-02: the audit's 416 KB file (400 MB of spaces inside a sheet) allocated 1,604 MB with 2.2.0's defaults. A file
    of the same shape (409 KB) is now refused with 0.1 MB allocated.
- **`Workbook.Load` keeps at most 4,000,000 cells** (P5, SEC-01): new `XlsxReaderOptions.MaxCells`, counted over the
  whole workbook as it reads, so a small file that would need gigabytes stops early. A cell takes about 127 to 155 bytes
  in the model, depending on its value, so the default is about 500 to 620 MB.
  - SEC-01, 300,000 rows × 20 cells: with no limits (2.2.0's defaults) the model keeps 931 MB (1,327 MB peak);
    2.2.1 refuses it at the 4,000,001st cell (877 MB peak, nothing kept). The message names the sheet and cell and says to use the streaming reader.
  - The streaming `XlsxReader` keeps constant memory, so `MaxCells` does not apply to it (`MaxRowsPerSheet` does).
- **Too-deep formulas and shape groups no longer crash the process** (P1, SEC-08, SEC-S1). 2.2.0 died with a stack
  overflow, which no `catch` can stop, on a 10 KB file with 10,000 nested brackets in a conditional format, and on a
  9.7 KB file with 20,000 nested shape groups (`Workbook.Load` itself).
  - A formula may nest 256 levels (brackets, function calls and `+`/`-` signs count together; `%` too). Deeper rules
    come back as "not evaluated" (`ConditionalFormatResult.NotEvaluated`), as unsupported functions already do.
    Excel itself allows 64 nested functions, so no formula Excel writes comes near it. Long flat chains
    (`1+1+…`, `A1&B1&…`) do not nest and have no limit.
  - A drawing may nest 256 shape groups; deeper is `XlsxFormatException`.
  - **Deeply nested XML no longer stalls the reader** (found in this patch's own tests). .NET builds an element tree
    in time that grows with the square of the nesting depth: 100,000 nested elements in styles, the theme, a
    drawing, a chart or the sheet's extension XML took about two minutes per part, from a file of a few hundred KB.
    Those parts now refuse nesting deeper than 1,000 levels as malformed XML (`XlsxFormatException`, or a skipped
    optional part when `StrictXml` is off); real files nest a few dozen. Sheet data, shared strings and comments
    are read in one pass and are not affected by depth.
  - All 256 levels work on a 256 KB thread stack (thread pool, Android): when the stack runs low, the work continues
    on a fresh 1 MB stack, as .NET's own Regex parser does. The stack check stays as the second guard (WebAssembly,
    where no thread can start, gets "not evaluated").
- **Wildcards no longer hang** (P2, SEC-10). SEARCH and the COUNTIF/SUMIF/AVERAGEIF criteria (`?`, `*`, `~`) used a
  backtracking regex: `SEARCH("*a*a*a*a*b")` over 300 letters ran over 120 s and could not be stopped. A matcher of
  their own now takes at most text length × pattern length steps (7 ms for that case). Its results are the regex's,
  checked on 10,000 random patterns and texts, including case (as `RegexOptions.IgnoreCase | CultureInvariant`) and
  `?` and `*` not matching a line break.
- **Conditional-format evaluation is bounded and can be cancelled** (P3): new `ConditionalFormatOptions.MaxCellsVisited`
  (default 100,000,000 cell reads and formula steps per evaluator; null = no limit) and
  `ConditionalFormatOptions.CancellationToken`. Past the budget, the remaining rules report "not evaluated" instead of
  running for hours; a cancelled token throws `OperationCanceledException`. The largest count in the Layout corpus,
  the test fixtures and the manual-test outputs (198 workbooks, 28 sheets with conditional formats) is 1,465, against
  a budget of 100,000,000.
- **Text with control characters saves** (P8, S-13). A character XML cannot hold (U+0001, U+000B pasted from Word, a
  lone surrogate) made the save throw `ArgumentException` at the end, with no hint of which cell. It is now written
  as Excel writes it, `_x000B_`, and read back as the character, so the value round-trips unchanged. A literal
  `_x0041_` in a text is written `_x005F_x0041_`, as Excel does, so it too reads back exactly.
  - This covers cell text (shared strings, inline strings, rich-text runs, cached formula strings), comment text and
    authors, headers and footers, data-validation titles and messages, hyperlink tooltips and display text, and
    table column names. Text without such characters or patterns is written byte for byte as before.
  - Reading: these fields now decode `_xHHHH_`, as Excel does, so a file from Excel with `_x000B_` in a cell reads
    as the character (2.2.0 showed the six characters `_x000B_`).
- **An empty encryption password throws before anything is written** (P7, S-15): `Workbook.SaveTo(path or stream,
  EncryptionOptions)` with `Password = ""` wrote an 11,776-byte file no one could open; it now throws
  `ArgumentException`, as `XlsxWriterOptions` already did. A null password still throws `ArgumentNullException`, now
  also before writing.
- **Malformed files raise only the documented types** (P9, SEC-05). These came out as other types and are now
  `XlsxFormatException`, with the original as `InnerException`:
  - a damaged value in an encrypted file's header (S-16, was `FormatException`);
  - two sheets with the same name, or an empty one (was `InvalidOperationException` / `ArgumentException` from
    `Workbook.Load`);
  - nesting deeper than the stack can hold (see above).
  - A new fuzz test reads 3,000 mutated workbooks through every read entry point, and only `XlsxFormatException`,
    `XlsxLimitExceededException`, `XlsxPasswordRequiredException` and the `MaxPartBytes` `InvalidDataException` come out.
- **A Word or PowerPoint file is an error** (P10, S-14): a .docx loaded as a workbook with no sheets. A package whose
  main part is not a `<workbook>` now throws `XlsxFormatException` ("not a spreadsheet").

### Known issue

- A carriage return (`\r`) in text does not round-trip: `"a\rb"` and `"a\r\nb"` read back as `"a\nb"`, as in 2.2.0
  and earlier (XML normalises line breaks). Excel writes `\r` as `_x000D_`; the next version will too (D-414). Until
  then, text that must keep its carriage returns can't rely on this. **Fixed in 2.3.0** (written as `&#xD;`, see there).

### New API

- `XlsxReaderOptions.MaxCells` and `XlsxReaderOptions.ForTrustedInput()` (P4, P5).
- `ConditionalFormatOptions.MaxCellsVisited` and `ConditionalFormatOptions.CancellationToken` (P3).
- **`XlsxWriter.IsSaved`** (P6, S-01): true once `Save` or `SaveAsync` has completed. A writer disposed without
  `Save` writes nothing (no bytes to a stream, the target path untouched); that is deliberate, so a workbook whose
  writing failed half-way is never saved as if it were complete. The XML docs and the guide now say so plainly.

### For Chuvadi.Layout.Sheets

- Pass Layout's cancellation token into `ConditionalFormatOptions.CancellationToken`. Layout maps its own
  `MaxCellsPerSheet` onto `MaxCells`; its other limits are set explicitly, so the new defaults do not change it.

### Tests

- New manual group `security` (also an xUnit fact; Sheets 45 → 46), with every reproduction from the audit:
  256 nesting levels on a 256 KB thread; 100,000-deep brackets, `-` and `NOT(` chains; 100,000-deep XML in every part
  type (sheet, cell, styles, shared strings, drawing, theme, chart, comments and VML), each within 10 s; 256 and 257 and 20,000 shape groups; the
  wildcard matcher against the 2.2.0 regex on 10,000 random pairs; SEC-10's patterns; cancellation and the budget
  (1,000 COUNTIFs over a million rows stop in about 3 s); the defaults; S-02's bomb; MaxCells across sheets and the
  streaming reader; SEC-01's 6 million cells; S-01; S-15; S-13 for every field above, with inline strings too; Excel's
  `_x000B_`; byte-for-byte output for plain text; S-14; S-16; duplicate sheet names; and the 3,000-file fuzz test.
- ReadSafetyTest's zip-bomb check now starts from `ForTrustedInput()` to isolate each limit (the defaults would stop
  the bomb first), and checks that the defaults refuse it too.

## 2.2.0 (2026-11-17)

A minor release (D-388, D-401, D-404): no API change. Display text changes for a few built-in date formats and for
month abbreviations, **only when a culture is passed** (`DisplayCulture`, `NumberFormatOptions.Culture`); the
invariant default and en-US show exactly what 2.1.0 showed. Sheets folders only; no shared change, and Layout's
default output (invariant) is unchanged.

### Display text

Measured in Excel for Office 2021 with Windows set to each region (16 Nov 2026: English (India) with `dd-MM-yyyy`
and `HH:mm`, English (United States), German (Germany), Tamil (India)).

- **Built-in 15, 16 and 22 follow the culture's digits** (C3). 15 (`d-mmm-yy`) and 16 (`d-mmm`) take a two-digit
  day when the culture's `ShortDatePattern` has one; 22 takes a two-digit hour when its `ShortTimePattern` has one,
  always on the 24-hour clock without AM/PM, as Excel shows it in every region. 17 (`mmm-yy`) is unchanged.
- **German (de-DE) uses Excel's own forms for 15 to 17** (C3): `dd. mmm yy`, `dd. mmm`, `mmm yy`.
- **Month abbreviations (`mmm`) are Excel's** where they differ from .NET's, for the cultures measured (C5): en-IN
  `Sep` (.NET `Sept`), de-DE `Mrz` (.NET `Mär`), ta-IN the full month names (.NET abbreviates). This applies to every
  `mmm` in every date code, built-in or not. Other cultures keep .NET's names (en-GB still shows `Sept`, as it has not
  been measured). The names are fixed in the library, so they do not depend on the ICU version.

| Culture, 5 Mar 2023 09:05 / 5 Sep 2023 | 15 before → after | 16 before → after | 17 before → after | 22 before → after |
|---|---|---|---|---|
| Invariant (default), en-US | unchanged | unchanged | unchanged | unchanged |
| Windows English (India), `dd-MM-yyyy`, `HH:mm` | 5-Mar-23 → 05-Mar-23; 5-Sept-23 → 05-Sep-23 | 5-Mar → 05-Mar | Sept-23 → Sep-23 | 05-03-2023 9:05 → 05-03-2023 09:05 |
| en-GB | 5-Mar-23 → 05-Mar-23 | 5-Mar → 05-Mar | unchanged | 05/03/2023 9:05 → 05/03/2023 09:05 |
| de-DE | 5-Mär-23 → 05. Mrz 23 | 5-Mär → 05. Mrz | Mär-23 → Mrz 23 | 05.03.2023 9:05 → 05.03.2023 09:05 |
| ta-IN (.NET's data) | 5-மார்.-23 → 5-மார்ச்-23 | 5-மார். → 5-மார்ச் | மார்.-23 → மார்ச்-23 | unchanged |

A code the file declares for an id still wins; `Style.NumberFormat` still reports the stored code; full month names
(`mmmm`), stored values and saved files are unchanged.

### Platforms

- The 2.1.0 package ran on an Android phone (Samsung Galaxy M51, Android 12) in a Release (trimmed, AOT-compiled)
  app: 12 of 12 checks passed (PR-6, D-388). README and guide 29.2.

### Tests

- New manual group `regional` (also an xUnit fact; Sheets 44 → 45): every cell of the approved before/after tables
  for invariant, en-US, en-IN (Windows settings and .NET's data), en-GB, de-DE and ta-IN, from `Workbook.Load`,
  `XlsxReader` and `NumberFormatter`, with the cultures pinned so the result does not depend on the ICU version; the
  invariant default for ids 14 to 22; a declared code for 15 still wins; `Style.NumberFormat` unchanged. It also
  prints the text under this PC's `CultureInfo.CurrentCulture`, to compare with Excel on the same PC.
- Layout17's cancellation timing (S-1, D-388): a stop over the limit times a fresh full key derivation and tries once
  more against half of it, so a CI runner that slows down between the two timings no longer fails a cancellation that
  worked (macOS, 640 ms against 423 ms). An ignored cancellation still fails both times.
- LoadBenchmarkTest's "at most 200 bytes per cell" (S-2, D-401): three careful readings (each load in its own method,
  the large-object heap compacted before every reading), the lowest counts, all three printed. One noisy reading on
  macOS (222) no longer fails it; a real regression still fails every reading.

## 2.1.0 (2026-11-12)

A minor release (D-298, D-306, D-323, D-329): everything is additive, and existing calls compile and behave as before,
apart from the display-text fixes below. Sheets folders, plus one page hash in each of Layout's three printed-page
records (C1); no shared change.

### New API

- **`Workbook.SaveTo(Stream, EncryptionOptions)`** (D3): an encrypted model save straight to a stream, the same file as
  `SaveTo(path, EncryptionOptions)`. The stream is written from its position, flushed and left open, and need not be
  seekable. Null `encryption` throws `ArgumentNullException`, as the path version does.
- **Writer options on every save** (B): `Workbook.SaveTo(path or stream, XlsxWriterOptions)`;
  `ToXlsx<T>(path or stream, XlsxWriterOptions, configure)`; `ToXlsx(DataTable, path or stream, XlsxWriterOptions,
  configure)`; `new XlsxExport(path or stream, XlsxWriterOptions)`. So every save can encrypt, choose its temp folder
  or memory, and write inline strings. On a `Workbook` save the `Default…Format` options format the cells that
  hold a date, time or `TimeSpan` without a style, as on `XlsxWriter`. Null options are the defaults.
  - Also new: **`ToXlsx(DataTable, Stream)`** and `ToXlsx(DataTable, Stream, configure)`; a DataTable could only be
    saved to a path.
  - **A literal `null` binds as before.** The older overloads (`SaveTo(path, EncryptionOptions)`, the new
    `SaveTo(stream, EncryptionOptions)`, and every `ToXlsx` overload taking a `configure` lambda) have
    `[OverloadResolutionPriority(1)]`, so `wb.SaveTo(path, null)` and `list.ToXlsx(path, null)` compile and mean
    what they meant, instead of becoming ambiguous (CS0121).
- **`XlsxWriterOptions.TempStorage`** and the enum **`TempStorage { File = 0, Memory = 1 }`** (PR-2, D-299, the same
  shape and meaning as Chuvadi.Docs 2.1.0). `File`, the default, is the existing behaviour. `Memory` keeps the
  per-sheet spools and an encrypted save's package in memory: no file in the temp folder, `TempDirectory` ignored
  (not checked), so saves work on a read-only file system. The in-memory copies are not encrypted; memory grows by
  about 2.5 times the package at the peak, and a spool over about 2 GB fails with the system's `IOException`. A path
  save still writes its output beside the target and replaces it only on success (D-306 Q-C1 (a)), so there is no
  temporary file outside the target folder. The saved file is the same either way. An undefined value throws
  `ArgumentOutOfRangeException`.
- **Header check on the streaming reader** (SH-6, D-306 (a)): `RowReader.HasColumn(name)`, the same lookup as
  `row[name]` (case ignored, text headers only; false without headers); `RowReader.HeaderNames` and
  `SheetReader.HeaderNames`, the header row's raw text by position, null where empty or not text.
  `SheetReader.HeaderNames` is filled once the header row is read, even when the sheet has no data rows.
- **One-line reads from a stream** (PR-3): `ReadXlsx(Stream)` and `(Stream, password, options)` → DataSet;
  `ReadXlsxSheet(Stream)`, `(Stream, sheetName)` and `(Stream, sheetName, password, options)` → DataTable;
  `ReadXlsx<T>(Stream)`, `(Stream, sheetName)` and `(Stream, sheetName, password, options)` → `List<T>`. The same
  results as the path versions; the stream is left open.
- **Widths in screen units** (D-212): `Column.WidthInPixels(maxDigitWidth = 7)` and `WidthInPoints`, the same on
  `ColumnRange` (its stored width; 0 when none), and `SheetFormat.DefaultWidthInPixels` / `DefaultWidthInPoints`.
  ECMA-376 §18.3.1.13, the formula Chuvadi.Layout uses; screen units at 96 dpi, not printed width.
- **`CellReference`** (D-212): `ColumnLetters(int)`, `ColumnIndex(string)` (new), `ToA1(row, column)` and
  `ParseA1(address)`, the library's own conversions with the same results and exceptions. `ParseA1` rejects `$`,
  lower case and ranges, and checks the shape, not the range.
- **`XlsxLimitExceededException(limitName, limit, actual, detail, Exception innerException)`** (N1, D-329), the same
  constructor as Chuvadi.Docs' `DocxLimitExceededException`.
- **Trimming and NativeAOT** (PR-1, F1 and F2): `[DynamicallyAccessedMembers(PublicProperties)]` on `T` of
  `ToXlsx<T>`, `XlsxExport.AddSheet<T>`, `XlsxExportConfig<T>` and `ReadXlsx<T>`, and the package now sets
  `IsTrimmable` and `IsAotCompatible`, so the analyzers run on every build (0 warnings). Under NativeAOT,
  `ToXlsx<T>` wrote empty cells and `ReadXlsx<T>` returned empty properties, silently; a NativeAOT publish now
  round-trips them with the same values as JIT. Source and binary compatible; a generic method of yours that passes
  its own `T` on gets IL2091 in a trim-analysed build until it carries the same attribute.

### Bug fixes

- **Times and dates below serial 1 showed `########`** (SH-9 C1). The reader returns serial 0.375 as 09:00 on
  30 December 1899; `NumberFormatter.ToSerial` mapped that back to −0.625, a negative date. It now maps a DateTime on
  1899-12-30 to its time of day, the writer's rule since 2.0.5: 0.375 under `hh:mm:ss` shows `09:00:00` and 0 under
  `dd-mm-yyyy` shows `00-01-1900`, as Excel does. `NumberFormatter.ToSerial(new DateTime(1899, 12, 30, 9, 0, 0))`
  returns 0.375 (was −0.625); every other date gives the same serial as before.
- **An old binary .xls (Excel 97–2003), or another compound file that is not an encrypted xlsx, asked for a
  password** (fixed in the 2.0.5 package, first listed here). `Workbook.Load`, `XlsxReader.Open` and the `ReadXlsx` readers threw `XlsxPasswordRequiredException`
  ("This file is encrypted…"), or with a password a format error about a missing EncryptionInfo stream. They now
  throw `XlsxFormatException` naming the old format, for example "This is an Excel 97-2003 binary file (.xls), not an
  Office Open XML package, and it is not encrypted." Encrypted xlsx files still ask for their password. The change is
  in the shared compound-file reader (D-253, D-293, PR #109), which reached Sheets with 2.0.5; the 2.0.5 notes did not
  mention it.

### Display text

- **Built-in formats 14 and 22 follow the culture's short date** (SH-9 C2, D-306 (a)). They showed their ECMA codes
  (`mm-dd-yy` → "05-18-03", `m/d/yy h:mm`), which no Excel shows: Excel marks both "respond to changes in regional
  settings". They now use `DisplayCulture`'s `ShortDatePattern`, and 22 adds `h:mm`: invariant (the default)
  "05/18/1903", en-US "5/18/1903", en-GB "18/05/1903", de-DE "18.05.1903", Windows set to dd-MM-yyyy "18-05-1903".
  A code the file declares for id 14 or 22 still wins, and `Style.NumberFormat` still reports the stored code. This
  changes `DisplayText` and `GetDisplayString` for every cell with id 14 or 22.

### Package

- Description "Pure-BCL spreadsheet (xlsx) library for .NET. No NuGet dependencies." and tags
  `xlsx;excel;spreadsheet;ooxml;encryption`: "zip" is gone (SH-4). The obsolete `Chuvadi.Sheets.Zip` types stay until
  3.0 (D-203).

### Documentation

- Guide 4.10 and the sections each item names; README "Platforms and threads" (PR-5); a cancellation example for a
  slow open (N2, D-329). An encrypted read still decrypts the package in memory (PR-4, unchanged).

### Tests

- New manual-test groups, each also an xUnit fact (Sheets 36 → 44 with the test below): `saves` (A, B, C, 11
  checks), `headers` (D, 5), `streamreads` (G, 5), `widths` (H1, 4), `cellref` (H2, 3), `displaytext` (C1, C2, 5),
  `limits` (N1, 1). `LegacyOleFileTests` gains the one-line readers, on a path and a stream.
- Layout17's cancellation limit is half the full key derivation with a 250 ms minimum (L, D-297), so a fast machine
  catches an ignored cancellation too (the old 1,500 ms floor was above the whole derivation on Arun's PC).
- ReadSafety's built-in-14 checks expect the invariant short date ("03/15/2023", was "03-15-23").
- Layout's printed-page records (`tests/Chuvadi.Layout.Sheets.Tests/Data`, all three): the page
  `x01-number-formats.xlsx` p1 has a new hash, because C1 now draws its serial 0 and 0.375 cells as Excel does
  (`00/01/1900`, `09:00:00`). Every other page is unchanged; the Layout chat checked and agreed (D-346).

## 2.0.5 (2026-11-10)

A data fix: dates before 1 March 1900 were written one day late (SH-11, D-306). The public API is unchanged.

### Bug fixes

- **Dates from 31 December 1899 to 28 February 1900 were written one day late** (SH-11). Excel's 1900 date
  system counts the fictitious 29 February 1900, so 1 January 1900 is serial 1. The readers already used that rule,
  but every write path converted with `DateTime.ToOADate`, which gives 2:
  - cells written by `XlsxWriter`, `Workbook.SaveTo` and `ToXlsx` (`DateTime`, `DateOnly`, `DateTimeOffset`);
  - `DataValidation.Date` bounds;
  - the formula evaluator behind conditional formats (both directions, so `DATE`, `YEAR`, `MONTH` and `DAY` agree).

  Load → save therefore moved those dates one day later, and 28 February 1900 became serial 60 (the fictitious
  29 February), which reloads as a plain number. The same hit durations: the reader returns a time value from 24
  hours up to 59 days as a `DateTime` in that range, so load → save added 24 hours to it (36:30:00 in an
  `[h]:mm:ss` cell came back as 60:30:00). They are now written with Excel's rule:

  | Value | 2.0.4 wrote | 2.0.5 writes |
  |---|---|---|
  | 1900-01-01 | 2 | 1 |
  | 1900-02-28 | 60 | 59 |
  | 1899-12-31 (Excel's "0-Jan-1900") | 1 | 0 |
| Load → save of a 36:30:00 duration | 60:30:00 (serial 2.52) | 36:30:00 (serial 1.52) |

  Unchanged: dates from 1 March 1900 on, time-only values (a `DateTime` on 30 December 1899, as the reader returns
  for serials below 1), and dates before 30 December 1899. Files are always written in the 1900 date system, as
  before.

### Tests

- New manual-test group `dates1900` (6 checks): every write path, a load → save round trip of serials 1, 30, 59, 61,
  0.375 and a 36:30:00 duration, data-validation bounds and the formula evaluator. Five of the six fail on 2.0.4.
- The streaming-encryption hardening check now spools into its own temporary folder. It scanned the shared temp
  folder, so a stale `chuvadi_sheets_pkg_*.tmp` from an earlier crashed run, or a spool another test was writing at
  that moment, failed it although the save had cleaned up.

## 2.0.4 (2026-11-10)

DataTable column names now match Excel's table names exactly (D-292). The public API is unchanged.

### Bug fixes

- **`ReadXlsx` (DataSet) and `ReadXlsxSheet` (DataTable) named repeated and empty headers differently from
  Excel.** D-285 asked for Excel's naming. Arun's Excel check (Insert > Table on 22 header rows) showed that Excel
  works differently from 2.0.3:
  - every typed header name is reserved, ignoring case, wherever it is in the row;
  - each repeat and each empty header then gets a made-up name from **one shared counter** starting at 1. An empty
    header is `Column` + the counter. A repeat is its name + the counter, but never 1. A name already used moves
    the number on, and the counter continues from the number used plus 1.

  Changed names (2.0.3 → 2.0.4):
  - `Name, (empty), Town`: `Column2` → `Column1`;
  - `Name, (empty), (empty)`: `Column2, Column3` → `Column1, Column2`;
  - `Column3, Name, (empty)`: `Column32` → `Column1`;
  - `Qty, Qty, Qty2`: `Qty2, Qty22` → `Qty3, Qty2`;
  - `Qty, Qty, Town, Town`: `Town2` → `Town3`;
  - `Qty, Qty, (empty), Qty`: `Qty3` → `Qty4`.

  Data columns wider than the header row are named as empty headers. Unchanged: `Qty, Qty2, Qty3`; `qty, Qty2`;
  `Name, Town, Town2`; number, date and boolean headers; header-only sheets; tables with unique headers; values;
  by-name access (`row["Qty"]`, `ReadXlsx<T>`).

  Not observed in Excel, inferred: after a skip, the counter continues from the number used (no observed case
  separates this from continuing from the counter plus 1).

### Tests

- The `datatables` group adds the 22 header rows from Arun's Excel check, with Excel's names as the expected
  result (43 checks).
- Layout17's timing checks no longer depend on a fixed wall-clock limit (D-292):
  - the cancellation checks (key derivation in `Workbook.Load`, `XlsxReader.Open` and `SaveAsync`) allow the
    larger of 1,500 ms and half of a full, uncancelled derivation measured on the same machine;
  - the spin-count cap check proves the order instead of timing it: a wrong password still gets
    `XlsxLimitExceededException`.

## 2.0.3 (2026-11-09)

A bug fix in the one-line DataSet and DataTable readers (SH-10, D-283, D-285, D-286). The public API is
unchanged.

### Bug fixes

- **`ReadXlsx` (DataSet) and `ReadXlsxSheet` (DataTable) failed on some header rows** (SH-10). A header
  row with a repeated name (`Qty, Qty`, compared ignoring case), an empty header cell, or a number, date
  or boolean as a header threw `IndexOutOfRangeException`, so nothing was read; a repeat only in the last
  column was named `ColumnN`. The columns are now built by position, one per header cell:
  - a text header keeps its text exactly;
  - a number, date, boolean or error header is named by its display text (the cell's number format and
    `XlsxReaderOptions.DisplayCulture`), for example `2024`;
  - an empty header is `ColumnN`, N being the column's position, as extra columns already were;
  - a name already used, ignoring case, gets the smallest number from 2 up that makes it unique, as
    Excel numbers repeated table headers: `Qty, Qty, Qty` becomes `Qty, Qty2, Qty3`.
  Cell values are unchanged; the values under the second `Qty` are in `Qty2`.
  **Changed output:** `Name, Town, Town` gave the columns `Name, Town, Column3` and now gives
  `Name, Town, Town2`. Tables whose header names are unique text are unchanged.
- **A sheet with a header row and no data rows gave a DataTable with no columns** (A2). It now has the
  header row's columns, by the same rule, and no rows. A completely empty sheet still has no columns.
- Unchanged: `RowReader` access by header name, `GetDisplayString(name)` and `ReadXlsx<T>`, where the
  first occurrence of a name wins and only text headers have names (as documented in 2.0.1).

### Tests

- New manual-test group `datatables` (21 checks): every naming case, header-only and empty sheets,
  DataSet and DataTable overloads, an encrypted file, and by-name access unchanged.
- The manual-test groups' summary exceptions now name the first five failed checks and their messages,
  so a CI log shows which check failed (D-286).

## 2.0.2 (2026-11-07)

Bug fixes in how the readers follow references inside the package (D-211, D-219). The public API is
unchanged, and every well-formed file reads exactly as in 2.0.1.

### Bug fixes

- **Relationship targets with dot segments did not resolve** (G1). A target such as
  `./worksheets/sheet1.xml`, `/xl/../xl/worksheets/sheet1.xml` or `./xl/workbook.xml` was looked
  up literally, so the file did not open, although Excel opens it. Targets are now resolved as
  OPC Part 2 §9.3 and RFC 3986 §5.2.4 say, at the root, workbook and sheet level: a leading "/"
  is relative to the package root, any other target to the source part's folder, then "." and
  ".." segments are removed (a ".." above the root stops at the root). A target without dot
  segments resolves to the same part as before.
- **A missing workbook or worksheet part was reported as a missing file** (G2). When the
  workbook part or a worksheet part was neither in the zip nor declared in
  `[Content_Types].xml`, `Workbook.Load`, `XlsxReader.Open`, the `SheetReader` reads
  (`Rows`, `ReadLayout`, `ReadDrawings`, `ReadComments`, `ReadHeaderFooterPictures`) and the
  `ReadXlsx` extensions threw a bare `FileNotFoundException`, against the 2.0.0 error contract.
  They now throw `XlsxFormatException` with the `FileNotFoundException` as `InnerException`.
  Opening a path that does not exist is still `FileNotFoundException`; a declared but missing
  part is still `XlsxFormatException` with an `InvalidDataException` inside; missing optional
  parts are still skipped.
- **A text cell whose shared string did not exist showed its index as text** (F3). For a
  shared-string cell (`t="s"`) with an index past the end of the table, a negative index, a
  value that is not a number, or no shared-string table at all, the readers returned the raw
  value ("99") as the cell's text, and load → save wrote it back. Such a file is now a damaged
  file: `XlsxFormatException` "… cell A3 on sheet 'Data' refers to shared string 99, but the
  workbook has 1." (the message never repeats cell content). `Workbook.Load` and `ReadXlsx`
  throw while loading; `SheetReader.Rows` throws at the row that holds the cell, after the rows
  before it. A text cell with no value or an empty value still reads as an empty cell.

### Documentation

- README and guide: the errors table names the two missing-part cases and unresolvable
  shared-string references; encrypted reads hold the decrypted package in memory (D-217, PR-4).
- The guide has a section 4.6 for 2.0.2.

## 2.0.1 (2026-11-05)

Bug fixes for saving (D-183, D-185, D-187). The public API is unchanged; `ZipFormatException` is now
marked obsolete. Unencrypted saved bytes are unchanged; encrypted containers up to about 7 MB are
byte-identical for the same encrypted package (the encryption itself is random per save, as before).

### Bug fixes

- **Encrypted files larger than about 7 MB could not be opened** (D-185). The shared compound-file
  writer listed at most 109 FAT sectors and wrote no DIFAT sectors, so any container larger than
  7,143,424 bytes was saved without an error but was unreadable: our reader reported a missing
  EncryptionInfo stream, other tools an out-of-range directory. It now writes DIFAT sectors
  ([MS-CFB] §2.5, §2.6.3) after the FAT sectors; files that need 109 FAT sectors or fewer are
  byte-identical to 2.0.0. Present in every release since encryption was added; files saved
  before must be saved again. The same fix reaches Chuvadi.Docs through the shared writer.
- **Saving to a stream closed it** although documented as left open: `Workbook.SaveTo(Stream)`,
  `XlsxWriter.Create(Stream)` with `Save`/`SaveAsync`, `ToXlsx(..., Stream)` and
  `new XlsxExport(Stream)`. The stream is now flushed and left open, positioned after the written
  bytes. Same in every 1.x release.
- **An encrypted save to a stream overwrote it from the start and failed on a non-seekable
  stream** (`NotSupportedException`). The compound-file writer no longer seeks: it writes from the
  stream's current position and works on any writable stream.
- **A path save emptied the target before the save succeeded.** `XlsxWriter.Create(path)`
  truncated the file at once (a writer disposed without `Save`, or an app that failed before
  `Save`, left 0 bytes), and `Workbook.SaveTo(path, EncryptionOptions)` truncated it before key
  derivation. Every path save (`Workbook.SaveTo(path)`, `Workbook.SaveTo(path, EncryptionOptions)`,
  `XlsxWriter.Create(path)`, `ToXlsx(path)`, `new XlsxExport(path)`) now writes
  `.<name>.<8 hex>.tmp` beside the target and replaces the target only when the save succeeds.
  A failed or cancelled save, or `Dispose` without `Save`, keeps an existing file and removes the
  temporary file. Unchanged: a missing folder, a read-only or locked target, or a folder of that
  name fails at `Create` (or `SaveTo`) with the same exception and message; a replaced file keeps
  its permission bits on Unix and its attributes and security settings on Windows; a symbolic
  link is kept and the file it points to is written. New: the file appears only at `Save`.
- **Encrypted saves left plaintext on disk.** The package was staged in a plaintext temporary
  file (`chuvadi_sheets_pkg_*.tmp`) that survived a crash, and the streaming writer's sheet spools
  held the sheet XML in plaintext. For an encrypted save every temporary file is now encrypted
  (AES-256-CTR, a one-time key and nonce held only in memory; the D-47/D-155 design, now shared
  with Chuvadi.Docs as `Chuvadi.Internal.Crypto.EncryptedSpool`).
- **Temporary files were readable by other users** on Linux and macOS with the usual umask. Every
  spool is now created owner-only (mode 600), opened exclusively and deleted on close, so the
  operating system removes it even if the process dies.

### Obsolete

- `Chuvadi.Sheets.Zip.ZipFormatException` is marked `[Obsolete]` with the same message as the
  rest of `Chuvadi.Sheets.Zip` (warning CS0618). It was left unmarked in 2.0.0 only because
  Chuvadi.Layout.Sheets still named it.

### Documentation

- Header names (`row["Name"]` and the named getters): matching rules, what an unknown name
  returns, and the error with headers off (XML docs, guide 16.3).
- `SetColumnWidth`/`SetColumns`: spans are written as given; applications differ on overlapping
  spans (Excel and `Workbook.Load` apply the later span, LibreOffice the earlier), so do not overlap them.
- The guide is updated for 2.0.1 (sections 4.3, 4.5, 6.4, 7.3, 7.6, 16.3, 25.1, 30, 33).

## 2.0.0 (2026-11-05)

A major version: the public namespace is renamed, and every error caused by a malformed file now
has one exception type. Also: the old zip API is marked obsolete, and saving many relationships
(hyperlinks, pictures) is no longer quadratic. Values, styles, text and saved output are unchanged.

### Breaking changes and how to migrate

- **Namespace `Chuvadi.Sheets.Excel` is now `Chuvadi.Sheets.Model`** (D-97, matching
  `Chuvadi.Docs.Model`). Every type keeps its name and members.
  - Replace `using Chuvadi.Sheets.Excel;` with `using Chuvadi.Sheets.Model;`, and any fully
    qualified `Chuvadi.Sheets.Excel.` names the same way.
  - Recompile: code built against 1.x does not run against 2.0 (the type names changed).
  - Chuvadi.Layout.Sheets, Chuvadi.Layout.Docs tests and the Layout samples are updated in the
    same release (namespace lines only).
- **Every malformed-input error is `XlsxFormatException`**, with the original exception as
  `InnerException`.
  - Covered: `XlsxReader.Open`, `Workbook.Load`, row enumeration, `ReadLayout`,
    `ReadDrawings`, `ReadComments`, `ReadHeaderFooterPictures`, `ReadChartSheet`,
    `GetImageBytes` and the `ReadXlsx` extensions.

  | The file has | 1.x threw | 2.0 throws |
  |---|---|---|
  | No zip, a damaged or truncated zip, a missing part | `InvalidDataException` | `XlsxFormatException` (`InvalidDataException` inside) |
  | Malformed XML in a part (including with `StrictXml`) | `XmlException` | `XlsxFormatException` (`XmlException` inside) |
  | A damaged relationship entry, such as an empty `Id` | `ArgumentException` | `XlsxFormatException` (`ArgumentException` inside) |
  | A failed integrity check of an encrypted file | `InvalidDataException` | `XlsxFormatException` (`InvalidDataException` inside) |
  | **Bug fix:** a damaged encrypted container, with a password given | `XlsxPasswordRequiredException` | `XlsxFormatException` |

  - Unchanged:
    - a missing or wrong password is `XlsxPasswordRequiredException`; without a password the
      container is not read, so damage is reported only once a password is given;
    - read limits are `XlsxLimitExceededException`, except `MaxPartBytes`, which is still
      `InvalidDataException`, with the same message and not wrapped. New in 2.0: that exception
      carries `Data["Chuvadi.Sheets.ReadLimit"] = true` (a boxed `bool`), set at both places
      the limit is checked: when the zip declares a part larger than the limit, and when more
      bytes than the limit are actually inflated from a part. It tells a size limit apart from
      a malformed file;
    - cancellation is `OperationCanceledException`;
    - with `StrictXml` off, a malformed theme or chart part is still skipped.
  - Migrate:
    - `catch (XmlException)` and `catch (InvalidDataException)` around reads become
      `catch (XlsxFormatException)`;
    - keep `catch (InvalidDataException)` only for `MaxPartBytes`;
    - see the README, "Errors", for the full list.
- **`Chuvadi.Sheets.Zip` is obsolete** (D-150) and will be removed in the next major version:
  use the Chuvadi.Zip package.
  - Its types and extension methods now produce warning CS0618.
  - `ZipFormatException` is not marked yet, because Chuvadi.Layout.Sheets still names it; it is
    removed with the rest.

### Performance

- **Saving many relationships is linear** (shared package code, D-149).
  - The package checked each new relationship id against every earlier one; it now uses a set.
    Saving 50,000 hyperlinks took 6.8 s and now takes 0.37 s.
  - The relationships are written in the same order.
  - A duplicate id is refused with the same exception and message.

### Tests

- **New `errors` group, 10 checks, also an xUnit fact (22 in total).** Covers:
  - not a zip, truncated zip, malformed sheet XML, missing parts;
  - a damaged relationship entry and a malformed comments part;
  - unchanged behaviours (lenient theme, `MaxPartBytes`);
  - encrypted files: no or wrong password, damaged container, failed integrity check.
- **`perf` group, 2 more checks (5 in total):** saving 50,000 hyperlinks, and the
  duplicate-relationship-id error.
- **Fictional data:** test data and the README example use fictional names; the 1.4.0 entry
  below no longer names an application.

## 1.8.0 (2026-11-04)

Performance only: `Workbook.Load` needs about a third of the memory and less time. No change to
the public API, to any value, style or text a caller reads, to saved output, or to exceptions.

### Performance
- **Styles are shared, not copied into every cell.** A loaded cell referred to its resolved style
  by carrying a full copy (264 bytes, present even in unstyled cells). Cells now refer to one
  immutable, internal holder per cell format. `Cell.Style` still returns the same `CellStyle`
  value, as a copy, so nothing a caller can reach is shared or mutable. Setting `Cell.Style`
  works as before.
- **Adding a cell takes one hash lookup instead of two.**
- **Fewer allocations while reading cell values:** a cell's `<v>` or `<f>` text is taken straight
  from the XML reader when it is a single text node, without a `StringBuilder` per value.
- **Measured** on a 10 MB workbook (1.75 million cells, read from memory, 2 cores, warm):
  - model memory 641 MB → 213 MB (383 → 127 bytes per cell), peak working set 1.8 GB → 0.66 GB;
  - allocations 1,090 MB → 427 MB, garbage-collector pauses about 1.0–1.3 s → 0.4 s;
  - `Workbook.Load` about 2.9 s → 1.6–1.8 s; the slowest single load 9.8 s → 1.9 s.

### Tests
- **New `perf` manual group, 3 checks** (`LoadBenchmarkTest`), run with `all` or `-- perf`. It
  generates the 10 MB workbook in memory and checks:
  - the model and the streaming reader return the same value for every cell;
  - the loaded model keeps at most 200 bytes per cell;
  - load times are printed against the 2 s target. Only a generous 15 s limit fails the check.
- Not part of the xUnit suite, which runs tests in parallel and would distort the measurements.

## 1.7.0 (2026-10-29)

The Layout importer's requests from running it over the Apache POI corpus: rich text,
hyperlinks, the fill position, files from other writers, Strict OOXML, cells outside the grid,
faster number formatting, comments, header/footer pictures and chart sheets. Also adopts the
shared-crypto change (D-25). Additive and source-compatible. A workbook that uses none of the
new features writes the same bytes as 1.6.1.

### Features
- **Rich text.** Strings made of runs with their own fonts (shared strings and inline strings)
  are read with their runs.
  - New types: `RichText` (`Runs`, `Text`), `RichTextRun` (`Text`, `Font`, `ResolvedColor`)
    and `RichTextFont`. `RichTextFont` holds every `<rPr>` property as stored: name, size,
    bold, italic, underline, strike, super/subscript, colour (`ColorRef`), family, charset,
    scheme, outline, shadow, condense, extend. A property the run does not state is null.
  - Model: `Cell.RichText`. Streaming: `RowReader.GetRichText(col)`. `Value` stays the plain
    text, so code that reads strings is unaffected.
  - Written as well: set `Cell.RichText` (or `Value` to a `RichText`), or pass a `RichText` as
    a value to the streaming writer. Shared and inline strings are both supported, and load →
    save keeps the runs. Before 1.7.0 they were flattened to plain text.
  - Phonetic guides (`<rPh>`) are not part of the text. This was already so for shared
    strings and is now also so for inline strings, where 1.6.1 appended the phonetic text.
- **Hyperlinks.** `Hyperlink` (`Reference`, `Target`, `Location`, `Tooltip`, `Display`, the
  parsed range and `Contains`), read from `<hyperlinks>` with targets resolved through the
  sheet's relationships.
  - Model: `Sheet.Hyperlinks` (editable), `AddHyperlink`, `FindHyperlink`. Streaming:
    `SheetLayoutInfo.Hyperlinks`.
  - Load → save keeps them; before 1.7.0 they were dropped. A loaded link whose target
    relationship is missing (no target and no location) is not written.
  - New `SheetWriter.AddHyperlink(Hyperlink)` links ranges and places within the workbook on
    the streaming writer; external targets become relationships as before.
- **Fill position.** New `FormattedValue.FillIndex`: the index in `Text` where the repeat fill
  (`*x`) goes. For `_($* #,##0.00_)` and 1234.5 it is 2 (" $" | "1,234.50 "). It is an init
  property, so positional construction and deconstruction are unchanged.
- **Comments.** `CellComment` (`Reference`, `Row`, `Column`, `Author`, `Text`, `RichText`,
  `Anchor` (`CommentAnchor`), `Visible`), read from the comments part and its VML shapes.
  - Model: `Sheet.Comments` (editable), `AddComment`. Streaming: `SheetReader.ReadComments()`.
    New `SheetWriter.AddComment(CellComment)`.
  - Load → save keeps text runs, box anchor and visibility; before 1.7.0 comments were dropped.
- **Header/footer pictures.** `HeaderFooterPicture` (`Section`, `Part`, `Kind`, size in points,
  `ImagePartName`, `ContentType`, `GetImageBytes()`), from the legacyDrawingHF part.
  - Model: `Sheet.HeaderFooterPictures`. Streaming: `SheetReader.ReadHeaderFooterPictures()`.
  - Read-only: not written on save.
- **Chart sheets.** `ChartSheet` (`Name`, `Visibility`, `WorkbookIndex`, `PageSetup`, `View`,
  `TabColor`, `Drawings`, `Chart`).
  - Model: `Workbook.ChartSheets`. Streaming: `XlsxReader.ChartSheets` and
    `ReadChartSheet(info)`.
  - Read-only: `SaveTo` writes worksheets only, as before.
- **Files from other writers.**
  - Part names are matched case-insensitively and '\' is accepted as a separator, so
    workbooks like POI's 49609.xlsx ("[content_types].xml", `xl\styles.xml`) now open. This is
    in the shared `OoxmlPackage` (see the shared-ooxml change).
  - Shared strings are found through the workbook's relationship first.
- **Strict OOXML.** Workbooks in the ISO/IEC 29500 Strict namespaces
  (http://purl.oclc.org/ooxml/...) are read like Transitional ones: sheets, shared strings,
  styles, formulas, hyperlinks, drawings and charts. Before 1.7.0 they loaded with no sheets.
  - New `Workbook.IsStrict` and `XlsxReader.IsStrict`.
  - Saving writes Transitional.
  - The Strict `dateCompatibility` attribute is not applied.
- **Cells outside the grid.** Rows numbered below 1 or above 1,048,576, and cells whose column
  is beyond XFD (or whose reference has no column letters), are left out instead of loaded.
  Values are never moved or altered. They are reported:
  - Model: new `Workbook.LoadWarnings` (`LoadWarning`: `Kind`
    = `LoadWarningKind.CellsOutsideGrid`, `SheetName`, `Count`, `Reference`, `Message`).
  - Streaming: new `SheetReader.OutOfGridRows`, `OutOfGridCells` and
    `FirstOutOfGridReference`.
  - New constants `SheetReader.MaxRow` and `MaxColumn`.
  - Column letters in cell references are now matched case-insensitively.
- **Shared crypto (D-25).** Takes the Docs chat's Crypto files.
  - New `XlsxReaderOptions.MaxSpinCount`, default 500,000, also set by
    `ForUntrustedInput()`. An encrypted file that declares a higher key-derivation spin
    count fails before derivation with `XlsxLimitExceededException` ("MaxSpinCount"). Set it
    to null to lift the cap.
  - The reader's `CancellationToken` now interrupts decryption inside key derivation, on
    both `Workbook.Load` and `XlsxReader.Open`.
  - `XlsxWriter.SaveAsync`'s token cancels the encryption pass.
  - The Docs chat reports the encrypted output byte-identical to before, with key derivation
    about 3.4x faster.
- **`ColorRef` factories:** `FromRgb`, `FromTheme`, `FromIndexed`, `Automatic`.

### Performance
- **Number formatting is about 4x faster and allocates about 25x less.** For 100k values with
  "#,##0.00": ~40–60 ms and 63 bytes per value, down from ~150 ms and ~1,650 bytes.
  - The layout of a digit section is computed once per format code.
  - The culture's group sizes are cached (`NumberFormatInfo.NumberGroupSizes` copies its
    array on every read).
  - Digits are written straight into a reused buffer.
  - The output was checked identical to 1.6.1 for 471,744 combinations: 39 format codes ×
    3,024 values (plus text) × invariant, en-IN, de-DE and fr-FR.

### Fixes
- Load → save no longer fails on a sheet whose last stored row has customFormat but no style
  (POI 57828.xlsx). This was a 1.6.0 regression.

### Tests
- **New `layout17` group: 19 checks.** It covers:
  - lenient part names, and case-only duplicate entries;
  - a Strict workbook (sheets, strings, styles, formulas, hyperlinks, a drawing), and its
    re-save;
  - rows and cells outside the grid, with the warnings and counters;
  - `FillIndex` for accounting, leading, trailing, date, text and fraction fills;
  - number-format text and allocations;
  - rich shared and inline strings with every font property, theme colours and phonetic
    runs, round-trip, and rich text built in code;
  - hyperlinks of every kind, round-trip and the streaming writer;
  - comments with Excel-style VML, and round-trip;
  - header/footer pictures;
  - chart sheets;
  - the customFormat-row fix;
  - `MaxSpinCount`, cancellation inside key derivation, and `SaveAsync` cancellation.
- **New xUnit fact** running the group.
- **Cross-check.** Apache POI workbooks load, save, reload with identical values and open in
  LibreOffice: 49609, the four Strict files, poc-shared-strings, SimpleWithComments,
  comments, 52425, 57828, WithVariousData, chart_sheet and others. LibreOffice reads the
  saved rich-text runs, links and comments.

## 1.6.1 (not released separately; included in 1.7.0)

Chart metadata on sheets, plus two small helpers for the Layout importer. Read-side and
additive; writer output is unchanged.

### Features
- **Chart metadata.** `DrawingObject.Chart` (`ChartInfo`) is filled for chart frames, both in
  `Sheet.Drawings` and in `SheetReader.ReadDrawings()`.
  - `ChartInfo` gives:
    - `Type` (`ChartType`) and `Plots`, of which combo charts have several (`ChartPlot`:
      type, 3-D, grouping, scatter style);
    - `Title` (rich text as plain text, or the cached text of a title cell), `TitleFormula`
      and `AutoTitleDeleted`;
    - `AxisTitles`, `LegendPosition` and `Style`.
  - Each `ChartSeries` has `Name` and `NameFormula`, `Categories`, `Values`, `XValues`,
    `YValues`, `BubbleSizes` and an explicit `Color`.
  - Each data reference (`ChartDataReference`) has its `Formula`, `IsNumeric`, `FormatCode`,
    `PointCount` and `CachedValues`, kept as stored text (with gaps as null), plus
    `CachedNumbers`.
  - Excel 2016 charts (chartex: waterfall, funnel, treemap, sunburst, histogram, box and
    whisker, map) come back as `ChartType.Extended` with `ExtendedType`, the title and the
    series data.
  - In `mc:AlternateContent`, the chart frame now wins over Excel's "chart not available"
    fallback text box.
  - Metadata only: charts are not rendered or written. `Chart` is null when the chart part is
    missing.
- **`Sheet.FindCell(row, col)` / `FindCell(address)`** look up a cell without creating it.
- **Default column width.** New `Column.EffectiveWidth` and `SheetFormat.DefaultWidth()`, which
  `SheetLayoutInfo.ColumnWidth` now shares.

### Docs
- **New `docs/Chuvadi.Sheets/LAYOUT-INTEGRATION.md`.** It lists the exact APIs Layout should
  call for display text, effective styles, dimensions, merges, page setup, conditional
  formats, drawings and charts.

### Tests
- **New `charts` group: 6 checks.** It covers:
  - a combo bar+line chart with a rich title, caches with gaps, axis titles, legend, style
    and series colour;
  - a pie chart with a cell-reference title;
  - a 3-D bar chart together with a scatter plot;
  - a chartex waterfall chart inside mc:AlternateContent;
  - the streaming path;
  - a missing chart part;
  - the new helpers.
- **Cross-check.** Charts written by openpyxl, and the same file re-saved by LibreOffice, read
  correctly.

## 1.6.0 (not released separately; included in 1.7.0)

Sheet fidelity for the Layout engine: the rest of a loaded sheet round-trips (rows, columns,
views, panes, tab colour, visibility), conditional formatting and data validation are read,
preserved and evaluated per cell, and pictures and shapes on sheets are read. Additive and
source-compatible, apart from the behaviour changes listed below. A sheet that uses none of
the new options writes the same bytes as 1.5.0.

### Features
- **Rows.**
  - `sheet.Rows[n]` is settable: `Height`, `CustomHeight`, `Hidden`, `OutlineLevel` (0–7),
    `Collapsed`, `Style`, `ThickTop` and `ThickBottom`.
  - Rows that have settings but no cells are written too.
  - Streaming writer: `RowFormat` with `WriteRow(RowFormat, values)` and
    `WriteRow(RowFormat, Action<RowBuilder>)`.
  - A `Row` from the streaming reader (`RowReader.Attributes`) stays read-only.
- **Columns.**
  - `sheet.Columns[n]` gains settable `Hidden`, `OutlineLevel`, `Collapsed`, `BestFit` and
    `Style`.
  - Loaded `<col>` spans that are hidden, grouped or styled are kept even without a width.
  - Streaming writer: `SetColumns(from, to, ColumnFormat)` covers width, hidden, outline,
    collapsed, best-fit and style.
- **Sheet format.** `SheetFormat` is settable: default row height and column width, base
  width, zero/custom height, thick borders, outline summary positions. It is written when set
  or loaded. `outlineLevelRow` and `outlineLevelCol` are computed at save. Exposed as
  `Sheet.Format` and `SheetWriter.Format`.
- **Sheet view.** New `SheetView` class, exposed as `Sheet.View` and `SheetWriter.View`.
  - Settings: gridlines, headings, zeros, ruler, formulas, outline symbols and white space;
    right-to-left; tab selected; view mode; top-left cell; zoom for each view.
  - Panes: frozen, split or frozen-from-split (`SheetPane`), with `Freeze(rows, cols)` and
    `Split(xTwips, yTwips, topLeft)`.
  - `Selections` per pane, plus `Select(cell)`.
  - The 1.4.0 `Sheet.ShowGridLines`, `RightToLeft`, `ViewMode` and `ZoomScale` become
    settable shortcuts into `View`. `FreezeRows`, `FreezeColumns`, `FreezeRowCount` and
    `FreezeColumnCount` now use `View`, so loaded frozen panes are kept.
- **Tab colour, visibility, active sheet.**
  - `Sheet.TabColor` and `SheetWriter.TabColor` (RGB; a loaded theme or indexed colour is
    resolved).
  - Settable `Sheet.Visibility` and `SheetWriter.Visibility`.
  - `Workbook.ActiveSheet`, `XlsxWriter.ActiveSheetIndex` and `XlsxReader.ActiveTab`.
  - Saving checks that at least one sheet is visible and that the active sheet is visible.
- **Streaming writer prologue.** `sheetPr`, `sheetViews`, `sheetFormatPr` and `cols` are built at
  save and inserted after `<worksheet>`. View, format, columns, tab colour and fit-to-page can
  therefore be set at any time until save. `AutoFitColumns` still has to come before the first
  row, so that every row is measured.
- **Conditional formatting, read.**
  - `Sheet.ConditionalFormats` and `SheetLayoutInfo.ConditionalFormats` hold
    `ConditionalFormatting` objects: `Ranges`, `Rules`, `Pivot`.
  - Each `ConditionalRule` has a type: cellIs, expression, colorScale, dataBar, iconSet, top10,
    aboveAverage, duplicate/unique, the four text rules, blanks, errors or timePeriod.
  - Rule fields: priority, stopIfTrue, operator, formulas, text, period, rank/percent/bottom,
    above/equal/stdDev.
  - Styling: the stored `DifferentialFormat` (`DxfId`, `LoadedFormat`), plus `Style`, a
    resolved `DifferentialStyle` with RGB colours.
  - Scale details: `ColorScaleInfo`, `DataBarInfo` and `IconSetInfo`, with `ConditionalValue`
    thresholds.
  - Excel 2010 (x14) extension blocks are read. Data-bar details (solid or gradient, border,
    negative colours, axis, automatic min/max, lengths) are merged into the rule they extend.
  - Rules stored only in the extension (e.g. one referring to another sheet) come back with
    `FromExtension` set.
- **Conditional formatting, write.**
  - Every rule is written back: loaded rules, `new ConditionalRule(...)` and the existing
    helpers.
  - `AddConditionalFormatting(ConditionalFormatting)` is new on `Sheet` and `SheetWriter`.
  - The writer now emits `<dxfs>`.
  - Priorities left at 0 are numbered after the highest priority in use.
  - Text and time-period rules built in code get the formulas Excel itself writes for them.
  - Extension rules and data-bar details are written to the x14 `extLst`.
  - New helpers: `ConditionalFormat.Expression(formula, style)` and a two-colour
    `ColorScale.Custom`.
- **Conditional formatting, evaluate.** `sheet.EvaluateConditionalFormats(options)` builds a
  `ConditionalFormatEvaluator`; for streaming, use
  `new ConditionalFormatEvaluator(formats, styles, ICellValueSource, options)`.
  - `Evaluate(row, col)` returns a `ConditionalFormatResult`:
    - effective fill, pattern, font colour, bold, italic, underline, strikethrough, number
      format and borders;
    - `DataBar` (fraction, length, min, max, negative, colour) and `Icon` (set, index,
      count);
    - `ApplyTo(CellStyle)`, `MatchedRules` and `NotEvaluated`.
  - Precedence follows Excel: priority order, the higher-priority property wins, and
    stopIfTrue stops lower-priority rules.
  - Evaluated:
    - cellIs, with literals, references or expressions as operands;
    - expressions through a small evaluator, with comparisons, arithmetic, `&`, `%` and about
      50 functions (listed on `ConditionalFormatEvaluator`);
    - 2- and 3-colour scales;
    - data bars and icon sets, as metadata;
    - top/bottom N and N%;
    - above/below average, with sample standard deviation;
    - duplicate and unique values;
    - the text rules, blanks and errors;
    - time periods against an injectable today (`ConditionalFormatOptions.Today`).
  - Not evaluated, and reported in `NotEvaluated`: other functions, references to other sheets
    or workbooks, defined names, structured references, and table styles.
- **Data validation.**
  - Read and written back: `Sheet.DataValidations` and `SheetLayoutInfo.DataValidations`.
  - `DataValidation` gains public `Kind` (`DataValidationType`), `Comparison`, `Formula1` and
    `Formula2`.
  - New settable options: `ErrorStyle` (`DataValidationErrorStyle`), `ShowErrorMessage`,
    `ShowInputMessage` and `ImeMode`. The two show flags are nullable; null keeps the 1.5.0
    behaviour.
  - New factories: `Custom(formula)`, `Time(min, max)` and `Create(kind, comparison, f1, f2)`.
  - Lists stored in the Excel 2010 extension (cross-sheet lists) are read too, and written back
    in the main element.
- **Drawings, read.** `Sheet.Drawings` and `SheetReader.ReadDrawings()` return
  `DrawingObject` items. Each has:
  - `Kind`: Picture, Shape, Connector, Group (with `Children`), Chart or Other;
  - name, alt text and title, hidden, rotation, flips, own transform and a group's child
    space;
  - `Anchor` (`DrawingAnchor`): two-cell (with `EditAs`), one-cell or absolute;
    `DrawingPoint` From/To with 1-based column and row plus EMU offsets; size and position in
    EMU.
  - Pictures: content type, part name, crop, `GetImageBytes()` and linked target.
  - Shapes: preset geometry, plain text, fill and line colour (srgb, sys, preset and theme
    colours with lumMod/lumOff/tint/shade, and colours from the shape style), and line width.
  - Charts: the chart part name.

  `mc:AlternateContent` is unwrapped. The model loads image bytes up front;
  `XlsxReaderOptions.LoadImageData = false` skips them. The streaming reader reads them on
  demand while it is open. Read limits apply to every part. `Emu` helpers are included.
- **Streaming layout.** `SheetLayoutInfo` adds `View`, `TabColor`, `ConditionalFormats` and
  `DataValidations`. `ShowGridLines`, `RightToLeft`, `ViewMode` and `ZoomScale` now read from
  `View`.

### Behaviour changes
- **`ConditionalFormat.CellIs` styles now show.** The style is written as a dxf, and the
  rule points at it. The writer no longer adds an unused cell format for it, so `styles.xml`
  changes for code that uses CellIs.
- **Load → save keeps more.** Row and column settings, the sheet format, the sheet view
  (including frozen panes), tab colour, sheet visibility, the active sheet, conditional
  formats and data validation are now kept. Before, they were dropped and every sheet came
  back visible. A loaded file whose active tab is a hidden sheet saves with the first visible
  sheet active.
- **Streaming writer shape rules relaxed.** `SetColumnWidth`, `FreezeRows` and
  `FreezeColumns` no longer throw after the first row. Column spans are written sorted by
  column.
- **`ConditionalFormatRule` can no longer be subclassed outside the library.** The writer
  never wrote such rules anyway. Every rule is now a `ConditionalRule`.
- **`Sheet.ConditionalFormats` and `Sheet.DataValidations` are public.** They were internal
  in 1.5.0.

### Not in 1.6.0
- Drawings are not written: load → save drops pictures and shapes, as before.
- Header/footer images, comment shapes, form controls and in-cell pictures are not read.
- Cancellable decryption waits for the shared-crypto change from the Docs chat.

### Tests
- **New `fidelity` group: 17 checks.** It runs on an Excel-shaped fixture with x14 blocks,
  a picture, a text box, a chart frame and a group. It covers:
  - row, column, view, pane, selection, tab colour and visibility, read and round-trip;
  - model setters and validation;
  - every writer shape option in schema order, and save validation;
  - LibreOffice re-save keeping panes, hidden rows and columns, tab colour and height;
  - conditional formats read with all details, round-trip, and kept by LibreOffice;
  - CellIs dxf bytes;
  - the evaluator on the fixture and on every evaluated rule type, including stopIfTrue and
    not-evaluated reporting;
  - every rule type written and read back;
  - data validation factories and options;
  - streaming `ReadLayout` extras;
  - drawings in the model and streaming.

## 1.5.0 (not released separately; included in 1.7.0)

Formulas with cached results on read and write, page setup on the streaming reader and on
write, defined names on read and write, for the Layout engine. Additive and
source-compatible, apart from the behaviour changes listed below. A sheet that sets no new
option writes the same bytes as 1.4.0, except where the schema-order fix applies.

### Features
- **Formulas on read.**
  - Streaming: `RowReader.GetFormula(col)`, `GetFormulaInfo(col)` (a `CellFormula` record
    with `Text`, `Kind` and `Range`) and `HasCachedValue(col)`. The indexer keeps returning
    the cached result.
  - `FormulaKind` is Normal, Shared, Array or DataTable.
  - Shared formulas: each child cell gets its own text. Relative references are shifted by
    the child's offset, `$` parts are kept, and a reference shifted off the sheet becomes
    `#REF!`. The text is expanded only when it is asked for.
  - Model: `Cell.Formula` is filled on load. New `Cell.CachedValue` (settable only on
    formula cells), `Cell.HasCachedValue` and `Cell.ArrayFormulaRange`.
  - `Cell.Value` on a formula cell returns the cached result, so existing readers and
    `DisplayText` work unchanged. Setting `Value` clears the formula; setting `Formula`
    clears the cached result.
- **Formulas on write.**
  - `RowBuilder.Formula(formula, cachedValue)` and `Formula(formula, cachedValue, style)`.
  - `RowBuilder.ArrayFormula(range, formula, cachedValue)`, plus a styled overload.
  - A cached value is written as a number, string, bool, date serial (with the default date
    style when unstyled), duration, or error. A string is written as an error only when it
    equals one of Excel's error literals (`#N/A`, `#DIV/0!`, `#VALUE!`, `#REF!`, `#NAME?`,
    `#NUM!`, `#NULL!`, `#SPILL!`, `#CALC!`, ...).
  - `XlsxWriterOptions.FullCalculationOnLoad` writes `<calcPr fullCalcOnLoad="1"/>`.
  - Auto-fit now measures a formula cell by its cached result, when it has one.
- **Page setup on the streaming reader.**
  - `SheetReader.ReadLayout()` returns `SheetLayoutInfo`:
    - `PageSetup`, including print areas and titles;
    - `Format`, `ColumnRanges`, `MergeRanges` and the stored `UsedRange`;
    - `ShowGridLines`, `RightToLeft`, `ViewMode` and `ZoomScale`;
    - the helpers `FindColumn`, `ColumnWidth`, `IsColumnHidden`, `ColumnStyleIndex` and
      `ColumnStyle`.
  - `ReadLayout()` makes one pass over the sheet part and skips the cell data without parsing
    it. The result is cached. Read limits and the cancellation token apply.
  - Per row: `RowReader.Attributes` (the existing `Row` type: height, hidden, outline level,
    row style).
  - Per cell: `RowReader.HasCell(col)` and `RowReader.GetStyle(col)`, which resolves and caches
    the style.
  - `RowReader.GetEffectiveStyleIndex(col, layout)` applies Excel's order: the cell's own
    format, then the row style (customFormat), then the column style.
  - Model equivalent: `Sheet.GetEffectiveStyle(row, col)`, which does not create cells.
- **Page setup on write.** `PageSetup` is now read-write, and the same class is used on load
  and save.
  - Validated public setters cover paper, orientation, scale (10–400), `FitToPage`,
    `FitToWidth` and `FitToHeight` (0–32767), first page number, page order,
    black-and-white, draft, comments, errors, DPI and copies.
  - Also settable: `Margins.*` (plus `Margins.Set`), every part of `HeaderFooter` (odd, even
    and first page, with their flags), `PrintGridlines`, `PrintHeadings`,
    `CenterHorizontally` and `CenterVertically`.
  - New methods: `FitTo(wide, tall)`, `SetPrintArea(params ranges)`, `ClearPrintArea()`,
    `AddRowBreak`, `AddColumnBreak`, `RemoveRowBreak`, `RemoveColumnBreak`,
    `ClearRowBreaks()`, `ClearColumnBreaks()` and `CopyFrom(other)`. `PrintTitleRows` and
    `PrintTitleColumns` are now settable, and `PageSetup` has a public constructor.
  - Where it applies:
    - `SheetWriter.PageSetup` can be changed until save. `<sheetPr>` is inserted at save, so
      fit-to-page can be set after the rows.
    - `Sheet.PageSetup` is saved with the workbook.
    - `cfg.PageSetup(p => ...)` works on both export configurations.
  - Only values that are set are written.
  - Print area and titles are written as `_xlnm.Print_Area` / `_xlnm.Print_Titles` scoped
    with `localSheetId`. Sheet names are quoted when needed.
  - `SheetWriter.SetHeaderFooter`, `Sheet.SetHeaderFooter`, `Sheet.PageHeader` and
    `Sheet.PageFooter` are now shortcuts to the odd-page header/footer.
- **Defined names on write.**
  - Streaming: `XlsxWriter.AddDefinedName(name, formula, scopeSheetName, hidden, comment)`.
  - Model: new `DefinedName` type (Name, Formula, Scope, Hidden, Comment).
    `DefinedNameCollection` gains `Entries`, `Add(name, formula, scope, hidden, comment)`,
    `Find(name, scope)` and `Remove(name, scope)`. The existing members keep their
    workbook-scope meaning.
  - Adding `_xlnm.Print_Area` or `_xlnm.Print_Titles` by hand throws and points you to
    `PageSetup`. A sheet scope that does not exist at save time throws.
- **Defined names on read.**
  - `DefinedNameInfo` gains `Comment`.
  - `Workbook.Load` fills `Workbook.DefinedNames`, with the scope mapped to the sheet name.
  - Not filled: the print names, which go to `PageSetup`; names that refer to other workbooks
    or to tables; and names scoped to sheets the model does not load. These remain in
    `LoadedDefinedNames`.

### Fixes
- **Formula cells without a cached value were lost on load.** `Workbook.Load` skipped any
  formula cell that had no stored result, which is common in files from tools that do not
  calculate, so load → save deleted those formulas. They now load and save.
- **Worksheet element order.**
  - `<hyperlinks>` was written before `<conditionalFormatting>` and `<dataValidations>`.
  - `<tableParts>` was written before `<legacyDrawing>`.
  - Both broke the CT_Worksheet order whenever a sheet combined these features. The writer
    now follows ECMA-376 order, and a test checks every child element.

### Behaviour changes
- **Load → save keeps formulas.** Until now it wrote cached values only; now formulas and
  their cached results are saved. Two exceptions keep the saved values identical:
  - Formulas that refer to other workbooks (`[1]Sheet!A1`), to tables (`Table1[Col]`), or to
    a loaded defined name the model could not keep, are saved as their cached value, because
    those targets are not in the saved file.
  - Data-table (`TABLE()`) cells load and save as values.
- **Load → save keeps defined names and the full page setup.** Previously only the odd-page
  header/footer was kept.
- **Element order.** Sheets that combine hyperlinks with conditional formats or data
  validations, or tables with comments, write their elements in a different (now valid)
  order.
- **Cancellation during decryption.** The token is now checked while an encrypted file is
  read, per 512-byte sector. The in-memory decryption that follows (key derivation, AES,
  HMAC) still cannot be interrupted; it measured about 0.4 s for a 3 MB file, mostly key
  derivation. Interrupting it too needs a token in `shared/Chuvadi.Internal/Crypto`.

### Findings
- **A zip that lies about its sizes cannot inflate more than it declares.** .NET's zip
  reader stops at the declared uncompressed size, so the part arrives truncated and fails as
  malformed XML (`XmlException`). The declared-size checks and the inflate counters stay as
  defence in depth.

### Tests
- **New `formulaprint` group: 20 checks.** It covers:
  - reference shifting (14 cases);
  - Excel-shaped shared, array, data-table, string, error and bool formulas, read both
    streaming and through the model;
  - Value/Formula/CachedValue rules;
  - cached values by type, read back, and LibreOffice recalculating them to the same
    values;
  - auto-fit by cached value;
  - `ReadLayout` before rows, with row attributes and effective styles;
  - cancellation and read limits in `ReadLayout`;
  - every page-setup setting written and read back through both read paths, and
    `<sheetPr>` inserted together with auto-fit `<cols>`;
  - validation;
  - model round-trip with edits, and the export-config hook;
  - CT_Worksheet order;
  - defined names, both writer and model;
  - a lying-size zip;
  - cancellation while an encrypted file is read.
- **Cross-checks.**
  - The written page setup survives a LibreOffice re-save (paper, orientation, fit,
    print area, titles, header, margins).
  - Streaming read speed is unchanged (200,000 rows × 10 columns).

## 1.4.0 (not released separately; included in 1.7.0)

Read-side additions: display text, password on the streaming reader, hostile-input limits and
cancellation, macro detection, full page setup.
Additive and source-compatible; writer output is unchanged.

### Features
- **C1: display text.** These return a cell's value rendered with its number format,
  exactly as Excel shows it:
  - `Cell.DisplayText`, plus `Cell.GetDisplayText(options)`.
  - `RowReader.GetDisplayString(column)` and `RowReader.GetDisplayString(name)`.

  Details:
  - Rendering uses `NumberFormatter`, the culture in `XlsxReaderOptions.DisplayCulture` or
    `Workbook.DisplayCulture`, and the file's date system.
  - Formula cells show their cached result.
  - Locale-dependent built-ins (currency ids 5–8, accounting ids 41–44) render as Excel
    en-US does.
  - Unstyled DateTime and TimeSpan values in in-memory workbooks use the writer's default
    formats.
- **C3: password on the streaming reader.** `XlsxReader.Open(path, password, options)` and
  `XlsxReader.Open(stream, password, options)`.
  - Decryption happens in memory.
  - A missing or wrong password throws `XlsxPasswordRequiredException`; an unencrypted file
    ignores the password.
  - The old `Open` overloads now also throw `XlsxPasswordRequiredException` for an encrypted
    file, instead of failing with a zip error.
  - Also added: `Workbook.Load(stream, password, options)`, and password/options overloads
    of `ReadXlsx`, `ReadXlsxSheet` and `ReadXlsx<T>`.
- **C4: hostile-input limits.** New `XlsxReaderOptions` settings:
  - `MaxRowsPerSheet`, `MaxTotalUncompressedBytes`, `MaxCompressionRatio` and
    `MaxPackageEntries`.
  - A preset, `XlsxReaderOptions.ForUntrustedInput()`.

  How they are enforced:
  - The zip is checked before anything is parsed: entry count, declared sizes and ratios,
    plus the actual inflated size of the manifest parts.
  - Every part read is then counted as it inflates, because declared sizes can lie.
  - The new limits throw `XlsxLimitExceededException` (an `IOException`, carrying
    `LimitName`, `Limit` and `Actual`).
  - `MaxPartBytes` keeps throwing `InvalidDataException`, as before.
- **C4: cancellation.** `XlsxReaderOptions.CancellationToken` is checked:
  - while the package is opened and shared strings are read;
  - on every row while streaming;
  - on every row in `Workbook.Load`.

  Cancelling surfaces as `OperationCanceledException`, typically on the next row; the test
  measures under 1 s. Decrypting an encrypted file is one step that cannot be interrupted;
  bound it with `MaxTotalUncompressedBytes`.
- **C5: macros.** `XlsxReader.HasMacros` and `Workbook.HasMacros` detect a VBA project or
  Excel 4.0 macro sheets (.xlsm / .xltm / .xlam). Detection only: macros are never run, and
  load → save writes a macro-free .xlsx.
- **Page setup, for the Layout engine.** New `Sheet.PageSetup` (`PageSetup`) holds:
  - paper size code, with name and millimetre size (`PaperSizeInfo`, ECMA codes 1–68);
  - orientation, scale, and fit-to-page with width × height;
  - first page number, page order, black-and-white, draft, comments and errors printing,
    DPI and copies;
  - margins;
  - header/footer text for odd, even and first pages, kept verbatim with its codes, plus its
    flags;
  - print gridlines and headings, centring;
  - manual row and column page breaks;
  - print area(s) and print titles, from `_xlnm.Print_Area` / `_xlnm.Print_Titles` scoped to
    the sheet.
- **More sheet and workbook properties:**
  - `Sheet.Visibility` (`SheetVisibility`) and `SheetInfo.Visibility` / `WorkbookIndex`.
  - `Sheet.ShowGridLines`, `RightToLeft`, `ViewMode` and `ZoomScale`.
  - `SheetFormat.OutlineSummaryBelow` / `OutlineSummaryRight`.
  - `XlsxReader.DefinedNames`, and `Workbook.LoadedDefinedNames` (read-only, never written
    back).
  - Hidden rows and columns and outline levels were already readable (1.2.0).
- **Date system.** `XlsxReader.Date1904` and `Workbook.Date1904`.
- **Formatter types.** `NumberFormatter` now also accepts `DateOnly` and `TimeOnly`.

### Fixes
- **Formula cells lost their cached value on read.** Any formula written as
  `<f>…</f><v>…</v>` with no whitespace between them, which is how Excel and LibreOffice
  write it, loaded as null. `Workbook.Load` and `XlsxReader` now return the cached result.
- **1904 workbooks.** Dates were 1,462 days early; they are now converted in the file's date
  system.
- **1900 workbooks before 1-Mar-1900.** Serials 1–59 were a day early (DateTime.FromOADate);
  they are now exact. Serial 60, Excel's fictitious 29-Feb-1900, is returned as a number,
  while its display text shows 29-Feb-1900, as in Excel.
- **Caller-owned streams.** `XlsxReader.Open(stream)` and `Workbook.Load(stream)` no longer
  close the caller's stream, as their documentation always said.

### Behaviour changes
- **Header/footer round-trip.** On load, `Sheet.PageHeader` and `PageFooter` are filled from
  the file's odd-page header/footer, so load → save keeps them. Previously they were dropped.
- **Value changes from the fixes.** The date and formula fixes above change the values
  returned for affected files.

### Tests
- **New `readsafety` group: 20 checks.** It covers display text against Excel results and
  the en-IN culture; encrypted streaming with stream ownership; row caps; zip-bomb guards;
  non-seekable input; cancellation latency; macro detection; full page setup; 1904 and
  pre-1900-03-01 dates.
- **Cross-checks.** Page setup and formula cached values were also checked on
  LibreOffice-saved files.

## 1.3.0 (not released separately; included in 1.7.0)

Column auto-fit and a public number-format renderer. All additions are source- and
binary-compatible; output of code that does not use auto-fit is byte-identical to 1.2.0.

### Features
- **Column auto-fit** sizes columns to their content, as displayed. It works in all three
  ways of writing a workbook:
  - `Sheet.AutoFitColumns(options)` and `sheet.Columns[n].AutoFit()` on the Workbook model.
  - `SheetWriter.AutoFitColumns(options)` on the streaming writer. Call it before the first
    row.
  - `cfg.AutoFitColumns()` on the `.ToXlsx()` / `XlsxExport` configurations, for both
    `IEnumerable<T>` and `DataTable` sources.

  Each cell is rendered with its number format and measured with its font, size and
  boldness. The rules:
  - A width you set explicitly always wins (`Columns[n].Width`, `SetColumnWidth`,
    `Column(..., width)`, `[Column(Width = ...)]`).
  - Wrapped, merged, rotated and formula cells are not measured.
  - Header cells of an autofilter or table get room for the filter button.
  - Widths are clamped to `AutoFitOptions.MinWidth` (default 8.43, Excel's standard width)
    and `MaxWidth` (default 60).
  - Columns that have no measurable cell keep their default width.

  `AutoFitOptions` also controls which columns are fitted (`Columns`), extra width
  (`ExtraWidth`), the culture used for rendering (`Format`), and streaming sampling
  (`MaxRowsToMeasure`). When a loaded workbook is auto-fitted, its stored column widths are
  replaced only for fitted columns that have data. `Sheet.ClearAutoFit()` turns auto-fit
  off; `Column.IsAutoFit` reports it.
- **`NumberFormatter`** is new and public. It renders a value with an Excel format code to
  the text Excel displays: `Format(value, code, options)`, plus `FormatDetailed`, which also
  returns the colour, the fill character and whether the value rendered as a date.
  - Covered: General; the digit placeholders 0, # and ?; decimals; grouping and scaling
    commas; percent; scientific and engineering notation; fractions; up to four sections
    with conditions; colours; literals, escapes, `_x` and `*x`; currency tags; text
    sections.
  - Dates and times: elapsed time ([h] [mm] [ss]), AM/PM, fractional seconds, and the 1900
    system (including the fictitious 29-Feb-1900) or the 1904 system.
  - Culture-aware separators, group sizes (e.g. en-IN 1,00,000) and month/day names come
    from `NumberFormatOptions`.
  - `NumberFormatter.ToSerial(DateTime)` converts a date to an Excel serial.

### Implementation notes
- **Text widths.** Widths come from embedded advance-width tables generated from the
  metric-compatible fonts: Carlito (Calibri), Caladea (Cambria), and Liberation Sans, Serif
  and Mono (Arial, Times New Roman, Courier New).
  - Other common fonts map to the nearest table with a scale factor.
  - Against real rendering, Latin text measures within about 2%, erring wide.
  - Indic, Arabic, CJK and other scripts use per-script estimates.
  - Kerning and ligatures are ignored.
- **Streaming writes `<cols>` late.** The streaming writer leaves `<cols>` out of the temp
  file and records its byte offset. At save time the measured widths are inserted there, so
  the sheet data is not passed over a second time.
- **Number-format checks.** The renderer was diffed against LibreOffice over a 26 × 60
  value/format grid. The remaining differences are all places where LibreOffice itself
  departs from Excel: dates before 1-Mar-1900, negative dates, built-ins 14/22/47, General
  digit limits, the trailing point in `#.##`, rounding times to the second, and fraction
  padding.

### Tests
- **`numfmt` group: 109 checks.** Excel-known renderings for every feature above, plus all
  ECMA-376 built-in formats.
- **`autofit` group: 9 checks.** They cover the model, streaming (shared and inline strings,
  encryption, sampling) and export. Expected widths come from real font rendering, not from
  the library's own tables.

## 1.2.0 (2026-10-28)

Read-side style API ("option c": raw index, pre-resolved style, and the full style table),
closing Reader gaps SHEETS-01, SHEETS-02 and SHEETS-03. All additions are source- and
binary-compatible.

### Features
- **SHEETS-01: resolved cell styles.** `Workbook.Load` now populates `Cell.Style` with the
  effective style of each cell's format: font, fill, border, number format, alignment and
  protection looked up through their tables; theme, indexed and tinted colours turned into
  RGB hex; and the named-style parent applied. New `Cell.StyleIndex` is the raw s= index
  (-1 when absent or once `Style` is set in code). Cells on the workbook default format
  (no s= or s="0") keep `Style == null`; `CellStyleTable.DefaultCellStyle` describes them.
- **Full style table.** New `Workbook.StyleTable` and `XlsxReader.StyleTable`
  (`CellStyleTable`) expose every styles.xml list as stored: custom number formats, fonts,
  fills (pattern and gradient), borders, cellStyleXfs, cellXfs (with raw apply* flags),
  named cell styles, differential formats (dxfs), the indexed palette (custom or default)
  and recent colours. Also exposes the theme (`ThemeInfo`): the 12 scheme colours and the
  major/minor fonts, including per-script faces such as Tamil and Malayalam.
  Helpers: `ResolveCellFormat(index)`, `ResolveColor(ColorRef)`, `GetNumberFormatCode(id)`,
  `IsLocaleDependentNumberFormat(id)`, `BuiltInNumberFormats` (the ECMA-376 "All Languages"
  table), `DefaultIndexedColors`.
- **Extended `CellStyle`.** New init-only properties: `UnderlineKind`, `Strikethrough`,
  `FontVerticalPosition`, `FontFamily`, `FontCharset`, `FontScheme`, `FillPattern`,
  `FillForegroundColor`, `FillBackgroundColor`, `FillGradient`, `BorderDiagonal`,
  `DiagonalUp`, `DiagonalDown`, `Indent`, `TextRotation`, `ShrinkToFit`, `ReadingOrder`,
  `JustifyLastLine`, `Locked`, `FormulaHidden`, `QuotePrefix`, `NumberFormatId`,
  `StyleName`. They sit outside the positional constructor, so existing code is unaffected.
- **Vertical "top" alignment is now written.** New init-only `CellStyle.VerticalAlignment`
  (`VerticalAlign?`) records an explicit vertical alignment and is always written.
  `CellStyleBuilder.VAlign(...)` and loaded styles set it. Previously `VerticalAlign.Top`
  (the enum's default value) was indistinguishable from "not set" and was silently dropped,
  so Excel showed Bottom. Styles that never set vertical alignment, including positional
  `new CellStyle(..., VAlign: Top, ...)`, write exactly what they did before. Note: a
  builder style with `.VAlign(x)` now carries `VerticalAlignment = x`, so it no longer
  compares equal to the same positional `CellStyle` without it.
- **`BorderStyle` covers all 14 Excel styles.** Added `MediumDashed`, `DashDot`,
  `MediumDashDot`, `DashDotDot`, `MediumDashDotDot`, `SlantDashDot`. Existing values are
  unchanged, and the writer emits the new ones.
- **SHEETS-02: dimensions.** `Sheet.Format` (sheetFormatPr defaults), `Sheet.ColumnRanges`
  (<col> spans kept as stored, not expanded), richer `sheet.Columns[n]` (`Hidden`,
  `OutlineLevel`, `Collapsed`, `BestFit`, `CustomWidth`, `StyleIndex`, `Style`, `Range`),
  and new `sheet.Rows[n]` / `Sheet.DefinedRows` (`Height`, `CustomHeight`, `Hidden`,
  `OutlineLevel`, `Collapsed`, `StyleIndex`, `CustomFormat`, `Style`, ...).
- **SHEETS-03: merged ranges.** `Sheet.MergeRanges` is now public and populated on load.
- **Streaming reader.** `RowReader.GetStyleIndex(column)` returns each cell's s= index.
- **Options.** `XlsxReaderOptions.IncludeStyledEmptyCells` (default false) loads cells that
  carry a style but no value. New overloads `Workbook.Load(path, password, options)` and
  `Workbook.Load(stream, options)`.

### Behaviour notes
- **Single pass.** Each sheet part is still parsed once: layout metadata is collected
  during the existing row stream.
- **Spans on save.** Loaded column spans are written back as spans. A width set through
  `Columns[n].Width` splits the span around that column. Column widths are now emitted
  sorted.
- **apply* inheritance.** A cellXf component uses the parent named-style's value only when
  its apply* flag is explicitly "0". Excel writes expanded cellXfs, so Excel files resolve
  identically either way; LibreOffice-written files rely on the flags.
- **Tint.** Resolution uses the spec formula in continuous HLS. It can differ from Excel's
  own palette swatches by up to about 2 units per channel.
- **Locale-dependent formats.** Number format ids that ECMA-376 leaves to the UI language
  (e.g. 5-8 currency, 41-44 accounting) resolve to `NumberFormat == null` with
  `NumberFormatId` kept.

### Known limitations (write side)
- **Extended properties are read-only.** The extended `CellStyle` properties are not yet
  written. Load → save keeps fonts, colours, solid fills, all border styles, number formats
  with a code, horizontal and vertical alignment, and wrap. It drops underline kind (double becomes single),
  strikethrough, super/subscript, non-solid pattern and gradient fills, diagonals, indent,
  rotation, shrink, reading order, protection, quote prefix, and locale-dependent number
  formats.
- **Layout is read-only.** Row heights, visibility, grouping and row styles, and column
  visibility, grouping and styles, are not written.

### Fixes
- **cellXfs detection.** Replaced a heuristic that told cellXfs from cellStyleXfs by the
  presence of xfId. styles.xml is now parsed by section, so date detection uses the right
  list.
- **Vertical "top" alignment.** It was dropped by the writer; see Features.
- **Malformed s=.** A non-numeric cell s= attribute is treated as absent, not as xf 0.
- **Absolute relationship targets.** Workbook relationship targets starting with "/" now
  resolve correctly. Styles and theme are now located through the workbook relationships,
  with the previous filename search as fallback.

### Tests
- **New `StyleApiTest` group: 37 checks.** It runs against Excel-shaped fixtures assembled
  from raw parts. It is wired into the manual runner as `styleapi` and into xUnit as
  `StyleApi`.
- **Cross-checks against other tools.** Results were cross-checked against openpyxl-written
  and LibreOffice-written files.

## 1.1.2 (2026-06-26)

### Performance
- `SharedStringTable.GetOrAdd` uses `CollectionsMarshal.GetValueRefOrAddDefault` for a
  single dictionary probe per call instead of two. Hot path on every string-cell write;
  observable speedup at 100K+ row scale.
- `XlsxWriter` placeholder scanner unified between sync and async paths. The async path
  previously allocated two `byte[]` per buffer-fill via `Encoding.ASCII.GetBytes`; now
  uses static UTF-8 byte arrays, zero allocations per call.
- `XlsxReader` lazy-allocates its inline-string `StringBuilder` only when an `<is>`
  element is actually encountered. Most cells are not inline strings, so this removes one
  per-cell allocation in the common case.

### Engineering
- `SheetWriter`'s async XML methods (`EnsureWorksheetOpenAsync`, `BeginRowAsync`,
  `EndRowAsync`, `AppendCellAsync`) collapsed into thin sync-call wrappers. The previous
  explicit-async XmlWriter calls duplicated ~60 lines of sync logic without adding real
  async value (the underlying FileStream is already async-buffered).
- No public API changes. No output-format changes. No crypto changes. All 60 tests pass on
  both Linux and Windows.

## 1.1.1 (2026-06-11)

- Restructured into the `chuvadi` monorepo. Shared internals (OOXML packaging, MS-OFFCRYPTO
  crypto, hardening utilities) extracted to `shared/Chuvadi.Internal` and source-linked, so the
  shipped DLL remains a single zero-dependency assembly. No functional or public API changes.
- Repository URL now points to https://github.com/arunshivab/chuvadi.

## 1.1.0 — 2026-06-11

Implements the audit's outstanding recommendations.

### Features
- **Streaming encryption.** `XlsxWriterOptions.Encryption` lets the streaming
  `XlsxWriter` produce encrypted output: the package is assembled into a temp file and
  encrypted in 4096-byte segments with an incrementally computed HMAC, so the plaintext
  workbook is never fully resident in memory. `Workbook.SaveTo(path, encryption)` now
  spools through a temp file instead of buffering the plaintext package in memory.
- **Hostile-input caps.** `ZipExtractionLimits` (MaxEntries / MaxEntryBytes /
  MaxTotalBytes, counted on actual decompressed bytes — declared sizes are not trusted)
  for zip extraction, and `XlsxReaderOptions.MaxPartBytes` capping the decompressed size
  of any xlsx package part. Both opt-in; exceeding a cap throws with a clear message.

### Engineering
- **xUnit test project** (`tests/Chuvadi.Sheets.Tests`) drives every verification group
  as individual facts plus targeted unit tests (tamper rejection, stream/array
  encryption equivalence, header/footer XML).
- **CI** (`.github/workflows/ci.yml`): build with warnings-as-errors, xUnit, the full
  end-to-end suite, and packing, on Linux and Windows; enforces the pure-BCL rule for
  the shipped library.
- **Release pipeline** (`.github/workflows/release.yml`): tag-triggered build/test/pack
  with optional NuGet package signing and NuGet.org publication; procedure in
  RELEASING.md (signed tags).
- **SECURITY.md** added: private disclosure channel, response expectations, and the
  documented security model.

## 1.0.0 — 2026-06-11

Audit-driven hardening and feature completion.

### Security / correctness
- **Encrypted-file integrity is now enforced on read.** `AgileEncryption.Decrypt`
  verifies the [MS-OFFCRYPTO] §2.3.4.14 HMAC-SHA512 over the encrypted package
  (constant-time comparison) before returning plaintext. Tampered or corrupted files
  now throw a clear integrity error instead of decrypting to garbage.
- **Spin count honored end-to-end.** `EncryptionOptions.SpinCount` is now actually
  applied when encrypting (it was previously silently ignored), and files written by
  other producers with non-default spin counts now decrypt correctly (content-key
  derivation previously hard-coded 100,000 iterations).
- **CFB reader: DIFAT-extension support.** Large encrypted containers whose FAT
  exceeds the 109 header DIFAT slots are now readable.
- **CFB reader: hostile-input hardening.** Directory-entry name lengths are bounds-
  checked against the 64-byte field.
- Removed dead code (`hmacIv`) and the obsolete `[Serializable]` attribute on
  `XlsxPasswordRequiredException`.

### Features
- **Page headers/footers.** `SheetWriter.SetHeaderFooter`, `Sheet.SetHeaderFooter`
  (model API), and `PageHeaderFooter(...)` on both export configs emit the OOXML
  `<headerFooter>` element (Excel header/footer codes supported: `&L/&C/&R`, `&P`,
  `&N`, `&D`, `&T`, `&F`, `&A`).

### Documentation
- README rewritten around capabilities; build-sequence narrative retired to this file.
- Corrected the encryption summary (100,000-iteration default; "PBKDF2-style iterated
  SHA-512" wording), the CFB DIFAT capacity figure, the stale `Workbook` model
  comments, and the `Workbook.Load` docs (now accurately describe value-only
  round-trips). The `CellIs` conditional-format rendering limitation (no dxf records)
  is documented on the public API.
- Internal codename strings removed from doc examples and tests.

### Pre-1.0 history
The library was built in eight incremental steps: (1) OOXML packaging,
(2) shared strings + styles, (3) streaming writer, (4) tables/hyperlinks/comments/
freeze/merge, (5) ergonomic export + workbook model, (6) reader + round-trips,
(7) zip namespace, (8) protection + agile encryption.

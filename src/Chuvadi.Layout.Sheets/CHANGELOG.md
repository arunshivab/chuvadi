# Chuvadi.Layout.Sheets — Changelog

## 0.3.2 (2026-12-08)

D-428 release train (D-436; Audit B re-check D-408). Requires **Chuvadi.Sheets 2.3.0** (was 2.2.1) and Chuvadi.Layout
0.3.2.

- **NEW-A: a conditional format that joins long text no longer runs for minutes.** A 10 KB workbook whose rule joins a
  30,000-character cell to itself 2,000 times took 36 s and 1.3 GB in `SheetsLayout.Open` with Sheets 2.2.1, and could
  be scaled until it ran out of memory. Chuvadi.Sheets 2.3.0 caps a text value at 32,767 characters (Excel's limit;
  longer gives `#VALUE!`) and charges text length to the evaluation budget; this package requires it, so
  `SheetsLayout` and `AutoDetectLayout` are safe by default. No code change here for NEW-A.
- **NEW-B: a part over the size limit is reported as a limit, not as a damaged file.** A workbook part larger than
  `LayoutLimits.MaxSourceBytes` once decompressed (Chuvadi.Sheets' `MaxPartBytes`) now throws
  `LayoutLimitExceededException` ("MaxPartBytes", the limit, and "required at least" the limit plus one). Before, it
  was `LayoutFormatException` "The workbook could not be read: Decompressed size limit … exceeded", which read as a
  damaged file. A damaged zip is still `LayoutFormatException`. A large workbook you made yourself may need
  `LayoutLimits.ForTrustedInput()`.

## 0.3.1 (2026-11-26)

Security patch (D-406, D-413). Requires **Chuvadi.Sheets 2.2.1** (was 2.1.0) and Chuvadi.Layout 0.3.1.

- **SEC-08 and SEC-S1: no more stack overflows from a workbook.** Chuvadi.Sheets 2.2.1 limits formula nesting to 256
  and shape-group nesting to 256. A conditional format nested 10,000 deep (a 1.6 KB file that killed the process in
  0.3.0, also through `AutoDetectLayout`) now lays out with a `ConditionalFormatNotEvaluated` warning; 20,000 nested
  shape groups are a `LayoutFormatException`.
- **Conditional formats honour the cancellation token.** Layout passes its token to
  `ConditionalFormatOptions.CancellationToken`, so cancelling stops inside one rule's evaluation, not only between
  rows. Sheets' own evaluation budget (100,000,000 cell reads and steps per sheet) also applies.
- **Cells are counted while reading (D-413).** `LayoutLimits.MaxCellsPerSheet` is passed as Sheets'
  `XlsxReaderOptions.MaxCells`, which counts the whole workbook as it reads: 1,000,000 by default, 5,000,000 under
  `ForTrustedInput()`. That is stricter than Sheets' own 4,000,000 and stops a large workbook before its cells are in
  memory (a 2.7 MB workbook of 1,000,000 cells used 543 MB in 0.3.0). **Behaviour change:** a workbook of more than
  1,000,000 cells in all, even if no sheet has that many, now throws `LayoutLimitExceededException` ("MaxCells") by
  default; open it with `ForTrustedInput()` if you trust it. Styled empty cells count, as they are laid out.
- **Workbooks are read with Chuvadi.Sheets' safe defaults (S2c):** 20,000 entries, 1,048,576 rows, spin count
  500,000, and a 200:1 compression ratio as for .docx (0.3.0 used 1,000:1 and 50,000 entries), with Layout's limits on
  top. `ForTrustedInput()` keeps the 0.3.0 values. Measured on 0.3.0: a 10.6 MB workbook of 4,000,000 cells used
  1.6 GB with the defaults; now it is refused at once.

## 0.3.0 (2026-11-15)

Dependency update (D-383). **Requires Chuvadi.Sheets 2.1.0** (was 2.0.5) and Chuvadi.Layout 0.3.0. No code change.

- **What changes on the page:** Sheets 2.1.0 shows date and time formats on serials 0 to 1 as Excel does instead of
  `########` (00/01/1900, 0-Jan-00, 00:00:00, 09:00:00). In the corpus that is one page, `x01-number-formats.xlsx`
  page 1; every other workbook page is byte-identical. Built-in formats 14 and 22 follow the culture's short date.

## 0.2.0 (2026-11-12)

- An encrypted workbook opened without a password, or with a wrong one, is `LayoutPasswordRequiredException` (a
  `LayoutFormatException`; D-253), with `PasswordGiven` false or true. Messages: "The workbook is encrypted: set
  LayoutOptions.Password. …" and "The password for this workbook is wrong: …", each followed by the Chuvadi.Sheets
  message. Before, a plain `LayoutFormatException` ending "Set LayoutOptions.Password.". A damaged encrypted workbook
  read with a password is still "The workbook could not be read: …" (D-167). A legacy .xls (or any OLE file without
  the encryption streams) is never this exception: with the shared decryptor of D-293 it is "The workbook could not
  be read: …", naming the old format, with or without a password.
- README: large workbooks open at the cost of their page bands; `MaxPages` applies to pages built or exported; the
  printed range follows Excel (D-291, engine change in Chuvadi.Layout). Tests: 25 Excel-measured sheets
  (Fixtures/measured), the A1 + XFD1048576 workbook, and every corpus page against recorded hashes.

## 0.1.0 (2026-11-09)

- Trim- and NativeAOT-compatible: `IsTrimmable` and `IsAotCompatible` are set, so the analyzers check every build (D-217,
  D-254).
- On Chuvadi.Sheets 2.0.2 (B12, B13): a damaged workbook with a missing workbook or worksheet part (G2), or with a
  shared-string reference that does not exist (F3), now raises `LayoutFormatException` ("The workbook could not be read:
  …", `XlsxFormatException` inside). Before, it opened with blank cells or the index shown as text. No code change in
  Layout.Sheets; the README says so.
- First release as its own package (D-115): the xlsx importer of Chuvadi.Layout 0.1.0, on Chuvadi.Sheets 2.0.0.
  Names (D-121): `SheetsLayout.Open` (was `DocumentLayout.OpenXlsx` and
  `DocumentLayout.Open(Chuvadi.Sheets.Excel.Workbook, …)`), `SheetsImporter` (was `XlsxImporter`),
  `SheetsImportOptions` (was `XlsxImportOptions`), namespace `Chuvadi.Layout.Sheets` (was `Chuvadi.Layout.Import`).
  New: `SheetsLayout.Open(byte[], …)`. `SheetsLayout.Open(Chuvadi.Sheets.Model.Workbook, …)` takes the Sheets 2.0 model
  type (namespace `Chuvadi.Sheets.Model`, was `Chuvadi.Sheets.Excel`).
- Errors on Chuvadi.Sheets 2.0 (D-150, D-167). Layout is otherwise unchanged in behaviour; every case is still a
  `LayoutFormatException` or a `LayoutLimitExceededException`:
  - A damaged encrypted workbook read with a password reports "The workbook could not be read: …" (was "The workbook
    is encrypted: … Set LayoutOptions.Password."). Without a password, and with a wrong password, it is still the
    password message.
  - A malformed workbook: `LayoutFormatException` with Chuvadi.Sheets' `XlsxFormatException` inside (was the
    `InvalidDataException` or `XmlException` itself); the original error is that exception's `InnerException`. The
    message now has Sheets' "The file is not a valid xlsx workbook: " before the original message.
  - A damaged relationship entry (for example an empty `Id`) is now a `LayoutFormatException` (Chuvadi.Sheets 1.x
    threw an `ArgumentException`, which Layout did not map).
  - A part larger than `LayoutLimits.MaxSourceBytes` once decompressed (Chuvadi.Sheets' `MaxPartBytes`) is still a
    `LayoutFormatException` with the `InvalidDataException` inside, as before.
  - `Chuvadi.Sheets.Zip` is no longer named (obsolete in Chuvadi.Sheets 2.0).

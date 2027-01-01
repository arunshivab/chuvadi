# Chuvadi.Sheets 2.0 — The Guide

**சுவடி** · *Chuvadi* — palm-leaf manuscript, the original document format of South India.

A pure-BCL spreadsheet library for .NET 10: write, read, style, validate, protect and encrypt
Excel workbooks with no NuGet dependencies. Since 2.3.0 it also reads and writes CSV and TSV, and reads OpenDocument
spreadsheets (.ods).

| Item | Value |
|---|---|
| Library version | Chuvadi.Sheets 2.3.0 (release date set at merge) |
| Namespace | `Chuvadi.Sheets.Model` |
| Target | .NET 10 |
| Author | Dr. Arun Shiva B |
| Source | github.com/arunshivab/chuvadi |
| Licence | Proprietary. Library and documentation Copyright (c) 2026 Sthraas Intelligence Pvt Ltd. All rights reserved. |

This guide is written in Markdown (`docs/Chuvadi.Sheets/GUIDE.md` in the repository) and rendered to PDF with
Chuvadi's own tools: Chuvadi.Layout.Markup lays it out, Chuvadi.Layout.Pdf writes the PDF, and every font in it is
an SIL Open Font License font that ships with Chuvadi.Layout.Fonts or Chuvadi.Fonts. Every C# example in it is compiled and run against the
library before the PDF is published (see the last chapter).

# Contents

| Part | Chapters |
|---|---|
| Part I · Getting started | 1 Introduction · 2 Installation · 3 First steps · 4 Upgrading from 1.x |
| Part II · Writing workbooks | 5 Choosing a write API · 6 The Workbook model · 7 The streaming writer · 8 Values and types · 9 Cell styles · 10 Formulas and defined names · 11 One-line exports · 12 Sheet features · 13 Page setup and printing · 14 Data validation · 15 Conditional formatting |
| Part III · Reading workbooks | 16 The streaming reader · 17 Loading a workbook · 18 Typed and table reads · 19 Display text and number formats · 20 Styles on read · 21 Layout for renderers · 22 Rich text, hyperlinks and comments · 23 Drawings, charts and header pictures |
| Part IV · Security | 24 Sheet and workbook protection · 25 Encryption · 26 Untrusted input · 27 Errors |
| Part V · Operations and reference | 28 Performance · 29 Threads and platforms · 30 The zip API (obsolete) · 31 Options reference · 32 Public API map · 33 Troubleshooting |
| Part VI · Other formats | 34 CSV and TSV · 35 OpenDocument spreadsheets (.ods) · 36 Excel 97-2003 workbooks (.xls) · 37 About this guide |

# 1 Introduction

## 1.1 What Chuvadi.Sheets is

Chuvadi.Sheets reads and writes Office Open XML spreadsheets (`.xlsx`) from .NET 10. It is one assembly,
`Chuvadi.Sheets.dll`, built only on the .NET base class library: the package declares no dependencies, and
continuous integration fails the build if a package reference ever appears in the library's project.

It offers three ways to write, chosen by how much data you have and how much control you need, and two ways to
read:

| Task | API | When |
|---|---|---|
| Write, cell by cell, in any order | `Workbook` | Reports and forms of ordinary size; load, edit and save |
| Write, row by row, in bounded memory | `XlsxWriter` | Exports of any size, 100,000 rows and far beyond |
| Write a list or table in one line | `.ToXlsx()`, `XlsxExport` | Lists of objects and `DataTable`s |
| Read, row by row, in bounded memory | `XlsxReader` | Imports, validation, large files |
| Read into a model | `Workbook.Load` | Inspect or edit a whole workbook, styles included |
| Read into objects or tables | `.ReadXlsx<T>()`, `.ReadXlsxSheet()` | Typed imports |

Around these sit the features real workbooks need: cell styles and number formats, formulas with cached results,
defined names, tables, merges, freeze panes, autofilters, hyperlinks, comments, rich text, data validation,
conditional formatting, page setup with headers and footers, column auto-fit, sheet and workbook protection, and
workbook encryption that Excel opens with a password.

On the read side it goes further than values. It resolves every cell's style, renders a value as Excel displays
it, evaluates conditional formats per cell, and reports drawings, charts, comments and print settings. That makes
it a sound base for viewers and converters (Chuvadi.Layout.Sheets lays out and renders sheets on top of it).

## 1.2 Design principles

- **Pure BCL.** No NuGet packages, no native binaries. Nothing to vet or upgrade separately.
- **Streaming first.** The streaming writer and reader use bounded memory whatever the row count.
- **Excel as ground truth.** Files must open in Excel without repair prompts; encrypted files open in Excel with
  their password; display text matches what Excel shows.
- **Never alter data.** Values are read and written exactly as given. What the model cannot keep is reported
  (`Workbook.LoadWarnings`), never silently changed.
- **Untrusted input is a first-class case.** Read limits, cancellation and a single exception type for malformed
  files make it safe to open uploads.

## 1.3 What it does not do

- It does not calculate formulas. It writes them, with a cached result if you give one, and reads them with the
  result the file stores.
- It reads drawings, pictures, charts, chart sheets and header/footer pictures, but does not write them.
- No pivot tables, no custom table styles, no macros (macro-enabled files are detected, never run, and saved
  without macros), no zip encryption.
- Not every style property it reads is written back on load and save. Chapter 20 lists what round-trips.

# 2 Installation

## 2.1 Requirements

- .NET 10 SDK to build; .NET 10 runtime to run.
- Any operating system .NET 10 supports. The library has no platform-specific code; continuous integration runs on
  Linux and Windows.

## 2.2 Getting the package

Chuvadi.Sheets is published as a NuGet package attached to its GitHub release, not on nuget.org. Download
`Chuvadi.Sheets.2.1.0.nupkg` from the release page (tag `sheets-v2.1.0`), put it in a folder, and use that folder
as a package source.

```powershell
New-Item -ItemType Directory -Force -Path C:\local-nuget | Out-Null
Copy-Item .\Chuvadi.Sheets.2.1.0.nupkg C:\local-nuget\
Get-FileHash C:\local-nuget\Chuvadi.Sheets.2.1.0.nupkg -Algorithm SHA256
```

The release page shows the package's SHA-256 digest; the hash printed here should be the same.

Add a `nuget.config` next to your solution so the folder is a source:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="local" value="C:\local-nuget" />
  </packageSources>
</configuration>
```

Then reference the package:

```powershell
dotnet add package Chuvadi.Sheets --version 2.1.0
```

## 2.3 Building from source

```powershell
git clone https://github.com/arunshivab/chuvadi
Set-Location chuvadi
dotnet build src\Chuvadi.Sheets -c Release
dotnet test tests\Chuvadi.Sheets.Tests -c Release
```

The verification suite writes inspectable files you can open in Excel:

```powershell
dotnet run -c Release --project samples\Chuvadi.Sheets.ManualTests
```

## 2.4 Namespaces

| Namespace | Contents |
|---|---|
| `Chuvadi.Sheets.Model` | Everything for xlsx: writers, readers, the model, styles, options, exceptions; since 2.3.0 also `Workbook.LoadOds` and `Workbook.LoadCsv` |
| `Chuvadi.Sheets.Csv` | Since 2.3.0: the CSV and TSV reader and writer, their options and the `ToCsv` one-liners (chapter 34) |
| `Chuvadi.Sheets.Zip` | The old zip API: obsolete since 2.0.0, removed in the next major version (chapter 30) |

`using Chuvadi.Sheets.Model;` is all the examples in this guide need, plus `using Chuvadi.Sheets.Csv;` for chapter 34.

# 3 First steps

## 3.1 Write a workbook

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("Patients");

var header = new CellStyleBuilder().Bold().Background("DDEBF7").Build();
sheet.Cell("A1").Value = "Name";        sheet.Cell("A1").Style = header;
sheet.Cell("B1").Value = "Admitted";    sheet.Cell("B1").Style = header;
sheet.Cell("C1").Value = "Bill";        sheet.Cell("C1").Style = header;
sheet.Cell("D1").Value = "With tax";    sheet.Cell("D1").Style = header;

sheet.Cell("A2").Value = "Asha Rao";
sheet.Cell("B2").Value = new DateTime(2026, 3, 14);              // shown as 2026-03-14
sheet.Cell("C2").Value = 1234.5;
sheet.Cell("C2").Style = CellStyle.Default with { NumberFormat = "#,##0.00" };

sheet.Cell("D2").Formula = "C2*1.18";
sheet.Cell("D2").CachedValue = 1456.71;    // shown by readers that do not calculate
sheet.Cell("D2").Style = CellStyle.Default with { NumberFormat = "#,##0.00" };

sheet.FreezeRows(1);
sheet.AutoFitColumns();
wb.SaveTo("first.xlsx");
```

The model keeps cells in a sparse dictionary, so you may set them in any order. Dates are stored as Excel date
serials and get a date format automatically when you give no style.

## 3.2 Read it back

```csharp
using var reader = XlsxReader.Open("first.xlsx");
foreach (var row in reader.Sheet("Patients").Rows)
{
    string name = row.GetString("Name");
    DateTime admitted = row.GetDateTime("Admitted");
    string bill = row.GetDisplayString("Bill");                  // "1,234.50", as Excel shows it
    string? formula = row.GetFormula("With tax");               // "C2*1.18"
    Console.WriteLine($"{name}: {admitted:yyyy-MM-dd}, {bill}, {formula} = {row["With tax"]}");
}
```

By default the first row is the header row: it is not returned as data, and its text names the columns for
`GetString("Name")` and friends. Set `TreatFirstRowAsHeaders = false` in `XlsxReaderOptions` to read every row and
address columns by 0-based index.

Note the two kinds of value a reader returns. `row["Bill"]` is the raw value, a `double` 1234.5;
`row.GetDisplayString("Bill")` is that value rendered with the cell's number format, the text a person sees.

## 3.3 Stream a large export

```csharp
using (var writer = XlsxWriter.Create("large.xlsx"))
{
    using var sheet = writer.AddSheet("Data");
    sheet.WriteHeader("Id", "Name", "Amount");
    for (int i = 1; i <= 100_000; i++)
        sheet.WriteRow(i, "Customer " + i, i * 1.5);
    writer.Save();
}
```

Rows go to a temporary file as they are written, so memory stays flat however many rows there are; `Save`
assembles the package. Calling `Save` is required: disposing the writer alone produces no file, and leaves an
existing file of that name as it was.

## 3.4 Export a list in one line

```csharp
var visits = new List<Visit>
{
    new() { Id = 1, Patient = "Asha Rao",  Date = new DateTime(2026, 3, 14), Fee = 500m },
    new() { Id = 2, Patient = "Ravi Iyer", Date = new DateTime(2026, 3, 15), Fee = 750m },
};
visits.ToXlsx("visits.xlsx", cfg => cfg
    .SheetName("Visits")
    .AsTable("VisitsTable")
    .FreezeHeaderRow()
    .AutoFitColumns());

List<Visit> back = XlsxReadExtensions.ReadXlsx<Visit>("visits.xlsx");
Console.WriteLine($"{back.Count} visits read back");
```

```csharp
public sealed class Visit
{
    public int Id { get; set; }
    public string Patient { get; set; } = "";
    [Column("Visit date", Format = "dd-mmm-yyyy")]
    public DateTime Date { get; set; }
    [Column(Format = "#,##0.00")]
    public decimal Fee { get; set; }
}
```

The column headers come from the property names, or from `[Column]`; `ReadXlsx<T>` maps them back by the same
header text.

# 4 Upgrading from 1.x

Chuvadi.Sheets 2.0.0 is a major version with three breaking changes; 2.0.1 to 2.0.5 are bug-fix releases on
top of it (sections 4.5 to 4.9), and 2.1.0 adds to it without breaking anything (section 4.10); 2.2.0 changes only the display text of a few
built-in dates for a given culture (section 4.11). Values, styles, display text and saved
output are the same as in 1.8.0; the public API is the same apart from the namespace and the obsolete zip types.

## 4.1 The namespace is now `Chuvadi.Sheets.Model`

`Chuvadi.Sheets.Excel` was renamed to `Chuvadi.Sheets.Model`, matching `Chuvadi.Docs.Model`. Every type keeps its
name and members.

- Replace `using Chuvadi.Sheets.Excel;` with `using Chuvadi.Sheets.Model;`, and any fully qualified
  `Chuvadi.Sheets.Excel.` name the same way.
- Recompile. Code built against 1.x does not run against 2.0, because the type names changed.

## 4.2 One exception for malformed files

Every error caused by a malformed file is now `XlsxFormatException`, with the original exception as
`InnerException`:

| The file has | 1.x threw | 2.0 throws |
|---|---|---|
| No zip, a damaged or truncated zip, a missing part | `InvalidDataException` | `XlsxFormatException` (`InvalidDataException` inside) |
| Malformed XML in a part (including with `StrictXml`) | `XmlException` | `XlsxFormatException` (`XmlException` inside) |
| A damaged relationship entry, such as an empty `Id` | `ArgumentException` | `XlsxFormatException` (`ArgumentException` inside) |
| A failed integrity check of an encrypted file | `InvalidDataException` | `XlsxFormatException` (`InvalidDataException` inside) |
| A damaged encrypted container, with a password given (bug fix) | `XlsxPasswordRequiredException` | `XlsxFormatException` |

Unchanged: a missing or wrong password is `XlsxPasswordRequiredException`; read limits are
`XlsxLimitExceededException`, except `MaxPartBytes`, which stayed `InvalidDataException` until 2.2.1 (since 2.3.0
it is `XlsxLimitExceededException` too, 26.2); cancellation is `OperationCanceledException`.

To migrate, replace `catch (XmlException)` and `catch (InvalidDataException)` around reads with
`catch (XlsxFormatException)` (and, before 2.3.0, keep `catch (InvalidDataException)` only for `MaxPartBytes`). Chapter 27 has the
full list.

## 4.3 `Chuvadi.Sheets.Zip` is obsolete

The zip API (`ZipWriter`, `ZipReader`, `ZipFormatException`, the zip extension methods) produces warning CS0618 and
will be removed in the next major version. Use the Chuvadi.Zip package instead. `ZipFormatException` was marked in
2.0.1; in 2.0.0 it was left unmarked because Chuvadi.Layout.Sheets still named it.

## 4.4 Also new in 2.0.0

- Saving many relationships (hyperlinks, pictures) is linear: 50,000 hyperlinks save in about 0.4 s instead of 6.8 s.
- The `InvalidDataException` thrown for `MaxPartBytes` carries `Data["Chuvadi.Sheets.ReadLimit"] = true`, so a size
  limit can be told apart from a damaged zip (chapter 26). (Since 2.3.0 that limit is `XlsxLimitExceededException`
  and the marker is gone.)

## 4.5 Changes in 2.0.1

2.0.1 fixes bugs that 2.0.0 and every 1.x release share. The public API is the same; only these behaviours
change.

| What | 2.0.0 | 2.0.1 |
|---|---|---|
| Encrypted files larger than about 7 MB | Saved without error, but no reader could open them (bug fix) | Written correctly; checked with this library, msoffcrypto-tool and LibreOffice (chapter 25) |
| Saving to a stream | Closed the stream, although documented as left open (bug fix) | Left open, after the written bytes (section 6.4) |
| An encrypted save to a stream that already holds bytes | Overwrote them from the start (bug fix) | Written from the stream's position, after them |
| An encrypted save to a non-seekable stream | `NotSupportedException` (bug fix) | Works, like an unencrypted save |
| Saving to a path that exists | The file was emptied first, so a failed save destroyed it (bug fix) | Written beside it and replaced only when the save succeeds (section 7.6) |
| Temporary files of an encrypted save | The package and sheet data in plaintext (bug fix) | Encrypted with a key held only in memory (section 7.6) |
| Temporary files on Linux and macOS | Readable by other users with the usual umask (bug fix) | Readable by the current user only |
| `ZipFormatException` | Not marked obsolete | Obsolete, warning CS0618 (section 4.3) |

With the safe replace, a path save creates or replaces the file only at `Save`: until then the output goes to
`.<name>.<8 hex digits>.tmp` in the same folder. Everything else is as before: a missing folder, a read-only or
locked file, or a folder of that name fails at `XlsxWriter.Create` (or `SaveTo`) with the same exception; a
replaced file keeps its permissions (and on Windows its attributes and security settings); and a symbolic link is
kept, with the file it points to replaced.

## 4.6 Changes in 2.0.2

2.0.2 fixes how the readers follow references inside the package. The public API is the same, and every well-formed
file reads exactly as in 2.0.1.

| What | 2.0.1 | 2.0.2 |
|---|---|---|
| A relationship target with `./` or `..` segments, such as `./worksheets/sheet1.xml` or `/xl/../xl/workbook.xml` (Excel opens these) | Not found: the file did not open | Resolved as the standard says (RFC 3986 dot segments), so the file opens (bug fix) |
| The workbook part or a worksheet part is missing from the package and not declared | A bare `FileNotFoundException`, as if the file itself were missing | `XlsxFormatException` with the `FileNotFoundException` inside, like every other damaged file (bug fix) |
| A text cell refers to a shared string that does not exist (index past the end, negative, not a number, or no shared-string table) | The index itself was shown as the cell's text, for example "99" | `XlsxFormatException` naming the cell and sheet: the file is damaged, as Excel also reports (bug fix) |

A text cell with no value, or an empty value, still reads as an empty cell. Opening a path that does not exist is
still `FileNotFoundException`.

## 4.7 Changes in 2.0.3

2.0.3 fixes the one-line DataSet and DataTable readers (section 18.2). The public API is the same.

| What | 2.0.2 | 2.0.3 |
|---|---|---|
| A header row with a repeated name, an empty header cell, or a number, date or boolean as a header | `IndexOutOfRangeException`: nothing was read | One column per header cell, named by the rule in section 18.2 (bug fix) |
| A repeated name only in the last column, such as `Name, Town, Town` | Columns `Name, Town, Column3` | Columns `Name, Town, Town2` (changed output) |
| A sheet with a header row and no data rows | A table with no columns | The header row's columns, and no rows (bug fix) |

Tables whose header names are unique text are unchanged, and so are `RowReader` access by header name and
`ReadXlsx<T>`.

## 4.8 Changes in 2.0.4

2.0.4 makes the DataSet and DataTable column names match Excel's table names exactly (section 18.2). The public API
is the same.

| Header row | 2.0.3 | 2.0.4 (as Excel) |
|---|---|---|
| `Name, (empty), Town` | `Name, Column2, Town` | `Name, Column1, Town` |
| `Name, (empty), (empty)` | `Name, Column2, Column3` | `Name, Column1, Column2` |
| `Column3, Name, (empty)` | `Column3, Name, Column32` | `Column3, Name, Column1` |
| `Qty, Qty, Qty2` | `Qty, Qty2, Qty22` | `Qty, Qty3, Qty2` |
| `Qty, Qty, Town, Town` | `Qty, Qty2, Town, Town2` | `Qty, Qty2, Town, Town3` |
| `Qty, Qty, (empty), Qty` | `Qty, Qty2, Column3, Qty3` | `Qty, Qty2, Column3, Qty4` |

Repeats of one name (`Qty, Qty2, Qty3`), number headers, header-only sheets and unique headers are unchanged.

## 4.9 Changes in 2.0.5

2.0.5 fixes how dates before 1 March 1900 are written (section 8.1). The public API is the same.

| Value written | 2.0.4 stored | 2.0.5 stores (as Excel) |
|---|---|---|
| 1900-01-01 | 2 (Excel shows 2-Jan-1900) | 1 |
| 1900-02-28 | 60 (Excel shows 29-Feb-1900) | 59 |
| 1899-12-31 | 1 | 0 (Excel's "0-Jan-1900") |
| Load → save of a 36:30:00 duration | 60:30:00 | 36:30:00 |

This applies to every write path: cells, `Workbook.SaveTo`, `ToXlsx`, `DataValidation.Date` and conditional-format
evaluation. Load → save no longer moves those dates, nor durations from 24 hours up to 59 days, which the reader
returns as dates in that range. Later dates and time-only values are unchanged.

## 4.10 Changes in 2.1.0

2.1.0 is a minor release: everything it adds is new API, and existing calls compile and behave as before, apart from
the two Display text rows.

| Area | What is new | Section |
|---|---|---|
| Saves | `Workbook.SaveTo(Stream, EncryptionOptions)`; `XlsxWriterOptions` on every save: `Workbook.SaveTo`, `ToXlsx` for lists and DataTables, `new XlsxExport(path or stream, options)`; `ToXlsx(DataTable, Stream)` | 6.4, 11 |
| Temporary files | `XlsxWriterOptions.TempStorage = TempStorage.Memory`: no file in the temp folder | 7.6 |
| Streaming reader | `RowReader.HasColumn`, `RowReader.HeaderNames`, `SheetReader.HeaderNames`; a cancellation example | 16.1, 16.3 |
| Typed and table reads | `ReadXlsx`, `ReadXlsxSheet` and `ReadXlsx<T>` on a `Stream` | 18 |
| Sizes | `WidthInPixels` and `WidthInPoints` on `Column`, `ColumnRange` and `SheetFormat`; the `CellReference` helper | 6.2 |
| Trimming and AOT | the typed exports and reads are annotated; the package is marked trimmable and AOT-compatible | 29.2 |
| Errors | `XlsxLimitExceededException` gains a constructor with an inner exception; an old binary .xls is a format error, not a password prompt (in the package since 2.0.5) | 27.1 |
| Display text | serials from 0 to 1 under a date or time format show as Excel shows them (`09:00:00`), not `########` | 19.2 |
| Display text | built-in formats 14 and 22 show the culture's short date, as Excel does in each region | 19.2 |
| Package | the description and tags no longer say "zip" | 2.2 |

A literal `null` in an existing call, such as `wb.SaveTo(path, null)` or `list.ToXlsx(path, null)`, binds to the
same overload as before: the older overloads take priority over the new options overloads.

## 4.11 Changes in 2.2.0

2.2.0 has no API change. It changes display text only, and only when you pass a culture (`DisplayCulture` or
`NumberFormatOptions.Culture`): the invariant default and en-US show exactly what they showed in 2.1.0.

| Area | What changes | Section |
|---|---|---|
| Display text | built-in 15 and 16 (`d-mmm-yy`, `d-mmm`) take a two-digit day when the culture's short date has one; built-in 22 takes a two-digit hour when its short time has one; German (de-DE) uses Excel's own forms for 15 to 17 | 19.2 |
| Display text | `mmm` shows Excel's month abbreviations for en-IN and en-GB (`Sep`, not `Sept`), de-DE (`Mrz`, not `Mär`) and ta-IN (the full names) | 19.2 |
| Platforms | the 2.1.0 package was run on an Android phone | 29.2 |

All of it was measured in Excel with Windows set to each region, on 16 November 2026. Saved files, stored values and
`Style.NumberFormat` are unchanged.

## 4.12 Changes in 2.2.1

2.2.1 is a security patch. Reading a hostile file could kill the process, hang it or use gigabytes of memory; it now
gets a clean exception or a "not evaluated" rule. Existing calls compile, but some defaults change: read this table
before upgrading.

| Area | What changes | Section |
|---|---|---|
| Read limits | on by default: `new XlsxReaderOptions()` and every one-line reader have the limits `ForUntrustedInput()` had; new `ForTrustedInput()` turns them all off | 26.1 |
| Loaded workbooks | new `MaxCells`: `Workbook.Load` keeps at most 4,000,000 cells by default; the streaming reader is not limited | 17, 26.1 |
| Formulas and drawings | nesting beyond 256 levels is "not evaluated" (formulas) or `XlsxFormatException` (shape groups), never a stack overflow | 26.4 |
| Wildcards | SEARCH and the COUNTIF/SUMIF/AVERAGEIF criteria no longer use a regex, and no pattern can hang | 26.4 |
| Conditional formats | new `ConditionalFormatOptions.MaxCellsVisited` (default 100 million) and `CancellationToken` | 21.2 |
| Text | control characters save as Excel writes them (`_x000B_`) and read back unchanged, instead of failing the save | 8.1 |
| Encryption | an empty password throws before anything is written | 25.1 |
| Errors | a Word or PowerPoint file, duplicate sheet names and a damaged encryption header are `XlsxFormatException` | 27.1 |
| Streaming writer | new `XlsxWriter.IsSaved`; a writer disposed without `Save` writes nothing, by design | 7.1 |

## 4.13 Changes in 2.3.0

2.3.0 adds two formats, closes two gaps in what a save keeps, and closes the items of Audit B's re-check and Arun's
Excel check. Existing calls compile; the rows marked "behaviour change" behave differently.

| Area | What changes | Section |
|---|---|---|
| Line breaks (behaviour change) | a carriage return (`\r`) in any text now round-trips (it was read back as `\n`), and the files are the same on every OS: a line feed is written as `\n`, not as `\r\n` on Windows | 8.1 |
| Styles (behaviour change) | load → save keeps every style property the reader reads: underline kinds, strikethrough, super/subscript, pattern and gradient fills, diagonal borders, indent, rotation, shrink-to-fit, reading order, protection, quote prefix and locale built-in formats. Styles that use only the 2.2.1 properties write the same bytes as before | 9.2, 20.2 |
| CSV and TSV | new reader and writer (`Chuvadi.Sheets.Csv`), `Workbook.LoadCsv`; values only, data never changed | 34 |
| .ods | new `Workbook.LoadOds`: values only (never formulas), the shown text, merges, widths and heights | 35 |
| .xls | the new opt-in package Chuvadi.Sheets.Legacy 0.1.0 reads Excel 97-2003 workbooks into the same model | 36 |
| Dates | new `NumberFormatter.FromSerial` turns an Excel date serial into a `DateTime`, the reverse of `ToSerial` | 32 |
| Exceptions | new bases `SpreadsheetFormatException` and `SpreadsheetLimitExceededException` for every format; the xlsx types derive from them, so existing `catch` blocks work unchanged | 27.1 |
| Limits (behaviour change) | `MaxPartBytes` is `XlsxLimitExceededException` (was `InvalidDataException`); every limit message names the option, the values and how to raise it; `MaxCells` is counted before cells are kept; new `MaxElements` and `MaxAttributes` bound the XML loaded as trees, and `MaxAttributesPerElement` one start tag | 26.1, 26.2, 26.2a |
| Encrypted xlsx (behaviour change) | AES-128/192/256 with SHA-1 to SHA-512 open; an encryption Chuvadi doesn't read is a clear `XlsxFormatException`, not a wrong password; a hostile encrypted container is refused at once | 25 |
| Conditional formats (behaviour change) | text built by `&` is capped at Excel's 32,767 characters (`#VALUE!` beyond, as in Excel) | 26.4 |
| Sheet names (behaviour change) | a name a worksheet can't have (`: \ / ? * [ ]`, over 31 characters, a leading or trailing `'`) is refused at load, so a loaded workbook always saves | 27.1 |
| Times (behaviour change) | an unstyled `TimeOnly`, or a date on 30 Dec 1899, is written with the new `DefaultTimeFormat` (`hh:mm:ss`), so Excel shows just the time | 8.1, 31.2 |
| Display text (behaviour change) | en-GB shows `Sep` for September, as Excel does | 19.2 |

# 5 Choosing a write API

All three write APIs produce the same kind of file and share the same styles, formats and sheet features. They
differ in how you hand over the data.

| | `Workbook` | `XlsxWriter` | `.ToXlsx()` / `XlsxExport` |
|---|---|---|---|
| Order of writing | Any cell, any order | Row by row, top to bottom | A whole list or table at once |
| Memory | Proportional to populated cells | Flat (rows spool to a temp file) | Flat (built on `XlsxWriter`) |
| Reads existing files | Yes: `Workbook.Load`, edit, save | No | No |
| Encryption | `SaveTo(path, EncryptionOptions)` | `XlsxWriterOptions.Encryption` | Through `XlsxWriter` |
| Best for | Forms, summaries, templates, load-edit-save | Exports of any size | Quick exports of objects and `DataTable`s |

A rule of thumb: use `XlsxWriter` when the row count is large or unknown, `Workbook` when you need to place cells
freely or edit a file, and the one-liners when the data already is a list.

The model fills row gaps with empty row elements when it saves: a sheet with cells only in A1 and A100000 still
writes 100,000 rows. It is meant for ordinary, dense sheets; for very large or very sparse data use the streaming
writer.

# 6 The Workbook model

## 6.1 Sheets and cells

```csharp
var wb = new Workbook();
var summary = wb.AddSheet("Summary");
var data = wb.AddSheet("Data");

data.Cell("A1").Value = "Region";                // by address
data.Cell(1, 2).Value = "Sales";                 // by row and column, both 1-based
data.Cell(2, 1).Value = "North";
data.Cell(2, 2).Value = 125000;

Console.WriteLine(data.Cell(1, 2).Address);      // "B1"
Console.WriteLine(wb["data"].Name);              // case-insensitive lookup: "Data"

wb.ActiveSheet = data;                           // the tab Excel opens on
wb.SaveTo("model.xlsx");
```

`Sheet.Cell(...)` creates the cell if it does not exist yet. To look a cell up without creating it, use
`FindCell(row, column)` or `FindCell("B2")`, which return `null` for an untouched cell. `PopulatedCells` lists the
cells that hold something.

A `Cell` carries:

| Property | Meaning |
|---|---|
| `Value` | The value: `string`, a number, `bool`, `DateTime`, `TimeSpan`, ... (chapter 8), or `null` |
| `Formula`, `CachedValue` | A formula without the leading `=`, and its last result for readers that do not calculate |
| `ArrayFormulaRange` | For an array formula, the range it fills |
| `RichText` | A string made of runs with their own fonts (chapter 22) |
| `Style` | The cell's `CellStyle`, or `null` for the default |
| `DisplayText` | The value as Excel shows it with the cell's number format |
| `Row`, `Column`, `Address` | Where it is |

## 6.2 Ranges, merges and sizes

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("Report");

sheet.Cell("A1").Value = "Quarterly report";
sheet.Range("A1:D1").Merge();                    // or sheet.MergeCells("A1:D1")

sheet.Columns[1].Width = 28;                     // characters of the default font
sheet.Columns[4].Hidden = true;
sheet.Rows[1].Height = 30;                       // points

sheet.FreezeRows(1);
sheet.FreezeColumns(1);
sheet.AutoFilter("A2:D50");
sheet.TabColor = "1F4E79";
wb.SaveTo("ranges.xlsx");
```

`sheet.Columns[n]` and `sheet.Rows[n]` are 1-based and settable: width, hidden, outline level, collapsed and a
style for the whole column or row. Chapter 12 covers views, outlines and visibility in full.

A column width is in Excel's character units, as the file stores it. Since 2.1.0 `WidthInPixels` and
`WidthInPoints` give it in screen units, for a renderer or a viewer, and `CellReference` converts A1 references:

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("Sizes");
sheet.Columns[1].Width = 13.7109375;

Console.WriteLine(sheet.Columns[1].WidthInPixels());          // 96
Console.WriteLine(sheet.Columns[1].WidthInPoints());          // 72
Console.WriteLine(sheet.Columns[2].WidthInPixels());          // 64: no width, the sheet default
Console.WriteLine(sheet.Format.DefaultWidthInPixels());       // 64

Console.WriteLine(CellReference.ColumnLetters(28));           // AB
Console.WriteLine(CellReference.ColumnIndex("XFD"));          // 16384
Console.WriteLine(CellReference.ToA1(10, 28));                // AB10
var (row, column) = CellReference.ParseA1("B3");
Console.WriteLine($"{row}, {column}");                         // 3, 2
```

- The pixels follow ECMA-376 §18.3.1.13, the formula Chuvadi.Layout uses:
  Truncate(((256 × width + Truncate(128 / MDW)) / 256) × MDW). MDW, the optional argument, is the widest digit of
  the workbook's default font in pixels: 7 for Calibri 11, Excel's default. Points are pixels × 72 / 96.
- These are screen units at 96 dpi, not printed width: Excel prints a character slightly wider than it draws it.
- `Column` uses its own width or the sheet default. A loaded span (`ColumnRange`) knows only its stored width, so it
  gives 0 when the file stores none. Hidden columns report their width too.
- `CellReference` takes upper-case references as files store them. `ParseA1` rejects `$`, lower case and ranges,
  and checks the shape, not the range: `XFE1` comes back as column 16,385, so compare with the limits (16,384
  columns, 1,048,576 rows) where it matters. `ColumnLetters`, `ColumnIndex` and `ToA1` check the range.

## 6.3 Load, edit, save

```csharp
var wb = Workbook.Load("model.xlsx");
var data = wb["Data"];
data.Cell(3, 1).Value = "South";
data.Cell(3, 2).Value = 98000;
wb.SaveTo("model-edited.xlsx");
```

A load-edit-save keeps values, formulas with their cached results, defined names, page setup, merges, row and
column settings, the sheet view, tab colour, visibility, the active sheet, conditional formats, data validation,
rich text, hyperlinks and comments, plus the style properties the writer supports. It does not keep tables, charts,
pivots, drawings or the style properties chapter 20 lists. Formulas that refer to other workbooks, to tables or to
names the model could not keep are saved as their cached values.

## 6.4 Saving to a stream

```csharp
var wb = new Workbook();
wb.AddSheet("Data").Cell("A1").Value = "Hello";

var ms = new MemoryStream();
wb.SaveTo(ms);                                   // the stream stays open, positioned after the file
Console.WriteLine($"{ms.Length:N0} bytes, position {ms.Position:N0}");

ms.Position = 0;                                 // read it back from the same stream
Console.WriteLine(Workbook.Load(ms)["Data"].Cell("A1").Value);
```

The stream is flushed and left open: the save writes from the stream's current position, leaves the position after
the last byte written, and never closes it, so you can keep using it or hand it on, as with an HTTP response body.
The stream need not be seekable. The same holds for `XlsxWriter.Create(stream)`, `ToXlsx(stream)` and
`new XlsxExport(stream)`, encrypted or not. (2.0.0 and earlier closed the stream after an unencrypted save, although
the documentation said it did not.)

Since 2.1.0 the model saves take every writer option, to a path or a stream, and an encrypted save can go to a
stream directly:

```csharp
var wb = new Workbook();
wb.AddSheet("Data").Cell("A1").Value = "Confidential";

var encrypted = new MemoryStream();
wb.SaveTo(encrypted, new EncryptionOptions { Password = "s3cret" });

var options = new XlsxWriterOptions
{
    Encryption = new EncryptionOptions { Password = "s3cret" },
    TempStorage = TempStorage.Memory,                // no file in the temp folder (section 7.6)
};
wb.SaveTo("confidential.xlsx", options);
Console.WriteLine($"{encrypted.Length:N0} bytes; file {new FileInfo("confidential.xlsx").Length:N0} bytes");
```

`SaveTo(path or stream, XlsxWriterOptions)` applies every writer option: `Encryption`, `TempDirectory`,
`TempStorage`, `UseInlineStrings`, `FullCalculationOnLoad`, and the `Default…Format` options, which format a cell
holding a date, time or `TimeSpan` that has no style. Null options are the defaults. (`cell.DisplayText` before a
save shows such a cell with the default formats, whatever options the save will use.)

# 7 The streaming writer

## 7.1 The shape of a streamed export

```csharp
using (var writer = XlsxWriter.Create("export.xlsx"))
{
    using (var sheet = writer.AddSheet("Orders"))
    {
        sheet.SetColumnWidth(1, 10);
        sheet.SetColumnWidth(2, 3, 18);          // columns 2 to 3
        sheet.FreezeRows(1);
        sheet.WriteHeader("Order", "Customer", "Placed", "Total");
        sheet.WriteRow(1001, "Asha Rao", new DateTime(2026, 4, 1), 2500.0);
        sheet.WriteRow(1002, "Ravi Iyer", new DateTime(2026, 4, 2), 1250.5);
        sheet.AutoFilter("A1:D3");
    }
    using (var notes = writer.AddSheet("Notes"))
        notes.WriteRow("Generated by the nightly job");
    writer.Save();
}
```

- `XlsxWriter.Create` takes a path (created or overwritten) or a stream (left open), and optional
  `XlsxWriterOptions`.
- `AddSheet` returns a `SheetWriter`. Fill sheets one after another and dispose each one (a `using` block);
  `Save` finalizes any sheet that is still open.
- Rows are written top to bottom. Sheet settings (widths, freeze panes, filters, merges, page setup, protection,
  validation, conditional formats, tables) may be set at any time before `Save`.
- `Save` assembles the package and writes it to the output. After `Save` the writer accepts no more changes.
- **Without `Save` nothing is written.** A writer disposed without it leaves a path target untouched and writes no
  bytes at all to a stream. This is deliberate: if an exception stops the export half-way, you never get a file that
  looks complete but is not. `writer.IsSaved` (since 2.2.1) is true once `Save` or `SaveAsync` has completed.

## 7.2 Per-cell control with `RowBuilder`

`WriteRow(params object[])` types each value at run time. For styles, formulas, links and comments per cell, build
the row:

```csharp
var money = CellStyle.Default with { NumberFormat = "#,##0.00" };
var bold = new CellStyleBuilder().Bold().Build();

using var writer = XlsxWriter.Create("builder.xlsx");
using var sheet = writer.AddSheet("Invoice");
sheet.WriteHeader("Item", "Qty", "Price", "Amount", "Link", "Note");
sheet.WriteRow(r => r
    .Cell("Consultation")
    .Cell(2)
    .Cell(500.0, money)
    .Formula("B2*C2", 1000.0, money)             // formula plus its cached result
    .Hyperlink("https://example.com/item/1", "details")
    .Comment("see note", "Asha", "Discount approved"));
sheet.WriteRow(r => r
    .Cell("Total", bold)
    .Empty()                                     // skip a column
    .Empty()
    .Formula("SUM(D2:D2)", 1000.0, money));
writer.Save();
```

| `RowBuilder` method | Writes |
|---|---|
| `Cell(value)`, `Cell(value, style)` | A value, typed at run time (chapter 8) |
| `Formula(f)`, `Formula(f, cached)`, `Formula(f, cached, style)` | A formula without the `=`; the cached result is optional |
| `ArrayFormula(range, f, cached)` | The top-left cell of an array formula filling `range` |
| `Hyperlink(url, display, tooltip)` | A linked cell in the default hyperlink style (blue, underlined) |
| `Comment(value, author, text)` | A value with a note attached |
| `Empty()` | Nothing; moves to the next column |

## 7.3 Row and column settings

```csharp
using var writer = XlsxWriter.Create("formats.xlsx");
using var sheet = writer.AddSheet("Grouped");

sheet.SetColumns(1, 1, new ColumnFormat { Width = 30 });
sheet.SetColumns(3, 4, new ColumnFormat { Width = 12, OutlineLevel = 1, Hidden = true });

sheet.WriteHeader("Department", "Total", "Q1", "Q2");
sheet.WriteRow(new RowFormat { Height = 24, Style = new CellStyleBuilder().Bold().Build() },
               "Radiology", 1500, 700, 800);
sheet.WriteRow(new RowFormat { OutlineLevel = 1 }, "  Imaging", 900, 400, 500);
sheet.WriteRow(new RowFormat { Hidden = true });  // an empty row that carries only its settings
writer.Save();
```

Spans set with `SetColumns` and `SetColumnWidth` are written exactly as given, in the order of the calls; overlapping
spans are neither merged nor rejected. Applications differ on the columns two spans share. After
`SetColumnWidth(1, 3, 5)` and then `SetColumnWidth(2, 4, 30)`, Excel and `Workbook.Load` apply the later span
(widths 5, 30, 30, 30; Excel's column-width box shows them as 4.29, 29.29, 29.29, 29.29, because it leaves out the
cell padding) and LibreOffice 24.2 the earlier one (5, 5, 5, 30). For one width per column everywhere, do not
overlap spans. A span with a width wins over auto-fit for its columns.

## 7.4 Auto-fit

```csharp
using var writer = XlsxWriter.Create("autofit.xlsx");
using var sheet = writer.AddSheet("Fit");
sheet.AutoFitColumns(new AutoFitOptions { MaxWidth = 50 });   // before the first row
sheet.WriteHeader("Code", "Description");
sheet.WriteRow("A-1", "A short line");
sheet.WriteRow("B-22", "A much longer description that sets the column width");
writer.Save();
```

The writer measures every cell as displayed (number format, font, size, bold) and writes the widths at save time.
Call `AutoFitColumns` before writing rows, so every row is measured. Wrapped, merged and rotated cells are not
measured; formula cells are measured by their cached result. Widths set with `SetColumnWidth` or `SetColumns` win.
Measurement uses built-in width tables for Calibri, Cambria, Arial, Times New Roman and Courier New and their
metric-compatible equivalents, so it needs no fonts installed.

`AutoFitOptions`: `MinWidth`, `MaxWidth`, `MaxRowsToMeasure`, `ExtraWidth` (padding), `AllowForFilterButton`,
`Columns` (only these, 1-based) and `Format` (culture and date system for the displayed text).

## 7.5 Asynchronous writing

```csharp
await using (var writer = XlsxWriter.Create("async.xlsx"))
{
    await using (var sheet = writer.AddSheet("Data"))
    {
        await sheet.WriteHeaderAsync("Id", "Value");
        for (int i = 1; i <= 1000; i++)
            await sheet.WriteRowAsync(i, i * i);
    }
    await writer.SaveAsync();
}
```

The asynchronous methods write the same XML with non-blocking I/O. They do not add concurrency: do not run two
calls against the same writer at the same time.

## 7.6 Temporary files and inline strings

- Each sheet spools to a temporary file named `chuvadi_sheets_*.tmp` in `Path.GetTempPath()` or in
  `XlsxWriterOptions.TempDirectory`. Each one is opened exclusively, readable by the current user only on Linux
  and macOS, and deleted when it is copied into the package, when the writer is disposed, or by the operating
  system if the process ends.
- Strings go through a shared strings table by default, which keeps files small when strings repeat. At save time
  the sheet files are streamed into the package in one pass, with each string's placeholder replaced by its final
  index.
- `UseInlineStrings = true` writes each string in its cell instead: no shared strings table and no
  post-processing pass, at the cost of larger files when strings repeat.
- An encrypted save (chapter 25) also spools the package before encrypting it. For an encrypted save every
  temporary file, the sheet spools included, is itself encrypted (AES-256-CTR) with a one-time key held only in
  memory, so neither the package nor the data reaches the disk in plaintext, even if the process crashes.
- A save to a path writes `.<name>.<8 hex digits>.tmp` beside the target and replaces the target only when the
  save succeeds: a failed or cancelled save, or a writer disposed without `Save`, leaves an existing file as it was
  and removes the temporary file. A replaced file keeps its permissions (on Windows also its attributes and
  security settings), and a symbolic link stays a link.

Since 2.1.0, `XlsxWriterOptions.TempStorage` chooses where the working copies go. `TempStorage.File`, the default, is
everything above. `TempStorage.Memory` keeps the sheet spools and the package of an encrypted save in process
memory instead, for a read-only file system, a sandboxed app or a container without a writable temp folder:

```csharp
var options = new XlsxWriterOptions { TempStorage = TempStorage.Memory };
using (var writer = XlsxWriter.Create("in-memory.xlsx", options))
{
    using (var sheet = writer.AddSheet("Data"))
        for (int i = 1; i <= 1000; i++) sheet.WriteRow(i, "row " + i);
    writer.Save();
}
Console.WriteLine(new FileInfo("in-memory.xlsx").Length > 0);
```

- No file is created in the temp folder, and `TempDirectory` is ignored (not checked).
- The in-memory copies are not encrypted: they hold the same data the program already holds, and they are gone
  when the save returns. With `File`, an encrypted save's temporary files are encrypted because a file can outlive
  the process.
- Memory grows by about two and a half times the package size at the peak. A sheet, or an encrypted package, over
  about 2 GB fails with the system's `IOException`.
- A save to a path still writes its output beside the target and replaces the target only on success, so there is
  no temporary file outside the target folder. A save to a stream creates no file at all.
- The saved file is the same either way. Chuvadi.Docs has the same setting, with the same values and meaning, on its
  `EncryptionOptions`.

# 8 Values and types

## 8.1 Writing

Both writers type a value by its .NET type:

| .NET type | Stored as | Default number format when no style is given |
|---|---|---|
| `string` | Shared string (or inline string) | General |
| `bool` | Boolean cell | General |
| `int`, `long`, `short`, `byte`, `uint`, `ulong`, `sbyte`, `ushort` | Number | General |
| `double`, `float`, `decimal` | Number (`decimal` and `float` converted to `double`) | General |
| `DateTime` without a time of day, `DateOnly` | Date serial | `DefaultDateFormat`, `yyyy-mm-dd` |
| `DateTime` with a time of day | Date serial with fraction | `DefaultDateTimeFormat`, `yyyy-mm-dd hh:mm:ss` |
| `TimeOnly`, and a `DateTime` on 30 December 1899 (a time with no date, as Excel and the .ods reader hold it) | Fraction of a day (serial 0 to 1) | `DefaultTimeFormat`, `hh:mm:ss` (2.3.0) |
| `DateTimeOffset` | Date serial of its clock time (the offset is not stored) | As `DateTime` |
| `TimeSpan` | Fraction of days | `DefaultTimeSpanFormat`, `[h]:mm:ss` |
| `RichText` | Rich string with runs | General |
| `null` | Empty cell (a style still applies) | — |
| Anything else | String, from `ToString()` | General |

The default formats are set in `XlsxWriterOptions`, so a date never shows as a bare serial number:

```csharp
var options = new XlsxWriterOptions
{
    DefaultDateFormat = "dd/mm/yyyy",
    DefaultDateTimeFormat = "dd/mm/yyyy hh:mm",
    DefaultTimeSpanFormat = "[h]:mm",
};
using var writer = XlsxWriter.Create("dates.xlsx", options);
using var sheet = writer.AddSheet("Dates");
sheet.WriteRow(new DateTime(2026, 5, 1),
               new DateTime(2026, 5, 1, 9, 30, 0),
               TimeSpan.FromHours(30));
writer.Save();
```

Excel stores dates as serial numbers in the 1900 date system; the writer always saves in that system. That system
counts a fictitious 29 February 1900, so 1 January 1900 is serial 1 and 1 March 1900 is serial 61; the writer and the
readers use the same rule (since 2.0.5), so a date before 1 March 1900 round-trips unchanged. .NET's
`DateTime.ToOADate` is one day ahead for those dates; don't use it to compare with stored serials.

Some characters cannot appear in XML at all: the control characters other than tab, line feed and carriage return
(U+000B, a line break pasted from Word, is the usual one), a lone surrogate, U+FFFE and U+FFFF. Since 2.2.1 the
writers store them as Excel does, `_x000B_`, and the readers turn them back, so the value round-trips unchanged
(before, the save threw `ArgumentException` at the end). A literal `_x0041_` in your text is stored as
`_x005F_x0041_` for the same reason. This applies to cell text, rich-text runs, cached formula text, comments,
headers and footers, data-validation messages, hyperlink tooltips and display text, and table column names; any
other text is written byte for byte as before.

Line breaks: since 2.3.0 a carriage return (`\r`) anywhere in text, formula text included, is written as `&#xD;`, so
`"a\rb"` and `"a\r\nb"` read back unchanged (2.2.1 and earlier read them back as `"a\nb"`, because XML turns a
written carriage return into a line feed). A line feed is written as `\n` on every OS, so a file saved on Windows has
the same bytes as one saved on Linux (before, Windows wrote `\r\n`). Excel reads both.

```csharp
var wb = new Workbook();
wb.AddSheet("Notes").Cell("A1").Value = "line one\r\nline two";
wb.SaveTo("notes.xlsx");
var back = Workbook.Load("notes.xlsx").Sheets[0].Cell("A1").Value as string;
Console.WriteLine(back == "line one\r\nline two");   // True since 2.3.0
```

## 8.2 Reading

| Stored | Returned by the readers |
|---|---|
| String (shared, inline or formula string) | `string` |
| Number | `double` |
| Number with a date or time format | `DateTime` (with `AutoDetectDates`, the default); otherwise `double` |
| Boolean | `bool` |
| Error (`#N/A`, `#DIV/0!`, ...) | `string`, the error text |
| Empty or missing | `null` |

Files in the 1904 date system are converted on read (`Workbook.Date1904` and `XlsxReader.Date1904` say which).
The typed getters convert for you: `GetInt32`, `GetInt64`, `GetDecimal`, `GetDouble`, `GetBool`, `GetDateTime`,
`GetString` and `Get<T>`; `TryGet<T>` returns `false` instead of throwing (chapter 16).

# 9 Cell styles

## 9.1 `CellStyle` and the builder

`CellStyle` is an immutable value: equal styles are interchangeable and may be used as dictionary keys. Build one
with `CellStyleBuilder`, or start from `CellStyle.Default` with a `with` expression.

```csharp
var header = new CellStyleBuilder()
    .Font("Calibri", 12)
    .Bold()
    .Foreground("FFFFFF")                        // font colour, "RRGGBB"
    .Background("1F4E79")                        // solid fill
    .BorderAll(BorderStyle.Thin, "BFBFBF")
    .HAlign(HorizontalAlign.Center)
    .VAlign(VerticalAlign.Center)
    .WrapText()
    .Build();

var money = CellStyle.Default with { NumberFormat = "#,##0.00", HAlign = HorizontalAlign.Right };
var warning = money with { FontColor = "C00000", Bold = true };

var wb = new Workbook();
var sheet = wb.AddSheet("Styles");
sheet.Cell("A1").Value = "Amount";  sheet.Cell("A1").Style = header;
sheet.Cell("A2").Value = 1234.5;    sheet.Cell("A2").Style = money;
sheet.Cell("A3").Value = -50.0;     sheet.Cell("A3").Style = warning;
wb.SaveTo("styles.xlsx");
```

## 9.2 What the writer writes

The writer writes these properties:

| Group | Properties |
|---|---|
| Font | `FontName`, `FontSize`, `Bold`, `Italic`, `Underline`, `FontColor` |
| Fill | `FillColor` (a solid fill) |
| Borders | `BorderTop`, `BorderBottom`, `BorderLeft`, `BorderRight`: each a `Border(style, colour)` with any of the 14 `BorderStyle`s |
| Number format | `NumberFormat`, any Excel format code |
| Alignment | `HAlign`, `VAlign`, `WrapText` |

Since 2.3.0 the writer also writes the properties added in 1.2.0, so a style read from a file saves as it was read:

| Group | Properties (init-only, set with `with { ... }`) |
|---|---|
| Font | `UnderlineKind` (single, double, single and double accounting), `Strikethrough`, `FontVerticalPosition` (superscript, subscript), `FontFamily`, `FontCharset`, `FontScheme` |
| Fill | `FillPattern` with `FillForegroundColor` over `FillBackgroundColor`; `FillGradient` (read from a file) |
| Borders | `BorderDiagonal` with `DiagonalUp` and/or `DiagonalDown` |
| Alignment | `Indent`, `TextRotation` (0 to 180, 255 = stacked), `ShrinkToFit`, `ReadingOrder`, `JustifyLastLine` |
| Protection | `Locked` (false = unlocked), `FormulaHidden`: they take effect when the sheet is protected |
| Other | `QuotePrefix`; `NumberFormatId` for a built-in format with no code (the ones Excel shows per language, for example 44) |

Only named cell styles (`StyleName`) are not written: every cell refers to "Normal". Before 2.3.0 these properties were
read but not written.

```csharp
var plain = new CellStyleBuilder().Build();
var wb = new Workbook();
var s = wb.AddSheet("Styles");
s.Cell("A1").Value = "Struck through, double underline";
s.Cell("A1").Style = plain with { Strikethrough = true, Underline = true, UnderlineKind = UnderlineStyle.Double };
s.Cell("A2").Value = "Editable on a protected sheet";
s.Cell("A2").Style = plain with { Locked = false };
s.Cell("A3").Value = "Turned 45°";
s.Cell("A3").Style = plain with { TextRotation = 45 };
wb.SaveTo("styles-2.3.0.xlsx");
Console.WriteLine(Workbook.Load("styles-2.3.0.xlsx").Sheets[0].Cell("A2").Style!.Value.Locked);   // False
```

Colours are six hex digits, `RRGGBB`; a leading `#` is accepted.

## 9.3 Number formats

Any Excel format code works: `0.00`, `#,##0`, `0%`, `0.00E+00`, `dd-mmm-yyyy`, `hh:mm`, `[h]:mm:ss`,
`"Rs." #,##0.00`, `#,##0;[Red]-#,##0`, `@` (text). A value keeps its type; the format only changes how it shows.
`NumberFormatter.Format(value, code)` renders a value with a code exactly as Excel would, without writing a file
(chapter 19).

## 9.4 Column styles from attributes

For one-line exports, a style can be declared on the property (chapter 11):

```csharp
public sealed class WorkItem
{
    public string Title { get; set; } = "";
    [ColumnStyle(Bold = true, Background = "FFEB3B")]
    public string Status { get; set; } = "";
}
```

# 10 Formulas and defined names

## 10.1 Formulas

Formulas are written without the leading `=`. The library does not calculate them: Excel does when the file is
opened. If you know the result, store it as the cached value, so that viewers, converters and this library's
readers can show it.

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("Calc");
sheet.Cell("A1").Value = 120;
sheet.Cell("B1").Value = 18;
sheet.Cell("C1").Formula = "A1*B1/100";
sheet.Cell("C1").CachedValue = 21.6;
wb.SaveTo("calc.xlsx");

var back = Workbook.Load("calc.xlsx")["Calc"].Cell("C1");
Console.WriteLine($"{back.Formula} = {back.CachedValue}");   // "A1*B1/100 = 21.6"
```

On the streaming writer use `RowBuilder.Formula(f, cachedValue)` and `ArrayFormula(range, f, cachedValue)`. A cached
value may be a number, string, `bool`, date, `TimeSpan`, or a string equal to an Excel error such as `#N/A`, which
is stored as that error.

When cached values may be approximate, set `XlsxWriterOptions.FullCalculationOnLoad = true`: the workbook then
tells Excel to recalculate every formula on open instead of trusting stored results.

On read, `row.GetFormula(col)` and `cell.Formula` give the formula text; shared formulas are expanded to each
cell's own formula. `row[col]` and `cell.CachedValue` give the stored result.

## 10.2 Defined names

```csharp
var wb = new Workbook();
var rates = wb.AddSheet("Rates");
rates.Cell("B2").Value = 0.18;
wb.DefinedNames.Add("TaxRate", "Rates!$B$2");                             // workbook scope
wb.DefinedNames.Add("Local", "Rates!$B$2*2", "Rates", hidden: false, comment: "sheet-scoped");
wb.SaveTo("names.xlsx");

using var writer = XlsxWriter.Create("names-stream.xlsx");
using (var sheet = writer.AddSheet("Data")) sheet.WriteRow(1, 2, 3);
writer.AddDefinedName("DataRow", "Data!$A$1:$C$1");
writer.Save();
```

The formula or reference is given without `=`. A name added twice with the same scope replaces the first. Print
areas and print titles are not added as names: set them on the sheet's `PageSetup` (chapter 13). On read,
`XlsxReader.DefinedNames` and `Workbook.LoadedDefinedNames` list every name exactly as stored, including
`_xlnm.Print_Area` and `_xlnm.Print_Titles`.

# 11 One-line exports

## 11.1 Lists of objects

`ToXlsx` writes one sheet from any `IEnumerable<T>`, one column per public property. Configure it with attributes,
with the lambda, or both; the lambda wins.

```csharp
public sealed class Patient
{
    [Column("Patient ID", Order = 1, Width = 14)]
    public string Id { get; set; } = "";

    [Column("Name", Order = 2)]
    public string Name { get; set; } = "";

    [Column("Date of birth", Order = 3, Format = "dd-mmm-yyyy")]
    public DateTime DateOfBirth { get; set; }

    [ColumnStyle(Bold = true)]
    public string Ward { get; set; } = "";

    [ColumnIgnore]
    public string InternalNotes { get; set; } = "";
}
```

```csharp
var patients = new[]
{
    new Patient { Id = "P-001", Name = "Asha Rao",
                  DateOfBirth = new DateTime(1980, 1, 5), Ward = "A" },
    new Patient { Id = "P-002", Name = "Ravi Iyer",
                  DateOfBirth = new DateTime(1975, 7, 9), Ward = "B" },
};

patients.ToXlsx("patients.xlsx", cfg => cfg
    .SheetName("Patients")
    .HeaderStyle(new CellStyleBuilder().Bold().Background("DDEBF7").Build())
    .AsTable("PatientsTbl", TableStyle.Medium2)
    .FreezeHeaderRow()
    .AutoFitColumns()
    .Column(p => p.Name, header: "Full name")
    .PageHeaderFooter("&CPatient list", "&LConfidential&RPage &P of &N")
    .PageSetup(p => { p.Orientation = PageOrientation.Landscape; p.FitTo(1, 0); }));
```

| Configuration | Effect |
|---|---|
| `SheetName(name)` | Sheet name (default `Sheet1`) |
| `HeaderStyle(style)` | Style of the header row |
| `AutoFilter()`, `FreezeHeaderRow()` | Filter buttons on the header; header stays visible |
| `AsTable(name, style)` | Wraps the data in an Excel table |
| `AutoFitColumns(options)` | Sizes columns to their content; explicit widths win |
| `Column(selector, header, width, format, style)` | Overrides one column |
| `Ignore(selector)`, `ColumnStyle(selector, style)` | Leaves a column out; styles a column's data cells |
| `PageHeaderFooter(header, footer)`, `PageSetup(p => ...)` | Printing (chapter 13) |

`[Column]` sets the header, order, width and format; `[ColumnStyle]` sets bold, italic, underline, font colour
(`Foreground`), fill (`Background`) and format; `[ColumnIgnore]` leaves a property out.

## 11.2 DataTables

```csharp
var table = new DataTable("Visits");
table.Columns.Add("Id", typeof(int));
table.Columns.Add("Patient", typeof(string));
table.Columns.Add("Fee", typeof(decimal));
table.Rows.Add(1, "Asha Rao", 500m);
table.Rows.Add(2, "Ravi Iyer", 750m);

table.ToXlsx("table.xlsx", cfg => cfg
    .ColumnFormat("Fee", "#,##0.00")
    .AutoFilter()
    .AutoFitColumns());
```

The `DataTable` configuration has the same settings, addressed by column name (`Column`, `Ignore`,
`ColumnStyle`, `ColumnFormat`). The sheet name defaults to the table's name.

## 11.3 Several sheets

```csharp
var visits = new DataTable("Visits");
visits.Columns.Add("Id", typeof(int));
visits.Rows.Add(1);

var patients = new[] { new Patient { Id = "P-001", Name = "Asha Rao", Ward = "A" } };

new XlsxExport("multi.xlsx")
    .AddSheet("Patients", patients, cfg => cfg.AutoFilter().FreezeHeaderRow())
    .AddSheet("Visits", visits)
    .Save();
```

`XlsxExport` also takes a stream. The one-liners are built on the streaming writer, so memory stays flat for large
lists.

Since 2.1.0 every one-liner also takes `XlsxWriterOptions`, for encryption, the temporary files and inline strings,
and a DataTable can go to a stream:

```csharp
var options = new XlsxWriterOptions
{
    Encryption = new EncryptionOptions { Password = "s3cret" },
    TempStorage = TempStorage.Memory,
};
var people = new[] { new Patient { Id = "P-002", Name = "Ravi Iyer", Ward = "B" } };
people.ToXlsx("people-locked.xlsx", options, cfg => cfg.AutoFilter());

var table = new DataTable("Visits");
table.Columns.Add("Id", typeof(int));
table.Rows.Add(2);
var ms = new MemoryStream();
table.ToXlsx(ms);                                             // new in 2.1.0: a DataTable to a stream

new XlsxExport("multi-locked.xlsx", options)
    .AddSheet("Patients", people)
    .AddSheet("Visits", table)
    .Save();
Console.WriteLine($"{ms.Length:N0} bytes");
```

| Export | Overloads with `XlsxWriterOptions` (2.1.0) |
|---|---|
| A list | `ToXlsx(path, options, configure)`, `ToXlsx(stream, options, configure)` |
| A DataTable | `ToXlsx(path, options, configure)`, `ToXlsx(stream, options, configure)`; also new: `ToXlsx(stream)`, `ToXlsx(stream, configure)` |
| Several sheets | `new XlsxExport(path, options)`, `new XlsxExport(stream, options)` |
| A workbook | `wb.SaveTo(path, options)`, `wb.SaveTo(stream, options)`, `wb.SaveTo(stream, encryption)` (section 6.4) |

`configure` is optional, and null options are the defaults. A call written before 2.1.0 with a literal `null`, such
as `list.ToXlsx(path, null)`, still means "no configure".

# 12 Sheet features

## 12.1 Views, panes and visibility

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("View");
var hidden = wb.AddSheet("Lookup");

sheet.View.Freeze(1, 1).ZoomScale = 90;           // freeze row 1 and column A, zoom 90 %
sheet.View.ShowGridLines = false;
sheet.View.Select("B2");
sheet.TabColor = "00B050";
hidden.Visibility = SheetVisibility.Hidden;       // or VeryHidden: only code can unhide it
sheet.Cell("A1").Value = "Visible sheet";
wb.SaveTo("view.xlsx");
```

`SheetView` also has `ShowHeadings`, `ShowZeros`, `ShowFormulas`, `RightToLeft`, `ViewMode` (normal, page break
preview, page layout), `TopLeftCell`, split panes (`Split`) and selections. The same `View`, `TabColor` and
`Visibility` are on `SheetWriter`. A workbook needs at least one visible sheet, and the active sheet must be
visible.

## 12.2 Outlines and sheet defaults

Rows and columns group with `OutlineLevel` and `Collapsed` (on `sheet.Rows[n]` and `sheet.Columns[n]`, or
`RowFormat` and `ColumnFormat` on the streaming writer). `sheet.Format` holds the sheet-wide defaults: default row
height and column width, and whether outline summary rows sit below and summary columns to the right.

## 12.3 Tables

```csharp
using var writer = XlsxWriter.Create("table-stream.xlsx");
using var sheet = writer.AddSheet("Stock");
sheet.WriteHeader("Item", "Qty");
sheet.WriteRow("Gloves", 120);
sheet.WriteRow("Masks", 300);
sheet.AddTable("A1:B3", "StockTable", TableStyle.Medium9, "Item", "Qty");
writer.Save();
```

The table's first row must hold the same header strings that were written. Excel shows filter buttons and the
built-in style (`Light1`–`Light21`, `Medium1`–`Medium28`, `Dark1`–`Dark11`). Custom table styles are not
supported.

## 12.4 Hyperlinks and comments

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("Links");
wb.AddSheet("Other Sheet").Cell("B5").Value = "target";

sheet.Cell("A1").Value = "Website";
sheet.AddHyperlink("A1", target: "https://example.com", tooltip: "Open the site");
sheet.Cell("A2").Value = "Jump";
sheet.AddHyperlink("A2", location: "'Other Sheet'!B5");     // inside the workbook
sheet.Cell("B2").Value = 42;
sheet.AddComment("B2", "Asha", "Checked against the ledger");
wb.SaveTo("links.xlsx");
```

On the streaming writer, `RowBuilder.Hyperlink` and `RowBuilder.Comment` write a linked or annotated cell in one
step; `SheetWriter.AddHyperlink(new Hyperlink(...))` and `SheetWriter.AddComment(new CellComment(...))` attach a
link or note to a cell or range written separately. A `CellComment` may carry rich text, a box position
(`CommentAnchor`) and `Visible`.

## 12.5 Protection

Sheet and workbook protection are covered in chapter 24, encryption in chapter 25.

# 13 Page setup and printing

## 13.1 Headers and footers

Headers and footers use Excel's codes: `&L`, `&C` and `&R` start the left, centre and right sections; `&P` is the
page number, `&N` the page count, `&D` the date, `&T` the time, `&F` the file name and `&A` the sheet name. Text
without a section code is centred.

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("Printed");
sheet.Cell("A1").Value = "Content";
sheet.SetHeaderFooter("&CQuarterly Patient Report", "&LConfidential&RPage &P of &N");
wb.SaveTo("header.xlsx");
```

`PageSetup.HeaderFooter` exposes the full set: odd, even and first-page headers and footers, `DifferentOddEven`,
`DifferentFirst`, `ScaleWithDocument` and `AlignWithMargins`.

## 13.2 Paper, scaling, margins, breaks and print titles

`PageSetup` is the same object on the model (`sheet.PageSetup`), the streaming writer (`SheetWriter.PageSetup`)
and the one-line exports (`cfg.PageSetup(p => ...)`):

```csharp
using var writer = XlsxWriter.Create("print.xlsx");
using var sheet = writer.AddSheet("Report");
var page = sheet.PageSetup;
page.PaperSizeCode = 9;                          // A4 (PaperSizeInfo.FromCode(9).Name)
page.Orientation = PageOrientation.Landscape;
page.FitTo(1, 0);                                // one page wide, as many tall as needed
page.Margins.Set(0.5, 0.5, 0.75, 0.75);          // inches: left, right, top, bottom
page.PrintTitleRows = (1, 1);                    // repeat row 1 on every page
page.SetPrintArea("A1:H200");
page.AddRowBreak(50);                            // a new page starts at row 51
page.PrintGridlines = true;
page.CenterHorizontally = true;
sheet.WriteHeader("A", "B", "C");
writer.Save();
```

| Setting | Meaning |
|---|---|
| `PaperSizeCode`, `Paper` | Paper code (9 = A4, 1 = Letter, ...); `PaperSizeInfo.All` lists name and size for every code |
| `Orientation`, `Scale`, `FitTo(wide, tall)` | Orientation; percentage scale, or fit to pages (0 = automatic) |
| `Margins` | Left, right, top, bottom, header and footer, in inches |
| `PrintTitleRows`, `PrintTitleColumns` | Rows or columns repeated on every page |
| `SetPrintArea(...)`, `ClearPrintArea()` | One or more print ranges |
| `AddRowBreak`, `AddColumnBreak`, `RemoveRowBreak`, ... | Manual page breaks |
| `PrintGridlines`, `PrintHeadings`, `CenterHorizontally`, `CenterVertically` | Print options |
| `FirstPageNumber`, `PageOrder`, `BlackAndWhite`, `Draft`, `CellComments`, `Errors`, `Copies` | Other printer settings |

Nothing is written for settings left at their defaults. On read, the same `PageSetup` comes back from
`sheet.PageSetup` or `sheetReader.ReadLayout().PageSetup`, with `PrintAreas` and `PrintTitlesFormula` resolved from
the defined names.

# 14 Data validation

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("Form");
sheet.Cell("A1").Value = "Status";
sheet.Cell("B1").Value = "Age";
sheet.Cell("C1").Value = "Visit date";

sheet.AddDataValidation("A2:A100", DataValidation.List("Open", "Closed", "On hold"));

var age = DataValidation.WholeNumber(0, 120);
age.ErrorTitle = "Age";
age.ErrorMessage = "Enter a whole number from 0 to 120.";
age.PromptMessage = "Age in years";
sheet.AddDataValidation("B2:B100", age);

sheet.AddDataValidation("C2:C100",
    DataValidation.Date(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31)));
wb.SaveTo("validation.xlsx");
```

| Factory | Accepts |
|---|---|
| `List(values)` | One of the given values (a drop-down) |
| `ListFromRange("Lists!$A$1:$A$10")` | One of the values in a range or named range |
| `WholeNumber(min, max)`, `DecimalNumber(min, max)` | A number in range (either bound may be `null`) |
| `Date(min, max)`, `Time(min, max)` | A date or time in range |
| `TextLength(min, max)` | Text of a length in range |
| `Custom(formula)` | Anything the formula accepts |
| `Create(kind, comparison, f1, f2)` | The full option set: any type with any comparison |

Each rule has `AllowBlank`, `ShowDropdown`, `ErrorStyle` (stop, warning, information), `ErrorTitle`,
`ErrorMessage`, `PromptTitle` and `PromptMessage`. On read, `sheet.DataValidations` lists every rule with its range.

# 15 Conditional formatting

## 15.1 Writing rules

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("Scores");
sheet.Cell("A1").Value = "Score";
for (int r = 2; r <= 11; r++) sheet.Cell(r, 1).Value = (r - 1) * 10;
for (int r = 2; r <= 11; r++) sheet.Cell(r, 2).Value = (r - 1) * 7;

var red = CellStyle.Default with { FontColor = "9C0006", FillColor = "FFC7CE" };
sheet.AddConditionalFormat("A2:A11", ConditionalFormat.CellIs(ComparisonOp.LessThan, 30, red));
sheet.AddConditionalFormat("B2:B11", ConditionalFormat.ColorScale.RedWhiteGreen);
sheet.AddConditionalFormat("C2:C11", ConditionalFormat.DataBar.Blue);
sheet.AddConditionalFormat("A2:B11", ConditionalFormat.Expression("MOD(ROW(),2)=0",
    new DifferentialStyle { FillColor = "F2F2F2" }));
wb.SaveTo("conditional.xlsx");
```

| Helper | Rule |
|---|---|
| `ConditionalFormat.CellIs(op, value or formula, style)`, `Between(min, max, style)` | Compare the cell's value |
| `ConditionalFormat.Expression(formula, style)` | Any formula, relative to the range's top-left cell |
| `ConditionalFormat.ColorScale.RedWhiteGreen`, `GreenWhiteRed`, `BlueWhiteRed`, `Custom(...)` | Two- or three-colour scales |
| `ConditionalFormat.DataBar.Blue`, `Green`, `Red`, `Custom(colour)` | Data bars |

The style of a comparison or expression rule is written as a differential format: only what it sets (font colour,
bold, italic, underline, strikethrough, fill, number format, borders) overrides the cell's own style.

## 15.2 The full rule set

For every other rule type, build a `ConditionalRule` directly and add it in a `ConditionalFormatting` block:
top/bottom N, above or below average, duplicate and unique values, text contains, begins or ends with, blanks,
errors, time periods, icon sets, and data bars with the Excel 2010 details (gradient, borders, negative colours,
axis, direction).

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("Rules");
for (int r = 1; r <= 20; r++) sheet.Cell(r, 1).Value = r * 3 % 17;

var top3 = new ConditionalRule(ConditionalRuleType.Top10)
{
    Rank = 3,
    Style = new DifferentialStyle { Bold = true, FillColor = "C6EFCE" },
};
var dupes = new ConditionalRule(ConditionalRuleType.DuplicateValues)
{
    Style = new DifferentialStyle { FontColor = "9C0006" },
};
var icons = new ConditionalRule(ConditionalRuleType.IconSet)
{
    IconSet = new IconSetInfo("3Arrows", new[]
    {
        new ConditionalValue(ConditionalValueType.Percent, "0"),
        new ConditionalValue(ConditionalValueType.Percent, "33"),
        new ConditionalValue(ConditionalValueType.Percent, "67"),
    }),
};
sheet.AddConditionalFormatting(
    new ConditionalFormatting(new[] { "A1:A20" }, new[] { top3, dupes, icons }));
wb.SaveTo("rules.xlsx");
```

Rules are applied in priority order; a rule with `StopIfTrue` stops lower-priority rules for the cells it matches.
Rules loaded from a file keep their priorities and round-trip on load and save. Chapter 21 shows how to evaluate
them per cell, as Excel shows them.

# 16 The streaming reader

## 16.1 Opening a file

```csharp
var wb = new Workbook();
var s = wb.AddSheet("Staff");
s.Cell("A1").Value = "Id";  s.Cell("B1").Value = "Name";      s.Cell("C1").Value = "Joined";
s.Cell("A2").Value = 7;     s.Cell("B2").Value = "Asha Rao";
s.Cell("C2").Value = new DateTime(2019, 6, 1);
s.Cell("A3").Value = 9;     s.Cell("B3").Value = "Ravi Iyer";
s.Cell("C3").Value = new DateTime(2021, 2, 15);
wb.AddSheet("Notes").Cell("A1").Value = "none";
wb.SaveTo("staff.xlsx");

using var reader = XlsxReader.Open("staff.xlsx");
foreach (var info in reader.Sheets)
    Console.WriteLine($"{info.WorkbookIndex}: {info.Name} ({info.Visibility})");

var staff = reader.Sheet("Staff");                // or reader.Sheet(1): 1-based
foreach (var row in staff.Rows)
    Console.WriteLine($"row {row.RowNumber}: {row.GetInt32("Id")} {row.GetString("Name")} "
                      + $"{row.GetDateTime("Joined"):yyyy-MM-dd}");
```

- `XlsxReader.Open` takes a path or a stream (left open), optional `XlsxReaderOptions`, and for encrypted files a
  password (chapter 25).
- `reader.Sheets` lists the worksheets in tab order before any sheet is read; `ChartSheets` lists chart sheets.
- `Sheet(name)` or `Sheet(index)` returns a `SheetReader`; enumerating `Rows` streams the sheet's XML once.
- The reader keeps the package open until it is disposed.

A large or encrypted file can take a while to open. `XlsxReaderOptions.CancellationToken` stops it: pass a token
with a timeout, or one a Cancel button sets, and catch `OperationCanceledException`:

```csharp
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
var options = new XlsxReaderOptions { CancellationToken = timeout.Token };
try
{
    using var slow = XlsxReader.Open("staff.xlsx", options);
    int rows = 0;
    foreach (var row in slow.Sheet("Staff").Rows) rows++;
    Console.WriteLine($"{rows} rows read");
}
catch (OperationCanceledException)
{
    Console.WriteLine("Opening the file was cancelled.");
}
```

The token is checked while the package is checked, every 256 shared strings, every 4,096 spins of an encrypted
file's key derivation, at every row, and at the start of `ReadLayout`, `ReadDrawings` and `ReadComments`. The same
option works for `Workbook.Load` and the `ReadXlsx` readers. Run a slow open off the UI thread, so the Cancel button
stays responsive.

## 16.2 Rows

Each row is a `RowReader`, a transient view over a buffer that the next row reuses. Copy out what you need inside
the loop; do not keep the `RowReader` itself.

| Member | Gives |
|---|---|
| `RowNumber` | The 1-based row number in the sheet (gaps are skipped, not filled) |
| `Count` | Number of cells: the highest column present |
| `row[i]`, `row["Name"]` | The raw value by 0-based column or by header text, or `null` |
| `GetString`, `GetInt32`, `GetInt64`, `GetDouble`, `GetDecimal`, `GetBool`, `GetDateTime`, `Get<T>` | Typed values; throw `InvalidOperationException` for a missing cell and `InvalidCastException` for a value of another type |
| `TryGet<T>(col, out value)` | `false` instead of an exception |
| `HasCell(i)` | Whether the file has a cell element there (a styled empty cell counts) |
| `GetDisplayString(col)` | The text as Excel shows it (chapter 19) |
| `GetFormula(col)`, `GetFormulaInfo(col)`, `HasCachedValue(col)` | The formula and whether a result is stored |
| `GetRichText(col)` | The runs of a rich-text string (chapter 22) |
| `GetStyle(col)`, `GetStyleIndex(col)`, `GetEffectiveStyleIndex(col, layout)` | Styles (chapter 20) |
| `Attributes` | Row height, hidden, outline level, row style |

```csharp
var noHeaders = new XlsxReaderOptions { TreatFirstRowAsHeaders = false };
using var reader = XlsxReader.Open("staff.xlsx", noHeaders);
var copied = new List<(int Id, string Name)>();
foreach (var row in reader.Sheet(1).Rows)
{
    if (row.RowNumber == 1) continue;             // the header row is data when headers are off
    if (row.TryGet<double>(0, out var id) && row[1] is string name)
        copied.Add(((int)id, name));
}
Console.WriteLine(string.Join(", ", copied));
```

## 16.3 Header names

With `TreatFirstRowAsHeaders` (the default) the first row is read as headers: it is not returned, and its text
addresses columns in `row["Name"]`, `TryGet("Name", ...)`, `GetString("Name")` and the other named overloads.

- Only text cells in row 1 become headers, exactly as written: spaces are not trimmed, and numbers or dates in
  row 1 give no name.
- Names match case-insensitively (ordinal, ignoring case): `row["name"]` and `row["NAME"]` find the column headed
  `Name`. When two headers differ only in case or repeat, the first (leftmost) one wins.
- A name that is not a header reads like an empty cell: `row["Nmae"]` is `null`, `TryGet` returns `false`,
  `GetDisplayString` returns `""`, `GetFormula` and `GetRichText` return `null`, and the typed getters
  (`GetString`, `GetInt32`, `GetInt64`, `GetDouble`, `GetDecimal`, `GetBool`, `Get<T>`) throw
  `InvalidOperationException` ("Cell 'Nmae' is null or missing."), except `GetDateTime`, which throws
  `InvalidCastException` ("Cell 'Nmae' is not a date."). No exception names the unknown header, so check names
  against the header row when they come from outside.
- With headers off, every row is returned and only 0-based indexes work: any name throws
  `InvalidOperationException` ("Header index not built; enable TreatFirstRowAsHeaders.").

Since 2.1.0 you can check the header row before reading values, for example to reject an upload with a missing
column:

```csharp
using var check = XlsxReader.Open("staff.xlsx");
var staffSheet = check.Sheet("Staff");
foreach (var row in staffSheet.Rows)
{
    Console.WriteLine(string.Join(", ", row.HeaderNames));       // Id, Name, Joined
    Console.WriteLine(row.HasColumn("joined"));                  // True: case is ignored
    Console.WriteLine(row.HasColumn("Ward"));                    // False
    break;
}
```

- `row.HasColumn(name)` is the same lookup as `row[name]`: case is ignored, only text headers count.
- `HeaderNames` lists the header row's text by column position, exactly as written, with `null` where the header
  cell is empty or not text. It is the raw text: names can repeat or be missing. (`ReadXlsxSheet` makes its
  DataTable column names unique, section 18.2.)
- `SheetReader.HeaderNames` is the same list, filled once the header row is read, that is after the first
  `MoveNext` of `Rows`. A sheet with only a header row yields no rows, but its `HeaderNames` is filled, so its columns
  can still be checked. Without headers, `HasColumn` is `false` and `HeaderNames` is empty (`null` on the
  `SheetReader`).

## 16.4 Options that change what is read

| Option | Default | Effect |
|---|---|---|
| `TreatFirstRowAsHeaders` | `true` | As above |
| `AutoDetectDates` | `true` | Numbers with a date or time format are returned as `DateTime` |
| `StrictXml` | `false` | With `false`, a malformed theme or chart part is skipped; with `true`, any malformed part throws `XlsxFormatException` |
| `IncludeStyledEmptyCells` | `false` | For `Workbook.Load`: also load empty cells that carry a style (for rendering) |
| `LoadImageData` | `true` | For `Workbook.Load`: read picture bytes into memory |
| `DisplayCulture` | invariant | Separators, month and day names for display text |
| Limits and `CancellationToken` | off | Chapter 26 |

# 17 Loading a workbook

`Workbook.Load` reads a whole file into the model: values, formulas and cached results, styles, merges, row and
column settings, views, page setup, defined names, conditional formats, validation, rich text, hyperlinks,
comments, drawings, charts and header/footer pictures.

```csharp
var wb = Workbook.Load("staff.xlsx");
foreach (var sheet in wb.Sheets)
{
    Console.WriteLine($"{sheet.Name}: {sheet.PopulatedCells.Count()} cells");
    foreach (var cell in sheet.PopulatedCells.Take(3))
        Console.WriteLine($"  {cell.Address} = {cell.Value} shown as '{cell.DisplayText}'");
}
Console.WriteLine($"macros: {wb.HasMacros}, strict: {wb.IsStrict}, 1904 dates: {wb.Date1904}");
```

| Overload | Use |
|---|---|
| `Load(path)`, `Load(stream)` | Plain files |
| `Load(path, password)` | Possibly encrypted files: the password is ignored for an unencrypted file |
| `Load(path, password, options)`, `Load(stream, options)`, `Load(stream, password, options)` | With reader options: limits, cancellation, culture, styled empty cells |

`Workbook.Load` always reads row 1 as data; `TreatFirstRowAsHeaders` does not apply to the model.

What the model could not hold is reported, never dropped silently: `wb.LoadWarnings` lists, for example, cells
outside the 1,048,576 × 16,384 grid that some third-party writers produce. The streaming reader reports the same as
`SheetReader.OutOfGridCells`, `OutOfGridRows` and `FirstOutOfGridReference`.

For read-only access to large files, prefer `XlsxReader`: the model holds every populated cell. A 10 MB workbook
of 1.75 million cells loads in about 1.4 to 2 s and keeps about 127 bytes per cell (chapter 28). Since 2.2.1
`Workbook.Load` keeps at most `MaxCells` cells, 4,000,000 by default; past it, it throws
`XlsxLimitExceededException` naming the sheet and cell (26.1).

# 18 Typed and table reads

## 18.1 Into objects

`ReadXlsx<T>` maps the header row to public settable properties by header text, case-insensitively. A property's
`[Column("...")]` header is used when it has one, so a list exported with `ToXlsx` reads back into the same type.
`[ColumnIgnore]` properties are skipped.

```csharp
var patients = new[]
{
    new Patient { Id = "P-001", Name = "Asha Rao",
                  DateOfBirth = new DateTime(1980, 1, 5), Ward = "A" },
};
patients.ToXlsx("roundtrip.xlsx");

List<Patient> back = XlsxReadExtensions.ReadXlsx<Patient>("roundtrip.xlsx");
Console.WriteLine($"{back[0].Id} {back[0].Name} {back[0].DateOfBirth:yyyy-MM-dd}");
```

Values are converted to the property type: numbers to any numeric type, numbers to `bool`, date serials to
`DateTime`, everything else through `Convert.ChangeType` with the invariant culture.

Since 2.1.0 `ReadXlsx`, `ReadXlsxSheet` and `ReadXlsx<T>` also read a stream, such as a server upload or an Android
content stream, with the same results as the path versions. The stream is left open:

```csharp
using var upload = File.OpenRead("roundtrip.xlsx");
List<Patient> fromStream = upload.ReadXlsx<Patient>();
Console.WriteLine(fromStream.Count);
```

Each has the same overloads on a stream as on a path: with a sheet name, and with a sheet name, a password and
`XlsxReaderOptions`.

## 18.2 Into DataTables

```csharp
DataSet all = XlsxReadExtensions.ReadXlsx("staff.xlsx");               // one table per sheet
DataTable first = XlsxReadExtensions.ReadXlsxSheet("staff.xlsx");      // the first sheet
DataTable named = XlsxReadExtensions.ReadXlsxSheet("staff.xlsx", "Staff");
Console.WriteLine($"{all.Tables.Count} tables; {named.Rows.Count} rows in Staff");
```

The first row is always the header row. Every overload has a form with a password and `XlsxReaderOptions`, so the
one-liners can open encrypted and untrusted files too.

Each cell of the header row becomes one column, by position, and every column holds `object` values (`DBNull` for an
empty cell). A column is named:

- by the header's text, exactly as written (spaces included);
- for a number, date, boolean or error header, by its display text: the cell's number format and
  `XlsxReaderOptions.DisplayCulture`, so `2024` is "2024" and a date under `dd-mm-yyyy` is "01-04-2024";
- for a repeated name (compared ignoring case) or an empty header cell, as Excel names the columns of a table made
  from the range (Insert > Table):
  1. every name typed in the header row keeps it for its first occurrence, wherever it is;
  2. left to right, each repeat and each empty header gets a made-up name from one shared counter that starts at 1:
     an empty header is `Column` + the counter, a repeat is its name + the counter but never 1;
  3. a name already used moves the number on until it is free, and the counter continues from there.

  Data rows wider than the header row get columns named as empty headers.

| Header row | Columns |
|---|---|
| `Qty, Qty, Town` | `Qty, Qty2, Town` |
| `Qty, Qty, Qty` | `Qty, Qty2, Qty3` |
| `qty, Qty` | `qty, Qty2` |
| `Name, (empty), Town` | `Name, Column1, Town` |
| `Name, (empty), (empty)` | `Name, Column1, Column2` |
| `Qty, Qty, (empty)` | `Qty, Qty2, Column3` |
| `Qty, Qty, Town, Town` | `Qty, Qty2, Town, Town3` |
| `Qty, Qty, Qty2` | `Qty, Qty3, Qty2` |
| `Name, 2024, Town` | `Name, 2024, Town` |
| `Column3, Name, (empty)` | `Column3, Name, Column1` |

These are the names Excel showed for each of these rows. When comparing in Excel, tick "My table has headers" in the
Create Table dialog: Excel leaves it unticked when an empty header cell is not the last one, because it then guesses
that row 1 is data. `ReadXlsx` always takes the first row as the header row.

A sheet with a header row and no data rows gives a table with those columns and no rows; an empty sheet gives a table
with no columns. Access by header name (`row["Qty"]`, `ReadXlsx<T>`) is separate: there the first column with a name
wins, and only text headers have names (section 16.3).

# 19 Display text and number formats

## 19.1 What a person sees

A cell's value and its displayed text differ: 45000 under `dd/mm/yyyy` shows as `15/03/2023`. Chuvadi.Sheets
renders values with Excel's number format rules: sections for positive, negative, zero and text, colours,
conditions, thousands and scaling commas, percentages, fractions, scientific notation, elapsed times, and date and
time codes.

```csharp
Console.WriteLine(NumberFormatter.Format(45000, "dd/mm/yyyy"));          // 15/03/2023
Console.WriteLine(NumberFormatter.Format(1234.5, "#,##0.00"));           // 1,234.50
Console.WriteLine(NumberFormatter.Format(0.256, "0.0%"));                // 25.6%
Console.WriteLine(NumberFormatter.Format(-5, "#,##0;[Red](#,##0)"));    // (5)
Console.WriteLine(NumberFormatter.Format(1.5, "[h]:mm"));                // 36:00

var acct = NumberFormatter.FormatDetailed(1234.5, "_($* #,##0.00_)");
Console.WriteLine($"'{acct.Text}', fill '{acct.FillCharacter}' at {acct.FillIndex}");
// ' $1,234.50 ', fill ' ' at 2

var red = NumberFormatter.FormatDetailed(-5, "#,##0;[Red]-#,##0");
Console.WriteLine($"{red.Text} in {red.Color}");                         // -5 in FF0000
```

`FormatDetailed` also returns what a renderer needs beyond the text: the colour from a `[Red]`-style code, the
repeat-fill character from a `*` code and where it goes, and whether a date or time section was used.

## 19.2 On read

- `row.GetDisplayString(col)` and `cell.DisplayText` render the value with the cell's own number format, the file's
  date system and the culture in `DisplayCulture`.
- Formula cells show their cached result; a formula without one shows empty text.
- Culture-dependent built-in formats (currency and accounting ids 5 to 8 and 41 to 44) render as Excel does in
  en-US.
- Built-in formats 14 (short date) and 22 (short date and time) follow `DisplayCulture`, since 2.1.0. Excel marks
  them "respond to changes in regional settings" and shows the system's short date, not their ECMA codes
  (`mm-dd-yy`, `m/d/yy h:mm`). Chuvadi.Sheets uses the culture's `ShortDatePattern`, and for 22 adds the time. A code
  the file itself declares for any of the ids in this section still wins, and the cell's `Style.NumberFormat` still
  reports the stored code.

| `DisplayCulture` | Built-in 14 | Built-in 22 |
|---|---|---|
| Invariant (the default) | 05/18/1903 | 05/18/1903 14:05 |
| en-US | 5/18/1903 | 5/18/1903 14:05 |
| en-GB, en-IN (.NET's data) | 18/05/1903 | 18/05/1903 14:05 |
| de-DE | 18.05.1903 | 18.05.1903 14:05 |
| `CultureInfo.CurrentCulture` with Windows set to dd-MM-yyyy | 18-05-1903 | 18-05-1903 14:05 |

  Pass `CultureInfo.CurrentCulture` to show what Excel shows on the same machine; the invariant default is a
  US-style order. Before 2.1.0 both ids showed their ECMA codes ("05-18-03").
- Built-in 15, 16 and 17 (`d-mmm-yy`, `d-mmm`, `mmm-yy`) and the hour of 22 follow the culture too, since 2.2.0, as
  Excel showed them with Windows set to each region (16 November 2026):
  - 15 and 16 take a two-digit day (`dd-mmm-yy`, `dd-mmm`) when the culture's short date has one (`dd-MM-yyyy`,
    `dd/MM/yyyy`), and one digit when it has `d` (`M/d/yyyy`);
  - 22 takes a two-digit hour (`hh:mm`) when the culture's short time has one (`HH:mm`), and one digit when it has
    `h` (`h:mm tt`). It is always the 24-hour clock, without AM or PM: Excel showed `5/18/2023 14:05` in en-US too;
  - German (de-DE) uses Excel's own German forms: 15 `05. Mrz 23`, 16 `05. Mrz`, 17 `Mrz 23`.
  - The invariant default keeps `d-mmm-yy`, `d-mmm`, `mmm-yy` and `h:mm`.

  For 5 March 2023 09:05:

| `DisplayCulture` | 15 | 16 | 17 | 22 |
|---|---|---|---|---|
| Invariant (default) | 5-Mar-23 | 5-Mar | Mar-23 | 03/05/2023 9:05 |
| en-US | 5-Mar-23 | 5-Mar | Mar-23 | 3/5/2023 9:05 |
| Windows English (India)¹ | 05-Mar-23 | 05-Mar | Mar-23 | 05-03-2023 09:05 |
| en-GB | 05-Mar-23 | 05-Mar | Mar-23 | 05/03/2023 09:05 |
| de-DE | 05. Mrz 23 | 05. Mrz | Mrz 23 | 05.03.2023 09:05 |

  ¹ `CultureInfo.CurrentCulture` on a PC with Windows set to English (India), short date `dd-MM-yyyy`, short time
  `HH:mm`.

- Month abbreviations (`mmm`, in any date code) are Excel's where Excel's differ from .NET's, since 2.2.0, for the
  cultures measured in Excel: en-IN `Sep` (.NET `Sept`), en-GB `Sep` (since 2.3.0), de-DE `Mrz` (.NET `Mär`), ta-IN
  the full month names (as Excel shows them; .NET abbreviates). Every other culture uses .NET's names. Full month names (`mmmm`) are .NET's, which matched Excel in every region
  measured.
- A date or time format on a serial from 0 to 1 shows as Excel shows it, since 2.1.0: 0.375 under `hh:mm:ss` is
  `09:00:00`, and 0 under `dd-mm-yyyy` is `00-01-1900`, Excel's "day 0". The reader returns such a value as a time
  on 30 December 1899, and `NumberFormatter.ToSerial` now maps that back to the time of day (0.375), where it gave a
  negative serial and so `########`. A negative serial under a date format still shows `########`, as in Excel.
- The `/` in a format code is the culture's date separator, as in Excel: `dd/mm/yyyy` shows `18.05.1903` under
  de-DE. Other characters, such as `-`, are shown as written. Chuvadi.Layout's `Culture` option sets the culture its
  sheets render with.

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("Money");
sheet.Cell("A1").Value = 1234567.891;
sheet.Cell("A1").Style = CellStyle.Default with { NumberFormat = "#,##0.00" };
wb.SaveTo("money.xlsx");

var options = new XlsxReaderOptions
{
    TreatFirstRowAsHeaders = false,
    DisplayCulture = new CultureInfo("de-DE"),
};
using var reader = XlsxReader.Open("money.xlsx", options);
foreach (var row in reader.Sheet(1).Rows)
    Console.WriteLine(row.GetDisplayString(0));                          // 1.234.567,89
```

`NumberFormatOptions` (`Culture`, `Date1904`) gives the same control to `NumberFormatter` and
`cell.GetDisplayText(options)`.

# 20 Styles on read

## 20.1 Three layers

A loaded cell's style can be read at three levels of detail:

1. **Resolved:** `cell.Style` (or `row.GetStyle(col)`) is a flat `CellStyle`: font, fill, borders, number format,
   alignment and protection, with theme and tint colours resolved to `RRGGBB`. It is `null` for cells that use the
   workbook default format; `StyleTable.DefaultCellStyle` is that default.
2. **Raw index:** `cell.StyleIndex` (or `row.GetStyleIndex(col)`) is the cell's `s=` attribute, an index into
   `StyleTable.CellFormats`; `-1` when the file gave none.
3. **The full table:** `wb.StyleTable` (or `reader.StyleTable`), a `CellStyleTable`, holds every list from
   `styles.xml` and the theme, exactly as stored: fonts, fills, borders, number formats, cell and named-style
   formats, named styles, differential formats, the indexed palette and the theme's colour and font schemes.

```csharp
var options = new XlsxReaderOptions { IncludeStyledEmptyCells = true };
var book = Workbook.Load("styles.xlsx", null, options);
var sheet = book.Sheets[0];
var cell = sheet.Cell("A1");

CellStyle effective = cell.Style ?? book.StyleTable.DefaultCellStyle ?? CellStyle.Default;
Console.WriteLine($"bold {effective.Bold}, fill {effective.FillColor}, font {effective.FontColor}");

int xf = cell.StyleIndex < 0 ? 0 : cell.StyleIndex;
var format = book.StyleTable.CellFormats[xf];
var font = book.StyleTable.Fonts[format.FontId];
Console.WriteLine($"{font.Name} {font.Size} colour {book.StyleTable.ResolveColor(font.Color)}");
Console.WriteLine($"number format: {book.StyleTable.GetNumberFormatCode(format.NumberFormatId)}");
```

`ColorRef` keeps a colour as stored (RGB, theme slot with tint, indexed, or automatic); `ResolveColor` turns it
into `RRGGBB` with the workbook's theme and palette.

## 20.2 What round-trips

On load and save, these style properties are kept: fonts, colours, solid fills, all border styles, number formats
with a code, horizontal and vertical alignment, and wrap. Merges and column widths are kept too.

Since 2.3.0 these are kept as well: underline kind, strikethrough, superscript and subscript, pattern and gradient
fills, diagonal borders, indent, rotation, shrink-to-fit, reading order, cell protection, quote prefix, and
culture-dependent built-in number formats (for example id 44). Before 2.3.0 they were read but not written back. Named
cell styles are still not written (section 9.2). Differential formats are read through
`CellStyleTable.DifferentialFormats`; conditional-format and validation rules round-trip with their own formats.

# 21 Layout for renderers

## 21.1 The layout of a streamed sheet

`SheetReader.ReadLayout()` returns everything a renderer or paginator needs before reading rows: the page setup
with print areas and titles, sheet format defaults, column spans, merged ranges, the used range, the view,
hyperlinks, conditional formats and validation. The data sits in the middle of the sheet part; `ReadLayout` makes
one pass that skips the cell data without parsing it, and caches the result. Call it before or between row
enumerations. `UsedRange` is the range the file states in its `<dimension>` element, or `null` when it states none,
as Chuvadi-written files do.

```csharp
var noHeaders = new XlsxReaderOptions { TreatFirstRowAsHeaders = false };
using var reader = XlsxReader.Open("ranges.xlsx", noHeaders);
var sheet = reader.Sheet(1);
SheetLayoutInfo layout = sheet.ReadLayout();
Console.WriteLine($"merges {string.Join(" ", layout.MergeRanges)}");
Console.WriteLine($"A width {layout.ColumnWidth(1):0.##}, D hidden {layout.IsColumnHidden(4)}");
Console.WriteLine($"frozen rows {layout.View.FrozenRows}, tab colour {layout.TabColor}");

foreach (var row in sheet.Rows)
{
    double height = row.Attributes.Height;
    for (int c = 0; c < row.Count; c++)
    {
        // the cell's own style, else the row style, else the column style
        int xf = row.GetEffectiveStyleIndex(c, layout);
    }
}
```

`Sheet.GetEffectiveStyle(row, column)` gives the same for the model without creating cells.

## 21.2 Conditional formats as Excel shows them

```csharp
var wb = Workbook.Load("conditional.xlsx");
var sheet = wb["Scores"];
var cf = sheet.EvaluateConditionalFormats();
for (int r = 2; r <= 5; r++)
{
    var result = cf.Evaluate(r, 1);                  // null when no rule covers the cell
    var own = sheet.FindCell(r, 1)?.Style ?? CellStyle.Default;
    var shown = result?.ApplyTo(own) ?? own;         // fill, font, number format, borders
    Console.WriteLine($"A{r}: fill {shown.FillColor ?? "none"}, font {shown.FontColor ?? "auto"}");
}
var bar = cf.Evaluate(2, 3)?.DataBar;                // a data bar to draw (length, colours)
```

The evaluator applies rules in priority order, as Excel does: a property set by a higher-priority rule wins, and
`StopIfTrue` stops lower rules. It evaluates cell-value comparisons, expressions of common functions, colour
scales, data bars, icon sets, top/bottom, averages, duplicates, text, blanks, errors and time periods
(`ConditionalFormatOptions.Today` fixes "today" for tests). Rules it cannot evaluate, such as formulas that refer to
other sheets or use unsupported functions, are listed in `result.NotEvaluated` so a renderer can say so.

Since 2.2.1 the evaluator has a work budget and can be cancelled (26.4):

```csharp
var sheet = Workbook.Load("conditional.xlsx")["Scores"];
using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
var bounded = sheet.EvaluateConditionalFormats(new ConditionalFormatOptions
{
    MaxCellsVisited = 10_000_000,            // default 100,000,000; null = no limit
    CancellationToken = stop.Token,          // throws OperationCanceledException when cancelled
});
var first = bounded.Evaluate(2, 1);          // past the budget, the rules come back in NotEvaluated
```

The budget counts every cell read and formula step, for the evaluator as a whole. No real workbook in the test
corpus comes near the default; a hostile one stops there instead of running for hours.

For the streaming reader, construct a `ConditionalFormatEvaluator` from `layout.ConditionalFormats`,
`reader.StyleTable` and your own `ICellValueSource` over the rows you hold.

# 22 Rich text, hyperlinks and comments

## 22.1 Rich text

```csharp
var title = new RichText(
    new RichTextRun("Total: ", new RichTextFont { Bold = true }),
    new RichTextRun("42", new RichTextFont { Color = ColorRef.FromRgb("FF00B050") }));

var wb = new Workbook();
var sheet = wb.AddSheet("Rich");
sheet.Cell("A1").RichText = title;               // Value becomes "Total: 42"
wb.SaveTo("rich.xlsx");

var loaded = Workbook.Load("rich.xlsx")["Rich"].FindCell(1, 1);
foreach (var run in loaded?.RichText?.Runs ?? Array.Empty<RichTextRun>())
    Console.WriteLine($"'{run.Text}': bold={run.Font?.Bold} colour={run.ResolvedColor}");
```

A rich string is written as runs, each with its own `RichTextFont` (name, size, bold, italic, underline,
strikethrough, superscript and subscript, colour). On the streaming writer, pass a `RichText` as a cell value; on
read, `row.GetRichText(col)` returns the runs and `row[col]` the plain text. Run colours are resolved against the
theme in `ResolvedColor`.

## 22.2 Hyperlinks

```csharp
var links = Workbook.Load("links.xlsx")["Links"];
foreach (var link in links.Hyperlinks)
    Console.WriteLine($"{link.Reference}: {(link.IsInternal ? link.Location : link.Target)}");
Console.WriteLine(links.FindHyperlink(1, 1)?.Target);
```

A `Hyperlink` points outside the workbook (`Target`: a URL, `mailto:` or file) or inside it (`Location`, such as
`'Other Sheet'!B5`), covers a cell or a range, and may have a tooltip and display text. The streaming reader gives
the same list in `layout.Hyperlinks`.

## 22.3 Comments

`sheet.Comments` (and `sheetReader.ReadComments()`) list the notes with their author, text and runs, box anchor and
visibility. Comments round-trip on load and save. Threaded comments of Excel 365 are read through the note Excel
writes alongside them.

# 23 Drawings, charts and header pictures

Pictures, shapes, connectors, groups and charts are read, with their anchors, but not written.

```csharp
void ExtractPictures(string path, string folder)
{
    var wb = Workbook.Load(path);
    foreach (var sheet in wb.Sheets)
    foreach (var d in sheet.Drawings)
    {
        var from = d.Anchor.From;                     // cell corner plus offset, 1-based
        Console.WriteLine($"{sheet.Name}: {d.Kind} '{d.Name}' at C{from?.Column} R{from?.Row}");
        if (d.Kind == DrawingKind.Picture && d.GetImageBytes() is byte[] bytes)
            File.WriteAllBytes(Path.Combine(folder, $"{sheet.Name}-{d.Id}.img"), bytes);
        if (d.Kind == DrawingKind.Chart && d.Chart is ChartInfo chart)
            foreach (var series in chart.AllSeries)
                Console.WriteLine($"  {chart.Title}: {series.Name} = {series.Values?.Formula}");
    }
}
```

- `DrawingObject` has the kind, anchor (`TwoCell`, `OneCell` or `Absolute`, in EMU; `Emu` converts to points,
  inches and pixels), name, description, rotation, flips, group children, picture crop and content type, shape
  geometry, text, fill and line, and for charts a `ChartInfo`.
- `ChartInfo` gives the chart type, title, plots and series with their data references and the values cached in
  the chart part, axis titles and legend position. Excel 2016 chart types are reported as `Extended`.
- `sheet.HeaderFooterPictures` lists pictures in headers and footers (the `&G` code), with section and size.
- `wb.ChartSheets` (and `reader.ReadChartSheet(info)`) give chart sheets: tabs that hold one chart.
- With `XlsxReaderOptions.LoadImageData = false`, `Workbook.Load` keeps anchors and metadata only. The streaming
  reader (`sheetReader.ReadDrawings()`) always reads picture bytes on demand, while the reader is open.

# 24 Sheet and workbook protection

Protection is Excel's cooperative edit lock. It stops casual changes in Excel, but it is not encryption: the
content stays readable, and a determined user can remove it. For confidentiality, encrypt the workbook (chapter 25).

## 24.1 Sheet protection

```csharp
var wb = new Workbook();
var sheet = wb.AddSheet("Locked");
sheet.Cell("A1").Value = "Read me, do not edit me";
sheet.Protect("sheet-password", new SheetProtectionOptions
{
    AllowSelectLockedCells = true,
    AllowSort = true,
    AllowAutoFilter = true,
});
wb.SaveTo("protected.xlsx");
```

The password is not stored. It is hashed with SHA-512, a random salt and 100,000 iterations, as Excel does, and
Excel asks for the same password to unprotect. `SheetProtectionOptions` defaults match Excel's "Protect Sheet"
dialog: selecting locked and unlocked cells is allowed, everything else is not. Each `Allow...` flag permits one
action: formatting cells, columns or rows; inserting columns, rows or hyperlinks; deleting columns or rows;
sorting; autofilter; pivot tables; objects; scenarios.

Every cell is locked while its sheet is protected, which is Excel's default. In 2.0.0 the writer does not write a
per-cell "unlocked" flag: `CellStyle.Locked` is filled in on read but not written (chapter 20).

The streaming writer has the same method: `SheetWriter.Protect(password, options)`.

## 24.2 Workbook structure protection

```csharp
var wb = new Workbook();
wb.AddSheet("One").Cell("A1").Value = 1;
wb.AddSheet("Two").Cell("A1").Value = 2;
wb.Protect("structure-password", lockStructure: true, lockWindows: false);
wb.SaveTo("structure.xlsx");
```

Structure protection stops sheets being added, deleted, renamed, moved, hidden or unhidden. It is independent of
sheet protection. On the streaming writer: `writer.ProtectWorkbook(password, lockStructure, lockWindows)`.

## 24.3 The password to modify

Excel's General Options (File > Save As > Tools) have a "Password to modify" and a "Read-only recommended" box.
Excel asks for the password before it lets the file be changed, and offers to open it read-only instead.

```csharp
var wb = new Workbook();
wb.AddSheet("Rota").Cell("A1").Value = "Ward 4 night rota";
wb.SetWriteProtection("rota-2026", readOnlyRecommended: true, userName: "Priya Nair");
wb.SaveTo("rota.xlsx");

var loaded = Workbook.Load("rota.xlsx");
Console.WriteLine(loaded.WriteProtection!.UserName);               // Priya Nair
Console.WriteLine(loaded.CheckWriteProtection("rota-2026"));       // True
Console.WriteLine(loaded.CheckWriteProtection("Rota-2026"));       // False
loaded.RemoveWriteProtection();                                    // none on the next save
```

- The password is not stored. It is hashed as Office does: SHA-512, a random salt and 100,000 iterations.
- The names and the first two parameters are the same as Chuvadi.Docs' `Document` (`SetWriteProtection`,
  `CheckWriteProtection`, `RemoveWriteProtection`, `WriteProtection`). `userName` is Excel's alone: the name Excel
  shows as "reserved by".
- `SetWriteProtection(null, readOnlyRecommended: true)` sets the read-only suggestion with no password.
  `SetWriteProtection(WriteProtection)` sets a prepared one: from `WriteProtection.Create(password,
  readOnlyRecommended, userName, spinCount)` for another iteration count, or another workbook's, copied exactly.
- `CheckWriteProtection(password, maxSpinCount)` hashes at most 500,000 iterations by default, as Chuvadi.Docs
  (Office writes 100,000). A file that declares more throws `SpreadsheetLimitExceededException` before any hashing,
  so a crafted file can't stall your program. For a file you trust, pass a higher bound, or `null` for none.
- A loaded workbook keeps the setting exactly as the file has it, and saving writes it back unchanged. Older files
  and .xls files keep a 16-bit hash (`ReservationPassword`); `CheckWriteProtection` checks that too.
- It is not encryption, and Chuvadi.Sheets reads and changes such files without the password. Only an application that
  honours it, such as Excel, asks for it. To keep the content private, encrypt the workbook (chapter 25).
- On the streaming API: `XlsxReader.WriteProtection`, and `XlsxWriter.WriteProtection` set before `Save`.

# 25 Encryption

## 25.1 Writing an encrypted workbook

```csharp
var wb = new Workbook();
wb.AddSheet("Private").Cell("A1").Value = "Confidential";
wb.SaveTo("encrypted.xlsx", new EncryptionOptions { Password = "open-sesame" });

using (var writer = XlsxWriter.Create("encrypted-stream.xlsx", new XlsxWriterOptions
{
    Encryption = new EncryptionOptions { Password = "open-sesame" },
}))
{
    using var sheet = writer.AddSheet("Data");
    for (int i = 1; i <= 10_000; i++) sheet.WriteRow(i, "row " + i);
    writer.Save();
}
```

Excel asks for the password when it opens either file. The encryption is the format Excel itself uses:

- OOXML Agile Encryption, [MS-OFFCRYPTO] sections 2.3.4.10 to 2.3.4.15;
- AES-256-CBC for the content, an iterated SHA-512 key derivation, and an HMAC-SHA512 integrity check that is
  verified on read: a tampered or damaged file fails instead of decrypting to garbage;
- a Compound File Binary container, as Excel writes; above about 7 MB it is extended with DIFAT sectors
  ([MS-CFB] section 2.5), as Excel does.

`EncryptionOptions.SpinCount` sets the key-derivation iterations: 100,000 by default, as modern Excel writes.
Higher is slower to attack and slower to open; do not go below 50,000.

The password must not be empty. Since 2.2.1 `Workbook.SaveTo(…, EncryptionOptions)` checks it before anything is
written, as `XlsxWriterOptions` always has: an empty password throws `ArgumentException` and a null one
`ArgumentNullException`. (Before, an empty password wrote a file that no one could open.)

The streaming writer encrypts in 4,096-byte segments with an incrementally computed HMAC, so a large export is
never held in memory as plaintext. Its temporary files are encrypted with a one-time key held only in memory
(section 7.6). A save to a stream writes from the stream's current position and works on a non-seekable stream.

Before 2.0.1, a file that needed more than 109 FAT sectors (an encrypted file larger than about 7 MB) was saved
without an error but could not be opened by any reader. 2.0.1 writes such files correctly, and files below that size
are written byte for byte as before. Files saved by an earlier version cannot be repaired: save them again.

Round trips are verified in the library and against an independent implementation of MS-OFFCRYPTO. Opening a
sample file in desktop Excel remains a sensible final check for your own deployment.


## 25.2 Reading an encrypted workbook

```csharp
var wb = Workbook.Load("encrypted.xlsx", "open-sesame");
Console.WriteLine(wb["Private"].Cell("A1").Value);

using var reader = XlsxReader.Open("encrypted-stream.xlsx", "open-sesame",
                                   new XlsxReaderOptions());
Console.WriteLine(reader.Sheet(1).Rows.Count());

try
{
    Workbook.Load("encrypted.xlsx", "wrong");
}
catch (XlsxPasswordRequiredException ex)
{
    Console.WriteLine("Password problem: " + ex.Message);                // Incorrect password.
}
```

- A missing password and a wrong password both throw `XlsxPasswordRequiredException`.
- For an unencrypted file the password is ignored, so one code path opens both.
- Decryption happens in memory: the whole decrypted package is held while the workbook is read, so memory grows with
  the file size, and on a server with the number of files open at once. `XlsxReaderOptions.MaxTotalUncompressedBytes`
  caps the encrypted file's size before it is decrypted (`ForUntrustedInput()` sets 1 GiB); use it for untrusted input.
- With a password given, a damaged container or a failed integrity check throws `XlsxFormatException`. Without a
  password the container is not read, so damage is found only once a password is given.
- **Since 2.3.0:** agile files with AES-128, AES-192 or AES-256 and SHA-1, SHA-256, SHA-384, SHA-512 or MD5 open,
  so the files some Office 2010 saves make (AES-128 with SHA-1) open too; before, they were reported as a wrong
  password. An encryption Chuvadi doesn't read (Office 2007's Standard encryption, another cipher, a key encrypted
  only for a certificate) is `XlsxFormatException` saying so, not a wrong password: open the file in Excel and save it
  again. The container is read by Chuvadi's hardened compound-file reader and the declared content size is checked
  before anything is allocated, so a hostile encrypted file is refused at once with any password (one whose sector
  table looped took 4.1 GB before).

## 25.3 Spin counts and antivirus

The key-derivation cost is declared by the file, so a hostile file could demand billions of hash rounds. Reading
caps it with `XlsxReaderOptions.MaxSpinCount` (default 500,000; exceeding it throws `XlsxLimitExceededException`
before any derivation), and the reader's `CancellationToken` interrupts derivation every 4,096 rounds.

On Windows, real-time antivirus (Microsoft Defender) scans an encrypted Office file when it is opened, by trying
Excel's default password, which runs the full key derivation at the file's spin count. That happens inside the
operating system's file-open call, before the library reads a byte, so neither `MaxSpinCount` nor the token can
shorten it. A 3,000,000-spin file took about 13 s to open the first time on a test machine and 9 ms once the scan
result was cached. For uploads, read the bytes into memory and open a `MemoryStream`: the limits then apply in full.

# 26 Untrusted input

## 26.1 Limits

A few kilobytes of xlsx can legally inflate to gigabytes, declare a billion rows, or demand an expensive key
derivation. Since 2.2.1 the readers have limits against that by default, so `new XlsxReaderOptions()` and the
one-line readers are safe for uploads. `ForUntrustedInput()` returns the same values; it stays for code that wants
to say so:

```csharp
void HandleUpload(Stream upload, string? password, CancellationToken requestAborted)
{
    var options = XlsxReaderOptions.ForUntrustedInput();
    options.CancellationToken = requestAborted;
    options.TreatFirstRowAsHeaders = false;

    try
    {
        using var reader = XlsxReader.Open(upload, password, options);
        foreach (var row in reader.Sheet(1).Rows)
            Console.WriteLine(row.GetDisplayString(0));
    }
    catch (XlsxFormatException ex)
    {
        Console.WriteLine("Not a valid workbook: " + ex.Message);
    }
    catch (XlsxPasswordRequiredException)
    {
        Console.WriteLine("Password missing or wrong.");
    }
    catch (XlsxLimitExceededException ex)
    {
        Console.WriteLine($"Too large: {ex.LimitName} {ex.Actual} > {ex.Limit}");
    }
}
```

| Limit | Default, and `ForUntrustedInput()` | On excess |
|---|---|---|
| `MaxPartBytes`: decompressed size of one part | 256 MB | `XlsxLimitExceededException` (2.3.0; `InvalidDataException` before, see 26.2) |
| `MaxTotalUncompressedBytes`: decompressed size of the whole package, and the size of an encrypted file | 1 GB | `XlsxLimitExceededException` |
| `MaxCompressionRatio`: per entry larger than 1 MB | 500:1 | `XlsxLimitExceededException` |
| `MaxPackageEntries`: zip entries | 20,000 | `XlsxLimitExceededException` |
| `MaxRowsPerSheet`: rows read from one sheet | 1,048,576 (Excel's maximum) | `XlsxLimitExceededException` |
| `MaxSpinCount`: key-derivation iterations of an encrypted file | 500,000 | `XlsxLimitExceededException` |
| `MaxCells` (2.2.1): cells `Workbook.Load` keeps, for the whole workbook; counted before loading since 2.3.0 (26.2a) | 4,000,000 | `XlsxLimitExceededException` |
| `MaxElements` (2.3.0): elements of the XML parts loaded as trees, for the whole load (26.2a) | 2,000,000 | `XlsxLimitExceededException` |
| `MaxAttributes` (2.3.0): attributes of those parts, namespace declarations included | 4,000,000 | `XlsxLimitExceededException` |
| `MaxAttributesPerElement` (2.3.0): attributes on one start tag in any part, counted on the raw text (26.2a) | 1,000 | `XlsxLimitExceededException` |

Before 2.2.1 the defaults had no limits apart from `MaxSpinCount`. For files you created yourself or otherwise trust,
`XlsxReaderOptions.ForTrustedInput()` turns every limit off, as before; a hostile file can then use as much memory
and time as it asks for, so never use it for uploads or e-mail attachments. To raise one limit, set just that one:
`new XlsxReaderOptions { MaxCells = 10_000_000 }`.

`MaxCells` exists because a loaded cell takes about 127 to 155 bytes in the model, depending on its value (28.1): 6
million small cells compress to a small file, pass every size limit, and still need about 1 GB. The default, 4
million, is about 500 to 620 MB. Since 2.3.0 a large workbook is counted before any cell is kept (26.2a); the message names the
sheet and the cell where the count passed the limit. It does not apply to the streaming `XlsxReader`, which keeps
constant memory whatever the size; read big trusted files that way. Sizes are checked twice: against what the zip declares, before anything is read, and against the bytes
actually inflated while reading, because declared sizes can lie. `XlsxLimitExceededException` derives from
`IOException` and names the limit in `LimitName`, with `Limit` and `Actual`.

The `CancellationToken` is checked while the package is opened, inside key derivation, and on every row, so a
cancel takes effect well within a second as `OperationCanceledException`.

## 26.2 `MaxPartBytes` and the limit messages

Since 2.3.0 `MaxPartBytes` throws `XlsxLimitExceededException` (`LimitName` "MaxPartBytes"), like every other limit.
From 1.x to 2.2.1 it threw a bare `InvalidDataException`, which since 2.0.0 carried `Data["Chuvadi.Sheets.ReadLimit"]`
to tell it apart from a damaged zip; callers that missed the marker (Chuvadi.Layout.Sheets among them) reported a
size limit as a damaged file. Both types derive from `IOException`, so `catch (IOException)` is unchanged; replace
`catch (InvalidDataException ex) when (ex.Data.Contains("Chuvadi.Sheets.ReadLimit"))` with
`catch (XlsxLimitExceededException)`.

Every limit message names the option, the value found, the limit and how to raise it, so a person reading a log
knows what to change, for example:

```text
XlsxReaderOptions.MaxPartBytes exceeded (61,203,456 > 52,428,800):
package part 'xl/worksheets/sheet1.xml' is declared as 61,203,456 bytes
once decompressed. To read this file, raise XlsxReaderOptions.MaxPartBytes,
or set it to null; for a file you trust, use
XlsxReaderOptions.ForTrustedInput(), which lifts every limit.
```

(The message is one line; it is wrapped here to fit the page.)

The CSV reader names `CsvReaderOptions` the same way, and the .ods and .xls readers `XlsxReaderOptions`.
`SpreadsheetLimitExceededException.OptionsTypeName` holds the class name.

## 26.2a Cells, and the XML loaded as trees

`MaxCells` is checked before the cells are kept (2.3.0, SEC-01). When the sheet XML could hold more cells than the
limit (at 10 bytes for the smallest kept cell; with the default, sheets of about 40 MB of XML or more), `Workbook.Load`
counts the cells it would keep in one forward pass with flat memory, and refuses the file before loading any. A
6-million-cell workbook is refused in 2 s with a 183 MB peak, where 2.2.1 kept 4 million cells first (4.1 s, 699 MB).
Smaller workbooks skip the count. `LoadOds` counts whenever `MaxCells` is set, because repeat counts let a few
kilobytes of .ods stand for millions of cells, and the .xls reader counts by walking its record headers. Only cells
the load certainly keeps are counted, so the count never refuses a file the load would accept.

Styles, the theme, drawings, charts and the sheet extras kept as elements (views, conditional formats, data
validations, extensions) are built into XML trees, where an element takes about 64 bytes and an attribute about 80.
`MaxElements` (2,000,000) and `MaxAttributes` (4,000,000, namespace declarations included) bound them for the whole
load, as Chuvadi.Docs' and Chuvadi.Slides' options of the same names do. The sheet data and shared strings are read
in one pass and are not counted: `MaxCells` and the size limits bound them.

One start tag is a case of its own: the runtime XML reader holds every attribute of a tag before anyone can count
them, so a single tag with 3,000,000 attributes cost about 1 GB. `MaxAttributesPerElement` (1,000, the family's
default; real files have a few dozen at most) is counted on the raw text of every part, the sheets and shared strings
included, by Chuvadi's shared reader before the tag reaches the XML reader: that file is now refused after under
1 MB. With it on, a part whose XML declaration names an encoding other than UTF-8 or UTF-16 is refused too, as the
package format requires. Counting costs a little time on large sheets (about 8 % on a million cells); null turns it
off.

## 26.3 Macros

`reader.HasMacros` and `wb.HasMacros` report a VBA project or Excel 4.0 macro sheets. Macros are never run, and
saving a loaded workbook writes a macro-free `.xlsx`.

## 26.4 Formulas, drawings and evaluation

Since 2.2.1 nothing nested in a file can overflow the stack, which would end the process without any `catch` being
able to stop it.

- **Formulas** (conditional formats, and through them Chuvadi.Layout) may nest 256 levels: brackets, function calls
  and `+`/`-` signs count together, and so do `%` signs. A deeper rule is "not evaluated", as an unsupported function
  is. Excel itself allows 64 nested functions, so no formula Excel writes comes near the limit. Long flat chains
  such as `1+1+1…` or `A1&B1&C1…` do not nest and have no limit.
- **Shape groups** in a drawing may nest 256 levels; a deeper drawing is `XlsxFormatException`.
- **Deep XML.** The parts the reader keeps as element trees (styles, the theme, drawings, charts, and the sheet's
  extension XML) may nest 1,000 levels; deeper is malformed XML, reported as `XlsxFormatException` or, for an
  optional part with `StrictXml` off, skipped. (.NET builds such trees in time that grows with the square of the
  depth: before 2.2.1, 100,000 levels took about two minutes per part.) Real files nest a few dozen levels. Sheet
  data, shared strings and comments are read in one pass, at any depth.
- **Small stacks.** Thread-pool, Windows and Android threads can have 256 KB of stack or less, which holds fewer than
  256 levels. When the stack runs low, the work continues on a fresh 1 MB thread while the calling thread waits, as
  .NET's own Regex parser does; this happens only for input nested far deeper than real files. Where no thread can be
  started (WebAssembly), a rule that does not fit is "not evaluated".
- **Wildcards.** SEARCH and the COUNTIF/SUMIF/AVERAGEIF criteria match `?`, `*` and `~` with a matcher that takes at
  most text length × pattern length steps. (Before 2.2.1 a regex was used, and `"*a*a*a*a*b"` over 300 letters ran
  for minutes.) The results are the same as before.
- **Evaluation budget.** Even simple rules can ask for a lot of work: `COUNTIF($A:$A,A1)` on every cell of a million
  rows is 10¹² cell reads. `ConditionalFormatOptions.MaxCellsVisited` (default 100 million cell reads and formula
  steps per evaluator) bounds it; past it, the rest of the rules are "not evaluated". `ConditionalFormatOptions.CancellationToken`
  stops evaluation with `OperationCanceledException`. See 21.2.
- **Text length** (2.3.0). Text built by `&` is capped at 32,767 characters, Excel's limit per cell: a longer result is
  `#VALUE!`, as in Excel, and the text built counts against the budget. A rule that joined a 30,000-character cell to
  itself 2,000 times took 36 s and 1.3 GB before; it now takes milliseconds.

# 27 Errors

## 27.1 What the readers throw

| Exception | When |
|---|---|
| `XlsxFormatException` | The file is malformed: not a zip or a damaged zip, malformed XML in any part, a missing required part (the workbook part or a worksheet part, declared or not), a damaged relationship entry, a truncated part, a text cell whose shared-string reference does not exist, or, with a password given, a damaged encrypted container or a failed integrity check. Since 2.2.1 also a package
whose main part is not a workbook (a .docx or .pptx, which loaded as a workbook with no sheets before), two sheets with
the same name or an empty one, shape groups nested deeper than 256 levels (26.4), and a damaged value in an encrypted
file's header (before, `FormatException`); since 2.3.0 a sheet name a worksheet can't have (over 31 characters, a
leading or trailing `'`, or one of `: \ / ? * [ ]`), which loaded and then failed at `SaveTo` before. Since 2.0.5 also an old binary file, such as an Excel 97-2003 .xls, or another compound file that is not an encrypted xlsx: the message names the old format, for example "This is an Excel 97-2003 binary file (.xls), not an Office Open XML package, and it is not encrypted." (before 2.0.5 it asked for a password). `InnerException` holds the original error, when there is one. |
| `XlsxPasswordRequiredException` | The file is encrypted and no password was given, or the password is wrong. |
| `OdsFormatException`, `CsvFormatException` | 2.3.0: the .ods or CSV equivalents of `XlsxFormatException` (chapters 34 and 35). A password-protected .ods is an `OdsFormatException` that says so. |
| `OdsLimitExceededException`, `CsvLimitExceededException` | 2.3.0: a read limit of those readers; `LimitName`, `Limit`, `Actual` as for xlsx. |
| `XlsxLimitExceededException` (an `IOException`) | A read limit was exceeded: `MaxRowsPerSheet`, `MaxTotalUncompressedBytes`, `MaxCompressionRatio`, `MaxPackageEntries`, `MaxSpinCount`, `MaxCells` (2.2.1), and since 2.3.0 `MaxPartBytes`, `MaxElements` and `MaxAttributes`. The message names the option, the value found, the limit and how to raise it (26.2). `LimitName`, `Limit` and `Actual` say which. Since 2.1.0 a second constructor also takes an inner exception, for code that rethrows a limit with its cause, as Chuvadi.Docs' `DocxLimitExceededException` does. |
| `OperationCanceledException` | The `CancellationToken` was cancelled. |
| `ArgumentException`, `ArgumentNullException`, `KeyNotFoundException`, `InvalidCastException`, `InvalidOperationException` | Caller mistakes: a bad argument, no sheet with that name, a typed getter on a value of another type, a call in the wrong state. |
| I/O exceptions (`FileNotFoundException`, `UnauthorizedAccessException`, ...) | Opening a path failed. |

Since 2.3.0 every format's errors share two base types, so one `catch` covers them all:
`SpreadsheetFormatException` (an `Exception`) is the base of `XlsxFormatException`, `OdsFormatException` and
`CsvFormatException`; `SpreadsheetLimitExceededException` (an `IOException`, with `LimitName`, `Limit`, `Actual`) is the
base of the three limit types. Code written for 2.2.1 keeps working unchanged.

This applies to `XlsxReader.Open`, `Workbook.Load`, row enumeration, `ReadLayout`, `ReadDrawings`,
`ReadComments`, `ReadHeaderFooterPictures`, `ReadChartSheet`, `GetImageBytes` and the `ReadXlsx` extensions. With
`StrictXml` off (the default), a malformed theme or chart part is skipped rather than reported.

```csharp
File.WriteAllText("not-a-workbook.xlsx", "plain text, not a zip");
try
{
    Workbook.Load("not-a-workbook.xlsx");
}
catch (XlsxFormatException ex)
{
    Console.WriteLine($"{ex.GetType().Name}, inner {ex.InnerException?.GetType().Name}");
}
```

## 27.2 Writers

The writers throw `ArgumentException` and its relatives for invalid input, such as an empty password (since 2.2.1
also from `Workbook.SaveTo(…, EncryptionOptions)`, before anything is written) or a page setting out of range, and `InvalidOperationException` for a call in the wrong state, such as `AutoFitColumns` after
rows were written, or a save with no visible sheet or with a hidden active sheet.

# 28 Performance

## 28.1 Measured numbers

Measured with the library's own `perf` group, which generates a 10 MB workbook (3 sheets × 52,000 rows × 12
columns: ids, dates, styled money, repeated categories, status, sparse remarks; 1.75 million cells) and reads it
from memory:

| Measure | 2 cores, Windows | 2 cores, Linux |
|---|---|---|
| `Workbook.Load`, warm median | 1.2 s | 1.4 to 1.8 s |
| `XlsxReader`, every cell, warm median | 0.5 s | 0.5 to 0.7 s |
| Memory kept by the loaded model | 127 bytes per cell (213 MB) | the same |
| Peak working set of `Workbook.Load` | not measured | about 0.66 GB |
| Saving 50,000 hyperlinks | 0.4 s | 0.2 to 0.4 s |

The first load in a process is slower, by roughly a second, because of JIT compilation; a ReadyToRun build of
the application shortens it. Run the group yourself:

```powershell
dotnet run -c Release --project samples\Chuvadi.Sheets.ManualTests -- perf
```

## 28.2 Choosing for speed and memory

- **Writing many rows:** `XlsxWriter`. Memory is flat; the cost is one temporary file per sheet.
- **Reading many rows:** `XlsxReader`. One reused buffer per row, about 250 MB peak for 1.75 million cells, no
  model built.
- **Display text** costs a little on top of reading values (about 0.3 s for 1.75 million cells).
- **`Workbook.Load`** holds every populated cell; use it when you need the whole model.
- **Repeated strings** are written once through the shared strings table; `UseInlineStrings` trades file size for a
  simpler save.
- **Open from memory** when the file arrived over the network: on Windows, antivirus scans files on open, and an
  encrypted file's scan can take seconds (chapter 25).

# 29 Threads and platforms

## 29.1 Threads

No public type is thread-safe for concurrent use. Use each instance from one thread at a time; separate instances
are independent.

| Operation | Guarantee |
|---|---|
| Two threads writing to the same `XlsxWriter`, or to different `SheetWriter`s of it | Not supported: sheet writers share the parent's state |
| Two threads each with their own `XlsxWriter` or `XlsxReader` | Safe |
| Two threads enumerating sheets of the same `XlsxReader` | Not supported |
| Two threads each with their own `XlsxReader` over the same file | Safe: each opens its own stream |
| Sharing a `CellStyle` between threads | Safe: it is an immutable value |
| `NumberFormatter` | Safe: parsed format codes are cached thread-safely |

Since 2.2.1, evaluating a formula or reading a drawing nested far deeper than real files may continue on a fresh
1 MB thread while your thread waits (26.4). The work stays sequential, your thread's culture is used, and no other
code of yours runs on that thread.

The asynchronous methods (`WriteRowAsync`, `SaveAsync`, `DisposeAsync`) make I/O non-blocking but add no
concurrency: one call at a time per writer. For a pipeline, feed one writer from a queue:

```csharp
async Task ExportAsync(IAsyncEnumerable<(int Id, string Name)> source, string path)
{
    await using var writer = XlsxWriter.Create(path);
    await using (var sheet = writer.AddSheet("Data"))
    {
        await sheet.WriteHeaderAsync("Id", "Name");
        await foreach (var (id, name) in source)
            await sheet.WriteRowAsync(id, name);
    }
    await writer.SaveAsync();
}
```

## 29.2 Platforms

Chuvadi.Sheets is one managed DLL with no native code, no font files and no NuGet dependencies, so it runs wherever
.NET 10 runs: Windows, Linux, macOS (CI runs the test suites on all three), Android and iOS through
.NET, containers and servers.

- **State:** static state (the format-code cache, the font metrics) is safe from any thread. Instances are one per
  thread, or one per request on a server (section 29.1).
- **Folders:** a path save writes beside its target, and every save spools to the temp folder unless
  `TempStorage.Memory` is set (section 7.6). With `TempStorage.Memory` and a stream, a save needs no writable folder
  at all. Reading never writes a file.
- **Globalization:** builds with `InvariantGlobalization` work. Display text then uses the invariant culture unless a
  `DisplayCulture` is given (chapter 19).
- **Trimming and NativeAOT (since 2.1.0):** the package is marked `IsTrimmable` and `IsAotCompatible`, and the build
  runs the trim and AOT analyzers with warnings as errors. The typed APIs (`ToXlsx<T>`, `XlsxExport.AddSheet<T>`,
  `XlsxExportConfig<T>`, `ReadXlsx<T>`) carry `[DynamicallyAccessedMembers(PublicProperties)]` on `T`, so a trimmed or
  AOT app keeps the properties they read and write. Before 2.1.0, under NativeAOT, `ToXlsx<T>` wrote empty cells and
  `ReadXlsx<T>` returned empty properties. A generic method of yours that passes its own `T` on to these needs the
  same attribute; the analyzer says so (IL2091).
- **Encrypted reads** decrypt the package into memory, so memory grows with the file size times the number of files
  open at once; `MaxTotalUncompressedBytes` bounds it (chapter 26).
- **Android, run on a phone:** the 2.1.0 package, in a Release (trimmed, AOT-compiled) app on a Samsung Galaxy M51
  with Android 12, passed all 12 checks (16 November 2026): file and stream round trips, both `TempStorage` modes,
  encrypted save and read, the streaming reader, `ToXlsx<T>` and `ReadXlsx<T>`, `ReadXlsxSheet(Stream)`, cancellation
  (a cancel at 100 ms stopped a 10.9 s key derivation after 138 ms) and `ForUntrustedInput`. A path in the app's own
  folder and a temp folder in its cache both work; content URIs are read and written as streams.

# 30 The zip API (obsolete)

`Chuvadi.Sheets.Zip` (`ZipWriter`, `ZipReader`, `ZipEntryInfo`, `ZipExtractionLimits` and the zip extension
methods) is obsolete since 2.0.0, and `ZipFormatException` since 2.0.1. Using it produces warning CS0618:

> Chuvadi.Sheets.Zip is obsolete and will be removed in the next major version. Use the Chuvadi.Zip package
> (namespace Chuvadi.Zip) instead.

It still works exactly as in 1.x, with its own `ZipFormatException`. New code should use Chuvadi.Zip, which is a separate package with
its own guide (`docs/Chuvadi.Zip/GUIDE.md`). Zip password protection is not provided by either: classic ZipCrypto is
broken and AES zip is not in the base class library. To protect a spreadsheet, encrypt the workbook (chapter 25).

# 31 Options reference

## 31.1 `XlsxReaderOptions`

| Property | Default | Meaning |
|---|---|---|
| `TreatFirstRowAsHeaders` | `true` | Streaming reader: row 1 is headers, not data, and names the columns |
| `AutoDetectDates` | `true` | Numbers with a date or time format are returned as `DateTime` |
| `StrictXml` | `false` | Throw on malformed XML in optional parts (themes, charts) instead of skipping them |
| `IncludeStyledEmptyCells` | `false` | `Workbook.Load`: load empty cells that carry a style |
| `LoadImageData` | `true` | `Workbook.Load`: read picture bytes into memory |
| `DisplayCulture` | `null` (invariant, as Excel en-US) | Culture for display text |
| `MaxPartBytes` | 256 MB (2.2.1; `null` before) | Decompressed bytes per part |
| `MaxTotalUncompressedBytes` | 1 GB (2.2.1; `null` before) | Decompressed bytes for the package; also the size of an encrypted file |
| `MaxCompressionRatio` | 500 (2.2.1; `null` before) | Per entry larger than 1 MB |
| `MaxPackageEntries` | 20,000 (2.2.1; `null` before) | Zip entries |
| `MaxRowsPerSheet` | 1,048,576 (2.2.1; `null` before) | Rows read per sheet |
| `MaxSpinCount` | `500,000` | Key-derivation iterations accepted from an encrypted file |
| `MaxCells` | 4,000,000 (new in 2.2.1) | Cells `Workbook.Load` keeps for the whole workbook; not the streaming reader |
| `CancellationToken` | none | Cancels opening, decryption and row reading |
| `ForUntrustedInput()` | — | The defaults (since 2.2.1): 256 MB per part, 1 GB total, 500:1, 20,000 entries, 1,048,576 rows, 500,000 spins, 4,000,000 cells |
| `ForTrustedInput()` | — | 2.2.1: every limit off (`null`), for files you trust |

## 31.2 `XlsxWriterOptions`

| Property | Default | Meaning |
|---|---|---|
| `UseInlineStrings` | `false` | Write strings in their cells instead of a shared strings table |
| `TempDirectory` | `Path.GetTempPath()` | Where the temporary files go (section 7.6) |
| `TempStorage` | `TempStorage.File` | `Memory` keeps the working copies in memory: no file in the temp folder (section 7.6, 2.1.0) |
| `Encryption` | `null` | `EncryptionOptions` for a password-encrypted file |
| `DefaultDateFormat` | `yyyy-mm-dd` | Dates without a time and no style |
| `DefaultDateTimeFormat` | `yyyy-mm-dd hh:mm:ss` | Dates with a time and no style |
| `DefaultTimeFormat` | `hh:mm:ss` | Time-only values with no style: `TimeOnly`, and dates on 30 Dec 1899 (2.3.0) |
| `DefaultTimeSpanFormat` | `[h]:mm:ss` | `TimeSpan` values with no style |
| `FullCalculationOnLoad` | `false` | Tell Excel to recalculate every formula on open |

## 31.3 Other options

| Type | Properties |
|---|---|
| `EncryptionOptions` | `Password` (required), `SpinCount` (100,000) |
| `AutoFitOptions` | `MinWidth`, `MaxWidth`, `MaxRowsToMeasure`, `ExtraWidth`, `AllowForFilterButton`, `Columns`, `Format` |
| `NumberFormatOptions` | `Culture`, `Date1904` |
| `ConditionalFormatOptions` | `Today`, `Date1904`, `MaxCellsVisited` (100,000,000; 2.2.1), `CancellationToken` (2.2.1) |
| `SheetProtectionOptions` | `AllowSelectLockedCells`, `AllowSelectUnlockedCells`, `AllowFormatCells`, `AllowFormatColumns`, `AllowFormatRows`, `AllowInsertColumns`, `AllowInsertRows`, `AllowInsertHyperlinks`, `AllowDeleteColumns`, `AllowDeleteRows`, `AllowSort`, `AllowAutoFilter`, `AllowPivotTables`, `AllowEditObjects`, `AllowEditScenarios` |
| `PageSetup` | Chapter 13 |
| `SheetView` | Chapter 12 |
| `CsvReaderOptions` | 2.3.0, section 34.2 |
| `CsvWriterOptions` | 2.3.0, section 34.3 |

# 32 Public API map

All types are in `Chuvadi.Sheets.Model`, except the CSV types (2.3.0), which are in `Chuvadi.Sheets.Csv`.

| Area | Types |
|---|---|
| Model | `Workbook`, `Sheet`, `Cell`, `Range`, `Row`, `Column`, `RowIndexer`, `ColumnIndexer`, `ColumnRange`, `SheetFormat`, `DefinedName`, `DefinedNameCollection`, `LoadWarning`, `LoadWarningKind`, `CellReference` (2.1.0) |
| Streaming write | `XlsxWriter`, `SheetWriter`, `RowBuilder`, `RowFormat`, `ColumnFormat`, `XlsxWriterOptions`, `TempStorage` (2.1.0) |
| One-line export | `XlsxExtensions`, `XlsxExport`, `XlsxExportConfig<T>`, `DataTableExportConfig`, `ExportConfigBase`, `ColumnAttribute`, `ColumnStyleAttribute`, `ColumnIgnoreAttribute`, `TableStyle` |
| Streaming read | `XlsxReader`, `SheetReader`, `RowReader`, `SheetInfo`, `SheetLayoutInfo`, `DefinedNameInfo`, `SheetVisibility`, `XlsxReaderOptions`, `XlsxReadExtensions` |
| Styles | `CellStyle`, `CellStyleBuilder`, `Border`, `BorderStyle`, `HorizontalAlign`, `VerticalAlign`, `UnderlineStyle`, `FontVerticalAlign`, `FontScheme`, `FillPattern`, `GradientFill`, `GradientStop`, `GradientType`, `ReadingOrder` |
| Style table (read) | `CellStyleTable`, `CellFormatEntry`, `FontEntry`, `FillEntry`, `BorderEntry`, `BorderEdge`, `AlignmentInfo`, `ProtectionInfo`, `NamedCellStyle`, `DifferentialFormat`, `ThemeInfo`, `ThemeFontScheme`, `ColorRef`, `ColorKind` |
| Display | `NumberFormatter` (`FromSerial` since 2.3.0), `NumberFormatOptions`, `FormattedValue` |
| Formulas | `CellFormula`, `FormulaKind` |
| Rich text, links, comments | `RichText`, `RichTextRun`, `RichTextFont`, `Hyperlink`, `CellComment`, `CommentAnchor` |
| Views and printing | `SheetView`, `SheetPane`, `SheetSelection`, `PaneState`, `PaneKind`, `SheetViewMode`, `PageSetup`, `PageMargins`, `PageBreak`, `PaperSizeInfo`, `PageOrientation`, `PageOrder`, `PrintCellComments`, `PrintErrors`, `HeaderFooterText` |
| Validation | `DataValidation`, `DataValidationType`, `DataValidationErrorStyle`, `ComparisonOp` |
| Conditional formatting | `ConditionalFormat` (with `ColorScale`, `DataBar`), `ConditionalFormatRule`, `ConditionalRule`, `ConditionalRuleType`, `ConditionalFormatting`, `ConditionalValue`, `ConditionalValueType`, `ConditionalTimePeriod`, `ColorScaleInfo`, `DataBarInfo`, `DataBarAxisPosition`, `DataBarDirection`, `IconSetInfo`, `DifferentialStyle` |
| Evaluation | `ConditionalFormatEvaluator`, `ConditionalFormatOptions`, `ConditionalFormatResult`, `DataBarResult`, `IconResult`, `ICellValueSource`, `SheetValueSource` |
| Drawings and charts (read) | `DrawingObject`, `DrawingKind`, `DrawingAnchor`, `DrawingAnchorType`, `DrawingEditAs`, `DrawingPoint`, `PictureCrop`, `Emu`, `ChartInfo`, `ChartPlot`, `ChartSeries`, `ChartDataReference`, `ChartType`, `ChartSheet`, `HeaderFooterPicture`, `HeaderFooterSection`, `HeaderFooterPart`, `HeaderFooterPageKind` |
| Auto-fit | `AutoFitOptions` |
| Protection and encryption | `SheetProtectionOptions`, `EncryptionOptions` |
| Exceptions | `SpreadsheetFormatException`, `SpreadsheetLimitExceededException` (2.3.0), `XlsxFormatException`, `XlsxPasswordRequiredException`, `XlsxLimitExceededException`, `OdsFormatException`, `OdsLimitExceededException` (2.3.0) |
| .xls (Chuvadi.Sheets.Legacy 0.1.0, namespace `Chuvadi.Sheets.Legacy`) | `LegacyWorkbook`, `XlsFormatException`, `XlsLimitExceededException` |
| CSV (2.3.0, `Chuvadi.Sheets.Csv`) | `CsvReader`, `CsvRow`, `CsvReaderOptions`, `CsvQuoteMode`, `CsvIrregularity`, `CsvIrregularityKind`, `CsvWriter`, `CsvWriterOptions`, `CsvValueMode`, `FormulaLikeText`, `CsvWriteReport`, `CsvCellRef`, `CsvExtensions`, `CsvFormatException`, `CsvLimitExceededException` |

Every public member has XML documentation, shipped in the package as `Chuvadi.Sheets.xml`, so IntelliSense shows
the details this guide leaves out.

# 33 Troubleshooting

**Excel shows a number instead of a date.** The cell was written as a number. Write a `DateTime` or `DateOnly` (they
get `DefaultDateFormat`), or give the cell a style with a date format.

**`InvalidOperationException: Cell 'X' is null or missing.`** A typed getter met an empty cell. Use `TryGet<T>`, or
check `row[col] is null` first.

**A header name finds nothing.** With `TreatFirstRowAsHeaders`, names come from row 1, matched
case-insensitively. An unknown name reads like an empty cell: `row["Nmae"]` is `null`, and `GetString("Nmae")`
throws the `InvalidOperationException` above. Check the header text, or switch headers off and use indexes.

**Formulas show no value in a viewer.** The library does not calculate. Write the result as the cached value, or
set `FullCalculationOnLoad` so Excel recalculates on open.

**A style is lost on load and save.** Some properties are read but not written (chapter 20).

**`XlsxFormatException` on a file Excel opens.** Look at `InnerException`: it holds the parser's error. With
`StrictXml` off, optional parts such as themes and charts are skipped, but a broken worksheet, shared strings table
or relationship is reported. Please report a file Excel opens and the library refuses.

**`XlsxPasswordRequiredException` on a file without a password.** The file is encrypted. Excel encrypts some
files with its built-in password `VelvetSweatshop` and opens them without asking; try that password, or ask the
sender for the real one.

**Opening an encrypted file is slow on Windows the first time.** Antivirus scans it by trying Excel's default
password at the file's spin count (chapter 25). Open from memory, or expect it once per file.

**The streamed file is missing, or still the old file.** Call `writer.Save()` before disposing the writer: a path
save creates or replaces the file only when `Save` succeeds.

**A `.<name>.<8 hex digits>.tmp` file next to the output.** A path save was interrupted, for example the process
was killed during `Save`. It is incomplete; delete it.

**An encrypted file from an earlier version will not open.** Before 2.0.1, encrypted files larger than about 7 MB
were written incorrectly (chapter 25). Save them again with 2.0.1.

**`AutoFitColumns must be called before the first row is written.`** On the streaming writer, call it before
`WriteHeader` and `WriteRow`.

**A `MemoryStream` throws after `SaveTo` (2.0.0 and earlier).** Those versions closed the stream after an
unencrypted save; take the bytes with `ToArray()`, or update to 2.0.1, which leaves it open (section 6.4).

# 34 CSV and TSV

Since 2.3.0, `Chuvadi.Sheets.Csv` reads and writes comma- and tab-separated files. Two rules hold throughout:

- **Data is never changed.** The reader returns every field as the text written in the file: nothing is trimmed,
  turned into a number or a date, or evaluated, so `007`, `1/2` and `=SUM(A1)` stay exactly that. The writer writes
  every value exactly, and text that a spreadsheet app might run as a formula is written as it is and reported.
- **Values, never formulas.** A sheet cell holding a formula is written as its saved result; the formula itself is
  never written and nothing is evaluated.

For a file meant to be opened in Excel, export .xlsx instead (chapter 11): there, text always stays text.

## 34.1 Reading

`CsvReader` streams one record at a time, in one pass, in linear time. It follows RFC 4180 (quoted fields may hold
the delimiter, quotes written twice, and line breaks) and reads the cases RFC 4180 doesn't allow the way Excel does
(section 34.2).

```csharp
File.WriteAllText("ward.csv", "Name,Ward,Bill\r\nAsha Demo,3,1500.75\r\n\"Ravi, Sample\",5,007\r\n");
using (var csv = CsvReader.Open("ward.csv", new CsvReaderOptions { HasHeaderRow = true }))
{
    Console.WriteLine(string.Join(" | ", csv.HeaderNames!));   // Name | Ward | Bill
    foreach (var row in csv.Rows)
        Console.WriteLine($"line {row.LineNumber}: {row[0]} / {row[2]}");   // ... Ravi, Sample / 007
}
```

What the reader finds out for itself, and reports:

| Property | Meaning |
|---|---|
| `Delimiter` | Given in the options; else from Excel's `sep=;` first line; else TAB for a path ending in .tsv or .tab; else the first of comma, TAB, semicolon and bar that splits the first records into the same number of fields (comma when none does). A semicolon file saved by Excel in Germany is read correctly with no setting. |
| `Encoding`, `HadByteOrderMark` | A byte-order mark decides (UTF-8, UTF-16 LE or BE, UTF-32 LE or BE); else UTF-8 when the first 64 KB are valid UTF-8; else `FallbackEncoding`, Windows-1252 by default (what Excel's "CSV (Comma delimited)" writes on Western Windows). |
| `InvalidBytes` | Bytes that could not be decoded; each bad sequence became U+FFFD. Zero for a clean file. |
| `Irregularities`, `IrregularityCount` | Where a broken quote was read leniently (section 34.2). |
| `HeaderNames` | The first record's fields, with `HasHeaderRow`. |

Records keep their own length: a short record is not padded. An empty line is one empty field. A final line break
adds no record. `CsvRow.LineNumber` is the line the record starts on (a quoted field can span lines).

`Workbook.LoadCsv` loads a whole file as a one-sheet workbook, every non-empty field a text cell holding the field
as written, so it can be shown, edited or saved as xlsx:

```csharp
var book = Workbook.LoadCsv("ward.csv");
var sheet = book.Sheets[0];
Console.WriteLine($"{sheet.Name}: {sheet.Cell("C3").Value}");   // ward: 007 (text)
book.SaveTo("ward.xlsx");
```

## 34.2 Reader options and limits

| `CsvReaderOptions` | Default | Meaning |
|---|---|---|
| `Delimiter` | `null` (detect) | The field separator |
| `Quote` | `"` | The quote character |
| `HasHeaderRow` | `false` | The first record is the header (`HeaderNames`), not data; `LoadCsv` ignores it |
| `HonourSepLine` | `true` | A first line `sep=X` sets the delimiter and is not data |
| `Encoding` | `null` (detect) | The text encoding |
| `FallbackEncoding` | Windows-1252 | Used when there is no mark and the start is not valid UTF-8 |
| `QuoteMode` | `Lenient` | `Lenient` reads broken quotes as Excel does and records each; `Strict` throws `CsvFormatException` with the line |
| `MaxInputBytes` | 256 MB | Bytes read |
| `MaxRows` | 1,048,576 | Records, the header included |
| `MaxColumns` | 16,384 | Fields in one record |
| `MaxFieldLength` | 32,767 | Characters in one field (Excel's cell limit); also stops a quote left open from swallowing a large file |
| `MaxCells` | 4,000,000 | Cells `LoadCsv` builds |
| `CancellationToken` | none | Checked every record and every 16,384 characters |
| `ForTrustedInput()` | — | Every limit off |

The lenient readings, each listed in `Irregularities` with its line and field:

| Input | Read as | Kind |
|---|---|---|
| `"ab"cd` | `abcd` | `TextAfterClosingQuote` |
| `ab"cd` | `ab"cd` | `QuoteInUnquotedField` |
| `"open` to the end of the file | the rest of the file | `UnclosedQuote` |

A quote after leading spaces (` "a"`) is an ordinary character, as in Excel. `LoadCsv` refuses (with
`CsvFormatException`) a file with more records or fields than a worksheet holds, even with the limits off.

## 34.3 Writing

```csharp
using (var w = CsvWriter.Create("bills.csv"))
{
    w.WriteRow("Name", "Ward", "Bill", "Admitted", "Note");
    w.WriteRow("Asha Demo", 3, 1500.75, new DateTime(2026, 3, 15), "paid, in full");
    w.WriteRow("Ravi Sample", 5, 0.1 + 0.2, new DateTime(2026, 3, 15, 14, 30, 5), "=HYPERLINK(\"x\")");
    var report = w.Save();
    Console.WriteLine($"{report.RowsWritten} rows, {report.FormulaLikeCount} formula-like cell(s)");   // 3 rows, 1 ...
    foreach (var c in report.FormulaLikeCells) Console.WriteLine($"row {c.Row}, column {c.Column}: {c.Text}");
}
Console.Write(File.ReadAllText("bills.csv"));
// Name,Ward,Bill,Admitted,Note
// Asha Demo,3,1500.75,2026-03-15,"paid, in full"
// Ravi Sample,5,0.30000000000000004,2026-03-15 14:30:05,"=HYPERLINK(""x"")"
```

Raw values (`CsvValueMode.Raw`, the default) are exact and the same in every culture: numbers in the shortest form
that reads back to the same number, never rounded; dates as ISO 8601 (`yyyy-MM-dd`, and `yyyy-MM-dd HH:mm:ss` with
fractions of a second only when there are some); a time-only spreadsheet value as `HH:mm:ss`; booleans as TRUE and
FALSE. `CsvValueMode.Displayed` writes what a spreadsheet shows instead (each cell's number format applied, as
Excel's "Save as CSV" does), which can lose precision: use it only when the shown text is what's wanted.

A field is quoted only when it must be: it holds the delimiter, the quote, CR or LF, or starts or ends with a space
(`QuoteAll` quotes every field). Records end with `\r\n` (`NewLine` can be `\n` or `\r`). The encoding is UTF-8 with
a byte-order mark by default, because Excel needs the mark to read UTF-8 (Tamil, ₹, accents) instead of the system
code page; `WriteByteOrderMark = false` leaves it out. A character the chosen encoding can't hold throws
`ArgumentException` naming the row and column; it is never replaced by `?`.

A path is written to a temporary file beside it and replaced only when `Save` succeeds, as for xlsx; a writer
disposed without `Save`, or a failed row, leaves an existing file untouched. A stream is left open.

| `CsvWriterOptions` | Default | Meaning |
|---|---|---|
| `Delimiter`, `Quote` | `,` and `"` | Can't be CR or LF, or each other |
| `QuoteAll` | `false` | Quote every field |
| `NewLine` | `"\r\n"` | Or `"\n"`, `"\r"` |
| `Encoding`, `WriteByteOrderMark` | UTF-8, `true` | Section above |
| `FormulaLikeText` | `AsWritten` | Or `PrefixApostrophe` (section 34.4) |
| `Values` | `Raw` | Or `Displayed` |
| `Culture` | current culture | Only for `Displayed` |
| `DateFormat`, `DateTimeFormat`, `TimeFormat`, `DateTimeOffsetFormat` | ISO 8601 | Raw dates and times |
| `WriteHeaderRow` | `true` | The `ToCsv` one-liners for a sequence or a DataTable write the column names first |
| `PadRowsToSheetWidth` | `true` | Writing a sheet: pad every row to the widest, as Excel does |

The one-liners mirror `ToXlsx`: `items.ToCsv(path or stream)` (the same columns and `[Column]` headers as
chapter 11), `dataTable.ToCsv(...)` and `sheet.ToCsv(...)`. Each returns the report.

```csharp
var people = new[] { new { Name = "Asha Demo", Ward = 3 }, new { Name = "Ravi Sample", Ward = 5 } };
var r = people.ToCsv("people.csv");
var sheetReport = Workbook.Load("ward.xlsx").Sheets[0].ToCsv("ward-again.csv");
Console.WriteLine($"{r.RowsWritten} and {sheetReport.RowsWritten} rows");   // 3 and 3 rows
```

## 34.4 Text that looks like a formula

Excel, LibreOffice and Google Sheets run a CSV field starting with `=`, `+`, `-` or `@` (and, in some versions, a TAB
or CR) as a formula when the file is opened. A file built from user input can carry `=HYPERLINK(...)` or worse: this
is "CSV injection".

The writer never changes data, so by default it writes such text exactly as it is and lists each one in
`CsvWriteReport.FormulaLikeCells` (the first 1,000, with `FormulaLikeCount` for the total), so the app can warn the
user or choose another format. Numbers are never listed: -5 is a number, `"-5"` is text and is listed. Only text
starting with one of the six characters is listed.

`FormulaLikeText.PrefixApostrophe` writes an apostrophe before such text, OWASP's advice: Excel then shows it as text
and doesn't run it. But the apostrophe stays visible in the cell (`'=SUM(1,2)`), unlike an apostrophe typed into
Excel, and every other program reads it as part of the value. So it changes the data, and it is off by default.

Checked in Excel 2021 (27 Nov 2026), opening each file by double-click:

| Text in the CSV | Default (`AsWritten`) | `PrefixApostrophe` |
|---|---|---|
| `=SUM(1,2)` | **3**: the formula ran | `'=SUM(1,2)` |
| `-not a number` | **#NAME?**: read as a formula | `'-not a number` |
| `+91 98765 43210` | `+91 98765 43210` | `'+91 98765 43210` |
| `@ward-3` | `@ward-3` | `'@ward-3` |

Excel also changes values when it opens any CSV, whatever the writer does: `007` becomes 7, `12345` becomes a number,
and an ISO date becomes a date in the PC's format. The file still holds the exact text. For a file meant for Excel, an
.xlsx export is the better answer: text stays text there, exactly as written.

```csharp
var opts = new CsvWriterOptions { FormulaLikeText = FormulaLikeText.PrefixApostrophe, WriteByteOrderMark = false };
using (var w = CsvWriter.Create("for-excel.csv", opts))
{
    w.WriteRow("=1+1", "plain", -5);
    w.Save();
}
Console.Write(File.ReadAllText("for-excel.csv"));   // '=1+1,plain,-5
```

# 35 OpenDocument spreadsheets (.ods)

Since 2.3.0, `Workbook.LoadOds` reads .ods files (and .ots templates), as LibreOffice, Excel and others save them,
into the same `Workbook` as xlsx, so everything downstream (display text, the renderers, saving as xlsx) works
unchanged.

**Values, never formulas.** Each cell holds the result the file stores: a number (float, percentage, currency), a
date, a time, a boolean, text, or an error's text such as `#DIV/0!`. The formula is not read and nothing is
evaluated, so `Cell.Formula` stays null. `Cell.DisplayText` is the text the file itself shows for the cell
(`1,234.50`, `15-03-2026`, `12.5%`).

```csharp
// Build a small .ods with the xlsx model's own types here; in practice it comes from LibreOffice or Excel.
var odsPath = "ward.ods";
File.WriteAllBytes(odsPath, SampleOds());
var ods = Workbook.LoadOds(odsPath);
var c = ods.Sheets[0].Cell("B1");
Console.WriteLine($"{c.Value} shown as {c.DisplayText}, formula: {c.Formula ?? "none"}");   // 1234.5 shown as 1,234.50, formula: none
ods.SaveTo("ward-from-ods.xlsx");

static byte[] SampleOds()
{
    var ms = new MemoryStream();
    using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
    {
        void Add(string name, string text)
        {
            using var s = zip.CreateEntry(name).Open();
            var b = Encoding.UTF8.GetBytes(text);
            s.Write(b, 0, b.Length);
        }
        Add("mimetype", "application/vnd.oasis.opendocument.spreadsheet");
        Add("content.xml", "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
            + "xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\">"
            + "<office:body><office:spreadsheet><table:table table:name=\"Bills\"><table:table-row>"
            + "<table:table-cell office:value-type=\"string\"><text:p>Asha Demo</text:p></table:table-cell>"
            + "<table:table-cell office:value-type=\"float\" office:value=\"1234.5\" table:formula=\"of:=1000+234.5\"><text:p>1,234.50</text:p></table:table-cell>"
            + "</table:table-row></table:table></office:spreadsheet></office:body></office:document-content>");
    }
    return ms.ToArray();
}
```

What is read, besides the values:

| Read | Not read (this version) |
|---|---|
| Sheet names, hidden sheets | Formulas (by design), and nothing is evaluated |
| The text each cell shows, with ODF's white-space rules (repeated and leading spaces, tabs and line breaks come back exactly) | Fonts, fills, borders and number formats |
| Merged cells; the content of cells under a merge is kept, never dropped | Charts, images, pivot tables |
| Column widths (converted to Excel's character units from the file's lengths), custom row heights, hidden rows and columns | Encrypted (password-protected) files: a clear `OdsFormatException` says so; save without a password first |
| Comments (author and text) and hyperlinks (stored, never followed) | |
| Whether the file holds macros (`HasMacros`); macros are never run | |

The `XlsxReaderOptions` limits apply as for xlsx and are on by default: the zip limits (`MaxPartBytes`,
`MaxTotalUncompressedBytes`, `MaxCompressionRatio`, `MaxPackageEntries`), `MaxCells` and `MaxRowsPerSheet`. An .ods
compresses repeats into one element (`table:number-rows-repeated`, `number-columns-repeated`), so a few bytes can
declare billions of cells: the counts are checked against the limits before anything is expanded, and empty repeats
(LibreOffice writes about a million of them at the end of every sheet) are never expanded at all. Cells beyond Excel's
grid are left out and listed in `LoadWarnings`. A limit throws `OdsLimitExceededException`; a damaged or non-.ods file
throws `OdsFormatException` (an xlsx passed in by mistake gets a hint to use `Workbook.Load`).

# 36 Excel 97-2003 workbooks (.xls)

.xls files are read by a separate, opt-in package, **Chuvadi.Sheets.Legacy** (0.1.0, namespace
`Chuvadi.Sheets.Legacy`), so an app that never sees them doesn't carry the code. It reads BIFF8, the format of Excel
97 to 2003 (and of Excel's "Excel 97-2003 Workbook" save), into the same `Workbook` as xlsx. It depends on
Chuvadi.Sheets 2.3.0 or later and builds the workbook through its public API, plus three internal members that
Chuvadi.Sheets shares with it alone (to record macros and load warnings).

```csharp
// The package reads .xls; anything else gets a message saying what it is.
File.WriteAllText("not-old.xls", "plain text, not a workbook");
Console.WriteLine(Chuvadi.Sheets.Legacy.LegacyWorkbook.IsLegacyWorkbook("not-old.xls"));   // False
try
{
    Chuvadi.Sheets.Legacy.LegacyWorkbook.Load("not-old.xls");
}
catch (SpreadsheetFormatException ex)   // XlsFormatException, under the shared base
{
    Console.WriteLine(ex.GetType().Name);   // XlsFormatException
}
```

With a real file it is one call: `var wb = LegacyWorkbook.Load("old-budget.xls");`, then anything in this guide, for
example `wb.SaveTo("old-budget.xlsx")`. A password-protected file takes its password:
`LegacyWorkbook.Load("locked.xls", "the password")`. The overloads are the same as `Workbook.Load`'s.

**Values, never formulas.** A formula cell holds the result Excel saved with the file (a number, text, boolean or
error text); the formula is not read and nothing is evaluated.

| Read | Not read in 0.1.0 |
|---|---|
| Every cell value; text from the shared-string table, including strings split across records | Formulas (by design) |
| Dates as `DateTime` when the format is a date, in the 1900 or 1904 system (`AutoDetectDates`) | Fonts, fills, borders, alignment |
| Number formats, built-in and custom, so `DisplayText` is what Excel shows | Comments, hyperlinks, pictures, charts, chart sheets |
| Sheet names, hidden and very hidden sheets | Data validation, conditional formats |
| Merged cells, column widths, custom row heights, hidden rows and columns | Excel 5.0/95 (BIFF5) files |
| `HasMacros` for a VBA project or Excel 4.0 macro sheets (never run) | XOR obfuscation, the oldest password scheme |
| Password-protected files, with the password: RC4 and RC4 CryptoAPI, 40 to 128-bit | |

Limits and errors are as for xlsx: the `XlsxReaderOptions` limits apply and are on by default
(`MaxTotalUncompressedBytes` bounds the file, `MaxPartBytes` the workbook stream, `MaxPackageEntries` the compound
file's directory, then `MaxCells`, counted from the record headers before any cell is kept, `MaxRowsPerSheet` and
the `CancellationToken`). The compound file is checked by
Chuvadi's shared hardened reader before any stream is read, and every BIFF record is bounds-checked. A damaged file,
or one of another kind, is `XlsFormatException`: the message names what the file is (an .xlsx or .ods, an encrypted
.xlsx, a Word or PowerPoint file, an Excel 5.0/95 file). A limit is `XlsLimitExceededException`.

**Passwords.** Both schemes Excel 97-2003 files use are read: RC4 (Office 97-2000, and LibreOffice today) and RC4
CryptoAPI (Excel 2002 and later). The password is used exactly as typed, up to 255 characters. A password over 15
characters is tried in full, then cut to its first 15, because LibreOffice keys a long password from its first 15
characters only; so its files open with the password as typed, as in LibreOffice. Excel's built-in
default password, used for some write-protected workbooks, is tried too, so those open without one, as in Excel. A
missing or wrong password is `XlsxPasswordRequiredException`, the same as for an encrypted .xlsx (section 25.2), and a
password given for a file that isn't protected is ignored. XOR obfuscation, the oldest scheme, is
`XlsFormatException` with `IsPasswordProtected` true: open the file in Excel and save it again. These schemes are
weak by today's standards, so to keep a file protected, save it as .xlsx with `EncryptionOptions` (AES).

# 37 About this guide

## 37.1 Source and rendering

The guide's source is `docs/Chuvadi.Sheets/GUIDE.md`. The PDF is rendered from it with Chuvadi's own tools:

- **Chuvadi.Layout.Markup** lays out the Markdown;
- **Chuvadi.Layout.Pdf** writes the PDF, through Chuvadi.Pdf;
- **Chuvadi.Layout.Fonts** supplies Carlito for the text and Liberation Mono for the code, and **Chuvadi.Fonts**
  supplies LiPi Sans for the Tamil name. All are under the SIL Open Font License 1.1.

Chuvadi.Layout.Pdf is not yet part of the solution (it lives in `staging/`), so rendering needs the Chuvadi.Pdf
packages in the local package folder, as for the other staged projects:

```powershell
dotnet run -c Release --project docs\Chuvadi.Sheets\tools\GuideRenderer
```

That writes `docs/Chuvadi.Sheets/Chuvadi-Sheets-Guide-v2.0.pdf`. The run fails if the layout or the PDF writer
reports any warning, such as a missing glyph.

## 37.2 Checked examples

Every C# example in this guide is compiled and run against the library's source before the PDF is published:

```powershell
dotnet run -c Release --project docs\Chuvadi.Sheets\tools\GuideSnippets -- --extract
dotnet run -c Release --project docs\Chuvadi.Sheets\tools\GuideSnippets
```

The first command turns each C# block into a method (blocks that declare types go to file scope); the second runs
them in order in a temporary folder and reports any failure with its line in `GUIDE.md`. Examples that only declare
a local function, such as an upload handler, are compiled but not run.

## 37.3 History

- **2.3.0** (November 2026): updated for Chuvadi.Sheets 2.3.0 (section 4.13): carriage returns and line feeds
  (8.1), every style written (9.2, 20.2), the shared exception bases (27.1), and Part VI: CSV and TSV (34), .ods (35),
  and .xls with the new Chuvadi.Sheets.Legacy package (36).
- **2.2.1** (November 2026): updated for Chuvadi.Sheets 2.2.1 (section 4.12): limits on by default (26.1), nesting
  and wildcards (26.4), control characters (8.1), errors (27.1).
- **2.2.0** (November 2026): updated for Chuvadi.Sheets 2.2.0 (section 4.11): built-in dates 15 to 17 and 22, and
  month abbreviations, per culture as Excel shows them (19.2); the Android run (29.2).
- **2.1.0** (November 2026): updated for Chuvadi.Sheets 2.1.0 (section 4.10): writer options on every save (6.4,
  11.3), `TempStorage` (7.6), widths in pixels and `CellReference` (6.2), the header check and a cancellation
  example (16.1, 16.3), stream reads (18.1), display text (19.2), errors (27.1), platforms, trimming and AOT (29.2).
- **2.0.5** (November 2026): updated for Chuvadi.Sheets 2.0.5 (section 4.9): dates before 1 March 1900 (8.1).
- **2.0.4** (November 2026): updated for Chuvadi.Sheets 2.0.4 (section 4.8): DataTable column names as in Excel
  tables (18.2).
- **2.0.3** (November 2026): updated for Chuvadi.Sheets 2.0.3 (section 4.7): DataTable column names from the header
  row (18.2).
- **2.0.2** (November 2026): updated for Chuvadi.Sheets 2.0.2 (section 4.6): dot segments in relationship targets,
  missing workbook and worksheet parts, unresolvable shared-string references; encrypted-read memory (25.2).
- **2.0.1** (November 2026): updated for Chuvadi.Sheets 2.0.1 (section 4.5): streams left open, safe replace and
  encrypted temporary files, large encrypted files, header-name rules, overlapping column spans.
- **2.0** (November 2026): rebuilt from the library's README and its 2.0.0 API, replacing the 1.0 guide, whose
  source was lost. New: the `Chuvadi.Sheets.Model` namespace, one exception for malformed files, the
  `MaxPartBytes` marker, the obsolete zip API, and everything added from 1.1 to 1.8: reading styles, display text,
  formulas with cached results, page setup, auto-fit, row and column settings, views, conditional format evaluation,
  rich text, hyperlinks, comments, drawings and charts, read limits and cancellation.
- **1.0** (May 2026): the first guide, for Chuvadi.Sheets 1.0.

The library's full change history is in `src/Chuvadi.Sheets/CHANGELOG.md`.

## 37.4 Licence

Chuvadi.Sheets is proprietary. Copyright (c) 2026 Sthraas Intelligence Pvt Ltd. All rights reserved. Use needs a written licence agreement; see `LICENSE`.
Versions released before this change stay under the MIT License. The guide is part of the repository and under the same licence.

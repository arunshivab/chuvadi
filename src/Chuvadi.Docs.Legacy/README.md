# Chuvadi.Docs.Legacy

Reads Word 97–2003 documents (`.doc` and `.dot`, the binary format) into a Chuvadi.Docs `Document`. The document can then be edited, laid out with Chuvadi.Layout, converted with Chuvadi.Docs.Conversion, or saved as `.docx`. It is read-only: there is no `.doc` writer. Pure BCL, and its only dependency is Chuvadi.Docs.

```csharp
using Chuvadi.Docs.Legacy;

var doc = LegacyDocument.Load("letter.doc");
doc.SaveTo("letter.docx");

// With the list of what couldn't be carried over:
var result = LegacyDocument.LoadDetailed("report.doc", password: "secret");
foreach (var w in result.Warnings) Console.WriteLine(w);

// A quick sniff (compound-file signature; .xls, .ppt and .msg share it):
bool maybeDoc = LegacyDocument.IsLegacyDocument(File.ReadAllBytes("x.doc").AsSpan(0, 8));
```

## What is read

- **Text:** the main story, headers and footers (first page, even and odd, per section), footnotes and endnotes (custom marks included), comments with their ranges and authors, and text boxes. Both 8-bit (Windows-1252) and Unicode pieces are read.
- **Character formatting:**
  - bold, italic, underline styles and colours, strike and double strike;
  - caps and small caps, hidden, superscript and subscript, raise and lower;
  - spacing, scaling, fonts for each script, sizes, colours, highlight, shading and languages.
  - Toggles are resolved against the paragraph and character styles, as MS-DOC defines them.
- **Paragraph formatting:** alignment (in a right-to-left paragraph, as Word shows it), indents, spacing, line spacing, tabs and their leaders, borders, shading, and the keep and widow settings.
- **Styles:** paragraph and character styles, with their base and next styles. Built-in styles get Word's English names and Chuvadi.Docs' ids (`Heading1`, `Normal`, …), whatever language the file was saved in.
- **Lists:** list definitions, levels, overrides and restarts.
- **Tables:** widths, merges (horizontal and vertical), borders, shading, header rows, and nested tables.
- **Sections:** page size and orientation, margins, columns, section breaks and page numbering.
- **Fields:** field codes, nested instructions and cached results. Fields are kept as fields, so Word updates them on open.
- **Bookmarks.**
- **Pictures:** inline pictures, and floating ones from the drawing layer (PNG, JPEG, BMP, TIFF, EMF and WMF).
- **Tracked changes:** insertions and deletions with their authors and dates, a deletion of another author's insertion, and the paragraph marks. Revisions keep their character style. A revision the file doesn't date stays undated.
- **Document properties:** title, subject, author, keywords, comments, template, last author, revision, and the created, saved and printed dates. Category, manager, company and hyperlink base come from the second property stream. Strings use each file's own code page.
- **Password-protected files:** RC4 and RC4 CryptoAPI. Word 97–2003 and LibreOffice use only the first 15 characters of an RC4 password, so a longer password is tried in full first and then cut to 15. The file's own check decides either way.

## What is not read

- **Word 6 and Word 95 files** (and older), and **XOR-obfuscated** files (Word 95's protection). Both are refused with a message saying what to do.
- **Formatting changes as revisions:** the current formatting is read; the old formatting is not.
- **A few formatting details** Chuvadi.Docs could hold: character kerning and borders, table cell margins, a paragraph's outline level, and the right-to-left setting itself (only the alignment it changes).
- **Comment dates** (Word 2002 and later keep them in an extra table).
- **Macros** are never run or carried over. OLE objects show their picture only. Form fields keep their field code.
- Anything Chuvadi.Docs has no model for (drawing shapes without a picture or text, for example) is left out, with a line in `Warnings`.

## Errors and limits

| Exception | When |
|---|---|
| `DocxFormatException` | Not a Word 97–2003 document: another format (a `.docx` renamed `.doc` says so and names `Document.Load`), Word 6/95, or damaged. |
| `DocxPasswordRequiredException` | Encrypted, and the password is missing or wrong, or the protection is XOR obfuscation. |
| `DocxLimitExceededException` | A limit in `LegacyDocReaderOptions` was exceeded. It has `LimitName`, `Limit` and `Actual`. |
| `OperationCanceledException` | The `CancellationToken` was cancelled. |

The defaults are safe for untrusted files:

| `LegacyDocReaderOptions` | Default |
|---|---|
| `MaxInputBytes` | 256 MB |
| `MaxCharacters` | 32 M |
| `MaxParagraphs` | 1,000,000 |
| `MaxRuns` | 2,000,000 |
| `MaxPieces` | 1,000,000 |
| `MaxTableNesting` | 64 |
| `MaxPictureBytes` | 64 MB |
| `MaxDirectoryEntries` | 65,536 |

- `ForTrustedInput()` raises them for large files you trust. Any limit can be set to `null` to turn it off.
- `ReadPictures = false` skips pictures.
- `ReadRevisions = false` gives the document with every change accepted.
- The compound file goes through Chuvadi's shared hardened CFB reader: cycles, overlapping chains and out-of-range sectors are refused.
- Decryption happens in memory only. These legacy schemes are weak, so a document that must stay protected should be saved as `.docx` with a password (AES).

## How well it reads

Measured on 339 `.doc` files: LibreOffice's Writer import and export test files, and Apache POI's document test files.
- **Loading:** 310 load and save. The 29 refused are:
  - 13 Word 6/95 files;
  - about 12 fuzzed or damaged files;
  - a `.docx` renamed `.doc`;
  - a Word 2 file;
  - two files whose passwords aren't known.
- **Text:** compared with LibreOffice's reading of the same files, 234 of 309 are identical and 274 are within 5%.
- **Formatting:** 9,058 paragraphs and 17,768 run positions were compared with LibreOffice's `.docx` export of each file. Revisions, strike and vertical position agree everywhere. Bold, italic, size, colour, underline and paragraph settings agree at 97–99%; most of the remaining differences are representation, such as list indents kept in the style.
- **Document properties:** they match an independent reader on every file that loads.
- **Fuzzing:** over a million mutated files found three bugs, all fixed. After the fixes, only the documented exceptions occur, and every document that loads also saves.

## License

Proprietary. Copyright (c) 2026 Sthraas Intelligence Pvt Ltd. All rights reserved. See the LICENSE file in the package.

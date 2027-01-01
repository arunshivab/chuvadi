# Chuvadi

**Pure-BCL document libraries for .NET — zero NuGet dependencies.**

*Chuvadi* (சுவடி) is the Tamil word for a palm-leaf manuscript bundle — documents, preserved carefully. This monorepo is a family of independent NuGet packages that read and write document formats using nothing but the .NET Base Class Library: a supply chain you can audit in one sitting.

| Package | Formats | Status |
|---|---|---|
| **[Chuvadi.Sheets](src/Chuvadi.Sheets/README.md)** | xlsx (read/write/encrypt), CSV/TSV, .ods read, zip | v2.3.0 |
| **[Chuvadi.Sheets.Legacy](src/Chuvadi.Sheets.Legacy/README.md)** | Excel 97–2003 workbooks (.xls, BIFF8) read into the Sheets model, values only, encrypted files too (opt-in; needs Chuvadi.Sheets) | v0.1.0 |
| **[Chuvadi.Docs](src/Chuvadi.Docs/README.md)** | docx (read/write/encrypt/templates), .odt read | v2.5.0 |
| **[Chuvadi.Docs.Conversion](src/Chuvadi.Docs.Conversion/README.md)** | Docs to and from plain text, Markdown (CommonMark + GFM) and HTML, plus a self-contained HTML preview (over Chuvadi.Markup; released with Docs) | v2.5.0 |
| **[Chuvadi.Docs.Legacy](src/Chuvadi.Docs.Legacy/README.md)** | Word 97–2003 documents (.doc, .dot) read into the Docs model, read-only (needs Chuvadi.Docs) | v0.1.0 |
| **[Chuvadi.Slides](src/Chuvadi.Slides/README.md)** | pptx (also ppsx, potx, macro-enabled files, never running macros) and odp, read-only, into one render-ready slide model; released with Slides.Legacy | v1.0.0 |
| **[Chuvadi.Slides.Legacy](src/Chuvadi.Slides.Legacy/README.md)** | PowerPoint 97–2003 presentations (.ppt, .pps, .pot) read into the Slides model (opt-in; released with Slides) | v1.0.0 |
| **[Chuvadi.Mail.Mapi](src/Chuvadi.Mail.Mapi/README.md)** | Outlook item files (.msg, .oft) and TNEF (winmail.dat), read-only: properties, recipients, bodies (compressed RTF too), attachments, nested messages | v0.1.0 |
| **[Chuvadi.Pim](src/Chuvadi.Pim/README.md)** | vCard 2.1/3.0/4.0 read and write, iCalendar read with time zones and bounded recurrence, iTIP replies | v0.1.0 |
| **[Chuvadi.Structured](src/Chuvadi.Structured/README.md)** | safe readers for untrusted XML and JSON (no DTDs, limits on by default, gzip and zip input), DMARC aggregate and SMTP TLS reports (over Chuvadi.Zip) | v0.1.0 |
| **[Chuvadi.Fonts](src/Chuvadi.Fonts/README.md)** | the LiPi Sans fonts (Latin and nine Indic scripts) as static TrueType files | v1.2.0 |
| **[Chuvadi.Fonts.Liberation](src/Chuvadi.Fonts.Liberation/README.md)** | the twelve Liberation 2.1.5 fonts (Sans, Serif, Mono; metric-compatible with Arial, Times New Roman and Courier New) as static TrueType files | v1.0.0 |
| **[Chuvadi.OpenType](src/Chuvadi.OpenType/README.md)** | reads OpenType and TrueType fonts: tables, collections, cmap, metrics, glyph bounds, names | v0.1.0 |
| **[Chuvadi.Text.Shaping](src/Chuvadi.Text.Shaping/README.md)** | OpenType text shaping for Indic scripts and Latin, with its own Unicode tables (over Chuvadi.OpenType) | v0.1.0 (in progress) |
| **[Chuvadi.Layout](src/Chuvadi.Layout/README.md)** | page layout engine: flow and grid pages, plain text, display list, SVG | v0.3.2 (preview) |
| **[Chuvadi.Layout.Docs](src/Chuvadi.Layout.Docs/README.md)** | Word documents (docx) laid out through Chuvadi.Docs | v0.3.1 (preview) |
| **[Chuvadi.Layout.Sheets](src/Chuvadi.Layout.Sheets/README.md)** | Excel workbooks (xlsx) laid out through Chuvadi.Sheets | v0.3.2 (preview) |
| **[Chuvadi.Layout.Documents](src/Chuvadi.Layout.Documents/README.md)** | one call for docx, xlsx (encrypted too) and text, format detected | v0.3.2 (preview) |
| **[Chuvadi.Layout.Fonts](src/Chuvadi.Layout.Fonts/README.md)** | offline OFL font pack for Chuvadi.Layout (Office metric-compatible substitutes, Gelasio, Selawik) | v0.2.0 (preview) |
| **[Chuvadi.Layout.Markup](src/Chuvadi.Layout.Markup/README.md)** | Markdown and sanitized HTML (mail, pages) layout through Chuvadi.Markup | v0.1.1 (preview) |
| **[Chuvadi.Layout.Pdf](staging/src/Chuvadi.Layout.Pdf/README.md)** | laid-out pages to PDF through Chuvadi.Pdf (staged, outside the solution; needs the Chuvadi.Pdf packages) | v0.1.1 (preview) |
| **[Chuvadi.Layout.Shaping](staging/src/Chuvadi.Layout.Shaping/README.md)** | complex-script shaping for Chuvadi.Layout through Chuvadi.Text.Shaping (staged, outside the solution) | not released |
| **[Chuvadi.Markup](src/Chuvadi.Markup/README.md)** | Markdown (CommonMark + GFM), HTML5 parse/sanitize, CSS, text to HTML | v2.0.0 |
| **[Chuvadi.Print](src/Chuvadi.Print/README.md)** | printing core: print settings, job planning, spool envelope, PNG preview | v1.0.0 |
| **[Chuvadi.Print.Windows](src/Chuvadi.Print.Windows/README.md)** | Windows printing through the GDI spooler (needs Chuvadi.Print) | v1.0.0 |
| **[Chuvadi.Print.Ipp](src/Chuvadi.Print.Ipp/README.md)** | driverless IPP printing, PWG Raster (needs Chuvadi.Print) | v1.0.0 |
| **[Chuvadi.Print.Remote](src/Chuvadi.Print.Remote/README.md)** | remote printing: hub and agent (needs Chuvadi.Print) | v1.0.0 |
| **[Chuvadi.Print.Pdf.Raster](staging/Chuvadi.Print.Pdf.Raster/README.md)** | prints PDF files by rendering them to pages (staged, outside the solution; needs Chuvadi.Print and the Chuvadi.Pdf packages) | v0.2.2 |
| **[Chuvadi.Print.Pdf.Vector](staging/Chuvadi.Print.Pdf.Vector/README.md)** | prints PDF files as vector pages through the Windows queue route (staged, outside the solution; needs Chuvadi.Print and the Chuvadi.Pdf packages) | v0.2.0 |
| **[Chuvadi.Zip](src/Chuvadi.Zip/README.md)** | zip (streaming read/write, Zip64, AES-256, zip-slip and bomb limits) | v1.1.0 |
| **[Chuvadi.Zip.SevenZip](src/Chuvadi.Zip.SevenZip/README.md)** | 7z archives, listing only (never extracts; over Chuvadi.Zip) | v0.1.0 |
| **[Chuvadi.Zip.Rar](src/Chuvadi.Zip.Rar/README.md)** | RAR 5 archives, listing only (never extracts; over Chuvadi.Zip) | v0.1.0 |
| Chuvadi.Pdf | pdf | v3.36.0 (separate, private repo) |

## Shared foundation

The OOXML and legacy Office packages source-link the same internals from [`shared/Chuvadi.Internal`](shared/Chuvadi.Internal): OPC packaging, and the full [MS-OFFCRYPTO] Agile Encryption stack — AES-256-CBC, iterated SHA-512 key derivation, **HMAC-SHA512 verified on every decrypt**, CFB container with DIFAT support, plus hardening utilities (decompression caps, bounded streams). A security fix lands once and ships in every package; each DLL remains a single, zero-dependency assembly.

## Quick taste

```csharp
// Excel
var wb = new Workbook();
wb.Sheet("Q2").Cell("A1").Value("Revenue").Bold();
wb.SaveTo("q2.xlsx", new EncryptionOptions { Password = "secret" });

// Word
var doc = new Document();
doc.AddParagraph("Quarterly Report", ParagraphStyle.Title);
doc.SaveTo("report.docx");

// Word templates: design in Word, fill from code
DocxTemplate.Fill("invoice-template.docx", "invoice-0042.docx",
    new Dictionary<string, string> { ["Total"] = "Rs 54,000.00" });

// Layout: paginate a Word or Excel file into pages (SVG here; PDF through Chuvadi.Layout.Pdf)
using var laidOut = AutoDetectLayout.Open(File.OpenRead("report.docx"));   // Chuvadi.Layout.Documents
for (int i = 0; i < laidOut.ResolvePageCount(); i++)
{
    using var svg = File.Create($"page-{i + 1}.svg");
    LayoutSvg.Write(laidOut.GetPage(i), svg);
}
```

## Verification

Every package ships with an xUnit suite plus an end-to-end manual verification suite, both run in CI on Ubuntu, Windows and macOS; a failure on any of the three fails CI. Generated files are cross-validated against independent implementations (openpyxl, python-docx, msoffcrypto-tool). CI also greps the shipped projects to enforce the zero-dependency promise. See [SECURITY.md](SECURITY.md) and [AUDIT_REPORT.md](AUDIT_REPORT.md).

## Releases

Per-package tags (`docs-v*` releases Chuvadi.Docs and Chuvadi.Docs.Conversion together, `slides-v*` releases Chuvadi.Slides and Chuvadi.Slides.Legacy, `print-v*` releases the four Print packages). The D-428 train releases `zip-v1.1.0`, `markup-v2.0.0`, `layout-v0.3.2`, `sheets-v2.3.0`, `print-v1.0.0-rc.8`, `structured-v0.1.0`, `docs-v2.5.0`, `sheets-legacy-v0.1.0`, `zip-sevenzip-v0.1.0`, `docs-legacy-v0.1.0`, `layout-sheets-v0.3.2`, `zip-rar-v0.1.0`, `layout-documents-v0.3.2`, `print-pdf-vector-v0.1.0`, `print-pdf-raster-v0.2.2`, `slides-v1.0.0`, `mail-mapi-v0.1.0` and `pim-v0.1.0`. Unchanged by the train: `fonts-v1.2.0`, `fonts-liberation-v1.0.0`, `opentype-v0.1.0`, `layout-docs-v0.3.1`, `layout-fonts-v0.2.0`, `layout-markup-v0.1.1`, `layout-pdf-v0.1.1`. `text-shaping-v0.1.0` is not tagged yet (phase 2 is still open). After the train: `print-pdf-vector-v0.1.1`, then `print-v1.0.0` and `print-pdf-vector-v0.2.0` (2026-12-31). The sizes and SHA-256 of every asset are in [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md). See [RELEASING.md](RELEASING.md).

## License

Proprietary. Copyright (c) 2026 Sthraas Intelligence Pvt Ltd. All rights reserved. Use needs a written licence agreement with Sthraas Intelligence Pvt Ltd; see [LICENSE](LICENSE). Versions released before this change stay under the MIT License. The fonts in Chuvadi.Fonts, Chuvadi.Fonts.Liberation and Chuvadi.Layout.Fonts stay under the SIL Open Font License 1.1, and the Unicode data in Chuvadi.Text.Shaping under the Unicode License v3.

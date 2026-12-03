# Chuvadi.Docs.Conversion — Changelog

## 2.5.0 (2026-12-04)

Versioned with Chuvadi.Docs 2.5.0 (one `docs-v*` tag): depends on **Chuvadi.Docs 2.5.0** and **Chuvadi.Markup 2.0.0**. Adds RTF import and caps on text import, and moves Markdown onto Markup 2.0.0's Strict limits (Q-M1).

### New

- **`RtfConversion`**: `Import(byte[] / Stream / string, RtfImportOptions?, CancellationToken)`, `Import(byte[], Document target, …)`, `ImportDetailed(…)` giving a `ConversionResult` with warnings and blocked links, and `IsRtf(ReadOnlySpan<byte>)`.
  - **Read:** text in the document and font code pages (`\ansicpg`, `\fcharset`, `\cpg`, `\uN` with `\ucN` fallback skipping; double-byte pairs stay together; a Symbol font gives symbol runs); character formatting (bold, italic, underline kinds, strike, size, fonts per script, colour, highlight, shading, positions, caps, hidden, spacing, scaling); paragraph formatting (alignment, indents, spacing, line spacing, keeps, page break before, tab stops); styles (built-in names map to Word's styles, others are created, with character styles); tables (`\trowd … \cell \row`, widths from `\cellx`, header rows, heights, horizontal and vertical merges, shading, nesting by `\itap`); lists (`\listtable` and `\listoverridetable` become real Docs lists with Word's labels, and `\listtext` is not duplicated; without a list table the label is kept as text); fields (HYPERLINK becomes a link that is never followed, `\l` an internal link, SYMBOL a symbol, others their result); pictures (PNG and JPEG; EMF and WMF kept as bytes; `\nonshppict` left out); shapes' text boxes and pictures; footnotes and endnotes (`\ftnalt`); headers and footers (first, left, right); sections, page size and margins; `\info` properties.
  - **Not read:** OLE objects (their result is kept, with a warning). Unknown starred destinations are skipped whole, `\bin` data inside them included.
  - **Safety:** links with schemes outside `AllowedLinkSchemes` (http, https, mailto, tel, ftp by default) stay plain text and are listed as blocked; `javascript:`, `file:` and UNC paths always are. Characters a document cannot hold are left out with a warning, never a failed save. **Numbers outside Word's range are refused, never clamped** (D-434 Q-RTF1): a measurement past 22 inches either way (31,680 twips; indents, tab stops, top and bottom margins and table measurements may be negative, spacing, left and right margins and header and footer distances may not), a page size of 0, a font size outside 0.5 to 1,638 pt, raising or lowering past 1,584 pt, character scaling outside 1 to 600 %, a list level outside 0 to 8, a colour component past 255, a negative `\uc`, or a picture scale of 0 gives `DocxFormatException` naming the control word, its number, the allowed range and the byte offset. A metafile's negative `\picw`/`\pich` is valid (an aspect ratio only, as in Windows' METAFILEPICT) and is read as no size. Two cases are not numbers in the file and are fitted with a warning instead, as Word does when it opens such a file: a picture whose size multiplies past 1,584 pt (goal × scale, or its own pixels) is scaled to fit with its aspect ratio kept, and a shape whose edges are more than 22 inches apart is made 22 inches. A table with more than Word's 63 columns keeps the first 63 and says so in a warning (before, the extra cells were dropped with no warning). On LibreOffice's 528 Writer RTF import and export test files nothing changes; of its 28 core-test files only one fuzz-crash file (`\trleft64816`) is now refused.
  - **Limits (`RtfImportOptions`, on by default):** `MaxInputBytes` 64 MiB, `MaxGroupDepth` 256, `MaxTokens` 16 Mi, `MaxParagraphs` 1,000,000, `MaxRuns` 2,000,000, plus the `ImportOptions` limits for pictures and tables. A breach is `DocxLimitExceededException` naming the limit; malformed escapes or parameters are `DocxFormatException` with the byte offset; cancellation is checked throughout. `ForTrustedInput()` raises the limits. The reader never recurses on the input: a million nested groups are refused at `MaxGroupDepth`, and read on a 256 KB stack with no limit.
  - **Into a target:** the import runs first into a scratch document, so a refused import leaves the target unchanged; the target's own headers and page setup are kept.
- **`TextImportOptions.MaxParagraphs`** (1,000,000) **and `MaxRuns`** (2,000,000; added beyond the approved `MaxParagraphs` because one paragraph of millions of lines or tabs was otherwise unbounded: 16 million lines or 32 million tabs ran out of memory at a 4.5 GB peak, and are now refused in about 0.5 s). Lines are read one at a time and paragraphs are added to the target only when the whole import fits, so a refused import changes nothing. All Conversion test outputs are unchanged.

### Changed: Markdown on Chuvadi.Markup 2.0.0 (Q-M1)

- **Strict limits by default.** `MarkdownImportOptions.Parser` (`MarkdownOptions.Gfm()`) and `MarkdownExportOptions.Writer` now carry Markup's `MarkupLimits.Strict()`, Markup 2.0.0's default for every options class. HTML import already used Strict limits (`HtmlImportOptions.DefaultPolicy()`), so it doesn't change. For trusted input or very large documents, set `Parser.Limits` or `Writer.Limits` to `new MarkupLimits()`.
- **Nothing changes silently.** At four limits Markup's parser keeps going instead of throwing, and reports nothing. Markdown import now finds each case and says so in `ConversionResult.Warnings`, naming the limit to raise. The text is kept in every case:
  - a table wider than `MaxTableColumns` (Strict: 256) is read as text;
  - table rows past `MaxTableCells` (Strict: 200,000, across the document) are read as text. Conversion's own `MaxTableCells` budget (100,000) still leaves rows out with its own warning, as before;
  - link reference definitions past `MaxLinkReferenceDefinitions` (Strict: 10,000) are read as text;
  - blocks or emphasis nested to `MaxNestingDepth` (Strict: 256; was 512): deeper markers are read as text, and deeper emphasis loses its formatting.
  - Ordinary Markdown gives no such warning: tables, pipes in text, setext headings, quotes and lists were checked.
- **Markdown export over the writer's `MaxOutputChars`** (Strict: 32 Mi characters) is a `DocxLimitExceededException`, with Markup's exception inside and a message naming `MarkdownExportOptions.Writer.Limits`. Before, it was Markup's own `MarkupLimitExceededException`.
- **`MarkdownConversion.Import(TextReader)`** reads at most `MaxInputChars + 1` characters, then parses as the string overload does: the same limits, the same refusal, the same warnings.
- **Exported Markdown text:** Markup 2.0.0 writes a link or picture destination bare when that is safe (`[site](https://example.com)`, not `[site](<https://example.com>)`), and escapes `&` only where it would start a character reference. It parses back to the same document.
- **HTML import of pathological nesting** (for example 20,000 nested `<div><b>`) no longer runs into the parser's work budget: Markup 2.0.0 builds the tree in linear time, so it imports quickly, with its text.
- **Rule 5:**
  - Markdown that fits the Strict limits imports exactly as before. On the test outputs the only differences are the bare destinations, and a 600-deep block quote in a hostile test, now read as text from depth 256 with a warning.
  - Markdown past a Strict limit now gets a warning, and from 256 levels on (was 512) it is read as text.
  - A Markdown export over 32 Mi characters now needs the larger limits.

### Documentation

- **README, "Which route to use"** (D-04): to show or print HTML, Markdown or text as pages, use the Layout packages; use Docs.Conversion to produce a .docx, or to turn one into HTML, Markdown or text.

### Shared code

- The RTF tokenizer is the shared `shared/Chuvadi.Internal/Rtf/` piece (drop 2), compiled into this assembly.

### Tests

- **New group `MarkupStrict`** (7 checks, with an xUnit fact): the Strict defaults, each limit warning and its absence on ordinary Markdown, the reader overload, the export limit. Four earlier checks were updated for Markup 2.0.0: the bare link destinations, the 1,000-column table (now text with a warning; a table with the larger limits), and the work-budget checks (now on Markdown's inline budget, since HTML trees are linear).
- **New group `RtfImport`** (34 checks, with an xUnit fact): text and code pages, formatting, paragraphs, sections, tables and nesting, fields and blocked links, pictures, objects and shapes, notes, headers, styles, lists, hostile input (malformed, truncated, deeply nested, unknown destinations), limits, numbers out of range (refused) and sizes that multiply past Word's range (fitted, with a warning), targets, streams and cancellation, a fuzz check, and a save round trip.
- **New group `TextLimits250`** (9 checks, with an xUnit fact).
- **Measured:** all 528 RTF files in LibreOffice's Writer RTF import and export tests import and save; against LibreOffice's text export of the 120 export-test files, 97 are identical and 100 within 5% (the rest are text boxes and frames LibreOffice leaves out, footnote references, and symbol-font bullets).

## 2.4.1 (2026-11-25)

Versioned with Chuvadi.Docs 2.4.1 (D-15, D-45; the `docs-v*` tag releases both at one version): depends on **Chuvadi.Docs 2.4.1** and Chuvadi.Markup 1.2.0. No Conversion code changed.
- **What it gets from Chuvadi.Docs 2.4.1:** the safe default reader limits (compression ratio 200:1, 2,000,000 XML elements, content nesting 64) apply when you load the `Document` you convert. Conversion itself never loads a .docx: imports build a new document and exports take the one you pass.
- **Every document the defaults admit converts on a 256 KB thread stack** (the stack of an IIS worker thread): new test group `DeepDocuments` (5 checks, with an xUnit fact) exports 64 nested tables, hyperlinks and insertions, 32 tables with 32 hyperlinks inside, and 16 nested text boxes to HTML, the HTML preview, Markdown and text.
- **No output change:** every file the Conversion verification suite writes is the same as with Docs 2.4.0, apart from docProps.
- **The new Docs 2.4.1 API** (`DocxReaderOptions.ForTrustedInput()`, `MaxNestingDepth`, `DocxLimit.NestingDepth`) is in Chuvadi.Docs. See its CHANGELOG.

## 2.4.0 (2026-11-15)

Versioned with Chuvadi.Docs 2.4.0 (D-15, D-45): depends on **Chuvadi.Docs 2.4.0 and Chuvadi.Markup 1.2.0** (1.1.0 before; Markup 1.2.0 was released on 15 Nov). No Conversion code changed.
- **No output change, measured.**
  - **Docs 2.4.0:** imports build body paragraphs only, and exports read loaded documents, so the header-paragraph rule (O1: an explicit Normal on a header paragraph keeps Normal) doesn't reach them. All Conversion test outputs are the same as with 2.3.0.
  - **Markup 1.2.0:** every input of Markup's gate data (10,423 inputs) was run through five Conversion modes (Markdown import with GFM, with CommonMark, with soft breaks as line breaks; HTML import; text import), and each whole result was compared: every docx part except docProps, the warnings and blocked resources, and the Markdown, HTML and text export. Docs 2.3.0 with Markup 1.1.0, Docs 2.3.0 with Markup 1.2.0 and Docs 2.4.0 with Markup 1.2.0 give the same result on all 52,115 runs.
  - **Markup's stricter `data:image/` rule (D-303)** changes nothing either: Conversion's own image rules already refused `data:image/pngx` and `data:image/svg+xml` and kept `data:image/png`, in HTML and Markdown import, with both Markup versions.
- **The new Docs 2.4.0 API** (`DocxReaderOptions.IncludeNotes`, `IncludeComments`, `IncludeTextBoxes`, `DocxFormattedParagraph.ListLabel`, `Note`, `Comment`, `TextBox`, `Host`, `Paragraph.IsStyleSet` and `ResetStyle()`) is in Chuvadi.Docs. See its CHANGELOG.

## 2.3.0 (2026-11-13)

Versioned with Chuvadi.Docs 2.3.0 (D-15, D-45): depends on Chuvadi.Docs 2.3.0 and Chuvadi.Markup 1.1.0. No Conversion code changed. What it gets from Chuvadi.Docs 2.3.0:
- **Imports into a new document get Word's paragraph spacing** (S1, D-371): Markdown, HTML and text imports without a `target` document create a new `Document`, whose defaults are now 8 pt after and 1.08 lines. Imported body paragraphs sit like a new Word document's; the code style keeps its own 0 pt and single lines. Imports into a `target` keep that document's defaults, so `target: new Document(DocumentPreset.Minimal)` imports with no default spacing, as before. All 37 Conversion test packages differ in `word/styles.xml`.
- **Header and footer paragraphs of a new document use Word's Header and Footer styles** (D-374): every new document's `styles.xml` gains the two styles. A Word-preset document's header or footer paragraphs in Normal are saved in them (one test package, `md-export-source.docx`, also differs in its header part). Exports with `IncludeHeadersFooters` read header paragraphs through the effective formats, so they see the Header style; the exported test outputs (Markdown, HTML, text) are unchanged. Imports write no headers.
- **The new Docs 2.3.0 API** (`DocumentPreset` and `new Document(DocumentPreset)`, `DocumentDefaults.StandardParagraphFormat`, the settable `ParagraphFormat`, `HeaderParagraphStyleId` and `FooterParagraphStyleId`) is in Chuvadi.Docs. See its CHANGELOG.

## 2.2.0 (2026-11-12)

Versioned with Chuvadi.Docs 2.2.0 (D-15, D-45): depends on Chuvadi.Docs 2.2.0 and Chuvadi.Markup 1.1.0. No Conversion code changed. What it gets from Chuvadi.Docs 2.2.0:
- **Faster exports of large loaded documents:** `Document.Load` is about twice as fast, with the same document as before (DOC-10).
- **Imported runs with a font and complex-script text are saved with `<w:cs/>`** (N4, D-343), so Word shows that font: the importers give a run a font (all four slots, `FontForAllScripts`) for inline code (`CodeFont`, Consolas by default) and for an HTML `font-family` or `<font face>`. Such a run whose text has complex-script characters (Tamil, Devanagari, Arabic… the Docs README lists the blocks) is now marked complex script. Runs without a font, and runs with only Latin, Greek, Cyrillic or CJK text, are written as before.
- **The new Docs 2.2.0 API** (`DocxReader.FormattedParagraphs`, the reader's theme lookups) is in Chuvadi.Docs. See its CHANGELOG.

## 2.1.0 (2026-11-10)

Versioned with Chuvadi.Docs 2.1.0 (D-15, D-45): depends on Chuvadi.Docs 2.1.0 and Chuvadi.Markup 1.1.0. No Conversion code changed. What it gets from Chuvadi.Docs 2.1.0:
- **The documents it creates are saved in compatibility mode 15** (Word 2013 and later). Their `word/settings.xml` holds one `w:compat` element, so Word no longer opens them as "[Compatibility Mode]" (D-299). Nothing else in the output changes; set `doc.Compatibility.Mode = null` on the returned `Document` before saving for the 2.0.0 output. Importing into a `Document` you pass keeps that document's own settings.
- **The new Docs 2.1.0 API works on the `Document` it returns:** settings, theme lookups, `TempStorage` and `SkippedParts`. See the Chuvadi.Docs CHANGELOG.

## 2.0.0 (2026-11-09)

The first release. It is versioned with Chuvadi.Docs 2.0.0 (D-15, D-45) and depends on Chuvadi.Docs 2.0.0 and Chuvadi.Markup 1.1.0. Everything listed under 1.6.0 below is part of it; 1.6.0 was never released (D-135).

Changes since the 1.6.0 notes:
- **Namespace:** the Docs types it takes and returns are in `Chuvadi.Docs.Model` (was `Chuvadi.Docs.Word`).
- **Limits are reported as `DocxLimitExceededException`** (an `IOException`, from Chuvadi.Docs, with `LimitName`, `Limit` and `Actual`), from all 16 public import methods.
  - Markdown and HTML: Markup's own limit values, with Markup's `MarkupLimitExceededException` as `InnerException`. It was Markup's exception before.
  - Text: `MaxInputChars`. It was an `InvalidDataException` before.
  - The call produces no partial result. Callers no longer need a reference to Chuvadi.Markup to catch it.
- **Documentation:** Markdown is described as read "as the CommonMark 0.31.2 and GFM 0.29 specifications describe". It used to say "as cmark-gfm reads it", naming another implementation (D-196).
- **Trim and NativeAOT:** the package is marked `IsTrimmable` and `IsAotCompatible`, and the analyzers run on every build (D-217).
- Documentation: the README names Markup's default `SanitizerPolicy` (the `Anjal()` method the old text referred to no longer exists), and has a platforms and threads note.

## 1.6.0 (never released; ships in 2.0.0)

Planned as the first release, versioned with Chuvadi.Docs 1.6.0 (decision D-15), on Chuvadi.Docs 1.6.0 and Chuvadi.Markup 1.0.0.

- **Plain text** (`TextConversion`):
  - **Import:**
    - One paragraph per line, or blank-line paragraphs joined with line breaks or re-flowed.
    - Tabs become tab runs and form feeds become page breaks.
    - BOM, CR / LF / CRLF / U+2028 line endings, control characters and size cap handled.
  - **Export:**
    - Word's exact list labels, tables as tab-separated rows and notes at the end.
    - Page breaks, headers and footers, and the tracked-changes view.
    - Configurable line endings.
- **Markdown** (`MarkdownConversion`, parsed and written with Chuvadi.Markup: CommonMark 0.31.2 plus GFM tables, task lists, strikethrough and autolinks):
  - **Import:**
    - Headings, emphasis, strong, strikethrough and code.
    - Lists: nested, start numbers and task markers.
    - Nested quotes and code blocks (a Code style is created when missing).
    - Tables with header row and alignment.
    - Links and fragment links, and pictures (data URIs or the host's resolver).
    - Breaks and thematic breaks.
    - Raw HTML is sanitized and converted, kept as text, or dropped.
  - **Export:**
    - The same constructs, plus `ToAst` for callers.
    - Formatting is written relative to the paragraph style.
    - Escaping and output are verified by re-parsing: a Markdown → docx → Markdown corpus renders the same HTML.
- **HTML** (`HtmlConversion`):
  - **Import:**
    - The input passes through Chuvadi.Markup's sanitizer (`HtmlImportOptions.DefaultPolicy()`) before it is mapped.
    - Blocks, headings, inline formatting and a safe subset of inline CSS.
    - Lists, quotes, `pre`, definition lists and rules.
    - Tables with header, colspan, rowspan, alignment, shading and caption (up to Word's 63 columns).
    - Ids become bookmarks for internal links; `data:` pictures; byte input with charset sniffing.
    - `ImportDetailed` reports warnings and blocked remote resources.
  - **Export:**
    - A full page or a fragment, with semantic or inline formatting and semantic or label lists.
    - Notes with back links, pictures, and a cut after a number of blocks.
    - Unsafe link schemes are never written.
  - **Preview:** `ExportPreview` / `HtmlExportOptions.Preview()` gives a self-contained fragment that Markup's default sanitizer policy removes nothing from.

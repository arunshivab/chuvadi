# Chuvadi.Layout — Changelog

## 0.3.2 (2026-12-04)

D-428 release train (D-431, D-436; Audit B re-check D-408). Released together with Layout.Sheets 0.3.2 and
Layout.Documents 0.3.2. **Requires Chuvadi.Fonts.Liberation 1.0.0** (new) and Chuvadi.Fonts 1.2.0 (was 1.1.0; 1.2.0 only adds the Noto Emoji face, and Layout's output is unchanged by it). Both are already released.

### Changed

- **Plain text without a byte-order mark that is not valid UTF-8 is read as windows-1252, not Latin-1 (D-431 B1).**
  Text is now decoded by the family's shared encoding detector, the same one Chuvadi.Markup's HTML and plain-text
  readers use: byte-order mark, then `TextImportOptions.Encoding`, then strict UTF-8, then the fallback. Only bytes
  0x80 to 0x9F decode differently: they were C1 control characters and are now € ‚ ƒ „ … † ‡ ˆ ‰ Š ‹ Œ Ž ‘ ’ “ ” • – —
  ˜ ™ š › œ ž Ÿ (0x81, 0x8D, 0x8F, 0x90 and 0x9D stay control characters). So Windows "ANSI" text with curly quotes,
  dashes, € or ™ now shows those characters. Valid UTF-8, files with a byte-order mark and files opened with an
  encoding are unchanged; so is every single-byte file without bytes 0x80 to 0x9F. New
  `TextImportOptions.FallbackEncoding` (null = windows-1252); set `Encoding.Latin1` for the 0.3.1 result. This also
  applies to `TextImporter.Decode` and so to Markdown opened through Layout.Markup.
- **A caller's encoding never throws (B2).** Bytes it cannot decode become U+FFFD: an encoding with an exception
  fallback (for example `new UTF8Encoding(false, true)`) used to throw `DecoderFallbackException` out of
  `DocumentLayout.OpenText`; one with a custom replacement (such as "?") now gives U+FFFD too. Byte-order marks are
  checked as before (B3).
- **The Liberation fonts are built in (L-03).** The 12 Liberation Sans, Serif and Mono faces of
  Chuvadi.Fonts.Liberation (metric-compatible with Arial, Times New Roman and Courier New) are now built-in fonts,
  searched after LiPi Sans (`UseBuiltInFonts`, default true). So plain text, whose font is Courier New, is measured
  in a monospaced face (Liberation Mono) even without Chuvadi.Layout.Fonts: ten "i" and ten "W" now both take 60 pt at
  10 pt, where LiPi Sans gave 24.2 and 98.5 pt and text-file columns did not line up. Arial, Times New Roman and
  Courier New text in documents is measured as in Word too, with `MetricFontSubstitution` instead of
  `NonMetricFontSubstitution`. **Who sees a change:** apps that use Layout without Chuvadi.Layout.Fonts (line and page
  breaks of those families change; 122 of the 123 snapshot documents differ that way). Apps with Chuvadi.Layout.Fonts
  get byte-identical output, because it serves the same files. Script fallback is unchanged (LiPi Sans). The font
  data stays in the Fonts family; Layout only references it.
- **HTML is recognised (L-05).** `DocumentLayout.Sniff` returns `Html` for bytes that start, after white space and an
  optional UTF-8 byte-order mark, with one of the WHATWG MIME Sniffing signatures (`<!DOCTYPE HTML`, `<html`, `<head`,
  `<script`, `<iframe`, `<h1`, `<div`, `<font`, `<table`, `<a`, `<style`, `<title`, `<b`, `<body`, `<br`, `<p`, `<!--`,
  each followed by a space or `>`). `DocumentLayout.Open(Stream)` then gives its existing "use Chuvadi.Layout.Markup"
  error instead of drawing the tags as text, and `AutoDetectLayout` lays the HTML out. A text file that happens to
  start like that (for example `<p> is a tag`) counts as HTML; name it with `AutoDetectOptions.FileName` to keep it as
  text. UTF-16 HTML is not recognised.

### Added

- Warnings `TextDecodedWithFallback` (Info: the text was read with the fallback encoding, named in the message) and
  `TextDecodingReplaced` (ContentLoss: N invalid byte sequences replaced with U+FFFD) (A1).
- `TextImporter.DecodeWithInfo(bytes, encoding, fallbackEncoding, out TextDecodingInfo info)`, with `TextDecodingInfo`
  (encoding, `TextDecodingSource` Bom, Caller, Utf8Check or Fallback, byte-order-mark length, replacement count) (A3).
  It is named `DecodeWithInfo`, not a `Decode` overload, so the released Layout.Markup 0.1.1 builds unchanged.
- `TextImporter.GetEncoding(label)`: a MIME or HTML charset label ("windows-1251", "shift_jis", "gb2312", "big5",
  "koi8-r" and the rest of the WHATWG table) to an encoding, without registering a code-page provider; null for an
  unknown label (A4).

### Security

- **SEC-04 (Audit B re-check): one paragraph at the 200,000-character cap is laid out in linear time, whatever it
  holds.** Three places looked back or scanned for every position or line:
  - the line breaker stepped back over every mark attached to a base character for each position, and counted back
    over a run of regional indicators (199,000 combining marks: 8.1 s; zero-width joiners 7.8 s);
  - drawing a page walked every glyph of the whole paragraph for each line (a 199,000-character CJK paragraph over
    52 pages: 1.6 s);
  - fitting a line measured the rest of a long unbreakable word for each line (a digit followed by 199,000 "/": 0.4 s
    and growing faster than linear).
  Each is now one lookup. The same cases take 5 to 60 ms after warm-up. Output is byte-identical (the Unicode
  LineBreakTest.txt cases, and the 88-document snapshot and 62 previews, unchanged). **The line breaker now checks the
  cancellation token every 4,096 code points**, so a token stops inside one paragraph's breaking too.
- `MaxCharactersPerBlock` stays at 200,000.

### Not in this package

- **A shaper over Chuvadi.Text.Shaping (L-01):** `staging/src/Chuvadi.Layout.Shaping` (`TextShapingShaper`, an
  `IShaper`), staged and not released until Chuvadi.Text.Shaping is. It shapes Devanagari, Bengali, Gurmukhi, Gujarati
  and Odia (Text.Shaping's phase 2); Tamil, Telugu, Kannada and Malayalam follow with its phase 3. Chuvadi.Layout.Pdf's
  `PdfShaper` remains the released shaper for all nine Indic scripts.

## 0.3.1 (2026-11-26)

Security patch (D-406; Audit B). Released together with Layout.Docs, Layout.Sheets and Layout.Documents 0.3.1,
Layout.Markup 0.1.1 and Layout.Pdf 0.1.1, so every Layout package requires this engine.

### Security

- **Safe limits are the default (S2a, Rule 6).** `new LayoutLimits()` and `new LayoutOptions()` now have the values of
  `ForUntrustedInput()`: 2,000 pages, 50 MiB of source, 1,000,000 cells per sheet, 200,000 blocks, nesting depth 8,
  16 MiB per image or font, 256 MiB of layout memory, 200,000 characters per paragraph or cell; the readers start from
  their untrusted presets. **New `LayoutLimits.ForTrustedInput()`** gives the 0.3.0 defaults (10,000 pages, 256 MiB,
  5,000,000 cells, 2,000,000 blocks, depth 32, 64 MiB, 512 MiB, 1,000,000 characters) for large files you made or
  trust. **Behaviour change:** a file over a safe limit that opened with 0.3.0's defaults now throws
  `LayoutLimitExceededException` naming the limit; open it with `ForTrustedInput()` if you trust it.
  `ForUntrustedInput()` stays and equals the default.
- **SEC-04: a long run of spaces is measured in linear time.** 0.3.0 scanned the whole run once per space (40,000
  spaces 1.3 s; 900,000 about 11 minutes). Now 900,000 spaces take about 0.3 s (under `ForTrustedInput()`; the default
  refuses a 900,000-character paragraph). Output is unchanged.
- **Cancellation inside one paragraph.** Measuring a paragraph checks the caller's token every 4,096 characters and
  fitting its lines every 64 lines; before, a token was checked only between paragraphs and pages.
- **SEC-11: composite glyphs are capped.** A glyph's composite outline may nest 8 levels and use 256 components in
  all; a component that refers back to the glyph or to one it is part of is cut. Such a glyph is drawn without
  outlines, a text watermark reports the new warning `FontGlyphOutlineInvalid` (Fidelity), and the walk checks the
  token. A font whose "A" is 12 copies of itself took 87 s in `LayoutSvg.ToSvg` and 90 s to build a watermarked page;
  now milliseconds. Real fonts (51 in the repository, at most 7 components and depth 3) are unchanged.
- **SEC-08 and SEC-S1 (in Chuvadi.Sheets):** through Layout.Sheets 0.3.1, which requires Chuvadi.Sheets 2.2.1, a
  conditional format nested 10,000 deep lays out with a warning and 20,000 nested shape groups are a format error;
  both killed the process in 0.3.0. Layout.Docs 0.3.1 requires Chuvadi.Docs 2.4.1, with its own nesting limit.
- **S5: no recursion on input without a guard.** `FlowDocument.CountBlocks` walks with its own stack: a model with
  tables nested 100,000 deep overflowed the stack in 0.3.0 and now gets `LayoutLimitExceededException`
  (`MaxNestingDepth`). The table of every recursive walk and its guard is in DESIGN.md section 17.

### Also

- The manual tests' docx-import preview says, in its code and in FILE-FIDELITY.md, that it is not shaped, so Tamil is
  judged in the Viewer (D-392, L8a).

## 0.3.0 (2026-11-15)

Released together with Layout.Docs, Layout.Sheets and Layout.Documents 0.3.0 and Layout.Fonts 0.2.0 (D-323, D-383).

- **No change to this package's code or dependencies** (Chuvadi.Fonts 1.1.0). Its version moves with the family so
  the four layout packages stay on one version.
- **Dependency ranges in the family** (what an application now gets):
  - Chuvadi.Layout.Docs 0.3.0 requires **Chuvadi.Docs 2.3.0** (was 2.1.0);
  - Chuvadi.Layout.Sheets 0.3.0 requires **Chuvadi.Sheets 2.1.0** (was 2.0.5);
  - Chuvadi.Layout.Fonts 0.2.0 requires **Chuvadi.Fonts.Liberation 1.0.0** (new) for its 12 Liberation files.
- **Docs 2.3.0's Word preset:** `new Document()` in Chuvadi.Docs 2.3.0 starts from Word's styles, including Word's
  Header and Footer styles with a centre tab at 225.65 pt and a right tab at 451.3 pt. Documents an application builds
  in code and then lays out can therefore look different from 2.1.0 (a header "text, Tab, text" now centres the second
  text, as Word does). Loaded .docx files are not affected: of the 88 corpus and fixture documents, all 56 .docx are byte-identical
  (the one change is Sheets 2.1.0's x01 page). To keep
  the old look, see Chuvadi.Docs 2.3.0's CHANGELOG (a clear tab, `DocumentPreset.Minimal`, or
  `doc.Defaults.HeaderParagraphStyleId = null`).
- **Manual tests:** the `docx-import` preview clears the Header style's centre tab, so "Radiation Oncology" stays at
  the right edge (D-376, L5). Only that preview's three pages change.

## 0.2.0 (2026-11-12)

Chuvadi.Docs 2.1.0 wiring (D-317), engine side:

- New warning code `LayoutWarningCodes.DocxPartSkipped` (B11), raised by Chuvadi.Layout.Docs.
- `LayoutLimits.MaxBlocks` also sets the .docx element cap (five per block); its XML doc gives the worst-case memory.
  `LayoutLimits.ForUntrustedInput()` now also selects Chuvadi.Docs' untrusted preset; the choice is kept by `Clone()`
  and when values are changed. No new public API (the marker is internal, shared with Chuvadi.Layout.Docs).

Whole letters at page edges (x03; Arun's option B, claude/layout-overflow-split-rule5.md):

- Text that overflows across a page edge (F11) is no longer cut through a letter. A letter (a Unicode grapheme
  cluster: a base with its vowel signs and marks, such as Tamil டு, வை or ர்) is drawn whole on the page where it
  starts, running at most one letter past the page's last column, and the next page starts with the next letter.
  Before, the edge could cut a letter in two: in x03 the right half of வ started page 2 and read as ப ("பார்.").
- Excel 2021 cuts through the letter (measured, `Fixtures/measured/overflow-split.xlsx`), so this differs from Excel
  by design (FILE-FIDELITY.md). A filled neighbour still cuts text where it always did; wrapped and other cells are
  unchanged.
- Output: 6 of the 120 corpus workbook pages change, only where overflowing text crosses a page edge (x03 p1–2, x22
  p1–2, ConditionalFormattingSamples p1 and p9); page counts are unchanged.

`LayoutPasswordRequiredException` (D-253, D-215 option (a); claude/layout-D213-D215-rule5.md):

- New `public sealed class LayoutPasswordRequiredException : LayoutFormatException`, so existing
  `catch (LayoutFormatException)` handlers still catch it. `PasswordGiven` is false when `LayoutOptions.Password` was
  not set (null or empty) and true when the one set is wrong. `InnerException` is the Chuvadi.Docs or Chuvadi.Sheets
  password exception, as before.
- Thrown by Chuvadi.Layout.Docs, Chuvadi.Layout.Sheets and Chuvadi.Layout.Documents (see their changelogs). Never for
  a legacy .doc or .xls: with the shared decryptor of D-293 that is a `LayoutFormatException` naming the old format.
  The engine's own `DocumentLayout.Open(Stream)` is unchanged: it can't look inside an OLE file, so its message still
  names both readings ("an encrypted Office document … or a legacy .doc/.xls").

Font comparison tooling (D-287, option 2):

- Manual tests, `--compare-metrics` (D-287, font comparison option 2): every document character whose width differs is
  listed after the table, with both widths (at most 40 per pair, then a count). A pair with the same vertical metrics
  and at most 5 characters differing by more than 1/1000 em is "metric-compatible except U+…", naming them; on
  Arun's Windows run that is Times New Roman / Liberation Serif (U+20AA) and Arial / Liberation Sans (U+20BF). New
  check `M1_MetricVerdictNamesTheDifferingCharacters` (manual tests 29 → 30). Tooling only; no library change.

Workbook pages built when asked for, and the printed range as Excel measures it (D-291; claude/layout-D282-options.md):

- Pages of a workbook are computed from each print area's column and row bands when asked for; opening no longer makes
  a record for every page. A sheet with A1 and XFD1048576 (37,362,644 pages) opens in about 0.2 s and 50 MB; before,
  opening took 5.9 s and 3.3 GB and then failed. `PageCount` is exact at open.
- `LayoutLimits.MaxPages` on a workbook applies when a page at or past it is built (`GetPage`, `GetPages`), exported
  or printed, not when opening. More than `int.MaxValue` pages is refused at open. Flow documents are unchanged.
- `LayoutLimitExceededException.Location` (new): where the limit was exceeded, for example "Sheet1!A1:XFD1048576".
  For `MaxPages` on a workbook, `Actual` is the workbook's page count and the message gives the sheet's page grid.
- Without a print area a sheet prints from **A1** to the last row and column holding a value, a data bar or icon, a
  visible fill or border, a merge or a drawing. Empty cells with only invisible formats (font, colour, number format,
  alignment, wrap, indent, protection) no longer widen the printed range, and content that starts away from A1 is
  printed with the empty rows and columns before it. Measured on 25 sheets against Excel 2021; tested in
  Layout.Sheets.Tests (Fixtures/measured).
- Corpus: page counts and warnings unchanged on all 88 documents. ConditionalFormattingSamples.xlsx pages 1, 2, 8, 9,
  14, 15, 27, 35 and 36 and x05-borders.xlsx page 1 draw differently; every other page is identical (tested against
  recorded hashes).

## 0.1.0 (2026-11-09)

Chuvadi.Pdf 3.31.2 in staging (D-261; claude/layout-D261-results.md):

- Chuvadi.Layout.Pdf references chuvadi-pdf `[3.31.2, 4.0.0)` (was `[3.31.1, 4.0.0)`), the same floor as
  Chuvadi.Print.Pdf.Raster, so one chuvadi-pdf release serves all of Chuvadi and a plain reference gets the 3.31.2
  fixes. The staged tests and the acceptance harness use exactly 3.31.2.
- Measured on the 88 corpus and fixture documents: PDF, PNG and SVG output byte-identical to 3.31.1; staged tests 28 + 5
  pass; acceptance report unchanged. No source change.

Platform readiness (D-217, D-254; claude/layout-D217-rule5.md):

- System fonts are scanned once per process. `SystemFontSource.Shared` is the one instance `LayoutOptions` uses with
  `AllowSystemFonts`; before, every open document made its own source and scanned every font folder again (23–48 ms
  with 304 files). `new SystemFontSource()` still gives an app its own.
- `DirectoryFontSource.Refresh()` (and so `SystemFontSource.Shared.Refresh()`) forgets the scan and the loaded fonts, so
  the next use scans again, for example after a font is installed. Documents already open keep their fonts.
- `DirectoryFontSource` keeps each parsed font instead of the file bytes, so a font is parsed once per source and one
  copy is shared by every document. A font installed while the app runs is seen only after `Refresh()`.
- Android: the system font folders are `/system/fonts` and `/product/fonts` (before, none were found there).
- `IsTrimmable` and `IsAotCompatible` in Layout, Layout.Fonts, Layout.Docs, Layout.Sheets, Layout.Markup,
  Layout.Documents and the staged Layout.Pdf: the trim and NativeAOT analyzers run on every build (0 warnings).
- Manual tests, `--compare-metrics` (D-255): the verdict skips invisible formatting characters (Unicode category Cf,
  such as U+200C and U+202A), as it already skipped characters only one font has.

No layout output changes.

Rows with no stored height grow to fit their font (X3; claude/layout-X3-rule5.md):

- A row with no stored height used to stay at the default height unless it had wrapped text, so large text was cut
  off (the x04 title). Now each cell's text is measured as one line in the font Layout draws it with, fallback fonts
  included. If the line fits within the default row height the row stays at the default; otherwise the row is the line
  height + 2 px, to the nearest whole pixel at 96 dpi. A merge within one row counts; a merge over several rows does
  not. Wrapped cells keep their fit, and the row takes the larger. Stored heights and hidden rows are unchanged.
- The rule uses only the font being drawn, so it works for any font. Measured on the 88 corpus and fixture documents:
  page counts and warnings unchanged; only x03 (rows 4 and 5: 18.75 and 21 pt) and x04 (title row: 22.5 pt) change.

INTEGRATION.md: a damaged workbook (missing workbook or worksheet part, or a shared-string reference that does not
exist) raises `LayoutFormatException`, as Chuvadi.Sheets 2.0.2 rejects these files (G2, F3). No code change: Layout.Sheets
already turns the Sheets error into `LayoutFormatException` (B13).

Chuvadi.Pdf 3.31.1 in staging (D-213, D-225; claude/layout-D213-results.md):

- Chuvadi.Layout.Pdf references chuvadi-pdf as the range `[3.31.1, 4.0.0)` (was exactly `[3.30.2]`), set in
  `ChuvadiPdf.props` (`ChuvadiPdfVersion` 3.31.1, `ChuvadiPdfRange`). The staged tests and the acceptance harness keep
  the exact version. NuGet picks the lowest allowed version, so an application that wants a newer chuvadi-pdf
  references it directly.
- No source change. Measured on the 88 corpus and fixture documents: PDF and PNG byte-identical to 3.30.2; staged
  tests and the acceptance report unchanged. `ToSvgViaPdf` gives its clip-path IDs other names (120 of 212 pages);
  what it draws is identical.
- chuvadi-pdf 3.31.1 depends on Chuvadi.Fonts (≥ 1.0.0) instead of its own LiPi copies; 1.1.0 satisfies it.

Font packs (D-195, D-197; claude/layout-fonts-pack-rule5.md):

- New `FontPackSource : IFontSource`: a font source over any Chuvadi.Fonts `IFontFilePack`. `FontPackSource.For(pack)`
  returns one shared source per pack (faces parsed once per process); `new FontPackSource(pack, origin)` a separate
  one. Each face is described from the pack's `FontFileInfo` and parsed on first use.
- The built-in fonts are now `FontPackSource.For(FontPack.Instance)` (the internal `BuiltInFontSource` is gone): the
  same LiPi Sans faces, descriptors and search order.
- Chuvadi.Layout.Fonts is a pure data pack and no longer references this engine. Its `BundledFontSource` is replaced
  by `SubstituteFontPack` (`Files`, `Find`, `FindFamily`, `Open`, `TryOpen`, `ReadAllBytes`, `GetLicenseText`,
  `Instance`). To lay out with it: `options.FontSources.Add(FontPackSource.For(SubstituteFontPack.Instance))` (was
  `options.FontSources.Add(BundledFontSource.Instance)`). The internal `ReadResource` becomes the public
  `SubstituteFontPack.ReadAllBytes`. Same 29 files, byte for byte, and the same face descriptors, so the output is
  unchanged. Pdf and Print can read the files without the engine.

Tamil font slots and table overlap (D-191; claude/layout-tamil-overlap-rule5.md):

- New `CharacterFormat.ComplexScriptRun` (bool?, additive): which characters take the complex-script font, size and
  bold. Null keeps the earlier rule (every character of a script that needs complex shaping). True: every character
  of the run (ECMA-376 17.3.2.26 step 2a). False: as the standard's table classifies the character; Hebrew, Arabic,
  Syriac and Thaana take the ASCII font, and Tamil and the other scripts the table leaves out the High ANSI font, as
  Word does (measured). The space between two complex-script words follows the same choice.
- `w:tblOverlap="never"` (N5): the table placed later still moves down below the earlier one (decision B), now leaving
  the upper table's distance from text (`bottomFromText`) between them, as Word does where it moves a table down
  (calib-overlap O2). Word sometimes overlaps the tables or moves one sideways (docs/DIFFERENCES.md, L-5).

Follow-up rules (D-181; claude/layout-followup-rule5.md). Judged against the file and ECMA-376; where the standard
is silent, against Word or Excel 2021 as measured (A7 calibration). Differences from Word and Excel are listed in
docs/DIFFERENCES.md.

- Right margin (F5): a line may run past the text area only by floating-point noise (1e-6 pt; was 0.01 pt). Word
  wraps a line 0.0008 pt too wide, and so does Layout now (d39).
- Paragraph mark (F6) and pictures (F4): the mark's size counts only for a line with nothing else on it (an empty
  paragraph or an empty last line). A line of text keeps the text's own height (an 11 pt mark no longer raises an
  8 pt line, d41), and a line holding only pictures is exactly their height (it was the picture plus the mark's
  descent, about 3 pt more, d28, d29). Standard silent; follows Word.
- Number-format fill (X2): `*x` repeats any character x across the cell (was only `.`, `-`, `_` and `·`, others drawn
  as space with a `FillApproximated` warning). `TabStop` gets an optional `LeaderCharacter` (additive).
- Default column width (W1): without `defaultColWidth`, baseColWidth × MDW + 5 px as ECMA-376 18.3.1.81 gives it, not
  rounded up to a multiple of 8: 61 px for Calibri 11 (was 64 px, Excel's value).
- Text overflowing past the last used column (F11): printed in full. With no print area, the printed range widens to
  the column where such text ends, and the text continues on the page it runs onto (it was cut at the last used
  column). Standard silent; follows Excel (x03 and x22 now print on 2 pages, as Excel does).
- Substituted workbook fonts (F7c): the maximum digit width of a missing Cambria is real Cambria's (554/1000 em, MDW 8
  at 11 pt), so its columns are as wide as the standard gives; the text is still drawn in Caladea.
- Cambria → Caladea (F1) is no longer flagged metric-compatible (Cambria is 6.5% wider and its lines are shorter): a
  Fidelity `NonMetricFontSubstitution` warning replaces the Info `MetricFontSubstitution` one. The output is unchanged.

Floating tables (d46; plan claude/layout-columns-floating-tables-plan.md, decisions Q1 to Q4 and A, B):

- New `FlowTable.Floating` (`FloatingTablePosition`): a floating table is placed where the file states it (ECMA-376
  17.4.57) and text flows around it on both sides, at least the stated distances away (it was laid out in the flow at
  its horizontal position only). Anchors: the page, the margins or the column across (`TableHorizontalAnchor`); the
  page, the margins or the following paragraph down (`TableVerticalAnchor`); offsets, or relative positions
  (`TableHorizontalAlignment` left, center, right, inside, outside; `TableVerticalAlignment` top, center, bottom,
  inside, outside), the relative one winning except down from the paragraph, where the standard allows only the
  offset. When the file does not state the anchors, the page (the standard's default, not Word's: Q1).
- Where the standard is silent, Word 2021 as measured with calib-floating.docx (Q2):
  - a table anchored to its paragraph that is taller than the space left continues at the top of the next page (or
    column), at the same horizontal position, and the text after it starts there beside it (T5);
  - a table positioned on the page or the margins that reaches above its paragraph is placed first and the text above
    flows around it too (T3; the same passes as for pictures);
  - text keeps the distance away from the outside of the table's right border (T1: 272 + 150 + 0.75 + 9 = 431.75).
- Arun's decisions: a table positioned on the page or the margins is placed exactly there, whole, even past the bottom
  margin (A; Word moves and splits such a table and leaves a near-empty page); when either of two tables does not allow
  overlapping (`AllowOverlap`, from w:tblOverlap; allowed when not stated, 17.4.56), the later one moves down until it
  is clear (B). Text never overlaps a floating table (the distances are minimums), also where Word lets a heading run
  over one (T4).
- Output: of the 88 corpus and fixture documents only d46 changes (lines matched 77.8%, was 33.3%; pixels 13.2%, was
  36.3%; one word on one row falls on the other side of the table in LibreOffice). All calib-floating tables sit where
  Word puts them, except T2 (decision A) and T6 (the standard's anchors, Q1).

Newspaper columns (d22; plan claude/layout-columns-floating-tables-plan.md, decisions Q1 to Q4 of 3 Nov 2026):

- Multi-column sections are laid out in their columns (they were laid out as one column with
  `MultiColumnNotSupported`, which is no longer raised; the constant stays). From the file (ECMA-376 17.6.4): equal
  columns (`FlowSection.ColumnCount`, new `ColumnSpacing`, 36 pt when not stated), unequal columns (new
  `ColumnWidths` of `FlowColumn(Width, SpaceAfter)`), the line in the middle of each gap (new `ColumnSeparator`),
  column breaks (`BreakKind.Column`: the next column, the next page after the last one; a page break in one column as
  before) and sections that start in the next column (`SectionStart.NextColumn`).
- Where the standard is silent, Layout follows Word 2021, measured with calib-columns.docx (Q2):
  - the columns of a section that ends at a continuous section break are balanced (new `BalanceColumns`, default
    true): the region gets the smallest height at which its content still fits; a section ending at a next-page break
    is not balanced;
  - the separator is 0.75 pt black, from the top of the columns to the bottom of the longest column, and not drawn
    before an empty column;
  - after a column break the paragraph mark goes to the next column as an empty line (after a page break it stays,
    as before);
  - space before is kept at the top of a column reached by a column break and suppressed when reached by flow, as at
    the top of a page;
  - a footnote is drawn in the column of its reference, at that column's width; the note area shortens every column;
  - an object positioned relative to the column (`HorizontalAnchor.Column`) uses the column the anchor paragraph is
    in (it used the margins, the same thing in one column).
- A continuous section break with a different column set starts a new region below the previous one on the same page.
  A paragraph split between columns continues from the character where it stopped, so columns of different widths
  rebreak it.
- New `TableFormat.GridFromLayoutWidth` and `PreferredWidthPercent` (Q4): a table whose file gives no column widths
  takes its grid from the width of the column it is placed in.
- New warning `ColumnTooNarrow` (Fidelity): columns narrower than 1 pt are laid out 1 pt wide; more than 45 columns
  (the schema maximum) are cut to 45.
- Output: of the 88 corpus and fixture documents only d22 changes (it now passes against LibreOffice, and matches
  Word within 0.1 pt). One-column documents are unchanged.

Chuvadi.Pdf 3.30.2 in staging:

- `ChuvadiPdfVersion` 3.30.2 (was 3.30.1; 3.30.2 fixes SVG text positions and CFF widths in the PDF reader). No source
  change. Output: the reference corpus report and the SVG pages of the corpus and fixtures are identical to 3.30.1.

C3 (Chuvadi.Pdf 3.30.1 in staging):

- The staged Chuvadi.Layout.Pdf, its tests, the acceptance harness and the viewer use Chuvadi.Pdf 3.30.1
  (`ChuvadiPdfVersion`; was 3.26.0). No source change. Layout.Pdf still registers every face before drawing and draws
  with `DrawShapedRun` only (D-105 holds). Output: the reference corpus report (page counts, text, line geometry and
  pixel scores of all 73 files) and the SVG pages of the corpus and fixtures are identical to 3.26.0.

D-53 notices (C1, C2; no behaviour change):

- THIRD-PARTY-NOTICES.md also names DerivedCoreProperties.txt and DerivedGeneralCategory.txt (UCD 16.0.0) and the
  CLDR paperSize data behind `PaperDefaults` (both under the Unicode License v3 it already carries). The Layout.Pdf
  README points to the HarfBuzz notice shipped in Chuvadi.Pdf.Text.Shaping.

D-116 A5 (substitutes) and the Q6 / Q7 answers:

- Chuvadi.Layout.Fonts adds Gelasio 1.008 (Regular, Bold, Italic, Bold Italic) for Georgia and Selawik 1.01 (Regular,
  Bold, Light, Semilight, Semibold) for Segoe UI: 29 faces, 8,264,644 bytes (+838,008). Selawik Light and Semilight
  both state weight 300; each is found by its own family ("Selawik Light", "Selawik Semilight"), which "Segoe UI
  Light" and "Segoe UI Semilight" map to (tested). Georgia → Gelasio and Segoe UI → Selawik replace Liberation Serif
  and Liberation Sans as the first substitute; both stay non-metric (`NonMetricFontSubstitution`) until measured
  against the real fonts with the new `ManualTests --compare-metrics` (read-only, run on Windows).
- "Noto Sans Tamil" and "Noto Sans Devanagari" map to LiPi Sans Tamil / Devanagari as metric-compatible substitutes
  (measured: identical widths and vertical metrics, Regular and Bold).
- New warning `MetricFontSubstitution` (Info, once per family) for every metric-compatible substitution (Calibri →
  Carlito, Arial → Liberation Sans, Noto Sans Tamil → LiPi Sans Tamil, ...), so no substitution is silent.
- Output: no page or SVG changes in the corpus and fixtures (none asks for Georgia, Segoe UI or Noto); 86 of 88 files
  gain one to five `MetricFontSubstitution` Info warnings.

D-116 A4 (font search order and embedded subset fonts):

- Search order: fonts embedded in the document, then installed fonts (with `AllowSystemFonts`), then `FontSources`,
  then the built-in fonts. An installed family now wins over a packed copy of the same family (it used to be the
  other way round). New `LayoutOptions.PreferBundledFonts` (default false) puts installed fonts last, so the output is
  the same on every machine. `AllowSystemFonts` stays off by default, so nothing changes for callers that leave it off.
- A character missing from an embedded (subset) font is drawn with the full font of the same family from the other
  sources, in search order, and only then with the script fallback, as before. Either way a new warning,
  `EmbeddedFontMissingGlyphs` (Fidelity, once per family), names the family and the first such character; the face
  used is recorded in `FontSubstitutions` (`UsedOrigin` System, Supplied or Bundled).
- No output change in the reference corpus or the fixtures (none has a subset missing a character it uses, and they
  run without installed fonts).

D-115 / D-121 (the importers as their own packages):

- The engine no longer references Chuvadi.Docs or Chuvadi.Sheets. The docx importer is Chuvadi.Layout.Docs
  (`DocsLayout`, `DocsImporter`, `DocsImportOptions`; were `DocumentLayout.OpenDocx`, `DocxImporter`,
  `DocxImportOptions`), the xlsx importer is Chuvadi.Layout.Sheets (`SheetsLayout`, `SheetsImporter`,
  `SheetsImportOptions`; were `DocumentLayout.OpenXlsx`, `XlsxImporter`, `XlsxImportOptions`), and
  Chuvadi.Layout.Documents (`AutoDetectLayout.Open`) keeps the one-call open for every format, encrypted files
  included. `DocumentLayout.Open(Stream)` lays out text and, for a docx, an xlsx or an encrypted Office file, throws
  `LayoutFormatException` naming the package (it used to lay them out).
- New: `DocumentLayout.Open(GridWorkbook, LayoutSourceFormat, importWarnings, options, ct)`, the grid twin of the
  flow overload, so importers outside the engine report their format and warnings.
- The importer tests moved with their code (Chuvadi.Layout.Docs.Tests, .Sheets.Tests, .Documents.Tests); the counts
  add up to the former total plus three new detection tests. No output change: corpus, fixtures, SVG hashes,
  warnings and font reports identical.

D-113 / D-115 (built-in fonts from Chuvadi.Fonts):

- Chuvadi.Layout references the new Chuvadi.Fonts package and adds its 22 LiPi Sans faces to every resolver as the
  built-in fonts, after `LayoutOptions.FontSources` (new `LayoutOptions.UseBuiltInFonts`, default true). Indic text
  and the script fallback no longer need `BundledFontSource.Instance`. The faces report `FontOrigin.Bundled`, as
  before. With `UseBuiltInFonts = false` and no other source, resolving still throws the "No fonts are available"
  `LayoutException`, whose message now names the switch.
- Chuvadi.Layout.Fonts keeps the 20 Office metric-compatible faces (Liberation, Carlito, Caladea); the 22 LiPi files
  and their licence moved unchanged to Chuvadi.Fonts (same bytes, checked by SHA-256). `BundledFontSource.ReadResource`
  is internal (D-115). Tests and samples read LiPi through `Chuvadi.Fonts.FontPack`. The reference corpus font
  configuration lists both font folders.
- No output change: the corpus, the fixtures and their SVG hashes, page counts, warnings and font reports are
  identical.

D-90 (page-dependent field values as text runs):

- Field values (PAGE, NUMPAGES, SECTIONPAGES, DATE, TIME, FILENAME and cached results) are evaluated when the
  paragraph is measured and laid out as ordinary text: shaped by the shaper for their script, with font fallback
  per character and UTF-16 clusters. New test `Page_dependent_field_values_are_shaped_as_text_runs` (a Tamil month
  name and a Tamil file name with an emoji in a header). The unused draw-time field override in `FlowEmitter`
  (one glyph per UTF-16 unit, never called) is removed. No output change: the reference corpus report is identical
  apart from timings.

D-60 (generic names only):

- No app, product or company names in Layout's code comments, docs, tests, samples or fixtures. INTEGRATION.md now
  describes a desktop viewer and a server-side preview service. No personal names or personal paths either: comments and docs
  name the local feed as `%USERPROFILE%\Documents\local-nuget` (the configured value is unchanged), and the cell
  comment in an xlsx test is by "Reviewer". No behaviour, default, output or API changed in this
  step.
- The reference-corpus cases d24, d27 and x18 and the preview scenarios use "Example Medical Center"; their sources and
  LibreOffice 24.2.7.2 references were regenerated (results unchanged: d24 and d27 pass, x18 stays calc-vs-excel).

D-44 (Microsoft Defender scans encrypted OOXML files on open by trying the default password, which can take seconds
before any library code runs):

- The encrypted docx and xlsx tests no longer write or open an encrypted package through a file path: three
  pre-generated packages (`tests/Chuvadi.Layout.Tests/Fixtures/encrypted`, SpinCount 1000) are embedded in the test
  assembly and read through a `MemoryStream`.
- The Viewer and the acceptance harness read the file into memory before their clocks start; the Viewer's `--timeout`
  counts from there and its read time is logged on its own line.

L8 on Chuvadi.Docs 1.6.0 (requires Docs 1.6.0; LAYOUT-INTEGRATION 1.6.0):

- Footnotes: `NoteReferenceInline` and `FlowNote`. A footnote is laid out at the foot of the page that holds its
  reference, under a two-inch separator; a line with references is placed only if its notes fit too. Endnotes follow
  the text at the end of the document. New `LayoutBoxKind.Footnotes`.
- Tracked changes are laid out as accepted (a loaded file goes through `AcceptAllRevisions()`; a `Document` passed in
  directly has its deleted runs and rows skipped). Bookmark, field and comment-range markers, comment references and
  annotation marks take no room. `w:sym` symbols are drawn in their font.
- Text boxes: `FlowTextBox`, `TextBoxInline` (inline) and `AnchoredTextBoxInline` (floating). Floating pictures and
  text boxes now share the `AnchoredObjectInline` base (geometry and wrap); `AnchoredImageInline` keeps its members.
  Fill, outline, insets, vertical alignment and auto-fit; content clipped to the box. New `LayoutBoxKind.TextBox`.
- Floating tables take their horizontal position (alignment or X from the column, margin or page); vertical position
  and wrapping are not applied (warning).
- Embedded fonts: `FlowDocument.EmbeddedFonts`, filled from the document's font table and searched first when
  `LayoutOptions.UseEmbeddedFonts` is on. New warning code `EmbeddedFontUnreadable`.
- POI corpus: 88/95 Word page counts exact (was 86); delins.docx and bib-chernigovka...docx now exact.
- Reference corpus: d42 to d48 (footnotes and endnotes, tracked changes and comments, fields, text boxes, floating
  table, symbols, embedded font); 48 docx and 25 xlsx.

D-40 reference corpus (staging/tests/Chuvadi.Layout.ReferenceCorpus: 41 docx and 25 xlsx with LibreOffice 24.2.7.2
references; REFERENCE-CORPUS.md). Layout fixes it found:

- Space between paragraphs is the larger of the first's space after and the next one's space before, not their sum.
- Line height follows Word: winAscent + winDescent plus the hhea line gap beyond them as leading
  (`FontFace.WordLineMetrics`).
- A paragraph holding only a page break no longer starts the next page with an empty line: the break run is a page
  break character (it was mapped to "page break before"), and the paragraph mark stays with the break.
- Table rows make room for the horizontal border above them; the last row (and a vertical merge reaching it) for the
  table's bottom border.
- A tab draws the leader of the stop it goes to (it took the next stop that had a leader).
- POI corpus: 86/95 Word page counts exact (was 85); drawing.docx now exact, bug59058.docx 56 to 54 pages (Word 52).
- A space between two complex-script words takes the complex-script font and size (it took the Latin slot), so Tamil
  lines are spaced as in LibreOffice.

Chuvadi.Layout.Pdf on Chuvadi.Pdf 3.26.0 (staging/, D-29 pinned packages):

- Indic output is no longer provisional: Chuvadi.Pdf 3.26 matches HarfBuzz 15.0.0 on all 19,641 conformance syllables
  of the nine LiPi Indic scripts.
- `PdfShaper` shapes the whole run and reports Chuvadi.Pdf's HarfBuzz clusters (UTF-16 indices) instead of shaping one
  syllable at a time, so cross-syllable kerning and contextual forms apply (Bengali প্রতিবেদন now matches HarfBuzz).
  The internal `PdfShaper.Syllables` helper is gone.
- Tests: Tamil extraction compares the text exactly (3.26 no longer inserts a space after an /ActualText span), and
  translucency expects sRGB blending (alpha 128 black over white gives 127).

L8 on Chuvadi.Docs 1.5.0 (requires Docs 1.5.0):

- Loaded hyperlinks keep their targets, so PDF and SVG links work for Word files.
- Positional tabs (`w:ptab`): new `TabInline.Positional` (`PositionalTab`: alignment, margin or indent area, leader).
  The engine places them ignoring tab stops. POI ThreeColHeadFoot.docx's header now reads in three columns.
- D-30 for docx: a section without `w:pgSz` uses the culture's paper (Letter or A4), in its orientation.
- The document's default tab stop (`w:defaultTabStop`) sets `FlowDocument.DefaultTabStop`.
- Encrypted packages are opened as documents first; Chuvadi.Docs 1.5.0 rejects non-Word packages, and a workbook
  then opens through Chuvadi.Sheets (the Sheets-first workaround is gone).
- POI corpus: unchanged at 113/130 laid out and 85/95 Word page counts exact (same files as on 6b).

Chuvadi.Layout.Pdf on Chuvadi.Pdf 3.25.0 (staging/, D-29 pinned packages):

- `PdfShaper` shapes with `TextShaper.Shape(FontFace, ...)` on a Chuvadi.Pdf face loaded once per Layout face; CFF and
  collection faces are shaped too. The adapter's own collection extraction (`SfntExtractor`) is gone.
- PDF text carries its source text (ToUnicode, or /ActualText for conjuncts and split vowels): Layout PDFs copy,
  search and extract as written. The text-extraction test runs (no skipped tests).
- Real clipping, translucency (opacity scopes), dash patterns, link annotations (URI and page), character scaling,
  synthetic italic and bold (text matrix and render mode), image crops, and CFF/.ttc embedding. The warnings
  PdfSyntheticItalic, PdfHorizontalScale, PdfTranslucency, PdfImageClip, PdfImageCrop and PdfCffFontNotEmbedded are
  gone; PdfFontNotEmbedded, PdfLinkInvalid and PdfTextNotExtractable are new.
- A test checks Chuvadi.Pdf's `FontFace` metrics against Layout's font core (units per em, glyph count, cmap,
  advances). Indic output is marked provisional until Chuvadi.Pdf 3.26.

L12 support: `LayoutSourceFormat.Html` (reported by Chuvadi.Layout.Markup's `HtmlLayout`);
`DocumentLayout.Open(stream, LayoutSourceFormat.Html)` explains that HTML is laid out by the add-on. A test now awaits
its background page-count task (xUnit1031).

D-37: the projects that take chuvadi-pdf as packages moved to `staging/` (`staging/src/Chuvadi.Layout.Pdf`,
`staging/tests/Chuvadi.Layout.Pdf.Tests`, `staging/tests/Chuvadi.Layout.Acceptance.Tests`,
`staging/samples/Chuvadi.Layout.Acceptance`, `staging/samples/Chuvadi.Layout.Viewer`), so CI's pure-BCL check needs no
exemption. No code changed. They return to `src/`, `tests/` and `samples/` with ProjectReferences when chuvadi-pdf
joins the monorepo.

L8 on Chuvadi.Docs 1.4.0 with Phase 6b (requires the Phase 6b bundle):

- **Pictures are the document's image runs**, loaded or built: in body, nested tables, headers and footers, at their
  exact run. The anchor-text heuristic, `DocxImportOptions.AnchorLoadedImages` and the ImageAnchorApproximated
  warning are gone.
- **Floating pictures** carry:
  - relative sizes;
  - alignment, then percentage, then point positions, with margin frames turned into page offsets;
  - simple positions;
  - wrap side, polygon and the four distances.
- **Crops** are applied (new `ImageCrop` on `ImageInline` and `AnchoredImageInline`). Rotation and flips warn
  (DrawingApproximated). Linked pictures draw a placeholder of their size.
- **Apache POI corpus:** 85 of the 95 Word-saved documents now match Word's page count (was 84). issue_51265_3.docx
  draws its three header pictures and four body pictures on one page, as Word does.

L7 on Chuvadi.Sheets 1.7.0 (requires Sheets 1.7.0; the importer no longer builds against 1.6.1).

- **Rich-text cells.** Each run gets its own font, size, bold/italic, underline, strike, super/subscript and
  colour, over the cell font. Theme-scheme run fonts resolve to the theme's fonts.
- **Cell hyperlinks.** External targets become links. Places in the workbook become link anchors
  (`GridCell.HyperlinkLocation`).
- **Repeat-fill number formats** (`FillIndex`). Accounting formats put the currency at the cell's left edge and the
  number at its right edge. Fill characters '.', '-', '_' and '·' are drawn as leaders (`GridCell.FillCharacter` /
  `FillIndex`).
- **Comments.** "At end of sheet" prints a "Cell: / Comment:" list after the sheet's pages. "As displayed" prints
  the shown comments in their boxes.
- **Header and footer pictures** (&G) are drawn where the code is (`GridPageSetup.Pictures`, keyed by Excel's
  shape ids).
- **Chart sheets** print one page each, in tab order, with the chart placeholder filling the printable area.
- **Load warnings.** Chuvadi.Sheets' load warnings, such as cells outside the grid, are reported.
- **Strict OOXML** and part names in any case or with '\' separators now read.
- **Apache POI corpus** (353 workbooks): 330 lay out (15,437 pages), up from 329 (14,506 pages). The other 23
  fail cleanly:
  - 14 fuzzed, truncated or corrupt packages;
  - 4 DTD/XML-bomb probes;
  - 3 encrypted or legacy OLE files;
  - a sniffing reject;
  - one 1,048,576-character cell over `MaxCharactersPerBlock`.

L10 support in the core:
- `DocumentLayout.Open(FlowDocument, LayoutSourceFormat, importWarnings, options, ct)` lets add-on importers report
  their format and warnings.
- `DocumentLayout.Open(stream, LayoutSourceFormat.Markdown)` points to Chuvadi.Layout.Markup.
- The Viewer and the acceptance harness lay out .md files through Chuvadi.Layout.Markup.

L8: docx importer (requires Chuvadi.Docs 1.4.0).

- **`DocxImporter` / `DocumentLayout.OpenDocx` / `DocumentLayout.Open(Document)`.** Documents are read with
  Chuvadi.Docs and laid out the way Word lays them out, from Chuvadi.Docs' effective formatting. Values are never
  altered. `DocumentLayout.Open(Stream)` sniffs .docx by its main part, and opens encrypted documents when
  `LayoutOptions.Password` is set (a workbook is tried first, then a document).
  - **Sections.** Page size, orientation, margins (an "exact" top or bottom margin too), gutter, mirror margins,
    start type, page-number format and restart.
  - **Headers and footers.** Default, first-page and even-page slots, with Word's linking rules.
  - **Text watermarks.** Drawn behind the text as rotated glyph outlines (new `FlowSection.Watermark`).
  - **Paragraphs.** Alignment, indents, spacing (auto spacing too), line spacing, keep and widow settings, page break
    before, tabs with leaders, borders, shading, contextual spacing, list labels from `GetListLabels`.
  - **Runs.** Fonts per script, with theme fonts; sizes and bold/italic per script; all underline styles and
    colours; strikes; theme colours with tint/shade; automatic colour, white on dark shading; highlight and shading;
    caps; super/subscript; spacing; scaling; kerning; baseline shift; hidden text (`IncludeHiddenText`).
  - **Breaks, tabs and fields.** PAGE, NUMPAGES and SECTIONPAGES are computed; other fields show their saved result.
    Hyperlinks are carried.
  - **Tables.** Grid widths, spans, legacy horizontal merges, vertical merges, resolved cell borders and shading,
    cell margins, row heights and rules, header rows, cant-split rows, hidden rows, nested tables, ragged rows.
  - **Images.** Inline and floating, with anchors, alignment, offsets and wrapping. Loaded pictures are anchored
    approximately (Chuvadi.Docs 1.4.0 does not keep them in the paragraph model), with warning
    ImageAnchorApproximated.
  - **Hints.** The page count Word recorded is the initial estimate, and the core title becomes the document title.
  - **Limits.** They map onto Chuvadi.Docs' reader limits, and its security-limit exceptions become
    `LayoutLimitExceededException`.
- **Acceptance harness.** Docx files are now compared. A new `--layout-only` mode lays out sources without a
  reference PDF. Unexpected exceptions are reported as CRASH and the run continues.
- **Apache POI corpus.** All 130 .docx files: 113 lay out (426 pages) and 17 fail cleanly with format or limit
  errors. Of the 95 saved by Word, 84 match Word's recorded page count exactly and 5 are one page off.

L7 checked against docs/Chuvadi.Sheets/LAYOUT-INTEGRATION.md (Sheets 1.6.1). These differences were
fixed:
- **Right-to-left sheets** (`sheetView/@rightToLeft`): column A is printed at the right, by mirroring
  the printed block (`GridSheet.RightToLeft`). Explicit left and right alignments are mirrored with
  their cells (UnsupportedFeature note). Headers and footers are not mirrored.
- **`zeroHeight`**: rows are hidden unless the file shows them (`GridSheet.RowsHiddenByDefault`).
- **"Show formulas" view**: prints `=formula`, left-aligned, instead of the value.
- **Icon sets**: drawn at the cell's left edge as simplified vector icons, with warning
  IconSetApproximated.
  - Arrows, traffic lights, signs, symbols, flags, ratings, boxes, quarters, stars and triangles are
    covered.
  - `ShowValue = false` hides the value, and the text is kept clear of the icon.
  - New model: `GridCell.Icon` (`GridIcon`).
- **Printer-specific paper codes** (no standard size) fall back to the D-30 culture paper, no longer
  Letter.
- **Flipped connectors and lines** run between the flipped corners. Flipped pictures warn
  (DrawingApproximated). New model: `GridDrawing.FlipHorizontal` / `FlipVertical`.

Viewer and integration (D-30, D-31).

- **`LayoutSvg`** (`Chuvadi.Layout.Drawing`). A pure-BCL SVG writer for pages and display lists.
  - Glyphs are drawn from their TrueType outlines (defs plus `<use>`), so the page looks the same in every
    browser and WebView2 without the font installed.
  - An invisible text layer gives selection, copy and find.
  - Links are filtered to `AllowedUriSchemes` (http, https, mailto by default).
  - Internal links go to `PageLinkHref` / `AnchorHref`.
  - Also: image crops, clips, dashes, translucency, an `ImageHref` hook for hosted images, an `IdPrefix` for
    inlining several pages, responsive sizing, cancellation, and output warnings SvgCffFontAsText,
    SvgImageFormat and SvgLinkDropped.
  - The output never contains script, event attributes or external references the caller did not ask for.
- **Chuvadi.Layout.Pdf.** `ToSvg` now uses `LayoutSvg` (settings: `LayoutPdfOptions.LayoutSvg`). The
  chuvadi-pdf route is kept as `ToSvgViaPdf`: it showed the wrong characters in browsers, because shaped
  glyphs have no ToUnicode.
- **D-30 paper default.** `PaperDefaults.ForCulture` / `PageForCulture` give Letter for the Letter regions
  and A4 elsewhere.
  - `XlsxImportOptions.DefaultPaperSizeCode` is now `int?`: null follows the culture, and a value overrides it.
  - `TextImportOptions.Page` is now `PageGeometry?`: null follows the culture.
- **`LayoutLimits.ForUntrustedInput()`.** Preset limits for server-side rendering of attachments.
- **Background resolve.** `LaidOutDocument.ResolvePageCount` releases the document lock after each page,
  so `GetPage` calls from another thread interleave with it.
- **`samples/Chuvadi.Layout.Viewer`.** Opens any docx, xlsx or txt and writes per-page SVG and PNG, a lazy
  `index.html` and a report.
  - Options: page ranges, password, culture, system fonts, `--untrusted` limits and `--timeout`.
  - Exit codes: 0 done, 1 unreadable, 2 bad arguments, 3 cancelled, 4 limit exceeded.
- **`docs/Chuvadi.Layout/INTEGRATION.md`.**
  - Desktop viewer (web view): lazy SVG per page, background page count, virtual host, provisional pages.
  - Server-side previews: PNG, memory-only, untrusted limits, timeouts, DPI and concurrency sizing, error
    mapping.

D-29: Chuvadi.Layout.Pdf, its tests and the acceptance harness take chuvadi-pdf as version-pinned
packages (3.22.1, from `src/Chuvadi.Layout.Pdf/ChuvadiPdf.props`) from the local NuGet feed. Each of
those projects has its own `nuget.config` naming the feed. The `ChuvadiPdfRoot` source-clone
references are gone, and the adapter tests use the fonts bundled in Chuvadi.Layout.Fonts.

L7: xlsx importer (requires Chuvadi.Sheets 1.6.1).

- **`XlsxImporter` / `DocumentLayout.OpenXlsx`.** Workbooks are read with Chuvadi.Sheets and printed
  the way Excel prints them. `DocumentLayout.Open(Stream)` now sniffs .xlsx (also when part names use
  `\`). It also opens an encrypted workbook when `LayoutOptions.Password` is set.
  `DocumentLayout.Open(Workbook)` takes an already loaded workbook.
  - **Cells.**
    - The displayed text comes from Chuvadi.Sheets' number formatter. Values are never altered.
    - The number format's [colour] is applied.
    - "Show zeros" off and the "print errors as" setting (blank, `--`, `#N/A`) are honoured.
    - Formatted empty cells print their fill and borders.
    - Cells are typed as text, number, boolean or error.
  - **Styles.**
    - The effective style is the cell's, then the row's, then the column's.
    - Fonts, theme and indexed colours, underline, strikethrough, superscript and subscript.
    - Solid fills. Pattern and gradient fills are drawn as one blended colour, with the
      FillApproximated warning.
    - All 13 border styles, including diagonals.
    - Alignment, wrap, shrink, indent and rotation (rotation is still drawn horizontally).
  - **Sheet.** Column widths (with `baseColWidth`), row heights, hidden rows and columns, merges, and
    hidden sheets (skipped by default).
  - **Page setup.**
    - Paper: the file's code, or `DefaultPaperSizeCode` when none is stated (code 0 counts as none).
    - Orientation, margins, scale, fit-to (0 means automatic), centring, gridlines, headings, page
      order and first page number.
    - Odd, even and first headers and footers, with their flags.
    - Black-and-white printing (no fills, black text and borders).
    - Draft printing (no gridlines and no drawings).
    - Print areas, including whole columns `A:C` and whole rows `1:5`, print titles, and manual page
      breaks.
  - **Conditional formats.**
    - Evaluated by Chuvadi.Sheets over every formatted cell in the used range, including empty cells,
      so zebra stripes print.
    - Applied: fills, fonts, borders, number formats, colour scales and data bars.
    - Icon sets are not drawn (warning).
    - Unevaluable rules give the ConditionalFormatNotEvaluated warning.
  - **Drawings.**
    - Pictures (with crop), shapes (rect, roundRect, ellipse and lines, with fill, outline and text)
      and groups, clipped to each page.
    - The printed range extends to include them.
    - Charts are drawn as labelled placeholders (ChartPlaceholder warning).
    - Rotation is not applied (DrawingApproximated warning).
- **Grid IR additions:**
  - `GridCellStyle.BorderDiagonalUp` and `BorderDiagonalDown`;
  - `GridCell.DataBar` (`GridDataBar`);
  - `GridSheet.BaseColumnWidth` and `GridSheet.Drawings` (`GridDrawing`, `GridAnchorPoint`,
    `GridDrawingKind`).
- **`LayoutImage.FromEncoded`** detects PNG, JPEG, GIF, BMP, TIFF, EMF, WMF and SVG, and reads the
  pixel size from the header.
- **New warning codes:** DrawingApproximated, ChartPlaceholder, FillApproximated and
  ConditionalFormatNotEvaluated.

L11: text beside floating objects, nested tables across pages, performance, acceptance harness.

- **Performance**: the first page of a long table no longer waits for the whole table, because rows
  are measured on demand. Faster lookups for Unicode properties, scripts and glyph ids, plus
  line-breaking fast paths, make paragraph measurement about twice as fast. DESIGN.md section 13 has
  the timings and budgets.
- **Acceptance harness** (`samples/Chuvadi.Layout.Acceptance`, outside Chuvadi.slnx like the PDF
  adapter):
  - Compares each corpus file with its Word or Excel reference PDF: page count, per-page text and
    line positions.
  - Writes a Markdown and a TSV report.
  - `--self-test` checks the harness itself.

- **Square, tight and through wrapping**: text flows beside floating images line by line instead of
  being moved below them.
  - Each row takes the free space beside the object and its wrap distances.
  - `AnchoredImageInline.WrapSide` (OOXML wrapText): both sides (the left space, then the right
    space, of each row), left only, right only, or the larger side.
  - Tight and through follow `AnchoredImageInline.WrapPolygon` (OOXML wp:wrapPolygon, given in
    points) row by row; without a polygon they use the rectangle.
  - Through does not fill gaps inside the polygon; the TextWrapApproximated warning says so.
  - Spaces narrower than 18 pt are skipped. When a row has no usable space, text continues below
    the object.
  - Paragraphs beside an object continue on the next page from the exact character where they
    stopped. Widow and orphan control count rows, and a row's pieces stay on one page.
  - Page- and margin-relative objects anchored lower on the page also push aside the text above
    their anchor: the page is laid out again with them placed first.
  - Tables next to an object are placed below it, with the TextWrapApproximated warning.
- **Nested tables split across pages** between their rows. The outer row splits with them. A single
  nested row is still not split.

L6: headers and footers, fields, floating images.

- **Headers/footers** (`FlowSection.HeadersFooters`):
  - Default, first-page (`DifferentFirstPage`) and even-page (`DifferentOddEven`) parts; each part
    inherits from earlier sections as in OOXML.
  - Paragraphs and tables; laid out per page at the header/footer distances.
  - A tall header pushes the body down and a tall footer pushes it up.
  - Header and Footer boxes.
- **Fields** evaluated per page: PAGE (section number format: decimal, roman, letters), NUMPAGES,
  SECTIONPAGES, DATE/TIME (`LayoutOptions.Now`, .NET format string), FILENAME
  (`LayoutOptions.DocumentName`); other fields show their cached result.
  - Pages drawn before the page count is final are `IsProvisional` (warning ProvisionalPageCount).
  - `LaidOutDocument` rebuilds them on request once the count is final.
- **Floating images** (`AnchoredImageInline`):
  - Positioned relative to page, margin/column or paragraph, by offset or alignment
    (start/centre/end).
  - Appear on the page of the anchor paragraph's first line.
  - Behind-text images paint under the text and in-front images over it; neither moves text.
  - Top-and-bottom wrapping moves text below the image (with its distances).
  - Square/tight/through wrapping was laid out as top-and-bottom in L6; L11 flows text beside
    the object.
- **Paragraph decorations**: shading and borders are now drawn in headers, footers and table
  cells, and border spacing counts there too.

L5: flow tables.

- **Grid**: column widths from w:tblGrid; missing widths share the remaining width equally; column
  spans; table indent and alignment (left/centre/right).
- **Cells**: margins (table defaults and per-cell overrides); paragraphs and nested tables; space
  before/after inside cells; vertical alignment top/centre/bottom; shading.
- **Rows**: height rules auto/at-least/exact (exact clips).
- **Vertical merges**: restart cells span their rows; the last spanned row grows when the merged
  content needs more room.
- **Pagination**:
  - Header rows (w:tblHeader, the leading run) repeat on every continuation page.
  - Rows that do not fit split at item boundaries and continue on the next page.
  - Rows that cannot split (w:cantSplit, exact height, vertical merges) move whole when they fit on a
    fresh page.
  - Nested tables were kept together in L5; L11 splits them between rows.
  - `MaxNestingDepth` is enforced.
- **Borders**: table outer and inside borders with per-cell overrides; each edge is drawn once;
  continuation pages draw a top edge; merged cells draw no inner edges; double borders.
- **Output**: Table and TableCell boxes with source paths; extracted text has tab-separated cells
  and one line per row.

L4: grid engine (Excel printing).

- **Grid IR** (`Chuvadi.Layout.Model`):
  - `GridWorkbook`, `GridSheet`: sparse cells; Normal font; default width/height; columns and rows
    with hidden flags; merges; print areas; print titles; manual row/column breaks.
  - `GridCell`: displayed text as Excel shows it (never recalculated), value kind, rich-text runs,
    hyperlink.
  - `GridCellStyle`: font, fill, borders, horizontal/vertical alignment, wrap, shrink-to-fit, indent,
    rotation.
  - `GridPageSetup`: paper, orientation, Excel default margins, header/footer margins, scale,
    fit-to-page width/height, centring, gridlines, headings, page order, first page number,
    odd/even/first headers and footers, align-with-margins, scale-with-document.
  - Helpers: `CellRange`, `CellAddress` (A1 parse/format).
- **Geometry**: Excel column widths from the max digit width (ECMA-376 18.3.1.13). Default columns
  derived from baseColWidth are rounded up to a multiple of 8 px (Calibri 11 → 64 px). Stored or
  default row heights; rows without a stored height grow to fit wrapped text.
- **Pagination**:
  - Print areas (each separately) or the used range.
  - Fit-to-page: largest whole percent, 10–100%, at which the area fits; manual breaks are ignored
    when fitting. Otherwise scale 10–400%.
  - Bands across and down; manual breaks; print titles repeated on later pages and counted in the
    available space.
  - Page order down-then-over or over-then-down; hidden rows, columns and sheets skipped.
  - Page numbering continues across sheets unless a first page number is set.
  - The page count is final at open; cells are laid out only for the page requested.
- **Cells**:
  - General alignment (numbers right; text left; booleans and errors centred); left, centre,
    right, fill, justify, centre-across, distributed; indent (3 × MDW per level).
  - Wrap; shrink to fit; `####` for numbers that do not fit.
  - Text spills into empty neighbours in the direction of its alignment and is clipped at
    non-empty ones.
  - Vertical top/centre/bottom; merged cells drawn once across their range.
  - Paint order: fills → gridlines → headings → text → borders. Gridlines are suppressed inside
    merges; printed row/column headings.
- **Headers/footers**: Excel codes &L &C &R, &P (±n), &N, &D, &T, &F, &Z, &A, &"font,style", &nn,
  &B, &I, &U, &E, &S, &X, &Y, &K (RGB), &&. Multi-line sections; anchored to header/footer margins;
  scale with the document. &G pictures warn.
- `DocumentLayout.Open(GridWorkbook)`. Limits: MaxCellsPerSheet, MaxPages. Rotated text warns.

L3: flow engine.

- **Entry points**: `DocumentLayout.Open(FlowDocument)`, `Open(Stream, LayoutSourceFormat)` (sniffs ZIP Office /
  OLE / text), `OpenText(Stream | string, TextImportOptions)`. Inputs are read into memory and never
  modified; nothing is written to disk.
- **LaidOutDocument**: lazy pages.
  - `GetPage` lays out from the nearest checkpoint; LRU page cache.
  - `PageCount`: estimate until `IsPageCountFinal`; `ResolvePageCount`.
  - `GetPages`, `FontSubstitutions`, `Warnings`, `Source`.
  - Calls serialise internally.
- **LaidOutPage**: `DisplayList`, `Boxes` (paragraph/line/image with source paths), `GetText()`,
  `PageLabel`, `IsProvisional`.
- **Display list** (D-17, `Chuvadi.Layout.Drawing`):
  - Ops: `GlyphRunOp` (face, size, positioned glyphs, source text, colour, synthetic bold/italic,
    horizontal scale), `FillRectOp`, `StrokeLineOp` (dashes), `PathOp`, `ImageOp`,
    `PushClipOp`/`PopClipOp`, `LinkOp`.
  - Supporting types: `LayoutColor`, `LayoutRect`.
  - `LayoutDisplayList.GetUsedGlyphs()` for subsetting.
- **Flow IR** (`Chuvadi.Layout.Model`): `FlowDocument`, sections (`PageGeometry`, start type, page
  numbering), paragraphs (`ParagraphFormat`, list labels), inlines (`TextRun` with hyperlinks,
  `TabInline`, `BreakInline`, `FieldInline`, `ImageInline`), effective `CharacterFormat` (ASCII /
  high-ANSI / East Asian / complex-script font slots and sizes, bold/italic per slot, underline styles,
  strike, double strike, colour, highlight, caps, small caps, super/subscript, spacing, scale, kerning
  threshold, baseline shift, hidden). Table and header/footer types are defined for L5/L6.
- **Paragraph layout**:
  - Per-character font slots with per-code-point fallback; shaping through `IShaper`.
  - Greedy first-fit line breaking on UAX #14 opportunities; trailing spaces hang; emergency breaks
    at cluster boundaries; soft hyphens shown only at a break.
  - Tabs: left/centre/right/decimal with leaders; default stops; custom stops clear defaults to
    their left; implicit stop at a hanging indent.
  - Indents; alignment left/centre/right/justify (last line ragged; lines ending in a line break
    stretched; only spaces after the last tab)/distribute.
  - Line spacing multiple/exact/at-least using Windows (Word) font metrics.
  - Space before/after (added, contextual spacing).
  - Paragraph shading and borders; top and bottom borders take their width plus spacing.
- **Pagination**:
  - Widow/orphan control; keep with next (chains); keep lines together; page break before; page and
    column breaks.
  - Space before suppressed at the top of a page reached by flow.
  - Sections: new page, continuous (same page size), odd/even (blank page inserted).
  - Page numbering restarts and formats (decimal, roman, letters); mirror margins; gutter.
  - Multi-column sections warn and lay out as one column.
- **Rendering details**: underline and strike from the font's post/OS/2 metrics; highlight behind
  text; inline images; EMF/WMF/other formats as placeholder boxes with `ImagePlaceholder`.
- **Plain text**: BOM detection (UTF-8/16/32), UTF-8 with Latin-1 fallback, one paragraph per line, tab
  size in characters, form feed = page break. Default font Courier New 10 pt (→ Liberation Mono).
- **Limits**: MaxPages, MaxBlocks, MaxCharactersPerBlock, MaxLayoutBytes (measurement cache),
  MaxSourceBytes. Cancellation is checked per paragraph and per page.
- **Warning codes**: `LayoutWarningCodes` (ComplexScriptNotShaped, BidiNotSupported,
  MultiColumnNotSupported, NonMetricFontSubstitution, ImagePlaceholder, ContentTallerThanPage,
  UnsupportedFeature, ProvisionalPageCount).
- **ManualTests**: `--preview <folder>` writes diagnostic SVG pages with glyphs drawn from their
  TrueType outlines, plus "-boxes" overlays and a font/warning report per scenario.

L2: text segmentation and shaping.

- **LineBreaker**: UAX #14 revision 53 (Unicode 16.0), rules LB1–LB31, including LB28a for Brahmic
  orthographic syllables.
  - `GetOpportunities` returns NoBreak / Allowed / Mandatory per UTF-16 position.
  - Passes the complete Unicode `LineBreakTest.txt`.
- **GraphemeClusters**: UAX #29 revision 45 extended grapheme clusters, including GB9c (Indic
  conjuncts) and GB11 (emoji ZWJ sequences). Passes the complete `GraphemeBreakTest.txt`.
- **UnicodeTextProperties**: Line_Break, Grapheme_Cluster_Break, Indic_Conjunct_Break, East Asian
  wide, Extended_Pictographic and combining-mark lookups, generated from UCD 16.0.0 by
  `docs/Chuvadi.Layout/tools/gen_textprops.py`.
- **Shaping**: `IShaper`, `ShapedGlyph`, `ShapingOptions` (script, language, kerning, ligatures).
  - `SimpleShaper`: cmap + pair kerning; default-ignorable characters produce no glyph; declines
    complex scripts.
  - `LayoutOptions.Shaper` takes a complex-script shaper (PdfShaper from Chuvadi.Layout.Pdf).
- **ScriptItemizer**: script runs with Common/Inherited resolved to their neighbours.
- `THIRD-PARTY-NOTICES.md` carries the Unicode License v3 for the generated tables.

L1: font core and font resolution.

- **FontFace**: parses TrueType, OpenType/CFF and TrueType collections (`.ttc`/`.otc`, by face index).
  - Identity: legacy and typographic family/subfamily, full and PostScript names, version, weight,
    width, italic, fixed pitch, embedding rights (fsType).
  - Metrics: head/hhea/OS/2/post metrics (Windows, hhea and typographic line metrics; underline;
    strikeout; x-height; cap height).
  - Characters and advances: cmap formats 0/4/6/10/12/13 with the Windows Symbol fallback;
    advance widths; `hdmx` device widths.
  - Pair kerning: GPOS `kern` lookups (pair adjustment formats 1 and 2, extension lookups), falling
    back to the legacy `kern` table.
  - Every read is bounds-checked; malformed fonts throw `FontFormatException`; damaged kerning data
    degrades to no kerning.
- **Excel max digit width**: `FontFace.MaxDigitWidthPixels(size, dpi)`, per ECMA-376 18.3.1.13
  (hdmx when present, otherwise floored unhinted advances). Reproduces Calibri 11 → 7 px and
  Arial 10 → 7 px.
- **Font sources**: `IFontSource`, `FontFaceDescriptor`.
  - `MemoryFontSource` (caller bytes).
  - `DirectoryFontSource`: lazy scan that reads only directories and name/OS/2/head; unreadable
    files are skipped.
  - `SystemFontSource`: Windows, macOS and Linux font directories; opt-in only.
- **FontResolver**: resolution order is family across sources → substitutes → generic class →
  last resort. Per-code-point script fallback via `ResolveForCodepoint`.
  - Style matching follows CSS Fonts 4 for style and weight; synthetic bold/italic flags.
  - `ReportedSubstitutions`: each substitution reported once, with match kind, metric
    compatibility, origin and script.
- **FontSubstitutionTable**: editable family, generic, script and last-resort rules.
  `CreateDefault()` maps Arial/Times New Roman/Courier New/Calibri/Cambria to metric-compatible OFL
  substitutes and the Indic scripts to LiPi Sans.
- **EmbeddedFontObfuscation**: ECMA-376 17.8.1 de-obfuscation of embedded `.odttf` fonts. The input
  is never modified.
- **UnicodeScripts**: Script property lookup generated from UCD 16.0.0, plus Indic, right-to-left and
  complex-shaping classification.

L0: scaffold.

- `LayoutOptions`: font sources, system fonts opt-in, embedded fonts, substitution table, limits,
  culture, clock, document name, password, page cache.
- `LayoutLimits`: pages, cells per sheet, blocks, nesting depth, resource bytes, layout bytes,
  characters per block.
- `LayoutWarning` with severities.
- Exception hierarchy: `LayoutException`, `LayoutFormatException`, `FontFormatException`,
  `LayoutLimitExceededException`.

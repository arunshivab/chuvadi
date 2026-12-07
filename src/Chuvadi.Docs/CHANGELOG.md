# Chuvadi.Docs — Changelog

## 2.5.0 (2026-12-08)

Reads OpenDocument text: `Document.LoadOdt` (.odt, .ott, .fodt), with LibreOffice's tracked changes as Docs revisions (D-429 Q11b), password-protected files included (all three kinds of ODF encryption, Q-ODT1). Text stored exactly as set, with U+000B written as Word's line break (Q16). `ExtractText` reads notes and comments when asked (D-16). Table cells say which grid slots are covered. `Paragraph.Add(Run)` appends a run you built. Strings and colours you set are checked where you set them; values read from a file are kept as they are. A new safe limit refuses an element with more than 1,000 attributes (D-S4). Everything else reads and writes as in 2.4.1.

### New

- **`Document.LoadOdt(Stream, DocxReaderOptions?, CancellationToken)` and `LoadOdt(string path, …)`**: an OpenDocument text file as an editable `Document` (read-only support; .odt is not written). See the README, "Read OpenDocument text".
  - **Read:** named and automatic styles with inheritance; lists and outline numbering; tables with spans, covered cells, widths, heights, shading, borders and padding; pictures and text boxes, as characters or floating; master pages as sections with page setup, headers and footers (left and first page); footnotes and endnotes; comments; bookmarks; links (kept exactly, never followed); fields' shown text, with page number and count as fields; document properties.
  - **Tracked changes:** insertions, deletions (the ODF 1.2 deletion point with its content, and LibreOffice 7.6's deletion range), paragraph breaks, table rows, and format changes become `RevisionMark`s with author and date; `TrackRevisions` follows the file. A deletion of several paragraphs inside a paragraph splits it as Word holds it: the first deleted paragraph's mark is deleted, the middle ones follow whole, the last one's text starts the rest. ODF does not record the formatting before a format change, so a format change's old format is the current one: rejecting it changes nothing.
  - **Defaults where the file says nothing:** LibreOffice's (Liberation Serif 12 pt; its "Heading" and "Text body" styles when a style names them as parent without defining them; a heading without a style uses its level's heading style; a link without a style looks like LibreOffice's "Internet Link").
  - **Limits:** every `DocxReaderOptions` limit applies as to .docx (package, parts, entries, ratio, XML depth, elements, nesting depth) plus cancellation. Repeated rows and cells count as elements, so a "repeat 100,000,000 rows" table is refused at `MaxElements`, in well under a second. Text boxes count four nesting levels, as in `Load`.
  - **Refused, with `DocxFormatException` naming why:** not OpenDocument; another kind of OpenDocument (spreadsheet, presentation…); malformed XML or a DTD.
  - **Not read:** shapes without text, embedded objects without a replacement picture, SVG pictures without a raster alternative, linked pictures, forms. Missing or unreadable pictures and optional parts are listed in `SkippedParts`.
- **Word's "password to modify" and "read-only recommended"** (`w:writeProtection`, D-437, with the names aligned with Chuvadi.Sheets by D-440):
  - **Kept:** a loaded document now carries the element exactly as the file has it, every attribute and its order, so a document that passes through Docs still asks for its modify password. Before 2.5.0 it was dropped on save; found on a real Word file with both a password to open and a password to modify.
  - **New API:**
    - `Document.WriteProtection`: `HasPassword`, `ReadOnlyRecommended`, `AlgorithmName` and `SpinCount`;
    - `SetWriteProtection(string? password, bool readOnlyRecommended = false)`, which writes Word's own form: iterated SHA-512, 100,000 rounds and a random 16-byte salt;
    - `RemoveWriteProtection()`;
    - `CheckWriteProtection(string password, int? maxSpinCount = 500,000)`.
  - **Same names in Chuvadi.Sheets** (D-440), which adds Excel's `userName`.
  - **Checking** works for both the legacy (`cryptAlgorithmSid`, `hash`, `salt`) and the newer (`algorithmName`, `hashValue`, `saltValue`) attributes, with SHA-512, SHA-384, SHA-256, SHA-1 and MD5.
  - **Verified against Word:** the hash Microsoft Word stored for "test123" checks out, and a wrong password does not. Word hashes the password to modify as the password itself (UTF-16LE), not through its legacy key.
  - **Rule 5:** a saved document now keeps the password to modify that it used to lose.
- **Word's "restrict editing"** (`w:documentProtection`, D-441):
  - **Kept:** a loaded document now carries the element exactly as the file has it, so a protected document stays protected after passing through Docs. Before 2.5.0 it was dropped on save.
  - **New API:**
    - `Document.DocumentProtection`: `Mode`, `Enforced`, `HasPassword`, `AlgorithmName` and `SpinCount`;
    - `CheckDocumentProtection(string password, int? maxSpinCount = 500,000)`;
    - `RemoveDocumentProtection()`.
  - **Fixed: `Protect()` hashes the password as Word does,** through Word's legacy 32-bit password key, bytes reversed, as hex (ECMA-376 Part 1, §17.15.1.29). Before 2.5.0 it hashed the plain password, which Word does not accept: Word refused the right password on a document Docs had protected. The element's attributes and their order are unchanged.
  - **The check also accepts what Docs 2.4 and earlier wrote,** so those documents' owners are not locked out.
  - **The legacy key was verified three ways:**
    - against the standard's worked example ("Example" gives 0x64CEED7E);
    - against the shift-register rule that every row of Word's matrix follows;
    - against LibreOffice's own table (`GetWordHashAsUINT32`). Its high word agrees on every entry except one (row 7, entry 2: LibreOffice has 0x8FA6, the rule gives 0x0F6D): a LibreOffice typo, and the rule shows ours is right. LibreOffice's low word is the older .doc method, so it was not used as an oracle there.
  - **Full-hash vectors** come from a second, separate implementation.
  - **Rule 5:** a protected document keeps its protection on save, and `Protect()` output now opens in Word with its password. Not yet confirmed against a file Word itself protected; Arun will supply one.
- **Password-protected .odt** (Q-ODT1, D-436): `LoadOdt(Stream, string? password)`, `LoadOdt(Stream, string? password, DocxReaderOptions?, CancellationToken)` and the same for a path. All three kinds of OpenDocument encryption are read:
  - **AES-CBC with PBKDF2** (ODF 1.2 and later; LibreOffice's default since 3.5). AES-256 is what LibreOffice writes; AES-128 and AES-192 are read too.
  - **Blowfish CFB with PBKDF2** (ODF 1.0 and 1.1; OpenOffice.org, and LibreOffice saving as ODF 1.1).
  - **"Wholesome" AES-256-GCM with Argon2id** (LibreOffice 24.2 and later, experimental): the whole package in one entry. AES-GCM on single entries is read too.
  - **Older passwords, as LibreOffice tries them:** the Windows-1252 encoding StarOffice used; the faulty SHA-1 of LibreOffice before 6.1 (tdf#114939, 52- to 55-byte passwords), which was reproduced exactly and checked against LibreOffice's own digest; and the unnamed SHA-256 start key of LibreOffice 3.6 and earlier.
  - **Written here, as the BCL has none:** Blowfish, BLAKE2b and Argon2id (version 0x13), plus that faulty SHA-1, all pure C#. Each was checked against independent implementations: the RFC 9106 and RFC 7693 vectors; Python's hashlib; the reference libargon2; LibreOffice's own Blowfish and SHA-1; and Schneier's published Blowfish vectors. AES-CBC, AES-GCM, PBKDF2 and the SHA family are the BCL's.
  - **Errors:**
    - no password: `DocxPasswordRequiredException` "This file is encrypted; supply a password to read it.";
    - a wrong one: "Incorrect password.";
    - encryption outside these kinds: "The document's encryption is not supported: …", naming it;
    - damage after the password checked out: `DocxFormatException`.
  - **New limits:**
    - `DocxReaderOptions.MaxArgon2MemoryKib`: default 262,144 KiB (256 MiB); `ForUntrustedInput()` 131,072, `ForTrustedInput()` 2,097,152, `CreateUnrestricted()` none.
    - `DocxReaderOptions.MaxArgon2Iterations`: default 10; 4, 32 and none.
    - Both come with new `DocxLimit` values, `Argon2Memory` and `Argon2Iterations`.
    - PBKDF2's iteration count is bounded by `MaxSpinCount`.
    - All of them are checked before any key is derived.
    - Every decrypted part is inflated within `MaxPartBytes`, `MaxCompressionRatio`, `MaxTotalUncompressedBytes` and its declared size. The decrypted package of a wholesome file goes through the full package guard again.
  - **Measured:** LibreOffice 24.2's own files of each kind open with their password, with the text, a Tamil line and a picture byte for byte. LibreOffice's AES and Blowfish files take about 0.1 to 0.3 s; a wholesome file (Argon2id over 64 MiB, 3 passes, 4 lanes) about 0.4 s. LibreOffice's own tdf#114939 test files, `sha1_correct.odt` and `sha1_wrong.odt`, both open; the second needs the faulty SHA-1.
  - **Rule 5:** an encrypted .odt that was refused with `DocxFormatException` now opens with its password. Without one, it is `DocxPasswordRequiredException`, the type used for .docx.
- **Values you set are checked at the setter (D-408: D-02b and D-03).**
  - **D-02b:** every model string written into the document's XML now refuses a character XML 1.0 can't hold (C0 controls other than tab, LF and CR; an unpaired surrogate; U+FFFE, U+FFFF) with `ArgumentException` at the setter, naming the property, the character and its index. Before, these failed only at `SaveTo`. This covers style ids and names, fonts and font slots, languages, comment and revision authors, document properties, numbering text and links, picture and text-box names and alt text, table style, caption and description, the watermark text and font, bookmark names, and compatibility settings. U+000B is allowed only in run text (where it is Word's line break), not in names.
  - **D-03:** colours a caller sets must be six hex digits, with or without a leading `#`, or `auto` (`ColorHex`, `UnderlineColorHex`, `ShadingHex`, `Shading.FillHex` and `ColorHex`, `BorderSpec.ColorHex`, `TableCell.ShadeHex`). Text-box `FillHex` and `LineHex`, and the watermark colour, must be six hex digits (`auto` has no meaning in DrawingML or VML). `TextFormat.Highlight` must be one of Word's 17 highlight names, in Word's spelling (`yellow`, `darkYellow`, `none`, …). Anything else throws `ArgumentException` at the setter. Before, `ColorHex = "red"` was written into the file as `w:val="red"`.
  - **Values read from a file are never checked this way.** A file's own colour, highlight or text is kept exactly as written, through `Load`, `LoadOdt`, `DocxReader` and `SaveTo`. Checked on 1,097 .docx and .odt files, plus 490 copies in which every colour, fill and highlight was replaced by `zzz`: every file loads, saves and reads back exactly as before.
  - **Rule 5:** code that set an invalid colour, highlight or string now fails at the setter instead of writing a file Word can't read, or failing at `SaveTo`. No file that saved before changes.
- **`Paragraph.Add(Run)`** (D-434 Q-L1): appends a run you built, exactly as built: its character style, its revision and the insertion under a deletion (a `RevisionMark` made with its constructor and no date stays undated), its format change, links, text box and picture. The `TrackedInsert`/`TrackedDelete` helpers still date an undated revision now, as before. Returns the paragraph; a null run throws `ArgumentNullException`.
- **`TableRow.GetVisibleCells()`** and the record struct **`VisibleTableCell(Cell, GridColumn, ColumnSpan)`**: the cells a row shows, with the grid column each starts in. **`TableCell.IsCovered`**: true when the cell's grid slot is covered by an earlier cell's `ColumnSpan` or a legacy `HorizontalMerge.Continue` (plan item 80).

### Behaviour change (security)

- **New limit `DocxReaderOptions.MaxAttributesPerElement`** (D-S4, from the Slides review): at most **1,000** attributes on one XML element by default (`DefaultMaxAttributesPerElement`), 256 in `ForUntrustedInput()`, 10,000 in `ForTrustedInput()`, none in `CreateUnrestricted()`. More throws `DocxSecurityLimitException` with the new `DocxLimit.AttributesPerElement`, naming the part and `ForTrustedInput()`.
  - **Why:** the XML reader parses every attribute of an element before any check can run. A 7 MB file with 3,000,000 attributes on one paragraph took 1,020 MB and 5.7 s to load under every preset, though it passed every other limit. Now it is refused in 75 ms at 70 MB.
  - **How:** the attributes of each start tag are counted on the raw bytes of the part, before the XML reader sees them. UTF-8, UTF-16 and UTF-32 are all handled. Namespace declarations count, as the XML reader counts them. `=` inside quoted values, comments, CDATA and processing instructions does not. On 4,575 real parts, plus UTF-16 and UTF-32 copies, the count equals expat's exactly.
  - **Where:** every part read by `Document.Load`, `DocxReader`, `DocxTemplate` (`Fill`, `GetPlaceholders`, `CheckTemplate`) and `Document.LoadOdt`. The theme part, which is kept verbatim and parsed later, is checked when the document is loaded or first read.
  - **Real files:** the most on one element in 674 real .docx, .docm, .dotx, .odt, .ott and .fodt files (LibreOffice's and Apache POI's test files, LibreOffice's templates) was 43, or 36 in .docx. None of them is refused, under the defaults or under `ForUntrustedInput()`.
  - **Rule 5:** a file with more than 1,000 attributes on one element, which no real file in the corpus comes near, is now refused. Before, it loaded at a cost of about 340 bytes of memory per attribute. `ForTrustedInput()` reads up to 10,000, and `MaxAttributesPerElement = null` turns the limit off.

- **Encrypted files Docs reads (S3, D-436).** Decryption follows the algorithms the file declares: AES-128, AES-192 or AES-256; SHA-1, SHA-256, SHA-384, SHA-512 or MD5; CBC or CFB chaining. Before, every file was decrypted as AES-256 with SHA-512.
  - **Office 2010 files open:** Office 2010 writes AES-128 with SHA-1. The real AES-128/SHA-1 and AES-256/SHA-1 files tried (msoffcrypto-tool's and Apache POI's test files) now open with their password. Before, they said "Incorrect password".
  - **Files encrypted some other way are reported as that:** Standard encryption as Office 2007 writes it, extensible encryption, another cipher or hash, or a key encrypted only for a certificate. These throw `DocxPasswordRequiredException` with "The document's encryption is not supported: …" and the reason. That is the same type and wording as Chuvadi.Docs.Legacy, and before 2.5.0 these said "Incorrect password", or gave a raw XML error.
  - **What Docs writes is unchanged:** AES-256 with SHA-512, byte for byte as before.
  - **Rule 5:** every file that opened before still opens. The files above now open, or say why they can't.

### Behaviour change

- **Run text is stored exactly as set, and characters XML cannot hold are refused at once** (D-02, Q16 as decided by Arun).
  - U+000B (Word's manual line break, as pasted from Word) is kept in the run and written as `w:br`. Before, the save failed at the end with no location.
  - Any other C0 control, an unpaired surrogate, U+FFFE or U+FFFF throws `ArgumentException` naming the character and its index, at the setter. Nothing is dropped or replaced.
  - Applies to run text (every `Paragraph` text method), hyperlink URL, anchor and tooltip, and field instructions and results. U+000B is refused in those attributes and instructions, which have no line-break form.
  - The other model strings (style names, comment authors, document properties and the rest) are checked at their setters too, by D-02b (under "New").
- **`TextFormat.Font` sets the font for Tamil and other complex-script text too** (D-01 (b), D-436).
  - **When:** a run you build has `Font`, no `ComplexScriptFont` or `ComplexScriptThemeFont`, and text in the complex-script blocks (Tamil, Devanagari, Malayalam, Arabic, …).
  - **What changes:** the font is also written to the complex-script slot (`w:rFonts/@w:cs`), and the run is marked `<w:cs/>` (unless `ComplexScript = false`). That is what Word does when you choose a font with Tamil text selected. Before, `Font = "Latha"` on Tamil text wrote only the Latin slots, so Word showed the Tamil in the theme's complex-script font.
  - **What doesn't change:**
    - the model: `ComplexScriptFont` still reads null;
    - East Asian text;
    - Latin-only runs;
    - runs that name their own complex-script font;
    - loaded documents, which save as they were;
    - a template run that states its own complex-script font, which keeps it.
  - **Rule 5:** output changes only for built runs that mix `Font` with complex-script text. Arun's Word check is still to come.
- **`ExtractText()` and `Paragraphs()` set text-box text apart from its anchor** (D-17b). Each text-box paragraph starts on its own line, and the anchor's text after the box starts on another. So "Body" with a box holding "BOXTEXT" reads `Body` and `BOXTEXT`; before, it read `BodyBOXTEXT`, which broke search indexing. Paragraphs without text boxes read exactly as before.
- **`Document.ThemeXml` checks what you set** (D-13). The bytes must be well-formed XML whose root is `a:theme` in the DrawingML namespace. Anything else throws `ArgumentException` at the setter, so no file Word refuses is written. Null is still allowed, and a loaded file's theme is kept exactly as the file has it.
- **`DocxReader.ExtractText()` honours `IncludeNotes` and `IncludeComments`** (D-16; both still off by default, so the output is unchanged unless set). The order is body, headers, footers, footnotes, endnotes, comments; Word's separator notes are skipped.

### Documentation

- **`TextFormat.Font`** says which slots it sets, and that since 2.5.0 it reaches Tamil and other complex-script text in runs you build (D-01). The README's Indic example uses `Font`.
- **README, "Which call returns what"** (D-06, D-17): a table of what `ExtractText`, `Paragraphs`, `Tables`, `FormattedParagraphs` and `Document.Load` return, which `Include*` option each follows, and their relative cost. Each `Include*` option's doc comment says which calls follow it.
- **README, "Which encrypted files open".**
- **README:** "Read OpenDocument text (.odt)".
- **The 2.4.1 entry below** said Conversion had "no change and no new release"; it was released at 2.4.1 with no code change (CF1).

### Tests

- **New group `OdtImport`** (20 checks, with an xUnit fact): styles, text properties, white space, lists and numbering, outline numbering, tables, frames, notes, comments, bookmarks, links and fields, tracked changes (accept and reject all included), page setup and sections, flat XML and templates, errors, limits, a fuzz check (mutated documents through the zip and flat paths give only `DocxFormatException` or `DocxSecurityLimitException`, and every loaded one saves and loads back), a save round trip, and a corpus check run when `CHUVADI_ODT_CORPUS` names a folder.
- **Measured on LibreOffice's own test files** (sw/qa/extras odfimport and odfexport, 269 .odt/.fodt/.ott): 266 load and save; the 3 refused are two encrypted files and one malformed XML. Against LibreOffice's text export, 211 of 263 are identical and 235 within 5%; the rest are shapes' text (LibreOffice leaves it out), fields LibreOffice recalculates, and list labels in symbol fonts. Against LibreOffice's own .docx export, the effective formatting of 1,421 matched paragraphs (2,256 run positions) agrees on bold, italic, underline, strike, caps, position, hidden text and revisions everywhere, on colour, font and size in all but 13, and on paragraph alignment everywhere.
- **New group `SmallItems250`** (18 checks, with an xUnit fact): Q16, D-16, the visible cells, `Paragraph.Add(Run)`, and the setter checks (D-02b, D-03).
- **New group `SmallItems250b`** (16 checks, with an xUnit fact):
  - D-01 (b): three checks, covering Latin text, an explicit font, `ComplexScript = false`, a theme font, loaded files and templates;
  - D-17b: two checks;
  - D-13: two checks;
  - D-11: one check through a saved and reloaded file for each of the members the audit found unused (`Paragraph.NoteMark`, `ImageSpec.AsFloating`, `CommentCollection.RepliesTo`, `NumberingCollection.TryGetDefinition`, `StyleDefinition.RemoveConditional`, `TableBorders.NoBorders`, and `DocxExternalReference.SourcePart` and `.RelationshipType`); all are kept;
  - S3: Standard encryption reported as not supported, and an AES-128/SHA-1 file opening.
- **`SettingsTheme`:** the malformed-theme check now sets the bytes the way a loaded file does, since the setter refuses them (D-13).
- **`Hardening`: the cancellation checks no longer use a clock** (D-466, for macOS CI):
  - **Key derivation.** `DocxReader.Open`, `Document.Load`, `DocxTemplate.Fill` reading an encrypted template, and (new) `Fill` writing encrypted output all go through the shared key-derivation hook (`AgileEncryption.SpinCheckHook`, internal, a test seam). The hook cancels at round 8,192. Each check requires `OperationCanceledException`, round 8,192 reached once, no later round, and the derivation not completed.
  - **ExtractText.** The cancel during `ExtractText` comes from the package stream itself, on its first read after `Open`.
  - **Removed:** the D-302 check that measured a spin count lasting 20 s, and the timer thread behind these checks. The fixture is a fixed 3,000,000 spins.
  - **The group's count is unchanged:** one check out, one in.
  - **Test-only:** nothing in `src/` changed.
- **New group `DocumentProtection`** (8 checks, with an xUnit fact), for D-441. It covers:
  - the legacy key: the standard's example, the matrix rule, truncation, empty and the byte rule;
  - three full-hash vectors from a separate implementation, among them a Tamil password;
  - the exact round trip, with `Mode` and `Enforced` for every value;
  - protection without a password;
  - `Protect()`'s hash being of Word's input and not the plain password;
  - the Docs 2.4 form still checking;
  - removal, replacement, the limits and the argument checks;
  - all three passwords together.
- **New group `WriteProtection`** (7 checks, with an xUnit fact), for D-437. It covers:
  - Word's own hash for "test123", as a known-answer vector: only the element, from Arun's file;
  - the exact round trip, including an attribute Docs doesn't know, kept first in settings.xml;
  - `SetWriteProtection`, read-only recommended alone, removal and the argument checks;
  - the newer attributes with SHA-1, SHA-256 and SHA-512;
  - the spin-count bound, unknown hashes and bad base64;
  - both passwords together.
- **New group `OdtEncryption`** (15 checks, with an xUnit fact), for Q-ODT1:
  - three files made with LibreOffice 24.2 from fictional text, one per kind, embedded as resources. Each holds a Tamil line and a picture, and each is checked with its password, a wrong password, no password and an empty one, and saved as .docx and read back;
  - with a test-side encryptor written from the specification:
    - AES-128, AES-192 and AES-256, both CBC and GCM;
    - SHA-1 and SHA-256 start keys, and both checksums;
    - wholesome with PBKDF2, and Argon2id at three settings;
    - partly encrypted packages, and an encrypted picture;
    - a Windows-1252 password, the faulty SHA-1 at every affected length, and the unnamed SHA-256 start key;
  - every limit, before any work;
  - "not supported" for four kinds of unknown name, and format errors for four kinds of damaged data;
  - damage after the password, a disagreeing GCM IV, a changed GCM body, and a package encrypted twice.
- **New xUnit class `OdfCryptoTests`** (94 tests): BLAKE2b, Argon2id, Blowfish (ECB and CFB-64, both ways) and the faulty SHA-1, against the independent implementations named above.
- **`OdtImport`:** the encrypted-file check now expects `DocxPasswordRequiredException` without a password, and a format error naming the damage with one. The corpus pass counts encrypted files as refused, since it gives no password.
- **New group `AttributeLimit`** (8 checks, with an xUnit fact), for D-S4:
  - the presets and the exact boundary (1,000 loads, 1,001 is refused), with namespace declarations counted;
  - the option both ways;
  - every entry point: `DocxReader`'s three reads, `GetPlaceholders`, `Fill`, a header, the theme at `Load` and at `FormattedParagraphs`, and `LoadOdt`;
  - a refusal of 1,000,000 attributes allocating under 64 MB;
  - the counting rules (quoted `=`, comments and CDATA) and a UTF-16 part.

## 2.4.1 (2026-11-25)

Security patch (D-406, D-410; Audit B's SEC-02). Files from anywhere are now safe to open with the default options: memory bombs are refused, deep nesting can no longer crash the process, and out of memory is no longer reported as a bad file. Very large documents from a trusted source open with the new `DocxReaderOptions.ForTrustedInput()`, which gives exactly the 2.4.0 limits.

### Behaviour change (security)

- **The default compression-ratio limit is 200:1** (`DocxReaderOptions.DefaultMaxCompressionRatio`; it was 1,000:1). It applies to entries of 1 MB or more, as before.
  - **Why:** a 35 KB file of four million empty paragraphs (683:1) took 1.85 GB to load with the 2.4.0 defaults, and a 95 KB one (685:1) ran out of memory at 4.5 GB. Both are now refused at open, in no measurable time, at about 32 MB.
  - **Real documents are not affected:** in a survey of 571 .docx files, real documents stay near 15:1 or below; every entry of 1 MB or more above 200:1 was a synthetic bomb or a test fixture.
- **`MaxElements` defaults to 2,000,000 XML elements per operation** (`DocxReaderOptions.DefaultMaxElements`; there was no limit). The same default applies to `Document.Load`, the streaming reader and the template calls.
  - **Why:** a loaded document's memory follows its number of elements (up to about 470 bytes each), so the ratio alone does not bound it: at 200:1 a 5 MB file can still hold well over a hundred million elements. With 2,000,000 the measured worst case for `Load` is about 1 GB (966 MB for 11 million empty paragraphs, refused after 2.3 s), and the streaming reader stays near 175 MB.
  - **What it refuses:** documents of roughly 1,000+ pages of dense formatting. The three D-98 benchmark documents (10–28 MB, 3.2–7.9 million elements) are refused by default and load as before with `ForTrustedInput()`.
- **Both messages say what to do:** "If the document comes from a trusted source, open it with DocxReaderOptions.ForTrustedInput()."
- **New limit `MaxNestingDepth`, 64 by default** (see New). A document nested deeper is refused with `DocxSecurityLimitException` (`DocxLimit.NestingDepth`); in 2.4.0 248 nested hyperlinks or tracked changes crashed the whole process with a stack overflow on a 256 KB thread (the stack of an IIS worker thread), and about 5,000 on a normal 1 MB stack with the limits off. Real documents nest 1–5 levels.
- **Out of memory and stack exhaustion pass through** (2a). `OutOfMemoryException` (and `InsufficientMemoryException`) and `InsufficientExecutionStackException` are thrown as themselves from every reading entry point.
  - **Before:** `Document.Load` reported an out-of-memory as `DocxFormatException: Not a valid docx package: Exception of type 'System.OutOfMemoryException' was thrown.`, so a valid but huge file was reported as a bad one.
  - They are also no longer swallowed by `Load`'s best-effort picture pass, recorded as an unreadable part, or swallowed while a subtree reader is closed.

### New

- **`DocxReaderOptions.ForTrustedInput()`**: limits for very large documents from a trusted source. Exactly the 2.4.0 defaults: 1 GiB package, 1 GiB uncompressed in total, no per-part cap, ratio 1,000:1, 10,000 entries, XML depth 256, spin count 500,000, no element limit. Plus `MaxNestingDepth` 64, which 2.4.0 did not have, so the process stays safe from stack overflow. A new instance on every call.
- **`DocxReaderOptions.MaxNestingDepth`** (default `DefaultMaxNestingDepth`, 64; `ForUntrustedInput()` 32; `ForTrustedInput()` 64; `CreateUnrestricted()` null). It counts the levels `Document.Load` and `DocxReader.FormattedParagraphs()` read by recursion, together:
  - one level for each table (a nested table, and rows or cells inside nested content controls or custom XML);
  - one level for each hyperlink, tracked change (`w:ins`, `w:del`, `w:moveTo`, `w:moveFrom`) or simple field inside another in a paragraph;
  - four levels for each text box: a nested text box takes about four times the stack of a table (about 9 KB against 2 KB), so the default admits 16 text boxes inside each other.
  - Content controls, smart tags and custom XML around runs are read without recursion and don't count: 1,000 of them inside each other load.
  - Checked before each level is read, so a breach is a catchable `DocxSecurityLimitException` (`Limit` `NestingDepth`, `Actual`, `Allowed`, `PartName`) long before the stack runs out. Every document the default admits loads, saves, reloads and converts (HTML, Markdown, text) on a 256 KB thread stack; measured, 64 nested tables need about 160 KB.
  - With a raised limit or none, every level beyond 64 also checks the stack that is left, so a file too deep for the thread ends in a catchable `InsufficientExecutionStackException` instead of a process crash (20,000 nested hyperlinks on a 1 MB thread with `CreateUnrestricted()`).
  - Templates (`DocxTemplate`) and the plain readers (`Paragraphs()`, `Tables()`, `ExtractText()`) read without recursion and are bounded by `MaxXmlDepth`; a part at the default XML depth fills and streams on a 256 KB thread.
- **`DocxLimit.NestingDepth`** (appended to the enum; the other values keep their numbers).
- **Constants** `DocxReaderOptions.DefaultMaxElements` (2,000,000) and `DefaultMaxNestingDepth` (64).

### Fixes

- **Nested subtree readers no longer form a chain** (2b). Since 2.2.0, `Load` read each nested element (paragraph, hyperlink, tracked change, table, row, cell) through a light subtree reader opened on the one above it, and every `Read` went down the whole chain: stack and time grew with the nesting. A subtree opened on a subtree now reads the outermost reader directly; 100,000 nested subtrees read on a 256 KB thread. Checked against the BCL `ReadSubtree` step by step, as in 2.2.0 (6 documents × 1,000 random walks, well-formed and truncated, with and without an element limit).

### Effect on other packages

- **Chuvadi.Docs.Conversion:** versioned with Docs at 2.4.1 (one `docs-v*` tag) with no Conversion code change; it takes a loaded `Document`. Its own tests now check that every document the defaults admit converts on a 256 KB thread. (This line said "no change and no new release" until 2.5.0; corrected, CF1.)
- **Chuvadi.Layout.Docs:** it sets its own package, part, total, depth and element limits, so of the new defaults only the ratio (200:1) and `MaxNestingDepth` (64, or 32 from Layout's untrusted preset) reach it. Layout's tests are unchanged and pass.

### Tests

- **New group `SecurityDefaults`** (28 checks, with an xUnit fact): the defaults and the three presets; the ratio default with a 1.8 MB part at about 290:1 (refused, the message, the streaming reader, `ForTrustedInput()` loads it); the element default at exactly 2,000,000 and one over; `MaxNestingDepth` at 64 and 65 for hyperlinks, insertions, mixed tracked changes and simple fields, tables, rows in nested custom XML, and tables with hyperlinks inside, plus the untrusted 32, a custom limit, `FormattedParagraphs` and text boxes (16 load, 17 are refused); every shape at the limit on a 256 KB thread through `Load`, save and reload, list labels, the streaming readers and a template fill; 20,000 levels with no limits ending in `InsufficientExecutionStackException`; the subtree reader at 100,000 levels on a 256 KB thread; and the exception contract for out of memory and stack exhaustion.
- **Chuvadi.Docs.Conversion, new group `DeepDocuments`** (5 checks, with an xUnit fact): 64 nested tables, hyperlinks and insertions, 32 tables with 32 hyperlinks inside, and 16 nested text boxes export to HTML, the HTML preview, Markdown and text on a 256 KB thread.
- **`UntrustedInput`:** the preset check includes nesting 32 and the new element default.
- **`TemplateFixes`:** the 3.6 MB one-tag template (213:1) is now refused by default; its template-engine checks run with `ForTrustedInput()`.
- **T2 and `ErrorContractMatrix.IsZip`** (the Zip chat's ask) check the four-byte zip signature PK 03 04 instead of two bytes. The spool test checks ciphertext, which began with "PK" about once in 65,536 runs.

### Documentation

- **README, Untrusted input:** the new defaults, the three presets, `MaxNestingDepth` and the 256 KB stack.
- **README, Errors:** out of memory and stack exhaustion are not wrapped.

## 2.4.0 (2026-11-15)

`DocxReader.FormattedParagraphs` can read footnotes, endnotes, comments and text boxes, and gives every paragraph its list label (D-387, from the 2.2.0 candidates C1–C3). A header or footer paragraph explicitly set to Normal keeps Normal (O1). Without the new options, the reader's stream and every saved document are the same as in 2.3.0.

### New

- **`DocxReaderOptions.IncludeNotes`** (default false): `FormattedParagraphs` reads the footnotes and endnotes before the body, with `Document.Load`'s own readers.
  - The body keeps its footnote and endnote reference runs, as `Load` gives them. Without the option they are left out, as before: the reader never had the notes to attach them to.
  - Every note paragraph is yielded after the footers, footnotes then endnotes, in the parts' order. `DocxFormattedParagraph.Note` is set (the `Note`, with its `Kind`), and `Part` names the notes part.
- **`DocxReaderOptions.IncludeComments`** (default false): the same for comments.
  - The body keeps its comment reference and range runs.
  - Every comment paragraph is yielded after the notes, with `DocxFormattedParagraph.Comment` (author, initials, date, done and the reply parent, as `Load` reads them).
- **`DocxReaderOptions.IncludeTextBoxes`** (default false): each text box's paragraphs are yielded right after the paragraph that holds the box, in run order.
  - `DocxFormattedParagraph.TextBox` and `Host` are set on them, and `Cell` is set for a table inside the box.
  - Without the option, boxes stay inside their host's runs (`Run.TextBox`), as before.
- **`DocxFormattedParagraph.ListLabel`**, always given: the paragraph's label ("1.", "a)", "•"), exactly as `Document.GetListLabel` gives it after `Load`.
  - It is counted as the stream goes, one count per story, as `GetListLabels` counts: the body, each header or footer part, all footnotes together, all endnotes together.
  - Null outside lists, and for comment and text-box paragraphs (which `GetListLabels` doesn't count either).
- **`Paragraph.IsStyleSet`** (read-only) and **`Paragraph.ResetStyle()`** (O1): whether the paragraph's style has been set, through `Style` or `StyleId` (even to Normal) or by a `w:pStyle` in a loaded file. `ResetStyle()` makes it "not set" again.

### Behaviour changes

- **A header or footer paragraph explicitly set to Normal keeps Normal** (O1, D-387).
  - **Now (2.3.0):** in a Word-preset document, every header and footer paragraph whose style read Normal took the Header (Footer) style, even when the caller had set `Style = ParagraphStyle.Normal`.
  - **2.4.0:** only paragraphs whose style is **not set** (`IsStyleSet` false: `new Paragraph(text)`, `SetText`, a paragraph after `ResetStyle()`) take it. An explicit Normal is written without a `pStyle` and resolved through Normal.
  - **Edges handled with it:**
    - `Document.AddParagraph(text, style)` sets the style only when it isn't Normal, so `AddParagraph(text)` leaves it not set. The output is the same: the body has no implied style.
    - Merging another document's paragraphs keeps their state, and sets the style only when a style id is renamed.
    - Rejecting a tracked style change with no old style makes the style not set, not an explicit Normal.
  - **Unchanged:** paragraphs built the usual way (all 2.3.0 test documents are written exactly as before), Minimal documents and loaded documents.
- **`DocxReader.FormattedParagraphs` items gain `ListLabel`.** The stream itself (items, runs and formats) is unchanged unless the new options are set.

### Measured

- **Speed and memory with the options off:** the same as 2.3.0, measured on the three D-98 files (2 cores, .NET 10, best of 3):

  | File | 2.3.0 | 2.4.0 |
  |---|---|---|
  | text and tables | 1.92 s | 2.03 s |
  | dense runs | 3.84 s | 3.90 s |
  | Word-like | 3.12 s | 3.11 s |

  The heap peak is about 130 MB on all three, before and after. With every option on, the same files give the same items in the same time (they have no notes or boxes).
- **Equivalence:** with every option on, the reader gives the same paragraphs, runs (references included), effective run and paragraph formats and list labels as `Document.Load` on every .docx the Docs test suite writes: 501 files and 199,018 items.

### Tests

- **New group `FormattedParagraphsMore`** (8 checks, with an xUnit fact):
  - the defaults (no extra items, no reference runs, labels always given);
  - everything on, against `Load`, in order;
  - each option alone;
  - list labels against `GetListLabel` (nested levels, table cells, a restart, a header counted on its own, a list across footnotes);
  - limits (the notes and comments count towards `MaxElements`), a broken notes part (listed, its references dropped, as `Load`) and cancellation during the notes;
  - every .docx of the suite with every option on, against `Load`.
- **`HeaderFooterStyles`:** one more check (O1): an explicit Normal kept, `IsStyleSet` and `ResetStyle`, `AddParagraph`, a rejected style change, and the loaded state.

### Documentation

- **README, Read documents:** the new options and `ListLabel`.
- **README, Default spacing of a new document:**
  - explicit Normal in headers (O1);
  - **other page sizes** (O2): the Header and Footer tabs stay at their A4 positions when the page changes, as in Word, with the code that sets them for US Letter (234 pt and 468 pt, written as Word's own 4680 and 9360 twips).

## 2.3.0 (2026-11-13)

New documents start with Word's paragraph spacing, so Latha's Tamil vowel signs are no longer cut in Word (S1, D-371), and their header and footer paragraphs use Word's Header and Footer styles (D-374). `DocxTemplate.Fill` marks complex-script values as `SaveTo` does (T1, D-349).

### New

- **`DocumentPreset` and `new Document(DocumentPreset)`**: choose a new document's defaults when you create it. `DocumentPreset.Word` (what `new Document()` gives) has Word's new-document paragraph spacing and Word's Header and Footer styles; `DocumentPreset.Minimal` has neither (0 pt after, single lines, header and footer paragraphs in Normal: the 2.2.0 output, byte for byte). Otherwise the two are the same document: the other built-in styles, Calibri 11 pt, compatibility mode 15. An undefined value throws `ArgumentOutOfRangeException`. Arun's choice: Word is the default, and app makers get the choice by name.
- **`DocumentDefaults.StandardParagraphFormat`**: Word's spacing for a new document, 8 pt after and 1.08 lines (a new instance on every call).
- **`DocumentDefaults.HeaderParagraphStyleId` and `FooterParagraphStyleId`** (D-374): the paragraph style that header (footer) paragraphs in Normal use. `"Header"` and `"Footer"` in a Word-preset document; null in a Minimal or loaded document. Set null to keep header paragraphs in Normal, or name your own paragraph style. An id that names no paragraph style of the document is ignored.
- **`DocumentDefaults.ParagraphFormat` has a setter**, so `doc.Defaults.ParagraphFormat = new ParagraphFormat();` gives the empty defaults back in one line. A null value throws `ArgumentNullException`.

### Behaviour changes

- **A new document starts with Word's new-document paragraph spacing** (S1, D-371): `w:pPrDefault` now holds `<w:spacing w:after="160" w:line="259" w:lineRule="auto"/>`. It was empty before.
  - **Why:** with 0 pt after and single lines, Word lets the next line paint over marks that reach below their own line. Latha's vowel signs (ு, ூ, ழு) lost their lower part in Word: Arun's Word checks, 13 Nov 2026, showed the cut in a Word-made document too, and no cut with 6 pt after. A new Word document has this spacing, so a new Docs document now looks like one.
  - **What changes:** every new document's `styles.xml`. In those documents, body paragraphs without their own spacing get 8 pt after and 1.08 lines, so text sits lower and page breaks can move. Styles that set their own spacing keep it: the headings and the title keep their space before and after, and note text keeps 0 pt after and single lines.
  - **Unchanged:**
    - loaded documents keep their file's defaults, or none, through `Load` and `DocxReader.FormattedParagraphs`;
    - `DocxTemplate.Fill` uses the template's own styles.
  - **The way back:** `new Document(DocumentPreset.Minimal)`, or `doc.Defaults.ParagraphFormat = new ParagraphFormat();` on an existing document, writes the 2.2.0 output.
  - **Measured on the test outputs (against 2.2.0, with D-374 below):** of the 306 Docs manual-test packages that can be compared directly, the 300 made with `new Document()` differ: all in `word/styles.xml`, and 22 of them also in their header and footer parts (the Header and Footer `pStyle`, nothing else). The 6 written as raw XML, or loaded and saved again, are unchanged. All 37 Conversion packages differ in `word/styles.xml`, one of them also in its header part. 6 of the 62 Layout previews change (`docx-import` p1–p3 and their box views), still 3 pages.
- **Header and footer paragraphs of a new document use Word's Header and Footer styles** (D-374). With S1 above, header and footer paragraphs in Normal would also get 8 pt after and 1.08 lines; in Word they have the Header and Footer styles instead.
  - **What a Word-preset document gets:** the styles `Header` and `Footer` as Word writes them for a new A4 document: name `header` / `footer`, based on Normal, priority 99, unhide when used, a centre tab at 4513 twips (225.65 pt) and a right tab at 9026 twips (451.3 pt), `w:after="0" w:line="240" w:lineRule="auto"`. Word's linked "Header Char" and "Footer Char" character styles are not added: nothing in Chuvadi uses them, and Word adds them itself when it needs them.
  - **What changes:** every header or footer paragraph in Normal (added with `Add`, `SetText`, or in a header table cell; not text boxes) is saved with `<w:pStyle w:val="Header"/>` (`Footer`), as is the empty paragraph that closes a header after a table or a blank header. `GetEffectiveParagraphFormat` and `GetEffectiveRunFormat` resolve such paragraphs through that style, so Chuvadi.Layout lays them out as Word does. The model is not changed: `Paragraph.StyleId` still reads `Normal` until the document is saved and loaded again. Paragraphs with another style keep it.
  - **Visible effect on tabs:** the style's centre tab now comes first. A header that relied on one Tab to reach its own right tab stop (text, Tab, text) now centres the second text on 225.65 pt, as Word does with its own Header style. Layout's `docx-import` preview shows this ("Radiation Oncology" moves from the right edge to the centre). Arun kept Word's tabs (D-376). To keep the old look, use one line: `p.Configure(f => f.TabStops.Add(new TabStop(225.65, TabAlignment.Clear)));` on that paragraph, or `doc.Defaults.HeaderParagraphStyleId = null;` for the document (or use two Tabs).
  - **Unchanged:** Minimal documents (no Header or Footer style, the ids are null); loaded documents (the ids are null, so their header paragraphs keep the style the file gives them, even when the file has a Header style); `DocxTemplate.Fill`; `DocxReader.FormattedParagraphs`.
- **`DocxTemplate.Fill` adds `<w:cs/>` for complex-script values** (T1, D-349), as `SaveTo` has since 2.2.0. The condition: the value's format was built in code with a complex-script font, `ComplexScript` is unset, and the filled text has characters in the README's complex-script blocks. The flag goes into the template run's properties.
  - A `w:cs` the template run already states (on or off) is kept.
  - `ComplexScript = false` on the value writes no flag.
  - Values without a complex-script font, and English text, are filled as before.

### Tests

- New group `DefaultSpacing` (6 checks, with an xUnit fact): Word's line in `styles.xml`, fresh instances, the one-line way back and null, the presets (Word is the default; Minimal is Word without the spacing and the Header and Footer styles, with the same other styles and settings), effective formats (body and note text), and loaded documents (none, Word's, no styles part) through `Load` and `FormattedParagraphs`.
- New group `HeaderFooterStyles` (7 checks, with an xUnit fact): Word's Header and Footer style XML; what is written (added paragraphs, `SetText`, table cells, the closing paragraph, another style kept, text boxes and the body unchanged); effective formats; changes after a lookup (a later paragraph, a new section, a removed paragraph); the settings (null, an own style, a character style id and a missing id ignored); Minimal; loaded documents and a round trip. A separate run built the same documents (headers, footers, tables, notes, two sections, a blank header) with 2.2.0's `new Document()` and 2.3.0's `new Document(DocumentPreset.Minimal)`: every part is identical.
- `ComplexScriptFlag`: two more checks for `Fill` (Tamil, English and `ComplexScript = false`; the template's own `w:cs` on and off kept; no complex-script font).

### Documentation

- README, **Paragraph formatting:** "Default spacing of a new document", with headers and footers. **Complex-script runs:** `Fill` now applies the flag too.

## 2.2.0 (2026-11-12)

Formatted streaming reads on `DocxReader` (D-336, D-340). `Document.Load` about twice as fast and with half the allocations, with identical results (DOC-10). A built run with a complex-script font and complex-script text is marked `w:cs`, so Word shows that font (DOC-14 B, D-343).

### New

- **`DocxReader.FormattedParagraphs()`** (and an overload taking a `CancellationToken`) streams every paragraph with its runs and their effective formatting, as `DocxFormattedParagraph` items:
  - `Paragraph`: the paragraph as `Document.Load` builds it (the same loader code);
  - `RunFormats`: one effective `TextFormat` per run, in order, exactly as `Document.GetEffectiveRunFormat` resolves it (defaults, table style, paragraph style chain, character style chain, direct formatting);
  - `ParagraphFormat`: the effective paragraph format, list indents included, as `Document.GetEffectiveParagraphFormat`;
  - `Part` (the part name) and `Cell` (`TableCellRef`: table, row and grid column; null outside tables).
  
  Order: the body in document order with the paragraphs of table cells (nested tables included) in place, then the headers, then the footers (`IncludeHeadersAndFooters`). Footnotes, endnotes and comments are not read in this version, so their references are not among the runs. Only one paragraph, or one top-level table, is held at a time; the styles, numbering, theme and settings parts are read on the first call and kept for the reader's life, and count towards that call's `MaxElements`. A missing or broken one of those parts is listed in `SkippedParts` and the defaults are used without it. Limits, cancellation and the error contract are the reader's. **Why:** a text viewer (Anjal Mail) can show bold, italic, sizes and colours without loading the whole document.
- **`DocxReader.GetThemeFontName(ThemeFont)` and `GetThemeColorHex(ThemeColor, tint, shade)`**: the same lookups as `Document`'s, from the file's theme and settings (read once), for the theme references in the effective formats.

### Performance

- **`Document.Load` is about twice as fast** on large text-heavy files, with the same document as before (DOC-10, D-98). Measured on 2 cores, .NET 10, warm, on Word-like files of 11–28 MB:

  | File | 2.1.0 | 2.2.0 |
  |---|---|---|
  | text and tables, 11 MB (66 MB of XML) | 6.1 s | 3.0 s |
  | dense runs, 11 MB (154 MB of XML) | 11.7 s | 6.4 s |
  | Word-like (revision ids, proofing marks), 28 MB | 8.7 s | 4.9 s |

  Allocations per Load fell from about 2.2 GB to 0.95 GB on the first file. The model it builds (0.55–0.9 GB on these files) is unchanged, so the time left is mostly the garbage collector's.
  - **What changed:** Load reads its body, table, row, cell, paragraph, run and property subtrees with an internal light subtree reader instead of `XmlReader.ReadSubtree`, whose namespace bookkeeping per element and per nesting level was half the cost. It moves through the same nodes, reports the same values and leaves the outer reader in the same place (a test drives both readers through 6,000 random read sequences, including damaged XML and element limits, and requires the same observations at every step). The places that keep XML verbatim (form-field data and drawing shape properties) still capture it through the BCL reader, and the captured XML is the same (also checked on files built with unusual namespace prefixes). Also: no hash sets for table cells without nested tables, no text-box walk for paragraphs without text boxes, and no dictionary or text builder for runs that do not need one.
  - **Proof of the same result:** every output of the full gate matches 2.1.0's: the 62 Layout previews byte for byte, and all Docs and Conversion outputs apart from save times and salts, except the spin-count fixture (measured on each run) and the three Tamil runs of `text-tamil.docx`, which gain `<w:cs/>` from the change below. And 382 test documents loaded and saved with 2.1.0 and with 2.2.0 give the same packages, with the same text and skipped parts; 183 damaged ones fail with the same exceptions.
### Behaviour changes

- **A run you build with a complex-script font and complex-script text is now saved with `<w:cs/>`** (DOC-14 B, N4, D-343). Word shows `ComplexScriptFont` only for runs marked complex script: a Tamil run with `Font = "Nirmala UI"` and `ComplexScriptFont = "Latha"` showed in Nirmala UI in Word, and in Latha once marked (Arun's Word check, 11 Nov 2026).
  - **When:** the run's format was built in code (`MirrorToComplexScript`, the default for formats you build), `ComplexScriptFont` is set (directly or by `FontForAllScripts`), `ComplexScript` is unset, and the run's text has a character in one of the fixed Unicode blocks listed in the README (**Complex-script runs**): Hebrew, Arabic and its supplements and presentation forms, Syriac, Thaana, NKo, Samaritan, Mandaic, the Indic scripts (Devanagari, Bengali, Gurmukhi, Gujarati, Oriya, Tamil, Telugu, Kannada, Malayalam, Sinhala, Vedic Extensions, Devanagari Extended, Tamil Supplement), Thai, Lao, Tibetan, Myanmar, Khmer and Mongolian.
  - **What changes:** only the saved `w:rPr` of such runs (one `<w:cs/>`). The whole run is marked, so in a run mixing Tamil and English, Word uses the complex-script font, bold, italic and size for all of it; with mirroring on (the default), the complex-script bold, italic and size equal the Latin ones unless you set them. Runs with only Latin, Greek, Cyrillic or CJK text, and runs without a complex-script font, are written as before.
  - **Unchanged:** loaded documents (their formats have mirroring off: a load and save writes what the file had); `ComplexScript = false` (no flag) and `true` (the flag, as before); `DocxTemplate.Fill`.

### Tests

- **The package comparison ignores the save clock** (D-321, N1). Two saves of one document either side of a second boundary differ in `docProps/core.xml` (`dcterms:created` and `dcterms:modified` are the time of the save, to the second); that made `Suite_UntrustedInput` fail on a macOS runner. The comparison now checks the packages entry by entry through the central directory: names, order, every header field, the compressed data and the data descriptors byte for byte, except that `core.xml` is inflated and compared with only those two dates masked. A difference names the part and the offset, for example "differs in word/document.xml at byte 7 of its data". New checks: a save across a second boundary compares equal; a changed byte, data descriptors and a changed `dcterms:title` are still caught.
- New groups: `SubtreeReader` (the light reader against `ReadSubtree`) and `FormattedParagraphs` (equivalence with `Document.Load` plus `GetEffectiveRunFormat` on a hand-built document covering every resolution level and on every .docx the other groups write; order; theme lookups; skipped parts; limits, cancellation and errors; memory), each with an xUnit fact.

### Documentation

- README, **Read documents:** formatted text without loading the whole document; the reader's new members in **Errors** and **Untrusted input**.

## 2.1.0 (2026-11-10)

Limits for untrusted input, and cancellation for the reader's later reads (D-281, D-284). The settings model, theme fonts and colours, and the in-memory spool for encrypted saves (D-296, D-299). Damaged encrypted containers and legacy binary files are format errors (D-293, D-300). `Document.SkippedParts` (D-310).

### New

- **`Document.SkippedParts`** (D-310, Layout's B11): the optional parts `Document.Load` left out, with the same `DocxSkippedPart` type as `DocxReader.SkippedParts` (`PartName`, `Reason`: `Missing`, `Unreadable` or `NotWellFormed`, `Error`). It covers a header, footer, picture, theme, styles, numbering, settings, font table or embedded font, footnotes, endnotes, comments and the document-properties parts, each listed once, in the order Load met them. Load behaves as before; it only records what it left out, so a caller (Chuvadi.Layout, for one) can report it without parsing the file a second time. Empty for a new document; edits do not change it.
- **`DocxReaderOptions.MaxElements`:** the most XML elements one operation may read. One operation is one `Document.Load`, one template call (`Fill`, `GetPlaceholders`, `CheckTemplate`), or one `DocxReader` read call (each enumeration of `Paragraphs()` or `Tables()`, each call of `ExtractText`, `Images`, `SaveImages` or `GetActiveContent`).
  - It counts every part the operation reads.
  - A breach throws `DocxSecurityLimitException` with the new `DocxLimit.Elements`, while reading, before most of the memory is used.
  - Off by default (null), so nothing changes unless you set it.
  - **Why:** a loaded document's memory follows its number of elements, not its size in bytes. An 18 KB file of two million empty paragraphs took 1.1 GB to load and passed every byte limit.
- **`DocxReaderOptions.ForUntrustedInput()`:** limits for uploads and attachments.
  - 50 MB package, 256 MB uncompressed in total, 64 MB per part;
  - compression ratio 200:1, 10,000 entries;
  - XML depth 128, spin count 500,000;
  - 1,000,000 elements.
  
  A Word document of roughly 900–1,000 pages still loads. The worst case measured was about 600 MB and a few seconds. The same name as Chuvadi.Sheets' and Chuvadi.Layout's presets.

- **Settings model** (`word/settings.xml`), read by Load and written by Save:
  - `Document.Compatibility` (`CompatibilityOptions`): the compatibility mode (`Mode`), the 65 legacy layout options of `w:compat` as `bool` properties named after their elements (`NoColumnBalance` is Word's "Don't balance columns"), and every other `w:compatSetting` in `OtherSettings` (`CompatibilitySetting`), kept as found.
  - `ThemeFontLanguages`, `ColorSchemeMapping` (`ColorSchemeIndex`), `AutoHyphenation`, `ConsecutiveHyphenLimit`, `HyphenationZonePt`, `DoNotHyphenateCaps`, `CharacterSpacingControl` (enum), `NoPunctuationKerning`, `BookFoldPrinting`, `BookFoldReversePrinting`, `BookFoldPrintingSheets`, `DisplayBackgroundShape`, `DecimalSymbol` and `ListSeparator`.
  - **Why:** before, load → save dropped all of these. A Word file's compatibility mode and layout options were lost on the first save, so Word laid it out by different rules.
- **Theme fonts and colours:** `Document.Theme` (`DocumentTheme`, `ThemeFontScheme`: the Latin, East Asian and complex-script typefaces, the script fonts, the twelve colours), `Document.GetThemeFontName(ThemeFont)` (ECMA-376 §17.15.1.88, with the theme-font languages picking the script font) and `Document.GetThemeColorHex(ThemeColor, tint, shade)` (through the colour mapping). Without a theme part, the Office 2013–2022 defaults, the same as Chuvadi.Layout's.
- **`EncryptionOptions.TempStorage`** (`TempStorage.File`, the default, or `TempStorage.Memory`): `Memory` builds the encrypted save's package in process memory, so no temporary file is created anywhere and `TempDirectory` is ignored (for read-only file systems). The same setting as Chuvadi.Sheets'.

### Behaviour changes

- **The token given to `DocxReader.Open` now also covers the reader's later reads.**
  - `Paragraphs()`, `Tables()`, `ExtractText()`, `Images()`, `SaveImages(folder)` and `GetActiveContent()` observe it.
  - The overloads that take their own token observe both.
  - Before, the `Open` token was checked only while opening: a cancelled one was ignored by later reads, which ran to the end.
  - **If you open with a short-lived token** (a timeout meant only for `Open`, or a request's token you keep using after the request), reads now throw `OperationCanceledException` once it is cancelled. Open with a token that lives as long as the reader.
- **A new `Document` is saved in compatibility mode 15** (Word 2013 and later): settings.xml now holds `<w:compat><w:compatSetting w:name="compatibilityMode" w:uri="http://schemas.microsoft.com/office/word" w:val="15"/></w:compat>` (D-299).
  - Before, the files stated no mode, so Word opened every one of them as "[Compatibility Mode]" (Word 2007 rules).
  - Word may now lay some content out slightly differently, by its current rules (for example table cell padding).
  - To write the 2.0.0 output, set `doc.Compatibility.Mode = null`. A loaded document keeps the file's own mode, or none.
- **An old binary Office file is now a format error that names its format, not a password prompt** (D-253, D-293, the shared decryptor). A Word 97-2003 `.doc` (or an `.xls`, a `.ppt`, another OLE compound file) used to be taken for an encrypted file, because only its compound-file signature was checked: `DocxPasswordRequiredException` both without a password ("This file is encrypted; supply a password to read it.") and with one ("Encrypted file is missing the EncryptionInfo stream."). Now only a compound file with both an `EncryptionInfo` and an `EncryptedPackage` stream is treated as encrypted. Any other compound file is `DocxFormatException` in every entry point, with a message such as "This is a Word 97-2003 binary file (.doc), not an Office Open XML package, and it is not encrypted. Open it in Office and save it as .docx or .xlsx." (on the `InvalidDataException` inside, and in the outer message). A compound file with only one of the two streams is reported as a damaged encrypted file naming the missing stream. The check reads only the file's directory: a handful of reads, whatever the file's size.
- **A damaged encrypted container opened with a password is now `DocxFormatException`** in `Document.Load`, `DocxReader.Open` and the template methods, as in Chuvadi.Sheets (D-300). That covers a compound file that cannot be parsed, or one without its `EncryptionInfo` or `EncryptedPackage` stream. Before, it was `DocxPasswordRequiredException`, as if the password were wrong. A missing or wrong password is still `DocxPasswordRequiredException`.
- **`DocxReader.Open`'s format error now carries the cause:** "Could not open the file as a docx package: " followed by the inner exception's message (it was a fixed sentence). The cause stays the `InnerException`.

### Tests

- The cancellation checks in the Hardening group are deterministic (D-296 R4, D-302):
  - They cancel from a dedicated thread and measure from when the token fires. Before, the cancel ran on the thread pool, and on a busy CI runner it could arrive only after the key derivation had finished (the macOS "Fill during KDF" and "Load during KDF" failures).
  - The slow fixture's spin count is measured on the machine running the tests, so the derivation takes at least 20 s and always outlasts the cancel (it was a fixed 3,000,000 spins, about 1–2 s).
  - The fixture is saved with 1,000 spins and its EncryptionInfo rewritten, which also saves the 2–3 s the old save took.

### Documentation

- README: **Errors** (the damaged encrypted container), **Theme fonts and colours**, **Document settings and compatibility mode**, and `TempStorage` under **Password protection** and **Platforms and threads**.
- README, **Untrusted input:**
  - the preset;
  - a table with the defaults next to the preset values;
  - what `MaxElements` counts, with measured memory per element;
  - the `Open` token rule.

## 2.0.0 (2026-11-09)

A major version: the public namespace is renamed, and malformed files are reported one way. 2.0.0 also carries everything listed under 1.6.0 below, which was never released on its own (D-135). It is versioned together with Chuvadi.Docs.Conversion 2.0.0.

### Migration from 1.5.1

- **Namespace:** every public type moves from `Chuvadi.Docs.Word` to `Chuvadi.Docs.Model`. Change `using Chuvadi.Docs.Word;` to `using Chuvadi.Docs.Model;` and recompile; no type or member is renamed. This is a source and binary break (D-91).
- **One error contract:** every failure to read a package is a `DocxFormatException`, with the original error (`XmlException`, `InvalidDataException`, or the `IOException` of the caller's own stream) as `InnerException`. This covers `Document.Load`, the `DocxReader` readers (`Paragraphs`, `Tables`, `ExtractText`, `Images`, `SaveImages`, `GetActiveContent`, `ContainsVbaProject` / `HasMacros`) and `DocxTemplate.Fill`, `GetPlaceholders` and `CheckTemplate`. The message starts "Not a valid docx package: " ("The template is not a valid docx package: " for the template methods).
  - Catch `DocxFormatException` instead of `XmlException` or `InvalidDataException`. This replaces the 1.4.0 note "Load throws XmlException".
  - Unchanged and never wrapped: `DocxSecurityLimitException` (still a `DocxFormatException`), `DocxPasswordRequiredException`, `DocxTemplateException`, `DocxLimitExceededException`, `OperationCanceledException`, `ObjectDisposedException`, argument errors, and file-system errors when opening or writing by path.
- **Behaviour you may notice:**
  - A missing or corrupt main part (`word/document.xml`) is a `DocxFormatException` everywhere: "The main document part '…' is missing from the package." or "… is corrupt and cannot be read.". Before, `DocxReader.Open`, the readers and the template methods accepted a missing one and returned nothing; `Fill` even wrote a file that `Load` rejected.
  - `DocxReader.Open` now reads the main part once to check it: about 50 ms per 66 MB of XML, and no extra memory. A main part over `DocxReaderOptions.MaxPartBytes` is now reported at `Open` instead of at the first read.
  - A header or footer that is not well-formed XML reads as blank in `ExtractText`, `Paragraphs`, `Tables`, `Images` and `SaveImages`, as `Document.Load` already did, and is listed in the new `DocxReader.SkippedParts`. Before, these readers threw, and the body text was lost with it. `GetActiveContent` and the template methods stay strict.
  - `Fill`, `GetPlaceholders` and `CheckTemplate` check the package as `Load` and `Open` do: a missing or broken `[Content_Types].xml` or `_rels/.rels`, or a main part that is not a Word document, is a `DocxFormatException`, and nothing is written.
  - Saving to a path where a folder exists now throws `UnauthorizedAccessException` (it was an `IOException`), as in Chuvadi.Sheets.

### New

- **`Document.SaveTo(Stream, EncryptionOptions)`:** an encrypted save to any writable stream, from its current position, seekable or not. The stream is flushed and left open, as with `SaveTo(Stream)` (D-47).
- **`EncryptionOptions.TempDirectory`:** the folder for an encrypted save's temporary file. Null (the default) is the system temp folder, as before. The same setting as Chuvadi.Sheets' `XlsxWriterOptions.TempDirectory` (D-217).
- **`DocxReader.SkippedParts`** (`DocxSkippedPart` with `PartName`, `Reason` and `Error`; `DocxSkippedPartReason`: `Missing`, `Unreadable`, `NotWellFormed`). Every part a reader skipped, once each, in the order met. That includes the skips that were already silent: a missing header or footer, a picture whose part is missing or can't be opened, and parts `GetActiveContent` couldn't open (D-194).
- **`DocxLimitExceededException`** (an `IOException`, with `LimitName`, `Limit` and `Actual`, as Chuvadi.Sheets' `XlsxLimitExceededException`). Thrown by the Chuvadi.Docs.Conversion importers when an input is over a limit.
- **Trim and NativeAOT:** the package is marked `IsTrimmable` and `IsAotCompatible`, and the analyzers run on every build. Nothing else in the package changes (D-217).

### Bug fixes

- **Encrypted files above about 7 MB could not be opened by anyone**, our reader included (every release since 1.0.0). The compound-file writer, shared with Chuvadi.Sheets, never wrote the extra sector-map (DIFAT) sectors that larger files need. Fixed in the shared writer (Chuvadi.Sheets 2.0.1); round trips at 6, 8, 12 and 50 MB are now tested.
- **An encrypted save to a path no longer destroys the existing file when it fails:** it writes beside the target and replaces it only on success, as `SaveTo(path)` does.
- **The encrypted save's temporary file is no longer the plaintext package.** It used to be readable by other users on Linux (mode 644) and survived a crash. It is now encrypted with a one-time key held only in memory, owner-only, opened exclusively and deleted on close.
- **Saves to a path keep the target's identity** (parity with Chuvadi.Sheets 2.0.1, D-206): `SaveTo(path)`, `SaveTo(path, EncryptionOptions)` and `DocxTemplate.Fill(path, path)`.
  - A replaced file keeps its permissions (Unix mode; attributes and security settings on Windows).
  - A symbolic link stays a link, and the file it points to is written.
  - A missing folder is reported with the target's name, not the temporary file's.
  - A read-only target is refused and left unchanged.
  - `Fill(path, path)` no longer leaves a truncated file when a write fails part-way.
- `DocxTemplate.Fill` no longer writes an output that can't be opened when the template's package is broken (see the migration notes).

### Documentation

- `TextFormat.ComplexScriptFont`: Word uses it only for runs marked complex script (`ComplexScript = true`, `w:cs`). For Tamil and other Indic text, set `ComplexScript` or use `FontForAllScripts`. Before, the comment said it applied to Indic text by itself.
- The README describes what survives a load-save round trip (fields, notes, comments and tracked changes do since 1.6.0) and what doesn't. It also has new sections on platforms and threads, path saves, `SkippedParts` and the error contract.
- Fictional names and addresses in the README, comments and test data (D-60).

## 1.6.0 (never released; ships in 2.0.0)

Fields, notes, bookmarks, text boxes, embedded fonts, floating tables and document properties (Phase 8); comments and tracked changes with accept/reject (Phase 9); the Chuvadi.Docs.Conversion companion package (D-15).

### Conversion (D-15)

- New companion package **Chuvadi.Docs.Conversion** (its own README and CHANGELOG): plain text, Markdown (CommonMark + GFM, through Chuvadi.Markup) and HTML (sanitized with Chuvadi.Markup) to and from `Document`, plus a safe HTML preview. Chuvadi.Docs itself gains no dependency.
- `ImageSpec.FromBytes` now refuses an image whose header gives no valid size (for example a PNG claiming 0xFFFFFFFF pixels) with `InvalidOperationException`, instead of producing a negative size that failed later at save.

### Comments and tracked changes (Phase 9)

- **Comments**: `Document.Comments` (`CommentCollection`, `Comment` with author, initials, date, paragraphs and tables, `Done`, `Parent`), `Comments.Add(author, text)` and `Comments.Reply(comment, author, text)`, range markers (`Run.CommentRange`, `Paragraph.CommentStart` / `CommentEnd`), the anchor (`Run.CommentReference`, `Paragraph.CommentReference`) and `Paragraph.Commented(text, comment)`; the comment's own mark (`Run.IsAnnotationMark`). Written as comments.xml with commentsExtended.xml (Word 2013+ threads and done flags) and the annotation styles; replies without markers of their own are anchored with their comment. Loaded from Word files with their threads and done flags; ranges between paragraphs and table rows load like bookmarks. A malformed comments part loses its comments only.
- **Tracked changes**: `Run.Revision` (`RevisionMark`: insert or delete, author, date, `IsMove`) for inserted and deleted runs (text, breaks, fields, pictures, links — a change inside a link is written inside it, as Word does), `Run.FormatChange` (`RunFormatChange`: the old run formatting, w:rPrChange), `Paragraph.FormatChange` (`ParagraphFormatChange`: the old paragraph formatting and style, w:pPrChange) and `Paragraph.MarkRevision` (an inserted or deleted paragraph mark). Helpers `Paragraph.TrackedInsert` / `TrackedDelete` / `TrackedFormat`; `Document.TrackRevisions` (settings w:trackRevisions); `Document.GetRevisions()`; `Document.AcceptAllRevisions()` / `RejectAllRevisions()` in every story (body, tables, headers/footers, notes, comments, text boxes; a deleted mark joins its paragraph with the next on accept). Moves load as deletions/insertions flagged `IsMove` and are written as w:del / w:ins. Whole table rows: `TableRow.Revision` (w:trPr/w:ins|w:del), removed by accept/reject (a table left without rows is removed). Text inserted by one reviewer and deleted by another keeps both (`Run.InsertedRevision`, written as w:ins around w:del; rejected, it goes). A tracked PAGE / NUMPAGES field keeps its change inside w:fldSimple. Accept/reject joins paragraphs only when they are adjacent (never across a table) and merges sections when the joined mark ends one; accepting a deleted comment anchor removes that comment. The paragraph mark's own w:rPrChange and the old numbering in w:pPrChange are kept and written back; reject restores formatting in place (the same `ParagraphFormat` object) and keeps the mark formatting. Comment anchors may sit in footnotes and endnotes (not in headers, footers or comments). Not modelled (lost on load → save): cell-level insert/delete/merge changes (w:cellIns, w:cellDel, w:cellMerge), table and row property changes (w:tblPrChange, w:trPrChange, w:tcPrChange) and section property changes (w:sectPrChange). A loaded change with no author keeps an empty author. `GetRevisions()` also lists row changes (`RevisionInfo.Row`), the insertion under a deletion and the paragraph mark's formatting change (`Paragraph.MarkFormatChange`, `RevisionInfo.IsMarkFormatChange`). Removing rows hands a vertical-merge start to the next remaining row; a header or footer emptied by removing its table stays blank.
- Behaviour notes: deleted and moved-away text now loads (as deleted runs) and is written back as a tracked deletion instead of being dropped; `Paragraph.GetText()` and `Run.IsDeleted` leave it out of the text as before. rPrChange no longer leaks the old formatting into the run's current formatting when loading.

### Fields, notes, bookmarks, properties, append (Phase 8)

- **Bookmarks**: `Bookmark` (name with Word's rules, column bookmarks) with start/end marker runs (`Run.Bookmark`, `BookmarkMark`) that may sit in different paragraphs; `Paragraph.BookmarkStart` / `BookmarkEnd` / `Bookmarked(name, text)`; `Document.GetBookmarks()`. Loaded from paragraphs, from between paragraphs and table rows/cells (placed at the next paragraph), headers/footers, notes and text boxes; ids are assigned on save.
- **Internal links**: `Paragraph.InternalLink(text, bookmark)`; loaded `w:hyperlink` with only `w:anchor` gives `Run.HyperlinkAnchor`; `Run.HyperlinkTooltip`; `Run.IsLink`.
- **Fields**: every field is modelled — `Field` (instruction, `FieldType`, `Argument`, `Dirty`, `Locked`) with begin / separate / end marker runs (`Run.FieldMark`) and the cached result as ordinary runs between them, also across paragraphs (a table of contents). Helpers `Paragraph.Field(instruction, cachedResult)`, `Date(picture)` (cached with today's date), `Ref`, `PageRef`, `Seq`, `FieldMarker`; `Document.AddTableOfContents(from, to, title)` with `Document.UpdateFieldsOnOpen` (settings w:updateFields). Nested fields inside an instruction (IF { MERGEFIELD … }) load with the inner result in the instruction; simple fields (w:fldSimple) round-trip as simple fields. PAGE, NUMPAGES and SECTIONPAGES stay single field runs as before.
- **Footnotes and endnotes**: `Document.Footnotes` / `Endnotes` (`NoteCollection`, `Note` with paragraphs and tables), `Paragraph.Footnote(doc, text)` / `Endnote`, `NoteReference(note)` (also with a custom mark), `NoteMark()`; written with Word's separators, styles (footnote text / reference, added when missing) and settings; loaded from footnotes.xml / endnotes.xml with their pictures, links and bookmarks. Numbering and placement: `NoteProperties` (position, number format, start, restart) for the document (`Document.FootnoteProperties` / `EndnoteProperties`) and per section (`Section.FootnoteProperties` / `EndnoteProperties`, replacing the verbatim carry-through). `Document.GetNoteReferences()` gives every reference with the number and label Word shows (continuous or per section; a flag when numbering restarts per page). Lists in notes are counted as Word does (all footnotes one story); `GetImagePlacements` includes pictures in notes (`ImageHost.Footnote` / `Endnote`, `PlacedImage.Note`).
- **Symbols**: `w:sym` loads as `Run.Symbol` (`SymbolChar`: font and code) and is written back; `Paragraph.Symbol(font, code)`.
- **Document properties**: `Document.Properties` — title, subject, author, keywords, description, category, status, last modified by, revision, language, identifier, version, created / modified / last printed (core.xml), company, manager, template, hyperlink base (app.xml) and typed custom properties (custom.xml) — written and loaded. Unset values write as before ("Chuvadi.Docs" as author, the save time as created/modified).
- **`Document.Append(source, AppendOptions)`**: appends a copy of another document's body — content, images, lists (new ids), notes, the styles it uses that are missing here (or kept under new ids with `KeepSourceStyles`), bookmarks renamed on clashes together with the links and REF / PAGEREF / NOTEREF fields that point to them; optionally as a new section (`StartSection`) with the source's layout, headers and footers (`KeepSourceLayout`). The source is not changed.
- **For paginators (Layout item 7)**: floating tables are typed — `TableFormat.FloatingPosition` (`TableFloatingPosition`: anchors, offsets, relative alignment, distances from text) and `TableFormat.AllowOverlap`, also in effective table formatting (they were carried verbatim). Embedded fonts: `Document.Fonts` (`FontInfo` with alternate name, PANOSE, charset, family, pitch, signature and `EmbeddedFont` files as plain bytes with their font key; obfuscation removed on load and applied on save), `Document.EmbedFont(name, bytes, style)`, settings `EmbedTrueTypeFonts` / `SaveSubsetFonts`; the font table is written when the document has one. Text boxes: `Run.TextBox` (`TextBox`: inline or floating with `FloatingPosition`, size, relative size, rotation, insets, vertical anchor, auto-fit, fill and outline colour and width, paragraphs and tables), written as Word 2010+ wps shapes and loaded with their content; pictures inside text boxes are placed (`PlacedImage.TextBox`).
- Behaviour notes: a loaded document's footnotes, endnotes, bookmarks, fields, font table, text boxes and properties now survive load → save (they were dropped or flattened to text); text-box text is no longer part of its paragraph's text (`TextBox.GetText()`); shapes that are not text boxes still keep only their text; new APIs avoid bare-null ambiguity (`OverloadResolutionPriority`).

## 1.5.1 (2026-10-28)

Source compatibility fix (D-38: no source breaks in minor versions).

- `DocxTemplate.Fill(input, output, null)` compiles again and binds to the text-values overload, as before 1.5.0 (the `TemplateData` overloads made a bare `null` ambiguous). The pre-existing overload carries `[OverloadResolutionPriority(1)]`.
- The same applies to the other overload sets added in 1.5.0: `GetPlaceholders(null)` and `CheckTemplate(null)` bind to the path overloads, `TemplateData.Set(key, null)` sets an empty text value, and `SetItems(name, null)` binds to the item overload (both throw or behave as documented instead of failing to compile). Overload sets from 1.3–1.4 (`NumberingCollection.Contains` / `Remove`) were new together and have no earlier calls to break; `Document.Load`, `DocxReader.Open`, `SaveTo` and `AddParagraph` are unchanged since 1.1.
- A compile-guard test keeps these calls as written.

## 1.5.0 (2026-10-28)

Exact image anchoring (pictures as runs with their full geometry, read back by Document.Load), template blocks (repeating rows and blocks, conditions, nested data, formatted values), and the loader additions a paginator needs (hyperlink targets, positional tabs, stated page size, default tab stop).

### Images: exact anchoring (6b)

- **Document.Load reads pictures into the paragraph model**: each DrawingML picture becomes an image `Run` (`Run.Image`) at its exact place — inline in the text flow, or floating on its anchor paragraph — in the body, tables, nested tables, headers and footers. Previously loaded documents dropped their pictures on save (only `Document.Images` listed them). Load → save reproduces document.xml and headers exactly for files written by Chuvadi.Docs.
- **Full anchor geometry** on `FloatingPosition`: per-side distances from text (`DistanceTopPt` … , `EffectiveDistances`), wrap side (`WrapSide`: both, left, right, largest), wrap outline (`WrapPolygon`, edited flag), layout in table cell, simple absolute position (`UseSimplePosition`, `SimplePositionXPt/YPt`), plus the existing anchors, offsets, alignments, wrap type, behind/in front, z-order (`RelativeHeight`), lock and overlap.
- **Picture properties** on `ImageSpec`: `Crop` (`ImageCrop`, a:srcRect), `RotationDegrees`, `FlipHorizontal`, `FlipVertical`, `EffectExtent`, `InlineDistance`, `Name`, `Title`, `Hidden` — written and read back.
- **`Document.GetImagePlacements()`**: every picture with its paragraph (the anchor for floating pictures), run and run index, host (body/header/footer), section, header/footer object and table cell — what a paginator needs to place each image; use `GetEffectiveParagraphFormat` for the anchor paragraph.
- One parser and writer for pictures everywhere (`Document.SaveTo`, `Document.Load`, `DocxTemplate`, `DocxReader.Images()`): `ImageInfo` gains `Crop`, `RotationDegrees`, flips and `EffectExtent`, and its `Position` now carries the full geometry; template image placeholders write crop/rotation/wrap details too.
- **Percentage positions and sizes** (Word 2010+): `FloatingPosition.HorizontalOffsetPercent` / `VerticalOffsetPercent` (wp14:pctPosHOffset/V) and `ImageSpec.RelativeWidth` / `RelativeHeight` (`RelativeSize`: percent of page/margin frames, wp14:sizeRelH/V) are read and written back as Word writes them — mc:AlternateContent with a wp14 Choice and an absolute Fallback.
- **Linked pictures**: `ImageSpec.LinkUrl` (a:blip/@r:link with an external relationship) — a linked-only picture keeps its place and size with empty `Bytes`; "link and save" keeps both. Media in formats the library does not recognise (WebP is now recognised) are kept as opaque bytes instead of being dropped.
- **Markup compatibility**: run-level mc:AlternateContent takes the first Choice whose `Requires` namespaces are understood, else the Fallback.
- Only a drawing's own properties are read: a text box or group that contains a picture keeps its text and is not mistaken for that picture. Drawings that are not pictures (charts, SmartArt, shapes, groups, text boxes) keep their text as before (they are not image runs and are not written back); `DocxReader.Images()` still lists the first picture of a group or text box.
- `behindDoc` is kept for every wrap type (it was written only with Wrap None).
- Hostile values are clamped on load (negative sizes and distances, crops leaving nothing visible, huge polygons, stray elements inside position values); a picture whose media is missing is skipped. `DocxReader.Images()` (and so `Document.Images`) reads each media part once however many drawings show it.
- `Document.SaveTo(path)` writes to a temporary file beside the target and replaces the target only when the save succeeds — a failing save no longer leaves a truncated file or destroys the file being overwritten.
- Behaviour notes: the same picture bytes used several times are now stored as one media part (smaller files; document.xml unchanged); a loaded picture's default name ("Picture N") is renumbered on save; VML pictures (`w:pict`, Word 2003 style) still load as text only.
### Templates

- **Template data model**: `TemplateData` — text values, formatted values (`TemplateValue`: runs layered over the placeholder's formatting), images, flags, nested objects (`{{Customer.Name}}`), repeating collections (`AddItem`, `SetItems`, plain-value lists as `{{.}}`); lookups fall back to the enclosing scope. `TemplateData.From(textValues, imageValues)` adapts the classic dictionaries.
- **Repeats**: `{{#Items}}` … `{{/Items}}` expands table rows (markers in one row or across a group of rows), paragraph/table blocks (markers in their own paragraphs; a marker paragraph with other text keeps it), or run text inside one paragraph — nested to any depth with item scopes.
- **Conditions**: `{{?Flag}}` … `{{/Flag}}` and the inverse `{{^Flag}}` … `{{/Flag}}`, in the same three placements; truthy = true, non-empty text, a non-empty list, an object or an image. `{{#Obj}}` enters an object's scope.
- **Formatted values and per-item images**: a `TemplateValue` keeps the placeholder's font and size under the value's own bold/colour…; images set on items become one picture per repeated row.
- **Strict mode** (`TemplateOptions.Strict`): every missing value, marker without a partner or markers that cannot form a block are reported together in one `DocxTemplateException` and no output is written. Non-strict: `MissingValue = LeaveTag` (default, as before) or `Empty`.
- **Placeholder listing**: `DocxTemplate.GetPlaceholders(path | stream)` — name, kind (value, repeat, condition, inverted condition), enclosing blocks, part (body, headers, footers, notes) and block scope (inline, blocks, table rows).
- **Streams**: `DocxTemplate.Fill(Stream template, Stream output, TemplateData, TemplateOptions?, CancellationToken)` (non-seekable input buffered within the limits; both streams left open) and `Fill(path, path, TemplateData, …)`. `TemplateOptions` carries the template password, output encryption, read limits, `MaxBlockDepth` (32) and `MaxGeneratedItems` (1,000,000).
- **Split placeholders keep formatting**: a placeholder Word split across runs is gathered into its first run; the other runs of the paragraph keep their text and formatting (previously the whole paragraph was merged into its first run). Image placeholders no longer flatten their paragraph either.
- **Each repetition is expanded and filled on its own** and never read again: a value that looks like a placeholder or a block marker (e.g. text "{{Secret}}" typed by a user) stays literal at every level. Lookups follow the template's nesting first (innermost item outwards), then the data's own parents, so a list shared by several items sees each enclosing item; a missing value inside a repeat follows `MissingValue` / `Strict` directly (each problem reported once).
- **Rows in content controls**: repeat markers in table rows wrapped in `w:sdt` or `w:customXml` (both rows in one control, each in its own, or one wrapped and one plain) repeat the rows; later copies drop the optional content-control id. A one-cell row whose content is exactly a block (`{{#Items}}{{.}}{{/Items}}`, nothing else in the row) repeats the row (it was inline). A block can only clone or remove content inside the repetition being expanded. Block markers in other places (e.g. one in a table cell, the other outside the table) do not form a block, and when a block cannot form, the blocks inside it are still expanded.
- **Valid output after removal**: a cell, header, footer, note, text box or body left without a paragraph gets an empty one (a cell always ends with a paragraph); a table whose rows were all removed is removed.
- **Unique ids**: repeated content gets new drawing ids (wp:docPr), bookmarks with new ids and names (a bookmark half outside the repetition is dropped) and no duplicate Word paragraph ids; image relationship ids and drawing ids never clash with ids already in the package, also when an output is filled again as a template. The same image bytes are stored once.
- **Formatted values keep the placeholder's run properties** that Docs does not model (w14 effects, emphasis marks, revision marks…), in schema order; only the properties the value sets are replaced (fonts and language merge attribute by attribute). Line breaks in a value survive when an image placeholder before it splits the same text.
- **`DocxTemplate.CheckTemplate(path | stream)`** lists the problems a fill would meet whatever the data (unpaired markers, markers that cannot form a block). `GetPlaceholders` lists in document order.
- `TemplateData` refuses circular data (an object or item that is the data itself or an enclosing scope). `TemplateOptions` are validated, and `MaxGeneratedElements` (50,000,000 XML nodes) bounds repetition alongside `MaxGeneratedItems`; fills observe cancellation throughout.
- Hostile templates: placeholder scanning is linear (an unterminated `{{` followed by thousands of spaces no longer stalls), and markers nested in text can no longer exhaust the stack: at most `MaxBlockDepth` (64 to 1,024) block markers stay open at a time, older pending ones are left as text (reported as without a partner), and a fill still stops with `DocxTemplateException` beyond `MaxBlockDepth`. A value containing a character XML cannot hold (e.g. U+000B) is reported as a problem.
- Marker paragraphs are removed only when nothing else is in them: page and column breaks, symbols, positional tabs, note and comment references, pictures and fields keep the paragraph.
- `{{}}` and `{{#}}` (empty names) are not placeholders. `TemplateData.From` lets a text value win over an image of the same name (as the classic overloads did).
- Linear time: removals are deferred and done once per parent, so 20,000 repeated rows, or 20,000 separate condition blocks in one body, fill in about a second.
- Behaviour notes: placeholder names are trimmed and a leading `#`, `/`, `?` or `^` marks a block, so classic dictionary keys with surrounding spaces or such a first character no longer match; footnote/endnote and comment references inside repeated content are copied as they are (each copy points to the same note); filled text nodes always carry `xml:space="preserve"`; text written as `{{#…}}`, `{{?…}}`, `{{^…}}` or `{{/…}}` is now template syntax; a bool value prints as "true"/"false"; encrypted output is produced in memory (no temporary file); `Fill(path, path, null)` is now ambiguous at compile time — pass a typed dictionary or `TemplateData`.

### Loading, for paginators (requests from Chuvadi.Layout)

- **Hyperlink targets on loaded runs**: runs inside `w:hyperlink` get `Run.HyperlinkUrl` from the part's relationship (body, tables, headers, footers; a `w:anchor` is appended as `#fragment`). A loaded link keeps exactly its own character style — no Hyperlink style is implied — and is written back as a link. Internal links (anchor only) come with bookmarks in Phase 8.
- **Positional tabs**: `w:ptab` loads as a run with `Run.PositionalTab` (`PositionalTab`: `Alignment` left/center/right, `RelativeTo` margin/indent, `Leader`) and text "\t"; `Paragraph.PositionalTab(...)` adds one; written as Word writes it; `DocxReader` reads it as a tab.
- **`PageSetup.SizeStated`**: false when a loaded section has no valid `w:pgSz` (Word then applies its own default size); `Size` stays non-null (A4) so nothing breaks, and no `w:pgSz` is written back for it. A loaded paper code is now kept with any preset size (it was cleared unless the size was A4).
- **Only Word packages load**: `Document.Load` and `DocxReader.Open` throw `DocxFormatException` when the main part's content type is not a Word document, template or their macro-enabled forms (e.g. a workbook renamed .docx).
- **`Document.DefaultTabStopPt`** (settings `w:defaultTabStop`, read and written; null = not stated) and `EffectiveDefaultTabStopPt` (36pt when not stated).
- Requires the canonical shared-ooxml `shared/Chuvadi.Internal/OoxmlPackage.cs` (D-36; applied on main before this release): Docs uses its `GetPart` and case-insensitive part names.

## 1.4.0 (2026-10-28)

Lists (the full numbering model and Word-compatible list labels) and sections (multiple sections, columns, per-section headers and footers, page numbering, watermarks), both read back by Document.Load.

### Sections

- **Multiple sections**: `Document.AddSectionBreak(start)` (next page, continuous, even/odd page, next column) ends the current section on the last paragraph — the current `Section` object, with its headers, footers and watermark, becomes the ended section — and returns a new section whose layout is a copy (a different first page is kept, a page-number restart is not) with headers/footers linked to the previous ones; `Document.Sections`; `Paragraph.SectionProperties`; `Document.Section` is the last section, and `Page`, `Header`, `Footer`, `FirstPageHeader`, `FirstPageFooter`, `DifferentFirstPage` are now shortcuts into it (single-section output is byte-identical to 1.3.0).
- **Section model** (`Section`, w:sectPr in schema order): page setup, start type, text columns (`SectionColumns`: count, spacing, separator line, unequal `ColumnDefinition`s), page numbering (`PageNumbering`: format, restart value, chapter style and separator), line numbers (`LineNumbering`), page borders (`PageBorders`: sides, offset from text/page, which pages, in front/behind), vertical alignment, text direction, right-to-left layout and gutter, form protection, no endnotes, document grid (`DocumentGrid`), and the title-page flag (automatic by default).
- **Headers and footers per section**: default, first page and even page (`EvenPageHeader`/`EvenPageFooter`, with `Document.DifferentOddAndEvenPages`, automatic when even-page content exists); an empty header/footer of a later section is linked to the previous one unless `LinkToPrevious = false` (written blank); headers and footers can hold tables (`HeaderFooterContent.AddTable`, `Blocks`, `Tables`).
- **Page setup**: more preset sizes (A3, A5, B5, Executive, Tabloid) and custom sizes (`PageSize.Custom`, `SetCustomSize`, Word's 22-inch limit), header/footer distance, gutter, paper code and paper trays; `WidthPt`/`HeightPt` as laid out. Document settings `MirrorMargins` and `GutterAtTop`.
- **Text watermarks**: `Section.Watermark = new TextWatermark("DRAFT")` (font, colour, opacity, diagonal/horizontal, optional size) writes Word's WordArt watermark into the section's headers — creating header parts when there is no header content, carrying the inherited header text along when the header was linked — and loads back from Word files, staying in exactly the header types (default / first / even) that carried it.
- **Document.Load reads sections**: every section's properties and its header/footer parts (each part read once; shared parts shared), first/even headers, linked headers, blank headers, header tables, page-number fields (PAGE, NUMPAGES, SECTIONPAGES — simple and complex fields load as field runs again, with their run formatting, which is now written; an unterminated field keeps its text; other fields keep their result text), text watermarks and the document page settings (even-page headers that Word keeps hidden stay hidden). A header/footer part used by several sections is loaded once and shared, and written once. A malformed header/footer or settings part loads blank instead of failing the load. Previously headers, footers and all section settings were lost on load → save. Load → save reproduces document.xml and the header/footer parts exactly for files written by Chuvadi.Docs.
- List labels are counted per header/footer of every section; lists, styles and numbering used only in later sections' headers/footers are written.
- `HeaderFooterContent.Clear()` also removes tables; `RemoveTable`. Changing `PageSetup.Size` or the custom size clears a loaded `PaperCode`; unequal columns imply `equalWidth="0"`.
- Robust against hostile section properties: absurd or zero page sizes and margins, negative distances, spacings and start values are ignored, at most six header/footer references per section, 45 columns, line-number counts up to 100 and missing header parts are tolerated.
- Behaviour notes: loaded templates now come with their header/footer content, so `doc.Header.Add(..)` appends to it (use `SetText` / `Clear` to replace); a section's `Start` describes how THAT section begins (`AddSectionBreak(start)` sets it on the new section); a new section's layout starts as a copy of the previous one; header images and other drawings are not loaded (as in the body); `printerSettings` and section change history are not kept; footnote/endnote section properties are carried verbatim until notes are modelled.

### Lists

- **Numbering model** (`Document.Numbering`, `NumberingCollection`): list definitions (`NumberingDefinition`, w:abstractNum) with nine `NumberingLevel`s, and the list instances paragraphs use (`ListInstance`, w:num) with per-level `LevelOverride`s (start override, replacement level). Levels carry start value, all 63 `NumberFormat`s (ST_NumberFormat) plus `CustomFormat` (e.g. "001, 002, 003, ..." or Tamil digits), label text with %1–%9, label alignment, restart rule, legal numbering, suffix (tab / space / nothing), linked paragraph style, indent/tab formatting, label run formatting (e.g. a bullet font or colour), picture-bullet id, template code and tentative flag. Definitions carry name, nsid, template code, multi-level type, `StyleLink` and `NumStyleLink`.
- Presets: `AddBulletList(symbols)`, `AddNumberedList(format, pattern)` (e.g. `(LowerRoman, "({0})")`), `AddOutlineList()` (1. / 1.1. / 1.1.1.), `NumberingDefinition.PerLevel(...)`; `Numbering.Restart(list, level, startAt)` gives Word's "Restart at"; instances of one definition continue each other's numbering.
- **Paragraphs**: `Paragraph.ListInstance` / `SetList(list, level)`, `Document.AddListItem(text, list, level)`, and `NumberingSuppressed` (numId 0: switches off numbering a style would apply). `AddBullet` / `AddNumbered` / `ListKind` keep working through two built-in default lists and produce byte-identical output to 1.3.0. Setting `List = ListKind.None` removes a paragraph from any list.
- **Styles**: `StyleDefinition.ListInstance` / `ListLevel` / `NumberingSuppressed` for style-linked numbering (numbered headings), replacing the verbatim numPr carry-through.
- **List labels**: `Document.GetListLabels()` / `GetListLabel(paragraph)` return what Word shows for every list paragraph (`ListLabel`: text such as "2.3." or "iv)", number, level, list, effective level, suffix and effective label formatting). Counting follows Word: per story (body incl. tables and nested tables; each header/footer), instances of one definition share counters, start overrides restart at an instance's first use, deeper levels restart after a shallower item unless `RestartAfterLevel` says otherwise, a level skipped over counts once at its start, legal numbering shows decimals, and numbering through paragraph styles and `numStyleLink` is included. Rendered formats: decimal, decimal zero, roman, letters (aa, bbb after z), ordinal, English cardinal/ordinal text, hex, Chicago, full-width, enclosed circle / parenthesis / full stop, number in dash, ideographic digits, Hindi and Thai digits and custom digit formats; other formats fall back to decimal digits in labels (they are still written and read exactly). Verified against LibreOffice for every format it renders.
- **Effective paragraph formatting** now includes a list item's level formatting (indents, number tab): below the paragraph style when the numbering comes from the style, above it when numbering is applied to the paragraph directly — as Word renders List Paragraph items.
- **Document.Load reads numbering.xml** into the model and links paragraphs and styles to their lists (previously every foreign list became a plain bullet list). Load → save reproduces numbering.xml and document.xml exactly for files written by Chuvadi.Docs. From Word files it keeps custom number formats (Word's `mc:AlternateContent` form, read and written back as Word writes it), picture bullets with their images, `w:legacy`, `numIdMacAtCleanup`, unknown number-format tokens, a level's character style, and attributes such as `w15:restartNumberingAfterBreak` and `w16cid:durableId` (declared ignorable, as Word does).
- **Level-only numbering**: a `w:numPr` with only `w:ilvl` — on a style (e.g. Heading 2 based on a numbered Heading 1) or a paragraph (`Paragraph.StyleListLevel`) — selects the level of style numbering, and is written back.
- **Only the document's own lists number paragraphs**: `AddListItem` refuses a list from another document, a removed list or a built-in default list; a paragraph or style that still refers to such a list gets no label, no list indent and no `w:numPr` on save — labels, effective formatting and the saved file always agree.
- Ids: new list and definition ids never collide or overflow (a file using ids up to int.MaxValue makes new lists take the lowest free ids); a removed definition can be added again; `NumberingDefinition.Clone` does not copy the nsid; `ListInstance.TryGetOverride` looks up an override without creating one; `Restart` follows `numStyleLink` for the level's start value.
- Robust against hostile numbering parts: duplicate ids (first wins), out-of-range levels, `numStyleLink` cycles, `int.MaxValue` start values (no overflow) and dangling ids are handled; at most 32,768 definitions and instances are read; linking paragraphs to lists is linear time.
- **Malformed parts**: a well-formedness error inside a table, list level or style that .NET's subtree readers swallowed (the part loaded partly) now throws `XmlException`, for document.xml, styles.xml and numbering.xml alike.
- Fixes: a list or style used only inside a nested table now gets its numbering part and built-in style written (nested-table paragraphs were missed when collecting what the document uses).
- Behaviour notes: a `numId` with no list in numbering.xml is dropped on load (Word shows no number for it either); loaded list paragraphs keep their style (previously a foreign list item's Normal style was changed to List Paragraph); setting `ListInstance` clears a built-in `List` kind and setting it to null leaves the paragraph without direct list membership; `Paragraph.List` reads None for numbering that comes from the style; the built-in default lists behind `AddBullet` / `AddNumbered` appear in `ListLabel.List` with ids -1 / -2 and are not part of `Document.Numbering`.

## 1.3.0 (2026-10-28)

The style model with effective (resolved) formatting, the theme carried through, and the complete table model: table/row/cell properties, merges, nested tables, table styles with conditional formats, and exact load → save round-trip.

### Tables

- **Table formatting** (`DocTable.Format`, `TableFormat`): table style + `TableLook`, width (`TableWidth.Points` / `Percent` / `Auto`), alignment, indent, fixed/autofit layout, borders incl. inside lines (`TableBorders.Grid` / `Horizontal` / `NoBorders`), default cell margins, cell spacing, shading, right-to-left, band sizes, and the accessibility caption/description.
- **Rows**: height with rule (auto / at least / exact), can't-split, repeat-as-header (now settable), row alignment, hidden, grid-before/after for ragged tables.
- **Cells**: vertical merge (`VerticalMerge.Restart` / `Continue`), width, full shading, borders incl. diagonals, margins, vertical alignment, text direction (rotated headers), no-wrap, fit-text, hide-mark; **nested tables** (`TableCell.AddTable`, `NestedTables`, ordered `Blocks`; Word's trailing paragraph is written automatically).
- **Table styles**: `StyleDefinition.TableFormat`, `RowFormat`, `CellFormat` and conditional formats per `TableRegion` (whole table, odd/even row and column bands, first/last row and column, the four corner cells) with paragraph, run, border, margin, row and cell formatting; `Styles.AddTableStyle`. Replaces the verbatim carry-through of 1.3-dev.
- **Effective table formatting**: `Document.GetEffectiveTableFormat(table)`, `GetEffectiveCellFormat(TableCellRef)` (table borders mapped onto each cell edge, style cell format, applicable regions in Word's order, direct cell formatting) and table-aware `GetEffectiveRunFormat` / `GetEffectiveParagraphFormat(…, TableCellRef)` with the table style as the lowest style level in the toggle rule. Verified against Word's built-in "Light Grid Accent 1" style (bold heading-font header with 2.25pt rule, banded rows #D3DFEE).
- **Document.Load builds structured tables** — every table/row/cell property, merges, spans, ragged rows, nested tables (text in content controls inside cells is kept) — instead of text-only grids; load → save reproduces `document.xml` exactly, tables included. Hostile tables (huge spans, rows wider than the grid) are clamped and loaded.
- **Rows and cells**: legacy horizontal merges (`TableCell.HorizontalMerge`), the widths of skipped grid columns (`TableRow.WidthBefore` / `WidthAfter`) and per-row cell spacing (`TableRow.CellSpacingPt`) are read and written.
- Rows and cells wrapped in content controls or custom XML (`w:sdt`, `w:customXml`) are loaded with their content; the wrapper itself is not kept on save.
- Fixes: `tblLayout` is now written after `tblBorders`/`shd` as CT_TblPr requires; a spanned cell's width is the sum of the columns it covers (was only the first); empty text runs (`<w:t/>`) survive load → save.
- Robust against hostile tables: loaded tables are capped at Word's 63 grid columns (extra cells beyond the cap are dropped), a huge `gridSpan` or `gridBefore` can neither widen the grid nor push later cells out, placeholder cells are created only when accessed, ragged rows stay ragged on save (missing trailing cells are not invented), and a table nested inside itself is refused (`ArgumentException` from `TableCell.AddTable`; `InvalidOperationException` at save as a last guard) instead of overflowing the stack. `GridBefore`/`GridAfter` are clamped to the row when written.
- Nested tables are anchored to the paragraph they follow, so inserting or removing paragraphs earlier in the cell no longer moves them.
- Effective formatting follows ECMA-376 §17.7.6: conditional regions apply in the order whole table, column bands, row bands, first/last row, first/last column, then the corner cells (so the first column beats the header row and `nwCell` beats both); borders apply level by level, so a region's table border overrides an earlier level's cell border. A conditional format's table properties (`TableConditionalFormat.TableFormat`: shading, alignment, indent, spacing…) are kept, written and its shading applied; table styles write every stated table property, including `tblLook` and `tblW`. A `TableCellRef` outside its table throws `ArgumentOutOfRangeException`.
- Behaviour notes: loaded tables keep exactly the borders the file states (`Borders` is false and `Format.Borders` holds them) instead of the legacy default grid; when no `tblLook` is set anywhere, Word's default look applies (`TableLook.Default`, 0x04A0: header row, first column, row banding — what Word and LibreOffice do); floating-table positioning is carried verbatim; conditional-formatting marks on cells (`cnfStyle`, a cache Word recomputes) and row-level property exceptions (`tblPrEx`) are not kept; `DocTable.GetText()` and `TableCell.GetText()` include the text of nested tables; table-style regions are written in ST_TblStyleOverrideType order (Word's order).

### Styles

- **Style model**: `Document.Styles` (`StyleCollection`) of `StyleDefinition`s — paragraph, character, table and numbering styles with id, name, aliases, basedOn, next, link, default, custom, quick-format, UI priority, hidden / semi-hidden / unhide-when-used, locked, auto-redefine, a `ParagraphFormat` and a run `TextFormat`. `AddParagraphStyle` / `AddCharacterStyle` helpers; `AddOrReplace`, `Remove`, `TryGet`, `GetDefault`.
- **Document defaults**: `Document.Defaults` (`RunFormat`, `ParagraphFormat`) replace the hard-coded Calibri 11pt; set e.g. `FontForAllScripts = "Nirmala UI"` once for a whole Indic document.
- **Custom styles in content**: `Paragraph.StyleId` (any style id; built-in ids map to `ParagraphStyle`) and character styles on runs via `Paragraph.StyledText(text, characterStyleId)` / `Run.CharacterStyleId`.
- **Effective formatting**: `Document.GetEffectiveRunFormat(paragraph, run)` and `GetEffectiveParagraphFormat(paragraph)` resolve document defaults → paragraph style chain → character style chain → direct formatting, with toggle properties combining by exclusive-or between paragraph and character styles (ECMA-376 §17.7.3), tab stops accumulating (Clear removes) and borders merging per side. Robust to basedOn cycles and missing styles. Verified against a Word-authored styles.xml (164 styles; Heading 1 resolves to Word's 14pt bold accent-1 heading font).
- **Document.Load reads styles.xml** — every style and the document defaults — and keeps custom paragraph and character style ids on content (previously unknown style ids became Normal). Load → save reproduces both `styles.xml` and `document.xml` exactly for documents written by Chuvadi.Docs.
- Built-in styles now come from the model, with the same look; headings and Title, Quote and List Paragraph are based on Normal with Next = Normal, headings keep with the next paragraph and keep their lines together (Word's behaviour), and style bold/size now also apply to complex-script text (`bCs`/`szCs`).
- **Theme carried through**: `Document.ThemeXml` holds the theme part (word/theme/theme1.xml) of a loaded document and writes it back, so theme fonts and colours survive load → save (verified: LibreOffice renders a Word-authored file in the same fonts before and after).
- **Never a dangling style reference**: built-in styles that content refers to but a loaded styles.xml lacks (Word lists only styles in use) — e.g. after adding a heading, hyperlink or list item to a loaded file — are written to the output; the document's own collection is not changed.
- Styles keep their numbering reference (`numPr`) verbatim through load → save until lists are modelled. (Table-style properties are modelled — see Tables.)
- Duplicate style ids in a loaded styles.xml: the first definition wins (linear time, robust to hostile files).
- Colour `auto` is kept as an explicit value (`ColorHex = "auto"`, also for underline colour) so it overrides an inherited colour; previously it read as "unset".
- Effective paragraph formatting: a level that sets a first-line indent replaces an inherited hanging indent (and vice versa), and explicit spacing replaces inherited auto-spacing. A paragraph referring to a non-paragraph style falls back to the default paragraph style.
- Design choice: toggles combined from the style levels replace a toggle set in the document defaults (the spec leaves this open; Word documents do not set toggles in docDefaults in practice).
- Not yet loaded: latent style information (Word regenerates it).

## 1.2.0 (2026-10-28)

Hardening for untrusted input, the complete character (run) and paragraph models, Indic/complex-script fixes, and cancellable, faster encryption.

### Fixes

- `DocxReader` text extraction no longer turns tab-stop definitions (`w:pPr/w:tabs`) into tab characters — Word documents with custom tab stops gained phantom leading tabs per stop — and ignores the style recorded in `w:pPrChange` history.
- `Document.SaveTo(Stream)` now leaves the caller's stream open (flushed, positioned at the end). Previously it disposed it, so save-to-MemoryStream-then-read failed.

### Paragraph model

- **`ParagraphFormat`** (`Paragraph.Format`, plus `ApplyFormat` / `Configure` / `Clone`) with the full paragraph-property set: alignment (now also distribute, kashida and Thai distributed), keep with next, keep lines together, page break before (`StartOnNewPage`), widow control, line-number and hyphenation suppression; space before/after (points or auto), line spacing (`LineSpacing.Multiple` / `Exactly` / `AtLeast`), contextual spacing; left/right/first-line/hanging indents and mirror indents; paragraph borders (top, left, bottom, right, between, bar) and shading; custom tab stops with alignment and leaders; outline level, bidi, font alignment, grid snapping; East Asian line-breaking toggles; and the paragraph mark's own run formatting (`MarkFormat`), which sets the height of empty paragraphs.
- Shared value types **`Shading`** (all 38 ST_Shd patterns, pattern color, fill, theme fill), **`BorderSpec`** (27 line styles, width, color, theme color, spacing, shadow, frame; Word's decorative art borders round-trip via `RawStyleToken`), **`TabStop`** and **`LineSpacing`**, reused by tables in a later phase.
- **`TextFormat.Shading`** carries full run shading; a plain fill still loads as `ShadingHex`. This closes the run-shading gap noted under the text model.
- **Heading 1–9**: `AddHeading` accepts levels 1–9 (previously 1–3) and `styles.xml` defines Heading 4–9 with outline levels.
- `Paragraph.Alignment` is now a shortcut for `Format.Alignment` (Left means inherit); existing code and output are unchanged.
- Robust against odd or hostile input: non-finite, underflowing or absurd measurements are ignored on load (never thrown), border width/spacing are clamped to the schema ranges, out-of-range outline levels and non-token `textAlignment` values are ignored. Values set through the API that cannot be written (undefined enum values, NaN measurements, a non-token `RawStyleToken`) fail clearly at save with `ArgumentException`/`ArgumentOutOfRangeException`.
- **Behaviour changes for loaded documents:** `jc="distribute"` now loads as `ParagraphAlignment.Distribute` (was `Justify`); a run's tabs and plain line breaks load inside its text (`\t`, `\n`) rather than as separate `IsTab` / `Break == Line` runs. An encrypted file opened with NO password now reports `DocxPasswordRequiredException` even when its spin count exceeds `MaxSpinCount` (the password check runs first).
- **Document.Load** reads every paragraph property, including Word's `w:start`/`w:end` indents and borders; tracked previous properties never override. A run (`w:r`) now loads as ONE `Run` whose text carries `\t` / `\n` for its tabs and line breaks, so a load → save round-trip reproduces `document.xml` exactly, paragraph properties included. Page, column and text-wrapping breaks remain explicit `Break` runs.

### Text model (run formatting, scripts, breaks)

- **Complete run formatting on `TextFormat`**: four font slots (`AsciiFont`, `HighAnsiFont`, `EastAsiaFont`, `ComplexScriptFont`) plus `FontForAllScripts`, theme fonts per slot and `FontHint`; complex-script `BoldComplexScript`, `ItalicComplexScript`, `SizeComplexScriptPt`, `ComplexScript`, `RightToLeft`; `Language` / `EastAsiaLanguage` / `ComplexScriptLanguage`; `UnderlineStyle` (all 18 styles) and `UnderlineColorHex`; `DoubleStrikethrough`, `Caps`, `SmallCaps`, `Hidden`, `Outline`, `Shadow`, `Emboss`, `Imprint`, `NoProof`; `VerticalPosition` (superscript/subscript), `BaselineShiftPt`, `CharacterSpacingPt`, `HorizontalScalePercent`, `KerningMinSizePt`; `ThemeColor` with tint/shade; `ShadingHex`. New toggles are tri-state (`bool?`) so they can switch an inherited effect off.
- **Indic / complex-script fix**: `Font` only ever filled the Latin slots, so Tamil, Devanagari or Malayalam text ignored it, and bold/size didn't apply to those scripts. `FontForAllScripts` and `ComplexScriptFont` set the slot those scripts use, and with `MirrorToComplexScript` (default on) `Bold`, `Italic` and `SizePt` also write `bCs`, `iCs` and `szCs`, as Word's toolbar does. Document defaults now include `szCs`, so complex-script text defaults to 11pt like Latin text instead of Word's 10pt fallback.
- **Breaks and tabs**: `Paragraph.Break(BreakType)` — line, page, column, and text-wrapping breaks that clear floating objects left/right/both — plus `LineBreak()` and `Tab()`. `\n`, `\r\n` and `\r` in text are written as `w:br`, and `\t` as `w:tab` (previously they landed inside `w:t` and rendered as spaces); the stored run text is unchanged.
- **Templates**: line feeds and tabs inside a FILLED value become `w:br` / `w:tab` in the same run, keeping its formatting. Untouched template text is never altered.
- **Formatted hyperlinks**: `Paragraph.Hyperlink(text, url, TextFormat)` layers formatting over the Hyperlink character style.
- **Document.Load reads every run property** through the same mapping the writer uses, and loads breaks, tabs, non-breaking and soft hyphens as runs; text inside text boxes is kept (flattened). Loaded formats carry complex-script properties exactly as stated (`MirrorToComplexScript = false`), so load → save reproduces `document.xml` exactly. Tracked previous paragraph properties (`w:pPrChange`) no longer override current ones on load, and `numId 0` is no longer treated as a list.
- `TextFormat.ExplicitlyOff` (`RunToggles`) carries bold/italic/strikethrough written as explicitly off (`w:val="0"`), so a run that cancels a style's bold round-trips; `highlight="none"` is kept likewise. Known gap until the shading model lands: run shading keeps only its fill color.
- Text boxes stored as `mc:AlternateContent` are read once (the `mc:Fallback` copy is skipped) and moved-away / deleted content (`w:moveFrom`, `w:del`) is no longer shown — by both `Document.Load` and `DocxReader`. Previously text-box text appeared twice.
- **Schema order fix**: `w:highlight` is now written before `w:u`, as CT_RPr requires (previously reversed).
- `DocxReader` text extraction maps non-breaking and soft hyphens to U+2011 and U+00AD.

### Shared crypto (shared/Chuvadi.Internal — additive)

- Key derivation observes a `CancellationToken` (checked every 4,096 rounds, ~10 ms) and the decryptor takes an optional spin-count cap, checked after EncryptionInfo is parsed and before any derivation. Chuvadi.Docs now passes `MaxSpinCount` and the caller's token straight through: cancelling `DocxReader.Open`, `Document.Load` or `DocxTemplate.Fill` on an encrypted file stops key derivation too. Existing internal signatures are unchanged (Sheets is unaffected until it opts in).
- The iterated hash is computed once per open/save instead of three times (the verifier keys and key-encryption key share it): opening an encrypted file is ~3.4× faster (1,000,000 spins: 2.4 s → 0.7 s), with byte-identical results. Cross-checked with msoffcrypto-tool (HMAC verified).

### Hardening for untrusted input

- **Resource limits** on `DocxReaderOptions`, applied by `DocxReader.Open`, `Document.Load` and `DocxTemplate.Fill`: `MaxEntries` (10,000), `MaxTotalUncompressedBytes` (1 GiB), `MaxCompressionRatio` (1,000:1 above `CompressionRatioThresholdBytes`, 1 MiB), `MaxXmlDepth` (256) and `MaxSpinCount` (500,000). Package limits are checked from the zip central directory before any part is inflated; the declared sizes are a hard ceiling because the runtime never inflates an entry past them. The spin count is read from EncryptionInfo before key derivation starts. Every limit is nullable; `DocxReaderOptions.CreateUnrestricted()` disables them all.
- **`DocxSecurityLimitException`** (derives from `DocxFormatException`) reports `Limit`, `Actual`, `Allowed` and `PartName`. `DocxFormatException` is no longer sealed.
- **Active-content detection** (detect only, never execute or fetch): `DocxReader.HasMacros`, `ContainsVbaProject`, `IsMacroEnabledPackage`, `MainPartContentType`, and `GetActiveContent()` returning `DocxActiveContent` — ActiveX controls, embedded OLE objects, altChunks, DDE/DDEAUTO fields (including instructions split across runs), remote attached templates, other fetch-on-render external resources, and every external reference verbatim.
- **Cancellation**: `CancellationToken` overloads on `DocxReader.Open` (path and stream), `Paragraphs`, `Tables`, `ExtractText`, `Images`, `SaveImages`, `GetActiveContent`, and new `Document.Load(path|stream, password, options, cancellationToken)` overloads. Checked on every XML node and every decompression buffer fill; cancellation latency measured at under a millisecond.
- `MaxPackageBytes` (1 GiB) bounds the input file/stream itself before it is buffered or decrypted.
- **Behaviour change:** a `MaxPartBytes` breach now throws `DocxSecurityLimitException` (`Limit = PartBytes`) instead of `InvalidDataException`, from every reader path, and also caps embedded media read by `Images()`; `Document.Load` no longer swallows it while collecting images.
- `DocxTemplate.Fill` gains an overload taking `DocxReaderOptions` and a `CancellationToken`; the existing overloads apply the default limits. A cancelled fill writes no output.
- `DocxReader.Open(stream)` takes ownership of the stream on every path (disposed with the reader, or when opening fails), accepts non-seekable streams (buffered, bounded), and opening a file path that turns out to be encrypted no longer leaks the file handle.
- Fix (pre-existing): an empty `<wp:inline/>`/`<wp:anchor/>` made `Images()` and `Document.Load` loop forever.
- DDE detection scans every WordprocessingML part (comments, glossary…), and a linked (external) OLE object is reported as an external resource, not an embedded object.
- README: fixed an image example that called the internal `AddBlock`.

## 1.1.0 (2026-06-12)

Image support — read, write, and templates.

- **Write**: insert inline and floating images anywhere a run can go — `Document.AddImage`, `Paragraph.Image`, `TableCell.SetImage`/`AddImage`. Full DrawingML emission (`wp:inline` and `wp:anchor`) with every floating option exposed: horizontal/vertical anchors (page/margin/column/character/line/paragraph and the four margin variants), named alignment or point offsets, all five wrap modes (square, tight, through, top-and-bottom, none), behind/in-front-of text, overlap and anchor locking, z-order, and wrap padding.
- **Auto-sizing**: `ImageSpec.FromFile`/`FromBytes` read pixel dimensions and DPI from PNG, JPEG, BMP, GIF, and TIFF headers (pure BCL, no System.Drawing) to compute display size in points; `ScaleToWidth`/`ScaleToHeight` preserve aspect ratio. Explicit sizing via `Inline`/`Float` for any format including EMF/WMF.
- **Read**: `DocxReader.Images()` returns every image (body, headers, footers) with bytes, content type, display size, placement, floating position, and — for images in tables — table/row/column location. `DocxReader.SaveImages(folder)` extracts them to disk. `Document.Load(...).Images` exposes the same on the editable model. This metadata is the input the planned PDF pipeline consumes.
- **Templates**: `DocxTemplate.Fill` gains an `imageValues` overload with two mechanisms — *text-to-image* (`{{Key}}` becomes an inline/floating image in place) and *replace-by-alt-text* (an existing template image whose alt text matches a key has its bytes swapped, keeping the template's position and size). Media parts, relationships, and content-type entries are injected automatically; everything else is still copied byte-for-byte.
- **Reader fix**: `[Content_Types].xml` `<Default Extension=...>` mappings are now honored when resolving parts, not just `<Override>` entries. This lets the reader open image (and other) media parts in documents authored by Word, which declare media via Default extension rules.

Cross-validated against python-docx (inline shape dimensions read back exactly; media bytes verified by SHA-256) and msoffcrypto-tool (encrypted documents containing images decrypt and round-trip).

## 1.0.0 (2026-06-11)

Initial release.

- **Writer**: paragraphs with run formatting (bold, italic, underline, strikethrough, font, size, color, highlight); styles (Title, Heading 1–3, Quote, Normal); alignment; bulleted/numbered lists with nesting; hyperlinks; page breaks; tables (borders, header rows, shading, column widths, column spans); headers/footers with PAGE/NUMPAGES fields and different-first-page; page setup (A4/Letter/Legal, portrait/landscape, margins).
- **Templates**: `DocxTemplate.Fill` replaces `{{Placeholders}}` in body, headers, footers, footnotes, endnotes while preserving everything else in the file byte-for-byte; handles placeholders split across runs; supports encrypted input and encrypted output.
- **Reader**: `DocxReader` (paragraph stream with styles, table grids, full-text extraction) with `MaxPartBytes` decompression cap; `Document.Load` builds an editable model with basic formatting.
- **Security**: OOXML Agile Encryption read/write (AES-256-CBC, iterated SHA-512 KDF, HMAC-SHA512 verified on decrypt) via the shared Chuvadi crypto internals; restrict-editing protection (`documentProtection`, iterated SHA-512 password hash); DTD processing prohibited everywhere.
- Pure BCL; zero NuGet dependencies; single-assembly DLL.

Cross-validated against python-docx and msoffcrypto-tool.

# Chuvadi.Slides.Legacy - Changelog

## 1.2.0 (2026-12-24)

Together with Chuvadi.Slides 1.2.0 under one tag (`slides-v1.2.0`); depends on exactly Chuvadi.Slides 1.2.0.

- **Fixed in r5 (D-643):** the limit on custom shows reads "More than 1 custom show" when the limit is 1.
- **Document properties (N2):**
  - SummaryInformation template, revision, last printed and application ([MS-OLEPS] §2.25.1).
  - DocumentSummaryInformation category, manager and company ([MS-OSHARED] §2.3.3.2.2).
  - User-defined properties ([MS-OSHARED] §2.3.3.2.3), named by the dictionary ([MS-OLEPS] §2.16, §2.17) in the
    section's code page. Every property is kept in file order with its stored type (`VT_…`), the reserved `_PID_` ones
    included.
- **Custom shows (N3):** named shows ([MS-PPT] §2.6.2 to §2.6.5) in `Presentation.CustomShows`. .ppt has no sections.
- **Embedded fonts (N4):**
  - The fonts in both font collections (the Environment's, §2.9.8, and the `"___PPT10"` FontCollection10Container,
    §2.9.11) are listed in `Presentation.EmbeddedFonts`.
  - Each has its face name, style from the blob's recInstance (§2.11.5), and `IsSubset` (fEmbedSubsetted, §2.9.10).
  - `PartName` is "PowerPoint Document" and `ContentType` is null (the file declares none; the data is Embedded
    OpenType).
  - Bytes are read on request, within `MaxImageBytes`, exactly as stored.
  - A blob before any font name or with an unknown style is reported and not listed.
- **Text (N5):** a paragraph's font alignment (TextPFException.fontAlign, §2.9.20), which was read and dropped, is in
  `TextParagraph.FontAlignment` as the stored number.
- **Fixed in r3 (Checker D-576, D-585):**
  - A WordArt shape with its own text box kept only the WordArt text and dropped the other silently (r2 regression).
    Both are kept now, the WordArt lines first, with a warning.
  - A turned shape's box as stored is kept in `StoredBounds`, beside the swapped `Bounds`.
  - MSOSPT 68 (`upArrow`) has its outline (Chuvadi.Slides r3).
- **Fixed from Layout's visual round on real decks (D-540):**
  - Embedded objects: one in a placeholder (a chart, typically) was taken for an empty placeholder and dropped with no
    warning. It is now shown by its stored picture, or kept as an `UnsupportedShape` when it has none. Every embedded
    object shown by its picture is reported (`unsupported-shape`).
  - Turned shapes: a slide-level shape turned by 45° up to 135°, or 225° up to 315°, stores the bounds it has once
    turned; its frame is now that box with width and height swapped about the same centre. Seen in real files; no
    specification states it (FORMAT-NOTES).
  - WordArt (geometry text, [MS-ODRAW] §2.3.22): the text was lost and a filled box drawn. It is now the shape's
    text, with its typeface, size, alignment and styles; the shape's fill and line paint the letters
    (`TextFont.Fill`, `TextFont.Outline`). A plain text shape (type 136) carries the "textPlain" warp, as a .pptx
    WordArt does. The shaping is reported (`text-effect`).
  - Callouts: shape types 61, 62 and 63 ([MS-ODRAW] §2.4.24) are drawn as the wedge callout presets, with the stored
    pointer. Before, they were boxes.

## 1.1.0 (2026-12-24)

Together with Chuvadi.Slides 1.1.0 under one tag (`slides-v1.1.0`); depends on exactly Chuvadi.Slides 1.1.0. Nothing
the reader sees is dropped silently any more (D-505, D-507).

- **Fixed:** a shape whose fill is "the background" (fill type 9, `msofillBackground`, [MS-ODRAW] §2.4.11) was drawn
  as a gradient; it now shows the slide's background (the master's for master shapes).
- **Now carried:** picture contrast, brightness, transparent colour, greyscale and black and white
  (`PictureShape.Adjustments`, [MS-ODRAW] §2.3.23); the character style's shadow and emboss bits (`TextFont.Shadow`,
  `TextFont.Emboss`, [MS-PPT] §2.9.16), which were read and thrown away; a pattern fill's bitmap (`PatternFill.Image`).
- **Now reported:** shape shadows, transitions and automatic timings (anything but a plain cut), animations, custom
  shows, embedded fonts (not exposed yet), category, manager, company and user-defined document properties, values
  out of range (font size, numbering start, opacity, first slide number; used clamped as before), and records a shape
  group cannot hold.
- **Fixed (rev2, D-518):** the document's programmable tags are now looked for where [MS-PPT] §3.6.1 puts them,
  inside the DocInfoList (RT_List), before the old place directly under the Document. Placeholder numbering from the
  document's `"___PPT9"` tag was missed in files that keep it there (since 1.0.0).
- **Now reported (rev2):** fonts embedded in the second font collection (FontCollection10Container in the
  `"___PPT10"` tag, [MS-PPT] §2.9.11), which were dropped without a warning.
- **rev3 (D-524, audit F-6):** the embedded-object warning carries the feature key "unsupported-shape".
- **Tests:** auditor 2's four `.ppt` probe decks as fixtures (`tests/Chuvadi.Slides.Legacy.Tests/Probes/D505`,
  unchanged), a test per finding and typed API tests; rev2 adds the N4 census (`PptFontCensusTests`: controls, and
  four tests that fail on rev1) and auditor 2's PS06 control (the `.ppt` holds solid red text, no outline).

## 1.0.0 (2026-12-08)

First release, together with Chuvadi.Slides 1.0.0 under one tag (`slides-v1.0.0`). Depends on exactly Chuvadi.Slides
1.0.0.

- **API:** `LegacySlides.Load` (stream, stream with password, path). It reads `.ppt`, `.pps` and `.pot`, and passes
  `.pptx` and `.odp` to Chuvadi.Slides, so one call opens all three families. The password overloads also open
  password-protected `.ppt` (RC4 CryptoAPI, the only encryption [MS-PPT] defines); a missing or wrong password throws
  `SlidesPasswordRequiredException`.
- **Reading** ([MS-PPT], [MS-ODRAW], [MS-OLEPS], over the shared hardened compound-file reader): Current User, the
  chain of saved edits (a loop is refused), persist directories (newest wins), slide size, fonts, slides, masters
  and notes, master shapes, schemes and backgrounds by the slide's flags, the OfficeArt shape tree (groups, anchors,
  shape types as preset names, the first adjust value, fills, lines, rotation and flips, names, alternative text),
  placeholders with the master's properties, text (UTF-16 and 8-bit atoms) with paragraph and character runs over
  the master's text styles, colour schemes, hyperlinks, fields, tables, hidden slides, comments, automatic numbering
  (shape and placeholder text, with the master's and document's numbering styles), picture bullets, colour references
  to the shape's own colours with their modifications, and SummaryInformation with its code page. **Pictures**
  through the shared OfficeArt reader: picture shapes and picture and texture fills (PNG, JPEG, TIFF as stored; EMF,
  WMF, PICT inflated when stored compressed; DIB as a BMP file); pictures linked by file name or URL are reported in
  `ExternalReferences` and never read. Macros (VBA) and embedded objects are reported, never run or opened.
- **Limits:** `MaxRecords`, `MaxRecordDepth`, `MaxPersistObjects`, `MaxEditChain`, `MaxBlipBytes`, together with the
  common `SlidesReadOptions` limits; the compound-file reader's limits are mapped onto `MaxInputBytes`,
  `MaxPartBytes`, `MaxRecords` and `MaxRecordDepth`. A chain of title masters is walked as a loop and bounded by
  `MaxStyleChainDepth`; a master's shapes are built once per colour scheme and shared by its slides; persist objects
  of a password-protected file are checked in offset order before their bodies are decrypted; an FBSE embeds only a
  BLIP.
- **Not yet:** the document properties of a password-protected file that keeps them encrypted (the
  `EncryptedSummary` stream; a warning), and colours of the viewer's system theme (shown as black with a warning).
- **Tests:** 52 in `Chuvadi.Slides.Legacy.Tests` (with the security review's regression tests, and the shape types' presets against the table), including comments, numbering, picture bullets, colour references,
  pictures and password-protected decks (40-, 56- and 128-bit keys, encrypted by a test-only encryptor written
  independently from [MS-OFFCRYPTO]) built record by record from the specifications, bit-flip, truncation, damaged
  encrypted decks and two fuzzed-deck contract tests, and a 256 KB-stack depth test.

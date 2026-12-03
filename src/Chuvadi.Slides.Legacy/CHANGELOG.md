# Chuvadi.Slides.Legacy - Changelog

## 1.0.0 (2026-12-04)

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

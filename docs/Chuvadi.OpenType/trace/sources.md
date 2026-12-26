# Sources log — Chuvadi.OpenType and Chuvadi.Text.Shaping (clean room, D-74)

Every external document read for the engine work, by phase. Only public specifications and Unicode
data. No shaping-engine source code, no chuvadi-pdf shaping code or data, no notes from the 3.26
shaping work. The pack's expected outputs are used as test data only.

## Phase 0 (2026-11-01)

OpenType 1.9.1 (Microsoft Learn), https://learn.microsoft.com/en-us/typography/opentype/spec/ :
- otff (The OpenType Font File: data types, table directory, font collections)
- cmap, head, hhea, hmtx, maxp, name, os2, post, glyf, loca, kern, cff

Adobe technical notes (normative references of the OpenType 'CFF ' chapter), https://adobe-type-tools.github.io/font-tech-notes/pdfs/ :
- 5176.CFF.pdf — The Compact Font Format Specification (4 Dec 2003)
- 5177.Type2.pdf — The Type 2 Charstring Format (16 Mar 2000)

W3C:
- WOFF File Format 2.0, https://www.w3.org/TR/WOFF2/ (used for the test-support decoder)
- WOFF File Format 1.0, https://www.w3.org/TR/WOFF/ (used for Woff1Decoder from 2026-11-04)

Unicode:
- UCD 17.0.0, https://www.unicode.org/Public/17.0.0/ucd/ : UnicodeData.txt, IndicSyllabicCategory.txt,
  IndicPositionalCategory.txt, DerivedCoreProperties.txt, Scripts.txt, ScriptExtensions.txt (kept for H6, not used yet),
  PropertyValueAliases.txt, CompositionExclusions.txt, NormalizationTest.txt (committed in tools/ucd/17.0.0/)
- Unicode License v3, https://www.unicode.org/license.txt
- UAX #44 Unicode Character Database, https://www.unicode.org/reports/tr44/
- The Unicode Standard 17.0, Chapter 3 Conformance, https://www.unicode.org/versions/Unicode17.0.0/core-spec/chapter-3/
- Apple Mac OS Roman mapping (data), https://www.unicode.org/Public/MAPPINGS/VENDORS/APPLE/ROMAN.TXT

Tooling only (no content used in code): the .NET install script (builds.dotnet.microsoft.com) and the NuGet
package index (api.nuget.org, for the xUnit test packages).

Not opened, searched for or recalled: HarfBuzz or any other shaping engine's source or internals, the chuvadi-pdf
repository's src/Chuvadi.Pdf.Text.Shaping/ and tools/shaping-data/, the Chuvadi.Pdf.Text.Shaping and Chuvadi.Pdf
packages.

## 2026-11-05

Unicode:
- UCD 18.0.0, https://www.unicode.org/Public/18.0.0/ucd/ (same file set as 17.0.0; downloaded to compare with 17.0.0 after
  d.2 named Unicode 18.0 for the reference build). Pinned in tools/ucd/18.0.0/ and used for the generated tables from
  phase 1 (D-190); tools/ucd/17.0.0/ removed.

Chuvadi.Pdf 3.31.0 packages (attached by Arun): Chuvadi.Pdf.Fonts.Rendering (sha256 a75a59b3...53d5) and
Chuvadi.Pdf.Fonts.Woff2 (sha256 2672e9f0...2154). Read: public type and member signatures (metadata) and the XML
docs only; no method bodies, no decompiling. Used for the oracle (FontFace.GetGlyphBounds returns FontBox).

Data from the Pdf chat (docs/Chuvadi.Text.Shaping/inputs/): d.2 generation settings, d.4 timings and the
ShapingTiming program (a benchmark that calls the public TextShaper API; it contains no shaping code), d.6
malformed-font fixtures with expected outcomes. Test data and test conditions only. The d.2 text mentions HarfBuzz
release notes; those were not opened.

## WOFF and WOFF2 decoding: sources (statement for the clean-room record, 2026-11-05)

Asked by the coordinator. Woff1Decoder.cs, Woff2Decoder.cs, WoffLimits.cs and the sfnt/collection writing in
SfntWriter.cs were written from these sources only:
- W3C WOFF File Format 1.0, https://www.w3.org/TR/WOFF/
- W3C WOFF File Format 2.0, https://www.w3.org/TR/WOFF2/
- OpenType 1.9.1 'otff' chapter (table directory, checksums, checkSumAdjustment, collections), and 'glyf', 'loca',
  'hmtx', 'head' for the transformed tables.
- .NET's own System.IO.Compression (ZLibStream for WOFF 1.0, BrotliDecoder for WOFF2), used through their public API.
  The zlib and Brotli specifications (RFC 1950, RFC 7932) were not needed and not read.

Not read, opened or consulted, even briefly: google/woff2, fontTools, Chuvadi.Pdf's code (including
Chuvadi.Pdf.Fonts.Woff2), or any other WOFF or WOFF2 implementation. The session's record of web requests shows the
two W3C pages as the only WOFF-related sources fetched. Chuvadi.Pdf.Fonts.Woff2 was used only as a black box, by
the oracle comparing its unpacked output with ours, through its public Woff2Unpacker.Unpack method. As with all
clean-room work, general background knowledge from training cannot be excluded with certainty; nothing was
deliberately recalled, and the similarity checker's review (clean, 2026-11-05) is the independent control.

Names: field and data-type names follow the specifications (numTables, totalSfntSize, flavor, origLength,
compLength, transformLength, metaOffset/metaLength, privOffset/privLength, numFonts, numGlyphs, indexFormat,
bboxBitmap, overlapSimpleBitmap as overlapBitmap, optionFlags, 255UInt16 as Read255UInt16, UIntBase128 as Base128).
Helper and method names (U8/U16/U32, Put16/Put32, AddBlock, DecodeCore, Inflate, ReconstructHmtx, Find, Skip) are
our own.

## Phase 1 start (2026-11-05)

- Carlito OFL.txt, https://raw.githubusercontent.com/googlefonts/carlito/main/OFL.txt (licence text only, committed with
  the d.6 base font in tests/Chuvadi.Text.Shaping.Tests/Fixtures/Malformed/).
- Pack updates from the Pdf chat (data and test tooling only; no shaping code): harness revision 2 (d.3) with GATE.md and
  corpus/cpsp-on.tsv; the D-188 contract change (CONTRACT.md, README.md, engine-skeleton/ShapingFeatures.cs); d.2
  revision 2; the d.5 behaviour corpus generated from 3.31.0. Read as data and as the contract.

## Phase 1: layout (2026-11-05)

OpenType 1.9.1 (Microsoft Learn), https://learn.microsoft.com/en-us/typography/opentype/spec/ :
- chapter2 (OpenType layout common table formats: ScriptList, FeatureList, LookupList, Coverage, ClassDef, Device and
  VariationIndex tables, FeatureVariations), gdef, gsub, gpos
- otvaroverview (default instance, normalized coordinates) and otvarcommonformats (item variation store), for D-194
- featuretags and the feature registry pages features_ae, features_fj, features_ko, features_pt, features_uz

## Chuvadi.Pdf v3.31.2 release packages (2026-11-08, D-248)

Downloaded from https://github.com/arunshivab/chuvadi-pdf/releases/tag/v3.31.2 and checked against the release's
SHA256SUMS.txt (all OK): Chuvadi.Pdf.Primitives, Filters, Objects, Fonts, Graphics, Fonts.Rendering and Fonts.Woff2,
3.31.2. Chuvadi.Pdf.Text.Shaping was not downloaded or opened. Used only as packages for the oracle and the pack
harness (public API); public signatures and XML docs are the only parts read.

## Phase 1: script tags, metrics, comparisons (2026-11-10, D-295)

OpenType 1.9.1 (Microsoft Learn), https://learn.microsoft.com/en-us/typography/opentype/spec/ :
- scripttags (the script tag registry: the Indic "v.2" tags, DFLT), for R-TS-0013
- name (name IDs 1, 2, 4, 6, 16, 17), os2 (usWeightClass, fsSelection, sTypo*, usWin*, sxHeight, sCapHeight,
  yStrikeout*, sFamilyClass), head (macStyle, bounding box), post (italicAngle, underline, isFixedPitch), hhea,
  for FaceMetrics (R-OT-0054 to R-OT-0056); cmap "Format 14" again, for R-OT-0058

Black boxes for testing only (D-163, D-206; nothing shipped references them, no source opened):
- fontTools 4.60.1 (pip), through its documented TTFont object model, in tools/Chuvadi.OpenType.LayoutDump/fonttools_dump.py:
  the same canonical dump of GDEF, GSUB and GPOS as our LayoutDump tool, compared line by line on all pack, oldtags
  and uvs fonts (identical, about 580,000 lines).
- FreeType: approved as a black box for the font reader (D-206 P14), but never run. No FreeType tool or output exists in
  the repository, and no rule cites it.
- HarfBuzz 15.0.0 through uharfbuzz 0.57.0: run only by the Phase B test chat, as a batch black box on inputs; only its
  outputs reached this chat, as the statements under `docs/Chuvadi.Text.Shaping/inputs/` (D-206 P14 (2)).

## Chuvadi.Pdf v3.32.1 release packages (2026-11-10, D-295)

Downloaded from https://github.com/arunshivab/chuvadi-pdf/releases/tag/v3.32.1 and checked against the release's
SHA256SUMS.txt (all OK): Chuvadi.Pdf.Primitives, Filters, Objects, Fonts, Graphics, Fonts.Rendering and Fonts.Woff2,
3.32.1. Chuvadi.Pdf.Text.Shaping was not downloaded or opened. Used only as packages for the oracle and the wrapper
(public API); public signatures and XML docs are the only parts read. Compared with 3.31.2, FontFace's public
signatures are unchanged and the oracle report is identical.

## Phase 2: Indic core and the north scripts (2026-11-15, D-386)

Microsoft Typography script development specs, https://learn.microsoft.com/en-us/typography/script-development/
(the page as downloaded, SHA-256 of the HTML):
- devanagari: 189deaec2a4d82438cafea348d08a524c4e8d4cc8ade71dc2be1ece728280fbd
- gujarati: 0a584d8b64e9e6cb10ad219fe1ade29b0b16d816cfb35d5af6845fd5771e93b2
- gurmukhi: 426f488535fd2d94ee6181b13761375f683fe98361e0bea76975d151e1808a21
- bengali: 7b1d4d3c5275019c0884beecdd7260e435cad988f1bbf7ff28944addfa848513
- oriya (Odia): 3fb45b7a220f6787bbebf048eaba756b9b13d223faa4cf82c754337ade233161

Unicode:
- The Unicode Standard 18.0, Chapter 12 South and Central Asia-I,
  https://www.unicode.org/versions/Unicode18.0.0/core-spec/chapter-12/ :
  c09c329c27b209a57e9f70b48b7d0734d7421ace9b372fb2c9f0c59cf2855606
- UCD 18.0.0 IndicSyllabicCategory.txt and IndicPositionalCategory.txt (already pinned in tools/ucd/18.0.0/)

OpenType and IETF, for Language.FromBcp47 (R-TS-0059):
- OpenType Language System Tags, https://learn.microsoft.com/en-us/typography/opentype/spec/languagetags :
  fd8f27d2f391ffbe9b8c2aabb558e9c951a8133744a18280031f84ad858281a7
- RFC 5646 Tags for Identifying Languages, https://www.rfc-editor.org/rfc/rfc5646.txt :
  5d9515f053163c80e7294a84d18217dc83471acc7caa9773da2ac40deeec8228
- ISO 639-2 code list (Library of Congress, ISO 639-2 Registration Authority), the ISO 639-1 to 639-2 correspondence,
  https://www.loc.gov/standards/iso639-2/ISO-639-2_utf-8.txt (fetched 2026-11-17) :
  42b71885e4dc885559fda5ad059fd81838cf4782cedb5fd08cc3431f7d067371
- Unicode Standard 18.0 Chapter 12 tables 12-1, 12-11, 12-17, 12-21, 12-23 ("Do Not Use"), for R-TS-0060: in the
  chapter 12 file above.

The two language inputs stay outside the repository, like the specs; tools/Chuvadi.Text.Shaping.LangGen reads them from
the paths given and writes their SHA-256 into the generated file's header.

Not used (C8, D-386): third-party write-ups of Indic shaping, because they are written from knowledge of a shaper's
source. Behaviour the specs leave open comes from black-box statements (docs/Chuvadi.Text.Shaping/inputs/), asked in
inputs/phase2-blackbox-questions.md.

## Phase 3 (Text.Shaping, from 2026-12-13)

Unicode:
- UAX #24 Unicode Script Property, revision 41, https://www.unicode.org/reports/tr24/ (fetched 2026-12-13), section 5
  "Implementation Notes", for R-TS-0101 :
  009e2e6db21ac136223966d3fb8d146c527e7f7714a22231ad3b812ad7827ded
- UCD 18.0.0 BidiBrackets.txt, https://www.unicode.org/Public/18.0.0/ucd/BidiBrackets.txt (fetched 2026-12-13), pinned in
  tools/ucd/18.0.0/ for R-TS-0101 :
  4b3b62e4a14b84ee752808c810c602534921c09a4a1bf78cfbee566d66c125b3
- UCD 18.0.0 ScriptExtensions.txt, already pinned in tools/ucd/18.0.0/, now read by the generator for R-TS-0101.
- UAX #9 Unicode Bidirectional Algorithm, https://www.unicode.org/reports/tr9/ (fetched 2026-12-13), BD16 only (a
  63-element bracket stack; U+3009 and U+232A compared as equivalent), for R-TS-0101 :
  3c281b38800bad85b16bf3a169b8cb693d8a2dbceb60903feb26e68a2659ee8a

Microsoft script development specs for the south Indic scripts (fetched 2026-12-13 from
https://learn.microsoft.com/en-us/typography/script-development/<script>; given to the D-415 author chat in
shaping-phase3-handover.zip):
- tamil 70c2eae96c4cf4dc8625f13d7d72775107ba81d222f9c512bc0e4741e3ad6dbf
- telugu a25430cd795a49ce69bfc5ba08517c4e4d2daf6a4c8d64ab5b46b4524bc6d7ec
- kannada 2fe59887579fb5ece318bdcd03ff907b0af4dee651802a0cd8d22eea940a5139
- malayalam 74df36aac5f86808cd3af23ae9157e9101bb32556beeb3515dce242a5a9d9f5c

D-514 stage 7 audit (Text.Shaping chat, 14 December 2026):
- OpenType cmap, "Windows platform (platform ID = 3)", the Symbol encoding paragraph ("A format 4 subtable would be
  used, typically with up to 224 graphic characters assigned at code positions beginning with 0xF020 ... some
  applications would represent the symbol characters in text using a single-byte encoding, and then map 0x20 to the
  OS/2.usFirstCharIndex value in the font"), https://learn.microsoft.com/en-us/typography/opentype/spec/cmap (read
  for the TS-06 question; nothing built from it yet).
- For R-OT-0059 and R-TS-0121 to R-TS-0124: only sources already listed (the OpenType table directory, common table
  formats, GSUB, GPOS, GDEF and cmap headers; UCD 18.0.0 Scripts.txt, ScriptExtensions.txt, IndicPositionalCategory.txt,
  IndicSyllabicCategory.txt and UnicodeData.txt's Bidi_Class; UAX #9, #24, #44). No shaper source; the audit report
  and its probe kit (Chuvadi's own tests, no shaper used) are the inputs.

## Glyph outlines, OpenType 0.3.0 (Text.Shaping chat as OpenType owner, 14 December 2026, D-531)

Read for R-OT-0061 to R-OT-0068. Specifications only; no other font reader's or rasterizer's source was read, and no
other reader's output is used as test data (D-531 item 135).
- OpenType 1.9.1 'glyf', https://learn.microsoft.com/en-us/typography/opentype/spec/glyf (simple and composite glyph
  descriptions, component flags, the transform, point matching, scaled and unscaled offsets).
- OpenType 1.9.1 CFF2, https://learn.microsoft.com/en-us/typography/opentype/spec/cff2 (header, INDEX, DICTs,
  FontDICTSelect, VariationStore, vsindex, blend).
- CFF2 CharString format (OpenType 1.8), https://learn.microsoft.com/en-us/typography/opentype/otspec180/cff2charstr
  (Appendix D changes from Type 2; end of data; maxstack; blend and vsindex; moveto closes the path; subroutine bias).
- Adobe TN #5177 "The Type 2 Charstring Format" (16 March 2000), Appendix B limits and Appendix C (endchar as seac).
- Adobe TN #5176 "The Compact Font Format Specification", https://adobe-type-tools.github.io/font-tech-notes/pdfs/5176.CFF.pdf
  (Table 9 FontMatrix and charset defaults; §13 charsets; Table 22 predefined charsets; Appendix B Standard Encoding,
  entered by hand into Tables/StandardEncoding.cs from the code and SID table).
- Adobe Type 1 Font Format, https://adobe-type-tools.github.io/font-tech-notes/pdfs/T1_SPEC.pdf (seac: the accent's
  origin at (adx, ady) from the base's).
- PostScript Language Reference, 3rd edition, §5.11.3 CIDFontType 0 (FontMatrix concatenation of the FDArray entry
  with the CIDFont's).
- Apple TrueType Reference Manual, chapter 1 "Digitizing Letterform Designs" (implied on-curve points).

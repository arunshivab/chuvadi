# Chuvadi.OpenType — trace log (D-74)

Every behaviour rule in the code carries a `// TRACE R-OT-nnnn` tag. Each entry below says what the
rule is, where it comes from, and which files carry the tag. The check in
`tests/Chuvadi.OpenType.Tests` (TraceLogTests) fails when a tag has no entry or an entry names a file
that does not carry its tag. The log is append-only: a changed rule gets a new entry that says which
entry it supersedes.

Source types:
- **spec**: a public specification, with its section. All read on 2026-11-01 (see sources.md).
- **decision**: a Chuvadi design decision where the specification leaves the choice open, with the reason.
  Decisions that change visible behaviour are listed for Arun's approval in the phase report.
- **technique**: ordinary engineering with no font-format content.

Short names used below:
- OTFF = OpenType 1.9.1, "The OpenType Font File", https://learn.microsoft.com/typography/opentype/spec/otff
- OT-cmap, OT-head, OT-hhea, OT-hmtx, OT-maxp, OT-name, OT-OS2, OT-post, OT-kern, OT-glyf, OT-loca, OT-CFF =
  the OpenType 1.9.1 chapter for that table, https://learn.microsoft.com/typography/opentype/spec/<table>
- TN5176 = Adobe Technical Note #5176, The Compact Font Format Specification, 4 Dec 2003
- TN5177 = Adobe Technical Note #5177, The Type 2 Charstring Format, 16 Mar 2000
- WOFF2 = W3C Recommendation, WOFF File Format 2.0, https://www.w3.org/TR/WOFF2/

## R-OT-0001
- Rule: All reads from font data are bounds-checked. A read outside the data returns 0 (or an empty slice) instead of throwing, so damaged or truncated tables read as empty data.
- Source: decision. CONTRACT.md "Bad input must not crash or hang"; design note v1 §(a) "malformed parts read as empty". Big-endian byte order: OTFF "Data Types".
- Code: src/Chuvadi.OpenType/Internal/BigEndian.cs

## R-OT-0002
- Rule: A tag is four bytes; a shorter tag text is padded with spaces; only printable ASCII U+0020–U+007E is allowed.
- Source: spec. OTFF "Data Types", Tag: "Array of four uint8s (length = 32 bits) used to identify a table, design-variation axis, script, language system, feature, or baseline", with the space-padding convention noted for 'cvt '; WOFF2 §4.1 note on padded tags.
- Code: src/Chuvadi.OpenType/Tag.cs

## R-OT-0003
- Rule: The first four bytes identify the container: 0x00010000, 'OTTO' or 'true' = one sfnt font; 'ttcf' = a collection. 'wOFF' and 'wOF2' are recognised and refused with a clear message in this version. Anything else is not a font.
- Source: spec. OTFF "Table Directory" (sfntVersion 0x00010000 or 'OTTO'; 'true' noted as used by Apple), OTFF "Font Collections"; WOFF2 §3.2 signature. Refusing WOFF: decision pending Arun's approval of WOFF support (design note v1, [APPROVE]).
- Superseded in part: WOFF and WOFF2 are decoded on load since 2026-11-05 (R-OT-0036, D-155).
- Code: src/Chuvadi.OpenType/FontCollection.cs

## R-OT-0004
- Rule: The table directory is numTables at offset 4, then 16-byte table records (tag, checksum, offset, length) from offset 12. Offsets are from the start of the file (also for a face of a collection). A record whose table lies outside the data, or repeats an earlier tag, is left out; checksums are not verified.
- Source: spec. OTFF "Table Directory" (TableDirectory and TableRecord layouts); OTFF "Font Collections" (offsets from the beginning of the TTC file). Leaving out bad or duplicate records: decision (R-OT-0001).
- Code: src/Chuvadi.OpenType/OpenTypeFont.cs

## R-OT-0005
- Rule: A 'ttcf' header has version (uint32), numFonts (uint32) and numFonts Offset32 values to each font's table directory. Versions 1.0 and 2.0 are read the same way (the 2.0 DSIG fields are not used).
- Source: spec. OTFF "Font Collections", "TTC Header".
- Code: src/Chuvadi.OpenType/FontCollection.cs

## R-OT-0006
- Rule: 'head' is read at its fixed field offsets (majorVersion 0 … glyphDataFormat 52; 54 bytes). A font without a 54-byte 'head', or with unitsPerEm 0, cannot be used and loading throws. magicNumber and checksumAdjustment are reported, not enforced. Dates are seconds since 1904-01-01 00:00 UTC.
- Source: spec. OT-head (field list and LONGDATETIME), OTFF "Data Types" (LONGDATETIME). Throwing only for a missing head / zero unitsPerEm: decision (values are unusable for scaling).
- Code: src/Chuvadi.OpenType/OpenTypeFont.cs, src/Chuvadi.OpenType/Tables/HeadTable.cs

## R-OT-0007
- Rule: 'maxp' version 0.5 has version and numGlyphs (6 bytes); version 1.0 (0x00010000, 32 bytes) adds the TrueType limits. A font without at least 6 bytes of 'maxp' cannot be used.
- Source: spec. OT-maxp (version 0.5 and version 1.0 layouts).
- Code: src/Chuvadi.OpenType/OpenTypeFont.cs, src/Chuvadi.OpenType/Tables/MaxpHheaTables.cs

## R-OT-0008
- Rule: Outline format: in an 'OTTO' font, 'CFF ' (else 'CFF2') decides; otherwise 'glyf' with 'loca' means TrueType; otherwise 'CFF ' or 'CFF2' if present; else none.
- Source: spec. OTFF "Table Directory" (sfntVersion 'OTTO' for CFF data, 0x00010000 for TrueType), OTFF "Tables Related to TrueType Outlines" and "Tables Related to CFF Outlines". Order when a font has both: decision.
- Code: src/Chuvadi.OpenType/OpenTypeFont.cs

## R-OT-0009
- Rule: Advance width of glyph g: hMetrics[min(g, numberOfHMetrics-1)].advanceWidth. Left side bearing: hMetrics[g].lsb for g < numberOfHMetrics, else leftSideBearings[g - numberOfHMetrics]. A glyph index outside 0..numGlyphs-1, or numberOfHMetrics = 0, gives 0.
- Source: spec. OT-hmtx ("the advance width value of the last record applies to all remaining glyph IDs"; leftSideBearings for glyph IDs >= numberOfHMetrics). Out-of-range glyph = 0: decision, to be checked against the FontFace oracle (design note v1 d.7).
- Code: src/Chuvadi.OpenType/OpenTypeFont.cs

## R-OT-0010
- Rule: 'hhea' is read at its fixed field offsets (36 bytes; numberOfHMetrics at 34). A shorter table is treated as absent.
- Source: spec. OT-hhea field list.
- Code: src/Chuvadi.OpenType/Tables/MaxpHheaTables.cs

## R-OT-0011
- Rule: 'OS/2' fields are read in the version 5 order; fields added in later versions are read only when the version and length include them (v0: 68 or 78 bytes, v1: 86, v2–4: 96, v5: 100).
- Source: spec. OT-OS2 "OS/2 Table Formats", versions 0 to 5 (checked field by field). The short 68-byte version 0 form: decision, read leniently.
- Code: src/Chuvadi.OpenType/Tables/Os2Table.cs

## R-OT-0012
- Rule: 'post' header: version, italicAngle (16.16 Fixed), underlinePosition, underlineThickness, isFixedPitch, four memory fields (32 bytes). Glyph names are not read in this version.
- Source: spec. OT-post "Header".
- Code: src/Chuvadi.OpenType/Tables/PostTable.cs

## R-OT-0013
- Rule: Mac OS Roman: bytes 0x00–0x7F map to the same code points; bytes 0x80–0xFF use the published Apple table.
- Source: spec/data. Unicode Consortium, MAPPINGS/VENDORS/APPLE/ROMAN.TXT (data file). Bytes 0x00–0x1F and 0x7F are not listed there; mapping them to themselves is a decision.
- Code: src/Chuvadi.OpenType/Internal/MacRoman.cs

## R-OT-0014
- Rule: 'name' versions 0 and 1: header (version, count, storageOffset), 12-byte name records, version 1 language-tag records after them. Strings: platform 0 and platform 3 (encodings 0, 1, 10) are UTF-16BE; (1, 0) is Mac Roman; others keep raw bytes only. GetName prefers (3, 1|10, 0x0409), then any Windows Unicode, then platform 0, then (1, 0, 0), then any decoded record.
- Source: spec. OT-name "Naming table header", "Name records", "Platform, encoding and language". Preference order: decision.
- Code: src/Chuvadi.OpenType/Tables/NameTable.cs

## R-OT-0015
- Rule: 'kern' version 0: header (version, nTables), subtables with (version, length, coverage); coverage bits 0–3 are horizontal, minimum, cross-stream, override; format in bits 8–15. Format 0 pairs are sorted by (left << 16 | right) and found by binary search. Format 2 is listed but its values are not read; Apple's version 1 table reads as having no subtables.
- Source: spec. OT-kern (KernHeader, subtable header, Format 0 "The KernPair records must be ordered…"; note that Apple's extensions are not supported in OpenType). Not reading format 2 values: decision (the text leaves the class-value arithmetic ambiguous; Windows supports only format 0 per OT-kern).
- Code: src/Chuvadi.OpenType/Tables/KernTable.cs

## R-OT-0016
- Rule: The Unicode map uses one subtable: among Unicode subtables (platform 0 with any encoding except 5; platform 3 with encoding 1 or 10) in a supported format, a 32-bit format (10, 12, 13) wins, then platform 3, then the higher encoding ID, then the earlier record. Without one: (3, 0) Symbol with code points looked up unchanged, then (1, 0) Mac Roman (language 0 first) with code points converted to Mac Roman bytes. The format 14 subtable is the one at (0, 5).
- Source: spec. OT-cmap "Encoding records and encodings" ("all other subtables are exclusive"; "the 32-bit encoding should be used by applications"; format 14 under platform 0 / encoding 5). The tie-break order and the Symbol/Mac Roman fallbacks: decision (the spec says an application "may choose … but should make this selection consistently"). No 0xF000 remapping for Symbol fonts: decision, listed for approval.
- Code: src/Chuvadi.OpenType/Tables/CharacterMap.cs

## R-OT-0017
- Rule: A glyph index read from 'cmap' that is not below the font's glyph count is treated as unmapped (0).
- Source: decision (R-OT-0001; such an index cannot name a glyph of the font). To be checked against the FontFace oracle.
- Code: src/Chuvadi.OpenType/Tables/CmapSubtable.cs

## R-OT-0018
- Rule: cmap format 0: glyphIdArray[256] of uint8 at offset 6.
- Source: spec. OT-cmap "Format 0: Byte encoding table".
- Code: src/Chuvadi.OpenType/Tables/CmapSubtable.cs

## R-OT-0019
- Rule: cmap format 2: subHeaderKeys[256] (value = subHeader index × 8) from offset 6, subHeaders of 8 bytes from offset 518. A byte whose key is 0 is a single-byte code through subHeader 0; otherwise it is the high byte of a two-byte code. The low byte must be in [firstCode, firstCode + entryCount); the glyph array entry is idRangeOffset bytes past the idRangeOffset field; a non-zero entry has idDelta added modulo 65536.
- Source: spec. OT-cmap "Format 2: High byte mapping through table".
- Code: src/Chuvadi.OpenType/Tables/CmapSubtable.cs

## R-OT-0020
- Rule: cmap format 4: segCountX2 at 6; endCode[] at 14; startCode[] after reservedPad; idDelta[], idRangeOffset[], glyphIdArray[]. Find the first segment whose endCode >= c; if startCode <= c: idRangeOffset 0 gives (c + idDelta) mod 65536, otherwise the glyph array entry at idRangeOffset + 2 × (c − startCode) bytes past the idRangeOffset word, and a non-zero entry gets idDelta added mod 65536.
- Source: spec. OT-cmap "Format 4: Segment mapping to delta values".
- Code: src/Chuvadi.OpenType/Tables/CmapSubtable.cs

## R-OT-0021
- Rule: cmap format 6: firstCode at 6, entryCount at 8, glyphIdArray from 10.
- Source: spec. OT-cmap "Format 6: Trimmed table mapping".
- Code: src/Chuvadi.OpenType/Tables/CmapSubtable.cs

## R-OT-0022
- Rule: cmap format 10: startCharCode (uint32) at 12, numChars at 16, glyph array from 20.
- Source: spec. OT-cmap "Format 10: Trimmed array".
- Code: src/Chuvadi.OpenType/Tables/CmapSubtable.cs

## R-OT-0023
- Rule: cmap formats 12 and 13: numGroups at 12; 12-byte groups (startCharCode, endCharCode, glyphID) from 16, sorted by start. Format 12 maps c to startGlyphID + (c − startCharCode); format 13 maps every code of the group to the same glyph. Groups are found by binary search.
- Source: spec. OT-cmap "Format 12: Segmented coverage" and "Format 13: Many-to-one range mappings".
- Code: src/Chuvadi.OpenType/Tables/CmapSubtable.cs

## R-OT-0024
- Rule: cmap format 14: numVarSelectorRecords at 6; 11-byte records (varSelector uint24, defaultUVSOffset, nonDefaultUVSOffset, offsets from the subtable start) sorted by selector. A sequence in the non-default table maps to its own glyph; one in the default ranges (startUnicodeValue, additionalCount) uses the base character's normal mapping; otherwise the sequence is not listed and the base mapping is used.
- Source: spec. OT-cmap "Format 14: Unicode variation sequences", "Default UVS table", "Non-Default UVS table".
- Code: src/Chuvadi.OpenType/Tables/CharacterMap.cs

## R-OT-0025
- Rule: TrueType glyph bounds are the xMin, yMin, xMax, yMax fields of the glyph header in 'glyf', at the 'loca' offset (short format: uint16 × 2; long: uint32). A glyph whose loca range is shorter than the 10-byte header has no outline.
- Source: spec. OT-glyf "Glyph headers"; OT-loca (short and long versions; "this means the glyph has no outline" when consecutive offsets are equal); OT-head indexToLocFormat.
- Code: src/Chuvadi.OpenType/Tables/GlyfBounds.cs

## R-OT-0026
- Rule: CFF data: Header (major 1, hdrSize), then Name INDEX, Top DICT INDEX, String INDEX, Global Subr INDEX, in that order. An INDEX is count (uint16), offSize, (count+1) offsets that are 1-based relative to the byte before the data; an empty INDEX is only the count.
- Source: spec. TN5176 §2 "Data Layout" (Table 1), §5 "INDEX Data" (Table 7), §6 "Header" (Table 8). OT-CFF (the 'CFF ' table holds CFF version 1 data).
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs

## R-OT-0027
- Rule: A CID-keyed font (Top DICT has ROS, FDArray and FDSelect) takes each glyph's local Subrs from the Private DICT of its Font DICT, chosen by FDSelect format 0 (one byte per glyph) or format 3 (ranges with a sentinel). Otherwise local Subrs come from the Top DICT's Private DICT.
- Source: spec. TN5176 §18 "CID-keyed Fonts", §19 "FDSelect", Table 10 "CIDFont Operator Extensions".
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs

## R-OT-0028
- Rule: DICT data: operands 32–246 (b0 − 139), 247–250, 251–254 (two-byte forms), 28 (int16), 29 (int32), 30 (real, nibbles 0–9 . E E- − end); operators 0–21, with 12 as an escape. Operators read: CharStrings (17), Private (18), CharstringType (12 6), ROS (12 30), FDArray (12 36), FDSelect (12 37), Subrs (19, relative to the Private DICT).
- Source: spec. TN5176 §4 "DICT Data" (Table 3 "Operand Encoding", Table 5 "Nibble Definitions"), Table 9 "Top DICT Operator Entries", Table 23 "Private DICT Operators".
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs

## R-OT-0029
- Rule: CFF glyph bounds come from running the glyph's Type 2 charstring: numbers (32–254, 28, 255 = 16.16), hints (stem counting for hintmask/cntrmask mask bytes), the width rule for the first stack-clearing operator, all path operators including the four flex forms, subroutine calls with the count-dependent bias (107 / 1131 / 32768), and the arithmetic and storage operators. The box covers every drawn segment's end points, the start point of each drawn subpath, and the x and y extremes of each Bézier curve; it is rounded outwards (floor of minima, ceiling of maxima). Subroutine depth is limited to 10 and each glyph to 200,000 operations. 'random' returns a fixed 0.5 so results are deterministic.
- Source: spec. TN5177 §3.1 "Type 2 Charstring Organization" (width), §3.2 "Charstring Number Encoding", §4 "Path Construction Operators" (rmoveto … flex1), "Hint Operators", "Arithmetic Operators", "Storage Operators", "Conditional Operators" (and, or, not, eq, ifelse), §4.7 "Subroutine Operators" (bias), Appendix B "Implementation Limits". OT-hmtx: for CFF, xMin (= left side bearing) and xMax "can be obtained from the CFF / CFF2 rasterizer". Using the exact curve extremes and outward rounding: decision, to be checked against the FontFace oracle (design note v1 d.7).
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs

## R-OT-0030
- Rule: endchar ends the charstring. Its deprecated accented-character form (four extra arguments, TN5177 Appendix C) is not composed; such a glyph's bounds come only from what it draws itself.
- Source: spec. TN5177 §4.1 endchar and Note 8 / Appendix C. Not composing: decision (deprecated form), listed as a known limitation.
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs

## R-OT-0031
- Rule: WOFF2 decoder: header fields, table directory entries (flags with known-tag index 0–62 or 63 + explicit tag; transform version in bits 6–7; null transform is 0 except 3 for glyf/loca), UIntBase128 (no leading 0x80, at most 5 bytes, no overflow) and 255UInt16 (253 = word, 254 = +506, 255 = +253). The Brotli stream must decode to the sum of the table lengths. (Collections: see R-OT-0037.)
- Source: spec. WOFF2 §3.1 "255UInt16 Data Type", "UIntBase128 Data Type", §3.2 "WOFF2 Header", §4.1 "Table directory format" (Known Table Tags), §5 "Compressed data format". Brotli via the .NET BCL (System.IO.Compression.BrotliDecoder).
- Code: src/Chuvadi.OpenType/Woff/Woff2Decoder.cs
- Moved: from tools/Chuvadi.Fonts.TestSupport into the library on 2026-11-05 (D-155); the rule is unchanged.

## R-OT-0032
- Rule: WOFF2 transformed 'glyf' (version 0): the seven stream sizes, then nContour, nPoints (255UInt16 per contour), flag, glyph, composite, bbox (bitmap of 4 × floor((numGlyphs+31)/32) bytes, then int16 values) and instruction streams, plus the optional overlapSimpleBitmap. Empty, simple and composite glyphs are rebuilt as standard 'glyf' records (simple glyph coordinates written as int16 deltas), the bounding box computed from all points unless explicit, glyph records padded to 4 bytes, and 'loca' rebuilt in indexFormat.
- Source: spec. WOFF2 §5.1 "Transformed glyf table format", "Reconstruction of Glyph Records", "Decoding of Empty Glyphs", "Decoding of Simple Glyphs", "Decoding of Composite Glyphs", "Decoding of Bounding Boxes"; §5.3 "Transformed loca table format"; OT-glyf for the output record layout.
- Code: src/Chuvadi.OpenType/Woff/Woff2Decoder.cs
- Moved: from tools/Chuvadi.Fonts.TestSupport into the library on 2026-11-05 (D-155); the rule is unchanged.

## R-OT-0033
- Rule: WOFF2 point triplets: the flag's top bit set means off-curve; the low 7 bits index the 128-row triplet table (byte count, X/Y bits, delta X/Y, signs).
- Source: spec. WOFF2 §5.2 "Decoding of variable-length X and Y coordinates", Triplet Encoding table.
- Code: src/Chuvadi.OpenType/Woff/Woff2Decoder.cs
- Moved: from tools/Chuvadi.Fonts.TestSupport into the library on 2026-11-05 (D-155); the rule is unchanged.

## R-OT-0034
- Rule: WOFF2 transformed 'hmtx' (version 1): flags (bit 0: lsb[] omitted, bit 1: leftSideBearing[] omitted; other bits must be 0), advanceWidth[numberOfHMetrics], then the arrays present; omitted side bearings are the glyphs' xMin from the rebuilt 'glyf' (0 for empty glyphs).
- Source: spec. WOFF2 §5.4 "Transformed hmtx table format".
- Code: src/Chuvadi.OpenType/Woff/Woff2Decoder.cs
- Moved: from tools/Chuvadi.Fonts.TestSupport into the library on 2026-11-05 (D-155); the rule is unchanged.

## R-OT-0035
- Rule: `FaceProgram` of a collection face is a new sfnt: the face's sfntVersion; numTables, searchRange (16 × the largest power of two <= numTables), entrySelector (its log2) and rangeShift (numTables × 16 − searchRange); table records sorted by tag; each table copied unchanged and padded with zeros to a 4-byte boundary; each record's checksum the uint32 sum of the padded table; 'head' checkSumAdjustment set to 0 for the sums and then to 0xB1B0AFBA minus the whole font's sum. The face's 'DSIG' table is left out. For a plain sfnt, FaceProgram is the loaded bytes unchanged.
- Source: spec. OTFF "Table Directory" (TableDirectory fields and their formulas, "The records in the array must be sorted in ascending order by tag", 4-byte alignment) and "Calculating Checksums" (checksum algorithm, checkSumAdjustment = 0xB1B0AFBA − sum). Dropping DSIG: decision D-153 (Arun, 2026-11-05).
- Code: src/Chuvadi.OpenType/Internal/SfntWriter.cs

## R-OT-0036
- Rule: Data starting with 'wOFF' is WOFF 1.0 and is decoded on load; data starting with 'wOF2' is WOFF 2.0 (R-OT-0031 to R-OT-0034, R-OT-0037). WOFF 1.0: 44-byte header (signature, flavor, length, numTables, reserved, totalSfntSize, versions, metadata and private block offsets and lengths) and 20-byte table directory entries (tag, offset, compLength, origLength, origChecksum). The file is rejected when the reserved field is not zero, a block or table lies outside the file or overlaps another, compLength > origLength, totalSfntSize differs from 12 + 16 × numTables + the padded table lengths, or a zlib-compressed table does not inflate to exactly origLength. compLength = origLength means stored uncompressed. The sfnt is rebuilt with the tables in their file order, the directory sorted by tag with recomputed searchRange, entrySelector and rangeShift, and the stored checksums kept, so a well-formed input font comes back byte for byte. FontCollection.Kind reports Woff or Woff2; Data is the decoded font.
- Source: spec. WOFF 1.0 §4 "WOFF Header", §5 "Table Directory", §6 "Font Data Tables"; zlib via the .NET BCL (System.IO.Compression.ZLibStream). Supporting WOFF: D-155.
- Code: src/Chuvadi.OpenType/Woff/Woff1Decoder.cs, src/Chuvadi.OpenType/FontCollection.cs

## R-OT-0037
- Rule: A WOFF2 file whose flavor is 'ttcf' carries a collection directory after the table directory: version (uint32), numFonts (255UInt16), then per font numTables (255UInt16), flavor (uint32) and numTables table indexes (255UInt16) into the table directory. Tables are decoded once and shared; each font's glyf and loca must be a pair (loca right after glyf when transformed); a transformed hmtx uses that font's hhea, maxp and glyf. The output is a 'ttcf' version 1.0 collection with each table stored once, recomputed checksums, and each font's head.checkSumAdjustment computed over that font's own directory and tables.
- Source: spec. WOFF2 §4.2 "Collection directory format" (including "a decoder MUST either set the TTC Header fields {ulDsigTag, ulDsigLength, ulDsigOffset} … to null or convert the TTC header format to version 1"), §5.1 and §5.4; OTFF "Font Collections". Per-font checkSumAdjustment in a collection: decision (the specifications do not say how to compute it for shared tables).
- Code: src/Chuvadi.OpenType/Woff/Woff2Decoder.cs, src/Chuvadi.OpenType/Internal/SfntWriter.cs

## R-OT-0038
- Rule: A WOFF or WOFF2 file that declares more than 256 MiB of decoded font data is refused with OpenTypeFormatException before anything that size is allocated.
- Source: decision (hostile-input guard; the specifications set no limit). The limit is internal; making it an option is listed for Arun.
- Superseded by R-OT-0057 (D-205 P5(b)); the tag stays beside R-OT-0057 at the same places.
- Code: src/Chuvadi.OpenType/Woff/WoffLimits.cs, src/Chuvadi.OpenType/Woff/Woff1Decoder.cs, src/Chuvadi.OpenType/Woff/Woff2Decoder.cs

## R-OT-0039
- Rule: A transformed WOFF2 'glyf' is paired with the next transformed 'loca' entry in the table directory, which need not come right after it; each transformed loca belongs to exactly one glyf, and in a collection each font's glyf and loca must be that pair.
- Source: spec + decision. WOFF2 §4.1 requires encoders to put loca right after glyf and §5.3 requires loca's transformLength to be 0; the pack's LiPi Sans WOFF2 files have other tables between them (found by running the decoder on the pack fonts, 2026-11-05), so the decoder accepts the next transformed loca instead of rejecting the file.
- Code: src/Chuvadi.OpenType/Woff/Woff2Decoder.cs

## R-OT-0040
- Rule: 'GSUB' and 'GPOS' are read as layout tables when they are at least 10 bytes long and their major version is 1; otherwise the property is null. Header: majorVersion, minorVersion, ScriptList, FeatureList and LookupList offsets (Offset16, from the table start), and for minor version 1 or later a FeatureVariations offset (Offset32; 0 when absent). Every view is lenient: a field read outside the table reads as 0, so damaged parts read as empty lists, never as an exception.
- Source: spec. OpenType 1.9.1 GSUB "GSUB Header" (versions 1.0 and 1.1), GPOS "GPOS Header"; chapter2 "Script List Table and Script Record", "Feature List Table", "Lookup List Table". Lenient reading of damaged data: decision (design note v1, hostile input never throws from the views).
- Code: src/Chuvadi.OpenType/OpenTypeFont.cs, src/Chuvadi.OpenType/Layout/LayoutTable.cs

## R-OT-0041
- Rule: Coverage format 1 is a sorted glyph array whose index is the coverage index; format 2 is sorted range records (startGlyphID, endGlyphID, startCoverageIndex) whose index is startCoverageIndex + glyph − startGlyphID. Both are looked up by binary search; a glyph outside 0..65535, an unknown format or a glyph not listed gives −1. GetGlyphs lists (glyph, coverage index) in table order.
- Source: spec. OpenType 1.9.1 chapter2 "Coverage Table" (Coverage Format 1, Coverage Format 2).
- Code: src/Chuvadi.OpenType/Layout/Common.cs

## R-OT-0042
- Rule: Class definition format 1: startGlyphID and a classValueArray for consecutive glyphs; format 2: sorted ClassRangeRecords (startGlyphID, endGlyphID, class) searched by binary search. A glyph not listed, or an absent or unknown table, is class 0.
- Source: spec. OpenType 1.9.1 chapter2 "Class Definition Table" ("Any glyph not included in the range of covered glyph IDs automatically belongs to Class 0").
- Code: src/Chuvadi.OpenType/Layout/Common.cs

## R-OT-0043
- Rule: A Device table (deltaFormat 1, 2 or 3: signed 2-, 4- or 8-bit deltas packed in uint16 words, most significant first) gives a pixel delta for ppem sizes startSize..endSize and 0 outside. deltaFormat 0x8000 is a VariationIndex table (outer and inner index); at the default instance its delta is 0 (D-194), so DefaultInstanceDelta is always 0.
- Source: spec. OpenType 1.9.1 chapter2 "Device and VariationIndex Tables"; otvaroverview (deltas apply only away from the default instance). Default instance only: decision D-194.
- Code: src/Chuvadi.OpenType/Layout/Common.cs

## R-OT-0044
- Rule: FeatureVariations (version 1.0 only) is evaluated once at the default instance, where every normalized axis coordinate is 0. Records are tried in order and the first that matches is used: a null ConditionSet offset matches; a condition of a format other than 1 makes its set not match; a format 1 condition whose axisIndex is not below the 'fvar' axis count makes the record be ignored; a format 1 condition matches when filterRangeMinValue ≤ 0 ≤ filterRangeMaxValue. A matching record whose FeatureTableSubstitution major version is not 1 is skipped and the next record is tried.
- Source: spec. OpenType 1.9.1 chapter2 "FeatureVariations Table", "ConditionSet Table", "Condition Table Format 1: Font Variation Axis Range", "FeatureTableSubstitution Table"; otvaroverview "Coordinate Scales and Normalization" (default instance = 0). Default instance only: decision D-194.
- Code: src/Chuvadi.OpenType/Layout/LayoutTable.cs

## R-OT-0045
- Rule: GetFeatureAtDefaultInstance(i) returns the alternate feature table that the chosen FeatureTableSubstitution lists for feature index i (records sorted by featureIndex; the alternate table offset is from the substitution table), keeping the feature's tag; with no chosen record, no entry for i or a null offset, it returns the FeatureList's own feature.
- Source: spec. OpenType 1.9.1 chapter2 "FeatureTableSubstitution Table" ("substitutions … sorted in increasing order of featureIndex values"; the alternate table replaces the default feature table).
- Code: src/Chuvadi.OpenType/Layout/LayoutTable.cs

## R-OT-0046
- Rule: A lookup's subtables are read from the lookup's offsets. An Extension subtable (GSUB type 7, GPOS type 9; format 1) is resolved to the subtable at its Offset32, with its extensionLookupType as the effective type; an extension whose format is not 1, whose type is the extension type itself, or whose offset is null gives an empty subtable. MarkFilteringSet is read only when lookupFlag bit 0x0010 is set (−1 otherwise).
- Source: spec. OpenType 1.9.1 chapter2 "Lookup Table" (LookupFlag bit enumeration, markFilteringSet); GSUB "Lookup Type 7: Extension Substitution" and GPOS "Lookup Type 9: Extension Positioning" ("extensionLookupType … must be set to any lookup type other than 7/9").
- Code: src/Chuvadi.OpenType/Layout/Lookup.cs

## R-OT-0047
- Rule: Substitution views. Single format 1 adds deltaGlyphID modulo 65536; format 2 reads substituteGlyphIDs by coverage index. Multiple and Alternate read the sequence or alternate set at the coverage index. Ligature reads the ligature set at the coverage index of the first component; each ligature has ligatureGlyph, componentCount and componentCount − 1 following components. Reverse chaining single (type 8) reads backtrack and lookahead coverages and substituteGlyphIDs by coverage index.
- Source: spec. OpenType 1.9.1 GSUB "Lookup Type 1" ("Addition of deltaGlyphID is modulo 65536"), "Lookup Type 2", "Lookup Type 3", "Lookup Type 4", "Lookup Type 8".
- Code: src/Chuvadi.OpenType/Layout/Substitution.cs

## R-OT-0048
- Rule: Contextual and chained contextual subtables (GSUB 5/6, GPOS 7/8), formats 1–3. Format 1 rule sets are indexed by coverage index and format 2 class sets by the input class of the first glyph; input sequences start at the second glyph (index 1). Format 3 lists one coverage per glyph. Each rule gives its backtrack, input and lookahead sequences and its (sequenceIndex, lookupListIndex) records. The GSUB and GPOS forms share this layout.
- Source: spec. OpenType 1.9.1 chapter2 "Sequence Context Format 1/2/3", "Chained Sequence Context Format 1/2/3", "Sequence Lookup Record".
- Code: src/Chuvadi.OpenType/Layout/Contextual.cs

## R-OT-0049
- Rule: A ValueRecord holds the fields its ValueFormat bits name, in bit order (xPlacement, yPlacement, xAdvance, yAdvance, then four Device/VariationIndex offsets), each 2 bytes. Device offsets are from the start of the parent table: the positioning subtable, or the PairSet for PairPos format 1. Anchor formats 1–3 give x and y; format 2 adds a contour point index; format 3 adds Device/VariationIndex offsets from the anchor.
- Source: spec. OpenType 1.9.1 GPOS "Value Record" ("offsets … from beginning of the immediate parent table"), "Anchor Tables" formats 1–3.
- Code: src/Chuvadi.OpenType/Layout/Positioning.cs

## R-OT-0050
- Rule: Single positioning format 1 applies one ValueRecord to every covered glyph, format 2 one per coverage index. Pair positioning format 1 finds the second glyph by binary search in the PairSet of the first glyph's coverage index; format 2 uses ClassDef1 of the first glyph and ClassDef2 of the second, and the first glyph must be covered.
- Source: spec. OpenType 1.9.1 GPOS "Lookup type 1 subtable: single adjustment positioning", "Lookup type 2 subtable: pair adjustment positioning" (PairSet: "Array of PairValue records, ordered by glyph ID of the second glyph"); chapter2 "Class definition table" ("Any glyph not covered by a ClassRange record is assigned to Class 0").
- Code: src/Chuvadi.OpenType/Layout/Positioning.cs

## R-OT-0051
- Rule: Cursive attachment gives the entry and exit anchors of a covered glyph from its EntryExitRecord; a null anchor offset means no anchor.
- Source: spec. OpenType 1.9.1 GPOS "Lookup type 3 subtable: cursive attachment positioning", "Cursive attachment positioning format 1".
- Code: src/Chuvadi.OpenType/Layout/Positioning.cs

## R-OT-0052
- Rule: Mark attachment (GPOS 4 mark-to-base, 5 mark-to-ligature, 6 mark-to-mark): the mark coverage and MarkArray give a mark's class and anchor; the target coverage gives the base, ligature or mark2 record, whose anchor for the mark class is read from the BaseArray, Mark2Array or the ligature's ComponentRecord for the chosen component. A class at or above markClassCount, a component out of range or a null anchor offset reads as no anchor.
- Source: spec. OpenType 1.9.1 GPOS "Lookup Type 4", "Lookup Type 5", "Lookup Type 6", "Mark Array Table".
- Code: src/Chuvadi.OpenType/Layout/Positioning.cs

## R-OT-0053
- Rule: 'GDEF' is read when at least 12 bytes long with major version 1: GlyphClassDef (classes 1 base, 2 ligature, 3 mark, 4 component; anything else unclassified), AttachList, LigCaretList, MarkAttachClassDef, MarkGlyphSetsDef from version 1.2 (format 1, Offset32 coverages), and the ItemVariationStore offset from version 1.3 (read, not applied: default instance). Ligature caret format 1 and 3 give a coordinate (format 3's Device delta is not applied), format 2 a contour point index.
- Source: spec. OpenType 1.9.1 GDEF "GDEF Header" (versions 1.0, 1.2, 1.3), "Glyph Class Definition Table", "Attachment Point List Table", "Ligature Caret List Table", "Mark Attachment Class Definition Table", "Mark Glyph Sets Table". Default instance only: D-194.
- Code: src/Chuvadi.OpenType/OpenTypeFont.cs, src/Chuvadi.OpenType/Layout/GdefTable.cs

## R-OT-0054
- Rule: FaceMetrics names: family = name ID 16, else 1; subfamily = 17, else 2; full name 4; PostScript name 6 (null when absent). WeightClass = OS/2 usWeightClass (0 without OS/2). IsBold and IsItalic from OS/2 fsSelection bits 5 and 0, or head macStyle bits 0 and 1 without OS/2. IsFixedPitch = post isFixedPitch ≠ 0. FontBounds = head xMin, yMin, xMax, yMax. Hhea, typographic and Windows values as stored (0 without the table).
- Source: spec. OpenType 1.9.1 name "Name IDs" (16/17 typographic family and subfamily, preferred over 1/2 when present), OS/2 "usWeightClass", "fsSelection", head "macStyle", post "isFixedPitch", hhea. Member names: D-201/D-247 option A (FontFace's names).
- Code: src/Chuvadi.OpenType/FaceMetrics.cs

## R-OT-0055
- Rule: UseTypoMetrics = OS/2 fsSelection bit 7. Ascender, Descender and LineGap are the OS/2 typographic values when it is set, else the hhea values.
- Source: spec. OpenType 1.9.1 OS/2 "fsSelection" bit 7 USE_TYPO_METRICS ("If set, it is strongly recommended that applications use OS/2.sTypoAscender − OS/2.sTypoDescender + OS/2.sTypoLineGap as the default line spacing"). Falling back to hhea when clear: decision D-247 (matches FontFace's documented member).
- Code: src/Chuvadi.OpenType/FaceMetrics.cs

## R-OT-0056
- Rule: CapHeight and XHeight are the OS/2 sCapHeight and sxHeight (version 2 or later); for an older or missing OS/2 table, the top (yMax) of the glyph mapped from 'H' or 'x', or 0 when there is none.
- Source: spec. OpenType 1.9.1 OS/2 "sxHeight" and "sCapHeight" (version 2; the value of the top of the 'x' and 'H' glyphs). Fallback from the glyphs for older tables: decision D-247.
- Code: src/Chuvadi.OpenType/FaceMetrics.cs

## R-OT-0057
- Rule: Supersedes R-OT-0038. The limit on decoded WOFF/WOFF2 data is FontLoadOptions.MaxDecodedBytes (default 256 MiB); a value ≤ 0 throws ArgumentOutOfRangeException. A file declaring more than the limit, or more than the largest .NET array, is refused with OpenTypeFormatException before the decoded data is allocated. Plain sfnt fonts and collections are not decoded, so the limit does not apply to them.
- Source: decision P5(b), D-205 (Arun): the limit becomes a load option, 256 MiB default. The specifications set no limit.
- Code: src/Chuvadi.OpenType/Woff/WoffLimits.cs, src/Chuvadi.OpenType/Woff/Woff1Decoder.cs, src/Chuvadi.OpenType/Woff/Woff2Decoder.cs

## R-OT-0058
- Rule: EnumerateVariationSequences lists the format 14 subtable's records in table order (by selector); for each, the default UVS ranges (startUnicodeValue and additionalCount, each code point given the base character's own glyph, 0 if unmapped) and then the non-default mappings (unicodeValue, glyphID). Counts are capped by the bytes present; code points above U+10FFFF are not listed. A sequence listed in both lists appears twice; the lookup methods decide which applies (R-OT-0024).
- Source: spec. OpenType 1.9.1 cmap "Format 14: Unicode Variation Sequences" (VariationSelector records, Default UVS table, Non-Default UVS table).
- Code: src/Chuvadi.OpenType/Tables/CharacterMap.cs

## R-OT-0059
- Rule: `OpenTypeFont.Damage` lists, once per font and in this order: every table directory record dropped because its offset and length point outside the data (R-OT-0004's "counts as absent"); then, for 'GSUB', 'GPOS', 'GDEF' and 'cmap' when present, the first structural problem found: a table shorter than its header, an unknown major version (layout tables), or an offset or array (script, feature and lookup lists and records, language systems, feature lookup indices, each lookup's subtable offsets and mark filtering set, extension targets; GDEF header offsets; cmap encoding records, subtable offsets and the length a subtable gives) that runs past the end of the table. A NULL offset (0) is not a problem. Subtable contents are not checked. Reading is unchanged: damaged parts still read as absent or empty.
- Source: spec + decision. OpenType 1.9.1 "OpenType font file" (table directory: offset and length of each table), "OpenType layout common table formats" (ScriptList, FeatureList, LookupList, Lookup table, NULL offsets), GSUB and GPOS headers (versions 1.0 and 1.1) and Extension subtables, GDEF header (versions 1.0, 1.2, 1.3), cmap header, encoding records and subtable length fields. Reporting the damage rather than only tolerating it, and stopping at the subtable offsets: decision (D-514 stage 7 audit TS-05; listed for approval).
- Code: src/Chuvadi.OpenType/TableDamage.cs, src/Chuvadi.OpenType/OpenTypeFont.cs

## R-OT-0060
- Rule: Supersedes R-OT-0016 in part (its "no 0xF000 remapping for Symbol fonts"). When the selected subtable is (3, 0) Symbol, a code point from U+0020 to U+00FF that the subtable doesn't map is looked up again at OS/2.usFirstCharIndex + (code point − 0x20), or at 0xF020 + (code point − 0x20) when the font has no OS/2 table. A code point the subtable maps keeps its own glyph, other code points are not shifted, and Unicode and Mac Roman subtables are unchanged. `GetGlyph`, `HasGlyph`, `TryGetGlyph` and the variation-sequence fallback all use it; `EnumerateMappings` lists the subtable as it is.
- Source: spec + decision. OpenType 1.9.1 cmap, "Windows platform (platform ID = 3)", Symbol encoding ("typically with up to 224 graphic characters assigned at code positions beginning with 0xF020"; "some applications would represent the symbol characters in text using a single-byte encoding, and then map 0x20 to the OS/2.usFirstCharIndex value in the font"). Adopting it: D-520 (Arun, the stage-7 triage question 3, option (a)); D-514 stage 7 audit TS-06.
- Code: src/Chuvadi.OpenType/Tables/CharacterMap.cs, src/Chuvadi.OpenType/OpenTypeFont.cs

## R-OT-0061
- Rule: Glyph outlines (`DrawGlyph`, the struct-generic `DrawGlyph<TSink>`, `GetGlyphOutline`, `TryGetOutlineBounds`) are read in font units, y up, unhinted, as doubles, into a per-thread buffer and given to the sink only when the whole outline was read (status Drawn); every other status calls the sink not at all. Font data never throws: a glyph id outside 0..GlyphCount-1 gives Malformed; a font with no 'glyf'+'loca', 'CFF ' or 'CFF2' gives NotSupported (`HasDrawableOutlines` false); `GlyphOutlineOptions.NormalizedCoordinates` other than null gives NotSupported. A null sink throws ArgumentNullException; a cancelled token throws OperationCanceledException (checked before reading, per composite component, and every 1,024 charstring operations). A limit option below 1 throws ArgumentOutOfRangeException. TrueType simple glyphs: endPtsOfContours must increase; flags with REPEAT (the count may not run past the point count); x then y coordinates as 1-byte vectors signed by the SAME_OR_POSITIVE bit, unchanged when only that bit is set, else int16 deltas. Data that runs past the glyph's 'loca' range, a 'loca' range past 'glyf' or ending before it starts, and a glyph shorter than its 10-byte header give Malformed. An empty 'loca' range, or a glyph with no points, gives Empty.
- Source: spec + decision. OpenType 1.9.1 'glyf' ("Glyph headers", "Simple glyph description": endPtsOfContours, instructionLength, flags ON_CURVE_POINT, X_SHORT_VECTOR, Y_SHORT_VECTOR, REPEAT_FLAG, X_IS_SAME_OR_POSITIVE_X_SHORT_VECTOR, Y_IS_SAME_OR_POSITIVE_Y_SHORT_VECTOR, xCoordinates, yCoordinates); 'loca' (both versions; equal offsets mean no outline). The API shape, statuses, all or nothing, status rather than exception for a bad id, the default instance only and the cancellation points: D-531 (Arun approved items 129, 130, 132, 133), from Print's request and Layout's needs (D-518, D-521).
- Code: src/Chuvadi.OpenType/OpenTypeFont.Outlines.cs, src/Chuvadi.OpenType/Outlines/GlyfOutlines.cs

## R-OT-0062
- Rule: A TrueType contour becomes MoveTo, LineTo and QuadraticTo commands and a ClosePath: between two consecutive off-curve points an on-curve point is implied at their midpoint. The contour starts at its first point when that is on the curve, else at its last point when that is, else at the midpoint of the last and first. The closing segment is a QuadraticTo back to the start when a control point is waiting, otherwise it is left to ClosePath. A contour of one point is MoveTo and ClosePath.
- Source: spec. Apple TrueType Reference Manual, chapter 1 "Digitizing Letterform Designs" (quadratic B-splines; two successive off-curve points imply an on-curve point midway between them); OpenType 1.9.1 'glyf' (bit 0 ON_CURVE_POINT; contours closed). The start-point choice and leaving the straight closing segment to ClosePath: decision.
- Code: src/Chuvadi.OpenType/Outlines/GlyfOutlines.cs

## R-OT-0063
- Rule: A TrueType composite (numberOfContours < 0) reads its component records until one lacks MORE_COMPONENTS. Arguments are int16 or uint16 with ARG_1_AND_2_ARE_WORDS, else int8 or uint8: signed offsets with ARGS_ARE_XY_VALUES, unsigned point numbers without. The transform is WE_HAVE_A_SCALE (one F2Dot14), WE_HAVE_AN_X_AND_Y_SCALE (two) or WE_HAVE_A_TWO_BY_TWO (xscale, scale01, scale10, yscale), applied as x' = xscale·x + scale10·y, y' = scale01·x + yscale·y to the child's points. An offset is added after the transform; it is itself transformed only with SCALED_COMPONENT_OFFSET set and UNSCALED_COMPONENT_OFFSET clear (unscaled by default, and when both are set). Point matching moves the child so its point arg2 (numbered within the child, after its transform) meets the parent's point arg1 (numbered from the composite's first point, among the components read so far). ROUND_XY_TO_GRID and instructions are ignored (unhinted). Limits: a composite nested deeper than MaxCompositeDepth (default 8, the outermost composite counting 1), more than MaxComponents records in one glyph at every depth together (default 256), or a component that is the glyph itself or a composite around it, gives LimitExceeded. A point number that names one of the four phantom points gives NotSupported; one beyond them gives Malformed.
- Source: spec + decision. OpenType 1.9.1 'glyf' "Composite glyph description" (component flags; argument types; the transformation, "x′ = xscale * x + scale10 * y", "y′ = scale01 * x + yscale * y"; point matching, "the transformation is applied to the child's point before the points are aligned", renumbering; SCALED_COMPONENT_OFFSET and UNSCALED_COMPONENT_OFFSET, "the default behavior is the same as when the UNSCALED_COMPONENT_OFFSET flag is set"; phantom points may be referenced). The limits and their defaults: D-531 item 133 (Layout's D-406 values). Phantom points not drawn in this version: decision.
- Code: src/Chuvadi.OpenType/Outlines/GlyfOutlines.cs

## R-OT-0064
- Rule: CFF and CFF2 outlines run the same charstring interpreter as the CFF bounds reader (R-OT-0029), with the pen given to the outline instead of a box: a moveto starts a new contour, held until a segment follows (a moveto no segment follows is dropped); a moveto or the end of the glyph closes an open contour; lines are LineTo and curves CubicTo (flex as two curves); hints are read and skipped with their mask bytes; the width is consumed, not drawn. For an outline, damage gives Malformed (an operand past the argument stack, 48 for CFF and 513 for CFF2; a subroutine call with no operand or no such subroutine; a reserved operator; in CFF2, endchar, return or any escape operator but the four flex forms) and limits give LimitExceeded (subroutines nested deeper than MaxSubroutineDepth, default 10; more than MaxCharStringOperations operators and operands for the glyph, default 65,536, seac parts included). A CFF charstring that ends without endchar is drawn as far as it goes. A glyph with no segment gives Empty. TryGetGlyphBounds keeps its own limits (10 and 200,000) and behaviour.
- Source: spec + decision. Adobe TN #5177 "The Type 2 Charstring Format" §4.1 "Path Construction Operators" (moveto closes the current path), §4.3 "Hint Operators" (mask bytes), §3.1 (width), Appendix B "Implementation Limits" (argument stack 48, subroutine nesting 10); OpenType 1.9.1 "CFF2 CharString" (end of data ends the path; endchar and return removed; arithmetic, storage and conditional operators removed; the path is closed before a moveto; maximum stack 513 per D-531 item 133). Status choices and the lenient missing endchar: decision (D-531 items 129, 133).
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs, src/Chuvadi.OpenType/Outlines/OutlineRecorder.cs

## R-OT-0065
- Rule: A CFF glyph's FontMatrix is the Top DICT's (12 7), or for a CID-keyed font the glyph's Font DICT's matrix followed by the Top DICT's (the Font DICT's alone when the Top DICT has none; the Top DICT's alone when the Font DICT has none). With no matrix, the default 0.001 0 0 0.001 0 0, or a plain scale of 1/unitsPerEm (within 1e-4), points are drawn as stored. Otherwise each point is transformed (x' = a·x + c·y + e, y' = b·x + d·y + f) and multiplied by 'head' unitsPerEm. A matrix with a non-finite value or no inverse gives Malformed. CFF2 has a Top DICT FontMatrix only. TryGetGlyphBounds is unchanged (charstring units).
- Source: spec + decision. Adobe TN #5176 "The Compact Font Format Specification", Table 9 (FontMatrix, default 0.001 0 0 0.001 0 0); PostScript Language Reference, 3rd edition, §5.11.3 CIDFontType 0 (the glyph coordinate system is defined by the concatenation of the FDArray dictionary's FontMatrix with the CIDFont's; with no top-level FontMatrix, [.001 0 0 .001 0 0] is used and each FDArray entry's is scaled by 1000); OpenType 1.9.1 CFF2 Top DICT (FontMatrix; required when unitsPerEm is not 1000). Applying the matrix and scaling to unitsPerEm: D-531 item 131. Treating 1/unitsPerEm as as-stored: decision (the same points, without rounding noise).
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs

## R-OT-0066
- Rule: `TryGetOutlineBounds` is the box of the outline as read: every contour start and segment end, and the x and y extremes of each quadratic and cubic segment between its ends (derivative roots in (0, 1)), rounded outwards to whole units. For CFF it equals TryGetGlyphBounds when the FontMatrix is drawn as stored and the glyph has no seac; for TrueType it is computed from the outline, not read from the glyph header.
- Source: spec + decision. The quadratic and cubic Bézier forms (Apple TrueType Reference Manual ch. 1; TN #5177 §4.1 rrcurveto); the extremes and rounding as R-OT-0029. Including it: D-531 item 134.
- Code: src/Chuvadi.OpenType/Outlines/OutlineRecorder.cs

## R-OT-0067
- Rule: In a non-CID CFF font, endchar with four operands after the width (adx ady bchar achar) draws two glyphs: the base, then the accent moved by (adx, ady), both found by turning the code (an integer 0 to 255) into a SID through the Standard Encoding and finding the glyph with that SID in the charset (predefined ISOAdobe: glyph n has SID n up to 228; formats 0, 1 and 2). A code with no Standard Encoding glyph, a SID not in the charset, a seac in a CID-keyed font or in CFF2, or a base or accent that is itself a seac gives Malformed. The Expert and ExpertSubset charsets find no glyph. The Standard Encoding: codes 32 to 126 are SIDs 1 to 95; codes 161–175, 177–180, 182–189, 191, 193–200, 202, 203, 205–208, 225, 227, 232–235, 241, 245 and 248–251, in that order, are SIDs 96 to 149; other codes are SID 0.
- Source: spec. Adobe TN #5177 Appendix C ("endchar ... may have four extra arguments that correspond exactly to the last four arguments of the Type 1 charstring command seac"; bchar and achar "refer to glyph names in StandardEncoding"; the Type 1 asb is omitted, all sidebearings being zero); Adobe Type 1 Font Format, seac ("The origin of the accent is placed at (adx, ady) relative to the origin of the base character"); TN #5176 §13 "Charsets" (formats 0, 1 and 2; GID 0 is .notdef), Table 22 and Appendix C (predefined charsets; ISOAdobe), Appendix B (Standard Encoding, entered from the table). Resolving seac inside OpenType: D-531 (Layout's question 4).
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs, src/Chuvadi.OpenType/Tables/StandardEncoding.cs

## R-OT-0068
- Rule: A 'CFF2' table (major version 2) is read as: header (majorVersion, minorVersion, headerSize, topDICTSize uint16); the Top DICT as raw DICT data of that size at headerSize; the Global Subr INDEX after it; INDEXes with a uint32 count; CharStrings (17) and FontDICTINDEX (12 36) required; FontDICTSelect (12 37) optional, formats 0, 3 and 4 (glyph 0's Font DICT when absent); each Font DICT's Private (18), whose Subrs (19) are relative to the Private DICT and whose vsindex (22) is the default for its charstrings; vstore (24): a uint16 length, then an ItemVariationStore whose ItemVariationData regionIndexCount values are the k of each vsindex. DICT blend (23) and charstring blend (16) keep the default instance: of n default values, n·k deltas and n, the n defaults stay. A blend with too few operands, a negative n, or a vsindex naming no ItemVariationData when the store has some gives Malformed; with no store, k is 0. Charstrings carry no width. TryGetGlyphBounds still returns false for CFF2.
- Source: spec + decision. OpenType 1.9.1 "CFF2 — Compact Font Format (CFF) Version 2" (header; INDEX with uint32 count; Top DICT not an INDEX; Top DICT, Font DICT and Private DICT operators; FontDICTSelect formats 0, 3 and 4; VariationStore "uint16 length" then the ItemVariationStore; vsindex "must be the first operator in the Private DICT" and sets the default for its CharStrings; blend in a DICT, "<n default values> <n*k deltas> n", where "the length of the active regionIndexes array is referred to as k"); "CFF2 CharString" (vsindex 15, blend 16, no width); "OpenType Font Variations Common Table Formats" (ItemVariationStore, ItemVariationData). The default instance only: D-531 item 132.
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs

## R-OT-0069
- Supersedes R-OT-0064 in part: a CFF charstring that ends without endchar is still drawn as far as it goes, but no longer silently.
- Rule: A CFF or CFF2 outline that needed a repair to be drawn gives the status `GlyphOutlineStatus.Repaired`, with the outline given to the sink exactly as for Drawn (and in the list form and the outline bounds). Repairs: a CFF charstring (or a seac base or accent) that runs out of data or returns without endchar; a line or curve before the first moveto, which starts at the origin. Damage and limits keep their own statuses (Malformed, LimitExceeded), which take precedence. CFF2 charstrings end with their data, so their end is no repair. A repaired glyph with no segment gives Empty.
- Source: decision. D-543 (the coordinator's addition to Rule 5 item 138: "the result should carry a warning status or remark so the repair is never silent"). TN #5177 §4.1 (a charstring begins its path with a moveto) and §4 "endchar ... finishes a charstring outline definition, and must be the last operator in a character's outline".
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs

## R-OT-0070
- Supersedes R-OT-0061 in part (the limit options' accepted values) and R-OT-0063 in part (the composite limits).
- Rule: Every outline limit option has a ceiling, and a value outside 1 to the ceiling throws ArgumentOutOfRangeException when the options are built: MaxCompositeDepth and MaxSubroutineDepth at most 64, MaxComponents at most 65,535, MaxCharStringOperations at most 10,000,000. A TrueType glyph whose points or contours, at every depth together, would pass 65,535 gives LimitExceeded, whatever the options. An outline with a coordinate that is infinite or NaN (from a FontMatrix, or charstring arithmetic) gives Malformed, and the sink gets nothing.
- Source: spec + decision. OpenType 1.9.1 'maxp' version 1.0 (maxPoints, maxContours, maxCompositePoints, maxCompositeContours and maxComponentElements are uint16, so no valid glyph has more than 65,535 points, contours or component elements). The ceilings and the non-finite check: decision, from the D-556 adversarial pass (a 526-byte glyph used 256 times made one call allocate about 1 GB; depths raised far past the defaults overflowed the stack; operations raised to the int maximum ran out of memory; a FontMatrix of 1e306 gave infinite coordinates).
- Code: src/Chuvadi.OpenType/GlyphOutline.cs, src/Chuvadi.OpenType/Outlines/GlyfOutlines.cs, src/Chuvadi.OpenType/OpenTypeFont.Outlines.cs

## R-OT-0085
- Supersedes R-OT-0064 in part (what a damaged charstring gives) and R-OT-0069 in part (a charstring cut off inside a number is damage, not a missing endchar). Numbered after OpenType 0.4.0's R-OT-0071 to 0084, which build on this version.
- Rule: When drawing a CFF or CFF2 outline, the glyph is Malformed (the sink gets nothing) when:
  - a number runs past the end of its charstring or subroutine (operator 28 needs 2 more bytes, 247 to 254 one, 255 four);
  - a hint mask's bytes run past the end;
  - an escape (12) has no second byte;
  - an operator has operands its argument format doesn't allow. That means: a stem hint operator with no pair or an odd count (after the width); the stems before a hint mask with an odd count; rmoveto other than 2; hmoveto or vmoveto other than 1; rlineto without an even count of at least 2; hlineto or vlineto with none; rrcurveto without a multiple of 6 (at least 6); rcurveline without 6n + 2 (at least 8); rlinecurve without 2n + 6 (at least 8); hhcurveto, vvcurveto, hvcurveto or vhcurveto without 4n or 4n + 1 (at least 4); endchar other than 0 or 4; flex other than 13, hflex 7, hflex1 9, flex1 11; an arithmetic or storage operator with fewer operands than it takes.
  The first stack-clearing operator's extra width operand is taken first, as before. The reason is recorded internally for build reports. The bounds and width reader (no outline) still reads past such damage, as for a reserved operator.
- Source: spec + decision. Adobe TN #5177 "The Type 2 Charstring Format" §3.2 (number encodings: 28 with two bytes, 32 to 246, 247 to 254 with one, 255 with four), §4.1 to §4.5 and Appendix A (each operator's argument format: "dx1 dy1 dx2 dy2 dx3 dy3 {dxa dya dxb dyb dxc dyc}+ rrcurveto", and so on), §4.3 (hintmask: "the mask data bytes ... the number of data bytes is the number of hints divided by 8, rounded up"). Malformed rather than Repaired (drawing the whole groups and dropping the rest): decision, D-664 (Print found such glyphs printed blank with no warning; the coordinator asked for Malformed with the glyph and the reason); listed for Arun as Rule 5 item 168.
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs

## R-OT-0087
- Supersedes R-OT-0069 in part (its "A repaired glyph with no segment gives Empty") and R-OT-0064 in part (a CFF glyph with no segment gives Empty).
- Rule: When drawing a CFF outline, a charstring (or a seac base or accent) that runs out of data or returns at the top level without endchar, when the glyph has drawn no segment, makes the glyph Malformed (the sink gets nothing), with the reason "the charstring ends without endchar" recorded internally for build reports. That covers a charstring of no bytes, one with only a width, and one that stops after a moveto. A glyph that drew a segment before running out stays Repaired (R-OT-0069). A charstring that ends with endchar and draws nothing (such as "width endchar") stays Empty, and so does a CFF2 charstring with no segment, as CFF2 charstrings end with their data.
- Source: spec + decision. Adobe TN #5177 §4 "endchar ... finishes a charstring outline definition, and must be the last operator in a character's outline". Malformed rather than Empty: decision, D-703 (the Checker's L-1 in D-696: 39 charstrings cut at random before drawing came back Empty, and the builder wrote them blank with no issue); listed for Arun as Rule 5 item 169.
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs

## R-OT-0089
- Supersedes R-OT-0030 in part (endchar still ends the charstring; when drawing, data after it is now a repair, not ignored) and R-OT-0069 in part (a repair now records its reason).
- Rule: When drawing a CFF outline, data after a top-level endchar is a repair: in the charstring that ran endchar, or in any caller after the call to the subroutine that ran it (an accented-character endchar included). The glyph is drawn up to endchar and is Repaired; if it drew nothing, it is Malformed (R-OT-0087). endchar as the last operator, in the charstring or at the end of a subroutine, is as before; so is a lone return after it (or after the call, in a calling subroutine), which ends the subroutine as Adobe's tools write it ("endchar return"). Each repair records the first reason, internally, for build reports: "the charstring ends without endchar", "a segment comes before the first moveto" or "data follows endchar"; a Malformed glyph from a repair takes that reason. The bounds and width readers go on as before.
- Source: spec + decision. Adobe TN #5177 §4 "endchar ... must be the last operator in a character's outline". Repaired when something was drawn, Malformed when nothing was: decision, D-720 (the Checker's O-1 in D-714: a damaged byte read as endchar gave a silent blank or a silently short glyph). The lone return: observed, D-720 (Adobe's Courier and Utopia end hundreds of subroutines "endchar return"; with it allowed, no glyph of 1,752 real Type 1 and CFF fonts changes status); Rule 5 item 170.
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs, src/Chuvadi.OpenType/Outlines/OutlineRecorder.cs

## R-OT-0090
- Rule: A Malformed TrueType glyph records why, internally, for build reports, as CFF glyphs do (R-OT-0085): a 'loca' entry outside 'glyf', a cut-off header, contour end points, instructions, flags, coordinates, or composite component, contour end points that don't increase, a repeated flag past the last point, a composite anchor point that doesn't exist, or a glyph id outside the font. Statuses don't change.
- Source: decision, D-720 (Print reads the damage reason from the builder's issue, R-OT-0092; every damaged glyph should give one, whatever its format); Rule 5 item 171.
- Code: src/Chuvadi.OpenType/Outlines/GlyfOutlines.cs, src/Chuvadi.OpenType/OpenTypeFont.Outlines.cs

## R-OT-0093
- Supersedes R-OT-0089 in part (where a lone return after endchar is not data).
- Rule: When drawing a CFF outline, a lone return after endchar is not data only in a subroutine: in the subroutine that ran endchar, or in a calling subroutine after the call ("endchar return" and "callsubr return", as Adobe's tools write subroutines). In the glyph's own charstring, a return after endchar, or after the call to the subroutine that ran it, is data: Repaired when something was drawn, Malformed when nothing was (R-OT-0087, R-OT-0089).
- Source: decision + observed. D-763 (the Checker's W-1 in D-754: the allowance was wider than the pattern). Observed: no glyph charstring of 1,538 real Type 1 fonts ends "endchar return", and no glyph of 1,752 real Type 1 and CFF fonts changes status with this rule.
- Code: src/Chuvadi.OpenType/Tables/CffOutlines.cs


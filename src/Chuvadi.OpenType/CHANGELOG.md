# Changelog — Chuvadi.OpenType

## 0.3.0 (2026-12-26, D-531; tag `opentype-v0.3.0`, its own PR after Text.Shaping phase 3)

Glyph outlines, one design for Print and Layout (D-521; Arun approved items 129 to 136, D-531):

- `OpenTypeFont.DrawGlyph` (an `IGlyphOutlineSink`, or a struct sink through `DrawGlyph<TSink>`), `GetGlyphOutline`
  (a list of `GlyphOutlineCommand`), `TryGetOutlineBounds` (exact, every format) and `HasDrawableOutlines`; new types
  `IGlyphOutlineSink`, `GlyphOutlineStatus`, `GlyphOutlineOptions`, `GlyphOutlineVerb`, `GlyphOutlineCommand`
  (R-OT-0061).
- TrueType: simple glyphs with implied on-curve points (R-OT-0062); composites with every transform, scaled and
  unscaled offsets and point matching, limited in depth and count, cycles refused (R-OT-0063).
- CFF: drawn by the same interpreter as the bounds (R-OT-0064); FontMatrix applied and scaled to units per em, with
  CID Font DICT matrices concatenated (R-OT-0065); seac through the Standard Encoding and the charset (R-OT-0067).
- CFF2 at the default instance (R-OT-0068).
- `TryGetOutlineBounds` (R-OT-0066). `TryGetGlyphBounds` is unchanged: TrueType header boxes, CFF charstring units, no
  CFF2.
- Nothing is allocated per segment; all or nothing; font data never throws (a bad glyph id is `Malformed`).
- `GlyphOutlineStatus.Repaired`: a CFF outline drawn after a repair (no endchar at the end, or a segment before the
  first moveto) is given out with this status, so the repair is never silent (R-OT-0069, D-543).
- Bounded against hostile fonts (R-OT-0070, D-556): the limit options have ceilings (depths 64, components 65,535,
  charstring operations 10,000,000); a TrueType glyph of more than 65,535 points or contours is `LimitExceeded`; a
  coordinate that isn't finite is `Malformed`.
- A damaged CFF or CFF2 charstring is `Malformed` (R-OT-0085, D-664): a number, hint mask or escape cut off by the end
  of the data, or an operator with operands its argument format doesn't allow. Before, such a glyph could come back
  Empty or partly drawn, and so print blank with no warning.
- A CFF charstring that runs out (or returns) without endchar before drawing anything is `Malformed` (R-OT-0087,
  D-703). Before, it came back Empty, the status of a genuinely blank glyph. One that drew something stays `Repaired`.
- Data after a CFF `endchar` (in the charstring, or in a caller after the subroutine that ended the glyph) is no longer
  ignored silently (R-OT-0089, D-720): the glyph is `Repaired`, drawn up to `endchar`, or `Malformed` if nothing was
  drawn. Before, it was `Drawn` or `Empty`.
- Rule 5: item 143 (the limit ceilings) approved as built (D-589); items 168, 169 and 170 (damaged charstrings, a
  charstring cut off before it draws, data after `endchar`) approved as built (D-752, D-891).

## 0.2.0 (2026-12-26, D-520; tag `opentype-v0.2.0` with Text.Shaping 0.1.0)

- `OpenTypeFont.Damage` and `TableDamage` (R-OT-0059): the tables the font lists that can't be read in full, with the
  reason: directory records outside the data, and structural problems in 'GSUB', 'GPOS', 'GDEF' and 'cmap' (header,
  lists, lookup subtable offsets, cmap subtable lengths). Reading is unchanged; damaged parts still read as empty.
- Symbol fonts (R-OT-0060, D-520): with a (3, 0) Symbol subtable, single-byte text U+0020 to U+00FF that has no glyph
  maps to the font's range from OS/2.usFirstCharIndex (U+F020 without an OS/2 table), as the OpenType spec describes.
  Wingdings and Symbol text written with plain characters now finds its glyphs.

## 0.1.0 (2026-11-11)

First release (tag `opentype-v0.1.0`, D-206 P13(a), D-316, D-319).

Phase 1 (D-205, D-206, D-295, D-316):

- Read-only layout views (`Chuvadi.OpenType.Layout`): `OpenTypeFont.Gsub`, `Gpos` (`LayoutTable`: scripts, language
  systems, features, lookups, every GSUB type 1–8 and GPOS type 1–9 subtable, Extension resolved) and `Gdef` (glyph
  classes, mark attachment classes, mark glyph sets, attachment points, ligature carets). Coverage, ClassDef and
  Device/VariationIndex tables.
- Variable fonts at the default instance only (D-194): FeatureVariations evaluated at all coordinates 0
  (`LayoutTable.DefaultInstanceVariation`, `GetFeatureAtDefaultInstance`); VariationIndex deltas are 0.
  `OpenTypeFont.VariationAxisCount`.
- `OpenTypeFont.Metrics` (`FaceMetrics`, D-201/D-247 option A, FontFace's member names): names, weight, bold,
  italic, fixed pitch, font box, hhea/typographic/Windows values, the chosen ascender, descender and line gap,
  cap height, x-height, underline, strikeout, italic angle.
- `Os2Table.FamilyClassId`/`FamilySubclassId`, `CharacterMap.HasGlyph`, `CharacterMap.HasSymbolSubtable`,
  `CharacterMap.EnumerateVariationSequences` (D-247, D-295); a sequence listed both as a default and with its own
  glyph is enumerated twice, and the lookups give its own glyph (L3, D-316).
- `FontLoadOptions` (`MaxDecodedBytes`, default 256 MiB; P5(b), D-205) with new `Load`/`TryLoad` overloads on
  `OpenTypeFont` and `FontCollection`; a value not above 0 throws `ArgumentOutOfRangeException`. A WOFF or WOFF2 file
  declaring more decoded data than the largest .NET array (about 2 GiB) is refused whatever the limit (L2, D-316).
- Lazily read tables are cached without allocating on later reads.
- `IsTrimmable` and `IsAotCompatible` set (D-217).

Phase 0:


- New library: sfnt and 'ttcf' collection reading, table directory, 'head', 'maxp', 'hhea', 'hmtx',
  'OS/2', 'post' header, 'name', 'kern' (format 0 values), 'cmap' formats 0/2/4/6/10/12/13/14,
  TrueType and CFF glyph bounds.
- `OpenTypeFont.IsCff`, and `OpenTypeFont.FaceProgram`: a standalone sfnt for one face of a collection (D-153; the face's
  'DSIG' table is left out). CFF2 fonts load, with `OutlineFormat.Cff2` (D-153, K1).
- WOFF 1.0 and WOFF 2.0 (including WOFF2 collections) are decoded on load (D-155); `FontContainerKind.Woff`/`Woff2`,
  `FontCollection.IsCollection` and `FontCollection.Data`. Files declaring more than 256 MiB of font data are refused.
- Damaged data never throws after loading; loading throws `OpenTypeFormatException` only for an unusable
  container, table directory, 'head' or 'maxp'.

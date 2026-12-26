# Chuvadi.OpenType

Reads OpenType and TrueType fonts in pure .NET with no dependencies (D-75 / S2 boundary B3: the shared
font reader under Chuvadi.Text.Shaping, for Layout, Print and later Pdf). Tag: `opentype-vX.Y.Z`.

Status: 0.3.0, unreleased (D-531; tag `opentype-v0.3.0`, in its own PR after Text.Shaping phase 3): glyph outlines.
0.2.0 (D-520) comes with Text.Shaping 0.1.0. 0.1.0 was the first release (tag `opentype-v0.1.0`, D-206 P13(a), D-316):
phase 1 of design note v1, the font reader with layout views.

## What it reads

- Containers: a single sfnt (0x00010000, 'OTTO', 'true'), 'ttcf' collections, WOFF 1.0 and WOFF 2.0 (including
  WOFF2 collections), decoded on load (`FontCollection.Kind`, `IsCollection`, `Data`). A WOFF or WOFF2 file that
  declares more decoded data than `FontLoadOptions.MaxDecodedBytes` (default 256 MiB) is refused.
- Table directory (`Tables`, `HasTable`, `TryGetTable`, `GetTableData`).
- `FaceProgram`: the face as a standalone sfnt for embedding (for a collection face, rebuilt once with its own
  directory and checksums, 'DSIG' left out; D-153). `IsCff` is true for CFF version 1 only; CFF2 fonts load
  with `OutlineFormat.Cff2` (D-153).
- 'head', 'maxp', 'hhea' (always read), 'OS/2', 'post' header, 'name', 'kern' (read on first use).
- 'cmap': formats 0, 2, 4, 6, 10, 12, 13 and 14 (`CharacterMap`, `CmapSubtable`), with a fixed choice of
  the Unicode subtable, variation-sequence lookups and enumeration, `HasGlyph` and `HasSymbolSubtable`. A sequence a
  font lists both as a default and with its own glyph is enumerated twice; the lookups give its own glyph. With a
  (3, 0) Symbol subtable, single-byte text U+0020 to U+00FF that has no glyph is looked up again in the font's
  U+F0xx range (from OS/2.usFirstCharIndex).
- 'hmtx' advances and left side bearings.
- Glyph bounds: from 'glyf' headers (TrueType) or by running the Type 2 charstrings of 'CFF ' (curve
  extremes included, CID-keyed fonts supported).
- Glyph outlines (0.3.0, below): TrueType, CFF and CFF2 (default instance), with exact outline bounds.

- Layout views (namespace `Chuvadi.OpenType.Layout`): `Gsub` and `Gpos` (`LayoutTable`: script list, language
  systems, feature list, lookup list, every GSUB lookup type 1–8 and GPOS type 1–9 with Extension subtables
  resolved, Coverage, ClassDef and Device tables), and `Gdef` (`GdefTable`). Views read in place and allocate
  nothing. These are views of the data; applying lookups is the shaper's job (Chuvadi.Text.Shaping).
- Variable fonts: the default instance only (D-194). FeatureVariations are evaluated at all normalized
  coordinates 0 (`DefaultInstanceVariation`, `GetFeatureAtDefaultInstance`); VariationIndex deltas are 0.
- `Metrics` (`FaceMetrics`): names, weight and style, font box, hhea/typographic/Windows metrics and the chosen
  ascender, descender and line gap, cap height, x-height, underline, strikeout and italic angle, with the member
  names of Chuvadi.Pdf's FontFace (D-247). PDF descriptor values (StemV, flags) stay in Pdf; their raw inputs are
  here (`WeightClass`, `HeadTable.MacStyle`, `PostTable.ItalicAngle`, `IsFixedPitch`, `Os2Table.FamilyClassId`
  and `FamilySubclassId`, `Panose`, `CharacterMap.HasSymbolSubtable`).

Decoding uses only .NET's own Brotli and zlib.

Not read in this version: glyph names, vertical metrics, variation deltas (non-default instances, for layout and
outlines), BASE, JSTF and MATH, colour and bitmap glyphs, hinting, and phantom points in TrueType composites.
`TryGetGlyphBounds` still doesn't read CFF2; `TryGetOutlineBounds` does.

## Glyph outlines (0.3.0, D-531)

- `DrawGlyph(glyphId, IGlyphOutlineSink, options, cancellationToken)` and `DrawGlyph<TSink>(glyphId, ref TSink, ...)`
  for a struct sink with no boxing: MoveTo, LineTo, QuadraticTo (TrueType), CubicTo (CFF, CFF2) and ClosePath, in font
  units with y up, unhinted, as doubles. `GetGlyphOutline` gives the same as a list of `GlyphOutlineCommand`;
  `TryGetOutlineBounds` gives the exact box (curve extremes included) for every format; `HasDrawableOutlines` says
  whether the font has 'glyf', 'CFF ' or 'CFF2'.
- The result is a `GlyphOutlineStatus`: Drawn, Empty, Malformed, LimitExceeded, NotSupported or Repaired (drawn, but
  a CFF charstring needed a repair: no endchar at the end, or a segment before the first moveto). All or nothing: the
  sink is called only for Drawn and Repaired. Font data never throws, a glyph id outside the font included (Malformed); a null
  sink and a cancelled token do.
- TrueType: both 'loca' formats, implied on-curve points, contours that start off the curve, composites with every
  transform, scaled and unscaled offsets, and point matching (phantom points: NotSupported).
- CFF: Type 2 charstrings with subroutines, flex, hints skipped, the width consumed; seac (endchar with four
  operands) through the Standard Encoding and the charset; CID-keyed fonts; a FontMatrix other than 0.001 is applied
  and scaled to units per em.
- CFF2: the default instance (blend keeps the default values; vsindex and the variation store read for their region
  counts), per-Font-DICT subroutines, FontDICTSelect formats 0, 3 and 4.
- A damaged CFF or CFF2 charstring is Malformed, never drawn in part or Empty: a number, hint mask or escape cut off by
  the end of the data, or an operator with operands its argument format doesn't allow (rrcurveto with 5, rlineto with
  3, endchar with 2 and so on). So is one that runs out without endchar before drawing anything; one that drew
  something is Repaired. Data after endchar is never ignored silently: Repaired (drawn up to endchar), or Malformed if
  nothing was drawn.
- `GlyphOutlineOptions`: `MaxCompositeDepth` (8, at most 64), `MaxComponents` (256, at most 65,535),
  `MaxSubroutineDepth` (10, at most 64), `MaxCharStringOperations` (65,536, at most 10,000,000) and
  `NormalizedCoordinates` (null; anything else is NotSupported in 0.3.0). Whatever the options, a TrueType glyph of
  more than 65,535 points or contours is LimitExceeded, and an outline with a coordinate that isn't finite is
  Malformed, so one glyph's time and memory stay bounded.
- Nothing is allocated per segment: the outline is built in a per-thread buffer; the list form allocates its list.
  Nothing is cached per glyph; callers cache.

## Behaviour on damaged data

Loading throws `OpenTypeFormatException` only when the container header, the table directory, 'head' or
'maxp' is unusable. After that nothing throws: a table record pointing outside the data counts as absent,
and reads past the end of a table return 0. `OpenTypeFont.Damage` lists what was found damaged: records outside
the data, and structural problems in 'GSUB', 'GPOS', 'GDEF' and 'cmap' (empty for an intact font).

## Trimming and AOT

`IsTrimmable` and `IsAotCompatible` are set (D-217); a NativeAOT publish gives no trim or AOT warnings.

## Thread safety and memory

`OpenTypeFont` is immutable and reads tables in place from the font bytes; tables read on first use are
cached with lock-free publication. Safe to share between threads.

## Clean-room record

Rules and their sources: [trace/rules.md](../../docs/Chuvadi.OpenType/trace/rules.md). Sources read: [trace/sources.md](../../docs/Chuvadi.OpenType/trace/sources.md).

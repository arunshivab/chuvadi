# Changelog — Chuvadi.Text.Shaping

## 0.1.0 (2026-12-26)

Phase 3 (D-500 option B, D-503, D-520):

- `ClusterMap` and `TextCluster` (R-TS-0100): a shaped run's text mapped to its glyphs and back, cluster by cluster.
  `GlyphBuffer` and `ShapedRun` gain `TextStart` and `TextLength`, the range that was shaped.
- `ScriptItemizer` and `ScriptRun` (R-TS-0101): mixed-script text split into runs of one script (UAX #24 section 5,
  Script_Extensions, paired brackets). The DLL now carries Script_Extensions and Bidi_Paired_Bracket from UCD 18.0.0
  (about 4 KB of tables). `Script.Detect` uses it (below).
- Malayalam, Tamil, Telugu and Kannada are shaped by the Indic engine (D-415 author drops 1 to 3, R-TS-0079 to
  R-TS-0091): the pre-base reordering Ra, the dot reph, the pure killers, split vowels (Kannada U+0CCB in three parts),
  'blwf' after the base in Telugu and Kannada, U+0CF1 and U+0CF2, Bindu letters, and the old-tag models.
- In the Indic engine a mark keeps its advance, for the font's own lookups to adjust (R-TS-0103), when the font's
  GSUB declares the script (new or old tag; GPOS doesn't count); otherwise it ends at 0 as in the default engine.
  Attaching a glyph never changes its advance: only the GDEF mark class zeroes it (R-TS-0136 to R-TS-0138; statement
  15's Latin rows and statements 19 to 21, Bench's S18 and S19). Mark attachment now replaces an offset an earlier lookup gave the
  mark instead of adding to it (R-TS-0104).
- Joiners (Bench statements 10 and 11): 'calt' contexts look past a ZWNJ (R-TS-0105); whether a ZWJ stops a mark
  attachment depends on whether the font classes its ZWJ glyph as a mark (R-TS-0106); several joiners may stand before
  a vowel sign (R-TS-0107); in the Indic syllable stages a ligature doesn't reach across a ZWJ (R-TS-0109).
- South fixes from statement 10 (D-415 author, R-TS-0092 to R-TS-0096): Ra + Halant + ZWJ in Telugu and Kannada, a
  circle or placeholder taking every subjoined consonant that has a form, Telugu length marks before the nukta, U+0CF1
  and U+0CF2 taking no sign, and no halant on an avagraha.
- New diagnostics (D-514 stage 7 audit): `ScriptNotShaped` (5) for scripts that need an engine this version lacks
  (R-TS-0121), `DirectionNotSupported` (6) for a right-to-left script shaped left to right (R-TS-0122), and
  `FontTableDamaged` (8) when `OpenTypeFont.Damage` lists a table the shaper reads (R-TS-0123). Output is unchanged in
  every case. Value 7 is not used.
- `Script.Detect` (the default) now splits a mixed-script run into script runs with `ScriptItemizer` and shapes each
  with its own script and engine (R-TS-0131, D-520): "Dr. रमेश" shapes the Devanagari as Devanagari. Before, the whole
  run took the first letter's script.
- 'clig' is on by default (R-TS-0127). In the Indic engine, ccmp and locl stay inside the syllable (R-TS-0125), and
  'liga' isn't applied (R-TS-0126), as Bench statement 12 shows the reference does.
- Requires Chuvadi.OpenType 0.2.0 (`OpenTypeFont.Damage`; the symbol-font mapping).
- Bench statement 13: a Kannada syllable takes at most two modifiers (R-TS-0128); after a vowel sign, a ZWNJ before a
  modifier stays in the syllable (R-TS-0129); a moved ZWNJ takes the merged cluster on its own (R-TS-0130). The
  Gurmukhi udaat goes before a post-base consonant (D-415 author, R-TS-0114).
- Bench statement 14 (D-415 author): a Bindu letter takes every subjoined consonant (R-TS-0115), and a pre-base form
  joins a dotted circle or placeholder and goes in front of it (R-TS-0116).
- Bench statements 15 and 16 and the regression pack: every Indic script takes at most two modifiers per syllable
  (R-TS-0135); after a vowel sign one ZWJ or ZWNJ keeps the modifiers in the syllable (R-TS-0134); a conjunct that holds
  the base takes no half form (R-TS-0133); the default engine gives every GDEF mark advance 0 (R-TS-0136).
- Bench statement 17 (D-415 author, R-TS-0117 to R-TS-0119 and R-TS-0139; Rule 5 items 103 to 106, approved as built,
  D-891): a joiner after a moved pre-base matra stays right after it (Malayalam, Tamil); under the old Malayalam model
  a moved pre-base matra takes the rest of the syllable into one cluster; in the Indic syllable stages a context's
  input doesn't look past a ZWJ (its backtrack and lookahead still do); and a broken syllable that starts with a vowel
  sign keeps one joiner before a modifier, all on one dotted circle.
- The phase-0 path is gone; every Indic script uses the Indic engine (R-TS-0120).
- Faster first use of an Indic font: consonant forms are read from the font when first needed instead of all at once
  when the plan is built (R-TS-0102); the output is unchanged.
- Speed (D-73): the comparison with Chuvadi.Pdf's own shaper is waived for this release (D-892). Arun records this
  library's speed on Windows with the gate's `--bench 200`, and the head-to-head moves to the step where Chuvadi.Pdf
  switches to this shaper.

Phase 2 (D-386, D-393, D-395):

- The Indic engine for Devanagari, Gujarati, Gurmukhi, Bengali and Odia (R-TS-0043 to R-TS-0078): syllables, base and
  reph, consonant forms read from the font, initial reordering, the spec's GSUB stages with final reordering, old
  (deva-style) and new (dev2-style) script tags, two-part matras, init for Bengali, ZWJ and ZWNJ, NBSP, digits and
  U+25CC as bases, the avagraha and Bengali U+09FC as bases, a dotted circle for marks with no base, and the Unicode
  "Do Not Use" vowel spellings. Tamil, Telugu, Kannada and Malayalam keep the phase 0 mapping until phase 3.
- Clusters merge only where glyphs form a ligature or move (a union over source clusters); this leaves the default
  path's results unchanged.
- Mark-to-mark attaches a mark to a mark glyph that a ligature substitution produced.
- Substitution looks past a ZWJ that a rule doesn't name, so f + ZWJ + i forms the fi ligature; ZWNJ still blocks it
  (R-TS-0062). In Indic text no ligature reaches across halant + ZWJ, and the consonant after it is the base
  (R-TS-0065).
- `ShapeOptions.Script` defaults to the new `Script.Detect` (R6-1, D-410): the script of the run's first character
  that is not Common, Inherited or Unknown, or Latin when there is none. Before, the default was Latin, so Indic text
  shaped without setting the script went down the Latin path. An explicit script is unchanged.
- `Language.FromBcp47`: the OpenType language system for a BCP 47 tag, from a generated table (about 9 KB); a language
  the registry lists under several tags gives the default language system.

Phase 1 (D-205, D-246, D-295, D-319, D-332, D-345, D-354):

- The default engine for Latin and every non-Indic script: GSUB lookup types 1 to 8 and GPOS 1 to 9, lookup flags
  and mark filtering sets, features with UTF-16 ranges and alternate values, LookupList order (R-TS-0016 to
  R-TS-0041). The Indic scripts keep the phase 0 mapping until phases 2 and 3.
- Clusters at level 0: a combining mark or ZWJ joins the character before it, ZWNJ starts its own (D-345).
- Normalisation against the font, canonical mark order always (D-319 E2, D-354).
- Default ignorables become the space glyph with zero advance; legacy 'kern' only without GPOS; automatic fractions,
  switched off with frac=0.
- Fallbacks when the font lacks the glyph (D-354): widths for missing space characters; in a font with no GPOS table,
  positions for missing combining marks.
- `ShapingLimits` and `ShapeOptions.Limits`; diagnostic kind `LimitReached` (value 4; 3 is the wrapper's
  FontReaderFallback).
- A bounded cache of 16 shape plans per font.

- Typed diagnostics on the result (D-246): `GlyphBuffer.Diagnostics`, `ShapedRun.Diagnostics`, `ShapingDiagnostic`,
  `ShapingDiagnosticKind` (`MissingGlyph`, `ScriptNotInFont`), each kind once per call, nothing allocated when none.
- Script lookup by OpenType tag: the Indic v.2 tag first, then the original one (R-TS-0013).
- Unicode 18.0.0 tables (D-190).
- `IsTrimmable` and `IsAotCompatible` set (D-217).

Phase 0:


- New library: `ShapingFont`, `ShapeOptions`, `Script`, `Language`, `Feature`, `TextDirection`,
  `GlyphBuffer`, `PositionedGlyph`, `ShapedRun`, `TextShaper`.
- Phase 0 shaping: character map and default advances only (no layout features yet).
- Own Unicode tables (17.0.0 in phase 0) and NFC/NFD normalisation, generated by tools/Chuvadi.Text.Shaping.UcdGen;
  the Unicode License v3 notice ships in the package.

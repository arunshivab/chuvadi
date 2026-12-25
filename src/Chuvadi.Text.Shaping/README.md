# Chuvadi.Text.Shaping

The clean-room OpenType shaper (D-52, decisions D-74 to D-81). Depends only on Chuvadi.OpenType.
Tag: `text-shaping-vX.Y.Z`.

Status: phases 1 to 3 of design note v1 are built (unreleased 0.1.0; tag `text-shaping-v0.1.0` after the
similarity recheck, D-206 P13(a) and P15 b). The default engine shapes Latin and every other non-Indic script with GSUB
and GPOS (phase 1, D-319 E1); the Indic engine shapes Devanagari, Gujarati, Gurmukhi, Bengali and Odia (phase 2,
D-386) and Malayalam, Tamil, Telugu and Kannada (phase 3, D-500 option B). `ClusterMap` and `ScriptItemizer`
(helpers H2 and H6) are in; H4 and H1 come later, and Layout's UAX #14 breaker replaces H3 (D-500). Scripts that need
an engine this version lacks (Sinhala, Khmer, Myanmar, Tibetan and others) and right-to-left text are reported, not
shaped as they should be (see the diagnostics below).

## The default engine (phase 1)

In order: code points and level-0 clusters (a combining mark or ZWJ joins the character before it, ZWNJ starts
its own, D-345); normalisation against the font (D-319 E2); character map and variation selectors; GDEF classes;
automatic fractions (E7); one GSUB pass in LookupList order (E6); default ignorables become the space glyph with
zero advance (E8); advances; one GPOS pass, or the legacy 'kern' table when the font has no GPOS (E10); a mark
and every glyph the font's GDEF classes as a mark ends with advance 0, attached or not (R-TS-0136); attaching a glyph
never changes its advance (R-TS-0137).

Features: always on rvrn, rlig, rclt, curs, dist, abvm, blwm; on by default ccmp, locl, calt, clig, liga, cpsp,
kern, mark, mkmk (each switched off with a setting of value 0, or all of them with `UseDefaultFeatures = false`);
anything else when requested. Automatic fractions are switched off with a global frac=0.

When the font lacks a glyph (D-354): a space character takes the space glyph with the width for its kind
(en, em, thin, hair and so on); in a font with no GPOS table, a combining mark is drawn as .notdef with zero
advance, centred on its base and stacked by its combining class. Neither applies when the font has the glyph.

## The Indic engine (phases 2 and 3)

For Devanagari, Gujarati, Gurmukhi, Bengali and Odia (phase 2) and Malayalam, Tamil, Telugu and Kannada (phase 3),
built from the Microsoft script development specs, the Unicode Standard chapters 12 and 13 and black-box statements
(trace R-TS-0043 to R-TS-0138). In order: the default engine's first
steps (clusters, normalisation, character map); the two-part matras split; syllables found; a dotted circle (U+25CC,
when the font has it) inserted as the base of marks that have none; base and reph found, with the consonant forms the
font gives (read from its rphf, half, pref, blwf and pstf features, each the first time it is needed); initial
reordering by position; GSUB in the spec's stages (rvrn, locl and ccmp, then the basic forms one feature at a time, then
final reordering of the reph and pre-base matras and consonants, then the presentation forms, then the other features);
then GPOS as on the default path, except that mark advances are kept for the font's own lookups when the font's GSUB
declares the script (R-TS-0103, R-TS-0137, R-TS-0138). The
first three stages stay inside one syllable; 'liga' isn't applied under this engine (R-TS-0126).
The model follows the script tag GSUB chose: dev2-style tags the new model, deva-style tags the old one.

Clusters start as on the default path and merge only where glyphs combine into a ligature or move past each other, so
a reordered syllable is one cluster and an unchanged one keeps its character clusters. The basic and presentation
forms (nukt, akhn, rphf, rkrf, pref, blwf, abvf, half, pstf, vatu, cjct, init, pres, abvs, blws, psts, haln) are
always on for these scripts; a setting of 0 for them is ignored (C4).

## API (approved shape A3, core part)

- `ShapingFont.Get(OpenTypeFont)`: one shaping font per font, cached; safe to share between threads.
- `ShapeOptions`: `Script` (ISO 15924; the default, `Script.Detect`, splits the run into script runs and shapes
  each with its own script, or as Latin when the run has no letter of a specific script), `Language` (OpenType language system; `Language.FromBcp47("mr-IN")` gives
  the system for a BCP 47 tag, or the default where the registry has no single answer), `Direction`
  (right-to-left refused until D-57d), `Features` (tag, value, UTF-16 range), `UseDefaultFeatures`.
- `TextShaper.Shape(font, text, start, length, options, GlyphBuffer)`: shapes the run [start, start+length)
  of `text`; the rest of `text` is context. Plus overloads for the whole text and an allocating
  `ShapedRun` form.
- `GlyphBuffer`: reusable output; glyph ids, clusters (UTF-16 indices into the text passed, D-66) and
  exact positions in font units (D-67). `TextStart` and `TextLength` (also on `ShapedRun`) give the run shaped.
- `ClusterMap.Create(buffer)` or `ClusterMap.Create(run)` (D-503): the run's clusters as `TextCluster` values
  (text range and glyph range, in glyph order), with `IndexOfText` and `IndexOfGlyph` to find the cluster of a
  character or a glyph: what ToUnicode, ActualText, selection and copy need for reordered text.
- `ScriptItemizer.Split(text)` (D-503): mixed-script text as `ScriptRun(Start, Length, Script)` runs, following
  UAX #24 section 5 (marks and Common characters take the script around them, Script_Extensions, paired brackets
  matched); text with no letter of a specific script is one Latin run. `TextShaper.Shape` shapes one script per
  call; with `Script.Detect` (the default) it splits mixed text into script runs itself (D-520), and with an
  explicit script the whole run is shaped as that script.
- Diagnostics (D-246): `GlyphBuffer.Diagnostics` and `ShapedRun.Diagnostics` list `ShapingDiagnostic`
  values (`MissingGlyph`: a character has no glyph; `ScriptNotInFont`: the font's layout tables do not list the
  script; `LimitReached`: a limit stopped shaping early; `ScriptNotShaped` (5): the script needs an engine this
  version lacks, such as Sinhala, Khmer, Myanmar or Tibetan; `DirectionNotSupported` (6): a right-to-left script
  was shaped left to right; 7 is not used;
  `FontTableDamaged` (8): the font's 'cmap', 'GDEF', 'GSUB' or 'GPOS' couldn't be read in full,
  `OpenTypeFont.Damage`). Each kind at most once per call; empty, with nothing allocated, when there is nothing to
  report. Value 3 is left free: the Pdf wrapper uses it for FontReaderFallback.
- Allocation tests run only against a Release build (`dotnet test -c Release`); in Debug they are skipped.
- `ShapingLimits` (`ShapeOptions.Limits`): `MaxNestingDepth` (16), `MaxOperationsPerGlyph` (64) and
  `MinOperations` (16,384) bound the work a broken or hostile font can cause (D-319 E12).

Not yet in the API: the grapheme helper and the reshape flag (H4, H1).

`IsTrimmable` and `IsAotCompatible` are set (D-217).

## Unicode data

Own tables generated from the pinned UCD 18.0.0 by `tools/Chuvadi.Text.Shaping.UcdGen` (S7). The language table
behind `Language.FromBcp47` (about 9 KB) is generated from the OpenType language tag registry and the ISO 639-2 code
list by `tools/Chuvadi.Text.Shaping.LangGen`. The
Unicode License v3 notice ships in the package as `UnicodeLicense.txt`. Normalisation (NFC/NFD) is our
own, checked against the whole of NormalizationTest.txt, so results don't depend on the operating
system or the .NET runtime.

## Clean-room record

Rules: [docs/Chuvadi.Text.Shaping/trace/rules.md](../../docs/Chuvadi.Text.Shaping/trace/rules.md). Experiments: [docs/Chuvadi.Text.Shaping/experiments](../../docs/Chuvadi.Text.Shaping/experiments/). Sources:
[../Chuvadi.OpenType/trace/sources.md](../../docs/Chuvadi.OpenType/trace/sources.md). Review and similarity
reports: [docs/Chuvadi.Text.Shaping/similarity](../../docs/Chuvadi.Text.Shaping/similarity/).

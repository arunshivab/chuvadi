# HarfBuzz black-box statement 12: a ZWJ inside a ligature, by feature (Q5; Text.Shaping phase 3, round 3)

**From:** the Phase B test chat (Bench), 14 December 2026. **For:** the Text.Shaping chat, via the coordinator. Bench sequence number **12**.
**Answers:** `phase3-blackbox-questions-3.md` (SHA-256 `e03f97d0dfd25d23ca9c61fb4282481da1689aebea0a618e398f89017773324b`, checked).
**Round 2:** no phase-3 round-2 file from Shaping has reached me. The only "-2" file I hold is phase 2's `phase2-blackbox-questions-2.md`, which statement 4 answered. This statement covers round 3 only.
**Method:** clean-room, behaviour only. Everything comes from shaping, switching single features off, reading the fonts' own GSUB/GDEF tables, and shaping **test-only modified copies of the fonts**: one change each, never shipped. Only the fonts were changed, never the shaper. No implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; the script set explicitly; **cluster level 0** for every output.
- Fonts at the statement-11 hashes (sfnt): Telugu `1c2c419c…9070d6` (from `626f4847…`), Kannada `b97bd0b7…4d3703a9` (from `a0190229…`), Bengali `8903cf05…3cfd647`, Devanagari `2901c438…83693f6`, Carlito `f6418f70…dc6595`; for the sweep also Devanagari OldTags `07a9565b…`, Gujarati `3a863a0c…`, Gurmukhi `38175231…`, Odia `44719d51…`, Malayalam `c2793d6e…` and OldTags `d55ad3f2…`, Tamil `f39226a1…`.
- **Test-only copies** are named in the Font column. Each changes exactly one thing: moving one lookup from one feature to another (added to every record of that tag the target script uses, or to a new record if there is none), giving Carlito a `tel2` script that copies its `latn` features, changing one lookup flag, changing one glyph's GDEF class, or removing one cmap entry.
- **Per-character view:** a second shaping at the per-character cluster level, listing each glyph as `glyph-id name ← source characters`. Carlito has no glyph names (`gidN`).
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units.

## Q5. A ZWJ between a ligature's components

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Telugu | `0C15 200D 0C48` | `23:0:522:0:0 3:0:0:0:0 69:0:0:0:0 78:0:0:0:0` | no |
| 2 | Telugu | `0C15 0C48` | `335:0:522:0:0` | no |
| 3 | Telugu, lookup 68 moved to `liga` (test copy) | `0C15 200D 0C48` | `23:0:522:0:0 3:0:0:0:0 69:0:0:0:0 78:0:0:0:0` | no |
| 4 | Carlito + `tel2` script, fi lookup 37 moved to `psts` (test copy) | `0066 200D 0069` | `61:0:625:0:0 2:0:0:0:0 98:2:470:0:0` | no |
| 5 | Bengali | `0995 200D 09CD 09B7` | `25:0:807:0:0 7:0:0:0:0 70:0:0:-393:0 54:3:626:0:0` | no |
| 6 | Devanagari | `0915 200D 093F` | `545:0:259:0:0 56:0:768:0:0 3:0:0:0:0` | no |
| 7 | Telugu | `0041 200D 0328` | `961:0:639:0:0 3:0:0:0:0 1175:0:0:0:0` | no |

- **Q5.1** `0C15 200D 0C48`. Ka (23), ZWJ, then the e-part (69) and the ai length mark (78), unjoined. One cluster. **No ligature.**
  - *Per-character:* 23 `katelu` ← 0C15; 3 `space` ← 200D; 69 `evowelsigntelu` ← 0C48; 78 `ailengthmarktelu` ← 0C48
- **Q5.2** `0C15 0C48`. **One glyph, 335 `kaivoweltelu`.** **Correction to the question:** 335 isn't made by `abvs` lookup 68. U+0C48 is decomposed to e + ai length mark; **`abvs` lookup 68** joins Ka + e into **263 `kevoweltelu`** (switching `abvs` off removes it); then **`blws` lookup 72** (flag 0) joins 263 + the ai length mark into 335 (switching `blws` off removes it).
  - *Per-character:* 335 `kaivoweltelu` ← 0C15+0C48
- **Q5.3** `0C15 200D 0C48`. The same as row 1: no ligature. **But this copy forms nothing even without the ZWJ** (control 4). Under script `Telu`, a `liga` lookup never runs in this setup, even with `liga` switched on explicitly, so this row says nothing about the ZWJ. The copies with lookup 68 in `ccmp` or `calt` (controls 5, 6) give **263 `kevoweltelu` past the ZWJ**.
  - *Per-character:* 23 `katelu` ← 0C15; 3 `space` ← 200D; 69 `evowelsigntelu` ← 0C48; 78 `ailengthmarktelu` ← 0C48
- **Q5.4** `0066 200D 0069`. f, ZWJ, i: **no fi**. **But this copy forms no fi even without the ZWJ** (control 11). Under script `Telu`, the Indic-stage features don't act on Latin letters. Even with the fi lookup left in `liga` and the `tel2` script copying `latn` (control 10), no fi forms, for the same `liga` reason as row 3. So this row says nothing about the ZWJ either; the feature table below does.
  - *Per-character:* 61 `gid61` ← 0066; 2 `gid2` ← 200D; 98 `gid98` ← 0069
- **Q5.5** `0995 200D 09CD 09B7`. Ka (25), ZWJ, a **visible halant** (−393), Ssa (cluster 3). **The KSSA conjunct (135 `uni099509CD09B7`) doesn't form.** It's made by `akhn` lookup 30, a three-component ligature Ka + halant + Ssa (flag 0); switching `akhn` off removes it. A ZWJ or ZWNJ anywhere inside stops it (controls 13, 14).
  - *Per-character:* 25 `uni0995` ← 0995; 7 `space` ← 200D; 70 `uni09CD` ← 09CD; 54 `uni09B7` ← 09B7
- **Q5.6** `0915 200D 093F`. The i in its `.04` form (545) goes in front of Ka; the ZWJ stays after Ka. **No ligature is involved:** 545 is a single substitution (lookup 50, called by a `pres` rule), not a ligature. It's the same with ZWNJ (control 16), with no joiner (control 15), and in the copy with the joiners unclassified (control 17). After reordering, the i sits next to Ka, so the ZWJ isn't between them.
  - *Per-character:* 545 `uni093F.04` ← 093F; 56 `uni0915` ← 0915; 3 `space` ← 200D
- **Q5.7** `0041 200D 0328`. A, ZWJ, U+0328, unjoined. **This doesn't test GSUB:** without the joiner, A + U+0328 comes out as Aogonek (control 18) by Unicode normalization (it stays Aogonek with `ccmp` off), because the font maps U+0104. The fonts' own `ccmp` ligature (Telugu lookup 91: A + U+0328, flag 16, mark filtering set 4) **never fires**: with U+0104 removed from the cmap, A + U+0328 stays two glyphs (control 19). Gurmukhi, Malayalam and Tamil (flag 0) give the same. **None of the pack fonts has a live Indic `ccmp` ligature**, so the `ccmp` answer comes from the feature table below.
  - *Per-character:* 961 `A` ← 0041; 3 `space` ← 200D; 1175 `uni0328` ← 0328

**Controls for Q5:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Telugu | `0C15 200C 0C48` | Ka ZWNJ ai | `23:0:522:0:0 3:1:0:0:0 69:1:0:0:0 78:1:0:0:0` | no |
| 2 | Telugu | `0C15 200D 0C46` | Ka ZWJ e | `23:0:522:0:0 3:0:0:0:0 69:0:0:0:0` | no |
| 3 | Telugu | `0C15 0C46` | Ka e (→ 263 `kevoweltelu`) | `263:0:522:0:0` | no |
| 4 | Telugu, lookup 68 moved to `liga` (test copy) | `0C15 0C48` | row 3's copy without the ZWJ | `23:0:522:0:0 69:0:0:0:0 78:0:0:0:0` | no |
| 5 | Telugu, lookup 68 moved to `ccmp` (test copy) | `0C15 200D 0C48` | lookup 68 in `ccmp`, with ZWJ | `263:0:522:0:0 3:0:0:0:0 78:0:0:0:0` | no |
| 6 | Telugu, lookup 68 moved to `calt` (test copy) | `0C15 200D 0C48` | lookup 68 in `calt`, with ZWJ | `263:0:522:0:0 3:0:0:0:0 78:0:0:0:0` | no |
| 7 | Carlito | `0066 0069` | fi | `67:0:1084:0:0` | no |
| 8 | Carlito | `0066 200D 0069` | f ZWJ i | `67:0:1084:0:0 2:0:0:0:0` | no |
| 9 | Carlito | `0066 200C 0069` | f ZWNJ i | `61:0:625:0:0 2:1:0:0:0 98:2:470:0:0` | no |
| 10 | Carlito + `tel2` script copying `latn` (test copy) | `0066 0069` | f i under Telu, fi still in `liga` | `61:0:625:0:0 98:1:470:0:0` | no |
| 11 | Carlito + `tel2` script, fi lookup 37 moved to `psts` (test copy) | `0066 0069` | row 4's copy without the ZWJ | `61:0:625:0:0 98:1:470:0:0` | no |
| 12 | Bengali | `0995 09CD 09B7` | KSSA | `135:0:859:0:0` | no |
| 13 | Bengali | `0995 09CD 200D 09B7` | Ka H ZWJ Ssa | `25:0:807:0:0 70:0:0:-393:0 7:0:0:0:0 54:3:626:0:0` | no |
| 14 | Bengali | `0995 200C 09CD 09B7` | Ka ZWNJ H Ssa | `25:0:807:0:0 7:1:0:0:0 70:1:0:-393:0 54:3:626:0:0` | no |
| 15 | Devanagari | `0915 093F` | Ka i | `545:0:259:0:0 56:0:768:0:0` | no |
| 16 | Devanagari | `0915 200C 093F` | Ka ZWNJ i | `545:0:259:0:0 56:0:768:0:0 3:0:0:0:0` | no |
| 17 | Devanagari, `uni200C`/`uni200D` unclassified (test copy) | `0915 200D 093F` | Ka ZWJ i, joiners unclassified | `545:0:259:0:0 56:0:768:0:0 3:0:0:0:0` | no |
| 18 | Telugu | `0041 0328` | A ogonek (normalization) | `969:0:639:0:0` | no |
| 19 | Telugu, U+0104 removed from cmap (test copy) | `0041 0328` | A ogonek, U+0104 removed | `961:0:639:0:0 1175:0:0:-316:0` | no |
| 20 | Telugu | `0C15 0C4D` | Ka H (`haln` 88, flag 12) | `111:0:522:0:0` | no |
| 21 | Telugu | `0C15 200D 0C4D` | Ka ZWJ H | `23:0:522:0:0 3:0:0:0:0 76:0:0:0:0` | no |
| 22 | Telugu, `uni200D` classed as GDEF mark (test copy) | `0C15 200D 0C4D` | Ka ZWJ H, ZWJ as mark | `111:0:522:0:0 3:0:0:0:0` | no |
| 23 | Telugu, `uni200D` classed as GDEF mark (test copy) | `0C15 200D 0C48` | Ka ZWJ ai, ZWJ as mark | `23:0:522:0:0 3:0:0:0:0 69:0:0:0:0 78:0:0:0:0` | no |
| 24 | Kannada | `0C95 0CCD` | Ka H (`haln` 190, flag 12) | `214:0:887:0:0` | no |
| 25 | Kannada | `0C95 200D 0CCD` | Ka ZWJ H | `214:0:887:0:0 3:0:0:0:0` | no |
| 26 | Kannada, lookup 190 flag 12 → 0 (test copy) | `0C95 200D 0CCD` | Ka ZWJ H, flag 0 | `23:0:574:0:0 3:0:0:0:0 76:0:313:0:0` | no |
| 27 | Kannada, `uni200D` unclassified (test copy) | `0C95 200D 0CCD` | Ka ZWJ H, ZWJ unclassified | `23:0:574:0:0 3:0:0:0:0 76:0:313:0:0` | no |
| 28 | Kannada | `0C95 200D 0CC6` | Ka ZWJ e (lookup 19, flag 256) | `286:0:574:0:0 3:0:0:0:0` | no |
| 29 | Kannada, `uni200D` unclassified (test copy) | `0C95 200D 0CC6` | Ka ZWJ e, ZWJ unclassified | `23:0:574:0:0 3:0:0:0:0 69:0:0:0:0` | no |

**Feature table: one ligature lookup moved into each feature** (test copies, one move each). "Plain" = no joiner; "forms" = the ligature glyph appears.

| Feature | Telugu Ka+e (`Telu`): plain / ZWJ / ZWNJ | Carlito fi (`Telu`, with a `tel2` script): plain / ZWJ / ZWNJ | Carlito fi (`Latn`): plain / ZWJ / ZWNJ |
|---|---|---|---|
| `ccmp` | forms / forms / — | — / — / — | forms / forms / — |
| `locl` | forms / forms / — | — / — / — | forms / forms / — |
| `nukt` | forms / — / — | — / — / — | — / — / — |
| `akhn` | forms / — / — | — / — / — | — / — / — |
| `rphf` | — / — / — | — / — / — | — / — / — |
| `rkrf` | forms / — / — | — / — / — | — / — / — |
| `pref` | — / — / — | — / — / — | — / — / — |
| `blwf` | — / — / — | — / — / — | — / — / — |
| `abvf` | — / — / — | — / — / — | — / — / — |
| `half` | — / — / — | — / — / — | — / — / — |
| `pstf` | — / — / — | — / — / — | — / — / — |
| `vatu` | forms / — / — | — / — / — | — / — / — |
| `cjct` | forms / — / — | — / — / — | — / — / — |
| `init` | — / — / — | — / — / — | — / — / — |
| `pres` | forms / — / — | — / — / — | — / — / — |
| `abvs` | forms / — / — | — / — / — | — / — / — |
| `blws` | forms / — / — | — / — / — | — / — / — |
| `psts` | forms / — / — | — / — / — | — / — / — |
| `haln` | forms / — / — | — / — / — | — / — / — |
| `calt` | forms / forms / — | forms / forms / — | forms / forms / — |
| `clig` | forms / forms / — | forms / forms / — | forms / forms / — |
| `rlig` | forms / forms / — | forms / forms / — | forms / forms / — |
| `liga` | — / — / — | — / — / — | forms / forms / — |
| `dlig` | — / — / — | — / — / — | — / — / — |

**Sweep of the original fonts:** every GSUB ligature with two cmap-mapped components that forms when the two are adjacent, retested with a ZWJ or ZWNJ between them. Rows marked † aren't true look-pasts: the ligature glyph is one of its own components (Devanagari `uni0914`, Bengali `uni09B9`), or the joiner's glyph is moved out from between two marks (the candrabindu + vedic and Malayalam `rlig` cases).

| Font | Feature | Flag | Cases | Formed past ZWJ | Formed past ZWNJ | Lookups |
|---|---|---|---|---|---|---|
| Devanagari | `abvs` | 0 | 26 | 1 † | 1 † | 180, 182 |
| Devanagari | `blwf` | 0 | 1 | 0 | 0 | 113 |
| Devanagari | `blws` | 0 | 12 | 0 | 0 | 192 |
| Devanagari | `ccmp` | 16 | 8 | 0 | 0 | 219 |
| Devanagari | `nukt` | 0 | 11 | 0 | 0 | 101 |
| Devanagari | `psts` | 0 | 1 | 0 | 1 † | 209 |
| OldTags | `abvs` | 0 | 26 | 1 † | 1 † | 180, 182 |
| OldTags | `blwf` | 0 | 1 | 0 | 0 | 113 |
| OldTags | `blws` | 0 | 12 | 0 | 0 | 192 |
| OldTags | `ccmp` | 16 | 8 | 0 | 0 | 219 |
| OldTags | `half` | 0 | 7 | 0 | 0 | 114 |
| OldTags | `half/pres` | 0 | 9 | 0 | 0 | 116 |
| OldTags | `nukt` | 0 | 11 | 0 | 0 | 101 |
| OldTags | `psts` | 0 | 1 | 0 | 1 † | 209 |
| Gujarati | `abvs` | 512 | 36 | 0 | 0 | 85 |
| Gujarati | `blwf` | 0 | 1 | 0 | 0 | 76 |
| Gujarati | `blws` | 256 | 12 | 0 | 0 | 90, 94 |
| Gujarati | `ccmp` | 16 | 8 | 0 | 0 | 114 |
| Gujarati | `haln` | 0 | 8 | 0 | 0 | 111 |
| Gujarati | `nukt` | 0 | 34 | 0 | 0 | 72 |
| Gujarati | `psts` | 0 | 2 | 0 | 0 | 108 |
| Gujarati | `psts` | 8 | 4 | 0 | 0 | 107 |
| Gurmukhi | `abvs` | 0 | 36 | 0 | 0 | 9 |
| Gurmukhi | `blwf` | 0 | 3 | 0 | 0 | 3 |
| Gurmukhi | `blws` | 0 | 8 | 0 | 0 | 6 |
| Gurmukhi | `ccmp` | 0 | 8 | 0 | 0 | 16 |
| Gurmukhi | `nukt` | 0 | 33 | 0 | 0 | 2 |
| Gurmukhi | `pstf` | 0 | 1 | 0 | 0 | 4 |
| Bengali | `(none)` | 0 | 7 | 1 † | 1 † | 29, 33, 41, 47 |
| Bengali | `blws` | 0 | 3 | 0 | 0 | 172 |
| Bengali | `ccmp` | 16 | 8 | 0 | 0 | 216 |
| Odia | `blwf` | 0 | 34 | 0 | 0 | 6 |
| Odia | `blws` | 256 | 3 | 0 | 0 | 13 |
| Odia | `ccmp` | 16 | 8 | 0 | 0 | 178 |
| Odia | `pstf` | 0 | 1 | 0 | 0 | 7 |
| Malayalam | `ccmp` | 0 | 8 | 0 | 0 | 66 |
| Malayalam | `pref` | 0 | 1 | 0 | 0 | 39 |
| Malayalam | `pstf` | 0 | 2 | 0 | 0 | 44 |
| Malayalam | `psts` | 0 | 18 | 0 | 2 † | 48, 51 |
| Malayalam | `rlig` | 2 | 1 | 1 † | 1 † | 34 |
| MalayalamOld | `ccmp` | 0 | 8 | 0 | 0 | 66 |
| MalayalamOld | `pref` | 0 | 1 | 0 | 0 | 39 |
| MalayalamOld | `pstf` | 0 | 2 | 0 | 0 | 44 |
| MalayalamOld | `psts` | 0 | 18 | 0 | 2 † | 48, 51 |
| MalayalamOld | `rlig` | 2 | 1 | 1 † | 1 † | 34 |
| Tamil | `abvs` | 0 | 2 | 0 | 2 † | 0 |
| Tamil | `abvs` | 256 | 21 | 0 | 0 | 1 |
| Tamil | `ccmp` | 0 | 8 | 0 | 0 | 14 |
| Tamil | `haln` | 256 | 23 | 0 | 0 | 3 |
| Tamil | `psts` | 256 | 40 | 0 | 0 | 4 |
| Telugu | `abvs` | 0 | 312 | 0 | 0 | 68 |
| Telugu | `blwf` | 0 | 37 | 0 | 0 | 61 |
| Telugu | `ccmp` | 16 | 8 | 0 | 0 | 91 |
| Telugu | `haln` | 12 | 39 | 0 | 0 | 88 |
| Telugu | `psts` | 0 | 12 | 0 | 2 † | 77, 83 |
| Kannada | `(none)` | 256 | 64 | 64 | 0 | 19 |
| Kannada | `blwf` | 0 | 36 | 0 | 0 | 162 |
| Kannada | `ccmp` | 16 | 8 | 0 | 0 | 194 |
| Kannada | `haln` | 12 | 36 | 36 | 0 | 190 |
| Kannada | `nukt` | 16 | 2 | 0 | 0 | 159 |
| Kannada | `psts` | 0 | 2 | 0 | 2 † | 176 |
| Carlito | `ccmp` | 0 | 9 | 9 | 0 | 10 |
| Carlito | `liga` | 0 | 50 | 50 | 0 | 37 |

**Rule observed for Q5:**

- **Whether a ligature looks past a ZWJ is decided by the feature its lookup is in.** The same lookup (Telugu lookup 68, Ka + e) moved through every feature (table below):
  - **Looks past the ZWJ:** `ccmp`, `locl`, `calt`, `clig`, `rlig` under `Telu`; and under `Latn` also `liga` (Carlito's fi: `ccmp`, `locl`, `calt`, `clig`, `rlig`, `liga`).
  - **Stopped by the ZWJ:** `nukt`, `akhn`, `rkrf`, `vatu`, `cjct`, `pres`, `abvs`, `blws`, `psts`, `haln`. These are all the Indic-stage features where the ligature formed at all.
  - **Untested:** `rphf`, `pref`, `blwf`, `abvf`, `half`, `pstf` and `init` don't act on Ka + e in this position, so nothing forms even without a joiner. `liga` never runs under an Indic script in this setup. `dlig` is off in D-68.
- **R-TS-0109 is right for the Indic-stage features, with one change: `ccmp` and `locl` belong on the other side.** Under an Indic script they let a ligature look past a ZWJ, as `calt`, `clig` and `rlig` do. `ccmp` and `locl` also stay inside one syllable: Carlito's f + i under `Telu` forms nothing in them, while `calt`, `clig` and `rlig` form fi across f and i.
- **A ZWNJ stops a ligature in every feature tried**, in both scripts.
- **The ZWJ's GDEF class and the lookup flag matter, exactly as for contexts in statement 11.** When the font classes its ZWJ glyph as a mark and the lookup's flag skips that mark (IgnoreMarks, or a mark-attachment-type filter), the ZWJ is skipped, even in an Indic-stage feature:
  - Kannada `haln` lookup 190 (flag 12, IgnoreMarks + IgnoreLigatures) forms `kaviramaknda` past the ZWJ (control 25). With flag 0 (control 26), or with `uni200D` unclassified (control 27), it doesn't.
  - Kannada lookup 19 (flag 256, mark attachment type; called from `abvs`) forms `kevowelknda` past the ZWJ (control 28), but not with `uni200D` unclassified (control 29).
  - Telugu's ZWJ is unclassified, so `haln` 88 (flag 12) is stopped (control 21). In a copy classing it as a mark, `kahalanttelu` forms past it (control 22). `abvs` 68 (flag 0) is still stopped there (control 23), because flag 0 skips nothing.
  - The pack's Devanagari ligatures have no flag that skips marks, so the Devanagari ZWJ class doesn't affect a ligature (row 6 has none).
- One font-level case to know: Kannada's `half` lookup 163 has **U+200D as a component** (Ka + virama + ZWJ). There the ZWJ is part of the ligature, not something to look past.

## Notes for the Shaping chat

- **For R-TS-0109:** a ZWJ stops a ligature in `nukt`, `akhn`, `rkrf`, `vatu`, `cjct`, `pres`, `abvs`, `blws`, `psts` and `haln`, but **not** in `ccmp`, `locl`, `calt`, `clig`, `rlig` (or `liga` in Latin). The exception is when the font classes its ZWJ glyph as a mark and the lookup skips marks, as in Kannada. A ZWNJ stops every ligature.
- **Q5.2:** 335 comes from `blws` 72 acting on 263 from `abvs` 68, not from `abvs` 68 alone.
- **Q5.3 and Q5.4 couldn't be answered as asked.** `liga` doesn't run under an Indic script, and the Indic-stage features don't act on Latin letters. The feature table gives the same comparison in the features that do run.
- **Round 2:** never received. Send it with the next file and I'll answer it.

# HarfBuzz black-box statement 11: a ZWNJ inside a substitution's context (Q1, Q2; Text.Shaping phase 3, round 1)

**From:** the Phase B test chat (Bench), 14 December 2026. **For:** the Text.Shaping chat, via the coordinator. Bench sequence number **11**.
**Answers:** `phase3-blackbox-questions-1.md` (SHA-256 `15d8b7adca3cc42e56515e3ed8bda6c246a8c5c3dd18d2cc9ef38409d9bc8691`, checked).
**Method:** clean-room, behaviour only. Everything comes from shaping, switching single features off, reading the fonts' own GSUB/GDEF tables, and shaping **test-only modified copies of the fonts** that change one property of one lookup or glyph. Only the fonts were changed, never the shaper, and the copies are never shipped. No implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; the script set explicitly; **cluster level 0** for every output.
- Fonts at the statement-7 hashes: Devanagari `2901c438…83693f6`, Gujarati `3a863a0c…442a9f9`, Gurmukhi `38175231…78061ec`, Bengali `8903cf05…3cfd647`, Odia `44719d51…4c486`, Carlito `f6418f70…dc6595`. The four south lines use the pack fonts from `d415-phase3-south-fonts.zip`: Malayalam `648cfe11…` (sfnt `c2793d6e…`), Tamil `2938de75…` (sfnt `f39226a1…`), Telugu `626f4847…` (sfnt `1c2c419c…`), Kannada `a0190229…` (sfnt `b97bd0b7…`). Every WOFF2 was unwrapped keeping its own `head` timestamp; that's how the phase-2 sfnt hashes come out identical.
- **Coverage:** U+034F and U+2060 aren't in the Odia cmap (Q1 11, control 18); everything else is mapped. No `.notdef`: those two come out as the zero-width `space` glyph (3), like ZWNJ and ZWJ.
- **Per-character view:** a second shaping at the per-character cluster level, listing each glyph as `glyph-id name ← source characters`. Inserted circles are labelled. Carlito has no glyph names (`gidN`).
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units.

## Q1. Odia ai after Ka + ZWNJ

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Odia | `0B15 200C 0B48` | `69:0:534:0:0 871:0:752:0:0 3:0:0:0:0 75:0:0:-651:0` | no |
| 2 | Odia | `0B15 200C 0B56` | `871:0:752:0:0 3:1:0:0:0 75:1:0:-651:0` | no |
| 3 | Odia | `0B15 200D 0B48` | `69:0:534:0:0 871:0:752:0:0 3:0:0:0:0 75:0:0:0:0` | no |
| 4 | Odia | `0B15 200C 200C 0B48` | `69:0:534:0:0 871:0:752:0:0 3:0:0:0:0 3:0:0:0:0 75:0:0:-651:0` | no |
| 5 | Odia | `0B15 0B4D 0B37 200C 0B48` | `69:0:534:0:0 259:0:785:0:0 74:0:0:-584:0 3:0:0:0:0` | no |
| 6 | Odia | `0B15 200C 0B3F` | `871:0:752:0:0 3:1:0:0:0 60:1:0:-685:0` | no |
| 7 | Odia | `0B15 200C 0B41` | `871:0:752:0:0 3:1:0:0:0 63:1:0:-647:0` | no |
| 8 | Odia | `0B15 200C 0B57` | `871:0:752:0:0 3:1:0:0:0 76:1:201:0:0` | no |
| 9 | Odia | `0B05 200C 0B56` | `840:0:694:0:0 3:1:0:0:0 73:1:0:-629:0` | no |
| 10 | Odia | `0B15 00AD 0B48` | `871:0:752:0:0 3:1:0:0:0 69:1:534:0:0 105:1:800:0:0 73:1:0:-603:0` | **yes**, glyph position 4 |
| 11 | Odia | `0B15 034F 0B48` | `871:0:752:0:0 3:0:0:0:0 69:0:534:0:0 105:0:800:0:0 73:0:0:-603:0` | **yes**, glyph position 4 |

- **Q1.1** `0B15 200C 0B48`. The e-part (69) goes in front, then Ka (871), ZWNJ, and the U+0B56 part as **75 `uni0B56.umbrella` at −651**. That's the same glyph and position as without the ZWNJ (control 1). One cluster. Your control reproduces.
  - *Per-character:* 69 `uni0B47` ← 0B48; 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 3 `space` ← 200C; 75 `uni0B56.umbrella` ← 0B48
- **Q1.2** `0B15 200C 0B56`. Ka (cluster 0), then ZWNJ + **75 at −651** (cluster 1). Ka + U+0B56 gives the same 75 (control 4); on a circle it's 73 (controls 5, 6).
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 3 `space` ← 200C; 75 `uni0B56.umbrella` ← 0B56
- **Q1.3** `0B15 200D 0B48`. With ZWJ the form is **still 75**, but at **(0, 0)**: the substitution happens and only the position is lost (statement 7 K2).
  - *Per-character:* 69 `uni0B47` ← 0B48; 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 3 `space` ← 200D; 75 `uni0B56.umbrella` ← 0B48
- **Q1.4** `0B15 200C 200C 0B48`. Two ZWNJs: still **75 at −651**.
  - *Per-character:* 69 `uni0B47` ← 0B48; 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 3 `space` ← 200C; 3 `space` ← 200C; 75 `uni0B56.umbrella` ← 0B48
- **Q1.5** `0B15 0B4D 0B37 200C 0B48`. The e-part in front, the Ka + Ssa conjunct (259 `kassaoriya`), then **74 `uni0B56.stem`** (−584), the form it takes after this conjunct without a ZWNJ (control 15). **In glyph order the ZWNJ comes last**, after the U+0B56 part.
  - *Per-character:* 69 `uni0B47` ← 0B48; 259 `kassaoriya` ← 0B15+0B4D+0B37; 74 `uni0B56.stem` ← 0B48; 3 `space` ← 200C
- **Q1.6** `0B15 200C 0B3F`. The i (60) at −685, the same glyph and position as on Ka (control 7). The font has no consonant-context form for the i; on a circle it's the same glyph at (−683, +1) (control 8).
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 3 `space` ← 200C; 60 `uni0B3F` ← 0B3F
- **Q1.7** `0B15 200C 0B41`. The u (63) at −647, as on Ka (control 9). There's no context form here either.
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 3 `space` ← 200C; 63 `uni0B41` ← 0B41
- **Q1.8** `0B15 200C 0B57`. U+0B57 (76), the same glyph everywhere (controls 11, 12). There's no context form.
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 3 `space` ← 200C; 76 `uni0B57` ← 0B57
- **Q1.9** `0B05 200C 0B56`. Independent A (840), ZWNJ, then **73 at −629**, the same as A + U+0B56 (control 13). A isn't in the rule's context list, so 73 is expected here.
  - *Per-character:* 840 `uni0B05.BRACKET.varAlt01` ← 0B05; 3 `space` ← 200C; 73 `uni0B56` ← 0B56
- **Q1.10** `0B15 00AD 0B48`. **Different from a ZWNJ.** U+00AD ends the syllable: Ka (cluster 0); then, in cluster 1, the zero-width glyph, the e-part, a **circle inserted**, and the circle form **73 at −603**.
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 3 `space` ← 00AD; 69 `uni0B47` ← 0B48; 105 `uni25CC` ← (inserted dotted circle); 73 `uni0B56` ← 0B48
- **Q1.11** `0B15 034F 0B48`. The same as row 10, except that it's all cluster 0. U+034F isn't in the cmap. U+2060 does the same (control 18).
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 3 `space` ← 034F; 69 `uni0B47` ← 0B48; 105 `uni25CC` ← (inserted dotted circle); 73 `uni0B56` ← 0B48

**Controls for Q1:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Odia | `0B15 0B48` | Ka + ai | `69:0:534:0:0 871:0:752:0:0 75:0:0:-651:0` | no |
| 2 | Odia | `200C 0B48` | ZWNJ + ai | `69:0:534:0:0 105:0:800:0:0 3:0:0:0:0 73:0:0:-603:0` | **yes**, glyph position 2 |
| 3 | Odia | `25CC 0B48` | typed circle + ai | `69:0:534:0:0 105:0:800:0:0 73:0:0:-603:0` | no |
| 4 | Odia | `0B15 0B56` | Ka + U+0B56 | `871:0:752:0:0 75:0:0:-651:0` | no |
| 5 | Odia | `25CC 0B56` | typed circle + U+0B56 | `105:0:800:0:0 73:0:0:-603:0` | no |
| 6 | Odia | `200C 0B56` | ZWNJ + U+0B56 | `105:0:800:0:0 3:0:0:0:0 73:0:0:-603:0` | **yes**, glyph position 1 |
| 7 | Odia | `0B15 0B3F` | Ka + i | `871:0:752:0:0 60:0:0:-685:0` | no |
| 8 | Odia | `200C 0B3F` | ZWNJ + i | `105:0:800:0:0 3:0:0:0:0 60:0:0:-683:1` | **yes**, glyph position 1 |
| 9 | Odia | `0B15 0B41` | Ka + u | `871:0:752:0:0 63:0:0:-647:0` | no |
| 10 | Odia | `200C 0B41` | ZWNJ + u | `105:0:800:0:0 3:0:0:0:0 63:0:0:-598:50` | **yes**, glyph position 1 |
| 11 | Odia | `0B15 0B57` | Ka + U+0B57 | `871:0:752:0:0 76:0:201:0:0` | no |
| 12 | Odia | `200C 0B57` | ZWNJ + U+0B57 | `105:0:800:0:0 3:0:0:0:0 76:0:201:0:0` | **yes**, glyph position 1 |
| 13 | Odia | `0B05 0B56` | A + U+0B56 | `840:0:694:0:0 73:0:0:-629:0` | no |
| 14 | Odia | `0B05 0B48` | A + ai | `69:0:534:0:0 840:0:694:0:0 73:0:0:-629:0` | no |
| 15 | Odia | `0B15 0B4D 0B37 0B48` | conjunct + ai | `69:0:534:0:0 259:0:785:0:0 74:0:0:-584:0` | no |
| 16 | Odia | `0B15 200D 0B56` | Ka + ZWJ + U+0B56 | `871:0:752:0:0 3:0:0:0:0 75:0:0:0:0` | no |
| 17 | Odia | `0B05 200D 0B56` | A + ZWJ + U+0B56 | `840:0:694:0:0 3:0:0:0:0 73:0:0:0:0` | no |
| 18 | Odia | `0B15 2060 0B48` | Ka + U+2060 + ai | `871:0:752:0:0 3:1:0:0:0 69:1:534:0:0 105:1:800:0:0 73:1:0:-603:0` | **yes**, glyph position 4 |
| 19 | Odia | `0B15 00AD` | Ka + U+00AD | `871:0:752:0:0 3:1:0:0:0` | no |
| 20 | Odia | `0B15 034F` | Ka + U+034F | `871:0:752:0:0 3:0:0:0:0` | no |

**Sweep: every GSUB chain-context (format 3) rule with a one-glyph context and a one-glyph input**, shaped as context + input, then with a ZWNJ, a ZWJ or a space between them. Cases that broke into a dotted circle are left out. "Past" means the input glyph still took the same context form.

| Font | Feature | Lookup flag | Context side | Cases | Past ZWNJ | Past ZWJ | Past space | Lookups |
|---|---|---|---|---|---|---|---|---|
| Odia | `abvs` | 0 | backtrack | 3 | 0 | 3 | 0 | 21 |
| Odia | `calt` | 0 | backtrack | 6 | 6 | 6 | 0 | 25 |
| Odia | `ccmp` | 16 | lookahead | 2 | 0 | 0 | 0 | 176 |
| Gujarati | `ccmp` | 16 | lookahead | 1 | 0 | 0 | 0 | 112 |
| Gujarati | `psts` | 0 | backtrack | 5 | 0 | 5 | 0 | 109 |
| Gujarati | `psts` | 512 | backtrack | 6 | 0 | 6 | 0 | 110 |
| Devanagari | `abvs` | 0 | backtrack | 1 | 0 | 1 | 0 | 183 |
| Devanagari | `blws` | 0 | backtrack | 6 | 0 | 5 | 0 | 194, 197 |
| Devanagari | `ccmp` | 16 | lookahead | 1 | 0 | 0 | 0 | 217 |
| Devanagari | `psts` | 8 | backtrack | 7 | 7 | 7 | 0 | 213 |
| Bengali | `abvs` | 16 | backtrack | 3 | 0 | 3 | 0 | 162 |
| Bengali | `blws` | 0 | backtrack | 1 | 0 | 1 | 0 | 176 |
| Bengali | `blws` | 16 | backtrack | 18 | 0 | 18 | 0 | 173, 184 |
| Bengali | `ccmp` | 16 | lookahead | 2 | 0 | 0 | 0 | 214 |
| Bengali | `locl` | 0 | backtrack | 1 | 0 | 0 | 0 | 25 |
| Bengali | `psts` | 16 | backtrack | 5 | 0 | 5 | 0 | 194, 200 |
| Gurmukhi | `blws` | 0 | backtrack | 2 | 0 | 2 | 0 | 7 |
| Gurmukhi | `ccmp` | 0 | lookahead | 3 | 0 | 0 | 0 | 14 |
| Carlito | `calt` | 0 | backtrack | 15 | 15 | 15 | 9 | 26, 27 |
| Carlito | `calt` | 0 | lookahead | 9 | 9 | 9 | 9 | 27 |
| Carlito | `ccmp` | 0 | backtrack | 6 | 6 | 6 | 0 | 11 |
| Malayalam | `ccmp` | 0 | lookahead | 3 | 0 | 0 | 0 | 64 |
| MalayalamOld | `ccmp` | 0 | lookahead | 3 | 0 | 0 | 0 | 64 |
| Tamil | `ccmp` | 0 | lookahead | 3 | 0 | 0 | 0 | 12 |
| Tamil | `psts` | 256 | backtrack | 12 | 0 | 12 | 0 | 5 |
| Telugu | `ccmp` | 16 | lookahead | 1 | 0 | 0 | 0 | 89 |
| Kannada | `ccmp` | 16 | lookahead | 1 | 0 | 0 | 0 | 192 |
| Kannada | `psts` | 0 | backtrack | 10 | 0 | 10 | 0 | 170 |
| Kannada | `psts` | 16 | backtrack | 6 | 0 | 6 | 0 | 177 |

**Test-only modified fonts** (one change each; the shaper is unchanged):

| Font copy | Change | Plain input | Output, plain | Output, with ZWNJ |
|---|---|---|---|---|
| Odia original | none | `0B15 0B56` | uni0B15.BRACKET.varAlt01(0,0) uni0B56.umbrella(-651,0) | uni0B15.BRACKET.varAlt01(0,0) space(0,0) uni0B56.umbrella(-651,0) |
| Odia | lookup 25 moved from `calt` to `psts` | `0B15 0B56` | uni0B15.BRACKET.varAlt01(0,0) uni0B56.umbrella(-651,0) | uni0B15.BRACKET.varAlt01(0,0) space(0,0) uni0B56(-656,0) |
| Gujarati original | none | `0A95 0AC0` | kagujr(0,0) iivowelsign2gujr(0,0) | kagujr(0,0) space(0,0) iivowelsigngujr(0,0) |
| Gujarati | lookup 109 moved from `psts` into a new `calt` feature | `0A95 0AC0` | kagujr(0,0) iivowelsign2gujr(0,0) | kagujr(0,0) space(0,0) iivowelsign2gujr(0,0) |
| Gujarati | lookup 109 flag 0 → 8 (IgnoreMarks) | `0A95 0AC0` | kagujr(0,0) iivowelsign2gujr(0,0) | kagujr(0,0) space(0,0) iivowelsigngujr(0,0) |
| Devanagari original | none | `0915 0940` | uni0915(0,0) uni0940.03(0,0) | uni0915(0,0) space(0,0) uni0940.03(0,0) |
| Devanagari | lookup 213 flag 8 → 0 | `0915 0940` | uni0915(0,0) uni0940.03(0,0) | uni0915(0,0) space(0,0) uni0940(0,0) |
| Devanagari | `uni200C`/`uni200D` GDEF class removed | `0915 0940` | uni0915(0,0) uni0940.03(0,0) | uni0915(0,0) space(0,0) uni0940(0,0) |

**Rule observed for Q1:**

- **The substitution:** glyph 75 is made by Odia GSUB **lookup 25**, a chain-context (format 3) rule under **`calt`**. Its backtrack is one class of 129 consonant glyphs, its input U+0B56 and the three ligatures containing it; lookup flag 0, no mark filtering set. It calls a single substitution, U+0B56 → `uni0B56.umbrella`. A second rule in the same lookup gives `uni0B56.stem` (74) after another 102 glyphs. The font's ZWNJ glyph `uni200C` has no GDEF class.
- **When a ZWNJ doesn't stop a substitution, it's decided by the feature.** In every font tried, a ZWNJ between the context and the glyph **stops** rules in `ccmp`, `locl`, `abvs`, `blws` and `psts`, but **not** in `calt`: Odia lookup 25 here, and Carlito's `calt` in both backtrack and lookahead (sweep table below).
  - **Test-only modified fonts confirm it is the feature:** Odia lookup 25 moved from `calt` to `psts` is **stopped** by the ZWNJ, and Gujarati's ii rule (lookup 109) moved from `psts` into a new `calt` feature is **not** (table below).
  - It isn't backtrack versus lookahead: Carlito's `calt` lookahead rules see past the ZWNJ, while the Indic `ccmp` lookahead rules don't.
- **One more way past a ZWNJ: the lookup flag, when the font classes its ZWNJ glyph.** Both Devanagari fonts class `uni200C` (and `uni200D`) as **GDEF marks**. Their `psts` lookup 213 has **IgnoreMarks** (flag 8) and so skips the ZWNJ: the ii keeps `uni0940.03` after Ka + ZWNJ. With the flag set to 0, the ZWNJ stops it. In Gujarati and Odia the ZWNJ glyph isn't a mark, so IgnoreMarks gives no way past (Gujarati lookup 109 with flag 8 is still stopped).
- **Your rule R-TS-0062 matches the reference for the syllable features, but not for `calt`.** Under `calt`, the reference looks past the ZWNJ.
- **A ZWJ never stopped a context in the sweep**, except where it ended the syllable with a dotted circle. It doesn't stop the substitution in row 3 either.
- **Other format characters aren't the same as ZWNJ.** U+00AD, U+034F and U+2060 end the syllable: the ai goes onto an inserted circle and takes the circle form 73 (10, 11, control 18).

## Q2. The same shape in the other scripts

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0915 200C 093F` | `545:0:259:0:0 56:0:768:0:0 3:0:0:0:0` | no |
| 2 | Bengali | `0995 200C 09CB` | `398:0:361:0:0 25:0:807:0:0 7:0:0:0:0 59:0:266:0:0` | no |
| 3 | Bengali | `0995 200C 09D7` | `25:0:807:0:0 7:1:0:0:0 72:1:266:0:0` | no |
| 4 | Gujarati | `0A95 200C 0AC0` | `21:0:511:0:0 3:1:0:0:0 59:1:265:0:0` | no |
| 5 | Gurmukhi | `0A15 200C 0A3F` | `52:0:259:0:0 17:0:622:0:0 3:0:0:0:0` | no |
| 6 | Carlito | `0066 200C 0069` | `61:0:625:0:0 2:1:0:0:0 98:2:470:0:0` | no |
| 7 | Malayalam (mlm2) | `0D15 200C 0D57` | `23:0:1038:0:0 3:1:0:0:0 83:1:759:0:0` | no |
| 8 | Tamil | `0BA4 200C 0BCC` | `46:0:901:0:0 25:0:825:0:0 3:0:0:0:0 54:0:1070:0:0` | no |
| 9 | Telugu | `0C15 200C 0C48` | `23:0:522:0:0 3:1:0:0:0 69:1:0:0:0 78:1:0:0:0` | no |
| 10 | Kannada | `0C95 200C 0CC8` | `23:0:574:0:0 3:1:0:0:0 69:1:0:0:0 78:1:183:0:0` | no |

- **Q2.1** `0915 200C 093F`. The i (545 `uni093F.04`) goes **in front of Ka**, and the ZWNJ stays after Ka. That's the same glyph as without the ZWNJ (control 1); on a circle it's the plain 32 (control 2). After reordering, the i is **next to Ka**, so the ZWNJ isn't between them.
  - *Per-character:* 545 `uni093F.04` ← 093F; 56 `uni0915` ← 0915; 3 `space` ← 200C
- **Q2.2** `0995 200C 09CB`. The init e-part (398) in front, then Ka, ZWNJ, aa (59). The same glyphs as without the ZWNJ and on a circle (controls 3, 4): no consonant-dependent form.
  - *Per-character:* 398 `uni09C7.init` ← 09CB; 25 `uni0995` ← 0995; 7 `space` ← 200C; 59 `uni09BE` ← 09CB
- **Q2.3** `0995 200C 09D7`. The au length mark (72), the same glyph everywhere (controls 5, 6).
  - *Per-character:* 25 `uni0995` ← 0995; 7 `space` ← 200C; 72 `uni09D7` ← 09D7
- **Q2.4** `0A95 200C 0AC0`. **Context form lost:** the plain ii (59). Without the ZWNJ it's **679 `iivowelsign2gujr`** (control 7); on a circle, 59 (control 8). The ZWNJ stops `psts` lookup 109 (Q1).
  - *Per-character:* 21 `kagujr` ← 0A95; 3 `space` ← 200C; 59 `iivowelsigngujr` ← 0AC0
- **Q2.5** `0A15 200C 0A3F`. The i (52) in front of Ka. The same glyph everywhere (controls 9, 10).
  - *Per-character:* 52 `imatraguru` ← 0A3F; 17 `kaguru` ← 0A15; 3 `space` ← 200C
- **Q2.6** `0066 200C 0069`. f (61), ZWNJ, i (98): **no fi ligature**, as R-TS-0062 expects. With ZWJ the ligature forms (67, control 12).
  - *Per-character:* 61 `gid61` ← 0066; 2 `gid2` ← 200C; 98 `gid98` ← 0069
- **Q2.7** `0D15 200C 0D57`. The au length mark (83), the same glyph after Ka and on a circle (controls 13, 14).
  - *Per-character:* 23 `kamlym` ← 0D15; 3 `space` ← 200C; 83 `aulengthmarkmlym` ← 0D57
- **Q2.8** `0BA4 200C 0BCC`. The e-part (46) in front of Ta, then ZWNJ and the au length mark (54). The same glyphs as without the ZWNJ and on a circle (controls 15, 16).
  - *Per-character:* 46 `evowelsigntamil` ← 0BCC; 25 `tatamil` ← 0BA4; 3 `space` ← 200C; 54 `aulengthmarktamil` ← 0BCC
- **Q2.9** `0C15 200C 0C48`. **Context form lost:** Ka, then the e-part (69) and the ai length mark (78) at (0, 0), the same as on a circle (control 18). Without the ZWNJ, Ka + ai is **one ligature, 335 `kaivoweltelu`** (control 17). A ZWJ loses it too (control 21).
  - *Per-character:* 23 `katelu` ← 0C15; 3 `space` ← 200C; 69 `evowelsigntelu` ← 0C48; 78 `ailengthmarktelu` ← 0C48
- **Q2.10** `0C95 200C 0CC8`. **Context form lost:** Ka, then 69 and 78, the circle forms (control 20). Without the ZWNJ, **286 `kevowelknda`** + 78 (control 19). A ZWJ keeps it (control 22).
  - *Per-character:* 23 `kaknda` ← 0C95; 3 `space` ← 200C; 69 `evowelsignknda` ← 0CC8; 78 `ailengthmarkknda` ← 0CC8

**Controls for Q2:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Devanagari | `0915 093F` | Ka + i | `545:0:259:0:0 56:0:768:0:0` | no |
| 2 | Devanagari | `200C 093F` | ZWNJ + i | `32:0:259:0:0 789:0:510:0:0 3:0:0:0:0` | **yes**, glyph position 2 |
| 3 | Bengali | `0995 09CB` | Ka + o | `398:0:361:0:0 25:0:807:0:0 59:0:266:0:0` | no |
| 4 | Bengali | `200C 09CB` | ZWNJ + o | `398:0:361:0:0 6:0:510:0:0 7:0:0:0:0 59:0:266:0:0` | **yes**, glyph position 2 |
| 5 | Bengali | `0995 09D7` | Ka + au length mark | `25:0:807:0:0 72:0:266:0:0` | no |
| 6 | Bengali | `200C 09D7` | ZWNJ + au length mark | `6:0:510:0:0 7:0:0:0:0 72:0:266:0:0` | **yes**, glyph position 1 |
| 7 | Gujarati | `0A95 0AC0` | Ka + ii | `21:0:511:0:0 679:0:265:0:0` | no |
| 8 | Gujarati | `200C 0AC0` | ZWNJ + ii | `736:0:510:0:0 3:0:0:0:0 59:0:265:0:0` | **yes**, glyph position 1 |
| 9 | Gurmukhi | `0A15 0A3F` | Ka + i | `52:0:259:0:0 17:0:622:0:0` | no |
| 10 | Gurmukhi | `200C 0A3F` | ZWNJ + i | `52:0:259:0:0 278:0:566:0:0 3:0:0:0:0` | **yes**, glyph position 2 |
| 11 | Carlito | `0066 0069` | fi | `67:0:1084:0:0` | no |
| 12 | Carlito | `0066 200D 0069` | f ZWJ i | `67:0:1084:0:0 2:0:0:0:0` | no |
| 13 | Malayalam (mlm2) | `0D15 0D57` | Ka + au length mark | `23:0:1038:0:0 83:0:759:0:0` | no |
| 14 | Malayalam (mlm2) | `200C 0D57` | ZWNJ + au length mark | `363:0:562:0:0 3:0:0:0:0 83:0:759:0:0` | **yes**, glyph position 1 |
| 15 | Tamil | `0BA4 0BCC` | Ta + au | `46:0:901:0:0 25:0:825:0:0 54:0:1070:0:0` | no |
| 16 | Tamil | `200C 0BCC` | ZWNJ + au | `46:0:901:0:0 243:0:562:0:0 3:0:0:0:0 54:0:1070:0:0` | **yes**, glyph position 2 |
| 17 | Telugu | `0C15 0C48` | Ka + ai | `335:0:522:0:0` | no |
| 18 | Telugu | `200C 0C48` | ZWNJ + ai | `777:0:578:0:0 3:0:0:0:0 69:0:0:0:0 78:0:0:0:0` | **yes**, glyph position 1 |
| 19 | Kannada | `0C95 0CC8` | Ka + ai | `286:0:574:0:0 78:0:183:0:0` | no |
| 20 | Kannada | `200C 0CC8` | ZWNJ + ai | `655:0:561:0:0 3:0:0:0:0 69:0:0:0:0 78:0:183:0:0` | **yes**, glyph position 1 |
| 21 | Telugu | `0C15 200D 0C48` | Ka + ZWJ + ai | `23:0:522:0:0 3:0:0:0:0 69:0:0:0:0 78:0:0:0:0` | no |
| 22 | Kannada | `0C95 200D 0CC8` | Ka + ZWJ + ai | `286:0:574:0:0 3:0:0:0:0 78:0:183:0:0` | no |

**Rule observed for Q2:**

- **No line here takes a consonant-context form past the ZWNJ.** Gujarati (4), Telugu (9) and Kannada (10) lose theirs. Devanagari and Gurmukhi (1, 5) keep the i form only because reordering puts the i next to the consonant. Bengali, Malayalam and Tamil (2, 3, 7, 8) have no consonant-dependent form for these signs. Carlito (6) forms no fi.
- **The south fonts fit the Q1 rule.** All their single-context rules are in `ccmp` or `psts`, and all stop at the ZWNJ (sweep table, Q1). None of the four fonts has a context rule under `calt`.
- Kannada classes its own ZWJ glyph `uni200D` as a GDEF mark. That's why Ka + ZWJ + ai keeps `kevowelknda` (control 22): a test-only copy with `uni200D` unclassified loses it. The Kannada ZWNJ glyph isn't a mark.

## Correction to statement 7 (K2)

Statement 7 K2 left open whether the Devanagari exception (a mark after a leading ZWJ positioned on the circle) comes from the script or the font. **It comes from the font.** I had checked the GDEF class of the output glyph `space`, but during shaping the joiners are the fonts' own glyphs `uni200C`/`uni200D`. **Both Devanagari fonts class those as GDEF marks; Gujarati, Gurmukhi, Bengali and Odia leave them unclassified.** Mark positioning then looks past a joiner that is a mark.

| Font copy | Input | Output (glyph and x,y offset) |
|---|---|---|
| Devanagari original | `200D 0941` | uni25CC(0,0) space(0,0) uni0941(-9,-18) |
| Devanagari, joiners unclassified | `200D 0941` | uni25CC(0,0) space(0,0) uni0941(0,0) |
| Bengali original | `200D 09C1` | uni25CC(0,0) space(0,0) uni09C1(0,0) |
| Bengali, joiners classed as marks | `200D 09C1` | uni25CC(0,0) space(0,0) uni09C1(-255,0) |

So the K2 rule becomes: a ZWJ stops a mark's `mark`-feature position **unless the font classes its ZWJ glyph as a mark**. The rest of K2 stands.

## Notes for the Shaping chat

- **For R-TS-0062:** keep the ZWNJ stop for the syllable features, but let `calt` contexts (backtrack and lookahead) see past it. Also skip a ZWNJ/ZWJ glyph when the lookup flag ignores its GDEF class: the Devanagari and Kannada fonts class these glyphs as marks.
- **Your 73 at −656 for Q1 1 is exactly what the reference gives once lookup 25 sits in `psts` instead of `calt`** (modified-font table). Your engine handles the lookup correctly; it only treats `calt` like the syllable features.
- **For format characters other than ZWNJ/ZWJ** (U+00AD, U+034F, U+2060): the question isn't a context one. They end the syllable, and the following sign goes onto a dotted circle.

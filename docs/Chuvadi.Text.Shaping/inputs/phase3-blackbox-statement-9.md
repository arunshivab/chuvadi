# HarfBuzz black-box statement 9: Malayalam, three cases the specs don't settle (P3-A1 to P3-A3, D-415 phase 3)

**From:** the Phase B test chat (Bench), 14 December 2026. **For:** the D-415 author chat, via the coordinator. Bench sequence number **9**.
**Answers:** `phase3-blackbox-questions-author-1.md` (SHA-256 `cf840a91856ef44e5dcfd83907734b800dae21ffe5228d6283dd9b198891ba37`, checked).
**Method:** clean-room, behaviour only, observed by shaping the fonts. No implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; script `Mlym`; **cluster level 0** for every output.
- Fonts, both from `d415-phase3-south-fonts.zip` (`a4eac339…50db0c2`) and matching the question file: `LiPi-Sans-Malayalam.woff2` `648cfe11…a6fcc78` (unwrapped to sfnt `c2793d6e…bfe0df`, keeping its own `head` timestamp; scripts `mlm2` and `mlym`, so the shaper uses `mlm2`), and `LiPi-Sans-Malayalam-OldTags.ttf` `d55ad3f2…7952c40` (script `mlym` only).
- **Every input was run with both fonts.** The rows are labelled `(mlm2)` and `(mlym)`. Where the two outputs are the same, the text says so once.
- **Coverage:** every input character is in both fonts' cmaps; no `.notdef`.
- **Per-character view:** a second shaping at the per-character cluster level, listing each glyph in output order as `glyph-id name ← source characters`. An inserted dotted circle (363 in both fonts) is labelled as inserted.
- **Controls** follow each group, numbered the same way. They aren't part of the question set.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units.

## P3-A1. Two pre-base vowel signs in one syllable

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 (mlm2) | Malayalam (mlm2) | `0D15 0D46 0D48` | `73:0:1430:0:0 71:0:715:0:0 23:0:1038:0:0` | no |
| 1 (mlym) | Malayalam OldTags (mlym) | `0D15 0D46 0D48` | `73:0:1430:0:0 71:0:715:0:0 23:0:1038:0:0` | no |
| 2 (mlm2) | Malayalam (mlm2) | `0D15 0D48 0D46` | `71:0:715:0:0 73:0:1430:0:0 23:0:1038:0:0` | no |
| 2 (mlym) | Malayalam OldTags (mlym) | `0D15 0D48 0D46` | `71:0:715:0:0 73:0:1430:0:0 23:0:1038:0:0` | no |
| 3 (mlm2) | Malayalam (mlm2) | `0D15 0D46 0D47 0D48` | `73:0:1430:0:0 72:0:595:0:0 71:0:715:0:0 23:0:1038:0:0` | no |
| 3 (mlym) | Malayalam OldTags (mlym) | `0D15 0D46 0D47 0D48` | `73:0:1430:0:0 72:0:595:0:0 71:0:715:0:0 23:0:1038:0:0` | no |
| 4 (mlm2) | Malayalam (mlm2) | `0D09 0D46 0D48` | `73:0:1430:0:0 71:0:715:0:0 13:0:692:0:0` | no |
| 4 (mlym) | Malayalam OldTags (mlym) | `0D09 0D46 0D48` | `73:0:1430:0:0 71:0:715:0:0 13:0:692:0:0` | no |
| 5 (mlm2) | Malayalam (mlm2) | `0D32 0D4D 0D15 0D46 0D48` | `52:0:859:0:0 77:0:0:0:0 73:2:1430:0:0 71:2:715:0:0 23:2:1038:0:0` | no |
| 5 (mlym) | Malayalam OldTags (mlym) | `0D32 0D4D 0D15 0D46 0D48` | `150:0:859:0:0 73:2:1430:0:0 71:2:715:0:0 23:2:1038:0:0` | no |
| 6 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D30 0D46 0D48` | `73:0:1430:0:0 71:0:715:0:0 162:0:244:0:0 23:0:1038:0:0` | no |
| 6 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D30 0D46 0D48` | `73:0:1430:0:0 71:0:715:0:0 23:0:1038:0:0 162:0:244:0:0` | no |
| 7 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D15 0D46 0D48` | `73:0:1430:0:0 71:0:715:0:0 163:0:1506:0:0` | no |
| 7 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D15 0D46 0D48` | `73:0:1430:0:0 71:0:715:0:0 163:0:1506:0:0` | no |
| 8 (mlm2) | Malayalam (mlm2) | `0D15 0D46` | `71:0:715:0:0 23:0:1038:0:0` | no |
| 8 (mlym) | Malayalam OldTags (mlym) | `0D15 0D46` | `71:0:715:0:0 23:0:1038:0:0` | no |

- **P3-A1.1** `0D15 0D46 0D48`. Both fonts the same. Glyph order: **ai (73), e (71), Ka**. The two signs come out in **reverse order** of the input, both in front of Ka. One cluster.
  - *Per-character (Malayalam (mlm2)):* 73 `aivowelsignmlym` ← 0D48; 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 73 `aivowelsignmlym` ← 0D48; 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15
- **P3-A1.2** `0D15 0D48 0D46`. Both fonts the same: **e, ai, Ka**. Reversed again.
  - *Per-character (Malayalam (mlm2)):* 71 `evowelsignmlym` ← 0D46; 73 `aivowelsignmlym` ← 0D48; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 71 `evowelsignmlym` ← 0D46; 73 `aivowelsignmlym` ← 0D48; 23 `kamlym` ← 0D15
- **P3-A1.3** `0D15 0D46 0D47 0D48`. Both fonts the same: **ai, ee (72), e, Ka**. Three signs, fully reversed.
  - *Per-character (Malayalam (mlm2)):* 73 `aivowelsignmlym` ← 0D48; 72 `eevowelsignmlym` ← 0D47; 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 73 `aivowelsignmlym` ← 0D48; 72 `eevowelsignmlym` ← 0D47; 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15
- **P3-A1.4** `0D09 0D46 0D48`. Both fonts the same: **ai, e, U** (13 `umlym`). On an independent vowel too, reversed, with no dotted circle. This is the mirror of the corpus line `0D09 0D48 0D46`, which gives e before ai.
  - *Per-character (Malayalam (mlm2)):* 73 `aivowelsignmlym` ← 0D48; 71 `evowelsignmlym` ← 0D46; 13 `umlym` ← 0D09
  - *Per-character (Malayalam OldTags (mlym)):* 73 `aivowelsignmlym` ← 0D48; 71 `evowelsignmlym` ← 0D46; 13 `umlym` ← 0D09
- **P3-A1.5** `0D32 0D4D 0D15 0D46 0D48`. **The fonts differ only in the La.** mlm2: La (52) + **visible virama** (77) in cluster 0, then ai, e, Ka in **cluster 2**. mlym: La's half form (150 `laprehalfmlym`) in cluster 0, then ai, e, Ka in cluster 2. In both, the signs go in front of Ka, not in front of the La, and stay reversed.
  - *Per-character (Malayalam (mlm2)):* 52 `lamlym` ← 0D32; 77 `viramamlym` ← 0D4D; 73 `aivowelsignmlym` ← 0D48; 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 150 `laprehalfmlym` ← 0D32+0D4D; 73 `aivowelsignmlym` ← 0D48; 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15
- **P3-A1.6** `0D15 0D4D 0D30 0D46 0D48`. **The fonts differ only in where the Ra goes.** mlm2: ai, e, **pre-base Ra** (162 `rapostmlym`), Ka. mlym: ai, e, Ka, then the Ra glyph (162) after Ka. In both the signs are reversed and come first.
  - *Per-character (Malayalam (mlm2)):* 73 `aivowelsignmlym` ← 0D48; 71 `evowelsignmlym` ← 0D46; 162 `rapostmlym` ← 0D4D+0D30; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 73 `aivowelsignmlym` ← 0D48; 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15+0D4D; 162 `rapostmlym` ← 0D30
- **P3-A1.7** `0D15 0D4D 0D15 0D46 0D48`. Both fonts the same: ai, e, then the Ka + Ka conjunct (163 `kakamlym`). Reversed, in front of the whole conjunct.
  - *Per-character (Malayalam (mlm2)):* 73 `aivowelsignmlym` ← 0D48; 71 `evowelsignmlym` ← 0D46; 163 `kakamlym` ← 0D15+0D4D+0D15
  - *Per-character (Malayalam OldTags (mlym)):* 73 `aivowelsignmlym` ← 0D48; 71 `evowelsignmlym` ← 0D46; 163 `kakamlym` ← 0D15+0D4D+0D15
- **P3-A1.8** `0D15 0D46`. Both fonts the same: e, Ka.
  - *Per-character (Malayalam (mlm2)):* 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15

**Controls for P3-A1:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 (mlm2) | Malayalam (mlm2) | `0D46 0D48` | circle + e + ai (inserted circle) | `73:0:1430:0:0 71:0:715:0:0 363:0:562:0:0` | **yes**, glyph position 3 |
| 1 (mlym) | Malayalam OldTags (mlym) | `0D46 0D48` | same | `73:0:1430:0:0 71:0:715:0:0 363:0:562:0:0` | **yes**, glyph position 3 |
| 2 (mlm2) | Malayalam (mlm2) | `0D15 0D47 0D46` | Ka + ee + e | `71:0:715:0:0 72:0:595:0:0 23:0:1038:0:0` | no |
| 2 (mlym) | Malayalam OldTags (mlym) | `0D15 0D47 0D46` | same | `71:0:715:0:0 72:0:595:0:0 23:0:1038:0:0` | no |
| 3 (mlm2) | Malayalam (mlm2) | `0D15 0D48 0D47` | Ka + ai + ee | `72:0:595:0:0 73:0:1430:0:0 23:0:1038:0:0` | no |
| 3 (mlym) | Malayalam OldTags (mlym) | `0D15 0D48 0D47` | same | `72:0:595:0:0 73:0:1430:0:0 23:0:1038:0:0` | no |
| 4 (mlm2) | Malayalam (mlm2) | `0D15 0D46 0D46` | Ka + e + e | `71:0:715:0:0 71:0:715:0:0 23:0:1038:0:0` | no |
| 4 (mlym) | Malayalam OldTags (mlym) | `0D15 0D46 0D46` | same | `71:0:715:0:0 71:0:715:0:0 23:0:1038:0:0` | no |
| 5 (mlm2) | Malayalam (mlm2) | `0D15 0D46 0D3E` | Ka + e + aa (the two parts of o, typed) | `71:0:715:0:0 23:0:1038:0:0 64:0:504:0:0` | no |
| 5 (mlym) | Malayalam OldTags (mlym) | `0D15 0D46 0D3E` | same | `71:0:715:0:0 23:0:1038:0:0 64:0:504:0:0` | no |
| 6 (mlm2) | Malayalam (mlm2) | `0D15 0D4A` | Ka + o (U+0D4A) | `71:0:715:0:0 23:0:1038:0:0 64:0:504:0:0` | no |
| 6 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4A` | same | `71:0:715:0:0 23:0:1038:0:0 64:0:504:0:0` | no |
| 7 (mlm2) | Malayalam (mlm2) | `0D7B 0D46 0D48` | chillu Nn + e + ai | `73:0:1430:0:0 71:0:715:0:0 117:0:1062:0:0` | no |
| 7 (mlym) | Malayalam OldTags (mlym) | `0D7B 0D46 0D48` | same | `73:0:1430:0:0 71:0:715:0:0 117:0:1062:0:0` | no |
| 8 (mlm2) | Malayalam (mlm2) | `25CC 0D46 0D48` | typed circle + e + ai | `73:0:1430:0:0 71:0:715:0:0 363:0:562:0:0` | no |
| 8 (mlym) | Malayalam OldTags (mlym) | `25CC 0D46 0D48` | same | `73:0:1430:0:0 71:0:715:0:0 363:0:562:0:0` | no |
| 9 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D32 0D46 0D48` | Ka + H + La + e + ai (below-base La) | `73:0:1430:0:0 71:0:715:0:0 166:0:1038:0:0` | no |
| 9 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D32 0D46 0D48` | same | `73:0:1430:0:0 71:0:715:0:0 166:0:1038:0:0` | no |

**Rule observed for P3-A1:**

- **The pre-base vowel signs always come out in reverse input order**, all in front of the base: e + ai gives ai, e; ai + e gives e, ai; e + ee + ai gives ai, ee, e. Two identical signs (e + e) give two e glyphs. That holds on a consonant, an independent vowel, a chillu, a typed or inserted circle, a conjunct, a below-base La (controls) and after a half form or visible virama (5). **Both fonts behave the same way.**
- The signs go in front of the **base** (the last consonant), not in front of a preceding La + virama (5).
- With the pre-base Ra, the two fonts differ only in where the Ra goes: in front of Ka under mlm2, after Ka under mlym. The vowel signs come first in both (6).
- Two parts typed separately (e + aa) give the same glyphs as the precomposed o (U+0D4A), apart from per-character clusters (controls 5–6).
- Nothing in these lines depends on the base or on which signs are used: the order is always reversed.

## P3-A2. Where a pure killer goes

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 (mlm2) | Malayalam (mlm2) | `0D15 0D3C` | `23:0:1038:0:0 62:0:0:0:0` | no |
| 1 (mlym) | Malayalam OldTags (mlym) | `0D15 0D3C` | `23:0:1038:0:0 62:0:0:0:0` | no |
| 2 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D32 0D3C` | `166:0:1038:0:0 62:0:0:0:0` | no |
| 2 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D32 0D3C` | `166:0:1038:0:0 62:0:0:0:0` | no |
| 3 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D2F 0D3C` | `23:0:1038:0:0 62:0:0:0:0 160:0:243:0:0` | no |
| 3 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D2F 0D3C` | `23:0:1038:0:0 62:0:0:0:0 160:0:243:0:0` | no |
| 4 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D30 0D3C` | `162:0:244:0:0 23:0:1038:0:0 62:0:0:0:0` | no |
| 4 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D30 0D3C` | `23:0:1038:0:0 62:0:0:0:0 162:0:244:0:0` | no |
| 5 (mlm2) | Malayalam (mlm2) | `0D15 0D3C 0D41` | `23:0:1038:0:0 62:0:0:0:0 67:0:332:0:0` | no |
| 5 (mlym) | Malayalam OldTags (mlym) | `0D15 0D3C 0D41` | `23:0:1038:0:0 62:0:0:0:0 67:0:332:0:0` | no |
| 6 (mlm2) | Malayalam (mlm2) | `0D15 0D41 0D3C` | `23:0:1038:0:0 62:0:0:0:0 67:0:332:0:0` | no |
| 6 (mlym) | Malayalam OldTags (mlym) | `0D15 0D41 0D3C` | `23:0:1038:0:0 62:0:0:0:0 67:0:332:0:0` | no |
| 7 (mlm2) | Malayalam (mlm2) | `0D15 0D3C 0D46` | `71:0:715:0:0 23:0:1038:0:0 62:0:0:0:0` | no |
| 7 (mlym) | Malayalam OldTags (mlym) | `0D15 0D3C 0D46` | `71:0:715:0:0 23:0:1038:0:0 62:0:0:0:0` | no |
| 8 (mlm2) | Malayalam (mlm2) | `0D15 0D3B 0D3C` | `23:0:1038:0:0 61:0:0:0:0 62:0:0:0:0` | no |
| 8 (mlym) | Malayalam OldTags (mlym) | `0D15 0D3B 0D3C` | `23:0:1038:0:0 61:0:0:0:0 62:0:0:0:0` | no |
| 9 (mlm2) | Malayalam (mlm2) | `0D15 0D3C 0D02` | `23:0:1038:0:0 62:0:0:0:0 6:0:453:0:0` | no |
| 9 (mlym) | Malayalam OldTags (mlym) | `0D15 0D3C 0D02` | `23:0:1038:0:0 62:0:0:0:0 6:0:453:0:0` | no |
| 10 (mlm2) | Malayalam (mlm2) | `0D15 0D02 0D3C` | `23:0:1038:0:0 6:0:453:0:0 363:0:562:0:0 62:0:0:0:0` | **yes**, glyph position 3 |
| 10 (mlym) | Malayalam OldTags (mlym) | `0D15 0D02 0D3C` | `23:0:1038:0:0 6:0:453:0:0 363:0:562:0:0 62:0:0:0:0` | **yes**, glyph position 3 |
| 11 (mlm2) | Malayalam (mlm2) | `0D4E 0D15 0D3C` | `23:0:1038:0:0 78:0:0:-241:154 62:0:0:0:0` | no |
| 11 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D15 0D3C` | `23:0:1038:0:0 78:0:0:-241:154 62:0:0:0:0` | no |
| 12 (mlm2) | Malayalam (mlm2) | `0D30 0D4D 0D15 0D3C` | `50:0:736:0:0 77:0:0:0:0 23:2:1038:0:0 62:2:0:0:0` | no |
| 12 (mlym) | Malayalam OldTags (mlym) | `0D30 0D4D 0D15 0D3C` | `148:0:736:0:0 23:2:1038:0:0 62:2:0:0:0` | no |
| 13 (mlm2) | Malayalam (mlm2) | `0D3D 0D3B` | `63:0:466:0:0 363:0:562:0:0 61:0:0:0:0` | **yes**, glyph position 2 |
| 13 (mlym) | Malayalam OldTags (mlym) | `0D3D 0D3B` | `63:0:466:0:0 363:0:562:0:0 61:0:0:0:0` | **yes**, glyph position 2 |
| 14 (mlm2) | Malayalam (mlm2) | `0D7B 0D3C` | `117:0:1062:0:0 62:0:0:174:-14` | no |
| 14 (mlym) | Malayalam OldTags (mlym) | `0D7B 0D3C` | `117:0:1062:0:0 62:0:0:174:-14` | no |

- **P3-A2.1** `0D15 0D3C`. Both fonts the same: Ka, then the killer U+0D3C (62, advance 0, at 0, 0). No circle.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C
- **P3-A2.2** `0D15 0D4D 0D32 0D3C`. Both fonts the same: the Ka + La conjunct (166 `kalamlym`), then the killer. **After the below-base La.**
  - *Per-character (Malayalam (mlm2)):* 166 `kalamlym` ← 0D15+0D4D+0D32; 62 `uni0D3C` ← 0D3C
  - *Per-character (Malayalam OldTags (mlym)):* 166 `kalamlym` ← 0D15+0D4D+0D32; 62 `uni0D3C` ← 0D3C
- **P3-A2.3** `0D15 0D4D 0D2F 0D3C`. Both fonts the same: Ka, **killer**, then the post-base Ya (160 `yapostmlym`). **Before the post-base Ya.**
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C; 160 `yapostmlym` ← 0D4D+0D2F
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15+0D4D; 62 `uni0D3C` ← 0D3C; 160 `yapostmlym` ← 0D2F
- **P3-A2.4** `0D15 0D4D 0D30 0D3C`. mlm2: the pre-base Ra (162) goes in front of Ka, then Ka, killer. mlym: Ka, **killer**, then the Ra glyph (162) after it. In both, the killer comes straight after Ka.
  - *Per-character (Malayalam (mlm2)):* 162 `rapostmlym` ← 0D4D+0D30; 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15+0D4D; 62 `uni0D3C` ← 0D3C; 162 `rapostmlym` ← 0D30
- **P3-A2.5** `0D15 0D3C 0D41`. Both fonts the same: Ka, killer, u (67).
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C; 67 `uvowelsignmlym` ← 0D41
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C; 67 `uvowelsignmlym` ← 0D41
- **P3-A2.6** `0D15 0D41 0D3C`. Both fonts the same: Ka, **killer, u**. **The killer moves in front of the u**, against the input order.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C; 67 `uvowelsignmlym` ← 0D41
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C; 67 `uvowelsignmlym` ← 0D41
- **P3-A2.7** `0D15 0D3C 0D46`. Both fonts the same: the e goes in front, then Ka, killer.
  - *Per-character (Malayalam (mlm2)):* 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C
  - *Per-character (Malayalam OldTags (mlym)):* 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C
- **P3-A2.8** `0D15 0D3B 0D3C`. Both fonts the same: Ka, U+0D3B (61), U+0D3C (62), in input order. No circle.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 61 `uni0D3B` ← 0D3B; 62 `uni0D3C` ← 0D3C
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15; 61 `uni0D3B` ← 0D3B; 62 `uni0D3C` ← 0D3C
- **P3-A2.9** `0D15 0D3C 0D02`. Both fonts the same: Ka, killer, anusvara.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C; 6 `anusvaramlym` ← 0D02
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C; 6 `anusvaramlym` ← 0D02
- **P3-A2.10** `0D15 0D02 0D3C`. Both fonts the same: Ka, anusvara, then **a dotted circle inserted** with the killer on it (glyph positions 3–4).
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 6 `anusvaramlym` ← 0D02; 363 `uni25CC` ← (inserted dotted circle); 62 `uni0D3C` ← 0D3C
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15; 6 `anusvaramlym` ← 0D02; 363 `uni25CC` ← (inserted dotted circle); 62 `uni0D3C` ← 0D3C
- **P3-A2.11** `0D4E 0D15 0D3C`. Both fonts the same: Ka, dot reph (78 at −241, +154), killer. All one cluster.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 78 `rephmlym` ← 0D4E; 62 `uni0D3C` ← 0D3C
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15; 78 `rephmlym` ← 0D4E; 62 `uni0D3C` ← 0D3C
- **P3-A2.12** `0D30 0D4D 0D15 0D3C`. No reph in either font. mlm2: Ra (50) + **visible virama** in cluster 0, then Ka + killer in cluster 2. mlym: Ra's half form (148 `raprehalfmlym`) in cluster 0, then Ka + killer in cluster 2.
  - *Per-character (Malayalam (mlm2)):* 50 `ramlym` ← 0D30; 77 `viramamlym` ← 0D4D; 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C
  - *Per-character (Malayalam OldTags (mlym)):* 148 `raprehalfmlym` ← 0D30+0D4D; 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C
- **P3-A2.13** `0D3D 0D3B`. Both fonts the same: avagraha, then **a dotted circle inserted** with U+0D3B on it, as in the corpus.
  - *Per-character (Malayalam (mlm2)):* 63 `avagrahamlym` ← 0D3D; 363 `uni25CC` ← (inserted dotted circle); 61 `uni0D3B` ← 0D3B
  - *Per-character (Malayalam OldTags (mlym)):* 63 `avagrahamlym` ← 0D3D; 363 `uni25CC` ← (inserted dotted circle); 61 `uni0D3B` ← 0D3B
- **P3-A2.14** `0D7B 0D3C`. Both fonts the same: chillu Nn (117), then the killer **on it** at (+174, −14). No circle.
  - *Per-character (Malayalam (mlm2)):* 117 `nachillumlym` ← 0D7B; 62 `uni0D3C` ← 0D3C
  - *Per-character (Malayalam OldTags (mlym)):* 117 `nachillumlym` ← 0D7B; 62 `uni0D3C` ← 0D3C

**Controls for P3-A2:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 (mlm2) | Malayalam (mlm2) | `0D3C` | killer alone | `363:0:562:0:0 62:0:0:0:0` | **yes**, glyph position 1 |
| 1 (mlym) | Malayalam OldTags (mlym) | `0D3C` | same | `363:0:562:0:0 62:0:0:0:0` | **yes**, glyph position 1 |
| 2 (mlm2) | Malayalam (mlm2) | `0D15 0D42 0D3C` | Ka + uu + killer | `23:0:1038:0:0 62:0:0:0:0 68:0:332:0:0` | no |
| 2 (mlym) | Malayalam OldTags (mlym) | `0D15 0D42 0D3C` | same | `23:0:1038:0:0 62:0:0:0:0 68:0:332:0:0` | no |
| 3 (mlm2) | Malayalam (mlm2) | `0D15 0D43 0D3C` | Ka + vocalic r + killer | `23:0:1038:0:0 62:0:0:0:0 69:0:243:0:0` | no |
| 3 (mlym) | Malayalam OldTags (mlym) | `0D15 0D43 0D3C` | same | `23:0:1038:0:0 62:0:0:0:0 69:0:243:0:0` | no |
| 4 (mlm2) | Malayalam (mlm2) | `0D15 0D3E 0D3C` | Ka + aa + killer | `23:0:1038:0:0 62:0:0:0:0 64:0:504:0:0` | no |
| 4 (mlym) | Malayalam OldTags (mlym) | `0D15 0D3E 0D3C` | same | `23:0:1038:0:0 62:0:0:0:0 64:0:504:0:0` | no |
| 5 (mlm2) | Malayalam (mlm2) | `0D15 0D3C 0D3E` | Ka + killer + aa | `23:0:1038:0:0 62:0:0:0:0 64:0:504:0:0` | no |
| 5 (mlym) | Malayalam OldTags (mlym) | `0D15 0D3C 0D3E` | same | `23:0:1038:0:0 62:0:0:0:0 64:0:504:0:0` | no |
| 6 (mlm2) | Malayalam (mlm2) | `0D15 0D57 0D3C` | Ka + au length mark + killer | `23:0:1038:0:0 62:0:0:0:0 83:0:759:0:0` | no |
| 6 (mlym) | Malayalam OldTags (mlym) | `0D15 0D57 0D3C` | same | `23:0:1038:0:0 62:0:0:0:0 83:0:759:0:0` | no |
| 7 (mlm2) | Malayalam (mlm2) | `0D15 0D03 0D3C` | Ka + visarga + killer | `23:0:1038:0:0 7:0:336:0:0 363:0:562:0:0 62:0:0:0:0` | **yes**, glyph position 3 |
| 7 (mlym) | Malayalam OldTags (mlym) | `0D15 0D03 0D3C` | same | `23:0:1038:0:0 7:0:336:0:0 363:0:562:0:0 62:0:0:0:0` | **yes**, glyph position 3 |
| 8 (mlm2) | Malayalam (mlm2) | `0D15 0D3C 0D4D` | Ka + killer + virama | `23:0:1038:0:0 62:0:0:0:0 77:0:0:0:0` | no |
| 8 (mlym) | Malayalam OldTags (mlym) | `0D15 0D3C 0D4D` | same | `23:0:1038:0:0 62:0:0:0:0 77:0:0:0:0` | no |
| 9 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D35 0D3C` | Ka + H + Va (post-base) + killer | `23:0:1038:0:0 62:0:0:0:0 161:0:228:0:0` | no |
| 9 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D35 0D3C` | same | `23:0:1038:0:0 62:0:0:0:0 161:0:228:0:0` | no |
| 10 (mlm2) | Malayalam (mlm2) | `0D15 0D02 0D3B` | Ka + anusvara + U+0D3B | `23:0:1038:0:0 6:0:453:0:0 363:0:562:0:0 61:0:0:0:0` | **yes**, glyph position 3 |
| 10 (mlym) | Malayalam OldTags (mlym) | `0D15 0D02 0D3B` | same | `23:0:1038:0:0 6:0:453:0:0 363:0:562:0:0 61:0:0:0:0` | **yes**, glyph position 3 |
| 11 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D2F 0D41 0D3C` | Ka + H + Ya + u + killer | `23:0:1038:0:0 62:0:0:0:0 160:0:243:0:0 242:0:352:0:0` | no |
| 11 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D2F 0D41 0D3C` | same | `23:0:1038:0:0 62:0:0:0:0 160:0:243:0:0 242:0:352:0:0` | no |
| 12 (mlm2) | Malayalam (mlm2) | `0D3D 0D3C` | avagraha + U+0D3C | `63:0:466:0:0 363:0:562:0:0 62:0:0:0:0` | **yes**, glyph position 2 |
| 12 (mlym) | Malayalam OldTags (mlym) | `0D3D 0D3C` | same | `63:0:466:0:0 363:0:562:0:0 62:0:0:0:0` | **yes**, glyph position 2 |
| 13 (mlm2) | Malayalam (mlm2) | `0D7B 0D3B` | chillu Nn + U+0D3B | `117:0:1062:0:0 61:0:0:243:-5` | no |
| 13 (mlym) | Malayalam OldTags (mlym) | `0D7B 0D3B` | same | `117:0:1062:0:0 61:0:0:243:-5` | no |

**Rule observed for P3-A2:**

- **The killer goes straight after the base consonant**, or after the conjunct that contains it (2), **before** any post-base consonant form (Ya in 3; Va, control 9; the Ra glyph under mlym in 4) and **before** any vowel sign that follows the base, whatever the input order: u (6), uu, vocalic r, aa, the au length mark, and Ya + u (controls 3–8, 11). The pre-base signs and the mlm2 pre-base Ra still go in front of the base (4, 7).
- **After an anusvara or a visarga, a killer gets a dotted circle** (10; controls 7, 10). Before them, it stays with the base, in order (9).
- Two killers stay in input order on the base (8). A virama after the killer follows it (control 8).
- **On an avagraha, either killer gets a circle** (13, control 12). **On a chillu, it attaches with no circle**, positioned on the chillu (14, control 13). Alone, it gets a circle (control 1).
- Ra + virama + Ka + killer makes **no reph** in either font; the killer stays with Ka (12).
- **Both fonts behave the same way**, except for where the pre-base Ra goes.

## P3-A3. Dot reph U+0D4E cases the corpus doesn't have

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 (mlm2) | Malayalam (mlm2) | `0D4E 0D15 0D4D 0D15` | `163:0:1506:0:0 78:0:0:-475:154` | no |
| 1 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D15 0D4D 0D15` | `163:0:1506:0:0 78:0:0:-475:154` | no |
| 2 (mlm2) | Malayalam (mlm2) | `0D4E 0D15 0D4D 0D2F` | `23:0:1038:0:0 78:0:0:-241:154 160:0:243:0:0` | no |
| 2 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D15 0D4D 0D2F` | `23:0:1038:0:0 78:0:0:-241:154 160:0:243:0:0` | no |
| 3 (mlm2) | Malayalam (mlm2) | `0D4E 0D15 0D4D 0D30` | `162:0:244:0:0 23:0:1038:0:0 78:0:0:-241:154` | no |
| 3 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D15 0D4D 0D30` | `23:0:1038:0:0 78:0:0:-241:154 162:0:244:0:0` | no |
| 4 (mlm2) | Malayalam (mlm2) | `0D4E 0D4E 0D15` | `363:0:562:0:0 78:0:0:0:0 23:1:1038:0:0 78:1:0:-241:154` | **yes**, glyph position 1 |
| 4 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D4E 0D15` | `363:0:562:0:0 78:0:0:0:0 23:1:1038:0:0 78:1:0:-241:154` | **yes**, glyph position 1 |
| 5 (mlm2) | Malayalam (mlm2) | `0D4E 200D 0D15` | `363:0:562:0:0 78:0:0:0:0 3:0:0:0:0 23:2:1038:0:0` | **yes**, glyph position 1 |
| 5 (mlym) | Malayalam OldTags (mlym) | `0D4E 200D 0D15` | `363:0:562:0:0 78:0:0:0:0 3:0:0:0:0 23:2:1038:0:0` | **yes**, glyph position 1 |
| 6 (mlm2) | Malayalam (mlm2) | `0D4E 200C 0D15` | `363:0:562:0:0 78:0:0:0:0 3:1:0:0:0 23:2:1038:0:0` | **yes**, glyph position 1 |
| 6 (mlym) | Malayalam OldTags (mlym) | `0D4E 200C 0D15` | `363:0:562:0:0 78:0:0:0:0 3:1:0:0:0 23:2:1038:0:0` | **yes**, glyph position 1 |
| 7 (mlm2) | Malayalam (mlm2) | `0D4E 0D7B` | `117:0:1062:0:0 78:0:0:-253:154` | no |
| 7 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D7B` | `117:0:1062:0:0 78:0:0:-253:154` | no |
| 8 (mlm2) | Malayalam (mlm2) | `0D4E 25CC` | `363:0:562:0:0 78:0:0:0:0` | no |
| 8 (mlym) | Malayalam OldTags (mlym) | `0D4E 25CC` | `363:0:562:0:0 78:0:0:0:0` | no |
| 9 (mlm2) | Malayalam (mlm2) | `0D4E 00A0` | `315:0:309:0:0 78:0:0:0:0` | no |
| 9 (mlym) | Malayalam OldTags (mlym) | `0D4E 00A0` | `315:0:309:0:0 78:0:0:0:0` | no |
| 10 (mlm2) | Malayalam (mlm2) | `0D4E 0D15 0D46` | `71:0:715:0:0 23:0:1038:0:0 78:0:0:-241:154` | no |
| 10 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D15 0D46` | `71:0:715:0:0 23:0:1038:0:0 78:0:0:-241:154` | no |
| 11 (mlm2) | Malayalam (mlm2) | `0D15 0D4E` | `23:0:1038:0:0 363:1:562:0:0 78:1:0:0:0` | **yes**, glyph position 2 |
| 11 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4E` | `23:0:1038:0:0 363:1:562:0:0 78:1:0:0:0` | **yes**, glyph position 2 |

- **P3-A3.1** `0D4E 0D15 0D4D 0D15`. Both fonts the same: the Ka + Ka conjunct (163), then the **dot reph over it** (78 at **−475**, +154). Compare −241 over a single Ka: it moves with the wider glyph. One cluster.
  - *Per-character (Malayalam (mlm2)):* 163 `kakamlym` ← 0D15+0D4D+0D15; 78 `rephmlym` ← 0D4E
  - *Per-character (Malayalam OldTags (mlym)):* 163 `kakamlym` ← 0D15+0D4D+0D15; 78 `rephmlym` ← 0D4E
- **P3-A3.2** `0D4E 0D15 0D4D 0D2F`. Both fonts the same: Ka, **dot reph** (−241, +154), then the post-base Ya. The reph lands over Ka, **before the post-base Ya**.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 78 `rephmlym` ← 0D4E; 160 `yapostmlym` ← 0D4D+0D2F
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15+0D4D; 78 `rephmlym` ← 0D4E; 160 `yapostmlym` ← 0D2F
- **P3-A3.3** `0D4E 0D15 0D4D 0D30`. mlm2: pre-base Ra (162), Ka, dot reph. mlym: Ka, dot reph, Ra glyph (162). In both, the reph sits over Ka (−241, +154).
  - *Per-character (Malayalam (mlm2)):* 162 `rapostmlym` ← 0D4D+0D30; 23 `kamlym` ← 0D15; 78 `rephmlym` ← 0D4E
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15+0D4D; 78 `rephmlym` ← 0D4E; 162 `rapostmlym` ← 0D30
- **P3-A3.4** `0D4E 0D4E 0D15`. Both fonts the same: **dotted circle inserted** + the first dot reph on it at (0, 0), cluster 0; then Ka + the **second** dot reph over it (−241, +154), cluster 1.
  - *Per-character (Malayalam (mlm2)):* 363 `uni25CC` ← (inserted dotted circle); 78 `rephmlym` ← 0D4E; 23 `kamlym` ← 0D15; 78 `rephmlym` ← 0D4E
  - *Per-character (Malayalam OldTags (mlym)):* 363 `uni25CC` ← (inserted dotted circle); 78 `rephmlym` ← 0D4E; 23 `kamlym` ← 0D15; 78 `rephmlym` ← 0D4E
- **P3-A3.5** `0D4E 200D 0D15`. Both fonts the same: **circle inserted** + dot reph (0, 0) and the ZWJ in cluster 0; then Ka **alone**, cluster 2. The reph doesn't reach Ka across a ZWJ.
  - *Per-character (Malayalam (mlm2)):* 363 `uni25CC` ← (inserted dotted circle); 78 `rephmlym` ← 0D4E; 3 `space` ← 200D; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 363 `uni25CC` ← (inserted dotted circle); 78 `rephmlym` ← 0D4E; 3 `space` ← 200D; 23 `kamlym` ← 0D15
- **P3-A3.6** `0D4E 200C 0D15`. Both fonts the same as row 5, except that the ZWNJ has its own cluster 1.
  - *Per-character (Malayalam (mlm2)):* 363 `uni25CC` ← (inserted dotted circle); 78 `rephmlym` ← 0D4E; 3 `space` ← 200C; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 363 `uni25CC` ← (inserted dotted circle); 78 `rephmlym` ← 0D4E; 3 `space` ← 200C; 23 `kamlym` ← 0D15
- **P3-A3.7** `0D4E 0D7B`. Both fonts the same: chillu Nn, then the dot reph **over it** (−253, +154). No circle.
  - *Per-character (Malayalam (mlm2)):* 117 `nachillumlym` ← 0D7B; 78 `rephmlym` ← 0D4E
  - *Per-character (Malayalam OldTags (mlym)):* 117 `nachillumlym` ← 0D7B; 78 `rephmlym` ← 0D4E
- **P3-A3.8** `0D4E 25CC`. Both fonts the same: the typed circle, then the dot reph over it (0, 0). No extra circle.
  - *Per-character (Malayalam (mlm2)):* 363 `uni25CC` ← 25CC; 78 `rephmlym` ← 0D4E
  - *Per-character (Malayalam OldTags (mlym)):* 363 `uni25CC` ← 25CC; 78 `rephmlym` ← 0D4E
- **P3-A3.9** `0D4E 00A0`. Both fonts the same: NBSP (315 `uni00A0.mlym`), then the dot reph over it (0, 0). No circle: the NBSP takes it.
  - *Per-character (Malayalam (mlm2)):* 315 `uni00A0.mlym` ← 00A0; 78 `rephmlym` ← 0D4E
  - *Per-character (Malayalam OldTags (mlym)):* 315 `uni00A0.mlym` ← 00A0; 78 `rephmlym` ← 0D4E
- **P3-A3.10** `0D4E 0D15 0D46`. Both fonts the same: **e first**, then Ka, then the dot reph over Ka. One cluster.
  - *Per-character (Malayalam (mlm2)):* 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15; 78 `rephmlym` ← 0D4E
  - *Per-character (Malayalam OldTags (mlym)):* 71 `evowelsignmlym` ← 0D46; 23 `kamlym` ← 0D15; 78 `rephmlym` ← 0D4E
- **P3-A3.11** `0D15 0D4E`. Both fonts the same: Ka (cluster 0), then a **dotted circle inserted** with the dot reph on it, in cluster 1.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 363 `uni25CC` ← (inserted dotted circle); 78 `rephmlym` ← 0D4E
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15; 363 `uni25CC` ← (inserted dotted circle); 78 `rephmlym` ← 0D4E

**Controls for P3-A3:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 (mlm2) | Malayalam (mlm2) | `0D4E 0D15` | dot reph + Ka | `23:0:1038:0:0 78:0:0:-241:154` | no |
| 1 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D15` | same | `23:0:1038:0:0 78:0:0:-241:154` | no |
| 2 (mlm2) | Malayalam (mlm2) | `0D4E 0D4D` | dot reph + virama | `363:0:562:0:0 77:0:0:0:0 78:0:0:278:154` | **yes**, glyph position 1 |
| 2 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D4D` | same | `363:0:562:0:0 77:0:0:0:0 78:0:0:278:154` | **yes**, glyph position 1 |
| 3 (mlm2) | Malayalam (mlm2) | `0D4E` | dot reph alone | `363:0:562:0:0 78:0:0:0:0` | **yes**, glyph position 1 |
| 3 (mlym) | Malayalam OldTags (mlym) | `0D4E` | same | `363:0:562:0:0 78:0:0:0:0` | **yes**, glyph position 1 |
| 4 (mlm2) | Malayalam (mlm2) | `0D4E 0D05` | dot reph + independent A | `9:0:1495:0:0 78:0:0:-470:154` | no |
| 4 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D05` | same | `9:0:1495:0:0 78:0:0:-470:154` | no |
| 5 (mlm2) | Malayalam (mlm2) | `0D4E 0D66` | dot reph + digit zero | `96:0:576:0:0 78:0:0:-10:154` | no |
| 5 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D66` | same | `96:0:576:0:0 78:0:0:-10:154` | no |
| 6 (mlm2) | Malayalam (mlm2) | `0D4E 0D15 0D4D 0D32` | dot reph + Ka + H + La (below-base) | `166:0:1038:0:0 78:0:0:-241:154` | no |
| 6 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D15 0D4D 0D32` | same | `166:0:1038:0:0 78:0:0:-241:154` | no |
| 7 (mlm2) | Malayalam (mlm2) | `0D4E 0D15 0D41` | dot reph + Ka + u | `23:0:1038:0:0 78:0:0:-241:154 67:0:332:0:0` | no |
| 7 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D15 0D41` | same | `23:0:1038:0:0 78:0:0:-241:154 67:0:332:0:0` | no |
| 8 (mlm2) | Malayalam (mlm2) | `0D4E 0D15 0D4A` | dot reph + Ka + o | `71:0:715:0:0 23:0:1038:0:0 78:0:0:-241:154 64:0:504:0:0` | no |
| 8 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D15 0D4A` | same | `71:0:715:0:0 23:0:1038:0:0 78:0:0:-241:154 64:0:504:0:0` | no |
| 9 (mlm2) | Malayalam (mlm2) | `0D4E 0020 0D15` | dot reph + space + Ka | `363:0:562:0:0 78:0:0:0:0 3:1:309:0:0 23:2:1038:0:0` | **yes**, glyph position 1 |
| 9 (mlym) | Malayalam OldTags (mlym) | `0D4E 0020 0D15` | same | `363:0:562:0:0 78:0:0:0:0 3:1:309:0:0 23:2:1038:0:0` | **yes**, glyph position 1 |
| 10 (mlm2) | Malayalam (mlm2) | `0D4E 0D4D 200D 0D15` | dot reph + virama + ZWJ + Ka (the corpus shape) | `363:0:562:0:0 77:0:0:0:0 3:0:0:0:0 78:0:0:278:154 23:3:1038:0:0` | **yes**, glyph position 1 |
| 10 (mlym) | Malayalam OldTags (mlym) | `0D4E 0D4D 200D 0D15` | same | `363:0:562:0:0 77:0:0:0:0 3:0:0:0:0 78:0:0:278:154 23:3:1038:0:0` | **yes**, glyph position 1 |
| 11 (mlm2) | Malayalam (mlm2) | `0D30 0D4D 0D15` | Ra + virama + Ka (no dot reph) | `50:0:736:0:0 77:0:0:0:0 23:2:1038:0:0` | no |
| 11 (mlym) | Malayalam OldTags (mlym) | `0D30 0D4D 0D15` | same | `148:0:736:0:0 23:2:1038:0:0` | no |

**Rule observed for P3-A3:**

- **The dot reph goes over the next base glyph** in the same syllable: a consonant, a conjunct (positioned for the conjunct's width, 1), an independent vowel, a digit (controls 4, 5), a chillu (7), a typed circle (8) or an NBSP (9). In glyph order it comes **after the base and before any post-base consonant form or vowel sign** (2, 3; controls 7, 8), and pre-base signs still go in front of everything (10, control 8).
- **When nothing it can sit on follows**, it gets an inserted circle: at the end, after a consonant (11), when another dot reph follows (4), and before a joiner, a space or a virama (5, 6; controls 2, 3, 9).
- **A ZWJ or ZWNJ right after it ends its syllable**: the reph goes on a circle and the consonant after the joiner stands alone (5, 6).
- In the corpus shape `0D4E 0D4D 200D 0D15` (control 10), the dot reph sits on the circle with the virama. Its glyph comes after the ZWJ in glyph order, and Ka starts cluster 3.
- **Both fonts behave the same way**, except for where the pre-base Ra goes.

## Notes for the author chat

- **P3-A1:** the reversed order isn't special to U+0D09. It held for every base and every pair or triple of pre-base signs tried.
- **P3-A2:** the killer goes before *vowel signs* too, not only before post-base consonant forms: `0D15 0D41 0D3C` gives Ka, killer, u.
- The two fonts disagree only where the Ra or La + virama is involved (P3-A1 5–6, P3-A2 4 and 12, P3-A3 3). Everywhere else they give byte-for-byte identical outputs.

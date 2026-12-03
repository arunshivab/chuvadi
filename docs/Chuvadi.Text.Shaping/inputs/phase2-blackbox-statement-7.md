# HarfBuzz black-box statement 7: K1 to K3, Text.Shaping phase 2

**From:** the Phase B test chat, 27 November 2026. **For:** the Text.Shaping chat, via the coordinator.
**Answers:** `phase2-blackbox-questions-7.md` (SHA-256 `3b3f1817ba17dd2ae9f92bb90a0a033879c8b934d782546f694b3c4c0e097358`, checked).
**Method:** clean-room, behaviour only. Everything comes from shaping the fonts, switching individual OpenType features off, and reading the fonts' own GSUB/GPOS/GDEF tables. That's font data, not implementation code; no implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; the script set explicitly (`Deva`, `Gujr`, `Guru`, `Beng`, `Orya`, `Latn`); **cluster level 0** for every output.
- Fonts, all hashes matching the question file: Devanagari `2901c438…83693f6`, Gujarati `3a863a0c…442a9f9`, Gurmukhi `38175231…78061ec`, Bengali `8903cf05…3cfd647`, Odia `44719d51…4c486`, Carlito `f6418f70…dc6595`. **No font was missing.** Two K2 controls also use the Devanagari OldTags font `07a9565b…ec5b3`.
- **Coverage:** every LiPi input character is in its font's cmap. **Carlito has no U+0301** (K2 23–25), and U+0301 comes out as `.notdef` wherever it can't compose with the a.
- **Per-character view:** a second shaping at the per-character cluster level. The *Per-character* line lists each glyph in output order as `glyph-id name ← source characters`. When one glyph covers several characters, they're joined with `+`. An inserted circle is labelled as inserted. Carlito has no glyph names (`gidN`).
- **Controls:** after each group there's a table of extra lines I shaped to read the answers. They're labelled "control n" in the text. They aren't part of the question set.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units. Dotted circles: Devanagari 789, Gujarati 736, Gurmukhi 278, Bengali 6, Odia 105.

## K1. A halant with no consonant before it, then a consonant

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Odia | `0B4D 0B2C` | `105:0:800:0:0 209:0:0:-381:-60` | **yes**, glyph position 1 |
| 2 | Odia | `0B4D 0B15` | `105:0:800:0:0 181:0:0:-487:-60` | **yes**, glyph position 1 |
| 3 | Odia | `0B4D 0B30` | `105:0:800:0:0 206:0:0:-504:-14` | **yes**, glyph position 1 |
| 4 | Odia | `0B4D 0B2F` | `105:0:800:0:0 205:0:0:-443:-61` | **yes**, glyph position 1 |
| 5 | Odia | `0B4D 0B2C 0B3F` | `105:0:800:0:0 60:0:0:-683:1 209:0:0:-381:-60` | **yes**, glyph position 1 |
| 6 | Odia | `0B4D 0B71 0B4D 0B1E` | `105:0:800:0:0 209:0:0:-381:-60 77:0:0:-231:50 29:3:738:0:0` | **yes**, glyph position 1 |
| 7 | Odia | `0B4D 0B2E 0B4D 200D 0B21` | `105:0:800:0:0 204:0:0:-553:-120 77:0:0:-231:50 3:0:0:0:0 855:4:734:0:0` | **yes**, glyph position 1 |
| 8 | Odia | `0020 0B4D 0B2C` | `3:0:258:0:0 105:0:800:0:0 209:0:0:-381:-60` | **yes**, glyph position 2 |
| 9 | Odia | `0B73 0B4D 0B2F` | `97:0:478:0:0 105:0:800:0:0 205:0:0:-443:-61` | **yes**, glyph position 2 |
| 10 | Odia | `0B6C 0B4D 0B2F` | `890:0:563:0:0 205:0:0:0:0` | no |
| 11 | Odia | `00A0 0B4D 0B2C` | `4:0:258:0:0 209:0:0:0:0` | no |
| 12 | Devanagari | `094D 0930` | `789:0:510:0:0 508:0:0:1:-18` | **yes**, glyph position 1 |
| 13 | Devanagari | `094D 092F` | `789:0:510:0:0 103:0:0:-5:-21 81:1:580:0:0` | **yes**, glyph position 1 |
| 14 | Devanagari | `094D 0915` | `789:0:510:0:0 103:0:0:-5:-21 56:1:768:0:0` | **yes**, glyph position 1 |
| 15 | Devanagari | `094D 092C 094D 200D 0938` | `789:0:510:0:0 103:0:0:-5:-21 248:1:349:0:0 3:1:0:0:0 87:4:676:0:0` | **yes**, glyph position 1 |
| 16 | Devanagari | `00A0 094D 0930` | `4:0:260:0:0 508:0:0:0:0` | no |
| 17 | Bengali | `09CD 09AF` | `6:0:510:0:0 133:0:270:0:0` | **yes**, glyph position 1 |
| 18 | Bengali | `09CD 09B0` | `6:0:510:0:0 279:0:0:-705:-158` | **yes**, glyph position 1 |
| 19 | Bengali | `09CD 09AC` | `6:0:510:0:0 295:0:0:-492:-181` | **yes**, glyph position 1 |
| 20 | Bengali | `00A0 09CD 09AF` | `8:0:260:0:0 133:0:270:0:0` | no |
| 21 | Gurmukhi | `0A4D 0A2F` | `278:0:566:0:0 114:0:666:0:0` | **yes**, glyph position 1 |
| 22 | Gurmukhi | `0A4D 0A30` | `278:0:566:0:0 111:0:0:-18:0` | **yes**, glyph position 1 |
| 23 | Gurmukhi | `0A4D 0A35` | `278:0:566:0:0 113:0:0:-18:0` | **yes**, glyph position 1 |
| 24 | Gurmukhi | `0A4D 0A2F 0A4D 0A22 0A4B` | `278:0:566:0:0 60:0:0:0:0 42:1:695:0:0 60:1:0:0:0 30:3:646:0:0 58:3:0:0:0` | **yes**, glyph position 1 |
| 25 | Gurmukhi | `00A0 0A4D 0A2F` | `247:0:260:0:0 114:0:666:0:0` | no |
| 26 | Gujarati | `0ACD 0AB0` | `736:0:510:0:0 132:0:0:0:0` | **yes**, glyph position 1 |
| 27 | Gujarati | `0ACD 0AAE 0ACD 200D 0A99` | `736:0:510:0:0 70:0:0:0:-2 157:1:405:0:0 3:1:0:0:0 25:4:490:0:0` | **yes**, glyph position 1 |
| 28 | Gujarati | `00A0 0ACD 0AB0` | `1010:0:260:0:0 132:0:0:0:0` | no |

- **K1.1** `0B4D 0B2C`. **Circle inserted** at the start; Ba's subjoined form (209 `uni0B4D0B35`, −381, −60) **on the circle**, in the **same cluster 0**.
  - *Per-character:* 105 `uni25CC` ← (inserted dotted circle); 209 `uni0B4D0B35` ← 0B4D+0B2C
- **K1.2** `0B4D 0B15`. Circle + Ka's subjoined form (181 `uni0B4D0B15`, −487, −60), cluster 0.
  - *Per-character:* 105 `uni25CC` ← (inserted dotted circle); 181 `uni0B4D0B15` ← 0B4D+0B15
- **K1.3** `0B4D 0B30`. Circle + Ra's subjoined form (206 `uni0B4D0B30`, −504, −14), cluster 0.
  - *Per-character:* 105 `uni25CC` ← (inserted dotted circle); 206 `uni0B4D0B30` ← 0B4D+0B30
- **K1.4** `0B4D 0B2F`. Circle + Ya's subjoined form (205 `uni0B4D0B2F`, −443, −61), cluster 0.
  - *Per-character:* 105 `uni25CC` ← (inserted dotted circle); 205 `uni0B4D0B2F` ← 0B4D+0B2F
- **K1.5** `0B4D 0B2C 0B3F`. Circle, **the i (60) on the circle** (−683, +1, the bare-circle offset), then subjoined Ba. All cluster 0: **the i goes with the circle's cluster.**
  - *Per-character:* 105 `uni25CC` ← (inserted dotted circle); 60 `uni0B3F` ← 0B3F; 209 `uni0B4D0B35` ← 0B4D+0B2C
- **K1.6** `0B4D 0B71 0B4D 0B1E`. Circle + subjoined Wa (209, the same glyph as Ba's) in cluster 0, then the **second halant visible** (−231, +50), still cluster 0; **Nya full, new cluster 3**. With Ka in place of the circle (control 2) it's the same: one subjoined consonant, then a visible halant and a new syllable.
  - *Per-character:* 105 `uni25CC` ← (inserted dotted circle); 209 `uni0B4D0B35` ← 0B4D+0B71; 77 `uni0B4D` ← 0B4D; 29 `uni0B1E` ← 0B1E
- **K1.7** `0B4D 0B2E 0B4D 200D 0B21`. Circle + subjoined Ma (204 `uni0B4D0B2E`), visible halant, ZWJ (cluster 0), then Dda full in **cluster 4**. The same with Ka in place of the circle (control 3).
  - *Per-character:* 105 `uni25CC` ← (inserted dotted circle); 204 `uni0B4D0B2E` ← 0B4D+0B2E; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200D; 855 `uni0B21.BRACKET.varAlt01` ← 0B21
- **K1.8** `0020 0B4D 0B2C`. Space (3), then **the same as row 1** (circle + subjoined Ba) in cluster 1.
  - *Per-character:* 3 `space` ← 0020; 105 `uni25CC` ← (inserted dotted circle); 209 `uni0B4D0B35` ← 0B4D+0B2C
- **K1.9** `0B73 0B4D 0B2F`. U+0B73, then **circle inserted** + subjoined Ya, in cluster 1.
  - *Per-character:* 97 `uni0B73` ← 0B73; 105 `uni25CC` ← (inserted dotted circle); 205 `uni0B4D0B2F` ← 0B4D+0B2F
- **K1.10** `0B6C 0B4D 0B2F`. **No circle.** The Odia digit six (890) **takes the subjoined Ya** (205) at (0, 0) in cluster 0. The ASCII zero, an en dash and the Odia digit zero do the same (controls 6–8).
  - *Per-character:* 890 `uni0B6C.BRACKET.varAlt01` ← 0B6C; 205 `uni0B4D0B2F` ← 0B4D+0B2F
- **K1.11** `00A0 0B4D 0B2C`. **No circle.** NBSP (4) + subjoined Ba at (0, 0), cluster 0.
  - *Per-character:* 4 `uni00A0` ← 00A0; 209 `uni0B4D0B35` ← 0B4D+0B2C
- **K1.12** `094D 0930`. **Circle inserted** + rakaar (508 `uni094D0930`, +1, −18) **on the circle**, cluster 0.
  - *Per-character:* 789 `uni25CC` ← (inserted dotted circle); 508 `uni094D0930` ← 094D+0930
- **K1.13** `094D 092F`. **Circle inserted** + **halant on the circle** (−5, −21), cluster 0; **Ya full in a new cluster 1**. This font has no halant + Ya form (Ka + H + Ya is half Ka + Ya, control 9).
  - *Per-character:* 789 `uni25CC` ← (inserted dotted circle); 103 `uni094D` ← 094D; 81 `uni092F` ← 092F
- **K1.14** `094D 0915`. Circle + halant on it, cluster 0; Ka full in **cluster 1**.
  - *Per-character:* 789 `uni25CC` ← (inserted dotted circle); 103 `uni094D` ← 094D; 56 `uni0915` ← 0915
- **K1.15** `094D 092C 094D 200D 0938`. Circle + halant (cluster 0); then half Ba (248 `uni092C094D`) + ZWJ (cluster 1), Sa (cluster 4). After the circle, the Ba + H + ZWJ + Sa part matches control 14.
  - *Per-character:* 789 `uni25CC` ← (inserted dotted circle); 103 `uni094D` ← 094D; 248 `uni092C094D` ← 092C+094D; 3 `space` ← 200D; 87 `uni0938` ← 0938
- **K1.16** `00A0 094D 0930`. **No circle.** NBSP + rakaar at (0, 0), cluster 0.
  - *Per-character:* 4 `uni00A0` ← 00A0; 508 `uni094D0930` ← 094D+0930
- **K1.17** `09CD 09AF`. **Circle inserted** + ya-phala (133 `uni09AF.pstf`) after it, cluster 0.
  - *Per-character:* 6 `uni25CC` ← (inserted dotted circle); 133 `uni09AF.pstf` ← 09CD+09AF
- **K1.18** `09CD 09B0`. Circle + ra-phala (279 `raphalabeng`, −705, −158), cluster 0.
  - *Per-character:* 6 `uni25CC` ← (inserted dotted circle); 279 `raphalabeng` ← 09CD+09B0
- **K1.19** `09CD 09AC`. Circle + ba-phala (295 `baphalabeng`, −492, −181), cluster 0.
  - *Per-character:* 6 `uni25CC` ← (inserted dotted circle); 295 `baphalabeng` ← 09CD+09AC
- **K1.20** `00A0 09CD 09AF`. **No circle.** NBSP (8) + ya-phala, cluster 0.
  - *Per-character:* 8 `uni00A0` ← 00A0; 133 `uni09AF.pstf` ← 09CD+09AF
- **K1.21** `0A4D 0A2F`. **Circle inserted** + **Ya's post-base form (114 `yapostformguru`)**, cluster 0. In this setup the Gurmukhi Ya **does** take its post-base form after a leading halant.
  - *Per-character:* 278 `uni25CC` ← (inserted dotted circle); 114 `yapostformguru` ← 0A4D+0A2F
- **K1.22** `0A4D 0A30`. Circle + Ra subscript (111 `rasubscriptguru`, x −18), cluster 0.
  - *Per-character:* 278 `uni25CC` ← (inserted dotted circle); 111 `rasubscriptguru` ← 0A4D+0A30
- **K1.23** `0A4D 0A35`. Circle + Va subscript (113 `vasubscriptguru`, x −18), cluster 0.
  - *Per-character:* 278 `uni25CC` ← (inserted dotted circle); 113 `vasubscriptguru` ← 0A4D+0A35
- **K1.24** `0A4D 0A2F 0A4D 0A22 0A4B`. Circle + halant (cluster 0), **Ya full** (42) + halant (cluster 1), Ddha + oo (cluster 3). Ya takes no post-base form here because another halant + consonant follows it. With Ka in place of the circle (control 16) Ya is full too.
  - *Per-character:* 278 `uni25CC` ← (inserted dotted circle); 60 `halantguru` ← 0A4D; 42 `yaguru` ← 0A2F; 60 `halantguru` ← 0A4D; 30 `ddhaguru` ← 0A22; 58 `oomatraguru` ← 0A4B
- **K1.25** `00A0 0A4D 0A2F`. **No circle.** NBSP (247 `uni00A0.guru`) + Ya post-base form, cluster 0.
  - *Per-character:* 247 `uni00A0.guru` ← 00A0; 114 `yapostformguru` ← 0A4D+0A2F
- **K1.26** `0ACD 0AB0`. **Circle inserted** + vattu (132 `vattugujr`) on it, cluster 0.
  - *Per-character:* 736 `uni25CC` ← (inserted dotted circle); 132 `vattugujr` ← 0ACD+0AB0
- **K1.27** `0ACD 0AAE 0ACD 200D 0A99`. Circle + virama on it (0, −2), cluster 0; half Ma (157 `maprehalfgujr`) + ZWJ (cluster 1); Nga full (cluster 4). After the circle, it's the same as control 18 with Ka.
  - *Per-character:* 736 `uni25CC` ← (inserted dotted circle); 70 `viramagujr` ← 0ACD; 157 `maprehalfgujr` ← 0AAE+0ACD; 3 `space` ← 200D; 25 `ngagujr` ← 0A99
- **K1.28** `00A0 0ACD 0AB0`. **No circle.** NBSP (1010) + vattu, cluster 0.
  - *Per-character:* 1010 `uni00A0` ← 00A0; 132 `vattugujr` ← 0ACD+0AB0

**Controls for K1:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Odia | `0B4D 0B1E` | halant + Nya (no subjoined form used) | `105:0:800:0:0 77:0:0:-231:50 29:1:738:0:0` | **yes**, glyph position 1 |
| 2 | Odia | `0B15 0B4D 0B71 0B4D 0B1E` | row 6 with Ka in place of the circle | `257:0:780:0:0 77:0:0:-137:-164 29:4:738:0:0` | no |
| 3 | Odia | `0B15 0B4D 0B2E 0B4D 200D 0B21` | row 7 with Ka in place of the circle | `143:0:712:0:0 204:0:0:-555:-60 77:0:0:-264:-224 3:0:0:0:0 855:5:734:0:0` | no |
| 4 | Odia | `0B15 0B4D 0B2C 0B3F` | row 5 with Ka in place of the circle | `257:0:780:0:0 60:0:0:-726:0` | no |
| 5 | Odia | `25CC 0B4D 0B2C` | typed circle + halant + Ba | `105:0:800:0:0 209:0:0:-381:-60` | **yes**, glyph position 1 |
| 6 | Odia | `0030 0B4D 0B2F` | ASCII digit before | `432:0:561:0:0 205:0:0:0:0` | no |
| 7 | Odia | `2013 0B4D 0B2F` | en dash before | `458:0:500:0:0 205:0:0:0:0` | no |
| 8 | Odia | `0B66 0B4D 0B2F` | Odia digit zero before | `86:0:563:0:0 205:0:0:0:0` | no |
| 9 | Devanagari | `0915 094D 092F` | Ka + halant + Ya (Devanagari) | `232:0:535:0:0 81:2:580:0:0` | no |
| 10 | Devanagari | `25CC 094D 0930` | typed circle + halant + Ra | `789:0:510:0:0 508:0:0:1:-18` | **yes**, glyph position 1 |
| 11 | Devanagari | `0966 094D 0930` | Devanagari digit before | `113:0:520:0:0 508:0:0:0:0` | no |
| 12 | Devanagari | `0030 094D 0930` | ASCII digit before | `804:0:551:0:0 508:0:0:0:0` | no |
| 13 | Devanagari | `00A0 094D 092F` | NBSP + halant + Ya | `4:0:260:0:0 103:0:0:0:0 81:2:580:0:0` | no |
| 14 | Devanagari | `0915 094D 092C 094D 200D 0938` | row 15 with Ka in place of the circle | `232:0:609:0:0 248:2:349:0:0 3:2:0:0:0 87:5:676:0:0` | no |
| 15 | Bengali | `0995 09CD 09AF` | Ka + halant + Ya (Bengali) | `25:0:807:0:0 133:0:270:0:0` | no |
| 16 | Gurmukhi | `0A15 0A4D 0A2F 0A4D 0A22 0A4B` | row 24 with Ka in place of the circle | `17:0:622:0:0 60:0:0:33:0 42:2:695:0:0 60:2:0:0:0 30:4:646:0:0 58:4:0:0:0` | no |
| 17 | Gurmukhi | `0A4D 0A2F 0A75` | halant + Ya + yakash | `278:0:566:0:0 60:0:0:0:0 42:1:695:0:0 82:1:0:0:0` | **yes**, glyph position 1 |
| 18 | Gujarati | `0A95 0ACD 0AAE 0ACD 200D 0A99` | row 27 with Ka in place of the circle | `133:0:511:0:0 157:2:405:0:0 3:2:0:0:0 25:5:490:0:0` | no |
| 19 | Gujarati | `0ACD 0A95` | halant + Ka (Gujarati) | `736:0:510:0:0 70:0:0:0:-2 21:1:511:0:0` | **yes**, glyph position 1 |
| 20 | Bengali | `09CD 0995` | halant + Ka (Bengali) | `6:0:510:0:0 70:0:0:-255:0 25:1:807:0:0` | **yes**, glyph position 1 |
| 21 | Gurmukhi | `0A4D 0A15` | halant + Ka (Gurmukhi) | `278:0:566:0:0 60:0:0:0:0 17:1:622:0:0` | **yes**, glyph position 1 |

**Which GSUB feature makes each form** (read from the fonts; for Bengali, where the forms aren't plain ligatures, found by switching the feature off):

| Script | Form glyphs | Feature |
|---|---|---|
| Odia | `uni0B4D0B35`, `uni0B4D0B15`, `uni0B4D0B30`, `uni0B4D0B2F`, `uni0B4D0B2E` | `blwf` |
| Devanagari | `uni094D0930` (rakaar) | `blwf`; no halant + Ya or halant + Ka form exists |
| Bengali | `uni09AF.pstf` | `pstf` (switching it off leaves circle + halant + Ya) |
| Bengali | `raphalabeng`, `baphalabeng` | `blwf` (switching it off leaves circle + halant + Ra/Ba) |
| Gurmukhi | `yapostformguru` | `pstf` |
| Gurmukhi | `rasubscriptguru`, `vasubscriptguru` | `blwf` |
| Gujarati | `vattugujr` | `blwf` |

**Rule observed for K1:**

- **The consonant after such a halant belongs to the circle's syllable exactly when the font has a below-base or post-base form for halant + that consonant.** That form then sits on the circle, in cluster 0 (Odia 1–4, Devanagari Ra 12, Bengali 17–19, Gurmukhi 21–23, Gujarati 26). The features are listed below.
- **Without such a form**, the halant stays on the circle and the consonant starts a new syllable (cluster 1): Devanagari Ya and Ka (13, 14), and the halant + Ka controls for Bengali, Gujarati and Gurmukhi (controls 19–21). It's the same choice as with a real consonant in front: in each script the consonant after the halant takes the form it would take after Ka.
- **This isn't an Odia-only behaviour.** Gurmukhi Ya *does* take its post-base form after a leading halant (21, 25). The full Ya in row 24 is there because another halant + consonant follows Ya, and that happens with Ka in front too (control 16).
- **Only one** subjoined or below-base consonant is taken. A further halant + consonant shows the halant and starts a new syllable (Odia 6, 7; with Ka, controls 2, 3).
- **A vowel sign after it goes with the circle's cluster** (5): the i is on the circle, in cluster 0.
- **No circle** after NBSP (11, 16, 20, 25, 28), digits (10; ASCII zero, Odia zero, Devanagari zero: controls 6, 8, 11, 12) or an en dash (control 7). The form attaches to that character at (0, 0). **A circle is inserted** at the start, after a space (8) and after U+0B73 (9). A typed U+25CC gives the same as an inserted one (controls 5, 10).

## K2. A mark after a joiner, at the start or after a consonant

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Gurmukhi | `200C 0A42` | `278:0:566:0:0 3:0:0:0:0 55:0:0:22:0` | **yes**, glyph position 1 |
| 2 | Gurmukhi | `200D 0A41` | `278:0:566:0:0 3:0:0:0:0 54:0:0:0:0` | **yes**, glyph position 1 |
| 3 | Gurmukhi | `200D 0A02` | `278:0:566:0:0 3:0:0:0:0 5:0:0:0:0` | **yes**, glyph position 1 |
| 4 | Gurmukhi | `200D 0A51` | `278:0:566:0:0 3:0:0:0:0 61:0:0:0:0` | **yes**, glyph position 1 |
| 5 | Gurmukhi | `0A17 0A02 200D 0A51 0A01` | `19:0:750:0:0 5:0:0:0:0 278:0:566:0:0 3:0:0:0:0 61:0:0:0:0 4:0:0:0:0` | **yes**, glyph position 3 |
| 6 | Gurmukhi | `0A15 200D 0A42` | `17:0:622:0:0 3:0:0:0:0 55:0:0:0:0` | no |
| 7 | Odia | `200C 0B48` | `69:0:534:0:0 105:0:800:0:0 3:0:0:0:0 73:0:0:-603:0` | **yes**, glyph position 2 |
| 8 | Odia | `200D 0B3F` | `105:0:800:0:0 3:0:0:0:0 60:0:0:0:0` | **yes**, glyph position 1 |
| 9 | Odia | `200D 0B41` | `105:0:800:0:0 3:0:0:0:0 63:0:0:0:0` | **yes**, glyph position 1 |
| 10 | Odia | `200D 0B01` | `105:0:800:0:0 3:0:0:0:0 852:0:0:0:0` | **yes**, glyph position 1 |
| 11 | Odia | `0B15 200D 0B48` | `69:0:534:0:0 871:0:752:0:0 3:0:0:0:0 75:0:0:0:0` | no |
| 12 | Devanagari | `200C 0941` | `789:0:510:0:0 3:0:0:0:0 34:0:0:-9:-18` | **yes**, glyph position 1 |
| 13 | Devanagari | `200D 0902` | `789:0:510:0:0 3:0:0:0:0 100:0:0:6:0` | **yes**, glyph position 1 |
| 14 | Devanagari | `200D 093F` | `32:0:259:0:0 789:0:510:0:0 3:0:0:0:0` | **yes**, glyph position 2 |
| 15 | Devanagari | `0915 200D 0941` | `56:0:768:0:0 3:0:0:0:0 34:0:0:-221:0` | no |
| 16 | Bengali | `200D 09C1` | `6:0:510:0:0 7:0:0:0:0 62:0:0:0:0` | **yes**, glyph position 1 |
| 17 | Bengali | `200C 09C1` | `6:0:510:0:0 7:0:0:0:0 62:0:0:-255:0` | **yes**, glyph position 1 |
| 18 | Bengali | `200D 0981` | `6:0:510:0:0 7:0:0:0:0 10:0:0:0:0` | **yes**, glyph position 1 |
| 19 | Bengali | `0995 200D 09C1` | `25:0:807:0:0 7:0:0:0:0 62:0:0:-393:0` | no |
| 20 | Gujarati | `200D 0AC1` | `736:0:510:0:0 3:0:0:0:0 60:0:0:0:0` | **yes**, glyph position 1 |
| 21 | Gujarati | `200D 0A82` | `736:0:510:0:0 3:0:0:0:0 5:0:0:0:0` | **yes**, glyph position 1 |
| 22 | Gujarati | `0A95 200D 0AC1` | `21:0:511:0:0 3:0:0:0:0 60:0:0:-57:0` | no |
| 23 | Carlito | `0061 0301` | `1955:0:981:0:0` | no |
| 24 | Carlito | `0061 200D 0301` | `45:0:981:0:0 2:0:0:0:0 0:0:1038:0:0` | no |
| 25 | Carlito | `0061 200C 0301` | `45:0:981:0:0 2:1:0:0:0 0:1:1038:0:0` | no |

- **K2.1** `200C 0A42`. **Circle first**, then ZWNJ, then uu **at +22**: positioned on the circle, the same as a typed circle + uu (control 1). (With ZWJ, H3 9, it's at 0, 0.)
  - *Per-character:* 278 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200C; 55 `uumatraguru` ← 0A42
- **K2.2** `200D 0A41`. Circle, ZWJ, u at **(0, 0)**.
  - *Per-character:* 278 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 54 `umatraguru` ← 0A41
- **K2.3** `200D 0A02`. Circle, ZWJ, bindi at **(0, 0)**.
  - *Per-character:* 278 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 5 `bindiguru` ← 0A02
- **K2.4** `200D 0A51`. Circle, ZWJ, udaat at **(0, 0)**.
  - *Per-character:* 278 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 61 `udaatguru` ← 0A51
- **K2.5** `0A17 0A02 200D 0A51 0A01`. **Circle inserted** after the bindi (as in H10 1): Ga, bindi, circle, ZWJ, udaat (0, 0), adak bindi (0, 0).
  - *Per-character:* 19 `gaguru` ← 0A17; 5 `bindiguru` ← 0A02; 278 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 61 `udaatguru` ← 0A51; 4 `adakbindiguru` ← 0A01
- **K2.6** `0A15 200D 0A42`. No circle. Ka, ZWJ, uu at (0, 0). Ka + uu with no joiner is also at (0, 0) (control 3), so this line can't show anything. Ka + ZWJ + adak bindi keeps adak bindi's −20 (controls 26, 27).
  - *Per-character:* 17 `kaguru` ← 0A15; 3 `space` ← 200D; 55 `uumatraguru` ← 0A42
- **K2.7** `200C 0B48`. The ai splits: e-part (69) in front, circle, ZWNJ, 0B56 part **at −603**: positioned on the circle. (With ZWJ, H3 10, it's at 0, 0.)
  - *Per-character:* 69 `uni0B47` ← 0B48; 105 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200C; 73 `uni0B56` ← 0B48
- **K2.8** `200D 0B3F`. Circle, ZWJ, i at **(0, 0)** (on a bare circle it's −683, +1).
  - *Per-character:* 105 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 60 `uni0B3F` ← 0B3F
- **K2.9** `200D 0B41`. Circle, ZWJ, u at **(0, 0)** (on a typed circle it's −598, +50, control 6).
  - *Per-character:* 105 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 63 `uni0B41` ← 0B41
- **K2.10** `200D 0B01`. Circle, ZWJ, candrabindu (852) at **(0, 0)**.
  - *Per-character:* 105 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 852 `uni0B01.BRACKET.varAlt01` ← 0B01
- **K2.11** `0B15 200D 0B48`. No circle. e-part in front, Ka, ZWJ, 0B56 part (`.umbrella`) at **(0, 0)**; without the ZWJ it's at −651 (control 8). After a consonant too, **the Odia sign isn't positioned through a ZWJ**. Ka + ZWJ + u gives the same (control 29: 0, 0 against −647).
  - *Per-character:* 69 `uni0B47` ← 0B48; 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 3 `space` ← 200D; 75 `uni0B56.umbrella` ← 0B48
- **K2.12** `200C 0941`. Circle, ZWNJ, u at (−9, −18): positioned.
  - *Per-character:* 789 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200C; 34 `uni0941` ← 0941
- **K2.13** `200D 0902`. Circle, ZWJ, anusvara at **(+6, 0)**: positioned.
  - *Per-character:* 789 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 100 `uni0902` ← 0902
- **K2.14** `200D 093F`. The i (32) goes **in front of the circle**, then the circle and the ZWJ. The circle comes second.
  - *Per-character:* 32 `uni093F` ← 093F; 789 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D
- **K2.15** `0915 200D 0941`. No circle. Ka, ZWJ, u at −221, the same as Ka + u.
  - *Per-character:* 56 `uni0915` ← 0915; 3 `space` ← 200D; 34 `uni0941` ← 0941
- **K2.16** `200D 09C1`. Circle, ZWJ, u at **(0, 0)** (bare circle: −255).
  - *Per-character:* 6 `uni25CC` ← (inserted dotted circle); 7 `space` ← 200D; 62 `uni09C1` ← 09C1
- **K2.17** `200C 09C1`. Circle, ZWNJ, u at **−255**: positioned.
  - *Per-character:* 6 `uni25CC` ← (inserted dotted circle); 7 `space` ← 200C; 62 `uni09C1` ← 09C1
- **K2.18** `200D 0981`. Circle, ZWJ, candrabindu at **(0, 0)** (with ZWNJ: −255, +13, control 16).
  - *Per-character:* 6 `uni25CC` ← (inserted dotted circle); 7 `space` ← 200D; 10 `uni0981` ← 0981
- **K2.19** `0995 200D 09C1`. No circle. Ka, ZWJ, u at **−393**, the same as Ka + u (control 14): positioned.
  - *Per-character:* 25 `uni0995` ← 0995; 7 `space` ← 200D; 62 `uni09C1` ← 09C1
- **K2.20** `200D 0AC1`. Circle, ZWJ, u at **(0, 0)** (typed circle: 0, −2, control 17).
  - *Per-character:* 736 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 60 `uvowelsigngujr` ← 0AC1
- **K2.21** `200D 0A82`. Circle, ZWJ, anusvara at **(0, 0)** (typed circle: −4, 0, control 22).
  - *Per-character:* 736 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 5 `anusvaragujr` ← 0A82
- **K2.22** `0A95 200D 0AC1`. No circle. Ka, ZWJ, u at **−57**, the same as Ka + u (control 20): positioned.
  - *Per-character:* 21 `kagujr` ← 0A95; 3 `space` ← 200D; 60 `uvowelsigngujr` ← 0AC1
- **K2.23** `0061 0301`. **U+0301 isn't in Carlito's cmap.** a + acute comes out as **one glyph, 1955**, the same glyph as the precomposed U+00E1 (control 23).
  - *Per-character:* 1955 `gid1955` ← 0061+0301
- **K2.24** `0061 200D 0301`. a (45), ZWJ (zero-width glyph 2), then **`.notdef` (glyph 0, advance 1038)** for the acute, which can no longer combine with the a.
  - *Per-character:* 45 `gid45` ← 0061; 2 `gid2` ← 200D; 0 `gid0` ← 0301
- **K2.25** `0061 200C 0301`. The same as row 24 with ZWNJ; the ZWNJ and `.notdef` form cluster 1.
  - *Per-character:* 45 `gid45` ← 0061; 2 `gid2` ← 200C; 0 `gid0` ← 0301

**Controls for K2:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Gurmukhi | `25CC 0A42` | typed circle + uu | `278:0:566:0:0 55:0:0:22:0` | **yes**, glyph position 1 |
| 2 | Gurmukhi | `25CC 200D 0A42` | typed circle + ZWJ + uu | `278:0:566:0:0 3:0:0:0:0 55:0:0:0:0` | **yes**, glyph position 1 |
| 3 | Gurmukhi | `0A15 0A42` | Ka + uu | `17:0:622:0:0 55:0:0:0:0` | no |
| 4 | Gurmukhi | `0A15 200C 0A42` | Ka + ZWNJ + uu | `17:0:622:0:0 3:1:0:0:0 55:1:0:0:0` | no |
| 5 | Gurmukhi | `200D 0A42` | H3 9 repeated | `278:0:566:0:0 3:0:0:0:0 55:0:0:0:0` | **yes**, glyph position 1 |
| 6 | Odia | `25CC 0B41` | typed circle + u | `105:0:800:0:0 63:0:0:-598:50` | **yes**, glyph position 1 |
| 7 | Odia | `25CC 200D 0B41` | typed circle + ZWJ + u | `105:0:800:0:0 3:0:0:0:0 63:0:0:0:0` | **yes**, glyph position 1 |
| 8 | Odia | `0B15 0B48` | Ka + ai | `69:0:534:0:0 871:0:752:0:0 75:0:0:-651:0` | no |
| 9 | Odia | `0B15 200C 0B48` | Ka + ZWNJ + ai | `69:0:534:0:0 871:0:752:0:0 3:0:0:0:0 75:0:0:-651:0` | no |
| 10 | Odia | `200C 0B41` | ZWNJ + u | `105:0:800:0:0 3:0:0:0:0 63:0:0:-598:50` | **yes**, glyph position 1 |
| 11 | Devanagari | `25CC 200D 0941` | typed circle + ZWJ + u | `789:0:510:0:0 3:0:0:0:0 34:0:0:-9:-18` | **yes**, glyph position 1 |
| 12 | Devanagari | `200D 0941` | H3 11 repeated | `789:0:510:0:0 3:0:0:0:0 34:0:0:-9:-18` | **yes**, glyph position 1 |
| 13 | Bengali | `25CC 200D 09C1` | typed circle + ZWJ + u | `6:0:510:0:0 7:0:0:0:0 62:0:0:0:0` | **yes**, glyph position 1 |
| 14 | Bengali | `0995 09C1` | Ka + u | `25:0:807:0:0 62:0:0:-393:0` | no |
| 15 | Bengali | `0995 200C 09C1` | Ka + ZWNJ + u | `25:0:807:0:0 7:1:0:0:0 62:1:0:-393:0` | no |
| 16 | Bengali | `200C 0981` | ZWNJ + candrabindu | `6:0:510:0:0 7:0:0:0:0 10:0:0:-255:13` | **yes**, glyph position 1 |
| 17 | Gujarati | `25CC 0AC1` | typed circle + u | `736:0:510:0:0 60:0:0:0:-2` | **yes**, glyph position 1 |
| 18 | Gujarati | `25CC 200D 0AC1` | typed circle + ZWJ + u | `736:0:510:0:0 3:0:0:0:0 60:0:0:0:0` | **yes**, glyph position 1 |
| 19 | Gujarati | `200C 0AC1` | ZWNJ + u | `736:0:510:0:0 3:0:0:0:0 60:0:0:0:-2` | **yes**, glyph position 1 |
| 20 | Gujarati | `0A95 0AC1` | Ka + u | `21:0:511:0:0 60:0:0:-57:0` | no |
| 21 | Gujarati | `200C 0A82` | ZWNJ + anusvara | `736:0:510:0:0 3:0:0:0:0 5:0:0:-4:0` | **yes**, glyph position 1 |
| 22 | Gujarati | `25CC 0A82` | typed circle + anusvara | `736:0:510:0:0 5:0:0:-4:0` | **yes**, glyph position 1 |
| 23 | Carlito | `00E1` | precomposed a-acute | `1955:0:981:0:0` | no |
| 24 | Carlito | `0061` | a alone | `45:0:981:0:0` | no |
| 25 | Carlito | `0301` | acute alone | `0:0:1038:0:0` | no |
| 26 | Gurmukhi | `0A15 0A01` | Ka + adak bindi | `17:0:622:0:0 4:0:0:-20:0` | no |
| 27 | Gurmukhi | `0A15 200D 0A01` | Ka + ZWJ + adak bindi | `17:0:622:0:0 3:0:0:0:0 4:0:0:-20:0` | no |
| 28 | Odia | `0B15 0B41` | Ka + u | `871:0:752:0:0 63:0:0:-647:0` | no |
| 29 | Odia | `0B15 200D 0B41` | Ka + ZWJ + u | `871:0:752:0:0 3:0:0:0:0 63:0:0:0:0` | no |
| 30 | Odia | `0B15 200C 0B41` | Ka + ZWNJ + u | `871:0:752:0:0 3:1:0:0:0 63:1:0:-647:0` | no |
| 31 | Devanagari | `0915 0902` | Ka + anusvara | `56:0:768:0:0 100:0:0:-221:0` | no |
| 32 | Devanagari | `0915 200D 0902` | Ka + ZWJ + anusvara | `56:0:768:0:0 3:0:0:0:0 100:0:0:-221:0` | no |
| 33 | Bengali | `0995 0981` | Ka + candrabindu | `25:0:807:0:0 10:0:0:-361:0` | no |
| 34 | Bengali | `0995 200D 0981` | Ka + ZWJ + candrabindu | `25:0:807:0:0 7:0:0:0:0 10:0:0:-361:0` | no |
| 35 | Gujarati | `0A95 200D 0A82` | Ka + ZWJ + anusvara | `21:0:511:0:0 3:0:0:0:0 701:0:0:-122:0` | no |
| 36 | Gujarati | `0A95 0A82` | Ka + anusvara | `21:0:511:0:0 701:0:0:-122:0` | no |
| 37 | OldTags (deva) | `200D 0941` | ZWJ + u under old tags | `789:0:510:0:0 3:0:0:0:0 34:0:0:-9:-18` | **yes**, glyph position 1 |
| 38 | OldTags (deva) | `0915 200D 0941` | Ka + ZWJ + u under old tags | `56:0:768:0:0 3:0:0:0:0 34:0:0:-221:0` | no |

**Feature-toggle table:** the x,y offset of each glyph with all D-68 features on, then with one positioning feature switched off. When an offset goes to 0,0 with a feature off, that feature is what positions the mark.

| Font | Input | All on | `mark` off | `blwm` off | `abvm` off |
|---|---|---|---|---|---|
| Devanagari | `200D 0941` | 0,0 0,0 -9,-18 | 0,0 0,0 0,0 | 0,0 0,0 -9,-18 | 0,0 0,0 -9,-18 |
| Devanagari | `200C 0941` | 0,0 0,0 -9,-18 | 0,0 0,0 0,0 | 0,0 0,0 -9,-18 | 0,0 0,0 -9,-18 |
| Devanagari | `0915 200D 0941` | 0,0 0,0 -221,0 | 0,0 0,0 -221,0 | 0,0 0,0 0,0 | 0,0 0,0 -221,0 |
| Bengali | `200D 09C1` | 0,0 0,0 0,0 | 0,0 0,0 0,0 | 0,0 0,0 0,0 | 0,0 0,0 0,0 |
| Bengali | `200C 09C1` | 0,0 0,0 -255,0 | 0,0 0,0 0,0 | 0,0 0,0 -255,0 | 0,0 0,0 -255,0 |
| Bengali | `0995 200D 09C1` | 0,0 0,0 -393,0 | 0,0 0,0 -393,0 | 0,0 0,0 0,0 | 0,0 0,0 -393,0 |
| Gujarati | `200C 0AC1` | 0,0 0,0 0,-2 | 0,0 0,0 0,0 | 0,0 0,0 0,-2 | 0,0 0,0 0,-2 |
| Gujarati | `0A95 200D 0AC1` | 0,0 0,0 -57,0 | 0,0 0,0 -57,0 | 0,0 0,0 -57,0 | 0,0 0,0 0,0 |
| Gurmukhi | `200C 0A42` | 0,0 0,0 22,0 | 0,0 0,0 0,0 | 0,0 0,0 22,0 | 0,0 0,0 22,0 |
| Gurmukhi | `0A15 200D 0A01` | 0,0 0,0 -20,0 | 0,0 0,0 -20,0 | 0,0 0,0 -20,0 | 0,0 0,0 0,0 |
| Odia | `200C 0B41` | 0,0 0,0 -598,50 | 0,0 0,0 0,0 | 0,0 0,0 -598,50 | 0,0 0,0 -598,50 |
| Odia | `0B15 0B41` | 0,0 -647,0 | 0,0 0,0 | 0,0 -647,0 | 0,0 -647,0 |
| Odia | `0B15 200C 0B41` | 0,0 0,0 -647,0 | 0,0 0,0 0,0 | 0,0 0,0 -647,0 | 0,0 0,0 -647,0 |

**Rule observed for K2:**

- **The joiner matters:** **ZWNJ never blocks** the mark's position, in any of the five scripts (1, 7, 12, 17; controls 10, 15, 16, 19, 21). **ZWJ blocks it in some cases.**
- **The mark doesn't matter:** within a script, every mark tried behaves the same.
- **Inserted or typed circle doesn't matter** (controls 2, 7, 11, 13, 18).
- **Whether ZWJ blocks it follows which font feature holds the positioning lookup** in Bengali, Gujarati, Gurmukhi and Odia. Positions from **`mark`** are blocked by a ZWJ; positions from **`blwm`** or **`abvm`** aren't. In all five fonts, marks on the dotted circle come from `mark`. On consonants they come from `blwm`/`abvm`, except in Odia, where the Ka positions also come from `mark` (feature-toggle table below). That explains, in these four scripts: circle + ZWJ + mark at (0, 0); consonant + ZWJ + mark positioned in Bengali, Gujarati and Gurmukhi (19, 22, control 27); and not positioned in Odia (11, control 29).
- **Devanagari is the exception:** its `mark`-feature positions on the circle **do** pass a ZWJ (13; controls 11, 12), under dev2 and under old tags (controls 37, 38).
- In the GPOS data I read, the five fonts look alike for this: the circle lookups are all MarkToBase with lookup flag 0 under `mark`, and the zero-width joiner glyph (`space`) has no GDEF class in any of them. **So these fonts can't separate "script" from "font" for the Devanagari exception.** I'd need a second, differently built Devanagari font, or a non-Devanagari font built like this one, and I don't have either here.
- **Carlito can't serve as the reference:** it has no U+0301 (or U+0323). a + acute composes to the precomposed glyph, and with a joiner in between the acute becomes `.notdef` (23–25). The combining marks Carlito does have (for example U+0305 and U+0329) come out at (0, 0) even straight after a, so there's no positioning to compare.

## K3. Gurmukhi Ddha + halant + Ya + yakash (H6 3)

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Gurmukhi | `0A22 0A4D 0A2F` | `30:0:646:0:0 114:0:666:0:0` | no |
| 2 | Gurmukhi | `0A15 0A4D 0A2F 0A75` | `17:0:622:0:0 60:0:0:33:0 42:2:695:0:0 82:2:0:0:0` | no |
| 3 | Gurmukhi | `0A22 0A4D 0A2F 0A40` | `30:0:646:0:0 114:0:666:0:0 53:0:259:0:0` | no |
| 4 | Gurmukhi | `0A21 0A4D 0A2F` | `29:0:597:0:0 114:0:666:0:0` | no |
| 5 | Gurmukhi | `0A22 0A4D 0A30` | `30:0:646:0:0 131:0:0:-2:0` | no |
| 6 | Gurmukhi | `0A22 0A4D 0A35` | `30:0:646:0:0 133:0:0:-2:0` | no |
| 7 | Gurmukhi | `0A21 0A4D 0A5C 0A51 0A68 0A22 0A4D 0A2F 0A75 0A1E` | `29:0:597:0:0 60:0:0:-147:0 65:2:569:0:0 61:2:0:-13:0 69:4:551:0:0 30:5:646:0:0 60:5:0:-71:0 42:7:695:0:0 82:7:0:0:0 26:9:567:0:0` | no |

- **K3.1** `0A22 0A4D 0A2F`. **Post-base Ya forms**: Ddha (30) + `yapostformguru` (114). One cluster. **So Ddha doesn't block it.**
  - *Per-character:* 30 `ddhaguru` ← 0A22; 114 `yapostformguru` ← 0A4D+0A2F
- **K3.2** `0A15 0A4D 0A2F 0A75`. **No post-base Ya**: Ka, halant (x +33), full Ya (42) in a **new cluster 2**, yakash on Ya. **So the yakash blocks it**, with Ka as well as Ddha.
  - *Per-character:* 17 `kaguru` ← 0A15; 60 `halantguru` ← 0A4D; 42 `yaguru` ← 0A2F; 82 `yakashguru` ← 0A75
- **K3.3** `0A22 0A4D 0A2F 0A40`. Post-base Ya forms (114), then ii. One cluster.
  - *Per-character:* 30 `ddhaguru` ← 0A22; 114 `yapostformguru` ← 0A4D+0A2F; 53 `iimatraguru` ← 0A40
- **K3.4** `0A21 0A4D 0A2F`. Post-base Ya forms with Dda.
  - *Per-character:* 29 `ddaguru` ← 0A21; 114 `yapostformguru` ← 0A4D+0A2F
- **K3.5** `0A22 0A4D 0A30`. Ra subscript in its `1` variant (131 `rasubscript1guru`, x −2).
  - *Per-character:* 30 `ddhaguru` ← 0A22; 131 `rasubscript1guru` ← 0A4D+0A30
- **K3.6** `0A22 0A4D 0A35`. Va subscript in its `1` variant (133 `vasubscript1guru`, x −2).
  - *Per-character:* 30 `ddhaguru` ← 0A22; 133 `vasubscript1guru` ← 0A4D+0A35
- **K3.7** `0A21 0A4D 0A5C 0A51 0A68 0A22 0A4D 0A2F 0A75 0A1E`. Dda, visible halant (x −147), Rra (cluster 2, no subscript, as in control 10), udaat (x −13), the digit two (69, cluster 4), then **Ddha + halant + full Ya + yakash, Ya in its own cluster 7, as in H6 3**, and Nya (cluster 9). The H6 3 part is the same as on its own (control 12).
  - *Per-character:* 29 `ddaguru` ← 0A21; 60 `halantguru` ← 0A4D; 65 `rraguru` ← 0A5C; 61 `udaatguru` ← 0A51; 69 `twoguru` ← 0A68; 30 `ddhaguru` ← 0A22; 60 `halantguru` ← 0A4D; 42 `yaguru` ← 0A2F; 82 `yakashguru` ← 0A75; 26 `nyaguru` ← 0A1E

**Controls for K3:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Gurmukhi | `0A2F 0A75` | Ya + yakash | `42:0:695:0:0 82:0:0:0:0` | no |
| 2 | Gurmukhi | `0A15 0A4D 0A2F 0A3E` | Ka H Ya + aa | `17:0:622:0:0 114:0:666:0:0 51:0:235:0:0` | no |
| 3 | Gurmukhi | `0A15 0A4D 0A2F 0A41` | Ka H Ya + u | `17:0:622:0:0 114:0:666:0:0 54:0:0:0:0` | no |
| 4 | Gurmukhi | `0A15 0A4D 0A2F 0A02` | Ka H Ya + bindi | `17:0:622:0:0 114:0:666:0:0 5:0:0:0:0` | no |
| 5 | Gurmukhi | `0A15 0A4D 0A2F 0A70` | Ka H Ya + tippi | `17:0:622:0:0 114:0:666:0:0 77:0:0:0:0` | no |
| 6 | Gurmukhi | `0A15 0A4D 0A2F 0A51` | Ka H Ya + udaat | `17:0:622:0:0 61:0:0:36:0 114:0:666:0:0` | no |
| 7 | Gurmukhi | `0A15 0A4D 0A35 0A75` | Ka H Va + yakash | `17:0:622:0:0 60:0:0:33:0 46:0:567:0:0 82:0:0:0:0` | no |
| 8 | Gurmukhi | `0A15 0A4D 0A30 0A75` | Ka H Ra + yakash | `17:0:622:0:0 60:0:0:33:0 43:0:579:0:0 82:0:0:-49:0` | no |
| 9 | Gurmukhi | `0A22 0A4D 0A2F 0A75` | H6 3 repeated (Ddha H Ya + yakash) | `30:0:646:0:0 60:0:0:-71:0 42:2:695:0:0 82:2:0:0:0` | no |
| 10 | Gurmukhi | `0A21 0A4D 0A5C` | Dda H Rra (start of row 7) | `29:0:597:0:0 60:0:0:-147:0 65:2:569:0:0` | no |
| 11 | Gurmukhi | `0A15 0A4D 0A5C` | Ka H Rra | `17:0:622:0:0 60:0:0:33:0 65:2:569:0:0` | no |
| 12 | Gurmukhi | `0A22 0A4D 0A2F 0A75 0A1E` | row 7's Ddha H Ya yakash Nya part | `30:0:646:0:0 60:0:0:-71:0 42:2:695:0:0 82:2:0:0:0 26:4:567:0:0` | no |
| 13 | Gurmukhi | `0A15 0A4D 0A2F` | Ka H Ya (H6 4 repeated) | `17:0:622:0:0 114:0:666:0:0` | no |
| 14 | Gurmukhi | `0A15 0A75` | Ka + yakash | `17:0:622:0:0 82:0:0:36:0` | no |
| 15 | Gurmukhi | `0A15 0A4D 0A30 0A51` | Ka H Ra + udaat | `17:0:622:0:0 60:0:0:33:0 43:0:579:0:0 61:0:0:-49:0` | no |
| 16 | Gurmukhi | `0A15 0A4D 0A35 0A51` | Ka H Va + udaat | `17:0:622:0:0 60:0:0:33:0 46:0:567:0:0 61:0:0:0:0` | no |
| 17 | Gurmukhi | `0A15 0A4D 0A39 0A75` | Ka H Ha + yakash | `17:0:622:0:0 60:0:0:33:0 49:0:576:0:0 82:0:0:-49:0` | no |

**Rule observed for K3:**

- **It's the yakash, not Ddha.** Ddha + H + Ya forms the post-base Ya (1), the same as Ka and Dda (4, control 13). Adding a yakash removes it with Ka too (2): Ya stays full and starts a new cluster. Other marks keep it: aa, ii, u, bindi, tippi, udaat (3, controls 2–6).
- **The yakash also removes the subscript Ra, Va and Ha** (controls 7, 8, 17), and so does udaat for Ra and Va (controls 15, 16). For those three, the font itself does it: its GSUB has a `blws` contextual rule that, before udaat, yakash or another subscript, splits the subscript glyph back into halant + full consonant. In those lines, halant and consonant share one per-character cluster, and Ra/Va stay in cluster 0.
- **For Ya, no font rule removes the post-base form.** It's a plain `pstf` ligature with no context, and the yakash still stops it being used. That's a shaping behaviour, not a font rule; and unlike Ra and Va, the Ya then starts its own cluster.
- The corpus word (7) shows the H6 3 part unchanged inside the word.

## Notes for the Shaper chat

- **K1:** the input file says Gurmukhi Ya doesn't take its post-base form after a leading halant. In this setup it does (21, 25). Only when another halant + consonant follows Ya (24) does it stay full, and that happens with a real consonant in front too.
- **K2:** the ZWJ/ZWNJ difference and the `mark` versus `blwm`/`abvm` split fit every line in Bengali, Gujarati, Gurmukhi and Odia. Devanagari's `mark` lookups behave like the others' `blwm`/`abvm` lookups. I can't tell from these fonts whether that's the script or the font, and I've marked it as open rather than guess.
- **K3:** the cause is the yakash. For Ra, Va and Ha the font's own `blws` rule does it. For Ya there's no font rule, so the missing post-base form comes from the shaping, not the font.

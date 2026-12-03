# HarfBuzz black-box statement 5: S5-1 to S5-5, Text.Shaping phase 2 (D-415)

**From:** the Phase B test chat, 26 November 2026. **For:** the D-415 author chat, via the coordinator.
**Answers:** `phase2-blackbox-questions-5.md` (SHA-256 `dff9f55b5729f55916e007466081a7418a540817fec60ba5acc0898683ad3e66`).
**Method:** clean-room, behaviour only. Everything comes from shaping the fonts and, in S5-4 and S5-5, reading which GSUB feature in each font makes a halant glyph. That's font data, not implementation code; no implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; the script set explicitly (`Deva`, `Gujr`, `Guru`, `Beng`, `Orya`); **cluster level 0** for every output.
- Fonts: the unwrapped sfnt files, all six hashes matching the question file: Devanagari `2901c438…83693f6` (dev2), OldTags `07a9565b…ec5b3` (deva), Gujarati `3a863a0c…442a9f9`, Gurmukhi `38175231…78061ec`, Bengali `8903cf05…3cfd647`, Odia `44719d51…4c486`. **No font was missing.**
- **Coverage:** every input character is in its font's cmap; no `.notdef` anywhere. ZWJ comes out as a zero-width `space` glyph (3, or 7 in Bengali).
- **Per-character view:** each input was also shaped at the per-character cluster level. The *Per-character* line lists each glyph in output order as `glyph-id name ← source characters`. An inserted dotted circle is labelled as inserted.
- **Controls:** after each group there's a table of extra lines I shaped to read the answers: bare-circle and bare-consonant placements, and the same lines without the joiner, the sign or the Ra. They're labelled "control n" in the text. They aren't part of the question set.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units. Dotted circles: Devanagari 789, Gujarati 736, Gurmukhi 278, Bengali 6, Odia 105.

## S5-1. A vowel sign after an avagraha or U+09FC

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari (dev2) | `093D 093F` | `105:0:467:0:0 32:0:259:0:0 789:0:510:0:0` | **yes**, glyph position 3 |
| 2 | Devanagari (dev2) | `093D 0941` | `105:0:467:0:0 789:0:510:0:0 34:0:0:-9:-18` | **yes**, glyph position 2 |
| 3 | Devanagari (dev2) | `093D 093E` | `105:0:467:0:0 789:0:510:0:0 31:0:259:0:0` | **yes**, glyph position 2 |
| 4 | Gujarati | `0ABD 0AC9` | `56:0:471:0:0 736:0:510:0:0 67:0:265:0:0` | **yes**, glyph position 2 |
| 5 | Gujarati | `0ABD 0AC1` | `56:0:471:0:0 736:0:510:0:0 60:0:0:0:-2` | **yes**, glyph position 2 |
| 6 | Bengali | `09BD 09CC` | `58:0:530:0:0 66:0:361:0:0 6:0:510:0:0 72:0:266:0:0` | **yes**, glyph position 3 |
| 7 | Bengali | `09BD 09C1` | `58:0:530:0:0 6:0:510:0:0 62:0:0:-255:0` | **yes**, glyph position 2 |
| 8 | Bengali | `09FC 09D7` | `102:0:537:0:0 72:0:266:0:0` | no |
| 9 | Bengali | `09FC 09C1` | `102:0:537:0:0 62:0:0:0:0` | no |
| 10 | Odia | `0B3D 0B4B` | `58:0:405:0:0 69:0:534:0:0 105:0:800:0:0 59:0:201:0:0` | **yes**, glyph position 3 |
| 11 | Odia | `0B3D 0B3F` | `58:0:405:0:0 105:0:800:0:0 60:0:0:-683:1` | **yes**, glyph position 2 |
| 12 | Odia | `0B3D 0B41` | `58:0:405:0:0 105:0:800:0:0 63:0:0:-598:50` | **yes**, glyph position 2 |
| 13 | Devanagari (dev2) | `0930 094D 093D` | `82:0:409:0:0 103:0:0:0:0 105:2:467:0:0` | no |
| 14 | Bengali | `09B0 09CD 09FC` | `51:0:596:0:0 70:0:0:-172:0 102:2:537:0:0` | no |

- **S5-1.1** `093D 093F`. **Circle inserted** after the avagraha. The pre-base i is drawn **in front of the circle, not in front of the avagraha**: avagraha, i, circle. Control 1 (a typed circle + i) gives the same i-then-circle order.
  - *Per-character:* 105 `uni093D` ← 093D; 32 `uni093F` ← 093F; 789 `uni25CC` ← (inserted dotted circle)
- **S5-1.2** `093D 0941`. **Circle inserted**; the u sits on the circle at (−9, −18), the same as on a bare circle (H3 11 control).
  - *Per-character:* 105 `uni093D` ← 093D; 789 `uni25CC` ← (inserted dotted circle); 34 `uni0941` ← 0941
- **S5-1.3** `093D 093E`. **Circle inserted**; the aa follows the circle.
  - *Per-character:* 105 `uni093D` ← 093D; 789 `uni25CC` ← (inserted dotted circle); 31 `uni093E` ← 093E
- **S5-1.4** `0ABD 0AC9`. **Circle inserted**; the candra o follows the circle.
  - *Per-character:* 56 `avagrahagujr` ← 0ABD; 736 `uni25CC` ← (inserted dotted circle); 67 `ocandravowelsigngujr` ← 0AC9
- **S5-1.5** `0ABD 0AC1`. **Circle inserted**; the u sits on the circle at (0, −2).
  - *Per-character:* 56 `avagrahagujr` ← 0ABD; 736 `uni25CC` ← (inserted dotted circle); 60 `uvowelsigngujr` ← 0AC1
- **S5-1.6** `09BD 09CC`. **Circle inserted**, and the au splits around it: e-part (66) in front of the circle, circle, au length mark (72) after it. Nothing goes in front of the avagraha.
  - *Per-character:* 58 `uni09BD` ← 09BD; 66 `uni09C7` ← 09CC; 6 `uni25CC` ← (inserted dotted circle); 72 `uni09D7` ← 09CC
- **S5-1.7** `09BD 09C1`. **Circle inserted**; the u sits on the circle at x −255, the same as on a bare circle (control 3; on Ka it's x −393, control 4).
  - *Per-character:* 58 `uni09BD` ← 09BD; 6 `uni25CC` ← (inserted dotted circle); 62 `uni09C1` ← 09C1
- **S5-1.8** `09FC 09D7`. **No circle.** 09FC, then the au length mark (72) as a spacing glyph (advance 266), all cluster 0. The au length mark alone does get a circle (control 5).
  - *Per-character:* 102 `uni09FC` ← 09FC; 72 `uni09D7` ← 09D7
- **S5-1.9** `09FC 09C1`. **No circle.** 09FC, then the u at **(0, 0)**: it isn't attached to 09FC (it would be x −255 on a circle, x −393 on Ka).
  - *Per-character:* 102 `uni09FC` ← 09FC; 62 `uni09C1` ← 09C1
- **S5-1.10** `0B3D 0B4B`. **Circle inserted**, and the two-part o splits around it: e-part (69) in front of the circle, circle, aa-part (59) after it.
  - *Per-character:* 58 `uni0B3D` ← 0B3D; 69 `uni0B47` ← 0B4B; 105 `uni25CC` ← (inserted dotted circle); 59 `uni0B3E` ← 0B4B
- **S5-1.11** `0B3D 0B3F`. **Circle inserted**; the top i sits on the circle at (−683, +1), the same as on a bare circle (control 6).
  - *Per-character:* 58 `uni0B3D` ← 0B3D; 105 `uni25CC` ← (inserted dotted circle); 60 `uni0B3F` ← 0B3F
- **S5-1.12** `0B3D 0B41`. **Circle inserted**; the u sits on the circle at (−598, +50).
  - *Per-character:* 58 `uni0B3D` ← 0B3D; 105 `uni25CC` ← (inserted dotted circle); 63 `uni0B41` ← 0B41
- **S5-1.13** `0930 094D 093D`. **No reph and no circle.** Full Ra (82) and halant (103 at 0, 0) in cluster 0, the same glyphs as Ra + halant alone (control 7); the avagraha starts **cluster 2**. Before Ka (control 8) and before the independent A (control 11), the same Ra + halant does become the reph (506), in one cluster.
  - *Per-character:* 82 `uni0930` ← 0930; 103 `uni094D` ← 094D; 105 `uni093D` ← 093D
- **S5-1.14** `09B0 09CD 09FC`. **No reph and no circle.** Ra (51) and halant (70, x −172) in cluster 0, the same as Ra + halant alone (control 9); 09FC starts **cluster 2**. Before Ka (control 10) and before the independent A (control 12), Ra + halant becomes the reph (132).
  - *Per-character:* 51 `uni09B0` ← 09B0; 70 `uni09CD` ← 09CD; 102 `uni09FC` ← 09FC

**Controls for S5-1:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Devanagari (dev2) | `25CC 093F` | bare circle + i (Devanagari) | `32:0:259:0:0 789:0:510:0:0` | **yes**, glyph position 2 |
| 2 | Devanagari (dev2) | `0915 0941` | Ka + u (Devanagari) | `56:0:768:0:0 34:0:0:-221:0` | no |
| 3 | Bengali | `25CC 09C1` | bare circle + u (Bengali) | `6:0:510:0:0 62:0:0:-255:0` | **yes**, glyph position 1 |
| 4 | Bengali | `0995 09C1` | Ka + u (Bengali) | `25:0:807:0:0 62:0:0:-393:0` | no |
| 5 | Bengali | `09D7` | au length mark alone (Bengali) | `6:0:510:0:0 72:0:266:0:0` | **yes**, glyph position 1 |
| 6 | Odia | `25CC 0B3F` | bare circle + top i (Odia) | `105:0:800:0:0 60:0:0:-683:1` | **yes**, glyph position 1 |
| 7 | Devanagari (dev2) | `0930 094D` | Ra + halant alone | `82:0:409:0:0 103:0:0:0:0` | no |
| 8 | Devanagari (dev2) | `0930 094D 0915` | Ra + halant + Ka | `56:0:768:0:0 506:0:0:-221:0` | no |
| 9 | Bengali | `09B0 09CD` | Ra + halant alone (Bengali) | `51:0:596:0:0 70:0:0:-172:0` | no |
| 10 | Bengali | `09B0 09CD 0995` | Ra + halant + Ka (Bengali) | `25:0:807:0:0 132:0:0:-361:0` | no |
| 11 | Devanagari (dev2) | `0930 094D 0905` | Ra + halant + independent A | `5:0:764:0:0 506:0:0:0:0` | no |
| 12 | Bengali | `09B0 09CD 0985` | Ra + halant + independent A (Bengali) | `13:0:893:0:0 132:0:0:-137:0` | no |

**Rule observed for S5-1:**

- **An avagraha takes no vowel sign** in Devanagari, Gujarati, Bengali or Odia: every vowel sign after it gets a **circle inserted after the avagraha** (rows 1–7, 10–12). The sign then behaves as it would on a bare circle: a pre-base sign or pre-base part goes in front of the circle, never in front of the avagraha (1, 6, 10), and where checked, marks sit at the bare-circle offsets (2, 7, 11).
- With H4, an avagraha is a base for nasal and similar signs, but not for vowel signs.
- **U+09FC is different:** vowel signs follow it with **no circle** (8, 9), but they aren't attached to it (the u at 0, 0).
- **Ra + halant before an avagraha or 09FC makes no reph** (13, 14): Ra + halant stays as on its own, and the avagraha or 09FC starts a new cluster. An independent vowel after Ra + halant **does** take the reph (controls 11, 12), so avagraha and 09FC aren't treated like independent vowels here.

## S5-2. Which vowel signs may follow the Gujarati shadda, the Gurmukhi adak bindi and tippi

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Gujarati | `0A95 0AFB 0ABE` | `21:0:511:0:0 90:0:0:0:0 57:0:265:0:0` | no |
| 2 | Gujarati | `0A95 0AFB 0ABF` | `653:0:265:0:0 21:0:511:0:0 90:0:0:0:0` | no |
| 3 | Gujarati | `0A95 0AFB 0AC7` | `21:0:511:0:0 90:0:0:0:0 65:0:0:-22:0` | no |
| 4 | Gujarati | `0A95 0AFB 0AC9` | `21:0:511:0:0 90:0:0:0:0 67:0:265:0:0` | no |
| 5 | Gujarati | `0A95 0AFB 0ACC` | `21:0:511:0:0 90:0:0:0:0 69:0:265:0:0` | no |
| 6 | Gurmukhi | `0A15 0A01 0A3E` | `17:0:622:0:0 4:0:0:-20:0 278:0:566:0:0 51:0:235:0:0` | **yes**, glyph position 3 |
| 7 | Gurmukhi | `0A15 0A01 0A3F` | `17:0:622:0:0 4:0:0:-20:0 52:0:259:0:0 278:0:566:0:0` | **yes**, glyph position 4 |
| 8 | Gurmukhi | `0A15 0A01 0A41` | `17:0:622:0:0 4:0:0:-20:0 278:0:566:0:0 54:0:0:22:0` | **yes**, glyph position 3 |
| 9 | Gurmukhi | `0A15 0A01 0A47` | `17:0:622:0:0 4:0:0:-20:0 278:0:566:0:0 56:0:0:-154:0` | **yes**, glyph position 3 |
| 10 | Gurmukhi | `0A15 0A01 0A4C` | `17:0:622:0:0 4:0:0:-20:0 278:0:566:0:0 59:0:0:-154:0` | **yes**, glyph position 3 |
| 11 | Gurmukhi | `0A15 0A70 0A3E` | `17:0:622:0:0 77:0:0:-20:0 278:0:566:0:0 51:0:235:0:0` | **yes**, glyph position 3 |
| 12 | Gurmukhi | `0A15 0A70 0A41` | `17:0:622:0:0 77:0:0:-20:0 278:0:566:0:0 54:0:0:22:0` | **yes**, glyph position 3 |
| 13 | Gurmukhi | `0A15 0A70 0A47` | `17:0:622:0:0 77:0:0:-20:0 278:0:566:0:0 56:0:0:-154:0` | **yes**, glyph position 3 |
| 14 | Gurmukhi | `0A15 0A70 0A4C` | `17:0:622:0:0 77:0:0:-20:0 278:0:566:0:0 59:0:0:-154:0` | **yes**, glyph position 3 |
| 15 | Gurmukhi | `0A15 0A75 0A47` | `17:0:622:0:0 82:0:0:36:0 56:0:0:-20:0` | no |

- **S5-2.1** `0A95 0AFB 0ABE`. No circle. Ka, shadda (90), aa.
  - *Per-character:* 21 `kagujr` ← 0A95; 90 `uni0AFB` ← 0AFB; 57 `aavowelsigngujr` ← 0ABE
- **S5-2.2** `0A95 0AFB 0ABF`. No circle. The pre-base i (653) moves **in front of Ka**; the shadda stays on Ka.
  - *Per-character:* 653 `ivowelsign1gujr` ← 0ABF; 21 `kagujr` ← 0A95; 90 `uni0AFB` ← 0AFB
- **S5-2.3** `0A95 0AFB 0AC7`. No circle. Ka, shadda, e (x −22).
  - *Per-character:* 21 `kagujr` ← 0A95; 90 `uni0AFB` ← 0AFB; 65 `evowelsigngujr` ← 0AC7
- **S5-2.4** `0A95 0AFB 0AC9`. No circle. Ka, shadda, candra o.
  - *Per-character:* 21 `kagujr` ← 0A95; 90 `uni0AFB` ← 0AFB; 67 `ocandravowelsigngujr` ← 0AC9
- **S5-2.5** `0A95 0AFB 0ACC`. No circle. Ka, shadda, au.
  - *Per-character:* 21 `kagujr` ← 0A95; 90 `uni0AFB` ← 0AFB; 69 `auvowelsigngujr` ← 0ACC
- **S5-2.6** `0A15 0A01 0A3E`. **Circle inserted** after the adak bindi: Ka, adak bindi (x −20), circle, aa. The circle and aa form cluster 2 per character.
  - *Per-character:* 17 `kaguru` ← 0A15; 4 `adakbindiguru` ← 0A01; 278 `uni25CC` ← (inserted dotted circle); 51 `aamatraguru` ← 0A3E
- **S5-2.7** `0A15 0A01 0A3F`. **Circle inserted.** Ka, adak bindi, then the i **in front of the circle**, then the circle (the circle is last).
  - *Per-character:* 17 `kaguru` ← 0A15; 4 `adakbindiguru` ← 0A01; 52 `imatraguru` ← 0A3F; 278 `uni25CC` ← (inserted dotted circle)
- **S5-2.8** `0A15 0A01 0A41`. **Circle inserted**; the u sits on the circle at x +22 (as in H5 6).
  - *Per-character:* 17 `kaguru` ← 0A15; 4 `adakbindiguru` ← 0A01; 278 `uni25CC` ← (inserted dotted circle); 54 `umatraguru` ← 0A41
- **S5-2.9** `0A15 0A01 0A47`. **Circle inserted**; the ee sits on the circle at x −154.
  - *Per-character:* 17 `kaguru` ← 0A15; 4 `adakbindiguru` ← 0A01; 278 `uni25CC` ← (inserted dotted circle); 56 `eematraguru` ← 0A47
- **S5-2.10** `0A15 0A01 0A4C`. **Circle inserted**; the au sits on the circle at x −154.
  - *Per-character:* 17 `kaguru` ← 0A15; 4 `adakbindiguru` ← 0A01; 278 `uni25CC` ← (inserted dotted circle); 59 `aumatraguru` ← 0A4C
- **S5-2.11** `0A15 0A70 0A3E`. **Circle inserted** after the tippi (77, x −20); aa after the circle.
  - *Per-character:* 17 `kaguru` ← 0A15; 77 `tippiguru` ← 0A70; 278 `uni25CC` ← (inserted dotted circle); 51 `aamatraguru` ← 0A3E
- **S5-2.12** `0A15 0A70 0A41`. **Circle inserted**; u on the circle at x +22.
  - *Per-character:* 17 `kaguru` ← 0A15; 77 `tippiguru` ← 0A70; 278 `uni25CC` ← (inserted dotted circle); 54 `umatraguru` ← 0A41
- **S5-2.13** `0A15 0A70 0A47`. **Circle inserted**; ee on the circle at x −154.
  - *Per-character:* 17 `kaguru` ← 0A15; 77 `tippiguru` ← 0A70; 278 `uni25CC` ← (inserted dotted circle); 56 `eematraguru` ← 0A47
- **S5-2.14** `0A15 0A70 0A4C`. **Circle inserted**; au on the circle at x −154.
  - *Per-character:* 17 `kaguru` ← 0A15; 77 `tippiguru` ← 0A70; 278 `uni25CC` ← (inserted dotted circle); 59 `aumatraguru` ← 0A4C
- **S5-2.15** `0A15 0A75 0A47`. **No circle.** Ka, yakash (82, x +36), ee at x −20, the same as ee on a bare Ka (control 14), so the ee stays on Ka.
  - *Per-character:* 17 `kaguru` ← 0A15; 82 `yakashguru` ← 0A75; 56 `eematraguru` ← 0A47

**Controls for S5-2:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Gurmukhi | `0A15 0A01 0A40` | adak bindi + ii (H5 5 shape) | `17:0:622:0:0 4:0:0:-20:0 53:0:259:0:0` | no |
| 2 | Gurmukhi | `0A15 0A70 0A40` | tippi + ii (H5 7) | `17:0:622:0:0 77:0:0:-20:0 53:0:259:0:0` | no |
| 3 | Gurmukhi | `0A15 0A01 0A42` | adak bindi + uu | `17:0:622:0:0 4:0:0:-20:0 278:0:566:0:0 55:0:0:22:0` | **yes**, glyph position 3 |
| 4 | Gurmukhi | `0A15 0A01 0A48` | adak bindi + ai | `17:0:622:0:0 4:0:0:-20:0 278:0:566:0:0 57:0:0:-154:0` | **yes**, glyph position 3 |
| 5 | Gurmukhi | `0A15 0A01 0A4B` | adak bindi + oo | `17:0:622:0:0 4:0:0:-20:0 278:0:566:0:0 58:0:0:-154:0` | **yes**, glyph position 3 |
| 6 | Gurmukhi | `0A15 0A70 0A3F` | tippi + i | `17:0:622:0:0 77:0:0:-20:0 52:0:259:0:0 278:0:566:0:0` | **yes**, glyph position 4 |
| 7 | Gurmukhi | `0A15 0A70 0A42` | tippi + uu | `17:0:622:0:0 77:0:0:-20:0 278:0:566:0:0 55:0:0:22:0` | **yes**, glyph position 3 |
| 8 | Gurmukhi | `0A15 0A70 0A48` | tippi + ai | `17:0:622:0:0 77:0:0:-20:0 278:0:566:0:0 57:0:0:-154:0` | **yes**, glyph position 3 |
| 9 | Gurmukhi | `0A15 0A70 0A4B` | tippi + oo | `17:0:622:0:0 77:0:0:-20:0 278:0:566:0:0 58:0:0:-154:0` | **yes**, glyph position 3 |
| 10 | Gurmukhi | `0A15 0A75 0A3E` | yakash + aa | `17:0:622:0:0 82:0:0:36:0 51:0:235:0:0` | no |
| 11 | Gurmukhi | `0A15 0A75 0A3F` | yakash + i | `52:0:259:0:0 17:0:622:0:0 82:0:0:36:0` | no |
| 12 | Gurmukhi | `0A15 0A75 0A41` | yakash + u | `17:0:622:0:0 124:0:0:0:0` | no |
| 13 | Gurmukhi | `0A15 0A75 0A4C` | yakash + au | `17:0:622:0:0 82:0:0:36:0 59:0:0:-20:0` | no |
| 14 | Gurmukhi | `0A15 0A47` | Ka + ee, no modifier | `17:0:622:0:0 56:0:0:-20:0` | no |
| 15 | Gujarati | `0A95 0AFB 0AC0` | shadda + ii | `21:0:511:0:0 90:0:0:0:0 59:0:265:0:0` | no |
| 16 | Gujarati | `0A95 0AFB 0AC2` | shadda + uu | `21:0:511:0:0 90:0:0:0:0 61:0:0:-57:0` | no |
| 17 | Gujarati | `0A95 0AFB 0AC3` | shadda + vocalic r | `21:0:511:0:0 90:0:0:0:0 62:0:0:-58:0` | no |
| 18 | Gujarati | `0A95 0AFB 0ACB` | shadda + o | `21:0:511:0:0 90:0:0:0:0 68:0:265:0:0` | no |
| 19 | Gujarati | `0A95 0AFB 0AC4` | shadda + vocalic rr | `21:0:511:0:0 90:0:0:0:0 63:0:0:-58:0` | no |
| 20 | Gujarati | `0A95 0AFB 0AC5` | shadda + candra e | `21:0:511:0:0 90:0:0:0:0 64:0:0:-22:0` | no |
| 21 | Gujarati | `0A95 0AFB 0AE3` | shadda + vocalic ll | `21:0:511:0:0 90:0:0:0:0 75:0:0:0:0` | no |
| 22 | Gurmukhi | `0A15 0A75 0A42` | yakash + uu | `17:0:622:0:0 129:0:0:0:0` | no |
| 23 | Gurmukhi | `0A15 0A75 0A48` | yakash + ai | `17:0:622:0:0 82:0:0:36:0 57:0:0:-20:0` | no |
| 24 | Gurmukhi | `0A15 0A75 0A4B` | yakash + oo | `17:0:622:0:0 82:0:0:36:0 58:0:0:-20:0` | no |

**Rule observed for S5-2:**

- **Gujarati shadda (0AFB): no circle for any vowel sign.** That covers all 15 tested, which is every Gujarati dependent vowel sign: 0ABE–0AC5, 0AC7–0AC9, 0ACB, 0ACC, 0AE2, 0AE3 (rows 1–5, controls 15–21 and H5). A pre-base i moves in front of the consonant (2).
- **Gurmukhi adak bindi (0A01) and tippi (0A70): a circle for every vowel sign except ii (0A40).** aa, i, u, uu, ee, ai, oo and au all get a circle (rows 6–14, controls 3–9); ii gets none (controls 1, 2, as in H5). The circle goes after the modifier, a pre-base i goes in front of the circle, and marks sit at their bare-circle offsets.
- **Gurmukhi yakash (0A75): no circle for any vowel sign.** That covers all nine tested (row 15, controls 10–13 and 22–24, and H6 2). With u and uu, the yakash and the sign become one glyph (124 `yakashuguru`, 129 `yakashuuguru`), and a pre-base i moves in front of Ka (control 11).

## S5-3. A pre-base vowel sign after consonant + halant + ZWJ + consonant

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Odia | `0B15 0B4D 200D 0B15 0B47` | `69:0:534:0:0 871:0:752:0:0 77:0:0:-280:0 3:0:0:0:0 871:0:752:0:0` | no |
| 2 | Odia | `0B1E 0B4D 200D 0B15 0B47` | `69:0:534:0:0 29:0:738:0:0 77:0:0:-358:0 3:0:0:0:0 871:0:752:0:0` | no |
| 3 | Odia | `0B5C 0B4D 200D 0B25 0B4B` | `69:0:534:0:0 888:0:734:0:0 77:0:0:-421:0 3:0:0:0:0 36:0:690:0:0 59:0:201:0:0` | no |
| 4 | Bengali | `0995 09CD 200D 0995 09BF` | `60:0:266:0:0 238:0:789:0:0 319:0:0:-385:0 7:0:0:0:0 299:0:0:-672:76 321:0:0:-355:49` | no |
| 5 | Bengali | `0995 09CD 200D 0995 09C7` | `398:0:361:0:0 238:0:789:0:0 319:0:0:-385:0 7:0:0:0:0 299:0:0:-672:76 321:0:0:-355:49` | no |
| 6 | Gujarati | `0AAD 0ACD 200D 0A98 0ABF` | `421:0:265:0:0 156:0:619:0:0 3:0:0:0:0 24:0:620:0:0` | no |
| 7 | Devanagari (dev2) | `0915 094D 200D 0915 093F` | `555:0:259:0:0 232:0:545:0:0 3:0:0:0:0 56:0:768:0:0` | no |

- **S5-3.1** `0B15 0B4D 200D 0B15 0B47`. No circle. The **e (69) goes in front of the whole cluster**, before the first Ka; then Ka (871), visible halant (x −280), ZWJ, Ka. At level 0 **everything is cluster 0**. Without the e, the second Ka is cluster 3 (control 1). Without the ZWJ, Ka + H + Ka is the conjunct `kakaoriya` (251), again with the e in front (control 2).
  - *Per-character:* 69 `uni0B47` ← 0B47; 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200D; 871 `uni0B15.BRACKET.varAlt01` ← 0B15
- **S5-3.2** `0B1E 0B4D 200D 0B15 0B47`. No circle. The e goes in front of the whole cluster: e, Nya, visible halant (x −358), ZWJ, Ka. All cluster 0.
  - *Per-character:* 69 `uni0B47` ← 0B47; 29 `uni0B1E` ← 0B1E; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200D; 871 `uni0B15.BRACKET.varAlt01` ← 0B15
- **S5-3.3** `0B5C 0B4D 200D 0B25 0B4B`. No circle. The two-part o splits: **e-part (69) in front of the whole cluster**, then Rra (`.alt` variant 888), visible halant (x −421), ZWJ, Tha, and the **aa-part (59) last**. All cluster 0.
  - *Per-character:* 69 `uni0B47` ← 0B4B; 888 `uni0B5C.alt.BRACKET.varAlt01` ← 0B5C; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200D; 36 `uni0B25` ← 0B25; 59 `uni0B3E` ← 0B4B
- **S5-3.4** `0995 09CD 200D 0995 09BF`. No circle. The i (60) goes **in front of the whole cluster**. Ka + halant is two glyphs, 238 `uni09AC09CD.half2` + 319 `uni0995.arm1`, with **no separate halant glyph**; ZWJ; the second Ka is 299 + 321. All cluster 0. Without the ZWJ (control 5) the consonant glyphs are the same, so the ZWJ changes nothing here. The visible halant of H1 10 only appears when the consonant after the ZWJ is Ra (control 6).
  - *Per-character:* 60 `uni09BF` ← 09BF; 238 `uni09AC09CD.half2` ← 0995+09CD; 319 `uni0995.arm1` ← 0995+09CD; 7 `space` ← 200D; 299 `baphalabeng.alt4` ← 0995; 321 `uni0995.part` ← 0995
- **S5-3.5** `0995 09CD 200D 0995 09C7`. No circle. The e-matra (398 `uni09C7.init`) goes in front of the whole cluster; the rest is as in row 4.
  - *Per-character:* 398 `uni09C7.init` ← 09C7; 238 `uni09AC09CD.half2` ← 0995+09CD; 319 `uni0995.arm1` ← 0995+09CD; 7 `space` ← 200D; 299 `baphalabeng.alt4` ← 0995; 321 `uni0995.part` ← 0995
- **S5-3.6** `0AAD 0ACD 200D 0A98 0ABF`. No circle. The i (421) goes **in front of the whole cluster**, then Bha's half form 156 `bhaprehalfgujr`, ZWJ, Gha. All cluster 0. **Note:** this Gujarati font does have a half Bha; its GSUB makes `bhaprehalfgujr` in `half`. The no-half-form Bha in statement 3's G8 4 was the **Bengali** Bha (09AD). Without the ZWJ (control 9), the glyphs and positions are the same.
  - *Per-character:* 421 `ivowelsigndefaultgujr` ← 0ABF; 156 `bhaprehalfgujr` ← 0AAD+0ACD; 3 `space` ← 200D; 24 `ghagujr` ← 0A98
- **S5-3.7** `0915 094D 200D 0915 093F`. No circle. The i (555 `uni093F.14`) goes in front of the whole cluster; half Ka, ZWJ, Ka. All cluster 0. Without the ZWJ (control 10), the glyphs are the same.
  - *Per-character:* 555 `uni093F.14` ← 093F; 232 `uni0915094D` ← 0915+094D; 3 `space` ← 200D; 56 `uni0915` ← 0915

**Controls for S5-3:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Odia | `0B15 0B4D 200D 0B15` | row 1 without the e | `871:0:752:0:0 77:0:0:-280:0 3:0:0:0:0 871:3:752:0:0` | no |
| 2 | Odia | `0B15 0B4D 0B15 0B47` | row 1 without the ZWJ | `69:0:534:0:0 251:0:712:0:0` | no |
| 3 | Odia | `0B15 0B47` | Ka + e alone | `69:0:534:0:0 871:0:752:0:0` | no |
| 4 | Bengali | `0995 09CD 200D 0995` | row 4 without the i | `238:0:789:0:0 319:0:0:-385:0 7:0:0:0:0 299:3:0:-672:76 321:3:0:-355:49` | no |
| 5 | Bengali | `0995 09CD 0995` | row 4 without the ZWJ or the i | `238:0:789:0:0 319:0:0:-385:0 299:2:0:-672:76 321:2:0:-355:49` | no |
| 6 | Bengali | `0995 09CD 200D 09B0` | Ka + halant + ZWJ + Ra (H1 10) | `25:0:807:0:0 70:0:0:-393:0 7:0:0:0:0 51:3:596:0:0` | no |
| 7 | Gujarati | `0AAD 0ACD 200D 0A98` | row 6 without the i | `156:0:619:0:0 3:0:0:0:0 24:3:620:0:0` | no |
| 8 | Gujarati | `0AAD 0ACD 0A98` | row 6 without the ZWJ or the i | `156:0:619:0:0 24:2:620:0:0` | no |
| 9 | Gujarati | `0AAD 0ACD 0A98 0ABF` | row 6 without the ZWJ | `421:0:265:0:0 156:0:619:0:0 24:0:620:0:0` | no |
| 10 | Devanagari (dev2) | `0915 094D 0915 093F` | row 7 without the ZWJ | `555:0:259:0:0 232:0:545:0:0 56:0:768:0:0` | no |

**Rule observed for S5-3:**

- **A pre-base vowel sign goes in front of the whole cluster**, before the first consonant, in every script tested (1–7). The ZWJ doesn't make the consonant after it a separate target for the pre-base sign. A two-part sign splits the same way: the pre-part in front of everything, the post-part at the end (3).
- At level 0 **the whole input becomes cluster 0**. Without the vowel sign, the consonant after the ZWJ is a separate cluster 3 (S5-3 controls 1, 4, 7), so it's the reordering that merges the clusters.
- The ZWJ doesn't change the consonant glyphs in Bengali Ka + Ka (4, 5), Gujarati Bha + Gha (6) or Devanagari Ka + Ka (7). In Odia, without the ZWJ the two Kas form a conjunct (control 2).

## S5-4. Gujarati Ra + halant + consonant + halant + consonant

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Gujarati | `0AB0 0ACD 0A95 0ACD 0A95` | `361:0:893:0:0 702:0:0:-122:0` | no |
| 2 | Gujarati | `0AB0 0ACD 0A95 0ACD 0A95 0AC1` | `361:0:893:0:0 60:0:0:-57:0 702:0:0:-122:0` | no |
| 3 | Gujarati | `0AB0 0ACD 0A99 0ACD 0AB9 0AC4` | `137:0:490:0:0 702:0:0:-97:0 54:4:633:0:0 63:4:0:-97:0` | no |
| 4 | Gujarati | `0AB0 0ACD 0AA6 0ACD 0AA4 0AC2` | `150:0:467:0:0 702:0:0:-108:0 485:4:572:0:0 61:4:0:0:0` | no |
| 5 | Gujarati | `0AB0 0ACD 0AB0 0ACD 0A9C 0AC1` | `159:0:445:0:0 702:0:0:-101:0 28:4:822:0:0 60:4:0:-92:0` | no |
| 6 | Gujarati | `0AB0 0ACD 0AA0 0ACD 0A9A 0AFC` | `144:0:517:0:0 702:0:0:-115:0 26:4:660:0:0 91:4:0:0:0` | no |
| 7 | Gujarati | `0AB0 0ACD 0AB8 0ACD 0AA4` | `165:0:529:0:0 36:0:572:0:0 131:0:0:0:0` | no |

- **S5-4.1** `0AB0 0ACD 0A95 0ACD 0A95`. One cluster. Ka + H + Ka is one ligature (361 `kakagujr`), and the reph (702 `rephleftgujr`, x −122) comes after it.
  - *Per-character:* 361 `kakagujr` ← 0A95+0ACD+0A95; 702 `rephleftgujr` ← 0AB0+0ACD
- **S5-4.2** `0AB0 0ACD 0A95 0ACD 0A95 0AC1`. One cluster. Ligature, then u (x −57), then the reph: the reph goes after the vowel sign.
  - *Per-character:* 361 `kakagujr` ← 0A95+0ACD+0A95; 60 `uvowelsigngujr` ← 0AC1; 702 `rephleftgujr` ← 0AB0+0ACD
- **S5-4.3** `0AB0 0ACD 0A99 0ACD 0AB9 0AC4`. **Two clusters.** Nga's halant form (137) + reph (702, x −97) in cluster 0, then Ha + vocalic rr (x −97) in **cluster 4**. The reph is placed **right after Nga's halant form, in front of Ha**.
  - *Per-character:* 137 `ngaprehalfgujr` ← 0A99+0ACD; 702 `rephleftgujr` ← 0AB0+0ACD; 54 `hagujr` ← 0AB9; 63 `rrvocalicvowelsigngujr` ← 0AC4
- **S5-4.4** `0AB0 0ACD 0AA6 0ACD 0AA4 0AC2`. **Two clusters.** Da's halant form (150) + reph (x −108) in cluster 0; Ta (stem form 485) + uu in cluster 4.
  - *Per-character:* 150 `daprehalfgujr` ← 0AA6+0ACD; 702 `rephleftgujr` ← 0AB0+0ACD; 485 `tastemgujr` ← 0AA4; 61 `uuvowelsigngujr` ← 0AC2
- **S5-4.5** `0AB0 0ACD 0AB0 0ACD 0A9C 0AC1`. **Two clusters.** Ra's halant form (159 `raprehalfgujr`) + reph (x −101) in cluster 0; Ja + u (x −92) in cluster 4. The reph is the **first** Ra.
  - *Per-character:* 159 `raprehalfgujr` ← 0AB0+0ACD; 702 `rephleftgujr` ← 0AB0+0ACD; 28 `jagujr` ← 0A9C; 60 `uvowelsigngujr` ← 0AC1
- **S5-4.6** `0AB0 0ACD 0AA0 0ACD 0A9A 0AFC`. **Two clusters.** Ttha's halant form (144) + reph (x −115) in cluster 0; Ca + maddah (0AFC) in cluster 4.
  - *Per-character:* 144 `tthaprehalfgujr` ← 0AA0+0ACD; 702 `rephleftgujr` ← 0AB0+0ACD; 26 `cagujr` ← 0A9A; 91 `uni0AFC` ← 0AFC
- **S5-4.7** `0AB0 0ACD 0AB8 0ACD 0AA4`. **One cluster.** Half Sa (165), Ta, then the reph (131 `rephgujr`, x 0) **after Ta**.
  - *Per-character:* 165 `saprehalfgujr` ← 0AB8+0ACD; 36 `tagujr` ← 0AA4; 131 `rephgujr` ← 0AB0+0ACD

**Controls for S5-4:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Gujarati | `0AB0 0ACD 0A99 0ACD 0AB9` | row 3 without the sign | `137:0:490:0:0 702:0:0:-97:0 54:4:633:0:0` | no |
| 2 | Gujarati | `0AB0 0ACD 0AA6 0ACD 0AA4` | row 4 without the sign | `150:0:467:0:0 702:0:0:-108:0 36:4:572:0:0` | no |
| 3 | Gujarati | `0AB0 0ACD 0AB0 0ACD 0A9C` | row 5 without the sign | `159:0:445:0:0 702:0:0:-101:0 28:4:822:0:0` | no |
| 4 | Gujarati | `0AB0 0ACD 0AA0 0ACD 0A9A` | row 6 without the sign | `144:0:517:0:0 702:0:0:-115:0 26:4:660:0:0` | no |
| 5 | Gujarati | `0AB0 0ACD 0AB8 0ACD 0AA4 0AC1` | row 7 + u | `165:0:529:0:0 485:0:572:0:0 60:0:0:0:0 131:0:0:0:0` | no |
| 6 | Gujarati | `0A99 0ACD 0AB9 0AC4` | row 3 without the Ra | `137:0:490:0:0 54:2:633:0:0 63:2:0:-97:0` | no |
| 7 | Gujarati | `0AB0 0ACD 0A99 0ACD 0AB9 0A82` | row 3 with anusvara instead | `137:0:490:0:0 702:0:0:-97:0 54:4:633:0:0 701:4:0:-111:0` | no |
| 8 | Gujarati | `0AB0 0ACD 0A95 0ACD 0AB7` | Ra H Ka H Ssa | `129:0:717:0:0 131:0:0:0:0` | no |
| 9 | Gujarati | `0AB0 0ACD 0AA6 0ACD 0AA4 0ABF` | Ra H Da H Ta + pre-base i | `150:0:467:0:0 702:0:0:-108:0 655:4:265:0:0 36:4:572:0:0` | no |
| 10 | Gujarati | `0AB0 0ACD 0AB8 0ACD 0AA4 0ABF` | Ra H Sa H Ta + pre-base i | `421:0:265:0:0 165:0:529:0:0 36:0:572:0:0 131:0:0:0:0` | no |
| 11 | Gujarati | `0AB0 0ACD 0A99 0ACD 0AB9 0ABF` | Ra H Nga H Ha + pre-base i | `137:0:490:0:0 702:0:0:-97:0 654:4:265:0:0 54:4:633:0:0` | no |
| 12 | Gujarati | `0AB0 0ACD 0AB0 0ACD 0A9C 0ABF` | Ra H Ra H Ja + pre-base i | `159:0:445:0:0 702:0:0:-101:0 657:4:265:0:0 28:4:822:0:0` | no |
| 13 | Gujarati | `0AA6 0ACD 0AA4 0ABF` | Da H Ta + i, no Ra | `150:0:467:0:0 655:2:265:0:0 36:2:572:0:0` | no |
| 14 | Gujarati | `0AB8 0ACD 0AA4 0ABF` | Sa H Ta + i, no Ra | `421:0:265:0:0 165:0:529:0:0 36:0:572:0:0` | no |
| 15 | Gujarati | `0A99 0ACD 0AB9 0ABF` | Nga H Ha + i, no Ra | `137:0:490:0:0 654:2:265:0:0 54:2:633:0:0` | no |
| 16 | Gujarati | `0AB0 0ACD 0AA1 0ACD 0AA4` | Ra H Dda H Ta | `145:0:481:0:0 702:0:0:-88:0 36:4:572:0:0` | no |
| 17 | Gujarati | `0AB0 0ACD 0AA2 0ACD 0AA4` | Ra H Ddha H Ta | `146:0:516:0:0 702:0:0:-128:0 36:4:572:0:0` | no |

**Sweep:** `0AB0 0ACD X 0ACD 0AA4` (Ra H X H Ta) for every X below, with where the reph goes and which GSUB feature in the Gujarati font makes X's halant glyph:

| X | Output | Reph placed | X + halant glyph made by |
|---|---|---|---|
| Ka | `133:0:511:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Ga | `135:0:410:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Nga | `137:0:490:0:0 702:0:0:-97:0 36:4:572:0:0` | **before** Ta (after X's halant form) | `haln` |
| Ca | `138:0:469:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Ja | `140:0:811:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Tta | `143:0:451:0:0 702:0:0:-81:0 36:4:572:0:0` | **before** Ta (after X's halant form) | `haln` |
| Ttha | `144:0:517:0:0 702:0:0:-115:0 36:4:572:0:0` | **before** Ta (after X's halant form) | `haln` |
| Dda | `145:0:481:0:0 702:0:0:-88:0 36:4:572:0:0` | **before** Ta (after X's halant form) | `haln` |
| Ddha | `146:0:516:0:0 702:0:0:-128:0 36:4:572:0:0` | **before** Ta (after X's halant form) | `haln` |
| Nna | `147:0:585:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Ta | `390:0:669:0:0 131:0:0:0:0` | after Ta | `half` (here Ta + H + Ta is one ligature, `tatagujr`) |
| Da | `150:0:467:0:0 702:0:0:-108:0 36:4:572:0:0` | **before** Ta (after X's halant form) | `haln` |
| Na | `152:0:352:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Pa | `153:0:388:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Ba | `155:0:549:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Ma | `157:0:405:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Ya | `158:0:414:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Ra | `159:0:445:0:0 702:0:0:-101:0 36:4:572:0:0` | **before** Ta (after X's halant form) | `haln` |
| La | `160:0:463:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Va | `162:0:413:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Sha | `163:0:436:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Ssa | `164:0:429:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Sa | `165:0:529:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |
| Ha | `166:0:451:0:0 36:0:572:0:0 131:0:0:0:0` | after Ta | `half` |

**Rule observed for S5-4:**

- **It depends on whether the font gives the consonant before the last halant a `half` form.** This is read from the Gujarati font's own GSUB (table below).
  - **No `half` form** (the halant glyph comes from `haln`): Nga, Tta, Ttha, Dda, Ddha, Da and Ra. **The syllable ends after that halant.** The reph is placed **right after that consonant's halant form**, in front of the last consonant (3–6, controls 1–4, 16, 17). The last consonant starts a new syllable with its own signs; a pre-base i goes **in front of the last consonant only** (controls 9, 11, 12). The same split happens **without any Ra** (controls 6, 13, 15), so it doesn't come from the reph. The final sign plays no part (controls 1–4).
  - **A `half` form** (all the other consonants in the sweep), or **a ligature** of the pair (Ka+Ka, Ta+Ta, Ka+Ssa): one syllable. The reph goes after the last consonant and its vowel signs (1, 2, 7, controls 5, 8), and a pre-base i goes in front of the whole cluster (controls 10, 14).
- **The reph is always the first Ra** (5, control 12), as in F1.

## S5-5. Old tags: the reph after an explicit halant

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | OldTags (deva) | `0930 094D 0919 094D 0928 0941` | `60:0:637:0:0 103:0:0:-226:-10 506:0:0:-102:0 75:4:555:0:0 34:4:0:0:0` | no |
| 2 | OldTags (deva) | `0930 094D 091F 094D 092D 093E` | `66:0:504:0:0 103:0:0:-76:-10 506:0:0:-15:0 79:4:703:0:0 31:4:259:0:0` | no |
| 3 | OldTags (deva) | `0930 094D 0919 094D 0928` | `60:0:637:0:0 103:0:0:-226:-10 506:0:0:-102:0 75:4:555:0:0` | no |
| 4 | OldTags (deva) | `0930 094D 0937 094D 0924` | `255:0:341:0:0 71:0:570:0:0 506:0:0:0:0` | no |
| 5 | Devanagari (dev2) | `0930 094D 0919 094D 0928 0941` | `60:0:637:0:0 103:0:0:-226:-10 506:0:0:-102:0 75:4:555:0:0 34:4:0:0:0` | no |
| 6 | Devanagari (dev2) | `0930 094D 0937 094D 0924` | `255:0:341:0:0 71:0:570:0:0 506:0:0:0:0` | no |

- **S5-5.1** `0930 094D 0919 094D 0928 0941`. **Two clusters.** Nga (60), **visible halant** (−226, −10), **reph (506, x −102) right after the halant**, all cluster 0; then Na + u in **cluster 4**.
  - *Per-character:* 60 `uni0919` ← 0919; 103 `uni094D` ← 094D; 506 `uni0930094D` ← 0930+094D; 75 `uni0928` ← 0928; 34 `uni0941` ← 0941
- **S5-5.2** `0930 094D 091F 094D 092D 093E`. **Two clusters.** Tta (66), visible halant (−76, −10), reph (x −15) after the halant, cluster 0; Bha + aa in cluster 4.
  - *Per-character:* 66 `uni091F` ← 091F; 103 `uni094D` ← 094D; 506 `uni0930094D` ← 0930+094D; 79 `uni092D` ← 092D; 31 `uni093E` ← 093E
- **S5-5.3** `0930 094D 0919 094D 0928`. **Two clusters**, as in row 1 without the u: Nga, visible halant, reph, then Na in cluster 4.
  - *Per-character:* 60 `uni0919` ← 0919; 103 `uni094D` ← 094D; 506 `uni0930094D` ← 0930+094D; 75 `uni0928` ← 0928
- **S5-5.4** `0930 094D 0937 094D 0924`. **One cluster.** Half Ssa (255), Ta, then the reph (506, x 0) **after Ta**.
  - *Per-character:* 255 `uni0937094D` ← 0937+094D; 71 `uni0924` ← 0924; 506 `uni0930094D` ← 0930+094D
- **S5-5.5** `0930 094D 0919 094D 0928 0941`. **Identical to row 1, byte for byte.**
  - *Per-character:* 60 `uni0919` ← 0919; 103 `uni094D` ← 094D; 506 `uni0930094D` ← 0930+094D; 75 `uni0928` ← 0928; 34 `uni0941` ← 0941
- **S5-5.6** `0930 094D 0937 094D 0924`. **Identical to row 4, byte for byte.**
  - *Per-character:* 255 `uni0937094D` ← 0937+094D; 71 `uni0924` ← 0924; 506 `uni0930094D` ← 0930+094D

**Controls for S5-5:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | OldTags (deva) | `0919 094D 0928` | Nga H Na, no Ra | `60:0:637:0:0 103:0:0:-226:-10 75:2:555:0:0` | no |
| 2 | Devanagari (dev2) | `0919 094D 0928` | Nga H Na, no Ra | `60:0:637:0:0 103:0:0:-226:-10 75:2:555:0:0` | no |
| 3 | OldTags (deva) | `0930 094D 0919 094D` | Ra H Nga H, no last consonant | `60:0:637:0:0 103:0:0:-226:-10 506:0:0:-102:0` | no |
| 4 | OldTags (deva) | `0930 094D 0937 094D 0924 0941` | row 4 + u | `255:0:341:0:0 71:0:570:0:0 34:0:0:0:0 506:0:0:0:0` | no |
| 5 | OldTags (deva) | `0930 094D 091F 094D 092D` | row 2 without the aa | `66:0:504:0:0 103:0:0:-76:-10 506:0:0:-15:0 79:4:703:0:0` | no |
| 6 | Devanagari (dev2) | `0930 094D 091F 094D 092D 093E` | row 2 under dev2 | `66:0:504:0:0 103:0:0:-76:-10 506:0:0:-15:0 79:4:703:0:0 31:4:259:0:0` | no |
| 7 | OldTags (deva) | `0930 094D 0919 094D 0928 093F` | row 1 with a pre-base i | `60:0:637:0:0 103:0:0:-226:-10 506:0:0:-102:0 545:4:259:0:0 75:4:555:0:0` | no |
| 8 | Devanagari (dev2) | `0930 094D 0919 094D 0928 093F` | the same under dev2 | `60:0:637:0:0 103:0:0:-226:-10 506:0:0:-102:0 545:4:259:0:0 75:4:555:0:0` | no |
| 9 | OldTags (deva) | `0919 094D 0928 093F` | Nga H Na + i, no Ra | `60:0:637:0:0 103:0:0:-226:-10 545:2:259:0:0 75:2:555:0:0` | no |
| 10 | Devanagari (dev2) | `0919 094D 0928 093F` | the same under dev2 | `60:0:637:0:0 103:0:0:-226:-10 545:2:259:0:0 75:2:555:0:0` | no |
| 11 | OldTags (deva) | `0930 094D 0937 094D 0924 093F` | row 4 with a pre-base i | `598:0:259:0:0 255:0:341:0:0 71:0:570:0:0 785:0:0:0:0` | no |
| 12 | Devanagari (dev2) | `0930 094D 0937 094D 0924 093F` | the same under dev2 | `598:0:259:0:0 255:0:341:0:0 71:0:570:0:0 785:0:0:0:0` | no |
| 13 | OldTags (deva) | `0937 094D 0924 093F` | Ssa H Ta + i, no Ra | `553:0:259:0:0 255:0:341:0:0 71:0:570:0:0` | no |

**Which feature makes each consonant + halant glyph** (read from each font's GSUB):

| Consonant | dev2 (LiPi-Sans-Devanagari) | deva (LiPi-Sans-Devanagari-OldTags) |
|---|---|---|
| Nga | none (no glyph `uni0919094D` is made) | none (no glyph `uni0919094D` is made) |
| Tta | none (no glyph `uni091F094D` is made) | none (no glyph `uni091F094D` is made) |
| Ssa | `half` | `half` |
| Ka | `half` | `half` |
| Ta | `half` | `half` |
| Na | `half` | `half` |
| Bha | `half` | `half` |

**Rule observed for S5-5:**

- **deva and dev2 give identical output for every row and every control.** There's no old-tag difference with this font pair.
- It's the same rule as S5-4: **Nga and Tta have no `half` form in either Devanagari font** (table below), while Ssa, Ka, Ta, Na and Bha do.
  - **No half form:** the halant stays visible, the syllable ends there, and **the reph is placed right after that explicit halant** (1–3, 5). The last consonant starts a new syllable: its own cluster, with a pre-base i in front of it only (controls 7–10). Nga H Na splits the same way with no Ra (controls 1, 2, 9, 10).
  - **Half form:** one syllable, with the reph after the last consonant (4, 6, control 4). With a pre-base i (controls 11, 12), the i and the reph become one glyph (598 `uni093F0930094D.12`) in front of the cluster, with a zero-width `NullMark` (785) at the reph's old place.
- So in this font, the reph *does* end up after an explicit halant in both deva and dev2, but only because that halant ends the syllable the reph belongs to.

## Notes for the author chat

- **S5-3.6:** the question calls Gujarati Bha "no half form, G8 4", but G8 4 in statement 3 was the **Bengali** Bha (`09AD 09CD 200D 0998`). The Gujarati font has a half Bha (`bhaprehalfgujr`, from `half`).
- **S5-3.4:** before Ka, the Bengali Ka + halant has no visible halant glyph, with or without the ZWJ. The visible halant of H1 10 shows up only before Ra (and Ya, H1 11).
- **S5-4 and S5-5:** I read the split as "the consonant before the last halant has no `half` form in this font". It holds for every line here, both Devanagari fonts and the 24-consonant Gujarati sweep. It's an observation, not a confirmed rule for other fonts. I haven't tested whether a font with a half Nga or half Tta behaves differently, because there isn't one here.

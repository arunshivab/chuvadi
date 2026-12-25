# HarfBuzz black-box statement 14: what D-415 is still unsure of (P3-A9 to P3-A15, phase 3 author round 3)

**From:** the Phase B test chat (Bench), 14 December 2026. **For:** the D-415 author chat, via the coordinator (D-515). Bench sequence number **14**.
**Answers:** `phase3-blackbox-questions-author-3.md` (SHA-256 `f0251c0afd1d3b5ea6ca2bad326538927ee0dc3fc837dff458f2632a4bc25b8a`, checked).
**Method:** clean-room, behaviour only. Everything comes from shaping the fonts and switching single features off; feature names come from that switch-off test. No implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; the script set explicitly; **cluster level 0** for every output.
- **South fonts** from `d415-phase3-south-fonts.zip` (`a4eac339…50db0c2`), each WOFF2 unwrapped keeping its own `head` timestamp: Malayalam `648cfe11…` (sfnt `c2793d6e…`, `mlm2`), Malayalam OldTags `d55ad3f2…` (`mlym`), Tamil `2938de75…` (sfnt `f39226a1…`), Telugu `626f4847…` (sfnt `1c2c419c…`), Kannada `a0190229…` (sfnt `b97bd0b7…`). **North fonts** at the statement-7 hashes: Devanagari `2901c438…`, Gujarati `3a863a0c…`, Bengali `8903cf05…`, Odia `44719d51…`.
- **Malayalam rows were run with both fonts**, labelled `(mlm2)` and `(mlym)`. Question rows keep the file's numbers; controls are numbered in their own sequence.
- **Coverage:** every input character is mapped; no `.notdef`.
- **Per-character view:** a second shaping at the per-character cluster level, listing each glyph as `glyph-id name ← source characters`. Inserted circles are labelled as inserted.
- "Made by `x`" means that switching that one feature off removes the glyph. Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units.

## P3-A9. Signs after Kannada U+0CF3

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Kannada | `0C95 0CF3 0C81` | `23:0:574:0:0 101:0:312:0:0 5:0:0:-321:235` | no |
| 2 | Kannada | `0C95 0CF3 0C82` | `23:0:574:0:0 101:0:312:0:0 6:0:550:0:0` | no |
| 3 | Kannada | `0C95 0CF3 0C83` | `23:0:574:0:0 101:0:312:0:0 7:0:305:0:0` | no |
| 4 | Kannada | `0C95 0CF3 0CF3` | `23:0:574:0:0 101:0:312:0:0 101:0:312:0:0` | no |
| 5 | Kannada | `0C95 0C81 0CF3` | `23:0:574:0:0 5:0:0:-9:235 101:0:312:0:0` | no |
| 6 | Kannada | `0C95 0C83 0CF3` | `23:0:574:0:0 7:0:305:0:0 101:0:312:0:0` | no |
| 7 | Kannada | `0C95 0CF3 0CBC` | `23:0:574:0:0 101:0:312:0:0 655:0:561:0:0 58:0:0:0:0` | **yes**, glyph position 3 |
| 8 | Kannada | `0C95 0CF3 0CC1` | `23:0:574:0:0 101:0:312:0:0 655:0:561:0:0 63:0:364:0:0` | **yes**, glyph position 3 |
| 9 | Kannada | `0C95 0C82 0C83` | `23:0:574:0:0 6:0:550:0:0 7:0:305:0:0` | no |

- **P3-A9.1** `0C95 0CF3 0C81`. No circle. Ka, U+0CF3 (101 `anusvaraaboverightknda`), candrabindu at (−321, +235). One cluster.
  - *Per-character:* 23 `kaknda` ← 0C95; 101 `anusvaraaboverightknda` ← 0CF3; 5 `candrabinduknda` ← 0C81
- **P3-A9.2** `0C95 0CF3 0C82`. No circle. Ka, U+0CF3, anusvara.
  - *Per-character:* 23 `kaknda` ← 0C95; 101 `anusvaraaboverightknda` ← 0CF3; 6 `anusvaraknda` ← 0C82
- **P3-A9.3** `0C95 0CF3 0C83`. No circle. Ka, U+0CF3, visarga.
  - *Per-character:* 23 `kaknda` ← 0C95; 101 `anusvaraaboverightknda` ← 0CF3; 7 `visargaknda` ← 0C83
- **P3-A9.4** `0C95 0CF3 0CF3`. No circle. Ka, U+0CF3 twice.
  - *Per-character:* 23 `kaknda` ← 0C95; 101 `anusvaraaboverightknda` ← 0CF3; 101 `anusvaraaboverightknda` ← 0CF3
- **P3-A9.5** `0C95 0C81 0CF3`. No circle. Ka, candrabindu (−9, +235), U+0CF3: **U+0CF3 may follow a candrabindu.**
  - *Per-character:* 23 `kaknda` ← 0C95; 5 `candrabinduknda` ← 0C81; 101 `anusvaraaboverightknda` ← 0CF3
- **P3-A9.6** `0C95 0C83 0CF3`. No circle. Ka, visarga, U+0CF3: **U+0CF3 may follow a visarga.**
  - *Per-character:* 23 `kaknda` ← 0C95; 7 `visargaknda` ← 0C83; 101 `anusvaraaboverightknda` ← 0CF3
- **P3-A9.7** `0C95 0CF3 0CBC`. **Circle inserted** after U+0CF3, with the nukta on it.
  - *Per-character:* 23 `kaknda` ← 0C95; 101 `anusvaraaboverightknda` ← 0CF3; 655 `uni25CC` ← (inserted dotted circle); 58 `nuktaknda` ← 0CBC
- **P3-A9.8** `0C95 0CF3 0CC1`. **Circle inserted** after U+0CF3, with the u on it.
  - *Per-character:* 23 `kaknda` ← 0C95; 101 `anusvaraaboverightknda` ← 0CF3; 655 `uni25CC` ← (inserted dotted circle); 63 `uvowelsignknda` ← 0CC1
- **P3-A9.9** `0C95 0C82 0C83`. No circle. Ka, anusvara, visarga.
  - *Per-character:* 23 `kaknda` ← 0C95; 6 `anusvaraknda` ← 0C82; 7 `visargaknda` ← 0C83

**Controls for P3-A9:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Kannada | `0C95 0C82 0CF3` | anusvara + U+0CF3 | `23:0:574:0:0 6:0:550:0:0 101:0:312:0:0` | no |
| 2 | Kannada | `0C95 0C82 0CF3 0C81` | anusvara + U+0CF3 + candrabindu | `23:0:574:0:0 6:0:550:0:0 101:0:312:0:0 655:0:561:0:0 5:0:0:0:0` | **yes**, glyph position 4 |
| 3 | Kannada | `0C95 0C82 0C83 0C81` | anusvara + visarga + candrabindu | `23:0:574:0:0 6:0:550:0:0 7:0:305:0:0 655:0:561:0:0 5:0:0:0:0` | **yes**, glyph position 4 |
| 4 | Kannada | `0C95 0CF3 0C82 0C83` | U+0CF3 + anusvara + visarga | `23:0:574:0:0 101:0:312:0:0 6:0:550:0:0 655:0:561:0:0 7:0:305:0:0` | **yes**, glyph position 4 |
| 5 | Kannada | `0C95 0C82 0C82 0C82` | three anusvaras | `23:0:574:0:0 6:0:550:0:0 6:0:550:0:0 655:0:561:0:0 6:0:550:0:0` | **yes**, glyph position 4 |

**Rule observed for P3-A9:**

- **U+0CF3 behaves as one of the modifiers** (anusvara, visarga, candrabindu, U+0CF3). Any of them may follow it, and it may follow any of them, with no circle (1–6, 9; control 1).
- **A syllable takes at most two modifiers**: the third gets a dotted circle, whatever it is (controls 2–5; statement 13 Q6 has the full set). Statement 10's P3-A8 row 4 got its circle for that reason.
- **A nukta or a vowel sign after U+0CF3 gets a circle** (7, 8), as after any modifier.
- **Glyph order:** a candrabindu after U+0CF3 stays after it; after an anusvara or visarga it's moved in front (statement 13 Q6).

## P3-A10. A halant after an avagraha, and the Bindu letters (R-TS-0096, R-TS-0091)

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `093D 094D 0915` | `105:0:467:0:0 789:0:510:0:0 103:0:0:-5:-21 56:2:768:0:0` | **yes**, glyph position 2 |
| 2 | Bengali | `09BD 09CD 0995` | `58:0:530:0:0 6:0:510:0:0 70:0:0:-255:0 25:2:807:0:0` | **yes**, glyph position 2 |
| 3 | Gujarati | `0ABD 0ACD 0A95` | `56:0:471:0:0 736:0:510:0:0 70:0:0:0:-2 21:2:511:0:0` | **yes**, glyph position 2 |
| 4 | Odia | `0B3D 0B4D 0B15` | `58:0:405:0:0 105:0:800:0:0 181:0:0:-487:-60` | **yes**, glyph position 2 |
| 5 (mlm2) | Malayalam (mlm2) | `0D3D 0D4D 0D15` | `63:0:466:0:0 363:0:562:0:0 77:0:0:0:0 23:2:1038:0:0` | **yes**, glyph position 2 |
| 5 (mlym) | Malayalam OldTags (mlym) | `0D3D 0D4D 0D15` | `63:0:466:0:0 363:0:562:0:0 77:0:0:0:0 23:2:1038:0:0` | **yes**, glyph position 2 |
| 6 | Telugu | `0C3D 0C4D 0C15` | `59:0:590:0:0 777:0:578:0:0 917:0:483:0:0` | **yes**, glyph position 2 |
| 7 | Devanagari | `093D 094D` | `105:0:467:0:0 789:0:510:0:0 103:0:0:-5:-21` | **yes**, glyph position 2 |
| 8 | Devanagari | `093D 200D 0915` | `105:0:467:0:0 3:0:0:0:0 56:2:768:0:0` | no |
| 9 | Kannada | `0CBD 200D 0C95` | `59:0:446:0:0 3:0:0:0:0 23:2:574:0:0` | no |
| 10 | Bengali | `09FC 09CD 0995` | `102:0:537:0:0 70:0:0:0:0 25:2:807:0:0` | no |
| 11 | Kannada | `0C80 0CCD 0C95` | `4:0:556:0:0 104:0:175:0:0` | no |
| 12 (mlm2) | Malayalam (mlm2) | `0D04 0D4D 0D15` | `8:0:583:0:0 77:0:0:0:0 23:2:1038:0:0` | no |
| 12 (mlym) | Malayalam OldTags (mlym) | `0D04 0D4D 0D15` | `8:0:583:0:0 77:0:0:0:0 23:2:1038:0:0` | no |
| 13 (mlm2) | Malayalam (mlm2) | `0D04 0D3E` | `8:0:583:0:0 64:0:504:0:0` | no |
| 13 (mlym) | Malayalam OldTags (mlym) | `0D04 0D3E` | `8:0:583:0:0 64:0:504:0:0` | no |
| 14 (mlm2) | Malayalam (mlm2) | `0D04 0D46` | `71:0:715:0:0 8:0:583:0:0` | no |
| 14 (mlym) | Malayalam OldTags (mlym) | `0D04 0D46` | `71:0:715:0:0 8:0:583:0:0` | no |

- **P3-A10.1** `093D 094D 0915`. Avagraha, **circle inserted** + halant on it (−5, −21), then Ka full in **cluster 2**.
  - *Per-character:* 105 `uni093D` ← 093D; 789 `uni25CC` ← (inserted dotted circle); 103 `uni094D` ← 094D; 56 `uni0915` ← 0915
- **P3-A10.2** `09BD 09CD 0995`. Bengali: the same. Circle + halant (−255), Ka in cluster 2.
  - *Per-character:* 58 `uni09BD` ← 09BD; 6 `uni25CC` ← (inserted dotted circle); 70 `uni09CD` ← 09CD; 25 `uni0995` ← 0995
- **P3-A10.3** `0ABD 0ACD 0A95`. Gujarati: the same. Circle + virama (0, −2), Ka in cluster 2.
  - *Per-character:* 56 `avagrahagujr` ← 0ABD; 736 `uni25CC` ← (inserted dotted circle); 70 `viramagujr` ← 0ACD; 21 `kagujr` ← 0A95
- **P3-A10.4** `0B3D 0B4D 0B15`. Odia: avagraha, **circle inserted + subjoined Ka** (181 `uni0B4D0B15`), all cluster 0.
  - *Per-character:* 58 `uni0B3D` ← 0B3D; 105 `uni25CC` ← (inserted dotted circle); 181 `uni0B4D0B15` ← 0B4D+0B15
- **P3-A10.5** `0D3D 0D4D 0D15`. Both fonts the same: avagraha, **circle inserted** + visible virama, Ka in cluster 2.
  - *Per-character (Malayalam (mlm2)):* 63 `avagrahamlym` ← 0D3D; 363 `uni25CC` ← (inserted dotted circle); 77 `viramamlym` ← 0D4D; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 63 `avagrahamlym` ← 0D3D; 363 `uni25CC` ← (inserted dotted circle); 77 `viramamlym` ← 0D4D; 23 `kamlym` ← 0D15
- **P3-A10.6** `0C3D 0C4D 0C15`. Telugu: avagraha, **circle inserted + Ka's post form** (917 `kapostscripttelu`), cluster 0.
  - *Per-character:* 59 `avagrahatelu` ← 0C3D; 777 `uni25CC` ← (inserted dotted circle); 917 `kapostscripttelu` ← 0C4D+0C15
- **P3-A10.7** `093D 094D`. Avagraha, **circle inserted** + halant.
  - *Per-character:* 105 `uni093D` ← 093D; 789 `uni25CC` ← (inserted dotted circle); 103 `uni094D` ← 094D
- **P3-A10.8** `093D 200D 0915`. No circle. Avagraha, ZWJ (cluster 0), Ka in cluster 2.
  - *Per-character:* 105 `uni093D` ← 093D; 3 `space` ← 200D; 56 `uni0915` ← 0915
- **P3-A10.9** `0CBD 200D 0C95`. Kannada: the same as 8.
  - *Per-character:* 59 `avagrahaknda` ← 0CBD; 3 `space` ← 200D; 23 `kaknda` ← 0C95
- **P3-A10.10** `09FC 09CD 0995`. **No circle.** U+09FC (102), the halant (70) **on U+09FC at (0, 0)**, then Ka full in cluster 2.
  - *Per-character:* 102 `uni09FC` ← 09FC; 70 `uni09CD` ← 09CD; 25 `uni0995` ← 0995
- **P3-A10.11** `0C80 0CCD 0C95`. **No circle.** U+0C80 (4), then **Ka's subscript (104 `kasubscriptknda`) on it**, one cluster, as on a consonant.
  - *Per-character:* 4 `uni0C80` ← 0C80; 104 `kasubscriptknda` ← 0CCD+0C95
- **P3-A10.12** `0D04 0D4D 0D15`. Both fonts the same. **No circle.** U+0D04 (8), visible virama, Ka in cluster 2.
  - *Per-character (Malayalam (mlm2)):* 8 `uni0D04` ← 0D04; 77 `viramamlym` ← 0D4D; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 8 `uni0D04` ← 0D04; 77 `viramamlym` ← 0D4D; 23 `kamlym` ← 0D15
- **P3-A10.13** `0D04 0D3E`. Both fonts the same. **No circle.** U+0D04, aa.
  - *Per-character (Malayalam (mlm2)):* 8 `uni0D04` ← 0D04; 64 `aavowelsignmlym` ← 0D3E
  - *Per-character (Malayalam OldTags (mlym)):* 8 `uni0D04` ← 0D04; 64 `aavowelsignmlym` ← 0D3E
- **P3-A10.14** `0D04 0D46`. Both fonts the same. **No circle, and the e is moved in front of U+0D04**, as on a consonant.
  - *Per-character (Malayalam (mlm2)):* 71 `evowelsignmlym` ← 0D46; 8 `uni0D04` ← 0D04
  - *Per-character (Malayalam OldTags (mlym)):* 71 `evowelsignmlym` ← 0D46; 8 `uni0D04` ← 0D04

**Controls for P3-A10:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Kannada | `0CBD 0CCD 0C95` | Kannada avagraha + halant + Ka (statement 10 P3-A7 control 7) | `59:0:446:0:0 655:0:561:0:0 104:0:175:0:0` | **yes**, glyph position 2 |
| 2 | Kannada | `0C80 0CC1` | U+0C80 + u | `4:0:556:0:0 63:0:364:0:0` | no |
| 3 | Bengali | `09FC 09BF` | U+09FC + pre-base i | `60:0:266:0:0 102:0:537:0:0` | no |
| 4 | Kannada | `0C80 0C82` | U+0C80 + anusvara | `4:0:556:0:0 6:0:550:0:0` | no |
| 5 | Kannada | `0C80 0CCD 0CB7 0CCD 0C95` | U+0C80 + halant + Ssa + halant + Ka | `4:0:556:0:0 136:0:99:0:0 381:0:273:0:0` | no |
| 6 | Malayalam (mlm2) | `0D04 0D4D 0D2F` | U+0D04 + halant + Ya (mlm2) | `8:0:583:0:0 160:0:243:0:0` | no |
| 7 | Malayalam OldTags (mlym) | `0D04 0D4D 0D2F` | the same (mlym) | `8:0:583:0:0 160:0:243:0:0` | no |
| 8 | Malayalam (mlm2) | `0D04 0D41` | U+0D04 + u (mlm2) | `8:0:583:0:0 67:0:332:0:0` | no |
| 9 | Malayalam OldTags (mlym) | `0D04 0D41` | the same (mlym) | `8:0:583:0:0 67:0:332:0:0` | no |
| 10 | Devanagari | `093D 094D 0930` | Devanagari avagraha + halant + Ra | `105:0:467:0:0 789:0:510:0:0 508:0:0:1:-18` | **yes**, glyph position 2 |
| 11 | Devanagari | `0915 094D 0915` | Devanagari Ka + halant + Ka | `232:0:545:0:0 56:2:768:0:0` | no |

**Rule observed for P3-A10:**

- **R-TS-0096 holds in every script tested: an avagraha + halant always gets a dotted circle** (1–7). The consonant after it then behaves as on any dotted circle (statement 7 K1). Where the font has a below- or post-base form for it, it joins the circle in cluster 0: Odia subjoined Ka (4), Telugu post-form Ka (6), Kannada subscript Ka (control 1), Devanagari rakaar (control 10). Otherwise it starts its own syllable, in cluster 2 (1, 2, 3, 5).
- **A ZWJ after an avagraha gives no circle**, and the consonant stands alone (8, 9).
- **The Bindu letters never take a circle; they behave as bases:**
  - **U+0C80** takes subjoined consonants, even two (11; control 5), plus vowel signs and the anusvara (controls 2, 4).
  - **U+0D04** takes vowel signs, including the pre-base e moved in front of it (13, 14; control 8), and a post-base Ya (control 6). Its halant stays visible (12). **So U+0D04 takes vowel signs, like U+0C80**, and R-TS-0091 extends to it.
  - **U+09FC** takes the halant, unpositioned (10), and a pre-base i is moved in front of it (control 3).

## P3-A11. Ra + halant + ZWJ outside Telugu and Kannada (R-TS-0092 scope)

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 (mlm2) | Malayalam (mlm2) | `0D30 0D4D 200D 0D15` | `118:0:736:0:0 23:3:1038:0:0` | no |
| 1 (mlym) | Malayalam OldTags (mlym) | `0D30 0D4D 200D 0D15` | `118:0:736:0:0 23:3:1038:0:0` | no |
| 2 (mlm2) | Malayalam (mlm2) | `0D30 0D4D 200D` | `118:0:736:0:0` | no |
| 2 (mlym) | Malayalam OldTags (mlym) | `0D30 0D4D 200D` | `118:0:736:0:0` | no |
| 3 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 200D 0D15` | `23:0:1038:0:0 77:0:0:0:0 3:0:0:0:0 23:3:1038:0:0` | no |
| 3 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 200D 0D15` | `122:0:1038:0:0 3:0:0:0:0 23:3:1038:0:0` | no |
| 4 | Tamil | `0BB0 0BCD 200D 0B95` | `90:0:595:0:0 3:0:0:0:0 18:3:825:0:0` | no |
| 5 | Tamil | `0BB0 0BCD 200D` | `90:0:640:0:0 3:0:0:0:0` | no |
| 6 | Telugu | `0C30 0C4D 200D 0C05` | `716:0:565:0:0 9:3:800:0:0` | no |
| 7 | Telugu | `0C30 0C4D 200D 00A0` | `716:0:565:0:0 909:3:283:0:0` | no |
| 8 | Telugu | `0C30 0C4D 200D 0C66` | `716:0:565:0:0 89:3:675:0:0` | no |
| 9 | Kannada | `0CB0 0CCD 200D 0C85` | `240:0:964:0:0 3:0:0:0:0 9:3:863:0:0` | no |

- **P3-A11.1** `0D30 0D4D 200D 0D15`. Both fonts: Ra + halant + ZWJ becomes **one glyph, 118 `rrachillumlym`**, the chillu RR, the same glyph as the atomic U+0D7C (controls 1, 2). **Ka is its own base**, in cluster 3. Under mlm2, 118 is made by `akhn`; under mlym, no single feature switch removes it.
  - *Per-character (Malayalam (mlm2)):* 118 `rrachillumlym` ← 0D30+0D4D+200D; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 118 `rrachillumlym` ← 0D30+0D4D+200D; 23 `kamlym` ← 0D15
- **P3-A11.2** `0D30 0D4D 200D`. Both fonts: 118 alone.
  - *Per-character (Malayalam (mlm2)):* 118 `rrachillumlym` ← 0D30+0D4D+200D
  - *Per-character (Malayalam OldTags (mlym)):* 118 `rrachillumlym` ← 0D30+0D4D+200D
- **P3-A11.3** `0D15 0D4D 200D 0D15`. mlm2: Ka + visible virama + ZWJ (cluster 0), then Ka in **cluster 3**. mlym: Ka's half form 122 `kaprehalfmlym` (made by `half`) + ZWJ, then Ka in **cluster 3**.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 77 `viramamlym` ← 0D4D; 3 `space` ← 200D; 23 `kamlym` ← 0D15
  - *Per-character (Malayalam OldTags (mlym)):* 122 `kaprehalfmlym` ← 0D15+0D4D; 3 `space` ← 200D; 23 `kamlym` ← 0D15
- **P3-A11.4** `0BB0 0BCD 200D 0B95`. Tamil: 90 `raprehalftamil` (made by `haln`) + ZWJ (cluster 0), Ka in **cluster 3**. Without the ZWJ it's the same glyph (control 5).
  - *Per-character:* 90 `raprehalftamil` ← 0BB0+0BCD; 3 `space` ← 200D; 18 `katamil` ← 0B95
- **P3-A11.5** `0BB0 0BCD 200D`. Tamil: 90 + ZWJ. Its advance is 640 here, against 595 when Ka follows.
  - *Per-character:* 90 `raprehalftamil` ← 0BB0+0BCD; 3 `space` ← 200D
- **P3-A11.6** `0C30 0C4D 200D 0C05`. Telugu: **the reph (716) comes first, alone in cluster 0**, then the independent A in **cluster 3**. Before Ka, the reph goes after Ka in one cluster (control 10).
  - *Per-character:* 716 `rephtelu` ← 0C30+0C4D+200D; 9 `atelu` ← 0C05
- **P3-A11.7** `0C30 0C4D 200D 00A0`. Telugu: reph alone in cluster 0, then NBSP (909) in cluster 3.
  - *Per-character:* 716 `rephtelu` ← 0C30+0C4D+200D; 909 `uni00A0` ← 00A0
- **P3-A11.8** `0C30 0C4D 200D 0C66`. Telugu: reph alone in cluster 0, then the digit zero in cluster 3.
  - *Per-character:* 716 `rephtelu` ← 0C30+0C4D+200D; 89 `zerotelu` ← 0C66
- **P3-A11.9** `0CB0 0CCD 200D 0C85`. Kannada: **no reph**: 240 `raviramaknda` (made by `haln`) + ZWJ (cluster 0), then A in cluster 3. Without the ZWJ, the reph attaches to the A: A + 99 `rephknda`, one cluster (control 11).
  - *Per-character:* 240 `raviramaknda` ← 0CB0+0CCD; 3 `space` ← 200D; 9 `aknda` ← 0C85

**Controls for P3-A11:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Malayalam (mlm2) | `0D7C 0D15` | U+0D7C + Ka (mlm2) | `118:0:736:0:0 23:1:1038:0:0` | no |
| 2 | Malayalam OldTags (mlym) | `0D7C 0D15` | the same (mlym) | `118:0:736:0:0 23:1:1038:0:0` | no |
| 3 | Malayalam (mlm2) | `0D30 0D4D 0D15` | Ra + H + Ka, no ZWJ (mlm2) | `50:0:736:0:0 77:0:0:0:0 23:2:1038:0:0` | no |
| 4 | Malayalam OldTags (mlym) | `0D30 0D4D 0D15` | the same (mlym) | `148:0:736:0:0 23:2:1038:0:0` | no |
| 5 | Tamil | `0BB0 0BCD 0B95` | Tamil Ra + H + Ka, no ZWJ | `90:0:595:0:0 18:2:825:0:0` | no |
| 6 | Tamil | `0BB0 0BCD` | Tamil Ra + H | `90:0:640:0:0` | no |
| 7 | Telugu | `0C30 0C4D 200D` | Telugu Ra + H + ZWJ alone | `716:0:565:0:0` | no |
| 8 | Telugu | `0C30 0C4D 200D 25CC` | Telugu Ra + H + ZWJ + typed circle | `716:0:565:0:0 777:3:578:0:0` | no |
| 9 | Telugu | `0C30 0C4D 0C05` | Telugu Ra + H + A, no ZWJ | `137:0:593:0:0 9:2:800:0:0` | no |
| 10 | Telugu | `0C30 0C4D 200D 0C15` | Telugu Ra + H + ZWJ + Ka | `23:0:522:0:0 716:0:565:0:0` | no |
| 11 | Kannada | `0CB0 0CCD 0C85` | Kannada Ra + H + A, no ZWJ | `9:0:863:0:0 99:0:567:0:0` | no |

**Rule observed for P3-A11:**

- **R-TS-0092's scope matches the reference.** In Malayalam and Tamil, the consonant after Ra (or Ka) + halant + ZWJ is its own base, in a new cluster (1, 3, 4). In Malayalam, Ra + halant + ZWJ becomes the chillu RR, the same glyph as U+0D7C; in Tamil, the Ra takes its `haln` form, with or without the ZWJ.
- **The Telugu ZWJ reph before something that isn't a consonant** (an independent vowel, NBSP, a digit or a typed circle) doesn't attach. It comes out first, alone in cluster 0, and the following character starts its own cluster (6–8; control 8). Before a consonant it attaches after the consonant (control 10).
- **In Kannada a ZWJ stops the reph even before an independent vowel** (9). Without the ZWJ, the reph attaches to the vowel (control 11).

## P3-A12. 'blwf' on a consonant before the base (R-TS-0089)

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Telugu | `0C15 0C4D 0C37 0C4D 0C59` | `146:0:522:0:0 81:4:731:0:0` | no |
| 2 | Telugu | `0C37 0C4D 0C59` | `143:0:713:0:0 81:2:731:0:0` | no |
| 3 | Telugu | `0C37 0C4D 0C59 0C3F` | `143:0:713:0:0 826:2:731:0:0` | no |
| 4 | Telugu | `0C15 0C4D 0C5D` | `111:0:522:0:0 108:2:611:0:0` | no |
| 5 | Kannada | `0C95 0CCD 0CB7 0CCD 0CDD` | `333:0:887:0:0 100:4:599:0:0` | no |
| 6 | Kannada | `0CB7 0CCD 0CDD` | `246:0:1114:0:0 100:2:599:0:0` | no |
| 7 | Kannada | `0C95 0CCD 0CDE` | `23:0:574:0:0 139:0:123:0:0` | no |
| 8 | Telugu | `0C15 0C4D 0C37` | `110:0:522:0:0` | no |

- **P3-A12.1** `0C15 0C4D 0C37 0C4D 0C59`. 146 `kassahalanttelu` (the Ka + Ssa conjunct from `akhn` with its halant form from `haln`) in cluster 0, then **Dza (81) full, in cluster 4**.
  - *Per-character:* 146 `kassahalanttelu` ← 0C15+0C4D+0C37+0C4D; 81 `dzatelu` ← 0C59
- **P3-A12.2** `0C37 0C4D 0C59`. 143 `ssahalanttelu` (`haln`) in cluster 0, then Dza in cluster 2.
  - *Per-character:* 143 `ssahalanttelu` ← 0C37+0C4D; 81 `dzatelu` ← 0C59
- **P3-A12.3** `0C37 0C4D 0C59 0C3F`. 143, then Dza + i as **one glyph 826 `dzivoweltelu`**, in cluster 2.
  - *Per-character:* 143 `ssahalanttelu` ← 0C37+0C4D; 826 `dzivoweltelu` ← 0C59+0C3F
- **P3-A12.4** `0C15 0C4D 0C5D`. 111 `kahalanttelu` (`haln`), then U+0C5D (108 `nakaarapollutelu`) in cluster 2.
  - *Per-character:* 111 `kahalanttelu` ← 0C15+0C4D; 108 `nakaarapollutelu` ← 0C5D
- **P3-A12.5** `0C95 0CCD 0CB7 0CCD 0CDD`. 333 `kassaviramaknda` (`akhn` + `haln`) in cluster 0, then U+0CDD (100 `nakaarapolluknda`) in cluster 4.
  - *Per-character:* 333 `kassaviramaknda` ← 0C95+0CCD+0CB7+0CCD; 100 `nakaarapolluknda` ← 0CDD
- **P3-A12.6** `0CB7 0CCD 0CDD`. 246 `ssaviramaknda`, then U+0CDD in cluster 2.
  - *Per-character:* 246 `ssaviramaknda` ← 0CB7+0CCD; 100 `nakaarapolluknda` ← 0CDD
- **P3-A12.7** `0C95 0CCD 0CDE`. Ka + **139 `fasubscriptknda`**, one cluster. U+0CDE does have a below form.
  - *Per-character:* 23 `kaknda` ← 0C95; 139 `fasubscriptknda` ← 0CCD+0CDE
- **P3-A12.8** `0C15 0C4D 0C37`. 110 `kassatelu`, one cluster.
  - *Per-character:* 110 `kassatelu` ← 0C15+0C4D+0C37

**Controls for P3-A12:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Telugu | `0C59` | Dza alone | `81:0:731:0:0` | no |
| 2 | Telugu | `0C15 0C4D 0C59` | Ka + H + Dza | `111:0:522:0:0 81:2:731:0:0` | no |
| 3 | Telugu | `0C37 0C4D 0C15` | Ssa + H + Ka (Ssa as base) | `56:0:762:0:0 917:0:483:0:0` | no |
| 4 | Kannada | `0CB7 0CCD 0C95` | Kannada Ssa + H + Ka | `55:0:801:0:0 104:0:175:0:0` | no |
| 5 | Kannada | `0C95 0CCD 0CDD` | Kannada Ka + H + U+0CDD | `214:0:887:0:0 100:2:599:0:0` | no |
| 6 | Telugu | `0C15 0C4D 0C37 0C4D 0C15` | Ka + H + Ssa + H + Ka | `110:0:522:0:0 942:0:531:0:0` | no |
| 7 | Telugu | `0C30 0C4D 200D 0C15 0C4D 0C37 0C4D 0C59` | reph + row 1 | `146:0:522:0:0 716:0:565:0:0 81:7:731:0:0` | no |
| 8 | Telugu | `0C30 0C4D 200D 0C37 0C4D 0C59` | reph + row 2 | `143:0:713:0:0 716:0:565:0:0 81:5:731:0:0` | no |
| 9 | Kannada | `0CB0 0CCD 0C95 0CCD 0CB7 0CCD 0CDD` | reph + row 5 | `333:0:887:0:0 99:0:567:0:0 100:6:599:0:0` | no |
| 10 | Kannada | `0CB0 0CCD 0CB7 0CCD 0CDD` | reph + row 6 | `246:0:1114:0:0 99:0:567:0:0 100:4:599:0:0` | no |
| 11 | Telugu | `0C15 0C4D 0C35 0C4D 0C59` | Ka + H + Va + H + Dza | `111:0:522:0:0 141:2:711:0:0 81:4:731:0:0` | no |
| 12 | Kannada | `0C95 0CCD 0CB5 0CCD 0CDD` | Kannada Ka + H + Va + H + U+0CDD | `214:0:887:0:0 244:2:1106:0:0 100:4:599:0:0` | no |
| 13 | Telugu | `0C30 0C4D 200D 0C15 0C4D 0C37` | reph + Ka + H + Ssa | `110:0:522:0:0 716:0:565:0:0` | no |

**Rule observed for P3-A12:**

- **Dza (U+0C59), U+0C5D and U+0CDD have no below-base form in these fonts. After a halant, such a consonant starts a new syllable**, in its own cluster (1, 2, 4, 5, 6; controls 2, 5). Ka + H + U+0CDE joins in one cluster, because U+0CDE has a below form (7).
- **The reph shows the split.** With Ra + halant (+ ZWJ in Telugu) in front, the reph goes **after the first part and before Dza or U+0CDD**, which stays in its own cluster (controls 7–10). It would go after the base if one syllable included them.
- **So in these shapes there's never a consonant "before the base" taking `blwf`.** The consonants before such a consonant belong to the previous syllable and end in their `haln` form. Only an `akhn` conjunct (Ka + Ssa) holds together (1, 5). Ka + H + Va + H + Dza splits into three: Ka's and Va's halant forms, then Dza; Va takes no below form there (controls 11, 12).
- **This confirms R-TS-0089**: `blwf` applies only after the base.

## P3-A13. Signs the spec tables don't list (R-TS-0079, R-TS-0088)

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Telugu | `0C15 0C4D 0C37 0C62` | `110:0:522:0:0 586:0:604:0:0` | no |
| 2 | Telugu | `0C15 0C62 0C3F` | `23:0:522:0:0 85:0:0:0:0 61:0:0:0:0` | no |
| 3 | Telugu | `0C15 0C3F 0C62` | `183:0:522:0:0 85:0:0:0:0` | no |
| 4 | Telugu | `0C15 0C62 0C43` | `23:0:522:0:0 85:0:0:0:0 65:0:400:0:0` | no |
| 5 | Telugu | `0C15 0C43 0C62` | `23:0:522:0:0 85:0:0:0:0 65:0:400:0:0` | no |
| 6 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D2F 0D44` | `23:0:1038:0:0 160:0:243:0:0 245:0:485:0:0` | no |
| 6 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D2F 0D44` | `23:0:1038:0:0 160:0:243:0:0 245:0:485:0:0` | no |
| 7 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D2F 0D62` | `23:0:1038:0:0 160:0:243:0:0 249:0:794:0:0` | no |
| 7 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D2F 0D62` | `23:0:1038:0:0 160:0:243:0:0 249:0:794:0:0` | no |
| 8 (mlm2) | Malayalam (mlm2) | `0D15 0D62 0D3E` | `23:0:1038:0:0 94:0:0:0:0 64:0:504:0:0` | no |
| 8 (mlym) | Malayalam OldTags (mlym) | `0D15 0D62 0D3E` | `23:0:1038:0:0 94:0:0:0:0 64:0:504:0:0` | no |
| 9 (mlm2) | Malayalam (mlm2) | `0D15 0D3C 0D62` | `23:0:1038:0:0 62:0:0:0:0 94:0:0:0:0` | no |
| 9 (mlym) | Malayalam OldTags (mlym) | `0D15 0D3C 0D62` | `23:0:1038:0:0 62:0:0:0:0 94:0:0:0:0` | no |
| 10 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D32 0D63` | `23:0:1038:0:0 77:0:0:0:0 52:0:859:0:0 95:0:0:0:0` | no |
| 10 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D32 0D63` | `166:0:1038:0:0 250:0:794:0:0` | no |

- **P3-A13.1** `0C15 0C4D 0C37 0C62`. kassatelu, then U+0C62 as 586 `lvocalicvowelsigntelu.spacing` (made by `psts`), the same form vocalic r takes after this conjunct (control 2).
  - *Per-character:* 110 `kassatelu` ← 0C15+0C4D+0C37; 586 `lvocalicvowelsigntelu.spacing` ← 0C62
- **P3-A13.2** `0C15 0C62 0C3F`. Ka, vocalic l (85), i (61), in input order. **No Ka + i ligature**: it needs the i right after Ka.
  - *Per-character:* 23 `katelu` ← 0C15; 85 `lvocalicvowelsigntelu` ← 0C62; 61 `ivowelsigntelu` ← 0C3F
- **P3-A13.3** `0C15 0C3F 0C62`. Ka + i as one glyph (183 `kivoweltelu`), then vocalic l.
  - *Per-character:* 183 `kivoweltelu` ← 0C15+0C3F; 85 `lvocalicvowelsigntelu` ← 0C62
- **P3-A13.4** `0C15 0C62 0C43`. Ka, vocalic l, vocalic r.
  - *Per-character:* 23 `katelu` ← 0C15; 85 `lvocalicvowelsigntelu` ← 0C62; 65 `rvocalicvowelsigntelu` ← 0C43
- **P3-A13.5** `0C15 0C43 0C62`. Ka, **vocalic l, vocalic r**: the vocalic l is moved in front of the vocalic r.
  - *Per-character:* 23 `katelu` ← 0C15; 85 `lvocalicvowelsigntelu` ← 0C62; 65 `rvocalicvowelsigntelu` ← 0C43
- **P3-A13.6** `0D15 0D4D 0D2F 0D44`. Both fonts: Ka, post-base Ya (160), then 245 `rrvocalicvowelsignaltmlym` **after** it.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 160 `yapostmlym` ← 0D4D+0D2F; 245 `rrvocalicvowelsignaltmlym` ← 0D44
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15+0D4D; 160 `yapostmlym` ← 0D2F; 245 `rrvocalicvowelsignaltmlym` ← 0D44
- **P3-A13.7** `0D15 0D4D 0D2F 0D62`. Both fonts: Ka, post-base Ya, then 249 `lvocalicvowelsignaltmlym` after it (made by `pstf` + `psts`).
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 160 `yapostmlym` ← 0D4D+0D2F; 249 `lvocalicvowelsignaltmlym` ← 0D62
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15+0D4D; 160 `yapostmlym` ← 0D2F; 249 `lvocalicvowelsignaltmlym` ← 0D62
- **P3-A13.8** `0D15 0D62 0D3E`. Both fonts: Ka, vocalic l (94), aa, in input order.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 94 `lvocalicvowelsignmlym` ← 0D62; 64 `aavowelsignmlym` ← 0D3E
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15; 94 `lvocalicvowelsignmlym` ← 0D62; 64 `aavowelsignmlym` ← 0D3E
- **P3-A13.9** `0D15 0D3C 0D62`. Both fonts: Ka, killer, vocalic l.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C; 94 `lvocalicvowelsignmlym` ← 0D62
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15; 62 `uni0D3C` ← 0D3C; 94 `lvocalicvowelsignmlym` ← 0D62
- **P3-A13.10** `0D15 0D4D 0D32 0D63`. **The fonts differ.** mlm2: Ka, **visible virama, La full**, then the vocalic ll (95): **no Ka + La conjunct**. mlym: the Ka + La conjunct (166 `kalamlym`, `akhn` + `blwf`) and 250 `llvocalicvowelsignaltmlym`.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15+0D4D+0D32; 77 `viramamlym` ← 0D15+0D4D+0D32; 52 `lamlym` ← 0D15+0D4D+0D32; 95 `llvocalicvowelsignmlym` ← 0D63
  - *Per-character (Malayalam OldTags (mlym)):* 166 `kalamlym` ← 0D15+0D4D+0D32; 250 `llvocalicvowelsignaltmlym` ← 0D63

**Controls for P3-A13:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Telugu | `0C15 0C62` | Ka + vocalic l | `23:0:522:0:0 85:0:0:0:0` | no |
| 2 | Telugu | `0C15 0C4D 0C37 0C43` | Ka + H + Ssa + vocalic r | `110:0:522:0:0 584:0:543:0:0` | no |
| 3 | Telugu | `0C15 0C4D 0C37 0C41` | Ka + H + Ssa + u | `110:0:522:0:0 63:0:346:0:0` | no |
| 4 | Malayalam (mlm2) | `0D15 0D4D 0D32` | Ka + H + La (mlm2) | `166:0:1038:0:0` | no |
| 5 | Malayalam OldTags (mlym) | `0D15 0D4D 0D32` | the same (mlym) | `166:0:1038:0:0` | no |
| 6 | Malayalam (mlm2) | `0D15 0D4D 0D32 0D62` | Ka + H + La + vocalic l (mlm2) | `23:0:1038:0:0 77:0:0:0:0 52:0:859:0:0 94:0:0:0:0` | no |
| 7 | Malayalam OldTags (mlym) | `0D15 0D4D 0D32 0D62` | the same (mlym) | `166:0:1038:0:0 249:0:794:0:0` | no |
| 8 | Malayalam (mlm2) | `0D15 0D4D 0D32 0D41` | Ka + H + La + u (mlm2) | `166:0:1038:0:0 242:0:352:0:0` | no |
| 9 | Malayalam OldTags (mlym) | `0D15 0D4D 0D32 0D41` | the same (mlym) | `166:0:1038:0:0 242:0:352:0:0` | no |
| 10 | Malayalam (mlm2) | `0D15 0D4D 0D32 0D43` | Ka + H + La + vocalic r (mlm2) | `166:0:1038:0:0 244:0:340:0:0` | no |
| 11 | Malayalam OldTags (mlym) | `0D15 0D4D 0D32 0D43` | the same (mlym) | `166:0:1038:0:0 244:0:340:0:0` | no |
| 12 | Malayalam (mlm2) | `0D15 0D4D 0D32 0D44` | Ka + H + La + rr (mlm2) | `166:0:1038:0:0 245:0:485:0:0` | no |
| 13 | Malayalam OldTags (mlym) | `0D15 0D4D 0D32 0D44` | the same (mlym) | `166:0:1038:0:0 245:0:485:0:0` | no |
| 14 | Malayalam (mlm2) | `0D15 0D4D 0D2F 0D41` | Ka + H + Ya + u (mlm2) | `23:0:1038:0:0 160:0:243:0:0 242:0:352:0:0` | no |
| 15 | Malayalam OldTags (mlym) | `0D15 0D4D 0D2F 0D41` | the same (mlym) | `23:0:1038:0:0 160:0:243:0:0 242:0:352:0:0` | no |
| 16 | Telugu | `0C15 0C4D 0C35 0C62` | Telugu Ka + H + Va + vocalic l | `23:0:522:0:0 85:0:0:0:0 930:0:458:0:0` | no |
| 17 | Telugu | `0C15 0C4D 0C35 0C43` | Telugu Ka + H + Va + vocalic r | `23:0:505:0:0 930:0:468:0:0 584:0:543:0:0` | no |
| 18 | Telugu | `0C15 0C4D 0C35 0C41` | Telugu Ka + H + Va + u | `23:0:522:0:0 63:0:335:0:0 930:0:458:0:0` | no |
| 19 | Kannada | `0C95 0CCD 0CB5 0CE2` | Kannada Ka + H + Va + U+0CE2 | `23:0:574:0:0 83:0:73:0:0 411:0:454:0:0` | no |
| 20 | Malayalam (mlm2) | `0D15 0D4D 0D35 0D62` | Malayalam Ka + H + Va + vocalic l (mlm2) | `23:0:1038:0:0 161:0:228:0:0 249:0:794:0:0` | no |
| 21 | Malayalam OldTags (mlym) | `0D15 0D4D 0D35 0D62` | the same (mlym) | `23:0:1038:0:0 161:0:228:0:0 249:0:794:0:0` | no |

**Rule observed for P3-A13:**

- **Telugu U+0C62 goes where the u goes: before a post-base consonant form.** The glyph order is Ka, vocalic l, Va post form (control 16), as with the u (control 18), while the vocalic r comes after the Va (control 17). Kannada's U+0CE2 does the same (control 19). **That matches R-TS-0079.** It also goes in front of a vocalic r typed before it (5).
- **Malayalam U+0D44, U+0D62 and U+0D63 go after the post-base consonants**, with the other below signs (6, 7; controls 20, 21), and after a killer (9). **That matches R-TS-0088.**
- **One font difference to know.** Under mlm2, a vocalic l or ll after Ka + halant + La **stops the Ka + La conjunct**: La stays full with a visible virama (10; control 6), while u, vocalic r and rr keep it (controls 8, 10, 12). Under mlym the conjunct stays in every case.

## P3-A14. Kannada length marks and the nukta (R-TS-0094 scope)

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Kannada | `0C95 0CBC 0CD5` | `23:0:574:0:0 58:0:0:-8:0 77:0:408:0:0` | no |
| 2 | Kannada | `0C95 0CD5 0CBC` | `23:0:574:0:0 77:0:408:0:0 58:0:0:-416:0` | no |
| 3 | Kannada | `0C95 0CBC 0CD6` | `23:0:574:0:0 58:0:0:-8:0 78:0:343:160:0` | no |
| 4 | Kannada | `0C95 0CD6 0CBC` | `23:0:574:0:0 78:0:183:0:0 58:0:0:0:0` | no |
| 5 | Kannada | `0CBC 0CD5` | `655:0:561:0:0 58:0:0:0:0 77:0:408:0:0` | **yes**, glyph position 1 |
| 6 | Telugu | `0C15 0C3C 0C55 0C3F` | `23:0:522:0:0 77:0:0:0:0 109:0:0:-261:0 61:0:0:0:0` | no |

- **P3-A14.1** `0C95 0CBC 0CD5`. Ka, nukta (−8), length mark: in input order.
  - *Per-character:* 23 `kaknda` ← 0C95; 58 `nuktaknda` ← 0CBC; 77 `lengthmarkknda` ← 0CD5
- **P3-A14.2** `0C95 0CD5 0CBC`. Ka, length mark, nukta (−416): **input order kept**, with the nukta positioned back under Ka.
  - *Per-character:* 23 `kaknda` ← 0C95; 77 `lengthmarkknda` ← 0CD5; 58 `nuktaknda` ← 0CBC
- **P3-A14.3** `0C95 0CBC 0CD6`. Ka, nukta, ai length mark (advance 343, x +160; alone it's 183 at 0, control 3).
  - *Per-character:* 23 `kaknda` ← 0C95; 58 `nuktaknda` ← 0CBC; 78 `ailengthmarkknda` ← 0CD6
- **P3-A14.4** `0C95 0CD6 0CBC`. Ka, ai length mark, nukta (0, 0): input order kept.
  - *Per-character:* 23 `kaknda` ← 0C95; 78 `ailengthmarkknda` ← 0CD6; 58 `nuktaknda` ← 0CBC
- **P3-A14.5** `0CBC 0CD5`. **Circle inserted**, nukta, length mark: input order.
  - *Per-character:* 655 `uni25CC` ← (inserted dotted circle); 58 `nuktaknda` ← 0CBC; 77 `lengthmarkknda` ← 0CD5
- **P3-A14.6** `0C15 0C3C 0C55 0C3F`. Telugu: Ka, **length mark, nukta**, i. The length mark is moved in front of the nukta; the i stays last.
  - *Per-character:* 23 `katelu` ← 0C15; 77 `lengthmarktelu` ← 0C55; 109 `nuktatelu` ← 0C3C; 61 `ivowelsigntelu` ← 0C3F

**Controls for P3-A14:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Kannada | `0C95 0CBC` | Ka + nukta | `23:0:574:0:0 58:0:0:-8:0` | no |
| 2 | Kannada | `0C95 0CD5` | Ka + length mark | `23:0:574:0:0 77:0:408:0:0` | no |
| 3 | Kannada | `0C95 0CD6` | Ka + ai length mark | `23:0:574:0:0 78:0:183:0:0` | no |
| 4 | Telugu | `0C15 0C3C 0C55` | Telugu Ka + nukta + length mark | `23:0:522:0:0 77:0:0:0:0 109:0:0:-261:0` | no |
| 5 | Telugu | `0C15 0C55 0C3C 0C3F` | Telugu Ka + length mark + nukta + i | `23:0:522:0:0 77:0:0:0:0 109:0:0:-261:0 61:0:0:0:0` | no |

**Rule observed for P3-A14:**

- **In Kannada, the nukta and the length marks keep their input order** (1–5). **The length-mark-before-nukta reordering is Telugu only** (6; statement 10 P3-A6). **That matches R-TS-0094's scope.**

## P3-A15. The circle and placeholders with post-base and pre-base forms (R-TS-0093)

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 (mlm2) | Malayalam (mlm2) | `0D4D 0D2F` | `363:0:562:0:0 160:0:243:0:0` | **yes**, glyph position 1 |
| 1 (mlym) | Malayalam OldTags (mlym) | `0D4D 0D2F` | `363:0:562:0:0 160:0:243:0:0` | **yes**, glyph position 1 |
| 2 (mlm2) | Malayalam (mlm2) | `0D4D 0D15 0D4D 0D2F` | `363:0:562:0:0 77:0:0:0:0 23:1:1038:0:0 160:1:243:0:0` | **yes**, glyph position 1 |
| 2 (mlym) | Malayalam OldTags (mlym) | `0D4D 0D15 0D4D 0D2F` | `363:0:562:0:0 77:0:0:0:0 23:1:1038:0:0 160:1:243:0:0` | **yes**, glyph position 1 |
| 3 (mlm2) | Malayalam (mlm2) | `0D4D 0D30` | `162:0:244:0:0 363:0:562:0:0` | **yes**, glyph position 2 |
| 3 (mlym) | Malayalam OldTags (mlym) | `0D4D 0D30` | `363:0:562:0:0 162:0:244:0:0` | **yes**, glyph position 1 |
| 4 (mlm2) | Malayalam (mlm2) | `00A0 0D4D 0D2F` | `315:0:309:0:0 160:0:243:0:0` | no |
| 4 (mlym) | Malayalam OldTags (mlym) | `00A0 0D4D 0D2F` | `315:0:309:0:0 160:0:243:0:0` | no |
| 5 | Tamil | `0BCD 0B95` | `243:0:562:0:0 52:0:0:0:0 18:1:825:0:0` | **yes**, glyph position 1 |
| 6 | Devanagari | `00A0 094D 0930 094D 092F` | `4:0:260:0:0 691:0:0:0:0 81:4:580:0:0` | no |
| 7 | Odia | `00A0 0B4D 0B2C 0B4D 0B2F` | `4:0:258:0:0 209:0:0:0:0 242:0:453:0:0` | no |
| 8 | Kannada | `25CC 0CCD 0CB6 0CCD 0C95` | `655:0:561:0:0 135:0:202:0:0 381:0:273:0:0` | no |

- **P3-A15.1** `0D4D 0D2F`. Both fonts: **circle inserted + post-base Ya** (160 `yapostmlym`, made by `pstf`), one cluster.
  - *Per-character (Malayalam (mlm2)):* 363 `uni25CC` ← (inserted dotted circle); 160 `yapostmlym` ← 0D4D+0D2F
  - *Per-character (Malayalam OldTags (mlym)):* 363 `uni25CC` ← (inserted dotted circle); 160 `yapostmlym` ← 0D2F
- **P3-A15.2** `0D4D 0D15 0D4D 0D2F`. Both fonts: circle + visible virama (cluster 0), then Ka + post-base Ya in **cluster 1**. Ka has no below or post form, so it starts its own syllable.
  - *Per-character (Malayalam (mlm2)):* 363 `uni25CC` ← (inserted dotted circle); 77 `viramamlym` ← 0D4D; 23 `kamlym` ← 0D15; 160 `yapostmlym` ← 0D4D+0D2F
  - *Per-character (Malayalam OldTags (mlym)):* 363 `uni25CC` ← (inserted dotted circle); 77 `viramamlym` ← 0D4D; 23 `kamlym` ← 0D15+0D4D; 160 `yapostmlym` ← 0D2F
- **P3-A15.3** `0D4D 0D30`. **The fonts differ.** mlm2: the pre-base Ra (162 `rapostmlym`, made by `pref`) goes **in front of the inserted circle**. mlym: circle, then 162 (made by `pstf`). One cluster.
  - *Per-character (Malayalam (mlm2)):* 162 `rapostmlym` ← 0D4D+0D30; 363 `uni25CC` ← (inserted dotted circle)
  - *Per-character (Malayalam OldTags (mlym)):* 363 `uni25CC` ← (inserted dotted circle); 162 `rapostmlym` ← 0D30
- **P3-A15.4** `00A0 0D4D 0D2F`. Both fonts: **no circle**; NBSP (315) + post-base Ya.
  - *Per-character (Malayalam (mlm2)):* 315 `uni00A0.mlym` ← 00A0; 160 `yapostmlym` ← 0D4D+0D2F
  - *Per-character (Malayalam OldTags (mlym)):* 315 `uni00A0.mlym` ← 00A0+0D4D; 160 `yapostmlym` ← 0D2F
- **P3-A15.5** `0BCD 0B95`. Tamil: circle inserted + pulli (52) in cluster 0, then Ka in **cluster 1**.
  - *Per-character:* 243 `uni25CC` ← (inserted dotted circle); 52 `viramatamil` ← 0BCD; 18 `katamil` ← 0B95
- **P3-A15.6** `00A0 094D 0930 094D 092F`. Devanagari: NBSP, then 691 `uni094D0930094D` (rakaar + halant, `blwf`/`blws`) in cluster 0, then Ya full in **cluster 4**. Ka in place of the NBSP gives the same split (control 9).
  - *Per-character:* 4 `uni00A0` ← 00A0; 691 `uni094D0930094D` ← 094D+0930+094D; 81 `uni092F` ← 092F
- **P3-A15.7** `00A0 0B4D 0B2C 0B4D 0B2F`. Odia: NBSP, subjoined Ba (209), then Ya's post form 242 `uni0B4D0B2F.single`, **all cluster 0**. With Ka as the base (control 10), the Ka + Ba ligature `kavaoriya` and 242 come out in clusters 0 and 3.
  - *Per-character:* 4 `uni00A0` ← 00A0; 209 `uni0B4D0B35` ← 0B4D+0B2C; 242 `uni0B4D0B2F.single` ← 0B4D+0B2F
- **P3-A15.8** `25CC 0CCD 0CB6 0CCD 0C95`. Kannada: typed circle, subjoined Sha (135), subjoined Ka alternate (381). One cluster.
  - *Per-character:* 655 `uni25CC` ← 25CC; 135 `shasubscriptknda` ← 0CCD+0CB6; 381 `kasubscriptaltknda` ← 0CCD+0C95

**Controls for P3-A15:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Malayalam (mlm2) | `0D15 0D4D 0D2F` | Ka + H + Ya (mlm2) | `23:0:1038:0:0 160:0:243:0:0` | no |
| 2 | Malayalam OldTags (mlym) | `0D15 0D4D 0D2F` | the same (mlym) | `23:0:1038:0:0 160:0:243:0:0` | no |
| 3 | Malayalam (mlm2) | `0D15 0D4D 0D30` | Ka + H + Ra (mlm2) | `162:0:244:0:0 23:0:1038:0:0` | no |
| 4 | Malayalam OldTags (mlym) | `0D15 0D4D 0D30` | the same (mlym) | `23:0:1038:0:0 162:0:244:0:0` | no |
| 5 | Malayalam (mlm2) | `25CC 0D4D 0D30` | typed circle + H + Ra (mlm2) | `162:0:244:0:0 363:0:562:0:0` | no |
| 6 | Malayalam OldTags (mlym) | `25CC 0D4D 0D30` | the same (mlym) | `363:0:562:0:0 162:0:244:0:0` | no |
| 7 | Tamil | `0B95 0BCD 0B95` | Tamil Ka + H + Ka | `77:0:825:0:0 18:2:825:0:0` | no |
| 8 | Devanagari | `00A0 094D 0930` | Devanagari NBSP + H + Ra | `4:0:260:0:0 508:0:0:0:0` | no |
| 9 | Devanagari | `0915 094D 0930 094D 092F` | Devanagari Ka + H + Ra + H + Ya | `357:0:535:0:0 81:4:580:0:0` | no |
| 10 | Odia | `0B15 0B4D 0B2C 0B4D 0B2F` | Odia Ka + H + Ba + H + Ya | `257:0:780:0:0 242:0:453:0:0` | no |
| 11 | Odia | `00A0 0B4D 0B2F` | Odia NBSP + H + Ya | `4:0:258:0:0 205:0:0:0:0` | no |

**Rule observed for P3-A15:**

- **R-TS-0093 holds.** An inserted circle, a typed circle or an NBSP takes **post-base forms** (Malayalam Ya 1, 4; Odia Ya 7) and **pre-base forms** (the Malayalam Ra 3), exactly as a consonant does (controls 1–6, 10, 11).
- **The pre-base Ra goes in front of the circle under mlm2**, as it goes in front of Ka (3; controls 3, 5). Under mlym it comes after.
- Where the font has no form for the consonant, it starts its own syllable after the circle or placeholder: Malayalam Ka (2), Tamil Ka (5), Devanagari Ya (6). That's the same as with a real consonant base (controls 7, 9).

## Notes for the author chat

- **Rules confirmed:** R-TS-0096 (avagraha + halant), R-TS-0092's scope, R-TS-0089, R-TS-0079, R-TS-0088, R-TS-0094's scope and R-TS-0093.
- **R-TS-0091:** extend it to **U+0D04**, which takes vowel signs, including a pre-base e moved in front of it, and post-base Ya.
- **P3-A9:** U+0CF3 is one of the modifiers, and the limit is **two modifiers per syllable**. U+0CF3 doesn't end the syllable's signs.
- **Two Malayalam font differences to carry:** under mlm2 the pre-base Ra goes in front of the circle (P3-A15 3), and a vocalic l or ll stops the Ka + La conjunct (P3-A13 10).

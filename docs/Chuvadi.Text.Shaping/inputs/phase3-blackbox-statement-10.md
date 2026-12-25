# HarfBuzz black-box statement 10: Telugu and Kannada (P3-A4 to P3-A8, D-415 phase 3)

**From:** the Phase B test chat (Bench), 14 December 2026. **For:** the D-415 author chat, via the coordinator. Bench sequence number **10**.
**Answers:** `phase3-blackbox-questions-author-2.md` (SHA-256 `d93af24a6470d6d373a4a0344f64607c73fac1f60ea15d02f8f64e3edb4b3a54`, checked).
**Method:** clean-room, behaviour only. Everything comes from shaping the fonts, switching single features off, and reading the fonts' own GSUB/GDEF tables. That's font data, not implementation code; no implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; **cluster level 0** for every output.
- Fonts from `d415-phase3-south-fonts.zip` (`a4eac339…50db0c2`), both matching the question file: `LiPi-Sans-Telugu.woff2` `626f4847…76e7a6` (unwrapped sfnt `1c2c419c…9070d6`; script `Telu`, font script `tel2`) and `LiPi-Sans-Kannada.woff2` `a0190229…461e0a1` (unwrapped sfnt `b97bd0b7…4d3703a9`; script `Knda`, font script `knd2`). Each was unwrapped keeping its own `head` timestamp.
- **Coverage:** every input character is in its font's cmap; no `.notdef`. ZWJ and ZWNJ come out as the zero-width `space` glyph (3).
- **Per-character view:** a second shaping at the per-character cluster level, listing each glyph in output order as `glyph-id name ← source characters`. Inserted dotted circles (Telugu 777, Kannada 655) are labelled as inserted.
- **Controls** follow each group. They aren't part of the question set.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units.

## P3-A4. Ra + halant + ZWJ + consonant

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Telugu | `0C30 0C4D 200D 0C15` | `23:0:522:0:0 716:0:565:0:0` | no |
| 2 | Telugu | `0C30 0C4D 200D 0C15 0C3F` | `183:0:522:0:0 716:0:565:0:0` | no |
| 3 | Telugu | `0C30 0C4D 200D 0C15 0C4D 0C37` | `110:0:522:0:0 716:0:565:0:0` | no |
| 4 | Telugu | `0C30 0C4D 200C 0C15` | `137:0:593:0:0 3:2:0:0:0 23:3:522:0:0` | no |
| 5 | Telugu | `0C30 0C4D 0C15` | `49:0:580:0:0 917:0:483:0:0` | no |
| 6 | Telugu | `0C15 0C4D 200D 0C30` | `111:0:522:0:0 3:0:0:0:0 49:3:593:0:0` | no |
| 7 | Kannada | `0CB0 0CCD 200D 0C95` | `49:0:651:0:0 3:0:0:0:0 104:0:175:0:0` | no |
| 8 | Kannada | `0CB0 0CCD 200D 0C95 0CBF` | `276:0:651:0:0 3:0:0:0:0 104:0:175:0:0` | no |
| 9 | Kannada | `0CB0 0CCD 200C 0C95` | `240:0:964:0:0 3:2:0:0:0 23:3:574:0:0` | no |
| 10 | Kannada | `0CB0 0CCD 0C95` | `23:0:574:0:0 99:0:567:0:0` | no |

- **P3-A4.1** `0C30 0C4D 200D 0C15`. Ka (23), then **716 `rephtelu`**, one cluster. **A reph does form.** It's made by `rphf` (switching `rphf` off removes it); the font's `rphf` lookup 60 is a ligature of **Ra + virama + U+200D**. Its glyph comes after Ka.
  - *Per-character:* 23 `katelu` ← 0C15; 716 `rephtelu` ← 0C30+0C4D+200D
- **P3-A4.2** `0C30 0C4D 200D 0C15 0C3F`. Ka + i as one glyph (183 `kivoweltelu`), then the reph (716). One cluster.
  - *Per-character:* 183 `kivoweltelu` ← 0C15+0C3F; 716 `rephtelu` ← 0C30+0C4D+200D
- **P3-A4.3** `0C30 0C4D 200D 0C15 0C4D 0C37`. The Ka + Ssa conjunct (110 `kassatelu`), then the reph. One cluster.
  - *Per-character:* 110 `kassatelu` ← 0C15+0C4D+0C37; 716 `rephtelu` ← 0C30+0C4D+200D
- **P3-A4.4** `0C30 0C4D 200C 0C15`. **No reph.** Ra + virama as 137 `rahalanttelu` (cluster 0), ZWNJ (cluster 2), Ka on its own (cluster 3).
  - *Per-character:* 137 `rahalanttelu` ← 0C30+0C4D; 3 `space` ← 200C; 23 `katelu` ← 0C15
- **P3-A4.5** `0C30 0C4D 0C15`. **No reph.** **Ra is the base** (49), and Ka takes its below/post form (917 `kapostscripttelu`, made by `blwf` lookup 61, virama + Ka). One cluster.
  - *Per-character:* 49 `ratelu` ← 0C30; 917 `kapostscripttelu` ← 0C4D+0C15
- **P3-A4.6** `0C15 0C4D 200D 0C30`. Ka + virama as 111 `kahalanttelu`, ZWJ, then Ra **full** in its own cluster 3. No below form for Ra (Ka + H + Ra without the ZWJ gives Ka + the below form 613 `karasubscripttelu`, control 6).
  - *Per-character:* 111 `kahalanttelu` ← 0C15+0C4D; 3 `space` ← 200D; 49 `ratelu` ← 0C30
- **P3-A4.7** `0CB0 0CCD 200D 0C95`. Ra (49) as the **base**, ZWJ, then **104 `kasubscriptknda`**, all one cluster. **No reph.** Glyph 104 is made by `blwf` (switching `blwf` off removes it); the font's `blwf` lookup 162 is virama + Ka, matched across the ZWJ. Kannada's `rphf` lookup 161 is plain Ra + virama.
  - *Per-character:* 49 `raknda` ← 0CB0; 3 `space` ← 200D+0C95; 104 `kasubscriptknda` ← 0CCD
- **P3-A4.8** `0CB0 0CCD 200D 0C95 0CBF`. Ra + i as one glyph (276 `rivowelknda`), ZWJ, subjoined Ka (104). One cluster.
  - *Per-character:* 276 `rivowelknda` ← 0CB0; 3 `space` ← 200D+0C95+0CBF; 104 `kasubscriptknda` ← 0CCD
- **P3-A4.9** `0CB0 0CCD 200C 0C95`. **No reph.** Ra + virama as 240 `raviramaknda` (cluster 0), ZWNJ (cluster 2), Ka on its own (cluster 3).
  - *Per-character:* 240 `raviramaknda` ← 0CB0+0CCD; 3 `space` ← 200C; 23 `kaknda` ← 0C95
- **P3-A4.10** `0CB0 0CCD 0C95`. **Reph:** Ka (23), then 99 `rephknda` (made by `rphf`). One cluster.
  - *Per-character:* 23 `kaknda` ← 0C95; 99 `rephknda` ← 0CB0+0CCD

**Controls for P3-A4:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Telugu | `0C30 0C4D 200D 0C30` | Ra H ZWJ Ra | `49:0:593:0:0 716:0:565:0:0` | no |
| 2 | Telugu | `0C30 0C4D 200D 0C2E` | Ra H ZWJ Ma | `47:0:1058:0:0 716:0:565:0:0` | no |
| 3 | Telugu | `0C30 0C4D 200D` | Ra H ZWJ at the end | `716:0:565:0:0` | no |
| 4 | Telugu | `0C30 0C4D 200D 0C15 0C4D 0C37 0C3F` | row 3 + i | `218:0:522:0:0 716:0:565:0:0` | no |
| 5 | Telugu | `0C30 0C4D 0C15 0C3F` | row 5 + i | `209:0:580:0:0 917:0:483:0:0` | no |
| 6 | Telugu | `0C15 0C4D 0C30` | Ka H Ra (no ZWJ) | `23:0:522:0:0 613:0:0:0:0` | no |
| 7 | Telugu | `0C15 0C4D 200D 0C16` | Ka H ZWJ Kha | `111:0:522:0:0 3:0:0:0:0 24:3:755:0:0` | no |
| 8 | Kannada | `0CB0 0CCD 200D 0CB0` | Ra H ZWJ Ra | `49:0:651:0:0 3:0:0:0:0 130:0:134:0:0` | no |
| 9 | Kannada | `0CB0 0CCD 200D 0C95 0CCD 0CB7` | Ra H ZWJ Ka H Ssa | `49:0:651:0:0 3:0:0:0:0 104:0:175:0:0 413:3:465:0:0` | no |
| 10 | Kannada | `0CB0 0CCD 0C95 0CBF` | row 10 + i | `252:0:574:0:0 99:0:567:0:0` | no |
| 11 | Kannada | `0C95 0CCD 0CB0` | Ka H Ra | `23:0:574:0:0 130:0:134:0:0` | no |
| 12 | Kannada | `0C95 0CCD 200D 0C96` | Ka H ZWJ Kha | `214:0:887:0:0 24:3:849:0:0` | no |
| 13 | Kannada | `0CB0 0CCD 200D` | Ra H ZWJ at the end | `240:0:964:0:0 3:0:0:0:0` | no |

**Rule observed for P3-A4:**

- **The two fonts build the reph differently, and the outputs follow the fonts.**
  - **Telugu:** the font's `rphf` ligature is **Ra + virama + U+200D**. So Ra + H + ZWJ **makes** the reph, which goes after the base and any conjunct or vowel ligature (1–3, controls 1–4), even with nothing after it (control 3). Without the ZWJ there's **no reph**: Ra stays the base and the next consonant takes its `blwf` form (5, control 5). With ZWNJ, Ra + H is a separate syllable (4).
  - **Kannada:** the font's `rphf` is **Ra + virama**, so the reph forms **without** a joiner (10, control 10). **A ZWJ stops it**, and then Ra stays the base and the next consonant takes its `blwf` form through the ZWJ (7, 8; control 9). With ZWNJ, Ra + virama is a separate syllable (9).
- **Ra + H + ZWJ + C isn't like Ka + H + ZWJ + C.** After Ka + H + ZWJ, the next consonant is its own base, in a new cluster, in both scripts (6; controls 7, 12). After Ra + H + ZWJ, it never is: it's either the base under a Telugu reph or a below form under a Kannada Ra.
- Kannada's ZWJ glyph `uni200D` is a GDEF mark (class 3), but it makes no difference here: a test-only copy with it unclassified gives the same outputs for 7 and 8.

## P3-A5. A halant on the dotted circle, then two consonants

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Kannada | `0CCD 0CB6 0CCD 0CDE` | `655:0:561:0:0 135:0:202:0:0 416:0:465:0:0` | **yes**, glyph position 1 |
| 2 | Kannada | `0CCD 0CB6 0CCD 0CB5` | `655:0:561:0:0 135:0:202:0:0 411:0:454:0:0` | **yes**, glyph position 1 |
| 3 | Kannada | `0CCD 0C95 0CCD 0C95` | `655:0:561:0:0 104:0:175:0:0 381:0:273:0:0` | **yes**, glyph position 1 |
| 4 | Kannada | `0CCD 0CB6 0CCD 0CB6 0CCD 0CB6` | `655:0:561:0:0 135:0:202:0:0 412:0:296:0:0 412:0:296:0:0` | **yes**, glyph position 1 |
| 5 | Kannada | `0CCD 0CB6` | `655:0:561:0:0 135:0:202:0:0` | **yes**, glyph position 1 |
| 6 | Telugu | `0C4D 0C31 0C4D 0C2B` | `777:0:578:0:0 531:0:0:2:0 952:0:601:0:0` | **yes**, glyph position 1 |
| 7 | Telugu | `0C4D 0C15 0C4D 0C37` | `777:0:578:0:0 535:0:0:-86:0` | **yes**, glyph position 1 |
| 8 | Telugu | `0C4D 0C37 0C4D 0C37 0C3F` | `777:0:578:0:0 61:0:0:0:0 533:0:0:-12:0 581:0:534:0:0` | **yes**, glyph position 1 |

- **P3-A5.1** `0CCD 0CB6 0CCD 0CDE`. **Circle inserted**, then subjoined Sha (135 `shasubscriptknda`) and subjoined Fa/Lla in its alternate form (416 `fasubscriptaltknda`). All cluster 0. **The circle takes both.**
  - *Per-character:* 655 `uni25CC` ← (inserted dotted circle); 135 `shasubscriptknda` ← 0CCD+0CB6; 416 `fasubscriptaltknda` ← 0CCD+0CDE
- **P3-A5.2** `0CCD 0CB6 0CCD 0CB5`. Circle, subjoined Sha (135), subjoined Va alternate (411 `vasubscriptaltknda`). Cluster 0.
  - *Per-character:* 655 `uni25CC` ← (inserted dotted circle); 135 `shasubscriptknda` ← 0CCD+0CB6; 411 `vasubscriptaltknda` ← 0CCD+0CB5
- **P3-A5.3** `0CCD 0C95 0CCD 0C95`. Circle, subjoined Ka (104), subjoined Ka alternate (381 `kasubscriptaltknda`). Cluster 0.
  - *Per-character:* 655 `uni25CC` ← (inserted dotted circle); 104 `kasubscriptknda` ← 0CCD+0C95; 381 `kasubscriptaltknda` ← 0CCD+0C95
- **P3-A5.4** `0CCD 0CB6 0CCD 0CB6 0CCD 0CB6`. Circle, subjoined Sha (135), then **two** `shasubscriptaltknda` (412). The circle takes all three. Cluster 0.
  - *Per-character:* 655 `uni25CC` ← (inserted dotted circle); 135 `shasubscriptknda` ← 0CCD+0CB6; 412 `shasubscriptaltknda` ← 0CCD+0CB6; 412 `shasubscriptaltknda` ← 0CCD+0CB6
- **P3-A5.5** `0CCD 0CB6`. Circle + subjoined Sha (135). Cluster 0.
  - *Per-character:* 655 `uni25CC` ← (inserted dotted circle); 135 `shasubscriptknda` ← 0CCD+0CB6
- **P3-A5.6** `0C4D 0C31 0C4D 0C2B`. Circle, subjoined Rra (531 `rrasubscripttelu`, x +2), Pha's spacing post form (952 `phapostscripttelu.spacing`). Cluster 0. The circle takes both.
  - *Per-character:* 777 `uni25CC` ← (inserted dotted circle); 531 `rrasubscripttelu` ← 0C4D+0C31; 952 `phapostscripttelu.spacing` ← 0C4D+0C2B
- **P3-A5.7** `0C4D 0C15 0C4D 0C37`. Circle, then **one ligature** of the two subjoined forms (535 `kassasubscripttelu`, x −86). Cluster 0.
  - *Per-character:* 777 `uni25CC` ← (inserted dotted circle); 535 `kassasubscripttelu` ← 0C4D+0C15+0C4D+0C37
- **P3-A5.8** `0C4D 0C37 0C4D 0C37 0C3F`. Circle, the i (61) on the circle, subjoined Ssa (533, x −12), Ssa's spacing form (581). Cluster 0.
  - *Per-character:* 777 `uni25CC` ← (inserted dotted circle); 61 `ivowelsigntelu` ← 0C3F; 533 `ssasubscripttelu` ← 0C4D+0C37; 581 `ssasubscripttelu.spacing` ← 0C4D+0C37

**Controls for P3-A5:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Kannada | `0C95 0CCD 0CB6 0CCD 0CDE` | row 1 with Ka as the base | `23:0:574:0:0 135:0:202:0:0 416:0:465:0:0` | no |
| 2 | Kannada | `0C95 0CCD 0C95 0CCD 0C95` | row 3 with Ka as the base | `23:0:574:0:0 104:0:175:0:0 381:0:273:0:0` | no |
| 3 | Kannada | `0C95 0CCD 0CB6 0CCD 0CB6 0CCD 0CB6` | row 4 with Ka as the base | `23:0:574:0:0 135:0:202:0:0 412:0:296:0:0 412:0:296:0:0` | no |
| 4 | Kannada | `00A0 0CCD 0CB6 0CCD 0CDE` | row 1 with NBSP as the base | `656:0:288:0:0 135:0:202:0:0 416:0:465:0:0` | no |
| 5 | Kannada | `0CCD 0CB6 0CCD 0CDE 0C83` | the corpus line, with the visarga | `655:0:561:0:0 135:0:202:0:0 416:0:433:0:0 7:0:305:0:0` | **yes**, glyph position 1 |
| 6 | Telugu | `0C15 0C4D 0C31 0C4D 0C2B` | row 6 with Ka as the base | `23:0:522:0:0 531:0:0:46:0 952:0:601:0:0` | no |
| 7 | Telugu | `0C15 0C4D 0C37 0C4D 0C37 0C3F` | row 8 with Ka as the base | `218:0:522:0:0 581:0:534:0:0` | no |
| 8 | Telugu | `0C4D 0C31 0C4D 0C2B 0C3F` | the corpus line `0C4D 0C31 0C4D 0C2B 0C3F` | `777:0:578:0:0 61:0:0:0:0 531:0:0:2:0 952:0:601:0:0` | **yes**, glyph position 1 |
| 9 | Telugu | `0C4D 0C31` | halant + Rra | `777:0:578:0:0 531:0:0:2:0` | **yes**, glyph position 1 |

**Rule observed for P3-A5:**

- **In Telugu and Kannada, the circle after a leading halant takes every following halant + consonant**, the same as a real consonant base. With Ka or NBSP as the base, the same glyphs follow the base (controls 1–4, 6, 7). The second and later consonants take the font's `…subscriptalt` (Kannada) or `.spacing` (Telugu) forms, as they do after Ka.
- This differs from the north-script finding in statement 7 K1, where only one consonant attached. That's what these fonts' forms give in these two scripts, not a different circle rule: here, a second or third consonant has a below or post form after another one. A vowel sign or a visarga after them stays in the same cluster (8, controls 5, 8).

## P3-A6. Sign order on a dotted circle (Telugu)

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Telugu | `0C55 0C3C` | `777:0:578:0:0 77:0:0:0:0 109:0:0:-305:0` | **yes**, glyph position 1 |
| 2 | Telugu | `0C3C 0C55` | `777:0:578:0:0 77:0:0:0:0 109:0:0:-305:0` | **yes**, glyph position 1 |
| 3 | Telugu | `0C15 0C55 0C3C` | `23:0:522:0:0 77:0:0:0:0 109:0:0:-261:0` | no |
| 4 | Telugu | `0C15 0C3F 0C3C` | `183:0:522:0:0 109:0:0:-261:0` | no |
| 5 | Telugu | `0C3F 0C3C` | `777:0:578:0:0 61:0:0:0:0 109:0:0:-305:0` | **yes**, glyph position 1 |

- **P3-A6.1** `0C55 0C3C`. **Circle inserted**, then the length mark (77 `lengthmarktelu`), then the nukta (109, x −305).
  - *Per-character:* 777 `uni25CC` ← (inserted dotted circle); 77 `lengthmarktelu` ← 0C55; 109 `nuktatelu` ← 0C3C
- **P3-A6.2** `0C3C 0C55`. **The same glyph order as row 1**: circle, length mark, nukta. The nukta, typed first, still comes **after** the length mark. Per-character, the circle and the length mark are cluster 1 and the nukta cluster 0.
  - *Per-character:* 777 `uni25CC` ← (inserted dotted circle); 77 `lengthmarktelu` ← 0C55; 109 `nuktatelu` ← 0C3C
- **P3-A6.3** `0C15 0C55 0C3C`. Ka, length mark, nukta (x −261). No circle.
  - *Per-character:* 23 `katelu` ← 0C15; 77 `lengthmarktelu` ← 0C55; 109 `nuktatelu` ← 0C3C
- **P3-A6.4** `0C15 0C3F 0C3C`. Ka + i as one glyph (183 `kivoweltelu`), then the nukta (x −261).
  - *Per-character:* 183 `kivoweltelu` ← 0C15+0C3F; 109 `nuktatelu` ← 0C3C
- **P3-A6.5** `0C3F 0C3C`. Circle inserted, the i (61), then the nukta (x −305).
  - *Per-character:* 777 `uni25CC` ← (inserted dotted circle); 61 `ivowelsigntelu` ← 0C3F; 109 `nuktatelu` ← 0C3C

**Controls for P3-A6:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Telugu | `0C15 0C3C 0C55` | Ka + nukta + length mark | `23:0:522:0:0 77:0:0:0:0 109:0:0:-261:0` | no |
| 2 | Telugu | `0C15 0C3C 0C3F` | Ka + nukta + i | `23:0:522:0:0 109:0:0:-261:0 61:0:0:0:0` | no |
| 3 | Telugu | `0C15 0C3C` | Ka + nukta | `23:0:522:0:0 109:0:0:-261:0` | no |
| 4 | Telugu | `0C15 0C56 0C3C` | Ka + ai length mark + nukta | `23:0:522:0:0 78:0:0:0:0 109:0:0:-261:0` | no |
| 5 | Telugu | `0C15 0C3C 0C56` | Ka + nukta + ai length mark | `23:0:522:0:0 78:0:0:0:0 109:0:0:-261:0` | no |
| 6 | Telugu | `0C15 0C41 0C3C` | Ka + u + nukta | `23:0:522:0:0 63:0:346:0:0 109:0:0:-607:0` | no |
| 7 | Telugu | `0C15 0C3C 0C41` | Ka + nukta + u | `23:0:522:0:0 109:0:0:-261:0 63:0:346:0:0` | no |
| 8 | Telugu | `0C7D 0C55 0C3C 0C61` | the corpus line `0C7D 0C55 0C3C 0C61` | `105:0:598:0:0 777:0:578:0:0 77:0:0:0:0 109:0:0:-305:0 84:3:1227:0:0` | **yes**, glyph position 2 |
| 9 | Telugu | `0C55` | length mark alone | `777:0:578:0:0 77:0:0:0:0` | **yes**, glyph position 1 |
| 10 | Telugu | `0C3C` | nukta alone | `777:0:578:0:0 109:0:0:-305:0` | **yes**, glyph position 1 |

**Rule observed for P3-A6:**

- **The output order isn't the input order, and the nukta goes last.** The Telugu length mark (U+0C55) and ai length mark (U+0C56) always come **before** the nukta, whichever was typed first (1, 2; controls 1, 4, 5), on a circle or on a consonant.
- With the i (U+0C3F) and the u (U+0C41), the order is the input order: i or u then nukta (4, 5; control 6), and nukta then i or u (controls 2, 7).
- So on a circle, length mark + nukta and nukta + length mark give the **same** glyph order: circle, length mark, nukta. The corpus line `0C7D 0C55 0C3C 0C61` shows the same order (control 8).

## P3-A7. Kannada U+0CF1 and U+0CF2 with other signs

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Kannada | `0CF1 0C82` | `97:0:531:0:0 655:0:561:0:0 6:0:550:0:0` | **yes**, glyph position 2 |
| 2 | Kannada | `0CF1 0C83` | `97:0:531:0:0 655:0:561:0:0 7:0:305:0:0` | **yes**, glyph position 2 |
| 3 | Kannada | `0CF2 0C81` | `98:0:752:0:0 655:0:561:0:0 5:0:0:0:0` | **yes**, glyph position 2 |
| 4 | Kannada | `0CF1 0CBC` | `97:0:531:0:0 655:0:561:0:0 58:0:0:0:0` | **yes**, glyph position 2 |
| 5 | Kannada | `0CF1 0CCD` | `97:0:531:0:0 655:0:561:0:0 76:0:313:0:0` | **yes**, glyph position 2 |
| 6 | Kannada | `0CF1 0CCD 0C95` | `97:0:531:0:0 655:0:561:0:0 104:0:175:0:0` | **yes**, glyph position 2 |
| 7 | Kannada | `0CF1 0CC1` | `97:0:531:0:0 655:0:561:0:0 63:0:364:0:0` | **yes**, glyph position 2 |

- **P3-A7.1** `0CF1 0C82`. **Circle inserted** after U+0CF1; the anusvara goes on the circle.
  - *Per-character:* 97 `uni0CF1` ← 0CF1; 655 `uni25CC` ← (inserted dotted circle); 6 `anusvaraknda` ← 0C82
- **P3-A7.2** `0CF1 0C83`. **Circle inserted**; the visarga goes on it.
  - *Per-character:* 97 `uni0CF1` ← 0CF1; 655 `uni25CC` ← (inserted dotted circle); 7 `visargaknda` ← 0C83
- **P3-A7.3** `0CF2 0C81`. **Circle inserted** after U+0CF2; the candrabindu goes on it.
  - *Per-character:* 98 `uni0CF2` ← 0CF2; 655 `uni25CC` ← (inserted dotted circle); 5 `candrabinduknda` ← 0C81
- **P3-A7.4** `0CF1 0CBC`. **Circle inserted**; the nukta goes on it.
  - *Per-character:* 97 `uni0CF1` ← 0CF1; 655 `uni25CC` ← (inserted dotted circle); 58 `nuktaknda` ← 0CBC
- **P3-A7.5** `0CF1 0CCD`. **Circle inserted**; the virama goes on it.
  - *Per-character:* 97 `uni0CF1` ← 0CF1; 655 `uni25CC` ← (inserted dotted circle); 76 `viramaknda` ← 0CCD
- **P3-A7.6** `0CF1 0CCD 0C95`. **Circle inserted**, then subjoined Ka (104) on it: the halant + consonant attach to the circle, not to U+0CF1.
  - *Per-character:* 97 `uni0CF1` ← 0CF1; 655 `uni25CC` ← (inserted dotted circle); 104 `kasubscriptknda` ← 0CCD+0C95
- **P3-A7.7** `0CF1 0CC1`. **Circle inserted**; the u goes on it (the control in the question).
  - *Per-character:* 97 `uni0CF1` ← 0CF1; 655 `uni25CC` ← (inserted dotted circle); 63 `uvowelsignknda` ← 0CC1

**Controls for P3-A7:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Kannada | `0CBD 0C82` | avagraha + anusvara | `59:0:446:0:0 6:0:550:0:0` | no |
| 2 | Kannada | `0CBD 0CC1` | avagraha + u | `59:0:446:0:0 655:0:561:0:0 63:0:364:0:0` | **yes**, glyph position 2 |
| 3 | Kannada | `0CF1` | U+0CF1 alone | `97:0:531:0:0` | no |
| 4 | Kannada | `0CF2 0CC1` | U+0CF2 + u | `98:0:752:0:0 655:0:561:0:0 63:0:364:0:0` | **yes**, glyph position 2 |
| 5 | Kannada | `0CF1 0CF3` | U+0CF1 + U+0CF3 | `97:0:531:0:0 655:0:561:0:0 101:0:312:0:0` | **yes**, glyph position 2 |
| 6 | Kannada | `0CF2 0C82` | U+0CF2 + anusvara | `98:0:752:0:0 655:0:561:0:0 6:0:550:0:0` | **yes**, glyph position 2 |
| 7 | Kannada | `0CBD 0CCD 0C95` | avagraha + halant + Ka | `59:0:446:0:0 655:0:561:0:0 104:0:175:0:0` | **yes**, glyph position 2 |

**Rule observed for P3-A7:**

- **U+0CF1 and U+0CF2 take no sign at all.** Every sign after them gets an inserted dotted circle: anusvara, visarga, candrabindu, nukta, virama, halant + consonant, U+0CF3, and vowel signs (1–7; controls 4–6).
- **So they aren't like the avagraha.** The Kannada avagraha (U+0CBD) takes the anusvara with no circle (control 1). It gets a circle only for a vowel sign or a halant (controls 2, 7).

## P3-A8. ZWNJ, then a candrabindu (Kannada)

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Kannada | `0CA2 0C82 0CF3 200C 0C81` | `36:0:768:0:0 3:0:0:0:0 6:0:550:0:0 101:0:312:0:0 655:3:561:0:0 5:3:0:0:0` | **yes**, glyph position 5 |
| 2 | Kannada | `0CA2 0C82 200C 0C81` | `36:0:768:0:0 3:0:0:0:0 6:0:550:0:0 655:2:561:0:0 5:2:0:0:0` | **yes**, glyph position 4 |
| 3 | Kannada | `0CA2 200C 0C81` | `36:0:768:0:0 3:1:0:0:0 5:1:0:-108:235` | no |
| 4 | Kannada | `0CA2 0C82 0CF3 0C81` | `36:0:768:0:0 6:0:550:0:0 101:0:312:0:0 655:0:561:0:0 5:0:0:0:0` | **yes**, glyph position 4 |

- **P3-A8.1** `0CA2 0C82 0CF3 200C 0C81`. Ddha (36), the **ZWNJ glyph moved in front of the anusvara**, anusvara (6), U+0CF3 (101 `anusvaraaboverightknda`), then a **circle inserted** with the candrabindu on it. **The circle and candrabindu are in cluster 3, the ZWNJ's index**, as in the corpus; the rest is cluster 0.
  - *Per-character:* 36 `ddhaknda` ← 0CA2; 3 `space` ← 200C; 6 `anusvaraknda` ← 0C82; 101 `anusvaraaboverightknda` ← 0CF3; 655 `uni25CC` ← (inserted dotted circle); 5 `candrabinduknda` ← 0C81
- **P3-A8.2** `0CA2 0C82 200C 0C81`. Ddha, ZWNJ glyph, anusvara (cluster 0), then **circle + candrabindu in cluster 2**, the ZWNJ's index again.
  - *Per-character:* 36 `ddhaknda` ← 0CA2; 3 `space` ← 200C; 6 `anusvaraknda` ← 0C82; 655 `uni25CC` ← (inserted dotted circle); 5 `candrabinduknda` ← 0C81
- **P3-A8.3** `0CA2 200C 0C81`. **No circle.** Ddha (cluster 0), then ZWNJ + candrabindu in **cluster 1**, with the candrabindu positioned on Ddha (−108, +235), as without the ZWNJ (control 3).
  - *Per-character:* 36 `ddhaknda` ← 0CA2; 3 `space` ← 200C; 5 `candrabinduknda` ← 0C81
- **P3-A8.4** `0CA2 0C82 0CF3 0C81`. Ddha, anusvara, U+0CF3, then a **circle inserted** with the candrabindu, **all cluster 0**. Without the ZWNJ, the circle and candrabindu stay in the syllable's cluster.
  - *Per-character:* 36 `ddhaknda` ← 0CA2; 6 `anusvaraknda` ← 0C82; 101 `anusvaraaboverightknda` ← 0CF3; 655 `uni25CC` ← (inserted dotted circle); 5 `candrabinduknda` ← 0C81

**Controls for P3-A8:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Kannada | `0CA2 0C82 0C81` | anusvara + candrabindu, no ZWNJ | `36:0:768:0:0 5:0:0:-108:235 6:0:550:0:0` | no |
| 2 | Kannada | `0CA2 0C82 200D 0C81` | anusvara + ZWJ + candrabindu | `36:0:768:0:0 6:0:550:0:0 655:0:561:0:0 3:0:0:0:0 5:0:0:0:0` | **yes**, glyph position 3 |
| 3 | Kannada | `0CA2 0C81` | candrabindu directly | `36:0:768:0:0 5:0:0:-108:235` | no |
| 4 | Kannada | `0CA2 0C82 0CF3` | anusvara + U+0CF3, nothing after | `36:0:768:0:0 6:0:550:0:0 101:0:312:0:0` | no |
| 5 | Kannada | `0CA2 0C82 0CF3 200C` | the same + ZWNJ at the end | `36:0:768:0:0 3:0:0:0:0 6:0:550:0:0 101:0:312:0:0` | no |
| 6 | Kannada | `0CA2 0C82 200C 0CC1` | anusvara + ZWNJ + u | `36:0:768:0:0 3:0:0:0:0 6:0:550:0:0 655:2:561:0:0 63:2:364:0:0` | **yes**, glyph position 4 |
| 7 | Kannada | `0CA2 200C 0C82` | ZWNJ + anusvara | `36:0:768:0:0 3:1:0:0:0 6:1:550:0:0` | no |

**Rule observed for P3-A8:**

- **At cluster level 0, a circle inserted after a ZWNJ is in the ZWNJ's cluster, not cluster 0** (1, 2; control 6 with a vowel sign too). Without the ZWNJ it's in cluster 0 (4). With ZWJ in its place, the circle and the candrabindu stay in cluster 0 (control 2). So the corpus's cluster 3 is the ZWNJ's own index.
- **The ZWNJ glyph is moved to sit right after the base**, in front of the anusvara and U+0CF3, even when the ZWNJ is typed last (1, 2; controls 5, 6). This is glyph order only: the ZWNJ keeps its own index per character.
- **When does a candrabindu need a circle?** After U+0CF3 it always does (4). After the anusvara it doesn't: the candrabindu is reordered in front of the anusvara (control 1). With a ZWJ or ZWNJ between them it does (2; control 2). Directly on the consonant, it doesn't (3; control 3).

## Notes for the author chat

- **P3-A4:** what separates the two scripts is each font's `rphf`: Telugu's needs the ZWJ, Kannada's doesn't. I can't tell from these fonts whether the shaper treats the two scripts differently beyond that.
- **P3-A5:** the circle taking two or three consonants matches what Ka takes in these fonts. It's not a special circle rule.
- **P3-A6:** the nukta-last order includes the ai length mark too. Your nukta-first order disagrees with the reference for both length marks.
- **P3-A8:** cluster 3 in the corpus is right. A circle after a ZWNJ takes the ZWNJ's cluster.

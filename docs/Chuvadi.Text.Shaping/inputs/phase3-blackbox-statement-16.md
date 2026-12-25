# HarfBuzz black-box statement 16: modifier counts outside Kannada, and a joiner after a vowel sign (Q8, Q9; Text.Shaping phase 3, round 5)

**From:** the Phase B test chat (Bench), 14 December 2026. **For:** the Text.Shaping chat, via the coordinator (D-518). Bench sequence number **16**.
**Answers:** `phase3-blackbox-questions-5.md` (SHA-256 `2690a4620b46ad28d2fa3f8eabf88a483720586813a9007bca7085fb752d9da4`, checked).
**Method:** clean-room, behaviour only, observed by shaping the fonts. No implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; the script set explicitly; **cluster level 0**.
- Fonts at the statement-13 hashes (sfnt; each WOFF2 unwrapped keeping its own `head` timestamp): Devanagari `2901c438…83693f6`, Bengali `8903cf05…3cfd647`, Gujarati `3a863a0c…442a9f9`, Gurmukhi `38175231…78061ec`, Odia `44719d51…4c486`, Telugu `1c2c419c…9070d6`, Kannada `b97bd0b7…4d3703a9`, Malayalam `c2793d6e…bfe0df` (mlm2) and OldTags `d55ad3f2…7952c40` (mlym), Tamil `f39226a1…19ad0e`. **The Malayalam row was run with both fonts.** No `.notdef` anywhere.
- **Per-character view:** a second shaping at the per-character cluster level, listing each glyph as `glyph-id name ← source characters`. Inserted circles are labelled as inserted.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units.

## Q8. Three modifiers in the other scripts

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0915 0902 0902 0902` | `56:0:768:0:0 100:0:0:-221:0 100:0:0:-221:0 789:0:510:0:0 100:0:0:6:0` | **yes**, glyph position 4 |
| 2 | Devanagari | `0915 0901 0902 0903` | `56:0:768:0:0 101:0:0:-208:0 100:0:0:-221:0 789:0:510:0:0 102:0:202:0:0` | **yes**, glyph position 4 |
| 3 | Bengali | `0995 0982 0982 0982` | `25:0:807:0:0 11:0:438:0:0 11:0:438:0:0 6:0:510:0:0 11:0:438:0:0` | **yes**, glyph position 4 |
| 4 | Gujarati | `0A95 0A82 0A82 0A82` | `21:0:511:0:0 701:0:0:-122:0 5:0:0:-22:0 736:0:510:0:0 5:0:0:-4:0` | **yes**, glyph position 4 |
| 5 | Odia | `0B15 0B02 0B02 0B02` | `871:0:752:0:0 6:0:304:0:0 6:0:304:0:0 105:0:800:0:0 6:0:304:0:0` | **yes**, glyph position 4 |
| 6 | Gurmukhi | `0A15 0A02 0A02 0A02` | `17:0:622:0:0 5:0:0:-19:0 5:0:0:-19:0 278:0:566:0:0 5:0:0:-153:0` | **yes**, glyph position 4 |
| 7 | Telugu | `0C15 0C02 0C02 0C02` | `23:0:522:0:0 6:0:507:0:0 6:0:507:0:0 777:0:578:0:0 6:0:507:0:0` | **yes**, glyph position 4 |
| 8 | Telugu | `0C15 0C01 0C02 0C03` | `23:0:522:0:0 5:0:298:0:0 6:0:507:0:0 777:0:578:0:0 7:0:296:0:0` | **yes**, glyph position 4 |
| 9 (mlm2) | Malayalam (mlm2) | `0D15 0D02 0D02 0D02` | `23:0:1038:0:0 6:0:453:0:0 6:0:453:0:0 363:0:562:0:0 6:0:453:0:0` | **yes**, glyph position 4 |
| 9 (mlym) | Malayalam OldTags (mlym) | `0D15 0D02 0D02 0D02` | `23:0:1038:0:0 6:0:453:0:0 6:0:453:0:0 363:0:562:0:0 6:0:453:0:0` | **yes**, glyph position 4 |
| 10 | Tamil | `0B95 0B82 0B82 0B82` | `18:0:825:0:0 4:0:0:-589:0 4:0:352:-589:0 243:0:562:0:0 4:0:352:-426:0` | **yes**, glyph position 4 |
| 11 | Devanagari | `0915 0902 0902` | `56:0:768:0:0 100:0:0:-221:0 100:0:0:-221:0` | no |

- **Q8.1** `0915 0902 0902 0902`. Ka, two anusvaras on Ka (−221), then a **circle inserted** with the third anusvara on it (6, 0). All cluster 0.
  - *Per-character:* 56 `uni0915` ← 0915; 100 `uni0902` ← 0902; 100 `uni0902` ← 0902; 789 `uni25CC` ← (inserted dotted circle); 100 `uni0902` ← 0902
- **Q8.2** `0915 0901 0902 0903`. Ka, candrabindu (−208), anusvara (−221), then a **circle inserted** with the visarga.
  - *Per-character:* 56 `uni0915` ← 0915; 101 `uni0901` ← 0901; 100 `uni0902` ← 0902; 789 `uni25CC` ← (inserted dotted circle); 102 `uni0903` ← 0903
- **Q8.3** `0995 0982 0982 0982`. Ka, two anusvaras, then a **circle inserted** with the third.
  - *Per-character:* 25 `uni0995` ← 0995; 11 `uni0982` ← 0982; 11 `uni0982` ← 0982; 6 `uni25CC` ← (inserted dotted circle); 11 `uni0982` ← 0982
- **Q8.4** `0A95 0A82 0A82 0A82`. Ka, anusvara in its left form (701), anusvara (−22), then a **circle inserted** with the third (−4, 0).
  - *Per-character:* 21 `kagujr` ← 0A95; 701 `anusvaraleftgujr` ← 0A82; 5 `anusvaragujr` ← 0A82; 736 `uni25CC` ← (inserted dotted circle); 5 `anusvaragujr` ← 0A82
- **Q8.5** `0B15 0B02 0B02 0B02`. Ka, two anusvaras, then a **circle inserted** with the third.
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 6 `uni0B02` ← 0B02; 6 `uni0B02` ← 0B02; 105 `uni25CC` ← (inserted dotted circle); 6 `uni0B02` ← 0B02
- **Q8.6** `0A15 0A02 0A02 0A02`. Ka, two bindis (−19), then a **circle inserted** with the third bindi (−153).
  - *Per-character:* 17 `kaguru` ← 0A15; 5 `bindiguru` ← 0A02; 5 `bindiguru` ← 0A02; 278 `uni25CC` ← (inserted dotted circle); 5 `bindiguru` ← 0A02
- **Q8.7** `0C15 0C02 0C02 0C02`. Ka, two anusvaras, then a **circle inserted** with the third.
  - *Per-character:* 23 `katelu` ← 0C15; 6 `anusvaratelu` ← 0C02; 6 `anusvaratelu` ← 0C02; 777 `uni25CC` ← (inserted dotted circle); 6 `anusvaratelu` ← 0C02
- **Q8.8** `0C15 0C01 0C02 0C03`. Ka, candrabindu, anusvara, then a **circle inserted** with the visarga.
  - *Per-character:* 23 `katelu` ← 0C15; 5 `candrabindutelu` ← 0C01; 6 `anusvaratelu` ← 0C02; 777 `uni25CC` ← (inserted dotted circle); 7 `visargatelu` ← 0C03
- **Q8.9** `0D15 0D02 0D02 0D02`. Both fonts the same: Ka, two anusvaras, then a **circle inserted** with the third.
  - *Per-character (Malayalam (mlm2)):* 23 `kamlym` ← 0D15; 6 `anusvaramlym` ← 0D02; 6 `anusvaramlym` ← 0D02; 363 `uni25CC` ← (inserted dotted circle); 6 `anusvaramlym` ← 0D02
  - *Per-character (Malayalam OldTags (mlym)):* 23 `kamlym` ← 0D15; 6 `anusvaramlym` ← 0D02; 6 `anusvaramlym` ← 0D02; 363 `uni25CC` ← (inserted dotted circle); 6 `anusvaramlym` ← 0D02
- **Q8.10** `0B95 0B82 0B82 0B82`. Ka, anusvara (−589, advance 0), anusvara (−589, **advance 352**), then a **circle inserted** with the third anusvara (−426, advance 352). Only the first anusvara's advance is taken back by `dist` (statement 15).
  - *Per-character:* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82; 4 `anusvaratamil` ← 0B82; 243 `uni25CC` ← (inserted dotted circle); 4 `anusvaratamil` ← 0B82
- **Q8.11** `0915 0902 0902`. No circle: two anusvaras on Ka.
  - *Per-character:* 56 `uni0915` ← 0915; 100 `uni0902` ← 0902; 100 `uni0902` ← 0902

**Controls for Q8:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Devanagari | `0915 0902 0902 0902 0902` | four anusvaras | `56:0:768:0:0 100:0:0:-221:0 100:0:0:-221:0 789:0:510:0:0 100:0:0:6:0 100:0:0:6:0` | **yes**, glyph position 4 |
| 2 | Devanagari | `0915 0903 0903 0903` | three visargas | `56:0:768:0:0 102:0:202:0:0 102:0:202:0:0 789:0:510:0:0 102:0:202:0:0` | **yes**, glyph position 4 |
| 3 | Bengali | `0995 0981 0982 0983` | Bengali candrabindu, anusvara, visarga | `25:0:807:0:0 10:0:0:-361:0 11:0:438:0:0 6:0:510:0:0 12:0:438:0:0` | **yes**, glyph position 4 |
| 4 | Odia | `0B15 0B01 0B02 0B03` | Odia candrabindu, anusvara, visarga | `871:0:752:0:0 852:0:0:-528:0 6:0:304:0:0 105:0:800:0:0 7:0:451:0:0` | **yes**, glyph position 4 |
| 5 | Gujarati | `0A95 0A81 0A82 0A83` | Gujarati candrabindu, anusvara, visarga | `21:0:511:0:0 700:0:0:-122:0 5:0:0:-22:0 736:0:510:0:0 6:0:248:0:0` | **yes**, glyph position 4 |
| 6 | Gurmukhi | `0A15 0A01 0A02 0A03` | Gurmukhi adak bindi, bindi, visarga | `17:0:622:0:0 4:0:0:-20:0 5:0:0:-19:0 278:0:566:0:0 6:0:405:0:0` | **yes**, glyph position 4 |
| 7 | Malayalam (mlm2) | `0D15 0D02 0D03 0D02` | Malayalam anusvara, visarga, anusvara (mlm2) | `23:0:1038:0:0 6:0:453:0:0 7:0:336:0:0 363:0:562:0:0 6:0:453:0:0` | **yes**, glyph position 4 |
| 8 | Tamil | `0B95 0B82 0B83` | Tamil anusvara + visarga | `18:0:825:0:0 4:0:0:-589:0 5:2:896:0:0` | no |
| 9 | Kannada | `0C95 0C82 0C82 0C82` | Kannada three anusvaras (statement 13) | `23:0:574:0:0 6:0:550:0:0 6:0:550:0:0 655:0:561:0:0 6:0:550:0:0` | **yes**, glyph position 4 |
| 10 | Kannada | `0C95 0C82 0C82 0C82 0C82` | Kannada four anusvaras | `23:0:574:0:0 6:0:550:0:0 6:0:550:0:0 655:0:561:0:0 6:0:550:0:0 6:0:550:0:0` | **yes**, glyph position 4 |
| 11 | Telugu | `0C15 0C02 0C02` | Telugu two anusvaras | `23:0:522:0:0 6:0:507:0:0 6:0:507:0:0` | no |
| 12 | Bengali | `0995 0982 0982` | Bengali two anusvaras | `25:0:807:0:0 11:0:438:0:0 11:0:438:0:0` | no |

**Rule observed for Q8:**

- **The two-modifier limit isn't Kannada-only.** In Devanagari, Bengali, Gujarati, Odia, Gurmukhi, Telugu, Malayalam (both fonts), Tamil and Kannada, a syllable keeps **two** modifiers (candrabindu, anusvara, visarga, and Gurmukhi's adak bindi and bindi), in any order and repeated or not. **The third goes on an inserted dotted circle** (1–10; controls 2–7, 9). Two give no circle (11; controls 11, 12).
- **A fourth modifier joins the third on that circle**, with no second circle (controls 1, 10). So the circle's syllable takes modifiers too.
- **R-TS-0128 should apply to every script tested, not just Kannada.**
- **One exception in Tamil:** the visarga U+0B83 isn't counted with the anusvara. Ka + anusvara + visarga gives no circle, and the visarga stands in its **own cluster** (control 8). The Tamil visarga doesn't join the syllable at all.

## Q9. A joiner after a vowel sign, before a modifier

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0915 0941 200D 0901` | `56:0:768:0:0 34:0:0:-221:0 3:0:0:0:0 101:0:0:-208:0` | no |
| 2 | Devanagari | `0915 093F 200D 0901` | `575:0:259:0:0 3:0:0:0:0 56:0:768:0:0 785:0:0:0:0` | no |
| 3 | Devanagari | `0915 0941 200C 0902 0901` | `56:0:768:0:0 34:0:0:-221:0 3:2:0:0:0 100:2:0:-221:0 101:2:0:-208:0` | no |
| 4 | Kannada | `0C95 0CC1 200C 0C81` | `23:0:574:0:0 63:0:364:0:0 3:2:0:0:0 5:2:0:-373:235` | no |
| 5 | Devanagari | `0915 0941 200C 200C 0901` | `56:0:768:0:0 34:0:0:-221:0 3:2:0:0:0 789:3:510:0:0 3:3:0:0:0 101:3:0:10:0` | **yes**, glyph position 4 |

- **Q9.1** `0915 0941 200D 0901`. **No circle.** Ka, u (−221), ZWJ, candrabindu (−208), positioned as on Ka. **All cluster 0**: the ZWJ doesn't start a cluster.
  - *Per-character:* 56 `uni0915` ← 0915; 34 `uni0941` ← 0941; 3 `space` ← 200D; 101 `uni0901` ← 0901
- **Q9.2** `0915 093F 200D 0901`. **No circle.** The i and the candrabindu become **one glyph**, 575 `uni093F0901.04`, in front of Ka, as without the ZWJ (control 4); then ZWJ, Ka, and a zero-width `NullMark` (785) where the candrabindu was. All cluster 0. **The ZWJ doesn't stop the i + candrabindu ligature.** With a ZWNJ instead (control 3), they stay apart: plain i in front, and the candrabindu on Ka in the ZWNJ's cluster 2.
  - *Per-character:* 575 `uni093F0901.04` ← 093F; 3 `space` ← 200D; 56 `uni0915` ← 0915; 785 `NullMark` ← 0901
- **Q9.3** `0915 0941 200C 0902 0901`. **No circle.** Ka, u (cluster 0), then ZWNJ, anusvara (−221) and candrabindu (−208) in **cluster 2**, the ZWNJ's index. Both modifiers stay on Ka.
  - *Per-character:* 56 `uni0915` ← 0915; 34 `uni0941` ← 0941; 3 `space` ← 200C; 100 `uni0902` ← 0902; 101 `uni0901` ← 0901
- **Q9.4** `0C95 0CC1 200C 0C81`. **No circle.** Ka, u (cluster 0), then ZWNJ and candrabindu (−373, +235) in **cluster 2**. The candrabindu is positioned exactly as without the ZWNJ (control 6).
  - *Per-character:* 23 `kaknda` ← 0C95; 63 `uvowelsignknda` ← 0CC1; 3 `space` ← 200C; 5 `candrabinduknda` ← 0C81
- **Q9.5** `0915 0941 200C 200C 0901`. **Circle inserted.** Ka, u, the first ZWNJ (cluster 2), then a dotted circle, the second ZWNJ and the candrabindu on the circle (10, 0), in **cluster 3**, the second ZWNJ's index. **Two ZWNJs break the syllable.**
  - *Per-character:* 56 `uni0915` ← 0915; 34 `uni0941` ← 0941; 3 `space` ← 200C; 789 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200C; 101 `uni0901` ← 0901

**Controls for Q9:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Devanagari | `0915 0941 0901` | u + candrabindu, no joiner | `56:0:768:0:0 34:0:0:-221:0 101:0:0:-208:0` | no |
| 2 | Devanagari | `0915 0941 200C 0901` | u + ZWNJ + candrabindu (statement 13 control 10) | `56:0:768:0:0 34:0:0:-221:0 3:2:0:0:0 101:2:0:-208:0` | no |
| 3 | Devanagari | `0915 093F 200C 0901` | pre-base i + ZWNJ + candrabindu | `32:0:259:0:0 3:0:0:0:0 56:0:768:0:0 101:2:0:-208:0` | no |
| 4 | Devanagari | `0915 093F 0901` | pre-base i + candrabindu, no joiner | `575:0:259:0:0 56:0:768:0:0 785:0:0:0:0` | no |
| 5 | Devanagari | `0915 0941 0902 0901` | u + anusvara + candrabindu, no joiner | `56:0:768:0:0 34:0:0:-221:0 100:0:0:-221:0 101:0:0:-208:0` | no |
| 6 | Kannada | `0C95 0CC1 0C81` | Kannada u + candrabindu, no joiner | `23:0:574:0:0 63:0:364:0:0 5:0:0:-373:235` | no |
| 7 | Kannada | `0C95 0CC1 200D 0C81` | Kannada u + ZWJ + candrabindu | `23:0:574:0:0 63:0:364:0:0 3:0:0:0:0 5:0:0:-373:235` | no |
| 8 | Devanagari | `0915 0941 200D 200D 0901` | u + two ZWJs + candrabindu | `56:0:768:0:0 34:0:0:-221:0 3:0:0:0:0 789:0:510:0:0 3:0:0:0:0 101:0:0:10:0` | **yes**, glyph position 4 |
| 9 | Devanagari | `0915 200D 0901` | Ka + ZWJ + candrabindu | `56:0:768:0:0 3:0:0:0:0 101:0:0:-208:0` | no |
| 10 | Devanagari | `0915 0941 200D 0902 0901` | u + ZWJ + anusvara + candrabindu | `56:0:768:0:0 34:0:0:-221:0 3:0:0:0:0 100:0:0:-221:0 101:0:0:-208:0` | no |

**Rule observed for Q9:**

- **After a vowel sign, one joiner before the modifiers keeps them in the syllable**, with no circle, whether it's a ZWJ (1, 2; controls 7, 10) or a ZWNJ (3, 4; controls 2, 3). The modifiers are positioned as they would be without the joiner (controls 1, 5, 6).
- **Clusters:** with a **ZWJ** everything stays in **cluster 0** (1, 2; controls 7, 10). With a **ZWNJ**, the ZWNJ and what follows it take **the ZWNJ's index** (3, 4; controls 2, 3), as in statement 13. The joiner's glyph isn't moved here; it stays after the vowel sign.
- **A ZWJ doesn't stop the Devanagari i + candrabindu ligature** (2); a ZWNJ does (control 3).
- **Two joiners in a row break the syllable**: a dotted circle is inserted after the first, and the candrabindu goes on it. With two ZWNJs the circle is in the second ZWNJ's cluster (5); with two ZWJs everything stays in cluster 0 (control 8).
- **This confirms R-TS-0129 and extends it to ZWJ**, with the cluster difference above.

## Notes for the Shaping chat

- **R-TS-0128:** make the two-modifier limit apply to every Indic script tested. A fourth modifier joins the third on the same circle. In Tamil, the visarga sits outside the syllable.
- **R-TS-0129:** a ZWJ behaves like a ZWNJ here (no circle), except that it keeps cluster 0. Two joiners in a row give a circle.
- These rows go into the regression pack as statement S16.

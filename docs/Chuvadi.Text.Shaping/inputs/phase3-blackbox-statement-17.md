# HarfBuzz black-box statement 17: where a joiner goes after a pre-base or two-part vowel sign, and the clusters after it (P3-A16 to P3-A19; D-415 author, phase 3, round 4)

**From:** the Phase B test chat (Bench), 14 December 2026. **For:** the D-415 author chat, via the coordinator (D-522). Bench sequence number **17**.
**Answers:** `phase3-blackbox-questions-author-4.md` (SHA-256 `251bbd4142912fd0619ab494fb1cc38158b9367ba1058153a0d9cc8a4cdef9ff`, checked).
**Method:** clean-room, behaviour only, observed by shaping the fonts. No implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; the script set explicitly; **cluster level 0**.
- Fonts at the statement-16 hashes (sfnt; each WOFF2 unwrapped keeping its own `head` timestamp): Devanagari `2901c438…83693f6`, Bengali `8903cf05…3cfd647`, Gujarati `3a863a0c…442a9f9`, Odia `44719d51…4c486`, Telugu `1c2c419c…9070d6`, Kannada `b97bd0b7…4d3703a9`, Malayalam `c2793d6e…bfe0df` (mlm2) and OldTags `d55ad3f2…7952c40` (mlym), Tamil `f39226a1…19ad0e`. **Every Malayalam row was run with both fonts.** No `.notdef` anywhere.
- **Per-character view:** a second shaping at the per-character cluster level, listing each glyph as `glyph-id name ← source characters`. Inserted circles are labelled as inserted.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units. "In front" means before the base glyph in the output.

## P3-A16. A joiner after a pre-base or two-part vowel sign, before a modifier

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Bengali | `0995 09C7 200C 0982` | `398:0:361:0:0 7:0:0:0:0 25:0:807:0:0 11:2:438:0:0` | no |
| 2 | Bengali | `0995 09CB 200C 0982` | `398:0:361:0:0 25:0:807:0:0 59:0:266:0:0 7:2:0:0:0 11:2:438:0:0` | no |
| 3 | Bengali | `0995 09CB 200D 0981` | `398:0:361:0:0 25:0:807:0:0 59:0:266:0:0 7:0:0:0:0 10:0:0:-150:0` | no |
| 4 (mlm2) | Malayalam (mlm2) | `0D15 0D46 200C 0D02` | `71:0:715:0:0 3:0:0:0:0 23:0:1038:0:0 6:2:453:0:0` | no |
| 4 (mlym) | Malayalam OldTags (mlym) | `0D15 0D46 200C 0D02` | `71:0:715:0:0 3:0:0:0:0 23:0:1038:0:0 6:0:453:0:0` | no |
| 5 (mlm2) | Malayalam (mlm2) | `0D15 0D4A 200C 0D02` | `71:0:715:0:0 23:0:1038:0:0 64:0:504:0:0 3:2:0:0:0 6:2:453:0:0` | no |
| 5 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4A 200C 0D02` | `71:0:715:0:0 23:0:1038:0:0 64:0:504:0:0 3:0:0:0:0 6:0:453:0:0` | no |
| 6 (mlm2) | Malayalam (mlm2) | `0D15 0D4A 200D 0D02` | `71:0:715:0:0 23:0:1038:0:0 64:0:504:0:0 3:0:0:0:0 6:0:453:0:0` | no |
| 6 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4A 200D 0D02` | `71:0:715:0:0 23:0:1038:0:0 64:0:504:0:0 3:0:0:0:0 6:0:453:0:0` | no |
| 7 | Tamil | `0B95 0BCA 200C 0B82` | `46:0:901:0:0 18:0:825:0:0 41:0:640:0:0 3:2:0:0:0 4:2:0:-1229:0` | no |
| 8 | Tamil | `0B95 0BC6 200D 0B82` | `46:0:901:0:0 3:0:0:0:0 18:0:825:0:0 4:0:0:-589:0` | no |
| 9 | Odia | `0B15 0B47 200C 0B02` | `69:0:534:0:0 3:0:0:0:0 871:0:752:0:0 6:2:304:0:0` | no |
| 10 | Odia | `0B15 0B4B 200C 0B02` | `69:0:534:0:0 871:0:752:0:0 59:0:201:0:0 3:2:0:0:0 6:2:304:0:0` | no |
| 11 | Telugu | `0C15 0C48 200C 0C02` | `335:0:522:0:0 3:2:0:0:0 6:2:507:0:0` | no |
| 12 | Kannada | `0C95 0CCA 200C 0C82` | `286:0:574:0:0 64:0:746:0:0 3:2:0:0:0 6:2:550:0:0` | no |
| 13 | Gujarati | `0A95 0ABF 200C 0A82` | `421:0:265:0:0 3:0:0:0:0 21:0:511:0:0 701:2:0:-122:0` | no |

- **P3-A16.1** `0995 09C7 200C 0982`. **No circle.** The e (398 `uni09C7.init`) in front, **the ZWNJ right after it**, then Ka, then the anusvara in **cluster 2**. The e, the ZWNJ and Ka are cluster 0. Without the ZWNJ (control 1), the same glyphs and positions, all cluster 0.
  - *Per-character:* 398 `uni09C7.init` ← 09C7; 7 `space` ← 200C; 25 `uni0995` ← 0995; 11 `uni0982` ← 0982
- **P3-A16.2** `0995 09CB 200C 0982`. **No circle.** The o splits: e-part (398) in front, aa-part (59) after Ka. **The ZWNJ goes after the aa-part**; nothing goes in front with the e-part. The ZWNJ and the anusvara are in **cluster 2**.
  - *Per-character:* 398 `uni09C7.init` ← 09CB; 25 `uni0995` ← 0995; 59 `uni09BE` ← 09CB; 7 `space` ← 200C; 11 `uni0982` ← 0982
- **P3-A16.3** `0995 09CB 200D 0981`. **No circle.** e-part in front, Ka, aa-part, **then the ZWJ**, then the candrabindu (−150, 0). **All cluster 0.** Without the ZWJ (control 3), the candrabindu comes **between Ka and the aa-part**, at −361. So here the ZWJ changes the candrabindu's place and offset: it stays after the aa-part.
  - *Per-character:* 398 `uni09C7.init` ← 09CB; 25 `uni0995` ← 0995; 59 `uni09BE` ← 09CB; 7 `space` ← 200D; 10 `uni0981` ← 0981
- **P3-A16.4** `0D15 0D46 200C 0D02`. **No circle.** Both fonts: e (71) in front, **the ZWNJ right after it**, Ka, anusvara. **The clusters differ by font:** with mlm2 the anusvara is in **cluster 2**; with mlym **everything is cluster 0**.
  - *Per-character (Malayalam (mlm2)):* 71 `evowelsignmlym` ← 0D46; 3 `space` ← 200C; 23 `kamlym` ← 0D15; 6 `anusvaramlym` ← 0D02
  - *Per-character (Malayalam OldTags (mlym)):* 71 `evowelsignmlym` ← 0D46; 3 `space` ← 200C; 23 `kamlym` ← 0D15; 6 `anusvaramlym` ← 0D02
- **P3-A16.5** `0D15 0D4A 200C 0D02`. **No circle.** Both fonts: e-part (71) in front, Ka, aa-part (64), **then the ZWNJ**, then the anusvara. mlm2: the ZWNJ and the anusvara in cluster 2. mlym: all cluster 0.
  - *Per-character (Malayalam (mlm2)):* 71 `evowelsignmlym` ← 0D4A; 23 `kamlym` ← 0D15; 64 `aavowelsignmlym` ← 0D4A; 3 `space` ← 200C; 6 `anusvaramlym` ← 0D02
  - *Per-character (Malayalam OldTags (mlym)):* 71 `evowelsignmlym` ← 0D4A; 23 `kamlym` ← 0D15; 64 `aavowelsignmlym` ← 0D4A; 3 `space` ← 200C; 6 `anusvaramlym` ← 0D02
- **P3-A16.6** `0D15 0D4A 200D 0D02`. **No circle.** Both fonts the same: e-part in front, Ka, aa-part, **then the ZWJ**, anusvara. **All cluster 0.**
  - *Per-character (Malayalam (mlm2)):* 71 `evowelsignmlym` ← 0D4A; 23 `kamlym` ← 0D15; 64 `aavowelsignmlym` ← 0D4A; 3 `space` ← 200D; 6 `anusvaramlym` ← 0D02
  - *Per-character (Malayalam OldTags (mlym)):* 71 `evowelsignmlym` ← 0D4A; 23 `kamlym` ← 0D15; 64 `aavowelsignmlym` ← 0D4A; 3 `space` ← 200D; 6 `anusvaramlym` ← 0D02
- **P3-A16.7** `0B95 0BCA 200C 0B82`. **No circle.** e-part (46) in front, Ka, aa-part (41), **then the ZWNJ**, then the anusvara (−1229, 0), positioned as without the ZWNJ (control 8). The ZWNJ and the anusvara are in cluster 2.
  - *Per-character:* 46 `evowelsigntamil` ← 0BCA; 18 `katamil` ← 0B95; 41 `aavowelsigntamil` ← 0BCA; 3 `space` ← 200C; 4 `anusvaratamil` ← 0B82
- **P3-A16.8** `0B95 0BC6 200D 0B82`. **No circle.** e (46) in front, **the ZWJ right after it**, Ka, anusvara (−589). All cluster 0.
  - *Per-character:* 46 `evowelsigntamil` ← 0BC6; 3 `space` ← 200D; 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- **P3-A16.9** `0B15 0B47 200C 0B02`. **No circle.** e (69) in front, **the ZWNJ right after it**, Ka (871), then the anusvara in cluster 2.
  - *Per-character:* 69 `uni0B47` ← 0B47; 3 `space` ← 200C; 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 6 `uni0B02` ← 0B02
- **P3-A16.10** `0B15 0B4B 200C 0B02`. **No circle.** e-part (69) in front, Ka, aa-part (59), **then the ZWNJ**, anusvara. The ZWNJ and the anusvara are in cluster 2.
  - *Per-character:* 69 `uni0B47` ← 0B4B; 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 59 `uni0B3E` ← 0B4B; 3 `space` ← 200C; 6 `uni0B02` ← 0B02
- **P3-A16.11** `0C15 0C48 200C 0C02`. **No circle.** Ka and ai become **one glyph** (335 `kaivoweltelu`); then the ZWNJ and the anusvara, both in **cluster 2**. Nothing goes in front.
  - *Per-character:* 335 `kaivoweltelu` ← 0C15+0C48; 3 `space` ← 200C; 6 `anusvaratelu` ← 0C02
- **P3-A16.12** `0C95 0CCA 200C 0C82`. **No circle.** Ka + e as one glyph (286 `kevowelknda`), the length part (64 `uuvowelsignknda`), **then the ZWNJ**, anusvara. The ZWNJ and the anusvara are in cluster 2.
  - *Per-character:* 286 `kevowelknda` ← 0C95; 64 `uuvowelsignknda` ← 0CCA; 3 `space` ← 200C; 6 `anusvaraknda` ← 0C82
- **P3-A16.13** `0A95 0ABF 200C 0A82`. **No circle.** The i (421 `ivowelsigndefaultgujr`) in front, **the ZWNJ right after it**, Ka, then the anusvara in its left form (701, −122) in **cluster 2**. Without the ZWNJ (control 14), the i and the anusvara become one glyph (659 `ivowelsignanusvara1gujr`) plus a zero-width `dummymarkgujr` (677). **The ZWNJ stops that ligature.**
  - *Per-character:* 421 `ivowelsigndefaultgujr` ← 0ABF; 3 `space` ← 200C; 21 `kagujr` ← 0A95; 701 `anusvaraleftgujr` ← 0A82

**Controls for P3-A16:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Bengali | `0995 09C7 0982` | Bengali e + anusvara, no joiner | `398:0:361:0:0 25:0:807:0:0 11:0:438:0:0` | no |
| 2 | Bengali | `0995 09CB 0982` | Bengali o + anusvara, no joiner | `398:0:361:0:0 25:0:807:0:0 59:0:266:0:0 11:0:438:0:0` | no |
| 3 | Bengali | `0995 09CB 0981` | Bengali o + candrabindu, no joiner | `398:0:361:0:0 25:0:807:0:0 10:0:0:-361:0 59:0:266:0:0` | no |
| 4 (mlm2) | Malayalam (mlm2) | `0D15 0D46 0D02` | Malayalam e + anusvara, no joiner | `71:0:715:0:0 23:0:1038:0:0 6:0:453:0:0` | no |
| 5 (mlym) | Malayalam OldTags (mlym) | `0D15 0D46 0D02` | the same (mlym) | `71:0:715:0:0 23:0:1038:0:0 6:0:453:0:0` | no |
| 6 (mlm2) | Malayalam (mlm2) | `0D15 0D4A 0D02` | Malayalam o + anusvara, no joiner | `71:0:715:0:0 23:0:1038:0:0 64:0:504:0:0 6:0:453:0:0` | no |
| 7 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4A 0D02` | the same (mlym) | `71:0:715:0:0 23:0:1038:0:0 64:0:504:0:0 6:0:453:0:0` | no |
| 8 | Tamil | `0B95 0BCA 0B82` | Tamil o + anusvara, no joiner | `46:0:901:0:0 18:0:825:0:0 41:0:640:0:0 4:0:0:-1229:0` | no |
| 9 | Tamil | `0B95 0BC6 0B82` | Tamil e + anusvara, no joiner | `46:0:901:0:0 18:0:825:0:0 4:0:0:-589:0` | no |
| 10 | Odia | `0B15 0B47 0B02` | Odia e + anusvara, no joiner | `69:0:534:0:0 871:0:752:0:0 6:0:304:0:0` | no |
| 11 | Odia | `0B15 0B4B 0B02` | Odia o + anusvara, no joiner | `69:0:534:0:0 871:0:752:0:0 59:0:201:0:0 6:0:304:0:0` | no |
| 12 | Telugu | `0C15 0C48 0C02` | Telugu ai + anusvara, no joiner | `335:0:522:0:0 6:0:507:0:0` | no |
| 13 | Kannada | `0C95 0CCA 0C82` | Kannada o + anusvara, no joiner | `286:0:574:0:0 64:0:746:0:0 6:0:550:0:0` | no |
| 14 | Gujarati | `0A95 0ABF 0A82` | Gujarati i + anusvara, no joiner | `659:0:265:0:0 21:0:511:0:0 677:0:0:0:0` | no |
| 15 | Bengali | `0995 09C7 200D 0982` | Bengali e + **ZWJ** + anusvara | `398:0:361:0:0 7:0:0:0:0 25:0:807:0:0 11:0:438:0:0` | no |
| 16 | Tamil | `0B95 0BC6 200C 0B82` | Tamil e + **ZWNJ** + anusvara | `46:0:901:0:0 3:0:0:0:0 18:0:825:0:0 4:2:0:-589:0` | no |
| 17 | Bengali | `0995 09CB 200C 200C 0982` | Bengali o + **two ZWNJs** + anusvara | `398:0:361:0:0 25:0:807:0:0 59:0:266:0:0 7:2:0:0:0 6:3:510:0:0 7:3:0:0:0 11:3:438:0:0` | **yes**, glyph position 5 |

**Rule observed for P3-A16:**

- **The joiner follows the last part of the vowel sign.** After a pre-base sign (Bengali, Malayalam, Tamil and Odia e; Gujarati i), it goes in front of the base, right after the vowel glyph (1, 4, 8, 9, 13; controls 15, 16). After a two-part sign, it goes after the base, after the second part, and nothing goes in front with the first part (2, 3, 5, 6, 7, 10, 12). Where Ka fuses with the vowel (Telugu ai, the Kannada o's first part), the joiner simply comes after (11, 12).
- **No circle anywhere** (1–13). Two ZWNJs do give one: control 17 inserts a circle after the first ZWNJ, in the second ZWNJ's cluster 3, and the anusvara goes on it (as in statement 16 Q9.5).
- **Clusters with a ZWNJ:** the modifier takes **the ZWNJ's index**. The ZWNJ itself is cluster 0 when it moved in front, and keeps its own index when it stayed after the base (1, 2, 5, 7, 9–13; control 16). **Exception: the Malayalam OldTags font (mlym) keeps everything in cluster 0** (4, 5).
- **With a ZWJ, everything is cluster 0** (3, 6, 8; control 15).
- **The joiner doesn't change positions**, with two exceptions: Bengali o + candrabindu (3 against control 3), and the Gujarati i + anusvara ligature, which a ZWNJ stops (13).

## P3-A17. The same with a reph, a conjunct or the pre-base Ra

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0930 094D 0915 093F 200D 0901` | `620:0:259:0:0 3:0:0:0:0 56:0:768:0:0 785:0:0:0:0` | no |
| 2 | Devanagari | `0930 094D 0915 093F 200C 0901` | `32:0:259:0:0 3:0:0:0:0 56:0:768:0:0 511:0:0:-221:0` | no |
| 3 | Devanagari | `0915 094D 0937 093F 200C 0902` | `32:0:259:0:0 3:0:0:0:0 90:0:717:0:0 100:4:0:0:0` | no |
| 4 | Bengali | `09B0 09CD 0995 09BF 200C 0981` | `60:0:266:0:0 7:0:0:0:0 25:0:807:0:0 132:0:0:-361:0 351:4:0:-434:77` | no |
| 5 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D30 0D46 200C 0D02` | `71:0:715:0:0 3:0:0:0:0 162:0:244:0:0 23:0:1038:0:0 6:4:453:0:0` | no |
| 5 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D30 0D46 200C 0D02` | `71:0:715:0:0 3:0:0:0:0 23:0:1038:0:0 162:0:244:0:0 6:0:453:0:0` | no |
| 6 (mlm2) | Malayalam (mlm2) | `0D30 0D4D 0D15 0D46 200D 0D02` | `50:0:736:0:0 77:0:0:0:0 71:2:715:0:0 3:2:0:0:0 23:2:1038:0:0 6:2:453:0:0` | no |
| 6 (mlym) | Malayalam OldTags (mlym) | `0D30 0D4D 0D15 0D46 200D 0D02` | `148:0:736:0:0 71:2:715:0:0 3:2:0:0:0 23:2:1038:0:0 6:2:453:0:0` | no |

- **P3-A17.1** `0930 094D 0915 093F 200D 0901`. **No circle.** As without the ZWJ (control 1), the i, the reph and the candrabindu become **one glyph**, 620 `uni093F0930094D0901.04`, in front. **The ZWJ comes right after it**, then Ka, then a zero-width `NullMark` (785). All cluster 0.
  - *Per-character:* 620 `uni093F0930094D0901.04` ← 093F; 3 `space` ← 200D+0901; 56 `uni0915` ← 0915; 785 `NullMark` ← 0930+094D
- **P3-A17.2** `0930 094D 0915 093F 200C 0901`. **No circle.** The ZWNJ stops the front ligature. Plain i (32) in front, **the ZWNJ right after it**, Ka, then the reph and the candrabindu as **one glyph after Ka** (511 `uni0930094D0901`, −221). **All cluster 0**, candrabindu included: it fused with the reph, which comes from index 0.
  - *Per-character:* 32 `uni093F` ← 093F; 3 `space` ← 200C+0901; 56 `uni0915` ← 0915; 511 `uni0930094D0901` ← 0930+094D
- **P3-A17.3** `0915 094D 0937 093F 200C 0902`. **No circle.** Plain i in front, **the ZWNJ right after it**, the conjunct as one glyph (90 `uni0915094D0937`), then the anusvara at (0, 0), advance 0, in **cluster 4** (the ZWNJ's index). Without the ZWNJ (control 2) or with a ZWJ (control 8), the i and the anusvara become 566 `uni093F0902.10` + `NullMark`.
  - *Per-character:* 32 `uni093F` ← 093F; 3 `space` ← 200C; 90 `uni0915094D0937` ← 0915+094D+0937; 100 `uni0902` ← 0902
- **P3-A17.4** `09B0 09CD 0995 09BF 200C 0981`. **No circle.** The i (60) in front, **the ZWNJ right after it**, Ka, then **the reph after Ka** (132 `uni09B009CD`, −361, 0; cluster 0), then the candrabindu (351 `uni0981.small`, −434, +77) in **cluster 4**. Without the ZWNJ (control 3), the reph (424, −3) and the candrabindu (350 `uni0981.altIMatra`, 322, 120) are both positioned on the i in front of Ka. That output also has two zero-width glyphs (gid 5, named `uni200B` in the font) where the reph and the candrabindu came from in the input (per-character view: from indexes 0 and 4). The input itself has no U+200B.
  - *Per-character:* 60 `uni09BF` ← 09BF; 7 `space` ← 200C; 25 `uni0995` ← 0995; 132 `uni09B009CD` ← 09B0+09CD; 351 `uni0981.small` ← 0981
- **P3-A17.5** `0D15 0D4D 0D30 0D46 200C 0D02`. **No circle.** Both fonts: the e (71) at the very front, **the ZWNJ right after it**, then the Ra (162 `rapostmlym`) and Ka. **The Ra's place differs by font:** with mlm2 it is **in front of Ka**; with mlym it is **after Ka**. mlm2: the anusvara in cluster 4 (the ZWNJ's index). mlym: all cluster 0.
  - *Per-character (Malayalam (mlm2)):* 71 `evowelsignmlym` ← 0D46; 3 `space` ← 200C; 162 `rapostmlym` ← 0D4D+0D30; 23 `kamlym` ← 0D15; 6 `anusvaramlym` ← 0D02
  - *Per-character (Malayalam OldTags (mlym)):* 71 `evowelsignmlym` ← 0D46; 3 `space` ← 200C; 23 `kamlym` ← 0D15+0D4D; 162 `rapostmlym` ← 0D30; 6 `anusvaramlym` ← 0D02
- **P3-A17.6** `0D30 0D4D 0D15 0D46 200D 0D02`. **No circle; two clusters in both fonts.** The Ra + virama stay at the front in **their own cluster 0**: mlm2 shows 50 `ramlym` + 77 `viramamlym`, and mlym one glyph, 148 `raprehalfmlym`. Then come the e (in front of Ka but after the Ra), **the ZWJ right after the e**, Ka and the anusvara, all in **cluster 2**. Without the ZWJ (controls 6, 7), the output is the same apart from the ZWJ glyph.
  - *Per-character (Malayalam (mlm2)):* 50 `ramlym` ← 0D30; 77 `viramamlym` ← 0D4D; 71 `evowelsignmlym` ← 0D46; 3 `space` ← 200D; 23 `kamlym` ← 0D15; 6 `anusvaramlym` ← 0D02
  - *Per-character (Malayalam OldTags (mlym)):* 148 `raprehalfmlym` ← 0D30+0D4D; 71 `evowelsignmlym` ← 0D46; 3 `space` ← 200D; 23 `kamlym` ← 0D15; 6 `anusvaramlym` ← 0D02

**Controls for P3-A17:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Devanagari | `0930 094D 0915 093F 0901` | Devanagari reph + i + candrabindu, no joiner | `620:0:259:0:0 56:0:768:0:0 785:0:0:0:0` | no |
| 2 | Devanagari | `0915 094D 0937 093F 0902` | Devanagari conjunct + i + anusvara, no joiner | `566:0:259:0:0 90:0:717:0:0 785:0:0:0:0` | no |
| 3 | Bengali | `09B0 09CD 0995 09BF 0981` | Bengali reph + i + candrabindu, no joiner | `60:0:266:0:0 132:0:0:424:-3 350:0:0:322:120 25:0:807:0:0 5:0:0:0:0 5:0:0:0:0` | no |
| 4 (mlm2) | Malayalam (mlm2) | `0D15 0D4D 0D30 0D46 0D02` | Malayalam Ka + virama + Ra + e + anusvara, no joiner | `71:0:715:0:0 162:0:244:0:0 23:0:1038:0:0 6:0:453:0:0` | no |
| 5 (mlym) | Malayalam OldTags (mlym) | `0D15 0D4D 0D30 0D46 0D02` | the same (mlym) | `71:0:715:0:0 23:0:1038:0:0 162:0:244:0:0 6:0:453:0:0` | no |
| 6 (mlm2) | Malayalam (mlm2) | `0D30 0D4D 0D15 0D46 0D02` | Malayalam Ra + virama + Ka + e + anusvara, no joiner | `50:0:736:0:0 77:0:0:0:0 71:2:715:0:0 23:2:1038:0:0 6:2:453:0:0` | no |
| 7 (mlym) | Malayalam OldTags (mlym) | `0D30 0D4D 0D15 0D46 0D02` | the same (mlym) | `148:0:736:0:0 71:2:715:0:0 23:2:1038:0:0 6:2:453:0:0` | no |
| 8 | Devanagari | `0915 094D 0937 093F 200D 0902` | Devanagari conjunct + i + **ZWJ** + anusvara | `566:0:259:0:0 3:0:0:0:0 90:0:717:0:0 785:0:0:0:0` | no |

**Rule observed for P3-A17:**

- **The joiner stays right after the pre-base vowel glyph**, whatever else is in front: a reph fused into the i (1), a conjunct (3), a Malayalam pre-base Ra (5 mlm2), or a Ra + virama in front (6). With a two-part or pre-base sign, the A16 rule holds unchanged.
- **A ZWNJ stops the pre-base ligatures with the modifier** (2, 3; and the Gujarati one in A16.13). A ZWJ doesn't (1; control 8).
- **Where the reph goes with a ZWNJ:** in Devanagari and Bengali, the reph moves after Ka instead of joining the i (2, 4). Devanagari fuses it with the candrabindu (2).
- **Clusters:** the modifier takes the ZWNJ's index (3, 4, 5 mlm2), unless it fused with a glyph from earlier in the input (2). mlym again keeps everything in cluster 0 (5). In the Malayalam Ra + virama + Ka rows (6), the Ra + virama is its own cluster, and nothing in it moves.

## P3-A18. Placeholders, and the circle, with a vowel sign + joiner + modifier

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `25CC 093F 200D 0901` | `32:0:259:0:0 3:0:0:0:0 789:0:510:0:0 101:0:0:10:0` | no |
| 2 | Devanagari | `00A0 093F 200C 0902` | `32:0:259:0:0 3:0:0:0:0 4:0:260:0:0 100:2:0:0:0` | no |
| 3 (mlm2) | Malayalam (mlm2) | `25CC 0D4A 200C 0D02` | `71:0:715:0:0 363:0:562:0:0 64:0:504:0:0 3:2:0:0:0 6:2:453:0:0` | no |
| 3 (mlym) | Malayalam OldTags (mlym) | `25CC 0D4A 200C 0D02` | `71:0:715:0:0 363:0:562:0:0 64:0:504:0:0 3:0:0:0:0 6:0:453:0:0` | no |

- **P3-A18.1** `25CC 093F 200D 0901`. **No circle inserted**: the typed circle is the base. The i in front, **the ZWJ right after it**, the circle (789), then the candrabindu (10, 0). All cluster 0. There is **no i + candrabindu ligature** here, with or without the ZWJ (control 1); with Ka there is one (statement 16 Q9.2).
  - *Per-character:* 32 `uni093F` ← 093F; 3 `space` ← 200D; 789 `uni25CC` ← 25CC; 101 `uni0901` ← 0901
- **P3-A18.2** `00A0 093F 200C 0902`. **No circle.** The i in front, **the ZWNJ right after it**, the NBSP (4), then the anusvara (0, 0) in **cluster 2**.
  - *Per-character:* 32 `uni093F` ← 093F; 3 `space` ← 200C; 4 `uni00A0` ← 00A0; 100 `uni0902` ← 0902
- **P3-A18.3** `25CC 0D4A 200C 0D02`. **No circle inserted.** Both fonts: e-part (71) in front, the typed circle (363), aa-part (64), **then the ZWNJ**, anusvara. mlm2: the ZWNJ and the anusvara in cluster 2. mlym: all cluster 0.
  - *Per-character (Malayalam (mlm2)):* 71 `evowelsignmlym` ← 0D4A; 363 `uni25CC` ← 25CC; 64 `aavowelsignmlym` ← 0D4A; 3 `space` ← 200C; 6 `anusvaramlym` ← 0D02
  - *Per-character (Malayalam OldTags (mlym)):* 71 `evowelsignmlym` ← 0D4A; 363 `uni25CC` ← 25CC; 64 `aavowelsignmlym` ← 0D4A; 3 `space` ← 200C; 6 `anusvaramlym` ← 0D02

**Controls for P3-A18:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Devanagari | `25CC 093F 0901` | Devanagari typed circle + i + candrabindu, no joiner | `32:0:259:0:0 789:0:510:0:0 101:0:0:10:0` | no |
| 2 | Devanagari | `00A0 093F 0902` | NBSP + i + anusvara, no joiner | `32:0:259:0:0 4:0:260:0:0 100:0:0:0:0` | no |
| 3 (mlm2) | Malayalam (mlm2) | `25CC 0D4A 0D02` | Malayalam typed circle + o + anusvara, no joiner | `71:0:715:0:0 363:0:562:0:0 64:0:504:0:0 6:0:453:0:0` | no |
| 4 (mlym) | Malayalam OldTags (mlym) | `25CC 0D4A 0D02` | the same (mlym) | `71:0:715:0:0 363:0:562:0:0 64:0:504:0:0 6:0:453:0:0` | no |
| 5 | Devanagari | `093F 200D 0901` | Devanagari i + ZWJ + candrabindu, **no base at all** | `32:0:259:0:0 3:0:0:0:0 789:0:510:0:0 101:0:0:10:0` | **yes**, glyph position 3 |

**Rule observed for P3-A18:**

- **A typed circle or an NBSP acts as the base, just like Ka.** The joiner goes with the pre-base sign (1, 2) or after the second part (3), and no other circle is inserted.
- **With no base at all** (control 5), a circle is inserted, and the i and the ZWJ go in front of it. All cluster 0.

## P3-A19. The cluster of the marks after a joiner that moves

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0915 093F 200C 0902 0901` | `32:0:259:0:0 3:0:0:0:0 56:0:768:0:0 100:2:0:-221:0 101:2:0:-208:0` | no |
| 2 | Devanagari | `0915 093F 200C 0902` | `32:0:259:0:0 3:0:0:0:0 56:0:768:0:0 100:2:0:-221:0` | no |
| 3 | Bengali | `0995 09BF 200C 0982` | `60:0:266:0:0 7:0:0:0:0 25:0:807:0:0 11:2:438:0:0` | no |
| 4 | Tamil | `0B95 0BC6 200C 0B82` | `46:0:901:0:0 3:0:0:0:0 18:0:825:0:0 4:2:0:-589:0` | no |

- **P3-A19.1** `0915 093F 200C 0902 0901`. The i in front, the ZWNJ (cluster 0), Ka, then the anusvara (−221) and the candrabindu (−208), **both in cluster 2**.
  - *Per-character:* 32 `uni093F` ← 093F; 3 `space` ← 200C; 56 `uni0915` ← 0915; 100 `uni0902` ← 0902; 101 `uni0901` ← 0901
- **P3-A19.2** `0915 093F 200C 0902`. The same with the anusvara alone: the ZWNJ is cluster 0, the anusvara **cluster 2**.
  - *Per-character:* 32 `uni093F` ← 093F; 3 `space` ← 200C; 56 `uni0915` ← 0915; 100 `uni0902` ← 0902
- **P3-A19.3** `0995 09BF 200C 0982`. Bengali: the i, the ZWNJ (cluster 0), Ka, then the anusvara in **cluster 2**.
  - *Per-character:* 60 `uni09BF` ← 09BF; 7 `space` ← 200C; 25 `uni0995` ← 0995; 11 `uni0982` ← 0982
- **P3-A19.4** `0B95 0BC6 200C 0B82`. Tamil: the e, the ZWNJ (cluster 0), Ka, then the anusvara (−589) in **cluster 2**.
  - *Per-character:* 46 `evowelsigntamil` ← 0BC6; 3 `space` ← 200C; 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82

**Controls for P3-A19:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Devanagari | `0915 093F 200C 0901` | statement 16 Q9 control 3, rerun | `32:0:259:0:0 3:0:0:0:0 56:0:768:0:0 101:2:0:-208:0` | no |
| 2 | Devanagari | `0915 093F 0902 0901` | Devanagari two modifiers, no joiner | `560:0:259:0:0 56:0:768:0:0 785:0:0:0:0 101:0:0:-208:0` | no |
| 3 | Devanagari | `0915 093F 200D 0902` | Devanagari with **ZWJ** | `560:0:259:0:0 3:0:0:0:0 56:0:768:0:0 785:0:0:0:0` | no |
| 4 | Bengali | `0995 09BF 200D 0982` | Bengali with **ZWJ** | `60:0:266:0:0 7:0:0:0:0 25:0:807:0:0 11:0:438:0:0` | no |
| 5 | Bengali | `0995 09BF 0982` | Bengali, no joiner | `60:0:266:0:0 25:0:807:0:0 11:0:438:0:0` | no |
| 6 | Tamil | `0B95 0BC6 0B82` | Tamil, no joiner | `46:0:901:0:0 18:0:825:0:0 4:0:0:-589:0` | no |
| 7 | Devanagari | `0915 093F 200C 0902 0901 0903` | Devanagari three modifiers after the ZWNJ | `32:0:259:0:0 3:0:0:0:0 56:0:768:0:0 100:2:0:-221:0 101:2:0:-208:0 789:2:510:0:0 102:2:202:0:0` | **yes**, glyph position 6 |
| 8 | Gujarati | `0A95 0ABF 200C 0A82` | Gujarati i + ZWNJ + anusvara | `421:0:265:0:0 3:0:0:0:0 21:0:511:0:0 701:2:0:-122:0` | no |
| 9 | Odia | `0B15 0B47 200C 0B02` | Odia e + ZWNJ + anusvara | `69:0:534:0:0 3:0:0:0:0 871:0:752:0:0 6:2:304:0:0` | no |

**Rule observed for P3-A19:**

- **Yes, that's the general rule, in every script tested.** When a ZWNJ moves in front with a pre-base sign, the ZWNJ joins cluster 0, but the marks after it keep **the ZWNJ's own index**, however many follow. That means one or two marks (1, 2; control 1), or two plus a third on an inserted circle (control 7, all cluster 2). It holds in Devanagari, Bengali and Tamil (1–4), Gujarati and Odia (controls 8, 9), and Malayalam with mlm2 (A16.4).
- **Exceptions:**
  - the Malayalam OldTags font (mlym) keeps everything in cluster 0 (A16.4, A16.5);
  - a mark that fuses with a glyph from earlier in the input takes that glyph's cluster (A17.2);
  - with a ZWJ instead of the ZWNJ, everything is cluster 0 (controls 3, 4).
- Without a joiner, everything is cluster 0 (controls 2, 5, 6). There is no circle in rows 1–4.

## Notes for the D-415 author

- **The position rule needs one addition:** the joiner goes with the **last part** of the vowel sign. After a pre-base sign, it goes in front of the base, right after the vowel glyph. After a two-part sign, it goes after the second part.
- **Clusters (P3-A19):** after a moved ZWNJ, the trailing marks keep the ZWNJ's index in every script tested. There are three exceptions: the mlym font, marks fused with an earlier glyph, and ZWJ. This bears on R-TS-0097.
- **A ZWNJ stops pre-base ligatures with the modifier** (Devanagari i + candrabindu or anusvara, Gujarati i + anusvara). In Devanagari and Bengali, it also moves the reph after Ka.
- **mlm2 and mlym really differ here**, in the clusters (A16.4–5, A17.5, A18.3) and in where the Malayalam pre-base Ra goes (A17.5).
- These rows go into the regression pack as statement S17.

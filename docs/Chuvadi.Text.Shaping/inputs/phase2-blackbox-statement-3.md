# HarfBuzz black-box statement, round 3: word-level Indic behaviour (Text.Shaping phase 2)

**From:** the Phase B test chat, 16 November 2026. **For:** the Text.Shaping chat, via the coordinator.
**Method:** clean-room, behaviour only. No HarfBuzz source or internals were read.

## Setup

- Same as the phase 2 statement: HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**, the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off), default language, LTR, and the script set explicitly (`Deva`, `Gujr`, `Guru`, `Beng`, `Orya`).
- The fonts are the unwrapped sfnt files. All five SHA-256 values match your list.
- Outputs are at **cluster level 0**. I read the character order from a second shaping at per-character cluster level. Where that was needed to describe a case, the words say so.
- **Coverage:** every input character in all 66 inputs is in the font's cmap, apart from ZWJ and ZWNJ, which come out as the zero-width `space` glyph. No `.notdef` appears anywhere.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units, all glyphs in order. Dotted-circle glyphs: Devanagari 789, Gujarati 736, Gurmukhi 278, Bengali 6, Odia 105.

## G1. Digits as a base

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0967 0941` | `114:0:520:0:0 34:0:0:0:0` | no |
| 2 | Devanagari | `0966 0952` | `113:0:520:0:0 109:0:0:-1:0` | no |
| 3 | Devanagari | `096F 0946` | `122:0:520:0:0 46:0:0:-120:0` | no |
| 4 | Devanagari | `0968 0943` | `115:0:520:0:0 36:0:0:0:0` | no |
| 5 | Devanagari | `0031 0941` | `805:0:551:0:0 34:0:0:0:0` | no |
| 6 | Gujarati | `0AEF 0AE2` | `85:0:551:0:0 74:0:0:0:0` | no |
| 7 | Gurmukhi | `0A69 0A02` | `70:0:551:0:0 5:0:0:0:0` | no |
| 8 | Bengali | `09E7 09C1` | `81:0:592:0:0 62:0:0:0:0` | no |
| 9 | Odia | `0B67 0B41` | `878:0:563:0:0 63:0:0:0:0` | no |

- **G1.1.** No circle. Digit, then u-matra (offset 0, 0).
- **G1.2.** No circle. Digit, then anudatta (x −1).
- **G1.3.** No circle. Digit, then short-e matra (x −120).
- **G1.4.** No circle. Digit, then vocalic-r matra (offset 0, 0).
- **G1.5.** No circle. ASCII 1 (Latin glyph `one`), then u-matra (offset 0, 0).
- **G1.6.** No circle. Gujarati 9, then vocalic-l sign.
- **G1.7.** No circle. Gurmukhi 3, then bindi.
- **G1.8.** No circle. Bengali 1, then u-matra.
- **G1.9.** No circle. Odia 1, then u-matra.

**Controls I added** (Devanagari font), to separate "digit vs letter" from "which matra":

| Input | What | Output | In words |
|---|---|---|---|
| `0041 0941` | Latin A + u-matra | `845:0:639:0:0 789:0:510:0:0 34:0:0:-9:-18` | circle after A; u-matra on the circle |
| `0041 0902` | Latin A + anusvara | `845:0:639:0:0 789:0:510:0:0 100:0:0:6:0` | circle after A; anusvara on the circle |
| `0041 093F` | Latin A + i-matra (= phase 2 Q2 21) | `845:0:639:0:0 32:0:259:0:0 789:0:510:0:0` | circle; i-matra between A and the circle |
| `0031 093F` | ASCII 1 + i-matra | `32:0:259:0:0 805:0:551:0:0` | no circle; i-matra moved IN FRONT of the digit |
| `0967 093F` | Devanagari 1 + i-matra | `32:0:259:0:0 114:0:520:0:0` | no circle; i-matra moved in front of the digit |
| `0967 0902` | Devanagari 1 + anusvara | `114:0:520:0:0 100:0:0:-120:0` | no circle; anusvara after the digit, x-offset −120 |

**Rule observed for G1:**

- **Digits are bases.** A digit of the script, and the ASCII digit `1`, takes a following mark with no circle. The controls show the digit even pulls a pre-base i-matra in front of itself, as a consonant does.
- **Latin letters are not bases.** `A` + any mark gets a circle (controls below).
- Marks on digits get no anchor positioning except where the font has it (x −120 for the short-e and the anusvara on Devanagari 1).

## G2. A nukta after a letter that already has one

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0958 093C` | `221:0:768:0:0 104:0:0:0:0` | no |
| 2 | Devanagari | `0915 093C 093C` | `221:0:768:0:0 104:0:0:0:0` | no |
| 3 | Gurmukhi | `0A5E 0A3C` | `66:0:579:0:0 50:0:0:0:0` | no |
| 4 | Bengali | `09DD 09BC` | `38:0:547:0:0 57:0:0:-284:0 57:0:0:-284:0` | no |
| 5 | Odia | `0B5D 0B3C` | `884:0:734:0:0 57:0:0:-673:-39` | no |

- **G2.1.** No circle. Precomposed Qa (0958), then a second nukta: two glyphs, Qa and nukta (offset 0, 0).
- **G2.2.** No circle. Ka + nukta compose to the Qa glyph (221, the same as 0958); the second nukta stays as its own glyph. Output is identical to G2.1.
- **G2.3.** No circle. Precomposed Fa, then nukta.
- **G2.4.** No circle. Precomposed Rha (09DD) is DECOMPOSED to Ddha (09A2) + nukta, so two nuktas follow Ddha, both at x −284. They overlap.
- **G2.5.** No circle. Precomposed Rha, then nukta (x −673, y −39).

**Rule observed for G2:**

- **A second nukta never gives a circle.** It's kept as an extra glyph after the nukta letter.
- Ka + nukta composes to the precomposed glyph. Bengali Rha decomposes to Ddha + nukta first, so it ends up with two nuktas that overlap.

## G3. What may follow what after the base

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0915 0952 0941` | `56:0:768:0:0 109:0:0:-85:0 789:0:510:0:0 34:0:0:-9:-18` | **yes** |
| 2 | Devanagari | `0915 0951 0941` | `56:0:768:0:0 108:0:0:-221:0 789:0:510:0:0 34:0:0:-9:-18` | **yes** |
| 3 | Devanagari | `0915 0902 0941` | `56:0:768:0:0 100:0:0:-221:0 789:0:510:0:0 34:0:0:-9:-18` | **yes** |
| 4 | Devanagari | `0915 0903 0902` | `56:0:768:0:0 102:0:202:0:0 100:0:0:0:0` | no |
| 5 | Devanagari | `0915 094D 0941` | `56:0:768:0:0 103:0:0:-221:0 789:0:510:0:0 34:0:0:-9:-18` | **yes** |
| 6 | Devanagari | `0915 0941 094D` | `56:0:768:0:0 34:0:0:-221:0 103:0:0:-234:47` | no |
| 7 | Devanagari | `0915 0941 094D 094D` | `56:0:768:0:0 34:0:0:-221:0 103:0:0:-234:47 789:0:510:0:0 103:0:0:-5:-21` | **yes** |
| 8 | Gurmukhi | `0A2B 0A01 0A75` | `38:0:579:0:0 4:0:0:-1:0 278:0:566:0:0 82:0:0:-18:0` | **yes** |
| 9 | Gurmukhi | `0A2B 0A75 0A01` | `38:0:579:0:0 82:0:0:0:0 4:0:0:-1:0` | no |
| 10 | Bengali | `09A3 0983 0981` | `39:0:620:0:0 12:0:438:0:0 10:0:0:0:0` | no |
| 11 | Bengali | `09A3 0981 0983` | `39:0:620:0:0 10:0:0:-152:0 12:0:438:0:0` | no |

- **G3.1.** Circle inserted before the u-matra: Ka, anudatta, circle, u-matra (on the circle).
- **G3.2.** Circle inserted before the u-matra: Ka, udatta, circle, u-matra.
- **G3.3.** Circle inserted before the u-matra: Ka, anusvara, circle, u-matra.
- **G3.4.** No circle. Order kept: Ka, visarga, anusvara.
- **G3.5.** Circle inserted before the u-matra: Ka, halant, circle, u-matra.
- **G3.6.** No circle. Order kept: Ka, u-matra (x −221), halant (x −234, y +47).
- **G3.7.** Circle before the SECOND halant: Ka, u-matra, halant, circle, halant (on the circle).
- **G3.8.** Circle inserted before the yakash: Pha, adak bindi, circle, yakash.
- **G3.9.** No circle. Order kept: Pha, yakash, adak bindi.
- **G3.10.** No circle. Order kept as typed: Nna, visarga, candrabindu. Not swapped.
- **G3.11.** No circle. Order kept as typed: Nna, candrabindu (x −152), visarga. Not swapped.

**Rule observed for G3:**

- **A matra after a sign breaks the syllable.** A vowel sign (matra) that comes AFTER a vedic sign, anusvara or halant gets a circle (1, 2, 3, 5).
- Halant after a matra is fine once (6), but a second halant breaks (7, as in phase 2).
- Two signs in a row don't break: visarga then anusvara (4), and in Bengali both orders of visarga and candrabindu (10, 11). **Order is kept as typed; no swap.**
- Gurmukhi yakash after adak bindi breaks (8). Adak bindi after yakash doesn't (9). So yakash behaves like a vowel sign here.

## G4. Independent vowel + vowel sign

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0906 0945` | `6:0:1022:0:0 789:0:510:0:0 44:0:0:10:0` | **yes** |
| 2 | Devanagari | `0905 0956` | `5:0:764:0:0 789:0:510:0:0 48:0:0:19:-33` | **yes** |
| 3 | Devanagari | `0905 0946` | `5:0:764:0:0 789:0:510:0:0 46:0:0:6:0` | **yes** |
| 4 | Devanagari | `0905 093E` | `5:0:764:0:0 789:0:510:0:0 31:0:259:0:0` | **yes** |
| 5 | Devanagari | `0913 0945` | `17:0:1023:0:0 44:0:0:0:0` | no |
| 6 | Devanagari | `0905 0941` | `5:0:764:0:0 34:0:0:0:0` | no |
| 7 | Bengali | `0985 09BE` | `13:0:893:0:0 6:0:510:0:0 59:0:266:0:0` | **yes** |
| 8 | Gurmukhi | `0A05 0A3E` | `7:0:742:0:0 278:0:566:0:0 51:0:235:0:0` | **yes** |
| 9 | Gujarati | `0A85 0ABE` | `7:0:883:0:0 736:0:510:0:0 57:0:265:0:0` | **yes** |
| 10 | Odia | `0B05 0B3E` | `840:0:694:0:0 105:0:800:0:0 59:0:201:0:0` | **yes** |

- **G4.1.** Circle inserted between AA (0906) and candra-e: AA, circle, sign on the circle.
- **G4.2.** Circle inserted between A and the sign: A, circle, sign.
- **G4.3.** Circle inserted between A and the short-e matra.
- **G4.4.** Circle inserted between A and the aa-matra.
- **G4.5.** No circle. O, then candra-e (offset 0, 0).
- **G4.6.** No circle. A, then u-matra.
- **G4.7.** Circle inserted between A and the aa-matra.
- **G4.8.** Circle inserted between A and the aa-matra.
- **G4.9.** Circle inserted between A and the aa-matra.
- **G4.10.** Circle inserted between A and the aa-matra.

**Rule observed for G4:**

- **The circle appears exactly on the "Do Not Use" pairs**: every "yes" row (1–4, 7–10) gets one, and both "no" rows (5, 6) don't.
- The circle goes between the independent vowel and the sign, and the sign sits on the circle. At level 0 all glyphs share cluster 0.

## G5. Joiners before marks

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0915 200C 093F` | `545:0:259:0:0 56:0:768:0:0 3:0:0:0:0` | no |
| 2 | Devanagari | `0915 200C 0902` | `56:0:768:0:0 3:1:0:0:0 100:1:0:-221:0` | no |
| 3 | Devanagari | `0915 200D 0902` | `56:0:768:0:0 3:0:0:0:0 100:0:0:-221:0` | no |
| 4 | Gujarati | `0A99 200C 0A83` | `25:0:490:0:0 3:1:0:0:0 6:1:248:0:0` | no |
| 5 | Devanagari | `0906 200D 0940` | `6:0:1022:0:0 3:0:0:0:0 33:0:259:0:0` | no |

- **G5.1.** No circle. The i-matra is still reordered IN FRONT of Ka, across the ZWNJ: i-matra, Ka, ZWNJ (zero-width `space` glyph). All cluster 0.
- **G5.2.** No circle. Ka, ZWNJ, anusvara (on Ka, x −221). **Ka is cluster 0; ZWNJ and anusvara form cluster 1.**
- **G5.3.** No circle. Same glyphs and positions as G5.2, but all cluster 0 (ZWJ does not split the cluster).
- **G5.4.** No circle. Nga, ZWNJ, visarga; the ZWNJ and visarga form cluster 1 (split, as in G5.2).
- **G5.5.** No circle. AA (0906), ZWJ, ii-matra. All cluster 0.

**Rule observed for G5:**

- **A joiner between a base and its mark never produces a circle**, with ZWNJ or ZWJ, after a consonant or after an independent vowel.
- A pre-base i-matra is still reordered in front of the consonant across a ZWNJ (1).
- **Cluster difference:** ZWNJ splits the cluster: the ZWNJ and the following non-reordered mark start a new cluster (2, 4). ZWJ doesn't (3, 5).

## G6. Reph and the vowel signs after the base

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Gujarati | `0AB0 0ACD 0A95 0ABE` | `21:0:511:0:0 57:0:265:0:0 131:0:0:0:0` | no |
| 2 | Gujarati | `0AB0 0ACD 0A95 0AC1` | `21:0:511:0:0 60:0:0:-57:0 702:0:0:-122:0` | no |
| 3 | Gujarati | `0AB0 0ACD 0A95 0AC7` | `21:0:511:0:0 432:0:0:-22:0` | no |
| 4 | Gujarati | `0AB0 0ACD 0A95 0A82` | `21:0:511:0:0 703:0:0:-122:0` | no |
| 5 | Gujarati | `0AB0 0ACD 0A95 0ABE 0A82` | `21:0:511:0:0 57:0:265:0:0 446:0:0:0:0` | no |
| 6 | Devanagari | `0930 094D 0915 093E` | `56:0:768:0:0 31:0:259:0:0 506:0:0:0:0` | no |
| 7 | Devanagari | `0930 094D 0915 0941` | `56:0:768:0:0 34:0:0:-221:0 506:0:0:-221:0` | no |
| 8 | Devanagari | `0930 094D 0915 0947 0902` | `56:0:768:0:0 515:0:0:-221:0` | no |
| 9 | Bengali | `09B0 09CD 0995 09BE 0981` | `25:0:807:0:0 132:0:0:-361:0 351:0:0:-434:77 59:0:266:0:0` | no |
| 10 | Odia | `0B30 0B4D 0B15 0B3F` | `871:0:752:0:0 392:0:0:-785:0` | no |

- **G6.1.** Ka, aa-matra, reph: the reph goes AFTER the aa-matra.
- **G6.2.** Ka, u-matra, reph: the reph is after the u-matra, using the left-shifted reph glyph `rephleftgujr` (x −122).
- **G6.3.** Ka, then e-matra and reph combined into ONE glyph (`evowelsignrephgujr`).
- **G6.4.** Ka, then reph and anusvara combined into one glyph (`rephanusvaraleftgujr`, x −122).
- **G6.5.** Ka, aa-matra, then reph + anusvara as one glyph after the aa-matra.
- **G6.6.** Ka, aa-matra, reph: the reph goes after the aa-matra.
- **G6.7.** Ka, u-matra (x −221), reph (x −221): the reph is after the u-matra.
- **G6.8.** Ka, then e-matra + reph + anusvara as ONE glyph (`uni09470930094D0902`, x −221).
- **G6.9.** Bengali is different: Ka, **reph right after the base** (x −361), candrabindu (`.small`, x −434, y +77), **then the aa-matra last**. So both the reph and the candrabindu come BEFORE the post-base aa-matra. Per-character cluster labels follow the output order here, so they cannot show which source character became which glyph.
- **G6.10.** Ka, then i-matra + reph as ONE glyph (`iMatrarephoriya`, x −785) after Ka.

**Controls I added** (Bengali font), to understand G6.9:

| Input | What | Output | In words |
|---|---|---|---|
| `0995 09BE 0981` | Ka + aa-matra + candrabindu (no reph) | `25:0:807:0:0 10:0:0:-361:0 59:0:266:0:0` | no circle; output Ka, candrabindu (x −361), aa-matra: the candrabindu is drawn before the aa-matra |
| `0995 0981 09BE` | Ka + candrabindu + aa-matra | `25:0:807:0:0 10:0:0:-361:0 6:0:510:0:0 59:0:266:0:0` | circle inserted before the aa-matra: Ka, candrabindu, circle, aa-matra |
| `09B0 09CD 0995 0981 09BE` | reph + Ka + candrabindu + aa-matra | `25:0:807:0:0 132:0:0:-361:0 351:0:0:-434:77 6:0:510:0:0 59:0:266:0:0` | circle before the aa-matra; reph and candrabindu stay on Ka |

**Rule observed for G6:**

- **Devanagari and Gujarati:** the reph goes **after all the post-base vowel signs** (aa, u), at the end of the syllable.
- With e-matra or anusvara, the reph **merges with them into one glyph** after the base (G6.3, 4, 5, 8). In Gujarati, the reph uses a left-shifted variant after u-matra and with anusvara.
- **Bengali:** the reph goes **right after the base, before the post-base aa-matra**, and a candrabindu is also drawn before the aa-matra.
- **Odia:** the reph merges with the i-matra into one glyph after the base.

## G7. Gurmukhi vowel signs and the post-base Ya (yakash form)

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Gurmukhi | `0A1C 0A4D 0A2F 0A47` | `24:0:612:0:0 114:0:666:0:0 56:0:0:0:0` | no |
| 2 | Gurmukhi | `0A1C 0A4D 0A2F 0A48` | `24:0:612:0:0 114:0:666:0:0 57:0:0:0:0` | no |
| 3 | Gurmukhi | `0A1C 0A4D 0A2F 0A41` | `24:0:612:0:0 114:0:666:0:0 54:0:0:0:0` | no |
| 4 | Gurmukhi | `0A1C 0A4D 0A2F 0A40` | `24:0:612:0:0 114:0:666:0:0 53:0:259:0:0` | no |
| 5 | Gurmukhi | `0A1C 0A4D 0A2F 0A3F` | `52:0:259:0:0 24:0:612:0:0 114:0:666:0:0` | no |
| 6 | Gurmukhi | `0A1C 0A4D 0A2F 0A02` | `24:0:612:0:0 114:0:666:0:0 5:0:0:0:0` | no |

- **G7.1.** Ja, Ya post-form (yakash shape), e-matra. The sign is AFTER the post-base Ya.
- **G7.2.** Ja, Ya post-form, ai-matra. After.
- **G7.3.** Ja, Ya post-form, u-matra. After.
- **G7.4.** Ja, Ya post-form, ii-matra. After.
- **G7.5.** i-matra, Ja, Ya post-form: the pre-base i-matra moves in front of Ja (BEFORE both).
- **G7.6.** Ja, Ya post-form, bindi. After.

**Rule observed for G7:**

- **Every sign comes AFTER the post-base Ya (yakash form)**: e, ai, u, ii and bindi.
- The only exception is the pre-base i-matra, which moves in front of the consonant.

## G8. Halant + ZWJ in the middle of a syllable

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `095B 094D 200D 091C` | `656:0:572:0:0 3:0:0:0:0 63:3:742:0:0` | no |
| 2 | Devanagari | `0915 094D 200D 0937` | `232:0:550:0:0 3:0:0:0:0 86:3:578:0:0` | no |
| 3 | Bengali | `09B8 09CD 200D 09A5` | `251:0:667:0:0 7:0:0:0:0 306:3:0:-481:-148` | no |
| 4 | Bengali | `09AD 09CD 200D 0998` | `48:0:701:0:0 70:0:0:-249:52 7:0:0:0:0 28:3:621:0:0` | no |
| 5 | Gujarati | `0A95 0ACD 200D 0AB7` | `133:0:511:0:0 3:0:0:0:0 52:3:578:0:0` | no |

- **G8.1.** Za + halant becomes a half form (`uni095B094D.alt`); ZWJ (zero-width); Ja stays full. **Ja starts a new cluster (3)**, and there's no conjunct.
- **G8.2.** Half Ka (232), ZWJ, full Ssa: the KSSA conjunct is NOT formed. Ssa starts a new cluster (3).
- **G8.3.** Half Sa (`.half2`), ZWJ, Tha in its below-base form (`uni09A5.blws`, x −481, y −148). The below-base form is still applied, but Tha is cluster 3.
- **G8.4.** No half form: Bha, VISIBLE halant (x −249, y +52), ZWJ, full Gha (new cluster 3). This font has no half Bha.
- **G8.5.** Pre-half Ka (`kaprehalfgujr`), ZWJ, full Ssa: no conjunct; Ssa is a new cluster (3).

**Rule observed for G8:**

- **Halant + ZWJ gives the half form (or pre-half) and stops the conjunct.**
- The next consonant stays full and **starts its own cluster** at level 0.
- A below-base form (Bengali Tha) is still applied after the ZWJ.
- If the font has no half form (Bengali Bha), the halant stays visible.

## G9. Newer signs without a spec reorder class

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Odia | `0B24 0B4D 0B37 0B55` | `158:0:691:0:0 211:0:0:-447:0 565:0:0:-355:-69` | no |
| 2 | Odia | `0B15 0B55 0B41` | `871:0:752:0:0 565:0:0:-385:-69 63:0:0:-647:0` | no |
| 3 | Devanagari | `091F 0957 093A` | `66:0:504:0:0 49:0:0:37:0 50:0:0:-15:0` | no |
| 4 | Gujarati | `0A95 0AFA` | `21:0:511:0:0 89:0:0:-23:0` | no |
| 5 | Gujarati | `0A95 0AFD 0ACD` | `21:0:511:0:0 92:0:0:0:0 70:0:0:-57:0` | no |

- **G9.1.** No circle, no reordering: Ta, the Ssa below form (Ta+halant+Ssa), then 0B55 (x −355, y −69).
- **G9.2.** No circle, order kept: Ka, 0B55 (x −385, y −69), u-matra (x −647).
- **G9.3.** No circle, order kept: Tta, 0957 (x +37), 093A (x −15).
- **G9.4.** No circle: Ka, 0AFA (x −23).
- **G9.5.** No circle, order kept: Ka, 0AFD, virama (x −57).

**Rule observed for G9:**

- **No circle and no reordering for any of the newer signs.** Each stays where it was typed and is positioned as a mark on what comes before it.

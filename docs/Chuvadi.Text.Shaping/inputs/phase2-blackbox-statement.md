# HarfBuzz black-box statement: Indic old tags and dotted circle (Text.Shaping phase 2, D-386)

**From:** the Phase B test chat, 15 November 2026. **For:** the Text.Shaping chat, via the coordinator.
**Method:** clean-room, behaviour only. No HarfBuzz source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**. LTR direction, default language, script set explicitly: `Deva`, `Gujr`, `Guru`, `Beng`, `Orya`. Default cluster level (0), except where a case says otherwise.
- Features passed: `ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off. Nothing else was set, so HarfBuzz's required Indic features run as usual.
- **Check:** also turning off `clig, rlig, rclt, curs` changed **none** of the 51 outputs, so these results don't depend on how "every optional feature off" is read.
- All six font SHA-256 values match your table.
- This HarfBuzz build **does not read WOFF2 directly**: it loads 0 glyphs. So I unwrapped the five `.woff2` files to sfnt with fontTools before shaping. That changes only the container: glyph counts, glyph ids, cmap and the GSUB/GPOS script lists all come through (U+25CC → 789, 736, 278, 6, 105, as in your table). Unwrapped SHA-256 values: Devanagari `2901c438336ef160a7c0de50cdc9150fda8d72603030c07e08dd9c3ea83693f6`, Gujarati `3a863a0c99fd60d94518dd6eb5683000c38085906bb039cdf6f1b23e6442a9f9`, Gurmukhi `38175231caed78002d01235cd2ff70cb12b9677f1e270f54cee54f27c78061ec`, Bengali `8903cf05d96d2ab19eed11edbbf21a848d3974a282b5fe672e4d7c3c63cfd647`, Odia `44719d51449f91ea802f843bcbb3bdc6e00c6cb9763434276239376b60d4c486`. The OldTags `.ttf` was used as given.
- Script records: the new-tag Devanagari font has **both `dev2` and `deva`**, and the OldTags font has **`deva` only**. Bengali has `bng2` in GSUB but `beng` **and** `bng2` in GPOS.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units (1000 upem), all glyphs in order.

## Q1. Old tags (deva) against new tags (dev2), Devanagari

`dev2` = LiPi-Sans-Devanagari (it picks `dev2`); `deva` = LiPi-Sans-Devanagari-OldTags.

| # | Input | dev2 | deva | Same? |
|---|---|---|---|---|
| 1 | `0930 094D 0915` | `56:0:768:0:0 506:0:0:-221:0` | `56:0:768:0:0 506:0:0:-221:0` | yes |
| 2 | `0930 094D 0915 093F` | `590:0:259:0:0 56:0:768:0:0 785:0:0:0:0` | `590:0:259:0:0 56:0:768:0:0 785:0:0:0:0` | yes |
| 3 | `0930 094D 0915 0940` | `56:0:768:0:0 646:0:259:0:0` | `56:0:768:0:0 646:0:259:0:0` | yes |
| 4 | `0930 094D 0915 0902` | `56:0:768:0:0 510:0:0:-221:0` | `56:0:768:0:0 510:0:0:-221:0` | yes |
| 5 | `0930 094D 0915 094D 0937` | `90:0:717:0:0 506:0:0:0:0` | `90:0:717:0:0 506:0:0:0:0` | yes |
| 6 | `0930 094D 0915 094D 0937 093F` | `596:0:259:0:0 90:0:717:0:0 785:0:0:0:0` | `596:0:259:0:0 90:0:717:0:0 785:0:0:0:0` | yes |
| 7 | `0915 094D 0937 093F` | `551:0:259:0:0 90:0:717:0:0` | `551:0:259:0:0 90:0:717:0:0` | yes |
| 8 | `0938 094D 0924 094D 0930 093F` | `553:0:259:0:0 256:0:389:0:0 304:0:552:0:0` | `553:0:259:0:0 256:0:389:0:0 304:0:552:0:0` | yes |
| 9 | `0915 094D 0924 094D 0935 093F` | `556:0:259:0:0 232:0:536:0:0 242:0:265:0:0 84:0:556:0:0` | `556:0:259:0:0 232:0:536:0:0 242:0:265:0:0 84:0:556:0:0` | yes |
| 10 | `0915 094D 0930` | `295:0:768:0:0` | `295:0:768:0:0` | yes |
| 11 | `0915 094D 0930 093F` | `545:0:259:0:0 295:0:768:0:0` | `545:0:259:0:0 295:0:768:0:0` | yes |
| 12 | `0915 094D` | `56:0:768:0:0 103:0:0:-221:0` | `56:0:768:0:0 103:0:0:-221:0` | yes |
| 13 | `0915 094D 0937 094D` | `90:0:717:0:0 103:0:0:0:0` | `90:0:717:0:0 103:0:0:0:0` | yes |
| 14 | `0915 094D 200D` | `232:0:609:0:0 3:0:0:0:0` | `232:0:609:0:0 3:0:0:0:0` | yes |
| 15 | `0915 094D 200C 0937` | `56:0:768:0:0 103:0:0:-221:0 3:2:0:0:0 86:3:578:0:0` | `56:0:768:0:0 103:0:0:-221:0 3:0:0:0:0 86:3:578:0:0` | **no** |
| 16 | `0930 094D 200D 092F` | `507:0:309:0:0 81:3:580:0:0` | `507:0:309:0:0 81:3:580:0:0` | yes |
| 17 | `0930 094D 200C 0915` | `82:0:409:0:0 103:0:0:0:0 3:2:0:0:0 56:3:768:0:0` | `82:0:409:0:0 103:0:0:0:0 3:0:0:0:0 56:3:768:0:0` | **no** |
| 18 | `0915 093C 094D 0937` | `267:0:550:0:0 86:3:578:0:0` | `267:0:550:0:0 86:3:578:0:0` | yes |
| 19 | `0926 094D 0927 093F` | `552:0:259:0:0 448:0:799:0:0` | `552:0:259:0:0 448:0:799:0:0` | yes |
| 20 | `0930 094D 0930 094D 0915` | `82:0:409:0:0 103:0:0:0:0 506:0:0:-10:0 56:4:768:0:0` | `508:0:0:0:0 56:0:768:0:0 506:0:0:-221:0` | **no** |
| 21 | `0930 094D 0915 094D 0930` | `295:0:768:0:0 506:0:0:-221:0` | `295:0:768:0:0 506:0:0:-221:0` | yes |
| 22 | `0915 094D 0937 0947 0902` | `90:0:717:0:0 512:0:0:0:0` | `90:0:717:0:0 512:0:0:0:0` | yes |

**In words:**

- **1.** Same in both. The reph (Ra+halant glyph 506, zero advance) is placed AFTER the base Ka, pulled back over it with x-offset -221.
- **2.** Same in both. Reph and i-matra combine into ONE glyph (590, uni093F0930094D.04) placed BEFORE Ka; a zero-width NullMark (785) is left in the reph's old position after Ka.
- **3.** Same in both. Reph and ii-matra combine into one glyph (646) after Ka.
- **4.** Same in both. Reph and anusvara combine into one glyph (510) after Ka, x-offset -221.
- **5.** Same in both. The Ka+halant+Ssa conjunct is one glyph (90); the reph goes after the whole conjunct, x-offset 0 (not -221 as on a bare Ka).
- **6.** Same in both. Reph+i-matra ligature (596, width variant .10) goes before the conjunct; NullMark (785) left after it.
- **7.** Same in both. The i-matra moves in front of the conjunct, using the width variant uni093F.10 (551).
- **8.** Same in both. The i-matra moves in front of BOTH the half Sa and the Ta+rakaar conjunct, i.e. to the very start of the syllable, as variant .12 (553).
- **9.** Same in both. The i-matra moves in front of both half forms (half Ka, half Ta) to the start, as variant .15 (556).
- **10.** Same in both. Ka+halant+Ra becomes one rakaar glyph (295).
- **11.** Same in both. The i-matra (variant .04, 545) moves before the rakaar conjunct.
- **12.** Same in both. Final halant stays a visible halant glyph (103) after Ka, x-offset -221.
- **13.** Same in both. Final halant after a conjunct: visible halant (103) after the conjunct, x-offset 0.
- **14.** Same in both. ZWJ forces the half form (232, uni0915094D); the ZWJ itself becomes a zero-width 'space' glyph (3).
- **15.** Glyphs and positions identical: full Ka, visible halant (x-offset -221), zero-width ZWNJ glyph, Ssa. ONLY the clusters differ: under dev2 the ZWNJ is its own cluster 2; under deva it is merged into cluster 0 with the Ka+halant.
- **16.** Same in both. Ra+halant+ZWJ gives the eyelash Ra glyph (507) before Ya; Ya is a separate cluster 3.
- **17.** Glyphs and positions identical: no reph; full Ra, visible halant, zero-width ZWNJ, Ka. ONLY the clusters differ, exactly as in 15 (dev2: ZWNJ cluster 2; deva: merged into cluster 0).
- **18.** Same in both. Ka+nukta+halant becomes one glyph (267, uni0958094D, half form of Qa); Ssa follows as cluster 3.
- **19.** Same in both. Da+halant+Dha is one conjunct glyph (448); the i-matra (variant .11) moves before it.
- **20.** DIFFERENT. Re-shaped at per-character cluster level to see which source character became which glyph: in BOTH the FIRST Ra (character 0) becomes the reph. dev2: the second Ra stays a full Ra (82) with a visible halant (103); the reph sits right after that halant (x-offset -10), and Ka starts a NEW cluster (4), i.e. the input was split into two syllables, 'Ra H Ra H' + 'Ka'. deva: one syllable; the second Ra becomes the below-base rakaar glyph (508, uni094D0930, zero advance, drawn at Ka's origin) and the reph goes after Ka with x-offset -221, as in case 1.
- **21.** Same in both. Rakaar conjunct (295) with the reph after it, x-offset -221.
- **22.** Same in both. Conjunct (90), then e-matra and anusvara combined into one glyph (512).

**Case 20 at per-character cluster level** (a reading aid only; it shows which source character each glyph came from):

- dev2: `82:2` Ra, `103:3` halant, `506:0` reph (x-offset −10), `56:4` Ka
- deva: `508:2` rakaar, `56:4` Ka, `506:0` reph (x-offset −221)

### Q1 rules observed

**19 of 22 inputs are identical** under old and new tags. All the specific points you asked about are the same in both:

- **Reph position:** always **after the base, or after the whole conjunct when there is one**, as a zero-advance glyph. It sits at x-offset −221 over a single consonant or rakaar conjunct (1, 4, 21) and at 0 after the Ka+Ssa conjunct (5). With a pre-base i-matra, the reph **merges into the i-matra glyph** in front of the base and leaves a zero-width `NullMark` (785) behind (2, 6). With ii-matra or anusvara it merges into a ligature after the base (3, 4).
- **i-matra with half forms:** moves to the **very start of the syllable**, in front of every half form and conjunct (8, 9), as a width variant: `.04` `.10` `.11` `.12` `.15`.
- **Final halant:** stays a visible halant glyph (12, 13). **Below-base Ra (rakaar)** forms the same conjunct glyph in both (10, 11, 21).

**The only differences, two kinds:**

1. **ZWNJ cluster (15, 17):** under dev2 the ZWNJ starts its own cluster; under deva it's merged into the preceding cluster. Glyphs and positions are identical.
2. **Ra + halant + Ra + halant + C (20):** both take the first Ra as the reph. dev2 treats the second Ra+halant as ending the syllable (full Ra, visible halant, reph after it, consonant in a new cluster). deva keeps one syllable and makes the second Ra a below-base rakaar under the consonant, with the reph after the consonant.

## Q2. Dotted circle and broken syllables

| # | Font | Input | Output |
|---|---|---|---|
| 1 | Devanagari | `093F` | `32:0:259:0:0 789:0:510:0:0` |
| 2 | Devanagari | `093E` | `789:0:510:0:0 31:0:259:0:0` |
| 3 | Devanagari | `0941` | `789:0:510:0:0 34:0:0:-9:-18` |
| 4 | Devanagari | `0902` | `789:0:510:0:0 100:0:0:6:0` |
| 5 | Devanagari | `094D` | `789:0:510:0:0 103:0:0:-5:-21` |
| 6 | Devanagari | `093C` | `789:0:510:0:0 104:0:0:-66:80` |
| 7 | Devanagari | `0951` | `789:0:510:0:0 108:0:0:-170:0` |
| 8 | Devanagari | `093F 0902` | `32:0:259:0:0 789:0:510:0:0 100:0:0:6:0` |
| 9 | Devanagari | `0915 093F 093F` | `32:0:259:0:0 545:0:259:0:0 56:0:768:0:0` |
| 10 | Devanagari | `0915 0941 0941` | `56:0:768:0:0 34:0:0:-221:0 34:0:0:-221:0` |
| 11 | Devanagari | `0915 094D 094D` | `56:0:768:0:0 103:0:0:-221:0 789:0:510:0:0 103:0:0:-5:-21` |
| 12 | Devanagari | `0905 093F` | `32:0:259:0:0 5:0:764:0:0` |
| 13 | Devanagari | `0905 0941` | `5:0:764:0:0 34:0:0:0:0` |
| 14 | Devanagari | `0020 093F` | `3:0:260:0:0 32:0:259:0:0 789:0:510:0:0` |
| 15 | Devanagari | `0915 0020 093F` | `56:0:768:0:0 3:1:260:0:0 32:1:259:0:0 789:1:510:0:0` |
| 16 | Devanagari | `00A0 093F` | `32:0:259:0:0 4:0:260:0:0` |
| 17 | Devanagari | `25CC 093F` | `32:0:259:0:0 789:0:510:0:0` |
| 18 | Devanagari | `200D 093F` | `32:0:259:0:0 789:0:510:0:0 3:0:0:0:0` |
| 19 | Devanagari | `00A0 094D 0930` | `4:0:260:0:0 508:0:0:0:0` |
| 20 | Devanagari | `0915 0951 0951 0951` | `56:0:768:0:0 108:0:0:-221:0 108:0:0:-221:0 108:0:0:-221:0` |
| 21 | Devanagari | `0041 093F` | `845:0:639:0:0 32:0:259:0:0 789:0:510:0:0` |
| 22 | Gujarati | `0ABF` | `421:0:265:0:0 736:0:510:0:0` |
| 23 | Gurmukhi | `0A3F` | `52:0:259:0:0 278:0:566:0:0` |
| 24 | Gurmukhi | `0A70` | `278:0:566:0:0 77:0:0:-154:0` |
| 25 | Bengali | `09C7` | `398:0:361:0:0 6:0:510:0:0` |
| 26 | Bengali | `09CB` | `398:0:361:0:0 6:0:510:0:0 59:0:266:0:0` |
| 27 | Bengali | `0995 09CB 09CB` | `398:0:361:0:0 66:0:361:0:0 25:0:807:0:0 59:0:266:0:0 59:0:266:0:0` |
| 28 | Odia | `0B47` | `69:0:534:0:0 105:0:800:0:0` |
| 29 | Odia | `0B4B` | `69:0:534:0:0 105:0:800:0:0 59:0:201:0:0` |

**In words:**

- **1.** Circle (789) inserted. The i-matra is reordered IN FRONT of the circle. All glyphs cluster 0.
- **2.** Circle inserted before the aa-matra. Cluster 0.
- **3.** Circle inserted; the u-matra follows with (x -9, y -18), positioned on the circle (on Ka the same matra sits at x -221). Cluster 0.
- **4.** Circle inserted; anusvara on the circle at x-offset +6. Cluster 0.
- **5.** Circle inserted; halant on the circle at (-5, -21). Cluster 0.
- **6.** Circle inserted; nukta on the circle at (-66, +80). Cluster 0.
- **7.** Circle inserted; udatta on the circle at x -170. Cluster 0. (The vedic sign is treated like any other mark here.)
- **8.** ONE circle for the run of two marks: i-matra before the circle, anusvara after it on the circle (+6). One circle per broken syllable, not per mark.
- **9.** NO circle. Both i-matras end up in front of Ka (the first as plain 32, the second as variant .04), all cluster 0. A repeated i-matra after a valid consonant is not treated as broken.
- **10.** NO circle. Both u-matras are attached to Ka at the same offset (-221), so they overlap.
- **11.** Circle inserted before the SECOND halant: Ka, halant (-221), circle, halant on the circle (-5, -21). All cluster 0.
- **12.** No circle. The independent vowel A acts as a base; the i-matra moves before it.
- **13.** No circle. u-matra after A at offset (0, 0), with no anchor adjustment.
- **14.** Circle inserted. The space is NOT a base: output is space, i-matra, circle (the matra goes before the circle, after the space). All cluster 0.
- **15.** Ka is cluster 0. Then space, i-matra and circle are cluster 1: the space starts a new cluster, the circle is inserted after it, and the matra goes before the circle.
- **16.** No circle (matches the spec): NBSP acts as the base and the i-matra moves before it.
- **17.** No extra circle: the typed U+25CC acts as the base and the i-matra moves before it.
- **18.** Circle inserted. ZWJ is NOT a base: output is i-matra, circle, ZWJ (zero-width 'space' glyph) last. All cluster 0.
- **19.** No circle: NBSP is the base; halant+Ra becomes the rakaar glyph (508) with zero advance on the NBSP.
- **20.** No circle. All three udatta signs attach to Ka at the same offset (-221), so they overlap; no stacking.
- **21.** Circle inserted. A Latin letter is NOT a base: A, i-matra, circle. All cluster 0.
- **22.** Gujarati: circle (736) inserted; the i-matra moves in front of it. Cluster 0.
- **23.** Gurmukhi: circle (278, advance 566) inserted; the i-matra moves in front of it.
- **24.** Gurmukhi: circle inserted; tippi on the circle at x -154.
- **25.** Bengali: circle (6) inserted; the e-matra, as its .init form (398), moves in front of it.
- **26.** Bengali: the two-part o-matra is SPLIT AROUND the circle: e-part (.init, 398) before it, aa-part (59) after it. All cluster 0.
- **27.** Bengali: NO circle. Both o-matras split: two e-parts before Ka (the first .init 398, the second plain 66), two aa-parts after Ka. All cluster 0.
- **28.** Odia: circle (105, advance 800) inserted; the e-matra moves in front of it.
- **29.** Odia: the two-part o-matra is split around the circle: e-part before it, aa-part after it.

### Q2 rules observed

- **When a circle is inserted:** when a syllable begins with a mark (matra, sign, halant, nukta, vedic sign or tippi) and has no base. Things that **count as a base:** consonants, independent vowels, NBSP, and a typed U+25CC. Things that **don't:** space, ZWJ and Latin letters (14, 15, 18, 21).
- **How many:** one circle per broken syllable, not per mark (8).
- **Not broken:** repeated matras or signs after a valid consonant get **no** circle. They're all kept in that syllable: two i-matras (9), two u-matras (10), three vedic signs (20), two Bengali o-matras (27). Same-position marks then overlap at the same offset. A **second halant** does break the syllable, and a circle goes before it (11).
- **Where:** the circle takes the base position. Pre-base matras (and the pre-base part of two-part matras) are reordered **in front of** it; other marks follow it. Any leading space, ZWJ or Latin letter stays where it is: before the matra, or after the circle in the ZWJ case (18).
- **Clusters:** the circle gets the **same cluster** as the marks around it. Every glyph is cluster 0 except in case 15, where the space starts cluster 1 and the matra and circle share it.
- **Mark positioning:** marks after the circle are **positioned on the circle** with offsets of their own, not the ones they use on Ka: halant (−5, −21), u-matra (−9, −18), nukta (−66, +80), anusvara +6, udatta −170, Gurmukhi tippi −154.

### Optional: Devanagari copy with no cmap entry for U+25CC

U+25CC was removed from both cmap subtables of a test copy (SHA-256 `c65000f6d879a18943a71e5e5cacbea40b6d0ed971f595ed5319a91a7607ead6`). The glyph `uni25CC` (789) is still in the font, just unmapped.

| # | Input | Output |
|---|---|---|
| 1 | `093F` | `32:0:259:0:0` |
| 8 | `093F 0902` | `32:0:259:0:0 100:0:0:0:0` |
| 9 | `0915 093F 093F` | `32:0:259:0:0 545:0:259:0:0 56:0:768:0:0` |

**Nothing is inserted**: no circle, no `.notdef` (glyph 0), nothing in its place.

- In 1 the matra is left alone.
- In 8 the anusvara loses its circle position and falls to offset (0, 0).
- 9 is unchanged, because it never had a circle.

So the inserted glyph is found through the cmap entry for U+25CC, not through the glyph name.

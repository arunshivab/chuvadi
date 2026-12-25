# HarfBuzz black-box statement 13: signs after U+0CF3, and a moved ZWNJ's cluster (Q6, Q7; Text.Shaping phase 3, round 4)

**From:** the Phase B test chat (Bench), 14 December 2026. **For:** the Text.Shaping chat, via the coordinator. Bench sequence number **13**.
**Answers:** `phase3-blackbox-questions-4.md` (SHA-256 `6cc5d5795c29daf364f601b46dcb62db4102140f25650ea9815dd59c187f3b8b`, checked).
**Method:** clean-room, behaviour only, observed by shaping the fonts. No implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; the script set explicitly; **cluster level 0** for every output.
- Fonts at the statement-10 hashes (sfnt; WOFF2 unwrapped keeping its own `head` timestamp): Kannada `b97bd0b7…4d3703a9` (from `a0190229…`), Telugu `1c2c419c…9070d6` (from `626f4847…`), Devanagari `2901c438…83693f6`, Bengali `8903cf05…3cfd647`. No `.notdef` anywhere.
- **Per-character view:** a second shaping at the per-character cluster level, listing each glyph as `glyph-id name ← source characters`. Inserted circles (Kannada 655, Telugu 777, Devanagari 789, Bengali 6) are labelled as inserted.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units.

## Q6. Signs after U+0CF3 (Kannada)

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Kannada | `0CA2 0CF3 0C82` | `36:0:768:0:0 101:0:312:0:0 6:0:550:0:0` | no |
| 2 | Kannada | `0CA2 0CF3 0C83` | `36:0:768:0:0 101:0:312:0:0 7:0:305:0:0` | no |
| 3 | Kannada | `0CA2 0CF3 0CF3` | `36:0:768:0:0 101:0:312:0:0 101:0:312:0:0` | no |
| 4 | Kannada | `0CA2 0CF3 0C81` | `36:0:768:0:0 101:0:312:0:0 5:0:0:-420:235` | no |
| 5 | Kannada | `0CA2 0C83 0C81` | `36:0:768:0:0 5:0:0:-108:235 7:0:305:0:0` | no |
| 6 | Kannada | `0CA2 0CF3 0CBF` | `36:0:768:0:0 101:0:312:0:0 655:0:561:0:0 61:0:327:0:0` | **yes**, glyph position 3 |

- **Q6.1** `0CA2 0CF3 0C82`. **No circle.** Ddha, U+0CF3 (101 `anusvaraaboverightknda`), anusvara (6). One cluster.
  - *Per-character:* 36 `ddhaknda` ← 0CA2; 101 `anusvaraaboverightknda` ← 0CF3; 6 `anusvaraknda` ← 0C82
- **Q6.2** `0CA2 0CF3 0C83`. **No circle.** Ddha, U+0CF3, visarga (7). One cluster.
  - *Per-character:* 36 `ddhaknda` ← 0CA2; 101 `anusvaraaboverightknda` ← 0CF3; 7 `visargaknda` ← 0C83
- **Q6.3** `0CA2 0CF3 0CF3`. **No circle.** Ddha and U+0CF3 twice. One cluster.
  - *Per-character:* 36 `ddhaknda` ← 0CA2; 101 `anusvaraaboverightknda` ← 0CF3; 101 `anusvaraaboverightknda` ← 0CF3
- **Q6.4** `0CA2 0CF3 0C81`. **No circle.** Ddha, U+0CF3, candrabindu (5) at (−420, +235). The candrabindu stays after U+0CF3 in glyph order. One cluster.
  - *Per-character:* 36 `ddhaknda` ← 0CA2; 101 `anusvaraaboverightknda` ← 0CF3; 5 `candrabinduknda` ← 0C81
- **Q6.5** `0CA2 0C83 0C81`. No circle. The candrabindu is **moved in front of the visarga**: Ddha, candrabindu (−108, +235), visarga.
  - *Per-character:* 36 `ddhaknda` ← 0CA2; 5 `candrabinduknda` ← 0C83; 7 `visargaknda` ← 0C81
- **Q6.6** `0CA2 0CF3 0CBF`. **Circle inserted** after U+0CF3, with the i on it, as expected for a vowel sign after any modifier.
  - *Per-character:* 36 `ddhaknda` ← 0CA2; 101 `anusvaraaboverightknda` ← 0CF3; 655 `uni25CC` ← (inserted dotted circle); 61 `ivowelsignknda` ← 0CBF

**Controls for Q6:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Kannada | `0CA2 0C82 0CF3` | anusvara + U+0CF3 | `36:0:768:0:0 6:0:550:0:0 101:0:312:0:0` | no |
| 2 | Kannada | `0CA2 0C82 0CF3 0C81` | anusvara + U+0CF3 + candrabindu (statement 10 P3-A8 row 4's shape) | `36:0:768:0:0 6:0:550:0:0 101:0:312:0:0 655:0:561:0:0 5:0:0:0:0` | **yes**, glyph position 4 |
| 3 | Kannada | `0CA2 0C82 0C81` | anusvara + candrabindu | `36:0:768:0:0 5:0:0:-108:235 6:0:550:0:0` | no |
| 4 | Kannada | `0CA2 0CF3 0C82 0C81` | U+0CF3 + anusvara + candrabindu | `36:0:768:0:0 101:0:312:0:0 6:0:550:0:0 655:0:561:0:0 5:0:0:0:0` | **yes**, glyph position 4 |
| 5 | Kannada | `0CA2 0C82 0C83 0C81` | anusvara + visarga + candrabindu | `36:0:768:0:0 6:0:550:0:0 7:0:305:0:0 655:0:561:0:0 5:0:0:0:0` | **yes**, glyph position 4 |
| 6 | Kannada | `0CA2 0C82 0C83 0C82` | anusvara + visarga + anusvara | `36:0:768:0:0 6:0:550:0:0 7:0:305:0:0 655:0:561:0:0 6:0:550:0:0` | **yes**, glyph position 4 |
| 7 | Kannada | `0CA2 0C82 0C82` | two anusvaras | `36:0:768:0:0 6:0:550:0:0 6:0:550:0:0` | no |
| 8 | Kannada | `0CA2 0C82 0C82 0C82` | three anusvaras | `36:0:768:0:0 6:0:550:0:0 6:0:550:0:0 655:0:561:0:0 6:0:550:0:0` | **yes**, glyph position 4 |
| 9 | Kannada | `0CA2 0CF3 0CF3 0CF3` | three U+0CF3 | `36:0:768:0:0 101:0:312:0:0 101:0:312:0:0 655:0:561:0:0 101:0:312:0:0` | **yes**, glyph position 4 |
| 10 | Kannada | `0CA2 0C81 0C81` | two candrabindus | `36:0:768:0:0 5:0:0:-108:235 5:0:0:-108:235` | no |
| 11 | Kannada | `0CA2 0C83 0C83` | two visargas | `36:0:768:0:0 7:0:305:0:0 7:0:305:0:0` | no |
| 12 | Kannada | `0CA2 0CF3 0C82 0C83` | U+0CF3 + anusvara + visarga | `36:0:768:0:0 101:0:312:0:0 6:0:550:0:0 655:0:561:0:0 7:0:305:0:0` | **yes**, glyph position 4 |

**Rule observed for Q6:**

- **R-TS-0098 doesn't match the reference.** U+0CF3 doesn't end the syllable's signs: an anusvara, a visarga, a candrabindu or another U+0CF3 after it gets no circle (1–4).
- **What does decide it: a Kannada syllable takes at most two of these modifiers** (anusvara, visarga, candrabindu, U+0CF3), in any order and repeated or not (1–5; controls 1, 3, 7, 10, 11). **The third one always gets a dotted circle**, whichever sign it is: candrabindu (controls 2, 4, 5), anusvara (controls 6, 8), U+0CF3 (control 9) or visarga (control 12). Statement 10's P3-A8 row 4 (anusvara + U+0CF3 + candrabindu) got its circle because the candrabindu was the **third** modifier, not because it followed U+0CF3.
- A vowel sign or a nukta after any modifier gets a circle (6; author round 3 P3-A9 7, 8).
- **Glyph order:** a candrabindu right after an anusvara or visarga is moved in front of it (5, control 3), but one after U+0CF3 is not (4).

## Q7. A moved ZWNJ's cluster outside Kannada

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0915 0902 200C 0901` | `56:0:768:0:0 3:0:0:0:0 100:0:0:-221:0 789:2:510:0:0 101:2:0:10:0` | **yes**, glyph position 4 |
| 2 | Devanagari | `0915 0902 200C 093F` | `56:0:768:0:0 3:0:0:0:0 100:0:0:-221:0 32:2:259:0:0 789:2:510:0:0` | **yes**, glyph position 5 |
| 3 | Bengali | `0995 0982 200C 0981` | `25:0:807:0:0 7:0:0:0:0 11:0:438:0:0 6:2:510:0:0 10:2:0:-255:13` | **yes**, glyph position 4 |
| 4 | Telugu | `0C15 0C02 200C 0C01` | `23:0:522:0:0 3:0:0:0:0 6:0:507:0:0 777:2:578:0:0 5:2:298:0:0` | **yes**, glyph position 4 |

- **Q7.1** `0915 0902 200C 0901`. Ka, the **ZWNJ glyph moved in front of the anusvara**, anusvara (cluster 0), then a **circle inserted** with the candrabindu on it, in **cluster 2, the ZWNJ's index**. Per character, the ZWNJ keeps index 2 and the circle and candrabindu have index 3; at level 0 the circle and candrabindu come out as **2**, not 3.
  - *Per-character:* 56 `uni0915` ← 0915; 3 `space` ← 200C; 100 `uni0902` ← 0902; 789 `uni25CC` ← (inserted dotted circle); 101 `uni0901` ← 0901
- **Q7.2** `0915 0902 200C 093F`. The same with the i: Ka, ZWNJ glyph, anusvara (cluster 0), then the i **in front of** the inserted circle, both in **cluster 2**.
  - *Per-character:* 56 `uni0915` ← 0915; 3 `space` ← 200C; 100 `uni0902` ← 0902; 32 `uni093F` ← 093F; 789 `uni25CC` ← (inserted dotted circle)
- **Q7.3** `0995 0982 200C 0981`. Bengali, the same shape: Ka, ZWNJ glyph moved in front of the anusvara, anusvara (cluster 0), circle + candrabindu in **cluster 2**.
  - *Per-character:* 25 `uni0995` ← 0995; 7 `space` ← 200C; 11 `uni0982` ← 0982; 6 `uni25CC` ← (inserted dotted circle); 10 `uni0981` ← 0981
- **Q7.4** `0C15 0C02 200C 0C01`. Telugu, the same shape: Ka, ZWNJ glyph, anusvara (cluster 0), circle + candrabindu in **cluster 2**.
  - *Per-character:* 23 `katelu` ← 0C15; 3 `space` ← 200C; 6 `anusvaratelu` ← 0C02; 777 `uni25CC` ← (inserted dotted circle); 5 `candrabindutelu` ← 0C01

**Controls for Q7:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Devanagari | `0915 0902 0901` | anusvara + candrabindu, no joiner | `56:0:768:0:0 100:0:0:-221:0 101:0:0:-208:0` | no |
| 2 | Devanagari | `0915 0902 200D 0901` | ZWJ in place of ZWNJ | `56:0:768:0:0 100:0:0:-221:0 789:0:510:0:0 3:0:0:0:0 101:0:0:10:0` | **yes**, glyph position 3 |
| 3 | Devanagari | `0915 0902 200C` | ZWNJ at the end | `56:0:768:0:0 3:0:0:0:0 100:0:0:-221:0` | no |
| 4 | Devanagari | `0915 200C 0901` | ZWNJ right after Ka | `56:0:768:0:0 3:1:0:0:0 101:1:0:-208:0` | no |
| 5 | Devanagari | `0915 0902 200C 0915` | ZWNJ, then a consonant | `56:0:768:0:0 3:0:0:0:0 100:0:0:-221:0 56:3:768:0:0` | no |
| 6 | Bengali | `0995 0982 0981` | Bengali, no joiner | `25:0:807:0:0 11:0:438:0:0 10:0:0:0:0` | no |
| 7 | Telugu | `0C15 0C02 0C01` | Telugu, no joiner | `23:0:522:0:0 6:0:507:0:0 5:0:298:0:0` | no |
| 8 | Kannada | `0CA2 0C82 200C 0C81` | Kannada (statement 10 P3-A8 row 2) | `36:0:768:0:0 3:0:0:0:0 6:0:550:0:0 655:2:561:0:0 5:2:0:0:0` | **yes**, glyph position 4 |
| 9 | Devanagari | `0915 093F 200C 0901` | ZWNJ after the pre-base i | `32:0:259:0:0 3:0:0:0:0 56:0:768:0:0 101:2:0:-208:0` | no |
| 10 | Devanagari | `0915 0941 200C 0901` | ZWNJ after the u | `56:0:768:0:0 34:0:0:-221:0 3:2:0:0:0 101:2:0:-208:0` | no |

**Rule observed for Q7:**

- **It isn't Kannada-only.** In Devanagari, Bengali and Telugu, the ZWNJ glyph after a modifier is moved **in front of the modifier**, right after the base. The circle (and any vowel sign before it) and the mark after the ZWNJ then come out in **the ZWNJ's index** at level 0 (1–4).
- **The ZWNJ glyph moves in front of the modifiers** whatever follows: at the end (control 3) and before a consonant (control 5). It isn't moved after a vowel sign (controls 9, 10).
- **Clusters, as observed:** the moved ZWNJ glyph comes out in the first syllable's cluster (0), where it lands. The next syllable, the circle and the mark, comes out as the ZWNJ's index (2), not its own first index (3). So the first syllable's merge stops at the moved glyph and doesn't reach the next syllable, as R-TS-0097 says, and the next syllable's cluster starts at the ZWNJ.
- **Without the ZWNJ** the candrabindu takes no circle there (controls 1, 6, 7). After a vowel sign + ZWNJ, the candrabindu takes no circle either, but it still comes out in the ZWNJ's cluster (controls 9, 10).
- **With ZWJ instead** (control 2), the circle comes **before** the ZWJ, everything is cluster 0, and the joiner doesn't move.

## Notes for the Shaping chat

- **R-TS-0098:** replace "U+0CF3 ends the signs" with "at most two modifiers (anusvara, visarga, candrabindu, U+0CF3) per Kannada syllable; the third gets a circle". Vowel signs and the nukta after any modifier get a circle.
- **R-TS-0097:** the reference matches, in every script tested. A circle after a moved ZWNJ takes the ZWNJ's index as its cluster.

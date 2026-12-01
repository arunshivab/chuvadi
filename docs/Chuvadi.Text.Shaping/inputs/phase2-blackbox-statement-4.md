# HarfBuzz black-box statement: F1, F2 and round 4 (H1–H10), Text.Shaping phase 2 (D-410)

**From:** the Phase B test chat, 25 November 2026. **For:** the Text.Shaping chat, via the coordinator.
**Answers:** `phase2-blackbox-questions-2.md` (SHA-256 `f4e862ed9283b11ba77e54b57261ed2ab64ad357abd58ee8671feb44e2b5bb8a`) and `phase2-blackbox-questions-4.md` from `phase2-blackbox-4.zip` (SHA-256 `f2683ee80c796068e3ae9eeb5cf020ca4e7dfd3a634860c2c626ad05a0945b38`). Both hashes checked.
**Method:** clean-room, behaviour only, observed from the fonts. No implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; script set explicitly (`Deva`, `Gujr`, `Guru`, `Beng`, `Orya`, `Latn`); **cluster level 0** for every output below.
- Fonts: the unwrapped sfnt files, all hashes matching the question files: Devanagari `2901c438…83693f6`, OldTags `07a9565b…ec5b3` (F1, F2), Gujarati `3a863a0c…442a9f9`, Gurmukhi `38175231…78061ec`, Bengali `8903cf05…3cfd647`, Odia `44719d51…4c486`, and **Carlito-Regular.ttf `f6418f708baede9789daef5d458c0f53d2a888af9820e8062934e504fedc6595`** (from the zip; 2,783 glyphs, 2048 upem).
- "dev2" = LiPi-Sans-Devanagari (it picks `dev2`), "deva" = LiPi-Sans-Devanagari-OldTags.
- **Per-character view:** each input was also shaped at the per-character cluster level. The *Per-character* line lists each glyph, in output order, as `glyph-id name ← source characters`. When one glyph covers several characters, they're joined with `+`. An inserted dotted circle is labelled as inserted, not attributed to a source character.
- **Coverage:** every input character is in its font's cmap except **U+0B53 and U+0B54 in the Odia font** (H9.5, H9.6), which come out as `.notdef` (glyph 0). ZWJ and ZWNJ come out as zero-width glyphs: `space` (3, or 7 in Bengali) in the LiPi fonts, and glyph 2 in Carlito.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units, all glyphs in order. Dotted circles: Devanagari 789, Gujarati 736, Gurmukhi 278, Bengali 6, Odia 105.

## F1. Where does a syllable end after Ra + halant + consonant + halant?

| # | Input | dev2 | deva | Same? |
|---|---|---|---|---|
| 1 | `0930 094D 0915 094D 0915` | `232:0:545:0:0 56:0:768:0:0 506:0:0:-221:0` | `232:0:545:0:0 56:0:768:0:0 506:0:0:-221:0` | yes |
| 2 | `0930 094D 0938 094D 0924` | `256:0:389:0:0 71:0:570:0:0 506:0:0:0:0` | `256:0:389:0:0 71:0:570:0:0 506:0:0:0:0` | yes |
| 3 | `0930 094D 0915 094D 0930` | `295:0:768:0:0 506:0:0:-221:0` | `295:0:768:0:0 506:0:0:-221:0` | yes |
| 4 | `0915 094D 0930 094D 0915` | `357:0:545:0:0 56:4:768:0:0` | `232:0:545:0:0 508:2:0:0:0 56:4:768:0:0` | **no** |
| 5 | `0938 094D 0930 094D 0915` | `381:0:555:0:0 56:4:768:0:0` | `256:0:389:0:0 508:2:0:0:0 56:4:768:0:0` | **no** |
| 6 | `0930 094D 0930 094D 0930` | `82:0:409:0:0 508:0:0:0:0 506:0:0:-10:0` | `82:0:409:0:0 508:0:0:0:0 506:0:0:-10:0` | yes |
| 7 | `0930 094D 0930 094D 0915 093F` | `82:0:409:0:0 103:0:0:0:0 506:0:0:-10:0 545:4:259:0:0 56:4:768:0:0` | `32:0:259:0:0 508:0:0:10:0 56:0:768:0:0 506:0:0:-221:0` | **no** |
| 8 | `0930 094D 0930 094D` | `82:0:409:0:0 103:0:0:0:0 506:0:0:-10:0` | `82:0:409:0:0 103:0:0:0:0 506:0:0:-10:0` | yes |
| 9 | `0930 094D 0930 0915` | `82:0:409:0:0 506:0:0:-10:0 56:3:768:0:0` | `82:0:409:0:0 506:0:0:-10:0 56:3:768:0:0` | yes |

- **F1.1** `0930 094D 0915 094D 0915`. Same in both fonts. **One syllable** (all cluster 0). The first Ra becomes the reph (506), placed after the final Ka (x −221); the first Ka becomes its half form (232); the final Ka is the base.
  - *Per-character, dev2:* 232 `uni0915094D` ← 0915+094D; 56 `uni0915` ← 0915; 506 `uni0930094D` ← 0930+094D
- **F1.2** `0930 094D 0938 094D 0924`. Same in both. One syllable. First Ra = reph (after Ta, x 0); half Sa (256); Ta is the base.
  - *Per-character, dev2:* 256 `uni0938094D` ← 0938+094D; 71 `uni0924` ← 0924; 506 `uni0930094D` ← 0930+094D
- **F1.3** `0930 094D 0915 094D 0930`. Same in both. One syllable. First Ra = reph (x −221); Ka + halant + the second Ra become the rakaar conjunct (295).
  - *Per-character, dev2:* 295 `uni0915094D0930` ← 0915+094D+0930; 506 `uni0930094D` ← 0930+094D
- **F1.4** `0915 094D 0930 094D 0915`. **Different.** No reph (Ka comes first). **dev2:** Ka+H+Ra+H become one half-form glyph (357, `uni0915094D094D0930`, half KRa) in cluster 0, and the final Ka **starts a new cluster (4)**, so the input splits into `Ka H Ra H` + `Ka`. **deva:** half Ka (232) in cluster 0, then the Ra as the below-base rakaar glyph (508, zero advance, drawn at the final Ka's origin) in **its own cluster 2**, then Ka in cluster 4: three clusters.
  - *Per-character, dev2:* 357 `uni0915094D094D0930` ← 0915+094D+0930+094D; 56 `uni0915` ← 0915
  - *Per-character, deva:* 232 `uni0915094D` ← 0915+094D; 508 `uni094D0930` ← 0930+094D; 56 `uni0915` ← 0915
- **F1.5** `0938 094D 0930 094D 0915`. **Different**, same pattern as F1.4. **dev2:** Sa+H+Ra+H → one half-form glyph (381, half SRa), cluster 0; Ka starts cluster 4. **deva:** half Sa (256, cluster 0), rakaar (508, cluster 2), Ka (cluster 4).
  - *Per-character, dev2:* 381 `uni0938094D094D0930` ← 0938+094D+0930+094D; 56 `uni0915` ← 0915
  - *Per-character, deva:* 256 `uni0938094D` ← 0938+094D; 508 `uni094D0930` ← 0930+094D; 56 `uni0915` ← 0915
- **F1.6** `0930 094D 0930 094D 0930`. Same in both. **One syllable** (all cluster 0). First Ra = reph (506, x −10); **second Ra is the base**, a full Ra (82); third Ra becomes the below-base rakaar (508). No split.
  - *Per-character, dev2:* 82 `uni0930` ← 0930; 508 `uni094D0930` ← 094D+0930; 506 `uni0930094D` ← 0930+094D
  - *Per-character, deva:* 82 `uni0930` ← 0930+094D; 508 `uni094D0930` ← 0930; 506 `uni0930094D` ← 0930+094D
- **F1.7** `0930 094D 0930 094D 0915 093F`. **Different.** Both take the first Ra as the reph. **dev2:** full Ra (82) + visible halant (103) + reph (x −10) in cluster 0; then the i-matra (545, `.04`) and Ka in **cluster 4**. So the split is `Ra H Ra H` + `Ka i`, and the i-matra moves in front of Ka only, not in front of the full Ra. **deva:** one syllable: i-matra (32) first, then the second Ra as rakaar (508, x +10), Ka, and the reph after Ka (x −221).
  - *Per-character, dev2:* 82 `uni0930` ← 0930; 103 `uni094D` ← 094D; 506 `uni0930094D` ← 0930+094D; 545 `uni093F.04` ← 093F; 56 `uni0915` ← 0915
  - *Per-character, deva:* 32 `uni093F` ← 093F; 508 `uni094D0930` ← 0930+094D; 56 `uni0915` ← 0915; 506 `uni0930094D` ← 0930+094D
- **F1.8** `0930 094D 0930 094D`. Same in both. One syllable. First Ra = reph (x −10); second Ra = base (full Ra 82) with a visible final halant (103).
  - *Per-character, dev2:* 82 `uni0930` ← 0930; 103 `uni094D` ← 094D; 506 `uni0930094D` ← 0930+094D
- **F1.9** `0930 094D 0930 0915`. Same in both. First Ra = reph on the second Ra (full Ra 82, reph x −10), all cluster 0; **Ka starts a new cluster (3)**. There's no halant before Ka, so this is two syllables in both fonts.
  - *Per-character, dev2:* 82 `uni0930` ← 0930; 506 `uni0930094D` ← 0930+094D; 56 `uni0915` ← 0915

**Rule observed for F1:**

- **Where the split comes from:** dev2 splits only when a **non-initial Ra + halant is followed by a consonant other than Ra**: Ra H Ra H Ka (Q1 20), Ka H Ra H Ka (4), Sa H Ra H Ka (5), and Q1 20 with an i-matra (7). The syllable ends after `… Ra H`, and the next consonant starts a new one, taking any pre-base matra with it.
- **Not split** when the non-initial consonant before the last halant is not Ra (1, 2, 3), or when the consonant after `Ra H` is another Ra (6, where it becomes rakaar).
- **deva** keeps Q1 20 as one syllable (the second Ra becomes rakaar under the last consonant, with the reph after it, 7). For Ka H Ra H Ka and Sa H Ra H Ka it gives **three clusters**: half consonant, rakaar (zero-width, drawn under the last consonant), last consonant.
- **Which Ra is the reph:** always the **first** Ra, in both fonts, whenever the input starts with Ra + halant (1, 2, 3, 6, 7, 8, 9).

## F2. The old-tag ZWNJ cluster

| # | Input | dev2 | deva | Same? |
|---|---|---|---|---|
| 1 | `0915 200C 0937` | `56:0:768:0:0 3:1:0:0:0 86:2:578:0:0` | `56:0:768:0:0 3:1:0:0:0 86:2:578:0:0` | yes |
| 2 | `0915 093F 200C 0915` | `545:0:259:0:0 56:0:768:0:0 3:2:0:0:0 56:3:768:0:0` | `545:0:259:0:0 56:0:768:0:0 3:2:0:0:0 56:3:768:0:0` | yes |
| 3 | `0915 094D 200C` | `56:0:768:0:0 103:0:0:-221:0 3:2:0:0:0` | `56:0:768:0:0 103:0:0:-221:0 3:0:0:0:0` | **no** |
| 4 | `200C 0915` | `3:0:0:0:0 56:1:768:0:0` | `3:0:0:0:0 56:1:768:0:0` | yes |
| 5 | `0915 094D 200D 0937` | `232:0:550:0:0 3:0:0:0:0 86:3:578:0:0` | `232:0:550:0:0 3:0:0:0:0 86:3:578:0:0` | yes |

- **F2.1** `0915 200C 0937`. Same in both. The ZWNJ (zero-width `space`, 3) is **its own cluster 1**; Ssa is cluster 2.
  - *Per-character, dev2:* 56 `uni0915` ← 0915; 3 `space` ← 200C; 86 `uni0937` ← 0937
- **F2.2** `0915 093F 200C 0915`. Same in both. The i-matra moves in front of the first Ka (cluster 0); the ZWNJ is its own cluster 2; the second Ka is cluster 3.
  - *Per-character, dev2:* 545 `uni093F.04` ← 093F; 56 `uni0915` ← 0915; 3 `space` ← 200C; 56 `uni0915` ← 0915
- **F2.3** `0915 094D 200C`. **Different.** Ka, halant (x −221), ZWNJ. **dev2:** the ZWNJ is its own cluster 2. **deva:** the ZWNJ is **merged into cluster 0**.
  - *Per-character, dev2:* 56 `uni0915` ← 0915; 103 `uni094D` ← 094D; 3 `space` ← 200C
  - *Per-character, deva:* 56 `uni0915` ← 0915; 103 `uni094D` ← 094D; 3 `space` ← 200C
- **F2.4** `200C 0915`. Same in both. The ZWNJ is cluster 0 on its own and Ka is cluster 1.
  - *Per-character, dev2:* 3 `space` ← 200C; 56 `uni0915` ← 0915
- **F2.5** `0915 094D 200D 0937`. Same in both. ZWJ after a halant **joins the cluster before it** (half Ka 232, ZWJ, both cluster 0); Ssa is cluster 3.
  - *Per-character, dev2:* 232 `uni0915094D` ← 0915+094D; 3 `space` ← 200D; 86 `uni0937` ← 0937

**Rule observed for F2:**

- **Under deva, the ZWNJ joins the cluster before it only when it follows a halant** (F2.3, as in Q1 15 and 17). After a full consonant (1), after a matra (2) and at the start (4), it's its own cluster in both fonts, as under dev2.
- **ZWJ after a halant** joins the cluster before it in **both** fonts (5).

## H1. Joiners while a lookup matches

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Carlito | `0066 0069` | `67:0:1084:0:0` | no |
| 2 | Carlito | `0066 200D 0069` | `67:0:1084:0:0 2:0:0:0:0` | no |
| 3 | Carlito | `0066 200C 0069` | `61:0:625:0:0 2:1:0:0:0 98:2:470:0:0` | no |
| 4 | Devanagari | `095B 094D 091C` | `656:0:572:0:0 63:2:742:0:0` | no |
| 5 | Devanagari | `095B 094D 200C 091C` | `224:0:742:0:0 103:0:0:0:0 3:2:0:0:0 63:3:742:0:0` | no |
| 6 | Devanagari | `0915 094D 200D 0930` | `232:0:539:0:0 3:0:0:0:0 82:3:409:0:0` | no |
| 7 | Devanagari | `0915 094D 0937` | `90:0:717:0:0` | no |
| 8 | Bengali | `09B8 09CD 09A5` | `251:0:667:0:0 306:2:0:-481:-148` | no |
| 9 | Bengali | `09B8 09CD 200D 09A5` | `251:0:667:0:0 7:0:0:0:0 306:3:0:-481:-148` | no |
| 10 | Bengali | `0995 09CD 200D 09B0` | `25:0:807:0:0 70:0:0:-393:0 7:0:0:0:0 51:3:596:0:0` | no |
| 11 | Bengali | `0995 09CD 200D 09AF` | `25:0:807:0:0 70:0:0:-393:0 7:0:0:0:0 50:3:626:0:0` | no |
| 12 | Bengali | `09A6 09CD 200D 0997` | `227:0:373:0:0 7:0:0:0:0 257:3:646:0:0` | no |
| 13 | Odia | `0B1E 0B4D 200D 0B15 0B01` | `29:0:738:0:0 77:0:0:-358:0 3:0:0:0:0 871:3:752:0:0 852:3:0:-528:0` | no |

- **H1.1** `0066 0069`. The fi ligature, glyph 67 (advance 1084).
  - *Per-character:* 67 `gid67` ← 0066+0069
- **H1.2** `0066 200D 0069`. **The fi ligature still forms across the ZWJ** (67), followed by a zero-width glyph 2 for the ZWJ. All cluster 0. Note: Carlito has its own ZWJ/ZWNJ glyphs (1335/1334), but the output uses glyph 2 with zero advance.
  - *Per-character:* 67 `gid67` ← 0066; 2 `gid2` ← 200D+0069
- **H1.3** `0066 200C 0069`. **No ligature:** f (61), zero-width glyph 2 for the ZWNJ, i (98). Three clusters: 0, 1, 2.
  - *Per-character:* 61 `gid61` ← 0066; 2 `gid2` ← 200C; 98 `gid98` ← 0069
- **H1.4** `095B 094D 091C`. Half Za takes its `.alt` variant (656) **even without a joiner**, followed by full Ja. **Ja starts its own cluster (2)** even with no joiner.
  - *Per-character:* 656 `uni095B094D.alt` ← 095B+094D; 63 `uni091C` ← 091C
- **H1.5** `095B 094D 200C 091C`. ZWNJ blocks the half form: full Za (224), visible halant (103) in cluster 0, ZWNJ (cluster 2), Ja (cluster 3).
  - *Per-character:* 224 `uni095B` ← 095B; 103 `uni094D` ← 094D; 3 `space` ← 200C; 63 `uni091C` ← 091C
- **H1.6** `0915 094D 200D 0930`. **Ra does not take its below-base form.** Half Ka (232), ZWJ, full Ra (82) in a new cluster 3. (Without the ZWJ, Ka+H+Ra is the single rakaar glyph 295, as in Q1 10.)
  - *Per-character:* 232 `uni0915094D` ← 0915+094D; 3 `space` ← 200D; 82 `uni0930` ← 0930
- **H1.7** `0915 094D 0937`. KSSA conjunct, one glyph (90).
  - *Per-character:* 90 `uni0915094D0937` ← 0915+094D+0937
- **H1.8** `09B8 09CD 09A5`. Half2 Sa (251) and Tha in its below-base form (306, x −481, y −148). **Without any joiner, Tha is still in its own cluster (2).** Glyphs are identical to G8.3.
  - *Per-character:* 251 `uni09B809CD.half2` ← 09B8+09CD; 306 `uni09A5.blws` ← 09A5
- **H1.9** `09B8 09CD 200D 09A5`. Per-character: **251 ← Sa + halant** (the halant has no glyph of its own; it's absorbed into the half form), **7 ← ZWJ**, **306 ← Tha**. Same glyphs as H1.8; the ZWJ only adds the zero-width glyph and shifts Tha's cluster to 3.
  - *Per-character:* 251 `uni09B809CD.half2` ← 09B8+09CD; 7 `space` ← 200D; 306 `uni09A5.blws` ← 09A5
- **H1.10** `0995 09CD 200D 09B0`. **No ra-phala.** Full Ka (25), visible halant (x −393), ZWJ, full Ra (51) in a new cluster 3.
  - *Per-character:* 25 `uni0995` ← 0995; 70 `uni09CD` ← 09CD; 7 `space` ← 200D; 51 `uni09B0` ← 09B0
- **H1.11** `0995 09CD 200D 09AF`. **No ya-phala.** Full Ka, visible halant, ZWJ, full Ya (50) in cluster 3.
  - *Per-character:* 25 `uni0995` ← 0995; 70 `uni09CD` ← 09CD; 7 `space` ← 200D; 50 `uni09AF` ← 09AF
- **H1.12** `09A6 09CD 200D 0997`. Half4 Da (227), ZWJ, Ga in its `.side` variant (257), cluster 3.
  - *Per-character:* 227 `uni09A609CD.half4` ← 09A6+09CD; 7 `space` ← 200D; 257 `uni0997.side` ← 0997
- **H1.13** `0B1E 0B4D 200D 0B15 0B01`. Full Nya (29), visible halant (x −358), ZWJ, then Ka (871) and the **candrabindu with Ka**: both cluster 3, candrabindu x −528 on Ka.
  - *Per-character:* 29 `uni0B1E` ← 0B1E; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200D; 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 852 `uni0B01.BRACKET.varAlt01` ← 0B01

**Rule observed for H1:**

- **ZWJ is looked past by ligature and contextual substitutions**: f + ZWJ + i still makes the fi ligature (2); Bengali half2 Sa + below-base Tha (9) and the half4 Da + Ga.side pair (12) are the same with or without the ZWJ.
- **ZWJ after a halant blocks the next consonant's subjoined form**: Devanagari Ra stays full instead of becoming rakaar (6), Bengali Ra and Ya stay full with no phala (10, 11), and KSSA doesn't form (G8.2). The consonant before the ZWJ takes its half form if the font has one; otherwise the halant stays visible.
- **ZWNJ blocks both**: no fi ligature (3), no half form (5).
- **Clusters:** at level 0, a half form followed by a full consonant stays as **separate clusters even with no joiner** (4, 8). Only glyphs that ligate or are reordered share a cluster.

## H2. Halant + ZWNJ in the middle

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `0915 094D 200C 0937 093F` | `56:0:768:0:0 103:0:0:-221:0 3:2:0:0:0 546:3:259:0:0 86:3:578:0:0` | no |
| 2 | Bengali | `0995 09CD 200C 09B7 09BF` | `25:0:807:0:0 70:0:0:-393:0 7:2:0:0:0 60:3:266:0:0 54:3:626:0:0` | no |
| 3 | Gujarati | `0A95 0ACD 200C 0AB7 0ABF` | `21:0:511:0:0 70:0:0:-57:0 3:2:0:0:0 655:3:265:0:0 52:3:578:0:0` | no |
| 4 | Odia | `0B71 0B4D 200C 0B30 0B01` | `54:0:700:0:0 77:0:0:-229:0 3:2:0:0:0 46:3:744:0:0 852:3:0:-514:0` | no |
| 5 | Odia | `0B22 0B4D 0B5F 0B4D 200C 0B36` | `857:0:734:0:0 214:0:430:0:0 77:0:0:0:0 3:4:0:0:0 50:5:741:0:0` | no |
| 6 | Odia | `0B15 0B4D 200C 0B30` | `871:0:752:0:0 77:0:0:-280:0 3:2:0:0:0 46:3:744:0:0` | no |

- **H2.1** `0915 094D 200C 0937 093F`. No circle. Ka, visible halant (x −221), ZWNJ (its own cluster 2), then the **i-matra moved in front of Ssa only** (546), Ssa. The i-matra and Ssa are cluster 3: the syllable restarts at Ssa.
  - *Per-character:* 56 `uni0915` ← 0915; 103 `uni094D` ← 094D; 3 `space` ← 200C; 546 `uni093F.05` ← 093F; 86 `uni0937` ← 0937
- **H2.2** `0995 09CD 200C 09B7 09BF`. No circle. Same pattern: Ka, visible halant, ZWNJ (cluster 2), i-matra moved in front of Ssa only, Ssa (cluster 3).
  - *Per-character:* 25 `uni0995` ← 0995; 70 `uni09CD` ← 09CD; 7 `space` ← 200C; 60 `uni09BF` ← 09BF; 54 `uni09B7` ← 09B7
- **H2.3** `0A95 0ACD 200C 0AB7 0ABF`. No circle. Same: Ka, visible virama, ZWNJ (cluster 2), i-matra (655) moved in front of Ssa only, Ssa (cluster 3).
  - *Per-character:* 21 `kagujr` ← 0A95; 70 `viramagujr` ← 0ACD; 3 `space` ← 200C; 655 `ivowelsign3gujr` ← 0ABF; 52 `ssagujr` ← 0AB7
- **H2.4** `0B71 0B4D 200C 0B30 0B01`. No circle. Wa, visible halant, ZWNJ (cluster 2), Ra + candrabindu (cluster 3, candrabindu on Ra).
  - *Per-character:* 54 `uni0B71` ← 0B71; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200C; 46 `uni0B30` ← 0B30; 852 `uni0B01.BRACKET.varAlt01` ← 0B01
- **H2.5** `0B22 0B4D 0B5F 0B4D 200C 0B36`. No circle. Ddha, the Ya subjoined form (214, from H+Yya), visible halant (cluster 0), ZWNJ (cluster 4), Sha (cluster 5).
  - *Per-character:* 857 `uni0B22.BRACKET.varAlt01` ← 0B22; 214 `uni0B4D0B5F` ← 0B4D+0B5F; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200C; 50 `uni0B36` ← 0B36
- **H2.6** `0B15 0B4D 200C 0B30`. No circle. Ka, visible halant (x −280), ZWNJ (cluster 2), **full Ra** (cluster 3): no ra-phala.
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200C; 46 `uni0B30` ← 0B30

**Rule observed for H2:**

- **The syllable does not continue past halant + ZWNJ.** The halant stays visible, the ZWNJ is its own cluster, and the next consonant starts a new syllable: a pre-base i-matra moves in front of that consonant only (1–3), and a following candrabindu goes with it (4). No circle in any case.

## H3. A joiner before other marks

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Gurmukhi | `0A0A 200C 0A4D` | `12:0:662:0:0 3:1:0:0:0 60:1:0:0:0` | no |
| 2 | Devanagari | `0915 200C 094D` | `56:0:768:0:0 3:1:0:0:0 103:1:0:-221:0` | no |
| 3 | Devanagari | `0915 200D 094D` | `56:0:768:0:0 3:0:0:0:0 103:0:0:-221:0` | no |
| 4 | Devanagari | `0915 200C 093C` | `56:0:768:0:0 3:1:0:0:0 789:1:510:0:0 104:1:0:-66:80` | **yes**, glyph position 3 |
| 5 | Devanagari | `0915 200C 0951` | `56:0:768:0:0 3:1:0:0:0 789:1:510:0:0 108:1:0:-170:0` | **yes**, glyph position 3 |
| 6 | Gujarati | `0AB5 200C 0AFC` | `50:0:577:0:0 3:1:0:0:0 736:1:510:0:0 91:1:0:20:0` | **yes**, glyph position 3 |
| 7 | Gujarati | `0AB5 200C 0AFD` | `50:0:577:0:0 3:1:0:0:0 736:1:510:0:0 92:1:0:0:0` | **yes**, glyph position 3 |
| 8 | Gujarati | `0AAB 0A82 200C 0AE1` | `42:0:511:0:0 3:0:0:0:0 5:0:0:-22:0 73:3:697:0:0` | no |
| 9 | Gurmukhi | `200D 0A42` | `278:0:566:0:0 3:0:0:0:0 55:0:0:0:0` | **yes**, glyph position 1 |
| 10 | Odia | `200D 0B48` | `69:0:534:0:0 105:0:800:0:0 3:0:0:0:0 73:0:0:0:0` | **yes**, glyph position 2 |
| 11 | Devanagari | `200D 0941` | `789:0:510:0:0 3:0:0:0:0 34:0:0:-9:-18` | **yes**, glyph position 1 |

- **H3.1** `0A0A 200C 0A4D`. No circle. Uu, ZWNJ, halant (offset 0, 0). The ZWNJ and halant form cluster 1.
  - *Per-character:* 12 `uuguru` ← 0A0A; 3 `space` ← 200C; 60 `halantguru` ← 0A4D
- **H3.2** `0915 200C 094D`. No circle. Ka, ZWNJ, halant on Ka (x −221). The ZWNJ and halant form cluster 1.
  - *Per-character:* 56 `uni0915` ← 0915; 3 `space` ← 200C; 103 `uni094D` ← 094D
- **H3.3** `0915 200D 094D`. No circle. Ka, ZWJ, halant on Ka (x −221). All cluster 0.
  - *Per-character:* 56 `uni0915` ← 0915; 3 `space` ← 200D; 103 `uni094D` ← 094D
- **H3.4** `0915 200C 093C`. **Circle inserted** after the ZWNJ: Ka, ZWNJ, circle, nukta on the circle (−66, +80). The ZWNJ, circle and nukta form cluster 1.
  - *Per-character:* 56 `uni0915` ← 0915; 3 `space` ← 200C; 789 `uni25CC` ← (inserted dotted circle); 104 `uni093C` ← 093C
- **H3.5** `0915 200C 0951`. **Circle inserted** after the ZWNJ; udatta on the circle (x −170).
  - *Per-character:* 56 `uni0915` ← 0915; 3 `space` ← 200C; 789 `uni25CC` ← (inserted dotted circle); 108 `uni0951` ← 0951
- **H3.6** `0AB5 200C 0AFC`. **Circle inserted** after the ZWNJ; 0AFC on the circle (x +20).
  - *Per-character:* 50 `vagujr` ← 0AB5; 3 `space` ← 200C; 736 `uni25CC` ← (inserted dotted circle); 91 `uni0AFC` ← 0AFC
- **H3.7** `0AB5 200C 0AFD`. **Circle inserted** after the ZWNJ; 0AFD on the circle (offset 0, 0).
  - *Per-character:* 50 `vagujr` ← 0AB5; 3 `space` ← 200C; 736 `uni25CC` ← (inserted dotted circle); 92 `uni0AFD` ← 0AFD
- **H3.8** `0AAB 0A82 200C 0AE1`. No circle. 0AE1 is an independent vowel (a new base, cluster 3). Per-character, the **ZWNJ glyph is moved in front of the anusvara**: Pha, ZWNJ, anusvara (x −22), LL. Pha, ZWNJ and anusvara are all cluster 0.
  - *Per-character:* 42 `phagujr` ← 0AAB; 3 `space` ← 200C; 5 `anusvaragujr` ← 0A82; 73 `llvocalicgujr` ← 0AE1
- **H3.9** `200D 0A42`. **Circle first**, then ZWJ, then uu-matra at **(0, 0)**. On a bare circle the same matra sits at **x +22** (control below), so with the ZWJ between them **it is not positioned on the circle**.
  - *Per-character:* 278 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 55 `uumatraguru` ← 0A42
- **H3.10** `200D 0B48`. The ai-matra splits: 0B47 part before the circle, circle, ZWJ, then the 0B56 part at **(0, 0)**. On a bare circle 0B56 sits at **x −603** (control), so it is **not** positioned on the circle here.
  - *Per-character:* 69 `uni0B47` ← 0B48; 105 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 73 `uni0B56` ← 0B48
- **H3.11** `200D 0941`. Circle, ZWJ, u-matra at **(−9, −18)**, the same as on a bare circle (control). So in Devanagari **the sign is still positioned on the circle** through the ZWJ.
  - *Per-character:* 789 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 34 `uni0941` ← 0941

**Controls for H3.9–11:** the same sign on a bare circle, with no ZWJ:

| Font | Input | Output |
|---|---|---|
| Gurmukhi | `0A42` | `278:0:566:0:0 55:0:0:22:0` |
| Odia | `0B48` | `69:0:534:0:0 105:0:800:0:0 73:0:0:-603:0` |
| Devanagari | `0941` | `789:0:510:0:0 34:0:0:-9:-18` |

**Rule observed for H3:**

- **A joiner before a halant never gives a circle** (1–3). The ZWNJ + halant pair forms its own cluster, while ZWJ keeps everything in cluster 0.
- **A ZWNJ before a nukta, a vedic sign, 0AFC or 0AFD gives a circle** (4–7). Together with G5 (no circle before matras, anusvara or visarga), only the halant and the vowel-sign/modifier classes survive a ZWNJ.
- **When a ZWJ comes first** (9–11), the circle is inserted **before the ZWJ**. Devanagari still positions the sign on the circle (same offset as on a bare circle), while Gurmukhi and Odia don't: the sign falls to (0, 0).

## H4. Other letters as bases

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Devanagari | `093D 0902` | `105:0:467:0:0 100:0:0:0:0` | no |
| 2 | Bengali | `09BD 09FE` | `58:0:530:0:0 104:0:0:0:0` | no |
| 3 | Gujarati | `0ABD 0AFE` | `56:0:471:0:0 93:0:0:0:0` | no |
| 4 | Odia | `0B3D 0B01` | `58:0:405:0:0 852:0:0:0:0` | no |
| 5 | Odia | `0B3D 0B55` | `58:0:405:0:0 565:0:0:0:0` | no |
| 6 | Bengali | `09FC` | `102:0:537:0:0` | no |
| 7 | Bengali | `09FC 0981` | `102:0:537:0:0 10:0:0:0:0` | no |
| 8 | Bengali | `0987 09FE 0983` | `15:0:534:0:0 104:0:0:0:0 12:0:438:0:0` | no |
| 9 | Bengali | `09D7` | `6:0:510:0:0 72:0:266:0:0` | **yes**, glyph position 1 |
| 10 | Devanagari | `0950 0901` | `126:0:912:0:0 789:0:510:0:0 101:0:0:10:0` | **yes**, glyph position 2 |

- **H4.1** `093D 0902`. No circle. Avagraha, then anusvara (offset 0, 0).
  - *Per-character:* 105 `uni093D` ← 093D; 100 `uni0902` ← 0902
- **H4.2** `09BD 09FE`. No circle. Avagraha, then 09FE.
  - *Per-character:* 58 `uni09BD` ← 09BD; 104 `uni09FE` ← 09FE
- **H4.3** `0ABD 0AFE`. No circle. Avagraha, then 0AFE.
  - *Per-character:* 56 `avagrahagujr` ← 0ABD; 93 `uni0AFE` ← 0AFE
- **H4.4** `0B3D 0B01`. No circle. Avagraha, then candrabindu.
  - *Per-character:* 58 `uni0B3D` ← 0B3D; 852 `uni0B01.BRACKET.varAlt01` ← 0B01
- **H4.5** `0B3D 0B55`. No circle. Avagraha, then 0B55.
  - *Per-character:* 58 `uni0B3D` ← 0B3D; 565 `uni0b55` ← 0B55
- **H4.6** `09FC`. No circle. 09FC alone.
  - *Per-character:* 102 `uni09FC` ← 09FC
- **H4.7** `09FC 0981`. No circle. 09FC, then candrabindu.
  - *Per-character:* 102 `uni09FC` ← 09FC; 10 `uni0981` ← 0981
- **H4.8** `0987 09FE 0983`. No circle. Independent I, then 09FE, then visarga, in input order.
  - *Per-character:* 15 `uni0987` ← 0987; 104 `uni09FE` ← 09FE; 12 `uni0983` ← 0983
- **H4.9** `09D7`. **Circle inserted** in front of the au length mark (09D7).
  - *Per-character:* 6 `uni25CC` ← (inserted dotted circle); 72 `uni09D7` ← 09D7
- **H4.10** `0950 0901`. **Circle inserted** after Om: Om, circle, candrabindu on the circle (x +10). **Om is not a base.**
  - *Per-character:* 126 `uni0950` ← 0950; 789 `uni25CC` ← (inserted dotted circle); 101 `uni0901` ← 0901

**Rule observed for H4:**

- **Avagraha is a base** in all four scripts, and so is Bengali 09FC: no circle, and marks follow at (0, 0).
- **Om (0950) is not a base** (circle, 10), and neither is the Bengali au length mark on its own (9).

## H5. Shadda, nukta-above and Gurmukhi modifiers before a vowel sign

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Gujarati | `0A9F 0AFB 0AC8` | `31:0:451:0:0 90:0:0:0:0 66:0:0:-2:0` | no |
| 2 | Gujarati | `0A8F 0AFB 0AC1` | `16:0:883:0:0 90:0:0:0:0 60:0:0:-287:0` | no |
| 3 | Gujarati | `0AA5 0AFB 0AE2` | `37:0:625:0:0 90:0:0:0:0 74:0:0:0:0` | no |
| 4 | Gujarati | `0A95 0AFD 0AC1` | `21:0:511:0:0 92:0:0:0:0 60:0:0:-57:0` | no |
| 5 | Gurmukhi | `0A5C 0A01 0A40` | `65:0:569:0:0 4:0:0:-3:0 53:0:259:0:0` | no |
| 6 | Gurmukhi | `0A15 0A02 0A41` | `17:0:622:0:0 5:0:0:-19:0 278:0:566:0:0 54:0:0:22:0` | **yes**, glyph position 3 |
| 7 | Gurmukhi | `0A15 0A70 0A40` | `17:0:622:0:0 77:0:0:-20:0 53:0:259:0:0` | no |
| 8 | Gurmukhi | `0A15 0A71 0A3F` | `17:0:622:0:0 78:0:0:0:0 52:0:259:0:0 278:0:566:0:0` | **yes**, glyph position 4 |
| 9 | Bengali | `0995 0981 09C1` | `25:0:807:0:0 10:0:0:-361:0 6:0:510:0:0 62:0:0:-255:0` | **yes**, glyph position 3 |

- **H5.1** `0A9F 0AFB 0AC8`. No circle. Tta, shadda (0AFB), ai-matra.
  - *Per-character:* 31 `ttagujr` ← 0A9F; 90 `uni0AFB` ← 0AFB; 66 `aivowelsigngujr` ← 0AC8
- **H5.2** `0A8F 0AFB 0AC1`. No circle. Independent E, shadda, u-matra (x −287).
  - *Per-character:* 16 `egujr` ← 0A8F; 90 `uni0AFB` ← 0AFB; 60 `uvowelsigngujr` ← 0AC1
- **H5.3** `0AA5 0AFB 0AE2`. No circle. Tha, shadda, vocalic-l sign.
  - *Per-character:* 37 `thagujr` ← 0AA5; 90 `uni0AFB` ← 0AFB; 74 `lvocalicvowelsigngujr` ← 0AE2
- **H5.4** `0A95 0AFD 0AC1`. No circle. Ka, 0AFD, u-matra (x −57).
  - *Per-character:* 21 `kagujr` ← 0A95; 92 `uni0AFD` ← 0AFD; 60 `uvowelsigngujr` ← 0AC1
- **H5.5** `0A5C 0A01 0A40`. No circle. Rra, adak bindi, ii-matra.
  - *Per-character:* 65 `rraguru` ← 0A5C; 4 `adakbindiguru` ← 0A01; 53 `iimatraguru` ← 0A40
- **H5.6** `0A15 0A02 0A41`. **Circle inserted** before the u-matra: Ka, bindi, circle, u-matra on the circle (x +22).
  - *Per-character:* 17 `kaguru` ← 0A15; 5 `bindiguru` ← 0A02; 278 `uni25CC` ← (inserted dotted circle); 54 `umatraguru` ← 0A41
- **H5.7** `0A15 0A70 0A40`. No circle. Ka, tippi, ii-matra.
  - *Per-character:* 17 `kaguru` ← 0A15; 77 `tippiguru` ← 0A70; 53 `iimatraguru` ← 0A40
- **H5.8** `0A15 0A71 0A3F`. **Circle inserted:** Ka, addak, then the i-matra and the circle. The pre-base i-matra goes in front of the circle, so the circle ends up last.
  - *Per-character:* 17 `kaguru` ← 0A15; 78 `addakguru` ← 0A71; 52 `imatraguru` ← 0A3F; 278 `uni25CC` ← (inserted dotted circle)
- **H5.9** `0995 0981 09C1`. **Circle inserted** before the u-matra: Ka, candrabindu, circle, u-matra (x −255).
  - *Per-character:* 25 `uni0995` ← 0995; 10 `uni0981` ← 0981; 6 `uni25CC` ← (inserted dotted circle); 62 `uni09C1` ← 09C1

**Rule observed for H5:**

- **It depends on the sign:**
- - **No circle** for a vowel sign after Gujarati shadda (0AFB) or 0AFD (1–4), or after Gurmukhi adak bindi or tippi (5, 7).
- - **Circle** for a vowel sign after Gurmukhi bindi (6) or addak (8), or after Bengali candrabindu (9), just as after a Devanagari anusvara (G3).

## H6. Gurmukhi yakash and udaat

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Gurmukhi | `0A15 0A40 0A75` | `17:0:622:0:0 53:0:259:0:0 278:0:566:0:0 82:0:0:-18:0` | **yes**, glyph position 3 |
| 2 | Gurmukhi | `0A15 0A75 0A40` | `17:0:622:0:0 82:0:0:36:0 53:0:259:0:0` | no |
| 3 | Gurmukhi | `0A22 0A4D 0A2F 0A75` | `30:0:646:0:0 60:0:0:-71:0 42:2:695:0:0 82:2:0:0:0` | no |
| 4 | Gurmukhi | `0A15 0A4D 0A2F` | `17:0:622:0:0 114:0:666:0:0` | no |
| 5 | Gurmukhi | `0A15 0A51 0A01` | `17:0:622:0:0 61:0:0:36:0 4:0:0:-20:0` | no |
| 6 | Gurmukhi | `0A15 0A01 0A51` | `17:0:622:0:0 4:0:0:-20:0 278:0:566:0:0 61:0:0:-18:0` | **yes**, glyph position 3 |
| 7 | Gurmukhi | `0A17 0A02 0A51` | `19:0:750:0:0 5:0:0:0:0 278:0:566:0:0 61:0:0:-18:0` | **yes**, glyph position 3 |

- **H6.1** `0A15 0A40 0A75`. **Circle inserted** before the yakash: Ka, ii-matra, circle, yakash on the circle (x −18).
  - *Per-character:* 17 `kaguru` ← 0A15; 53 `iimatraguru` ← 0A40; 278 `uni25CC` ← (inserted dotted circle); 82 `yakashguru` ← 0A75
- **H6.2** `0A15 0A75 0A40`. No circle. Ka, yakash (x +36), ii-matra.
  - *Per-character:* 17 `kaguru` ← 0A15; 82 `yakashguru` ← 0A75; 53 `iimatraguru` ← 0A40
- **H6.3** `0A22 0A4D 0A2F 0A75`. No yakash/post-form merge: Ddha, visible halant (x −71), **full Ya (42) in a new cluster 2**, yakash (cluster 2) on Ya (offset 0).
  - *Per-character:* 30 `ddhaguru` ← 0A22; 60 `halantguru` ← 0A4D; 42 `yaguru` ← 0A2F; 82 `yakashguru` ← 0A75
- **H6.4** `0A15 0A4D 0A2F`. Ka, then halant + Ya become the post-base Ya form (114). All cluster 0.
  - *Per-character:* 17 `kaguru` ← 0A15; 114 `yapostformguru` ← 0A4D+0A2F
- **H6.5** `0A15 0A51 0A01`. No circle. Ka, udaat (x +36), adak bindi (x −20).
  - *Per-character:* 17 `kaguru` ← 0A15; 61 `udaatguru` ← 0A51; 4 `adakbindiguru` ← 0A01
- **H6.6** `0A15 0A01 0A51`. **Circle inserted** before the udaat: Ka, adak bindi, circle, udaat on the circle (x −18).
  - *Per-character:* 17 `kaguru` ← 0A15; 4 `adakbindiguru` ← 0A01; 278 `uni25CC` ← (inserted dotted circle); 61 `udaatguru` ← 0A51
- **H6.7** `0A17 0A02 0A51`. **Circle inserted** before the udaat: Ga, bindi, circle, udaat on the circle.
  - *Per-character:* 19 `gaguru` ← 0A17; 5 `bindiguru` ← 0A02; 278 `uni25CC` ← (inserted dotted circle); 61 `udaatguru` ← 0A51

**Rule observed for H6:**

- Yakash after a vowel sign breaks the syllable (1); a vowel sign after yakash doesn't (2).
- Udaat after a nasal sign (adak bindi or bindi) breaks (6, 7); a nasal sign after udaat doesn't (5).
- Ka + halant + Ya makes the post-base Ya form (4). Ddha + halant + Ya doesn't: Ya stays full, starts a new cluster and takes the yakash (3).

## H7. Bengali precomposed nukta letters after a halant

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Bengali | `0995 09CD 09DF` | `25:0:807:0:0 70:0:0:-393:0 50:2:626:0:0 57:2:0:-396:108` | no |
| 2 | Bengali | `0995 09CD 09AF 09BC` | `25:0:807:0:0 70:0:0:-393:0 50:2:626:0:0 57:2:0:-396:108` | no |
| 3 | Bengali | `0995 09CD 09AF` | `25:0:807:0:0 133:0:270:0:0` | no |
| 4 | Bengali | `09A2 09CD 09DF 09CC` | `38:0:547:0:0 70:0:0:-245:43 66:2:361:0:0 50:2:626:0:0 57:2:0:-396:108 72:2:266:0:0` | no |
| 5 | Bengali | `0995 09CD 09DC` | `25:0:807:0:0 70:0:0:-393:0 37:2:712:0:0 57:2:0:-307:0` | no |
| 6 | Bengali | `0995 09CD 09DD` | `25:0:807:0:0 70:0:0:-393:0 38:2:547:0:0 57:2:0:-284:0` | no |

- **H7.1** `0995 09CD 09DF`. Yya (09DF) is **decomposed to Ya + nukta**. **No ya-phala:** Ka, visible halant (x −393), full Ya (50) in a new cluster 2, nukta on Ya (−396, +108).
  - *Per-character:* 25 `uni0995` ← 0995; 70 `uni09CD` ← 09CD; 50 `uni09AF` ← 09DF; 57 `uni09BC` ← 09DF
- **H7.2** `0995 09CD 09AF 09BC`. **Identical output to H7.1.**
  - *Per-character:* 25 `uni0995` ← 0995; 70 `uni09CD` ← 09CD; 50 `uni09AF` ← 09AF+09BC; 57 `uni09BC` ← 09AF+09BC
- **H7.3** `0995 09CD 09AF`. Plain ya-phala: Ka, then Ya post-base form (133). All cluster 0.
  - *Per-character:* 25 `uni0995` ← 0995; 133 `uni09AF.pstf` ← 09CD+09AF
- **H7.4** `09A2 09CD 09DF 09CC`. Ddha, visible halant, then the **au-matra split around Ya**: e-part (66) in front of Ya, Ya, nukta, au length mark (72). The e-part goes in front of **Ya only, not Ddha**, so Ya starts a new syllable (cluster 2). Per-character, the e-part and the au mark both come from the au-matra.
  - *Per-character:* 38 `uni09A2` ← 09A2; 70 `uni09CD` ← 09CD; 66 `uni09C7` ← 09CC; 50 `uni09AF` ← 09DF; 57 `uni09BC` ← 09DF; 72 `uni09D7` ← 09CC
- **H7.5** `0995 09CD 09DC`. Rra (09DC) decomposed to Dda + nukta; Ka, visible halant, Dda (new cluster 2), nukta (x −307). No phala.
  - *Per-character:* 25 `uni0995` ← 0995; 70 `uni09CD` ← 09CD; 37 `uni09A1` ← 09DC; 57 `uni09BC` ← 09DC
- **H7.6** `0995 09CD 09DD`. Rha (09DD) decomposed to Ddha + nukta; Ka, visible halant, Ddha (new cluster 2), nukta (x −284).
  - *Per-character:* 25 `uni0995` ← 0995; 70 `uni09CD` ← 09CD; 38 `uni09A2` ← 09DD; 57 `uni09BC` ← 09DD

**Rule observed for H7:**

- **Precomposed nukta letters (Yya, Rra, Rha) are decomposed** to letter + nukta, with output identical to the decomposed spelling (1, 2).
- After a halant they **don't form a phala or conjunct**: the halant stays visible and the letter starts a new syllable (cluster 2), so a split vowel sign goes around that letter only (4).
- Only the plain Ya makes the ya-phala (3).

## H8. Gujarati reph and modifiers

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Gujarati | `0AB0 0ACD 0A95 0A83` | `21:0:511:0:0 702:0:0:-122:0 6:0:248:0:0` | no |
| 2 | Gujarati | `0AB0 0ACD 0A95 0ABE 0A83` | `21:0:511:0:0 57:0:265:0:0 131:0:0:0:0 6:0:248:0:0` | no |
| 3 | Gujarati | `0AB0 0ACD 0A95 0AFB` | `21:0:511:0:0 90:0:0:0:0 131:0:0:-23:0` | no |
| 4 | Gujarati | `0AB0 0ACD 0A95 0A81` | `21:0:511:0:0 703:0:0:-122:0` | no |
| 5 | Gujarati | `0AB0 0ACD 0A95 0AC7 0A83` | `21:0:511:0:0 432:0:0:-22:0 6:0:248:0:0` | no |

- **H8.1** `0AB0 0ACD 0A95 0A83`. Ka, reph (left variant 702, x −122), **then visarga**. The reph comes **before** the visarga.
  - *Per-character:* 21 `kagujr` ← 0A95; 702 `rephleftgujr` ← 0AB0+0ACD; 6 `visargagujr` ← 0A83
- **H8.2** `0AB0 0ACD 0A95 0ABE 0A83`. Ka, aa-matra, reph (131), **then visarga**: the reph goes after the vowel sign but before the visarga.
  - *Per-character:* 21 `kagujr` ← 0A95; 57 `aavowelsigngujr` ← 0ABE; 131 `rephgujr` ← 0AB0+0ACD; 6 `visargagujr` ← 0A83
- **H8.3** `0AB0 0ACD 0A95 0AFB`. Ka, shadda, reph (x −23): the reph goes after the shadda.
  - *Per-character:* 21 `kagujr` ← 0A95; 90 `uni0AFB` ← 0AFB; 131 `rephgujr` ← 0AB0+0ACD
- **H8.4** `0AB0 0ACD 0A95 0A81`. Ka, then the candrabindu and reph as **one glyph, 703**: the same glyph G6.4 gave for reph + anusvara (`rephanusvaraleftgujr`).
  - *Per-character:* 21 `kagujr` ← 0A95+0A81; 703 `rephanusvaraleftgujr` ← 0AB0+0ACD
- **H8.5** `0AB0 0ACD 0A95 0AC7 0A83`. Ka, e-matra + reph as one glyph (432), then visarga.
  - *Per-character:* 21 `kagujr` ← 0A95; 432 `evowelsignrephgujr` ← 0AC7; 6 `visargagujr` ← 0A83

**Rule observed for H8:**

- **Gujarati reph goes after the vowel signs and the shadda, but before the visarga** (1, 2, 3, 5).
- It merges with the anusvara, the candrabindu (both into the same glyph, 703) and the e-matra.

## H9. Odia Ra + halant + ZWJ, and the other Odia signs

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Odia | `0B30 0B4D 200D 0B1B` | `46:0:744:0:0 77:0:0:-476:0 3:0:0:0:0 853:3:717:0:0` | no |
| 2 | Odia | `0B30 0B4D 200D 0B15 0B3F` | `46:0:744:0:0 77:0:0:-476:0 3:0:0:0:0 871:3:752:0:0 60:3:0:-685:0` | no |
| 3 | Odia | `0B17 0B44 0B01` | `22:0:741:0:0 852:0:0:-501:0 886:0:0:-474:14` | no |
| 4 | Odia | `0B30 0B4D 0B16 0B44` | `21:0:742:0:0 82:0:0:-459:0 886:0:0:-474:14` | no |
| 5 | Odia | `0B15 0B53` | `871:0:752:0:0 0:0:1229:0:0` | no |
| 6 | Odia | `0B15 0B4D 0B37 0B54` | `871:0:752:0:0 0:0:1229:0:0 211:0:0:0:0` | no |

- **H9.1** `0B30 0B4D 200D 0B1B`. **No reph.** Full Ra (46), visible halant (x −476), ZWJ (all cluster 0), Chha (853) in cluster 3.
  - *Per-character:* 46 `uni0B30` ← 0B30; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200D; 853 `uni0B1B.BRACKET.varAlt01` ← 0B1B
- **H9.2** `0B30 0B4D 200D 0B15 0B3F`. **No reph.** Full Ra, visible halant, ZWJ, then Ka + i-matra (x −685) in cluster 3.
  - *Per-character:* 46 `uni0B30` ← 0B30; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200D; 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 60 `uni0B3F` ← 0B3F
- **H9.3** `0B17 0B44 0B01`. Ga, then **candrabindu (852) drawn before the vocalic-rr sign (886)**, the reverse of input order. Per-character, the candrabindu glyph comes from character 2 and the 0B44 glyph from character 1.
  - *Per-character:* 22 `uni0B17` ← 0B17; 852 `uni0B01.BRACKET.varAlt01` ← 0B01; 886 `uni0B44.BRACKET.varAlt01` ← 0B44
- **H9.4** `0B30 0B4D 0B16 0B44`. Kha, then the **reph glyph (82, from Ra + halant) after Kha** (x −459), then the vocalic-rr sign (886).
  - *Per-character:* 21 `uni0B16` ← 0B16; 82 `uni0B300B4D` ← 0B30+0B4D; 886 `uni0B44.BRACKET.varAlt01` ← 0B44
- **H9.5** `0B15 0B53`. **U+0B53 isn't in the font's cmap**, so it becomes `.notdef` (glyph 0, advance 1229) after Ka. No circle.
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 0 `.notdef` ← 0B53
- **H9.6** `0B15 0B4D 0B37 0B54`. **U+0B54 isn't in the cmap**, so it becomes `.notdef`. Per-character, the `.notdef` is placed **between Ka and the subjoined Ssa (211)**, in front of the conjunct's below-base form.
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 0 `.notdef` ← 0B54; 211 `uni0B4D0B37` ← 0B4D+0B37

**Rule observed for H9:**

- **Ra + halant + ZWJ doesn't make a reph in Odia** (1, 2): Ra stays full with a visible halant, and the next consonant starts a new cluster.
- Candrabindu is drawn **before** the vocalic-rr sign (3).
- U+0B53 and U+0B54 aren't in this font (5, 6), so they come out as `.notdef`. In 6 the `.notdef` is placed in front of the subjoined Ssa.

## H10. A modifier after a vedic sign

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Gurmukhi | `0A17 0A02 200D 0A51 0A01` | `19:0:750:0:0 5:0:0:0:0 278:0:566:0:0 3:0:0:0:0 61:0:0:0:0 4:0:0:0:0` | **yes**, glyph position 3 |
| 2 | Devanagari | `0915 0951 0902` | `56:0:768:0:0 108:0:0:-221:0 789:0:510:0:0 100:0:0:6:0` | **yes**, glyph position 3 |
| 3 | Devanagari | `0915 0952 0903` | `56:0:768:0:0 109:0:0:-85:0 789:0:510:0:0 102:0:202:0:0` | **yes**, glyph position 3 |

- **H10.1** `0A17 0A02 200D 0A51 0A01`. **Circle inserted** after the bindi: Ga, bindi, circle, ZWJ, udaat, adak bindi. The udaat and adak bindi sit at (0, 0), not attached to the circle.
  - *Per-character:* 19 `gaguru` ← 0A17; 5 `bindiguru` ← 0A02; 278 `uni25CC` ← (inserted dotted circle); 3 `space` ← 200D; 61 `udaatguru` ← 0A51; 4 `adakbindiguru` ← 0A01
- **H10.2** `0915 0951 0902`. **Circle inserted** before the anusvara: Ka, udatta, circle, anusvara on the circle (+6).
  - *Per-character:* 56 `uni0915` ← 0915; 108 `uni0951` ← 0951; 789 `uni25CC` ← (inserted dotted circle); 100 `uni0902` ← 0902
- **H10.3** `0915 0952 0903`. **Circle inserted** before the visarga: Ka, anudatta, circle, visarga.
  - *Per-character:* 56 `uni0915` ← 0915; 109 `uni0952` ← 0952; 789 `uni25CC` ← (inserted dotted circle); 102 `uni0903` ← 0903

**Rule observed for H10:**

- **A modifier (anusvara, visarga, adak bindi) after a vedic sign breaks the syllable** in Devanagari (2, 3).
- In Gurmukhi the break comes earlier, at the udaat after the bindi, and a ZWJ doesn't prevent it (1).

# HarfBuzz black-box statement 8: the Odia base nukta before halant + consonant (N1 to N3, D-415)

**From:** the Phase B test chat, 27 November 2026. **For:** the D-415 author chat, via the coordinator. Bench sequence number **8**.
**Answers:** `phase2-blackbox-questions-d415-nukta.md` (SHA-256 `447458fd56f55c3a3544b4b1b2a091e52b3806a8b0d59ff504c18d7ec16eebc2`, checked).
**Method:** clean-room, behaviour only, observed by shaping the font. No implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; script `Orya`; **cluster level 0** for every output.
- Font: the unwrapped Odia sfnt, `44719d51…4c486`, matching the question file. **No font was missing.** The file has Odia inputs only; there are no Bengali lines in it.
- **Coverage:** **U+0B53 and U+0B54 aren't in the Odia font's cmap** (N1 3, N1 4, one control), so they come out as `.notdef` (glyph 0, advance 1229). Every other character is mapped.
- **Per-character view:** a second shaping at the per-character cluster level. The *Per-character* line lists each glyph in output order as `glyph-id name ← source characters`. When one glyph covers several characters, they're joined with `+`.
- **Controls:** after each group there's a table of extra lines I shaped to read the answers. They're labelled "control n" in the text. They aren't part of the question set.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units. No input inserted a dotted circle; the only circle in the file is the typed one in one control.

## N1. Other signs after Rha + halant + Ja

| # | Input | Output | Circle? |
|---|---|---|---|
| 1 | `0B5D 0B4D 0B1C 0B01` | `857:0:734:0:0 852:0:0:-528:0 57:0:0:-673:-39 188:0:0:-713:-110` | no |
| 2 | `0B22 0B3C 0B4D 0B1C 0B01` | `857:0:734:0:0 852:0:0:-528:0 57:0:0:-673:-39 188:0:0:-713:-110` | no |
| 3 | `0B5D 0B4D 0B1C 0B53` | `857:0:734:0:0 0:0:1229:0:0 57:0:0:0:0 188:0:0:0:0` | no |
| 4 | `0B5D 0B4D 0B1C 0B54` | `857:0:734:0:0 0:0:1229:0:0 57:0:0:0:0 188:0:0:0:0` | no |
| 5 | `0B5D 0B4D 0B1C 0B55` | `479:0:691:0:0 188:0:0:-468:1 565:0:0:-355:-69` | no |
| 6 | `0B5D 0B4D 0B1C 0B3F 0B01` | `857:0:734:0:0 862:0:0:-703:0 57:0:0:-673:-39 188:0:0:-713:-110` | no |
| 7 | `0B5D 0B01` | `884:0:734:0:0 852:0:0:-528:0` | no |

- **N1.1** `0B5D 0B4D 0B1C 0B01`. **The candrabindu goes between the base and the nukta.** Glyph order: Ddha (857 `uni0B22.BRACKET.varAlt01`), candrabindu (852, x −528), nukta (57, −673, −39), subjoined Ja (188 `uni0B4D0B1C`, −713, −110). The merged Rha `uni0B5D.base.alt` (479) that the line has without a sign (control 1) isn't used. One cluster.
  - *Per-character:* 857 `uni0B22.BRACKET.varAlt01` ← 0B5D; 852 `uni0B01.BRACKET.varAlt01` ← 0B01; 57 `uni0B3C` ← 0B5D; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **N1.2** `0B22 0B3C 0B4D 0B1C 0B01`. **Identical output to row 1.**
  - *Per-character:* 857 `uni0B22.BRACKET.varAlt01` ← 0B22; 852 `uni0B01.BRACKET.varAlt01` ← 0B01; 57 `uni0B3C` ← 0B3C; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **N1.3** `0B5D 0B4D 0B1C 0B53`. **U+0B53 isn't in this font's cmap** (as in H9 5), so it becomes `.notdef` (glyph 0, advance 1229). The `.notdef` **goes between Ddha and the nukta**, and the nukta and subjoined Ja then sit at **(0, 0)**: unpositioned.
  - *Per-character:* 857 `uni0B22.BRACKET.varAlt01` ← 0B5D; 0 `.notdef` ← 0B53; 57 `uni0B3C` ← 0B5D; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **N1.4** `0B5D 0B4D 0B1C 0B54`. **U+0B54 isn't in the cmap either**; the same as row 3.
  - *Per-character:* 857 `uni0B22.BRACKET.varAlt01` ← 0B5D; 0 `.notdef` ← 0B54; 57 `uni0B3C` ← 0B5D; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **N1.5** `0B5D 0B4D 0B1C 0B55`. **Not between.** U+0B55 (565 `uni0b55`, −355, −69) comes **last**, after the subjoined Ja, and the merged `uni0B5D.base.alt` (479) is kept.
  - *Per-character:* 479 `uni0B5D.base.alt` ← 0B5D; 188 `uni0B4D0B1C` ← 0B4D+0B1C; 565 `uni0b55` ← 0B55
- **N1.6** `0B5D 0B4D 0B1C 0B3F 0B01`. The i and candrabindu become one glyph (862 `iMatracandraBinduoriya.BRACKET.varAlt01`, x −703), and it **goes between Ddha and the nukta**.
  - *Per-character:* 857 `uni0B22.BRACKET.varAlt01` ← 0B5D; 862 `iMatracandraBinduoriya.BRACKET.varAlt01` ← 0B3F+0B01; 57 `uni0B3C` ← 0B5D; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **N1.7** `0B5D 0B01`. Rha's own glyph (884 `uni0B5D.BRACKET.varAlt01`) + candrabindu (x −528). **No split**: without a halant + consonant, the precomposed Rha glyph is used.
  - *Per-character:* 884 `uni0B5D.BRACKET.varAlt01` ← 0B5D; 852 `uni0B01.BRACKET.varAlt01` ← 0B01

**Controls for N1:**

| Control | Input | What it shows | Output | Circle? |
|---|---|---|---|---|
| 1 | `0B5D 0B4D 0B1C` | no sign (J4 5) | `479:0:691:0:0 188:0:0:-468:1` | no |
| 2 | `0B5D 0B4D 0B1C 0B3F` | + i (J4 control 9) | `857:0:734:0:0 60:0:0:-669:0 57:0:0:-673:-39 188:0:0:-713:-110` | no |
| 3 | `0B5D 0B4D 0B1C 0B48` | + ai (J4 7) | `69:0:534:0:0 857:0:734:0:0 75:0:0:-651:0 57:0:0:-673:-39 188:0:0:-713:-110` | no |
| 4 | `0B5D 0B4D 0B1C 0B47` | + e | `69:0:534:0:0 479:0:691:0:0 188:0:0:-468:1` | no |
| 5 | `0B5D 0B4D 0B1C 0B56` | + 0B56 alone | `857:0:734:0:0 75:0:0:-651:0 57:0:0:-673:-39 188:0:0:-713:-110` | no |
| 6 | `0B5D 0B4D 0B1C 0B57` | + 0B57 alone | `479:0:691:0:0 188:0:0:-468:1 76:0:201:0:0` | no |
| 7 | `0B5D 0B4D 0B1C 0B41` | + u | `479:0:691:0:0 188:0:0:-468:1 489:0:0:-520:-163` | no |
| 8 | `0B5D 0B4D 0B1C 0B02` | + anusvara | `479:0:691:0:0 188:0:0:-468:1 6:0:304:0:0` | no |
| 9 | `0B5D 0B4D 0B1C 0B03` | + visarga | `479:0:691:0:0 188:0:0:-468:1 7:0:451:0:0` | no |
| 10 | `0B5D 0B4D 0B1C 0B3E` | + aa | `479:0:691:0:0 188:0:0:-468:1 59:0:201:0:0` | no |
| 11 | `0B5D 0B4D 0B1C 0B40` | + ii | `479:0:691:0:0 188:0:0:-468:1 62:0:313:0:0` | no |
| 12 | `0B5D 0B4D 0B1C 0B62` | + vocalic l (0B62) | `479:0:691:0:0 188:0:0:-468:1 873:0:0:-541:113` | no |
| 13 | `0B5D 0B55` | 0B55 on Rha alone | `884:0:734:0:0 565:0:0:-369:-69` | no |
| 14 | `0B15 0B55` | 0B55 on Ka | `871:0:752:0:0 565:0:0:-385:-69` | no |
| 15 | `0B5D 0B53` | 0B53 on Rha alone | `884:0:734:0:0 0:0:1229:0:0` | no |
| 16 | `0B15 0B01` | candrabindu on Ka | `871:0:752:0:0 852:0:0:-528:0` | no |
| 17 | `25CC 0B55` | 0B55 on a typed circle | `105:0:800:0:0 565:0:0:-383:-68` | **yes**, glyph position 1 |

**Rule observed for N1:**

- With a nukta base followed by **halant + consonant**, these **go between the base glyph and the nukta glyph**: **candrabindu U+0B01** (1, 2), the i + candrabindu glyph (6), and, from statement 6, the **i** and the **ai's U+0B56 part**. U+0B56 on its own does the same (control 5).
- **U+0B53 and U+0B54 aren't in this font.** As `.notdef` they also land between, and the marks after them lose their positions (3, 4). That tells you where the font-less character is placed, not how a font that has these signs would draw them.
- **These don't go between:** U+0B55 (5), e, aa, ii, the 0B57 au mark, u, vocalic l, anusvara and visarga (controls 4, 6–12). They're placed before the base or after the subjoined consonant, and the merged `uni0B5D.base.alt` stays.
- **Whenever a sign lands between them**, the font's merged Rha glyph isn't used. The base is drawn as plain Ddha (857) + a separate nukta, and the subjoined Ja moves to (−713, −110) instead of (−468, +1).

## N2. A reph in front of Rha

| # | Input | Output | Circle? |
|---|---|---|---|
| 1 | `0B30 0B4D 0B5D` | `884:0:734:0:0 82:0:0:-486:0` | no |
| 2 | `0B30 0B4D 0B5D 0B4D 0B1C` | `479:0:691:0:0 82:0:0:-486:0 188:0:0:-468:1` | no |
| 3 | `0B30 0B4D 0B5D 0B4D 0B1C 0B3F` | `857:0:734:0:0 392:0:0:-769:0 57:0:0:-673:-39 188:0:0:-713:-110` | no |
| 4 | `0B30 0B4D 0B22 0B3C 0B4D 0B1C` | `479:0:691:0:0 82:0:0:-486:0 188:0:0:-468:1` | no |

- **N2.1** `0B30 0B4D 0B5D`. Rha (884) + reph (82 `uni0B300B4D`, x −486) after it. No split.
  - *Per-character:* 884 `uni0B5D.BRACKET.varAlt01` ← 0B5D; 82 `uni0B300B4D` ← 0B30+0B4D
- **N2.2** `0B30 0B4D 0B5D 0B4D 0B1C`. The merged `uni0B5D.base.alt` (479), **then the reph**, then subjoined Ja. The nukta is inside 479, so no split appears. With Ka + nukta, where the nukta stays its own glyph, the reph **does** land between the base and the nukta (control 8).
  - *Per-character:* 479 `uni0B5D.base.alt` ← 0B5D; 82 `uni0B300B4D` ← 0B30+0B4D; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **N2.3** `0B30 0B4D 0B5D 0B4D 0B1C 0B3F`. **Split.** Ddha (857), then the i and the reph as **one glyph** (392 `iMatrarephoriya`, x −769), then the nukta (−673, −39), then subjoined Ja (−713, −110). The i + reph glyph is between the base and the nukta.
  - *Per-character:* 857 `uni0B22.BRACKET.varAlt01` ← 0B5D; 392 `iMatrarephoriya` ← 0B3F; 57 `uni0B3C` ← 0B5D; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **N2.4** `0B30 0B4D 0B22 0B3C 0B4D 0B1C`. **Identical output to row 2.**
  - *Per-character:* 479 `uni0B5D.base.alt` ← 0B22+0B3C; 82 `uni0B300B4D` ← 0B30+0B4D; 188 `uni0B4D0B1C` ← 0B4D+0B1C

**Controls for N2:**

| Control | Input | What it shows | Output | Circle? |
|---|---|---|---|---|
| 1 | `0B30 0B4D 0B22` | reph + Ddha | `857:0:734:0:0 82:0:0:-486:0` | no |
| 2 | `0B30 0B4D 0B22 0B3C` | reph + Ddha + nukta | `884:0:734:0:0 82:0:0:-486:0` | no |
| 3 | `0B30 0B4D 0B15` | reph + Ka | `871:0:752:0:0 82:0:0:-486:0` | no |
| 4 | `0B30 0B4D 0B5D 0B3F` | reph + Rha + i (no halant + consonant) | `884:0:734:0:0 392:0:0:-769:0` | no |
| 5 | `0B30 0B4D 0B5D 0B4D 0B1C 0B48` | row 2 + ai | `69:0:534:0:0 857:0:734:0:0 401:0:0:-702:0 57:0:0:-673:-39 188:0:0:-713:-110` | no |
| 6 | `0B30 0B4D 0B15 0B4D 0B1C` | reph + Ka + halant + Ja (no nukta) | `143:0:712:0:0 82:0:0:-486:0 188:0:0:-467:0` | no |
| 7 | `0B30 0B4D 0B15 0B3C` | reph + Ka + nukta | `871:0:752:0:0 57:0:0:-676:-38 82:0:0:-486:0` | no |
| 8 | `0B30 0B4D 0B15 0B3C 0B4D 0B1C` | reph + Ka + nukta + halant + Ja | `871:0:752:0:0 82:0:0:-486:0 57:0:0:-676:-38 188:0:0:-514:-110` | no |
| 9 | `0B30 0B4D 0B15 0B3C 0B4D 0B1C 0B3F` | the same + i | `871:0:752:0:0 392:0:0:-785:0 57:0:0:-676:-38 188:0:0:-514:-110` | no |

**Rule observed for N2:**

- **The reph goes there too**, in glyph order. With Ka + nukta + halant + Ja (control 8), the reph comes between Ka and the nukta. With Ka + nukta and no halant + consonant (control 7), it comes after the nukta.
- **With Rha, the reph alone shows no split** (2, 4). The merged `base.alt` glyph, which already contains the nukta, is in place, and the reph comes after it.
- **With i or ai, the reph merges with the sign** (392 `iMatrarephoriya`; `rephaiLengthoriya.umbrella`, control 5), and that merged glyph goes between Ddha and the nukta (3).

## N3. Other nukta bases and other consonants after the halant, with i

| # | Input | Output | Circle? |
|---|---|---|---|
| 1 | `0B5C 0B4D 0B1C 0B3F` | `855:0:734:0:0 60:0:0:-670:0 57:0:0:-680:-39 188:0:0:-655:-110` | no |
| 2 | `0B5C 0B4D 0B1C 0B48` | `69:0:534:0:0 855:0:734:0:0 75:0:0:-651:0 57:0:0:-680:-39 188:0:0:-655:-110` | no |
| 3 | `0B5F 0B4D 0B1C 0B3F` | `78:0:848:0:0 61:0:0:-798:0 188:0:0:-723:-110` | no |
| 4 | `0B15 0B3C 0B4D 0B37 0B3F` | `871:0:752:0:0 60:0:0:-685:0 57:0:0:-676:-38 211:0:0:-494:-110` | no |
| 5 | `0B5D 0B4D 0B30 0B3F` | `857:0:734:0:0 60:0:0:-669:0 57:0:0:-673:-39 206:0:0:-537:-10` | no |
| 6 | `0B5D 0B4D 0B2F 0B3F` | `857:0:734:0:0 60:0:0:-669:0 57:0:0:-673:-39 205:0:0:-691:-111` | no |
| 7 | `0B5D 0B4D 0B1C 0B4D 0B30 0B3F` | `857:0:734:0:0 60:0:0:-669:0 57:0:0:-673:-39 188:0:0:-713:-110 206:0:0:-537:-10` | no |
| 8 | `0B5D 0B3F` | `884:0:734:0:0 60:0:0:-669:0` | no |

- **N3.1** `0B5C 0B4D 0B1C 0B3F`. **Split with Rra too:** Dda (855 `uni0B21.BRACKET.varAlt01`), i (60, x −670), nukta (−680, −39), subjoined Ja (−655, −110). Without the i, the merged `uni0B5C.base.alt` (478) is used (control 1).
  - *Per-character:* 855 `uni0B21.BRACKET.varAlt01` ← 0B5C; 60 `uni0B3F` ← 0B3F; 57 `uni0B3C` ← 0B5C; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **N3.2** `0B5C 0B4D 0B1C 0B48`. The e-part (69) goes in front; then Dda, the 0B56 part (75 `uni0B56.umbrella`), the **nukta**, subjoined Ja. **The 0B56 part is between Dda and the nukta.**
  - *Per-character:* 69 `uni0B47` ← 0B48; 855 `uni0B21.BRACKET.varAlt01` ← 0B5C; 75 `uni0B56.umbrella` ← 0B48; 57 `uni0B3C` ← 0B5C; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **N3.3** `0B5F 0B4D 0B1C 0B3F`. **No nukta to split:** Yya has its own glyph (78 `uni0B5F`) and no separate nukta appears. Glyph order: Yya, i (61 `uni0B3F.wide`, x −798), subjoined Ja. The ai behaves the same (control 4, with `uni0B56.stem`).
  - *Per-character:* 78 `uni0B5F` ← 0B5F; 61 `uni0B3F.wide` ← 0B3F; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **N3.4** `0B15 0B3C 0B4D 0B37 0B3F`. **Split with Ka + nukta too:** Ka (871), i (x −685), nukta (−676, −38), subjoined Ssa (211 `uni0B4D0B37`). Without the i: Ka, nukta, subjoined Ssa (control 5).
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 60 `uni0B3F` ← 0B3F; 57 `uni0B3C` ← 0B3C; 211 `uni0B4D0B37` ← 0B4D+0B37
- **N3.5** `0B5D 0B4D 0B30 0B3F`. **Split:** Ddha, i, nukta, ra-phala (206 `uni0B4D0B30`, −537, −10). Without the i, the whole line is **one ligature, 141 `rharaoriya`** (control 7).
  - *Per-character:* 857 `uni0B22.BRACKET.varAlt01` ← 0B5D; 60 `uni0B3F` ← 0B3F; 57 `uni0B3C` ← 0B5D; 206 `uni0B4D0B30` ← 0B4D+0B30
- **N3.6** `0B5D 0B4D 0B2F 0B3F`. **Split:** Ddha, i, nukta, subjoined Ya (205 `uni0B4D0B2F`). Without the i: `base.alt` + subjoined Ya (control 8).
  - *Per-character:* 857 `uni0B22.BRACKET.varAlt01` ← 0B5D; 60 `uni0B3F` ← 0B3F; 57 `uni0B3C` ← 0B5D; 205 `uni0B4D0B2F` ← 0B4D+0B2F
- **N3.7** `0B5D 0B4D 0B1C 0B4D 0B30 0B3F`. **Split:** Ddha, i, nukta, subjoined Ja, subjoined Ra. The i goes between the base and the nukta, ahead of both subjoined forms.
  - *Per-character:* 857 `uni0B22.BRACKET.varAlt01` ← 0B5D; 60 `uni0B3F` ← 0B3F; 57 `uni0B3C` ← 0B5D; 188 `uni0B4D0B1C` ← 0B4D+0B1C; 206 `uni0B4D0B30` ← 0B4D+0B30
- **N3.8** `0B5D 0B3F`. Rha's own glyph (884) + i (x −669). **No split**: without a halant + consonant, the precomposed glyph is used. The decomposed Ddha + nukta + i gives the same (control 11).
  - *Per-character:* 884 `uni0B5D.BRACKET.varAlt01` ← 0B5D; 60 `uni0B3F` ← 0B3F

**Controls for N3:**

| Control | Input | What it shows | Output | Circle? |
|---|---|---|---|---|
| 1 | `0B5C 0B4D 0B1C` | row 1 without the i | `478:0:691:0:0 188:0:0:-467:0` | no |
| 2 | `0B5C 0B4D 0B1C 0B47` | row 1 with e in place of i | `69:0:534:0:0 478:0:691:0:0 188:0:0:-467:0` | no |
| 3 | `0B5F 0B4D 0B1C` | row 3 without the i | `78:0:848:0:0 188:0:0:-723:-110` | no |
| 4 | `0B5F 0B4D 0B1C 0B48` | row 3 with ai in place of i | `69:0:534:0:0 78:0:848:0:0 74:0:0:-647:0 188:0:0:-723:-110` | no |
| 5 | `0B15 0B3C 0B4D 0B37` | row 4 without the i | `871:0:752:0:0 57:0:0:-676:-38 211:0:0:-494:-110` | no |
| 6 | `0B15 0B4D 0B37 0B3F` | row 4 without the nukta | `259:0:785:0:0 60:0:0:-697:0` | no |
| 7 | `0B5D 0B4D 0B30` | row 5 without the i | `141:0:691:0:0` | no |
| 8 | `0B5D 0B4D 0B2F` | row 6 without the i | `479:0:691:0:0 205:0:0:-446:0` | no |
| 9 | `0B5D 0B4D 0B1C 0B4D 0B30` | row 7 without the i | `479:0:691:0:0 188:0:0:-468:1 206:0:0:-520:-173` | no |
| 10 | `0B5D 0B48` | Rha + ai, no halant + consonant | `69:0:534:0:0 884:0:734:0:0 75:0:0:-651:0` | no |
| 11 | `0B22 0B3C 0B3F` | Ddha + nukta + i (decomposed row 8) | `884:0:734:0:0 60:0:0:-669:0` | no |
| 12 | `0B21 0B3C 0B4D 0B1C 0B3F` | row 1 decomposed (Dda + nukta) | `855:0:734:0:0 60:0:0:-670:0 57:0:0:-680:-39 188:0:0:-655:-110` | no |
| 13 | `0B5C 0B3F` | Rra + i alone | `887:0:734:0:0 60:0:0:-670:0` | no |
| 14 | `0B5F 0B3F` | Yya + i alone | `78:0:848:0:0 61:0:0:-798:0` | no |
| 15 | `0B22 0B4D 0B1C 0B3F` | Ddha (no nukta) + halant + Ja + i | `156:0:691:0:0 60:0:0:-655:0 188:0:0:-468:1` | no |
| 16 | `0B15 0B3C 0B4D 0B37 0B01` | row 4's base + candrabindu | `871:0:752:0:0 852:0:0:-528:0 57:0:0:-676:-38 211:0:0:-494:-110` | no |
| 17 | `0B15 0B3C 0B4D 0B37 0B55` | row 4's base + 0B55 | `871:0:752:0:0 57:0:0:-676:-38 211:0:0:-494:-110 565:0:0:-385:-69` | no |
| 18 | `0B15 0B3C 0B4D 0B37 0B48` | row 4's base + ai | `69:0:534:0:0 871:0:752:0:0 75:0:0:-651:0 57:0:0:-676:-38 211:0:0:-494:-110` | no |
| 19 | `0B15 0B3C 0B4D 0B37 0B41` | row 4's base + u | `871:0:752:0:0 57:0:0:-676:-38 211:0:0:-494:-110 489:0:0:-647:0` | no |
| 20 | `0B15 0B3C 0B3F` | Ka + nukta + i, no halant + consonant | `871:0:752:0:0 57:0:0:-676:-38 60:0:0:-685:0` | no |

**Rule observed for N3:**

- **It isn't specific to Rha.** It happens with Rra (1, 2) and Ka + nukta (4), and with every consonant tried after the halant: Ja, Ssa, Ra, Ya, and Ja + Ra (5–7). For Rha + halant + Ra, the font's single `rharaoriya` ligature (control 7) is lost too.
- **It needs a halant + consonant after the base.** Rha + i, Rha + ai, Rha + candrabindu, Ka + nukta + i and Rra + i keep the base and nukta together, or use the precomposed glyph, with the sign after them (8; N1 7; controls 10, 11, 13, 20).
- **Yya (U+0B5F) isn't affected**: in this font it stays a single glyph with no separate nukta (3; controls 3, 4, 14).
- **Overall:** when a base with a nukta is followed by halant + consonant, the i, the ai's U+0B56 part, candrabindu and the reph (and anything merged with them) are placed between the base and its nukta. U+0B55 isn't, and nor are the pre-base, post-base or below-base signs. When something does land between, the font's merged base + nukta glyphs can't be used.

## Notes for the author chat

- **Between the base and the nukta** (before halant + consonant): the i, the ai's U+0B56 part (alone too), candrabindu, the reph, and their merged glyphs (i + candrabindu, i + reph, reph + ai length mark). **Not between:** U+0B55, e, aa, ii, 0B57, u, vocalic l, anusvara and visarga.
- **U+0B53 and U+0B54 can't be checked with this font**: they're `.notdef` here. The answer for them only says where a `.notdef` is placed.
- **The reph lands there too, but the Rha lines can't show it**, because the font's merged `base.alt` glyph forms first. Ka + nukta (N2 controls 7–9) shows it.
- The coordinator's note mentioned Bengali, but the file has Odia inputs only, so this statement covers Odia only.

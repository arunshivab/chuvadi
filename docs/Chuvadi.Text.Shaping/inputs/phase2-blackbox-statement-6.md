# HarfBuzz black-box statement 6: J1 to J4 (Bengali and Odia), Text.Shaping phase 2

**From:** the Phase B test chat, 27 November 2026. **For:** the Text.Shaping chat, via the coordinator.
**Answers:** `phase2-blackbox-questions-6.md` (SHA-256 `baa22d01560c0d260aa321fc572e7ccb19813f69e183ae622d577a7302de66df`).
**Method:** clean-room, behaviour only, observed by shaping the fonts. No implementation's source or internals were read.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off); default language; LTR; the script set explicitly (`Beng`, `Orya`); **cluster level 0** for every output.
- Fonts: the unwrapped sfnt files, both hashes matching the question file: Bengali `8903cf05…3cfd647` and Odia `44719d51…4c486`. **No font was missing.**
- **Coverage:** every input character is in its font's cmap; no `.notdef`. ZWJ and ZWNJ come out as zero-width `space` glyphs (7 in Bengali, 3 in Odia). U+00AD, used only in one J2 control, isn't in the Bengali cmap and comes out as the same zero-width glyph 7.
- **Per-character view:** a second shaping at the per-character cluster level. The *Per-character* line lists each glyph in output order as `glyph-id name ← source characters`. When one glyph covers several characters, they're joined with `+`. An inserted circle is labelled as inserted. Glyph names are given throughout, so conjunct, phala, reph, half, below-base and init forms can be read off by name.
- **Controls:** after each group there's a table of extra lines I shaped to read the answers: the same pair without the nukta, the same syllable on its own, and so on. They're labelled "control n" in the text. They aren't part of the question set.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units. Dotted circles: Bengali 6, Odia 105.

## J1. Bengali: a consonant with a nukta after a halant

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Bengali | `099A 09CD 09A8` | `207:0:553:0:0 310:2:0:-504:-40` | no |
| 2 | Bengali | `099A 09CD 09A8 09BC` | `207:0:553:0:0 310:2:0:-504:-40 57:2:0:-386:-165` | no |
| 3 | Bengali | `0995 09CD 09A8 09BC` | `196:0:801:0:0 308:2:0:-693:-88 57:2:0:-576:-139` | no |
| 4 | Bengali | `09B8 09CD 09DD` | `253:0:623:0:0 263:2:280:0:0 57:2:0:-284:0` | no |
| 5 | Bengali | `09B8 09CD 09A2 09BC` | `253:0:623:0:0 263:2:280:0:0 57:2:0:-284:0` | no |
| 6 | Bengali | `09B8 09CD 09DD 09C8` | `403:0:361:0:0 253:0:623:0:0 263:0:280:0:0 57:0:0:-284:0` | no |
| 7 | Bengali | `0995 09CD 09DD 09C8` | `25:0:807:0:0 70:0:0:-393:0 67:2:361:0:0 38:2:547:0:0 57:2:0:-284:0` | no |
| 8 | Bengali | `09B2 09CD 09DC` | `243:0:668:0:0 262:2:261:0:0 57:2:0:-292:0` | no |
| 9 | Bengali | `09B2 09CD 09DC 09BC` | `243:0:668:0:0 262:2:261:0:0 57:2:0:-292:0 57:2:0:-292:0` | no |
| 10 | Bengali | `09A8 09CD 09A0 09BC` | `349:0:567:0:0 261:2:138:0:0 324:2:0:-670:25 339:2:0:-443:0 57:2:0:-279:-24` | no |
| 11 | Bengali | `09AF 09CD 09AD 09BC` | `50:0:626:0:0 70:0:0:-172:0 48:2:701:0:0 57:2:0:-294:8` | no |
| 12 | Bengali | `09B6 09CD 09AF` | `53:0:681:0:0 133:0:270:0:0` | no |
| 13 | Bengali | `09B6 09CD 09AF 09CD 09AD 09BC` | `53:0:681:0:0 70:0:0:-172:0 50:2:626:0:0 70:2:0:-172:0 48:4:701:0:0 57:4:0:-294:8` | no |
| 14 | Bengali | `09B0 09CD 09AB` | `46:0:833:0:0 132:0:0:-350:0` | no |
| 15 | Bengali | `09B0 09CD 09AB 09BC` | `46:0:833:0:0 57:0:0:-624:126 132:0:0:-350:0` | no |
| 16 | Bengali | `09F0 09CD 09AB 09BC` | `46:0:833:0:0 57:0:0:-624:126 132:0:0:-350:0` | no |

- **J1.1** `099A 09CD 09A8`. Half Ca (207 `uni099A09CD.half2`) + Na in its below-base form (310 `uni09A8.blws2`, −504, −40). Two clusters at level 0, 0 and 2: the below form isn't reordered, so it keeps its own cluster.
  - *Per-character:* 207 `uni099A09CD.half2` ← 099A+09CD; 310 `uni09A8.blws2` ← 09A8
- **J1.2** `099A 09CD 09A8 09BC`. **Same glyphs as row 1**, plus the nukta (57) on the below-base Na (−386, −165). The conjunct is kept. No circle.
  - *Per-character:* 207 `uni099A09CD.half2` ← 099A+09CD; 310 `uni09A8.blws2` ← 09A8; 57 `uni09BC` ← 09BC
- **J1.3** `0995 09CD 09A8 09BC`. Half Ka (196 `uni099509CD.half`) + below-base Na (308 `uni09A8.blws`), nukta on it (−576, −139). Same as Ka + H + Na without the nukta (control 1) plus the nukta. **Ka before the halant doesn't block anything here.**
  - *Per-character:* 196 `uni099509CD.half` ← 0995+09CD; 308 `uni09A8.blws` ← 09A8; 57 `uni09BC` ← 09BC
- **J1.4** `09B8 09CD 09DD`. Half Sa (253 `uni09B809CD.half4`) + Ddha in its `.side` form (263 `uni09A2.side`) + nukta (−284, 0). The precomposed Rha is decomposed and **does** join Sa: no visible halant.
  - *Per-character:* 253 `uni09B809CD.half4` ← 09B8+09CD; 263 `uni09A2.side` ← 09DD; 57 `uni09BC` ← 09DD
- **J1.5** `09B8 09CD 09A2 09BC`. **Identical output to row 4.** Per-character, the nukta comes from character 3 here and from the precomposed 09DD in row 4.
  - *Per-character:* 253 `uni09B809CD.half4` ← 09B8+09CD; 263 `uni09A2.side` ← 09A2; 57 `uni09BC` ← 09BC
- **J1.6** `09B8 09CD 09DD 09C8`. The ai takes its init form (403 `uni09C8.init`) and goes **in front of the whole cluster**; half Sa, Ddha.side, nukta. All cluster 0: one syllable.
  - *Per-character:* 403 `uni09C8.init` ← 09C8; 253 `uni09B809CD.half4` ← 09B8+09CD; 263 `uni09A2.side` ← 09DD; 57 `uni09BC` ← 09DD
- **J1.7** `0995 09CD 09DD 09C8`. **Split.** Ka (25) + visible halant (70, x −393) in cluster 0; then the ai in its plain form (67 `uni09C8`, not init) **in front of Ddha only**, Ddha (38), nukta, in cluster 2. The same with no nukta (control 8).
  - *Per-character:* 25 `uni0995` ← 0995; 70 `uni09CD` ← 09CD; 67 `uni09C8` ← 09C8; 38 `uni09A2` ← 09DD; 57 `uni09BC` ← 09DD
- **J1.8** `09B2 09CD 09DC`. Half La (243 `uni09B209CD.half3`) + Dda in its `.side` form (262 `uni09A1.side`) + nukta (−292, 0). The precomposed Rra joins La.
  - *Per-character:* 243 `uni09B209CD.half3` ← 09B2+09CD; 262 `uni09A1.side` ← 09DC; 57 `uni09BC` ← 09DC
- **J1.9** `09B2 09CD 09DC 09BC`. As row 8, with the **second nukta drawn at the same offset as the first** (−292, 0, stacked). No circle; both nuktas are in cluster 2 at level 0.
  - *Per-character:* 243 `uni09B209CD.half3` ← 09B2+09CD; 262 `uni09A1.side` ← 09DC; 57 `uni09BC` ← 09DC; 57 `uni09BC` ← 09BC
- **J1.10** `09A8 09CD 09A0 09BC`. The Na + Ttha conjunct forms: 349 `uni09A809CD.headline`, 261 `uni09A0.side`, 324 `uni09A809CD.float`, 339 `uni09A0.top2`, then the nukta (−279, −24). Same as without the nukta (control 5), plus the nukta.
  - *Per-character:* 349 `uni09A809CD.headline` ← 09A8+09CD; 261 `uni09A0.side` ← 09A0; 324 `uni09A809CD.float` ← 09A0; 339 `uni09A0.top2` ← 09A0; 57 `uni09BC` ← 09BC
- **J1.11** `09AF 09CD 09AD 09BC`. No conjunct. Ya (50) + visible halant (x −172), cluster 0; Bha (48) + nukta in cluster 2. Without the nukta (control 6) it's the same, so this font has no Ya + Bha form either way.
  - *Per-character:* 50 `uni09AF` ← 09AF; 70 `uni09CD` ← 09CD; 48 `uni09AD` ← 09AD; 57 `uni09BC` ← 09BC
- **J1.12** `09B6 09CD 09AF`. Sha (53) + ya-phala (133 `uni09AF.pstf`). One cluster.
  - *Per-character:* 53 `uni09B6` ← 09B6; 133 `uni09AF.pstf` ← 09CD+09AF
- **J1.13** `09B6 09CD 09AF 09CD 09AD 09BC`. **No ya-phala.** Sha, visible halant, full Ya (50), visible halant, Bha + nukta: three clusters (0, 2, 4). Without the nukta (control 7) the output is the same.
  - *Per-character:* 53 `uni09B6` ← 09B6; 70 `uni09CD` ← 09CD; 50 `uni09AF` ← 09AF; 70 `uni09CD` ← 09CD; 48 `uni09AD` ← 09AD; 57 `uni09BC` ← 09BC
- **J1.14** `09B0 09CD 09AB`. Pha (46), then the reph (132 `uni09B009CD`, x −350) after it. One cluster.
  - *Per-character:* 46 `uni09AB` ← 09AB; 132 `uni09B009CD` ← 09B0+09CD
- **J1.15** `09B0 09CD 09AB 09BC`. **The reph stays**: Pha, nukta (−624, +126), reph (x −350) after the nukta. One cluster.
  - *Per-character:* 46 `uni09AB` ← 09AB; 57 `uni09BC` ← 09BC; 132 `uni09B009CD` ← 09B0+09CD
- **J1.16** `09F0 09CD 09AB 09BC`. **Identical output to row 15.** The Assamese Ra (09F0) + halant gives the same reph glyph 132. Without the nukta, 09F0 also matches 09B0 (control 14 vs row 14).
  - *Per-character:* 46 `uni09AB` ← 09AB; 57 `uni09BC` ← 09BC; 132 `uni09B009CD` ← 09F0+09CD

**Controls for J1:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Bengali | `0995 09CD 09A8` | row 3 without the nukta | `196:0:801:0:0 308:2:0:-693:-88` | no |
| 2 | Bengali | `0995 09CD 09A2` | Ka + halant + Ddha (H7 6 without the nukta) | `25:0:807:0:0 70:0:0:-393:0 38:2:547:0:0` | no |
| 3 | Bengali | `09B8 09CD 09A2` | row 5 without the nukta | `253:0:623:0:0 263:2:280:0:0` | no |
| 4 | Bengali | `09B2 09CD 09A1` | row 9 base: La + H + Dda | `243:0:668:0:0 262:2:261:0:0` | no |
| 5 | Bengali | `09A8 09CD 09A0` | row 10 without the nukta | `349:0:567:0:0 261:2:138:0:0 324:2:0:-670:25 339:2:0:-443:0` | no |
| 6 | Bengali | `09AF 09CD 09AD` | row 11 without the nukta | `50:0:626:0:0 70:0:0:-172:0 48:2:701:0:0` | no |
| 7 | Bengali | `09B6 09CD 09AF 09CD 09AD` | row 13 without the nukta | `53:0:681:0:0 70:0:0:-172:0 50:2:626:0:0 70:2:0:-172:0 48:4:701:0:0` | no |
| 8 | Bengali | `0995 09CD 09A2 09C8` | row 7 spelled without the nukta | `25:0:807:0:0 70:0:0:-393:0 67:2:361:0:0 38:2:547:0:0` | no |
| 9 | Bengali | `09B8 09CD 09A2 09C8` | row 6 spelled without the nukta | `403:0:361:0:0 253:0:623:0:0 263:0:280:0:0` | no |
| 10 | Bengali | `0995 09CD 09A1` | Ka + H + Dda (H7 5 base) | `25:0:807:0:0 70:0:0:-393:0 37:2:712:0:0` | no |
| 11 | Bengali | `0995 09CD 09AF` | Ka + H + Ya: ya-phala | `25:0:807:0:0 133:0:270:0:0` | no |
| 12 | Bengali | `0995 09CD 09AF 09BC` | Ka + H + Ya + nukta (H7 2) | `25:0:807:0:0 70:0:0:-393:0 50:2:626:0:0 57:2:0:-396:108` | no |
| 13 | Bengali | `09B6 09CD 09AF 09BC` | row 12 + nukta | `53:0:681:0:0 70:0:0:-172:0 50:2:626:0:0 57:2:0:-396:108` | no |
| 14 | Bengali | `09F0 09CD 09AB` | row 16 without the nukta | `46:0:833:0:0 132:0:0:-350:0` | no |
| 15 | Bengali | `09B0 09CD 0995 09BC` | Ra + H + Ka + nukta | `25:0:807:0:0 57:0:0:-612:134 132:0:0:-361:0` | no |
| 16 | Bengali | `09A1 09BC 09BC` | Dda + two nuktas | `37:0:712:0:0 57:0:0:-307:0 57:0:0:-307:0` | no |
| 17 | Bengali | `09B2 09CD 09A1 09BC` | La + H + Dda + nukta (row 8 decomposed) | `243:0:668:0:0 262:2:261:0:0 57:2:0:-292:0` | no |

**Rule observed for J1:**

- **The nukta never changes what the pair forms.** Each output is the same pair without the nukta, plus a nukta glyph on the second consonant (row 2 against row 1; rows 3, 5, 10, 11, 13 against controls 1, 3, 5, 6, 7; row 8 against control 4). Precomposed Rha and Rra give the same output as their decomposed spellings (4 = 5; 8 = control 17).
- **So the H7 split comes from the font, not from the nukta or the consonant before the halant.** Ka + halant + Ddha and Ka + halant + Dda have no form in this font even without a nukta (controls 2, 10). The halant stays visible, and the second letter starts a new syllable with its own signs (7, control 8). Sa + Ddha and La + Dda do have a form, and they join with the nukta too (4, 8).
- **The one nukta case that differs is Ya:** Ya + nukta (Yya) after a halant takes no ya-phala (control 12 against control 11; control 13 against row 12), while plain Ya does (control 11, row 12).
- **Ya isn't a phala when another halant + consonant follows it** (13 and control 7). This font has no Ya + Bha form (11, control 6), so every halant stays visible and there are three clusters.
- **The reph stays with a nukta** on the consonant after it, and it goes after the nukta (15, control 15). **U+09F0 + halant makes the same reph** as U+09B0 (16, control 14).
- **A second nukta** is drawn at the same offset as the first, with no circle (9, control 16).

## J2. Bengali init after a joiner at the start

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Bengali | `09AE 09CB` | `398:0:361:0:0 49:0:612:0:0 59:0:266:0:0` | no |
| 2 | Bengali | `200D 09AE 09CB` | `7:0:0:0:0 66:1:361:0:0 49:1:612:0:0 59:1:266:0:0` | no |
| 3 | Bengali | `200C 09AE 09CB` | `7:0:0:0:0 66:1:361:0:0 49:1:612:0:0 59:1:266:0:0` | no |
| 4 | Bengali | `0020 200D 09AE 09CB` | `7:0:260:0:0 7:0:0:0:0 66:2:361:0:0 49:2:612:0:0 59:2:266:0:0` | no |
| 5 | Bengali | `0995 200D 09AE 09CB` | `25:0:807:0:0 7:0:0:0:0 66:2:361:0:0 49:2:612:0:0 59:2:266:0:0` | no |
| 6 | Bengali | `200D 0995 09C7` | `7:0:0:0:0 66:1:361:0:0 25:1:807:0:0` | no |
| 7 | Bengali | `0020 09AE 09CB` | `7:0:260:0:0 398:1:361:0:0 49:1:612:0:0 59:1:266:0:0` | no |

- **J2.1** `09AE 09CB`. The o splits; its e-part takes the **init** form (398 `uni09C7.init`) in front of Ma, and the aa-part (59) follows.
  - *Per-character:* 398 `uni09C7.init` ← 09CB; 49 `uni09AE` ← 09AE; 59 `uni09BE` ← 09CB
- **J2.2** `200D 09AE 09CB`. ZWJ (zero-width 7) in cluster 0, then the e-part in its **plain form** (66 `uni09C7`, **not init**), Ma, aa-part in cluster 1.
  - *Per-character:* 7 `space` ← 200D; 66 `uni09C7` ← 09CB; 49 `uni09AE` ← 09AE; 59 `uni09BE` ← 09CB
- **J2.3** `200C 09AE 09CB`. **Same as row 2**: ZWNJ first, plain e-part, no init.
  - *Per-character:* 7 `space` ← 200C; 66 `uni09C7` ← 09CB; 49 `uni09AE` ← 09AE; 59 `uni09BE` ← 09CB
- **J2.4** `0020 200D 09AE 09CB`. Space (7, advance 260), ZWJ, then the plain e-part: **no init**.
  - *Per-character:* 7 `space` ← 0020; 7 `space` ← 200D; 66 `uni09C7` ← 09CB; 49 `uni09AE` ← 09AE; 59 `uni09BE` ← 09CB
- **J2.5** `0995 200D 09AE 09CB`. Ka, ZWJ, then the plain e-part in front of Ma: **no init**. Without the ZWJ (control 1), no init either.
  - *Per-character:* 25 `uni0995` ← 0995; 7 `space` ← 200D; 66 `uni09C7` ← 09CB; 49 `uni09AE` ← 09AE; 59 `uni09BE` ← 09CB
- **J2.6** `200D 0995 09C7`. ZWJ, then the plain e-sign (66) in front of Ka: **no init**. At the start with no ZWJ, Ka + e gives the init form (control 10).
  - *Per-character:* 7 `space` ← 200D; 66 `uni09C7` ← 09C7; 25 `uni0995` ← 0995
- **J2.7** `0020 09AE 09CB`. Space, then the **init** e-part (398) in front of Ma.
  - *Per-character:* 7 `space` ← 0020; 398 `uni09C7.init` ← 09CB; 49 `uni09AE` ← 09AE; 59 `uni09BE` ← 09CB

**Controls for J2:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Bengali | `0995 09AE 09CB` | consonant before, no joiner | `25:0:807:0:0 66:1:361:0:0 49:1:612:0:0 59:1:266:0:0` | no |
| 2 | Bengali | `0995 200C 09AE 09CB` | consonant + ZWNJ before | `25:0:807:0:0 7:1:0:0:0 66:2:361:0:0 49:2:612:0:0 59:2:266:0:0` | no |
| 3 | Bengali | `002E 09AE 09CB` | full stop before | `430:0:268:0:0 398:1:361:0:0 49:1:612:0:0 59:1:266:0:0` | no |
| 4 | Bengali | `0030 09AE 09CB` | ASCII digit before | `432:0:572:0:0 398:1:361:0:0 49:1:612:0:0 59:1:266:0:0` | no |
| 5 | Bengali | `0041 09AE 09CB` | Latin A before | `448:0:639:0:0 66:1:361:0:0 49:1:612:0:0 59:1:266:0:0` | no |
| 6 | Bengali | `09E6 09AE 09CB` | Bengali digit before | `80:0:592:0:0 398:1:361:0:0 49:1:612:0:0 59:1:266:0:0` | no |
| 7 | Bengali | `00AD 09AE 09CB` | soft hyphen (00AD) before | `7:0:0:0:0 66:1:361:0:0 49:1:612:0:0 59:1:266:0:0` | no |
| 8 | Bengali | `200D 200D 09AE 09CB` | two ZWJs first | `7:0:0:0:0 7:0:0:0:0 66:2:361:0:0 49:2:612:0:0 59:2:266:0:0` | no |
| 9 | Bengali | `0995 09CD 09AE 09CB` | a conjunct start (Ka H Ma + o) | `400:0:321:0:0 134:0:892:0:0 59:0:266:0:0` | no |
| 10 | Bengali | `0995 09C7` | Ka + e at the start | `398:0:361:0:0 25:0:807:0:0` | no |
| 11 | Bengali | `0020 0995 09C7` | space + Ka + e | `7:0:260:0:0 398:1:361:0:0 25:1:807:0:0` | no |
| 12 | Bengali | `09AE 09C7 09AE 09CB` | Ma + e, then Ma + o | `398:0:361:0:0 49:0:612:0:0 66:2:361:0:0 49:2:612:0:0 59:2:266:0:0` | no |

**Rule observed for J2:**

- **The init form is used when the syllable is at the start of the text, or right after a space, full stop or digit** (rows 1, 7, controls 3, 4, 6, 10, 11).
- **It isn't used after ZWJ or ZWNJ, even after a space** (2–6, control 8), **after a soft hyphen** (control 7), **after a letter** (Latin A, a Bengali consonant, or a syllable ending in a vowel sign; controls 1, 2, 5, 12) or **after a consonant + ZWJ** (5).
- In Unicode general-category terms: a preceding letter (L*), mark (M*) or format character (Cf: ZWJ, ZWNJ, 00AD) blocks init; a space (Zs), punctuation (P*) or digit (Nd) doesn't. That's a summary of the characters tested here, not a list of every category.
- **A conjunct at the start also takes init** (control 9, `uni09C7.long.init` in front of the Ka + H + Ma ligature).
- Note: U+00AD isn't in the Bengali font's cmap; it came out as the zero-width glyph 7, the same glyph as the joiners.

## J3. A form that depends on what comes before the syllable

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Bengali | `09F1 09CD 200D 09B2` | `237:0:596:0:0 7:0:0:0:0 314:3:0:-566:-153 348:3:0:0:0` | no |
| 2 | Bengali | `09F1 09CD 09B2` | `237:0:596:0:0 314:2:0:-566:-153 348:2:0:0:0` | no |
| 3 | Bengali | `0020 09F1 09CD 200D 09B2` | `7:0:260:0:0 237:1:596:0:0 7:1:0:0:0 314:4:0:-566:-153 348:4:0:0:0` | no |
| 4 | Bengali | `0995 09F1 09CD 200D 09B2` | `25:0:807:0:0 237:1:596:0:0 7:1:0:0:0 314:4:0:-566:-153 348:4:0:0:0` | no |
| 5 | Bengali | `0995 09C7 09F1 09CD 200D 09B2` | `398:0:361:0:0 25:0:807:0:0 237:2:596:0:0 7:2:0:0:0 314:5:0:-566:-153 348:5:0:0:0` | no |
| 6 | Bengali | `0995 09BE 09F1 09CD 200D 09B2` | `25:0:807:0:0 59:0:266:0:0 237:2:596:0:0 7:2:0:0:0 314:5:0:-566:-153 348:5:0:0:0` | no |
| 7 | Bengali | `0995 09BF 09F1 09CD 200D 09B2` | `60:0:266:0:0 25:0:807:0:0 237:2:596:0:0 7:2:0:0:0 314:5:0:-566:-153 348:5:0:0:0` | no |
| 8 | Odia | `0B1B 0B4D 0B30` | `854:0:717:0:0` | no |
| 9 | Odia | `0B1B 0B41 0B4D` | `853:0:717:0:0 63:0:0:-614:0 77:0:0:-247:0` | no |
| 10 | Odia | `0B1B 0B41 0B4D 0B30` | `853:0:717:0:0 63:0:0:-614:0 77:0:0:-247:0 46:3:744:0:0` | no |
| 11 | Odia | `0B1B 0B41 0B4D 0B30 0B4D 200D 0B1B` | `853:0:717:0:0 63:0:0:-614:0 77:0:0:-247:0 46:3:744:0:0 77:3:0:-476:0 3:3:0:0:0 853:6:717:0:0` | no |
| 12 | Odia | `0B15 0B41 0B4D 0B15` | `871:0:752:0:0 63:0:0:-647:0 77:0:0:-280:0 871:3:752:0:0` | no |

- **J3.1** `09F1 09CD 200D 09B2`. Wa + halant as 237 `uni09AC09CD.half`, the ZWJ, La's below-base form (314 `uni09B2.blws`, −566, −153) and a headline piece (348 `headlinebeng.ba`). The ZWJ doesn't block La's below-base form. Wa is cluster 0 and La cluster 3.
  - *Per-character:* 237 `uni09AC09CD.half` ← 09F1+09CD; 7 `space` ← 200D; 314 `uni09B2.blws` ← 09B2; 348 `headlinebeng.ba` ← 09B2
- **J3.2** `09F1 09CD 09B2`. **The same glyphs as row 1**, without the ZWJ; La is cluster 2.
  - *Per-character:* 237 `uni09AC09CD.half` ← 09F1+09CD; 314 `uni09B2.blws` ← 09B2; 348 `headlinebeng.ba` ← 09B2
- **J3.3** `0020 09F1 09CD 200D 09B2`. The space, then **the same glyphs as row 1**.
  - *Per-character:* 7 `space` ← 0020; 237 `uni09AC09CD.half` ← 09F1+09CD; 7 `space` ← 200D; 314 `uni09B2.blws` ← 09B2; 348 `headlinebeng.ba` ← 09B2
- **J3.4** `0995 09F1 09CD 200D 09B2`. Ka, then **the same glyphs as row 1**. Ka is its own cluster 0; Wa is cluster 1.
  - *Per-character:* 25 `uni0995` ← 0995; 237 `uni09AC09CD.half` ← 09F1+09CD; 7 `space` ← 200D; 314 `uni09B2.blws` ← 09B2; 348 `headlinebeng.ba` ← 09B2
- **J3.5** `0995 09C7 09F1 09CD 200D 09B2`. Ka with the init e-sign (398) in front of it, then **the same glyphs as row 1**. The e goes in front of Ka only.
  - *Per-character:* 398 `uni09C7.init` ← 09C7; 25 `uni0995` ← 0995; 237 `uni09AC09CD.half` ← 09F1+09CD; 7 `space` ← 200D; 314 `uni09B2.blws` ← 09B2; 348 `headlinebeng.ba` ← 09B2
- **J3.6** `0995 09BE 09F1 09CD 200D 09B2`. Ka + aa, then **the same glyphs as row 1**.
  - *Per-character:* 25 `uni0995` ← 0995; 59 `uni09BE` ← 09BE; 237 `uni09AC09CD.half` ← 09F1+09CD; 7 `space` ← 200D; 314 `uni09B2.blws` ← 09B2; 348 `headlinebeng.ba` ← 09B2
- **J3.7** `0995 09BF 09F1 09CD 200D 09B2`. The i (60) in front of Ka, then **the same glyphs as row 1**.
  - *Per-character:* 60 `uni09BF` ← 09BF; 25 `uni0995` ← 0995; 237 `uni09AC09CD.half` ← 09F1+09CD; 7 `space` ← 200D; 314 `uni09B2.blws` ← 09B2; 348 `headlinebeng.ba` ← 09B2
- **J3.8** `0B1B 0B4D 0B30`. One ligature, 854 `charaoriya.BRACKET.varAlt01` (Chha + ra-phala). One cluster.
  - *Per-character:* 854 `charaoriya.BRACKET.varAlt01` ← 0B1B+0B4D+0B30
- **J3.9** `0B1B 0B41 0B4D`. Chha (853), u (63, x −614), then the halant (77, x −247) after the u. One cluster; no circle.
  - *Per-character:* 853 `uni0B1B.BRACKET.varAlt01` ← 0B1B; 63 `uni0B41` ← 0B41; 77 `uni0B4D` ← 0B4D
- **J3.10** `0B1B 0B41 0B4D 0B30`. **Ra starts a new syllable**: Chha, u and halant as in row 9 in cluster 0, then a full Ra (46) in **cluster 3**. No phala; nothing ligates across.
  - *Per-character:* 853 `uni0B1B.BRACKET.varAlt01` ← 0B1B; 63 `uni0B41` ← 0B41; 77 `uni0B4D` ← 0B4D; 46 `uni0B30` ← 0B30
- **J3.11** `0B1B 0B41 0B4D 0B30 0B4D 200D 0B1B`. As row 10, then Ra + visible halant (x −476) + ZWJ, all in **cluster 3** (**no reph**), then Chha in cluster 6. The Ra + H + ZWJ + Chha part has the same glyphs as on its own (control 5).
  - *Per-character:* 853 `uni0B1B.BRACKET.varAlt01` ← 0B1B; 63 `uni0B41` ← 0B41; 77 `uni0B4D` ← 0B4D; 46 `uni0B30` ← 0B30; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200D; 853 `uni0B1B.BRACKET.varAlt01` ← 0B1B
- **J3.12** `0B15 0B41 0B4D 0B15`. Ka, u (x −647), halant (x −280), then the second Ka in **cluster 3**. **No `kakaoriya` conjunct**, which forms without the u (control 7).
  - *Per-character:* 871 `uni0B15.BRACKET.varAlt01` ← 0B15; 63 `uni0B41` ← 0B41; 77 `uni0B4D` ← 0B4D; 871 `uni0B15.BRACKET.varAlt01` ← 0B15

**Controls for J3:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Bengali | `0995 09F1 09CD 09B2` | row 4 without the ZWJ | `25:0:807:0:0 237:1:596:0:0 314:3:0:-566:-153 348:3:0:0:0` | no |
| 2 | Bengali | `0995 09C7 09F1 09CD 09B2` | row 5 without the ZWJ | `398:0:361:0:0 25:0:807:0:0 237:2:596:0:0 314:4:0:-566:-153 348:4:0:0:0` | no |
| 3 | Bengali | `0995 09BF 09F1 09CD 09B2` | row 7 without the ZWJ | `60:0:266:0:0 25:0:807:0:0 237:2:596:0:0 314:4:0:-566:-153 348:4:0:0:0` | no |
| 4 | Odia | `0B1B 0B41` | Chha + u | `853:0:717:0:0 63:0:0:-614:0` | no |
| 5 | Odia | `0B30 0B4D 200D 0B1B` | Ra + H + ZWJ + Chha alone (H9 1 shape) | `46:0:744:0:0 77:0:0:-476:0 3:0:0:0:0 853:3:717:0:0` | no |
| 6 | Odia | `0B1B 0B4D 0B30 0B41` | Chha + H + Ra + u (phala + u) | `853:0:717:0:0 408:0:0:-741:0` | no |
| 7 | Odia | `0B15 0B4D 0B15` | Ka + H + Ka (conjunct) | `251:0:712:0:0` | no |
| 8 | Odia | `0B1B 0B41 0B4D 200D 0B30` | row 10 with a ZWJ before Ra | `853:0:717:0:0 63:0:0:-614:0 77:0:0:-247:0 3:0:0:0:0 46:4:744:0:0` | no |
| 9 | Odia | `0B1B 0B41 0B4D 200C 0B30` | row 10 with a ZWNJ before Ra | `853:0:717:0:0 63:0:0:-614:0 77:0:0:-247:0 3:3:0:0:0 46:4:744:0:0` | no |

**Rule observed for J3:**

- **No context dependence in this font.** Bengali Wa + halant (+ ZWJ) + La gives the same glyphs, offsets and advances on its own, after a space, after a consonant, and after a consonant + e, aa or i (1–7, controls 1–3). Only the cluster numbers shift. A ZWJ between them changes nothing except adding its zero-width glyph (1 against 2).
- **Odia: a halant after a vowel sign ends the syllable.** The halant is drawn after the vowel sign with no circle (9). The next consonant starts a new syllable and combines with nothing before it: Ra takes no phala (10) and Ka + Ka forms no conjunct (12, against control 7). ZWJ or ZWNJ before Ra gives the same (controls 8, 9).
- In row 11, the following Ra + halant + ZWJ makes **no reph**, as on its own (control 5 and H9).

## J4. Single cases that no group explains yet

| # | Font | Input | Output | Circle? |
|---|---|---|---|---|
| 1 | Bengali | `09A4 09CD 09B7 09CD 09AC 09BF` | `40:0:707:0:0 70:0:0:-284:56 364:2:266:0:0 249:2:509:0:0 299:2:0:-471:125 346:2:0:-200:0` | no |
| 2 | Bengali | `09BC 09A4 09CD 09B7 09CD 09AC 09BF` | `6:0:510:0:0 57:0:0:-255:123 40:1:707:0:0 70:1:0:-284:56 364:3:266:0:0 249:3:509:0:0 299:3:0:-471:125 346:3:0:-200:0` | **yes**, glyph position 1 |
| 3 | Bengali | `09A2 0981` | `38:0:547:0:0 10:0:0:-322:0` | no |
| 4 | Bengali | `09AC 09BF 09A2 0981` | `60:0:266:0:0 47:0:596:0:0 38:2:547:0:0 10:2:0:-322:0` | no |
| 5 | Odia | `0B5D 0B4D 0B1C` | `479:0:691:0:0 188:0:0:-468:1` | no |
| 6 | Odia | `0B22 0B3C 0B4D 0B1C` | `479:0:691:0:0 188:0:0:-468:1` | no |
| 7 | Odia | `0B5D 0B4D 0B1C 0B48` | `69:0:534:0:0 857:0:734:0:0 75:0:0:-651:0 57:0:0:-673:-39 188:0:0:-713:-110` | no |
| 8 | Odia | `0B71 0B5D 0B4D 0B1C 0B48` | `54:0:700:0:0 69:1:534:0:0 857:1:734:0:0 75:1:0:-651:0 57:1:0:-673:-39 188:1:0:-713:-110` | no |
| 9 | Odia | `0B16 0B4D 200C 0B71 0B5D 0B4D 0B1C 0B48` | `21:0:742:0:0 77:0:0:-164:0 3:2:0:0:0 54:3:700:0:0 69:4:534:0:0 857:4:734:0:0 75:4:0:-651:0 57:4:0:-673:-39 188:4:0:-713:-110` | no |

- **J4.1** `09A4 09CD 09B7 09CD 09AC 09BF`. **Split after Ta + halant.** Ta (40) + visible halant (−284, +56) in cluster 0. Then, in cluster 2, the i (364 `uni09BF.short03`) **in front of Ssa only**, half Ssa (249 `uni09B709CD.half4`), Ba-phala (299 `baphalabeng.alt4`) and a headline piece (346 `headlinebeng.200`). The second syllable matches control 1 (alone); Ta + H + Ssa has no conjunct in this font (control 2).
  - *Per-character:* 40 `uni09A4` ← 09A4; 70 `uni09CD` ← 09CD; 364 `uni09BF.short03` ← 09BF; 249 `uni09B709CD.half4` ← 09B7; 299 `baphalabeng.alt4` ← 09CD+09AC; 346 `headlinebeng.200` ← 09CD+09AC
- **J4.2** `09BC 09A4 09CD 09B7 09CD 09AC 09BF`. **Circle inserted** at the start for the lone nukta: circle (6) + nukta (−255, +123), the same as a lone nukta on its own (control 4). Everything after it is **identical to row 1**, with clusters shifted by 1.
  - *Per-character:* 6 `uni25CC` ← (inserted dotted circle); 57 `uni09BC` ← 09BC; 40 `uni09A4` ← 09A4; 70 `uni09CD` ← 09CD; 364 `uni09BF.short03` ← 09BF; 249 `uni09B709CD.half4` ← 09B7; 299 `baphalabeng.alt4` ← 09CD+09AC; 346 `headlinebeng.200` ← 09CD+09AC
- **J4.3** `09A2 0981`. Ddha (38) + candrabindu (10, x −322).
  - *Per-character:* 38 `uni09A2` ← 09A2; 10 `uni0981` ← 0981
- **J4.4** `09AC 09BF 09A2 0981`. The i in front of Ba (cluster 0, as in control 5), then Ddha + candrabindu at x −322 in cluster 2, **the same as row 3**.
  - *Per-character:* 60 `uni09BF` ← 09BF; 47 `uni09AC` ← 09AC; 38 `uni09A2` ← 09A2; 10 `uni0981` ← 0981
- **J4.5** `0B5D 0B4D 0B1C`. Rha as 479 `uni0B5D.base.alt` + subjoined Ja (188 `uni0B4D0B1C`, −468, +1). One cluster.
  - *Per-character:* 479 `uni0B5D.base.alt` ← 0B5D; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **J4.6** `0B22 0B3C 0B4D 0B1C`. **Identical output to row 5** (the decomposed Ddha + nukta gives the same `uni0B5D.base.alt`).
  - *Per-character:* 479 `uni0B5D.base.alt` ← 0B22+0B3C; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **J4.7** `0B5D 0B4D 0B1C 0B48`. **The `base.alt` Rha isn't used.** The e-part (69) of the ai goes in front of everything; then Ddha (857 `uni0B22.BRACKET.varAlt01`), the ai's 0B56 part (75 `uni0B56.umbrella`, x −651), the **nukta as its own glyph** (57, −673, −39), and subjoined Ja (−713, −110). Glyph order: the 0B56 part comes **between Ddha and the nukta**. The decomposed spelling + ai gives exactly this (control 13). With e, au or o (controls 8, 10, 11), the `base.alt` Rha stays; with i (control 9), it splits the same way as with ai.
  - *Per-character:* 69 `uni0B47` ← 0B48; 857 `uni0B22.BRACKET.varAlt01` ← 0B5D; 75 `uni0B56.umbrella` ← 0B48; 57 `uni0B3C` ← 0B5D; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **J4.8** `0B71 0B5D 0B4D 0B1C 0B48`. Wa (54) in its own cluster 0, then **the same glyphs as row 7** in cluster 1.
  - *Per-character:* 54 `uni0B71` ← 0B71; 69 `uni0B47` ← 0B48; 857 `uni0B22.BRACKET.varAlt01` ← 0B5D; 75 `uni0B56.umbrella` ← 0B48; 57 `uni0B3C` ← 0B5D; 188 `uni0B4D0B1C` ← 0B4D+0B1C
- **J4.9** `0B16 0B4D 200C 0B71 0B5D 0B4D 0B1C 0B48`. Kha (21) + visible halant (x −164) in cluster 0, ZWNJ (cluster 2), Wa (cluster 3), then **the same glyphs as row 7** in cluster 4.
  - *Per-character:* 21 `uni0B16` ← 0B16; 77 `uni0B4D` ← 0B4D; 3 `space` ← 200C; 54 `uni0B71` ← 0B71; 69 `uni0B47` ← 0B48; 857 `uni0B22.BRACKET.varAlt01` ← 0B5D; 75 `uni0B56.umbrella` ← 0B48; 57 `uni0B3C` ← 0B5D; 188 `uni0B4D0B1C` ← 0B4D+0B1C

**Controls for J4:**

| Control | Font | Input | What it shows | Output | Circle? |
|---|---|---|---|---|---|
| 1 | Bengali | `09B7 09CD 09AC 09BF` | the Ssa H Ba + i syllable alone | `364:0:266:0:0 249:0:509:0:0 299:0:0:-471:125 346:0:0:-200:0` | no |
| 2 | Bengali | `09A4 09CD 09B7` | Ta + H + Ssa | `40:0:707:0:0 70:0:0:-284:56 54:2:626:0:0` | no |
| 3 | Bengali | `09A4 09CD 09B7 09CD 09AC` | row 1 without the i | `40:0:707:0:0 70:0:0:-284:56 249:2:509:0:0 299:2:0:-471:125 346:2:0:-200:0` | no |
| 4 | Bengali | `09BC` | lone nukta | `6:0:510:0:0 57:0:0:-255:123` | **yes**, glyph position 1 |
| 5 | Bengali | `09AC 09BF` | Ba + i alone | `60:0:266:0:0 47:0:596:0:0` | no |
| 6 | Odia | `0B5D 0B48` | Rha + ai, no conjunct | `69:0:534:0:0 884:0:734:0:0 75:0:0:-651:0` | no |
| 7 | Odia | `0B22 0B48` | Ddha + ai | `69:0:534:0:0 857:0:734:0:0 75:0:0:-651:0` | no |
| 8 | Odia | `0B5D 0B4D 0B1C 0B47` | row 5 + e | `69:0:534:0:0 479:0:691:0:0 188:0:0:-468:1` | no |
| 9 | Odia | `0B5D 0B4D 0B1C 0B3F` | row 5 + i | `857:0:734:0:0 60:0:0:-669:0 57:0:0:-673:-39 188:0:0:-713:-110` | no |
| 10 | Odia | `0B5D 0B4D 0B1C 0B4C` | row 5 + au | `69:0:534:0:0 479:0:691:0:0 188:0:0:-468:1 76:0:201:0:0` | no |
| 11 | Odia | `0B5D 0B4D 0B1C 0B4B` | row 5 + o | `69:0:534:0:0 479:0:691:0:0 188:0:0:-468:1 59:0:201:0:0` | no |
| 12 | Odia | `0B5D` | Rha alone | `884:0:734:0:0` | no |
| 13 | Odia | `0B22 0B3C 0B4D 0B1C 0B48` | row 6 (decomposed) + ai | `69:0:534:0:0 857:0:734:0:0 75:0:0:-651:0 57:0:0:-673:-39 188:0:0:-713:-110` | no |

**Rule observed for J4:**

- **Bengali 1–2:** Ta + halant + Ssa has no form in this font (control 2), so the input splits after Ta's visible halant. Ssa + H + Ba + i is a syllable of its own, with the i in front of Ssa only (1, control 1). A lone nukta before it is shaped as a lone nukta on a circle and leaves the rest unchanged (2).
- **Bengali 3–4:** Ddha + candrabindu is the same after Ba + i as on its own.
- **Odia 5–9:** Rha (precomposed or decomposed) + halant + Ja uses `uni0B5D.base.alt` + subjoined Ja (5, 6), and with e, o or au too (controls 8, 10, 11). **With i or ai** (7, control 9), the i or the ai's 0B56 part is ordered **between Ddha and the nukta**. The Rha is then drawn as Ddha (857) + a separate nukta, and the subjoined Ja moves to (−713, −110). What comes before (Wa in 8; Kha + halant + ZWNJ + Wa in 9) changes only the cluster numbers.

## Notes for the Shaper chat

- **J3 and J4:** none of these inputs shaped differently because of the syllable before them in this setup. Each is checked against the same syllable shaped on its own (controls). If your engine gives a context-dependent result here, the difference is on your side, not in the fonts.
- **J4 7:** the change that looks context-dependent comes from the vowel sign, not the context. The i and the ai turn the Odia Rha back into Ddha + nukta, and that happens with no preceding syllable at all.
- **J1:** the font has no Ka + Ddha or Ka + Dda form. That explains H7's split without any nukta rule; the only real nukta effect is Yya's missing ya-phala.

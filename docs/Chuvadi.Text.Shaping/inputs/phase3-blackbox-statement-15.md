# HarfBuzz black-box statement 15: a mark's advance and offset at attachment (Q3, Q4; Text.Shaping phase 3, round 2)

**From:** the Phase B test chat (Bench), 14 December 2026. **For:** the Text.Shaping chat, via the coordinator (D-517). Bench sequence number **15**.
**Answers:** `phase3-blackbox-questions-2.md` (SHA-256 `55e1702037b2b52e464bcf7b48e2927a2861c868e16c0d2c40931675555075ea`, checked).
**Method:** clean-room, behaviour only. Everything comes from shaping, switching features off, reading the fonts' own GPOS/GDEF/hmtx tables, and shaping two **test-only modified copies**: one change each, never shipped. Only the fonts were changed, never the shaper. No implementation's source or internals were read.

## Not answered yet: the Latin rows

**Q3 rows 6, 7, 8 and 10 need `LiPi-Sans-Latin.woff2`, and I don't have it.** It hasn't been attached to any message, and it isn't in `phase2-blackbox.zip`, `phase2-blackbox-4.zip` or `d415-phase3-south-fonts.zip`. Q3 row 9 (the Tamil text shaped as `Latn`) answers the main question in the meantime. Send the font with its SHA-256 and I'll add those four rows.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off), with the listed features also set to off where a row says so; default language; LTR; script as given; **cluster level 0**.
- Fonts (sfnt, each WOFF2 unwrapped keeping its own `head` timestamp): Tamil `f39226a12fdb2e12d094ed0f0e1c54f39b4bad47e7b910ffebea4f94b119ad0e` (from `2938de75…`), Kannada `b97bd0b7925a864d47377c521ef1bb95c37e2731599c8ce5e3e326dc4d3703a9` (from `a0190229…`), Telugu `1c2c419cff50b62a7e0668b2a33490f7a937304361debe7af15315b0939070d6` (from `626f4847…`). Test copies: `taml-anusvara-unclassified` `7945d36fecf30d5177b9b5fbb91d9fb42d3d16182e69e22f97e18226dcbbb671` (GDEF class removed from `anusvaratamil`) and `knda-lookup1-x300` `334c73cf032bceda6b8a336df958c3d492b687589ec7e42d510d224eff52dafc` (GPOS SinglePos lookup 1 also given XPlacement 300).
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units. Per-character lines list each glyph as `glyph-id name ← source characters`.

## Q3. Does attaching a mark zero its advance?

| # | Font | Script | Input | Features off | Output |
|---|---|---|---|---|---|
| 1 | Tamil | `Taml` | `0B95 0B82` | none | `18:0:825:0:0 4:0:0:-589:0` |
| 2 | Tamil | `Taml` | `0B95 0BC0 0B82` | none | `101:0:825:0:0 4:0:352:-589:0` |
| 3 | Tamil | `Taml` | `0B95 0B82` | `dist` | `18:0:825:0:0 4:0:352:-589:0` |
| 4 | Tamil | `Taml` | `0B95 0B82` | `abvm`, `mark` | `18:0:825:0:0 4:0:0:0:0` |
| 5 | Tamil | `Taml` | `25CC 0B82` | none | `243:0:562:0:0 4:0:352:-426:0` |
| 9 | Tamil | `Latn` | `0B95 0B82` | none | `18:0:825:0:0 4:0:0:0:0` |

- *Row 1 per-character (Tamil, `Taml`, off: none):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Row 2 per-character (Tamil, `Taml`, off: none):* 101 `kaiivowelsigntamil` ← 0B95+0BC0; 4 `anusvaratamil` ← 0B82
- *Row 3 per-character (Tamil, `Taml`, off: dist):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Row 4 per-character (Tamil, `Taml`, off: abvm, mark):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Row 5 per-character (Tamil, `Taml`, off: none):* 243 `uni25CC` ← 25CC; 4 `anusvaratamil` ← 0B82
- *Row 9 per-character (Tamil, `Latn`, off: none):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Control 1 per-character (Tamil, `Taml`, off: dist):* 101 `kaiivowelsigntamil` ← 0B95+0BC0; 4 `anusvaratamil` ← 0B82
- *Control 2 per-character (Tamil, `Taml`, off: abvm):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Control 3 per-character (Tamil, `Taml`, off: mark):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Control 4 per-character (Tamil, `Taml`, off: abvm, mark, dist):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Control 5 per-character (Tamil, `Taml`, off: dist):* 243 `uni25CC` ← 25CC; 4 `anusvaratamil` ← 0B82
- *Control 6 per-character (Tamil, `Latn`, off: dist):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Control 7 per-character (Tamil, `Latn`, off: dist, mark, abvm, kern):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Control 8 per-character (Tamil, anusvara unclassified (test copy), `Latn`, off: none):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Control 9 per-character (Tamil, anusvara unclassified (test copy), `Taml`, off: none):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Control 10 per-character (Tamil, anusvara unclassified (test copy), `Taml`, off: dist):* 18 `katamil` ← 0B95; 4 `anusvaratamil` ← 0B82
- *Control 11 per-character (Telugu, `Telu`, off: none):* 23 `katelu` ← 0C15; 778 `candrabindu_095telu.spacing` ← 0C00+0951
- *Control 12 per-character (Telugu, `Telu`, off: abvm, blwm, mark, mkmk):* 23 `katelu` ← 0C15; 778 `candrabindu_095telu.spacing` ← 0C00+0951

**Controls for Q3:**

| Control | Font | Script | Input | Features off | What it shows | Output |
|---|---|---|---|---|---|---|
| 1 | Tamil | `Taml` | `0B95 0BC0 0B82` | `dist` | row 2 with `dist` off | `101:0:825:0:0 4:0:352:-589:0` |
| 2 | Tamil | `Taml` | `0B95 0B82` | `abvm` | `abvm` off only | `18:0:825:0:0 4:0:0:0:0` |
| 3 | Tamil | `Taml` | `0B95 0B82` | `mark` | `mark` off only | `18:0:825:0:0 4:0:0:-589:0` |
| 4 | Tamil | `Taml` | `0B95 0B82` | `abvm`, `mark`, `dist` | no attachment, no `dist` | `18:0:825:0:0 4:0:352:0:0` |
| 5 | Tamil | `Taml` | `25CC 0B82` | `dist` | row 5 with `dist` off | `243:0:562:0:0 4:0:352:-426:0` |
| 6 | Tamil | `Latn` | `0B95 0B82` | `dist` | row 9 with `dist` off | `18:0:825:0:0 4:0:0:0:0` |
| 7 | Tamil | `Latn` | `0B95 0B82` | `dist`, `mark`, `abvm`, `kern` | row 9 with `dist`, `mark`, `abvm`, `kern` off | `18:0:825:0:0 4:0:0:0:0` |
| 8 | Tamil, anusvara unclassified (test copy) | `Latn` | `0B95 0B82` | none | test copy, anusvara GDEF class removed, as Latn | `18:0:825:0:0 4:0:352:0:0` |
| 9 | Tamil, anusvara unclassified (test copy) | `Taml` | `0B95 0B82` | none | the same copy as Taml | `18:0:825:0:0 4:0:0:-589:0` |
| 10 | Tamil, anusvara unclassified (test copy) | `Taml` | `0B95 0B82` | `dist` | the same copy as Taml, `dist` off | `18:0:825:0:0 4:0:352:-589:0` |
| 11 | Telugu | `Telu` | `0C15 0C00 0951` | none | Telugu Ka + candrabindu + U+0951 (the other attached mark with an advance) | `23:0:522:0:0 778:0:1:25:167` |
| 12 | Telugu | `Telu` | `0C15 0C00 0951` | `abvm`, `blwm`, `mark`, `mkmk` | the same, every attachment feature off | `23:0:522:0:0 778:0:1:0:0` |

**What the rows show (Tamil anusvara, glyph 4 `anusvaratamil`: GDEF class 3, hmtx advance 352):**

- **With Indic shaping (`Taml`), attaching doesn't zero the advance.** With `dist` off, Ka + anusvara is attached at −589 **and keeps 352** (3). The same holds on a typed dotted circle (5, at −426) and after Ka + ii (2).
- **The 0 in row 1 comes from the font's `dist` feature.** Tamil GPOS SinglePos lookup 5 (XAdvance −352) is reached through `dist`, in contexts that don't include Ka + ii. That's why row 2 keeps 352 with `dist` on, and why switching `dist` off restores 352 in row 1.
- **With no attachment, `dist` still applies** (4; controls 2, 3). The advance is 0 and the offset 0, and with `dist` off as well it's 352 (control 4). So `dist` takes back the advance whether or not the mark is attached.
- **With the default shaping (`Latn`), the advance is 0 whatever features are off** (9; controls 6, 7). In the test copy where the anusvara **isn't a GDEF mark**, `Latn` keeps 352 (control 8). So under the default shaping, a GDEF mark's advance is set to 0 by its class, not by any lookup. Under `Taml` the same copy behaves like the original (controls 9, 10).
- **The other attached mark with an advance:** Telugu `candrabindu_095telu.spacing` (the ligature of U+0C00 + U+0951) is attached at (25, 167) and keeps its advance of 1 (control 11). With attachment off it's at (0, 0), still advance 1 (control 12).

**GDEF marks with a non-zero advance** (from each font's GDEF and hmtx):

| Font | How many | Mapped from the cmap (advance) | Attached by a MarkToBase or MarkToMark lookup? |
|---|---|---|---|
| Devanagari | 6 | U+1CE3–U+1CE8, the vedic visargas (184–263) | none |
| Gujarati, Bengali, Odia | 0 | — | — |
| Gurmukhi | 1 | U+0A03 visarga (405) | no |
| Malayalam (mlm2 and mlym) | 15 | anusvara, visarga, and the vowel signs U+0D3E–U+0D48 (228–1430), … | none |
| Telugu | 152 | vowel signs U+0C3E, U+0C41–U+0C44, U+0C63 (260–668); the rest are unmapped forms | **one**: `candrabindu_095telu.spacing` (control 11) |
| Kannada | 220 | visarga, vowel signs, length mark, U+0CF3 (305–746); the rest are unmapped forms | none |
| Tamil | 13 | anusvara, vowel signs, au length mark, U+11303 | **one**: `anusvaratamil` (`abvm` lookup 0, `mark` lookup 6) |

**Rule observed for Q3:** under the Indic shaping, a mark keeps its advance when a mark lookup attaches it; only a font lookup such as Tamil's `dist` changes it. Under the default shaping (`Latn`), a GDEF-class mark's advance is set to 0 regardless of lookups. So **R-TS-0103's reading is confirmed**, for the Tamil font; the Latin font check is still to come.

## Q4. An offset given before the attachment

| # | Font | Script | Input | Features off | Output |
|---|---|---|---|---|---|
| 1 | Kannada | `Knda` | `0CA5 0CBC` | none | `39:0:765:0:0 58:0:0:-104:0` |
| 2 | Kannada | `Knda` | `0CA5 0CBC` | `abvm` | `39:0:765:0:0 58:0:0:0:-98` |
| 3 | Kannada | `Knda` | `0CA2 0CBC` | none | `36:0:768:0:0 58:0:0:-107:0` |
| 4 | Kannada | `Knda` | `0C9D 0CCD 0CA5 0CBC` | none | `222:0:1691:0:0 39:0:765:0:0 58:0:0:-104:0` |
| 5 | Kannada | `Knda` | `0CA5 0CBC 0CC1` | none | `39:0:765:0:0 58:0:0:-104:0 63:0:364:0:0` |
| 6 | Kannada | `Knda` | `25CC 0CBC` | none | `655:0:561:0:0 58:0:0:0:0` |

- *Row 1 per-character (Kannada, `Knda`, off: none):* 39 `thaknda` ← 0CA5; 58 `nuktaknda` ← 0CBC
- *Row 2 per-character (Kannada, `Knda`, off: abvm):* 39 `thaknda` ← 0CA5; 58 `nuktaknda` ← 0CBC
- *Row 3 per-character (Kannada, `Knda`, off: none):* 36 `ddhaknda` ← 0CA2; 58 `nuktaknda` ← 0CBC
- *Row 4 per-character (Kannada, `Knda`, off: none):* 222 `jhaviramaknda` ← 0C9D; 39 `thaknda` ← 0CCD+0CA5; 58 `nuktaknda` ← 0CBC
- *Row 5 per-character (Kannada, `Knda`, off: none):* 39 `thaknda` ← 0CA5; 58 `nuktaknda` ← 0CBC; 63 `uvowelsignknda` ← 0CC1
- *Row 6 per-character (Kannada, `Knda`, off: none):* 655 `uni25CC` ← 25CC; 58 `nuktaknda` ← 0CBC
- *Control 1 per-character (Kannada, `Knda`, off: dist):* 39 `thaknda` ← 0CA5; 58 `nuktaknda` ← 0CBC
- *Control 2 per-character (Kannada, `Knda`, off: abvm, dist):* 39 `thaknda` ← 0CA5; 58 `nuktaknda` ← 0CBC
- *Control 3 per-character (Kannada, `Knda`, off: abvm, mark):* 39 `thaknda` ← 0CA5; 58 `nuktaknda` ← 0CBC
- *Control 4 per-character (Kannada, `Knda`, off: abvm):* 36 `ddhaknda` ← 0CA2; 58 `nuktaknda` ← 0CBC
- *Control 5 per-character (Kannada, `Knda`, off: abvm):* 222 `jhaviramaknda` ← 0C9D; 39 `thaknda` ← 0CCD+0CA5; 58 `nuktaknda` ← 0CBC
- *Control 6 per-character (Kannada, `Knda`, off: abvm):* 39 `thaknda` ← 0CA5; 58 `nuktaknda` ← 0CBC; 63 `uvowelsignknda` ← 0CC1
- *Control 7 per-character (Kannada, `Knda`, off: abvm):* 655 `uni25CC` ← 25CC; 58 `nuktaknda` ← 0CBC
- *Control 8 per-character (Kannada, lookup 1 + XPlacement 300 (test copy), `Knda`, off: none):* 39 `thaknda` ← 0CA5; 58 `nuktaknda` ← 0CBC
- *Control 9 per-character (Kannada, lookup 1 + XPlacement 300 (test copy), `Knda`, off: abvm):* 39 `thaknda` ← 0CA5; 58 `nuktaknda` ← 0CBC
- *Control 10 per-character (Kannada, lookup 1 + XPlacement 300 (test copy), `Knda`, off: abvm, mark):* 39 `thaknda` ← 0CA5; 58 `nuktaknda` ← 0CBC

**Controls for Q4:**

| Control | Font | Script | Input | Features off | What it shows | Output |
|---|---|---|---|---|---|---|
| 1 | Kannada | `Knda` | `0CA5 0CBC` | `dist` | `dist` off | `39:0:765:0:0 58:0:0:-104:0` |
| 2 | Kannada | `Knda` | `0CA5 0CBC` | `abvm`, `dist` | `abvm` and `dist` off | `39:0:765:0:0 58:0:0:0:0` |
| 3 | Kannada | `Knda` | `0CA5 0CBC` | `abvm`, `mark` | `abvm` and `mark` off | `39:0:765:0:0 58:0:0:0:-98` |
| 4 | Kannada | `Knda` | `0CA2 0CBC` | `abvm` | row 3, `abvm` off | `36:0:768:0:0 58:0:0:0:-98` |
| 5 | Kannada | `Knda` | `0C9D 0CCD 0CA5 0CBC` | `abvm` | row 4, `abvm` off | `222:0:1691:0:0 39:0:765:0:0 58:0:0:0:-98` |
| 6 | Kannada | `Knda` | `0CA5 0CBC 0CC1` | `abvm` | row 5, `abvm` off | `39:0:765:0:0 58:0:0:0:-98 63:0:364:0:0` |
| 7 | Kannada | `Knda` | `25CC 0CBC` | `abvm` | row 6, `abvm` off | `655:0:561:0:0 58:0:0:0:0` |
| 8 | Kannada, lookup 1 + XPlacement 300 (test copy) | `Knda` | `0CA5 0CBC` | none | test copy: lookup 1 also moves x +300 | `39:0:765:0:0 58:0:0:-104:0` |
| 9 | Kannada, lookup 1 + XPlacement 300 (test copy) | `Knda` | `0CA5 0CBC` | `abvm` | the same copy, `abvm` off | `39:0:765:0:0 58:0:0:300:-98` |
| 10 | Kannada, lookup 1 + XPlacement 300 (test copy) | `Knda` | `0CA5 0CBC` | `abvm`, `mark` | the same copy, `abvm` and `mark` off | `39:0:765:0:0 58:0:0:300:-98` |

**What the rows show (Kannada nukta, glyph 58 `nuktaknda`):**

- **The −98 isn't from `abvm`.** It comes from **`dist`**: chained-context lookup 6 (feature `dist`, backtrack of 30 base glyphs) calls **SinglePos lookup 1** (YPlacement −98) on the nukta. With `abvm` off it's at (0, −98) (2); with `dist` off too it's at (0, 0) (control 2).
- **In lookup order, `dist` 6 comes before the attaching lookups**, `abvm` 7 and `mark` 8 (both MarkToBase). After them the nukta is at the anchor position, (−104, 0), with nothing left of the −98 (1, 3–5; control 1).
- **The attachment replaces x as well as y.** In the test copy where lookup 1 also moves x by +300, the attached result is still (−104, 0) (control 8). With attachment off it's (300, −98) (controls 9, 10).
- On a typed dotted circle the nukta stays at (0, 0) (6; control 7): neither `dist` nor the attachment applies there.

**Other pack fonts with a placement lookup on a mark before the lookup that attaches it** (lookup order, from GPOS):

| Font | Placement lookup(s) before the attachment | Marks |
|---|---|---|
| Devanagari, OldTags | `kern` chained lookup 9 → SinglePos 10 | Latin combining marks U+0302, U+0306, U+0308, U+030C, … |
| Gujarati | SinglePos 0–2 (reached from contexts); `kern` chained 4 → SinglePos 5 | u, uu, vocalic r; Latin combining marks |
| Gurmukhi | `dist` chained 3 → SinglePos 4/5 (and 0, 1) | bindi, ee, au, oo + bindi, U+0951/U+0952, … |
| Bengali | `abvm` chained 36–212 → SinglePos 37–213; `blwm` chained 229–233 → SinglePos 230–235; `dist` PairPos 1 | vedic signs, the hasanta, small candrabindu, … |
| Malayalam (both fonts) | SinglePos 0–2 (reached from contexts) | virama, candrabindu, U+0D00, U+0951/U+0952 |
| Tamil | SinglePos 5 (`dist`, XAdvance −352) | anusvara |
| Telugu | `dist` chained 33 → SinglePos 21; `dist` PairPos 24 | 21 subscript forms, `barasubscripttelu` |
| Kannada | `dist` chained 6 → SinglePos 0/1 | nukta, candrabindu, U+0951/U+0952, U+1CDA, … |
| Odia | none | — |

**Rule observed for Q4:** a mark attachment sets the mark's offset from the anchors and **replaces any earlier placement, x and y**. **R-TS-0104's reading is confirmed**, with one correction: the earlier placement in the Kannada case comes from `dist`, not `abvm`.

## Notes for the Shaping chat

- **R-TS-0103:** confirmed for Indic and default shaping using the Tamil font: attachment keeps the advance under Indic shaping, and default shaping zeroes GDEF marks' advances. The Latin-font rows are still to do.
- **R-TS-0104:** confirmed: the attachment replaces x and y. The −98 is `dist` (lookup 6 → SinglePos 1), not `abvm`.
- These rows go into the regression pack as statement S15, including the two test copies.

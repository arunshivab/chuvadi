# HarfBuzz black-box statement 19: is a script declared in only one of GSUB and GPOS 'declared'? (Text.Shaping phase 3, follow-up to statement 18)

**From:** the Phase B test chat (Bench), 22 December 2026. **For:** the Text.Shaping chat, via the coordinator (D-624). Bench sequence number **19**.
**Question (D-624):** does a script declared in GSUB only, or in GPOS only, count as declared? That is, does a GDEF mark keep its advance under an Indic script when only one of the two tables names the script?
**Method:** clean-room, behaviour only. I shaped six **test-only modified copies** of the Latin font, each adding one script to one table and changing nothing else, never shipped. Controls use the unmodified font and both-table copies. Only the fonts were changed, never the shaper. No implementation's source or internals were read.

## Answer

- **GSUB only: counts as declared.** The mark keeps its **495** advance under `tml2`, `taml` and `dev2`, attached or not (rows 1, 2, 5, 6, 9, 10). That's the same as declaring the script in both tables (controls 5–8).
- **GPOS only: doesn't count.** The advance goes to **0**, exactly as when no table names the script (rows 3, 4, 7, 8, 11, 12; controls 1–4).
- **Attachment is unaffected.** In every case the mark attaches at (−803, 0) with `mark` on and sits at (0, 0) with `mark` off. That's the same offset as under `Latn` (statement 18 row 6), whichever table names the script.
- **The rule:** for whether a GDEF mark keeps its advance under an Indic script, what matters is **whether GSUB declares the script's Indic tag**, new or old (`tml2`/`taml`, `dev2`). GPOS's script list makes no difference.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off), with `mark` also off where a row says so; default language; LTR; script as given; **cluster level 0**.
- Base font: `LiPi-Sans-Latin.woff2` `7efa337627066d147cc2e1cb5b114245245145ab7752d04b8356cb28470963d3`, unwrapped keeping its `head` timestamp to sfnt `0c26a617c9a0546f08c759a2750323695c9cfa12fa72e37fd1e8934d9c2e4d95`. GSUB scripts `DFLT, latn`; GPOS scripts `DFLT, cyrl, grek, latn`. Glyph 1775 `dotbelow` (U+0323): `hmtx` advance 495, GDEF class 3. Glyph 993 `x`: advance 1118, base.
- Test copies (built by the regression pack's recipes; each copies the `latn` script record under the new tag, into the table(s) named):
  - `latn-tml2-gsub-only` `9b931468f284c1165d64e6501b3b35e217ac0b0490dbd153b221cdd0f57175c2`: script tml2 added to GSUB only, copying latn.
  - `latn-tml2-gpos-only` `fbb9446b6834f568182bcda1979a3e04a16e8d3798718f678c9ac3be518f5d2e`: script tml2 added to GPOS only, copying latn.
  - `latn-taml-gsub-only` `b810f89939090cdbd9d697b1a4d1d68d92b8cae4fb2540e435ea1354f554655c`: script taml added to GSUB only, copying latn.
  - `latn-taml-gpos-only` `0e8d94c9caab777fa8c28836cea2bc9915281cbdb5532e10c3e153bd7d44c9f0`: script taml added to GPOS only, copying latn.
  - `latn-dev2-gsub-only` `89a936e1b4da73a96fd132d7bd6f01473082df7991366610ab1c87f79db2e6fb`: script dev2 added to GSUB only, copying latn.
  - `latn-dev2-gpos-only` `69730180deb7fdfe3e17ff83e0b2d217e3d67b948357610cb302c21b689eda5f`: script dev2 added to GPOS only, copying latn.
  - `latn-tml2-as-latn` `d2f3a4e9787b7aa7d7fc4b5dfb5a80b2aa07b4d14bf91f2d99f147534a8e451b`: script tml2 added to GSUB/GPOS, copying latn.
  - `latn-taml-as-latn` `259886d895cedc89032ca53bef6030d3ee83e40cd4e4af43d185cbe887c2eef0`: script taml added to GSUB/GPOS, copying latn.
  - `latn-dev2-as-latn` `2f64509c6dc058d69589cb991b46fdcbb152e71f4b1a004eb92bf904a8acdac3`: script dev2 added to GSUB/GPOS, copying latn.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units. Per-character lines list each glyph as `glyph-id name ← source character`.

## Rows: x + U+0323 on the one-table copies

| # | Font | Script | Input | Features off | Output |
|---|---|---|---|---|---|
| 1 | Latin, test copy `latn-tml2-gsub-only` | `Taml` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 2 | Latin, test copy `latn-tml2-gsub-only` | `Taml` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 3 | Latin, test copy `latn-tml2-gpos-only` | `Taml` | `0078 0323` | none | `993:0:1118:0:0 1775:0:0:-803:0` |
| 4 | Latin, test copy `latn-tml2-gpos-only` | `Taml` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:0:0:0` |
| 5 | Latin, test copy `latn-taml-gsub-only` | `Taml` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 6 | Latin, test copy `latn-taml-gsub-only` | `Taml` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 7 | Latin, test copy `latn-taml-gpos-only` | `Taml` | `0078 0323` | none | `993:0:1118:0:0 1775:0:0:-803:0` |
| 8 | Latin, test copy `latn-taml-gpos-only` | `Taml` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:0:0:0` |
| 9 | Latin, test copy `latn-dev2-gsub-only` | `Deva` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 10 | Latin, test copy `latn-dev2-gsub-only` | `Deva` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 11 | Latin, test copy `latn-dev2-gpos-only` | `Deva` | `0078 0323` | none | `993:0:1118:0:0 1775:0:0:-803:0` |
| 12 | Latin, test copy `latn-dev2-gpos-only` | `Deva` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:0:0:0` |

- *Row 1 per-character (Latin, test copy `latn-tml2-gsub-only`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 2 per-character (Latin, test copy `latn-tml2-gsub-only`, `Taml`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 3 per-character (Latin, test copy `latn-tml2-gpos-only`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 4 per-character (Latin, test copy `latn-tml2-gpos-only`, `Taml`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 5 per-character (Latin, test copy `latn-taml-gsub-only`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 6 per-character (Latin, test copy `latn-taml-gsub-only`, `Taml`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 7 per-character (Latin, test copy `latn-taml-gpos-only`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 8 per-character (Latin, test copy `latn-taml-gpos-only`, `Taml`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 9 per-character (Latin, test copy `latn-dev2-gsub-only`, `Deva`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 10 per-character (Latin, test copy `latn-dev2-gsub-only`, `Deva`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 11 per-character (Latin, test copy `latn-dev2-gpos-only`, `Deva`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 12 per-character (Latin, test copy `latn-dev2-gpos-only`, `Deva`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 1 per-character (Latin, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 2 per-character (Latin, `Taml`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 3 per-character (Latin, `Deva`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 4 per-character (Latin, `Deva`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 5 per-character (Latin, test copy `latn-tml2-as-latn`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 6 per-character (Latin, test copy `latn-taml-as-latn`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 7 per-character (Latin, test copy `latn-dev2-as-latn`, `Deva`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 8 per-character (Latin, test copy `latn-dev2-as-latn`, `Deva`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323

**Controls:**

| Control | Font | Script | Input | Features off | What it shows | Output |
|---|---|---|---|---|---|---|
| 1 | Latin | `Taml` | `0078 0323` | none | unmodified font, `Taml` (statement 18 row 10) | `993:0:1118:0:0 1775:0:0:-803:0` |
| 2 | Latin | `Taml` | `0078 0323` | `mark` | unmodified font, `Taml`, `mark` off (statement 18 control 3) | `993:0:1118:0:0 1775:0:0:0:0` |
| 3 | Latin | `Deva` | `0078 0323` | none | unmodified font, `Deva` (statement 18 control 5) | `993:0:1118:0:0 1775:0:0:-803:0` |
| 4 | Latin | `Deva` | `0078 0323` | `mark` | unmodified font, `Deva`, `mark` off | `993:0:1118:0:0 1775:0:0:0:0` |
| 5 | Latin, test copy `latn-tml2-as-latn` | `Taml` | `0078 0323` | none | `tml2` in both tables (statement 18 control 17) | `993:0:1118:0:0 1775:0:495:-803:0` |
| 6 | Latin, test copy `latn-taml-as-latn` | `Taml` | `0078 0323` | none | `taml` in both tables (statement 18 control 20) | `993:0:1118:0:0 1775:0:495:-803:0` |
| 7 | Latin, test copy `latn-dev2-as-latn` | `Deva` | `0078 0323` | none | `dev2` in both tables, `Deva` | `993:0:1118:0:0 1775:0:495:-803:0` |
| 8 | Latin, test copy `latn-dev2-as-latn` | `Deva` | `0078 0323` | `mark` | `dev2` in both tables, `Deva`, `mark` off | `993:0:1118:0:0 1775:0:495:0:0` |

## Not tested

- A font with the new tag in one table and the old tag in the other (for example `tml2` in GSUB, `taml` in GPOS). The Tamil font has GSUB `tml2` and GPOS `taml` + `tml2`, which counts under either reading.
- A script whose GSUB record has no features, or only a `DefaultLangSys`. Each copy here copies the full `latn` record.

## Notes for the Shaping chat

- **R-TS-0103's condition:** the mark keeps its advance when GSUB's script list has the script's Indic tag (old or new). Look in GSUB only; GPOS alone doesn't qualify the font.
- These rows go into the regression pack as statement S19.

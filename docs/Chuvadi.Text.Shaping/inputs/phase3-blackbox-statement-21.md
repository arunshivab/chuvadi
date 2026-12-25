# HarfBuzz black-box statement 21: a GSUB script record with no default language system, and the buffer language (Text.Shaping phase 3, follow-up to statement 20)

**From:** the Phase B test chat (Bench), 22 December 2026. **For:** the Text.Shaping chat, via the coordinator (D-647). Bench sequence number **21**.
**Questions (D-647):** the two gaps statement 20 named.
- (A) a GSUB script record with **no default language system**, only a named one, shaped with the default language;
- (B) the same fonts shaped with a language the record **names**, and with one it **doesn't**.

The probe is the same as in statements 18–20: does the GDEF mark `dotbelow` keep its 495 advance?

**Method:** clean-room, behaviour only. I shaped four new **test-only modified copies** of the Latin font, never shipped, plus two from statements 18 and 20. Only the fonts were changed, never the shaper. No implementation's source or internals were read.

## Answer

- **(A) No default language system: still counts.** The tag can be `tml2` or `taml` (or `dev2` for Devanagari). Its only language system, `TAM ` (or `HIN `), can be full (38 features) or empty. Either way the mark keeps **495** with the default language (rows 1, 2, 7, 8, 13, 14, 19, 20).
- **(B) The language changes nothing.** With the named language (`ta` → `TAM `, `hi` → `HIN `), with an unnamed one (`en` → `ENG `), and with `ta` on the Devanagari copy, every copy still keeps **495** (rows 3–6, 9–12, 15–18, 21–26). Records with only a default language system behave the same way with any language (controls 4–8).
- **A language can't stand in for a missing tag.** On the unmodified font (no Indic tag in GSUB), `ta` and `en` give **0**, the same as the default language (controls 1–3). As `Latn` it's 0 too (control 9).
- **Attachment is unaffected everywhere:** (−803, 0) with `mark` on, (0, 0) with `mark` off.
- **The rule, with statements 18–20:** whether a GDEF mark keeps its advance under an Indic script depends only on **whether GSUB's script list has the script's Indic tag** (new or old). It doesn't depend on that record's default language system, its named language systems, their features, or the buffer's language.

**Limit of these rows:** `x` + U+0323 doesn't change under any of `latn`'s substitutions. So the rows show the mark's advance and offset only. They don't show which language system's features were applied: a full `TAM ` and an empty `TAM ` give identical output (rows 1–6 against 7–12).

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off), with `mark` also off where a row says so; LTR; script as given; **cluster level 0**.
- **Language:** the default, unless a row gives a BCP 47 tag, which is set on the buffer. These are the tags HarfBuzz's own `ot_tag_to_language` returns for `TAM `, `HIN ` and `ENG `: `ta`, `hi` and `en`.
- Base font: `LiPi-Sans-Latin.woff2` `7efa337627066d147cc2e1cb5b114245245145ab7752d04b8356cb28470963d3`, unwrapped keeping its `head` timestamp to sfnt `0c26a617c9a0546f08c759a2750323695c9cfa12fa72e37fd1e8934d9c2e4d95`. GSUB scripts `DFLT, latn` (38 features each, no language systems); GPOS scripts `DFLT, cyrl, grek, latn`. Glyph 1775 `dotbelow` (U+0323): `hmtx` 495, GDEF class 3.
- Test copies (built by the regression pack's recipes). For each of the four new copies, HarfBuzz's own language-tag query on the new GSUB script record returns exactly the one tag named. GPOS is untouched in all of them.
  - `latn-tml2-gsub-tam-only` `74a1cf9731be16c37eeadd6bb8308bf4e8ac39bc73791d68676912e92b8c95e3`: script tml2 added to GSUB with no DefaultLangSys and one LangSys TAM copying latn's default.
  - `latn-tml2-gsub-tam-only-empty` `4eb7c6e721d47d2d231799049f2e57f88decf0d7ad861598dd4ba9476e0c2b63`: script tml2 added to GSUB with no DefaultLangSys and one LangSys TAM with no features.
  - `latn-taml-gsub-tam-only` `a913e35100cdb55144a144338794241722a1b0f5976241c48a969af5d176aa0e`: script taml added to GSUB with no DefaultLangSys and one LangSys TAM copying latn's default.
  - `latn-dev2-gsub-hin-only` `b636e98002f590e77bb0220f94fbe2ec8c6c58d0c04f9d18a4981d7037d8de63`: script dev2 added to GSUB with no DefaultLangSys and one LangSys HIN copying latn's default.
  - `latn-tml2-as-latn` `d2f3a4e9787b7aa7d7fc4b5dfb5a80b2aa07b4d14bf91f2d99f147534a8e451b`: script tml2 added to GSUB/GPOS, copying latn.
  - `latn-tml2-gsub-empty` `bd6d536d14be2384255047dda39c611eb0d7c4345667716839bf51e03464182c`: script tml2 added to GSUB with an empty DefaultLangSys (no features), nothing in GPOS.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units. Per-character lines list each glyph as `glyph-id name ← source character`.

## Rows: x + U+0323

| # | Font | Script | Language | Input | Features off | Output |
|---|---|---|---|---|---|---|
| 1 | Latin, test copy `latn-tml2-gsub-tam-only` | `Taml` | default | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 2 | Latin, test copy `latn-tml2-gsub-tam-only` | `Taml` | default | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 3 | Latin, test copy `latn-tml2-gsub-tam-only` | `Taml` | `ta` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 4 | Latin, test copy `latn-tml2-gsub-tam-only` | `Taml` | `ta` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 5 | Latin, test copy `latn-tml2-gsub-tam-only` | `Taml` | `en` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 6 | Latin, test copy `latn-tml2-gsub-tam-only` | `Taml` | `en` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 7 | Latin, test copy `latn-tml2-gsub-tam-only-empty` | `Taml` | default | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 8 | Latin, test copy `latn-tml2-gsub-tam-only-empty` | `Taml` | default | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 9 | Latin, test copy `latn-tml2-gsub-tam-only-empty` | `Taml` | `ta` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 10 | Latin, test copy `latn-tml2-gsub-tam-only-empty` | `Taml` | `ta` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 11 | Latin, test copy `latn-tml2-gsub-tam-only-empty` | `Taml` | `en` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 12 | Latin, test copy `latn-tml2-gsub-tam-only-empty` | `Taml` | `en` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 13 | Latin, test copy `latn-taml-gsub-tam-only` | `Taml` | default | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 14 | Latin, test copy `latn-taml-gsub-tam-only` | `Taml` | default | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 15 | Latin, test copy `latn-taml-gsub-tam-only` | `Taml` | `ta` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 16 | Latin, test copy `latn-taml-gsub-tam-only` | `Taml` | `ta` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 17 | Latin, test copy `latn-taml-gsub-tam-only` | `Taml` | `en` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 18 | Latin, test copy `latn-taml-gsub-tam-only` | `Taml` | `en` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 19 | Latin, test copy `latn-dev2-gsub-hin-only` | `Deva` | default | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 20 | Latin, test copy `latn-dev2-gsub-hin-only` | `Deva` | default | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 21 | Latin, test copy `latn-dev2-gsub-hin-only` | `Deva` | `hi` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 22 | Latin, test copy `latn-dev2-gsub-hin-only` | `Deva` | `hi` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 23 | Latin, test copy `latn-dev2-gsub-hin-only` | `Deva` | `en` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 24 | Latin, test copy `latn-dev2-gsub-hin-only` | `Deva` | `en` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| 25 | Latin, test copy `latn-dev2-gsub-hin-only` | `Deva` | `ta` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| 26 | Latin, test copy `latn-dev2-gsub-hin-only` | `Deva` | `ta` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |

- *Row 1 per-character (Latin, test copy `latn-tml2-gsub-tam-only`, `Taml`, language default, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 2 per-character (Latin, test copy `latn-tml2-gsub-tam-only`, `Taml`, language default, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 3 per-character (Latin, test copy `latn-tml2-gsub-tam-only`, `Taml`, language `ta`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 4 per-character (Latin, test copy `latn-tml2-gsub-tam-only`, `Taml`, language `ta`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 5 per-character (Latin, test copy `latn-tml2-gsub-tam-only`, `Taml`, language `en`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 6 per-character (Latin, test copy `latn-tml2-gsub-tam-only`, `Taml`, language `en`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 7 per-character (Latin, test copy `latn-tml2-gsub-tam-only-empty`, `Taml`, language default, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 8 per-character (Latin, test copy `latn-tml2-gsub-tam-only-empty`, `Taml`, language default, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 9 per-character (Latin, test copy `latn-tml2-gsub-tam-only-empty`, `Taml`, language `ta`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 10 per-character (Latin, test copy `latn-tml2-gsub-tam-only-empty`, `Taml`, language `ta`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 11 per-character (Latin, test copy `latn-tml2-gsub-tam-only-empty`, `Taml`, language `en`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 12 per-character (Latin, test copy `latn-tml2-gsub-tam-only-empty`, `Taml`, language `en`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 13 per-character (Latin, test copy `latn-taml-gsub-tam-only`, `Taml`, language default, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 14 per-character (Latin, test copy `latn-taml-gsub-tam-only`, `Taml`, language default, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 15 per-character (Latin, test copy `latn-taml-gsub-tam-only`, `Taml`, language `ta`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 16 per-character (Latin, test copy `latn-taml-gsub-tam-only`, `Taml`, language `ta`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 17 per-character (Latin, test copy `latn-taml-gsub-tam-only`, `Taml`, language `en`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 18 per-character (Latin, test copy `latn-taml-gsub-tam-only`, `Taml`, language `en`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 19 per-character (Latin, test copy `latn-dev2-gsub-hin-only`, `Deva`, language default, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 20 per-character (Latin, test copy `latn-dev2-gsub-hin-only`, `Deva`, language default, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 21 per-character (Latin, test copy `latn-dev2-gsub-hin-only`, `Deva`, language `hi`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 22 per-character (Latin, test copy `latn-dev2-gsub-hin-only`, `Deva`, language `hi`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 23 per-character (Latin, test copy `latn-dev2-gsub-hin-only`, `Deva`, language `en`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 24 per-character (Latin, test copy `latn-dev2-gsub-hin-only`, `Deva`, language `en`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 25 per-character (Latin, test copy `latn-dev2-gsub-hin-only`, `Deva`, language `ta`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row 26 per-character (Latin, test copy `latn-dev2-gsub-hin-only`, `Deva`, language `ta`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 1 per-character (Latin, `Taml`, language default, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 2 per-character (Latin, `Taml`, language `ta`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 3 per-character (Latin, `Taml`, language `en`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 4 per-character (Latin, test copy `latn-tml2-as-latn`, `Taml`, language default, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 5 per-character (Latin, test copy `latn-tml2-as-latn`, `Taml`, language `ta`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 6 per-character (Latin, test copy `latn-tml2-as-latn`, `Taml`, language `en`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 7 per-character (Latin, test copy `latn-tml2-gsub-empty`, `Taml`, language default, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 8 per-character (Latin, test copy `latn-tml2-gsub-empty`, `Taml`, language `ta`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 9 per-character (Latin, `Latn`, language `ta`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323

## Controls

| Control | Font | Script | Language | Input | Features off | What it shows | Output |
|---|---|---|---|---|---|---|---|
| 1 | Latin | `Taml` | default | `0078 0323` | none | unmodified font, default language (statement 18 row 10) | `993:0:1118:0:0 1775:0:0:-803:0` |
| 2 | Latin | `Taml` | `ta` | `0078 0323` | none | unmodified font, `ta` | `993:0:1118:0:0 1775:0:0:-803:0` |
| 3 | Latin | `Taml` | `en` | `0078 0323` | none | unmodified font, `en` | `993:0:1118:0:0 1775:0:0:-803:0` |
| 4 | Latin, test copy `latn-tml2-as-latn` | `Taml` | default | `0078 0323` | none | `tml2` with a full DefaultLangSys, default language (statement 18 control 17) | `993:0:1118:0:0 1775:0:495:-803:0` |
| 5 | Latin, test copy `latn-tml2-as-latn` | `Taml` | `ta` | `0078 0323` | none | the same, `ta` (not named; the record has only a DefaultLangSys) | `993:0:1118:0:0 1775:0:495:-803:0` |
| 6 | Latin, test copy `latn-tml2-as-latn` | `Taml` | `en` | `0078 0323` | none | the same, `en` | `993:0:1118:0:0 1775:0:495:-803:0` |
| 7 | Latin, test copy `latn-tml2-gsub-empty` | `Taml` | default | `0078 0323` | none | `tml2` with an empty DefaultLangSys, default language (statement 20 B1) | `993:0:1118:0:0 1775:0:495:-803:0` |
| 8 | Latin, test copy `latn-tml2-gsub-empty` | `Taml` | `ta` | `0078 0323` | none | the same, `ta` | `993:0:1118:0:0 1775:0:495:-803:0` |
| 9 | Latin | `Latn` | `ta` | `0078 0323` | none | unmodified font as `Latn` with `ta` (statement 18 row 6 with a language) | `993:0:1118:0:0 1775:0:0:-803:0` |

## Notes for the Shaping chat

- **R-TS-0103's condition needs nothing more:** check GSUB's script list for the Indic tag. Don't look at the record's language systems, and don't make it depend on the buffer's language.
- These rows go into the regression pack as statement S21; they carry a new `language` field, which the pack's runner now sets on the buffer.

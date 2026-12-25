# HarfBuzz black-box statement 20: mixed old/new tags, an empty GSUB script record, and a different Indic script in GPOS (Text.Shaping phase 3, follow-up to statement 19)

**From:** the Phase B test chat (Bench), 22 December 2026. **For:** the Text.Shaping chat, via the coordinator (D-636). Bench sequence number **20**.
**Questions (D-636):** the two gaps statement 19 named, plus one more:
- (A) the new tag in one table and the old tag in the other, both ways round;
- (B) a script whose GSUB record has no features;
- (C) GSUB naming the script while GPOS names a different Indic script.

The probe is the same as in statements 18 and 19: does the GDEF mark `dotbelow` keep its 495 advance?

**Method:** clean-room, behaviour only. I shaped nine new **test-only modified copies** of the Latin font, never shipped; each adds script records and changes nothing else. Only the fonts were changed, never the shaper. No implementation's source or internals were read.

## Answer

- **(A) Mixed tags: count as declared, both ways round.** GSUB `tml2` + GPOS `taml`, and GSUB `taml` + GPOS `tml2`, both keep **495** under `Taml` (A1–A4). The same holds for `dev2`/`deva` under `Deva` (A5–A8). That's what GSUB's tag alone gives (control 5; statement 19). The GPOS tag doesn't change it.
- **(B) A GSUB record with no features: still counts.** A `tml2` or `taml` record whose `DefaultLangSys` has no features keeps **495**, with nothing in GPOS (B1, B2, B5, B6) and with a full GPOS `tml2` (B3, B4). **Having the tag in GSUB's script list is enough**; the record doesn't need to hold any features.
- **(C) A different Indic script in GPOS: GSUB alone decides.** On a copy with GSUB `tml2` and GPOS `dev2`:
  - `Taml` keeps **495** (C1, C2): GSUB names Tamil;
  - `Deva` gives **0** (C3, C4), the same as with no Devanagari tag at all (control 2). GPOS's `dev2` doesn't count, as in statement 19.
- **Attachment is unaffected everywhere:** (−803, 0) with `mark` on, (0, 0) with `mark` off. Only the advance changes.
- **The rule, with statements 18 and 19:** a GDEF mark keeps its advance under an Indic script when **GSUB's script list contains that script's Indic tag, new or old**. The record may have no features. Nothing in GPOS changes this.

## Setup

- HarfBuzz **15.0.0** through **uharfbuzz 0.57.0**; the D-68 features (`ccmp, locl, calt, liga, kern, mark, mkmk` on, `cpsp` off), with `mark` also off where a row says so; default language; LTR; script as given; **cluster level 0**.
- Base font: `LiPi-Sans-Latin.woff2` `7efa337627066d147cc2e1cb5b114245245145ab7752d04b8356cb28470963d3`, unwrapped keeping its `head` timestamp to sfnt `0c26a617c9a0546f08c759a2750323695c9cfa12fa72e37fd1e8934d9c2e4d95`. GSUB scripts `DFLT, latn` (38 features each); GPOS scripts `DFLT, cyrl, grek, latn`. Glyph 1775 `dotbelow` (U+0323): `hmtx` 495, GDEF class 3. Glyph 993 `x`: advance 1118, base.
- Test copies, built by the regression pack's recipes. "Copying `latn`" means the new record is a copy of `latn`'s full record. "No features" means a record with a `DefaultLangSys` of zero features and no required feature, and no other language systems.
  - `latn-gsub-tml2-gpos-taml` `ec5823a93a3c74309d24b23ff7678b4278ce4121b3d65ec70e3cbd557798c6e0`: script tml2 added to GSUB and taml to GPOS, both copying latn.
  - `latn-gsub-taml-gpos-tml2` `59356a42f3dac362a28dcc8c63d1ecc4bc8df3b3579001f97bf0cba0430b7ea7`: script taml added to GSUB and tml2 to GPOS, both copying latn.
  - `latn-gsub-dev2-gpos-deva` `bdf382dd9427fdc79f453450457b39f35309a470ff9cc2e2faf3f690bfb67e60`: script dev2 added to GSUB and deva to GPOS, both copying latn.
  - `latn-gsub-deva-gpos-dev2` `5c880cd75cb6a1505b4a09a6cd9816257ae856f460f4b979a19fe67ee484e24a`: script deva added to GSUB and dev2 to GPOS, both copying latn.
  - `latn-tml2-gsub-empty` `bd6d536d14be2384255047dda39c611eb0d7c4345667716839bf51e03464182c`: script tml2 added to GSUB with an empty DefaultLangSys (no features), nothing in GPOS.
  - `latn-tml2-gsub-empty-gpos-full` `265b5d9cf608c68c96fd49f1aa4cd464392e43f2444907f9858d2473e0e243c7`: script tml2 added to GSUB with no features, and to GPOS copying latn.
  - `latn-taml-gsub-empty` `67196208890e068520b5da979f849ec91e84f7ca38f99ff0199282d4157aebb4`: script taml added to GSUB with an empty DefaultLangSys (no features), nothing in GPOS.
  - `latn-gsub-tml2-gpos-dev2` `ce15468b08896dfc0f01805985371096c87cb0ead0ce2432e8af181fd67e5e5c`: script tml2 added to GSUB and dev2 to GPOS, both copying latn.
  - `latn-deva-gsub-only` `65f380b4e38c627402cb030fc38919905f6c333f57841a924de1a6afe150eb4c`: script deva added to GSUB only, copying latn.
  - `latn-tml2-as-latn` `d2f3a4e9787b7aa7d7fc4b5dfb5a80b2aa07b4d14bf91f2d99f147534a8e451b`: script tml2 added to GSUB/GPOS, copying latn.
  - `latn-dev2-gsub-only` `89a936e1b4da73a96fd132d7bd6f01473082df7991366610ab1c87f79db2e6fb`: script dev2 added to GSUB only, copying latn.
- Notation: `glyph-id:cluster:x-advance:x-offset:y-offset`, font units. Per-character lines list each glyph as `glyph-id name ← source character`.

## (A) Mixed tags: new in one table, old in the other

| # | Font | Script | Input | Features off | Output |
|---|---|---|---|---|---|
| A1 | Latin, test copy `latn-gsub-tml2-gpos-taml` | `Taml` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| A2 | Latin, test copy `latn-gsub-tml2-gpos-taml` | `Taml` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| A3 | Latin, test copy `latn-gsub-taml-gpos-tml2` | `Taml` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| A4 | Latin, test copy `latn-gsub-taml-gpos-tml2` | `Taml` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| A5 | Latin, test copy `latn-gsub-dev2-gpos-deva` | `Deva` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| A6 | Latin, test copy `latn-gsub-dev2-gpos-deva` | `Deva` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| A7 | Latin, test copy `latn-gsub-deva-gpos-dev2` | `Deva` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| A8 | Latin, test copy `latn-gsub-deva-gpos-dev2` | `Deva` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |

- *Row A1 per-character (Latin, test copy `latn-gsub-tml2-gpos-taml`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row A2 per-character (Latin, test copy `latn-gsub-tml2-gpos-taml`, `Taml`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row A3 per-character (Latin, test copy `latn-gsub-taml-gpos-tml2`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row A4 per-character (Latin, test copy `latn-gsub-taml-gpos-tml2`, `Taml`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row A5 per-character (Latin, test copy `latn-gsub-dev2-gpos-deva`, `Deva`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row A6 per-character (Latin, test copy `latn-gsub-dev2-gpos-deva`, `Deva`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row A7 per-character (Latin, test copy `latn-gsub-deva-gpos-dev2`, `Deva`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row A8 per-character (Latin, test copy `latn-gsub-deva-gpos-dev2`, `Deva`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323

## (B) A GSUB script record with no features

| # | Font | Script | Input | Features off | Output |
|---|---|---|---|---|---|
| B1 | Latin, test copy `latn-tml2-gsub-empty` | `Taml` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| B2 | Latin, test copy `latn-tml2-gsub-empty` | `Taml` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| B3 | Latin, test copy `latn-tml2-gsub-empty-gpos-full` | `Taml` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| B4 | Latin, test copy `latn-tml2-gsub-empty-gpos-full` | `Taml` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| B5 | Latin, test copy `latn-taml-gsub-empty` | `Taml` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| B6 | Latin, test copy `latn-taml-gsub-empty` | `Taml` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |

- *Row B1 per-character (Latin, test copy `latn-tml2-gsub-empty`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row B2 per-character (Latin, test copy `latn-tml2-gsub-empty`, `Taml`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row B3 per-character (Latin, test copy `latn-tml2-gsub-empty-gpos-full`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row B4 per-character (Latin, test copy `latn-tml2-gsub-empty-gpos-full`, `Taml`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row B5 per-character (Latin, test copy `latn-taml-gsub-empty`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row B6 per-character (Latin, test copy `latn-taml-gsub-empty`, `Taml`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323

## (C) GSUB names the script, GPOS names a different Indic script

| # | Font | Script | Input | Features off | Output |
|---|---|---|---|---|---|
| C1 | Latin, test copy `latn-gsub-tml2-gpos-dev2` | `Taml` | `0078 0323` | none | `993:0:1118:0:0 1775:0:495:-803:0` |
| C2 | Latin, test copy `latn-gsub-tml2-gpos-dev2` | `Taml` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:495:0:0` |
| C3 | Latin, test copy `latn-gsub-tml2-gpos-dev2` | `Deva` | `0078 0323` | none | `993:0:1118:0:0 1775:0:0:-803:0` |
| C4 | Latin, test copy `latn-gsub-tml2-gpos-dev2` | `Deva` | `0078 0323` | `mark` | `993:0:1118:0:0 1775:0:0:0:0` |

- *Row C1 per-character (Latin, test copy `latn-gsub-tml2-gpos-dev2`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row C2 per-character (Latin, test copy `latn-gsub-tml2-gpos-dev2`, `Taml`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row C3 per-character (Latin, test copy `latn-gsub-tml2-gpos-dev2`, `Deva`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Row C4 per-character (Latin, test copy `latn-gsub-tml2-gpos-dev2`, `Deva`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323

## Controls

| Control | Font | Script | Input | Features off | What it shows | Output |
|---|---|---|---|---|---|---|
| 1 | Latin | `Taml` | `0078 0323` | none | unmodified font, `Taml` (no Indic tag anywhere) | `993:0:1118:0:0 1775:0:0:-803:0` |
| 2 | Latin | `Deva` | `0078 0323` | none | unmodified font, `Deva` | `993:0:1118:0:0 1775:0:0:-803:0` |
| 3 | Latin, test copy `latn-tml2-as-latn` | `Taml` | `0078 0323` | none | `tml2` in both tables, full (statement 18 control 17) | `993:0:1118:0:0 1775:0:495:-803:0` |
| 4 | Latin, test copy `latn-dev2-gsub-only` | `Deva` | `0078 0323` | none | `dev2` in GSUB only (statement 19 row 9) | `993:0:1118:0:0 1775:0:495:-803:0` |
| 5 | Latin, test copy `latn-deva-gsub-only` | `Deva` | `0078 0323` | none | the old tag `deva` in GSUB only | `993:0:1118:0:0 1775:0:495:-803:0` |
| 6 | Latin, test copy `latn-deva-gsub-only` | `Deva` | `0078 0323` | `mark` | the same, `mark` off | `993:0:1118:0:0 1775:0:495:0:0` |

- *Control 1 per-character (Latin, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 2 per-character (Latin, `Deva`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 3 per-character (Latin, test copy `latn-tml2-as-latn`, `Taml`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 4 per-character (Latin, test copy `latn-dev2-gsub-only`, `Deva`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 5 per-character (Latin, test copy `latn-deva-gsub-only`, `Deva`, off: none):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323
- *Control 6 per-character (Latin, test copy `latn-deva-gsub-only`, `Deva`, off: mark):* 993 `x` ← 0078; 1775 `dotbelow` ← 0323

## Not tested

- A GSUB script record with no `DefaultLangSys` at all, only language systems. Not built: every copy here has a `DefaultLangSys`.
- A non-default language. Every row uses the default language.

## Notes for the Shaping chat

- **The R-TS-0103 condition:** a GDEF mark keeps its advance when GSUB's script list contains the Indic tag for the script being shaped, `tml2` or `taml` (`dev2` or `deva` for Devanagari). The record may have no features. Ignore GPOS's script list, including any other Indic tag it has.
- These rows go into the regression pack as statement S20.

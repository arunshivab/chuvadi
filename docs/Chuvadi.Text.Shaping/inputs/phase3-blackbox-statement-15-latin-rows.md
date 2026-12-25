# HarfBuzz black-box statement 15, the Latin rows restated (rows 6, 7, 8, 10; U+0323)

**From:** the Phase B test chat (Bench), 22 December 2026. **For:** the Text.Shaping chat, via the coordinator (D-615),
relayed verbatim. **Answers:** the four statement-15 Latin rows as restated by the Text.Shaping chat on 21 December 2026
(D-589): `LiPi-Sans-Latin.woff2` (SHA-256 `7efa337627066d147cc2e1cb5b114245245145ab7752d04b8356cb28470963d3`), U+0323
(glyph 1775) in place of the acute.
**Method:** black-box observations, outputs only; four test-only copies of the fonts, one change each, never shipped.

## Bench's answer (verbatim, as relayed)

ping checked. The setup was as in statement 15, and only the fonts' outputs were observed. The statement has 24 rows: the 4 asked for and 20 controls. **The four rows against Shaping's reading:**
- **Row 6: confirmed.** Glyph 1775 attaches at (−803, 0) and ends with advance 0.
- **Row 7: confirmed, with more to it.** With `mark` off the advance is still 0, and with no base at all it's 0 too. So the zeroing doesn't depend on attachment, which extends R-TS-0136.
- **Row 8: the reading doesn't apply.** `a` + U+0323 composes to one glyph, 526 `uni1EA1` (ạ), so there's no 1775 left. With `q`, which has no precomposed form, it behaves like row 6.
- **Row 10: refuted for this font.** Shaped as Tamil, 1775 ends at advance **0**, not 495. Devanagari gives 0 as well. **Why row 10 comes out at 0.** I made four test-only copies of the fonts, each with one change, never shipped:
- With dot-below's GDEF mark class removed, it keeps 495 in both scripts. So it's the mark class that triggers the zeroing.
- With U+0323 mapped to the Tamil font's anusvara glyph, it keeps 352 like the real anusvara. So the character doesn't decide it.
- The Latin font declares no Tamil script tag. Once a copy declares one (`tml2`, or the old `taml`), the row-10 text keeps 495. **So R-TS-0103 needs a condition:** a mark keeps its advance under an Indic script only when the font declares that script. When it doesn't, the advance is zeroed as in Latin. I didn't test whether one table (GSUB or GPOS) declaring it is enough. **Regression pack v5:** S18 is added, with the Latin font and the four new test copies built from recipes. All 1,381 rows pass, and a fresh unzip-and-run gives exit 0. No rm anywhere, and git is held.

## The coordinator's summary (D-615)

Bench concludes R-TS-0103 needs a condition: a mark keeps its advance under an Indic script only when the font declares
that script; otherwise it is zeroed as in Latin (not tested whether GSUB or GPOS alone suffices). Bench added these rows
as S18 to regression pack v5 (1,381 rows pass). Arun agreed these rows do not hold the phase-3 merge.

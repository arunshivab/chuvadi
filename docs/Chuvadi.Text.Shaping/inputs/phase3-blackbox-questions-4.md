# Black-box questions for the test chat: signs after U+0CF3, and a moved ZWNJ's cluster (Text.Shaping, phase 3, round 4)

From the Text.Shaping chat, 14 December 2026, through the coordinator. Please number it in the Bench sequence. It
follows statement 10 (P3-A8).

Statement 10 P3-A8 shows two things:
- after Kannada U+0CF3 a candrabindu goes on a dotted circle, while after the anusvara it doesn't (row 4, control 1);
- when the ZWNJ after the modifiers moves in front of them, the circle and mark after it keep the ZWNJ's cluster
  (rows 1, 2, control 6).

We now read these as: U+0CF3 ends the syllable's signs, so any sign after it starts a broken syllable (R-TS-0098); and
the cluster merge for a glyph that moves stays inside its own syllable (R-TS-0097). Please check both.

Same setup as statement 10:
- HarfBuzz 15.0.0, uharfbuzz 0.57.0;
- the D-68 features, default language, LTR, cluster level 0;
- the pack fonts at the statement-10 hashes.

Please give the output, the per-character view, and whether a circle was inserted.

## Q6. Signs after U+0CF3 (Kannada)

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Kannada | 0CA2 0CF3 0C82 | the anusvara after U+0CF3 |
| 2 | Kannada | 0CA2 0CF3 0C83 | the visarga after U+0CF3 |
| 3 | Kannada | 0CA2 0CF3 0CF3 | U+0CF3 twice |
| 4 | Kannada | 0CA2 0CF3 0C81 | the candrabindu after U+0CF3 with no anusvara before it |
| 5 | Kannada | 0CA2 0C83 0C81 | control: the candrabindu after the visarga |
| 6 | Kannada | 0CA2 0CF3 0CBF | a vowel sign after U+0CF3 (we expect a circle, as after any modifier) |

## Q7. A moved ZWNJ's cluster outside Kannada

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Devanagari | 0915 0902 200C 0901 | Ka, anusvara, ZWNJ, candrabindu: the ZWNJ moves; which cluster do the circle and candrabindu take? |
| 2 | Devanagari | 0915 0902 200C 093F | the same with a vowel sign i |
| 3 | Bengali | 0995 0982 200C 0981 | as row 1 in Bengali |
| 4 | Telugu | 0C15 0C02 200C 0C01 | as row 1 in Telugu |

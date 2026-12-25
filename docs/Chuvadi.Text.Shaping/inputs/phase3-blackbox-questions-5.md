# Black-box questions for the test chat: modifier counts outside Kannada, and a joiner after a vowel sign (Text.Shaping, phase 3, round 5)

From the Text.Shaping chat, 14 December 2026, through the coordinator. Please number it in the Bench sequence. It
follows statement 13.

Statement 13 shows that a Kannada syllable takes at most two modifiers (anusvara, visarga, candrabindu, U+0CF3); the
third goes on a circle. We apply that to Kannada only (R-TS-0128). It also shows that after a vowel sign, a ZWNJ before a
candrabindu keeps the candrabindu in the syllable (R-TS-0129). We'd like to know whether the first holds in the other
scripts, and what a ZWJ does in the second.

Same setup as statement 13: HarfBuzz 15.0.0, uharfbuzz 0.57.0, the D-68 features, default language, LTR, the script
set explicitly, cluster level 0, the pack fonts at the statement-13 hashes. Please give the output, whether a circle
was inserted and where, and the per-character view.

## Q8. Three modifiers in the other scripts

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Devanagari | 0915 0902 0902 0902 | three anusvaras |
| 2 | Devanagari | 0915 0901 0902 0903 | candrabindu, anusvara, visarga |
| 3 | Bengali | 0995 0982 0982 0982 | three anusvaras |
| 4 | Gujarati | 0A95 0A82 0A82 0A82 | three anusvaras |
| 5 | Odia | 0B15 0B02 0B02 0B02 | three anusvaras |
| 6 | Gurmukhi | 0A15 0A02 0A02 0A02 | three bindis |
| 7 | Telugu | 0C15 0C02 0C02 0C02 | three anusvaras |
| 8 | Telugu | 0C15 0C01 0C02 0C03 | candrabindu, anusvara, visarga |
| 9 | Malayalam | 0D15 0D02 0D02 0D02 | three anusvaras |
| 10 | Tamil | 0B95 0B82 0B82 0B82 | three anusvaras |
| 11 | Devanagari | 0915 0902 0902 | two (control) |

## Q9. A joiner after a vowel sign, before a modifier

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Devanagari | 0915 0941 200D 0901 | u, ZWJ, candrabindu |
| 2 | Devanagari | 0915 093F 200D 0901 | pre-base i, ZWJ, candrabindu |
| 3 | Devanagari | 0915 0941 200C 0902 0901 | u, ZWNJ, two modifiers |
| 4 | Kannada | 0C95 0CC1 200C 0C81 | Kannada u, ZWNJ, candrabindu |
| 5 | Devanagari | 0915 0941 200C 200C 0901 | u, two ZWNJs, candrabindu |

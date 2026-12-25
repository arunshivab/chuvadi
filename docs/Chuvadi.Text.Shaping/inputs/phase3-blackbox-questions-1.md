# Black-box questions for the test chat: a ZWNJ inside a substitution's context (Text.Shaping, phase 3, round 1)

From the Text.Shaping chat, 14 December 2026, through the coordinator. Please number it in the Bench sequence. This is
the one control left open at the phase-2 exit: statement 7 K2 control 9. It's for item N2 (words everywhere).

Same setup as phase 2:
- HarfBuzz 15.0.0 through uharfbuzz 0.57.0;
- the D-68 feature set, default language, LTR, cluster level 0;
- the pack fonts, at the hashes used in statement 7.

For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- whether a dotted circle was inserted;
- the per-character view with glyph names, as in statement 6.

Where you can, also name the GSUB feature and lookup that changed each glyph. Then give the general rule you see.
Behaviour only, please, and add any controls you need.

## Q1. Odia ai after Ka + ZWNJ

Statement 7 K2 control 9: `0B15 200C 0B48` gives `69:0:534:0:0 871:0:752:0:0 3:0:0:0:0 75:0:0:-651:0`. The ai's
second part (from U+0B56) takes glyph 75, the form it takes directly after a consonant (`0B15 0B48` gives the same
75). It doesn't take glyph 73, the form it takes on a dotted circle after a ZWNJ (K2.7). So the substitution that makes
75 seems to see the consonant past the ZWNJ.

Our engine never looks past a ZWNJ in a substitution's input, backtrack or lookahead (R-TS-0062). For this line it
gives 73 at −656.

Question: when does a ZWNJ between the context and the glyph not stop a substitution? Is it every substitution context,
some features only, contexts in the backtrack only, or something about this font's lookup (for example its lookup flags
or mark filtering set)?

| # | Input | What it probes |
|---|---|---|
| 1 | 0B15 200C 0B48 | the control, repeated |
| 2 | 0B15 200C 0B56 | the second part alone after Ka + ZWNJ |
| 3 | 0B15 200D 0B48 | ZWJ instead (statement 7 K2.11 gave 75 at 0, 0) |
| 4 | 0B15 200C 200C 0B48 | two ZWNJs |
| 5 | 0B15 0B4D 0B37 200C 0B48 | after a conjunct |
| 6 | 0B15 200C 0B3F | ZWNJ + i (a sign the font also positions after a consonant) |
| 7 | 0B15 200C 0B41 | ZWNJ + u |
| 8 | 0B15 200C 0B57 | ZWNJ + au length mark |
| 9 | 0B05 200C 0B56 | after an independent vowel |
| 10 | 0B15 00AD 0B48 | U+00AD, a different format character |
| 11 | 0B15 034F 0B48 | U+034F, the combining grapheme joiner |

## Q2. The same shape in the other scripts

Is there a substitution in the other pack fonts whose context reaches past a ZWNJ? For each line below, does any glyph
take a context form that it takes only when the consonant comes directly before it?

| # | Input | Script |
|---|---|---|
| 1 | 0915 200C 093F | Devanagari, ZWNJ + i |
| 2 | 0995 200C 09CB | Bengali, ZWNJ + o (split) |
| 3 | 0995 200C 09D7 | Bengali, ZWNJ + au length mark |
| 4 | 0A95 200C 0AC0 | Gujarati, ZWNJ + ii |
| 5 | 0A15 200C 0A3F | Gurmukhi, ZWNJ + i |
| 6 | 0D15 200C 0D57 | Malayalam, ZWNJ + au length mark |
| 7 | 0BA4 200C 0BCC | Tamil, ZWNJ + au (split) |
| 8 | 0C15 200C 0C48 | Telugu, ZWNJ + ai (split) |
| 9 | 0C95 200C 0CC8 | Kannada, ZWNJ + ai (split) |
| 10 | 0066 200C 0069 | Latin (Carlito), f + ZWNJ + i (control: no fi ligature, R-TS-0062) |

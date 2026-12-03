# Black-box questions for the test chat: Indic old tags and dotted circle (Text.Shaping phase 2, D-386)

From the Text.Shaping chat, 2026-11-15, for the separate test chat that observes HarfBuzz output only and never reads source.

What I need: for each input below, the output in the pack notation `glyph-id:cluster:x-advance:x-offset:y-offset` (font units, all glyphs in order), plus a plain-words description of what happened. For example: "the reph glyph ended up after the second consonant", "a dotted circle (glyph 789) was inserted before the matra, in cluster 0".

Settings, as for the pack: HarfBuzz 15.0.0 through uharfbuzz 0.57.0; the D-68 feature set (ccmp, locl, calt, liga, kern, mark, mkmk on; cpsp and every optional feature off); default language; script set explicitly. Please don't send source or internals; behaviour only.

## Fonts (please check the SHA-256 before use)

| File | SHA-256 | Glyph of U+25CC |
|---|---|---|
| LiPi-Sans-Devanagari.woff2 | e63b9d28ed90cc66e7f925985dc41db5216e384f7efabb0e03a4816f6ed0e509 | 789 |
| LiPi-Sans-Devanagari-OldTags.ttf (pack `oldtags/fonts/`) | 07a9565b345be7f296638a5ecd11f10fe1e555f1436f145c769dae2c9e8ec5b3 | 789 |
| LiPi-Sans-Gujarati.woff2 | 13bc1d8b5ea947f2347e9234084fe2607f35c351645bc2c58c20dad707032a9d | 736 |
| LiPi-Sans-Gurmukhi.woff2 | 2b7fd15cb73e54c82ff4660d60b20649d2ab2de5ddf47d8787ced72ddb7f6721 | 278 |
| LiPi-Sans-Bengali.woff2 | 3f90f475b19d9cbd45ad103375edaed687df7aae0cfc7e2d11fc41b37695a256 | 6 |
| LiPi-Sans-Odia.woff2 | 074aac37143de8388ea95eb2ff27812eb961529259ad741f912a67a2b5d979e6 | 105 |

The OldTags font is the Devanagari font with only the old `deva` script record left in GSUB and GPOS (no `dev2`).

## Q1. Old tags (deva) against new tags (dev2), Devanagari

Shape each input with both Devanagari fonts and give both outputs. For each line that differs, say in words what moved or changed. Then say whether the differences follow one or a few general rules, and what they are. I'm looking for three things in particular:
- where the reph goes;
- where the i-matra (U+093F) goes when there are half forms;
- what happens to a final halant and to below-base forms.

| # | Input (hex) | What it probes |
|---|---|---|
| 1 | 0930 094D 0915 | reph + one consonant |
| 2 | 0930 094D 0915 093F | reph + pre-base i-matra |
| 3 | 0930 094D 0915 0940 | reph + post-base ii-matra |
| 4 | 0930 094D 0915 0902 | reph + anusvara |
| 5 | 0930 094D 0915 094D 0937 | reph + conjunct |
| 6 | 0930 094D 0915 094D 0937 093F | reph + conjunct + i-matra |
| 7 | 0915 094D 0937 093F | conjunct + i-matra |
| 8 | 0938 094D 0924 094D 0930 093F | two half forms + rakaar + i-matra |
| 9 | 0915 094D 0924 094D 0935 093F | two half forms + i-matra |
| 10 | 0915 094D 0930 | rakaar (below-base Ra) |
| 11 | 0915 094D 0930 093F | rakaar + i-matra |
| 12 | 0915 094D | final halant |
| 13 | 0915 094D 0937 094D | conjunct + final halant |
| 14 | 0915 094D 200D | explicit half form |
| 15 | 0915 094D 200C 0937 | explicit halant (ZWNJ) |
| 16 | 0930 094D 200D 092F | eyelash Ra (Marathi) |
| 17 | 0930 094D 200C 0915 | Ra + halant + ZWNJ: no reph |
| 18 | 0915 093C 094D 0937 | nukta + halant |
| 19 | 0926 094D 0927 093F | conjunct without half form + i-matra |
| 20 | 0930 094D 0930 094D 0915 | Ra Ra: which one is the reph |
| 21 | 0930 094D 0915 094D 0930 | reph + rakaar |
| 22 | 0915 094D 0937 0947 0902 | conjunct + e-matra + anusvara |

## Q2. Dotted circle and broken syllables

For each input, please say:
- whether a dotted circle was inserted, and where;
- the cluster value of every glyph;
- whether one circle is inserted per invalid mark or one per run of marks;
- how the marks after the circle are positioned (on the circle, or elsewhere).

| # | Font | Input (hex) | What it probes |
|---|---|---|---|
| 1 | Devanagari | 093F | pre-base matra alone |
| 2 | Devanagari | 093E | post-base matra alone |
| 3 | Devanagari | 0941 | below-base matra alone |
| 4 | Devanagari | 0902 | anusvara alone |
| 5 | Devanagari | 094D | halant alone |
| 6 | Devanagari | 093C | nukta alone |
| 7 | Devanagari | 0951 | vedic sign alone |
| 8 | Devanagari | 093F 0902 | matra + sign, no base |
| 9 | Devanagari | 0915 093F 093F | a second i-matra after a valid syllable |
| 10 | Devanagari | 0915 0941 0941 | a second u-matra |
| 11 | Devanagari | 0915 094D 094D | double halant |
| 12 | Devanagari | 0905 093F | independent vowel + pre-base matra |
| 13 | Devanagari | 0905 0941 | independent vowel + below-base matra |
| 14 | Devanagari | 0020 093F | space + matra |
| 15 | Devanagari | 0915 0020 093F | consonant, space, matra |
| 16 | Devanagari | 00A0 093F | NBSP as base (spec: should give no circle) |
| 17 | Devanagari | 25CC 093F | dotted circle typed as base |
| 18 | Devanagari | 200D 093F | ZWJ + matra |
| 19 | Devanagari | 00A0 094D 0930 | NBSP + halant + Ra (stand-alone rakaar) |
| 20 | Devanagari | 0915 0951 0951 0951 | three vedic signs |
| 21 | Devanagari | 0041 093F | Latin letter + matra |
| 22 | Gujarati | 0ABF | pre-base matra alone |
| 23 | Gurmukhi | 0A3F | pre-base matra alone |
| 24 | Gurmukhi | 0A70 | tippi alone |
| 25 | Bengali | 09C7 | pre-base e-matra alone |
| 26 | Bengali | 09CB | two-part o-matra alone |
| 27 | Bengali | 0995 09CB 09CB | a second two-part matra |
| 28 | Odia | 0B47 | pre-base e-matra alone |
| 29 | Odia | 0B4B | two-part o-matra alone |

**Optional, if it's easy:** the same inputs 1, 8 and 9 with a copy of the Devanagari font whose cmap has no entry for U+25CC. Does anything get inserted, and with what glyph?

## Delivery

Please send one statement file (like `fallback-mark-positioning-blackbox.md`) with the outputs and the words. It goes back through the coordinator. I'll file it as received under `docs/Chuvadi.Text.Shaping/inputs/` and cite it in the trace.

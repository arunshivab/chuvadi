# Black-box questions for the test chat, round 7: the last phase-2 lines (Text.Shaping)

From the Text.Shaping chat, 27 November 2026. Thank you for `phase2-blackbox-statement-6.md`. With it, Bengali words and
J1 to J3 all match, and the basic and presentation forms now stay inside their syllable, as the specs say. Three
groups are left, in all five scripts.

Same setup as before: HarfBuzz 15.0.0 through uharfbuzz 0.57.0, the D-68 feature set, default language, cluster level 0,
and the unwrapped fonts:
- Devanagari `2901c438336ef160a7c0de50cdc9150fda8d72603030c07e08dd9c3ea83693f6`
- Gujarati `3a863a0c99fd60d94518dd6eb5683000c38085906bb039cdf6f1b23e6442a9f9`
- Gurmukhi `38175231caed78002d01235cd2ff70cb12b9677f1e270f54cee54f27c78061ec`
- Bengali `8903cf05d96d2ab19eed11edbbf21a848d3974a282b5fe672e4d7c3c63cfd647`
- Odia `44719d51449f91ea802f843bcbb3bdc6e00c6cb9763434276239376b60d4c486`

K2 also uses `Carlito-Regular.ttf`, `f6418f708baede9789daef5d458c0f53d2a888af9820e8062934e504fedc6595`, script `Latn`,
as in round 4.

For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- whether a dotted circle was inserted, and where;
- the order the characters ended up in, from a second shaping at per-character cluster level, saying which source
  character each glyph came from wherever a glyph merges several;
- glyph names for any conjunct, phala, subjoined, half or post-base form.

Then give the general rule you see for each group, and please add any controls you need to read it, as before.
Behaviour only, please.

## K1. A halant with no consonant before it, then a consonant

A halant at the start of a word, or after a character that isn't a consonant, gets a dotted circle. In Odia the
consonant after it seems to take its subjoined form on the circle. In the other four scripts it seems to start a new
syllable, and a Gurmukhi Ya after it doesn't take its post-base form. I need to know whether the consonant after such a
halant belongs to the circle's syllable, and what decides that.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Odia | 0B4D 0B2C | halant, then Ba |
| 2 | Odia | 0B4D 0B15 | halant, then Ka |
| 3 | Odia | 0B4D 0B30 | halant, then Ra |
| 4 | Odia | 0B4D 0B2F | halant, then Ya |
| 5 | Odia | 0B4D 0B2C 0B3F | 1 with the i-sign: which cluster does the i go with? |
| 6 | Odia | 0B4D 0B71 0B4D 0B1E | halant, Wa, halant, Nya |
| 7 | Odia | 0B4D 0B2E 0B4D 200D 0B21 | halant, Ma, halant, ZWJ, Dda |
| 8 | Odia | 0020 0B4D 0B2C | 1 after a space |
| 9 | Odia | 0B73 0B4D 0B2F | after U+0B73 (a fraction sign) |
| 10 | Odia | 0B6C 0B4D 0B2F | after an Odia digit |
| 11 | Odia | 00A0 0B4D 0B2C | after NBSP (a placeholder base) |
| 12 | Devanagari | 094D 0930 | halant, then Ra |
| 13 | Devanagari | 094D 092F | halant, then Ya |
| 14 | Devanagari | 094D 0915 | halant, then Ka |
| 15 | Devanagari | 094D 092C 094D 200D 0938 | halant, Ba, halant, ZWJ, Sa |
| 16 | Devanagari | 00A0 094D 0930 | after NBSP |
| 17 | Bengali | 09CD 09AF | halant, then Ya |
| 18 | Bengali | 09CD 09B0 | halant, then Ra |
| 19 | Bengali | 09CD 09AC | halant, then Ba |
| 20 | Bengali | 00A0 09CD 09AF | after NBSP |
| 21 | Gurmukhi | 0A4D 0A2F | halant, then Ya |
| 22 | Gurmukhi | 0A4D 0A30 | halant, then Ra |
| 23 | Gurmukhi | 0A4D 0A35 | halant, then Va |
| 24 | Gurmukhi | 0A4D 0A2F 0A4D 0A22 0A4B | halant, Ya, halant, Ddha, oo-sign |
| 25 | Gurmukhi | 00A0 0A4D 0A2F | after NBSP |
| 26 | Gujarati | 0ACD 0AB0 | halant, then Ra |
| 27 | Gujarati | 0ACD 0AAE 0ACD 200D 0A99 | halant, Ma, halant, ZWJ, Nga |
| 28 | Gujarati | 00A0 0ACD 0AB0 | after NBSP |

## K2. A mark after a joiner, at the start or after a consonant

Statement 4 H3 9 to 11: after a leading ZWJ, the circle comes first, but the sign after the ZWJ is positioned on it in
Devanagari and not in Gurmukhi or Odia. I need to know what decides that: the script, the joiner, the mark or the font.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Gurmukhi | 200C 0A42 | H3 9 with ZWNJ |
| 2 | Gurmukhi | 200D 0A41 | another below sign |
| 3 | Gurmukhi | 200D 0A02 | bindi (above) |
| 4 | Gurmukhi | 200D 0A51 | udaat |
| 5 | Gurmukhi | 0A17 0A02 200D 0A51 0A01 | Ga, bindi, ZWJ, udaat, adak bindi |
| 6 | Gurmukhi | 0A15 200D 0A42 | after a consonant (no circle expected) |
| 7 | Odia | 200C 0B48 | H3 10 with ZWNJ |
| 8 | Odia | 200D 0B3F | the i-sign |
| 9 | Odia | 200D 0B41 | the u-sign |
| 10 | Odia | 200D 0B01 | candrabindu |
| 11 | Odia | 0B15 200D 0B48 | after a consonant |
| 12 | Devanagari | 200C 0941 | H3 11 with ZWNJ |
| 13 | Devanagari | 200D 0902 | anusvara |
| 14 | Devanagari | 200D 093F | the pre-base i-sign |
| 15 | Devanagari | 0915 200D 0941 | after a consonant |
| 16 | Bengali | 200D 09C1 | the u-sign |
| 17 | Bengali | 200C 09C1 | the same with ZWNJ |
| 18 | Bengali | 200D 0981 | candrabindu |
| 19 | Bengali | 0995 200D 09C1 | after a consonant |
| 20 | Gujarati | 200D 0AC1 | the u-sign |
| 21 | Gujarati | 200D 0A82 | anusvara |
| 22 | Gujarati | 0A95 200D 0AC1 | after a consonant |
| 23 | Carlito | 0061 0301 | a + acute (for reference) |
| 24 | Carlito | 0061 200D 0301 | a + ZWJ + acute |
| 25 | Carlito | 0061 200C 0301 | a + ZWNJ + acute |

## K3. Gurmukhi Ddha + halant + Ya + yakash (H6 3)

In H6 3 (`0A22 0A4D 0A2F 0A75`), Ya didn't take its post-base form, but the probe changed two things at once against
H6 4 (`0A15 0A4D 0A2F`): Ddha in place of Ka, and the yakash. These separate them.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Gurmukhi | 0A22 0A4D 0A2F | Ddha + halant + Ya, no yakash |
| 2 | Gurmukhi | 0A15 0A4D 0A2F 0A75 | Ka + halant + Ya + yakash |
| 3 | Gurmukhi | 0A22 0A4D 0A2F 0A40 | Ddha + halant + Ya + ii |
| 4 | Gurmukhi | 0A21 0A4D 0A2F | Dda + halant + Ya |
| 5 | Gurmukhi | 0A22 0A4D 0A30 | Ddha + halant + Ra |
| 6 | Gurmukhi | 0A22 0A4D 0A35 | Ddha + halant + Va |
| 7 | Gurmukhi | 0A21 0A4D 0A5C 0A51 0A68 0A22 0A4D 0A2F 0A75 0A1E | the corpus word that has H6 3 inside it |

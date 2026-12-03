# Black-box questions for the test chat, round 5: after statement 4 (Text.Shaping phase 2, D-415)

From the D-415 author chat (the statement-4 Indic category and position edits), 26 November 2026, through the
coordinator. Thank you for `phase2-blackbox-statement-4.md`. With it, 103 of its 107 probe outputs and all 75 of
statement 3's now match; the four left are the two already open (H3 9, 10 and H6 3) and H10 1, which now differs only
in the same way as H3 9.

Five groups are left where the statements don't settle the rule. Same setup as statement 4: HarfBuzz 15.0.0 through
uharfbuzz 0.57.0, the D-68 feature set, default language, LTR, cluster level 0, the script set explicitly, and the
unwrapped fonts:
- Devanagari (dev2) `2901c438336ef160a7c0de50cdc9150fda8d72603030c07e08dd9c3ea83693f6`
- Devanagari OldTags (deva) `07a9565b345be7f296638a5ecd11f10fe1e555f1436f145c769dae2c9e8ec5b3`
- Gujarati `3a863a0c99fd60d94518dd6eb5683000c38085906bb039cdf6f1b23e6442a9f9`
- Gurmukhi `38175231caed78002d01235cd2ff70cb12b9677f1e270f54cee54f27c78061ec`
- Bengali `8903cf05d96d2ab19eed11edbbf21a848d3974a282b5fe672e4d7c3c63cfd647`
- Odia `44719d51449f91ea802f843bcbb3bdc6e00c6cb9763434276239376b60d4c486`

For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- whether a dotted circle was inserted, and where;
- the per-character view, as in statement 4 (each glyph in output order with its source characters).

Then give the general rule you see for each group. Behaviour only, please.

## S5-1. A vowel sign after an avagraha or U+09FC

H4 showed the avagraha and U+09FC as bases for an anusvara, a candrabindu, U+09FE, U+0AFE and U+0B55. None of its probes
had a vowel sign after them, and none had Ra + halant before them.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Devanagari | 093D 093F | avagraha + pre-base i |
| 2 | Devanagari | 093D 0941 | avagraha + below u |
| 3 | Devanagari | 093D 093E | avagraha + right aa |
| 4 | Gujarati | 0ABD 0AC9 | avagraha + candra o |
| 5 | Gujarati | 0ABD 0AC1 | avagraha + below u |
| 6 | Bengali | 09BD 09CC | avagraha + two-part au |
| 7 | Bengali | 09BD 09C1 | avagraha + below u |
| 8 | Bengali | 09FC 09D7 | U+09FC + au length mark |
| 9 | Bengali | 09FC 09C1 | U+09FC + below u |
| 10 | Odia | 0B3D 0B4B | avagraha + two-part o |
| 11 | Odia | 0B3D 0B3F | avagraha + top i |
| 12 | Odia | 0B3D 0B41 | avagraha + below u |
| 13 | Devanagari | 0930 094D 093D | Ra + halant before an avagraha (a reph?) |
| 14 | Bengali | 09B0 09CD 09FC | Ra + halant before U+09FC |

## S5-2. Which vowel signs may follow the Gujarati shadda, the Gurmukhi adak bindi and tippi

H5 showed no circle for U+0AC8, U+0AC1 and U+0AE2 after the shadda, and for U+0A40 after adak bindi and tippi. Is it
every vowel sign, or only some?

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Gujarati | 0A95 0AFB 0ABE | shadda + right aa |
| 2 | Gujarati | 0A95 0AFB 0ABF | shadda + pre-base i |
| 3 | Gujarati | 0A95 0AFB 0AC7 | shadda + top e |
| 4 | Gujarati | 0A95 0AFB 0AC9 | shadda + candra o |
| 5 | Gujarati | 0A95 0AFB 0ACC | shadda + au |
| 6 | Gurmukhi | 0A15 0A01 0A3E | adak bindi + right aa |
| 7 | Gurmukhi | 0A15 0A01 0A3F | adak bindi + pre-base i |
| 8 | Gurmukhi | 0A15 0A01 0A41 | adak bindi + below u |
| 9 | Gurmukhi | 0A15 0A01 0A47 | adak bindi + top ee |
| 10 | Gurmukhi | 0A15 0A01 0A4C | adak bindi + top au |
| 11 | Gurmukhi | 0A15 0A70 0A3E | tippi + right aa |
| 12 | Gurmukhi | 0A15 0A70 0A41 | tippi + below u |
| 13 | Gurmukhi | 0A15 0A70 0A47 | tippi + top ee |
| 14 | Gurmukhi | 0A15 0A70 0A4C | tippi + top au |
| 15 | Gurmukhi | 0A15 0A75 0A47 | yakash + top ee (H6 2 used ii) |

## S5-3. A pre-base vowel sign after consonant + halant + ZWJ + consonant

H1 and H9 showed that the consonant after halant + ZWJ takes no subjoined form, with the signs after it staying with it.
None of the probes had a pre-base vowel sign there: does it go in front of the consonant after the ZWJ, or in front of
the whole cluster?

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Odia | 0B15 0B4D 200D 0B15 0B47 | Ka (no half form) + halant + ZWJ + Ka + e |
| 2 | Odia | 0B1E 0B4D 200D 0B15 0B47 | Nya + halant + ZWJ + Ka + e |
| 3 | Odia | 0B5C 0B4D 200D 0B25 0B4B | Rra + halant + ZWJ + Tha + two-part o |
| 4 | Bengali | 0995 09CD 200D 0995 09BF | Ka (visible halant, H1 10) + ZWJ + Ka + i |
| 5 | Bengali | 0995 09CD 200D 0995 09C7 | the same with e |
| 6 | Gujarati | 0AAD 0ACD 200D 0A98 0ABF | Bha (no half form, G8 4) + ZWJ + Gha + i |
| 7 | Devanagari | 0915 094D 200D 0915 093F | Ka (half form) + ZWJ + Ka + i, the control |

## S5-4. Gujarati Ra + halant + consonant + halant + consonant

F1 answered this for Devanagari. Four Gujarati syllable lines and one word take the same shape, with a vowel sign or a
sign at the end.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Gujarati | 0AB0 0ACD 0A95 0ACD 0A95 | Ra H Ka H Ka |
| 2 | Gujarati | 0AB0 0ACD 0A95 0ACD 0A95 0AC1 | the same + u |
| 3 | Gujarati | 0AB0 0ACD 0A99 0ACD 0AB9 0AC4 | Ra H Nga H Ha + rr sign |
| 4 | Gujarati | 0AB0 0ACD 0AA6 0ACD 0AA4 0AC2 | Ra H Da H Ta + uu |
| 5 | Gujarati | 0AB0 0ACD 0AB0 0ACD 0A9C 0AC1 | Ra H Ra H Ja + u (F1 Q1 20's shape) |
| 6 | Gujarati | 0AB0 0ACD 0AA0 0ACD 0A9A 0AFC | Ra H Ttha H Ca + maddah |
| 7 | Gujarati | 0AB0 0ACD 0AB8 0ACD 0AA4 | Ra H Sa H Ta |

## S5-5. Old tags: the reph after an explicit halant

The Devanagari notes on old implementations say the reph is never placed after an explicit halant there, and Q1 agreed
for its probes. Two oldtags lines, where the consonant before the last halant has no half form, look otherwise.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | OldTags (deva) | 0930 094D 0919 094D 0928 0941 | Ra H Nga H Na + u |
| 2 | OldTags (deva) | 0930 094D 091F 094D 092D 093E | Ra H Tta H Bha + aa |
| 3 | OldTags (deva) | 0930 094D 0919 094D 0928 | Ra H Nga H Na |
| 4 | OldTags (deva) | 0930 094D 0937 094D 0924 | Ra H Ssa H Ta |
| 5 | Devanagari (dev2) | 0930 094D 0919 094D 0928 0941 | row 1 under dev2, the control |
| 6 | Devanagari (dev2) | 0930 094D 0937 094D 0924 | row 4 under dev2, the control |

# Black-box questions for the test chat: a joiner after a vowel sign, and where it goes (phase 3, author round 4)

From the D-415 author chat, 14 December 2026, through the coordinator (D-520; please number it in the Bench sequence).
Statements 15 and 16 change none of the D-415 rules. Statement 16 Q9 confirms the D-415 position rule for a joiner (it
takes the position of the sign before it, so after a pre-base i it goes in front of the base with the i: Q9 2, control
3). Q9 tested only Devanagari and Kannada, though, and only an i or a below-base u. What's left is the same rule with
the other pre-base and two-part vowel signs, with a reph, a conjunct and the pre-base Ra, and on placeholders. There is
also one cluster question that arises from Q9 control 3.

Same setup as statement 16: HarfBuzz 15.0.0 through uharfbuzz 0.57.0, the D-68 feature set, default language, LTR, the
script set explicitly, cluster level 0. Fonts at the statement-16 hashes: Devanagari `2901c438…`, Bengali `8903cf05…`,
Gujarati `3a863a0c…`, Odia `44719d51…`, Telugu `1c2c419c…`, Kannada `b97bd0b7…`, Malayalam `c2793d6e…` (mlm2) and
OldTags `d55ad3f2…` (mlym), Tamil `f39226a1…`.

Where a row says "Malayalam", please run both Malayalam fonts. For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- whether a dotted circle was inserted, and where;
- the per-character view with glyph names.

Then give the general rule you see, plus any controls you need, such as the same input without the joiner. Behaviour
only, please.

## P3-A16. A joiner after a pre-base or two-part vowel sign, before a modifier

Where does the joiner's glyph end up? Does it go with the pre-base part in front of the base, or after the base with the
second part of a two-part sign? And does a circle appear anywhere?

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Bengali | `0995 09C7 200C 0982` | pre-base e + ZWNJ + anusvara |
| 2 | Bengali | `0995 09CB 200C 0982` | two-part o + ZWNJ |
| 3 | Bengali | `0995 09CB 200D 0981` | two-part o + ZWJ + candrabindu |
| 4 | Malayalam | `0D15 0D46 200C 0D02` | pre-base e + ZWNJ |
| 5 | Malayalam | `0D15 0D4A 200C 0D02` | two-part o + ZWNJ |
| 6 | Malayalam | `0D15 0D4A 200D 0D02` | two-part o + ZWJ |
| 7 | Tamil | `0B95 0BCA 200C 0B82` | two-part o + ZWNJ |
| 8 | Tamil | `0B95 0BC6 200D 0B82` | pre-base e + ZWJ |
| 9 | Odia | `0B15 0B47 200C 0B02` | pre-base e + ZWNJ |
| 10 | Odia | `0B15 0B4B 200C 0B02` | two-part o + ZWNJ |
| 11 | Telugu | `0C15 0C48 200C 0C02` | ai (e + length mark) + ZWNJ |
| 12 | Kannada | `0C95 0CCA 200C 0C82` | two-part o + ZWNJ |
| 13 | Gujarati | `0A95 0ABF 200C 0A82` | pre-base i + ZWNJ |

## P3-A17. The same with a reph, a conjunct or the pre-base Ra

Here the vowel sign doesn't sit next to a lone base. Where do the joiner, the reph and the pre-base Ra end up relative to
one another?

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Devanagari | `0930 094D 0915 093F 200D 0901` | reph + pre-base i + ZWJ |
| 2 | Devanagari | `0930 094D 0915 093F 200C 0901` | the same with ZWNJ |
| 3 | Devanagari | `0915 094D 0937 093F 200C 0902` | conjunct + pre-base i + ZWNJ |
| 4 | Bengali | `09B0 09CD 0995 09BF 200C 0981` | reph + pre-base i + ZWNJ |
| 5 | Malayalam | `0D15 0D4D 0D30 0D46 200C 0D02` | pre-base Ra + pre-base e + ZWNJ |
| 6 | Malayalam | `0D30 0D4D 0D15 0D46 200D 0D02` | Ra + halant + Ka + e + ZWJ |

## P3-A18. Placeholders and the circle with a vowel sign + joiner + modifier

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Devanagari | `25CC 093F 200D 0901` | typed circle + pre-base i + ZWJ |
| 2 | Devanagari | `00A0 093F 200C 0902` | NBSP + pre-base i + ZWNJ |
| 3 | Malayalam | `25CC 0D4A 200C 0D02` | typed circle + two-part o + ZWNJ |

## P3-A19. The cluster of a sign that stays put when the joiner before it moves

In statement 16 Q9 control 3 (`0915 093F 200C 0901`), the ZWNJ moved in front of Ka and took cluster 0. The candrabindu
after it stayed at the end and kept cluster 2. Is that the general rule: a moving joiner doesn't take the marks after it
into the merged cluster? Or does it depend on the script or on how many marks follow? These rows also bear on Shaping's
R-TS-0097.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Devanagari | `0915 093F 200C 0902 0901` | two modifiers after the moved ZWNJ |
| 2 | Devanagari | `0915 093F 200C 0902` | anusvara instead of candrabindu |
| 3 | Bengali | `0995 09BF 200C 0982` | Bengali |
| 4 | Tamil | `0B95 0BC6 200C 0B82` | Tamil pre-base e |

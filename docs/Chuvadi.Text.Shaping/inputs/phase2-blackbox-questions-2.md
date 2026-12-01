# Black-box follow-up for the test chat: two narrow points from Q1 (Text.Shaping phase 2)

From the Text.Shaping chat, 2026-11-15. Thank you for `phase2-blackbox-statement.md`; it settles the dotted circle and
19 of the 22 old-tag probes. Two of its findings need a few more inputs before I can state the rule without guessing.

Same setup as before: HarfBuzz 15.0.0 through uharfbuzz 0.57.0, the D-68 feature set, default language, script `Deva`,
cluster level 0, and the same two Devanagari fonts:
- LiPi-Sans-Devanagari, unwrapped from WOFF2 as you did: 2901c438336ef160a7c0de50cdc9150fda8d72603030c07e08dd9c3ea83693f6;
- LiPi-Sans-Devanagari-OldTags.ttf: 07a9565b345be7f296638a5ecd11f10fe1e555f1436f145c769dae2c9e8ec5b3.

Please give the output in `glyph-id:cluster:x-advance:x-offset:y-offset` for both fonts, and say in words where each
syllable starts and which glyph each Ra became. Per-character cluster level, as you used for Q1 20, helps if it's easy.
Behaviour only, please.

## F1. Where does a syllable end after Ra + halant + consonant + halant? (Q1 20 generalised)

In Q1 20 (`0930 094D 0930 094D 0915`), dev2 split the input into `Ra H Ra H` + `Ka`, while deva kept one syllable. I need
to know whether the split depends on the second consonant being Ra, on it having a below-base form, or on something
else.

| # | Input | What it probes |
|---|---|---|
| 1 | 0930 094D 0915 094D 0915 | Ra H Ka H Ka (second consonant not Ra) |
| 2 | 0930 094D 0938 094D 0924 | Ra H Sa H Ta |
| 3 | 0930 094D 0915 094D 0930 | Ra H Ka H Ra (same as Q1 21, for reference) |
| 4 | 0915 094D 0930 094D 0915 | Ka H Ra H Ka (Ra in the middle, no reph) |
| 5 | 0938 094D 0930 094D 0915 | Sa H Ra H Ka |
| 6 | 0930 094D 0930 094D 0930 | Ra H Ra H Ra |
| 7 | 0930 094D 0930 094D 0915 093F | Q1 20 with an i-matra |
| 8 | 0930 094D 0930 094D | Ra H Ra H at the end |
| 9 | 0930 094D 0930 0915 | Ra H Ra Ka (no second halant) |

## F2. The old-tag ZWNJ cluster (Q1 15, 17)

Under deva, ZWNJ after a halant joined the cluster before it. Is that only after a halant, or anywhere?

| # | Input | What it probes |
|---|---|---|
| 1 | 0915 200C 0937 | ZWNJ after a full consonant |
| 2 | 0915 093F 200C 0915 | ZWNJ after a matra |
| 3 | 0915 094D 200C | ZWNJ after a halant at the end |
| 4 | 200C 0915 | ZWNJ at the start |
| 5 | 0915 094D 200D 0937 | ZWJ after a halant (for comparison) |

Please send it as one statement file, as before.

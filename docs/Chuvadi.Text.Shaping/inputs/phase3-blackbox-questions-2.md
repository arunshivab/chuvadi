# Black-box questions for the test chat: a mark's advance and offset at attachment (Text.Shaping, phase 3, round 2)

From the Text.Shaping chat, 14 December 2026, through the coordinator. Please number it in the Bench sequence. Two
GPOS rules now rest on the corpus alone (R-TS-0103, R-TS-0104). These questions check them.

Same setup as before:
- HarfBuzz 15.0.0 through uharfbuzz 0.57.0;
- the D-68 feature set, default language, LTR, cluster level 0;
- the pack fonts.

For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- the per-character view with glyph names, as in statement 6.

Where a row says "feature X off", please run it with that feature set to 0 and also with the default set. Then give
the general rule you see. Behaviour only, please, and add any controls you need.

## Q3. Does attaching a mark zero its advance?

Seen in the corpus:
- **Tamil:** the anusvara U+0B82 (`LiPi-Sans-Tamil.woff2`, glyph 4) is a GDEF mark with a 352-unit advance. After
  Ka + ii it keeps 352. In most other contexts it ends at 0, where a 'dist' rule takes the 352 back.
- **Latin:** in `words:9013` (`0078 0301 0323 0020 0071 0307 0323`, `LiPi-Sans-Latin.woff2`), the acute's glyph 1775
  (495 units) ends at 0.

We read this as: the Indic shaping keeps a mark's advance at attachment, and the default shaping sets it to 0.

| # | Script | Font | Input | What it probes |
|---|---|---|---|---|
| 1 | Taml | Tamil | 0B95 0B82 | Ka + anusvara |
| 2 | Taml | Tamil | 0B95 0BC0 0B82 | after Ka + ii, where 'dist' doesn't apply (control) |
| 3 | Taml | Tamil | 0B95 0B82, feature dist off | the advance with no 'dist' |
| 4 | Taml | Tamil | 0B95 0B82, features abvm and mark off | no attachment at all |
| 5 | Taml | Tamil | 25CC 0B82 | on a typed dotted circle |
| 6 | Latn | Latin | 0078 0301 | the corpus case, short |
| 7 | Latn | Latin | 0078 0301, feature mark off | no attachment |
| 8 | Latn | Latin | 0061 0301 | another base |
| 9 | Latn | Tamil | 0B95 0B82 | the Tamil text shaped as Latin (the default shaping) |
| 10 | Taml | Latin | 0078 0301 | the Latin text shaped as Tamil |

Please also list any glyph in the five north Indic pack fonts and the Malayalam, Telugu and Kannada fonts that is a
GDEF mark with a non-zero advance. For one of them, give a short input where a mark lookup attaches it.

## Q4. An offset given before the attachment

Seen in the corpus: the Kannada nukta U+0CBC (`LiPi-Sans-Kannada.woff2`, glyph 58) after Tha (`0CA5 0CBC`) ends at
`-104, 0`. In this font an 'abvm' chained rule (into a SinglePos) seems to move the nukta down 98 units before the
'abvm' MarkToBase lookup attaches it. The anchors alone give `-104, 0`.

We read this as: the attachment places the mark by its anchors and replaces the earlier offset.

| # | Input | What it probes |
|---|---|---|
| 1 | 0CA5 0CBC | the corpus case |
| 2 | 0CA5 0CBC, feature abvm off | no 'abvm' at all |
| 3 | 0CA2 0CBC | another base (corpus: −107, 0) |
| 4 | 0C9D 0CCD 0CA5 0CBC | after a conjunct |
| 5 | 0CA5 0CBC 0CC1 | with a vowel sign after |
| 6 | 25CC 0CBC | on a typed dotted circle |

If you can, also say which lookup gives the −98 and in which feature, and whether any other pack font has a placement
lookup that runs on a mark before a lookup that attaches it.

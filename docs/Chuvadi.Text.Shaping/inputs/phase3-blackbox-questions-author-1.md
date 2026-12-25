# Black-box questions for the test chat: Malayalam, three cases the specs don't settle (D-415, phase 3)

From the D-415 author chat, 14 December 2026, through the coordinator (please number it in the Bench sequence). Phase
3 drop 1 matches every Malayalam syllable, word and old-tag line. Three of its rules rest on what the corpus shows
rather than on a spec, and the corpus has few lines for them. Please probe them so the rules rest on more than that.

Same setup as phase 2: HarfBuzz 15.0.0 through uharfbuzz 0.57.0, the D-68 feature set, default language, LTR, script
`Mlym`, cluster level 0. Run every input with both fonts:
- the pack's `LiPi-Sans-Malayalam.woff2` (`648cfe11e841ba617453a3b3c59a3a9973212d02290ab21a28a14257ba6fcc78`, mlm2);
- the fixture's `LiPi-Sans-Malayalam-OldTags.ttf` (`d55ad3f2273870cd36fb1e44a782310f0b3068745f02af134c438889d7952c40`,
  mlym).

For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- whether a dotted circle was inserted, and where;
- the per-character view with glyph names, as in statement 6.

Then give the general rule you see. Behaviour only, please, and add any controls you need.

## P3-A1. Two pre-base vowel signs in one syllable

The corpus has one line: U+0D09 U+0D48 U+0D46, where the e (U+0D46) comes out before the ai (U+0D48). Is the order
always reversed, or does it depend on the base or the signs?

| # | Input | What it probes |
|---|---|---|
| 1 | 0D15 0D46 0D48 | e, ai on a consonant |
| 2 | 0D15 0D48 0D46 | ai, e |
| 3 | 0D15 0D46 0D47 0D48 | three |
| 4 | 0D09 0D46 0D48 | on a vowel, the other order from the corpus line |
| 5 | 0D32 0D4D 0D15 0D46 0D48 | after a half form (La) |
| 6 | 0D15 0D4D 0D30 0D46 0D48 | with the pre-base Ra |
| 7 | 0D15 0D4D 0D15 0D46 0D48 | with a standalone halant before the base |
| 8 | 0D15 0D46 | one (control) |

## P3-A2. Where a pure killer goes

The corpus shows U+0D3B and U+0D3C after a below-base La and before a post-base Va or Ya, before U+0D3E and U+0D57,
and on a dotted circle after an avagraha. Please confirm, and show the cases it doesn't have.

| # | Input | What it probes |
|---|---|---|
| 1 | 0D15 0D3C | killer alone on a consonant (control) |
| 2 | 0D15 0D4D 0D32 0D3C | after a below-base La |
| 3 | 0D15 0D4D 0D2F 0D3C | before a post-base Ya |
| 4 | 0D15 0D4D 0D30 0D3C | with the pre-base Ra |
| 5 | 0D15 0D3C 0D41 | killer, then u (a below sign) |
| 6 | 0D15 0D41 0D3C | u, then killer |
| 7 | 0D15 0D3C 0D46 | killer, then e (pre-base) |
| 8 | 0D15 0D3B 0D3C | two killers |
| 9 | 0D15 0D3C 0D02 | killer, then anusvara |
| 10 | 0D15 0D02 0D3C | anusvara, then killer |
| 11 | 0D4E 0D15 0D3C | dot reph and killer |
| 12 | 0D30 0D4D 0D15 0D3C | Ra + Virama (reph or not) and killer |
| 13 | 0D3D 0D3B | on an avagraha (control: the corpus has a circle) |
| 14 | 0D7B 0D3C | on a chillu |

## P3-A3. Dot reph U+0D4E cases the corpus doesn't have

The corpus shows the dot reph over a following consonant, independent vowel or digit, on a circle when a halant or
nothing follows, and after that halant and its joiner.

| # | Input | What it probes |
|---|---|---|
| 1 | 0D4E 0D15 0D4D 0D15 | over a conjunct: where it lands |
| 2 | 0D4E 0D15 0D4D 0D2F | before a post-base Ya |
| 3 | 0D4E 0D15 0D4D 0D30 | with the pre-base Ra |
| 4 | 0D4E 0D4E 0D15 | two dot rephs |
| 5 | 0D4E 200D 0D15 | ZWJ between |
| 6 | 0D4E 200C 0D15 | ZWNJ between |
| 7 | 0D4E 0D7B | before a chillu |
| 8 | 0D4E 25CC | before a typed dotted circle |
| 9 | 0D4E 00A0 | before a no-break space |
| 10 | 0D4E 0D15 0D46 | with a pre-base vowel sign |
| 11 | 0D15 0D4E | after a consonant, at the end |

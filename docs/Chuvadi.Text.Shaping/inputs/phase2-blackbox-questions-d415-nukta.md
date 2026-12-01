# Black-box questions for the test chat: the Odia base nukta before halant + consonant (D-415)

From the D-415 author chat, 27 November 2026, through the coordinator (please number it in the Bench sequence). Thank
you for `phase2-blackbox-statement-6.md`. J4 5 to 9 showed that with i or ai, the i or the ai's U+0B56 part goes
between Ddha and the nukta of Rha + halant + Ja, while e, o and au don't.

A few other signs and the reph might land in the same place, and statement 6 didn't test them:
- the candrabindu U+0B01;
- the newer top signs U+0B53, U+0B54 and U+0B55;
- a reph in front of Rha.

Nor did it test other bases with a nukta, or other consonants after the halant. I need to know which of these come
between the base and its nukta.

Same setup as before: HarfBuzz 15.0.0 through uharfbuzz 0.57.0, the D-68 feature set, default language, LTR, script
`Orya`, cluster level 0, and the unwrapped Odia font
`44719d51449f91ea802f843bcbb3bdc6e00c6cb9763434276239376b60d4c486`.

For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- whether a dotted circle was inserted, and where;
- the per-character view with glyph names, as in statement 6.

Then give the general rule you see. Behaviour only, please, and add any controls you need.

## N1. Other signs after Rha + halant + Ja

| # | Input | What it probes |
|---|---|---|
| 1 | 0B5D 0B4D 0B1C 0B01 | candrabindu |
| 2 | 0B22 0B3C 0B4D 0B1C 0B01 | 1, decomposed |
| 3 | 0B5D 0B4D 0B1C 0B53 | U+0B53 |
| 4 | 0B5D 0B4D 0B1C 0B54 | U+0B54 |
| 5 | 0B5D 0B4D 0B1C 0B55 | U+0B55 |
| 6 | 0B5D 0B4D 0B1C 0B3F 0B01 | i + candrabindu |
| 7 | 0B5D 0B01 | candrabindu on Rha, no halant + consonant (control) |

## N2. A reph in front of Rha

| # | Input | What it probes |
|---|---|---|
| 1 | 0B30 0B4D 0B5D | reph + Rha |
| 2 | 0B30 0B4D 0B5D 0B4D 0B1C | reph + Rha + halant + Ja |
| 3 | 0B30 0B4D 0B5D 0B4D 0B1C 0B3F | 2 with i |
| 4 | 0B30 0B4D 0B22 0B3C 0B4D 0B1C | 2, decomposed |

## N3. Other nukta bases and other consonants after the halant, with i

| # | Input | What it probes |
|---|---|---|
| 1 | 0B5C 0B4D 0B1C 0B3F | Rra + halant + Ja + i |
| 2 | 0B5C 0B4D 0B1C 0B48 | Rra + halant + Ja + ai |
| 3 | 0B5F 0B4D 0B1C 0B3F | Yya + halant + Ja + i |
| 4 | 0B15 0B3C 0B4D 0B37 0B3F | Ka + nukta + halant + Ssa + i |
| 5 | 0B5D 0B4D 0B30 0B3F | Rha + halant + Ra (ra-phala) + i |
| 6 | 0B5D 0B4D 0B2F 0B3F | Rha + halant + Ya + i |
| 7 | 0B5D 0B4D 0B1C 0B4D 0B30 0B3F | Rha + halant + Ja + halant + Ra + i |
| 8 | 0B5D 0B3F | Rha + i, no halant + consonant (control) |

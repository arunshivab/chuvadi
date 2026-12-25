# Black-box questions for the test chat: Telugu and Kannada (D-415, phase 3)

From the D-415 author chat, 14 December 2026, through the coordinator (please number it in the Bench sequence). Phase
3 drop 3 matches every Telugu and Kannada syllable. A few word lines are left that no spec or statement settles, and
two of its rules rest on the corpus alone. Please probe them.

Same setup as before: HarfBuzz 15.0.0 through uharfbuzz 0.57.0, the D-68 feature set, default language, LTR, cluster
level 0. Script `Telu` with the pack's `LiPi-Sans-Telugu.woff2`
(`626f4847a387ee19bd3d17514d516f94f7b14293b253307bf9520ecb9376e7a6`), script `Knda` with `LiPi-Sans-Kannada.woff2`
(`a0190229d44c3959a287e19deb0667cbe8ce0229836c1bc0afc45d960461e0a1`).

For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- whether a dotted circle was inserted, and where;
- the per-character view with glyph names, as in statement 6.

Then give the general rule you see. Behaviour only, please, and add any controls you need.

## P3-A4. Ra + halant + ZWJ + consonant

MS-TELU and MS-KNDA say only that a ZWJ after an initial Ra + halant stops the reph. The corpus shows the two scripts
differently: Telugu `0C30 0C4D 200D 0C15` gives Ka first, then a glyph after it (716), one cluster; Kannada
`0CB0 0CCD 200D 0C95` keeps Ra first, the ZWJ, then a Ka form (104), one cluster. Elsewhere (Ka + halant + ZWJ + Kha)
the consonant after the ZWJ is the base, as in the north scripts (statement 4 H1).

| # | Input | What it probes |
|---|---|---|
| 1 | 0C30 0C4D 200D 0C15 | Telugu, the corpus case |
| 2 | 0C30 0C4D 200D 0C15 0C3F | with a vowel sign |
| 3 | 0C30 0C4D 200D 0C15 0C4D 0C37 | with a below-base Ssa after |
| 4 | 0C30 0C4D 200C 0C15 | ZWNJ instead |
| 5 | 0C30 0C4D 0C15 | no joiner (control) |
| 6 | 0C15 0C4D 200D 0C30 | Ra after the ZWJ |
| 7 | 0CB0 0CCD 200D 0C95 | Kannada, the corpus case |
| 8 | 0CB0 0CCD 200D 0C95 0CBF | with a vowel sign |
| 9 | 0CB0 0CCD 200C 0C95 | ZWNJ instead |
| 10 | 0CB0 0CCD 0C95 | no joiner (control) |

Please also say which features formed glyphs 716 (Telugu) and 104 (Kannada).

## P3-A5. A halant on the dotted circle, then two consonants

Statement 7 K1 found that the circle takes one consonant after its halant, and a further halant + consonant ends the
syllable. Three Kannada lines and one Telugu line take both, e.g. `0CCD 0CB6 0CCD 0CDE 0C83` (circle, Sha form, then
glyph 416, all cluster 0) and `0C4D 0C31 0C4D 0C2B 0C3F` (circle, i, Rra form, glyph 952).

| # | Input | What it probes |
|---|---|---|
| 1 | 0CCD 0CB6 0CCD 0CDE | the corpus case, without the visarga |
| 2 | 0CCD 0CB6 0CCD 0CB5 | Sha, Va |
| 3 | 0CCD 0C95 0CCD 0C95 | Ka, Ka |
| 4 | 0CCD 0CB6 0CCD 0CB6 0CCD 0CB6 | three |
| 5 | 0CCD 0CB6 | one (control) |
| 6 | 0C4D 0C31 0C4D 0C2B | Telugu Rra, Pha |
| 7 | 0C4D 0C15 0C4D 0C37 | Telugu Ka, Ssa |
| 8 | 0C4D 0C37 0C4D 0C37 0C3F | Telugu Ssa, Ssa, i |

## P3-A6. Sign order on a dotted circle (Telugu)

`0C7D 0C55 0C3C 0C61` gives the circle, then U+0C55, then the nukta U+0C3C. We put the nukta first.

| # | Input | What it probes |
|---|---|---|
| 1 | 0C55 0C3C | length mark, nukta |
| 2 | 0C3C 0C55 | nukta, length mark |
| 3 | 0C15 0C55 0C3C | on a consonant |
| 4 | 0C15 0C3F 0C3C | i, nukta on a consonant |
| 5 | 0C3F 0C3C | i, nukta on a circle |

## P3-A7. Kannada U+0CF1 and U+0CF2 with other signs

The corpus shows a vowel sign after either going on a dotted circle. We treat them like the avagraha: they take the
signs after them except vowel signs. Please check the other signs.

| # | Input | What it probes |
|---|---|---|
| 1 | 0CF1 0C82 | anusvara |
| 2 | 0CF1 0C83 | visarga |
| 3 | 0CF2 0C81 | candrabindu |
| 4 | 0CF1 0CBC | nukta |
| 5 | 0CF1 0CCD | halant |
| 6 | 0CF1 0CCD 0C95 | halant + consonant |
| 7 | 0CF1 0CC1 | vowel sign (control: circle) |

## P3-A8. ZWNJ, then a candrabindu (Kannada)

`0CA2 0C82 0CF3 200C 0C81` puts the circle and U+0C81 in the ZWNJ's cluster (3). We put them in cluster 0.

| # | Input | What it probes |
|---|---|---|
| 1 | 0CA2 0C82 0CF3 200C 0C81 | the corpus case |
| 2 | 0CA2 0C82 200C 0C81 | one modifier before the ZWNJ |
| 3 | 0CA2 200C 0C81 | none |
| 4 | 0CA2 0C82 0CF3 0C81 | no ZWNJ (control) |

# Black-box questions for the test chat: what D-415 is still unsure of (phase 3)

From the D-415 author chat, 14 December 2026, through the coordinator (D-514; please number it in the Bench sequence).
Statements 9 and 10 settled the questions in author-1 and author-2. Left are the rules that rest on a decision, a
spec table, or one script's data applied to others, and one open row. Each group names the rule it would confirm or
change.

Same setup as statements 9 to 11: HarfBuzz 15.0.0 through uharfbuzz 0.57.0, the D-68 feature set, default language, LTR,
cluster level 0. Fonts:
- **South:** from `d415-phase3-south-fonts.zip` (`a4eac339…`): Malayalam `LiPi-Sans-Malayalam.woff2` (mlm2) and
  `LiPi-Sans-Malayalam-OldTags.ttf` (mlym), Tamil `LiPi-Sans-Tamil.woff2`, Telugu `LiPi-Sans-Telugu.woff2`, Kannada
  `LiPi-Sans-Kannada.woff2`.
- **North:** the statement-7 fonts (Devanagari `2901c438…`, Gujarati `3a863a0c…`, Bengali `8903cf05…`, Odia `44719d51…`).

Where a row says "Malayalam", please run both Malayalam fonts. For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- whether a dotted circle was inserted, and where;
- the per-character view with glyph names.

Then give the general rule you see, plus any controls you need. Behaviour only, please. Where a form comes from a feature,
naming the feature, as in statement 10, helps a lot.

## P3-A9. Signs after Kannada U+0CF3 (statement 10 P3-A8 row 4)

After U+0CF3 the candrabindu went on a circle; after the anusvara it didn't. Which signs may follow U+0CF3, and may
U+0CF3 follow them?

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Kannada | `0C95 0CF3 0C81` | candrabindu after U+0CF3, no anusvara |
| 2 | Kannada | `0C95 0CF3 0C82` | anusvara after U+0CF3 |
| 3 | Kannada | `0C95 0CF3 0C83` | visarga after U+0CF3 |
| 4 | Kannada | `0C95 0CF3 0CF3` | two |
| 5 | Kannada | `0C95 0C81 0CF3` | U+0CF3 after a candrabindu |
| 6 | Kannada | `0C95 0C83 0CF3` | U+0CF3 after a visarga |
| 7 | Kannada | `0C95 0CF3 0CBC` | nukta after U+0CF3 |
| 8 | Kannada | `0C95 0CF3 0CC1` | vowel sign after U+0CF3 |
| 9 | Kannada | `0C95 0C82 0C83` | anusvara, visarga (control) |

## P3-A10. A halant after an avagraha, in the other scripts (R-TS-0096)

Statement 10 P3-A7 control 7 showed a Kannada avagraha + halant + Ka going on a circle. We apply that to every
avagraha, but not to the Bindu letters U+09FC, U+0C80 and U+0D04, which we treat as taking vowel signs (statement 5
S5-1 8, 9; R-TS-0091).

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Devanagari | `093D 094D 0915` | avagraha + halant + Ka |
| 2 | Bengali | `09BD 09CD 0995` | the same |
| 3 | Gujarati | `0ABD 0ACD 0A95` | the same |
| 4 | Odia | `0B3D 0B4D 0B15` | the same |
| 5 | Malayalam | `0D3D 0D4D 0D15` | the same |
| 6 | Telugu | `0C3D 0C4D 0C15` | the same |
| 7 | Devanagari | `093D 094D` | avagraha + halant alone |
| 8 | Devanagari | `093D 200D 0915` | avagraha + ZWJ + Ka |
| 9 | Kannada | `0CBD 200D 0C95` | the same in Kannada |
| 10 | Bengali | `09FC 09CD 0995` | Bindu letter + halant + Ka |
| 11 | Kannada | `0C80 0CCD 0C95` | the same |
| 12 | Malayalam | `0D04 0D4D 0D15` | the same |
| 13 | Malayalam | `0D04 0D3E` | U+0D04 + aa (does it take a vowel sign, like U+0C80?) |
| 14 | Malayalam | `0D04 0D46` | U+0D04 + pre-base e |

## P3-A11. Ra + halant + ZWJ outside Telugu and Kannada (R-TS-0092 scope)

We apply statement 10 P3-A4 only to Telugu and Kannada. In Malayalam and Tamil the consonant after halant + ZWJ is
still the base (R-TS-0065). Please check that, and the Telugu reph-with-ZWJ before a non-consonant base.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Malayalam | `0D30 0D4D 200D 0D15` | Ra + H + ZWJ + Ka |
| 2 | Malayalam | `0D30 0D4D 200D` | at the end |
| 3 | Malayalam | `0D15 0D4D 200D 0D15` | Ka + H + ZWJ + Ka (control) |
| 4 | Tamil | `0BB0 0BCD 200D 0B95` | Ra + H + ZWJ + Ka |
| 5 | Tamil | `0BB0 0BCD 200D` | at the end |
| 6 | Telugu | `0C30 0C4D 200D 0C05` | before an independent vowel |
| 7 | Telugu | `0C30 0C4D 200D 00A0` | before NBSP |
| 8 | Telugu | `0C30 0C4D 200D 0C66` | before a digit |
| 9 | Kannada | `0CB0 0CCD 200D 0C85` | Kannada, before an independent vowel |

## P3-A12. 'blwf' on a consonant before the base (R-TS-0089)

In Telugu and Kannada we apply 'blwf' only after the base, from corpus lines whose base was a consonant with no
below-base form. Please confirm with more shapes, and show which feature forms each glyph.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Telugu | `0C15 0C4D 0C37 0C4D 0C59` | Ka, Ssa, then Dza (U+0C59) |
| 2 | Telugu | `0C37 0C4D 0C59` | Ssa + Dza |
| 3 | Telugu | `0C37 0C4D 0C59 0C3F` | with i |
| 4 | Telugu | `0C15 0C4D 0C5D` | Ka + U+0C5D |
| 5 | Kannada | `0C95 0CCD 0CB7 0CCD 0CDD` | Ka, Ssa, then U+0CDD |
| 6 | Kannada | `0CB7 0CCD 0CDD` | Ssa + U+0CDD |
| 7 | Kannada | `0C95 0CCD 0CDE` | Ka + U+0CDE |
| 8 | Telugu | `0C15 0C4D 0C37` | Ka + Ssa (control: Ssa after the base) |

## P3-A13. Signs the spec tables don't list (R-TS-0079, R-TS-0088)

MS-TELU doesn't list U+0C62, U+0C63; we place them like Kannada's U+0CE2, U+0CE3 (before the below-base consonants).
MS-MLYM doesn't list U+0D44, U+0D62, U+0D63; we place them with the other below signs (after the post-base consonants).

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Telugu | `0C15 0C4D 0C37 0C62` | vocalic l and a below-base Ssa |
| 2 | Telugu | `0C15 0C62 0C3F` | vocalic l, i |
| 3 | Telugu | `0C15 0C3F 0C62` | i, vocalic l |
| 4 | Telugu | `0C15 0C62 0C43` | vocalic l, vocalic r (AfterSub) |
| 5 | Telugu | `0C15 0C43 0C62` | vocalic r, vocalic l |
| 6 | Malayalam | `0D15 0D4D 0D2F 0D44` | rr sign and a post-base Ya |
| 7 | Malayalam | `0D15 0D4D 0D2F 0D62` | vocalic l and a post-base Ya |
| 8 | Malayalam | `0D15 0D62 0D3E` | vocalic l, aa |
| 9 | Malayalam | `0D15 0D3C 0D62` | killer, vocalic l |
| 10 | Malayalam | `0D15 0D4D 0D32 0D63` | vocalic ll and a below-base La |

## P3-A14. Kannada length marks and the nukta (R-TS-0094 scope)

In Telugu a length mark goes in front of the nukta (statement 10 P3-A6). We do that in Telugu only.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Kannada | `0C95 0CBC 0CD5` | nukta, length mark |
| 2 | Kannada | `0C95 0CD5 0CBC` | length mark, nukta |
| 3 | Kannada | `0C95 0CBC 0CD6` | nukta, ai length mark |
| 4 | Kannada | `0C95 0CD6 0CBC` | ai length mark, nukta |
| 5 | Kannada | `0CBC 0CD5` | on a circle |
| 6 | Telugu | `0C15 0C3C 0C55 0C3F` | Telugu: nukta, length mark, i |

## P3-A15. The circle and placeholders with post-base and pre-base forms (R-TS-0093)

Statement 10 P3-A5 showed below-base forms. We also take a post-base form (when no further halant + consonant follows),
on an inserted circle, a typed circle or a placeholder, in every script.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Malayalam | `0D4D 0D2F` | halant + Ya (post-base) on the circle |
| 2 | Malayalam | `0D4D 0D15 0D4D 0D2F` | Ka, then post-base Ya |
| 3 | Malayalam | `0D4D 0D30` | the pre-base Ra on the circle |
| 4 | Malayalam | `00A0 0D4D 0D2F` | NBSP + halant + Ya |
| 5 | Tamil | `0BCD 0B95` | Tamil halant + Ka on the circle |
| 6 | Devanagari | `00A0 094D 0930 094D 092F` | NBSP, rakaar, then Ya |
| 7 | Odia | `00A0 0B4D 0B2C 0B4D 0B2F` | NBSP, subjoined Ba, then Ya |
| 8 | Kannada | `25CC 0CCD 0CB6 0CCD 0C95` | typed circle + two subjoined |

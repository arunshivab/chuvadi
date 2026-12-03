# Black-box questions for the test chat, round 6: Bengali and Odia leftovers (Text.Shaping phase 2)

From the Text.Shaping chat, 26 November 2026. Round 5 (S5-1 to S5-5) came from the D-415 author chat. This round covers
the word lines left in this chat's own rules, the syllable grammar and the feature stages: about a dozen Bengali and
Odia words in four groups.

Same setup as before: HarfBuzz 15.0.0 through uharfbuzz 0.57.0, the D-68 feature set, default language, cluster level 0,
and the unwrapped fonts:
- Bengali `8903cf05d96d2ab19eed11edbbf21a848d3974a282b5fe672e4d7c3c63cfd647`
- Odia `44719d51449f91ea802f843bcbb3bdc6e00c6cb9763434276239376b60d4c486`

For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- whether a dotted circle was inserted, and where;
- the order the characters ended up in, from a second shaping at per-character cluster level, saying which source
  character each glyph came from wherever a glyph merges several;
- where a glyph is a conjunct, phala, reph, half or other form, its glyph name.

Then give the general rule you see for each group. Behaviour only, please.

## J1. Bengali: a consonant with a nukta after a halant

H7 showed that after Ka + halant, Yya, Rra and Rha (precomposed or spelled with U+09BC) take no phala or conjunct: the
halant stays visible and the letter starts a new syllable. H7 only had Ka before the halant, and only those three
letters after it. I need to know whether the split depends on the consonant before the halant, on the letter after it,
or on whether the font has a conjunct for the pair, and whether a reph changes it.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Bengali | 099A 09CD 09A8 | Ca + halant + Na, no nukta (for reference) |
| 2 | Bengali | 099A 09CD 09A8 09BC | Ca + halant + Na + nukta |
| 3 | Bengali | 0995 09CD 09A8 09BC | Ka + halant + Na + nukta (Ka as in H7) |
| 4 | Bengali | 09B8 09CD 09DD | Sa + halant + Rha |
| 5 | Bengali | 09B8 09CD 09A2 09BC | Sa + halant + Ddha + nukta (the decomposed spelling of 4) |
| 6 | Bengali | 09B8 09CD 09DD 09C8 | 4 with the ai-sign |
| 7 | Bengali | 0995 09CD 09DD 09C8 | H7.6 with the ai-sign |
| 8 | Bengali | 09B2 09CD 09DC | La + halant + Rra |
| 9 | Bengali | 09B2 09CD 09DC 09BC | 8 with a second nukta |
| 10 | Bengali | 09A8 09CD 09A0 09BC | Na + halant + Ttha + nukta |
| 11 | Bengali | 09AF 09CD 09AD 09BC | Ya + halant + Bha + nukta |
| 12 | Bengali | 09B6 09CD 09AF | Sha + halant + Ya (ya-phala, for reference) |
| 13 | Bengali | 09B6 09CD 09AF 09CD 09AD 09BC | Sha + halant + Ya + halant + Bha + nukta |
| 14 | Bengali | 09B0 09CD 09AB | Ra + halant + Pha (reph, for reference) |
| 15 | Bengali | 09B0 09CD 09AB 09BC | Ra + halant + Pha + nukta: does the reph stay? |
| 16 | Bengali | 09F0 09CD 09AB 09BC | 15 with the Assamese Ra (U+09F0) |

## J2. Bengali init after a joiner at the start

The `init` feature applies to a pre-base vowel sign at the start of a word. I need to know whether a joiner in front of
the syllable stops it.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Bengali | 09AE 09CB | Ma + o-sign (for reference) |
| 2 | Bengali | 200D 09AE 09CB | ZWJ first |
| 3 | Bengali | 200C 09AE 09CB | ZWNJ first |
| 4 | Bengali | 0020 200D 09AE 09CB | space, then ZWJ |
| 5 | Bengali | 0995 200D 09AE 09CB | a consonant, then ZWJ |
| 6 | Bengali | 200D 0995 09C7 | ZWJ, then Ka + e-sign |
| 7 | Bengali | 0020 09AE 09CB | space, no joiner (for reference) |

## J3. A form that depends on what comes before the syllable

The specs say the basic features apply "to the cluster or a relevant portion of the cluster". In these inputs a syllable
seems to shape differently depending on the syllable before it.

Bengali, Assamese Wa (U+09F1) + halant + ZWJ + La:

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Bengali | 09F1 09CD 200D 09B2 | on its own |
| 2 | Bengali | 09F1 09CD 09B2 | no ZWJ (for reference) |
| 3 | Bengali | 0020 09F1 09CD 200D 09B2 | after a space |
| 4 | Bengali | 0995 09F1 09CD 200D 09B2 | after a consonant |
| 5 | Bengali | 0995 09C7 09F1 09CD 200D 09B2 | after a consonant + e-sign |
| 6 | Bengali | 0995 09BE 09F1 09CD 200D 09B2 | after a consonant + aa-sign |
| 7 | Bengali | 0995 09BF 09F1 09CD 200D 09B2 | after a consonant + i-sign |

Odia, a vowel sign + halant, then Ra:

| # | Font | Input | What it probes |
|---|---|---|---|
| 8 | Odia | 0B1B 0B4D 0B30 | Chha + halant + Ra (for reference) |
| 9 | Odia | 0B1B 0B41 0B4D | Chha + u-sign + halant |
| 10 | Odia | 0B1B 0B41 0B4D 0B30 | 9, then Ra: which syllable does Ra start or join? |
| 11 | Odia | 0B1B 0B41 0B4D 0B30 0B4D 200D 0B1B | 10, then halant + ZWJ + Chha |
| 12 | Odia | 0B15 0B41 0B4D 0B15 | Ka + u-sign + halant + Ka |

## J4. Single cases that no group explains yet

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Bengali | 09A4 09CD 09B7 09CD 09AC 09BF | Ta + halant + Ssa + halant + Ba + i-sign |
| 2 | Bengali | 09BC 09A4 09CD 09B7 09CD 09AC 09BF | 1 after a lone nukta |
| 3 | Bengali | 09A2 0981 | Ddha + candrabindu |
| 4 | Bengali | 09AC 09BF 09A2 0981 | 3 after Ba + i-sign |
| 5 | Odia | 0B5D 0B4D 0B1C | Rha + halant + Ja |
| 6 | Odia | 0B22 0B3C 0B4D 0B1C | the decomposed spelling of 5 |
| 7 | Odia | 0B5D 0B4D 0B1C 0B48 | 5 with the ai-sign |
| 8 | Odia | 0B71 0B5D 0B4D 0B1C 0B48 | 7 after Wa (U+0B71) |
| 9 | Odia | 0B16 0B4D 200C 0B71 0B5D 0B4D 0B1C 0B48 | 8 after Kha + halant + ZWNJ |

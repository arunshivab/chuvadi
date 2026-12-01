# Black-box questions for the test chat, round 4: joiners, other bases and sign order (Text.Shaping phase 2)

From the Text.Shaping chat, 2026-11-17. Thank you for `phase2-blackbox-statement-3.md`. With it, every syllable line in
all five scripts matches, apart from four Gujarati lines that wait on the F1 answers. 73 of your 75 outputs match, and
the two that don't are the halant + ZWJ cases G8.1 and G8.3. Both turn on how joiners behave while the font's lookups
match, which no statement covers yet.

The word lines that are left fall into ten more classes. Same setup as before: HarfBuzz 15.0.0 through uharfbuzz 0.57.0,
the D-68 feature set, default language, cluster level 0, and the unwrapped fonts:
- Devanagari `2901c438336ef160a7c0de50cdc9150fda8d72603030c07e08dd9c3ea83693f6`
- Gujarati `3a863a0c99fd60d94518dd6eb5683000c38085906bb039cdf6f1b23e6442a9f9`
- Gurmukhi `38175231caed78002d01235cd2ff70cb12b9677f1e270f54cee54f27c78061ec`
- Bengali `8903cf05d96d2ab19eed11edbbf21a848d3974a282b5fe672e4d7c3c63cfd647`
- Odia `44719d51449f91ea802f843bcbb3bdc6e00c6cb9763434276239376b60d4c486`

H1 also uses `Carlito-Regular.ttf`, `f6418f708baede9789daef5d458c0f53d2a888af9820e8062934e504fedc6595`, script `Latn`.
It's in the zip with this file.

For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- whether a dotted circle was inserted, and where;
- the order the characters ended up in, from a second shaping at per-character cluster level, saying which source
  character each glyph came from wherever a glyph merges several.

Then give the general rule you see for each group. Behaviour only, please.

## H1. Joiners while a lookup matches

In G8.1 the half form became its `.alt` variant with a ZWJ between it and Ja. In G8.3 the halant disappeared and Tha took
its below-base glyph with a ZWJ between them. In G8.2, though, the KSSA conjunct did not form across the ZWJ. I need to
know when a joiner is looked past and when it blocks.

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Carlito | 0066 0069 | f + i (the fi ligature, for reference) |
| 2 | Carlito | 0066 200D 0069 | f + ZWJ + i |
| 3 | Carlito | 0066 200C 0069 | f + ZWNJ + i |
| 4 | Devanagari | 095B 094D 091C | G8.1 without the ZWJ |
| 5 | Devanagari | 095B 094D 200C 091C | G8.1 with ZWNJ |
| 6 | Devanagari | 0915 094D 200D 0930 | Ka + halant + ZWJ + Ra (does Ra take its below form?) |
| 7 | Devanagari | 0915 094D 0937 | Ka + halant + Ssa, no joiner (KSSA, for reference) |
| 8 | Bengali | 09B8 09CD 09A5 | G8.3 without the ZWJ |
| 9 | Bengali | 09B8 09CD 200D 09A5 | G8.3 again, at per-character cluster level: which character became 251, 7 and 306? |
| 10 | Bengali | 0995 09CD 200D 09B0 | Ka + halant + ZWJ + Ra (ra-phala?) |
| 11 | Bengali | 0995 09CD 200D 09AF | Ka + halant + ZWJ + Ya (ya-phala?) |
| 12 | Bengali | 09A6 09CD 200D 0997 | Da + halant + ZWJ + Ga |
| 13 | Odia | 0B1E 0B4D 200D 0B15 0B01 | which consonant does the candrabindu go with? |

## H2. Halant + ZWNJ in the middle

The specs' syllable grammar lets a ZWNJ stand after a halant inside a syllable. Does the syllable go on past it?

| # | Font | Input |
|---|---|---|
| 1 | Devanagari | 0915 094D 200C 0937 093F |
| 2 | Bengali | 0995 09CD 200C 09B7 09BF |
| 3 | Gujarati | 0A95 0ACD 200C 0AB7 0ABF |
| 4 | Odia | 0B71 0B4D 200C 0B30 0B01 |
| 5 | Odia | 0B22 0B4D 0B5F 0B4D 200C 0B36 |
| 6 | Odia | 0B15 0B4D 200C 0B30 |

## H3. A joiner before other marks

Your G5 rule says a joiner between a base and its mark never gives a circle. G5 probed matras and modifiers. What about
these?

| # | Font | Input |
|---|---|---|
| 1 | Gurmukhi | 0A0A 200C 0A4D |
| 2 | Devanagari | 0915 200C 094D |
| 3 | Devanagari | 0915 200D 094D |
| 4 | Devanagari | 0915 200C 093C |
| 5 | Devanagari | 0915 200C 0951 |
| 6 | Gujarati | 0AB5 200C 0AFC |
| 7 | Gujarati | 0AB5 200C 0AFD |
| 8 | Gujarati | 0AAB 0A82 200C 0AE1 |

And where a ZWJ comes first, is the sign still positioned on the circle? Please give the offsets:

| # | Font | Input |
|---|---|---|
| 9 | Gurmukhi | 200D 0A42 |
| 10 | Odia | 200D 0B48 |
| 11 | Devanagari | 200D 0941 |

## H4. Other letters as bases

G1 showed digits are bases and Latin letters aren't. What about avagraha and the other letter-like signs?

| # | Font | Input |
|---|---|---|
| 1 | Devanagari | 093D 0902 |
| 2 | Bengali | 09BD 09FE |
| 3 | Gujarati | 0ABD 0AFE |
| 4 | Odia | 0B3D 0B01 |
| 5 | Odia | 0B3D 0B55 |
| 6 | Bengali | 09FC |
| 7 | Bengali | 09FC 0981 |
| 8 | Bengali | 0987 09FE 0983 |
| 9 | Bengali | 09D7 |
| 10 | Devanagari | 0950 0901 |

## H5. Shadda, nukta-above and Gurmukhi modifiers before a vowel sign

G3 showed a vowel sign after a modifier breaks the syllable in Devanagari. Is that the same for these?

| # | Font | Input |
|---|---|---|
| 1 | Gujarati | 0A9F 0AFB 0AC8 |
| 2 | Gujarati | 0A8F 0AFB 0AC1 |
| 3 | Gujarati | 0AA5 0AFB 0AE2 |
| 4 | Gujarati | 0A95 0AFD 0AC1 |
| 5 | Gurmukhi | 0A5C 0A01 0A40 |
| 6 | Gurmukhi | 0A15 0A02 0A41 |
| 7 | Gurmukhi | 0A15 0A70 0A40 |
| 8 | Gurmukhi | 0A15 0A71 0A3F |
| 9 | Bengali | 0995 0981 09C1 |

## H6. Gurmukhi yakash and udaat

| # | Input |
|---|---|
| 1 | 0A15 0A40 0A75 |
| 2 | 0A15 0A75 0A40 |
| 3 | 0A22 0A4D 0A2F 0A75 |
| 4 | 0A15 0A4D 0A2F |
| 5 | 0A15 0A51 0A01 |
| 6 | 0A15 0A01 0A51 |
| 7 | 0A17 0A02 0A51 |

## H7. Bengali precomposed nukta letters after a halant

| # | Input |
|---|---|
| 1 | 0995 09CD 09DF |
| 2 | 0995 09CD 09AF 09BC (the decomposed spelling of 1) |
| 3 | 0995 09CD 09AF (plain ya-phala, for reference) |
| 4 | 09A2 09CD 09DF 09CC |
| 5 | 0995 09CD 09DC |
| 6 | 0995 09CD 09DD |

## H8. Gujarati reph and modifiers

G6 put the reph after aa and u. G6.4 and G6.5 merged it with the anusvara, so the order isn't visible there. These signs
shouldn't merge:

| # | Input |
|---|---|
| 1 | 0AB0 0ACD 0A95 0A83 |
| 2 | 0AB0 0ACD 0A95 0ABE 0A83 |
| 3 | 0AB0 0ACD 0A95 0AFB |
| 4 | 0AB0 0ACD 0A95 0A81 |
| 5 | 0AB0 0ACD 0A95 0AC7 0A83 |

## H9. Odia Ra + halant + ZWJ, and the other Odia signs

| # | Input |
|---|---|
| 1 | 0B30 0B4D 200D 0B1B |
| 2 | 0B30 0B4D 200D 0B15 0B3F |
| 3 | 0B17 0B44 0B01 |
| 4 | 0B30 0B4D 0B16 0B44 |
| 5 | 0B15 0B53 |
| 6 | 0B15 0B4D 0B37 0B54 |

## H10. A modifier after a vedic sign (Gurmukhi and Devanagari)

| # | Font | Input |
|---|---|---|
| 1 | Gurmukhi | 0A17 0A02 200D 0A51 0A01 |
| 2 | Devanagari | 0915 0951 0902 |
| 3 | Devanagari | 0915 0952 0903 |

Please send one statement file, as before. F1 and F2 from the second question file are still open too; if they're easier
together, one file for all of it is fine.

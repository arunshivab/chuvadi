# Black-box questions for the test chat, round 3: word-level Indic behaviour (Text.Shaping phase 2)

From the Text.Shaping chat, 2026-11-16. The core now matches every syllable line for Devanagari, Bengali and Odia. The
remaining lines fall into a few behaviour classes that neither the Microsoft specs nor your first statement settle. I
need observed behaviour for each class so I can write the rule from it, not from the corpus.

Same setup as before: HarfBuzz 15.0.0 through uharfbuzz 0.57.0, the D-68 feature set, default language, cluster level
0, and the fonts from the earlier zip, unwrapped from WOFF2 as you did:
- Devanagari `2901c438336ef160a7c0de50cdc9150fda8d72603030c07e08dd9c3ea83693f6`
- Gujarati `3a863a0c99fd60d94518dd6eb5683000c38085906bb039cdf6f1b23e6442a9f9`
- Gurmukhi `38175231caed78002d01235cd2ff70cb12b9677f1e270f54cee54f27c78061ec`
- Bengali `8903cf05d96d2ab19eed11edbbf21a848d3974a282b5fe672e4d7c3c63cfd647`
- Odia `44719d51449f91ea802f843bcbb3bdc6e00c6cb9763434276239376b60d4c486`

Script set to Deva, Gujr, Guru, Beng or Orya to match. Per-character cluster level, as you used for Q1 20, helps wherever
order matters.

For each input, please give:
- the output in `glyph-id:cluster:x-advance:x-offset:y-offset`;
- in words, whether a dotted circle was inserted and where;
- in words, the order the characters ended up in.

Then give the general rule you see for each group. Behaviour only, please.

## G1. Digits as a base

Is a digit of the same script a base for a following mark? Your Q2 21 showed a Latin letter is not.

| # | Font | Input |
|---|---|---|
| 1 | Devanagari | 0967 0941 |
| 2 | Devanagari | 0966 0952 |
| 3 | Devanagari | 096F 0946 |
| 4 | Devanagari | 0968 0943 |
| 5 | Devanagari | 0031 0941 (ASCII digit one) |
| 6 | Gujarati | 0AEF 0AE2 |
| 7 | Gurmukhi | 0A69 0A02 |
| 8 | Bengali | 09E7 09C1 |
| 9 | Odia | 0B67 0B41 |

## G2. A nukta after a letter that already has one

| # | Font | Input |
|---|---|---|
| 1 | Devanagari | 0958 093C |
| 2 | Devanagari | 0915 093C 093C |
| 3 | Gurmukhi | 0A5E 0A3C |
| 4 | Bengali | 09DD 09BC |
| 5 | Odia | 0B5D 0B3C |

## G3. What may follow what after the base

Your Q2 showed that a second halant breaks a syllable but repeated matras don't. Which of these break?

| # | Font | Input | Order probed |
|---|---|---|---|
| 1 | Devanagari | 0915 0952 0941 | anudatta, then matra |
| 2 | Devanagari | 0915 0951 0941 | udatta, then matra |
| 3 | Devanagari | 0915 0902 0941 | anusvara, then matra |
| 4 | Devanagari | 0915 0903 0902 | visarga, then anusvara |
| 5 | Devanagari | 0915 094D 0941 | halant, then matra |
| 6 | Devanagari | 0915 0941 094D | matra, then halant |
| 7 | Devanagari | 0915 0941 094D 094D | matra, halant, halant |
| 8 | Gurmukhi | 0A2B 0A01 0A75 | adak bindi, then yakash |
| 9 | Gurmukhi | 0A2B 0A75 0A01 | yakash, then adak bindi |
| 10 | Bengali | 09A3 0983 0981 | visarga, then candrabindu (order kept or swapped?) |
| 11 | Bengali | 09A3 0981 0983 | candrabindu, then visarga |

## G4. Independent vowel + vowel sign

Some of these are listed as "Do Not Use" in the Unicode Standard (tables 12-1, 12-11, 12-17, 12-21, 12-23); others
aren't. Which get a dotted circle?

| # | Font | Input | In a "Do Not Use" table? |
|---|---|---|---|
| 1 | Devanagari | 0906 0945 | yes (= 0911) |
| 2 | Devanagari | 0905 0956 | yes (= 0976) |
| 3 | Devanagari | 0905 0946 | yes (= 0904) |
| 4 | Devanagari | 0905 093E | yes (= 0906) |
| 5 | Devanagari | 0913 0945 | no |
| 6 | Devanagari | 0905 0941 | no |
| 7 | Bengali | 0985 09BE | yes (= 0986) |
| 8 | Gurmukhi | 0A05 0A3E | yes (= 0A06) |
| 9 | Gujarati | 0A85 0ABE | yes (= 0A86) |
| 10 | Odia | 0B05 0B3E | yes (= 0B06) |

## G5. Joiners before marks

Your Q2 18 showed ZWJ + matra gets a circle. What about these?

| # | Font | Input |
|---|---|---|
| 1 | Devanagari | 0915 200C 093F |
| 2 | Devanagari | 0915 200C 0902 |
| 3 | Devanagari | 0915 200D 0902 |
| 4 | Gujarati | 0A99 200C 0A83 |
| 5 | Devanagari | 0906 200D 0940 |

## G6. Reph and the vowel signs after the base

Where does the reph go relative to each vowel sign or mark?

| # | Font | Input |
|---|---|---|
| 1 | Gujarati | 0AB0 0ACD 0A95 0ABE |
| 2 | Gujarati | 0AB0 0ACD 0A95 0AC1 |
| 3 | Gujarati | 0AB0 0ACD 0A95 0AC7 |
| 4 | Gujarati | 0AB0 0ACD 0A95 0A82 |
| 5 | Gujarati | 0AB0 0ACD 0A95 0ABE 0A82 |
| 6 | Devanagari | 0930 094D 0915 093E |
| 7 | Devanagari | 0930 094D 0915 0941 |
| 8 | Devanagari | 0930 094D 0915 0947 0902 |
| 9 | Bengali | 09B0 09CD 0995 09BE 0981 |
| 10 | Odia | 0B30 0B4D 0B15 0B3F |

## G7. Gurmukhi vowel signs and the post-base Ya (yakash form)

Does each sign come before or after the post-base Ya?

| # | Input |
|---|---|
| 1 | 0A1C 0A4D 0A2F 0A47 |
| 2 | 0A1C 0A4D 0A2F 0A48 |
| 3 | 0A1C 0A4D 0A2F 0A41 |
| 4 | 0A1C 0A4D 0A2F 0A40 |
| 5 | 0A1C 0A4D 0A2F 0A3F |
| 6 | 0A1C 0A4D 0A2F 0A02 |

## G8. Halant + ZWJ in the middle of a syllable (explicit half forms)

| # | Font | Input |
|---|---|---|
| 1 | Devanagari | 095B 094D 200D 091C |
| 2 | Devanagari | 0915 094D 200D 0937 |
| 3 | Bengali | 09B8 09CD 200D 09A5 |
| 4 | Bengali | 09AD 09CD 200D 0998 |
| 5 | Gujarati | 0A95 0ACD 200D 0AB7 |

## G9. Newer signs without a spec reorder class

| # | Font | Input |
|---|---|---|
| 1 | Odia | 0B24 0B4D 0B37 0B55 |
| 2 | Odia | 0B15 0B55 0B41 |
| 3 | Devanagari | 091F 0957 093A |
| 4 | Gujarati | 0A95 0AFA |
| 5 | Gujarati | 0A95 0AFD 0ACD |

Please send one statement file, as before.

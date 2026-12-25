# Black-box questions for the test chat: a ZWJ inside a ligature, by feature (Text.Shaping, phase 3, round 3)

From the Text.Shaping chat, 14 December 2026, through the coordinator. Please number it in the Bench sequence. It
follows statement 11. That statement shows two things:
- a ZWNJ is looked past only in 'calt' contexts;
- Telugu Ka + ZWJ + ai forms no Ka + e ligature (Q2 control 21), while Carlito's f + ZWJ + i does (control 12).

We now read this as: a ligature's components don't look past a ZWJ in the Indic syllable features (the basic forms and
'pres', 'abvs', 'blws', 'psts', 'haln'), and do elsewhere (R-TS-0109). Please check where the line is.

Same setup as statement 11:
- HarfBuzz 15.0.0, uharfbuzz 0.57.0;
- the D-68 features, default language, LTR, cluster level 0;
- the pack fonts at the statement-11 hashes.

Please give the output, the per-character view, and which feature and lookup made each ligature. Test-only modified
fonts are welcome, as in statement 11.

## Q5. A ZWJ between a ligature's components

| # | Font | Input | What it probes |
|---|---|---|---|
| 1 | Telugu | 0C15 200D 0C48 | the statement-11 case ('abvs' lookup 68) |
| 2 | Telugu | 0C15 0C48 | control |
| 3 | Telugu, lookup 68 moved from 'abvs' to 'liga' (modified) | 0C15 200D 0C48 | the same ligature under a global feature |
| 4 | Carlito, the fi lookup moved from 'liga' to 'psts' under script Telu (modified) | 0066 200D 0069 | the reverse |
| 5 | Bengali | 0995 200D 09CD 09B7 | a basic-form conjunct with the ZWJ before the halant |
| 6 | Devanagari | 0915 200D 093F | Devanagari classes its ZWJ as a mark |
| 7 | any Indic pack font with a 'ccmp' ligature | its two components with a ZWJ between them | a global feature inside Indic text |

Then please say which features let a ligature look past a ZWJ, and whether the ZWJ's GDEF class or the lookup flag
changes that, as you found for contexts in statement 11.

# Phase 3 report: the south Indic scripts

Phase 3 of design note v1: Malayalam, Tamil, Telugu and Kannada. Approved as option B (D-500), with the D-415 split
kept: the south-Indic category and position rules are the D-415 author's, everything else the Text.Shaping chat's.
Exit: all 19,641 syllables; Malayalam old tags 3,315 of 3,315; no north, Latin, cpsp-on or Devanagari old-tag line
that passes on main may fail. Words are phase 4.

Numbering: the D-415 author has trace entries R-TS-0079 to R-TS-0099, Rule 5 items 60 to 79 and the Bench question
files `phase3-blackbox-questions-author-<n>.md`; the Text.Shaping chat has R-TS-0100 on, items 80 on, and
`phase3-blackbox-questions-<n>.md`.

## Drop 1: Malayalam (D-415 author, items 60 to 69)

Base: main 9d6bafd (snapshot tree 3f89878286590c05ebc3ea3fa6e5a6cb2e4cca4e).

### Gate, before and after

| Set | Main 9d6bafd | Drop 1 |
|---|---|---|
| Malayalam syllables | 37 / 2,315 | **2,315 / 2,315** |
| Malayalam words | 183 / 1,000 | **1,000 / 1,000** |
| Malayalam old tags | 220 / 3,315 | **3,315 / 3,315** |
| Tamil, Telugu, Kannada syllables | 23, 36, 35 | unchanged |
| Tamil, Telugu, Kannada words | 180, 159, 147 | unchanged |
| North scripts, Latin, cpsp-on, Devanagari old tags | all 100% | all 100% |
| All syllables | 11,108 / 19,641 | 13,386 / 19,641 |
| All words | 6,521 / 9,852 | 7,338 / 9,852 |
| `--expect-lines` (syllables + words) | 17,629 | 20,724 |
| Byte-array parity | 36,594 / 36,594 | 36,594 / 36,594 |

No line of any set (syllables, words, old tags, cpsp) that matches on main fails after the drop.

### Rule 5 items

60. **Malayalam is shaped by the Indic engine** (R-TS-0079; MS-MLYM reorder classes and shaping features; UCD 18.0.0).
    Ra U+0D30 with the AfterMain reph; basic features nukt, akhn, rphf, pref, blwf, half, pstf, cjct; U+0D46 to
    U+0D48 pre-base; U+0D3E to U+0D44, U+0D57, U+0D62, U+0D63 AfterPost; U+0D4A to U+0D4C split into their two parts
    (also when the font maps the precomposed character); the chillus (Consonant_Dead) are consonants, which they
    already were. Decision inside it: U+0D44, U+0D62 and U+0D63, which the spec's table doesn't list, take the class
    of the other below signs (UCD Bottom, like U+0D41 to U+0D43).
61. **The pre-base reordering Ra** (R-TS-0080; MS-MLYM "Find base consonant", "Reorder pre-base reordering
    consonants"). A consonant with a 'pref' form after a halant is no base candidate; it and its halant take the
    PreBaseReorderingRa position (a new internal position after PostBaseConsonant); only the glyph 'pref' made moves
    before the base, to the pre-base matra's target or just before the main consonant. How to tell what 'pref' made:
    - (a) **built:** after the 'pref' stage, a glyph at that position that is still the nominal halant, Ra or Ra2 was
      not made by 'pref'. Pros: exact, no extra memory. Cons: a font whose 'pref' maps Ra to itself would be read as
      not forming it, which is what the spec wants anyway.
    - (b) the glyph's ligature flag. Cons: wrong with the pack font, whose 'pref' chain rule rewrites the halant and Ra
      to themselves inside a ligature context (syllable line 18203, Tha H Lla H Ra ri).
    - (c) record the glyph ids before 'pref' and compare. Cons: a scratch array per syllable for the same result as (a).
62. **A consonant form is a ligature even if the feature splits it again** (R-TS-0081; MS-MLYM "If these two glyphs
    form a ligature ... the consonant has the corresponding form"). The old Malayalam font's 'blwf' ligates La + Virama
    and then splits the ligature into Virama + La; La now counts as having a below-base form.
63. **Old tags: a post-base consonant takes its halant after it** (R-TS-0082; the MS-MLYM note "for fonts that support
    the old implementation, all features are applied to Consonant + Halant sequences"), as the below-base ones already
    did in Devanagari (R-TS-0068). The halant moves only when it has the consonant's position.
64. **The dot reph U+0D4E** (R-TS-0083; Unicode 18.0 chapter 12 "Dot Reph": analogous to <ra, virama>, rendered over
    the following consonant). It is the reph of the consonant, independent vowel or placeholder after it, placed as the
    reph is; otherwise its dotted circle goes after it and it is that circle's reph, after a halant and joiner on the
    circle. New internal class `Repha`. Decision inside it:
    - (a) **built:** an independent vowel or placeholder after it is its base too, as for Ra + Halant. Pros: the
      Unicode analogy; the corpus lines with a vowel or digit after it match. Cons: none seen.
    - (b) consonants only, as the Unicode text's wording says. Cons: three old-tag and three word lines fail.
65. **Malayalam pre-base matras go immediately before the main consonant, one glyph at a time** (R-TS-0084; MS-MLYM
    BeforeMain, "Reorder matras": "the glyph can be moved closer to the main consonant based on whether half-forms had
    been formed"). After half forms, which leave no standalone halant: the north rule (R-TS-0071) would leave the
    matra in front of the cluster, which 498 old-tag lines and 2 word lines show is wrong for Malayalam. Choice for two pre-base matras
    in one syllable:
    - (a) **built:** each moved in turn, so they end up reversed. Pros: matches the one corpus line (U+0D09 U+0D48
      U+0D46, in words and old tags) and the spec's per-glyph wording. Cons: it is one line; Bench question P3-A1.
    - (b) move them as a block, in logical order. Cons: that line fails in both sets, so the old-tag exit (3,315)
      is missed by one.
66. **Old tags: 'blwf' skips the consonants before the base outside Devanagari** (R-TS-0085, narrowing R-TS-0068).
    Under mlym, La + Virama before the base takes its half form (glyph 150), not the below-base one.
    - (a) **built:** by script: Devanagari keeps the half and post bits (statement 4 F1), the others the post bit
      only. Pros: every line in both old-tag sets. Cons: if it's the font after all, another old Malayalam or
      Devanagari font would differ (the same shape as item 56).
    - (b) by a font property. Cons: no font data found that tells the two apart.
67. **The Malayalam pure killers U+0D3B and U+0D3C are vowel signs for the syllable** (R-TS-0086; UCD Pure_Killer).
    Before, they had no case and fell to the Vedic class: a vowel sign after them broke the syllable. Now they take the
    vowel sign's slot, a vowel sign may follow, an avagraha takes none. Position, which MS-MLYM doesn't give:
    - (a) **built:** BeforePost, after the below-base consonants and before the post-base ones and the AfterPost
      signs. Pros: all 101 lines with a killer, in each of words and old tags. Cons: a reading of what was
      observed, not of a spec; Bench P3-A2.
    - (b) the UCD Top position (AboveBase). Cons: six lines fail in each set (the killer before a below-base La).
    - (c) AfterPost with the other signs, in logical order. Cons: five lines fail in each set (U+0D57 + killer).
68. **Internal only:** the IndicPosition values after PostBaseConsonant are renumbered (PreBaseReorderingRa 11,
    AfterPost 12, End 13); nothing uses their numbers. No new tables (rule 4): one class, one position, two
    properties on IndicScript; no allocation (the allocation test now includes two Malayalam words).
69. **New tests:** nine in `IndicPositionsTests.cs` (30 in all) on two built fonts (mlm2 with a blockable 'pref' and
    'pstf'; mlym with the split 'blwf', 'half' and 'pstf'). Each was checked against its rule switched off:

| Rule switched off | Test that fails |
|---|---|
| R-TS-0079 splits; reorder table | MalayalamSplitVowelsAndThePreBaseMatra (and two others for the table) |
| R-TS-0080 reordering; nominal-glyph check | ThePrefRaGoesBeforeTheBase; OnlyAGlyphPrefMadeIsReordered |
| R-TS-0081 | OldMalayalamLigatureSplitAgainIsABelowBaseForm |
| R-TS-0082 | OldMalayalamPostBaseConsonantTakesItsHalantAfterIt |
| R-TS-0083 | TheDotRephIsTheRephOfWhatFollows |
| R-TS-0084 | MalayalamPreBaseMatrasGoImmediatelyBeforeTheMainConsonant |
| R-TS-0085 | OldMalayalamBlwfSkipsTheConsonantsBeforeTheBase (and the R-TS-0084 test's half-form case) |
| R-TS-0086 | MalayalamPureKillersAreVowelSigns |

### Edits outside the D-415 parts (the smallest change each)

- `IndicShaper.Shape`: the basic-stage `foreach` became an indexed `for`, to call `KeepPrefGlyphs` right after the
  'pref' stage (R-TS-0080). The spec's test of a 'pref' glyph needs the state just after that stage.
- `IndicShaper.Match`: the dot reph before a consonant, independent vowel or placeholder (R-TS-0083), next to the Ra +
  Halant case.
- The dotted-circle insertion: after a dot reph instead of before it (R-TS-0083); a two-line change.
- `IndicPlan.ReadConsonantForms`: `run.Count == 1 || run[0].Ligated` (R-TS-0081).
- `IndicPlan.BitFor`: the old-tag 'blwf' bits by script (R-TS-0085); it takes the script now.
- `trace/rules.md` R-TS-0068: a pointer to R-TS-0085.

### Bench questions

`inputs/phase3-blackbox-questions-author-1.md`: P3-A1 (two pre-base matras), P3-A2 (where a pure killer goes), P3-A3
(dot reph cases the corpus doesn't have).

## Drop 2: Tamil (D-415 author, items 70 and 71)

Base: drop 1 (9d6bafd + drop 1).

### Gate, before and after

| Set | Main 9d6bafd | Drop 1 | Drop 2 |
|---|---|---|---|
| Tamil syllables | 23 / 1,817 | 23 | **1,685 / 1,817** |
| Tamil words | 180 / 1,000 | 180 | **912 / 1,000** |
| Malayalam, north, Latin, cpsp-on, old tags | as drop 1 | all 100% | all 100% |
| Telugu, Kannada | 36, 35 syllables | unchanged | unchanged |
| All syllables | 11,108 | 13,386 | 15,048 / 19,641 |
| All words | 6,521 | 7,338 | 8,070 / 9,852 |
| `--expect-lines` | 17,629 | 20,724 | 23,118 |

No line that matches on main or after drop 1 fails. **Every remaining Tamil line (132 syllables, 88 words) differs
only in the x-advance of one glyph, the Tamil anusvara U+0B82**: glyph ids, clusters and offsets all match. That is
GPOS, the Text.Shaping chat's part; see "For the Text.Shaping chat" below.

### Rule 5 items

70. **Tamil is shaped by the Indic engine** (R-TS-0087; MS-TAML reorder classes and shaping features; UCD 18.0.0).
    Ra U+0BB0 with the AfterPost reph; basic features nukt, akhn, rphf, pref, half (the spec's list, which has no
    blwf or pstf); U+0BC6 to U+0BC8 pre-base with the BeforeMain class; U+0BC0 AfterSub; U+0BBE, U+0BBF, U+0BC1,
    U+0BC2, U+0BD7 AfterPost; U+0BCA to U+0BCC split. Tamil's few conjuncts (akhn) need nothing more: every one
    matches. R-TS-0084 (BeforeMain, one glyph at a time) now covers Tamil too:
    - (a) **built:** BeforeMain, as the spec's table says. Pros: six more word lines match than with (b): a pre-base
      sign after Pa + halant + ZWJ + Ya goes right before Ya, and two Tamil lines with two pre-base signs come out
      reversed, as the Malayalam line does (more evidence for P3-A1). Cons: none seen.
    - (b) the north rule (R-TS-0071). Cons: those six words fail.
71. **New tests:** two in `IndicPositionsTests.cs` (32 in all) on a built tml2 font; each checked against its rule
    switched off (the Tamil splits, the reorder table, BeforeMain, and the profile itself each fail at least one).
    The font needs a GSUB: with none, final reordering doesn't run.

No edits outside the D-415 parts in this drop.

### For the Text.Shaping chat: the Tamil anusvara advance (GPOS, not changed here)

- Font facts: `anusvaratamil` (glyph 4) is a GDEF mark (class 3) with a 352-unit advance in hmtx. 'abvm' lookup 0 and
  'mark' lookup 6 attach it; 'dist' lookup 4 (a chain rule into SinglePos lookup 5) takes 352 off its advance in
  most contexts, but not in some (e.g. after Ka + ii, or Ca + i).
- Expected: the advance is never zeroed; 'dist' applies on top. So 352 - 352 = 0 in most lines, and 352 where 'dist'
  doesn't fire.
- Ours: R-TS-0027 (E9 b, `LookupApplier`, "a mark positioned by a mark-attachment lookup does not move the pen") sets
  it to 0 at the 'abvm' attachment, then 'dist' gives -352; or 0 where 'dist' doesn't fire.
- Experiment, not shipped: without that zeroing, Tamil syllables and words go to 100% and every other Indic set stays
  at 100%. One Latin word line fails (words:9013, `0078 0301 0323 0020 0071 0307 0323`): there U+0301's glyph 1775
  (495 units) must be zeroed. So the observed behaviour is not "never zero"; perhaps E9 b holds outside the Indic
  engine. The Text.Shaping chat's call, and perhaps a Bench question of its own.

## Drop 3: Telugu and Kannada (D-415 author, items 72 to 77)

Base: drop 2.

### Gate, before and after

| Set | Main 9d6bafd | Drop 2 | Drop 3 |
|---|---|---|---|
| Telugu syllables | 36 / 2,268 | 36 | **2,268 / 2,268** |
| Kannada syllables | 35 / 2,264 | 35 | **2,264 / 2,264** |
| Telugu words | 159 / 1,000 | 159 | **994 / 1,000** |
| Kannada words | 147 / 1,000 | 147 | **988 / 1,000** |
| Malayalam, Tamil, north, Latin, cpsp-on, old tags | | as drop 2 | unchanged |
| All syllables | 11,108 | 15,048 | 19,509 / 19,641 |
| All words | 6,521 | 8,070 | 9,746 / 9,852 |
| `--expect-lines` | 17,629 | 23,118 | 29,255 |

No line that matches on main or after drop 2 fails. **Every syllable now matches except the 132 Tamil anusvara
advances** (drop 2, GPOS). The 18 word lines left: Telugu 6 (4 Ra + halant + ZWJ, P3-A4; 1 circle + two consonants,
P3-A5; 1 sign order, P3-A6) and Kannada 12 (2 Ra + halant + ZWJ, P3-A4; 3 circle + two consonants, P3-A5; 1 ZWNJ
cluster, P3-A8; 6 nukta y-offsets, GPOS, below).

### Rule 5 items

72. **Telugu and Kannada are shaped by the Indic engine** (R-TS-0088; MS-TELU, MS-KNDA reorder classes and shaping
    features; UCD 18.0.0). Ra U+0C30 and U+0CB0 with the AfterPost reph; basic features nukt, akhn, rphf, pref, blwf,
    half, pstf, cjct; the signs BeforeSub or AfterSub as the tables say; the split vowels, including Kannada U+0CCB in
    three parts. Decisions inside it:
    - one cell of the MS-TELU table is cut off in the source ("BeforeSubscript/"): read as BeforeSubscript, like every
      other cell;
    - Telugu U+0C62, U+0C63, which MS-TELU doesn't list: (a) **built:** BeforeSub, as MS-KNDA has U+0CE2, U+0CE3.
      Pros: 41 Telugu word lines. (b) the UCD position (Bottom): those 41 fail.
73. **Kannada U+0CCB splits in three** (R-TS-0088). Edit outside the D-415 parts: `IndicShaper.SplitMatras` looks at
    a split's first part again (`i--` in place of `i++`), so U+0CCB -> U+0CCA + U+0CD5 -> U+0CC6 + U+0CC2 + U+0CD5. The
    pack font maps U+0CCB, so without it 143 Kannada syllables and 57 words fail. Options: (a) **built:** re-split the
    first part (one line). (b) a three-part table entry: changes TrySplit's shape and every caller, for one character.
74. **Telugu and Kannada: 'blwf' only after the base** (R-TS-0089). A consonant before the base keeps its halant form.
    Edit outside the D-415 parts: `IndicPlan.BitFor` gives 'blwf' the post bit when the profile says so (new
    `IndicScript.BlwfAfterBaseOnly`). Options:
    - (a) **built:** per script, Telugu and Kannada. Pros: 13 Telugu and 8 Kannada word lines. Cons: a corpus reading;
      the specs don't say which part of the cluster 'blwf' covers.
    - (b) for every script. Cons: statement 4 found the north scripts apply it to the whole syllable (R-TS-0049);
      Malayalam passes either way and isn't changed.
75. **Kannada U+0CF1, U+0CF2 take no vowel signs** (R-TS-0090): the avagraha's class, for Consonant_With_Stacker
    letters of the script's own block only (Vedic U+1CF5, U+1CF6 unchanged). Six Kannada word lines. Whether they take
    syllable modifiers is untested: P3-A7.
76. **A Bindu that is a letter takes every vowel sign** (R-TS-0091): U+09FC, U+0C80, U+0D04, generalising R-TS-0066's
    U+09FC. Edit outside the D-415 parts: one condition in `IndicShaper.Match` (the code point test becomes the UCD
    Bindu test). Three Kannada word lines; every U+09FC line as before.
77. **New tests:** five in `IndicPositionsTests.cs` (37 in all) on built tel2 and knd2 fonts; each checked against its
    rule switched off (the Telugu table, the re-split, the Kannada splits, 'blwf', U+0CF1, the Bindu letter).

Tried and withdrawn: letting the consonant after halant + ZWJ keep its below-base form in Telugu and Kannada (the
MS-TELU ZWJ text read that way). It broke 300 word lines: away from Ra, that consonant is the base, as R-TS-0065 says.
Only Ra + halant + ZWJ differs, and the two scripts differ from each other there: P3-A4.

### For the Text.Shaping chat: Kannada nukta y-offset (GPOS, not changed here)

Six Kannada word lines (e.g. `0CA5 0CBC`) have the nukta U+0CBC (glyph 58, `nuktaknda`) at y -98 where 0 is
expected. 'abvm' lookup 7 (MarkToBase) attaches it to Tha with mark anchor (-279, -24) and base anchor (382, -24),
which gives the expected (-104, 0); some later lookup moves it to -98 in ours. Glyphs and clusters match.

### Bench questions

`inputs/phase3-blackbox-questions-author-2.md`: P3-A4 (Ra + halant + ZWJ), P3-A5 (the circle taking two
consonants), P3-A6 (Telugu sign order on a circle), P3-A7 (U+0CF1, U+0CF2 with other signs), P3-A8 (ZWNJ before a
candrabindu).

### Numbering

Used: R-TS-0079 to 0091, items 60 to 77, `phase3-blackbox-questions-author-1.md` and `-2.md`. Free: R-TS-0092 to
0099, items 78 and 79.

## Integration 1 review: drop 1 (Text.Shaping chat, 14 December 2026, D-505)

Drop 1 was applied with `git apply` to a clean `9d6bafd`. It matches the drop's zip file for file, and the six SHA-256
values match the drop note. On that tree the local gate report is byte-identical to `d415-phase3-drop1-gate.txt`. A
line-by-line comparison with main finds no line that passed on main and fails after the drop (8,769 failing lines,
against 14,959 on main). N3 and N4 were then merged on top; only `trace/rules.md` needed a hand merge (both append).

The edits outside the D-415 parts, reviewed:

| Edit | Verdict |
|---|---|
| `Shape`: the basic stages as an indexed loop, with `KeepPrefGlyphs` after 'pref' | Kept. Only Malayalam has a 'pref' stage among the profiles, so no other script runs it. It costs three cmap reads and one pass per call. |
| `Match`: the dot reph before a consonant, independent vowel, placeholder or circle; otherwise a broken syllable | Kept. It sits beside the Ra + halant case and changes nothing for the other classes. |
| The dotted-circle insertion after a dot reph | Kept. The circle copies the dot reph's cluster, so the cluster map stays consistent. |
| `IndicPlan.ReadConsonantForms`: `Count == 1 || run[0].Ligated` | Kept. It follows the MS-* wording ("form a ligature"). Every north and Devanagari old-tag line is unchanged. |
| `IndicPlan.BitFor` by script | Kept as code. The choice itself is Rule 5 item 66, for Arun. |
| `trace/rules.md` R-TS-0068 edited in place | **Changed at integration.** The log is append-only ("a changed rule gets a new entry that says which entry it supersedes"). R-TS-0068 is back to its main text, and R-TS-0085 now says it supersedes R-TS-0068 in part. The rule itself doesn't change. |

## N3 and N4 (Text.Shaping chat, items 80 to 86; D-503)

80. **`TextStart` and `TextLength` on `GlyphBuffer` and `ShapedRun`** (new, additive). Shaping sets them to the run
    shaped, and `Clear` sets them to 0.
81. **`ClusterMap` and `TextCluster`** (new public types, R-TS-0100):
    - `Create(GlyphBuffer)` and `Create(ShapedRun)`;
    - `Count`, an indexer, `IndexOfText` and `IndexOfGlyph`;
    - `TextStart`, `TextLength` and `GlyphCount`.

    Lookups outside the run throw `ArgumentOutOfRangeException`. The map is a snapshot.
82. **The cluster rule** (decision inside the approved behaviour):
    - text before the first cluster value joins the first cluster;
    - text with no glyph joins the cluster before it;
    - a glyph that goes back below the current cluster's start takes back the clusters it crosses as one.

    No corpus line has such a glyph, before or after drop 1.
83. **`ScriptItemizer` and `ScriptRun`** (new public types, R-TS-0101). The list form clears the list first.
84. **The itemizer rules:**
    - marks and Inherited characters stay with their base;
    - a mark of a specific script at the start names the script;
    - Common characters stay in their run, and at the start wait for the first script;
    - Script_Extensions keeps a character in the current run;
    - brackets pair as in UAX #9 BD16, up to 63 open, with U+2329 and U+232A matching U+3008 and U+3009;
    - text that is all Common is Latin;
    - unpaired surrogates are Common.

    One decision: past 63 open brackets only the extra ones go unpaired, where BD16 stops pairing altogether.
85. **Unicode data:**
    - BidiBrackets.txt (UCD 18.0.0) is pinned;
    - the generator reads it and ScriptExtensions.txt;
    - 3,932 bytes of new tables;
    - the existing tables are byte-identical.
86. **Gate tool:**
    - a cluster-map consistency check on every line, which fails the gate on any inconsistency;
    - an itemizer report line, report only.

Results on the integrated tree (drop 1 + N3 + N4):
- **Gate:** `--oldtags --cpsp --parity --fontcheck --expect-lines 20724` gives PHASE TARGET MET; the tables are
  identical to drop 1's own report.
- **Parity:** 36,594 / 36,594.
- **Cluster map:** 36,594 / 36,594 lines consistent, none going backwards.
- **Itemizer:** 36,563 lines are one run of the line's script. The other 31 are 27 lone joiners, circles, dandas and
  stress signs (Latin by item 84) and 4 Latin-labelled Greek and Cyrillic words, which split correctly.
- **Tests:** Text.Shaping 231 passed and 1 skipped (Tamil d.6).

## N2, words everywhere (Text.Shaping chat; started 14 December 2026)

87. **The Indic plan reads consonant forms on first use** (R-TS-0102; internal, no output change). Before, building a
    plan probed every consonant of the script against five features. Now each consonant is probed the first time the
    shaper asks for it, under the plan's lock, and kept.
    - The gate report is identical, and parity is unchanged.
    - A new test shapes from eight threads on fresh fonts and compares with a single-threaded reference.
    - First shape after a font load, median of 25 on Linux (the WOFF2 decoding in the load itself is unchanged):

| Script | Before | After |
|---|---|---|
| Bengali | 1.45 ms | 0.52 ms |
| Odia | 0.71 ms | 0.20 ms |
| Malayalam | 0.50 ms | 0.18 ms |
| Devanagari | 0.40 ms | 0.21 ms |
| Gujarati | 0.41 ms | 0.16 ms |
| Gurmukhi | 0.34 ms | 0.13 ms |

88. **Bench question round 1 (Text.Shaping):** `inputs/phase3-blackbox-questions-1.md`, the ZWNJ inside a
    substitution's context (statement 7 K2 control 9), with controls in all ten Indic scripts and Latin. Nothing
    changes until a statement answers it.

## Integration 2 review: drops 2 and 3 (Text.Shaping chat, 14 December 2026, D-506)

All eleven SHA-256s match the coordinator's list and the drops' own `SHA256SUMS`.
- **The author's cumulative patch, on its own:** it applies to a clean `9d6bafd` and gives the drop-3 zip file for
  file. The gate report on that tree is byte-identical to `d415-phase3-drop3-gate.txt`. It fails 238 lines, every one
  of which also fails on main and after drop 1.
- **On the integrated tree:** the incremental patches went onto integration 1 with `git apply --3way`. The code merged
  without conflict, and the author's files are identical to the cumulative tree. The one exception is `IndicPlan.cs`,
  which carries both R-TS-0089 and the lazy forms reader (R-TS-0102).

The edits outside the D-415 parts, reviewed:

| Edit | Verdict |
|---|---|
| `IndicShaper.SplitMatras`: `i--` to look at a split's first part again | Kept. It ends because no first part splits into itself. It now also looks at the second part, which no table entry splits. |
| `IndicPlan.BitFor`: 'blwf' on the post bit when `BlwfAfterBaseOnly` | Kept. It sits after the old-tag case, so telu and knda old tags take the post bit either way. The choice is item 74, Arun's. |
| `IndicShaper.Match`: the Bindu-letter test | Kept. Only letters of the Avagraha class reach it, so non-letter Bindus are unaffected. |
| `trace/rules.md`: R-TS-0051 and R-TS-0066 edited in place | **Changed at integration**, as in integration 1. Both are back to their main text. R-TS-0089 and R-TS-0091 now open "Supersedes R-TS-0051 / R-TS-0066 in part". `rules.md` is a pure append against main again. |

## N2 continued: the two GPOS items from drops 2 and 3 (Text.Shaping chat)

89. **In the Indic engine an attached mark keeps its advance** (R-TS-0103, superseding R-TS-0027 in part). The
    default engine keeps E9 b.
    - (a) **Built:** scoped by engine. Pros: Tamil goes to 100% (132 syllables, 88 words), and every other line is
      unchanged, `words:9013` (Latin) included. Cons: a corpus reading. Bench question round 2, Q3.
    - (b) Never zero, anywhere. Cons: `words:9013` fails.
    - (c) Keep E9 b everywhere. Cons: 220 Tamil lines fail.
90. **Mark attachment replaces an offset given before it** (R-TS-0104).
    - (a) **Built:** the anchors place the mark, and offsets given afterwards are still added. Pros: the six Kannada
      nukta lines match, and nothing else changes. Cons: a corpus reading. Bench round 2, Q4.
    - (b) Add, as before. Cons: those six lines fail.

    New test: `IndicTests.AnAttachedMarkKeepsItsAdvanceAndTheAnchorsReplaceAnEarlierOffset`. It fails with either rule
    switched off.
91. **Bench question round 2 (Text.Shaping):** `inputs/phase3-blackbox-questions-2.md`, Q3 and Q4.

### Gate on the integrated tree (drops 1 to 3, N3, N4, N2 so far)

| Set | Main | Now |
|---|---|---|
| Syllables, all ten Indic scripts | 11,108 / 19,641 | **19,641 / 19,641** |
| Words | 6,521 / 9,852 | 9,840 / 9,852 |
| Old tags (Devanagari, Malayalam) | 3,648 / 6,743 | **6,743 / 6,743** |
| cpsp-on | 358 / 358 | 358 / 358 |
| `--expect-lines` | 17,629 | 29,481 |
| Parity, cluster map | | 36,594 / 36,594 each |

The 12 word lines left (Telugu 6, Kannada 6) are all in the author's Bench questions P3-A4, P3-A5, P3-A6 and P3-A8.
None of them waits on this chat.

92. **The d.6 Tamil exact-glyph test runs again.** `MalformedFontTests.TamilFixturesGiveTheExactExpectedGlyphs` is no
    longer skipped, and the per-fixture test checks the Tamil fixtures' exact glyphs too. Both pass. The phase-3 exit is
    met: all 19,641 syllables, Malayalam old tags 3,315 / 3,315, and the d.6 Tamil test on.

## Statements 9 to 11 (D-511): what they change in this chat's parts

`inputs/phase3-blackbox-statement-9.md`, `-10.md` and `-11.md` are added unchanged. The coordinator's SHA-256s
(5cf2b82e…, 4d8ca7d7…, 64b9a9d6…) match.

**Checked row by row.** A test-data checker shapes every font row of every statement with the pack fonts and compares
the whole output. Rows with a feature switched off, or with a modified font, are left out.

| Statement | Rows | Match |
|---|---|---|
| 3, 4, 5, 6, original | 381 | 381 |
| 7 | 134 | 133. The one left is K3 control 6, the udaat order, open since phase 2 for the D-415 author. |
| 9 (Malayalam, P3-A1 to A3) | 132 | **132**, with no change: drop 1's rules already give every row |
| 10 (Telugu, Kannada, P3-A4 to A8) | 80 | 48. The 32 left are listed below. |
| 11 (ZWNJ in context, round 1) | 63 | **63**, after items 93 to 97 |

New Rule 5 items in this chat's parts:

93. **'calt' contexts look past a ZWNJ** (R-TS-0105). The backtrack and lookahead of the lookups 'calt' lists, in both
    engines. Every other feature, and every ligature, still stops at a ZWNJ. This settles statement 7 K2 control 9:
    Odia's ai takes glyph 75 at −651.
94. **The ZWJ stop on 'mark' positions depends on the font, not the script** (R-TS-0106). It replaces R-TS-0076's
    Devanagari exception, following the statement-11 correction to K2: a font that classes its ZWJ glyph as a GDEF
    mark doesn't stop there. The pack's output doesn't change.
95. **More than one joiner may stand between a base and a vowel sign** (R-TS-0107). Statement 11 Q1 4.
96. **The dotted circle and a placeholder take every halant + consonant that has a form** (R-TS-0108, superseding
    R-TS-0077's "one only"). Statement 10 P3-A5 and its NBSP control. Statement 7 K1 still matches row by row.
97. **In the Indic syllable stages a ligature doesn't look past a ZWJ** (R-TS-0109). Contexts still do, and the global
    stages and the default engine are unchanged. Statement 11 Q2 9 and control 21.
    - (a) **Built:** scoped to the syllable stages. Pros: Telugu matches; Carlito's fi and every gate line are
      unchanged. Cons: where the line falls is a reading.
    - (b) No ligature past a ZWJ anywhere. Cons: statement 4 H1 and Q2 control 12 (fi) fail.

    Bench round 3 (`inputs/phase3-blackbox-questions-3.md`) asks where the line falls.

Each of 93 to 97 has a test in `EngineTests` or `IndicTests` that fails with its rule switched off.
- **Gate:** unchanged on every set, apart from the 4 P3-A5 word lines (3 Kannada, 1 Telugu), which now match. Words
  are 9,844 / 9,852.
- **Text.Shaping tests:** 246 passed, 0 skipped.

**The 32 statement-10 rows still open, by owner:**

| Bench item | Rows | What | Whose part |
|---|---|---|---|
| P3-A4 | 12 | Ra + halant + ZWJ. Telugu's 'rphf' ligature includes the ZWJ, so a reph forms; Kannada keeps Ra as the base, with the consonant's 'blwf' form across the ZWJ. 6 word lines. | D-415 author (reph and base, R-TS-0065, R-TS-0088) |
| P3-A6 | 7 | The Telugu length marks U+0C55 and U+0C56 always go before the nukta. 1 word line. | D-415 author (sign positions) |
| P3-A7 | 9 | U+0CF1 and U+0CF2 take no sign at all, unlike the avagraha. This supersedes R-TS-0090. | D-415 author (classes) |
| P3-A8 | 4 | A circle after a ZWNJ takes the ZWNJ's cluster, and a candrabindu after U+0CF3 needs a circle. 1 word line. | This chat (broken-syllable grammar and clusters, R-TS-0055) |

## Correction drop: Bench statements 9 to 11 (D-415 author, items 78 and 79)

Base: drop 3. Inputs: `inputs/phase3-blackbox-statement-9.md`, `-10.md` and `-11.md` (added here, byte for byte as
delivered). Every answer and control row of statements 9 and 10, and the south rows of statement 11, were run through
the gate as expected outputs (226 rows).

**Statement 9 (Malayalam) changes nothing:** all 135 rows match drop 1 as it stands, both fonts: the pre-base vowel
signs reversed (R-TS-0084), the killer's place (R-TS-0086), every dot-reph case (R-TS-0083). Tamil's 3 rows match too.
**Statement 11** is about lookup contexts (R-TS-0062) and the joiners' GDEF classes, the Text.Shaping chat's part;
its south rows match except one (below). **Statement 10 changes five things**, item 78.

### Gate, before and after

| Set | Drop 3 | Correction |
|---|---|---|
| Telugu words | 994 / 1,000 | **1,000 / 1,000** |
| Kannada words | 988 / 1,000 | **993 / 1,000** |
| Every syllable set, old tags, north, Latin, cpsp-on | as drop 3 | unchanged |
| All words | 9,746 | 9,757 / 9,852 |
| `--expect-lines` | 29,255 | 29,266 |
| Bench rows (statements 9 to 11, south) | 183 / 226 | 221 / 226 |

No line that matches on main or after drop 3 fails. Of the 7 Kannada word lines left, 6 are the nukta y-offset (GPOS,
drop 3) and 1 the ZWNJ cluster (below).

### Rule 5 items

78. **Five corrections from statement 10:**
    - a. **Ra + Halant + ZWJ in Telugu and Kannada** (R-TS-0092). The reph is the font's: where 'rphf' makes one glyph
      of Ra + Halant + ZWJ (Telugu), that is the reph, also with nothing after it; otherwise (Kannada) the ZWJ only stops
      the reph: Ra is the base, the ZWJ stays with it, the consonant after keeps its below-base form, and a lone Ra +
      Halant + ZWJ asks for no half form. Edits outside the D-415 parts: a probe and a form bit in `IndicPlan`. Options:
      (a) **built:** read it from the font, scoped to the two scripts whose specs say the ZWJ only stops the reph. Pros:
      both scripts and all 23 rows. Cons: none seen. (b) by script (Telugu reph, Kannada not). Cons: ties the rule to
      these two fonts, which is exactly what Bench says it isn't.
    - b. **A circle (or a placeholder) takes each further halant + consonant with a below-base or post-base form**
      (R-TS-0093), extending R-TS-0077 (the Text.Shaping chat's rule; its "one only" came from statement 7 K1, whose
      second consonants had no such form). Edits outside the D-415 parts: `Match` (the loop, and the placeholder
      branch) and a helper beside `Tail`. Options: (a) **built:** for every script, the same test per consonant. Pros:
      statement 7 K1 and statement 10 P3-A5 both hold, and no north line changes. (b) Telugu and Kannada only. Cons: a
      split rule for one test.
    - c. **Telugu: a length mark goes in front of a nukta** (R-TS-0094), whichever was typed first. Normalisation puts
      the nukta (ccc 7) before U+0C55 (ccc 84), and no single position gives the reference's order while U+0C48's two
      parts stay in order, so it is a small step after the sort.
    - d. **Kannada U+0CF1, U+0CF2 take no sign at all** (R-TS-0095), correcting R-TS-0090 (drop 3 had given them the
      avagraha's class, so an anusvara stayed on them).
    - e. **An avagraha takes no halant** (R-TS-0096); the halant and its consonant go on a circle. Edit outside the D-415
      parts: `Match`. Options: (a) **built:** every avagraha. Pros: one class, one rule; no north line changes. Cons:
      only Kannada was observed. (b) Kannada only. Cons: no data says the north scripts differ.
79. **New tests:** six in `IndicPositionsTests.cs` (43 in all); the built Telugu and Kannada fonts gain Ra, ZWJ, 'rphf',
    'blwf', 'half', a nukta, a length mark and an avagraha. Each test fails with its rule switched off (R-TS-0092 three
    ways, 0093, 0094, 0095, 0096).

### Left, for the Text.Shaping chat

- **P3-A8, the cluster of a circle after a ZWNJ** (one Kannada word line, `0CA2 0C82 0CF3 200C 0C81`; 3 Bench rows). Glyph order matches.
  `MergeClusters` (R-TS-0047) unions whole clusters: when the ZWNJ glyph moves forward in its syllable, its cluster
  (shared with the next syllable's candrabindu) merges into cluster 0, so the next syllable's circle and candrabindu go
  to 0 too. The reference merges only the stretch that moved, so they keep the ZWNJ's index.
- **Statement 11 Q2 control 21**, Telugu `0C15 200D 0C48`: the reference loses the Ka + ai ligature across a ZWJ
  whose glyph is not a mark (Kannada's, a mark, keeps it); ours forms it. Lookup matching (R-TS-0062).
- Unchanged from earlier drops: the Tamil anusvara advance and the Kannada nukta y-offset (GPOS).

### Open

- **P3-A8 row 4**, Kannada `0CA2 0C82 0CF3 0C81`: after U+0CF3 the reference puts the candrabindu on a circle; after
  the anusvara it doesn't. No line in the corpus; one Bench row. I'd ask the Bench one short follow-up (which signs may
  follow U+0CF3) before changing the syllable grammar.

### Numbering

Used: R-TS-0079 to 0096, items 60 to 79. Free: R-TS-0097 to 0099. **The Rule 5 item range is used up**; any further item
needs numbers from the Text.Shaping chat.

## Integration 4: the correction drop on integrated-3, and P3-A8 (Text.Shaping chat, 14 December 2026, D-514)

The correction drop was built on drop 3, not on integrated-3. `git apply --3way` of
`d415-phase3-correction-on-drop3.patch` (`ad6d0e84…`) on integrated-3 put three files in cleanly
(`inputs/phase3-blackbox-statement-9.md`, `IndicCategories.cs`, `IndicPositionsTests.cs`) and left four with
conflicts. Statements 10 and 11 were already here, byte for byte the same. I resolved the four here, as each is in a
file this chat also changed:

- **`IndicShaper.cs`: the circle chain was built twice.** The author's R-TS-0093 (`FurtherSubjoined`) and this chat's
  R-TS-0108 do the same thing, for the same rows. **The author's is kept**, in both branches (circle and placeholder);
  R-TS-0108 is taken out of the code and the trace log before it reached main, and the number is retired unused. My
  test for it (`TheCircleAndAPlaceholderTakeEveryConsonantThatHasAForm`) now carries `TRACE R-TS-0093`.
  **Rule 5 item 96 is withdrawn**: it is item 78 b.
- **`IndicPlan.cs`: the R-TS-0092 probe** (Ra + Halant + ZWJ under 'rphf') was written for the old eager reader.
  It now sits in the lazy `ReadConsonantForms(int cp)` (R-TS-0102), with the plan's halant glyph, 'rphf' lookups and
  limits. Same test, same result.
- **`trace/rules.md`: two entries had been edited in place**, R-TS-0077 and R-TS-0090. Both are back to their text on
  main or drop 3, and R-TS-0093 and R-TS-0095 now start "Supersedes R-TS-0077 in part" and "Supersedes R-TS-0090".
  The new entries R-TS-0092 to 0096 go before R-TS-0100.
- **This report:** both sides kept; a stray numbering line from the drop-3 section is dropped.

**Checked against statement 10:** with the drop resolved, 76 of 80 rows match, and all four left are P3-A8, this
chat's part. Every row the author owns (P3-A4, A6, A7) matches. So no rebuild was needed.

### P3-A8

98. **A merge for a glyph that moved stays inside its syllable** (R-TS-0097, superseding R-TS-0047 in part). The ZWNJ
    after the modifiers moves in front of them (R-TS-0069) and joins cluster 0; the circle and the candrabindu after it
    share the ZWNJ's source cluster (the ZWNJ opens a cluster with the mark after it) and now keep it, as the reference
    does (rows 1, 2, control 6).
    - (a) **Built:** the merge groups only the syllable's glyphs. Pros: the four rows; every gate line and every
      earlier statement row unchanged; ligature merges untouched. Cons: a second way of merging beside the union.
    - (b) A merge over the moved stretch and its neighbours with the same cluster, with no grouping. Tried: 270 gate lines
      fail, most of them Bengali and Odia reph syllables (a vowel sign that shares the base's cluster must follow the
      base into the merge). Rejected.
99. **Kannada U+0CF3 ends the syllable modifiers** (R-TS-0098). A modifier after it starts a broken syllable with a
    circle (row 4); after the anusvara it doesn't (control 1).
    - (a) **Built:** any modifier after U+0CF3. Pros: one rule; no corpus line has a modifier after U+0CF3. Cons: only
      the candrabindu was observed.
    - (b) The candrabindu only. Cons: no data says other modifiers differ.

    Bench round 4 (`inputs/phase3-blackbox-questions-4.md`) asks which signs may follow U+0CF3, and whether the cluster
    rule holds in a north script.

Each of 98 and 99 has a test in `IndicTests` that fails with its rule switched off.

### Gate on integrated-4

- **PHASE TARGET MET, every set at 100%:** syllables 19,641 / 19,641; old tags 6,743 / 6,743; cpsp-on 358 / 358;
  **words 9,852 / 9,852**; all 36,594 / 36,594. Parity and the cluster-map check: 36,594 / 36,594.
- Statements: 3 to 6, the first, 9, **10 (80 / 80)** and 11 match every row they can run; 7 is 133 / 134 (K3
  control 6, the Gurmukhi udaat order, the author's).
- Text.Shaping tests: 254 passed, 0 skipped.

### Numbering

Used by this chat: R-TS-0097, 0098, 0100 to 0107, 0109 (0108 retired), items 80 to 99 (96 withdrawn). Free:
R-TS-0099 and R-TS-0120 on; items 100 on. For the D-415 author, if it needs more: R-TS-0120 to 0119 and items 100 to
109.

## D-514 stage 7 audit (Auditor 2): triage and fixes (Text.Shaping chat, 14 December 2026, D-515)

Inputs: `shaping-feature-output-audit.md` (`b0a8d251…`) and `shaping-probe-kit.zip` (`da756f18…`), both checked. The
kit's own SHA256SUMS check passes. On integrated-4 the kit gave 7 failed, 7 passed (TS01 already passed); after the
fixes below it gives **14 passed**, with `Codes.cs` unchanged (the audit's four names are kept).

| Finding | Triage | What |
|---|---|---|
| TS-01 | Already fixed | Phase 3's south engine; the phase-0 path is now unreachable and is taken out (R-TS-0120). The skipped Tamil fixture test was un-skipped earlier. |
| TS-02 | Fixed | `ScriptNotShaped` (R-TS-0121). |
| TS-03 | Fixed | `DirectionNotSupported` (R-TS-0122). |
| TS-04 | Fixed (report); question 1 | `MixedScriptRun` (R-TS-0124). Whether `Script.Detect` should split the run itself is Arun's call. |
| TS-05 | Fixed; question 2 | `OpenTypeFont.Damage` (R-OT-0059) and `FontTableDamaged` (R-TS-0123). New public API in Chuvadi.OpenType: 0.2.0. |
| TS-06 | Question 3, not built | Reverses R-OT-0016's approved "no 0xF000 remapping for Symbol fonts". |
| TS-07 | Fixed | The four allocation tests run only against a Release build (`AllocationFact`); Debug skips them. |

New Rule 5 items:

110. **The phase-0 path is removed** (R-TS-0120). It could no longer be reached; no output changes.
111. **`ScriptNotShaped` (5)** (R-TS-0121) for 41 scripts derived from the UCD: a character written before the base
     (Indic_Positional_Category) or a virama or invisible stacker (Indic_Syllabic_Category), less the nine Indic
     engine scripts. Thai, Lao and Tai Viet (visual order) are not in it; Mongolian and Phags-pa (joining, left to
     right) aren't yet, until the joining data is pinned with the Arabic work. Output unchanged.
     - (a) **Built:** derived from those two UCD properties, with a test that derives the list again. Pros: no hand
       list; new Unicode versions update it. Cons: a script whose fonts happen to work without an engine is still
       reported (none known).
     - (b) A hand list (Sinhala, Khmer, Myanmar, Tibetan and the USE scripts). Cons: drifts, and needs a source.
112. **`DirectionNotSupported` (6)** (R-TS-0122) for 37 right-to-left scripts (Bidi_Class R or AL). Output unchanged.
     - (a) **Built:** report. Pros: a document with some Hebrew or Arabic still shapes (as today), and the caller
       is told. Cons: the output is still wrong for those runs.
     - (b) Throw `NotSupportedException`, as an explicit right-to-left does. Cons: a mixed document stops shaping
       altogether; every caller needs a try/catch.
113. **`MixedScriptRun` (7)** (R-TS-0124) under `Script.Detect`, when a later letter has another script and its
     Script_Extensions don't list the first. Explicit scripts aren't checked. Output unchanged (see question 1).
114. **`FontTableDamaged` (8)** (R-TS-0123) and **`OpenTypeFont.Damage`** (R-OT-0059): structural checks of
     'GSUB', 'GPOS', 'GDEF' and 'cmap' down to each lookup's subtable offsets, and the directory records that point
     outside the data. Computed once per font. Every LiPi, Carlito and Liberation font in the repo and the pack is
     intact by it; malformed fixtures M5 and M6 report it, M2 (renamed table) doesn't. Output unchanged.
115. **Allocation tests are Release-only** (`AllocationFactAttribute`, test code only).

Each of 111 to 114 has tests (`DiagnosticsTests`, `ScriptClassesTests`, `MalformedFontTests`, OpenType
`DamageTests`) that fail without the rule.

**Gate:** unchanged, every set at 100%, PHASE TARGET MET at 29,493. Statements as integration 4. Text.Shaping tests:
260 passed in Release; in Debug 256 passed, 4 skipped. OpenType: 73 passed. All 25 suites pass.

**For the Pdf chat (N5):** `ShapingDiagnosticKind` gains 5 to 8. Pdf copies kinds across by number and keeps 3 for
its own FontReaderFallback, so its enum needs the four new values (or a default for unknown ones).

### Numbering

Used by this chat: R-TS-0120 to 0124, R-OT-0059, items 110 to 115. Still kept for the D-415 author, as given in
integration 4: R-TS-0110 to 0119 and items 100 to 109. Free: R-TS-0099, R-TS-0125 on, R-OT-0060 on, items 116 on.

## Statement 12 (Bench round 3, D-516) and the D-73 timing kit (Text.Shaping chat, 14 December 2026)

`inputs/phase3-blackbox-statement-12.md` (`19ec870b…`, added byte for byte). Every row shaped with an original pack
font matches as it stood (25 rows). The other 11 rows use test-only modified copies that I can't rebuild here, so I
built the same comparisons into test fonts (`IndicTests`). Bench never received round 2
(`phase3-blackbox-questions-2.md`, `55e17020…`); it needs sending again.

What changes:

116. **The first stage (rvrn, ccmp, locl) also matches inside one syllable, and its ligatures look past a ZWJ**
     (R-TS-0125, superseding R-TS-0073 in part). Under an Indic script, f + i (two syllables) forms nothing in 'ccmp'
     or 'locl'; Ka + ZWJ + e forms in both. The ZWJ stop of R-TS-0109 now has its own switch, for the basic and
     presentation forms only. No gate line changes.
117. **'liga' isn't applied under the Indic engine** (R-TS-0126), as Bench observed ("even with liga switched on
     explicitly"). No gate line changes.
     - (a) **Built:** never, as observed. Pros: matches the reference. Cons: a caller who asks for 'liga' on Indic
       text gets nothing.
     - (b) Off by default, but an explicit setting is honoured. Pros: does what the caller asked. Cons: differs from
       the reference for that call.
118. **'clig' is on by default in both engines** (R-TS-0127, superseding R-TS-0017 in part). It can be switched off
     with value 0. The OpenType registry says it "should be active by default", and Bench saw it form in Latin and
     under Telu. No gate line changes.

Each of 116 to 118 has a test that fails with its rule switched off.

**D-73 timing:** `shaping-bench-kit.zip` (`78899ff7…`) is a separate copy of the two libraries with a BenchmarkDotNet
scenario laid out like Pdf's `ShapingBench`: the same lines, the same benchmark names, and Pdf's own woff2 fonts
when they're present. It is not in the repository; BenchmarkDotNet is used by the kit only. On this two-core Linux
box (`--job short`, the pack's woff2 fonts, noisy), `ShapeFace` gave Latin about 50 µs, Tamil 18 µs and Devanagari
105 µs per line, allocating 1.5 to 2.5 KB (the returned run). `ShapeIntoBuffer` allocates 0. Arun's Windows run against
Pdf's is the reference (`RUN-shaping-speed-d73-2026-12-14.md`).

Gate: unchanged, 100% on every set, PHASE TARGET MET at 29,493. The probe kit passes 14 of 14. All 25 suites pass.
Text.Shaping: 263 tests.

### Numbering

Used by this chat: R-TS-0125 to 0127, items 116 to 118. Still kept for the D-415 author: R-TS-0110 to 0119 and items
100 to 109. Free: R-TS-0099, R-TS-0128 on, items 119 on.

## D-415 trace refresh on integrated-4 (item 100)

Base: integrated-4 (tree `c75326d91d8103797d70ddf9c48d897734a56f1e`). This replaces the refresh sent before integrated-4: that one edited the Source
lines of R-TS-0080, 0082 to 0086 and 0090 in place. Here no existing entry is changed. Each entry whose source was a
decision or an open Bench question, and which statement 9 now settles, gets a new entry that supersedes it:

| New | Supersedes | Now rests on |
|---|---|---|
| R-TS-0110 | R-TS-0083 (dot reph) | statement 9 P3-A3 1 to 11, controls 1 to 11 |
| R-TS-0111 | R-TS-0084 (pre-base signs reversed) | statement 9 P3-A1 1 to 8, controls 1 to 9 |
| R-TS-0112 | R-TS-0085 (old 'blwf' before the base) | statement 9 P3-A1 5, P3-A2 12 (Malayalam) |
| R-TS-0113 | R-TS-0086 (pure killer position) | statement 9 P3-A2 1 to 14, controls 1 to 13 |

R-TS-0080 and 0082 rest on the spec and stay as they are; R-TS-0090 is already superseded by R-TS-0095. The rules
themselves don't change, so these four carry no Rule 5 item. Statement 9 settles items 64, 65 and 67 (the built
options) and confirms 66 for Malayalam.

### Statement 7 K3 control 6: the Gurmukhi udaat (item 100)

Integration 4 left one statement row: K3 control 6, Gurmukhi `0A15 0A4D 0A2F 0A51`. It failed on 9d6bafd too, so phase
3 didn't cause it. The udaat (Cantillation_Mark) was placed at the end with the vedic signs (R-TS-0050), after the
post-base Ya; the reference puts it right after Ka.

100. **The Gurmukhi udaat goes before a post-base consonant** (R-TS-0114, superseding R-TS-0050 in part): after the
     base and its below-base forms (controls 15, 16), before the post-base Ya (control 6), but never ahead of a sign
     typed before it. Options:
     - (a) **built:** BeforePost, unless a sign before it already sits later; then it keeps that sign's position. Pros:
       every Gurmukhi row of statements 3 to 7 (102 of 102) and every corpus line. Cons: none seen.
     - (b) BeforePost always. Cons: two corpus word lines fail (Ka + yakash + udaat: the yakash must stay first).
     - (c) leave it at the end. Cons: K3 control 6 fails.
     Test: `GurmukhiUdaatGoesBeforeThePostBaseYa` on a built gur2 font with a 'pstf' Ya; it fails with the rule
     switched off, and with only its second half switched off.

Gate on integrated-4 plus this: every set at 100% (syllables 19,641, words 9,852, old tags 6,743, cpsp-on 358), parity
36,594 / 36,594; the south statement rows 226 / 226; the Gurmukhi statement rows 102 / 102.

Also added: `inputs/phase3-blackbox-questions-author-3.md` (64 inputs, P3-A9 to P3-A15, already routed to Bench). Its
P3-A9 overlaps Shaping's round-4 Q6 (signs after U+0CF3); either answer serves both.

Numbering: R-TS-0110 to 0114 and item 100 used; R-TS-0115 to 0119 and items 101 to 109 free.

## Integration 7: the D-415 trace refresh and statement 13 (Text.Shaping chat, 14 December 2026, D-517)

**The refresh** (`d415-trace-refresh-udaat-on-integrated-4.patch`, `3f402964…`) applied to integrated-6 with
`git apply --3way`:
- The four code and test files went in cleanly.
- `trace/rules.md` and this report conflicted only where both sides had appended at the end. I kept both, ours first.
- `rules.md` changes by additions only: no line is removed or changed. The single removed line in the drop is the
  udaat position in `IndicShaper`.
- Item 100 (R-TS-0114, the Gurmukhi udaat) brings statement 7 to **134 / 134**.
- The cumulative patch was checked by its SHA-256 only and not used; the on-integrated-4 patch is the drop.

**Statement 13** (`inputs/phase3-blackbox-statement-13.md`, `cdcf2f9f…`) answers round 4. On integrated-6 plus the
refresh, 20 of 32 rows matched. With the three items below it is **32 / 32**:

119. **A Kannada syllable takes at most two modifiers** (R-TS-0128, superseding R-TS-0098). Bench showed U+0CF3 doesn't
     end the signs: the candrabindu in statement 10 P3-A8 4 was the third modifier. Kannada only, the narrowest reading;
     round 5 Q8 asks about the other scripts.
120. **After a vowel sign, a ZWNJ before a modifier stays in the syllable** (R-TS-0129). Before, the modifier went on a
     circle. It comes from Q7 controls 9 and 10.
121. **A moved ZWNJ takes the merged cluster on its own** (R-TS-0130, superseding R-TS-0097). Q7 control 9 has the
     candrabindu after a moved ZWNJ in the **same** syllable keep its 2, which R-TS-0097's grouping by syllable couldn't
     give. The merge is a union over source clusters again, except for a ZWNJ in the stretch, whose group-mates don't
     follow it. Q7 1 to 4 (Devanagari, Bengali, Telugu) and statement 10 P3-A8 still match.
     - (a) **Built:** the ZWNJ exception. Pros: every statement row and every gate line. Cons: a special case for one
       character, though the only one seen.
     - (b) A merge by position only. Cons: the Bengali and Odia reph lines fail (270 gate lines, integration 4).

Each of 119 to 121 has a test (`IndicTests`) that fails with its rule switched off. `inputs/phase3-blackbox-questions-5.md`
(Q8, Q9) is ready for Bench.

**Gate:** 100% on every set, PHASE TARGET MET at 29,493. **Statements:** 3 to 6, the first, 7 (134 / 134), 9, 10, 11
and 13 match every row they can run. Statement 12 matches every row on an original font; its 11 test-copy rows are
covered by test fonts.

### Numbering

Used by this chat: R-TS-0128 to 0130, items 119 to 121. The author has used R-TS-0110 to 0114 and item 100; R-TS-0115
to 0119 and items 101 to 109 are still kept for it. Free: R-TS-0099, R-TS-0131 on, items 122 on.

## D-415 statement 14 fold-in (items 101, 102)

Statement 14 (Bench's answers to `phase3-blackbox-questions-author-3.md`, P3-A9 to P3-A15) is now in `inputs/`, byte
for byte (SHA-256 1d9b77fc0527ff3535aea161d13d4372df2c89b9d0feb499c397859b34a95072). I turned all 157 of its rows and
controls into a statement pack and ran it on integrated-4 plus the trace refresh: 147 matched. Bengali, Devanagari,
Gujarati, Odia, Tamil and Telugu were all right; Kannada had 32 of 40 and Malayalam 59 of 60. Two of the misses are in my
code and are fixed below. The other seven are P3-A9 and belong to Shaping (see the handoff).

Confirmed without change: R-TS-0096 (avagraha + halant), the scope of R-TS-0092, R-TS-0089, R-TS-0079, R-TS-0088, the
scope of R-TS-0094 and R-TS-0093. R-TS-0091 already includes U+0D04 (P3-A10 12 to 14, controls 6 to 9 all match). The
two Malayalam font differences Bench notes are carried: the pre-base Ra under mlm2 (item 102) and the vocalic l
stopping Ka + La (P3-A13 10, already matching).

101. **A Bindu letter takes each further halant + consonant** (R-TS-0115, superseding R-TS-0093 in part). Statement 14
     P3-A10 control 5: Kannada `0C80 0CCD 0CB7 0CCD 0C95` gives U+0C80 with both consonants subscript in one cluster,
     with no circle. We took only the first. Options:
     - (a) **built:** a Bindu letter runs the same chain as the circle and the placeholders (R-TS-0093). Pros: control 5
       and every P3-A10 row match; the true avagraha keeps R-TS-0096. Cons: none seen.
     - (b) leave it at one consonant. Cons: control 5 fails.
     Test: `ABinduLetterTakesEveryHalantConsonantWithABelowBaseForm` (built knd2 font); it fails with the rule switched
     off, and only that test fails.
102. **A pre-base form joins the circle too, and goes in front of it** (R-TS-0116, superseding R-TS-0093 in part).
     Statement 14 P3-A15 3, mlm2 `0D4D 0D30`: the pre-base Ra (162, 'pref') comes in front of the inserted circle in one
     cluster. We gave the circle, a visible virama, then Ra in a new cluster, because the chain took only below-base and
     post-base forms. Under mlym the Ra is post-base ('pstf') and was already right. Options:
     - (a) **built:** a consonant with a pre-base form joins the chain; the existing pref reorder then puts it in front
       of the circle. Pros: row 3 under both fonts, and controls 3 to 6 (Ka and the typed circle), match. Cons: none
       seen.
     - (b) leave it. Cons: row 3 under mlm2 fails.
     Test: `ThePreBaseRaGoesInFrontOfTheCircleUnderMlm2` (built mlm2 font: inserted circle, typed circle, Ka); it fails
     with the rule switched off, and only that test fails.

### Handoff to Shaping: P3-A9 (R-TS-0098, item 99)

Seven Kannada rows fail, all P3-A9: rows 2 to 5 and controls 3, 4, 5 (`0C95 0CF3 0C81`, `0C95 0CF3 0C82`,
`0C95 0CF3 0C83`, `0C95 0CF3 0CF3`, `0C95 0C82 0C83 0C81`, `0C95 0CF3 0C82 0C83`, `0C95 0C82 0C82 0C82`). Statement 14
says U+0CF3 is an ordinary modifier and that a syllable takes at most two modifiers, so the third one gets a dotted
circle (statement 13 Q6 has the full set). Also, a candrabindu after U+0CF3 stays after it. The rule we have now is
R-TS-0098, "U+0CF3 ends the modifiers", which is Shaping's rule and part of the Tail grammar. It is in Shaping's code,
so I haven't touched it. This drop doesn't change those rows.

Gate on integrated-4 + refresh + this drop: every set is at 100% (syllables 19,641, words 9,852, old tags 6,743, cpsp-on
358), and parity is 36,594 / 36,594. The south statement rows are 226 / 226, the Gurmukhi statement rows are 102 / 102,
and the statement-14 rows are 150 / 157, the seven above. All 25 suites pass (Text.Shaping 257).

Numbering: R-TS-0115 and 0116, and items 101 and 102, are used. R-TS-0117 to 0119 and items 103 to 109 are free.

## Integration 8: the D-415 statement-14 drop (Text.Shaping chat, 14 December 2026, D-518)

`d415-statement-14-on-refresh.patch` (`101200b1…`) went onto integrated-7 with `git apply --3way`:
- The code, test and input files went in cleanly.
- `trace/rules.md` and this report conflicted only where both sides had appended at the end. Both are kept.
- One fix in the merge: git took R-TS-0130's last line (`- Code:`) as common to both sides, so I put it back.
- No existing rule line changed.

**Statement 14: 157 / 157.** The seven P3-A9 rows the author handed over already match on integrated-7 through
R-TS-0128 (two modifiers per Kannada syllable). Its items 101 (R-TS-0115) and 102 (R-TS-0116) keep every gate line
and every other statement row.

**Gate:** 100% on every set, PHASE TARGET MET at 29,493. **Statements:** every row they can run matches: 3 to 7, 9,
10, 11, 13 and 14, and statement 12 on the original fonts.

### Numbering

The author has used R-TS-0110 to 0116 and items 100 to 102; R-TS-0117 to 0119 and items 103 to 109 are still kept for
it. This chat: R-TS-0131 on and items 122 on.

## Integration 9: Arun's D-520 decisions built (Text.Shaping chat, 14 December 2026)

Arun agreed the three stage-7 questions and approved items 110 to 115 (D-520). Built:

122. **`Script.Detect` splits a mixed-script run itself** (R-TS-0131, superseding R-TS-0061 in part and R-TS-0124).
     - The run goes through `ScriptItemizer`, and each part is shaped with its own script and engine into the one
       buffer. "A " + Ka + i shapes the Devanagari exactly as it shapes alone.
     - Diagnostics are checked per part, each kind once per call.
     - An explicit script isn't split.
     - `MixedScriptRun` (item 113, approved on D-520's list) is **withdrawn**, as the triage said it would be, and value
       7 is left unused. Pdf should get kinds 5, 6 and 8, not 7.
     - The audit kit's TS04 passes by output.
     - No allocation per call: the run list is reused per thread, and the allocation test passes.
123. **Symbol fonts map single-byte text to their F0xx range** (R-OT-0060, superseding R-OT-0016 in part).
     - With a (3, 0) subtable, U+0020 to U+00FF with no glyph is looked up again at OS/2.usFirstCharIndex +
       (cp − 0x20), or at U+F020 + (cp − 0x20) without an OS/2 table.
     - Unicode and Mac Roman subtables are unchanged.
     - This closes the audit's TS-06.
124. **Chuvadi.OpenType goes to 0.2.0** (D-520 question 2): `Chuvadi.OpenType.csproj` Version 0.2.0, and the CHANGELOG
     section for tag `opentype-v0.2.0` (the `Damage` list and the symbol mapping).

Tests: `DiagnosticsTests.DetectSplitsAMixedRunAndShapesEachPartWithItsScript` and `SymbolCmapTests` (3 tests). Each
fails with its rule switched off.

**Gate:** 100% on every set, PHASE TARGET MET at 29,493. **Statements:** unchanged, every row they can run matches.
**Probe kit:** 14 / 14. **Suites:** all 25 pass (Text.Shaping 269, OpenType 76).

### Numbering

Used by this chat: R-TS-0131, R-OT-0060, items 122 to 124. Free: R-TS-0132 on, R-OT-0061 on, items 125 on. Kept for the
author: R-TS-0117 to 0119 and items 103 to 109.

## Integration 10: statements 15 and 16, and Bench's regression pack in the gate (Text.Shaping chat, 14 December 2026, D-520)

**The regression pack** (`bench-blackbox-regression-pack-v3.zip`, `3f0e7655…`; its own SHA256SUMS check) is in the gate:
`--regression <folder> --mods <folder>` (R-TS-0132).
- It shapes all 1,286 rows (statements F, 1 and 3 to 16) with their exact fonts, features and scripts, including the
  20 rows given as glyph names, which are read from 'post'.
- The 18 test-only copies were rebuilt from the pack's recipes with fontTools. Eight copies are byte-identical to
  Bench's; the ten that change GSUB or GPOS differ in bytes, from a different fontTools version, as the pack's
  README expects. Every row on them still matches.
- No oracle was run here: only the rows and the hashes were used.

On integrated-9 it found 29 rows that differ: statement 1 Q1 13, which the older checker had skipped, and statements
15 and 16. With the items below, **all 1,286 match**:

125. **A ligature that takes in the base takes the base's mask** (R-TS-0133). Ka + H + Ssa + H keeps the KSSA conjunct
     and a visible halant; 'half' no longer turns the conjunct into its half form (statement 1 Q1 13).
126. **The two-modifier limit holds in every Indic script** (R-TS-0135, extending R-TS-0128): Devanagari, Bengali,
     Gujarati, Odia, Gurmukhi (the nasal signs after a bindi count too), Telugu, Malayalam, Tamil and Kannada. A
     fourth modifier joins the third on its circle. The Tamil visarga stays outside the syllable, as before.
127. **After a vowel sign, a ZWJ also keeps the modifiers in the syllable, and one joiner before a second stays**
     (R-TS-0134, extending R-TS-0129). The second joiner starts a broken syllable with its circle.
128. **The default engine gives every GDEF mark advance 0, attached or not** (R-TS-0136). Statement 15 shows the
     reference does so under Latn whatever lookups run. The Indic engine keeps mark advances (R-TS-0103 confirmed,
     and R-TS-0104 too: the anchors replace x and y, and the earlier −98 was 'dist').
     - (a) **Built:** zero after GPOS. Pros: every row. Cons: a GPOS adjustment to a mark's advance under the default
       engine is overridden; no row shows one.
     - (b) Zero before GPOS. Cons: the same rows; a 'dist'-style lookup would leave a negative advance under Latn.

Each of 125 to 128 has a test that fails with its rule switched off. The four Latin rows of statement 15 wait on
Bench getting `LiPi-Sans-Latin.woff2`.

**Gate:** 100% on every set, PHASE TARGET MET at 29,493. **Regression pack:** 1,286 / 1,286. **Probe kit:** 14 / 14.
**Suites:** all 25 pass (Text.Shaping 273).

### Numbering

Used by this chat: R-TS-0132 to 0136, items 125 to 128. Free: R-TS-0137 on, items 129 on. Kept for the author:
R-TS-0117 to 0119 and items 103 to 109.


## Close-out (Text.Shaping chat, 14 December 2026, D-529)

Arun approved items 125 to 128 (D-529). Item 128 is built as option (a): the default engine zeroes mark advances
after GPOS. No code changed for the approval.

Closed out for the PR, with no output change:
- `README.md` (both copies): phases 1 to 3 built; `Script.Detect` splits mixed text; 'clig' on by default; every GDEF
  mark ends with advance 0 in the default engine; the Indic engine covers the nine scripts, reads consonant forms when
  first needed, keeps the first three GSUB stages inside a syllable, skips 'liga' and keeps mark advances.
- `CHANGELOG.md`: phase 3 is no longer "in progress"; the line that said `Script.Detect` was unchanged now points to
  the R-TS-0131 entry; the package needs Chuvadi.OpenType 0.2.0.
- The N5 statement for the Pdf wrapper is refreshed for the final API (r2, outside the repo): OpenType 0.2.0,
  diagnostic kinds 5, 6 and 8, the `Script.Detect` split, 'clig', and default-engine mark advances.

**Gate on the final tree:** every set at 100%, PHASE TARGET MET at 29,493; parity and the cluster map 36,594 /
36,594; font reader check clean. **Regression pack v3:** 1,286 / 1,286, 0 skipped. **Probe kit:** 14 / 14.
**Suites:** all 25 pass (Text.Shaping 273, OpenType 76).

Not in this PR: the glyph-outline API (items 129 to 136, with Arun). Left before the tag: the similarity recheck,
the D-73 timing run, and statement 15's four Latin rows.

### Numbering

No new rules or items. Free: R-TS-0137 on, R-OT-0061 on, items 137 on (129 to 136 are the outline API's). Kept for
the author: R-TS-0117 to 0119 and items 103 to 109.

## Integration 11 (r4): statement 15's Latin rows (Text.Shaping chat, 22 December 2026, D-615, D-623)

Bench answered the four Latin rows, restated with U+0323 (`inputs/phase3-blackbox-statement-15-latin-rows.md`). Phase 3
as packaged (r3, tree `9d1756d5…`) already gave rows 6, 7, 8 and the q control exactly as observed. It differed in two
places, both fixed here (D-623: folded into phase 3, one PR, nothing deferred):

- **Row 10.** Shaped as Tamil (or Devanagari) in the Latin font, which declares neither script, the dot below ended
  at 495; Bench sees 0. The Indic engine now keeps mark advances only when the font declares the script (new or old
  tag, GSUB or GPOS; DFLT doesn't count). Otherwise marks end at 0 as in the default engine.
- **The copy with the mark class removed.** r3 gave 0, since the old E9 b zeroing at attachment (R-TS-0027) was still
  in `LookupApplier`, under R-TS-0136's class rule. Bench sees 495. The attachment-time zeroing is removed: attaching
  never changes an advance, and only the GDEF mark class does (GPOS type 4: "advances of both glyphs are not
  affected").

The test `AnIndicScriptTheFontDoesNotDeclareZeroesMarkAdvancesAsInLatin` rebuilds S18's case and copies (undeclared;
tml2; taml; declared in GSUB only; no mark class). It fails on r3 (`[600, 495]` where `[600, 0]` is expected under
Tamil) and passes on r4.

Rule 5 item for Arun (number 167, the next free in the shared sequence):

167. **Mark advances: only the GDEF mark class zeroes them, and the Indic engine keeps them only for a script the
     font declares** (R-TS-0137).
     - Lean: as built. It follows Bench's statement and the GPOS spec, and moves nothing in the gate, regression
       pack v3 or probe kit.
     - Open point: whether a declaration in GSUB alone or GPOS alone counts. Either counts as built; Bench has been
       asked (D-623). Answered by statement 19, r5 below.

### Numbering

Used: R-TS-0137, item 167. Free: R-TS-0138 on, items 168 on (shared with OpenType). Kept for the author: R-TS-0117 to
0119 and items 103 to 109.

## Integration 12 (r5): statement 19, GSUB decides (Text.Shaping chat, 22 December 2026, D-633)

Bench's statement 19 (`inputs/phase3-blackbox-statement-19.md`) answers r4's open point. A script declared in GSUB
only counts: the mark keeps 495 under tml2, taml or dev2, attached or not. Declared in GPOS only, it doesn't count:
the advance is 0, as with neither. r4 counted either table, so it gave 495 for the six GPOS-only rows. r5 looks at
GSUB's script list only (R-TS-0138, superseding R-TS-0137 in part).

- The test now has S19's cases for tml2, taml and dev2: GSUB only, GPOS only and both. It fails on r4 (GPOS only gave
  495) and passes on r5.
- Two synthetic Gurmukhi fixtures declared gur2 in GPOS only, with no GSUB. Under the rule they now zero, as they
  should. Each gains a GSUB with no lookups that declares gur2, so the tests check what they meant to.
- **Regression pack v6** (1,401 rows; its 11 new test copies rebuilt from the recipes with fontTools, no oracle run;
  the two that don't touch GSUB or GPOS are byte-identical, the nine that do differ in bytes, as the README expects):
  - S18 24 / 24 and S19 20 / 20 on r5. On r4 they were 24 / 24 and 14 / 20; on r3, 18 / 24 and 10 / 20.
  - Every other statement passes, except 13 rows of S17 (P3-A16 to A19: joiners before pre-base matras, the D-415
    author's sections). They fail identically on r3, r4 and r5, so they were already there before r4. Shaping doesn't
    touch them; they're reported to the coordinator.

Item 167, updated: **mark advances: only the GDEF mark class zeroes them, and the Indic engine keeps them only for a
script the font's GSUB declares.**
- Lean: as built.
- Mixed tags are covered by the rule: only GSUB's tags matter, either one of the script's.
- One choice is the code's own, since Bench didn't test it: a GSUB script record with the tag counts even if it
  lists no features.
  - Pros: the simplest reading of "declares".
  - Cons: a font could declare a script it does nothing with.
  - The other choice: count it only with features, or only with a non-empty LangSys.

### Numbering

Used: R-TS-0138. Free: R-TS-0139 on, items 168 on. Kept for the author: R-TS-0117 to 0119 and items 103 to 109.

## D-415 statement 17 drop on r5 (items 103 to 106)

From the D-415 author chat, 22 December 2026 (D-646). Base: r5, tree `37bbd00b51eaea77b6b0dd94c57e522bff350735`.
Statement 17 (Bench's answers to `phase3-blackbox-questions-author-4.md`) and the question file are now in `inputs/`,
byte for byte (`0656e8b0…755dce` and `251bbd41…cdef9ff`).

On r5, pack v7 matched every row but 13 of S17. Those were the same 13 rows Shaping reported on r3 to r5. They come
from four causes:
- **Two in my final reordering** (items 103 and 104, 11 of the rows between them).
- **One in the lookup applier and one in the syllable grammar** (items 105 and 106, one row each). Both are in
  Shaping's code, so the edits there are as small as I could make them and carry their own TRACE tags.

103. **A joiner stays right after a moved pre-base matra** (R-TS-0117, superseding R-TS-0111 in part). In Malayalam and
     Tamil, final reordering moves the pre-base matra glyphs before the main consonant and reverses them (R-TS-0111). The
     joiner after the e has the e's position, so it was in that group and the reversal put it in front of the e. Bench
     shows it right after the e (P3-A16 4, 8, control 16; P3-A17 5, 6; P3-A19 4). Options:
     - (a) **built:** reverse only the matra glyphs, each keeping the joiners that follow it. Pros: all 9 rows; two or
       three pre-base matras still reverse as statement 9 P3-A1 showed. Cons: none seen.
     - (b) leave joiners out of the group. Cons: the joiner would end up between the e and the base only by accident of
       the move; it doesn't follow the vowel glyph when there are two.
     Test: `AJoinerStaysRightAfterTheMovedPreBaseMatra` (built tml2, mlm2 and mlym fonts). It fails on r5, and with the
     rule switched off only that test fails.
104. **Under mlym, a moved pre-base matra takes the rest of the syllable into one cluster** (R-TS-0118, superseding
     R-TS-0130 in part). Bench's mlym rows keep everything in cluster 0, where mlm2 keeps the ZWNJ's index for the ZWNJ
     and the anusvara. That holds even where the ZWNJ isn't crossed by any move (P3-A16 5, the two-part o). Options:
     - (a) **built:** under the old model only, everything from the pre-base matra to the syllable's end joins the
       smallest cluster; glyphs in front of the matra (a Ra + virama, P3-A17 6) keep theirs. Pros: the 4 mlym rows, and
       mlm2 and every other script unchanged. Cons: every mlym row observed has a ZWNJ after the matra, so "to the
       syllable's end" is the narrowest reading, not a proven extent. Without a ZWNJ the syllable is one cluster anyway,
       which is why the gate's old-tags lines don't move.
     - (b) leave it. Cons: 4 rows stay red.
     Test: `UnderTheOldModelAMovedPreBaseMatraTakesTheSyllableIntoOneCluster` (mlym all 0, mlm2 keeps 2). It fails on
     r5, and with the rule switched off only that test fails (and exactly the 4 mlym rows of pack v7).
105. **A context's input glyphs don't look past a ZWJ in the Indic syllable stages** (R-TS-0119, superseding R-TS-0109
     in part; Shaping's LookupApplier, one condition). Bengali `0995 09CB 200D 0981`: the font's 'abvs' lookup 160
     (LookupFlag 0) is a context, aa + candrabindu, that swaps them. We matched it across the ZWJ; Bench's output keeps
     the candrabindu after the aa-part and the ZWJ (P3-A16 3 against control 3). Options:
     - (a) **built:** a context's input stops at a ZWJ, as a ligature's components already do under LigatureStopsAtZwj.
       Backtrack and lookahead still look past one, and the default engine and the global stages don't change. Pros: the
       row matches; all of pack v7 (1,425 rows, every test copy included), the gate and parity are unchanged. Cons: it
       rests on one font's one lookup; R-TS-0109's "a ZWJ never stopped a context" came from backtrack and lookahead
       cases.
     - (b) only for lookups with LookupFlag 0. Cons: nothing observed distinguishes the flags.
     - (c) leave it. Cons: the row stays red.
     Test: `ASyllableContextInputDoesNotLookPastAZwj` (a built tel2 font with an 'abvs' swap context). It fails on r5,
     and with the rule switched off only that test fails.
106. **A broken syllable that starts with a vowel sign keeps a joiner before a modifier** (R-TS-0139, number
     provisional, superseding R-TS-0134 in part; Shaping's Tail, one condition). Devanagari `093F 200D 0901` with no
     base: Bench inserts one circle, with the i and the ZWJ in front of it. Our grammar applied R-TS-0134 only after a
     base, so the ZWJ and the candrabindu formed a second broken syllable, which meant two circles (P3-A18 control 5).
     Options:
     - (a) **built:** in a broken syllable whose first glyph is a vowel sign, a joiner followed by a modifier stays. A
       second joiner there isn't covered, because it wasn't observed. Pros: the row; nothing else in pack v7 or the
       gate moves. Cons: one row of evidence.
     - (b) the full R-TS-0134 (a second joiner too). Cons: not observed.
     Test: `ABrokenSyllableFromAVowelSignKeepsAJoinerBeforeAModifier` (DevaZwnj font). It fails on r5, and with the rule
     switched off only that test fails.

**Trace check on r5 plus this drop.** Every phase-3 rule I own (R-TS-0079 to 0096, 0110 to 0119, 0139) has one entry,
its TRACE tag in each file on its Code line, and every input file it cites. Superseded rules each point at the one that
replaced them. Open: R-TS-0079, 0088 and 0089 still name a decision as their source, though statement 14 confirmed them
(P3-A12, P3-A13); a confirming entry for each needs three more numbers.

**Checks on r5 plus this drop.** Build: 0 warnings. All 25 suites pass (Text.Shaping 278). The trace test passes. The
gate: every set at 100%, parity and cluster map 36,594 / 36,594, PHASE TARGET MET at 29,493. Pack v7: 1,425 / 1,425,
with the 38 test copies rebuilt from the pack's recipes by fontTools alone (no oracle run). The stage-7 probe kit
wasn't sent to me, so it isn't run here.

Numbering: R-TS-0117 to 0119 and items 103 to 106 used; R-TS-0139 used provisionally (Shaping's next free number).
Items 107 to 109 free.
## Statement 20 (Text.Shaping chat, 22 December 2026, D-645)

Bench's statement 20 (`inputs/phase3-blackbox-statement-20.md`) fills statement 19's two gaps, plus one more:
- mixed tags (new in one table, old in the other) count both ways round;
- a GSUB record with no features counts;
- another Indic script in GPOS changes nothing.

r5 already behaved this way, so no code changed. Run with regression pack v7 (1,425 rows; its 9 new copies rebuilt
from the recipes with fontTools, no oracle run; all of them change GSUB or GPOS and differ in bytes, as the README
expects, and their script lists were checked against the recipes):
- S20 24 / 24, S18 24 / 24, S19 20 / 20;
- every other statement matches, except the same 13 pre-existing S17 rows (with the D-415 author, D-645).

The test gains S20's cases: the four mixed-tag fonts, tml2 in GSUB with dev2 in GPOS, and deva in GSUB only. Item
167's one open choice, a GSUB record with no features counting, is now confirmed by statement 20 (rows B1 to B6).

## Statement 21 (Text.Shaping chat, 22 December 2026, D-653)

Bench's statement 21 (`inputs/phase3-blackbox-statement-21.md`) settles statement 20's two gaps:
- a GSUB record with no DefaultLangSys, only a named language system (full or empty), still counts;
- the buffer's language changes nothing, whether the record names it, doesn't, or it's another script's;
- a language can't stand in for a missing tag.

r5 already behaved this way, so no shaping code changed.

**Gate tool:** the regression runner now sets a row's `language` (BCP 47, pack v8 on) with `Language.FromBcp47`, which
maps `ta`, `hi` and `en` to `TAM `, `HIN ` and `ENG `, the tags the statement names. Rows without it shape with the
default language, as before (pack v3 still 1,286 / 1,286).

**Pack v8** (1,460 rows; v7's rows unchanged apart from the new `language` key; its 4 new copies rebuilt from the
recipes with fontTools, no oracle run, each checked to have no DefaultLangSys and one named language system):
- S21 35 / 35, and S18, S19 and S20 complete;
- every other statement matches, except the same 13 S17 rows (with the D-415 author).

The test gains S21's cases: tml2, taml and dev2 records with only TAM or HIN, shaped with the default language and
with `ta`, `hi` and `en`; and the unmodified case with `ta` and `en` under Tamil and Latin. A stricter rule that
needed a language system for the buffer's language is caught by the test.

## Integration 13 (r6): the D-415 statement 17 drop, with statements 20 and 21 (Text.Shaping chat, 22 December 2026, D-656)

The D-415 author's statement 17 drop (`d415-statement-17-d646.zip`, `dedc56e5…`; the note, patch and SHA256SUMS
checked) was applied to a fresh r5 exactly as delivered: tree `7c7442ad…`, as the author's note gives. The statement
20 and 21 commits (tests, inputs, the gate runner's row language) were then replayed on top. Their only overlap with
the drop was this report, where both had added sections at the end; both are kept, the drop's first.

**Review of the two edits in Shaping's code** (D-656 item 1). Both are as described, one condition each, with their own
TRACE tags:
- **R-TS-0119 (`LookupApplier`).** The one changed call is the input-glyph loop of `TryRule`, which all three context
  formats go through (the author's test uses a format 3 chain).
  - Backtrack and lookahead keep `context: true`.
  - The new condition only applies while `LigatureStopsAtZwj` is set, that is in the Indic basic and presentation
    stages. ccmp, locl, the global stages and the default engine are unchanged.
  - The reverse-chain lookup's input is one glyph, so nothing there changes.
- **R-TS-0139 (`Tail`).** The new branch fires only when the syllable is not after a base, `first` (where it starts)
  is a vowel sign, and one joiner is followed by a modifier. It is no wider than the one observed row (P3-A18
  control 5). The after-base behaviour of R-TS-0129 and R-TS-0134 is unchanged.

**Numbering** (D-656 items 1 and 2):
- **R-TS-0139 confirmed** for the author's rule. The only change to its entry is its "provisional" note.
- **R-TS-0140, R-TS-0141 and R-TS-0142** are allocated to the D-415 author, for the entries confirming R-TS-0079, 0088
  and 0089 from statement 14 (P3-A12, P3-A13). Shaping hasn't written those entries: they are the author's rules,
  and a trace entry needs its TRACE tag in the code its Code line names.
- Shaping's next free number is **R-TS-0143**.

Rule 5 items 103 to 106 are the author's, listed with the drop above, and logged for Arun with the author's lean
(D-656). Item 167 is settled by statements 19 to 21 ("as built").

**Pack v8 on this tree:** 1,460 / 1,460, every statement complete (S17 71 / 71, S18 to S21 complete). Text.Shaping 278
(r5's 274, plus the drop's four).

### Numbering

Used: R-TS-0139 (confirmed); R-TS-0140 to 0142 allocated to the D-415 author. Free: R-TS-0143 on, items 168 on.
Items 103 to 106 used by the author; 107 to 109 kept for the author.

## D-415 source fix: R-TS-0079, 0088 and 0089 confirmed by statement 14 (D-665)

From the D-415 author chat, 22 December 2026. On r5 plus the statement-17 drop (tree `7c7442ad…`), with the numbers
Shaping allocated. These three rules rested partly or wholly on a decision, and statement 14 has since confirmed them.
Each now has a superseding entry that names the statement as its source and leaves the rule unchanged:
- **R-TS-0140** supersedes R-TS-0079 in part: the Malayalam below signs U+0D44, U+0D62 and U+0D63 (P3-A13 6 to 10).
- **R-TS-0141** supersedes R-TS-0088 in part: the Telugu U+0C62 and U+0C63 (P3-A13 1 to 5, controls 16 to 19).
- **R-TS-0142** supersedes R-TS-0089: 'blwf' only after the base, in Telugu and Kannada (P3-A12 1 to 8, controls 1 to 13).

No behaviour changes, so there is no Rule 5 item. The code change is three TRACE tags with one comment line each, in
IndicCategories.cs.

Checks: build 0 warnings; all 25 suites pass (Text.Shaping 278, the trace test included); the gate is at 100% with
parity 36,594 / 36,594 and PHASE TARGET MET; pack v7 is 1,425 / 1,425 with the 38 test copies.

## Arun's decisions on items 103 to 106 (D-891)

Text.Shaping chat, 25 December 2026. Arun decided the D-415 author's statement-17 items, each as built (the plain-words
brief was D-890):
- **103 (A):** a joiner after a moved pre-base matra moves with it (R-TS-0117).
- **104 (A):** under the old Malayalam model, the moved matra takes the rest of the syllable into one cluster
  (R-TS-0118).
- **105 (A):** in the Indic syllable stages, a context's input doesn't look past a ZWJ (R-TS-0119).
- **106 (A):** a broken syllable that starts with a vowel sign keeps one joiner before a modifier, on one dotted circle
  (R-TS-0139).

No code changes. Item 167 was settled earlier, by statements 19 to 21. The CHANGELOG now lists the statement-17
behaviours with these decisions. Still open for the tag: the D-73 timing run (or a waiver) and the Windows gate run.

## D-73 waived for 0.1.0 (D-892)

Text.Shaping chat, 25 December 2026. Arun waived the D-73 speed comparison with Chuvadi.Pdf's old shaper for this tag,
on two conditions:
- **Windows numbers recorded:** he runs the gate's `--bench 200` once on Windows (the phase 3 APPLY's step 6b), so this
  library's speed on his machine is on record.
- **The head-to-head moves:** the comparison takes place at the step where Chuvadi.Pdf switches to this shaper. The Pdf
  chat times its old shaper against this one there, before switching.

The reason: the timing command for the old shaper (ShapingTiming) never arrived, and this chat may not write it (the
old shaper is the clean-room port). Nothing uses this shaper's speed before that switch, and its own figures are well
inside what callers need.

This supersedes the D-891 section's "still open" line for D-73. Left for the tag: the Windows gate run (step 6a), then
the PR.

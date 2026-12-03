# Phase 2 report: the Indic core and the north Indic scripts

Branch `feat/shaping-phase2`, from main c44af96 (Markup 1.2.0); at the exit, on main cd48b05 (Fonts 1.2.0), delivered
to the D-428 train. Plan:
`claude/shaping-phase2-plan.md` (D-386). Phase 2 of design note v1: "Indic core and north: Devanagari, Bengali, Gujarati,
Gurmukhi, Odia; Language.FromBcp47 (P12)". Exit: those syllables and words, and oldtags Devanagari 3,428 of 3,428.

## Decisions in force

- D-386: C1 to C11 approved as leaned; the 14-item rule 5 list in the plan approved; order Devanagari, Gujarati,
  Gurmukhi, Bengali, Odia; one PR at the exit, with the queued items. HarfBuzz is test data only (rule 1).
- D-393 (rule 6): every public path gives the right result for a general user, the defaults are correct, and anything
  right only in special cases stays internal.
- D-395: the order stands, no early phase-1 release; D-206 P13(a) and D-323 stand.
- D-408 and D-410: phase 2 paused from 17 November and resumed on 24 November in the combined plan; R6-1 approved as
  (a); the similarity check for phases 1 and 2 approved.

## Inputs (black-box, filed as received under `inputs/`)

| File | What | SHA-256 |
|---|---|---|
| phase2-blackbox-questions.md | Q1 old tags, Q2 dotted circle | 629f5e38cd1478329dc22e6b4d3916448c6806844e6f5514825d932af7982e03 |
| phase2-blackbox-statement.md | answers to Q1, Q2 | 916df73c0ea781329b83e35db0368768351c1a824e60f33201ceca6debf6ff93 |
| phase2-blackbox-questions-2.md | F1 Ra H Ra H C, F2 the old-tag ZWNJ cluster | f4e862ed9283b11ba77e54b57261ed2ab64ad357abd58ee8671feb44e2b5bb8a |
| phase2-blackbox-questions-3.md | G1 to G9, word-level behaviour | f93e8a03f7f7f6bac2bb9528e0fcf1f3c28c856143819d87db1566dbf74b8f4f |
| phase2-blackbox-statement-3.md | answers to G1 to G9 | d722ad7f93abd74cfb52a3374831b07c9b6caa41a0d7b5bf019a9ec1c3d553db |
| phase2-blackbox-questions-4.md | H1 to H10, what is left in the words | 811fbcb0f5300d09ba8f7ef04765fdece32a4f8afabc6770fc109a41cff4932b |
| phase2-blackbox-statement-4.md | answers to F1, F2 and H1 to H10 | 0894271f848c3f0b678a98e1504f632c3d491eca355e5a8c42deb97e822b121b |
| phase2-blackbox-questions-5.md | S5-1 to S5-5 (the D-415 author's) | dff9f55b5729f55916e007466081a7418a540817fec60ba5acc0898683ad3e66 |
| phase2-blackbox-statement-5.md | answers to S5-1 to S5-5 | eb74968c25bb22e1382b02e36e5749da5b9783d8c28985fb080d170fbde2e36a |
| phase2-blackbox-questions-d415-nukta.md | N1 to N3, the Odia base nukta before halant + consonant (the D-415 author's) | 447458fd56f55c3a3544b4b1b2a091e52b3806a8b0d59ff504c18d7ec16eebc2 |
| phase2-blackbox-statement-8.md | answers to N1 to N3 (the D-415 author's), Odia | 82aeab9391ae453a9e4cc3256afbee682c396abbd6cbe7973f297c61994d6682 |
| phase2-blackbox-questions-6.md | J1 to J4, Bengali and Odia leftovers | baa22d01560c0d260aa321fc572e7ccb19813f69e183ae622d577a7302de66df |
| phase2-blackbox-statement-6.md | answers to J1 to J4 | 3339920beadf01effa15ccf6eb268974bf16dedc777e3692db05ad33707ce880 |
| phase2-blackbox-questions-7.md | K1 to K3, the last phase-2 lines | 3b3f1817ba17dd2ae9f92bb90a0a033879c8b934d782546f694b3c4c0e097358 |
| phase2-blackbox-statement-7.md | answers to K1 to K3 | 61c334f40ca52716151b13e5c1a63716b951f7737638989f0c33afd1f3530c4b |

Questions 5 and statement 5 (S5-1 to S5-5) and statement 8 (N1 to N3) answer the D-415 author's questions:

Similarity check of phases 1 and 2 (D-410): CLEAN, no must-fix, four review items with no action, three process notes
(P-1 to P-3, done). Its annex reached this chat by a routing mistake; under D-415 (option c) a fresh author chat makes
the statement-4 changes to the Indic category and position code, and the Checker rechecks the exit zip (record:
`claude/shaping-annex-firewall-incident-2026-11-25.md` in the project).

Rule 2 in practice: the corpus lines were only grouped into behaviour classes to ask about; every rule comes from a
spec, a statement's words or a decision. Each statement-backed rule cites the probe it rests on.

## What is built (trace R-TS-0043 to R-TS-0078)

- **Dispatch (R-TS-0043):** the five scripts go to the Indic engine; the south scripts keep the phase-0 path.
- **Model (R-TS-0044, R-TS-0057):** new tags first, then old, then DFLT; an old tag gives the old model.
- **Categories (R-TS-0045):** from UCD Indic_Syllabic_Category, with the overrides the statements showed.
- **Syllables (R-TS-0046, R-TS-0056, R-TS-0060):** a hand-written matcher over the spec's patterns, with the repeats,
  breaks and placeholder bases from the statements, and the "Do Not Use" spellings.
- **Clusters (R-TS-0047):** a union over source clusters; merges only for ligatures and movement.
- **Consonant forms (R-TS-0048):** read from the font's rphf, half, pref, blwf and pstf, once per plan.
- **Base and reph (R-TS-0049); positions and initial reordering (R-TS-0050); masks (R-TS-0051).**
- **Stages (R-TS-0052) and final reordering (R-TS-0053),** Bengali init after it.
- **Joiners (R-TS-0054); dotted circle (R-TS-0055); always-on features (R-TS-0058).**
- **Language.FromBcp47 (R-TS-0059)** and the generator `tools/Chuvadi.Text.Shaping.LangGen`.
- **Script.Detect (R-TS-0061),** the default script (R6-1).
- **Statement 4, this chat:** substitution looks past a ZWJ (R-TS-0062); halant + ZWNJ, the nukta letters and joiners
  in the tail (R-TS-0063); the old-tag ZWNJ cluster (R-TS-0064).
- **Statements 4 to 6, the D-415 author:** R-TS-0065 to R-TS-0072 and R-TS-0075 (items 34 to 51).
- **Statement 6, this chat:** the basic and presentation forms stay inside the syllable (R-TS-0073); Bengali Yya only
  (R-TS-0063); word start for init (R-TS-0074).
- **Statement 7, this chat:** a ZWJ stops 'mark' attachments outside Devanagari (R-TS-0076); the halant on a dotted
  circle (R-TS-0077); Gurmukhi Ya + yakash (R-TS-0078).
- **Default path:** R-TS-0022 (ligature clusters merge through the union) and R-TS-0026 (mark-to-mark on a ligated
  mark) updated; no default-path output changed.

## Results (Linux, main cd48b05 plus this branch, 27 November 2026)

Gate (D-68 features, default language, byte[] parity on every line), `--expect-lines 17629`: PHASE TARGET MET.

| Set | Devanagari | Gujarati | Gurmukhi | Bengali | Odia |
|---|---|---|---|---|---|
| Syllables | 2428/2428 | 2250/2250 | 2039/2039 | 2102/2102 | 2158/2158 |
| Words | 1000/1000 | 1000/1000 | 1000/1000 | 1000/1000 | 1000/1000 |

- Old tags, Devanagari: 3,428 of 3,428. Latin 852 of 852; cpsp-on 358 of 358; parity 36,594 of 36,594.
- South scripts and oldtags Malayalam unchanged (phase 3).
- Phase-start figures on the same lines (phase-0 path): syllables 159, words 692, oldtags Devanagari 180.

Black-box probes, run as test data: statement 3, 75 of 75; statement 4, 107 of 107; statement 5, 149 of 149 (the
author's run); statement 6, 95 of 95; statement 7, 134 of 136. The two left are controls, not questions: K2 control 9
(Odia Ka + ZWNJ + ai: a substitution looks past the ZWNJ; open, below) and K3 control 6 (Gurmukhi Ka + halant + Ya +
udaat: the udaat goes in front of the post-base Ya; for the D-415 author).

Tests:
- Chuvadi.slnx builds with 0 warnings and 0 errors.
- Chuvadi.Text.Shaping 202 passed, 1 skipped (exact Tamil glyphs, phase 3), trace check included; it was 108.
- Chuvadi.OpenType 66 of 66. Every other suite passes; Chuvadi.Print.Xps.Tests is Windows only, for Arun's run.
- The eight manual test programs pass (Print skips its two Windows-only checks).

New tests:
- `IndicTests` (this chat): 34 Indic cases on built fonts, plus statement 6 (the syllable-bound forms, Bengali nukta and
  Yya, init after a format character) and statement 7 (the ZWJ and 'mark', the halant on the circle, Ya + yakash). Each
  new one was checked to fail with its rule switched off.
- `IndicPositionsTests` (the D-415 author): 21 tests (items 44, 49, 51).
- `LanguageTests` (30 cases), the two queued flag tests in `EngineTests` and the ZWJ look-past test.

## Resources (rule 4)

- **Size:** Chuvadi.Text.Shaping.dll 163 KB on main, 195 KB here (+32 KB), of which the language table is about 9 KB.
  The plan's estimate was 40 to 60 KB of IL; the core came in smaller.
- **Allocation:** none per call, for Indic shaping into a `GlyphBuffer` as for Latin (tested). The Indic plan is
  built once per font and options and cached with the existing 16-plan cache.
- **Speed here** (Linux container, gate `--bench 200`, words, microseconds per call, 27 November):

| Script | Font cached | Font loaded on every call |
|---|---|---|
| Latin | 7.75 to 10.24 | 25 to 27 |
| Devanagari | 27.25 | 248.99 |
| Gujarati | 10.91 | 81.14 |
| Gurmukhi | 7.07 | 61.36 |
| Bengali | 45.87 to 49.85 | 669 to 712 |
| Odia | 15.38 | 160.07 |

  This two-core container moves by a quarter or more between runs. In one session, the tree before statement 6
  (5606b9f) and the exit gave Bengali 48.21 and 49.85, Devanagari 27.32 and 27.41, Odia 15.76 and 15.38: the rules
  of statements 6 and 7 cost nothing measurable. Arun's Windows run is the reference.
  The "loaded on every call" column is dominated by building the Indic plan, which reads every consonant's forms from
  the font: about 1.2 ms for LiPi Sans Bengali and 0.45 ms for Devanagari on the first shaping after a load, against
  0.12 ms for Latin. Reading the forms alone is about 410 µs of Bengali's. Callers that keep their `ShapingFont`, as
  Layout and the Pdf wrapper do, pay it once per font. Options for phase 4 (the speed gate), for Arun:
  - (a) read a consonant's forms when a syllable first needs them, instead of all at plan build;
  - (b) leave it, since the cached path is what callers use.
  
  Lean (a) in phase 4. No behaviour changes either way.
- **D-73 comparison** against Chuvadi.Pdf 3.31.0 (C10), with 3.35.0 alongside: needs Pdf's ShapingTiming run on Arun's
  machine. The exact command comes from the Pdf chat; ours is the gate's `--bench 200` above.

## Rule 5 list for the phase-2 PR

Items 1 to 14 are the plan's list, approved in D-386. Item 2 is superseded by item 15. These come on top, each from the
statements or the specs as cited in the trace:

15. **Clusters merge only where glyphs combine or move** (R-TS-0047). This replaces the plan's "one cluster per
    syllable". The default engine now merges through the same union; no default-path line changed.
16. **Positional features** (R-TS-0051): blwf and abvf apply to the whole syllable; pref and pstf only after the base.
    A spec reading.
17. **Mark-to-mark on a ligated mark** (R-TS-0026): a mark glyph made by a ligature counts as ligature ID 0, so marks
    attach to it. This touches the default path too.
18. **A ligature in Indic text is the base when any component was** (R-TS-0022).
19. **Categories** (R-TS-0045):
    - digits, the ASCII ones too, are bases;
    - Consonant_Medial (the Gurmukhi yakash) is a vowel sign;
    - Gemination_Mark is a modifier;
    - Tone_Mark is a vedic sign;
    - a mark of the script's block with no category is a vedic sign.
20. **Syllable grammar** (R-TS-0046):
    - repeated nuktas stay;
    - a matra after a halant, modifier, vedic sign or anudatta breaks the syllable;
    - the spec's `[A]` slot after the base is not used;
    - a joiner may stand between the base and a matra or modifier.
21. **"Do Not Use" vowel spellings get a dotted circle** (R-TS-0060).
22. **Positions that depart from the spec tables** (R-TS-0050):
    - the Gujarati reph is AfterPost;
    - the Gurmukhi top matras are AfterPost;
    - Devanagari matras the table doesn't list are AfterSub;
    - in Bengali and Odia, a matra the table doesn't list takes its side's class, and a top one keeps its place;
    - modifiers keep their typed order.
23. **Odia reph, step (c)** (R-TS-0053): placed after every glyph at AfterMain. A spec reading.
24. **Bengali init** goes on the first glyph of a word-initial syllable after final reordering. A word starts after
    anything that isn't a letter or mark.
25. **`Language.FromBcp47`** (R-TS-0059):
    - only codes with one current registry tag are mapped; the 79 with several tags (Chinese and Malayalam among them)
      give the default (R6-2 lean);
    - deprecated rows are skipped;
    - extended language subtags count as the language;
    - `_` is read as `-`.
26. **New tool and input:** `tools/Chuvadi.Text.Shaping.LangGen`, and the Library of Congress ISO 639-2 list as a
    pinned input (sources.md). No shared file changes; tools aren't in Chuvadi.slnx.
27. **For Indic text, ranged feature settings use mask bits below 60**; bits 60 to 63 hold rphf, half, pref/pstf and
    init.
28. **`ShapeOptions.Script` defaults to `Script.Detect`** (R6-1 (a), D-410; R-TS-0061). The run is shaped as the script
    of its first character that is not Common, Inherited or Unknown, or as Latin when it has none. Before, the default
    was Latin. Text whose first letter is Latin, text with no letters, and every call that sets a script are unchanged;
    a caller who left the default and passed non-Latin text now gets that script's shaping. `Script.Detect` is new API
    (`default(Script)`, shown as "Detect"). No allocation per call (tested).
29. **Substitution looks past a ZWJ that a rule doesn't name** (R-TS-0062, statement 4 H1). This narrows E8 a and
    touches the default path: f + ZWJ + i now makes the fi ligature (ZWNJ still blocks it). No Latin, cpsp-on or
    parity line changed. For Indic text it is switched off until the fresh chat's rule for the consonant after halant
    + ZWJ is in (see the handover).
30. **Halant + ZWNJ ends a consonant chain** (R-TS-0063, H2). Before, the chain went on past it, as the spec grammar
    allows.
31. **Bengali: a consonant with a nukta after a halant starts its own syllable** (R-TS-0063, H7).
32. **A joiner may stand before a halant** in the tail, and a ZWNJ right after the modifiers, or between the base and
    a nukta or vedic sign, stays in the syllable (R-TS-0063, H3).
33. **Old tags: a ZWNJ after a halant joins the cluster before it** (R-TS-0064, F2).

Items 34 to 44 are the D-415 author's (the statement-4 Indic category and position edits). Where a choice had options,
they are listed with pros and cons; the one built is marked, and Arun decides.

34. **The consonant after halant + ZWJ is the base, and no ligature reaches across halant + ZWJ** (R-TS-0065; H1 6, 9 to
    13; H9 1, 2; statement 3 G8 1 to 5). Substitution now looks past a ZWJ for Indic text too, which supersedes the last
    sentence of item 29. This needs a change in the original chat's applier code (R-TS-0062): a new internal property
    `LookupApplier.NoLigatureLookPastMask` (0 after every Reset, so the default path is unchanged; the Indic engine
    sets it). The options for how to keep the conjuncts from forming:
    - (a) **built:** ligatures don't look past a ZWJ that stands between a halant and a consonant (marked by mask
      bit 59); contexts still do. Pros: every probe of the class passes, statement 3 goes to 75 of 75, Devanagari words
      to 1,000 and Bengali words up 16, nothing regresses. Cons: a small change in the applier, which isn't this chat's
      file.
    - (b) look past ZWJ only outside the basic forms (off for nukt to cjct). Pros: Indic-only. Cons: the 'pres'
      conjuncts still form across the ZWJ (11 words and 4 oldtags lines regress) and the Bengali contexts of H1 9 and 12 sit in the basic
      features, so they still fail.
    - (c) never look past a ZWJ after a halant, contexts included. Cons: H1 9 and 12 fail (the contexts need it).
35. **Ranged feature settings for Indic text use mask bits below 59** (was 60; item 27): bit 59 marks the halant + ZWJ of
    item 34.
36. **Avagraha and Bengali U+09FC are bases** (R-TS-0066, H4): no circle, no reph, and the signs after them stay with
    them. U+09FE is a syllable modifier (UCD Syllable_Modifier), so a visarga may follow it with no circle. Options for
    a vowel sign after an avagraha, which H4 didn't test:
    - (a) **built, interim:** only what H4 observed (nukta signs, modifiers, vedic signs, U+0B55); any other vowel sign
      keeps its circle. Pros: claims nothing H4 didn't show; no regression. Cons: may be too narrow (Bengali word 1708,
      09FC + 09D7, still fails).
    - (b) every mark follows, as the statement's summary words read. Cons: four words regress (Gujarati 3936, Bengali
      1354, Odia 4905, 4967 all show a circle before a vowel sign after an avagraha); one gains (1708).
    Bench question S5-1 asks. **Resolved by statement 5: see item 45.**
37. **Sign order** (R-TS-0067; H5, H6, H8, H10): the Gurmukhi yakash, adak bindi and tippi and the Gujarati shadda may
    stand before a vowel sign; a yakash after a vowel sign or a modifier, and a Gurmukhi udaat after adak bindi or
    bindi, start a broken syllable; adak bindi or bindi may follow an udaat; the Gujarati shadda keeps its typed place
    (so the reph goes after it, before the visarga). Options for which vowel signs may follow the shadda, adak bindi and
    tippi:
    - (a) **built, interim:** the ones H5 observed (after the shadda 0AC8, 0AC1, 0AE2; after adak bindi or tippi 0A40).
      Pros: no regression. Cons: the shadda with other vowel signs is a guess either way.
    - (b) every vowel sign, as the summary words read. Cons: Gurmukhi words 2875 and 2978 regress (circle before the
      top vowel signs 0A47 and 0A4C after adak bindi or tippi).
    Bench question S5-2 asks. **Resolved by statement 5: see item 46.**
38. **Old model: blwf skips the base, and a below-base consonant takes its halant after it** (R-TS-0068; F1 3, 6, 8).
    This changes the mask the old model gives blwf in IndicPlan (not a new bit). Oldtags Devanagari goes from 3,386 to
    3,426 of 3,428.
39. **A ZWNJ after the modifiers goes in front of them** (R-TS-0069, H3 8).
40. **Odia U+0B53 and U+0B54 take AfterMain**, the class the MS-ORYA table gives the top signs; U+0B55 still keeps its
    typed place (R-TS-0070; H9 6; statement 3 G9). Before, every unlisted Odia top sign kept its place. Only a .notdef
    shows this: the font has neither character.
41. **R-TS-0050's Source line names the spec text for each consonant position** (Checker's R-2). Text only.
42. **The pre-base matra after C + halant + ZWJ + C** now goes after the ZWJ, in front of the consonant that follows
    it, because that consonant is the base (item 34) and MS-* "Reorder matras" puts the matra "after last standalone
    halant glyph … If ZWJ or ZWNJ follow this halant, position is moved after it". The one corpus line with it, Odia word
    4438, expects the matra at the start of the syllable and is now the only line that regresses. Options:
    - (a) **built:** the spec text, and ask the bench (S5-3). Pros: from the spec; no corpus fitting. Cons: one
      regression until the answer.
    - (b) hold item 34 back for Odia. Cons: Odia rows 41 and 100 (H1 13, H9 2) fail again, and nothing in a statement
      says Odia differs.
    **Resolved by statement 5: see item 47.** Option (a)'s spec reading was wrong for this case.
43. **Tail for an avagraha base takes no vowel sign but U+0B55** (part of item 36, listed for the grammar,
    R-TS-0046).
44. **New tests:** `tests/Chuvadi.Text.Shaping.Tests/IndicPositionsTests.cs` (15 tests, built fonts, one no-allocation
    test). No change to the original chat's test files.

Items 45 to 49 are the D-415 author's follow-up from statement 5 (the answers to S5-1 to S5-5).

45. **U+09FC takes every vowel sign, with no circle; an avagraha takes none** (R-TS-0066, S5-1). The avagraha half
    confirms item 36(a). Ra + halant before either makes no reph (S5-1 13, 14), as built. Bengali word 1708 now
    passes.
46. **Every vowel sign may follow the Gujarati shadda; only ii may follow the Gurmukhi adak bindi and tippi**
    (R-TS-0067, S5-2). This widens the shadda's interim list from item 37 and confirms the Gurmukhi one. The yakash
    already took every vowel sign.
47. **A pre-base vowel sign goes in front of the whole cluster over halant + ZWJ** (R-TS-0071, S5-3). A halant followed
    by the marked ZWJ of item 34 isn't a target for the pre-base matra. Odia word 4438, item 42's one regression,
    passes again.
48. **Reph step (b) runs in Gujarati and under old tags** (R-TS-0072, S5-4, S5-5; MS-GUJR's Ra + halant + Da example).
    This is a behaviour change to R-TS-0057, which said old tags never use step (b), and to R-TS-0053's "reph class not
    AfterPost" condition: Gujarati's AfterPost (statement 3 G6) now governs step (e) only. The bench read S5-4 as a
    syllable split after a consonant with no half form. The spec's own rules, step (b) and the pre-base matra after
    the last standalone halant, give the same output with no new rule, so no split was added.
    - This changes one of the original chat's tests: `IndicTests.AnOldTagNeverPlacesTheRephAfterAnExplicitHalant`
      pinned the old behaviour. It is renamed `AnOldTagPlacesTheRephAfterAnExplicitHalantAsANewTagDoes` and now expects
      the reph after the halant under deva, as under dev2. Flagged for the original chat and Arun.
    - With items 45 to 48, the four Gujarati syllable lines, Gujarati word 3432, oldtags 1654 and 1717 all pass:
      Gujarati syllables and words and oldtags Devanagari reach 100%.
49. **New tests:** four more in `IndicPositionsTests.cs` (19 in all), and the no-allocation test now includes U+09FC +
    vowel sign.

Items 50 and 51 are the D-415 author's, from statement 6 J4 5 to 9 (the Text.Shaping chat's brief).

50. **Odia: the i and the ai's U+0B56 part go between a base and its nukta when a halant + consonant follows**
    (R-TS-0075). So Rha + halant + Ja + i or ai draws as Ddha, the sign, the nukta, then the subjoined Ja. Odia word
    4558 and statement 6's five J4 lines now pass. The options for how wide the rule goes:
    - (a) **built, interim:** only those two signs move, in a step after the initial sort. Pros: it claims only what J4
      shows; the candrabindu, U+0B53 to U+0B55 and the reph stay where they were. Cons: a narrow, code-point step
      until the bench answers.
    - (b) the base's nukta takes the position of the halant + consonant after it. Pros: a general position rule, and
      it also passes every gate line and probe. Cons: it moves the candrabindu, U+0B53 and U+0B54 in front of the
      nukta too, and the Odia reph (AfterMain) along with them, none of which a statement shows.
    The coordinator chose (a) until the bench answers D-415 questions N1 to N3. **Resolved by statement 8: see item 52.**
51. **New tests:** two more in `IndicPositionsTests.cs` (21 in all), and the no-allocation test now includes Rha +
    halant + Ja + i.

Item 52 is the D-415 author's, from statement 8 (the answers to N1 to N3).

52. **The base's nukta takes the BelowBase position before halant + consonant** (R-TS-0075, statement 8). This is item
    50's option (b), and it replaces the interim code-point step. Statement 8 shows that the candrabindu, U+0B53,
    U+0B54 and the reph also go between the base and its nukta, and that U+0B55, e, aa, ii, 0B57, u, vocalic l,
    anusvara and visarga don't. That is exactly the signs whose position falls after the base and before the
    below-base consonants, plus the AfterMain reph.
    - Only Odia has signs in that range, so the other scripts are unchanged, and every gate line is as before.
    - All 65 lines of statement 8 (rows and controls) match. The tests change: the candrabindu now goes between, and
      new cases cover the reph and U+0B55 (21 tests in all).

Items 29 to 44 were approved in D-429 with every lean, (a) on item 34. Items 53 to 59 are this chat's, from
statements 6 and 7:

53. **The basic and presentation forms match inside one syllable** (R-TS-0073; MS-* "All shaping operations are done
    on a syllable-by-syllable basis, independent from other characters"; statement 6 J3, J4 3, 4). No ligature or
    context reaches across a syllable boundary. Decision inside it: `locl` stays in the unlimited first stage, and
    `calt` with the discretionary features (the specs list it with the presentation forms); no statement tests either.
54. **Bengali: only Yya after a halant starts its own syllable** (R-TS-0063 narrowed; statement 6 J1). Any other
    consonant with a nukta stays in the syllable; where the font has no form for the pair, the halant stays visible.
55. **No Bengali init after a format character** (R-TS-0074; statement 6 J2): ZWJ, ZWNJ and U+00AD before the syllable
    block init, as a letter or mark already did.
56. **In Indic text other than Devanagari, a ZWJ stops 'mark' feature attachments** (R-TS-0076; statement 7 K2). ZWNJ
    never does, and 'abvm' and 'blwm' positions look past both joiners. Decision inside it: Devanagari is taken as an
    exception of the script, not the font; the statement couldn't separate the two with these fonts. Options:
    - (a) **built:** by script (Devanagari exempt). Pros: matches every probe in all five scripts. Cons: if it's the
      font after all, another Devanagari font would differ.
    - (b) by a font property. Cons: the statement found no font data that tells them apart.
57. **A halant on the dotted circle takes the next consonant when that consonant has a below-base form, or a post-base
    form with no further halant + consonant** (R-TS-0077; statement 7 K1). Only one. Without such a form, the consonant
    starts its own syllable, as before.
58. **Gurmukhi Ya + yakash after a halant starts its own syllable** (R-TS-0078; statement 7 K3): no post-base Ya.
59. **New tests:** six in `IndicTests` (three per statement), each checked against its rule switched off.

R6-1 (rule 6) is item 28, built as approved in D-410.

## Still open at the exit, 27 November

Every phase-2 corpus line matches. Left, none of them a corpus line:
- Odia Ka + ZWNJ + ai (statement 7 K2 control 9): the ai's U+0B56 part takes its form after a consonant even with a
  ZWNJ between, so a substitution context looks past a ZWNJ there; R-TS-0062 says ZWNJ is never looked past. One
  control, no question asked yet. Lean: a question in phase 4.
- Gurmukhi Ka + halant + Ya + udaat (statement 7 K3 control 6): the udaat goes in front of the post-base Ya. For the
  D-415 author (positions).

Kept open from phase 1, not in the corpus: the rounding of an odd half advance; the fallback classes placed by analogy
with the horn; a mark after a ligature in a font without GPOS.

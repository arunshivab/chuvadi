# M-06 reference comparison: first run and triage (D-197 a, D-429 T7), 27 Nov 2026

Markup chat. Markup 2.0.0 work tree (train-base 2). Tools and how to run them: `tests/Chuvadi.Markup.Tests/Compare/README.md`.

This page describes each category in contract terms and doesn't quote reference output (firewall). The output is in
the CI report only.

## Numbers

30,395 inputs: 10,395 gate inputs and 20,000 generated ones.

| Reference | Same as Markup | Differ: gate inputs | Differ: generated |
|---|---|---|---|
| commonmark.js 0.31.2, compared with Markup CommonMark | 26,321 | 1,377 | 2,697 |
| cmark-gfm (cmarkgfm 2025.10.22), compared with Markup GFM | 27,337 | 2,196 | 862 |

7,132 entries in all go in `known-differences.txt`.

## By category

Each input is counted once, in the first category that applies.

| Category | commonmark.js | cmark-gfm | What it is |
|---|---|---|---|
| A. U+000B or U+000C in the input | 2,395 | 956 | Decided under rule 5: D-141, D-143, D-157 (and D-174 for labels). Markup follows the specification's definition of whitespace; the references use C-library whitespace |
| B. U+00A0, U+2028, U+2029 or U+0085 | 1,147 | 384 | The same rulings |
| C. U+0000 | 34 | 66 | Insecure character replaced with U+FFFD, as the specification says. The references differ in where they replace it |
| D. A symbol outside the BMP (emoji) | 42 | 115 | CommonMark 0.31.2 counts a Unicode symbol (category S) as punctuation for delimiter runs. Markup applies this to the whole of Unicode. One reference doesn't apply it outside the BMP, and the other follows CommonMark 0.29, which used P only |
| E. Characters whose Unicode case folding is special (ẞ, ß, İ, ı, K) | 74 | 285 | Link-label matching uses full Unicode case folding. The references use their own tables |
| F. Everything else | 382 | 1,252 | See below |

**Strongest signal (CommonMark side).** These are inputs where commonmark.js (CommonMark 0.31.2) and cmark (CommonMark
0.29, no extensions) give the same output and Markup differs:
- there are 46 of them;
- all are in categories A to D: 25 A, 9 B, 4 C, 8 D;
- none is in E or F.

## Category F against commonmark.js (382)

In 378 of the 382, Markup's output is the same as cmark's (0.29). The groups:

1. **Character references inside autolinks (about 330).** Markup decodes them, as it does in every other URL. The
   specification says references are recognised in any context except code spans and code blocks. cmark does the
   same as Markup; commonmark.js keeps them literal. 4 inputs differ from both references; they are this case too,
   and cmark reads the line differently there.
2. **Raw HTML inside an image description (about 15).** Markup writes the description's plain text, escaped, in
   `alt`. commonmark.js writes the raw HTML into the attribute.
3. **An HTML block start (type 7) on a line after a list item's paragraph (3).** Markup and cmark end the list and
   start an HTML block. commonmark.js treats the line as lazy continuation of the paragraph. The specification
   doesn't settle the order of those two rules.
   - This is a **rule 5 candidate**. Today's behaviour is frozen in the gate.
4. **A tab before the line ending after a hard line break (2).** Markup removes it with the spaces, as D-143 does for
   paragraph content; commonmark.js keeps it.
5. **A lone `%` in an autolink (2).** commonmark.js percent-encodes it; Markup keeps it as written.

## Category F against cmark-gfm (1,252), triaged class by class (D-509, MK-14, 14 Dec 2026)

The first triage explained these 1,252 with one reason (the CommonMark changes from 0.30 and 0.31). The feature-output
audit (D-505) showed that a blanket reason can hide a defect, so each input is now placed by a fixed rule, using a
third rendering: cmark-gfm's core alone, with no extension (CommonMark 0.29).

| Class | Inputs | Rule | Verdict |
|---|---|---|---|
| R. Already a CommonMark-side difference | 63 | Markup's CommonMark output differs from commonmark.js too | The groups of the commonmark.js section above |
| V. Core version | 60 | cmark's core (0.29) differs from commonmark.js (0.31.2), and Markup's CommonMark output equals commonmark.js | Specification: Markup implements CommonMark 0.31.2 |
| X. In a GFM extension | 1,129 | The two cores agree with each other and with Markup | Below |

The 1,129 in class X:

| Group | Inputs | Verdict |
|---|---|---|
| Inputs from the sets frozen under D-232, D-237 and D-242 (diff-core, diff-full, diff-domain), each carrying its ruling in the case meta | 1,113 | Arun's rulings: G2 (501), N6 (210), K (166), N2 (150), G3 (43), G6 (15), N5 (13), N1 (7), N4 (5), C1 (2), N3 (1). Almost all are extended autolinks and their domains |
| The GFM tag filter applied inside raw HTML that is not a tag (an HTML comment, a CDATA section, text in an HTML block) | 10 (1 fuzz, 9 generated) | Markup filters there too; cmark-gfm filters tags only. The safer side, and frozen behaviour. A question for Arun, because it changes text inside a comment (Q1 in the D-514 note) |
| `~` next to emphasis | 4 (generated) | With strikethrough on, cmark-gfm also changes how `*` and `_` runs next to `~` flank. GFM's strikethrough section doesn't change the emphasis rules, and the cores (with `~` as ordinary punctuation) agree with Markup. Specification |
| An underscore in the last domain label of a URL | 1 (generated) | The same rule as the G2 and K rulings |
| A task marker in a list item that starts on the same line as its parent's (`- - [X] …`) | 1 (fuzz) | Markup makes it a task item; cmark-gfm doesn't. GFM 0.29 doesn't decide. Frozen behaviour; a question for Arun (Q2 in the D-514 note) |

**Result:** every one of the 1,252 has a recorded reason, and none is a Markup defect. On the GFM spec examples,
Markup's score is 651 of 672, as published.

**Corpus gaps closed (MK-14).** The audit's headerless tables were invisible because no input had an all-empty header
row. The export now ends with 42 fixed `probe-` inputs (after the generated ones, so no earlier id changed): headerless
tables, footnotes, URL, `www.` and email text, whitespace at emphasis edges, `~` next to emphasis, task items and the
tag filter inside comments. And cmark-gfm now runs with footnotes on, as Markup's GFM mode does since D-513. 20 new
known differences come from this: the 5 headerless tables and the 12 footnote inputs (both wait for the clean-room
revision 11, after which they must disappear and the list is updated), and three already explained above (an
underscore in a domain, `~` next to emphasis, the nested task item). 30,437 inputs, 7,152 known differences.
With revision 11 integrated (Markup 2.1.0, D-521) those 17 no longer differ (the three footnote spec examples among
them) and nothing new differs: 7,135 known differences.

## What this means for the version

- **No Markup defect was found.** Every difference is one of these:
  - a rule 5 ruling;
  - a specification rule that one or both references don't implement in the same version;
  - one of the five groups above.
- **Group 3 is the only open question.** Today's behaviour stays unless Arun rules otherwise. If he does, the change
  goes through the clean room as a contract-level requirement, because the Markdown parser is the author's code.
- **The CI job** fails when the list changes either way: a new difference, or one that's gone. So a later change in
  Markup's output on 30,437 inputs, 20,042 of them outside the frozen gate, can't pass unseen.

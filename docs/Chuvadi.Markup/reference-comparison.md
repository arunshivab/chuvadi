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

## Category F against cmark-gfm (1,252)

cmark-gfm implements GFM 0.29 on top of CommonMark 0.29. Markup implements GFM 0.29 on top of CommonMark 0.31.2, so
the CommonMark changes from 0.30 and 0.31 show up here, for example:
- the HTML block start conditions;
- what counts as Unicode punctuation;
- declarations;
- the end conditions of type 1 to 5 HTML blocks.

On the GFM spec examples, Markup's score is 651 of 672, as published.

## What this means for the version

- **No Markup defect was found.** Every difference is one of these:
  - a rule 5 ruling;
  - a specification rule that one or both references don't implement in the same version;
  - one of the five groups above.
- **Group 3 is the only open question.** Today's behaviour stays unless Arun rules otherwise. If he does, the change
  goes through the clean room as a contract-level requirement, because the Markdown parser is the author's code.
- **The CI job** fails when the list changes either way: a new difference, or one that's gone. So a later change in
  Markup's output on 30,395 inputs, 20,000 of them outside the frozen gate, can't pass unseen.

# Probe decks for 1.1.0 rev3 (audit D-523, findings F-1 and F-2)

| File | SHA-256 | Made by |
|---|---|---|
| `LO01-comment-and-hidden-shape.odp` | `2d54b3a146e8cafeb6092f3320f6f0d2e1a84207bada6dafc70b0c17bf7fdee7` | LibreOffice 24.2.7.2 (`soffice --headless --convert-to odp`), from a fictional .pptx the Slides chat wrote by hand (14 Dec 2026) |

**The source .pptx** (SHA-256 `e38e4950c9cd746839e482fcafaa26a6f310b2f60ba94abbf0a9e37fcdfa8d56`, not committed):
- one slide with two text boxes: "Shown" (text `visible text`) and "Secret" (`hidden="1"`, text `hidden text`);
- one legacy comment by "Jane Example" (initials JE, 2026-01-02T03:04:05), with the text `Check  this `.

**What LibreOffice wrote** (and what the tests check):
- The hidden box is a `draw:custom-shape` with `drawooo:display="none"` (`xmlns:drawooo="http://openoffice.org/2010/draw"`).
- The comment is `officeooo:annotation` (`xmlns:officeooo="http://openoffice.org/2009/office"`), holding `dc:creator`,
  `dc:date` and `<text:p>Check <text:s/>this</text:p>`.
- LibreOffice itself dropped the trailing space of the comment text on export. The test checks what the .odp holds.

**Rules kept:** all data is fictional, and the file is committed unchanged.

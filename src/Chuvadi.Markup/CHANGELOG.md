# Chuvadi.Markup — Changelog

## 2.3.0 (2027-01-01)

The bounded plain-text reader, finished for viewers (D-899, D-943; Arun approved the reader on 27 Nov and these four
additions on 26 Dec). Additive only: the public API listing gains 34 lines and loses none. `PlainText.Read`'s text is
still exactly what the bytes say: nothing is normalised, trimmed or rewritten.

- **Truncation with a report (opt-in).** `PlainTextReadOptions.OnLimit = PlainTextLimitAction.Truncate` returns the
  first part instead of throwing.
  - The text is always an exact prefix of the whole text and ends on a whole character, in any encoding; a character
    cut by the byte limit is left out, never turned into U+FFFD.
  - `PlainTextDocument.Truncation` (`PlainTextTruncation`) says which limit ended it (`PlainTextLimit`: `InputBytes`,
    `Lines` or `LineChars`), the limit's value, the bytes read and, when known, the input's total length. A
    `TextTruncated` warning (ContentLoss) says so as well.
  - Lines are kept whole, with their line ends. A line longer than `MaxLineChars` ends the text at exactly that many
    characters (never inside a surrogate pair).
  - The byte order mark is read from the start of the input, even when the limit cuts inside it. The UTF-8 check runs
    on the bytes read, and a character cut off by the limit is not counted against UTF-8.
  - The stream overload reads at most the limit plus one byte, so an endless stream is fine.
  - Every count describes the kept text: `LineCount`, `LongestLineChars`, `NulCount`, `LineEndings`, and
    `ReplacementCount` with its `InvalidBytesReplaced` warning (bad bytes in the part cut away are not counted).
  - The default stays `Throw`.
- **Why the bytes aren't UTF-8.** `FirstInvalidUtf8Offset` and `FirstInvalidUtf8Byte` give the offset and value of the
  first byte of the first sequence that isn't well-formed UTF-8, whenever the UTF-8 check ran and failed (the reason
  for `Fallback`). They are null when the check passed, or when a byte order mark or the caller's encoding decided.
- **A warning for replaced bytes.** `InvalidBytesReplaced` (ContentLoss, with the count) when bad byte sequences became
  U+FFFD; until now that was only `ReplacementCount`. Auto-detection never replaces, so it only appears under a byte
  order mark, the caller's encoding or UTF-16 detection.
- **NUL and line-end counts, reported only.** `NulCount`, and `LineEndings` (`PlainTextLineEndings`: `Lf`, `CrLf`,
  `Cr`, and `Style`: `None`, `Lf`, `CrLf`, `Cr` or `Mixed`). The text keeps every NUL and line end as it is.
- Two warning codes appended: `InvalidBytesReplaced` (27) and `TextTruncated` (28).
- **What existing callers can see** (the default, `Throw`). Text, encoding and counts are the same as 2.2.0; two things
  differ:
  1. the `InvalidBytesReplaced` warning, where 2.2.0 gave none (its count always equals `ReplacementCount`);
  2. the stream overload now reads at least 4 bytes, so a whole byte order mark is seen. For a stream that can't seek,
     under a `MaxInputChars` limit below 4, the "reached" figure in the `MarkupLimitExceededException` message can be
     larger than in 2.2.0. Whether it throws does not change.
- **Dropped addresses are listed** (D-1418, the Checker's finding, confirmed by Docs). An `<img srcset>` vanished with no
  report: its addresses were never listed. Now every address the sanitizer drops from an element it keeps or unwraps
  goes into `SanitizeResult.BlockedResources`, the way a blocked `img src` does (with a `BlockedResource` action):
  - `srcset` on `img` and `source` (each candidate, split as the HTML standard parses `srcset`; a policy that lists
    `srcset` still has it removed, and that removal is now recorded too) and `lowsrc` as `Image`; `dynsrc` as `Media`;
  - a link whose scheme the policy doesn't allow, as `Link` (an inert link keeps its address and is not listed);
  - `cite` other than http(s), `ping` (each address), `longdesc`, `action`, `formaction`, `object` `data`,
    `codebase`, `classid` and `archive`, `manifest`, `icon`, `profile`, and `src` or `href` where no rule keeps them,
    as `Other`.
  The HTML written is byte for byte the same; only the report grows. Callers that offer "show remote content" should
  use the `Image`, `Media` and `Font` entries (SECURITY-MODEL.md).
- **Elements removed whole list their addresses too** (D-1423). An element the sanitizer removes with everything in it
  lists the addresses it and its descendants carried, `template` content included: `iframe`, `frame` and `embed`
  `src` (`Other`), `video`, `audio`, `source` and `track` without `AllowMedia` (`Media`), an image `input` without form
  controls (`Image`), `link`, `script` and `base` in the head (`Other`), and the links and images inside a removed
  element; in removed SVG and MathML, an `href` that isn't a fragment (SVG `image` as `Image`; SVG `a` and MathML links as `Link`). The HTML is unchanged.
- **The document's own elements list their dropped addresses too** (D-1447, completing D-1418): `manifest` on
  `html` and `profile` on `head` (each address) as `Other`, and `background` on `body` as `Image` when it isn't carried
  to the output as the wrapper's style. The HTML is unchanged.
- **How `BlockedResources` is filled** (D-1447, the Checker's F-1 and F-2):
  - a fragment-only address (`#x`) is never listed, on any path: a dropped `cite="#c"`, `ping`, `object data` or a
    fragment link inside a removed element is no longer listed (the SVG and MathML path already skipped them);
  - **one `BlockedResource` action per listed entry**, not one per occurrence: a repeated address (the same blocked
    `img src` three times, or 250 copies of one link inside a removed element) gives one entry and one action, so it
    can't push later actions off the `MaxRecordedErrors` cap. `ActionCount` counts it once too. This also applies to
    blocked resources as 2.2.0 reported them, which gave an action for every occurrence;
  - the list holds at most `MaxRecordedErrors` entries (200 in the strict default); when `BlockedResources.Count` equals
    that limit, later addresses may be missing. The HTML is unchanged.
- **Footnote rulings, frozen** (D-1318): Arun accepted the clean-room author's footnote rule-5 cases R5-0035 to
  R5-0049 as built (where definitions may stand, references in odd places, numbering and ids, rendering, definition
  edge cases, parsing order, built trees). No behaviour change: the gate now pins what 2.1.0 already ships. The five
  footnote cases get back their 135 footnotes-on outputs, and the GFM extension score is 29 / 29.
- **Docs:** `docs/Chuvadi.Markup/BASELINE.md` brought up to date through 2.3.0 (D-1294): the layer list from 1.1.0 to
  2.3.0 with nothing left as planned (the cascade is Layout's, D-580; footnotes shipped in 2.1.0), the shared
  `Text` folder Markup compiles in (M01), and `PlainText.Read`'s `ArgumentException` and `Truncate` mode (M02).
  Documentation only.

## 2.2.0 (2026-12-24)

G-CSS: CSS selector matching for style sheets, so Layout can apply `<style>` rules (D-555, D-569, D-580). Written from
the W3C and WHATWG specifications only (Selectors Level 4, CSS Syntax 3 for An+B, CSS Nesting, CSSOM's "serialize a
selector", HTML §4.10 and §4.16), as a clean room, with the Checker's similarity check at audit (Arun, D-580). Additive
only: the public API listing gains 43 lines and loses none; nothing that 2.1.0 does changes.

- **`CssSelectorList`**: `Parse` and `ParseDetailed` (from text, or from a rule's prelude), `Matches(element)`,
  `MatchSpecificity(element)`, and CSSOM serialization (`ToString`). `CssStyleRule.Selectors` parses a rule's prelude.
  An invalid list is null and reported `CssSelectorInvalid` (ContentLoss: a browser drops such a rule); `:is()` and
  `:where()` drop only their invalid entries, as the spec says.
- **`CssSelector`**: `Specificity` (`CssSpecificity`, Selectors 4 §16), `PseudoElement`, `Matches`.
- **What matches:** type, universal and namespaces; id and class (case-insensitive in quirks mode); attributes with all
  operators and the `i`/`s` flags, and HTML's case-insensitive attribute values; the four combinators; `:is`, `:where`,
  `:not`, `:has`; the tree-structural pseudo-classes with `An+B` and `of S`; `:lang` (extended filtering) and `:dir`
  (HTML directionality, with `dir=auto`); links; the form states (`:checked` with radio groups and option selectedness,
  `:default`, `:indeterminate`, `:disabled` with fieldsets, `:required`, `:read-write`, `:placeholder-shown`); full static
  constraint validation for `:valid`, `:invalid`, `:in-range` and `:out-of-range` (value missing, email and URL type
  mismatch, `pattern`, `min`/`max`/`step` for numbers, dates, months, weeks, times; Arun, D-580); `:open`, `:paused`,
  `:muted`, `:defined`; CSS nesting (`&` and relative nested selectors, through `CssSelectorParseOptions.Parent`).
- **What never matches, by design:** user and playback state (`:hover`, `:focus`, `:playing`, `:user-invalid`, ...),
  `:visited`, and shadow-tree selectors (`:host`, `::slotted`, `::part`): a static page has none of them. A pseudo-element
  selector matches its originating element; Layout decides what to draw.
- **Unknown `::-webkit-*` pseudo-elements** are valid, as in Chrome, never match, and are reported
  `CssSelectorUnsupported` (Approximation) so nothing is silent (Arun, D-580). Other unknown pseudo-classes and
  pseudo-elements make the list invalid.
- **Limits:** selector nesting is bounded by `MarkupLimits.MaxNestingDepth`; matching never recurses on the tree's
  depth, keeps a per-call memo so descendant and sibling walks don't repeat, and honours `CssMatchOptions.CancellationToken`.
- **Not in Markup:** the cascade (origin, importance, order, inheritance) is Layout's (Arun, D-580).
- **Known approximation:** `:dir(auto)` finds the first strong character from the Unicode right-to-left blocks and the
  letter categories (the BCL has no bidi classes); a `pattern` is compiled as .NET's ECMAScript regular expression, so a
  pattern using the `v` flag's set notation doesn't compile and is ignored, as the spec says for patterns that don't.

## 2.1.0 (2026-12-24)

Markup's fix release for the feature and output audit (D-505, D-506; plan approved D-509, rulings D-513, D-515,
D-519, D-520, D-521). Every change keeps data or says that it did not: no value is altered silently. Additive only, so
a minor version: the public API listing gains members and loses none. The parser and renderer are the clean-room
author's revision 11 (similarity check CLEAN, P4 gate passed, D-519). The frozen gate was refrozen for writer and
plain-text output (each changed output proved; see tests/Chuvadi.Markup.Tests/Gate/Data/NOTICE.txt): no output that
was right before is wrong now. It now holds the bundle's 10,448 cases and 353,559 outputs, with the new `audit` set;
the five footnote cases' GFM outputs are frozen once Arun has ruled on rule-5 cases R5-0035 to R5-0049.

### New: the warnings channel

- **`MarkupWarning`** (`Code`, `Severity`, `Span`, `Count`, `Message`), **`MarkupWarningCode`**,
  **`MarkupWarningSeverity`** (`ContentLoss`, `Approximation`) and **`MarkupTextResult`** (`Text`, `Warnings`). One
  entry per code, with the first place and a count.
- **Readers:** `MarkdownDocument.Warnings`; `CssStyleSheet.Warnings` and `CssParser.ParseDeclarationsDetailed`
  (`CssDeclarationsResult`); `PlainTextDocument.Warnings`; `HtmlDocument.ReplacementCount` (bytes that were not valid
  in the detected encoding), and the HTML parse errors `chuvadi-depth-limit` and `chuvadi-formatting-limit`.
- **Writers:** `MarkdownWriter.WriteDetailed`, `MarkdownHtmlRenderer.RenderDetailed` and
  `HtmlSerializer.SerializeDetailed` (each also with a `TextWriter` form), `HtmlSerializer.SerializeChildrenDetailed`,
  `PlainText.ToHtmlDetailed`, and `MarkdownConverter.ToHtmlDetailed` (the parser's and the renderer's warnings
  together). The existing methods are unchanged.
- **Sanitizer:** `SanitizeResult.ReplacementCount`, and `SanitizeResult.ConversionWarnings` from
  `MarkdownConverter.ToSafeHtml` (the Markdown stage's warnings). Removals stay in `Actions`.

### New: options

- `MarkdownOptions.Footnotes` (GFM footnotes; on in `Gfm()`, off in `CommonMark()`), the `FootnoteDefinition` and
  `FootnoteReference` nodes, and `MarkdownHtmlOptions.FootnoteIdPrefix` (D-509, D-513).
- `MarkdownOptions.FrontMatter` (off by default): YAML front matter kept byte for byte on
  `MarkdownDocument.FrontMatter`, written back by the writer, not rendered (G14).
- `SanitizerPolicy.FormValuesAsText` (off by default): a filled-in form's values as inert text, with checkbox and
  radio states as ☑/☐ and ◉/○ (MK-01, D-520).
- `PlainTextReadOptions.DetectUtf16WithoutBom` and `TextEncodingSource.Utf16Pattern`; without the option such text is
  read as before and flagged `LikelyUtf16` (MK-10).

### Behaviour changes (each a data fix, or kept and reported)

- **Markdown parser and renderer (revision 11):** GFM footnotes, as the extension's examples show (29/29 extension
  examples), with `DuplicateFootnoteDefinition` and `UnusedFootnoteDefinition` reported (MK-04); a table whose header
  row has cells, all empty, is a table (MK-03; a header with no cells stays text, N7); and the parser and renderer
  report what they leave out or approximate: duplicate link definitions (G8), table cells past the header (G10),
  removed unsafe URLs (G11), stripped raw HTML (G12), a truncated code info string (G13, ContentLoss: the rest of the
  info string is not in the HTML), and the limits (G16).

- **Markdown writer:** text no longer turns into links (MK-05; an email address, which GFM links whatever is escaped,
  is written as it is and reported `TextReadsAsLink`); whitespace at emphasis edges, and in headings, is written as
  references (MK-06); a hard break where Markdown can't have one is written `<br>` and reported, and a level 1 or 2
  heading over several lines is setext (G2); non-item list children are written after the list (G7); unused link
  definitions are kept when preserving references (G8); a task item that does not start with a paragraph keeps its
  state as text (MK-11); emphasis delimiters follow CommonMark's flanking rules; a `&` that starts a character
  reference inside an autolink, a line that would read as a table delimiter row, raw HTML that would start an HTML
  block, nested links, adjacent code spans and strikethroughs, two block quotes side by side in a tight list (written
  as one quote), and indented code a tight list can't hold, are each written so they read back the same, or reported
  (`FormattingNotExpressible`, `ContentNotSerializable`); a code fence is followed by one space when the info string
  starts with the fence character, so the info string and the code read back the same (D-580); a table body row whose
  cells are all empty is reported with its own code, `TableRowsLeaveTable` (ContentLoss), since a line of pipes ends the
  table on reading and that row and every row after it fall out of it (D-609, D-627).
- **HTML serializer:** DOCTYPE public and system identifiers are written (G4); comment and raw-text break-outs are
  neutralised with one inserted character and reported (G19); a carriage return is written `&#13;`; `<plaintext>`, and
  a script whose `<!--` would keep its end tag from ending it, are reported (the latter written `<\!--`).
  `SerializeDetailed` (all three forms) also reads its own output back and reports `ContentNotSerializable`
  whenever the tree read back differs (D-555): trees only the parser's error recovery builds, and built trees HTML
  can't carry (a block in a paragraph, a link in a link, a table row outside a table; a table part built with no
  parent is read back in `body` and so reported, as its XML documentation now says, D-609). The writer form keeps a copy of
  what it writes for this. `Serialize` is unchanged and does no read-back.
- **Sanitizer:** an open `dialog` and an `object`'s fallback content are unwrapped (MK-02); `lang` and `dir` move to
  the wrapper (G5); every removal it made silently before is recorded: dropped style sheets (G6), rules inside a kept
  `@font-face` (G20), CSS the reader could not read, a second `title`, frameset content, elements outside head and
  body, style sheet attributes, `target`, and body attributes whose CSS was unsafe.
- **CSS:** a backslash at the end of the input is kept, also inside a string, and reported `InvalidEscape` (MK-09); an
  escape for an invalid code point reads as U+FFFD and is reported; CSS nested past the depth limit is reported
  `CssNestingLimitReached` (D-520); the serializer writes a bad `url()` as `url("")` and keeps escapes and separators
  so its output reads back the same; a `-->` token is written as it is (D-580; it was escaped as `--\3e `, which read
  back as a name), while `<` is still escaped, so a serialized style sheet still can't end its `<style>` element; a
  second serialization gives the same text: the newline after a lone backslash stands for the whitespace after it, and a
  second whitespace token in a row is written `/**/ ` so both read back (D-609); a bad string is written as a bad string
  (no closing quote, then a newline), so an invalid declaration no longer reads back as valid; a `<` before `(` is
  separated, so it no longer reads back as a function named `<`; and new `CssSerializer.SerializeDetailed` (sheet, rule,
  declarations, component values) reads its output back and reports `ContentNotSerializable` whenever what reads back
  differs: an escaped `<` or `<!--`, a lone backslash at the end of input, a bad url() (D-627).
- **Plain text:** U+E000 in the text is kept (G1); quote markers past the limit are kept as text (G3); the paragraph
  layout keeps every blank line and tab (G17); NUL is written as U+FFFD and reported (D-513); the preformatted layout
  keeps a leading blank line.

### Tests

- The no-silent-drop guard (`Guard/NoSilentDropGuardTests.cs`): every sink, over the gate corpus, html5lib, the XSS
  vectors and seeded generated input, keeps every character or reports it; reviewed lists of the writer's (108) and
  the serializer's (10) remaining silent differences may only shrink.

## 2.0.0 (2026-12-08)

Markup's part of the D-428 release train. A major version because public members are removed (D-38, D-431). Every
item was approved under rule 5 (D-424, D-429, D-431). The frozen gate keeps its 10,423 cases; 4,743 writer outputs
were refrozen for the change to link destinations below (each proved to parse to the same HTML as before), and the
public API listing was refrozen for the additions and removals below. No other frozen output changed.

### Breaking changes

- **Removed: `UnstableOutputHandling.LastPass`** (Audit B M-02). The sanitizer never returns HTML it could not verify:
  output that does not settle after `MaxStabilityPasses` is returned as escaped text, as the default always did.
  `UnstableOutputHandling` keeps its one value, `PlainText`.
- **`SanitizerPolicy.MaxStabilityPasses` must be at least 1.** `HtmlSanitizer.Sanitize` throws
  `ArgumentOutOfRangeException` for 0 or less. In 1.2.0, 0 skipped the verification and returned the output unchecked,
  with no warning.
- **Removed from the public API: `MarkdownDocument.SetLinkDefinition` and `HtmlSerializer.IsVoidElement`** (Audit B
  M-06; both now internal). No caller in the monorepo used them.

### New

- **`PlainText.Read`** (bytes or stream) with `PlainTextReadOptions`, `PlainTextDocument` and `TextEncodingSource`
  (D-424, D-429). Text files and text/plain bodies are decoded to the exact text: the encoding comes from a byte order
  mark (UTF-8, UTF-16, UTF-32), the caller, a strict UTF-8 check, or windows-1252; bad bytes become U+FFFD and are
  counted in `ReplacementCount`; nothing else is changed. `MarkupLimits` gains `MaxLines` and `MaxLineChars`
  (Strict: 1,000,000 lines and 1 Mi chars per line); every limit throws, so partial text is never returned. The
  decoder is the shared one in `shared/Chuvadi.Internal/Text`, compiled into the package.
- **`MarkdownConverter.ToSafeHtml`** (Audit B M-01): untrusted Markdown to HTML that is safe to show, in one call.
  It parses with Strict limits, renders with raw HTML stripped and always runs `HtmlSanitizer`: links are inert and
  remote and `cid:` images are removed and reported in `BlockedResources`.
- **`SanitizerActionKind.RewroteAttribute` is reported** (Audit B M-03): for every id, name, usemap, fragment link and
  id reference that gets `IdPrefix`, for id selectors in style sheets, and for a link `target` or `rel` the policy
  forces. `Detail` is the value before the change. In 1.2.0 the value was documented but never produced.

### Behaviour changes

- **`MarkupLimits.Strict()` is the default everywhere** (D-429, D-431): `MarkdownOptions` (including `Gfm()` and
  `CommonMark()`), `MarkdownHtmlOptions`, `HtmlParserOptions`, `TextToHtmlOptions`, `HtmlSerializerOptions` and
  `MarkdownWriterOptions`, as the sanitizer already was. Input over 8 Mi chars, over 500,000 nodes or nested deeper
  than 256 now throws or degrades where 1.2.0 accepted it. `new MarkupLimits()` keeps the 1.2 values: set
  `Limits = new MarkupLimits()` for trusted input.
- **A leading U+FEFF in Markdown is not content** (D-429). `MarkdownParser.Parse` treats one leading byte order mark
  as an encoding signature: `"\uFEFF# Heading"` is a heading. `Source` is still exactly the caller's string and every
  span indexes into it, so the first block starts at offset 1 (and `data-sourcepos` at column 2).
- **`MarkdownNode.Children` is live for empty containers too** (D-429). A view taken from a paragraph, list item or
  other container before it had children now shows children added later, like every other view.
- **Deeply nested HTML parses in linear time** (D-429). The tree builder no longer walks the whole stack of open
  elements for every start tag. Tens of thousands of nested block elements, which 1.2.0 refused with
  `MarkupLimitExceededException` (`MaxParserWorkPerChar`), now parse and degrade at `MaxNestingDepth`, as that limit
  always documented: 200,000 nested `<blockquote>`s parse in under 0.1 s. Every other output is unchanged
  (html5lib, and a differential over 5,794 inputs, byte-identical).
- **`MarkdownWriter` link destinations** (Audit B M-04, D-431). A destination is written in the bare form,
  `[l](https://x.example)`, when that is valid and safe: not empty, no `<`, `>`, space or control character,
  parentheses balanced and at most three deep, and no GFM extended autolink candidate (`:`, `@` or `www.`) in the
  text right before the link or a URL at the end of its text. Otherwise the pointy-bracket form is kept. `&` is escaped
  only where it would start a character reference (`&amp;`, `&#35;`, `&#x22;`). The parsed result of the written
  Markdown is the same as before; only the text is shorter. Docs.Conversion's Markdown export changes with it.

### Other

- `HtmlEncoding` uses the shared WHATWG label table and BOM sniffing; every label and every HTML byte-input result is
  byte-identical to 1.2.0.
- Dead internal code removed (Audit B M-07). `HtmlSerializer`'s summary says it does not sanitize (M-09). The README
  separates the application API from the developer API (M-08) and documents the limits.
- **M-06: a CI comparison with commonmark.js 0.31.2 and cmark-gfm** on 30,395 inputs (the gate's and 20,000
  generated), with the triage in `docs/Chuvadi.Markup/reference-comparison.md`. Test tooling only; nothing in the
  package changes.
- Markup is in the trim, NativeAOT and ReadyToRun smoke test and the Android build check.
- The 1.2.0 entry below is corrected (it said clean-room revision 9).

## 1.2.0 (2026-11-15)

- **Clean-room revision 10 (D-106, D-303, D-309, D-331, D-368).** The Markdown parser and renderer are the author's
  revision 10, with the similarity review P4 CLEAN for revisions 8, 9 and 10 (`docs/Chuvadi.Markup/similarity/markup-P4.md`)
  and the trace record updated (R-MD-0274 to R-MD-0281). (Corrected in 2.0.0: this bullet first said revision 9.) The frozen gate now has 10,423 cases and 353,669 expected
  outputs (1.1.0: 10,388 and 352,479), with the new set `pins` (35 cases) for the rulings below and for D-252. The
  public API is unchanged.
- **Behaviour change (D-309, #95): positions after a partly used tab.** When list or block-quote indentation uses
  only part of a tab at the start of a continuation line, the content after the tab now keeps its true position, and
  the soft break before the line covers the line ending and the tab. In 1.1.0 and 1.0.0 the later spans on that line
  were one or two characters too far right, and a few ended past the end of the input. `SourceSpan` values and
  `data-sourcepos` change; 157 frozen outputs in 9 cases.
- **Behaviour change (D-309): every span lies inside the input.** As a safety net, every source span is clamped to
  the input after the parse. With the fix above no frozen input needs it: the gate and the tests require that the
  clamp never fires on any frozen input under any parse or limit configuration.
- **Behaviour change (D-303): stricter `data:image/` exception for unsafe URLs.** Under the default
  `UnsafeUrlPolicy.Remove`, a `data:` URL is kept only when it starts with `data:image/png`, `gif`, `jpeg` or `webp`
  followed by `;` or `,`. `data:image/pngx;...`, `data:image/png-evil,...` and a bare `data:image/png` are now removed
  (1.1.0 kept any URL that started with one of the four prefixes). No earlier frozen output changes; new pins cover it.
- **Behaviour change (D-330, D-344): the concrete type behind `MarkdownNode.Children`.** `Children` is typed
  `IReadOnlyList<MarkdownNode>`, as before. In 1.1.0 the object behind it was the node's own `List<MarkdownNode>`;
  now it is an internal read-only list, the same object for the life of the node, and it stays a live view of the
  node's children. Code that cast `Children` to `List<MarkdownNode>` (or `IList`, `ICollection<T>`) now gets an
  `InvalidCastException` (or null with `as`); such a cast also let a caller change the children without setting
  `Parent`. Use `AppendChild`, `InsertChild` and `RemoveChild`. LINQ `ToList`, `ToArray` and `Count()` on
  `Children` enumerate instead of using the `ICollection<T>` fast path. No code in the monorepo is affected.
- **Memory and speed (D-303, D-330, D-331, #94).** A node with more than 8,192 children stores them in chunks of
  4,096, so no child array reaches the large object heap, and the parser keeps less data alive during a parse. On the
  measurement machine (2 cores, workstation GC) a parse no longer pays for a gen2 collection at 1, 2 or 4 MiB, and at
  most about 4 bytes per input char are alive at a collection (1.1.0: 66.5 MiB at 1 MiB, 70.1 MiB at 2 MiB):

  | Document | 1.1.0 | 1.2.0 |
  |---|---|---|
  | 1 MiB | 1 gen2 per round, 66.5 MiB alive | 0 gen2, 4.0 MiB |
  | 2 MiB | 1 gen2, 70.1 MiB | 0 gen2, 8.1 MiB |
  | 4 MiB | 1 gen2, 77.5 MiB | 0 gen2, 16.3 MiB |

  Speed against 1.0.0 and 1.1.0 (D-249 rule: no input class more than 25% slower than 1.0.0), parse and parse +
  render, best median of 7 rounds over two alternating runs, M chars/s:

  | Input | Mode | 1.0.0 | 1.1.0 | 1.2.0 | 1.2.0 / 1.0.0 |
  |---|---|---|---|---|---|
  | spec examples (small) | parse | 7.4 | 11.4 | 10.2 | 1.38 |
  | spec examples (small) | parse + render | 7.2 | 8.7 | 8.2 | 1.14 |
  | spec documents (medium) | parse | 45.5 | 42.1 | 44.2 | 0.97 |
  | spec documents (medium) | parse + render | 34.7 | 35.5 | 32.4 | 0.93 |
  | 1 MB x10 | parse | 22.0 | 18.0 | 23.9 | 1.09 |
  | 1 MB x10 | parse + render | 19.5 | 16.0 | 20.5 | 1.05 |
  | 10 MB | parse | 12.4 | 17.8 | 18.0 | 1.45 |
  | 10 MB | parse + render | 11.4 | 15.2 | 15.8 | 1.39 |
  | fuzz | parse | 6.9 | 7.3 | 7.5 | 1.09 |
  | fuzz | parse + render | 12.7 | 13.1 | 12.9 | 1.02 |
  | pathological | parse | 12.6 | 15.3 | 15.8 | 1.25 |
  | pathological | parse + render | 12.2 | 12.7 | 15.4 | 1.26 |

  Every class is within the rule; the slowest is 0.93 of 1.0.0. Allocation per char is unchanged from 1.1.0 on large
  inputs and about 5% higher on the spec examples (163 against 155 bytes per char).
- **Documentation:** the `MarkdownHtmlRenderer` summary states the measured conformance (CommonMark 652/652, GFM
  651/672, extension tests 26/26, footnotes excluded); `UnsafeUrlPolicy.Remove` states the `data:image/` rule exactly.

## 1.1.0 (2026-11-08)

- **Clean-room Markdown engine (D-106).** The Markdown parser, the HTML renderer and the Markdown syntax helpers
  are a new implementation written from the CommonMark 0.31.2 and GFM 0.29 specifications only, and checked by an
  independent similarity review (reports in `docs/Chuvadi.Markup/similarity/`, the author's trace record in
  `docs/Chuvadi.Markup/cleanroom/`). The package no longer contains `THIRD-PARTY-NOTICES.txt`: Chuvadi.Markup is MIT
  licensed and contains no third-party code. The public API, defaults and exception types are unchanged. Output is
  unchanged except for the behaviour changes below, which are pinned by a frozen gate of 10,388 cases and 352,479
  expected outputs that now runs as a test (`tests/Chuvadi.Markup.Tests/Gate`).
- **Trimming and NativeAOT (D-217):** the assembly is marked `IsAotCompatible` (trim, AOT and single-file analyzers
  on, warnings as errors) and carries the `IsTrimmable` metadata. No behaviour change.
- **Behaviour change (D-127, R5-03): `MaxOutputChars` is exact.** Output stops at exactly the limit, in every
  renderer and serializer (`MarkdownHtmlRenderer`, `MarkdownWriter`, `HtmlSerializer` and so `HtmlSanitizer`,
  `PlainText.ToHtml`). A caller writing to a `TextWriter` has received exactly `MaxOutputChars` characters when
  `MarkupLimitExceededException` is thrown, and its `Actual` is always the limit plus one. Before, `Actual` was the
  length including the whole write that crossed the limit, a `TextWriter` had received only the output before that
  write, and `MarkdownWriter` reported the full text length and wrote nothing. Output below the limit is unchanged.
- **Behaviour change (D-130, R5-01): `MaxNodes` for Markdown counts the nodes of the resulting tree**, not the
  document node and not link reference definitions, and throws as soon as the count would pass the limit (`Actual` is
  the limit plus one). 1.0.0 counted the parser's internal nodes, so documents close to the limit can now succeed
  where 1.0.0 threw, or the reverse.
- **Behaviour change (D-130, R5-02): `MaxParserWorkPerChar` counts the new parser's steps.** The budget is unchanged
  (`MaxParserWorkPerChar` x (input length + 1024) + 1,000,000, the exception's `Limit`); what counts as one step is
  implementation-defined, so an input close to the budget can throw at a different point and `Actual` differs.
- **Behaviour change (D-141): U+000B, U+000C, U+00A0 and U+2028 are not blank.** A paragraph made only of them is
  kept (1.0.0 dropped it), and an ATX heading keeps a leading or trailing U+000B or U+000C, as the spec says. A list
  item whose content is only U+000B keeps it (`- `, U+000B).
- **Behaviour change (D-143): paragraph and setext heading content is stripped of spaces and tabs only**, so a
  leading or trailing U+000C stays.
- **Behaviour change (D-157): an extended `www.` autolink starts after U+000B** as well as after U+000C (GFM 0.29).
- **Behaviour change (D-157): a link label made only of characters other than spaces, tabs and line endings is
  valid** (for example U+00A0 alone); 1.0.0 did not treat it as a label.
- **Behaviour change (D-174): link label matching follows the CommonMark spec.**
  `LinkReferenceDefinition.NormalizeLabel` trims and collapses only spaces, tabs and line endings; U+000B, U+000C and
  U+00A0 now stay in the label as they are. 1.0.0 treated U+000C like a space, so a definition labelled "a", U+000C,
  "b" also matched `[a b]`. This also changes the keys of `MarkdownDocument.LinkDefinitions`.
- **Behaviour change (D-232, D-242): extended autolinks need a valid domain (GFM 0.29).**
  - No link when `www.` or the scheme is followed by punctuation or whitespace instead of a domain: `www.&`,
    `www.>`, `www.\`, `www.%`, `www.` followed by U+00A0, `http://` followed by U+000B. U+2028 there still links,
    as in 1.0.0.
  - No link when the last two segments of the domain contain `_`, checked to its last character: `http://a_`
    (1.0.0 linked `http://a` and left `_` as text), `www.a_`. Periods at the very end of the domain do not start a
    segment.
  - No link when the domain starts with a period: `www..a`, `www..`, and the email form `b@.c`.
  - http://, https:// and ftp:// links need no period in the host, so `http://-` and `HTTP://-` link like
    `http://intranet` (for www. links the period after `www` counts).
- **Behaviour change (D-237): no extended http(s) or ftp link straight after an ASCII letter or digit**
  (`0http://a.b` is text; 1.0.0 linked `http://a.b`). After any other character, including non-ASCII letters,
  `<`, `"` and `-`, it links as before.
- **Behaviour change (D-237): extended email autolinks follow GFM 0.29.** A domain label may start with `-` or `_`
  (`a@b._x` links), and an empty xmpp resource is not part of the link (`xmpp:a@b.f/` links `xmpp:a@b.f` and leaves
  `/` as text; 1.0.0 did not link it).
- **Behaviour change (D-237): a task marker may hold any whitespace character** (`- [\t] x` is a task item; 1.0.0
  left `[\t] x` as text). A task marker with nothing after it is unchanged: `- [ ] ` and `1. [x] ` are task items
  with a checkbox and no text, `- [ ]` and `- [\t] ` stay text.
- **Behaviour change (D-232): U+000B and U+000C at the end of a table row are cell content.** A header cell made
  only of them counts as a cell, so `a|`, U+000B, then `-|-` is a two-column table (1.0.0: a paragraph), and a body
  cell made only of U+000C keeps it. In a delimiter row they are whitespace, as in 1.0.0.
- **Behaviour change (D-237): code spans after an unmatched backtick string.** A backtick string that never closes
  no longer stops later code spans: ``` ``;`>`-`>` ``` has two code spans (1.0.0 found one).
- **Behaviour change (D-237): U+000B and U+000C are not whitespace inside an HTML tag** (as D-141), so `<r`, U+000B,
  `>` is text, not an HTML block.
- **Behaviour change (D-237): list looseness.** A blank line between an item that ends in a thematic break and the
  next item makes the list loose (`0. ___`, blank line, `0.`; 1.0.0 said tight). A blank line inside an unclosed
  fence still does not, as in 1.0.0.
- **Behaviour change (D-237): source span of a link reference definition.** The span covers the whole line ending
  (CR LF included) and, with no line ending, ends at the end of the input (`[f]:r` gives 0+5; 1.0.0 gave 0+6).
  Other spans are as in 1.0.0, including a few that end past the end of the input: after a tab that list or
  block-quote indentation uses only in part, later positions on that line are one or two characters too far right
  (4 frozen cases, 60 outputs). *Corrected in 1.2.0: this line first named the document span as an example, which
  was wrong; the document span is always exact. Fixed in 1.2.0 (#95).*
- **Behaviour change (D-237): heading ids follow GitHub's rules** (`MarkdownHtmlOptions.HeadingIds`): letters,
  digits, combining marks (Mn, Mc, Me), `-` and `_` are kept, a space becomes `-`, everything else is removed, and
  duplicates get `-1`, `-2`. Headings in scripts with vowel signs and viramas keep them: `# தமிழ் மொழி` gives
  `தமிழ்-மொழி` (1.0.0 dropped the marks).
- **Documentation (D-193, R5-0030): `MaxNestingDepth` for Markdown is described exactly.** Container blocks are
  opened only below the limit; a list item may also sit at the limit, unless it would interrupt a paragraph at that
  depth; block quotes stay below it. The markers of a container that is not opened are read as text. Output is the
  same as 1.0.0 on every frozen case.
- **Behaviour change (D-252): a block quote one level below `MaxNestingDepth` can interrupt a paragraph.** With a
  limit L, a block quote that would interrupt a paragraph at depth L - 1 is opened, as the documented rule and the
  spec say (with limit 3, `> p` followed by `> > q` gives a nested block quote). 1.0.0 read its marker as text. With
  the default limit of 512 this needs more than 500 levels of nesting.
- **Documentation (D-199):** `MaxNestingDepth` notes the cost of very deep block quotes (possible only with a limit
  far above the default): under a microsecond per `>` marker to parse.

## 1.0.0 (2026-11-03)

First stable release.

- **Third-party notices (D-106)**: the package now contains `THIRD-PARTY-NOTICES.txt` with the cmark and cmark-gfm licence (BSD 2-Clause, and MIT for the houdini href escaper), because part of the Markdown parser and HTML renderer follows their code; the README says so. No code or behaviour change.

- **Sanitizer policy without presets (D-83 to D-86)**: `new SanitizerPolicy()` is now the safest configuration, and `HtmlSanitizer.Sanitize` without a policy uses it. The policy has no preset methods (the named presets of the previews are removed); capabilities are plain switches: `Links` (default `Inert`), `AllowRelativeLinks`, `AllowFormControls` (now also covers `label`, `progress` and `meter`), new `AllowMedia` (audio, video, source, track, picture), `AllowSvg` and `AllowMathML` (now with built-in safe subsets), new `AllowSvgDataImages`, new `AllowEmbeddedFonts` (`@font-face`; no longer in the default `AllowedAtRules`), `StyleSheets`, `AllowStyleAttribute` (default true, every declaration filtered) and `ResourceResolver`; `Limits` defaults to `MarkupLimits.Strict()`. `LinkHandling.Keep` is renamed `LinkHandling.Active`.
- **Default change (D-90): plain-text links are inert by default.** `TextToHtmlOptions.Links` now defaults to `LinkHandling.Inert` (it was `Keep`, now `Active`), the same safe default as `SanitizerPolicy.Links`; detected links keep their destination in `data-chuvadi-href` and `title`. Applications choose separately for HTML (`SanitizerPolicy.Links`) and plain text (`TextToHtmlOptions.Links`), with the same `LinkHandling` values (`Inert`, `Active`, `Rewrite`). Set `Links = LinkHandling.Active` to get the previous output. With the switches set as the preview presets set them, output is byte-identical to those presets.

Changes since preview.2 come from the independent security review (2026-10-28):
no script execution, network egress or mXSS breakout was found; the hardening items below were fixed.

- **Markdown (F2, F5)**: emphasis resolution is linear for contiguous delimiter runs (a million-character `*`, `_` or `~` run each side now takes well under a second; it was quadratic). `openers_bottom` is keyed by delimiter character x closer can-open x length mod 3. Markdown inline parsing now counts work against `MaxParserWorkPerChar` (throwing `MarkupLimitExceededException`) and polls cancellation inside the opener walk.
- **Sanitizer (F1)**: `@font-face` families are moved into the content's namespace (the id prefix, or `ScopeClass-` / `chuvadi-` when it is empty), together with every reference in the same sheets, style attributes and SVG `font-family` attributes, so content fonts cannot restyle host UI. The default policy drops `@font-face` unless `AllowEmbeddedFonts` is set.
- **Sanitizer (F3)**: `@keyframes` and `@counter-style` names are namespaced the same way (with `animation`, `animation-name`, `list-style`, `list-style-type`, `counter()`/`counters()`, `system` and `fallback` references). `@page` and `@layer` are no longer in the default `AllowedAtRules`. `@container` contents are scoped like other rules. Anchor-positioning and view-transition names (`anchor-name`, `position-anchor`, `anchor-scope`, `position-try*`, `position-visibility`, `view-transition-name`, `view-transition-class`, `anchor()`, `anchor-size()`) are denied by default.
- **Sanitizer (F4)**: selectors that start with a combinator, or that put `~` / `+` after the wrapper itself (including `html`, `body`, `:root` and nested `& ~ x` under them), are dropped.

## 1.0.0-preview.2 (not released separately; included in 1.0.0)

- **HTML**: `<selectedcontent>` mirroring of the customizable `<select>`: the selected option's contents are cloned into the select's `<selectedcontent>` while parsing (counted against `MaxNodes`). The html5lib tree-construction suite now passes in full.
- **Sanitizer**: style rules with an empty selector or an empty selector-list item are removed instead of being left unscoped (found by fuzzing; browsers drop such rules, so it was not exploitable). Relative links that would reveal a scheme once control, whitespace and format characters are removed (such as `\u0099javascript:`) are removed as defence in depth.
- **Robustness**: time-boxed random-input fuzz tests for every entry point; timing-sensitive tests run in their own serial collection; globalization analyzers enforced (no culture-sensitive string operations).

## 1.0.0-preview.1 (not released separately; included in 1.0.0)

First preview.

- **Markdown**: `MarkdownParser` (CommonMark 0.31.2, GFM tables, task lists, strikethrough, extended autolinks), public AST (`MarkdownDocument`, block and inline node types, `MarkdownVisitor`, source spans and positions, link reference definitions), `MarkdownHtmlRenderer` / `MarkdownConverter` (`RawHtmlMode` Escape/Strip/Passthrough, tag filter, unsafe URL policy, soft-break modes, heading ids, code language class prefix, task list and table alignment styles, XHTML void elements, `data-sourcepos`), `MarkdownWriter` (AST to Markdown, configurable bullets, emphasis characters, fences, heading style).
- **HTML**: `HtmlTokenizer` (WHATWG, all states, character references, parse errors with positions), `HtmlParser` (document and fragment parsing, string/bytes/span/stream input, charset sniffing via `HtmlEncoding`), DOM (`HtmlDocument`, `HtmlDocumentFragment`, `HtmlElement`, `HtmlText`, `HtmlComment`, `HtmlDocumentType`, namespaces, template contents), `HtmlSerializer`.
- **CSS**: `CssTokenizer`, `CssParser` (style sheets, declaration lists, nested rules), `CssSerializer` (safe inside `<style>` and attributes).
- **Sanitizer**: `HtmlSanitizer`, `SanitizerPolicy` with every knob public; scoped style sheets, id prefixing, inert / rewritten links, `IResourceResolver` for `cid:` and relative URLs, `BlockedResources` and `Actions` reports, title extraction, body style transfer, blocked CSS images replaced with `none` so colours survive, fixed-point stability passes with a plain-text fallback.
- **Plain text**: `PlainText.ToHtml` with `TextLayout` PreWrap / Preformatted / Paragraphs, tab expansion, autolinks (live, inert, rewritten), quote levels, `format=flowed` and `DelSp`.
- **Limits**: `MarkupLimits` (input, nodes, nesting depth, parser work, attributes, output, data URIs, table size, link definitions, recorded errors) with a `Strict()` preset; `MarkupLimitExceededException`.

# Chuvadi.Docs.Conversion

Conversions for [Chuvadi.Docs](../Chuvadi.Docs/README.md) documents: **plain text**, **Markdown** and **HTML**, both ways, plus a self-contained **HTML preview**, and **RTF import** (2.5.0).

- **Markdown** (CommonMark with GFM tables, task lists, strikethrough and autolinks) is parsed and written with Chuvadi.Markup. It is read as the CommonMark 0.31.2 and GFM 0.29 specifications describe, and what is written parses back to the same structure.
- **HTML input** is parsed the way a browser parses it, then passed through Chuvadi.Markup's allowlist sanitizer before anything reaches the document model.
- **Pure BCL:** the only dependencies are Chuvadi.Docs and Chuvadi.Markup from the same monorepo.

**Which route to use (2.5.0, D-04).** To show or print HTML, Markdown or text as pages, use the Layout packages (Chuvadi.Layout.Markup lays it out directly). Use Docs.Conversion to produce a .docx, or to turn a .docx into HTML, Markdown or text. Going through a `Document` only to lay it out is the slower route: measured (D-05) at about 1.5 times the time and twice the memory of laying the HTML out with Chuvadi.Layout.Markup.

```csharp
using Chuvadi.Docs.Conversion;
using Chuvadi.Docs.Model;

// Markdown → docx
var doc = MarkdownConversion.Import(File.ReadAllText("README.md"));
doc.SaveTo("README.docx");

// docx → Markdown, HTML, text
var report = Document.Load("report.docx");
string md   = MarkdownConversion.Export(report);
string page = HtmlConversion.Export(report);          // a complete page
string text = TextConversion.Export(report);

// HTML (untrusted) → docx, with a report of what was left out
var result = HtmlConversion.ImportDetailed(html);
result.Document.SaveTo("mail.docx");
foreach (var url in result.BlockedResources) Console.WriteLine("blocked: " + url);

// A safe preview of an attachment (for example in a mail client)
string preview = HtmlConversion.ExportPreview(Document.Load(attachmentStream));
```

## What maps to what

| Document | Markdown | HTML |
|---|---|---|
| Heading 1–6 (Title = 1; 7–9 = 6; custom styles by outline level) | `#` … `######` | `h1` … `h6` |
| Paragraph, alignment, left indent | paragraph | `p` with `text-align` / `margin-left` |
| Bold, italic, underline, strike, sub/superscript | `**`, `*`, `<u>`*, `~~`, `<sub>`/`<sup>`* | `strong`, `em`, `u`, `s`, `sub`, `sup` |
| Colour, highlight/shading, size, font, caps | — | inline `style` |
| Monospace text / Code style | `` `code` `` / fenced code | `code` / `pre` |
| Quote style | `>` | `blockquote` |
| Bullet and numbered lists (nested, start numbers) | `-` / `1.` | `ul` / `ol start` (or Word's exact labels) |
| Task items | `- [x]` ↔ ☒ / ☐ | — |
| Tables (header row, colspan, rowspan, alignment, shading) | GFM tables | `table` with `th`, `colspan`, `rowspan` |
| Hyperlinks, bookmarks, internal links, HYPERLINK fields | `[text](url)`, `#anchor` | `a href`, `id` |
| Pictures | `![alt](data:…)` or your URL | `img` (data URIs, or your URL) |
| Footnotes and endnotes | `[1]` and the notes at the end | `sup` links and a notes section |
| Line and page breaks, tabs | hard break | `br` |
| Tracked changes | final, original, or marked view | `ins` / `del` in the marked view |

\* raw HTML, optional.

Markdown has no syntax for underline or for sub- and superscript. Raw HTML for them is optional (`MarkdownExportOptions.UnderlineAsHtml` and `SubSuperscriptAsHtml`).

## Import safety

The importers never read files and never touch the network.

**Where pictures come from.** Pictures come only from:
- inline `data:` URIs of an allowed type (PNG, JPEG, GIF, BMP, TIFF), or
- your `ImportOptions.ImageResolver`, which can supply a file next to the source, a `cid:` mail part, or anything you choose to fetch.

Remote resources are listed in `ConversionResult.BlockedResources`, for a "show remote content" prompt.

**What happens to HTML input.** It always passes through `HtmlImportOptions.Policy`. The default is `HtmlImportOptions.DefaultPolicy()`, built on Markup's default `SanitizerPolicy`:
- **Links:** kept for http, https, mailto and `#fragment` targets.
- **Ids:** become bookmarks.
- **Removed:**
  - scripts and every event handler
  - frames, objects and forms
  - SVG and MathML
  - unsafe URL schemes and style sheets

**Raw HTML inside Markdown** is sanitized and converted the same way. You can keep it as text or drop it instead (`MarkdownImportOptions.RawHtml`).

Inline tags arrive one at a time, so the content of an inline `<script>` or `<style>` is dropped up to its closing tag, or to the end of that paragraph if it is never closed. Text that is not an HTML element at all, such as `<angle>`, stays text.

**Limits and cancellation.**
- Every entry point takes a `CancellationToken`.
- Parsing runs under Chuvadi.Markup's `MarkupLimits`: its Strict limits by default, for Markdown (since 2.5.0, with Markup 2.0.0) as for HTML. For trusted input or very large documents, set `MarkdownImportOptions.Parser.Limits`, `MarkdownExportOptions.Writer.Limits` or `HtmlImportOptions.Policy.Limits` to `new MarkupLimits()`.
- Where Markdown passes a limit that doesn't throw, the text is kept, and the import says so in `Warnings` (2.5.0): a table wider than `MaxTableColumns` or past `MaxTableCells` is read as text, as are link definitions past `MaxLinkReferenceDefinitions`, and markers nested deeper than `MaxNestingDepth`.
- Input beyond them throws `DocxLimitExceededException` (from `Chuvadi.Docs.Model`, an `IOException`, with `LimitName`, `Limit` and `Actual`, as Chuvadi.Sheets' `XlsxLimitExceededException`), from every importer (Markdown, HTML and text) and from Markdown export (the writer's `MaxOutputChars`). Markup's own `MarkupLimitExceededException` is its `InnerException`; the text importer's size cap (`TextImportOptions.MaxInputChars`) has none. Hostile nesting stops quickly instead of running for minutes.

## RTF import (2.5.0)

```csharp
var result = RtfConversion.ImportDetailed(File.ReadAllBytes("letter.rtf"));   // or a Stream, or a string
result.Document.SaveTo("letter.docx");
foreach (var w in result.Warnings) Console.WriteLine(w);
```

`RtfConversion.Import` and `ImportDetailed` read Rich Text Format (Word, WordPad, LibreOffice, mail clients) into a new `Document`, or append to a `target` (a refused import leaves the target unchanged).
- **Read:** text in the document and font code pages (`\ansicpg`, `\fcharset`, `\uN` with `\ucN`), character and paragraph formatting, styles (built-in names become Word's styles), tables with widths, merges and nesting, lists (`\listtable` becomes real Docs lists), HYPERLINK fields (never followed; unsafe schemes stay text and are listed as blocked), other fields' results, PNG and JPEG pictures (EMF and WMF kept as bytes), shapes' text boxes and pictures, footnotes and endnotes, headers and footers, sections and page setup, document properties.
- **Not read:** OLE objects (their result picture or text is kept, with a warning). Encapsulated HTML (`\fromhtml`) is read as RTF.
- **Limits, on by default** (`RtfImportOptions`; `ForTrustedInput()` raises them): input bytes 64 MiB, group depth 256, tokens 16 Mi, paragraphs 1,000,000, runs 2,000,000, picture bytes, table nesting and cells. A breach is `DocxLimitExceededException` naming the limit; malformed input is `DocxFormatException` with the byte offset. Cancellation is checked throughout.
- **Numbers are never clamped:** a value outside Word's range (a measurement past 22 inches, a font size past 1,638 pt, a colour component past 255, a list level past 8, and so on) is `DocxFormatException` naming the control word, the number, the range and the byte offset. Only sizes the file doesn't state directly (a picture's goal × scale, a shape's edges) are fitted to Word's 22 inches, with a warning, as Word does. Nothing recurses on the input: a million nested groups are refused at the depth limit, or read on a 256 KB stack with no limit.
- **Measured:** all 528 RTF files of LibreOffice's Writer import and export tests import and save.

## Export notes

- **Formatting.** Formatting is written only where it differs from the paragraph's own style. A bold heading style does not make every word `**bold**`.
- **Preview** (`HtmlExportOptions.Preview()`):
  - **Output:** a fragment in `div.chuvadi-docx`, with inline styles only.
  - **Content limits:**
    - Pictures are written as `data:` URIs, up to 2 MiB each.
    - Picture types a browser cannot show (EMF, WMF, TIFF) are written as their alternative text.
    - At most 2000 blocks.
  - **Safety:** it contains no script, no event handler and no external reference.
    - Any link that could run something (`javascript:`, `data:` and the like) is written as plain text.
    - Markup's default `SanitizerPolicy` removes nothing from the preview. It only makes links inert and prefixes ids, as it does for any mail.
- **Emphasis CommonMark cannot express.** When delimiters cannot open or close at a spot (for example `**Note:**text`, or an emphasised part of a word with `_`), the Markdown exporter writes raw `<strong>`, `<em>` or `<del>` tags, or drops the formatting (`MarkdownExportOptions.EmphasisFallback`). Renderers that escape raw HTML show such tags literally.
- **Unsafe links in every export.** Links with schemes other than http, https, mailto, tel and ftp are never written as links, in any export.
- **Markdown AST.** `MarkdownConversion.ToAst` returns the Chuvadi.Markup AST, so you can edit it, render it or write it with your own `MarkdownWriterOptions`.

## Options

Every exporter's options derive from `ExportOptions`:
- headers and footers, notes, text boxes, hidden text
- tracked-changes view
- code and quote style ids, monospace fonts
- picture mode, resolver and size cap

The importers share `ImportOptions`:
- picture resolver, allowed types, maximum width and size
- code and quote styles, code font
- task markers, bookmarks

On top of those, each format has its own full option set: `TextImportOptions`, `TextExportOptions`, `MarkdownImportOptions`, `MarkdownExportOptions`, `HtmlImportOptions`, `HtmlExportOptions`.

## Platforms and threads

The same as Chuvadi.Docs (see its README, **Platforms and threads**): pure managed `net10.0`, trim- and NativeAOT-compatible, no native code. The converters work on strings, bytes and streams only and never touch the disk. They have no mutable static state: run any number at once, each on its own `Document`. `HtmlImportOptions.DefaultPolicy()` returns a new policy on every call.

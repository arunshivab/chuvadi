# Chuvadi.Slides - Changelog

## 1.2.0 (2026-12-24)

Together with Chuvadi.Slides.Legacy 1.2.0 under one tag (`slides-v1.2.0`). What 1.1.0 reported as "not in the model"
for document properties, sections, custom shows and text properties is now in the model (N2, N3, N5; Rule 5 approved,
D-529). Additive only: no existing member changes, and every new field is null or empty when the file does not state it.

- **New API:**
  - `PresentationProperties`: `Category`, `ContentStatus`, `Identifier`, `Version`, `Language`, `LastPrinted`,
    `Revision`, `Company`, `Manager`, `HyperlinkBase`, `Application`, `Template`, and `Custom`
    (`CustomProperty`: name, `CustomPropertyType`, typed value, stored type, stored text, `LinkTarget`).
  - `Presentation.Sections` (`SlideSection`) and `Presentation.CustomShows` (`CustomShow`), with slide indexes in
    stored order (repeats kept).
  - `TextFont.UnderlineLine`, `UnderlineFill`, `RightToLeft`; `TextRun.HoverHyperlink`;
    `TextBodyProperties.Upright`, `VerticalOverflow`, `HorizontalOverflow`, `SpaceFirstLastParagraph`;
    `TextParagraph.FontAlignment` (each format's own values, as stored).
  - `EmbeddedFont.IsSubset` (.ppt; null where the format does not say).
  - `SlideTable.Background` (r2, D-560): the fill behind the whole table. .pptx: the table style's `a:tblBg`
    (before, read by nothing and not reported); .odp: the table frame's fill. `NoFill` when there is none.
  - `SlideShape.StoredBounds` (r3, Checker F-3): the box as stored when the reader derived `Bounds` from it (today, a
    .ppt shape turned by about a quarter turn); null otherwise.
  - `SlidesReadOptions.MaxCustomProperties`, `MaxCustomShows`, `MaxSections` (1,000 each; 100,000 with
    `ForTrustedInput()`): over a limit, the first N are kept and the rest reported.
- **Sources per format:**
  - .pptx: core.xml, app.xml and custom.xml; `custShowLst`; the `p14:sectionLst` extension; `a:uLn`/`a:uFill`,
    `a:rtl`, `a:hlinkMouseOver`, `bodyPr` attributes and `pPr@fontAlgn`.
  - .odp: `meta.xml` (including `meta:user-defined`); `presentation:show`; `style:text-underline-color`/`-width` and
    paragraph `style:vertical-align`.
  - FORMAT-NOTES lists each mapping.
- **Warnings retired:** `document-property`, `section`, `custom-show` and `text-property` for what is now carried.
  They remain for unmapped or unreadable values, unresolved slide references, count limits, and .odp underline widths
  ODF gives no size to.
- **Behaviour change:** fewer warnings for the same file; the data is in the model instead.
- **Fixed (was silent in 1.1.0):** .odp underline colour and width were neither read nor reported.
- **Fixed in r6 (Audit B D-660 notes, D-662):** warning and limit messages only; no data changes.
  - A grouped .odp fill warning counts shapes, not names: two shapes named "Same", or two unnamed shapes, are two
    shapes ("'Same' ×2"). Before, they read "1 shape".
  - A shape whose name or id is empty is listed as "an unnamed …", as one with none is, not as `''`. Only stored
    names are quoted in the list.
  - Counts in these messages and in every security-limit message are written in the invariant culture ("1,001"), so
    the text is the same on every machine. Before, it followed the machine's culture ("1.001" under German settings).
  - "A chain of 1 saved edit" reads in the singular (missed in r5).
- **Fixed in r5 (Checker D-631 wording notes, D-643):** warning and limit messages only; no data changes.
  - A count of one reads in the singular: "1 shape keeps no fill", "more than 1 shape", "More than 1 section".
    This covers the grouped .odp fill warnings, every security-limit message and the list limits. A grouped count of
    1,000 or more now has a thousands separator, as the limit messages always had.
  - An .odp gradient, hatch or fill image with an empty name, or no name, reads "names no gradient" (hatch, fill
    image) instead of quoting an empty name. An empty name and no name on one page give one warning.
- **Fixed in r4 (Checker D-602 notes and Audit B, D-616):**
  - A missing .odp gradient, hatch or fill image that many shapes use gives one warning per page naming them, not
    one per shape.
  - A picture fill that names no picture at all is reported in .pptx and .odp, as .ppt already did.
  - Inline .odp image data that is not valid is reported once, as invalid. It is no longer also reported as a
    missing file.
  - The derived `upArrow` outline winds the same way round as the standard's `downArrow`.
  - A comment placed directly on an .odp page (`office:annotation`) is read as a comment without also being reported
    as an unknown element skipped.
  - LibreOffice extension properties on a graphic style (`loext:*`, such as glow, soft edge and shadow blur) are
    reported by name. They are outside ODF 1.3 and were neither read nor reported.
- **Fixed in r3 (Checker D-576, D-585):**
  - `upArrow` has its outline. No edition's preset file defines it, so it is derived from the standard's
    `downArrow`, turned upside down (SOURCES.md). Before, it was a box with a `GeometryFallback` warning.
  - Missing fill references are reported, as the .ppt reader already did. These are a .pptx `blipFill` whose
    picture is missing, and an .odp gradient, hatch or fill image that is not defined or whose file is missing.
    All were silent before.
  - A table background's effect is reported for `effectLst` and `effectDag` too (r2 looked for an element the
    schema does not have). An unknown child of `a:tblBg` is reported.
- **Fixed from Layout's visual round on real decks (D-540):**
  - .odp layers: a shape on a layer whose `draw:display` is "none" or "printer" ([ODF 1.3] §19.132, §19.189) is
    `Hidden`, as a shape's own display already was. Before, it was drawn.
  - .odp list indents: in the default label-width-and-position mode, `text:space-before` and `text:min-label-width`
    (§20.431, §20.433, §20.435) give `MarginLeft` and a negative `Indent`, the hanging indent. Before, both were 0.
  - .odp label-alignment mode: `style:list-level-label-alignment` is used only when the mode says label-alignment,
    as §17.20 requires (behaviour change: before, the element was used whatever the mode).
  - .odp table frames: the fill behind a table was dropped silently; it is now `SlideTable.Background` (r2).

## 1.1.0 (2026-12-24)

Together with Chuvadi.Slides.Legacy 1.1.0 under one tag (`slides-v1.1.0`). **Nothing the readers see is dropped
silently any more** (D-505, D-507): it is in the model, or `Presentation.Warnings` reports it. From the Slides
chat's self-inventory and the second independent audit (stage 3), merged into one plan.

- **New API (additive; nothing existing changes):**
  - `SlidesWarning.Feature` and `SlidesWarningFeatures`: a stable key on every "not in the model" warning.
  - `PictureShape.Adjustments` and `PictureFill.Adjustments` (`PictureAdjustment`: name, stored values, colours):
    washout (brightness and contrast), greyscale, black and white, duotone, colour change and replacement, tints.
  - `TextFont.Outline` (outline-only "hollow" text was invisible: its fill is none and only the outline draws it),
    `TextFont.Shadow`, `TextFont.Emboss`.
  - `Presentation.EmbeddedFonts` (`EmbeddedFont`, `EmbeddedFontStyle`): `.pptx` and `.odp` fonts, bytes on demand.
  - `PatternFill.Image`: a `.ppt` pattern's own bitmap.
  - `TextExtractOptions.IncludeAltText` (default off): titles, alternative text and descriptions.
- **Changed output (Rule 5, approved in D-507):**
  - `ExtractText` writes a paragraph break inside a table cell as `\v`, not a space, so no text is changed.
  - `.odp`: comments anchored in text become slide comments; a picture's `draw:image-opacity` is its opacity.
  - `.odp`: a 3-D scene, and a frame holding a floating frame, an applet or unknown content, are `UnsupportedShape`s
    with a warning (they vanished before).
- **Now reported** (each once per feature, slide and part): shape effects and 3-D, text effects and properties
  outside `TextFont`, artistic picture effects, `.odp` picture cropping, footnotes, animations, transitions and
  timings, sections, custom shows, the handout master, document properties outside `PresentationProperties`, values
  out of range (used clamped, as before), unknown keywords and unknown elements in a shape tree or in text.
- **Tests:** the second auditor's probe decks as fixtures (`tests/Chuvadi.Slides.Tests/Probes/D505`, unchanged), a
  test per finding, typed API tests, and an element census that fails when a test deck holds an element that is
  neither read nor reported.
- **rev3 (D-524, the independent audit of rev2, findings F-1 to F-6; all older than 1.1.0):**
  - **Fixed, .odp:** LibreOffice's slide comments (`officeooo:annotation`) are read; they were warned and lost (F-1).
    A shape LibreOffice hides (`drawooo:display="none"`) is `Hidden`; it read as visible, a value changed (F-2).
  - **New API:** `Presentation.ExtractTextDetailed` (`TextExtractResult`, `TextOmission`, `TextOmissionKind`): the
    same text as `ExtractText`, with what it left out and why (F-3). `ExtractText` is unchanged.
  - **Now reported:** an `mc:AlternateContent` with no understood choice and no fallback (an equation, F-4), and an
    unknown element inside a paragraph (F-5). Chart, SmartArt, object, media, ink and control warnings carry the new
    key `SlidesWarningFeatures.UnsupportedShape` ("unsupported-shape"; 3-D models keep "3d") (F-6).
  - **Tests:** `AuditR3Tests` (15) and one LibreOffice-made probe (`Probes/R3`); every finding's test fails on rev2.

## 1.0.0 (2026-12-08)

First release, together with Chuvadi.Slides.Legacy 1.0.0 under one tag (`slides-v1.0.0`). A read-only presentation
reader written from the published specifications (see `docs/Chuvadi.Slides/cleanroom/SOURCES.md`), built only from
the BCL.

- **Formats:** `.pptx` family (Transitional and Strict) and `.odp` family; password-protected `.pptx` with Agile
  encryption. Standard and Extensible encryption, and encrypted `.odp`, are refused with
  `SlidesUnsupportedException`. A `.ppt` is refused with a message naming Chuvadi.Slides.Legacy.
- **API:** `Presentation.Load` (stream, stream with password, path), `Presentation.Sniff`, `ExtractText` with
  `TextExtractOptions`, `Dispose`. The model: `Slide`, the shape classes (`AutoShape`, `PictureShape`,
  `ConnectorShape`, `GroupShape`, `TableShape`, `UnsupportedShape`), geometry (`ShapeGeometry`, `ShapePath`,
  `PathCommand`), paint (`SlideColor`, the fill classes, `LineStyle`), text (`TextBody`, `TextParagraph`, `TextRun`,
  `TextFont`, `TextBullet`, `TextWarp`), `SlideImage`, `SlideTable`, `SlideComment`, `PresentationProperties`,
  `ActiveContentReport`, `SlidesWarning`; EMU units through `Emu`.
- **Reading:** slide → layout → master → theme inheritance with colour maps, placeholders (empty inherited ones not
  drawn), shape styles, markup compatibility, groups, connectors, pictures (bytes on demand, type from the bytes),
  tables with their style applied, SmartArt drawings, charts and other unsupported content with their preview,
  notes, legacy and modern comments, hyperlinks and click actions, fields, text warps (reported as stored, not
  applied), document properties, and an active-content
  report (macros, ActiveX, embedded objects, every external reference). OpenDocument styles, lists, enhanced
  geometry, tables and master pages.
- **Geometry:** custom geometry and ODF enhanced geometry are evaluated to path commands. **Preset outlines:** the
  standard's 186 preset definitions (ECMA-376 Part 1, 5th edition, `presetShapeDefinitions.xml`, pinned with its
  SHA-256 and generated into a compact table by `tools/Chuvadi.Slides.PresetGen`). `upArrow` is missing from that
  file, so it, like any unknown name, falls back to its bounding box with a `GeometryFallback` warning.
- **Package reading:** zip containers, manifests and XML parts go through the shared hardened package code
  (`BoundedZip`, `BoundedXml` and the hardened `OoxmlPackage` open, D-431).
- **Security:** `SlidesReadOptions` with 25 limits, all on by default, and `ForTrustedInput()`, including whole-load
  budgets for XML attributes (`MaxAttributes`) and path commands (`MaxTotalGeometryCommands`), and a cap on one start
  tag's attributes (`MaxAttributesPerElement`, counted before the tag is read);
  `SlidesSecurityLimitException`, `SlidesPasswordRequiredException`, `SlidesUnsupportedException`, all subclasses of
  `SlidesFormatException`. DTDs refused, no resolver, no network, no disk, nothing run. A master's and layout's shapes
  are built once and shared by the slides that use them; warnings are capped at 10,000 per load. A password-protected
  `.pptx` is checked (container, EncryptionInfo, algorithms, declared length) before decryption; AES-128/192/256 with
  SHA-1/256/384/512 or MD5 are read (Office 2010's AES-128 with SHA-1 included), and other algorithms are unsupported. An independent
  security review was done before release; its findings are fixed and kept as regression tests. See `SECURITY-MODEL.md`.
- **Pictures:** `SlideImage.ReadAllBytes(CancellationToken)` and `OpenRead(CancellationToken)`, beside the overloads
  without a token.
- **Data:** text is kept exactly as stored (see FORMAT-NOTES.md for the ODF white-space rule, which is the format's
  own definition).
- **Platforms:** trimmable and NativeAOT-compatible (verified with a trimmed and an AOT `linux-x64` publish).
- **Tests:** 138 in `Chuvadi.Slides.Tests` (basics, features, Strict, OpenDocument, the hostile-input suite, stack
  depth, fuzz regressions, a time-boxed mutation fuzzer, the preset generator and table, and the security review's
  regression tests, text warps, and the preset table against its pinned source) and 11 manual verification groups.

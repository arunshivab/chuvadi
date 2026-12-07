# Chuvadi.Slides - Changelog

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

# Chuvadi.Slides: format notes

How each format is mapped onto the one model, where the specifications leave a choice and which choice was made, and
what the model does not carry (each such item gives a warning with a `Feature` key; nothing is dropped silently since
1.1.0, D-505). Section numbers refer to the sources in `cleanroom/SOURCES.md`.

The rule for every format: **values are read and shown exactly as stored.** Text is never trimmed, collapsed,
re-cased or "fixed"; numbers are never rounded beyond what a format's own definition requires. Where a value is
derived (a theme colour resolved to RGB, a placeholder's inherited font), the model keeps what was stored next to
the derived result (`SlideColor.Source`, `SchemeName`, `StoredValue`, `Transforms`).

## Common model choices

- **Units.** Everything is EMU (914,400 per inch). ODF lengths (`cm`, `mm`, `in`, `pt`, `pc`, `px`) are converted at
  the spec's ratios; `.ppt` master units are 576 per inch, so one unit is 1,587.5 EMU; a shape's position and size are rounded to
  the nearest EMU (a tie goes to the even value).
- **Drawing order.** `Slide.Shapes` is master shapes, then layout shapes, then slide shapes, each in file order.
  A master's or layout's shapes are left out when the slide (or layout) says not to show them. Placeholders are
  never inherited as shapes; their properties flow into the slide's placeholder of the same type and index.
- **Empty placeholders** inherited from a layout or master are not drawn (what an editor shows outside edit mode).
- **Geometry.** Every shape carries its evaluated outline in `ShapeGeometry.Paths`, in shape coordinates (0,0 to
  width,height). Arcs are converted to cubic Béziers (one per quarter turn at most). Presets come from the standard's
  own `presetShapeDefinitions.xml` (5th edition; 186 presets). `upArrow` is in no edition's file, so from 1.2.0 r3 it
  is derived: the standard's `downArrow` turned upside down (SOURCES.md), which makes 187, every ST_ShapeType name. A
  name with no definition, or a formula that cannot be evaluated, falls back to the bounding rectangle with a
  `GeometryFallback` warning.
- **Text warps** (`.pptx` `a:prstTxWarp`, ECMA-376 Part 1 §20.1.9.19): the nearest body properties that have one give `TextBodyProperties.Warp`
  as stored. Adjust values are kept when they are stored as plain values (`val N`), as for shape adjust values. The
  warp outlines (`presetTextWarpDefinitions.xml`) are not used: text is laid out flat, with a
  `ContentNotDrawn` warning for any warp other than `textNoShape`.

## Colour arithmetic (ECMA-376 Part 1 §20.1.2.3)

The standard names the transforms but not all of the arithmetic. The reader does this, to be checked against decks
saved by the main editors:

| Transform | Applied in |
|---|---|
| `tint`, `shade` | linear RGB (sRGB decoded, mixed towards white or black, re-encoded) |
| `lumMod`, `lumOff`, `satMod`, `satOff`, `hueMod`, `hueOff`, `lum`, `sat`, `hue` | HSL |
| `alpha`, `alphaMod`, `alphaOff` | the alpha channel, clamped to 0 to 100 % |
| `comp`, `inv`, `gray`, `gamma`, `invGamma`, `red*`, `green*`, `blue*` | as their definitions say |

Transforms are applied in file order. Final channel values round half away from zero (plus 1e-9, so that values the
arithmetic lands exactly on .5 from below round as an editor shows them). `phClr` resolves to the colour of the
placeholder that uses the style, and keeps that colour's `SchemeName`.

## 1.2.0: document properties, sections, custom shows, embedded fonts and text details

Each field is carried exactly as stored, and is null or empty when the format or file does not state it.

### `PresentationProperties` (N2)

| Field | .pptx | .odp | .ppt |
|---|---|---|---|
| Category, ContentStatus, Identifier, Version | `docProps/core.xml` `cp:category`, `cp:contentStatus`, `dc:identifier`, `cp:version` | — | Category: DocumentSummaryInformation PIDDSI 0x02 |
| Language | `dc:language` | `dc:language` | — |
| LastPrinted | `cp:lastPrinted` | `meta:print-date` | PIDSI 0x0B (FILETIME) |
| Revision | `cp:revision` | `meta:editing-cycles` | PIDSI 0x09 |
| Company, Manager, HyperlinkBase | `docProps/app.xml` | — | Company and Manager: PIDDSI 0x0F, 0x0E |
| Application, Template | `app.xml` | `meta:generator`, `meta:template` `xlink:href` | PIDSI 0x12, 0x07 |
| Custom | `docProps/custom.xml` | `meta:user-defined` | the DocumentSummaryInformation's second section |

**Custom property types:**
- **.pptx** (ECMA-376 Part 1 §22.3.2.2; the vt types of §22.4):
  - lpwstr, lpstr and bstr are Text;
  - i1–i8, int, ui1–ui8 and uint are Integer;
  - r4, r8 and decimal are Real;
  - bool is Boolean;
  - filetime and date are DateTime;
  - blob, oblob, stream, ostream, storage, ostorage and vstream are Binary (base64);
  - anything else is Other, reported.
- **.odp** (ODF 1.3 Part 3 §19.338):
  - string, the default, is Text;
  - float is Real;
  - boolean is Boolean;
  - date is DateTime;
  - time (a duration) is Duration.
- **.ppt** ([MS-OSHARED] §2.3.3.2.3.1):
  - VT_I2 and VT_I4 are Integer;
  - VT_R8 is Real;
  - VT_BOOL is Boolean;
  - VT_LPSTR (in the section's code page) and VT_LPWSTR are Text;
  - VT_FILETIME is DateTime;
  - VT_BLOB is Binary;
  - any other type is Other, reported.
- **.ppt names** come from the Dictionary ([MS-OLEPS] §2.17 and §2.16): UTF-16 for code page 1200, otherwise 8-bit
  in the section's code page.

### `Sections` and `CustomShows` (N3)

- **.pptx sections:** the presentation's `ext` with URI `{521415D9-36F7-43E2-AB2F-B90AF26B5E84}` holds
  `p14:sectionLst` ([MS-PPTX] §2.2.5, §2.3.1.25). A section's `p14:sldId@id` matches a `p:sldId@id`.
- **.pptx custom shows:** `p:custShowLst/p:custShow` (`name`, `id`), with `p:sldLst/p:sld@r:id` naming slide parts
  (ECMA-376 §19.2.1.6, §19.2.1.7).
- **.odp custom shows:** `presentation:settings/presentation:show` (§10.9.3.8). `presentation:pages` is draw:name
  values separated by U+002C (§19.408), split at each comma. ODF 1.3 has no sections.
- **.ppt custom shows:** NamedShowsContainer 0x0410 → NamedShowContainer 0x0411 → a CString name and a
  NamedShowSlidesAtom 0x0412 of slide ids in play order ([MS-PPT] §2.6.2 to §2.6.5). .ppt has no sections.

### `EmbeddedFonts` (N4, .ppt)

- **Where they are:** both font collections ([MS-PPT] §2.9.8; §2.9.11 in the `"___PPT10"` tag). Each
  FontCollectionEntry is a FontEntityAtom followed by up to four FontEmbedDataBlob records (§2.9.9).
- **Style:** the blob's recInstance gives it: 0 regular, 1 bold, 2 italic, 3 bold italic (§2.11.5).
- **`IsSubset`:** fEmbedSubsetted (§2.9.10).
- **Bytes:** the record's data, exactly as stored.

### Text details (N5)

| Field | .pptx | .odp | .ppt |
|---|---|---|---|
| `TextFont.UnderlineLine` | `a:uLn`; `a:uLnTx` → null | `style:text-underline-width` as a length (§20.392). "auto" and "normal" → null; the other keywords, percent or integer → null and reported (ODF gives no size) | — |
| `TextFont.UnderlineFill` | `a:uFill`; `a:uFillTx` → null | `style:text-underline-color` (§20.388); "font-color" → null | — |
| `TextFont.RightToLeft` | `a:rtl` (§21.1.2.2.8: absent = inherit; a bare element = on) | — | — |
| `TextRun.HoverHyperlink` | `a:hlinkMouseOver` | — | — |
| `TextBodyProperties.Upright`, `VerticalOverflow`, `HorizontalOverflow`, `SpaceFirstLastParagraph` | `bodyPr` attributes, first level that states each | — | — |
| `TextParagraph.FontAlignment` | `pPr@fontAlgn` | paragraph `style:vertical-align` (§20.396.1) | TextPFException.fontAlign (§2.9.20), as a decimal number |

## PresentationML (.pptx)

- **Inheritance:** slide → layout → master → theme, with the master's colour map (`clrMap`) and any
  `clrMapOvr` applied before scheme colours resolve. Text properties are merged level by level: master text styles
  (title, body, other), then the master placeholder, the layout placeholder, the shape's list style, the paragraph
  and the run.
- **`p:style`** references (`lnRef`, `fillRef`, `fontRef`) are resolved against the theme's format scheme, with
  `phClr` taken from the reference's own colour. Effects (an `effectLst` or `effectDag` in the shape properties, or
  the theme effect style an `effectRef` with `idx` 1 to 3 names) and 3-D (`scene3d`, `sp3d`) are not in the model:
  they are reported (`shape-effect`, `3d`) once per slide part.
- **Picture adjustments** (`a:blip` children, §20.1.8): carried in `Adjustments` by element name with the attributes
  and colours as stored; `alphaModFix` is `AlphaPercent`. Artistic effects (`a14:imgProps` in the extension list) and
  the content of `alphaMod` and `fillOverlay` are reported (`picture-adjustment`).
- **Run outline and effects:** the run's `a:ln` is `TextFont.Outline`; an outer or preset shadow in the run's effect
  list sets `TextFont.Shadow`, and any run effects are also reported (`text-effect`), since their details are not
  carried. Underline line and fill (`uLn`, `uFill`), run `rtl`, mouse-over links, `fontAlgn` other than `auto`, and
  the body's `upright`, overflow clipping and `spcFirstLastPara` are reported (`text-property`).
- **Embedded fonts** (`p:embeddedFontLst`, §19.2.1.9 and §19.2.1.10): every face, by relationship, with the content
  type the package declares, in `Presentation.EmbeddedFonts`.
- **Deck level:** sections (`p14:sectionLst`), custom shows (`custShowLst`) and the handout master are reported once;
  transitions (`p:transition`) and animations (`p:timing`) once per load; core properties `category`,
  `contentStatus`, `identifier` and `version`, custom properties, and app.xml's `Company`, `Manager` and
  `HyperlinkBase` when they hold values (`document-property`).
- **Values out of range** (a font size, a level, a span, a coordinate beyond ±2^40 EMU...) are used clamped, as
  before, and reported (`out-of-range`); an unknown `anchor`, `vert` or `algn` keyword uses the default and is
  reported the same way. An element in a shape tree that the schema does not define there is reported
  (`unknown-content`).
- **Markup compatibility** (ECMA-376 Part 3): an `mc:Choice` is taken only when every namespace it requires is
  understood (PresentationML, DrawingML and relationships); otherwise `mc:Fallback`. A block with neither (such as an
  equation, `a14:m`, written without a fallback) is skipped and reported (`unknown-content`; 1.1.0 rev3, audit F-4).
  Inside a paragraph, an element other than `a:pPr`, `a:r`, `a:br`, `a:fld` and `a:endParaRPr` is reported the same
  way (F-5).
- **Strict** (ISO/IEC 29500 Strict, `purl.oclc.org` namespaces) is read by the same code: names are matched by
  local name within the known Transitional and Strict namespaces.
- **Text escapes (build-notes point 1, pending Arun's OK).** `a:t` is `xsd:string`, not `ST_Xstring`, so the
  `_xHHHH_` escape of §22.9.2.19 does not apply to it and a literal `_x000B_` is kept as seven characters.
- **Tables:** the table style from `tableStyles.xml` is resolved into each cell's fill and borders, honouring the first/last row and column and banding options.
  The style's `a:tblBg` fill or fill reference is `SlideTable.Background` (1.2.0 r2, D-560); its effect
  (`effectLst`, `effectDag` or `effectRef`) is reported. `a:grpFill` gives `NoFill`, because a table sits in no group
  whose fill it could take; any other child the reader does not know is reported (r3).
- **Missing fill references (r3; r4):** a `blipFill` whose relationship or part is missing, or (r4) that names no
  picture at all, is a `PictureFill` with no image, reported (`MissingPart`) once per slide and relationship, as a
  picture shape already was.
  A style id the file does not define (an editor's built-in style that was not saved into the deck) gives a
  `MissingTableStyle` warning and the cells' own formatting only.
- **SmartArt:** the diagram's stored drawing part (`dsp:drawing`) is read as a group; shapes are placed relative to
  the diagram's frame (build-notes point 7, to be checked with real decks). Without a drawing part the diagram is an
  `UnsupportedShape` of kind `Diagram`.
- **Comments:** both the legacy (`p:cmLst`) and the modern (`p188:cmLst`) parts. Legacy positions are given as
  stored (build-notes point 7).
- **Charts, OLE, media, ink, 3-D models:** `UnsupportedShape`, with the stored preview picture when there is one.
- **Fields:** slide number, date and time and others are kept as `TextRunKind.Field` with the stored text and
  `FieldType`; the library does not recompute them.

## OpenDocument (.odp)

- **Styles** (ODF 1.3 Part 3 §16): automatic and common styles from `content.xml` and `styles.xml`, each in its
  own scope, with parent chains followed up to `MaxStyleChainDepth`. **A parent chain that loops ends at the loop
  with a `PropertySkipped` warning** and the deck still opens (build-notes point 2, pending Arun's OK).
- **White space** (§6.1.2): ODF defines collapsing of white space in text content, with `text:s`, `text:tab` and
  `text:line-break` for the characters that must stay. The reader applies exactly that rule, which is the format's
  own meaning of the stored text, and nothing more.
- **Enhanced geometry** (§19.145 onwards): `draw:enhanced-path`, `draw:equation` and `draw:modifiers` are
  evaluated with the same evaluator as DrawingML presets; angles in `T`, `U` and `G` commands are clamped to one
  turn.
- **Master pages:** master shapes are drawn under each slide; header, footer, date-time and page-number fields take
  the slide's declarations.
- **Encrypted files** (manifest `encryption-data`) are refused with `SlidesUnsupportedException`.
- **LibreOffice's extension namespaces** (1.1.0 rev3, audit F-1 and F-2): LibreOffice writes a slide comment as
  `officeooo:annotation` (`http://openoffice.org/2009/office`) with the children of `office:annotation`, and a hidden
  shape as `drawooo:display="none"` (`http://openoffice.org/2010/draw`). Both are read like their ODF forms; a
  standard `draw:display` wins when both are present. (Seen in files LibreOffice 24.2.7.2 writes; see
  `tests/Chuvadi.Slides.Tests/Probes/R3/SOURCE.md`.)
- **Layers (1.2.0, D-540):** every `draw:layer-set` in `office:master-styles` ([ODF 1.3] §10.2.2, §10.2.3) is read
  by layer name (the first of a name wins). A shape whose `draw:layer` (§19.189) names a layer with `draw:display`
  "none" or "printer" (§19.132; default "always") is `Hidden`, as a shape's own display is read; "screen" and
  "always" show it.
- **List indents (1.2.0, D-540):** `text:list-level-position-and-space-mode` (§20.431) decides. In the default,
  label-width-and-position, the label starts `text:space-before` (§20.435) after the paragraph's left margin and the
  text starts `text:min-label-width` (§20.433) after the label: `MarginLeft` = margin + space-before +
  min-label-width, `Indent` = −min-label-width. `text:min-label-distance` (§20.432) only pushes text further when a
  label is wider than its box, which needs the label's measured width, so it is left to the renderer. In
  label-alignment mode, `style:list-level-label-alignment` (§17.20) gives `fo:margin-left` (added to the paragraph's)
  and `fo:text-indent`; the element is ignored in the other mode. A bullet's size is its `fo:font-size` percentage as
  stored (StarSymbol bullets are often 45%).
- **Missing named fills (r3; r4):** a fill naming a `draw:gradient`, `draw:hatch` or `draw:fill-image` that is not
  defined, a bitmap fill naming no image, or a fill image whose file is missing, is reported (`MissingPart`). The shape
  keeps no fill (gradient), the default single hatch, or a `PictureFill` with no image. From r4 each missing name gives
  one warning per page, naming the shapes it affects (the first 20, then a count). Inline image data that is not
  valid base64 has its own warning.
- **LibreOffice extension properties (r4):** attributes in the `loext` namespace
  (`urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0`, as real files declare it) on a graphic
  style are outside ODF 1.3. They are not read; each one present is reported once per page by its stored name
  (`shape-effect`). This covers LibreOffice's glow, soft edge and shadow blur.
- **Table frames (1.2.0, D-540; r2, D-560):** a `draw:frame` holding a table may have a fill of its own, drawn behind
  the cells (LibreOffice draws it). It is `SlideTable.Background`; the cells keep their own fills.
- **Picture adjustments:** `draw:luminance`, `draw:contrast`, `draw:gamma`, `draw:red`, `draw:green`, `draw:blue`,
  `draw:color-mode` and `draw:color-inversion` from the picture's graphic style, in that order, as `odf:<name>` with
  the stored value. `draw:image-opacity` is the picture's `AlphaPercent` (`draw:opacity` when it is absent).
- **Text:** `fo:text-shadow` sets `TextFont.Shadow`; `style:font-relief="embossed"` sets `Emboss`; engraving and
  outline text (`style:text-outline`, which stores no width or colour) are reported (`text-effect`, `text-outline`).
  Comments anchored in text (`office:annotation`, or LibreOffice's `officeooo:annotation`, inside a paragraph) join
  the slide's comments; footnotes
  (`text:note`) are reported (`footnote`); any other element in text outside the text namespace is reported.
- **Shapes not drawn:** a 3-D scene (`dr3d:scene`) is an `UnsupportedShape` (`Model3D`); a frame holding a
  floating frame, an applet or anything this reader does not know is an `UnsupportedShape` with a warning; a shadow
  (`draw:shadow="visible"`) and extrusion are reported (`shape-effect`, `3d`). Animations (`anim:*`,
  `presentation:animations`) and transitions or automatic timings on a page style are reported once per load, custom
  shows once, and user-defined document properties once.
- **Embedded fonts:** `style:font-face` with `svg:font-face-src`/`svg:font-face-uri` pointing into the package, in
  `Presentation.EmbeddedFonts`, with the stored `svg:font-face-format` as `ContentType`. An address outside the
  package is reported in `ExternalReferences` and never fetched.
- **Not carried, reported (build-notes point 6):**
  - picture cropping (`fo:clip`), which needs the picture's pixel size (`picture-adjustment`);
  - hatch fills are given as a `PatternFill` with the pattern `odf-hatch:<style>:<rotation>`;
  - line markers as a `LineEnd` with the type `marker:<name>`;
  - ODF dash styles as the dash name `dash`.

## PowerPoint 97-2003 (.ppt, Chuvadi.Slides.Legacy)

- **Container:** the shared hardened compound-file reader (MS-CFB). The `PowerPoint Document` stream is read from the
  `Current User` stream's offset through the chain of `UserEditAtom`s (MS-PPT §2.3.3); for each persist id the
  newest persist-directory entry wins. A chain that loops, or is longer than `MaxEditChain`, is refused.
- **Slides:** the slide list from the `SlideListWithText` instances (slides, masters, notes); `SlideAtom` flags decide
  whether the master's shapes, scheme and background apply. Hidden slides come from `SlideShowSlideInfoAtom`.
- **Shapes:** the OfficeArt tree (MS-ODRAW): group transforms, anchors (master units), shape-type → preset name
  (45 MSOSPT types are mapped, each to a preset in the table, type 68 → `upArrow` through the derived outline from
  r3; other types draw as their bounding box with a warning), the first adjust value scaled from 21,600 to
  100,000, fills (solid, pattern, gradient, picture and texture), lines (dash, ends, cap, join), rotation and flips, names and alternative
  text. Tables are the groups tagged with property `0x03A0`.
- **Callouts (1.2.0, D-540):** MSOSPT 61, 62 and 63 ([MS-ODRAW] §2.4.24: msosptWedgeRectCallout,
  msosptWedgeRRectCallout, msosptWedgeEllipseCallout) are `wedgeRectCallout`, `wedgeRoundRectCallout` and
  `wedgeEllipseCallout`. adjustValue and adjust2Value (0x0147, 0x0148) are the pointer's tip in the shape's
  21,600-unit space; the presets take the tip as an offset from the centre in 1/100,000 of the size, so
  `adj1` = (x − 10,800) / 21,600 × 100,000 and `adj2` likewise for y. [MS-ODRAW] gives no meaning to these values
  for legacy shapes; this one is what a real file shows (a callout turned 270° whose tip LibreOffice draws below it).
  Neither stored: the preset's default.
- **Turned shapes (1.2.0, D-540):** a shape anchored on the slide (OfficeArtClientAnchor, not a group's child anchor)
  and turned by [45°, 135°) or [225°, 315°) stores the bounds it has once turned. Its frame is that box with width
  and height swapped about the same centre. Neither [MS-PPT] §2.7.1 and §3.8.1 nor [MS-ODRAW] §2.3.18.5 states this.
  It is what real files show: a title turned 270° with vertical text (txflTextFlow 1) is stored as a wide strip at the
  top of the slide, and read unswapped it would stand mostly above the slide. Groups and shapes inside groups keep
  their bounds as stored, because no file seen shows the rule there. From r3 the box as stored is kept in
  `SlideShape.StoredBounds` (null for every other shape), so a caller can recover if a boundary proves wrong.
- **WordArt (1.2.0, D-540):** geometry text ([MS-ODRAW] §2.3.22) is on when the Geometry Text Boolean Properties
  (0x00FF, §2.3.22.10) have fUsefGtext and fGtext set and gtextUNICODE (0x00C0) is stored. As in every boolean
  property set, the first-listed field is the most significant bit: fUsefGtext is bit 30, fGtext bit 14, and gtextFBold
  bit 5 (the Fill Style set's fUsefFilled at bit 20 and fFilled at bit 4 follow the same rule).
  - **Text:** kept exactly, one paragraph per line (CR LF, CR or LF).
  - **Typeface and size:** gtextFont (0x00C5); gtextSize (0x00C3, FixedPoint points, default 36).
  - **Alignment:** gtextAlign (0x00C2, §2.3.22.3; default centre). Left, centre and right map directly; stretch,
    letter-justify and word-justify are `Justify`.
  - **Styles:** bold, italic, underline, strikethrough, small caps and shadow apply where their fUse bit is set.
  - **Paint:** the shape's fill and line paint the letters (`TextFont.Fill`, `TextFont.Outline`). The shape itself
    has no fill and no line.
  - **Text box:** no insets, anchored in the middle, no wrapping; vertical when gtextFVertical is set.
  - **Warp:** type 136 (msosptTextPlainText) carries the `textPlain` warp, as a .pptx WordArt does. Shaping,
    stretching and letter spacing are not applied; a `text-effect` warning says so once per slide.
  - **The shape's own text box (r3):** when the shape also has one, its paragraphs follow the WordArt lines in the
    same `Text`, with their own formatting, and a warning says so. Before r3 that text was dropped silently.
- **Embedded objects (1.2.0, D-540):** an embedded object (fOleShape) with a stored picture (`pib`) is a
  `PictureShape` of that picture, and one without is an `UnsupportedShape` (`EmbeddedObject`). Both are reported
  (`unsupported-shape`). A placeholder that holds an embedded object or a picture is drawn even without text; only
  a placeholder with neither and no text counts as empty.
- **Text:** `TextCharsAtom` (UTF-16) and `TextBytesAtom` (each byte is the code point, U+0000 to U+00FF, MS-PPT
  §2.9.68); `StyleTextPropAtom` paragraph and character runs over the master's `TextMasterStyleAtom` levels; fonts by
  index from the font collection (index 0 when a run names none); hyperlinks from `InteractiveInfo` and
  `TxInteractiveInfoAtom`; fields from the MCA field atoms. Notes come from the notes slides.
- **Colours:** RGB values and scheme indices (MS-PPT §2.12.2 `ColorIndexStruct`, MS-ODRAW §2.2.2
  `OfficeArtCOLORREF`); scheme colours are reported with `SchemeName` set from the slide's or master's
  `ColorSchemeAtom`. A system index of 0x00F0 to 0x00F7 names another colour of the same shape (fill, line,
  shadow, the two background colours, or fill-or-line), with each property's default from MS-ODRAW §2.3.7, §2.3.8
  and §2.3.13 when the shape does not set it; the modifications of §2.2.2 are applied channel by channel on 0-255
  values and recorded as `ppt-*` transforms (`ppt-darken`, `ppt-lighten`, `ppt-add`, `ppt-subtract`,
  `ppt-reverse-subtract`, `ppt-threshold`, `ppt-invert`, `ppt-invert-high-bit`, `ppt-gray`), with the stored value
  kept. Choices the specification leaves open, to be checked against real decks:
  - darken scales each channel by p/255 and lighten moves it towards 255 by the same factor, rounding half away from
    zero;
  - grey conversion uses the Rec. 601 luma weights (0.299, 0.587, 0.114), which MS-ODRAW does not name;
  - **a system index below 0x00F0** is a colour of the viewer's operating-system theme (GetSysColor), which the file
    does not store: it is shown as black with an `UnresolvedReference` warning and its stored value kept
    (build-notes point 11, pending Arun's choice); 0x00F4 (the editor's last-used colour) and palette indices are
    treated the same way.
- **Comments** (MS-PPT §2.5.24 to §2.5.29): the slide's `"___PPT10"` programmable tag holds `Comment10Container`
  records; author, text and initials are kept exactly as stored, the time is the `SYSTEMTIME` of MS-DTYP §2.3.13
  (UTC; an invalid date gives no time), and the position is the label's anchor in master units.
- **Automatic numbering** (MS-PPT §2.9.65 to §2.9.68): a shape's own `"___PPT9"` tag, or for placeholder text the
  document's `"___PPT9"` tag (`OutlineTextProps9Container`, §2.9.60 to §2.9.62), gives `StyleTextProp9Atom` items;
  consecutive character runs with the same `fontStyle.pp9rt` take the next item whose index modulo 16 is that
  value. A bulleted paragraph whose item says it is numbered gets an `AutoNumber` bullet in the stored scheme
  (`TextAutoNumberSchemeEnum` mapped to the ECMA-376 scheme names) from the stored start, and is numbered by the same
  counter as `.pptx`. Placeholder text takes what its items do not say from the master's `TextMasterStyle9Atom`
  for its text type and level, and that from the document's (§2.9.37). Choices the specification leaves open: with no stored scheme, `arabicPeriod` from 1; a
  paragraph without a bullet is not numbered. An item that cannot be measured (smart tags, which §2.9.68 forbids
  there) ends the list.
- **Properties:** `\u0005SummaryInformation` (MS-OLEPS), with code-page strings decoded through the code page the
  property set declares.
- **Pictures** ([MS-PPT] §2.1.3, MS-ODRAW §2.2.20 to §2.2.32), through the shared OfficeArt BLIP reader: a picture
  shape's `pib` and a picture or texture fill's `fillBlip` name a 1-based entry of the BStore container in the
  document's drawing group; the entry embeds its BLIP or points into the Pictures stream. A picture bullet's
  `bulletBlipRef` (§2.2.1) names a zero-based entry of the document's `BlipCollection9Container` (§2.9.72). The bytes
  given to the app:
  - PNG, JPEG (RGB or CMYK), TIFF: exactly as stored;
  - EMF, WMF, PICT: the metafile, inflated when the BLIP stores it compressed (the compression belongs to the BLIP
    container, not to the picture), checked against the size the metafile header declares;
  - DIB: a BMP file, the 14-byte `BITMAPFILEHEADER` written in front of the stored bytes, which are unchanged.

  An entry that does not exist, is empty or is damaged keeps the shape without its image (a `MissingPart` or
  `DamagedContent` warning); a missing picture bullet keeps the bullet character. A paragraph that is both numbered and
  has a picture bullet shows the number (build-notes point 17).
- **Password-protected files** ([MS-PPT] §2.3.7, [MS-OFFCRYPTO] §2.3.5 RC4 CryptoAPI, through the shared decryptor):
  the UserEditAtom's `encryptSessionPersistIdRef` names the `CryptSession10Container`, whose data is the
  EncryptionHeader (in the clear); every other persist object is decrypted with the key for block = its persist id,
  over 8 + recLen bytes from its offset; in the Pictures stream every field of every BLIP or FBSE record is decrypted
  with a fresh block-0 key. The Current User header token 0xF3D1C4DF alone does not make a file encrypted (§2.3.2 says
  SHOULD). Overlapping persist objects in an encrypted file are refused. Document properties: with `fDocProps` set
  they are in the clear and read; without it they are in the `EncryptedSummary` stream, which is **not read** (a
  `ContentNotDrawn` warning; build-notes point 15), and a plain `SummaryInformation` stream in such a file is ignored,
  because §2.3.7 says it must not exist.
- **Picture adjustments** ([MS-ODRAW] §2.3.23): `pictureTransparent` (0x0107), `pictureContrast` (0x0108),
  `pictureBrightness` (0x0109) and the greyscale and black-and-white bits of the Blip Boolean Properties (0x013F)
  are carried in `Adjustments` as `ppt:<name>` with the stored value.
- **Fills:** a fill of type 9 (`msofillBackground`, [MS-ODRAW] §2.4.11) is the slide's background fill (the master's
  for master shapes); before 1.1.0 it was drawn as a gradient. A pattern fill keeps its stored bitmap in
  `PatternFill.Image`.
- **Document-level programmable tags** (`"___PPT9"`, `"___PPT10"`): [MS-PPT] §2.4.4 and §3.6.1 place the
  DocProgTagsContainer inside the DocInfoListContainer (RT_List, 0x07D0); that is looked at first. A ProgTags record
  directly under the DocumentContainer is still read when the DocInfoList has no tag of that name (1.1.0 rev2;
  1.0.0 looked only there). The FontCollection10Container's font names do not join the font list: run font indexes
  refer to the Environment's collection.
- **Text:** the character style's shadow and emboss bits ([MS-PPT] §2.9.16) are `TextFont.Shadow` and `Emboss`.
  CFStyle has no outline bit, so an outline font cannot come from a `.ppt` run.
- **Reported:** shape shadows (Shadow Style Boolean Properties, 0x023F); transitions (a SlideShowSlideInfoAtom,
  [MS-PPT] §2.6.6, other than a plain cut, or an automatic timing) and animations (an AnimationInfo container in a
  shape, or a slide's RoundTripAnimationAtom); a record a shape group cannot hold ([MS-ODRAW] §2.2.16, §2.2.17).
  Until 1.2.0, custom shows, embedded fonts and the DocumentSummaryInformation properties were reported here too. From
  1.2.0 they are in the model (see the 1.2.0 section above). Only a font blob the model cannot place is still reported:
  one that comes before any FontEntityAtom, or one whose recInstance is above 3.
- **Linked pictures** (`pibName` with a file or URL flag) are reported in `ExternalReferences` as `LinkedImage`, with
  `SlideImage.LinkedTarget` set; a stored copy, when there is one, is shown.
- **Not read:** the encrypted summary stream (above), reported.

# Chuvadi.Slides: format notes

How each format is mapped onto the one model, where the specifications leave a choice and which choice was made, and
what 1.0.0 does not read yet. Section numbers refer to the sources in `cleanroom/SOURCES.md`.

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
  own `presetShapeDefinitions.xml` (5th edition; 186 presets). `upArrow` is not in that file, so an `upArrow` shape
  falls back to its bounding rectangle with a `GeometryFallback` warning. So does any other name with no definition,
  or a formula that cannot be evaluated.
- **Text warps** (`.pptx` `a:prstTxWarp`, ECMA-376 Part 1 §20.1.9.19): the nearest body properties that have one give `TextBodyProperties.Warp`
  as stored. Adjust values are kept when they are stored as plain values (`val N`), as for shape adjust values. The
  warp outlines (`presetTextWarpDefinitions.xml`) are not used in 1.0.0: text is laid out flat, with a
  `ContentNotDrawn` warning for any warp other than `textNoShape`.

## Colour arithmetic (ECMA-376 Part 1 §20.1.2.3)

The standard names the transforms but not all of the arithmetic. 1.0.0 does this, to be checked against decks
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

## PresentationML (.pptx)

- **Inheritance:** slide → layout → master → theme, with the master's colour map (`clrMap`) and any
  `clrMapOvr` applied before scheme colours resolve. Text properties are merged level by level: master text styles
  (title, body, other), then the master placeholder, the layout placeholder, the shape's list style, the paragraph
  and the run.
- **`p:style`** references (`lnRef`, `fillRef`, `fontRef`) are resolved against the theme's format scheme, with
  `phClr` taken from the reference's own colour. Effects (`effectRef`, shadows, glows, 3-D) are not in the 1.0.0
  model.
- **Markup compatibility** (ECMA-376 Part 3): an `mc:Choice` is taken only when every namespace it requires is
  understood (PresentationML, DrawingML and relationships); otherwise `mc:Fallback`.
- **Strict** (ISO/IEC 29500 Strict, `purl.oclc.org` namespaces) is read by the same code: names are matched by
  local name within the known Transitional and Strict namespaces.
- **Text escapes (build-notes point 1, pending Arun's OK).** `a:t` is `xsd:string`, not `ST_Xstring`, so the
  `_xHHHH_` escape of §22.9.2.19 does not apply to it and a literal `_x000B_` is kept as seven characters.
- **Tables:** the table style from `tableStyles.xml` is resolved into each cell's fill and borders, honouring the first/last row and column and banding options.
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
- **Not yet read (build-notes point 6):**
  - picture cropping (`fo:clip`), which needs the picture's pixel size;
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
  (42 MSOSPT types are mapped, each to a preset in the table; other types, and type 68 → `upArrow`, which the
  standard's file lacks, draw as their bounding box with a warning), the first adjust value scaled from 21,600 to
  100,000, fills (solid, pattern, gradient, picture and texture), lines (dash, ends, cap, join), rotation and flips, names and alternative
  text. Tables are the groups tagged with property `0x03A0`.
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
- **Not yet read:** pictures referenced by an external file name (`pibName`, a linked picture), which are reported in
  no place yet; the encrypted summary stream (above).

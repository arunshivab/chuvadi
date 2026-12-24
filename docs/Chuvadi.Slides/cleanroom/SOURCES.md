# Chuvadi.Slides and Chuvadi.Slides.Legacy: clean-room sources

Both packages were written from the published specifications below and nothing else. No other implementation's
source code (open or closed) was read, ported or consulted, and no third-party code is shipped. Test-only tools
(xunit, the .NET SDK) are not shipped.

Where a specification left a choice open, the choice is recorded in `../FORMAT-NOTES.md` together with whether it
still has to be checked against real decks.

## Specifications

| Source | Edition | Used for |
|---|---|---|
| ECMA-376 Part 1, Fundamentals and Markup Language Reference | 5th edition (2016) | PresentationML (§19), DrawingML (§20, §21: colours and transforms, fills, lines, geometry and guides, text, tables and table styles, themes), shared types (§22) |
| ECMA-376 Part 1, annex: `presetShapeDefinitions.xml` | 5th edition (December 2016) | The preset outlines, generated into `PresetShapes.g.cs` by `tools/Chuvadi.Slides.PresetGen` (D-427), from the file pinned unchanged in that tool's `data/` folder (SHA-256 `2f7c868d…6b939`; `data/SOURCE.md` records the download and its two zips). It gives 186 presets; `upArrow` is missing from the published file (derived since 1.2.0 r3; see below). `presetTextWarpDefinitions.xml` is not used (text warps are reported, not drawn). |
| ECMA-376 Part 1, `dml-main.xsd` (Strict schemas zip) | 5th edition (December 2016) | ST_ShapeType's 187 names, to check the preset file is complete (it lacks only `upArrow`). |
| ECMA-376 Part 2, Open Packaging Conventions | 5th edition | Packages, content types, relationships, part-name equivalence (§6.2.2.3) |
| ECMA-376 Part 3, Markup Compatibility and Extensibility | 5th edition | `mc:AlternateContent`, `Choice` and `Fallback` |
| ISO/IEC 29500 Strict namespaces | 2016 | Strict-conformance packages (`purl.oclc.org`) |
| OASIS OpenDocument 1.3 Part 2, Packages | 1.3 (2021) | The manifest, encrypted-entry detection |
| OASIS OpenDocument 1.3 Part 3, Schema | 1.3 (2021) | Presentations, drawing shapes, enhanced geometry, styles and style chains, text and white space (§6.1.2), tables, lists, master pages and declarations |
| [MS-PPT] PowerPoint (.ppt) Binary File Format | Microsoft Open Specifications, current revision (the record-type values from §2.13.24) | Current User, UserEditAtom chain, persist directories, document, slide, master and notes records, text and style atoms, colour schemes, hyperlinks, fields, tables, programmable tags (`___PPT9`, `___PPT10`), comments, automatic numbering, picture bullets (§2.9.72, §2.9.73), the Pictures stream (§2.1.3), password-protected files (§2.3.7 CryptSession10Container) |
| [MS-ODRAW] Office Drawing Binary File Formats | current revision | OfficeArt containers, shape records, property tables (FOPT), anchors, shape types, `OfficeArtCOLORREF` (§2.2.2) and the colour properties' defaults, the BStore and BLIP records (§2.2.20 to §2.2.32, through the shared OfficeArt reader owned by the Docs chat; their field layout also drives the Pictures-stream decryption), `pib`, `pibName`, `pibFlags`, `fillBlip` and `MSOBLIPFLAGS` (§2.3.23, §2.3.7.14, §2.4.8) |
| D-505 additions (1.1.0), checked page by page | as above | ECMA-376 Part 1 §19.2.1.9 and §19.2.1.10 (embedded fonts) and §20.1.8 (blip effects); ODF graphic properties `draw:luminance`, `draw:contrast`, `draw:gamma`, `draw:red`, `draw:green`, `draw:blue`, `draw:color-mode`, `draw:color-inversion`, `draw:image-opacity`, `fo:text-shadow`, `style:font-relief`, `style:text-outline`, `dr3d:scene`, `draw:floating-frame`, `draw:applet`, `text:note`, `svg:font-face-uri`; [MS-ODRAW] §2.4.11 MSOFILLTYPE, §2.3.23 Blip properties (`pictureTransparent` 0x0107, `pictureContrast` 0x0108, `pictureBrightness` 0x0109, Blip Boolean Properties 0x013F), §2.3.13.23 Shadow Style Boolean Properties, §2.2.16 and §2.2.17 (what a shape group holds); [MS-PPT] §2.9.16 CFStyle, §2.6.6 SlideShowSlideInfoAtom, §2.8.2 AnimationInfoAtom and the RecordType values RT_AnimationInfo 0x1014, RT_RoundTripAnimationAtom12Atom 0x2B0B, RT_FontEmbedDataBlob 0x0FB8, RT_NamedShows 0x0410 (§2.13.24); for 1.1.0 rev2 (D-518): [MS-PPT] §2.9.9 FontCollectionEntry, §2.9.10 FontEntityAtom, §2.9.11 FontCollection10Container, §2.9.12 FontEmbedFlags10Atom, §2.11.5 FontEmbedDataBlob, §2.4.23.6 PP10DocBinaryTagExtension, §2.4.4 and §3.6.1 (DocInfoListContainer holds the document's programmable tags) and RT_List 0x07D0, RT_FontCollection10 0x07D6, RT_FontEmbedFlags10Atom 0x32C8 (§2.13.24); [MS-OSHARED] §2.3.3.2.2 and §2.3.3.2.3 (DocumentSummaryInformation and user-defined properties; PIDDSI values from the Windows property-set documentation) |
| [MS-DTYP] Windows Data Types | current revision | `SYSTEMTIME` (§2.3.13), the time of a `.ppt` comment |
| [MS-OLEPS] Object Linking and Embedding Property Set Data Structures | current revision | `SummaryInformation` |
| [MS-CFB] Compound File Binary File Format | current revision | Through the shared compound-file reader (owned by the Docs chat; see its own sources) |
| [MS-OFFCRYPTO] Office Document Cryptography Structure | current revision | Through the shared decryptors (owned by the Docs chat): Agile encryption, the EncryptionInfo version used to recognise Standard and Extensible encryption, and RC4 CryptoAPI (§2.3.5) for .ppt. §2.3.5.3 and §2.3.5.4 (the encrypted summary stream) were read and are not implemented (FORMAT-NOTES). The test-only encryptor follows §2.3.5.1, §2.3.5.2 and §2.3.5.6 independently of the shared code |
| PNG, JFIF/JPEG, GIF89a, BMP, TIFF 6.0, EMF and WMF headers ([MS-EMF], [MS-WMF]), SVG, ICO, PICT | the format specifications | Picture-type detection from the first bytes only (`ImageSniff`); no picture is decoded |

Specification pages were read on learn.microsoft.com. Search results that pointed at other implementations'
documentation or source were not opened.

## Shared code

`shared/Chuvadi.Internal` is compiled into `Chuvadi.Slides` and was not written by this chat: the compound-file
reader (`Cfb/`), the decryptors (`Crypto/`, `Crypto/Binary/`) and the OfficeArt BLIP reader (`OfficeArt/`) belong to
the Docs chat and carry their own source records. The
Legacy package uses the copy compiled into `Chuvadi.Slides`, so it exists once per app.

The hardened package reading (`PackageReadLimits.cs`, `BoundedZip.cs`, `BoundedXml.cs` and the hardened open of
`OoxmlPackage.cs`) was written by this chat from ECMA-376 Part 2, ODF 1.3 Part 2, XML 1.0 and the zip format's
end-of-central-directory records (PKWARE APPNOTE 6.3.x §4.3.16, §4.3.14), and moved into shared by D-431 so the family
has one right path.

## Test data

Every deck used in tests is built in code by the test builders (`DeckBuilder`, `OdpBuilder`, `PptBuilder`) with
fictional content, except the D-505 probe decks in `tests/*/Probes/D505`: the second independent auditor's, copied
unchanged (each folder's `SOURCE.md` has their hashes). Their `.pptx` and `.odp` files were built by the auditor's
own standard-library script and the four `.ppt` files were written once by LibreOffice 24.2.7.2 as a black box; no
LibreOffice source was read. The `.ppt` embedded in the trim smoke app was written by `PptBuilder` and holds only the text
"Trimmed slide".

**1.1.0 rev3 (D-524).** LibreOffice's extension forms `officeooo:annotation` (`http://openoffice.org/2009/office`) and
`drawooo:display` (`http://openoffice.org/2010/draw`) were taken from the XML of a file LibreOffice 24.2.7.2 wrote from
a fictional deck (`tests/Chuvadi.Slides.Tests/Probes/R3/SOURCE.md`), used as a test tool only; no LibreOffice source
was read. ECMA-376 Part 3 (markup compatibility) as before.

**1.2.0 (D-518 to D-529).** Each of these pages was checked:
- **ECMA-376 Part 1:**
  - §22.3.2.2 CT_Property and §22.4 (the variant types);
  - §19.2.1.6 and §19.2.1.7 (custShow, custShowLst);
  - CT_TextCharacterProperties (uLnTx, uLn, uFillTx, uFill, hlinkMouseOver, rtl; §21.1.2.2.8);
  - CT_TextBodyProperties (upright, vertOverflow, horzOverflow, spcFirstLastPara);
  - `fontAlgn`.
- **ECMA-376 Part 2:** the core properties.
- **[MS-PPTX]:** §2.2.5 and §2.3.1.25 (sectionLst).
- **ODF 1.3 Part 3:**
  - §4.3.2.1 to §4.3.2.18 and §4.3.3 (meta, meta:user-defined);
  - §19.338 meta:value-type;
  - §10.9.3.8 presentation:show;
  - §19.408 presentation:pages;
  - §20.388 and §20.392 (underline colour, width);
  - §20.396.1 style:vertical-align.
- **[MS-OLEPS]:** §2.16 DictionaryEntry, §2.17 Dictionary, §2.18.2 code page, and §2.25.1 (PIDSI 0x07, 0x09, 0x0B,
  0x12).
- **[MS-OSHARED]:** §2.3.3.2.2 and §2.3.3.2.3.
- **[MS-PPT]:**
  - §2.6.2 to §2.6.5 (named shows; RT 0x0411, 0x0412);
  - §2.9.8 to §2.9.12 (font collections, FontEntityAtom fEmbedSubsetted);
  - §2.11.5 FontEmbedDataBlob;
  - §2.9.20 TextPFException.fontAlign.

**Third-party implementations:** they turned up in web search results during this work (POI, Tika, openpyxl,
python-pptx, LibreOffice source and others). They were not opened or used. The TextFontAlignmentEnum's value names
were not found in [MS-PPT], so `.ppt` font alignment is carried as the stored number.

**1.2.0, D-540 (Layout's visual round on real decks).** Each of these pages was checked:
- **[MS-ODRAW]:**
  - §2.4.24 MSOSPT (values 0x3D to 0x3F, 0x44 and 0x88);
  - §2.3.18.5 rotation;
  - §2.3.22 Geometry Text, with §2.3.22.1 to §2.3.22.7 (gtextUNICODE, gtextAlign and its values with default
    msoalignTextCenter, gtextSize with default 0x00240000, gtextFont);
  - §2.3.22.10 Geometry Text Boolean Properties (opid 0x00FF; field order);
  - §2.3.7.43 Fill Style Boolean Properties (field order and widths, used to confirm that the first-listed field is the
    most significant bit).
- **[MS-PPT]:** §2.7.1 OfficeArtClientAnchor and §3.8.1 Shape Anchor. Neither states how a turned shape's anchor is
  stored, and nor does §2.3.18.5.
- **ODF 1.3 Part 3:**
  - §10.2.2 and §10.2.3 (draw:layer-set, draw:layer);
  - §19.132 draw:display, with its values and default;
  - §19.189 draw:layer;
  - §17.19 and §17.20 (list-level properties, label alignment);
  - §20.431 to §20.433 and §20.435 (list position and space mode, min-label-distance, min-label-width, space-before).

**Black-box evidence.** Three rules have no specification text and were taken from what the real decks Arun supplied
show:
- the anchor of a turned shape;
- the meaning of a legacy callout's adjust values;
- the bit order of Geometry Text, which is also confirmed against the Fill Style page above.

The decks were read only in a scratch folder outside the repository, with a record walker written from the record
headers. LibreOffice 24 was used only as a renderer, to look at a slide, never as a source. The tests use fictional
data that copies only the record layout.

**Third-party material.** These turned up in search results and were not opened or used:
- KDE calligra libmso source listings (shapes.cpp, msodraw.h) and a KDE commit digest;
- LibreOffice and Apache OpenOffice bug trackers and mailing lists;
- LibreOffice source files on sources.debian.org (layerimp.cxx, drawing.mod);
- odfpy;
- Syncfusion DocIO API pages;
- a third-party mirror of the old Escher documentation.

**upArrow (1.2.0 r3, D-574, D-585).** Arun approved downloading earlier editions from Ecma International, the
publisher. Both lack upArrow:

| Archive | Size | SHA-256 |
|---|---|---|
| `ECMA-376_3rd_edition_june_2011.zip` | 53,095,988 bytes | `e631ec2fd51ca3a435c0515aa32863ac7720b38d60a9629f0900891090a81246` |
| `ECMA-376_1st_edition_december_2006.zip` | 64,887,155 bytes | `c8b695305ef2d6acf277af04e4eeac8453ff4c7b4f70a33fb28f6465001458f7` |

- **Same file in both:** each archive's `OfficeOpenXML-DrawingMLGeometries.zip` holds the same
  `presetShapeDefinitions.xml` (559,367 bytes, SHA-256
  `188fffc3d3c526c8b48bc88c087ffebe6495a93a3944727b6af6d51a6194ad7f`).
- **The defect:** that file lists `upDownArrow` twice, as byte-identical copies, and has no `upArrow`. So does the
  pinned 5th edition.
- **Derived, not read:** `upArrow` is therefore derived from the pinned 5th edition's `downArrow`, turned upside down
  (`PresetShapes.UpArrowDerived`). The derivation:
  - each y-coordinate is mirrored: `t` and `b` swap, `b - dy1` becomes `t + dy1`, and `y1 + dy2` becomes `y1 - dy2`;
  - the text rectangle is mirrored the same way;
  - the guides and adjust defaults are downArrow's, unchanged;
  - r4: the corners are visited in reverse order, so the outline winds the same way round as downArrow's.
- **Test:** `R3SlidesTests` checks the mirror point by point.
- **Kept out of the repo:** nothing from the downloaded editions is committed. The archives stay in the author's
  scratch folder.
- **Superseded:** if a later pinned edition defines `upArrow`, the generated entry is used instead.

**1.2.0 r2, D-560:**
- **.pptx table background:** ECMA-376 Part 1, the table style's `a:tblBg` (CT_TableBackground: fill properties or a
  fill reference, and an effect).
- **.odp table background:** the frame fill, read with the same graphic-style chain as every other frame, ODF 1.3
  Part 3 as already listed.

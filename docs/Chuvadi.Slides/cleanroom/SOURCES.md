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
| ECMA-376 Part 1, annex: `presetShapeDefinitions.xml` | 5th edition (December 2016) | The preset outlines, generated into `PresetShapes.g.cs` by `tools/Chuvadi.Slides.PresetGen` (D-427), from the file pinned unchanged in that tool's `data/` folder (SHA-256 `2f7c868d…6b939`; `data/SOURCE.md` records the download and its two zips). It gives 186 presets; `upArrow` is missing from the published file. `presetTextWarpDefinitions.xml` is not used (text warps are reported, not drawn, in 1.0.0). |
| ECMA-376 Part 1, `dml-main.xsd` (Strict schemas zip) | 5th edition (December 2016) | ST_ShapeType's 187 names, to check the preset file is complete (it lacks only `upArrow`). |
| ECMA-376 Part 2, Open Packaging Conventions | 5th edition | Packages, content types, relationships, part-name equivalence (§6.2.2.3) |
| ECMA-376 Part 3, Markup Compatibility and Extensibility | 5th edition | `mc:AlternateContent`, `Choice` and `Fallback` |
| ISO/IEC 29500 Strict namespaces | 2016 | Strict-conformance packages (`purl.oclc.org`) |
| OASIS OpenDocument 1.3 Part 2, Packages | 1.3 (2021) | The manifest, encrypted-entry detection |
| OASIS OpenDocument 1.3 Part 3, Schema | 1.3 (2021) | Presentations, drawing shapes, enhanced geometry, styles and style chains, text and white space (§6.1.2), tables, lists, master pages and declarations |
| [MS-PPT] PowerPoint (.ppt) Binary File Format | Microsoft Open Specifications, current revision (the record-type values from §2.13.24) | Current User, UserEditAtom chain, persist directories, document, slide, master and notes records, text and style atoms, colour schemes, hyperlinks, fields, tables, programmable tags (`___PPT9`, `___PPT10`), comments, automatic numbering, picture bullets (§2.9.72, §2.9.73), the Pictures stream (§2.1.3), password-protected files (§2.3.7 CryptSession10Container) |
| [MS-ODRAW] Office Drawing Binary File Formats | current revision | OfficeArt containers, shape records, property tables (FOPT), anchors, shape types, `OfficeArtCOLORREF` (§2.2.2) and the colour properties' defaults, the BStore and BLIP records (§2.2.20 to §2.2.32, through the shared OfficeArt reader owned by the Docs chat; their field layout also drives the Pictures-stream decryption), `pib`, `pibName`, `pibFlags`, `fillBlip` and `MSOBLIPFLAGS` (§2.3.23, §2.3.7.14, §2.4.8) |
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
fictional content. The `.ppt` embedded in the trim smoke app was written by `PptBuilder` and holds only the text
"Trimmed slide".

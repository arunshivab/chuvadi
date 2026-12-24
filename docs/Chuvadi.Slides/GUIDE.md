# Chuvadi.Slides: guide

Chuvadi.Slides reads presentations into one read-only slide model, so that an app can show, search or print them.
It is built for files from outside your own system: every resource limit is on by default, nothing is fetched from
the network, nothing is written to disk, and macros, ActiveX controls and embedded objects are reported but never
run or opened.

| Package | Reads | Use it when |
|---|---|---|
| `Chuvadi.Slides` | `.pptx`, `.pptm`, `.ppsx`, `.potx` (ECMA-376 PresentationML, Transitional and Strict), `.odp`, `.otp` (ODF 1.3), and password-protected `.pptx` (Agile encryption) | You need the current formats only. |
| `Chuvadi.Slides.Legacy` | everything above, plus `.ppt`, `.pps`, `.pot` (PowerPoint 97-2003 binary), password-protected ones included | You also need the old binary format. It is a separate, opt-in package so that apps that do not need the binary reader do not ship it. |

Both packages are pure .NET (BCL only), trimmable and NativeAOT-compatible, and ship together at one version.
`Chuvadi.Slides.Legacy` depends on exactly the same version of `Chuvadi.Slides`.

## Opening a file

```csharp
using Chuvadi.Slides;

using Presentation deck = Presentation.Load(File.OpenRead("talk.pptx"));
Console.WriteLine($"{deck.Format}, {deck.Slides.Count} slides, {deck.Size.Width} x {deck.Size.Height} EMU");
```

To read `.ppt` too, call `LegacySlides.Load` from `Chuvadi.Slides.Legacy`. It sniffs the bytes and reads any of the
three families, so one call opens them all:

```csharp
using Chuvadi.Slides;
using Chuvadi.Slides.Legacy;

using Presentation deck = LegacySlides.Load(File.OpenRead(path));
```

`Presentation.Load` given a `.ppt` throws `SlidesUnsupportedException` with a message that names the Legacy package.

The overloads are the same on both entry points:

| Overload | Notes |
|---|---|
| `Load(Stream source, SlidesReadOptions? options = null, CancellationToken ct = default)` | The stream is read to its end (at most `MaxInputBytes`) and is not closed. |
| `Load(Stream source, string? password, SlidesReadOptions? options = null, CancellationToken ct = default)` | For a password-protected file (.pptx; and .ppt through `LegacySlides.Load`). A null password is the same as the overload above. |
| `Load(string path, string? password = null, SlidesReadOptions? options = null, CancellationToken ct = default)` | Opens the file read-only, reads it into memory, and closes it before returning. |

The whole file is held in memory; nothing is written to disk. `Presentation` is `IDisposable`: dispose it when
you are done, because pictures are read from the package on demand (`SlideImage.ReadAllBytes`, `OpenRead`).

`Presentation.Sniff(ReadOnlySpan<byte>)` tells you the format from the first bytes without loading anything.
It returns `Pptx`, `Odp`, `Ppt`, `EncryptedPackage` (a password-protected OOXML file) or `Unknown`.

## Password-protected files

```csharp
try
{
    using Presentation deck = Presentation.Load(stream, password: null);
}
catch (SlidesPasswordRequiredException ex) when (!ex.WrongPassword)
{
    // Ask the user for the password, then call Load(stream, password) again.
}
```

`SlidesPasswordRequiredException.WrongPassword` is false when no password was given and true when the one given
is not correct. The password is used exactly as given (no trimming or case change); passwords are at most 255
characters, as [MS-OFFCRYPTO] allows. `Presentation.WasEncrypted` tells you afterwards that the file was protected.

| Encryption | 1.0.0 and later |
|---|---|
| `.pptx` with Agile encryption (the default of every current editor, and Office 2010's AES-128 with SHA-1) | Read: AES-128, -192 or -256 (CBC or CFB) with SHA-1, SHA-256, SHA-384, SHA-512 or MD5. Other algorithms, Standard encryption and certificate-only keys are `SlidesUnsupportedException`. The key-derivation spin count is capped by `MaxSpinCount`. |
| `.pptx` with the older Standard or Extensible encryption | Refused with `SlidesUnsupportedException`. |
| `.odp` with ODF encryption | Refused with `SlidesUnsupportedException`. |
| `.ppt` with RC4 CryptoAPI encryption (the only one [MS-PPT] defines), with `LegacySlides.Load` | Read, pictures included. The document properties are read only when the file keeps them in the clear (see FORMAT-NOTES.md). |
| `.ppt` with any other encryption | Refused with `SlidesUnsupportedException`. |

## The model

```
Presentation
  Format, WasEncrypted, Size (EMU), FirstSlideNumber, Properties, ActiveContent, Warnings, EmbeddedFonts
  Sections[], CustomShows[]   (1.2.0)
  Slides[]
    Index (0-based), Number (as shown), Hidden, Name, LayoutName, PartName
    Background (SlideFill?)
    Shapes[]  (in drawing order, back to front)
    Notes (TextBody?)
    Comments[]
```

All positions and sizes are in EMU (English Metric Units: 914,400 per inch, 12,700 per point). `Emu` has the
constants and `Emu.ToPoints`. `Slide.Shapes` is the final, flattened drawing list: shapes the slide inherits from
its layout and master (logos, footers, background art) come first, with `SlideShape.Origin` saying where each one
came from (`Slide`, `Layout`, `Master`). Inherited placeholders that are empty are not included, which is what an
editor shows.

Every shape has `Id`, `Name`, `AltText`, `Title`, `Hidden`, `Bounds`, `Rotation` (degrees, clockwise),
`FlipHorizontal`, `FlipVertical`, `Origin`, `Placeholder` (type and index, when it is one) and `Hyperlink`.
`StoredBounds` (1.2.0) is the box exactly as stored when the reader had to derive `Bounds` from it, and null
otherwise. Today that happens only for a `.ppt` shape turned by about a quarter turn (FORMAT-NOTES).
The kinds are:

| Class | What it holds |
|---|---|
| `AutoShape` | A geometric shape or text box: `Geometry` (preset name, adjust values, and the evaluated outline as `Paths` of move, line, cubic and close commands in shape coordinates), `Fill`, `Line`, `Text`, `IsTextBox`. |
| `PictureShape` | `Image`, `Crop`, `Geometry` (the clip outline), `Background`, `Line`, `AlphaPercent`, `Adjustments` (washout, greyscale, a transparent colour and the like, as stored; see below). |
| `ConnectorShape` | `Geometry` and `Line`. |
| `GroupShape` | `Children`, already placed in slide coordinates. |
| `TableShape` | `Table`: column widths, rows, cells (`Text`, `Fill`, `Borders`, `RowSpan`, `ColumnSpan`, `IsCovered`), and the table style's name and options. Cell fills and borders already include the table style. `Background` (1.2.0) is the fill behind the whole table: draw it first, then the cells. |
| `UnsupportedShape` | A chart, a SmartArt diagram with no stored drawing, an embedded object, audio or video, ink, or a 3-D model: `Kind`, `Description`, and `Preview` (the picture the file stores for it, when there is one). It is never opened or run. |

Fills are `NoFill`, `SolidFill`, `GradientFill` (linear, radial, rectangular or path; stops, angle and focus),
`PictureFill` (stretched or tiled, with `Adjustments` as for pictures) and `PatternFill` (with `Image`, the pattern's
own bitmap, for a `.ppt` pattern). Colours are resolved to RGBA through the theme and colour map,
and `SlideColor` also keeps where the colour came from (`Source`, `SchemeName`, the stored value and the transforms
applied), so a renderer that wants to re-theme can.

Text is `TextBody` → `TextParagraph` (alignment, indents, spacing, bullet, level, tab stops, direction, and from 1.2.0
`FontAlignment`) → `TextRun` (text, field or line break, with its fully resolved `TextFont`: typeface, size, bold,
italic, underline, strike, caps, baseline, colour, highlight, language, hyperlink, and `Outline`, `Shadow` and
`Emboss`).

**Text details (1.2.0).** Each is null when the file does not state it, and kept as stored:
- `TextFont.UnderlineLine` and `UnderlineFill`: the underline's own line and colour. Null means it follows the text.
- `TextFont.RightToLeft`: a run's right-to-left override.
- `TextRun.HoverHyperlink`: the link for the pointer resting on the run. It is never opened, like every link.
- `TextBodyProperties.Upright`, `VerticalOverflow`, `HorizontalOverflow` and `SpaceFirstLastParagraph`.
- `TextParagraph.FontAlignment`: how letters of different sizes line up. Each format keeps its own values:
  - `.pptx`: "auto", "t", "ctr", "base", "b";
  - `.odp`: "top", "middle", "bottom", "auto", "baseline";
  - `.ppt`: the stored number.

**Outline-only text.** A run whose `Fill` is `NoFill` and whose `Outline` is set is "hollow" text: stroke the
letters with the outline, or nothing shows. `Shadow` and `Emboss` say the file asks for them; their details are not
in the model.

**Picture adjustments.** `PictureShape.Adjustments` (and `PictureFill.Adjustments`) list what the file asks a
renderer to do to the picture, in order and as stored: `PictureAdjustment` has `Name`, `Values` (the stored strings)
and `Colors`. A washed-out watermark, for example, is `.pptx` `lum` with `bright` 70000 and `contrast` -70000, `.ppt`
`ppt:pictureBrightness` and `ppt:pictureContrast`, or `.odp` `odf:luminance` and `odf:contrast`. Draw the picture
without them only if you accept showing it differently from its author (a washout over text then hides the text).

**Embedded fonts.** `Presentation.EmbeddedFonts` lists the fonts a file stores.
- **Members:** `Typeface`, `Style`, `ContentType` as declared, `Length`, `PartName`, `IsSubset` (1.2.0),
  `ReadAllBytes()` and `OpenRead()`.
- **Reading:** bytes are read only on request, bounded by `MaxImageBytes`.
- **.ppt (1.2.0):** fonts come from both font collections. `PartName` is "PowerPoint Document", the stream that holds
  them. `ContentType` is null because the file declares none; [MS-PPT] says the data is Embedded OpenType.
- **`IsSubset`:** says whether only the characters used are embedded. Only `.ppt` states it.
- **Safety:** the bytes are untrusted input for whatever font reader you pass them to.

Run text is exactly what the file stores: spaces,
tabs and characters are never trimmed, collapsed or changed, except where a format itself defines white-space
processing (ODF, see FORMAT-NOTES.md).

A `.pptx` text warp (text on an arch, a wave and so on) is reported in `TextBodyProperties.Warp` (`TextWarp`: the
preset name and adjust values as stored) and is not applied: the text is laid out flat, and a `ContentNotDrawn`
warning says so. `"textNoShape"`, the standard's "no warp", gets no warning.

A `.ppt` WordArt shape (1.2.0) is an `AutoShape` whose `Text` holds the WordArt's text. The shape's fill and line
are on the letters (`TextFont.Fill` and `TextFont.Outline`), and the shape itself has no fill or line. A plain one
carries the `"textPlain"` warp. As with `.pptx`, the text is laid out flat and a warning says so.

Pictures are `SlideImage`: `Type` (from the bytes, not the file name: PNG, JPEG, GIF, BMP, TIFF, EMF, WMF, SVG,
ICO, PICT or Unknown), `Length`, `HasData`, `IsMetafile`, `LinkedTarget` (for a linked picture, which is never fetched),
`ReadAllBytes()` and `OpenRead()`, each also with a `CancellationToken`. EMF and WMF bytes are kept exactly; whether to
draw them is the renderer's choice.

## Extracting text

```csharp
string text = deck.ExtractText(new TextExtractOptions { IncludeNotes = true, SlideHeadings = false });
```

| Option | Default | Effect |
|---|---|---|
| `IncludeHiddenSlides` | true | Include slides marked hidden (the file's content, whatever the slide show shows). |
| `IncludeHiddenShapes` | false | Include shapes marked hidden. |
| `IncludeMasterAndLayoutShapes` | false | Include text inherited from layouts and masters (footers, dates, slide numbers). |
| `IncludeNotes` | false | Add each slide's speaker notes after its text. |
| `IncludeComments` | false | Add each slide's comments. |
| `SlideHeadings` | true | Start each slide with a line `Slide N`. |
| `IncludeAltText` | false | Before each shape's text, add its title, alternative text and stored description (a chart's title, an object's program id) as lines `Title: `, `Alt text: ` and `Description: `. These are the only searchable text of pictures, charts and objects. |

Shapes are visited in drawing order, groups depth first, and table cells row by row: cells separated by a tab, and a
paragraph break inside a cell written as `\v`, so a cell's text is never changed.

**What the text leaves out.** `ExtractTextDetailed` returns the same text as `ExtractText` (`Text`), and `Omitted`: one
`TextOmission` (slide index, `Kind`, shape id and name, detail) for each thing not in it, so nothing is left out
silently. The kinds are the content the options exclude (`HiddenSlide`, `HiddenShape` with text,
`MasterOrLayoutShape` with text, `Notes`, `Comments`, `AltText`) and `UnsupportedShape`: a chart, SmartArt diagram,
embedded object or medium whose content has no text form here, whatever the options (its `Detail` is the
`UnsupportedKind`).

```csharp
TextExtractResult r = deck.ExtractTextDetailed();
foreach (TextOmission o in r.Omitted) Console.WriteLine($"slide {o.SlideIndex + 1}: {o.Kind} {o.ShapeName}");
```

## Document properties, sections and custom shows (1.2.0)

**`Presentation.Properties`** has the title, subject and other 1.0.0 fields, plus:
- `Category`, `ContentStatus`, `Identifier`, `Version`, `Language`, `LastPrinted`, `Revision`;
- `Company`, `Manager`, `HyperlinkBase`, `Application`, `Template`;
- `Custom`: the user-defined properties.

Every value is exactly as stored, and null when the format or file has none. ODF, for example, has no company.

**Each `CustomProperty`** has:
- `Name`: null when a `.pptx` gives none;
- `Type`: Text, Integer, Real, Boolean, DateTime, Duration, Binary, or Other;
- `Value`: typed. A date or time with a zone is a `DateTimeOffset`; one without is a `DateTime` of unspecified kind,
  never assumed to be UTC.
- `StoredType`: the type as the file names it, such as "lpwstr", "float" or "VT_I4";
- `StoredText`: the value's text as stored. It is null for `.ppt`, which stores binary.
- `LinkTarget` (`.pptx`).

Duplicate names are kept in file order. A value that cannot be read has a null `Value`, keeps its `StoredText`, and
is reported.

```csharp
foreach (CustomProperty c in deck.Properties.Custom)
    Console.WriteLine($"{c.Name} ({c.StoredType}) = {c.StoredText ?? c.Value}");
```

**`Presentation.Sections` and `CustomShows`:**
- Each `SlideSection` and `CustomShow` has `Name`, `Id` as stored, and `SlideIndexes`: `Slide.Index` values in
  stored order.
- A custom show may list a slide more than once.
- A reference to a slide that does not exist is reported and left out of the list.
- Only `.pptx` has sections, so the list is empty for `.odp` and `.ppt`.

## Limits and trusted input

`SlidesReadOptions` holds every limit. The defaults are for untrusted files and are listed, with what each one
guards, in SECURITY-MODEL.md. Each limit is nullable: `null` means no limit for that one check.

```csharp
var options = new SlidesReadOptions { MaxSlides = 500, MaxInputBytes = 20L << 20 };
using Presentation deck = Presentation.Load(stream, options);
```

For files you created yourself or otherwise trust, `SlidesReadOptions.ForTrustedInput()` returns higher limits.
It is the only way to relax them all at once, so that trusting a file is always an explicit choice in your code.

When a limit is hit, `Load` throws `SlidesSecurityLimitException` with `Limit` (which one), `Actual`, `Allowed` and
`PartName`. Nothing is returned half-read.

The exception is the three metadata lists (1.2.0): `MaxCustomProperties`, `MaxCustomShows` and `MaxSections`
(1,000 each; 100,000 with `ForTrustedInput()`). Over a limit they keep the first items and report the rest, because
the slides themselves are complete.

## Errors and warnings

Every exception the library throws is a `SlidesFormatException` (with `Format` and `PartName`), or one of its
subclasses:

| Exception | When |
|---|---|
| `SlidesFormatException` | The file is not a presentation, or it is damaged beyond reading. |
| `SlidesSecurityLimitException` | A limit was exceeded. |
| `SlidesPasswordRequiredException` | A password is needed or is wrong. |
| `SlidesUnsupportedException` | A real file in a form this version does not read (older encryption, `.ppt` without the Legacy package). |

`OperationCanceledException` is thrown, unwrapped, when the cancellation token fires. Any other exception from a
hostile file would be a bug: please report it with the file.

Damage that can be read around becomes a `SlidesWarning` in `Presentation.Warnings` (`Code`, `Message`,
`SlideIndex`, `PartName`) instead of an exception: a missing part, a damaged slide (kept as an empty slide so
numbering stays right), content that is not drawn, an unknown table style, a geometry that fell back to a
rectangle, a reference that does not resolve, a property skipped as invalid.

**Nothing in the file is dropped silently** (since 1.1.0, D-505). Whatever a reader sees but the model does not
carry is reported: `ContentNotDrawn` for content (shape effects and 3-D, animations, transitions, sections, custom
shows, footnotes, artistic picture effects, text properties outside `TextFont`, document properties outside
`PresentationProperties`), and `DamagedContent` for a value outside its range that is used clamped, or an element
the format does not define in that place. Such warnings carry `SlidesWarning.Feature`, a stable key from
`SlidesWarningFeatures` ("shape-effect", "3d", "picture-adjustment", "out-of-range"...), so a renderer can act on
them without reading the message. Each feature is reported once per slide and part, not once per shape, and
deck-level features once per load.

Two kinds of stored values are deliberately not reported, because nearly every file has them and they change
nothing a viewer shows: kerning thresholds (`kern`) and the default tab size and line-breaking rules of the
default text styles (`defTabSz`, `eaLnBrk`, `latinLnBrk`, `hangingPunct`).

## Active content and external references

`Presentation.ActiveContent` reports, without running or opening anything: `HasMacros` (a VBA project is present),
`HasActiveXControls`, `EmbeddedObjects` (count) and `ExternalReferences` (every hyperlink, linked picture, linked
object and other external target, with the part it is in). `ActiveContent.Any` is true when there is anything at all.
An app can use this to warn the user before they click a link.

## Threading and cancellation

A loaded `Presentation` is not changed after `Load` returns. Each picture read opens its own view of the package
bytes, so slides and pictures can be read from several threads at once. `Load` and `ExtractText` check the cancellation token throughout, including inside long loops.

# Chuvadi.Print.Pdf.Vector — Changelog

## 0.2.0 (2026-12-31)

Built on Chuvadi.Print **1.0.0**.

- **A job's annotation and form-field switches are honoured (Chuvadi.Print N1).** `PdfVectorPageSource` implements the
  new `IVectorPageSource.SupportsContentOptions` (true) and `Open(document, VectorOpenOptions)`. Annotations and form
  fields are drawn only when both the source's `IncludeAnnotations` / `IncludeFormFields` and the job allow them, so
  the source's properties act as site defaults and a job can only leave more out. Before, `WithAnnotations(false)` on
  a job printed through the Windows queue route printed the comments anyway.
- **Opens PDFs only, and says so** (Chuvadi.Print G1): `CanOpen` keeps the default (PDF only), so a job for another
  media type passes this source over; `Open(document, options)` with another media type throws
  `NotSupportedException`.
- **Approximations reach the job (Chuvadi.Print D-514, PR-04).** `PdfVectorDocument.GetPageWarnings(page)` gives a
  converted page's approximations as print warnings, so the queue route puts them in `PrintResult.WarningDetails` and
  the audit. Before, only an app that read `GetReport` or `PageReported` itself saw them.
  - An image or character left out is `ContentLeftOut`.
  - Every other note is `ContentApproximated`.
- **A visible character whose embedded glyph has no outline is reported (D-514, PR-05).** The new note is "characters
  whose glyph in the embedded font has no outline were left out, as on the raster route". Before, it was dropped
  silently. Measured, the raster route leaves the same glyph out, so the page stays in vectors and prints the same as
  before. Blank characters (spaces) are not reported.
- New public members: `PdfVectorPageSource.Open(ReadOnlyMemory<byte>, VectorOpenOptions)`, `SupportsContentOptions`
  and `PdfVectorDocument.GetPageWarnings`. Nothing else changes.

## 0.1.1 (2026-12-09)

- **`IsTrimmable` and `IsAotCompatible` are now set (D-484)**, as in the other Print packages, so trimming and NativeAOT
  analyse this package and the DLL carries the trimmable metadata. Checked with a trimmed self-contained publish and a
  NativeAOT publish of a console that converts a page: no warnings, and the page converts. No code or behaviour change.

## 0.1.0 (2026-12-08)

**First release: PDF pages as Chuvadi.Print vector pages (D-326, D-379 to D-382, D-384, D-391, D-419).**
`PdfVectorPageSource` (`IVectorPageSource`) lets the Windows queue route (`WindowsXpsPrinterTarget`) print PDFs through
XPS as vectors and selectable text. It references Chuvadi.Pdf.Rendering.DisplayList, Chuvadi.Pdf.Rendering and
Chuvadi.Pdf.Operations at `[3.35.0, 4.0.0)` and Chuvadi.Print 1.0.0-rc.8 (the Print version in the same tree). Everything is new: no existing package
changes behaviour (rule 5: the V-lines below are what this package does).

- **Options (V-1 to V-5), mirroring Chuvadi.Print.Pdf.Raster:** `Password`, `IgnoreOptionalContent`, `LayerVisibility`,
  `PageBox` (default `CropBox`, clipped to the media box; its own `PdfPageBox` enum with the same names and values),
  `IncludeAnnotations` and `IncludeFormFields` (default true; annotations are flattened into the page as Pdf.Raster
  does, and with both off none print). The page's `/Rotate` is applied; `GetPageSize` is the upright size, equal to
  Pdf.Raster's for every box and turn.
- **Coordinates (V-6):** one root group maps PDF space onto the page (origin top left, y down, then the turn).
  Nothing is rounded.
- **Paths (V-7):** the geometry as written under its CTM, so strokes, dashes and skewed pens are exactly PDF's.
  Lines of zero width are drawn at `HairlineWidth` (0.12 pt by default, D-382), listed as an approximation.
- **Clips (V-8, C-4):** one nested group per clip, outermost first, shared by consecutive operations. A transparency
  group sits inside the clips all of its operations share. The bracket clip around a pattern fill keeps its scope.
- **Colour (V-9):** Gray, RGB and CMYK to sRGB; CMYK is listed. ICC profiles are not applied, listed.
- **Fonts (V-10, C-5, D-419):**
  - Complete embedded TrueType (every table OpenType requires plus glyf and loca, fsType allowing embedding) becomes
    glyph runs with the font embedded; the text stays selectable.
  - CFF, Type 1, TrueType missing a table, and Restricted or bitmap-only fonts: glyph outlines (listed).
  - **Fonts the PDF does not embed, standard 14 or not (D-419 1(b)):** outlines of the raster route's own stand-in
    (listed). A non-blank character the stand-in cannot draw (Tamil, other Indic) sends the page to raster.
- **Text modes (V-11, D-419 2(i)):** fill modes as paths or runs; invisible text (3) is left out; the clip modes add
  the glyphs to the clip. **Stroked text (1, 2, 5, 6) goes to raster** until Chuvadi.Pdf gives the text's CTM (T4).
- **Type 3 glyphs (V-12):** the glyph's own drawing in a group with its matrix.
- **Images (V-13, D-391, D-419 2(iii)):** pixels from Chuvadi.Pdf's `ImageDecoding.Decode`, the raster route's own
  decoder. A plain 1- or 3-component JPEG passes through unchanged; everything else is a PNG (grey, grey and alpha,
  RGB or RGBA, whichever is smallest). An image XObject drawn twice is stored once. **An image the raster route does
  not draw either is left out and listed.**
- **Shadings (V-14, C-6):** axial and radial shadings as gradient brushes from the sampled stops (listed), with the
  opacity of `sh`. Ends that do not extend are clipped exactly (a band, the end circle, or a ring for concentric
  circles). Function-based and mesh shadings, and a radial whose start circle is not a point (unless concentric), go to
  raster.
- **Tiling patterns (V-15, C-3):** up to 4,096 tiles, each a group around the shared cell; more goes to raster.
- **Transparency (V-16, V-17):** groups keep isolation, knockout, opacity, blend mode and soft mask; operations inside
  are drawn with their own opacity within the group, so it is not applied twice. Knockout, blend modes other than
  Normal and luminosity masks are kept, and the XPS writer's check refuses them (raster).
- **Refusals and errors (V-18, V-19):** `GetPage` throws `NotSupportedException("page N: why.")`; a router takes the
  next route. A damaged PDF gives Chuvadi.Pdf's error. A page out of range gives `ArgumentOutOfRangeException`.
  Cancellation is checked between pages and every 256 operations.
- **Page report (V-20):** `PdfVectorPageReport` (`Approximations`, `NotVectorReason`), from
  `PdfVectorDocument.GetReport` or the `PageReported` callback. Reports never hold document text.
- **Limits (V-21):** `MaxElements` (1,000,000) and `MaxNestingDepth` (256, from 1 to 1,024: the group-depth bound from
  the rc.6 security check, so a deeply nested PDF cannot overflow the XPS writer's stack). Past either, the page goes to
  raster.
- **Tests: 187**, run against the raster route pixel by pixel (the vector page is written back to PDF and both are
  rendered by Chuvadi.Pdf), plus structure checks and the XPS writer's check.

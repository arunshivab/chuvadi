# Chuvadi.Print.Pdf.Vector

Connects [Chuvadi.Print](../../src/Chuvadi.Print/README.md) to the Chuvadi PDF library
([chuvadi-pdf](https://github.com/arunshivab/chuvadi-pdf)) for **vector printing**. Pure managed code, no third-party
packages.

- **`PdfVectorPageSource`** (`IVectorPageSource`): turns each PDF page into a Chuvadi.Print `VectorPage`. Give it to
  `WindowsXpsPrinterTarget`, and the Windows queue route prints PDFs through XPS as real vectors and selectable text
  instead of rendered pixels.
- It prints the same area at the same size as Chuvadi.Print.Pdf.Raster: the **crop box** by default (`PageBox` picks
  another box), clipped to the media box, with the page's `/Rotate` applied.
- Annotations and form fields are flattened into the page first, exactly as Chuvadi.Print.Pdf.Raster does
  (`IncludeAnnotations`, `IncludeFormFields`).
  A print job's own switches (`WithAnnotations(false)`, `WithFormFields(false)`) are honoured too (0.2.0): content is
  drawn only when both the source and the job allow it.
- A page it cannot express exactly is **refused with its reason**, and the print router takes the next route, normally
  the raster route. It never prints a page wrong.

```csharp
using Chuvadi.Print;
using Chuvadi.Print.Pdf.Raster;
using Chuvadi.Print.Pdf.Vector;
using Chuvadi.Print.Windows;

var job = new PrintJob(pdfBytes)
    .WithPages(PageSelection.Range("1-3,7"))
    .WithCopies(2)
    .WithRasterizer(new PdfPageRasterizer());                    // the raster fallback

var vector = new PdfVectorPageSource();
vector.PageReported = r => log.Info($"page {r.PageNumber}: {(r.IsVector ? string.Join("; ", r.Approximations) : r.NotVectorReason)}");

using var router = new PrintRouter(
    new WindowsQueueRoute(new WindowsXpsPrinterTarget(printerName, vector)),   // vectors through XPS
    new RasterRoute(new WindowsPrinterTarget(printerName)));                    // raster when a page can't be vector
PrintRouteResult result = router.Print(job);
```

## What is converted

| PDF content | Vector page |
|---|---|
| Paths: fills (non-zero, even-odd), strokes, dashes, caps, joins, miter limit | `VectorPath`, the geometry as written under its CTM, so the pen is exactly PDF's |
| Lines of zero width (`0 w`) | drawn at `HairlineWidth`, 0.12 pt by default (listed) |
| Clips, text clips (render modes 4 to 7) | nested groups, one clip each, outermost first |
| Gray, RGB, CMYK colour | sRGB (CMYK is listed as an approximation; ICC profiles are not applied, listed) |
| Embedded TrueType (and OpenType with TrueType outlines), complete and allowed to embed | glyph runs with the font embedded: the text stays selectable |
| CFF, Type 1, incomplete TrueType subsets, fonts whose fsType forbids embedding | glyph outlines (listed) |
| Fonts the PDF does not embed, standard 14 or not | outlines of the stand-in the raster route draws them with (listed) |
| Type 3 glyphs | the glyph's own drawing, placed by its matrix |
| Images: every colour space, bit depth, `/Decode`, `/SMask`, `/Mask` and stencil the raster route draws | PNG of the raster route's own pixels (Chuvadi.Pdf `ImageDecoding.Decode`); a plain JPEG passes through unchanged |
| Axial and radial shadings (`sh` and shading patterns) | gradient brushes from the sampled colour stops (listed); ends that do not extend are clipped exactly |
| Tiling patterns (up to 4,096 tiles) | the tiles, each a group around the cell |
| Transparency groups, constant opacity, alpha soft masks | groups with their opacity, isolation and mask |

## When a page goes to raster

`GetPage` throws `NotSupportedException("page N: why.")`, and a router takes the next route. That happens for:

- **stroked text** (render modes 1, 2, 5 and 6, for example Word's synthetic bold), until Chuvadi.Pdf gives the
  text's CTM (request T4);
- **a character the stand-in font has no outline for** in a font the PDF does not embed (Tamil and other Indic text:
  the raster route draws it from another face);
- **function-based and mesh shadings**, and a radial shading whose start circle is not a point (unless the circles are
  concentric);
- **a tiling pattern that needs more than 4,096 tiles**;
- **more than `MaxElements` elements** (1,000,000 by default) or **nesting deeper than `MaxNestingDepth`** (256 by
  default), so a hostile PDF cannot exhaust memory or overflow the XPS writer's stack.

Some content is converted, and then **the XPS writer's own check refuses it** with its reason, so the router again
takes the raster route: blend modes other than Normal, knockout groups and luminosity soft masks.

**An image the raster route does not draw either** (a 16-bit sample, Lab, Separation, DeviceN, JPEG 2000) is left out
on this route too, and listed, so both routes print the same page.

## What was approximated: the page report

Every page gets a `PdfVectorPageReport`: `Approximations` lists what the vector page shows differently from the PDF,
once each ("CMYK colours converted to sRGB", "glyphs drawn as outlines", "lines of zero width drawn at the hairline
width", "shadings drawn from sampled colour stops", ...), and `NotVectorReason` says why a page was refused. Read it
with `PdfVectorDocument.GetReport(page)` or the `PageReported` callback. **A report never holds document text**, so it
is safe to log for private jobs.

## Options

| Option | Default | Meaning |
|---|---|---|
| `Password` | none | user or owner password |
| `IgnoreOptionalContent` | false | draw every layer whatever its state |
| `LayerVisibility` | none | per-layer overrides (name to visible) |
| `PageBox` | `CropBox` | the box printed: Media, Crop, Bleed, Trim or Art; clipped to the media box |
| `IncludeAnnotations` | true | flatten comments, stamps and other markup into the page |
| `IncludeFormFields` | true | flatten form-field appearances into the page |
| `HairlineWidth` | 0.12 pt | the width lines of zero width are drawn at |
| `MaxElements` | 1,000,000 | a page with more elements goes to raster |
| `MaxNestingDepth` | 256 (1 to 1,024) | a page nested deeper goes to raster |
| `PageReported` | none | called with each page's report |

The settings are read when `Open` is called.

## Chuvadi.Pdf version

The package references Chuvadi.Pdf.Rendering.DisplayList, Chuvadi.Pdf.Rendering and Chuvadi.Pdf.Operations at
**`[3.35.0, 4.0.0)`** (`ChuvadiPdf.props`; D-384, D-391).
- 3.35.0 is the floor: it is the first release whose display list gives the text's horizontal scaling and stroke
  style, text clips as clip operations, the opacity of `sh`, and `ImageDecoding.Decode`, the raster route's own image
  decoder.
- NuGet resolves a range to the **lowest** version it allows, so an application gets 3.35.0 unless it references a
  newer Chuvadi.Pdf directly.
- Chuvadi.Pdf 3.35.0 needs Chuvadi.Fonts 1.1.0 and Chuvadi.Fonts.Liberation 1.0.0.
- Trimming and NativeAOT: this package does not declare itself trimmable or AOT-compatible yet. That follows
  Chuvadi.Pdf's own status.

## Building

**Releases:** the package is attached to the GitHub release of its tag (`print-pdf-vector-v0.1.0` and later), not
nuget.org. Take the Chuvadi.Pdf packages from the chuvadi-pdf GitHub release named in the release notes, and the font
packages from our `fonts-v*` and `fonts-liberation-v*` releases. The release job builds and tests this project against
the Chuvadi.Pdf packages of that release, each checked against the hashes pinned in `tools/chuvadi-pdf/hashes/`.

This project lives in `staging/` and is **not** in `Chuvadi.slnx` or the pull-request CI (D-28, D-29). It consumes the
Chuvadi.Pdf packages from your local package folder (see `staging/README.md`), configured by `staging/nuget.config`.
The tests run on one exact Chuvadi.Pdf version, 3.35.0 by default (`-p:ChuvadiPdfVersion=<version>` runs them on a
later 3.x). They compare every converted page with the raster route pixel by pixel: the vector page is written back
to PDF and both are rendered by the same Chuvadi.Pdf renderer.

```powershell
dotnet test staging/Chuvadi.Print.Pdf.Vector.Tests -c Release
dotnet pack staging/Chuvadi.Print.Pdf.Vector -c Release -o artifacts\pdf-vector
```

The package depends on Chuvadi.Print (the version in the same tree: 1.0.0) and on the Chuvadi.Pdf range above.
It does not depend on Chuvadi.Print.Pdf.Raster; an application adds both to have the raster fallback.

# Chuvadi.Print — routing guide

How a print job finds its way to paper: the routes, the order they are tried in, why one is passed over, and how to
read the reason in the audit trail. Applies to Chuvadi.Print 1.0.0 and the packages built on it.

## The routes, in order (D-96)

A `PrintRouter` asks its routes **in this order** whether they can print the job, and prints with the first that can.
Every route it passes over goes into the job's audit event (`PrintAuditEvent.Route`) with its reason, so a fallback to
raster is always on record.

| # | Route kind | What reaches the printer | Package and class | Usable when |
|---|---|---|---|---|
| 1 | `PdfAsIs` | the PDF itself; the printer lays it out | Chuvadi.Print.Ipp, `IppPdfRoute` | the job is a PDF; it leaves nothing out (annotations and form fields on); every font is embedded (needs a font inspector, or `WithFontsEmbedded()`); the printer lists `application/pdf` and is accepting jobs, or only busy |
| 2 | `PageDescription` | PostScript or PCL XL made by Chuvadi | not built yet (Phases 2 and 3) | — |
| 3 | `Cups` | the PDF to a CUPS queue, which converts it | Chuvadi.Print.Ipp, `IppPdfRoute.ForCups` | as `PdfAsIs`, for a CUPS queue |
| 4 | `WindowsQueue` | vector pages as XPS to a Windows queue | Chuvadi.Print.Windows, `WindowsQueueRoute` | Windows; the queue exists; the vector page source can open the job's media type and honour its switches; every selected page can be written as XPS |
| 5 | `Raster` | pages rendered to pixels (PWG Raster, the GDI spooler, PNG files) | `RasterRoute` (core), `IppRasterRoute` (Ipp) | a rasteriser is set and can open the job's media type; for IPP, the printer lists `image/pwg-raster` and is accepting jobs, or only busy |

Raster is the last resort: it always prints what the document looks like, at the cost of a larger job and no
selectable text on paper.

## Reading the reasons

The audit route field looks like `Raster (fallback: PdfAsIs: not every font is embedded)`, or for a job no route
could take, `None (PdfAsIs: …; Raster: …)`. The reasons, by route:

**PdfAsIs and Cups**
- `the document is not a PDF (<media type>)`: the job was made with `PrintJob.FromDocument` (1.0.0, G1).
- `annotations or form fields are turned off; the PDF would be sent with them`: the job used
  `WithAnnotations(false)` or `WithFormFields(false)` (1.0.0, N1). Sending the PDF unchanged would print them.
- `not every font is embedded` / `fonts not known to be embedded` /
  `form fields or comments need appearances generated`: the printer would substitute fonts or draw missing
  appearances itself, which breaks Tamil and other complex scripts.
- `the printer is not accepting jobs (printer-state-reasons: paused)`: the printer is paused, shut down or
  deactivated. A printer that is only busy is not passed over: the target waits for it (rc.8, D-456).
- `the printer does not list application/pdf`.

**WindowsQueue**
- `no vector page source is set` / `the queue '<name>' cannot be opened`.
- `the vector page source cannot open <media type> documents` (G1).
- `the vector page source cannot leave out annotations or form fields` (N1): the source doesn't support the job's
  switches. `PdfVectorPageSource` (Chuvadi.Print.Pdf.Vector 0.2.0) does.
- `page <n>: <reason>`: something on that page XPS cannot express exactly (for example a blend mode, a CFF font or a
  luminosity mask). The page is never approximated; the job goes to raster.

**Raster**
- `no rasteriser is configured` / `the rasteriser cannot open <media type> documents` (G1).
- For IPP: the same printer reasons as PdfAsIs, and `the printer does not list image/pwg-raster`.

## Overrides

- **Per site:** `router.ForcedRoute` (only that kind) and `router.DisabledRoutes`.
- **Per job:** `router.Print(job, forceRoute: PrintRouteKind.Raster)` wins over both.
- A route that **fails while printing** is not retried on another route: the printer may already have printed part of
  the job, and a second route would print it twice.

## Documents that aren't PDFs (1.0.0, G1)

`PrintJob.FromDocument(bytes, "text/html")` makes a job for any format a rasteriser or vector page source of yours
can open. Each says what it opens through `CanOpen(mediaType)` (PDF only by default). The as-is routes never take such
a job. Through a router it goes to the Windows queue route (with a vector source for it) or a raster route (with a
rasteriser for it). `SubmitTo` hands it to a document target with its media type.

## Annotations and form fields (1.0.0, N1)

`WithAnnotations(false)` and `WithFormFields(false)` hold on every route:
- the raster routes leave them out when rendering;
- the Windows queue route asks the vector source to leave them out;
- the as-is routes step aside;
- targets that send the document as it is refuse the job.

A job never prints what it was told to leave out.

## Ready-made routers

- `IppRoutes.CreateRouter(uri)`: as-is PDF, then PWG Raster, for one IPP printer.
- `IppRoutes.CreateRouter(savedPrinter)`: the same for a saved printer or CUPS queue, with its pinned certificate and
  forced route.
- A Windows queue: build it yourself, the vector route first, then raster:

  ```csharp
  using var router = new PrintRouter(
      new WindowsQueueRoute(new WindowsXpsPrinterTarget("Ward-3 Laser", new PdfVectorPageSource())),
      new RasterRoute(new WindowsPrinterTarget("Ward-3 Laser")));
  ```

See GUIDE.md §4a for the full API and DELIVERY-MODES.md for which of these suits a deployment.

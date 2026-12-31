# Chuvadi.Print — choosing a delivery mode

Where does the application run, and where is the printer? This guide picks the way a job travels, the packages to
reference and the route that prints it. Applies to Chuvadi.Print 1.0.0.

## Quick chooser

| The application runs… | The printer is… | Use | Packages |
|---|---|---|---|
| on a server or desktop | a network printer that speaks IPP (most printers since about 2015, "AirPrint" or "Mopria" printers) | **direct IPP**: `IppRoutes.CreateRouter(uri)` | Chuvadi.Print, .Ipp, + Pdf.Raster (raster fallback) |
| on Linux or macOS | set up in CUPS (USB or network) | **CUPS**: `IppRoutes.CreateRouter(savedPrinter)` for the CUPS queue, or `IppPdfRoute.ForCups` | Chuvadi.Print, .Ipp, + Pdf.Raster |
| on Windows | installed in Windows (any driver, USB or network) | **Windows queue**: `WindowsQueueRoute` (vector XPS), then `RasterRoute` over `WindowsPrinterTarget` (GDI) | Chuvadi.Print, .Windows, + Pdf.Vector, + Pdf.Raster |
| anywhere | a label or receipt printer on TCP 9100 (raw) | **raw**: `SubmitTo(new RawSocketTarget(host))` with bytes in the printer's own language | Chuvadi.Print, .Ipp |
| on Windows | a printer whose own language you produce | **Windows RAW**: `SubmitTo(new WindowsRawPrinterTarget(queue))` | Chuvadi.Print, .Windows |
| **in a web application** (the server can't reach the printer) | at the user's site | **hub and agent**: the web host queues the job on a `PrintHub`; a `PrintAgent` at the site fetches it and prints it locally with one of the modes above | Chuvadi.Print, .Remote (+ the site's mode on the agent) |
| in a browser only | any | **not silent from a web page alone**: see BROWSER-PRINTING.md. Use the hub and agent. | — |

## What each mode gives

| Mode | Vector (sharp text, small job) | Searchable text on PDF output | Selects pages, copies, duplex | Needs |
|---|---|---|---|---|
| Direct IPP, PDF as-is | yes (the printer renders) | n/a | yes (IPP job attributes) | the printer accepts PDF; fonts embedded |
| Direct IPP, PWG Raster | no | n/a | yes | a rasteriser |
| CUPS | yes, CUPS filters render | n/a | yes | a CUPS queue |
| Windows queue (XPS) | yes | yes, through drivers that keep it (G2 for clusters) | yes (PrintTicket) | Windows 8 or later; a vector page source |
| Windows GDI (raster) | no | no | yes (DEVMODE) | Windows; a rasteriser |
| Raw / Windows RAW | as the bytes are | — | no (bytes as they are) | bytes in the printer's language |
| Hub and agent | as the agent's mode | as the agent's mode | yes (the settings travel) | an agent running at the site |

## Notes for each mode

- **Direct IPP.** One `IppRoutes.CreateRouter(uri)` per printer.
  - Pin `ipps://` certificates with a saved printer (`PrinterRegistry`).
  - A busy printer is waited for (up to `AcceptJobsTimeout`, 5 minutes by default).
  - Pages are laid out inside the margins the printer reports for the paper (rc.8, D-456).
- **CUPS.** List the queues with CUPS-Get-Printers (`CupsQueues`, GUIDE §4a) and save the one you use. CUPS converts
  the PDF with its own filters and driver.
- **Windows.**
  - Put the vector route first: text stays text and spool files stay small.
  - The raster route is the fallback for pages XPS can't express.
- **Raw.** Chuvadi sends the bytes and nothing else: no page selection, no copies, no annotation removal (a job that
  asks to leave annotations out is refused). Use it for printer languages (ZPL, ESC/POS, PCL) you produce yourself.
- **Hub and agent.**
  - The web host calls `hub.Submit(agentId, printer, job)`.
  - The agent, a small service at the site (`PrintAgent.RunAsync`), leases the job, prints it with the site's router,
    and reports the counts and the audit back.
  - The document, settings and switches travel in the spool envelope. Agents older than 1.0.0 refuse a non-PDF job
    or one that leaves content out, rather than print it wrong.
  - Private jobs keep their titles out of every record (rc.5).

## Documents that aren't PDFs

Every mode except PDF-as-is and CUPS can print a document of another media type, through a rasteriser or vector source
that opens it (`PrintJob.FromDocument`, G1). For example, Chuvadi.Layout.Print supplies both for Layout documents.

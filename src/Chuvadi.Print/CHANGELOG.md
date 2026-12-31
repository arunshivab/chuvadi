# Chuvadi.Print — Changelog

## 1.0.0 (2026-12-31)

The first stable release of Chuvadi.Print, Chuvadi.Print.Ipp, Chuvadi.Print.Remote and Chuvadi.Print.Windows. The
public API is frozen for 1.x (additive changes only). This release adds four things before the freeze (D-505): a job
for documents that aren't PDFs (G1), the annotation and form-field switches on every route (N1), font collections in
XPS (G3), and searchable clusters of several glyphs in XPS (G2). Two more additions came from Layout's questions
(D-508): a rasteriser is opened with the job's media type, and a vector element can carry a link. Auditor 2's review
(D-514) adds typed warnings, so a job reports what it could not do as asked, and carries every page-changing option to
remote agents; the IPP targets' approximations reach those warnings too (D-516), including what the printer says it
ignored, and an IPP option the printer doesn't list is left out rather than sent (D-520). The IPP codec never
replaces a byte, in either direction, and the PWG Raster reader refuses broken or oversized pages (D-625); the same
holds for PWG Raster header text and numbers, IPP booleans and dateTimes, DNS-SD discovery and the spool envelope
(D-663), and for the audit log, the agent's token file, XPS glyph text and the hub's JSON (D-680); out-of-band IPP
values, dateTime precision, printer names and queue paths, and 64-byte PWG text fields follow suit (D-691), as do the
agent's token, the audit's warnings column and XPS glyph text, which is now reported rather than refused (D-697), and
a printer's queue path in its URI (D-711). A job the router prints after passing over a route now says so in its
warnings (D-719). The PWG Raster writer puts "PwgRaster" in every page header, as PWG 5102.4 requires, so CUPS and
IPP Everywhere printers take its streams for PWG Raster (D-864). It also adds
the routing, delivery-mode and browser guides (Phase 7).

### Changed (Rule 5)

- **N1: `WithAnnotations(false)` and `WithFormFields(false)` now hold on every route.** Before, only the raster route
  honoured them, and the Windows queue (vector) and as-is routes printed the comments and fields anyway.
  - The Windows queue route passes them to the vector page source, and passes over a source that can't honour them.
  - The IPP PDF and CUPS (as-is) routes skip such a job.
  - `SubmitTo` to `IppDocumentTarget`, `RawSocketTarget` or `WindowsRawPrinterTarget` fails with
    `NotSupportedException` for such a job, instead of printing what it left out.
  - Jobs with both switches on (the default) are unchanged.
- **G1: `DocumentSubmission.ContentType` is the job's media type** (always `application/pdf` before, and still for
  every job made from PDF bytes). The router's font inspector runs only on PDFs.
- **G2: a glyph inside a cluster stays on its cluster's XPS Glyphs element**, with a vertical offset when it sits
  above or below the line. Before, any change of baseline started a new element. Runs without clusters are written
  exactly as before.
- **G3: a font collection's face is embedded.** Before, `CanWrite` refused every `.ttc`. A face index past the end
  (or above 0 on a single font) is refused with the reason.
- **D-514 PR-02: two-sided printing asked of a target whose capabilities say it prints one side
  (`SupportsDuplex` false) is planned one-sided**, with a `DuplexNotSupported` warning.
  - No blank backs are sent, and `SheetsPrinted` counts real sheets.
  - Uncollated copies keep page order (1, 1, 2, 2, …). Before, the Windows targets skipped the blank backs, so pages
    came out as 1, 2, 1, 2, ….
  - The Windows queue (XPS) route does the same.
  - `PrintJobContext.Settings` still holds what was asked, so a strict target can still refuse it.
  - `Plan(capabilities)` plans one-sided too; `Plan()` with no capabilities is unchanged.
  - **A custom `IPrintTarget` that duplexes but never set `SupportsDuplex` must now set it.** The default has always
    been false.
- **D-514 PR-01, PR-06 and PR-04: `PrintResult.Warnings` and the audit's warnings gain entries:**
  - a page cut off by the printable area (by 0.05 pt or more);
  - colour asked of a grey-only target;
  - a page source's notes.

  The existing "past the last page" text is unchanged.
- **D-514 PR-03: the spool envelope carries the job options that change the printed page**: `MarginReference`,
  `RenderDpiX`/`RenderDpiY`, `Monochrome`, `MonochromeThreshold`, `AntiAlias`, `CopyHandling` and `DocumentFonts`.
  Before, an agent printed with its own defaults. A job with any of them off its default is written as v5, which agents
  before 1.0.0 refuse rather than print a different page.
- **D-516 I1: IPP approximations reach the result and the audit.** What an IPP printer takes differently from what
  was asked (sides, colour mode, collation, media, scaling, alignment, margins, page ranges, borderless) was kept only
  in `IppPrinterTarget.LastApproximations` and `IppDocumentTarget.LastApproximations`. Each is now also a warning in
  `PrintResult.Warnings`/`WarningDetails` and the audit.
  - Two-sided and colour keep the job's own codes (`DuplexNotSupported`, `ColorNotSupported`). When the job has already
    raised one of these codes itself, the printer's copy is left out, so nothing is reported twice.
  - Every other note is `SettingApproximated`.
  - `LastApproximations` is unchanged.
- **D-525 PR-A: the job's user reaches an IPP printer.** Both IPP targets now send `PrintJob.UserName` as
  `requesting-user-name`. Before, they always sent `IppClientOptions.UserName`, which defaults to the operating
  system's user, so a server sent its service account for every job, whatever `WithUser` said.
  - When the job names no user, the client's user name is sent, as before; set it to null to send none.
  - `PrintJob.UserName` is now documented. The Windows spooler and a raw socket have no field for it, so there it is
    recorded in the audit only (as before).
  - New: `PrintJobContext.UserName`, and the `requestingUserName` parameter of `IppClient.PrintJobWithReply` (new in
    this release).
  - With `WaitForCompletion`, the IPP targets also poll the job's state (Get-Job-Attributes) as the job's user, so
    a printer that shows a job only to its owner answers (D-527, N-1). Before, the poll went as the client's user.
- **D-529 PR-B (Arun's decision): a private job's user stays in the audit but never reaches the printer.** The IPP
  targets send no `requesting-user-name` for a private job: neither the job's user nor `IppClientOptions.UserName` (so
  not the service account either). The status poll with `WaitForCompletion` goes the same way. The audit, the spool
  envelope and the hub keep the user, as before.
  - A printer that uses the user for accounting, held-job release or cancelling treats a private job as anonymous, and
    may refuse it.
  - The Windows spooler still records the process's account as the job's owner; that is the operating system's own.
- **D-525 PR-C: rendering options a document target can't apply are warned.** A document target gets the document,
  never rendered pages. So a changed `RenderDpiX`/`RenderDpiY`, `AntiAlias = false`, and, for a black-and-white job,
  a changed `Monochrome` method or `MonochromeThreshold` each add a `SettingApproximated` warning ("Turning
  anti-aliasing off (AntiAlias) is not applied: the document goes to the target as it is, …"). Before, they were
  ignored silently. Options left at their defaults are not reported.
  - `SettingApproximated` warnings a target reports are now kept beside the job's own: they are dropped only when the
    same message is already held. Other codes are still dropped when the job already raised them.
- **D-525 PR-D: a page selection that picks no page fails.** A range entirely past the end ("5-9" on 3 pages) used to
  return `Printed` with nothing printed. When the page count is known, the job now fails before anything is sent:
  "The page selection picks no page of the document (3 pages), so there is nothing to print." The `PagesMissing`
  warning is kept. A range partly past the end prints what exists, as before.
  - `PageSelection.None` is refused on every route, also when the page count isn't known (D-527, N-2). Before, an IPP
    document target with no rasteriser sent the whole document with a warning.
- **D-525: the XPS vector route reports pages past the end.** `WindowsXpsPrinterTarget` now adds the same
  `PagesMissing` warning as the raster route, from its own page count. New: `PrintWarningCollector.AddMissingPages`.
- **D-520 IPP-02: an IPP tray, media type or print quality the printer doesn't list is left out.** Before, the ticket
  sent `MediaSource`, `MediaType` and `Quality` as asked, even when the printer's `media-source-supported`,
  `media-type-supported` or `print-quality-supported` did not list them, so the printer could substitute or refuse
  silently.
  - Each one is now checked against its list. An unlisted value is not sent; the printer uses its default, and the job
    gets a `SettingApproximated` warning ("media-source tray-2 is not listed by the printer; its default is used").
  - With `IppJobOptions.Strict`, the job is refused before anything is sent, as for every other approximation.
  - A printer that lists nothing for an option gets it as asked, as before.
- **D-520 IPP-01: what the printer says it ignored is reported.** A Print-Job answered with status 0x0001
  (successful-ok-ignored-or-substituted-attributes) was taken as plain success. Each attribute in the reply's
  unsupported-attributes group is now a note in `LastApproximations` ("the printer ignored or substituted
  print-quality"), and a `SettingApproximated` warning in the result and the audit. `Strict` cannot refuse here,
  because the printer has already taken the job.
- **D-520 IPP-04: raster pages agree with the sides the ticket sends.**
  - `IppPrinterTarget` now reports two-sided support for the asked mode, decided as the ticket decides it. Short-edge
    on a printer that lists only long-edge is now planned one-sided, with no blank backs, and the job warns
    `DuplexNotSupported`. Before, the pages were planned two-sided while the ticket sent one-sided.
  - A printer that lists no `sides-supported` gets two-sided as asked, and now the pages are planned two-sided too.
  - Each PWG page header's `Duplex`, `Tumble`, `PrintQuality` and `MediaType` (and the back-side transform) now come
    from what the ticket sends, not from what was asked.
- **D-520 RM-01: the hub's job record keeps the job's warnings.** `StoredJob.Warnings` and `StoredJob.WarningCodes`
  are now set when the agent finishes the job, so `GetJob`, `ListJobs` and the status API show them (null when there
  are none). `HubJobFinishedEventArgs.Audit` already carried them.
- **D-625 P3: the IPP codec never replaces a byte, in either direction.** Before, text that wasn't valid was decoded
  with replacement: a name's invalid UTF-8 became U+FFFD, a keyword's byte at 0x80 or above became "?", and two
  different wire names ("jos" + 0xE9 and "jos" + 0xE8) compared equal. Writing went the same way: a keyword or URI with
  "é" went out with "?", and a lone surrogate as U+FFFD.
  - **Reading:** a string-typed value keeps its exact bytes. When they are valid text for the type (UTF-8 for text and
    name, US-ASCII for keyword, uri, uriScheme, charset, naturalLanguage and mimeMediaType), `Value` is the string as
    before. When they aren't, `IsValidText` is false, `Value` is the `byte[]`, and `AsString()` throws
    `InvalidOperationException` naming the type and length (use `TryGetString` or `GetBytes`). A message re-encodes
    byte for byte, and string-typed values compare by tag and bytes.
  - **Strict reading:** `IppReadOptions.RejectInvalidText` refuses such a value with `IppFormatException`, naming the
    attribute and the byte offset (for a server).
  - **Names:** an attribute or collection-member name that isn't US-ASCII is refused with `IppFormatException` when
    read, in every mode, and with `ArgumentException` when an `IppAttribute` is built (also an empty name). IPP names
    are keywords.
  - **Writing:** a string factory refuses what its type can't carry exactly, with `ArgumentException` naming the
    character and index: a character above U+007F in a US-ASCII type, and a lone surrogate in text or a name. So an IPP
    job whose `IppJobOptions.MediaSource` (or another sent keyword) isn't US-ASCII now fails before anything is sent,
    when the printer lists no values to check it against. Likewise a job name or user name holding a lone surrogate
    (`PrintJob.WithTitle`, `WithUser`) fails the job before anything is sent, instead of sending U+FFFD. Valid text,
    Tamil included, is sent exactly as before.
  - **Printer data:** `IppPrinterCapabilities` and `CupsQueue` leave such values out of their typed lists, as they
    already did for values of the wrong type, and name them in the new `InvalidTextAttributes`. A `status-message` that
    isn't valid text is reported as "(status-message is not valid text, N bytes)".
- **D-625 P4: the PWG Raster reader refuses broken or oversized pages before allocating.** Before, a 1,880-byte stream
  could allocate 300 MB, a header could describe a page of 536,870,912 × 4 pixels with no pixels behind it, and a large
  height threw `OverflowException`. Every refusal is now `InvalidDataException`:
  - width, height and both resolutions must be 1 to 2,147,483,647;
  - cupsBitsPerColor, cupsBitsPerPixel, cupsNumColors and cupsColorOrder (0) must agree with the colour space, and
    cupsBytesPerLine must match, computed without wrapping;
  - a page larger than `PwgRasterReader.MaxPagePixelBytes` (default 1 GiB) is refused before its pixels are allocated;
  - a line repeat past the page's last line is refused. Before, it was clipped silently.

  Pages written by `PwgRasterWriter` (so every IPP raster job Print sends) read as before. `PwgPageHeader.BytesPerLine`
  throws `OverflowException` for a width too large for one line, instead of wrapping.
- **D-663 (Audit B's re-check of r9): the rest of the PWG Raster header, and IPP booleans and dateTimes.**
  - **`ReadAll` has a total:** `PwgRasterReader.MaxTotalPixelBytes` (default 2 GiB) limits the pixel bytes `ReadAll`
    holds for all pages together, checked before each page is allocated. Before, there was no total at all. **The
    default stops at 2 GiB, which a few hundred kilobytes of white pages can still reach** (Audit B's 71 KB file of
    forty 16 MiB pages still allocates 640 MiB at the default; it is refused only with a total of 640 MiB or less). For
    input you don't trust, set a lower total, or better, read with `ReadPage`, which keeps nothing.
  - **Header text is kept byte for byte:** `MediaType` and `PageSizeName` were written with '?' for non-ASCII and read
    with '?' for bytes at 0x80 or above. Now writing refuses non-ASCII text, a NUL and more than 63 bytes
    (`ArgumentException`); reading keeps the bytes (`MediaTypeBytes`, `PageSizeNameBytes`), and a field that isn't
    US-ASCII reads as null and is named in `InvalidTextFields`. Such a header writes back its exact bytes.
  - **Header numbers never wrap:** `NumCopies`, `TotalPageCount`, `PageSize` and `PrintQuality` above 2,147,483,647
    were read as negative numbers; `Duplex` and `Tumble` of 2 or more were read as true. Both are now refused
    (`InvalidDataException`). Writing a negative count, size or quality, or a resolution below 1, is refused
    (`ArgumentException`).
  - **IPP booleans and dateTimes keep their bytes:** a value read from the wire writes back exactly as it came. Before,
    a boolean byte 0x02 went back as 0x01, a dateTime "-00:00" as "+00:00", and a dateTime with a bad direction byte
    was written as '+'.
    - A boolean other than 0x00 or 0x01, or a dateTime out of range (RFC 2579) or not a real date, is kept as its
      `byte[]` and flagged (`IppValue.IsWellFormed`, `IppAttributeGroup.MalformedAttributes()`), instead of being
      read as true, or failing the whole message with `IppFormatException`.
    - A leap second (seconds = 60) is valid: it no longer fails the message; its `Value` is the instant one second
      after :59, and its bytes are kept.
    - `IppReadOptions.RejectMalformedValues` refuses all of these (and invalid text) with `IppFormatException`.
    - Booleans and dateTimes compare by their bytes, like text: "+00:00" and "-00:00" are different values, and a
      built dateTime equals another only with the same wall time and offset.
    - `IppPrinterCapabilities` and `CupsQueue` leave such values out, as if not sent (`printer-is-accepting-jobs`
      then defaults to true, as when missing), and name them in `MalformedAttributes`.
  - **`IppValue.Raw` is for tags this library doesn't interpret:** for any other tag it throws `ArgumentException`,
    pointing to the tag's factory or `FromBytes`. Before, `Raw(IppTag.Keyword, …)` made a value that wasn't
    string-typed and never equalled its own read-back.
  - **DNS-SD discovery never replaces bytes:** names and TXT strings were decoded with U+FFFD, so two printers whose
    names differed only in such bytes became one.
    - `DiscoveredPrinter.InstanceName` shows a byte that isn't valid UTF-8 as `\DDD` (DNS presentation form), and
      `HostName` is in presentation form (`\.`, `\\`, `\DDD`). The follow-up queries name the exact bytes.
    - A TXT value that isn't valid UTF-8 is left out of `Txt`; every value's exact bytes are in `TxtBytes`.
    - What wasn't valid is named in `DiscoveredPrinter.InvalidTextFields`.
  - **The spool envelope never replaces bytes:** a title, user name, tenant, paper name or media type holding a lone
    surrogate is refused when the envelope is written (`InvalidOperationException`, naming the field), instead of
    being written as U+FFFD; text that isn't UTF-8 makes the envelope corrupt (`InvalidDataException`) instead of
    reading as U+FFFD. Valid text, surrogate pairs included, is written exactly as before.
- **D-691 (Audit B's re-check of r10): seven smaller "kept or flagged" gaps.**
  - **Out-of-band IPP values that carry data keep it.** A no-value, unknown or unsupported value with bytes (RFC 8010
    says they are empty) read as empty and was written back with 0 bytes. It now keeps its bytes, writes them back, and
    is flagged (`IsWellFormed` false, `MalformedAttributes`, refused by `RejectMalformedValues`). Empty ones are as
    before.
  - **`IppValue.DateTime(...)` refuses what it can't carry.** A value finer than a tenth of a second (10:00:00.123)
    was sent as 10:00:00.1 without a word; it is now refused (`ArgumentException`); round it first. To echo a value
    read from the wire (a leap second included), reuse it or use `FromBytes`.
  - **One form for every printer name.** A name holding the text "\255X" and one holding the byte 255 then "X" both
    showed as `\255X`. `InstanceName` now always writes a backslash as `\\`, so the first shows as `\\255X` and the
    second as `\255X`. A name with no backslash is shown as before.
  - **A queue path that isn't UTF-8 keeps its bytes in the URI.** When TXT `rp` wasn't UTF-8, `Uri` used "/", the
    wrong queue, and `ToSavedPrinter` saved it. `Uri` now uses rp's exact bytes, percent-encoded (lossless), for
    example `ipp://10.0.0.8:631/q%FF/`. (D-711 applies the same encoding to a text path: see above.)
  - **Names that differ only in non-ASCII case stay two printers.** Names were matched with `ToLowerInvariant`, so
    "Café" and "CAFÉ" became one printer. Like DNS (RFC 4343), only A-Z are now matched without case; "Lab" and "LAB"
    are still one. TXT keys are lowered the same way: "TY" is "ty", and "ÉTAT" is "État".
  - **A 64-byte PWG text field with no NUL is flagged, and written back.** It read as a valid 64-character string but
    couldn't be written back (at most 63). It isn't a valid C string, so it now reads as null, named in
    `InvalidTextFields`, and is written back with the same 64 bytes. A string built in code still has at most 63.
  - **Wording:** the PWG writer's refusal now says "A PWG Raster MediaType is US-ASCII…" (it said "An IPP PWG
    Raster…"), and the `ReadAll` total entry above now says what the default does and doesn't stop.
- **D-778 (Audit B's re-check of r16): wording only.** The D-749 text said the warning comes on printers that list "only
  PWG Raster or URF". It comes on printers that list PWG Raster but not application/pdf. A printer that lists only URF
  gets a failed job, not a warning: Print has no URF route (see D-749 below, now corrected).
- **D-749 (Audit B's re-check of r15): wording only.**
  - The fallback warning begins "Sent to the … route", not "Printed by", so it stays true when that route then fails.
  - **It is routine on many IPP printers, not only for a damaged glyph.** With `IppRoutes.CreateRouter` the PDF route
    is passed over whenever the printer lists PWG Raster but not application/pdf (as many IPP Everywhere and AirPrint
    printers do), the fonts aren't known to be embedded, or the document isn't a PDF. On such a printer every job carries
    "Sent to the Raster route; the earlier route couldn't print the job: PdfAsIs: the printer does not list
    application/pdf." That is true each time; it never fails a job, and a caller can filter it by its code.
    A printer that lists only URF (some AirPrint-only devices) is different: Print has no URF route, so both IPP
    routes are passed over and the job fails with "No print route can print this job: …", naming both reasons; no
    warning is raised, because nothing is sent (D-778).
  - **Two edge cases, now documented** (Print's own routes do neither): a route that runs a router of its own reports
    the inner fallback, not the outer one; and a route whose own result already holds a `RouteFallback` warning keeps
    it, and the router doesn't add another.
  - **No nuget.org (D-728):** the Print docs no longer name nuget.org as a future home for Chuvadi.Pdf. Releases stay
    GitHub release assets, taken through a local feed.
- **D-719 (the coordinator's lean, for Arun): a route fallback is a warning.** When `PrintRouter` passes over a route
  and prints on a later one (for example the Raster route after the Windows queue's XPS check refused a page), the job
  now carries a `RouteFallback` warning, first in `PrintResult.Warnings`/`WarningDetails`, the audit event and the
  hub's record: "Sent to the Raster route; the earlier route couldn't print the job: PageDescription: Page 2: …".
  A private job names the routes only, as its audit route column does. Before, the fallback was only in
  `PrintRouteResult.Decision` and the audit's route column, so a caller reading the warnings never learned of it. A
  job printed on the first route, or printed directly, is unchanged. A hub or agent before r15 that reads a record
  with this code keeps the warning's message and drops the typed details, as for any code it doesn't know.
- **D-711 (Audit B's re-check of r12): one form for every queue path in a printer's URI.** r12 percent-encoded rp
  only when its bytes weren't UTF-8, so the text "q%FF" and the bytes q FF both gave `/q%FF`, and a text path with a
  space or "#" went in raw (not a valid URI). `DiscoveredPrinter.Uri` (and `ToSavedPrinter`) now always uses rp's
  exact bytes, percent-encoded: printable ASCII path characters as they are, every other byte as %XX. The text "q%FF"
  is `/q%25FF`, "a b" is `/a%20b`, "Büro" is `/B%C3%BCro`; an ordinary queue such as `ipp/print` is unchanged.
- **D-697 (Audit B's re-check of r11, and Rule 5 item 15 (b), the coordinator's lean, for Arun).**
  - **XPS glyph text it can't carry no longer refuses the page; the page prints as vector and the job says so.** r11
    refused such a page, which sent it to raster with all its searchable text lost, and showed only in the route, not
    in `Warnings`. Now the glyphs print, only that line's text is left out, and the job warns `ContentApproximated`
    ("Page 2: the searchable text of glyph run 3 is left out of the XPS …"), naming pages and runs, never the text.
    The new `XpsWriter.TextLeftOut(page)` says which runs and why.
  - **A glyph without text beside glyphs with text is reported the same way.** Such a line was written without its
    known text without a word (by design since G2); it still is, but the job now warns. A run with no text at all
    isn't reported: there is nothing to lose.
  - **A token can't start with U+FEFF.** `SetToken` accepted it, and it read back without that character (as a byte
    order mark). It is now refused, like whitespace at either end; inside a token it is fine.
  - **The audit's warnings column splits back exactly.** Warnings were joined with "; ", so `["a; b", "c"]` and
    `["a", "b; c"]` were written the same. A ";" inside a warning is now written `\u003B`, and the new
    `FileAuditSink.UnescapeWarnings(column)` gives back the exact list. Warnings without ";" are written as before.
- **D-680 (the coordinator's lean, for Arun): the rest of Print's text writers never replace a character.**
  - **The audit log keeps every character.** `FileAuditSink` turned tab, CR and LF into spaces and wrote a lone
    surrogate as U+FFFD. It now escapes each text column reversibly: a backslash is `\\`, a tab `\t`, CR `\r`, LF
    `\n`, and a lone surrogate `\uD800` (its code). The new `FileAuditSink.Unescape(column)` gives back the exact
    text. Text without these characters is written as before. **A backslash is now doubled**, so a Windows user
    "DOMAIN\user" appears as "DOMAIN\\user" in the file.
  - **The agent's token file is read strictly.** `FileAgentCredentialStore.GetToken` refuses a file whose bytes
    aren't UTF-8, with `InvalidDataException` naming the file and the offset, instead of reading U+FFFD; a leading BOM
    and whitespace around the token are still fine. `SetToken` refuses a token holding a lone surrogate, or whitespace at
    either end (it wouldn't read back the same). `TokenAgentAuthenticator.Hash` refuses a lone surrogate
    (`ArgumentException`), and `Authenticate` fails such a token instead of hashing it through U+FFFD.
  - **The XPS writer refuses glyph text it can't carry, up front.** Text holding a lone surrogate or a character XML
    can't hold (a control character other than tab, CR and LF, U+FFFE, U+FFFF) made the writer leave that run's
    `UnicodeString` out without a word, so the page printed but its text couldn't be found or copied. `CanWrite` now
    refuses such a page with the reason ("glyph text that holds a lone surrogate (U+D800 at index 2) …"), so the
    Windows queue route passes over it with that reason, as for anything else XPS can't hold. Tab, CR and LF in glyph
    text, which were left out too, are now kept. (D-697 replaces the refusal: see above.)
  - **The hub's and agent's JSON never writes U+FFFD.** A job title, user, tenant or any other string holding a lone
    surrogate is refused with `JsonException` when written (System.Text.Json would write U+FFFD, and no strict reader
    reads an escaped lone surrogate back). Every other string is written exactly as before.
- **Spool envelope format v5** for a non-PDF job, a job with a switch off, or a job with a page-changing option off its
  default; agents before 1.0.0 refuse it. Every other job is written as before (v2, v3 or v4), byte for byte.

- **Every PWG Raster page header starts with "PwgRaster" (D-864).** PWG 5102.4 §4.3.2.1 requires bytes 0-63 of each
  page header to hold "PwgRaster", NUL-padded; `PwgRasterWriter` left them zero. A real CUPS 2.4.7 queue then took the
  stream for CUPS Raster, and its filters failed ("Unsupported raster data"), and an IPP Everywhere printer may refuse
  it the same way. `IppPrinterTarget` sends this writer's output, so raster jobs to IPP printers carry the field now.
  Every other header byte is unchanged. `PwgRasterReader` reads a stream with or without it, as before.

### Added

- G1: `PrintJob.FromDocument(bytes | stream | path, mediaType[, settings])`, `PrintJob.MediaType`, `DocumentBytes` and
  `IsPdf`; the `MediaTypes` helper; `IPageRasterizer.CanOpen(mediaType)` and `IVectorPageSource.CanOpen(mediaType)`
  (default interface members: true for PDF only); `RasterRoute.RasterSkip(job)`; `SpoolEnvelope.MediaType`.
- N1: `DocumentSubmission.IncludeAnnotations`, `IncludeFormFields`, `VectorOpenOptions` and `RequireAllContent`;
  `VectorOpenOptions`; `IVectorPageSource.SupportsContentOptions` and `Open(document, options)` (default interface
  members); `WindowsXpsPrinterTarget.CanPrint` and `SaveXps` overloads with options;
  `SpoolEnvelope.IncludeAnnotations` and `IncludeFormFields`.
- G2: `VectorGlyph(glyphId, x, y, advance, text, clusterGlyphCount)` and `VectorGlyph.ClusterGlyphCount`.
- **D-514 typed warnings:**
  - `PrintWarning` (`Code`, `Severity`, `Message`, `Pages`), with the factories `DuplexNotSupported` and
    `ColorNotSupported`.
  - `PrintWarningCode`: `PagesMissing`, `PageClipped`, `DuplexNotSupported`, `ColorNotSupported`,
    `ContentApproximated`, `ContentLeftOut` and `SettingApproximated` (D-516). Names are stable; values are only added
    at the end.
  - `PrintWarningSeverity`: `ContentLoss` and `Approximation`.
  - `PrintWarningCollector`, the folding every route uses.
  - `PrintResult.WarningDetails` and `PrintAuditEvent.WarningDetails`, in the same order as `Warnings`.
  - `DocumentSubmission.ReportWarning` and `ReportedWarnings`; `PrintJobContext.ReportWarning` and `ReportedWarnings`
    (D-516), so a raster target can report too; `PrintWarningCollector.AddReported`, which leaves out a target's
    warning whose code the job already raised.
  - `IVectorDocument.GetPageWarnings` and `IRasterDocument.GetPageWarnings` (default interface members, reporting
    nothing).
  - The remote audit record's `WarningCodes` and `WarningPages`.
  - `SpoolEnvelope.MarginReference`, `RenderDpiX`, `RenderDpiY`, `Monochrome`, `MonochromeThreshold`, `AntiAlias`,
    `CopyHandling` and `DocumentFonts`.
- D-525: `PrintJobContext.UserName`, `PrintWarningCollector.AddMissingPages(...)`, and `requestingUserName` on
  `IppClient.PrintJobWithReply(...)`.
- D-520: `IppClient.PrintJobWithReply(...)`, which returns `IppJobReply` (`JobId`, `Status`,
  `UnsupportedAttributes`); `PrintJob(...)` is unchanged. `StoredJob.Warnings` and `StoredJob.WarningCodes`.
- D-625: `IppValue.IsValidText`, `IsStringTyped`, `TryGetString(out string?)`, `GetBytes()`, `GetLanguageBytes()`,
  `FromBytes(tag, bytes)` and `FromBytes(tag, languageBytes, textBytes)` (to echo a value exactly);
  `IppReadOptions` (`RejectInvalidText`), with `IppMessage.Parse(data, options, out length)` and
  `IppMessage.ReadFrom(stream, maxBytes, options, out trailingData)`; `IppAttributeGroup.InvalidTextAttributes()`,
  `IppPrinterCapabilities.InvalidTextAttributes` and `CupsQueue.InvalidTextAttributes`;
  `PwgRasterReader.MaxPagePixelBytes` and `DefaultMaxPagePixelBytes`.
- D-680: `FileAuditSink.Unescape(column)`.
- D-697: `FileAuditSink.UnescapeWarnings(column)` and `XpsWriter.TextLeftOut(page)`.
- D-719: `PrintWarningCode.RouteFallback` (added at the end; earlier values unchanged).
- D-663: `PwgRasterReader.MaxTotalPixelBytes` and `DefaultMaxTotalPixelBytes`; `PwgPageHeader.MediaTypeBytes`,
  `PageSizeNameBytes` and `InvalidTextFields`; `IppValue.IsWellFormed`; `IppValue.GetBytes()` and
  `FromBytes(tag, bytes)` for boolean and dateTime; `IppReadOptions.RejectMalformedValues`;
  `IppAttributeGroup.MalformedAttributes()`, `IppPrinterCapabilities.MalformedAttributes` and
  `CupsQueue.MalformedAttributes`; `DiscoveredPrinter.TxtBytes` and `InvalidTextFields`.
- G3: `VectorFont(data, name, faceIndex)`, `VectorFont.FaceIndex`, `GetFaceData()` and `TryGetFaceData(...)`.
- D-508: `IPageRasterizer.Open(document, mediaType)` (a default interface member: it opens what `CanOpen` accepts
  through `Open(document)`). The job now opens its rasteriser with its media type, so one rasteriser can open several
  formats.
- D-508: `VectorElement.NavigateUri` (an absolute `Uri`, or null), written as `FixedPage.NavigateUri` in XPS, so links
  stay clickable in an XPS file. Paper and rasters cannot hold a link.
- Docs: ROUTING.md, DELIVERY-MODES.md and BROWSER-PRINTING.md in `docs/Chuvadi.Print` (Phase 7).

## 1.0.0-rc.8 (2026-12-08)

All four packages move to 1.0.0-rc.8. Every route reports the pages, impressions and sheets it really sent, and
reports a count it does not know as `null`, never 0 (D-451). The Windows queue (XPS, vector) route reported 0 pages for
a job it had printed, because a document target had no way to hand its count back. **Rule 5: the count properties
change type** (below).

**Upgrading from 1.0.0-rc.6:** 1.0.0-rc.7 was never released, and everything in it ships in this release. Its
changes are summed up under "Also in this release" at the end of these notes, and given in full under 1.0.0-rc.7 in
`src/Chuvadi.Print/CHANGELOG.md`. Two of them change the default output.

### Changed (Rule 5, breaking at source and binary level)

- **`PrintResult.PagesPrinted`, `ImpressionsPrinted` and `SheetsPrinted` are `int?`**, and so is
  **`PrintAuditEvent.PageCount`**. `null` means "not known"; 0 means nothing was sent. Code that reads them as `int`
  needs `?? 0`, `.Value` or a null check, which is the point: an unknown count can no longer pass for 0.
- **`PrintJob.SubmitTo`** takes the counts from the target's report (below). A target that does not report leaves
  `PagesPrinted` at the selected pages when a rasteriser counted them, and `null` otherwise (was 0); impressions and
  sheets are then `null` (were 0). A job that fails or is cancelled before reaching the target reports 0 for all
  three. One that fails inside the target keeps what the target reported, else `null` (was 0).
- **`PrintJob.PrintTo`** (raster): the audit event's `PageCount` is the pages actually sent, the same as
  `PagesPrinted`. It was the selected pages even when the job failed part way.
- **`FileAuditSink`** leaves the page-count column empty for `null`. Columns and their order are unchanged.
- **Remote JSON** (`StoredJob`, `StatusReport`, `AuditRecord`): the counts are `int?` and a `null` is left out, as
  every null already is. Old files and messages, which always hold numbers, read back as those numbers. A reader older
  than rc.8 reads a missing count as 0, as before.
- **`PrintResult.Failed` and `Cancelled`** leave the counts `null`; **`Printed(jobId, pages)`** sets the pages and leaves
  impressions and sheets `null`.

### Added

- **`DocumentSubmission.ReportPrinted(int? pages, int? impressions, int? sheets)`**, for an `IDocumentTarget` to say
  what it sent (negative counts throw; the last call wins), with `Reported`, `ReportedPages`, `ReportedImpressions`,
  `ReportedSheets`, and `SelectedPageCount` (the pages the settings select when the page count is known).

### Fixed

- **`WindowsXpsPrinterTarget`** reports exact pages, impressions and sheets, counted from the same plan that built the
  XPS: copies the queue makes are not counted, and on a queue that prints one side every side is a sheet. Through
  `WindowsQueueRoute` (and Chuvadi.Print.Pdf.Vector) a two-page job now reports 2, not 0.
- **`IppDocumentTarget`** (IPP / CUPS as-is) reports the selected pages when the page count is known and the printer
  honours page-ranges (or every page is wanted), and `null` otherwise. Impressions and sheets are `null`: the printer
  lays the document out itself.
- **`RawSocketTarget` and `WindowsRawPrinterTarget`** report the whole document's page count when it is known: raw
  delivery ignores the page selection, so the selection would be a wrong number. Otherwise `null`.

### Not changed

- The raster routes' counts (`PrintTo`), the agent's progress reports, and the audit page count of 0 for a job that
  never reached a printer (no usable route, a job the agent refused). Chuvadi.Print.Pdf.Raster 0.2.2 and
  Chuvadi.Print.Pdf.Vector 0.1.0 read no counts and keep their versions; built in this tree they depend on rc.8.

### Fixed on paper (D-456: Arun's check on an HP Ink Tank over IPP)

- **Rule 5: the IPP raster route lays pages out inside the printer's real edge.** `IppPrinterTarget` took the
  smallest value of each `media-*-margin-supported` list as the printer's hard margin. A printer that can print
  borderless lists 0 there, so with rc.7's default margins (`Margins.None`) the page was laid out to the sheet edge,
  then printed with the printer's normal edge and cut off on all four sides. Now the margins come from the printer's
  media for the paper (and tray and media type): `media-col-ready`, then `media-col-database` (bordered entries), then
  `media-col-default`, then the smallest non-zero listed value, then 0. Output changes on printers that list 0; on a
  printer that lists one non-zero value it is unchanged.
- **Rule 5: a raster job asks for its margins.** When the printer lists the `media-*-margin` members in
  `media-col-supported`, the job sends `media-col` (size, name, tray and type when set, and the four margins) instead
  of `media`, so the printer prints exactly the area the layout used. Otherwise `media` as before. A document sent
  as-is is unchanged unless it asks for borderless.
- **Rule 5: a busy printer is waited for.** `IppPrinterTarget` and `IppDocumentTarget` threw "The printer is not
  accepting jobs." as soon as `printer-is-accepting-jobs` was false, which some printers report while they finish
  the previous job, so a second job straight after a first always failed. Now they wait up to the new
  `AcceptJobsTimeout` (default 5 minutes), polling every `PollInterval`, before the job and again when the printer
  answers it with `server-error-busy` or `server-error-not-accepting-jobs` (the job is sent again from its start).
  The wait honours the cancellation token. A paused, shut-down or deactivated printer still fails at once, and the
  message now names the state reasons. `TimeSpan.Zero` keeps the old behaviour.
- **Rule 5: the IPP routes skip a printer only when waiting cannot help** (paused, shut down, deactivated, or the
  target's `AcceptJobsTimeout` is zero); a busy printer is waited for instead of being passed over.
- **Rule 5: `IppPrinterTarget` passes the job's cancellation token to the Print-Job** and to `WaitForCompletion`,
  which had none, so cancelling `PrintTo` also stops a job while it is being sent.

### Added (D-456)

- `IppJobOptions.Borderless` (default false): borderless printing when the printer offers it for the paper and accepts
  margins in a job; otherwise noted in `LastApproximations` (refused when `Strict`).
- `IppPrinterCapabilities.MarginsFor(paper, source, type, borderless)`, `MediaColDatabase`, `MediaColReady`,
  `MediaColDefault`, `MediaColMembers`, `SupportsMediaColMargins` and `RequiresOperator`; the new
  `IppMediaColEntry`, `IppMarginChoice` and `IppMarginOrigin`; `IppJobTicket.LayoutMargins`.
  `MinimumMargins` stays, documented as not the edge to lay out with.
- `IppPrinterTarget.AcceptJobsTimeout` / `WithAcceptJobsTimeout` and `LastMargins`;
  `IppDocumentTarget.AcceptJobsTimeout` / `WithAcceptJobsTimeout`.
- `PrintJobContext.CancellationToken`: the token given to `PrintTo`, for targets that wait in `StartJob` or `EndJob`.
- ManualTests: `--ipp-info <uri>` prints the printer's state, its reported margins and the margins Chuvadi uses,
  without printing. `--rc7-paper` prints that report before any job and sends each sheet only when the printer has
  accepted and finished the one before.

### Also in this release: 1.0.0-rc.7 (never released)

Fixes for Audit B's D-408 re-check (D-436). The full entry is under 1.0.0-rc.7 in `src/Chuvadi.Print/CHANGELOG.md`.

- **Rule 5, two defaults change.** Settings set explicitly print exactly as before.
  - **`PrintSettings.Margins` defaults to `Margins.None`** (the printer's own unprintable edge) instead of
    `Margins.Default` (0.5 inch). An A4 page on A4 paper now fills the sheet up to the printer's edge instead of
    printing at 87.9 % (P-01).
  - **`PrintSettings.AutoRotate` defaults to true.** A landscape page on portrait paper is turned instead of printing
    unturned at 62 % (P-02). On the as-is IPP and CUPS routes the default job leaves the orientation to the printer.
  - **To keep the old output:** `WithMargins(Margins.Default).WithAutoRotate(false)`. Spool files from earlier versions
    print as before.
  - **As-is IPP and CUPS notes:** "margins are chosen by the printer" appears only for margins other than the default,
    and "auto-rotate is chosen by the printer" is gone, so a default strict job carries no note.
- **`PrintResult.Warnings` and `PrintAuditEvent.Warnings`** (P-10): a page selection that names pages past the last page
  prints what exists and says so, for example "Pages 4, 7 are past the last page (3) and were not printed."
  `FileAuditSink` writes warnings as a new last column only when there are some, and `AuditRecord.Warnings` carries them
  from agent to hub.
- **`PrintResult.EnsureSuccess()` and `PrintFailedException`** (P-05) turn a failed or cancelled result into an
  exception for callers who want one.
- **Docs:** GUIDE and the vector target docs name `PdfVectorPageSource` (Chuvadi.Print.Pdf.Vector) as the PDF source
  (P-06). Four unused Windows constants were removed (P-11, P-12), with no public change.

## 1.0.0-rc.7 (not released; included in 1.0.0-rc.8)

All four packages move to 1.0.0-rc.7. Fixes for Audit B's D-408 re-check (D-436): the default settings now print the
way a PDF viewer's "Fit" does, a page range past the last page is reported, and a failed print can be turned into an
exception. **Rule 5: two defaults change** (below). Settings set explicitly print exactly as before.

### Changed (Rule 5, output change for callers that use the defaults)

- **`PrintSettings.Margins` defaults to `Margins.None`** (the printer's own unprintable edge; on each edge the layout
  uses the larger of the margin and the device's hard margin), instead of `Margins.Default` (0.5 inch). An A4 page on
  A4 paper printed at 87.9 %; it now fills the sheet up to the printer's edge (100 % on PDF, XPS and image files)
  (Audit B P-01).
- **`PrintSettings.AutoRotate` defaults to true**, instead of false. A landscape page on portrait paper printed
  unturned at 62 %; it is now turned, and with the new margins fills the sheet (Audit B P-02). On the as-is IPP and
  CUPS routes the default job therefore leaves the orientation to the printer (`orientation-requested` "none", or
  nothing), which turns landscape pages itself (D-289).
- **To keep the old output:** `WithMargins(Margins.Default).WithAutoRotate(false)`.
- **`Margins.Default` keeps its name and value** (0.5 inch), so code that uses it compiles and prints as before; its
  doc comment says it is no longer the default.
- **Spool files written by earlier versions print as before:** every envelope version records the margins, and a
  version 1 envelope (no AutoRotate field) reads as AutoRotate off.
- **As-is IPP and CUPS route notes** (`LastApproximations`, and what a strict job refuses):
  - "margins are chosen by the printer" now appears only when margins other than the default (`Margins.None`) are
    asked for;
  - "auto-rotate is chosen by the printer" is gone: leaving the orientation to the printer is exactly what
    AutoRotate asks for (D-436). So a default job, strict or not, carries no note.

### Added

- **`PrintResult.Warnings` and `PrintAuditEvent.Warnings`** (read-only lists, empty by default; Audit B P-10). A page
  selection that names pages past the last page now says so: `Range("1-4, 7")` on a 3-page document prints 1 to 3,
  as before, with "Pages 4, 7 are past the last page (3) and were not printed." Ranges, lists and `Current(n)` are
  checked; `All`, `Odd`, `First(n)` and the like never name a missing page. For `SubmitTo` the check needs the page
  count (a rasteriser on the job). Warnings hold page numbers only, so private jobs keep them. `FileAuditSink` writes
  them as a new last column, only when there are warnings (lines without warnings are unchanged), and the remote audit
  record (`AuditRecord.Warnings`) carries them from agent to hub.
- **`PrintResult.EnsureSuccess()`** and **`PrintFailedException`** (Audit B P-05): `EnsureSuccess` returns a printed
  result, throws `PrintFailedException` (message = the error, `Result` = the result) for a failed one or one that
  never printed, and `OperationCanceledException` for a cancelled one. Nothing changes for callers that don't call it.

### Docs

- GUIDE: the defaults table and a paragraph on the new defaults; `EnsureSuccess` and `Warnings`; the vector target
  section names `PdfVectorPageSource` (Chuvadi.Print.Pdf.Vector) as the PDF source (Audit B P-06).
- `WindowsXpsPrinterTarget`'s doc comment and the Print.Windows README name it too.
- WINDOWS-VERIFICATION: step 5 Print 490; new section D6 (the paper check for the new defaults).

### Internal

- Four unused Windows constants removed (`OffsetTTOption`, `OffsetFormName`, `ERROR_FILE_NOT_FOUND`,
  `ERROR_INVALID_PRINTER_NAME`; Audit B P-11, P-12). No public change.

## 1.0.0-rc.6 (2026-11-24)

All four packages move to 1.0.0-rc.6. A security release (D-406, D-410): four kinds of input that could crash a
process or fill its memory with the defaults now fail with an ordinary exception instead. Valid input gives exactly
the results it gave in rc.5.

### Security

- **IPP collections nested too deep** (SEC-09, Chuvadi.Print.Ipp). A printer reply of 320 KB with 20,000 nested
  collections overflowed the stack and ended the process.
  - Reading (`IppMessage.Parse`, `ReadFrom`, and so every printer reply, the CUPS queue list and saved capabilities)
    now refuses collections nested more than 32 deep: `IppFormatException` "IPP collections are nested more than
    32 deep.". Through `IppClient` it arrives as `IppException` "The printer sent an invalid IPP response: …", and
    `IppCapabilityCache.LoadFrom` ignores such saved capabilities, as it ignores any it can't decode.
  - Writing has the same limit (`InvalidOperationException`), so a collection that contains itself fails instead of
    overflowing the stack.
  - Printers nest 2 to 4 deep (`media-col`, `media-size`, `media-col-database`). The limit is fixed.
- **IPP responses of any size** (Chuvadi.Print.Ipp). `IppClient` read a whole response into memory, so a broken or
  hostile printer could send gigabytes.
  - New `IppClientOptions.MaxResponseBytes`, default 16 MB (16,777,216 bytes), settable from 1 byte to
    `Array.MaxLength`. A longer response fails with `IppException` "The printer's response is larger than N bytes
    (IppClientOptions.MaxResponseBytes).", before more is read; a declared length over the limit fails before
    anything is read. The client's `Timeout` still covers the whole exchange, body included.
  - New `IppMessage.ReadFrom(Stream, long maxBytes, out byte[])` for reading IPP from outside with a limit
    (`IppFormatException` "The IPP message is longer than N bytes."). The existing `ReadFrom(Stream, out byte[])` is
    unchanged.
- **An unknown attribute-group tag** (P-04, Chuvadi.Print.Ipp). A reply whose group delimiter was 0x00 gave
  `ArgumentOutOfRangeException` from `IppAttributeGroup`, and through `IppClient` it escaped as that. It is now
  `IppFormatException` "Unknown IPP attribute-group tag 0x00.", so through `IppClient` it is the usual `IppException`
  "The printer sent an invalid IPP response: …". The reserved delimiters 0x0B to 0x0F are read as before. A mutation
  fuzz of a million replies now gives only `IppFormatException`.
- **Spool lengths** (P-03, Chuvadi.Print). A 14-byte spool file made `PrintJob.LoadSpool` allocate 2 GB.
  - `LoadSpool` and `SpoolEnvelope.Deserialize` / `FromArray` check a declared length against what the file, array or
    stream actually holds before allocating anything ("Truncated spool envelope."), and read a stream that can't
    seek in chunks, so memory grows only with bytes that arrive.
  - The PDF length inside the body is checked the same way ("Truncated PDF payload."). The checksum doesn't guard
    against a crafted length, because anyone can compute it.
  - A body that is corrupt in any other way (a page selection, number or setting that doesn't parse) now always
    gives `InvalidDataException` "Corrupt spool envelope body.", with the cause as the inner exception. Before, some
    gave `FormatException`, `ArgumentException` or `OverflowException`.
  - The envelope format is unchanged (versions 1 to 4).
- **Page ranges expanded in full** (P-03b, Chuvadi.Print). `PageSelection.Range("1-2147483647")`, from a user's page
  range or from a spool, took 4 GB and then failed with `OutOfMemoryException`.
  - A range is now kept as its intervals and listed only up to the document's page count in `Resolve`, so it costs
    no more than the document's pages. `Resolve`'s results, `ToCanonicalString` and the error messages are
    unchanged.

### Docs

- GUIDE: the limits above, and a note that `PrintHubMessageHandler` reads each request body whole, so the web host's
  request size limit applies (Kestrel's default is 30 MB).
- WINDOWS-VERIFICATION: step 1 names the real clone folder and rc.6; step 5 Print 458; step 13 describes the 1.0.0
  release commit for all four packages.

## 1.0.0-rc.5 (2026-11-13)

All four packages move to 1.0.0-rc.5. Two privacy changes (D-349, decided in D-355), for documents that must exist
only on paper (Anjal's recovery sheet). Everything is opt-in; without the new settings every job, file, message and
audit line is as in rc.4.

- **Memory-only agent jobs** (S1, Chuvadi.Print.Remote; new API): `PrintAgentOptions.JobStorage`
  (`AgentJobStorage.Disk`, the default, or `Memory`), `MemoryJobLimit` (default 256 MB, at most
  `PrintAgentOptions.MaxMemoryJobLimit`).
  - With `Memory`, the job is downloaded into memory, resumed there after a dropped connection, its SHA-256
    checked, printed from memory, and the buffers the agent owns are cleared afterwards. No `.cvpr` or `.partial`
    file is written. Clearing is best effort: .NET can copy managed memory, and a rasteriser or target may keep its
    own copies.
  - The journal is kept (D-355), so a job is still never printed twice after a crash, but its entries are written
    without the job title. The report to the hub still carries the title, unless the job is private.
  - A job larger than `MemoryJobLimit` fails ("The payload could not be downloaded: The job is N bytes; this agent
    keeps jobs in memory and takes at most M (PrintAgentOptions.MemoryJobLimit).") and is not written to disk.
  - The target decides the rest: `IppDocumentTarget` never writes the document to disk; `IppPrinterTarget` needs
    `IppSpoolMode.Memory`; Windows and CUPS queues write their own spool files.
- **Private jobs** (S2, core, Remote, Windows; new API): `PrintSettings.Private`, `PrintSettings.PrivateJobName`
  ("Chuvadi job", D-355), `PrintJob.WithPrivate`, `PrintHubOptions.PrivateJobs` and `PrintAgentOptions.PrivateJobs`
  (every job on that hub or agent is private).
  - Targets get "Chuvadi job" as the job name instead of the title (`PrintJobContext.DocumentTitle` and
    `DocumentSubmission.DocumentTitle`): IPP `job-name`, and the Windows spooler's document name for GDI, XPS and raw
    jobs. `WindowsXpsPrinterTarget.PrintPages` uses it for private settings even when called with a title.
  - Audit events carry no `DocumentTitle`: `PrintTo`, `SubmitTo`, the router's own events, and the agent's and hub's.
  - The spool envelope carries no title. The hub drops the title of a private job even from an envelope built by
    hand, so it is not in the job record, `FileJobStore`, the lease, the hub audit or the agent's journal.
  - **Errors (D-375):** a private job's audit `Error` keeps only the error's type and code
    (`PrintAuditEvent.ErrorCode`, for example "IOException (0x80131620)"), never the message, so nothing identifying
    such as a file path is recorded. A failure without an exception records `PrintAuditEvent.PrivateErrorText`, and
    a job no route can print records "No print route can print this job (details withheld for a private job)." The
    router's `Route` text keeps the route kinds without the skip reasons. On an agent, the report to the hub carries
    the same code, so the hub's job record holds no message either. `PrintResult.Error`, returned only to the app
    that printed, keeps the full message.
  - The document's bytes never went to an audit sink, a log callback or a journal; tests now hold that for private
    jobs.
- **Spool envelope version 4**: written only for a private job (`SpoolEnvelope.CurrentVersion` is now 4). It adds
  one options byte (bit 0 = Private; other bits are refused). Agents before 1.0.0-rc.5 refuse it, so a private job
  is never printed by an agent that would record its title. Jobs with printer defaults are still version 3, and
  every other job version 2, byte for byte as before.
- **ManualTests**: `--xps-private` for the Windows queue options (WINDOWS-VERIFICATION step 11o). The spool-version
  group also checks version 4 for a private job.
- **Tests**: Print 420 (was 393): private jobs, private errors and memory-only agent jobs (27).

## 1.0.0-rc.4 (2026-11-12)

All four packages move to 1.0.0-rc.4 (D-326). Printer defaults (L3, D-235, D-257), auto-rotation on the as-is
route (D-288, D-289), and one printer list for local and remote CUPS servers (P3 option B). Two approved changes to
existing behaviour, listed first.

- **AutoRotate on the as-is IPP and CUPS route** (D-289 option A, output change; Chuvadi.Print.Ipp): with
  `PrintSettings.AutoRotate` set and `Orientation` portrait, `IppDocumentTarget` (and so the PdfAsIs and CUPS routes)
  no longer sends `orientation-requested` 3 (portrait). It sends 7 ("none") when the printer lists 7 in
  `orientation-requested-supported`, and otherwise leaves the attribute out, so the printer or CUPS turns landscape
  pages itself. Forcing portrait stopped that: on a CUPS driverless queue the landscape page printed upright and cut
  off (Arun's lp test, HP Ink Tank 410). The approximation "auto-rotate is chosen by the printer" stays, and is now
  true. Unchanged: the ticket with `AutoRotate` off, a landscape or reversed orientation (still sent as set),
  `print-scaling`, and the raster routes.
- **CUPS-Get-Printers asks for three more attributes** (Chuvadi.Print.Ipp): `printer-type`, `printer-uuid` and
  `device-uri`, for the new `CupsQueue` properties below. The same queues come back, in the same order, with the
  same values in the existing properties.
- **Printer defaults** (core, Ipp, Windows; new API): `PrintSettings.PrinterDefaults`, a flags enum
  `PrinterDefault { None, Paper, Duplex, Color, Copies }`, and `PrintJob.WithPrinterDefaults`. A flagged setting is
  not sent, so the printer applies its own default:
  - IPP: the ticket leaves out `media`/`media-col` size (a tray or media type is still sent in `media-col`),
    `sides`, `print-color-mode`, or `copies` and `multiple-document-handling`.
  - Windows: the DEVMODE keeps the driver's paper (and form name), duplex, colour, or copies and collation, in
    `WindowsPrinterTarget` and in the XPS PrintTicket of `WindowsXpsPrinterTarget`. A flagged paper is not matched, so
    `PaperMatching.ExactOnly` cannot fail on it.
  - When Chuvadi.Print lays out the pages, it uses the printer's default: new `PrintTargetCapabilities.DefaultPaper`,
    `DefaultDuplex`, `DefaultColor` and `DefaultCopies`, filled by `IppPrinterTarget` (from `media-default` or
    `media-col-default`, `sides-default`, `print-color-mode-default`, `copies-default`; new
    `IppPrinterCapabilities.DefaultMedia`, `DefaultMediaSize`, `DefaultSides`, `DefaultColorMode`, `DefaultCopies`,
    `DefaultPaper`, `DefaultDuplex`, `DefaultColor`) and by the Windows targets (from the driver's default DEVMODE;
    new `WindowsPrinterCapabilities.DefaultPaper`, `DefaultDuplex`, `DefaultColor`, `DefaultCopies`). "auto" colour
    is not a default; driver "monochrome" is `Grayscale`.
  - `PrintSettings.ResolvePrinterDefaults(capabilities, notes)` does the replacement; `PrintJob.PrintTo`,
    `PrintJob.Plan` and the XPS target use it.
  - When the printer reports no default (L3.4 option A, D-257), the job is laid out with the `PrintSettings` value,
    nothing is sent, and the audit says so. The job is not failed, and `IppJobOptions.Strict` does not count it.
  - Copies (L3.5): one set is produced; the printer's own number of copies applies. Where Chuvadi.Print would make
    the copies itself, the flag means one copy.
  - Audit (L3.6): new `PrintAuditEvent.PrinterDefaults`, for example "paper: printer default (Letter)" or "paper:
    printer default not reported; laid out for A4" ("paper: printer default" for `SubmitTo`). `FileAuditSink`
    writes it as a 14th column, only on lines for such jobs; other lines are unchanged. The remote `AuditRecord`
    carries it (`printerDefaults`, left out when null, so the JSON of other jobs is unchanged).
  - Spool envelope: a job with `PrinterDefaults` set is written as format version 3 (`SpoolEnvelope.CurrentVersion`
    is now 3), which agents on 1.0.0-rc.3 and earlier cannot read. Every other job is still written as version 2,
    byte for byte as before. Unknown flags in a version 3 envelope are refused.
  - Orientation and the tray are not included (L3.7, L3.8).
  - With `PrinterDefault.None`, the default, every ticket, DEVMODE, page, envelope and audit line is unchanged.
- **One printer list for local and remote CUPS** (P3 option B, Chuvadi.Print.Ipp; new API):
  - `CupsQueue.PrinterType`, `IsRemote` (bit 0x2 of `printer-type`, a queue shared by another CUPS server), `Uuid`
    and `DeviceUri`.
  - `CupsQueues.ConfiguredServer()`: the CUPS server this computer is set up to use (`CUPS_SERVER`, else
    `ServerName` in `~/.cups/client.conf`, else in `/etc/cups/client.conf`), as an IPP URI; port 631 when none is
    given; a local socket path means the local server; null when none is set and on Windows.
    `CupsQueues.ListConfigured()` lists that server, or the local one. New `CupsQueues.DefaultPort` (631).
  - `PrinterListing.List(PrinterListingOptions)`: the local CUPS server (not on Windows), the configured server,
    any `CupsServers`, and DNS-SD browsing, each printer once. Entries are one printer when they share a UUID (a
    queue's printer-uuid, the `uuid` of a CUPS `dnssd://` device URI, or the DNS-SD `UUID` key) or a URI (compared
    without case, a trailing slash or the default port). When a printer is found both ways, its CUPS queue comes
    first (`ListedPrinter.Name` and `Uri`), with every queue in `Queues` and every advertisement in `Discovered`. A
    server or browse that fails is reported in `PrinterListingResult.Problems`, and the rest is still listed.
- **ManualTests**: `--autorotate-pdf` (with `--autorotate-file`), `--defaults-printer`, `--list-printers` (with
  `--list-seconds`), and `--xps-defaults` for the `--xps-ticket`, `--xps-queue` and `--xps-route` options; the
  `--xps-ticket` line now also names the driver's defaults, and `--cups-server` shows each queue's type, uuid and
  device URI. The spool-version group now checks that version 2 is written without printer defaults and version 3
  with them. WINDOWS-VERIFICATION.md gains step 11n.
- **Tests**: Print 393 (was 337): auto-rotation on the as-is route (3), printer defaults (28), the printer list (25).

## 1.0.0-rc.3 (2026-11-07)

All four packages move to 1.0.0-rc.3 (D-201 P-02). Phase 4 parts 1 to 3 (D-189, D-223, D-238): the vector page
model, the XPS writer, and vector printing to Windows queues. New API only. One approved change to existing
behaviour, in Chuvadi.Print.Remote:

- **`PrintAgent.RunOnceAsync` cancellation** (D-189, error-type change): when the caller cancels while an exchange
  with the hub is failing, `RunOnceAsync` now throws `OperationCanceledException` (the failure as its
  `InnerException`) instead of the transport error, for example `RemotePrintException` "HTTP 502". Before, that
  depended on timing. Failures without a cancellation keep their own types, `RunAsync` behaves as before, and a
  journalled outcome is still delivered by the next cycle.

- **Vector page model** (core): `VectorPage` (points, origin top left, y down) holding `VectorPath`,
  `VectorGlyphRun`, `VectorImageElement` and `VectorGroup` elements, each with its own `Transform`, `Clip`,
  `Opacity` and `BlendMode`. Brushes `VectorSolidBrush` (sRGB with alpha), `VectorLinearGradientBrush` and
  `VectorRadialGradientBrush` (PDF type 2 and 3 geometry, with `ExtendStart`/`ExtendEnd` and a `Transform`).
  `VectorStroke` (width, caps, joins, miter limit, dashes), `VectorGeometry` (move, line, cubic, close, fill rule),
  `VectorFont` (the font file), `VectorImage` (PNG or JPEG, size, resolution and `HasAlpha` read from the file;
  `FromPixels` encodes grey, RGB, grey with alpha or RGB with alpha as PNG), groups with `Isolated`, `Knockout` and `SoftMask`, and `VectorMatrix`.
- **XPS writer** (Chuvadi.Print.Windows, runs on any OS): `XpsWriter.Write(pages, stream)` and
  `Write(pages, path)` write an ECMA-388 package with System.IO.Compression's ZipArchive: TrueType fonts embedded
  once each, obfuscated (ECMA-388 9.1.7.3); images once each, PNG transparency kept; groups as nested Canvas
  elements; alpha soft masks as an OpacityMask holding a VisualBrush of the mask content; text as Glyphs
  with Unicode where every glyph's text is known. Pages are written one at a time. The same pages give the same
  bytes.
- **What XPS cannot express is refused, not approximated**: `XpsWriter.CanWrite` names the first page and item.
  Refused: blend modes other than Normal, knockout groups, luminosity soft masks (an XPS opacity mask uses alpha
  only), gradients that do not extend,
  radial gradients whose start circle is not a point inside the end circle, CFF fonts and font collections, fonts
  whose OS/2 fsType forbids embedding (Restricted License, bitmap only), glyph ids past the font's glyph count,
  CMYK JPEGs, strokes of zero width, all-zero dash patterns and values that are not finite. `Write` throws
  `NotSupportedException` for such a page.
- **Windows-only XPS tests** (D-189 item 14, D-202): new test project `tests/Chuvadi.Print.Xps.Tests`
  (`net10.0-windows`, WPF; never packed). It opens the XPS sample with WPF's own XPS reader, checks the page count
  and sizes, and checks rendered pixels at known points: shapes, group opacity, the checker image, text drawn
  with the embedded font, the soft-mask fades and the transparent image. It builds on every OS and runs on
  Windows. It joins Chuvadi.slnx and the Windows CI job through the shared-files change.
- **Windows interop is source-generated** (D-217 item 2, D-223): the 26 winspool.drv and gdi32.dll entry points of
  Chuvadi.Print.Windows are `LibraryImport` methods instead of classic `DllImport`. The marshalling code is now
  generated at build time, which is trimming- and NativeAOT-safe. The calls, the UTF-16 strings, the Win32 BOOL
  results and the last-error handling are the same, so behaviour, errors and output are unchanged. The project
  sets `AllowUnsafeBlocks` (Chuvadi.Print.Windows only), because the generated code uses pointers.
- **Trimming and NativeAOT** (D-217 item 1, D-223 step 3): the JSON in `PrinterRegistry` and in Chuvadi.Print.Remote
  (hub and agent messages, the agent journal, the token file, the file job store) uses System.Text.Json source
  generation instead of reflection, with enums written as names as before. The output is byte for byte the same
  as 1.0.0-rc.2 (golden tests), and files and messages written by rc.2 read back unchanged, including numeric enums
  and any letter case in property names. All four packages now set `IsTrimmable` and `IsAotCompatible`, so the
  trimming and AOT analyzers run on every build. A trimmed app (TrimMode full) and a NativeAOT app using all four
  packages publish with no warnings and work. No public API, behaviour or error changes.
- **ManualTests**: two new groups (`XpsSampleIsACompletePackage`, `XpsRefusesWhatItCannotExpress`, total 61) and
  `--xps-sample <file.xps>` (with `--xps-font`) to write a two-page sample for viewing. WINDOWS-VERIFICATION.md
  gains section D3.
- **Vector printing to Windows queues** (Phase 4 part 3, D-223 step 4, D-238; Chuvadi.Print.Windows, Windows 8
  and later). New API:
  - `WindowsXpsPrinterTarget` (an `IDocumentTarget`) prints vector pages as XPS through the Print Document
    Package API. The job PrintTicket is made from the same driver-merged DEVMODE as `WindowsPrinterTarget`
    (`PTConvertDevModeToPrintTicket`, job scope), so paper, orientation, duplex, colour, copies, collation, tray,
    media and resolution behave alike. Pages are placed with `PageLayout` and planned with `PrintPlan`, as on the
    raster routes.
  - Its members:
    - `Submit` (pages from `Source`) and `PrintPages` (the application's own pages);
    - `CanPrint` (says which page and item XPS cannot express);
    - `SaveXps` (the exact package, without printing) and `CreatePrintTicket`;
    - the GDI target's `Bin`, `MediaType`, `Resolution`, `Quality`, `PaperMatching` and `StrictCapabilities`;
    - `MarginReference`, `CopyHandling` and `StatusTimeout`;
    - `LastSpoolJobId`, `LastJobStatus` (`XpsJobStatus`, `XpsJobCompletion`), `LastStatusEventsConnected`,
      `LastPrintTicket` and `LastSheetCount`.
  - New defaults: `StatusTimeout` two minutes (`DefaultStatusTimeout`; null = do not wait), `CopyHandling.Auto`,
    `MarginReference.SheetEdge`, `PaperMatching.ExactOrCustom`, `StrictCapabilities` false.
  - Errors (D-189 item 11): a job the print system reports failed or cancelled, or that reports nothing within the
    timeout, raises `WindowsPrintException`. Through `PrintJob.SubmitTo` it becomes a Failed result; the router
    never retries on another route.
  - `WindowsQueueRoute` (`PrintRouteKind.WindowsQueue`, D-96 position 4) is used only where the application adds it
    (D-189 item 5): existing code keeps printing through GDI raster. Its check skips to the next route, with the
    reason in the audit, when there is no vector source, the queue cannot be opened, or a selected page holds
    content XPS cannot express. The check converts the selected pages, and printing converts them again.
  - Core: `IVectorPageSource` and `IVectorDocument`, the vector counterpart of `IPageRasterizer`. The PDF
    converter of part d will implement them. `VectorLayout.Place` and `VectorLayout.PageToSheet` place a vector
    page on its sheet with a `PagePlacement`.
  - Output change (D-189 item 12, accepted): a job sent through this route is drawn by the driver as vectors.
    Grey and black-and-white come from the driver; `PrintJobOptions.Monochrome` applies to rendered pages only.
  - COM and PrintTicket interop is our own source-generated code (`GeneratedComInterface`, `LibraryImport`;
    trimming- and AOT-safe). Method order and signatures were read from the public-domain mingw-w64 headers and
    checked against Microsoft's documentation (D-238). The record is `docs/Chuvadi.Print/PROVENANCE-XPS-COM.md`.
  - ManualTests: `--xps-ticket`, `--xps-queue` (with `--xps-queue-file`) and `--xps-route`, with
    `--xps-orientation`, `--xps-copies`, `--xps-software-copies`, `--xps-duplex` and `--xps-status-seconds`.
    WINDOWS-VERIFICATION.md gains section D4: two test queues whose port is a file, the PrintTicket, the sample
    through the XPS and PDF drivers, settings, the route decision, and a real printer.

- **In-memory PWG Raster spool** (D-217 item 4, D-223 step 5; Chuvadi.Print.Ipp). New API:
  `IppPrinterTarget.Spool` (`IppSpoolMode.TemporaryFile`, the default and today's behaviour, or `Memory`), with
  `MemorySpoolLimit` (default `DefaultMemorySpoolLimit`, 256 MB) and `WithSpool(mode, limit)`. A memory-spooled job
  that grows past the limit fails before anything is sent, with an `IppException`; it never falls back to a file.
  The memory is released when the job is sent or fails. Both spools send byte-identical jobs.
- **`FontEmbedding.NeedsGeneratedAppearances`** (D-235 L2.3, core). This new value means every font is embedded
  but some form fields or comments need appearances generated. The routes already require exactly
  `AllEmbedded`, so such a PDF is never sent as-is. `IppPdfRoute` gives the specific reason "form fields or comments
  need appearances generated". The existing values keep their numbers (0, 1, 2); the new one is 3. The Pdf font
  inspector in Chuvadi.Print.Pdf.Raster (L2) will report it.
- **GUIDE**: new sections on thread safety (D-217 item 3, audited against the code) and Android (D-217 item 5:
  permissions, cleartext `ipp://` on Android 9 and later, the multicast lock for discovery). The IPP section
  describes the spool, and the route list now names the WindowsQueue route.

## 1.0.0-rc.2 (2026-11-04)

Phase 1 of the vector and delivery plan (D-96, D-132, D-134). For all four packages.

- **Route chooser** (core): `PrintRouter` asks each `IPrintRoute` in D-96 order (`PdfAsIs`, `PageDescription`,
  `Cups`, `WindowsQueue`, `Raster`) and prints on the first that can. Site overrides (`ForcedRoute`,
  `DisabledRoutes`), a per-job override, and `Choose` to see the decision without printing. A route that fails
  while printing is not retried on another route, so nothing is printed twice. `RasterRoute` wraps any
  `IPrintTarget`.
- **Fonts rule** (D-132 item 2): a PDF is sent as-is only when every font is embedded.
  `PrintJobOptions.DocumentFonts` (default `Unknown`) and `PrintJob.WithFontsEmbedded()` let an application
  mark its own PDFs; `IPdfFontInspector` is the hook for a Chuvadi.Pdf inspector later. Unknown fonts go to
  raster.
- **Audit route** (D-132 item 1, output change): `PrintAuditEvent.Route` and `AuditRecord.Route` (Remote). It is
  `Raster` for `PrintTo`, `Document` for `SubmitTo`, or the router's choice with
  `(fallback: Kind: reason; ...)`. `FileAuditSink` writes it as a new 13th column, **last**, so the 12 existing
  columns keep their positions.
- **IPP routes** (Chuvadi.Print.Ipp): `IppPdfRoute` (`PdfAsIs`, or `Cups` through `IppPdfRoute.ForCups`) and
  `IppRasterRoute` (PWG Raster). `IppRoutes.CreateRouter` and `CreateCupsRouter` build both. Only an explicit
  `application/pdf` in document-format-supported counts as accepting PDF (D-132 item 3).
- **Capability cache** (Chuvadi.Print.Ipp): `IppCapabilityCache`, 10 minutes, then read again; also read again
  after a failed read or a failed job (D-132 item 6).
- **Certificate pinning** (Chuvadi.Print.Ipp): `IppClientOptions.PinnedCertificates` (SHA-256 fingerprints);
  `IppCertificates.GetServerCertificate`, `Fingerprint` and `Matches`. Without pins nothing changes.
  `AcceptAnyServerCertificate` still wins.
- **Raw delivery**: `IRawPrintTarget` (core). `RawSocketTarget` (TCP 9100, any OS, Chuvadi.Print.Ipp) and
  `WindowsRawPrinterTarget` (Windows queue with the RAW datatype through `StartDocPrinter`/`WritePrinter`,
  Chuvadi.Print.Windows). Both pass bytes unchanged and also implement `IDocumentTarget`.
- **Unchanged** (D-132 item 4): `IppDocumentTarget` still sends a PDF as application/octet-stream to a printer
  that lists only that, and still reads the printer's capabilities on each job. `IppPrinterTarget` and
  `WindowsPrinterTarget` behave as before.
- **ManualTests**: three new groups (`RouterFallsBackToRasterAndAuditsWhy`, `RouterSendsEmbeddedPdfAsIs`,
  `RawSocketDeliversBytesUnchanged`, total 56), and the options `--route-printer`, `--ipp-certificate`,
  `--raw-printer` and `--windows-raw-printer`. WINDOWS-VERIFICATION.md gains section D2.
- **Phase 1 part 2**:
  - **Saved printers** (core): `PrinterRegistry` and `SavedPrinter` (name, `PrinterConnection` Ipp, Cups,
    RawSocket or WindowsQueue, address, pinned certificate, forced route, location, notes, and the capabilities as
    last read with `CapabilitiesReadAt` and `CapabilitiesAge`). Saved as versioned JSON, written atomically.
    Credentials are never stored.
  - **IPP side** (Chuvadi.Print.Ipp): `IppCapabilityCache.StoreIn` and `LoadFrom` keep capabilities in a saved
    printer; `IppRoutes.CreateRouter(SavedPrinter)` applies its pin, forced route and name.
  - **Network discovery** (Chuvadi.Print.Ipp): `NetworkPrinterDiscovery.Browse` finds IPP, IPPS and raw-port
    printers with DNS-SD over multicast DNS (RFC 6762, RFC 6763), our own code. It runs only when the application
    calls it (D-132 item 6), sends one-shot queries from a temporary port and never listens on port 5353 (P07).
    `DiscoveredPrinter.ToSavedPrinter` turns a result into a saved printer.
  - **CUPS queues** (Chuvadi.Print.Ipp): `IppClient.CupsGetPrinters` and `CupsQueues.List` list a CUPS server's
    queues over IPP (CUPS-Get-Printers, D-94). `IppOperation` gains `CupsGetDefault` and `CupsGetPrinters`.
  - **Back-side table** (D-132 item 5, D-53): `IppPrinterTarget`'s duplex back-side transforms are now written
    directly from PWG 5102.4-2012 section 4.3.2.8, Table 9, and tested against every row of it. The values are
    the same as before, so **output is unchanged**; no bug fix was needed.
  - **ManualTests**: three more groups (`CupsQueuesAreListed`, `PrinterRegistryKeepsCapabilities`,
    `BackSideTransformFollowsPwgTable9`, total 59), and the options `--discover [seconds]` and `--cups-server`.

## 1.0.0-rc.1 (2026-11-04)

- **Package split (D-107, D-125)**: Chuvadi.Print is now four packages at one version, released together by the
  `print-v*` tag. Chuvadi.Print (core: settings, layout, plan, `PrintJob`, rasterisation interface, spool
  envelope, PNG preview, audit) has no device code; Chuvadi.Print.Windows, Chuvadi.Print.Ipp and
  Chuvadi.Print.Remote each depend on the core only. Namespaces and type names are unchanged, so callers add the
  package they use and change no code. One doc comment (`IDocumentTarget`) now names `IppDocumentTarget` in plain
  text instead of a link. The PDF adapter Chuvadi.Print.Pdf is renamed Chuvadi.Print.Pdf.Raster (namespace
  `Chuvadi.Print.Pdf.Raster`).
- **Removed (D-48, D-11 withdrawn)**: the "Chuvadi PDF" virtual printer product (`products/ChuvadiPdfPrinter`:
  the Print Support App, the named-pipe queue on Microsoft Print To PDF, the agent service, installer and
  self-test scripts) is removed completely. It never shipped and nothing in the library depended on it.
  Chuvadi.Print.Pdf.Raster's `PdfFileTarget` (print a job to a PDF file) is removed too; saving as PDF belongs to the
  Chuvadi.Pdf writer and Chuvadi.Layout's PDF output.

Release candidate for 1.0.0. Everything from 0.1.0 to 0.5.0 (A1 to A6) is in it. The public API is now frozen
for 1.x: from here on, changes are additive only, and any breaking change waits for 2.0.

- **Version**: 1.0.0-rc.1. No API changes since 0.5.0.
- **Docs**: `docs/Chuvadi.Print/GUIDE.md`, the user guide covering settings, layout and planning, `PrintJob`,
  the targets (PNG, Windows, IPP), the spool envelope, the audit trail, remote printing (hub and
  agent) and Chuvadi.Print.Pdf.Raster. `docs/Chuvadi.Print/PRINTING-REPORTS.md`
  covers printing Docs/Sheets reports through Chuvadi.Layout. `docs/Chuvadi.Print/WINDOWS-VERIFICATION.md` is
  the checklist run on Windows 10 and 11 before tagging print-v1.0.0.
- **Companions**: Chuvadi.Print.Pdf.Raster 0.1.0 lives in `staging/`. It consumes the Chuvadi.Pdf 3.22.1 packages
  from the local feed (D-29) and stays outside `Chuvadi.slnx` and CI until Chuvadi.Pdf moves into the monorepo
  or is on nuget.org (D-28).
- **Known limits for 1.0**: Chuvadi.Pdf's renderer draws the media box. Annotation printing ignores the
  annotation Print flag. Everything verified only on Windows
  is listed in WINDOWS-VERIFICATION.md.

## 0.5.0 (unreleased)

A6: remote printing (`Chuvadi.Print.Remote`, decision D-26). Agents next to the printers dial out to a hub the host application embeds; nothing listens on the agent's machine (P07). Pure BCL (System.Net.Http, System.Text.Json, System.Security.Cryptography).

- **PrintHub**: host-agnostic protocol handler. The host forwards each request as a `HubRequest` to `HandleAsync` and writes back the `HubResponse` (works with ASP.NET Core, HttpListener or anything else; `PrintHubMessageHandler` runs hub and agent in one process). Host API: `Submit(agentId, printer, PrintJob | SpoolEnvelope)`, `GetJob`, `ListJobs`, `ListAgents`, `Cancel`, `ExpireLeases`, events `JobFinished` and `BackgroundError`. `PrintHubOptions`: lease length, long-poll wait, maximum attempts, payload deletion, retention of finished jobs, sweep interval, maximum payload size, `TimeProvider`.
- **Protocol v1** (headers `X-Chuvadi-Protocol`, `X-Chuvadi-Agent`, `Authorization: Bearer`): `POST agents/hello`, `POST agents/poll` (long poll; 204 or a `JobLease`), `GET jobs/{id}/payload` (`Range` resume, 206/416), `POST jobs/{id}/status` (Accepted, Printing, Printed, Failed, Cancelled; progress renews the lease; the reply carries `cancelRequested`). Rotated tokens arrive in `X-Chuvadi-New-Token`. JSON is camelCase with string enums.
- **Jobs**: the job id is the `PrintJob` / envelope JobId, so submitting again is idempotent. Leases expire back into the queue and fail after `MaxAttempts`; cancellation is immediate for queued jobs and reaches a printing agent within a third of the lease. `HubJobState`, `StoredJob`, `AgentInfo`.
- **Exactly one audit event per job** (P06): the agent's own `PrintTo` / `SubmitTo` event is sent with the final status (`AuditRecord`) and recorded once by the hub; jobs that end on the hub, or before printing on the agent, get one synthesized event. Late or repeated final reports are acknowledged and ignored.
- **Storage**: `IPrintJobStore` (persistence only; every rule lives in the hub). `FileJobStore` keeps a JSON record and a payload file per job, written through a flushed temporary file and an atomic rename, reloads after a restart and cleans up unfinished writes, orphan payloads and unreadable records. `InMemoryJobStore` for tests.
- **Authentication**: `TokenAgentAuthenticator` issues 256-bit tokens, stores only SHA-256 hashes (`IAgentTokenStore`: `FileAgentTokenStore`, `InMemoryAgentTokenStore`), compares in constant time, revokes at once, and rotates without reinstalling (`BeginRotation`: the pending token is handed to the agent on its next response and replaces the old one when first used).
- **PrintAgent**: `RunAsync` (reconnects with exponential back-off up to `MaxBackoff`) and `RunOnceAsync`. Downloads to the journal folder, resumes interrupted downloads with `Range`, verifies SHA-256, prints on the target chosen by `PrinterResolver` / `DocumentTargetResolver`, sends heartbeats with progress, stops on cancel. A crash-safe journal (`AgentJournalEntry`) records each job before printing and its outcome after; a job seen again is never printed twice (reported as interrupted instead), and outcomes the hub has not acknowledged are resent. Tokens live in an `IAgentCredentialStore` (`FileAgentCredentialStore`, `InMemoryAgentCredentialStore`) and rotated tokens are saved automatically. HTTPS is required except to loopback or with `AllowInsecureHttp`. `RemotePrintException` carries the HTTP status.
- **Verification**: twelve groups run hub and agent end to end over real HTTP (`HubHttpListenerHost`, which can cut a download to prove resume) and in process: printing with one audit event, idempotent submit, download resume, lease renewal/expiry/retry limit, crash without reprint, cancel queued and in flight, token rotation and revocation, file store restart and recovery, protocol errors, HTTPS rule, PDF passthrough, unknown printer. Unit tests cover the run loop, reconnection after network failures, resending a final report, and the stores.
- **ManualTests**: the in-process IPP printer and the hub host now listen on `localhost` (Windows lets a normal user listen there without a URL reservation).

## 0.4.0 (unreleased)

A4: driverless printing over IPP (`Chuvadi.Print.Ipp`), on any OS, pure BCL (System.Net.Http only).

- **IPP encoding** (RFC 8010): `IppMessage` (requests and responses, any version), `IppAttributeGroup` (with `Set` / `Remove`), `IppAttribute` (1setOf), `IppValue` for every value type — integer, boolean, enum, octetString, dateTime, resolution, rangeOfInteger, collections (nested, 1setOf), text/name with and without language, keyword, uri, uriScheme, charset, naturalLanguage, mimeMediaType, out-of-band values, and unknown or extension tags kept as raw bytes so a decoded message re-encodes byte for byte. `IppTag`, `IppOperation`, `IppStatusCode`, `IppJobState`, `IppPrinterState`, `IppPrintQuality`.
- **IppClient**: ipp://, ipps://, http://, https:// (ipp/ipps default to port 631); Get-Printer-Attributes, Print-Job, Validate-Job, Create-Job, Send-Document, Get-Job-Attributes, Cancel-Job, Get-Jobs, and raw `Send` for any operation. `IppClientOptions`: user name, natural language, IPP version, timeout, credentials, acceptance of self-signed printer certificates. `IppException` carries the IPP status and response.
- **IppPrinterCapabilities**: formats, sides, media (with sources and types), colour modes, copies, collation, scaling, quality, orientations, resolutions, PWG Raster types/resolutions/sheet-back, margins, state; every raw attribute is kept.
- **PWG Raster** (PWG 5102.4): `PwgRasterWriter` and `PwgRasterReader` (black_1, sgray_8, srgb_8; PackBits-style line compression with line repeats and white fill), `PwgPageHeader`.
- **IppPrinterTarget** (`IPrintTarget`): prints rendered pages as PWG Raster. Chooses the raster resolution under `MaxRasterDpi`, turns landscape sheets to portrait feed, applies the printer's duplex back-side transform (`PwgSheetBack`, overridable), spools to a temporary file (one sheet in memory), then one Print-Job.
- **IppDocumentTarget** (`IDocumentTarget`): passes the original PDF through to printers that accept it, with the settings as job attributes.
- **Job ticket mapping** (`IppJobTicket`, `IppJobOptions`): copies and collation, sides, PWG media names (`PwgMediaNames`) or `media-col` with tray and media type, colour mode (bi-level for monochrome when offered), quality, resolution; in document mode also orientation, page-ranges and print-scaling. Settings IPP cannot express are listed in `LastApproximations`, or fail the job with `Strict`.
- **Core**: `IDocumentTarget`, `DocumentSubmission` and `PrintJob.SubmitTo(target)` send the document itself (no rasterising) with exactly one audit event; a configured rasteriser is used only to count pages.
- **Verification**: codec and raster round trips, header offsets, mapping rules, and end-to-end jobs against an in-process IPP printer (`FakeIppPrinter`); ManualTests `--preview` also writes the decoded IPP pages as PNG; `--ipp-printer <uri> [--ipp-pdf <file>] [--ipp-insecure]` sends the proof set (and a PDF) to a real printer.

## 0.3.0 (unreleased)

A3: printing to Windows printers through the GDI spooler (`Chuvadi.Print.Windows`).

- **Single assembly, plain net10.0** (BASELINE P08 amended, decision D-12): Windows code lives in the `Chuvadi.Print.Windows` namespace, is marked `[SupportedOSPlatform("windows")]`, and reaches `winspool.drv` / `gdi32.dll` through P/Invoke only. No native binaries, no `net10.0-windows` target; Linux builds and tests are unchanged.
- **Discovery**: `WindowsPrinters.List(includeConnections)`, `Get`, `Exists`, `DefaultPrinterName`, `SetDefault`; `PrinterInfo` with server, share, port, driver, comment, location, `PrinterAttributes`, `PrinterStatus` (every spooler flag) and job count.
- **Capabilities**: `WindowsPrinters.GetCapabilities(name, settings)` returns every driver paper (`PrinterPaper`), tray (`PrinterBin`), media type (`PrinterMediaType`) and resolution (`PrinterResolution`), maximum copies, collation, duplex, colour, landscape rotation, custom-size limits, and the device geometry for those settings (resolution, sheet, hard margins). `ToTargetCapabilities(maxRasterDpi)` feeds the A2 planner.
- **WindowsPrinterTarget** (`IPrintTarget`): maps `PrintSettings` to the driver's DEVMODE (paper, orientation, duplex, colour, copies and collation when the driver makes them) plus tray, media type, resolution or `PrintQuality` preset; `PaperMatching` (ExactOrCustom, ExactOnly, CustomOnly); `OutputFileName` (print to file; with "Microsoft Print to PDF" writes a PDF without a dialog); `MaxRasterDpi` (default 300) bounds page bitmaps on high-resolution devices; `StrictCapabilities` fails the job when the driver cannot honour the paper or duplex, otherwise prints and drops blank backs on simplex printers; `LastSpoolJobId`, `LastDeviceSheet`. Fluent `With*` for each.
- **Drawing**: pages are placed at their planned position with `StretchDIBits` from top-down 32-, 24-, 8- (gray palette) or 1-bit (white/black palette) DIBs, in bands of about 4 MB; HALFTONE stretching for colour and gray, COLORONCOLOR for bi-level.
- **Errors**: `WindowsPrintException` (with `NativeErrorCode`), `PrinterNotFoundException`; on non-Windows `PlatformNotSupportedException`.
- **Verification**: portable unit tests for DEVMODE editing (offsets, flags, short DEVMODEs, driver-private bytes), paper matching, geometry and DIB banding; Windows-only tests and a verification group that print through "Microsoft Print to PDF" to a file; ManualTests `--windows-printer "<name>" [--windows-output <folder>]` prints an 11-job proof set; groups that do not apply report SKIP.

## 0.2.0 (unreleased)

A2: `PrintJob` orchestration with pluggable rasterisation.

- **PrintJob**: `new PrintJob(bytes | path | stream)`, `PrintJob.LoadSpool(path | stream | bytes)`, `PrintJob.FromEnvelope(...)`; property setters plus a fluent `With*` method for every setting, piece of metadata and option; `Plan(...)`, `PrintTo(target, cancellationToken)`, `SaveSpoolTo(path | stream)`, `ToSpoolArray()`, `ToEnvelope()`.
- **Pluggable rasterisation**: `IPageRasterizer` / `IRasterDocument`, `RasterRequest` (DPI per axis, pixel format, rotation, annotations, form fields, anti-aliasing), `RasterPage` (pooled buffers via `RasterPage.Rent`), `PageDimensions`, `RasterPixelFormat` (Bgra32, Rgb24, Gray8, BlackWhite1), `PageRotation`. Print takes no dependency on any renderer; the PDF adapter ships separately as Chuvadi.Print.Pdf.
- **Layout**: `PageLayout.Compute` places a page on the sheet for every orientation (including the reverse ones), every scale mode, all nine alignments and both `MarginReference` modes (`SheetEdge` = larger of requested and hard margin; `PrintableArea` = requested plus hard margin). Reports printable area, content bounds, scale, rotation and clipping (`PagePlacement`, `RectanglePoints`).
- **Auto-rotate**: new `PrintSettings.AutoRotate` turns a page whose orientation differs from the printable area's by 90 degrees.
- **Planning**: `PrintPlan` / `PlannedImpression` expand page selection, copies and collation, pair duplex sides onto sheets, and insert blank backs so each duplex copy (or repeated sheet) starts on a fresh sheet. Uncollated duplex repeats whole sheets.
- **Targets**: `IPrintTarget` with `PrintTargetCapabilities` (DPI, hard margins, copies, collate, duplex, colour, preferred pixel format), `PrintJobContext` and `PrintedPage`. `CopyHandling` (Auto, Target, Software) decides who makes copies.
- **ImageFileTarget**: portable target that writes each impression as a PNG of the whole sheet (pure-BCL PNG encoder), with configurable DPI, simulated hard margins, file-name pattern and optional layout guides.
- **Colour**: output is Bgra32/Rgb24 for colour, Gray8 for grayscale (or colour on a mono device), BlackWhite1 for monochrome, with `MonochromeConversion` Threshold (adjustable), OrderedDither (8x8 Bayer) or ErrorDiffusion (Floyd-Steinberg).
- **Bounded memory**: one page is rendered at a time and released before the next; consecutive impressions of the same page reuse it.
- **Outcome and audit**: exactly one `PrintAuditEvent` per `PrintTo`, on success, failure or cancellation. Failures and cancellation are returned in `PrintResult` (or rethrown with `ThrowOnFailure`). `PrintResult` gains `ImpressionsPrinted` and `SheetsPrinted`. Progress via `IProgress<PrintProgress>`.
- **Spool envelope v2**: carries `AutoRotate`, `JobId`, `DocumentTitle`, `UserName` and `TenantId`. Version 1 envelopes are still read.

## 0.1.0 (unreleased)

A1: portable core — `PrintSettings`, `PaperSize`, `Margins`, `ContentAlignment`, `PageSelection`, `SpoolEnvelope` (v1), `PrintResult`, audit (`PrintAuditEvent`, `IPrintAuditSink`, `NullAuditSink`, `FileAuditSink`).

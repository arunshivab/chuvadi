# Chuvadi.Print 1.0 — Windows verification

Run this checklist on **one Windows 10 PC (22H2)** and **one Windows 11 PC (24H2 or later)** before tagging
`print-v1.0.0`. Everything that Linux CI cannot prove is here. Steps are numbered so a failure can be reported
by number. Every step runs on both PCs.

Write down PASS / FAIL for each step. On a FAIL, keep the console output and any audit log written.

PowerShell 5.x: run each command line on its own (no `&&`).

---

## A. Preparation

1. **Code.** The release candidate branches are merged into `main`: A3, A4, A6, A5, Layout docs, rc.1, the D-48 removal,
   the package split, Phase 1 part 1 (rc.2), Phase 4 parts 1 to 3 (rc.3), printer defaults, auto-rotation on the
   as-is route and the printer list (rc.4), private and memory-only jobs (rc.5), the security limits (rc.6), the viewer-like defaults, page warnings and
   `EnsureSuccess` (rc.7), honest page counts on every route (rc.8, D-451), the IPP printer's edge and busy-printer
   wait (rc.8, D-456), and for 1.0.0 the non-PDF job (G1), annotation and form-field switches on every route (N1),
   font collections (G3) and searchable clusters (G2) in XPS (D-505).
   Update your clone:
   ```powershell
   cd C:\Users\aruns\Documents\chuvadi-monorepo\chuvadi
   git checkout main
   git pull
   git log --oneline -3
   ```
   Expected: `src\Chuvadi.Print\Chuvadi.Print.csproj` says `<Version>1.0.0</Version>`.
2. **Local feed.** Chuvadi.Print.Pdf.Raster takes Chuvadi.Pdf 3.32.0 (the floor of its range) from the local feed: the folder `local-nuget` next to the folder that holds your clones (see
   `staging/README.md`), for example `C:\Users\<you>\Documents\local-nuget`. Chuvadi.Fonts 1.0.0 or later must be
   there too.
   ```powershell
   Get-ChildItem "$env:USERPROFILE\Documents\local-nuget" -Filter "Chuvadi.Pdf.Rendering.3.32.*.nupkg"
   ```
   ```powershell
   Get-ChildItem "$env:USERPROFILE\Documents\local-nuget" -Filter "Chuvadi.Fonts.*.nupkg"
   ```
   Expected: `Chuvadi.Pdf.Rendering.3.32.0.nupkg` (3.32.0 has 34 Chuvadi.Pdf packages, Chuvadi.Cryptography
   included), and a `Chuvadi.Fonts` package. If missing, they come from the chuvadi-pdf `v3.32.0` GitHub release;
   check every file against the release's `SHA256SUMS.txt` before copying it in.
3. **Tools.** The .NET 10 SDK is installed (`dotnet --list-sdks` shows 10.x).
4. **Printers.** Note which printers are available:
   ```powershell
   Get-Printer | Select-Object Name, DriverName, PortName
   ```
   Expected: "Microsoft Print to PDF" is listed. Note the name of any real printer, and the `ipp://` address
   of any network printer that supports IPP Everywhere / AirPrint.

## B. Library tests on Windows

5. **Monorepo tests.** In a **normal (not elevated)** PowerShell:
   ```powershell
   dotnet build Chuvadi.slnx -c Release
   dotnet test Chuvadi.slnx -c Release --no-build
   ```
   Expected: 0 warnings. All Sheets, Docs and Print tests pass (Print: 777). No "Access is denied" from
   HttpListener: the IPP and hub tests listen on `localhost` without a URL reservation. If Windows Firewall
   asks about "dotnet", choose Cancel; the traffic is loopback only.
6. **ManualTests.**
   ```powershell
   dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests
   ```
   Expected: `Total: 62`, `Failed: 0` and `Skipped: 0`. On Windows the two Windows groups must PASS, not SKIP:
   `WindowsPrintersAreDiscoverable` and `WindowsPrintToPdfWritesFile`. The 12 `Remote...` groups and the
   six Phase 1 groups (`RouterFallsBackToRasterAndAuditsWhy`, `RouterSendsEmbeddedPdfAsIs`,
   `RawSocketDeliversBytesUnchanged`, `CupsQueuesAreListed`, `PrinterRegistryKeepsCapabilities`,
   `BackSideTransformFollowsPwgTable9`) must PASS.
7. **Chuvadi.Print.Pdf.Raster tests.**
   ```powershell
   dotnet test staging/Chuvadi.Print.Pdf.Raster.Tests -c Release
   ```
   Expected: 61 passed (Chuvadi.Pdf 3.32.0; 0.2.2).
8. **Preview images.** Look at the two folders:
   ```powershell
   explorer artifacts\bin\Chuvadi.Print.Pdf.Raster.Tests\Release\net10.0\print-pdf-preview
   explorer artifacts\bin\Chuvadi.Print.Pdf.Raster.Tests\Release\net10.0\layout-print-preview
   ```
   Expected:
   - **print-pdf-preview**, two A5 sheets:
     - Sheet 1 shows a landscape page turned clockwise. The black square is top-right and a tall black box is
       lower-left.
     - Sheet 2 shows a `/Rotate 90` page upright. The black square is top-right.
   - **layout-print-preview**: an A4 "Discharge summary - page 1" with crisp text in two columns.

## C. GDI printing (A3)

9. **Proof set to PDF files.**
   ```powershell
   dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --windows-printer "Microsoft Print to PDF" --windows-output "$env:USERPROFILE\Desktop\print-verify-gdi"
   explorer "$env:USERPROFILE\Desktop\print-verify-gdi"
   ```
   Expected: 14 lines starting `SENT`, and 14 PDFs created without any Save dialog. Open each one:
   - 01, 02, 03: a small A6 page at the top-left, centre and bottom-right of an A4 sheet.
   - 04: a Letter page fitted onto A4.
   - 05: a landscape sheet.
   - 06: upside down.
   - 07: a landscape page turned onto a portrait sheet.
   - 08: colour. 09: grey. 10: black-and-white dither.
   - 11: 3 pages x 2 copies, 8 sides including blank backs.
   - 12, 13, 14: the rc.7 defaults, checked in step 11t.
10. **Proof set to a real printer** (if available).
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --windows-printer "<your printer>"
    ```
    Expected: 11 jobs print with the same layouts as step 9. Job 11 prints on both sides when the printer
    duplexes. Check that nothing is cut off beyond the printer's own unprintable edge.

## D. IPP printer (A4), if one is available

11. **IPP proof set.**
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --ipp-printer "ipp://<printer-ip>/ipp/print" --ipp-pdf "C:\path\to\any.pdf"
    ```
    Expected: 6 raster jobs and the PDF print. Duplex backs are the right way up. For `ipps://` with the
    printer's own certificate, add `--ipp-insecure`.

## D2. Raw delivery (Phase 1)

11a. **RAW queue writing to a file.** One-time setup in an **elevated** PowerShell. It makes a queue with the
    inbox "Generic / Text Only" driver whose port is a file:
    ```powershell
    Add-PrinterDriver -Name "Generic / Text Only"
    ```
    ```powershell
    Add-PrinterPort -Name "C:\Users\Public\chuvadi-raw.prn"
    ```
    ```powershell
    Add-Printer -Name "Chuvadi RAW Test" -DriverName "Generic / Text Only" -PortName "C:\Users\Public\chuvadi-raw.prn"
    ```
    Then in a normal window:
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --windows-raw-printer "Chuvadi RAW Test" --windows-raw-file "C:\Users\Public\chuvadi-raw.prn"
    ```
    Expected: `PASS  Windows RAW: spooler job <n>, <m> bytes; port file matches byte for byte`.
    To remove the queue afterwards (elevated): `Remove-Printer -Name "Chuvadi RAW Test"`.
11b. **RAW refused by an XPS-only queue.**
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --windows-raw-printer "Microsoft Print to PDF"
    ```
    Expected: either `FAIL  Windows RAW -> Printer 'Microsoft Print to PDF' does not accept the RAW datatype ...`
    or a PASS line whose job then fails in the queue. Record which one; both are acceptable (the queue's v4 driver
    cannot print RAW data).
11c. **Raw port 9100**, if a network printer has it open (most office lasers do):
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --raw-printer socket://<printer-ip>:9100
    ```
    Expected: `PASS  Raw printer: 36 bytes sent ...` and a page with the line "Chuvadi.Print raw port 9100 check"
    (printers that do not read plain text print nothing; record that).
11d. **Route decision** for an IPP printer (prints nothing):
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --route-printer "ipp://<printer-ip>/ipp/print"
    ```
    Expected: `fonts unknown -> Raster (fallback: PdfAsIs: fonts not known to be embedded)`, and for embedded
    fonts `PdfAsIs` when the printer lists application/pdf, otherwise a Raster fallback naming why.

11e. **Discovery** on the network the printers are on (prints nothing):
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --discover 5
    ```
    Expected: `PASS  Discovery: <n> service(s) found`, then one line per service with its name, type
    (`_ipp._tcp`, `_ipps._tcp` or `_pdl-datastream._tcp`), URI, make and model, and `pdl` (the formats it
    advertises). Record each printer's lines. If Windows Firewall asks about "dotnet", choose Cancel (no rule is
    added). If discovery then finds nothing while a printer is on the same network, record that.

## D3. XPS writer (Phase 4)

11f. **XPS sample.** Write the two-page sample with Arial:
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --xps-sample "$env:USERPROFILE\Documents\chuvadi-xps-sample.xps"
    ```
    Expected: `PASS  XPS sample: 2 pages written to ... font: C:\Windows\Fonts\arial.ttf`.
    Open the file in XPS Viewer (if it is missing: Settings, System, Optional features, add "XPS Viewer").
    Page 1 shows:
    - the title and a line of text with Omega, Zhe and "fi";
    - a red rectangle, a blue rectangle with a black border, and a green dashed line with long dashes;
    - a purple ring with a hole, an orange-to-purple bar and a shaded blue ball;
    - a colour ramp square, a 2-by-2 checker (smoothing is the viewer's choice), and two overlapping grey squares
      at 50 % with the overlap **the same grey** (group opacity);
    - a striped disc, text rotated 30 degrees, half-transparent blue text, and the text line "Bottom line at 72 pt
      from the bottom edge", whose baseline is 72 pt (25.4 mm) above the bottom of the page (no line is drawn).
    Page 2 is A5 landscape with a frame on the page edge and centre lines. It also shows (soft masks and alpha):
    - four colour bands (red, orange, green, blue) that fade smoothly to white from left to right;
    - the word "MASK" in large letters filled with a blue-to-crimson gradient, and no box around it;
    - a black bar with an orange glow over its middle: solid orange at the centre, fading to clear at the edge,
      with the bar visible through the faded part.
    Select and copy some text: it pastes
    as the same words. Record anything that looks different.

## D4. Windows queue, vector (Phase 4 part 3)

These steps print through the Print Document Package API (`WindowsXpsPrinterTarget`). Two test queues write their
output to a file, so no save dialog appears and the output can be opened afterwards.

11g. **Test queues.** One-time setup in an **elevated** PowerShell. First list the inbox drivers:
    ```powershell
    Get-PrinterDriver | Select-Object Name
    ```
    Expected: "Microsoft XPS Document Writer v4" and "Microsoft Print To PDF" are listed (write down the exact names
    if they differ, and use them below). Then:
    ```powershell
    Add-PrinterPort -Name "C:\Users\Public\chuvadi-queue.xps"
    ```
    ```powershell
    Add-Printer -Name "Chuvadi XPS Test" -DriverName "Microsoft XPS Document Writer v4" -PortName "C:\Users\Public\chuvadi-queue.xps"
    ```
    ```powershell
    Add-PrinterPort -Name "C:\Users\Public\chuvadi-queue.pdf"
    ```
    ```powershell
    Add-Printer -Name "Chuvadi PDF Test" -DriverName "Microsoft Print To PDF" -PortName "C:\Users\Public\chuvadi-queue.pdf"
    ```
    To remove them afterwards (elevated): `Remove-Printer -Name "Chuvadi XPS Test"`, then
    `Remove-Printer -Name "Chuvadi PDF Test"`.
11h. **Job PrintTicket** (prints nothing):
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --xps-ticket "Chuvadi PDF Test" --xps-ticket-file "C:\Users\Public\chuvadi-ticket.xml"
    ```
    Expected: `PASS  XPS PrintTicket: <n> bytes written to C:\Users\Public\chuvadi-ticket.xml for Portrait, 1 copy, Simplex; mentions: PageMediaSize yes, ...`.
    Open the XML in Notepad: the `psk:PageMediaSize` option names A4 (for example `psk:ISOA4`). Run it again with
    `--xps-orientation Landscape --xps-copies 2` added: `psk:Landscape` appears, and the line says
    `2 copies (repeated in the XPS)`. Microsoft Print to PDF cannot make copies itself, so the copies are not in its
    ticket (`JobCopiesAllDocuments` stays 1); the sheets are repeated instead.
    To see copies in a ticket, use a queue whose driver makes them (the HP Ink Tank, its queue name from step 4):
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --xps-ticket "<HP Ink Tank queue name>" --xps-ticket-file "C:\Users\Public\chuvadi-ticket-hp.xml" --xps-copies 2
    ```
    Expected: the line says `2 copies (in the PrintTicket)`, and the XML has `psk:JobCopiesAllDocuments` with the
    value 2 and `psk:DocumentCollate` Collated. Record the mentions line of each run.
11i. **XPS sample through the XPS queue:**
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --xps-queue "Chuvadi XPS Test" --xps-queue-file "C:\Users\Public\chuvadi-queue.xps"
    ```
    Expected: `PASS  XPS queue: 2 sheets, Portrait, 1 copy, Simplex, status: job <n>: Completed, 2 pages processed, status 0x00000000 (<k> updates), <s> s; port file C:\Users\Public\chuvadi-queue.xps holds an XPS (zip) package of <m> bytes`.
    **Record the status part exactly**: "status events not connected", "none received" or a `Completed` status.
    It tells whether the print system calls our status sink. Open the file in XPS Viewer. Page 1 is the 11f page 1
    on an A4 sheet, at the same size and place. Page 2 is the A5 landscape page, scaled up to the A4 width and centred
    on the A4 sheet (fit to page), with its frame and centre lines. Everything listed under 11f is there, and text
    copies as text.
11j. **XPS sample through the PDF queue:**
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --xps-queue "Chuvadi PDF Test" --xps-queue-file "C:\Users\Public\chuvadi-queue.pdf"
    ```
    Expected: as in 11i, with `holds a PDF`. Open the PDF in a browser: the same two pages. Zoom to 400 %: edges and
    text stay sharp (vector output, not pixels), and text can be selected.
11k. **Settings through the PDF queue.** Run 11j three more times, each with one option set added, and open the PDF
    after each run:
    - `--xps-orientation Landscape`: two landscape pages; page 1 (portrait A4 content) is scaled down and centred.
    - `--xps-orientation ReversePortrait`: as 11j, with both pages upside down.
    - `--xps-copies 2 --xps-software-copies`: four pages: 1, 2, 1, 2 (the sheets repeated in the XPS).
    Record what each run shows. Also run `--xps-copies 2` without `--xps-software-copies`: the line says
    `2 copies (repeated in the XPS)` and the PDF has four pages, because Microsoft Print to PDF cannot make copies
    and `CopyHandling.Auto` then repeats the sheets.
11l. **Route decision.**
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --xps-route "Chuvadi XPS Test"
    ```
    Expected: `PASS  XPS route: sample: Printed via WindowsQueue | knockout page: Printed via Raster (fallback: WindowsQueue: page 1: ...knockout...) (1 pages recorded, not printed)`.
    The XPS port file then holds the sample again.
11m. **Real printer.** With the HP Ink Tank switched on (its queue name is in step 4):
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --xps-queue "<HP Ink Tank queue name>"
    ```
    Expected: a PASS line with a status, and two printed A4 sheets matching 11i. Text and thin lines are crisp. Record
    the status part. If the spooler hangs (the job stays in the queue), cancel it in the queue window; if that does
    not clear it, in an elevated PowerShell run `Restart-Service Spooler`, then record what happened.

11n. **Printer defaults (1.0.0-rc.4, L3).** Give the PDF test queue a different default paper, in an **elevated**
    PowerShell:
    ```powershell
    Set-PrintConfiguration -PrinterName "Chuvadi PDF Test" -PaperSize Letter
    ```
    Then, in a normal PowerShell, write the ticket twice, once with the paper left to the driver:
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --xps-ticket "Chuvadi PDF Test" --xps-ticket-file "C:\Users\Public\chuvadi-ticket-a4.xml"
    ```
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --xps-ticket "Chuvadi PDF Test" --xps-ticket-file "C:\Users\Public\chuvadi-ticket-default.xml" --xps-defaults Paper
    ```
    Expected: both lines end with `driver defaults: paper Letter, ...`. The second line says `printer defaults: Paper`.
    In Notepad, `chuvadi-ticket-a4.xml` names A4 in `psk:PageMediaSize` (for example `psk:ISOA4`), and
    `chuvadi-ticket-default.xml` names Letter (for example `psk:NorthAmericaLetter`): the driver's default was kept.
    Then print through the queue with the paper left to the driver:
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --xps-queue "Chuvadi PDF Test" --xps-queue-file "C:\Users\Public\chuvadi-queue.pdf" --xps-defaults Paper
    ```
    Expected: a PASS line as in 11j. Open the PDF: both pages are **Letter** (8.5 x 11 in; in the browser's document
    properties, or Edge's page size), and the two sample pages are laid out on Letter (page 1 scaled to fit, centred).
    If the first line does not say `paper Letter`, record what it says: the driver reported its default from somewhere
    else, and the Print chat needs to know.
    If the HP Ink Tank is available, also run 11h's HP command with `--xps-defaults Copies` added (and without
    `--xps-copies`). Record the `driver defaults` part of the line and the value of `psk:JobCopiesAllDocuments` in the
    XML: with the flag, the copies are the driver's own default, whatever it is. Put the queue back afterwards
    (elevated):
    ```powershell
    Set-PrintConfiguration -PrinterName "Chuvadi PDF Test" -PaperSize A4
    ```

11o. **Private jobs (1.0.0-rc.5).** The job name is read from the queue while the job waits in it. The PrintService
    event log is no help here: on current Windows its event 307 records every document as "Print Document" unless a
    policy allows job names, so it shows neither name. You need two PowerShell windows: **A elevated**, and **B
    normal** in the repository folder.
    In window A, pause the queue:
    ```powershell
    Invoke-CimMethod -InputObject (Get-CimInstance Win32_Printer -Filter "Name='Chuvadi PDF Test'") -MethodName Pause
    ```
    In window B, print a private job. It waits up to 5 minutes for the paused queue:
    ```powershell
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --xps-queue "Chuvadi PDF Test" --xps-queue-file "C:\Users\Public\chuvadi-queue.pdf" --xps-private --xps-status-seconds 300
    ```
    In window A, once the 61 groups have run in B, read the job's name, then resume the queue:
    ```powershell
    Get-PrintJob -PrinterName "Chuvadi PDF Test" | Select-Object Id, DocumentName, JobStatus
    ```
    ```powershell
    Invoke-CimMethod -InputObject (Get-CimInstance Win32_Printer -Filter "Name='Chuvadi PDF Test'") -MethodName Resume
    ```
    Expected: `Pause` and `Resume` return `ReturnValue 0`. The job's `DocumentName` is **`Chuvadi job`**, not its
    title. Window B then ends with `PASS  XPS queue: 2 sheets, ..., private, status: job <n>: Completed`.
    Repeat with the normal job: pause in A, run the same command in B without `--xps-private`, read the queue in A,
    and resume. Expected: `DocumentName` is `Chuvadi.Print XPS check`. Both PDFs have the same two A4 pages.

## D5. Chuvadi.Print.Pdf.Vector 0.1.0 (PDF pages as vectors)

Chuvadi.Print.Pdf.Vector turns PDF pages into vector pages for the Windows queue route. It takes Chuvadi.Pdf
**3.35.0** from the local feed, with Chuvadi.Fonts 1.1.0 and Chuvadi.Fonts.Liberation 1.0.0.

11p. **Local feed for 3.35.0.**
    ```powershell
    Get-ChildItem "$env:USERPROFILE\Documents\local-nuget" -Filter "Chuvadi.Pdf.Rendering.DisplayList.3.35.0.nupkg"
    ```
    ```powershell
    Get-ChildItem "$env:USERPROFILE\Documents\local-nuget" -Filter "Chuvadi.Fonts*.nupkg"
    ```
    Expected: the DisplayList 3.35.0 package (3.35.0 has 34 packages), `Chuvadi.Fonts.1.1.0.nupkg` and
    `Chuvadi.Fonts.Liberation.1.0.0.nupkg`. If missing, they come from the chuvadi-pdf `v3.35.0` GitHub release and our
    `fonts-v1.1.0` and `fonts-liberation-v1.0.0` releases; check every file against each release's `SHA256SUMS.txt`
    (the pinned copies are in `tools\chuvadi-pdf\hashes\`) before copying it in.
11q. **Tests.**
    ```powershell
    dotnet test staging/Chuvadi.Print.Pdf.Vector.Tests -c Release
    ```
    Expected: all pass (0.2.0: 195). Every page is compared with the raster route pixel by pixel.
11r. **Look at the sample.**
    ```powershell
    explorer artifacts\bin\Chuvadi.Print.Pdf.Vector.Tests\Release\net10.0\print-pdf-vector-preview
    ```
    Open `sample.pdf` (the PDF itself) and `sample-vector.xps` (what the vector route sends) side by side, the XPS in
    XPS Viewer. Expected:
    - Page 1 of the XPS looks the same as page 1 of the PDF: three lines of text, scaled and rotated text, a hairline, a
      dashed line, a thick green round-joined stroke, a mustard-coloured CMYK box, a red-to-blue gradient, two overlapping
      see-through boxes (red and blue at 60 %), a 2×2 image (red, green, blue, yellow; enlarged, so blocky), and a
      yellow-to-green radial gradient in a triangle.
    - Zoom to 400 %: edges and text stay sharp.
    - **The first line ("Embedded TrueType...") can be selected and copied as text.** The second and third lines are
      drawn as outlines, so they can't; that is expected.
    - Page 2 is **landscape** (the page has `/Rotate 90`), the text reading left to right.
    - `report.txt` lists for page 1: CMYK, glyphs drawn as outlines, the stand-in font, the hairline and the sampled
      shading stops; page 2: exact.
11s. **Through a real queue.** With the "Chuvadi XPS Test" queue from 11g.
    **Spooler wait (11s, 11v, 11w, 11x and 11y; D-1016).** Each of these tests returns once the queue has taken the
    job; the spooler writes the port file later, sometimes minutes later (Arun's Windows 11 run: 7 seconds to about
    6 minutes). So each print records the file's time first (`$before`) and is followed by a wait block that polls
    until the queue is empty and the file is newer than `$before`, for up to 15 minutes. Open the file only after that;
    if a job is still listed after 15 minutes, or the time hasn't changed, stop and send the block's output.
    On a queue's first print the port file doesn't exist yet: the blocks then read its time as empty and wait for it
    to appear, without an error.
    Before each print, close every XPS Viewer window and any Edge tab showing a `chuvadi-queue` file (a viewer holding
    the file stops the spooler writing it), and run the blocks in one PowerShell window.
    ```powershell
    $env:CHUVADI_VECTOR_QUEUE = "Chuvadi XPS Test"
    ```
    ```powershell
    $before = (Get-Item C:\Users\Public\chuvadi-queue.xps -ErrorAction SilentlyContinue).LastWriteTime
    ```
    ```powershell
    dotnet test staging/Chuvadi.Print.Pdf.Vector.Tests -c Release --no-build --filter "FullyQualifiedName~The_sample_prints_through_the_queue"
    ```
    ```powershell
    $deadline = (Get-Date).AddMinutes(15); do { Start-Sleep -Seconds 5; $q = @(Get-PrintJob -PrinterName "Chuvadi XPS Test"); $f = Get-Item C:\Users\Public\chuvadi-queue.xps -ErrorAction SilentlyContinue } until (($q.Count -eq 0 -and $f.LastWriteTime -gt $before) -or (Get-Date) -gt $deadline); $q | Select-Object Id, DocumentName, JobStatus; $f | Select-Object LastWriteTime, Length
    ```
    Expected: 1 passed (the test checks `PagesPrinted` is 2: from rc.8 the queue reports the pages it printed, D-451),
    then the wait as above. Open `C:\Users\Public\chuvadi-queue.xps` in XPS Viewer: the same two pages as in 11r, on
    the queue's paper. Close XPS Viewer. Then the PDF queue:
    ```powershell
    $env:CHUVADI_VECTOR_QUEUE = "Chuvadi PDF Test"
    ```
    ```powershell
    $before = (Get-Item C:\Users\Public\chuvadi-queue.pdf -ErrorAction SilentlyContinue).LastWriteTime
    ```
    ```powershell
    dotnet test staging/Chuvadi.Print.Pdf.Vector.Tests -c Release --no-build --filter "FullyQualifiedName~The_sample_prints_through_the_queue"
    ```
    ```powershell
    $deadline = (Get-Date).AddMinutes(15); do { Start-Sleep -Seconds 5; $q = @(Get-PrintJob -PrinterName "Chuvadi PDF Test"); $f = Get-Item C:\Users\Public\chuvadi-queue.pdf -ErrorAction SilentlyContinue } until (($q.Count -eq 0 -and $f.LastWriteTime -gt $before) -or (Get-Date) -gt $deadline); $q | Select-Object Id, DocumentName, JobStatus; $f | Select-Object LastWriteTime, Length
    ```
    Expected: 1 passed, then the wait. Open `C:\Users\Public\chuvadi-queue.pdf` in Edge: the same pages, the first
    line selectable. Close the Edge tab. If a real printer is available (the HP Ink Tank), repeat once with its queue
    name and check the printout looks like the PDF.
    ```powershell
    $env:CHUVADI_VECTOR_QUEUE = $null
    ```
11v. **The queue's counts (rc.8, D-451).** With the "Chuvadi XPS Test" queue from 11g (the filter names the one
    test; a shorter one would also run 11x's):
    ```powershell
    $env:CHUVADI_VECTOR_QUEUE = "Chuvadi XPS Test"
    ```
    ```powershell
    $before = (Get-Item C:\Users\Public\chuvadi-queue.xps -ErrorAction SilentlyContinue).LastWriteTime
    ```
    ```powershell
    dotnet test tests/Chuvadi.Print.Tests -c Release --no-build --filter "FullyQualifiedName~The_queue_named_in_CHUVADI_VECTOR_QUEUE_reports_the_pages_it_printed"
    ```
    ```powershell
    $deadline = (Get-Date).AddMinutes(15); do { Start-Sleep -Seconds 5; $q = @(Get-PrintJob -PrinterName "Chuvadi XPS Test"); $f = Get-Item C:\Users\Public\chuvadi-queue.xps -ErrorAction SilentlyContinue } until (($q.Count -eq 0 -and $f.LastWriteTime -gt $before) -or (Get-Date) -gt $deadline); $q | Select-Object Id, DocumentName, JobStatus; $f | Select-Object LastWriteTime, Length
    ```
    Expected: 1 passed, then the wait. The test prints pages 1-2 of a three-page document through the Windows queue
    route and checks 2 pages, 2 impressions, 2 sheets and an audit page count of 2. `C:\Users\Public\chuvadi-queue.xps`
    then holds two A4 pages, each with one thin black bar, in a different place on each page. Close XPS Viewer. Then
    the PDF queue:
    ```powershell
    $env:CHUVADI_VECTOR_QUEUE = "Chuvadi PDF Test"
    ```
    ```powershell
    $before = (Get-Item C:\Users\Public\chuvadi-queue.pdf -ErrorAction SilentlyContinue).LastWriteTime
    ```
    ```powershell
    dotnet test tests/Chuvadi.Print.Tests -c Release --no-build --filter "FullyQualifiedName~The_queue_named_in_CHUVADI_VECTOR_QUEUE_reports_the_pages_it_printed"
    ```
    ```powershell
    $deadline = (Get-Date).AddMinutes(15); do { Start-Sleep -Seconds 5; $q = @(Get-PrintJob -PrinterName "Chuvadi PDF Test"); $f = Get-Item C:\Users\Public\chuvadi-queue.pdf -ErrorAction SilentlyContinue } until (($q.Count -eq 0 -and $f.LastWriteTime -gt $before) -or (Get-Date) -gt $deadline); $q | Select-Object Id, DocumentName, JobStatus; $f | Select-Object LastWriteTime, Length
    ```
    Expected: 1 passed, then the wait; `C:\Users\Public\chuvadi-queue.pdf` holds the same two pages. Close the Edge tab.
    ```powershell
    $env:CHUVADI_VECTOR_QUEUE = $null
    ```

11w. **Comments left out on the vector route (1.0.0, N1).** With the "Chuvadi XPS Test" queue from 11g:
    ```powershell
    $env:CHUVADI_VECTOR_QUEUE = "Chuvadi XPS Test"
    ```
    ```powershell
    $before = (Get-Item C:\Users\Public\chuvadi-queue.xps -ErrorAction SilentlyContinue).LastWriteTime
    ```
    ```powershell
    dotnet test staging/Chuvadi.Print.Pdf.Vector.Tests -c Release --no-build --filter "FullyQualifiedName~A_job_without_comments_prints_without_them"
    ```
    ```powershell
    $deadline = (Get-Date).AddMinutes(15); do { Start-Sleep -Seconds 5; $q = @(Get-PrintJob -PrinterName "Chuvadi XPS Test"); $f = Get-Item C:\Users\Public\chuvadi-queue.xps -ErrorAction SilentlyContinue } until (($q.Count -eq 0 -and $f.LastWriteTime -gt $before) -or (Get-Date) -gt $deadline); $q | Select-Object Id, DocumentName, JobStatus; $f | Select-Object LastWriteTime, Length
    ```
    Expected: 1 passed, then the wait. Open `C:\Users\Public\chuvadi-queue.xps` in XPS Viewer: one A4 page with **one
    blue square** on the left, and **no green square** on the right (the green square is a comment the job left out).
    Close XPS Viewer.

11x. **Tamil clusters and a font collection in XPS (1.0.0, G2 and G3).** With the same queue still set:
    ```powershell
    $before = (Get-Item C:\Users\Public\chuvadi-queue.xps -ErrorAction SilentlyContinue).LastWriteTime
    ```
    ```powershell
    dotnet test tests/Chuvadi.Print.Tests -c Release --no-build --filter "FullyQualifiedName~prints_tamil_clusters_and_a_collection_face"
    ```
    ```powershell
    $deadline = (Get-Date).AddMinutes(15); do { Start-Sleep -Seconds 5; $q = @(Get-PrintJob -PrinterName "Chuvadi XPS Test"); $f = Get-Item C:\Users\Public\chuvadi-queue.xps -ErrorAction SilentlyContinue } until (($q.Count -eq 0 -and $f.LastWriteTime -gt $before) -or (Get-Date) -gt $deadline); $q | Select-Object Id, DocumentName, JobStatus; $f | Select-Object LastWriteTime, Length
    ```
    Expected: 1 passed, then the wait. Open `C:\Users\Public\chuvadi-queue.xps` in XPS Viewer:
    - a heading line, then the Tamil word **கொம்பு** in large type, in LiPi Sans Tamil, drawn as a Tamil reader writes
      it: the vowel sign ெ before க and ா after it; ம் with its dot above; and **பு with a straight stroke down on the
      right**, not a loop. The page draws the glyphs the font's own shaping gives (D-1018): கொ is one cluster of three
      glyphs, ம் and பு are one glyph each for two characters;
    - then a line of Latin text, then two lines in Cambria: "Face 0 of cambria.ttc…" and "Face 1 of cambria.ttc…"
      (face 1 is Cambria Math; it looks much like face 0).

    Press Ctrl+F and search for கொம்பு (paste it from this page): **it is found**. Select the Tamil word and copy it
    into Notepad: Notepad shows கொம்பு, the same six characters. Close XPS Viewer. Then the PDF queue:
    ```powershell
    $env:CHUVADI_VECTOR_QUEUE = "Chuvadi PDF Test"
    ```
    ```powershell
    $before = (Get-Item C:\Users\Public\chuvadi-queue.pdf -ErrorAction SilentlyContinue).LastWriteTime
    ```
    ```powershell
    dotnet test tests/Chuvadi.Print.Tests -c Release --no-build --filter "FullyQualifiedName~prints_tamil_clusters_and_a_collection_face"
    ```
    ```powershell
    $deadline = (Get-Date).AddMinutes(15); do { Start-Sleep -Seconds 5; $q = @(Get-PrintJob -PrinterName "Chuvadi PDF Test"); $f = Get-Item C:\Users\Public\chuvadi-queue.pdf -ErrorAction SilentlyContinue } until (($q.Count -eq 0 -and $f.LastWriteTime -gt $before) -or (Get-Date) -gt $deadline); $q | Select-Object Id, DocumentName, JobStatus; $f | Select-Object LastWriteTime, Length
    ```
    ```powershell
    $env:CHUVADI_VECTOR_QUEUE = $null
    ```
    Expected: 1 passed, then the wait. Open `C:\Users\Public\chuvadi-queue.pdf` in Edge: **the same page, drawn the
    same**, பு again with the straight stroke. That is the PDF check: **the XPS above is the reference for the text**.

    **Known Microsoft Print to PDF limitation (D-1037, D-1039, D-1047): Ctrl+F may not find கொம்பு in this PDF.** கொ is
    one cluster drawn by three glyphs (ெ, க, ா) in a different order from its two characters, and the driver doesn't
    carry that cluster's text into the PDF intact. Two forms of it are known for the first three code points:
    - **replaced:** `U+FFFD U+FFFD U+FFFD U+0BAE U+0BCD U+0BAA U+0BC1` (what Windows 11 gave, 27 Dec 2026);
    - **visual order:** `U+0BC6 U+0B95 U+0BBE U+0BAE U+0BCD U+0BAA U+0BC1` (ெ க ா, each glyph's own character in the
      font, in drawing order), which a driver may write instead;

    instead of `U+0B95 U+0BCA U+0BAE U+0BCD U+0BAA U+0BC1`. The one-glyph clusters ம் and பு come out right. Chuvadi.Print's
    XPS is correct (XPS Viewer search and copy pass), and the same XPS printed from XPS Viewer gives the same PDF text,
    so it's the driver's handling. No change to Chuvadi's output is known to fix it. For comparison, Notepad's own print
    of கொம்பு gave `U+0BC6 U+0B95 U+0BBE U+0BAE U+0BCD` (visual order, with பு dropped). To see it, select the word in
    Edge, press Ctrl+C, and list what was copied:
    ```powershell
    [int[]][char[]]((Get-Clipboard) -join '') | ForEach-Object { 'U+{0:X4}' -f $_ }
    ```
    - **PASS:** the page draws right, and the PDF's text is the six characters, or one of the two lines above (record
      which, as "driver note: replaced" or "driver note: visual order").
    - **FAIL:** the page draws wrong; or the text after the first three code points isn't `U+0BAE U+0BCD U+0BAA U+0BC1`
      (ம்பு); or the XPS above fails search or copy.

    Close the Edge tab.

11y. **Two-sided printing on a one-sided queue (1.0.0, D-514 PR-02).** "Chuvadi PDF Test" (Microsoft Print to PDF)
    prints one side. The job asks for two-sided printing and 2 uncollated copies of a 3-page document:
    ```powershell
    $env:CHUVADI_ONE_SIDED_QUEUE = "Chuvadi PDF Test"
    ```
    ```powershell
    $before = (Get-Item C:\Users\Public\chuvadi-queue.pdf -ErrorAction SilentlyContinue).LastWriteTime
    ```
    ```powershell
    dotnet test tests/Chuvadi.Print.Tests -c Release --no-build --filter "FullyQualifiedName~prints_two_sided_jobs_one_sided_in_page_order"
    ```
    ```powershell
    $deadline = (Get-Date).AddMinutes(15); do { Start-Sleep -Seconds 5; $q = @(Get-PrintJob -PrinterName "Chuvadi PDF Test"); $f = Get-Item C:\Users\Public\chuvadi-queue.pdf -ErrorAction SilentlyContinue } until (($q.Count -eq 0 -and $f.LastWriteTime -gt $before) -or (Get-Date) -gt $deadline); $q | Select-Object Id, DocumentName, JobStatus; $f | Select-Object LastWriteTime, Length
    ```
    ```powershell
    $env:CHUVADI_ONE_SIDED_QUEUE = $null
    ```
    Expected: 1 passed, then the wait. Open `C:\Users\Public\chuvadi-queue.pdf` in Edge: **six pages**, with 1, 1, 2,
    2, 3 and 3 black bars, in that order, and **no blank page**. Before 1.0.0, the order was 1, 2, 1, 2, 3, 3. If the
    test fails because the driver reports two-sided printing, write that down as a driver note and paste the message.
    Close the Edge tab.

## D6. The rc.7 defaults on paper (D-436, Audit B P-01 and P-02)

From 1.0.0-rc.7 the default settings use the printer's own margins and turn landscape pages. Each check page is the
fake document's pastel page with a **black border at its own edge** and a red square at its top-left corner, so the
sheet shows how big the page was printed. "Microsoft Print to PDF" has no unprintable edge; a real printer has a few
millimetres.

11t. **On file** (the PDFs from step 9, in `print-verify-gdi`):
    ```powershell
    explorer "$env:USERPROFILE\Desktop\print-verify-gdi"
    ```
    Open `12-defaults-a4-portrait.pdf`, `13-defaults-a4-landscape.pdf` and `14-old-defaults-a4-portrait.pdf`.
    Expected:
    - **12:** the black border runs along all four edges of the A4 sheet, at most a millimetre or two in (the page
      printed at, or within a hair of, 100 %: Microsoft Print to PDF reports little or no unprintable edge).
    - **13:** the page is turned onto the portrait sheet (red square top-right, the long side vertical), and its
      border is just as close to all four edges.
    - **14 (the old defaults, set explicitly):** a white band about 13 mm wide all round between the sheet edge and
      the border (87.9 %), exactly as rc.6 printed with its defaults.
11u. **On paper, the HP Ink Tank** (raster over IPP; D-436, and D-456 for the printer's edge and a busy printer). The
    HP is reachable over Wi-Fi Direct from the Ubuntu laptop. On an Ubuntu live session nothing is kept after a reboot,
    so set up first (about 10 minutes; don't use `set -e` in this terminal, it closes the window on the first error):
    ```bash
    sudo apt-get update
    ```
    ```bash
    sudo apt-get install -y git dotnet-sdk-10.0
    ```
    ```bash
    git clone --branch feat/release-train-d428 https://github.com/arunshivab/chuvadi.git ~/chuvadi-rc4
    ```
    On a machine that already has the clone, bring it up to date instead:
    ```bash
    cd ~/chuvadi-rc4
    ```
    ```bash
    git fetch origin
    ```
    ```bash
    git checkout feat/release-train-d428
    ```
    ```bash
    git pull
    ```
    Then build:
    ```bash
    cd ~/chuvadi-rc4
    ```
    ```bash
    dotnet build samples/Chuvadi.Print.ManualTests -c Release
    ```
    Expected: 0 warnings, 0 errors. Join the printer's Wi-Fi Direct network, and first read what the printer reports,
    without printing anything:
    ```bash
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --ipp-info ipp://192.168.223.1/ipp/print
    ```
    Expected: the 62 groups pass, then `PASS  IPP printer report:` with the printer's state, the four
    `media-*-margin-supported` lists, `media-col-default`, the A4 entries of `media-col-ready` and `media-col-database`,
    and a line `Chuvadi lays A4 out with: left …, top …, right …, bottom … mm (…)`. **Check that line is not all 0**
    (on this HP about 3 mm each). If it is 0, stop and send the whole output: no sheet would show the fix. Then print
    the three check pages:
    ```bash
    dotnet run -c Release --no-build --project samples/Chuvadi.Print.ManualTests -- --rc7-paper ipp://192.168.223.1/ipp/print
    ```
    Expected: the same report under `INFO  printer report (before any job):`, then `INFO  sending 12-…`, `13-…` and
    `14-…`, each sent only when the printer has accepted it and finished the one before (it can sit for a minute while
    the HP prints). Then a `PASS  rc.7 paper check:` line with `printer hard margins` (the same values as the report)
    and three lines (12, 13, 14) with a job number, the scale and whether the page was turned. No
    `not accepting jobs` failure. Three sheets come out:
    - **12:** the black border visible on **all four sides**, with a white edge of about the reported margin (about
      3 mm) outside it.
    - **13:** the page turned onto the sheet, red square top-right, its border visible on all four sides just as in 12.
    - **14:** a clearly wider white band all round (13 mm plus the printer's edge), and the page not turned.
    Colours are off while the HP is low on yellow (the red marker prints magenta, the grey ramp pink); ignore colour.
    Photograph the three sheets side by side. **Your eyes decide:** if any border is missing on any side of 12 or 13,
    or 13 is not turned, stop and send the photo and the whole output.

## E. Sign-off and tag

12. **Record the result.** All steps that apply are PASS on both PCs. Note the PC names and Windows builds
    (`winver`) in the PR description.
13. **The 1.0.0 PR.** The version (`1.0.0` in the four project files, Chuvadi.Print.Pdf.Vector `0.2.0`) and the
    `## 1.0.0` CHANGELOG section are already in the one PR that brings G1, N1, G2, G3 and the guides (D-505). The
    Integrator dates the heading and gives the PR, CI-wait and merge blocks in its APPLY (D-432: `gh pr checks <PR#>
    --watch` in its own block before `gh pr merge`). This checklist, last of all the Windows 10 22H2 run, is the PR's
    final gate: merge only when every step that applies is PASS on both PCs.
14. **Tag.** After the merge:
    ```powershell
    git checkout main
    ```
    ```powershell
    git pull
    ```
    ```powershell
    git tag -s print-v1.0.0 -m "Chuvadi.Print 1.0.0"
    ```
    ```powershell
    git push origin print-v1.0.0
    ```
    **Wait for the Release run.** First find its id (the top line, workflow "Release", tag `print-v1.0.0`):
    ```powershell
    gh run list --workflow release.yml --limit 1
    ```
    Then watch it, with that id in place of `<run-id>`:
    ```powershell
    gh run watch <run-id> --exit-status
    ```
    Expected: the run ends green and the prompt returns; the Release workflow has built, tested, packed and published
    Chuvadi.Print 1.0.0. **If it fails, stop here** and send the output. Only then go on.
    Then the vector package, which depends on Chuvadi.Print 1.0.0, in the same way (the Integrator's APPLY has the
    exact blocks): tag `print-pdf-vector-v0.2.0`, push it, then `gh run list --workflow release.yml --limit 1` and
    `gh run watch <run-id> --exit-status` in their own blocks.

## Results

| Step | Win10 | Win11 | Notes |
|---|---|---|---|
| 1–8 | | | |
| 9–10 | | | |
| 11 | | | |
| 11a–11f | | | |
| 11g–11o | | | |
| 11p–11s (Pdf.Vector) | | | |
| 11t–11u (rc.7 defaults) | | | |
| 11v (rc.8 counts) | | | |
| 11w–11y (1.0.0 N1, G2, G3, D-514) | | | |
| 12–14 | | | |

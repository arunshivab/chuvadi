# Chuvadi.Print — printing from a browser without a dialog

A web page cannot choose a printer or skip the print dialog: `window.print()` always asks the user, unless the
browser itself was set up for it. This page lists what each browser allows, as its vendor documents it, and what
Chuvadi.Print offers instead.

**Checked:** 14 December 2026, against each vendor's own documentation and bug tracker (sources below). Browser
behaviour changes between versions: check the version you deploy.

## What the browsers allow

| Browser | Silent printing | How | Scope and limits |
|---|---|---|---|
| **Microsoft Edge** (Windows, macOS) | yes, from version 144 | the **`SilentPrintingEnabled`** policy (Group Policy, `MSEdge.admx`; mandatory only) | the print preview closes at once and the page prints **to the default printer with its default settings**; if the default is "Save as PDF", the file goes to Downloads. Not on Android or iOS. |
| **Microsoft Edge**, kiosk | yes | start with `--kiosk … --kiosk-printing` (registry or shortcut) | a kiosk browser only; default printer and settings. Edge kiosk mode (version 87 and later) also locks down the print settings UI. |
| **Google Chrome** (Windows) | yes, from version 144 | the **`SilentPrintingEnabled`** policy (Chromium enterprise policy; the published list gives Chrome on Windows from 144) | as Edge: default printer, default settings. Confirm the platforms in the Chrome Enterprise policy list for your version. |
| **Google Chrome**, kiosk | yes | start with `--kiosk --kiosk-printing` | default printer and settings; long-standing reports that it misbehaves on some platforms. |
| **ChromeOS** | through an app | the `chrome.printing` extension API | ChromeOS only; the extension chooses the printer and settings. |
| **Firefox** (Windows, macOS, Linux) | partly | the preference **`print.always_print_silent`** = true, set per profile or through the enterprise `Preferences` policy (the `print.` branch is allowed) | prints to the last-used printer (`print_printer`) or the system default. Mozilla's bug 1662471 (open) reports that it **sometimes silently does nothing**. The `PrintingEnabled` policy (Firefox 120) can only turn printing off. |
| Safari, mobile browsers | no | — | always the system print sheet. |

**What none of them can do:**
- pick a printer per document (all use the default printer, or the last one used);
- set copies, duplex, tray or page range from the page;
- leave out annotations;
- report whether the job printed.

Every one of them also needs the browser itself configured by an administrator, on every machine.

## What to use instead with Chuvadi.Print

For printing without a dialog from a web application, **keep printing out of the browser**:

1. **Hub and agent** (Chuvadi.Print.Remote).
   - The web server queues the job with its settings: printer, copies, duplex, page range, annotations off.
   - A print agent at the user's site prints it on the printer the job names, and reports the outcome and page counts
     back.
   - No browser setting is needed, and it works for every browser, including mobile ones.
   - This is the recommended route.
2. **Direct IPP from the server.** When the server can reach the printer (same network, VPN), it prints straight to
   it (`IppRoutes.CreateRouter`). No agent or browser is involved.
3. **A managed kiosk browser**, only where (1) and (2) are impossible.
   - Configure Edge or Chrome as above, and set the kiosk's default printer and its defaults (paper, duplex) in the
     operating system.
   - Produce a PDF with Chuvadi (Sheets, Docs or Layout) and open it for `window.print()`.
   - Accept that the page cannot choose the printer and cannot learn whether it printed.

## Sources

- Microsoft Learn, "Microsoft Edge – Policies: SilentPrintingEnabled" (supported Windows ≥ 144, macOS ≥ 144).
- Microsoft Learn, "Configure Microsoft Edge kiosk mode" (version 87 and later; UI print settings lockdown from 90).
- Chromium enterprise policy `SilentPrintingEnabled` (Chrome on Windows since version 144, as published in the
  policy list).
- Chrome command-line switches `--kiosk` and `--kiosk-printing` (Chromium issue tracker discussions).
- Chrome for Developers, `chrome.printing` API ("works only on ChromeOS").
- Mozilla Support, Firefox for Enterprise 120 release notes (`PrintingEnabled` policy); Mozilla bug 1662471
  (`print.always_print_silent` sometimes does nothing); Mozilla support answers on the `print.` preference branch in
  `policies.json`.

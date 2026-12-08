# Chuvadi.Mail.Mapi: platform readiness

Status as of 0.1.0.

## Verified

| Question | Answer | How it was checked |
|---|---|---|
| Managed code only? | Yes. No P/Invoke, no native library, no `unsafe`. | Source review of `src/Chuvadi.Mail.Mapi` and the shared compound-file reader. |
| Third-party packages? | None. Pure BCL. | CI scans `src/` and `shared/` for package references. |
| Code pages | .NET's in-box `CodePagesEncodingProvider` (no package on .NET 10). | Tests decode 932, 936, 1251, 1252 and 1253; the trimmed and NativeAOT test app decodes 932 and 1251 (HTML recovered from RTF). |
| Windows-only APIs? | None. | Source review. |
| Linux, Windows and macOS | Every unit test and the verification suite run on `ubuntu-latest`, `windows-latest` and `macos-latest`, and a failure on any of the three fails the run (macOS gates CI since D-482; its first full run passed every suite on 8 Dec 2026). | CI `build-and-test` matrix. |
| Target framework | Plain `net10.0`. | `Chuvadi.Mail.Mapi.csproj`. |
| Trim analyzers | 0 warnings with `IsTrimmable` and `IsAotCompatible` on; warnings are errors. | `dotnet build -c Release`. |
| Trimmed and NativeAOT publish | A small app opening a .msg and a TNEF stream (subject, attachment, RTF body and the HTML inside it, code pages 932 and 1251) published with `TrimMode=full` and with `PublishAot` (linux-x64, warnings as errors): no warnings, correct output. | CI's `trim-aot` job, on every change (`tests/Chuvadi.TrimSmoke`, `MailMapiChecks`). |
| Android | Compiles for `net10.0-android` with warnings as errors, calling the public API. | CI's `android-build` job, on every change (`tests/Chuvadi.AndroidSmoke`, `MailMapiSmoke`); it blocks a merge. |
| Thread safety | One message can be shared; reads of the underlying file are serialised. | Source review. |
| Memory | Bounded by the limits; .msg values are read lazily from the file or stream. | `DefaultLimits`, hardening and fuzz tests. |

## Not yet verified

- Android on a device or emulator: CI only compiles for it; nothing runs there.
- NativeAOT on platforms other than linux-x64. ReadyToRun is published in CI (`r2r-smoke`) but that job doesn't yet fail the run.
- Files saved by Outlook itself: none was available. The real-file tests use Apache POI's published test .msg files (test-only, never committed; read by CI's `third-party-corpus` job on every change, where a failure fails the run) and one real winmail.dat checked by hand. See TRACE.md.

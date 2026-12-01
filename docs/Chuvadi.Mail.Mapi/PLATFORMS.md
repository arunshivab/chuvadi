# Chuvadi.Mail.Mapi: platform readiness

Status as of 0.1.0.

## Verified

| Question | Answer | How it was checked |
|---|---|---|
| Managed code only? | Yes. No P/Invoke, no native library, no `unsafe`. | Source review of `src/Chuvadi.Mail.Mapi` and the shared compound-file reader. |
| Third-party packages? | None. Pure BCL. | CI scans `src/` and `shared/` for package references. |
| Code pages | .NET's in-box `CodePagesEncodingProvider` (no package on .NET 10). | Tests decode 932, 936, 1251, 1252 and 1253; the trimmed and NativeAOT test app decodes 932 and 1251 (HTML recovered from RTF). |
| Windows-only APIs? | None. | Source review. |
| Target framework | Plain `net10.0`. | `Chuvadi.Mail.Mapi.csproj`. |
| Trim analyzers | 0 warnings with `IsTrimmable` and `IsAotCompatible` on; warnings are errors. | `dotnet build -c Release`. |
| Trimmed and NativeAOT publish | A small app opening a .msg and a TNEF stream (subject, attachment, RTF body and the HTML inside it, code pages 932 and 1251) published with `TrimMode=full` and with `PublishAot` (linux-x64, warnings as errors): no warnings, correct output. | Run in the build environment; CI's `trim-aot` job runs it on every change once the smoke app includes this package. |
| Thread safety | One message can be shared; reads of the underlying file are serialised. | Source review. |
| Memory | Bounded by the limits; .msg values are read lazily from the file or stream. | `DefaultLimits`, hardening and fuzz tests. |

## Not yet verified

- Windows, macOS and Android: nothing platform-specific is used, but the tests have run on Linux only so far.
- NativeAOT on other platforms than linux-x64.
- Real Outlook-made files: the tests so far use spec-derived samples and test-built files. A corpus saved from Outlook is part of the plan.

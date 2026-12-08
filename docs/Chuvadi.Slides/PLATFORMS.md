# Chuvadi.Slides and Chuvadi.Slides.Legacy: platform readiness

What is verified and what is not, for a consumer that runs on more than Windows or trims or AOT-compiles its app.
Status as of 1.0.0. The macOS line was updated on 8 Dec 2026, when a macOS failure started failing CI (D-482, D-484).

## Verified

| Question | Answer | How it was checked |
|---|---|---|
| Managed code only? | Yes. No P/Invoke, no native library, no `unsafe`. | Source review of `src/Chuvadi.Slides`, `src/Chuvadi.Slides.Legacy` and the parts of `shared/Chuvadi.Internal` they compile. |
| Third-party packages? | None. Pure BCL. | CI scans `src/` and `shared/` for package references. |
| Cryptography | BCL only (`System.Security.Cryptography`: SHA-1, SHA-256, SHA-384, SHA-512, MD5, HMAC, AES), through the shared decryptors; RC4 for .ppt is the shared managed implementation. | Source review; the trim smoke app opens a password-protected .ppt trimmed, NativeAOT and ReadyToRun. |
| Code pages (.ppt properties) | `System.Text.Encoding.CodePages` is part of the BCL; the Legacy reader asks `CodePagesEncodingProvider.Instance` for the code page a property set declares, without registering it process-wide. | Source review; `Summary_information_with_code_page`. |
| Windows-only APIs? | None. | Source review. |
| Target framework | Plain `net10.0`, no `-windows` suffix, for both packages. | The two `.csproj` files. |
| Trim analyzers | 0 warnings with `IsTrimmable` and `IsAotCompatible` on; the build treats warnings as errors. | `dotnet build -c Release`. |
| Real trimmed publish | A self-contained `linux-x64` publish with `TrimMode=full` of the trim smoke app, with the Slides checks added (a `.pptx` built in memory with Tamil text and a picture, an embedded `.ppt`, an embedded password-protected `.ppt` with a picture, and a decompression bomb refused), built with no warnings and ran correctly. | Run in the build sandbox, 30 Nov 2026, on train-base 5 (tree `71a24b11…`). CI repeats it once the checks are merged (job `trim-aot`). |
| NativeAOT publish | The same app published with `PublishAot` (`linux-x64`, clang) built with no warnings and ran correctly. | Run in the build sandbox, 27 Nov 2026. |
| ReadyToRun publish | The same app published with `PublishReadyToRun` (`linux-x64`) built with no warnings and ran correctly. | Run in the build sandbox, 27 Nov 2026. |
| macOS | CI runs both packages' unit tests and the Slides end-to-end suite on `macos-latest`, in the same `build-and-test` matrix as Ubuntu and Windows. The first macOS run passed every suite on 8 Dec 2026. Since D-482, a macOS failure fails the CI run. | CI run 47903720282 on 8 Dec 2026; `.github/workflows/ci.yml` (job `build-and-test`). |
| Stack | Groups nested to the trusted maximum (64) read on a thread with a 256 KB stack, for `.pptx`, `.odp` and `.ppt`. | `StackTests`, `PptStackTests`. |
| Thread safety | A loaded `Presentation` is not changed after `Load`; each picture read opens its own view of the bytes. `SlidesReadOptions` may be shared; a load takes a snapshot of it. No mutable static state. | Source review; `Options_are_not_changed_by_a_load`. |
| Memory | The whole input is held once (at most `MaxInputBytes`); one XML part is parsed at a time; pictures are decompressed only when asked for. | Hostile-input suite. |

## Not yet verified

- **Android:** `SlidesSmoke.cs` in the Android smoke library calls both packages; it is compiled by CI's Android job
  once merged. The build sandbox has no Android workload, so it has not been compiled here. Nothing has run on a
  device.
- **NativeAOT on other platforms:** `linux-x64` only. `win-x64`, `osx-arm64` and Android are not run.
- **Browser WebAssembly:** out of scope.

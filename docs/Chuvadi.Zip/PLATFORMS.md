# Chuvadi.Zip: platform readiness

What is verified and what is not, for a consumer that runs on more than Windows or trims or AOT-compiles its app. Status as of 1.1.0 (the verification below was run on 1.0.2; 1.1.0 adds only managed code, no P/Invoke and no `unsafe`, and needs a re-run of the trim and AOT checks by CI). The 1.0.0 package on the release page does not carry the trim and AOT metadata; 1.0.1 and later do (D-227). Since 1.0.2 the resource limits are on by default; on Windows, extraction also refuses device names, names ending in a dot or space, and invalid characters.

## Verified

| Question | Answer | How it was checked |
|---|---|---|
| Managed code only? | Yes. No P/Invoke, no native library, no `unsafe`. | Source review of `src/Chuvadi.Zip` and `shared/Chuvadi.Internal`. |
| Third-party packages? | None. Pure BCL. | CI scans `src/` and `shared/` for package references. |
| Cryptography | BCL only (`System.Security.Cryptography`: AES, HMAC, PBKDF2). .NET uses the operating system's crypto library for these, so they work wherever .NET does. | Source review. |
| Windows-only APIs? | None. `OperatingSystem.IsWindows()` only selects Unix file-mode handling, the case rule for names and (since 1.0.2) the Windows file-name rules on extraction. | Source review. |
| Target framework | Plain `net10.0`, no `-windows` suffix. | `Chuvadi.Zip.csproj`. |
| Trim analyzers | 0 warnings with `IsTrimmable` and `IsAotCompatible` on; the build treats warnings as errors. | `dotnet build -c Release`. |
| Real trimmed publish | A self-contained `linux-x64` publish with `TrimMode=full` of a small app using Zip and Fonts built with no warnings and ran correctly. | Run in the build sandbox, 6 Nov 2026. |
| NativeAOT publish | A NativeAOT publish (`PublishAot`, `linux-x64`) of the same small app using Zip and Fonts builds with no warnings and runs correctly (zip round trip with plain, stored and AES-256 entries, `Verify`, wrong-password rejection). CI repeats it on every change (job `trim-aot`, `ubuntu-latest`, clang). | Run in the build sandbox on 6 Nov 2026; CI job `trim-aot` (PR #79) green. |
| Thread safety | One archive object is safe to share: each archive takes a per-archive lock, and there is no mutable static state. Separate archives are independent. | Source review. |
| Memory | Bounded: entries stream, and the decompression limits apply. | `HardeningTests`, `LargeEntryTests`. |

## Not yet verified

- **NativeAOT on other platforms:** verified on `linux-x64` only (CI job `trim-aot`). `win-x64`, `osx-arm64` and Android are not run.
- **macOS:** CI runs the Zip tests on macOS (`macos-latest`) on every change, and a failure there fails the workflow (D-482; it passed every suite for the first time on 8 December 2026). Whether it is also a required branch-protection check is a GitHub setting, not something in the repository.
- **Android:** CI builds a smoke library for the Android target framework on every change, and a failure fails the workflow. Nothing has run on a device. Treat Android as expected to work (nothing platform-specific is used), not proven.
- **ReadyToRun:** verified on `linux-x64` only. The CI job `r2r-smoke` publishes the test app that uses Zip with `PublishReadyToRun=true` (warnings are errors) and runs it; it was green on the main branch (run 43760060337, 16 November 2026). The job does not block a merge. `win-x64`, `osx-arm64` and Android are not run.
- **Browser WebAssembly**: out of scope.

## Startup cost (one measurement)

A trimmed hello-world started in 50 to 60 ms and 19 MB; a trimmed app using Zip and Fonts started in 131 to 144 ms and 26 to 27 MB. Most of the difference is JIT time for the first use, not the library's own work. This is one machine, one run; do not read it as a benchmark.

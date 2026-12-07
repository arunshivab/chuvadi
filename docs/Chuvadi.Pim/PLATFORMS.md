# Chuvadi.Pim: platform readiness (0.1.0)

| Question | Answer | How it was checked |
|---|---|---|
| Managed code only? | Yes. No P/Invoke, no `unsafe`, no native library. | Source review. |
| Third-party packages? | None. The encoding detector is shared Chuvadi source (`shared/Chuvadi.Internal/Text`, owner Markup), compiled in. | csproj. |
| Target framework | Plain `net10.0`. | csproj. |
| Trim and AOT analyzers | `IsTrimmable` and `IsAotCompatible` on; 0 warnings, warnings are errors. | `dotnet build -c Release`. |
| Trimmed publish | `linux-x64`, `TrimMode=full`, warnings as errors: 0 warnings, ran correctly (vCard 2.1 QP, Windows-1252 fallback, 4.0 round trip, iCalendar with a VTIMEZONE and an expanded recurrence). | A copy of the TrimSmoke app with the checks proposed for it, in this chat, 27 Nov 2026. |
| NativeAOT publish | Same app, `PublishAot`, `linux-x64`: 0 warnings, ran correctly. | Same. |
| Invariant globalization | Works (TrimSmoke uses `InvariantGlobalization=true`). Code pages need no ICU. IANA zone names are found from the OS tzdata on Linux. **Converting Windows zone names (for example "India Standard Time") to IANA needs ICU**, so in invariant mode on Linux such a TZID without a VTIMEZONE is `Unresolved`. Outlook always sends a VTIMEZONE, so this rarely matters. | Behaviour of `TimeZoneInfo`; see INTEROP.md. |
| Thread safety | Readers and writers are static and stateless. Read results are immutable, except `VCard`, which is not thread-safe while being changed. `CalendarTimeResolver` is thread-safe. A `VCardWriterOptions` collects notes, so use one per call. | Source review. |
| Memory | Bounded by the limits. | Limit tests. |

## Not yet verified
- **Windows and macOS:** these run in CI (ubuntu, windows, macOS). Windows time-zone behaviour, where Windows names
  are native, is to be checked on Arun's machine.
- **Android:** a compile check only. `PimStructuredSmoke` is proposed for AndroidSmoke; this chat has no Android
  workload. Nothing has run on a device.
- **NativeAOT:** checked on `linux-x64` only.

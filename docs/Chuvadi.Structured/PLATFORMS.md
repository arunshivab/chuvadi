# Chuvadi.Structured: platform readiness (0.1.0)

| Question | Answer |
|---|---|
| Managed code only | Yes; no P/Invoke, no `unsafe`. |
| Dependencies | Chuvadi.Zip (project reference, so a package dependency at release), plus the shared encoding detector compiled in. Nothing third-party. |
| Target | Plain `net10.0`; `IsTrimmable` and `IsAotCompatible` on, 0 analyzer warnings. |
| Trimmed and NativeAOT publish | `linux-x64`, warnings as errors: 0 warnings, ran correctly (gzipped DMARC report, TLS report, DTD refused, depth limit, windows-1252 declaration). Checked in this chat with a copy of TrimSmoke and the proposed checks, 27 Nov 2026. |
| Invariant globalization | Works (no ICU needed). |
| Thread safety | Static readers, no shared state. |

**Not yet verified:**
- Android: a compile check is proposed for AndroidSmoke, not run here.
- NativeAOT on platforms other than linux-x64.

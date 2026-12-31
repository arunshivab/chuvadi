# Chuvadi.Markup — Baseline Invariants

Invariants the package must always satisfy. Changes to these are deliberate, documented decisions.

- **M01 — Zero dependencies.** `src/Chuvadi.Markup` declares no `<PackageReference>` and no
  `<ProjectReference>`. Only the BCL (including `CodePagesEncodingProvider` for legacy mail charsets). Since
  2.0.0 it compiles one shared source folder into its own DLL, `shared/Chuvadi.Internal/Text` (the encoding
  detector and the WHATWG label table, internal, owned by Markup; D-424, D-429). The CI grep over `src/` and
  `shared/` enforces the no-third-party rule.
  Code provenance (D-53, D-106): since 1.1.0 the Markdown parser and HTML renderer are a clean-room
  implementation written from the CommonMark and GFM specifications, with its trace record in
  `docs/Chuvadi.Markup/cleanroom/` and the independent similarity reports in
  `docs/Chuvadi.Markup/similarity/`. The package contains no third-party code and no third-party notice.
  A change to the parser or renderer keeps its `TRACE` tags and trace entries current (the trace test
  fails otherwise).
- **M02 — Untrusted input is the normal case.** Every public entry point takes a `CancellationToken`
  and honours `MarkupLimits`. No input can cause a stack overflow (all tree walks are iterative; nesting
  past `MaxNestingDepth` is flattened, not rejected), super-linear time (parser work budget, linear
  delimiter algorithms, bounded active formatting list) or unbounded allocation (input, node, output,
  attribute, data-URI, table and definition caps). Malformed input never throws; only
  `ArgumentNullException`, `ArgumentOutOfRangeException` (invalid limits or policy values),
  `ArgumentException` (`PlainText.Read`: a stream that can't be read, or null limits),
  `MarkupLimitExceededException` and `OperationCanceledException` are documented. `PlainText.Read` with
  `PlainTextLimitAction.Truncate` (2.3.0) returns the first part with a report instead of throwing at its
  limits.
- **M03 — Follow the specifications.** Markdown follows the CommonMark 0.31.2 and GFM 0.29 specs
  (CommonMark 652/652; GFM 651/672; GFM extension tests 29/29, footnotes included), and where they are silent
  keeps the
  frozen behaviour pinned by the gate test (`tests/Chuvadi.Markup.Tests/Gate`); any change to that output
  is a rule-5 decision and refreezes the gate in the same PR. HTML parses into the DOM a browser builds
  (WHATWG HTML; html5lib tests). Deviations are listed in `DESIGN.md`, each with a reason.
- **M04 — Sanitizer is allowlist-only and network-free.** Nothing that can fetch, navigate or run is
  emitted unless the host's `IResourceResolver` supplies it, and even resolver output is never a
  script-capable URL. The sanitized output is a parser fixed point (re-parsing and re-sanitizing
  changes nothing); otherwise the plain-text fallback is returned.
- **M05 — Consumer requirements hold.** Requirements §9 (sanitizer strip list, strict and standard
  configurations) and §10 (Markdown feature list) are covered by `new SanitizerPolicy()` (strict), the
  policy switches (standard) and `MarkdownOptions.Gfm()`; see `SECURITY-MODEL.md` for the mapping.
- **M06 — Complete option coverage.** Every renderer, writer, sanitizer and text option is public.
  The sanitizer has no presets: `new SanitizerPolicy()` is the safest configuration and every capability
  is a switch. `MarkdownOptions.CommonMark()` / `Gfm()` (the two specifications) and
  `MarkupLimits.Strict()` return fresh mutable objects.
- **M08 — Generic names only (D-60).** Nothing in the library, its tests, samples or docs is named after
  an application or product; applications build their own policies in their own code.
- **M07 — Portable.** Builds and tests on Linux and Windows; no platform-specific APIs.

## Layer status

- **2.3.0 (this layer)** — `PlainText.Read` finished for viewers (D-899, D-943): opt-in truncation with a
  report (`PlainTextLimitAction.Truncate`, `PlainTextDocument.Truncation`, the `TextTruncated` warning), why bytes
  aren't UTF-8 (`FirstInvalidUtf8Offset`/`Byte`), an `InvalidBytesReplaced` warning, and NUL and line-end counts;
  the text unchanged and the default still `Throw`.
- **2.2.0** — CSS selector matching for style sheets (`CssSelectorList`: parse, `Matches`, specificity, CSSOM
  serialization), from the W3C and WHATWG specifications as a clean room (D-555, D-580). Markup stops at matching
  and specificity: the cascade and computed style are Layout's (D-580, no cascade helper in Markup).
- **2.1.0** — the audit fix release (D-505, D-506): the warnings channel (`MarkupWarning`, `…Detailed`
  methods), GFM footnotes (clean-room revision 11, on by default in GFM mode), front matter (off by default), form
  values as text, and every silent drop in the writer, sanitizer and plain-text layouts reported or kept.
- **2.0.0** — the D-428 train: `PlainText.Read` (the bounded byte reader on the shared detector),
  `MarkdownConverter.ToSafeHtml`, `MarkupLimits.Strict()` as the default everywhere, and Audit B's findings
  (`LastPass` and two unused members removed: the major version).
- **1.2.0** — clean-room revision 10, with the gate's `pins` set.
- **1.1.0** — the clean-room Markdown parser and renderer (D-106), the frozen gate as a test, `IsAotCompatible`.
- **1.0.0 (previews 1 and 2 before it)** — Markdown parser + AST + HTML renderer + Markdown writer; WHATWG HTML
  tokenizer, tree builder, DOM, serializer, charset sniffing; CSS syntax parser and serializer;
  allowlist sanitizer with a strict default and capability switches; plain text to HTML.
- **Planned:** nothing. The CHANGELOG has each version's detail.

## Build & test conventions (inherited from the monorepo)

- `TreatWarningsAsErrors=true`; the build must be warning-free.
- Tests: xUnit (`coverlet.collector`, `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio`),
  plain `Assert`. The shipped library never references these.
- Conformance data is vendored under `tests/Chuvadi.Markup.Tests/Conformance` with its licences:
  CommonMark spec 0.31.2 (CC BY-SA 4.0), GFM spec and extension tests (from the GFM repository, BSD-2 /
  CC BY-SA 4.0), html5lib-tests (MIT). The gate's frozen data and its provenance notice
  (`Gate/Data/NOTICE.txt`) are test data too. None of it ships in the package.
- The `samples/Chuvadi.Markup.ManualTests` console exposes verification groups (consumer scenarios: a
  mail client and a document viewer) that `tests/Chuvadi.Markup.Tests` drives as `[Fact]`s, and which also run end-to-end
  in CI.
- `dotnet run --project samples/Chuvadi.Markup.ManualTests -- --preview <folder>` additionally writes HTML
  pages (Markdown, a newsletter under both policies, plain text, windows-1252 mail) behind a no-network
  Content-Security-Policy, for visual verification in Edge / WebView2.

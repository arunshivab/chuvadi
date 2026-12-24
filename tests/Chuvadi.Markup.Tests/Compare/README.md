# M-06: reference comparison (D-197 a, D-429 T7)

Markup's Markdown output is compared with two reference implementations on 30,437 inputs:
- every frozen gate input, except the pathological set and inputs over 200,000 characters (one reference is
  super-linear on some of them);
- 20,000 inputs generated from a fixed seed;
- 42 fixed `probe-` inputs for the classes the D-505 feature-output audit found the corpus could not see (MK-14, D-509).

The references run **in CI only**. Nothing here is compiled into a package, and src/ and shared/ stay pure BCL.

| Reference | Pinned | Compared with Markup's |
|---|---|---|
| commonmark.js (CommonMark 0.31.2) | `package.json` and `package-lock.json`: commonmark 0.31.2 | `MarkdownOptions.CommonMark()` with the spec renderer options (raw HTML passed through, URLs kept, no tag filter) |
| cmark-gfm, via the cmarkgfm wheel (GFM 0.29 on CommonMark 0.29) | `requirements.txt`: cmarkgfm 2025.10.22 | `MarkdownOptions.Gfm()` with the GFM spec options (tag filter on); footnotes on in both since D-513 |

Both use the trusted-input limits (`new MarkupLimits()`).

## How to run (what CI does)

From the repository root, with .NET 10, Node.js 20 or later, and Python 3.10 or later:

```
dotnet build samples/Chuvadi.Markup.ManualTests -c Release
dotnet run -c Release --no-build --project samples/Chuvadi.Markup.ManualTests -- --compare-export artifacts/m06
npm ci --prefix tests/Chuvadi.Markup.Tests/Compare
node tests/Chuvadi.Markup.Tests/Compare/commonmark-js.mjs artifacts/m06
python3 -m pip install -r tests/Chuvadi.Markup.Tests/Compare/requirements.txt
python3 tests/Chuvadi.Markup.Tests/Compare/cmark-gfm.py artifacts/m06
dotnet run -c Release --no-build --project samples/Chuvadi.Markup.ManualTests -- --compare-check artifacts/m06
```

`--compare-check` fails (exit 1) when either of these happens:
- an input differs from a reference and isn't listed in `known-differences.txt`;
- a listed input no longer differs.

So any change in Markup's output on these 30,437 inputs, or in a reference's, is seen and has to be decided.
`artifacts/m06/report.txt` shows each new difference with a short snippet.

**Firewall:** the report contains reference output. It's for the Markup chat and the checker only, never for a
clean-room author.

`--compare-update artifacts/m06` rewrites `known-differences.txt` after a decided change. The list holds only the
engine and the case id, never reference output.

## What the differences are

The triage is in `docs/Chuvadi.Markup/reference-comparison.md`. In short:
- every difference falls into a known category;
- on the CommonMark side, there are 46 inputs where commonmark.js and cmark agree with each other and Markup
  differs. Every one of them contains U+000B, U+000C, U+00A0, U+2028, U+0085 (Arun's rulings), U+0000, or a symbol
  outside the BMP, which CommonMark 0.31.2 counts as punctuation.

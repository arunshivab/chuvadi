# Public RAR test corpus (optional, never committed)

Per D-443 the RAR test archives come from a public, test-only source and are **never committed to this repository**. Tests that need them are skipped when the files are absent, so a plain clone builds and tests green. This is the same pattern as the Pdf JPX corpus.

| Item | Value |
|---|---|
| Source | https://github.com/markokr/rarfile (folder `test/files`) |
| Pinned commit | `d2f7df6fc843dae356fd6b0a85971dc36fd6e757` |
| Licence | ISC (test files are part of the repository) |
| Environment variable | `CHUVADI_RAR_TEST_DATA` = the `test/files` folder |
| Tests | `RarCorpusTests.cs` (3 tests; skipped when the variable is unset or the folder is missing) |
| Expected values | `corpus-expected.json` (our own committed facts: status, names, sizes, CRC-32, directory flag, redirection) |

The expected values were checked against the corpus's `.exp` files (another program's output, used as an oracle only; the rarfile source code was not read, see `docs/Chuvadi.Zip.Rar/CLEAN-ROOM.md`) and against a raw header walk. If the variable is set but a listed file is missing, the test fails with a pin-mismatch message instead of skipping.

## Fetch (PowerShell 5.x; run each line separately)

    git clone --filter=blob:none --no-checkout https://github.com/markokr/rarfile.git C:\chuvadi-corpus\rarfile
    git -C C:\chuvadi-corpus\rarfile sparse-checkout set test/files
    git -C C:\chuvadi-corpus\rarfile checkout d2f7df6fc843dae356fd6b0a85971dc36fd6e757
    $env:CHUVADI_RAR_TEST_DATA = "C:\chuvadi-corpus\rarfile\test\files"
    dotnet test tests\Chuvadi.Zip.Rar.Tests

# Public 7z test corpus (optional, never committed)

Per D-443 the 7z test archives come from a public, test-only source and are **never committed to this repository**. Tests that need them are skipped when the files are absent.

| Item | Value |
|---|---|
| Source | https://github.com/apache/commons-compress (folder `src/test/resources`) |
| Pinned commit | `d890d5834a5155de14cc60d7ec6e6ec1cc08ac8d` |
| Licence | Apache-2.0 |
| Environment variable | `CHUVADI_7Z_TEST_DATA` = the `src/test/resources` folder |
| Tests | `SevenZipCorpusTests.cs` (5 tests; skipped when the variable is unset or the folder is missing) |
| Expected values | `Fixtures/corpus-expected.json` (our own committed facts for 37 archives; for the 70,001-entry archive only the count and the first entries) |

The expected values were checked against py7zr's listings (a dev-time check only; py7zr is not a dependency). Damaged, multi-volume part and header-encrypted archives are expected as `Damaged` and `EncryptedHeaders`. `COMPRESS-592.7z` (70,001 entries) must hit the default entry limit and list with a higher `MaxEntries`. If the variable is set but a listed file is missing, the test fails with a pin-mismatch message.

## Fetch (PowerShell 5.x; run each line separately)

    git clone --filter=blob:none --no-checkout https://github.com/apache/commons-compress.git C:\chuvadi-corpus\commons-compress
    git -C C:\chuvadi-corpus\commons-compress sparse-checkout set src/test/resources
    git -C C:\chuvadi-corpus\commons-compress checkout d890d5834a5155de14cc60d7ec6e6ec1cc08ac8d
    $env:CHUVADI_7Z_TEST_DATA = "C:\chuvadi-corpus\commons-compress\src\test\resources"
    dotnet test tests\Chuvadi.Zip.SevenZip.Tests

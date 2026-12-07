# Chuvadi.Zip.SevenZip - Changelog

## 0.1.0 (2026-12-08)

First release. A listing-only reader for 7z archives, on `Chuvadi.Zip` 1.1.0 or later. It never decodes entry data.

- **`SevenZipReader`** (`Open` and `TryOpen` for a path, bytes or stream; `Entries`, `Count`, `VersionMinor`). `TryOpen` returns an `ArchiveListStatus` instead of throwing for the cases a caller wants to branch on: `Ok`, `EncryptedHeaders`, `UnsupportedCoder`, `UnsupportedVersion`, `Damaged`.
- **Entry fields (`SevenZipEntryInfo`):** name and normalised name (`ArchivePathSafety`), `UnsafeReason`, directory, symlink and anti-item flags, size, CRC-32, modified time, Windows attributes, Unix mode, folder index, method name and an encrypted flag.
- **What the header may be:** plain, or LZMA or Copy compressed. A header packed with AES is reported as `EncryptedHeaders`; any other coder (LZMA2, BZip2, PPMd and so on) is `UnsupportedCoder`. LZMA2 headers are not read in 0.1.0.
- **Safety:** the signature header, start-header CRC, next-header CRC and every size and count are range-checked before use; the packed header is decoded with `LzmaDecoderStream` under the same `ZipExtractionLimits` as zip (default `Untrusted`: header size (`MaxCentralDirectoryBytes`, checked on both the packed and the decoded size), LZMA dictionary size, and the entry count and name length). Damage is `Damaged` or `ZipFormatException`; nothing is guessed.
- **Not in 0.1.0:** extraction, SFX stubs, multi-volume archives, LZMA2 headers.
- **Real-world cases (found by the public corpus):** an empty archive whose header still carries an empty `SubStreamsInfo` lists as `Ok` with no entries; archive-property ids and sizes are read as 7z numbers (not single bytes); an archive with no names property lists its entries with an empty `Name`, a null `NormalizedName` and an `UnsafeReason`.
- **Tests:** 48 in `Chuvadi.Zip.SevenZip.Tests`, checked against the listings that py7zr reports for archives it made, plus hand-built byte sequences; the checks were mutation-tested. Another 5 run only when `CHUVADI_7Z_TEST_DATA` points at the public commons-compress test files (never committed; see `tests/Chuvadi.Zip.SevenZip.Tests/CORPUS.md`); without it they are skipped. With it, 37 archives agree with py7zr's listings (the one difference is the unnamed-entry archive, where py7zr invents a name).
- **Depends on:** `Chuvadi.Zip` 1.1.0 or later.

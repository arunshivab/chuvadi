# Chuvadi.Zip.Rar - Changelog

## 0.2.0 (2026-12-24)

Lists RAR 5 archives behind an SFX stub. Still listing only, still no RAR extraction (there is no licence-clean source for the compression).

- **SFX stubs.** New `RarListerOptions.SfxScanBytes` (default 0: off). When positive, and the file does not start with a RAR signature, the lister scans that many bytes from the start for the RAR 5 signature and accepts a hit only when the first block header after it has a correct CRC-32 and a size of at most 64 KiB. `RarLister.ArchiveOffset` says where the archive began. A signature at byte 0 is always used as it is (a RAR 4 signature there still reports `UnsupportedVersion`); in a stub only the RAR 5 signature is searched for, so a RAR 4 SFX is not recognised. A negative value is `ArgumentOutOfRangeException`.
- **Invalid UTF-8 names (D-528 N-1).** New `RarEntryInfo.HasInvalidName` and `GetRawNameBytes()`: `Name` keeps U+FFFD where the stored bytes were not valid UTF-8, so two different invalid names can look equal; the flag and the raw bytes tell them apart.
- **Tests:** 39 (36 plus 3 that need the public corpus; they ran): 13 stub lengths around the 64 KiB scan-block boundary (the same boundary bug as in the 7z scanner was found and fixed before release), a decoy signature with a bad header CRC, no-scan and short-scan cases, damage at byte 0, and truncation.
- **Depends on:** `Chuvadi.Zip` 1.2.0 or later.

## 0.1.0 (2026-12-08)

First release. A listing-only reader for RAR 5 archives, on `Chuvadi.Zip` 1.1.0 or later. It never decompresses or extracts data.

- **`RarLister`** (`Open` and `TryOpen` for a path, bytes or stream; `Entries`, `Count`, `IsMultiVolume`, `IsSolid`, `HasRecoveryRecord`). `TryOpen` returns an `ArchiveListStatus`: `Ok`, `UnsupportedVersion` (RAR 4 and older), `EncryptedHeaders`, `Damaged`.
- **Entry fields (`RarEntryInfo`):** name and normalised name, `UnsafeReason`, directory, symlink and hard-link flags with the redirection type and target, size (and whether it is unknown), packed size, CRC-32 or BLAKE2sp hash, modified time, attributes, host OS, compression version, method, solid flag, dictionary size, encrypted flag, and volume-continuation flags.
- **Safety:** every header's CRC-32 is checked, vints are bounded (ten bytes), sizes and counts are range-checked, data areas are skipped without reading, and anything the format note does not describe is refused or skipped, never guessed. `Limits` defaults to `ZipExtractionLimits.Untrusted`.
- **Clean room:** written from the RARLAB "RAR 5.0 archive format" technical note only; see `docs/Chuvadi.Zip.Rar/CLEAN-ROOM.md` for the record and its caveats.
- **Not in 0.1.0:** extraction or decompression, encrypted headers, RAR 4, multi-volume joining, SFX stubs.
- **Tests:** 17 in `Chuvadi.Zip.Rar.Tests`, mutation-tested, prove the code follows the format note. Another 3 run only when `CHUVADI_RAR_TEST_DATA` points at the public rarfile test files (never committed; see `tests/Chuvadi.Zip.Rar.Tests/CORPUS.md`); without it they are skipped. With it, 51 real archives (made by WinRAR and RAR) list exactly as the corpus's own `.exp` files describe, covering CRC and BLAKE2sp, solid, multi-volume, symlinks, junctions, hard links, file copies, versions, encrypted data and encrypted headers, and RAR 1.5 to 4 files (reported as `UnsupportedVersion`).
- **Depends on:** `Chuvadi.Zip` 1.1.0 or later.

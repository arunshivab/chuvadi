# Chuvadi.Zip guide

Namespace `Chuvadi.Zip`. Everything below is public API.

## Reading

| Task | API |
|---|---|
| Open | `ZipReader.Open(string path / byte[] / ReadOnlyMemory<byte> / Stream, ZipReaderOptions?)`, `OpenAsync(Stream, ...)` |
| List | `reader.Entries`, `Count`, `Comment`, `IsZip64`, `PrefixLength`, `FindEntry(name)` |
| Entry metadata | `ZipEntryInfo`: `Name`, `FileName`, `NormalizedName`, `IsSafePath`, `UnsafeReason`, `Size`, `CompressedSize`, `Crc32`, `CompressionMethod`/`RawMethod`, `Encryption`, `AesVersion`, `IsZip64`, `IsSupported`, `IsDirectory`, `LastModified`, `Comment`, `HostSystem`, `ExternalAttributes`, `UnixMode`, `DosAttributes`, `IsSymlink`, `IsSpecial`, `IsUtf8Name`, `HasInvalidName`, `GetRawNameBytes()`, `HasInvalidTimestamp`, `GeneralPurposeFlags` |
| Read content | `OpenRead(entry, password?)` (verifying stream), `ReadAllBytes`, `ReadAllText`, `CopyTo`, `CopyToAsync` |
| Verify everything | `Verify(password?, ct)` - reads every entry, checks CRC-32 / AES MAC / limits |
| Extract | `ExtractTo(dir, ZipExtractOptions?)`, `ExtractToAsync`, `ExtractEntries(...)` |

`OpenRead` returns a stream that decompresses, decrypts, counts and checks as you read. CRC-32 and the AES authentication code are checked when the stream reaches its end: **read to the end** (`ReadAllBytes`, `CopyTo` and `Verify` do) before trusting an entry as intact. Several entry streams may be open on one reader at once.

Passwords: `ZipReaderOptions.Password` is the default; every `OpenRead`/`ReadAll*`/`ExtractOptions` call can override it. A missing or wrong password throws `ZipPasswordRequiredException` (`WrongPassword` tells which). AES uses UTF-8; legacy ZipCrypto uses `LegacyPasswordEncoding` (default UTF-8).

Non-seekable input streams are copied into memory (never to disk) up to `MaxBufferedBytes` (default 256 MiB), then `ZipLimitExceededException(BufferedBytes)`.

## Writing

`ZipWriter.Create(path | Stream, ZipWriterOptions?)`, `ZipWriter.ToBytes(w => ...)`.

| Task | API |
|---|---|
| Bytes / text | `AddBytes`, `AddText` |
| Stream / file | `AddStream(Async)`, `AddFile(Async)` (timestamp and, on Unix, permissions recorded) |
| Streaming entry | `using var s = writer.CreateEntry(name, options);` write, dispose (one open entry at a time) |
| Directory entry | `AddDirectory("name")` |
| Whole tree | `AddDirectoryTree(src, ZipDirectoryOptions?)` or `src.ZipDirectory(zip)` |
| Finish | `Finish()` or `Dispose()` writes the central directory; `Comment` is written then |

`ZipWriterOptions`: `DefaultLevel`, `DefaultMethod`, `Zip64` (Auto/Always/Never), `Password`, `Encryption` (a password alone selects AES-256), `AesVersion` (AE-2 default), `Comment`, `HostSystem`, `LeaveOpen`, `DefaultLastModified` (set it for reproducible archives), `WriteExtendedTimestamps`, `AllowDuplicateNames`, `MaxNameBytes`.
`ZipEntryOptions` overrides per entry: `Method`, `Level`, `Comment`, `LastModified`, `UnixMode`, `DosAttributes`, `ExternalAttributes`, `Encryption`, `Password`, `ExpectedSize`, `Zip64`.

Seekable output: sizes and CRC are patched into the local header. Non-seekable output (pipes, network streams): data descriptors are used. Memory is bounded either way; no temporary files exist.

**Large streamed entries.** The writer must know before the data whether an entry needs Zip64. `AddBytes`, `AddFile` and `AddStream` on a seekable source supply the size automatically. For `CreateEntry` on an unknown-length source that might pass 4 GiB, set `ExpectedSize` or `Zip64 = true`; otherwise the writer throws `ZipLimitExceededException(Zip64Required)` at the 4 GiB mark instead of producing a broken archive.

Writing ZipCrypto is refused (`ZipUnsupportedException`).

## One entry from memory, with a password and limits

The case of a viewer that gets an encrypted archive as bytes (an attachment) and shows one entry:

1. Open from memory: `ZipReader.Open(byte[])`, `Open(ReadOnlyMemory<byte>)` or `Open(Stream)`. Nothing is written to disk.
2. The limits are on by default (the `Untrusted` values, since 1.0.2). Pass your own to change them: `new ZipReaderOptions { Limits = new ZipExtractionLimits { MaxEntryBytes = ..., MaxCompressionRatio = ... } }`. Limits count the bytes actually produced, not the sizes the header claims; the ratio limit does not apply to entries under 1 MiB.
3. Find the entry (`FindEntry(name)` or `Entries`), then `ReadAllBytes(entry, password)`, or `OpenRead(entry, password)` for a stream. Read to the end before trusting the result.

What to catch:

| Exception | Meaning |
|---|---|
| `ZipPasswordRequiredException` | No password (`WrongPassword` false) or a wrong password (`WrongPassword` true). For a ZipCrypto entry it is also thrown, with `ZipIntegrityException` as `InnerException`, when a wrong password passes the format's one-byte check (about 1 time in 256) and the data then fails its CRC-32 or decompression. AES wrong passwords are detected reliably. |
| `ZipLimitExceededException` | A limit was reached while reading. |
| `ZipUnsupportedException` | The entry uses PPMd, another method this library does not read, or strong encryption: it lists fine but cannot be read. (Stored, Deflate, Deflate64, BZip2 and LZMA are read.) |
| `ZipIntegrityException` | The data is damaged (CRC-32 or AES authentication failed). |
| `ZipFormatException` | The bytes are not a zip. All of the above derive from it. |

Supported encryption: WinZip AES-128/192/256 (AE-1 and AE-2) and ZipCrypto, both for reading; the writer produces AES only.

## Limits (`ZipExtractionLimits`)

`MaxEntries`, `MaxEntryBytes`, `MaxTotalBytes` (summed over everything one reader produces), `MaxCompressionRatio` (entries under 1 MiB exempt), `MaxTotalCompressionRatio` (declared total over compressed total, once the total passes 1 MiB; since 1.1.0), `MaxDictionaryBytes` (LZMA window; since 1.1.0), `MaxPathDepth`, `MaxNameLength`, `MaxCentralDirectoryBytes`. Two presets: `ZipExtractionLimits.Untrusted` and `ZipExtractionLimits.None`.

**The default is `Untrusted` (since 1.0.2).** A reader opened without limits set refuses, with `ZipLimitExceededException` (`Limit`, `Maximum`, `EntryName`): more than 10,000 entries, an entry over 512 MiB, more than 2 GiB in total, a ratio over 200 on an entry of 1 MiB or more, a total ratio over 200 once the declared total passes 1 MiB, an LZMA dictionary over 64 MiB, names deeper than 32 folders or longer than 1,024 characters, and a central directory over 64 MiB. This holds for every way of reading: from a path, from memory (`byte[]`, `ReadOnlyMemory<byte>`, `Stream`), the extension methods, `OpenRead`, `ReadAllBytes`, `ReadAllText`, `CopyTo`, `Verify` and all `Extract*` methods.

For an archive you trust (one you made yourself, say), opt out on purpose:

```csharp
var trusted = new ZipReaderOptions { Limits = ZipExtractionLimits.None };
using var reader = ZipReader.Open("backup.zip", trusted);
```

`Limits` cannot be null. Know the ceiling: the total cap is 2 GiB. Since 1.1.0 the total ratio limit stops a small archive of thousands of tiny entries from expanding hundreds of times, but an archive that really is large can still produce up to 2 GiB. If your app can only afford less, set your own `MaxTotalBytes`.

**Existing files (since 1.0.2).** `ZipExtractOptions.Overwrite` defaults to `ZipOverwritePolicy.Fail`: extracting an entry whose file already exists throws `IOException` and leaves the file alone, so an archive cannot silently replace what is in the target folder. Choose on purpose: `Overwrite` replaces, `Skip` keeps the existing file and lists the entry in `SkippedExisting`. Since 1.1.0 the check happens before anything is written: an existing file, an unsafe path or a case-only collision stops `ZipReader` extraction with the folder untouched (`ZipTargetExistsException`, an `IOException` that names the entry and the file). An archive with two entries of the same name fails under `Fail` before the first is written. `TarArchiveReader` reads forward only, so it cannot plan ahead.

**Windows file names.** On Windows, extraction also refuses (or skips, with `ZipUnsafePathPolicy.Skip`) names with a device-name segment (`CON`, `NUL`, `COM1`, `LPT1`, also with an extension), a segment ending in a dot or a space, and characters that are not valid in Windows names. Since 1.1.0, two entries that differ only in letter case (`a.txt`, `A.TXT`) are refused on Windows and macOS, because the target treats them as one file: `ZipUnsafePathException`, or skipped with `Skip`. Identical names and two directories differing only in case are allowed.

## LZMA (since 1.1.0)

`ZipReader` reads zip method 14 (LZMA) entries like any other. For raw LZMA data outside a zip (for example a 7z or `.lzma` payload you already unwrapped), use the stream directly:

```csharp
using var lz = new LzmaDecoderStream(compressed, properties /* 5 bytes */, uncompressedSize, new LzmaDecoderOptions { MaxDictionaryBytes = 16 << 20 });
lz.CopyTo(destination);
```

Pass the declared size when you know it (-1 when unknown, then `MaxOutputBytes` is the cap). Truncated data and an end marker before the declared size throw `ZipIntegrityException`.

## Tar (since 1.1.0)

```csharp
using var tar = TarArchiveReader.Open("backup.tar");
TarEntryInfo? e;
while ((e = tar.GetNextEntry()) is not null)
{
    Console.WriteLine($"{e.Name} {e.Size}");
    if (e.IsFile && e.Name.EndsWith(".txt")) { var bytes = tar.ReadCurrentBytes(); }
}
// or extract everything with the zip protections:
using var t2 = TarArchiveReader.Open("backup.tar");
t2.ExtractTo(@"C:\out");
```

A tar has no index, so the reader is forward-only; moving to the next entry skips what was not read. Limits come from `TarReaderOptions.Limits` (default `Untrusted`). Sparse files are refused; links are never created; devices and FIFOs are skipped and listed in `SkippedSpecial`. `.tar.gz` and `.tgz` open the same way (see Gzip below).

## 7z and RAR (separate packages)

`Chuvadi.Zip.SevenZip` (`SevenZipReader`) and `Chuvadi.Zip.Rar` (`RarLister`) list the entries of 7z and RAR 5 archives under the same limits and the same path checks. They never extract. `TryOpen` returns an `ArchiveListStatus` for archives they cannot list (encrypted headers, an unsupported version or method, damage).

## Exceptions

```
Exception
 |- ZipFormatException            malformed archive
 |   |- ZipLimitExceededException a configured limit tripped (Limit, Maximum, EntryName)
 |   |- ZipUnsafePathException    zip-slip / symlink / link escape (EntryName)
 |   |- ZipIntegrityException     bad CRC, bad AES MAC, truncated, lying header, overlap, name mismatch
 |   `- ZipUnsupportedException   PPMd/..., split archives, strong encryption, ZipCrypto write
 `- InvalidOperationException
     `- ZipPasswordRequiredException  missing or wrong password (WrongPassword)
```
Cancellation raises `OperationCanceledException`.

## Cancellation

All async methods and `Verify`, `AddDirectoryTree`, `ZipDirectory*`, `ToZip*`, `ExtractTo*` take a `CancellationToken`, checked between entries and between buffers. Disk and in-memory stream I/O inside a buffer is synchronous, so cancellation latency is one 80 KiB buffer.

## Known limits

Zip: Stored and Deflate (read and write); LZMA (1.1.0), Deflate64 and BZip2 (1.2.0), read only; no PPMd; no split archives; strong (PKWARE) encryption unsupported; no forward-only zip reader; no in-place update of an existing archive. Tar is read-only and forward-only. RAR and 7z are listed, not extracted, by separate packages.


## Gzip and .tar.gz (1.1.0)

```csharp
// one gzip file, with the Untrusted limits by default
byte[] data = GzipReader.ReadAllBytes("log.txt.gz");
using (var s = GzipReader.OpenRead("big.gz")) { /* s.Name, s.LastModified, s.MemberCount ... */ }

// a .tar.gz: the same reader as for .tar, gzip is detected from the first bytes
using var tar = TarArchiveReader.Open("backup.tar.gz");
tar.ExtractTo(@"C:\restore");
```

What is checked: every member's CRC-32 and size, truncation anywhere (`ZipIntegrityException`), header fields (capped, `MaxHeaderFieldBytes`), the number of members (`MaxMembers`, 1000), the output against `Limits` (entry, total, ratio and total ratio; the ratio is checked once the output passes 1 MiB). Zero padding at the end is allowed (`MaxPaddingBytes`); other bytes after the last member are an error unless `GzipReaderOptions.AllowTrailingData` is true. For `.tar.gz` the gzip trailer is verified at the end of the tar, so a damaged file is reported even if every entry read well. `TarReaderOptions.Compression` can force `Gzip` or `None`; the default `Auto` decides from the magic bytes. The decoder is our own managed inflater (about 100 MiB/s); `ReadAsync` completes synchronously. Writing gzip is not offered. `.tar.bz2` is not read in 1.2.0 (bzip2 files themselves are; see below).

## LZMA2, Deflate64 and bzip2 (since 1.2.0)

Read only, our own managed decoders, same limits and integrity rules as above.

```csharp
// bzip2 file (concatenated streams read as one; limits default to Untrusted)
using var bz = BZip2Reader.OpenRead("log.bz2");
bz.CopyTo(output);

// LZMA2 data with its one property byte (from a 7z coder or an .xz-less raw stream)
using var lz = new Lzma2DecoderStream(input, new byte[] { 0x18 }, uncompressedSize);
```

Zip entries with method 9 (Deflate64) and 12 (bzip2) read through `ZipReader.OpenRead` like any other; `IsSupported` is true for them. What is checked for bzip2: every block CRC and the combined CRC, all table and count ranges, truncation (`ZipIntegrityException`), the number of concatenated streams (`MaxStreams`, 1,000) and the output against `Limits`. bzip2 can expand a few dozen bytes into gigabytes, so keep the default limits for untrusted input. A "randomised" block (bzip2 0.9.0 only) is `ZipUnsupportedException`. `Lzma2DecoderStream` checks the chunk rules (dictionary reset first, properties before LZMA chunks, exact chunk ends, no match before the last dictionary reset) and `LzmaDecoderOptions.MaxDictionaryBytes` / `MaxOutputBytes`. Not offered: writing any of these, `.tar.bz2`, `.xz`.

## What extraction says it did not do (1.2.0)
`ZipExtractionResult` lists, by entry name, everything that was not written as the archive described it: `SkippedUnsafe`, `SkippedExisting`, `SkippedSymlinks`, `SkippedFiltered`, `SkippedSpecial` (FIFOs, devices and sockets, now for zip as well as tar), `InvalidNames` (written under a name with U+FFFD because the stored UTF-8 was invalid; use `ZipEntryInfo.GetRawNameBytes()` for the real bytes) and `InvalidTimestamps` (the archive recorded only an invalid DOS date, so no time was stamped). `AttributeConflicts` (a Unix or macOS entry with a file type that is also marked as a directory by the DOS directory bit or a trailing slash; for the bit the Unix type decided). A directory entry that carries data is refused (`ZipFormatException`) before anything is written. `ZipWriter.Warnings` says when the DOS directory attribute was put on a file entry (written as given, not refused).

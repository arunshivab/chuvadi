# Chuvadi.Zip

Pure-BCL zip library for .NET 10. No NuGet dependencies, no temporary files, no native code.

- Read and write from **path, stream or byte array**
- **Streaming** entries in both directions with bounded memory
- **Zip64** (large entries, large archives, more than 65,535 entries), automatic or forced
- **WinZip AES** encryption: AES-128/192/256, AE-1 and AE-2, read and write
- Legacy **ZipCrypto** read (writing it is deliberately refused: it is broken)
- **Zip-slip protection**, symlink policy, link-escape checks on extraction
- **Zip-bomb limits** (entry count, entry/total size, compression ratio per entry and in total, depth, name length, central-directory size) enforced on the bytes actually produced, with documented exceptions
- **LZMA** (zip method 14) read, and a public `LzmaDecoderStream` for raw LZMA (since 1.1.0)
- **LZMA2** (`Lzma2DecoderStream`), **Deflate64** (zip method 9) and **bzip2** (zip method 12, plus `BZip2Reader` / `BZip2DecoderStream` for `.bz2` files) read, our own managed decoders under the same limits (since 1.2.0)
- **Gzip** (`GzipReader`, `GzipDecoderStream`) and **`.tar.gz`**: our own reader; every member's CRC-32 and size checked, truncation reported, header fields, member count and output capped, with the `Untrusted` limits by default (since 1.1.0)
- **Tar** (`TarArchiveReader`): forward-only list, read and extract of V7, ustar, GNU and pax, with checksums verified and the same path protection; `.tar.gz` and `.tgz` open the same way (since 1.1.0)
- Lying-header, overlapping-entry and local/central name-mismatch detection
- CRC-32 and AES authentication verified on every read
- `CancellationToken` on every long-running path
- Comments, timestamps (DOS and extended), Unix permissions, DOS attributes, UTF-8 and legacy code-page names
- Directory to zip, zip to directory, deterministic output when you want it

```csharp
using Chuvadi.Zip;

// Write
using (var zip = ZipWriter.Create("out.zip", new ZipWriterOptions { Password = "s3cret" }))   // AES-256
{
    zip.AddText("readme.txt", "hello");
    zip.AddFile("data/report.pdf", @"C:\work\report.pdf");
    zip.AddDirectoryTree(@"C:\work\assets", new ZipDirectoryOptions { EntryPrefix = "assets" });
}

// Read
// Resource limits are on by default (the Untrusted values). For an archive you trust:
//   new ZipReaderOptions { Limits = ZipExtractionLimits.None }
using var reader = ZipReader.Open("out.zip", new ZipReaderOptions
{
    Password = "s3cret",
});
foreach (var e in reader.Entries)
    Console.WriteLine($"{e.Name}  {e.Size} bytes  {e.Encryption}");
string text = reader.ReadAllText(reader.FindEntry("readme.txt")!);
reader.ExtractTo(@"C:\out");

// One-liners
@"C:\work".ZipDirectory("work.zip");
"work.zip".ExtractTo(@"C:\restore");
```

7z and RAR 5 archives can be listed (not extracted) with the separate packages `Chuvadi.Zip.SevenZip` and `Chuvadi.Zip.Rar`.

See `docs/Chuvadi.Zip` in the repository for the full guide, the security model and interoperability results.

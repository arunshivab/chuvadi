# Chuvadi.Zip.SevenZip guide

`SevenZipReader` lists the entries of a 7z archive. It does not extract.

```csharp
using Chuvadi.Zip;
using Chuvadi.Zip.SevenZip;

var status = SevenZipReader.TryOpen(@"C:\data\backup.7z", out var reader);
switch (status)
{
    case ArchiveListStatus.Ok:
        foreach (var e in reader!.Entries)
            Console.WriteLine($"{e.Name}  {e.Size}  CRC {e.Crc32:X8}  {e.Method}");
        break;
    case ArchiveListStatus.EncryptedHeaders: /* names are encrypted; nothing can be listed */ break;
    case ArchiveListStatus.UnsupportedCoder: /* header uses a coder other than Copy, LZMA, LZMA2 or AES */ break;
    default: /* UnsupportedVersion or Damaged */ break;
}
```

`Open` does the same but throws (`ZipFormatException`, `ZipUnsupportedException`, `ZipLimitExceededException`) instead of returning a status.

## Reading the entries safely
`Name` is what the archive says. `NormalizedName` is null and `UnsafeReason` is set when the name would escape a target folder (absolute, `..`, drive colon, NUL); use `ArchivePathSafety` from Chuvadi.Zip for your own checks. A symlink is listed, never followed.

## Limits
`SevenZipReaderOptions.Limits` defaults to `ZipExtractionLimits.Untrusted` and caps the header size (packed and decoded), the LZMA dictionary and the entry count and name length.

## What is not read
Entry data, encrypted headers, headers packed with a coder other than LZMA, LZMA2 or Copy, and multi-volume sets. Each is reported by status, not guessed.

## Archives without names, empty archives
An archive whose header has no names property still lists: each entry has `Name == ""`, `NormalizedName == null` and an `UnsafeReason`, so extraction code that honours `NormalizedName` skips it. An archive with no files at all (including one that carries an empty `SubStreamsInfo`) is `Ok` with `Count == 0`.

## Archives behind an SFX stub (since 0.2.0)
By default the file must start with the 7z signature. Set `SevenZipReaderOptions.SfxScanBytes` (for example `4 * 1024 * 1024`) to look for the archive inside the first that many bytes; a hit counts only when its start-header CRC is right, so a signature inside the stub's own data is skipped. `reader.ArchiveOffset` is where the archive began (0 for a plain file). Scanning is off by default so that an ordinary file is never searched. A signature at byte 0 is always used as it is.

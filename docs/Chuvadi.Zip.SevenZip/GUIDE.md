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
    case ArchiveListStatus.UnsupportedCoder: /* header uses LZMA2 or another coder */ break;
    default: /* UnsupportedVersion or Damaged */ break;
}
```

`Open` does the same but throws (`ZipFormatException`, `ZipUnsupportedException`, `ZipLimitExceededException`) instead of returning a status.

## Reading the entries safely
`Name` is what the archive says. `NormalizedName` is null and `UnsafeReason` is set when the name would escape a target folder (absolute, `..`, drive colon, NUL); use `ArchivePathSafety` from Chuvadi.Zip for your own checks. A symlink is listed, never followed.

## Limits
`SevenZipReaderOptions.Limits` defaults to `ZipExtractionLimits.Untrusted` and caps the header size (packed and decoded), the LZMA dictionary and the entry count and name length.

## What is not read
Entry data, encrypted headers, headers packed with LZMA2 or other coders, SFX stubs and multi-volume sets. Each is reported by status, not guessed.

## Archives without names, empty archives
An archive whose header has no names property still lists: each entry has `Name == ""`, `NormalizedName == null` and an `UnsafeReason`, so extraction code that honours `NormalizedName` skips it. An archive with no files at all (including one that carries an empty `SubStreamsInfo`) is `Ok` with `Count == 0`.

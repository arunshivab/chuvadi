# Chuvadi.Zip.SevenZip

Listing-only reader for 7z archives, on Chuvadi.Zip. Pure BCL, no dependencies other than Chuvadi.Zip.

```csharp
using Chuvadi.Zip;
using Chuvadi.Zip.SevenZip;

var status = SevenZipReader.TryOpen("archive.7z", out var reader);
if (status == ArchiveListStatus.Ok)
    foreach (var e in reader!.Entries)
        Console.WriteLine($"{e.Name}  {e.Size}  {e.Method}");
```

It reads the file list only. It never decodes entry data. See the package docs for what is and is not read.

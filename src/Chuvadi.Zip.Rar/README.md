# Chuvadi.Zip.Rar

Listing-only reader for RAR 5 archives, on Chuvadi.Zip. Pure BCL, no dependencies other than Chuvadi.Zip. It never extracts or decompresses data.

```csharp
using Chuvadi.Zip;
using Chuvadi.Zip.Rar;

var status = RarLister.TryOpen("archive.rar", out var lister);
if (status == ArchiveListStatus.Ok)
    foreach (var e in lister!.Entries)
        Console.WriteLine($"{e.Name}  {e.Size}");
```

Written from the RARLAB "RAR 5.0 archive format" note only. See docs/Chuvadi.Zip.Rar/CLEAN-ROOM.md.

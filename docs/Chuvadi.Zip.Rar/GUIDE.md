# Chuvadi.Zip.Rar guide

`RarLister` lists the entries of a RAR 5 archive. It does not decompress or extract.

```csharp
using Chuvadi.Zip;
using Chuvadi.Zip.Rar;

var status = RarLister.TryOpen(@"C:\data\old.rar", out var lister);
if (status == ArchiveListStatus.Ok)
    foreach (var e in lister!.Entries)
        Console.WriteLine($"{e.Name}  {e.Size}  {(e.IsEncrypted ? "encrypted" : "")}");
else if (status == ArchiveListStatus.UnsupportedVersion) Console.WriteLine("RAR 4 or older");
```

`Open` throws instead of returning a status. `IsMultiVolume`, `IsSolid` and `HasRecoveryRecord` describe the archive; `ContinuedFromPreviousVolume` and `ContinuesInNextVolume` describe an entry. Names that would escape a folder have `NormalizedName == null` and an `UnsafeReason`. Links are listed with their target and are never followed.

Written from the public RARLAB technical note; see `CLEAN-ROOM.md` for the record. Real WinRAR archives are still to be tested.

## Archives behind an SFX stub (since 0.2.0)
By default the file must start with a RAR signature. Set `RarListerOptions.SfxScanBytes` to look for a RAR 5 archive inside the first that many bytes; a hit counts only when the first block header after it has a correct CRC-32 and a sane size. `lister.ArchiveOffset` is where the archive began. Only RAR 5 is searched for inside a stub: a RAR 4 SFX is not recognised. Scanning is off by default. There is still no RAR extraction.

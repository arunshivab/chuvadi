using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Chuvadi.Zip;
using Chuvadi.Zip.Compression;
using Chuvadi.Zip.Rar;
using Chuvadi.Zip.SevenZip;

namespace Chuvadi.AndroidSmoke;

/// <summary>
/// Uses the 1.1.0 surface of Chuvadi.Zip (gzip, tar and .tar.gz, the LZMA decoder, ArchivePathSafety, all-or-nothing extraction)
/// and the two listing packages Chuvadi.Zip.SevenZip and Chuvadi.Zip.Rar, so that compiling this assembly proves the Android target
/// can reference them. Like the rest of this project, nothing runs.
/// </summary>
public static class ZipArchivesSmoke
{
    /// <summary>Calls the new public API once each; the value only exists so the calls are not removed.</summary>
    public static int Build()
    {
        int n = 0;

        // gzip, from memory and from a non-seekable-style stream, with its options
        var ms = new MemoryStream();
        using (var g = new GZipStream(ms, CompressionLevel.Fastest, true)) g.Write(Encoding.ASCII.GetBytes("android"), 0, 7);
        var gz = ms.ToArray();
        var gzOptions = new GzipReaderOptions { Limits = ZipExtractionLimits.Untrusted, MaxMembers = 10, MaxHeaderFieldBytes = 1024, MaxPaddingBytes = 4096, AllowTrailingData = false };
        n += GzipReader.ReadAllBytes(gz, gzOptions).Length;
        using (var s = GzipReader.OpenRead(new MemoryStream(gz)))
            n += s.MemberCount + (s.Name?.Length ?? 0) + (GzipDecoderStream.HasGzipMagic(gz) ? 1 : 0);

        // tar and .tar.gz through one reader (a gzip of two zero blocks is an empty tar); the compression option and the extraction options
        var emptyTar = new MemoryStream();
        using (var g2 = new GZipStream(emptyTar, CompressionLevel.Fastest, true)) g2.Write(new byte[1024], 0, 1024);
        using (var tar = new TarArchiveReader(new MemoryStream(emptyTar.ToArray()), new TarReaderOptions { Compression = TarCompression.Auto, Limits = ZipExtractionLimits.Untrusted, MaxExtendedHeaderBytes = 65536 }))
        {
            TarEntryInfo? e = tar.GetNextEntry();
            n += e is null ? 0 : (int)e.Size + (e.IsFile ? 1 : 0) + (int)e.EntryType;
            string target = Path.Combine(Path.GetTempPath(), "chuvadi-android-smoke");
            ZipExtractionResult? r = null;
            if (n < 0) r = tar.ExtractTo(target, new TarExtractOptions { Overwrite = ZipOverwritePolicy.Fail, UnsafePaths = ZipUnsafePathPolicy.Skip });
            n += r?.SkippedSpecial.Count ?? 0;
        }

        // the LZMA decoder (zip method 14 uses it) and the new limits
        var lz = new LzmaDecoderOptions { MaxDictionaryBytes = 1 << 20 };
        using (var d = new LzmaDecoderStream(new MemoryStream(new byte[16]), new byte[] { 93, 0, 0, 1, 0 }, 4, lz)) n += d.CanRead ? 1 : 0;
        var limits = new ZipExtractionLimits { MaxTotalCompressionRatio = 200, MaxDictionaryBytes = 64L << 20 };
        n += (int)(limits.MaxTotalCompressionRatio ?? 0) + (int)ZipLimit.MemberCount + (int)ZipLimit.HeaderFieldBytes + (int)ZipLimit.TotalCompressionRatio;

        // path rules shared by every archive reader
        n += (ArchivePathSafety.Check("../x") is null ? 0 : 1) + (ArchivePathSafety.TryNormalize("a/b", out var norm, out _) ? norm.Length : 0) + ArchivePathSafety.Depth("a/b");

        // all-or-nothing extraction: the exception carries what stopped it
        try { if (n < 0) throw new ZipTargetExistsException("a.txt", "/tmp/a.txt"); }
        catch (ZipTargetExistsException ex) { n += ex.EntryName.Length + ex.TargetPath.Length; }

        // the listing packages
        ArchiveListStatus st7 = SevenZipReader.TryOpen(new byte[32], out SevenZipReader? sz, new SevenZipReaderOptions { Limits = ZipExtractionLimits.Untrusted });
        n += (int)st7 + (sz?.Count ?? 0);
        ArchiveListStatus stR = RarLister.TryOpen(new byte[32], out RarLister? rl, new RarListerOptions { Limits = ZipExtractionLimits.Untrusted });
        n += (int)stR + (rl?.Count ?? 0) + (rl is null ? 0 : (rl.IsSolid ? 1 : 0));
        return n;
    }
}

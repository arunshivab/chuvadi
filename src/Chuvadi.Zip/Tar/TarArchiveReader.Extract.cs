using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Chuvadi.Zip.Internal;

namespace Chuvadi.Zip;

public sealed partial class TarArchiveReader
{
    /// <summary>
    /// Extracts every remaining entry (from the next one on) under <paramref name="targetDirectory"/>. It applies the same
    /// protections as <see cref="ZipReader"/>: names that escape the target, Windows device names, names that differ only in
    /// case on a case-insensitive file system, and symbolic links are refused or skipped. Hard links and symbolic links are
    /// never created. Devices and FIFOs are never created (listed in <see cref="ZipExtractionResult.SkippedSpecial"/>).
    /// </summary>
    public ZipExtractionResult ExtractTo(string targetDirectory, TarExtractOptions? options = null)
        => ExtractCore(targetDirectory, options, false, default).GetAwaiter().GetResult();

    /// <summary>Async version of <see cref="ExtractTo"/>.</summary>
    public Task<ZipExtractionResult> ExtractToAsync(string targetDirectory, TarExtractOptions? options = null, CancellationToken ct = default)
        => ExtractCore(targetDirectory, options, true, ct).AsTask();

    private async ValueTask<ZipExtractionResult> ExtractCore(string targetDirectory, TarExtractOptions? options, bool async, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(targetDirectory)) throw new ArgumentException("Target directory required.", nameof(targetDirectory));
        options ??= new TarExtractOptions();
        string root = Path.GetFullPath(targetDirectory);
        Directory.CreateDirectory(root);
        var result = new ZipExtractionResult();
        var buf = new byte[81920];
        long processed = 0;

        TarEntryInfo? entry;
        while ((entry = async ? await GetNextEntryAsync(ct).ConfigureAwait(false) : GetNextEntry()) is not null)
        {
            ct.ThrowIfCancellationRequested();
            string? target = Plan(entry, root, options, result);
            if (target is null) continue;
            if (entry.IsDirectory)
            {
                if (!Directory.Exists(target)) { Directory.CreateDirectory(target); result.DirectoriesCreated++; }
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            EnsureNoLinkEscape(root, target, entry.Name);

            bool linkText = entry.IsSymlink || entry.IsHardLink;
            long written = 0;
            bool complete = false;
            try
            {
                var mode = options.Overwrite == ZipOverwritePolicy.Fail ? FileMode.CreateNew : FileMode.Create;
                using var dst = new FileStream(target, mode, FileAccess.Write, FileShare.None, 81920, async ? FileOptions.Asynchronous : FileOptions.None);
                if (linkText)
                {
                    var bytes = System.Text.Encoding.UTF8.GetBytes(entry.LinkName ?? "");
                    if (async) await dst.WriteAsync(bytes, ct).ConfigureAwait(false); else dst.Write(bytes, 0, bytes.Length);
                    written = bytes.Length;
                }
                else
                {
                    using var src = OpenEntryStream();
                    int n;
                    while ((n = async ? await src.ReadAsync(buf.AsMemory(), ct).ConfigureAwait(false) : src.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (async) await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false); else dst.Write(buf, 0, n);
                        written += n;
                    }
                }
                complete = true;
            }
            finally
            {
                if (!complete && options.DeletePartialFiles) { try { File.Delete(target); } catch { } }
            }
            if (options.RestoreTimestamps) { try { File.SetLastWriteTimeUtc(target, entry.LastModified.UtcDateTime); } catch { } }
            if (options.RestoreUnixPermissions && !OperatingSystem.IsWindows() && !linkText)
            {
                try { File.SetUnixFileMode(target, (UnixFileMode)(entry.Mode & 0x1FF)); } catch { }
            }
            result.FilesExtracted++;
            result.BytesWritten += written;
            processed += written;
            options.Progress?.Report(new ZipProgress(entry.Name, entry.Index, -1, processed));
        }
        return result;
    }

    private static string? Plan(TarEntryInfo entry, string root, TarExtractOptions options, ZipExtractionResult result)
    {
        if (options.Filter is not null && !options.Filter(entry)) { result.SkippedFiltered.Add(entry.Name); return null; }

        if (entry.EntryType is TarEntryType.CharacterDevice or TarEntryType.BlockDevice or TarEntryType.Fifo or TarEntryType.Other)
        {
            result.SkippedSpecial.Add(entry.Name);
            return null;
        }

        if (entry.UnsafeReason is not null)
        {
            if (options.UnsafePaths == ZipUnsafePathPolicy.Skip) { result.SkippedUnsafe.Add(entry.Name); return null; }
            throw new ZipUnsafePathException(entry.Name,
                $"Refusing to extract entry '{entry.Name}': {entry.UnsafeReason} This is likely a malicious archive (path traversal).");
        }
        string norm = entry.NormalizedName!;
        if (norm.Length == 0) return null;

        if (PathSafety.ApplyWindowsRules && PathSafety.WindowsReason(norm) is string winReason)
        {
            if (options.UnsafePaths == ZipUnsafePathPolicy.Skip) { result.SkippedUnsafe.Add(entry.Name); return null; }
            throw new ZipUnsafePathException(entry.Name, $"Refusing to extract entry '{entry.Name}': {winReason}");
        }

        if (entry.IsSymlink || entry.IsHardLink)
        {
            switch (options.Symlinks)
            {
                case ZipSymlinkPolicy.Skip: result.SkippedSymlinks.Add(entry.Name); return null;
                case ZipSymlinkPolicy.Throw:
                    throw new ZipUnsafePathException(entry.Name, $"Entry '{entry.Name}' is a link; links are not extracted.");
            }
        }

        string? full = PathSafety.ResolveUnderRoot(root, norm);
        if (full is null)
        {
            if (options.UnsafePaths == ZipUnsafePathPolicy.Skip) { result.SkippedUnsafe.Add(entry.Name); return null; }
            throw new ZipUnsafePathException(entry.Name,
                $"Refusing to extract entry '{entry.Name}': it resolves outside the target directory (path traversal).");
        }

        if (PathSafety.CaseInsensitiveTarget)
        {
            string key = norm.TrimEnd('/');
            var seen = result.FoldedNames ??= new Dictionary<string, (string Name, bool IsDirectory)>(StringComparer.OrdinalIgnoreCase);
            if (seen.TryGetValue(key, out var first))
            {
                bool sameName = string.Equals(first.Name, key, StringComparison.Ordinal);
                bool bothDirectories = first.IsDirectory && entry.IsDirectory;
                if (!sameName && !bothDirectories)
                {
                    if (options.UnsafePaths == ZipUnsafePathPolicy.Skip) { result.SkippedUnsafe.Add(entry.Name); return null; }
                    throw new ZipUnsafePathException(entry.Name,
                        $"Refusing to extract entry '{entry.Name}': its name differs from '{first.Name}' only in letter case, and the target file system treats them as one file.");
                }
            }
            else seen[key] = (key, entry.IsDirectory);
        }

        if (!entry.IsDirectory)
        {
            var fi = new FileInfo(full);
            if (fi.LinkTarget is not null) { try { File.Delete(full); } catch { } }
            else if (fi.Exists)
            {
                if (options.Overwrite == ZipOverwritePolicy.Skip) { result.SkippedExisting.Add(entry.Name); return null; }
                if (options.Overwrite == ZipOverwritePolicy.Fail) throw new ZipTargetExistsException(entry.Name, full);
            }
        }
        return full;
    }

    private static void EnsureNoLinkEscape(string root, string target, string entryName)
    {
        string? dir = Path.GetDirectoryName(target);
        var rootTrim = root.TrimEnd(Path.DirectorySeparatorChar);
        while (!string.IsNullOrEmpty(dir) && dir.Length > rootTrim.Length)
        {
            if (new DirectoryInfo(dir).LinkTarget is not null)
                throw new ZipUnsafePathException(entryName,
                    $"Refusing to extract entry '{entryName}': a parent directory is a symbolic link or junction.");
            dir = Path.GetDirectoryName(dir);
        }
    }
}

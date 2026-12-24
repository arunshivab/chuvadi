using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Chuvadi.Zip.Internal;

namespace Chuvadi.Zip;

public sealed partial class ZipReader
{
    /// <summary>Extracts every entry under <paramref name="targetDirectory"/> with zip-slip protection and the reader's limits.</summary>
    public ZipExtractionResult ExtractTo(string targetDirectory, ZipExtractOptions? options = null)
        => ExtractEntries(_entries, targetDirectory, options);

    /// <summary>Async, cancellable extraction.</summary>
    public Task<ZipExtractionResult> ExtractToAsync(string targetDirectory, ZipExtractOptions? options = null, CancellationToken ct = default)
        => ExtractEntriesAsync(_entries, targetDirectory, options, ct);

    /// <summary>Extracts the given entries (which must belong to this reader).</summary>
    public ZipExtractionResult ExtractEntries(IEnumerable<ZipEntryInfo> entries, string targetDirectory, ZipExtractOptions? options = null)
    {
        EnsureNotDisposed();
        if (entries is null) throw new ArgumentNullException(nameof(entries));
        if (string.IsNullOrEmpty(targetDirectory)) throw new ArgumentException("Target directory required.", nameof(targetDirectory));
        options ??= new ZipExtractOptions();
        string root = Path.GetFullPath(targetDirectory);
        Directory.CreateDirectory(root);
        var result = new ZipExtractionResult();
        var list = entries as IReadOnlyList<ZipEntryInfo> ?? new List<ZipEntryInfo>(entries);
        var buf = new byte[81920];
        long processed = 0;

        var plan = PlanAll(list, root, options, result, default);
        foreach (var (entry, target) in plan)
        {
            if (entry.IsDirectory)
            {
                if (!Directory.Exists(target)) { Directory.CreateDirectory(target); result.DirectoriesCreated++; }
                if (entry.HasInvalidName) result.InvalidNames.Add(entry.Name);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            EnsureNoLinkEscape(root, target, entry.Name);
            if (new FileInfo(target).LinkTarget is not null) { try { File.Delete(target); } catch { } }   // never write through a link
            long written = 0;
            bool complete = false;
            try
            {
                using (var src = OpenRead(entry, options.Password))
                using (var dst = new FileStream(target, options.Overwrite == ZipOverwritePolicy.Fail ? FileMode.CreateNew : FileMode.Create,
                           FileAccess.Write, FileShare.None, 81920))
                {
                    int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        dst.Write(buf, 0, n);
                        written += n;
                    }
                }
                complete = true;
            }
            finally
            {
                if (!complete && options.DeletePartialFiles) { try { File.Delete(target); } catch { } }
            }
            Finish(entry, target, options, result);
            result.FilesExtracted++;
            result.BytesWritten += written;
            processed += written;
            options.Progress?.Report(new ZipProgress(entry.Name, entry.Index, list.Count, processed));
        }
        return result;
    }

    /// <summary>Async version of <see cref="ExtractEntries"/>.</summary>
    public async Task<ZipExtractionResult> ExtractEntriesAsync(IEnumerable<ZipEntryInfo> entries, string targetDirectory,
        ZipExtractOptions? options = null, CancellationToken ct = default)
    {
        EnsureNotDisposed();
        if (entries is null) throw new ArgumentNullException(nameof(entries));
        if (string.IsNullOrEmpty(targetDirectory)) throw new ArgumentException("Target directory required.", nameof(targetDirectory));
        options ??= new ZipExtractOptions();
        string root = Path.GetFullPath(targetDirectory);
        Directory.CreateDirectory(root);
        var result = new ZipExtractionResult();
        var list = entries as IReadOnlyList<ZipEntryInfo> ?? new List<ZipEntryInfo>(entries);
        var buf = new byte[81920];
        long processed = 0;

        var plan = PlanAll(list, root, options, result, ct);
        foreach (var (entry, target) in plan)
        {
            ct.ThrowIfCancellationRequested();
            if (entry.IsDirectory)
            {
                if (!Directory.Exists(target)) { Directory.CreateDirectory(target); result.DirectoriesCreated++; }
                if (entry.HasInvalidName) result.InvalidNames.Add(entry.Name);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            EnsureNoLinkEscape(root, target, entry.Name);
            if (new FileInfo(target).LinkTarget is not null) { try { File.Delete(target); } catch { } }   // never write through a link
            long written = 0;
            bool complete = false;
            try
            {
                await using (var src = OpenRead(entry, options.Password))
                await using (var dst = new FileStream(target, options.Overwrite == ZipOverwritePolicy.Fail ? FileMode.CreateNew : FileMode.Create,
                                 FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
                {
                    int n;
                    while ((n = await src.ReadAsync(buf.AsMemory(), ct).ConfigureAwait(false)) > 0)
                    {
                        await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                        written += n;
                    }
                }
                complete = true;
            }
            finally
            {
                if (!complete && options.DeletePartialFiles) { try { File.Delete(target); } catch { } }
            }
            Finish(entry, target, options, result);
            result.FilesExtracted++;
            result.BytesWritten += written;
            processed += written;
            options.Progress?.Report(new ZipProgress(entry.Name, entry.Index, list.Count, processed));
        }
        return result;
    }

    /// <summary>
    /// Plans every entry before anything is written, so a refusal (an unsafe path, a case-only collision, or a file that already
    /// exists under <see cref="ZipOverwritePolicy.Fail"/>) happens before the first file is created and leaves the folder as it was.
    /// </summary>
    private List<(ZipEntryInfo Entry, string Target)> PlanAll(IReadOnlyList<ZipEntryInfo> list, string root, ZipExtractOptions options,
        ZipExtractionResult result, CancellationToken ct)
    {
        var plan = new List<(ZipEntryInfo, string)>(list.Count);
        var planned = new HashSet<string>(PathSafety.CaseInsensitiveTarget ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var entry in list)
        {
            ct.ThrowIfCancellationRequested();
            var target = Plan(entry, root, options, result);
            if (target is null) continue;
            // the same file named twice in one archive: the second is an "existing file" for the policy, as if extracted in order
            if (!entry.IsDirectory && !planned.Add(target))
            {
                if (options.Overwrite == ZipOverwritePolicy.Skip) { result.SkippedExisting.Add(entry.Name); continue; }
                if (options.Overwrite == ZipOverwritePolicy.Fail) throw new ZipTargetExistsException(entry.Name, target);
            }
            plan.Add((entry, target));
        }
        return plan;
    }

    /// <summary>Returns the full target path, or null if the entry is skipped.</summary>
    private string? Plan(ZipEntryInfo entry, string root, ZipExtractOptions options, ZipExtractionResult result)
    {
        if (!ReferenceEquals(entry.Owner, this)) throw new ArgumentException("Entry belongs to a different reader.");
        if (options.Filter is not null && !options.Filter(entry)) { result.SkippedFiltered.Add(entry.Name); return null; }

        // a FIFO, device or socket entry is never created, and never turned into an ordinary file (listed, as the tar extractor does)
        if (entry.IsSpecial) { result.SkippedSpecial.Add(entry.Name); return null; }
        // a directory entry has no content: one that carries data would lose it silently, so the archive is refused before anything is written
        if (entry.AttributesDisagree) result.AttributeConflicts.Add(entry.Name);
        if (entry.IsDirectory && entry.Size > 0)
            throw new ZipFormatException($"Entry '{entry.Name}' is marked as a directory but carries {entry.Size} bytes of data; refusing to drop them.");

        if (entry.UnsafeReason is not null)
        {
            if (options.UnsafePaths == ZipUnsafePathPolicy.Skip) { result.SkippedUnsafe.Add(entry.Name); return null; }
            throw new ZipUnsafePathException(entry.Name,
                $"Refusing to extract entry '{entry.Name}': {entry.UnsafeReason} This is likely a malicious archive (zip-slip).");
        }
        string norm = entry.NormalizedName!;
        if (norm.Length == 0) return null;                       // "./" - the root itself

        if (PathSafety.ApplyWindowsRules && PathSafety.WindowsReason(norm) is string winReason)
        {
            if (options.UnsafePaths == ZipUnsafePathPolicy.Skip) { result.SkippedUnsafe.Add(entry.Name); return null; }
            throw new ZipUnsafePathException(entry.Name, $"Refusing to extract entry '{entry.Name}': {winReason}");
        }

        if (entry.IsSymlink)
        {
            switch (options.Symlinks)
            {
                case ZipSymlinkPolicy.Skip: result.SkippedSymlinks.Add(entry.Name); return null;
                case ZipSymlinkPolicy.Throw:
                    throw new ZipUnsafePathException(entry.Name, $"Entry '{entry.Name}' is a symbolic link; symlinks are not extracted.");
            }
        }

        string? full = PathSafety.ResolveUnderRoot(root, norm);
        if (full is null)
        {
            if (options.UnsafePaths == ZipUnsafePathPolicy.Skip) { result.SkippedUnsafe.Add(entry.Name); return null; }
            throw new ZipUnsafePathException(entry.Name,
                $"Refusing to extract entry '{entry.Name}': it resolves outside the target directory (zip-slip).");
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
            if (fi.LinkTarget is null && fi.Exists)                       // an existing link is replaced at write time, never written through
            {
                if (options.Overwrite == ZipOverwritePolicy.Skip) { result.SkippedExisting.Add(entry.Name); return null; }
                if (options.Overwrite == ZipOverwritePolicy.Fail) throw new ZipTargetExistsException(entry.Name, full);
            }
        }
        return full;
    }

    /// <summary>Rejects targets whose existing parent directories are links that might lead outside the root.</summary>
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

    private static void Finish(ZipEntryInfo entry, string target, ZipExtractOptions options, ZipExtractionResult result)
    {
        if (entry.HasInvalidName) result.InvalidNames.Add(entry.Name);
        if (options.RestoreTimestamps)
        {
            // an entry whose only time is an invalid DOS date has no time to restore: the file keeps the time it was written, and is listed
            if (entry.HasInvalidTimestamp) result.InvalidTimestamps.Add(entry.Name);
            else { try { File.SetLastWriteTimeUtc(target, entry.LastModified.UtcDateTime); } catch { } }
        }
        if (options.RestoreUnixPermissions && !OperatingSystem.IsWindows() && entry.UnixMode is int m && !entry.IsSymlink)
        {
            try { File.SetUnixFileMode(target, (UnixFileMode)(m & 0x1FF)); } catch { }
        }
    }
}

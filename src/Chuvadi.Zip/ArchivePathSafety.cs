using System;
using Chuvadi.Zip.Internal;

namespace Chuvadi.Zip;

/// <summary>
/// The entry-name rules Zip applies when it extracts, as a public helper for readers of other archive formats
/// (Chuvadi.Zip.SevenZip, Chuvadi.Zip.Rar and your own). Since 1.1.0.
/// </summary>
public static class ArchivePathSafety
{
    /// <summary>
    /// Returns why <paramref name="name"/> is not safe to extract, or null when it is. Unsafe: empty, a NUL, an absolute path,
    /// a ".." segment, a ':' (drive letter or alternate data stream). With <paramref name="windowsRules"/> the Windows rules
    /// also apply (device names such as CON and NUL, names ending in a dot or a space, characters Windows refuses).
    /// </summary>
    public static string? Check(string name, bool windowsRules = false)
    {
        if (name is null) throw new ArgumentNullException(nameof(name));
        if (!PathSafety.TryNormalize(name, out var norm, out _, out var error)) return error;
        if (windowsRules && PathSafety.WindowsReason(norm) is string reason) return reason;
        return null;
    }

    /// <summary>
    /// Normalises a name to forward slashes ("." segments and repeated slashes collapse; a trailing '/' is kept for
    /// directories). Returns false, with the reason in <paramref name="error"/>, for the names <see cref="Check"/> refuses.
    /// </summary>
    public static bool TryNormalize(string name, out string normalized, out string? error)
    {
        if (name is null) throw new ArgumentNullException(nameof(name));
        return PathSafety.TryNormalize(name, out normalized, out _, out error);
    }

    /// <summary>Directory depth of a normalised name ("a/b/c.txt" is 3, "a/b/" is 2).</summary>
    public static int Depth(string normalized)
    {
        if (normalized is null) throw new ArgumentNullException(nameof(normalized));
        return PathSafety.Depth(normalized);
    }
}

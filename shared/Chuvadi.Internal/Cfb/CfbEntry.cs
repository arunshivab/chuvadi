using System;
using System.Collections.Generic;

namespace Chuvadi.Internal.Cfb;

/// <summary>The kind of a <see cref="CfbEntry"/> (MS-CFB 2.6.1 object type).</summary>
internal enum CfbEntryType : byte
{
    Storage = 1,
    Stream = 2,
    Root = 5,
}

/// <summary>
/// One reachable directory entry of a compound file: the root, a storage or a stream. Values are exactly as stored;
/// nothing is normalised. Only entries reachable from the root through the directory tree are listed.
/// </summary>
internal sealed class CfbEntry
{
    private static readonly IReadOnlyList<CfbEntry> NoChildren = Array.Empty<CfbEntry>();

    internal CfbEntry(CfbReader owner, int index, string name, CfbEntryType type, CfbEntry? parent, Guid clsid,
        uint stateBits, long createdFileTime, long modifiedFileTime, uint startSector, long size)
    {
        Owner = owner;
        Index = index;
        Name = name;
        Type = type;
        Parent = parent;
        Clsid = clsid;
        StateBits = stateBits;
        CreatedFileTime = createdFileTime;
        ModifiedFileTime = modifiedFileTime;
        StartSector = startSector;
        Size = size;
        Depth = parent is null ? 0 : parent.Depth + 1;
        Path = parent is null ? "" : parent.Path.Length == 0 ? name : parent.Path + "/" + name;
    }

    internal CfbReader Owner { get; }

    /// <summary>The entry's index in the directory (its stream ID).</summary>
    public int Index { get; }

    /// <summary>The name exactly as stored (UTF-16, without the terminator), control characters such as \x05 included.</summary>
    public string Name { get; }

    public CfbEntryType Type { get; }

    public bool IsStream => Type == CfbEntryType.Stream;

    /// <summary>True for a storage and for the root.</summary>
    public bool IsStorage => Type != CfbEntryType.Stream;

    /// <summary>The containing storage, or null for the root.</summary>
    public CfbEntry? Parent { get; }

    /// <summary>The names from the root's children down, joined with '/'. The root's path is empty. A name may itself contain '/'; use <see cref="GetChild"/> to walk unambiguously.</summary>
    public string Path { get; }

    /// <summary>The root is 0; its children 1.</summary>
    public int Depth { get; }

    public Guid Clsid { get; }

    public uint StateBits { get; }

    /// <summary>The creation time as the raw FILETIME stored (0 = not set).</summary>
    public long CreatedFileTime { get; }

    /// <summary>The modification time as the raw FILETIME stored (0 = not set).</summary>
    public long ModifiedFileTime { get; }

    /// <summary><see cref="CreatedFileTime"/> as UTC, or null when 0 or out of range.</summary>
    public DateTime? CreatedUtc => FromFileTime(CreatedFileTime);

    /// <summary><see cref="ModifiedFileTime"/> as UTC, or null when 0 or out of range.</summary>
    public DateTime? ModifiedUtc => FromFileTime(ModifiedFileTime);

    /// <summary>The first sector (or mini sector) as stored.</summary>
    public uint StartSector { get; }

    /// <summary>A stream's size in bytes (for the root: the mini stream's size). In a version 3 file the high 32 bits are ignored, as MS-CFB 2.6.3 says.</summary>
    public long Size { get; }

    /// <summary>True when this stream's data lives in the mini stream (its size is below the 4,096-byte cutoff).</summary>
    public bool IsInMiniStream { get; internal set; }

    /// <summary>A storage's children, in directory-tree order (MS-CFB's name order). Empty for a stream.</summary>
    public IReadOnlyList<CfbEntry> Children { get; internal set; } = NoChildren;

    // The sector chain, cut to the sectors the size needs (mini sectors for a mini stream).
    internal uint[] Chain { get; set; } = Array.Empty<uint>();

    /// <summary>The first child with this name, compared case-insensitively as MS-CFB does; null when none.</summary>
    public CfbEntry? GetChild(string name)
    {
        if (name is null) throw new ArgumentNullException(nameof(name));
        foreach (var c in Children)
            if (string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) return c;
        return null;
    }

    public override string ToString() => Type + " '" + Path + "'";

    private static DateTime? FromFileTime(long ft)
    {
        if (ft <= 0 || ft > DateTime.MaxValue.ToFileTimeUtc()) return null;
        return DateTime.FromFileTimeUtc(ft);
    }
}

using System;

namespace Chuvadi.Internal.Cfb;

/// <summary>Why <see cref="CfbReader"/> refused a compound file. Each library maps these to its own public exceptions.</summary>
internal enum CfbError
{
    /// <summary>The input does not start with the compound-file signature.</summary>
    NotCompoundFile = 1,
    /// <summary>A major version other than 3 or 4.</summary>
    UnsupportedVersion,
    /// <summary>A header field breaks MS-CFB 2.2 (byte order, sector shift, mini sector shift, cutoff, counts).</summary>
    InvalidHeader,
    /// <summary>The file ends before a sector or byte the structure needs.</summary>
    Truncated,
    /// <summary>A sector or mini sector number points past the end of the file or the mini stream.</summary>
    SectorOutOfRange,
    /// <summary>A chain holds a free, reserved or special value where a sector number belongs, or runs outside the FAT.</summary>
    InvalidChain,
    /// <summary>A chain comes back to a sector it already passed.</summary>
    ChainCycle,
    /// <summary>A sector belongs to two chains (two streams, or a stream and the FAT, DIFAT or directory).</summary>
    SectorAliased,
    /// <summary>A stream's size is larger than its chain.</summary>
    StreamExceedsChain,
    /// <summary>The directory tree reaches an entry twice.</summary>
    DirectoryLoop,
    /// <summary>A directory entry has a bad type, name length or sibling index.</summary>
    InvalidDirectoryEntry,
    /// <summary>A <see cref="CfbLimits"/> value was exceeded (see <see cref="CfbLimitExceededException"/>).</summary>
    LimitExceeded,
}

/// <summary>The limit named by a <see cref="CfbLimitExceededException"/>.</summary>
internal enum CfbLimit
{
    InputBytes = 1,
    DirectoryEntries,
    StorageDepth,
    StreamBytes,
    TotalBytesRead,
}

/// <summary>A compound file that <see cref="CfbReader"/> cannot read safely. Internal: callers map it at their package boundary.</summary>
internal class CfbFormatException : Exception
{
    public CfbFormatException(CfbError error, string message, string? path = null, Exception? inner = null)
        : base(path is null ? message : message + " (at '" + path + "')", inner)
    {
        Error = error;
        Path = path;
    }

    /// <summary>The reason code.</summary>
    public CfbError Error { get; }

    /// <summary>The storage path of the entry involved (for example <c>_VBA_PROJECT_CUR/VBA</c>), or null for the header and tables.</summary>
    public string? Path { get; }
}

/// <summary>A <see cref="CfbLimits"/> value was exceeded. <see cref="CfbFormatException.Error"/> is <see cref="CfbError.LimitExceeded"/>.</summary>
internal sealed class CfbLimitExceededException : CfbFormatException
{
    public CfbLimitExceededException(CfbLimit limit, long maximum, long actual, string? path = null)
        : base(CfbError.LimitExceeded, "The compound file exceeds the " + limit + " limit: " + actual + " against a maximum of " + maximum + ".", path)
    {
        Limit = limit;
        Maximum = maximum;
        Actual = actual;
    }

    public CfbLimit Limit { get; }
    public long Maximum { get; }
    public long Actual { get; }
}

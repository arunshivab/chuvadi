using System;

namespace Chuvadi.Zip;

/// <summary>Kind of a tar entry.</summary>
public enum TarEntryType
{
    /// <summary>Regular file (also the old "contiguous file" type).</summary>
    File = 0,
    Directory = 1,
    SymbolicLink = 2,
    HardLink = 3,
    CharacterDevice = 4,
    BlockDevice = 5,
    Fifo = 6,
    /// <summary>Any other type letter. <see cref="TarEntryInfo.TypeFlag"/> holds it; the data (if any) can be read.</summary>
    Other = 7,
}

/// <summary>How <see cref="TarArchiveReader"/> treats the compression of its input.</summary>
public enum TarCompression
{
    /// <summary>Look at the first two bytes: gzip (1F 8B) is decompressed, anything else is read as a plain tar.</summary>
    Auto = 0,
    /// <summary>The input is a plain tar; never decompress.</summary>
    None = 1,
    /// <summary>The input must be gzip (a .tar.gz); anything else is a <see cref="ZipFormatException"/>.</summary>
    Gzip = 2,
}

/// <summary>Options for <see cref="TarArchiveReader"/>.</summary>
public sealed class TarReaderOptions
{
    /// <summary>
    /// Resource caps. Default <see cref="ZipExtractionLimits.Untrusted"/>. Used: MaxEntries, MaxEntryBytes, MaxTotalBytes,
    /// MaxPathDepth and MaxNameLength. The ratio and dictionary caps do not apply to a plain tar.
    /// </summary>
    public ZipExtractionLimits Limits { get; init; } = ZipExtractionLimits.Untrusted;
    /// <summary>Leave the input stream open when the reader is disposed. Default false.</summary>
    public bool LeaveOpen { get; init; }
    /// <summary>
    /// Whether the input is gzip-compressed (.tar.gz, .tgz). Default <see cref="TarCompression.Auto"/>. A gzip layer is read with
    /// <see cref="GzipDecoderStream"/> under the same <see cref="Limits"/>, so the ratio, size and member caps apply to the
    /// whole decompressed archive; its CRC-32 and size are verified when the tar ends.
    /// </summary>
    public TarCompression Compression { get; init; } = TarCompression.Auto;
    /// <summary>
    /// Largest pax extended header or GNU long-name record the reader will read, in bytes. These are read into memory, so the
    /// cap is what keeps a 512-byte header from asking for gigabytes. Default 1 MiB.
    /// </summary>
    public int MaxExtendedHeaderBytes { get; init; } = 1024 * 1024;
}

/// <summary>One entry of a tar archive, as read from its header(s).</summary>
public sealed class TarEntryInfo
{
    internal TarEntryInfo() { }

    /// <summary>Position of the entry in the archive, from 0.</summary>
    public int Index { get; internal set; }
    /// <summary>The name as stored (after any pax <c>path</c> or GNU long name), decoded as UTF-8.</summary>
    public string Name { get; internal set; } = "";
    /// <summary>The name normalised to forward slashes, or null if it is unsafe (see <see cref="UnsafeReason"/>).</summary>
    public string? NormalizedName { get; internal set; }
    /// <summary>Why the name is unsafe to extract (absolute, "..", drive colon, NUL), or null.</summary>
    public string? UnsafeReason { get; internal set; }
    public TarEntryType EntryType { get; internal set; }
    /// <summary>The raw type letter of the header ('0', '5', ...; the extension headers 'x', 'g', 'L', 'K' never appear here).</summary>
    public char TypeFlag { get; internal set; }
    public bool IsDirectory => EntryType == TarEntryType.Directory;
    public bool IsFile => EntryType == TarEntryType.File;
    public bool IsSymlink => EntryType == TarEntryType.SymbolicLink;
    public bool IsHardLink => EntryType == TarEntryType.HardLink;
    /// <summary>Number of data bytes that follow the header. Declared by the archive; zero for directories, links and devices.</summary>
    public long Size { get; internal set; }
    /// <summary>Link target for symbolic and hard links.</summary>
    public string? LinkName { get; internal set; }
    public DateTimeOffset LastModified { get; internal set; }
    /// <summary>Permission bits (mode &amp; 0xFFF) as stored.</summary>
    public int Mode { get; internal set; }
    public long UserId { get; internal set; }
    public long GroupId { get; internal set; }
    public string? UserName { get; internal set; }
    public string? GroupName { get; internal set; }

    internal long Generation;

    public override string ToString() => Name;
}

/// <summary>Options for <see cref="TarArchiveReader.ExtractTo"/>. Same meanings as <see cref="ZipExtractOptions"/>.</summary>
public sealed class TarExtractOptions
{
    /// <summary>Default <see cref="ZipOverwritePolicy.Fail"/>.</summary>
    public ZipOverwritePolicy Overwrite { get; init; } = ZipOverwritePolicy.Fail;
    public ZipUnsafePathPolicy UnsafePaths { get; init; } = ZipUnsafePathPolicy.Throw;
    /// <summary>Applies to symbolic links and hard links. Links are never created; <see cref="ZipSymlinkPolicy.ExtractAsFile"/> writes the link text as a file.</summary>
    public ZipSymlinkPolicy Symlinks { get; init; } = ZipSymlinkPolicy.Skip;
    public bool RestoreTimestamps { get; init; } = true;
    /// <summary>Apply rwx permission bits (mode &amp; 0777) on Unix. Default false.</summary>
    public bool RestoreUnixPermissions { get; init; }
    /// <summary>Only entries for which this returns true are extracted.</summary>
    public Func<TarEntryInfo, bool>? Filter { get; init; }
    /// <summary>Progress callback. <see cref="ZipProgress.EntryCount"/> is -1: a tar does not say how many entries it has.</summary>
    public IProgress<ZipProgress>? Progress { get; init; }
    public bool DeletePartialFiles { get; init; } = true;
}

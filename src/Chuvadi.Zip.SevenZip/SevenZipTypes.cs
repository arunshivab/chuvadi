using System;

namespace Chuvadi.Zip.SevenZip;

/// <summary>Options for <see cref="SevenZipReader"/>.</summary>
public sealed class SevenZipReaderOptions
{
    /// <summary>
    /// Resource caps. Default <see cref="ZipExtractionLimits.Untrusted"/>. Used: MaxEntries, MaxNameLength, MaxPathDepth,
    /// MaxCentralDirectoryBytes (the size of the header, packed and unpacked) and MaxDictionaryBytes (the LZMA window of a
    /// compressed header). Entry sizes are not capped: a listing reads no entry data, so size and ratio limits belong to
    /// whoever extracts.
    /// </summary>
    public ZipExtractionLimits Limits { get; init; } = ZipExtractionLimits.Untrusted;

    /// <summary>
    /// For a self-extracting archive (an executable stub, then the 7z data): how many bytes from the start of the input to
    /// search for the 7z signature. A candidate counts only when its start-header CRC-32 also checks out. Default 0: the archive
    /// must start at byte 0, so an ordinary file that merely contains a 7z archive somewhere is not mistaken for one. The stub is
    /// never run or parsed; <see cref="SevenZipReader.ArchiveOffset"/> says where the archive began. If the input already starts
    /// with the signature that offset is used whatever this is set to.
    /// </summary>
    public long SfxScanBytes { get; init; }
}

/// <summary>One entry of a 7z archive, as its header describes it. Nothing here is checked against the data: the sizes and CRCs are what the archive declares.</summary>
public sealed class SevenZipEntryInfo
{
    internal SevenZipEntryInfo() { }

    /// <summary>Position in the archive's file list, from 0.</summary>
    public int Index { get; internal set; }
    /// <summary>The name as stored (UTF-16), with the archive's separators.</summary>
    public string Name { get; internal set; } = "";
    /// <summary>The name normalised to forward slashes, or null if it is unsafe (see <see cref="UnsafeReason"/>).</summary>
    public string? NormalizedName { get; internal set; }
    /// <summary>Why the name is unsafe to extract (absolute, "..", drive colon, NUL), or null.</summary>
    public string? UnsafeReason { get; internal set; }
    public bool IsDirectory { get; internal set; }
    /// <summary>A symbolic link (a Unix mode of type link, or the Windows reparse-point attribute).</summary>
    public bool IsSymlink { get; internal set; }
    /// <summary>An "anti" item: a deletion marker used by update archives. It has no data.</summary>
    public bool IsAnti { get; internal set; }
    /// <summary>Declared uncompressed size. Declared, not verified.</summary>
    public long Size { get; internal set; }
    /// <summary>Declared CRC-32 of the data, when the archive stores one.</summary>
    public uint? Crc32 { get; internal set; }
    public DateTimeOffset? LastModified { get; internal set; }
    /// <summary>The raw 32-bit attribute word (Windows attributes in the low bits; bit 15 set means the high 16 bits are a Unix mode).</summary>
    public uint? Attributes { get; internal set; }
    /// <summary>The Unix mode (type and permission bits) when the archive was written on Unix, else null.</summary>
    public int? UnixMode { get; internal set; }
    /// <summary>Index of the folder (compressed block) holding the data, or -1 for entries without data.</summary>
    public int FolderIndex { get; internal set; } = -1;
    /// <summary>The methods of the folder, in coder order, for example "LZMA2" or "BCJ+LZMA2". Null for entries without data. Unknown methods show as their hex id.</summary>
    public string? Method { get; internal set; }
    /// <summary>True when the data is encrypted (an AES coder).</summary>
    public bool IsEncrypted { get; internal set; }

    public override string ToString() => Name;
}

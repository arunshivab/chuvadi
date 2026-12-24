using System;

namespace Chuvadi.Zip.Rar;

/// <summary>Options for <see cref="RarLister"/>.</summary>
public sealed class RarListerOptions
{
    /// <summary>
    /// Resource caps. Default <see cref="ZipExtractionLimits.Untrusted"/>. Used: MaxEntries, MaxNameLength, MaxPathDepth and
    /// MaxCentralDirectoryBytes (the size of any one header, and all headers together). Entry sizes are not capped: a listing
    /// reads no entry data, so size and ratio limits belong to whoever extracts.
    /// </summary>
    public ZipExtractionLimits Limits { get; init; } = ZipExtractionLimits.Untrusted;

    /// <summary>
    /// For a self-extracting archive (an executable stub, then the RAR data): how many bytes from the start of the input to
    /// search for the RAR 5 signature. A candidate counts only when the block header after it also passes its CRC-32. Default 0:
    /// the archive must start at byte 0, so an ordinary file that merely contains a RAR archive somewhere is not mistaken for
    /// one. The stub is never run or parsed; <see cref="RarLister.ArchiveOffset"/> says where the archive began. If the input
    /// already starts with a RAR signature that offset is used whatever this is set to. Only RAR 5 is searched for: a RAR 4
    /// self-extractor is not recognised.
    /// </summary>
    public long SfxScanBytes { get; init; }
}

/// <summary>The operating system that wrote a RAR entry (the "Host OS" field).</summary>
public enum RarHostOs
{
    Windows = 0,
    Unix = 1,
    /// <summary>A value the technote does not define; the raw number is in <see cref="RarEntryInfo.HostOsValue"/>.</summary>
    Other = 2,
}

/// <summary>What a RAR redirection record makes the entry.</summary>
public enum RarRedirectionType
{
    None = 0,
    UnixSymlink = 1,
    WindowsSymlink = 2,
    WindowsJunction = 3,
    HardLink = 4,
    FileCopy = 5,
    /// <summary>A type the technote does not define.</summary>
    Other = 6,
}

/// <summary>One entry of a RAR 5 archive, as its file header describes it. Nothing here is checked against data: the sizes and checksums are what the archive declares.</summary>
public sealed class RarEntryInfo
{
    internal RarEntryInfo() { }

    public int Index { get; internal set; }
    /// <summary>The name as stored (UTF-8, '/' as separator).</summary>
    public string Name { get; internal set; } = "";
    /// <summary>The name normalised to forward slashes, or null if it is unsafe (see <see cref="UnsafeReason"/>).</summary>
    public string? NormalizedName { get; internal set; }
    internal byte[] RawName = System.Array.Empty<byte>();
    /// <summary>True when the stored name bytes are not valid UTF-8, so <see cref="Name"/> holds U+FFFD where bytes could not be decoded; two different invalid names can then look the same. Since 0.2.0.</summary>
    public bool HasInvalidName { get; internal set; }
    /// <summary>A copy of the name bytes exactly as stored. Since 0.2.0.</summary>
    public byte[] GetRawNameBytes() => (byte[])RawName.Clone();
    /// <summary>Why the name is unsafe to extract (absolute, "..", drive colon, NUL), or null.</summary>
    public string? UnsafeReason { get; internal set; }
    public bool IsDirectory { get; internal set; }
    /// <summary>A symbolic link or junction (a redirection record of those types).</summary>
    public bool IsSymlink => Redirection is RarRedirectionType.UnixSymlink or RarRedirectionType.WindowsSymlink or RarRedirectionType.WindowsJunction;
    public bool IsHardLink => Redirection == RarRedirectionType.HardLink;
    public RarRedirectionType Redirection { get; internal set; }
    /// <summary>The raw redirection type, when <see cref="Redirection"/> is not None.</summary>
    public ulong RedirectionTypeValue { get; internal set; }
    /// <summary>The redirection target name (UTF-8), when there is a redirection record.</summary>
    public string? RedirectionTarget { get; internal set; }
    /// <summary>Declared unpacked size. Declared, not verified. Meaningless when <see cref="UnpackedSizeUnknown"/> is set.</summary>
    public long Size { get; internal set; }
    /// <summary>The "unpacked size unknown" flag: the size field must be ignored.</summary>
    public bool UnpackedSizeUnknown { get; internal set; }
    /// <summary>Packed size in this volume (the data size of the header).</summary>
    public long PackedSize { get; internal set; }
    /// <summary>Declared CRC-32 of the unpacked data, when present.</summary>
    public uint? Crc32 { get; internal set; }
    /// <summary>Declared BLAKE2sp hash (32 bytes) of the unpacked data, when a hash record is present. Not verified.</summary>
    public byte[]? Blake2spHash { get; internal set; }
    public DateTimeOffset? LastModified { get; internal set; }
    /// <summary>The raw OS-specific attribute value.</summary>
    public ulong Attributes { get; internal set; }
    public RarHostOs HostOs { get; internal set; }
    public ulong HostOsValue { get; internal set; }
    /// <summary>Compression algorithm version (0 or 1), from the compression information.</summary>
    public int CompressionVersion { get; internal set; }
    /// <summary>Compression method 0 (stored) to 5, from the compression information.</summary>
    public int Method { get; internal set; }
    /// <summary>The solid flag of the compression information: the entry is compressed with the entries before it.</summary>
    public bool IsSolid { get; internal set; }
    /// <summary>N in "minimum dictionary size is 128 KB x 2^N".</summary>
    public int DictionaryPower { get; internal set; }
    /// <summary>The minimum dictionary size, 128 KiB x 2^N.</summary>
    public long MinimumDictionaryBytes => (128L * 1024) << DictionaryPower;
    /// <summary>The raw compression information field.</summary>
    public ulong CompressionInfo { get; internal set; }
    /// <summary>True when the entry carries a file encryption record (its data is encrypted; the name is not unless the headers are).</summary>
    public bool IsEncrypted { get; internal set; }
    /// <summary>The data continues from the previous volume.</summary>
    public bool ContinuedFromPreviousVolume { get; internal set; }
    /// <summary>The data continues in the next volume.</summary>
    public bool ContinuesInNextVolume { get; internal set; }

    public override string ToString() => Name;
}

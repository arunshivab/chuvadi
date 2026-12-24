using System;
using System.IO;
using Chuvadi.Zip.Internal;

namespace Chuvadi.Zip;

/// <summary>Metadata of one archive entry, as recorded in the central directory.</summary>
public sealed class ZipEntryInfo
{
    internal ZipReader Owner = null!;
    internal byte[] RawName = Array.Empty<byte>();
    internal byte[]? DecodedNameBytes;
    internal long HeaderOffset;
    internal ushort Flags;
    internal ushort RawMethodField;          // as stored (99 for AES)
    internal ushort VersionMadeBy;
    internal ushort DosTime;
    internal ushort DosDate;
    internal int AesStrength;                // 0 when not AES

    /// <summary>The entry name exactly as stored (decoded), e.g. "dir/file.txt" or "dir/".</summary>
    public string Name { get; internal set; } = string.Empty;
    /// <summary>Last path segment of <see cref="Name"/>; empty for directories.</summary>
    public string FileName
    {
        get
        {
            if (IsDirectory) return string.Empty;
            int i = Name.LastIndexOfAny(new[] { '/', '\\' });
            return i < 0 ? Name : Name.Substring(i + 1);
        }
    }
    /// <summary>Safe, normalised forward-slash name, or null if the stored name is unsafe (see <see cref="UnsafeReason"/>).</summary>
    public string? NormalizedName { get; internal set; }
    /// <summary>Why the name is unsafe, or null when <see cref="IsSafePath"/>.</summary>
    public string? UnsafeReason { get; internal set; }
    /// <summary>True when the name cannot escape an extraction root.</summary>
    public bool IsSafePath => UnsafeReason is null;
    /// <summary>Zero-based position in the central directory.</summary>
    public int Index { get; internal set; }
    /// <summary>Uncompressed size in bytes.</summary>
    public long Size { get; internal set; }
    /// <summary>Compressed size in bytes (includes AES/ZipCrypto overhead).</summary>
    public long CompressedSize { get; internal set; }
    /// <summary>CRC-32 of the uncompressed data (0 for AE-2 entries).</summary>
    public uint Crc32 { get; internal set; }
    /// <summary>Raw compression method code actually applied to the data (AES wrapper resolved).</summary>
    public ushort RawMethod { get; internal set; }
    /// <summary>Compression method; may be an undefined value for unsupported methods and for Deflate64 (method 9) and LZMA (method 14), which are read-only (see <see cref="RawMethod"/>) - see <see cref="IsSupported"/>.</summary>
    public ZipCompressionMethod CompressionMethod => (ZipCompressionMethod)RawMethod;
    /// <summary>Encryption of this entry.</summary>
    public ZipEncryption Encryption { get; internal set; }
    /// <summary>AE-1 or AE-2 for AES entries; null otherwise.</summary>
    public ZipAesVersion? AesVersion { get; internal set; }
    /// <summary>True when the entry is encrypted by any scheme.</summary>
    public bool IsEncrypted => Encryption != ZipEncryption.None;
    /// <summary>True when the entry uses Zip64 fields.</summary>
    public bool IsZip64 { get; internal set; }
    /// <summary>True when this library can read the entry's compression and encryption scheme.</summary>
    public bool IsSupported => (RawMethod == 0 || RawMethod == 8 || RawMethod == ZipFormat.MethodDeflate64 || RawMethod == ZipFormat.MethodBZip2 || RawMethod == ZipFormat.MethodLzma) && (Flags & ZipFormat.FlagStrongEncryption) == 0;
    /// <summary>True for directory entries: a name ending in a slash, or an entry marked as a directory by its DOS attribute or Unix mode (since 1.2.0, the second kind used to be treated as an empty file).</summary>
    public bool IsDirectory { get; internal set; }
    /// <summary>Last modification time (zone from the extended timestamp when present, else DOS local time).</summary>
    public DateTimeOffset LastModified { get; internal set; }
    /// <summary>Entry comment.</summary>
    public string Comment { get; internal set; } = string.Empty;
    /// <summary>Host system that created the entry.</summary>
    public ZipHostSystem HostSystem { get; internal set; }
    /// <summary>Raw 32-bit external attributes.</summary>
    public uint ExternalAttributes { get; internal set; }
    /// <summary>Unix mode bits (including file type) when the host is Unix/macOS; otherwise null.</summary>
    public int? UnixMode { get; internal set; }
    /// <summary>MS-DOS attribute byte (low byte of external attributes).</summary>
    public byte DosAttributes => (byte)(ExternalAttributes & 0xFF);
    /// <summary>True for Unix symbolic-link entries.</summary>
    public bool IsSymlink => UnixMode is int m && (m & 0xF000) == 0xA000;
    /// <summary>True if the name was UTF-8 flagged or carried an Info-ZIP Unicode path.</summary>
    public bool IsUtf8Name { get; internal set; }
    /// <summary>
    /// True for a Unix entry that is not a file, directory or link: a FIFO, a character or block device, or a socket. The data (a few
    /// bytes at most) cannot make one, so <see cref="ZipReader.ExtractTo"/> never creates it and lists it in
    /// <see cref="ZipExtractionResult.SkippedSpecial"/>, as the tar extractor does. Since 1.2.0.
    /// </summary>
    public bool IsSpecial => UnixMode is int m && ((m & 0xF000) is 0x1000 or 0x2000 or 0x6000 or 0xC000);
    /// <summary>
    /// True when the name is flagged as UTF-8 (or comes from an Info-ZIP Unicode path field) but its bytes are not valid UTF-8, so
    /// <see cref="Name"/> holds U+FFFD where bytes could not be decoded. Two different invalid names can then look the same: use
    /// <see cref="GetRawNameBytes"/> to tell them apart. Since 1.2.0.
    /// </summary>
    public bool HasInvalidName { get; internal set; }
    /// <summary>
    /// A copy of the bytes that <see cref="Name"/> was decoded from: the central-directory name, or, when the name comes from an
    /// Info-ZIP Unicode path field (0x7075), the bytes of that field's name. This is the same data <see cref="HasInvalidName"/> describes,
    /// so two entries whose names both show U+FFFD can always be told apart. Every call returns a new array. Since 1.2.0.
    /// </summary>
    public byte[] GetRawNameBytes() => (byte[])(DecodedNameBytes ?? RawName).Clone();
    /// <summary>
    /// True for a Unix or macOS entry whose Unix file type says regular file or link but that something else marks as a directory: the
    /// DOS directory attribute, or a name ending in a slash. The Unix type decides <see cref="IsDirectory"/> for the attribute (the entry
    /// is a file); a trailing slash still makes a directory (and data on it is refused). Listed in
    /// <see cref="ZipExtractionResult.AttributeConflicts"/> on extraction. An ordinary Unix directory without the DOS bit is not reported. Since 1.2.0.
    /// </summary>
    public bool AttributesDisagree { get; internal set; }
    /// <summary>
    /// True when the only time the entry carries is a DOS date and time with a field out of range (month 0 or above 12, a day the month
    /// does not have, hour above 23, minute above 59, seconds above 58) or a zero date, which means "no date".
    /// <see cref="LastModified"/> then holds the nearest valid time (so it never throws) but is NOT what the archive recorded:
    /// do not rely on it. An entry with a valid extended timestamp is never marked, whatever its DOS fields say. Since 1.2.0.
    /// </summary>
    public bool HasInvalidTimestamp { get; internal set; }
    /// <summary>Bit flags from the general-purpose field.</summary>
    public ushort GeneralPurposeFlags => Flags;

    /// <summary>Opens a verifying, decompressing, decrypting read stream. Dispose it when done.</summary>
    public Stream OpenRead(string? password = null) => Owner.OpenRead(this, password);

    public override string ToString() => $"{Name} ({Size} bytes)";
}

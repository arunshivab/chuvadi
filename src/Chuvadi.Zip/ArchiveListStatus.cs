namespace Chuvadi.Zip;

/// <summary>
/// Outcome of trying to list an archive that Zip's sibling packages read listing-only (Chuvadi.Zip.SevenZip,
/// Chuvadi.Zip.Rar). Shared here so a caller can handle both the same way. Since 1.1.0.
/// </summary>
public enum ArchiveListStatus
{
    /// <summary>The archive was read and its entries are available.</summary>
    Ok = 0,
    /// <summary>The names are encrypted (7z header encryption, RAR <c>-hp</c>). Nothing can be listed without the password, and these packages do not take one.</summary>
    EncryptedHeaders = 1,
    /// <summary>A format version this package does not read (for example RAR 4 and older, or a 7z major version above 0).</summary>
    UnsupportedVersion = 2,
    /// <summary>The header uses a compression method or filter this package does not decode.</summary>
    UnsupportedCoder = 3,
    /// <summary>The archive is damaged or is not the format it claims to be (bad signature, bad checksum, impossible field, truncated).</summary>
    Damaged = 4,
}

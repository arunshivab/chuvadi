using System;

namespace Chuvadi.Mail.Mapi;

/// <summary>The resource limit named by a <see cref="MapiLimitExceededException"/>.</summary>
public enum MapiLimit
{
    InputBytes,
    DirectoryEntries,
    StorageDepth,
    NestingDepth,
    Attachments,
    TotalAttachments,
    Recipients,
    PropertiesPerObject,
    NamedProperties,
    MultiValueElements,
    PropertyBytes,
    AttachmentBytes,
    TotalBytesRead,
    RtfDecompressedBytes,
    RtfGroupDepth,
    RtfTokens,
    TnefAttributes,
    TnefAttributeBytes,
}

/// <summary>
/// Options for reading a stored message: the resource limits applied while a stored message is read, and how
/// 8-bit strings with no code page are decoded.
///
/// <para><b>Safe by default.</b> <c>new MapiReaderOptions()</c> holds limits sized for mail from anywhere (an
/// attachment received from an unknown sender). For files from a trusted source that are larger than that, use
/// <see cref="ForTrustedInput"/>. Every limit is a nullable property; <c>null</c> turns that one check off. Every
/// cap is checked against what is actually read, never only against what the file declares. A breach throws
/// <see cref="MapiLimitExceededException"/> naming the limit, the cap, the value seen and the storage path.</para>
/// </summary>
public sealed class MapiReaderOptions
{
    /// <summary>Maximum size of the input file or stream. A non-seekable stream is buffered in memory up to this
    /// size (never on disk). Default 100 MiB (<see cref="ForTrustedInput"/>: 2 GiB).</summary>
    public long? MaxInputBytes { get; set; } = 100L * 1024 * 1024;

    /// <summary>Maximum directory entries in the compound file. Default 65,536 (trusted: 1,048,576).</summary>
    public int? MaxDirectoryEntries { get; set; } = 65_536;

    /// <summary>Maximum depth of storages in the compound file. Each nested message adds two levels.
    /// Default 32 (trusted: 128).</summary>
    public int? MaxStorageDepth { get; set; } = 32;

    /// <summary>Maximum depth of embedded messages (a message attached to a message). The top message is depth 0.
    /// Default 8 (trusted: 32).</summary>
    public int? MaxNestingDepth { get; set; } = 8;

    /// <summary>Maximum attachments on one message. Default 1,000 (trusted: 10,000).</summary>
    public int? MaxAttachments { get; set; } = 1_000;

    /// <summary>Maximum attachments across the whole tree of nested messages. Default 5,000 (trusted: 100,000).</summary>
    public int? MaxTotalAttachments { get; set; } = 5_000;

    /// <summary>Maximum recipients on one message. Default 10,000 (trusted: 100,000).</summary>
    public int? MaxRecipients { get; set; } = 10_000;

    /// <summary>Maximum properties on one message, recipient or attachment. Default 10,000 (trusted: 100,000).</summary>
    public int? MaxPropertiesPerObject { get; set; } = 10_000;

    /// <summary>Maximum entries in the named-property map. Default and trusted: 32,767, the format's ceiling
    /// (property ids 0x8000 to 0xFFFE).</summary>
    public int? MaxNamedProperties { get; set; } = 32_767;

    /// <summary>Maximum elements in one multi-valued property. Default 65,536 (trusted: 1,048,576).</summary>
    public int? MaxMultiValueElements { get; set; } = 65_536;

    /// <summary>Maximum bytes of one string or binary property, a body included. Default 64 MiB (trusted: 1 GiB).</summary>
    public long? MaxPropertyBytes { get; set; } = 64L * 1024 * 1024;

    /// <summary>Maximum bytes of one attachment's data. Default 100 MiB (trusted: 2 GiB).</summary>
    public long? MaxAttachmentBytes { get; set; } = 100L * 1024 * 1024;

    /// <summary>Maximum bytes read from all streams together, as a multiple of the input size. It backs up the
    /// compound-file check that no two streams share sectors. Default 4 (trusted: null, no limit).</summary>
    public int? MaxTotalBytesReadMultiple { get; set; } = 4;

    /// <summary>Maximum bytes produced by decompressing a compressed-RTF body. Default 64 MiB (trusted: 1 GiB).</summary>
    public long? MaxRtfDecompressedBytes { get; set; } = 64L * 1024 * 1024;

    /// <summary>Maximum group nesting while HTML or text is taken out of an RTF body. Default 256 (trusted: 1,024).</summary>
    public int? MaxRtfGroupDepth { get; set; } = 256;

    /// <summary>Maximum RTF tokens read while HTML or text is taken out of an RTF body. Default 16 Mi
    /// (trusted: null, no limit).</summary>
    public int? MaxRtfTokens { get; set; } = 16 * 1024 * 1024;

    /// <summary>Maximum attributes in one TNEF stream (nested streams count separately). Default 100,000
    /// (trusted: null, no limit).</summary>
    public int? MaxTnefAttributes { get; set; } = 100_000;

    /// <summary>Maximum data bytes of one TNEF attribute. Default 64 MiB (trusted: 1 GiB), the same as
    /// <see cref="MaxPropertyBytes"/>.</summary>
    public long? MaxTnefAttributeBytes { get; set; } = 64L * 1024 * 1024;

    /// <summary>When true (default, also for <see cref="ForTrustedInput"/>), a TNEF attribute whose checksum does not
    /// match its data throws <see cref="MapiIntegrityException"/>. Set false only to read damaged files. Every
    /// attribute reports its own result in <see cref="MapiTnefAttribute.ChecksumValid"/> either way.</summary>
    public bool VerifyTnefChecksums { get; set; } = true;

    /// <summary>When true (default, also for <see cref="ForTrustedInput"/>), a compressed-RTF body whose CRC does not
    /// match its data throws <see cref="MapiIntegrityException"/>. Set false only to read damaged files.</summary>
    public bool VerifyRtfCrc { get; set; } = true;

    /// <summary>
    /// Code page used for 8-bit strings (PtypString8) when the file names none (no PidTagMessageCodepage and no
    /// PidTagInternetCodepage) or names one this platform cannot decode. The property records that the fallback
    /// was used. Default 1252 (Windows Western European).
    /// </summary>
    public int FallbackCodePage
    {
        get => _fallbackCodePage;
        set
        {
            if (Internal.CodePages.TryGet(value) is null)
                throw new ArgumentOutOfRangeException(nameof(value), value, "This code page is not available on this platform.");
            _fallbackCodePage = value;
        }
    }
    private int _fallbackCodePage = 1252;

    /// <summary>
    /// For a TNEF stream that arrived as a MIME part (winmail.dat, application/ms-tnef): the code page of that part's
    /// charset, if the caller knows it. [MS-OXTNEF] 2.3.3.2 puts it first when 8-bit strings are decoded, before
    /// attOemCodepage, PidTagInternetCodepage and <see cref="FallbackCodePage"/>. It applies to the TNEF stream and to
    /// the messages nested in it; .msg files ignore it. Default null (not known).
    /// </summary>
    public int? TnefMimeCodePage
    {
        get => _tnefMimeCodePage;
        set
        {
            if (value is int cp && Internal.CodePages.TryGet(cp) is null)
                throw new ArgumentOutOfRangeException(nameof(value), value, "This code page is not available on this platform.");
            _tnefMimeCodePage = value;
        }
    }
    private int? _tnefMimeCodePage;

    /// <summary>True for an instance made by <see cref="ForTrustedInput"/>.</summary>
    public bool IsTrustedPreset { get; private init; }

    /// <summary>
    /// Larger limits for files from a trusted source (your own archive, a file the user picked from their own
    /// disk). Use it only when the file cannot come from an unknown sender.
    /// </summary>
    public static MapiReaderOptions ForTrustedInput() => new()
    {
        MaxInputBytes = 2L * 1024 * 1024 * 1024,
        MaxDirectoryEntries = 1_048_576,
        MaxStorageDepth = 128,
        MaxNestingDepth = 32,
        MaxAttachments = 10_000,
        MaxTotalAttachments = 100_000,
        MaxRecipients = 100_000,
        MaxPropertiesPerObject = 100_000,
        MaxNamedProperties = 32_767,
        MaxMultiValueElements = 1_048_576,
        MaxPropertyBytes = 1L * 1024 * 1024 * 1024,
        MaxAttachmentBytes = 2L * 1024 * 1024 * 1024,
        MaxTotalBytesReadMultiple = null,
        MaxRtfDecompressedBytes = 1L * 1024 * 1024 * 1024,
        MaxRtfGroupDepth = 1_024,
        MaxRtfTokens = null,
        MaxTnefAttributes = null,
        MaxTnefAttributeBytes = 1L * 1024 * 1024 * 1024,
        IsTrustedPreset = true,
    };

    /// <summary>A copy of these options; the reader copies the options it is given, so later changes by the caller
    /// do not affect a message already open.</summary>
    public MapiReaderOptions Clone() => (MapiReaderOptions)MemberwiseClone();
}

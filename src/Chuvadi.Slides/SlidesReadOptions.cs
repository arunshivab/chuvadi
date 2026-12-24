using System;

namespace Chuvadi.Slides;

/// <summary>
/// Options for <see cref="Presentation.Load(System.IO.Stream, SlidesReadOptions?, System.Threading.CancellationToken)"/>:
/// the resource limits applied while a presentation is read.
/// <para><b>The defaults are safe for files from anywhere</b> (mail attachments, uploads): every limit below is on.
/// For a very large deck from a source you trust, use <see cref="ForTrustedInput"/>. Each limit is a nullable property;
/// <c>null</c> turns that one check off. Exceeding a limit throws <see cref="SlidesSecurityLimitException"/> naming the
/// limit, the value found and the cap; nothing is returned for a file that breaks a limit.</para>
/// <para>The zip limits (<see cref="MaxEntries"/>, <see cref="MaxTotalUncompressedBytes"/>,
/// <see cref="MaxCompressionRatio"/>) are checked when the file is opened, before anything is decompressed. The others
/// are checked while the parts are read. The limits marked ".ppt only" apply to Chuvadi.Slides.Legacy.</para>
/// <para>An instance may be shared between threads and is never changed by a load.</para>
/// </summary>
public sealed class SlidesReadOptions
{
    /// <summary>Maximum size of the input file or stream (compressed or encrypted), checked before it is buffered or
    /// decrypted. Default 50 MiB; <see cref="ForTrustedInput"/> 1 GiB.</summary>
    public long? MaxInputBytes { get; set; } = 50L << 20;

    /// <summary>Maximum number of entries in the zip container. Default 10,000; trusted 50,000.</summary>
    public int? MaxEntries { get; set; } = 10_000;

    /// <summary>Maximum sum of the declared uncompressed sizes of all zip entries, checked at open. Default 256 MiB;
    /// trusted 2 GiB.</summary>
    public long? MaxTotalUncompressedBytes { get; set; } = 256L << 20;

    /// <summary>Maximum uncompressed : compressed ratio of any zip entry of 1 MiB or more uncompressed (smaller entries
    /// are exempt). Default 200 : 1; trusted 1,000 : 1.</summary>
    public int? MaxCompressionRatio { get; set; } = 200;

    /// <summary>Maximum decompressed size of one XML part, enforced while it is read. Default 64 MiB; trusted 512 MiB.</summary>
    public long? MaxPartBytes { get; set; } = 64L << 20;

    /// <summary>Maximum size of one picture or media part, enforced when its bytes are read
    /// (<see cref="SlideImage.ReadAllBytes(System.Threading.CancellationToken)"/>, <see cref="SlideImage.OpenRead(System.Threading.CancellationToken)"/>). Default 64 MiB; trusted 512 MiB.</summary>
    public long? MaxImageBytes { get; set; } = 64L << 20;

    /// <summary>Maximum XML element nesting in any part. Default 128; trusted 256.</summary>
    public int? MaxXmlDepth { get; set; } = 128;

    /// <summary>Maximum number of XML elements read in one load, over every part. Default 2,000,000; trusted 20,000,000.</summary>
    public int? MaxElements { get; set; } = 2_000_000;

    /// <summary>Maximum XML attributes in the whole load, all parts together. An attribute takes about as much memory as an
    /// element, and the element count alone does not see them, so one part made of attributes could otherwise hold
    /// hundreds of megabytes. Real decks have about two attributes an element, so this is reached after
    /// <see cref="MaxElements"/>. One start tag's attributes are bounded by <see cref="MaxAttributesPerElement"/>, before
    /// they are read. Default 4,000,000; trusted 40,000,000.</summary>
    public long? MaxAttributes { get; set; } = 4_000_000;

    /// <summary>Maximum XML attributes (namespace declarations included) on one start tag. They are counted on the part's
    /// raw text before the runtime XML reader sees the tag, because that reader holds all of a tag's attributes at once:
    /// without this, one tag with millions of attributes would take gigabytes, which <see cref="MaxAttributes"/> cannot
    /// prevent. The largest real element has a few dozen. Default 1,000; trusted 10,000 (the same as the family's other
    /// readers).</summary>
    public int? MaxAttributesPerElement { get; set; } = 1_000;

    /// <summary>Maximum number of slides. Default 2,000; trusted 20,000.</summary>
    public int? MaxSlides { get; set; } = 2_000;

    /// <summary>Maximum shapes drawn on one slide, counting the master's and layout's shapes and every shape inside
    /// groups. Default 10,000; trusted 100,000.</summary>
    public int? MaxShapesPerSlide { get; set; } = 10_000;

    /// <summary>Maximum nesting of groups inside groups. Default 32; trusted 64. Keeps reading safe on a 256 KB thread stack.</summary>
    public int? MaxGroupDepth { get; set; } = 32;

    /// <summary>Maximum cells in one table, spanned cells counted. Default 10,000; trusted 250,000.</summary>
    public int? MaxTableCells { get; set; } = 10_000;

    /// <summary>Maximum characters of text in the whole deck, notes and comments included. Default 16 Mi; trusted 256 Mi.</summary>
    public long? MaxTextChars { get; set; } = 16L << 20;

    /// <summary>Maximum path commands in the outline of one shape (custom geometry, OpenDocument enhanced geometry, or
    /// a preset's paths). Default 10,000; trusted 100,000.</summary>
    public int? MaxGeometryCommands { get; set; } = 10_000;

    /// <summary>Maximum path commands in all the outlines of one load, every shape on every slide together. A small file
    /// can name thousands of preset shapes, each with many commands, so this bounds the memory the outlines take (about
    /// 56 bytes a command). Outlines shared by several slides (a master's shapes) count once. Default 2,000,000; trusted
    /// 50,000,000.</summary>
    public long? MaxTotalGeometryCommands { get; set; } = 2_000_000;

    /// <summary>Maximum formula evaluations for the outline of one shape (guides and equations). Default 5,000; trusted
    /// 50,000. A formula that refers to itself, directly or through others, is always refused.</summary>
    public int? MaxFormulaSteps { get; set; } = 5_000;

    /// <summary>Maximum length of a style chain (OpenDocument parent styles; placeholder inheritance). Default 32;
    /// trusted 64. A chain that loops is always refused.</summary>
    public int? MaxStyleChainDepth { get; set; } = 32;

    /// <summary>Maximum key-derivation spin count of a password-protected file, checked before any key derivation
    /// (which cannot be interrupted). Default 500,000 (five times PowerPoint's 100,000); trusted the same.</summary>
    public int? MaxSpinCount { get; set; } = 500_000;

    /// <summary>.ppt only: maximum records read. Default 2,000,000; trusted 20,000,000.</summary>
    public int? MaxRecords { get; set; } = 2_000_000;

    /// <summary>.ppt only: maximum record nesting. Default 32; trusted 64.</summary>
    public int? MaxRecordDepth { get; set; } = 32;

    /// <summary>.ppt only: maximum persist-directory objects. Default 200,000; trusted 2,000,000.</summary>
    public int? MaxPersistObjects { get; set; } = 200_000;

    /// <summary>.ppt only: maximum length of the chain of saved edits (UserEditAtom). Default 1,000; trusted 10,000.
    /// A chain that loops is always refused.</summary>
    public int? MaxEditChain { get; set; } = 1_000;

    /// <summary>.ppt only: maximum decompressed size of one picture. Default 64 MiB; trusted 512 MiB.</summary>
    public long? MaxBlipBytes { get; set; } = 64L << 20;

    // 1.2.0 (design note D5; approved D-529): metadata lists keep the first N items and report the rest; they never throw.

    /// <summary>Maximum user-defined document properties kept; the rest are reported. Default 1,000; trusted 100,000.</summary>
    public int? MaxCustomProperties { get; set; } = 1_000;

    /// <summary>Maximum custom shows kept; the rest are reported. Default 1,000; trusted 100,000.</summary>
    public int? MaxCustomShows { get; set; } = 1_000;

    /// <summary>Maximum sections kept; the rest are reported. Default 1,000; trusted 100,000.</summary>
    public int? MaxSections { get; set; } = 1_000;

    /// <summary>
    /// Limits for very large decks from a source you trust (files you produced, an internal archive). Every limit is
    /// raised as documented on each property; the spin count stays at 500,000. Memory and time then grow with the file.
    /// Do not use this for mail attachments or uploads. Returns a new instance on every call.
    /// </summary>
    public static SlidesReadOptions ForTrustedInput() => new()
    {
        MaxInputBytes = 1L << 30,
        MaxEntries = 50_000,
        MaxTotalUncompressedBytes = 2L << 30,
        MaxCompressionRatio = 1_000,
        MaxPartBytes = 512L << 20,
        MaxImageBytes = 512L << 20,
        MaxXmlDepth = 256,
        MaxElements = 20_000_000,
        MaxAttributes = 40_000_000,
        MaxAttributesPerElement = 10_000,
        MaxSlides = 20_000,
        MaxShapesPerSlide = 100_000,
        MaxGroupDepth = 64,
        MaxTableCells = 250_000,
        MaxTextChars = 256L << 20,
        MaxGeometryCommands = 100_000,
        MaxTotalGeometryCommands = 50_000_000,
        MaxFormulaSteps = 50_000,
        MaxStyleChainDepth = 64,
        MaxSpinCount = 500_000,
        MaxRecords = 20_000_000,
        MaxRecordDepth = 64,
        MaxPersistObjects = 2_000_000,
        MaxEditChain = 10_000,
        MaxBlipBytes = 512L << 20,
        MaxCustomProperties = 100_000,
        MaxCustomShows = 100_000,
        MaxSections = 100_000,
    };

    /// <summary>Entries smaller than this (uncompressed) are exempt from <see cref="MaxCompressionRatio"/>.</summary>
    internal const long CompressionRatioThresholdBytes = 1L << 20;

    /// <summary>The group depth up to which reading is measured to fit a 256 KB stack without a stack check (StackTests,
    /// PptStackTests: the trusted maximum, 64, is read on a 256 KB thread).</summary>
    internal const int StackSafeGroupDepth = 64;

    /// <summary>A copy of these options, so a load never sees a caller's later changes.</summary>
    internal SlidesReadOptions Snapshot() => (SlidesReadOptions)MemberwiseClone();
}

/// <summary>Which limit a <see cref="SlidesSecurityLimitException"/> reports.</summary>
public enum SlidesLimit
{
    /// <summary><see cref="SlidesReadOptions.MaxInputBytes"/>.</summary>
    InputBytes,
    /// <summary><see cref="SlidesReadOptions.MaxEntries"/>.</summary>
    Entries,
    /// <summary><see cref="SlidesReadOptions.MaxTotalUncompressedBytes"/>.</summary>
    TotalUncompressedBytes,
    /// <summary><see cref="SlidesReadOptions.MaxCompressionRatio"/>.</summary>
    CompressionRatio,
    /// <summary><see cref="SlidesReadOptions.MaxPartBytes"/>.</summary>
    PartBytes,
    /// <summary><see cref="SlidesReadOptions.MaxImageBytes"/>.</summary>
    ImageBytes,
    /// <summary><see cref="SlidesReadOptions.MaxXmlDepth"/>.</summary>
    XmlDepth,
    /// <summary><see cref="SlidesReadOptions.MaxElements"/>.</summary>
    Elements,
    /// <summary><see cref="SlidesReadOptions.MaxSlides"/>.</summary>
    Slides,
    /// <summary><see cref="SlidesReadOptions.MaxShapesPerSlide"/>.</summary>
    ShapesPerSlide,
    /// <summary><see cref="SlidesReadOptions.MaxGroupDepth"/>.</summary>
    GroupDepth,
    /// <summary><see cref="SlidesReadOptions.MaxTableCells"/>.</summary>
    TableCells,
    /// <summary><see cref="SlidesReadOptions.MaxTextChars"/>.</summary>
    TextChars,
    /// <summary><see cref="SlidesReadOptions.MaxGeometryCommands"/>.</summary>
    GeometryCommands,
    /// <summary><see cref="SlidesReadOptions.MaxFormulaSteps"/>.</summary>
    FormulaSteps,
    /// <summary><see cref="SlidesReadOptions.MaxStyleChainDepth"/>.</summary>
    StyleChainDepth,
    /// <summary><see cref="SlidesReadOptions.MaxSpinCount"/>.</summary>
    SpinCount,
    /// <summary><see cref="SlidesReadOptions.MaxRecords"/> (.ppt).</summary>
    Records,
    /// <summary><see cref="SlidesReadOptions.MaxRecordDepth"/> (.ppt).</summary>
    RecordDepth,
    /// <summary><see cref="SlidesReadOptions.MaxPersistObjects"/> (.ppt).</summary>
    PersistObjects,
    /// <summary><see cref="SlidesReadOptions.MaxEditChain"/> (.ppt).</summary>
    EditChain,
    /// <summary><see cref="SlidesReadOptions.MaxBlipBytes"/> (.ppt).</summary>
    BlipBytes,
    /// <summary><see cref="SlidesReadOptions.MaxTotalGeometryCommands"/>.</summary>
    TotalGeometryCommands,
    /// <summary><see cref="SlidesReadOptions.MaxAttributes"/>.</summary>
    Attributes,
    /// <summary><see cref="SlidesReadOptions.MaxAttributesPerElement"/>.</summary>
    AttributesPerElement,
}

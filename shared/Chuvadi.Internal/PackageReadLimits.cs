using System;
using System.IO;

namespace Chuvadi.Internal;

/// <summary>
/// The limits for reading a zip-based package from an untrusted source through <see cref="BoundedZip"/>,
/// <see cref="BoundedXml"/> and the hardened <see cref="OoxmlPackage.Open(Stream, PackageReadLimits, System.Threading.CancellationToken, bool)"/>.
/// Every limit is nullable: null turns that one check off. A breach throws <see cref="PackageReadLimitException"/>,
/// which each format package translates into its own public exception. Damage that is not a limit breach is reported
/// as <see cref="InvalidDataException"/>.
/// <para>The values are the caller's: this type has no defaults of its own, so each format package keeps its documented
/// defaults and its trusted-input opt-out.</para>
/// </summary>
internal sealed class PackageReadLimits
{
    /// <summary>Maximum zip entries, checked from the end-of-central-directory record BEFORE the runtime's zip reader
    /// builds its entry list, and again on that list.</summary>
    public long? MaxEntries { get; init; }

    /// <summary>Maximum sum of the declared uncompressed sizes of all entries, checked at open.</summary>
    public long? MaxTotalUncompressedBytes { get; init; }

    /// <summary>Maximum uncompressed : compressed ratio of an entry of <see cref="CompressionRatioThresholdBytes"/> or more.</summary>
    public long? MaxCompressionRatio { get; init; }

    /// <summary>Entries smaller than this (uncompressed) are exempt from <see cref="MaxCompressionRatio"/>. Default 1 MiB.</summary>
    public long CompressionRatioThresholdBytes { get; init; } = 1L << 20;

    /// <summary>Maximum decompressed size of [Content_Types].xml and of each .rels part.</summary>
    public long? MaxManifestBytes { get; init; }

    /// <summary>Maximum XML element nesting in a part read through <see cref="BoundedXml"/>.</summary>
    public int? MaxXmlDepth { get; init; }

    /// <summary>The element budget shared by every XML part of one load (null: elements are not counted).</summary>
    public XmlElementBudget? Elements { get; init; }

    /// <summary>
    /// The attribute budget shared by every XML part of one load (null: attributes are not counted). Namespace
    /// declarations count, as in <see cref="System.Xml.XmlReader.AttributeCount"/>. This bounds the total; it cannot
    /// bound one start tag, because the runtime reader holds a whole start tag before any caller sees it: that is
    /// <see cref="MaxXmlAttributesPerElement"/>.
    /// </summary>
    public XmlAttributeBudget? Attributes { get; init; }

    /// <summary>
    /// Maximum attributes (namespace declarations included) on one start tag, counted on the part's raw text BEFORE the
    /// runtime reader sees the tag, so the memory one tag costs is bounded by this value. Null: not counted.
    /// </summary>
    public int? MaxXmlAttributesPerElement { get; init; }

    /// <summary>
    /// True: two entries whose names differ only in letter case make the package invalid
    /// (<see cref="InvalidDataException"/>), so a reader and an editor cannot be shown different parts under one name
    /// (OPC Part 2 §6.2.2.3 makes such names equivalent). False: the first such entry wins, as the original
    /// <see cref="OoxmlPackage.Open(Stream)"/> does.
    /// </summary>
    public bool RefuseCaseDuplicates { get; init; } = true;

    /// <summary>
    /// True: a part's relationships are read when they are first asked for, so an unvisited .rels part costs nothing
    /// and damage in it does not stop the package from opening. False: every .rels part is read at open.
    /// </summary>
    public bool LoadRelationshipsOnDemand { get; init; } = true;
}

/// <summary>Which limit a <see cref="PackageReadLimitException"/> reports.</summary>
internal enum PackageReadLimit
{
    /// <summary><see cref="PackageReadLimits.MaxEntries"/>.</summary>
    Entries,
    /// <summary><see cref="PackageReadLimits.MaxTotalUncompressedBytes"/>.</summary>
    TotalUncompressedBytes,
    /// <summary><see cref="PackageReadLimits.MaxCompressionRatio"/>.</summary>
    CompressionRatio,
    /// <summary>The per-entry cap the caller passed when opening an entry (or <see cref="PackageReadLimits.MaxManifestBytes"/>).</summary>
    EntryBytes,
    /// <summary><see cref="PackageReadLimits.MaxXmlDepth"/>.</summary>
    XmlDepth,
    /// <summary>The <see cref="XmlElementBudget"/>.</summary>
    XmlElements,
    /// <summary>The <see cref="XmlAttributeBudget"/>.</summary>
    XmlAttributes,
    /// <summary><see cref="PackageReadLimits.MaxXmlAttributesPerElement"/>.</summary>
    XmlAttributesPerElement,
}

/// <summary>
/// Thrown by the shared package reading code when an input exceeds a caller-supplied limit. Each format package
/// translates it into its own public exception, as with <see cref="Crypto.PackageLimitException"/>.
/// </summary>
internal sealed class PackageReadLimitException : Exception
{
    public PackageReadLimit Limit { get; }
    public long Actual { get; }
    public long Allowed { get; }
    /// <summary>The entry or part the limit was hit in, when there is one (a normalised name, no leading '/').</summary>
    public string? EntryName { get; }

    public PackageReadLimitException(PackageReadLimit limit, long actual, long allowed, string? entryName = null)
        : base($"The package exceeds the {limit} limit: {actual:N0} > {allowed:N0}" + (entryName is null ? "." : $" ('{entryName}')."))
    {
        Limit = limit;
        Actual = actual;
        Allowed = allowed;
        EntryName = entryName;
    }
}

/// <summary>
/// A count of XML elements shared by every part of one load, so a package cannot spread a flood over many parts. One
/// load runs on one thread; the count is not locked.
/// </summary>
internal sealed class XmlElementBudget
{
    public XmlElementBudget(long? max) => Max = max;

    /// <summary>The most elements allowed (null: no cap).</summary>
    public long? Max { get; }

    /// <summary>Elements counted so far.</summary>
    public long Count { get; private set; }

    /// <summary>Counts <paramref name="n"/> more; false when that passes <see cref="Max"/> (the count still moves).</summary>
    public bool TryAdd(long n = 1)
    {
        Count += n;
        return Max is not long m || Count <= m;
    }
}

/// <summary>
/// A count of XML attributes shared by every part of one load, as <see cref="XmlElementBudget"/> is for elements. A
/// caller that wants a per-part total gives each part a new budget. One load runs on one thread; the count is not locked.
/// </summary>
internal sealed class XmlAttributeBudget
{
    public XmlAttributeBudget(long? max) => Max = max;

    /// <summary>The most attributes allowed (null: no cap).</summary>
    public long? Max { get; }

    /// <summary>Attributes counted so far.</summary>
    public long Count { get; private set; }

    /// <summary>Counts <paramref name="n"/> more; false when that passes <see cref="Max"/> (the count still moves).</summary>
    public bool TryAdd(long n)
    {
        Count += n;
        return Max is not long m || Count <= m;
    }
}

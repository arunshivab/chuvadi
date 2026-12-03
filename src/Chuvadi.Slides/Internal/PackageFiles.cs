using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Chuvadi.Internal;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// The files of a zip-based presentation, read through the shared hardened package code: <see cref="BoundedZip"/> for
/// OpenDocument and the hardened <see cref="OoxmlPackage"/> for PresentationML (D-431: one right path for the family).
/// Names have no leading '/' ("ppt/slides/slide1.xml"). The shared code's exceptions are translated here into this
/// package's: <see cref="PackageReadLimitException"/> into <see cref="SlidesSecurityLimitException"/>, damage
/// (<see cref="InvalidDataException"/>) into <see cref="SlidesFormatException"/>.
/// </summary>
internal abstract class PackageFiles : IDisposable
{
    protected PackageFiles(ReadContext ctx) => Ctx = ctx;

    protected ReadContext Ctx { get; }

    /// <summary>Every entry name, folders left out, in central-directory order.</summary>
    public abstract IEnumerable<string> Names { get; }

    public abstract bool Contains(string name);

    /// <summary>The declared uncompressed size of an entry, or -1 when it is missing.</summary>
    public abstract long LengthOf(string name);

    protected abstract Stream? OpenRaw(string name, long? maxBytes);

    public abstract void Dispose();

    /// <summary>"\a\b.xml" or "/a/b.xml" → "a/b.xml".</summary>
    public static string Normalize(string name) => BoundedZip.Normalize(name);

    /// <summary>
    /// Opens an entry, refusing more than <paramref name="maxBytes"/> (null: no cap). A breach found while the stream
    /// is read is the shared exception; callers read through <see cref="SafeXml"/> or <see cref="ReadAll"/>, which
    /// translate it with <paramref name="limit"/>. Null when the entry is missing.
    /// </summary>
    public Stream? OpenEntry(string name, long? maxBytes, SlidesLimit limit)
    {
        try
        {
            return OpenRaw(Normalize(name), maxBytes);
        }
        catch (Exception ex) when (SharedPackage.Translate(ex, Ctx, limit) is Exception mapped)
        {
            throw mapped;
        }
    }

    /// <summary>Reads a whole entry into memory under <paramref name="maxBytes"/>; null when the entry is missing.</summary>
    public byte[]? ReadAll(string name, long? maxBytes, SlidesLimit limit)
    {
        try
        {
            using Stream? s = OpenRaw(Normalize(name), maxBytes);
            if (s is null) return null;
            using var ms = new MemoryStream();
            s.CopyTo(ms, 81920);
            return ms.ToArray();
        }
        catch (Exception ex) when (SharedPackage.Translate(ex, Ctx, limit) is Exception mapped)
        {
            throw mapped;
        }
    }
}

/// <summary>An OpenDocument package: the files of a <see cref="BoundedZip"/>.</summary>
internal sealed class ZipFiles : PackageFiles
{
    private readonly BoundedZip _zip;

    private ZipFiles(BoundedZip zip, ReadContext ctx) : base(ctx) => _zip = zip;

    public static ZipFiles Open(Stream seekable, ReadContext ctx)
        => new(SharedPackage.Call(ctx, () => BoundedZip.Open(seekable, SharedPackage.Limits(ctx), ctx.Cancellation)), ctx);

    public override IEnumerable<string> Names => _zip.Names;
    public override bool Contains(string name) => _zip.Contains(name);
    public override long LengthOf(string name) => _zip.LengthOf(name);
    protected override Stream? OpenRaw(string name, long? maxBytes) => _zip.OpenEntry(name, maxBytes);
    public override void Dispose() => _zip.Dispose();
}

/// <summary>A PresentationML package: the entries of a hardened <see cref="OoxmlPackage"/>, read by name whether or not
/// [Content_Types].xml declares them.</summary>
internal sealed class OpcFiles : PackageFiles
{
    public OpcFiles(OoxmlPackage package, ReadContext ctx) : base(ctx) => Package = package;

    public OoxmlPackage Package { get; }

    public static OpcFiles Open(Stream seekable, ReadContext ctx)
        => new(SharedPackage.Call(ctx, () => OoxmlPackage.Open(seekable, SharedPackage.Limits(ctx), ctx.Cancellation, leaveOpen: true)), ctx);

    public override IEnumerable<string> Names
    {
        get
        {
            foreach (string n in Package.EntryNames) yield return n[1..];
        }
    }

    public override bool Contains(string name) => Package.HasEntry("/" + Normalize(name));
    public override long LengthOf(string name) => Package.EntryLength("/" + Normalize(name));
    protected override Stream? OpenRaw(string name, long? maxBytes) => Package.OpenEntry("/" + name, maxBytes);
    public override void Dispose() => Package.Dispose();
}

/// <summary>The limits this package hands to the shared code, and the translation of the shared exceptions.</summary>
internal static class SharedPackage
{
    /// <summary>The shared limits for one load, from its options. Manifests ([Content_Types].xml, .rels) are capped like
    /// any XML part; the element budget is the load's own, so manifests and parts count together.</summary>
    public static PackageReadLimits Limits(ReadContext ctx)
    {
        SlidesReadOptions o = ctx.Options;
        return new PackageReadLimits
        {
            MaxEntries = o.MaxEntries,
            MaxTotalUncompressedBytes = o.MaxTotalUncompressedBytes,
            MaxCompressionRatio = o.MaxCompressionRatio,
            CompressionRatioThresholdBytes = SlidesReadOptions.CompressionRatioThresholdBytes,
            MaxManifestBytes = o.MaxPartBytes,
            MaxXmlDepth = o.MaxXmlDepth,
            Elements = ctx.Elements,
            Attributes = ctx.Attributes,
            MaxXmlAttributesPerElement = o.MaxAttributesPerElement,
            RefuseCaseDuplicates = true,
            LoadRelationshipsOnDemand = true,
        };
    }

    /// <summary>Runs <paramref name="body"/>, translating the shared exceptions (entry caps as <see cref="SlidesLimit.PartBytes"/>).</summary>
    public static T Call<T>(ReadContext ctx, Func<T> body, SlidesLimit entryLimit = SlidesLimit.PartBytes)
    {
        try
        {
            return body();
        }
        catch (Exception ex) when (Translate(ex, ctx, entryLimit) is Exception mapped)
        {
            throw mapped;
        }
    }

    /// <summary>This package's exception for a shared one, or null when <paramref name="ex"/> is not one to translate.</summary>
    public static Exception? Translate(Exception ex, ReadContext ctx, SlidesLimit entryLimit)
    {
        switch (ex)
        {
            case PackageReadLimitException l:
                SlidesLimit limit = l.Limit switch
                {
                    PackageReadLimit.Entries => SlidesLimit.Entries,
                    PackageReadLimit.TotalUncompressedBytes => SlidesLimit.TotalUncompressedBytes,
                    PackageReadLimit.CompressionRatio => SlidesLimit.CompressionRatio,
                    PackageReadLimit.XmlDepth => SlidesLimit.XmlDepth,
                    PackageReadLimit.XmlElements => SlidesLimit.Elements,
                    PackageReadLimit.XmlAttributes => SlidesLimit.Attributes,
                    PackageReadLimit.XmlAttributesPerElement => SlidesLimit.AttributesPerElement,
                    _ => entryLimit,
                };
                return ctx.Limit(limit, l.Actual, l.Allowed, l.EntryName);
            case InvalidDataException d:
                return ctx.Malformed(d.Message, null, d);
            default:
                return null;
        }
    }
}

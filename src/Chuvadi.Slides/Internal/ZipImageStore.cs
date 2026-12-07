using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// The pictures of a zip-based presentation (.pptx, .odp): the package bytes are kept and a picture is decompressed
/// only when its bytes are asked for, within <see cref="SlidesReadOptions.MaxImageBytes"/>. Each request opens its own
/// view of the package, so pictures may be read from several threads.
/// </summary>
internal sealed class ZipImageStore : ImageStore
{
    private readonly byte[] _package;
    private readonly Dictionary<string, SlideImage> _byPart = new(StringComparer.OrdinalIgnoreCase);

    public ZipImageStore(byte[] package, SlidesReadOptions options) : base(options) => _package = package;

    /// <summary>The model picture for a part, created once per part (its type is detected from its first bytes now).</summary>
    public SlideImage Get(PackageFiles zip, string part, ReadContext ctx)
    {
        part = PackageFiles.Normalize(part);
        if (_byPart.TryGetValue(part, out SlideImage? img)) return img;
        ImageType type = ImageType.Unknown;
        long len = zip.LengthOf(part);
        // Only the first bytes are read here, so the size cap is applied when the bytes are asked for, not at load.
        type = SharedPackage.Call(ctx, () =>
        {
            using Stream? s = zip.OpenEntry(part, null, SlidesLimit.ImageBytes);
            if (s is null) return ImageType.Unknown;
            byte[] head = new byte[512];
            int n = s.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            return ImageSniff.Detect(head.AsSpan(0, n));
        }, SlidesLimit.ImageBytes);
        img = new SlideImage(this, part, type, Math.Max(0, len), null);
        _byPart[part] = img;
        return img;
    }

    private readonly Dictionary<string, byte[]> _inline = new(StringComparer.Ordinal);

    /// <summary>A picture stored inside an XML part (OpenDocument office:binary-data), already decoded and bounded.</summary>
    public SlideImage AddInline(string key, byte[] bytes)
    {
        _inline[key] = bytes;
        var img = new SlideImage(this, key, ImageSniff.Detect(bytes.AsSpan(0, Math.Min(bytes.Length, 512))), bytes.Length, null);
        _byPart[key] = img;
        return img;
    }

    protected override byte[] ReadCore(string key, CancellationToken cancellationToken)
    {
        if (_inline.TryGetValue(key, out byte[]? inline)) return (byte[])inline.Clone();
        var ctx = new ReadContext(Options, cancellationToken, SlidesFormat.Unknown);
        using var ms = new MemoryStream(_package, writable: false);
        using ZipFiles zip = ZipFiles.Open(ms, ctx);
        return zip.ReadAll(key, Options.MaxImageBytes, SlidesLimit.ImageBytes)
            ?? throw new SlidesFormatException("The picture's part is missing from the package.", SlidesFormat.Unknown, key);
    }
}

using System;
using System.IO;
using System.Threading;

namespace Chuvadi.Slides;

/// <summary>The kind of picture, detected from its first bytes (the file's own content type is not trusted).</summary>
public enum ImageType
{
    /// <summary>Not recognised.</summary>
    Unknown,
    /// <summary>PNG.</summary>
    Png,
    /// <summary>JPEG.</summary>
    Jpeg,
    /// <summary>GIF.</summary>
    Gif,
    /// <summary>BMP (or a .ppt DIB, given with its file header).</summary>
    Bmp,
    /// <summary>TIFF.</summary>
    Tiff,
    /// <summary>Enhanced Metafile. Not drawn by any Chuvadi library yet: show a placeholder.</summary>
    Emf,
    /// <summary>Windows Metafile. Not drawn by any Chuvadi library yet: show a placeholder.</summary>
    Wmf,
    /// <summary>SVG (text; treat as untrusted markup).</summary>
    Svg,
    /// <summary>WebP.</summary>
    WebP,
    /// <summary>Windows icon.</summary>
    Ico,
    /// <summary>Macintosh PICT (.ppt only).</summary>
    Pict,
}

/// <summary>
/// A picture in the presentation. The bytes are exactly as stored and are read only when asked for
/// (<see cref="ReadAllBytes(CancellationToken)"/>, <see cref="OpenRead(CancellationToken)"/>), within <see cref="SlidesReadOptions.MaxImageBytes"/>, while the
/// <see cref="Presentation"/> is open. A linked picture (<see cref="LinkedTarget"/> set) has no bytes: its address is
/// reported and never fetched.
/// </summary>
public sealed class SlideImage
{
    private readonly ImageStore? _store;
    private readonly string? _key;

    internal SlideImage(ImageStore? store, string? key, ImageType type, long length, string? linkedTarget)
    {
        _store = store;
        _key = key;
        Type = type;
        Length = length;
        LinkedTarget = linkedTarget;
    }

    /// <summary>The kind of picture.</summary>
    public ImageType Type { get; }

    /// <summary>The size of the stored bytes (0 for a linked picture).</summary>
    public long Length { get; }

    /// <summary>The part or stream the picture comes from, or null for a linked picture.</summary>
    public string? PartName => _key;

    /// <summary>The address of a linked picture, as stored; null for a picture inside the file.</summary>
    public string? LinkedTarget { get; }

    /// <summary>True when the bytes are inside the file.</summary>
    public bool HasData => _store is not null && _key is not null;

    /// <summary>True for <see cref="ImageType.Emf"/> and <see cref="ImageType.Wmf"/>, which no Chuvadi library draws yet.</summary>
    public bool IsMetafile => Type is ImageType.Emf or ImageType.Wmf or ImageType.Pict;

    /// <summary>The stored bytes.</summary>
    /// <exception cref="InvalidOperationException">The picture is linked (<see cref="HasData"/> is false).</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="SlidesSecurityLimitException">The picture is larger than <see cref="SlidesReadOptions.MaxImageBytes"/>.</exception>
    public byte[] ReadAllBytes() => ReadAllBytes(CancellationToken.None);

    /// <summary>The stored bytes, observing <paramref name="cancellationToken"/> while the picture is found and read
    /// (a .ppt picture's decompression itself is checked before and after).</summary>
    /// <exception cref="InvalidOperationException">The picture is linked (<see cref="HasData"/> is false).</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="SlidesSecurityLimitException">The picture is larger than <see cref="SlidesReadOptions.MaxImageBytes"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public byte[] ReadAllBytes(CancellationToken cancellationToken)
    {
        if (!HasData) throw new InvalidOperationException("This picture is linked; the file holds only its address (LinkedTarget).");
        return _store!.ReadAll(_key!, cancellationToken);
    }

    /// <summary>A stream over the stored bytes; dispose it before the presentation.</summary>
    /// <exception cref="InvalidOperationException">The picture is linked (<see cref="HasData"/> is false).</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    public Stream OpenRead() => OpenRead(CancellationToken.None);

    /// <summary>As <see cref="OpenRead()"/>, observing <paramref name="cancellationToken"/> as
    /// <see cref="ReadAllBytes(CancellationToken)"/> does.</summary>
    /// <exception cref="InvalidOperationException">The picture is linked (<see cref="HasData"/> is false).</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Stream OpenRead(CancellationToken cancellationToken) => new MemoryStream(ReadAllBytes(cancellationToken), writable: false);
}

/// <summary>Where a presentation's pictures are read from, while it is open. Each format supplies its own.</summary>
internal abstract class ImageStore : IDisposable
{
    private bool _disposed;

    protected ImageStore(SlidesReadOptions options) => Options = options;

    protected SlidesReadOptions Options { get; }

    public byte[] ReadAll(string key, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(Presentation));
        cancellationToken.ThrowIfCancellationRequested();
        byte[] bytes = ReadCore(key, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return bytes;
    }

    protected abstract byte[] ReadCore(string key, CancellationToken cancellationToken);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DisposeCore();
    }

    protected virtual void DisposeCore() { }
}

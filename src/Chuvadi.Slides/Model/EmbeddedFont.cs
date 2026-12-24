using System;
using System.IO;
using System.Threading;

namespace Chuvadi.Slides;

/// <summary>Which face of a family an <see cref="EmbeddedFont"/> is.</summary>
public enum EmbeddedFontStyle
{
    /// <summary>The regular face.</summary>
    Regular,
    /// <summary>The bold face.</summary>
    Bold,
    /// <summary>The italic face.</summary>
    Italic,
    /// <summary>The bold italic face.</summary>
    BoldItalic,
}

/// <summary>
/// A font stored in the presentation (D-505), so text set in it can be drawn as its author saw it. The bytes are exactly
/// as stored and are read only when asked for, within <see cref="SlidesReadOptions.MaxImageBytes"/>, while the
/// <see cref="Presentation"/> is open. Nothing here parses, installs or checks the font: its format is the one the file
/// declares (<see cref="ContentType"/>; a .pptx usually stores "application/x-fontdata", an .odp TrueType or OpenType
/// files; a .ppt declares none, and [MS-PPT] §2.11.5 says its fonts are Embedded OpenType). Treat the bytes as untrusted input for whatever font reader receives them.
/// </summary>
public sealed class EmbeddedFont
{
    private readonly ImageStore _store;
    private readonly string _key;

    internal EmbeddedFont(ImageStore store, string part, string typeface, EmbeddedFontStyle style, string? contentType, long length,
        string? key = null)
    {
        _store = store;
        _key = key ?? part;
        PartName = part;
        Typeface = typeface;
        Style = style;
        ContentType = contentType;
        Length = length;
    }

    /// <summary>The family name as the file declares it (the name runs use, such as <see cref="TextFont.Latin"/>).</summary>
    public string Typeface { get; }

    /// <summary>Which face this is.</summary>
    public EmbeddedFontStyle Style { get; }

    /// <summary>The content type the package declares for the font part (.pptx), or the format the file names (.odp, such
    /// as "truetype"), as stored; null when none is given.</summary>
    public string? ContentType { get; }

    /// <summary>The size of the stored bytes.</summary>
    public long Length { get; }

    /// <summary>The part the font is stored in; for .ppt, the stream ("PowerPoint Document"), which holds every font.</summary>
    public string PartName { get; }

    /// <summary>
    /// 1.2.0 (N4, D3): only the characters the presentation uses are embedded, as the file states it (.ppt
    /// FontEntityAtom.fEmbedSubsetted, [MS-PPT] §2.9.10); null when the format does not say (.pptx, .odp).
    /// </summary>
    public bool? IsSubset { get; internal init; }

    /// <summary>The stored bytes.</summary>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="SlidesSecurityLimitException">The font is larger than <see cref="SlidesReadOptions.MaxImageBytes"/>.</exception>
    public byte[] ReadAllBytes() => ReadAllBytes(CancellationToken.None);

    /// <summary>The stored bytes, observing <paramref name="cancellationToken"/>.</summary>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="SlidesSecurityLimitException">The font is larger than <see cref="SlidesReadOptions.MaxImageBytes"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public byte[] ReadAllBytes(CancellationToken cancellationToken) => _store.ReadAll(_key, cancellationToken);

    /// <summary>A stream over the stored bytes; dispose it before the presentation.</summary>
    public Stream OpenRead() => OpenRead(CancellationToken.None);

    /// <summary>As <see cref="OpenRead()"/>, observing <paramref name="cancellationToken"/>.</summary>
    public Stream OpenRead(CancellationToken cancellationToken) => new MemoryStream(ReadAllBytes(cancellationToken), writable: false);
}

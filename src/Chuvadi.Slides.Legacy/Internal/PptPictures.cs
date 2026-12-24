using System;
using System.Threading;
using System.Collections.Generic;
using Chuvadi.Internal.OfficeArt;
using Chuvadi.Slides.Internal;

namespace Chuvadi.Slides.Legacy.Internal;

/// <summary>
/// The pictures of a .ppt ([MS-PPT] §2.1.3 Pictures stream; [MS-ODRAW] §2.2.20 to §2.2.32), read through the shared
/// OfficeArt BLIP reader. The drawing group's BStore container lists the pictures (FBSE records); a shape names one by
/// its 1-based index (pib). Each FBSE either embeds its BLIP or points into the Pictures stream. Records are checked
/// when a shape first names them; picture bytes are produced only when asked for:
/// <list type="bullet">
/// <item>PNG, JPEG, TIFF: the stored bytes;</item>
/// <item>EMF, WMF, PICT: the metafile, inflated when it is stored compressed (the compression is the container's, not the
/// picture's), checked against its declared size and <see cref="SlidesReadOptions.MaxImageBytes"/>;</item>
/// <item>DIB: a BMP file, the 14-byte file header written in front of the stored bytes, which are unchanged.</item>
/// </list>
/// Limits: <see cref="SlidesReadOptions.MaxBlipBytes"/> per record, <see cref="SlidesReadOptions.MaxImageBytes"/> per
/// inflated metafile, <see cref="SlidesReadOptions.MaxRecords"/> for the number of BStore entries.
/// </summary>
internal sealed class PptImageStore : ImageStore
{
    private readonly ReadOnlyMemory<byte> _document;
    private readonly ReadOnlyMemory<byte> _pictures;
    private readonly IReadOnlyList<OfficeArtFbse> _entries;
    private readonly OfficeArtLimits _limits;
    private readonly Dictionary<int, SlideImage?> _byPib = new();
    private readonly Dictionary<string, OfficeArtBlip> _blips = new(StringComparer.Ordinal);

    private PptImageStore(SlidesReadOptions options, ReadOnlyMemory<byte> document, ReadOnlyMemory<byte> pictures,
        IReadOnlyList<OfficeArtFbse> entries, OfficeArtLimits limits) : base(options)
    {
        _document = document;
        _pictures = pictures;
        _entries = entries;
        _limits = limits;
    }

    public static OfficeArtLimits Limits(SlidesReadOptions o) => new()
    {
        MaxEntries = o.MaxRecords is int r ? Math.Max(1, r) : null,
        MaxBlipBytes = o.MaxBlipBytes,
        MaxDecompressedBytes = o.MaxImageBytes,
    };

    /// <summary>
    /// The store for a document whose BStore container is at <paramref name="bstore"/> in <paramref name="document"/>
    /// (null: no pictures). A damaged BStore gives a warning and an empty store; a limit breach throws.
    /// </summary>
    public static PptImageStore Create(SlidesReadOptions options, byte[] document, Rec? bstore, byte[] pictures, ReadContext ctx)
    {
        OfficeArtLimits limits = Limits(options);
        IReadOnlyList<OfficeArtFbse> entries = Array.Empty<OfficeArtFbse>();
        if (bstore is Rec b)
        {
            try
            {
                entries = OfficeArtBlipReader.ReadBStoreContainer(document, b.Offset - 8, limits, ctx.Cancellation);
            }
            catch (OfficeArtLimitExceededException ex)
            {
                throw Map(ex, ctx);
            }
            catch (OfficeArtFormatException ex)
            {
                ctx.Warn(SlidesWarningCode.DamagedContent, "The picture list is damaged; pictures are kept without their images: " + ex.Message, null, "PowerPoint Document");
            }
        }
        return new PptImageStore(options, document, pictures, entries, limits);
    }

    /// <summary>
    /// The picture a shape names by <paramref name="pib"/>, or null (with a warning) when the entry is missing, empty or
    /// damaged, so the shape is kept without its image.
    /// </summary>
    public SlideImage? Image(int pib, ReadContext ctx, int? slide, string? linkedTarget = null)
    {
        if (_byPib.TryGetValue(pib, out SlideImage? known))
            return known is null || linkedTarget is null ? known : new SlideImage(this, "pib:" + pib, known.Type, known.Length, linkedTarget);
        SlideImage? img = null;
        try
        {
            OfficeArtBlip? blip = Blip(pib);
            if (blip is null)
                ctx.Warn(SlidesWarningCode.MissingPart, "A picture names an entry the picture list does not have; it is kept without its image.", slide, "Pictures");
            else
            {
                string key = "pib:" + pib;
                _blips[key] = blip;
                long length = blip.Kind == OfficeArtBlipType.Dib ? blip.StoredData.Length + 14L
                    : blip.IsCompressed ? blip.MetafileSize : blip.StoredData.Length;
                img = new SlideImage(this, key, TypeOf(blip.Kind), length, null);
            }
        }
        catch (OfficeArtLimitExceededException ex)
        {
            throw Map(ex, ctx);
        }
        catch (OfficeArtFormatException ex)
        {
            ctx.Warn(SlidesWarningCode.DamagedContent, "A picture is damaged and is kept without its image: " + ex.Message, slide, "Pictures");
        }
        _byPib[pib] = img;
        return img is null || linkedTarget is null ? img : new SlideImage(this, "pib:" + pib, img.Type, img.Length, linkedTarget);
    }

    /// <summary>
    /// A picture bullet: the BLIP record inside a BlipEntityAtom at <paramref name="offset"/> in the document stream
    /// ([MS-PPT] §2.9.73), or null (with a warning) when it is damaged.
    /// </summary>
    public SlideImage? Bullet(int index, int offset, int end, ReadContext ctx, int? slide)
    {
        int key = -1 - index;   // bullets share the cache with BStore entries, which are 1 and up
        if (_byPib.TryGetValue(key, out SlideImage? known)) return known;
        SlideImage? img = null;
        try
        {
            // The atom's blip is an OfficeArtBStoreContainerFileBlock: a BLIP, or an FBSE that embeds one.
            IReadOnlyList<OfficeArtDelayBlock> blocks = OfficeArtBlipReader.ReadBStoreDelay(_document[offset..end], out _, _limits, ctx.Cancellation);
            OfficeArtBlip? blip = blocks.Count == 0 ? null : blocks[0].Blip ?? blocks[0].Fbse?.EmbeddedBlip;
            if (blip is null)
            {
                ctx.Warn(SlidesWarningCode.MissingPart, "A picture bullet has no picture; the bullet character is used.", slide, "PowerPoint Document");
                _byPib[key] = null;
                return null;
            }
            string k = "bullet:" + index;
            _blips[k] = blip;
            long length = blip.Kind == OfficeArtBlipType.Dib ? blip.StoredData.Length + 14L
                : blip.IsCompressed ? blip.MetafileSize : blip.StoredData.Length;
            img = new SlideImage(this, k, TypeOf(blip.Kind), length, null);
        }
        catch (OfficeArtLimitExceededException ex)
        {
            throw Map(ex, ctx);
        }
        catch (OfficeArtFormatException ex)
        {
            ctx.Warn(SlidesWarningCode.DamagedContent, "A picture bullet is damaged; the bullet character is used: " + ex.Message, slide, "PowerPoint Document");
        }
        _byPib[key] = img;
        return img;
    }

    private OfficeArtBlip? Blip(int pib)
    {
        if (pib < 1 || pib > _entries.Count) return null;
        OfficeArtFbse e = _entries[pib - 1];
        if (e.EmbeddedBlip is not null) return e.EmbeddedBlip;
        if (e.RefCount == 0 || e.DelayOffset == 0xFFFFFFFF || _pictures.Length == 0) return null;
        return OfficeArtBlipReader.ReadBlip(_pictures, e.DelayOffset, _limits);
    }

    private static ImageType TypeOf(OfficeArtBlipType kind) => kind switch
    {
        OfficeArtBlipType.Png => ImageType.Png,
        OfficeArtBlipType.Jpeg or OfficeArtBlipType.CmykJpeg => ImageType.Jpeg,
        OfficeArtBlipType.Emf => ImageType.Emf,
        OfficeArtBlipType.Wmf => ImageType.Wmf,
        OfficeArtBlipType.Pict => ImageType.Pict,
        OfficeArtBlipType.Dib => ImageType.Bmp,
        OfficeArtBlipType.Tiff => ImageType.Tiff,
        _ => ImageType.Unknown,
    };

    protected override byte[] ReadCore(string key, CancellationToken cancellationToken)
    {
        // 1.2.0 (N4): an embedded font's bytes, "font:<offset>:<length>" in the document stream, exactly as stored.
        if (key.StartsWith("font:", StringComparison.Ordinal))
        {
            string[] at = key.Split(':');
            int offset = int.Parse(at[1], System.Globalization.CultureInfo.InvariantCulture);
            int length = int.Parse(at[2], System.Globalization.CultureInfo.InvariantCulture);
            if (Options.MaxImageBytes is long fmax && length > fmax)
                throw new ReadContext(Options, cancellationToken, SlidesFormat.Ppt).Limit(SlidesLimit.ImageBytes, length, fmax, "PowerPoint Document");
            if (offset < 0 || length < 0 || offset > _document.Length - length)
                throw new SlidesFormatException("The font is not in this presentation.", SlidesFormat.Ppt, key);
            return _document.Slice(offset, length).ToArray();
        }
        if (!_blips.TryGetValue(key, out OfficeArtBlip? blip))
            throw new SlidesFormatException("The picture is not in this presentation.", SlidesFormat.Ppt, key);
        var ctx = new ReadContext(Options, cancellationToken, SlidesFormat.Ppt);
        try
        {
            byte[] bytes = blip.GetPictureBytes(_limits);
            if (blip.Kind == OfficeArtBlipType.Dib) bytes = OfficeArtBlip.CreateBmpFile(bytes);
            if (Options.MaxImageBytes is long max && bytes.Length > max)
                throw ctx.Limit(SlidesLimit.ImageBytes, bytes.Length, max, "Pictures");
            return bytes;
        }
        catch (OfficeArtLimitExceededException ex)
        {
            throw Map(ex, ctx);
        }
        catch (OfficeArtFormatException ex)
        {
            throw new SlidesFormatException("The picture is damaged: " + ex.Message, SlidesFormat.Ppt, "Pictures", ex);
        }
    }

    private static SlidesSecurityLimitException Map(OfficeArtLimitExceededException ex, ReadContext ctx)
    {
        SlidesLimit limit = ex.Limit switch
        {
            OfficeArtLimit.Entries => SlidesLimit.Records,
            OfficeArtLimit.DecompressedBytes => SlidesLimit.ImageBytes,
            _ => SlidesLimit.BlipBytes,
        };
        return ctx.Limit(limit, ex.Actual, ex.Maximum, "Pictures");
    }
}

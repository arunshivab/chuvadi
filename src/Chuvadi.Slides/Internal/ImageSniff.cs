using System;

namespace Chuvadi.Slides.Internal;

/// <summary>Picture kinds from their first bytes (the stored content type and the file name are not trusted).</summary>
internal static class ImageSniff
{
    public static ImageType Detect(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return ImageType.Png;
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ImageType.Jpeg;
        if (b.Length >= 6 && b[0] == (byte)'G' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'8') return ImageType.Gif;
        if (b.Length >= 2 && b[0] == (byte)'B' && b[1] == (byte)'M') return ImageType.Bmp;
        if (b.Length >= 4 && ((b[0] == 0x49 && b[1] == 0x49 && b[2] == 0x2A && b[3] == 0) || (b[0] == 0x4D && b[1] == 0x4D && b[2] == 0 && b[3] == 0x2A))) return ImageType.Tiff;
        if (b.Length >= 44 && b[0] == 1 && b[1] == 0 && b[2] == 0 && b[3] == 0 && b[40] == 0x20 && b[41] == 0x45 && b[42] == 0x4D && b[43] == 0x46) return ImageType.Emf;
        if (b.Length >= 4 && b[0] == 0xD7 && b[1] == 0xCD && b[2] == 0xC6 && b[3] == 0x9A) return ImageType.Wmf;     // placeable WMF
        if (b.Length >= 4 && (b[0] == 1 || b[0] == 2) && b[1] == 0 && b[2] == 9 && b[3] == 0) return ImageType.Wmf;    // WMF header
        if (b.Length >= 12 && b[0] == (byte)'R' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'F'
            && b[8] == (byte)'W' && b[9] == (byte)'E' && b[10] == (byte)'B' && b[11] == (byte)'P') return ImageType.WebP;
        if (b.Length >= 4 && b[0] == 0 && b[1] == 0 && b[2] == 1 && b[3] == 0) return ImageType.Ico;
        if (LooksLikeSvg(b)) return ImageType.Svg;
        return ImageType.Unknown;
    }

    private static bool LooksLikeSvg(ReadOnlySpan<byte> b)
    {
        int n = Math.Min(b.Length, 512);
        string head = System.Text.Encoding.UTF8.GetString(b[..n]);
        return head.Contains("<svg", StringComparison.OrdinalIgnoreCase);
    }
}

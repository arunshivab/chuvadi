using System;
using System.Buffers.Binary;
using System.Text;
using Chuvadi.Slides.Internal;

namespace Chuvadi.Slides.Legacy.Internal;

/// <summary>
/// The SummaryInformation property set ([MS-OLEPS] §2.21, FMTID F29F85E0-4FF9-1068-AB91-08002B27B3D9): title,
/// subject, author, keywords, comments, last author and the two dates. 8-bit strings are decoded with the set's code
/// page (property 1) through the runtime's code-page encodings; an unknown code page skips the string properties with
/// a warning. Everything is bounds-checked; a damaged set gives no properties and a warning.
/// </summary>
internal static class PropertySet
{
    public static PresentationProperties Read(byte[] b, ReadContext ctx)
    {
        try
        {
            return ReadCore(b, ctx);
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or OverflowException or DecoderFallbackException)
        {
            ctx.Warn(SlidesWarningCode.PropertySkipped, "The document properties are damaged and were skipped.", null, "\u0005SummaryInformation");
            return PresentationProperties.Empty;
        }
    }

    private static PresentationProperties ReadCore(byte[] b, ReadContext ctx)
    {
        if (b.Length < 48 || BinaryPrimitives.ReadUInt16LittleEndian(b) != 0xFFFE) return PresentationProperties.Empty;
        uint sets = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(24));
        if (sets == 0) return PresentationProperties.Empty;
        uint sectionOffset = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(44));
        if (sectionOffset > b.Length - 8) return PresentationProperties.Empty;
        int sec = (int)sectionOffset;
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(sec));
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(sec + 4));
        int secEnd = (int)Math.Min((long)sec + size, b.Length);
        count = Math.Min(count, 256);

        int codePage = 1252;
        var offsets = new (uint Pid, int At)[count];
        for (int i = 0; i < count; i++)
        {
            int e = sec + 8 + i * 8;
            if (e + 8 > secEnd) { count = (uint)i; break; }
            offsets[i] = (BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(e)), sec + (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(e + 4)), int.MaxValue / 2));
        }
        foreach ((uint pid, int at) in offsets.AsSpan(0, (int)count))
            if (pid == 1 && at + 6 <= secEnd && BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at)) == 2)
                codePage = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at + 4));

        Encoding? enc = codePage switch
        {
            1200 => Encoding.Unicode,
            65001 => Encoding.UTF8,
            1252 or 0 => Latin1252(),
            _ => CodePage(codePage),
        };
        if (enc is null)
            ctx.Warn(SlidesWarningCode.PropertySkipped, $"The document properties use code page {codePage}, which this runtime cannot decode; the text properties were skipped.", null, "\u0005SummaryInformation");

        string? title = null, subject = null, author = null, keywords = null, comments = null, last = null;
        DateTimeOffset? created = null, saved = null;
        foreach ((uint pid, int at) in offsets.AsSpan(0, (int)count))
        {
            if (at + 4 > secEnd) continue;
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at));
            if (pid is 12 or 13 && type == 0x40 && at + 12 <= secEnd)
            {
                long ft = BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(at + 4));
                DateTimeOffset? d = ft > 0 && ft < DateTime.MaxValue.ToFileTimeUtc() ? new DateTimeOffset(DateTime.FromFileTimeUtc(ft)) : null;
                if (pid == 12) created = d; else saved = d;
                continue;
            }
            string? s = type switch
            {
                0x1E when enc is not null => Ansi(b, at + 4, secEnd, enc),
                0x1F => Wide(b, at + 4, secEnd),
                _ => null,
            };
            if (s is null) continue;
            ctx.CountText(s.Length, "\u0005SummaryInformation");
            switch (pid)
            {
                case 2: title = s; break;
                case 3: subject = s; break;
                case 4: author = s; break;
                case 5: keywords = s; break;
                case 6: comments = s; break;
                case 8: last = s; break;
            }
        }
        return new PresentationProperties(title, subject, author, keywords, comments, last, created, saved);
    }

    private static Encoding? CodePage(int cp)
    {
        try
        {
            return System.Text.CodePagesEncodingProvider.Instance.GetEncoding(cp) ?? Encoding.GetEncoding(cp);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static Encoding Latin1252() => CodePage(1252) ?? Encoding.Latin1;

    /// <summary>VT_LPSTR: a byte count, then the bytes (with a terminating NUL, which is removed).</summary>
    private static string? Ansi(byte[] b, int at, int end, Encoding enc)
    {
        if (at + 4 > end) return null;
        uint n = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at));
        if (n > (uint)(end - at - 4)) return null;
        string s = enc.GetString(b, at + 4, (int)n);
        int z = s.IndexOf('\0');
        return z >= 0 ? s[..z] : s;
    }

    /// <summary>VT_LPWSTR: a character count, then UTF-16 (with a terminating NUL, which is removed).</summary>
    private static string? Wide(byte[] b, int at, int end)
    {
        if (at + 4 > end) return null;
        uint n = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at));
        if (n > (uint)(end - at - 4) / 2) return null;
        string s = Encoding.Unicode.GetString(b, at + 4, (int)n * 2);
        int z = s.IndexOf('\0');
        return z >= 0 ? s[..z] : s;
    }
}

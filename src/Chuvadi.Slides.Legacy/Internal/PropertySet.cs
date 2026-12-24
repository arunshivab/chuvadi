using System;
using System.Buffers.Binary;
using System.Collections.Generic;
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
        string? template = null, revision = null, app = null;   // 1.2.0: PIDSI 0x07, 0x09, 0x12 ([MS-OLEPS] §2.25.1)
        DateTimeOffset? created = null, saved = null, printed = null;
        foreach ((uint pid, int at) in offsets.AsSpan(0, (int)count))
        {
            if (at + 4 > secEnd) continue;
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at));
            if (pid is 11 or 12 or 13 && type == 0x40 && at + 12 <= secEnd)
            {
                DateTimeOffset? d = FileTime(b, at + 4);
                if (pid == 11) printed = d; else if (pid == 12) created = d; else saved = d;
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
                case 7: template = s; break;
                case 8: last = s; break;
                case 9: revision = s; break;
                case 18: app = s; break;
            }
        }
        return new PresentationProperties(title, subject, author, keywords, comments, last, created, saved)
        {
            Template = template,
            Revision = revision,
            LastPrinted = printed,
            Application = app,
        };
    }

    /// <summary>
    /// 1.2.0: the DocumentSummaryInformation set ([MS-OSHARED] §2.3.3.2.2) gives category (PIDDSI 0x02),
    /// manager (0x0E) and company (0x0F); its second section ([MS-OSHARED] §2.3.3.2.3, FMTID_UserDefinedProperties) holds
    /// user-defined properties, named by the Dictionary (property 0, [MS-OLEPS] §2.17 and §2.16) in the section's own
    /// code page (property 1). Every property there is kept in file order with its stored type, the reserved "_PID_"
    /// ones included; a type this library does not map is kept as <see cref="CustomPropertyType.Other"/> and reported.
    /// </summary>
    public static PresentationProperties ReadDocumentSummary(byte[] b, ReadContext ctx, PresentationProperties props)
    {
        const string Stream = "\u0005DocumentSummaryInformation";
        if (b.Length < 48 || BinaryPrimitives.ReadUInt16LittleEndian(b) != 0xFFFE) return props;
        uint sets = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(24));
        if (sets >= 1 && Open(b, 44) is SectionView first)
        {
            props = props with
            {
                Category = first.Text(2) ?? props.Category,
                Manager = first.Text(14) ?? props.Manager,
                Company = first.Text(15) ?? props.Company,
            };
        }
        if (sets >= 2 && b.Length >= 68 && Open(b, 64) is SectionView user)
        {
            Dictionary<uint, string> names = user.Names();
            var list = new List<CustomProperty>();
            foreach ((uint pid, int at) in user.Props)
            {
                if (pid is 0 or 1 || pid >= 0x80000000) continue;   // dictionary, code page, locale and behaviour
                if (!CustomProps.Room(list, ctx, Stream)) break;
                names.TryGetValue(pid, out string? name);
                list.Add(user.Value(at, name, ctx, Stream));
            }
            props = props with { Custom = list };
        }
        return props;
    }

    private static SectionView? Open(byte[] b, int offsetField)
    {
        uint off = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(offsetField));
        if (off > b.Length - 8) return null;
        int sec = (int)off;
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(sec));
        uint count = Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(sec + 4)), 4096);
        int end = (int)Math.Min((long)sec + size, b.Length);
        var props = new List<(uint, int)>();
        int codePage = 1252;
        for (int i = 0; i < count; i++)
        {
            int e = sec + 8 + i * 8;
            if (e + 8 > end) break;
            uint pid = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(e));
            long at = sec + (long)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(e + 4));
            if (at + 4 > end) continue;
            props.Add((pid, (int)at));
            if (pid == 1 && at + 6 <= end && BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan((int)at)) == 2)
                codePage = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan((int)at + 4));
        }
        return new SectionView(b, end, props, codePage);
    }

    /// <summary>One section of a property set, bounds-checked.</summary>
    private sealed class SectionView(byte[] b, int end, List<(uint Pid, int At)> props, int codePage)
    {
        public List<(uint Pid, int At)> Props { get; } = props;
        private readonly Encoding? _enc = codePage switch { 1200 => Encoding.Unicode, 65001 => Encoding.UTF8, 1252 or 0 => Latin1252(), _ => CodePage(codePage) };

        public string? Text(uint pid)
        {
            foreach ((uint p, int at) in Props)
            {
                if (p != pid || at + 8 > end) continue;
                uint type = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at)) & 0xFFFF;
                return type switch { 0x1E when _enc is not null => Ansi(b, at + 4, end, _enc), 0x1F => Wide(b, at + 4, end), _ => null };
            }
            return null;
        }

        /// <summary>[MS-OLEPS] §2.17 Dictionary: NumEntries, then DictionaryEntry (§2.16): PropertyIdentifier, Length
        /// (characters with the null), Name (UTF-16 padded to 4 bytes for code page 1200; otherwise 8-bit, unpadded).</summary>
        public Dictionary<uint, string> Names()
        {
            var d = new Dictionary<uint, string>();
            foreach ((uint p, int at) in Props)
            {
                if (p != 0) continue;
                int pos = at;
                if (pos + 4 > end) break;
                uint n = Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(pos)), 4096);
                pos += 4;
                bool wide = codePage == 1200;
                for (int i = 0; i < n && pos + 8 <= end; i++)
                {
                    uint id = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(pos));
                    uint len = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(pos + 4));
                    pos += 8;
                    long bytes = wide ? (long)len * 2 : len;
                    if (bytes > end - pos) break;
                    string name = wide ? Encoding.Unicode.GetString(b, pos, (int)bytes) : (_enc ?? Latin1252()).GetString(b, pos, (int)bytes);
                    int z = name.IndexOf('\0');
                    d.TryAdd(id, z >= 0 ? name[..z] : name);
                    pos += (int)bytes;
                    if (wide) pos = (pos + 3) & ~3;
                }
                break;
            }
            return d;
        }

        /// <summary>A TypedPropertyValue ([MS-OLEPS] §2.15) of a type [MS-OSHARED] §2.3.3.2.3.1 allows; others are kept as
        /// <see cref="CustomPropertyType.Other"/> and reported.</summary>
        public CustomProperty Value(int at, string? name, ReadContext ctx, string stream)
        {
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at)) & 0xFFFF;
            int v = at + 4;
            (CustomPropertyType kind, object? value, string stored) = type switch
            {
                0x02 when v + 2 <= end => (CustomPropertyType.Integer, (object?)(long)BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(v)), "VT_I2"),
                0x03 when v + 4 <= end => (CustomPropertyType.Integer, (long)BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(v)), "VT_I4"),
                0x05 when v + 8 <= end => (CustomPropertyType.Real, BinaryPrimitives.ReadDoubleLittleEndian(b.AsSpan(v)), "VT_R8"),
                0x0B when v + 2 <= end => (CustomPropertyType.Boolean, BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(v)) != 0, "VT_BOOL"),
                0x1E => (CustomPropertyType.Text, _enc is null ? null : Ansi(b, v, end, _enc), "VT_LPSTR"),
                0x1F => (CustomPropertyType.Text, Wide(b, v, end), "VT_LPWSTR"),
                0x40 when v + 8 <= end => (CustomPropertyType.DateTime, FileTime(b, v), "VT_FILETIME"),
                0x41 => (CustomPropertyType.Binary, Blob(b, v, end, ctx), "VT_BLOB"),
                _ => (CustomPropertyType.Other, null, "VT_0x" + type.ToString("X4", System.Globalization.CultureInfo.InvariantCulture)),
            };
            if (value is null)
                ctx.WarnOnce(SlidesWarningFeatures.DocumentProperty, SlidesWarningCode.ContentNotDrawn,
                    kind == CustomPropertyType.Other
                        ? $"The user-defined property \"{name}\" has a type this library does not map ({stored}); it is listed without a value."
                        : $"The user-defined property \"{name}\" could not be read ({stored}); it is listed without a value.", null, stream, "custom:" + name);
            else if (value is string text) ctx.CountText(text.Length, stream);
            return new CustomProperty(name, kind, value, stored, null);
        }
    }

    private static DateTimeOffset? FileTime(byte[] b, int at)
    {
        long ft = BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(at));
        return ft > 0 && ft < DateTime.MaxValue.ToFileTimeUtc() ? new DateTimeOffset(DateTime.FromFileTimeUtc(ft)) : null;
    }

    /// <summary>VT_BLOB ([MS-OLEPS] §2.9 BLOB): a byte count, then the bytes; bounded by MaxImageBytes.</summary>
    private static object? Blob(byte[] b, int at, int end, ReadContext ctx)
    {
        if (at + 4 > end) return null;
        uint n = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at));
        if (n > (uint)(end - at - 4) || n > (ctx.Options.MaxImageBytes ?? long.MaxValue)) return null;
        return (ReadOnlyMemory<byte>)b.AsSpan(at + 4, (int)n).ToArray();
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

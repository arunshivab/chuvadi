using System;
using System.Collections.Generic;
using System.Text;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>
/// The document's properties from the compound file's <c>\u0005SummaryInformation</c> and
/// <c>\u0005DocumentSummaryInformation</c> streams ([MS-OLEPS] 2.21, property ids from [MS-OLEPS] 2.25 and 2.26),
/// into <see cref="DocumentProperties"/>. Strings are decoded with the property set's own code page (property 1),
/// through <see cref="CodePagesEncodingProvider.Instance"/> without registering it. A damaged or unexpected stream is
/// left out with a warning: properties never stop a document from loading.
/// </summary>
internal static class PropertySets
{
    // FMTID_SummaryInformation {F29F85E0-4FF9-1068-AB91-08002B27B3D9}
    private static readonly Guid SummaryFmtid = new("F29F85E0-4FF9-1068-AB91-08002B27B3D9");
    // FMTID_DocSummaryInformation {D5CDD502-2E9C-101B-9397-08002B2CF9AE}
    private static readonly Guid DocSummaryFmtid = new("D5CDD502-2E9C-101B-9397-08002B2CF9AE");

    private const int MaxProperties = 4096;
    private const int MaxStringBytes = 1 << 20;

    public static void ReadSummary(byte[]? stream, DocumentProperties p, List<string> warnings)
    {
        if (stream is null) return;
        var props = Read(stream, SummaryFmtid, "SummaryInformation", warnings);
        if (props is null) return;
        foreach (var (id, value) in props)
        {
            switch (id)
            {
                case 2: p.Title = Str(value); break;
                case 3: p.Subject = Str(value); break;
                case 4: p.Author = Str(value); break;
                case 5: p.Keywords = Str(value); break;
                case 6: p.Description = Str(value); break;
                case 7: p.Template = Str(value); break;
                case 8: p.LastModifiedBy = Str(value); break;
                case 9: p.Revision = Str(value); break;
                case 11: p.LastPrinted = Time(value); break;
                case 12: p.Created = Time(value); break;
                case 13: p.Modified = Time(value); break;
            }
        }
    }

    public static void ReadDocSummary(byte[]? stream, DocumentProperties p, List<string> warnings)
    {
        if (stream is null) return;
        var props = Read(stream, DocSummaryFmtid, "DocumentSummaryInformation", warnings);
        if (props is null) return;
        foreach (var (id, value) in props)
        {
            switch (id)
            {
                case 2: p.Category = Str(value); break;
                case 14: p.Manager = Str(value); break;
                case 15: p.Company = Str(value); break;
                case 29: p.HyperlinkBase = Str(value); break; // PIDDSI_HYPERLINKBASE (VT_LPSTR in Office's files)
            }
        }
    }

    // An empty string is "not set", as Word shows it; a string the model can't hold (a control character) is cleaned.
    private static string? Str(object? v) => v is string s && Clean(s) is { Length: > 0 } c ? c : null;

    private static DateTime? Time(object? v) => v is DateTime d ? d : null;

    private static string Clean(string s)
    {
        var b = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\0') break; // the terminator, and anything after it
            if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { b.Append(c).Append(s[++i]); continue; }
            if (char.IsSurrogate(c) || c is '\uFFFE' or '\uFFFF' || (c < 0x20 && c is not ('\t' or '\n' or '\r'))) continue;
            b.Append(c);
        }
        return b.ToString().Trim();
    }

    /// <summary>The properties of the set with <paramref name="fmtid"/>, or null (with a warning) when the stream is damaged.</summary>
    private static List<(uint Id, object? Value)>? Read(byte[] s, Guid fmtid, string name, List<string> warnings)
    {
        try
        {
            if (s.Length < 28 || U16(s, 0) != 0xFFFE) throw new FormatException("no property set header");
            uint sets = U32(s, 24);
            if (sets == 0 || sets > 16) throw new FormatException("bad number of property sets");
            for (int i = 0; i < sets; i++)
            {
                int at = 28 + i * 20;
                if (at + 20 > s.Length) throw new FormatException("truncated set list");
                var id = new Guid(s.AsSpan(at, 16));
                uint off = U32(s, at + 16);
                if (id != fmtid) continue;
                return ReadSet(s, checked((int)off));
            }
            return null; // the set isn't there: nothing to read
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or IndexOutOfRangeException)
        {
            warnings.Add($"The document's {name} stream is damaged ({ex.Message}); its properties were left out.");
            return null;
        }
    }

    private static List<(uint, object?)> ReadSet(byte[] s, int start)
    {
        if (start < 0 || start + 8 > s.Length) throw new FormatException("set offset outside the stream");
        uint size = U32(s, start), count = U32(s, start + 4);
        if (size < 8 || start + size > s.Length) throw new FormatException("set size outside the stream");
        if (count > MaxProperties || 8 + count * 8L > size) throw new FormatException("too many properties");
        int end = start + (int)size;
        var offsets = new List<(uint Id, int At)>((int)count);
        int codePage = 1252;
        for (int i = 0; i < count; i++)
        {
            uint id = U32(s, start + 8 + i * 8), off = U32(s, start + 12 + i * 8);
            if (off < 8 || start + (long)off + 4 > end) throw new FormatException("property offset outside the set");
            offsets.Add((id, start + (int)off));
            if (id == 1 && U16(s, start + (int)off) == 2) codePage = U16(s, start + (int)off + 4); // CodePage, VT_I2 (an unsigned value)
        }
        var enc = Decoder(codePage);
        var result = new List<(uint, object?)>(offsets.Count);
        foreach (var (id, at) in offsets)
            if (id is > 1 and < 0x80000000) result.Add((id, Value(s, at, end, enc)));
        return result;
    }

    private static object? Value(byte[] s, int at, int end, Func<byte[], int, int, string> decode)
    {
        ushort type = U16(s, at);
        int v = at + 4;
        switch (type)
        {
            case 0x1E: // VT_LPSTR: byte count (with the terminator), then the bytes in the set's code page
            {
                uint n = U32(s, v);
                if (n > MaxStringBytes || v + 4 + (long)n > end) throw new FormatException("string outside the set");
                return decode(s, v + 4, (int)n);
            }
            case 0x1F: // VT_LPWSTR: character count (with the terminator), then UTF-16LE
            {
                uint n = U32(s, v);
                if (n > MaxStringBytes / 2 || v + 4 + n * 2L > end) throw new FormatException("string outside the set");
                return System.Text.Encoding.Unicode.GetString(s, v + 4, (int)n * 2);
            }
            case 0x40: // VT_FILETIME
            {
                if (v + 8 > end) throw new FormatException("time outside the set");
                long ft = (long)(U32(s, v) | ((ulong)U32(s, v + 4) << 32));
                if (ft <= 0 || ft > DateTime.MaxValue.ToFileTimeUtc()) return null;
                return DateTime.FromFileTimeUtc(ft);
            }
            default:
                return null; // numbers, thumbnails, vectors: not needed for DocumentProperties
        }
    }

    private static Func<byte[], int, int, string> Decoder(int codePage)
    {
        Encoding? e = codePage switch
        {
            1200 => System.Text.Encoding.Unicode, // [MS-OLEPS] 2.5: VT_LPSTR in a code page 1200 set is UTF-16LE
            65001 => new UTF8Encoding(false),
            1252 => null,
            _ => CodePagesEncodingProvider.Instance.GetEncoding(codePage),
        };
        if (e is not null) return e.GetString;
        return static (b, at, n) => // Windows-1252 as MS-DOC maps it, and for an unknown code page
        {
            var chars = new char[n];
            Cp1252.Instance.Decode(b.AsSpan(at, n), chars);
            return new string(chars);
        };
    }

    private static ushort U16(byte[] s, int at)
        => at >= 0 && at + 2 <= s.Length ? (ushort)(s[at] | s[at + 1] << 8) : throw new FormatException("read past the end");

    private static uint U32(byte[] s, int at)
        => at >= 0 && at + 4 <= s.Length ? (uint)(s[at] | s[at + 1] << 8 | s[at + 2] << 16 | s[at + 3] << 24) : throw new FormatException("read past the end");
}

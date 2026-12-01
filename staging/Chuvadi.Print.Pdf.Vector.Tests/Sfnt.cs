using System.Buffers.Binary;
using Chuvadi.Fonts.Liberation;

namespace Chuvadi.Print.Pdf.Vector.Tests;

/// <summary>Small sfnt helpers for building test fonts: read a glyph, drop tables, set fsType.</summary>
public static class Sfnt
{
    private static byte[]? s_sans;

    /// <summary>Liberation Sans Regular: a complete TrueType program that allows installable embedding.</summary>
    public static byte[] Sans => s_sans ??= LiberationPack.ReadAllBytes("LiberationSans-Regular.ttf");

    public static byte[] Cff => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ChuvadiTest-Cff.otf"));

    public static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private static (int Offset, int Length)? Table(byte[] font, string tag)
    {
        int n = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < n; i++)
        {
            int rec = 12 + i * 16;
            if (System.Text.Encoding.ASCII.GetString(font, rec, 4) == tag)
                return ((int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(rec + 8)), (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(rec + 12)));
        }
        return null;
    }

    public static int GlyphCount(byte[] font) => BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(Table(font, "maxp")!.Value.Offset + 4));

    /// <summary>The glyph of a character through the (3,1) format 4 cmap, its advance and the units per em.</summary>
    public static (int Gid, int Advance, int UnitsPerEm) Glyph(byte[] font, int ch)
    {
        int upm = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(Table(font, "head")!.Value.Offset + 18));
        int gid = 0;
        (int cmap, int _) = Table(font, "cmap")!.Value;
        int subtables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(cmap + 2));
        for (int i = 0; i < subtables && gid == 0; i++)
        {
            int rec = cmap + 4 + i * 8;
            int platform = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(rec));
            int encoding = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(rec + 2));
            int sub = cmap + (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(rec + 4));
            if (platform != 3 || encoding != 1 || BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(sub)) != 4) continue;
            int segX2 = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(sub + 6));
            int ends = sub + 14, starts = ends + segX2 + 2, deltas = starts + segX2, ranges = deltas + segX2;
            for (int s = 0; s < segX2 / 2; s++)
            {
                int end = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(ends + s * 2));
                if (ch > end) continue;
                int start = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(starts + s * 2));
                if (ch < start) break;
                short delta = BinaryPrimitives.ReadInt16BigEndian(font.AsSpan(deltas + s * 2));
                int rangeOffset = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(ranges + s * 2));
                if (rangeOffset == 0) gid = (ch + delta) & 0xFFFF;
                else
                {
                    int at = ranges + s * 2 + rangeOffset + (ch - start) * 2;
                    int g = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at));
                    gid = g == 0 ? 0 : (g + delta) & 0xFFFF;
                }
                break;
            }
        }
        (int hhea, int _) = Table(font, "hhea")!.Value;
        int metrics = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(hhea + 34));
        (int hmtx, int _) = Table(font, "hmtx")!.Value;
        int advance = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(hmtx + Math.Min(gid, metrics - 1) * 4));
        return (gid, advance, upm);
    }

    /// <summary>The font with the named tables left out (as PDF subsets often are).</summary>
    public static byte[] Without(byte[] font, params string[] tags)
    {
        int n = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var keep = new List<(string Tag, byte[] Data)>();
        for (int i = 0; i < n; i++)
        {
            int rec = 12 + i * 16;
            string tag = System.Text.Encoding.ASCII.GetString(font, rec, 4);
            if (tags.Contains(tag)) continue;
            int off = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(rec + 8));
            int len = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(rec + 12));
            keep.Add((tag, font.AsSpan(off, len).ToArray()));
        }
        int headerLength = 12 + keep.Count * 16;
        int total = headerLength + keep.Sum(t => (t.Data.Length + 3) & ~3);
        var output = new byte[total];
        BinaryPrimitives.WriteUInt32BigEndian(output, BinaryPrimitives.ReadUInt32BigEndian(font));
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(4), (ushort)keep.Count);
        int pos = headerLength;
        for (int i = 0; i < keep.Count; i++)
        {
            int rec = 12 + i * 16;
            System.Text.Encoding.ASCII.GetBytes(keep[i].Tag).CopyTo(output, rec);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(rec + 8), (uint)pos);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(rec + 12), (uint)keep[i].Data.Length);
            keep[i].Data.CopyTo(output, pos);
            pos += (keep[i].Data.Length + 3) & ~3;
        }
        return output;
    }

    /// <summary>A copy of the font with OS/2 fsType set.</summary>
    public static byte[] WithFsType(byte[] font, ushort fsType)
    {
        byte[] copy = (byte[])font.Clone();
        BinaryPrimitives.WriteUInt16BigEndian(copy.AsSpan(Table(copy, "OS/2")!.Value.Offset + 8), fsType);
        return copy;
    }
}

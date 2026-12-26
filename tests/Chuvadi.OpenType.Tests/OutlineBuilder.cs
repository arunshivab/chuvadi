using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Chuvadi.OpenType.Tests;

/// <summary>
/// Builds test fonts for the outline reader from the spec encodings: TrueType simple and composite glyphs ('glyf'
/// chapter), CFF tables (TN 5176: INDEX, DICT, charset, FDArray, FDSelect) and CFF2 tables (the CFF2 chapter:
/// header, Card32 INDEX, variation store).
/// </summary>
internal static class OutlineBuilder
{
    internal const int ArgsAreWords = 0x0001;
    internal const int ArgsAreXyValues = 0x0002;
    internal const int WeHaveAScale = 0x0008;
    internal const int MoreComponents = 0x0020;
    internal const int WeHaveAnXAndYScale = 0x0040;
    internal const int WeHaveATwoByTwo = 0x0080;
    internal const int ScaledComponentOffset = 0x0800;
    internal const int UnscaledComponentOffset = 0x1000;

    // ---- TrueType ----

    /// <summary>A simple glyph: each point's flags carry only the on-curve bit; coordinates are int16 deltas.</summary>
    internal static byte[] Simple(params (int X, int Y, bool On)[][] contours)
    {
        (int X, int Y, bool On)[] all = contours.SelectMany(c => c).ToArray();
        List<byte> b = new List<byte>();
        FontBuilder.P16(b, contours.Length);
        FontBuilder.P16(b, all.Length == 0 ? 0 : all.Min(p => p.X));
        FontBuilder.P16(b, all.Length == 0 ? 0 : all.Min(p => p.Y));
        FontBuilder.P16(b, all.Length == 0 ? 0 : all.Max(p => p.X));
        FontBuilder.P16(b, all.Length == 0 ? 0 : all.Max(p => p.Y));
        int end = -1;
        foreach ((int, int, bool)[] c in contours)
        {
            end += c.Length;
            FontBuilder.P16(b, end);
        }

        FontBuilder.P16(b, 0); // no instructions
        foreach ((int _, int _, bool on) in all)
        {
            b.Add(on ? (byte)1 : (byte)0);
        }

        int prev = 0;
        foreach ((int x, int _, bool _) in all)
        {
            FontBuilder.P16(b, x - prev);
            prev = x;
        }

        prev = 0;
        foreach ((int _, int y, bool _) in all)
        {
            FontBuilder.P16(b, y - prev);
            prev = y;
        }

        return b.ToArray();
    }

    /// <summary>A square contour (on-curve corners) from (x0, y0) to (x1, y1).</summary>
    internal static (int, int, bool)[] Square(int x0, int y0, int x1, int y1) =>
        new[] { (x0, y0, true), (x1, y0, true), (x1, y1, true), (x0, y1, true) };

    internal readonly record struct Component(int Flags, int Glyph, int Arg1, int Arg2, params double[] Scale);

    /// <summary>A composite glyph; MORE_COMPONENTS is set on every record but the last.</summary>
    internal static byte[] Composite(params Component[] components)
    {
        List<byte> b = new List<byte>();
        FontBuilder.P16(b, -1);
        FontBuilder.P16(b, 0);
        FontBuilder.P16(b, 0);
        FontBuilder.P16(b, 0);
        FontBuilder.P16(b, 0);
        for (int i = 0; i < components.Length; i++)
        {
            Component c = components[i];
            int flags = c.Flags | (i < components.Length - 1 ? MoreComponents : 0);
            if (c.Scale.Length == 1)
            {
                flags |= WeHaveAScale;
            }
            else if (c.Scale.Length == 2)
            {
                flags |= WeHaveAnXAndYScale;
            }
            else if (c.Scale.Length == 4)
            {
                flags |= WeHaveATwoByTwo;
            }

            FontBuilder.P16(b, flags);
            FontBuilder.P16(b, c.Glyph);
            if ((flags & ArgsAreWords) != 0)
            {
                FontBuilder.P16(b, c.Arg1);
                FontBuilder.P16(b, c.Arg2);
            }
            else
            {
                b.Add(unchecked((byte)c.Arg1));
                b.Add(unchecked((byte)c.Arg2));
            }

            foreach (double s in c.Scale)
            {
                FontBuilder.P16(b, (int)Math.Round(s * 16384));
            }
        }

        return b.ToArray();
    }

    /// <summary>A TrueType font with the given glyph data (empty array = no outline), loca format 1.</summary>
    internal static OpenTypeFont TrueType(params byte[][] glyphs)
    {
        List<byte> glyf = new List<byte>();
        List<byte> loca = new List<byte>();
        foreach (byte[] g in glyphs)
        {
            FontBuilder.P32(loca, (uint)glyf.Count);
            glyf.AddRange(g);
            while (glyf.Count % 4 != 0)
            {
                glyf.Add(0);
            }
        }

        FontBuilder.P32(loca, (uint)glyf.Count);
        FontBuilder b = FontBuilder.Basic(glyphs.Length, indexToLocFormat: 1).Table("glyf", glyf.ToArray()).Table("loca", loca.ToArray());
        return OpenTypeFont.Load(b.Build());
    }

    // ---- Charstrings ----

    /// <summary>A Type 2 operand: v + 139 for -107..107, else the 28 (int16) form.</summary>
    internal static IEnumerable<byte> N(int v) =>
        v >= -107 && v <= 107 ? new[] { (byte)(v + 139) } : new byte[] { 28, (byte)(v >> 8), (byte)v };

    /// <summary>A charstring from ints (operands) and bytes (operators).</summary>
    internal static byte[] Cs(params object[] parts) =>
        parts.SelectMany(p => p is int i ? N(i) : p is byte[] bytes ? (IEnumerable<byte>)bytes : new[] { (byte)p }).ToArray();

    // ---- CFF ----

    internal sealed class Cff1Spec
    {
        internal byte[][] CharStrings { get; init; } = Array.Empty<byte[]>();
        internal byte[][] LocalSubrs { get; init; } = Array.Empty<byte[]>();
        internal byte[][] GlobalSubrs { get; init; } = Array.Empty<byte[]>();
        internal byte[]? Charset { get; init; }
        internal double[]? FontMatrix { get; init; }
        internal int CharStringType { get; init; } = 2;

        // CID-keyed: an FDSelect (format byte included) and one entry per Font DICT.
        internal byte[]? FdSelect { get; init; }
        internal double[]?[] FdMatrices { get; init; } = Array.Empty<double[]?>();
        internal byte[][][] FdSubrs { get; init; } = Array.Empty<byte[][]>();
    }

    internal static byte[] Cff1(Cff1Spec spec)
    {
        int[] offsets = new int[16];
        byte[] once = AssembleCff1(spec, offsets);
        byte[] twice = AssembleCff1(spec, offsets);
        return twice.Length == once.Length ? twice : throw new InvalidOperationException("CFF layout did not settle.");
    }

    // offsets: [0] CharStrings, [1] charset, [2] Private, [3] FDArray, [4] FDSelect, [5..] FD privates.
    private static byte[] AssembleCff1(Cff1Spec spec, int[] offsets)
    {
        bool cid = spec.FdSelect is not null;
        List<byte> top = new List<byte>();
        if (cid)
        {
            top.AddRange(DictInt(391));
            top.AddRange(DictInt(392));
            top.AddRange(DictInt(0));
            top.AddRange(new byte[] { 12, 30 });
        }

        top.AddRange(DictInt(offsets[0]));
        top.Add(17);
        byte[] priv = spec.LocalSubrs.Length > 0 ? DictInt(6).Concat(new byte[] { 19 }).ToArray() : Array.Empty<byte>();
        if (!cid)
        {
            top.AddRange(DictInt(priv.Length));
            top.AddRange(DictInt(offsets[2]));
            top.Add(18);
        }

        if (spec.Charset is not null)
        {
            top.AddRange(DictInt(offsets[1]));
            top.Add(15);
        }

        if (spec.FontMatrix is not null)
        {
            top.AddRange(Matrix(spec.FontMatrix));
        }

        if (spec.CharStringType != 2)
        {
            top.AddRange(DictInt(spec.CharStringType));
            top.AddRange(new byte[] { 12, 6 });
        }

        if (cid)
        {
            top.AddRange(DictInt(offsets[3]));
            top.AddRange(new byte[] { 12, 36 });
            top.AddRange(DictInt(offsets[4]));
            top.AddRange(new byte[] { 12, 37 });
        }

        List<byte> cff = new List<byte> { 1, 0, 4, 4 };
        cff.AddRange(Index(new[] { (byte)'T' }));
        cff.AddRange(Index(top.ToArray()));
        cff.AddRange(Index());
        cff.AddRange(Index(spec.GlobalSubrs));
        offsets[0] = cff.Count;
        cff.AddRange(Index(spec.CharStrings));
        if (spec.Charset is not null)
        {
            offsets[1] = cff.Count;
            cff.AddRange(spec.Charset);
        }

        if (!cid)
        {
            offsets[2] = cff.Count;
            cff.AddRange(priv);
            cff.AddRange(Index(spec.LocalSubrs));
        }
        else
        {
            byte[][] fds = new byte[spec.FdMatrices.Length][];
            for (int i = 0; i < fds.Length; i++)
            {
                byte[] fdPriv = spec.FdSubrs[i].Length > 0 ? DictInt(6).Concat(new byte[] { 19 }).ToArray() : Array.Empty<byte>();
                List<byte> fd = new List<byte>();
                fd.AddRange(DictInt(fdPriv.Length));
                fd.AddRange(DictInt(offsets[5 + i]));
                fd.Add(18);
                if (spec.FdMatrices[i] is double[] m)
                {
                    fd.AddRange(Matrix(m));
                }

                fds[i] = fd.ToArray();
            }

            offsets[3] = cff.Count;
            cff.AddRange(Index(fds));
            offsets[4] = cff.Count;
            cff.AddRange(spec.FdSelect!);
            for (int i = 0; i < fds.Length; i++)
            {
                offsets[5 + i] = cff.Count;
                if (spec.FdSubrs[i].Length > 0)
                {
                    cff.AddRange(DictInt(6).Concat(new byte[] { 19 }));
                    cff.AddRange(Index(spec.FdSubrs[i]));
                }
            }
        }

        return cff.ToArray();
    }

    internal static OpenTypeFont CffFont(byte[] cff, int glyphs, int unitsPerEm = 1000)
    {
        FontBuilder b = FontBuilder.Basic(glyphs, unitsPerEm).Table("CFF ", cff);
        b.SfntVersion = 0x4F54544Fu;
        return OpenTypeFont.Load(b.Build());
    }

    // ---- CFF2 ----

    internal sealed class Cff2Spec
    {
        internal byte[][] CharStrings { get; init; } = Array.Empty<byte[]>();
        internal byte[][] GlobalSubrs { get; init; } = Array.Empty<byte[]>();
        internal byte[][] LocalSubrs { get; init; } = Array.Empty<byte[]>();

        /// <summary>The region count of each ItemVariationData; empty for no variation store.</summary>
        internal int[] RegionCounts { get; init; } = Array.Empty<int>();

        /// <summary>vsindex in the Private DICT, or null for none.</summary>
        internal int? PrivateVsIndex { get; init; }

        internal double[]? FontMatrix { get; init; }
    }

    internal static byte[] Cff2(Cff2Spec spec)
    {
        int[] offsets = new int[8];
        byte[] once = AssembleCff2(spec, offsets);
        byte[] twice = AssembleCff2(spec, offsets);
        return twice.Length == once.Length ? twice : throw new InvalidOperationException("CFF2 layout did not settle.");
    }

    // offsets: [0] CharStrings, [1] FDArray, [2] vstore, [3] Private.
    private static byte[] AssembleCff2(Cff2Spec spec, int[] offsets)
    {
        List<byte> top = new List<byte>();
        top.AddRange(DictInt(offsets[0]));
        top.Add(17);
        top.AddRange(DictInt(offsets[1]));
        top.AddRange(new byte[] { 12, 36 });
        if (spec.RegionCounts.Length > 0)
        {
            top.AddRange(DictInt(offsets[2]));
            top.Add(24);
        }

        if (spec.FontMatrix is not null)
        {
            top.AddRange(Matrix(spec.FontMatrix));
        }

        List<byte> cff = new List<byte> { 2, 0, 5, (byte)(top.Count >> 8), (byte)top.Count };
        cff.AddRange(top);
        cff.AddRange(Index2(spec.GlobalSubrs));
        if (spec.RegionCounts.Length > 0)
        {
            offsets[2] = cff.Count;
            byte[] store = VariationStore(spec.RegionCounts);
            FontBuilder.P16(cff, store.Length);
            cff.AddRange(store);
        }

        offsets[0] = cff.Count;
        cff.AddRange(Index2(spec.CharStrings));

        List<byte> priv = new List<byte>();
        if (spec.PrivateVsIndex is int vs)
        {
            priv.AddRange(DictInt(vs));
            priv.Add(22);
        }

        if (spec.LocalSubrs.Length > 0)
        {
            priv.AddRange(DictInt(priv.Count + 6));
            priv.Add(19);
        }

        byte[] fd = DictInt(priv.Count).Concat(DictInt(offsets[3])).Concat(new byte[] { 18 }).ToArray();
        offsets[1] = cff.Count;
        cff.AddRange(Index2(fd));
        offsets[3] = cff.Count;
        cff.AddRange(priv);
        if (spec.LocalSubrs.Length > 0)
        {
            cff.AddRange(Index2(spec.LocalSubrs));
        }

        return cff.ToArray();
    }

    /// <summary>An ItemVariationStore (format 1) with one axis and, per ItemVariationData, the given region count.</summary>
    private static byte[] VariationStore(int[] regionCounts)
    {
        int regions = regionCounts.Max();
        List<byte> regionList = new List<byte>();
        FontBuilder.P16(regionList, 1); // axisCount
        FontBuilder.P16(regionList, regions);
        for (int r = 0; r < regions; r++)
        {
            FontBuilder.P16(regionList, 0);
            FontBuilder.P16(regionList, 16384);
            FontBuilder.P16(regionList, 16384);
        }

        List<byte[]> datas = regionCounts.Select(k =>
        {
            List<byte> d = new List<byte>();
            FontBuilder.P16(d, 0); // itemCount
            FontBuilder.P16(d, 0); // wordDeltaCount
            FontBuilder.P16(d, k);
            for (int r = 0; r < k; r++)
            {
                FontBuilder.P16(d, r);
            }

            return d.ToArray();
        }).ToList();

        int header = 8 + (4 * datas.Count);
        List<byte> s = new List<byte>();
        FontBuilder.P16(s, 1);
        FontBuilder.P32(s, (uint)header);
        FontBuilder.P16(s, datas.Count);
        int at = header + regionList.Count;
        foreach (byte[] d in datas)
        {
            FontBuilder.P32(s, (uint)at);
            at += d.Length;
        }

        s.AddRange(regionList);
        foreach (byte[] d in datas)
        {
            s.AddRange(d);
        }

        return s.ToArray();
    }

    internal static OpenTypeFont Cff2Font(byte[] cff2, int glyphs, int unitsPerEm = 1000)
    {
        FontBuilder b = FontBuilder.Basic(glyphs, unitsPerEm).Table("CFF2", cff2);
        b.SfntVersion = 0x4F54544Fu;
        return OpenTypeFont.Load(b.Build());
    }

    // ---- CFF building blocks ----

    internal static byte[] Index(params byte[][] items) => IndexCore(items, 2);

    internal static byte[] Index2(params byte[][] items) => IndexCore(items, 4);

    private static byte[] IndexCore(byte[][] items, int countSize)
    {
        List<byte> b = new List<byte>();
        if (countSize == 2)
        {
            FontBuilder.P16(b, items.Length);
        }
        else
        {
            FontBuilder.P32(b, (uint)items.Length);
        }

        if (items.Length == 0)
        {
            return b.ToArray();
        }

        b.Add(4);
        uint off = 1;
        FontBuilder.P32(b, off);
        foreach (byte[] it in items)
        {
            off += (uint)it.Length;
            FontBuilder.P32(b, off);
        }

        foreach (byte[] it in items)
        {
            b.AddRange(it);
        }

        return b.ToArray();
    }

    internal static byte[] DictInt(int v) => new byte[] { 29, (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };

    /// <summary>A FontMatrix entry: six reals, then operator 12 7.</summary>
    private static byte[] Matrix(double[] m) => m.SelectMany(Real).Concat(new byte[] { 12, 7 }).ToArray();

    /// <summary>A DICT real (operator 30): nibbles for digits, '.', 'E', 'E-' and '-', ended by 0xF.</summary>
    internal static byte[] Real(double v)
    {
        string s = v.ToString("R", CultureInfo.InvariantCulture).Replace("E+", "E", StringComparison.Ordinal);
        List<int> nibbles = new List<int>();
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            if (ch >= '0' && ch <= '9')
            {
                nibbles.Add(ch - '0');
            }
            else if (ch == '.')
            {
                nibbles.Add(0xA);
            }
            else if (ch == '-')
            {
                nibbles.Add(0xE);
            }
            else if (ch == 'E')
            {
                if (i + 1 < s.Length && s[i + 1] == '-')
                {
                    nibbles.Add(0xC);
                    i++;
                }
                else
                {
                    nibbles.Add(0xB);
                }
            }
        }

        nibbles.Add(0xF);
        if (nibbles.Count % 2 == 1)
        {
            nibbles.Add(0xF);
        }

        List<byte> b = new List<byte> { 30 };
        for (int i = 0; i < nibbles.Count; i += 2)
        {
            b.Add((byte)((nibbles[i] << 4) | nibbles[i + 1]));
        }

        return b.ToArray();
    }
}

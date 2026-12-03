using System;
using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>A PLC (MS-DOC 2.2.2): n+1 CPs, then n data elements of a fixed size.</summary>
internal sealed class Plc
{
    public readonly int[] Cps;
    public readonly byte[] Data;
    public readonly int ElementSize;
    public int Count => Cps.Length - 1;

    private Plc(int[] cps, byte[] data, int size) { Cps = cps; Data = data; ElementSize = size; }

    public static Plc? Read(ReadOnlySpan<byte> table, (uint Fc, uint Lcb) at, int elementSize, string what)
    {
        if (at.Lcb == 0) return null;
        var b = Le.Slice(table, at.Fc, at.Lcb, what);
        if (b.Length < 4 || (b.Length - 4) % (4 + elementSize) != 0) throw new DocFormatException(what + " has a bad size.");
        int n = (b.Length - 4) / (4 + elementSize);
        var cps = new int[n + 1];
        for (int i = 0; i <= n; i++) cps[i] = Le.I32(b, i * 4, what);
        return new Plc(cps, b.Slice((n + 1) * 4).ToArray(), elementSize);
    }

    public ReadOnlySpan<byte> Element(int i) => Data.AsSpan(i * ElementSize, ElementSize);
}

/// <summary>A string table (STTB, MS-DOC 2.2.4): UTF-16 strings (extended) with optional extra data per string.</summary>
internal static class Sttb
{
    public static List<(string Text, byte[] Extra)> Read(ReadOnlySpan<byte> table, (uint Fc, uint Lcb) at, string what)
    {
        var list = new List<(string, byte[])>();
        if (at.Lcb == 0) return list;
        var b = Le.Slice(table, at.Fc, at.Lcb, what);
        int pos = 0;
        bool extended = Le.U16(b, 0, what) == 0xFFFF;
        if (extended) pos = 2;
        int count = Le.U16(b, pos, what);
        int cbExtra = Le.U16(b, pos + 2, what);
        pos += 4;
        for (int i = 0; i < count && pos < b.Length; i++)
        {
            int cch;
            if (extended) { cch = Le.U16(b, pos, what); pos += 2; }
            else { cch = b[pos]; pos += 1; }
            int bytes = extended ? cch * 2 : cch;
            if (pos + bytes + cbExtra > b.Length) break;
            var sb = new StringBuilder(cch);
            if (extended) for (int k = 0; k < cch; k++) sb.Append((char)(b[pos + 2 * k] | (b[pos + 2 * k + 1] << 8)));
            else for (int k = 0; k < cch; k++) sb.Append((char)b[pos + k]);
            pos += bytes;
            list.Add((sb.ToString(), b.Slice(pos, cbExtra).ToArray()));
            pos += cbExtra;
        }
        return list;
    }
}

/// <summary>The list tables (PlfLst, PlfLfo, MS-DOC 2.9.195, 2.9.193): list definitions and their per-document overrides.</summary>
internal sealed class ListTables
{
    public sealed class Lvl
    {
        public int Start, Nfc, Jc, Follow;
        public bool Legal, NoRestart, Tentative;
        public int RestartLimit;
        public string Text = "";
        public byte[] Papx = Array.Empty<byte>(), Chpx = Array.Empty<byte>();
    }

    public sealed class Lst
    {
        public int Lsid;
        public bool Simple;
        public readonly List<Lvl> Levels = new();
        public int[] StyleIstds = new int[9];
    }

    public sealed class Lfo
    {
        public int Lsid;
        public readonly List<(int Level, int? StartAt, Lvl? Format)> Overrides = new();
    }

    public readonly Dictionary<int, Lst> Lists = new();
    public readonly List<Lfo> Overrides = new();

    public static ListTables Read(ReadOnlySpan<byte> table, (uint Fc, uint Lcb) lst, (uint Fc, uint Lcb) lfo)
    {
        var t = new ListTables();
        if (lst.Lcb > 0)
        {
            // The LVLs follow the PlfLst in the table stream (past lcb): read from fc to the end of the stream.
            var b = table.Slice((int)Math.Min(lst.Fc, (uint)table.Length));
            int c = Le.I16(b, 0, "PlfLst");
            if (c < 0) throw new DocFormatException("PlfLst has a negative count.");
            int pos = 2;
            var lsts = new List<Lst>();
            for (int i = 0; i < c; i++)
            {
                var s = Le.Slice(b, pos, 28, "LSTF");
                var l = new Lst { Lsid = Le.I32(s, 0, "LSTF"), Simple = (s[26] & 1) != 0 };
                for (int k = 0; k < 9; k++) l.StyleIstds[k] = Le.U16(s, 8 + k * 2, "LSTF");
                lsts.Add(l);
                pos += 28;
            }
            foreach (var l in lsts)
            {
                int levels = l.Simple ? 1 : 9;
                for (int k = 0; k < levels; k++) l.Levels.Add(ReadLvl(b, ref pos));
                t.Lists.TryAdd(l.Lsid, l);
            }
        }
        if (lfo.Lcb > 0)
        {
            var b = table.Slice((int)Math.Min(lfo.Fc, (uint)table.Length));
            int n = Le.I32(b, 0, "PlfLfo");
            if (n < 0 || n > 0x7FFF) throw new DocFormatException("PlfLfo has a bad count.");
            int pos = 4;
            var counts = new List<int>();
            for (int i = 0; i < n; i++)
            {
                var s = Le.Slice(b, pos, 16, "LFO");
                t.Overrides.Add(new Lfo { Lsid = Le.I32(s, 0, "LFO") });
                counts.Add(s[12]);
                pos += 16;
            }
            for (int i = 0; i < n; i++)
            {
                if (pos + 4 > b.Length) break;
                pos += 4; // LFOData.cp
                for (int k = 0; k < counts[i]; k++)
                {
                    int start = Le.I32(b, pos, "LFOLVL");
                    uint flags = Le.U32(b, pos + 4, "LFOLVL");
                    pos += 8;
                    int ilvl = (int)(flags & 0xF);
                    bool fStart = (flags & 0x10) != 0, fFormat = (flags & 0x20) != 0;
                    Lvl? fmt = fFormat ? ReadLvl(b, ref pos) : null;
                    t.Overrides[i].Overrides.Add((ilvl, fStart ? start : null, fmt));
                }
            }
        }
        return t;
    }

    private static Lvl ReadLvl(ReadOnlySpan<byte> b, ref int pos)
    {
        var f = Le.Slice(b, pos, 28, "LVLF");
        var l = new Lvl
        {
            Start = Le.I32(f, 0, "LVLF"),
            Nfc = f[4],
            Jc = f[5] & 3,
            Legal = (f[5] & 4) != 0,
            NoRestart = (f[5] & 8) != 0,
            Tentative = (f[5] & 0x80) != 0,
            Follow = f[15],
            RestartLimit = f[26],
        };
        int cbChpx = f[24], cbPapx = f[25];
        pos += 28;
        l.Papx = Le.Slice(b, pos, cbPapx, "LVL grpprlPapx").ToArray();
        pos += cbPapx;
        l.Chpx = Le.Slice(b, pos, cbChpx, "LVL grpprlChpx").ToArray();
        pos += cbChpx;
        int cch = Le.U16(b, pos, "LVL xst");
        pos += 2;
        var x = Le.Slice(b, pos, cch * 2, "LVL xst");
        var sb = new StringBuilder(cch);
        for (int i = 0; i < cch; i++) sb.Append((char)(x[2 * i] | (x[2 * i + 1] << 8)));
        l.Text = sb.ToString();
        pos += cch * 2;
        return l;
    }
}

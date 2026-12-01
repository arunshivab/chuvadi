using System;
using System.Collections.Generic;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>A range of stream offsets with the property bytes that apply to it (from a CHPX or PAPX FKP).</summary>
internal readonly record struct FcRun(long Fc, long FcEnd, byte[] Grpprl, int Offset, int Length, ushort Istd);

/// <summary>
/// The character and paragraph property bins (PlcBteChpx, PlcBtePapx) and their 512-byte FKP pages in the WordDocument
/// stream (MS-DOC 2.9.21, 2.9.23, 2.9.240): properties by stream offset, sorted.
/// </summary>
internal sealed class PropertyBin
{
    private readonly List<FcRun> _runs = new();
    public IReadOnlyList<FcRun> Runs => _runs;

    public static PropertyBin Read(ReadOnlySpan<byte> table, byte[] word, uint fc, uint lcb, bool paragraphs)
    {
        var bin = new PropertyBin();
        if (lcb == 0) return bin;
        var plc = Le.Slice(table, fc, lcb, paragraphs ? "PlcBtePapx" : "PlcBteChpx");
        if (plc.Length < 4 || (plc.Length - 4) % 8 != 0) throw new DocFormatException("A property bin table has a bad size.");
        int n = (plc.Length - 4) / 8;
        var seen = new HashSet<uint>();
        for (int i = 0; i < n; i++)
        {
            uint pn = Le.U32(plc, (n + 1) * 4 + i * 4, "PnFkp") & 0x3FFFFF;
            if (!seen.Add(pn)) continue; // the same page twice is read once
            long page = (long)pn * 512;
            Le.Check(word, page, 512, "An FKP page");
            if (paragraphs) bin.ReadPapxPage(word, (int)page);
            else bin.ReadChpxPage(word, (int)page);
        }
        bin._runs.Sort((a, b) => a.Fc.CompareTo(b.Fc));
        return bin;
    }

    private void ReadChpxPage(byte[] w, int page)
    {
        int crun = w[page + 511];
        if (crun < 1 || crun > 101 || (crun + 1) * 4 + crun > 511) throw new DocFormatException("A CHPX FKP has a bad run count.");
        for (int i = 0; i < crun; i++)
        {
            long fc = BitConverter.ToUInt32(w, page + i * 4);
            long fcEnd = BitConverter.ToUInt32(w, page + (i + 1) * 4);
            int b = w[page + (crun + 1) * 4 + i];
            if (fcEnd < fc) continue;
            if (b == 0) { _runs.Add(new FcRun(fc, fcEnd, Array.Empty<byte>(), 0, 0, 0)); continue; }
            int at = page + b * 2;
            if (b * 2 >= 511) throw new DocFormatException("A CHPX lies outside its FKP.");
            int cb = w[at];
            if (b * 2 + 1 + cb > 511) throw new DocFormatException("A CHPX runs past its FKP.");
            _runs.Add(new FcRun(fc, fcEnd, w, at + 1, cb, 0));
        }
    }

    private void ReadPapxPage(byte[] w, int page)
    {
        int cpara = w[page + 511];
        if (cpara < 1 || cpara > 29 || (cpara + 1) * 4 + cpara * 13 > 511) throw new DocFormatException("A PAPX FKP has a bad paragraph count.");
        for (int i = 0; i < cpara; i++)
        {
            long fc = BitConverter.ToUInt32(w, page + i * 4);
            long fcEnd = BitConverter.ToUInt32(w, page + (i + 1) * 4);
            int bx = page + (cpara + 1) * 4 + i * 13;
            int b = w[bx];
            if (fcEnd < fc) continue;
            if (b == 0) { _runs.Add(new FcRun(fc, fcEnd, Array.Empty<byte>(), 0, 0, 0)); continue; }
            int at = b * 2;
            if (at >= 511) throw new DocFormatException("A PAPX lies outside its FKP.");
            int cb = w[page + at];
            int start, size;
            if (cb == 0)
            {
                if (at + 1 >= 511) throw new DocFormatException("A PAPX runs past its FKP.");
                size = 2 * w[page + at + 1];
                start = at + 2;
            }
            else
            {
                size = 2 * cb - 1;
                start = at + 1;
            }
            if (size < 2 || start + size > 511) throw new DocFormatException("A PAPX runs past its FKP.");
            ushort istd = (ushort)(w[page + start] | (w[page + start + 1] << 8));
            _runs.Add(new FcRun(fc, fcEnd, w, page + start + 2, size - 2, istd));
        }
    }

    /// <summary>The run that holds <paramref name="fc"/>, or null.</summary>
    public FcRun? At(long fc)
    {
        int lo = 0, hi = _runs.Count - 1, found = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (_runs[mid].Fc <= fc) { found = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        if (found < 0) return null;
        var r = _runs[found];
        return fc < r.FcEnd ? r : null;
    }

    /// <summary>The index of the first run starting after <paramref name="fc"/> (for walking change points).</summary>
    public long NextChange(long fc)
    {
        var r = At(fc);
        return r?.FcEnd ?? long.MaxValue;
    }
}

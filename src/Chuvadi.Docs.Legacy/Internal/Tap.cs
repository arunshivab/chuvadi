using System;
using System.Collections.Generic;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>Table-row properties (TAP, MS-DOC 2.6.3) from a row-end paragraph's table sprms.</summary>
internal sealed class Tap
{
    public sealed class Tc
    {
        public bool FirstMerged, Merged, VertMerge, VertRestart;
        public int VertAlign;
        public Brc? Top, Left, Bottom, Right;
        public uint? Shade;
    }

    public int[] Centers = Array.Empty<int>();
    public readonly List<Tc> Cells = new();
    public int? Jc, DxaLeft, DyaRowHeight;
    public bool Header, CantSplit;
    public int? WidthFts, Width;
    public Brc? TTop, TLeft, TBottom, TRight, TInsideH, TInsideV;

    public static Tap From(List<Prl> sprms)
    {
        var t = new Tap();
        foreach (var p in sprms)
        {
            var o = p.Operand;
            switch (p.Sprm)
            {
                case Sprms.TDefTable:
                    {
                        if (o.Length < 1) break;
                        int n = o[0];
                        if (o.Length < 1 + (n + 1) * 2) break;
                        t.Centers = new int[n + 1];
                        for (int i = 0; i <= n; i++) t.Centers[i] = (short)(o[1 + i * 2] | (o[2 + i * 2] << 8));
                        t.Cells.Clear();
                        int tcAt = 1 + (n + 1) * 2;
                        for (int i = 0; i < n; i++)
                        {
                            var tc = new Tc();
                            int at = tcAt + i * 20;
                            if (at + 20 <= o.Length)
                            {
                                int f = o[at] | (o[at + 1] << 8);
                                tc.FirstMerged = (f & 0x0001) != 0;
                                tc.Merged = (f & 0x0002) != 0;
                                tc.VertMerge = (f & 0x0020) != 0;
                                tc.VertRestart = (f & 0x0040) != 0;
                                tc.VertAlign = (f >> 7) & 3;
                                tc.Top = Brc.From80(o.Slice(at + 4, 4));
                                tc.Left = Brc.From80(o.Slice(at + 8, 4));
                                tc.Bottom = Brc.From80(o.Slice(at + 12, 4));
                                tc.Right = Brc.From80(o.Slice(at + 16, 4));
                            }
                            t.Cells.Add(tc);
                        }
                    }
                    break;
                case 0x5400: case 0x548A: t.Jc = p.U; break;
                case 0x9601: t.DxaLeft = p.S; break;
                case 0x9407: t.DyaRowHeight = p.S; break;
                case 0x3404: t.Header = p.B != 0; break;
                case 0x3403: case 0x3466: t.CantSplit = p.B != 0; break;
                case 0xF614: if (o.Length >= 3) { t.WidthFts = o[0]; t.Width = (short)(o[1] | (o[2] << 8)); } break;
                case 0xD62B: // sprmTVertMerge: itc, vertMerge
                    if (o.Length >= 2 && o[0] < t.Cells.Count) { t.Cells[o[0]].VertMerge = o[1] != 0; t.Cells[o[0]].VertRestart = o[1] == 3; }
                    break;
                case 0xD62C: // sprmTVertAlign: itcFirst, itcLim, vertAlign
                    if (o.Length >= 3) for (int i = o[0]; i < Math.Min((int)o[1], t.Cells.Count); i++) t.Cells[i].VertAlign = o[2];
                    break;
                case 0xD612: case 0xD616: case 0xD60C: // sprmTDefTableShd, …2nd, …3rd: SHD per cell (cells 0–21, 22–43, 44–62)
                    {
                        int first = p.Sprm == 0xD612 ? 0 : p.Sprm == 0xD616 ? 22 : 44;
                        for (int i = 0; i * 10 + 10 <= o.Length; i++)
                        {
                            if (first + i >= t.Cells.Count) break;
                            uint back = (uint)(o[i * 10 + 4] | (o[i * 10 + 5] << 8) | (o[i * 10 + 6] << 16) | (o[i * 10 + 7] << 24));
                            int pat = o[i * 10 + 8] | (o[i * 10 + 9] << 8);
                            if (pat == 0 && (back >> 24) != 0xFF) t.Cells[first + i].Shade = back;
                        }
                    }
                    break;
                case 0xD609: // sprmTDefTableShd80: SHD80 per cell
                    for (int i = 0; i * 2 + 2 <= o.Length && i < t.Cells.Count; i++)
                    {
                        int v = o[i * 2] | (o[i * 2 + 1] << 8), back = (v >> 5) & 0x1F, pat = (v >> 10) & 0x3F;
                        if (pat == 0 && back > 0 && back < Word.Ico.Length) t.Cells[i].Shade = Word.IcoToCv(back);
                    }
                    break;
                case 0xD605: // sprmTTableBorders80: top, left, bottom, right, insideH, insideV (Brc80)
                    if (o.Length >= 24)
                    {
                        t.TTop = Brc.From80(o.Slice(0, 4)); t.TLeft = Brc.From80(o.Slice(4, 4)); t.TBottom = Brc.From80(o.Slice(8, 4));
                        t.TRight = Brc.From80(o.Slice(12, 4)); t.TInsideH = Brc.From80(o.Slice(16, 4)); t.TInsideV = Brc.From80(o.Slice(20, 4));
                    }
                    break;
                case 0xD613: // sprmTTableBorders: the same, Brc (8 bytes each)
                    if (o.Length >= 48)
                    {
                        t.TTop = Brc.From(o.Slice(0, 8)); t.TLeft = Brc.From(o.Slice(8, 8)); t.TBottom = Brc.From(o.Slice(16, 8));
                        t.TRight = Brc.From(o.Slice(24, 8)); t.TInsideH = Brc.From(o.Slice(32, 8)); t.TInsideV = Brc.From(o.Slice(40, 8));
                    }
                    break;
                case 0xD620: case 0xD62F: // sprmTSetBrc80 / sprmTSetBrc: itcFirst, itcLim, bordersToChange, brc
                    {
                        bool wide = p.Sprm == 0xD62F;
                        int need = 3 + (wide ? 8 : 4);
                        if (o.Length < need) break;
                        var brc = wide ? Brc.From(o.Slice(3, 8)) : Brc.From80(o.Slice(3, 4));
                        for (int i = o[0]; i < Math.Min((int)o[1], t.Cells.Count); i++)
                        {
                            var c = t.Cells[i];
                            if ((o[2] & 1) != 0) c.Top = brc;
                            if ((o[2] & 2) != 0) c.Left = brc;
                            if ((o[2] & 4) != 0) c.Bottom = brc;
                            if ((o[2] & 8) != 0) c.Right = brc;
                        }
                    }
                    break;
            }
        }
        return t;
    }
}

using System;
using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>One style (STD, MS-DOC 2.9.271): built-in id, kind, base and next style, name, and its property deltas.</summary>
internal sealed class Std
{
    public int Istd, Sti, Stk, IstdBase, IstdNext;
    public string Name = "";
    public byte[] Papx = Array.Empty<byte>(); // grpprl (after the istd)
    public byte[] Chpx = Array.Empty<byte>();
    public string? DocsId;
}

/// <summary>The style sheet (STSH, MS-DOC 2.9.274) and the font table (SttbfFfn, 2.9.284).</summary>
internal sealed class StyleSheet
{
    public const int IstdNil = 0x0FFF;
    public readonly List<Std?> Styles = new();
    public readonly List<string> Fonts = new();
    public int FtcAsciDefault, FtcFEDefault, FtcOtherDefault;

    public Std? Get(int istd) => istd >= 0 && istd < Styles.Count ? Styles[istd] : null;

    public string? Font(int? ftc) => ftc is int i && i >= 0 && i < Fonts.Count && Fonts[i].Length > 0 ? Fonts[i] : null;

    public static StyleSheet Read(ReadOnlySpan<byte> table, (uint Fc, uint Lcb) stsh, (uint Fc, uint Lcb) ffn)
    {
        var s = new StyleSheet();
        s.ReadFonts(table, ffn);
        if (stsh.Lcb == 0) return s;
        var b = Le.Slice(table, stsh.Fc, stsh.Lcb, "STSH");
        int cbStshi = Le.U16(b, 0, "STSH");
        var stshi = Le.Slice(b, 2, cbStshi, "STSHI");
        int cstd = Le.U16(stshi, 0, "STSHI");
        int cbBase = Le.U16(stshi, 2, "STSHI");
        if (stshi.Length >= 18)
        {
            s.FtcAsciDefault = Le.U16(stshi, 12, "STSHI");
            s.FtcFEDefault = Le.U16(stshi, 14, "STSHI");
            s.FtcOtherDefault = Le.U16(stshi, 16, "STSHI");
        }
        if (cbBase < 10) throw new DocFormatException("The style sheet's STD base is too short.");
        int pos = 2 + cbStshi;
        for (int istd = 0; istd < cstd && pos + 2 <= b.Length; istd++)
        {
            int cbStd = Le.U16(b, pos, "STD");
            pos += 2;
            if (cbStd == 0) { s.Styles.Add(null); continue; }
            if (pos + cbStd > b.Length) break; // a style sheet cut short: the styles before it are kept, as Word does
            var std = Le.Slice(b, pos, cbStd, "STD");
            pos += cbStd;
            s.Styles.Add(ReadStd(std, istd, cbBase));
        }
        return s;
    }

    private static Std? ReadStd(ReadOnlySpan<byte> d, int istd, int cbBase)
    {
        if (d.Length < cbBase) return null;
        var st = new Std
        {
            Istd = istd,
            Sti = Le.U16(d, 0, "STD") & 0x0FFF,
            Stk = Le.U16(d, 2, "STD") & 0xF,
            IstdBase = Le.U16(d, 2, "STD") >> 4,
            IstdNext = Le.U16(d, 4, "STD") >> 4,
        };
        int cupx = Le.U16(d, 4, "STD") & 0xF;
        int pos = cbBase;
        // xstzName: a length-prefixed UTF-16 name with a terminating 0.
        if (pos + 2 > d.Length) return st;
        int cch = Le.U16(d, pos, "STD name");
        pos += 2;
        if (pos + cch * 2 > d.Length) return st;
        var sb = new StringBuilder(cch);
        for (int i = 0; i < cch; i++) sb.Append((char)(d[pos + 2 * i] | (d[pos + 2 * i + 1] << 8)));
        st.Name = sb.ToString();
        pos += cch * 2 + 2;
        // grLPUpxSw: cupx UPXs, each length-prefixed and padded to an even offset.
        for (int u = 0; u < cupx; u++)
        {
            if ((pos & 1) != 0) pos++;
            if (pos + 2 > d.Length) break;
            int cb = Le.U16(d, pos, "UPX");
            pos += 2;
            if (pos + cb > d.Length) break;
            var upx = d.Slice(pos, cb);
            pos += cb;
            if (st.Stk == 1) // paragraph style: UpxPapx (istd + grpprl), then UpxChpx
            {
                if (u == 0) st.Papx = upx.Length >= 2 ? upx[2..].ToArray() : Array.Empty<byte>();
                else if (u == 1) st.Chpx = upx.ToArray();
            }
            else if (st.Stk == 2) { if (u == 0) st.Chpx = upx.ToArray(); }
            else if (st.Stk == 3) // table style: Tapx, Papx, Chpx
            {
                if (u == 1) st.Papx = upx.Length >= 2 ? upx[2..].ToArray() : Array.Empty<byte>();
                else if (u == 2) st.Chpx = upx.ToArray();
            }
            else if (st.Stk == 4 && u == 0) st.Papx = upx.Length >= 2 ? upx[2..].ToArray() : Array.Empty<byte>();
        }
        return st;
    }

    private void ReadFonts(ReadOnlySpan<byte> table, (uint Fc, uint Lcb) ffn)
    {
        if (ffn.Lcb == 0) return;
        var b = Le.Slice(table, ffn.Fc, ffn.Lcb, "SttbfFfn");
        int count = Le.U16(b, 0, "SttbfFfn");
        int pos = 4;
        for (int i = 0; i < count && pos < b.Length; i++)
        {
            int cb = b[pos];
            pos++;
            if (pos + cb > b.Length) break;
            var f = b.Slice(pos, cb);
            pos += cb;
            // FFN: 39 bytes of metrics, then the null-terminated UTF-16 name.
            var sb = new StringBuilder();
            for (int k = 39; k + 1 < f.Length; k += 2)
            {
                char c = (char)(f[k] | (f[k + 1] << 8));
                if (c == '\0') break;
                if (c < ' ' || c is '\uFFFE' or '\uFFFF' || char.IsSurrogate(c)) continue; // damage: a name a document cannot hold
                sb.Append(c);
            }
            Fonts.Add(sb.ToString());
        }
    }
}

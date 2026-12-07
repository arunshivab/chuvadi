using System;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>Indexes of the FibRgFcLcb97 pairs this reader uses (MS-DOC 2.5.6; the order as Apache POI's FIBFieldHandler).</summary>
internal static class FcLcb
{
    public const int StshfOrig = 0, Stshf = 1, PlcffndRef = 2, PlcffndTxt = 3, PlcfandRef = 4, PlcfandTxt = 5, PlcfSed = 6,
        PlcfHdd = 11, PlcfBteChpx = 12, PlcfBtePapx = 13, SttbfFfn = 15, PlcfFldMom = 16, PlcfFldHdr = 17, PlcfFldFtn = 18,
        PlcfFldAtn = 19, SttbfBkmk = 21, PlcfBkf = 22, PlcfBkl = 23, Dop = 31, Clx = 33, GrpXstAtnOwners = 36, SttbfAtnBkmk = 37,
        PlcSpaMom = 40, PlcSpaHdr = 41, PlcfAtnBkf = 42, PlcfAtnBkl = 43, PlcfendRef = 46, PlcfendTxt = 47, PlcfFldEdn = 48,
        DggInfo = 50, SttbfRMark = 51, PlcftxbxTxt = 56, PlcfFldTxbx = 57, PlcfHdrtxbxTxt = 58, PlcfFldHdrTxbx = 59,
        PlfLst = 73, PlfLfo = 74, SttbfLstNames = 91;
}

/// <summary>The File Information Block at the start of the WordDocument stream (MS-DOC 2.5.1).</summary>
internal sealed class Fib
{
    public const ushort WordIdent = 0xA5EC;

    public ushort Ident;
    public ushort NFib;
    public bool IsTemplate, IsComplex, Encrypted, Obfuscated, WhichTable1, ExtChar;
    public uint LKey;
    public int CcpText, CcpFtn, CcpHdd, CcpMcr, CcpAtn, CcpEdn, CcpTxbx, CcpHdrTxbx;
    private uint[] _fc = Array.Empty<uint>(), _lcb = Array.Empty<uint>();

    public (uint Fc, uint Lcb) Get(int index) => index < _fc.Length ? (_fc[index], _lcb[index]) : (0u, 0u);

    /// <summary>Total characters of every story, with the final paragraph mark that follows the stories when there is more than the main text.</summary>
    public long TotalCp()
    {
        long sub = (long)CcpFtn + CcpHdd + CcpMcr + CcpAtn + CcpEdn + CcpTxbx + CcpHdrTxbx;
        return CcpText + sub + (sub > 0 ? 1 : 0);
    }

    public static Fib Read(ReadOnlySpan<byte> w)
    {
        if (w.Length < 34) throw new DocFormatException("The WordDocument stream is too short for a FIB.");
        var f = new Fib
        {
            Ident = Le.U16(w, 0, "FIB"),
            NFib = Le.U16(w, 2, "FIB"),
        };
        ushort flags = Le.U16(w, 10, "FIB");
        f.IsTemplate = (flags & 0x0001) != 0;
        f.IsComplex = (flags & 0x0004) != 0;
        f.Encrypted = (flags & 0x0100) != 0;
        f.WhichTable1 = (flags & 0x0200) != 0;
        f.ExtChar = (flags & 0x1000) != 0;
        f.Obfuscated = (flags & 0x8000) != 0;
        f.LKey = Le.U32(w, 14, "FIB");
        return f;
    }

    /// <summary>The rest of the FIB, after the base (which stays in clear text in an encrypted file).</summary>
    public void ReadRest(ReadOnlySpan<byte> w)
    {
        int pos = 32;
        int csw = Le.U16(w, pos, "FIB csw");
        pos += 2 + csw * 2;
        int cslw = Le.U16(w, pos, "FIB cslw");
        pos += 2;
        if (cslw < 11) throw new DocFormatException("The FIB's long-word block is too short.");
        int lw = pos;
        CcpText = Count(Le.I32(w, lw + 3 * 4, "FIB"), "ccpText");
        CcpFtn = Count(Le.I32(w, lw + 4 * 4, "FIB"), "ccpFtn");
        CcpHdd = Count(Le.I32(w, lw + 5 * 4, "FIB"), "ccpHdd");
        CcpMcr = Count(Le.I32(w, lw + 6 * 4, "FIB"), "ccpMcr");
        CcpAtn = Count(Le.I32(w, lw + 7 * 4, "FIB"), "ccpAtn");
        CcpEdn = Count(Le.I32(w, lw + 8 * 4, "FIB"), "ccpEdn");
        CcpTxbx = Count(Le.I32(w, lw + 9 * 4, "FIB"), "ccpTxbx");
        CcpHdrTxbx = Count(Le.I32(w, lw + 10 * 4, "FIB"), "ccpHdrTxbx");
        pos += cslw * 4;
        int cb = Le.U16(w, pos, "FIB cbRgFcLcb");
        pos += 2;
        Le.Check(w, pos, (long)cb * 8, "FIB fcLcb blob");
        _fc = new uint[cb];
        _lcb = new uint[cb];
        for (int i = 0; i < cb; i++)
        {
            _fc[i] = Le.U32(w, pos + i * 8, "FIB");
            _lcb[i] = Le.U32(w, pos + i * 8 + 4, "FIB");
        }
        pos += cb * 8;
        // FibRgCswNew: the real nFib of Word 2000 and later.
        if (pos + 4 <= w.Length)
        {
            int cswNew = Le.U16(w, pos, "FIB");
            if (cswNew >= 1) NFib = Math.Max(NFib, Le.U16(w, pos + 2, "FIB"));
        }
    }

    private static int Count(int v, string name)
    {
        if (v < 0) throw new DocFormatException("The FIB's " + name + " is negative.");
        return v;
    }
}

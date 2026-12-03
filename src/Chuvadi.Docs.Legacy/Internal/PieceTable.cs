using System;
using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>One piece: CPs [Cp, CpEnd) stored at byte Fc of the WordDocument stream, as 8-bit (cp1252) or UTF-16 text.</summary>
internal readonly record struct Piece(int Cp, int CpEnd, long Fc, bool Compressed, ushort Prm);

/// <summary>The piece table (Clx, MS-DOC 2.9.38): document text by character position, and the CP-to-FC map.</summary>
internal sealed class PieceTable
{
    public readonly List<Piece> Pieces = new();
    public readonly List<byte[]> PrcGrpprls = new();
    private readonly char[] _text;

    public int Length => _text.Length;
    public ReadOnlySpan<char> Text => _text;

    private PieceTable(char[] text) { _text = text; }

    /// <summary>Reads the Clx from the table stream and the text from the WordDocument stream.</summary>
    public static PieceTable Read(ReadOnlySpan<byte> table, ReadOnlySpan<byte> word, uint fcClx, uint lcbClx, long totalCp, int? maxPieces, long? maxChars)
    {
        var clx = Le.Slice(table, fcClx, lcbClx, "Clx");
        int pos = 0;
        var grpprls = new List<byte[]>();
        while (pos < clx.Length && clx[pos] == 0x01)
        {
            int cb = Le.I16(clx, pos + 1, "Prc");
            if (cb < 0) throw new DocFormatException("A Prc has a negative size.");
            grpprls.Add(Le.Slice(clx, pos + 3, cb, "Prc").ToArray());
            pos += 3 + cb;
        }
        if (Le.U8(clx, pos, "Pcdt") != 0x02) throw new DocFormatException("The Clx has no piece table (Pcdt).");
        uint lcb = Le.U32(clx, pos + 1, "Pcdt");
        var plc = Le.Slice(clx, pos + 5, lcb, "PlcPcd");
        if (plc.Length < 4 || (plc.Length - 4) % 12 != 0) throw new DocFormatException("The piece table has a bad size.");
        int n = (plc.Length - 4) / 12;
        if (maxPieces is int mp && n > mp) throw LegacyErrors.Limit("MaxPieces", mp, n, "pieces in the piece table");
        var raw = new List<Piece>(n);
        long total = 0;
        int prevCp = 0;
        for (int i = 0; i < n; i++)
        {
            int cp = Le.I32(plc, i * 4, "PlcPcd");
            int cpEnd = Le.I32(plc, (i + 1) * 4, "PlcPcd");
            if (i == 0 && cp != 0) throw new DocFormatException("The piece table does not start at CP 0.");
            if (cp != prevCp || cpEnd < cp) throw new DocFormatException("The piece table's CPs are not in order.");
            prevCp = cpEnd;
            int pcd = (n + 1) * 4 + i * 8;
            uint fcc = Le.U32(plc, pcd + 2, "Pcd");
            ushort prm = Le.U16(plc, pcd + 6, "Pcd");
            bool compressed = (fcc & 0x40000000) != 0;
            long fc = fcc & 0x3FFFFFFF;
            if (compressed) fc /= 2;
            long bytes = (long)(cpEnd - cp) * (compressed ? 1 : 2);
            Le.Check(word, fc, bytes, "A piece's text");
            total += cpEnd - cp;
            if (maxChars is long mc && total > mc) throw LegacyErrors.Limit("MaxCharacters", mc, total, "characters of document text");
            raw.Add(new Piece(cp, cpEnd, fc, compressed, prm));
        }
        if (total < totalCp) throw new DocFormatException($"The piece table holds {total} characters; the FIB counts {totalCp}.");
        var text = new char[total];
        var cp1252 = Cp1252.Instance;
        foreach (var p in raw)
        {
            int len = p.CpEnd - p.Cp;
            if (p.Compressed) cp1252.Decode(word.Slice((int)p.Fc, len), text.AsSpan(p.Cp, len));
            else
                for (int k = 0; k < len; k++)
                    text[p.Cp + k] = (char)(word[(int)p.Fc + 2 * k] | (word[(int)p.Fc + 2 * k + 1] << 8));
        }
        var t = new PieceTable(text);
        t.Pieces.AddRange(raw);
        t.PrcGrpprls.AddRange(grpprls);
        return t;
    }

    /// <summary>A file without a Clx (old non-complex files): one 8-bit or UTF-16 piece from fcMin.</summary>
    public static PieceTable Simple(ReadOnlySpan<byte> word, long fcMin, long totalCp, bool unicode)
    {
        long bytes = totalCp * (unicode ? 2 : 1);
        Le.Check(word, fcMin, bytes, "The document text");
        var text = new char[totalCp];
        if (unicode) for (int k = 0; k < totalCp; k++) text[k] = (char)(word[(int)fcMin + 2 * k] | (word[(int)fcMin + 2 * k + 1] << 8));
        else Cp1252.Instance.Decode(word.Slice((int)fcMin, (int)totalCp), text);
        var t = new PieceTable(text);
        t.Pieces.Add(new Piece(0, (int)totalCp, fcMin, !unicode, 0));
        return t;
    }

    /// <summary>The piece holding <paramref name="cp"/>; -1 when none.</summary>
    public int PieceAt(int cp)
    {
        int lo = 0, hi = Pieces.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            var p = Pieces[mid];
            if (cp < p.Cp) hi = mid - 1;
            else if (cp >= p.CpEnd) lo = mid + 1;
            else return mid;
        }
        return -1;
    }

    /// <summary>The stream offset of the character at <paramref name="cp"/>.</summary>
    public long FcOf(int cp, out int piece)
    {
        piece = PieceAt(cp);
        if (piece < 0) return -1;
        var p = Pieces[piece];
        return p.Fc + (long)(cp - p.Cp) * (p.Compressed ? 1 : 2);
    }
}

/// <summary>
/// The 8-bit text of compressed pieces: Windows-1252, as MS-DOC 2.4.1 maps it (the bytes 0x80–0x9F map to the
/// cp1252 characters; the five unassigned ones to U+0080… as code points). No CodePages provider needed.
/// </summary>
internal sealed class Cp1252
{
    public static readonly Cp1252 Instance = new();
    private static readonly char[] High = {
        '€', '\u0081', '‚', 'ƒ', '„', '…', '†', '‡', 'ˆ', '‰', 'Š', '‹', 'Œ', '\u008D', 'Ž', '\u008F',
        '\u0090', '‘', '’', '“', '”', '•', '–', '—', '˜', '™', 'š', '›', 'œ', '\u009D', 'ž', 'Ÿ' };

    public void Decode(ReadOnlySpan<byte> b, Span<char> into)
    {
        for (int i = 0; i < b.Length; i++)
        {
            byte x = b[i];
            into[i] = x is >= 0x80 and <= 0x9F ? High[x - 0x80] : (char)x;
        }
    }
}

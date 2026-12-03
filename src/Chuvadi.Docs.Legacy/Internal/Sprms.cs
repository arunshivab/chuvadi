using System;
using System.Collections.Generic;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>One property modifier (Prl): the sprm and its operand (MS-DOC 2.2.5).</summary>
internal readonly struct Prl
{
    public Prl(ushort sprm, byte[] buffer, int offset, int length) { Sprm = sprm; Buffer = buffer; Offset = offset; Length = length; }
    public readonly ushort Sprm;
    public readonly byte[] Buffer;
    public readonly int Offset, Length;
    public ReadOnlySpan<byte> Operand => Buffer.AsSpan(Offset, Length);
    public byte B => Length >= 1 ? Buffer[Offset] : (byte)0;
    public short S => Length >= 2 ? (short)(Buffer[Offset] | (Buffer[Offset + 1] << 8)) : (short)B;
    public ushort U => (ushort)S;
    public int I => Length >= 4 ? Buffer[Offset] | (Buffer[Offset + 1] << 8) | (Buffer[Offset + 2] << 16) | (Buffer[Offset + 3] << 24) : S;
    public int Sgc => (Sprm >> 10) & 7;
}

internal static class Sprms
{
    public const ushort TDefTable = 0xD608, PChgTabs = 0xC615;

    /// <summary>
    /// The Prls of a grpprl. A truncated last Prl ends the list (Word does the same); nothing is read outside the bytes.
    /// </summary>
    public static List<Prl> Parse(byte[] buffer, int offset, int length)
    {
        var list = new List<Prl>();
        int end = Math.Min(buffer.Length, offset + Math.Max(0, length));
        int pos = offset;
        while (pos + 2 <= end)
        {
            ushort sprm = (ushort)(buffer[pos] | (buffer[pos + 1] << 8));
            pos += 2;
            int size = OperandSize(sprm, buffer, pos, end, out int skip);
            if (size < 0 || pos + skip + size > end) break;
            list.Add(new Prl(sprm, buffer, pos + skip, size));
            pos += skip + size;
        }
        return list;
    }

    public static List<Prl> Parse(byte[] buffer) => Parse(buffer, 0, buffer.Length);

    /// <summary>The operand's size, and the bytes before it (a variable operand's length); -1 when it cannot be known.</summary>
    private static int OperandSize(ushort sprm, byte[] b, int pos, int end, out int skip)
    {
        skip = 0;
        switch (sprm >> 13)
        {
            case 0: case 1: return 1;
            case 2: case 4: case 5: return 2;
            case 3: return 4;
            case 7: return 3;
        }
        // Variable (spra 6).
        if (sprm == TDefTable)
        {
            if (pos + 2 > end) return -1;
            int cb = b[pos] | (b[pos + 1] << 8);
            skip = 2;
            return Math.Max(0, cb - 1);
        }
        if (pos + 1 > end) return -1;
        int len = b[pos];
        if (sprm == PChgTabs && len == 255)
        {
            // PChgTabsOperand with cb 255: the size follows from the two counts (MS-DOC 2.9.183).
            int p = pos + 1;
            if (p >= end) return -1;
            int cDel = b[p];
            p += 1 + cDel * 4;
            if (p >= end) return -1;
            int cAdd = b[p];
            p += 1 + cAdd * 3;
            skip = 1;
            return p - pos - 1;
        }
        skip = 1;
        return len;
    }
}

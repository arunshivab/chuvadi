using System;
using System.Buffers.Binary;

namespace Chuvadi.Docs.Internal.Odf.Crypto;

/// <summary>
/// The SHA-1 that StarOffice, OpenOffice.org and LibreOffice before 6.1 computed (LibreOffice bug tdf#114939). It differs
/// from SHA-1 only for an input whose length mod 64 is 52 to 55: the padding's 0x80 byte then ends one block and the
/// length goes in a block of its own, one block later than SHA-1 puts it. Files encrypted by those versions with a 52- to
/// 55-byte password, or with a part that compresses to such a length under 1 KiB, need it; LibreOffice still reads them
/// by trying it after the real SHA-1, and so does Chuvadi.Docs. Measured against LibreOffice's own rtl_digest_SHA1 on every
/// length from 0 to 299.
/// </summary>
internal static class StarOfficeSha1
{
    /// <summary>True when the faulty digest differs from SHA-1 for an input of this length.</summary>
    public static bool Differs(int length) => length % 64 is >= 52 and <= 55;

    public static byte[] Hash(ReadOnlySpan<byte> data)
    {
        uint h0 = 0x67452301, h1 = 0xEFCDAB89, h2 = 0x98BADCFE, h3 = 0x10325476, h4 = 0xC3D2E1F0;
        int padded = data.Length + 1;
        if (Differs(data.Length)) padded += 64 - padded % 64;   // the fault: finish this block, then start another
        while (padded % 64 != 56) padded++;
        padded += 8;
        var m = new byte[padded];
        data.CopyTo(m);
        m[data.Length] = 0x80;
        BinaryPrimitives.WriteUInt64BigEndian(m.AsSpan(padded - 8), (ulong)data.Length * 8);
        var w = new uint[80];
        for (int at = 0; at < padded; at += 64)
        {
            for (int i = 0; i < 16; i++) w[i] = BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(at + i * 4));
            for (int i = 16; i < 80; i++) w[i] = uint.RotateLeft(w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16], 1);
            uint a = h0, b = h1, c = h2, d = h3, e = h4;
            for (int i = 0; i < 80; i++)
            {
                uint f, k;
                if (i < 20) { f = (b & c) | (~b & d); k = 0x5A827999; }
                else if (i < 40) { f = b ^ c ^ d; k = 0x6ED9EBA1; }
                else if (i < 60) { f = (b & c) | (b & d) | (c & d); k = 0x8F1BBCDC; }
                else { f = b ^ c ^ d; k = 0xCA62C1D6; }
                uint t = uint.RotateLeft(a, 5) + f + e + k + w[i];
                e = d; d = c; c = uint.RotateLeft(b, 30); b = a; a = t;
            }
            h0 += a; h1 += b; h2 += c; h3 += d; h4 += e;
        }
        var result = new byte[20];
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(0), h0);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(4), h1);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(8), h2);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(12), h3);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(16), h4);
        return result;
    }
}

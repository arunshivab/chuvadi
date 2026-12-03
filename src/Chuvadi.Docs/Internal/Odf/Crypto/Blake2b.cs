using System;
using System.Buffers.Binary;

namespace Chuvadi.Docs.Internal.Odf.Crypto;

/// <summary>
/// BLAKE2b (RFC 7693), unkeyed, any digest length from 1 to 64 bytes: the hash inside Argon2id. The BCL has no BLAKE2,
/// so it is written here from the RFC and checked against the RFC's and the reference implementation's vectors.
/// </summary>
internal sealed class Blake2b
{
    private static readonly ulong[] Iv =
    {
        0x6A09E667F3BCC908UL, 0xBB67AE8584CAA73BUL, 0x3C6EF372FE94F82BUL, 0xA54FF53A5F1D36F1UL,
        0x510E527FADE682D1UL, 0x9B05688C2B3E6C1FUL, 0x1F83D9ABFB41BD6BUL, 0x5BE0CD19137E2179UL,
    };

    private static readonly byte[] Sigma =
    {
        0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
        14, 10, 4, 8, 9, 15, 13, 6, 1, 12, 0, 2, 11, 7, 5, 3,
        11, 8, 12, 0, 5, 2, 15, 13, 10, 14, 3, 6, 7, 1, 9, 4,
        7, 9, 3, 1, 13, 12, 11, 14, 2, 6, 5, 10, 4, 0, 15, 8,
        9, 0, 5, 7, 2, 4, 10, 15, 14, 1, 11, 12, 6, 8, 3, 13,
        2, 12, 6, 10, 0, 11, 8, 3, 4, 13, 7, 5, 15, 14, 1, 9,
        12, 5, 1, 15, 14, 13, 4, 10, 0, 7, 6, 3, 9, 2, 8, 11,
        13, 11, 7, 14, 12, 1, 3, 9, 5, 0, 15, 4, 8, 6, 2, 10,
        6, 15, 14, 9, 11, 3, 0, 8, 12, 2, 13, 7, 1, 4, 10, 5,
        10, 2, 8, 4, 7, 6, 1, 5, 15, 11, 9, 14, 3, 12, 13, 0,
    };

    private readonly ulong[] _h = new ulong[8];
    private readonly byte[] _buffer = new byte[128];
    private readonly ulong[] _m = new ulong[16];
    private readonly ulong[] _v = new ulong[16];
    private int _filled;
    private ulong _t0, _t1;
    private readonly int _outLength;

    public Blake2b(int outLength)
    {
        if (outLength is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(outLength));
        _outLength = outLength;
        Array.Copy(Iv, _h, 8);
        _h[0] ^= 0x01010000UL ^ (ulong)outLength; // fan-out 1, depth 1, no key
    }

    /// <summary>The digest of <paramref name="data"/>, <paramref name="outLength"/> bytes long.</summary>
    public static byte[] Hash(ReadOnlySpan<byte> data, int outLength)
    {
        var b = new Blake2b(outLength);
        b.Update(data);
        return b.Final();
    }

    public void Update(ReadOnlySpan<byte> data)
    {
        while (data.Length > 0)
        {
            // The last block is compressed in Final with the final flag, so a full buffer waits for more data.
            if (_filled == 128)
            {
                Count(128);
                Compress(last: false);
                _filled = 0;
            }
            int n = Math.Min(128 - _filled, data.Length);
            data[..n].CopyTo(_buffer.AsSpan(_filled));
            _filled += n;
            data = data[n..];
        }
    }

    public void UpdateLe32(uint value)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, value);
        Update(b);
    }

    public byte[] Final()
    {
        Count(_filled);
        Array.Clear(_buffer, _filled, 128 - _filled);
        Compress(last: true);
        var full = new byte[64];
        for (int i = 0; i < 8; i++) BinaryPrimitives.WriteUInt64LittleEndian(full.AsSpan(i * 8), _h[i]);
        return full.AsSpan(0, _outLength).ToArray();
    }

    private void Count(int n)
    {
        _t0 += (ulong)n;
        if (_t0 < (ulong)n) _t1++;
    }

    private void Compress(bool last)
    {
        var v = _v;
        var m = _m;
        for (int i = 0; i < 16; i++) m[i] = BinaryPrimitives.ReadUInt64LittleEndian(_buffer.AsSpan(i * 8));
        Array.Copy(_h, v, 8);
        Array.Copy(Iv, 0, v, 8, 8);
        v[12] ^= _t0;
        v[13] ^= _t1;
        if (last) v[14] = ~v[14];
        for (int r = 0; r < 12; r++)
        {
            int s = (r % 10) * 16;
            G(v, 0, 4, 8, 12, m[Sigma[s + 0]], m[Sigma[s + 1]]);
            G(v, 1, 5, 9, 13, m[Sigma[s + 2]], m[Sigma[s + 3]]);
            G(v, 2, 6, 10, 14, m[Sigma[s + 4]], m[Sigma[s + 5]]);
            G(v, 3, 7, 11, 15, m[Sigma[s + 6]], m[Sigma[s + 7]]);
            G(v, 0, 5, 10, 15, m[Sigma[s + 8]], m[Sigma[s + 9]]);
            G(v, 1, 6, 11, 12, m[Sigma[s + 10]], m[Sigma[s + 11]]);
            G(v, 2, 7, 8, 13, m[Sigma[s + 12]], m[Sigma[s + 13]]);
            G(v, 3, 4, 9, 14, m[Sigma[s + 14]], m[Sigma[s + 15]]);
        }
        for (int i = 0; i < 8; i++) _h[i] ^= v[i] ^ v[i + 8];
    }

    private static void G(ulong[] v, int a, int b, int c, int d, ulong x, ulong y)
    {
        v[a] = v[a] + v[b] + x; v[d] = ulong.RotateRight(v[d] ^ v[a], 32);
        v[c] = v[c] + v[d]; v[b] = ulong.RotateRight(v[b] ^ v[c], 24);
        v[a] = v[a] + v[b] + y; v[d] = ulong.RotateRight(v[d] ^ v[a], 16);
        v[c] = v[c] + v[d]; v[b] = ulong.RotateRight(v[b] ^ v[c], 63);
    }
}

using System;
using System.Buffers.Binary;
using System.Threading;

namespace Chuvadi.Docs.Internal.Odf.Crypto;

/// <summary>
/// Argon2id, version 0x13 (RFC 9106), the key derivation LibreOffice 24.2 and later use for "wholesome" ODF encryption.
/// The BCL has none, so it is written here from the RFC and checked against the RFC's test vector and the reference
/// implementation. The lanes are filled one after another (no threads), so the result never depends on scheduling.
/// Memory is one array of <c>memoryKib × 1 KiB</c>; the caller bounds it before calling (DocxReaderOptions.MaxArgon2MemoryKib).
/// Cancellation is observed after every segment.
/// </summary>
internal static class Argon2id
{
    private const int BlockWords = 128;        // one 1 KiB block
    private const int SyncPoints = 4;          // slices per pass
    private const uint Version = 0x13;
    private const uint TypeId = 2;             // Argon2id

    /// <summary>
    /// The tag of <paramref name="tagLength"/> bytes for (password, salt) with <paramref name="iterations"/> passes over
    /// <paramref name="memoryKib"/> KiB in <paramref name="lanes"/> lanes; optional secret and associated data as in the RFC.
    /// </summary>
    public static byte[] Hash(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, int iterations, int memoryKib, int lanes, int tagLength,
        ReadOnlySpan<byte> secret = default, ReadOnlySpan<byte> associatedData = default, CancellationToken ct = default)
    {
        if (lanes is < 1 or > 0xFFFFFF) throw new ArgumentOutOfRangeException(nameof(lanes));
        if (iterations < 1) throw new ArgumentOutOfRangeException(nameof(iterations));
        if (memoryKib < 8 * lanes) throw new ArgumentOutOfRangeException(nameof(memoryKib), "Argon2 needs at least 8 KiB per lane.");
        if (tagLength < 4) throw new ArgumentOutOfRangeException(nameof(tagLength));
        if (salt.Length < 8) throw new ArgumentException("Argon2 needs a salt of at least 8 bytes.", nameof(salt));

        // H0 (RFC 9106 §3.2, step 1).
        var h = new Blake2b(64);
        h.UpdateLe32((uint)lanes);
        h.UpdateLe32((uint)tagLength);
        h.UpdateLe32((uint)memoryKib);
        h.UpdateLe32((uint)iterations);
        h.UpdateLe32(Version);
        h.UpdateLe32(TypeId);
        h.UpdateLe32((uint)password.Length); h.Update(password);
        h.UpdateLe32((uint)salt.Length); h.Update(salt);
        h.UpdateLe32((uint)secret.Length); h.Update(secret);
        h.UpdateLe32((uint)associatedData.Length); h.Update(associatedData);
        var h0 = h.Final();

        int segmentLength = memoryKib / (SyncPoints * lanes);
        int laneLength = segmentLength * SyncPoints;
        int blocks = laneLength * lanes;   // m' (§3.2, step 2)
        var memory = new ulong[(long)blocks * BlockWords];

        // The first two blocks of each lane (step 3, 4).
        var seed = new byte[72];
        h0.CopyTo(seed, 0);
        var block = new byte[1024];
        for (int lane = 0; lane < lanes; lane++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(seed.AsSpan(68), (uint)lane);
            for (uint j = 0; j < 2; j++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(seed.AsSpan(64), j);
                VariableHash(seed, block);
                Load(block, memory, ((long)lane * laneLength + j) * BlockWords);
            }
        }

        var r = new ulong[BlockWords];
        var tmp = new ulong[BlockWords];
        var addressBlock = new ulong[BlockWords];
        var inputBlock = new ulong[BlockWords];
        var zero = new ulong[BlockWords];
        for (int pass = 0; pass < iterations; pass++)
        {
            for (int slice = 0; slice < SyncPoints; slice++)
            {
                for (int lane = 0; lane < lanes; lane++)
                {
                    FillSegment(memory, pass, lane, slice, lanes, laneLength, segmentLength, blocks, iterations, r, tmp, addressBlock, inputBlock, zero);
                }
                ct.ThrowIfCancellationRequested();
            }
        }

        // The final block: the XOR of every lane's last block (step 7), then H' to the tag length.
        var final = new ulong[BlockWords];
        for (int lane = 0; lane < lanes; lane++)
        {
            long off = ((long)lane * laneLength + laneLength - 1) * BlockWords;
            for (int i = 0; i < BlockWords; i++) final[i] ^= memory[off + i];
        }
        var finalBytes = new byte[1024];
        for (int i = 0; i < BlockWords; i++) BinaryPrimitives.WriteUInt64LittleEndian(finalBytes.AsSpan(i * 8), final[i]);
        var tag = new byte[tagLength];
        VariableHash(finalBytes, tag);
        Array.Clear(memory);
        return tag;
    }

    private static void FillSegment(ulong[] memory, int pass, int lane, int slice, int lanes, int laneLength, int segmentLength, int blocks,
        int iterations, ulong[] r, ulong[] tmp, ulong[] addressBlock, ulong[] inputBlock, ulong[] zero)
    {
        // Argon2id: data-independent addressing (Argon2i) in the first half of the first pass, data-dependent after.
        bool independent = pass == 0 && slice < SyncPoints / 2;
        if (independent)
        {
            Array.Clear(inputBlock);
            inputBlock[0] = (ulong)pass;
            inputBlock[1] = (ulong)lane;
            inputBlock[2] = (ulong)slice;
            inputBlock[3] = (ulong)blocks;
            inputBlock[4] = (ulong)iterations;
            inputBlock[5] = TypeId;
        }
        int start = 0;
        if (pass == 0 && slice == 0)
        {
            start = 2; // the first two blocks are already made
            if (independent) NextAddresses(addressBlock, inputBlock, zero, r, tmp);
        }
        long laneStart = (long)lane * laneLength;
        int curr = slice * segmentLength + start; // column in the lane
        for (int i = start; i < segmentLength; i++, curr++)
        {
            int prev = curr == 0 ? laneLength - 1 : curr - 1;
            ulong pseudoRandom;
            if (independent)
            {
                if (i % BlockWords == 0) NextAddresses(addressBlock, inputBlock, zero, r, tmp);
                pseudoRandom = addressBlock[i % BlockWords];
            }
            else pseudoRandom = memory[(laneStart + prev) * BlockWords];

            int refLane = (int)((pseudoRandom >> 32) % (ulong)lanes);
            if (pass == 0 && slice == 0) refLane = lane;
            int refIndex = ReferenceIndex(pass, slice, i, (uint)pseudoRandom, refLane == lane, laneLength, segmentLength);

            long prevOff = (laneStart + prev) * BlockWords;
            long refOff = ((long)refLane * laneLength + refIndex) * BlockWords;
            long currOff = (laneStart + curr) * BlockWords;
            FillBlock(memory, prevOff, refOff, currOff, withXor: pass != 0, r, tmp);
        }
    }

    /// <summary>The reference block's column in its lane (RFC 9106 §3.4.2).</summary>
    private static int ReferenceIndex(int pass, int slice, int index, uint j1, bool sameLane, int laneLength, int segmentLength)
    {
        long area;
        if (pass == 0)
        {
            if (slice == 0) area = index - 1;
            else if (sameLane) area = (long)slice * segmentLength + index - 1;
            else area = (long)slice * segmentLength + (index == 0 ? -1 : 0);
        }
        else
        {
            if (sameLane) area = laneLength - segmentLength + index - 1;
            else area = laneLength - segmentLength + (index == 0 ? -1 : 0);
        }
        ulong x = ((ulong)j1 * j1) >> 32;
        ulong y = ((ulong)area * x) >> 32;
        long relative = area - 1 - (long)y;
        long startPosition = pass != 0 && slice != SyncPoints - 1 ? (long)(slice + 1) * segmentLength : 0;
        return (int)((startPosition + relative) % laneLength);
    }

    private static void NextAddresses(ulong[] address, ulong[] input, ulong[] zero, ulong[] r, ulong[] tmp)
    {
        input[6]++;
        Compress(zero, 0, input, 0, address, 0, withXor: false, r, tmp);
        Compress(zero, 0, address, 0, address, 0, withXor: false, r, tmp);
    }

    private static void FillBlock(ulong[] memory, long prevOff, long refOff, long currOff, bool withXor, ulong[] r, ulong[] tmp)
        => Compress(memory, prevOff, memory, refOff, memory, currOff, withXor, r, tmp);

    /// <summary>
    /// G(X, Y) (RFC 9106 §3.5): R = X ⊕ Y, then the BLAKE2b-based permutation P over the rows and then the columns of R,
    /// and the result Z ⊕ R, XORed into the destination when <paramref name="withXor"/> (passes after the first, version 0x13).
    /// </summary>
    private static void Compress(ulong[] x, long xOff, ulong[] y, long yOff, ulong[] dest, long dOff, bool withXor, ulong[] r, ulong[] tmp)
    {
        for (int i = 0; i < BlockWords; i++) r[i] = x[xOff + i] ^ y[yOff + i];
        for (int i = 0; i < BlockWords; i++) tmp[i] = withXor ? r[i] ^ dest[dOff + i] : r[i];
        for (int row = 0; row < 8; row++)
        {
            int b = row * 16;
            Round(r, b, b + 1, b + 2, b + 3, b + 4, b + 5, b + 6, b + 7, b + 8, b + 9, b + 10, b + 11, b + 12, b + 13, b + 14, b + 15);
        }
        for (int col = 0; col < 8; col++)
        {
            int b = col * 2;
            Round(r, b, b + 1, b + 16, b + 17, b + 32, b + 33, b + 48, b + 49, b + 64, b + 65, b + 80, b + 81, b + 96, b + 97, b + 112, b + 113);
        }
        for (int i = 0; i < BlockWords; i++) dest[dOff + i] = tmp[i] ^ r[i];
    }

    private static void Round(ulong[] v, int v0, int v1, int v2, int v3, int v4, int v5, int v6, int v7,
        int v8, int v9, int v10, int v11, int v12, int v13, int v14, int v15)
    {
        Gb(v, v0, v4, v8, v12); Gb(v, v1, v5, v9, v13); Gb(v, v2, v6, v10, v14); Gb(v, v3, v7, v11, v15);
        Gb(v, v0, v5, v10, v15); Gb(v, v1, v6, v11, v12); Gb(v, v2, v7, v8, v13); Gb(v, v3, v4, v9, v14);
    }

    /// <summary>BLAKE2b's G with Argon2's multiplication (BlaMka): a = a + b + 2·lo32(a)·lo32(b).</summary>
    private static void Gb(ulong[] v, int a, int b, int c, int d)
    {
        v[a] = v[a] + v[b] + 2 * (ulong)(uint)v[a] * (uint)v[b]; v[d] = ulong.RotateRight(v[d] ^ v[a], 32);
        v[c] = v[c] + v[d] + 2 * (ulong)(uint)v[c] * (uint)v[d]; v[b] = ulong.RotateRight(v[b] ^ v[c], 24);
        v[a] = v[a] + v[b] + 2 * (ulong)(uint)v[a] * (uint)v[b]; v[d] = ulong.RotateRight(v[d] ^ v[a], 16);
        v[c] = v[c] + v[d] + 2 * (ulong)(uint)v[c] * (uint)v[d]; v[b] = ulong.RotateRight(v[b] ^ v[c], 63);
    }

    /// <summary>H' (RFC 9106 §3.3): BLAKE2b of LE32(length) ‖ input, extended in 32-byte steps past 64 bytes.</summary>
    private static void VariableHash(ReadOnlySpan<byte> input, Span<byte> output)
    {
        int t = output.Length;
        if (t <= 64)
        {
            var b = new Blake2b(t);
            b.UpdateLe32((uint)t);
            b.Update(input);
            b.Final().CopyTo(output);
            return;
        }
        int rounds = (t + 31) / 32 - 2;
        var first = new Blake2b(64);
        first.UpdateLe32((uint)t);
        first.Update(input);
        var v = first.Final();
        v.AsSpan(0, 32).CopyTo(output);
        int at = 32;
        for (int i = 2; i <= rounds; i++)
        {
            v = Blake2b.Hash(v, 64);
            v.AsSpan(0, 32).CopyTo(output[at..]);
            at += 32;
        }
        var last = Blake2b.Hash(v, t - 32 * rounds);
        last.CopyTo(output[at..]);
    }

    private static void Load(byte[] block, ulong[] memory, long offset)
    {
        for (int i = 0; i < BlockWords; i++) memory[offset + i] = BinaryPrimitives.ReadUInt64LittleEndian(block.AsSpan(i * 8));
    }
}

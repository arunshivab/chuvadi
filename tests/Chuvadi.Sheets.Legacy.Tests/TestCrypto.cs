using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Chuvadi.Sheets.Legacy.Tests;

/// <summary>
/// Encrypts a BIFF8 workbook stream with RC4 CryptoAPI ([MS-OFFCRYPTO] 2.3.5, [MS-XLS] 2.2.10) the way Excel 2002 and
/// later do. It has its own RC4 and key derivation (written from the specifications, not from the library's shared
/// decryptor), so the round trip checks the reader against an independent writer.
/// </summary>
internal static class TestCrypto
{
    /// <summary>A FILEPASS record (type 1, RC4 CryptoAPI) for <paramref name="password"/>, with a random salt and
    /// verifier.</summary>
    public static byte[] CryptoApiFilePass(string password, int keyBits, out Func<uint, byte[]> keyForBlock)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var verifier = RandomNumberGenerator.GetBytes(16);
        var h0 = SHA1.HashData(salt.Concat(Encoding.Unicode.GetBytes(password)).ToArray());
        keyForBlock = block =>
        {
            var hf = SHA1.HashData(h0.Concat(BitConverter.GetBytes(block)).ToArray());
            // A 40-bit key is used as 128 bits: its 5 bytes, then 11 zero bytes (2.3.5.2).
            return keyBits == 40 ? hf.Take(5).Concat(new byte[11]).ToArray() : hf.Take(keyBits / 8).ToArray();
        };
        // The verifier and its SHA-1 hash are encrypted with block 0's key, as one RC4 stream.
        var vv = verifier.Concat(SHA1.HashData(verifier)).ToArray();
        Rc4(keyForBlock(0), vv, skip: 0);

        var csp = Encoding.Unicode.GetBytes("Microsoft Enhanced Cryptographic Provider v1.0\0");
        int headerSize = 32 + csp.Length;
        var body = new byte[2 + 12 + headerSize + 60];
        var b = body.AsSpan(2);
        BinaryPrimitives.WriteUInt16LittleEndian(body, 1);            // wEncryptionType: RC4
        BinaryPrimitives.WriteUInt16LittleEndian(b, 4);               // version 4.2: RC4 CryptoAPI
        BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(2), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(b.Slice(4), 0x04);   // fCryptoAPI
        BinaryPrimitives.WriteUInt32LittleEndian(b.Slice(8), (uint)headerSize);
        var h = b.Slice(12);
        BinaryPrimitives.WriteUInt32LittleEndian(h, 0x04);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(8), 0x6801);  // RC4
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(12), 0x8004); // SHA-1
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(16), keyBits == 40 ? 0u : (uint)keyBits);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(20), 1);      // PROV_RSA_FULL
        csp.CopyTo(h.Slice(32));
        var v = b.Slice(12 + headerSize);
        BinaryPrimitives.WriteUInt32LittleEndian(v, 16);
        salt.CopyTo(v.Slice(4));
        vv.AsSpan(0, 16).CopyTo(v.Slice(20));
        BinaryPrimitives.WriteUInt32LittleEndian(v.Slice(36), 20);
        vv.AsSpan(16).CopyTo(v.Slice(40));
        return TestFiles.Rec(0x002F, body);
    }

    /// <summary>
    /// Encrypts, in place, every record body after the FILEPASS record: the key stream runs by the byte's offset in the
    /// stream, 1,024-byte blocks. BOF, FILEPASS, INTERFACEHDR, USREXCL, FILELOCK, RRDINFO and RRDHEAD stay clear, as do
    /// record headers and BOUNDSHEET's first four bytes.
    /// </summary>
    public static byte[] EncryptAfterFilePass(byte[] stream, Func<uint, byte[]> keyForBlock)
    {
        var s = (byte[])stream.Clone();
        int pos = 0;
        bool on = false;
        while (pos + 4 <= s.Length)
        {
            ushort type = BinaryPrimitives.ReadUInt16LittleEndian(s.AsSpan(pos));
            int len = BinaryPrimitives.ReadUInt16LittleEndian(s.AsSpan(pos + 2));
            int body = pos + 4;
            if (on && type is not (0x0809 or 0x002F or 0x00E1 or 0x0194 or 0x0195 or 0x0196 or 0x0138))
            {
                int start = type == 0x0085 ? body + 4 : body;
                for (int at = start; at < body + len; )
                {
                    uint block = (uint)(at / 1024);
                    int within = at % 1024;
                    int n = Math.Min(body + len - at, 1024 - within);
                    var chunk = s.AsSpan(at, n).ToArray();
                    Rc4(keyForBlock(block), chunk, within);
                    chunk.CopyTo(s, at);
                    at += n;
                }
            }
            if (type == 0x002F) on = true;
            pos = body + len;
        }
        return s;
    }

    /// <summary>Plain RC4: key scheduling, then <paramref name="skip"/> bytes of key stream dropped, then XOR.</summary>
    private static void Rc4(byte[] key, byte[] data, int skip)
    {
        var S = new byte[256];
        for (int i = 0; i < 256; i++) S[i] = (byte)i;
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + S[i] + key[i % key.Length]) & 0xFF;
            (S[i], S[j]) = (S[j], S[i]);
        }
        int x = 0, y = 0;
        byte Next()
        {
            x = (x + 1) & 0xFF;
            y = (y + S[x]) & 0xFF;
            (S[x], S[y]) = (S[y], S[x]);
            return S[(S[x] + S[y]) & 0xFF];
        }
        for (int k = 0; k < skip; k++) Next();
        for (int k = 0; k < data.Length; k++) data[k] ^= Next();
    }
}

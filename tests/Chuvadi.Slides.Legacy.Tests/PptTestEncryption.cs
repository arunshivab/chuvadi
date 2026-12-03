using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>
/// Test-only encryption of a built .ppt, written straight from the specifications and independent of the shared
/// decryptor: the RC4 CryptoAPI EncryptionHeader ([MS-OFFCRYPTO] §2.3.5.1), the key for a block (§2.3.5.2: H0 = SHA-1 of
/// salt + UTF-16LE password; key = the first KeySize bits of SHA-1(H0 + block), a 40-bit key padded to 128 bits with
/// zeros), the verifier (§2.3.5.6), and [MS-PPT] §2.3.7's rules for which bytes are encrypted.
/// </summary>
public sealed class PptTestEncryption
{
    private readonly byte[] _salt;
    private readonly byte[] _h0;

    public PptTestEncryption(string password, int keyBits = 128, bool docPropsInClear = false, int versionMajor = 4)
    {
        Password = password;
        KeyBits = keyBits;
        DocPropsInClear = docPropsInClear;
        VersionMajor = versionMajor;
        _salt = Enumerable.Range(0, 16).Select(i => (byte)(0x31 * i + 7)).ToArray();
        _h0 = SHA1.HashData(_salt.Concat(Encoding.Unicode.GetBytes(password)).ToArray());
    }

    public string Password { get; }
    public int KeyBits { get; }
    public bool DocPropsInClear { get; }
    public int VersionMajor { get; }

    public byte[] Key(uint block)
    {
        byte[] h = SHA1.HashData(_h0.Concat(BitConverter.GetBytes(block)).ToArray());
        int n = KeyBits / 8;
        byte[] key = new byte[KeyBits == 40 ? 16 : n];
        h.AsSpan(0, n).CopyTo(key);
        return key;
    }

    /// <summary>Plain RC4 (test-only; independent of the library's).</summary>
    public static void Rc4(byte[] key, Span<byte> data)
    {
        byte[] sb = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + sb[i] + key[i % key.Length]) & 0xFF;
            (sb[i], sb[j]) = (sb[j], sb[i]);
        }
        for (int k = 0, i = 0, j = 0; k < data.Length; k++)
        {
            i = (i + 1) & 0xFF;
            j = (j + sb[i]) & 0xFF;
            (sb[i], sb[j]) = (sb[j], sb[i]);
            data[k] ^= sb[(sb[i] + sb[j]) & 0xFF];
        }
    }

    /// <summary>The EncryptionHeader as CryptSession10Container's data ([MS-OFFCRYPTO] §2.3.5.1).</summary>
    public byte[] Header()
    {
        uint flags = 0x04 | (DocPropsInClear ? 0x08u : 0);
        byte[] csp = Encoding.Unicode.GetBytes("Example Cryptographic Provider\0");
        var header = new MemoryStream();
        void W(uint v) => header.Write(BitConverter.GetBytes(v));
        W(flags); W(0); W(0x6801); W(0x8004); W((uint)KeyBits); W(1); W(0); W(0);
        header.Write(csp);
        byte[] verifier = Enumerable.Range(0, 16).Select(i => (byte)(0xA5 ^ i * 3)).ToArray();
        byte[] both = verifier.Concat(SHA1.HashData(verifier)).ToArray();
        Rc4(Key(0), both);   // verifier and its hash are one RC4 stream with block 0
        var ms = new MemoryStream();
        ms.Write(BitConverter.GetBytes((ushort)VersionMajor));
        ms.Write(BitConverter.GetBytes((ushort)2));
        ms.Write(BitConverter.GetBytes(flags));
        ms.Write(BitConverter.GetBytes((uint)header.Length));
        ms.Write(header.ToArray());
        ms.Write(BitConverter.GetBytes(16u));
        ms.Write(_salt);
        ms.Write(both.AsSpan(0, 16));
        ms.Write(BitConverter.GetBytes(20u));
        ms.Write(both.AsSpan(16, 20));
        return ms.ToArray();
    }

    /// <summary>A persist object: key for block = persist id, over 8 + recLen bytes from its offset.</summary>
    public void EncryptPersistObject(byte[] doc, int offset, uint persistId)
    {
        int len = 8 + (int)BinaryPrimitives.ReadUInt32LittleEndian(doc.AsSpan(offset + 4));
        Rc4(Key(persistId), doc.AsSpan(offset, len));
    }

    /// <summary>The Pictures stream: each field of each BLIP record with a fresh block-0 key ([MS-PPT] §2.3.7).</summary>
    public byte[] EncryptPictures(byte[] plain)
    {
        byte[] b = (byte[])plain.Clone();
        int p = 0;
        while (p + 8 <= b.Length)
        {
            ushort inst = (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p)) >> 4);
            ushort type = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p + 2));
            int len = (int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p + 4));
            int body = p + 8;
            bool meta = type is 0xF01A or 0xF01B or 0xF01C;
            int one = type switch { 0xF01A => 0x3D4, 0xF01B => 0x216, 0xF01C => 0x542, 0xF01D => 0x46A, 0xF01E => 0x6E0, 0xF01F => 0x7A8, _ => 0x6E4 };
            var fields = new List<int> { 8, 16 };
            if (inst == one + 1) fields.Add(16);
            fields.Add(meta ? 34 : 1);
            int used = fields.Sum() - 8;
            fields.Add(len - used);
            int at = p;
            foreach (int f in fields)
            {
                Rc4(Key(0), b.AsSpan(at, f));
                at += f;
            }
            p = body + len;
        }
        return b;
    }
}

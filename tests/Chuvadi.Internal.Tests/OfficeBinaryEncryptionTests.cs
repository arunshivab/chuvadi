using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Chuvadi.Internal.Cfb;
using Chuvadi.Internal.Crypto.Binary;

namespace Chuvadi.Internal.Tests;

/// <summary>
/// RC4 (MS-OFFCRYPTO 2.3.6) and RC4 CryptoAPI (2.3.5). Vectors: RFC 6229 and the classic RC4 examples; the CryptoAPI
/// worked example from Microsoft's Open Specifications blog ("crypto"); the MD5 RC4 vector from msoffcrypto-tool's
/// doctests ("password1"). Real files: msoffcrypto-tool's Word-made test inputs, when CHUVADI_MSOFFCRYPTO_INPUTS names
/// a clone of its tests folder (not committed here: third-party files).
/// </summary>
public class OfficeBinaryEncryptionTests
{
    private static byte[] H(string hex) => Convert.FromHexString(hex.Replace(" ", ""));

    [Theory]
    [InlineData("4B6579", "506C61696E74657874", "BBF316E8D940AF0AD3")]               // "Key" / "Plaintext"
    [InlineData("57696B69", "7065646961", "1021BF0420")]                             // "Wiki" / "pedia"
    [InlineData("536563726574", "41747461636B206174206461776E", "45A01F645FC35B383552544B9BF5")] // "Secret"
    [InlineData("0102030405", "0000000000000000000000000000000000000000000000000000000000000000",
        "B2396305F03DC027CCC3524A0A1118A86982944F18FC82D589C403A47A0D0919")]        // RFC 6229, 40-bit key, offsets 0 and 16
    public void Rc4Vectors(string key, string plain, string cipher)
    {
        var data = H(plain);
        var rc4 = new Rc4(H(key));
        rc4.Apply(data);
        Assert.Equal(H(cipher), data);
        // Skip then apply equals applying in one go.
        var tail = H(plain).AsSpan(3).ToArray();
        var r2 = new Rc4(H(key));
        r2.Skip(3);
        r2.Apply(tail);
        Assert.Equal(H(cipher).AsSpan(3).ToArray(), tail);
    }

    private static byte[] CryptoApiHeader(byte[] salt, byte[] encVerifier, byte[] encHash, uint keySize = 0,
        ushort major = 4, uint algId = 0x6801, uint algHash = 0x8004, uint flags = 0x04, uint saltSize = 16, uint hashSize = 20,
        uint headerSize = 0, uint sizeExtra = 0)
    {
        var csp = Encoding.Unicode.GetBytes("Microsoft Enhanced Cryptographic Provider v1.0\0");
        int hs = headerSize != 0 ? (int)headerSize : 32 + csp.Length;
        var b = new byte[12 + Math.Max(hs, 32 + csp.Length) + 60];
        BinaryPrimitives.WriteUInt16LittleEndian(b, major);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), (uint)hs);
        var h = b.AsSpan(12);
        BinaryPrimitives.WriteUInt32LittleEndian(h, flags);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(4), sizeExtra);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(8), algId);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(12), algHash);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(16), keySize);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(20), 1);
        csp.CopyTo(h.Slice(32));
        var v = b.AsSpan(12 + hs);
        BinaryPrimitives.WriteUInt32LittleEndian(v, saltSize);
        salt.CopyTo(v.Slice(4));
        encVerifier.CopyTo(v.Slice(20));
        BinaryPrimitives.WriteUInt32LittleEndian(v.Slice(36), hashSize);
        encHash.CopyTo(v.Slice(40));
        return b;
    }

    private static readonly byte[] BlogSalt = H("DB575DDA2E450AB3DFDF77A2E9B3D4C7");
    private static readonly byte[] BlogVerifier = H("AB183C4C8B5E5DD7B9F3AF8AE5FFF31A");
    private static readonly byte[] BlogHash = H("B63594447FAE7D4945D2DAFD113FD8C9F6191BF5");

    [Fact]
    public void CryptoApi_BlogVector()
    {
        var info = OfficeBinaryEncryptionInfo.Parse(CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash));
        Assert.Equal(OfficeBinaryEncryptionKind.Rc4CryptoApi, info.Kind);
        Assert.Equal(40, info.KeySizeBits);
        Assert.Equal("Microsoft Enhanced Cryptographic Provider v1.0", info.CspName);
        Assert.True(OfficeBinaryDecryptor.TryCreate(info, "crypto", out var d));
        using (d)
        {
            // Hfinal's first 5 bytes, then 88 zero bits (the blog's derived key).
            Assert.Equal(H("D7BEC93188000000 0000000000000000"), d!.DeriveKey(0));
        }
        Assert.False(OfficeBinaryDecryptor.TryCreate(info, "Crypto", out var none));
        Assert.Null(none);
        Assert.False(OfficeBinaryDecryptor.TryCreate(info, "", out _));
    }

    [Fact]
    public void Rc4Md5_MsOffcryptoVector()
    {
        var b = new byte[52];
        BinaryPrimitives.WriteUInt16LittleEndian(b, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), 1);
        H("e8772c1d91c56a37964761b280183217").CopyTo(b, 4);
        H("c9e997d454973d310bb1ba701426837e").CopyTo(b, 20);
        H("b1de178f07e989c44dae5e4cf96ac407").CopyTo(b, 36);
        var info = OfficeBinaryEncryptionInfo.Parse(b);
        Assert.Equal(OfficeBinaryEncryptionKind.Rc4, info.Kind);
        Assert.Equal(52, info.Length);
        Assert.True(OfficeBinaryDecryptor.TryCreate(info, "password1", out var d));
        using (d) Assert.Equal(H("20bf32ddf540858c513744af0f24e03c"), d!.DeriveKey(0));
        Assert.False(OfficeBinaryDecryptor.TryCreate(info, "password2", out _));
    }

    [Theory]
    [InlineData(40)]
    [InlineData(56)]
    [InlineData(128)]
    public void CryptoApi_RoundTripAtEveryKeySize_AndDecryptAtIsOffsetExact(int bits)
    {
        // Build a verifier for a known password the way Office does (2.3.5.5), then decrypt data by offset.
        var salt = RandomNumberGenerator.GetBytes(16);
        var verifier = RandomNumberGenerator.GetBytes(16);
        var hdr = CryptoApiHeader(salt, new byte[16], new byte[20], keySize: (uint)bits);
        var info0 = OfficeBinaryEncryptionInfo.Parse(hdr);
        // Encrypt the verifier with our own key derivation: block 0, verifier then hash in one RC4 stream.
        var h0 = SHA1.HashData(salt.Concat(Encoding.Unicode.GetBytes("pässword")).ToArray());
        var hf = SHA1.HashData(h0.Concat(new byte[4]).ToArray());
        var key = bits == 40 ? hf.Take(5).Concat(new byte[11]).ToArray() : hf.Take(bits / 8).ToArray();
        var vv = verifier.Concat(SHA1.HashData(verifier)).ToArray();
        new Rc4(key).Apply(vv);
        var info = OfficeBinaryEncryptionInfo.Parse(CryptoApiHeader(salt, vv[..16], vv[16..], keySize: (uint)bits));
        Assert.Equal(bits, info.KeySizeBits);
        Assert.True(OfficeBinaryDecryptor.TryCreate(info, "pässword", out var d));
        using var dec = d!;
        Assert.Equal(key, dec.DeriveKey(0));

        // Reference encryption of a 5,000-byte stream with 512-byte blocks.
        var plain = RandomNumberGenerator.GetBytes(5000);
        var enc = (byte[])plain.Clone();
        for (int off = 0, blk = 0; off < enc.Length; off += 512, blk++)
        {
            var c = dec.CreateCipher((uint)blk);
            c.Apply(enc.AsSpan(off, Math.Min(512, enc.Length - off)));
        }
        Assert.NotEqual(plain, enc);
        // DecryptAt from arbitrary offsets and chunk sizes gives the same bytes.
        var rnd = new Random(bits);
        for (int i = 0; i < 100; i++)
        {
            int off = rnd.Next(enc.Length);
            int len = rnd.Next(0, Math.Min(2000, enc.Length - off) + 1);
            var chunk = enc.AsSpan(off, len).ToArray();
            dec.DecryptAt(chunk, off, 512);
            Assert.True(chunk.AsSpan().SequenceEqual(plain.AsSpan(off, len)));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => dec.DecryptAt(new byte[1], -1, 512));
        Assert.Throws<ArgumentOutOfRangeException>(() => dec.DecryptAt(new byte[1], 0, 0));
        _ = info0;
    }

    [Fact]
    public void HeaderErrors()
    {
        OfficeBinaryEncryptionError Err(byte[] b) => Assert.Throws<OfficeBinaryEncryptionException>(() => OfficeBinaryEncryptionInfo.Parse(b)).Error;
        var good = CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash);
        Assert.Equal(OfficeBinaryEncryptionError.Truncated, Err(good.AsSpan(0, good.Length - 1).ToArray()));
        Assert.Equal(OfficeBinaryEncryptionError.Truncated, Err(new byte[3]));
        Assert.Equal(OfficeBinaryEncryptionError.Truncated, Err(new byte[] { 1, 0, 1, 0, 9 }));
        Assert.Equal(OfficeBinaryEncryptionError.Unsupported, Err(new byte[] { 3, 0, 3, 0, 0, 0, 0, 0 }));  // ECMA-376 standard
        Assert.Equal(OfficeBinaryEncryptionError.Unsupported, Err(new byte[] { 4, 0, 4, 0, 0, 0, 0, 0 }));  // agile
        Assert.Equal(OfficeBinaryEncryptionError.Unsupported, Err(CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash, algId: 0x660E)));
        Assert.Equal(OfficeBinaryEncryptionError.Unsupported, Err(CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash, flags: 0x24)));
        Assert.Equal(OfficeBinaryEncryptionError.Unsupported, Err(CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash, algHash: 0x8003)));
        Assert.Equal(OfficeBinaryEncryptionError.InvalidHeader, Err(CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash, keySize: 44)));
        Assert.Equal(OfficeBinaryEncryptionError.InvalidHeader, Err(CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash, keySize: 136)));
        Assert.Equal(OfficeBinaryEncryptionError.InvalidHeader, Err(CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash, keySize: 0xFFFFFFFF)));
        Assert.Equal(OfficeBinaryEncryptionError.InvalidHeader, Err(CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash, saltSize: 32)));
        Assert.Equal(OfficeBinaryEncryptionError.InvalidHeader, Err(CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash, hashSize: 32)));
        Assert.Equal(OfficeBinaryEncryptionError.InvalidHeader, Err(CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash, sizeExtra: 1)));
        var bad = (byte[])good.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(8), 0xFFFFFFF0);
        Assert.Equal(OfficeBinaryEncryptionError.InvalidHeader, Err(bad));
        BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(8), 8);
        Assert.Equal(OfficeBinaryEncryptionError.InvalidHeader, Err(bad));

        var info = OfficeBinaryEncryptionInfo.Parse(good);
        Assert.Throws<ArgumentException>(() => OfficeBinaryDecryptor.TryCreate(info, new string('a', 256), out _));
        OfficeBinaryDecryptor.TryCreate(info, new string('a', 255), out _);
        Assert.True(OfficeBinaryDecryptor.TryCreate(info, "crypto", out var d));
        d!.Dispose();
        Assert.Throws<ObjectDisposedException>(() => d.DeriveKey(0));
    }

    [Fact]
    public void HeaderFuzz_OnlyItsOwnException()
    {
        var good = CryptoApiHeader(BlogSalt, BlogVerifier, BlogHash);
        var rnd = new Random(7);
        for (int i = 0; i < 20_000; i++)
        {
            var b = (byte[])good.Clone();
            for (int k = rnd.Next(1, 6); k > 0; k--) b[rnd.Next(b.Length)] = (byte)rnd.Next(256);
            if (rnd.Next(4) == 0) b = b.AsSpan(0, rnd.Next(b.Length)).ToArray();
            try
            {
                var info = OfficeBinaryEncryptionInfo.Parse(b);
                OfficeBinaryDecryptor.TryCreate(info, "crypto", out var d);
                d?.Dispose();
            }
            catch (OfficeBinaryEncryptionException)
            {
            }
        }
    }

    // ---- Real files (msoffcrypto-tool's test inputs; password "Password1234_") ------------------

    private static string? Inputs => Environment.GetEnvironmentVariable("CHUVADI_MSOFFCRYPTO_INPUTS");

    [Fact]
    public void RealDoc_DecryptsToTheReferenceStreams()
    {
        if (Inputs is null) return; // skipped without the files
        using var enc = CfbReader.Open(File.ReadAllBytes(Path.Combine(Inputs, "inputs", "rc4cryptoapi_password.doc")));
        using var plain = CfbReader.Open(File.ReadAllBytes(Path.Combine(Inputs, "outputs", "rc4cryptoapi_password_plain.doc")));
        var wd = enc.ReadAll(enc.Find("WordDocument")!);
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(wd.AsSpan(0x0A));
        Assert.True((flags & 0x0100) != 0); // fEncrypted
        Assert.True((flags & 0x8000) == 0); // not XOR-obfuscated
        string table = (flags & 0x0200) != 0 ? "1Table" : "0Table";
        int lKey = BinaryPrimitives.ReadInt32LittleEndian(wd.AsSpan(0x0E));
        var tbl = enc.ReadAll(enc.Find(table)!);
        var info = OfficeBinaryEncryptionInfo.Parse(tbl.AsSpan(0, lKey));
        Assert.Equal(OfficeBinaryEncryptionKind.Rc4CryptoApi, info.Kind);
        Assert.Equal(lKey, info.Length);
        Assert.False(OfficeBinaryDecryptor.TryCreate(info, "wrong", out _));
        Assert.True(OfficeBinaryDecryptor.TryCreate(info, "Password1234_", out var d));
        using (d)
        {
            d!.DecryptAt(wd, 0, 512);
            Assert.True(wd.AsSpan(68).SequenceEqual(plain.ReadAll(plain.Find("WordDocument")!).AsSpan(68)));
            d.DecryptAt(tbl, 0, 512);
            Assert.Equal(plain.ReadAll(plain.Find(table)!), tbl);
            if (enc.Find("Data") is { } data)
            {
                var db = enc.ReadAll(data);
                d.DecryptAt(db, 0, 512);
                Assert.Equal(plain.ReadAll(plain.Find("Data")!), db);
            }
        }
    }

    [Fact]
    public void RealXlsAndPpt_PasswordsVerify()
    {
        if (Inputs is null) return;
        // .xls: FILEPASS (0x002F) in the Workbook stream: wEncryptionType = 1, then the RC4 or CryptoAPI header.
        using (var x = CfbReader.Open(File.ReadAllBytes(Path.Combine(Inputs, "inputs", "rc4cryptoapi_password.xls"))))
        {
            var wb = x.ReadAll(x.Find("Workbook")!);
            int pos = 0;
            OfficeBinaryEncryptionInfo? info = null;
            while (pos + 4 <= wb.Length)
            {
                int type = BinaryPrimitives.ReadUInt16LittleEndian(wb.AsSpan(pos));
                int len = BinaryPrimitives.ReadUInt16LittleEndian(wb.AsSpan(pos + 2));
                if (type == 0x002F)
                {
                    Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(wb.AsSpan(pos + 4)));
                    info = OfficeBinaryEncryptionInfo.Parse(wb.AsSpan(pos + 6, len - 2));
                    break;
                }
                pos += 4 + len;
            }
            Assert.NotNull(info);
            Assert.True(OfficeBinaryDecryptor.TryCreate(info!, "Password1234_", out var d));
            d!.Dispose();
            Assert.False(OfficeBinaryDecryptor.TryCreate(info!, "Password1234", out _));
        }
        // .ppt: CryptSession10Container (recType 0x2F14) in the PowerPoint Document stream holds the CryptoAPI header.
        using (var p = CfbReader.Open(File.ReadAllBytes(Path.Combine(Inputs, "inputs", "rc4cryptoapi_password.ppt"))))
        {
            var doc = p.ReadAll(p.Find("PowerPoint Document")!);
            int at = -1;
            for (int i = 0; i + 8 <= doc.Length; i++)
                if (BinaryPrimitives.ReadUInt16LittleEndian(doc.AsSpan(i + 2)) == 0x2F14 && (doc[i] & 0x0F) == 0x0F) { at = i; break; }
            Assert.True(at >= 0);
            int len = BinaryPrimitives.ReadInt32LittleEndian(doc.AsSpan(at + 4));
            var info = OfficeBinaryEncryptionInfo.Parse(doc.AsSpan(at + 8, len));
            Assert.Equal(OfficeBinaryEncryptionKind.Rc4CryptoApi, info.Kind);
            Assert.True(OfficeBinaryDecryptor.TryCreate(info, "Password1234_", out var d));
            d!.Dispose();
        }
    }
}

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Chuvadi.Internal.Crypto;

/// <summary>
/// The cipher and hash an agile-encryption element declares ([MS-OFFCRYPTO] §2.3.4.10): <c>keyData</c> for the content
/// (the content key's length, the IV and segment hash, the integrity HMAC), and the password <c>encryptedKey</c> for the
/// key derivation (the iterated hash, the derived key's length, the verifier). AES only, with CBC or CFB (8-bit
/// feedback) chaining; SHA-1, SHA-256, SHA-384, SHA-512 or MD5.
/// </summary>
internal sealed record AgileAlgorithm(string HashName, int KeyBits, int SaltSize, bool Cfb = false)
{
    /// <summary>What Chuvadi writes, and what Office 2013 and later write: AES-256, SHA-512, CBC, a 16-byte salt.</summary>
    public static readonly AgileAlgorithm Default = new("SHA512", 256, 16);

    /// <summary>The AES block size; agile encryption with AES always uses 16 bytes.</summary>
    public const int BlockSize = 16;

    /// <summary>The key length in bytes.</summary>
    public int KeyBytes => KeyBits / 8;

    /// <summary>The hash's output length in bytes.</summary>
    public int HashSize => HashSizeOf(HashName) ?? throw new InvalidOperationException("Unsupported hash " + HashName);

    /// <summary>The BCL name of the hash.</summary>
    public HashAlgorithmName Hash => HashName switch
    {
        "SHA1" => HashAlgorithmName.SHA1,
        "SHA256" => HashAlgorithmName.SHA256,
        "SHA384" => HashAlgorithmName.SHA384,
        "SHA512" => HashAlgorithmName.SHA512,
        "MD5" => HashAlgorithmName.MD5,
        _ => throw new InvalidOperationException("Unsupported hash " + HashName),
    };

    /// <summary>The output length of a supported <c>hashAlgorithm</c> value, or null when it is not supported.</summary>
    public static int? HashSizeOf(string name) => name switch
    {
        "SHA1" => 20,
        "SHA256" => 32,
        "SHA384" => 48,
        "SHA512" => 64,
        "MD5" => 16,
        _ => null,
    };

    /// <summary>The <c>cipherChaining</c> value.</summary>
    public string Chaining => Cfb ? "ChainingModeCFB" : "ChainingModeCBC";
}

/// <summary>
/// OOXML Agile Encryption (per [MS-OFFCRYPTO] §2.3.4.10-15). Encrypts an entire OOXML package
/// (zip blob) as one opaque encrypted stream, with metadata describing the parameters.
///
/// The scheme in summary:
///
///   1. Generate random salt + key.
///   2. Derive intermediate key from password via a PBKDF2-style iterated hash
///      (100,000 iterations default — see <see cref="DefaultSpinCount"/>).
///   3. Use intermediate key to encrypt the actual content key (key encryption).
///   4. Use the content key to AES encrypt the package, with per-segment IVs derived
///      from a "block key" hash.
///   5. Generate two verifier blocks for password verification (separate from the content).
///   6. Generate an HMAC over the encrypted content for integrity.
///
/// Decrypting reverses all of this and verifies both the verifier and the HMAC.
///
/// <para>Decryption follows the algorithms the file declares (<see cref="Params.KeyData"/> and
/// <see cref="Params.Password"/>): AES-128, AES-192 or AES-256; SHA-1, SHA-256, SHA-384, SHA-512 or MD5; CBC or CFB
/// chaining. Office 2010 writes AES-128 with SHA-1, Office 2013 and later AES-256 with SHA-512. The public writers
/// always write <see cref="AgileAlgorithm.Default"/> (AES-256, SHA-512, CBC).</para>
/// </summary>
internal static class AgileEncryption
{
    // Spec-defined "block keys" — single-byte sequences used to derive per-purpose keys.
    // See [MS-OFFCRYPTO] §2.3.4.13.
    private static readonly byte[] BlockKey_VerifierHashInput      = new byte[] { 0xfe, 0xa7, 0xd2, 0x76, 0x3b, 0x4b, 0x9e, 0x79 };
    private static readonly byte[] BlockKey_VerifierHashValue      = new byte[] { 0xd7, 0xaa, 0x0f, 0x6d, 0x30, 0x61, 0x34, 0x4e };
    private static readonly byte[] BlockKey_EncryptedKeyValue      = new byte[] { 0x14, 0x6e, 0x0b, 0xe7, 0xab, 0xac, 0xd0, 0xd6 };
    private static readonly byte[] BlockKey_DataIntegrityHmacKey   = new byte[] { 0x5f, 0xb2, 0xad, 0x01, 0x0c, 0xb9, 0xe1, 0xf6 };
    private static readonly byte[] BlockKey_DataIntegrityHmacValue = new byte[] { 0xa0, 0x67, 0x7f, 0x02, 0xb2, 0x2c, 0x84, 0x33 };

    public const int DefaultSpinCount = 100_000;
    public const int SaltSize = 16;       // bytes, as written
    public const int KeySize = 32;        // 256-bit AES, as written
    public const int BlockSize = AgileAlgorithm.BlockSize;
    public const int HashSize = 64;       // SHA-512 output, as written

    private const int SegmentSize = 4096;

    /// <summary>
    /// Parameters of an agile-encrypted package. Used both for writing (output of Encrypt)
    /// and reading (input to Decrypt).
    /// </summary>
    public sealed class Params
    {
        public byte[] KeySalt = Array.Empty<byte>();
        public byte[] EncryptedKeyValue = Array.Empty<byte>();
        public byte[] VerifierSalt = Array.Empty<byte>();
        public byte[] EncryptedVerifierHashInput = Array.Empty<byte>();
        public byte[] EncryptedVerifierHashValue = Array.Empty<byte>();
        public byte[] EncryptedHmacKey = Array.Empty<byte>();
        public byte[] EncryptedHmacValue = Array.Empty<byte>();
        public int SpinCount = DefaultSpinCount;
        public long DataSize;
        /// <summary>The keyData element's algorithms: the content key, the IVs and the integrity HMAC.</summary>
        public AgileAlgorithm KeyData = AgileAlgorithm.Default;
        /// <summary>The password key encryptor's algorithms: the key derivation and the verifier.</summary>
        public AgileAlgorithm Password = AgileAlgorithm.Default;
    }

    // ---- Encryption ----------------------------------------------------------------

    /// <summary>
    /// Encrypts <paramref name="plaintextPackage"/> (the unencrypted zip bytes of an xlsx) into
    /// <paramref name="output"/>. Returns the parameter block needed to construct the
    /// EncryptionInfo XML stream.
    /// </summary>
    public static Params Encrypt(byte[] plaintextPackage, string password, Stream output, int spinCount = DefaultSpinCount)
    {
        using var ms = new MemoryStream(plaintextPackage, writable: false);
        return Encrypt(ms, plaintextPackage.Length, password, output, spinCount);
    }

    /// <summary>
    /// Stream-based encryption: reads the plaintext package from <paramref name="plaintext"/>
    /// (exactly <paramref name="length"/> bytes from the current position) and writes the
    /// encrypted stream to <paramref name="output"/>. The plaintext is processed in
    /// 4096-byte segments and is never fully resident in memory, and the integrity HMAC is
    /// computed incrementally while writing — <paramref name="output"/> does not need to be
    /// seekable.
    /// </summary>
    public static Params Encrypt(Stream plaintext, long length, string password, Stream output, int spinCount = DefaultSpinCount)
        => Encrypt(plaintext, length, password, output, spinCount, CancellationToken.None);

    /// <summary>
    /// As <see cref="Encrypt(Stream, long, string, Stream, int)"/>, observing
    /// <paramref name="cancellationToken"/> inside the key-derivation loop (checked every
    /// <see cref="CancellationCheckInterval"/> iterations). Content encryption itself is
    /// linear in the package size and not interrupted.
    /// </summary>
    public static Params Encrypt(Stream plaintext, long length, string password, Stream output, int spinCount,
        CancellationToken cancellationToken)
        => Encrypt(plaintext, length, password, output, spinCount, AgileAlgorithm.Default, AgileAlgorithm.Default, cancellationToken);

    /// <summary>
    /// Encrypts with the given algorithms. The library writers use <see cref="AgileAlgorithm.Default"/> for both;
    /// the other combinations exist so the decryption of every declared combination can be tested (Office 2010's
    /// AES-128 with SHA-1, for one).
    /// </summary>
    internal static Params Encrypt(Stream plaintext, long length, string password, Stream output, int spinCount,
        AgileAlgorithm keyData, AgileAlgorithm passwordAlgorithm, CancellationToken cancellationToken)
    {
        if (spinCount < 1) throw new ArgumentOutOfRangeException(nameof(spinCount));
        if (length < 0 || length > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(length), "Encrypted packages are limited to 2 GB.");

        // 1. Generate random material.
        var keySalt = RandomBytes(keyData.SaltSize);
        var contentKey = RandomBytes(keyData.KeyBytes);
        var verifierSalt = RandomBytes(passwordAlgorithm.SaltSize);
        var hmacKey = RandomBytes(keyData.HashSize);
        var verifierHashInput = RandomBytes(passwordAlgorithm.SaltSize);  // the verifier secret is saltSize bytes

        // 2. Encrypt the content key with a key derived from the password.
        //    Per spec, this uses the VERIFIER salt (the salt from the password keyEncryptor element),
        //    NOT the keyData salt. The verifier salt is used for both the password→key derivation
        //    and the IV.
        //    The iterated hash depends only on (password, verifier salt, spin count), so it is
        //    computed ONCE and finalised per block key — identical output to deriving each
        //    key separately, at a third of the cost.
        var pw = passwordAlgorithm;
        var baseHash = DeriveBaseHash(password, verifierSalt, spinCount, pw, cancellationToken);
        var verifierIv = SaltIv(verifierSalt);
        var encryptedKeyValue = Encrypt(Pad(contentKey), FinalizeKey(baseHash, BlockKey_EncryptedKeyValue, pw), verifierIv, pw.Cfb);

        // 3. Encrypt the verifier blocks (used to validate password without decrypting content).
        var encVerHashInput = Encrypt(Pad(verifierHashInput), FinalizeKey(baseHash, BlockKey_VerifierHashInput, pw), verifierIv, pw.Cfb);
        var encVerHashValue = Encrypt(Pad(HashOf(pw, verifierHashInput)), FinalizeKey(baseHash, BlockKey_VerifierHashValue, pw), verifierIv, pw.Cfb);
        cancellationToken.ThrowIfCancellationRequested();

        // 4. Stream-encrypt the package, prefixed by an 8-byte little-endian length, while
        //    feeding every written byte into the integrity HMAC ([MS-OFFCRYPTO] §2.3.4.14
        //    HMACs the encrypted stream segment including the length prefix).
        using var hmac = IncrementalHash.CreateHMAC(keyData.Hash, hmacKey);

        var prefix = new byte[8];
        WriteUInt64LE(prefix, (ulong)length);
        output.Write(prefix, 0, 8);
        hmac.AppendData(prefix);

        EncryptDataInSegments(plaintext, length, contentKey, keySalt, keyData, output, hmac);
        var hmacValue = hmac.GetHashAndReset();

        var encryptedHmacKey = Encrypt(Pad(hmacKey), contentKey, DeriveIv(keySalt, BlockKey_DataIntegrityHmacKey, keyData), keyData.Cfb);
        var encryptedHmacValue = Encrypt(Pad(hmacValue), contentKey, DeriveIv(keySalt, BlockKey_DataIntegrityHmacValue, keyData), keyData.Cfb);

        return new Params
        {
            KeySalt = keySalt,
            EncryptedKeyValue = encryptedKeyValue,
            VerifierSalt = verifierSalt,
            EncryptedVerifierHashInput = encVerHashInput,
            EncryptedVerifierHashValue = encVerHashValue,
            EncryptedHmacKey = encryptedHmacKey,
            EncryptedHmacValue = encryptedHmacValue,
            SpinCount = spinCount,
            DataSize = length,
            KeyData = keyData,
            Password = passwordAlgorithm,
        };
    }

    // ---- Decryption ----------------------------------------------------------------

    /// <summary>
    /// Decrypts the encrypted package stream and returns the plaintext bytes (the xlsx zip).
    /// Throws <see cref="UnauthorizedAccessException"/> if the password is wrong.
    /// </summary>
    public static byte[] Decrypt(Stream input, string password, Params p)
        => Decrypt(input, password, p, CancellationToken.None);

    /// <summary>
    /// As <see cref="Decrypt(Stream, string, Params)"/>, observing <paramref name="cancellationToken"/>
    /// inside the key-derivation loop (checked every <see cref="CancellationCheckInterval"/>
    /// iterations). Throws <see cref="OperationCanceledException"/> when cancelled.
    /// </summary>
    public static byte[] Decrypt(Stream input, string password, Params p, CancellationToken cancellationToken)
    {
        var pw = p.Password;
        var kd = p.KeyData;

        // The verifier keys and the key-encryption key all derive from the same iterated hash
        // of (password, verifier salt, spin count): compute it once, finalise per block key.
        var baseHash = DeriveBaseHash(password, p.VerifierSalt, p.SpinCount, pw, cancellationToken);

        // 1. Verify the password by decrypting the verifier blocks.
        if (!VerifyPasswordWithBase(baseHash, p))
            throw new UnauthorizedAccessException("Incorrect password.");

        // 2. Re-derive the content key from the password, honoring the file's spin count.
        //    Uses the VERIFIER salt (not key salt). The content key is keyData's length.
        var contentKey = TrimTo(Decrypt(p.EncryptedKeyValue, FinalizeKey(baseHash, BlockKey_EncryptedKeyValue, pw), SaltIv(p.VerifierSalt), pw.Cfb),
            kd.KeyBytes);
        cancellationToken.ThrowIfCancellationRequested();

        // 3. Read the encrypted segment (8-byte length prefix + encrypted blocks) so we can
        //    HMAC it exactly as written before decrypting anything.
        using var ms = new MemoryStream();
        input.CopyTo(ms);
        var encryptedSegment = ms.ToArray();
        if (encryptedSegment.Length < 8)
            throw new InvalidDataException("Encrypted package is truncated.");

        // 4. Verify the data-integrity HMAC ([MS-OFFCRYPTO] §2.3.4.14) when the file carries
        //    one. The stored HMAC key/value are encrypted with the content key and
        //    block-key-derived IVs; decrypt both, recompute, and compare in constant time.
        //    A failed check means the ciphertext was tampered with or corrupted in transit.
        if (p.EncryptedHmacKey.Length > 0 && p.EncryptedHmacValue.Length > 0)
        {
            var hmacKey = TrimTo(Decrypt(p.EncryptedHmacKey, contentKey, DeriveIv(p.KeySalt, BlockKey_DataIntegrityHmacKey, kd), kd.Cfb), kd.HashSize);
            var expected = TrimTo(Decrypt(p.EncryptedHmacValue, contentKey, DeriveIv(p.KeySalt, BlockKey_DataIntegrityHmacValue, kd), kd.Cfb), kd.HashSize);
            var actual = CryptographicOperations.HmacData(kd.Hash, hmacKey, encryptedSegment);
            if (!CryptographicOperations.FixedTimeEquals(actual, expected))
                throw new InvalidDataException(
                    "Encrypted package failed its integrity check (HMAC mismatch). The file is corrupted or has been tampered with.");
        }

        // 5. Read the 8-byte length prefix.
        var declaredLength = ReadUInt64LE(encryptedSegment);
        if (declaredLength > int.MaxValue)
            throw new InvalidDataException("Encrypted package declares an unreasonable size.");
        // S2 (Slides review): the plaintext is never longer than the ciphertext after the prefix (each 4,096-byte
        // segment is padded up to the AES block). Without dataIntegrity these 8 bytes are not authenticated, so check
        // them against the data before allocating, instead of allocating up to 2 GiB first.
        if ((long)declaredLength > encryptedSegment.Length - 8L)
            throw new InvalidDataException("Encrypted package is shorter than expected.");

        // 6. Decrypt segment by segment (the segments follow the 8-byte prefix).
        return DecryptDataInSegments(encryptedSegment, 8, contentKey, p.KeySalt, kd, (int)declaredLength);
    }

    /// <summary>Returns the first <paramref name="len"/> bytes of <paramref name="data"/> (zero-padded if shorter).</summary>
    private static byte[] TrimTo(byte[] data, int len)
    {
        var result = new byte[len];
        Array.Copy(data, 0, result, 0, Math.Min(len, data.Length));
        return result;
    }

    /// <summary>Returns true iff the password can decrypt the verifier hash.</summary>
    public static bool VerifyPassword(string password, Params p)
        => VerifyPassword(password, p, CancellationToken.None);

    /// <summary>
    /// As <see cref="VerifyPassword(string, Params)"/>, observing <paramref name="cancellationToken"/>.
    /// Cancellation surfaces as <see cref="OperationCanceledException"/> — never as "wrong password".
    /// </summary>
    public static bool VerifyPassword(string password, Params p, CancellationToken cancellationToken)
        => VerifyPasswordWithBase(DeriveBaseHash(password, p.VerifierSalt, p.SpinCount, p.Password, cancellationToken), p);

    private static bool VerifyPasswordWithBase(byte[] baseHash, Params p)
    {
        var pw = p.Password;
        try
        {
            var iv = SaltIv(p.VerifierSalt);
            // The verifier secret is saltSize bytes ([MS-OFFCRYPTO] §2.3.4.13); its hash is hashSize bytes.
            var hashInput = Decrypt(p.EncryptedVerifierHashInput, FinalizeKey(baseHash, BlockKey_VerifierHashInput, pw), iv, pw.Cfb);
            if (hashInput.Length < pw.SaltSize) return false;
            var expectedHashValue = Decrypt(p.EncryptedVerifierHashValue, FinalizeKey(baseHash, BlockKey_VerifierHashValue, pw), iv, pw.Cfb);
            if (expectedHashValue.Length < pw.HashSize) return false;
            var computed = HashOf(pw, hashInput.AsSpan(0, pw.SaltSize));
            return CryptographicOperations.FixedTimeEquals(computed, expectedHashValue.AsSpan(0, pw.HashSize));
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    // ---- Internal: key derivation --------------------------------------------------

    /// <summary>
    /// Key-derivation loop iterations between cancellation checks. A check is a volatile read;
    /// at ~400,000 SHA-512 rounds per second this bounds cancellation latency to ~10 ms.
    /// </summary>
    public const int CancellationCheckInterval = 4096;

    /// <summary>
    /// Test seam (D-466): when set on the current async flow, <see cref="DeriveBaseHash"/> calls it at every
    /// cancellation check, with the round index (0, 4096, 8192, …), just before it observes the token. A test can
    /// then cancel its token at a known round and prove that cancellation lands inside the spin loop, on any CPU
    /// speed, with no timer. <see cref="AsyncLocal{T}"/> keeps it to the flow that set it: parallel tests and other
    /// callers never see it. Null (the default) everywhere outside tests; the library never sets it.
    /// </summary>
    internal static readonly AsyncLocal<Action<int>?> SpinCheckHook = new();

    /// <summary>
    /// Steps 1–2 of §2.3.4.11: H_0 = H(salt || password), then spinCount rounds of
    /// H_n = H(n_LE || H_{n-1}), with the password key encryptor's hash. Independent of the block key, so callers
    /// deriving several keys from one password+salt compute it once. Observes
    /// <paramref name="ct"/> every <see cref="CancellationCheckInterval"/> rounds.
    /// </summary>
    private static byte[] DeriveBaseHash(string password, byte[] salt, int spinCount, AgileAlgorithm alg, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var h = IncrementalHash.CreateHash(alg.Hash);

        // Step 1: H_0 = H(salt || password_utf16le)
        h.AppendData(salt);
        h.AppendData(Encoding.Unicode.GetBytes(password));
        var hash = h.GetHashAndReset();

        // Step 2: H_n = H(iteration_index_LE || H_{n-1})  for n = 0..spinCount-1
        //         NOTE THE ORDER: iteration counter goes FIRST, hash second.
        //         This differs from the sheet-protection hash where the order is reversed.
        var buf = new byte[4 + hash.Length];
        for (int i = 0; i < spinCount; i++)
        {
            if ((i & (CancellationCheckInterval - 1)) == 0)
            {
                SpinCheckHook.Value?.Invoke(i);
                ct.ThrowIfCancellationRequested();
            }
            buf[0] = (byte)i;
            buf[1] = (byte)(i >> 8);
            buf[2] = (byte)(i >> 16);
            buf[3] = (byte)(i >> 24);
            Buffer.BlockCopy(hash, 0, buf, 4, hash.Length);
            h.AppendData(buf);
            if (!h.TryGetHashAndReset(hash, out _)) throw new CryptographicException("hash length");
        }
        return hash;
    }

    /// <summary>
    /// Steps 3–4 of §2.3.4.11: H(H_spinCount || blockKey), truncated to the password key's keyBits, or padded with
    /// 0x36 when the hash is shorter (SHA-1's 20 bytes for AES-192 or AES-256, MD5's 16 for either).
    /// </summary>
    private static byte[] FinalizeKey(byte[] baseHash, byte[] blockKey, AgileAlgorithm alg)
    {
        using var h = IncrementalHash.CreateHash(alg.Hash);
        h.AppendData(baseHash);
        h.AppendData(blockKey);
        return FitWith36(h.GetHashAndReset(), alg.KeyBytes);
    }

    /// <summary>
    /// An IV from a salt alone (the password key's verifier and key blocks, §2.3.4.12 with no block key): the salt,
    /// truncated to the block size or padded with 0x36.
    /// </summary>
    private static byte[] SaltIv(byte[] salt) => FitWith36(salt, BlockSize);

    /// <summary>An IV from H(salt || blockKey) with keyData's hash (§2.3.4.12), truncated or padded with 0x36.</summary>
    private static byte[] DeriveIv(byte[] salt, byte[] blockKey, AgileAlgorithm alg)
    {
        using var h = IncrementalHash.CreateHash(alg.Hash);
        h.AppendData(salt);
        h.AppendData(blockKey);
        return FitWith36(h.GetHashAndReset(), BlockSize);
    }

    private static byte[] FitWith36(byte[] material, int length)
    {
        var r = new byte[length];
        int n = Math.Min(length, material.Length);
        Array.Copy(material, r, n);
        for (int i = n; i < length; i++) r[i] = 0x36;
        return r;
    }

    private static byte[] HashOf(AgileAlgorithm alg, ReadOnlySpan<byte> data)
    {
        using var h = IncrementalHash.CreateHash(alg.Hash);
        h.AppendData(data);
        return h.GetHashAndReset();
    }

    // ---- Internal: segment-by-segment content encryption -------------------------

    /// <summary>
    /// Encrypts the package in 4096-byte segments read from a stream. Each segment is
    /// encrypted with a per-segment IV (H(keySalt || segmentIndex_LE), truncated to the block),
    /// written to <paramref name="output"/>, and fed into <paramref name="hmac"/> so the integrity
    /// hash is computed without buffering or re-reading the encrypted data.
    /// </summary>
    private static void EncryptDataInSegments(Stream plaintext, long length, byte[] contentKey, byte[] keySalt,
        AgileAlgorithm alg, Stream output, IncrementalHash hmac)
    {
        var chunk = new byte[SegmentSize];
        int segmentIndex = 0;
        long remaining = length;
        using var aes = Aes.Create();
        aes.Key = contentKey;

        while (remaining > 0)
        {
            int chunkLen = (int)Math.Min(SegmentSize, remaining);
            plaintext.ReadExactly(chunk, 0, chunkLen);

            // Pad the chunk to a multiple of the block size with zero bytes (NOT PKCS7), as the spec says.
            int paddedLen = (chunkLen + BlockSize - 1) / BlockSize * BlockSize;
            var paddedChunk = new byte[paddedLen];
            Array.Copy(chunk, 0, paddedChunk, 0, chunkLen);

            var iv = SegmentIv(keySalt, segmentIndex, alg);
            var encChunk = alg.Cfb ? aes.EncryptCfb(paddedChunk, iv, PaddingMode.None, 8) : aes.EncryptCbc(paddedChunk, iv, PaddingMode.None);
            output.Write(encChunk, 0, encChunk.Length);
            hmac.AppendData(encChunk);

            remaining -= chunkLen;
            segmentIndex++;
        }
    }

    private static byte[] DecryptDataInSegments(byte[] data, int offset, byte[] contentKey, byte[] keySalt, AgileAlgorithm alg, int totalPlaintextSize)
    {
        var output = new byte[totalPlaintextSize];
        using var aes = Aes.Create();
        aes.Key = contentKey;

        int segmentIndex = 0;
        int encOffset = offset;
        int plainOffset = 0;
        var plain = new byte[SegmentSize];

        while (plainOffset < totalPlaintextSize)
        {
            int chunkLen = Math.Min(SegmentSize, totalPlaintextSize - plainOffset);
            int paddedLen = (chunkLen + BlockSize - 1) / BlockSize * BlockSize;

            if (encOffset + paddedLen > data.Length)
                throw new InvalidDataException("Encrypted package is shorter than expected.");

            var iv = SegmentIv(keySalt, segmentIndex, alg);
            var src = new ReadOnlySpan<byte>(data, encOffset, paddedLen);
            int n = alg.Cfb ? aes.DecryptCfb(src, iv, plain, PaddingMode.None, 8) : aes.DecryptCbc(src, iv, plain, PaddingMode.None);
            if (n < chunkLen) throw new InvalidDataException("Encrypted package is shorter than expected.");

            Array.Copy(plain, 0, output, plainOffset, chunkLen);

            plainOffset += chunkLen;
            encOffset += paddedLen;
            segmentIndex++;
        }

        return output;
    }

    private static byte[] SegmentIv(byte[] keySalt, int segmentIndex, AgileAlgorithm alg)
    {
        var index = new byte[4];
        index[0] = (byte)segmentIndex;
        index[1] = (byte)(segmentIndex >> 8);
        index[2] = (byte)(segmentIndex >> 16);
        index[3] = (byte)(segmentIndex >> 24);
        return DeriveIv(keySalt, index, alg);
    }

    // ---- AES helpers ---------------------------------------------------------------

    /// <summary>Zero-pads to the block size: every encrypted value is padded this way, never with PKCS7 (§2.3.4.13-15).</summary>
    private static byte[] Pad(byte[] data)
    {
        int paddedLen = (data.Length + BlockSize - 1) / BlockSize * BlockSize;
        if (paddedLen == data.Length) return data;
        var aligned = new byte[paddedLen];
        Array.Copy(data, aligned, data.Length);
        return aligned;
    }

    /// <summary>AES with no padding, in CBC or in CFB with 8-bit feedback; the key's length picks AES-128, 192 or 256.</summary>
    private static byte[] Encrypt(byte[] data, byte[] key, byte[] iv, bool cfb)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return cfb ? aes.EncryptCfb(data, iv, PaddingMode.None, 8) : aes.EncryptCbc(data, iv, PaddingMode.None);
    }

    /// <summary>
    /// AES decrypt with no padding. A value that is not a whole number of blocks cannot be CBC data;
    /// <see cref="CryptographicException"/> from the BCL is what a wrong length gives.
    /// </summary>
    private static byte[] Decrypt(byte[] data, byte[] key, byte[] iv, bool cfb)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return cfb ? aes.DecryptCfb(data, iv, PaddingMode.None, 8) : aes.DecryptCbc(data, iv, PaddingMode.None);
    }

    // ---- Misc ---------------------------------------------------------------------

    private static byte[] RandomBytes(int length)
    {
        var b = new byte[length];
        RandomNumberGenerator.Fill(b);
        return b;
    }

    private static void WriteUInt64LE(byte[] b, ulong value)
    {
        for (int i = 0; i < 8; i++) b[i] = (byte)(value >> (8 * i));
    }

    private static ulong ReadUInt64LE(byte[] b)
    {
        ulong v = 0;
        for (int i = 7; i >= 0; i--) v = (v << 8) | b[i];
        return v;
    }
}

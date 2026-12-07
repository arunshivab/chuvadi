using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Chuvadi.Internal.Crypto.Binary;

/// <summary>The legacy Office binary encryption schemes this piece reads.</summary>
internal enum OfficeBinaryEncryptionKind
{
    /// <summary>Office binary document RC4 encryption (MS-OFFCRYPTO 2.3.6): MD5, 40-bit, written by Office 97–2000. Version 1.1.</summary>
    Rc4 = 1,
    /// <summary>Office binary document RC4 CryptoAPI encryption (MS-OFFCRYPTO 2.3.5): SHA-1, 40 to 128-bit. Version 2.2, 3.2 or 4.2.</summary>
    Rc4CryptoApi,
}

/// <summary>Why an encryption header was refused.</summary>
internal enum OfficeBinaryEncryptionError
{
    /// <summary>The header is shorter than its own fields say.</summary>
    Truncated = 1,
    /// <summary>A field breaks MS-OFFCRYPTO (sizes, salt size, verifier hash size, key size).</summary>
    InvalidHeader,
    /// <summary>A valid header for something not handled here: another version (XOR obfuscation, ECMA-376), algorithm or hash.</summary>
    Unsupported,
}

/// <summary>An encryption header that cannot be used. Internal: callers map it to their own public exceptions.</summary>
internal sealed class OfficeBinaryEncryptionException : Exception
{
    public OfficeBinaryEncryptionException(OfficeBinaryEncryptionError error, string message) : base(message) => Error = error;
    public OfficeBinaryEncryptionError Error { get; }
}

/// <summary>
/// A parsed RC4 or RC4 CryptoAPI encryption header (MS-OFFCRYPTO 2.3.6.1 and 2.3.5.1), as .doc keeps in its table
/// stream, .xls in FILEPASS, and .ppt in CryptSession10Container. Values are as stored.
/// </summary>
internal sealed class OfficeBinaryEncryptionInfo
{
    public const uint AlgRc4 = 0x6801;
    public const uint AlgHashSha1 = 0x8004;
    public const uint FlagCryptoApi = 0x04;
    public const uint FlagDocProps = 0x08;

    private OfficeBinaryEncryptionInfo() { }

    public OfficeBinaryEncryptionKind Kind { get; private init; }
    public ushort VersionMajor { get; private init; }
    public ushort VersionMinor { get; private init; }

    /// <summary>CryptoAPI only: the EncryptionHeader flags (fCryptoAPI 0x04, fDocProps 0x08: document properties not encrypted).</summary>
    public uint Flags { get; private init; }
    public uint AlgId { get; private init; }
    public uint AlgIdHash { get; private init; }

    /// <summary>The key size in bits (a stored 0 is read as 40, as MS-OFFCRYPTO 2.3.5.1 says). RC4 (2.3.6) is always 40.</summary>
    public int KeySizeBits { get; private init; }
    public uint ProviderType { get; private init; }

    /// <summary>CryptoAPI only: the CSP name, without its terminator.</summary>
    public string CspName { get; private init; } = "";

    public byte[] Salt { get; private init; } = Array.Empty<byte>();
    public byte[] EncryptedVerifier { get; private init; } = Array.Empty<byte>();
    public byte[] EncryptedVerifierHash { get; private init; } = Array.Empty<byte>();

    /// <summary>The bytes the header took (a .doc table stream's lKey; what follows in a FILEPASS record).</summary>
    public int Length { get; private init; }

    /// <summary>True when the fDocProps flag says the document properties are not encrypted (CryptoAPI only).</summary>
    public bool DocumentPropertiesInClear => (Flags & FlagDocProps) != 0;

    /// <summary>Parses the header at the start of <paramref name="data"/> (trailing bytes are left alone).</summary>
    public static OfficeBinaryEncryptionInfo Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4) throw Truncated();
        ushort major = BinaryPrimitives.ReadUInt16LittleEndian(data);
        ushort minor = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(2));

        if (major == 1 && minor == 1)
        {
            if (data.Length < 4 + 48) throw Truncated();
            return new OfficeBinaryEncryptionInfo
            {
                Kind = OfficeBinaryEncryptionKind.Rc4,
                VersionMajor = major,
                VersionMinor = minor,
                AlgId = AlgRc4,
                KeySizeBits = 40,
                Salt = data.Slice(4, 16).ToArray(),
                EncryptedVerifier = data.Slice(20, 16).ToArray(),
                EncryptedVerifierHash = data.Slice(36, 16).ToArray(),
                Length = 52,
            };
        }

        if (major is 2 or 3 or 4 && minor == 2)
        {
            if (data.Length < 12) throw Truncated();
            // data[4..8] is a copy of EncryptionHeader.Flags; MS-OFFCRYPTO calls it a copy, and it is not checked.
            uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(8));
            if (headerSize < 32 || headerSize > 1024)
                throw new OfficeBinaryEncryptionException(OfficeBinaryEncryptionError.InvalidHeader, "The encryption header size " + headerSize + " is out of range.");
            if (data.Length < 12 + headerSize) throw Truncated();
            var h = data.Slice(12, (int)headerSize);
            uint flags = BinaryPrimitives.ReadUInt32LittleEndian(h);
            uint sizeExtra = BinaryPrimitives.ReadUInt32LittleEndian(h.Slice(4));
            uint algId = BinaryPrimitives.ReadUInt32LittleEndian(h.Slice(8));
            uint algIdHash = BinaryPrimitives.ReadUInt32LittleEndian(h.Slice(12));
            uint keySize = BinaryPrimitives.ReadUInt32LittleEndian(h.Slice(16));
            uint provider = BinaryPrimitives.ReadUInt32LittleEndian(h.Slice(20));
            var cspBytes = h.Slice(32);
            int nul = -1;
            for (int i = 0; i + 1 < cspBytes.Length; i += 2)
                if (cspBytes[i] == 0 && cspBytes[i + 1] == 0) { nul = i; break; }
            string csp = Encoding.Unicode.GetString(cspBytes.Slice(0, nul >= 0 ? nul : cspBytes.Length & ~1));

            if ((flags & 0x20) != 0 || algId != AlgRc4)
                throw new OfficeBinaryEncryptionException(OfficeBinaryEncryptionError.Unsupported, "Encryption algorithm 0x" + algId.ToString("X") + " is not RC4 CryptoAPI.");
            if (algIdHash != AlgHashSha1 && algIdHash != 0)
                throw new OfficeBinaryEncryptionException(OfficeBinaryEncryptionError.Unsupported, "Hash algorithm 0x" + algIdHash.ToString("X") + " is not SHA-1.");
            if (sizeExtra != 0)
                throw new OfficeBinaryEncryptionException(OfficeBinaryEncryptionError.InvalidHeader, "SizeExtra is not 0.");
            int bits = keySize == 0 ? 40 : (int)Math.Min(keySize, int.MaxValue);
            if (bits < 40 || bits > 128 || bits % 8 != 0)
                throw new OfficeBinaryEncryptionException(OfficeBinaryEncryptionError.InvalidHeader, "Key size " + keySize + " bits is not 40 to 128 in steps of 8.");

            var v = data.Slice(12 + (int)headerSize);
            if (v.Length < 4) throw Truncated();
            uint saltSize = BinaryPrimitives.ReadUInt32LittleEndian(v);
            if (saltSize != 16)
                throw new OfficeBinaryEncryptionException(OfficeBinaryEncryptionError.InvalidHeader, "Salt size " + saltSize + " is not 16.");
            if (v.Length < 4 + 16 + 16 + 4) throw Truncated();
            uint hashSize = BinaryPrimitives.ReadUInt32LittleEndian(v.Slice(36));
            if (hashSize != 20)
                throw new OfficeBinaryEncryptionException(OfficeBinaryEncryptionError.InvalidHeader, "Verifier hash size " + hashSize + " is not 20 (SHA-1).");
            if (v.Length < 40 + 20) throw Truncated();
            return new OfficeBinaryEncryptionInfo
            {
                Kind = OfficeBinaryEncryptionKind.Rc4CryptoApi,
                VersionMajor = major,
                VersionMinor = minor,
                Flags = flags,
                AlgId = algId,
                AlgIdHash = algIdHash,
                KeySizeBits = bits,
                ProviderType = provider,
                CspName = csp,
                Salt = v.Slice(4, 16).ToArray(),
                EncryptedVerifier = v.Slice(20, 16).ToArray(),
                EncryptedVerifierHash = v.Slice(40, 20).ToArray(),
                Length = 12 + (int)headerSize + 60,
            };
        }

        throw new OfficeBinaryEncryptionException(OfficeBinaryEncryptionError.Unsupported,
            "Encryption version " + major + "." + minor + " is not RC4 (1.1) or RC4 CryptoAPI (2.2, 3.2, 4.2).");
    }

    private static OfficeBinaryEncryptionException Truncated() =>
        new(OfficeBinaryEncryptionError.Truncated, "The encryption header is cut off.");
}

/// <summary>
/// Decrypts data encrypted with Office binary RC4 or RC4 CryptoAPI. The key changes every block; which bytes are
/// encrypted, and the block size or block numbers, are the format's (.doc and .xls: by stream offset, 512 and 1,024
/// bytes; .ppt: per persist object). Not thread-safe; dispose to clear the key material.
/// </summary>
internal sealed class OfficeBinaryDecryptor : IDisposable
{
    /// <summary>MS-OFFCRYPTO's password limit.</summary>
    public const int MaxPasswordLength = 255;

    private readonly OfficeBinaryEncryptionKind _kind;
    private readonly int _keyBytes;
    private readonly bool _pad40;
    private byte[] _base;  // RC4: the first 5 bytes of H1. CryptoAPI: H0.
    private bool _disposed;

    private OfficeBinaryDecryptor(OfficeBinaryEncryptionInfo info, byte[] baseHash)
    {
        _kind = info.Kind;
        _base = baseHash;
        _keyBytes = info.KeySizeBits / 8;
        _pad40 = info.Kind == OfficeBinaryEncryptionKind.Rc4CryptoApi && info.KeySizeBits == 40;
    }

    public OfficeBinaryEncryptionKind Kind => _kind;

    /// <summary>
    /// Derives the key from <paramref name="password"/> and checks it against the header's verifier. False for a wrong
    /// password. The password is used exactly as given, as UTF-16 (truncation rules, such as Word's 15 characters, are the
    /// caller's). Throws <see cref="ArgumentException"/> above 255 characters.
    /// </summary>
    public static bool TryCreate(OfficeBinaryEncryptionInfo info, string password, out OfficeBinaryDecryptor? decryptor)
    {
        if (info is null) throw new ArgumentNullException(nameof(info));
        if (password is null) throw new ArgumentNullException(nameof(password));
        if (password.Length > MaxPasswordLength)
            throw new ArgumentException("The password is longer than 255 characters.", nameof(password));
        byte[] pw = Encoding.Unicode.GetBytes(password);
        byte[] baseHash;
        try
        {
            if (info.Kind == OfficeBinaryEncryptionKind.Rc4)
            {
                byte[] h0 = MD5.HashData(pw);
                var buf = new byte[21 * 16];
                for (int i = 0; i < 16; i++)
                {
                    h0.AsSpan(0, 5).CopyTo(buf.AsSpan(i * 21));
                    info.Salt.CopyTo(buf.AsSpan(i * 21 + 5));
                }
                byte[] h1 = MD5.HashData(buf);
                baseHash = h1.AsSpan(0, 5).ToArray();
                CryptographicOperations.ZeroMemory(h0);
                CryptographicOperations.ZeroMemory(h1);
                CryptographicOperations.ZeroMemory(buf);
            }
            else
            {
                var buf = new byte[info.Salt.Length + pw.Length];
                info.Salt.CopyTo(buf, 0);
                pw.CopyTo(buf, info.Salt.Length);
                baseHash = SHA1.HashData(buf);
                CryptographicOperations.ZeroMemory(buf);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pw);
        }

        var d = new OfficeBinaryDecryptor(info, baseHash);
        // Verifier and its hash are decrypted as one RC4 stream with block 0 (no reset between them).
        var v = new byte[info.EncryptedVerifier.Length + info.EncryptedVerifierHash.Length];
        info.EncryptedVerifier.CopyTo(v, 0);
        info.EncryptedVerifierHash.CopyTo(v, info.EncryptedVerifier.Length);
        var rc4 = d.CreateCipher(0);
        rc4.Apply(v);
        rc4.Clear();
        var verifier = v.AsSpan(0, info.EncryptedVerifier.Length);
        var hash = v.AsSpan(info.EncryptedVerifier.Length);
        byte[] expected = info.Kind == OfficeBinaryEncryptionKind.Rc4 ? MD5.HashData(verifier) : SHA1.HashData(verifier);
        bool ok = CryptographicOperations.FixedTimeEquals(expected, hash);
        CryptographicOperations.ZeroMemory(v);
        if (!ok)
        {
            d.Dispose();
            decryptor = null;
            return false;
        }
        decryptor = d;
        return true;
    }

    /// <summary>An RC4 cipher keyed for <paramref name="block"/>, at the start of its key stream.</summary>
    public Rc4 CreateCipher(uint block)
    {
        Span<byte> key = stackalloc byte[20];
        int len = DeriveKey(block, key);
        var rc4 = new Rc4(key.Slice(0, len));
        CryptographicOperations.ZeroMemory(key);
        return rc4;
    }

    /// <summary>The RC4 key for <paramref name="block"/> (16 bytes for 40-bit keys, zero-padded as Office does). The caller should clear it.</summary>
    public byte[] DeriveKey(uint block)
    {
        Span<byte> key = stackalloc byte[20];
        int len = DeriveKey(block, key);
        var copy = key.Slice(0, len).ToArray();
        CryptographicOperations.ZeroMemory(key);
        return copy;
    }

    private int DeriveKey(uint block, Span<byte> key)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(OfficeBinaryDecryptor));
        Span<byte> input = stackalloc byte[24];
        int n = _base.Length;
        _base.CopyTo(input);
        BinaryPrimitives.WriteUInt32LittleEndian(input.Slice(n), block);
        Span<byte> final = stackalloc byte[20];
        int keyLen;
        if (_kind == OfficeBinaryEncryptionKind.Rc4)
        {
            // MS-OFFCRYPTO 2.3.6.2: Hfinal = MD5(first 5 bytes of H1 + block); the key is its first 128 bits.
            MD5.HashData(input.Slice(0, n + 4), final);
            final.Slice(0, 16).CopyTo(key);
            keyLen = 16;
        }
        else
        {
            // MS-OFFCRYPTO 2.3.5.2: Hfinal = SHA-1(H0 + block); the first KeySize bits, or for 40 bits, 5 bytes and 88 zero bits.
            SHA1.HashData(input.Slice(0, n + 4), final);
            if (_pad40)
            {
                key.Slice(0, 16).Clear();
                final.Slice(0, 5).CopyTo(key);
                keyLen = 16;
            }
            else
            {
                final.Slice(0, _keyBytes).CopyTo(key);
                keyLen = _keyBytes;
            }
        }
        CryptographicOperations.ZeroMemory(final);
        CryptographicOperations.ZeroMemory(input);
        return keyLen;
    }

    /// <summary>
    /// Decrypts in place bytes that sit at <paramref name="streamOffset"/> in a stream re-keyed every
    /// <paramref name="blockSize"/> bytes (block = offset / blockSize), as .doc (512) and .xls (1,024) do. Bytes a
    /// format leaves in the clear (a .doc FIB's start, .xls record headers) are the caller's to restore afterwards;
    /// they still use up key stream.
    /// </summary>
    public void DecryptAt(Span<byte> data, long streamOffset, int blockSize)
    {
        if (streamOffset < 0) throw new ArgumentOutOfRangeException(nameof(streamOffset));
        if (blockSize <= 0) throw new ArgumentOutOfRangeException(nameof(blockSize));
        while (!data.IsEmpty)
        {
            long block = streamOffset / blockSize;
            if (block > uint.MaxValue) throw new ArgumentOutOfRangeException(nameof(streamOffset));
            int within = (int)(streamOffset % blockSize);
            int n = Math.Min(data.Length, blockSize - within);
            var rc4 = CreateCipher((uint)block);
            rc4.Skip(within);
            rc4.Apply(data.Slice(0, n));
            rc4.Clear();
            data = data.Slice(n);
            streamOffset += n;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CryptographicOperations.ZeroMemory(_base);
        _base = Array.Empty<byte>();
    }
}

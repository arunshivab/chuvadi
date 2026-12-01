using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using Chuvadi.Docs.Internal.Odf.Crypto;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Internal.Odf;

/// <summary>How one package entry is encrypted, as its <c>manifest:encryption-data</c> says.</summary>
internal sealed class OdfEntryEncryption
{
    public required string Path { get; init; }
    public long? DeclaredSize { get; init; }
    public required OdfCipher Cipher { get; init; }
    public required int KeyBytes { get; init; }
    public required byte[] Iv { get; init; }
    public required OdfStartKey StartKey { get; init; }
    public required bool StartKeyDeclared { get; init; }
    public required OdfKdf Kdf { get; init; }
    public required byte[] Salt { get; init; }
    public int Iterations { get; init; }
    public int Argon2MemoryKib { get; init; }
    public int Argon2Lanes { get; init; }
    public OdfChecksum Checksum { get; init; }
    public byte[]? ChecksumValue { get; init; }
}

internal enum OdfCipher { BlowfishCfb, AesCbc, AesGcm }
internal enum OdfStartKey { Sha1, Sha256, Sha384, Sha512 }
internal enum OdfKdf { Pbkdf2, Argon2id }
internal enum OdfChecksum { None, Sha1First1K, Sha256First1K }

/// <summary>
/// Password-protected OpenDocument files (Q-ODT1, D-436): the three kinds that exist.
/// <list type="bullet">
/// <item><b>AES-CBC, PBKDF2</b> (ODF 1.2 and later; what LibreOffice 3.5 and later write by default): each encrypted
/// entry is deflated, then AES-256-CBC encrypted (AES-128 and AES-192 are read too) with a key from PBKDF2-HMAC-SHA1
/// over a SHA-256 "start key" of the UTF-8 password, and checked by the SHA-256 of its first 1,024 decrypted bytes.</item>
/// <item><b>Blowfish CFB</b> (ODF 1.0 and 1.1; OpenOffice.org, and LibreOffice saving in ODF 1.1): Blowfish with 64-bit
/// cipher feedback, a 16-byte PBKDF2 key over a SHA-1 start key, and a SHA-1 checksum of the first 1,024 bytes. As
/// LibreOffice does, the password is also tried as Windows-1252 (StarOffice's encoding) and with StarOffice's faulty SHA-1
/// (<see cref="StarOfficeSha1"/>).</item>
/// <item><b>"Wholesome" AES-GCM, Argon2id</b> (LibreOffice 24.2 and later, experimental): the whole package is one
/// <c>encrypted-package</c> entry, AES-256-GCM encrypted (authenticated, so no checksum) with a key from Argon2id over a
/// SHA-256 start key; the decrypted, inflated bytes are an ordinary package. AES-GCM on single entries is read as well.</item>
/// </list>
/// Every cost and size is bounded before the work starts: the PBKDF2 iteration count by
/// <see cref="DocxReaderOptions.MaxSpinCount"/>, Argon2id by <see cref="DocxReaderOptions.MaxArgon2MemoryKib"/> and
/// <see cref="DocxReaderOptions.MaxArgon2Iterations"/>, the inflated part by <see cref="DocxReaderOptions.MaxPartBytes"/>,
/// <see cref="DocxReaderOptions.MaxCompressionRatio"/> and its declared size.
/// </summary>
internal sealed class OdfEncryption
{
    private const string Mf = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    private static readonly XNamespace M = Mf;
    private static readonly XNamespace LoExt = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";
    public const string WholesomeEntry = "encrypted-package";
    public const string NotSupportedPrefix = "The document's encryption is not supported: ";

    private readonly string _password;
    private readonly DocxReaderOptions _o;
    private readonly CancellationToken _ct;
    /// <summary>The start key that worked last; tried first for the next entry (every entry has its own salt).</summary>
    private byte[]? _workingStartKey;
    private bool _workingCorruptChecksum;

    public OdfEncryption(string password, DocxReaderOptions o, CancellationToken ct)
    {
        _password = password;
        _o = o;
        _ct = ct;
    }

    /// <summary>The encrypted entries the manifest lists, by path.</summary>
    public static Dictionary<string, OdfEntryEncryption> Read(XElement manifest)
    {
        var map = new Dictionary<string, OdfEntryEncryption>(StringComparer.Ordinal);
        foreach (var fe in manifest.Elements(M + "file-entry"))
        {
            if (fe.Element(M + "encryption-data") is not { } ed) continue;
            var path = (string?)fe.Attribute(M + "full-path");
            if (string.IsNullOrEmpty(path)) continue;
            map[path] = Parse(path, fe, ed);
        }
        return map;
    }

    private static OdfEntryEncryption Parse(string path, XElement fe, XElement ed)
    {
        var alg = ed.Element(M + "algorithm") ?? throw Damaged(path, "has no manifest:algorithm");
        var kd = ed.Element(M + "key-derivation") ?? throw Damaged(path, "has no manifest:key-derivation");
        var algName = (string?)alg.Attribute(M + "algorithm-name") ?? throw Damaged(path, "names no algorithm");
        (OdfCipher cipher, int keyBytes, int ivBytes) = algName switch
        {
            "Blowfish CFB" or Mf + "#blowfish" => (OdfCipher.BlowfishCfb, 16, 8),
            "http://www.w3.org/2001/04/xmlenc#aes128-cbc" => (OdfCipher.AesCbc, 16, 16),
            "http://www.w3.org/2001/04/xmlenc#aes192-cbc" => (OdfCipher.AesCbc, 24, 16),
            "http://www.w3.org/2001/04/xmlenc#aes256-cbc" => (OdfCipher.AesCbc, 32, 16),
            "http://www.w3.org/2009/xmlenc11#aes128-gcm" => (OdfCipher.AesGcm, 16, 12),
            "http://www.w3.org/2009/xmlenc11#aes192-gcm" => (OdfCipher.AesGcm, 24, 12),
            "http://www.w3.org/2009/xmlenc11#aes256-gcm" => (OdfCipher.AesGcm, 32, 12),
            _ => throw NotSupported($"the algorithm \"{Short(algName)}\" (part {Short(path)})"),
        };
        var iv = Base64(alg, "initialisation-vector", path);
        if (iv.Length != ivBytes) throw Damaged(path, $"has a {iv.Length}-byte initialisation vector; {algName} needs {ivBytes}");

        var sk = ed.Element(M + "start-key-generation");
        var skName = (string?)sk?.Attribute(M + "start-key-generation-name");
        OdfStartKey startKey = skName switch
        {
            null or "SHA1" or "http://www.w3.org/2000/09/xmldsig#sha1" => OdfStartKey.Sha1,
            // ODF 1.2 names the xmldsig URL, which W3C never defined for SHA-256; LibreOffice writes it; W3C's is xmlenc#sha256.
            "http://www.w3.org/2000/09/xmldsig#sha256" or "http://www.w3.org/2001/04/xmlenc#sha256" => OdfStartKey.Sha256,
            "http://www.w3.org/2001/04/xmldsig-more#sha384" => OdfStartKey.Sha384,
            "http://www.w3.org/2001/04/xmlenc#sha512" => OdfStartKey.Sha512,
            _ => throw NotSupported($"the start-key generation \"{Short(skName)}\" (part {Short(path)})"),
        };

        var kdName = (string?)kd.Attribute(M + "key-derivation-name") ?? throw Damaged(path, "names no key derivation");
        OdfKdf kdf = kdName switch
        {
            "PBKDF2" or Mf + "#pbkdf2" => OdfKdf.Pbkdf2,
            "urn:org:documentfoundation:names:experimental:office:manifest:argon2id" => OdfKdf.Argon2id,
            _ => throw NotSupported($"the key derivation \"{Short(kdName)}\" (part {Short(path)})"),
        };
        int declaredKey = Int(kd, M + "key-size", path, keyBytes); // Blowfish's default is 16 bytes
        if (cipher == OdfCipher.BlowfishCfb) keyBytes = declaredKey;
        else if (declaredKey != keyBytes) throw Damaged(path, $"declares a {declaredKey}-byte key for {algName}");
        if (keyBytes is < 1 or > 56) throw Damaged(path, $"declares a {keyBytes}-byte key");
        var salt = Base64(kd, "salt", path);
        if (salt.Length == 0) throw Damaged(path, "has no salt");

        var ctName = (string?)ed.Attribute(M + "checksum-type");
        OdfChecksum checksum = ctName switch
        {
            null => OdfChecksum.None,
            "SHA1/1K" or Mf + "#sha1-1k" => OdfChecksum.Sha1First1K,
            Mf + "#sha256-1k" => OdfChecksum.Sha256First1K,
            _ => throw NotSupported($"the checksum \"{Short(ctName)}\" (part {Short(path)})"),
        };
        byte[]? checksumValue = checksum == OdfChecksum.None ? null : Base64(ed, "checksum", path);
        if (checksum == OdfChecksum.None && cipher != OdfCipher.AesGcm)
            throw Damaged(path, "has no checksum, so a wrong password could not be told from a damaged file");

        long? size = (string?)fe.Attribute(M + "size") is string sz && long.TryParse(sz, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
        return new OdfEntryEncryption
        {
            Path = path,
            DeclaredSize = size,
            Cipher = cipher,
            KeyBytes = keyBytes,
            Iv = iv,
            StartKey = startKey,
            StartKeyDeclared = skName is not null,
            Kdf = kdf,
            Salt = salt,
            Iterations = kdf == OdfKdf.Pbkdf2 ? Int(kd, M + "iteration-count", path, null) : Int(kd, LoExt + "argon2-iterations", path, null),
            Argon2MemoryKib = kdf == OdfKdf.Argon2id ? Int(kd, LoExt + "argon2-memory", path, null) : 0,
            Argon2Lanes = kdf == OdfKdf.Argon2id ? Int(kd, LoExt + "argon2-lanes", path, null) : 0,
            Checksum = checksum,
            ChecksumValue = checksumValue,
        };
    }

    /// <summary>
    /// Decrypts and inflates one entry's stored bytes. A wrong password is <see cref="DocxPasswordRequiredException"/>
    /// "Incorrect password."; damage after the password checked out is <see cref="DocxFormatException"/>.
    /// </summary>
    public byte[] Decrypt(OdfEntryEncryption e, byte[] stored, ref long totalInflated)
    {
        CheckCost(e);
        byte[]? plain = null;
        foreach (var (startKey, corruptChecksum) in Candidates(e))
        {
            _ct.ThrowIfCancellationRequested();
            var key = DeriveKey(e, startKey);
            var attempt = DecryptWith(e, key, stored);
            if (attempt is null) continue;                                 // GCM: the tag did not match
            if (!ChecksumMatches(e, attempt, corruptChecksum)) continue;
            plain = attempt;
            _workingStartKey = startKey;
            _workingCorruptChecksum = corruptChecksum;
            break;
        }
        if (plain is null) throw new DocxPasswordRequiredException("Incorrect password.");
        return Inflate(e, plain, stored.Length, ref totalInflated);
    }

    private void CheckCost(OdfEntryEncryption e)
    {
        if (e.Kdf == OdfKdf.Pbkdf2)
        {
            if (e.Iterations < 1) throw Damaged(e.Path, "declares no PBKDF2 iterations");
            if (_o.MaxSpinCount is int max && e.Iterations > max)
                throw new DocxSecurityLimitException(DocxLimit.SpinCount, e.Iterations, max, "/" + e.Path);
            return;
        }
        if (e.Iterations < 1) throw Damaged(e.Path, "declares no Argon2 passes");
        if (e.Argon2Lanes is < 1 or > 0xFFFFFF) throw Damaged(e.Path, $"declares {e.Argon2Lanes} Argon2 lanes");
        if (e.Argon2MemoryKib < 8 * e.Argon2Lanes) throw Damaged(e.Path, $"declares {e.Argon2MemoryKib} KiB of Argon2 memory for {e.Argon2Lanes} lanes (8 KiB per lane at least)");
        if (e.Salt.Length < 8) throw Damaged(e.Path, "has an Argon2 salt shorter than 8 bytes");
        if (_o.MaxArgon2MemoryKib is int mem && e.Argon2MemoryKib > mem)
            throw new DocxSecurityLimitException(DocxLimit.Argon2Memory, e.Argon2MemoryKib, mem, "/" + e.Path);
        if (_o.MaxArgon2Iterations is int it && e.Iterations > it)
            throw new DocxSecurityLimitException(DocxLimit.Argon2Iterations, e.Iterations, it, "/" + e.Path);
    }

    /// <summary>
    /// The start keys to try, most likely first, each once (as LibreOffice tries them): the hash the manifest names over the
    /// UTF-8 password; for SHA-1 also over Windows-1252, and StarOffice's faulty SHA-1; for an AES entry that names no
    /// start key, SHA-256 too (LibreOffice 3.6 and earlier wrote such files without saying so, rhbz#1013844). The one that
    /// worked for an earlier entry goes first.
    /// </summary>
    private IEnumerable<(byte[] StartKey, bool CorruptChecksum)> Candidates(OdfEntryEncryption e)
    {
        var tried = new List<byte[]>();
        bool Fresh(byte[] k)
        {
            foreach (var t in tried) if (t.AsSpan().SequenceEqual(k)) return false;
            tried.Add(k);
            return true;
        }
        var utf8 = Encoding.UTF8.GetBytes(_password);
        var list = new List<(byte[], bool)>();
        switch (e.StartKey)
        {
            case OdfStartKey.Sha256: list.Add((SHA256.HashData(utf8), false)); break;
            case OdfStartKey.Sha384: list.Add((SHA384.HashData(utf8), false)); break;
            case OdfStartKey.Sha512: list.Add((SHA512.HashData(utf8), false)); break;
            default:
                list.Add((SHA1.HashData(utf8), false));
                if (Windows1252(_password) is { } cp) list.Add((SHA1.HashData(cp), false));
                list.Add((StarOfficeSha1.Hash(utf8), true));
                if (!e.StartKeyDeclared && e.Cipher != OdfCipher.BlowfishCfb) list.Add((SHA256.HashData(utf8), false));
                break;
        }
        if (_workingStartKey is { } w && list.Any(c => c.Item1.AsSpan().SequenceEqual(w)))
        {
            Fresh(w);
            yield return (w, _workingCorruptChecksum);
        }
        foreach (var (k, corrupt) in list)
            if (Fresh(k)) yield return (k, corrupt);
    }

    private static byte[]? Windows1252(string password)
    {
        try
        {
            var enc = CodePagesEncodingProvider.Instance.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            return enc?.GetBytes(password);
        }
        catch (EncoderFallbackException)
        {
            return null; // a character Windows-1252 has no byte for: StarOffice could not have written it that way
        }
    }

    private byte[] DeriveKey(OdfEntryEncryption e, byte[] startKey)
        => e.Kdf == OdfKdf.Pbkdf2
            ? Rfc2898DeriveBytes.Pbkdf2(startKey, e.Salt, e.Iterations, HashAlgorithmName.SHA1, e.KeyBytes)
            : Argon2id.Hash(startKey, e.Salt, e.Iterations, e.Argon2MemoryKib, e.Argon2Lanes, e.KeyBytes, ct: _ct);

    /// <summary>The decrypted bytes (CBC padding removed), or null when AES-GCM's tag says the key is wrong.</summary>
    private static byte[]? DecryptWith(OdfEntryEncryption e, byte[] key, byte[] stored)
    {
        switch (e.Cipher)
        {
            case OdfCipher.BlowfishCfb:
            {
                var data = (byte[])stored.Clone();
                new Blowfish(key).DecryptCfb64(data, e.Iv);
                return data;
            }
            case OdfCipher.AesCbc:
            {
                if (stored.Length == 0 || stored.Length % 16 != 0) return null; // not CBC data at this key: let the checksum decide nothing
                using var aes = Aes.Create();
                aes.Key = key;
                var data = aes.DecryptCbc(stored, e.Iv, PaddingMode.None);
                // W3C XML Encryption padding (ISO 10126): the last byte says how many bytes were added, 1 to 16.
                int pad = data[^1];
                if (pad is < 1 or > 16 || pad > data.Length) return data; // a wrong key: the checksum will not match
                return data.AsSpan(0, data.Length - pad).ToArray();
            }
            default:
            {
                // W3C XML Encryption 1.1 (§5.2.4), as LibreOffice stores it: IV (12 bytes) ‖ ciphertext ‖ tag (16 bytes).
                // The manifest repeats the IV; the stored one is what was used, and the two must agree.
                if (stored.Length < 28) throw Damaged(e.Path, "is shorter than an AES-GCM IV and tag");
                if (!stored.AsSpan(0, 12).SequenceEqual(e.Iv)) throw Damaged(e.Path, "starts with an IV other than the one its manifest entry names");
                var plain = new byte[stored.Length - 28];
                using var gcm = new AesGcm(key, 16);
                try
                {
                    gcm.Decrypt(e.Iv, stored.AsSpan(12, stored.Length - 28), stored.AsSpan(stored.Length - 16), plain);
                }
                catch (AuthenticationTagMismatchException)
                {
                    return null;
                }
                return plain;
            }
        }
    }

    private static bool ChecksumMatches(OdfEntryEncryption e, byte[] plain, bool corrupt)
    {
        if (e.Checksum == OdfChecksum.None) return true; // GCM: authenticated already
        var first = plain.AsSpan(0, Math.Min(1024, plain.Length));
        byte[] digest = e.Checksum == OdfChecksum.Sha256First1K ? SHA256.HashData(first)
            : corrupt ? StarOfficeSha1.Hash(first) : SHA1.HashData(first);
        if (CryptographicOperations.FixedTimeEquals(digest, e.ChecksumValue)) return true;
        // An old file can have a real-SHA-1 key and a faulty-SHA-1 checksum (a part under 1 KiB of 52 to 55 bytes mod 64).
        return e.Checksum == OdfChecksum.Sha1First1K && !corrupt && StarOfficeSha1.Differs(first.Length)
            && CryptographicOperations.FixedTimeEquals(StarOfficeSha1.Hash(first), e.ChecksumValue);
    }

    /// <summary>Encrypted entries are deflated before they are encrypted: inflate, within every limit, before parsing.</summary>
    private byte[] Inflate(OdfEntryEncryption e, byte[] compressed, long storedLength, ref long totalInflated)
    {
        long? cap = _o.MaxPartBytes;
        if (e.DeclaredSize is long declared)
        {
            if (cap is long c && declared > c)
                throw new DocxSecurityLimitException(DocxLimit.PartBytes, declared, c, "/" + e.Path);
            if (_o.MaxCompressionRatio is int ratio && declared >= _o.CompressionRatioThresholdBytes && storedLength > 0 && declared / storedLength > ratio)
                throw new DocxSecurityLimitException(DocxLimit.CompressionRatio, declared / storedLength, ratio, "/" + e.Path);
        }
        using var inflater = new DeflateStream(new MemoryStream(compressed, writable: false), CompressionMode.Decompress);
        using var bounded = GuardedPartStream.Wrap(inflater, cap, _ct, "/" + e.Path);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        long ratioCap = _o.MaxCompressionRatio is int r && compressed.Length > 0 ? (long)r * compressed.Length : long.MaxValue;
        try
        {
            int n;
            while ((n = bounded.Read(buffer, 0, buffer.Length)) > 0)
            {
                output.Write(buffer, 0, n);
                if (e.DeclaredSize is long d && output.Length > d)
                    throw Damaged(e.Path, $"inflates to more than its declared {d:N0} bytes");
                if (output.Length >= _o.CompressionRatioThresholdBytes && output.Length > ratioCap)
                    throw new DocxSecurityLimitException(DocxLimit.CompressionRatio, output.Length / compressed.Length, _o.MaxCompressionRatio!.Value, "/" + e.Path);
                if (_o.MaxTotalUncompressedBytes is long total && totalInflated + output.Length > total)
                    throw new DocxSecurityLimitException(DocxLimit.TotalUncompressedBytes, totalInflated + output.Length, total);
            }
        }
        catch (InvalidDataException ex)
        {
            throw new DocxFormatException($"The encrypted part '/{Short(e.Path)}' decrypted with the right password but is damaged: {ex.Message}", ex);
        }
        totalInflated += output.Length;
        return output.ToArray();
    }

    private static int Int(XElement el, XName name, string path, int? fallback)
    {
        var v = (string?)el.Attribute(name);
        if (v is null) return fallback ?? throw Damaged(path, $"has no {name.LocalName}");
        if (!int.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n))
            throw Damaged(path, $"has {name.LocalName} \"{Short(v)}\", not a number from 0 to {int.MaxValue:N0}");
        return n;
    }

    private static byte[] Base64(XElement el, string attribute, string path)
    {
        var v = (string?)el.Attribute(M + attribute) ?? throw Damaged(path, $"has no {attribute}");
        try { return Convert.FromBase64String(v); }
        catch (FormatException ex) { throw new DocxFormatException($"The encryption data of '/{Short(path)}' has an invalid base64 {attribute}.", ex); }
    }

    private static DocxFormatException Damaged(string path, string what)
        => new($"The encryption data of '/{Short(path)}' {what}.");

    private static DocxPasswordRequiredException NotSupported(string what) => new(NotSupportedPrefix + what + ".");

    private static string Short(string? s) => s is null ? "" : s.Length > 100 ? s[..100] + "…" : s;
}

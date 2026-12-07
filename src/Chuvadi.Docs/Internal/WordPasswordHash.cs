using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Internal;

/// <summary>
/// Word's password hashes in settings.xml, for <c>w:writeProtection</c> (D-437) and <c>w:documentProtection</c> (D-441):
/// reading the attributes, Word's legacy password key, and checking a password.
/// <para>The iterated hash is the same for both: H0 = H(salt ‖ input), then H(i) = H(H(i−1) ‖ i as a 32-bit
/// little-endian number) for i = 0 … spin count − 1. The input is not:</para>
/// <list type="bullet">
/// <item><c>w:writeProtection</c> (password to modify): the password as UTF-16LE. Measured on a file Word wrote.</item>
/// <item><c>w:documentProtection</c> (restrict editing): Word's legacy 32-bit password key (<see cref="LegacyKey"/>),
/// its bytes reversed and written as eight upper-case hex digits, as UTF-16LE (ECMA-376 Part 1, §17.15.1.29).</item>
/// </list>
/// </summary>
internal static class WordPasswordHash
{
    internal const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    internal static string? Get(IReadOnlyList<(string? Prefix, string LocalName, string NamespaceUri, string Value)> attrs, string localName)
        => attrs.FirstOrDefault(a => a.LocalName == localName && a.NamespaceUri == W).Value;

    internal static bool HasPassword(IReadOnlyList<(string?, string, string, string)> attrs)
        => (Get(attrs, "hash") ?? Get(attrs, "hashValue")) is { Length: > 0 };

    internal static string? AlgorithmName(IReadOnlyList<(string?, string, string, string)> attrs)
        => !HasPassword(attrs) ? null : Get(attrs, "algorithmName") ?? SidName(Get(attrs, "cryptAlgorithmSid"));

    internal static int? SpinCount(IReadOnlyList<(string?, string, string, string)> attrs)
        => int.TryParse(Get(attrs, "spinCount") ?? Get(attrs, "cryptSpinCount"), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : null;

    /// <summary>The algorithm numbers of the legacy <c>w:cryptAlgorithmSid</c> attribute (ECMA-376 Part 1, §17.15.1.29).</summary>
    private static string? SidName(string? sid) => sid switch
    {
        "1" => "MD2",
        "2" => "MD4",
        "3" => "MD5",
        "4" => "SHA-1",
        "5" => "MAC",
        "6" => "RIPEMD",
        "7" => "RIPEMD-160",
        "9" => "HMAC",
        "12" => "SHA-256",
        "13" => "SHA-384",
        "14" => "SHA-512",
        _ => null,
    };

    /// <summary>Word's attributes for a new SHA-512 password hash of <paramref name="input"/>, in Word's order.</summary>
    internal static IEnumerable<(string?, string, string, string)> NewHashAttributes(byte[] input, int spinCount)
    {
        var salt = Chuvadi.Internal.Crypto.PasswordHasher.GenerateSalt();
        var hash = Iterate(HashAlgorithmName.SHA512, salt, input, spinCount);
        yield return ("w", "cryptProviderType", W, "rsaAES");
        yield return ("w", "cryptAlgorithmClass", W, "hash");
        yield return ("w", "cryptAlgorithmType", W, "typeAny");
        yield return ("w", "cryptAlgorithmSid", W, "14");
        yield return ("w", "cryptSpinCount", W, spinCount.ToString(CultureInfo.InvariantCulture));
        yield return ("w", "hash", W, Convert.ToBase64String(hash));
        yield return ("w", "salt", W, Convert.ToBase64String(salt));
    }

    /// <summary>
    /// True when one of <paramref name="inputs"/> hashes to the stored value. The spin count is bounded first;
    /// algorithms .NET lacks are <see cref="NotSupportedException"/>, damaged base64 <see cref="DocxFormatException"/>.
    /// </summary>
    internal static bool Matches(IReadOnlyList<(string?, string, string, string)> attrs, string what, IEnumerable<byte[]> inputs, int? maxSpinCount)
    {
        if (!HasPassword(attrs)) throw new InvalidOperationException($"The document has no {what} password.");
        var name = AlgorithmName(attrs) ?? throw new NotSupportedException(
            $"The document's {what} password uses a hash Word does not define (" + (Get(attrs, "algorithmName") ?? "cryptAlgorithmSid " + Get(attrs, "cryptAlgorithmSid")) + ").");
        HashAlgorithmName alg = name switch
        {
            "SHA-512" => HashAlgorithmName.SHA512,
            "SHA-384" => HashAlgorithmName.SHA384,
            "SHA-256" => HashAlgorithmName.SHA256,
            "SHA-1" => HashAlgorithmName.SHA1,
            "MD5" => HashAlgorithmName.MD5,
            _ => throw new NotSupportedException($"The document's {what} password uses {name}, which .NET does not provide."),
        };
        int spin = SpinCount(attrs) ?? 0;
        if (maxSpinCount is int max && spin > max)
            throw new DocxSecurityLimitException(DocxLimit.SpinCount, spin, max);
        byte[] salt, expected;
        try
        {
            salt = Convert.FromBase64String(Get(attrs, "salt") ?? Get(attrs, "saltValue") ?? "");
            expected = Convert.FromBase64String(Get(attrs, "hash") ?? Get(attrs, "hashValue")!);
        }
        catch (FormatException ex)
        {
            throw new DocxFormatException($"The document's {what} password has an invalid base64 hash or salt.", ex);
        }
        bool any = false;
        foreach (var input in inputs)
            any |= CryptographicOperations.FixedTimeEquals(Iterate(alg, salt, input, spin), expected); // every input, so the time doesn't tell which
        return any;
    }

    private static byte[] Iterate(HashAlgorithmName alg, byte[] salt, byte[] input, int spin)
    {
        using var h = IncrementalHash.CreateHash(alg);
        h.AppendData(salt);
        h.AppendData(input);
        var digest = h.GetHashAndReset();
        var counter = new byte[4];
        for (int i = 0; i < spin; i++)
        {
            h.AppendData(digest);
            counter[0] = (byte)i; counter[1] = (byte)(i >> 8); counter[2] = (byte)(i >> 16); counter[3] = (byte)(i >> 24);
            h.AppendData(counter);
            digest = h.GetHashAndReset();
        }
        return digest;
    }

    /// <summary>The password as Word hashes it for the password to modify: UTF-16LE.</summary>
    internal static byte[] PlainInput(string password) => Encoding.Unicode.GetBytes(password);

    /// <summary>
    /// The password as Word hashes it for restrict editing: <see cref="LegacyKey"/>, bytes reversed, as eight upper-case hex
    /// digits in UTF-16LE (ECMA-376 Part 1, §17.15.1.29: "0x64CEED7E becomes 7EEDCE64").
    /// </summary>
    internal static byte[] LegacyInput(string password)
    {
        uint key = LegacyKey(password);
        uint reversed = (key >> 24) | ((key >> 8) & 0xFF00) | ((key << 8) & 0xFF0000) | (key << 24);
        return Encoding.Unicode.GetBytes(reversed.ToString("X8", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Word's legacy 32-bit password key (ECMA-376 Part 1, §17.15.1.29): the password truncated to 15 characters, each
    /// taken as its low byte or, when that is 0, its high byte; the high word from the initial code array and the encryption
    /// matrix, the low word by the shift-and-XOR over the characters from last to first, then the length and 0xCE4B. An empty
    /// password is 0. "Example" gives 0x64CEED7E, the standard's worked example.
    /// </summary>
    internal static uint LegacyKey(string password)
    {
        if (string.IsNullOrEmpty(password)) return 0;
        int n = Math.Min(password.Length, 15);
        Span<byte> b = stackalloc byte[n];
        for (int i = 0; i < n; i++)
        {
            int c = password[i];
            b[i] = (byte)((c & 0xFF) != 0 ? c & 0xFF : c >> 8);
        }
        int high = InitialCode[n - 1];
        for (int i = 0; i < n; i++)
        {
            int row = 15 - n + i;
            for (int bit = 0; bit < 7; bit++)
                if ((b[i] & (1 << bit)) != 0) high ^= EncryptionMatrix[row * 7 + bit];
        }
        int low = 0;
        for (int i = n - 1; i >= 0; i--) low = (((low >> 14) & 1) | ((low << 1) & 0x7FFF)) ^ b[i];
        low = (((low >> 14) & 1) | ((low << 1) & 0x7FFF)) ^ n ^ 0xCE4B;
        return ((uint)high << 16) | (uint)low;
    }

    private static readonly int[] InitialCode =
    {
        0xE1F0, 0x1D0F, 0xCC9C, 0x84C0, 0x110C, 0x0E10, 0xF1CE, 0x313E, 0x1872, 0xE139, 0xD40F, 0x84F9, 0x280C, 0xA96A, 0x4EC3,
    };

    /// <summary>
    /// 15 rows of 7: each row follows the 16-bit shift register x → x·2, XOR 0x1021 on overflow (checked by the tests).
    /// </summary>
    private static readonly int[] EncryptionMatrix =
    {
        0xAEFC, 0x4DD9, 0x9BB2, 0x2745, 0x4E8A, 0x9D14, 0x2A09,
        0x7B61, 0xF6C2, 0xFDA5, 0xEB6B, 0xC6F7, 0x9DCF, 0x2BBF,
        0x4563, 0x8AC6, 0x05AD, 0x0B5A, 0x16B4, 0x2D68, 0x5AD0,
        0x0375, 0x06EA, 0x0DD4, 0x1BA8, 0x3750, 0x6EA0, 0xDD40,
        0xD849, 0xA0B3, 0x5147, 0xA28E, 0x553D, 0xAA7A, 0x44D5,
        0x6F45, 0xDE8A, 0xAD35, 0x4A4B, 0x9496, 0x390D, 0x721A,
        0xEB23, 0xC667, 0x9CEF, 0x29FF, 0x53FE, 0xA7FC, 0x5FD9,
        0x47D3, 0x8FA6, 0x0F6D, 0x1EDA, 0x3DB4, 0x7B68, 0xF6D0,
        0xB861, 0x60E3, 0xC1C6, 0x93AD, 0x377B, 0x6EF6, 0xDDEC,
        0x45A0, 0x8B40, 0x06A1, 0x0D42, 0x1A84, 0x3508, 0x6A10,
        0xAA51, 0x4483, 0x8906, 0x022D, 0x045A, 0x08B4, 0x1168,
        0x76B4, 0xED68, 0xCAF1, 0x85C3, 0x1BA7, 0x374E, 0x6E9C,
        0x3730, 0x6E60, 0xDCC0, 0xA9A1, 0x4363, 0x86C6, 0x1DAD,
        0x3331, 0x6662, 0xCCC4, 0x89A9, 0x0373, 0x06E6, 0x0DCC,
        0x1021, 0x2042, 0x4084, 0x8108, 0x1231, 0x2462, 0x48C4,
    };

    /// <summary>The matrix, for the shift-register test.</summary>
    internal static IReadOnlyList<int> MatrixForTests => EncryptionMatrix;
}

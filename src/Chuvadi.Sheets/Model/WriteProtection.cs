using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Chuvadi.Sheets.Model;

/// <summary>
/// 2.3.0 (D-437): a workbook's "password to modify" and "read-only recommended" setting, Excel's
/// <c>&lt;fileSharing&gt;</c> (ECMA-376 Part 1, 18.2.12). Excel asks for this password before it lets the file be
/// changed, and offers to open it read-only. It is not encryption: the content stays readable by anyone, and only an
/// application that honours the setting enforces it (Chuvadi.Sheets reads and writes such files freely).
/// <para>
/// A loaded workbook keeps the element exactly as the file has it (every attribute's text), and saving writes it back
/// unchanged. <see cref="Workbook.SetWriteProtection(string?, bool, string?)"/> makes a new one with Office's iterated SHA-512 hash, and
/// <see cref="Matches"/> checks a password against either Office's hash or the 16-bit hash of older files.
/// </para>
/// </summary>
public sealed class WriteProtection
{
    /// <summary>Excel's "Read-only recommended" (<c>readOnlyRecommended</c>): Excel suggests opening the file read-only.</summary>
    public bool ReadOnlyRecommended { get; init; }

    /// <summary>The name of the person who set the protection (<c>userName</c>); Excel shows it when it asks for the
    /// password. Null when not stated.</summary>
    public string? UserName { get; init; }

    /// <summary>The hash algorithm (<c>algorithmName</c>), "SHA-512" as Office writes it. Null for the 16-bit hash of
    /// older files, or when no password is set.</summary>
    public string? AlgorithmName { get; init; }

    /// <summary>The password's hash, base64 (<c>hashValue</c>). Null when there is none.</summary>
    public string? HashValue { get; init; }

    /// <summary>The salt, base64 (<c>saltValue</c>). Null when there is none.</summary>
    public string? SaltValue { get; init; }

    /// <summary>The hash's iteration count (<c>spinCount</c>). Null when there is none.</summary>
    public int? SpinCount { get; init; }

    /// <summary>The 16-bit password hash of older files, four hex digits (<c>reservationPassword</c>; older Excel
    /// versions and .xls files). Null when there is none.</summary>
    public string? ReservationPassword { get; init; }

    /// <summary>True when a password to modify is set (a hash of either kind).</summary>
    public bool HasPassword => HashValue is not null || ReservationPassword is not null;

    // The attribute texts exactly as loaded, so a load -> save writes them back byte for byte (e.g. "true" vs "1").
    internal string? RawReadOnlyRecommended { get; init; }
    internal string? RawSpinCount { get; init; }

    /// <summary>
    /// Makes a password-to-modify setting the way Office does: a random 16-byte salt and SHA-512 iterated
    /// <paramref name="spinCount"/> times over the UTF-16 password ([MS-OFFCRYPTO] 2.4.2.4, the same hash as sheet
    /// and workbook protection).
    /// </summary>
    /// <param name="password">1 to 255 characters (Excel's limit).</param>
    /// <param name="readOnlyRecommended">Excel also suggests opening the file read-only.</param>
    /// <param name="userName">Shown by Excel when it asks for the password; null for none. Excel only (Word has no
    /// such field).</param>
    /// <param name="spinCount">Iterations, 100,000 by default as Office writes (1 to 10,000,000).</param>
    public static WriteProtection Create(string password, bool readOnlyRecommended = false, string? userName = null,
        int spinCount = Chuvadi.Internal.Crypto.PasswordHasher.DefaultSpinCount)
    {
        CheckPassword(password);
        if (spinCount is < 1 or > MaxSpinCount)
            throw new ArgumentOutOfRangeException(nameof(spinCount), spinCount, "The spin count must be 1 to 10,000,000.");
        CheckUserName(userName);
        var salt = Chuvadi.Internal.Crypto.PasswordHasher.GenerateSalt();
        return new WriteProtection
        {
            ReadOnlyRecommended = readOnlyRecommended,
            UserName = userName,
            AlgorithmName = "SHA-512",
            HashValue = Chuvadi.Internal.Crypto.PasswordHasher.ComputeHashBase64(password, salt, spinCount),
            SaltValue = Convert.ToBase64String(salt),
            SpinCount = spinCount,
        };
    }

    /// <summary>Only "read-only recommended", with no password (Excel's General Options check box alone).</summary>
    public static WriteProtection ReadOnlyRecommendedOnly(string? userName = null)
    {
        CheckUserName(userName);
        return new() { ReadOnlyRecommended = true, UserName = userName };
    }

    /// <summary>
    /// True when <paramref name="password"/> is the password to modify: checked against the SHA-512 hash (or SHA-1,
    /// SHA-256, SHA-384, MD5 when the file names one of them), or against the 16-bit hash of older files. False when
    /// no password is set or the hash can't be read (damaged base64, a negative spin count, an unknown algorithm).
    /// </summary>
    /// <param name="password">The password to check.</param>
    /// <param name="maxSpinCount">
    /// 2.3.0 (D-449): the highest spin count that is hashed, 500,000 by default, as Chuvadi.Docs'
    /// <c>CheckWriteProtection</c> and Sheets' own <see cref="XlsxReaderOptions.MaxSpinCount"/>. Office writes 100,000.
    /// A file that declares more throws <see cref="SpreadsheetLimitExceededException"/> ("MaxSpinCount") before any
    /// hashing, so a crafted file can't make the check run for minutes. Null for no bound (a file you trust).
    /// </param>
    /// <exception cref="SpreadsheetLimitExceededException">The file's spin count is over <paramref name="maxSpinCount"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxSpinCount"/> is negative.</exception>
    public bool Matches(string password, int? maxSpinCount = DefaultCheckMaxSpinCount)
    {
        if (password is null) throw new ArgumentNullException(nameof(password));
        if (maxSpinCount is < 0)
            throw new ArgumentOutOfRangeException(nameof(maxSpinCount), maxSpinCount, "maxSpinCount can't be negative; pass null for no bound.");
        if (HashValue is not null)
        {
            if (SaltValue is null || SpinCount is not int spin || spin < 0) return false;
            if (spin > maxSpinCount)
                throw new SpreadsheetLimitExceededException("MaxSpinCount", maxSpinCount.Value, spin,
                    "the password to modify declares a higher spin count than allowed, so it was not checked. To check it, "
                    + "pass a higher maxSpinCount, or null, to CheckWriteProtection (for a file you trust)");
            byte[] salt, expected;
            try
            {
                salt = Convert.FromBase64String(SaltValue);
                expected = Convert.FromBase64String(HashValue);
            }
            catch (FormatException)
            {
                return false;
            }
            var actual = Hash(AlgorithmName ?? "SHA-512", password, salt, spin);
            return actual is not null && CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        if (ReservationPassword is not null)
            return ushort.TryParse(ReservationPassword, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var stored)
                   && LegacyHash(password) == stored;
        return false;
    }

    internal const int MaxSpinCount = 10_000_000;

    /// <summary>The default bound of <see cref="Matches"/> (D-449): 500,000, as Chuvadi.Docs.</summary>
    public const int DefaultCheckMaxSpinCount = 500_000;

    private static void CheckUserName(string? userName)
    {
        if (userName is { Length: > 54 })
            throw new ArgumentException("Excel keeps at most 54 characters of the user name.", nameof(userName));
    }

    private static void CheckPassword(string password)
    {
        if (password is null) throw new ArgumentNullException(nameof(password));
        if (password.Length is 0 or > 255)
            throw new ArgumentException("A password to modify has 1 to 255 characters.", nameof(password));
    }

    /// <summary>The iterated hash of [MS-OFFCRYPTO] 2.4.2.4 with the named algorithm; null for one it doesn't know.</summary>
    private static byte[]? Hash(string algorithm, string password, byte[] salt, int spinCount)
    {
        using HashAlgorithm? h = algorithm.ToUpperInvariant() switch
        {
            "SHA-512" or "SHA512" => SHA512.Create(),
            "SHA-384" or "SHA384" => SHA384.Create(),
            "SHA-256" or "SHA256" => SHA256.Create(),
            "SHA-1" or "SHA1" => SHA1.Create(),
            "MD5" => MD5.Create(),
            _ => null,
        };
        if (h is null) return null;
        var pw = Encoding.Unicode.GetBytes(password);
        var first = new byte[salt.Length + pw.Length];
        salt.CopyTo(first, 0);
        pw.CopyTo(first, salt.Length);
        var hash = h.ComputeHash(first);
        var buffer = new byte[hash.Length + 4];
        for (int i = 0; i < spinCount; i++)
        {
            hash.CopyTo(buffer, 0);
            BitConverter.TryWriteBytes(buffer.AsSpan(hash.Length), i);   // little-endian on every .NET platform
            hash = h.ComputeHash(buffer);
        }
        return hash;
    }

    /// <summary>
    /// Excel's 16-bit password hash ([MS-OFFCRYPTO] 2.3.7.1, the "Password Verifier" of older Excel files): each
    /// character's low byte, rotated, XORed, then the length and 0xCE4B.
    /// </summary>
    internal static ushort LegacyHash(string password)
    {
        int hash = 0;
        for (int i = password.Length - 1; i >= 0; i--)
        {
            hash = ((hash >> 14) & 0x01) | ((hash << 1) & 0x7FFF);
            hash ^= password[i] & 0xFF;
        }
        hash = ((hash >> 14) & 0x01) | ((hash << 1) & 0x7FFF);
        hash ^= password.Length;
        hash ^= 0xCE4B;
        return (ushort)hash;
    }
}

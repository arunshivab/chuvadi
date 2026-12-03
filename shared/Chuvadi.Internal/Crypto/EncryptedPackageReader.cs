using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Chuvadi.Internal.Cfb;

namespace Chuvadi.Internal.Crypto;

/// <summary>
/// Thrown by the shared crypto plumbing when an encrypted package needs a password or the
/// supplied password is wrong. Each format package catches this and wraps it in its own
/// public exception type (PackagePasswordException, DocxPasswordRequiredException, ...)
/// so the shared internals never reference package-specific public surface.
/// </summary>
internal sealed class PackagePasswordException : Exception
{
    public PackagePasswordException(string message) : base(message) { }
    public PackagePasswordException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// "Encrypted in a way the shared decryptor does not read": Standard or extensible encryption, a declared cipher or
/// hash outside the supported set, or a key encrypted only for a certificate. These are thrown as
/// <see cref="InvalidDataException"/> (sealed, so it has no subtype), as every damaged header is, so a library that maps
/// InvalidDataException to its format exception keeps doing so; the inner exception is a
/// <see cref="NotSupportedException"/>, which <see cref="IsNotSupported"/> tests, so a library can report
/// "encryption not supported" instead (Docs maps it to DocxPasswordRequiredException, as Chuvadi.Docs.Legacy does for .doc).
/// </summary>
internal static class PackageEncryption
{
    /// <summary>An InvalidDataException that says the encryption is not supported.</summary>
    public static InvalidDataException NotSupported(string message) => new(message, new NotSupportedException(message));

    /// <summary>True when <paramref name="ex"/> was made by <see cref="NotSupported"/>.</summary>
    public static bool IsNotSupported(InvalidDataException ex) => ex.InnerException is NotSupportedException;
}

/// <summary>Which decryption limit a <see cref="PackageLimitException"/> reports.</summary>
internal enum PackageLimit
{
    /// <summary>The file's declared key-derivation spin count exceeds the caller's cap.</summary>
    SpinCount,
}

/// <summary>
/// Thrown by the shared crypto plumbing when an encrypted file exceeds a caller-supplied
/// limit, BEFORE any expensive work starts. Like <see cref="PackagePasswordException"/>, each
/// format package translates it into its own public exception type.
/// </summary>
internal sealed class PackageLimitException : Exception
{
    public PackageLimit Limit { get; }
    public long Actual { get; }
    public long Allowed { get; }

    public PackageLimitException(PackageLimit limit, long actual, long allowed)
        : base($"Encrypted file exceeds the {limit} limit: {actual:N0} > {allowed:N0}.")
    {
        Limit = limit;
        Actual = actual;
        Allowed = allowed;
    }
}

/// <summary>
/// Reads a CFB-wrapped encrypted OOXML file (xlsx/docx), decrypts the package using the
/// supplied password, and returns the plaintext zip bytes.
/// </summary>
internal static class EncryptedPackageReader
{
    /// <summary>
    /// True when <paramref name="input"/> is an encrypted Office Open XML file: a compound file (CFB) whose directory
    /// holds both an <c>EncryptionInfo</c> and an <c>EncryptedPackage</c> stream. False for anything that is not a
    /// compound file (a normal zip package, or garbage: the caller's zip reader reports that).
    /// <para>
    /// A compound file without those two streams is an old binary Office file (Word 97-2003 .doc, Excel 97-2003 .xls,
    /// PowerPoint 97-2003 .ppt) or some other OLE file (or an encrypted file that lost one of its two streams). It is not encrypted and not readable here, so this throws an
    /// <see cref="InvalidDataException"/> that names the legacy format; the callers already report any
    /// <see cref="InvalidDataException"/> from reading the package as their own format exception. Only the directory
    /// is read (no stream body), so the cost does not depend on the size of the streams. If the directory itself
    /// cannot be read, the old answer stays: true, so a damaged encrypted container reaches the decryptor.
    /// </para>
    /// The stream position is restored.
    /// </summary>
    public static bool IsEncryptedPackage(Stream input)
    {
        long pos = input.Position;
        try
        {
            Span<byte> sig = stackalloc byte[8];
            // Use ReadAtLeast — handles short reads on slow streams (network shares etc.).
            int read = input.ReadAtLeast(sig, 8, throwOnEndOfStream: false);
            if (read < 8) return false;
            bool cfb = sig[0] == 0xD0 && sig[1] == 0xCF && sig[2] == 0x11 && sig[3] == 0xE0
                && sig[4] == 0xA1 && sig[5] == 0xB1 && sig[6] == 0x1A && sig[7] == 0xE1;
            if (!cfb) return false;

            HashSet<string> names;
            try
            {
                names = CfbContainer.ListStreamNames(input);
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException or IOException
                or ArgumentException or IndexOutOfRangeException or OverflowException)
            {
                return true;   // Directory unreadable: let the decryptor report the damaged container.
            }

            if (names.Contains("EncryptionInfo") && names.Contains("EncryptedPackage")) return true;
            throw new InvalidDataException(LegacyFormatMessage(names));
        }
        finally
        {
            input.Position = pos;
        }
    }

    private static string LegacyFormatMessage(HashSet<string> names)
    {
        // One of the two encryption streams without the other: a damaged encrypted file, not a legacy one.
        bool hasInfo = names.Contains("EncryptionInfo");
        if (hasInfo || names.Contains("EncryptedPackage"))
            return "The file looks like an encrypted Office file but its " + (hasInfo ? "EncryptedPackage" : "EncryptionInfo")
                + " stream is missing, so it cannot be read.";
        string kind =
            names.Contains("WordDocument") ? "a Word 97-2003 binary file (.doc)" :
            names.Contains("Workbook") || names.Contains("Book") ? "an Excel 97-2003 binary file (.xls)" :
            names.Contains("PowerPoint Document") ? "a PowerPoint 97-2003 binary file (.ppt)" :
            "an old binary Office file (.doc, .xls or .ppt) or another OLE compound file";
        return "This is " + kind + ", not an Office Open XML package, and it is not encrypted. "
            + "Open it in Office and save it as .docx or .xlsx.";
    }

    /// <summary>
    /// Decrypts an encrypted OOXML file into a plaintext byte array (the inner zip).
    /// Throws <see cref="PackagePasswordException"/> if the password is missing or wrong.
    /// </summary>
    public static byte[] DecryptToPlaintextPackage(Stream cfbInput, string? password)
        => DecryptToPlaintextPackage(cfbInput, password, maxSpinCount: null, CancellationToken.None);

    /// <summary>
    /// As <see cref="DecryptToPlaintextPackage(Stream, string?)"/>, with a spin-count cap and
    /// cancellation. When <paramref name="maxSpinCount"/> is set and the file declares more,
    /// <see cref="PackageLimitException"/> is thrown after EncryptionInfo is parsed and before
    /// any key derivation (a hostile spin count is otherwise an uninterruptible CPU stall).
    /// <paramref name="cancellationToken"/> is observed while the container is read and inside the
    /// key-derivation loop; cancellation throws <see cref="OperationCanceledException"/>.
    /// <para>
    /// The container is read with the hardened <see cref="CfbReader"/> (S1): its DIFAT, FAT and directory walks are
    /// bounded and cycle-checked, and the total bytes it reads are capped at
    /// <see cref="CfbLimits.MaxTotalBytesReadPerInputByte"/> times the input size, so a hostile container is refused
    /// quickly instead of looping or allocating without bound. The size limits stay with the callers, which cap the
    /// input before this point (a stream can't be larger than the file).
    /// </para>
    /// <para>Errors, as before: no password or a wrong one is <see cref="PackagePasswordException"/> ("Incorrect
    /// password." for a wrong one); a damaged container, or a missing EncryptionInfo or EncryptedPackage stream, is
    /// <see cref="PackagePasswordException"/> with another message, which the callers report as a format error; a
    /// damaged or unsupported EncryptionInfo is <see cref="InvalidDataException"/> (S3). Cancellation, out-of-memory
    /// and stack exhaustion are never wrapped.</para>
    /// </summary>
    public static byte[] DecryptToPlaintextPackage(Stream cfbInput, string? password, int? maxSpinCount,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(password))
            throw new PackagePasswordException(
                "This file is encrypted; supply a password to read it.");

        // 1. Read the two streams from the container, through the hardened reader.
        byte[] encInfoBytes, encPackageBytes;
        try
        {
            Stream source = cfbInput;
            if (!source.CanSeek)
            {
                // CfbReader reads in place and needs to seek; the callers cap the input size before this point.
                var buffered = new MemoryStream();
                source.CopyTo(buffered);
                buffered.Position = 0;
                source = buffered;
            }
            using var cfb = CfbReader.Open(source, ContainerLimits, leaveOpen: ReferenceEquals(source, cfbInput), cancellationToken);
            var info = cfb.Find("EncryptionInfo");
            if (info is null || !info.IsStream)
                throw new PackagePasswordException("Encrypted file is missing the EncryptionInfo stream.");
            var package = cfb.Find("EncryptedPackage");
            if (package is null || !package.IsStream)
                throw new PackagePasswordException("Encrypted file is missing the EncryptedPackage stream.");
            if (info.Size > EncryptionInfoXml.MaxStreamBytes)
                throw new InvalidDataException(
                    $"The EncryptionInfo stream is larger than {EncryptionInfoXml.MaxStreamBytes:N0} bytes ({info.Size:N0}); it is not a valid encryption header.");
            encInfoBytes = cfb.ReadAll(info, EncryptionInfoXml.MaxStreamBytes, cancellationToken);
            encPackageBytes = cfb.ReadAll(package, null, cancellationToken);
        }
        catch (Exception ex) when (ex is not (PackagePasswordException or InvalidDataException or OperationCanceledException
                                       or OutOfMemoryException or InsufficientExecutionStackException))
        {
            // CfbFormatException (a limit included), and any read error of the caller's stream: a damaged container.
            throw new PackagePasswordException(
                "File appears encrypted but the CFB container could not be parsed: " + ex.Message, ex);
        }

        // 2. Parse EncryptionInfo: bounded, checked, and the password key encryptor only (S3).
        var encParams = EncryptionInfoXml.Read(encInfoBytes, cancellationToken);

        // 2b. Caller's cap on the declared spin count — checked before any derivation.
        if (maxSpinCount is int maxSpin && encParams.SpinCount > maxSpin)
            throw new PackageLimitException(PackageLimit.SpinCount, encParams.SpinCount, maxSpin);

        // 3. Decrypt.
        try
        {
            using var pkgMs = new MemoryStream(encPackageBytes);
            return AgileEncryption.Decrypt(pkgMs, password, encParams, cancellationToken);
        }
        catch (UnauthorizedAccessException)
        {
            throw new PackagePasswordException("Incorrect password.");
        }
    }

    /// <summary>
    /// The container limits (S1). Sizes are the callers' (they cap the input first); the walk bounds are
    /// <see cref="CfbReader"/>'s defaults. A real encrypted package has about six directory entries.
    /// </summary>
    private static readonly CfbLimits ContainerLimits = new()
    {
        MaxInputBytes = null,
        MaxStreamBytes = null,
    };
}

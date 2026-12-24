using System;
using System.Buffers.Binary;
using System.IO;
using Chuvadi.Internal.Cfb;
using Chuvadi.Internal.Crypto;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// Opens a password-protected .pptx ([MS-OFFCRYPTO] Agile encryption) with the shared decryptor, under this load's
/// limits and cancellation:
/// <list type="bullet">
/// <item>The compound file is read by the hardened <see cref="CfbReader"/> with this load's limits and token (sector
/// ownership, loop and size checks, a total-read budget, cancellation).</item>
/// <item>The EncryptionInfo stream is read by the shared <see cref="EncryptionInfoXml"/>: the header must be agile
/// (4.4); the XML is bounded; the key comes from the password key encryptor (a certificate one beside it is skipped);
/// the declared algorithms must be ones the decryptor implements (AES-128, -192 or -256 in CBC or CFB mode, with SHA-1,
/// SHA-256, SHA-384, SHA-512 or MD5). What it refuses as not supported (Standard or extensible encryption, a
/// certificate-only key, other algorithms) becomes <see cref="SlidesUnsupportedException"/>; anything else wrong with it
/// is damage, <see cref="SlidesFormatException"/>. This is done before a password is asked for, so a file that can
/// never be opened says so at once.</item>
/// <item>The plaintext length the package declares (its first 8 bytes, in the clear) must fit the encrypted data and
/// <see cref="SlidesReadOptions.MaxInputBytes"/> before anything of that size is allocated.</item>
/// <item>The spin count is checked against <see cref="SlidesReadOptions.MaxSpinCount"/> before any key derivation, and
/// cancellation is observed inside the derivation.</item>
/// </list>
/// </summary>
internal static class Decryption
{
    public static byte[] Decrypt(byte[] cfb, string? password, ReadContext ctx)
    {
        ctx.ThrowIfCancelled();
        (byte[] info, byte[] package) = ReadStreams(cfb, ctx);
        AgileEncryption.Params p = ReadInfo(info, ctx);
        CheckDeclaredLength(package, ctx);
        if (string.IsNullOrEmpty(password))
            throw new SlidesPasswordRequiredException("This presentation is password-protected; give the password to open it.",
                wrongPassword: false);
        if (ctx.Options.MaxSpinCount is int maxSpin && (p.SpinCount > maxSpin || p.SpinCount < 0))
            throw ctx.Limit(SlidesLimit.SpinCount, p.SpinCount, maxSpin, "EncryptionInfo");

        try
        {
            using var pkg = new MemoryStream(package, writable: false);
            return AgileEncryption.Decrypt(pkg, password, p, ctx.Cancellation);
        }
        catch (UnauthorizedAccessException)
        {
            ctx.ThrowIfCancelled();
            throw new SlidesPasswordRequiredException("The password is not correct.", wrongPassword: true);
        }
        catch (InvalidDataException ex) when (PackageEncryption.IsNotSupported(ex))
        {
            throw Unsupported(ex);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Security.Cryptography.CryptographicException
            or ArgumentException or FormatException)
        {
            ctx.ThrowIfCancelled();
            throw ctx.Malformed("The password-protected file is damaged: " + ex.Message, "EncryptedPackage", ex);
        }
    }

    /// <summary>The EncryptionInfo and EncryptedPackage streams, read by the hardened compound-file reader.</summary>
    private static (byte[] Info, byte[] Package) ReadStreams(byte[] cfb, ReadContext ctx)
    {
        SlidesReadOptions o = ctx.Options;
        var limits = new CfbLimits
        {
            MaxInputBytes = o.MaxInputBytes,
            MaxStreamBytes = o.MaxInputBytes,
            MaxDirectoryEntries = o.MaxRecords is int r ? Math.Max(1, Math.Min(r, 1_048_576)) : null,
            MaxStorageDepth = o.MaxRecordDepth,
        };
        try
        {
            using CfbReader reader = CfbReader.Open(cfb, limits, ctx.Cancellation);
            CfbEntry info = reader.Find("EncryptionInfo")
                ?? throw ctx.Malformed("The password-protected file has no EncryptionInfo stream.", "EncryptionInfo");
            CfbEntry package = reader.Find("EncryptedPackage")
                ?? throw ctx.Malformed("The password-protected file has no EncryptedPackage stream.", "EncryptedPackage");
            long infoCap = Math.Min(o.MaxPartBytes ?? long.MaxValue, EncryptionInfoXml.MaxStreamBytes);
            return (reader.ReadAll(info, infoCap, ctx.Cancellation), reader.ReadAll(package, o.MaxInputBytes, ctx.Cancellation));
        }
        catch (CfbFormatException ex)
        {
            throw CfbErrors.Map(ex, ctx);
        }
    }

    /// <summary>The agile parameters, read and checked by the shared reader ([MS-OFFCRYPTO] §2.3.4.10).</summary>
    private static AgileEncryption.Params ReadInfo(byte[] info, ReadContext ctx)
    {
        try
        {
            return EncryptionInfoXml.Read(info, ctx.Cancellation);
        }
        catch (InvalidDataException ex) when (PackageEncryption.IsNotSupported(ex))
        {
            throw Unsupported(ex);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException or FormatException or OverflowException)
        {
            ctx.ThrowIfCancelled();
            throw ctx.Malformed("The password-protected file is damaged: " + ex.Message, "EncryptionInfo", ex);
        }
    }

    private static SlidesUnsupportedException Unsupported(InvalidDataException ex) =>
        new("The password-protected file cannot be opened: " + ex.Message, SlidesFormat.EncryptedPackage);

    /// <summary>The package's first 8 bytes are the plaintext length ([MS-OFFCRYPTO] §2.3.4.4, in the clear). It can be
    /// no more than the encrypted bytes that follow, and no more than the input limit. (The shared decryptor checks
    /// the first; the input limit is this package's.)</summary>
    private static void CheckDeclaredLength(byte[] package, ReadContext ctx)
    {
        if (package.Length < 8) throw ctx.Malformed("The EncryptedPackage stream is truncated.", "EncryptedPackage");
        ulong declared = BinaryPrimitives.ReadUInt64LittleEndian(package);
        long available = package.Length - 8;
        if (declared > (ulong)available)
            throw ctx.Malformed($"The EncryptedPackage declares {declared} {Plural.Noun((long)Math.Min(declared, 2UL), "byte", "bytes")} but holds {available}.", "EncryptedPackage");
        if (ctx.Options.MaxInputBytes is long max && (long)declared > max)
            throw ctx.Limit(SlidesLimit.InputBytes, (long)declared, max, "EncryptedPackage");
    }
}

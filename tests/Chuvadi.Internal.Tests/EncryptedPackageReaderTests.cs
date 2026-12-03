using System.Diagnostics;
using System.Text;
using Chuvadi.Internal.Crypto;

namespace Chuvadi.Internal.Tests;

/// <summary>
/// The Slides review's shared-code findings S1 to S3 (27 Nov 2026), pinned on the shared decryptor that Docs and Sheets
/// use for every password-protected .docx and .xlsx. Every input is built here from the shared writer
/// (<see cref="AgileEncryption.Encrypt(byte[], string, Stream, int)"/>, <see cref="EncryptionInfoXml.Write"/>,
/// <see cref="CfbContainer.Write"/>) and patched as the review describes.
/// </summary>
public class EncryptedPackageReaderTests
{
    private const string Password = "pw";
    private static readonly byte[] Plaintext = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("PK plaintext package ", 400)));

    private static (byte[] Info, byte[] Package) Parts(int spinCount = 1000)
    {
        var package = new MemoryStream();
        var p = AgileEncryption.Encrypt(Plaintext, Password, package, spinCount);
        var info = new MemoryStream();
        EncryptionInfoXml.Write(info, p);
        return (info.ToArray(), package.ToArray());
    }

    private static byte[] Container(byte[] info, byte[] package)
    {
        var ms = new MemoryStream();
        CfbContainer.Write(ms, new List<CfbContainer.Node>
        {
            new() { Name = "EncryptionInfo", Type = CfbContainer.TypeStream, Data = info },
            new() { Name = "EncryptedPackage", Type = CfbContainer.TypeStream, Data = package },
        });
        return ms.ToArray();
    }

    private static byte[] Decrypt(byte[] file, string? password = Password, CancellationToken ct = default)
        => EncryptedPackageReader.DecryptToPlaintextPackage(new MemoryStream(file), password, 10_000_000, ct);

    private static byte[] WithXml(byte[] info, Func<string, string> edit)
    {
        var xml = Encoding.UTF8.GetString(info, 8, info.Length - 8);
        var changed = edit(xml);
        Assert.NotEqual(xml, changed);
        return info.Take(8).Concat(Encoding.UTF8.GetBytes(changed)).ToArray();
    }

    private static InvalidDataException Invalid(byte[] info, byte[]? package = null)
    {
        var (_, pkg) = Parts();
        return Assert.ThrowsAny<InvalidDataException>(() => Decrypt(Container(info, package ?? pkg)));
    }

    [Fact]
    public void RoundTrip_AndWrongPassword_AsBefore()
    {
        var (info, package) = Parts();
        var file = Container(info, package);
        Assert.Equal(Plaintext, Decrypt(file));
        Assert.Equal("Incorrect password.", Assert.Throws<PackagePasswordException>(() => Decrypt(file, "nope")).Message);
        Assert.Contains("supply a password", Assert.Throws<PackagePasswordException>(() => Decrypt(file, null)).Message);
    }

    // ---- S1: the container is read by the hardened CfbReader --------------------------------------------------

    /// <summary>The review's input: one self-pointing DIFAT sector and a DIFAT count near 2^31.</summary>
    private static byte[] SelfPointingDifat(byte[] file, uint entry, uint fatSectors, int padSectors)
    {
        var x = file.Concat(new byte[512 * padSectors]).ToList();
        uint n = (uint)(x.Count / 512 - 1);
        var sector = new byte[512];
        for (int i = 0; i < 127; i++) BitConverter.TryWriteBytes(sector.AsSpan(i * 4), entry);
        BitConverter.TryWriteBytes(sector.AsSpan(508), n); // next DIFAT sector: itself
        x.AddRange(sector);
        var b = x.ToArray();
        BitConverter.TryWriteBytes(b.AsSpan(68), n);
        BitConverter.TryWriteBytes(b.AsSpan(72), fatSectors > 109 ? 2u : 0x7FFFFFFFu);
        if (fatSectors > 0) BitConverter.TryWriteBytes(b.AsSpan(44), fatSectors);
        return b;
    }

    [Theory]
    [InlineData(0xFFFFFFFFu)] // free entries: the old reader looped for minutes
    [InlineData(0u)]          // sector 0 repeated: the old reader grew to gigabytes
    public void S1_AHugeDifatCountIsBounded_AndReadsOnlyWhatTheFatNeeds(uint entry)
    {
        var (info, package) = Parts();
        var file = SelfPointingDifat(Container(info, package), entry, fatSectors: 0, padSectors: 0);
        var sw = Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(Plaintext, Decrypt(file)); // the FAT itself is intact
        Assert.True(sw.ElapsedMilliseconds < 5000, sw.ElapsedMilliseconds + " ms");
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64L << 20, "allocation is bounded");
        Assert.Equal("Incorrect password.", Assert.Throws<PackagePasswordException>(() => Decrypt(file, "any")).Message);
    }

    [Theory]
    [InlineData(0xFFFFFFFFu)]
    [InlineData(0u)]
    public void S1_ADifatCycleIsRefusedQuickly_AsADamagedContainer(uint entry)
    {
        var (info, package) = Parts();
        var file = SelfPointingDifat(Container(info, package), entry, fatSectors: 240, padSectors: 300);
        var sw = Stopwatch.StartNew();
        foreach (var pw in new[] { Password, "any" })
        {
            var ex = Assert.Throws<PackagePasswordException>(() => Decrypt(file, pw));
            Assert.StartsWith("File appears encrypted but the CFB container could not be parsed", ex.Message);
            Assert.Contains("DIFAT", ex.Message);
            Assert.NotEqual("Incorrect password.", ex.Message);
        }
        Assert.True(sw.ElapsedMilliseconds < 5000, sw.ElapsedMilliseconds + " ms");
    }

    [Fact]
    public void S1_CancellationIsNotWrapped_AndAMissingStreamIsNamed()
    {
        var (info, package) = Parts();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Decrypt(Container(info, package), Password, cts.Token));
        var ms = new MemoryStream();
        CfbContainer.Write(ms, new List<CfbContainer.Node> { new() { Name = "EncryptionInfo", Type = CfbContainer.TypeStream, Data = info } });
        Assert.Equal("Encrypted file is missing the EncryptedPackage stream.",
            Assert.Throws<PackagePasswordException>(() => Decrypt(ms.ToArray())).Message);
        Assert.StartsWith("File appears encrypted but the CFB container could not be parsed",
            Assert.Throws<PackagePasswordException>(() => Decrypt(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0 })).Message);
    }

    // ---- S2: the declared length is checked before allocating --------------------------------------------------

    [Fact]
    public void S2_ADeclaredLengthPastTheData_IsRefusedBeforeAllocating_WithoutDataIntegrity()
    {
        var (info, package) = Parts();
        var noHmac = WithXml(info, x => System.Text.RegularExpressions.Regex.Replace(x, "<dataIntegrity[^>]*/>", ""));
        var big = (byte[])package.Clone();
        BitConverter.TryWriteBytes(big.AsSpan(0, 8), 0x7FFFFFF0UL);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal("Encrypted package is shorter than expected.", Invalid(noHmac, big).Message);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64L << 20, "no 2 GiB allocation");
        // With dataIntegrity the HMAC catches it first, as before.
        Assert.Contains("HMAC mismatch", Invalid(info, big).Message);
        // An honest file without dataIntegrity still opens (some writers leave it out).
        Assert.Equal(Plaintext, Decrypt(Container(noHmac, package)));
    }

    // ---- S3: EncryptionInfo parsing --------------------------------------------------------------------------------

    [Theory]
    [InlineData(3, 2, 0x24u, "Standard encryption")]
    [InlineData(4, 2, 0x24u, "Standard encryption")]
    [InlineData(4, 3, 0x0Cu, "extensible encryption")]
    [InlineData(4, 4, 0x24u, "unknown encryption header")]
    [InlineData(1, 1, 0u, "unknown encryption header")]
    public void S3_OnlyAgileHeadersAreRead(int major, int minor, uint flags, string kind)
    {
        var (info, _) = Parts();
        var x = (byte[])info.Clone();
        BitConverter.TryWriteBytes(x.AsSpan(0), (ushort)major);
        BitConverter.TryWriteBytes(x.AsSpan(2), (ushort)minor);
        BitConverter.TryWriteBytes(x.AsSpan(4), flags);
        var ex = Invalid(x);
        Assert.Contains(kind, ex.Message);
        Assert.Contains("not supported", ex.Message);
        Assert.True(PackageEncryption.IsNotSupported(ex));
    }

    [Theory]
    [InlineData("cipherAlgorithm=\"AES\"", "cipherAlgorithm=\"DES\"")]
    [InlineData("cipherAlgorithm=\"AES\"", "cipherAlgorithm=\"RC2\"")]
    [InlineData("cipherChaining=\"ChainingModeCBC\"", "cipherChaining=\"ChainingModeECB\"")]
    [InlineData("hashAlgorithm=\"SHA512\"", "hashAlgorithm=\"RIPEMD-160\"")]
    [InlineData("hashAlgorithm=\"SHA512\"", "hashAlgorithm=\"MD4\"")]
    [InlineData("keyBits=\"256\"", "keyBits=\"512\"")]
    [InlineData("keyBits=\"256\"", "keyBits=\"64\"")]
    [InlineData("blockSize=\"16\"", "blockSize=\"8\"")]
    [InlineData("saltSize=\"16\"", "saltSize=\"0\"")]
    [InlineData("saltSize=\"16\"", "saltSize=\"70000\"")]
    public void S3_AnAlgorithmOutsideTheSupportedSetIsNotSupported_NotAWrongPassword(string from, string to)
    {
        var (info, _) = Parts();
        foreach (var first in new[] { true, false }) // in keyData, then in the password key
        {
            var ex = Invalid(Edit(info, from, to, first));
            Assert.Contains("not supported", ex.Message);
            Assert.Contains("AES (128, 192 or 256 bits", ex.Message);
            Assert.True(PackageEncryption.IsNotSupported(ex)); // Docs reports it as "encryption not supported"
            Assert.Contains(first ? "<keyData>" : "password <encryptedKey>", ex.Message);
        }
    }

    [Theory]
    [InlineData("hashSize=\"64\"", "hashSize=\"20\"", "declares hashSize 20 for SHA512, whose hash is 64 bytes")]
    [InlineData("saltSize=\"16\"", "saltSize=\"32\"", "salt is 16 bytes, but its saltSize says 32")]
    public void S3_ADeclarationThatContradictsItselfIsAFormatError(string from, string to, string message)
    {
        var (info, _) = Parts();
        foreach (var first in new[] { true, false })
        {
            var ex = Invalid(Edit(info, from, to, first));
            Assert.Contains(message, ex.Message);
            Assert.False(PackageEncryption.IsNotSupported(ex)); // a damaged header, not an unsupported one
        }
    }

    private static byte[] Edit(byte[] info, string from, string to, bool first) => WithXml(info, x =>
    {
        int at = first ? x.IndexOf(from, StringComparison.Ordinal) : x.LastIndexOf(from, StringComparison.Ordinal);
        return x[..at] + to + x[(at + from.Length)..];
    });

    [Fact]
    public void S3_TheKeyComesFromThePasswordKeyEncryptorOnly()
    {
        var (info, package) = Parts();
        const string cert = "<keyEncryptor uri=\"http://schemas.microsoft.com/office/2006/keyEncryptor/certificate\">"
            + "<c:encryptedKey encryptedKeyValue=\"AAAAAAAAAAAAAAAAAAAAAA==\" spinCount=\"5\" saltValue=\"AAAA\"/></keyEncryptor>";
        // A certificate key encryptor after the password one no longer overwrites it: the right password opens.
        var after = WithXml(info, x => x.Replace("</keyEncryptors>", cert + "</keyEncryptors>"));
        Assert.Equal(Plaintext, Decrypt(Container(after, package)));
        // Before it as well.
        var before = WithXml(info, x => x.Replace("<keyEncryptors>", "<keyEncryptors>" + cert));
        Assert.Equal(Plaintext, Decrypt(Container(before, package)));
        // Certificate only: not supported, never "Incorrect password."
        var certOnly = WithXml(info, x => System.Text.RegularExpressions.Regex.Replace(x,
            "<keyEncryptor uri=\"http://schemas.microsoft.com/office/2006/keyEncryptor/password\">.*?</keyEncryptor>", cert));
        var certEx = Invalid(certOnly);
        Assert.Contains("certificate", certEx.Message);
        Assert.True(PackageEncryption.IsNotSupported(certEx));
        // Two password key encryptors: refused.
        var twice = WithXml(info, x =>
        {
            var m = System.Text.RegularExpressions.Regex.Match(x, "<keyEncryptor uri=\"http://schemas.microsoft.com/office/2006/keyEncryptor/password\">.*?</keyEncryptor>");
            return x.Replace(m.Value, m.Value + m.Value);
        });
        Assert.Contains("more than one password key encryptor", Invalid(twice).Message);
        // An encryptedKey in the password namespace outside the password keyEncryptor is not taken.
        var stray = WithXml(info, x => x.Replace("<keyEncryptors>", "<p:encryptedKey spinCount=\"1\"/><keyEncryptors>"));
        Assert.Equal(Plaintext, Decrypt(Container(stray, package)));
    }

    [Theory]
    [InlineData("99999999999999999999")]
    [InlineData("2147483648")]
    [InlineData("-1")]
    [InlineData("1e5")]
    [InlineData(" 5")]
    public void S3_ABadSpinCountIsAFormatError_NotAnOverflow(string spin)
    {
        var (info, _) = Parts();
        var ex = Invalid(WithXml(info, x => System.Text.RegularExpressions.Regex.Replace(x, "spinCount=\"\\d+\"", "spinCount=\"" + spin + "\"")));
        Assert.Contains("spinCount", ex.Message);
    }

    [Fact]
    public void S3_TheXmlIsBounded()
    {
        var (info, _) = Parts();
        Assert.Contains("not well formed", Invalid(WithXml(info, x => x.Replace("<encryption ", "<!DOCTYPE e [<!ENTITY a \"x\">]><encryption "))).Message);
        Assert.Contains("nested deeper", Invalid(WithXml(info, x => x.Replace("</encryption>", string.Concat(Enumerable.Repeat("<z>", 40)) + string.Concat(Enumerable.Repeat("</z>", 40)) + "</encryption>"))).Message);
        Assert.Contains("10,000 elements", Invalid(WithXml(info, x => x.Replace("</encryption>", string.Concat(Enumerable.Repeat("<z/>", 10_001)) + "</encryption>"))).Message);
        var huge = WithXml(info, x => x.Replace("</encryption>", "<!--" + new string('x', EncryptionInfoXml.MaxStreamBytes) + "--></encryption>"));
        Assert.Contains("larger than", Invalid(huge).Message);
        Assert.Contains("agile-encryption namespace", Invalid(WithXml(info, x => x.Replace("xmlns=\"http://schemas.microsoft.com/office/2006/encryption\"", "xmlns=\"urn:other\""))).Message);
        // Bad base64 stays a FormatException, as before (Docs and Sheets map it; Sheets' S-16 pins the type).
        var (_, pkg) = Parts();
        Assert.Throws<FormatException>(() => Decrypt(Container(WithXml(info, x => System.Text.RegularExpressions.Regex.Replace(x, "encryptedKeyValue=\"[^\"]*\"", "encryptedKeyValue=\"***\"")), pkg)));
        Assert.Contains("no <keyData>", Invalid(WithXml(info, x => System.Text.RegularExpressions.Regex.Replace(x, "<keyData [^>]*/>", ""))).Message);
        Assert.Contains("too short", Invalid(new byte[] { 4, 0, 4, 0 }).Message);
    }

    [Fact]
    public void S3_ReadStreamOverload_IsBoundedToo()
    {
        var (info, _) = Parts();
        Assert.Equal(AgileEncryption.SaltSize, EncryptionInfoXml.Read(new MemoryStream(info)).KeySalt.Length);
        var big = info.Concat(new byte[EncryptionInfoXml.MaxStreamBytes]).ToArray();
        Assert.Contains("larger than", Assert.Throws<InvalidDataException>(() => EncryptionInfoXml.Read(new MemoryStream(big))).Message);
    }
}

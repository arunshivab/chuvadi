using System.Text;
using Chuvadi.Internal.Crypto;

namespace Chuvadi.Internal.Tests;

/// <summary>
/// Agile encryption with the algorithms a file declares (D-436: AES-128 and SHA-1 in this train). Office 2010 writes
/// AES-128 with SHA-1; Office 2013 and later AES-256 with SHA-512; [MS-OFFCRYPTO] §2.3.4.10 allows the others tested
/// here. Every fixture is written by the shared writer with the declared algorithms and read back through the full
/// path (CFB container, EncryptionInfo, key derivation, verifier, HMAC, segments). The writers of the libraries still
/// write AES-256 with SHA-512 only, byte for byte as before.
/// </summary>
public class AgileAlgorithmTests
{
    private const string Password = "Chuvadi-Fixture-1";
    private static readonly byte[] Plaintext = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("PK fictional package, 10,000 bytes and more ", 260)));

    private static byte[] File(AgileAlgorithm keyData, AgileAlgorithm password, int spinCount = 1000, byte[]? plaintext = null)
    {
        plaintext ??= Plaintext;
        var package = new MemoryStream();
        var p = AgileEncryption.Encrypt(new MemoryStream(plaintext), plaintext.Length, Password, package, spinCount, keyData, password, CancellationToken.None);
        var info = new MemoryStream();
        EncryptionInfoXml.Write(info, p);
        var ms = new MemoryStream();
        CfbContainer.Write(ms, new List<CfbContainer.Node>
        {
            new() { Name = "EncryptionInfo", Type = CfbContainer.TypeStream, Data = info.ToArray() },
            new() { Name = "EncryptedPackage", Type = CfbContainer.TypeStream, Data = package.ToArray() },
        });
        return ms.ToArray();
    }

    private static byte[] Decrypt(byte[] file, string? password = Password)
        => EncryptedPackageReader.DecryptToPlaintextPackage(new MemoryStream(file), password, 10_000_000, CancellationToken.None);

    public static IEnumerable<object[]> Combinations()
    {
        foreach (var bits in new[] { 128, 192, 256 })
            foreach (var hash in new[] { "SHA1", "SHA256", "SHA384", "SHA512", "MD5" })
                foreach (var cfb in new[] { false, true })
                    yield return new object[] { bits, hash, cfb };
    }

    [Theory]
    [MemberData(nameof(Combinations))]
    public void EveryDeclaredCombinationDecrypts_AndAWrongPasswordIsStillAWrongPassword(int keyBits, string hash, bool cfb)
    {
        var alg = new AgileAlgorithm(hash, keyBits, 16, cfb);
        var file = File(alg, alg);
        Assert.Equal(Plaintext, Decrypt(file));
        Assert.Equal("Incorrect password.", Assert.Throws<PackagePasswordException>(() => Decrypt(file, "wrong")).Message);
    }

    [Fact]
    public void Office2010_Aes128Sha1_DeclaresWhatOffice2010Writes()
    {
        var alg = new AgileAlgorithm("SHA1", 128, 16);
        var file = File(alg, alg);
        Assert.Equal(Plaintext, Decrypt(file));
        // The declaration, as in a real Office 2010 file: keyBits 128, hashSize 20, SHA1, CBC.
        var xml = Encoding.UTF8.GetString(Info(file), 8, Info(file).Length - 8);
        Assert.Contains("saltSize=\"16\" blockSize=\"16\" keyBits=\"128\" hashSize=\"20\" cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA1\"", xml);
    }

    [Fact]
    public void TheContentAndThePasswordKeyMayDeclareDifferentAlgorithms()
    {
        Assert.Equal(Plaintext, Decrypt(File(AgileAlgorithm.Default, new AgileAlgorithm("SHA1", 128, 16))));
        Assert.Equal(Plaintext, Decrypt(File(new AgileAlgorithm("SHA1", 128, 16), AgileAlgorithm.Default)));
        Assert.Equal(Plaintext, Decrypt(File(new AgileAlgorithm("SHA256", 192, 24, Cfb: true), new AgileAlgorithm("MD5", 256, 8))));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(20)]
    [InlineData(64)]
    public void OtherSaltSizesDecrypt(int saltSize)
    {
        // Shorter than the block: the IV is padded with 0x36; longer: truncated (§2.3.4.12).
        var alg = new AgileAlgorithm("SHA1", 128, saltSize);
        Assert.Equal(Plaintext, Decrypt(File(alg, alg)));
    }

    [Fact]
    public void SHA1SpelledAsTheSpecSpellsItIsAccepted()
    {
        var alg = new AgileAlgorithm("SHA1", 128, 16);
        var file = File(alg, alg);
        var info = Info(file);
        var xml = Encoding.UTF8.GetString(info, 8, info.Length - 8).Replace("hashAlgorithm=\"SHA1\"", "hashAlgorithm=\"SHA-1\"");
        var edited = info.Take(8).Concat(Encoding.UTF8.GetBytes(xml)).ToArray();
        var p = EncryptionInfoXml.Read(edited, CancellationToken.None);
        Assert.Equal("SHA1", p.KeyData.HashName);
        Assert.Equal("SHA1", p.Password.HashName);
    }

    [Fact]
    public void EmptyAndMultiSegmentPackagesDecrypt()
    {
        var alg = new AgileAlgorithm("SHA1", 128, 16);
        Assert.Empty(Decrypt(File(alg, alg, plaintext: Array.Empty<byte>())));
        var big = new byte[3 * 4096 + 17];
        new Random(5).NextBytes(big);
        Assert.Equal(big, Decrypt(File(alg, alg, plaintext: big)));
    }

    [Fact]
    public void TamperingIsCaughtByTheIntegrityCheckWithEveryHash()
    {
        foreach (var hash in new[] { "SHA1", "SHA256", "SHA384", "SHA512", "MD5" })
        {
            var alg = new AgileAlgorithm(hash, 128, 16);
            var package = new MemoryStream();
            var p = AgileEncryption.Encrypt(new MemoryStream(Plaintext), Plaintext.Length, Password, package, 1000, alg, alg, CancellationToken.None);
            var bytes = package.ToArray();
            bytes[100] ^= 1;
            var ex = Assert.Throws<InvalidDataException>(() => AgileEncryption.Decrypt(new MemoryStream(bytes), Password, p));
            Assert.Contains("integrity check", ex.Message);
        }
    }

    [Fact]
    public void TheLibrariesStillWriteAes256Sha512_ExactlyTheAttributesWrittenBefore()
    {
        var package = new MemoryStream();
        var p = AgileEncryption.Encrypt(Plaintext, Password, package, 1000);
        Assert.Same(AgileAlgorithm.Default, p.KeyData);
        Assert.Same(AgileAlgorithm.Default, p.Password);
        var info = new MemoryStream();
        EncryptionInfoXml.Write(info, p);
        var xml = Encoding.UTF8.GetString(info.ToArray(), 8, (int)info.Length - 8);
        const string Before = "saltSize=\"16\" blockSize=\"16\" keyBits=\"256\" hashSize=\"64\" cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA512\"";
        Assert.Contains("<keyData " + Before + " saltValue=", xml);
        Assert.Contains("<p:encryptedKey spinCount=\"1000\" " + Before + " saltValue=", xml);
    }

    private static byte[] Info(byte[] file)
    {
        using var cfb = Chuvadi.Internal.Cfb.CfbReader.Open(new MemoryStream(file), null, leaveOpen: false, CancellationToken.None);
        var e = cfb.Find("EncryptionInfo")!;
        return cfb.ReadAll(e, 1 << 20, CancellationToken.None);
    }
}

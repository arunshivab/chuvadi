using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Threading;
using System.Xml;

namespace Chuvadi.Internal.Crypto;

/// <summary>
/// Reads and writes the EncryptionInfo stream of an encrypted OOXML file. The stream is a
/// little-endian framed XML document containing the agile-encryption parameters.
///
/// Format:
///   [u16 majorVersion = 4][u16 minorVersion = 4][u32 flags = 0x40][XML document]
///
/// The XML root is &lt;encryption&gt; in the namespace
///   "http://schemas.microsoft.com/office/2006/encryption"
/// containing two children:
///   &lt;keyData&gt;   — parameters for content encryption (per-segment)
///   &lt;keyEncryptors&gt;&lt;keyEncryptor uri="...passwordKeyEncryptor"&gt;
///     &lt;p:encryptedKey ... /&gt; — parameters for password-derived key encryption + verifier
/// </summary>
internal static class EncryptionInfoXml
{
    private const string NsBase = "http://schemas.microsoft.com/office/2006/encryption";
    private const string NsPassword = "http://schemas.microsoft.com/office/2006/keyEncryptor/password";

    /// <summary>Writes the EncryptionInfo stream (header + XML) into <paramref name="output"/>.</summary>
    public static void Write(Stream output, AgileEncryption.Params p)
    {
        // 8-byte header: u16 major=4, u16 minor=4, u32 flags=0x40 (agile encryption).
        Span<byte> hdr = stackalloc byte[8];
        hdr[0] = 0x04; hdr[1] = 0x00;
        hdr[2] = 0x04; hdr[3] = 0x00;
        hdr[4] = 0x40; hdr[5] = 0x00; hdr[6] = 0x00; hdr[7] = 0x00;
        output.Write(hdr);

        // Build the XML manually to match Excel's exact byte layout.
        // Excel's reference uses:
        //   - encoding="UTF-8" (uppercase)
        //   - \r\n line break after the XML declaration
        //   - Three xmlns declarations in this specific order:
        //       xmlns (default), xmlns:p, xmlns:c
        //   - No whitespace/indentation between elements
        //   - Self-closing tags ending with /> (no space before />)
        //   - No xml byte order mark
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new StringBuilder();

        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n");

        sb.Append("<encryption");
        sb.Append(" xmlns=\"http://schemas.microsoft.com/office/2006/encryption\"");
        sb.Append(" xmlns:p=\"http://schemas.microsoft.com/office/2006/keyEncryptor/password\"");
        sb.Append(" xmlns:c=\"http://schemas.microsoft.com/office/2006/keyEncryptor/certificate\">");

        // <keyData ...>
        sb.Append("<keyData");
        AppendAlgorithm(sb, p.KeyData);
        sb.Append(" saltValue=\""); sb.Append(Convert.ToBase64String(p.KeySalt)); sb.Append("\"/>");

        // <dataIntegrity ...>
        sb.Append("<dataIntegrity");
        sb.Append(" encryptedHmacKey=\""); sb.Append(Convert.ToBase64String(p.EncryptedHmacKey)); sb.Append("\"");
        sb.Append(" encryptedHmacValue=\""); sb.Append(Convert.ToBase64String(p.EncryptedHmacValue)); sb.Append("\"/>");

        // <keyEncryptors><keyEncryptor uri="...password"><p:encryptedKey .../></keyEncryptor></keyEncryptors>
        sb.Append("<keyEncryptors>");
        sb.Append("<keyEncryptor uri=\"http://schemas.microsoft.com/office/2006/keyEncryptor/password\">");
        sb.Append("<p:encryptedKey");
        sb.Append(" spinCount=\""); sb.Append(p.SpinCount.ToString(inv)); sb.Append("\"");
        AppendAlgorithm(sb, p.Password);
        sb.Append(" saltValue=\""); sb.Append(Convert.ToBase64String(p.VerifierSalt)); sb.Append("\"");
        sb.Append(" encryptedVerifierHashInput=\""); sb.Append(Convert.ToBase64String(p.EncryptedVerifierHashInput)); sb.Append("\"");
        sb.Append(" encryptedVerifierHashValue=\""); sb.Append(Convert.ToBase64String(p.EncryptedVerifierHashValue)); sb.Append("\"");
        sb.Append(" encryptedKeyValue=\""); sb.Append(Convert.ToBase64String(p.EncryptedKeyValue)); sb.Append("\"/>");
        sb.Append("</keyEncryptor>");
        sb.Append("</keyEncryptors>");

        sb.Append("</encryption>");

        var xmlBytes = Encoding.UTF8.GetBytes(sb.ToString());
        output.Write(xmlBytes, 0, xmlBytes.Length);
    }

    /// <summary>
    /// The algorithm attributes, in Excel's order. For <see cref="AgileAlgorithm.Default"/> this is exactly what was
    /// written before the algorithms were carried in the parameters:
    /// saltSize="16" blockSize="16" keyBits="256" hashSize="64" cipherAlgorithm="AES" cipherChaining="ChainingModeCBC" hashAlgorithm="SHA512".
    /// </summary>
    private static void AppendAlgorithm(StringBuilder sb, AgileAlgorithm a)
    {
        var inv = CultureInfo.InvariantCulture;
        sb.Append(" saltSize=\"").Append(a.SaltSize.ToString(inv)).Append("\" blockSize=\"").Append(AgileAlgorithm.BlockSize.ToString(inv))
          .Append("\" keyBits=\"").Append(a.KeyBits.ToString(inv)).Append("\" hashSize=\"").Append(a.HashSize.ToString(inv))
          .Append("\" cipherAlgorithm=\"AES\" cipherChaining=\"").Append(a.Chaining).Append("\" hashAlgorithm=\"").Append(a.HashName).Append('"');
    }

    /// <summary>The largest EncryptionInfo stream read (S3); a real one is about 1 KB.</summary>
    public const int MaxStreamBytes = 1024 * 1024;

    private const int MaxDepth = 32;
    private const int MaxElements = 10_000;
    private const string NsCertificate = "http://schemas.microsoft.com/office/2006/keyEncryptor/certificate";

    /// <summary>
    /// Reads the EncryptionInfo stream (at most <see cref="MaxStreamBytes"/>) and returns the parsed agile-encryption
    /// parameters. See <see cref="Read(byte[], CancellationToken)"/>.
    /// </summary>
    public static AgileEncryption.Params Read(Stream input) => Read(input, CancellationToken.None);

    /// <summary>As <see cref="Read(Stream)"/>, observing <paramref name="cancellationToken"/>.</summary>
    public static AgileEncryption.Params Read(Stream input, CancellationToken cancellationToken)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int n;
        while ((n = input.Read(chunk, 0, chunk.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (buffer.Length + n > MaxStreamBytes)
                throw new InvalidDataException($"The EncryptionInfo stream is larger than {MaxStreamBytes:N0} bytes; it is not a valid encryption header.");
            buffer.Write(chunk, 0, n);
        }
        return Read(buffer.ToArray(), cancellationToken);
    }

    /// <summary>
    /// Parses an EncryptionInfo stream (S3, Slides review). Every problem is an <see cref="InvalidDataException"/> with a
    /// message that says what is wrong, so it is never mistaken for a wrong password:
    /// <list type="bullet">
    /// <item>the 8-byte header must be agile encryption, version 4.4 with flags 0x40; Standard (Office 2007) and
    /// extensible encryption are named as not supported;</item>
    /// <item>the XML is read with DTDs prohibited, no resolver, a depth of at most 32, at most 10,000 elements and
    /// <see cref="MaxStreamBytes"/> characters, observing the token;</item>
    /// <item>the root is <c>encryption</c> in the encryption namespace; <c>keyData</c> and <c>dataIntegrity</c> are its
    /// children; the key comes only from the <c>keyEncryptor</c> whose <c>uri</c> is the password key encryptor, read
    /// as <c>encryptedKey</c> in the password namespace. A certificate key encryptor is skipped; a file with no
    /// password key encryptor, or two of them, is refused;</item>
    /// <item>both <c>keyData</c> and the password key must declare what <see cref="AgileEncryption"/> implements, and
    /// the declarations are carried into the parameters: cipher AES with 128, 192 or 256 key bits and a 16-byte block;
    /// chaining ChainingModeCBC or ChainingModeCFB; hash SHA1 (also spelled SHA-1), SHA256, SHA384, SHA512 or MD5,
    /// with the hash size that hash has; a salt size from 1 to 65,536 that matches the salt. Anything else (DES, RC2,
    /// RIPEMD, a hash size that doesn't match, …) is refused as not supported;</item>
    /// <item>numbers are parsed with TryParse (a <c>spinCount</c> past <see cref="int.MaxValue"/>, or a negative one,
    /// is refused); bad base64 is the <see cref="FormatException"/> it always was; the salt, verifier and key lengths are checked.</item>
    /// </list>
    /// </summary>
    public static AgileEncryption.Params Read(byte[] data, CancellationToken cancellationToken)
    {
        if (data.Length > MaxStreamBytes)
            throw new InvalidDataException($"The EncryptionInfo stream is larger than {MaxStreamBytes:N0} bytes; it is not a valid encryption header.");
        if (data.Length < 8)
            throw new InvalidDataException("The EncryptionInfo stream is too short to hold its header.");
        int major = data[0] | data[1] << 8, minor = data[2] | data[3] << 8;
        uint flags = (uint)(data[4] | data[5] << 8 | data[6] << 16 | data[7] << 24);
        if (major != 4 || minor != 4 || flags != 0x40)
        {
            string kind = minor == 2 && major is 2 or 3 or 4 ? "Standard encryption (as Office 2007 writes it)"
                : minor == 3 && major is 3 or 4 ? "extensible encryption"
                : "an unknown encryption header";
            throw PackageEncryption.NotSupported(
                $"The file uses {kind}, EncryptionInfo version {major}.{minor} with flags 0x{flags:X}. That is not supported; only agile encryption (version 4.4) can be read.");
        }

        var p = new AgileEncryption.Params();
        bool sawKeyData = false, sawRoot = false;
        int passwordKeys = 0, certificateKeys = 0, elements = 0;
        try
        {
            using var r = XmlReader.Create(new MemoryStream(data, 8, data.Length - 8, writable: false), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxStreamBytes,
                IgnoreWhitespace = true,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
                CloseInput = true,
            });
            string? keyEncryptorUri = null;
            int keyEncryptorDepth = -1;
            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.EndElement && r.Depth == keyEncryptorDepth) { keyEncryptorUri = null; keyEncryptorDepth = -1; continue; }
                if (r.NodeType != XmlNodeType.Element) continue;
                if ((++elements & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (elements > MaxElements) throw new InvalidDataException($"The EncryptionInfo XML has more than {MaxElements:N0} elements.");
                if (r.Depth >= MaxDepth) throw new InvalidDataException($"The EncryptionInfo XML is nested deeper than {MaxDepth}.");
                if (r.Depth == 0)
                {
                    if (r.LocalName != "encryption" || r.NamespaceURI != NsBase)
                        throw new InvalidDataException("The EncryptionInfo XML has no <encryption> root in the agile-encryption namespace.");
                    sawRoot = true;
                    continue;
                }
                if (r.Depth == 1 && r.NamespaceURI == NsBase)
                {
                    switch (r.LocalName)
                    {
                        case "keyData":
                            if (sawKeyData) throw new InvalidDataException("The EncryptionInfo XML has more than one <keyData>.");
                            sawKeyData = true;
                            p.KeyData = ReadAlgorithm(r, "<keyData>");
                            p.KeySalt = Base64(r, "saltValue", "<keyData>");
                            break;
                        case "dataIntegrity":
                            p.EncryptedHmacKey = Base64(r, "encryptedHmacKey", "<dataIntegrity>");
                            p.EncryptedHmacValue = Base64(r, "encryptedHmacValue", "<dataIntegrity>");
                            break;
                    }
                    continue;
                }
                if (r.Depth == 2 && r.LocalName == "keyEncryptor" && r.NamespaceURI == NsBase)
                {
                    keyEncryptorUri = r.GetAttribute("uri");
                    keyEncryptorDepth = r.IsEmptyElement ? -1 : r.Depth;
                    if (keyEncryptorUri == NsCertificate) certificateKeys++;
                    continue;
                }
                if (r.Depth == 3 && keyEncryptorUri == NsPassword && r.LocalName == "encryptedKey" && r.NamespaceURI == NsPassword)
                {
                    if (++passwordKeys > 1) throw new InvalidDataException("The EncryptionInfo XML has more than one password key encryptor.");
                    p.Password = ReadAlgorithm(r, "the password <encryptedKey>");
                    var spin = r.GetAttribute("spinCount");
                    if (spin is null) p.SpinCount = AgileEncryption.DefaultSpinCount;
                    else if (!int.TryParse(spin, NumberStyles.None, CultureInfo.InvariantCulture, out p.SpinCount))
                        throw new InvalidDataException($"The password <encryptedKey>'s spinCount \"{Shorten(spin)}\" is not a number from 0 to {int.MaxValue:N0}.");
                    p.VerifierSalt = Base64(r, "saltValue", "the password <encryptedKey>");
                    p.EncryptedVerifierHashInput = Base64(r, "encryptedVerifierHashInput", "the password <encryptedKey>");
                    p.EncryptedVerifierHashValue = Base64(r, "encryptedVerifierHashValue", "the password <encryptedKey>");
                    p.EncryptedKeyValue = Base64(r, "encryptedKeyValue", "the password <encryptedKey>");
                }
            }
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException("The EncryptionInfo XML is not well formed: " + ex.Message, ex);
        }
        if (!sawRoot) throw new InvalidDataException("The EncryptionInfo XML is empty.");
        if (!sawKeyData) throw new InvalidDataException("The EncryptionInfo XML has no <keyData>.");
        if (passwordKeys == 0)
            throw certificateKeys > 0
                ? PackageEncryption.NotSupported("The file is encrypted for a certificate, not with a password, which is not supported.")
                : new InvalidDataException("The EncryptionInfo XML has no password key encryptor.");
        if (p.KeySalt.Length != p.KeyData.SaltSize)
            throw new InvalidDataException($"The <keyData> salt is {p.KeySalt.Length} bytes, but its saltSize says {p.KeyData.SaltSize}.");
        if (p.VerifierSalt.Length != p.Password.SaltSize)
            throw new InvalidDataException($"The password <encryptedKey> salt is {p.VerifierSalt.Length} bytes, but its saltSize says {p.Password.SaltSize}.");
        if (p.EncryptedVerifierHashInput.Length == 0 || p.EncryptedVerifierHashValue.Length == 0 || p.EncryptedKeyValue.Length == 0)
            throw new InvalidDataException("The password key is missing its verifier or its encrypted key.");
        return p;
    }

    private const string Supported = "agile encryption can be read with AES (128, 192 or 256 bits; CBC or CFB chaining) and SHA-1, SHA-256, SHA-384, SHA-512 or MD5";

    /// <summary>The algorithm attributes of keyData or the password key, checked against what AgileEncryption implements.</summary>
    private static AgileAlgorithm ReadAlgorithm(XmlReader r, string where)
    {
        var cipher = Required(r, "cipherAlgorithm", where);
        if (cipher != "AES") NotSupported("cipherAlgorithm", cipher, where);
        var chaining = Required(r, "cipherChaining", where);
        bool cfb = chaining switch
        {
            "ChainingModeCBC" => false,
            "ChainingModeCFB" => true,
            _ => NotSupported<bool>("cipherChaining", chaining, where),
        };
        var hash = Required(r, "hashAlgorithm", where);
        if (hash == "SHA-1") hash = "SHA1"; // [MS-OFFCRYPTO] spells it SHA-1; Office writes SHA1
        int hashSize = AgileAlgorithm.HashSizeOf(hash) ?? NotSupported<int>("hashAlgorithm", hash, where);
        int keyBits = Number(r, "keyBits", where);
        if (keyBits is not (128 or 192 or 256)) NotSupported("keyBits", keyBits.ToString(CultureInfo.InvariantCulture), where);
        int blockSize = Number(r, "blockSize", where);
        if (blockSize != AgileAlgorithm.BlockSize) NotSupported("blockSize", blockSize.ToString(CultureInfo.InvariantCulture), where);
        int declaredHashSize = Number(r, "hashSize", where);
        if (declaredHashSize != hashSize)
            throw new InvalidDataException($"The EncryptionInfo {where} declares hashSize {declaredHashSize} for {hash}, whose hash is {hashSize} bytes.");
        int saltSize = Number(r, "saltSize", where);
        if (saltSize is < 1 or > 65_536) NotSupported("saltSize", saltSize.ToString(CultureInfo.InvariantCulture), where);
        return new AgileAlgorithm(hash, keyBits, saltSize, cfb);
    }

    private static string Required(XmlReader r, string attribute, string where)
        => r.GetAttribute(attribute) ?? throw new InvalidDataException($"The EncryptionInfo {where} has no {attribute}.");

    private static int Number(XmlReader r, string attribute, string where)
    {
        var v = Required(r, attribute, where);
        if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out int n))
            throw new InvalidDataException($"The EncryptionInfo {where}'s {attribute} \"{Shorten(v)}\" is not a number.");
        return n;
    }

    private static void NotSupported(string attribute, string value, string where) => NotSupported<int>(attribute, value, where);

    private static T NotSupported<T>(string attribute, string value, string where)
        => throw PackageEncryption.NotSupported(
            $"The file's encryption uses {attribute} \"{Shorten(value)}\" in {where}, which is not supported; {Supported}.");

    /// <summary>
    /// A base64 attribute. Bad base64 stays the <see cref="FormatException"/> it was before this change: Docs and
    /// Sheets already report it as their format exception, and Sheets' S-16 check pins that inner type.
    /// </summary>
    private static byte[] Base64(XmlReader r, string name, string where)
    {
        var v = r.GetAttribute(name);
        return v is null ? Array.Empty<byte>() : Convert.FromBase64String(v);
    }

    private static string Shorten(string v) => v.Length > 40 ? v[..40] + "…" : v;
}

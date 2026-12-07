using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Chuvadi.Docs.Internal.Odf.Crypto;
using Chuvadi.Docs.Model;
using static Chuvadi.Docs.ManualTests.Program;

namespace Chuvadi.Docs.ManualTests;

/// <summary>
/// Docs 2.5.0, Q-ODT1 (D-436): password-protected OpenDocument text.
/// <para>Two kinds of fixtures:</para>
/// <list type="bullet">
/// <item>three files made with LibreOffice 24.2 from fictional text, one per kind, embedded in this assembly:
/// AES-256-CBC (LibreOffice's default), Blowfish CFB (saved as ODF 1.1), and "wholesome" AES-256-GCM with Argon2id
/// (experimental mode); the password is Chuvadi-Fixture-1, and each holds a Tamil line and one picture;</item>
/// <item>files encrypted here, from an in-memory .odt, by a test-side encryptor written from the ODF specification and
/// the fixtures above, for what LibreOffice does not write by default: AES-128 and AES-192, AES-GCM on single entries,
/// a SHA-1 start key, a Windows-1252 password, StarOffice's faulty SHA-1, and every limit and error.</item>
/// </list>
/// </summary>
public static class OdtEncryptionTests
{
    private const string Password = "Chuvadi-Fixture-1";
    private const string Tamil = "நோயாளி அறிக்கை";
    private const string Mf = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    public static void Run(string outDir)
    {
        LibreOfficeFiles(outDir);
        OtherAlgorithms();
        LegacyPasswords();
        Limits();
        Errors();
    }

    // ---- LibreOffice's own files ---------------------------------------------------------------------------------

    internal static byte[] Fixture(string name)
    {
        using var s = typeof(OdtEncryptionTests).Assembly.GetManifestResourceStream("Fixtures." + name)
            ?? throw new InvalidOperationException("fixture missing: " + name);
        var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static void LibreOfficeFiles(string outDir)
    {
        foreach (var (file, kind) in new[]
        {
            ("odt-aes256-cbc.odt", "AES-256-CBC, PBKDF2, SHA-256 start key (LibreOffice's default)"),
            ("odt-blowfish-cfb.odt", "Blowfish CFB, PBKDF2, SHA-1 start key (LibreOffice saving ODF 1.1)"),
            ("odt-wholesome-aes256-gcm.odt", "wholesome AES-256-GCM, Argon2id (LibreOffice 24.2 experimental)"),
        })
        {
            Check($"Q-ODT1, LibreOffice-made {kind}: opens with its password, text, Tamil and picture intact; wrong and missing passwords named", () =>
            {
                var bytes = Fixture(file);
                var d = Document.LoadOdt(new MemoryStream(bytes), Password);
                var text = d.GetText();
                AssertContains(text, "Encrypted fixture (fictional). Tamil: " + Tamil, "text");
                AssertContains(text, "Paragraph 2 of the fixture", "the last paragraph");
                var pic = d.GetImagePlacements().Single().Image;
                AssertTrue(pic.ContentType == "image/png" && pic.Bytes.Length == 3551 && pic.Bytes.AsSpan(1, 3).SequenceEqual("PNG"u8), "the picture: " + pic.Bytes.Length);
                var wrong = Catch(() => Document.LoadOdt(new MemoryStream(bytes), "Chuvadi-Fixture-2"));
                AssertTrue(wrong is DocxPasswordRequiredException { Message: "Incorrect password." }, "wrong password: " + wrong?.Message);
                var none = Catch(() => Document.LoadOdt(new MemoryStream(bytes)));
                AssertTrue(none is DocxPasswordRequiredException && none.Message.Contains("supply a password"), "no password: " + none?.Message);
                var empty = Catch(() => Document.LoadOdt(new MemoryStream(bytes), ""));
                AssertTrue(empty is DocxPasswordRequiredException && empty.Message.Contains("supply a password"), "empty password");
                // The loaded document saves as an ordinary .docx and reads back.
                var ms = new MemoryStream();
                d.SaveTo(ms);
                ms.Position = 0;
                AssertContains(Document.Load(ms).GetText(), Tamil, "saved as .docx and read back");
                if (file.Contains("aes256-cbc")) d.SaveTo(Path.Combine(outDir, "odt-encrypted-to-docx.docx"));
            });
        }

        Check("Q-ODT1: a plain .odt ignores the password; the path overloads and a cancelled token behave as for .docx", () =>
        {
            var plain = OdtImportTests.Odt("<text:p>Plain</text:p>");
            AssertTrue(Document.LoadOdt(new MemoryStream(plain), "unused").GetText().StartsWith("Plain"), "plain with a password");
            var path = Path.Combine(Path.GetTempPath(), "chuvadi-odt-enc-" + Guid.NewGuid().ToString("N") + ".odt");
            File.WriteAllBytes(path, Fixture("odt-blowfish-cfb.odt"));
            try
            {
                AssertContains(Document.LoadOdt(path, Password).GetText(), Tamil, "path, password");
                AssertContains(Document.LoadOdt(path, Password, DocxReaderOptions.ForUntrustedInput()).GetText(), Tamil, "path, password, options");
            }
            finally { File.Delete(path); }
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            AssertThrows<OperationCanceledException>(() => Document.LoadOdt(new MemoryStream(Fixture("odt-wholesome-aes256-gcm.odt")), Password, null, cts.Token), "cancelled");
        });
    }

    // ---- Other algorithms, encrypted here ------------------------------------------------------------------------

    private static void OtherAlgorithms()
    {
        Check("Q-ODT1: AES-128-CBC, AES-192-CBC and AES-256-CBC with SHA-1 and SHA-256 start keys and both checksums", () =>
        {
            foreach (var cipher in new[] { Cipher.Aes128Cbc, Cipher.Aes192Cbc, Cipher.Aes256Cbc })
                foreach (var sk in new[] { StartKey.Sha1, StartKey.Sha256 })
                    foreach (var sum in new[] { Sum.Sha1, Sum.Sha256 })
                    {
                        var file = Encrypt(Plain(), new Spec { Cipher = cipher, StartKey = sk, Sum = sum });
                        AssertContains(Document.LoadOdt(new MemoryStream(file), Password).GetText(), "Secret " + Tamil, $"{cipher} {sk} {sum}");
                        AssertThrows<DocxPasswordRequiredException>(() => Document.LoadOdt(new MemoryStream(file), "wrong"), $"{cipher} wrong");
                    }
        });

        Check("Q-ODT1: AES-GCM (128, 192, 256) on single entries with PBKDF2, and wholesome with PBKDF2 instead of Argon2id", () =>
        {
            foreach (var cipher in new[] { Cipher.Aes128Gcm, Cipher.Aes192Gcm, Cipher.Aes256Gcm })
            {
                var file = Encrypt(Plain(), new Spec { Cipher = cipher, StartKey = StartKey.Sha256, Sum = Sum.None });
                AssertContains(Document.LoadOdt(new MemoryStream(file), Password).GetText(), "Secret", cipher.ToString());
                AssertTrue(Catch(() => Document.LoadOdt(new MemoryStream(file), "wrong")) is DocxPasswordRequiredException { Message: "Incorrect password." }, cipher + " wrong");
            }
            var whole = Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Gcm, StartKey = StartKey.Sha256, Sum = Sum.None, Wholesome = true });
            AssertContains(Document.LoadOdt(new MemoryStream(whole), Password).GetText(), "Secret", "wholesome, PBKDF2");
        });

        Check("Q-ODT1: wholesome with Argon2id at other settings (1 to 4 lanes, 64 KiB to 64 MiB) decrypts; time is measured", () =>
        {
            foreach (var (t, m, p) in new[] { (1, 64, 1), (2, 1024, 2), (3, 65_536, 4) })
            {
                var file = Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Gcm, StartKey = StartKey.Sha256, Sum = Sum.None, Wholesome = true, Argon2 = (t, m, p) });
                var sw = Stopwatch.StartNew();
                AssertContains(Document.LoadOdt(new MemoryStream(file), Password).GetText(), "Secret", $"argon2 t={t} m={m} p={p}");
                Console.WriteLine($"        Argon2id t={t} m={m} KiB p={p}: {sw.ElapsedMilliseconds} ms");
            }
        });

        Check("Q-ODT1: only some entries encrypted, and an encrypted picture, read as LibreOffice reads them", () =>
        {
            var png = MiniPng();
            var plain = OdtImportTests.Odt("<text:p>Secret " + Tamil + "<draw:frame svg:width=\"1cm\" svg:height=\"1cm\" text:anchor-type=\"as-char\"><draw:image xlink:href=\"Pictures/p.png\"/></draw:frame></text:p>",
                extra: new[] { ("Pictures/p.png", png) });
            var file = Encrypt(plain, new Spec { Cipher = Cipher.Aes256Cbc, StartKey = StartKey.Sha256, Sum = Sum.Sha256, Only = new[] { "content.xml", "Pictures/p.png" } });
            var d = Document.LoadOdt(new MemoryStream(file), Password);
            AssertContains(d.GetText(), "Secret", "text");
            AssertTrue(d.GetImagePlacements().Single().Image.Bytes.AsSpan().SequenceEqual(png), "the picture, byte for byte");
        });
    }

    // ---- Passwords StarOffice and old LibreOffice wrote ------------------------------------------------------------

    private static void LegacyPasswords()
    {
        Check("Q-ODT1: a password StarOffice encoded as Windows-1252 opens (tried after UTF-8, as LibreOffice does)", () =>
        {
            const string pw = "Größe-ÄÖÜ-€";
            var file = Encrypt(Plain(), new Spec { Cipher = Cipher.Blowfish, StartKey = StartKey.Sha1, Sum = Sum.Sha1, PasswordBytes = Cp1252(pw) });
            AssertContains(Document.LoadOdt(new MemoryStream(file), pw).GetText(), "Secret", "Windows-1252 start key");
            AssertThrows<DocxPasswordRequiredException>(() => Document.LoadOdt(new MemoryStream(file), "Grosse"), "another password");
        });

        Check("Q-ODT1: StarOffice's faulty SHA-1 (LibreOffice before 6.1, a 52- to 55-byte password) opens, for every affected length", () =>
        {
            foreach (int len in new[] { 52, 53, 54, 55 })
            {
                var pw = new string('k', len - 4) + "1234";
                AssertTrue(StarOfficeSha1.Differs(Encoding.UTF8.GetByteCount(pw)), "an affected length");
                var file = Encrypt(Plain(), new Spec { Cipher = Cipher.Blowfish, StartKey = StartKey.Sha1, Sum = Sum.Sha1Faulty, FaultyStartKey = true, PasswordOverride = pw });
                AssertContains(Document.LoadOdt(new MemoryStream(file), pw).GetText(), "Secret", "faulty SHA-1, " + len);
            }
        });

        Check("Q-ODT1: an AES file that names no start key but used SHA-256 (LibreOffice 3.6 and earlier) opens", () =>
        {
            var file = Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Cbc, StartKey = StartKey.Sha256, Sum = Sum.Sha1, OmitStartKey = true });
            AssertContains(Document.LoadOdt(new MemoryStream(file), Password).GetText(), "Secret", "SHA-256 tried when none is named");
        });
    }

    // ---- Limits --------------------------------------------------------------------------------------------------

    private static void Limits()
    {
        Check("Q-ODT1 limits: PBKDF2 iterations over MaxSpinCount, Argon2id memory and passes over their limits, all before any work", () =>
        {
            var spin = Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Cbc, StartKey = StartKey.Sha256, Sum = Sum.Sha256, Iterations = 600_000, FakeIterations = true });
            var sw = Stopwatch.StartNew();
            var ex = Catch(() => Document.LoadOdt(new MemoryStream(spin), Password));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.SpinCount, Actual: 600_000, Allowed: 500_000 }, "spin count: " + ex?.Message);
            AssertTrue(sw.ElapsedMilliseconds < 2000, "refused before deriving: " + sw.ElapsedMilliseconds + " ms");

            var mem = Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Gcm, StartKey = StartKey.Sha256, Sum = Sum.None, Wholesome = true, Argon2 = (3, 1 << 22, 4), FakeIterations = true });
            ex = Catch(() => Document.LoadOdt(new MemoryStream(mem), Password));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.Argon2Memory, Actual: 1 << 22, Allowed: 262_144 } s && s.Message.Contains("ForTrustedInput"), "argon2 memory: " + ex?.Message);
            ex = Catch(() => Document.LoadOdt(new MemoryStream(mem), Password, DocxReaderOptions.ForUntrustedInput()));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.Argon2Memory, Allowed: 131_072 }, "untrusted: " + ex?.Message);

            var passes = Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Gcm, StartKey = StartKey.Sha256, Sum = Sum.None, Wholesome = true, Argon2 = (11, 64, 1), FakeIterations = true });
            ex = Catch(() => Document.LoadOdt(new MemoryStream(passes), Password));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.Argon2Iterations, Actual: 11, Allowed: 10 }, "argon2 passes: " + ex?.Message);
            AssertTrue(DocxReaderOptions.ForTrustedInput().MaxArgon2MemoryKib == 2_097_152 && DocxReaderOptions.ForTrustedInput().MaxArgon2Iterations == 32, "trusted");
            AssertTrue(DocxReaderOptions.CreateUnrestricted().MaxArgon2MemoryKib is null && DocxReaderOptions.CreateUnrestricted().MaxArgon2Iterations is null, "unrestricted");
            AssertTrue(new DocxReaderOptions().MaxArgon2MemoryKib == 262_144 && new DocxReaderOptions().MaxArgon2Iterations == 10, "defaults");
        });

        Check("Q-ODT1 limits: a decrypted part is inflated within MaxPartBytes, the compression ratio and its declared size", () =>
        {
            // 40 MB of one character in content.xml compresses about 1,000:1, past the 200:1 default.
            var bomb = OdtImportTests.Odt("<text:p>" + new string('a', 40_000_000) + "</text:p>");
            var file = Encrypt(bomb, new Spec { Cipher = Cipher.Aes256Cbc, StartKey = StartKey.Sha256, Sum = Sum.Sha256, Only = new[] { "content.xml" } });
            var ex = Catch(() => Document.LoadOdt(new MemoryStream(file), Password));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.CompressionRatio }, "ratio: " + ex?.Message);
            ex = Catch(() => Document.LoadOdt(new MemoryStream(file), Password, new DocxReaderOptions { MaxCompressionRatio = null, MaxPartBytes = 1_000_000 }));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.PartBytes }, "part bytes: " + ex?.Message);
            var lying = Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Cbc, StartKey = StartKey.Sha256, Sum = Sum.Sha256, DeclaredSizeDelta = -50 });
            ex = Catch(() => Document.LoadOdt(new MemoryStream(lying), Password));
            AssertTrue(ex is DocxFormatException && ex.Message.Contains("more than its declared"), "declared size: " + ex?.Message);
        });
    }

    // ---- Errors --------------------------------------------------------------------------------------------------

    private static void Errors()
    {
        Check("Q-ODT1 errors: encryption Docs does not read is \"not supported\", named; damaged encryption data is a format error, named", () =>
        {
            foreach (var (edit, what) in new (Func<string, string>, string)[]
            {
                (x => x.Replace("http://www.w3.org/2001/04/xmlenc#aes256-cbc", "http://www.w3.org/2001/04/xmlenc#tripledes-cbc"), "the algorithm"),
                (x => x.Replace("http://www.w3.org/2000/09/xmldsig#sha256", "urn:example:md4"), "the start-key generation"),
                (x => x.Replace("manifest:key-derivation-name=\"PBKDF2\"", "manifest:key-derivation-name=\"scrypt\""), "the key derivation"),
                (x => x.Replace("#sha256-1k", "#md5-1k"), "the checksum"),
            })
            {
                var file = EditManifest(Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Cbc, StartKey = StartKey.Sha256, Sum = Sum.Sha256 }), edit);
                var ex = Catch(() => Document.LoadOdt(new MemoryStream(file), Password));
                AssertTrue(ex is DocxPasswordRequiredException && ex.Message.StartsWith("The document's encryption is not supported: " + what), what + ": " + ex?.Message);
            }
            foreach (var (edit, what) in new (Func<string, string>, string)[]
            {
                (x => System.Text.RegularExpressions.Regex.Replace(x, "manifest:initialisation-vector=\"[^\"]*\"", "manifest:initialisation-vector=\"AAAA\""), "initialisation vector"),
                (x => System.Text.RegularExpressions.Regex.Replace(x, "manifest:salt=\"[^\"]*\"", "manifest:salt=\"***\""), "invalid base64 salt"),
                (x => System.Text.RegularExpressions.Regex.Replace(x, "manifest:iteration-count=\"[^\"]*\"", "manifest:iteration-count=\"-5\""), "not a number"),
                (x => System.Text.RegularExpressions.Regex.Replace(x, " manifest:checksum-type=\"[^\"]*\" manifest:checksum=\"[^\"]*\"", ""), "has no checksum"),
            })
            {
                var file = EditManifest(Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Cbc, StartKey = StartKey.Sha256, Sum = Sum.Sha256 }), edit);
                var ex = Catch(() => Document.LoadOdt(new MemoryStream(file), Password));
                AssertTrue(ex is DocxFormatException && !(ex is DocxSecurityLimitException) && ex.Message.Contains(what), what + ": " + ex?.GetType().Name + " " + ex?.Message);
            }
        });

        Check("Q-ODT1 errors: damage after the password checked out, a GCM IV that disagrees, and a package encrypted twice", () =>
        {
            // The checksum covers only the first 1 KiB, so a part cut short after it decrypts with the right key and is
            // then a damaged part, not a password problem. (Bytes changed there may still inflate, to other text: CBC and
            // CFB carry no integrity check past the checksum, in LibreOffice as here; AES-GCM does, below.)
            // Random letters, so the part deflates to well over 1 KiB and the damage falls after what the checksum covers.
            var rnd = new Random(7);
            var big = OdtImportTests.Odt("<text:p>" + string.Concat(Enumerable.Range(0, 6000).Select(_ => (char)('a' + rnd.Next(26)))) + "</text:p>");
            var file = Encrypt(big, new Spec { Cipher = Cipher.Blowfish, StartKey = StartKey.Sha1, Sum = Sum.Sha1, Only = new[] { "content.xml" } });
            AssertTrue(EntryLength(file, "content.xml") > 2500, "the encrypted part is over 2.5 KB: " + EntryLength(file, "content.xml"));
            file = Rewrite(file, (name, bytes) => name == "content.xml" ? bytes.AsSpan(0, 2000).ToArray() : bytes);
            var ex = Catch(() => Document.LoadOdt(new MemoryStream(file), Password));
            AssertTrue(ex is DocxFormatException && !(ex is DocxSecurityLimitException), "damaged: " + ex?.GetType().Name + " " + ex?.Message);

            var gcm = Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Gcm, StartKey = StartKey.Sha256, Sum = Sum.None });
            gcm = DamageEntry(gcm, "content.xml", at: 0);
            ex = Catch(() => Document.LoadOdt(new MemoryStream(gcm), Password));
            AssertTrue(ex is DocxFormatException && ex.Message.Contains("starts with an IV other than"), "GCM IV: " + ex?.Message);
            // AES-GCM authenticates every byte: a change anywhere is caught (as a wrong key, since a tag cannot tell the two apart).
            var gcm2 = DamageEntry(Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Gcm, StartKey = StartKey.Sha256, Sum = Sum.None }), "content.xml", at: 40);
            ex = Catch(() => Document.LoadOdt(new MemoryStream(gcm2), Password));
            AssertTrue(ex is DocxPasswordRequiredException { Message: "Incorrect password." }, "GCM body changed: " + ex?.Message);

            var inner = Encrypt(Plain(), new Spec { Cipher = Cipher.Aes256Cbc, StartKey = StartKey.Sha256, Sum = Sum.Sha256 });
            var twice = Encrypt(inner, new Spec { Cipher = Cipher.Aes256Gcm, StartKey = StartKey.Sha256, Sum = Sum.None, Wholesome = true });
            ex = Catch(() => Document.LoadOdt(new MemoryStream(twice), Password));
            AssertTrue(ex is DocxFormatException && ex.Message.Contains("encrypted again"), "twice: " + ex?.Message);
        });
    }

    // ---- The test-side encryptor ----------------------------------------------------------------------------------

    private enum Cipher { Blowfish, Aes128Cbc, Aes192Cbc, Aes256Cbc, Aes128Gcm, Aes192Gcm, Aes256Gcm }
    private enum StartKey { Sha1, Sha256 }
    private enum Sum { None, Sha1, Sha256, Sha1Faulty }

    private sealed class Spec
    {
        public Cipher Cipher;
        public StartKey StartKey;
        public Sum Sum;
        public bool Wholesome;
        public (int T, int M, int P)? Argon2;
        public int Iterations = 1000;
        public bool FakeIterations;          // declare Iterations / Argon2 but derive with cheap settings (the file is refused before)
        public string[]? Only;
        public byte[]? PasswordBytes;        // the start key's input, when not UTF-8
        public string? PasswordOverride;
        public bool FaultyStartKey;
        public bool OmitStartKey;
        public int DeclaredSizeDelta;
    }

    private static byte[] Plain() => OdtImportTests.Odt("<text:p>Secret " + Tamil + "</text:p>", meta: "<dc:title>Fixture</dc:title>");

    private static byte[] Encrypt(byte[] plainOdt, Spec spec)
    {
        var entries = new List<(string Name, byte[] Bytes)>();
        using (var z = new ZipArchive(new MemoryStream(plainOdt), ZipArchiveMode.Read))
            foreach (var e in z.Entries)
            {
                using var s = e.Open();
                var ms = new MemoryStream();
                s.CopyTo(ms);
                entries.Add((e.FullName, ms.ToArray()));
            }
        if (spec.Wholesome)
        {
            var (blob, data) = EncryptEntry("encrypted-package", plainOdt, spec);
            return Zip(new[] { ("mimetype", Encoding.ASCII.GetBytes("application/vnd.oasis.opendocument.text"), false), ("encrypted-package", blob, false) },
                Manifest(new[] { ("encrypted-package", data) }));
        }
        var outEntries = new List<(string, byte[], bool)>();
        var datas = new List<(string, string)>();
        foreach (var (name, bytes) in entries)
        {
            if (name == "META-INF/manifest.xml") continue;
            if (name == "mimetype" || (spec.Only is not null && !spec.Only.Contains(name))) { outEntries.Add((name, bytes, name != "mimetype")); continue; }
            var (blob, data) = EncryptEntry(name, bytes, spec);
            outEntries.Add((name, blob, false));
            datas.Add((name, data));
        }
        return Zip(outEntries, Manifest(datas));
    }

    private static (byte[] Stored, string FileEntry) EncryptEntry(string name, byte[] plain, Spec spec)
    {
        var deflated = Deflate(plain);
        var pw = spec.PasswordOverride ?? Password;
        var pwBytes = spec.PasswordBytes ?? Encoding.UTF8.GetBytes(pw);
        var startKey = spec.FaultyStartKey ? StarOfficeSha1.Hash(pwBytes) : spec.StartKey == StartKey.Sha1 ? SHA1.HashData(pwBytes) : SHA256.HashData(pwBytes);
        var salt = RandomNumberGenerator.GetBytes(16);
        int keyBytes = spec.Cipher switch { Cipher.Aes128Cbc or Cipher.Aes128Gcm or Cipher.Blowfish => 16, Cipher.Aes192Cbc or Cipher.Aes192Gcm => 24, _ => 32 };
        byte[] key;
        string kdf;
        if (spec.Argon2 is var (t, m, p))
        {
            key = spec.FakeIterations ? new byte[keyBytes] : Argon2id.Hash(startKey, salt, t, m, p, keyBytes);
            kdf = $"<manifest:key-derivation manifest:key-derivation-name=\"urn:org:documentfoundation:names:experimental:office:manifest:argon2id\" loext:argon2-iterations=\"{t}\" loext:argon2-memory=\"{m}\" loext:argon2-lanes=\"{p}\" manifest:salt=\"{B64(salt)}\" manifest:key-size=\"{keyBytes}\"/>";
        }
        else
        {
            key = Rfc2898DeriveBytes.Pbkdf2(startKey, salt, spec.FakeIterations ? 1 : spec.Iterations, HashAlgorithmName.SHA1, keyBytes);
            kdf = $"<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:iteration-count=\"{spec.Iterations}\" manifest:salt=\"{B64(salt)}\" manifest:key-size=\"{keyBytes}\"/>";
        }
        string algName = spec.Cipher switch
        {
            Cipher.Blowfish => "Blowfish CFB",
            Cipher.Aes128Cbc => "http://www.w3.org/2001/04/xmlenc#aes128-cbc",
            Cipher.Aes192Cbc => "http://www.w3.org/2001/04/xmlenc#aes192-cbc",
            Cipher.Aes256Cbc => "http://www.w3.org/2001/04/xmlenc#aes256-cbc",
            Cipher.Aes128Gcm => "http://www.w3.org/2009/xmlenc11#aes128-gcm",
            Cipher.Aes192Gcm => "http://www.w3.org/2009/xmlenc11#aes192-gcm",
            _ => "http://www.w3.org/2009/xmlenc11#aes256-gcm",
        };
        byte[] iv, stored;
        switch (spec.Cipher)
        {
            case Cipher.Blowfish:
                iv = RandomNumberGenerator.GetBytes(8);
                stored = (byte[])deflated.Clone();
                new Blowfish(key).EncryptCfb64(stored, iv);
                break;
            case Cipher.Aes128Cbc or Cipher.Aes192Cbc or Cipher.Aes256Cbc:
            {
                iv = RandomNumberGenerator.GetBytes(16);
                int pad = 16 - deflated.Length % 16;              // 1 to 16, ISO 10126 as W3C XML Encryption pads
                var padded = new byte[deflated.Length + pad];
                deflated.CopyTo(padded, 0);
                RandomNumberGenerator.Fill(padded.AsSpan(deflated.Length, pad - 1));
                padded[^1] = (byte)pad;
                using var aes = Aes.Create();
                aes.Key = key;
                stored = aes.EncryptCbc(padded, iv, PaddingMode.None);
                break;
            }
            default:
            {
                iv = RandomNumberGenerator.GetBytes(12);
                var ct = new byte[deflated.Length];
                var tag = new byte[16];
                using var gcm = new AesGcm(key, 16);
                gcm.Encrypt(iv, deflated, ct, tag);
                stored = iv.Concat(ct).Concat(tag).ToArray();
                break;
            }
        }
        var first = deflated.AsSpan(0, Math.Min(1024, deflated.Length));
        string checksum = spec.Sum switch
        {
            Sum.Sha1 => $" manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"{B64(SHA1.HashData(first))}\"",
            Sum.Sha1Faulty => $" manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"{B64(StarOfficeSha1.Hash(first))}\"",
            Sum.Sha256 => $" manifest:checksum-type=\"{Mf}#sha256-1k\" manifest:checksum=\"{B64(SHA256.HashData(first))}\"",
            _ => "",
        };
        string skName = spec.StartKey == StartKey.Sha1 ? "http://www.w3.org/2000/09/xmldsig#sha1" : "http://www.w3.org/2000/09/xmldsig#sha256";
        string sk = spec.OmitStartKey || spec.Cipher == Cipher.Blowfish && spec.StartKey == StartKey.Sha1 ? ""
            : $"<manifest:start-key-generation manifest:start-key-generation-name=\"{skName}\" manifest:key-size=\"{startKey.Length}\"/>";
        var entry = $"<manifest:file-entry manifest:full-path=\"{name}\" manifest:media-type=\"text/xml\" manifest:size=\"{plain.Length + spec.DeclaredSizeDelta}\">" +
            $"<manifest:encryption-data{checksum}><manifest:algorithm manifest:algorithm-name=\"{algName}\" manifest:initialisation-vector=\"{B64(iv)}\"/>{sk}{kdf}</manifest:encryption-data></manifest:file-entry>";
        return (stored, entry);
    }

    private static string Manifest(IEnumerable<(string Name, string Entry)> entries)
        => $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><manifest:manifest xmlns:manifest=\"{Mf}\" xmlns:loext=\"urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0\" manifest:version=\"1.3\">" +
           "<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"application/vnd.oasis.opendocument.text\"/>" +
           string.Concat(entries.Select(e => e.Entry)) + "</manifest:manifest>";

    private static byte[] Zip(IEnumerable<(string Name, byte[] Bytes, bool Compress)> entries, string manifest)
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes, compress) in entries)
            {
                using var s = z.CreateEntry(name, compress ? CompressionLevel.Optimal : CompressionLevel.NoCompression).Open();
                s.Write(bytes);
            }
            using var m = z.CreateEntry("META-INF/manifest.xml").Open();
            m.Write(Encoding.UTF8.GetBytes(manifest));
        }
        return ms.ToArray();
    }

    private static byte[] EditManifest(byte[] odt, Func<string, string> edit) => Rewrite(odt, (name, bytes) =>
        name == "META-INF/manifest.xml" ? Encoding.UTF8.GetBytes(edit(Encoding.UTF8.GetString(bytes))) : bytes);

    private static byte[] DamageEntry(byte[] odt, string entry, int at) => Rewrite(odt, (name, bytes) =>
    {
        if (name != entry) return bytes;
        var b = (byte[])bytes.Clone();
        b[Math.Min(at, b.Length - 1)] ^= 0x5A;
        return b;
    });

    private static byte[] Rewrite(byte[] odt, Func<string, byte[], byte[]> change)
    {
        var ms = new MemoryStream();
        using (var src = new ZipArchive(new MemoryStream(odt), ZipArchiveMode.Read))
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var e in src.Entries)
            {
                byte[] bytes;
                using (var s = e.Open()) { var b = new MemoryStream(); s.CopyTo(b); bytes = b.ToArray(); }
                using var d = z.CreateEntry(e.FullName, CompressionLevel.NoCompression).Open();
                d.Write(change(e.FullName, bytes));
            }
        }
        return ms.ToArray();
    }

    private static long EntryLength(byte[] odt, string name)
    {
        using var z = new ZipArchive(new MemoryStream(odt), ZipArchiveMode.Read);
        return z.GetEntry(name)!.Length;
    }

    private static byte[] Deflate(byte[] data)
    {
        var ms = new MemoryStream();
        using (var d = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true)) d.Write(data);
        return ms.ToArray();
    }

    private static byte[] Cp1252(string s)
        => CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes(s);

    private static byte[] MiniPng()
        => Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private static string B64(ReadOnlySpan<byte> b) => Convert.ToBase64String(b);

    private static Exception? Catch(Action a)
    {
        try { a(); return null; }
        catch (Exception e) { return e; }
    }
}

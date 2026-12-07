using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Chuvadi.Docs.Internal;
using Chuvadi.Docs.Model;
using static Chuvadi.Docs.ManualTests.Program;

namespace Chuvadi.Docs.ManualTests;

/// <summary>
/// Docs 2.5.0, D-441: Word's "restrict editing" (<c>w:documentProtection</c>). Kept exactly as the file has it (before 2.5.0
/// it was lost on save); <see cref="Document.Protect"/> now hashes the password as Word does, through Word's legacy
/// password key (ECMA-376 Part 1, §17.15.1.29), which Word needs to accept it; <see cref="Document.CheckDocumentProtection"/>
/// checks a password. Fixtures are built here from fictional text.
/// </summary>
public static class DocumentProtectionTests
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>
    /// Known-answer vectors from a second implementation (Python, written separately from this C# and checked against the
    /// standard's worked example): Word's input and the SHA-512 hash, 100,000 rounds, salt 00 01 … 0F.
    /// </summary>
    private static readonly (string Password, uint Key, string Input, string Hash)[] Vectors =
    {
        ("Example", 0x64CEED7E, "7EEDCE64", "zSViQTZZkgb6lsOMrmMptQGwJQFzgT20w2v9BTDj/fEq0fzZU/xgF9/oXKRxzRAF1Ce9k7x77MgJpsvdFf0eCA=="),
        ("test123", 0x44F2D8C8, "C8D8F244", "CzCq3SMmCu110UrTL+idAXeRXZtZx4FGB4FHmcbq4/JlOIuNPc9XU/dWkCxt3R2bEj1nztHk/yjqzA9rwK/eDA=="),
        ("நோயாளி அறிக்கை", 0x2C3DA856, "56A83D2C", "MVfTNe0+nYjQ47RHUVSnzGB0sbCwRQC1cxGal/zEmG7QSaMTEdHH4wjrJPk/tljFJo6zcaHFw2zk0WR/l28kAQ=="),
    };
    private const string Salt = "AAECAwQFBgcICQoLDA0ODw==";

    public static void Run(string outDir)
    {
        Check("D-441: Word's legacy password key: the standard's example, the matrix rule, truncation, empty, the byte rule", () =>
        {
            AssertTrue(WordPasswordHash.LegacyKey("Example") == 0x64CEED7E, "ECMA-376 §17.15.1.29's example: 0x64CEED7E");
            var m = WordPasswordHash.MatrixForTests;
            static int Step(int x) { x <<= 1; return (x & 0x10000) != 0 ? (x ^ 0x1021) & 0xFFFF : x; }
            for (int row = 0; row < 15; row++)
                for (int bit = 0; bit < 6; bit++)
                    AssertTrue(Step(m[row * 7 + bit]) == m[row * 7 + bit + 1], $"matrix row {row}, bit {bit + 1}");
            AssertTrue(WordPasswordHash.LegacyKey("") == 0, "empty");
            AssertTrue(WordPasswordHash.LegacyKey("abcdefghijklmnoXYZ") == WordPasswordHash.LegacyKey("abcdefghijklmno"), "truncated to 15");
            AssertTrue(WordPasswordHash.LegacyKey("Ā") == WordPasswordHash.LegacyKey("\u0001"), "a zero low byte takes the high byte");
            foreach (var v in Vectors)
            {
                AssertTrue(WordPasswordHash.LegacyKey(v.Password) == v.Key, v.Password + " key");
                AssertTrue(Encoding.Unicode.GetString(WordPasswordHash.LegacyInput(v.Password)) == v.Input, v.Password + " input");
            }
        });

        Check("D-441: CheckDocumentProtection against the independent vectors; wrong passwords fail", () =>
        {
            foreach (var v in Vectors)
            {
                var d = Load($"<w:documentProtection w:edit=\"readOnly\" w:enforcement=\"1\" w:cryptProviderType=\"rsaAES\" w:cryptAlgorithmClass=\"hash\" w:cryptAlgorithmType=\"typeAny\" w:cryptAlgorithmSid=\"14\" w:cryptSpinCount=\"100000\" w:hash=\"{v.Hash}\" w:salt=\"{Salt}\"/>");
                AssertTrue(d.CheckDocumentProtection(v.Password), v.Password);
                AssertTrue(!d.CheckDocumentProtection(v.Password + "x") && !d.CheckDocumentProtection(""), v.Password + " wrong");
            }
        });

        Check("D-441: a loaded document keeps documentProtection exactly; Mode, Enforced and the hash read back", () =>
        {
            var el = $"<w:documentProtection w:edit=\"comments\" w:formatting=\"1\" w:enforcement=\"1\" w:cryptProviderType=\"rsaAES\" w:cryptAlgorithmClass=\"hash\" w:cryptAlgorithmType=\"typeAny\" w:cryptAlgorithmSid=\"14\" w:cryptSpinCount=\"100000\" w:hash=\"{Vectors[1].Hash}\" w:salt=\"{Salt}\" w14:futureAttr=\"kept\" xmlns:w14=\"http://schemas.microsoft.com/office/word/2010/wordml\"/>";
            var d = Load(el);
            var dp = d.DocumentProtection!;
            AssertTrue(dp is { Mode: DocumentProtectionMode.Comments, Enforced: true, HasPassword: true, AlgorithmName: "SHA-512", SpinCount: 100_000 }, "read");
            var after = Element(SettingsOf(d));
            AssertTrue(Attrs(after).SequenceEqual(Attrs(el)), "every attribute, value and order: " + after);
            AssertTrue(Document.Load(new MemoryStream(Save(d))).CheckDocumentProtection("test123"), "checks after a second load");
        });

        Check("D-441: Mode and Enforced for every value Word writes; protection without a password", () =>
        {
            foreach (var (edit, mode) in new (string, DocumentProtectionMode?)[] { ("readOnly", DocumentProtectionMode.ReadOnly), ("comments", DocumentProtectionMode.Comments), ("trackedChanges", DocumentProtectionMode.TrackedChanges), ("forms", DocumentProtectionMode.Forms), ("none", null) })
                AssertTrue(Load($"<w:documentProtection w:edit=\"{edit}\" w:enforcement=\"1\"/>").DocumentProtection!.Mode == mode, edit);
            var off = Load("<w:documentProtection w:edit=\"readOnly\" w:enforcement=\"0\"/>").DocumentProtection!;
            AssertTrue(!off.Enforced && !off.HasPassword && off.AlgorithmName is null, "not enforced, no password");
            var noPw = Load("<w:documentProtection w:edit=\"forms\" w:enforcement=\"true\"/>");
            AssertTrue(noPw.DocumentProtection!.Enforced, "enforcement=\"true\"");
            AssertThrows<InvalidOperationException>(() => noPw.CheckDocumentProtection("x"), "no password to check");
            AssertContains(SettingsOf(noPw), "<w:documentProtection w:edit=\"forms\" w:enforcement=\"true\" />", "kept as it was");
        });

        Check("D-441: Protect writes Word's form, hashed through the legacy key (as Word needs), and it checks", () =>
        {
            var d = new Document();
            d.AddParagraph("Fictional content.");
            d.Protect("Restrict-Me-1", DocumentProtectionMode.TrackedChanges);
            var el = Element(SettingsOf(d));
            AssertTrue(Regex.IsMatch(el, "^<w:documentProtection w:edit=\"trackedChanges\" w:enforcement=\"1\" w:cryptProviderType=\"rsaAES\" w:cryptAlgorithmClass=\"hash\" w:cryptAlgorithmType=\"typeAny\" w:cryptAlgorithmSid=\"14\" w:cryptSpinCount=\"100000\" w:hash=\"[^\"]+\" w:salt=\"[^\"]+\" />$"), "Word's attributes, in Word's order: " + el);
            var salt = Convert.FromBase64String(Regex.Match(el, "w:salt=\"([^\"]+)\"").Groups[1].Value);
            var hash = Regex.Match(el, "w:hash=\"([^\"]+)\"").Groups[1].Value;
            AssertTrue(hash == Iterate(salt, Encoding.Unicode.GetBytes(WordHex("Restrict-Me-1"))), "the hash is of Word's legacy-key input");
            AssertTrue(hash != Iterate(salt, Encoding.Unicode.GetBytes("Restrict-Me-1")), "not of the plain password (what 2.4 wrote)");
            AssertTrue(d.CheckDocumentProtection("Restrict-Me-1") && !d.CheckDocumentProtection("Restrict-Me-2"), "check");
            AssertTrue(d.DocumentProtection is { Mode: DocumentProtectionMode.TrackedChanges, Enforced: true }, "read");
            d.SaveTo(Path.Combine(outDir, "restrict-editing-Restrict-Me-1.docx"));
        });

        Check("D-441: a document Chuvadi.Docs 2.4 protected (plain-password hash) still opens with its password", () =>
        {
            var salt = Convert.FromBase64String(Salt);
            var old = Iterate(salt, Encoding.Unicode.GetBytes("Old-Docs-Pw"));
            var d = Load($"<w:documentProtection w:edit=\"readOnly\" w:enforcement=\"1\" w:cryptProviderType=\"rsaAES\" w:cryptAlgorithmClass=\"hash\" w:cryptAlgorithmType=\"typeAny\" w:cryptAlgorithmSid=\"14\" w:cryptSpinCount=\"100000\" w:hash=\"{old}\" w:salt=\"{Salt}\"/>");
            AssertTrue(d.CheckDocumentProtection("Old-Docs-Pw") && !d.CheckDocumentProtection("old-docs-pw"), "2.4's form");
        });

        Check("D-441: RemoveDocumentProtection, Protect replacing a loaded element, the limits and the argument checks", () =>
        {
            var d = Load($"<w:documentProtection w:edit=\"comments\" w:enforcement=\"1\" w:cryptAlgorithmSid=\"14\" w:cryptSpinCount=\"100000\" w:cryptProviderType=\"rsaAES\" w:cryptAlgorithmClass=\"hash\" w:cryptAlgorithmType=\"typeAny\" w:hash=\"{Vectors[0].Hash}\" w:salt=\"{Salt}\"/>");
            d.Protect("New-Pw", DocumentProtectionMode.ReadOnly);
            AssertTrue(d.DocumentProtection!.Mode == DocumentProtectionMode.ReadOnly && d.CheckDocumentProtection("New-Pw") && !d.CheckDocumentProtection("Example"), "replaced");
            d.RemoveDocumentProtection();
            AssertTrue(d.DocumentProtection is null && !SettingsOf(d).Contains("documentProtection"), "removed");
            AssertThrows<InvalidOperationException>(() => d.CheckDocumentProtection("x"), "none");
            AssertThrows<ArgumentException>(() => d.Protect(""), "empty");
            AssertThrows<ArgumentException>(() => d.Protect("bad\u0001"), "a character XML cannot hold");
            AssertThrows<ArgumentNullException>(() => Load("<w:documentProtection w:edit=\"readOnly\" w:enforcement=\"1\"/>").CheckDocumentProtection(null!), "null");
            var heavy = Load($"<w:documentProtection w:edit=\"readOnly\" w:enforcement=\"1\" w:cryptAlgorithmSid=\"14\" w:cryptSpinCount=\"2000000000\" w:hash=\"{Vectors[0].Hash}\" w:salt=\"{Salt}\"/>");
            var ex = Catch(() => heavy.CheckDocumentProtection("Example"));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.SpinCount }, "spin bound: " + ex?.Message);
            AssertThrows<NotSupportedException>(() => Load($"<w:documentProtection w:edit=\"readOnly\" w:enforcement=\"1\" w:cryptAlgorithmSid=\"1\" w:cryptSpinCount=\"1\" w:hash=\"{Vectors[0].Hash}\" w:salt=\"{Salt}\"/>").CheckDocumentProtection("Example"), "MD2");
        });

        Check("D-441 with D-437: restrict editing, the password to modify and the password to open, all together", () =>
        {
            var d = new Document();
            d.AddParagraph("Fictional content.");
            d.Protect("Restrict-1", DocumentProtectionMode.Forms).SetWriteProtection("Modify-1", readOnlyRecommended: true);
            var ms = new MemoryStream();
            d.SaveTo(ms, new EncryptionOptions { Password = "Open-1" });
            ms.Position = 0;
            var back = Document.Load(ms, "Open-1");
            AssertTrue(back.CheckDocumentProtection("Restrict-1") && back.CheckWriteProtection("Modify-1"), "all three passwords");
            AssertTrue(!back.CheckDocumentProtection("Modify-1") && !back.CheckWriteProtection("Restrict-1"), "and not crossed");
            var settings = SettingsOf(back);
            AssertTrue(settings.IndexOf("writeProtection", StringComparison.Ordinal) < settings.IndexOf("documentProtection", StringComparison.Ordinal), "CT_Settings order");
        });
    }

    private static string WordHex(string password)
    {
        uint k = WordPasswordHash.LegacyKey(password);
        return BitConverter.ToString(BitConverter.GetBytes(k)).Replace("-", ""); // little-endian bytes = the key's bytes reversed
    }

    private static string Iterate(byte[] salt, byte[] input)
    {
        var d = SHA512.HashData(salt.Concat(input).ToArray());
        for (int i = 0; i < 100_000; i++) d = SHA512.HashData(d.Concat(BitConverter.GetBytes(i)).ToArray());
        return Convert.ToBase64String(d);
    }

    private static Document Load(string element)
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string n, string t) { using var w = new StreamWriter(z.CreateEntry(n).Open(), new UTF8Encoding(false)); w.Write(t); }
            Add("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/><Override PartName=\"/word/settings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.settings+xml\"/></Types>");
            Add("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
            Add("word/_rels/document.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rIdS\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/settings\" Target=\"settings.xml\"/></Relationships>");
            Add("word/settings.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:settings xmlns:w=\"{W}\">{element}<w:defaultTabStop w:val=\"720\"/></w:settings>");
            Add("word/document.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document xmlns:w=\"{W}\"><w:body><w:p><w:r><w:t>Fictional.</w:t></w:r></w:p></w:body></w:document>");
        }
        ms.Position = 0;
        return Document.Load(ms);
    }

    private static byte[] Save(Document d) { var ms = new MemoryStream(); d.SaveTo(ms); return ms.ToArray(); }

    private static string SettingsOf(Document d)
    {
        using var z = new ZipArchive(new MemoryStream(Save(d)));
        using var r = new StreamReader(z.GetEntry("word/settings.xml")!.Open());
        return r.ReadToEnd();
    }

    private static string Element(string settings)
    {
        int i = settings.IndexOf("<w:documentProtection", StringComparison.Ordinal);
        return i < 0 ? "" : settings[i..(settings.IndexOf('>', i) + 1)];
    }

    private static string[] Attrs(string element) => Regex.Matches(element, "(\\S+)=\"([^\"]*)\"").Select(m => m.Value).Where(a => !a.StartsWith("xmlns")).ToArray();

    private static Exception? Catch(Action a)
    {
        try { a(); return null; }
        catch (Exception e) { return e; }
    }
}

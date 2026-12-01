using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Chuvadi.Docs.Model;
using static Chuvadi.Docs.ManualTests.Program;

namespace Chuvadi.Docs.ManualTests;

/// <summary>
/// Docs 2.5.0, D-437: Word's "password to modify" and "read-only recommended" (<c>w:writeProtection</c>). Kept exactly as
/// the file has it; set with <see cref="Document.SetWriteProtection"/>; checked with
/// <see cref="Document.CheckWriteProtection"/>. Before 2.5.0 a loaded document lost it on save.
/// </summary>
public static class WriteProtectionTests
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>
    /// The element as Microsoft Word (Office 2016) wrote it for the modify password "test123", taken from a real file
    /// Arun supplied (30 Nov); only this element is used, nothing of the document. A known-answer vector from Word itself.
    /// </summary>
    private const string WordElement =
        "<w:writeProtection w:cryptProviderType=\"rsaAES\" w:cryptAlgorithmClass=\"hash\" w:cryptAlgorithmType=\"typeAny\" w:cryptAlgorithmSid=\"14\" w:cryptSpinCount=\"100000\" " +
        "w:hash=\"KambmsyaNRAQiLFGBEoh2VQiXEkOXtOb8dTsmCo0UHkXmJ3UVhYuDVz4qLpzL3SZH72dsgZzAE372TKrzrDYVQ==\" w:salt=\"uLOVWcRFvD4x+++Lq1j9Rw==\"/>";

    public static void Run(string outDir)
    {
        Check("D-437: Word's own hash for \"test123\" checks out, and a wrong password does not", () =>
        {
            var d = Load(WordElement);
            var wp = d.WriteProtection;
            AssertTrue(wp is { HasPassword: true, AlgorithmName: "SHA-512", SpinCount: 100_000, ReadOnlyRecommended: false }, "read: " + wp?.AlgorithmName);
            AssertTrue(d.CheckWriteProtection("test123"), "test123");
            AssertTrue(!d.CheckWriteProtection("test124") && !d.CheckWriteProtection("Test123") && !d.CheckWriteProtection(""), "others");
        });

        Check("D-437: a loaded document keeps the element exactly: every attribute, value and order, first in settings.xml", () =>
        {
            var withExtra = WordElement.Replace("w:cryptProviderType", "w:recommended=\"1\" w:cryptProviderType").Replace("/>", " w14:futureAttr=\"kept\" xmlns:w14=\"http://schemas.microsoft.com/office/word/2010/wordml\"/>");
            var d = Load(withExtra);
            AssertTrue(d.WriteProtection!.ReadOnlyRecommended, "recommended read");
            var saved = SettingsOf(d);
            var after = Element(saved);
            AssertTrue(Attrs(after).Where(a => !a.StartsWith("xmlns")).SequenceEqual(Attrs(withExtra).Where(a => !a.StartsWith("xmlns"))), "attributes: " + after);
            AssertTrue(Regex.IsMatch(saved, "<w:settings[^>]*>\\s*<w:writeProtection"), "first child of w:settings");
            var back = Document.Load(new MemoryStream(Save(d)));
            AssertTrue(back.CheckWriteProtection("test123"), "still checks after a second load");
        });

        Check("D-437: SetWriteProtection writes Word's form (SHA-512, 100,000 rounds, 16-byte salt) and it reads back", () =>
        {
            var d = new Document();
            d.AddParagraph("Fictional content.");
            d.SetWriteProtection("Modify-Me-1", readOnlyRecommended: true);
            var el = Element(SettingsOf(d));
            foreach (var part in new[] { "w:recommended=\"1\"", "w:cryptProviderType=\"rsaAES\"", "w:cryptAlgorithmClass=\"hash\"", "w:cryptAlgorithmType=\"typeAny\"", "w:cryptAlgorithmSid=\"14\"", "w:cryptSpinCount=\"100000\"" })
                AssertContains(el, part, part);
            var salt = Regex.Match(el, "w:salt=\"([^\"]+)\"").Groups[1].Value;
            AssertTrue(Convert.FromBase64String(salt).Length == 16, "16-byte salt");
            AssertTrue(!el.Contains("Modify-Me-1"), "never in plain text");
            var back = Document.Load(new MemoryStream(Save(d)));
            AssertTrue(back.WriteProtection is { ReadOnlyRecommended: true, HasPassword: true }, "read back");
            AssertTrue(back.CheckWriteProtection("Modify-Me-1") && !back.CheckWriteProtection("Modify-Me-2"), "check");
            d.SaveTo(Path.Combine(outDir, "write-protection-Modify-Me-1.docx"));
        });

        Check("D-437: read-only recommended alone, removal, and the argument checks", () =>
        {
            var d = new Document();
            d.SetWriteProtection(null, readOnlyRecommended: true);
            AssertTrue(Element(SettingsOf(d)) == "<w:writeProtection w:recommended=\"1\" />", "recommended only: " + Element(SettingsOf(d)));
            AssertTrue(d.WriteProtection is { HasPassword: false, ReadOnlyRecommended: true, AlgorithmName: null }, "no password");
            AssertThrows<InvalidOperationException>(() => d.CheckWriteProtection("x"), "nothing to check");
            d.RemoveWriteProtection();
            AssertTrue(d.WriteProtection is null && !SettingsOf(d).Contains("writeProtection"), "removed");
            AssertThrows<InvalidOperationException>(() => d.CheckWriteProtection("x"), "none at all");
            AssertThrows<ArgumentException>(() => d.SetWriteProtection(null), "neither");
            AssertThrows<ArgumentException>(() => d.SetWriteProtection(""), "empty password");
            AssertThrows<ArgumentException>(() => d.SetWriteProtection("bad\u0001char"), "a character XML cannot hold");
            AssertThrows<ArgumentNullException>(() => Load(WordElement).CheckWriteProtection(null!), "null password");
        });

        Check("D-437: the newer attributes (algorithmName, hashValue, saltValue, spinCount) check too, with SHA-1 and SHA-256", () =>
        {
            foreach (var (alg, name) in new[] { (System.Security.Cryptography.HashAlgorithmName.SHA1, "SHA-1"), (System.Security.Cryptography.HashAlgorithmName.SHA256, "SHA-256"), (System.Security.Cryptography.HashAlgorithmName.SHA512, "SHA-512") })
            {
                var salt = Encoding.ASCII.GetBytes("0123456789abcdef");
                var hash = Hash(alg, "Fixture-Pw", salt, 1000);
                var d = Load($"<w:writeProtection w:algorithmName=\"{name}\" w:hashValue=\"{Convert.ToBase64String(hash)}\" w:saltValue=\"{Convert.ToBase64String(salt)}\" w:spinCount=\"1000\"/>");
                AssertTrue(d.WriteProtection!.AlgorithmName == name && d.WriteProtection.SpinCount == 1000, name);
                AssertTrue(d.CheckWriteProtection("Fixture-Pw") && !d.CheckWriteProtection("fixture-pw"), name + " check");
            }
        });

        Check("D-437: a file's iteration count is bounded when checking; unknown hashes and bad base64 are named", () =>
        {
            var heavy = Load(WordElement.Replace("w:cryptSpinCount=\"100000\"", "w:cryptSpinCount=\"2000000000\""));
            var ex = Catch(() => heavy.CheckWriteProtection("test123"));
            AssertTrue(ex is DocxSecurityLimitException { Limit: DocxLimit.SpinCount, Allowed: 500_000 }, "spin: " + ex?.Message);
            AssertThrows<NotSupportedException>(() => Load(WordElement.Replace("w:cryptAlgorithmSid=\"14\"", "w:cryptAlgorithmSid=\"2\"")).CheckWriteProtection("test123"), "MD4");
            AssertThrows<NotSupportedException>(() => Load(WordElement.Replace("w:cryptAlgorithmSid=\"14\"", "w:cryptAlgorithmSid=\"99\"")).CheckWriteProtection("test123"), "unknown sid");
            AssertThrows<DocxFormatException>(() => Load(WordElement.Replace("w:salt=\"uLOVWcRFvD4x+++Lq1j9Rw==\"", "w:salt=\"***\"")).CheckWriteProtection("test123"), "bad base64");
        });

        Check("D-437: kept through password-to-open encryption too (the case Arun's file is: both passwords)", () =>
        {
            var d = Load(WordElement);
            var ms = new MemoryStream();
            d.SaveTo(ms, new EncryptionOptions { Password = "Open-Pw-1" });
            ms.Position = 0;
            var back = Document.Load(ms, "Open-Pw-1");
            AssertTrue(back.WriteProtection is { HasPassword: true } && back.CheckWriteProtection("test123"), "both passwords survive");
        });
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
        int i = settings.IndexOf("<w:writeProtection", StringComparison.Ordinal);
        return i < 0 ? "" : settings[i..(settings.IndexOf('>', i) + 1)];
    }

    private static string[] Attrs(string element) => Regex.Matches(element, "(\\S+)=\"([^\"]*)\"").Select(m => m.Value).ToArray();

    private static byte[] Hash(System.Security.Cryptography.HashAlgorithmName alg, string password, byte[] salt, int spin)
    {
        using var h = System.Security.Cryptography.IncrementalHash.CreateHash(alg);
        h.AppendData(salt); h.AppendData(Encoding.Unicode.GetBytes(password));
        var d = h.GetHashAndReset();
        for (int i = 0; i < spin; i++) { h.AppendData(d); h.AppendData(BitConverter.GetBytes(i)); d = h.GetHashAndReset(); }
        return d;
    }

    private static Exception? Catch(Action a)
    {
        try { a(); return null; }
        catch (Exception e) { return e; }
    }
}

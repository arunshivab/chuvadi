using System.IO.Compression;
using System.Security.Cryptography;
using Chuvadi.Docs.Legacy;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy.Tests;

/// <summary>
/// Docs.Legacy against fixtures LibreOffice 24.2 saved as Word 97 .doc from a source .docx that Chuvadi.Docs built
/// (Fixtures/README.md). The source is read with Chuvadi.Docs, so each test compares the .doc reading with it.
/// </summary>
public sealed class LegacyDocumentTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static Document Plain() => LegacyDocument.Load(Fixture("legacy-plain.doc"));

    private static IEnumerable<string> BodyTexts(Document d)
    {
        foreach (var b in d.Blocks)
        {
            if (b is Paragraph p) yield return p.GetText();
            else if (b is DocTable t)
                foreach (var r in t.Rows)
                    foreach (var c in r.Cells)
                        yield return c.GetText();
        }
    }

    [Fact]
    public void Fixtures_AreTheCommittedBytes()
    {
        foreach (var line in File.ReadAllLines(Fixture("SHA256.tsv")))
        {
            var parts = line.Split('\t');
            var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Fixture(parts[0])))).ToLowerInvariant();
            Assert.Equal(parts[1], hash);
        }
    }

    [Fact]
    public void Text_MatchesTheSourceDocument()
    {
        var source = Document.Load(Fixture("legacy-source.docx"));
        var expected = BodyTexts(source).Where(t => t.Length > 0).ToList();
        var actual = BodyTexts(Plain()).Where(t => t.Length > 0).ToList();
        Assert.Equal(expected, actual);
        Assert.Contains("Tamil: தமிழ் and Hindi: हिन्दी.", actual);
    }

    [Fact]
    public void CharacterFormatting_IsRead()
    {
        var p = Plain().Blocks.OfType<Paragraph>().First(x => x.GetText().StartsWith("Plain "));
        Assert.True(p.Runs.Single(r => r.TextContent == "bold").Format.Bold);
        Assert.Equal("C00000", p.Runs.Single(r => r.TextContent == "red").Format.ColorHex, ignoreCase: true);
    }

    [Fact]
    public void Styles_KeepTheirIdsAndNames()
    {
        var d = Plain();
        var emph = Assert.Single(d.Styles, s => s.Name == "Emph");
        Assert.Equal("Emph", emph.StyleId); // not "Emph2" (fixed with the fixtures)
        Assert.Equal(StyleType.Character, emph.Type);
        Assert.Equal(ParagraphStyle.Heading1, d.Blocks.OfType<Paragraph>().First(p => p.GetText() == "Heading one").Style);
        Assert.Equal(ParagraphStyle.Heading2, d.Blocks.OfType<Paragraph>().First(p => p.GetText() == "Lists").Style);
    }

    [Fact]
    public void ListsTablesHeadersNotesAndComments_AreRead()
    {
        var d = Plain();
        var items = d.Blocks.OfType<Paragraph>().Where(p => p.ListInstance is not null).Select(p => p.GetText()).ToList();
        Assert.Equal(new[] { "Bullet one", "Bullet two", "Number one", "Number two" }, items);
        var t = Assert.Single(d.Blocks.OfType<DocTable>());
        Assert.Equal(3, t.Rows.Count);
        Assert.Equal("b2", t.Rows[2].Cell(1).GetText());
        Assert.Equal("Header text", d.Header[0].GetText());
        Assert.Equal("Footer text", d.Footer[0].GetText());
        var note = Assert.Single(d.Footnotes);
        Assert.Equal("The footnote text.", string.Join("", note.Paragraphs.Select(p => p.GetText())).Trim());
        var c = Assert.Single(d.Comments);
        Assert.Equal("Reviewer A", c.Author);
        Assert.Equal("A comment.", c.GetText().Trim());
        Assert.Contains(d.GetBookmarks(), b => b.Name == "Target");
    }

    [Fact]
    public void Revisions_KeepAuthorsDatesAndCharacterStyle()
    {
        var p = Plain().Blocks.OfType<Paragraph>().First(x => x.GetText().StartsWith("Changes: "));
        var del = p.Runs.Single(r => r.Revision?.Type == RevisionType.Delete);
        Assert.Equal("old", del.TextContent);
        Assert.Equal("Reviewer B", del.Revision!.Author);
        Assert.Equal(new DateTime(2024, 5, 6, 7, 8, 0), del.Revision.Date);
        var ins = p.Runs.Where(r => r.Revision?.Type == RevisionType.Insert).ToList();
        Assert.Equal(new[] { "new", "styled insert" }, ins.Select(r => r.TextContent));
        Assert.Equal(new DateTime(2024, 5, 6, 7, 9, 0), ins[0].Revision!.Date);
        Assert.Equal("Reviewer C", ins[1].Revision!.Author);
        Assert.Equal("Emph", ins[1].CharacterStyleId); // kept through Paragraph.Add (D-434 Q-L1)
    }

    [Fact]
    public void Revisions_Off_GivesTheAcceptedText()
    {
        var d = LegacyDocument.Load(Fixture("legacy-plain.doc"), options: new LegacyDocReaderOptions { ReadRevisions = false });
        var p = d.Blocks.OfType<Paragraph>().First(x => x.GetText().StartsWith("Changes: "));
        Assert.Equal("Changes: newstyled insert", p.GetText());
        Assert.All(p.Runs, r => Assert.Null(r.Revision));
    }

    [Fact]
    public void Properties_AreReadFromTheSummaryStreams()
    {
        var d = Plain();
        Assert.Equal("Legacy fixture", d.Properties.Title);
        Assert.Equal("Fixture Author", d.Properties.Author);
        Assert.NotNull(d.Properties.Created);
    }

    [Fact]
    public void Password_MissingWrongAndRight()
    {
        var f = Fixture("legacy-password.doc");
        Assert.Contains("password is required", Assert.Throws<DocxPasswordRequiredException>(() => LegacyDocument.Load(f)).Message);
        Assert.Contains("Incorrect password", Assert.Throws<DocxPasswordRequiredException>(() => LegacyDocument.Load(f, "wrong")).Message);
        // The author typed 17 characters; Word 97-2003 and LibreOffice use the first 15 for RC4. Both open it.
        Assert.Equal("Legacy fixture", LegacyDocument.Load(f, "Chuvadi-Fixture-1").Properties.Title);
        Assert.Equal("Legacy fixture", LegacyDocument.Load(f, "Chuvadi-Fixture").Properties.Title);
        Assert.Throws<DocxPasswordRequiredException>(() => LegacyDocument.Load(f, "Chuvadi-Fixture-2-wrong-tail".Remove(14)));
        Assert.Equal(BodyTexts(Plain()), BodyTexts(LegacyDocument.Load(f, "Chuvadi-Fixture-1")));
    }

    [Fact]
    public void LoadedDocument_SavesAndReadsBack()
    {
        var d = Plain();
        var ms = new MemoryStream();
        d.SaveTo(ms);
        var back = Document.Load(new MemoryStream(ms.ToArray()));
        Assert.Equal(BodyTexts(d), BodyTexts(back));
        Assert.Equal(3, back.Blocks.OfType<Paragraph>().First(x => x.GetText().StartsWith("Changes: ")).Runs.Count(r => r.Revision is not null));
    }

    [Fact]
    public void NotADoc_IsRefusedWithAHint()
    {
        var zip = File.ReadAllBytes(Fixture("legacy-source.docx"));
        Assert.Contains("open it with Document.Load", Assert.Throws<DocxFormatException>(() => LegacyDocument.Load(new MemoryStream(zip))).Message);
        Assert.Throws<DocxFormatException>(() => LegacyDocument.Load(new MemoryStream(new byte[] { 1, 2, 3 })));
        Assert.Throws<DocxFormatException>(() => LegacyDocument.Load(new MemoryStream()));
        Assert.True(LegacyDocument.IsLegacyDocument(File.ReadAllBytes(Fixture("legacy-plain.doc"))));
        Assert.False(LegacyDocument.IsLegacyDocument(zip));
    }

    [Fact]
    public void Limits_AndCancellation()
    {
        var ex = Assert.Throws<DocxLimitExceededException>(() => LegacyDocument.Load(Fixture("legacy-plain.doc"), options: new LegacyDocReaderOptions { MaxCharacters = 10 }));
        Assert.Equal("MaxCharacters", ex.LimitName);
        Assert.Throws<DocxLimitExceededException>(() => LegacyDocument.Load(Fixture("legacy-plain.doc"), options: new LegacyDocReaderOptions { MaxInputBytes = 1000 }));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => LegacyDocument.Load(Fixture("legacy-plain.doc"), cancellationToken: cts.Token));
    }

    /// <summary>
    /// Mutated fixtures (plain and, with the password, encrypted): only the documented exceptions, and every document
    /// that loads also saves. 3,000 runs by default; <c>CHUVADI_FUZZ_SECONDS</c> runs for that long instead.
    /// </summary>
    [Fact]
    public void Fuzz_OnlyDocumentedExceptions_AndEveryLoadedDocumentSaves()
    {
        var seeds = new[] { (File.ReadAllBytes(Fixture("legacy-plain.doc")), (string?)null), (File.ReadAllBytes(Fixture("legacy-password.doc")), "Chuvadi-Fixture-1") };
        int seconds = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_FUZZ_SECONDS"), out var s) ? s : 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var rng = new Random(20261127);
        var unexpected = new List<string>();
        int runs = 0, loaded = 0;
        // wall-clock: fuzz time budget
        while (seconds > 0 ? sw.Elapsed.TotalSeconds < seconds : runs < 3000)
        {
            var (seed, pw) = seeds[runs % 2];
            var b = (byte[])seed.Clone();
            int n = 1 + rng.Next(8);
            for (int i = 0; i < n; i++)
            {
                int at = rng.Next(b.Length);
                switch (rng.Next(3))
                {
                    case 0: b[at] = (byte)rng.Next(256); break;
                    case 1: b[at] ^= (byte)(1 << rng.Next(8)); break;
                    default: b[at] = rng.Next(2) == 0 ? (byte)0 : (byte)0xFF; break;
                }
            }
            runs++;
            try
            {
                var d = LegacyDocument.Load(new MemoryStream(b), pw);
                loaded++;
                d.SaveTo(new MemoryStream());
            }
            catch (DocxFormatException) { }
            catch (DocxPasswordRequiredException) { }
            catch (DocxLimitExceededException) { }
            catch (Exception e) { if (unexpected.Count < 5) unexpected.Add($"run {runs}: {e.GetType().Name}: {e.Message}"); }
        }
        Assert.True(unexpected.Count == 0, string.Join("\n", unexpected));
        Assert.True(loaded > runs / 10, $"only {loaded} of {runs} loaded");
    }

    /// <summary>
    /// Paragraphs in a numbered heading style with their numbering switched off (sprmPIlfo 0), as Word files often have
    /// for a title or "Contents", and a second list of the same definition starting at 4. Found on real Word files from
    /// the field (Arun's AERB forms, 30 Nov): before the fix such paragraphs took numbers Word does not show, and every
    /// later heading was off by as many.
    /// </summary>
    [Fact]
    public void NumberingSwitchedOffInANumberedStyle_StaysOff_AndAListStartingAt4_Starts_At4()
    {
        var d = LegacyDocument.Load(Fixture("legacy-lists.doc"));
        var paras = d.Blocks.OfType<Paragraph>().ToList();
        Paragraph P(string start) => paras.First(p => p.GetText().StartsWith(start, StringComparison.Ordinal));

        Assert.True(d.Styles.TryGet("Heading1", out var h1) && h1.ListInstance is not null, "Heading 1 is numbered");
        foreach (var off in new[] { "Safety report", "Contents" })
        {
            Assert.True(P(off).NumberingSuppressed, off + ": numbering switched off");
            Assert.Null(P(off).ListInstance);
        }
        foreach (var on in new[] { "Introduction", "Objective", "Scope" })
        {
            Assert.False(P(on).NumberingSuppressed, on);
            Assert.True(P(on).StyleId == "Heading1", on + " is numbered by its style");
        }
        var control = P("Control measures");
        Assert.NotNull(control.ListInstance);
        // LibreOffice writes "start at 4" as a list whose level 1 starts at 4 (Word writes an override); either way the start is 4.
        Assert.Equal(4, control.ListInstance!.Override(0).StartOverride ?? control.ListInstance.Definition.Level(0).Start);

        // Saved as .docx, the switched-off paragraphs say so (w:numId 0), as Word itself writes them.
        var ms = new MemoryStream();
        d.SaveTo(ms);
        using var z = new System.IO.Compression.ZipArchive(new MemoryStream(ms.ToArray()));
        using var r = new StreamReader(z.GetEntry("word/document.xml")!.Open());
        var xml = r.ReadToEnd();
        int title = xml.IndexOf("Safety report", StringComparison.Ordinal);
        var titlePara = xml[xml.LastIndexOf("<w:p>", title, StringComparison.Ordinal)..title];
        Assert.Contains("<w:numId w:val=\"0\"", titlePara);
    }
}

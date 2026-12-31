using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Chuvadi.Print.Remote;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0 r13 (D-697, Audit B's re-check of r11, and Rule 5 item 15 (b)): a token starting with U+FEFF is refused; the
/// audit's warnings column splits back into the exact list; XPS glyph text that can't be written, or a line with a glyph
/// without text, prints as vector with that line's text left out, and the job says so.
/// </summary>
public class V1NeverAlterR13Tests
{
    // ------------------------------------------------------------------ finding 1: a token starting with U+FEFF

    [Fact]
    public void A_token_starting_with_ufeff_is_refused_and_one_holding_it_inside_reads_back_the_same()
    {
        string path = Path.Combine(Path.GetTempPath(), "chuvadi-token-r13-" + Guid.NewGuid().ToString("N") + ".txt");
        var store = new FileAgentCredentialStore(path);
        var ex = Assert.Throws<ArgumentException>(() => store.SetToken("\uFEFFbom-in-token"));
        Assert.StartsWith("A token can't start with U+FEFF: it would read back as a byte order mark, without it.", ex.Message);
        Assert.False(File.Exists(path));                              // nothing written
        store.SetToken("in\uFEFFside");
        Assert.Equal("in\uFEFFside", store.GetToken());
    }

    // ------------------------------------------------------------------ finding 3: the audit's warnings column

    private static string WarningsColumn(params string[] warnings)
    {
        string path = Path.Combine(Path.GetTempPath(), "chuvadi-audit-r13-" + Guid.NewGuid().ToString("N") + ".log");
        new FileAuditSink(path).Record(new PrintAuditEvent { DocumentTitle = "T", PrinterName = "HP", Warnings = warnings });
        string line = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(path)).TrimStart('\uFEFF').TrimEnd('\r', '\n');
        string[] columns = line.Split('\t');
        Assert.Equal(15, columns.Length);
        return columns[14];
    }

    [Fact]
    public void Two_different_warning_lists_are_written_differently_and_split_back_exactly()
    {
        string first = WarningsColumn("a; b", "c"), second = WarningsColumn("a", "b; c");
        Assert.Equal("a\\u003B b; c", first);                          // r11 wrote both as "a; b; c"
        Assert.Equal("a; b\\u003B c", second);
        Assert.Equal(new[] { "a; b", "c" }, FileAuditSink.UnescapeWarnings(first));
        Assert.Equal(new[] { "a", "b; c" }, FileAuditSink.UnescapeWarnings(second));
        // Warnings without ";" are written exactly as before.
        Assert.Equal("Page 2: cut off; Pages 3-4: grey", WarningsColumn("Page 2: cut off", "Pages 3-4: grey"));
        string odd = "tab\there \\ \uD800";
        Assert.Equal(new[] { odd, "" }, FileAuditSink.UnescapeWarnings(WarningsColumn(odd, "")));
        Assert.Equal(new[] { "" }, FileAuditSink.UnescapeWarnings(WarningsColumn("")));
    }

    // ------------------------------------------------------------------ Rule 5 item 15 (b) and finding 2: XPS text

    private static VectorGlyphRun Run(params string?[] texts)
    {
        var run = new VectorGlyphRun(new VectorFont(XpsWriterTests.MakeFont()), 10, new VectorSolidBrush(new VectorColor(0, 0, 0, 255)));
        for (int i = 0; i < texts.Length; i++) run.Glyphs.Add(new VectorGlyph(5, 10 + 5 * i, 50, 5, texts[i]));
        return run;
    }

    private static List<XElement> Glyphs(VectorPage page)
    {
        var ms = new MemoryStream();
        XpsWriter.Write(new[] { page }, ms);
        using var zip = new ZipArchive(new MemoryStream(ms.ToArray()));
        using var reader = new StreamReader(zip.GetEntry("Documents/1/Pages/1.fpage")!.Open());
        return XDocument.Parse(reader.ReadToEnd()).Descendants().Where(e => e.Name.LocalName == "Glyphs").ToList();
    }

    [Fact]
    public void A_bad_run_loses_only_its_own_text_and_every_glyph_prints()
    {
        var page = new VectorPage(200, 100);
        page.Elements.Add(Run("o", "k"));
        var group = new VectorGroup();
        group.Children.Add(Run("x", "\u0001"));
        page.Elements.Add(group);
        page.Elements.Add(Run("f", "i"));
        Assert.True(XpsWriter.CanWrite(page, out string? why), why);
        Assert.Equal(new[] { "glyph run 2: glyph 2's text holds a character XML can't carry (U+0001 at index 0)" }, XpsWriter.TextLeftOut(page));
        List<XElement> glyphs = Glyphs(page);
        Assert.Equal(3, glyphs.Count);
        Assert.Equal(new[] { "ok", null, "fi" }, glyphs.Select(g => (string?)g.Attribute("UnicodeString")));
        Assert.All(glyphs, g => Assert.Equal("5,50;5,50", (string)g.Attribute("Indices")!));
    }

    [Fact]
    public void A_glyph_without_text_beside_known_text_is_reported_but_a_run_with_no_text_at_all_is_not()
    {
        var page = new VectorPage(200, 100);
        page.Elements.Add(Run("a", null));
        page.Elements.Add(Run("b", ""));
        page.Elements.Add(Run(null, null));                          // nothing known, nothing lost
        Assert.Equal(new[] { "glyph run 1: glyph 2 has no text", "glyph run 2: glyph 2 has no text" }, XpsWriter.TextLeftOut(page));
        Assert.All(Glyphs(page), g => Assert.Null(g.Attribute("UnicodeString")));
    }

    [Fact]
    public void The_job_warns_content_approximated_naming_the_pages_and_runs_never_the_text()
    {
        var good = new VectorPage(595.28, 841.89);
        good.Elements.Add(Run("o", "k"));
        var bad = new VectorPage(595.28, 841.89);
        bad.Elements.Add(Run("o", "k"));
        bad.Elements.Add(Run("secret", "\uD800"));
        bad.Elements.Add(Run("a", null));
        var warnings = new PrintWarningCollector();
        XpsSheetBuilder.BuildCounted(new VectorPageList(new[] { good, bad, bad }), new PrintSettings(), PrintTargetCapabilities.Default,
                                     MarginReference.SheetEdge, targetMakesCopies: false, skipBlankSides: false, CancellationToken.None, warnings);
        PrintWarning w = Assert.Single(warnings.ToArray());
        Assert.Equal(PrintWarningCode.ContentApproximated, w.Code);
        Assert.Equal(new[] { 2, 3 }, w.Pages);
        Assert.Equal("Pages 2 and 3: the searchable text of glyph runs 2, 3 is left out of the XPS (a character XPS can't carry, or a glyph"
                     + " without text; XpsWriter.TextLeftOut says which), so it can't be found or copied; the glyphs print", w.Message);
        Assert.DoesNotContain("secret", w.Message);
    }
}

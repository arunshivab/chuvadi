using System.Text;
using System.Text.Json;
using Chuvadi.Print.Remote;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0 r11 (D-680, the coordinator's lean): the audit log keeps every character (escaped, never replaced); the agent
/// token file is read strictly; the XPS writer never writes glyph text it can't carry (since r13, D-697, it leaves that
/// line's text out and says so, rather than refusing the page); the hub and agent never write U+FFFD in their JSON.
/// </summary>
public class V1NeverAlterR11Tests
{
    // ------------------------------------------------------------------ the audit log

    private static string AuditLine(PrintAuditEvent e)
    {
        string path = Path.Combine(Path.GetTempPath(), "chuvadi-audit-r11-" + Guid.NewGuid().ToString("N") + ".log");
        new FileAuditSink(path).Record(e);
        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.AsSpan(0, 3).ToArray()); // a new file starts with a BOM, as before
        Assert.True(bytes.AsSpan().IndexOf(new byte[] { 0xEF, 0xBF, 0xBD }) < 0, "no U+FFFD written");
        return new UTF8Encoding(false, true).GetString(bytes, 3, bytes.Length - 3).TrimEnd('\r', '\n');
    }

    [Fact]
    public void The_audit_log_escapes_tabs_newlines_backslashes_and_lone_surrogates_and_reads_back_exactly()
    {
        string title = "Q4\treport\r\nWard 3 \\ கொம்பு \uD800 end \U0001F5A8";
        string line = AuditLine(new PrintAuditEvent { DocumentTitle = title, UserName = "DOMAIN\\arun", PrinterName = "HP" });
        string[] columns = line.Split('\t');
        Assert.Equal(13, columns.Length);                              // the escaped tab doesn't split a column
        Assert.Equal("Q4\\treport\\r\\nWard 3 \\\\ கொம்பு \\uD800 end \U0001F5A8", columns[1]);
        Assert.Equal(title, FileAuditSink.Unescape(columns[1]));
        Assert.Equal("DOMAIN\\\\arun", columns[6]);
        Assert.Equal("DOMAIN\\arun", FileAuditSink.Unescape(columns[6]));
        // Text without these characters is written exactly as before.
        Assert.Equal("Monthly report", AuditLine(new PrintAuditEvent { DocumentTitle = "Monthly report", PrinterName = "HP" }).Split('\t')[1]);
    }

    [Theory]
    [InlineData("a\\")]
    [InlineData("a\\x")]
    [InlineData("a\\u12")]
    public void Unescape_refuses_what_escape_never_writes(string column)
        => Assert.Throws<FormatException>(() => FileAuditSink.Unescape(column));

    // ------------------------------------------------------------------ the agent token file

    private static string TempFile(byte[] content)
    {
        string path = Path.Combine(Path.GetTempPath(), "chuvadi-token-r11-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllBytes(path, content);
        return path;
    }

    [Fact]
    public void A_token_file_that_isnt_utf8_is_refused_by_name_not_read_with_U_FFFD()
    {
        string path = TempFile(new byte[] { (byte)'a', (byte)'b', 0xFF, (byte)'c' });
        var ex = Assert.Throws<InvalidDataException>(() => new FileAgentCredentialStore(path).GetToken());
        Assert.Equal("The agent token file '" + path + "' is not UTF-8 text (a byte that isn't, at offset 2), so it is not read;"
                     + " install the token again.", ex.Message);
        // A BOM (as Notepad writes) and the line end around a token are fine.
        string bom = TempFile(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.ASCII.GetBytes("tok-123\r\n")).ToArray());
        Assert.Equal("tok-123", new FileAgentCredentialStore(bom).GetToken());
    }

    [Fact]
    public void A_token_that_wouldnt_read_back_the_same_is_refused_when_set()
    {
        var store = new FileAgentCredentialStore(TempFile(Array.Empty<byte>()));
        Assert.Contains("lone surrogate", Assert.Throws<ArgumentException>(() => store.SetToken("ab\uD800")).Message);
        Assert.Contains("whitespace", Assert.Throws<ArgumentException>(() => store.SetToken(" ab")).Message);
        Assert.Contains("whitespace", Assert.Throws<ArgumentException>(() => store.SetToken("ab\n")).Message);
        store.SetToken("அ-tok");
        Assert.Equal("அ-tok", store.GetToken());
    }

    [Fact]
    public void A_presented_token_with_a_lone_surrogate_never_authenticates()
    {
        Assert.Throws<ArgumentException>(() => TokenAgentAuthenticator.Hash("a\uD800"));
        Assert.NotEqual(TokenAgentAuthenticator.Hash("a\uD83D\uDDA8"), TokenAgentAuthenticator.Hash("a\uFFFD"));
        var auth = new TokenAgentAuthenticator(new InMemoryAgentTokenStore());
        string token = auth.Issue("pc-1");
        Assert.True(auth.Authenticate("pc-1", token).Succeeded);
        Assert.False(auth.Authenticate("pc-1", "\uD800").Succeeded);   // fails, doesn't throw
        Assert.False(auth.Authenticate("pc-1", token + "\uDC00").Succeeded);
    }

    // ------------------------------------------------------------------ the XPS writer

    private static VectorPage TextPage(string text)
    {
        var page = new VectorPage(200, 100);
        var run = new VectorGlyphRun(new VectorFont(XpsWriterTests.MakeFont()), 10, new VectorSolidBrush(new VectorColor(0, 0, 0, 255)));
        run.Glyphs.Add(new VectorGlyph(5, 10, 50, 5, text));
        page.Elements.Add(run);
        return page;
    }

    // The text is built here from a code unit: xUnit serialises [InlineData] strings, and a lone surrogate would reach the
    // test as U+FFFD.
    [Theory]
    [InlineData("", 0x0001, "", "holds a character XML can't carry (U+0001 at index 0)")]
    [InlineData("ab", 0xD800, "", "holds a lone surrogate (U+D800 at index 2), which UTF-8 and XML can't carry")]
    [InlineData("", 0xDC00, "z", "holds a lone surrogate (U+DC00 at index 0), which UTF-8 and XML can't carry")]
    [InlineData("x", 0xFFFF, "", "holds a character XML can't carry (U+FFFF at index 1)")]
    public void Glyph_text_xps_cant_carry_is_never_written_and_is_named(string before, int codeUnit, string after, string reason)
    {
        string text = before + (char)codeUnit + after;
        Assert.Equal(before.Length + 1 + after.Length, text.Length);
        // r11 refused the page; r13 (D-697) prints it as vector without that text, and names the run.
        Assert.True(XpsWriter.CanWrite(TextPage(text), out string? why), why);
        Assert.Equal(new[] { "glyph run 1: glyph 1's text " + reason }, XpsWriter.TextLeftOut(TextPage(text)));
        var ms = new MemoryStream();
        XpsWriter.Write(new[] { TextPage(text) }, ms);
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(ms.ToArray()));
        using var reader = new StreamReader(zip.GetEntry("Documents/1/Pages/1.fpage")!.Open());
        var glyphs = System.Xml.Linq.XDocument.Parse(reader.ReadToEnd()).Descendants().Single(x => x.Name.LocalName == "Glyphs");
        Assert.Null(glyphs.Attribute("UnicodeString"));
        Assert.Equal("5,50", (string)glyphs.Attribute("Indices")!);   // the glyph prints
    }

    [Fact]
    public void Tabs_and_line_ends_in_glyph_text_are_kept_now_and_a_surrogate_pair_is_fine()
    {
        foreach (string text in new[] { "a\tb", "a\r\nb", "\U0001F5A8" })
        {
            Assert.True(XpsWriter.CanWrite(TextPage(text), out string? why), why);
            var ms = new MemoryStream();
            XpsWriter.Write(new[] { TextPage(text) }, ms);
            using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(ms.ToArray()));
            using var reader = new StreamReader(zip.GetEntry("Documents/1/Pages/1.fpage")!.Open());
            var glyphs = System.Xml.Linq.XDocument.Parse(reader.ReadToEnd()).Descendants().Single(e => e.Name.LocalName == "Glyphs");
            Assert.Equal(text, (string)glyphs.Attribute("UnicodeString")!); // was left out for tab, CR and LF
        }
    }

    // ------------------------------------------------------------------ the hub and agent JSON

    [Fact]
    public void Hub_json_refuses_a_lone_surrogate_and_writes_everything_else_as_before()
    {
        var job = new StoredJob { JobId = Guid.Empty, AgentId = "pc-1", Printer = "HP", Title = "Report \uD800", PayloadSha256 = "00" };
        var ex = Assert.Throws<JsonException>(() => JsonSerializer.SerializeToUtf8Bytes(job, RemoteProtocol.Json.StoredJob));
        Assert.Equal("A text value holds a lone surrogate (U+D800 at index 7); UTF-8 can't carry it, so it is refused rather than written"
                     + " as U+FFFD.", ex.Message);
        job.Title = "கொம்பு \U0001F5A8";
        job.UserName = "DOMAIN\\arun";
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(job, RemoteProtocol.Json.StoredJob);
        StoredJob back = JsonSerializer.Deserialize(json, RemoteProtocol.Json.StoredJob)!;
        Assert.Equal(("கொம்பு \U0001F5A8", "DOMAIN\\arun"), (back.Title, back.UserName));
        // The same bytes the default string handling writes (the converter only adds the check).
        string expected = "\"title\":" + JsonSerializer.Serialize("கொம்பு \U0001F5A8");
        Assert.Contains(expected, Encoding.UTF8.GetString(json));
    }
}

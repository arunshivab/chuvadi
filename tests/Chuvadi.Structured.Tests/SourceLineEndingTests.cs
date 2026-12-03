using System.Text;

namespace Chuvadi.Structured.Tests;

/// <summary>
/// D-462: nothing in Chuvadi.Structured may depend on how the source was checked out. A verbatim (<c>@"…"</c>, <c>$@"…"</c>)
/// or raw (<c>"""…"""</c>) string literal that spans lines takes the source file's own line endings, and GitHub's Windows
/// runner checks out with CRLF. Two guards, failing on every checkout:
/// <list type="number">
/// <item>the library source has no multi-line string literal, so the package's output never carries the checkout's line
/// endings (the same rule as Sheets' D-459 guard);</item>
/// <item>every multi-line sample text in these tests goes straight into <see cref="TestData.Lf"/>, so a test that edits a
/// sample by searching for <c>"\n"</c> works the same on LF and CRLF checkouts (PR #151's Windows failure).</item>
/// </list>
/// The scanner follows Sheets' <c>SourceLineEndingTests</c> (test-only, kept per test project).
/// </summary>
public class SourceLineEndingTests
{
    private const string Library = "src/Chuvadi.Structured";
    private const string Tests = "tests/Chuvadi.Structured.Tests";

    [Fact]
    public void No_multi_line_string_literal_in_the_Structured_library_source()
    {
        var (found, files) = Scan(Library, requireLf: false);
        Assert.True(files > 8, "only " + files + " source files found under " + Library);
        Assert.True(found.Count == 0,
            "Multi-line string literals take the checkout's line endings into the output; build the text with an explicit "
            + "\"\\n\" instead: " + string.Join(", ", found));
    }

    [Fact]
    public void Every_multi_line_sample_in_the_Structured_tests_goes_through_Lf()
    {
        var (found, files) = Scan(Tests, requireLf: true);
        Assert.True(files > 5, "only " + files + " test files found under " + Tests);
        Assert.True(found.Count == 0,
            "A multi-line sample text keeps the checkout's line endings (CRLF on Windows), so edits that search for \"\\n\" "
            + "miss; pass it to TestData.Lf(…) where it is written: " + string.Join(", ", found));
    }

    [Theory]
    [InlineData("var a = @\"x\ny\";", 1)]
    [InlineData("var a = @\"x\r\ny\";", 1)]
    [InlineData("var a = $@\"x{b}\ny\";", 1)]
    [InlineData("var a = @$\"x\ny\";", 1)]
    [InlineData("var a = \"\"\"\nx\n\"\"\";", 1)]
    [InlineData("var a = $$\"\"\"\nx {{b}}\n\"\"\";", 1)]
    [InlineData("var a = @\"x \"\"q\"\" y\";\nvar b = @\"z\";", 0)]
    [InlineData("var a = \"x\\ny\";\nvar b = '\"';\nvar c = \"@\\\"\";", 0)]
    [InlineData("// @\"not a literal\n/* @\"nor\nthis */\nvar a = 1;", 0)]
    [InlineData("var a = \"\"\"one line\"\"\";", 0)]
    [InlineData("var a = @\"one\";\nvar b = @\"two\nthree\";", 1)]
    public void The_scanner_finds_exactly_the_multi_line_literals(string source, int expected)
        => Assert.Equal(expected, MultiLineLiterals(source).Count);

    [Theory]
    [InlineData("var a = TestData.Lf(\"\"\"\nx\n\"\"\");", 0)]
    [InlineData("var a = Lf(\"\"\"\r\nx\r\n\"\"\");", 0)]
    [InlineData("var a = Crlf(TestData.Lf(\"\"\"\nx\n\"\"\"));", 0)]
    [InlineData("var a = Lf( \"\"\"\nx\n\"\"\");", 0)]
    [InlineData("var a = \"\"\"\nx\n\"\"\";", 1)]
    [InlineData("var a = Crlf(\"\"\"\nx\n\"\"\");", 1)]
    [InlineData("var a = Self(\"\"\"\nx\n\"\"\");", 1)]
    public void A_sample_counts_as_normalised_only_when_it_goes_straight_into_Lf(string source, int expected)
        => Assert.Equal(expected, MultiLineLiterals(source).Count(l => !GoesIntoLf(source, l.Start)));

    private static (List<string> Found, int Files) Scan(string project, bool requireLf)
    {
        var root = RepoRoot();
        var dir = Path.Combine(root, project.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(Directory.Exists(dir), "missing source folder: " + dir);
        var found = new List<string>();
        int files = 0;
        foreach (var file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (rel.Contains("/obj/") || rel.Contains("/bin/")) continue;
            files++;
            string text = File.ReadAllText(file, Encoding.UTF8);
            foreach (var (line, start) in MultiLineLiterals(text))
                if (!requireLf || !GoesIntoLf(text, start)) found.Add($"{rel}:{line}");
        }
        return (found, files);
    }

    /// <summary>True when the literal starting at <paramref name="start"/> is the argument of a call to Lf(…).</summary>
    internal static bool GoesIntoLf(string s, int start)
    {
        int k = start - 1;
        while (k >= 0 && (s[k] == ' ' || s[k] == '\t')) k--;
        if (k < 0 || s[k] != '(') return false;
        k--;
        if (k < 1 || s[k] != 'f' || s[k - 1] != 'L') return false;
        return k - 2 < 0 || !(char.IsLetterOrDigit(s[k - 2]) || s[k - 2] == '_');
    }

    /// <summary>The 1-based start line and start index of every verbatim or raw string literal that contains a line break.</summary>
    internal static List<(int Line, int Start)> MultiLineLiterals(string s)
    {
        var found = new List<(int, int)>();
        int i = 0, n = s.Length;
        int LineOf(int k) { int l = 1; for (int j = 0; j < k; j++) if (s[j] == '\n') l++; return l; }
        while (i < n)
        {
            char c = s[i];
            if (c == '/' && i + 1 < n && s[i + 1] == '/') { int e = s.IndexOf('\n', i); i = e < 0 ? n : e; continue; }
            if (c == '/' && i + 1 < n && s[i + 1] == '*') { int e = s.IndexOf("*/", i + 2, StringComparison.Ordinal); i = e < 0 ? n : e + 2; continue; }

            // Raw string: optional $s, then three or more quotes.
            int k = i;
            while (k < n && s[k] == '$') k++;
            int q = k;
            while (q < n && s[q] == '"') q++;
            if (q - k >= 3)
            {
                string close = new('"', q - k);
                int end = s.IndexOf(close, q, StringComparison.Ordinal);
                int stop = end < 0 ? n : end + close.Length;
                if (s.AsSpan(i, stop - i).IndexOfAny('\n', '\r') >= 0) found.Add((LineOf(i), i));
                i = stop;
                continue;
            }

            // Verbatim: @" or $@" or @$".
            int v = -1;
            if (c == '@' && i + 1 < n && s[i + 1] == '"') v = i + 2;
            else if (c == '@' && i + 2 < n && s[i + 1] == '$' && s[i + 2] == '"') v = i + 3;
            else if (c == '$' && i + 2 < n && s[i + 1] == '@' && s[i + 2] == '"') v = i + 3;
            if (v >= 0)
            {
                int j = v;
                while (j < n)
                {
                    if (s[j] == '"') { if (j + 1 < n && s[j + 1] == '"') { j += 2; continue; } j++; break; }
                    j++;
                }
                if (s.AsSpan(i, j - i).IndexOfAny('\n', '\r') >= 0) found.Add((LineOf(i), i));
                i = j;
                continue;
            }

            // Regular or interpolated string: skip it, honouring escapes.
            if (c == '"' || (c == '$' && i + 1 < n && s[i + 1] == '"'))
            {
                int j = c == '$' ? i + 2 : i + 1;
                while (j < n && s[j] != '"' && s[j] != '\n') { if (s[j] == '\\') j++; j++; }
                i = j + 1;
                continue;
            }

            // Character literal ('"', '\'', '\u0022').
            if (c == '\'')
            {
                int close = s.IndexOf('\'', i + (i + 1 < n && s[i + 1] == '\\' ? 3 : 2));
                if (close > 0 && close - i <= 8) { i = close + 1; continue; }
            }
            i++;
        }
        return found;
    }

    private static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "Chuvadi.slnx"))) return d.FullName;
        throw new InvalidOperationException("Chuvadi.slnx not found above " + AppContext.BaseDirectory);
    }
}

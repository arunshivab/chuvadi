using System.Text;

namespace Chuvadi.Sheets.Tests;

/// <summary>
/// 2.3.0 (D-459): Sheets' output must not depend on how the source was checked out. A verbatim (<c>@"…"</c>,
/// <c>$@"…"</c>) or raw (<c>"""…"""</c>) string literal that spans lines takes the source file's own line endings, so a
/// CRLF checkout (GitHub's Windows runner) put CR bytes into xl/theme/theme1.xml and docProps/core.xml. The output
/// checks in the <c>newlines</c> group catch that only when the build itself ran from a CRLF checkout; this guard fails
/// on every checkout, by finding any multi-line string literal in the Sheets packages' source.
/// </summary>
public class SourceLineEndingTests
{
    private static readonly string[] Projects = { "src/Chuvadi.Sheets", "src/Chuvadi.Sheets.Legacy" };

    [Fact]
    public void No_multi_line_string_literal_in_the_Sheets_sources()
    {
        var root = RepoRoot();
        var found = new List<string>();
        int files = 0;
        foreach (var project in Projects)
        {
            var dir = Path.Combine(root, project.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(Directory.Exists(dir), "missing source folder: " + dir);
            foreach (var file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (rel.Contains("/obj/") || rel.Contains("/bin/")) continue;
                files++;
                foreach (var line in MultiLineLiterals(File.ReadAllText(file, Encoding.UTF8)))
                    found.Add($"{rel}:{line}");
            }
        }
        Assert.True(files > 50, "only " + files + " source files found under " + root);
        Assert.True(found.Count == 0,
            "Multi-line string literals take the checkout's line endings into the output; build the text with an explicit "
            + "\"\\n\" instead: " + string.Join(", ", found));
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
    [InlineData("const string x = Decl + \"\\n\" +\n@\"<a:theme/>\";", 0)]
    [InlineData("var a = @\"one\";\nvar b = @\"two\nthree\";", 1)]
    public void The_scanner_finds_exactly_the_multi_line_literals(string source, int expected)
        => Assert.Equal(expected, MultiLineLiterals(source).Count);

    /// <summary>The 1-based start lines of every verbatim or raw string literal that contains a line break.</summary>
    internal static List<int> MultiLineLiterals(string s)
    {
        var lines = new List<int>();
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
                if (s.AsSpan(i, stop - i).IndexOfAny('\n', '\r') >= 0) lines.Add(LineOf(i));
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
                if (s.AsSpan(i, j - i).IndexOfAny('\n', '\r') >= 0) lines.Add(LineOf(i));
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
        return lines;
    }

    private static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "Chuvadi.slnx"))) return d.FullName;
        throw new InvalidOperationException("Chuvadi.slnx not found above " + AppContext.BaseDirectory);
    }
}

using System.Text.Json;
using Chuvadi.Zip;
using Chuvadi.Zip.Rar;

namespace Chuvadi.Zip.Rar.Tests;

/// <summary>
/// A fact that runs only when the public RAR test corpus is on disk. Set CHUVADI_RAR_TEST_DATA to the
/// <c>test/files</c> folder of the rarfile repository (see CORPUS.md). With the variable unset or the folder
/// missing the test is reported as skipped, so a plain clone builds and tests green without the archives.
/// </summary>
public sealed class RarCorpusFactAttribute : FactAttribute
{
    public const string Variable = "CHUVADI_RAR_TEST_DATA";
    public RarCorpusFactAttribute()
    {
        var dir = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrWhiteSpace(dir)) Skip = $"{Variable} is not set; the public RAR corpus is optional (see tests/Chuvadi.Zip.Rar.Tests/CORPUS.md).";
        else if (!Directory.Exists(dir)) Skip = $"{Variable} points to '{dir}', which does not exist.";
    }
}

/// <summary>Checks RarLister against the archives of the public corpus. The archives are never committed.</summary>
public class RarCorpusTests
{
    private static string Dir => Environment.GetEnvironmentVariable(RarCorpusFactAttribute.Variable)!;

    private static JsonElement Expected()
    {
        using var s = typeof(RarCorpusTests).Assembly.GetManifestResourceStream("corpus-expected.json")!;
        return JsonDocument.Parse(s).RootElement.Clone();
    }

    private static string Redir(RarRedirectionType t) => t.ToString();

    [RarCorpusFact]
    public void Every_archive_in_the_expected_list_is_present_and_matches()
    {
        var exp = Expected();
        int checkedCount = 0;
        foreach (var prop in exp.EnumerateObject())
        {
            string path = Path.Combine(Dir, prop.Name);
            // a set-but-incomplete folder is a pin mismatch, not a skip
            Assert.True(File.Exists(path), $"{prop.Name} is missing from {Dir}; fetch the corpus at the commit named in CORPUS.md.");
            var status = RarLister.TryOpen(File.ReadAllBytes(path), out var rar);
            var e = prop.Value;
            Assert.Equal(e.GetProperty("status").GetString(), status.ToString());
            var list = e.GetProperty("entries");
            if (status != ArchiveListStatus.Ok) { Assert.Equal(0, list.GetArrayLength()); checkedCount++; continue; }
            Assert.NotNull(rar);
            Assert.Equal(e.GetProperty("solid").GetBoolean(), rar!.IsSolid);
            Assert.Equal(e.GetProperty("multi").GetBoolean(), rar.IsMultiVolume);
            Assert.Equal(list.GetArrayLength(), rar.Count);
            int i = 0;
            foreach (var x in list.EnumerateArray())
            {
                var got = rar.Entries[i++];
                string where = $"{prop.Name} entry {i}";
                Assert.True(x.GetProperty("name").GetString() == got.Name, where + " name");
                Assert.True(x.GetProperty("size").GetInt64() == got.Size, where + " size");
                uint? crc = x.GetProperty("crc").ValueKind == JsonValueKind.Null ? null : x.GetProperty("crc").GetUInt32();
                Assert.True(crc == got.Crc32, where + " crc");
                Assert.True(x.GetProperty("dir").GetBoolean() == got.IsDirectory, where + " directory flag");
                Assert.True(x.GetProperty("redir").GetString() == Redir(got.Redirection), where + " redirection");
                string? target = x.GetProperty("target").ValueKind == JsonValueKind.Null ? null : x.GetProperty("target").GetString();
                Assert.True(target == got.RedirectionTarget, where + " redirection target");
            }
            checkedCount++;
        }
        Assert.True(checkedCount >= 50, $"only {checkedCount} archives were checked");
    }

    [RarCorpusFact]
    public void Header_encrypted_archive_reports_EncryptedHeaders_and_old_formats_report_UnsupportedVersion()
    {
        Assert.Equal(ArchiveListStatus.EncryptedHeaders, RarLister.TryOpen(File.ReadAllBytes(Path.Combine(Dir, "rar5-hpsw.rar")), out _));
        foreach (var n in new[] { "rar3-solid.rar", "rar15-comment.rar", "unicode.rar", "ctime0.rar" })
            Assert.Equal(ArchiveListStatus.UnsupportedVersion, RarLister.TryOpen(File.ReadAllBytes(Path.Combine(Dir, n)), out _));
    }

    [RarCorpusFact]
    public void Every_rar_file_in_the_folder_lists_without_throwing()
    {
        foreach (var f in Directory.GetFiles(Dir, "*.rar"))
        {
            var ex = Record.Exception(() => RarLister.TryOpen(File.ReadAllBytes(f), out _));
            Assert.True(ex is null, $"{Path.GetFileName(f)} threw {ex}");
        }
    }
}

using System.Text.Json;
using Chuvadi.Zip;
using Chuvadi.Zip.SevenZip;

namespace Chuvadi.Zip.SevenZip.Tests;

/// <summary>
/// A fact that runs only when the public 7z test corpus is on disk. Set CHUVADI_7Z_TEST_DATA to the
/// <c>src/test/resources</c> folder of the commons-compress repository (see CORPUS.md). With the variable unset
/// or the folder missing the test is reported as skipped.
/// </summary>
public sealed class SevenZipCorpusFactAttribute : FactAttribute
{
    public const string Variable = "CHUVADI_7Z_TEST_DATA";
    public SevenZipCorpusFactAttribute()
    {
        var dir = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrWhiteSpace(dir)) Skip = $"{Variable} is not set; the public 7z corpus is optional (see tests/Chuvadi.Zip.SevenZip.Tests/CORPUS.md).";
        else if (!Directory.Exists(dir)) Skip = $"{Variable} points to '{dir}', which does not exist.";
    }
}

/// <summary>Checks SevenZipReader against the archives of the public corpus. The archives are never committed.</summary>
public class SevenZipCorpusTests
{
    private static string Dir => Environment.GetEnvironmentVariable(SevenZipCorpusFactAttribute.Variable)!;

    private static JsonElement Expected()
    {
        using var s = typeof(SevenZipCorpusTests).Assembly.GetManifestResourceStream("Fixtures.corpus-expected.json")!;
        return JsonDocument.Parse(s).RootElement.Clone();
    }

    private static SevenZipReaderOptions Roomy => new() { Limits = new ZipExtractionLimits { MaxEntries = 100_000 } };

    [SevenZipCorpusFact]
    public void Every_archive_in_the_expected_list_is_present_and_matches()
    {
        int n = 0;
        foreach (var prop in Expected().EnumerateObject())
        {
            string path = Path.Combine(Dir, prop.Name);
            Assert.True(File.Exists(path), $"{prop.Name} is missing from {Dir}; fetch the corpus at the commit named in CORPUS.md.");
            var status = SevenZipReader.TryOpen(File.ReadAllBytes(path), out var r, Roomy);
            var e = prop.Value;
            Assert.Equal(e.GetProperty("status").GetString(), status.ToString());
            if (status != ArchiveListStatus.Ok) { n++; continue; }
            Assert.NotNull(r);
            Assert.Equal(e.GetProperty("count").GetInt32(), r!.Count);
            int i = 0;
            foreach (var x in e.GetProperty("entries").EnumerateArray())
            {
                var got = r.Entries[i++];
                string where = $"{prop.Name} entry {i}";
                Assert.True(x.GetProperty("name").GetString() == got.Name, where + " name");
                Assert.True(x.GetProperty("size").GetInt64() == got.Size, where + " size");
                uint? crc = x.GetProperty("crc").ValueKind == JsonValueKind.Null ? null : x.GetProperty("crc").GetUInt32();
                Assert.True(crc == got.Crc32, where + " crc");
                Assert.True(x.GetProperty("dir").GetBoolean() == got.IsDirectory, where + " directory flag");
                Assert.True(x.GetProperty("enc").GetBoolean() == got.IsEncrypted, where + " encrypted flag");
                Assert.True(x.GetProperty("link").GetBoolean() == got.IsSymlink, where + " symlink flag");
                Assert.True(x.GetProperty("anti").GetBoolean() == got.IsAnti, where + " anti flag");
            }
            n++;
        }
        Assert.True(n >= 30, $"only {n} archives were checked");
    }

    [SevenZipCorpusFact]
    public void Entry_bomb_hits_the_default_entry_limit_and_lists_with_a_higher_one()
    {
        var bytes = File.ReadAllBytes(Path.Combine(Dir, "COMPRESS-592.7z"));
        var ex = Assert.Throws<ZipLimitExceededException>(() => SevenZipReader.TryOpen(bytes, out _));
        Assert.Equal(ZipLimit.EntryCount, ex.Limit);
        Assert.Equal(ArchiveListStatus.Ok, SevenZipReader.TryOpen(bytes, out var r, Roomy));
        Assert.Equal(70001, r!.Count);
    }

    [SevenZipCorpusFact]
    public void Empty_archive_archive_properties_and_unnamed_entries_are_read()
    {
        Assert.Equal(ArchiveListStatus.Ok, SevenZipReader.TryOpen(File.ReadAllBytes(Path.Combine(Dir, "COMPRESS-492.7z")), out var empty));
        Assert.Equal(0, empty!.Count);

        Assert.Equal(ArchiveListStatus.Ok, SevenZipReader.TryOpen(File.ReadAllBytes(Path.Combine(Dir, "COMPRESS-681.7z")), out var props));
        Assert.Equal("COMPRESS-681.txt", Assert.Single(props!.Entries).Name);

        Assert.Equal(ArchiveListStatus.Ok, SevenZipReader.TryOpen(File.ReadAllBytes(Path.Combine(Dir, "bla-nonames.7z")), out var nn));
        Assert.Equal(2, nn!.Count);
        foreach (var e in nn.Entries) { Assert.Equal("", e.Name); Assert.Null(e.NormalizedName); Assert.NotNull(e.UnsafeReason); }
    }

    [SevenZipCorpusFact]
    public void Header_encrypted_archive_reports_EncryptedHeaders()
        => Assert.Equal(ArchiveListStatus.EncryptedHeaders, SevenZipReader.TryOpen(File.ReadAllBytes(Path.Combine(Dir, "bla.encrypted.7z")), out _));

    [SevenZipCorpusFact]
    public void Every_7z_file_in_the_folder_lists_or_throws_only_a_limit()
    {
        foreach (var f in Directory.GetFiles(Dir, "*", SearchOption.AllDirectories).Where(x => x.EndsWith(".7z") || x.Contains(".7z.")))
        {
            var ex = Record.Exception(() => SevenZipReader.TryOpen(File.ReadAllBytes(f), out _));
            Assert.True(ex is null or ZipLimitExceededException, $"{Path.GetFileName(f)} threw {ex}");
        }
    }
}

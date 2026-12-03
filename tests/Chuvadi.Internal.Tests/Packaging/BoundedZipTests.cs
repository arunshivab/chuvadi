using System.IO.Compression;
using static Chuvadi.Internal.Tests.Packaging.PackageTestZip;

namespace Chuvadi.Internal.Tests.Packaging;

/// <summary><see cref="BoundedZip"/>: the container limits, applied before anything is inflated.</summary>
public class BoundedZipTests
{
    private static BoundedZip Open(byte[] zip, PackageReadLimits limits, CancellationToken ct = default)
        => BoundedZip.Open(new MemoryStream(zip), limits, ct);

    [Fact]
    public void Names_are_normalised_and_folders_left_out()
    {
        byte[] z = Build(("a\\b.xml", "<a/>"), ("/c.xml", "<c/>"), ("dir/", ""));
        using BoundedZip zip = Open(z, new PackageReadLimits());
        Assert.Equal(new[] { "a/b.xml", "c.xml" }, zip.Names);
        Assert.True(zip.Contains("A/B.XML"));
        Assert.Equal(4, zip.LengthOf("/a\\b.xml"));
        Assert.Equal(-1, zip.LengthOf("missing"));
        Assert.Equal("<c/>", System.Text.Encoding.UTF8.GetString(zip.ReadAll("c.xml", 10)!));
        Assert.Null(zip.OpenEntry("missing", null));
    }

    [Fact]
    public void Entry_count_is_refused_from_the_end_record()
    {
        byte[] z = Build(Enumerable.Range(0, 50).Select(i => ($"e{i}.txt", "x")).ToArray());
        Assert.Equal(50, BoundedZip.ReadDeclaredEntryCount(new MemoryStream(z)));
        var ex = Assert.Throws<PackageReadLimitException>(() => Open(z, new PackageReadLimits { MaxEntries = 49 }));
        Assert.Equal(PackageReadLimit.Entries, ex.Limit);
        Assert.Equal(50, ex.Actual);
        Assert.Equal(49, ex.Allowed);
    }

    [Fact]
    public void Total_and_ratio_are_checked_from_declared_sizes()
    {
        byte[] zeros = new byte[4 << 20];
        byte[] z = Build(("big.bin", zeros, CompressionLevel.SmallestSize));
        var total = Assert.Throws<PackageReadLimitException>(() => Open(z, new PackageReadLimits { MaxTotalUncompressedBytes = 1 << 20 }));
        Assert.Equal(PackageReadLimit.TotalUncompressedBytes, total.Limit);
        var ratio = Assert.Throws<PackageReadLimitException>(() => Open(z, new PackageReadLimits { MaxCompressionRatio = 200 }));
        Assert.Equal(PackageReadLimit.CompressionRatio, ratio.Limit);
        Assert.Equal("big.bin", ratio.EntryName);
        // Under the threshold an entry is exempt from the ratio check.
        using BoundedZip ok = Open(z, new PackageReadLimits { MaxCompressionRatio = 200, CompressionRatioThresholdBytes = 8 << 20 });
        Assert.Single(ok.Names);
    }

    [Fact]
    public void Entry_cap_applies_before_and_while_reading()
    {
        byte[] z = Build(("p.bin", new byte[1000], CompressionLevel.Optimal));
        using BoundedZip zip = Open(z, new PackageReadLimits());
        var ex = Assert.Throws<PackageReadLimitException>(() => zip.OpenEntry("p.bin", 999));
        Assert.Equal(PackageReadLimit.EntryBytes, ex.Limit);
        Assert.Equal(1000, zip.ReadAll("p.bin", 1000)!.Length);
    }

    [Fact]
    public void Letter_case_duplicates_are_refused_or_first_wins()
    {
        byte[] z = Build(("a.xml", "<first/>"), ("A.XML", "<second/>"));
        var ex = Assert.Throws<InvalidDataException>(() => Open(z, new PackageReadLimits()));
        Assert.Contains("letter case", ex.Message);
        using BoundedZip zip = Open(z, new PackageReadLimits { RefuseCaseDuplicates = false });
        Assert.Equal("<first/>", System.Text.Encoding.UTF8.GetString(zip.ReadAll("a.xml", null)!));
        Assert.Single(zip.Names);
    }

    [Fact]
    public void Not_a_zip_and_cancellation()
    {
        Assert.Throws<InvalidDataException>(() => Open(new byte[100], new PackageReadLimits()));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => Open(Build(("a", "b")), new PackageReadLimits(), cts.Token));
        using var cts2 = new CancellationTokenSource();
        using BoundedZip zip = Open(Build(("a", "b")), new PackageReadLimits(), cts2.Token);
        using Stream s = zip.OpenEntry("a", null)!;
        cts2.Cancel();
        Assert.Throws<OperationCanceledException>(() => s.ReadByte());
    }

    [Fact]
    public void Truncated_zips_never_escape_as_other_exceptions()
    {
        byte[] z = Build(Basic().ToArray());
        for (int cut = 0; cut < z.Length; cut += 7)
        {
            try
            {
                using BoundedZip zip = Open(z[..cut], new PackageReadLimits());
                foreach (string n in zip.Names) zip.ReadAll(n, 1 << 20);
            }
            catch (InvalidDataException)
            {
            }
            catch (PackageReadLimitException)
            {
            }
        }
    }
}

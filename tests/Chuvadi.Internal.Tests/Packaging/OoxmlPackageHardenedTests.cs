using System.Text;
using static Chuvadi.Internal.Tests.Packaging.PackageTestZip;

namespace Chuvadi.Internal.Tests.Packaging;

/// <summary>
/// The hardened <see cref="OoxmlPackage.Open(Stream, PackageReadLimits, CancellationToken, bool)"/>, and the original
/// <see cref="OoxmlPackage.Open(Stream)"/> pinned as it was (Docs and Sheets use it; its behaviour must not move).
/// </summary>
public class OoxmlPackageHardenedTests
{
    private static OoxmlPackage Hardened(List<(string, string)> entries, PackageReadLimits? limits = null, CancellationToken ct = default)
        => OoxmlPackage.Open(new MemoryStream(Build(entries.ToArray())), limits ?? Strict(), ct);

    private static string Text(Stream s)
    {
        using (s) using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
    }

    [Fact]
    public void Parts_content_types_and_relationships()
    {
        using OoxmlPackage pkg = Hardened(Basic());
        Assert.Equal("application/x-main+xml", pkg.GetPart("/doc/main.xml")!.ContentType);
        Assert.Equal("<main>  text  </main>", Text(pkg.OpenPart("/doc/main.xml")));
        PackageRelationship root = Assert.Single(pkg.GetRelationships("/"));
        Assert.Equal("doc/main.xml", root.Target);
        var rels = pkg.GetRelationships("/doc/main.xml").ToList();
        Assert.Equal(2, rels.Count);
        Assert.True(rels[1].IsExternal);
        Assert.Empty(pkg.GetRelationships("/doc/other.xml"));
        Assert.Contains("/doc/main.xml", pkg.EntryNames);
        Assert.Equal(21, pkg.EntryLength("/doc/main.xml"));
    }

    [Fact]
    public void Override_names_are_percent_decoded()
    {
        var e = Basic();
        e[0] = ("[Content_Types].xml", ContentTypes.Replace("/doc/main.xml", "/doc/ma%69n.xml"));
        using OoxmlPackage pkg = Hardened(e);
        Assert.Equal("application/x-main+xml", pkg.GetPart("/doc/main.xml")!.ContentType);
    }

    [Fact]
    public void Relationships_are_read_on_demand_and_damage_stays_local()
    {
        var e = Basic();
        e.Add(("doc/_rels/unused.xml.rels", "<Relationships><broken"));
        using (OoxmlPackage pkg = Hardened(e))
        {
            Assert.Single(pkg.GetRelationships("/"));
            Assert.Throws<InvalidDataException>(() => pkg.GetRelationships("/doc/unused.xml"));
            Assert.Empty(pkg.GetRelationships("/doc/unused.xml"));   // reported once, then read as empty
        }
        var eager = new PackageReadLimits { LoadRelationshipsOnDemand = false, MaxManifestBytes = 1 << 20 };
        Assert.Throws<InvalidDataException>(() => Hardened(e, eager));
    }

    [Fact]
    public void Repeated_and_empty_relationships_are_skipped()
    {
        var e = Basic();
        e[3] = ("doc/_rels/main.xml.rels", Rels(Rel("a", "one.xml") + Rel("a", "two.xml") + Rel("", "x.xml") + "<Relationship Id=\"b\" Type=\"t\" Target=\"\"/>"));
        using OoxmlPackage pkg = Hardened(e);
        PackageRelationship r = Assert.Single(pkg.GetRelationships("/doc/main.xml"));
        Assert.Equal("one.xml", r.Target);
    }

    [Fact]
    public void Manifest_limits_apply()
    {
        var big = Basic();
        big[3] = ("doc/_rels/main.xml.rels", Rels(string.Concat(Enumerable.Range(0, 500).Select(i => Rel("r" + i, "p" + i + ".xml")))));
        using (OoxmlPackage pkg = Hardened(big, Strict(manifest: 4096)))
        {
            var ex = Assert.Throws<PackageReadLimitException>(() => pkg.GetRelationships("/doc/main.xml"));
            Assert.Equal(PackageReadLimit.EntryBytes, ex.Limit);
        }
        using (OoxmlPackage pkg = Hardened(big, Strict(elements: 100)))
        {
            var ex = Assert.Throws<PackageReadLimitException>(() => pkg.GetRelationships("/doc/main.xml"));
            Assert.Equal(PackageReadLimit.XmlElements, ex.Limit);
        }
        var deep = Basic();
        deep[0] = ("[Content_Types].xml", "<Types>" + string.Concat(Enumerable.Repeat("<x>", 40)) + string.Concat(Enumerable.Repeat("</x>", 40)) + "</Types>");
        Assert.Equal(PackageReadLimit.XmlDepth, Assert.Throws<PackageReadLimitException>(() => Hardened(deep, Strict(depth: 16))).Limit);
    }

    [Fact]
    public void Dtd_in_a_manifest_is_refused_and_missing_manifest_is_damage()
    {
        var dtd = Basic();
        dtd[1] = ("_rels/.rels", "<!DOCTYPE r [<!ENTITY e \"x\">]>" + Rels(Rel("r1", "doc/main.xml")));
        using (OoxmlPackage pkg = Hardened(dtd))
            Assert.Throws<InvalidDataException>(() => pkg.GetRelationships("/"));
        var none = Basic();
        none.RemoveAt(0);
        Assert.Throws<InvalidDataException>(() => Hardened(none));
    }

    [Fact]
    public void Entries_are_read_whether_declared_or_not_with_a_cap()
    {
        var e = Basic();
        e.Add(("doc/media/p.bin", new string('z', 300)));   // no Default for .bin: not a declared part
        using OoxmlPackage pkg = Hardened(e);
        Assert.False(pkg.HasPart("/doc/media/p.bin"));
        Assert.Equal(300, Text(pkg.OpenEntry("/doc/media/p.bin", 300)!).Length);
        Assert.Equal(PackageReadLimit.EntryBytes, Assert.Throws<PackageReadLimitException>(() => pkg.OpenEntry("/doc/media/p.bin", 299)).Limit);
        Assert.Null(pkg.OpenEntry("/nothing", null));
    }

    [Fact]
    public void Container_limits_and_case_duplicates_come_from_the_bounded_zip()
    {
        var e = Basic();
        e.Add(("DOC/MAIN.XML", "<other/>"));
        Assert.Contains("letter case", Assert.Throws<InvalidDataException>(() => Hardened(e)).Message);
        Assert.Equal(PackageReadLimit.Entries,
            Assert.Throws<PackageReadLimitException>(() => Hardened(Basic(), new PackageReadLimits { MaxEntries = 3 })).Limit);
    }

    [Fact]
    public void Cancellation_reaches_later_reads()
    {
        using var cts = new CancellationTokenSource();
        using OoxmlPackage pkg = Hardened(Basic(), ct: cts.Token);
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => pkg.GetRelationships("/doc/main.xml"));
        Assert.Throws<OperationCanceledException>(() => pkg.OpenPart("/doc/main.xml").ReadByte());
    }

    [Theory]
    [InlineData("/ppt/presentation.xml", "slides/slide1.xml", "/ppt/slides/slide1.xml")]
    [InlineData("/ppt/slides/slide1.xml", "../media/a.png", "/ppt/media/a.png")]
    [InlineData("/ppt/slides/slide1.xml", "/ppt/media/a.png", "/ppt/media/a.png")]
    [InlineData("/", "ppt/presentation.xml", "/ppt/presentation.xml")]
    [InlineData("/ppt/slides/slide1.xml", ".\\x\\.\\y.xml#frag", "/ppt/slides/x/y.xml")]
    [InlineData("/ppt/slides/slide1.xml", "a%20b.xml", "/ppt/slides/a b.xml")]
    [InlineData("/ppt/slides/slide1.xml", "../../../etc/passwd", null)]
    [InlineData("/ppt/slides/slide1.xml", "https://example.invalid/x", null)]
    [InlineData("/ppt/slides/slide1.xml", "#only", null)]
    [InlineData("/a.xml", "..", null)]
    public void Targets_resolve_inside_the_package_only(string source, string target, string? expected)
        => Assert.Equal(expected, OoxmlPackage.ResolveTarget(source, target));

    [Fact]
    public void Hardened_only_methods_need_the_hardened_open()
    {
        using var pkg = OoxmlPackage.Open(new MemoryStream(Build(Basic().ToArray())));
        Assert.Throws<InvalidOperationException>(() => pkg.OpenEntry("/doc/main.xml", null));
    }

    [Fact]
    public void Leave_open_keeps_the_caller_stream()
    {
        var ms = new MemoryStream(Build(Basic().ToArray()));
        using (OoxmlPackage.Open(ms, Strict(), default, leaveOpen: true)) { }
        Assert.True(ms.CanRead);
        using (OoxmlPackage.Open(ms, Strict(), default)) { }
        Assert.False(ms.CanRead);
    }

    // ---- The original Open(Stream), pinned ------------------------------------------------------------------------

    [Fact]
    public void Original_open_is_unchanged()
    {
        // Case duplicates: the first entry wins.
        var dup = Basic();
        dup.Add(("DOC/MAIN.XML", "<other/>"));
        using (var pkg = OoxmlPackage.Open(new MemoryStream(Build(dup.ToArray()))))
            Assert.Equal("<main>  text  </main>", Text(pkg.OpenPart("/doc/main.xml")));

        // Every .rels part is read at open: a damaged one fails the open.
        var broken = Basic();
        broken.Add(("doc/_rels/unused.xml.rels", "<Relationships><broken"));
        Assert.ThrowsAny<System.Xml.XmlException>(() => OoxmlPackage.Open(new MemoryStream(Build(broken.ToArray()))));

        // Override names are not percent-decoded; repeated relationship ids are all kept.
        var e = Basic();
        e[0] = ("[Content_Types].xml", ContentTypes.Replace("/doc/main.xml", "/doc/ma%69n.xml"));
        e[3] = ("doc/_rels/main.xml.rels", Rels(Rel("a", "one.xml") + Rel("a", "two.xml")));
        using (var pkg = OoxmlPackage.Open(new MemoryStream(Build(e.ToArray()))))
        {
            Assert.Equal("application/xml", pkg.GetPart("/doc/main.xml")!.ContentType);   // the Default, not the override
            Assert.Equal("application/x-main+xml", pkg.GetPart("/doc/ma%69n.xml")!.ContentType);
            Assert.Equal(2, pkg.GetRelationships("/doc/main.xml").Count());
        }

        // An empty relationship id is an ArgumentException from the package layer (Sheets maps it to a malformed file).
        var empty = Basic();
        empty[3] = ("doc/_rels/main.xml.rels", Rels("<Relationship Id=\"\" Type=\"t\" Target=\"x.xml\"/>"));
        Assert.ThrowsAny<ArgumentException>(() => OoxmlPackage.Open(new MemoryStream(Build(empty.ToArray()))));
    }
}

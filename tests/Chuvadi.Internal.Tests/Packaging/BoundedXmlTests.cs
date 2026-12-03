using System.Text;
using System.Xml;

namespace Chuvadi.Internal.Tests.Packaging;

/// <summary><see cref="BoundedXml"/>: one hardened reader for every XML part of an untrusted package.</summary>
public class BoundedXmlTests
{
    private static XmlReader R(string xml, int? depth = null, XmlElementBudget? budget = null, Encoding? enc = null, CancellationToken ct = default)
        => BoundedXml.Create(new MemoryStream((enc ?? new UTF8Encoding(false)).GetBytes(xml)), "part.xml", depth, budget, ct);

    private static void Drain(XmlReader r)
    {
        using (r) while (r.Read()) { }
    }

    [Fact]
    public void Dtds_are_refused()
    {
        string bomb = "<!DOCTYPE a [<!ENTITY x \"xxxx\"><!ENTITY y \"&x;&x;&x;\">]><a>&y;</a>";
        Assert.Throws<XmlException>(() => Drain(R(bomb)));
        Assert.Throws<XmlException>(() => Drain(R("<!DOCTYPE a SYSTEM \"http://example.invalid/a.dtd\"><a/>")));
    }

    [Fact]
    public void Depth_is_capped()
    {
        string deep = string.Concat(Enumerable.Repeat("<a>", 20)) + string.Concat(Enumerable.Repeat("</a>", 20));
        Drain(R(deep, depth: 19));
        var ex = Assert.Throws<PackageReadLimitException>(() => Drain(R(deep, depth: 18)));
        Assert.Equal(PackageReadLimit.XmlDepth, ex.Limit);
        Assert.Equal("part.xml", ex.EntryName);
    }

    [Fact]
    public void One_budget_counts_elements_across_parts()
    {
        var budget = new XmlElementBudget(5);
        Drain(R("<a><b/><c/></a>", budget: budget));
        Assert.Equal(3, budget.Count);
        var ex = Assert.Throws<PackageReadLimitException>(() => Drain(R("<a><b/><c/></a>", budget: budget)));
        Assert.Equal(PackageReadLimit.XmlElements, ex.Limit);
        Assert.Equal(5, ex.Allowed);
    }

    [Fact]
    public void Only_utf8_and_utf16_are_accepted()
    {
        Drain(R("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a/>"));
        Drain(R("<?xml version=\"1.0\" encoding=\"utf-16\"?><a/>", enc: new UnicodeEncoding(false, true)));
        Drain(R("<?xml version=\"1.0\" encoding=\"UTF-16\"?><a/>", enc: new UnicodeEncoding(true, false)));
        var ex = Assert.Throws<InvalidDataException>(() => R("<?xml version=\"1.0\" encoding=\"windows-1252\"?><a/>"));
        Assert.Contains("windows-1252", ex.Message);
    }

    [Fact]
    public void Whitespace_is_kept_and_cancellation_observed()
    {
        using (XmlReader r = R("<a>  two  spaces </a>"))
        {
            var doc = System.Xml.Linq.XDocument.Load(r, System.Xml.Linq.LoadOptions.PreserveWhitespace);
            Assert.Equal("  two  spaces ", doc.Root!.Value);
        }
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => Drain(R("<a/>", ct: cts.Token)));
    }
}

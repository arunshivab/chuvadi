using System.Text;
using System.Xml;
using System.Xml.Linq;
using static Chuvadi.Internal.Tests.Packaging.PackageTestZip;

namespace Chuvadi.Internal.Tests.Packaging;

/// <summary>
/// <see cref="BoundedXml"/>'s attribute limits (the Slides review's S4): the load's total
/// (<see cref="PackageReadLimits.Attributes"/>) and one start tag (<see cref="PackageReadLimits.MaxXmlAttributesPerElement"/>),
/// the second counted on the raw text before the runtime reader holds the tag.
/// </summary>
public class BoundedXmlAttributeTests
{
    private static XmlReader R(byte[] bytes, int? perElement = null, XmlAttributeBudget? total = null, bool trickle = false)
    {
        Stream s = new MemoryStream(bytes);
        if (trickle) s = new OneByteStream(s);
        return BoundedXml.Create(s, "part.xml", 256, null, total, perElement, default);
    }

    private static byte[] Utf8(string xml) => new UTF8Encoding(false).GetBytes(xml);

    private static void Drain(XmlReader r)
    {
        using (r) while (r.Read()) { }
    }

    private static string Tag(int attributes)
    {
        var sb = new StringBuilder("<e");
        for (int i = 0; i < attributes; i++) sb.Append(" a").Append(i).Append("=\"v\"");
        return sb.Append("/>").ToString();
    }

    [Fact]
    public void One_tag_at_the_cap_reads_and_one_more_is_refused()
    {
        Drain(R(Utf8("<r>" + Tag(10) + "</r>"), perElement: 10));
        var ex = Assert.Throws<PackageReadLimitException>(() => Drain(R(Utf8("<r>" + Tag(11) + "</r>"), perElement: 10)));
        Assert.Equal(PackageReadLimit.XmlAttributesPerElement, ex.Limit);
        Assert.Equal(11, ex.Actual);
        Assert.Equal(10, ex.Allowed);
        Assert.Equal("part.xml", ex.EntryName);
    }

    [Fact]
    public void The_cap_is_per_tag_not_per_part()
    {
        string xml = "<r>" + string.Concat(Enumerable.Repeat(Tag(3), 1000)) + "</r>";
        Drain(R(Utf8(xml), perElement: 3));
    }

    [Fact]
    public void Namespace_declarations_count_as_the_reader_counts_them()
    {
        string xml = "<r xmlns=\"urn:a\" xmlns:p=\"urn:p\" p:x=\"1\"/>";
        using (XmlReader plain = R(Utf8(xml)))
        {
            plain.Read();
            Assert.Equal(3, plain.AttributeCount);
        }
        Drain(R(Utf8(xml), perElement: 3));
        Assert.Throws<PackageReadLimitException>(() => Drain(R(Utf8(xml), perElement: 2)));
    }

    [Fact]
    public void Equals_signs_outside_start_tags_and_inside_values_are_not_counted()
    {
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + "<?pi a=b c=d e=f?>"
            + "<!-- x=1 y=2 z=3 - -> still a comment = = = -->"
            + "<r a=\"x=y>z\" b='p=\"q\"=r'>"
            + "text = = = &gt; > = "
            + "<![CDATA[ <e a=1 b=2 c=3> ]] ] > = ]]>"
            + "<s a=\"1\" b = '2'/>"
            + "</r >";
        Drain(R(Utf8(xml), perElement: 2));
        Assert.Throws<PackageReadLimitException>(() => Drain(R(Utf8(xml), perElement: 1)));
    }

    [Theory]
    [InlineData("utf-8-bom")]
    [InlineData("utf-16le-bom")]
    [InlineData("utf-16be-bom")]
    [InlineData("utf-16le-declared")]
    [InlineData("utf-16be-declared")]
    public void Every_accepted_encoding_is_counted_even_one_byte_at_a_time(string layout)
    {
        foreach (bool trickle in new[] { false, true })
        {
            Drain(R(Encode("<r>" + Tag(5) + "é" + Tag(5) + "</r>", layout), perElement: 5, trickle: trickle));
            var ex = Assert.Throws<PackageReadLimitException>(
                () => Drain(R(Encode("<r>é" + Tag(6) + "</r>", layout), perElement: 5, trickle: trickle)));
            Assert.Equal(PackageReadLimit.XmlAttributesPerElement, ex.Limit);
        }
    }

    private static byte[] Encode(string body, string layout)
    {
        switch (layout)
        {
            case "utf-8-bom": return new UTF8Encoding(true).GetPreamble().Concat(Utf8(body)).ToArray();
            case "utf-16le-bom": return new UnicodeEncoding(false, true).GetPreamble().Concat(new UnicodeEncoding(false, false).GetBytes(body)).ToArray();
            case "utf-16be-bom": return new UnicodeEncoding(true, true).GetPreamble().Concat(new UnicodeEncoding(true, false).GetBytes(body)).ToArray();
            case "utf-16le-declared": return new UnicodeEncoding(false, false).GetBytes("<?xml version=\"1.0\" encoding=\"UTF-16\"?>" + body);
            case "utf-16be-declared": return new UnicodeEncoding(true, false).GetBytes("<?xml version=\"1.0\" encoding=\"UTF-16\"?>" + body);
            default: throw new ArgumentException(layout);
        }
    }

    [Fact]
    public void Multi_byte_utf8_text_and_values_do_not_disturb_the_count()
    {
        string xml = "<r a=\"தமிழ் = '\" b=\"😀\">தமிழ் = <s c=\"é\"/></r>";
        Drain(R(Utf8(xml), perElement: 2, trickle: true));
        Assert.Throws<PackageReadLimitException>(() => Drain(R(Utf8(xml), perElement: 1, trickle: true)));
    }

    [Fact]
    public void Three_million_attributes_on_one_tag_are_refused_before_the_reader_holds_them()
    {
        var sb = new StringBuilder("<r><e");
        for (int i = 0; i < 3_000_000; i++) sb.Append(" a").Append(i).Append("=\"1\"");
        sb.Append("/></r>");
        byte[] bytes = Utf8(sb.ToString());   // about 36 MiB
        sb.Clear();

        long before = GC.GetAllocatedBytesForCurrentThread();
        var ex = Assert.Throws<PackageReadLimitException>(() => Drain(R(bytes, perElement: 10_000)));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(PackageReadLimit.XmlAttributesPerElement, ex.Limit);
        // Without the cap this tag costs about 1 GB before any reader-level count sees it. With it, the reader holds at
        // most 10,001 attributes.
        Assert.True(allocated < 64L * 1024 * 1024, $"allocated {allocated:N0} bytes");
    }

    [Fact]
    public void The_total_is_shared_by_every_part_of_one_load()
    {
        var total = new XmlAttributeBudget(5);
        Drain(R(Utf8("<r a=\"1\"><s b=\"2\" c=\"3\"/></r>"), total: total));
        Assert.Equal(3, total.Count);
        Drain(R(Utf8("<r a=\"1\" b=\"2\"/>"), total: total));
        Assert.Equal(5, total.Count);
        var ex = Assert.Throws<PackageReadLimitException>(() => Drain(R(Utf8("<r a=\"1\"/>"), total: total)));
        Assert.Equal(PackageReadLimit.XmlAttributes, ex.Limit);
        Assert.Equal(6, ex.Actual);
        Assert.Equal(5, ex.Allowed);
    }

    [Fact]
    public void Null_limits_count_nothing_and_the_old_overload_is_unchanged()
    {
        byte[] wide = Utf8("<r>" + Tag(50_000) + "</r>");
        Drain(R(wide));
        Drain(R(wide, total: new XmlAttributeBudget(null)));
        using XmlReader old = BoundedXml.Create(new MemoryStream(wide), "part.xml", 256, new XmlElementBudget(null), default);
        XDocument d = XDocument.Load(old);
        Assert.Equal(50_000, d.Root!.Element("e")!.Attributes().Count());
    }

    [Fact]
    public void A_negative_cap_is_a_caller_error()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => BoundedXml.Create(new MemoryStream(Utf8("<r/>")), "p", null, null, null, -1, default));
    }

    [Fact]
    public void A_one_byte_layout_that_declares_utf16_is_still_refused_by_the_reader()
    {
        // The scan reads these bytes as UTF-8; the runtime reader must not read them any other way.
        byte[] b = Utf8("<?xml version=\"1.0\" encoding=\"UTF-16\"?><r a=\"1\"/>");
        Assert.Throws<XmlException>(() => Drain(R(b, perElement: 5)));
    }

    [Fact]
    public void The_hardened_package_applies_both_limits_to_its_manifests()
    {
        var entries = Basic();
        string wideTypes = ContentTypes.Replace("<Types ", "<Types " + string.Concat(Enumerable.Range(0, 20).Select(i => $"x{i}=\"1\" ")));
        entries[0] = ("[Content_Types].xml", wideTypes);
        byte[] zip = Build(entries.ToArray());

        PackageReadLimits Limits(int? perElement, long? total) => new()
        {
            MaxManifestBytes = 1 << 20, MaxXmlDepth = 64, Elements = new XmlElementBudget(100_000),
            MaxXmlAttributesPerElement = perElement, Attributes = total is null ? null : new XmlAttributeBudget(total),
        };

        using (OoxmlPackage.Open(new MemoryStream(zip), Limits(null, null), default)) { }
        var one = Assert.Throws<PackageReadLimitException>(() => OoxmlPackage.Open(new MemoryStream(zip), Limits(10, null), default).Dispose());
        Assert.Equal(PackageReadLimit.XmlAttributesPerElement, one.Limit);
        Assert.Equal("[Content_Types].xml", one.EntryName);
        var all = Assert.Throws<PackageReadLimitException>(() => OoxmlPackage.Open(new MemoryStream(zip), Limits(null, 10), default).Dispose());
        Assert.Equal(PackageReadLimit.XmlAttributes, all.Limit);
    }

    /// <summary>Returns at most one byte per read, so every tag and every UTF-16 code unit is split across reads.</summary>
    private sealed class OneByteStream : Stream
    {
        private readonly Stream _inner;
        public OneByteStream(Stream inner) => _inner = inner;
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, Math.Min(count, 1));
        public override int Read(Span<byte> buffer) => _inner.Read(buffer[..Math.Min(buffer.Length, 1)]);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

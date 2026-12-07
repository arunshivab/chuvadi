using System.IO.Compression;
using System.Text;
using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

/// <summary>One named test per attack. Every hostile file must end in a contract exception (or a warning), never a
/// crash, a hang or an unbounded allocation.</summary>
public class HostileInputTests
{
    private static byte[] Zip(params (string Name, byte[] Data, CompressionLevel Level)[] entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, data, level) in entries)
            {
                using Stream s = zip.CreateEntry(name, level).Open();
                s.Write(data);
            }
        }
        return ms.ToArray();
    }

    private static Presentation Open(byte[] b, SlidesReadOptions? o = null) => Presentation.Load(new MemoryStream(b), o);

    [Fact]
    public void Not_a_presentation()
    {
        var ex = Assert.Throws<SlidesFormatException>(() => Open(Encoding.ASCII.GetBytes("hello world, not a file")));
        Assert.Contains("not a presentation", ex.Message);
    }

    [Fact]
    public void Empty_input()
        => Assert.Throws<SlidesFormatException>(() => Open(Array.Empty<byte>()));

    [Fact]
    public void Word_document_is_named()
    {
        byte[] b = Zip(("word/document.xml", Encoding.UTF8.GetBytes("<x/>"), CompressionLevel.Optimal));
        var ex = Assert.Throws<SlidesUnsupportedException>(() => Open(b));
        Assert.Contains(".docx", ex.Message);
    }

    [Fact]
    public void Odf_text_is_named()
    {
        byte[] b = Zip(("mimetype", Encoding.ASCII.GetBytes("application/vnd.oasis.opendocument.text"), CompressionLevel.NoCompression));
        var ex = Assert.Throws<SlidesUnsupportedException>(() => Open(b));
        Assert.Contains(".odt", ex.Message);
    }

    [Fact]
    public void Input_over_limit()
    {
        byte[] deck = new DeckBuilder().Slide("").Build();
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => Open(deck, new SlidesReadOptions { MaxInputBytes = 100 }));
        Assert.Equal(SlidesLimit.InputBytes, ex.Limit);
        Assert.Contains("ForTrustedInput", ex.Message);
    }

    [Fact]
    public void Non_seekable_input_over_limit()
    {
        byte[] deck = new DeckBuilder().Slide("").Build();
        var ex = Assert.Throws<SlidesSecurityLimitException>(() =>
            Presentation.Load(new NonSeekable(deck), new SlidesReadOptions { MaxInputBytes = 1000 }));
        Assert.Equal(SlidesLimit.InputBytes, ex.Limit);
    }

    [Fact]
    public void Decompression_bomb_ratio()
    {
        byte[] zeros = new byte[8 << 20];
        byte[] b = Zip(("ppt/presentation.xml", zeros, CompressionLevel.SmallestSize));
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => Open(b));
        Assert.Equal(SlidesLimit.CompressionRatio, ex.Limit);
    }

    [Fact]
    public void Too_many_entries_refused_before_listing()
    {
        var entries = new List<(string, byte[], CompressionLevel)>();
        for (int i = 0; i < 60; i++) entries.Add(($"ppt/x{i}.xml", Array.Empty<byte>(), CompressionLevel.NoCompression));
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => Open(Zip(entries.ToArray()), new SlidesReadOptions { MaxEntries = 50 }));
        Assert.Equal(SlidesLimit.Entries, ex.Limit);
    }

    [Fact]
    public void Total_uncompressed_over_limit()
    {
        byte[] deck = new DeckBuilder().Slide("").Build();
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => Open(deck, new SlidesReadOptions { MaxTotalUncompressedBytes = 2000 }));
        Assert.Equal(SlidesLimit.TotalUncompressedBytes, ex.Limit);
    }

    [Fact]
    public void Dtd_is_refused()
    {
        string slide = "<?xml version=\"1.0\"?><!DOCTYPE lol [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;\">]>"
            + $"<p:sld {Ns}><p:cSld><p:spTree/></p:cSld></p:sld>";
        using Presentation p = new DeckBuilder().RawSlide(slide).Load();
        // The slide's part is refused, so the slide is kept, empty, with a warning.
        Assert.Single(p.Slides);
        Assert.Empty(p.Slides[0].Shapes);
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.DamagedSlide);
    }

    [Fact]
    public void Deep_xml_is_refused()
    {
        string deep = string.Concat(Enumerable.Repeat("<a:x>", 300)) + string.Concat(Enumerable.Repeat("</a:x>", 300));
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => new DeckBuilder().Slide(deep).Load());
        Assert.Equal(SlidesLimit.XmlDepth, ex.Limit);
    }

    [Fact]
    public void Element_flood_is_refused()
    {
        string many = string.Concat(Enumerable.Repeat("<a:x/>", 5000));
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => new DeckBuilder().Slide(many).Load(new SlidesReadOptions { MaxElements = 3000 }));
        Assert.Equal(SlidesLimit.Elements, ex.Limit);
    }

    [Fact]
    public void Deeply_nested_groups_are_refused()
    {
        string open = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"9\" name=\"g\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>";
        string tree = string.Concat(Enumerable.Repeat(open, 40)) + string.Concat(Enumerable.Repeat("</p:grpSp>", 40));
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => new DeckBuilder().Slide(tree).Load());
        Assert.Equal(SlidesLimit.GroupDepth, ex.Limit);
    }

    [Fact]
    public void Too_many_shapes_on_a_slide()
    {
        string shapes = string.Concat(Enumerable.Range(2, 30).Select(i => TextBox(i, Para("x"))));
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => new DeckBuilder().Slide(shapes).Load(new SlidesReadOptions { MaxShapesPerSlide = 20 }));
        Assert.Equal(SlidesLimit.ShapesPerSlide, ex.Limit);
    }

    [Fact]
    public void Too_many_slides()
    {
        var b = new DeckBuilder();
        for (int i = 0; i < 6; i++) b.Slide("");
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => b.Load(new SlidesReadOptions { MaxSlides = 5 }));
        Assert.Equal(SlidesLimit.Slides, ex.Limit);
    }

    [Fact]
    public void Text_flood_is_refused()
    {
        string text = new string('x', 5000);
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => new DeckBuilder().Slide(TextBox(2, Para(text))).Load(new SlidesReadOptions { MaxTextChars = 1000 }));
        Assert.Equal(SlidesLimit.TextChars, ex.Limit);
    }

    [Fact]
    public void Huge_table_span_is_clamped_and_cells_capped()
    {
        string tbl = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"T\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"1000\" cy=\"1000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">"
            + "<a:tbl><a:tblGrid><a:gridCol w=\"500\"/><a:gridCol w=\"500\"/></a:tblGrid><a:tr h=\"100\"><a:tc gridSpan=\"1000000000\" rowSpan=\"2147483647\"><a:txBody><a:bodyPr/><a:p><a:r><a:t>A</a:t></a:r></a:p></a:txBody></a:tc>"
            + "<a:tc hMerge=\"1\"><a:txBody><a:bodyPr/><a:p/></a:txBody></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        using Presentation p = new DeckBuilder().Slide(tbl).Load();
        SlideTable t = ((TableShape)p.Slides[0].Shapes[0]).Table;
        Assert.Equal(2, t.Rows[0].Cells[0].ColumnSpan);
        Assert.Equal(1, t.Rows[0].Cells[0].RowSpan);
        Assert.True(t.Rows[0].Cells[1].IsCovered);

        string many = "<a:tr h=\"1\">" + string.Concat(Enumerable.Repeat("<a:tc><a:txBody><a:bodyPr/><a:p/></a:txBody></a:tc>", 2)) + "</a:tr>";
        string big = tbl.Replace("</a:tr></a:tbl>", "</a:tr>" + string.Concat(Enumerable.Repeat(many, 20)) + "</a:tbl>");
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => new DeckBuilder().Slide(big).Load(new SlidesReadOptions { MaxTableCells = 20 }));
        Assert.Equal(SlidesLimit.TableCells, ex.Limit);
    }

    [Fact]
    public void Relationship_outside_the_package_resolves_to_nothing()
    {
        string pic = "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"P\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rIdX\"/><a:stretch/></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"10\" cy=\"10\"/></a:xfrm></p:spPr></p:pic>";
        using Presentation p = new DeckBuilder().Slide(pic, rels: ("rIdX", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", "../../../../etc/passwd", false)).Load();
        var ps = Assert.IsType<PictureShape>(p.Slides[0].Shapes[0]);
        Assert.Null(ps.Image);
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart);
    }

    [Fact]
    public void Formula_storm_is_capped()
    {
        var gd = new StringBuilder("<a:gdLst>");
        gd.Append("<a:gd name=\"g0\" fmla=\"val 1\"/>");
        for (int i = 1; i < 200; i++) gd.Append($"<a:gd name=\"g{i}\" fmla=\"+- g{i - 1} 1 0\"/>");
        gd.Append("</a:gdLst>");
        string geom = $"<a:custGeom><a:avLst/>{gd}<a:pathLst><a:path w=\"10\" h=\"10\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"g199\" y=\"0\"/></a:lnTo></a:path></a:pathLst></a:custGeom>";
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => new DeckBuilder().Slide(TextBox(2, Para("x"), geom: geom)).Load(new SlidesReadOptions { MaxFormulaSteps = 100 }));
        Assert.Equal(SlidesLimit.FormulaSteps, ex.Limit);
    }

    [Fact]
    public void Broken_formula_falls_back_to_box()
    {
        string geom = "<a:custGeom><a:avLst/><a:gdLst><a:gd name=\"a\" fmla=\"*/ undefinedName 1 0\"/></a:gdLst><a:pathLst><a:path><a:moveTo><a:pt x=\"a\" y=\"0\"/></a:moveTo></a:path></a:pathLst></a:custGeom>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, Para("x"), geom: geom)).Load();
        var s = (AutoShape)p.Slides[0].Shapes[0];
        Assert.Single(s.Geometry.Paths);
        Assert.Equal(5, s.Geometry.Paths[0].Commands.Count);
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.GeometryFallback);
    }

    [Fact]
    public void Division_by_zero_and_huge_values_stay_finite()
    {
        string geom = "<a:custGeom><a:avLst/><a:gdLst><a:gd name=\"a\" fmla=\"*/ w 99999999999 0\"/><a:gd name=\"b\" fmla=\"tan 999999999999 5400000\"/></a:gdLst>"
            + "<a:pathLst><a:path><a:moveTo><a:pt x=\"a\" y=\"b\"/></a:moveTo><a:lnTo><a:pt x=\"r\" y=\"b\"/></a:lnTo></a:path></a:pathLst></a:custGeom>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, Para("x"), geom: geom)).Load();
        foreach (PathCommand c in ((AutoShape)p.Slides[0].Shapes[0]).Geometry.Paths[0].Commands)
        {
            Assert.True(double.IsFinite(c.X1));
            Assert.True(double.IsFinite(c.Y1));
        }
    }

    [Fact]
    public void Missing_presentation_part()
    {
        byte[] b = Zip(("[Content_Types].xml", Encoding.UTF8.GetBytes("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>"), CompressionLevel.Optimal),
            ("ppt/slides/slide1.xml", Encoding.UTF8.GetBytes("<x/>"), CompressionLevel.Optimal));
        Assert.Throws<SlidesFormatException>(() => Open(b));
    }

    [Fact]
    public void Wrong_xml_encoding_is_refused()
    {
        string slide = $"<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?><p:sld {Ns}><p:cSld><p:spTree/></p:cSld></p:sld>";
        using Presentation p = new DeckBuilder().RawSlide(slide).Load();
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.DamagedSlide && w.Message.Contains("ISO-8859-1"));
    }

    [Fact]
    public void Case_duplicate_entries_are_refused()
    {
        byte[] b = Zip(("ppt/presentation.xml", Encoding.UTF8.GetBytes("<x/>"), CompressionLevel.Optimal),
            ("PPT/Presentation.xml", Encoding.UTF8.GetBytes("<y/>"), CompressionLevel.Optimal));
        var ex = Assert.Throws<SlidesFormatException>(() => Open(b));
        Assert.Contains("letter case", ex.Message);
    }

    [Fact]
    public void Truncated_files_never_escape_the_contract()
    {
        byte[] deck = new DeckBuilder().Slide(TextBox(2, Para("Hello"))).Build();
        for (int len = 0; len < deck.Length; len += 97)
        {
            try
            {
                using Presentation p = Open(deck[..len]);
            }
            catch (SlidesFormatException)
            {
            }
        }
    }

    [Fact]
    public void Cancellation_is_observed()
    {
        byte[] deck = new DeckBuilder().Slide(TextBox(2, Para("Hello"))).Build();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Presentation.Load(new MemoryStream(deck), null, cts.Token));
    }

    [Fact]
    public void Options_are_not_changed_by_a_load()
    {
        var o = new SlidesReadOptions();
        long before = o.MaxInputBytes!.Value;
        using (new DeckBuilder().Slide("").Load(o)) { }
        Assert.Equal(before, o.MaxInputBytes);
    }

    [Fact]
    public void Trusted_preset_raises_limits()
    {
        SlidesReadOptions t = SlidesReadOptions.ForTrustedInput();
        Assert.Equal(1L << 30, t.MaxInputBytes);
        Assert.Equal(1000, t.MaxCompressionRatio);
        Assert.Equal(500_000, t.MaxSpinCount);
        Assert.NotSame(t, SlidesReadOptions.ForTrustedInput());
    }

    private sealed class NonSeekable : Stream
    {
        private readonly MemoryStream _ms;
        public NonSeekable(byte[] b) => _ms = new MemoryStream(b);
        public override int Read(byte[] buffer, int offset, int count) => _ms.Read(buffer, offset, count);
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

/// <summary>Regression cases found by the fuzzer (FuzzTests), kept as named tests.</summary>
public class FuzzRegressionTests
{
    [Fact]
    public void Huge_arc_sweep_is_bounded()
    {
        // Fuzz case 5EED01-44088: swAng = 10^20 looped in the sweep normalisation.
        string geom = "<a:custGeom><a:avLst/><a:gdLst/><a:pathLst><a:path w=\"100\" h=\"100\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo>"
            + "<a:arcTo wR=\"50\" hR=\"50\" stAng=\"10800000\" swAng=\"99999999999999999999\"/></a:path></a:pathLst></a:custGeom>";
        var sw = System.Diagnostics.Stopwatch.StartNew();
        using Presentation p = new DeckBuilder().Slide(DeckBuilder.TextBox(2, DeckBuilder.Para("x"), geom: geom)).Load();
        Assert.True(sw.Elapsed.TotalSeconds < 5);
        Assert.InRange(((AutoShape)p.Slides[0].Shapes[0]).Geometry.Paths[0].Commands.Count, 2, 6);
    }

    [Fact]
    public void Column_repeat_overflow_is_refused()
    {
        // Fuzz case 5EED02-188694: the sum of column repeats overflowed an int and the check passed.
        string table = "<draw:frame svg:width=\"6cm\" svg:height=\"2cm\"><table:table><table:table-column table:number-columns-repeated=\"2\"/>"
            + "<table:table-column table:number-columns-repeated=\"2147483647\"/><table:table-row><table:table-cell/></table:table-row></table:table></draw:frame>";
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => new OdpBuilder().Page(table).Load(SlidesReadOptions.ForTrustedInput()));
        Assert.Equal(SlidesLimit.TableCells, ex.Limit);
    }
}

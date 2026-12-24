using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Chuvadi.Slides.Internal;
using Chuvadi.Slides.Internal.Geometry;
using Chuvadi.Slides.PresetGen;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// The preset table: the generator's encoder (compiled in from tools/Chuvadi.Slides.PresetGen) and the library's
/// decoder must give exactly what the custom-geometry reader gives for the same outline, and every preset in the table
/// must build at any size. The definitions below are invented for the tests, in the file's documented form.
/// </summary>
public class PresetTests
{
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    // Two invented presets in the form of presetShapeDefinitions.xml: one child of the root per preset, holding the
    // a:custGeom children. They use every kind of record: adjust values, guides, handles and connection sites (which
    // are skipped), a text rectangle, two paths with every step kind, fill modes and stroke off.
    private const string Sample = $"""
        <presetShapeDefinitions>
          <demoWedge>
            <avLst xmlns="{A}">
              <gd name="adj1" fmla="val 25000" />
              <gd name="adj2" fmla="val   50000" />
            </avLst>
            <gdLst xmlns="{A}">
              <gd name="dx" fmla="*/ w adj1 100000" />
              <gd name="x1" fmla="+- r 0 dx" />
              <gd name="yc" fmla="*/ h adj2 100000" />
              <gd name="half" fmla="?: adj1 hc l" />
            </gdLst>
            <ahLst xmlns="{A}">
              <ahXY gdRefX="adj1" minX="0" maxX="50000"><pos x="dx" y="t" /></ahXY>
            </ahLst>
            <cxnLst xmlns="{A}">
              <cxn ang="0"><pos x="r" y="vc" /></cxn>
            </cxnLst>
            <rect l="dx" t="t" r="x1" b="b" xmlns="{A}" />
            <pathLst xmlns="{A}">
              <path extrusionOk="false">
                <moveTo><pt x="l" y="t" /></moveTo>
                <lnTo><pt x="x1" y="t" /></lnTo>
                <arcTo wR="dx" hR="yc" stAng="cd4" swAng="5400000" />
                <quadBezTo><pt x="r" y="b" /><pt x="hc" y="b" /></quadBezTo>
                <cubicBezTo><pt x="l" y="b" /><pt x="l" y="yc" /><pt x="half" y="t" /></cubicBezTo>
                <close />
              </path>
              <path w="100" h="200" fill="darkenLess" stroke="false">
                <moveTo><pt x="0" y="0" /></moveTo>
                <lnTo><pt x="100" y="200" /></lnTo>
              </path>
            </pathLst>
          </demoWedge>
          <demoTab>
            <pathLst xmlns="{A}">
              <path fill="none">
                <moveTo><pt x="l" y="b" /></moveTo>
                <lnTo><pt x="hc" y="t" /></lnTo>
                <lnTo><pt x="r" y="b" /></lnTo>
              </path>
            </pathLst>
          </demoTab>
        </presetShapeDefinitions>
        """;

    private static XElement Preset(string name) => XDocument.Parse(Sample).Root!.Elements().Single(e => e.Name.LocalName == name);

    private static ReadContext Ctx() => new(new SlidesReadOptions(), CancellationToken.None, SlidesFormat.Pptx);

    [Theory]
    [InlineData("demoWedge")]
    [InlineData("demoTab")]
    public void Encoding_then_decoding_gives_what_the_custom_geometry_reader_gives(string name)
    {
        XElement preset = Preset(name);
        GeometryDefinition viaTable = PresetCodec.Decode(PresetEncoder.EncodeOne(preset));
        GeometryDefinition viaCustom = GeometryBuilder.ReadCustom(new XElement(XName.Get("custGeom", A), preset.Elements()));
        Assert.Equal(Describe(viaCustom), Describe(viaTable));
        if (name == "demoWedge")
        {
            string d = Describe(viaTable);
            Assert.Contains("A[adj1=val 25000;adj2=val 50000]", d);
            Assert.Contains("R[dx,t,x1,b]", d);
            Assert.Contains("ArcTo:dx,yc,cd4,5400000", d);
            Assert.Contains("CubicTo:l,b,l,yc,half,t", d);
            Assert.Contains("P(100,200,DarkenLess,False) MoveTo:0,0 LineTo:100,200", d);
        }
    }

    [Fact]
    public void The_encoder_keeps_the_file_order_and_skips_handles_and_connection_sites()
    {
        var presets = PresetEncoder.Encode(new MemoryStream(Encoding.UTF8.GetBytes(Sample)));
        Assert.Equal(new[] { "demoWedge", "demoTab" }, presets.Select(p => p.Key));
        string wedge = presets[0].Value;
        Assert.StartsWith("a adj1 val 25000\na adj2 val 50000\ng dx */ w adj1 100000\n", wedge);
        Assert.Contains("r dx t x1 b\n", wedge);
        Assert.Contains("p 0 0 norm 1\n", wedge);
        Assert.Contains("p 100 200 darkenLess 0\n", wedge);
        Assert.Contains("t dx yc cd4 5400000\n", wedge);
        Assert.DoesNotContain("pos", wedge);
        Assert.Equal("p 0 0 none 1\nm l b\nl hc t\nl r b\n", presets[1].Value);
    }

    [Theory]
    [InlineData("<r><x><avLst><gd name='a' fmla='val 1'/></avLst><spin/></x></r>", "Unknown element 'spin'")]
    [InlineData("<r><x><gdLst><gd name='a' fmla='val 1'/></gdLst></x><x><gdLst><gd name='a' fmla='val 2'/></gdLst></x></r>", "defined twice, differently")]
    [InlineData("<r><x><pathLst><path><moveTo/></path></pathLst></x></r>", "has 0 points")]
    [InlineData("<r><x><pathLst><path fill='sparkle'/></pathLst></x></r>", "Unknown path fill")]
    [InlineData("<r><x><pathLst><path w='-5'/></pathLst></x></r>", "not a non-negative integer")]
    [InlineData("<r><x><gdLst><gd name='a&quot;b' fmla='val 1'/></gdLst></x></r>", "has the character")]
    [InlineData("<r><x><pathLst><path><arcTo wR='1' hR='1' stAng='0'/></path></pathLst></x></r>", "has no 'swAng'")]
    public void The_encoder_stops_on_anything_it_does_not_know(string xml, string message)
    {
        var ex = Assert.Throws<InvalidDataException>(() => PresetEncoder.Encode(new MemoryStream(Encoding.UTF8.GetBytes(xml))));
        Assert.Contains(message, ex.Message);
    }

    [Fact]
    public void A_preset_repeated_with_the_same_definition_is_kept_once()
    {
        const string xml = "<r><x><gdLst><gd name='a' fmla='val 1'/></gdLst></x><y/><x>\n<gdLst><gd name='a' fmla='val  1'/></gdLst></x></r>";
        var presets = PresetEncoder.Encode(new MemoryStream(Encoding.UTF8.GetBytes(xml)));
        Assert.Equal(new[] { "x", "y" }, presets.Select(p => p.Key));
    }

    [Fact]
    public void The_encoder_refuses_a_DTD()
    {
        const string xml = "<!DOCTYPE r [<!ENTITY e 'x'>]><r><x/></r>";
        Assert.ThrowsAny<System.Xml.XmlException>(() => PresetEncoder.Encode(new MemoryStream(Encoding.UTF8.GetBytes(xml))));
    }

    [Theory]
    [InlineData("m l t")]               // a step before any path
    [InlineData("p 0 0 norm 2")]        // stroke must be 1 or 0
    [InlineData("p 0 0 norm")]          // too few path fields
    [InlineData("p 0 0 norm 1\nl x")]   // too few points
    [InlineData("p 0 0 norm 1\nz z")]   // close takes no fields
    [InlineData("p 0 0 norm 1\nk 1 2")] // unknown record
    [InlineData("g onlyname")]          // a guide without a formula
    [InlineData("r l t r")]             // a text rectangle needs four fields
    public void The_decoder_refuses_a_malformed_record(string data)
    {
        Assert.Throws<FormatException>(() => PresetCodec.Decode(data));
    }

    [Fact]
    public void Every_preset_in_the_table_builds_at_any_size_with_its_defaults()
    {
        Assert.True(PresetShapes.Count >= 1);
        foreach (string name in PresetShapes.Names)
        {
            GeometryDefinition def = PresetShapes.Get(name)!;
            foreach ((long w, long h) in new[] { (0L, 0L), (1L, 1L), (914_400L, 457_200L), (457_200L, 914_400L), (51_206_400L, 51_206_400L) })
            {
                var (paths, text) = GeometryEvaluator.Evaluate(def, w, h, Array.Empty<GuideDef>(), Ctx(), null);
                Assert.NotEmpty(paths);
                foreach (PathCommand c in paths.SelectMany(p => p.Commands))
                    Assert.True(double.IsFinite(c.X1) && double.IsFinite(c.Y1) && double.IsFinite(c.X2) && double.IsFinite(c.Y2)
                        && double.IsFinite(c.X3) && double.IsFinite(c.Y3), name);
                Assert.True(text.Width >= 0 && text.Height >= 0, name);
            }
        }
    }

    private static readonly string Data = Path.Combine(AppContext.BaseDirectory, "PresetData");

    [Fact]
    public void The_committed_table_is_exactly_what_the_pinned_file_generates()
    {
        byte[] input = File.ReadAllBytes(Path.Combine(Data, "presetShapeDefinitions.xml"));
        string sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)).ToLowerInvariant();
        Assert.Equal("2f7c868d857c1e3c4b5a6068759fe0e07d77ad58377a6618d1b02ba3507b6939", sha);   // data/SOURCE.md
        Assert.Equal(PresetShapes.SourceSha256, sha);
        // The generated file is ordinary source, so git may change its line endings on checkout; its content may not.
        string committed = File.ReadAllText(Path.Combine(Data, "PresetShapes.g.cs.txt")).ReplaceLineEndings("\n");
        Assert.Equal(PresetFile.Generate(input), committed);
    }

    [Fact]
    public void The_table_has_every_preset_of_the_standard()
    {
        Assert.Equal(186, PresetShapes.GeneratedCount);
        // The generated "rect" replaces the fallback one; 1.2.0 r3 adds the derived upArrow (R3SlidesTests).
        Assert.Equal(187, PresetShapes.Count);
        foreach (string name in new[] { "rect", "roundRect", "ellipse", "triangle", "rightArrow", "cloud", "gear9", "upDownArrow", "chartPlus", "plaqueTabs" })
            Assert.NotNull(PresetShapes.Get(name));
    }

    [Fact]
    public void A_preset_shape_draws_its_own_outline_not_its_bounding_box()
    {
        using Presentation p = new DeckBuilder().Slide(DeckBuilder.TextBox(2, DeckBuilder.Para("x"),
            geom: "<a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom>")).Load();
        var shape = (AutoShape)p.Slides[0].Shapes[0];
        Assert.Equal("ellipse", shape.Geometry!.PresetName);
        Assert.Contains(shape.Geometry.Paths[0].Commands, c => c.Kind == PathCommandKind.CubicTo);
        Assert.DoesNotContain(p.Warnings, w => w.Code == SlidesWarningCode.GeometryFallback);
    }

    [Fact]
    public void Every_preset_survives_hostile_adjust_values_and_sizes()
    {
        // Adjust values come from the file. Whatever they are, a preset builds (or falls back with a warning): nothing
        // escapes, and every coordinate is finite.
        long[] values = { long.MinValue, -1_000_000_000_000, -1, 0, 1, 50_000, 100_000, 1_000_000_000_000, long.MaxValue };
        (long, long)[] sizes = { (0, 0), (1, 51_206_400), (51_206_400, 1), (51_206_400, 51_206_400) };
        foreach (string name in PresetShapes.Names)
        {
            GeometryDefinition def = PresetShapes.Get(name)!;
            foreach (long v in values)
                foreach ((long w, long h) in sizes)
                {
                    var adjust = def.Adjust.Select(a => new GuideDef(a.Name, "val " + v.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToList();
                    ShapeGeometry g = GeometryBuilder.FromPreset(name, adjust, w, h, Ctx(), "test", null);
                    foreach (PathCommand c in g.Paths.SelectMany(p => p.Commands))
                        Assert.True(double.IsFinite(c.X1) && double.IsFinite(c.Y1) && double.IsFinite(c.X2) && double.IsFinite(c.Y2)
                            && double.IsFinite(c.X3) && double.IsFinite(c.Y3), name + " " + v);
                }
        }
    }

    [Fact]
    public void A_preset_is_decoded_once_and_cached()
    {
        Assert.Same(PresetShapes.Get("rect"), PresetShapes.Get("rect"));
        Assert.Null(PresetShapes.Get("noSuchPreset"));
    }

    private static string Describe(GeometryDefinition d)
    {
        static string G(IEnumerable<GuideDef> g) => string.Join(";", g.Select(x => x.Name + "=" + string.Join(' ', x.Formula.Split(' ', StringSplitOptions.RemoveEmptyEntries))));
        var sb = new StringBuilder();
        sb.Append("A[").Append(G(d.Adjust)).Append("] G[").Append(G(d.Guides)).Append("] R[")
          .Append(d.TextRect is null ? "-" : string.Join(',', d.TextRect)).Append(']');
        foreach (PathDef p in d.Paths)
        {
            sb.Append(" P(").Append(p.Width).Append(',').Append(p.Height).Append(',').Append(p.Fill).Append(',').Append(p.Stroke).Append(')');
            foreach (PathStep s in p.Steps) sb.Append(' ').Append(s.Kind).Append(':').Append(string.Join(',', s.Args));
        }
        return sb.ToString();
    }
}

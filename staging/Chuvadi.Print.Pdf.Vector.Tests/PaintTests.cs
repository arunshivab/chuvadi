using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Pdf.Vector.Tests;

/// <summary>Stage 4: shadings (V-14, C-6), tiling patterns (V-15, C-3), transparency groups and soft masks (V-16).</summary>
public class PaintTests
{
    private const string RedToBlue = "<< /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >>";

    private static string Axial(string coords, string extend = "true true", string cs = "/DeviceRGB", string function = RedToBlue)
        => "<< /ShadingType 2 /ColorSpace " + cs + " /Coords [" + coords + "] /Function " + function + " /Extend [" + extend + "] >>";

    private static string Radial(string coords, string extend = "true true")
        => "<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [" + coords + "] /Function " + RedToBlue + " /Extend [" + extend + "] >>";

    private static byte[] Sh(string shading, string content = "q 10 10 140 100 re W n /Sh1 sh Q\n", string extraResources = "")
        => TestPdf.OnePage(160, 120, content, (p, r) => r.Append("/Shading << /Sh1 " + shading + " >> " + extraResources));

    // ------------------------------------------------------------------ shadings

    [Theory]
    [InlineData("20 0 140 0")]
    [InlineData("20 20 140 100")]
    [InlineData("80 110 80 10")]
    public void Axial_shadings_match(string coords)
    {
        (VectorPage page, PdfVectorPageReport report) = Harness.ConvertWithReport(Sh(Axial(coords)));
        Assert.IsType<VectorLinearGradientBrush>(Harness.All(page).OfType<VectorPath>().Single().Fill);
        Assert.Contains(PageConverter.StopsNote, report.Approximations);
        Harness.AssertSameAsRaster(Sh(Axial(coords)), maxPixels: 40);
    }

    [Fact]
    public void A_gray_axial_shading_matches()
        => Harness.AssertSameAsRaster(Sh(Axial("20 0 140 0", cs: "/DeviceGray", function: "<< /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1 >>")), maxPixels: 40);

    [Theory]
    [InlineData("false false")]
    [InlineData("true false")]
    [InlineData("false true")]
    public void Axial_ends_that_do_not_extend_are_clipped(string extend)
    {
        VectorPage page = Harness.AssertSameAsRaster(Sh(Axial("50 0 110 0", extend)), maxPixels: 40);
        VectorPath path = Harness.All(page).OfType<VectorPath>().Single();
        Assert.NotNull(path.Clip);
        Assert.True(XpsWriter.CanWrite(page, out string? why), why);
    }

    [Theory]
    [InlineData("80 60 0 80 60 50")]
    [InlineData("70 50 0 80 60 50")]
    [InlineData("80 60 0 80 60 8")]
    public void Radial_shadings_match(string coords)
    {
        VectorPage page = Harness.AssertSameAsRaster(Sh(Radial(coords)), maxPixels: 40);
        var brush = Assert.IsType<VectorRadialGradientBrush>(Harness.All(page).OfType<VectorPath>().Single().Fill);
        double[] c = coords.Split(' ').Select(double.Parse).ToArray();
        Assert.Equal(new VectorPoint(c[0], c[1]), brush.StartCenter);
        Assert.Equal(new VectorPoint(c[3], c[4]), brush.EndCenter);
        Assert.Equal(c[5], brush.EndRadius, 9);
    }

    [Fact]
    public void A_radial_shading_under_a_skew_keeps_its_ellipse()
    {
        VectorPage page = Harness.AssertSameAsRaster(Sh(Radial("40 40 0 40 40 30"), "q 10 10 140 100 re W n 2 0 0.6 1 0 10 cm /Sh1 sh Q\n"), maxPixels: 40);
        var brush = (VectorRadialGradientBrush)Harness.All(page).OfType<VectorPath>().Single().Fill!;
        Assert.False(brush.Transform.IsIdentity);
    }

    [Fact]
    public void A_radial_end_that_does_not_extend_is_clipped_to_the_circle()
    {
        VectorPage page = Harness.AssertSameAsRaster(Sh(Radial("80 60 0 80 60 40", "true false")), maxPixels: 40);
        Assert.NotNull(Harness.All(page).OfType<VectorPath>().Single().Clip);
    }

    [Theory]
    [InlineData("true true")]
    [InlineData("false true")]
    [InlineData("false false")]
    [InlineData("true false")]
    public void Concentric_circles_with_a_start_radius_match(string extend)
        => Harness.AssertSameAsRaster(Sh(Radial("80 60 15 80 60 45", extend)), maxPixels: 40);

    [Fact]
    public void A_radial_whose_start_circle_is_not_a_point_and_not_concentric_goes_to_raster()
        => Assert.Equal("page 1: a radial shading whose start circle is not a point.", Harness.Refusal(Sh(Radial("70 60 10 80 60 45"))));

    [Fact]
    public void A_function_based_shading_goes_to_raster()
    {
        string type1 = "<< /ShadingType 1 /ColorSpace /DeviceRGB /Domain [0 1 0 1] /Function << /FunctionType 2 /Domain [0 1 0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> >>";
        Assert.Equal("page 1: a function-based or mesh shading (shading type 1).", Harness.Refusal(Sh(type1)));
    }

    [Fact]
    public void A_shading_pattern_fill_paints_only_the_path()
    {
        byte[] pdf = TestPdf.OnePage(160, 120, "/Pattern cs /P1 scn 30 30 m 130 30 l 80 100 l h f 0 0.5 0 rg 5 5 20 100 re f 135 80 20 30 re f\n",
            (p, r) => r.Append("/Pattern << /P1 << /PatternType 2 /Shading " + Axial("20 0 140 0") + " >> >>"));
        Harness.AssertSameAsRaster(pdf, maxPixels: 40);
    }

    [Fact]
    public void Shading_opacity_goes_on_the_brush()
    {
        byte[] pdf = Sh(Axial("20 0 140 0"), "0 0 0 rg 0 50 160 20 re f /A gs q 10 10 140 100 re W n /Sh1 sh Q\n", "/ExtGState << /A << /ca 0.5 >> >>");
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        Assert.Equal(0.5, Harness.All(page).OfType<VectorPath>().Last().Fill!.Opacity, 9);
    }

    // ------------------------------------------------------------------ tiling patterns

    private static byte[] Tiled(double step)
    {
        var pdf = new TestPdf();
        int pattern = pdf.Stream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep " + TestPdf.N(step) +
                                 " /YStep " + TestPdf.N(step) + " /Resources << >>", "1 0 0 rg 0 0 6 6 re f 0 0 1 rg 6 6 4 4 re f\n");
        pdf.Page(160, 120, "/Pattern cs /T1 scn 10 10 140 100 re f\n", "/Pattern << /T1 " + pattern + " 0 R >>");
        return pdf.ToArray();
    }

    [Fact]
    public void A_tiling_pattern_matches()
    {
        VectorPage page = Harness.AssertSameAsRaster(Tiled(20), maxPixels: 40);
        int tiles = Harness.All(page).OfType<VectorGroup>().Count(g => g.Children.Count == 1 && g.Children[0] is VectorGroup && !g.Transform.IsIdentity);
        Assert.True(tiles >= 35, tiles.ToString());
    }

    [Fact]
    public void A_tiling_pattern_needing_more_than_4096_tiles_goes_to_raster()
        => Assert.Equal("page 1: " + PageConverter.TooManyTilesReason + ".", Harness.Refusal(Tiled(1)));

    [Fact]
    public void Shared_tiles_count_towards_the_element_limit()
        => Assert.Contains("MaxElements", Harness.Refusal(Tiled(20), configure: s => s.MaxElements = 60));

    // ------------------------------------------------------------------ transparency groups

    private static byte[] Grouped(string group, string paint, string inner = "1 0 0 rg 20 20 80 60 re f 0 0 1 rg 60 40 80 60 re f\n")
    {
        var pdf = new TestPdf();
        int form = pdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 160 120] /Resources << /ExtGState << /B << /ca 0.6 >> >> >> " + group, inner);
        pdf.Page(160, 120, "0 0.6 0 rg 0 50 160 20 re f " + paint + " /Fm1 Do\n",
                 "/XObject << /Fm1 " + form + " 0 R >> /ExtGState << /A << /ca 0.5 /CA 0.5 >> /K << /BM /Multiply >> >>");
        return pdf.ToArray();
    }

    [Theory]
    [InlineData("/Group << /S /Transparency /I true >>", "")]
    [InlineData("/Group << /S /Transparency /I true >>", "/A gs")]
    [InlineData("/Group << /S /Transparency >>", "/A gs")]
    [InlineData("", "/A gs")]
    [InlineData("", "")]
    public void Groups_match(string group, string paint)
        => Harness.AssertSameAsRaster(Grouped(group, paint), maxPixels: 40);

    [Fact]
    public void Opacity_inside_a_group_is_not_applied_twice()
    {
        byte[] pdf = Grouped("/Group << /S /Transparency /I true >>", "/A gs", "/B gs 1 0 0 rg 20 20 80 60 re f\n");
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        VectorGroup group = Harness.All(page).OfType<VectorGroup>().Single(g => g.Isolated);
        Assert.Equal(0.5, group.Opacity, 9);
        Assert.Equal(0.6, Harness.All(group).OfType<VectorPath>().Single().Fill!.Opacity, 9);
    }

    [Fact]
    public void A_group_sits_inside_only_the_clips_all_its_operations_share()
    {
        // The group's first operation is clipped, its second is not: the group must hold both, the clip inside it.
        byte[] pdf = Grouped("/Group << /S /Transparency /I true >>", "/A gs",
            "q 0 0 50 50 re W n 1 0 0 rg 0 0 100 100 re f Q 0 0 1 rg 60 60 30 30 re f\n");
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        VectorGroup group = Harness.All(page).OfType<VectorGroup>().Single(g => g.Isolated);
        Assert.Equal(2, Harness.All(group).OfType<VectorPath>().Count());
    }

    [Fact]
    public void A_knockout_group_is_kept_and_the_writer_refuses_it()
    {
        VectorPage page = Harness.Convert(Grouped("/Group << /S /Transparency /K true >>", "/A gs"));
        Assert.Contains(Harness.All(page).OfType<VectorGroup>(), g => g.Knockout);
        Assert.False(XpsWriter.CanWrite(page, out string? why));
        Assert.Contains("knockout", why);
    }

    [Fact]
    public void A_blend_mode_is_kept_and_the_writer_refuses_it()
    {
        VectorPage page = Harness.Convert(TestPdf.OnePage(100, 100, "/K gs 1 0 0 rg 10 10 50 50 re f\n",
            (p, r) => r.Append("/ExtGState << /K << /BM /Multiply >> >>")));
        Assert.Equal(VectorBlendMode.Multiply, Harness.All(page).OfType<VectorPath>().Single().BlendMode);
        Assert.False(XpsWriter.CanWrite(page, out string? why));
        Assert.Contains("Multiply", why);
    }

    // ------------------------------------------------------------------ soft masks

    private static byte[] Masked(string kind, string maskContent, string bc = "", string cm = "")
    {
        var pdf = new TestPdf();
        int maskForm = pdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 160 120] /Group << /S /Transparency /CS /DeviceRGB >> " +
                                  "/Resources << /ExtGState << /H << /ca 0.5 >> >> >>", maskContent);
        pdf.Page(160, 120, "0 0.6 0 rg 0 50 160 20 re f q " + cm + " /M gs 1 0 0 rg 10 10 140 100 re f Q\n",
                 "/ExtGState << /M << /SMask << /Type /Mask /S /" + kind + " /G " + maskForm + " 0 R " + bc + " >> >> >>");
        return pdf.ToArray();
    }

    [Fact]
    public void An_alpha_soft_mask_matches()
    {
        VectorPage page = Harness.AssertSameAsRaster(Masked("Alpha", "0 0 0 rg 20 20 60 60 re f /H gs 80 40 60 60 re f\n"), maxPixels: 40);
        VectorGroup masked = Harness.All(page).OfType<VectorGroup>().Single(g => g.SoftMask is not null);
        Assert.Equal(VectorSoftMaskKind.Alpha, masked.SoftMask!.Kind);
        Assert.True(XpsWriter.CanWrite(page, out string? why), why);
    }

    [Fact]
    public void A_soft_mask_set_under_a_transform_is_placed_there()
        => Harness.AssertSameAsRaster(Masked("Alpha", "0 0 0 rg 0 0 40 40 re f\n", cm: "1 0 0 1 30 10 cm"), maxPixels: 40);

    [Fact]
    public void A_luminosity_soft_mask_is_kept_and_the_writer_refuses_it()
    {
        VectorPage page = Harness.Convert(Masked("Luminosity", "1 1 1 rg 20 20 60 60 re f\n"));
        Assert.Equal(VectorSoftMaskKind.Luminosity, Harness.All(page).OfType<VectorGroup>().Single(g => g.SoftMask is not null).SoftMask!.Kind);
        Assert.False(XpsWriter.CanWrite(page, out string? why));
        Assert.Contains("luminosity", why);
    }

    [Fact]
    public void A_luminosity_backdrop_is_kept()
    {
        VectorPage page = Harness.Convert(Masked("Luminosity", "0 0 0 rg 20 20 60 60 re f\n", "/BC [1]"));
        VectorSoftMask mask = Harness.All(page).OfType<VectorGroup>().Single(g => g.SoftMask is not null).SoftMask!;
        Assert.Equal(new VectorColor(255, 255, 255), mask.Backdrop);
        // Not printable as XPS, but the converted page still draws as the raster route does.
        Harness.AssertSameAsRaster(Masked("Luminosity", "0 0 0 rg 20 20 60 60 re f\n", "/BC [1]"), maxPixels: 40, checkXps: false);
    }

    [Fact]
    public void A_luminosity_mask_matches_when_drawn()
        => Harness.AssertSameAsRaster(Masked("Luminosity", "1 1 1 rg 20 20 60 60 re f 0.5 g 80 40 60 60 re f\n"), maxPixels: 40, checkXps: false);
}

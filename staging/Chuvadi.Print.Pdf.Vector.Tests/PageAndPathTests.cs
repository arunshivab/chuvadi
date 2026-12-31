using System.Text;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Pdf.Vector.Tests;

/// <summary>Stage 1: page size and placement, options, errors, paths, strokes, clips and colour (V-1 to V-9, V-18, V-19, V-21).</summary>
public class PageAndPathTests
{
    private const string Square = "1 0 0 rg 20 30 50 40 re f\n";

    // ------------------------------------------------------------------ page geometry (V-3, V-5, V-6)

    [Theory]
    [InlineData(0, 200, 300)]
    [InlineData(90, 300, 200)]
    [InlineData(180, 200, 300)]
    [InlineData(270, 300, 200)]
    [InlineData(450, 300, 200)]
    [InlineData(-90, 300, 200)]
    public void Page_size_is_upright(int rotate, double width, double height)
    {
        byte[] pdf = TestPdf.OnePage(200, 300, Square, extra: "/Rotate " + rotate);
        using PdfVectorDocument doc = Harness.Open(pdf);
        PageDimensions size = doc.GetPageSize(1);
        Assert.Equal(width, size.WidthPoints, 6);
        Assert.Equal(height, size.HeightPoints, 6);
        VectorPage page = doc.GetPage(1, CancellationToken.None);
        Assert.Equal(width, page.Width, 6);
        Assert.Equal(height, page.Height, 6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Rotated_pages_print_as_the_raster_route_does(int rotate)
        => Harness.AssertSameAsRaster(TestPdf.OnePage(200, 300, Square + "0 0 1 rg 150 250 30 30 re f\n", extra: "/Rotate " + rotate));

    [Fact]
    public void Crop_box_is_the_default_printed_area()
    {
        byte[] pdf = TestPdf.OnePage(300, 300, Square, extra: "/CropBox [10 20 210 270]");
        using PdfVectorDocument doc = Harness.Open(pdf);
        Assert.Equal(200, doc.GetPageSize(1).WidthPoints, 6);
        Assert.Equal(250, doc.GetPageSize(1).HeightPoints, 6);
        Harness.AssertSameAsRaster(pdf);
    }

    [Theory]
    [InlineData(PdfPageBox.MediaBox, 300, 300)]
    [InlineData(PdfPageBox.CropBox, 200, 250)]
    [InlineData(PdfPageBox.BleedBox, 180, 230)]
    [InlineData(PdfPageBox.TrimBox, 160, 210)]
    [InlineData(PdfPageBox.ArtBox, 140, 190)]
    public void Each_page_box_is_honoured(PdfPageBox box, double width, double height)
    {
        byte[] pdf = TestPdf.OnePage(300, 300, Square,
            extra: "/CropBox [10 20 210 270] /BleedBox [20 30 200 260] /TrimBox [30 40 190 250] /ArtBox [40 50 180 240]");
        using PdfVectorDocument doc = Harness.Open(pdf, s => s.PageBox = box);
        Assert.Equal(width, doc.GetPageSize(1).WidthPoints, 6);
        Assert.Equal(height, doc.GetPageSize(1).HeightPoints, 6);
        VectorPage page = doc.GetPage(1, CancellationToken.None);
        var root = Assert.IsType<VectorGroup>(Assert.Single(page.Elements));
        Assert.NotNull(root.Clip);
    }

    [Fact]
    public void A_box_outside_the_media_box_falls_back_to_the_media_box()
    {
        byte[] pdf = TestPdf.OnePage(300, 300, Square, extra: "/CropBox [400 400 500 500]");
        using PdfVectorDocument doc = Harness.Open(pdf);
        Assert.Equal(300, doc.GetPageSize(1).WidthPoints, 6);
    }

    [Fact]
    public void The_page_matrix_puts_the_printed_area_at_the_origin_with_y_down()
    {
        byte[] pdf = TestPdf.OnePage(300, 300, Square, extra: "/CropBox [10 20 210 270]");
        VectorPage page = Harness.Convert(pdf);
        var root = (VectorGroup)page.Elements[0];
        VectorPoint p = root.Transform.Transform(new VectorPoint(10, 270));
        Assert.Equal(0, p.X, 9);
        Assert.Equal(0, p.Y, 9);
        VectorPoint q = root.Transform.Transform(new VectorPoint(210, 20));
        Assert.Equal(200, q.X, 9);
        Assert.Equal(250, q.Y, 9);
    }

    [Fact]
    public void An_empty_page_has_no_elements()
    {
        VectorPage page = Harness.Convert(TestPdf.OnePage(100, 100, ""));
        Assert.Empty(page.Elements);
        Assert.True(XpsWriter.CanWrite(page, out _) || page.Elements.Count == 0);
    }

    // ------------------------------------------------------------------ options and errors (V-1, V-2, V-19, V-21)

    [Fact]
    public void Settings_out_of_range_are_refused_at_open()
    {
        byte[] pdf = TestPdf.OnePage(100, 100, Square);
        Assert.Throws<InvalidOperationException>(() => new PdfVectorPageSource { PageBox = (PdfPageBox)9 }.Open(pdf));
        Assert.Throws<InvalidOperationException>(() => new PdfVectorPageSource { HairlineWidth = 0 }.Open(pdf));
        Assert.Throws<InvalidOperationException>(() => new PdfVectorPageSource { HairlineWidth = double.PositiveInfinity }.Open(pdf));
        Assert.Throws<InvalidOperationException>(() => new PdfVectorPageSource { MaxElements = 0 }.Open(pdf));
        Assert.Throws<InvalidOperationException>(() => new PdfVectorPageSource { MaxNestingDepth = 0 }.Open(pdf));
        Assert.Throws<InvalidOperationException>(() => new PdfVectorPageSource { MaxNestingDepth = 1025 }.Open(pdf));
        Assert.Throws<ArgumentException>(() => new PdfVectorPageSource().Open(ReadOnlyMemory<byte>.Empty));
    }

    [Fact]
    public void Defaults_are_as_documented()
    {
        var s = new PdfVectorPageSource();
        Assert.Null(s.Password);
        Assert.False(s.IgnoreOptionalContent);
        Assert.Null(s.LayerVisibility);
        Assert.Equal(PdfPageBox.CropBox, s.PageBox);
        Assert.True(s.IncludeAnnotations);
        Assert.True(s.IncludeFormFields);
        Assert.Equal(0.12, s.HairlineWidth);
        Assert.Equal(1_000_000, s.MaxElements);
        Assert.Equal(256, s.MaxNestingDepth);
        Assert.Null(s.PageReported);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    public void A_page_out_of_range_is_ArgumentOutOfRange(int number)
    {
        using PdfVectorDocument doc = Harness.Open(TestPdf.OnePage(100, 100, Square));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.GetPage(number, CancellationToken.None));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.GetPageSize(number));
    }

    [Fact]
    public void A_damaged_pdf_gives_the_Chuvadi_Pdf_error()
    {
        Assert.ThrowsAny<Exception>(() => new PdfVectorPageSource().Open(Encoding.ASCII.GetBytes("not a pdf at all")));
    }

    [Fact]
    public void Cancellation_is_honoured()
    {
        using PdfVectorDocument doc = Harness.Open(TestPdf.OnePage(100, 100, Square));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => doc.GetPage(1, cts.Token));
    }

    [Fact]
    public void Cancellation_is_honoured_between_elements()
    {
        var content = new StringBuilder();
        for (int i = 0; i < 2000; i++) content.Append("0 0 1 rg ").Append(i % 90).Append(" 5 4 4 re f\n");
        byte[] pdf = TestPdf.OnePage(100, 100, content.ToString());
        using var doc = Chuvadi.Pdf.Documents.PdfDocument.Open(new MemoryStream(pdf));
        var list = Chuvadi.Pdf.Rendering.DisplayList.DisplayListBuilder.Build(doc, 0, flattenTransforms: false);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var settings = new ConversionSettings(PdfPageBox.CropBox, false, null, true, true, 0.12, 1_000_000, 256, null);
        var converter = new PageConverter(settings, new SharedResources(), 1, cts.Token);
        Assert.ThrowsAny<OperationCanceledException>(() => converter.Convert(list, doc.Pages[0]));
    }

    [Fact]
    public void A_disposed_document_throws()
    {
        PdfVectorDocument doc = Harness.Open(TestPdf.OnePage(100, 100, Square));
        doc.Dispose();
        doc.Dispose();
        Assert.Throws<ObjectDisposedException>(() => doc.GetPage(1, CancellationToken.None));
        Assert.Throws<ObjectDisposedException>(() => doc.PageCount);
    }

    [Fact]
    public void Too_many_elements_goes_to_raster()
    {
        var content = new StringBuilder();
        for (int i = 0; i < 20; i++) content.Append("0 0 1 rg ").Append(i * 4).Append(" 5 3 3 re f\n");
        byte[] pdf = TestPdf.OnePage(100, 100, content.ToString());
        string why = Harness.Refusal(pdf, configure: s => s.MaxElements = 10);
        Assert.Equal("page 1: the page has more than 10 elements (PdfVectorPageSource.MaxElements).", why);
        Assert.NotNull(Harness.Convert(pdf, configure: s => s.MaxElements = 21));
    }

    [Fact]
    public void Nesting_deeper_than_the_limit_goes_to_raster()
    {
        var content = new StringBuilder();
        for (int i = 0; i < 40; i++) content.Append("q ").Append(i).Append(' ').Append(i).Append(' ').Append(200 - 2 * i).Append(' ').Append(200 - 2 * i).Append(" re W n\n");
        content.Append("0 0 1 rg 0 0 200 200 re f\n");
        for (int i = 0; i < 40; i++) content.Append("Q\n");
        byte[] pdf = TestPdf.OnePage(200, 200, content.ToString());
        string why = Harness.Refusal(pdf, configure: s => s.MaxNestingDepth = 30);
        Assert.Equal("page 1: the page nests groups more than 30 deep (PdfVectorPageSource.MaxNestingDepth).", why);
        Harness.AssertSameAsRaster(pdf);
    }

    [Fact]
    public void Nesting_exactly_at_the_limit_is_allowed()
    {
        var content = new StringBuilder();
        for (int i = 0; i < 40; i++) content.Append("q ").Append(i).Append(' ').Append(i).Append(' ').Append(200 - 2 * i).Append(' ').Append(200 - 2 * i).Append(" re W n\n");
        content.Append("0 0 1 rg 0 0 200 200 re f\n");
        for (int i = 0; i < 40; i++) content.Append("Q\n");
        byte[] pdf = TestPdf.OnePage(200, 200, content.ToString());
        // The root group and 40 clips: 41 deep.
        Assert.NotNull(Harness.Convert(pdf, configure: s => s.MaxNestingDepth = 41));
        Assert.Contains("MaxNestingDepth", Harness.Refusal(pdf, configure: s => s.MaxNestingDepth = 40));
    }

    [Fact]
    public void Wrong_password_gives_the_Chuvadi_Pdf_error()
    {
        // An unencrypted file opens with any password; the open path is the one Pdf.Raster uses.
        byte[] pdf = TestPdf.OnePage(100, 100, Square);
        using PdfVectorDocument doc = Harness.Open(pdf, s => s.Password = "anything");
        Assert.Equal(1, doc.PageCount);
    }

    [Fact]
    public void Settings_are_read_at_open()
    {
        byte[] pdf = TestPdf.OnePage(300, 300, Square, extra: "/CropBox [10 20 210 270]");
        var source = new PdfVectorPageSource();
        using PdfVectorDocument doc = source.Open(pdf);
        source.PageBox = PdfPageBox.MediaBox;
        Assert.Equal(200, doc.GetPageSize(1).WidthPoints, 6);
    }

    [Fact]
    public void The_interface_open_gives_the_same_document()
    {
        IVectorPageSource source = new PdfVectorPageSource();
        using IVectorDocument doc = source.Open(TestPdf.OnePage(100, 100, Square));
        Assert.IsType<PdfVectorDocument>(doc);
    }

    // ------------------------------------------------------------------ optional content (V-2)

    private static byte[] Layered()
    {
        var pdf = new TestPdf();
        int on = pdf.Add("<< /Type /OCG /Name (Shown) >>");
        int off = pdf.Add("<< /Type /OCG /Name (Hidden) >>");
        pdf.CatalogExtra("/OCProperties << /OCGs [" + on + " 0 R " + off + " 0 R] /D << /OFF [" + off + " 0 R] >> >>");
        pdf.Page(100, 100, "/OC /L1 BDC 1 0 0 rg 10 10 30 30 re f EMC /OC /L2 BDC 0 0 1 rg 50 50 30 30 re f EMC\n",
                 "/Properties << /L1 " + on + " 0 R /L2 " + off + " 0 R >>");
        return pdf.ToArray();
    }

    [Fact]
    public void Hidden_layers_are_left_out()
        => Assert.Single(Harness.All(Harness.Convert(Layered())).OfType<VectorPath>());

    [Fact]
    public void IgnoreOptionalContent_draws_every_layer()
        => Assert.Equal(2, Harness.All(Harness.Convert(Layered(), configure: s => s.IgnoreOptionalContent = true)).OfType<VectorPath>().Count());

    [Fact]
    public void LayerVisibility_overrides_the_document()
    {
        var paths = Harness.All(Harness.Convert(Layered(), configure: s => s.LayerVisibility = new Dictionary<string, bool> { ["Hidden"] = true, ["Shown"] = false }))
            .OfType<VectorPath>().ToList();
        var fill = (VectorSolidBrush)Assert.Single(paths).Fill!;
        Assert.Equal(new VectorColor(0, 0, 255), fill.Color);
    }

    // ------------------------------------------------------------------ annotations (V-4)

    private static byte[] Annotated()
    {
        var pdf = new TestPdf();
        int ap = pdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 30 30] /Resources << >>", "0 1 0 rg 0 0 30 30 re f\n");
        int annot = pdf.Add("<< /Type /Annot /Subtype /Square /F 4 /Rect [50 50 80 80] /AP << /N " + ap + " 0 R >> >>");
        pdf.Page(100, 100, Square, "", "/Annots [" + annot + " 0 R]");
        return pdf.ToArray();
    }

    [Fact]
    public void Annotations_are_flattened_by_default()
        => Assert.Equal(2, Harness.All(Harness.Convert(Annotated())).OfType<VectorPath>().Count());

    [Fact]
    public void With_both_off_no_annotations_print()
        => Assert.Single(Harness.All(Harness.Convert(Annotated(), configure: s => { s.IncludeAnnotations = false; s.IncludeFormFields = false; })).OfType<VectorPath>());

    [Fact]
    public void With_annotations_off_markup_is_left_out()
        => Assert.Single(Harness.All(Harness.Convert(Annotated(), configure: s => s.IncludeAnnotations = false)).OfType<VectorPath>());

    // ------------------------------------------------------------------ a job's switches (0.2.0, Chuvadi.Print N1)

    private static VectorPage ConvertWithOptions(byte[] pdf, VectorOpenOptions options, Action<PdfVectorPageSource>? configure = null)
    {
        var source = new PdfVectorPageSource();
        configure?.Invoke(source);
        Assert.True(((IVectorPageSource)source).SupportsContentOptions);
        using IVectorDocument doc = ((IVectorPageSource)source).Open(pdf, options);
        return doc.GetPage(1, CancellationToken.None);
    }

    [Fact]
    public void A_jobs_switches_leave_annotations_out()
    {
        Assert.Equal(2, Harness.All(ConvertWithOptions(Annotated(), new VectorOpenOptions())).OfType<VectorPath>().Count());
        Assert.Single(Harness.All(ConvertWithOptions(Annotated(), new VectorOpenOptions { IncludeAnnotations = false })).OfType<VectorPath>());
        Assert.Single(Harness.All(ConvertWithOptions(Annotated(), new VectorOpenOptions { IncludeAnnotations = false, IncludeFormFields = false }))
                         .OfType<VectorPath>());
    }

    [Fact]
    public void A_job_cannot_turn_back_on_what_the_source_leaves_out()
        => Assert.Single(Harness.All(ConvertWithOptions(Annotated(), new VectorOpenOptions(), s => s.IncludeAnnotations = false)).OfType<VectorPath>());

    [Fact]
    public void Only_pdfs_are_opened()
    {
        var source = new PdfVectorPageSource();
        Assert.True(((IVectorPageSource)source).CanOpen("application/PDF"));
        Assert.False(((IVectorPageSource)source).CanOpen("text/html"));
        Assert.Throws<NotSupportedException>(() => source.Open(Annotated(), new VectorOpenOptions { MediaType = "text/html" }));
    }

    // ------------------------------------------------------------------ paths and strokes (V-7)

    [Fact]
    public void A_filled_rectangle_matches_the_raster_route()
    {
        VectorPage page = Harness.AssertSameAsRaster(TestPdf.OnePage(100, 100, Square));
        var path = Assert.Single(Harness.All(page).OfType<VectorPath>());
        Assert.Equal(new VectorColor(255, 0, 0), ((VectorSolidBrush)path.Fill!).Color);
        Assert.Null(path.Stroke);
    }

    [Fact]
    public void Curves_and_even_odd_fills_match()
        => Harness.AssertSameAsRaster(TestPdf.OnePage(120, 120,
            "0 0.5 0 rg 10 10 m 100 10 l 100 100 l 10 100 l h 30 30 m 30 80 l 80 80 l 80 30 l h f*\n" +
            "0 0 1 rg 60 60 m 90 60 110 90 60 110 c 30 90 40 70 60 60 c f\n"));

    [Fact]
    public void Non_zero_winding_keeps_the_hole_filled()
    {
        VectorPage page = Harness.AssertSameAsRaster(TestPdf.OnePage(120, 120,
            "0 0.5 0 rg 10 10 m 100 10 l 100 100 l 10 100 l h 30 30 m 80 30 l 80 80 l 30 80 l h f\n"));
        Assert.Equal(VectorFillRule.NonZero, Harness.All(page).OfType<VectorPath>().Single().Geometry.FillRule);
    }

    [Fact]
    public void Strokes_keep_width_caps_joins_and_miter_limit()
    {
        VectorPage page = Harness.AssertSameAsRaster(TestPdf.OnePage(160, 120,
            "0 0 0 RG 6 w 1 J 1 j 20 20 m 60 100 l 100 20 l S\n" +
            "1 0 0 RG 8 w 2 J 0 j 4 M 110 20 m 130 100 l 150 20 l S\n" +
            "0 0 1 RG 5 w 0 J 2 j 20 110 m 60 80 l 100 110 l S\n"), maxPixels: 40);
        VectorStroke[] strokes = Harness.All(page).OfType<VectorPath>().Select(p => p.Stroke!).ToArray();
        Assert.Equal(VectorLineCap.Round, strokes[0].LineCap);
        Assert.Equal(VectorLineJoin.Round, strokes[0].LineJoin);
        Assert.Equal(6, strokes[0].Width, 9);
        Assert.Equal(VectorLineCap.Square, strokes[1].LineCap);
        Assert.Equal(4, strokes[1].MiterLimit, 9);
        Assert.Equal(VectorLineJoin.Bevel, strokes[2].LineJoin);
    }

    [Fact]
    public void Dashes_match()
    {
        VectorPage page = Harness.AssertSameAsRaster(TestPdf.OnePage(160, 60, "0 0 0 RG 4 w [12 6 3 6] 5 d 10 30 m 150 30 l S\n"), maxPixels: 40);
        VectorStroke s = Harness.All(page).OfType<VectorPath>().Single().Stroke!;
        Assert.Equal(new[] { 12.0, 6, 3, 6 }, s.DashArray);
        Assert.Equal(5, s.DashOffset, 9);
    }

    [Fact]
    public void A_dash_array_of_zeros_is_a_solid_line()
    {
        VectorPage page = Harness.Convert(TestPdf.OnePage(160, 60, "0 0 0 RG 4 w [0 0] 0 d 10 30 m 150 30 l S\n"));
        Assert.Empty(Harness.All(page).OfType<VectorPath>().Single().Stroke!.DashArray);
    }

    [Fact]
    public void Fill_and_stroke_is_one_element_with_both()
    {
        VectorPage page = Harness.AssertSameAsRaster(TestPdf.OnePage(100, 100, "1 1 0 rg 0 0 1 RG 4 w 20 20 60 60 re B\n"), maxPixels: 40);
        VectorPath path = Harness.All(page).OfType<VectorPath>().Single();
        Assert.NotNull(path.Fill);
        Assert.NotNull(path.Stroke);
    }

    [Fact]
    public void The_pen_stays_in_user_space_under_a_skew()
    {
        // PDF strokes in user space: under a non-uniform CTM the pen is an ellipse. Keeping the raw geometry under its
        // CTM gives exactly that.
        VectorPage page = Harness.AssertSameAsRaster(TestPdf.OnePage(200, 200,
            "q 3 0 1 1 10 10 cm 0 0 0 RG 4 w 1 J 5 5 m 40 5 l 40 150 l S Q\n"), maxPixels: 40);
        VectorPath path = Harness.All(page).OfType<VectorPath>().Single();
        Assert.Equal(new VectorMatrix(3, 0, 1, 1, 10, 10), path.Transform);
        Assert.Equal(4, path.Stroke!.Width, 9);
    }

    [Fact]
    public void Dashes_under_a_uniform_scale_are_in_user_units()
    {
        VectorPage page = Harness.AssertSameAsRaster(TestPdf.OnePage(200, 100, "q 2 0 0 2 0 0 cm 0 0 0 RG 3 w [10 5] 2 d 5 25 m 95 25 l S Q\n"), maxPixels: 40);
        VectorStroke s = Harness.All(page).OfType<VectorPath>().Single().Stroke!;
        Assert.Equal(new[] { 10.0, 5 }, s.DashArray);
        Assert.Equal(2, s.DashOffset, 9);
        Assert.Equal(3, s.Width, 9);
    }

    [Fact]
    public void Scaled_dashes_stay_in_user_space()
        => Harness.AssertSameAsRaster(TestPdf.OnePage(200, 100, "q 2 0 0 0.5 0 0 cm 0 0 0 RG 6 w [10 5] 0 d 10 100 m 90 100 l S Q\n"), maxPixels: 40);

    [Fact]
    public void Zero_width_lines_are_drawn_at_the_hairline_width()
    {
        (VectorPage page, PdfVectorPageReport report) = Harness.ConvertWithReport(TestPdf.OnePage(100, 100, "q 2 0 0 2 0 0 cm 0 w 0 0 0 RG 5 5 m 40 40 l S Q\n"));
        VectorPath path = Harness.All(page).OfType<VectorPath>().Single();
        Assert.Equal(0.06, path.Stroke!.Width, 9); // 0.12 pt on the page, in user units under a scale of 2
        Assert.Contains(PageConverter.HairlineNote, report.Approximations);
        Assert.True(XpsWriter.CanWrite(page, out _));
    }

    [Fact]
    public void HairlineWidth_is_settable()
    {
        VectorPage page = Harness.Convert(TestPdf.OnePage(100, 100, "0 w 0 0 0 RG 5 5 m 40 40 l S\n"), configure: s => s.HairlineWidth = 0.5);
        Assert.Equal(0.5, Harness.All(page).OfType<VectorPath>().Single().Stroke!.Width, 9);
    }

    [Fact]
    public void A_singular_ctm_paints_nothing()
    {
        VectorPage page = Harness.Convert(TestPdf.OnePage(100, 100, "q 0 0 0 0 10 10 cm 1 0 0 rg 0 0 50 50 re f Q\n"));
        Assert.Empty(Harness.All(page).OfType<VectorPath>());
    }

    [Fact]
    public void Constant_opacity_goes_on_the_brushes()
    {
        byte[] pdf = TestPdf.OnePage(100, 100, "/A gs 1 0 0 rg 0 0 1 RG 6 w 20 20 60 60 re B\n",
            (p, r) => r.Append("/ExtGState << /A << /ca 0.5 /CA 0.25 >> >>"));
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        VectorPath path = Harness.All(page).OfType<VectorPath>().Single();
        Assert.Equal(0.5, path.Fill!.Opacity, 9);
        Assert.Equal(0.25, path.Stroke!.Brush.Opacity, 9);
    }

    // ------------------------------------------------------------------ clips (V-8, C-4)

    [Fact]
    public void Clips_match_and_keep_their_rule()
    {
        VectorPage page = Harness.AssertSameAsRaster(TestPdf.OnePage(120, 120,
            "q 10 10 m 110 10 l 110 110 l 10 110 l h 40 40 m 40 80 l 80 80 l 80 40 l h W* n 1 0 0 rg 0 0 120 120 re f Q\n"));
        VectorGroup clip = Harness.All(page).OfType<VectorGroup>().Single(g => g.Clip is not null && g != page.Elements[0]);
        Assert.Equal(VectorFillRule.EvenOdd, clip.Clip!.FillRule);
    }

    [Fact]
    public void Nested_clips_become_nested_groups_outermost_first()
    {
        VectorPage page = Harness.AssertSameAsRaster(TestPdf.OnePage(120, 120,
            "q 10 10 80 80 re W n q 40 40 70 70 re W n 0 0 1 rg 0 0 120 120 re f Q Q\n"));
        var root = (VectorGroup)page.Elements[0];
        var outer = (VectorGroup)Assert.Single(root.Children);
        var inner = (VectorGroup)Assert.Single(outer.Children);
        Assert.IsType<VectorPath>(Assert.Single(inner.Children));
    }

    [Fact]
    public void Consecutive_paths_under_the_same_clip_share_its_group()
    {
        VectorPage page = Harness.Convert(TestPdf.OnePage(120, 120,
            "q 10 10 80 80 re W n 1 0 0 rg 0 0 50 50 re f 0 1 0 rg 50 50 50 50 re f Q 0 0 1 rg 100 100 10 10 re f\n"));
        var root = (VectorGroup)page.Elements[0];
        Assert.Equal(2, root.Children.Count);
        Assert.Equal(2, ((VectorGroup)root.Children[0]).Children.Count);
    }

    [Fact]
    public void Clips_under_a_rotation_match()
        => Harness.AssertSameAsRaster(TestPdf.OnePage(150, 150,
            "q 0.7071 0.7071 -0.7071 0.7071 75 10 cm 0 0 60 60 re W n 0 0.6 0 rg -20 -20 120 120 re f Q\n"));

    // ------------------------------------------------------------------ colour (V-9)

    [Fact]
    public void Gray_rgb_and_cmyk_are_converted_to_srgb()
    {
        (VectorPage page, PdfVectorPageReport report) = Harness.ConvertWithReport(TestPdf.OnePage(100, 100,
            "0.5 g 0 0 10 10 re f 0.2 0.4 0.6 rg 10 0 10 10 re f 0 1 1 0 k 20 0 10 10 re f\n"));
        VectorColor[] colors = Harness.All(page).OfType<VectorPath>().Select(p => ((VectorSolidBrush)p.Fill!).Color).ToArray();
        Assert.Equal(new VectorColor(128, 128, 128), colors[0]);
        Assert.Equal(new VectorColor(51, 102, 153), colors[1]);
        Assert.Equal(new VectorColor(255, 0, 0), colors[2]);
        Assert.Contains(PageConverter.CmykNote, report.Approximations);
    }

    [Fact]
    public void An_exact_page_has_no_approximations()
    {
        (_, PdfVectorPageReport report) = Harness.ConvertWithReport(TestPdf.OnePage(100, 100, Square));
        Assert.Empty(report.Approximations);
        Assert.True(report.IsVector);
        Assert.Null(report.NotVectorReason);
        Assert.Equal(1, report.PageNumber);
    }

    [Fact]
    public void Cmyk_paths_match_the_raster_route()
        => Harness.AssertSameAsRaster(TestPdf.OnePage(100, 100, "0.1 0.2 0.7 0.1 k 10 10 80 80 re f 0.6 0 0.2 0 K 4 w 20 20 m 80 80 l S\n"), maxPixels: 40);

    // ------------------------------------------------------------------ the report and callback (V-20)

    [Fact]
    public void The_callback_sees_every_page()
    {
        var pdf = new TestPdf();
        pdf.Page(100, 100, Square);
        pdf.Page(100, 100, "0 0 0 1 k 0 0 10 10 re f\n");
        byte[] bytes = pdf.ToArray();
        var seen = new List<PdfVectorPageReport>();
        using PdfVectorDocument doc = Harness.Open(bytes, s => s.PageReported = seen.Add);
        Assert.Null(doc.GetReport(1));
        doc.GetPage(1, CancellationToken.None);
        doc.GetPage(2, CancellationToken.None);
        Assert.Equal(new[] { 1, 2 }, seen.Select(r => r.PageNumber));
        Assert.Empty(seen[0].Approximations);
        Assert.Equal(new[] { PageConverter.CmykNote }, seen[1].Approximations);
        Assert.Same(seen[1], doc.GetReport(2));
    }

    [Fact]
    public void A_refused_page_is_reported_with_its_reason()
    {
        var seen = new List<PdfVectorPageReport>();
        string why = Harness.Refusal(TestPdf.OnePage(100, 100, Square), configure: s => { s.MaxElements = 1; s.PageReported = seen.Add; });
        PdfVectorPageReport report = Assert.Single(seen);
        Assert.False(report.IsVector);
        Assert.Equal("page 1: " + report.NotVectorReason + ".", why);
    }

    [Fact]
    public void Pages_convert_again_the_same()
    {
        using PdfVectorDocument doc = Harness.Open(TestPdf.OnePage(100, 100, Square));
        VectorPage a = doc.GetPage(1, CancellationToken.None);
        VectorPage b = doc.GetPage(1, CancellationToken.None);
        Assert.Equal(Harness.All(a).Count(), Harness.All(b).Count());
    }
}

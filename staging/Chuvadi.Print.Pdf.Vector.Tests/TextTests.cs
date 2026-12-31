using System.Text;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Pdf.Vector.Tests;

/// <summary>Stage 2: text (V-10, V-11, V-12, C-5, D-419).</summary>
public partial class TextTests
{
    private static byte[] WithFont(Func<TestPdf, int> font, string content, double width = 300, double height = 120, string extraResources = "")
    {
        var pdf = new TestPdf();
        int f = font(pdf);
        pdf.Page(width, height, content, "/Font << /F1 " + f + " 0 R >> " + extraResources);
        return pdf.ToArray();
    }

    private static byte[] Sans(string content, byte[]? program = null) => WithFont(p => p.TrueTypeFont(program ?? Sfnt.Sans, metrics: Sfnt.Sans), content);

    private const string Hello = "BT /F1 24 Tf 20 50 Td (Hello, World) Tj ET\n";

    // ------------------------------------------------------------------ glyph runs

    [Fact]
    public void Embedded_truetype_becomes_a_glyph_run()
    {
        (VectorPage page, PdfVectorPageReport report) = Harness.ConvertWithReport(Sans(Hello));
        VectorGlyphRun run = Harness.All(page).OfType<VectorGlyphRun>().Single();
        Assert.Equal(24, run.EmSize, 9);
        Assert.Equal("Hello, World", string.Concat(run.Glyphs.Select(g => g.Text)));
        Assert.Equal(Sfnt.Glyph(Sfnt.Sans, 'H').Gid, run.Glyphs[0].GlyphId);
        Assert.Equal(Sfnt.Sans, run.Font.Data);
        Assert.Empty(report.Approximations);
        Assert.True(XpsWriter.CanWrite(page, out string? why), why);
        Harness.AssertSameAsRaster(Sans(Hello));
    }

    [Theory]
    [InlineData("50 Tz")]
    [InlineData("150 Tz")]
    [InlineData("3 Tc")]
    [InlineData("8 Tw")]
    [InlineData("6 Ts")]
    [InlineData("-4 Ts 2 Tc 120 Tz")]
    public void Text_state_matches_the_raster_route(string state)
        => Harness.AssertSameAsRaster(Sans("BT /F1 24 Tf " + state + " 20 50 Td (Hello, World) Tj ET\n"), maxPixels: 40);

    [Fact]
    public void TJ_kerning_matches()
        => Harness.AssertSameAsRaster(Sans("BT /F1 24 Tf 20 50 Td [(H) 120 (e) -300 (llo) 50 (, W) 400 (orld)] TJ ET\n"), maxPixels: 40);

    [Theory]
    [InlineData("1 0 0.4 1 20 40 Tm")]
    [InlineData("0 1 -1 0 150 10 Tm")]
    [InlineData("-1 0 0 1 280 40 Tm")]
    [InlineData("1 0 0 -1 20 90 Tm")]
    public void Transformed_text_matches(string matrix)
        => Harness.AssertSameAsRaster(Sans("BT /F1 20 Tf " + matrix + " (Hello, World) Tj ET\n"), maxPixels: 40);

    [Fact]
    public void Text_under_a_rotated_ctm_matches()
        => Harness.AssertSameAsRaster(Sans("q 0.866 0.5 -0.5 0.866 60 0 cm BT /F1 20 Tf 20 20 Td (Hello, World) Tj ET Q\n"), maxPixels: 40);

    [Fact]
    public void Two_lines_match()
    {
        VectorPage page = Harness.AssertSameAsRaster(Sans("BT /F1 18 Tf 22 TL 20 80 Td (First line) Tj T* (Second line) Tj ET\n"), maxPixels: 40);
        Assert.True(XpsWriter.CanWrite(page, out _));
    }

    [Fact]
    public void Text_opacity_goes_on_the_brush()
    {
        byte[] pdf = WithFont(p => p.TrueTypeFont(Sfnt.Sans), "/A gs 1 0 0 rg " + Hello, extraResources: "/ExtGState << /A << /ca 0.4 >> >>");
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        Assert.Equal(0.4, Harness.All(page).OfType<VectorGlyphRun>().Single().Fill.Opacity, 9);
    }

    [Fact]
    public void A_type0_font_with_identity_mapping_becomes_a_glyph_run()
    {
        (int h, int ha, int upm) = Sfnt.Glyph(Sfnt.Sans, 'H');
        (int i, int ia, _) = Sfnt.Glyph(Sfnt.Sans, 'i');
        var widths = new Dictionary<int, double> { [h] = ha * 1000.0 / upm, [i] = ia * 1000.0 / upm };
        byte[] pdf = WithFont(p => p.Type0Embedded(Sfnt.Sans, "ABCDEF+Sans0", widths), "BT /F1 30 Tf 20 50 Td <" + h.ToString("X4") + i.ToString("X4") + "> Tj ET\n");
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        Assert.Equal(new[] { (ushort)h, (ushort)i }, Harness.All(page).OfType<VectorGlyphRun>().Single().Glyphs.Select(g => g.GlyphId));
    }

    [Fact]
    public void A_font_on_two_pages_is_stored_once()
    {
        var pdf = new TestPdf();
        int f = pdf.TrueTypeFont(Sfnt.Sans);
        pdf.Page(300, 100, Hello, "/Font << /F1 " + f + " 0 R >>");
        pdf.Page(300, 100, Hello, "/Font << /F1 " + f + " 0 R >>");
        using PdfVectorDocument doc = Harness.Open(pdf.ToArray());
        VectorFont a = Harness.All(doc.GetPage(1, CancellationToken.None)).OfType<VectorGlyphRun>().Single().Font;
        VectorFont b = Harness.All(doc.GetPage(2, CancellationToken.None)).OfType<VectorGlyphRun>().Single().Font;
        Assert.Same(a, b);
    }

    [Fact]
    public void A_glyph_placed_before_the_one_before_it_is_drawn_as_outlines()
    {
        byte[] pdf = Sans("BT /F1 24 Tf -30 Tc 120 50 Td (ABC) Tj ET\n");
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        Assert.Empty(Harness.All(page).OfType<VectorGlyphRun>());
        Assert.Single(Harness.All(page).OfType<VectorPath>());
    }

    [Fact]
    public void Negative_horizontal_scaling_is_drawn_as_outlines()
    {
        VectorPage page = Harness.AssertSameAsRaster(Sans("BT /F1 24 Tf -100 Tz 250 50 Td (Hello) Tj ET\n"), maxPixels: 40);
        Assert.Empty(Harness.All(page).OfType<VectorGlyphRun>());
    }

    [Fact]
    public void A_glyph_beyond_the_fonts_glyph_count_is_not_put_in_a_run()
    {
        // maxp says 40 glyphs; 'H' and most others map beyond that, so the run would name glyphs the font lacks.
        byte[] program = (byte[])Sfnt.Sans.Clone();
        int maxp = 0;
        int n = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(program.AsSpan(4));
        for (int i = 0; i < n; i++)
            if (System.Text.Encoding.ASCII.GetString(program, 12 + i * 16, 4) == "maxp")
                maxp = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(program.AsSpan(12 + i * 16 + 8));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(program.AsSpan(maxp + 4), 40);
        VectorPage page = Harness.Convert(Sans(Hello, program));
        Assert.Empty(Harness.All(page).OfType<VectorGlyphRun>());
        Assert.True(XpsWriter.CanWrite(page, out string? why), why);
    }

    // ------------------------------------------------------------------ outlines (C-5, D-419 2(ii))

    [Theory]
    [InlineData("name")]
    [InlineData("post")]
    [InlineData("cmap")]
    [InlineData("OS/2")]
    public void An_incomplete_truetype_program_is_drawn_as_outlines(string missing)
    {
        byte[] program = Sfnt.Without(Sfnt.Sans, missing);
        byte[] pdf = Sans(Hello, program);
        (VectorPage page, PdfVectorPageReport report) = Harness.ConvertWithReport(pdf);
        Assert.Empty(Harness.All(page).OfType<VectorGlyphRun>());
        Assert.Contains(PageConverter.OutlineNote, report.Approximations);
        Harness.AssertSameAsRaster(pdf, maxPixels: 100);
    }

    [Theory]
    [InlineData(0x0002, false)]
    [InlineData(0x0202, false)]
    [InlineData(0x0200, false)]
    [InlineData(0x0004, true)]
    [InlineData(0x0008, true)]
    [InlineData(0x0000, true)]
    public void Fs_type_decides_between_a_run_and_outlines(int fsType, bool run)
    {
        byte[] pdf = Sans(Hello, Sfnt.WithFsType(Sfnt.Sans, (ushort)fsType));
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        Assert.Equal(run, Harness.All(page).OfType<VectorGlyphRun>().Any());
    }

    [Fact]
    public void A_cff_font_is_drawn_as_outlines()
    {
        byte[] pdf = WithFont(p => p.OpenTypeCffFont(Sfnt.Cff), "BT /F1 40 Tf 20 40 Td (ABHWfix) Tj ET\n");
        (VectorPage page, PdfVectorPageReport report) = Harness.ConvertWithReport(pdf);
        Assert.Empty(Harness.All(page).OfType<VectorGlyphRun>());
        Assert.NotEmpty(Harness.All(page).OfType<VectorPath>());
        Assert.Contains(PageConverter.OutlineNote, report.Approximations);
        // The raster route draws glyphs from its glyph cache, whose placement differs from a filled path by a pixel row
        // along some horizontal edges.
        Harness.AssertSameAsRaster(pdf, maxPixels: 160);
    }

    // ------------------------------------------------------------------ fonts that are not embedded (D-419 1(b))

    [Theory]
    [InlineData("Helvetica")]
    [InlineData("Times-Roman")]
    [InlineData("Courier")]
    public void Standard_14_fonts_are_drawn_with_the_stand_in(string name)
    {
        byte[] pdf = WithFont(p => p.StandardFont(name), Hello);
        (VectorPage page, PdfVectorPageReport report) = Harness.ConvertWithReport(pdf);
        Assert.Contains(PageConverter.StandInNote, report.Approximations);
        Assert.Contains(PageConverter.OutlineNote, report.Approximations);
        Harness.AssertSameAsRaster(pdf, maxPixels: 40);
    }

    [Fact]
    public void Standard_14_with_scaling_and_rotation_matches()
        => Harness.AssertSameAsRaster(WithFont(p => p.StandardFont("Helvetica-Bold"),
            "q 0.9659 0.2588 -0.2588 0.9659 30 0 cm BT /F1 22 Tf 130 Tz 3 Ts 20 30 Td (Hello, World) Tj ET Q\n"), maxPixels: 40);

    [Theory]
    [InlineData("Arial", "TrueType", 32)]
    [InlineData("Verdana-Bold", "TrueType", 32)]
    [InlineData("Georgia", "TrueType", 34)]
    [InlineData("SomeFont", "Type1", 32)]
    public void Other_fonts_that_are_not_embedded_use_the_same_stand_in(string name, string subtype, int flags)
    {
        byte[] pdf = WithFont(p => p.StandardFont(name, subtype, flags), Hello);
        (VectorPage page, PdfVectorPageReport report) = Harness.ConvertWithReport(pdf);
        Assert.NotEmpty(Harness.All(page).OfType<VectorPath>());
        Assert.Contains(PageConverter.StandInNote, report.Approximations);
        Harness.AssertSameAsRaster(pdf, maxPixels: 100);
    }

    [Fact]
    public void A_character_the_stand_in_cannot_draw_goes_to_raster()
    {
        // Tamil KA through a Type 0 font that is not embedded: the raster route draws it from LiPi Sans Tamil.
        byte[] pdf = WithFont(p => p.Type0NotEmbedded("Latha", new Dictionary<int, int> { [1] = 0x0B95 }), "BT /F1 24 Tf 20 50 Td <0001> Tj ET\n");
        Assert.Equal("page 1: " + PageConverter.MissingStandInGlyphReason + ".", Harness.Refusal(pdf));
    }

    [Fact]
    public void Blank_characters_need_no_outline()
    {
        byte[] pdf = WithFont(p => p.Type0NotEmbedded("Latha", new Dictionary<int, int> { [1] = 0x0020, [2] = 0x00A0 }), "BT /F1 24 Tf 20 50 Td <00010002> Tj ET\n");
        Assert.Empty(Harness.All(Harness.Convert(pdf)).OfType<VectorPath>());
    }

    [Theory]
    [InlineData(" ", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("​", true)]
    [InlineData(" ", true)]
    [InlineData("a", false)]
    [InlineData("க", false)]
    public void Blank_means_white_space_or_format(string? text, bool blank)
        => Assert.Equal(blank, PageConverter.IsBlank(text));

    // ------------------------------------------------------------------ render modes (V-11)

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(6)]
    public void Stroked_text_goes_to_raster(int mode)
        => Assert.Equal("page 1: " + PageConverter.StrokedTextReason + ".", Harness.Refusal(Sans("BT /F1 24 Tf " + mode + " Tr 20 50 Td (Hello) Tj ET\n")));

    [Fact]
    public void Invisible_text_is_left_out()
        => Assert.Empty(Harness.Convert(Sans("BT /F1 24 Tf 3 Tr 20 50 Td (Hello) Tj ET\n")).Elements);

    [Fact]
    public void Clip_only_text_clips_what_follows()
    {
        VectorPage page = Harness.AssertSameAsRaster(Sans("q BT /F1 60 Tf 7 Tr 20 30 Td (Hello) Tj ET 0 0 1 rg 0 0 300 120 re f Q\n"), maxPixels: 40);
        Assert.Empty(Harness.All(page).OfType<VectorGlyphRun>());
    }

    [Fact]
    public void Fill_and_clip_text_paints_and_clips()
        => Harness.AssertSameAsRaster(Sans("q BT /F1 60 Tf 4 Tr 1 0 0 rg 20 30 Td (Hello) Tj ET 0 0 1 rg 0 0 300 60 re f Q\n"), maxPixels: 40);

    [Fact]
    public void A_standard_14_clip_matches()
        => Harness.AssertSameAsRaster(WithFont(p => p.StandardFont("Helvetica"), "q BT /F1 60 Tf 7 Tr 20 30 Td (Hello) Tj ET 0 0.5 0 rg 0 0 300 120 re f Q\n"), maxPixels: 40);

    // ------------------------------------------------------------------ Type 3 (V-12)

    private static byte[] Type3(string content)
    {
        var pdf = new TestPdf();
        int a = pdf.Stream("", "600 0 d0 0 0 m 500 0 l 250 700 l h f\n");
        int b = pdf.Stream("", "600 0 0 0 500 700 d1 50 50 400 600 re f\n");
        int font = pdf.Add("<< /Type /Font /Subtype /Type3 /FontBBox [0 0 600 700] /FontMatrix [0.001 0 0 0.001 0 0] " +
                           "/CharProcs << /a " + a + " 0 R /b " + b + " 0 R >> /Encoding << /Type /Encoding /Differences [65 /a /b] >> " +
                           "/FirstChar 65 /LastChar 66 /Widths [600 600] /Resources << >> >>");
        pdf.Page(300, 120, content, "/Font << /F1 " + font + " 0 R >>");
        return pdf.ToArray();
    }

    [Fact]
    public void Type_3_glyphs_match()
    {
        VectorPage page = Harness.AssertSameAsRaster(Type3("BT /F1 40 Tf 20 30 Td 1 0 0 rg (ABAB) Tj ET\n"), maxPixels: 40);
        Assert.Equal(4, Harness.All(page).OfType<VectorGroup>().Count(g => !g.Transform.IsIdentity && g != page.Elements[0]));
    }

    [Fact]
    public void Type_3_with_scaling_rise_and_rotation_matches()
        => Harness.AssertSameAsRaster(Type3("q 0.7071 0.7071 -0.7071 0.7071 120 0 cm BT /F1 30 Tf 150 Tz 5 Ts 0 0 1 rg 10 10 Td (ABBA) Tj ET Q\n"), maxPixels: 40);
}

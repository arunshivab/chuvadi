using System.Text;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Pdf.Vector.Tests;

/// <summary>Stage 3: images (V-13, D-391, D-419 2(iii)), checked against the raster route's own pixels.</summary>
public partial class ImageTests
{
    private static byte[] Bytes(params int[] v) => v.Select(x => (byte)x).ToArray();

    /// <summary>A page that draws image XObject /Im1 into the given rectangle (and any extra content after it).</summary>
    private static byte[] Page(Func<TestPdf, int> image, string place = "q 120 0 0 80 20 20 cm /Im1 Do Q\n", string extraResources = "", string before = "")
    {
        var pdf = new TestPdf();
        int id = image(pdf);
        pdf.Page(160, 120, before + place, "/XObject << /Im1 " + id + " 0 R >> " + extraResources);
        return pdf.ToArray();
    }

    private static int Raw(TestPdf pdf, int w, int h, string colourSpace, int bpc, byte[] data, string extra = "")
        => pdf.Stream("/Type /XObject /Subtype /Image /Width " + w + " /Height " + h + " /ColorSpace " + colourSpace +
                      " /BitsPerComponent " + bpc + " " + extra, data, deflate: true);

    private static readonly byte[] Rgb2x2 = Bytes(255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0);

    [Fact]
    public void An_rgb_image_matches()
    {
        VectorPage page = Harness.AssertSameAsRaster(Page(p => Raw(p, 2, 2, "/DeviceRGB", 8, Rgb2x2)), maxPixels: 40);
        VectorImageElement img = Harness.All(page).OfType<VectorImageElement>().Single();
        Assert.Equal(VectorImageFormat.Png, img.Image.Format);
        Assert.Equal(3, img.Image.Components);
        Assert.False(img.Image.HasAlpha);
    }

    [Fact]
    public void The_top_row_of_the_image_is_at_the_top()
    {
        Chuvadi.Pdf.Graphics.PixelBuffer b = Harness.Render(VectorPdf.Write(Harness.Convert(Page(p => Raw(p, 2, 2, "/DeviceRGB", 8, Rgb2x2)))));
        Assert.Equal((255, 0, 0), Harness.Pixel(b, 40, 40));   // first sample: top left
        Assert.Equal((0, 0, 255), Harness.Pixel(b, 40, 85));   // third sample: bottom left
    }

    [Fact]
    public void A_gray_image_becomes_a_one_channel_png()
    {
        VectorPage page = Harness.AssertSameAsRaster(Page(p => Raw(p, 4, 1, "/DeviceGray", 8, Bytes(0, 85, 170, 255))), maxPixels: 40);
        Assert.Equal(1, Harness.All(page).OfType<VectorImageElement>().Single().Image.Components);
    }

    [Fact]
    public void Decode_is_applied()
        => Harness.AssertSameAsRaster(Page(p => Raw(p, 4, 1, "/DeviceGray", 8, Bytes(0, 85, 170, 255), "/Decode [1 0]")), maxPixels: 40);

    [Fact]
    public void Indexed_8_bit_matches()
        => Harness.AssertSameAsRaster(Page(p => Raw(p, 3, 1, "[/Indexed /DeviceRGB 2 <FF000000FF000000FF>]", 8, Bytes(0, 1, 2))), maxPixels: 40);

    [Fact]
    public void Indexed_4_bit_matches()
        => Harness.AssertSameAsRaster(Page(p => Raw(p, 4, 1, "[/Indexed /DeviceRGB 3 <FF000000FF000000FFFFFF00>]", 4, Bytes(0x01, 0x23))), maxPixels: 40);

    [Fact]
    public void One_bit_gray_matches()
        => Harness.AssertSameAsRaster(Page(p => Raw(p, 8, 2, "/DeviceGray", 1, Bytes(0b10110010, 0b01001101))), maxPixels: 40);

    [Fact]
    public void Cmyk_images_match()
        => Harness.AssertSameAsRaster(Page(p => Raw(p, 2, 1, "/DeviceCMYK", 8, Bytes(0, 255, 255, 0, 255, 0, 0, 51))), maxPixels: 40);

    [Fact]
    public void An_icc_based_gray_image_matches_and_is_noted()
    {
        byte[] pdf = Page(p =>
        {
            int icc = p.Stream("/N 1", new byte[128]);
            return Raw(p, 4, 1, "[/ICCBased " + icc + " 0 R]", 8, Bytes(0, 85, 170, 255));
        });
        (_, PdfVectorPageReport report) = Harness.ConvertWithReport(pdf);
        Assert.Contains(PageConverter.IccNote, report.Approximations);
        Harness.AssertSameAsRaster(pdf, maxPixels: 40);
    }

    [Fact]
    public void A_soft_mask_becomes_alpha()
    {
        byte[] pdf = Page(p =>
        {
            int mask = Raw(p, 2, 2, "/DeviceGray", 8, Bytes(255, 128, 64, 0));
            return Raw(p, 2, 2, "/DeviceRGB", 8, Rgb2x2, "/SMask " + mask + " 0 R");
        }, before: "0 0.5 0 rg 0 0 160 120 re f\n");
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        VectorImage image = Harness.All(page).OfType<VectorImageElement>().Single().Image;
        Assert.True(image.HasAlpha);
    }

    [Fact]
    public void A_colour_key_mask_matches()
        => Harness.AssertSameAsRaster(Page(p => Raw(p, 2, 2, "/DeviceRGB", 8, Rgb2x2, "/Mask [255 255 0 0 0 0]"),
            before: "0 0.5 0 rg 0 0 160 120 re f\n"), maxPixels: 40);

    [Fact]
    public void A_stencil_mask_paints_the_fill_colour()
    {
        byte[] pdf = Page(p => p.Stream("/Type /XObject /Subtype /Image /Width 8 /Height 2 /ImageMask true /BitsPerComponent 1",
            Bytes(0b10110010, 0b01001101)), place: "1 0 0 rg q 120 0 0 80 20 20 cm /Im1 Do Q 0 0 1 rg q 60 0 0 40 90 70 cm /Im1 Do Q\n");
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        VectorImageElement[] images = Harness.All(page).OfType<VectorImageElement>().ToArray();
        Assert.Equal(2, images.Length);
        Assert.NotSame(images[0].Image, images[1].Image); // two colours: not shared
    }

    [Fact]
    public void An_inline_image_matches()
        => Harness.AssertSameAsRaster(Page(_ => 0, place: "q 120 0 0 80 20 20 cm BI /W 2 /H 2 /CS /RGB /BPC 8 ID " +
            Encoding.Latin1.GetString(Rgb2x2) + "\nEI Q\n"), maxPixels: 40);

    [Fact]
    public void A_skewed_and_clipped_image_matches()
        => Harness.AssertSameAsRaster(Page(p => Raw(p, 2, 2, "/DeviceRGB", 8, Rgb2x2),
            place: "q 30 20 100 80 re W n q 100 10 30 70 10 20 cm /Im1 Do Q Q\n"), maxPixels: 40);

    [Fact]
    public void Constant_alpha_is_the_element_opacity()
    {
        byte[] pdf = Page(p => Raw(p, 2, 2, "/DeviceRGB", 8, Rgb2x2), place: "/A gs q 120 0 0 80 20 20 cm /Im1 Do Q\n",
            extraResources: "/ExtGState << /A << /ca 0.5 >> >>", before: "0 0 0 rg 0 50 160 20 re f\n");
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        Assert.Equal(0.5, Harness.All(page).OfType<VectorImageElement>().Single().Opacity, 9);
    }

    [Fact]
    public void An_image_drawn_twice_is_stored_once()
    {
        VectorPage page = Harness.Convert(Page(p => Raw(p, 2, 2, "/DeviceRGB", 8, Rgb2x2),
            place: "q 50 0 0 50 10 10 cm /Im1 Do Q q 50 0 0 50 90 60 cm /Im1 Do Q\n"));
        VectorImageElement[] images = Harness.All(page).OfType<VectorImageElement>().ToArray();
        Assert.Same(images[0].Image, images[1].Image);
    }

    [Theory]
    [InlineData("gray8x8.jpg", "/DeviceGray", 8, 8, 1)]
    [InlineData("rgb16x8.jpg", "/DeviceRGB", 16, 8, 3)]
    public void A_plain_jpeg_passes_through_unchanged(string file, string cs, int w, int h, int components)
    {
        byte[] jpeg = Sfnt.Fixture(file);
        byte[] pdf = Page(p => p.Stream("/Type /XObject /Subtype /Image /Width " + w + " /Height " + h + " /ColorSpace " + cs +
                                         " /BitsPerComponent 8 /Filter /DCTDecode", jpeg));
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        VectorImage image = Harness.All(page).OfType<VectorImageElement>().Single().Image;
        Assert.Equal(VectorImageFormat.Jpeg, image.Format);
        Assert.Equal(jpeg, image.Data);
        Assert.Equal(components, image.Components);
    }

    [Fact]
    public void A_jpeg_with_decode_becomes_png()
    {
        byte[] jpeg = Sfnt.Fixture("gray8x8.jpg");
        byte[] pdf = Page(p => p.Stream("/Type /XObject /Subtype /Image /Width 8 /Height 8 /ColorSpace /DeviceGray /BitsPerComponent 8 " +
                                         "/Decode [1 0] /Filter /DCTDecode", jpeg));
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        Assert.Equal(VectorImageFormat.Png, Harness.All(page).OfType<VectorImageElement>().Single().Image.Format);
    }

    [Fact]
    public void A_jpeg_with_a_soft_mask_becomes_png()
    {
        byte[] jpeg = Sfnt.Fixture("rgb16x8.jpg");
        byte[] pdf = Page(p =>
        {
            int mask = Raw(p, 2, 1, "/DeviceGray", 8, Bytes(255, 60));
            return p.Stream("/Type /XObject /Subtype /Image /Width 16 /Height 8 /ColorSpace /DeviceRGB /BitsPerComponent 8 " +
                            "/SMask " + mask + " 0 R /Filter /DCTDecode", jpeg);
        }, before: "0 0 0 rg 0 0 160 120 re f\n");
        VectorPage page = Harness.AssertSameAsRaster(pdf, maxPixels: 40);
        VectorImage image = Harness.All(page).OfType<VectorImageElement>().Single().Image;
        Assert.Equal(VectorImageFormat.Png, image.Format);
        Assert.True(image.HasAlpha);
    }

    [Fact]
    public void An_image_the_raster_route_leaves_out_is_left_out_and_noted()
    {
        byte[] pdf = Page(p => Raw(p, 2, 1, "/DeviceGray", 16, Bytes(0, 0, 255, 255)), before: "0 0 1 rg 0 0 10 10 re f\n");
        (VectorPage page, PdfVectorPageReport report) = Harness.ConvertWithReport(pdf);
        Assert.Empty(Harness.All(page).OfType<VectorImageElement>());
        Assert.Contains(PageConverter.ImageLeftOutNote, report.Approximations);
        Assert.True(report.IsVector);
        Harness.AssertSameAsRaster(pdf, maxPixels: 40);
    }

    [Fact]
    public void A_singular_image_placement_paints_nothing()
        => Assert.Empty(Harness.All(Harness.Convert(Page(p => Raw(p, 2, 2, "/DeviceRGB", 8, Rgb2x2), place: "q 0 0 0 0 20 20 cm /Im1 Do Q\n"))).OfType<VectorImageElement>());

    [Fact]
    public void Image_pages_pass_the_xps_check()
    {
        VectorPage page = Harness.Convert(Page(p =>
        {
            int mask = Raw(p, 2, 2, "/DeviceGray", 8, Bytes(255, 128, 64, 0));
            return Raw(p, 2, 2, "/DeviceRGB", 8, Rgb2x2, "/SMask " + mask + " 0 R");
        }));
        Assert.True(XpsWriter.CanWrite(page, out string? why), why);
    }
}

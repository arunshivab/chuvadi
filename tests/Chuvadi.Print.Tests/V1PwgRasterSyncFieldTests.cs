using System.Text;
using Chuvadi.Print.Ipp;

namespace Chuvadi.Print.Tests;

// 1.0.0 r18 (D-864): PWG 5102.4 §4.3.2.1 requires bytes 0-63 of every page header to hold "PwgRaster", NUL-padded.
// Without it CUPS 2.4.7 takes the stream for CUPS Raster and its filters fail (IppServer's real-queue run, D-852).
public class PwgRasterSyncFieldTests
{
    private static readonly byte[] Expected = Encoding.ASCII.GetBytes("PwgRaster").Concat(new byte[64 - 9]).ToArray();

    [Theory]
    [InlineData(PwgColorSpace.Black1)]
    [InlineData(PwgColorSpace.SGray8)]
    [InlineData(PwgColorSpace.SRgb8)]
    public void Every_page_header_the_writer_writes_starts_with_PwgRaster(PwgColorSpace space)
    {
        var header = new PwgPageHeader { ColorSpace = space, Width = 8, Height = 2, PageWidthPoints = 6, PageHeightPoints = 2 };
        var ms = new MemoryStream();
        var writer = new PwgRasterWriter(ms);
        byte[] line = new byte[header.BytesPerLine];
        for (int page = 0; page < 2; page++)
        {
            writer.BeginPage(header);
            for (int y = 0; y < header.Height; y++) writer.WriteLine(line);
            writer.EndPage();
        }
        byte[] stream = ms.ToArray();
        Assert.Equal("RaS2"u8.ToArray(), stream[..4]);
        int first = 4;
        Assert.Equal(Expected, stream[first..(first + 64)]);
        // The two pages are identical, so the second header starts halfway through what follows the sync word.
        Assert.Equal(0, (stream.Length - 4) % 2);
        int second = 4 + (stream.Length - 4) / 2;
        Assert.Equal(Expected, stream[second..(second + 64)]);
        // The next field, MediaColor, stays empty.
        Assert.All(stream[(first + 64)..(first + 128)], b => Assert.Equal(0, b));
    }

    [Fact]
    public void The_encoded_header_carries_the_field_whatever_else_is_set()
    {
        byte[] h = new PwgPageHeader { Width = 1, Height = 1, MediaType = "stationery", PageSizeName = "iso_a4_210x297mm" }.Encode();
        Assert.Equal(Expected, h[..64]);
    }

    [Fact]
    public void A_stream_the_writer_wrote_still_reads_back()
    {
        var header = new PwgPageHeader { ColorSpace = PwgColorSpace.SGray8, Width = 4, Height = 1, PageSizeName = "na_letter_8.5x11in" };
        var ms = new MemoryStream();
        var writer = new PwgRasterWriter(ms);
        writer.BeginPage(header);
        writer.WriteLine(new byte[] { 0, 64, 128, 255 });
        writer.EndPage();
        ms.Position = 0;
        var page = new PwgRasterReader(ms).ReadPage();
        Assert.NotNull(page);
        Assert.Equal("na_letter_8.5x11in", page!.Value.Header.PageSizeName);
        Assert.Equal(new byte[] { 0, 64, 128, 255 }, page.Value.Pixels);
    }
}

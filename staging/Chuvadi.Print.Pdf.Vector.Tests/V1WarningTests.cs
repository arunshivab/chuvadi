using System.Buffers.Binary;

namespace Chuvadi.Print.Pdf.Vector.Tests;

/// <summary>1.0.0, D-514: a page's approximations as print warnings (PR-04), and glyphs that must not vanish (PR-05).</summary>
public partial class TextTests
{
    [Fact]
    public void A_visible_character_whose_embedded_glyph_has_no_outline_is_reported_left_out()
    {
        int w = Sfnt.Glyph(Sfnt.Sans, 'W').Gid;
        // Outline path (no name table), with the W's glyph emptied. The raster route leaves the W out too (D-514: measured,
        // 1738 dark pixels against 2188 for the whole font), so the page stays in vectors, the same as raster, with a note.
        byte[] pdf = Sans(Hello, V1Sfnt.WithEmptyGlyph(Sfnt.Without(Sfnt.Sans, "name"), w));
        Harness.AssertSameAsRaster(pdf, maxPixels: 100);
        (VectorPage _, PdfVectorPageReport report) = Harness.ConvertWithReport(pdf);
        Assert.Contains(PageConverter.GlyphLeftOutNote, report.Approximations);
        using PdfVectorDocument doc = Harness.Open(pdf);
        doc.GetPage(1, CancellationToken.None);
        Assert.Contains(doc.GetPageWarnings(1), x => x.Code == PrintWarningCode.ContentLeftOut && x.Message == PageConverter.GlyphLeftOutNote);
    }

    [Fact]
    public void A_blank_character_with_an_empty_glyph_is_not_reported()
    {
        // "Hello, World" has a space, whose glyph has no outline.
        (VectorPage _, PdfVectorPageReport report) = Harness.ConvertWithReport(Sans(Hello, Sfnt.Without(Sfnt.Sans, "name")));
        Assert.True(report.IsVector);
        Assert.DoesNotContain(PageConverter.GlyphLeftOutNote, report.Approximations);
    }

    [Fact]
    public void Approximations_become_content_approximated_warnings()
    {
        using PdfVectorDocument doc = Harness.Open(Sans(Hello, Sfnt.Without(Sfnt.Sans, "name")));
        Assert.Empty(doc.GetPageWarnings(1));
        doc.GetPage(1, CancellationToken.None);
        PrintWarning only = Assert.Single(((IVectorDocument)doc).GetPageWarnings(1));
        Assert.Equal(PrintWarningCode.ContentApproximated, only.Code);
        Assert.Equal(PageConverter.OutlineNote, only.Message);
        Assert.Empty(doc.GetPageWarnings(2));
    }
}

public partial class ImageTests
{
    [Fact]
    public void An_image_left_out_is_a_content_left_out_warning()
    {
        byte[] pdf = Page(p => Raw(p, 2, 1, "/DeviceGray", 16, Bytes(0, 0, 255, 255)), before: "0 0 1 rg 0 0 10 10 re f\n");
        using PdfVectorDocument doc = Harness.Open(pdf);
        doc.GetPage(1, CancellationToken.None);
        PrintWarning left = Assert.Single(doc.GetPageWarnings(1), w => w.Code == PrintWarningCode.ContentLeftOut);
        Assert.Equal(PageConverter.ImageLeftOutNote, left.Message);
        Assert.Equal(PrintWarningSeverity.ContentLoss, left.Severity);
    }
}

internal static class V1Sfnt
{
    /// <summary>A copy of a TrueType font whose glyph <paramref name="gid"/> has no data (loca[gid + 1] = loca[gid]).</summary>
    public static byte[] WithEmptyGlyph(byte[] font, int gid)
    {
        byte[] copy = (byte[])font.Clone();
        int head = Offset(copy, "head"), loca = Offset(copy, "loca");
        bool longOffsets = BinaryPrimitives.ReadInt16BigEndian(copy.AsSpan(head + 50)) == 1;
        if (longOffsets)
            BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(loca + (gid + 1) * 4), BinaryPrimitives.ReadUInt32BigEndian(copy.AsSpan(loca + gid * 4)));
        else
            BinaryPrimitives.WriteUInt16BigEndian(copy.AsSpan(loca + (gid + 1) * 2), BinaryPrimitives.ReadUInt16BigEndian(copy.AsSpan(loca + gid * 2)));
        return copy;
    }

    private static int Offset(byte[] font, string tag)
    {
        int n = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < n; i++)
        {
            int rec = 12 + i * 16;
            if (System.Text.Encoding.ASCII.GetString(font, rec, 4) == tag) return (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(rec + 8));
        }
        throw new InvalidDataException("No " + tag + " table.");
    }
}

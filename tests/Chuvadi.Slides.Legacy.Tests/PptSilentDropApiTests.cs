using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>D-505 for .ppt: typed checks of the new API. On 9d6bafd this file does not compile, because the API is new;
/// PptSilentDropTests holds the same behaviour as tests that compile there and fail.</summary>
public class PptSilentDropApiTests
{
    private static Presentation Probe(string name)
        => LegacySlides.Load(new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Probes", "D505", name)), false));

    [Fact]
    public void Washout_values_are_carried_as_stored()
    {
        using Presentation p = Probe("PS03-picture-washout.ppt");
        PictureShape pic = p.Slides[0].Shapes.OfType<PictureShape>().Single();
        // pictureContrast 0x4CCC and pictureBrightness 0x596A, as the file stores them ([MS-ODRAW] §2.3.23).
        Assert.Equal(new[] { "ppt:pictureContrast", "ppt:pictureBrightness" }, pic.Adjustments.Select(a => a.Name));
        Assert.Equal("19660", pic.Adjustments[0].Values["value"]);
        Assert.Equal("22890", pic.Adjustments[1].Values["value"]);
    }

    [Fact]
    public void Greyscale_bit_is_carried()
    {
        using Presentation p = Probe("PS04-picture-grayscale.ppt");
        PictureShape pic = p.Slides[0].Shapes.OfType<PictureShape>().Single();
        Assert.Equal("ppt:pictureGray", Assert.Single(pic.Adjustments).Name);
    }

    [Fact]
    public void Transparent_colour_is_carried_with_its_stored_value()
    {
        var (stream, dg, _) = PptPictureTests.Pictures();
        byte[] pic = Shape(75, 1025, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt((0x4104, 1), (0x0107, 0x00FFFFFF)));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { pic } } }, docExtras: new[] { dg }, pictures: stream));
        PictureAdjustment a = Assert.Single(((PictureShape)p.Slides[0].Shapes[0]).Adjustments);
        Assert.Equal("ppt:pictureTransparent", a.Name);
        Assert.Equal("00FFFFFF", a.Values["value"]);
        Assert.Equal("#FFFFFF", Assert.Single(a.Colors).ToHex());
    }

    [Fact]
    public void Text_shadow_and_emboss_bits_are_carried()
    {
        byte[] cf = Concat(U32((1u << 4) | (1u << 9)), BitConverter.GetBytes((ushort)((1 << 4) | (1 << 9))));
        const string text = "Raised";
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288),
            textbox: Textbox(TextHeader(4), TextChars(text), StyleRuns(text.Length, U32(0), (text.Length + 1, cf))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }));
        TextFont f = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs[0].Font;
        Assert.True(f.Shadow);
        Assert.True(f.Emboss);
    }

    [Fact]
    public void Pattern_bitmap_is_the_stored_picture()
    {
        var (stream, dg, _) = PptPictureTests.Pictures();
        byte[] shape = Shape(1, 1030, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt((0x0180, 1), (0x4186, 1)));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { shape } } }, docExtras: new[] { dg }, pictures: stream));
        var fill = Assert.IsType<PatternFill>(((AutoShape)p.Slides[0].Shapes[0]).Fill);
        Assert.Equal("ppt-pattern", fill.Pattern);
        Assert.NotNull(fill.Image);
        Assert.Equal(ImageType.Png, fill.Image!.Type);
    }

    [Fact]
    public void Shadow_warning_carries_its_feature()
    {
        using Presentation p = Probe("PS01-shape-effects.ppt");
        SlidesWarning w = Assert.Single(p.Warnings, w => w.Feature == SlidesWarningFeatures.ShapeEffect);
        Assert.Equal(0, w.SlideIndex);
    }
}

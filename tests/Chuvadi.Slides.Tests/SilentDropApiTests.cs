using System.Text;
using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// D-505: typed checks of the API the silent-drop fixes add (SlidesWarning.Feature, PictureShape.Adjustments,
/// TextFont.Outline/Shadow/Emboss, Presentation.EmbeddedFonts, PatternFill.Image, TextExtractOptions.IncludeAltText).
/// On 9d6bafd this file does not compile, because the API is new; SilentDropTests holds the same behaviour as tests
/// that compile there and fail.
/// </summary>
public class SilentDropApiTests
{
    private static Presentation Probe(string name)
        => Presentation.Load(new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Probes", "D505", name)), false));

    private static T Named<T>(Presentation p, string name) where T : SlideShape
        => p.Slides.SelectMany(s => s.Shapes).OfType<T>().Single(s => s.Name == name);

    [Fact]
    public void Washout_is_carried_as_stored()
    {
        using Presentation p = Probe("PS03-picture-washout.pptx");
        PictureAdjustment a = Assert.Single(Named<PictureShape>(p, "Watermark").Adjustments);
        Assert.Equal("lum", a.Name);
        Assert.Equal("70000", a.Values["bright"]);
        Assert.Equal("-70000", a.Values["contrast"]);
        Assert.Empty(a.Colors);
        Assert.DoesNotContain(p.Warnings, w => w.Feature == SlidesWarningFeatures.PictureAdjustment);
    }

    [Fact]
    public void Greyscale_and_colour_change_are_carried()
    {
        using Presentation g = Probe("PS04-picture-grayscale.pptx");
        Assert.Equal("grayscl", Assert.Single(Named<PictureShape>(g, "Gray").Adjustments).Name);

        using Presentation c = Probe("PS05-picture-clrchange.pptx");
        PictureAdjustment a = Assert.Single(Named<PictureShape>(c, "Transparent").Adjustments);
        Assert.Equal("clrChange", a.Name);
        Assert.Equal(2, a.Colors.Count);
        Assert.Equal("#FF0000", a.Colors[0].ToHex());
        Assert.Equal(255, a.Colors[0].A);
        Assert.Equal(0, a.Colors[1].A);   // clrTo: the same red, alpha 0
    }

    [Fact]
    public void Hollow_text_has_its_outline()
    {
        using Presentation p = Probe("PS06-hollow-text.pptx");
        TextFont f = Named<AutoShape>(p, "Hollow").Text!.Paragraphs[0].Runs[0].Font;
        Assert.IsType<NoFill>(f.Fill);
        Assert.NotNull(f.Outline);
        Assert.Equal(12700, f.Outline!.Width);
        Assert.Equal("#FF0000", Assert.IsType<SolidFill>(f.Outline.Fill).Color.ToHex());
        Assert.False(f.Shadow);
    }

    [Fact]
    public void Embedded_font_is_exposed_with_its_bytes()
    {
        using Presentation p = Probe("PS07-embedded-font.pptx");
        EmbeddedFont f = Assert.Single(p.EmbeddedFonts);
        Assert.Equal("ProbeFont", f.Typeface);
        Assert.Equal(EmbeddedFontStyle.Regular, f.Style);
        Assert.Equal("application/x-fontdata", f.ContentType);
        Assert.Equal("ppt/fonts/font1.fntdata", f.PartName);
        Assert.Equal(16, f.Length);
        Assert.Equal("PROBE-FONT-BYTES", Encoding.ASCII.GetString(f.ReadAllBytes()));
        Assert.DoesNotContain(p.Warnings, w => w.Feature == SlidesWarningFeatures.EmbeddedFont);
    }

    [Fact]
    public void Shape_effects_warn_once_per_slide_with_their_feature()
    {
        using Presentation p = Probe("PS01-shape-effects.pptx");
        SlidesWarning w = Assert.Single(p.Warnings, w => w.Feature == SlidesWarningFeatures.ShapeEffect);
        Assert.Equal(SlidesWarningCode.ContentNotDrawn, w.Code);
        Assert.Equal(0, w.SlideIndex);
        using Presentation q = Probe("PS02-shape-3d.pptx");
        Assert.Single(q.Warnings, w => w.Feature == SlidesWarningFeatures.ThreeD);
    }

    [Fact]
    public void Run_shadow_is_flagged_and_its_details_reported()
    {
        string para = "<a:p><a:r><a:rPr lang=\"en-US\"><a:effectLst><a:outerShdw blurRad=\"38100\" dist=\"38100\" dir=\"2700000\"><a:srgbClr val=\"000000\"/></a:outerShdw></a:effectLst></a:rPr><a:t>x</a:t></a:r></a:p>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, para)).Load();
        Assert.True(((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs[0].Font.Shadow);
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.TextEffect && w.SlideIndex == 0);
    }

    [Fact]
    public void Odp_picture_adjustments_opacity_and_crop()
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:luminance=\"10%\" draw:contrast=\"-20%\" "
                + "draw:color-mode=\"greyscale\" draw:image-opacity=\"60%\" fo:clip=\"rect(0cm, 0cm, 1cm, 0cm)\"/></style:style>",
        };
        string frame = "<draw:frame draw:style-name=\"gr1\" draw:name=\"Pic\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"3cm\">"
            + "<draw:image xlink:href=\"Pictures/a.png\"/></draw:frame>";
        using Presentation p = b.Page(frame).File("Pictures/a.png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }).Load();
        var pic = (PictureShape)p.Slides[0].Shapes[0];
        Assert.Equal(new[] { "odf:luminance", "odf:contrast", "odf:color-mode" }, pic.Adjustments.Select(a => a.Name));
        Assert.Equal("10%", pic.Adjustments[0].Values["value"]);
        Assert.Equal("-20%", pic.Adjustments[1].Values["value"]);
        Assert.Equal("greyscale", pic.Adjustments[2].Values["value"]);
        Assert.Equal(60, pic.AlphaPercent);
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.PictureAdjustment && w.Message.Contains("fo:clip", StringComparison.Ordinal));
    }

    [Fact]
    public void Odp_text_shadow_relief_and_outline()
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:text-shadow=\"1pt 1pt\" style:font-relief=\"embossed\"/></style:style>"
                + "<style:style style:name=\"T2\" style:family=\"text\"><style:text-properties style:text-outline=\"true\"/></style:style>",
        };
        string frame = "<draw:frame svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"10cm\" svg:height=\"3cm\"><draw:text-box><text:p>"
            + "<text:span text:style-name=\"T1\">a</text:span><text:span text:style-name=\"T2\">b</text:span></text:p></draw:text-box></draw:frame>";
        using Presentation p = b.Page(frame).Load();
        var runs = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs;
        Assert.True(runs[0].Font.Shadow);
        Assert.True(runs[0].Font.Emboss);
        Assert.False(runs[1].Font.Shadow);
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.TextOutline && w.SlideIndex == 0);
    }

    [Fact]
    public void Odp_embedded_font_is_exposed_and_an_outside_one_reported()
    {
        var b = new OdpBuilder
        {
            FontFaceDecls = "<style:font-face style:name=\"Brand\" svg:font-family=\"Brand Sans\" svg:font-weight=\"bold\">"
                + "<svg:font-face-src><svg:font-face-uri xlink:href=\"Fonts/brand-bold.ttf\" xlink:type=\"simple\"><svg:font-face-format svg:string=\"truetype\"/></svg:font-face-uri>"
                + "<svg:font-face-uri xlink:href=\"https://example.com/brand.ttf\" xlink:type=\"simple\"/></svg:font-face-src></style:font-face>",
        };
        using Presentation p = b.Page("").File("Fonts/brand-bold.ttf", Encoding.ASCII.GetBytes("FONT")).Load();
        EmbeddedFont f = Assert.Single(p.EmbeddedFonts);
        Assert.Equal("Brand Sans", f.Typeface);
        Assert.Equal(EmbeddedFontStyle.Bold, f.Style);
        Assert.Equal("truetype", f.ContentType);
        Assert.Equal("FONT", Encoding.ASCII.GetString(f.ReadAllBytes()));
        Assert.Contains(p.ActiveContent.ExternalReferences, r => r.Target == "https://example.com/brand.ttf");
    }

    [Fact]
    public void Extract_text_alt_text_lines()
    {
        string pic = "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"Logo\" descr=\"Company  logo\" title=\"Logo title\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>"
            + "<p:blipFill><a:blip/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100\" cy=\"100\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";
        using Presentation p = new DeckBuilder().Slide(pic).Load();
        Assert.Equal("Slide 1\nTitle: Logo title\nAlt text: Company  logo\n", p.ExtractText(new TextExtractOptions { IncludeAltText = true }));
        Assert.Equal("Slide 1\n", p.ExtractText());
    }

    [Fact]
    public void Feature_keys_are_stable()
    {
        Assert.Equal("picture-adjustment", SlidesWarningFeatures.PictureAdjustment);
        Assert.Equal("shape-effect", SlidesWarningFeatures.ShapeEffect);
        Assert.Equal("3d", SlidesWarningFeatures.ThreeD);
        Assert.Equal("out-of-range", SlidesWarningFeatures.OutOfRange);
        Assert.Equal("unknown-content", SlidesWarningFeatures.UnknownContent);
    }
}

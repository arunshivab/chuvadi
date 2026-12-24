using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// D-505: content the readers see must be in the model or in <see cref="Presentation.Warnings"/>; nothing is dropped
/// silently. Each test is named after its plan item (F-numbers in slides-d505-fix-plan-2026-12-14.md) and the
/// auditor's finding (SL-nn) or the self-inventory item (G-nn). Every test here FAILS on 9d6bafd; that is the point.
/// The probe decks in Probes/D505 are auditor 2's, unchanged (kit deea14d2…, hashes in Probes/D505/SOURCE.md).
/// </summary>
public class SilentDropTests
{
    private static Presentation Probe(string name)
        => Presentation.Load(new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Probes", "D505", name)), false));

    private static IEnumerable<SlideShape> All(IEnumerable<SlideShape> shapes)
    {
        foreach (SlideShape s in shapes)
        {
            yield return s;
            if (s is GroupShape g)
                foreach (SlideShape c in All(g.Children)) yield return c;
        }
    }

    private static T Named<T>(Presentation p, string name) where T : SlideShape
        => p.Slides.SelectMany(s => All(s.Shapes)).OfType<T>().Single(s => s.Name == name);

    [Theory]
    [InlineData("PS03-picture-washout.pptx", "Watermark")]
    [InlineData("PS04-picture-grayscale.pptx", "Gray")]
    [InlineData("PS05-picture-clrchange.pptx", "Transparent")]
    public void F1_SL01_picture_adjustment_is_carried_or_reported(string file, string shape)
    {
        using Presentation p = Probe(file);
        PictureShape pic = Named<PictureShape>(p, shape);
        Assert.True(D505.Carries(pic, "Adjustments") || D505.Reported(p, 0, SlidesWarningCode.ContentNotDrawn, D505.PictureAdjustment),
            $"{file}: the picture adjustment is neither in the model nor reported.");
    }

    [Fact]
    public void F2_SL02_hollow_text_is_drawable_from_the_model_or_reported()
    {
        using Presentation p = Probe("PS06-hollow-text.pptx");
        TextFont font = Named<AutoShape>(p, "Hollow").Text!.Paragraphs[0].Runs[0].Font;
        Assert.IsType<NoFill>(font.Fill);   // as stored: the run has no fill
        Assert.True(D505.Carries(font, "Outline") || D505.Reported(p, 0, SlidesWarningCode.ContentNotDrawn, D505.TextOutline),
            "The run has no fill and a 1 pt outline; the model must carry the outline (or report it), or nothing is drawn.");
    }

    [Theory]
    [InlineData("PS01-shape-effects.pptx", "Shadowed")]
    [InlineData("PS02-shape-3d.pptx", "Bevelled")]
    public void F4_SL03_shape_effects_are_reported(string file, string shape)
    {
        using Presentation p = Probe(file);
        AutoShape s = Named<AutoShape>(p, shape);
        Assert.True(D505.Carries(s, "Effects") || D505.Reported(p, 0, SlidesWarningCode.ContentNotDrawn, file.StartsWith("PS02", StringComparison.Ordinal) ? D505.ThreeD : D505.ShapeEffect),
            $"{file}: the shape's effects are neither in the model nor reported.");
    }

    [Fact]
    public void F5_SL04_embedded_font_is_exposed_or_reported()
    {
        using Presentation p = Probe("PS07-embedded-font.pptx");
        Assert.True(D505.Carries(p, "EmbeddedFonts") || D505.Reported(p, null, SlidesWarningCode.ContentNotDrawn, D505.EmbeddedFont),
            "The deck embeds 'ProbeFont'; the model must expose it (or report it).");
    }

    [Fact]
    public void F6_SL05_odp_3d_scene_is_an_unsupported_shape_with_a_warning()
    {
        using Presentation p = Probe("PO01-3d-scene.odp");
        Assert.Contains(All(p.Slides[0].Shapes), s => s is UnsupportedShape { Kind: UnsupportedKind.Model3D });
        Assert.True(D505.Reported(p, 0, SlidesWarningCode.ContentNotDrawn, D505.ThreeD));
    }

    [Fact]
    public void F7_SL06_odp_floating_frame_is_an_unsupported_shape_with_a_warning()
    {
        using Presentation p = Probe("PO02-floating-frame.odp");
        Assert.Contains(All(p.Slides[0].Shapes), s => s is UnsupportedShape);
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn && w.SlideIndex == 0);
    }

    [Fact]
    public void F7_G5_odp_applet_frame_is_an_unsupported_shape_with_a_warning()
    {
        string frame = "<draw:frame draw:name=\"Applet\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"3cm\">"
            + "<draw:applet draw:code=\"Example.class\"/></draw:frame>";
        using Presentation p = new OdpBuilder().Page(frame).Load();
        Assert.Contains(p.Slides[0].Shapes, s => s is UnsupportedShape { Name: "Applet" });
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn && w.SlideIndex == 0);
    }

    [Fact]
    public void F10_G4_odp_inline_annotation_is_a_comment_and_a_footnote_is_reported()
    {
        string frame = "<draw:frame svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"10cm\" svg:height=\"3cm\"><draw:text-box><text:p>Body"
            + "<office:annotation><dc:creator>Jane Example</dc:creator><text:p>Check this</text:p></office:annotation>"
            + "<text:note text:note-class=\"footnote\"><text:note-citation>1</text:note-citation><text:note-body><text:p>A  note</text:p></text:note-body></text:note>"
            + "</text:p></draw:text-box></draw:frame>";
        using Presentation p = new OdpBuilder().Page(frame).Load();
        Assert.Contains(p.Slides[0].Comments, c => c.Text == "Check this" && c.Author == "Jane Example");
        Assert.True(D505.Reported(p, 0, SlidesWarningCode.ContentNotDrawn, D505.Footnote), "The footnote's text is dropped without a warning.");
    }

    [Fact]
    public void F8_SL07_extract_text_can_include_alt_text()
    {
        // The option does not exist on 9d6bafd (Rule 5: IncludeAltText, default off). Set through reflection so this
        // file compiles before and after; the test fails until the option exists and works.
        string pic = "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"Logo\" descr=\"Company  logo\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>"
            + "<p:blipFill><a:blip/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100\" cy=\"100\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";
        using Presentation p = new DeckBuilder().Slide(pic).Load();
        var o = new TextExtractOptions();
        var option = typeof(TextExtractOptions).GetProperty("IncludeAltText");
        Assert.NotNull(option);
        option!.SetValue(o, true);
        Assert.Contains("Company  logo", p.ExtractText(o), StringComparison.Ordinal);
        Assert.DoesNotContain("Company  logo", p.ExtractText(), StringComparison.Ordinal);   // default unchanged
    }

    [Fact]
    public void F9_G12_extract_text_keeps_a_cell_paragraph_break()
    {
        string tbl = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"T\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"200\" cy=\"100\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">"
            + "<a:tbl><a:tblGrid><a:gridCol w=\"100\"/><a:gridCol w=\"100\"/></a:tblGrid><a:tr h=\"100\">"
            + "<a:tc><a:txBody><a:bodyPr/><a:p><a:r><a:t>a</a:t></a:r></a:p><a:p><a:r><a:t>b</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc>"
            + "<a:tc><a:txBody><a:bodyPr/><a:p><a:r><a:t>c</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        using Presentation p = new DeckBuilder().Slide(tbl).Load();
        Assert.Contains("a\vb\tc\n", p.ExtractText(), StringComparison.Ordinal);
    }

    [Fact]
    public void F13_G2_animations_and_transitions_are_reported_once()
    {
        string timing = "<p:transition><p:fade/></p:transition><p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" nodeType=\"tmRoot\"/></p:par></p:tnLst></p:timing>";
        string sld = $"<p:sld {Ns}><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + TextBox(2, Para("x")) + "</p:spTree></p:cSld>" + timing + "</p:sld>";
        using Presentation p = new DeckBuilder().RawSlide(sld).RawSlide(sld).Load();
        Assert.Single(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn && D505.Feature(w) == D505.Animation);
        Assert.Single(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn && D505.Feature(w) == D505.Transition);
    }

    [Fact]
    public void F14_G10_sections_are_reported()
    {
        var b = new DeckBuilder
        {
            PresentationExtra = "<p:extLst><p:ext uri=\"{521415D9-36F7-43E2-AB2F-B90AF26B5E84}\">"
                + "<p14:sectionLst xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\"><p14:section name=\"Intro\" id=\"{00000000-0000-0000-0000-000000000001}\">"
                + "<p14:sldIdLst><p14:sldId id=\"256\"/></p14:sldIdLst></p14:section></p14:sectionLst></p:ext></p:extLst>",
        };
        using Presentation p = b.Slide(TextBox(2, Para("x"))).Load();
        Assert.True(D505.Carries(p, "Sections") || D505.Reported(p, null, SlidesWarningCode.ContentNotDrawn, D505.Section));
    }

    [Fact]
    public void F15_G11_an_out_of_range_value_is_reported_not_changed_silently()
    {
        // ST_TextFontSize is 100..400000; 999999 is out of range. The reader keeps its clamp but must say so.
        using Presentation p = new DeckBuilder().Slide(TextBox(2, Para("x", " sz=\"999999\""))).Load();
        Assert.True(D505.Reported(p, 0, SlidesWarningCode.DamagedContent, D505.OutOfRange));
    }

    [Fact]
    public void F16_G3_text_underline_colour_is_reported()
    {
        string para = "<a:p><a:r><a:rPr lang=\"en-US\" u=\"sng\"><a:uLn w=\"12700\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></a:uLn></a:rPr><a:t>x</a:t></a:r></a:p>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, para)).Load();
        // Carried (1.2.0) or reported (1.1.0): never silent. Fails on 9d6bafd either way.
        TextFont font = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs[0].Font;
        Assert.True(D505.Carries(font, "UnderlineLine") || D505.Reported(p, 0, SlidesWarningCode.ContentNotDrawn, D505.TextProperty));
    }

    [Fact]
    public void F14_G10_custom_shows_handout_and_extra_properties_are_reported()
    {
        var b = new DeckBuilder
        {
            PresentationExtra = "<p:custShowLst><p:custShow name=\"Short\" id=\"0\"><p:sldLst><p:sld r:id=\"rIdS1\"/></p:sldLst></p:custShow></p:custShowLst>",
        };
        b.CoreExtra = "<cp:category>Plans</cp:category>";
        using Presentation p = b.Slide(TextBox(2, Para("x"))).Load();
        // Carried (1.2.0) or reported (1.1.0): never silent. Fails on 9d6bafd either way.
        Assert.True(D505.Carries(p, "CustomShows") || D505.Reported(p, null, SlidesWarningCode.ContentNotDrawn, "custom-show"));
        Assert.True(D505.Carries(p.Properties, "Category") || D505.Reported(p, null, SlidesWarningCode.ContentNotDrawn, "document-property"));
    }

    [Fact]
    public void F17_G6_an_unknown_shape_tree_element_is_reported()
    {
        using Presentation p = new DeckBuilder().Slide(TextBox(2, Para("x")) + "<p:futureShape/>").Load();
        Assert.True(D505.Reported(p, 0, SlidesWarningCode.DamagedContent, "unknown-content"));
    }

    [Fact]
    public void Control_a_plain_deck_has_no_d505_warning()
    {
        using Presentation p = new DeckBuilder().Slide(TextBox(2, Para("Plain"))).Load();
        Assert.Empty(p.Warnings);
    }
}

/// <summary>
/// One place for how a D-505 test recognises "carried" and "reported". The tests read the new API (SlidesWarning.Feature,
/// PictureShape.Adjustments...) by reflection on purpose: the same files compile against 9d6bafd, where every test
/// here fails on its assertion. Typed checks of the new API are in SilentDropApiTests.
/// </summary>
internal static class D505
{
    // The SlidesWarningFeatures values (stable keys).
    public const string PictureAdjustment = "picture-adjustment";
    public const string TextOutline = "text-outline";
    public const string ShapeEffect = "shape-effect";
    public const string ThreeD = "3d";
    public const string EmbeddedFont = "embedded-font";
    public const string Footnote = "footnote";
    public const string Animation = "animation";
    public const string Transition = "transition";
    public const string Section = "section";
    public const string OutOfRange = "out-of-range";
    public const string TextProperty = "text-property";

    public static string? Feature(SlidesWarning w) => w.GetType().GetProperty("Feature")?.GetValue(w) as string;

    public static bool Reported(Presentation p, int? slide, SlidesWarningCode code, string feature)
        => p.Warnings.Any(w => w.Code == code && (slide is null || w.SlideIndex == slide) && Feature(w) == feature);

    /// <summary>True when <paramref name="o"/> has a public property of that name holding a non-empty value.</summary>
    public static bool Carries(object o, string property)
    {
        object? v = o.GetType().GetProperty(property)?.GetValue(o);
        return v switch
        {
            null => false,
            bool b => b,
            System.Collections.ICollection c => c.Count > 0,
            _ => true,
        };
    }
}

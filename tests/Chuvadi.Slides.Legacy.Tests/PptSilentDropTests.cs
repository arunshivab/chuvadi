using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>
/// D-505 for .ppt: what the reader sees is in the model or in <see cref="Presentation.Warnings"/>. Named after the plan
/// items (slides-d505-fix-plan-2026-12-14.md). Every test here FAILS on 9d6bafd. The .ppt probe decks in Probes/D505
/// are auditor 2's, written once by LibreOffice 24.2.7.2 and frozen (hashes in Probes/D505/SOURCE.md).
/// </summary>
public class PptSilentDropTests
{
    private static Presentation Probe(string name)
        => LegacySlides.Load(new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Probes", "D505", name)), false));

    // The new API is read by reflection so this file compiles against 9d6bafd too (where every test fails).
    private static string? Feature(SlidesWarning w) => w.GetType().GetProperty("Feature")?.GetValue(w) as string;

    private static bool Reported(Presentation p, int? slide, SlidesWarningCode code, string feature)
        => p.Warnings.Any(w => w.Code == code && (slide is null || w.SlideIndex == slide) && Feature(w) == feature);

    private static bool Carries(object o, string property)
    {
        object? v = o.GetType().GetProperty(property)?.GetValue(o);
        return v switch { null => false, bool b => b, System.Collections.ICollection c => c.Count > 0, _ => true };
    }

    private static IEnumerable<SlideShape> All(IEnumerable<SlideShape> shapes)
    {
        foreach (SlideShape s in shapes)
        {
            yield return s;
            if (s is GroupShape g)
                foreach (SlideShape c in All(g.Children)) yield return c;
        }
    }

    [Fact]
    public void C_Legacy_PS06_is_solid_red_text()
    {
        // Auditor 2, D-515 (auditor2-sl02-ppt-answer): PS06's .ppt holds solid red 40 pt text and no outline ([MS-PPT]
        // §2.9.16 CFStyle has no outline bit; the shape has no GeoText or tag records). Guards against reading more than
        // the file says.
        using Presentation p = Probe("PS06-hollow-text.ppt");
        TextRun run = All(p.Slides[0].Shapes).OfType<AutoShape>().Where(s => s.Text is not null)
            .SelectMany(s => s.Text!.Paragraphs).SelectMany(x => x.Runs).First(r => r.Text.Length > 0);
        Assert.Equal("#FF0000", Assert.IsType<SolidFill>(run.Font.Fill).Color.ToHex());
        Assert.Equal(40, run.Font.Size);
        Assert.Null(run.Font.GetType().GetProperty("Outline")?.GetValue(run.Font));
        Assert.DoesNotContain(p.Warnings, w => Feature(w) == "text-outline");
    }

    [Theory]
    [InlineData("PS03-picture-washout.ppt")]
    [InlineData("PS04-picture-grayscale.ppt")]
    public void F1_SL01_picture_adjustment_is_carried_or_reported(string file)
    {
        using Presentation p = Probe(file);
        PictureShape pic = All(p.Slides[0].Shapes).OfType<PictureShape>().Single();
        Assert.True(Carries(pic, "Adjustments") || Reported(p, 0, SlidesWarningCode.ContentNotDrawn, "picture-adjustment"),
            $"{file}: the picture adjustment is neither in the model nor reported.");
    }

    [Fact]
    public void F4_SL03_shape_shadow_is_reported()
    {
        using Presentation p = Probe("PS01-shape-effects.ppt");
        AutoShape s = All(p.Slides[0].Shapes).OfType<AutoShape>().First(a => a.Fill is SolidFill);
        Assert.True(Carries(s, "Effects") || Reported(p, 0, SlidesWarningCode.ContentNotDrawn, "shape-effect"));
    }

    [Fact]
    public void F3_SL08_text_shadow_bit_is_carried()
    {
        // CFStyle shadow ([MS-PPT] §2.9.16, bit 4): masks.shadow set, fontStyle.shadow set.
        byte[] shadowCf = Concat(U32(1u << 4), BitConverter.GetBytes((ushort)(1 << 4)));
        const string text = "Shadowed";
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288),
            textbox: Textbox(TextHeader(4), TextChars(text), StyleRuns(text.Length, U32(0), (text.Length + 1, shadowCf))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }));
        TextFont font = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs[0].Font;
        Assert.True(Carries(font, "Shadow"), "The run's shadow bit is read (PptText.cs) and then dropped.");
    }

    [Fact]
    public void F11_G7_background_fill_type_is_not_drawn_as_a_gradient()
    {
        // fillType 9 is msofillBackground, "a fill that matches the background fill" ([MS-ODRAW] §2.4.11).
        // The master's background is solid red (OfficeArtCOLORREF 0x000000FF); the slide follows it.
        var master = new MasterSpec { Background = Container(0xF004, 0, Rec(0xF00A, 1, U32(1030, 0x400), 2), Fopt((0x0181, 0x000000FF))) };
        byte[] shape = Shape(1, 2001, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt((0x0180, 9)));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { shape } } }, master));
        Assert.Equal("#FF0000", Assert.IsType<SolidFill>(p.Slides[0].Background).Color.ToHex());
        var s = (AutoShape)p.Slides[0].Shapes[0];
        Assert.Equal("#FF0000", Assert.IsType<SolidFill>(s.Fill).Color.ToHex());
    }

    [Fact]
    public void F12_G8_pattern_fill_keeps_its_bitmap()
    {
        // A pattern fill names its pattern bitmap through fillBlip (0x4186), as a picture fill does.
        var (stream, dg, _) = PptPictureTests.Pictures();
        byte[] shape = Shape(1, 1030, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt((0x0180, 1), (0x4186, 1)));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { shape } } }, docExtras: new[] { dg }, pictures: stream));
        var fill = Assert.IsType<PatternFill>(((AutoShape)p.Slides[0].Shapes[0]).Fill);
        Assert.True(Carries(fill, "Image"), "The pattern's bitmap is not kept, so every .ppt pattern looks the same.");
    }

    [Fact]
    public void F13_G2_a_transition_and_an_animation_are_reported()
    {
        // SlideShowSlideInfoAtom ([MS-PPT] §2.6.6): effectType 0 (cut), effectDirection 1 (through black).
        byte[] ssInfo = Rec(0x03F9, 0, Concat(U32(0, 0), new byte[] { 1, 0 }, I16(1), new byte[] { 0, 0, 0, 0 }));
        // AnimationInfoContainer (0x1014) in a shape's client data.
        byte[] anim = Container(0xF011, 0, Container(0x1014, 0, Rec(0x0FF1, 0, new byte[28], 1)));
        byte[] shape = Shape(1, 2001, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt((0x0180, 0)), clientData: anim);
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { shape }, Extra = new[] { ssInfo } } }));
        Assert.True(Reported(p, null, SlidesWarningCode.ContentNotDrawn, "transition"));
        Assert.True(Reported(p, null, SlidesWarningCode.ContentNotDrawn, "animation"));
    }

    [Fact]
    public void Control_a_plain_cut_is_not_reported_as_a_transition()
    {
        byte[] ssInfo = Rec(0x03F9, 0, Concat(U32(0, 0), new byte[] { 0, 0 }, I16(1), new byte[] { 0, 0, 0, 0 }));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Extra = new[] { ssInfo } } }));
        Assert.DoesNotContain(p.Warnings, w => Feature(w) == "transition");
    }

    [Fact]
    public void F17_G6_an_unknown_record_in_a_group_is_reported()
    {
        byte[] group = Container(0xF003, 0, Container(0xF004, 0, Rec(0xF009, 1, new byte[16]), Rec(0xF00A, 2, U32(1100, 0x201))),
            Shape(1, 2001, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt((0x0180, 0))), Rec(0xF0AA, 0, new byte[4]));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { group } } }));
        Assert.True(Reported(p, 0, SlidesWarningCode.DamagedContent, "unknown-content"));
    }

    [Fact]
    public void F15_G11_an_out_of_range_font_size_is_reported()
    {
        // CF size 5000 pt is above the 4000 pt the reader allows.
        byte[] cf = Concat(U32(1u << 17), BitConverter.GetBytes((ushort)5000));
        const string text = "Big";
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288),
            textbox: Textbox(TextHeader(4), TextChars(text), StyleRuns(text.Length, U32(0), (text.Length + 1, cf))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }));
        Assert.True(Reported(p, 0, SlidesWarningCode.DamagedContent, "out-of-range"));
    }

    [Fact]
    public void Control_plain_shape_has_no_warning()
    {
        byte[] shape = Shape(1, 2001, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt((0x0180, 0), (0x0181, 0x000000FF)));
        using Presentation p = Load(Build(new[] { (new[] { shape }, Array.Empty<string>()) }));
        Assert.IsType<SolidFill>(((AutoShape)p.Slides[0].Shapes[0]).Fill);
        Assert.Empty(p.Warnings);
    }
}

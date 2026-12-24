using System.Text;
using Chuvadi.Slides;
using Xunit;
using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>
/// D-540: Layout's visual round on real decks (S-1 to S-4). Each test fails on 1.2.0 before the fix. All text is
/// fictional; the shapes copy only the record layout seen in the real file, never its content.
/// </summary>
public class PptD540Tests
{
    private const double Mu = 914400.0 / 576;   // EMU per master unit

    private static uint Fixed(double v) => unchecked((uint)(int)Math.Round(v * 65536));
    private static uint Signed(int v) => unchecked((uint)v);
    private static byte[] W(string s) => Encoding.Unicode.GetBytes(s + "\0");

    private static Presentation One(params byte[][] shapes)
        => Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Concat(shapes) } } }));

    // ---- S-4: an embedded object in a placeholder is not an "empty placeholder" -----------------------------------

    private static Presentation OleDeck(params byte[][] shapes)
    {
        byte[] png = PptPictureTests.PngBlip();
        byte[] dg = PptPictureTests.DrawingGroup(PptPictureTests.Fbse(6, png, 0));
        return Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Concat(shapes) } } }, docExtras: new[] { dg }, pictures: png));
    }

    [Fact]
    public void S4_embedded_object_in_a_placeholder_is_drawn_by_its_stored_picture_and_reported()
    {
        // fOleShape (0x10) + fHaveMaster (0x20) + fHaveAnchor + fHaveSpt, in an object placeholder (type 0x13), with a
        // stored picture (pib 1) and no text: the layout of the real deck's chart slides.
        byte[] ole = Shape(75, 1025, 0xA30, SmallAnchor(288, 240, 5472, 3888), Fopt((0x4104, 1)), Placeholder(0x13));
        using Presentation p = OleDeck(ole);
        var pic = Assert.IsType<PictureShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.NotNull(pic.Image);
        Assert.True(pic.Image!.HasData);
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.UnsupportedShape && w.Message.Contains("embedded object"));
    }

    [Fact]
    public void S4_embedded_object_in_a_placeholder_without_a_picture_is_kept_and_reported()
    {
        byte[] ole = Shape(75, 1025, 0xA30, SmallAnchor(288, 240, 5472, 3888), null, Placeholder(0x13));
        using Presentation p = OleDeck(ole);
        var u = Assert.IsType<UnsupportedShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal(UnsupportedKind.EmbeddedObject, u.Kind);
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.UnsupportedShape);
    }

    [Fact]
    public void S4_control_an_empty_text_placeholder_is_still_not_drawn()
    {
        byte[] empty = Shape(1, 1025, 0xA20, SmallAnchor(288, 240, 5472, 3888), null, Placeholder(0x0F));
        using Presentation p = OleDeck(empty);
        Assert.Empty(p.Slides[0].Shapes);
    }

    [Fact]
    public void S4_embedded_object_outside_a_placeholder_is_reported_too()
    {
        byte[] ole = Shape(75, 1025, 0xA10, SmallAnchor(192, 192, 5568, 3744), Fopt((0x4104, 1)));
        using Presentation p = OleDeck(ole);
        Assert.IsType<PictureShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.UnsupportedShape && w.Message.Contains("embedded object"));
    }

    // ---- S-1: a shape turned by 45 to 135 or 225 to 315 degrees stores its turned bounds ------------------------

    [Theory]
    [InlineData(270.0, true)]
    [InlineData(90.0, true)]
    [InlineData(45.0, true)]
    [InlineData(134.0, true)]
    [InlineData(225.0, true)]
    [InlineData(314.0, true)]
    [InlineData(0.0, false)]
    [InlineData(30.0, false)]
    [InlineData(135.0, false)]
    [InlineData(180.0, false)]
    [InlineData(315.0, false)]
    public void S1_turned_shape_keeps_its_centre_and_swaps_width_and_height(double degrees, bool swapped)
    {
        // A 3600 x 384 strip at the top of the slide, as stored (top, left, right, bottom).
        byte[] title = Shape(202, 1025, 0xA00, SmallAnchor(288, 1008, 4608, 672), Fopt((0x0004, Fixed(degrees)), (0x0088, 1)),
            textbox: Textbox(TextHeader(4), TextChars("Fictional heading")));
        using Presentation p = One(title);
        var s = Assert.Single(p.Slides[0].Shapes);
        EmuRect b = s.Bounds;
        long cx = (long)Math.Round((1008 + 4608) / 2.0 * Mu), cy = (long)Math.Round((288 + 672) / 2.0 * Mu);
        Assert.InRange(b.X + b.Width / 2 - cx, -2, 2);
        Assert.InRange(b.Y + b.Height / 2 - cy, -2, 2);
        long wide = (long)Math.Round(3600 * Mu), tall = (long)Math.Round(384 * Mu);
        Assert.Equal(swapped ? tall : wide, b.Width, 2.0);
        Assert.Equal(swapped ? wide : tall, b.Height, 2.0);
        Assert.Equal(degrees, s.Rotation, 3);
    }

    [Fact]
    public void S1_negative_rotation_is_normalised_before_the_test()
    {
        byte[] box = Shape(1, 1025, 0xA00, SmallAnchor(0, 0, 1000, 100), Fopt((0x0004, Fixed(-90))));
        using Presentation p = One(box);
        var s = Assert.Single(p.Slides[0].Shapes);
        Assert.Equal(270, s.Rotation, 3);
        Assert.True(s.Bounds.Height > s.Bounds.Width);
    }

    [Fact]
    public void S1_control_a_shape_in_a_group_is_not_swapped()
    {
        // Child anchors are in the group's own space; the swap is seen only for slide-level anchors (FORMAT-NOTES).
        byte[] child = Shape(1, 1026, 0x202, ChildAnchor(0, 0, 1000, 100), Fopt((0x0004, Fixed(90))));
        byte[] fspgr = Rec(0xF009, 0, U32(0, 0, 1000, 1000), 1);
        // The group container's first shape carries the FSPGR record.
        byte[] group = Container(0xF003, 0,
            Container(0xF004, 0, fspgr, Rec(0xF00A, 0, U32(1025, 0x201), 2), SmallAnchor(0, 0, 1000, 1000)),
            child);
        using Presentation p = One(group);
        var g = Assert.IsType<GroupShape>(Assert.Single(p.Slides[0].Shapes));
        var c = Assert.Single(g.Children);
        Assert.True(c.Bounds.Width > c.Bounds.Height);
    }

    // ---- S-2: WordArt (geometry text) keeps its text -------------------------------------------------------------

    private static byte[] WordArt(uint booleans, uint align)
    {
        var simple = new (ushort, uint)[]
        {
            (0x00C2, align), (0x00C3, 40u << 16), (0x00FF, booleans),
            (0x0181, 0x00996633), (0x01BF, 0x00100010),          // solid fill, filled
            (0x01C0, 0x00FFFFFF), (0x01FF, 0x00080008),          // white line, on
        };
        return Shape(136, 1025, 0xA00, SmallAnchor(960, 1248, 4992, 2736),
            FoptWith(simple, (0x00C0, W("Fictional word art\r\nSecond line")), (0x00C5, W("Example Sans"))));
    }

    [Fact]
    public void S2_wordart_text_font_and_paint_are_in_the_model()
    {
        // Geometry Text Boolean Properties ([MS-ODRAW] §2.3.22.10), first-listed field = most significant bit: every
        // fUse bit set (0xFFFF0000), fGtext (bit 14) and gtextFBold (bit 5) on.
        using Presentation p = One(WordArt(0xFFFF4020, 2));
        var s = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.NotNull(s.Text);
        Assert.Equal(new[] { "Fictional word art", "Second line" }, s.Text!.Paragraphs.Select(x => x.Text).ToArray());
        TextFont f = s.Text.Paragraphs[0].Runs[0].Font;
        Assert.Equal("Example Sans", f.Latin);
        Assert.Equal(40, f.Size, 3);
        Assert.True(f.Bold);
        Assert.False(f.Italic);
        var fill = Assert.IsType<SolidFill>(f.Fill);
        Assert.Equal(0x33, fill.Color.R);
        Assert.Equal(0x66, fill.Color.G);
        Assert.Equal(0x99, fill.Color.B);
        Assert.NotNull(f.Outline);
        Assert.Equal(TextAlignment.Left, s.Text.Paragraphs[0].Alignment);
        // The fill and line paint the letters, not a box.
        Assert.IsType<NoFill>(s.Fill);
        Assert.IsType<NoFill>(s.Line.Fill);
        Assert.Equal("textPlain", s.Text.Properties.Warp?.PresetName);
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.TextEffect);
        Assert.DoesNotContain(p.Warnings, w => w.Code == SlidesWarningCode.GeometryFallback);
        Assert.Contains("Fictional word art", p.ExtractText());
    }

    [Fact]
    public void S2_wordart_defaults_centre_and_36_points()
    {
        var simple = new (ushort, uint)[] { (0x00FF, 0x40004000) };   // fUsefGtext (bit 30) + fGtext (bit 14) only
        byte[] wa = Shape(136, 1025, 0xA00, SmallAnchor(0, 0, 2000, 500), FoptWith(simple, (0x00C0, W("Plain fictional"))));
        using Presentation p = One(wa);
        var s = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal(TextAlignment.Center, s.Text!.Paragraphs[0].Alignment);
        Assert.Equal(36, s.Text.Paragraphs[0].Runs[0].Font.Size, 3);
    }

    [Fact]
    public void R3_F1_wordart_with_its_own_text_box_keeps_both_texts()
    {
        // Checker F-1 (D-576): the shape's own text box was dropped with no warning once WordArt text was read.
        var simple = new (ushort, uint)[] { (0x00FF, 0x40004000) };
        byte[] wa = Shape(136, 1025, 0xA00, SmallAnchor(0, 0, 2000, 500), FoptWith(simple, (0x00C0, W("Art fictional"))),
            textbox: Textbox(TextHeader(4), TextChars("Box fictional")));
        using Presentation p = One(wa);
        var s = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal(new[] { "Art fictional", "Box fictional" }, s.Text!.Paragraphs.Select(x => x.Text).ToArray());
        Assert.Contains("Box fictional", p.ExtractText());
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn && w.Message.Contains("own text box"));
    }

    [Fact]
    public void R3_F1_control_wordart_without_a_text_box_has_no_extra_warning()
    {
        var simple = new (ushort, uint)[] { (0x00FF, 0x40004000) };
        byte[] wa = Shape(136, 1025, 0xA00, SmallAnchor(0, 0, 2000, 500), FoptWith(simple, (0x00C0, W("Art fictional"))));
        using Presentation p = One(wa);
        Assert.DoesNotContain(p.Warnings, w => w.Message.Contains("own text box"));
    }

    // ---- r3, Checker F-3: the box as stored is kept for turned shapes -------------------------------------------

    [Theory]
    [InlineData(270.0, true)]
    [InlineData(45.0, true)]
    [InlineData(30.0, false)]
    [InlineData(0.0, false)]
    public void R3_F3_turned_shape_keeps_the_box_as_stored(double degrees, bool swapped)
    {
        byte[] title = Shape(202, 1025, 0xA00, SmallAnchor(288, 1008, 4608, 672), Fopt((0x0004, Fixed(degrees))),
            textbox: Textbox(TextHeader(4), TextChars("Fictional heading")));
        using Presentation p = One(title);
        var s = Assert.Single(p.Slides[0].Shapes);
        if (!swapped) { Assert.Null(s.StoredBounds); return; }
        EmuRect stored = Assert.IsType<EmuRect>(s.StoredBounds);
        Assert.Equal(1008 * Mu, stored.X, 2.0);
        Assert.Equal(288 * Mu, stored.Y, 2.0);
        Assert.Equal(3600 * Mu, stored.Width, 2.0);
        Assert.Equal(384 * Mu, stored.Height, 2.0);
        Assert.NotEqual(stored, s.Bounds);
    }

    // ---- S-3: callouts have their outline -----------------------------------------------------------------------

    [Theory]
    [InlineData(61, "wedgeRectCallout")]
    [InlineData(62, "wedgeRoundRectCallout")]
    [InlineData(63, "wedgeEllipseCallout")]
    public void S3_callout_types_have_their_preset_outline(int type, string preset)
    {
        byte[] c = Shape(type, 1025, 0xA00, SmallAnchor(1008, 4080, 4992, 1920), Fopt((0x0147, Signed(-19800)), (0x0148, 8715)),
            textbox: Textbox(TextHeader(4), TextChars("Fictional note")));
        using Presentation p = One(c);
        var s = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal(preset, s.Geometry.PresetName);
        Assert.NotEmpty(s.Geometry.Paths);
        // The pointer: x and y in the shape's 21,600-unit space become offsets from the centre, in 1/100,000 of the size.
        Assert.Equal(-141667, s.Geometry.AdjustValues["adj1"]);
        Assert.Equal(-9653, s.Geometry.AdjustValues["adj2"]);
        Assert.DoesNotContain(p.Warnings, w => w.Code == SlidesWarningCode.GeometryFallback);
    }

    [Fact]
    public void S3_callout_without_stored_pointer_keeps_the_preset_default()
    {
        byte[] c = Shape(63, 1025, 0xA00, SmallAnchor(0, 0, 1000, 1000), null);
        using Presentation p = One(c);
        var s = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal("wedgeEllipseCallout", s.Geometry.PresetName);
        Assert.Empty(s.Geometry.AdjustValues);
    }
}

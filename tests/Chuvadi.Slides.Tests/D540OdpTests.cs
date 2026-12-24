using Chuvadi.Slides;
using Xunit;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// D-540: Layout's visual round on real decks (S-5 to S-7). Each test fails on 1.2.0 before the fix, except the
/// controls. All text is fictional; the markup copies only the structure seen in the real files.
/// </summary>
public class D540OdpTests
{
    private const long Cm = 360000;

    private static string Box(string attrs, string text = "Fictional text")
        => $"<draw:frame {attrs} svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"8cm\" svg:height=\"2cm\"><draw:text-box><text:p>{text}</text:p></draw:text-box></draw:frame>";

    // ---- S-5: shapes on a layer that is not shown ----------------------------------------------------------------

    [Theory]
    [InlineData("none", true)]
    [InlineData("printer", true)]
    [InlineData("screen", false)]
    [InlineData("always", false)]
    public void S5_layer_display_hides_its_shapes(string display, bool hidden)
    {
        var b = new OdpBuilder
        {
            LayerSets = "<draw:layer-set><draw:layer draw:name=\"layout\"/></draw:layer-set>"
                + $"<draw:layer-set><draw:layer draw:name=\"Quiet\" draw:display=\"{display}\"/></draw:layer-set>",
        };
        b.Page(Box("draw:layer=\"Quiet\"") + Box("draw:layer=\"layout\"", "Shown fictional text"));
        using Presentation p = b.Load();
        Assert.Equal(hidden, p.Slides[0].Shapes[0].Hidden);
        Assert.False(p.Slides[0].Shapes[1].Hidden);
        if (hidden)
        {
            Assert.DoesNotContain("Fictional text", p.ExtractText());
            Assert.Contains(p.ExtractTextDetailed().Omitted, o => o.Kind == TextOmissionKind.HiddenShape);
        }
    }

    [Fact]
    public void S5_control_an_unknown_layer_name_shows_the_shape()
    {
        var b = new OdpBuilder { LayerSets = "<draw:layer-set><draw:layer draw:name=\"Quiet\" draw:display=\"none\"/></draw:layer-set>" };
        b.Page(Box("draw:layer=\"Other\""));
        using Presentation p = b.Load();
        Assert.False(p.Slides[0].Shapes[0].Hidden);
    }

    // ---- S-6: list-level indents ---------------------------------------------------------------------------------

    private static Presentation ListDeck(string levelProps)
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = "<text:list-style style:name=\"L1\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"●\">"
                + levelProps + "<style:text-properties fo:font-size=\"45%\"/></text:list-level-style-bullet></text:list-style>"
                + "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:paragraph-properties fo:margin-left=\"0cm\" fo:text-indent=\"0cm\"/></style:style>",
        };
        b.Page("<draw:frame svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"8cm\" svg:height=\"4cm\"><draw:text-box>"
            + "<text:list text:style-name=\"L1\"><text:list-item><text:p text:style-name=\"P1\">Fictional point</text:p></text:list-item></text:list>"
            + "</draw:text-box></draw:frame>");
        return b.Load();
    }

    private static TextParagraph FirstParagraph(Presentation p) => ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0];

    [Fact]
    public void S6_label_width_and_position_gives_a_hanging_indent()
    {
        using Presentation p = ListDeck("<style:list-level-properties text:space-before=\"0.6cm\" text:min-label-width=\"0.9cm\"/>");
        TextParagraph para = FirstParagraph(p);
        Assert.Equal((long)(1.5 * Cm), para.MarginLeft);   // the text starts after space-before + min-label-width
        Assert.Equal((long)(-0.9 * Cm), para.Indent);       // the label starts min-label-width before it
        Assert.Equal(BulletKind.Character, para.Bullet.Kind);
        Assert.Equal(45, para.Bullet.SizePercent);           // carried as stored (S-7: not changed)
    }

    [Fact]
    public void S6_space_before_alone_moves_label_and_text_together()
    {
        using Presentation p = ListDeck("<style:list-level-properties text:space-before=\"1cm\"/>");
        TextParagraph para = FirstParagraph(p);
        Assert.Equal(Cm, para.MarginLeft);
        Assert.Equal(0, para.Indent);
    }

    [Fact]
    public void S6_label_alignment_mode_uses_its_own_margins_and_ignores_the_widths()
    {
        using Presentation p = ListDeck("<style:list-level-properties text:list-level-position-and-space-mode=\"label-alignment\" text:space-before=\"5cm\" text:min-label-width=\"5cm\">"
            + "<style:list-level-label-alignment text:label-followed-by=\"listtab\" fo:margin-left=\"1.2cm\" fo:text-indent=\"-0.6cm\"/></style:list-level-properties>");
        TextParagraph para = FirstParagraph(p);
        Assert.Equal((long)(1.2 * Cm), para.MarginLeft);
        Assert.Equal((long)(-0.6 * Cm), para.Indent);
    }

    [Fact]
    public void S6_label_alignment_element_without_its_mode_is_not_used()
    {
        // §17.20: the element is evaluated only when the mode is label-alignment; with the mode absent the default,
        // label-width-and-position, applies (§20.431).
        using Presentation p = ListDeck("<style:list-level-properties text:space-before=\"0.6cm\" text:min-label-width=\"0.9cm\">"
            + "<style:list-level-label-alignment fo:margin-left=\"5cm\" fo:text-indent=\"-2cm\"/></style:list-level-properties>");
        TextParagraph para = FirstParagraph(p);
        Assert.Equal((long)(1.5 * Cm), para.MarginLeft);
        Assert.Equal((long)(-0.9 * Cm), para.Indent);
    }

    [Fact]
    public void S6_control_no_list_level_properties_leaves_the_paragraph_indent()
    {
        using Presentation p = ListDeck("");
        TextParagraph para = FirstParagraph(p);
        Assert.Equal(0, para.MarginLeft);
        Assert.Equal(0, para.Indent);
    }

    // ---- S-7: a table frame's fill is carried as SlideTable.Background (D-560; see D560TableBackgroundTests) -------
}

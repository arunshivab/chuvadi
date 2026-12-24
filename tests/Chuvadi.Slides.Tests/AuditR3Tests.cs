using System.Collections;
using System.Linq;
using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// 1.1.0 rev3: the independent audit's findings on rev2 (CHECK-slides-1.1.0-r2-d523.md, D-524). One test per finding;
/// each compiles against rev2 and FAILS there (the new API of F-3 is reached by reflection for that reason).
/// All data is fictional. Probes/R3 holds one LibreOffice-made .odp (see its SOURCE.md).
/// </summary>
public class AuditR3Tests
{
    private static Presentation Probe(string name)
        => Presentation.Load(new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Probes", "R3", name)), false));

    private static IEnumerable<SlideShape> All(IEnumerable<SlideShape> shapes)
    {
        foreach (SlideShape s in shapes)
        {
            yield return s;
            if (s is GroupShape g) foreach (SlideShape c in All(g.Children)) yield return c;
        }
    }

    // ---- F-1: LibreOffice's comments (officeooo:annotation) ----

    [Fact]
    public void F1_LibreOffice_slide_comment_is_read_with_author_and_text()
    {
        using Presentation p = Probe("LO01-comment-and-hidden-shape.odp");
        SlideComment c = Assert.Single(p.Slides[0].Comments);
        Assert.Equal("Jane Example", c.Author);
        Assert.Equal("Check  this", c.Text);   // text:s is one space: "Check " + " " + "this", as LibreOffice stored it
        Assert.DoesNotContain(p.Warnings, w => w.Message.Contains("(annotation)"));
        Assert.Contains("Comment (Jane Example): Check  this", p.ExtractText(new TextExtractOptions { IncludeComments = true }));
    }

    [Fact]
    public void F1_LibreOffice_comment_built_by_hand_is_read()
    {
        var b = new OdpBuilder();
        b.Page("<officeooo:annotation xmlns:officeooo=\"http://openoffice.org/2009/office\" svg:x=\"1cm\" svg:y=\"1cm\">"
            + "<dc:creator>Pat Example</dc:creator><dc:date>2026-03-04T05:06:07</dc:date><text:p>Look <text:s/>here</text:p></officeooo:annotation>");
        using Presentation p = b.Load();
        SlideComment c = Assert.Single(p.Slides[0].Comments);
        Assert.Equal("Pat Example", c.Author);
        Assert.Equal("Look  here", c.Text);   // ODF keeps a second space only as text:s
    }

    // ---- F-2: LibreOffice's hidden shapes (drawooo:display) ----

    [Fact]
    public void F2_LibreOffice_hidden_shape_is_hidden_and_left_out_of_default_text()
    {
        using Presentation p = Probe("LO01-comment-and-hidden-shape.odp");
        SlideShape secret = All(p.Slides[0].Shapes).Single(s => s.Name == "Secret");
        SlideShape shown = All(p.Slides[0].Shapes).Single(s => s.Name == "Shown");
        Assert.True(secret.Hidden);
        Assert.False(shown.Hidden);
        string text = p.ExtractText();
        Assert.Contains("visible text", text);
        Assert.DoesNotContain("hidden text", text);
        Assert.Contains("hidden text", p.ExtractText(new TextExtractOptions { IncludeHiddenShapes = true }));
    }

    [Theory]
    [InlineData("drawooo:display=\"none\"", true)]
    [InlineData("drawooo:display=\"printer\"", true)]
    [InlineData("drawooo:display=\"always\"", false)]
    [InlineData("draw:display=\"always\" drawooo:display=\"none\"", false)]   // the standard attribute wins
    [InlineData("", false)]
    public void F2_display_attribute_is_read(string attrs, bool hidden)
    {
        var b = new OdpBuilder();
        b.Page($"<draw:frame xmlns:drawooo=\"http://openoffice.org/2010/draw\" draw:name=\"F\" {attrs} svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"1cm\">"
            + "<draw:text-box><text:p>x</text:p></draw:text-box></draw:frame>");
        using Presentation p = b.Load();
        Assert.Equal(hidden, All(p.Slides[0].Shapes).Single(s => s.Name == "F").Hidden);
    }

    // ---- F-3: ExtractText says what it left out ----

    [Fact]
    public void F3_detailed_extraction_lists_what_the_text_leaves_out()
    {
        string hidden = "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Hidden box\" hidden=\"1\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"
            + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>secret</a:t></a:r></a:p></p:txBody></p:sp>";
        string described = "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"Pic box\" descr=\"A described box\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:sp>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, Para("shown")) + hidden + described + Chart(5)).Load();

        var method = typeof(Presentation).GetMethod("ExtractTextDetailed");
        Assert.NotNull(method);   // rev2 has no detailed extraction: this is where it fails there
        object result = method!.Invoke(p, new object?[] { null, CancellationToken.None })!;
        string text = (string)result.GetType().GetProperty("Text")!.GetValue(result)!;
        Assert.Equal(p.ExtractText(), text);   // the same text as ExtractText

        var omitted = ((IEnumerable)result.GetType().GetProperty("Omitted")!.GetValue(result)!).Cast<object>().ToList();
        string Kind(object o) => o.GetType().GetProperty("Kind")!.GetValue(o)!.ToString()!;
        string? Name(object o) => (string?)o.GetType().GetProperty("ShapeName")!.GetValue(o);
        Assert.Contains(omitted, o => Kind(o) == "HiddenShape" && Name(o) == "Hidden box");
        Assert.Contains(omitted, o => Kind(o) == "AltText" && Name(o) == "Pic box");
        Assert.Contains(omitted, o => Kind(o) == "UnsupportedShape" && Name(o) == "Chart 1");
        Assert.Equal(3, omitted.Count);   // nothing of the shown box is left out
    }

    [Fact]
    public void F3_nothing_left_out_gives_an_empty_list()
    {
        using Presentation p = new DeckBuilder().Slide(TextBox(2, Para("shown"))).Load();
        var method = typeof(Presentation).GetMethod("ExtractTextDetailed");
        Assert.NotNull(method);
        object result = method!.Invoke(p, new object?[] { null, CancellationToken.None })!;
        Assert.Empty((IEnumerable)result.GetType().GetProperty("Omitted")!.GetValue(result)!);
    }

    // ---- F-4: an equation with no fallback ----

    [Fact]
    public void F4_equation_without_fallback_is_reported()
    {
        string para = "<a:p><a:r><a:rPr lang=\"en-US\"/><a:t>eq2 </a:t></a:r>"
            + "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\">"
            + "<mc:Choice Requires=\"a14\"><a14:m><m:oMathPara xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\"><m:oMath><m:r><m:t>x</m:t></m:r></m:oMath></m:oMathPara></a14:m></mc:Choice>"
            + "</mc:AlternateContent><a:r><a:rPr lang=\"en-US\"/><a:t> end</a:t></a:r></a:p>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, para)).Load();
        Assert.Equal("eq2  end", ((AutoShape)p.Slides[0].Shapes[0]).Text!.Text);   // the stored runs, unchanged
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.UnknownContent && w.Message.Contains("a14"));
    }

    [Fact]
    public void F4_equation_with_fallback_uses_it_and_does_not_warn()
    {
        string para = "<a:p><mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\">"
            + "<mc:Choice Requires=\"a14\"><a14:m/></mc:Choice><mc:Fallback><a:r><a:rPr lang=\"en-US\"/><a:t>[x]</a:t></a:r></mc:Fallback></mc:AlternateContent></a:p>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, para)).Load();
        Assert.Equal("[x]", ((AutoShape)p.Slides[0].Shapes[0]).Text!.Text);
        Assert.DoesNotContain(p.Warnings, w => w.Feature == SlidesWarningFeatures.UnknownContent);
    }

    // ---- F-5: an unknown element inside a paragraph ----

    [Fact]
    public void F5_unknown_paragraph_child_is_reported()
    {
        string para = "<a:p><a:r><a:rPr lang=\"en-US\"/><a:t>a</a:t></a:r><x:thing xmlns:x=\"urn:example:unknown\">lost</x:thing>"
            + "<a:r><a:rPr lang=\"en-US\"/><a:t>b</a:t></a:r></a:p>";
        using Presentation p = new DeckBuilder().Slide(TextBox(2, para)).Load();
        Assert.Equal("ab", ((AutoShape)p.Slides[0].Shapes[0]).Text!.Text);
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.UnknownContent && w.Message.Contains("(thing)"));
    }

    // ---- F-6: unsupported shapes carry a feature key ----

    private static string Chart(int id) => $"<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"{id}\" name=\"Chart 1\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
        + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\">"
        + "<c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" r:id=\"rIdChart\"/></a:graphicData></a:graphic></p:graphicFrame>";

    [Fact]
    public void F6_pptx_chart_warning_has_a_feature_key()
    {
        using Presentation p = new DeckBuilder().Slide(Chart(5)).Load();
        Assert.IsType<UnsupportedShape>(p.Slides[0].Shapes[0]);
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn && w.Feature == "unsupported-shape");
        Assert.DoesNotContain(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn && w.Feature is null);
    }

    [Fact]
    public void F6_odp_object_warning_has_a_feature_key()
    {
        var b = new OdpBuilder();
        b.Page("<draw:frame draw:name=\"Obj\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"3cm\"><draw:object xlink:href=\"./Object 1\"/></draw:frame>");
        using Presentation p = b.Load();
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn && w.Feature == "unsupported-shape");
        Assert.DoesNotContain(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn && w.Feature is null);
    }
}

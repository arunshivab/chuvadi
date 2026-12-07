using Chuvadi.Layout.Drawing;
using Chuvadi.Layout.Engine;
using Chuvadi.Layout.Fonts;

namespace Chuvadi.Layout.Tests;

/// <summary>
/// D-436, Audit B L-03: the Liberation faces (Chuvadi.Fonts.Liberation) are built-in fonts, after LiPi Sans. Plain
/// text, whose font is Courier New, is then measured in Liberation Mono, a monospaced face metric-compatible with it,
/// even without Chuvadi.Layout.Fonts. Before, it fell back to LiPi Sans (proportional), so columns did not line up.
/// </summary>
public class BuiltInLiberationTests
{
    private static double LineWidth(string text, LayoutOptions? options = null)
    {
        using LaidOutDocument d = DocumentLayout.OpenText(text, null, options);
        LaidOutPage page = d.GetPage(0);
        GlyphRunOp run = page.DisplayList.OfType<GlyphRunOp>().First();
        return run.Glyphs.Sum(g => g.Advance);
    }

    [Fact]
    public void Plain_text_is_monospaced_with_the_core_package_alone()
    {
        double narrow = LineWidth("iiiiiiiiii");
        double wide = LineWidth("WWWWWWWWWW");
        Assert.Equal(narrow, wide, 3);
        // Courier New and Liberation Mono: 0.6 em per character, 10 pt text.
        Assert.Equal(60.0, narrow, 1);
    }

    [Fact]
    public void Courier_New_resolves_to_Liberation_Mono_metric_compatible()
    {
        using LaidOutDocument d = DocumentLayout.OpenText("columns");
        d.GetPage(0);
        FontSubstitution s = Assert.Single(d.FontSubstitutions, x => x.RequestedFamily == "Courier New");
        Assert.Equal("Liberation Mono", s.UsedFamily);
        Assert.True(s.MetricCompatible);
        Assert.Equal(FontOrigin.Bundled, s.UsedOrigin);
        Assert.Contains(d.Warnings, w => w.Code == LayoutWarningCodes.MetricFontSubstitution);
        Assert.DoesNotContain(d.Warnings, w => w.Code == LayoutWarningCodes.NonMetricFontSubstitution);
    }

    [Fact]
    public void Turning_built_in_fonts_off_removes_them_too()
    {
        LayoutOptions o = new LayoutOptions { UseBuiltInFonts = false };
        o.FontSources.Add(FontPackSource.For(Chuvadi.Fonts.FontPack.Instance));
        using LaidOutDocument d = DocumentLayout.OpenText("columns", null, o);
        d.GetPage(0);
        FontSubstitution s = Assert.Single(d.FontSubstitutions, x => x.RequestedFamily == "Courier New");
        Assert.NotEqual("Liberation Mono", s.UsedFamily);
    }

    [Fact]
    public void With_Layout_Fonts_the_same_faces_are_used()
    {
        // Chuvadi.Layout.Fonts serves the same Liberation files, so the result is the same.
        LayoutOptions o = new LayoutOptions();
        o.FontSources.Add(FontPackSource.For(SubstituteFontPack.Instance));
        Assert.Equal(LineWidth("iiiiiiiiii"), LineWidth("iiiiiiiiii", o), 6);
    }

    [Fact]
    public void Script_fallback_is_still_LiPi_Sans()
    {
        using LaidOutDocument d = DocumentLayout.OpenText("தமிழ்");
        d.GetPage(0);
        Assert.Contains(d.FontSubstitutions, x => x.UsedFamily.StartsWith("LiPi Sans", StringComparison.Ordinal) && x.Script == Text.UnicodeScript.Tamil);
    }
}

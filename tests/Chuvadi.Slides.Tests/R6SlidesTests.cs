using System.Globalization;
using Chuvadi.Slides;
using Xunit;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// 1.2.0 r6 (D-662): Audit B's notes on r5. Shapes are counted, not their names; an empty shape name reads like a missing
/// one; counts in messages do not depend on the machine's culture. Each test fails on r5. All data is fictional.
/// </summary>
public class R6SlidesTests
{
    private const string MissingGradient = "draw:fill=\"gradient\" draw:fill-gradient-name=\"Missing_A\"";

    private static string Custom(string? name)
        => "<draw:custom-shape" + (name is null ? "" : $" draw:name=\"{name}\"") + " draw:style-name=\"gr1\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"2cm\">"
            + "<draw:enhanced-geometry draw:type=\"rectangle\"/></draw:custom-shape>";

    private static Presentation OdpPage(string shapes)
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = $"<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties {MissingGradient}/></style:style>",
        };
        b.Page(shapes);
        return b.Load();
    }

    private static string FillWarning(Presentation p) => Assert.Single(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart).Message;

    // ---- 1: shapes are counted, not names --------------------------------------------------------------------------

    [Fact]
    public void Two_unnamed_shapes_count_as_two()
    {
        using Presentation p = OdpPage(Custom(null) + Custom(null));
        Assert.Contains("2 shapes keep no fill: an unnamed custom-shape ×2.", FillWarning(p));
    }

    [Fact]
    public void Two_shapes_with_the_same_name_count_as_two()
    {
        using Presentation p = OdpPage(Custom("Same") + Custom("Same") + Custom("Other"));
        Assert.Contains("3 shapes keep no fill: 'Same' ×2, 'Other'.", FillWarning(p));
    }

    [Fact]
    public void Control_one_shape_is_listed_once()
    {
        using Presentation p = OdpPage(Custom("Only"));
        Assert.Contains("1 shape keeps no fill: 'Only'.", FillWarning(p));
    }

    // ---- 2: an empty shape name reads like a missing one --------------------------------------------------------------

    [Fact]
    public void An_empty_shape_name_reads_as_unnamed()
    {
        using Presentation p = OdpPage(Custom(""));
        string m = FillWarning(p);
        Assert.Contains("1 shape keeps no fill: an unnamed custom-shape.", m);
        Assert.DoesNotContain("''", m);
    }

    [Fact]
    public void An_empty_and_a_missing_name_are_the_same_unnamed_kind()
    {
        using Presentation p = OdpPage(Custom("") + Custom(null));
        Assert.Contains("2 shapes keep no fill: an unnamed custom-shape ×2.", FillWarning(p));
    }

    // ---- 3: counts do not depend on the machine's culture ------------------------------------------------------------

    private static T UnderGerman<T>(Func<T> f)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            return f();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Grouped_count_uses_the_invariant_culture()
    {
        string shapes = string.Concat(Enumerable.Range(1, 1001).Select(i => Custom("Fictional " + i)));
        string m = UnderGerman(() =>
        {
            using Presentation p = OdpPage(shapes);
            return FillWarning(p);
        });
        Assert.Contains("1,001 shapes keep no fill", m);
        Assert.Contains("and 981 more.", m);
    }

    [Fact]
    public void Limit_messages_use_the_invariant_culture()
    {
        var b = new DeckBuilder();
        b.Slide(DeckBuilder.TextBox(2, DeckBuilder.Para("Fictional")));
        byte[] deck = b.Build();
        var ex = UnderGerman(() => Assert.Throws<SlidesSecurityLimitException>(
            () => Presentation.Load(new MemoryStream(deck), new SlidesReadOptions { MaxInputBytes = 1000 })));
        Assert.Contains("the limit is 1,000.", ex.Message);
        Assert.Contains($"The input is {deck.Length.ToString("N0", CultureInfo.InvariantCulture)} bytes", ex.Message);
    }

    [Fact]
    public void A_chain_of_one_saved_edit_reads_in_the_singular()
    {
        var ex = new SlidesSecurityLimitException(SlidesLimit.EditChain, 1, 0);
        Assert.Contains("a chain of 1 saved edit;", ex.Message);
    }

    [Fact]
    public void Every_limit_message_is_the_same_under_German_settings()
    {
        foreach (SlidesLimit limit in Enum.GetValues<SlidesLimit>())
        {
            string invariant = new SlidesSecurityLimitException(limit, 1234567, 1000, "/ppt/fictional.xml").Message;
            string german = UnderGerman(() => new SlidesSecurityLimitException(limit, 1234567, 1000, "/ppt/fictional.xml").Message);
            Assert.Equal(invariant, german);
            Assert.DoesNotContain("1.234.567", german);
        }
    }
}

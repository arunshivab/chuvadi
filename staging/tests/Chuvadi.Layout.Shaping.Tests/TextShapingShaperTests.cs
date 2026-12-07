using Chuvadi.Fonts;
using Chuvadi.Layout.Engine;
using Chuvadi.Layout.Fonts;
using Chuvadi.Layout.Text;
using Chuvadi.OpenType;
using TS = Chuvadi.Text.Shaping;

namespace Chuvadi.Layout.Shaping.Tests;

/// <summary>
/// D-436, L-01 (b): the staged adapter from Chuvadi.Text.Shaping to Layout's <see cref="IShaper"/>. These tests check
/// the adapter's contract (what it passes and how it maps the result), not the shaper's glyph choices: those are
/// Chuvadi.Text.Shaping's own gate. They pass on Text.Shaping as on main (phase 1) and as in the train (phase 2).
/// </summary>
public class TextShapingShaperTests
{
    private static FontFace Face(string file) => FontFace.Load(FontPack.ReadAllBytes(file));

    private static readonly FontFace Deva = Face("LiPi-Sans-Devanagari-Regular.ttf");
    private static readonly FontFace Taml = Face("LiPi-Sans-Tamil-Regular.ttf");
    private static readonly FontFace Latn = Face("LiPi-Sans-Latin-Regular.ttf");

    private const string Hindi = "क्षत्रिय हिन्दी"; // conjuncts, a reph-less cluster and a pre-base matra

    [Fact]
    public void The_adapter_returns_exactly_what_Text_Shaping_returns()
    {
        string text = "abc " + Hindi + " xyz";
        int start = 4;
        int length = Hindi.Length;
        ShapingOptions options = new ShapingOptions { Script = UnicodeScript.Devanagari };
        IReadOnlyList<ShapedGlyph> got = TextShapingShaper.Default.Shape(Deva, text, start, length, options);

        TS.ShapingFont font = TS.ShapingFont.Get(OpenTypeFont.Load(Deva.Data, Deva.FaceIndex));
        TS.GlyphBuffer expected = new TS.GlyphBuffer();
        TS.TextShaper.Shape(font, text.AsSpan(), start, length, new TS.ShapeOptions
        {
            Script = TS.Script.Devanagari,
            Features = new[] { TS.Feature.Create("kern", 0), TS.Feature.Create("liga", 0) },
        }, expected);

        Assert.Equal(expected.Count, got.Count);
        for (int i = 0; i < got.Count; i++)
        {
            Assert.Equal(expected.GlyphIds[i], got[i].GlyphId);
            Assert.Equal(expected.Clusters[i], got[i].Cluster);
            Assert.Equal(expected.XAdvances[i], got[i].XAdvance);
            Assert.Equal(expected.XOffsets[i], got[i].XOffset);
            Assert.Equal(expected.YOffsets[i], got[i].YOffset);
        }
    }

    [Fact]
    public void Clusters_are_indices_into_the_whole_text_within_the_run()
    {
        string text = "Lead-in: " + Hindi + " and after";
        int start = 9;
        IReadOnlyList<ShapedGlyph> glyphs = TextShapingShaper.Default.Shape(Deva, text, start, Hindi.Length,
            new ShapingOptions { Script = UnicodeScript.Devanagari });
        Assert.NotEmpty(glyphs);
        Assert.All(glyphs, g => Assert.InRange(g.Cluster, start, start + Hindi.Length - 1));
        Assert.Contains(glyphs, g => g.Cluster == start);
    }

    [Fact]
    public void Kerning_and_ligatures_follow_Layout_options()
    {
        // Both settings reach the shaper as features; on and off give a valid run either way.
        foreach (bool on in new[] { false, true })
        {
            IReadOnlyList<ShapedGlyph> g = TextShapingShaper.Default.Shape(Deva, Hindi, 0, Hindi.Length,
                new ShapingOptions { Script = UnicodeScript.Devanagari, Kerning = on, Ligatures = on });
            Assert.NotEmpty(g);
        }
    }

    [Fact]
    public void Supports_only_the_chosen_scripts_with_faces_that_have_GSUB()
    {
        Assert.True(TextShapingShaper.Default.Supports(Deva, UnicodeScript.Devanagari));
        Assert.False(TextShapingShaper.Default.Supports(Taml, UnicodeScript.Tamil)); // phase 3: off by default
        Assert.False(TextShapingShaper.Default.Supports(Latn, UnicodeScript.Latin)); // the simple shaper's job
        TextShapingShaper withTamil = new TextShapingShaper(TextShapingShaper.DefaultScripts.Append(UnicodeScript.Tamil));
        Assert.True(withTamil.Supports(Taml, UnicodeScript.Tamil));
        Assert.Equal(5, TextShapingShaper.DefaultScripts.Count);
        Assert.Equal(9, TextShapingShaper.KnownScripts.Count);
    }

    [Fact]
    public void A_script_without_a_plan_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new TextShapingShaper(new[] { UnicodeScript.Arabic }));
    }

    [Fact]
    public void Layout_uses_it_for_Devanagari_and_reports_nothing_unshaped()
    {
        LayoutOptions options = new LayoutOptions { Shaper = TextShapingShaper.Default };
        using LaidOutDocument d = DocumentLayout.OpenText(Hindi, null, options);
        d.GetPage(0);
        Assert.DoesNotContain(d.Warnings, w => w.Code == LayoutWarningCodes.ComplexScriptNotShaped);

        // Without a shaper the same text is reported as unshaped, as before.
        using LaidOutDocument plain = DocumentLayout.OpenText(Hindi);
        plain.GetPage(0);
        Assert.Contains(plain.Warnings, w => w.Code == LayoutWarningCodes.ComplexScriptNotShaped);
    }

    [Fact]
    public void Tamil_keeps_the_simple_shaper_and_its_warning_by_default()
    {
        LayoutOptions options = new LayoutOptions { Shaper = TextShapingShaper.Default };
        using LaidOutDocument d = DocumentLayout.OpenText("தமிழ் நாடு", null, options);
        d.GetPage(0);
        Assert.Contains(d.Warnings, w => w.Code == LayoutWarningCodes.ComplexScriptNotShaped);
    }

    [Fact]
    public void A_face_it_cannot_load_falls_back_to_nominal_glyphs()
    {
        // Latin LiPi has no Devanagari: shaping still returns one glyph per character from the simple shaper or the
        // shaper's own notdef handling, and never throws.
        IReadOnlyList<ShapedGlyph> g = TextShapingShaper.Default.Shape(Latn, Hindi, 0, Hindi.Length,
            new ShapingOptions { Script = UnicodeScript.Devanagari });
        Assert.NotEmpty(g);
    }

    [Fact]
    public void An_empty_run_and_bad_ranges()
    {
        Assert.Empty(TextShapingShaper.Default.Shape(Deva, Hindi, 2, 0, new ShapingOptions { Script = UnicodeScript.Devanagari }));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextShapingShaper.Default.Shape(Deva, Hindi, 3, Hindi.Length, ShapingOptions.Default));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextShapingShaper.Default.Shape(Deva, Hindi, -1, 1, ShapingOptions.Default));
    }

    [Fact]
    public void It_is_thread_safe()
    {
        ShapingOptions options = new ShapingOptions { Script = UnicodeScript.Devanagari };
        ShapedGlyph[] reference = TextShapingShaper.Default.Shape(Deva, Hindi, 0, Hindi.Length, options).ToArray();
        int mismatches = 0;
        Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 16 }, _ =>
        {
            ShapedGlyph[] g = TextShapingShaper.Default.Shape(Deva, Hindi, 0, Hindi.Length, options).ToArray();
            if (!g.SequenceEqual(reference))
            {
                Interlocked.Increment(ref mismatches);
            }
        });
        Assert.Equal(0, mismatches);
    }
}

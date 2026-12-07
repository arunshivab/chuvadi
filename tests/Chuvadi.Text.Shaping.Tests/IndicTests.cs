using System;
using System.Linq;
using Chuvadi.OpenType;
using Chuvadi.OpenType.Tests;
using Xunit;

namespace Chuvadi.Text.Shaping.Tests;

/// <summary>
/// The Indic engine (phase 2) on small built fonts: syllables, base and reph, reordering, the positional features,
/// old and new script tags, split matras, init, joiners, placeholders, the dotted circle and "Do Not Use" spellings
/// (R-TS-0043 to R-TS-0060).
/// </summary>
public class IndicTests
{
    // Glyphs of the built Devanagari font (1000 units per em; consonants 500, marks 0).
    private const int Space = 1, Ka = 2, Ta = 3, Ra = 4, Ssa = 5, AaSign = 6, ISign = 7, USign = 8, Anusvara = 9, Nukta = 10;
    private const int Halant = 11, AVowel = 12, One = 13, Nbsp = 14, Circle = 15, KaHalf = 16, TaHalf = 17, Reph = 18;
    private const int RaBelow = 19, Qa = 20, KSsa = 21, Visarga = 22;

    // Glyphs of the built Bengali font.
    private const int BKa = 2, BE = 3, BAa = 4, BCircle = 5, BEInit = 6;

    // Glyphs of the second built Bengali font (statement 6): halant, nukta, Na, Ya and their below and post forms.
    private const int JZw = 1, JKa = 2, JE = 3, JEInit = 4, JNa = 5, JHalant = 6, JNukta = 7, JYa = 8, JNaBelow = 9, JYaPost = 10;

    // Glyphs of the built Gurmukhi font (statement 7): GPOS 'mark' on the circle, 'abvm' on Ka; pstf for Ya.
    private const int UZw = 1, UKa = 2, UUu = 3, UAdak = 4, UCircle = 5, UYa = 6, UHalant = 7, UYaPost = 8, UYakash = 9;

    private static readonly ShapingFont Deva = Load(BuildDevanagari("dev2", withCircle: true));
    private static readonly ShapingFont DevaOld = Load(BuildDevanagari("deva", withCircle: true));
    private static readonly ShapingFont DevaNoCircle = Load(BuildDevanagari("dev2", withCircle: false));
    private static readonly ShapingFont Beng = Load(BuildBengali());
    private static readonly ShapingFont BengForms = Load(BuildBengaliForms());
    private static readonly ShapingFont Guru = Load(BuildGurmukhi());

    private static ShapingFont Load(byte[] font) => ShapingFont.Get(OpenTypeFont.Load(font));

    private static ShapedRun Shape(ShapingFont font, string text, Script script) =>
        TextShaper.Shape(font, text, new ShapeOptions { Script = script });

    private static int[] Glyphs(ShapingFont font, string text) => Shape(font, text, Script.Devanagari).Select(g => g.GlyphId).ToArray();

    private static int[] Clusters(ShapingFont font, string text) => Shape(font, text, Script.Devanagari).Select(g => g.Cluster).ToArray();

    // ---- Reordering ----

    [Fact]
    public void PreBaseMatraMovesBeforeTheConsonantAndTheClustersMerge()
    {
        Assert.Equal(new[] { ISign, Ka }, Glyphs(Deva, "\u0915\u093F"));
        Assert.Equal(new[] { 0, 0 }, Clusters(Deva, "\u0915\u093F"));
    }

    [Fact]
    public void PreBaseMatraGoesBeforeTheHalfForms()
    {
        // Ka + Halant + Ta + I: the half form leaves no standalone halant, so the matra goes to the start.
        Assert.Equal(new[] { ISign, KaHalf, Ta }, Glyphs(Deva, "\u0915\u094D\u0924\u093F"));
        Assert.Equal(new[] { 0, 0, 0 }, Clusters(Deva, "\u0915\u094D\u0924\u093F"));
    }

    [Fact]
    public void BelowBaseFormFollowsTheBaseAndAMatraAfterIt()
    {
        // Ra after a halant has a below-base form, so Ka is the base.
        Assert.Equal(new[] { Ka, RaBelow }, Glyphs(Deva, "\u0915\u094D\u0930"));
        Assert.Equal(new[] { Ka, RaBelow, USign }, Glyphs(Deva, "\u0915\u094D\u0930\u0941"));
    }

    [Fact]
    public void ConjunctLigatureFromAkhn()
    {
        Assert.Equal(new[] { KSsa }, Glyphs(Deva, "\u0915\u094D\u0937"));
    }

    [Fact]
    public void NuktaComposesAndASecondNuktaStaysWithoutACircle()
    {
        Assert.Equal(new[] { Qa }, Glyphs(Deva, "\u0915\u093C"));
        Assert.Equal(new[] { Qa, Nukta }, Glyphs(Deva, "\u0915\u093C\u093C"));
        Assert.Equal(new[] { Qa, Nukta }, Glyphs(Deva, "\u0958\u093C"));
    }

    // ---- Reph ----

    [Fact]
    public void RephMovesAfterTheBaseAndTheMatrasBeforeTheModifiers()
    {
        Assert.Equal(new[] { Ka, Reph }, Glyphs(Deva, "\u0930\u094D\u0915"));
        Assert.Equal(new[] { Ka, USign, Reph }, Glyphs(Deva, "\u0930\u094D\u0915\u0941"));
        Assert.Equal(new[] { Ka, Reph, Anusvara }, Glyphs(Deva, "\u0930\u094D\u0915\u0902"));
        Assert.Equal(new[] { 0, 0, 0 }, Clusters(Deva, "\u0930\u094D\u0915\u0902"));
    }

    [Fact]
    public void AJoinerAfterRaHalantStopsTheReph()
    {
        Assert.Equal(new[] { Ra, Halant, Space, Ka }, Glyphs(Deva, "\u0930\u094D\u200D\u0915"));
        Assert.Equal(new[] { Ra, Halant, Space, Ka }, Glyphs(Deva, "\u0930\u094D\u200C\u0915"));
    }

    // ---- Joiners ----

    [Fact]
    public void ZwnjAfterAHalantStopsTheHalfForm()
    {
        Assert.Equal(new[] { Ka, Halant, Space, Ta }, Glyphs(Deva, "\u0915\u094D\u200C\u0924"));
        Assert.Equal(new[] { KaHalf, Ta }, Glyphs(Deva, "\u0915\u094D\u0924"));
    }

    [Fact]
    public void AJoinerBetweenTheBaseAndAMarkGivesNoCircle()
    {
        Assert.Equal(new[] { Ka, Space, USign }, Glyphs(Deva, "\u0915\u200C\u0941"));
        Assert.Equal(new[] { 0, 1, 1 }, Clusters(Deva, "\u0915\u200C\u0941"));
        Assert.Equal(new[] { Ka, Space, Anusvara }, Glyphs(Deva, "\u0915\u200D\u0902"));
        Assert.Equal(new[] { 0, 0, 0 }, Clusters(Deva, "\u0915\u200D\u0902"));

        // The pre-base matra still moves to the front, across the ZWNJ.
        Assert.Equal(new[] { ISign, Ka, Space }, Glyphs(Deva, "\u0915\u200C\u093F"));
        Assert.Equal(new[] { 0, 0, 0 }, Clusters(Deva, "\u0915\u200C\u093F"));
    }

    [Fact]
    public void HalantPlusZwnjEndsTheSyllable()
    {
        // Statement 4 H2: the i-matra moves in front of Ta only, so Ta starts a new syllable.
        Assert.Equal(new[] { Ka, Halant, Space, ISign, Ta }, Glyphs(Deva, "\u0915\u094D\u200C\u0924\u093F"));
        Assert.Equal(new[] { 0, 0, 2, 3, 3 }, Clusters(Deva, "\u0915\u094D\u200C\u0924\u093F"));
    }

    [Fact]
    public void AJoinerBeforeAHalantGivesNoCircle()
    {
        // Statement 4 H3 1 to 3.
        Assert.Equal(new[] { Ka, Space, Halant }, Glyphs(Deva, "\u0915\u200C\u094D"));
        Assert.Equal(new[] { Ka, Space, Halant }, Glyphs(Deva, "\u0915\u200D\u094D"));

        // Before a nukta it does (H3 4).
        Assert.Equal(new[] { Ka, Space, Circle, Nukta }, Glyphs(Deva, "\u0915\u200C\u093C"));
    }

    [Fact]
    public void UnderAnOldTagAZwnjAfterAHalantJoinsTheClusterBeforeIt()
    {
        // Statement 4 F2 3: deva merges the ZWNJ into cluster 0; dev2 keeps it as its own cluster.
        Assert.Equal(new[] { 0, 0, 0 }, Clusters(DevaOld, "\u0915\u094D\u200C"));
        Assert.Equal(new[] { 0, 0, 2 }, Clusters(Deva, "\u0915\u094D\u200C"));
    }

    // ---- Dotted circle and placeholders ----

    [Fact]
    public void MarksWithNoBaseGetOneDottedCircle()
    {
        Assert.Equal(new[] { Circle, USign }, Glyphs(Deva, "\u0941"));
        Assert.Equal(new[] { ISign, Circle }, Glyphs(Deva, "\u093F"));
        Assert.Equal(new[] { Circle, USign, Anusvara }, Glyphs(Deva, "\u0941\u0902"));
        Assert.Equal(new[] { 0, 0, 0 }, Clusters(Deva, "\u0941\u0902"));
    }

    [Fact]
    public void RepeatedMatrasStayButASecondHalantBreaks()
    {
        Assert.Equal(new[] { Ka, USign, USign }, Glyphs(Deva, "\u0915\u0941\u0941"));
        Assert.Equal(new[] { Ka, Halant, Circle, Halant }, Glyphs(Deva, "\u0915\u094D\u094D"));
    }

    [Fact]
    public void AMatraAfterAModifierBreaksTheSyllable()
    {
        Assert.Equal(new[] { Ka, Anusvara, Circle, USign }, Glyphs(Deva, "\u0915\u0902\u0941"));
        Assert.Equal(new[] { Ka, Visarga, Anusvara }, Glyphs(Deva, "\u0915\u0903\u0902"));
    }

    [Fact]
    public void NothingIsInsertedWhenTheFontHasNoDottedCircle()
    {
        Assert.Equal(new[] { USign }, Glyphs(DevaNoCircle, "\u0941"));
        Assert.Equal(new[] { ISign }, Glyphs(DevaNoCircle, "\u093F"));
    }

    [Fact]
    public void NbspDigitsAndATypedCircleAreBases()
    {
        Assert.Equal(new[] { ISign, Nbsp }, Glyphs(Deva, "\u00A0\u093F"));
        Assert.Equal(new[] { One, USign }, Glyphs(Deva, "\u0967\u0941"));
        Assert.Equal(new[] { ISign, One }, Glyphs(Deva, "\u0967\u093F"));
        Assert.Equal(new[] { Circle, USign }, Glyphs(Deva, "\u25CC\u0941"));
    }

    [Fact]
    public void ALatinLetterIsNotABase()
    {
        // 'A' is not in the font: glyph 0, then the circle and the matra.
        Assert.Equal(new[] { 0, Circle, USign }, Glyphs(Deva, "A\u0941"));
    }

    [Fact]
    public void DoNotUseSpellingsGetACircle()
    {
        Assert.Equal(new[] { AVowel, Circle, AaSign }, Glyphs(Deva, "\u0905\u093E"));
        Assert.Equal(new[] { AVowel, USign }, Glyphs(Deva, "\u0905\u0941"));
    }

    // ---- Statement 6 ----

    [Fact]
    public void TheBasicFormsStayInsideTheSyllable()
    {
        // TRACE R-TS-0073
        // Ka + u + halant ends a syllable (the tail's M + H); the Ra after it starts the next, so the blwf ligature
        // Halant + Ra doesn't reach across (statement 6 J3 10, 12). On its own, Ka + halant + Ra takes it.
        Assert.Equal(new[] { Ka, USign, Halant, Ra }, Glyphs(Deva, "\u0915\u0941\u094D\u0930"));
        Assert.Equal(new[] { Ka, RaBelow }, Glyphs(Deva, "\u0915\u094D\u0930"));
    }

    [Fact]
    public void ABengaliNuktaAfterAHalantKeepsTheFormButYyaStartsASyllable()
    {
        // TRACE R-TS-0063
        // Statement 6 J1 2, 3: the nukta changes nothing; the below-base Na still forms. Controls 11, 12: plain Ya takes
        // its post form, Ya + nukta doesn't and starts a syllable of its own.
        Assert.Equal(new[] { JKa, JNaBelow, JNukta }, Shape(BengForms, "\u0995\u09CD\u09A8\u09BC", Script.Bengali).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { JKa, JYaPost }, Shape(BengForms, "\u0995\u09CD\u09AF", Script.Bengali).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { JKa, JHalant, JYa, JNukta }, Shape(BengForms, "\u0995\u09CD\u09AF\u09BC", Script.Bengali).Select(g => g.GlyphId).ToArray());
    }

    [Fact]
    public void InitIsNotUsedAfterAFormatCharacter()
    {
        // TRACE R-TS-0074
        // Statement 6 J2: no init after ZWJ, ZWNJ or U+00AD; init at the start and after a space.
        Assert.Equal(new[] { JEInit, JKa }, Shape(BengForms, "\u0995\u09C7", Script.Bengali).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { JZw, JEInit, JKa }, Shape(BengForms, " \u0995\u09C7", Script.Bengali).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { JZw, JE, JKa }, Shape(BengForms, "\u200D\u0995\u09C7", Script.Bengali).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { JZw, JE, JKa }, Shape(BengForms, "\u200C\u0995\u09C7", Script.Bengali).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { JZw, JE, JKa }, Shape(BengForms, "\u00AD\u0995\u09C7", Script.Bengali).Select(g => g.GlyphId).ToArray());
    }

    [Fact]
    public void AZwjStopsAMarkFeaturePositionButNotAnAbvmOne()
    {
        // TRACE R-TS-0076
        // Statement 7 K2: after a leading ZWJ the 'mark' position on the circle is stopped; ZWNJ never stops it; an
        // 'abvm' position on a consonant goes through a ZWJ.
        Assert.Equal(0, Shape(Guru, "\u200D\u0A42", Script.Gurmukhi)[2].XOffset);
        Assert.NotEqual(0, Shape(Guru, "\u200C\u0A42", Script.Gurmukhi)[2].XOffset);
        Assert.NotEqual(0, Shape(Guru, "\u0A42", Script.Gurmukhi)[1].XOffset);
        Assert.NotEqual(0, Shape(Guru, "\u0A15\u200D\u0A01", Script.Gurmukhi)[2].XOffset);
    }

    [Fact]
    public void AHalantOnTheCircleTakesAConsonantThatHasAForm()
    {
        // TRACE R-TS-0077
        // Statement 7 K1 21: the post-base Ya on the circle; control 21: Ka, which has no form, starts a new syllable.
        Assert.Equal(new[] { UCircle, UYaPost }, Shape(Guru, "\u0A4D\u0A2F", Script.Gurmukhi).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { UCircle, UHalant, UKa }, Shape(Guru, "\u0A4D\u0A15", Script.Gurmukhi).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 0, 1 }, Shape(Guru, "\u0A4D\u0A15", Script.Gurmukhi).Select(g => g.Cluster).ToArray());
    }

    [Fact]
    public void AYakashKeepsGurmukhiYaFromItsPostBaseForm()
    {
        // TRACE R-TS-0078
        // Statement 7 K3 1, 2 and control 17: Ya + yakash after a halant starts a syllable of its own.
        Assert.Equal(new[] { UKa, UYaPost }, Shape(Guru, "\u0A15\u0A4D\u0A2F", Script.Gurmukhi).Select(g => g.GlyphId).ToArray());
        ShapedRun run = Shape(Guru, "\u0A15\u0A4D\u0A2F\u0A75", Script.Gurmukhi);
        Assert.Equal(new[] { UKa, UHalant, UYa, UYakash }, run.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 0, 2, 2 }, run.Select(g => g.Cluster).ToArray());
        Assert.Equal(new[] { UCircle, UHalant, UYa, UYakash }, Shape(Guru, "\u0A4D\u0A2F\u0A75", Script.Gurmukhi).Select(g => g.GlyphId).ToArray());
    }

    // ---- Models ----

    [Fact]
    public void AnOldTagPlacesTheRephAfterAnExplicitHalantAsANewTagDoes()
    {
        // Ra + Halant + Ssa + Halant + Ta: Ssa has no half form, so its halant stays explicit, and both dev2 and deva put
        // the reph right after it (step b; R-TS-0053, R-TS-0072; statement 5 S5-5: deva and dev2 identical).
        Assert.Equal(new[] { Ssa, Halant, Reph, Ta }, Glyphs(Deva, "\u0930\u094D\u0937\u094D\u0924"));
        Assert.Equal(new[] { Ssa, Halant, Reph, Ta }, Glyphs(DevaOld, "\u0930\u094D\u0937\u094D\u0924"));
    }

    // ---- Positioning ----

    [Fact]
    public void AMarkAttachesToALigatedBelowBaseForm()
    {
        // mkmk: the u-matra on the below-base Ra that blwf made from Halant + Ra (R-TS-0026).
        ShapedRun run = Shape(Deva, "\u0915\u094D\u0930\u0941", Script.Devanagari);
        Assert.Equal(USign, run[2].GlyphId);
        Assert.Equal(-50, run[2].XOffset);
        Assert.Equal(-200, run[2].YOffset);
    }

    // ---- Script detection (R6-1, R-TS-0061) ----

    [Fact]
    public void DetectIsTheDefaultScript()
    {
        Assert.Equal(default(Script), Script.Detect);
        Assert.Equal(Script.Detect, ShapeOptions.Default.Script);
        Assert.Equal(Script.Detect, new ShapeOptions().Script);
        Assert.Equal("Detect", Script.Detect.ToString());
    }

    [Theory]
    [InlineData("\u0915\u093F")]
    [InlineData("\u0930\u094D\u0915\u0941")]
    [InlineData("12 \u0915\u093F")]
    [InlineData("\u0301\u0915\u094D\u0924\u093F")]
    [InlineData("\u0964\u0941")]
    public void DetectedScriptShapesLikeTheExplicitOne(string text)
    {
        // Common (digits, space, U+0964 danda) and Inherited (U+0301) characters before the first letter are skipped.
        int[] detected = TextShaper.Shape(Deva, text).Select(g => g.GlyphId).ToArray();
        int[] explicitScript = Glyphs(Deva, text);
        Assert.Equal(explicitScript, detected);
    }

    [Fact]
    public void ARunWithNoLetterIsShapedAsLatin()
    {
        int[] detected = TextShaper.Shape(Deva, "12 \u0964").Select(g => g.GlyphId).ToArray();
        int[] latin = TextShaper.Shape(Deva, "12 \u0964", new ShapeOptions { Script = Script.Latin }).Select(g => g.GlyphId).ToArray();
        Assert.Equal(latin, detected);
    }

    [Fact]
    public void DetectionReadsTheRunNotItsContext()
    {
        // The run is "ab" after Devanagari context: Latin, so the context's i-matra rules don't apply.
        string text = "\u0915\u093Fab";
        GlyphBuffer detected = new GlyphBuffer();
        TextShaper.Shape(Deva, text, 2, 2, null, detected);
        GlyphBuffer latin = new GlyphBuffer();
        TextShaper.Shape(Deva, text, 2, 2, new ShapeOptions { Script = Script.Latin }, latin);
        Assert.Equal(latin.GlyphIds.ToArray(), detected.GlyphIds.ToArray());

        // And the Devanagari run before it is detected as Devanagari.
        GlyphBuffer deva = new GlyphBuffer();
        TextShaper.Shape(Deva, text, 0, 2, null, deva);
        Assert.Equal(new[] { ISign, Ka }, deva.GlyphIds.ToArray());
    }

    [Fact]
    public void DetectedShapingDoesNotAllocate()
    {
        // Words the font covers, so no diagnostic is raised (a diagnostic's message allocates, by design). The last
        // one starts with a space (Common), which detection skips.
        string[] words = { "\u0915\u094D\u0924\u093F", "\u0930\u094D\u0915", "\u0941\u0902", " \u0915\u0941" };
        GlyphBuffer buffer = new GlyphBuffer();
        for (int i = 0; i < 2000; i++)
        {
            foreach (string w in words)
            {
                TextShaper.Shape(Deva, w, 0, w.Length, null, buffer);
            }
        }

        long smallest = long.MaxValue;
        for (int window = 0; window < 3; window++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                foreach (string w in words)
                {
                    TextShaper.Shape(Deva, w, 0, w.Length, null, buffer);
                }
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, smallest);
    }

    // ---- Resources ----

    [Fact]
    public void IndicShapingIntoABufferDoesNotAllocate()
    {
        // As the phase-1 test: warm up, then the smallest of three windows must be 0 (a one-off runtime allocation
        // can land in one window under load).
        string[] words = { "\u0930\u094D\u0937\u094D\u0924", "\u0915\u094D\u0924\u093F", "\u0941\u0902", "\u0915\u200C\u093F" };
        ShapeOptions options = new ShapeOptions { Script = Script.Devanagari };
        GlyphBuffer buffer = new GlyphBuffer();
        for (int i = 0; i < 2000; i++)
        {
            foreach (string w in words)
            {
                TextShaper.Shape(Deva, w, 0, w.Length, options, buffer);
            }
        }

        long smallest = long.MaxValue;
        for (int window = 0; window < 3; window++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                foreach (string w in words)
                {
                    TextShaper.Shape(Deva, w, 0, w.Length, options, buffer);
                }
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, smallest);
    }

    // ---- Bengali ----

    [Fact]
    public void TwoPartMatraSplitsAndInitAppliesAtTheStartOfAWord()
    {
        ShapedRun run = Shape(Beng, "\u0995\u09CB", Script.Bengali);
        Assert.Equal(new[] { BEInit, BKa, BAa }, run.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 0, 0 }, run.Select(g => g.Cluster).ToArray());

        run = Shape(Beng, " \u0995\u09CB", Script.Bengali);
        Assert.Equal(new[] { 1, BEInit, BKa, BAa }, run.Select(g => g.GlyphId).ToArray());
    }

    [Fact]
    public void InitDoesNotApplyInsideAWord()
    {
        ShapedRun run = Shape(Beng, "\u0995\u0995\u09CB", Script.Bengali);
        Assert.Equal(new[] { BKa, BE, BKa, BAa }, run.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 1, 1, 1 }, run.Select(g => g.Cluster).ToArray());
    }

    [Fact]
    public void BengaliBrokenSyllableUsesTheCircle()
    {
        ShapedRun run = Shape(Beng, "\u09C7", Script.Bengali);
        Assert.Equal(new[] { BEInit, BCircle }, run.Select(g => g.GlyphId).ToArray());
    }

    // ---- Fonts ----

    private static byte[] BuildDevanagari(string scriptTag, bool withCircle)
    {
        int[] advances = new int[23];
        Array.Fill(advances, 500);
        foreach (int mark in new[] { USign, Anusvara, Nukta, Halant, Reph, RaBelow })
        {
            advances[mark] = 0;
        }

        advances[Space] = 250;
        advances[ISign] = 250;
        advances[AaSign] = 250;
        advances[Nbsp] = 250;

        (int, int, int)[] ranges =
        {
            (0x20, 0x20, Space), (0xA0, 0xA0, Nbsp), (0x0902, 0x0902, Anusvara), (0x0903, 0x0903, Visarga),
            (0x0905, 0x0905, AVowel), (0x0915, 0x0915, Ka), (0x0924, 0x0924, Ta), (0x0930, 0x0930, Ra),
            (0x0937, 0x0937, Ssa), (0x093C, 0x093C, Nukta), (0x093E, 0x093E, AaSign), (0x093F, 0x093F, ISign),
            (0x0941, 0x0941, USign), (0x094D, 0x094D, Halant), (0x0958, 0x0958, Qa), (0x0967, 0x0967, One),
            (0x25CC, 0x25CC, Circle),
        };
        if (!withCircle)
        {
            ranges = ranges.Where(r => r.Item1 != 0x25CC).ToArray();
        }

        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12, ranges)));

        // GSUB lookups, in LookupList order: nukt, akhn, rphf, blwf, half.
        Node nukt = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(Ka)).U16(1).O16(L.List(L.N().U16(Qa, 2, Nukta))));
        Node akhn = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(Ka)).U16(1).O16(L.List(L.N().U16(KSsa, 3, Halant, Ssa))));
        Node rphf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(Ra)).U16(1).O16(L.List(L.N().U16(Reph, 2, Halant))));
        Node blwf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(Halant)).U16(1).O16(L.List(L.N().U16(RaBelow, 2, Ra))));
        Node half = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(Ka, Ta)).U16(2)
            .O16(L.List(L.N().U16(KaHalf, 2, Halant))).O16(L.List(L.N().U16(TaHalf, 2, Halant))));
        Node gsub = L.LayoutTable(Scripts(scriptTag, 5),
            Features(("akhn", L.Feature(1)), ("blwf", L.Feature(3)), ("half", L.Feature(4)), ("nukt", L.Feature(0)), ("rphf", L.Feature(2))),
            L.List(nukt, akhn, rphf, blwf, half));

        // GPOS: mark-to-mark, the u-matra on the below-base Ra.
        Node mark1Array = L.N().U16(1).U16(0).O16(L.Anchor1(50, 0));
        Node mark2Array = L.N().U16(1).O16(L.Anchor1(0, -200));
        Node mkmk = L.Lookup(6, 0, 0, L.N().U16(1).O16(L.Cov1(USign)).O16(L.Cov1(RaBelow)).U16(1).O16(mark1Array).O16(mark2Array));
        Node gpos = L.LayoutTable(Scripts(scriptTag, 1), Features(("mkmk", L.Feature(0))), L.List(mkmk));

        // GDEF: consonants, vowels and spacing signs are bases; the rest marks.
        Node gdef = L.N().U16(1, 0).O16(L.Class2((Space, Ra, 1), (Ssa, ISign, 1), (USign, Halant, 3), (AVowel, Circle, 1),
            (KaHalf, TaHalf, 1), (Reph, RaBelow, 3), (Qa, Visarga, 1))).O16(null).O16(null).O16(null);

        return FontBuilder.Basic(23, unitsPerEm: 1000, advances: advances)
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Table("GPOS", gpos.Build()).Table("GDEF", gdef.Build()).Build();
    }

    /// <summary>
    /// Bengali with blwf (Halant + Na), pstf (Halant + Ya) and init (the e-sign), for statement 6.
    /// </summary>
    private static byte[] BuildBengaliForms()
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, JZw), (0xAD, 0xAD, JZw), (0x0995, 0x0995, JKa), (0x09A8, 0x09A8, JNa), (0x09AF, 0x09AF, JYa),
            (0x09BC, 0x09BC, JNukta), (0x09C7, 0x09C7, JE), (0x09CD, 0x09CD, JHalant), (0x200C, 0x200D, JZw))));
        Node init = L.Lookup(1, 0, 0, L.N().U16(2).O16(L.Cov1(JE)).U16(1, JEInit));
        Node blwf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(JHalant)).U16(1).O16(L.List(L.N().U16(JNaBelow, 2, JNa))));
        Node pstf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(JHalant)).U16(1).O16(L.List(L.N().U16(JYaPost, 2, JYa))));
        Node gsub = L.LayoutTable(Scripts("bng2", 3),
            Features(("blwf", L.Feature(1)), ("init", L.Feature(0)), ("pstf", L.Feature(2))), L.List(init, blwf, pstf));
        int[] advances = { 500, 0, 500, 250, 250, 500, 0, 0, 500, 0, 0 };
        return FontBuilder.Basic(11, unitsPerEm: 1000, advances: advances).Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    /// <summary>
    /// Gurmukhi with pstf (Halant + Ya), a 'mark' MarkToBase lookup (uu on the circle) and an 'abvm' one (adak bindi on
    /// Ka), for statement 7.
    /// </summary>
    private static byte[] BuildGurmukhi()
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, UZw), (0x0A01, 0x0A01, UAdak), (0x0A15, 0x0A15, UKa), (0x0A2F, 0x0A2F, UYa), (0x0A42, 0x0A42, UUu),
            (0x0A4D, 0x0A4D, UHalant), (0x0A75, 0x0A75, UYakash), (0x200C, 0x200D, UZw), (0x25CC, 0x25CC, UCircle))));
        Node pstf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(UHalant)).U16(1).O16(L.List(L.N().U16(UYaPost, 2, UYa))));
        Node gsub = L.LayoutTable(Scripts("gur2", 1), Features(("pstf", L.Feature(0))), L.List(pstf));

        Node uuOnCircle = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(UUu)).O16(L.Cov1(UCircle)).U16(1)
            .O16(L.N().U16(1).U16(0).O16(L.Anchor1(0, 0))).O16(L.N().U16(1).O16(L.Anchor1(-100, 0))));
        Node adakOnKa = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(UAdak)).O16(L.Cov1(UKa)).U16(1)
            .O16(L.N().U16(1).U16(0).O16(L.Anchor1(0, 0))).O16(L.N().U16(1).O16(L.Anchor1(-100, 0))));
        Node gpos = L.LayoutTable(Scripts("gur2", 2), Features(("abvm", L.Feature(1)), ("mark", L.Feature(0))), L.List(uuOnCircle, adakOnKa));

        Node gdef = L.N().U16(1, 0).O16(L.Class2((UKa, UKa, 1), (UUu, UAdak, 3), (UCircle, UYa, 1), (UHalant, UYakash, 3)))
            .O16(null).O16(null).O16(null);
        int[] advances = { 500, 0, 500, 0, 0, 500, 500, 0, 500, 0 };
        return FontBuilder.Basic(10, unitsPerEm: 1000, advances: advances)
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Table("GPOS", gpos.Build()).Table("GDEF", gdef.Build()).Build();
    }

    private static byte[] BuildBengali()
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, 1), (0x0995, 0x0995, BKa), (0x09BE, 0x09BE, BAa), (0x09C7, 0x09C7, BE), (0x25CC, 0x25CC, BCircle))));
        Node init = L.Lookup(1, 0, 0, L.N().U16(2).O16(L.Cov1(BE)).U16(1, BEInit));
        Node gsub = L.LayoutTable(Scripts("bng2", 1), Features(("init", L.Feature(0))), L.List(init));
        return FontBuilder.Basic(7, unitsPerEm: 1000, advances: new[] { 500, 250, 500, 250, 250, 500, 250 })
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    /// <summary>A script list with one script, whose default language system lists features 0..count-1.</summary>
    private static Node Scripts(string tag, int featureCount)
    {
        int[] all = Enumerable.Range(0, featureCount).ToArray();
        return L.N().U16(1).TagField(tag).O16(L.N().O16(L.LangSys(0xFFFF, all)).U16(0));
    }

    private static Node Features(params (string Tag, Node Feature)[] features)
    {
        Node n = L.N().U16(features.Length);
        foreach ((string t, Node f) in features)
        {
            n.TagField(t).O16(f);
        }

        return n;
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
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
    private static readonly ShapingFont GuruJoinerMarks = Load(BuildGurmukhi(joinersAreMarks: true));
    private static readonly ShapingFont TeluChain = Load(BuildTeluguChain());
    private static readonly ShapingFont TeluSwap = Load(BuildTeluguSwap());
    private static readonly ShapingFont GuruMarkAdvance = Load(BuildGurmukhiMarkAdvance());
    private static readonly ShapingFont KndaSigns = Load(BuildKannadaSigns());
    private static readonly ShapingFont DevaZwnj = Load(BuildDevanagariZwnj());
    private static readonly ShapingFont DevaKssa = Load(BuildDevanagariKssa());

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
    public void AFontThatClassesItsZwjAsAMarkLetsMarkPositionsPastIt()
    {
        // TRACE R-TS-0106
        // Statement 11, correcting K2: the font, not the script, decides.
        Assert.Equal(0, Shape(Guru, "\u200D\u0A42", Script.Gurmukhi)[2].XOffset);
        Assert.NotEqual(0, Shape(GuruJoinerMarks, "\u200D\u0A42", Script.Gurmukhi)[2].XOffset);
    }

    [Fact]
    public void SeveralJoinersMayStandBeforeAVowelSign()
    {
        // TRACE R-TS-0107
        // Statement 11 Q1 4: two ZWNJs, one syllable, no circle.
        Assert.Equal(new[] { UKa, UZw, UZw, UUu }, Shape(Guru, "\u0A15\u200C\u200C\u0A42", Script.Gurmukhi).Select(g => g.GlyphId).ToArray());
    }

    [Fact]
    public void TheCircleAndAPlaceholderTakeEveryConsonantThatHasAForm()
    {
        // TRACE R-TS-0093
        // Statement 10 P3-A5 3 and control 4: two below-base forms on the circle, and on an NBSP.
        ShapedRun circle = Shape(TeluChain, "\u0C4D\u0C15\u0C4D\u0C37", Script.Telugu);
        Assert.Equal(new[] { TCircle, TKaBelow, TSsaBelow }, circle.Select(g => g.GlyphId).ToArray());
        Assert.All(circle, g => Assert.Equal(0, g.Cluster));
        Assert.Equal(new[] { TNbsp, TKaBelow, TSsaBelow }, Shape(TeluChain, "\u00A0\u0C4D\u0C15\u0C4D\u0C37", Script.Telugu).Select(g => g.GlyphId).ToArray());
    }

    [Fact]
    public void ASyllableLigatureDoesNotLookPastAZwj()
    {
        // TRACE R-TS-0109
        // Statement 11 Q2 control 21: Telugu Ka + ZWJ + ai takes no ligature in the presentation forms.
        Assert.Equal(new[] { TKaE }, Shape(TeluChain, "\u0C15\u0C46", Script.Telugu).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { TKa, TZw, TE }, Shape(TeluChain, "\u0C15\u200D\u0C46", Script.Telugu).Select(g => g.GlyphId).ToArray());
    }

    [Fact]
    public void ASyllableContextInputDoesNotLookPastAZwj()
    {
        // TRACE R-TS-0119
        // Statement 17 P3-A16 3: a context in 'abvs' whose input is Ka + e (here a swap) doesn't match across a ZWJ.
        Assert.Equal(new[] { FE, FKa }, Shape(TeluSwap, "\u0C15\u0C46", Script.Telugu).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { FKa, FZw, FE }, Shape(TeluSwap, "\u0C15\u200D\u0C46", Script.Telugu).Select(g => g.GlyphId).ToArray());
    }

    [Fact]
    public void ABrokenSyllableFromAVowelSignKeepsAJoinerBeforeAModifier()
    {
        // TRACE R-TS-0139
        // Statement 17 P3-A18 control 5: i + ZWJ + candrabindu with no base: one circle, the i and the ZWJ in front of it.
        ShapedRun run = Shape(DevaZwnj, "\u093F\u200D\u0901", Script.Devanagari);
        Assert.Equal(new[] { ZI, ZZw, ZCircle, ZCandrabindu }, run.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 0, 0, 0 }, run.Select(g => g.Cluster).ToArray());
    }

    [Fact]
    public void TheCircleAndMarkAfterAMovedZwnjKeepTheZwnjsCluster()
    {
        // TRACE R-TS-0097
        // Statement 10 P3-A8 2: the ZWNJ's glyph moves in front of the anusvara and joins the syllable's cluster; the
        // circle and candrabindu after it keep the ZWNJ's cluster 2. Control 6: the same with the vowel sign u.
        ShapedRun run = Shape(KndaSigns, "\u0CA2\u0C82\u200C\u0C81", Script.Kannada);
        Assert.Equal(new[] { KDdha, KZw, KAnusvara, KCircle, KCandrabindu }, run.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 0, 0, 2, 2 }, run.Select(g => g.Cluster).ToArray());
        run = Shape(KndaSigns, "\u0CA2\u0C82\u0CF3\u200C\u0C81", Script.Kannada);
        Assert.Equal(new[] { 0, 0, 0, 0, 3, 3 }, run.Select(g => g.Cluster).ToArray());
    }

    [Fact]
    public void AKannadaSyllableTakesAtMostTwoModifiers()
    {
        // TRACE R-TS-0128
        // Statement 13 Q6 1 to 4 and controls 7, 8, 9: two modifiers of any kind stay; the third takes a circle.
        Assert.DoesNotContain(KCircle, Shape(KndaSigns, "\u0CA2\u0CF3\u0C81", Script.Kannada).Select(g => g.GlyphId));
        Assert.DoesNotContain(KCircle, Shape(KndaSigns, "\u0CA2\u0CF3\u0CF3", Script.Kannada).Select(g => g.GlyphId));
        Assert.DoesNotContain(KCircle, Shape(KndaSigns, "\u0CA2\u0CF3\u0C82", Script.Kannada).Select(g => g.GlyphId));
        Assert.Equal(new[] { KDdha, KAnusvara, KAnusvara, KCircle, KAnusvara }, Shape(KndaSigns, "\u0CA2\u0C82\u0C82\u0C82", Script.Kannada).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { KDdha, KAboveRight, KAboveRight, KCircle, KAboveRight }, Shape(KndaSigns, "\u0CA2\u0CF3\u0CF3\u0CF3", Script.Kannada).Select(g => g.GlyphId).ToArray());
    }

    [Fact]
    public void AZwnjAfterAVowelSignKeepsTheModifierInTheSyllable()
    {
        // TRACE R-TS-0129
        // Statement 13 Q7 control 10: Ka + u + ZWNJ + candrabindu, no circle; the ZWNJ and candrabindu keep cluster 2.
        ShapedRun run = Shape(DevaZwnj, "\u0915\u0941\u200C\u0901", Script.Devanagari);
        Assert.Equal(new[] { ZKa, ZU, ZZw, ZCandrabindu }, run.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 0, 2, 2 }, run.Select(g => g.Cluster).ToArray());
    }

    [Fact]
    public void AMovedZwnjTakesTheMergedClusterAlone()
    {
        // TRACE R-TS-0130
        // Statement 13 Q7 control 9: the i goes before Ka and the ZWNJ with it; the candrabindu keeps the ZWNJ's 2.
        ShapedRun run = Shape(DevaZwnj, "\u0915\u093F\u200C\u0901", Script.Devanagari);
        Assert.Equal(new[] { ZI, ZZw, ZKa, ZCandrabindu }, run.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 0, 0, 2 }, run.Select(g => g.Cluster).ToArray());

        // Q7 1: the ZWNJ moves in front of the anusvara; the circle and candrabindu of the next syllable keep 2.
        run = Shape(DevaZwnj, "\u0915\u0902\u200C\u0901", Script.Devanagari);
        Assert.Equal(new[] { ZKa, ZZw, ZAnusvara, ZCircle, ZCandrabindu }, run.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 0, 0, 2, 2 }, run.Select(g => g.Cluster).ToArray());
    }

    [Fact]
    public void TheDefaultEngineZeroesEveryMarkAdvance()
    {
        // TRACE R-TS-0136
        // Statement 15 Q3 9, controls 6 to 8: under the default engine a GDEF mark has advance 0 whether or not a lookup
        // attaches it (here nothing does: the font's GPOS has no latn script). The Indic engine keeps it (R-TS-0103).
        ShapedRun latin = Shape(GuruMarkAdvance, "\u0A15\u0A01", Script.Latin);
        Assert.Equal(new[] { 500, 0 }, latin.Select(g => g.XAdvance).ToArray());
        Assert.Equal(300, Shape(GuruMarkAdvance, "\u0A15\u0A01", Script.Gurmukhi)[1].XAdvance);
    }

    [Fact]
    public void AnIndicScriptTheFontDoesNotDeclareZeroesMarkAdvancesAsInLatin()
    {
        // TRACE R-TS-0137
        // Statements 15 (restated rows 6, 7, 10; Bench's S18, D-615), 19 (D-633), 20 (D-645) and 21 (D-653): x + U+0323 in a font whose
        // layout tables declare only DFLT and latn, like the pack's Latin font (DFLT is how Tamil text still gets the
        // 'mark' lookup). Shaped as Tamil or Devanagari the dot below ends at advance 0, as in Latin: the Indic engine
        // keeps a mark's advance (R-TS-0103) only when the font's GSUB declares the script, by its new or old tag. A
        // glyph that isn't a GDEF mark keeps its advance either way, attached or not.
        ShapingFont undeclared = Load(BuildLatinDotBelow(new[] { "DFLT", "latn" }, null, markClass: true));
        foreach (Script script in new[] { Script.Latin, Script.Tamil, Script.Devanagari })
        {
            ShapedRun run = Shape(undeclared, "x\u0323", script);
            Assert.Equal(new[] { LX, LDotBelow }, run.Select(g => g.GlyphId).ToArray());
            Assert.Equal(new[] { 600, 0 }, run.Select(g => g.XAdvance).ToArray());
            Assert.Equal(-1050, run[1].XOffset); // the anchor (-450) from the pen after x (600)
        }

        // Statement 19: GSUB decides. The script's tag (new or old) in GSUB only keeps the advance, attached or not; in
        // GPOS only it doesn't count, the same as no table naming it; in both it keeps the advance.
        foreach ((string tag, Script script) in new[] { ("tml2", Script.Tamil), ("taml", Script.Tamil), ("dev2", Script.Devanagari) })
        {
            ShapingFont gsubOnly = Load(BuildLatinDotBelow(new[] { "DFLT", "latn" }, tag, markClass: true));
            ShapingFont gposOnly = Load(BuildLatinDotBelow(new[] { "DFLT", "latn", tag }, null, markClass: true));
            ShapingFont both = Load(BuildLatinDotBelow(new[] { "DFLT", "latn", tag }, tag, markClass: true));
            Assert.Equal(495, Shape(gsubOnly, "x\u0323", script)[1].XAdvance);
            Assert.Equal(0, Shape(gposOnly, "x\u0323", script)[1].XAdvance);
            Assert.Equal(495, Shape(both, "x\u0323", script)[1].XAdvance);
            Assert.Equal(-1050, Shape(gposOnly, "x\u0323", script)[1].XOffset); // attachment is the same either way
            Assert.Equal(0, Shape(both, "x\u0323", Script.Latin)[1].XAdvance);
        }

        // The other Indic tag doesn't declare this script: dev2 in GSUB doesn't keep a Tamil mark's advance.
        Assert.Equal(0, Shape(Load(BuildLatinDotBelow(new[] { "DFLT", "latn" }, "dev2", markClass: true)), "x\u0323", Script.Tamil)[1].XAdvance);

        // Statement 20: mixed tags count both ways round (GSUB's tag alone decides), a GSUB record with no features
        // counts (every GSUB record these fixtures add has none), and another Indic script in GPOS changes nothing.
        foreach ((string gsubTag, string gposTag, Script script) in new[]
        {
            ("tml2", "taml", Script.Tamil), ("taml", "tml2", Script.Tamil), ("dev2", "deva", Script.Devanagari), ("deva", "dev2", Script.Devanagari),
        })
        {
            ShapingFont mixed = Load(BuildLatinDotBelow(new[] { "DFLT", "latn", gposTag }, gsubTag, markClass: true));
            Assert.Equal(495, Shape(mixed, "x\u0323", script)[1].XAdvance);
            Assert.Equal(-1050, Shape(mixed, "x\u0323", script)[1].XOffset);
        }

        ShapingFont tamilGsubDevaGpos = Load(BuildLatinDotBelow(new[] { "DFLT", "dev2", "latn" }, "tml2", markClass: true));
        Assert.Equal(495, Shape(tamilGsubDevaGpos, "x\u0323", Script.Tamil)[1].XAdvance);
        Assert.Equal(0, Shape(tamilGsubDevaGpos, "x\u0323", Script.Devanagari)[1].XAdvance);
        Assert.Equal(495, Shape(Load(BuildLatinDotBelow(new[] { "DFLT", "latn" }, "deva", markClass: true)), "x\u0323", Script.Devanagari)[1].XAdvance);

        // Statement 21: a GSUB record with no DefaultLangSys, only a named language system, still counts, and the
        // buffer's language changes nothing (named, not named, or another script's); a language can't stand in for a
        // missing tag.
        foreach ((string tag, string lang, Script script) in new[] { ("tml2", "TAM ", Script.Tamil), ("taml", "TAM ", Script.Tamil), ("dev2", "HIN ", Script.Devanagari) })
        {
            ShapingFont languageOnly = Load(BuildLatinDotBelow(new[] { "DFLT", "latn" }, tag, markClass: true, gsubLanguageOnly: lang));
            foreach (string? bcp47 in new[] { null, "ta", "hi", "en" })
            {
                ShapeOptions options = new ShapeOptions { Script = script, Language = bcp47 is null ? Language.Default : Language.FromBcp47(bcp47) };
                ShapedRun run = TextShaper.Shape(languageOnly, "x\u0323", options);
                Assert.Equal(495, run[1].XAdvance);
                Assert.Equal(-1050, run[1].XOffset);
            }
        }

        foreach (string bcp47 in new[] { "ta", "en" })
        {
            ShapeOptions options = new ShapeOptions { Script = Script.Tamil, Language = Language.FromBcp47(bcp47) };
            Assert.Equal(0, TextShaper.Shape(undeclared, "x\u0323", options)[1].XAdvance);
            ShapeOptions latin = new ShapeOptions { Script = Script.Latin, Language = Language.FromBcp47(bcp47) };
            Assert.Equal(0, TextShaper.Shape(undeclared, "x\u0323", latin)[1].XAdvance);
        }

        ShapingFont noMarkClass = Load(BuildLatinDotBelow(new[] { "DFLT", "latn" }, null, markClass: false));
        Assert.Equal(495, Shape(noMarkClass, "x\u0323", Script.Tamil)[1].XAdvance);
        Assert.Equal(495, Shape(noMarkClass, "x\u0323", Script.Latin)[1].XAdvance);
    }

    [Fact]
    public void ALigatureWithTheBaseTakesTheBasesMask()
    {
        // TRACE R-TS-0133
        // Statement 1 Q1 13: Ka + H + Ssa + H keeps the KSSA conjunct with a visible halant; 'half' doesn't take it,
        // because the conjunct holds the base. Before another consonant it isn't the base, and 'half' does.
        Assert.Equal(new[] { XKssa, XHalant }, Shape(DevaKssa, "\u0915\u094D\u0937\u094D", Script.Devanagari).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { XKssaHalf, XTa }, Shape(DevaKssa, "\u0915\u094D\u0937\u094D\u0924", Script.Devanagari).Select(g => g.GlyphId).ToArray());
    }

    [Fact]
    public void ThreeModifiersTakeACircleInEveryScript()
    {
        // TRACE R-TS-0135
        // Statement 16 Q8 1 and control 1: Devanagari keeps two anusvaras; the third goes on a circle, and a fourth
        // joins it there.
        Assert.Equal(new[] { ZKa, ZAnusvara, ZAnusvara }, Shape(DevaZwnj, "\u0915\u0902\u0902", Script.Devanagari).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { ZKa, ZAnusvara, ZAnusvara, ZCircle, ZAnusvara }, Shape(DevaZwnj, "\u0915\u0902\u0902\u0902", Script.Devanagari).Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { ZKa, ZAnusvara, ZAnusvara, ZCircle, ZAnusvara, ZAnusvara }, Shape(DevaZwnj, "\u0915\u0902\u0902\u0902\u0902", Script.Devanagari).Select(g => g.GlyphId).ToArray());
    }

    [Fact]
    public void OneJoinerAfterAVowelSignStaysTwoBreakTheSyllable()
    {
        // TRACE R-TS-0134
        // Statement 16 Q9 1: a ZWJ keeps the candrabindu in the syllable (cluster 0); Q9 5: with two ZWNJs the second
        // starts a broken syllable, its circle in the second ZWNJ's cluster.
        ShapedRun zwj = Shape(DevaZwnj, "\u0915\u0941\u200D\u0901", Script.Devanagari);
        Assert.Equal(new[] { ZKa, ZU, ZZw, ZCandrabindu }, zwj.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 0, 0, 0 }, zwj.Select(g => g.Cluster).ToArray());
        ShapedRun two = Shape(DevaZwnj, "\u0915\u0941\u200C\u200C\u0901", Script.Devanagari);
        Assert.Equal(new[] { ZKa, ZU, ZZw, ZCircle, ZZw, ZCandrabindu }, two.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 0, 2, 3, 3, 3 }, two.Select(g => g.Cluster).ToArray());
    }

    [Fact]
    public void ACandrabinduAfterTheAnusvaraAboveRightTakesACircle()
    {
        // TRACE R-TS-0098
        // Statement 10 P3-A8 4: Ddha + anusvara + U+0CF3 + candrabindu: a circle for the candrabindu (the third
        // modifier, R-TS-0128), all in cluster 0.
        // Control 1: after the anusvara alone the candrabindu needs none.
        ShapedRun run = Shape(KndaSigns, "\u0CA2\u0C82\u0CF3\u0C81", Script.Kannada);
        Assert.Equal(new[] { KDdha, KAnusvara, KAboveRight, KCircle, KCandrabindu }, run.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 0, 0, 0, 0 }, run.Select(g => g.Cluster).ToArray());
        Assert.DoesNotContain(KCircle, Shape(KndaSigns, "\u0CA2\u0C82\u0C81", Script.Kannada).Select(g => g.GlyphId));
    }

    private static int[] FeatureGlyphs(string feature, string text, Script script, params Feature[] features) =>
        TextShaper.Shape(Load(BuildLigatureIn(feature)), text, new ShapeOptions { Script = script, Features = features }).Select(g => g.GlyphId).ToArray();

    [Fact]
    public void CcmpAndLoclStayInTheSyllableButLookPastAZwj()
    {
        // TRACE R-TS-0125
        // Statement 12 Q5 feature table and controls 5, 6: Ka + ZWJ + e forms the ligature in 'ccmp' and 'locl'; f + i
        // under an Indic script (two syllables) forms nothing there, and does under Latin.
        foreach (string feature in new[] { "ccmp", "locl" })
        {
            Assert.Equal(new[] { FKaE, FZw }, FeatureGlyphs(feature, "\u0C15\u200D\u0C46", Script.Telugu));
            Assert.Equal(new[] { FF, FI }, FeatureGlyphs(feature, "fi", Script.Telugu));
            Assert.Equal(new[] { FFi }, FeatureGlyphs(feature, "fi", Script.Latin));
        }

        // In a presentation feature the ZWJ stops it (R-TS-0109).
        Assert.Equal(new[] { FKa, FZw, FE }, FeatureGlyphs("abvs", "\u0C15\u200D\u0C46", Script.Telugu));
    }

    [Fact]
    public void LigaDoesNotApplyUnderAnIndicScript()
    {
        // TRACE R-TS-0126
        // Statement 12 Q5 3, 4, controls 4, 10, 11: 'liga' forms nothing under Telu, even switched on; under Latin it does.
        Assert.Equal(new[] { FKa, FE }, FeatureGlyphs("liga", "\u0C15\u0C46", Script.Telugu));
        Assert.Equal(new[] { FF, FI }, FeatureGlyphs("liga", "fi", Script.Telugu, Feature.Create("liga")));
        Assert.Equal(new[] { FFi }, FeatureGlyphs("liga", "fi", Script.Latin));
    }

    [Fact]
    public void CligIsOnByDefault()
    {
        // TRACE R-TS-0127
        // Statement 12 Q5 feature table: 'clig' forms under Latin and under Telu, across syllables, and past a ZWJ.
        Assert.Equal(new[] { FFi }, FeatureGlyphs("clig", "fi", Script.Latin));
        Assert.Equal(new[] { FFi }, FeatureGlyphs("clig", "fi", Script.Telugu));
        Assert.Equal(new[] { FKaE, FZw }, FeatureGlyphs("clig", "\u0C15\u200D\u0C46", Script.Telugu));
        Assert.Equal(new[] { FF, FI }, FeatureGlyphs("clig", "fi", Script.Latin, Feature.Create("clig", 0)));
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

    [AllocationFact]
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

    [AllocationFact]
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

    // TRACE R-TS-0102
    [Fact]
    public void ConsonantFormsReadOnFirstUseGiveTheSameResultFromManyThreads()
    {
        // A fresh font each round, so every consonant's forms are read while eight threads shape at once.
        string[] words = { "\u0930\u094D\u0915", "\u0915\u094D\u0937", "\u0915\u094D\u0930", "\u0924\u094D\u0915\u093F", "\u0930\u094D\u0915\u094D\u0937\u0941" };
        ShapingFont referenceFont = Load(BuildDevanagari("dev2", withCircle: true));
        string[] reference = words.Select(w => Describe(referenceFont, w)).ToArray();
        for (int round = 0; round < 20; round++)
        {
            ShapingFont font = Load(BuildDevanagari("dev2", withCircle: true));
            string[] got = new string[64];
            Parallel.For(0, got.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => got[i] = Describe(font, words[i % words.Length]));
            for (int i = 0; i < got.Length; i++)
            {
                Assert.Equal(reference[i % words.Length], got[i]);
            }
        }

        static string Describe(ShapingFont font, string text) =>
            string.Join(" ", TextShaper.Shape(font, text, new ShapeOptions { Script = Script.Devanagari }).Select(g => $"{g.GlyphId}:{g.Cluster}:{g.XOffset}"));
    }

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

    // TRACE R-TS-0103
    // TRACE R-TS-0104
    [Fact]
    public void AnAttachedMarkKeepsItsAdvanceAndTheAnchorsReplaceAnEarlierOffset()
    {
        // The adak bindi has a 300-unit advance; an 'abvm' SinglePos moves it down 50 before the MarkToBase lookup.
        ShapedRun run = Shape(GuruMarkAdvance, "\u0A15\u0A01", Script.Gurmukhi);
        Assert.Equal(new[] { UKa, UAdak }, run.Select(g => g.GlyphId).ToArray());
        Assert.Equal(300, run[1].XAdvance);
        Assert.Equal(0, run[1].YOffset);
        Assert.Equal(-600, run[1].XOffset);
    }

    private const int LX = 1;
    private const int LDotBelow = 2;

    /// <summary>
    /// A Latin font like statement 15's: x, a dot below (GDEF mark, advance 495) attached to it by a 'mark' MarkToBase
    /// lookup. GPOS lists <paramref name="gposScripts"/>; a GSUB with no lookups lists <paramref name="gsubScript"/>.
    /// </summary>
    private static byte[] BuildLatinDotBelow(string[] gposScripts, string? gsubScript, bool markClass, string? gsubLanguageOnly = null)
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12, (0x78, 0x78, LX), (0x0323, 0x0323, LDotBelow), (0x25CC, 0x25CC, 3))));
        Node dotOnX = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(LDotBelow)).O16(L.Cov1(LX)).U16(1)
            .O16(L.N().U16(1).U16(0).O16(L.Anchor1(0, 0))).O16(L.N().U16(1).O16(L.Anchor1(-450, 0))));
        Node gpos = L.LayoutTable(ScriptsAll(gposScripts, 1), Features(("mark", L.Feature(0))), L.List(dotOnX));
        Node gdef = L.N().U16(1, 0).O16(L.Class2((LX, LX, 1), (LDotBelow, LDotBelow, markClass ? 3 : 0), (3, 3, 1)))
            .O16(null).O16(null).O16(null);
        FontBuilder b = FontBuilder.Basic(4, unitsPerEm: 1000, advances: new[] { 500, 600, 495, 500 })
            .Table("cmap", cmap).Table("GPOS", gpos.Build()).Table("GDEF", gdef.Build());
        if (gsubScript is not null)
        {
            // With gsubLanguageOnly, the record has no DefaultLangSys, only that language system (with no features).
            Node scripts = gsubLanguageOnly is null
                ? ScriptsAll(new[] { gsubScript }, 0)
                : L.N().U16(1).TagField(gsubScript).O16(L.N().O16(null).U16(1).TagField(gsubLanguageOnly).O16(L.LangSys(0xFFFF, Array.Empty<int>())));
            b = b.Table("GSUB", L.LayoutTable(scripts, L.N().U16(0), L.List()).Build());
        }

        return b.Build();
    }

    /// <summary>A ScriptList with every tag (sorted) sharing one default LangSys of all the features.</summary>
    private static Node ScriptsAll(string[] tags, int featureCount)
    {
        int[] all = Enumerable.Range(0, featureCount).ToArray();
        Node n = L.N().U16(tags.Length);
        foreach (string tag in tags.OrderBy(t => t, StringComparer.Ordinal))
        {
            n.TagField(tag).O16(L.N().O16(L.LangSys(0xFFFF, all)).U16(0));
        }

        return n;
    }

    private static byte[] BuildGurmukhiMarkAdvance()
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x0A01, 0x0A01, UAdak), (0x0A15, 0x0A15, UKa), (0x25CC, 0x25CC, UCircle))));
        Node down = L.Lookup(1, 0, 0, L.N().U16(1).O16(L.Cov1(UAdak)).U16(0x0002, -50));
        Node adakOnKa = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(UAdak)).O16(L.Cov1(UKa)).U16(1)
            .O16(L.N().U16(1).U16(0).O16(L.Anchor1(0, 0))).O16(L.N().U16(1).O16(L.Anchor1(-100, 0))));
        Node gpos = L.LayoutTable(Scripts("gur2", 1), Features(("abvm", L.Feature(0, 1))), L.List(down, adakOnKa));
        Node gdef = L.N().U16(1, 0).O16(L.Class2((UKa, UKa, 1), (UAdak, UAdak, 3), (UCircle, UCircle, 1)))
            .O16(null).O16(null).O16(null);
        int[] advances = { 500, 0, 500, 0, 0, 500, 500, 0, 500, 0 };
        advances[UAdak] = 300;

        // A GSUB with no lookups that declares gur2: the Indic engine keeps mark advances only for a script GSUB
        // declares (R-TS-0137, statement 19).
        Node gsub = L.LayoutTable(Scripts("gur2", 0), L.N().U16(0), L.List());
        return FontBuilder.Basic(10, unitsPerEm: 1000, advances: advances)
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Table("GPOS", gpos.Build()).Table("GDEF", gdef.Build()).Build();
    }

    /// <summary>
    /// Gurmukhi with pstf (Halant + Ya), a 'mark' MarkToBase lookup (uu on the circle) and an 'abvm' one (adak bindi on
    /// Ka), for statement 7.
    /// </summary>
    private static byte[] BuildGurmukhi(bool joinersAreMarks = false)
    {
        byte[] cmap = joinersAreMarks
            ? FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
                (0x20, 0x20, UZw), (0x0A01, 0x0A01, UAdak), (0x0A15, 0x0A15, UKa), (0x0A2F, 0x0A2F, UYa), (0x0A42, 0x0A42, UUu),
                (0x0A4D, 0x0A4D, UHalant), (0x0A75, 0x0A75, UYakash), (0x200C, 0x200C, UZw), (0x200D, 0x200D, UZw), (0x25CC, 0x25CC, UCircle))))
            : FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
                (0x20, 0x20, UZw), (0x0A01, 0x0A01, UAdak), (0x0A15, 0x0A15, UKa), (0x0A2F, 0x0A2F, UYa), (0x0A42, 0x0A42, UUu),
                (0x0A4D, 0x0A4D, UHalant), (0x0A75, 0x0A75, UYakash), (0x200C, 0x200D, UZw), (0x25CC, 0x25CC, UCircle))));
        Node pstf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(UHalant)).U16(1).O16(L.List(L.N().U16(UYaPost, 2, UYa))));
        Node gsub = L.LayoutTable(Scripts("gur2", 1), Features(("pstf", L.Feature(0))), L.List(pstf));

        Node uuOnCircle = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(UUu)).O16(L.Cov1(UCircle)).U16(1)
            .O16(L.N().U16(1).U16(0).O16(L.Anchor1(0, 0))).O16(L.N().U16(1).O16(L.Anchor1(-100, 0))));
        Node adakOnKa = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(UAdak)).O16(L.Cov1(UKa)).U16(1)
            .O16(L.N().U16(1).U16(0).O16(L.Anchor1(0, 0))).O16(L.N().U16(1).O16(L.Anchor1(-100, 0))));
        Node gpos = L.LayoutTable(Scripts("gur2", 2), Features(("abvm", L.Feature(1)), ("mark", L.Feature(0))), L.List(uuOnCircle, adakOnKa));

        Node gdef = joinersAreMarks
            ? L.N().U16(1, 0).O16(L.Class2((UZw, UZw, 3), (UKa, UKa, 1), (UUu, UAdak, 3), (UCircle, UYa, 1), (UHalant, UYakash, 3)))
                .O16(null).O16(null).O16(null)
            : L.N().U16(1, 0).O16(L.Class2((UKa, UKa, 1), (UUu, UAdak, 3), (UCircle, UYa, 1), (UHalant, UYakash, 3)))
                .O16(null).O16(null).O16(null);
        int[] advances = { 500, 0, 500, 0, 0, 500, 500, 0, 500, 0 };
        return FontBuilder.Basic(10, unitsPerEm: 1000, advances: advances)
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Table("GPOS", gpos.Build()).Table("GDEF", gdef.Build()).Build();
    }

    private const int TZw = 1, TKa = 2, TSsa = 3, THalant = 4, TCircle = 5, TKaBelow = 6, TSsaBelow = 7, TNbsp = 8, TE = 9, TKaE = 10;

    /// <summary>Telugu under tel2: 'blwf' Halant + Ka and Halant + Ssa, and an 'abvs' ligature Ka + e.</summary>
    private static byte[] BuildTeluguChain()
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, TZw), (0xA0, 0xA0, TNbsp), (0x0C15, 0x0C15, TKa), (0x0C37, 0x0C37, TSsa), (0x0C46, 0x0C46, TE),
            (0x0C4D, 0x0C4D, THalant), (0x200C, 0x200C, TZw), (0x200D, 0x200D, TZw), (0x25CC, 0x25CC, TCircle))));
        Node blwf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(THalant)).U16(1)
            .O16(L.List(L.N().U16(TKaBelow, 2, TKa), L.N().U16(TSsaBelow, 2, TSsa))));
        Node abvs = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(TKa)).U16(1).O16(L.List(L.N().U16(TKaE, 2, TE))));
        Node gsub = L.LayoutTable(Scripts("tel2", 2), Features(("abvs", L.Feature(1)), ("blwf", L.Feature(0))), L.List(blwf, abvs));
        int[] advances = { 500, 0, 500, 500, 0, 500, 0, 0, 500, 0, 500 };
        return FontBuilder.Basic(11, unitsPerEm: 1000, advances: advances)
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    private const int FZw = 1, FKa = 2, FE = 3, FKaE = 4, FF = 5, FI = 6, FFi = 7, FCircle = 8;

    /// <summary>One ligature lookup (Ka + e, f + i) listed under <paramref name="feature"/> for 'tel2' and 'latn'.</summary>
    private static byte[] BuildLigatureIn(string feature)
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, FZw), (0x66, 0x66, FF), (0x69, 0x69, FI), (0x0C15, 0x0C15, FKa), (0x0C46, 0x0C46, FE),
            (0x200C, 0x200C, FZw), (0x200D, 0x200D, FZw), (0x25CC, 0x25CC, FCircle))));
        Node lig = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(FKa, FF)).U16(2)
            .O16(L.List(L.N().U16(FKaE, 2, FE))).O16(L.List(L.N().U16(FFi, 2, FI))));
        Node scripts = L.N().U16(2)
            .TagField("latn").O16(L.N().O16(L.LangSys(0xFFFF, 0)).U16(0))
            .TagField("tel2").O16(L.N().O16(L.LangSys(0xFFFF, 0)).U16(0));
        Node gsub = L.LayoutTable(scripts, Features((feature, L.Feature(0))), L.List(lig));
        return FontBuilder.Basic(9, unitsPerEm: 1000, advances: new[] { 500, 0, 500, 0, 500, 300, 300, 600, 500 })
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    /// <summary>Telugu under tel2: an 'abvs' chain context, input Ka + e, that swaps the two (as the Bengali font's aa +
    /// candrabindu lookup does).</summary>
    private static byte[] BuildTeluguSwap()
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, FZw), (0x0C15, 0x0C15, FKa), (0x0C46, 0x0C46, FE), (0x200C, 0x200C, FZw), (0x200D, 0x200D, FZw))));
        Node chain = L.Lookup(6, 0, 0, L.N().U16(3).U16(0).U16(2).O16(L.Cov1(FKa)).O16(L.Cov1(FE)).U16(0).U16(2).U16(0, 1).U16(1, 1));
        Node swap = L.Lookup(1, 0, 0, L.N().U16(2).O16(L.Cov1(FKa, FE)).U16(2).U16(FE, FKa));
        Node gsub = L.LayoutTable(Scripts("tel2", 1), Features(("abvs", L.Feature(0))), L.List(chain, swap));
        return FontBuilder.Basic(4, unitsPerEm: 1000, advances: new[] { 500, 0, 500, 0 })
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    private const int ZZw = 1, ZKa = 2, ZI = 3, ZU = 4, ZAnusvara = 5, ZCandrabindu = 6, ZCircle = 7;

    private static byte[] BuildDevanagariZwnj()
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, ZZw), (0x0901, 0x0901, ZCandrabindu), (0x0902, 0x0902, ZAnusvara), (0x0915, 0x0915, ZKa),
            (0x093F, 0x093F, ZI), (0x0941, 0x0941, ZU), (0x200C, 0x200C, ZZw), (0x200D, 0x200D, ZZw), (0x25CC, 0x25CC, ZCircle))));
        Node gsub = L.LayoutTable(Scripts("dev2", 0), Features(), L.List());
        return FontBuilder.Basic(8, unitsPerEm: 1000, advances: new[] { 500, 0, 700, 250, 0, 0, 0, 500 })
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    private const int XKa = 1, XHalant = 2, XSsa = 3, XTa = 4, XKssa = 5, XKssaHalf = 6, XCircle = 7;

    /// <summary>dev2: 'akhn' Ka + Halant + Ssa, and 'half' KSSA + Halant.</summary>
    private static byte[] BuildDevanagariKssa()
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x0915, 0x0915, XKa), (0x0924, 0x0924, XTa), (0x0937, 0x0937, XSsa), (0x094D, 0x094D, XHalant), (0x25CC, 0x25CC, XCircle))));
        Node akhn = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(XKa)).U16(1).O16(L.List(L.N().U16(XKssa, 3, XHalant, XSsa))));
        Node half = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(XKssa)).U16(1).O16(L.List(L.N().U16(XKssaHalf, 2, XHalant))));
        Node gsub = L.LayoutTable(Scripts("dev2", 2), Features(("akhn", L.Feature(0)), ("half", L.Feature(1))), L.List(akhn, half));
        return FontBuilder.Basic(8, unitsPerEm: 1000, advances: new[] { 500, 600, 0, 600, 600, 700, 500, 500 })
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    private const int KZw = 1, KDdha = 2, KAnusvara = 3, KAboveRight = 4, KCandrabindu = 5, KCircle = 6;

    private static byte[] BuildKannadaSigns()
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, KZw), (0x0C81, 0x0C81, KCandrabindu), (0x0C82, 0x0C82, KAnusvara), (0x0CA2, 0x0CA2, KDdha),
            (0x0CF3, 0x0CF3, KAboveRight), (0x200C, 0x200C, KZw), (0x25CC, 0x25CC, KCircle))));
        Node gsub = L.LayoutTable(Scripts("knd2", 0), Features(), L.List());
        return FontBuilder.Basic(7, unitsPerEm: 1000, advances: new[] { 500, 0, 700, 500, 300, 0, 500 })
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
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

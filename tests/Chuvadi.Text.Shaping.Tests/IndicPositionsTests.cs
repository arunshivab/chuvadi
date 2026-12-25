using System;
using System.Linq;
using Chuvadi.OpenType;
using Chuvadi.OpenType.Tests;
using Xunit;

namespace Chuvadi.Text.Shaping.Tests;

/// <summary>
/// The Indic category and position rules of statement 4 (D-415): the consonant after halant + ZWJ, the old-model
/// halant and below-base Ra, avagraha bases, sign order, the ZWNJ after a modifier and the Odia top signs
/// (R-TS-0065 to R-TS-0070), and the Malayalam rules of phase 3 (R-TS-0079 to R-TS-0086). Small built fonts, as in
/// <see cref="IndicTests"/>.
/// </summary>
public class IndicPositionsTests
{
    // Glyphs of the built Devanagari fonts (1000 units per em).
    private const int Zw = 1, Ka = 2, Ta = 3, Ra = 4, Ssa = 5, Halant = 6, KaHalf = 7, Reph = 8, RaBelow = 9, KSsa = 10;
    private const int Anusvara = 11, USign = 12, Avagraha = 13, Circle = 14, Ya = 15, YaBelow = 16, ISign = 17;

    // Glyphs of the built Gurmukhi, Gujarati, Bengali and Odia fonts (no GSUB: segmentation and order only).
    private const int GKa = 2, GIi = 3, GU = 4, GAdak = 5, GBindi = 6, GTippi = 7, GAddak = 8, GYakash = 9, GUdaat = 10;
    private const int GCircle = 11, GHalant = 12;
    private const int JKa = 2, JShadda = 3, JAi = 4, JAnusvara = 5, JLl = 6, JCircle = 7, JVisarga = 8, JAa = 12;
    private const int BVedicAnusvara = 2, BCandrabindu = 3, BCircle = 4, BAvagraha = 5, BSandhi = 6, BVisarga = 7, BU = 8;
    private const int OKa = 2, OHalant = 3, OSsa = 4, OOverline = 5, OCircle = 6, OSsaBelow = 7;
    private const int ODdha = 8, ONukta = 9, OJa = 10, OI = 11, OJaBelow = 12, OCandrabindu = 13, ORa = 14, OReph = 15;

    // Glyphs of the built Malayalam fonts.
    private const int MKa = 2, MTa = 3, MRa = 4, MLa = 5, MVa = 6, MA = 7, MAa = 8, ME = 9, MEe = 10, MAi = 11, MAuLength = 12;
    private const int MHalant = 13, MKiller = 14, MDotReph = 15, MCircle = 16, MRaPref = 17, MVaPost = 18, MLaHalf = 19;
    private const int MLaSub = 20, MO = 21, MAnusvara = 22, MSpace = 23;

    // Glyphs of the built Tamil font (a tml2 GSUB whose one 'akhn' rule the tests don't meet).
    private const int TZw = 1, TKa = 2, TE = 3, TEe = 4, TAi = 5, TAa = 6, TAuLength = 7, TO = 8, TIi = 9, THalant = 10;
    private const int TCircle = 11, TAnusvara = 12;

    // Glyphs of the built Telugu font (tel2, 'blwf' Halant + Ssa) and Kannada font (knd2, one unmet 'akhn' rule).
    private const int UKa = 2, USsa = 3, UTa = 4, UHalant = 5, UVocalicL = 6, UCircle = 7, USsaBelow = 8;
    private const int URa = 9, UZwj = 10, UReph = 11, UNukta = 12, ULength = 13;
    private const int KKa = 2, KE = 3, KUu = 4, KLength = 5, KO = 6, KOo = 7, KJihvamuliya = 8, KU = 9, KCandrabindu = 10;
    private const int KI = 11, KCircle = 12, KRa = 13, KHalant = 14, KZwj = 15, KReph = 16, KKaBelow = 17, KAvagraha = 18;
    private const int KSha = 19, KShaBelow = 20, KAnusvara = 21, KRaHalf = 22;

    private static readonly ShapingFont Deva = Load(BuildDevanagari("dev2"));
    private static readonly ShapingFont DevaOld = Load(BuildDevanagari("deva"));
    private static readonly ShapingFont Guru = Load(BuildPlain(13,
        (0x20, 0x20, Zw), (0x0A01, 0x0A01, GAdak), (0x0A02, 0x0A02, GBindi), (0x0A15, 0x0A15, GKa),
        (0x0A40, 0x0A40, GIi), (0x0A41, 0x0A41, GU), (0x0A4D, 0x0A4D, GHalant), (0x0A51, 0x0A51, GUdaat),
        (0x0A70, 0x0A70, GTippi), (0x0A71, 0x0A71, GAddak), (0x0A75, 0x0A75, GYakash), (0x25CC, 0x25CC, GCircle)));
    private static readonly ShapingFont Gujr = Load(BuildGujarati());
    private static readonly ShapingFont Beng = Load(BuildPlain(9,
        (0x0981, 0x0981, BCandrabindu), (0x0983, 0x0983, BVisarga), (0x09BD, 0x09BD, BAvagraha), (0x09C1, 0x09C1, BU),
        (0x09FC, 0x09FC, BVedicAnusvara), (0x09FE, 0x09FE, BSandhi), (0x25CC, 0x25CC, BCircle)));
    private static readonly ShapingFont Orya = Load(BuildOdia());
    private static readonly ShapingFont Mlm2 = Load(BuildMalayalamNew());
    private static readonly ShapingFont Mlym = Load(BuildMalayalamOld());
    private static readonly ShapingFont Taml = Load(BuildTamil());
    private static readonly ShapingFont Telu = Load(BuildTelugu());
    private static readonly ShapingFont Knda = Load(BuildKannada());
    private static readonly ShapingFont GuruPost = Load(BuildGurmukhiPostYa());

    // Glyphs of the built Gurmukhi font with a post-base Ya (gur2, 'pstf' Halant + Ya).
    private const int PKa = 2, PYa = 3, PHalant = 4, PUdaat = 5, PYakash = 6, PYaPost = 7, PCircle = 8;

    private static ShapingFont Load(byte[] font) => ShapingFont.Get(OpenTypeFont.Load(font));

    private static ShapedRun Shape(ShapingFont font, string text, Script script) =>
        TextShaper.Shape(font, text, new ShapeOptions { Script = script });

    private static int[] Glyphs(ShapingFont font, string text, Script script) => Shape(font, text, script).Select(g => g.GlyphId).ToArray();

    private static int[] Clusters(ShapingFont font, string text, Script script) => Shape(font, text, script).Select(g => g.Cluster).ToArray();

    // ---- R-TS-0065: the consonant after halant + ZWJ ----

    [Fact]
    public void TheConsonantAfterHalantZwjTakesNoSubjoinedForm()
    {
        // Statement 4 H1 6: no rakaar; the Ka before the ZWJ takes its half form, Ra stays full in its own cluster.
        Assert.Equal(new[] { KaHalf, Zw, Ra }, Glyphs(Deva, "\u0915\u094D\u200D\u0930", Script.Devanagari));
        Assert.Equal(new[] { 0, 0, 3 }, Clusters(Deva, "\u0915\u094D\u200D\u0930", Script.Devanagari));

        // Without the ZWJ, the below-base Ra.
        Assert.Equal(new[] { Ka, RaBelow }, Glyphs(Deva, "\u0915\u094D\u0930", Script.Devanagari));
    }

    [Fact]
    public void NoConjunctFormsAcrossHalantZwj()
    {
        // Statement 3 G8 2: the KSSA ligature doesn't reach across the ZWJ, though substitution looks past a ZWJ
        // elsewhere (R-TS-0062).
        Assert.Equal(new[] { KaHalf, Zw, Ssa }, Glyphs(Deva, "\u0915\u094D\u200D\u0937", Script.Devanagari));
        Assert.Equal(new[] { KSsa }, Glyphs(Deva, "\u0915\u094D\u0937", Script.Devanagari));
    }

    [Fact]
    public void TheConsonantAfterHalantZwjIsTheBase()
    {
        // Ya has a below-base form, but after halant + ZWJ it is the base: the u-matra follows it (statement 4 H1 13,
        // H9 2: the signs go with the consonant after the ZWJ).
        Assert.Equal(new[] { KaHalf, Zw, Ya, USign }, Glyphs(Deva, "\u0915\u094D\u200D\u092F\u0941", Script.Devanagari));
        Assert.Equal(new[] { Ka, YaBelow, USign }, Glyphs(Deva, "\u0915\u094D\u092F\u0941", Script.Devanagari));
    }

    // ---- R-TS-0066: avagraha and U+09FC are bases ----

    [Fact]
    public void AvagrahaIsABase()
    {
        // Statement 4 H4 1: no circle before the anusvara.
        Assert.Equal(new[] { Avagraha, Anusvara }, Glyphs(Deva, "\u093D\u0902", Script.Devanagari));
        Assert.Equal(new[] { BAvagraha, BSandhi }, Glyphs(Beng, "\u09BD\u09FE", Script.Bengali));
    }

    [Fact]
    public void BengaliVedicAnusvaraIsABaseAndTheSandhiMarkIsAModifier()
    {
        // Statement 4 H4 6 to 8.
        Assert.Equal(new[] { BVedicAnusvara }, Glyphs(Beng, "\u09FC", Script.Bengali));
        Assert.Equal(new[] { BVedicAnusvara, BCandrabindu }, Glyphs(Beng, "\u09FC\u0981", Script.Bengali));
        Assert.Equal(new[] { BAvagraha, BSandhi, BVisarga }, Glyphs(Beng, "\u09BD\u09FE\u0983", Script.Bengali));
    }

    // ---- R-TS-0067: sign order ----

    [Fact]
    public void GurmukhiAdakBindiAndTippiMayStandBeforeTheIiMatra()
    {
        // Statement 4 H5 5, 7: no circle; H5 6, 8: bindi and addak still break.
        Assert.Equal(new[] { GKa, GAdak, GIi }, Glyphs(Guru, "\u0A15\u0A01\u0A40", Script.Gurmukhi));
        Assert.Equal(new[] { GKa, GTippi, GIi }, Glyphs(Guru, "\u0A15\u0A70\u0A40", Script.Gurmukhi));
        Assert.Equal(new[] { GKa, GBindi, GCircle, GU }, Glyphs(Guru, "\u0A15\u0A02\u0A41", Script.Gurmukhi));
        Assert.Equal(new[] { GKa, GAddak, GCircle, GIi }, Glyphs(Guru, "\u0A15\u0A71\u0A40", Script.Gurmukhi));
    }

    [Fact]
    public void GurmukhiYakashComesBeforeTheVowelSign()
    {
        // Statement 4 H6 1, 2; statement 3 G3 8, 9 (a modifier may follow the yakash, the yakash may not follow one).
        Assert.Equal(new[] { GKa, GYakash, GIi }, Glyphs(Guru, "\u0A15\u0A75\u0A40", Script.Gurmukhi));
        Assert.Equal(new[] { GKa, GIi, GCircle, GYakash }, Glyphs(Guru, "\u0A15\u0A40\u0A75", Script.Gurmukhi));
        Assert.Equal(new[] { GKa, GYakash, GBindi }, Glyphs(Guru, "\u0A15\u0A75\u0A02", Script.Gurmukhi));
        Assert.Equal(new[] { GKa, GAdak, GCircle, GYakash }, Glyphs(Guru, "\u0A15\u0A01\u0A75", Script.Gurmukhi));

        // Yakash + halant stays with the syllable, as it did when the yakash was taken as a vowel sign.
        Assert.Equal(new[] { GKa, GYakash, GHalant }, Glyphs(Guru, "\u0A15\u0A75\u0A4D", Script.Gurmukhi));
    }

    [Fact]
    public void GurmukhiNasalSignsMayFollowTheUdaatButNotPrecedeIt()
    {
        // Statement 4 H6 5 to 7: Ka udaat adak bindi in typed order; the udaat after a nasal sign breaks.
        Assert.Equal(new[] { GKa, GUdaat, GAdak }, Glyphs(Guru, "\u0A15\u0A51\u0A01", Script.Gurmukhi));
        Assert.Equal(new[] { GKa, GAdak, GCircle, GUdaat }, Glyphs(Guru, "\u0A15\u0A01\u0A51", Script.Gurmukhi));
        Assert.Equal(new[] { GKa, GBindi, GCircle, GUdaat }, Glyphs(Guru, "\u0A15\u0A02\u0A51", Script.Gurmukhi));

        // At the start of the text there is nothing before the udaat: one circle, no error (H10 1 with a ZWJ).
        Assert.Equal(new[] { GCircle, GUdaat, GAdak }, Glyphs(Guru, "\u0A51\u0A01", Script.Gurmukhi));
        Assert.Equal(new[] { GKa, GBindi, GCircle, Zw, GUdaat, GAdak }, Glyphs(Guru, "\u0A15\u0A02\u200D\u0A51\u0A01", Script.Gurmukhi));
    }

    [Fact]
    public void GujaratiShaddaStaysBeforeTheVowelSign()
    {
        // Statement 4 H5 1: no circle, the shadda before the ai-matra; the visarga after the shadda (end).
        Assert.Equal(new[] { JKa, JShadda, JAi }, Glyphs(Gujr, "\u0A95\u0AFB\u0AC8", Script.Gujarati));
        Assert.Equal(new[] { JKa, JShadda, JVisarga }, Glyphs(Gujr, "\u0A95\u0AFB\u0A83", Script.Gujarati));
    }

    [Fact]
    public void GujaratiRephGoesAfterTheShaddaAndBeforeTheVisarga()
    {
        // Statement 4 H8 1, 3.
        Assert.Equal(new[] { JKa, JShadda, RephGlyph }, Glyphs(Gujr, "\u0AB0\u0ACD\u0A95\u0AFB", Script.Gujarati));
        Assert.Equal(new[] { JKa, RephGlyph, JVisarga }, Glyphs(Gujr, "\u0AB0\u0ACD\u0A95\u0A83", Script.Gujarati));
    }

    // ---- R-TS-0069: a ZWNJ after a modifier ----

    [Fact]
    public void AZwnjAfterAModifierGoesInFrontOfIt()
    {
        // Statement 4 H3 8: Ka, ZWNJ, anusvara, then the independent vowel; the first three share cluster 0.
        Assert.Equal(new[] { JKa, Zw, JAnusvara, JLl }, Glyphs(Gujr, "\u0A95\u0A82\u200C\u0AE1", Script.Gujarati));
        Assert.Equal(new[] { 0, 0, 0, 3 }, Clusters(Gujr, "\u0A95\u0A82\u200C\u0AE1", Script.Gujarati));
    }

    // ---- R-TS-0070: the Odia top signs ----

    [Fact]
    public void OdiaU0B54GoesInFrontOfTheBelowBaseFormAndU0B55StaysWhereTyped()
    {
        // Statement 4 H9 6: U+0B54 (not in the font) lands between Ka and the subjoined Ssa. Statement 3 G9 1: U+0B55
        // stays after it.
        Assert.Equal(new[] { OKa, 0, OSsaBelow }, Glyphs(Orya, "\u0B15\u0B4D\u0B37\u0B54", Script.Odia));
        Assert.Equal(new[] { OKa, OSsaBelow, OOverline }, Glyphs(Orya, "\u0B15\u0B4D\u0B37\u0B55", Script.Odia));
    }

    // ---- R-TS-0068: the old model ----

    [Fact]
    public void OldModelBelowBaseRaTakesTheHalantAfterIt()
    {
        // The old font's blwf is Ra + Halant (MS-DEVA note). Ka + Halant + Ra: the halant goes after Ra, so the
        // below-base form still forms (as Ka + Halant + Ra does under dev2, whose blwf is Halant + Ra).
        Assert.Equal(new[] { Ka, RaBelow }, Glyphs(DevaOld, "\u0915\u094D\u0930", Script.Devanagari));
        Assert.Equal(new[] { Ka, RaBelow }, Glyphs(Deva, "\u0915\u094D\u0930", Script.Devanagari));
    }

    [Fact]
    public void OldModelBaseRaKeepsItsHalant()
    {
        // Statement 4 F1 8: Ra H Ra H: the second Ra is the base, full, with a visible halant, then the reph.
        Assert.Equal(new[] { Ra, Halant, Reph }, Glyphs(DevaOld, "\u0930\u094D\u0930\u094D", Script.Devanagari));

        // F1 6: Ra H Ra H Ra: the second Ra is the base, the third the below-base form.
        Assert.Equal(new[] { Ra, RaBelow, Reph }, Glyphs(DevaOld, "\u0930\u094D\u0930\u094D\u0930", Script.Devanagari));
        Assert.Equal(new[] { Ra, RaBelow, Reph }, Glyphs(Deva, "\u0930\u094D\u0930\u094D\u0930", Script.Devanagari));
    }

    // ---- Statement 5 (R-TS-0066, R-TS-0067, R-TS-0071, R-TS-0072) ----

    [Fact]
    public void AnAvagrahaTakesNoVowelSignButU09FCDoes()
    {
        // Statement 5 S5-1 7: a circle after the avagraha; S5-1 9: none after U+09FC, the u unattached.
        Assert.Equal(new[] { BAvagraha, BCircle, BU }, Glyphs(Beng, "\u09BD\u09C1", Script.Bengali));
        Assert.Equal(new[] { BVedicAnusvara, BU }, Glyphs(Beng, "\u09FC\u09C1", Script.Bengali));

        // S5-1 1, 13: the pre-base i goes in front of the circle; Ra + halant before an avagraha makes no reph.
        Assert.Equal(new[] { Avagraha, ISign, Circle }, Glyphs(Deva, "\u093D\u093F", Script.Devanagari));
        Assert.Equal(new[] { Ra, Halant, Avagraha }, Glyphs(Deva, "\u0930\u094D\u093D", Script.Devanagari));
    }

    [Fact]
    public void EveryVowelSignMayFollowTheShaddaButOnlyIiTheAdakBindi()
    {
        // Statement 5 S5-2 1, 6.
        Assert.Equal(new[] { JKa, JShadda, JAa }, Glyphs(Gujr, "\u0A95\u0AFB\u0ABE", Script.Gujarati));
        Assert.Equal(new[] { GKa, GAdak, GCircle, GU }, Glyphs(Guru, "\u0A15\u0A01\u0A41", Script.Gurmukhi));
    }

    [Fact]
    public void APreBaseVowelSignGoesInFrontOfTheClusterOverHalantZwj()
    {
        // Statement 5 S5-3: Ta (no half form) + halant + ZWJ + Ka + i: the i goes in front of everything, all one
        // cluster. Without the ZWJ, the i goes after the standalone halant, in front of Ka (MS-* "Reorder matras").
        Assert.Equal(new[] { ISign, Ta, Halant, Zw, Ka }, Glyphs(Deva, "\u0924\u094D\u200D\u0915\u093F", Script.Devanagari));
        Assert.Equal(new[] { 0, 0, 0, 0, 0 }, Clusters(Deva, "\u0924\u094D\u200D\u0915\u093F", Script.Devanagari));
        Assert.Equal(new[] { Ta, Halant, ISign, Ka }, Glyphs(Deva, "\u0924\u094D\u0915\u093F", Script.Devanagari));
    }

    [Fact]
    public void TheRephGoesAfterAnExplicitHalantInGujaratiAndUnderOldTags()
    {
        // Statement 5 S5-4 3 to 6 (and MS-GUJR's Ra + halant + Da example): Ka has no half form in this font, so the
        // reph goes right after its halant, in front of the last consonant.
        Assert.Equal(new[] { JKa, 11, RephGlyph, JKa }, Glyphs(Gujr, "\u0AB0\u0ACD\u0A95\u0ACD\u0A95", Script.Gujarati));

        // S5-5: the same under deva as under dev2.
        Assert.Equal(new[] { Ta, Halant, Reph, Ka }, Glyphs(DevaOld, "\u0930\u094D\u0924\u094D\u0915", Script.Devanagari));
        Assert.Equal(new[] { Ta, Halant, Reph, Ka }, Glyphs(Deva, "\u0930\u094D\u0924\u094D\u0915", Script.Devanagari));
    }

    // ---- Statements 6 and 8 (R-TS-0075) ----

    [Fact]
    public void OdiaIGoesBetweenTheBaseAndItsNuktaBeforeHalantConsonant()
    {
        // Statement 6 J4 5 to 7, control 9: Rha (decomposed or precomposed) + halant + Ja + i: Ddha, i, nukta, Ja.
        Assert.Equal(new[] { ODdha, OI, ONukta, OJaBelow }, Glyphs(Orya, "\u0B22\u0B3C\u0B4D\u0B1C\u0B3F", Script.Odia));
        Assert.Equal(new[] { ODdha, OI, ONukta, OJaBelow }, Glyphs(Orya, "\u0B5D\u0B4D\u0B1C\u0B3F", Script.Odia));
        Assert.Equal(new[] { 0, 0, 0, 0 }, Clusters(Orya, "\u0B5D\u0B4D\u0B1C\u0B3F", Script.Odia));

        // With no halant + consonant after the base, the nukta stays with it (control 6).
        Assert.Equal(new[] { ODdha, ONukta, OI }, Glyphs(Orya, "\u0B22\u0B3C\u0B3F", Script.Odia));
    }

    [Fact]
    public void OdiaCandrabinduAndRephGoBetweenTheBaseAndItsNuktaButU0B55DoesNot()
    {
        // Statement 8 N1 1, 6: the candrabindu goes between too, after the i.
        Assert.Equal(new[] { ODdha, OCandrabindu, ONukta, OJaBelow }, Glyphs(Orya, "\u0B22\u0B3C\u0B4D\u0B1C\u0B01", Script.Odia));
        Assert.Equal(new[] { ODdha, OI, OCandrabindu, ONukta, OJaBelow }, Glyphs(Orya, "\u0B22\u0B3C\u0B4D\u0B1C\u0B3F\u0B01", Script.Odia));

        // N1 5: U+0B55 comes last.
        Assert.Equal(new[] { ODdha, ONukta, OJaBelow, OOverline }, Glyphs(Orya, "\u0B22\u0B3C\u0B4D\u0B1C\u0B55", Script.Odia));

        // N2 controls 7, 8: the reph after Ka + nukta, but between them before halant + Ja.
        Assert.Equal(new[] { OKa, ONukta, OReph }, Glyphs(Orya, "\u0B30\u0B4D\u0B15\u0B3C", Script.Odia));
        Assert.Equal(new[] { OKa, OReph, ONukta, OJaBelow }, Glyphs(Orya, "\u0B30\u0B4D\u0B15\u0B3C\u0B4D\u0B1C", Script.Odia));
    }

    // ---- Resources ----

    [AllocationFact]
    public void TheNewRulesDoNotAllocate()
    {
        // Every word is covered by its font, so no diagnostic is raised (a diagnostic's message allocates, by design).
        (ShapingFont Font, string Text, Script Script)[] words =
        {
            (Deva, "\u0915\u094D\u200D\u0930", Script.Devanagari),
            (DevaOld, "\u0930\u094D\u0930\u094D\u0930", Script.Devanagari),
            (Guru, "\u0A15\u0A01\u0A51", Script.Gurmukhi),
            (Gujr, "\u0A95\u0A82\u200C\u0AE1", Script.Gujarati),
            (Beng, "\u09FC\u09C1", Script.Bengali),
            (Orya, "\u0B15\u0B4D\u0B37\u0B55", Script.Odia),
            (Orya, "\u0B5D\u0B4D\u0B1C\u0B3F", Script.Odia),
            (Mlm2, "\u0D4E\u0D15\u0D4D\u0D30\u0D46\u0D4E\u0D4D\u0D15\u0D3C", Script.Malayalam),
            (Mlym, "\u0D32\u0D4D\u0D15\u0D4D\u0D35\u0D4A\u0D15\u0D4D\u0D32", Script.Malayalam),
        };
        ShapeOptions[] options = words.Select(w => new ShapeOptions { Script = w.Script }).ToArray();
        GlyphBuffer buffer = new GlyphBuffer();
        for (int i = 0; i < 2000; i++)
        {
            for (int k = 0; k < words.Length; k++)
            {
                TextShaper.Shape(words[k].Font, words[k].Text, 0, words[k].Text.Length, options[k], buffer);
            }
        }

        long smallest = long.MaxValue;
        for (int window = 0; window < 3; window++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                for (int k = 0; k < words.Length; k++)
                {
                    TextShaper.Shape(words[k].Font, words[k].Text, 0, words[k].Text.Length, options[k], buffer);
                }
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, smallest);
    }

    // ---- R-TS-0079 to R-TS-0086: Malayalam ----

    [Fact]
    public void MalayalamSplitVowelsAndThePreBaseMatra()
    {
        // R-TS-0079: U+0D4A is e + aa, even when the font maps it; the e goes before the base, the aa after it. U+0D4C is
        // e + au length mark.
        Assert.Equal(new[] { ME, MKa, MAa }, Glyphs(Mlm2, "\u0D15\u0D4A", Script.Malayalam));
        Assert.Equal(new[] { ME, MKa, MAuLength }, Glyphs(Mlm2, "\u0D15\u0D4C", Script.Malayalam));
        Assert.Equal(new[] { MEe, MKa }, Glyphs(Mlm2, "\u0D15\u0D47", Script.Malayalam));
    }

    [Fact]
    public void ThePrefRaGoesBeforeTheBase()
    {
        // R-TS-0080: Ka is the base, not Ra; the glyph 'pref' made goes before Ka, and after a pre-base matra.
        Assert.Equal(new[] { MRaPref, MKa }, Glyphs(Mlm2, "\u0D15\u0D4D\u0D30", Script.Malayalam));
        Assert.Equal(new[] { ME, MRaPref, MKa }, Glyphs(Mlm2, "\u0D15\u0D4D\u0D30\u0D46", Script.Malayalam));
    }

    [Fact]
    public void OnlyAGlyphPrefMadeIsReordered()
    {
        // R-TS-0080: the font blocks 'pref' after Ta; the halant and Ra stay after the base.
        Assert.Equal(new[] { MTa, MHalant, MRa }, Glyphs(Mlm2, "\u0D24\u0D4D\u0D30", Script.Malayalam));
    }

    [Fact]
    public void OldMalayalamLigatureSplitAgainIsABelowBaseForm()
    {
        // R-TS-0081: 'blwf' ligates La + Virama, then splits it into Virama + La. La is below the base, and the
        // three glyphs are one cluster.
        Assert.Equal(new[] { MKa, MHalant, MLa }, Glyphs(Mlym, "\u0D15\u0D4D\u0D32", Script.Malayalam));
        Assert.Equal(new[] { 0, 0, 0 }, Clusters(Mlym, "\u0D15\u0D4D\u0D32", Script.Malayalam));
    }

    [Fact]
    public void OldMalayalamPostBaseConsonantTakesItsHalantAfterIt()
    {
        // R-TS-0082: under mlym, 'pstf' reads Va + Virama.
        Assert.Equal(new[] { MKa, MVaPost }, Glyphs(Mlym, "\u0D15\u0D4D\u0D35", Script.Malayalam));
    }

    [Fact]
    public void TheDotRephIsTheRephOfWhatFollows()
    {
        // R-TS-0083: over a consonant or an independent vowel; with a halant after it, on a dotted circle and after
        // the halant; alone, on a dotted circle.
        Assert.Equal(new[] { MKa, MDotReph }, Glyphs(Mlm2, "\u0D4E\u0D15", Script.Malayalam));
        Assert.Equal(new[] { MA, MDotReph }, Glyphs(Mlm2, "\u0D4E\u0D05", Script.Malayalam));
        Assert.Equal(new[] { MCircle, MHalant, MDotReph, MKa }, Glyphs(Mlm2, "\u0D4E\u0D4D\u0D15", Script.Malayalam));
        Assert.Equal(new[] { MCircle, MDotReph }, Glyphs(Mlm2, "\u0D4E", Script.Malayalam));
    }

    [Fact]
    public void MalayalamPreBaseMatrasGoImmediatelyBeforeTheMainConsonant()
    {
        // R-TS-0084: after the half form, which leaves no standalone halant; two of them in reverse order.
        Assert.Equal(new[] { MLaHalf, ME, MKa }, Glyphs(Mlym, "\u0D32\u0D4D\u0D15\u0D46", Script.Malayalam));
        Assert.Equal(new[] { ME, MAi, MA }, Glyphs(Mlm2, "\u0D05\u0D48\u0D46", Script.Malayalam));
    }

    [Fact]
    public void OldMalayalamBlwfSkipsTheConsonantsBeforeTheBase()
    {
        // R-TS-0085: La before the base takes its half form, not the below-base one.
        Assert.Equal(new[] { MLaHalf, MKa }, Glyphs(Mlym, "\u0D32\u0D4D\u0D15", Script.Malayalam));
    }

    [Fact]
    public void MalayalamPureKillersAreVowelSigns()
    {
        // R-TS-0086: a vowel sign may follow a killer; the killer goes before the post-base form and the au length mark.
        Assert.Equal(new[] { MKa, MKiller, MAa }, Glyphs(Mlm2, "\u0D15\u0D3C\u0D3E", Script.Malayalam));
        Assert.Equal(new[] { MKa, MKiller, MVaPost }, Glyphs(Mlm2, "\u0D15\u0D4D\u0D35\u0D3C", Script.Malayalam));
        Assert.Equal(new[] { MCircle, MKiller, MAuLength }, Glyphs(Mlm2, "\u0D57\u0D3C", Script.Malayalam));
    }

    // ---- R-TS-0087: Tamil ----

    [Fact]
    public void TamilSplitVowelsAndThePreBaseMatra()
    {
        // U+0BCA is e + aa, even when the font maps it; U+0BCC is e + au length mark; ii stays after the base.
        Assert.Equal(new[] { TE, TKa, TAa }, Glyphs(Taml, "\u0B95\u0BCA", Script.Tamil));
        Assert.Equal(new[] { TE, TKa, TAuLength }, Glyphs(Taml, "\u0B95\u0BCC", Script.Tamil));
        Assert.Equal(new[] { TKa, TIi }, Glyphs(Taml, "\u0B95\u0BC0", Script.Tamil));
    }

    [Fact]
    public void TamilPreBaseMatrasGoImmediatelyBeforeTheMainConsonant()
    {
        // BeforeMain: after halant + ZWJ, right before the consonant that is the base (R-TS-0065); two of them in
        // reverse order, here on the dotted circle (R-TS-0084).
        Assert.Equal(new[] { TKa, THalant, TZw, TE, TKa }, Glyphs(Taml, "\u0B95\u0BCD\u200D\u0B95\u0BC6", Script.Tamil));
        Assert.Equal(new[] { TAi, TEe, TCircle }, Glyphs(Taml, "\u0BC7\u0BC8", Script.Tamil));
    }

    // ---- R-TS-0088 to R-TS-0091: Telugu and Kannada ----

    [Fact]
    public void KannadaSplitsTheThreePartVowel()
    {
        // R-TS-0088: U+0CCB is U+0CCA + U+0CD5, and U+0CCA is U+0CC6 + U+0CC2, even when the font maps both.
        Assert.Equal(new[] { KKa, KE, KUu, KLength }, Glyphs(Knda, "\u0C95\u0CCB", Script.Kannada));
        Assert.Equal(new[] { KKa, KE, KUu }, Glyphs(Knda, "\u0C95\u0CCA", Script.Kannada));
    }

    [Fact]
    public void TeluguVocalicLGoesBeforeTheBelowBaseForm()
    {
        // R-TS-0088: U+0C62 is BeforeSub, like Kannada's U+0CE2.
        Assert.Equal(new[] { UKa, UVocalicL, USsaBelow }, Glyphs(Telu, "\u0C15\u0C4D\u0C37\u0C62", Script.Telugu));
    }

    [Fact]
    public void TeluguBlwfSkipsTheConsonantsBeforeTheBase()
    {
        // R-TS-0089: Ta has no below-base form, so it is the base; Ssa before it keeps its halant.
        Assert.Equal(new[] { UKa, UHalant, USsa, UHalant, UTa }, Glyphs(Telu, "\u0C15\u0C4D\u0C37\u0C4D\u0C24", Script.Telugu));
        Assert.Equal(new[] { UKa, USsaBelow }, Glyphs(Telu, "\u0C15\u0C4D\u0C37", Script.Telugu));
    }

    [Fact]
    public void KannadaJihvamuliyaTakesNoVowelSign()
    {
        // R-TS-0090: the u goes on a dotted circle.
        Assert.Equal(new[] { KJihvamuliya, KCircle, KU }, Glyphs(Knda, "\u0CF1\u0CC1", Script.Kannada));
    }

    [Fact]
    public void KannadaSpacingCandrabinduTakesVowelSigns()
    {
        // R-TS-0091: a Bindu that is a letter, like U+09FC.
        Assert.Equal(new[] { KCandrabindu, KI }, Glyphs(Knda, "\u0C80\u0CBF", Script.Kannada));
    }

    // ---- R-TS-0092 to R-TS-0096: statement 10 ----

    [Fact]
    public void TeluguRaHalantZwjIsTheRephWhenTheFontMakesItSo()
    {
        // R-TS-0092: the font's 'rphf' is Ra + Halant + ZWJ; the reph goes after the base, and forms alone too.
        Assert.Equal(new[] { UKa, UReph }, Glyphs(Telu, "\u0C30\u0C4D\u200D\u0C15", Script.Telugu));
        Assert.Equal(new[] { UReph }, Glyphs(Telu, "\u0C30\u0C4D\u200D", Script.Telugu));
    }

    [Fact]
    public void KannadaZwjAfterRaHalantOnlyStopsTheReph()
    {
        // R-TS-0092: Ra stays the base, the ZWJ with it, and Ka takes its below-base form; alone, no half form.
        Assert.Equal(new[] { KKa, KReph }, Glyphs(Knda, "\u0CB0\u0CCD\u0C95", Script.Kannada));
        Assert.Equal(new[] { KRa, KZwj, KKaBelow }, Glyphs(Knda, "\u0CB0\u0CCD\u200D\u0C95", Script.Kannada));
        Assert.Equal(new[] { KRa, KHalant, KZwj }, Glyphs(Knda, "\u0CB0\u0CCD\u200D", Script.Kannada));
    }

    [Fact]
    public void TheCircleTakesEveryHalantConsonantWithABelowBaseForm()
    {
        // R-TS-0093: as a real consonant base would.
        Assert.Equal(new[] { KCircle, KShaBelow, KKaBelow }, Glyphs(Knda, "\u0CCD\u0CB6\u0CCD\u0C95", Script.Kannada));
        Assert.Equal(new[] { KKa, KShaBelow, KKaBelow }, Glyphs(Knda, "\u0C95\u0CCD\u0CB6\u0CCD\u0C95", Script.Kannada));
    }

    [Fact]
    public void TeluguLengthMarkGoesInFrontOfTheNukta()
    {
        // R-TS-0094: whichever was typed first.
        Assert.Equal(new[] { UKa, ULength, UNukta }, Glyphs(Telu, "\u0C15\u0C3C\u0C55", Script.Telugu));
        Assert.Equal(new[] { UKa, ULength, UNukta }, Glyphs(Telu, "\u0C15\u0C55\u0C3C", Script.Telugu));
    }

    [Fact]
    public void KannadaJihvamuliyaTakesNoSign()
    {
        // R-TS-0095: not even an anusvara.
        Assert.Equal(new[] { KJihvamuliya, KCircle, KAnusvara }, Glyphs(Knda, "\u0CF1\u0C82", Script.Kannada));
    }

    [Fact]
    public void AnAvagrahaTakesNoHalant()
    {
        // R-TS-0096: the halant and its consonant go on a dotted circle; the anusvara stays (R-TS-0066).
        Assert.Equal(new[] { KAvagraha, KCircle, KKaBelow }, Glyphs(Knda, "\u0CBD\u0CCD\u0C95", Script.Kannada));
        Assert.Equal(new[] { KAvagraha, KAnusvara }, Glyphs(Knda, "\u0CBD\u0C82", Script.Kannada));
    }

    // ---- R-TS-0115, R-TS-0116: statement 14 ----

    [Fact]
    public void ABinduLetterTakesEveryHalantConsonantWithABelowBaseForm()
    {
        // R-TS-0115: U+0C80 takes two subjoined consonants, as a consonant base does (statement 14 P3-A10 control 5).
        Assert.Equal(new[] { KCandrabindu, KShaBelow, KKaBelow }, Glyphs(Knda, "\u0C80\u0CCD\u0CB6\u0CCD\u0C95", Script.Kannada));
        Assert.Equal(new[] { KCandrabindu, KKaBelow }, Glyphs(Knda, "\u0C80\u0CCD\u0C95", Script.Kannada));
    }

    [Fact]
    public void ThePreBaseRaGoesInFrontOfTheCircleUnderMlm2()
    {
        // R-TS-0116: the circle takes the pre-base Ra, which goes in front of it as it goes in front of Ka (P3-A15 3).
        Assert.Equal(new[] { MRaPref, MCircle }, Glyphs(Mlm2, "\u0D4D\u0D30", Script.Malayalam));
        Assert.Equal(new[] { 0, 0 }, Clusters(Mlm2, "\u0D4D\u0D30", Script.Malayalam));
        Assert.Equal(new[] { MRaPref, MCircle }, Glyphs(Mlm2, "\u25CC\u0D4D\u0D30", Script.Malayalam));
        Assert.Equal(new[] { MRaPref, MKa }, Glyphs(Mlm2, "\u0D15\u0D4D\u0D30", Script.Malayalam));
    }

    // ---- R-TS-0117, R-TS-0118: statement 17 ----

    [Fact]
    public void AJoinerStaysRightAfterTheMovedPreBaseMatra()
    {
        // R-TS-0117: Tamil and Malayalam e + joiner + anusvara: the e in front of Ka, the joiner right after it
        // (statement 17 P3-A16 8, control 16, 4; P3-A17 6).
        Assert.Equal(new[] { TE, TZw, TKa, TAnusvara }, Glyphs(Taml, "\u0B95\u0BC6\u200D\u0B82", Script.Tamil));
        Assert.Equal(new[] { TE, TZw, TKa, TAnusvara }, Glyphs(Taml, "\u0B95\u0BC6\u200C\u0B82", Script.Tamil));
        Assert.Equal(new[] { ME, MSpace, MKa, MAnusvara }, Glyphs(Mlm2, "\u0D15\u0D46\u200C\u0D02", Script.Malayalam));
        Assert.Equal(new[] { ME, MSpace, MKa, MAnusvara }, Glyphs(Mlym, "\u0D15\u0D46\u200C\u0D02", Script.Malayalam));
    }

    [Fact]
    public void UnderTheOldModelAMovedPreBaseMatraTakesTheSyllableIntoOneCluster()
    {
        // R-TS-0118: mlym keeps everything in cluster 0; mlm2 keeps the ZWNJ's cluster for the ZWNJ and the anusvara
        // (statement 17 P3-A16 4, 5).
        Assert.Equal(new[] { 0, 0, 0, 0 }, Clusters(Mlym, "\u0D15\u0D46\u200C\u0D02", Script.Malayalam));
        Assert.Equal(new[] { 0, 0, 0, 0, 0 }, Clusters(Mlym, "\u0D15\u0D4A\u200C\u0D02", Script.Malayalam));
        Assert.Equal(new[] { 0, 0, 0, 2 }, Clusters(Mlm2, "\u0D15\u0D46\u200C\u0D02", Script.Malayalam));
        Assert.Equal(new[] { 0, 0, 0, 2, 2 }, Clusters(Mlm2, "\u0D15\u0D4A\u200C\u0D02", Script.Malayalam));
    }

    // ---- R-TS-0114: the Gurmukhi udaat ----

    [Fact]
    public void GurmukhiUdaatGoesBeforeThePostBaseYa()
    {
        // In front of the post-base Ya (statement 7 K3 control 6), but not ahead of a yakash typed before it.
        Assert.Equal(new[] { PKa, PUdaat, PYaPost }, Glyphs(GuruPost, "\u0A15\u0A4D\u0A2F\u0A51", Script.Gurmukhi));
        Assert.Equal(new[] { PKa, PYakash, PUdaat }, Glyphs(GuruPost, "\u0A15\u0A75\u0A51", Script.Gurmukhi));
    }

    // ---- Fonts ----

    private const int RephGlyph = 9;

    /// <summary>
    /// Devanagari with nukt-free basic forms: akhn (Ka H Ssa), rphf (Ra H), blwf, half (Ka H). Under dev2 the blwf
    /// lookups are Halant + Ra and Halant + Ya; under deva, Ra + Halant and Ya + Halant, as the old model reads them.
    /// </summary>
    private static byte[] BuildDevanagari(string scriptTag)
    {
        int[] advances = new int[18];
        Array.Fill(advances, 500);
        foreach (int mark in new[] { Zw, Halant, Reph, RaBelow, Anusvara, USign, YaBelow })
        {
            advances[mark] = 0;
        }

        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, Zw), (0x0902, 0x0902, Anusvara), (0x0915, 0x0915, Ka), (0x0924, 0x0924, Ta), (0x092F, 0x092F, Ya),
            (0x0930, 0x0930, Ra), (0x0937, 0x0937, Ssa), (0x093D, 0x093D, Avagraha), (0x093F, 0x093F, ISign), (0x0941, 0x0941, USign),
            (0x094D, 0x094D, Halant), (0x25CC, 0x25CC, Circle))));

        bool old = scriptTag == "deva";
        Node akhn = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(Ka)).U16(1).O16(L.List(L.N().U16(KSsa, 3, Halant, Ssa))));
        Node rphf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(Ra)).U16(1).O16(L.List(L.N().U16(Reph, 2, Halant))));
        Node blwf = old
            ? L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(Ra, Ya)).U16(2)
                .O16(L.List(L.N().U16(RaBelow, 2, Halant))).O16(L.List(L.N().U16(YaBelow, 2, Halant))))
            : L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(Halant)).U16(1)
                .O16(L.List(L.N().U16(RaBelow, 2, Ra), L.N().U16(YaBelow, 2, Ya))));
        Node half = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(Ka)).U16(1).O16(L.List(L.N().U16(KaHalf, 2, Halant))));
        Node gsub = L.LayoutTable(Scripts(scriptTag, 4),
            Features(("akhn", L.Feature(0)), ("blwf", L.Feature(2)), ("half", L.Feature(3)), ("rphf", L.Feature(1))),
            L.List(akhn, rphf, blwf, half));

        Node gdef = L.N().U16(1, 0).O16(L.Class2((Ka, Ssa, 1), (Halant, Halant, 3), (KaHalf, KaHalf, 1), (Reph, RaBelow, 3),
            (KSsa, KSsa, 1), (Anusvara, USign, 3), (Avagraha, Ya, 1), (YaBelow, YaBelow, 3), (ISign, ISign, 1))).O16(null).O16(null).O16(null);

        return FontBuilder.Basic(18, unitsPerEm: 1000, advances: advances)
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Table("GDEF", gdef.Build()).Build();
    }

    /// <summary>A font with only a cmap: every glyph 500 units wide.</summary>
    private static byte[] BuildPlain(int glyphCount, params (int, int, int)[] ranges)
    {
        int[] advances = new int[glyphCount];
        Array.Fill(advances, 500);
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12, ranges.OrderBy(r => r.Item1).ToArray())));
        return FontBuilder.Basic(glyphCount, unitsPerEm: 1000, advances: advances).Table("cmap", cmap).Build();
    }

    /// <summary>Odia with blwf (Halant + Ssa) under ory2, so Ssa after a halant is below the base.</summary>
    private static byte[] BuildOdia()
    {
        int[] advances = new int[16];
        Array.Fill(advances, 500);
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x0B01, 0x0B01, OCandrabindu), (0x0B15, 0x0B15, OKa), (0x0B1C, 0x0B1C, OJa), (0x0B22, 0x0B22, ODdha),
            (0x0B30, 0x0B30, ORa), (0x0B37, 0x0B37, OSsa), (0x0B3C, 0x0B3C, ONukta), (0x0B3F, 0x0B3F, OI), (0x0B4D, 0x0B4D, OHalant),
            (0x0B55, 0x0B55, OOverline), (0x25CC, 0x25CC, OCircle))));
        Node blwf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(OHalant)).U16(1)
            .O16(L.List(L.N().U16(OSsaBelow, 2, OSsa), L.N().U16(OJaBelow, 2, OJa))));
        Node rphf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(ORa)).U16(1).O16(L.List(L.N().U16(OReph, 2, OHalant))));
        Node gsub = L.LayoutTable(Scripts("ory2", 2), Features(("blwf", L.Feature(0)), ("rphf", L.Feature(1))), L.List(blwf, rphf));
        return FontBuilder.Basic(16, unitsPerEm: 1000, advances: advances)
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    /// <summary>Gujarati with rphf (Ra + Virama) under gjr2, to place the reph.</summary>
    private static byte[] BuildGujarati()
    {
        const int JRa = 10, JVirama = 11;
        int[] advances = new int[13];
        Array.Fill(advances, 500);
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, Zw), (0x0A82, 0x0A82, JAnusvara), (0x0A83, 0x0A83, JVisarga), (0x0A95, 0x0A95, JKa),
            (0x0AB0, 0x0AB0, JRa), (0x0ABE, 0x0ABE, JAa), (0x0AC8, 0x0AC8, JAi), (0x0ACD, 0x0ACD, JVirama), (0x0AE1, 0x0AE1, JLl),
            (0x0AFB, 0x0AFB, JShadda), (0x25CC, 0x25CC, JCircle))));
        Node rphf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(JRa)).U16(1).O16(L.List(L.N().U16(RephGlyph, 2, JVirama))));
        Node gsub = L.LayoutTable(Scripts("gjr2", 1), Features(("rphf", L.Feature(0))), L.List(rphf));
        return FontBuilder.Basic(13, unitsPerEm: 1000, advances: advances)
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    private static byte[] MalayalamCmap() => FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
        (0x20, 0x20, MSpace), (0x0D02, 0x0D02, MAnusvara), (0x0D05, 0x0D05, MA), (0x0D15, 0x0D15, MKa), (0x0D24, 0x0D24, MTa), (0x0D30, 0x0D30, MRa), (0x0D32, 0x0D32, MLa),
        (0x0D35, 0x0D35, MVa), (0x0D3C, 0x0D3C, MKiller), (0x0D3E, 0x0D3E, MAa), (0x0D46, 0x0D46, ME), (0x0D47, 0x0D47, MEe),
        (0x0D48, 0x0D48, MAi), (0x0D4A, 0x0D4A, MO), (0x0D4D, 0x0D4D, MHalant), (0x0D4E, 0x0D4E, MDotReph), (0x0D57, 0x0D57, MAuLength),
        (0x25CC, 0x25CC, MCircle))));

    /// <summary>
    /// Malayalam under mlm2: 'pref' (Halant + Ra, but not after Ta: a chain rule that matches and substitutes nothing)
    /// and 'pstf' (Halant + Va).
    /// </summary>
    private static byte[] BuildMalayalamNew()
    {
        int[] advances = new int[24];
        Array.Fill(advances, 500);
        Node block = L.N().U16(3).U16(1).O16(L.Cov1(MTa)).U16(2).O16(L.Cov1(MHalant)).O16(L.Cov1(MRa)).U16(0).U16(0);
        Node pref = L.N().U16(3).U16(0).U16(2).O16(L.Cov1(MHalant)).O16(L.Cov1(MRa)).U16(0).U16(1).U16(0, 2);
        Node prefChain = L.Lookup(6, 0, 0, block, pref);
        Node pstf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(MHalant)).U16(1).O16(L.List(L.N().U16(MVaPost, 2, MVa))));
        Node raPref = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(MHalant)).U16(1).O16(L.List(L.N().U16(MRaPref, 2, MRa))));
        Node gsub = L.LayoutTable(Scripts("mlm2", 2), Features(("pref", L.Feature(0)), ("pstf", L.Feature(1))),
            L.List(prefChain, pstf, raPref));
        return FontBuilder.Basic(24, unitsPerEm: 1000, advances: advances)
            .Table("cmap", MalayalamCmap()).Table("GSUB", gsub.Build()).Build();
    }

    /// <summary>
    /// Malayalam under mlym: 'blwf' ligates La + Virama and then splits the ligature into Virama + La, 'half' (La +
    /// Virama) and 'pstf' (Va + Virama), all read from Consonant + Halant.
    /// </summary>
    private static byte[] BuildMalayalamOld()
    {
        int[] advances = new int[24];
        Array.Fill(advances, 500);
        Node blwfLigature = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(MLa)).U16(1).O16(L.List(L.N().U16(MLaSub, 2, MHalant))));
        Node blwfSplit = L.Lookup(2, 0, 0, L.N().U16(1).O16(L.Cov1(MLaSub)).U16(1).O16(L.N().U16(2, MHalant, MLa)));
        Node half = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(MLa)).U16(1).O16(L.List(L.N().U16(MLaHalf, 2, MHalant))));
        Node pstf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(MVa)).U16(1).O16(L.List(L.N().U16(MVaPost, 2, MHalant))));
        Node gsub = L.LayoutTable(Scripts("mlym", 3),
            Features(("blwf", L.Feature(0, 1)), ("half", L.Feature(2)), ("pstf", L.Feature(3))),
            L.List(blwfLigature, blwfSplit, half, pstf));
        return FontBuilder.Basic(24, unitsPerEm: 1000, advances: advances)
            .Table("cmap", MalayalamCmap()).Table("GSUB", gsub.Build()).Build();
    }

    /// <summary>Tamil under tml2, with one 'akhn' rule (two au length marks) that the tests don't meet.</summary>
    private static byte[] BuildTamil()
    {
        int[] advances = new int[13];
        Array.Fill(advances, 500);
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, TZw), (0x0B82, 0x0B82, TAnusvara), (0x0B95, 0x0B95, TKa), (0x0BBE, 0x0BBE, TAa), (0x0BC0, 0x0BC0, TIi), (0x0BC6, 0x0BC6, TE),
            (0x0BC7, 0x0BC7, TEe), (0x0BC8, 0x0BC8, TAi), (0x0BCA, 0x0BCA, TO), (0x0BCD, 0x0BCD, THalant),
            (0x0BD7, 0x0BD7, TAuLength), (0x25CC, 0x25CC, TCircle))));
        Node akhn = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(TAuLength)).U16(1).O16(L.List(L.N().U16(TO, 2, TAuLength))));
        Node gsub = L.LayoutTable(Scripts("tml2", 1), Features(("akhn", L.Feature(0))), L.List(akhn));
        return FontBuilder.Basic(13, unitsPerEm: 1000, advances: advances)
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    /// <summary>Telugu under tel2: 'blwf' Halant + Ssa; 'rphf' Ra + Halant + ZWJ.</summary>
    private static byte[] BuildTelugu()
    {
        int[] advances = new int[14];
        Array.Fill(advances, 500);
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x0C15, 0x0C15, UKa), (0x0C24, 0x0C24, UTa), (0x0C30, 0x0C30, URa), (0x0C37, 0x0C37, USsa), (0x0C3C, 0x0C3C, UNukta),
            (0x0C4D, 0x0C4D, UHalant), (0x0C55, 0x0C55, ULength), (0x0C62, 0x0C62, UVocalicL), (0x200D, 0x200D, UZwj),
            (0x25CC, 0x25CC, UCircle))));
        Node blwf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(UHalant)).U16(1).O16(L.List(L.N().U16(USsaBelow, 2, USsa))));
        Node rphf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(URa)).U16(1).O16(L.List(L.N().U16(UReph, 3, UHalant, UZwj))));
        Node gsub = L.LayoutTable(Scripts("tel2", 2), Features(("blwf", L.Feature(0)), ("rphf", L.Feature(1))), L.List(blwf, rphf));
        return FontBuilder.Basic(14, unitsPerEm: 1000, advances: advances)
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    /// <summary>
    /// Kannada under knd2: one 'akhn' rule (two length marks) that the tests don't meet; 'rphf' Ra + Halant; 'blwf'
    /// Halant + Ka, Halant + Sha; 'half' Ra + Halant + ZWJ.
    /// </summary>
    private static byte[] BuildKannada()
    {
        int[] advances = new int[23];
        Array.Fill(advances, 500);
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, KZwj), (0x0C80, 0x0C80, KCandrabindu), (0x0C82, 0x0C82, KAnusvara), (0x0C95, 0x0C95, KKa), (0x0CB0, 0x0CB0, KRa),
            (0x0CB6, 0x0CB6, KSha), (0x0CBD, 0x0CBD, KAvagraha), (0x0CBF, 0x0CBF, KI), (0x0CC1, 0x0CC1, KU), (0x0CC2, 0x0CC2, KUu),
            (0x0CC6, 0x0CC6, KE), (0x0CCA, 0x0CCA, KO), (0x0CCB, 0x0CCB, KOo), (0x0CCD, 0x0CCD, KHalant), (0x0CD5, 0x0CD5, KLength),
            (0x0CF1, 0x0CF1, KJihvamuliya), (0x200D, 0x200D, KZwj), (0x25CC, 0x25CC, KCircle))));
        Node akhn = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(KLength)).U16(1).O16(L.List(L.N().U16(KO, 2, KLength))));
        Node rphf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(KRa)).U16(1).O16(L.List(L.N().U16(KReph, 2, KHalant))));
        Node blwf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(KHalant)).U16(1)
            .O16(L.List(L.N().U16(KKaBelow, 2, KKa), L.N().U16(KShaBelow, 2, KSha))));
        Node half = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(KRa)).U16(1).O16(L.List(L.N().U16(KRaHalf, 3, KHalant, KZwj))));
        Node gsub = L.LayoutTable(Scripts("knd2", 4),
            Features(("akhn", L.Feature(0)), ("blwf", L.Feature(2)), ("half", L.Feature(3)), ("rphf", L.Feature(1))),
            L.List(akhn, rphf, blwf, half));
        return FontBuilder.Basic(23, unitsPerEm: 1000, advances: advances)
            .Table("cmap", cmap).Table("GSUB", gsub.Build()).Build();
    }

    /// <summary>Gurmukhi under gur2: 'pstf' Halant + Ya.</summary>
    private static byte[] BuildGurmukhiPostYa()
    {
        int[] advances = new int[9];
        Array.Fill(advances, 500);
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x0A15, 0x0A15, PKa), (0x0A2F, 0x0A2F, PYa), (0x0A4D, 0x0A4D, PHalant), (0x0A51, 0x0A51, PUdaat),
            (0x0A75, 0x0A75, PYakash), (0x25CC, 0x25CC, PCircle))));
        Node pstf = L.Lookup(4, 0, 0, L.N().U16(1).O16(L.Cov1(PHalant)).U16(1).O16(L.List(L.N().U16(PYaPost, 2, PYa))));
        Node gsub = L.LayoutTable(Scripts("gur2", 1), Features(("pstf", L.Feature(0))), L.List(pstf));
        return FontBuilder.Basic(9, unitsPerEm: 1000, advances: advances)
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

using Chuvadi.OpenType;
using Chuvadi.Text.Shaping.Unicode;

namespace Chuvadi.Text.Shaping.Engine.Indic;

/// <summary>The character classes the syllable patterns use (MS-* "Find next syllable" legend).</summary>
internal static class IndicClass
{
    internal const byte Other = 0;
    internal const byte Consonant = 1;
    internal const byte Ra = 2;
    internal const byte Vowel = 3;
    internal const byte Nukta = 4;
    internal const byte Halant = 5;
    internal const byte Matra = 6;
    internal const byte SyllableModifier = 7;
    internal const byte Vedic = 8;
    internal const byte Anudatta = 9;
    internal const byte Zwj = 10;
    internal const byte Zwnj = 11;
    internal const byte Placeholder = 12;
    internal const byte DottedCircle = 13;

    /// <summary>
    /// A letter that is the base of the marks after it, like a placeholder, but takes no reph: the avagraha (UCD
    /// Indic_Syllabic_Category Avagraha) and the Bengali vedic anusvara U+09FC (statement 4 H4; R-TS-0066).
    /// </summary>
    internal const byte Avagraha = 14;

    /// <summary>
    /// A reph that is a letter of its own: the Malayalam dot reph U+0D4E (UCD Consonant_Preceding_Repha). Like Ra +
    /// halant, it is the reph of the consonant after it (The Unicode Standard 18.0, section 12.9 "Dot Reph"; R-TS-0083).
    /// </summary>
    internal const byte Repha = 15;
}

/// <summary>
/// Positions inside a syllable, in visual order. Initial reordering sorts a syllable's characters by these values;
/// the reorder classes of the specs map onto them.
/// </summary>
internal static class IndicPosition
{
    internal const byte Start = 0;
    internal const byte PreBaseMatra = 1;
    internal const byte PreBaseConsonant = 2;
    internal const byte Base = 3;
    internal const byte AfterMain = 4;
    internal const byte AboveBaseConsonant = 5;
    internal const byte BeforeSub = 6;
    internal const byte BelowBaseConsonant = 7;
    internal const byte AfterSub = 8;
    internal const byte BeforePost = 9;
    internal const byte PostBaseConsonant = 10;

    // TRACE R-TS-0080
    /// <summary>
    /// A consonant after the base with a 'pref' form, and its halant (MS-* "Identify key positions": PreBaseReorderingRa
    /// comes after the post-base consonants; R-TS-0080). Final reordering moves the glyph 'pref' made to pre-base.
    /// </summary>
    internal const byte PreBaseReorderingRa = 11;
    internal const byte AfterPost = 12;
    internal const byte End = 13;

    /// <summary>Not a position: a sign that stays where it was typed takes the position of the glyph before it (statement 3 G9).</summary>
    internal const byte KeepPlace = 254;
}

/// <summary>One script's static profile: Ra, the reph class, the reorder classes and the basic features its spec lists.</summary>
internal sealed class IndicScript
{
    internal static readonly IndicScript Devanagari = new IndicScript("Devanagari", 0x0900, 0x097F, 0x0930, -1, IndicPosition.BeforePost,
        Tags("nukt", "akhn", "rphf", "rkrf", "blwf", "half", "vatu", "cjct"), hasInit: false);

    // Reph AfterPostscript, not the spec's BeforePostscript: observed, it goes after the right-side and below matras
    // (statement 3 G6 1, 2, 5).
    internal static readonly IndicScript Gujarati = new IndicScript("Gujarati", 0x0A80, 0x0AFF, 0x0AB0, -1, IndicPosition.AfterPost,
        Tags("nukt", "akhn", "rphf", "rkrf", "blwf", "half", "vatu", "cjct"), hasInit: false);

    internal static readonly IndicScript Gurmukhi = new IndicScript("Gurmukhi", 0x0A00, 0x0A7F, 0x0A30, -1, IndicPosition.BeforeSub,
        Tags("nukt", "akhn", "rphf", "blwf", "half", "pstf", "vatu", "cjct"), hasInit: false);

    internal static readonly IndicScript Bengali = new IndicScript("Bengali", 0x0980, 0x09FF, 0x09B0, 0x09F0, IndicPosition.AfterSub,
        Tags("nukt", "akhn", "rphf", "blwf", "half", "pstf", "vatu", "cjct"), hasInit: true);

    internal static readonly IndicScript Odia = new IndicScript("Odia", 0x0B00, 0x0B7F, 0x0B30, -1, IndicPosition.AfterMain,
        Tags("nukt", "akhn", "rphf", "blwf", "pstf", "cjct"), hasInit: false);

    // TRACE R-TS-0079
    // MS-MLYM: Ra U+0D30 AfterMain; the basic shaping forms nukt, akhn, rphf, pref, blwf, half, pstf, cjct.
    internal static readonly IndicScript Malayalam = new IndicScript("Malayalam", 0x0D00, 0x0D7F, 0x0D30, -1, IndicPosition.AfterMain,
        Tags("nukt", "akhn", "rphf", "pref", "blwf", "half", "pstf", "cjct"), hasInit: false) { MatraBeforeMain = true };

    // TRACE R-TS-0087
    // MS-TAML: Ra U+0BB0 AfterPostscript; the basic shaping forms nukt, akhn, rphf, pref, half; pre-base matras
    // BeforeMain.
    internal static readonly IndicScript Tamil = new IndicScript("Tamil", 0x0B80, 0x0BFF, 0x0BB0, -1, IndicPosition.AfterPost,
        Tags("nukt", "akhn", "rphf", "pref", "half"), hasInit: false) { MatraBeforeMain = true };

    // TRACE R-TS-0088
    // MS-TELU: Ra U+0C30 AfterPostscript; the basic shaping forms nukt, akhn, rphf, pref, blwf, half, pstf, cjct.
    internal static readonly IndicScript Telugu = new IndicScript("Telugu", 0x0C00, 0x0C7F, 0x0C30, -1, IndicPosition.AfterPost,
        Tags("nukt", "akhn", "rphf", "pref", "blwf", "half", "pstf", "cjct"), hasInit: false)
    {
        BlwfAfterBaseOnly = true,
        ZwjAfterRaOnlyStopsReph = true,
        LengthMarksBeforeNukta = true,
    };

    // TRACE R-TS-0088
    // MS-KNDA: Ra U+0CB0 After Postscript; the same basic shaping forms.
    internal static readonly IndicScript Kannada = new IndicScript("Kannada", 0x0C80, 0x0CFF, 0x0CB0, -1, IndicPosition.AfterPost,
        Tags("nukt", "akhn", "rphf", "pref", "blwf", "half", "pstf", "cjct"), hasInit: false)
    {
        BlwfAfterBaseOnly = true,
        ZwjAfterRaOnlyStopsReph = true,
    };

    private IndicScript(string name, int first, int last, int ra, int ra2, byte rephPosition, Tag[] basicFeatures, bool hasInit)
    {
        Name = name;
        First = first;
        Last = last;
        RaCodePoint = ra;
        Ra2CodePoint = ra2;
        RephPosition = rephPosition;
        BasicFeatures = basicFeatures;
        HasInit = hasInit;
        PrefStage = System.Array.IndexOf(basicFeatures, Tag.Parse("pref"));
    }

    internal string Name { get; }

    internal int First { get; }

    internal int Last { get; }

    internal int RaCodePoint { get; }

    internal int Ra2CodePoint { get; }

    internal byte RephPosition { get; }

    internal Tag[] BasicFeatures { get; }

    internal bool HasInit { get; }

    // TRACE R-TS-0084
    // TRACE R-TS-0111
    /// <summary>
    /// True when the spec's reorder class of the pre-base matras is BeforeMain (MS-MLYM: U+0D46 to U+0D48): final
    /// reordering puts them just before the main consonant, after the half forms, not after the last standalone halant.
    /// </summary>
    internal bool MatraBeforeMain { get; private init; }

    // TRACE R-TS-0089
    // TRACE R-TS-0142
    // Never a consonant before the base taking 'blwf': the consonant after a halant with no below form starts a new
    // syllable (statement 14 P3-A12 1 to 8, controls 1 to 13).
    /// <summary>
    /// True when 'blwf' applies only to the consonants after the base (the post mask bit), so a consonant before the
    /// base keeps its half or halant form (Telugu, Kannada). False: 'blwf' applies to the whole syllable (R-TS-0049).
    /// </summary>
    internal bool BlwfAfterBaseOnly { get; private init; }

    // TRACE R-TS-0092
    /// <summary>
    /// True when a ZWJ after an initial Ra + Halant only stops the reph (MS-TELU, MS-KNDA): Ra stays a base candidate
    /// and the consonant after the ZWJ keeps its below-base or post-base form (statement 10 P3-A4). False keeps
    /// R-TS-0065 there too (Devanagari: Ra + Halant + ZWJ is Ra's half form).
    /// </summary>
    internal bool ZwjAfterRaOnlyStopsReph { get; private init; }

    // TRACE R-TS-0094
    /// <summary>
    /// True when a length mark (Telugu U+0C55, U+0C56) goes in front of a nukta just before it, whichever was typed
    /// first (statement 10 P3-A6).
    /// </summary>
    internal bool LengthMarksBeforeNukta { get; private init; }

    /// <summary>The index of 'pref' among the basic features, or -1 (R-TS-0080).</summary>
    internal int PrefStage { get; }

    internal static IndicScript? For(Script script)
    {
        if (script == Script.Devanagari)
        {
            return Devanagari;
        }

        if (script == Script.Gujarati)
        {
            return Gujarati;
        }

        if (script == Script.Gurmukhi)
        {
            return Gurmukhi;
        }

        if (script == Script.Bengali)
        {
            return Bengali;
        }

        if (script == Script.Malayalam)
        {
            return Malayalam;
        }

        if (script == Script.Tamil)
        {
            return Tamil;
        }

        if (script == Script.Telugu)
        {
            return Telugu;
        }

        if (script == Script.Kannada)
        {
            return Kannada;
        }

        return script == Script.Odia ? Odia : null;
    }

    internal bool IsRa(int cp) => cp == RaCodePoint || cp == Ra2CodePoint;

    // TRACE R-TS-0045
    /// <summary>The syllable class of a character (UCD Indic_Syllabic_Category, with the spec's classes).</summary>
    internal byte ClassOf(int cp)
    {
        if (cp == 0x200D)
        {
            return IndicClass.Zwj;
        }

        if (cp == 0x200C)
        {
            return IndicClass.Zwnj;
        }

        if (cp == 0x00A0)
        {
            return IndicClass.Placeholder;
        }

        if (cp == 0x25CC)
        {
            return IndicClass.DottedCircle;
        }

        if (cp == 0x0952)
        {
            return IndicClass.Anudatta;
        }

        switch (UnicodeData.GetIndicSyllabicCategory(cp))
        {
            case IndicSyllabicCategory.ConsonantWithStacker when cp >= First && cp <= Last:
                // TRACE R-TS-0090
                // TRACE R-TS-0095
                // Kannada U+0CF1, U+0CF2: a base for no sign at all; every sign after them goes on a dotted circle
                // (statement 10 P3-A7).
                return IndicClass.Other;
            case IndicSyllabicCategory.Consonant:
            case IndicSyllabicCategory.ConsonantDead:
            case IndicSyllabicCategory.ConsonantWithStacker:
                return IsRa(cp) ? IndicClass.Ra : IndicClass.Consonant;
            case IndicSyllabicCategory.ConsonantPlaceholder:
            case IndicSyllabicCategory.Number:
                // Digits are bases like a placeholder, the ASCII ones too (statement 3 G1).
                return IndicClass.Placeholder;
            case IndicSyllabicCategory.VowelIndependent:
                return IndicClass.Vowel;
            case IndicSyllabicCategory.ConsonantPrecedingRepha:
                // TRACE R-TS-0083
                // TRACE R-TS-0110
                return IndicClass.Repha;
            case IndicSyllabicCategory.Avagraha:
                // TRACE R-TS-0066
                // A base for the marks after it (statement 4 H4 1 to 5).
                return IndicClass.Avagraha;
            case IndicSyllabicCategory.Nukta:
                return IndicClass.Nukta;
            case IndicSyllabicCategory.Virama:
                return IndicClass.Halant;
            case IndicSyllabicCategory.VowelDependent:
                return IndicClass.Matra;
            case IndicSyllabicCategory.PureKiller:
                // TRACE R-TS-0086
                // TRACE R-TS-0113
                // Malayalam U+0D3B, U+0D3C: they take the vowel sign's place in the syllable, and a vowel sign may follow.
                return IndicClass.Matra;
            case IndicSyllabicCategory.ConsonantMedial:
                // Gurmukhi yakash: a modifier may follow it, it may not follow a modifier (statement 3 G3 8, 9).
                return IndicClass.Matra;
            case IndicSyllabicCategory.Bindu:
                // U+09FC is a Bindu but a letter (gc Lo), not a mark: a base like the avagraha (statement 4 H4 6, 7;
                // R-TS-0066).
                return UnicodeData.IsMark(cp) ? IndicClass.SyllableModifier : IndicClass.Avagraha;
            case IndicSyllabicCategory.Visarga:
            case IndicSyllabicCategory.GeminationMark:
            case IndicSyllabicCategory.SyllableModifier:
                // Syllable_Modifier: the Bengali sandhi mark U+09FE, which a visarga may follow (statement 4 H4 8).
                return IndicClass.SyllableModifier;
            case IndicSyllabicCategory.CantillationMark:
            case IndicSyllabicCategory.ToneMark:
                return IndicClass.Vedic;
            default:
                // A combining mark of the script with no Indic category (U+0953, U+0954) needs a base like the vedic
                // signs (statement Q2: every mark without a base gets the dotted circle).
                return cp >= First && cp <= Last && UnicodeData.IsMark(cp) ? IndicClass.Vedic : IndicClass.Other;
        }
    }

    // TRACE R-TS-0050
    /// <summary>The reorder position of a matra or syllable modifier (the spec's reorder-class table, else its UCD position).</summary>
    internal byte MatraPosition(int cp)
    {
        byte fromTable = this == Devanagari ? Devanagari_(cp)
            : this == Gujarati ? Gujarati_(cp)
            : this == Gurmukhi ? Gurmukhi_(cp)
            : this == Bengali ? Bengali_(cp)
            : this == Malayalam ? Malayalam_(cp)
            : this == Tamil ? Tamil_(cp)
            : this == Telugu ? Telugu_(cp)
            : this == Kannada ? Kannada_(cp)
            : Odia_(cp);
        if (fromTable != 255)
        {
            return fromTable;
        }

        if (ClassOf(cp) != IndicClass.Matra)
        {
            return IndicPosition.End;
        }

        if (UnicodeData.GetIndicPositionalCategory(cp) == IndicPositionalCategory.Left)
        {
            return IndicPosition.PreBaseMatra;
        }

        // Matras the table does not list. Devanagari: every listed matra that is not pre-base is AfterSubscript, and the
        // later additions (U+093A, U+093B, U+094F, U+0955 to U+0957) take the same class. Gujarati and Gurmukhi: the
        // right-side class of their tables below. Bengali and Odia: a below or right sign takes the
        // class the table gives the signs on that side (U+0B44 as U+0B41 to U+0B43). A top sign: in Odia the class the
        // table gives the top signs U+0B3F and U+0B56, AfterMain (U+0B53, U+0B54: statement 4 H9 6; R-TS-0070), except
        // U+0B55, which stays where it was typed (statement 3 G9 1, 2); in Bengali, whose table lists no top vowel
        // sign, where it was typed.
        if (this == Devanagari)
        {
            return IndicPosition.AfterSub;
        }

        if (this == Gurmukhi || this == Gujarati)
        {
            return IndicPosition.AfterPost;
        }

        return UnicodeData.GetIndicPositionalCategory(cp) switch
        {
            // TRACE R-TS-0070
            IndicPositionalCategory.Top => this == Odia && cp != 0x0B55 ? IndicPosition.AfterMain : IndicPosition.KeepPlace,
            IndicPositionalCategory.Bottom => IndicPosition.AfterSub,
            _ => IndicPosition.AfterPost,
        };
    }

    // MS-DEVA "Character reordering Classes for Devanagari".
    private static byte Devanagari_(int cp) => cp switch
    {
        0x093F => IndicPosition.PreBaseMatra,
        >= 0x0945 and <= 0x0948 => IndicPosition.AfterSub,
        >= 0x0941 and <= 0x0944 or 0x0962 or 0x0963 => IndicPosition.AfterSub,
        0x093E or 0x0940 or (>= 0x0949 and <= 0x094C) => IndicPosition.AfterSub,
        _ => 255,
    };

    // MS-GUJR table ("0AC5, 0AC, 0AC8" read as 0AC5, 0AC7, 0AC8). The shadda, which the table doesn't list, stays where
    // it was typed: before a vowel sign that follows it, and before the reph (statement 4 H5 1 to 3, H8 3; R-TS-0067).
    private static byte Gujarati_(int cp) => cp switch
    {
        0x0ABF => IndicPosition.PreBaseMatra,
        0x0AFB => IndicPosition.KeepPlace,
        0x0AC5 or 0x0AC7 or 0x0AC8 => IndicPosition.AfterSub,
        >= 0x0AC1 and <= 0x0AC4 or 0x0AE2 or 0x0AE3 => IndicPosition.AfterPost,
        0x0ABE or 0x0AC0 or 0x0AC9 or 0x0ACB or 0x0ACC => IndicPosition.AfterPost,
        _ => 255,
    };

    // MS-GURU table. The table puts the top matras (0A47, 0A48, 0A4B, 0A4C) at AfterSubscript; observed, every sign
    // comes after the post-base Ya (statement 3 G7), so they are AfterPostscript like the others.
    private static byte Gurmukhi_(int cp) => cp switch
    {
        0x0A3F => IndicPosition.PreBaseMatra,
        0x0A47 or 0x0A48 or 0x0A4B or 0x0A4C => IndicPosition.AfterPost,
        0x0A41 or 0x0A42 => IndicPosition.AfterPost,
        0x0A3E or 0x0A40 => IndicPosition.AfterPost,
        0x0A01 or 0x0A02 or 0x0A70 or 0x0A71 => IndicPosition.AfterPost,
        _ => 255,
    };

    // MS-BENG table.
    private static byte Bengali_(int cp) => cp switch
    {
        0x09BF or 0x09C7 or 0x09C8 => IndicPosition.PreBaseMatra,
        >= 0x09C1 and <= 0x09C4 or 0x09E2 or 0x09E3 => IndicPosition.AfterSub,
        0x09BE or 0x09C0 or 0x09D7 or 0x0981 => IndicPosition.AfterPost,
        _ => 255,
    };

    // MS-ORYA table.
    private static byte Odia_(int cp) => cp switch
    {
        0x0B47 => IndicPosition.PreBaseMatra,
        0x0B3F or 0x0B56 => IndicPosition.AfterMain,
        >= 0x0B41 and <= 0x0B43 => IndicPosition.AfterSub,
        0x0B3E or 0x0B40 or 0x0B57 => IndicPosition.AfterPost,
        0x0B01 => IndicPosition.BeforeSub,
        _ => 255,
    };

    // MS-MLYM table. U+0D44, U+0D62 and U+0D63, which it doesn't list, are below signs like U+0D41 to U+0D43, so they
    // take the same class (R-TS-0079). The pure killers U+0D3B and U+0D3C, which it doesn't list either, go after the
    // below-base consonants and before the post-base ones, as observed (R-TS-0086).
    // TRACE R-TS-0140
    // U+0D44, U+0D62 and U+0D63 go after the post-base consonants with the other below signs (statement 14 P3-A13 6 to 9).
    private static byte Malayalam_(int cp) => cp switch
    {
        >= 0x0D46 and <= 0x0D48 => IndicPosition.PreBaseMatra,
        >= 0x0D3E and <= 0x0D44 or 0x0D57 or 0x0D62 or 0x0D63 => IndicPosition.AfterPost,
        0x0D3B or 0x0D3C => IndicPosition.BeforePost,
        _ => 255,
    };

    // TRACE R-TS-0087
    // MS-TAML table: U+0BC6 to U+0BC8 BeforeMain; U+0BC0 AfterSubscript; U+0BBE, U+0BBF, U+0BC1, U+0BC2 and U+0BD7
    // AfterPostscript.
    private static byte Tamil_(int cp) => cp switch
    {
        >= 0x0BC6 and <= 0x0BC8 => IndicPosition.PreBaseMatra,
        0x0BC0 => IndicPosition.AfterSub,
        0x0BBE or 0x0BBF or 0x0BC1 or 0x0BC2 or 0x0BD7 => IndicPosition.AfterPost,
        _ => 255,
    };

    // TRACE R-TS-0088
    // MS-TELU table: U+0C3E to U+0C42, U+0C46, U+0C47, U+0C4A to U+0C4C, U+0C55, U+0C56 BeforeSubscript (one cell of
    // the table is cut off after "BeforeSubscript/"; read as BeforeSubscript); U+0C43, U+0C44 AfterSubscript. U+0C62
    // and U+0C63, which it doesn't list, BeforeSubscript like Kannada's U+0CE2 and U+0CE3 (R-TS-0088).
    // TRACE R-TS-0141
    // U+0C62 goes where the u goes, before a post-base consonant form (statement 14 P3-A13 controls 16, 18).
    private static byte Telugu_(int cp) => cp switch
    {
        >= 0x0C3E and <= 0x0C42 or 0x0C46 or 0x0C47 or >= 0x0C4A and <= 0x0C4C or 0x0C55 or 0x0C56 => IndicPosition.BeforeSub,
        0x0C62 or 0x0C63 => IndicPosition.BeforeSub,
        0x0C43 or 0x0C44 => IndicPosition.AfterSub,
        _ => 255,
    };

    // TRACE R-TS-0088
    // MS-KNDA table: U+0CBE, U+0CBF, U+0CC1, U+0CC2, U+0CC6, U+0CCC, U+0CE2, U+0CE3 BeforeSubscript; U+0CC3, U+0CC4,
    // U+0CD5, U+0CD6 AfterSubscript.
    private static byte Kannada_(int cp) => cp switch
    {
        0x0CBE or 0x0CBF or 0x0CC1 or 0x0CC2 or 0x0CC6 or 0x0CCC or 0x0CE2 or 0x0CE3 => IndicPosition.BeforeSub,
        0x0CC3 or 0x0CC4 or 0x0CD5 or 0x0CD6 => IndicPosition.AfterSub,
        _ => 255,
    };

    // TRACE R-TS-0060
    /// <summary>
    /// True when an independent vowel (or Gurmukhi bearer) followed by this vowel sign is a "Do Not Use" spelling of
    /// another vowel letter (The Unicode Standard 18.0, tables 12-1, 12-11, 12-17, 12-21, 12-23). The sign then does
    /// not belong to the vowel's syllable and gets a dotted circle (statement 3 G4). Only the vowel + sign pairs are
    /// listed, and the one sign + sign pair (Gujarati &lt;0AC5, 0ABE&gt; for 0AC9); the longer Gujarati sequences start
    /// with a listed pair.
    /// </summary>
    internal static bool IsDoNotUse(int vowel, int sign) => (vowel << 16 | sign) switch
    {
        // Devanagari, table 12-1.
        0x0905_0946 or 0x0905_093E or 0x0909_0941 or 0x090F_0945 or 0x090F_0946 or 0x090F_0947 => true,
        0x0905_0949 or 0x0906_0945 or 0x0905_094A or 0x0906_0946 or 0x0905_094B or 0x0906_0947 => true,
        0x0905_094C or 0x0906_0948 or 0x0905_0945 or 0x0905_093A or 0x0905_093B or 0x0906_093A => true,
        0x0905_094F or 0x0905_0956 or 0x0905_0957 => true,

        // Bengali, table 12-11.
        0x0985_09BE or 0x098B_09C3 or 0x098C_09E2 => true,

        // Gurmukhi, table 12-17.
        0x0A05_0A3E or 0x0A72_0A3F or 0x0A72_0A40 or 0x0A73_0A41 or 0x0A73_0A42 or 0x0A72_0A47 => true,
        0x0A05_0A48 or 0x0A73_0A4B or 0x0A05_0A4C => true,

        // Gujarati, table 12-21.
        0x0A85_0ABE or 0x0A85_0AC5 or 0x0A85_0AC7 or 0x0A85_0AC8 or 0x0A85_0AC9 or 0x0A85_0ACB or 0x0A85_0ACC => true,
        0x0AC5_0ABE => true,

        // Odia, table 12-23.
        0x0B05_0B3E or 0x0B0F_0B57 or 0x0B13_0B57 => true,
        _ => false,
    };

    /// <summary>The two- and three-part matras, split into their parts before reordering (R-TS-0050).</summary>
    internal static bool TrySplit(int cp, out int first, out int second)
    {
        (first, second) = cp switch
        {
            0x09CB => (0x09C7, 0x09BE),
            0x09CC => (0x09C7, 0x09D7),
            0x0B48 => (0x0B47, 0x0B56),
            0x0B4B => (0x0B47, 0x0B3E),
            0x0B4C => (0x0B47, 0x0B57),
            0x0D4A => (0x0D46, 0x0D3E),
            0x0D4B => (0x0D47, 0x0D3E),
            0x0D4C => (0x0D46, 0x0D57),
            0x0BCA => (0x0BC6, 0x0BBE),
            0x0BCB => (0x0BC7, 0x0BBE),
            0x0BCC => (0x0BC6, 0x0BD7),
            0x0C48 => (0x0C46, 0x0C56),
            0x0CC0 => (0x0CBF, 0x0CD5),
            0x0CC7 => (0x0CC6, 0x0CD5),
            0x0CC8 => (0x0CC6, 0x0CD6),
            0x0CCA => (0x0CC6, 0x0CC2),
            0x0CCB => (0x0CCA, 0x0CD5),
            _ => (0, 0),
        };
        return first != 0;
    }

    private static Tag[] Tags(params string[] tags) => System.Array.ConvertAll(tags, Tag.Parse);
}

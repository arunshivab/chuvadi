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
    internal const byte AfterPost = 11;
    internal const byte End = 12;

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
    }

    internal string Name { get; }

    internal int First { get; }

    internal int Last { get; }

    internal int RaCodePoint { get; }

    internal int Ra2CodePoint { get; }

    internal byte RephPosition { get; }

    internal Tag[] BasicFeatures { get; }

    internal bool HasInit { get; }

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
            _ => (0, 0),
        };
        return first != 0;
    }

    private static Tag[] Tags(params string[] tags) => System.Array.ConvertAll(tags, Tag.Parse);
}

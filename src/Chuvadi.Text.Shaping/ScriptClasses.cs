using System;
using Chuvadi.OpenType;

namespace Chuvadi.Text.Shaping;

/// <summary>
/// Scripts the shaper reports on (R-TS-0121, R-TS-0122): those that need a shaping engine it doesn't have, and those
/// written right to left. Both lists are taken from the pinned UCD 18.0.0 files; a test derives them again from those
/// files and compares.
/// </summary>
internal static class ScriptClasses
{
    // TRACE R-TS-0121
    // Scripts with a character whose Indic_Positional_Category puts part of it before the base (Left, Top_And_Left,
    // Top_And_Left_And_Right, Left_And_Right, Bottom_And_Left) or whose Indic_Syllabic_Category is Virama or
    // Invisible_Stacker, less the nine with the Indic engine. Visual-order scripts (Thai, Lao, Tai Viet) have neither.
    private static readonly uint[] NeedEngine = Tags(
        "Ahom", "Bali", "Bhks", "Brah", "Bugi", "Cakm", "Cham", "Diak", "Dogr", "Gong", "Gonm", "Gran", "Gukh",
        "Java", "Kawi", "Khar", "Khmr", "Khoj", "Kthi", "Lana", "Lepc", "Maka", "Marc", "Modi", "Mtei", "Mymr",
        "Nand", "Newa", "Saur", "Shrd", "Sidd", "Sind", "Sinh", "Soyo", "Sund", "Sylo", "Takr", "Tibt", "Tirh",
        "Tutg", "Zanb");

    // TRACE R-TS-0122
    // Scripts with a character whose Bidi_Class is R or AL.
    private static readonly uint[] RightToLeft = Tags(
        "Adlm", "Arab", "Armi", "Avst", "Chrs", "Cprt", "Elym", "Gara", "Hatr", "Hebr", "Hung", "Khar", "Lydi",
        "Mand", "Mani", "Mend", "Merc", "Mero", "Narb", "Nbat", "Nkoo", "Orkh", "Ougr", "Palm", "Phli", "Phlp",
        "Phnx", "Prti", "Rohg", "Samr", "Sarb", "Sidt", "Sogd", "Sogo", "Syrc", "Thaa", "Yezi");

    /// <summary>Whether the script needs a shaping engine (reordering, syllables, stacking) that the shaper lacks.</summary>
    internal static bool NeedsEngine(Script script) => Array.BinarySearch(NeedEngine, script.Iso15924.Value) >= 0;

    /// <summary>Whether the script is written right to left.</summary>
    internal static bool IsRightToLeft(Script script) => Array.BinarySearch(RightToLeft, script.Iso15924.Value) >= 0;

    private static uint[] Tags(params string[] codes)
    {
        uint[] values = new uint[codes.Length];
        for (int i = 0; i < codes.Length; i++)
        {
            values[i] = Tag.Parse(codes[i]).Value;
        }

        Array.Sort(values);
        return values;
    }
}

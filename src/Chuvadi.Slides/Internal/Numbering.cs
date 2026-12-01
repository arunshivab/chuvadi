using System;
using System.Text;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// The labels of automatic numbering (ECMA-376 ST_TextAutonumberScheme, §20.1.10.61; OpenDocument number formats map
/// onto the same schemes). The scheme name gives the number system and the punctuation: "Period" → "1.", "ParenR" →
/// "1)", "ParenBoth" → "(1)", "Plain" → "1", "Minus" → "1-". Number systems this library has no table for are written
/// in Arabic digits and recorded as a difference in FORMAT-NOTES.md.
/// </summary>
/// <summary>
/// Numbering of the paragraphs of one text body, shared by the PresentationML and PowerPoint 97-2003 readers: one
/// counter per level (0 to 8); a shallower paragraph restarts the deeper levels, and a paragraph at the same level
/// that is not numbered (or numbered in another scheme or from another start) restarts its level. Paragraphs without
/// text show no number and are not counted.
/// </summary>
internal sealed class AutoNumberCounter
{
    private readonly int[] _counters = new int[9];
    private readonly string?[] _schemes = new string?[9];
    private int _previousLevel = -1;

    /// <summary>The bullet with its label worked out (auto-numbered bullets only; others are returned unchanged).</summary>
    public TextBullet Next(TextBullet bullet, int level, bool hasText)
    {
        level = Math.Clamp(level, 0, 8);
        if (_previousLevel >= 0 && level < _previousLevel)
            for (int i = level + 1; i < 9; i++) { _counters[i] = 0; _schemes[i] = null; }
        if (bullet.Kind == BulletKind.AutoNumber && hasText)
        {
            string key = bullet.NumberScheme + "@" + bullet.StartAt.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _counters[level] = _schemes[level] == key ? _counters[level] + 1 : bullet.StartAt;
            _schemes[level] = key;
            bullet = bullet with { Text = Numbering.Label(bullet.NumberScheme ?? "arabicPeriod", _counters[level]) };
            _previousLevel = level;
        }
        else if (hasText)
        {
            _counters[level] = 0;
            _schemes[level] = null;
            _previousLevel = level;
        }
        return bullet;
    }
}

internal static class Numbering
{
    public static string Label(string scheme, int n)
    {
        if (n < 1) n = 1;
        string number;
        string s = scheme;
        if (s.StartsWith("alphaLc", StringComparison.Ordinal)) number = Alpha(n, 'a');
        else if (s.StartsWith("alphaUc", StringComparison.Ordinal)) number = Alpha(n, 'A');
        else if (s.StartsWith("romanLc", StringComparison.Ordinal)) number = Roman(n).ToLowerInvariant();
        else if (s.StartsWith("romanUc", StringComparison.Ordinal)) number = Roman(n);
        else if (s.StartsWith("arabicDb", StringComparison.Ordinal)) number = Digits(n, '０');
        else if (s.StartsWith("circleNum", StringComparison.Ordinal)) number = Circled(n, s);
        else if (s.StartsWith("ea1Chs", StringComparison.Ordinal) || s.StartsWith("ea1Cht", StringComparison.Ordinal)
            || s.StartsWith("ea1Jpn", StringComparison.Ordinal)) number = Cjk(n);
        else if (s.StartsWith("thaiNum", StringComparison.Ordinal)) number = Digits(n, '๐');
        else if (s.StartsWith("thaiAlpha", StringComparison.Ordinal)) number = Letters(n, ThaiLetters);
        else if (s.StartsWith("hindiNum", StringComparison.Ordinal)) number = Digits(n, '०');
        else if (s.StartsWith("hindiAlpha", StringComparison.Ordinal)) number = Letters(n, HindiLetters);
        else if (s.StartsWith("arabic1", StringComparison.Ordinal)) number = Letters(n, ArabicAlphabet);
        else if (s.StartsWith("arabic2", StringComparison.Ordinal)) number = Letters(n, ArabicAbjad);
        else if (s.StartsWith("hebrew2", StringComparison.Ordinal)) number = Letters(n, HebrewLetters);
        else number = n.ToString(System.Globalization.CultureInfo.InvariantCulture);

        if (s.EndsWith("ParenBoth", StringComparison.Ordinal)) return "(" + number + ")";
        if (s.EndsWith("ParenR", StringComparison.Ordinal)) return number + ")";
        if (s.EndsWith("Period", StringComparison.Ordinal)) return number + (s.StartsWith("arabicDb", StringComparison.Ordinal) ? "．" : ".");
        if (s.EndsWith("Minus", StringComparison.Ordinal)) return number + "-";
        return number;
    }

    /// <summary>a, b, … z, aa, bb, … (the letter repeated, as PowerPoint numbers past z).</summary>
    private static string Alpha(int n, char a)
    {
        int idx = (n - 1) % 26;
        int reps = (n - 1) / 26 + 1;
        return new string((char)(a + idx), Math.Min(reps, 1000));
    }

    public static string Roman(int n)
    {
        if (n > 3999) return n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        (int, string)[] map = { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") };
        var sb = new StringBuilder();
        foreach ((int v, string t) in map)
            while (n >= v) { sb.Append(t); n -= v; }
        return sb.ToString();
    }

    private static string Digits(int n, char zero)
    {
        string d = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var sb = new StringBuilder(d.Length);
        foreach (char c in d) sb.Append((char)(zero + (c - '0')));
        return sb.ToString();
    }

    private static string Circled(int n, string scheme)
    {
        if (scheme.Contains("WdBlack", StringComparison.Ordinal))
        {
            if (n <= 10) return ((char)(0x2776 + n - 1)).ToString();
            if (n <= 20) return ((char)(0x24EB + n - 11)).ToString();
        }
        else if (n <= 20)
        {
            return ((char)(0x2460 + n - 1)).ToString();
        }
        return n.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private const string CjkDigits = "〇一二三四五六七八九";

    private static string Cjk(int n)
    {
        if (n >= 100) return n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (n < 10) return CjkDigits[n].ToString();
        int tens = n / 10, ones = n % 10;
        return (tens > 1 ? CjkDigits[tens].ToString() : "") + "十" + (ones > 0 ? CjkDigits[ones].ToString() : "");
    }

    private static string Letters(int n, string letters)
    {
        int idx = (n - 1) % letters.Length;
        int reps = (n - 1) / letters.Length + 1;
        return new string(letters[idx], Math.Min(reps, 1000));
    }

    private const string ThaiLetters = "กขคงจฉชซฌญฎฏฐฑฒณดตถทธนบปผฝพฟภมยรลวศษสหฬอฮ";
    private const string HindiLetters = "कखगघङचछजझञटठडढणतथदधनपफबभमयरलवशषसह";
    private const string ArabicAlphabet = "ابتثجحخدذرزسشصضطظعغفقكلمنهوي";
    private const string ArabicAbjad = "ابجدهوزحطيكلمنسعفصقرشتثخذضظغ";
    private const string HebrewLetters = "אבגדהוזחטיכלמנסעפצקרשת";
}

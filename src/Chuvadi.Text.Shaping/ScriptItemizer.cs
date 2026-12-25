using System;
using System.Collections.Generic;
using Chuvadi.Text.Shaping.Unicode;

namespace Chuvadi.Text.Shaping;

/// <summary>A run of text in one script, as <see cref="ScriptItemizer"/> splits it.</summary>
/// <param name="Start">The UTF-16 index where the run starts.</param>
/// <param name="Length">The run's length in UTF-16 units (at least 1).</param>
/// <param name="Script">The run's script, ready to pass to <see cref="ShapeOptions.Script"/>.</param>
public readonly record struct ScriptRun(int Start, int Length, Script Script);

/// <summary>
/// Splits mixed-script text into runs of one script each (UAX #24, section 5), so each run can be shaped with its own
/// script. <see cref="TextShaper"/> shapes one script per call; use this first for text that may mix scripts.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Combining marks and Inherited characters (the joiners among them) take their base's script.</item>
/// <item>Common characters (spaces, digits, punctuation) take the script of the run they are in; Common characters at
/// the start take the first script after them.</item>
/// <item>A character whose Script_Extensions holds the current run's script stays in that run, for example the danda
/// U+0964 after Bengali.</item>
/// <item>Paired brackets take the script of the text around them, the opening and closing bracket alike (Bidi_Paired_Bracket,
/// up to 63 levels deep).</item>
/// <item>Text with no character of a specific script (all digits and punctuation, say) is one Latin run, the script
/// <see cref="Script.Detect"/> gives the same text.</item>
/// </list>
/// Unicode 18.0.0 data. Unpaired surrogates count as Common.
/// </remarks>
public static class ScriptItemizer
{
    private const int MaxBracketDepth = 63;

    private static readonly int CommonIndex = Array.IndexOf(UnicodeData.ScriptCodes, "Zyyy");
    private static readonly int InheritedIndex = Array.IndexOf(UnicodeData.ScriptCodes, "Zinh");
    private static readonly Script[] Scripts = Array.ConvertAll(UnicodeData.ScriptCodes, Script.Parse);

    /// <summary>Splits a text into script runs.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The runs in text order, covering the whole text; empty for empty text.</returns>
    public static ScriptRun[] Split(ReadOnlySpan<char> text)
    {
        List<ScriptRun> runs = new List<ScriptRun>();
        Split(text, runs);
        return runs.ToArray();
    }

    // TRACE R-TS-0101
    /// <summary>Splits a text into script runs, reusing a list.</summary>
    /// <param name="text">The text.</param>
    /// <param name="output">The list to fill. It is cleared first.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is null.</exception>
    public static void Split(ReadOnlySpan<char> text, List<ScriptRun> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.Clear();
        if (text.IsEmpty)
        {
            return;
        }

        Span<int> closers = stackalloc int[MaxBracketDepth];
        Span<int> openScripts = stackalloc int[MaxBracketDepth];
        int depth = 0;
        int runStart = 0;
        int current = -1;
        int i = 0;
        while (i < text.Length)
        {
            int at = i;
            int cp = NextCodePoint(text, ref i);
            int sc = UnicodeData.GetScriptIndex(cp);
            bool common = sc == CommonIndex || sc == 0;
            if (sc == InheritedIndex || UnicodeData.IsMark(cp))
            {
                // A mark goes with its base; a mark of a specific script names the script of a Common start.
                if (current < 0 && !common && sc != InheritedIndex)
                {
                    current = Resolve(sc, openScripts[..depth]);
                }

                continue;
            }

            if (common)
            {
                if (UnicodeData.TryGetBracket(cp, out int pair, out bool open))
                {
                    cp = Canonical(cp);
                    if (open)
                    {
                        if (depth < MaxBracketDepth)
                        {
                            closers[depth] = Canonical(pair);
                            openScripts[depth] = current;
                            depth++;
                        }
                    }
                    else
                    {
                        int k = depth - 1;
                        while (k >= 0 && closers[k] != cp)
                        {
                            k--;
                        }

                        if (k >= 0)
                        {
                            int script = openScripts[k];
                            depth = k;
                            if (script >= 0 && current >= 0 && script != current)
                            {
                                output.Add(new ScriptRun(runStart, at - runStart, Scripts[current]));
                                runStart = at;
                                current = script;
                            }
                        }
                    }
                }

                continue;
            }

            if (current < 0)
            {
                current = Resolve(sc, openScripts[..depth]);
                continue;
            }

            if (sc != current && !UnicodeData.ScriptExtensionsContain(cp, current))
            {
                output.Add(new ScriptRun(runStart, at - runStart, Scripts[current]));
                runStart = at;
                current = sc;
            }
        }

        output.Add(new ScriptRun(runStart, text.Length - runStart, current < 0 ? Script.Latin : Scripts[current]));
    }

    // The first specific script also becomes the script of the brackets opened before it.
    private static int Resolve(int script, Span<int> openScripts)
    {
        for (int k = 0; k < openScripts.Length; k++)
        {
            if (openScripts[k] < 0)
            {
                openScripts[k] = script;
            }
        }

        return script;
    }

    // U+2329 and U+232A are canonically equivalent to U+3008 and U+3009 (UAX #9 BD16 compares them as equal).
    private static int Canonical(int cp) => cp switch
    {
        0x2329 => 0x3008,
        0x232A => 0x3009,
        _ => cp,
    };

    private static int NextCodePoint(ReadOnlySpan<char> text, ref int i)
    {
        char c = text[i++];
        if (char.IsHighSurrogate(c))
        {
            if (i < text.Length && char.IsLowSurrogate(text[i]))
            {
                return char.ConvertToUtf32(c, text[i++]);
            }

            return 0xFFFD;
        }

        return char.IsLowSurrogate(c) ? 0xFFFD : c;
    }
}

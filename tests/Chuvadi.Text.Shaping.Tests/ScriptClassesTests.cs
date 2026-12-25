using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chuvadi.TestSupport;
using Chuvadi.Text.Shaping.Unicode;
using Xunit;

namespace Chuvadi.Text.Shaping.Tests;

/// <summary>
/// The script lists behind ScriptNotShaped and DirectionNotSupported (R-TS-0121, R-TS-0122), derived again here from
/// the pinned UCD files by a separate parser and compared with the shipped lists for every script.
/// </summary>
public class ScriptClassesTests
{
    private static readonly string Ucd = Path.Combine(TraceLogCheck.FindRepositoryRoot(), "tools", "ucd", UnicodeData.Version);

    private static IEnumerable<(int Lo, int Hi, string Value)> Ranges(string file)
    {
        foreach (string raw in File.ReadLines(Path.Combine(Ucd, file)))
        {
            string line = raw.Split('#')[0].Trim();
            if (line.Length == 0)
            {
                continue;
            }

            string[] f = line.Split(';');
            string[] r = f[0].Trim().Split("..");
            int lo = Convert.ToInt32(r[0], 16);
            yield return (lo, r.Length > 1 ? Convert.ToInt32(r[1], 16) : lo, f[1].Trim());
        }
    }

    [Fact]
    public void TheListsMatchTheUcd()
    {
        Dictionary<int, string> script = new Dictionary<int, string>();
        foreach ((int lo, int hi, string v) in Ranges("Scripts.txt"))
        {
            for (int c = lo; c <= hi; c++)
            {
                script[c] = v;
            }
        }

        Dictionary<string, string> code = new Dictionary<string, string>();
        foreach (string raw in File.ReadLines(Path.Combine(Ucd, "PropertyValueAliases.txt")))
        {
            string[] f = raw.Split('#')[0].Split(';').Select(x => x.Trim()).ToArray();
            if (f.Length >= 3 && f[0] == "sc")
            {
                code[f[2]] = f[1];
            }
        }

        string[] before = { "Left", "Top_And_Left", "Top_And_Left_And_Right", "Left_And_Right", "Bottom_And_Left" };
        HashSet<string> needs = new HashSet<string>();
        foreach ((int lo, int hi, string v) in Ranges("IndicPositionalCategory.txt").Where(x => before.Contains(x.Value)))
        {
            for (int c = lo; c <= hi; c++)
            {
                needs.Add(script.GetValueOrDefault(c, "Unknown"));
            }
        }

        foreach ((int lo, int hi, string v) in Ranges("IndicSyllabicCategory.txt").Where(x => x.Value is "Virama" or "Invisible_Stacker"))
        {
            for (int c = lo; c <= hi; c++)
            {
                needs.Add(script.GetValueOrDefault(c, "Unknown"));
            }
        }

        HashSet<string> rtl = new HashSet<string>();
        foreach (string raw in File.ReadLines(Path.Combine(Ucd, "UnicodeData.txt")))
        {
            string[] f = raw.Split(';');
            if (f[4] is "R" or "AL")
            {
                rtl.Add(script.GetValueOrDefault(Convert.ToInt32(f[0], 16), "Unknown"));
            }
        }

        string[] engines = { "Devanagari", "Bengali", "Gurmukhi", "Gujarati", "Oriya", "Tamil", "Telugu", "Kannada", "Malayalam" };
        string[] none = { "Common", "Inherited", "Unknown" };
        foreach ((string name, string iso) in code)
        {
            Script s = Script.Parse(iso);
            bool expectNeeds = needs.Contains(name) && !engines.Contains(name) && !none.Contains(name);
            bool expectRtl = rtl.Contains(name) && !none.Contains(name);
            Assert.True(expectNeeds == ScriptClasses.NeedsEngine(s), $"{iso} ({name}): needs an engine should be {expectNeeds}");
            Assert.True(expectRtl == ScriptClasses.IsRightToLeft(s), $"{iso} ({name}): right to left should be {expectRtl}");
        }

        // Spot checks against the Unicode Standard's script chapters.
        Assert.True(ScriptClasses.NeedsEngine(Script.Parse("Sinh")));
        Assert.False(ScriptClasses.NeedsEngine(Script.Parse("Thai")));
        Assert.False(ScriptClasses.NeedsEngine(Script.Devanagari));
        Assert.True(ScriptClasses.IsRightToLeft(Script.Parse("Arab")));
        Assert.False(ScriptClasses.IsRightToLeft(Script.Latin));
    }
}

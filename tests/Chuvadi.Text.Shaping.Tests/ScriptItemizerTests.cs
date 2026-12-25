using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Chuvadi.Text.Shaping.Tests;

// TRACE R-TS-0101
public class ScriptItemizerTests
{
    private static (int, int, string)[] Runs(string text) =>
        ScriptItemizer.Split(text).Select(r => (r.Start, r.Length, r.Script.ToString())).ToArray();

    [Fact]
    public void SplitsAtAScriptChangeAndASpaceStaysWithTheTextBefore()
    {
        Assert.Equal(new[] { (0, 6, "Latn"), (6, 6, "Deva") }, Runs("Hello नमस्ते"));
    }

    [Fact]
    public void BracketsTakeTheScriptOfTheTextAroundThem()
    {
        // "a (γ) b": the closing parenthesis goes back to Latin, like the opening one.
        Assert.Equal(new[] { (0, 3, "Latn"), (3, 1, "Grek"), (4, 3, "Latn") }, Runs("a (γ) b"));
        // U+2329 and U+3009 pair, as their canonical equivalents do.
        Assert.Equal(new[] { (0, 3, "Latn"), (3, 1, "Grek"), (4, 3, "Latn") }, Runs("a 〈γ〉 b"));
    }

    [Fact]
    public void ABracketOpenedBeforeAnyLetterTakesTheFirstScript()
    {
        Assert.Equal(new[] { (0, 9, "Deva"), (9, 3, "Latn") }, Runs("(नमस्ते) abc"));
    }

    [Fact]
    public void AnUnmatchedClosingBracketIsCommon()
    {
        Assert.Equal(new[] { (0, 2, "Grek") }, Runs("γ)"));
    }

    [Fact]
    public void LeadingCommonTakesTheFirstScriptAndAllCommonIsLatin()
    {
        Assert.Equal(new[] { (0, 4, "Beng") }, Runs("12 ক"));
        Assert.Equal(new[] { (0, 7, "Latn") }, Runs("12, 34!"));
        Assert.Equal(Script.Latin, ScriptItemizer.Split("12, 34!")[0].Script);
    }

    [Fact]
    public void MarksAndJoinersGoWithTheirBase()
    {
        Assert.Equal(new[] { (0, 2, "Latn") }, Runs("Aि"));
        Assert.Equal(new[] { (0, 3, "Deva") }, Runs("क‍ख"));
        // A mark of a specific script at the start names the script.
        Assert.Equal(new[] { (0, 2, "Deva") }, Runs("िक"));
        // An Inherited mark at the start waits for the first letter.
        Assert.Equal(new[] { (0, 2, "Latn") }, Runs("́a"));
    }

    [Fact]
    public void ScriptExtensionsKeepACharacterInTheCurrentRun()
    {
        // U+0660 is Arabic, with Thaana in its Script_Extensions: after Thaana it stays Thaana.
        Assert.Equal(new[] { (0, 2, "Thaa") }, Runs("ހ٠"));
        // After Latin it starts an Arabic run.
        Assert.Equal(new[] { (0, 1, "Latn"), (1, 1, "Arab") }, Runs("a٠"));
        // The danda (Common, Bengali in its extensions) stays with Bengali.
        Assert.Equal(new[] { (0, 2, "Beng") }, Runs("ক।"));
    }

    [Fact]
    public void EmptyTextHasNoRunsAndTheListIsReused()
    {
        Assert.Empty(ScriptItemizer.Split(string.Empty));
        List<ScriptRun> runs = new List<ScriptRun> { new ScriptRun(9, 9, Script.Tamil) };
        ScriptItemizer.Split("ab", runs);
        Assert.Equal(new[] { new ScriptRun(0, 2, Script.Latin) }, runs);
        Assert.Throws<ArgumentNullException>(() => ScriptItemizer.Split("ab", null!));
    }

    [Fact]
    public void SurrogatePairsAndUnpairedSurrogates()
    {
        // U+10300 OLD ITALIC LETTER A is one script run of two UTF-16 units; an unpaired surrogate is Common.
        Assert.Equal(new[] { (0, 1, "Latn"), (1, 3, "Ital") }, Runs("a\U00010300\uD800"));
    }

    [Fact]
    public void RunsCoverTheTextWithoutGaps()
    {
        string text = "Tamil தமிழ் (മലയാളം) 2026 తెలుగు.";
        ScriptRun[] runs = ScriptItemizer.Split(text);
        Assert.Equal(0, runs[0].Start);
        for (int i = 1; i < runs.Length; i++)
        {
            Assert.Equal(runs[i - 1].Start + runs[i - 1].Length, runs[i].Start);
            Assert.NotEqual(runs[i - 1].Script, runs[i].Script);
        }

        Assert.Equal(text.Length, runs[^1].Start + runs[^1].Length);
        Assert.Equal(new[] { "Latn", "Taml", "Mlym", "Taml", "Telu" }, runs.Select(r => r.Script.ToString()));
    }
}

// Every script goes through an engine: the nine Indic scripts through Engine/Indic, the rest through Engine/DefaultShaper
// (normalisation, GSUB, GPOS). Script.Detect splits mixed text into script runs (R-TS-0131). Scripts that need an engine
// Chuvadi lacks, right-to-left scripts and damaged tables are reported, not refused (R-TS-0120 to R-TS-0123).

using System;
using System.Collections.Generic;
using System.Globalization;
using Chuvadi.OpenType;
using Chuvadi.OpenType.Layout;

namespace Chuvadi.Text.Shaping;

/// <summary>Shapes runs of text with an OpenType font.</summary>
public static class TextShaper
{
    /// <summary>Shapes a run of text into a reusable buffer.</summary>
    /// <param name="font">The font.</param>
    /// <param name="text">The whole paragraph (or line). Characters outside the run are context only.</param>
    /// <param name="start">The UTF-16 index where the run starts.</param>
    /// <param name="length">The run's length in UTF-16 units.</param>
    /// <param name="options">Script, language, direction and features; <see cref="ShapeOptions.Default"/> when null.</param>
    /// <param name="output">The buffer to fill. Its previous content is discarded.</param>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The run is not inside <paramref name="text"/>.</exception>
    /// <exception cref="NotSupportedException">The direction is right to left (not supported yet).</exception>
    public static void Shape(ShapingFont font, ReadOnlySpan<char> text, int start, int length, ShapeOptions? options, GlyphBuffer output)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(output);
        if (start < 0 || length < 0 || start > text.Length - length)
        {
            throw new ArgumentOutOfRangeException(nameof(start), "The run must lie inside the text.");
        }

        options ??= ShapeOptions.Default;
        if (options.Direction == TextDirection.RightToLeft)
        {
            throw new NotSupportedException("Right-to-left shaping is not supported yet.");
        }

        OpenTypeFont f = font.Font;
        output.Reset(f.UnitsPerEm, start, length);
        if (font.DamageMessage is string damage)
        {
            // TRACE R-TS-0123
            output.AddDiagnostic(ShapingDiagnosticKind.FontTableDamaged, damage);
        }

        if (options.Script != Script.Detect)
        {
            ShapeRun(font, text, start, length, options, output);
            return;
        }

        // TRACE R-TS-0061
        // TRACE R-TS-0124
        // TRACE R-TS-0131
        // Script.Detect splits the run into script runs (ScriptItemizer, UAX #24) and shapes each with its own script
        // and engine, into the one buffer (D-520). Text with no letter of a specific script is one Latin run.
        List<ScriptRun> runs = _runs ??= new List<ScriptRun>(4);
        ScriptItemizer.Split(text.Slice(start, length), runs);
        if (runs.Count == 0)
        {
            ShapeRun(font, text, start, length, options.WithDetectedScript(Script.Latin), output);
            return;
        }

        for (int r = 0; r < runs.Count; r++)
        {
            ScriptRun run = runs[r];
            ShapeRun(font, text, start + run.Start, run.Length, options.WithDetectedScript(run.Script), output);
        }
    }

    [ThreadStatic]
    private static List<ScriptRun>? _runs;

    private static void ShapeRun(ShapingFont font, ReadOnlySpan<char> text, int start, int length, ShapeOptions options, GlyphBuffer output)
    {
        CheckScript(font.Font, options.Script, output);
        CheckEngine(options, output);
        // TRACE R-TS-0043
        // TRACE R-TS-0035
        // TRACE R-TS-0011
        // TRACE R-TS-0120
        // The phase-0 path (R-TS-0011, R-TS-0035) is gone: every Indic script now has the Indic engine.
        if (Engine.Indic.IndicScript.For(options.Script) is not null)
        {
            Engine.Indic.IndicShaper.Shape(font, text, start, length, options, output);
            return;
        }

        Engine.DefaultShaper.Shape(font, text, start, length, options, output);
    }

    /// <summary>Shapes a whole text into a reusable buffer.</summary>
    /// <param name="font">The font.</param>
    /// <param name="text">The text.</param>
    /// <param name="options">Script, language, direction and features; <see cref="ShapeOptions.Default"/> when null.</param>
    /// <param name="output">The buffer to fill.</param>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="NotSupportedException">The direction is right to left (not supported yet).</exception>
    public static void Shape(ShapingFont font, ReadOnlySpan<char> text, ShapeOptions? options, GlyphBuffer output) =>
        Shape(font, text, 0, text.Length, options, output);

    /// <summary>Shapes a whole text and returns a new immutable run.</summary>
    /// <param name="font">The font.</param>
    /// <param name="text">The text.</param>
    /// <param name="options">Script, language, direction and features; <see cref="ShapeOptions.Default"/> when null.</param>
    /// <returns>The shaped run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> or <paramref name="text"/> is null.</exception>
    /// <exception cref="NotSupportedException">The direction is right to left (not supported yet).</exception>
    public static ShapedRun Shape(ShapingFont font, string text, ShapeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        GlyphBuffer buffer = new GlyphBuffer(text.Length);
        Shape(font, text.AsSpan(), 0, text.Length, options, buffer);
        return buffer.ToShapedRun();
    }

    // TRACE R-TS-0015
    private static void CheckScript(OpenTypeFont font, Script script, GlyphBuffer output)
    {
        ReadOnlySpan<Tag> tags = Layout.ScriptTags.For(script);
        LayoutTable? gsub = font.Gsub;
        LayoutTable? gpos = font.Gpos;
        if (tags.IsEmpty || (gsub is null && gpos is null))
        {
            return;
        }

        foreach (Tag tag in tags)
        {
            if ((gsub is not null && gsub.Scripts.TryFind(tag, out _)) || (gpos is not null && gpos.Scripts.TryFind(tag, out _)))
            {
                return;
            }
        }

        output.AddDiagnostic(ShapingDiagnosticKind.ScriptNotInFont, $"The font has no layout data for the script {script}; its default script system was used.");
    }

    // TRACE R-TS-0014
    // TRACE R-TS-0121
    // TRACE R-TS-0122
    // Each kind once per call (R-TS-0014).
    private static void CheckEngine(ShapeOptions options, GlyphBuffer output)
    {
        Script script = options.Script;
        if (ScriptClasses.NeedsEngine(script))
        {
            output.AddDiagnostic(ShapingDiagnosticKind.ScriptNotShaped, "The script " + script.ToString() + " needs a shaping engine this version doesn't have; it was shaped as a simple script, so signs written before a consonant stay after it.");
        }

        if (options.Direction == TextDirection.LeftToRight && ScriptClasses.IsRightToLeft(script))
        {
            output.AddDiagnostic(ShapingDiagnosticKind.DirectionNotSupported, "The script " + script.ToString() + " is written right to left, but the run was shaped left to right, in logical order and without joining.");
        }
    }

    // TRACE R-TS-0012
    private static int NextCodePoint(ReadOnlySpan<char> text, ref int i, int end)
    {
        char c = text[i++];
        if (char.IsHighSurrogate(c))
        {
            if (i < end && char.IsLowSurrogate(text[i]))
            {
                return char.ConvertToUtf32(c, text[i++]);
            }

            return 0xFFFD;
        }

        return char.IsLowSurrogate(c) ? 0xFFFD : c;
    }
}

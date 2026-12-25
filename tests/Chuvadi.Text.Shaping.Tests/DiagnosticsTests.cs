using System;
using System.Linq;
using Chuvadi.OpenType;
using Chuvadi.OpenType.Tests;
using Xunit;

namespace Chuvadi.Text.Shaping.Tests;

/// <summary>Typed diagnostics on the shaping result (D-246, R-TS-0014, R-TS-0015).</summary>
public class DiagnosticsTests
{
    private static readonly ShapeOptions Latin = new ShapeOptions { Script = Script.Latin, Language = Language.Default };

    private static byte[] Cmap() => FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12, (0x41, 0x43, 1))));

    /// <summary>A GSUB whose script list holds the given script tags (no features or lookups).</summary>
    private static byte[] Gsub(params string[] scripts)
    {
        Node list = L.N().U16(scripts.Length);
        foreach (string s in scripts)
        {
            list.TagField(s).O16(L.N().O16(L.LangSys(0xFFFF)).U16(0));
        }

        return L.LayoutTable(list, L.N().U16(0), L.N().U16(0)).Build();
    }

    private static ShapingFont Font(byte[]? gsub = null)
    {
        FontBuilder b = FontBuilder.Basic(5).Table("cmap", Cmap());
        if (gsub is not null)
        {
            b.Table("GSUB", gsub);
        }

        return ShapingFont.Get(OpenTypeFont.Load(b.Build()));
    }

    [Fact]
    public void NoneWhenEverythingIsFine()
    {
        ShapedRun run = TextShaper.Shape(Font(Gsub("latn")), "ABC", Latin);
        Assert.Empty(run.Diagnostics);
        GlyphBuffer buffer = new GlyphBuffer();
        TextShaper.Shape(Font(), "AB", Latin, buffer);
        Assert.Same(Array.Empty<ShapingDiagnostic>(), buffer.Diagnostics);
    }

    [Fact]
    public void MissingGlyphIsReportedOncePerCall()
    {
        ShapedRun run = TextShaper.Shape(Font(), "AxBy", Latin);
        ShapingDiagnostic d = Assert.Single(run.Diagnostics);
        Assert.Equal(ShapingDiagnosticKind.MissingGlyph, d.Kind);
        Assert.Equal("U+0078 at index 1 has no glyph in the font; glyph 0 (.notdef) was used.", d.Message);
        Assert.Equal(0, run[1].GlyphId);
    }

    [Fact]
    public void ScriptNotInFont()
    {
        ShapeOptions tamil = new ShapeOptions { Script = Script.Tamil, Language = Language.Default };
        ShapingDiagnostic d = Assert.Single(TextShaper.Shape(Font(Gsub("latn")), "AB", tamil).Diagnostics);
        Assert.Equal(ShapingDiagnosticKind.ScriptNotInFont, d.Kind);

        // Found under either the version 2 tag or the original one.
        Assert.Empty(TextShaper.Shape(Font(Gsub("taml")), "AB", tamil).Diagnostics);
        Assert.Empty(TextShaper.Shape(Font(Gsub("DFLT", "tml2")), "AB", tamil).Diagnostics);

        // Not reported without layout tables, nor for Common; other scripts use the lower-case ISO code.
        Assert.Empty(TextShaper.Shape(Font(), "AB", tamil).Diagnostics);
        Assert.Empty(TextShaper.Shape(Font(Gsub("latn")), "AB", new ShapeOptions { Script = Script.Common, Language = Language.Default }).Diagnostics);
        ShapeOptions cyrillic = new ShapeOptions { Script = Script.Parse("Cyrl"), Language = Language.Default };
        Assert.Empty(TextShaper.Shape(Font(Gsub("cyrl")), "AB", cyrillic).Diagnostics);
        Assert.Single(TextShaper.Shape(Font(Gsub("latn")), "AB", cyrillic).Diagnostics);
    }

    [Fact]
    public void BothKindsInOrderAndBufferReuseClearsThem()
    {
        ShapeOptions tamil = new ShapeOptions { Script = Script.Tamil, Language = Language.Default };
        GlyphBuffer buffer = new GlyphBuffer();
        TextShaper.Shape(Font(Gsub("latn")), "xA", tamil, buffer);
        Assert.Equal(new[] { ShapingDiagnosticKind.ScriptNotInFont, ShapingDiagnosticKind.MissingGlyph }, new[] { buffer.Diagnostics[0].Kind, buffer.Diagnostics[1].Kind });
        TextShaper.Shape(Font(Gsub("latn")), "AB", Latin, buffer);
        Assert.Empty(buffer.Diagnostics);
    }

    [AllocationFact]
    public void ShapingWithoutDiagnosticsDoesNotAllocateForThem()
    {
        ShapingFont font = Font(Gsub("latn"));
        ShapeOptions cyrillic = new ShapeOptions { Script = Script.Parse("Cyrl"), Language = Language.Default };
        GlyphBuffer buffer = new GlyphBuffer();
        TextShaper.Shape(Font(Gsub("cyrl")), "AB", cyrillic, buffer);

        // Warm up well past tiered compilation, then measure three windows and take the smallest. A real per-call
        // allocation shows in every window; a one-off runtime allocation (a type initialiser reached first by
        // re-compiled code, whose timing depends on machine load) shows in one window at most.
        for (int i = 0; i < 2000; i++)
        {
            TextShaper.Shape(font, "ABCABC", Latin, buffer);
        }

        long smallest = long.MaxValue;
        for (int window = 0; window < 3 && smallest != 0; window++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                TextShaper.Shape(font, "ABCABC", Latin, buffer);
            }

            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, smallest);
    }

    // ---- D-514 stage 7 audit: what the shaper reports instead of shaping silently wrong ----

    private static ShapingFont Mapped(byte[]? gsub = null)
    {
        byte[] cmap = FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12,
            (0x20, 0x20, 1), (0x31, 0x31, 1), (0x41, 0x41, 2), (0x05D0, 0x05D1, 2), (0x0628, 0x0628, 3),
            (0x0915, 0x0915, 3), (0x093F, 0x093F, 4), (0x0964, 0x0964, 1), (0x0D9A, 0x0D9A, 3), (0x0DD9, 0x0DD9, 4),
            (0x0E01, 0x0E01, 3), (0x0E40, 0x0E40, 4), (0x1780, 0x1780, 3))));
        FontBuilder b = FontBuilder.Basic(5).Table("cmap", cmap);
        if (gsub is not null)
        {
            b.Table("GSUB", gsub);
        }

        return ShapingFont.Get(OpenTypeFont.Load(b.Build()));
    }

    private static ShapingDiagnosticKind[] Kinds(ShapingFont font, string text, ShapeOptions? options = null)
    {
        ShapedRun run = TextShaper.Shape(font, text, options);
        ShapingDiagnosticKind[] kinds = new ShapingDiagnosticKind[run.Diagnostics.Count];
        for (int i = 0; i < kinds.Length; i++)
        {
            kinds[i] = run.Diagnostics[i].Kind;
        }

        return kinds;
    }

    [Fact]
    public void AScriptWithNoEngineIsReported()
    {
        // TRACE R-TS-0121
        Assert.Contains(ShapingDiagnosticKind.ScriptNotShaped, Kinds(Mapped(), "\u0D9A\u0DD9"));
        Assert.Contains(ShapingDiagnosticKind.ScriptNotShaped, Kinds(Mapped(), "\u1780"));
        Assert.Contains(ShapingDiagnosticKind.ScriptNotShaped, Kinds(Mapped(), "A", new ShapeOptions { Script = Script.Parse("Mymr") }));

        // Scripts with an engine, simple scripts and visual-order Thai are not reported.
        Assert.DoesNotContain(ShapingDiagnosticKind.ScriptNotShaped, Kinds(Mapped(), "\u0915\u093F"));
        Assert.DoesNotContain(ShapingDiagnosticKind.ScriptNotShaped, Kinds(Mapped(), "\u0E40\u0E01"));
        Assert.DoesNotContain(ShapingDiagnosticKind.ScriptNotShaped, Kinds(Mapped(), "A"));
        Assert.DoesNotContain(ShapingDiagnosticKind.ScriptNotShaped, Kinds(Mapped(), "A", new ShapeOptions { Script = Script.Tamil }));
    }

    [Fact]
    public void ARightToLeftScriptShapedLeftToRightIsReported()
    {
        // TRACE R-TS-0122
        Assert.Contains(ShapingDiagnosticKind.DirectionNotSupported, Kinds(Mapped(), "\u05D0\u05D1"));
        Assert.Contains(ShapingDiagnosticKind.DirectionNotSupported, Kinds(Mapped(), "\u0628"));
        Assert.Contains(ShapingDiagnosticKind.DirectionNotSupported, Kinds(Mapped(), "A", new ShapeOptions { Script = Script.Parse("Hebr") }));
        Assert.DoesNotContain(ShapingDiagnosticKind.DirectionNotSupported, Kinds(Mapped(), "A"));
        Assert.Throws<NotSupportedException>(() => TextShaper.Shape(Mapped(), "\u05D0", new ShapeOptions { Direction = TextDirection.RightToLeft }));
    }

    [Fact]
    public void DetectSplitsAMixedRunAndShapesEachPartWithItsScript()
    {
        // TRACE R-TS-0131
        // D-520: "A " + Ka + i under Script.Detect shapes the Devanagari as Devanagari (the i goes before Ka), exactly as
        // the Devanagari alone, with the clusters of the whole text; an explicit Latin keeps the old, unsplit shaping.
        ShapedRun alone = TextShaper.Shape(Mapped(), "\u0915\u093F");
        ShapedRun mixed = TextShaper.Shape(Mapped(), "A \u0915\u093F");
        Assert.Equal(new[] { 4, 3 }, alone.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 2, 1, 4, 3 }, mixed.Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 0, 1, 2, 2 }, mixed.Select(g => g.Cluster).ToArray());
        Assert.Equal(new[] { 2, 1, 3, 4 }, TextShaper.Shape(Mapped(), "A \u0915\u093F", new ShapeOptions { Script = Script.Latin }).Select(g => g.GlyphId).ToArray());

        // The other way round, and a danda (Script_Extensions lists Devanagari) staying with it.
        Assert.Equal(new[] { 4, 3, 1, 2 }, TextShaper.Shape(Mapped(), "\u0915\u093F A").Select(g => g.GlyphId).ToArray());
        Assert.Equal(new[] { 4, 3, 1 }, TextShaper.Shape(Mapped(), "\u0915\u093F\u0964").Select(g => g.GlyphId).ToArray());

        // Each part reports for its own script: the Hebrew part is reported, the Latin part isn't refused.
        Assert.Contains(ShapingDiagnosticKind.DirectionNotSupported, Kinds(Mapped(), "A \u05D0"));
    }

    [Fact]
    public void ADamagedLayoutTableIsReported()
    {
        // TRACE R-TS-0123
        // A GSUB of just its 10-byte header, whose lists point past its end.
        byte[] cut = { 0, 1, 0, 0, 0, 10, 0, 12, 0, 14 };
        ShapingFont damaged = Mapped(cut);
        Assert.Contains(ShapingDiagnosticKind.FontTableDamaged, Kinds(damaged, "A"));
        ShapedRun run = TextShaper.Shape(damaged, "A");
        Assert.Contains("'GSUB'", run.Diagnostics[0].Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ShapingDiagnosticKind.FontTableDamaged, Kinds(Mapped(Gsub("latn")), "A"));
    }
}

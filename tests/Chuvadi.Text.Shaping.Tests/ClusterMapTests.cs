using System;
using System.Linq;
using Chuvadi.OpenType;
using Chuvadi.OpenType.Tests;
using Xunit;

namespace Chuvadi.Text.Shaping.Tests;

// TRACE R-TS-0100
public class ClusterMapTests
{
    private static readonly ShapingFont Font = ShapingFont.Get(OpenTypeFont.Load(
        FontBuilder.Basic(6, unitsPerEm: 2048, advances: new[] { 0, 100, 200, 300, 400, 500 })
            .Table("cmap", FontBuilder.Cmap((3, 10, FontBuilder.CmapFormat12Or13(12, (0x41, 0x43, 1), (0xFFFD, 0xFFFD, 4), (0x1F600, 0x1F600, 5)))))
            .Build()));

    private static ShapedRun Run(int textStart, int textLength, params int[] clusters) =>
        new ShapedRun(clusters.Select(c => new PositionedGlyph(1, c, 0, 0, 0)).ToArray(), 1000, Array.Empty<ShapingDiagnostic>(), textStart, textLength);

    private static (int, int, int, int)[] Spans(ClusterMap map) =>
        Enumerable.Range(0, map.Count).Select(i => map[i]).Select(c => (c.TextStart, c.TextLength, c.GlyphStart, c.GlyphCount)).ToArray();

    [Fact]
    public void BufferAndRunRecordTheShapedRange()
    {
        GlyphBuffer buffer = new GlyphBuffer();
        TextShaper.Shape(Font, "xxAB\U0001F600Cyy", 2, 5, null, buffer);
        Assert.Equal(2, buffer.TextStart);
        Assert.Equal(5, buffer.TextLength);
        ShapedRun run = buffer.ToShapedRun();
        Assert.Equal(2, run.TextStart);
        Assert.Equal(5, run.TextLength);
        buffer.Clear();
        Assert.Equal(0, buffer.TextStart);
        Assert.Equal(0, buffer.TextLength);
    }

    [Fact]
    public void OneClusterPerCharacterWithASurrogatePair()
    {
        GlyphBuffer buffer = new GlyphBuffer();
        TextShaper.Shape(Font, "xxAB\U0001F600Cyy", 2, 5, null, buffer);
        ClusterMap map = ClusterMap.Create(buffer);
        Assert.Equal(new[] { (2, 1, 0, 1), (3, 1, 1, 1), (4, 2, 2, 1), (6, 1, 3, 1) }, Spans(map));
        Assert.Equal(2, map.IndexOfText(5));
        Assert.Equal(3, map.IndexOfText(6));
        Assert.Equal(1, map.IndexOfGlyph(1));
        Assert.Equal(Spans(map), Spans(ClusterMap.Create(buffer.ToShapedRun())));
    }

    [Fact]
    public void GlyphsSharingAValueAreOneClusterAndUnshownTextJoinsTheClusterBefore()
    {
        // A ligature for 0..1, two glyphs for 3 (2 has no glyph), one for 5..6.
        ClusterMap map = ClusterMap.Create(Run(0, 7, 0, 3, 3, 5));
        Assert.Equal(new[] { (0, 3, 0, 1), (3, 2, 1, 2), (5, 2, 3, 1) }, Spans(map));
        Assert.Equal(0, map.IndexOfText(2));
        Assert.Equal(1, map.IndexOfGlyph(2));
    }

    [Fact]
    public void LeadingTextWithoutAGlyphJoinsTheFirstCluster()
    {
        ClusterMap map = ClusterMap.Create(Run(10, 4, 12, 13));
        Assert.Equal(new[] { (10, 3, 0, 1), (13, 1, 1, 1) }, Spans(map));
        Assert.Equal(0, map.IndexOfText(10));
    }

    [Fact]
    public void AGlyphMovedBackMergesTheClustersItCrosses()
    {
        // Glyph 2 (value 1) sits after glyph 1 (value 4): glyphs 1..3 and text 1..5 become one cluster.
        ClusterMap map = ClusterMap.Create(Run(0, 7, 0, 4, 1, 3, 6));
        Assert.Equal(new[] { (0, 1, 0, 1), (1, 5, 1, 3), (6, 1, 4, 1) }, Spans(map));
        Assert.Equal(1, map.IndexOfText(4));
        Assert.Equal(1, map.IndexOfGlyph(3));
    }

    [Fact]
    public void EmptyRunHasNoClusters()
    {
        ClusterMap map = ClusterMap.Create(Run(3, 0));
        Assert.Equal(0, map.Count);
        Assert.Equal(0, map.GlyphCount);
        Assert.Throws<ArgumentOutOfRangeException>(() => map.IndexOfText(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => map.IndexOfGlyph(0));
    }

    [Fact]
    public void LookupsOutsideTheRunThrow()
    {
        ClusterMap map = ClusterMap.Create(Run(2, 3, 2, 3, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => map.IndexOfText(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => map.IndexOfText(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => map.IndexOfGlyph(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => map.IndexOfGlyph(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => map[3]);
        Assert.Throws<ArgumentNullException>(() => ClusterMap.Create((GlyphBuffer)null!));
        Assert.Throws<ArgumentNullException>(() => ClusterMap.Create((ShapedRun)null!));
    }

    [Fact]
    public void MapIsASnapshot()
    {
        GlyphBuffer buffer = new GlyphBuffer();
        TextShaper.Shape(Font, "ABC", null, buffer);
        ClusterMap map = ClusterMap.Create(buffer);
        TextShaper.Shape(Font, "A", null, buffer);
        Assert.Equal(3, map.Count);
        Assert.Equal(3, map.TextLength);
    }
}

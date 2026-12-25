using System;
using System.Collections.Generic;

namespace Chuvadi.Text.Shaping;

/// <summary>One cluster of a shaped run: a range of the text and the glyphs that show it.</summary>
/// <param name="TextStart">The UTF-16 index, in the text passed to the shaper, of the cluster's first character.</param>
/// <param name="TextLength">The cluster's length in UTF-16 units (at least 1).</param>
/// <param name="GlyphStart">The index of the cluster's first glyph in the run.</param>
/// <param name="GlyphCount">The number of glyphs in the cluster (at least 1).</param>
public readonly record struct TextCluster(int TextStart, int TextLength, int GlyphStart, int GlyphCount);

/// <summary>
/// Maps a shaped run's text to its glyphs and back, cluster by cluster: what a PDF writer needs for ToUnicode and
/// ActualText, and what selection and copy need for reordered text.
/// </summary>
/// <remarks>
/// <para>
/// A cluster is the glyphs that share a cluster value. Its text runs from that value to the next cluster's value, or
/// to the end of the run. Characters that have no glyph of their own (a joiner the font drops, a character absorbed into
/// a ligature) are part of the cluster before them; characters at the start of the run before the first cluster value
/// are part of the first cluster.
/// </para>
/// <para>
/// The shaper writes glyphs left to right with clusters that never go backwards. If a font's lookups ever move a glyph
/// in front of a glyph with a smaller cluster value, the map merges the clusters it crosses into one, so every
/// cluster's glyphs and text stay contiguous.
/// </para>
/// <para>The map is a snapshot: it does not change when the buffer it was made from is reused.</para>
/// </remarks>
public sealed class ClusterMap
{
    private readonly TextCluster[] _clusters;

    private ClusterMap(TextCluster[] clusters, int textStart, int textLength, int glyphCount)
    {
        _clusters = clusters;
        TextStart = textStart;
        TextLength = textLength;
        GlyphCount = glyphCount;
    }

    /// <summary>Gets the number of clusters (0 for an empty run).</summary>
    public int Count => _clusters.Length;

    /// <summary>Gets the UTF-16 index where the run starts.</summary>
    public int TextStart { get; }

    /// <summary>Gets the run's length in UTF-16 units.</summary>
    public int TextLength { get; }

    /// <summary>Gets the number of glyphs in the run.</summary>
    public int GlyphCount { get; }

    /// <summary>Gets one cluster, in glyph (visual) order.</summary>
    /// <param name="index">The cluster index, 0..Count-1.</param>
    /// <returns>The cluster.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside 0..Count-1.</exception>
    public TextCluster this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_clusters.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return _clusters[index];
        }
    }

    // TRACE R-TS-0100
    /// <summary>Builds the map of the run last shaped into a buffer.</summary>
    /// <param name="buffer">The buffer.</param>
    /// <returns>The map.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="buffer"/> is null.</exception>
    public static ClusterMap Create(GlyphBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return Build(buffer.Clusters, buffer.TextStart, buffer.TextLength);
    }

    /// <summary>Builds the map of a shaped run.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The map.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is null.</exception>
    public static ClusterMap Create(ShapedRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        int[] clusters = new int[run.Count];
        for (int i = 0; i < clusters.Length; i++)
        {
            clusters[i] = run[i].Cluster;
        }

        return Build(clusters, run.TextStart, run.TextLength);
    }

    /// <summary>Finds the cluster that holds a character.</summary>
    /// <param name="textIndex">A UTF-16 index inside the run, TextStart..TextStart+TextLength-1.</param>
    /// <returns>The cluster index.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="textIndex"/> is outside the run, or the run has no glyphs.</exception>
    public int IndexOfText(int textIndex)
    {
        if (textIndex < TextStart || textIndex - TextStart >= TextLength || _clusters.Length == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(textIndex));
        }

        // The last cluster whose text starts at or before the index.
        int lo = 0;
        int hi = _clusters.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) >> 1;
            if (_clusters[mid].TextStart <= textIndex)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return lo;
    }

    /// <summary>Finds the cluster that holds a glyph.</summary>
    /// <param name="glyphIndex">A glyph index, 0..GlyphCount-1.</param>
    /// <returns>The cluster index.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphIndex"/> is outside 0..GlyphCount-1.</exception>
    public int IndexOfGlyph(int glyphIndex)
    {
        if ((uint)glyphIndex >= (uint)GlyphCount)
        {
            throw new ArgumentOutOfRangeException(nameof(glyphIndex));
        }

        int lo = 0;
        int hi = _clusters.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) >> 1;
            if (_clusters[mid].GlyphStart <= glyphIndex)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return lo;
    }

    private static ClusterMap Build(ReadOnlySpan<int> clusters, int textStart, int textLength)
    {
        int n = clusters.Length;
        if (n == 0)
        {
            return new ClusterMap(Array.Empty<TextCluster>(), textStart, textLength, 0);
        }

        // Each entry: the cluster's text start and its first glyph. A new cluster starts only at a value above every
        // value seen so far. A glyph whose value is below the current cluster's start takes back the clusters it
        // crosses: their glyphs and it become one cluster starting at its value, or join the cluster that starts there.
        List<(int Text, int Glyph)> starts = new List<(int, int)>(n) { (textStart, 0) };
        int maxSeen = Math.Max(clusters[0], textStart);
        for (int g = 1; g < n; g++)
        {
            int value = Math.Max(clusters[g], textStart);
            if (value > maxSeen)
            {
                starts.Add((value, g));
            }
            else if (value < starts[^1].Text)
            {
                int glyphStart = starts[^1].Glyph;
                while (starts.Count > 1 && starts[^1].Text > value)
                {
                    glyphStart = starts[^1].Glyph;
                    starts.RemoveAt(starts.Count - 1);
                }

                if (starts[^1].Text < value)
                {
                    starts.Add((value, glyphStart));
                }
            }

            maxSeen = Math.Max(maxSeen, value);
        }

        int end = textStart + textLength;
        TextCluster[] result = new TextCluster[starts.Count];
        for (int i = 0; i < starts.Count; i++)
        {
            int textEnd = i + 1 < starts.Count ? starts[i + 1].Text : end;
            int glyphEnd = i + 1 < starts.Count ? starts[i + 1].Glyph : n;
            result[i] = new TextCluster(starts[i].Text, Math.Max(textEnd - starts[i].Text, 1), starts[i].Glyph, glyphEnd - starts[i].Glyph);
        }

        return new ClusterMap(result, textStart, textLength, n);
    }
}

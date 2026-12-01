using System;

namespace Chuvadi.Text.Shaping.Engine;

/// <summary>One glyph of the run being shaped (E11: one record per glyph).</summary>
internal struct GlyphInfo
{
    internal int Glyph;
    internal int Cluster;
    internal int CodePoint;
    internal int SourceIndex;
    internal ulong Mask;
    internal byte Class;
    internal bool Ignorable;
    internal int LigatureId;
    internal int Component;
    internal int XAdvance;
    internal int XOffset;
    internal int YOffset;
    internal int AttachTo;
    internal byte AttachKind;
    internal int AttachDx;
    internal int AttachDy;

    /// <summary>The width a missing space character takes from the fallback (D-354), or -1 for none.</summary>
    internal int FallbackAdvance;

    /// <summary>Indic engine: the character's syllable class (Indic.IndicClass), set before GSUB.</summary>
    internal byte IndicClass;

    /// <summary>Indic engine: the glyph's position in its syllable (Indic.IndicPosition); a ligature that takes in the
    /// base consonant becomes the base.</summary>
    internal byte IndicPosition;

    /// <summary>Indic engine: the index of the glyph's syllable in the run.</summary>
    internal int Syllable;

    /// <summary>Indic engine: the glyph's place in its syllable before any reordering.</summary>
    internal int Order;

    /// <summary>True for a glyph a ligature substitution produced.</summary>
    internal bool Ligated;
}

/// <summary>A growable array of glyph records with insertion and removal.</summary>
internal sealed class GlyphRun
{
    internal const byte AttachMark = 1;
    internal const byte AttachCursive = 2;

    internal GlyphInfo[] Items = new GlyphInfo[64];

    internal int Count;

    internal ref GlyphInfo this[int index] => ref Items[index];

    internal void Clear() => Count = 0;

    // TRACE R-TS-0047
    // Clusters as sets of characters: merging two clusters joins every glyph of both, wherever it is in the run.
    private int[] _parent = new int[64];
    private int _clusterBase;

    /// <summary>Starts the cluster sets for clusters <paramref name="first"/> to <paramref name="first"/> + <paramref name="count"/> - 1.</summary>
    internal void ResetClusters(int first, int count)
    {
        _clusterBase = first;
        if (_parent.Length < count)
        {
            _parent = new int[Math.Max(count, _parent.Length * 2)];
        }

        for (int k = 0; k < count; k++)
        {
            _parent[k] = k;
        }
    }

    /// <summary>The cluster a glyph ends up with: the smallest of the clusters merged with its own.</summary>
    internal int FindCluster(int cluster)
    {
        int k = cluster - _clusterBase;
        while (_parent[k] != k)
        {
            _parent[k] = _parent[_parent[k]];
            k = _parent[k];
        }

        return k + _clusterBase;
    }

    internal void UnionClusters(int a, int b)
    {
        int ra = FindCluster(a) - _clusterBase, rb = FindCluster(b) - _clusterBase;
        if (ra < rb)
        {
            _parent[rb] = ra;
        }
        else if (rb < ra)
        {
            _parent[ra] = rb;
        }
    }

    internal void Add(in GlyphInfo info)
    {
        Ensure(Count + 1);
        Items[Count++] = info;
    }

    /// <summary>Opens <paramref name="count"/> slots at <paramref name="at"/>, moving the rest along.</summary>
    internal void Insert(int at, int count)
    {
        Ensure(Count + count);
        Array.Copy(Items, at, Items, at + count, Count - at);
        Count += count;
    }

    internal void RemoveAt(int at)
    {
        Array.Copy(Items, at + 1, Items, at, Count - at - 1);
        Count--;
    }

    private void Ensure(int size)
    {
        if (size > Items.Length)
        {
            Array.Resize(ref Items, Math.Max(size, Items.Length * 2));
        }
    }
}

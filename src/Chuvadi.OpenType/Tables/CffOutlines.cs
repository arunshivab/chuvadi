using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Chuvadi.OpenType.Internal;
using Chuvadi.OpenType.Outlines;

namespace Chuvadi.OpenType.Tables;

/// <summary>
/// Reads the parts of a 'CFF ' or 'CFF2' table needed for glyph bounds and outlines: the INDEX structures, the Top
/// DICT, Private DICTs (or the FDArray and FDSelect of a CID-keyed or CFF2 font), the charset and FontMatrix, the
/// CFF2 variation store's region counts, and the Type 2 (or CFF2) charstrings with their subroutines.
/// </summary>
internal sealed class CffOutlines
{
    // The bounds reader's own limits (TryGetGlyphBounds, unchanged); outlines take theirs from GlyphOutlineOptions.
    private const int MaxSubrDepth = 10;
    private const int MaxOperations = 200_000;

    private readonly ReadOnlyMemory<byte> _cff;
    private readonly int _glyphCount;
    private readonly bool _usable;
    private readonly bool _cff2;
    private readonly GlyphOutlineStatus _unusable = GlyphOutlineStatus.Malformed;
    private readonly CffIndex _charStrings;
    private readonly CffIndex _globalSubrs;
    private readonly CffIndex _localSubrs;
    private readonly CffIndex[] _fdLocalSubrs = Array.Empty<CffIndex>();
    private readonly int _fdSelect = -1;
    private readonly bool _isCid;
    private readonly int _charset;
    private readonly double[]? _topMatrix;
    private readonly double[]?[] _fdMatrices = Array.Empty<double[]?>();
    private readonly int[] _fdVsIndex = Array.Empty<int>();
    private readonly int[] _regionCounts = Array.Empty<int>();

    // TRACE R-OT-0026
    internal CffOutlines(ReadOnlyMemory<byte> cff, int glyphCount)
    {
        _cff = cff;
        _glyphCount = glyphCount;
        ReadOnlySpan<byte> s = cff.Span;
        if (s.Length >= 5 && BigEndian.U8(s, 0) == 2)
        {
            _cff2 = true;
            _usable = ReadCff2(s, out _charStrings, out _globalSubrs, out _fdLocalSubrs, out _fdSelect, out _topMatrix,
                out _fdVsIndex, out _regionCounts);
            return;
        }

        if (s.Length < 4 || BigEndian.U8(s, 0) != 1)
        {
            return;
        }

        int hdrSize = BigEndian.U8(s, 2);
        CffIndex names = CffIndex.Read(s, hdrSize);
        CffIndex topDicts = CffIndex.Read(s, names.End);
        CffIndex strings = CffIndex.Read(s, topDicts.End);
        _globalSubrs = CffIndex.Read(s, strings.End);
        if (!names.IsValid || !topDicts.IsValid || topDicts.Count < 1 || !strings.IsValid || !_globalSubrs.IsValid)
        {
            return;
        }

        Dictionary<int, double[]> top = ParseDict(topDicts.Element(s, 0));
        if (top.TryGetValue(1206, out double[]? csType) && csType.Length == 1 && csType[0] != 2)
        {
            _unusable = GlyphOutlineStatus.NotSupported;
            return; // Only Type 2 charstrings are read.
        }

        if (!top.TryGetValue(17, out double[]? cs) || cs.Length != 1)
        {
            return;
        }

        _charStrings = CffIndex.Read(s, (int)cs[0]);
        if (!_charStrings.IsValid)
        {
            return;
        }

        // TRACE R-OT-0065
        _topMatrix = Matrix(top);
        _charset = top.TryGetValue(15, out double[]? charset) && charset.Length == 1 ? (int)charset[0] : 0;
        _isCid = top.ContainsKey(1230);
        if (top.ContainsKey(1230) && top.TryGetValue(1236, out double[]? fdArray) && fdArray.Length == 1 &&
            top.TryGetValue(1237, out double[]? fdSelect) && fdSelect.Length == 1)
        {
            // TRACE R-OT-0027
            CffIndex fds = CffIndex.Read(s, (int)fdArray[0]);
            if (!fds.IsValid)
            {
                return;
            }

            _fdLocalSubrs = new CffIndex[fds.Count];
            _fdMatrices = new double[]?[fds.Count];
            for (int i = 0; i < fds.Count; i++)
            {
                Dictionary<int, double[]> fd = ParseDict(fds.Element(s, i));
                _fdLocalSubrs[i] = ReadLocalSubrs(s, fd);
                _fdMatrices[i] = Matrix(fd);
            }

            _fdSelect = (int)fdSelect[0];
        }
        else
        {
            _localSubrs = ReadLocalSubrs(s, top);
        }

        _usable = true;
    }

    internal bool TryGetBounds(int glyphId, out GlyphBounds bounds)
    {
        bounds = default;
        if (!_usable || _cff2 || (uint)glyphId >= (uint)_glyphCount || glyphId >= _charStrings.Count)
        {
            return false;
        }

        ReadOnlySpan<byte> s = _cff.Span;
        CffIndex local = _localSubrs;
        if (_fdSelect >= 0)
        {
            int fd = FdForGlyph(s, glyphId);
            local = (uint)fd < (uint)_fdLocalSubrs.Length ? _fdLocalSubrs[fd] : default;
        }

        Span<double> stack = stackalloc double[48];
        Span<double> transient = stackalloc double[32];
        Type2Interpreter interpreter = new Type2Interpreter(s, _globalSubrs, local, stack, transient, null, false,
            Array.Empty<int>(), 0, MaxSubrDepth, MaxOperations, 0, default, false);
        return interpreter.RunForBounds(_charStrings.Element(s, glyphId), out bounds);
    }

    // TRACE R-OT-0064
    /// <summary>Records a glyph's outline into <paramref name="r"/>.</summary>
    internal GlyphOutlineStatus Draw(int glyphId, int unitsPerEm, GlyphOutlineOptions options, CancellationToken cancellationToken, OutlineRecorder r)
    {
        if (!_usable)
        {
            return _unusable;
        }

        if ((uint)glyphId >= (uint)_glyphCount || glyphId >= _charStrings.Count)
        {
            return GlyphOutlineStatus.Malformed;
        }

        ReadOnlySpan<byte> s = _cff.Span;
        CffIndex local = _localSubrs;
        int vsIndex = 0;
        double[]? fdMatrix = null;
        if (_fdSelect >= 0 || _cff2)
        {
            int fd = _fdSelect >= 0 ? FdForGlyph(s, glyphId) : 0;
            if ((uint)fd >= (uint)_fdLocalSubrs.Length)
            {
                return GlyphOutlineStatus.Malformed;
            }

            local = _fdLocalSubrs[fd];
            if (_cff2)
            {
                vsIndex = _fdVsIndex[fd];
            }
            else
            {
                fdMatrix = _fdMatrices[fd];
            }
        }

        if (!SetTransform(fdMatrix, unitsPerEm, r))
        {
            return GlyphOutlineStatus.Malformed;
        }

        Span<double> stack = stackalloc double[_cff2 ? 513 : 48];
        Span<double> transient = stackalloc double[32];
        bool seacAllowed = !_cff2 && !_isCid;
        Type2Interpreter main = new Type2Interpreter(s, _globalSubrs, local, stack, transient, r, _cff2, _regionCounts, vsIndex,
            options.MaxSubroutineDepth, options.MaxCharStringOperations, 0, cancellationToken, seacAllowed);
        GlyphOutlineStatus status = main.RunForOutline(_charStrings.Element(s, glyphId));
        if (status != GlyphOutlineStatus.Drawn)
        {
            return status;
        }

        bool repaired = main.Repaired;
        string? repairReason = main.RepairReason;

        if (main.HasSeac)
        {
            // TRACE R-OT-0067
            int baseGlyph = GlyphForStandardCode(s, main.SeacBase);
            int accentGlyph = GlyphForStandardCode(s, main.SeacAccent);
            if (baseGlyph < 0 || accentGlyph < 0 || baseGlyph >= _charStrings.Count || accentGlyph >= _charStrings.Count)
            {
                return GlyphOutlineStatus.Malformed;
            }

            double adx = main.SeacX;
            double ady = main.SeacY;
            int operations = main.Operations;
            r.PenEnd();
            stack.Clear();
            transient.Clear();
            Type2Interpreter basePart = new Type2Interpreter(s, _globalSubrs, local, stack, transient, r, false, _regionCounts, 0,
                options.MaxSubroutineDepth, options.MaxCharStringOperations, operations, cancellationToken, false);
            status = basePart.RunForOutline(_charStrings.Element(s, baseGlyph));
            if (status != GlyphOutlineStatus.Drawn)
            {
                return status;
            }

            repaired |= basePart.Repaired;
            repairReason ??= basePart.RepairReason;
            operations = basePart.Operations;
            r.PenEnd();
            r.SetOffset(adx, ady);
            stack.Clear();
            transient.Clear();
            Type2Interpreter accentPart = new Type2Interpreter(s, _globalSubrs, local, stack, transient, r, false, _regionCounts, 0,
                options.MaxSubroutineDepth, options.MaxCharStringOperations, operations, cancellationToken, false);
            status = accentPart.RunForOutline(_charStrings.Element(s, accentGlyph));
            r.SetOffset(0, 0);
            if (status != GlyphOutlineStatus.Drawn)
            {
                return status;
            }

            repaired |= accentPart.Repaired;
            repairReason ??= accentPart.RepairReason;
        }

        r.PenEnd();
        // TRACE R-OT-0087
        // A repaired charstring that drew nothing (no endchar, or data after it) is damage, not a blank glyph.
        if (r.VerbCount == 0 && repaired)
        {
            r.FailureReason ??= repairReason ?? "the charstring ends without endchar";
            return GlyphOutlineStatus.Malformed;
        }

        // TRACE R-OT-0069
        if (repaired)
        {
            r.RepairReason ??= repairReason;
            return GlyphOutlineStatus.Repaired;
        }

        return r.VerbCount == 0 ? GlyphOutlineStatus.Empty : GlyphOutlineStatus.Drawn;
    }

    // TRACE R-OT-0065
    /// <summary>
    /// The FontMatrix for a glyph: a Font DICT's matrix concatenated with the Top DICT's (the Top DICT's alone when
    /// the Font DICT has none; the default 0.001 when neither has one). Points are drawn as stored when it is 0.001 or
    /// a plain 1/unitsPerEm scale; otherwise transformed by it and scaled to units per em.
    /// </summary>
    private bool SetTransform(double[]? fdMatrix, int unitsPerEm, OutlineRecorder r)
    {
        double[] m;
        if (fdMatrix is not null)
        {
            m = _topMatrix is null ? fdMatrix : Concat(fdMatrix, _topMatrix);
        }
        else if (_topMatrix is not null)
        {
            m = _topMatrix;
        }
        else
        {
            return true;
        }

        foreach (double v in m)
        {
            if (!double.IsFinite(v))
            {
                return false;
            }
        }

        if ((m[0] * m[3]) - (m[1] * m[2]) == 0)
        {
            return false;
        }

        bool plainScale = m[1] == 0 && m[2] == 0 && m[4] == 0 && m[5] == 0 && m[0] == m[3];
        if (plainScale && (m[0] == 0.001 || Math.Abs((m[0] * unitsPerEm) - 1) < 1e-4))
        {
            return true;
        }

        r.SetTransform(m[0] * unitsPerEm, m[1] * unitsPerEm, m[2] * unitsPerEm, m[3] * unitsPerEm, m[4] * unitsPerEm, m[5] * unitsPerEm);
        return true;
    }

    // [a b c d e f]: x' = a x + c y + e, y' = b x + d y + f. First applies p, then q.
    private static double[] Concat(double[] p, double[] q) => new[]
    {
        (p[0] * q[0]) + (p[1] * q[2]),
        (p[0] * q[1]) + (p[1] * q[3]),
        (p[2] * q[0]) + (p[3] * q[2]),
        (p[2] * q[1]) + (p[3] * q[3]),
        (p[4] * q[0]) + (p[5] * q[2]) + q[4],
        (p[4] * q[1]) + (p[5] * q[3]) + q[5],
    };

    private static double[]? Matrix(Dictionary<int, double[]> dict) =>
        dict.TryGetValue(1207, out double[]? m) && m.Length == 6 ? m : null;

    // TRACE R-OT-0067
    /// <summary>The glyph whose charset SID is the Standard Encoding's SID for <paramref name="code"/>, or -1.</summary>
    private int GlyphForStandardCode(ReadOnlySpan<byte> s, double code)
    {
        if (code != Math.Floor(code) || code < 0 || code > 255)
        {
            return -1;
        }

        int sid = StandardEncoding.Sid((int)code);
        if (sid == 0)
        {
            return -1;
        }

        if (_charset == 0)
        {
            // ISOAdobe: glyph n has SID n, for SIDs 1 to 228.
            return sid <= 228 && sid < _glyphCount ? sid : -1;
        }

        if (_charset <= 2)
        {
            return -1; // Expert and ExpertSubset hold none of the Standard Encoding's base letters.
        }

        int format = BigEndian.U8(s, _charset);
        int p = _charset + 1;
        int glyph = 1;
        if (format == 0)
        {
            for (; glyph < _glyphCount; glyph++, p += 2)
            {
                if (!BigEndian.Has(s, p, 2))
                {
                    return -1;
                }

                if (BigEndian.U16(s, p) == sid)
                {
                    return glyph;
                }
            }

            return -1;
        }

        if (format != 1 && format != 2)
        {
            return -1;
        }

        int rangeSize = format == 1 ? 3 : 4;
        while (glyph < _glyphCount)
        {
            if (!BigEndian.Has(s, p, rangeSize))
            {
                return -1;
            }

            int first = BigEndian.U16(s, p);
            int left = format == 1 ? BigEndian.U8(s, p + 2) : BigEndian.U16(s, p + 2);
            if (sid >= first && sid <= first + left)
            {
                int g = glyph + (sid - first);
                return g < _glyphCount ? g : -1;
            }

            glyph += left + 1;
            p += rangeSize;
        }

        return -1;
    }

    // TRACE R-OT-0068
    private static bool ReadCff2(ReadOnlySpan<byte> s, out CffIndex charStrings, out CffIndex globalSubrs, out CffIndex[] fdLocalSubrs,
        out int fdSelect, out double[]? topMatrix, out int[] fdVsIndex, out int[] regionCounts)
    {
        charStrings = default;
        fdLocalSubrs = Array.Empty<CffIndex>();
        fdSelect = -1;
        topMatrix = null;
        fdVsIndex = Array.Empty<int>();
        regionCounts = Array.Empty<int>();
        int hdrSize = BigEndian.U8(s, 2);
        int topSize = BigEndian.U16(s, 3);
        if (!BigEndian.Has(s, hdrSize, topSize))
        {
            globalSubrs = default;
            return false;
        }

        Dictionary<int, double[]> top = ParseDict2(s.Slice(hdrSize, topSize), regionCounts);
        globalSubrs = CffIndex.Read(s, hdrSize + topSize, cff2: true);
        if (!globalSubrs.IsValid)
        {
            return false;
        }

        if (top.TryGetValue(24, out double[]? vstore) && vstore.Length == 1)
        {
            regionCounts = ReadRegionCounts(s, (int)vstore[0]);
        }

        if (!top.TryGetValue(17, out double[]? cs) || cs.Length != 1 || !top.TryGetValue(1236, out double[]? fdArray) || fdArray.Length != 1)
        {
            return false;
        }

        charStrings = CffIndex.Read(s, (int)cs[0], cff2: true);
        CffIndex fds = CffIndex.Read(s, (int)fdArray[0], cff2: true);
        if (!charStrings.IsValid || !fds.IsValid || fds.Count < 1)
        {
            return false;
        }

        fdLocalSubrs = new CffIndex[fds.Count];
        fdVsIndex = new int[fds.Count];
        for (int i = 0; i < fds.Count; i++)
        {
            Dictionary<int, double[]> fd = ParseDict2(fds.Element(s, i), regionCounts);
            if (!fd.TryGetValue(18, out double[]? priv) || priv.Length != 2)
            {
                continue;
            }

            int size = (int)priv[0];
            int offset = (int)priv[1];
            Dictionary<int, double[]> p = ParseDict2(BigEndian.SliceClamped(s, offset, size), regionCounts);
            if (p.TryGetValue(22, out double[]? vs) && vs.Length == 1)
            {
                fdVsIndex[i] = (int)vs[0];
            }

            if (p.TryGetValue(19, out double[]? subrs) && subrs.Length == 1)
            {
                CffIndex index = CffIndex.Read(s, offset + (int)subrs[0], cff2: true);
                fdLocalSubrs[i] = index.IsValid ? index : default;
            }
        }

        if (top.TryGetValue(1237, out double[]? select) && select.Length == 1)
        {
            fdSelect = (int)select[0];
        }

        topMatrix = Matrix(top);
        return true;
    }

    // TRACE R-OT-0068
    /// <summary>The region count of each ItemVariationData in the CFF2 variation store (a uint16 length, then the store).</summary>
    private static int[] ReadRegionCounts(ReadOnlySpan<byte> s, int offset)
    {
        int store = offset + 2;
        if (BigEndian.U16(s, store) != 1)
        {
            return Array.Empty<int>();
        }

        // format (uint16), variationRegionListOffset (Offset32), itemVariationDataCount (uint16), then the offsets.
        int count = BigEndian.U16(s, store + 6);
        if (!BigEndian.Has(s, store + 8, 4 * count))
        {
            return Array.Empty<int>();
        }

        int[] result = new int[count];
        for (int i = 0; i < count; i++)
        {
            int data = BigEndian.Offset32(s, store + 8 + (4 * i));
            result[i] = data < 0 ? 0 : BigEndian.U16(s, store + data + 4);
        }

        return result;
    }

    // TRACE R-OT-0027
    private int FdForGlyph(ReadOnlySpan<byte> s, int glyphId)
    {
        int format = BigEndian.U8(s, _fdSelect);
        if (format == 0)
        {
            return BigEndian.Has(s, _fdSelect + 1 + glyphId, 1) ? s[_fdSelect + 1 + glyphId] : -1;
        }

        if (format == 3)
        {
            int nRanges = BigEndian.U16(s, _fdSelect + 1);
            for (int i = 0; i < nRanges; i++)
            {
                int p = _fdSelect + 3 + (3 * i);
                int first = BigEndian.U16(s, p);
                int next = BigEndian.U16(s, p + 3);
                if (glyphId >= first && glyphId < next)
                {
                    return BigEndian.U8(s, p + 2);
                }
            }
        }

        if (format == 4 && _cff2)
        {
            // TRACE R-OT-0068
            uint nRanges = BigEndian.U32(s, _fdSelect + 1);
            for (uint i = 0; i < nRanges && i < int.MaxValue / 6; i++)
            {
                int p = _fdSelect + 5 + (int)(6 * i);
                if (!BigEndian.Has(s, p, 10))
                {
                    break;
                }

                uint first = BigEndian.U32(s, p);
                uint next = BigEndian.U32(s, p + 6);
                if ((uint)glyphId >= first && (uint)glyphId < next)
                {
                    return BigEndian.U16(s, p + 4);
                }
            }
        }

        return -1;
    }

    private static CffIndex ReadLocalSubrs(ReadOnlySpan<byte> s, Dictionary<int, double[]> dict)
    {
        if (!dict.TryGetValue(18, out double[]? priv) || priv.Length != 2)
        {
            return default;
        }

        int size = (int)priv[0];
        int offset = (int)priv[1];
        Dictionary<int, double[]> p = ParseDict(BigEndian.SliceClamped(s, offset, size));
        if (!p.TryGetValue(19, out double[]? subrs) || subrs.Length != 1)
        {
            return default;
        }

        CffIndex index = CffIndex.Read(s, offset + (int)subrs[0]);
        return index.IsValid ? index : default;
    }

    // TRACE R-OT-0028
    internal static Dictionary<int, double[]> ParseDict(ReadOnlySpan<byte> d)
    {
        Dictionary<int, double[]> result = new Dictionary<int, double[]>();
        List<double> operands = new List<double>();
        int i = 0;
        while (i < d.Length)
        {
            int b0 = d[i];
            if (b0 <= 21)
            {
                int op = b0;
                i++;
                if (b0 == 12)
                {
                    if (i >= d.Length)
                    {
                        break;
                    }

                    op = 1200 + d[i];
                    i++;
                }

                result[op] = operands.ToArray();
                operands.Clear();
            }
            else if (!ReadDictOperand(d, ref i, operands))
            {
                // Reserved byte: skip it.
                i++;
            }

            if (operands.Count > 513)
            {
                break;
            }
        }

        return result;
    }

    // TRACE R-OT-0068
    /// <summary>
    /// A CFF2 DICT: as CFF, with vsindex (22) as a key and blend (23) reduced to its default values, the first n of
    /// its n·(k+1) operands, where k is the region count of the ItemVariationData that vsindex selects.
    /// </summary>
    internal static Dictionary<int, double[]> ParseDict2(ReadOnlySpan<byte> d, int[] regionCounts)
    {
        Dictionary<int, double[]> result = new Dictionary<int, double[]>();
        List<double> operands = new List<double>();
        int vsIndex = 0;
        int i = 0;
        while (i < d.Length)
        {
            int b0 = d[i];
            if (b0 == 23)
            {
                i++;
                int k = (uint)vsIndex < (uint)regionCounts.Length ? regionCounts[vsIndex] : 0;
                if (operands.Count >= 1)
                {
                    int n = (int)operands[^1];
                    operands.RemoveAt(operands.Count - 1);
                    long take = (long)n * (k + 1);
                    if (n >= 0 && take <= operands.Count)
                    {
                        operands.RemoveRange(operands.Count - (n * k), n * k);
                    }
                    else
                    {
                        operands.Clear();
                    }
                }
            }
            else if (b0 <= 24)
            {
                int op = b0;
                i++;
                if (b0 == 12)
                {
                    if (i >= d.Length)
                    {
                        break;
                    }

                    op = 1200 + d[i];
                    i++;
                }

                if (op == 22 && operands.Count == 1)
                {
                    vsIndex = (int)operands[0];
                }

                result[op] = operands.ToArray();
                operands.Clear();
            }
            else if (!ReadDictOperand(d, ref i, operands))
            {
                i++;
            }

            if (operands.Count > 513)
            {
                break;
            }
        }

        return result;
    }

    private static bool ReadDictOperand(ReadOnlySpan<byte> d, ref int i, List<double> operands)
    {
        int b0 = d[i];
        if (b0 == 28)
        {
            operands.Add(BigEndian.I16(d, i + 1));
            i += 3;
        }
        else if (b0 == 29)
        {
            operands.Add(BigEndian.I32(d, i + 1));
            i += 5;
        }
        else if (b0 == 30)
        {
            i++;
            operands.Add(ParseReal(d, ref i));
        }
        else if (b0 >= 32 && b0 <= 246)
        {
            operands.Add(b0 - 139);
            i++;
        }
        else if (b0 >= 247 && b0 <= 250)
        {
            operands.Add(((b0 - 247) * 256) + BigEndian.U8(d, i + 1) + 108);
            i += 2;
        }
        else if (b0 >= 251 && b0 <= 254)
        {
            operands.Add((-(b0 - 251) * 256) - BigEndian.U8(d, i + 1) - 108);
            i += 2;
        }
        else
        {
            return false;
        }

        return true;
    }

    private static double ParseReal(ReadOnlySpan<byte> d, ref int i)
    {
        StringBuilder sb = new StringBuilder();
        bool done = false;
        while (i < d.Length && !done)
        {
            int b = d[i++];
            for (int k = 0; k < 2 && !done; k++)
            {
                int n = k == 0 ? b >> 4 : b & 0xF;
                switch (n)
                {
                    case <= 9: sb.Append((char)('0' + n)); break;
                    case 0xA: sb.Append('.'); break;
                    case 0xB: sb.Append('E'); break;
                    case 0xC: sb.Append("E-"); break;
                    case 0xE: sb.Append('-'); break;
                    case 0xF: done = true; break;
                    default: break;
                }
            }
        }

        return double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
    }

    /// <summary>A CFF INDEX: count (Card16; Card32 in CFF2), offSize, offsets (1-based), then data.</summary>
    internal readonly struct CffIndex
    {
        private readonly int _offsetsStart;
        private readonly int _offSize;

        private CffIndex(int count, int offSize, int offsetsStart, int end, bool valid)
        {
            Count = count;
            _offSize = offSize;
            _offsetsStart = offsetsStart;
            End = end;
            IsValid = valid;
        }

        internal int Count { get; }

        internal int End { get; }

        internal bool IsValid { get; }

        // TRACE R-OT-0026
        internal static CffIndex Read(ReadOnlySpan<byte> s, int offset, bool cff2 = false)
        {
            int countSize = cff2 ? 4 : 2;
            if (!BigEndian.Has(s, offset, countSize))
            {
                return new CffIndex(0, 0, 0, offset, false);
            }

            long count = cff2 ? BigEndian.U32(s, offset) : BigEndian.U16(s, offset);
            if (count == 0)
            {
                return new CffIndex(0, 0, 0, offset + countSize, true);
            }

            int offSize = BigEndian.U8(s, offset + countSize);
            if (count > s.Length || offSize < 1 || offSize > 4 || !BigEndian.Has(s, offset + countSize + 1, (int)((count + 1) * offSize)))
            {
                return new CffIndex(0, 0, 0, offset, false);
            }

            int offsetsStart = offset + countSize + 1;
            long last = ReadOffset(s, offsetsStart + (int)(count * offSize), offSize);
            long end = offsetsStart + ((count + 1) * offSize) + last - 1;
            if (last < 1 || end > s.Length)
            {
                return new CffIndex(0, 0, 0, offset, false);
            }

            return new CffIndex((int)count, offSize, offsetsStart, (int)end, true);
        }

        internal ReadOnlySpan<byte> Element(ReadOnlySpan<byte> s, int i)
        {
            if (!IsValid || (uint)i >= (uint)Count)
            {
                return ReadOnlySpan<byte>.Empty;
            }

            long dataBase = _offsetsStart + ((long)(Count + 1) * _offSize) - 1;
            long a = ReadOffset(s, _offsetsStart + (i * _offSize), _offSize);
            long b = ReadOffset(s, _offsetsStart + ((i + 1) * _offSize), _offSize);
            if (a < 1 || b < a || dataBase + b > End)
            {
                return ReadOnlySpan<byte>.Empty;
            }

            return s.Slice((int)(dataBase + a), (int)(b - a));
        }

        private static long ReadOffset(ReadOnlySpan<byte> s, int p, int size)
        {
            long v = 0;
            for (int k = 0; k < size; k++)
            {
                v = (v << 8) | BigEndian.U8(s, p + k);
            }

            return v;
        }
    }

    /// <summary>
    /// Runs a Type 2 (or CFF2) charstring. Without a recorder it keeps the extent of the outline (the bounds reader,
    /// R-OT-0029); with one it gives the recorder the pen moves and notes any damage or limit reached (outlines).
    /// Both modes run the same operator code.
    /// </summary>
    private ref struct Type2Interpreter
    {
        private const int Malformed = 1;
        private const int Limit = 2;

        private readonly ReadOnlySpan<byte> _cff;
        private readonly CffIndex _global;
        private readonly CffIndex _local;
        private readonly Span<double> _stack;
        private readonly Span<double> _transient;
        private readonly OutlineRecorder? _rec;
        private readonly bool _cff2;
        private readonly int[] _regionCounts;
        private readonly int _maxDepth;
        private readonly int _maxOperations;
        private readonly CancellationToken _cancellationToken;
        private readonly bool _seacAllowed;
        private int _vsIndex;
        private int _sp;
        private int _stems;
        private bool _widthSeen;
        private bool _ended;
        private int _operations;
        private int _error;
        private bool _moved;
        private bool _repaired;
        private string? _repairReason;
        private bool _endchar;
        private double _x;
        private double _y;
        private bool _startIncluded;
        private bool _any;
        private double _minX;
        private double _minY;
        private double _maxX;
        private double _maxY;

        internal Type2Interpreter(ReadOnlySpan<byte> cff, CffIndex global, CffIndex local, Span<double> stack, Span<double> transient,
            OutlineRecorder? recorder, bool cff2, int[] regionCounts, int vsIndex, int maxDepth, int maxOperations, int operations,
            CancellationToken cancellationToken, bool seacAllowed)
        {
            _cff = cff;
            _global = global;
            _local = local;
            _stack = stack;
            _transient = transient;
            _rec = recorder;
            _cff2 = cff2;
            _regionCounts = regionCounts;
            _vsIndex = vsIndex;
            _maxDepth = maxDepth;
            _maxOperations = maxOperations;
            _cancellationToken = cancellationToken;
            _seacAllowed = seacAllowed;
            _sp = 0;
            _stems = 0;
            _widthSeen = cff2; // CFF2 charstrings carry no width.
            _ended = false;
            _operations = operations;
            _error = 0;
            _moved = false;
            _repaired = false;
            _repairReason = null;
            _endchar = false;
            _x = 0;
            _y = 0;
            _startIncluded = false;
            _any = false;
            _minX = double.MaxValue;
            _minY = double.MaxValue;
            _maxX = double.MinValue;
            _maxY = double.MinValue;
            HasSeac = false;
            SeacX = 0;
            SeacY = 0;
            SeacBase = 0;
            SeacAccent = 0;
        }

        internal bool HasSeac { get; private set; }

        internal double SeacX { get; private set; }

        internal double SeacY { get; private set; }

        internal double SeacBase { get; private set; }

        internal double SeacAccent { get; private set; }

        internal readonly int Operations => _operations;

        /// <summary>Whether drawing needed a repair: no endchar at the end (CFF), or a segment before the first moveto.</summary>
        internal readonly bool Repaired => _repaired;

        /// <summary>Why the glyph was repaired (the first repair), when <see cref="Repaired"/>.</summary>
        internal readonly string? RepairReason => _repairReason;

        // TRACE R-OT-0029
        internal bool RunForBounds(ReadOnlySpan<byte> charstring, out GlyphBounds bounds)
        {
            Execute(charstring, 0);
            if (!_any)
            {
                bounds = default;
                return false;
            }

            bounds = new GlyphBounds((int)Math.Floor(_minX), (int)Math.Floor(_minY), (int)Math.Ceiling(_maxX), (int)Math.Ceiling(_maxY));
            return true;
        }

        // TRACE R-OT-0064
        internal GlyphOutlineStatus RunForOutline(ReadOnlySpan<byte> charstring)
        {
            Execute(charstring, 0);

            // TRACE R-OT-0069
            if (_error == 0 && !_ended && !_cff2)
            {
                Repair("the charstring ends without endchar");
            }

            return _error == Limit ? GlyphOutlineStatus.LimitExceeded
                : _error == Malformed ? GlyphOutlineStatus.Malformed
                : GlyphOutlineStatus.Drawn;
        }

        private void Fail(int kind, string? reason = null)
        {
            if (_error == 0)
            {
                if (reason is not null && _rec is not null)
                {
                    _rec.FailureReason = reason;
                }

                _error = kind;
            }
        }

        private void Execute(ReadOnlySpan<byte> cs, int depth)
        {
            int i = 0;
            while (i < cs.Length && !_ended)
            {
                if (++_operations > _maxOperations)
                {
                    Fail(Limit);
                    _ended = true;
                    return;
                }

                if (_rec is not null && (_operations & 1023) == 0)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                }

                int b0 = cs[i];
                if (b0 >= 32 || b0 == 28)
                {
                    // TRACE R-OT-0085
                    // A number must end inside the charstring (operator 28: 2 more bytes; 247 to 254: 1; 255: 4).
                    int size = b0 == 28 ? 3 : b0 <= 246 ? 1 : b0 <= 254 ? 2 : 5;
                    if (i + size > cs.Length)
                    {
                        Bad("the charstring ends inside a number");
                        _ended = true;
                        return;
                    }

                    double v;
                    if (b0 == 28)
                    {
                        v = BigEndian.I16(cs, i + 1);
                        i += 3;
                    }
                    else if (b0 <= 246)
                    {
                        v = b0 - 139;
                        i++;
                    }
                    else if (b0 <= 250)
                    {
                        v = ((b0 - 247) * 256) + BigEndian.U8(cs, i + 1) + 108;
                        i += 2;
                    }
                    else if (b0 <= 254)
                    {
                        v = (-(b0 - 251) * 256) - BigEndian.U8(cs, i + 1) - 108;
                        i += 2;
                    }
                    else
                    {
                        v = BigEndian.I32(cs, i + 1) / 65536.0;
                        i += 5;
                    }

                    Push(v);
                    continue;
                }

                i++;
                switch (b0)
                {
                    case 1: // hstem
                    case 3: // vstem
                    case 18: // hstemhm
                    case 23: // vstemhm
                        TakeWidth(_sp % 2 == 1);
                        Count(_sp >= 2 && _sp % 2 == 0, "a stem hint operator needs pairs of operands");
                        _stems += _sp / 2;
                        _sp = 0;
                        break;

                    case 19: // hintmask
                    case 20: // cntrmask
                        TakeWidth(_sp % 2 == 1);
                        Count(_sp % 2 == 0, "the stem hints before a hint mask need pairs of operands");
                        _stems += _sp / 2;
                        _sp = 0;
                        i += (_stems + 7) / 8;
                        if (i > cs.Length)
                        {
                            Bad("the charstring ends inside a hint mask");
                            _ended = true;
                            return;
                        }

                        break;

                    case 21: // rmoveto
                        TakeWidth(_sp > 2);
                        Count(_sp == 2, "rmoveto needs 2 operands");
                        MoveTo(_x + Arg(0), _y + Arg(1));
                        _sp = 0;
                        break;

                    case 22: // hmoveto
                        TakeWidth(_sp > 1);
                        Count(_sp == 1, "hmoveto needs 1 operand");
                        MoveTo(_x + Arg(0), _y);
                        _sp = 0;
                        break;

                    case 4: // vmoveto
                        TakeWidth(_sp > 1);
                        Count(_sp == 1, "vmoveto needs 1 operand");
                        MoveTo(_x, _y + Arg(0));
                        _sp = 0;
                        break;

                    case 5: // rlineto
                        Count(_sp >= 2 && _sp % 2 == 0, "rlineto needs pairs of operands");
                        for (int k = 0; k + 1 < _sp; k += 2)
                        {
                            LineTo(_x + _stack[k], _y + _stack[k + 1]);
                        }

                        _sp = 0;
                        break;

                    case 6: // hlineto
                    case 7: // vlineto
                        {
                            Count(_sp >= 1, b0 == 6 ? "hlineto needs at least 1 operand" : "vlineto needs at least 1 operand");
                            bool horizontal = b0 == 6;
                            for (int k = 0; k < _sp; k++)
                            {
                                if (horizontal)
                                {
                                    LineTo(_x + _stack[k], _y);
                                }
                                else
                                {
                                    LineTo(_x, _y + _stack[k]);
                                }

                                horizontal = !horizontal;
                            }

                            _sp = 0;
                            break;
                        }

                    case 8: // rrcurveto
                        Count(_sp >= 6 && _sp % 6 == 0, "rrcurveto needs a multiple of 6 operands");
                        for (int k = 0; k + 5 < _sp; k += 6)
                        {
                            RCurve(_stack[k], _stack[k + 1], _stack[k + 2], _stack[k + 3], _stack[k + 4], _stack[k + 5]);
                        }

                        _sp = 0;
                        break;

                    case 24: // rcurveline
                        {
                            Count(_sp >= 8 && (_sp - 2) % 6 == 0, "rcurveline needs 6n + 2 operands");
                            int k = 0;
                            for (; k + 5 < _sp - 2; k += 6)
                            {
                                RCurve(_stack[k], _stack[k + 1], _stack[k + 2], _stack[k + 3], _stack[k + 4], _stack[k + 5]);
                            }

                            if (k + 1 < _sp)
                            {
                                LineTo(_x + _stack[k], _y + _stack[k + 1]);
                            }

                            _sp = 0;
                            break;
                        }

                    case 25: // rlinecurve
                        {
                            Count(_sp >= 8 && _sp % 2 == 0, "rlinecurve needs 2n + 6 operands");
                            int k = 0;
                            for (; k + 1 < _sp - 6; k += 2)
                            {
                                LineTo(_x + _stack[k], _y + _stack[k + 1]);
                            }

                            if (k + 5 < _sp)
                            {
                                RCurve(_stack[k], _stack[k + 1], _stack[k + 2], _stack[k + 3], _stack[k + 4], _stack[k + 5]);
                            }

                            _sp = 0;
                            break;
                        }

                    case 26: // vvcurveto
                        {
                            Count(_sp >= 4 && _sp % 4 <= 1, "vvcurveto needs 4n or 4n + 1 operands");
                            int k = 0;
                            double dx1 = 0;
                            if (_sp % 2 == 1)
                            {
                                dx1 = _stack[0];
                                k = 1;
                            }

                            for (; k + 3 < _sp; k += 4)
                            {
                                RCurve(dx1, _stack[k], _stack[k + 1], _stack[k + 2], 0, _stack[k + 3]);
                                dx1 = 0;
                            }

                            _sp = 0;
                            break;
                        }

                    case 27: // hhcurveto
                        {
                            Count(_sp >= 4 && _sp % 4 <= 1, "hhcurveto needs 4n or 4n + 1 operands");
                            int k = 0;
                            double dy1 = 0;
                            if (_sp % 2 == 1)
                            {
                                dy1 = _stack[0];
                                k = 1;
                            }

                            for (; k + 3 < _sp; k += 4)
                            {
                                RCurve(_stack[k], dy1, _stack[k + 1], _stack[k + 2], _stack[k + 3], 0);
                                dy1 = 0;
                            }

                            _sp = 0;
                            break;
                        }

                    case 30: // vhcurveto
                    case 31: // hvcurveto
                        Count(_sp >= 4 && _sp % 4 <= 1, b0 == 31 ? "hvcurveto needs 4n or 4n + 1 operands" : "vhcurveto needs 4n or 4n + 1 operands");
                        AlternatingCurves(b0 == 31);
                        _sp = 0;
                        break;

                    case 10: // callsubr
                    case 29: // callgsubr
                        {
                            if (_sp < 1)
                            {
                                Fail(Malformed);
                                _ended = true;
                                return;
                            }

                            if (depth >= _maxDepth)
                            {
                                Fail(Limit);
                                _ended = true;
                                return;
                            }

                            CffIndex subrs = b0 == 10 ? _local : _global;
                            int bias = subrs.Count < 1240 ? 107 : subrs.Count < 33900 ? 1131 : 32768;
                            int n = (int)_stack[--_sp] + bias;
                            if (!subrs.IsValid || (uint)n >= (uint)subrs.Count)
                            {
                                Fail(Malformed);
                                _ended = true;
                                return;
                            }

                            Execute(subrs.Element(_cff, n), depth + 1);
                            break;
                        }

                    case 11: // return (CFF only; a CFF2 subroutine ends with its data)
                        if (_cff2)
                        {
                            Fail(Malformed);
                            _ended = true;
                        }

                        return;

                    case 14: // endchar (CFF only; a CFF2 charstring ends with its data)
                        if (_cff2)
                        {
                            Fail(Malformed);
                            _ended = true;
                            return;
                        }

                        TakeWidth(_sp == 1 || _sp == 5);
                        Count(_sp == 0 || _sp == 4, "endchar takes no operands, or 4 for an accented character");
                        if (_rec is not null && _sp == 4)
                        {
                            // TRACE R-OT-0067
                            if (!_seacAllowed)
                            {
                                Fail(Malformed);
                            }
                            else
                            {
                                HasSeac = true;
                                SeacX = _stack[0];
                                SeacY = _stack[1];
                                SeacBase = _stack[2];
                                SeacAccent = _stack[3];
                            }
                        }

                        // TRACE R-OT-0089
                        // endchar must be the last operator: anything after it is damage, reported as a repair.
                        _endchar = true;
                        if (Trailing(cs, i, depth))
                        {
                            Repair("data follows endchar");
                        }

                        // TRACE R-OT-0030
                        _ended = true;
                        return;

                    case 15: // vsindex (CFF2)
                        if (!_cff2 || _sp < 1)
                        {
                            Reserved();
                            break;
                        }

                        // TRACE R-OT-0068
                        _vsIndex = (int)_stack[_sp - 1];
                        _sp = 0;
                        break;

                    case 16: // blend (CFF2): keep the n default values, drop their n·k deltas.
                        {
                            if (!_cff2 || _sp < 1)
                            {
                                Reserved();
                                break;
                            }

                            // TRACE R-OT-0068
                            int n = (int)_stack[--_sp];
                            int k = (uint)_vsIndex < (uint)_regionCounts.Length ? _regionCounts[_vsIndex] : 0;
                            long need = (long)n * (k + 1);
                            if (n < 0 || need > _sp || ((uint)_vsIndex >= (uint)_regionCounts.Length && _regionCounts.Length > 0))
                            {
                                Fail(Malformed);
                                _ended = true;
                                return;
                            }

                            _sp -= n * k;
                            break;
                        }

                    case 12:
                        {
                            int b1 = i < cs.Length ? cs[i] : -1;
                            i++;
                            if (b1 < 0)
                            {
                                Bad("the charstring ends inside an escape operator");
                                _ended = true;
                                return;
                            }

                            Escape(b1);
                            break;
                        }

                    default:
                        Reserved();
                        break;
                }
            }

            // TRACE R-OT-0089
            // A subroutine ended the glyph with endchar while this charstring still had data.
            if (_endchar && Trailing(cs, i, depth))
            {
                Repair("data follows endchar");
            }
        }

        // TRACE R-OT-0089
        // TRACE R-OT-0093
        // Data left after endchar: anything but a lone return in a subroutine, which ends the subroutine that ran endchar
        // (or a caller subroutine) as Adobe's tools write it ("endchar return"). In a glyph's own charstring
        // (depth 0) a return is data too (R-OT-0093).
        private static bool Trailing(ReadOnlySpan<byte> cs, int i, int depth) => i < cs.Length && !(depth > 0 && i == cs.Length - 1 && cs[i] == 11);

        // TRACE R-OT-0089
        // Records a repair and the first reason for it, when drawing.
        private void Repair(string reason)
        {
            if (_rec is not null)
            {
                _repaired = true;
                _repairReason ??= reason;
            }
        }

        // TRACE R-OT-0085
        // An operator given operands its argument format doesn't allow (TN #5177 section 4): when drawing, the glyph is
        // damaged; the bounds and width reader goes on, as for a reserved operator.
        private void Count(bool ok, string reason)
        {
            if (!ok)
            {
                Bad(reason);
            }
        }

        // When drawing, the glyph is damaged, with the reason recorded for build reports.
        private void Bad(string reason)
        {
            if (_rec is not null)
            {
                Fail(Malformed, reason);
                _ended = true;
            }
        }

        // Reserved operator: the bounds reader clears the stack and goes on; for an outline the data is damaged.
        private void Reserved()
        {
            if (_rec is not null)
            {
                Fail(Malformed);
            }

            _sp = 0;
        }

        private void Escape(int op)
        {
            if (_cff2 && (op < 34 || op > 37))
            {
                // CFF2 keeps only the flex operators among the escapes.
                Reserved();
                return;
            }

            switch (op)
            {
                case 35: // flex
                    Count(_sp == 13, "flex needs 13 operands");
                    if (_sp >= 12)
                    {
                        RCurve(_stack[0], _stack[1], _stack[2], _stack[3], _stack[4], _stack[5]);
                        RCurve(_stack[6], _stack[7], _stack[8], _stack[9], _stack[10], _stack[11]);
                    }

                    _sp = 0;
                    break;

                case 34: // hflex
                    Count(_sp == 7, "hflex needs 7 operands");
                    if (_sp >= 7)
                    {
                        double y0 = _y;
                        RCurve(_stack[0], 0, _stack[1], _stack[2], _stack[3], 0);
                        RCurve(_stack[4], 0, _stack[5], y0 - _y, _stack[6], 0);
                    }

                    _sp = 0;
                    break;

                case 36: // hflex1
                    Count(_sp == 9, "hflex1 needs 9 operands");
                    if (_sp >= 9)
                    {
                        double y0 = _y;
                        RCurve(_stack[0], _stack[1], _stack[2], _stack[3], _stack[4], 0);
                        double yAfter = _y;
                        double dy6 = y0 - (yAfter + _stack[7]);
                        RCurve(_stack[5], 0, _stack[6], _stack[7], _stack[8], dy6);
                    }

                    _sp = 0;
                    break;

                case 37: // flex1
                    Count(_sp == 11, "flex1 needs 11 operands");
                    if (_sp >= 11)
                    {
                        double dx = 0;
                        double dy = 0;
                        for (int k = 0; k < 10; k += 2)
                        {
                            dx += _stack[k];
                            dy += _stack[k + 1];
                        }

                        double x0 = _x;
                        double y0 = _y;
                        RCurve(_stack[0], _stack[1], _stack[2], _stack[3], _stack[4], _stack[5]);
                        double c1x = _x + _stack[6];
                        double c1y = _y + _stack[7];
                        double c2x = c1x + _stack[8];
                        double c2y = c1y + _stack[9];
                        double ex;
                        double ey;
                        if (Math.Abs(dx) > Math.Abs(dy))
                        {
                            ex = c2x + _stack[10];
                            ey = y0;
                        }
                        else
                        {
                            ex = x0;
                            ey = c2y + _stack[10];
                        }

                        CurveTo(c1x, c1y, c2x, c2y, ex, ey);
                    }

                    _sp = 0;
                    break;

                // Arithmetic and storage operators (Type 2 charstring format, section 4.4 and 4.5).
                case 3: Binary((a, b) => a != 0 && b != 0 ? 1 : 0); break; // and
                case 4: Binary((a, b) => a != 0 || b != 0 ? 1 : 0); break; // or
                case 5: Unary(a => a == 0 ? 1 : 0); break; // not
                case 9: Unary(Math.Abs); break; // abs
                case 10: Binary((a, b) => a + b); break; // add
                case 11: Binary((a, b) => a - b); break; // sub
                case 12: Binary((a, b) => b == 0 ? 0 : a / b); break; // div
                case 14: Unary(a => -a); break; // neg
                case 15: Binary((a, b) => a == b ? 1 : 0); break; // eq
                case 18: // drop
                    Count(_sp >= 1, "drop needs 1 operand");
                    if (_sp > 0)
                    {
                        _sp--;
                    }

                    break;
                case 20: // put
                    Count(_sp >= 2, "put needs 2 operands");
                    if (_sp >= 2)
                    {
                        int idx = (int)_stack[_sp - 1];
                        if ((uint)idx < (uint)_transient.Length)
                        {
                            _transient[idx] = _stack[_sp - 2];
                        }

                        _sp -= 2;
                    }

                    break;
                case 21: // get
                    Count(_sp >= 1, "get needs 1 operand");
                    if (_sp >= 1)
                    {
                        int idx = (int)_stack[_sp - 1];
                        _stack[_sp - 1] = (uint)idx < (uint)_transient.Length ? _transient[idx] : 0;
                    }

                    break;
                case 22: // ifelse
                    Count(_sp >= 4, "ifelse needs 4 operands");
                    if (_sp >= 4)
                    {
                        double s1 = _stack[_sp - 4];
                        double s2 = _stack[_sp - 3];
                        double v1 = _stack[_sp - 2];
                        double v2 = _stack[_sp - 1];
                        _sp -= 4;
                        Push(v1 <= v2 ? s1 : s2);
                    }

                    break;
                case 23: // random: a fixed value in (0, 1] so results stay deterministic
                    Push(0.5);
                    break;
                case 24: Binary((a, b) => a * b); break; // mul
                case 26: Unary(a => a < 0 ? 0 : Math.Sqrt(a)); break; // sqrt
                case 27: // dup
                    Count(_sp >= 1, "dup needs 1 operand");
                    if (_sp >= 1)
                    {
                        Push(_stack[_sp - 1]);
                    }

                    break;
                case 28: // exch
                    Count(_sp >= 2, "exch needs 2 operands");
                    if (_sp >= 2)
                    {
                        (_stack[_sp - 1], _stack[_sp - 2]) = (_stack[_sp - 2], _stack[_sp - 1]);
                    }

                    break;
                case 29: // index
                    Count(_sp >= 1, "index needs 1 operand");
                    if (_sp >= 1)
                    {
                        int idx = (int)_stack[_sp - 1];
                        if (idx < 0)
                        {
                            idx = 0;
                        }

                        int src = _sp - 2 - idx;
                        _stack[_sp - 1] = src >= 0 ? _stack[src] : 0;
                    }

                    break;
                case 30: // roll
                    Count(_sp >= 2, "roll needs 2 operands");
                    if (_sp >= 2)
                    {
                        int n = (int)_stack[_sp - 2];
                        int j = (int)_stack[_sp - 1];
                        _sp -= 2;
                        if (n > 0 && n <= _sp)
                        {
                            int start = _sp - n;
                            double[] tmp = new double[n];
                            for (int k = 0; k < n; k++)
                            {
                                int target = (((k + j) % n) + n) % n;
                                tmp[target] = _stack[start + k];
                            }

                            tmp.AsSpan().CopyTo(_stack.Slice(start, n));
                        }
                    }

                    break;
                default:
                    Reserved();
                    break;
            }
        }

        private void AlternatingCurves(bool startHorizontal)
        {
            bool horizontal = startHorizontal;
            int k = 0;
            while (k + 3 < _sp)
            {
                bool last = _sp - k == 5;
                double extra = last ? _stack[k + 4] : 0;
                if (horizontal)
                {
                    RCurve(_stack[k], 0, _stack[k + 1], _stack[k + 2], last ? extra : 0, _stack[k + 3]);
                }
                else
                {
                    RCurve(0, _stack[k], _stack[k + 1], _stack[k + 2], _stack[k + 3], last ? extra : 0);
                }

                k += 4;
                horizontal = !horizontal;
            }
        }

        private void Unary(Func<double, double> f)
        {
            Count(_sp >= 1, "an arithmetic operator needs 1 operand");
            if (_sp >= 1)
            {
                _stack[_sp - 1] = f(_stack[_sp - 1]);
            }
        }

        private void Binary(Func<double, double, double> f)
        {
            Count(_sp >= 2, "an arithmetic operator needs 2 operands");
            if (_sp >= 2)
            {
                double b = _stack[--_sp];
                _stack[_sp - 1] = f(_stack[_sp - 1], b);
            }
        }

        private void Push(double v)
        {
            if (_sp < _stack.Length)
            {
                _stack[_sp++] = v;
            }
            else if (_rec is not null)
            {
                Fail(Malformed); // Argument stack overflow (48 for CFF, 513 for CFF2).
            }
        }

        private void TakeWidth(bool hasWidth)
        {
            if (!_widthSeen)
            {
                _widthSeen = true;
                if (hasWidth && _sp > 0)
                {
                    _stack.Slice(1, _sp - 1).CopyTo(_stack);
                    _sp--;
                }
            }
        }

        private readonly double Arg(int k) => k < _sp ? _stack[k] : 0;

        private void MoveTo(double x, double y)
        {
            _x = x;
            _y = y;
            _startIncluded = false;
            _moved = true;
            _rec?.PenMoveTo(x, y);
        }

        private void IncludeStart()
        {
            if (!_startIncluded)
            {
                Include(_x, _y);
                _startIncluded = true;
            }
        }

        private void LineTo(double x, double y)
        {
            if (_rec is not null)
            {
                // TRACE R-OT-0069
                if (!_moved)
                {
                    Repair("a segment comes before the first moveto");
                }

                _rec.PenLineTo(x, y);
            }
            else
            {
                IncludeStart();
                Include(x, y);
            }

            _x = x;
            _y = y;
        }

        private void RCurve(double dxa, double dya, double dxb, double dyb, double dxc, double dyc)
        {
            double x1 = _x + dxa;
            double y1 = _y + dya;
            double x2 = x1 + dxb;
            double y2 = y1 + dyb;
            CurveTo(x1, y1, x2, y2, x2 + dxc, y2 + dyc);
        }

        private void CurveTo(double x1, double y1, double x2, double y2, double x3, double y3)
        {
            if (_rec is not null)
            {
                if (!_moved)
                {
                    Repair("a segment comes before the first moveto");
                }

                _rec.PenCurveTo(x1, y1, x2, y2, x3, y3);
            }
            else
            {
                IncludeStart();
                ExtremaX(_x, x1, x2, x3);
                ExtremaY(_y, y1, y2, y3);
                Include(x3, y3);
            }

            _x = x3;
            _y = y3;
        }

        private void ExtremaX(double p0, double p1, double p2, double p3)
        {
            foreach (double t in Roots(p0, p1, p2, p3))
            {
                Include(Cubic(p0, p1, p2, p3, t), double.NaN);
            }
        }

        private void ExtremaY(double p0, double p1, double p2, double p3)
        {
            foreach (double t in Roots(p0, p1, p2, p3))
            {
                Include(double.NaN, Cubic(p0, p1, p2, p3, t));
            }
        }

        private static double Cubic(double p0, double p1, double p2, double p3, double t)
        {
            double u = 1 - t;
            return (u * u * u * p0) + (3 * u * u * t * p1) + (3 * u * t * t * p2) + (t * t * t * p3);
        }

        // Parameters t in (0, 1) where the derivative of the cubic is zero.
        private static double[] Roots(double p0, double p1, double p2, double p3)
        {
            double a = p3 - (3 * p2) + (3 * p1) - p0;
            double b = 2 * (p2 - (2 * p1) + p0);
            double c = p1 - p0;
            List<double> r = new List<double>(2);
            if (Math.Abs(a) < 1e-12)
            {
                if (Math.Abs(b) > 1e-12)
                {
                    r.Add(-c / b);
                }
            }
            else
            {
                double disc = (b * b) - (4 * a * c);
                if (disc >= 0)
                {
                    double sq = Math.Sqrt(disc);
                    r.Add((-b + sq) / (2 * a));
                    r.Add((-b - sq) / (2 * a));
                }
            }

            r.RemoveAll(t => !(t > 0 && t < 1));
            return r.ToArray();
        }

        private void Include(double x, double y)
        {
            if (!double.IsNaN(x))
            {
                _minX = Math.Min(_minX, x);
                _maxX = Math.Max(_maxX, x);
            }

            if (!double.IsNaN(y))
            {
                _minY = Math.Min(_minY, y);
                _maxY = Math.Max(_maxY, y);
            }

            if (!double.IsNaN(x) && !double.IsNaN(y))
            {
                _any = true;
            }
        }
    }
}

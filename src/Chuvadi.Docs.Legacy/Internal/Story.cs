using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace Chuvadi.Docs.Legacy.Internal;

internal enum IrKind : byte
{
    Text, Tab, LineBreak, PageBreak, ColumnBreak, FieldBegin, FieldSeparator, FieldEnd, Picture, Shape, NoteReference,
    AnnotationReference, Symbol,
}

/// <summary>A run of the intermediate form: text (or one special character) with its character properties.</summary>
internal sealed class IrRun
{
    public IrKind Kind;
    public string Text = "";
    public required Chp Chp;
    public int Cp;
}

/// <summary>A paragraph of the intermediate form: its runs, its properties, and its mark's character properties.</summary>
internal sealed class IrPara
{
    public readonly List<IrRun> Runs = new();
    public required Pap Pap;
    public required Chp MarkChp;
    public int CpStart, CpEnd;
    public char EndChar; // 0x0D, 0x07 (cell or row end), 0x0C (section break), or 0 for a story without a final mark
}

/// <summary>Reads the paragraphs of one story (a CP range) into the intermediate form.</summary>
internal sealed class StoryReader
{
    private readonly DocFile _f;
    private readonly LegacyDocReaderOptions _o;
    private readonly CancellationToken _ct;
    private readonly Dictionary<(long, int), Chp> _chpCache = new();
    private readonly List<string> _warnings;
    public int Paragraphs, Runs;

    public StoryReader(DocFile f, LegacyDocReaderOptions o, List<string> warnings, CancellationToken ct)
    {
        _f = f; _o = o; _warnings = warnings; _ct = ct;
    }

    public List<IrPara> Read(int start, int end, HashSet<int>? sectionEnds = null)
    {
        var list = new List<IrPara>();
        var text = _f.Text.Text;
        end = Math.Min(end, text.Length);
        IrPara? para = null;
        var sb = new StringBuilder();
        Chp? sbChp = null;
        int sbCp = 0;
        int cp = start;
        int unknown = 0;
        while (cp < end)
        {
            _ct.ThrowIfCancellationRequested();
            long fc = _f.Text.FcOf(cp, out int piece);
            if (piece < 0) throw new DocFormatException($"CP {cp} is not in the piece table.");
            var p = _f.Text.Pieces[piece];
            var run = _f.Chpx.At(fc);
            int bytesPer = p.Compressed ? 1 : 2;
            long runEndCp = run is { } r ? cp + Math.Max(1, (r.FcEnd - fc + bytesPer - 1) / bytesPer) : cp + 1;
            int segEnd = (int)Math.Min(Math.Min(runEndCp, p.CpEnd), end);
            var chp = ChpFor(run, fc, piece, p.Prm);
            for (; cp < segEnd; cp++)
            {
                char c = text[cp];
                para ??= NewPara(cp);
                if (c is '\r' or '\u0007' || (c == '\u000C' && sectionEnds is not null && sectionEnds.Contains(cp + 1)))
                {
                    Flush();
                    para.MarkChp = chp;
                    para.EndChar = c;
                    para.CpEnd = cp + 1;
                    para.Pap = PapFor(cp);
                    list.Add(para);
                    para = null;
                    if (_o.MaxParagraphs is int mp && ++Paragraphs > mp) throw LegacyErrors.Limit("MaxParagraphs", mp, Paragraphs, "paragraphs");
                    continue;
                }
                IrKind? special = null;
                switch (c)
                {
                    case '\t': special = IrKind.Tab; break;
                    case '\u000B': special = IrKind.LineBreak; break;
                    case '\u000C': special = IrKind.PageBreak; break;
                    case '\u000E': special = IrKind.ColumnBreak; break;
                    case '\u0013': special = IrKind.FieldBegin; break;
                    case '\u0014': special = IrKind.FieldSeparator; break;
                    case '\u0015': special = IrKind.FieldEnd; break;
                }
                if (special is null && chp.FSpec)
                {
                    special = c switch
                    {
                        '\u0001' => IrKind.Picture,
                        '\u0008' => IrKind.Shape,
                        '\u0002' => IrKind.NoteReference,
                        '\u0005' => IrKind.AnnotationReference,
                        '(' when chp.Symbol is not null => IrKind.Symbol,
                        _ => null,
                    };
                }
                if (special is IrKind k)
                {
                    Flush();
                    AddRun(new IrRun { Kind = k, Chp = chp, Cp = cp, Text = c.ToString() });
                    continue;
                }
                char out1 = c switch { '\u001E' => '\u2011', '\u001F' => '\u00AD', _ => c };
                if (out1 < ' ' || char.IsSurrogate(out1) && !Paired(text, cp) || out1 is '\uFFFE' or '\uFFFF')
                {
                    // Characters a document cannot hold (other control characters, unpaired surrogates): left out and counted.
                    unknown++;
                    continue;
                }
                if (sbChp is not null && !ReferenceEquals(sbChp, chp)) Flush();
                if (sb.Length == 0) { sbChp = chp; sbCp = cp; }
                sb.Append(out1);
            }
        }
        Flush();
        if (para is not null && para.Runs.Count > 0)
        {
            // A story whose last paragraph has no mark (damaged or cut short): kept, with the last properties.
            para.CpEnd = end;
            para.Pap = PapFor(Math.Max(start, end - 1));
            list.Add(para);
        }
        if (unknown > 0) _warnings.Add($"{unknown} character(s) that a document cannot hold (control characters or unpaired surrogates) were left out.");
        return list;

        void Flush()
        {
            if (sb.Length == 0) return;
            AddRun(new IrRun { Kind = IrKind.Text, Text = sb.ToString(), Chp = sbChp!, Cp = sbCp });
            sb.Clear();
            sbChp = null;
        }

        void AddRun(IrRun r)
        {
            para!.Runs.Add(r);
            if (_o.MaxRuns is int mr && ++Runs > mr) throw LegacyErrors.Limit("MaxRuns", mr, Runs, "runs");
        }
    }

    private static bool Paired(ReadOnlySpan<char> t, int i)
        => char.IsHighSurrogate(t[i]) ? i + 1 < t.Length && char.IsLowSurrogate(t[i + 1]) : i > 0 && char.IsHighSurrogate(t[i - 1]);

    private static IrPara NewPara(int cp) => new() { Pap = new Pap(), MarkChp = new Chp(), CpStart = cp };

    /// <summary>The direct character properties at <paramref name="fc"/>: the CHPX run, then the piece's own properties.</summary>
    private Chp ChpFor(FcRun? run, long fc, int piece, ushort prm)
    {
        long key = run is { } r ? r.Fc : -1;
        int pkey = (prm & 1) != 0 ? prm : 0;
        if (_chpCache.TryGetValue((key, pkey), out var known)) return known;
        var chp = new Chp();
        if (run is { Length: > 0 } rr) chp.Apply(Sprms.Parse(rr.Grpprl, rr.Offset, rr.Length));
        if ((prm & 1) != 0 && PrmGrpprl(prm) is { } g)
            foreach (var p in Sprms.Parse(g)) if (p.Sgc == 2) chp.Apply(p);
        _chpCache[(key, pkey)] = chp;
        return chp;
    }

    private byte[]? PrmGrpprl(ushort prm)
    {
        int igrpprl = prm >> 1;
        return igrpprl < _f.Text.PrcGrpprls.Count ? _f.Text.PrcGrpprls[igrpprl] : null;
    }

    /// <summary>The paragraph properties of the paragraph whose mark is at <paramref name="markCp"/>.</summary>
    public Pap PapFor(int markCp)
    {
        var pap = new Pap();
        long fc = _f.Text.FcOf(markCp, out int piece);
        if (piece < 0) return pap;
        if (_f.Papx.At(fc) is { } r)
        {
            pap.Istd = r.Istd;
            if (r.Length > 0) pap.Apply(Sprms.Parse(r.Grpprl, r.Offset, r.Length));
        }
        ushort prm = _f.Text.Pieces[piece].Prm;
        if ((prm & 1) != 0 && PrmGrpprl(prm) is { } g)
            foreach (var p in Sprms.Parse(g)) if (p.Sgc is 1 or 5) pap.Apply(p);
        if (pap.InTable && pap.Itap == 0) pap.Itap = 1;
        return pap;
    }
}

using System;
using System.Collections.Generic;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy.Internal;

internal sealed partial class DocBuilder
{
    /// <summary>One section's properties (SEP, MS-DOC 2.6.4), with Word's defaults.</summary>
    private sealed class Sep
    {
        public int Bkc = 2, XaPage = 12240, YaPage = 15840, DxaLeft = 1800, DxaRight = 1800, DyaTop = 1440, DyaBottom = 1440,
            DyaHdrTop = 720, DyaHdrBottom = 720, Columns = 1, DxaColumns = 720, Gutter, PgnStart = 1, Nfc;
        public bool Landscape, TitlePage, PgnRestart, LineBetween;
        public int CpEnd;
    }

    private readonly List<Sep> _sections = new();
    private readonly HashSet<int> _sectionEnds = new();
    private int _sectionIndex;
    private Plc? _hdd;

    private void ReadSections()
    {
        var plc = Plc.Read(_f.Table, _f.Fib.Get(FcLcb.PlcfSed), 12, "PlcfSed");
        if (plc is not null)
            for (int i = 0; i < plc.Count; i++)
            {
                var sep = new Sep { CpEnd = plc.Cps[i + 1] };
                int fcSepx = Le.I32(plc.Element(i), 2, "Sed");
                if (fcSepx >= 0 && fcSepx + 2 <= _f.Word.Length)
                {
                    int cb = Le.I16(_f.Word, fcSepx, "Sepx");
                    if (cb > 0 && fcSepx + 2 + cb <= _f.Word.Length)
                        foreach (var p in Sprms.Parse(_f.Word, fcSepx + 2, cb)) ApplySep(sep, p);
                }
                _sections.Add(sep);
                _sectionEnds.Add(sep.CpEnd);
            }
        if (_sections.Count == 0) _sections.Add(new Sep { CpEnd = _f.Fib.CcpText });
        _hdd = Plc.Read(_f.Table, _f.Fib.Get(FcLcb.PlcfHdd), 0, "PlcfHdd");
    }

    private static void ApplySep(Sep s, Prl p)
    {
        switch (p.Sprm)
        {
            case 0x3009: s.Bkc = p.B; break;
            case 0xB01F: s.XaPage = p.U; break;
            case 0xB020: s.YaPage = p.U; break;
            case 0xB021: s.DxaLeft = p.U; break;
            case 0xB022: s.DxaRight = p.U; break;
            case 0x9023: s.DyaTop = Math.Abs((int)p.S); break;
            case 0x9024: s.DyaBottom = Math.Abs((int)p.S); break;
            case 0xB017: s.DyaHdrTop = p.U; break;
            case 0xB018: s.DyaHdrBottom = p.U; break;
            case 0x301D: s.Landscape = p.B == 2; break;
            case 0x500B: s.Columns = p.U + 1; break;
            case 0x900C: s.DxaColumns = p.U; break;
            case 0x300A: s.TitlePage = p.B != 0; break;
            case 0x300E: s.Nfc = p.B; break;
            case 0x3011: s.PgnRestart = p.B != 0; break;
            case 0x501C: s.PgnStart = p.U; break;
            case 0x3019: s.LineBetween = p.B != 0; break;
            case 0xB025: s.Gutter = p.U; break;
        }
    }

    /// <summary>Called when the main story reaches a section's end: its properties go to the current Docs section.</summary>
    private void EndSection(bool last)
    {
        if (_sectionIndex >= _sections.Count) return;
        ApplySection(_doc.Section, _sections[_sectionIndex], _sectionIndex);
        _sectionIndex++;
        if (!last && _sectionIndex < _sections.Count)
            _doc.AddSectionBreak(_sections[_sectionIndex].Bkc switch { 0 => SectionStart.Continuous, 1 => SectionStart.NextColumn, 3 => SectionStart.EvenPage, 4 => SectionStart.OddPage, _ => SectionStart.NextPage });
    }

    private void FinishSections()
    {
        while (_sectionIndex < _sections.Count) EndSection(last: _sectionIndex == _sections.Count - 1);
    }

    private void ApplySection(Section sec, Sep s, int index)
    {
        var page = sec.Page;
        int w = Math.Clamp(s.XaPage, 1, 31680), h = Math.Clamp(s.YaPage, 1, 31680);
        // Word stores the page as it lies; Docs keeps the portrait size and the orientation.
        if (s.Landscape || w > h) { page.SetCustomSize(Math.Min(w, h) / 20.0, Math.Max(w, h) / 20.0); page.Orientation = PageOrientation.Landscape; }
        else { page.SetCustomSize(w / 20.0, h / 20.0); page.Orientation = PageOrientation.Portrait; }
        page.LeftMarginPt = TwPos(s.DxaLeft);
        page.RightMarginPt = TwPos(s.DxaRight);
        page.TopMarginPt = TwPos(s.DyaTop);
        page.BottomMarginPt = TwPos(s.DyaBottom);
        page.HeaderDistancePt = TwPos(s.DyaHdrTop);
        page.FooterDistancePt = TwPos(s.DyaHdrBottom);
        page.GutterPt = TwPos(s.Gutter);
        if (s.Columns > 1)
        {
            sec.Columns.Count = Math.Min(s.Columns, 45);
            sec.Columns.SpacingPt = TwPos(s.DxaColumns);
            if (s.LineBetween) sec.Columns.Separator = true;
        }
        if (s.TitlePage) sec.TitlePage = true;
        if (s.PgnRestart) sec.PageNumbering.Start = s.PgnStart;
        if (s.Nfc != 0) sec.PageNumbering.Format = s.Nfc switch { 1 => NumberFormat.UpperRoman, 2 => NumberFormat.LowerRoman, 3 => NumberFormat.UpperLetter, 4 => NumberFormat.LowerLetter, _ => NumberFormat.Decimal };
        // Headers and footers: PlcfHdd has six separator stories, then six per section (even header, odd header, even
        // footer, odd footer, first header, first footer). An empty one continues the previous section's (Word's "link").
        HeaderStory(sec.EvenPageHeader, index, 0);
        HeaderStory(sec.Header, index, 1);
        HeaderStory(sec.EvenPageFooter, index, 2);
        HeaderStory(sec.Footer, index, 3);
        HeaderStory(sec.FirstPageHeader, index, 4);
        HeaderStory(sec.FirstPageFooter, index, 5);
    }

    private void HeaderStory(HeaderFooterContent into, int section, int kind)
    {
        into.Clear();
        if (_hdd is null) return;
        int i = 6 + section * 6 + kind;
        if (i + 1 >= _hdd.Cps.Length) return;
        int start = _hdd.Cps[i], end = _hdd.Cps[i + 1];
        if (end <= start) return;
        int baseCp = _f.Fib.CcpText + _f.Fib.CcpFtn;
        int hddEnd = baseCp + _f.Fib.CcpHdd;
        int a = baseCp + start, b = Math.Min(baseCp + end, hddEnd);
        if (a < baseCp || b <= a) return;
        var paras = _reader.Read(a, b);
        // A header story ends with an extra paragraph mark (the story's guard): Word does not show it.
        if (paras.Count > 1 && paras[^1].Runs.Count == 0) paras.RemoveAt(paras.Count - 1);
        var (fields, last, body) = (_fields, _lastParagraph, _emittingBody);
        _fields = new List<FieldState>();
        _emittingBody = false;
        try { EmitStory(paras, new HeaderFooterSink(into), body: false); CloseOpenFields(); }
        finally { (_fields, _lastParagraph, _emittingBody) = (fields, last, body); }
    }
}

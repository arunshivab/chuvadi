using System;
using System.Collections.Generic;
using System.Text;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy.Internal;

internal sealed partial class DocBuilder
{
    private ListTables? _lists;
    private readonly Dictionary<int, NumberingDefinition> _definitions = new();
    private readonly Dictionary<int, ListInstance?> _instances = new();

    private void ReadLists()
    {
        try { _lists = ListTables.Read(_f.Table, _f.Fib.Get(FcLcb.PlfLst), _f.Fib.Get(FcLcb.PlfLfo)); }
        catch (DocFormatException ex)
        {
            Warnings.Add("The list tables are damaged; lists are read as plain paragraphs (" + ex.Message + ")");
            _lists = null;
        }
        // Paragraph styles with numbering (heading numbering) carry their list.
        foreach (var s in _f.Styles.Styles)
        {
            if (s is null || s.Stk != 1 || !_stylePaps.TryGetValue(s.Istd, out var pap) || StyleId(s.Istd) is not { } id) continue;
            if (pap.Ilfo is int ilfo && ilfo > 0 && ListFor(ilfo) is { } inst && _doc.Styles.TryGet(id, out var def))
            {
                def.ListInstance = inst;
                def.ListLevel = Math.Clamp(pap.Ilvl ?? 0, 0, 8);
            }
            // A style whose own properties say ilfo 0 switches off the numbering of the style it is based on.
            else if (pap.Ilfo == 0 && _doc.Styles.TryGet(id, out var plain)) plain.NumberingSuppressed = true;
        }
    }

    /// <summary>The Docs list for an ilfo (1-based into PlfLfo), created on first use; null when there is none.</summary>
    private ListInstance? ListFor(int ilfo)
    {
        if (_instances.TryGetValue(ilfo, out var known)) return known;
        ListInstance? inst = null;
        if (_lists is not null && ilfo >= 1 && ilfo <= _lists.Overrides.Count && ilfo != 2047)
        {
            var lfo = _lists.Overrides[ilfo - 1];
            if (_lists.Lists.TryGetValue(lfo.Lsid, out var lst))
            {
                if (!_definitions.TryGetValue(lfo.Lsid, out var def))
                {
                    def = new NumberingDefinition { MultiLevelType = lst.Simple ? ListMultiLevelType.SingleLevel : ListMultiLevelType.Multilevel };
                    for (int i = 0; i < lst.Levels.Count && i < 9; i++) Configure(def.Level(i), lst.Levels[i], i);
                    _definitions[lfo.Lsid] = def;
                }
                inst = _doc.Numbering.AddList(def);
                foreach (var (level, start, format) in lfo.Overrides)
                {
                    if (level is < 0 or > 8) continue;
                    var ov = inst.Override(level);
                    if (start is int s) ov.StartOverride = s;
                    if (format is not null)
                    {
                        var lv = new NumberingLevel();
                        Configure(lv, format, level);
                        ov.Level = lv;
                    }
                }
            }
        }
        _instances[ilfo] = inst;
        return inst;
    }

    private void Configure(NumberingLevel lv, ListTables.Lvl l, int level)
    {
        lv.Start = l.Start;
        lv.Format = l.Nfc switch
        {
            0 => NumberFormat.Decimal, 1 => NumberFormat.UpperRoman, 2 => NumberFormat.LowerRoman, 3 => NumberFormat.UpperLetter,
            4 => NumberFormat.LowerLetter, 5 => NumberFormat.Ordinal, 6 => NumberFormat.CardinalText, 7 => NumberFormat.OrdinalText,
            22 => NumberFormat.DecimalZero, 23 => NumberFormat.Bullet, 255 => NumberFormat.None, _ => NumberFormat.Decimal,
        };
        // The number text: characters 0–8 stand for the numbers of levels 1–9 (Word's %1 … %9).
        var sb = new StringBuilder(l.Text.Length + 4);
        foreach (var c in l.Text)
        {
            if (c <= '\u0008') sb.Append('%').Append((char)('1' + c));
            else sb.Append(c);
        }
        lv.Text = Clean(sb.ToString());
        lv.Alignment = l.Jc switch { 1 => ListLabelAlignment.Center, 2 => ListLabelAlignment.Right, _ => ListLabelAlignment.Left };
        lv.Suffix = l.Follow switch { 1 => ListSuffix.Space, 2 => ListSuffix.Nothing, _ => ListSuffix.Tab };
        if (l.Legal) lv.IsLegal = true;
        if (l.Tentative) lv.Tentative = true;
        if (l.NoRestart) lv.RestartAfterLevel = 0;
        else if (l.RestartLimit > 0 && l.RestartLimit < level + 1) lv.RestartAfterLevel = l.RestartLimit;
        if (l.Chpx.Length > 0)
        {
            var chp = new Chp();
            chp.Apply(Sprms.Parse(l.Chpx));
            lv.RunFormat = ToFormat(chp, null);
        }
        if (l.Papx.Length > 0)
        {
            var pap = new Pap();
            pap.Apply(Sprms.Parse(l.Papx));
            ApplyPap(pap, lv.ParagraphFormat);
        }
    }
}

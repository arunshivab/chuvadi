using System;
using System.Collections.Generic;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>A toggle property's value in a grpprl: on, off, or relative to the style (MS-DOC 2.9.27 ToggleOperand).</summary>
internal enum Toggle : byte { Off = 0, On = 1, AsStyle = 0x80, NotStyle = 0x81 }

/// <summary>A revision mark: author index into SttbfRMark and DTTM.</summary>
internal readonly record struct RMark(int Author, uint Dttm);

/// <summary>Character properties set by a grpprl (null: not set). MS-DOC 2.6.1.</summary>
internal sealed class Chp
{
    public Toggle? Bold, Italic, Strike, Outline, Shadow, SmallCaps, Caps, Vanish, BoldBi, ItalicBi, DStrike, Emboss, Imprint;
    public int? Kul, Hps, HpsBi, Ico, Iss, HpsPos, DxaSpace, Highlight, CharScale, Istd;
    public int? FtcAscii, FtcFE, FtcOther, FtcBi, Lid, LidFE, LidBi;
    public uint? Cv, KulColor, ShdFill;
    public bool? NoProof, Rtl, ComplexScripts;
    public bool FSpec, FObj, FOle2, FData, FldVanish;
    public int? PicLocation;
    public (int Ftc, char Xchar)? Symbol;
    public bool? RMarkIns, RMarkDel;
    public int? IbstRMark, IbstRMarkDel;
    public uint? DttmRMark, DttmRMarkDel;
    public RMark? PropRMark;

    public Chp Clone() => (Chp)MemberwiseClone();

    public void Apply(List<Prl> prls)
    {
        foreach (var p in prls) Apply(p);
    }

    public void Apply(Prl p)
    {
        switch (p.Sprm)
        {
            case 0x0835: Bold = (Toggle)p.B; break;
            case 0x0836: Italic = (Toggle)p.B; break;
            case 0x0837: Strike = (Toggle)p.B; break;
            case 0x0838: Outline = (Toggle)p.B; break;
            case 0x0839: Shadow = (Toggle)p.B; break;
            case 0x083A: SmallCaps = (Toggle)p.B; break;
            case 0x083B: Caps = (Toggle)p.B; break;
            case 0x083C: Vanish = (Toggle)p.B; break;
            case 0x085C: BoldBi = (Toggle)p.B; break;
            case 0x085D: ItalicBi = (Toggle)p.B; break;
            case 0x2A53: DStrike = (Toggle)p.B; break;
            case 0x0858: Emboss = (Toggle)p.B; break;
            case 0x0854: Imprint = (Toggle)p.B; break;
            case 0x2A3E: Kul = p.B; break;
            case 0x4A43: Hps = p.U; break;
            case 0x4A61: HpsBi = p.U; break;
            case 0x2A42: Ico = p.B; break;
            case 0x6870: Cv = (uint)p.I; break;
            case 0x6877: KulColor = (uint)p.I; break;
            case 0x2A48: Iss = p.B; break;
            case 0x4845: HpsPos = p.S; break;
            case 0x8840: DxaSpace = p.S; break;
            case 0x2A0C: Highlight = p.B; break;
            case 0x4852: CharScale = p.U; break;
            case 0x4A30: Istd = p.U; break;
            case 0x4A4F: FtcAscii = p.U; break;
            case 0x4A50: FtcFE = p.U; break;
            case 0x4A51: FtcOther = p.U; break;
            case 0x4A5E: FtcBi = p.U; break;
            case 0x486D: case 0x4873: Lid = p.U; break;
            case 0x486E: case 0x4874: LidFE = p.U; break;
            case 0x485F: LidBi = p.U; break;
            case 0x0875: NoProof = p.B != 0; break;
            case 0x085A: Rtl = p.B != 0; break;
            case 0x0882: ComplexScripts = p.B != 0; break;
            case 0x0855: FSpec = p.B != 0; break;
            case 0x0856: FObj = p.B != 0; break;
            case 0x080A: FOle2 = p.B != 0; break;
            case 0x0806: FData = p.B != 0; break;
            case 0x0802: FldVanish = p.B != 0; break;
            case 0x6A03: PicLocation = p.I; break;
            case 0x6A09:
                if (p.Length >= 4) Symbol = (p.Operand[0] | (p.Operand[1] << 8), (char)(p.Operand[2] | (p.Operand[3] << 8)));
                break;
            case 0x0801: RMarkIns = p.B != 0; break;
            case 0x0800: RMarkDel = p.B != 0; break;
            case 0x4804: IbstRMark = p.U; break;
            case 0x6805: DttmRMark = (uint)p.I; break;
            case 0x4863: IbstRMarkDel = p.U; break;
            case 0x6864: DttmRMarkDel = (uint)p.I; break;
            case 0xCA57: case 0xCA89:
                if (p.Length >= 7 && p.Operand[0] != 0)
                    PropRMark = new RMark(p.Operand[1] | (p.Operand[2] << 8), (uint)(p.Operand[3] | (p.Operand[4] << 8) | (p.Operand[5] << 16) | (p.Operand[6] << 24)));
                break;
            case 0x4866: // sprmCShd80
                {
                    int v = p.U;
                    int back = (v >> 5) & 0x1F;
                    int pat = (v >> 10) & 0x3F;
                    if (pat == 0 && back > 0 && back < Word.Ico.Length) ShdFill = Word.IcoToCv(back);
                    else if (pat == 0 && back == 0) ShdFill = null;
                }
                break;
            case 0xCA71: // sprmCShd: cvFore, cvBack, ipat
                if (p.Length >= 10)
                {
                    var o = p.Operand;
                    uint back = (uint)(o[4] | (o[5] << 8) | (o[6] << 16) | (o[7] << 24));
                    int pat = o[8] | (o[9] << 8);
                    ShdFill = pat == 0 && (back >> 24) != 0xFF ? back : null;
                }
                break;
            case 0x2A33: // sprmCPlain: back to the paragraph style's character properties
                Bold = Italic = Strike = Outline = Shadow = SmallCaps = Caps = Vanish = BoldBi = ItalicBi = DStrike = Emboss = Imprint = null;
                Kul = Hps = HpsBi = Ico = Iss = HpsPos = DxaSpace = Highlight = CharScale = null;
                FtcAscii = FtcFE = FtcOther = FtcBi = null;
                Cv = KulColor = ShdFill = null;
                break;
        }
    }
}

/// <summary>Paragraph and table-row properties set by a grpprl (MS-DOC 2.6.2, 2.6.3).</summary>
internal sealed class Pap
{
    public int Istd;
    public int? Jc, Jc80, DxaLeft, DxaRight, DxaLeft1, DyaBefore, DyaAfter, OutLvl, Ilfo, Ilvl;
    public (int Line, bool Mult)? Line;
    public bool? Keep, KeepFollow, PageBreakBefore, WidowControl, BiDi, ContextualSpacing, NoLineNumb, NoAutoHyph, BeforeAuto, AfterAuto;
    public bool InTable, Ttp, InnerCell, InnerTtp;
    public int Itap;
    public uint? ShdFill;
    public Brc? BrcTop, BrcLeft, BrcBottom, BrcRight;
    public readonly List<(int Pos, int Jc, int Leader)> TabsAdd = new();
    public readonly List<int> TabsDel = new();
    public readonly List<Prl> TableSprms = new();
    public RMark? PropRMark;

    public void Apply(List<Prl> prls)
    {
        foreach (var p in prls) Apply(p);
    }

    public void Apply(Prl p)
    {
        if (p.Sgc == 5) { TableSprms.Add(p); return; }
        switch (p.Sprm)
        {
            case 0x4600: Istd = p.U; break;
            case 0x2461: Jc = p.B; break;
            case 0x2403: Jc80 = p.B; break;
            case 0x2405: Keep = p.B != 0; break;
            case 0x2406: KeepFollow = p.B != 0; break;
            case 0x2407: PageBreakBefore = p.B != 0; break;
            case 0x840F: case 0x845E: DxaLeft = p.S; break;
            case 0x840E: case 0x845D: DxaRight = p.S; break;
            case 0x8411: case 0x8460: DxaLeft1 = p.S; break;
            case 0xA413: DyaBefore = p.U; break;
            case 0xA414: DyaAfter = p.U; break;
            case 0x245B: BeforeAuto = p.B != 0; break;
            case 0x245C: AfterAuto = p.B != 0; break;
            case 0x6412: if (p.Length >= 4) Line = ((short)(p.Operand[0] | (p.Operand[1] << 8)), (p.Operand[2] | (p.Operand[3] << 8)) != 0); break;
            case 0x2431: WidowControl = p.B != 0; break;
            case 0x2416: InTable = p.B != 0; break;
            case 0x2417: Ttp = p.B != 0; break;
            case 0x6649: Itap = Math.Max(0, p.I); break;
            case 0x664A: Itap = Math.Max(0, Itap + p.I); break; // sprmPDtap
            case 0x244B: InnerCell = p.B != 0; break;
            case 0x244C: InnerTtp = p.B != 0; break;
            case 0x460B: Ilfo = p.S; break;
            case 0x260A: Ilvl = p.B; break;
            case 0x2640: OutLvl = p.B; break;
            case 0x2441: BiDi = p.B != 0; break;
            case 0x246D: ContextualSpacing = p.B != 0; break;
            case 0x240C: NoLineNumb = p.B != 0; break;
            case 0x242A: NoAutoHyph = p.B != 0; break;
            case 0x442D:
                {
                    int v = p.U, back = (v >> 5) & 0x1F, pat = (v >> 10) & 0x3F;
                    ShdFill = pat == 0 && back > 0 && back < Word.Ico.Length ? Word.IcoToCv(back) : null;
                }
                break;
            case 0xC64D:
                if (p.Length >= 10)
                {
                    var o = p.Operand;
                    uint back = (uint)(o[4] | (o[5] << 8) | (o[6] << 16) | (o[7] << 24));
                    int pat = o[8] | (o[9] << 8);
                    ShdFill = pat == 0 && (back >> 24) != 0xFF ? back : null;
                }
                break;
            case 0x6424: BrcTop = Brc.From80(p.Operand); break;
            case 0x6425: BrcLeft = Brc.From80(p.Operand); break;
            case 0x6426: BrcBottom = Brc.From80(p.Operand); break;
            case 0x6427: BrcRight = Brc.From80(p.Operand); break;
            case 0xC64E: BrcTop = Brc.From(p.Operand); break;
            case 0xC64F: BrcLeft = Brc.From(p.Operand); break;
            case 0xC650: BrcBottom = Brc.From(p.Operand); break;
            case 0xC651: BrcRight = Brc.From(p.Operand); break;
            case 0xC60D: Tabs(p.Operand, papx: true); break;
            case 0xC615: Tabs(p.Operand, papx: false); break;
            case 0xC63F:
                if (p.Length >= 7 && p.Operand[0] != 0)
                    PropRMark = new RMark(p.Operand[1] | (p.Operand[2] << 8), (uint)(p.Operand[3] | (p.Operand[4] << 8) | (p.Operand[5] << 16) | (p.Operand[6] << 24)));
                break;
        }
    }

    /// <summary>sprmPChgTabsPapx / sprmPChgTabs: tab positions to delete, then to add with their alignment and leader.</summary>
    private void Tabs(ReadOnlySpan<byte> o, bool papx)
    {
        int pos = 0;
        if (pos >= o.Length) return;
        int cDel = o[pos++];
        for (int i = 0; i < cDel && pos + 2 <= o.Length; i++, pos += 2) TabsDel.Add((short)(o[pos] | (o[pos + 1] << 8)));
        if (!papx) pos += cDel * 2; // rgdxaClose
        if (pos >= o.Length) return;
        int cAdd = o[pos++];
        int tbd = pos + cAdd * 2;
        for (int i = 0; i < cAdd && pos + 2 <= o.Length; i++, pos += 2)
        {
            int at = (short)(o[pos] | (o[pos + 1] << 8));
            int t = tbd + i < o.Length ? o[tbd + i] : 0;
            TabsAdd.Add((at, t & 7, (t >> 3) & 7));
        }
    }
}

/// <summary>A border: style, width in eighths of a point, colour (COLORREF, or null for auto), spacing in points.</summary>
internal readonly record struct Brc(int Type, int Width8, uint? Cv, int Space)
{
    public static Brc? From80(ReadOnlySpan<byte> o)
    {
        if (o.Length < 4) return null;
        if (o[0] == 0xFF && o[1] == 0xFF && o[2] == 0xFF && o[3] == 0xFF) return null; // brcNil
        int ico = o[2];
        return new Brc(o[1], o[0], ico > 0 && ico < Word.Ico.Length ? Word.IcoToCv(ico) : null, o[3] & 0x1F);
    }

    public static Brc? From(ReadOnlySpan<byte> o)
    {
        if (o.Length < 8) return null;
        uint cv = (uint)(o[0] | (o[1] << 8) | (o[2] << 16) | (o[3] << 24));
        if (cv == 0xFFFFFFFF && o[4] == 0xFF && o[5] == 0xFF) return null;
        return new Brc(o[5], o[4], (cv >> 24) == 0xFF ? null : cv, o[6] & 0x1F);
    }
}

/// <summary>Word's fixed tables: the 17 colour indexes (ico) and highlight names.</summary>
internal static class Word
{
    public static readonly string?[] Ico = { null, "000000", "0000FF", "00FFFF", "00FF00", "FF00FF", "FF0000", "FFFF00", "FFFFFF",
        "000080", "008080", "008000", "800080", "800000", "808000", "808080", "C0C0C0" };

    public static readonly string?[] HighlightNames = { null, "black", "blue", "cyan", "green", "magenta", "red", "yellow", "white",
        "darkBlue", "darkCyan", "darkGreen", "darkMagenta", "darkRed", "darkYellow", "darkGray", "lightGray" };

    /// <summary>A COLORREF (0x00BBGGRR) for an ico.</summary>
    public static uint IcoToCv(int ico)
    {
        var hex = Ico[ico]!;
        uint r = Convert.ToUInt32(hex[..2], 16), g = Convert.ToUInt32(hex[2..4], 16), b = Convert.ToUInt32(hex[4..], 16);
        return r | (g << 8) | (b << 16);
    }

    /// <summary>A COLORREF as "RRGGBB"; null for auto (0xFF in the top byte).</summary>
    public static string? Hex(uint cv) => (cv >> 24) == 0xFF ? null : $"{cv & 0xFF:X2}{(cv >> 8) & 0xFF:X2}{(cv >> 16) & 0xFF:X2}";

    /// <summary>A DTTM (MS-DOC 2.9.68) as a date; null when it is zero or not a valid date.</summary>
    public static DateTime? Date(uint dttm)
    {
        if (dttm == 0) return null;
        int min = (int)(dttm & 0x3F), hr = (int)((dttm >> 6) & 0x1F), dom = (int)((dttm >> 11) & 0x1F), mon = (int)((dttm >> 16) & 0xF), yr = (int)((dttm >> 20) & 0x1FF) + 1900;
        if (mon < 1 || mon > 12 || dom < 1 || dom > DateTime.DaysInMonth(yr, mon) || hr > 23 || min > 59) return null;
        return new DateTime(yr, mon, dom, hr, min, 0, DateTimeKind.Unspecified);
    }
}

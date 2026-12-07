using System;
using System.Collections.Generic;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy.Internal;

internal sealed partial class DocBuilder
{
    // ---- Character formatting -----------------------------------------------------------------------

    private readonly Dictionary<(int, int), Chp> _styleChp = new();

    /// <summary>The effective toggles of a paragraph style and a character style together (Word XORs them).</summary>
    private Chp StyleToggles(int paraIstd, int charIstd)
    {
        if (_styleChp.TryGetValue((paraIstd, charIstd), out var known)) return known;
        var para = ChainToggles(paraIstd);
        var chr = charIstd > 0 ? ChainToggles(charIstd) : new Chp();
        var c = new Chp
        {
            Bold = X(para.Bold, chr.Bold), Italic = X(para.Italic, chr.Italic), Strike = X(para.Strike, chr.Strike),
            Outline = X(para.Outline, chr.Outline), Shadow = X(para.Shadow, chr.Shadow), SmallCaps = X(para.SmallCaps, chr.SmallCaps),
            Caps = X(para.Caps, chr.Caps), Vanish = X(para.Vanish, chr.Vanish), BoldBi = X(para.BoldBi, chr.BoldBi), ItalicBi = X(para.ItalicBi, chr.ItalicBi),
            DStrike = X(para.DStrike, chr.DStrike), Emboss = X(para.Emboss, chr.Emboss), Imprint = X(para.Imprint, chr.Imprint),
        };
        _styleChp[(paraIstd, charIstd)] = c;
        return c;

        static Toggle? X(Toggle? a, Toggle? b) => ((a == Toggle.On) ^ (b == Toggle.On)) ? Toggle.On : Toggle.Off;
    }

    /// <summary>A style chain's toggles, from its root: on and off set the value, "not style" flips it.</summary>
    private Chp ChainToggles(int istd)
    {
        var chain = new List<Std>();
        var seen = new HashSet<int>();
        for (var s = _f.Styles.Get(istd); s is not null && seen.Add(s.Istd) && chain.Count < 64; s = s.IstdBase == StyleSheet.IstdNil ? null : _f.Styles.Get(s.IstdBase))
            chain.Add(s);
        var v = new Chp { Bold = Toggle.Off, Italic = Toggle.Off, Strike = Toggle.Off, Outline = Toggle.Off, Shadow = Toggle.Off, SmallCaps = Toggle.Off,
            Caps = Toggle.Off, Vanish = Toggle.Off, BoldBi = Toggle.Off, ItalicBi = Toggle.Off, DStrike = Toggle.Off, Emboss = Toggle.Off, Imprint = Toggle.Off };
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            var c = new Chp();
            c.Apply(Sprms.Parse(chain[i].Chpx));
            v.Bold = T(v.Bold, c.Bold); v.Italic = T(v.Italic, c.Italic); v.Strike = T(v.Strike, c.Strike); v.Outline = T(v.Outline, c.Outline);
            v.Shadow = T(v.Shadow, c.Shadow); v.SmallCaps = T(v.SmallCaps, c.SmallCaps); v.Caps = T(v.Caps, c.Caps); v.Vanish = T(v.Vanish, c.Vanish);
            v.BoldBi = T(v.BoldBi, c.BoldBi); v.ItalicBi = T(v.ItalicBi, c.ItalicBi); v.DStrike = T(v.DStrike, c.DStrike);
            v.Emboss = T(v.Emboss, c.Emboss); v.Imprint = T(v.Imprint, c.Imprint);
        }
        return v;

        static Toggle? T(Toggle? cur, Toggle? set) => set switch
        {
            Toggle.On => Toggle.On,
            Toggle.Off => Toggle.Off,
            Toggle.NotStyle => cur == Toggle.On ? Toggle.Off : Toggle.On,
            _ => cur,
        };
    }

    /// <summary>
    /// Direct character formatting as a Docs format. Toggles are made absolute against the styles' value (0x80 is the
    /// style's, 0x81 its opposite); a toggle that ends off where a style has it on is written as explicitly off.
    /// </summary>
    private TextFormat ToFormat(Chp c, Chp? styles)
    {
        bool? Tog(Toggle? t, Toggle? style)
        {
            if (t is null) return null;
            bool s = style == Toggle.On;
            return t switch { Toggle.On => true, Toggle.Off => false, Toggle.AsStyle => s, Toggle.NotStyle => !s, _ => (int)t.Value != 0 };
        }
        bool? bold = Tog(c.Bold, styles?.Bold), italic = Tog(c.Italic, styles?.Italic), strike = Tog(c.Strike, styles?.Strike);
        var off = RunToggles.None;
        if (bold == false && styles?.Bold == Toggle.On) off |= RunToggles.Bold;
        if (italic == false && styles?.Italic == Toggle.On) off |= RunToggles.Italic;
        if (strike == false && styles?.Strike == Toggle.On) off |= RunToggles.Strikethrough;
        // Colour: COLORREF (sprmCCv) before the index (sprmCIco); either one's "auto" is written as auto, so it overrides a style's colour.
        string? color = c.Cv is uint cv ? Word.Hex(cv) ?? "auto" : c.Ico is int ico ? (ico > 0 && ico < Word.Ico.Length ? Word.Ico[ico] : "auto") : null;
        var (underline, ustyle) = Underline(c.Kul);
        return new TextFormat
        {
            AsciiFont = _f.Styles.Font(c.FtcAscii),
            HighAnsiFont = _f.Styles.Font(c.FtcOther),
            EastAsiaFont = _f.Styles.Font(c.FtcFE),
            ComplexScriptFont = _f.Styles.Font(c.FtcBi),
            Bold = bold == true,
            Italic = italic == true,
            Strikethrough = strike == true,
            ExplicitlyOff = off,
            DoubleStrikethrough = Tog(c.DStrike, styles?.DStrike),
            BoldComplexScript = Tog(c.BoldBi, styles?.BoldBi),
            ItalicComplexScript = Tog(c.ItalicBi, styles?.ItalicBi),
            Outline = Tog(c.Outline, styles?.Outline),
            Shadow = Tog(c.Shadow, styles?.Shadow),
            SmallCaps = Tog(c.SmallCaps, styles?.SmallCaps),
            Caps = Tog(c.Caps, styles?.Caps),
            Hidden = Tog(c.Vanish, styles?.Vanish),
            Emboss = Tog(c.Emboss, styles?.Emboss),
            Imprint = Tog(c.Imprint, styles?.Imprint),
            SizePt = c.Hps is int hps && hps > 0 ? Math.Clamp(hps / 2.0, 1, 1638) : 0,
            SizeComplexScriptPt = c.HpsBi is int hb && hb > 0 ? Math.Clamp(hb / 2.0, 1, 1638) : 0,
            ColorHex = color,
            Underline = underline,
            UnderlineStyle = ustyle,
            UnderlineColorHex = c.KulColor is uint kc ? Word.Hex(kc) : null,
            VerticalPosition = c.Iss switch { 1 => VerticalTextPosition.Superscript, 2 => VerticalTextPosition.Subscript, 0 => VerticalTextPosition.Baseline, _ => null },
            BaselineShiftPt = c.HpsPos is int hp && hp != 0 ? Math.Clamp(hp / 2.0, -1584, 1584) : null,
            CharacterSpacingPt = c.DxaSpace is int ds ? Math.Clamp(ds / 20.0, -1584, 1584) : null,
            Highlight = c.Highlight is int hl && hl > 0 && hl < Word.HighlightNames.Length ? Word.HighlightNames[hl] : null,
            HorizontalScalePercent = c.CharScale is int cs && cs != 100 && cs > 0 ? Math.Clamp(cs, 1, 600) : null,
            ShadingHex = c.ShdFill is uint sf ? Word.Hex(sf) : null,
            Language = Lcid.Tag(c.Lid),
            EastAsiaLanguage = Lcid.Tag(c.LidFE),
            ComplexScriptLanguage = Lcid.Tag(c.LidBi),
            NoProof = c.NoProof,
            RightToLeft = c.Rtl,
            ComplexScript = c.ComplexScripts,
        };
    }

    private static (bool Single, UnderlineStyle? Style) Underline(int? kul) => kul switch
    {
        null => (false, null),
        0 => (false, UnderlineStyle.None),
        1 => (true, null),
        2 => (false, UnderlineStyle.Words),
        3 => (false, UnderlineStyle.Double),
        4 => (false, UnderlineStyle.Dotted),
        6 => (false, UnderlineStyle.Thick),
        7 => (false, UnderlineStyle.Dash),
        9 => (false, UnderlineStyle.DotDash),
        10 => (false, UnderlineStyle.DotDotDash),
        11 => (false, UnderlineStyle.Wave),
        20 => (false, UnderlineStyle.DottedHeavy),
        23 => (false, UnderlineStyle.DashedHeavy),
        25 => (false, UnderlineStyle.DashDotHeavy),
        26 => (false, UnderlineStyle.DashDotDotHeavy),
        27 => (false, UnderlineStyle.WavyHeavy),
        39 => (false, UnderlineStyle.DashLong),
        43 => (false, UnderlineStyle.WavyDouble),
        55 => (false, UnderlineStyle.DashLongHeavy),
        _ => (true, null),
    };

    // ---- Paragraph formatting -----------------------------------------------------------------------

    /// <summary>Direct paragraph formatting (and a style's own) into a Docs format.</summary>
    private static void ApplyPap(Pap p, ParagraphFormat f)
    {
        int? jc = p.Jc;
        if (jc is null && p.Jc80 is int j80)
            jc = p.BiDi == true ? j80 switch { 0 => 2, 2 => 0, _ => j80 } : j80; // sprmPJc80 is visual: swapped in right-to-left paragraphs
        if (jc is int a)
            f.Alignment = a switch { 1 => ParagraphAlignment.Center, 2 => ParagraphAlignment.Right, 3 => ParagraphAlignment.Justify, 4 => ParagraphAlignment.Distribute, >= 5 and <= 9 => ParagraphAlignment.Justify, _ => ParagraphAlignment.Left };
        if (p.DxaLeft is int l) f.IndentLeftPt = Tw(l);
        if (p.DxaRight is int r) f.IndentRightPt = Tw(r);
        if (p.DxaLeft1 is int fl)
        {
            if (fl >= 0) { f.FirstLineIndentPt = Tw(fl); f.HangingIndentPt = null; }
            else { f.HangingIndentPt = Tw(-fl); f.FirstLineIndentPt = null; }
        }
        if (p.DyaBefore is int b) f.SpaceBeforePt = TwPos(b);
        if (p.DyaAfter is int af) f.SpaceAfterPt = TwPos(af);
        if (p.BeforeAuto is bool ba) f.SpaceBeforeAuto = ba;
        if (p.AfterAuto is bool aa) f.SpaceAfterAuto = aa;
        if (p.Line is { } ln)
        {
            if (ln.Mult) f.LineSpacing = LineSpacing.Multiple(Math.Clamp(Math.Abs(ln.Line) / 240.0, 0.06, 132));
            else if (ln.Line > 0) f.LineSpacing = LineSpacing.AtLeast(TwPos(ln.Line));
            else if (ln.Line < 0) f.LineSpacing = LineSpacing.Exactly(TwPos(-ln.Line));
        }
        if (p.Keep is bool k) f.KeepLinesTogether = k;
        if (p.KeepFollow is bool kf) f.KeepWithNext = kf;
        if (p.PageBreakBefore is bool pb) f.StartOnNewPage = pb;
        if (p.WidowControl is bool w) f.WidowControl = w;
        if (p.BiDi is bool bd) f.RightToLeft = bd;
        if (p.ContextualSpacing is bool cs) f.ContextualSpacing = cs;
        if (p.NoLineNumb is bool nl) f.SuppressLineNumbers = nl;
        if (p.NoAutoHyph is bool nh) f.SuppressAutoHyphens = nh;
        if (p.OutLvl is int ol) f.OutlineLevel = ol is >= 0 and <= 8 ? ol : null;
        if (p.ShdFill is uint fill && Word.Hex(fill) is { } hex) f.Shading = new Shading { FillHex = hex };
        if (p.BrcTop is not null || p.BrcBottom is not null || p.BrcLeft is not null || p.BrcRight is not null)
            f.Borders = new ParagraphBorders { Top = Border(p.BrcTop), Bottom = Border(p.BrcBottom), Left = Border(p.BrcLeft), Right = Border(p.BrcRight) };
        foreach (var d in p.TabsDel) f.TabStops.Add(new TabStop(TwPos(d), TabAlignment.Clear));
        foreach (var (pos, tjc, tlc) in p.TabsAdd)
            f.TabStops.Add(new TabStop(TwPos(pos),
                tjc switch { 1 => TabAlignment.Center, 2 => TabAlignment.Right, 3 => TabAlignment.Decimal, 4 => TabAlignment.Bar, _ => TabAlignment.Left },
                tlc switch { 1 => TabLeader.Dot, 2 => TabLeader.Hyphen, 3 => TabLeader.Underscore, 4 => TabLeader.Heavy, 5 => TabLeader.MiddleDot, _ => TabLeader.None }));
    }

    internal static BorderSpec? Border(Brc? b)
    {
        if (b is not { } brc) return null;
        if (brc.Type is 0 or 0xFF) return new BorderSpec { Style = BorderStyle.None, WidthPt = 0 };
        var style = brc.Type switch
        {
            2 => BorderStyle.Thick, 3 => BorderStyle.Double, 6 => BorderStyle.Dotted, 7 => BorderStyle.Dashed, 8 => BorderStyle.DotDash,
            9 => BorderStyle.DotDotDash, 10 => BorderStyle.Triple, 11 => BorderStyle.ThinThickSmallGap, 12 => BorderStyle.ThickThinSmallGap,
            13 => BorderStyle.ThinThickThinSmallGap, 14 => BorderStyle.ThinThickMediumGap, 15 => BorderStyle.ThickThinMediumGap,
            16 => BorderStyle.ThinThickThinMediumGap, 17 => BorderStyle.ThinThickLargeGap, 18 => BorderStyle.ThickThinLargeGap,
            19 => BorderStyle.ThinThickThinLargeGap, 20 => BorderStyle.Wave, 21 => BorderStyle.DoubleWave, 22 => BorderStyle.DashSmallGap,
            23 => BorderStyle.DashDotStroked, 24 => BorderStyle.ThreeDEmboss, 25 => BorderStyle.ThreeDEngrave, 26 => BorderStyle.Outset, 27 => BorderStyle.Inset,
            _ => BorderStyle.Single,
        };
        return new BorderSpec { Style = style, WidthPt = Math.Clamp(brc.Width8 / 8.0, 0.25, 12), ColorHex = brc.Cv is uint cv ? Word.Hex(cv) : null };
    }

    /// <summary>Twips to points within Word's range (22 inches either way).</summary>
    internal static double Tw(int twips) => Math.Clamp(twips, -31680, 31680) / 20.0;
    internal static double TwPos(int twips) => Math.Clamp(twips, 0, 31680) / 20.0;
}

/// <summary>Windows language ids to BCP 47 tags, for the languages Word writes most; others are left unset.</summary>
internal static class Lcid
{
    private static readonly Dictionary<int, string> Tags = new()
    {
        [0x0401] = "ar-SA", [0x0402] = "bg-BG", [0x0403] = "ca-ES", [0x0404] = "zh-TW", [0x0405] = "cs-CZ", [0x0406] = "da-DK", [0x0407] = "de-DE",
        [0x0408] = "el-GR", [0x0409] = "en-US", [0x040A] = "es-ES", [0x040B] = "fi-FI", [0x040C] = "fr-FR", [0x040D] = "he-IL", [0x040E] = "hu-HU",
        [0x040F] = "is-IS", [0x0410] = "it-IT", [0x0411] = "ja-JP", [0x0412] = "ko-KR", [0x0413] = "nl-NL", [0x0414] = "nb-NO", [0x0415] = "pl-PL",
        [0x0416] = "pt-BR", [0x0418] = "ro-RO", [0x0419] = "ru-RU", [0x041A] = "hr-HR", [0x041B] = "sk-SK", [0x041D] = "sv-SE", [0x041E] = "th-TH",
        [0x041F] = "tr-TR", [0x0420] = "ur-PK", [0x0421] = "id-ID", [0x0422] = "uk-UA", [0x0424] = "sl-SI", [0x0425] = "et-EE", [0x0426] = "lv-LV",
        [0x0427] = "lt-LT", [0x0429] = "fa-IR", [0x042A] = "vi-VN", [0x0439] = "hi-IN", [0x0445] = "bn-IN", [0x0446] = "pa-IN", [0x0447] = "gu-IN",
        [0x0448] = "or-IN", [0x0449] = "ta-IN", [0x044A] = "te-IN", [0x044B] = "kn-IN", [0x044C] = "ml-IN", [0x044E] = "mr-IN", [0x0804] = "zh-CN",
        [0x0807] = "de-CH", [0x0809] = "en-GB", [0x080A] = "es-MX", [0x080C] = "fr-BE", [0x0816] = "pt-PT", [0x0C07] = "de-AT", [0x0C09] = "en-AU",
        [0x0C0A] = "es-ES", [0x0C0C] = "fr-CA", [0x1009] = "en-CA", [0x1409] = "en-NZ", [0x1809] = "en-IE", [0x4009] = "en-IN",
    };

    public static string? Tag(int? lid) => lid is int l && Tags.TryGetValue(l, out var t) ? t : null;
}

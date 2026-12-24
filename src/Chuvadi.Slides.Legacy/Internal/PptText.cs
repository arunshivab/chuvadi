using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Chuvadi.Slides.Legacy.Internal;

/// <summary>A colour as .ppt text stores it ([MS-PPT] §2.12.2 ColorIndexStruct): RGB, or an index 0–7 into the slide's
/// colour scheme.</summary>
internal readonly record struct PptColor(byte R, byte G, byte B, int SchemeIndex)
{
    public static PptColor? Read(ReadOnlySpan<byte> b)
    {
        if (b.Length < 4) return null;
        byte index = b[3];
        if (index == 0xFE) return new PptColor(b[0], b[1], b[2], -1);
        if (index <= 7) return new PptColor(0, 0, 0, index);
        return null;
    }
}

/// <summary>Paragraph formatting ([MS-PPT] §2.9.18 TextPFException); null fields are not set at this level.</summary>
/// <summary>TextPFException9 ([MS-PPT] §2.9.65): a picture bullet and automatic numbering.</summary>
internal sealed class Pf9
{
    public int? BulletBlip;
    public bool? HasAutoNumber;
    /// <summary>TextAutoNumberSchemeEnum (§2.13.31) and startNum.</summary>
    public int? Scheme, StartAt;

    /// <summary>This, with what it does not say taken from <paramref name="basis"/> (a scheme and its start go together).</summary>
    public Pf9 Over(Pf9? basis)
    {
        if (basis is null) return this;
        bool own = Scheme is not null;
        return new Pf9
        {
            BulletBlip = BulletBlip ?? basis.BulletBlip,
            HasAutoNumber = HasAutoNumber ?? basis.HasAutoNumber,
            Scheme = own ? Scheme : basis.Scheme,
            StartAt = own ? StartAt : basis.StartAt,
        };
    }

    /// <summary>The ECMA-376 ST_TextAutonumberScheme name of a TextAutoNumberSchemeEnum value (the two lists name
    /// the same schemes in the same order), or null for a value neither defines.</summary>
    public static string? SchemeName(int v) => v switch
    {
        0x00 => "alphaLcPeriod", 0x01 => "alphaUcPeriod", 0x02 => "arabicParenR", 0x03 => "arabicPeriod",
        0x04 => "romanLcParenBoth", 0x05 => "romanLcParenR", 0x06 => "romanLcPeriod", 0x07 => "romanUcPeriod",
        0x08 => "alphaLcParenBoth", 0x09 => "alphaLcParenR", 0x0A => "alphaUcParenBoth", 0x0B => "alphaUcParenR",
        0x0C => "arabicParenBoth", 0x0D => "arabicPlain", 0x0E => "romanUcParenBoth", 0x0F => "romanUcParenR",
        0x10 => "ea1ChsPlain", 0x11 => "ea1ChsPeriod", 0x12 => "circleNumDbPlain", 0x13 => "circleNumWdWhitePlain",
        0x14 => "circleNumWdBlackPlain", 0x15 => "ea1ChtPlain", 0x16 => "ea1ChtPeriod", 0x17 => "arabic1Minus",
        0x18 => "arabic2Minus", 0x19 => "hebrew2Minus", 0x1A => "ea1JpnKorPlain", 0x1B => "ea1JpnKorPeriod",
        0x1C => "arabicDbPlain", 0x1D => "arabicDbPeriod", 0x1E => "thaiAlphaPeriod", 0x1F => "thaiAlphaParenR",
        0x20 => "thaiAlphaParenBoth", 0x21 => "thaiNumPeriod", 0x22 => "thaiNumParenR", 0x23 => "thaiNumParenBoth",
        0x24 => "hindiAlphaPeriod", 0x25 => "hindiNumPeriod", 0x26 => "ea1JpnChsDbPeriod", 0x27 => "hindiNumParenR",
        0x28 => "hindiAlpha1Period",
        _ => null,
    };
}

internal sealed class Pf
{
    public bool? HasBullet, BulletHasFont, BulletHasColor, BulletHasSize;
    public char? BulletChar;
    public int? BulletFont;
    public int? BulletSize;
    public PptColor? BulletColor;
    public int? Align;
    public int? LineSpacing, SpaceBefore, SpaceAfter;
    public int? LeftMargin, Indent;
    public List<(int Position, int Type)>? Tabs;
    public int? TextDirection;
    /// <summary>1.2.0: TextPFException.fontAlign ([MS-PPT] §2.9.20), as stored; carried as stored (the number) in TextParagraph.FontAlignment.</summary>
    public int? FontAlign;

    /// <summary>This level over <paramref name="basis"/>: each field from here when set, else from the basis.</summary>
    public Pf Over(Pf? basis)
    {
        if (basis is null) return this;
        return new Pf
        {
            HasBullet = HasBullet ?? basis.HasBullet,
            BulletHasFont = BulletHasFont ?? basis.BulletHasFont,
            BulletHasColor = BulletHasColor ?? basis.BulletHasColor,
            BulletHasSize = BulletHasSize ?? basis.BulletHasSize,
            BulletChar = BulletChar ?? basis.BulletChar,
            BulletFont = BulletFont ?? basis.BulletFont,
            BulletSize = BulletSize ?? basis.BulletSize,
            BulletColor = BulletColor ?? basis.BulletColor,
            Align = Align ?? basis.Align,
            LineSpacing = LineSpacing ?? basis.LineSpacing,
            SpaceBefore = SpaceBefore ?? basis.SpaceBefore,
            SpaceAfter = SpaceAfter ?? basis.SpaceAfter,
            LeftMargin = LeftMargin ?? basis.LeftMargin,
            Indent = Indent ?? basis.Indent,
            Tabs = Tabs ?? basis.Tabs,
            TextDirection = TextDirection ?? basis.TextDirection,
            FontAlign = FontAlign ?? basis.FontAlign,
        };
    }
}

/// <summary>Character formatting ([MS-PPT] §2.9.4 TextCFException); null fields are not set at this level.</summary>
internal sealed class Cf
{
    public bool? Bold, Italic, Underline, Shadow, Emboss;
    public int? Font, EastAsianFont, SymbolFont, ComplexFont;
    public int? Size;
    public PptColor? Color;
    public int? Position;
    /// <summary>fontStyle.pp9rt ([MS-PPT] §2.9.16 CFStyle, bits 10-13): which StyleTextProp9 item applies to this run
    /// (§2.9.67). Not inherited: a run that does not give it has 0.</summary>
    public int Pp9rt;

    public Cf Over(Cf? basis)
    {
        if (basis is null) return this;
        return new Cf
        {
            Bold = Bold ?? basis.Bold,
            Italic = Italic ?? basis.Italic,
            Underline = Underline ?? basis.Underline,
            Shadow = Shadow ?? basis.Shadow,
            Emboss = Emboss ?? basis.Emboss,
            Font = Font ?? basis.Font,
            EastAsianFont = EastAsianFont ?? basis.EastAsianFont,
            SymbolFont = SymbolFont ?? basis.SymbolFont,
            ComplexFont = ComplexFont ?? basis.ComplexFont,
            Size = Size ?? basis.Size,
            Color = Color ?? basis.Color,
            Position = Position ?? basis.Position,
        };
    }
}

/// <summary>
/// Readers for the .ppt formatting structures. Each reader is given the record body and a position, returns the
/// position after the structure, and never reads past the body: a structure that does not fit ends with what was read.
/// </summary>
internal static class PptFormat
{
    private sealed class Cursor
    {
        public readonly byte[] B;
        public int P;
        public readonly int End;
        public bool Ok = true;

        public Cursor(byte[] b, int p, int end)
        {
            B = b;
            P = p;
            End = end;
        }

        public int U16()
        {
            if (P + 2 > End) { Ok = false; P = End; return 0; }
            int v = BinaryPrimitives.ReadUInt16LittleEndian(B.AsSpan(P));
            P += 2;
            return v;
        }

        public int I16()
        {
            if (P + 2 > End) { Ok = false; P = End; return 0; }
            int v = BinaryPrimitives.ReadInt16LittleEndian(B.AsSpan(P));
            P += 2;
            return v;
        }

        public uint U32()
        {
            if (P + 4 > End) { Ok = false; P = End; return 0; }
            uint v = BinaryPrimitives.ReadUInt32LittleEndian(B.AsSpan(P));
            P += 4;
            return v;
        }

        public PptColor? Color()
        {
            if (P + 4 > End) { Ok = false; P = End; return null; }
            PptColor? c = PptColor.Read(B.AsSpan(P, 4));
            P += 4;
            return c;
        }
    }

    /// <summary>TextPFException at <paramref name="p"/>.</summary>
    public static Pf ReadPf(byte[] b, ref int p, int end)
    {
        var c = new Cursor(b, p, end);
        var pf = new Pf();
        uint m = c.U32();
        bool Bit(int i) => (m & (1u << i)) != 0;
        if (Bit(0) || Bit(1) || Bit(2) || Bit(3))
        {
            int flags = c.U16();
            if (Bit(0)) pf.HasBullet = (flags & 1) != 0;
            if (Bit(1)) pf.BulletHasFont = (flags & 2) != 0;
            if (Bit(2)) pf.BulletHasColor = (flags & 4) != 0;
            if (Bit(3)) pf.BulletHasSize = (flags & 8) != 0;
        }
        if (Bit(7)) pf.BulletChar = (char)c.U16();
        if (Bit(4)) pf.BulletFont = c.U16();
        if (Bit(6)) pf.BulletSize = c.I16();
        if (Bit(5)) pf.BulletColor = c.Color();
        if (Bit(11)) pf.Align = c.U16();
        if (Bit(12)) pf.LineSpacing = c.I16();
        if (Bit(13)) pf.SpaceBefore = c.I16();
        if (Bit(14)) pf.SpaceAfter = c.I16();
        if (Bit(8)) pf.LeftMargin = c.I16();
        if (Bit(10)) pf.Indent = c.I16();
        if (Bit(15)) c.I16();                         // defaultTabSize
        if (Bit(20))
        {
            int n = c.U16();
            var tabs = new List<(int, int)>();
            for (int i = 0; i < n && c.Ok; i++)
            {
                int pos = c.I16();
                int type = c.U16();
                if (c.Ok) tabs.Add((pos, type));
            }
            pf.Tabs = tabs;
        }
        if (Bit(16)) pf.FontAlign = c.U16();          // fontAlign (1.2.0: kept, then reported)
        if (Bit(17) || Bit(18) || Bit(19)) c.U16();   // wrapFlags
        if (Bit(21)) pf.TextDirection = c.U16();
        p = c.P;
        return pf;
    }

    /// <summary>TextCFException at <paramref name="p"/>.</summary>
    public static Cf ReadCf(byte[] b, ref int p, int end)
    {
        var c = new Cursor(b, p, end);
        var cf = new Cf();
        uint m = c.U32();
        bool Bit(int i) => (m & (1u << i)) != 0;
        if (Bit(0) || Bit(1) || Bit(2) || Bit(4) || Bit(5) || Bit(7) || Bit(9) || (m & 0x3C00) != 0)
        {
            int style = c.U16();
            cf.Pp9rt = (style >> 10) & 0xF;
            if (Bit(0)) cf.Bold = (style & 1) != 0;
            if (Bit(1)) cf.Italic = (style & 2) != 0;
            if (Bit(2)) cf.Underline = (style & 4) != 0;
            if (Bit(4)) cf.Shadow = (style & 0x10) != 0;
            if (Bit(9)) cf.Emboss = (style & 0x200) != 0;
        }
        if (Bit(16)) cf.Font = c.U16();
        if (Bit(21)) cf.EastAsianFont = c.U16();
        if (Bit(22)) c.U16();                         // ansiFontRef
        if (Bit(23)) cf.SymbolFont = c.U16();
        if (Bit(17)) cf.Size = c.U16();
        if (Bit(18)) cf.Color = c.Color();
        if (Bit(19)) cf.Position = c.I16();
        if (Bit(20)) c.U32();                         // pp10ext
        if (Bit(24)) c.U16();                         // newEAFontRef
        if (Bit(25)) cf.ComplexFont = c.U16();
        if (Bit(26)) c.U32();                         // pp11ext
        p = c.P;
        return cf;
    }

    /// <summary>
    /// StyleTextPropAtom ([MS-PPT] §2.9.44): paragraph runs then character runs, each with a character count, covering
    /// the text and its final paragraph mark. Counts are clamped to what remains.
    /// </summary>
    /// <summary>
    /// The items of a StyleTextProp9Atom ([MS-PPT] §2.9.67, §2.9.68): for each, its TextPFException9 (§2.9.65), with
    /// the TextCFException9 (§2.9.17) and TextSIException (§2.9.32) that follow it skipped by their masks. The array
    /// ends at the record's end, or at the first item whose masks give no length (smart tags, which §2.9.68 forbids
    /// here), so damage cuts the list rather than misreading it.
    /// </summary>
    public static List<Pf9> ReadStyleTextProp9(byte[] b, int start, int end)
    {
        var items = new List<Pf9>();
        var c = new Cursor(b, start, end);
        while (c.P + 12 <= end)
        {
            Pf9 pf9 = ReadPf9(c);
            SkipCf9(c);
            uint sm = c.U32();
            if ((sm & 0x0200) != 0) break;
            if ((sm & 0x0001) != 0) c.U16();
            if ((sm & 0x0002) != 0) c.U16();
            if ((sm & 0x0004) != 0) c.U16();
            if ((sm & 0x0040) != 0) c.U16();
            if ((sm & 0x0020) != 0) c.U32();
            if (!c.Ok) break;
            items.Add(pf9);
        }
        return items;
    }

    /// <summary>TextPFException9 ([MS-PPT] §2.9.65; PFMasks bits 23 to 25, §2.9.20).</summary>
    private static Pf9 ReadPf9(Cursor c)
    {
        uint pm = c.U32();
        var pf9 = new Pf9();
        if ((pm & 0x00800000) != 0) pf9.BulletBlip = c.U16();
        if ((pm & 0x02000000) != 0) pf9.HasAutoNumber = (short)c.U16() != 0;
        if ((pm & 0x01000000) != 0) { pf9.Scheme = c.U16(); pf9.StartAt = (short)c.U16(); }
        return pf9;
    }

    /// <summary>TextCFException9 ([MS-PPT] §2.9.17): its masks, and pp10runid when masks.pp10ext (bit 20) is set.</summary>
    private static void SkipCf9(Cursor c)
    {
        if ((c.U32() & 0x00100000) != 0) c.U32();
    }

    /// <summary>
    /// A TextMasterStyle9Atom ([MS-PPT] §2.9.37): cLevels (at most 5) TextMasterStyle9Level structures (§2.9.38), each a
    /// TextPFException9 and a TextCFException9, for indent levels 0 to cLevels - 1. A level cut short by damage, and
    /// those after it, are left out.
    /// </summary>
    public static Pf9?[] ReadMasterStyle9(byte[] b, int start, int end)
    {
        var levels = new Pf9?[5];
        var c = new Cursor(b, start, end);
        int count = Math.Min(c.U16(), 5);
        for (int i = 0; i < count && c.Ok; i++)
        {
            Pf9 pf9 = ReadPf9(c);
            SkipCf9(c);
            if (c.Ok) levels[i] = pf9;
        }
        return levels;
    }

    public static (List<(int Count, int Level, Pf Pf)> Paragraphs, List<(int Count, Cf Cf)> Characters) ReadStyleTextProp(
        byte[] b, int start, int end, int textLength)
    {
        var paras = new List<(int, int, Pf)>();
        var chars = new List<(int, Cf)>();
        int p = start;
        int remaining = textLength + 1;
        while (remaining > 0 && p + 6 <= end)
        {
            int count = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p)), (uint)remaining);
            int level = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p + 4));
            p += 6;
            int before = p;
            Pf pf = ReadPf(b, ref p, end);
            if (p == before || count <= 0) break;
            paras.Add((count, Math.Min(level, 8), pf));
            remaining -= count;
        }
        remaining = textLength + 1;
        while (remaining > 0 && p + 4 <= end)
        {
            int count = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p)), (uint)remaining);
            p += 4;
            int before = p;
            Cf cf = ReadCf(b, ref p, end);
            if (p == before || count <= 0) break;
            chars.Add((count, cf));
            remaining -= count;
        }
        return (paras, chars);
    }

    /// <summary>
    /// TextMasterStyleAtom ([MS-PPT] §2.9.36): up to five levels of (paragraph, character) formatting; for text types 5
    /// and above each level is preceded by its level number.
    /// </summary>
    public static List<(Pf Pf, Cf Cf)> ReadMasterStyle(byte[] b, int start, int end, int textType)
    {
        var levels = new List<(Pf, Cf)>();
        int p = start;
        if (p + 2 > end) return levels;
        int count = Math.Min((int)BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p)), 5);
        p += 2;
        for (int i = 0; i < count && p < end; i++)
        {
            if (textType >= 5) p += 2;
            if (p >= end) break;
            Pf pf = ReadPf(b, ref p, end);
            Cf cf = ReadCf(b, ref p, end);
            levels.Add((pf, cf));
        }
        return levels;
    }
}

using System;
using System.Collections.Generic;
using System.Xml.Linq;

namespace Chuvadi.Slides.Internal.Pptx;

/// <summary>A theme (ECMA-376 §20.1.6): its colour scheme, font scheme and format scheme.</summary>
internal sealed class Theme
{
    /// <summary>dk1, lt1, dk2, lt2, accent1–6, hlink, folHlink → the scheme's colour element.</summary>
    public Dictionary<string, XElement> Colors { get; } = new(StringComparer.Ordinal);
    public string? MajorLatin, MajorEastAsian, MajorComplex, MinorLatin, MinorEastAsian, MinorComplex;
    public List<XElement> FillStyles { get; } = new();
    public List<XElement> LineStyles { get; } = new();
    public List<XElement> BackgroundFillStyles { get; } = new();
    public List<XElement> EffectStyles { get; } = new();

    public static readonly Theme Empty = new();

    public static Theme Read(XDocument? doc)
    {
        var t = new Theme();
        XElement? themeElements = X.Kid(doc?.Root, "themeElements");
        if (themeElements is null) return t;
        foreach (XElement c in X.Kids(X.Kid(themeElements, "clrScheme")))
        {
            XElement? color = FirstElement(c);
            if (color is not null) t.Colors[c.Name.LocalName] = color;
        }
        XElement? fonts = X.Kid(themeElements, "fontScheme");
        XElement? major = X.Kid(fonts, "majorFont"), minor = X.Kid(fonts, "minorFont");
        t.MajorLatin = Face(X.Kid(major, "latin"));
        t.MajorEastAsian = Face(X.Kid(major, "ea"));
        t.MajorComplex = Face(X.Kid(major, "cs"));
        t.MinorLatin = Face(X.Kid(minor, "latin"));
        t.MinorEastAsian = Face(X.Kid(minor, "ea"));
        t.MinorComplex = Face(X.Kid(minor, "cs"));
        XElement? fmt = X.Kid(themeElements, "fmtScheme");
        t.FillStyles.AddRange(X.Kids(X.Kid(fmt, "fillStyleLst")));
        t.LineStyles.AddRange(X.Kids(X.Kid(fmt, "lnStyleLst")));
        t.BackgroundFillStyles.AddRange(X.Kids(X.Kid(fmt, "bgFillStyleLst")));
        t.EffectStyles.AddRange(X.Kids(X.Kid(fmt, "effectStyleLst")));
        return t;
    }

    private static string? Face(XElement? e)
    {
        string? f = X.A(e, "typeface");
        return string.IsNullOrEmpty(f) ? null : f;
    }

    private static XElement? FirstElement(XElement e)
    {
        foreach (XElement c in X.Kids(e)) return c;
        return null;
    }

    /// <summary>Resolves a theme font reference ("+mj-lt", "+mn-ea"...) to the theme's typeface; other names as stored.</summary>
    public string? Font(string? typeface)
    {
        if (typeface is null || typeface.Length != 6 || typeface[0] != '+') return typeface;
        return typeface switch
        {
            "+mj-lt" => MajorLatin,
            "+mj-ea" => MajorEastAsian,
            "+mj-cs" => MajorComplex,
            "+mn-lt" => MinorLatin,
            "+mn-ea" => MinorEastAsian,
            "+mn-cs" => MinorComplex,
            _ => typeface,
        };
    }
}

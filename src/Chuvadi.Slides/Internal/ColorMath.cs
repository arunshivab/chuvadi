using System;
using System.Collections.Generic;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// A colour being resolved: sRGB components 0–1 and alpha 0–1, with the DrawingML colour transforms of ECMA-376 Part 1
/// §20.1.2.3 applied in the order stored. Luminance, saturation and hue work in HSL, as the standard defines them.
/// Where the standard leaves the arithmetic open (tint, shade, gamma), the choice is recorded in FORMAT-NOTES.md:
/// tint and shade are applied to linear (scRGB) components, as the standard's scRGB colour model suggests. This is to
/// be checked against real decks (build-notes point 5).
/// </summary>
internal struct ColorMath
{
    public double R, G, B, A;

    public ColorMath(double r, double g, double b, double a = 1)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    public static ColorMath FromBytes(byte r, byte g, byte b) => new(r / 255.0, g / 255.0, b / 255.0);

    /// <summary>Applies one transform; <paramref name="v"/> is in thousandths of a percent (or 60,000ths of a degree for hue).
    /// Unknown names are ignored.</summary>
    public void Apply(string name, int v)
    {
        double f = v / 100000.0;
        switch (name)
        {
            case "alpha": A = Clamp(f); break;
            case "alphaMod": A = Clamp(A * f); break;
            case "alphaOff": A = Clamp(A + f); break;
            case "red": R = Clamp(ToSrgb(f)); break;
            case "green": G = Clamp(ToSrgb(f)); break;
            case "blue": B = Clamp(ToSrgb(f)); break;
            case "redMod": R = Clamp(ToSrgb(ToLinear(R) * f)); break;
            case "greenMod": G = Clamp(ToSrgb(ToLinear(G) * f)); break;
            case "blueMod": B = Clamp(ToSrgb(ToLinear(B) * f)); break;
            case "redOff": R = Clamp(ToSrgb(ToLinear(R) + f)); break;
            case "greenOff": G = Clamp(ToSrgb(ToLinear(G) + f)); break;
            case "blueOff": B = Clamp(ToSrgb(ToLinear(B) + f)); break;
            case "tint":
                R = ToSrgb(1 - (1 - ToLinear(R)) * Clamp(f));
                G = ToSrgb(1 - (1 - ToLinear(G)) * Clamp(f));
                B = ToSrgb(1 - (1 - ToLinear(B)) * Clamp(f));
                break;
            case "shade":
                R = ToSrgb(ToLinear(R) * Clamp(f));
                G = ToSrgb(ToLinear(G) * Clamp(f));
                B = ToSrgb(ToLinear(B) * Clamp(f));
                break;
            case "comp": Hsl(h => h + 180, s => s, l => l); break;
            case "inv": R = 1 - R; G = 1 - G; B = 1 - B; break;
            case "gray":
            {
                double y = 0.2126 * ToLinear(R) + 0.7152 * ToLinear(G) + 0.0722 * ToLinear(B);
                R = G = B = ToSrgb(y);
                break;
            }
            case "gamma": R = ToSrgb(R); G = ToSrgb(G); B = ToSrgb(B); break;
            case "invGamma": R = ToLinear(R); G = ToLinear(G); B = ToLinear(B); break;
            case "hue": Hsl(_ => v / 60000.0, s => s, l => l); break;
            case "hueMod": Hsl(h => h * f, s => s, l => l); break;
            case "hueOff": Hsl(h => h + v / 60000.0, s => s, l => l); break;
            case "sat": Hsl(h => h, _ => f, l => l); break;
            case "satMod": Hsl(h => h, s => s * f, l => l); break;
            case "satOff": Hsl(h => h, s => s + f, l => l); break;
            case "lum": Hsl(h => h, s => s, _ => f); break;
            case "lumMod": Hsl(h => h, s => s, l => l * f); break;
            case "lumOff": Hsl(h => h, s => s, l => l + f); break;
        }
    }

    public byte Rb => ToByte(R);
    public byte Gb => ToByte(G);
    public byte Bb => ToByte(B);
    public byte Ab => ToByte(A);

    private void Hsl(Func<double, double> fh, Func<double, double> fs, Func<double, double> fl)
    {
        RgbToHsl(R, G, B, out double h, out double s, out double l);
        h = fh(h) % 360;
        if (h < 0) h += 360;
        s = Clamp(fs(s));
        l = Clamp(fl(l));
        HslToRgb(h, s, l, out R, out G, out B);
    }

    public static void RgbToHsl(double r, double g, double b, out double h, out double s, out double l)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        l = (max + min) / 2;
        double d = max - min;
        if (d < 1e-12)
        {
            h = 0;
            s = 0;
            return;
        }
        s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        if (max == r) h = ((g - b) / d + (g < b ? 6 : 0)) * 60;
        else if (max == g) h = ((b - r) / d + 2) * 60;
        else h = ((r - g) / d + 4) * 60;
    }

    public static void HslToRgb(double h, double s, double l, out double r, out double g, out double b)
    {
        if (s <= 0)
        {
            r = g = b = l;
            return;
        }
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
        double p = 2 * l - q;
        double hk = h / 360;
        r = Hue(p, q, hk + 1.0 / 3);
        g = Hue(p, q, hk);
        b = Hue(p, q, hk - 1.0 / 3);
    }

    private static double Hue(double p, double q, double t)
    {
        if (t < 0) t += 1;
        if (t > 1) t -= 1;
        if (t < 1.0 / 6) return p + (q - p) * 6 * t;
        if (t < 0.5) return q;
        if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
        return p;
    }

    public static double ToLinear(double c)
        => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    public static double ToSrgb(double c)
    {
        c = Clamp(c);
        return c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;
    }

    private static double Clamp(double v) => double.IsNaN(v) ? 0 : Math.Clamp(v, 0, 1);

    private static byte ToByte(double v) => (byte)Math.Round(Clamp(v) * 255 + 1e-9, MidpointRounding.AwayFromZero);

    public SlideColor ToSlideColor(ColorSource source, string? scheme, string? stored, IReadOnlyList<ColorTransform> transforms)
        => new(Rb, Gb, Bb, Ab, source, scheme, stored, transforms);
}

/// <summary>The named colours of ECMA-376 ST_PresetColorVal (§20.1.10.47), which are the CSS/X11 colour names.</summary>
internal static class PresetColors
{
    public static bool TryGet(string name, out int rgb)
    {
        if (Table.TryGetValue(name, out rgb)) return true;
        // Strict and older files use the "dk"/"lt"/"med" prefixed spellings for some names.
        string alt = name.StartsWith("dk", StringComparison.Ordinal) ? "dark" + name[2..]
            : name.StartsWith("lt", StringComparison.Ordinal) ? "light" + name[2..]
            : name.StartsWith("med", StringComparison.Ordinal) && !name.StartsWith("medium", StringComparison.Ordinal) ? "medium" + name[3..]
            : name;
        return Table.TryGetValue(alt, out rgb);
    }

    private static readonly Dictionary<string, int> Table = new(StringComparer.OrdinalIgnoreCase)
    {
        ["aliceBlue"] = 0xF0F8FF, ["antiqueWhite"] = 0xFAEBD7, ["aqua"] = 0x00FFFF, ["aquamarine"] = 0x7FFFD4,
        ["azure"] = 0xF0FFFF, ["beige"] = 0xF5F5DC, ["bisque"] = 0xFFE4C4, ["black"] = 0x000000,
        ["blanchedAlmond"] = 0xFFEBCD, ["blue"] = 0x0000FF, ["blueViolet"] = 0x8A2BE2, ["brown"] = 0xA52A2A,
        ["burlyWood"] = 0xDEB887, ["cadetBlue"] = 0x5F9EA0, ["chartreuse"] = 0x7FFF00, ["chocolate"] = 0xD2691E,
        ["coral"] = 0xFF7F50, ["cornflowerBlue"] = 0x6495ED, ["cornsilk"] = 0xFFF8DC, ["crimson"] = 0xDC143C,
        ["cyan"] = 0x00FFFF, ["darkBlue"] = 0x00008B, ["darkCyan"] = 0x008B8B, ["darkGoldenrod"] = 0xB8860B,
        ["darkGray"] = 0xA9A9A9, ["darkGrey"] = 0xA9A9A9, ["darkGreen"] = 0x006400, ["darkKhaki"] = 0xBDB76B,
        ["darkMagenta"] = 0x8B008B, ["darkOliveGreen"] = 0x556B2F, ["darkOrange"] = 0xFF8C00, ["darkOrchid"] = 0x9932CC,
        ["darkRed"] = 0x8B0000, ["darkSalmon"] = 0xE9967A, ["darkSeaGreen"] = 0x8FBC8F, ["darkSlateBlue"] = 0x483D8B,
        ["darkSlateGray"] = 0x2F4F4F, ["darkSlateGrey"] = 0x2F4F4F, ["darkTurquoise"] = 0x00CED1, ["darkViolet"] = 0x9400D3,
        ["deepPink"] = 0xFF1493, ["deepSkyBlue"] = 0x00BFFF, ["dimGray"] = 0x696969, ["dimGrey"] = 0x696969,
        ["dodgerBlue"] = 0x1E90FF, ["firebrick"] = 0xB22222, ["floralWhite"] = 0xFFFAF0, ["forestGreen"] = 0x228B22,
        ["fuchsia"] = 0xFF00FF, ["gainsboro"] = 0xDCDCDC, ["ghostWhite"] = 0xF8F8FF, ["gold"] = 0xFFD700,
        ["goldenrod"] = 0xDAA520, ["gray"] = 0x808080, ["grey"] = 0x808080, ["green"] = 0x008000,
        ["greenYellow"] = 0xADFF2F, ["honeydew"] = 0xF0FFF0, ["hotPink"] = 0xFF69B4, ["indianRed"] = 0xCD5C5C,
        ["indigo"] = 0x4B0082, ["ivory"] = 0xFFFFF0, ["khaki"] = 0xF0E68C, ["lavender"] = 0xE6E6FA,
        ["lavenderBlush"] = 0xFFF0F5, ["lawnGreen"] = 0x7CFC00, ["lemonChiffon"] = 0xFFFACD, ["lightBlue"] = 0xADD8E6,
        ["lightCoral"] = 0xF08080, ["lightCyan"] = 0xE0FFFF, ["lightGoldenrodYellow"] = 0xFAFAD2, ["lightGray"] = 0xD3D3D3,
        ["lightGrey"] = 0xD3D3D3, ["lightGreen"] = 0x90EE90, ["lightPink"] = 0xFFB6C1, ["lightSalmon"] = 0xFFA07A,
        ["lightSeaGreen"] = 0x20B2AA, ["lightSkyBlue"] = 0x87CEFA, ["lightSlateGray"] = 0x778899, ["lightSlateGrey"] = 0x778899,
        ["lightSteelBlue"] = 0xB0C4DE, ["lightYellow"] = 0xFFFFE0, ["lime"] = 0x00FF00, ["limeGreen"] = 0x32CD32,
        ["linen"] = 0xFAF0E6, ["magenta"] = 0xFF00FF, ["maroon"] = 0x800000, ["mediumAquamarine"] = 0x66CDAA,
        ["mediumBlue"] = 0x0000CD, ["mediumOrchid"] = 0xBA55D3, ["mediumPurple"] = 0x9370DB, ["mediumSeaGreen"] = 0x3CB371,
        ["mediumSlateBlue"] = 0x7B68EE, ["mediumSpringGreen"] = 0x00FA9A, ["mediumTurquoise"] = 0x48D1CC,
        ["mediumVioletRed"] = 0xC71585, ["midnightBlue"] = 0x191970, ["mintCream"] = 0xF5FFFA, ["mistyRose"] = 0xFFE4E1,
        ["moccasin"] = 0xFFE4B5, ["navajoWhite"] = 0xFFDEAD, ["navy"] = 0x000080, ["oldLace"] = 0xFDF5E6,
        ["olive"] = 0x808000, ["oliveDrab"] = 0x6B8E23, ["orange"] = 0xFFA500, ["orangeRed"] = 0xFF4500,
        ["orchid"] = 0xDA70D6, ["paleGoldenrod"] = 0xEEE8AA, ["paleGreen"] = 0x98FB98, ["paleTurquoise"] = 0xAFEEEE,
        ["paleVioletRed"] = 0xDB7093, ["papayaWhip"] = 0xFFEFD5, ["peachPuff"] = 0xFFDAB9, ["peru"] = 0xCD853F,
        ["pink"] = 0xFFC0CB, ["plum"] = 0xDDA0DD, ["powderBlue"] = 0xB0E0E6, ["purple"] = 0x800080,
        ["red"] = 0xFF0000, ["rosyBrown"] = 0xBC8F8F, ["royalBlue"] = 0x4169E1, ["saddleBrown"] = 0x8B4513,
        ["salmon"] = 0xFA8072, ["sandyBrown"] = 0xF4A460, ["seaGreen"] = 0x2E8B57, ["seaShell"] = 0xFFF5EE,
        ["sienna"] = 0xA0522D, ["silver"] = 0xC0C0C0, ["skyBlue"] = 0x87CEEB, ["slateBlue"] = 0x6A5ACD,
        ["slateGray"] = 0x708090, ["slateGrey"] = 0x708090, ["snow"] = 0xFFFAFA, ["springGreen"] = 0x00FF7F,
        ["steelBlue"] = 0x4682B4, ["tan"] = 0xD2B48C, ["teal"] = 0x008080, ["thistle"] = 0xD8BFD8,
        ["tomato"] = 0xFF6347, ["turquoise"] = 0x40E0D0, ["violet"] = 0xEE82EE, ["wheat"] = 0xF5DEB3,
        ["white"] = 0xFFFFFF, ["whiteSmoke"] = 0xF5F5F5, ["yellow"] = 0xFFFF00, ["yellowGreen"] = 0x9ACD32,
    };
}

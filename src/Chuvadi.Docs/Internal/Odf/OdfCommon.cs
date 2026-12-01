using System;
using System.Globalization;
using System.Xml.Linq;

namespace Chuvadi.Docs.Internal.Odf;

/// <summary>The OpenDocument namespaces the .odt reader uses (ODF 1.2 and 1.3, Part 3).</summary>
internal static class OdfNs
{
    public static readonly XNamespace Office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    public static readonly XNamespace Style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    public static readonly XNamespace Text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    public static readonly XNamespace Table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    public static readonly XNamespace Draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    public static readonly XNamespace Fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    public static readonly XNamespace Svg = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";
    public static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";
    public static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    public static readonly XNamespace Meta = "urn:oasis:names:tc:opendocument:xmlns:meta:1.0";
    public static readonly XNamespace Manifest = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    public static readonly XNamespace Config = "urn:oasis:names:tc:opendocument:xmlns:config:1.0";
    public static readonly XNamespace Xml = XNamespace.Xml;
    public static readonly XNamespace LoExt = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";

    /// <summary>A short, stable key for a property attribute: "fo:font-size", "style:font-name", …</summary>
    public static string Key(XName name)
    {
        var ns = name.Namespace;
        string p = ns == Fo ? "fo" : ns == Style ? "style" : ns == Text ? "text" : ns == Table ? "table" : ns == Draw ? "draw"
            : ns == Svg ? "svg" : ns == LoExt ? "loext" : ns == XNamespace.None ? "" : "x";
        return p.Length == 0 ? name.LocalName : p + ":" + name.LocalName;
    }
}

/// <summary>Lengths, percentages and colours as ODF writes them.</summary>
internal static class OdfValues
{
    /// <summary>The largest length kept, in points either way: 22 inches, Word's own page limit.</summary>
    public const double MaxPt = 1584;

    /// <summary>A length ("2.5cm", "12pt", "0.5in", "3mm", "1pc", "10px") in points, clamped to ±<see cref="MaxPt"/>; null when it is not one.</summary>
    public static double? Length(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var s = value.Trim();
        int i = s.Length;
        while (i > 0 && char.IsLetter(s[i - 1])) i--;
        string unit = s[i..].ToLowerInvariant();
        if (!double.TryParse(s.AsSpan(0, i), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || !double.IsFinite(n)) return null;
        double pt = unit switch
        {
            "pt" => n,
            "cm" => n * 72 / 2.54,
            "mm" => n * 72 / 25.4,
            "in" or "inch" => n * 72,
            "pc" => n * 12,
            "px" => n * 0.75,
            _ => double.NaN, // includes "": a bare number is not a valid ODF length
        };
        if (double.IsNaN(pt)) return null; // a bare number or an unknown unit is not a length
        return Math.Clamp(pt, -MaxPt, MaxPt);
    }

    /// <summary>A percentage ("150%") as a fraction (1.5); null when it is not one.</summary>
    public static double? Percent(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var s = value.Trim();
        if (!s.EndsWith('%')) return null;
        if (!double.TryParse(s.AsSpan(0, s.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || !double.IsFinite(n)) return null;
        return n / 100.0;
    }

    /// <summary>"#rrggbb" as "RRGGBB"; null for "transparent" or anything else.</summary>
    public static string? Color(string? value)
    {
        if (value is null) return null;
        var s = value.Trim();
        if (s.Length == 7 && s[0] == '#')
        {
            foreach (var c in s.AsSpan(1)) if (!Uri.IsHexDigit(c)) return null;
            return s[1..].ToUpperInvariant();
        }
        if (s.Length == 4 && s[0] == '#') // #rgb, as CSS
        {
            foreach (var c in s.AsSpan(1)) if (!Uri.IsHexDigit(c)) return null;
            return string.Concat(s[1], s[1], s[2], s[2], s[3], s[3]).ToUpperInvariant();
        }
        return null;
    }

    public static int? Int(string? value)
        => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    public static bool? Bool(string? value) => value switch { "true" => true, "false" => false, _ => null };
}

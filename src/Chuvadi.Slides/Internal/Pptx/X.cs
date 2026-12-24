using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;

namespace Chuvadi.Slides.Internal.Pptx;

/// <summary>
/// XML helpers for PresentationML and DrawingML. Elements are matched by local name, so the Transitional and Strict
/// namespaces of ECMA-376 are read alike. Markup-compatibility blocks (mc:AlternateContent, ECMA-376 Part 3 §10.2)
/// are expanded as they are met: a Choice is taken only when every namespace it requires is one this reader
/// understands; otherwise the Fallback is.
/// </summary>
internal static class X
{
    public const string McNs = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    public const string RelNsTransitional = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string RelNsStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships";

    /// <summary>The namespaces whose content this reader understands (Transitional and Strict PresentationML and
    /// DrawingML, and relationships). A Choice requiring anything else (a14 maths, p14 extensions...) is skipped in
    /// favour of its Fallback.</summary>
    private static readonly HashSet<string> Understood = new(StringComparer.Ordinal)
    {
        "http://schemas.openxmlformats.org/presentationml/2006/main",
        "http://schemas.openxmlformats.org/drawingml/2006/main",
        "http://schemas.openxmlformats.org/drawingml/2006/picture",
        "http://schemas.openxmlformats.org/drawingml/2006/diagram",
        RelNsTransitional,
        "http://purl.oclc.org/ooxml/presentationml/main",
        "http://purl.oclc.org/ooxml/drawingml/main",
        "http://purl.oclc.org/ooxml/drawingml/picture",
        RelNsStrict,
    };

    /// <summary>The child elements, with markup-compatibility blocks expanded.</summary>
    public static IEnumerable<XElement> Kids(XElement? e)
    {
        if (e is null) yield break;
        foreach (XElement c in e.Elements())
        {
            if (c.Name.NamespaceName == McNs && c.Name.LocalName == "AlternateContent")
            {
                XElement? chosen = Choose(c);
                if (chosen is null)
                {
                    // rev3 (audit F-4): a block with no understood Choice and no Fallback is skipped, and said so.
                    ReadContext.Current?.WarnOnce(SlidesWarningFeatures.UnknownContent, SlidesWarningCode.ContentNotDrawn,
                        "Content that needs an extension this reader does not support (" + Requires(c) + "), with no fallback, is not shown.",
                        null, null, "mc:" + Requires(c));
                    continue;
                }
                foreach (XElement k in Kids(chosen)) yield return k;
            }
            else
            {
                yield return c;
            }
        }
    }

    private static XElement? Choose(XElement ac)
    {
        foreach (XElement choice in ac.Elements())
        {
            if (choice.Name.LocalName == "Choice")
            {
                string? req = (string?)choice.Attribute("Requires");
                if (req is not null && AllUnderstood(choice, req)) return choice;
            }
            else if (choice.Name.LocalName == "Fallback")
            {
                return choice;
            }
        }
        return null;
    }

    private static string Requires(XElement ac)
    {
        foreach (XElement choice in ac.Elements())
            if (choice.Name.LocalName == "Choice" && (string?)choice.Attribute("Requires") is string r) return r;
        return "unknown";
    }

    private static bool AllUnderstood(XElement scope, string requires)
    {
        foreach (string prefix in requires.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            XNamespace? ns = scope.GetNamespaceOfPrefix(prefix);
            if (ns is null || !Understood.Contains(ns.NamespaceName)) return false;
        }
        return true;
    }

    /// <summary>The first child (MC expanded) with the local name, or null.</summary>
    public static XElement? Kid(XElement? e, string local)
    {
        if (e is null) return null;
        foreach (XElement c in Kids(e)) if (c.Name.LocalName == local) return c;
        return null;
    }

    /// <summary>The children (MC expanded) with the local name.</summary>
    public static IEnumerable<XElement> KidsNamed(XElement? e, string local)
    {
        foreach (XElement c in Kids(e)) if (c.Name.LocalName == local) yield return c;
    }

    /// <summary>Follows a path of local names, first match at each step.</summary>
    public static XElement? Path(XElement? e, params string[] locals)
    {
        foreach (string l in locals)
        {
            e = Kid(e, l);
            if (e is null) return null;
        }
        return e;
    }

    /// <summary>An unqualified attribute's value, or null.</summary>
    public static string? A(XElement? e, string name) => e?.Attribute(name)?.Value;

    /// <summary>The r:id-style attribute (relationships namespace, Transitional or Strict), or null.</summary>
    public static string? R(XElement? e, string local)
    {
        if (e is null) return null;
        return e.Attribute(XName.Get(local, RelNsTransitional))?.Value ?? e.Attribute(XName.Get(local, RelNsStrict))?.Value;
    }

    public static long? Long(XElement? e, string name)
    {
        string? s = A(e, name);
        if (s is null) return null;
        return long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long v) ? v : null;
    }

    public static int? Int(XElement? e, string name)
    {
        string? s = A(e, name);
        if (s is null) return null;
        return int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) ? v : null;
    }

    public static double? Double(XElement? e, string name)
    {
        string? s = A(e, name);
        if (s is null) return null;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;
    }

    /// <summary>xsd:boolean: "1"/"true" and "0"/"false"; null when absent or unreadable.</summary>
    public static bool? Bool(XElement? e, string name)
    {
        string? s = A(e, name);
        return s switch
        {
            "1" or "true" or "on" => true,
            "0" or "false" or "off" => false,
            _ => null,
        };
    }

    /// <summary>
    /// ST_Percentage and ST_PositiveFixedPercentage: either thousandths of a percent ("50000") or, in Strict files, a
    /// percentage string ("50%"). Returns the value in thousandths of a percent.
    /// </summary>
    public static int? Pct(XElement? e, string name)
    {
        string? s = A(e, name);
        if (s is null) return null;
        if (s.EndsWith('%'))
        {
            return double.TryParse(s.AsSpan(0, s.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double p)
                && double.IsFinite(p) ? (int)Math.Clamp(Math.Round(p * 1000), int.MinValue, int.MaxValue) : null;
        }
        return int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) ? v : null;
    }

    /// <summary>
    /// ST_Coordinate (EMU): an integer, or in Strict files a universal measure ("1in", "2.5cm", "12pt"...).
    /// Values are clamped to ±2^40 EMU (about 30 km), far beyond any slide, so arithmetic on them cannot overflow.
    /// </summary>
    public static long? Emu(XElement? e, string name)
    {
        string? s = A(e, name);
        if (s is null) return null;
        long? v = ParseEmu(s);
        return v is long x ? ReadContext.StoredInRange(x, -MaxCoordinate, MaxCoordinate, "A coordinate (" + name + ")") : null;
    }

    public const long MaxCoordinate = 1L << 40;

    public static long? ParseEmu(string s)
    {
        if (long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long v)) return v;
        return Units.ParseLength(s);
    }

    /// <summary>Angles: 60,000ths of a degree → degrees.</summary>
    public static double? Angle(XElement? e, string name) => Long(e, name) is long v ? v / 60000.0 : null;
}

/// <summary>Length strings with units (ODF lengths, ECMA-376 Strict universal measures) to EMU.</summary>
internal static class Units
{
    /// <summary>"2.54cm" → 914400. Units: in, cm, mm, pt, pc, pi, px, emu, and none (EMU). Null when unreadable.</summary>
    public static long? ParseLength(string s)
    {
        s = s.Trim();
        int i = s.Length;
        while (i > 0 && char.IsLetter(s[i - 1])) i--;
        string num = s[..i];
        string unit = s[i..].ToLowerInvariant();
        if (!decimal.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal d)) return null;
        decimal per = unit switch
        {
            "" or "emu" => 1m,
            "in" => 914400m,
            "cm" => 360000m,
            "mm" => 36000m,
            "pt" => 12700m,
            "pc" or "pi" => 152400m,
            "px" => 9525m,
            _ => -1m,
        };
        if (per < 0) return null;
        try
        {
            decimal emu = Math.Round(d * per, MidpointRounding.AwayFromZero);
            if (emu > X.MaxCoordinate) return ReadContext.StoredInRange(long.MaxValue, -X.MaxCoordinate, X.MaxCoordinate, "A length (" + s + ")");
            if (emu < -X.MaxCoordinate) return ReadContext.StoredInRange(long.MinValue, -X.MaxCoordinate, X.MaxCoordinate, "A length (" + s + ")");
            return (long)emu;
        }
        catch (OverflowException)
        {
            return ReadContext.StoredInRange(d < 0 ? long.MinValue : long.MaxValue, -X.MaxCoordinate, X.MaxCoordinate, "A length (" + s + ")");
        }
    }
}

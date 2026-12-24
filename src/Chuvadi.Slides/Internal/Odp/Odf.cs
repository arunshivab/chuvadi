using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;

namespace Chuvadi.Slides.Internal.Odp;

/// <summary>OpenDocument namespaces (ODF 1.3 Part 3 §2) and attribute helpers.</summary>
internal static class Odf
{
    public static readonly XNamespace Office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    public static readonly XNamespace Style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    public static readonly XNamespace Text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    public static readonly XNamespace Table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    public static readonly XNamespace Draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    public static readonly XNamespace Fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    public static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";
    public static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    public static readonly XNamespace Meta = "urn:oasis:names:tc:opendocument:xmlns:meta:1.0";
    public static readonly XNamespace Presentation = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";
    public static readonly XNamespace Svg = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";
    public static readonly XNamespace Manifest = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    public static readonly XNamespace Smil = "urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0";
    public static readonly XNamespace Dr3d = "urn:oasis:names:tc:opendocument:xmlns:dr3d:1.0";
    public static readonly XNamespace Anim = "urn:oasis:names:tc:opendocument:xmlns:animation:1.0";
    /// <summary>LibreOffice's extension namespaces, as its files declare them (rev3, audit F-1 and F-2).</summary>
    public static readonly XNamespace OfficeOoo = "http://openoffice.org/2009/office";
    public static readonly XNamespace DrawOoo = "http://openoffice.org/2010/draw";
    /// <summary>LibreOffice's extension namespace, as real files declare it; its properties are reported, not read (r4).</summary>
    public static readonly XNamespace LoExt = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";

    public static string? A(XElement? e, XNamespace ns, string local) => e?.Attribute(ns + local)?.Value;

    public static long? Length(XElement? e, XNamespace ns, string local)
    {
        string? s = A(e, ns, local);
        return s is null ? null : Pptx.Units.ParseLength(s) is long v ? ReadContext.StoredInRange(v, -Pptx.X.MaxCoordinate, Pptx.X.MaxCoordinate, "A length (" + local + ")") : null;
    }

    /// <summary>"50%" → 50; null when not a percentage.</summary>
    public static double? Percent(string? s)
    {
        if (s is null || !s.EndsWith('%')) return null;
        return double.TryParse(s.AsSpan(0, s.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;
    }

    public static double? Number(string? s)
        => s is not null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;

    /// <summary>An ODF angle ("45", "45deg", "0.78rad", "50grad"; ODF 1.2 drawings wrote tenths of a degree for
    /// draw:angle, which the caller handles) → degrees.</summary>
    public static double? Angle(string? s)
    {
        if (s is null) return null;
        s = s.Trim();
        double f = 1;
        if (s.EndsWith("deg", StringComparison.Ordinal)) s = s[..^3];
        else if (s.EndsWith("grad", StringComparison.Ordinal)) { s = s[..^4]; f = 0.9; }
        else if (s.EndsWith("rad", StringComparison.Ordinal)) { s = s[..^3]; f = 180 / Math.PI; }
        return Number(s) is double v ? v * f : null;
    }

    /// <summary>"#rrggbb" → colour; null when unreadable.</summary>
    public static SlideColor? Color(string? s, double opacityPercent = 100)
    {
        if (s is null || s.Length != 7 || s[0] != '#') return null;
        if (!int.TryParse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)) return null;
        byte a = (byte)Math.Round(ReadContext.StoredInRange((long)Math.Round(opacityPercent), 0, 100, "An opacity") * 2.55);
        return new SlideColor((byte)(v >> 16), (byte)(v >> 8), (byte)v, a, ColorSource.Rgb, null, s, SlideColor.NoTransforms);
    }
}

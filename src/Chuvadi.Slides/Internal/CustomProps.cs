using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// 1.2.0: user-defined document properties as stored. The value's text is always kept; the parsed value
/// is null when the text does not parse (reported). Nothing is trimmed or normalised.
/// </summary>
internal static class CustomProps
{
    /// <summary>
    /// A .pptx custom property (ECMA-376 Part 1 §22.3.2.2: fmtid and pid required, name and linkTarget optional, one
    /// child in the File Properties Variant Type namespace, §22.4).
    /// </summary>
    public static CustomProperty FromPptx(XElement property, ReadContext ctx, string part)
    {
        string? name = (string?)property.Attribute("name");
        string? link = (string?)property.Attribute("linkTarget");
        XElement? v = null;
        foreach (XElement e in property.Elements()) { v = e; break; }
        if (v is null)
        {
            Report(ctx, part, name, "has no value");
            return new CustomProperty(name, CustomPropertyType.Other, null, null, null) { LinkTarget = link };
        }
        string type = v.Name.LocalName;
        string text = v.Value;
        (CustomPropertyType kind, object? value) = type switch
        {
            "lpwstr" or "lpstr" or "bstr" => (CustomPropertyType.Text, text),
            "i1" or "i2" or "i4" or "i8" or "int" or "ui1" or "ui2" or "ui4" or "ui8" or "uint"
                => (CustomPropertyType.Integer, long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l) ? l : null),
            "r4" or "r8" or "decimal"
                => (CustomPropertyType.Real, double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : null),
            "bool" => (CustomPropertyType.Boolean, Bool(text)),
            "filetime" or "date" => (CustomPropertyType.DateTime, When(text)),
            "blob" or "oblob" or "stream" or "ostream" or "storage" or "ostorage" or "vstream" => (CustomPropertyType.Binary, Bytes(text, ctx)),
            _ => (CustomPropertyType.Other, null),
        };
        if (value is null) Report(ctx, part, name, kind == CustomPropertyType.Other ? $"has a type this library does not map ({type})" : $"could not be read as {type}");
        return new CustomProperty(name, kind, value, type, text) { LinkTarget = link };
    }

    /// <summary>
    /// An .odp <c>meta:user-defined</c> (ODF 1.3 Part 3 §4.3.3; §19.338 value types boolean, date, float, time, string,
    /// default string).
    /// </summary>
    public static CustomProperty FromOdf(XElement userDefined, XNamespace meta, ReadContext ctx, string part)
    {
        string? name = (string?)userDefined.Attribute(meta + "name");
        string? type = (string?)userDefined.Attribute(meta + "value-type");
        string text = userDefined.Value;
        (CustomPropertyType kind, object? value) = type switch
        {
            null or "string" => (CustomPropertyType.Text, text),
            "float" => (CustomPropertyType.Real, double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : null),
            "boolean" => (CustomPropertyType.Boolean, Bool(text)),
            "date" => (CustomPropertyType.DateTime, When(text)),
            "time" => (CustomPropertyType.Duration, Duration(text)),
            _ => (CustomPropertyType.Other, null),
        };
        if (value is null) Report(ctx, part, name, kind == CustomPropertyType.Other ? $"has a type this library does not map ({type})" : $"could not be read as {type}");
        return new CustomProperty(name, kind, value, type, text);
    }

    /// <summary>Keeps the first <see cref="SlidesReadOptions.MaxCustomProperties"/> and reports the rest.</summary>
    public static bool Room(List<CustomProperty> list, ReadContext ctx, string part)
    {
        if (ctx.Options.MaxCustomProperties is int max && list.Count >= max)
        {
            ctx.WarnOnce(SlidesWarningFeatures.DocumentProperty, SlidesWarningCode.ContentNotDrawn,
                $"More than {max} {Plural.Noun(max, "user-defined property", "user-defined properties")}; the rest are not kept (SlidesReadOptions.MaxCustomProperties).", null, part, "limit");
            return false;
        }
        return true;
    }

    private static void Report(ReadContext ctx, string part, string? name, string what)
        => ctx.WarnOnce(SlidesWarningFeatures.DocumentProperty, SlidesWarningCode.ContentNotDrawn,
            $"The user-defined property \"{name}\" {what}; its stored text is kept.", null, part, "custom:" + name);

    private static object? Bool(string s) => s switch { "true" or "1" => true, "false" or "0" => false, _ => null };

    /// <summary>A DateTimeOffset when the text gives a zone, otherwise a DateTime of unspecified kind.</summary>
    private static object? When(string s)
    {
        bool zoned = s.EndsWith('Z') || (s.Length > 6 && (s[^6] == '+' || s[^6] == '-') && s[^3] == ':');
        if (zoned)
            return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset o) ? o : null;
        return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d) ? DateTime.SpecifyKind(d, DateTimeKind.Unspecified) : null;
    }

    private static object? Duration(string s)
    {
        try { return XmlConvert.ToTimeSpan(s); }
        catch (FormatException) { return null; }
        catch (OverflowException) { return null; }
    }

    private static object? Bytes(string base64, ReadContext ctx)
    {
        long max = ctx.Options.MaxImageBytes ?? long.MaxValue;
        if ((long)base64.Length / 4 * 3 > max) return null;
        try { return (ReadOnlyMemory<byte>)Convert.FromBase64String(base64); }
        catch (FormatException) { return null; }
    }
}

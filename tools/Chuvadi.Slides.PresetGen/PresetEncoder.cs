using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Chuvadi.Slides.PresetGen;

/// <summary>
/// Reads ECMA-376 Part 1's presetShapeDefinitions.xml and writes each preset in the compact text form that
/// src/Chuvadi.Slides/Internal/Geometry/PresetCodec.cs decodes. Each child of the root element is one preset, named by
/// its element name (ST_ShapeType). Its children are those of a:custGeom (§20.1.9.8): avLst, gdLst, ahLst, cxnLst, rect
/// and pathLst. Elements are matched by local name, so the namespace the file uses does not matter. ahLst and cxnLst
/// are not written, because the library's model has no handles or connection sites (custom geometry skips them too).
/// Anything the encoder does not know stops it with an error rather than being dropped, so a new edition of the
/// standard cannot change the outlines silently. The library compiles this file into its tests to check that encoding
/// and decoding give what the custom-geometry reader gives.
/// </summary>
internal static class PresetEncoder
{
    /// <summary>The presets in the file's order: (name, encoded definition).</summary>
    public static List<KeyValuePair<string, string>> Encode(Stream xml)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
        };
        XDocument doc;
        using (XmlReader reader = XmlReader.Create(xml, settings)) doc = XDocument.Load(reader);

        // The 5th edition's file repeats one preset (upDownArrow) with an identical definition: a repeat that encodes
        // the same is kept once; a repeat that differs is an error, because either choice would be a guess.
        var result = new List<KeyValuePair<string, string>>();
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XElement preset in doc.Root!.Elements())
        {
            string name = preset.Name.LocalName;
            string encoded = EncodeOne(preset);
            if (seen.TryGetValue(name, out string? first))
            {
                if (first != encoded) throw new InvalidDataException("The preset '" + name + "' is defined twice, differently.");
                continue;
            }
            seen.Add(name, encoded);
            result.Add(new KeyValuePair<string, string>(name, encoded));
        }
        return result;
    }

    /// <summary>One preset (or one a:custGeom) in the compact form.</summary>
    public static string EncodeOne(XElement def)
    {
        var sb = new StringBuilder();
        foreach (XElement part in def.Elements())
        {
            switch (part.Name.LocalName)
            {
                case "avLst": Guides(sb, part, 'a'); break;
                case "gdLst": Guides(sb, part, 'g'); break;
                case "ahLst":
                case "cxnLst":
                    break;
                case "rect":
                    Line(sb, 'r', Attr(part, "l") ?? "l", Attr(part, "t") ?? "t", Attr(part, "r") ?? "r", Attr(part, "b") ?? "b");
                    break;
                case "pathLst":
                    foreach (XElement path in part.Elements()) Path(sb, path);
                    break;
                default:
                    throw new InvalidDataException("Unknown element '" + part.Name.LocalName + "' in preset '" + def.Name.LocalName + "'.");
            }
        }
        return sb.ToString();
    }

    private static void Guides(StringBuilder sb, XElement list, char kind)
    {
        foreach (XElement gd in list.Elements())
        {
            if (gd.Name.LocalName != "gd") throw new InvalidDataException("Unknown element '" + gd.Name.LocalName + "' in a guide list.");
            string name = Attr(gd, "name") ?? throw new InvalidDataException("A guide has no name.");
            string fmla = Attr(gd, "fmla") ?? throw new InvalidDataException("The guide '" + name + "' has no formula.");
            Line(sb, kind, name, fmla);
        }
    }

    private static void Path(StringBuilder sb, XElement path)
    {
        if (path.Name.LocalName != "path") throw new InvalidDataException("Unknown element '" + path.Name.LocalName + "' in a path list.");
        foreach (XAttribute a in path.Attributes())
        {
            string n = a.Name.LocalName;
            if (a.IsNamespaceDeclaration || n is "w" or "h" or "fill" or "stroke" or "extrusionOk") continue;
            throw new InvalidDataException("Unknown path attribute '" + n + "'.");
        }
        string fill = Attr(path, "fill") ?? "norm";
        if (fill is not ("norm" or "none" or "lighten" or "lightenLess" or "darken" or "darkenLess"))
            throw new InvalidDataException("Unknown path fill '" + fill + "'.");
        string stroke = Attr(path, "stroke") switch
        {
            null or "1" or "true" => "1",
            "0" or "false" => "0",
            string s => throw new InvalidDataException("Unknown path stroke '" + s + "'."),
        };
        Line(sb, 'p', Number(Attr(path, "w")), Number(Attr(path, "h")), fill, stroke);

        foreach (XElement step in path.Elements())
        {
            switch (step.Name.LocalName)
            {
                case "moveTo": Line(sb, 'm', Points(step, 1)); break;
                case "lnTo": Line(sb, 'l', Points(step, 1)); break;
                case "quadBezTo": Line(sb, 'q', Points(step, 2)); break;
                case "cubicBezTo": Line(sb, 'c', Points(step, 3)); break;
                case "arcTo":
                    Line(sb, 't', Required(step, "wR"), Required(step, "hR"), Required(step, "stAng"), Required(step, "swAng"));
                    break;
                case "close": Line(sb, 'z'); break;
                default: throw new InvalidDataException("Unknown path step '" + step.Name.LocalName + "'.");
            }
        }
    }

    private static string[] Points(XElement step, int n)
    {
        var r = new List<string>(n * 2);
        foreach (XElement pt in step.Elements())
        {
            if (pt.Name.LocalName != "pt") throw new InvalidDataException("Unknown element '" + pt.Name.LocalName + "' in a path step.");
            r.Add(Required(pt, "x"));
            r.Add(Required(pt, "y"));
        }
        if (r.Count != n * 2) throw new InvalidDataException("The path step '" + step.Name.LocalName + "' has " + r.Count / 2 + " points, not " + n + ".");
        return r.ToArray();
    }

    private static string Number(string? v)
    {
        if (v is null) return "0";
        foreach (char c in v)
            if (c is < '0' or > '9') throw new InvalidDataException("The path size '" + v + "' is not a non-negative integer.");
        return v.Length == 0 ? "0" : v;
    }

    private static string Required(XElement e, string name) =>
        Attr(e, name) ?? throw new InvalidDataException("The element '" + e.Name.LocalName + "' has no '" + name + "'.");

    private static string? Attr(XElement e, string name) => e.Attribute(name)?.Value;

    private static void Line(StringBuilder sb, char kind, params string[] fields)
    {
        sb.Append(kind);
        foreach (string f in fields)
        {
            Check(f);
            // A formula's fields are separated by single spaces; runs of spaces carry no meaning (ST_GeomGuideFormula).
            sb.Append(' ').Append(string.Join(' ', f.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        }
        sb.Append('\n');
    }

    /// <summary>Fields are guide names, integers or formulas: nothing that needs escaping in a C# literal or that
    /// could break the line form.</summary>
    private static void Check(string f)
    {
        if (f.Trim().Length == 0) throw new InvalidDataException("An empty field.");
        foreach (char c in f)
        {
            bool ok = c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or ' ' or '-' or '+' or '*' or '/' or '?' or ':' or '_' or '.';
            if (!ok) throw new InvalidDataException("The field '" + f + "' has the character U+" + ((int)c).ToString("X4") + ".");
        }
    }
}

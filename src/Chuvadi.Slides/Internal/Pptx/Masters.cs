using System;
using System.Collections.Generic;
using System.Xml.Linq;

namespace Chuvadi.Slides.Internal.Pptx;

/// <summary>A placeholder on a layout or master: its type, index and shape element.</summary>
internal sealed record PlaceholderDef(string Type, long? Index, XElement Shape);

/// <summary>A slide master as needed for inheritance (ECMA-376 §19.3.1.42).</summary>
internal sealed class MasterInfo
{
    public required string Part { get; init; }
    public required Theme Theme { get; init; }
    public required IReadOnlyDictionary<string, string> ColorMap { get; init; }
    public XElement? TitleStyle { get; init; }
    public XElement? BodyStyle { get; init; }
    public XElement? OtherStyle { get; init; }
    public XElement? Background { get; init; }
    public XElement? ShapeTree { get; init; }
    public List<PlaceholderDef> Placeholders { get; } = new();

    /// <summary>The master placeholder a placeholder of <paramref name="type"/> inherits from: by kind (ECMA-376
    /// §19.3.1.36: a centred title from the title, a subtitle and content placeholders from the body).</summary>
    public PlaceholderDef? Find(string type)
    {
        string kind = MasterKind(type);
        foreach (PlaceholderDef p in Placeholders) if (MasterKind(p.Type) == kind) return p;
        return null;
    }

    public static string MasterKind(string type) => type switch
    {
        "title" or "ctrTitle" => "title",
        "dt" => "dt",
        "ftr" => "ftr",
        "sldNum" => "sldNum",
        "hdr" => "hdr",
        "sldImg" => "sldImg",
        _ => "body",
    };

    /// <summary>The master text style for a placeholder of <paramref name="type"/> (title, body or other).</summary>
    public XElement? TextStyleFor(string? type) => type switch
    {
        null => OtherStyle,
        "title" or "ctrTitle" => TitleStyle,
        "dt" or "ftr" or "sldNum" or "hdr" => OtherStyle,
        _ => BodyStyle,
    };
}

/// <summary>A slide layout as needed for inheritance (ECMA-376 §19.3.1.39).</summary>
internal sealed class LayoutInfo
{
    public required string Part { get; init; }
    public required MasterInfo Master { get; init; }
    public string? Name { get; init; }
    public XElement? ColorMapOverride { get; init; }
    public XElement? Background { get; init; }
    public XElement? ShapeTree { get; init; }
    public bool ShowMasterShapes { get; init; } = true;
    public List<PlaceholderDef> Placeholders { get; } = new();

    /// <summary>
    /// The layout placeholder a slide placeholder inherits from: the one with the same index when the slide gives one
    /// and the layout has it; otherwise the first of the same kind (a centred title matches a title).
    /// </summary>
    public PlaceholderDef? Find(string type, long? index)
    {
        if (index is long i)
            foreach (PlaceholderDef p in Placeholders) if (p.Index == i) return p;
        foreach (PlaceholderDef p in Placeholders) if (p.Type == type) return p;
        string kind = MasterInfo.MasterKind(type);
        if (index is null || kind != "body")
            foreach (PlaceholderDef p in Placeholders) if (MasterInfo.MasterKind(p.Type) == kind) return p;
        return null;
    }

    public static List<PlaceholderDef> ReadPlaceholders(XElement? spTree)
    {
        var list = new List<PlaceholderDef>();
        foreach (XElement sp in X.Kids(spTree))
        {
            XElement? ph = PlaceholderOf(sp);
            if (ph is null) continue;
            list.Add(new PlaceholderDef(X.A(ph, "type") ?? "obj", X.Long(ph, "idx"), sp));
        }
        return list;
    }

    /// <summary>The p:ph element of a shape (sp, pic or graphicFrame), or null.</summary>
    public static XElement? PlaceholderOf(XElement shape)
    {
        foreach (XElement nv in X.Kids(shape))
        {
            if (!nv.Name.LocalName.StartsWith("nv", StringComparison.Ordinal)) continue;
            return X.Kid(X.Kid(nv, "nvPr"), "ph");
        }
        return null;
    }
}

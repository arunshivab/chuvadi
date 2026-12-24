using System;
using System.Collections.Generic;

namespace Chuvadi.Slides.Internal.Geometry;

/// <summary>
/// The preset outlines of ECMA-376 (ST_ShapeType). The definitions are generated at development time from the
/// standard's own presetShapeDefinitions.xml (pinned in tools/Chuvadi.Slides.PresetGen/data) by that tool (D-427) into
/// PresetShapes.g.cs, which implements <see cref="Register"/> with one compact string per preset (decoded by
/// <see cref="PresetCodec"/>). "rect" is also defined here, as the fallback outline; the generated table replaces it
/// with the standard's own "rect". Each definition is decoded on first use and cached.
/// </summary>
internal static partial class PresetShapes
{
    private static readonly Dictionary<string, Func<GeometryDefinition>> Factories = CreateFactories();
    private static readonly Dictionary<string, GeometryDefinition> Cache = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    private static Dictionary<string, Func<GeometryDefinition>> CreateFactories()
    {
        var d = new Dictionary<string, Func<GeometryDefinition>>(StringComparer.Ordinal)
        {
            ["rect"] = () => GeometryDefinition.Rect,
        };
        Register(d);
        d.TryAdd("upArrow", () => PresetCodec.Decode(UpArrowDerived));   // the standard's own wins if a pinned file has it
        return d;
    }

    /// <summary>
    /// 1.2.0 r3 (D-574, D-585): "upArrow" is an ST_ShapeType name, but no published presetShapeDefinitions.xml
    /// defines it. The 1st (2006), 3rd (2011) and 5th (2016) editions were checked; each lists upDownArrow twice
    /// instead. It is therefore derived, not read: it is the standard's "downArrow" turned upside down. Every y is
    /// replaced by its mirror (t and b swap, "b - dy1" becomes "t + dy1", "y1 + dy2" becomes "y1 - dy2"), and the
    /// text rectangle is mirrored the same way. The guides, adjust values and their defaults are downArrow's
    /// unchanged. r4 (D-616, N-4): the corners are visited in reverse order, so the outline winds the same way round as
    /// downArrow's (a mirror alone would reverse it). SOURCES.md records this. If a later pinned edition defines upArrow, the generated table's entry is
    /// used instead.
    /// </summary>
    internal const string UpArrowDerived =
        "a adj1 val 50000\na adj2 val 50000\ng maxAdj2 */ 100000 h ss\ng a1 pin 0 adj1 100000\ng a2 pin 0 adj2 maxAdj2\n"
        + "g dy1 */ ss a2 100000\ng y1 +- t dy1 0\ng dx1 */ w a1 200000\ng x1 +- hc 0 dx1\ng x2 +- hc dx1 0\n"
        + "g dy2 */ x1 dy1 wd2\ng y2 +- y1 0 dy2\nr x1 y2 x2 b\np 0 0 norm 1\nm l y1\nl hc t\nl r y1\nl x2 y1\nl x2 b\n"
        + "l x1 b\nl x1 y1\nz\n";

    /// <summary>Implemented by the generated file; adds every preset of the standard.</summary>
    static partial void Register(Dictionary<string, Func<GeometryDefinition>> table);

    /// <summary>The definition of a preset, or null when the name is not a preset this library has.</summary>
    public static GeometryDefinition? Get(string name)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(name, out GeometryDefinition? d)) return d;
            if (!Factories.TryGetValue(name, out Func<GeometryDefinition>? f)) return null;
            d = f();
            Cache[name] = d;
            return d;
        }
    }

    /// <summary>The number of presets available (for tests and the guide).</summary>
    public static int Count => Factories.Count;

    /// <summary>The names of the presets available, in ordinal order (for tests).</summary>
    public static IReadOnlyList<string> Names
    {
        get
        {
            var names = new List<string>(Factories.Keys);
            names.Sort(StringComparer.Ordinal);
            return names;
        }
    }
}

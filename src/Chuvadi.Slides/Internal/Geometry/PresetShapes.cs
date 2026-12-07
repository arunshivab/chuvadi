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
        return d;
    }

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

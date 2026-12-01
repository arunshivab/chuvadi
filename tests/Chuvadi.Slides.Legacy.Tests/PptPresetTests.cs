using Chuvadi.Slides.Internal.Geometry;
using Chuvadi.Slides.Legacy.Internal;
using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>The .ppt shape types map to presets that the generated table defines.</summary>
public class PptPresetTests
{
    [Fact]
    public void Every_preset_a_ppt_shape_type_maps_to_is_in_the_table()
    {
        var missing = new List<string>();
        int mapped = 0;
        for (int type = 0; type <= 255; type++)
        {
            if (PptShapes.PresetName(type) is not string name) continue;
            mapped++;
            if (PresetShapes.Get(name) is null) missing.Add(type + " -> " + name);
        }
        // The 5th edition's presetShapeDefinitions.xml has no upArrow (it repeats upDownArrow instead; data/SOURCE.md),
        // so MSOSPT 68 still falls back to its bounding box. Point 26.
        Assert.Equal(new[] { "68 -> upArrow" }, missing);
        Assert.Equal(42, mapped);   // the MSOSPT types the reader maps (PptShapes.PresetName); others draw as boxes
    }

    [Fact]
    public void A_ppt_ellipse_draws_its_own_outline()
    {
        // MSOSPT 3 is an ellipse ([MS-ODRAW] MSOSPT).
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Shape(3, 2050, 0xA00, SmallAnchor(0, 0, 576, 288)) } } }));
        var shape = (AutoShape)p.Slides[0].Shapes[0];
        Assert.Equal("ellipse", shape.Geometry!.PresetName);
        Assert.Contains(shape.Geometry.Paths[0].Commands, c => c.Kind == PathCommandKind.CubicTo);
        Assert.DoesNotContain(p.Warnings, w => w.Code == SlidesWarningCode.GeometryFallback);
    }
}

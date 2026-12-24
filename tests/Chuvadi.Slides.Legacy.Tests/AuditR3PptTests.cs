using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>1.1.0 rev3, audit F-6 for .ppt: the embedded-object warning carries a feature key. Fails on rev2.</summary>
public class AuditR3PptTests
{
    [Fact]
    public void F6_ppt_embedded_object_warning_has_a_feature_key()
    {
        // OfficeArtFSP flags ([MS-ODRAW] OfficeArtFSP): 0x010 fOleShape, as the reader tests it; 0xA00 as the other shape tests use.
        byte[] ole = Shape(201, 2001, 0xA10, SmallAnchor(0, 0, 576, 576));
        using Presentation p = Load(Build(new[] { (new[] { ole }, Array.Empty<string>()) }));
        Assert.IsType<UnsupportedShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn && w.Feature == "unsupported-shape");
    }
}

using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>
/// The deepest .ppt group nesting the trusted limits let through (record depth and group depth together) is read on a
/// thread with a 256 KB stack. A stack overflow would end the test process, so a pass is the measurement.
/// </summary>
public class PptStackTests
{
    private static byte[] Nested(int depth)
    {
        byte[] inner = Shape(1, 3000, 0x202, ChildAnchor(0, 0, 1000, 1000), Fopt((0x0181, 0x000000FF)));
        for (int i = 0; i < depth; i++)
        {
            byte[] groupShape = Container(0xF004, 0, Rec(0xF009, 0, U32(0, 0, 1000, 1000), 1), Rec(0xF00A, 0, U32((uint)(2000 + i), 0x201), 2),
                i == depth - 1 ? SmallAnchor(0, 0, 576, 576) : ChildAnchor(0, 0, 1000, 1000));
            inner = Container(0xF003, 0, groupShape, inner);
        }
        return Build(new[] { (new[] { inner }, Array.Empty<string>()) });
    }

    private static int Depth(SlideShape s) => s is GroupShape g && g.Children.Count > 0 ? 1 + Depth(g.Children[0]) : 0;

    [Fact]
    public void Deepest_trusted_group_nesting_fits_a_256_KB_stack()
    {
        SlidesReadOptions trusted = SlidesReadOptions.ForTrustedInput();
        int deepest = 0;
        Exception? error = null;
        var t = new Thread(() =>
        {
            try
            {
                for (int n = trusted.MaxGroupDepth!.Value; n > 0; n--)
                {
                    try
                    {
                        using Presentation p = LegacySlides.Load(new MemoryStream(Nested(n)), trusted);
                        Assert.Equal(n, Depth(p.Slides[0].Shapes[0]));
                        deepest = n;
                        break;
                    }
                    catch (SlidesSecurityLimitException) { }
                }
            }
            catch (Exception ex) { error = ex; }
        }, 256 * 1024);
        t.Start();
        t.Join();
        Assert.Null(error);
        Assert.True(deepest >= 50, "deepest nesting read: " + deepest);
    }
}

using System.Linq;
using System.Text;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// 1.2.0 (design note D5, approved D-529): metadata lists keep the first N items and report the rest; they never throw.
/// ForTrustedInput() raises each limit to 100,000.
/// </summary>
public class V12LimitTests
{
    private const string CustomNs = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties";
    private const string VtNs = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes";

    private static DeckBuilder Deck(int slides)
    {
        var b = new DeckBuilder();
        for (int i = 0; i < slides; i++) b.Slide(DeckBuilder.TextBox(2, DeckBuilder.Para("s" + i)));
        return b;
    }

    private static string CustomProps(int n)
    {
        var sb = new StringBuilder($"<Properties xmlns=\"{CustomNs}\" xmlns:vt=\"{VtNs}\">");
        for (int i = 0; i < n; i++)
            sb.Append($"<property fmtid=\"{{D5CDD505-2E9C-101B-9397-08002B2CF9AE}}\" pid=\"{i + 2}\" name=\"P{i}\"><vt:lpwstr>v{i}</vt:lpwstr></property>");
        return sb.Append("</Properties>").ToString();
    }

    private static string Shows(int n)
    {
        var sb = new StringBuilder("<p:custShowLst>");
        for (int i = 0; i < n; i++) sb.Append($"<p:custShow name=\"S{i}\" id=\"{i}\"><p:sldLst><p:sld r:id=\"rIdS1\"/></p:sldLst></p:custShow>");
        return sb.Append("</p:custShowLst>").ToString();
    }

    private static string Sections(int n)
    {
        var sb = new StringBuilder("<p:extLst><p:ext uri=\"{521415D9-36F7-43E2-AB2F-B90AF26B5E84}\"><p14:sectionLst xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\">");
        for (int i = 0; i < n; i++) sb.Append($"<p14:section name=\"Sec{i}\" id=\"{{{i:D8}-0000-0000-0000-000000000000}}\"><p14:sldIdLst/></p14:section>");
        return sb.Append("</p14:sectionLst></p:ext></p:extLst>").ToString();
    }

    [Fact]
    public void Custom_properties_over_the_limit_keep_the_first_and_report()
    {
        DeckBuilder b = Deck(1);
        b.CustomXml = CustomProps(5);
        using Presentation p = Presentation.Load(new MemoryStream(b.Build()), new SlidesReadOptions { MaxCustomProperties = 3 });
        Assert.Equal(new[] { "P0", "P1", "P2" }, p.Properties.Custom.Select(c => c.Name));
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.DocumentProperty && w.Message.Contains("MaxCustomProperties"));
    }

    [Fact]
    public void Custom_shows_over_the_limit_keep_the_first_and_report()
    {
        DeckBuilder b = Deck(1);
        b.PresentationExtra = Shows(4);
        using Presentation p = Presentation.Load(new MemoryStream(b.Build()), new SlidesReadOptions { MaxCustomShows = 2 });
        Assert.Equal(new[] { "S0", "S1" }, p.CustomShows.Select(s => s.Name));
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.CustomShow && w.Message.Contains("MaxCustomShows"));
    }

    [Fact]
    public void Sections_over_the_limit_keep_the_first_and_report()
    {
        DeckBuilder b = Deck(1);
        b.PresentationExtra = Sections(4);
        using Presentation p = Presentation.Load(new MemoryStream(b.Build()), new SlidesReadOptions { MaxSections = 2 });
        Assert.Equal(new[] { "Sec0", "Sec1" }, p.Sections.Select(s => s.Name));
        Assert.Contains(p.Warnings, w => w.Feature == SlidesWarningFeatures.Section && w.Message.Contains("MaxSections"));
    }

    [Fact]
    public void Defaults_and_trusted_input()
    {
        var d = new SlidesReadOptions();
        Assert.Equal((1_000, 1_000, 1_000), (d.MaxCustomProperties, d.MaxCustomShows, d.MaxSections));
        SlidesReadOptions t = SlidesReadOptions.ForTrustedInput();
        Assert.Equal((100_000, 100_000, 100_000), (t.MaxCustomProperties, t.MaxCustomShows, t.MaxSections));
    }

    [Fact]
    public void Null_limit_means_no_limit()
    {
        DeckBuilder b = Deck(1);
        b.CustomXml = CustomProps(5);
        using Presentation p = Presentation.Load(new MemoryStream(b.Build()), new SlidesReadOptions { MaxCustomProperties = null });
        Assert.Equal(5, p.Properties.Custom.Count);
        Assert.DoesNotContain(p.Warnings, w => w.Feature == SlidesWarningFeatures.DocumentProperty);
    }
}

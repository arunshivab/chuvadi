using System.Linq;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// 1.2.0, written before the readers: N2 document properties and N3 sections and custom shows, for .pptx
/// and .odp. Every test here fails on 1.1.0 rev2 (the API is new). All data
/// is fictional.
/// Spec checks: ECMA-376 Part 1 §22.3.2.2 CT_Property (fmtid and pid required, name and linkTarget optional, one vt
/// child); Part 2 core properties; ODF 1.3 Part 3 §4.3.2, §4.3.3 meta:user-defined and §19.338 meta:value-type (boolean,
/// date, float, time, string; default string); ECMA-376 §19.2.1.6 custShow (name, id required; sldLst of r:id);
/// [MS-PPTX] §2.2.5 and §2.3.1.25 sectionLst (ext uri {521415D9-36F7-43E2-AB2F-B90AF26B5E84}); ODF §10.9.3.8
/// presentation:show and §19.408 presentation:pages (draw:name values separated by U+002C, repeats allowed).
/// </summary>
public class V12PropertiesAndShowsTests
{
    private const string CustomNs = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties";
    private const string VtNs = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes";
    private const string AppNs = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";
    private const string Fmt = "{D5CDD505-2E9C-101B-9397-08002B2CF9AE}";

    private static bool Warned(Presentation p, string feature) => p.Warnings.Any(w => w.Feature == feature);

    private static DeckBuilder Slides(int n)
    {
        var b = new DeckBuilder();
        for (int i = 0; i < n; i++) b.Slide(DeckBuilder.TextBox(2, DeckBuilder.Para("Slide " + (i + 1))));
        return b;
    }

    // ---- N2 .pptx ----

    [Fact]
    public void Pptx_core_and_app_properties_are_carried_as_stored()
    {
        DeckBuilder b = Slides(1);
        b.CoreExtra = "<cp:category>Plans </cp:category><cp:contentStatus>Draft</cp:contentStatus><dc:identifier>ID-7</dc:identifier>"
            + "<cp:version>2.0</cp:version><dc:language>en-IN</dc:language><cp:lastPrinted>2026-02-03T04:05:06Z</cp:lastPrinted><cp:revision>12</cp:revision>";
        b.AppXml = $"<Properties xmlns=\"{AppNs}\"><Template>Example Template</Template><Application>Example Office</Application>"
            + "<Company>Example  Co</Company><Manager>Pat Example</Manager><HyperlinkBase>https://example.invalid/base/</HyperlinkBase></Properties>";
        using Presentation p = b.Load();
        PresentationProperties pr = p.Properties;
        Assert.Equal("Plans ", pr.Category);
        Assert.Equal("Draft", pr.ContentStatus);
        Assert.Equal("ID-7", pr.Identifier);
        Assert.Equal("2.0", pr.Version);
        Assert.Equal("en-IN", pr.Language);
        Assert.Equal(new DateTimeOffset(2026, 2, 3, 4, 5, 6, TimeSpan.Zero), pr.LastPrinted);
        Assert.Equal("12", pr.Revision);
        Assert.Equal("Example Template", pr.Template);
        Assert.Equal("Example Office", pr.Application);
        Assert.Equal("Example  Co", pr.Company);
        Assert.Equal("Pat Example", pr.Manager);
        Assert.Equal("https://example.invalid/base/", pr.HyperlinkBase);
        Assert.Equal("Quarterly  review ", pr.Title);   // unchanged 1.0.0 behaviour
        Assert.False(Warned(p, "document-property"));
    }

    [Fact]
    public void Pptx_not_stated_is_null()
    {
        using Presentation p = Slides(1).Load();
        PresentationProperties pr = p.Properties;
        Assert.Null(pr.Category);
        Assert.Null(pr.Company);
        Assert.Null(pr.LastPrinted);
        Assert.Null(pr.Revision);
        Assert.Empty(pr.Custom);
    }

    [Fact]
    public void Pptx_custom_properties_are_typed_and_kept_as_stored()
    {
        DeckBuilder b = Slides(1);
        b.CustomXml = $"<Properties xmlns=\"{CustomNs}\" xmlns:vt=\"{VtNs}\">"
            + $"<property fmtid=\"{Fmt}\" pid=\"2\" name=\"Project\"><vt:lpwstr>Alpha  1 </vt:lpwstr></property>"
            + $"<property fmtid=\"{Fmt}\" pid=\"3\" name=\"Count\"><vt:i4>-42</vt:i4></property>"
            + $"<property fmtid=\"{Fmt}\" pid=\"4\" name=\"Ratio\"><vt:r8>0.25</vt:r8></property>"
            + $"<property fmtid=\"{Fmt}\" pid=\"5\" name=\"Approved\"><vt:bool>true</vt:bool></property>"
            + $"<property fmtid=\"{Fmt}\" pid=\"6\" name=\"Due\"><vt:filetime>2026-05-06T07:08:09Z</vt:filetime></property>"
            + $"<property fmtid=\"{Fmt}\" pid=\"7\" name=\"Blob\"><vt:blob>AQID</vt:blob></property>"
            + $"<property fmtid=\"{Fmt}\" pid=\"8\" name=\"Project\" linkTarget=\"Bookmark1\"><vt:lpwstr>Second</vt:lpwstr></property>"
            + $"<property fmtid=\"{Fmt}\" pid=\"9\"><vt:lpwstr>No name</vt:lpwstr></property>"
            + "</Properties>";
        using Presentation p = b.Load();
        IReadOnlyList<CustomProperty> c = p.Properties.Custom;
        Assert.Equal(8, c.Count);
        Assert.Equal(new CustomProperty("Project", CustomPropertyType.Text, "Alpha  1 ", "lpwstr", "Alpha  1 "), c[0]);
        Assert.Equal(new CustomProperty("Count", CustomPropertyType.Integer, -42L, "i4", "-42"), c[1]);
        Assert.Equal(CustomPropertyType.Real, c[2].Type);
        Assert.Equal(0.25, c[2].Value);
        Assert.Equal(true, c[3].Value);
        Assert.Equal(new DateTimeOffset(2026, 5, 6, 7, 8, 9, TimeSpan.Zero), c[4].Value);
        Assert.Equal(CustomPropertyType.Binary, c[5].Type);
        Assert.Equal(new byte[] { 1, 2, 3 }, ((ReadOnlyMemory<byte>)c[5].Value!).ToArray());
        Assert.Equal("AQID", c[5].StoredText);
        Assert.Equal("Project", c[6].Name);          // duplicate names are kept, in file order
        Assert.Equal("Bookmark1", c[6].LinkTarget);
        Assert.Null(c[7].Name);
        Assert.False(Warned(p, "document-property"));
    }

    [Fact]
    public void Pptx_unmapped_or_unparsable_custom_values_are_kept_and_reported()
    {
        DeckBuilder b = Slides(1);
        b.CustomXml = $"<Properties xmlns=\"{CustomNs}\" xmlns:vt=\"{VtNs}\">"
            + $"<property fmtid=\"{Fmt}\" pid=\"2\" name=\"Cur\"><vt:cy>12.5</vt:cy></property>"
            + $"<property fmtid=\"{Fmt}\" pid=\"3\" name=\"Bad\"><vt:i4>twelve</vt:i4></property>"
            + "</Properties>";
        using Presentation p = b.Load();
        IReadOnlyList<CustomProperty> c = p.Properties.Custom;
        Assert.Equal(new CustomProperty("Cur", CustomPropertyType.Other, null, "cy", "12.5"), c[0]);
        Assert.Equal(new CustomProperty("Bad", CustomPropertyType.Integer, null, "i4", "twelve"), c[1]);
        Assert.True(Warned(p, "document-property"));
    }

    // ---- N2 .odp ----

    [Fact]
    public void Odp_meta_and_user_defined_properties_are_carried_as_stored()
    {
        var b = new OdpBuilder();
        b.Page("");
        b.MetaExtra = "<meta:generator>Example Office/1.0</meta:generator><dc:language>ta-IN</dc:language>"
            + "<meta:print-date>2026-04-05T06:07:08</meta:print-date><meta:editing-cycles>3</meta:editing-cycles>"
            + "<meta:template xlink:type=\"simple\" xlink:href=\"templates/example.otp\" xlink:title=\"Example\"/>"
            + "<meta:user-defined meta:name=\"Project\">Alpha  1 </meta:user-defined>"
            + "<meta:user-defined meta:name=\"Ratio\" meta:value-type=\"float\">0.5</meta:user-defined>"
            + "<meta:user-defined meta:name=\"Approved\" meta:value-type=\"boolean\">false</meta:user-defined>"
            + "<meta:user-defined meta:name=\"Due\" meta:value-type=\"date\">2026-05-06</meta:user-defined>"
            + "<meta:user-defined meta:name=\"Took\" meta:value-type=\"time\">PT1H30M</meta:user-defined>";
        using Presentation p = b.Load();
        PresentationProperties pr = p.Properties;
        Assert.Equal("Example Office/1.0", pr.Application);
        Assert.Equal("ta-IN", pr.Language);
        Assert.Equal("3", pr.Revision);
        Assert.Equal("templates/example.otp", pr.Template);
        Assert.NotNull(pr.LastPrinted);
        Assert.Null(pr.Company);   // ODF has no company
        IReadOnlyList<CustomProperty> c = pr.Custom;
        Assert.Equal(5, c.Count);
        Assert.Equal(new CustomProperty("Project", CustomPropertyType.Text, "Alpha  1 ", null, "Alpha  1 "), c[0]);
        Assert.Equal(0.5, c[1].Value);
        Assert.Equal("float", c[1].StoredType);
        Assert.Equal(false, c[2].Value);
        Assert.Equal(new DateTime(2026, 5, 6), c[3].Value);
        Assert.Equal(TimeSpan.FromMinutes(90), c[4].Value);
        Assert.Equal(CustomPropertyType.Duration, c[4].Type);
        Assert.False(Warned(p, "document-property"));
    }

    // ---- N3 .pptx ----

    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";

    [Fact]
    public void Pptx_custom_shows_resolve_to_slide_indexes_in_stored_order()
    {
        DeckBuilder b = Slides(3);
        b.PresentationExtra = "<p:custShowLst>"
            + "<p:custShow name=\"Short \" id=\"0\"><p:sldLst><p:sld r:id=\"rIdS3\"/><p:sld r:id=\"rIdS1\"/><p:sld r:id=\"rIdS3\"/></p:sldLst></p:custShow>"
            + "<p:custShow name=\"\" id=\"7\"><p:sldLst/></p:custShow>"
            + "</p:custShowLst>";
        using Presentation p = b.Load();
        Assert.Equal(2, p.CustomShows.Count);
        Assert.Equal("Short ", p.CustomShows[0].Name);
        Assert.Equal("0", p.CustomShows[0].Id);
        Assert.Equal(new[] { 2, 0, 2 }, p.CustomShows[0].SlideIndexes);
        Assert.Equal("", p.CustomShows[1].Name);
        Assert.Empty(p.CustomShows[1].SlideIndexes);
        Assert.False(Warned(p, "custom-show"));
    }

    [Fact]
    public void Pptx_custom_show_reference_to_a_missing_slide_is_reported_and_left_out()
    {
        DeckBuilder b = Slides(2);
        b.PresentationExtra = "<p:custShowLst><p:custShow name=\"S\" id=\"1\"><p:sldLst><p:sld r:id=\"rIdS2\"/><p:sld r:id=\"rIdNope\"/></p:sldLst></p:custShow></p:custShowLst>";
        using Presentation p = b.Load();
        Assert.Equal(new[] { 1 }, Assert.Single(p.CustomShows).SlideIndexes);
        Assert.True(Warned(p, "custom-show"));
    }

    [Fact]
    public void Pptx_sections_resolve_slide_ids()
    {
        DeckBuilder b = Slides(3);
        b.PresentationExtra = $"<p:extLst><p:ext uri=\"{{521415D9-36F7-43E2-AB2F-B90AF26B5E84}}\"><p14:sectionLst xmlns:p14=\"{P14}\">"
            + "<p14:section name=\"Intro\" id=\"{11111111-2222-3333-4444-555555555555}\"><p14:sldIdLst><p14:sldId id=\"256\"/></p14:sldIdLst></p14:section>"
            + "<p14:section name=\"Body\" id=\"{66666666-7777-8888-9999-000000000000}\"><p14:sldIdLst><p14:sldId id=\"257\"/><p14:sldId id=\"258\"/></p14:sldIdLst></p14:section>"
            + "<p14:section name=\"Empty\" id=\"{AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE}\"><p14:sldIdLst/></p14:section>"
            + "</p14:sectionLst></p:ext></p:extLst>";
        using Presentation p = b.Load();
        Assert.Equal(3, p.Sections.Count);
        Assert.Equal(new SlideSection("Intro", "{11111111-2222-3333-4444-555555555555}", new[] { 0 }), p.Sections[0] with { SlideIndexes = p.Sections[0].SlideIndexes.ToArray() } , new SectionComparer());
        Assert.Equal(new[] { 1, 2 }, p.Sections[1].SlideIndexes);
        Assert.Empty(p.Sections[2].SlideIndexes);
        Assert.False(Warned(p, "section"));
    }

    [Fact]
    public void Pptx_section_with_an_unknown_slide_id_is_reported()
    {
        DeckBuilder b = Slides(1);
        b.PresentationExtra = $"<p:extLst><p:ext uri=\"{{521415D9-36F7-43E2-AB2F-B90AF26B5E84}}\"><p14:sectionLst xmlns:p14=\"{P14}\">"
            + "<p14:section name=\"A\" id=\"{11111111-2222-3333-4444-555555555555}\"><p14:sldIdLst><p14:sldId id=\"256\"/><p14:sldId id=\"999\"/></p14:sldIdLst></p14:section>"
            + "</p14:sectionLst></p:ext></p:extLst>";
        using Presentation p = b.Load();
        Assert.Equal(new[] { 0 }, Assert.Single(p.Sections).SlideIndexes);
        Assert.True(Warned(p, "section"));
    }

    [Fact]
    public void No_sections_or_shows_gives_empty_lists()
    {
        using Presentation p = Slides(1).Load();
        Assert.Empty(p.Sections);
        Assert.Empty(p.CustomShows);
    }

    // ---- N3 .odp ----

    [Fact]
    public void Odp_custom_shows_resolve_page_names_and_keep_repeats()
    {
        var b = new OdpBuilder();
        b.Page("").Page("").Page("");
        b.PresentationTail = "<presentation:settings>"
            + "<presentation:show presentation:name=\"Short\" presentation:pages=\"page3,page1,page3\"/>"
            + "<presentation:show presentation:name=\"Bad\" presentation:pages=\"page2,nope\"/>"
            + "</presentation:settings>";
        using Presentation p = b.Load();
        Assert.Equal(2, p.CustomShows.Count);
        Assert.Equal(new[] { 2, 0, 2 }, p.CustomShows[0].SlideIndexes);
        Assert.Null(p.CustomShows[0].Id);
        Assert.Equal(new[] { 1 }, p.CustomShows[1].SlideIndexes);
        Assert.True(Warned(p, "custom-show"));   // "nope" is not a page
        Assert.Empty(p.Sections);                // ODF 1.3 has no sections
    }

    private sealed class SectionComparer : IEqualityComparer<SlideSection>
    {
        public bool Equals(SlideSection? x, SlideSection? y)
            => x is not null && y is not null && x.Name == y.Name && x.Id == y.Id && x.SlideIndexes.SequenceEqual(y.SlideIndexes);
        public int GetHashCode(SlideSection s) => s.Name.GetHashCode();
    }
}

using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

public class PptxFeatureTests
{
    private const string ImageRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string LinkRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string SlideRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";

    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==");

    private static string Pic(string relId, string crop = "", string nvPrExtra = "")
        => $"<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"Logo\" descr=\"A  logo\"/><p:cNvPicPr/><p:nvPr>{nvPrExtra}</p:nvPr></p:nvPicPr>"
            + $"<p:blipFill><a:blip r:embed=\"{relId}\"><a:alphaModFix amt=\"50000\"/></a:blip>{crop}<a:stretch><a:fillRect/></a:stretch></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"300\" cy=\"400\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";

    [Fact]
    public void Picture_bytes_are_read_on_demand_and_exact()
    {
        using Presentation p = new DeckBuilder()
            .Slide(Pic("rIdI", "<a:srcRect l=\"10000\" t=\"20000\" r=\"0\" b=\"5000\"/>"), rels: ("rIdI", ImageRel, "../media/image1.png", false))
            .Media("ppt/media/image1.png", Png)
            .Load();
        var pic = Assert.IsType<PictureShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal("A  logo", pic.AltText);
        Assert.Equal(ImageType.Png, pic.Image!.Type);
        Assert.Equal(Png, pic.Image.ReadAllBytes());
        Assert.Equal(new CropRect(0.1, 0.2, 0, 0.05), pic.Crop);
        Assert.Equal(50, pic.AlphaPercent);
        Assert.Equal(new EmuRect(100, 200, 300, 400), pic.Bounds);
    }

    [Fact]
    public void Picture_cannot_be_read_after_dispose()
    {
        Presentation p = new DeckBuilder()
            .Slide(Pic("rIdI"), rels: ("rIdI", ImageRel, "../media/image1.png", false))
            .Media("ppt/media/image1.png", Png)
            .Load();
        SlideImage img = ((PictureShape)p.Slides[0].Shapes[0]).Image!;
        p.Dispose();
        Assert.Throws<ObjectDisposedException>(() => img.ReadAllBytes());
    }

    [Fact]
    public void Picture_over_image_limit_loads_but_refuses_bytes()
    {
        using Presentation p = new DeckBuilder()
            .Slide(Pic("rIdI"), rels: ("rIdI", ImageRel, "../media/image1.png", false))
            .Media("ppt/media/image1.png", Png)
            .Load(new SlidesReadOptions { MaxImageBytes = 10 });
        SlideImage img = ((PictureShape)p.Slides[0].Shapes[0]).Image!;
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => img.ReadAllBytes());
        Assert.Equal(SlidesLimit.ImageBytes, ex.Limit);
    }

    [Fact]
    public void Linked_picture_is_reported_never_fetched()
    {
        using Presentation p = new DeckBuilder()
            .Slide(Pic("rIdL2").Replace("r:embed", "r:link"), rels: ("rIdL2", ImageRel, "https://example.invalid/a.png", true))
            .Load();
        SlideImage img = ((PictureShape)p.Slides[0].Shapes[0]).Image!;
        Assert.False(img.HasData);
        Assert.Equal("https://example.invalid/a.png", img.LinkedTarget);
        Assert.Throws<InvalidOperationException>(() => img.ReadAllBytes());
        Assert.Contains(p.ActiveContent.ExternalReferences, r => r.Kind == ExternalReferenceKind.LinkedImage);
    }

    [Fact]
    public void Metafile_is_detected_for_a_placeholder()
    {
        byte[] emf = new byte[64];
        emf[0] = 1;
        emf[40] = 0x20; emf[41] = 0x45; emf[42] = 0x4D; emf[43] = 0x46;
        using Presentation p = new DeckBuilder()
            .Slide(Pic("rIdI"), rels: ("rIdI", ImageRel, "../media/image1.emf", false))
            .Media("ppt/media/image1.emf", emf)
            .Load();
        SlideImage img = ((PictureShape)p.Slides[0].Shapes[0]).Image!;
        Assert.Equal(ImageType.Emf, img.Type);
        Assert.True(img.IsMetafile);
    }

    [Fact]
    public void Video_is_unsupported_with_its_poster()
    {
        using Presentation p = new DeckBuilder()
            .Slide(Pic("rIdI", nvPrExtra: "<a:videoFile r:link=\"rIdV\"/>"), rels: new[]
            {
                ("rIdI", ImageRel, "../media/image1.png", false),
                ("rIdV", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/video", "movie.mp4", true),
            })
            .Media("ppt/media/image1.png", Png)
            .Load();
        var u = Assert.IsType<UnsupportedShape>(p.Slides[0].Shapes[0]);
        Assert.Equal(UnsupportedKind.Media, u.Kind);
        Assert.Equal(ImageType.Png, u.Preview!.Type);
        Assert.Contains(p.ActiveContent.ExternalReferences, r => r.Kind == ExternalReferenceKind.LinkedObject && r.Target == "movie.mp4");
    }

    [Fact]
    public void Hyperlinks_external_and_to_a_slide()
    {
        string paras = "<a:p><a:r><a:rPr lang=\"en-US\"><a:hlinkClick r:id=\"rIdH\" tooltip=\"Site\"/></a:rPr><a:t>site</a:t></a:r>"
            + "<a:r><a:rPr lang=\"en-US\"><a:hlinkClick r:id=\"rIdS\" action=\"ppaction://hlinksldjump\"/></a:rPr><a:t>next</a:t></a:r>"
            + "<a:r><a:rPr lang=\"en-US\"><a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=lastslide\"/></a:rPr><a:t>end</a:t></a:r></a:p>";
        using Presentation p = new DeckBuilder()
            .Slide(TextBox(2, paras), rels: new[] { ("rIdH", LinkRel, "https://example.invalid/", true), ("rIdS", SlideRel, "slide2.xml", false) })
            .Slide("")
            .Load();
        var runs = ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs;
        Assert.Equal(HyperlinkKind.External, runs[0].Hyperlink!.Kind);
        Assert.Equal("https://example.invalid/", runs[0].Hyperlink!.Target);
        Assert.Equal("Site", runs[0].Hyperlink!.Tooltip);
        Assert.Equal(HyperlinkKind.Slide, runs[1].Hyperlink!.Kind);
        Assert.Equal(1, runs[1].Hyperlink!.SlideIndex);
        Assert.Equal(HyperlinkKind.Action, runs[2].Hyperlink!.Kind);
        Assert.Equal("ppaction://hlinkshowjump?jump=lastslide", runs[2].Hyperlink!.Action);
    }

    [Fact]
    public void Table_with_style_and_own_cell_formatting()
    {
        const string StyleId = "{11111111-AAAA-BBBB-CCCC-000000000001}";
        string styles = $"<a:tblStyleLst xmlns:a=\"{A}\" def=\"{StyleId}\"><a:tblStyle styleId=\"{StyleId}\" styleName=\"Example Style\">"
            + "<a:wholeTbl><a:tcTxStyle><a:fontRef idx=\"minor\"/><a:schemeClr val=\"dk1\"/></a:tcTxStyle><a:tcStyle><a:tcBdr><a:insideH><a:ln w=\"12700\"><a:solidFill><a:srgbClr val=\"00FF00\"/></a:solidFill></a:ln></a:insideH></a:tcBdr>"
            + "<a:fill><a:solidFill><a:srgbClr val=\"EEEEEE\"/></a:solidFill></a:fill></a:tcStyle></a:wholeTbl>"
            + "<a:firstRow><a:tcTxStyle b=\"on\"><a:schemeClr val=\"lt1\"/></a:tcTxStyle><a:tcStyle><a:fill><a:solidFill><a:schemeClr val=\"accent1\"/></a:solidFill></a:fill></a:tcStyle></a:firstRow>"
            + "</a:tblStyle></a:tblStyleLst>";
        string cell(string t, string pr = "") => $"<a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>{t}</a:t></a:r></a:p></a:txBody><a:tcPr{pr}</a:tc>";
        string tbl = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"Table\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"2000\" cy=\"1000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">"
            + $"<a:tbl><a:tblPr firstRow=\"1\" bandRow=\"1\"><a:tableStyleId>{StyleId}</a:tableStyleId></a:tblPr><a:tblGrid><a:gridCol w=\"1000\"/><a:gridCol w=\"1000\"/></a:tblGrid>"
            + "<a:tr h=\"370840\">" + cell("Head 1", "/>") + cell("Head 2", "/>") + "</a:tr>"
            + "<a:tr h=\"370840\">" + cell("a", " anchor=\"ctr\" marL=\"0\"><a:solidFill><a:srgbClr val=\"123456\"/></a:solidFill></a:tcPr>") + cell("b", "/>") + "</a:tr>"
            + "</a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        using Presentation p = new DeckBuilder { TableStylesXml = styles }.Slide(tbl.Replace("<a:tcPr/></a:tc>", "<a:tcPr/></a:tc>")).Load();
        var t = Assert.IsType<TableShape>(p.Slides[0].Shapes[0]).Table;
        Assert.Equal("Example Style", t.StyleName);
        Assert.Equal(new long[] { 1000, 1000 }, t.ColumnWidths);
        TableCell head = t.Rows[0].Cells[0], a = t.Rows[1].Cells[0], b = t.Rows[1].Cells[1];
        Assert.Equal("#336699", ((SolidFill)head.Fill).Color.ToHex());
        Assert.True(head.Text.Paragraphs[0].Runs[0].Font.Bold);
        Assert.Equal("#FFFFFF", ((SolidFill)head.Text.Paragraphs[0].Runs[0].Font.Fill).Color.ToHex());
        Assert.Equal("#123456", ((SolidFill)a.Fill).Color.ToHex());
        Assert.Equal(TextAnchor.Middle, a.Text.Properties.Anchor);
        Assert.Equal(0, a.Text.Properties.Insets.Left);
        Assert.Equal("#EEEEEE", ((SolidFill)b.Fill).Color.ToHex());
        Assert.False(b.Text.Paragraphs[0].Runs[0].Font.Bold);
        Assert.Equal("Body Sans", b.Text.Paragraphs[0].Runs[0].Font.Latin);
        // insideH applies between rows: the bottom of row 0 and the top of row 1, not the outer edges.
        Assert.NotNull(head.Borders.Bottom);
        Assert.Null(head.Borders.Top);
        Assert.NotNull(a.Borders.Top);
        Assert.Null(a.Borders.Bottom);
        Assert.Equal("a\tb\n", p.ExtractText().Split('\n', 3)[2]);
    }

    [Fact]
    public void Missing_table_style_warns()
    {
        string tbl = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"T\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"1\" cy=\"1\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">"
            + "<a:tbl><a:tblPr><a:tableStyleId>{00000000-0000-0000-0000-000000000000}</a:tableStyleId></a:tblPr><a:tblGrid><a:gridCol w=\"1\"/></a:tblGrid>"
            + "<a:tr h=\"1\"><a:tc><a:txBody><a:bodyPr/><a:p/></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        using Presentation p = new DeckBuilder().Slide(tbl).Load();
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.MissingTableStyle);
    }

    [Fact]
    public void Chart_is_unsupported_with_warning()
    {
        string chart = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"6\" name=\"Chart\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"10\" y=\"20\"/><a:ext cx=\"30\" cy=\"40\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\">"
            + "<c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" r:id=\"rIdC\"/></a:graphicData></a:graphic></p:graphicFrame>";
        using Presentation p = new DeckBuilder().Slide(chart).Load();
        var u = Assert.IsType<UnsupportedShape>(p.Slides[0].Shapes[0]);
        Assert.Equal(UnsupportedKind.Chart, u.Kind);
        Assert.Equal(new EmuRect(10, 20, 30, 40), u.Bounds);
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn);
    }

    [Fact]
    public void Markup_compatibility_takes_fallback_for_unknown_namespace()
    {
        string mc = "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\">"
            + "<mc:Choice Requires=\"a14\">" + TextBox(7, Para("maths")) + "</mc:Choice><mc:Fallback>" + TextBox(8, Para("fallback")) + "</mc:Fallback></mc:AlternateContent>";
        using Presentation p = new DeckBuilder().Slide(mc).Load();
        var s = Assert.IsType<AutoShape>(Assert.Single(p.Slides[0].Shapes));
        Assert.Equal("fallback", s.Text!.Text);
    }

    [Fact]
    public void Notes_and_legacy_comments()
    {
        string notes = $"<p:notes {Ns}><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Notes\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"body\" idx=\"1\"/></p:nvPr></p:nvSpPr><p:spPr/>"
            + "<p:txBody><a:bodyPr/><a:p><a:r><a:t>Say hello</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:notes>";
        string comments = $"<p:cmLst {Ns}><p:cm authorId=\"0\" dt=\"2026-02-03T04:05:06.000\" idx=\"1\"><p:pos x=\"10\" y=\"20\"/><p:text>Check  this</p:text></p:cm></p:cmLst>";
        string authors = $"<p:cmAuthorLst {Ns}><p:cmAuthor id=\"0\" name=\"Jane Example\" initials=\"JE\" lastIdx=\"1\" clrIdx=\"0\"/></p:cmAuthorLst>";
        var b = new DeckBuilder
        {
            PresentationExtra = "",
        };
        b.Slide("", rels: new[]
        {
            ("rIdN", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/notesSlide", "../notesSlides/notesSlide1.xml", false),
            ("rIdC", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/comments", "../comments/comment1.xml", false),
        })
            .Part("ppt/notesSlides/notesSlide1.xml", notes)
            .Part("ppt/comments/comment1.xml", comments)
            .Part("ppt/commentAuthors.xml", authors);
        byte[] bytes = b.Build();
        // The comment authors part is related from the presentation.
        bytes = AddPresentationRel(bytes, "rIdCA", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/commentAuthors", "commentAuthors.xml");
        using Presentation p = Presentation.Load(new MemoryStream(bytes));
        Assert.Equal("Say hello", p.Slides[0].Notes!.Text);
        SlideComment c = Assert.Single(p.Slides[0].Comments);
        Assert.Equal("Jane Example", c.Author);
        Assert.Equal("JE", c.Initials);
        Assert.Equal("Check  this", c.Text);
        Assert.Equal(new EmuPoint(10, 20), c.Position);
        string text = p.ExtractText(new TextExtractOptions { IncludeNotes = true, IncludeComments = true });
        Assert.Contains("Notes:\nSay hello\n", text);
        Assert.Contains("Comment (Jane Example): Check  this\n", text);
    }

    [Fact]
    public void Password_protected_deck_opens_with_password()
    {
        byte[] plain = new DeckBuilder().Slide(TextBox(2, Para("Secret"))).Build();
        using var enc = new MemoryStream();
        Chuvadi.Internal.Crypto.EncryptedPackageWriter.WriteEncrypted(enc, plain, "pa55", 1000);
        byte[] cfb = enc.ToArray();
        Assert.Equal(SlidesFormat.EncryptedPackage, Presentation.Sniff(cfb));

        var none = Assert.Throws<SlidesPasswordRequiredException>(() => Presentation.Load(new MemoryStream(cfb)));
        Assert.False(none.WrongPassword);
        var wrong = Assert.Throws<SlidesPasswordRequiredException>(() => Presentation.Load(new MemoryStream(cfb), "nope"));
        Assert.True(wrong.WrongPassword);
        using Presentation p = Presentation.Load(new MemoryStream(cfb), "pa55");
        Assert.True(p.WasEncrypted);
        Assert.Equal("Secret", ((AutoShape)p.Slides[0].Shapes[0]).Text!.Text);

        var spin = Assert.Throws<SlidesSecurityLimitException>(() =>
            Presentation.Load(new MemoryStream(cfb), "pa55", new SlidesReadOptions { MaxSpinCount = 10 }));
        Assert.Equal(SlidesLimit.SpinCount, spin.Limit);
    }

    [Fact]
    public void Macro_and_activex_are_reported()
    {
        using Presentation p = new DeckBuilder().Slide("")
            .Media("ppt/vbaProject.bin", new byte[] { 1, 2, 3 })
            .Media("ppt/activeX/activeX1.xml", new byte[] { 1 })
            .Media("ppt/embeddings/oleObject1.bin", new byte[] { 1 })
            .Load();
        Assert.True(p.ActiveContent.HasMacros);
        Assert.True(p.ActiveContent.HasActiveXControls);
        Assert.Equal(1, p.ActiveContent.EmbeddedObjects);
    }

    [Fact]
    public void Ppt_needs_the_legacy_package()
    {
        // A compound file with a "PowerPoint Document" stream.
        var root = new List<Chuvadi.Internal.Crypto.CfbContainer.Node>
        {
            new() { Name = "PowerPoint Document", Type = Chuvadi.Internal.Crypto.CfbContainer.TypeStream, Data = new byte[600] },
        };
        using var ms = new MemoryStream();
        Chuvadi.Internal.Crypto.CfbContainer.Write(ms, root);
        byte[] cfb = ms.ToArray();
        Assert.Equal(SlidesFormat.Ppt, Presentation.Sniff(cfb));
        var ex = Assert.Throws<SlidesUnsupportedException>(() => Presentation.Load(new MemoryStream(cfb)));
        Assert.Contains("Chuvadi.Slides.Legacy", ex.Message);
    }

    [Fact]
    public void Master_shapes_are_drawn_with_origin_unless_hidden()
    {
        string logo = TextBox(9, Para("Footer text"), x: 0, y: 6000000, cx: 1000, cy: 1000);
        var b = new DeckBuilder { MasterXml = DefaultMaster.Replace("</p:spTree></p:cSld><p:clrMap", logo + "</p:spTree></p:cSld><p:clrMap") };
        using Presentation p = b.Slide(TextBox(2, Para("Own"))).Slide("", slideAttrs: "showMasterSp=\"0\"").Load();
        Assert.Equal(2, p.Slides[0].Shapes.Count);
        Assert.Equal(ShapeOrigin.Master, p.Slides[0].Shapes[0].Origin);
        Assert.Equal(ShapeOrigin.Slide, p.Slides[0].Shapes[1].Origin);
        Assert.Empty(p.Slides[1].Shapes);
        Assert.DoesNotContain("Footer", p.ExtractText());
        Assert.Contains("Footer", p.ExtractText(new TextExtractOptions { IncludeMasterAndLayoutShapes = true }));
    }

    private static byte[] AddPresentationRel(byte[] package, string id, string type, string target)
    {
        using var ms = new MemoryStream();
        ms.Write(package);
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            var e = zip.GetEntry("ppt/_rels/presentation.xml.rels")!;
            string xml;
            using (var r = new StreamReader(e.Open())) xml = r.ReadToEnd();
            e.Delete();
            xml = xml.Replace("</Relationships>", $"<Relationship Id=\"{id}\" Type=\"{type}\" Target=\"{target}\"/></Relationships>");
            using var w = new StreamWriter(zip.CreateEntry("ppt/_rels/presentation.xml.rels").Open(), new System.Text.UTF8Encoding(false));
            w.Write(xml);
        }
        return ms.ToArray();
    }
}

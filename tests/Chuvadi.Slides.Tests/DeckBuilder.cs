using System.IO.Compression;
using System.Text;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// Builds small .pptx packages from hand-written XML, so every test's input is visible in the test. The defaults are a
/// minimal, valid deck: one theme (fictional colours and fonts), one master with title and body placeholders, one
/// layout, and the slides given.
/// </summary>
internal sealed class DeckBuilder
{
    public const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string Ns = $"xmlns:p=\"{P}\" xmlns:a=\"{A}\" xmlns:r=\"{R}\"";

    private readonly List<(string Xml, List<(string Id, string Type, string Target, bool External)> Rels)> _slides = new();
    private readonly Dictionary<string, byte[]> _extra = new();
    private readonly List<(string Part, string Xml)> _extraXml = new();

    public string ThemeXml { get; set; } = DefaultTheme;
    public string MasterXml { get; set; } = DefaultMaster;
    public string LayoutXml { get; set; } = DefaultLayout;
    public string? PresentationExtra { get; set; }
    /// <summary>Extra elements inside docProps/core.xml (D-505 property tests).</summary>
    public string? CoreExtra { get; set; }
    /// <summary>1.2.0 tests: a docProps/app.xml part (whole XML), with its root relationship.</summary>
    public string? AppXml { get; set; }
    /// <summary>1.2.0 tests: a docProps/custom.xml part (whole XML), with its root relationship.</summary>
    public string? CustomXml { get; set; }
    public string? TableStylesXml { get; set; }
    public string SlideSize { get; set; } = "<p:sldSz cx=\"12192000\" cy=\"6858000\"/>";

    /// <summary>Adds a slide with the given spTree content (shapes).</summary>
    public DeckBuilder Slide(string shapes, string? slideAttrs = null, string? bg = null,
        params (string Id, string Type, string Target, bool External)[] rels)
    {
        string xml = $"<p:sld {Ns}{(slideAttrs is null ? "" : " " + slideAttrs)}><p:cSld>{bg ?? ""}<p:spTree>"
            + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + shapes + "</p:spTree></p:cSld></p:sld>";
        return RawSlide(xml, rels);
    }

    public DeckBuilder RawSlide(string xml, params (string Id, string Type, string Target, bool External)[] rels)
    {
        var list = new List<(string, string, string, bool)>(rels)
        {
            ("rIdL", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout", "../slideLayouts/slideLayout1.xml", false),
        };
        _slides.Add((xml, list));
        return this;
    }

    public DeckBuilder Media(string part, byte[] bytes)
    {
        _extra[part] = bytes;
        return this;
    }

    public DeckBuilder Part(string part, string xml)
    {
        _extraXml.Add((part, xml));
        return this;
    }

    public byte[] Build()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var ct = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"png\" ContentType=\"image/png\"/>"
                + "<Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>");
            for (int i = 1; i <= _slides.Count; i++)
                ct.Append($"<Override PartName=\"/ppt/slides/slide{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>");
            ct.Append("</Types>");
            Add(zip, "[Content_Types].xml", ct.ToString());
            var rootRels = new List<(string, string, string, bool)>
            {
                ("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "ppt/presentation.xml", false),
                ("rId2", "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml", false),
            };
            if (AppXml is not null)
            {
                rootRels.Add(("rId3", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties", "docProps/app.xml", false));
                Add(zip, "docProps/app.xml", AppXml);
            }
            if (CustomXml is not null)
            {
                rootRels.Add(("rId4", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/custom-properties", "docProps/custom.xml", false));
                Add(zip, "docProps/custom.xml", CustomXml);
            }
            Add(zip, "_rels/.rels", Rels(rootRels.ToArray()));
            Add(zip, "docProps/core.xml", "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" "
                + "xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\"><dc:title>Quarterly  review </dc:title>"
                + "<dc:creator>Example Author</dc:creator><dcterms:created>2026-01-02T03:04:05Z</dcterms:created>" + (CoreExtra ?? "") + "</cp:coreProperties>");

            var presRels = new List<(string, string, string, bool)>
            {
                ("rIdM", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster", "slideMasters/slideMaster1.xml", false),
            };
            var ids = new StringBuilder();
            for (int i = 1; i <= _slides.Count; i++)
            {
                presRels.Add(($"rIdS{i}", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide", $"slides/slide{i}.xml", false));
                ids.Append($"<p:sldId id=\"{255 + i}\" r:id=\"rIdS{i}\"/>");
            }
            if (TableStylesXml is not null)
            {
                presRels.Add(("rIdT", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/tableStyles", "tableStyles.xml", false));
                Add(zip, "ppt/tableStyles.xml", TableStylesXml);
            }
            Add(zip, "ppt/presentation.xml", $"<p:presentation {Ns}><p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rIdM\"/></p:sldMasterIdLst>"
                + $"<p:sldIdLst>{ids}</p:sldIdLst>{SlideSize}<p:notesSz cx=\"6858000\" cy=\"9144000\"/>{PresentationExtra ?? ""}</p:presentation>");
            Add(zip, "ppt/_rels/presentation.xml.rels", Rels(presRels.ToArray()));
            Add(zip, "ppt/theme/theme1.xml", ThemeXml);
            Add(zip, "ppt/slideMasters/slideMaster1.xml", MasterXml);
            Add(zip, "ppt/slideMasters/_rels/slideMaster1.xml.rels", Rels(
                ("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout", "../slideLayouts/slideLayout1.xml", false),
                ("rId2", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme", "../theme/theme1.xml", false)));
            Add(zip, "ppt/slideLayouts/slideLayout1.xml", LayoutXml);
            Add(zip, "ppt/slideLayouts/_rels/slideLayout1.xml.rels", Rels(
                ("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster", "../slideMasters/slideMaster1.xml", false)));
            for (int i = 0; i < _slides.Count; i++)
            {
                Add(zip, $"ppt/slides/slide{i + 1}.xml", _slides[i].Xml);
                Add(zip, $"ppt/slides/_rels/slide{i + 1}.xml.rels", Rels(_slides[i].Rels.ToArray()));
            }
            foreach (var (part, bytes) in _extra)
            {
                ZipArchiveEntry e = zip.CreateEntry(part);
                using Stream s = e.Open();
                s.Write(bytes);
            }
            foreach (var (part, xml) in _extraXml) Add(zip, part, xml);
        }
        return ms.ToArray();
    }

    public Presentation Load(SlidesReadOptions? o = null) => Presentation.Load(new MemoryStream(Build()), o);

    private static void Add(ZipArchive zip, string name, string text)
    {
        ZipArchiveEntry e = zip.CreateEntry(name);
        using Stream s = e.Open();
        byte[] b = new UTF8Encoding(false).GetBytes(text);
        s.Write(b);
    }

    public static string Rels(params (string Id, string Type, string Target, bool External)[] rels)
    {
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        foreach (var (id, type, target, ext) in rels)
            sb.Append($"<Relationship Id=\"{id}\" Type=\"{type}\" Target=\"{target}\"{(ext ? " TargetMode=\"External\"" : "")}/>");
        return sb.Append("</Relationships>").ToString();
    }

    /// <summary>A text shape.</summary>
    public static string TextBox(int id, string paragraphs, long x = 914400, long y = 914400, long cx = 3657600, long cy = 914400,
        string geom = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", string extraSpPr = "", string? style = null)
        => $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"Box {id}\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr>"
            + $"<p:spPr><a:xfrm><a:off x=\"{x}\" y=\"{y}\"/><a:ext cx=\"{cx}\" cy=\"{cy}\"/></a:xfrm>{geom}{extraSpPr}</p:spPr>"
            + (style ?? "") + $"<p:txBody><a:bodyPr/><a:lstStyle/>{paragraphs}</p:txBody></p:sp>";

    /// <summary>A placeholder shape with no position of its own.</summary>
    public static string Placeholder(int id, string type, string paragraphs, string? idx = null)
        => $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"PH {id}\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"{type}\"{(idx is null ? "" : $" idx=\"{idx}\"")}/></p:nvPr></p:nvSpPr>"
            + $"<p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/>{paragraphs}</p:txBody></p:sp>";

    public static string Para(string text, string rPr = "", string pPr = "")
        => $"<a:p>{(pPr.Length > 0 ? pPr : "")}<a:r><a:rPr lang=\"en-US\"{rPr}/><a:t>{text}</a:t></a:r></a:p>";

    public const string DefaultTheme = $"<a:theme xmlns:a=\"{A}\" name=\"Example\"><a:themeElements>"
        + "<a:clrScheme name=\"Example\"><a:dk1><a:sysClr val=\"windowText\" lastClr=\"000000\"/></a:dk1><a:lt1><a:sysClr val=\"window\" lastClr=\"FFFFFF\"/></a:lt1>"
        + "<a:dk2><a:srgbClr val=\"1F2A44\"/></a:dk2><a:lt2><a:srgbClr val=\"E8E8E8\"/></a:lt2><a:accent1><a:srgbClr val=\"336699\"/></a:accent1>"
        + "<a:accent2><a:srgbClr val=\"CC6633\"/></a:accent2><a:accent3><a:srgbClr val=\"999999\"/></a:accent3><a:accent4><a:srgbClr val=\"FFCC00\"/></a:accent4>"
        + "<a:accent5><a:srgbClr val=\"6699CC\"/></a:accent5><a:accent6><a:srgbClr val=\"66AA44\"/></a:accent6><a:hlink><a:srgbClr val=\"0000EE\"/></a:hlink>"
        + "<a:folHlink><a:srgbClr val=\"551A8B\"/></a:folHlink></a:clrScheme>"
        + "<a:fontScheme name=\"Example\"><a:majorFont><a:latin typeface=\"Heading Sans\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont>"
        + "<a:minorFont><a:latin typeface=\"Body Sans\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme>"
        + "<a:fmtScheme name=\"Example\"><a:fillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>"
        + "<a:solidFill><a:schemeClr val=\"phClr\"><a:tint val=\"50000\"/></a:schemeClr></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:fillStyleLst>"
        + "<a:lnStyleLst><a:ln w=\"6350\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln><a:ln w=\"12700\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln>"
        + "<a:ln w=\"19050\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln></a:lnStyleLst><a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle>"
        + "<a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>"
        + "<a:bgFillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>"
        + "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>";

    public const string DefaultMaster = $"<p:sldMaster {Ns}><p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg><p:spTree>"
        + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Title\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr>"
        + "<p:spPr><a:xfrm><a:off x=\"838200\" y=\"365125\"/><a:ext cx=\"10515600\" cy=\"1325563\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"
        + "<p:txBody><a:bodyPr anchor=\"ctr\"/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Click to edit title</a:t></a:r></a:p></p:txBody></p:sp>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Body\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"body\" idx=\"1\"/></p:nvPr></p:nvSpPr>"
        + "<p:spPr><a:xfrm><a:off x=\"838200\" y=\"1825625\"/><a:ext cx=\"10515600\" cy=\"4351338\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"
        + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Click to edit text</a:t></a:r></a:p></p:txBody></p:sp>"
        + "</p:spTree></p:cSld><p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
        + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst>"
        + "<p:txStyles><p:titleStyle><a:lvl1pPr algn=\"l\"><a:defRPr sz=\"4400\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mj-lt\"/></a:defRPr></a:lvl1pPr></p:titleStyle>"
        + "<p:bodyStyle><a:lvl1pPr marL=\"228600\" indent=\"-228600\"><a:buFont typeface=\"Arial\"/><a:buChar char=\"•\"/><a:defRPr sz=\"2800\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mn-lt\"/></a:defRPr></a:lvl1pPr>"
        + "<a:lvl2pPr marL=\"685800\" indent=\"-228600\"><a:buFont typeface=\"Arial\"/><a:buChar char=\"–\"/><a:defRPr sz=\"2400\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mn-lt\"/></a:defRPr></a:lvl2pPr></p:bodyStyle>"
        + "<p:otherStyle><a:lvl1pPr><a:defRPr sz=\"1800\"/></a:lvl1pPr></p:otherStyle></p:txStyles></p:sldMaster>";

    public const string DefaultLayout = $"<p:sldLayout {Ns} type=\"obj\"><p:cSld name=\"Title and Content\"><p:spTree>"
        + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Title 1\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr><p:spPr/>"
        + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Click to edit title</a:t></a:r></a:p></p:txBody></p:sp>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Content 2\"/><p:cNvSpPr/><p:nvPr><p:ph idx=\"1\"/></p:nvPr></p:nvSpPr><p:spPr/>"
        + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Click to edit text</a:t></a:r></a:p></p:txBody></p:sp>"
        + "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>";
}

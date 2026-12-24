using System.IO.Compression;
using System.Text;

namespace Chuvadi.Slides.Tests;

/// <summary>Builds small .odp packages from hand-written XML (fictional content only).</summary>
internal sealed class OdpBuilder
{
    public const string Ns = "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" "
        + "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" "
        + "xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" "
        + "xmlns:xlink=\"http://www.w3.org/1999/xlink\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:meta=\"urn:oasis:names:tc:opendocument:xmlns:meta:1.0\" "
        + "xmlns:presentation=\"urn:oasis:names:tc:opendocument:xmlns:presentation:1.0\" xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\"";

    public string AutomaticStyles { get; set; } = "";
    public string CommonStyles { get; set; } = "";
    public string MasterShapes { get; set; } = "";
    public string? ManifestExtra { get; set; }
    public string PresentationDecls { get; set; } = "";
    /// <summary>Extra style:font-face declarations for content.xml (D-505 embedded-font tests).</summary>
    public string FontFaceDecls { get; set; } = "";
    /// <summary>1.2.0 tests: extra children of office:meta.</summary>
    public string MetaExtra { get; set; } = "";
    /// <summary>1.2.0 tests: content after the pages in office:presentation (presentation:settings).</summary>
    public string PresentationTail { get; set; } = "";
    /// <summary>D-540 tests: draw:layer-set elements in office:master-styles, after the master page.</summary>
    public string LayerSets { get; set; } = "";
    private readonly List<string> _pages = new();
    private readonly Dictionary<string, byte[]> _files = new();

    public OdpBuilder Page(string shapes, string attrs = "")
    {
        _pages.Add($"<draw:page draw:name=\"page{_pages.Count + 1}\" draw:master-page-name=\"Default\" {attrs}>{shapes}</draw:page>");
        return this;
    }

    public OdpBuilder File(string name, byte[] data)
    {
        _files[name] = data;
        return this;
    }

    public byte[] Build()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "mimetype", "application/vnd.oasis.opendocument.presentation", CompressionLevel.NoCompression);
            Add(zip, "META-INF/manifest.xml", "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">"
                + "<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"application/vnd.oasis.opendocument.presentation\"/>"
                + "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>" + (ManifestExtra ?? "") + "</manifest:manifest>");
            Add(zip, "styles.xml", $"<office:document-styles {Ns} office:version=\"1.3\"><office:styles>"
                + "<style:default-style style:family=\"graphic\"><style:graphic-properties draw:fill=\"none\" draw:stroke=\"none\"/><style:text-properties fo:font-size=\"18pt\" style:font-name=\"Body Serif\"/></style:default-style>"
                + CommonStyles + "</office:styles><office:automatic-styles><style:page-layout style:name=\"PM1\"><style:page-layout-properties fo:page-width=\"28cm\" fo:page-height=\"15.75cm\"/></style:page-layout>"
                + "<style:style style:name=\"Mdp1\" style:family=\"drawing-page\"><style:drawing-page-properties draw:fill=\"solid\" draw:fill-color=\"#fafafa\"/></style:style></office:automatic-styles>"
                + $"<office:master-styles><style:master-page style:name=\"Default\" style:page-layout-name=\"PM1\" draw:style-name=\"Mdp1\">{MasterShapes}</style:master-page>{LayerSets}</office:master-styles></office:document-styles>");
            Add(zip, "content.xml", $"<office:document-content {Ns} office:version=\"1.3\"><office:font-face-decls><style:font-face style:name=\"Body Serif\" svg:font-family=\"'Body Serif'\"/>{FontFaceDecls}</office:font-face-decls>"
                + $"<office:automatic-styles>{AutomaticStyles}</office:automatic-styles><office:body><office:presentation>{PresentationDecls}{string.Concat(_pages)}{PresentationTail}</office:presentation></office:body></office:document-content>");
            Add(zip, "meta.xml", $"<office:document-meta {Ns}><office:meta><dc:title>Plan  A</dc:title><meta:initial-creator>Jane Example</meta:initial-creator>"
                + "<meta:creation-date>2026-03-04T05:06:07</meta:creation-date>" + MetaExtra + "</office:meta></office:document-meta>");
            foreach (var (n, d) in _files)
            {
                using Stream s = zip.CreateEntry(n).Open();
                s.Write(d);
            }
        }
        return ms.ToArray();
    }

    public Presentation Load(SlidesReadOptions? o = null) => Presentation.Load(new MemoryStream(Build()), o);

    private static void Add(ZipArchive zip, string name, string text, CompressionLevel level = CompressionLevel.Optimal)
    {
        using Stream s = zip.CreateEntry(name, level).Open();
        s.Write(new UTF8Encoding(false).GetBytes(text));
    }
}

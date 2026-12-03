using System.IO.Compression;
using System.Text;

namespace Chuvadi.Internal.Tests.Packaging;

/// <summary>Builds small zips in memory for the package-reading tests (fictional content only).</summary>
internal static class PackageTestZip
{
    public static byte[] Build(params (string Name, string Text)[] entries)
        => Build(entries.Select(e => (e.Name, new UTF8Encoding(false).GetBytes(e.Text), CompressionLevel.Optimal)).ToArray());

    public static byte[] Build(params (string Name, byte[] Data, CompressionLevel Level)[] entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, data, level) in entries)
            {
                using Stream s = zip.CreateEntry(name, level).Open();
                s.Write(data, 0, data.Length);
            }
        }
        return ms.ToArray();
    }

    public const string ContentTypes = "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
        + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
        + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
        + "<Override PartName=\"/doc/main.xml\" ContentType=\"application/x-main+xml\"/></Types>";

    public static string Rels(string body) => "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + body + "</Relationships>";

    public static string Rel(string id, string target, string? mode = null, string type = "http://example.invalid/rel/main")
        => $"<Relationship Id=\"{id}\" Type=\"{type}\" Target=\"{target}\"" + (mode is null ? "" : $" TargetMode=\"{mode}\"") + "/>";

    /// <summary>A minimal valid package: content types, root rels to /doc/main.xml, the main part and its rels.</summary>
    public static List<(string, string)> Basic() => new()
    {
        ("[Content_Types].xml", ContentTypes),
        ("_rels/.rels", Rels(Rel("r1", "doc/main.xml"))),
        ("doc/main.xml", "<main>  text  </main>"),
        ("doc/_rels/main.xml.rels", Rels(Rel("a", "media/p.bin") + Rel("x", "https://example.invalid/", "External"))),
    };

    public static PackageReadLimits Strict(long? manifest = 1 << 20, int? depth = 64, long? elements = 100_000) => new()
    {
        MaxEntries = 1000,
        MaxTotalUncompressedBytes = 64L << 20,
        MaxCompressionRatio = 200,
        MaxManifestBytes = manifest,
        MaxXmlDepth = depth,
        Elements = new XmlElementBudget(elements),
    };
}

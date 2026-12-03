using System.IO;
using Chuvadi.Docs.Legacy;
using Chuvadi.Docs.Model;

// Compile-only check that Docs.Legacy builds for net10.0-android (D-429 T4). Nothing here runs at build time.
internal static class DocsLegacySmoke
{
    public static int RoundTrip(byte[] doc)
    {
        var d = LegacyDocument.Load(new MemoryStream(doc));
        var ms = new MemoryStream();
        d.SaveTo(ms);
        return Document.Load(new MemoryStream(ms.ToArray())).Blocks.Count;
    }
}

using System.IO.Compression;
using System.Text;
using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

/// <summary>ISO/IEC 29500 Strict: the same deck with every Transitional namespace and relationship type swapped for
/// its Strict (purl.oclc.org) counterpart reads to the same model.</summary>
public class StrictTests
{
    private static readonly (string From, string To)[] Map =
    {
        ("http://schemas.openxmlformats.org/presentationml/2006/main", "http://purl.oclc.org/ooxml/presentationml/main"),
        ("http://schemas.openxmlformats.org/drawingml/2006/main", "http://purl.oclc.org/ooxml/drawingml/main"),
        ("http://schemas.openxmlformats.org/officeDocument/2006/relationships", "http://purl.oclc.org/ooxml/officeDocument/relationships"),
    };

    private static byte[] ToStrict(byte[] transitional)
    {
        using var input = new ZipArchive(new MemoryStream(transitional), ZipArchiveMode.Read);
        using var ms = new MemoryStream();
        using (var output = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry e in input.Entries)
            {
                using var r = new StreamReader(e.Open(), Encoding.UTF8);
                string text = r.ReadToEnd();
                // The package-relationships namespace itself is the same in Strict; only the types and markup change.
                foreach (var (from, to) in Map) text = text.Replace(from, to, StringComparison.Ordinal);
                using var w = output.CreateEntry(e.FullName).Open();
                byte[] b = new UTF8Encoding(false).GetBytes(text);
                w.Write(b, 0, b.Length);
            }
        }
        return ms.ToArray();
    }

    [Fact]
    public void Strict_deck_reads_like_transitional()
    {
        byte[] t = new DeckBuilder().Slide(TextBox(2, Para("Strict  text "))).Slide(TextBox(2, Para("Second"))).Build();
        using Presentation a = Presentation.Load(new MemoryStream(t));
        using Presentation b = Presentation.Load(new MemoryStream(ToStrict(t)));
        Assert.Equal(SlidesFormat.Pptx, b.Format);
        Assert.Equal(a.Slides.Count, b.Slides.Count);
        Assert.Equal(a.Size, b.Size);
        Assert.Equal("Strict  text ", ((AutoShape)b.Slides[0].Shapes[0]).Text!.Text);
        Assert.Equal(a.ExtractText(), b.ExtractText());
    }
}

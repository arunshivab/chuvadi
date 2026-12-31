using System.Buffers.Binary;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0, G2 and G3 on a real Windows queue (WINDOWS-VERIFICATION 11x): Tamil clusters of both shapes, one text to
/// three glyphs and two characters to one glyph, that must stay searchable, and a face of a system font collection
/// (Cambria) embedded. Runs only on Windows with
/// CHUVADI_VECTOR_QUEUE set; the page is then checked by eye and by search in the queue's output file.
/// </summary>
public class V1QueueTests
{
    /// <summary>
    /// Glyph ids and advances from an sfnt's cmap (format 4), post (format 2.0 names), hmtx, hhea and head: enough to draw
    /// unshaped text, and to name a font's own ligature glyphs.
    /// </summary>
    internal sealed class SimpleFont
    {
        private readonly byte[] _data;
        private readonly Dictionary<uint, (int Offset, int Length)> _tables = new();

        public SimpleFont(byte[] data)
        {
            _data = data;
            int n = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(4));
            for (int i = 0; i < n; i++)
            {
                int rec = 12 + i * 16;
                _tables[BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec))] =
                    ((int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec + 8)), (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec + 12)));
            }
            UnitsPerEm = U16(Table("head") + 18);
        }

        public int UnitsPerEm { get; }

        private int Table(string tag) => _tables[BinaryPrimitives.ReadUInt32BigEndian(System.Text.Encoding.ASCII.GetBytes(tag))].Offset;

        private ushort U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(at));

        public ushort Glyph(char c)
        {
            int cmap = Table("cmap");
            int count = U16(cmap + 2);
            for (int i = 0; i < count; i++)
            {
                int rec = cmap + 4 + i * 8;
                int platform = U16(rec), encoding = U16(rec + 2);
                if (!(platform == 3 && encoding == 1) && platform != 0) continue;
                int sub = cmap + (int)BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(rec + 4));
                if (U16(sub) != 4) continue;
                int segX2 = U16(sub + 6);
                int ends = sub + 14, starts = ends + segX2 + 2, deltas = starts + segX2, ranges = deltas + segX2;
                for (int s = 0; s < segX2 / 2; s++)
                {
                    if (c > U16(ends + s * 2)) continue;
                    int start = U16(starts + s * 2);
                    if (c < start) return 0;
                    int delta = (short)U16(deltas + s * 2), range = U16(ranges + s * 2);
                    if (range == 0) return (ushort)(c + delta);
                    int g = U16(ranges + s * 2 + range + (c - start) * 2);
                    return g == 0 ? (ushort)0 : (ushort)(g + delta);
                }
            }
            return 0;
        }

        /// <summary>The glyph a post table (format 2.0) gives this name, or 0 when there is none.</summary>
        public ushort GlyphNamed(string name)
        {
            int post = Table("post");
            if (BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(post)) != 0x00020000) return 0;
            int glyphs = U16(post + 32);
            var names = new List<string>();
            int at = post + 34 + glyphs * 2, end = post + _tables[BinaryPrimitives.ReadUInt32BigEndian("post"u8)].Length;
            while (at < end)
            {
                int length = _data[at];
                names.Add(System.Text.Encoding.ASCII.GetString(_data, at + 1, length));
                at += 1 + length;
            }
            for (int g = 0; g < glyphs; g++)
            {
                int index = U16(post + 34 + g * 2);
                if (index >= 258 && index - 258 < names.Count && names[index - 258] == name) return (ushort)g;
            }
            return 0;
        }

        public double Advance(ushort glyph, double emSize)
        {
            int metrics = U16(Table("hhea") + 34);
            int at = Table("hmtx") + Math.Min(glyph, metrics - 1) * 4;
            return U16(at) * emSize / UnitsPerEm;
        }
    }

    /// <summary>A run of <paramref name="text"/>, one glyph per character, left to right.</summary>
    private static VectorGlyphRun Plain(VectorFont font, SimpleFont metrics, string text, double x, double y, double em)
    {
        var run = new VectorGlyphRun(font, em, new VectorSolidBrush(VectorColor.Black));
        foreach (char c in text)
        {
            ushort g = metrics.Glyph(c);
            double advance = metrics.Advance(g, em);
            run.Glyphs.Add(new VectorGlyph(g, x, y, advance, c.ToString()));
            x += advance;
        }
        return run;
    }

    /// <summary>The page for 11x. Public so the same page can be written to an XPS file off Windows.</summary>
    public static VectorPage Page(string? systemCollection)
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Chuvadi.slnx"))) root = Path.GetDirectoryName(root)!;
        byte[] tamilData = File.ReadAllBytes(Path.Combine(root, "src/Chuvadi.Fonts/Fonts/LiPi-Sans-Tamil-Regular.ttf"));
        byte[] latinData = File.ReadAllBytes(Path.Combine(root, "src/Chuvadi.Fonts.Liberation/Fonts/LiberationSans-Regular.ttf"));
        var tamil = new VectorFont(tamilData, "LiPi Sans Tamil");
        var latin = new VectorFont(latinData, "Liberation Sans");
        var tm = new SimpleFont(tamilData);
        var lm = new SimpleFont(latinData);
        var page = new VectorPage(595.28, 841.89);
        page.Elements.Add(Plain(latin, lm, "Chuvadi.Print 1.0.0 - G2 and G3 check", 50, 80, 18));

        // கொம்பு in the glyphs LiPi Sans Tamil's own GSUB gives for it (46, 18, 41, 88, 131 in version 2.004; D-1017):
        // கொ as ெ, க, ா (one cluster: two characters, three glyphs), then ம் as maprehalftamil and பு as pauvowelsigntamil
        // (two characters, one glyph each). Chuvadi.Print draws the glyphs it is given; shaping is the caller's. Drawn one
        // glyph per character instead, பு shows as ப with the bare ு sign, which a Tamil reader sees as wrong (D-1018).
        const double em = 40;
        double x = 50, y = 180;
        var run = new VectorGlyphRun(tamil, em, new VectorSolidBrush(VectorColor.Black));
        (ushort Glyph, string? Text, int Count)[] glyphs =
        {
            (tm.Glyph('ெ'), "கொ", 3), (tm.Glyph('க'), null, 1), (tm.Glyph('ா'), null, 1),
            (tm.GlyphNamed("maprehalftamil"), "ம்", 1), (tm.GlyphNamed("pauvowelsigntamil"), "பு", 1)
        };
        foreach ((ushort g, string? text, int count) in glyphs)
        {
            double advance = tm.Advance(g, em);
            run.Glyphs.Add(new VectorGlyph(g, x, y, advance, text, count));
            x += advance;
        }
        page.Elements.Add(run);
        page.Elements.Add(Plain(latin, lm, "Search the XPS (and the PDF) for «kombu» in Tamil: it must be found and copy as one word.", 50, 230, 11));

        if (systemCollection is not null && File.Exists(systemCollection))
        {
            byte[] ttc = File.ReadAllBytes(systemCollection);
            for (int face = 0; face < 2; face++)
            {
                var font = new VectorFont(ttc, Path.GetFileName(systemCollection) + " face " + face, face);
                if (!font.TryGetFaceData(out byte[]? data, out _)) continue;
                page.Elements.Add(Plain(font, new SimpleFont(data!), "Face " + face + " of " + Path.GetFileName(systemCollection) + ": embedded from a collection", 50, 300 + face * 40, 18));
            }
        }
        return page;
    }

    [Fact]
    public void The_page_builds_and_xps_can_write_it()
    {
        VectorPage page = Page(null);
        Assert.True(XpsWriter.CanWrite(page, out string? why), why);
        foreach (VectorGlyphRun run in page.Elements.OfType<VectorGlyphRun>())
            Assert.All(run.Glyphs, g => Assert.NotEqual(0, g.GlyphId)); // every character is in its font
        VectorGlyphRun tamil = page.Elements.OfType<VectorGlyphRun>().Single(r => r.Font.Name == "LiPi Sans Tamil");
        Assert.Equal(5, tamil.Glyphs.Count);
        Assert.Equal(3, tamil.Glyphs[0].ClusterGlyphCount);
        Assert.Equal("ம்", tamil.Glyphs[3].Text);
        Assert.Equal("பு", tamil.Glyphs[4].Text);
        Assert.All(new[] { tamil.Glyphs[3], tamil.Glyphs[4] }, g => Assert.Equal(1, g.ClusterGlyphCount));

        // The ligatures are the font's own glyphs, not the one-per-character ones (D-1018).
        byte[] tamilData = File.ReadAllBytes(Path.Combine(Root(), "src/Chuvadi.Fonts/Fonts/LiPi-Sans-Tamil-Regular.ttf"));
        var tm = new SimpleFont(tamilData);
        Assert.NotEqual(tm.Glyph('ம'), tamil.Glyphs[3].GlyphId);
        Assert.NotEqual(tm.Glyph('ப'), tamil.Glyphs[4].GlyphId);

        // Both cluster shapes reach the XPS markup: (2:3) for கொ, (2:1) for ம் and பு, and the whole word as the text.
        using var xps = new MemoryStream();
        XpsWriter.Write(new[] { page }, xps);
        xps.Position = 0;
        using var zip = new System.IO.Compression.ZipArchive(xps, System.IO.Compression.ZipArchiveMode.Read);
        string markup = string.Concat(zip.Entries.Where(e => e.FullName.EndsWith(".fpage", StringComparison.Ordinal))
                                                 .Select(e => new StreamReader(e.Open()).ReadToEnd()));
        System.Text.RegularExpressions.Match glyphsElement =
            System.Text.RegularExpressions.Regex.Match(markup, "<Glyphs [^>]*UnicodeString=\"கொம்பு\"[^>]*>");
        Assert.True(glyphsElement.Success, "no Glyphs element with the Tamil word");
        string indices = System.Text.RegularExpressions.Regex.Match(glyphsElement.Value, "Indices=\"([^\"]*)\"").Groups[1].Value;
        Assert.Matches("^\\(2:3\\)[0-9]+,[0-9.]+;[0-9]+,[0-9.]+;[0-9]+,[0-9.]+;\\(2:1\\)[0-9]+,[0-9.]+;\\(2:1\\)[0-9]+,[0-9.]+$", indices);
        Assert.Contains("(2:1)" + tamil.Glyphs[4].GlyphId + ",", indices);
    }

    private static string Root()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Chuvadi.slnx"))) root = Path.GetDirectoryName(root)!;
        return root;
    }

    [Fact]
    public void The_queue_named_in_CHUVADI_VECTOR_QUEUE_prints_tamil_clusters_and_a_collection_face()
    {
        string? queue = Environment.GetEnvironmentVariable("CHUVADI_VECTOR_QUEUE");
        if (string.IsNullOrEmpty(queue) || !OperatingSystem.IsWindows()) return;
        string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        VectorPage page = Page(Path.Combine(fonts, "cambria.ttc"));
        Assert.True(XpsWriter.CanWrite(page, out string? why), why);
        new WindowsXpsPrinterTarget(queue).PrintPages(new[] { page }, new PrintSettings(), "Chuvadi 1.0.0 G2 G3");
    }
}

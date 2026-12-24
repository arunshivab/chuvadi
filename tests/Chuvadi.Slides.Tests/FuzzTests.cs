using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// Deterministic mutation fuzzing (our own fuzzer; no outside tool). Seeds are small valid decks; mutators flip bytes,
/// truncate, and rewrite the XML inside zip entries (numbers to extreme values, duplicated and dropped elements,
/// broken markup). The rule: a load ends in a contract exception or a presentation, within a time limit per case, and
/// reading every picture and the text never escapes the contract either. The time box is set by
/// CHUVADI_FUZZ_SECONDS (default 20 per format here; long runs on a developer machine set it higher).
/// </summary>
public class FuzzTests
{
    private static int Seconds => int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_FUZZ_SECONDS"), out int s) ? s : 20;

    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==");

    private static byte[] PptxSeed()
    {
        string group = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"10\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
            + "<p:grpSpPr><a:xfrm rot=\"600000\" flipH=\"1\"><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"2000\" cy=\"2000\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"1000\" cy=\"1000\"/></a:xfrm></p:grpSpPr>"
            + TextBox(11, Para("in"), x: 500, y: 0, cx: 500, cy: 1000) + "</p:grpSp>";
        string geom = "<a:custGeom><a:avLst><a:gd name=\"adj\" fmla=\"val 25000\"/></a:avLst><a:gdLst><a:gd name=\"x1\" fmla=\"*/ w adj 100000\"/></a:gdLst>"
            + "<a:rect l=\"x1\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"100\" h=\"100\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo>"
            + "<a:arcTo wR=\"50\" hR=\"50\" stAng=\"10800000\" swAng=\"5400000\"/><a:quadBezTo><a:pt x=\"100\" y=\"0\"/><a:pt x=\"100\" y=\"100\"/></a:quadBezTo><a:close/></a:path></a:pathLst></a:custGeom>";
        string tbl = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"T\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"1000\" cy=\"1000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">"
            + "<a:tbl><a:tblPr firstRow=\"1\" bandRow=\"1\"/><a:tblGrid><a:gridCol w=\"500\"/><a:gridCol w=\"500\"/></a:tblGrid><a:tr h=\"100\"><a:tc gridSpan=\"2\"><a:txBody><a:bodyPr/><a:p><a:r><a:t>A</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc>"
            + "<a:tc hMerge=\"1\"><a:txBody><a:bodyPr/><a:p/></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        string pic = "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"P\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rIdI\"/><a:srcRect l=\"1000\"/><a:stretch/></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"10\" cy=\"10\"/></a:xfrm></p:spPr></p:pic>";
        string auto = "<a:pPr><a:buAutoNum type=\"alphaUcParenBoth\"/></a:pPr>";
        return new DeckBuilder()
            .Slide(Placeholder(2, "title", Para("Title")) + group + TextBox(3, Para("Hi", pPr: auto) + Para("there", pPr: auto), geom: geom) + tbl + pic,
                rels: ("rIdI", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", "../media/image1.png", false))
            .Media("ppt/media/image1.png", Png)
            .Slide(Placeholder(3, "body", Para("Body"), idx: "1"))
            .Build();
    }

    private static byte[] OdpSeed()
    {
        var b = new OdpBuilder
        {
            AutomaticStyles = "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"gradient\" draw:fill-gradient-name=\"g\" draw:stroke=\"solid\"/></style:style>"
                + "<text:list-style style:name=\"L1\"><text:list-level-style-number text:level=\"1\" style:num-format=\"i\"/></text:list-style>",
            CommonStyles = "<draw:gradient draw:name=\"g\" draw:style=\"radial\" draw:start-color=\"#000000\" draw:end-color=\"#ffffff\" draw:angle=\"450\"/>",
        };
        string shape = "<draw:custom-shape draw:style-name=\"gr1\" svg:x=\"0cm\" svg:y=\"0cm\" svg:width=\"2cm\" svg:height=\"1cm\" draw:transform=\"rotate (0.3) translate (1cm 1cm)\">"
            + "<draw:enhanced-geometry svg:viewBox=\"0 0 21600 21600\" draw:modifiers=\"5400\" draw:enhanced-path=\"M 0 0 L $0 0 W 0 0 21600 21600 0 0 21600 21600 T 10800 10800 5000 5000 0 180 X 0 0 Y 10 10 Q 1 1 2 2 G 10 10 0 90 Z N\">"
            + "<draw:equation draw:name=\"f0\" draw:formula=\"if(?f1, sin(pi/2)*$0, max(width, height))\"/><draw:equation draw:name=\"f1\" draw:formula=\"atan2(1,2)-abs(-3)\"/></draw:enhanced-geometry>"
            + "<text:list text:style-name=\"L1\"><text:list-item><text:p>a</text:p></text:list-item></text:list></draw:custom-shape>";
        string table = "<draw:frame svg:width=\"6cm\" svg:height=\"2cm\"><table:table><table:table-column table:number-columns-repeated=\"2\"/>"
            + "<table:table-row><table:table-cell table:number-columns-spanned=\"2\" table:number-rows-spanned=\"2\"><text:p>w</text:p></table:table-cell><table:covered-table-cell/></table:table-row>"
            + "<table:table-row table:number-rows-repeated=\"2\"><table:table-cell table:number-columns-repeated=\"2\"><text:p>r</text:p></table:table-cell></table:table-row></table:table></draw:frame>";
        string path = "<draw:path svg:width=\"1cm\" svg:height=\"1cm\" svg:viewBox=\"0 0 100 100\" svg:d=\"M0 0 h10 v10 c1 2 3 4 5 6 s 1 1 2 2 q 1 1 2 2 t 3 3 a 5 5 30 1 0 10 10 z\"/>";
        return b.Page(shape + table + path + "<draw:g><draw:rect svg:width=\"1cm\" svg:height=\"1cm\" draw:corner-radius=\"0.2cm\"/><draw:ellipse svg:width=\"1cm\" svg:height=\"1cm\" draw:kind=\"section\" draw:start-angle=\"10\" draw:end-angle=\"300\"/></draw:g>")
            .File("Pictures/a.png", Png).Build();
    }

    [Fact]
    public void Fuzz_pptx() => Run(PptxSeed(), 0x5EED01);

    [Fact]
    public void Fuzz_odp() => Run(OdpSeed(), 0x5EED02);

    [Fact]
    public void Seeds_are_valid()
    {
        using (Presentation p = Presentation.Load(new MemoryStream(PptxSeed())))
            Assert.Equal(2, p.Slides.Count);
        using (Presentation p = Presentation.Load(new MemoryStream(OdpSeed())))
            Assert.Single(p.Slides);
    }

    private static void Run(byte[] seed, int rngSeed)
    {
        var rng = new Random(rngSeed);
        var sw = Stopwatch.StartNew();
        int cases = 0;
        var options = new SlidesReadOptions { MaxElements = 200_000, MaxTextChars = 1 << 20 };
        // wall-clock: fuzz time budget
        while (sw.Elapsed.TotalSeconds < Seconds)
        {
            byte[] input = Mutate(seed, rng);
            cases++;
            var task = Task.Run(() => Exercise(input, options));
            if (!task.Wait(TimeSpan.FromSeconds(15)))
            {
                Save(input, rngSeed, cases);
                Assert.Fail($"Case {cases} (rng seed {rngSeed:X}) did not finish in 15 s.");
            }
            if (task.Result is Exception ex)
            {
                Save(input, rngSeed, cases);
                Assert.Fail($"Case {cases} (rng seed {rngSeed:X}) escaped the contract: {ex}");
            }
        }
        Assert.True(cases > 10, $"only {cases} cases ran");
    }

    /// <summary>Keeps a failing input for the bug report (CHUVADI_FUZZ_OUT, or the temp folder).</summary>
    private static void Save(byte[] input, int seed, int n)
    {
        string dir = Environment.GetEnvironmentVariable("CHUVADI_FUZZ_OUT") ?? Path.GetTempPath();
        File.WriteAllBytes(Path.Combine(dir, $"slides-fuzz-{seed:X}-{n}.bin"), input);
    }

    private static Exception? Exercise(byte[] input, SlidesReadOptions options)
    {
        try
        {
            using Presentation p = Presentation.Load(new MemoryStream(input), options);
            _ = p.ExtractText(new TextExtractOptions { IncludeNotes = true, IncludeComments = true, IncludeHiddenShapes = true, IncludeMasterAndLayoutShapes = true });
            foreach (Slide s in p.Slides)
                foreach (SlideShape sh in s.Shapes)
                    if (sh is PictureShape { Image.HasData: true } ps)
                        try { _ = ps.Image.ReadAllBytes(); } catch (SlidesFormatException) { }
            return null;
        }
        catch (SlidesFormatException)
        {
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private static byte[] Mutate(byte[] seed, Random rng)
    {
        switch (rng.Next(4))
        {
            case 0:
            {
                byte[] b = (byte[])seed.Clone();
                int flips = rng.Next(1, 20);
                for (int i = 0; i < flips; i++) b[rng.Next(b.Length)] ^= (byte)(1 << rng.Next(8));
                return b;
            }
            case 1:
                return seed[..rng.Next(seed.Length)];
            default:
                return MutateXml(seed, rng);
        }
    }

    private static readonly string[] Extremes =
    {
        "0", "-1", "2147483647", "-2147483648", "9223372036854775807", "99999999999999999999", "NaN", "1e308", "-0", "",
        "1.5", "abc", "21600000", "-21600000",
    };

    private static byte[] MutateXml(byte[] seed, Random rng)
    {
        var entries = new List<(string Name, byte[] Data)>();
        using (var src = new ZipArchive(new MemoryStream(seed), ZipArchiveMode.Read))
            foreach (ZipArchiveEntry e in src.Entries)
            {
                using var ms = new MemoryStream();
                using (Stream s = e.Open()) s.CopyTo(ms);
                entries.Add((e.FullName, ms.ToArray()));
            }
        int idx = rng.Next(entries.Count);
        if (entries[idx].Name.EndsWith(".xml", StringComparison.Ordinal) || entries[idx].Name.EndsWith(".rels", StringComparison.Ordinal))
        {
            string xml = Encoding.UTF8.GetString(entries[idx].Data);
            int ops = rng.Next(1, 6);
            for (int i = 0; i < ops; i++) xml = MutateText(xml, rng);
            entries[idx] = (entries[idx].Name, Encoding.UTF8.GetBytes(xml));
        }
        using var outMs = new MemoryStream();
        using (var dst = new ZipArchive(outMs, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, data) in entries)
            {
                using Stream s = dst.CreateEntry(name, name == "mimetype" ? CompressionLevel.NoCompression : CompressionLevel.Fastest).Open();
                s.Write(data);
            }
        return outMs.ToArray();
    }

    private static string MutateText(string xml, Random rng)
    {
        switch (rng.Next(5))
        {
            case 0:
            {
                // An attribute value to an extreme.
                int q = xml.IndexOf("=\"", rng.Next(Math.Max(1, xml.Length)), StringComparison.Ordinal);
                if (q < 0) return xml;
                int end = xml.IndexOf('"', q + 2);
                if (end < 0) return xml;
                return xml[..(q + 2)] + Extremes[rng.Next(Extremes.Length)] + xml[end..];
            }
            case 1:
            {
                // Duplicate an element (start tag to the matching end is too hard; duplicate a self-closing one).
                int s = xml.IndexOf('<', rng.Next(Math.Max(1, xml.Length)));
                if (s < 0) return xml;
                int e = xml.IndexOf("/>", s, StringComparison.Ordinal);
                if (e < 0 || xml.IndexOf('<', s + 1) < e) return xml;
                string el = xml[s..(e + 2)];
                return xml[..s] + string.Concat(Enumerable.Repeat(el, rng.Next(2, 50))) + xml[(e + 2)..];
            }
            case 2:
            {
                // Delete a span of characters.
                int s = rng.Next(Math.Max(1, xml.Length));
                int n = Math.Min(rng.Next(1, 40), xml.Length - s);
                return xml.Remove(s, Math.Max(0, n));
            }
            case 3:
            {
                // Swap two attribute names' values by renaming an attribute.
                string[] names = { "idx", "type", "lvl", "r:id", "r:embed", "gridSpan", "rowSpan", "rot", "w", "h", "sz", "prst", "draw:style-name", "table:number-columns-repeated" };
                string from = names[rng.Next(names.Length)], to = names[rng.Next(names.Length)];
                int at = xml.IndexOf(" " + from + "=", StringComparison.Ordinal);
                return at < 0 ? xml : xml[..(at + 1)] + to + xml[(at + 1 + from.Length)..];
            }
            default:
            {
                // Insert stray markup.
                string[] junk = { "<", "&", "]]>", "<!DOCTYPE x>", "</a:p>", "<a:p>", "\u0000", "&#0;", "<x:y/>" };
                int s = rng.Next(Math.Max(1, xml.Length));
                return xml.Insert(s, junk[rng.Next(junk.Length)]);
            }
        }
    }
}

using System.Text;
using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>
/// Mutation fuzzing of a deck carrying the programmable-tag records (comments, shape and outline numbering) and
/// system-colour references with modifications: every mutant must load or throw SlidesFormatException. Time-boxed by
/// CHUVADI_FUZZ_SECONDS (default 10).
/// </summary>
public class PptFeatureFuzzTests
{
    private static int Seconds => int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_FUZZ_SECONDS"), out int s) ? s : 10;

    private static byte[] Tag(string name, params byte[][] blob)
        => Container(0x138A, 0, Rec(0x0FBA, 0, Encoding.Unicode.GetBytes(name)), Rec(0x138B, 0, Concat(blob)));

    private static byte[] Item(int scheme, int start)
        => Concat(U32(0x03000000), BitConverter.GetBytes((short)1), BitConverter.GetBytes((ushort)scheme), BitConverter.GetBytes((short)start), U32(0x00100000), U32(0), U32(0x0062), new byte[8]);   // SI: lid 2 + bidi 2 + pp10 4

    private static byte[] Seed()
    {
        string text = "One\rTwo\rThree";
        byte[] pf = Concat(U32((1u << 0) | (1u << 7)), BitConverter.GetBytes((ushort)1), BitConverter.GetBytes((ushort)'*'));
        byte[] cf = Concat(U32(0x00000400), BitConverter.GetBytes((ushort)(1 << 10)));
        byte[] items = Rec(0x0FAC, 0, Concat(Item(3, 1), Item(7, 2)));
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288),
            Fopt((0x01C0, 0x00C08040), (0x0181, 0x108001F2), (0x0183, 0x1080A2F0), (0x0201, 0x100000F0)),
            clientData: Container(0xF011, 0, Container(0x1388, 0, Tag("___PPT9", items))),
            textbox: Textbox(TextHeader(4), TextChars(text), StyleRuns(text.Length, pf, (4, cf), (10, U32(0)))));
        byte[] body = Shape(1, 1026, 0xA20, SmallAnchor(0, 0, 576, 100), clientData: Placeholder(0x0E), textbox: Textbox(Rec(0x0F9E, 0, U32(0))));
        byte[] comment = Container(0x2EE0, 0, Rec(0x0FBA, 0, Encoding.Unicode.GetBytes("Jane Example")), Rec(0x0FBA, 1, Encoding.Unicode.GetBytes("Check")),
            Rec(0x0FBA, 2, Encoding.Unicode.GetBytes("JE")), Rec(0x2EE1, 0, Concat(U32(1), I16(2026, 1, 0, 2, 3, 4, 5, 6), U32(10, 20))));
        byte[] slideTags = Container(0x1388, 0, Tag("___PPT10", comment, comment));
        byte[] master9 = Rec(0x0FAD, 0, Concat(BitConverter.GetBytes((ushort)2), U32(0x03000000), BitConverter.GetBytes((short)1),
            BitConverter.GetBytes((ushort)4), BitConverter.GetBytes((short)1), U32(0), U32(0x02000000), BitConverter.GetBytes((short)1), U32(0)));
        byte[] docTags = Container(0x1388, 0, Tag("___PPT9", master9, Container(0x0FAE, 0, Rec(0x0FAF, 0, U32(256, 1)), items)));
        var (pictures, dg, pictureShapes) = PptPictureTests.Pictures();
        return BuildFull(new[] { new SlideSpec { Shapes = new[] { box, body, pictureShapes }, OutlineTexts = new[] { "Alpha\rBeta" },
            OutlineAtoms = new[] { StyleRuns(10, pf, (11, cf)) }, Extra = new[] { slideTags } } }, docExtras: new[] { docTags, dg }, pictures: pictures);
    }

    [Fact]
    public void Seed_reads_every_feature()
    {
        using Presentation p = Load(Seed());
        Assert.Equal(2, p.Slides[0].Comments.Count);
        var box = (AutoShape)p.Slides[0].Shapes[0];
        Assert.Equal("II.", box.Text!.Paragraphs[0].Bullet.Text);    // pp9rt 1: item 0 skipped, item 1 is romanUcPeriod from 2
        Assert.Equal("#204060", ((SolidFill)box.Fill).Color.ToHex());
    }

    [Fact]
    public void Mutants_stay_in_the_contract()
    {
        byte[] seed = Seed();
        var rng = new Random(0x5EED09);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int cases = 0;
        // wall-clock: fuzz time budget
        while (sw.Elapsed.TotalSeconds < Seconds)
        {
            byte[] b = (byte[])seed.Clone();
            for (int k = 0; k < rng.Next(1, 16); k++) b[rng.Next(b.Length)] = (byte)rng.Next(256);
            if (rng.Next(4) == 0) b = b[..rng.Next(b.Length)];
            cases++;
            try
            {
                using Presentation p = Load(b);
                _ = p.ExtractText(new TextExtractOptions { IncludeNotes = true, IncludeComments = true, IncludeMasterAndLayoutShapes = true });
                foreach (Slide sl in p.Slides)
                    foreach (SlideShape sh in sl.Shapes)
                        if (sh is PictureShape { Image: { HasData: true } img })
                            try { img.ReadAllBytes(); } catch (SlidesFormatException) { }
            }
            catch (SlidesFormatException)
            {
            }
        }
        Assert.True(cases > 100, "cases: " + cases);
    }
}

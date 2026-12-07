using System.Text;
using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>Automatic numbering in .ppt ([MS-PPT] §2.9.65 to §2.9.68, §2.9.60 to §2.9.62), built from the specification.</summary>
public class PptNumberingTests
{
    // PF exception: hasBullet + bulletChar.
    private static byte[] PfBullet => Concat(U32((1u << 0) | (1u << 7)), BitConverter.GetBytes((ushort)1), BitConverter.GetBytes((ushort)'*'));

    /// <summary>A TextCFException with only fontStyle, whose pp9rt is <paramref name="pp9rt"/>.</summary>
    private static byte[] CfRt(int pp9rt) => Concat(U32(0x00000400), BitConverter.GetBytes((ushort)(pp9rt << 10)));

    /// <summary>One StyleTextProp9: TextPFException9 (numbered or not, optional scheme and start), then empty CF9 and SI.</summary>
    private static byte[] Item(bool numbered, int? scheme = null, int start = 1)
    {
        uint mask = 0x02000000 | (scheme is null ? 0u : 0x01000000);
        byte[] pf = Concat(U32(mask), BitConverter.GetBytes((short)(numbered ? 1 : 0)),
            scheme is int sc ? Concat(BitConverter.GetBytes((ushort)sc), BitConverter.GetBytes((short)start)) : Array.Empty<byte>());
        return Concat(pf, U32(0), U32(0));
    }

    private static byte[] Tag(string name, params byte[][] blob)
        => Container(0x138A, 0, Rec(0x0FBA, 0, Encoding.Unicode.GetBytes(name)), Rec(0x138B, 0, Concat(blob)));

    private static byte[] ShapeTag(params byte[][] items) => Container(0xF011, 0, Container(0x1388, 0, Tag("___PPT9", Rec(0x0FAC, 0, Concat(items)))));

    private static IReadOnlyList<TextParagraph> Paras(Presentation p, int shape = 0) => ((AutoShape)p.Slides[0].Shapes[shape]).Text!.Paragraphs;

    [Fact]
    public void Shape_text_is_numbered_from_its_start_and_skips_empty_paragraphs()
    {
        string text = "One\rTwo\r\rThree";
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288), clientData: ShapeTag(Item(true, 0x07, 3)),
            textbox: Textbox(TextHeader(4), TextChars(text), StyleRuns(text.Length, PfBullet, (text.Length + 1, CfRt(0)))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }));
        IReadOnlyList<TextParagraph> ps = Paras(p);
        Assert.All(ps, x => Assert.Equal(BulletKind.AutoNumber, x.Bullet.Kind));
        Assert.Equal(new[] { "III.", "IV.", "", "V." }, ps.Select(x => x.Bullet.Text).ToArray());
        Assert.Equal("romanUcPeriod", ps[0].Bullet.NumberScheme);
        Assert.Equal(3, ps[0].Bullet.StartAt);
    }

    [Fact]
    public void Runs_choose_items_by_pp9rt_and_unmatched_items_are_skipped()
    {
        // Sequences: "A\r" with pp9rt 0, "B\r" with pp9rt 2, "C" with pp9rt 2 (same sequence as B).
        string text = "A\rB\rC";
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288),
            clientData: ShapeTag(Item(true, 0x02), Item(true, 0x00), Item(false)),
            textbox: Textbox(TextHeader(4), TextChars(text), StyleRuns(text.Length, PfBullet, (2, CfRt(0)), (2, CfRt(2)), (2, CfRt(2)))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }));
        IReadOnlyList<TextParagraph> ps = Paras(p);
        Assert.Equal("1)", ps[0].Bullet.Text);                   // item 0
        Assert.Equal(BulletKind.Character, ps[1].Bullet.Kind);   // item 1 ignored (1 % 16 != 2); item 2 says not numbered
        Assert.Equal("*", ps[2].Bullet.Text);
    }

    [Fact]
    public void Numbering_needs_a_bullet_and_defaults_to_arabic_period()
    {
        string text = "Plain\rListed";
        byte[] noBullet = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288), clientData: ShapeTag(Item(true)),
            textbox: Textbox(TextHeader(4), TextChars("Plain"), StyleRuns(5, U32(0), (6, CfRt(0)))));
        byte[] noScheme = Shape(202, 1026, 0xA00, SmallAnchor(0, 0, 576, 288), clientData: ShapeTag(Item(true)),
            textbox: Textbox(TextHeader(4), TextChars(text), StyleRuns(text.Length, PfBullet, (text.Length + 1, CfRt(0)))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { noBullet, noScheme } } }));
        Assert.Equal(BulletKind.None, Paras(p, 0)[0].Bullet.Kind);
        Assert.Equal(new[] { "1.", "2." }, Paras(p, 1).Select(x => x.Bullet.Text).ToArray());
        Assert.Equal("arabicPeriod", Paras(p, 1)[0].Bullet.NumberScheme);
    }

    [Fact]
    public void Outline_text_is_numbered_from_the_document_tag()
    {
        string text = "First\rSecond";
        byte[] body = Shape(1, 1025, 0xA20, SmallAnchor(0, 0, 576, 100), clientData: Placeholder(0x0E), textbox: Textbox(Rec(0x0F9E, 0, U32(0))));
        byte[] docTags = Container(0x1388, 0, Tag("___PPT9", Container(0x0FAE, 0,
            Rec(0x0FAF, 0, U32(999, 1)), Rec(0x0FAC, 0, Item(true, 0x00)),        // a slide that does not exist: ignored
            Rec(0x0FAF, 5, U32(256, 1)), Rec(0x0FAC, 0, Item(true, 0x00)),        // a text index that does not exist: ignored
            Rec(0x0FAF, 0, U32(256, 1)), Rec(0x0FAC, 0, Item(true, 0x09, 2)))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { body }, OutlineTexts = new[] { text },
            OutlineAtoms = new[] { StyleRuns(text.Length, PfBullet, (text.Length + 1, CfRt(0))) } } }, docExtras: new[] { docTags }));
        Assert.Equal(new[] { "b)", "c)" }, Paras(p).Select(x => x.Bullet.Text).ToArray());
    }

    [Fact]
    public void Damaged_items_cut_the_list()
    {
        string text = "A\rB";
        byte[] smartTagged = Concat(U32(0x02000000), BitConverter.GetBytes((short)1), U32(0), U32(0x0200));
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288), clientData: ShapeTag(smartTagged, new byte[5]),
            textbox: Textbox(TextHeader(4), TextChars(text), StyleRuns(text.Length, PfBullet, (text.Length + 1, CfRt(0)))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }));
        Assert.All(Paras(p), x => Assert.Equal(BulletKind.Character, x.Bullet.Kind));
    }

    /// <summary>A TextMasterStyle9Atom for text type <paramref name="type"/> with one level.</summary>
    private static byte[] Master9(int type, byte[] pf9)
        => Rec(0x0FAD, type, Concat(BitConverter.GetBytes((ushort)1), pf9, U32(0)));

    private static byte[] Pf9(bool? numbered, int? scheme = null, int start = 1)
    {
        uint mask = (numbered is null ? 0u : 0x02000000) | (scheme is null ? 0u : 0x01000000);
        return Concat(U32(mask), numbered is bool n ? BitConverter.GetBytes((short)(n ? 1 : 0)) : Array.Empty<byte>(),
            scheme is int sc ? Concat(BitConverter.GetBytes((ushort)sc), BitConverter.GetBytes((short)start)) : Array.Empty<byte>());
    }

    [Fact]
    public void Placeholder_text_inherits_numbering_from_the_master_and_the_document()
    {
        // Text type 0 (the builder's outline texts). The master says "numbered" without a scheme; the document gives
        // the scheme. The slide's own text says nothing about numbering.
        string text = "One\rTwo";
        byte[] title = Shape(1, 1025, 0xA20, SmallAnchor(0, 0, 576, 100), clientData: Placeholder(0x0D), textbox: Textbox(Rec(0x0F9E, 0, U32(0))));
        byte[] masterTags = Container(0x1388, 0, Tag("___PPT9", Master9(0, Pf9(true))));
        byte[] docTags = Container(0x1388, 0, Tag("___PPT9", Master9(0, Pf9(false, 0x01, 4))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { title }, OutlineTexts = new[] { text },
            OutlineAtoms = new[] { StyleRuns(text.Length, PfBullet, (text.Length + 1, CfRt(0))) } } },
            new MasterSpec { TextStyles = new[] { masterTags } }, docExtras: new[] { docTags }));
        Assert.Equal(new[] { "D.", "E." }, Paras(p).Select(x => x.Bullet.Text).ToArray());
    }

    [Fact]
    public void A_shape_that_is_not_a_placeholder_does_not_inherit()
    {
        string text = "One";
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288),
            textbox: Textbox(TextHeader(0), TextChars(text), StyleRuns(text.Length, PfBullet, (text.Length + 1, CfRt(0)))));
        byte[] masterTags = Container(0x1388, 0, Tag("___PPT9", Master9(0, Pf9(true, 0x03))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }, new MasterSpec { TextStyles = new[] { masterTags } }));
        Assert.Equal(BulletKind.Character, Paras(p)[0].Bullet.Kind);
    }

    [Fact]
    public void Picture_bullets_come_from_the_document_collection()
    {
        // StyleTextProp9 items: bulletBlipRef 0 and 5 (in the collection), 0xFFFF (null).
        byte[] Ref(ushort r) => Concat(U32(0x00800000), BitConverter.GetBytes(r), U32(0), U32(0));
        string text = "A\rB\rC";
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288), clientData: ShapeTag(Ref(0), Ref(5), Ref(0xFFFF)),
            textbox: Textbox(TextHeader(4), TextChars(text), StyleRuns(text.Length, PfBullet, (2, CfRt(0)), (2, CfRt(1)), (2, CfRt(2)))));
        // Entry 0 a bare BLIP; entry 1 an FBSE that embeds one (both are OfficeArtBStoreContainerFileBlocks, §2.9.73).
        byte[] blip = PptPictureTests.PngBlip();
        byte[] fbse = Rec(0xF007, 6, Concat(new byte[] { 6, 6 }, new byte[16], new byte[2], U32((uint)blip.Length, 1, 0), new byte[4], blip), 2);
        byte[] collection = Container(0x07F8, 0, Rec(0x07F9, 0, Concat(new byte[] { 6, 0 }, blip)), Rec(0x07F9, 5, Concat(new byte[] { 6, 0 }, fbse)));
        byte[] docTags = Container(0x1388, 0, Tag("___PPT9", collection));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }, docExtras: new[] { docTags }));
        IReadOnlyList<TextParagraph> ps = Paras(p);
        Assert.Equal(BulletKind.Picture, ps[0].Bullet.Kind);
        Assert.Equal(PptPictureTests.Png, ps[0].Bullet.Image!.ReadAllBytes());
        Assert.Equal(BulletKind.Picture, ps[1].Bullet.Kind);     // entry 5: the FBSE's embedded BLIP
        Assert.Equal(PptPictureTests.Png, ps[1].Bullet.Image!.ReadAllBytes());
        Assert.Equal(BulletKind.Character, ps[2].Bullet.Kind);   // null reference
    }
}

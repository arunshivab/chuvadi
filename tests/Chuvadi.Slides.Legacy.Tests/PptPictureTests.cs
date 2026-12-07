using System.IO.Compression;
using System.Text;
using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>.ppt pictures ([MS-PPT] §2.1.3, [MS-ODRAW] §2.2.20 to §2.2.32) and password-protected .ppt ([MS-PPT] §2.3.7),
/// built from the specifications (fictional content).</summary>
public class PptPictureTests
{
    public static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==");

    private static byte[] Uid(byte seed) => Enumerable.Range(0, 16).Select(i => (byte)(seed + i)).ToArray();

    public static byte[] PngBlip() => Rec(0xF01E, 0x6E0, Concat(Uid(1), new byte[] { 0xFF }, Png));

    /// <summary>A 1×1 24-bit DIB: BITMAPINFOHEADER then one padded row.</summary>
    public static readonly byte[] Dib = Concat(U32(40, 1, 1), I16(1, 24), U32(0, 4, 0, 0, 0, 0), new byte[] { 0x10, 0x20, 0x30, 0 });

    public static byte[] DibBlip() => Rec(0xF01F, 0x7A9, Concat(Uid(2), Uid(3), new byte[] { 0xFF }, Dib));   // two UIDs

    public static readonly byte[] Emf = Encoding.ASCII.GetBytes(" EMF fictional metafile records for the test, repeated repeated repeated.");

    public static byte[] EmfBlip()
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(Emf);
        byte[] packed = ms.ToArray();
        byte[] header = Concat(U32((uint)Emf.Length, 0, 0, 100, 100, 914400, 914400, (uint)packed.Length), new byte[] { 0x00, 0xFE });
        return Rec(0xF01A, 0x3D4, Concat(Uid(4), header, packed));
    }

    /// <summary>An FBSE pointing into the Pictures stream at <paramref name="offset"/>.</summary>
    public static byte[] Fbse(byte type, byte[] blip, uint offset, uint refs = 1)
        => Rec(0xF007, type, Concat(new[] { type, type }, Uid(9), new byte[2], U32((uint)blip.Length, refs, offset), new byte[4]), 2);

    /// <summary>The DrawingGroupContainer with a BStore of the given FBSE records.</summary>
    public static byte[] DrawingGroup(params byte[][] fbse)
        => Container(0x040B, 0, Container(0xF000, 0, Rec(0xF001, fbse.Length, Concat(fbse), 0xF)));

    public static byte[] Picture(uint id, int pib) => Shape(75, id, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt((0x4104, (uint)pib)));

    /// <summary>A deck with three pictures (PNG, DIB, compressed EMF), a picture fill, and a shape naming a missing entry.</summary>
    public static (byte[] Pictures, byte[] DrawingGroup, byte[] Slide) Pictures()
    {
        byte[] png = PngBlip(), dib = DibBlip(), emf = EmfBlip();
        byte[] stream = Concat(png, dib, emf);
        byte[] dg = DrawingGroup(Fbse(6, png, 0), Fbse(7, dib, (uint)png.Length), Fbse(2, emf, (uint)(png.Length + dib.Length)));
        byte[] fill = Shape(1, 1030, 0xA00, SmallAnchor(0, 0, 576, 576), Fopt((0x0180, 3), (0x4186, 1)));
        byte[] box = Shape(202, 1031, 0xA00, SmallAnchor(0, 0, 576, 100), textbox: Textbox(TextHeader(4), TextChars("Secret  title")));
        byte[] slide = Concat(Picture(1025, 1), Picture(1026, 2), Picture(1027, 3), Picture(1028, 9), fill, box);
        return (stream, dg, slide);
    }

    private static byte[] Deck(PptTestEncryption? enc = null, byte[]? summary = null)
    {
        var (stream, dg, shapes) = Pictures();
        return BuildFull(new[] { new SlideSpec { Shapes = new[] { shapes } } },
            docExtras: new[] { dg }, summary: summary, pictures: stream, encrypt: enc);
    }

    private static void CheckPictures(Presentation p)
    {
        var shapes = p.Slides[0].Shapes;
        var png = (PictureShape)shapes[0];
        Assert.Equal(ImageType.Png, png.Image!.Type);
        Assert.Equal(Png, png.Image.ReadAllBytes());
        var dib = (PictureShape)shapes[1];
        Assert.Equal(ImageType.Bmp, dib.Image!.Type);
        byte[] bmp = dib.Image.ReadAllBytes();
        Assert.Equal((byte)'B', bmp[0]);
        Assert.Equal((byte)'M', bmp[1]);
        Assert.Equal(14 + Dib.Length, bmp.Length);
        Assert.Equal(Dib, bmp[14..]);                                   // the stored bytes, unchanged
        Assert.Equal(54, BitConverter.ToInt32(bmp, 10));              // pixels after the 14 + 40 byte headers
        Assert.Equal(bmp.Length, dib.Image.Length);
        var emf = (PictureShape)shapes[2];
        Assert.Equal(ImageType.Emf, emf.Image!.Type);
        Assert.Equal(Emf, emf.Image.ReadAllBytes());                  // inflated
        Assert.Equal(Emf.Length, emf.Image.Length);
        Assert.Null(((PictureShape)shapes[3]).Image);                 // pib 9 does not exist
        var fill = (PictureFill)((AutoShape)shapes[4]).Fill;
        Assert.False(fill.Tile);
        Assert.Equal(Png, fill.Image!.ReadAllBytes());
    }

    [Fact]
    public void Pictures_are_read_from_the_pictures_stream()
    {
        using Presentation p = Load(Deck());
        CheckPictures(p);
        Assert.Contains("Secret  title", p.ExtractText(), StringComparison.Ordinal);
        Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.MissingPart);
        Assert.False(p.WasEncrypted);
    }

    [Theory]
    [InlineData(128, 4)]
    [InlineData(40, 2)]
    [InlineData(56, 3)]
    public void Password_protected_ppt_is_read_with_its_pictures(int keyBits, int major)
    {
        var enc = new PptTestEncryption("pass  word ⌘", keyBits, versionMajor: major);
        byte[] file = Deck(enc);
        Assert.Equal(SlidesFormat.Ppt, Presentation.Sniff(file));
        using Presentation p = LegacySlides.Load(new MemoryStream(file), "pass  word ⌘");
        Assert.True(p.WasEncrypted);
        Assert.Contains("Secret  title", p.ExtractText(), StringComparison.Ordinal);
        CheckPictures(p);
    }

    [Fact]
    public void Missing_and_wrong_passwords()
    {
        byte[] file = Deck(new PptTestEncryption("right"));
        var none = Assert.Throws<SlidesPasswordRequiredException>(() => Load(file));
        Assert.False(none.WrongPassword);
        var wrong = Assert.Throws<SlidesPasswordRequiredException>(() => LegacySlides.Load(new MemoryStream(file), "Right"));
        Assert.True(wrong.WrongPassword);
        var tooLong = Assert.Throws<SlidesPasswordRequiredException>(() => LegacySlides.Load(new MemoryStream(file), new string('x', 256)));
        Assert.True(tooLong.WrongPassword);
        // The core package never reads .ppt, password or not.
        Assert.Throws<SlidesUnsupportedException>(() => Presentation.Load(new MemoryStream(file), "right"));
    }

    [Fact]
    public void Document_properties_follow_fDocProps()
    {
        byte[] summary = Summary(1252, Encoding.Latin1.GetBytes("Plain title"), Encoding.Latin1.GetBytes("Plain author"));
        using (Presentation clear = LegacySlides.Load(new MemoryStream(Deck(new PptTestEncryption("pw", docPropsInClear: true), summary)), "pw"))
            Assert.Equal("Plain title", clear.Properties.Title);
        // Without fDocProps the properties would be in the encrypted summary stream, which is not read (point 15):
        // a stray SummaryInformation stream is not trusted either.
        using Presentation hidden = LegacySlides.Load(new MemoryStream(Deck(new PptTestEncryption("pw"), summary)), "pw");
        Assert.Null(hidden.Properties.Title);
    }

    [Fact]
    public void Damaged_encrypted_files_stay_in_the_contract()
    {
        byte[] file = Deck(new PptTestEncryption("pw"));
        var rng = new Random(0x5EED11);
        for (int i = 0; i < 400; i++)
        {
            byte[] b = (byte[])file.Clone();
            for (int k = 0; k < rng.Next(1, 8); k++) b[rng.Next(b.Length)] ^= (byte)rng.Next(1, 256);
            if (i % 5 == 0) b = b[..rng.Next(b.Length)];
            try
            {
                using Presentation p = LegacySlides.Load(new MemoryStream(b), "pw");
                foreach (Slide s in p.Slides)
                    foreach (SlideShape sh in s.Shapes)
                        if (sh is PictureShape { Image: { } img })
                            try { img.ReadAllBytes(); } catch (SlidesFormatException) { }
            }
            catch (SlidesFormatException)
            {
            }
        }
    }

    [Fact]
    public void Picture_limits_apply()
    {
        var o = new SlidesReadOptions { MaxBlipBytes = 50 };
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => Load(Deck(), o));
        Assert.Equal(SlidesLimit.BlipBytes, ex.Limit);
        using Presentation p = Load(Deck(), new SlidesReadOptions { MaxImageBytes = 20 });
        var big = Assert.Throws<SlidesSecurityLimitException>(() => ((PictureShape)p.Slides[0].Shapes[2]).Image!.ReadAllBytes());
        Assert.Equal(SlidesLimit.ImageBytes, big.Limit);
    }

    [Fact]
    public void Linked_pictures_are_reported_never_fetched()
    {
        byte[] Name(string s) => Encoding.Unicode.GetBytes(s + "\0");
        var (stream, dg, _) = Pictures();
        byte[] url = Shape(75, 1025, 0xA00, SmallAnchor(0, 0, 576, 576),
            FoptWith(new (ushort, uint)[] { (0x0106, 2) }, (0x0105, Name("https://example.invalid/picture.png"))));
        byte[] fileWithCopy = Shape(75, 1026, 0xA00, SmallAnchor(0, 0, 576, 576),
            FoptWith(new (ushort, uint)[] { (0x4104, 1), (0x0106, 1) }, (0x0105, Name("C:\\Example\\photo.png"))));
        byte[] comment = Shape(75, 1027, 0xA00, SmallAnchor(0, 0, 576, 576),
            FoptWith(new (ushort, uint)[] { (0x4104, 1) }, (0x0105, Name("just a comment"))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Concat(url, fileWithCopy, comment) } } },
            docExtras: new[] { dg }, pictures: stream));
        var a = (PictureShape)p.Slides[0].Shapes[0];
        Assert.Equal("https://example.invalid/picture.png", a.Image!.LinkedTarget);
        Assert.False(a.Image.HasData);
        var b = (PictureShape)p.Slides[0].Shapes[1];
        Assert.Equal("C:\\Example\\photo.png", b.Image!.LinkedTarget);
        Assert.Equal(Png, b.Image.ReadAllBytes());                       // the stored copy is still shown
        Assert.Null(((PictureShape)p.Slides[0].Shapes[2]).Image!.LinkedTarget);
        Assert.Equal(new[] { "https://example.invalid/picture.png", "C:\\Example\\photo.png" },
            p.ActiveContent.ExternalReferences.Where(r => r.Kind == ExternalReferenceKind.LinkedImage).Select(r => r.Target).ToArray());
    }
}

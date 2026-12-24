using System.Text;
using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>
/// N4 census (D-515) and the 1.1.0 rev2 fix (D-518): where a .ppt keeps embedded fonts and document-level tags, and
/// what the reader does with each place.
///
/// Spec facts used (all from [MS-PPT], checked 14 Dec 2026):
/// - §2.9.9 FontCollectionEntry: a FontEntityAtom (76 bytes) then up to four optional FontEmbedDataBlob records,
///   fontEmbedData1..4 = regular, bold, italic, bold-italic.
/// - §2.11.5 FontEmbedDataBlob: recVer 0, recInstance 0..3, data = Embedded OpenType font data, length rh.recLen.
/// - §2.9.8 FontCollectionContainer (RT_FontCollection 0x07D5) in the DocumentTextInfoContainer (RT_Environment).
/// - §2.9.11 FontCollection10Container (RT_FontCollection10 0x07D6, recVer 0xF, recInstance 0) is the optional
///   first record of §2.4.23.6 PP10DocBinaryTagExtension (tag "___PPT10", data in RT_BinaryTagDataBlob 0x138B).
/// - §3.6.1: the DocProgTagsContainer (RT_ProgTags 0x1388) is inside the DocInfoListContainer (RT_List 0x07D0),
///   not a direct child of the DocumentContainer.
/// Record-type values are from §2.13.24 RecordType.
///
/// The C_ tests are controls and pass on 1.1.0 rev1 and rev2. The R2_ tests are the two findings of the N4 census
/// (slides-n4-font-census-and-n2-n5-outline-d515-r2): each FAILS on 1.1.0 rev1 and passes on rev2 (D-518).
/// </summary>
public class PptFontCensusTests
{
    private static string? Feature(SlidesWarning w) => w.GetType().GetProperty("Feature")?.GetValue(w) as string;

    // Copies of the PptPhase2Tests / PptNumberingTests helpers (private there).
    private static byte[] Cf(bool bold, int font, ushort size, byte r, byte g, byte b, byte index = 0xFE)
        => Concat(U32((1u << 0) | (1u << 16) | (1u << 17) | (1u << 18)), BitConverter.GetBytes((ushort)(bold ? 1 : 0)),
            BitConverter.GetBytes((ushort)font), BitConverter.GetBytes(size), new[] { r, g, b, index });

    private static byte[] PfBullet(char bullet, ushort align)
        => Concat(U32((1u << 0) | (1u << 7) | (1u << 11)), BitConverter.GetBytes((ushort)1), BitConverter.GetBytes((ushort)bullet), BitConverter.GetBytes(align));

    private static byte[] PfBullet0 => Concat(U32((1u << 0) | (1u << 7)), BitConverter.GetBytes((ushort)1), BitConverter.GetBytes((ushort)'*'));

    private static byte[] CfRt(int pp9rt) => Concat(U32(0x00000400), BitConverter.GetBytes((ushort)(pp9rt << 10)));

    private static int FontWarnings(Presentation p) => p.Warnings.Count(w => Feature(w) == "embedded-font");

    private static byte[] Entity(int index, string face)
        => Rec(0x0FB7, index, Concat(Encoding.Unicode.GetBytes(face.PadRight(32, '\0')), new byte[4]));

    // Fictional, non-font bytes: the reader must neither interpret nor alter them.
    private static byte[] Blob(int style, byte fill, int length = 16) => Rec(0x0FB8, style, Enumerable.Repeat(fill, length).ToArray());

    private static byte[] Tag(string name, params byte[][] blob)
        => Container(0x138A, 0, Rec(0x0FBA, 0, Encoding.Unicode.GetBytes(name)), Rec(0x138B, 0, Concat(blob)));

    private static byte[] Box(string text, int fontIndex)
        => Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288),
            textbox: Textbox(TextHeader(4), TextChars(text), StyleRuns(text.Length, PfBullet('*', 1), (text.Length + 1, Cf(false, fontIndex, 18, 0, 0, 0)))));

    private static string? RunFace(Presentation p) => ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].Runs[0].Font.Latin;

    private static byte[] Environment(params byte[][] entries) => Container(0x07D5, 0, entries);

    private static readonly byte[] PlainFonts = Environment(Entity(0, "Example Sans"), Entity(1, "Example Serif"));

    // ---- Controls: the Environment font collection (§2.9.8) ----

    [Fact]
    public void C_Environment_blobs_are_listed_as_stored_and_do_not_shift_font_indexes()
    {
        // 1.2.0 (N4): the blobs are listed in EmbeddedFonts (1.1.0 reported them). Style from recInstance (§2.11.5).
        byte[] fonts = Environment(
            Entity(0, "Example Sans"), Blob(0, 0x11), Blob(1, 0x22), Blob(2, 0x33), Blob(3, 0x44),
            Entity(1, "Example Serif"), Blob(1, 0x55));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Box("Serif text", 1) } } }, fontCollection: fonts));
        Assert.Equal("Example Serif", RunFace(p));
        Assert.Equal(0, FontWarnings(p));
        Assert.Equal(new[] { ("Example Sans", EmbeddedFontStyle.Regular), ("Example Sans", EmbeddedFontStyle.Bold), ("Example Sans", EmbeddedFontStyle.Italic),
            ("Example Sans", EmbeddedFontStyle.BoldItalic), ("Example Serif", EmbeddedFontStyle.Bold) }, p.EmbeddedFonts.Select(f => (f.Typeface, f.Style)));
        Assert.All(p.EmbeddedFonts, f => Assert.Equal("PowerPoint Document", f.PartName));
        Assert.All(p.EmbeddedFonts, f => Assert.Null(f.ContentType));
        Assert.All(p.EmbeddedFonts, f => Assert.Equal(16, f.Length));
        Assert.Equal(Enumerable.Repeat((byte)0x33, 16), p.EmbeddedFonts[2].ReadAllBytes());   // the bytes exactly as stored
        Assert.Equal(Enumerable.Repeat((byte)0x55, 16), p.EmbeddedFonts[4].ReadAllBytes());
        Assert.All(p.EmbeddedFonts, f => Assert.False(f.IsSubset));
    }

    [Fact]
    public void Subset_flag_is_carried()
    {
        // FontEntityAtom: fEmbedSubsetted is bit 0 of the byte after lfCharSet (§2.9.10).
        byte[] entity = Rec(0x0FB7, 0, Concat(Encoding.Unicode.GetBytes("Example Sub".PadRight(32, '\0')), new byte[] { 0, 1, 0, 0 }));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Box("x", 0) } } }, fontCollection: Environment(entity, Blob(0, 0x77))));
        Assert.True(Assert.Single(p.EmbeddedFonts).IsSubset);
    }

    [Fact]
    public void Font_larger_than_the_limit_throws_on_read_only()
    {
        byte[] fonts = Environment(Entity(0, "Example Big"), Blob(0, 0x12, 64));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Box("x", 0) } } }, fontCollection: fonts),
            new SlidesReadOptions { MaxImageBytes = 32 });
        EmbeddedFont f = Assert.Single(p.EmbeddedFonts);
        Assert.Equal(64, f.Length);
        Assert.Throws<SlidesSecurityLimitException>(() => f.ReadAllBytes());
    }

    [Fact]
    public void C_No_blob_no_warning()
    {
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Box("Sans text", 0) } } }, fontCollection: PlainFonts));
        Assert.Equal("Example Sans", RunFace(p));
        Assert.Equal(0, FontWarnings(p));
    }

    [Fact]
    public void C_Malformed_blobs_load_and_are_reported()
    {
        // A blob before any entity and a blob with recInstance 5 (outside §2.11.5's 0..3) are reported and not listed;
        // an empty blob is listed as stored (length 0).
        byte[] fonts = Environment(
            Blob(0, 0x11), Entity(0, "Example Sans"), Blob(5, 0x22), Blob(0, 0x00, 0), Entity(1, "Example Serif"));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Box("Serif text", 1) } } }, fontCollection: fonts));
        Assert.Equal("Example Serif", RunFace(p));
        Assert.Equal(2, FontWarnings(p));
        EmbeddedFont f = Assert.Single(p.EmbeddedFonts);
        Assert.Equal(("Example Sans", EmbeddedFontStyle.Regular, 0L), (f.Typeface, f.Style, f.Length));
    }

    // ---- R2: the PP10 font collection (§2.4.23.6 / §2.9.11) ----

    [Fact]
    public void R2_PP10_font_collection_in_DocInfoList_is_reported()
    {
        // The placement §3.6.1 describes: Document → DocInfoList (0x07D0) → ProgTags → "___PPT10" → FontCollection10.
        byte[] pp10 = Container(0x07D6, 0, Entity(0, "Example Extra"), Blob(0, 0x66));
        byte[] docInfo = Container(0x07D0, 0, Container(0x1388, 0, Tag("___PPT10", pp10)));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Box("Sans text", 0) } } },
            docExtras: new[] { docInfo }, fontCollection: PlainFonts));
        // Reported in 1.1.0 rev2; listed in 1.2.0 (N4). Font names here do not join the run font list.
        Assert.Equal(1, FontWarnings(p) + p.EmbeddedFonts.Count(f => f.Typeface == "Example Extra"));
        Assert.Contains(p.EmbeddedFonts, f => f.Typeface == "Example Extra" && f.Style == EmbeddedFontStyle.Regular);
    }

    [Fact]
    public void R2_PP10_font_collection_as_direct_document_child_is_reported()
    {
        // Same records with the ProgTags directly under the Document (where 1.1.0 rev1 looked): isolates the container gap
        // from the placement gap.
        byte[] pp10 = Container(0x07D6, 0, Entity(0, "Example Extra"), Blob(0, 0x66));
        byte[] tags = Container(0x1388, 0, Tag("___PPT10", pp10));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Box("Sans text", 0) } } },
            docExtras: new[] { tags }, fontCollection: PlainFonts));
        // Reported in 1.1.0 rev2; listed in 1.2.0 (N4). Font names here do not join the run font list.
        Assert.Equal(1, FontWarnings(p) + p.EmbeddedFonts.Count(f => f.Typeface == "Example Extra"));
        Assert.Contains(p.EmbeddedFonts, f => f.Typeface == "Example Extra" && f.Style == EmbeddedFontStyle.Regular);
    }

    // ---- Boundary controls for the future fix: no font data, no warning ----

    [Fact]
    public void C_PP10_font_names_without_blobs_are_not_reported()
    {
        // FontEntityAtom with fEmbedSubsetted set (§2.9.10: bit 0 of the byte after lfCharSet) but no blob: a flag,
        // not font data.
        byte[] entity = Rec(0x0FB7, 0, Concat(Encoding.Unicode.GetBytes("Example Extra".PadRight(32, '\0')), new byte[] { 0, 1, 0, 0 }));
        byte[] docInfo = Container(0x07D0, 0, Container(0x1388, 0, Tag("___PPT10", Container(0x07D6, 0, entity))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Box("Sans text", 0) } } },
            docExtras: new[] { docInfo }, fontCollection: PlainFonts));
        Assert.Equal(0, FontWarnings(p));
        Assert.Equal("Example Sans", RunFace(p));
    }

    [Fact]
    public void C_PP10_font_embed_flags_alone_are_not_reported()
    {
        // FontEmbedFlags10Atom (RT 0x32C8, recLen 4; §2.9.12: fSubset, fSubsetOptionConfirmed) says how fonts would be
        // embedded, not that any are.
        byte[] flags = Rec(0x32C8, 0, U32(0x3));
        byte[] docInfo = Container(0x07D0, 0, Container(0x1388, 0, Tag("___PPT10", flags)));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { Box("Sans text", 0) } } },
            docExtras: new[] { docInfo }, fontCollection: PlainFonts));
        Assert.Equal(0, FontWarnings(p));
    }

    // ---- R2: document-level prog tags placement (§3.6.1), seen through ___PPT9 numbering ----

    private static byte[] Master9(int type, byte[] pf9) => Rec(0x0FAD, type, Concat(BitConverter.GetBytes((ushort)1), pf9, U32(0)));

    private static byte[] Pf9(bool? numbered, int? scheme = null, int start = 1)
    {
        uint mask = (numbered is null ? 0u : 0x02000000) | (scheme is null ? 0u : 0x01000000);
        return Concat(U32(mask), numbered is bool n ? BitConverter.GetBytes((short)(n ? 1 : 0)) : Array.Empty<byte>(),
            scheme is int sc ? Concat(BitConverter.GetBytes((ushort)sc), BitConverter.GetBytes((short)start)) : Array.Empty<byte>());
    }

    private static string?[] Numbering(byte[] docExtra)
    {
        string text = "One\rTwo";
        byte[] title = Shape(1, 1025, 0xA20, SmallAnchor(0, 0, 576, 100), clientData: Placeholder(0x0D), textbox: Textbox(Rec(0x0F9E, 0, U32(0))));
        byte[] masterTags = Container(0x1388, 0, Tag("___PPT9", Master9(0, Pf9(true))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { title }, OutlineTexts = new[] { text },
            OutlineAtoms = new[] { StyleRuns(text.Length, PfBullet0, (text.Length + 1, CfRt(0))) } } },
            new MasterSpec { TextStyles = new[] { masterTags } }, docExtras: new[] { docExtra }));
        return ((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs.Select(x => x.Bullet.Text).ToArray();
    }

    [Fact]
    public void C_Doc_PPT9_numbering_as_direct_document_child_is_read()
        => Assert.Equal(new[] { "D.", "E." }, Numbering(Container(0x1388, 0, Tag("___PPT9", Master9(0, Pf9(false, 0x01, 4))))));

    [Fact]
    public void R2_Doc_PPT9_numbering_in_DocInfoList_is_read()
        => Assert.Equal(new[] { "D.", "E." }, Numbering(Container(0x07D0, 0, Container(0x1388, 0, Tag("___PPT9", Master9(0, Pf9(false, 0x01, 4)))))));

    [Fact]
    public void R2_DocInfoList_tags_win_over_a_direct_document_child()
    {
        // Both places hold "___PPT9": the spec's place (DocInfoList: scheme 0x01 from 4 → "D.") is used, not the other
        // (scheme 0x01 from 1 → "A.").
        byte[] both = Concat(
            Container(0x07D0, 0, Container(0x1388, 0, Tag("___PPT9", Master9(0, Pf9(false, 0x01, 4))))),
            Container(0x1388, 0, Tag("___PPT9", Master9(0, Pf9(false, 0x01, 1)))));
        Assert.Equal(new[] { "D.", "E." }, Numbering(both));
    }

    [Fact]
    public void C_Direct_document_child_is_used_when_the_DocInfoList_has_no_such_tag()
    {
        // The DocInfoList holds only a "___PPT10" tag; "___PPT9" is found directly under the Document.
        byte[] both = Concat(
            Container(0x07D0, 0, Container(0x1388, 0, Tag("___PPT10", Rec(0x32C8, 0, U32(0))))),
            Container(0x1388, 0, Tag("___PPT9", Master9(0, Pf9(false, 0x01, 4)))));
        Assert.Equal(new[] { "D.", "E." }, Numbering(both));
    }
}

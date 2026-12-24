using System.Text;
using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>
/// 1.2.0, written before the readers: .ppt N2 document properties and N3 custom shows. Every test fails
/// on 1.1.0 rev2. Fictional data only.
/// Spec checks: [MS-OLEPS] §2.25.1 (PIDSI 0x07 template, 0x09 revision, 0x0B last printed, 0x12 application), §2.17
/// Dictionary and §2.16 DictionaryEntry, §2.18.2 code page; [MS-OSHARED] §2.3.3.2.2 (PIDDSI 0x02 category, 0x0E
/// manager, 0x0F company) and §2.3.3.2.3 (user-defined, FMTID {D5CDD505-2E9C-101B-9397-08002B2CF9AE}); [MS-PPT] §2.6.2
/// to §2.6.5 named shows (RT 0x0410, 0x0411, 0x0412) and §2.13.24.
/// </summary>
public class PptV12Tests
{
    private static readonly Guid SummaryFmt = new("F29F85E0-4FF9-1068-AB91-08002B27B3D9");
    private static readonly Guid DocSummaryFmt = new("D5CDD502-2E9C-101B-9397-08002B2CF9AE");
    private static readonly Guid UserFmt = new("D5CDD505-2E9C-101B-9397-08002B2CF9AE");

    private static byte[] CodePage(int cp) => Concat(U32(2), BitConverter.GetBytes((ushort)cp), new byte[2]);
    private static byte[] Lpstr(string s)
    {
        byte[] b = Encoding.Latin1.GetBytes(s + "\0");
        return Concat(U32(0x1E, (uint)b.Length), b, new byte[(4 - b.Length % 4) % 4]);
    }
    private static byte[] Lpwstr(string s)
    {
        byte[] b = Encoding.Unicode.GetBytes(s + "\0");
        return Concat(U32(0x1F, (uint)(s.Length + 1)), b, new byte[(4 - b.Length % 4) % 4]);
    }
    private static byte[] I4(int v) => Concat(U32(3), BitConverter.GetBytes(v));
    private static byte[] R8(double v) => Concat(U32(5), BitConverter.GetBytes(v));
    private static byte[] Bool(bool v) => Concat(U32(0x0B), BitConverter.GetBytes((ushort)(v ? 0xFFFF : 0)), new byte[2]);
    private static byte[] FileTime(DateTime utc) => Concat(U32(0x40), BitConverter.GetBytes(utc.ToFileTimeUtc()));
    private static byte[] Blob(byte[] d) => Concat(U32(0x41, (uint)d.Length), d, new byte[(4 - d.Length % 4) % 4]);

    /// <summary>[MS-OLEPS] §2.17/§2.16 for an 8-bit code page: entries unpadded, the whole padded to 4.</summary>
    private static byte[] Dictionary(params (uint Pid, string Name)[] entries)
    {
        var ms = new MemoryStream();
        ms.Write(U32((uint)entries.Length));
        foreach (var (pid, name) in entries)
        {
            byte[] n = Encoding.Latin1.GetBytes(name + "\0");
            ms.Write(U32(pid, (uint)n.Length));
            ms.Write(n);
        }
        while (ms.Length % 4 != 0) ms.WriteByte(0);
        return ms.ToArray();
    }

    private static Presentation Deck(byte[]? summary = null, byte[]? docSummary = null, byte[][]? docExtras = null)
        => Load(BuildFull(new[] { new SlideSpec(), new SlideSpec(), new SlideSpec() }, summary: summary, docSummary: docSummary, docExtras: docExtras));

    private static bool Warned(Presentation p, string feature) => p.Warnings.Any(w => w.Feature == feature);

    [Fact]
    public void Summary_information_template_revision_printed_and_application_are_carried()
    {
        byte[] si = PropertySetStream((SummaryFmt, new (uint, byte[])[]
        {
            (1, CodePage(1252)), (2, Lpstr("Plan")), (7, Lpstr("Example.pot")), (9, Lpstr("14")),
            (11, FileTime(new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc))), (18, Lpstr("Example Office")),
        }));
        using Presentation p = Deck(summary: si);
        Assert.Equal("Plan", p.Properties.Title);
        Assert.Equal("Example.pot", p.Properties.Template);
        Assert.Equal("14", p.Properties.Revision);
        Assert.Equal(new DateTimeOffset(2026, 2, 3, 4, 5, 6, TimeSpan.Zero), p.Properties.LastPrinted);
        Assert.Equal("Example Office", p.Properties.Application);
    }

    [Fact]
    public void Document_summary_category_manager_company_and_user_defined_are_carried()
    {
        byte[] dsi = PropertySetStream(
            (DocSummaryFmt, new (uint, byte[])[] { (1, CodePage(1252)), (2, Lpstr("Plans ")), (14, Lpstr("Pat Example")), (15, Lpstr("Example  Co")) }),
            (UserFmt, new (uint, byte[])[]
            {
                (0, Dictionary((2, "Project"), (3, "Count"), (4, "Ratio"), (5, "Approved"), (6, "Due"), (7, "Data"), (8, "Wide"))),
                (1, CodePage(1252)),
                (2, Lpstr("Alpha  1 ")), (3, I4(-42)), (4, R8(0.25)), (5, Bool(true)),
                (6, FileTime(new DateTime(2026, 5, 6, 7, 8, 9, DateTimeKind.Utc))), (7, Blob(new byte[] { 1, 2, 3 })), (8, Lpwstr("Ünï")),
            }));
        using Presentation p = Deck(docSummary: dsi);
        PresentationProperties pr = p.Properties;
        Assert.Equal("Plans ", pr.Category);
        Assert.Equal("Pat Example", pr.Manager);
        Assert.Equal("Example  Co", pr.Company);
        IReadOnlyList<CustomProperty> c = pr.Custom;
        Assert.Equal(7, c.Count);
        Assert.Equal(new CustomProperty("Project", CustomPropertyType.Text, "Alpha  1 ", "VT_LPSTR", null), c[0]);
        Assert.Equal(new CustomProperty("Count", CustomPropertyType.Integer, -42L, "VT_I4", null), c[1]);
        Assert.Equal(0.25, c[2].Value);
        Assert.Equal(true, c[3].Value);
        Assert.Equal(new DateTimeOffset(2026, 5, 6, 7, 8, 9, TimeSpan.Zero), c[4].Value);
        Assert.Equal(new byte[] { 1, 2, 3 }, ((ReadOnlyMemory<byte>)c[5].Value!).ToArray());
        Assert.Equal("Ünï", c[6].Value);
        Assert.False(Warned(p, "document-property"));
    }

    [Fact]
    public void User_defined_unmapped_type_is_kept_and_reported()
    {
        byte[] dsi = PropertySetStream(
            (DocSummaryFmt, new (uint, byte[])[] { (1, CodePage(1252)) }),
            (UserFmt, new (uint, byte[])[] { (0, Dictionary((2, "Cur"))), (1, CodePage(1252)), (2, Concat(U32(6), new byte[8])) }));   // VT_CY
        using Presentation p = Deck(docSummary: dsi);
        Assert.Equal(new CustomProperty("Cur", CustomPropertyType.Other, null, "VT_0x0006", null), Assert.Single(p.Properties.Custom));
        Assert.True(Warned(p, "document-property"));
    }

    /// <summary>[MS-OLEPS] §2.16/§2.17 for code page 1200: names in UTF-16 with the null, each entry padded to 4 bytes;
    /// Length counts characters with the null.</summary>
    private static byte[] WideDictionary(params (uint Pid, string Name)[] entries)
    {
        var ms = new MemoryStream();
        ms.Write(U32((uint)entries.Length));
        foreach (var (pid, name) in entries)
        {
            byte[] n = Encoding.Unicode.GetBytes(name + "\0");
            ms.Write(U32(pid, (uint)(name.Length + 1)));
            ms.Write(n);
            while (ms.Length % 4 != 0) ms.WriteByte(0);
        }
        return ms.ToArray();
    }

    [Fact]
    public void User_defined_names_in_code_page_1200_are_read()
    {
        byte[] dsi = PropertySetStream(
            (DocSummaryFmt, new (uint, byte[])[] { (1, CodePage(1200)) }),
            (UserFmt, new (uint, byte[])[] { (0, WideDictionary((2, "திட்டம்"), (3, "Odd"))), (1, CodePage(1200)), (2, Lpwstr("மதிப்பு")), (3, I4(7)) }));
        using Presentation p = Deck(docSummary: dsi);
        Assert.Equal(new[] { "திட்டம்", "Odd" }, p.Properties.Custom.Select(c => c.Name));
        Assert.Equal("மதிப்பு", p.Properties.Custom[0].Value);
        Assert.Equal(7L, p.Properties.Custom[1].Value);
    }

    [Fact]
    public void Truncated_document_summary_does_not_throw()
    {
        byte[] dsi = PropertySetStream(
            (DocSummaryFmt, new (uint, byte[])[] { (1, CodePage(1252)), (2, Lpstr("Plans")) }),
            (UserFmt, new (uint, byte[])[] { (0, Dictionary((2, "Project"))), (1, CodePage(1252)), (2, Lpstr("Alpha")) }));
        foreach (int cut in new[] { 30, 60, 90, dsi.Length - 20, dsi.Length - 3 })
        {
            using Presentation p = Deck(docSummary: dsi[..cut]);
            Assert.NotNull(p.Properties);   // whatever is readable is kept; nothing throws
        }
    }

    private static byte[] NamedShow(string name, params uint[] slideIds)
        => Container(0x0411, 0, Rec(0x0FBA, 0, Encoding.Unicode.GetBytes(name)), Rec(0x0412, 0, U32(slideIds)));

    [Fact]
    public void Named_shows_resolve_slide_ids_in_play_order()
    {
        // BuildFull's slides have slide ids 256, 257, 258.
        byte[] shows = Container(0x0410, 0, NamedShow("Short ", 258, 256, 258), NamedShow("", Array.Empty<uint>()));
        using Presentation p = Deck(docExtras: new[] { shows });
        Assert.Equal(2, p.CustomShows.Count);
        Assert.Equal("Short ", p.CustomShows[0].Name);
        Assert.Null(p.CustomShows[0].Id);
        Assert.Equal(new[] { 2, 0, 2 }, p.CustomShows[0].SlideIndexes);
        Assert.Empty(p.CustomShows[1].SlideIndexes);
        Assert.False(Warned(p, "custom-show"));
        Assert.Empty(p.Sections);
    }

    [Fact]
    public void Named_show_with_an_unknown_slide_id_is_reported()
    {
        byte[] shows = Container(0x0410, 0, NamedShow("S", 257, 999));
        using Presentation p = Deck(docExtras: new[] { shows });
        Assert.Equal(new[] { 1 }, Assert.Single(p.CustomShows).SlideIndexes);
        Assert.True(Warned(p, "custom-show"));
    }
}

/// <summary>1.2.0: a .ppt paragraph's font alignment ([MS-PPT] §2.9.20 TextPFException.fontAlign,
/// masks bit 16) was read and dropped silently. It is carried as stored: the enum value as a number.</summary>
public class PptV12FontAlignTests
{
    [Fact]
    public void Paragraph_font_alignment_is_carried_as_stored()
    {
        string text = "Aligned";
        byte[] pf = Concat(U32(1u << 16), BitConverter.GetBytes((ushort)1));
        byte[] cf = U32(0);
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288), textbox: Textbox(TextHeader(4), TextChars(text),
            StyleRuns(text.Length, pf, (text.Length + 1, cf))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }));
        TextBody body = ((AutoShape)p.Slides[0].Shapes[0]).Text!;
        Assert.Equal("Aligned", body.Text);
        Assert.Equal("1", body.Paragraphs[0].FontAlignment);
    }

    [Fact]
    public void No_font_alignment_is_null()
    {
        string text = "Plain";
        byte[] box = Shape(202, 1025, 0xA00, SmallAnchor(0, 0, 576, 288), textbox: Textbox(TextHeader(4), TextChars(text),
            StyleRuns(text.Length, U32(0), (text.Length + 1, U32(0)))));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Shapes = new[] { box } } }));
        Assert.Null(((AutoShape)p.Slides[0].Shapes[0]).Text!.Paragraphs[0].FontAlignment);
    }
}

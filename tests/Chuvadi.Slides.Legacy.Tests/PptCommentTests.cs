using System.Text;
using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>.ppt comments ([MS-PPT] §2.5.24 to §2.5.29), built record by record from the specification.</summary>
public class PptCommentTests
{
    private static byte[] Str(int instance, string s) => Rec(0x0FBA, instance, Encoding.Unicode.GetBytes(s));

    private static byte[] SystemTime(int y, int mo, int dow, int d, int h, int mi, int s, int ms)
        => I16((short)y, (short)mo, (short)dow, (short)d, (short)h, (short)mi, (short)s, (short)ms);

    private static byte[] Comment(string? author, string? text, string? initials, byte[] time, int x, int y, int index = 0)
    {
        var kids = new List<byte[]>();
        if (author is not null) kids.Add(Str(0, author));
        if (text is not null) kids.Add(Str(1, text));
        if (initials is not null) kids.Add(Str(2, initials));
        kids.Add(Rec(0x2EE1, 0, Concat(U32((uint)index), time, U32((uint)x, (uint)y))));
        return Container(0x2EE0, 0, kids.ToArray());
    }

    /// <summary>SlideProgTagsContainer → SlideProgBinaryTagContainer ("___PPT10" + BinaryTagDataBlob).</summary>
    private static byte[] ProgTags(params byte[][] blobChildren)
        => Container(0x1388, 0, Container(0x138A, 0, Rec(0x0FBA, 0, Encoding.Unicode.GetBytes("___PPT10")), Rec(0x138B, 0, Concat(blobChildren))));

    [Fact]
    public void Comments_are_read_exactly()
    {
        byte[] tags = ProgTags(
            Rec(0x2EEB, 0, new byte[8]),   // SlideTime10Atom, skipped
            Comment("Jane  Example", "Check\rthis ", "JE", SystemTime(2026, 3, 2, 17, 9, 30, 5, 250), 576, 288, 1),
            Comment(null, "No author", null, SystemTime(0, 0, 0, 0, 0, 0, 0, 0), -10, 0, 2));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Extra = new[] { tags } } }));
        IReadOnlyList<SlideComment> c = p.Slides[0].Comments;
        Assert.Equal(2, c.Count);
        Assert.Equal("Jane  Example", c[0].Author);
        Assert.Equal("JE", c[0].Initials);
        Assert.Equal("Check\rthis ", c[0].Text);
        Assert.Equal(new DateTimeOffset(2026, 3, 17, 9, 30, 5, 250, TimeSpan.Zero), c[0].Created);
        Assert.Equal(new EmuPoint(914400, 457200), c[0].Position);
        Assert.Null(c[1].Author);
        Assert.Null(c[1].Created);              // an all-zero SYSTEMTIME is not a date
        Assert.Equal(new EmuPoint(-15875, 0), c[1].Position);
        Assert.Contains("Comment (Jane  Example): Check\rthis ", p.ExtractText(new TextExtractOptions { IncludeComments = true }), StringComparison.Ordinal);
    }

    [Fact]
    public void Other_tags_and_damaged_comments_are_harmless()
    {
        byte[] other = Container(0x1388, 0, Container(0x138A, 0, Rec(0x0FBA, 0, Encoding.Unicode.GetBytes("___PPT9")), Rec(0x138B, 0,
            Comment("Not", "read", null, new byte[16], 0, 0))));
        byte[] shortAtom = ProgTags(Container(0x2EE0, 0, Str(1, "Only text"), Rec(0x2EE1, 0, new byte[4])));
        using Presentation p = Load(BuildFull(new[] { new SlideSpec { Extra = new[] { other } }, new SlideSpec { Extra = new[] { shortAtom } } }));
        Assert.Empty(p.Slides[0].Comments);
        SlideComment c = Assert.Single(p.Slides[1].Comments);
        Assert.Equal("Only text", c.Text);
        Assert.Null(c.Position);
    }
}

using System.Buffers.Binary;
using System.Text;
using System.Xml;

namespace Chuvadi.Internal.Tests.Packaging;

/// <summary>
/// The Slides review's info items: I1, <see cref="BoundedXml"/>'s encoding check sees the whole XML declaration and
/// refuses UTF-32; I2, <see cref="BoundedZip.ReadDeclaredEntryCount"/> cannot overflow on a huge Zip64 offset.
/// </summary>
public class BoundedEncodingAndZip64Tests
{
    private static void Drain(byte[] bytes)
    {
        using XmlReader r = BoundedXml.Create(new MemoryStream(bytes), "part.xml", 64, null, default);
        while (r.Read()) { }
    }

    private static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);

    [Fact]
    public void An_encoding_padded_past_the_old_256_byte_peek_is_still_refused()
    {
        string pad = new string(' ', 400);
        var ex = Assert.Throws<InvalidDataException>(
            () => Drain(Ascii("<?xml version=\"1.0\"" + pad + "encoding=\"windows-1252\"?><r/>")));
        Assert.Contains("windows-1252", ex.Message);
        Drain(Ascii("<?xml version=\"1.0\"" + pad + "encoding=\"UTF-8\"?><r/>"));
    }

    [Fact]
    public void A_declaration_that_does_not_end_within_1024_bytes_is_refused()
    {
        string pad = new string(' ', 1100);
        var ex = Assert.Throws<InvalidDataException>(() => Drain(Ascii("<?xml version=\"1.0\"" + pad + "?><r/>")));
        Assert.Contains("1024", ex.Message);
    }

    [Fact]
    public void A_high_byte_before_a_gt_does_not_end_the_declaration_early()
    {
        // Under the old ASCII decoding 0xFF read as '?', so "\xFF>" looked like the end of the declaration and the
        // encoding after it was never checked.
        byte[] b = Ascii("<?xml version=\"1.0\" X> encoding=\"windows-1252\"?><r/>");
        b[Array.IndexOf(b, (byte)'X')] = 0xFF;
        Assert.Throws<InvalidDataException>(() => Drain(b));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Utf32_is_refused_with_or_without_a_byte_order_mark(bool bigEndian, bool bom)
    {
        var enc = new UTF32Encoding(bigEndian, bom);
        byte[] b = enc.GetPreamble().Concat(enc.GetBytes("<r a=\"1\"/>")).ToArray();
        var ex = Assert.Throws<InvalidDataException>(() => Drain(b));
        Assert.Contains("UTF-32", ex.Message);
    }

    [Fact]
    public void Utf8_and_utf16_still_read_as_before()
    {
        Drain(Ascii("<r/>"));
        Drain(Ascii("<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"yes\"?>\r\n<r/>"));
        Drain(new UTF8Encoding(true).GetPreamble().Concat(Ascii("<r/>")).ToArray());
        Drain(new UnicodeEncoding(false, true).GetPreamble().Concat(Encoding.Unicode.GetBytes("<r/>")).ToArray());
        Drain(new UnicodeEncoding(true, true).GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes("<r/>")).ToArray());
        Drain(Encoding.Unicode.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-16\"?><r/>"));
    }

    [Theory]
    [InlineData(long.MaxValue)]
    [InlineData(long.MaxValue - 55)]
    [InlineData(long.MaxValue - 56)]
    public void A_zip64_offset_near_long_max_falls_back_to_the_end_record_count(long offset)
    {
        // A Zip64 locator (20 bytes) then an end-of-central-directory record (22 bytes) whose count says "see Zip64".
        byte[] z = new byte[64 + 20 + 22];
        Span<byte> loc = z.AsSpan(64, 20);
        BinaryPrimitives.WriteUInt32LittleEndian(loc, 0x07064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(loc[8..], (ulong)offset);
        Span<byte> eocd = z.AsSpan(84, 22);
        BinaryPrimitives.WriteUInt32LittleEndian(eocd, 0x06054b50);
        BinaryPrimitives.WriteUInt16LittleEndian(eocd[10..], 0xFFFF);
        Assert.Equal(0xFFFF, BoundedZip.ReadDeclaredEntryCount(new MemoryStream(z)));
    }
}

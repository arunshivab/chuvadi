using System.Text;
using Chuvadi.Mail.Mapi.Internal;

namespace Chuvadi.Mail.Mapi.Tests;

public class PropertyDecodingTests
{
    private static StringContext Ctx(int? messageCp = null, int? internetCp = null, bool terminator = false) =>
        StringContext.Resolve(messageCp, internetCp, 1252, terminator);

    private static MapiProperty Prop(MapiPropertyType type, byte[] raw, StringContext? ctx = null, ReadOnlyMemory<byte>[]? elements = null) =>
        new(0x0037, type, null, 0, new InlineValueSource(raw, ctx ?? Ctx(), elements));

    private static byte[] Utf16(string s) => Encoding.Unicode.GetBytes(s);

    [Fact]
    public void Unicode_string_is_exact_with_double_and_trailing_spaces()
    {
        const string s = "  Quarterly  review ";
        var v = Prop(MapiPropertyType.String, Utf16(s)).GetValue(out var w);
        Assert.Equal(s, v);
        Assert.Equal(MapiValueWarnings.None, w);
    }

    [Fact]
    public void Tamil_and_cjk_text_round_trip()
    {
        const string s = "சுவடி 会议 회의";
        Assert.Equal(s, Prop(MapiPropertyType.String, Utf16(s)).GetValue());
    }

    [Fact]
    public void Lone_surrogate_is_kept_exactly()
    {
        byte[] raw = { 0x41, 0x00, 0x00, 0xD8, 0x42, 0x00 }; // 'A', lone high surrogate U+D800, 'B'
        string v = (string)Prop(MapiPropertyType.String, raw).GetValue()!;
        Assert.Equal(3, v.Length);
        Assert.Equal('\uD800', v[1]);
    }

    [Fact]
    public void Odd_byte_count_drops_last_byte_and_flags_it()
    {
        byte[] raw = { 0x41, 0x00, 0x42 };
        var v = Prop(MapiPropertyType.String, raw).GetValue(out var w);
        Assert.Equal("A", v);
        Assert.True(w.HasFlag(MapiValueWarnings.OddByteCount));
        Assert.Equal(raw, Prop(MapiPropertyType.String, raw).GetRawBytes().ToArray());
    }

    [Fact]
    public void Trailing_nul_is_kept_and_flagged_when_the_format_stores_no_terminator()
    {
        var v = Prop(MapiPropertyType.String, Utf16("Hi\0")).GetValue(out var w);
        Assert.Equal("Hi\0", v);
        Assert.True(w.HasFlag(MapiValueWarnings.TrailingNull));
    }

    [Fact]
    public void One_terminator_is_removed_when_the_format_stores_terminators()
    {
        var v = Prop(MapiPropertyType.String, Utf16("Hi\0\0"), Ctx(terminator: true)).GetValue(out var w);
        Assert.Equal("Hi\0", v); // exactly one removed; the other is data
        Assert.Equal(MapiValueWarnings.None, w);
    }

    [Fact]
    public void Embedded_nul_is_kept()
    {
        Assert.Equal("a\0b", Prop(MapiPropertyType.String, Utf16("a\0b")).GetValue());
    }

    [Fact]
    public void String8_uses_message_code_page_first()
    {
        byte[] raw = CodePages.TryGet(1251)!.GetBytes("Привет");
        var v = Prop(MapiPropertyType.String8, raw, Ctx(messageCp: 1251, internetCp: 1252)).GetValue(out var w);
        Assert.Equal("Привет", v);
        Assert.Equal(MapiValueWarnings.None, w);
    }

    [Fact]
    public void String8_falls_back_to_internet_code_page()
    {
        byte[] raw = CodePages.TryGet(932)!.GetBytes("会議");
        Assert.Equal("会議", Prop(MapiPropertyType.String8, raw, Ctx(messageCp: null, internetCp: 932)).GetValue());
    }

    [Fact]
    public void String8_with_no_code_page_uses_fallback_and_flags_it()
    {
        byte[] raw = { 0x93, 0x61, 0x94 }; // “a” in 1252
        var v = Prop(MapiPropertyType.String8, raw, Ctx()).GetValue(out var w);
        Assert.Equal("“a”", v);
        Assert.True(w.HasFlag(MapiValueWarnings.CodePageFallback));
    }

    [Fact]
    public void String8_with_unknown_code_page_uses_fallback_and_flags_it()
    {
        var v = Prop(MapiPropertyType.String8, Encoding.ASCII.GetBytes("x"), Ctx(messageCp: 99999)).GetValue(out var w);
        Assert.Equal("x", v);
        Assert.True(w.HasFlag(MapiValueWarnings.CodePageFallback));
    }

    [Fact]
    public void String8_invalid_bytes_become_replacement_and_are_flagged()
    {
        byte[] raw = { 0x41, 0x81 }; // 0x81 is a Shift-JIS lead byte with no trail byte after it
        var v = (string)Prop(MapiPropertyType.String8, raw, Ctx(messageCp: 932)).GetValue(out var w)!;
        Assert.Contains('�', v);
        Assert.True(w.HasFlag(MapiValueWarnings.InvalidBytesReplaced));
    }

    [Fact]
    public void Time_converts_exactly_to_utc()
    {
        var t = new DateTimeOffset(2026, 11, 27, 3, 15, 42, 123, TimeSpan.Zero).AddTicks(4567);
        byte[] raw = BitConverter.GetBytes(t.UtcDateTime.ToFileTimeUtc());
        Assert.Equal(t, Prop(MapiPropertyType.Time, raw).GetValue());
    }

    [Fact]
    public void Outlook_none_date_4501_is_returned_as_is()
    {
        var none = new DateTimeOffset(4501, 1, 1, 0, 0, 0, TimeSpan.Zero);
        byte[] raw = BitConverter.GetBytes(none.UtcDateTime.ToFileTimeUtc());
        Assert.Equal(none, Prop(MapiPropertyType.Time, raw).GetValue());
    }

    [Fact]
    public void Time_out_of_range_is_null_and_flagged()
    {
        byte[] raw = BitConverter.GetBytes(long.MaxValue);
        var v = Prop(MapiPropertyType.Time, raw).GetValue(out var w);
        Assert.Null(v);
        Assert.True(w.HasFlag(MapiValueWarnings.TimeOutOfRange));
    }

    [Fact]
    public void Fixed_types_decode()
    {
        Assert.Equal((short)-2, Prop(MapiPropertyType.Integer16, new byte[] { 0xFE, 0xFF, 0, 0, 0, 0, 0, 0 }).GetValue());
        Assert.Equal(0x01020304, Prop(MapiPropertyType.Integer32, new byte[] { 4, 3, 2, 1, 0, 0, 0, 0 }).GetValue());
        Assert.Equal(true, Prop(MapiPropertyType.Boolean, new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 }).GetValue());
        Assert.Equal(false, Prop(MapiPropertyType.Boolean, new byte[8]).GetValue());
        Assert.Equal(1.5, Prop(MapiPropertyType.Floating64, BitConverter.GetBytes(1.5)).GetValue());
        Assert.Equal(12.3456m, Prop(MapiPropertyType.Currency, BitConverter.GetBytes(123456L)).GetValue());
        Assert.Equal(0x80004005u, Prop(MapiPropertyType.ErrorCode, BitConverter.GetBytes(0x80004005u)).GetValue());
        var g = Guid.NewGuid();
        Assert.Equal(g, Prop(MapiPropertyType.Guid, g.ToByteArray()).GetValue());
    }

    [Fact]
    public void Binary_and_unknown_types_return_exact_bytes()
    {
        byte[] raw = { 0, 1, 2, 255 };
        Assert.Equal(raw, Prop(MapiPropertyType.Binary, raw).GetValue());
        Assert.Equal(raw, Prop((MapiPropertyType)0x0099, raw).GetValue());
    }

    [Fact]
    public void Multi_valued_strings_decode_each_element()
    {
        byte[] a = Utf16("one"), b = Utf16(" two ");
        var p = Prop(MapiPropertyType.MultipleString, a.Concat(b).ToArray(), elements: new ReadOnlyMemory<byte>[] { a, b });
        Assert.Equal(new[] { "one", " two " }, p.GetValue());
        Assert.True(p.IsMultiValued);
        Assert.Equal(2, p.GetRawElements().Count);
    }

    [Fact]
    public void Multi_valued_fixed_values_decode_as_typed_array()
    {
        byte[] raw = BitConverter.GetBytes(7).Concat(BitConverter.GetBytes(-9)).ToArray();
        Assert.Equal(new[] { 7, -9 }, Prop(MapiPropertyType.MultipleInteger32, raw).GetValue());
    }

    [Fact]
    public void Tag_combines_id_and_type()
    {
        Assert.Equal(0x0037001Fu, Prop(MapiPropertyType.String, Utf16("x")).Tag);
    }

    [Fact]
    public void Raw_bytes_are_a_copy_the_caller_cannot_use_to_change_the_value()
    {
        var p = Prop(MapiPropertyType.Binary, new byte[] { 1, 2, 3 });
        byte[] copy = p.GetRawBytes().ToArray();
        copy[0] = 99;
        Assert.Equal(1, p.GetRawBytes().Span[0]);
    }
}

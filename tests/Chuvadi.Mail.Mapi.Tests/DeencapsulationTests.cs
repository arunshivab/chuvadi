using System.Text;
using Chuvadi.Mail.Mapi.Internal;
using Chuvadi.Mail.Mapi.Tests.TestSupport;
using static Chuvadi.Mail.Mapi.Tests.TestSupport.TnefBuilder;

namespace Chuvadi.Mail.Mapi.Tests;

/// <summary>HTML and plain text taken out of RTF bodies ([MS-OXRTFEX] 2.2.3), over the shared RTF tokenizer.</summary>
public class DeencapsulationTests
{
    private static byte[] TestFile(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", name));
    private static byte[] A(string rtf) => Encoding.Latin1.GetBytes(rtf);
    private static string Html(string rtf, MapiReaderOptions? o = null) => RtfDeencapsulator.Extract(A(rtf), true, o ?? new(), null, default);
    private static string Text(string rtf, MapiReaderOptions? o = null) => RtfDeencapsulator.Extract(A(rtf), false, o ?? new(), null, default);
    private static string Html(string rtf, out List<MapiWarning> warnings)
    {
        warnings = new List<MapiWarning>();
        return RtfDeencapsulator.Extract(A(rtf), true, new MapiReaderOptions(), null, default, warnings);
    }
    private static RtfEncapsulation Detect(string rtf) => RtfDeencapsulator.Detect(A(rtf), new MapiReaderOptions(), null, default);

    // ---- The spec's own example ([MS-OXRTFEX] 3.1) -----------------------------------------------------------

    [Fact]
    public void Spec_example_recovers_its_html()
    {
        // The expected file was reviewed line by line against the source HTML in [MS-OXRTFEX] 3.1. It differs from that
        // source only where the spec's own sample RTF does: "This is a bold text" and "characters which have" (the
        // sample's wording), and no spaces between "&nbsp;", "&lt;" and "&uml;" (each space in the sample RTF there is
        // the delimiter of \htmlrtf0, which is not text).
        byte[] rtf = TestFile("spec-oxrtfex-3.1.rtf");
        Assert.Equal(RtfEncapsulation.Html, RtfDeencapsulator.Detect(rtf, new MapiReaderOptions(), null, default));
        string html = RtfDeencapsulator.Extract(rtf, true, new MapiReaderOptions(), null, default);
        Assert.Equal(Encoding.UTF8.GetString(TestFile("spec-oxrtfex-3.1.expected.html")), html);
        Assert.StartsWith("<HTML><head>\r\n<style>\r\n<!--\r\n /* Style Definitions */\r\n", html);
        Assert.Contains("\t<!-- This is a HTML comment.", html);
        Assert.Contains("<b>This is a bold text</b>", html);
        Assert.Contains("characters which have special meaning in RTF: {}\\<br>", html);
        Assert.DoesNotContain("\\", html.Replace("{}\\<br>", ""));
        Assert.DoesNotContain("Courier", html); // the font table is not text
    }

    // ---- Recognition (2.2.3.1) ---------------------------------------------------------------------------------

    [Theory]
    [InlineData("{\\rtf1\\ansi\\fromhtml1 x}", "Html")]
    [InlineData("{\\rtf1\\ansi\\ansicpg1252\\fromtext \\deff0 x}", "Text")]
    [InlineData("{\\rtf1\\ansi\\fromhtml x}", "None")]       // must be \fromhtml1
    [InlineData("{\\rtf1\\ansi\\fromhtml0 x}", "None")]
    [InlineData("{\\rtf1\\ansi\\deff0 plain}", "None")]
    [InlineData("{\\rtf1 text \\fromhtml1}", "None")]       // a text token comes first
    [InlineData("{\\rtf\\fromhtml1 x}", "None")]           // not "{\rtf1"
    [InlineData("{\\rtf1\\a\\b\\c\\d\\e\\f\\g\\h\\i\\fromhtml1 x}", "None")] // beyond the first 10 tokens
    [InlineData("{\\rtf1\\a\\b\\c\\d\\e\\f\\g\\fromhtml1 x}", "Html")]       // the 10th token
    public void Recognition_follows_the_first_ten_tokens_rule(string rtf, string expected) =>
        Assert.Equal(Enum.Parse<RtfEncapsulation>(expected), Detect(rtf)); // the enum is internal, so the data is its name

    // ---- HTML extraction (2.2.3.2) -----------------------------------------------------------------------------

    [Fact]
    public void Htmlrtf_suppression_is_restored_per_group()
    {
        string html = Html("{\\rtf1\\fromhtml1 A{\\htmlrtf B{C}\\htmlrtf0 D}E\\htmlrtf F\\htmlrtf0 G}");
        Assert.Equal("ADEG", html);
    }

    [Fact]
    public void Htmltag_content_is_copied_even_inside_htmlrtf()
    {
        Assert.Equal("<p>x</p>", Html("{\\rtf1\\fromhtml1 \\htmlrtf {\\*\\htmltag64 <p>}\\htmlrtf0 x\\htmlrtf {\\*\\htmltag72 </p>}}"));
    }

    [Fact]
    public void Htmltag_parameter_and_delimiter_are_not_copied()
    {
        Assert.Equal("<b>1</b>", Html("{\\rtf1\\fromhtml1 {\\*\\htmltag148 <b>}1{\\*\\htmltag </b>}}"));
        Assert.Equal("", Html("{\\rtf1\\fromhtml1 {\\*\\htmltag64}}"));
    }

    [Fact]
    public void Mhtmltag_and_other_ignorable_destinations_are_skipped()
    {
        string html = Html("{\\rtf1\\fromhtml1 {\\*\\mhtmltag84 <img src=\"cid:x\">}{\\*\\htmltag84 <img src=\"x.png\">}{\\*\\unknown junk}ok}");
        Assert.Equal("<img src=\"x.png\">ok", html);
    }

    [Fact]
    public void Standard_destinations_without_text_are_skipped_and_the_picture_is_warned()
    {
        // D-505: the tables and \info have no text to lose; the picture is content, so leaving it out is reported.
        string html = Html("{\\rtf1\\fromhtml1 {\\colortbl\\red0;}{\\stylesheet{\\s0 Normal;}}{\\info{\\title T}}{\\pict\\pngblip 89504e47}{\\fonttbl{\\f0 Arial;}}body}", out var w);
        Assert.Equal("body", html);
        var one = Assert.Single(w);
        Assert.Equal(MapiWarningCode.PictureOmitted, one.Code);
    }

    [Fact]
    public void Par_line_and_tab_become_crlf_and_tab()
    {
        Assert.Equal("a\r\nb\r\nc\td", Html("{\\rtf1\\fromhtml1 a\\par b\\line c\\tab d}"));
        Assert.Equal("a\r\nb", Html("{\\rtf1\\fromhtml1 a\\\r\nb}")); // backslash before a line break is \par
    }

    [Fact]
    public void Htmltag_escapes_follow_the_spec_table()
    {
        string html = Html("{\\rtf1\\fromhtml1 {\\*\\htmltag x\\par\\tab\\{\\}\\\\\\lquote\\rquote\\ldblquote\\rdblquote\\bullet\\endash\\emdash\\~\\_\\'41\\u8364?\\uc0 y}}");
        Assert.Equal("x\r\n\t{}\\‘’“”•–— ­A€y", html);
    }

    [Fact]
    public void Unicode_escape_skips_its_fallback_by_uc_count()
    {
        Assert.Equal("€!", Html("{\\rtf1\\fromhtml1 \\u8364?!}"));
        Assert.Equal("€!", Html("{\\rtf1\\fromhtml1 \\uc2\\u8364\\'80\\'80!}"));
        Assert.Equal("€?!", Html("{\\rtf1\\fromhtml1 \\uc0\\u8364?!}"));
        Assert.Equal("�", Html("{\\rtf1\\fromhtml1 \\u-3?}"));  // negative: + 65536
        Assert.Equal("€x", Html("{\\rtf1\\fromhtml1 {\\u8364}x}")); // a group end stops the skipping
    }

    [Fact]
    public void Text_uses_the_current_fonts_code_page_and_htmltag_the_default()
    {
        // Default code page 1252; font 1 is Cyrillic (fcharset 204, code page 1251). Byte 0xE0 is "à" in 1252, "а" in 1251.
        string rtf = "{\\rtf1\\ansi\\ansicpg1252\\fromhtml1\\deff0{\\fonttbl{\\f0\\fswiss Arial;}{\\f1\\fswiss\\fcharset204 Arial Cyr;}}"
                   + "\\f1 \\'e0{\\*\\htmltag \\'e0}\\f0 \\'e0}";
        Assert.Equal("аàà", Html(rtf));
    }

    [Fact]
    public void Font_is_tracked_inside_htmlrtf()
    {
        string rtf = "{\\rtf1\\ansicpg1252\\fromhtml1{\\fonttbl{\\f0 A;}{\\f1\\fcharset204 B;}}\\htmlrtf \\f1 \\htmlrtf0 \\'e0}";
        Assert.Equal("а", Html(rtf));
    }

    [Fact]
    public void Cpg_wins_over_fcharset()
    {
        string rtf = "{\\rtf1\\ansicpg1252\\fromhtml1{\\fonttbl{\\f1\\cpg1253\\fcharset204 B;}}\\f1 \\'e1}";
        Assert.Equal("α", Html(rtf)); // 0xE1 in 1253 is alpha (1251 would give "б")
    }

    [Theory]
    [InlineData(932, "会議")]   // Shift-JIS
    [InlineData(936, "会议")]   // GBK
    public void Double_byte_code_page_text_decodes_across_escapes(int codePage, string text)
    {
        byte[] bytes = CodePagesEncodingProvider.Instance.GetEncoding(codePage)!.GetBytes(text);
        string esc = string.Concat(bytes.Select(b => $"\\'{b:x2}"));
        Assert.Equal(text, Html("{\\rtf1\\ansicpg" + codePage + "\\fromhtml1 " + esc + "}"));
    }

    [Fact]
    public void Plain_resets_the_font_to_the_default()
    {
        string rtf = "{\\rtf1\\ansicpg1252\\fromhtml1\\deff0{\\fonttbl{\\f0 A;}{\\f1\\fcharset204 B;}}\\f1 \\'e0\\plain \\'e0}";
        Assert.Equal("аà", Html(rtf));
    }

    [Fact]
    public void Binary_data_is_never_text_and_braces_in_it_are_not_read_and_visible_data_is_warned()
    {
        // Inside an ignorable destination the data was never content: nothing to report.
        Assert.Equal("ab", Html("{\\rtf1\\fromhtml1 a{\\*\\x \\bin4 }{\\}}b}", out var hidden)); // the 4 bytes "}{\\}" are data; the next "}" closes the group
        Assert.Empty(hidden);
        // In the body it is left out of the HTML, and that is reported (D-505).
        Assert.Equal("ab", Html("{\\rtf1\\fromhtml1 a\\bin3 xyzb}", out var visible));
        Assert.Equal(MapiWarningCode.BinaryOmitted, Assert.Single(visible).Code);
    }

    [Fact]
    public void Text_is_kept_exactly_spaces_included()
    {
        Assert.Equal("  two  spaces  ", Html("{\\rtf1\\fromhtml1   two  spaces  }")); // the first space is the delimiter of \fromhtml1
    }

    [Fact]
    public void Input_ending_inside_a_group_keeps_what_was_read_and_is_warned()
    {
        Assert.Equal("partial", Html("{\\rtf1\\fromhtml1 partial", out var w));
        Assert.Equal(MapiWarningCode.RtfTruncated, Assert.Single(w).Code);
    }

    [Fact]
    public void Bytes_after_the_outermost_group_are_not_read_and_are_warned()
    {
        Assert.Equal("x", Html("{\\rtf1\\fromhtml1 x}trailing garbage", out var w));
        Assert.Equal(MapiWarningCode.RtfTrailingBytes, Assert.Single(w).Code);
    }

    // ---- Plain text (2.2.3.3) ----------------------------------------------------------------------------------

    [Fact]
    public void Plain_text_comes_back_with_line_breaks_and_tabs()
    {
        string rtf = "{\\rtf1\\ansi\\ansicpg1252\\fromtext \\fbidis \\deff0{\\fonttbl{\\f0\\fswiss\\fcharset0 Arial;}}"
                   + "{\\colortbl;\\red0\\green0\\blue0;}\\uc1\\pard\\plain\\f0\\fs20 Dear team,\\par\\par Col1\\tab Col2\\par Price: 10\\'80\\par \\{x\\}\\\\}";
        Assert.Equal("Dear team,\r\n\r\nCol1\tCol2\r\nPrice: 10€\r\n{x}\\", Text(rtf));
    }

    [Fact]
    public void Plain_text_mode_ignores_htmltag_groups_and_htmlrtf()
    {
        Assert.Equal("ab", Text("{\\rtf1\\fromtext {\\*\\htmltag <p>}a\\htmlrtf b}"));
    }

    [Fact]
    public void Plain_text_maps_nonbreaking_hyphen_as_rtf_does()
    {
        Assert.Equal("a‑b­c d", Text("{\\rtf1\\fromtext a\\_b\\-c\\~d}"));
    }

    // ---- Hostile input -----------------------------------------------------------------------------------------

    [Fact]
    public void Malformed_hex_escape_is_a_format_error()
    {
        Assert.Throws<MapiFormatException>(() => Html("{\\rtf1\\fromhtml1 \\'zz}"));
    }

    [Fact]
    public void Group_depth_limit_maps_to_rtf_group_depth()
    {
        string deep = "{\\rtf1\\fromhtml1 " + new string('{', 300) + "x" + new string('}', 301);
        var ex = Assert.Throws<MapiLimitExceededException>(() => Html(deep));
        Assert.Equal(MapiLimit.RtfGroupDepth, ex.Limit);
        Assert.Equal(256, ex.Maximum);
        Assert.Equal("x", Html(deep, new MapiReaderOptions { MaxRtfGroupDepth = 400 }));
    }

    [Fact]
    public void Token_limit_maps_to_rtf_tokens()
    {
        string many = "{\\rtf1\\fromhtml1 " + string.Concat(Enumerable.Repeat("\\b ", 1000)) + "}";
        var ex = Assert.Throws<MapiLimitExceededException>(() => Html(many, new MapiReaderOptions { MaxRtfTokens = 500 }));
        Assert.Equal(MapiLimit.RtfTokens, ex.Limit);
    }

    [Fact]
    public void Million_nested_groups_do_not_overflow_the_stack()
    {
        string deep = "{\\rtf1\\fromhtml1 " + new string('{', 1_000_000) + "x" + new string('}', 1_000_001);
        var o = new MapiReaderOptions { MaxRtfGroupDepth = null, MaxRtfDecompressedBytes = null };
        string? result = null;
        var t = new Thread(() => result = Html(deep, o), 256 * 1024);
        t.Start();
        t.Join();
        Assert.Equal("x", result);
    }

    [Fact]
    public void Cancellation_is_honoured()
    {
        string many = "{\\rtf1\\fromhtml1 " + string.Concat(Enumerable.Repeat("a\\b ", 20_000)) + "}";
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => RtfDeencapsulator.Extract(A(many), true, new MapiReaderOptions(), null, cts.Token));
    }

    // ---- Through the public API --------------------------------------------------------------------------------

    private static byte[] MsgWithRtf(string rtf) =>
        new MsgBuilder().Unicode(0x0037, "s").Binary(0x1009, LzfuEncoder.Compress(A(rtf))).ToArray();

    [Fact]
    public void GetHtmlFromRtf_returns_utf8_bytes_with_code_page_65001()
    {
        using var m = MapiMessage.Open(MsgWithRtf("{\\rtf1\\ansicpg1251\\fromhtml1 {\\*\\htmltag <p>}\\'cf\\'f0\\'e8\\'e2\\'e5\\'f2 \\u2384?{\\*\\htmltag </p>}}"));
        var h = m.GetHtmlFromRtf()!;
        Assert.Equal(65001, h.CodePage);
        Assert.Equal("<p>Привет ॐ</p>", Encoding.UTF8.GetString(h.Bytes.Span));
        Assert.False(h.Bytes.Span.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })); // no byte-order mark
        Assert.Null(m.GetTextFromRtf());
    }

    [Fact]
    public void GetTextFromRtf_for_rtf_made_from_plain_text()
    {
        using var m = MapiMessage.Open(MsgWithRtf("{\\rtf1\\ansi\\fromtext \\pard Hello\\par World}"));
        Assert.Equal("Hello\r\nWorld", m.GetTextFromRtf());
        Assert.Null(m.GetHtmlFromRtf());
    }

    [Fact]
    public void Plain_rtf_and_no_rtf_give_null()
    {
        using (var m = MapiMessage.Open(MsgWithRtf("{\\rtf1\\ansi plain rtf}")))
        {
            Assert.Null(m.GetHtmlFromRtf());
            Assert.Null(m.GetTextFromRtf());
        }
        using var none = MapiMessage.Open(new MsgBuilder().Unicode(0x0037, "s").ToArray());
        Assert.Null(none.GetHtmlFromRtf());
        Assert.Null(none.GetTextFromRtf());
    }

    [Fact]
    public void Lone_surrogate_becomes_replacement_in_utf8()
    {
        using var m = MapiMessage.Open(MsgWithRtf("{\\rtf1\\fromhtml1 a\\u-10179?b}")); // U+D83D alone
        Assert.Equal("a�b", Encoding.UTF8.GetString(m.GetHtmlFromRtf()!.Bytes.Span));
    }

    [Fact]
    public void Surrogate_pair_from_two_u_escapes_survives()
    {
        using var m = MapiMessage.Open(MsgWithRtf("{\\rtf1\\fromhtml1 \\u-10179?\\u-8701?}")); // U+1F603
        Assert.Equal("\U0001F603", Encoding.UTF8.GetString(m.GetHtmlFromRtf()!.Bytes.Span));
    }

    [Fact]
    public void Works_for_tnef_rtf_bodies_too()
    {
        byte[] tnef = new TnefBuilder().MessageProps(Prop.Binary(0x1009, LzfuEncoder.Compress(A("{\\rtf1\\fromhtml1 {\\*\\htmltag <i>}hi{\\*\\htmltag </i>}}")))).ToArray();
        using var m = MapiMessage.Open(tnef);
        Assert.Equal("<i>hi</i>", Encoding.UTF8.GetString(m.GetHtmlFromRtf()!.Bytes.Span));
    }

    [Fact]
    public void Disposed_message_refuses()
    {
        var m = MapiMessage.Open(MsgWithRtf("{\\rtf1\\fromhtml1 x}"));
        m.Dispose();
        Assert.Throws<ObjectDisposedException>(() => m.GetHtmlFromRtf());
    }
}

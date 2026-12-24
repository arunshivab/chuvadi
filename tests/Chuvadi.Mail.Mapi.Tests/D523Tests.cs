using System.Text;
using Chuvadi.Mail.Mapi.Tests.TestSupport;

namespace Chuvadi.Mail.Mapi.Tests;

/// <summary>
/// D-523: the three low items of the independent r4 check. R-1 padded names the padding check missed; N-1 text in an
/// unknown ignorable RTF destination (\*\ud of \upr included) skipped with no warning; N-2 \chdate, \chtime, \chpgn and
/// \sectnum giving nothing with no warning. Each test fails on 9d6bafd. No output text changes: only warnings and flags.
/// </summary>
public class D523Tests
{
    private static MapiWarning[] Of(IEnumerable<MapiWarning> w, MapiWarningCode code) => w.Where(x => x.Code == code).ToArray();

    private static MapiMessage MsgWithRtf(string rtf) =>
        MapiMessage.Open(new MsgBuilder().Unicode(0x001A, "IPM.Note")
            .Binary(0x1009, LzfuEncoder.Compress(Encoding.Latin1.GetBytes(rtf))).ToArray());

    private static (string Text, IReadOnlyList<MapiWarning> Warnings) Text(string rtf)
    {
        using var m = MsgWithRtf(rtf);
        return (m.GetTextFromRtf(out var w)!, w);
    }

    private static (string Html, IReadOnlyList<MapiWarning> Warnings) Html(string rtf)
    {
        using var m = MsgWithRtf(rtf);
        var h = m.GetHtmlFromRtf(out var w);
        return (Encoding.UTF8.GetString(h!.Bytes.Span), w);
    }

    private static MapiAttachment Attachment(string fileName)
    {
        var b = new MsgBuilder().Unicode(0x001A, "IPM.Note");
        var a = new MsgBuilder.Attachment();
        a.Props.Int32(0x3705, 1).Binary(0x3701, new byte[] { 1 }).Unicode(0x3707, fileName);
        b.Attachments.Add(a);
        return MapiMessage.Open(b.ToArray()).Attachments[0];
    }

    // ---- R-1 ------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("invoice.pdf", 60, ' ', "a.exe")]        // the run is before "a", not before the dot
    [InlineData("invoice.pdf", 9, ' ', "x.scr")]
    [InlineData("invoice.pdf", 30, '⠀', ".exe")]    // Braille blank
    [InlineData("invoice.pdf", 30, '­', ".exe")]    // soft hyphen
    [InlineData("invoice.pdf", 12, '᠎', ".exe")]    // Mongolian vowel separator
    public void Padding_the_check_missed_is_flagged(string shown, int count, char blank, string tail)
    {
        string name = shown + new string(blank, count) + tail;
        var a = Attachment(name);
        Assert.True(a.FileNameWarnings.HasFlag(MapiFileNameWarnings.PaddedName), a.FileNameWarnings.ToString());
        Assert.Equal(name, a.FileName); // the name is exactly as stored
    }

    [Fact]
    public void Only_padding_that_hides_an_extension_is_flagged()
    {
        string eight = new string(' ', 8), seven = new string(' ', 7);
        string[] names =
        {
            "long" + eight + "gap in the middle of a name.txt", // the D-511 case: "long" shows no extension
            "report.pdf" + eight,                               // blanks after the last dot: not this flag
            "Q3 results.v2" + seven + "final.xlsx",             // 7 blanks: under the 8 the rule needs
            "Q3 results.v2" + eight + "final.xlsx",             // 8 after a name that ends in an extension: flagged
            "plain.txt",
        };
        var flagged = names.Where(n => Attachment(n).FileNameWarnings.HasFlag(MapiFileNameWarnings.PaddedName)).ToArray();
        Assert.Equal(new[] { "Q3 results.v2" + eight + "final.xlsx" }, flagged);
    }

    // ---- N-1 ------------------------------------------------------------------------------------------------------

    [Fact]
    public void Text_in_an_unknown_ignorable_destination_is_warned_and_the_output_is_unchanged()
    {
        var (text, w) = Text("{\\rtf1\\fromtext before{\\*\\futurething hidden words}{\\*\\futurething more} after}");
        Assert.Equal("before after", text);
        var d = Assert.Single(Of(w, MapiWarningCode.TextDestinationOmitted));
        Assert.StartsWith("2 \\*\\futurething destination(s) holding text", d.Detail);
    }

    [Fact]
    public void The_unicode_copy_of_upr_text_is_warned_and_the_ansi_copy_kept()
    {
        var (text, w) = Text("{\\rtf1\\fromtext A{\\upr{caf\\'e9}{\\*\\ud{caf\\u233?}}}B}");
        Assert.Equal("AcaféB", text); // the ANSI copy, as before
        var d = Assert.Single(Of(w, MapiWarningCode.TextDestinationOmitted));
        Assert.StartsWith("1 \\*\\ud destination(s), the Unicode copy of \\upr text", d.Detail);
    }

    [Fact]
    public void Known_metadata_and_empty_unknown_destinations_give_no_warning_but_a_text_one_does()
    {
        // \*\generator, \*\formatConverter, \*\expandedcolortbl, \*\defchp hold no readable text; nor does \*\emptything.
        var (text, w) = Text("{\\rtf1\\fromtext{\\*\\generator Writer 1.0;}{\\*\\formatConverter converted from html;}"
                             + "{\\*\\expandedcolortbl;;}{\\*\\defchp \\fs22}"
                             + "{\\*\\emptything \\b }x{\\*\\unknownword y}}");
        Assert.Equal("x", text);
        Assert.Equal(new[] { "unknownword" },
            Of(w, MapiWarningCode.TextDestinationOmitted).Select(x => x.Detail.Split('\\')[2].Split(' ')[0]));
    }

    [Fact]
    public void Under_htmlrtf_an_unknown_destination_is_rtf_only_and_not_warned()
    {
        var (html, w) = Html("{\\rtf1\\fromhtml1{\\*\\htmltag <p>}{\\htmlrtf {\\*\\rtfonly words}\\htmlrtf0}{\\*\\other text}x}");
        Assert.Equal("<p>x", html);
        var d = Assert.Single(Of(w, MapiWarningCode.TextDestinationOmitted));
        Assert.StartsWith("1 \\*\\other", d.Detail);
    }

    // ---- N-2 ------------------------------------------------------------------------------------------------------

    [Fact]
    public void Dynamic_values_are_warned_with_their_names_and_counts()
    {
        var (text, w) = Text("{\\rtf1\\fromtext Printed \\chdate at \\chtime, page \\chpgn of section \\sectnum; \\chpgn}");
        Assert.Equal("Printed at , page of section ; ", text); // as before (the space after a word is its delimiter)
        var d = Assert.Single(Of(w, MapiWarningCode.DynamicValueOmitted));
        Assert.StartsWith("\\chdate x1, \\chpgn x2, \\chtime x1, \\sectnum x1: these stand for a value", d.Detail);
    }

    [Fact]
    public void Dynamic_values_under_htmlrtf_are_not_warned()
    {
        var (_, w) = Html("{\\rtf1\\fromhtml1{\\*\\htmltag <p>}\\htmlrtf \\chdate \\htmlrtf0 x}");
        Assert.Empty(Of(w, MapiWarningCode.DynamicValueOmitted));
        var (_, w2) = Html("{\\rtf1\\fromhtml1{\\*\\htmltag <p>}\\chdate x}");
        Assert.Single(Of(w2, MapiWarningCode.DynamicValueOmitted));
    }
}

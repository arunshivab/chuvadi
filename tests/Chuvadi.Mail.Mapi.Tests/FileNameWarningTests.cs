using Chuvadi.Mail.Mapi.Internal;

namespace Chuvadi.Mail.Mapi.Tests;

public class FileNameWarningTests
{
    private static MapiFileNameWarnings W(string? longName, string? shortName = null, string? mime = null) =>
        FileNameChecks.Check(longName, shortName, mime);

    [Theory]
    [InlineData("report.pdf")]
    [InlineData("  spaced  name.docx")]
    [InlineData("சுவடி அறிக்கை.pdf")]
    [InlineData("archive.tar.gz")]
    public void Ordinary_names_have_no_warnings(string name) => Assert.Equal(MapiFileNameWarnings.None, W(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Missing_name_is_empty(string? name) => Assert.Equal(MapiFileNameWarnings.Empty, W(name));

    [Fact]
    public void Short_name_used_when_long_name_missing() => Assert.Equal(MapiFileNameWarnings.None, W(null, "REPORT~1.PDF"));

    [Theory]
    [InlineData("a/b.txt", MapiFileNameWarnings.PathSeparator)]
    [InlineData("a\\b.txt", MapiFileNameWarnings.PathSeparator)]
    [InlineData("..\\..\\evil.exe", MapiFileNameWarnings.PathSeparator | MapiFileNameWarnings.DotDotSegment)]
    [InlineData("/etc/passwd", MapiFileNameWarnings.PathSeparator | MapiFileNameWarnings.Rooted)]
    [InlineData("C:x.txt", MapiFileNameWarnings.Rooted | MapiFileNameWarnings.WindowsInvalidCharacter)]
    [InlineData("\\\\server\\share\\x", MapiFileNameWarnings.PathSeparator | MapiFileNameWarnings.Rooted)]
    [InlineData("tab\there.txt", MapiFileNameWarnings.ControlCharacter)]
    [InlineData("nul\u0000.txt", MapiFileNameWarnings.ControlCharacter)]
    [InlineData("c1\u0085.txt", MapiFileNameWarnings.ControlCharacter)]
    [InlineData("invoice‮fdp.exe", MapiFileNameWarnings.BidiControl)]
    [InlineData("x⁦y.txt", MapiFileNameWarnings.BidiControl)]
    [InlineData("CON", MapiFileNameWarnings.WindowsDeviceName)]
    [InlineData("nul.txt", MapiFileNameWarnings.WindowsDeviceName)]
    [InlineData("COM¹.log", MapiFileNameWarnings.WindowsDeviceName)]
    [InlineData("lpt9.tar.gz", MapiFileNameWarnings.WindowsDeviceName)]
    [InlineData("name.", MapiFileNameWarnings.TrailingDotOrSpace)]
    [InlineData("name ", MapiFileNameWarnings.TrailingDotOrSpace)]
    [InlineData("a:stream.txt", MapiFileNameWarnings.Rooted | MapiFileNameWarnings.WindowsInvalidCharacter)]
    [InlineData("report.txt:hidden", MapiFileNameWarnings.WindowsInvalidCharacter)]
    [InlineData("what?.txt", MapiFileNameWarnings.WindowsInvalidCharacter)]
    [InlineData("a|b<c>.txt", MapiFileNameWarnings.WindowsInvalidCharacter)]
    public void Each_problem_is_flagged(string name, MapiFileNameWarnings expected) => Assert.Equal(expected, W(name));

    [Fact]
    public void Console_like_names_that_are_not_devices_are_fine() =>
        Assert.Equal(MapiFileNameWarnings.None, W("console.txt"));

    [Fact]
    public void Long_and_short_extensions_differing_is_flagged()
    {
        Assert.Equal(MapiFileNameWarnings.LongAndShortNameDiffer, W("report.pdf", "REPORT~1.EXE"));
        Assert.Equal(MapiFileNameWarnings.None, W("long report name.pdf", "LONGRE~1.PDF"));
    }

    [Fact]
    public void Extension_against_mime_type()
    {
        Assert.Equal(MapiFileNameWarnings.ExtensionDiffersFromMimeType, W("invoice.exe", mime: "application/pdf"));
        Assert.Equal(MapiFileNameWarnings.None, W("invoice.PDF", mime: "application/pdf"));
        Assert.Equal(MapiFileNameWarnings.None, W("photo.jpeg", mime: "image/jpeg; name=photo.jpeg"));
        Assert.Equal(MapiFileNameWarnings.None, W("data.xyz", mime: "application/octet-stream")); // not in the table: never flagged
    }

    [Fact]
    public void Several_flags_combine()
    {
        var w = W("..\\report‮fdp.exe ", mime: "application/pdf");
        Assert.True(w.HasFlag(MapiFileNameWarnings.PathSeparator));
        Assert.True(w.HasFlag(MapiFileNameWarnings.DotDotSegment));
        Assert.True(w.HasFlag(MapiFileNameWarnings.BidiControl));
        Assert.True(w.HasFlag(MapiFileNameWarnings.TrailingDotOrSpace));
        Assert.True(w.HasFlag(MapiFileNameWarnings.ExtensionDiffersFromMimeType));
    }
}

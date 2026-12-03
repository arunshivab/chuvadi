using Chuvadi.Pim.Contacts;
using static Chuvadi.Pim.Tests.Helpers;

namespace Chuvadi.Pim.Tests;

public class VCardLimitTests
{
    private static string Card(string body) => Crlf("BEGIN:VCARD\nVERSION:3.0\n" + body + "\nEND:VCARD");

    private static void Limit(string name, Action act)
        => Assert.Equal(name, Assert.Throws<PimLimitExceededException>(act).LimitName);

    [Fact]
    public void Each_limit_throws_with_its_name()
    {
        Limit("MaxInputBytes", () => VCardReader.Read(Card("FN:A"), new VCardReaderOptions { MaxInputBytes = 10 }));
        Limit("MaxCards", () => VCardReader.Read(Card("FN:A") + "\r\n" + Card("FN:B"), new VCardReaderOptions { MaxCards = 1 }));
        Limit("MaxPropertiesPerCard", () => VCardReader.Read(Card("FN:A\nTEL:1"), new VCardReaderOptions { MaxPropertiesPerCard = 2 }));
        Limit("MaxUnfoldedLineBytes", () => VCardReader.Read(Card("FN:" + new string('a', 50) + "\r\n " + new string('b', 50)), new VCardReaderOptions { MaxUnfoldedLineBytes = 80 }));
        Limit("MaxParametersPerProperty", () => VCardReader.Read(Card("TEL;A=1;B=2;C=3:1"), new VCardReaderOptions { MaxParametersPerProperty = 2 }));
        Limit("MaxParameterValues", () => VCardReader.Read(Card("TEL;TYPE=a,b,c:1"), new VCardReaderOptions { MaxParameterValues = 2 }));
        Limit("MaxNestingDepth", () => VCardReader.Read(Crlf(string.Concat(Enumerable.Repeat("BEGIN:VCARD\n", 5))), new VCardReaderOptions()));
    }

    [Fact]
    public void Defaults_are_on_and_trusted_turns_them_off()
    {
        var d = new VCardReaderOptions();
        Assert.Equal(64L * 1024 * 1024, d.MaxInputBytes);
        Assert.Equal(100_000, d.MaxCards);
        Assert.Equal(5_000, d.MaxPropertiesPerCard);
        Assert.Equal(8L * 1024 * 1024, d.MaxUnfoldedLineBytes);
        Assert.Equal(64, d.MaxParametersPerProperty);
        Assert.Equal(64, d.MaxParameterValues);
        Assert.Equal(4, d.MaxNestingDepth);
        Assert.Equal(2L * 1024 * 1024, d.MaxBinaryBytes);
        Assert.Equal(1_000, d.MaxWarnings);
        var t = VCardReaderOptions.ForTrustedInput();
        Assert.True(t.MaxInputBytes is null && t.MaxCards is null && t.MaxPropertiesPerCard is null && t.MaxUnfoldedLineBytes is null
            && t.MaxParametersPerProperty is null && t.MaxParameterValues is null && t.MaxNestingDepth is null && t.MaxBinaryBytes is null
            && t.MaxWarnings is null);
    }

    [Fact]
    public void Warnings_beyond_the_cap_are_counted()
    {
        string body = string.Join("\n", Enumerable.Repeat("no colon here", 30));
        VCardReadResult r = VCardReader.Read(Card(body), new VCardReaderOptions { MaxWarnings = 10 });
        Assert.Equal(10, r.Warnings.Count);
        Assert.Equal(20, r.WarningsNotRecorded);
    }

    [Fact]
    public void Million_continuation_lines_are_linear()
    {
        var sb = new System.Text.StringBuilder("BEGIN:VCARD\r\nVERSION:3.0\r\nFN:A");
        for (int i = 0; i < 1_000_000; i++) sb.Append("\r\n ");
        sb.Append("\r\nEND:VCARD\r\n");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("A", VCardReader.Read(sb.ToString()).Cards.Single().FormattedName);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), sw.Elapsed.ToString());
    }

    [Fact]
    public void Deep_begin_nesting_with_trusted_input_needs_no_stack()
    {
        string deep = Crlf(string.Concat(Enumerable.Repeat("BEGIN:VCARD\nAGENT:\n", 20_000)) + string.Concat(Enumerable.Repeat("END:VCARD\n", 20_000)));
        Exception? failure = null;
        VCardReadResult? r = null;
        var t = new Thread(() =>
        {
            try { r = VCardReader.Read(deep, VCardReaderOptions.ForTrustedInput()); }
            catch (Exception e) { failure = e; }
        }, 256 * 1024);
        t.Start();
        t.Join();
        Assert.Null(failure);
        Assert.Single(r!.Cards);
    }

    [Fact]
    public void Cancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => VCardReader.Read(Card("FN:A"), null, cts.Token));
    }
}

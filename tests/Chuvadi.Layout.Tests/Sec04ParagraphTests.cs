using System.Diagnostics;
using Chuvadi.Layout.Text;

namespace Chuvadi.Layout.Tests;

/// <summary>
/// D-436, Audit B re-check SEC-04: a single paragraph at the 200,000-character cap is laid out in linear time whatever
/// it holds. In 0.3.1 combining marks, joiners and regional indicators cost about n²/2 steps in the line breaker
/// (8 to 12 s at the cap), the emitter scanned the whole paragraph for every line, and the line fitter measured the
/// rest of a long unbreakable word for every line. Output is unchanged (the Unicode LineBreakTest.txt cases still pass,
/// and the 88-document snapshot and 62 previews are byte-identical); only the time changes.
/// </summary>
public class Sec04ParagraphTests
{
    private const int N = 199_000;

    // The bound is deliberately loose for slow CI machines: before the fix the worst of these took 8 to 12 s on a
    // desktop, after it under 0.2 s.
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(4);

    public static TheoryData<string> Cases => new TheoryData<string>
    {
        "combining-marks", "joiners", "joiners-and-marks", "regional-indicators", "digit-then-solidus", "digit-then-comma",
        "zero-width-space-then-spaces", "open-paren-then-spaces", "quote-then-spaces", "number-then-marks", "space-then-marks",
        "tamil", "cjk", "emoji-zwj", "hyphens", "spaces",
    };

    private static string Build(string name) => name switch
    {
        "combining-marks" => "a" + new string('́', N),
        "joiners" => "a" + new string('‍', N),
        "joiners-and-marks" => "a" + string.Concat(Enumerable.Repeat("‍́", N / 2)),
        "regional-indicators" => string.Concat(Enumerable.Repeat("\U0001F1EE", N / 2)),
        "digit-then-solidus" => "1" + new string('/', N),
        "digit-then-comma" => "1" + new string(',', N),
        "zero-width-space-then-spaces" => "​" + new string(' ', N) + "a",
        "open-paren-then-spaces" => "(" + new string(' ', N) + "a",
        "quote-then-spaces" => "\"" + new string(' ', N) + "(",
        "number-then-marks" => "1" + new string('́', N),
        "space-then-marks" => " " + new string('́', N),
        "tamil" => string.Concat(Enumerable.Repeat("தமிழ் ", N / 6)),
        "cjk" => new string('中', N),
        "emoji-zwj" => string.Concat(Enumerable.Repeat("👩‍", N / 3)),
        "hyphens" => string.Concat(Enumerable.Repeat("a-", N / 2)),
        "spaces" => "a" + new string(' ', N) + "b",
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_paragraph_at_the_cap_lays_out_in_linear_time(string name)
    {
        string text = Build(name);
        Assert.True(text.Length <= 200_000);
        Stopwatch sw = Stopwatch.StartNew();
        using LaidOutDocument d = DocumentLayout.OpenText(text);
        int pages = 0;
        while (true)
        {
            try
            {
                d.GetPage(pages);
            }
            catch (ArgumentOutOfRangeException)
            {
                break;
            }
            pages++;
        }
        sw.Stop();
        Assert.True(pages >= 1);
        Assert.True(sw.Elapsed < Bound, $"{name}: {sw.Elapsed.TotalMilliseconds:F0} ms for {pages} page(s)");
    }

    [Fact]
    public void Doubling_combining_marks_does_not_quadruple_the_time()
    {
        // In 0.3.1: 50 k marks 1.0 s, 100 k 2.3 s, 199 k 8.1 s. Linear now; the ratio is checked with room for noise.
        static double Time(int n)
        {
            string text = "a" + new string('́', n);
            DocumentLayout.OpenText(text).Dispose(); // warm-up
            Stopwatch sw = Stopwatch.StartNew();
            for (int r = 0; r < 3; r++)
            {
                LineBreaker.GetOpportunities(text);
            }
            return sw.Elapsed.TotalMilliseconds;
        }
        double small = Math.Max(Time(50_000), 1);
        double large = Time(200_000);
        Assert.True(large < small * 10, $"50 k: {small:F1} ms, 200 k: {large:F1} ms (quadratic would be about 16x)");
    }

    [Fact]
    public void The_line_breaker_honours_cancellation_inside_one_paragraph()
    {
        using CancellationTokenSource cts = new CancellationTokenSource();
        cts.Cancel();
        string text = "a" + new string('́', 20_000);
        Assert.Throws<OperationCanceledException>(() => LineBreaker.GetOpportunities(text, cts.Token));
        // Without a token the public method is unchanged.
        Assert.Equal(text.Length + 1, LineBreaker.GetOpportunities(text).Length);
    }

    [Fact]
    public void Layout_of_one_long_paragraph_stops_when_cancelled()
    {
        using CancellationTokenSource cts = new CancellationTokenSource();
        string text = "a" + new string('́', N);
        using LaidOutDocument d = DocumentLayout.OpenText(text, null, null, CancellationToken.None);
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => d.GetPage(0, cts.Token));
    }
}

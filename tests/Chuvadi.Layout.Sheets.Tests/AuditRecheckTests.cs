using System.Diagnostics;
using Xunit.Abstractions;

namespace Chuvadi.Layout.Sheets.Tests;

/// <summary>
/// D-436, Audit B re-check (D-408): NEW-B (a part over the size limit is a limit, not a damaged file) and NEW-A (a
/// conditional format that joins long text, fixed in Chuvadi.Sheets 2.3.0, which Layout.Sheets 0.3.2 requires).
/// </summary>
public class AuditRecheckTests
{
    private readonly ITestOutputHelper _out;

    public AuditRecheckTests(ITestOutputHelper output) => _out = output;

    // ---------- NEW-B ----------

    [Fact]
    public void A_part_over_the_size_limit_is_a_limit_not_a_damaged_file()
    {
        byte[] xlsx = CraftedXlsx.LargePart(3 * 1024 * 1024);
        LayoutOptions options = new LayoutOptions();
        options.Limits.MaxSourceBytes = 2 * 1024 * 1024; // the part limit Layout passes to Chuvadi.Sheets
        Assert.True(xlsx.Length < options.Limits.MaxSourceBytes, $"the crafted file is {xlsx.Length} bytes");
        LayoutLimitExceededException ex = Assert.Throws<LayoutLimitExceededException>(() => SheetsLayout.Open(xlsx, null, options));
        Assert.Equal("MaxPartBytes", ex.LimitName);
        Assert.Equal(options.Limits.MaxSourceBytes, ex.Limit);
        Assert.True(ex.Actual > ex.Limit);
    }

    [Fact]
    public void The_same_workbook_opens_with_a_large_enough_limit()
    {
        byte[] xlsx = CraftedXlsx.LargePart(3 * 1024 * 1024);
        using LaidOutDocument d = SheetsLayout.Open(xlsx);
        Assert.True(d.PageCount >= 1);
    }

    [Fact]
    public void A_damaged_zip_is_still_a_format_error()
    {
        byte[] xlsx = CraftedXlsx.LargePart(64 * 1024);
        // Damage the compressed data of the last entry written (the sheet), leaving the zip directory readable.
        for (int i = xlsx.Length / 3; i < xlsx.Length / 3 + 64; i++)
        {
            xlsx[i] ^= 0x5A;
        }
        Exception ex = Assert.ThrowsAny<Exception>(() => SheetsLayout.Open(xlsx));
        Assert.IsType<LayoutFormatException>(ex);
    }

    // ---------- NEW-A (needs Chuvadi.Sheets 2.3.0, train layer 7) ----------

    [Fact]
    public void A_conditional_format_joining_long_text_finishes_quickly()
    {
        // The auditor's file: A1 holds 30,000 characters, the rule joins it 2,000 times. Chuvadi.Sheets 2.2.1: 36 s and
        // 1.3 GB. With the 2.3.0 fix the join stops at Excel's 32,767-character cell limit (#VALUE!), so the rule is
        // not met, and the page lays out at once.
        Version sheets = typeof(Chuvadi.Sheets.Model.Workbook).Assembly.GetName().Version!;
        if (sheets < new Version(2, 3, 0))
        {
            // Built against an older Chuvadi.Sheets (a train-base before layer 7): the fix is not there to test.
            _out.WriteLine($"NEW-A not checked: Chuvadi.Sheets {sheets} is below 2.3.0, which carries the fix.");
            return;
        }
        byte[] xlsx = CraftedXlsx.JoinedText(30_000, 2_000);
        Stopwatch sw = Stopwatch.StartNew();
        using LaidOutDocument d = SheetsLayout.Open(xlsx);
        d.GetPage(0);
        sw.Stop();
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"{sw.Elapsed.TotalMilliseconds:F0} ms");
    }
}

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Chuvadi.Internal.Tests;

/// <summary>
/// Speed checks in the tests count CPU time (tests/Shared/CpuWatch.cs), so a full parallel test run, or a busy machine,
/// can't fail them. These tests keep it that way for every library's tests and manual-test harnesses.
/// </summary>
public class TimingChecksTests
{
    // A clock variable being set: "var sw = Stopwatch.StartNew()", "Stopwatch sw = new Stopwatch()", "var sw = CpuWatch.StartNew()".
    private static readonly Regex ClockVariable = new(
        @"\b(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*(?:new\s+(?:System\.Diagnostics\.)?(?<kind>Stopwatch)\s*\(\s*\)|(?:System\.Diagnostics\.)?(?<kind>Stopwatch|CpuWatch)\.StartNew\s*\(\s*\))",
        RegexOptions.Compiled);

    // A comparison on a clock's Elapsed: "sw.Elapsed < x", "sw.ElapsedMilliseconds > x", "x >= sw.Elapsed",
    // "InRange(sw.Elapsed, ...)", "sw.Elapsed.CompareTo(x)". An arrow (=>) is not a comparison.
    private static readonly Regex ElapsedComparison = new(
        @"\b(?<name>[A-Za-z_][A-Za-z0-9_]*)\.Elapsed\w*(?:\.\w+)*\s*(?:<=?|>=?(?!>)|\.CompareTo\b)"
        + @"|(?<![=<>-])(?:<=?|>=?)\s*(?<name>[A-Za-z_][A-Za-z0-9_]*)\.Elapsed"
        + @"|InRange\(\s*(?<name>[A-Za-z_][A-Za-z0-9_]*)\.Elapsed",
        RegexOptions.Compiled);

    [Fact]
    public void Timing_checks_use_cpu_time()
    {
        string root = RepositoryRoot();
        var offenders = new List<string>();
        foreach (string folder in new[] { "tests", "samples" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.Contains("/bin/") || relative.Contains("/obj/")
                    || relative is "tests/Shared/CpuWatch.cs" or "tests/Chuvadi.Internal.Tests/TimingChecksTests.cs") continue;
                string[] lines = File.ReadAllLines(file);
                // Which clock each name holds, as set on the nearest line above (a name can be a CpuWatch in one test and a
                // Stopwatch in the next).
                var clock = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int i = 0; i < lines.Length; i++)
                {
                    foreach (Match m in ElapsedComparison.Matches(lines[i]))
                    {
                        if (clock.GetValueOrDefault(m.Groups["name"].Value) != "Stopwatch") continue;
                        bool marked = lines[i].Contains("// wall-clock:", StringComparison.Ordinal)
                            || (i > 0 && lines[i - 1].TrimStart().StartsWith("// wall-clock:", StringComparison.Ordinal));
                        if (!marked) offenders.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
                    }
                    foreach (Match m in ClockVariable.Matches(lines[i])) clock[m.Groups["name"].Value] = m.Groups["kind"].Value;
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "These speed checks use a wall clock, so a loaded machine or a full parallel test run can fail them though the "
            + "code is as fast as ever. Use CpuWatch.StartNew() in place of Stopwatch.StartNew() (it counts only this thread's CPU time); "
            + "if the check is truly about waiting (a timeout, a network wait, a fuzz time budget), put a "
            + "\"// wall-clock: <why>\" comment on the line above it.\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void The_guard_finds_a_wall_clock_check_and_leaves_the_others()
    {
        Assert.Matches(ElapsedComparison, "Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3));");
        Assert.Matches(ElapsedComparison, "Assert.True(sw.ElapsedMilliseconds < 5000);");
        Assert.Matches(ElapsedComparison, "Assert.True(sw.Elapsed.TotalSeconds < 5, \"took\");");
        Assert.Matches(ElapsedComparison, "Assert.True(limit > sw.Elapsed);");
        Assert.Matches(ElapsedComparison, "Assert.InRange(watch.Elapsed, a, b);");
        Assert.DoesNotMatch(ElapsedComparison, "public TimeSpan Wall => _wall.Elapsed;");
        Assert.DoesNotMatch(ElapsedComparison, "Console.WriteLine($\"took {sw.Elapsed}\");");
        Assert.Equal("Stopwatch", ClockVariable.Match("var sw = Stopwatch.StartNew();").Groups["kind"].Value);
        Assert.Equal("Stopwatch", ClockVariable.Match("var w = System.Diagnostics.Stopwatch.StartNew();").Groups["kind"].Value);
        Assert.Equal("Stopwatch", ClockVariable.Match("Stopwatch t = new Stopwatch();").Groups["kind"].Value);
        Assert.Equal("CpuWatch", ClockVariable.Match("var sw = CpuWatch.StartNew();").Groups["kind"].Value);
    }

    [Fact]
    public void The_cpu_clock_counts_work()
    {
        var cpu = CpuWatch.StartNew();
        var wall = Stopwatch.StartNew();
        double sink = 0;
        // wall-clock: a safety stop for a broken clock, not a speed check
        while (cpu.Elapsed < TimeSpan.FromMilliseconds(50) && wall.Elapsed < TimeSpan.FromSeconds(60)) sink += Math.Sqrt(sink + 1);
        Assert.True(cpu.Elapsed >= TimeSpan.FromMilliseconds(50), $"CPU {cpu.Elapsed} after {wall.Elapsed} of busy work ({sink})");
    }

    [Fact]
    public void The_cpu_clock_resolves_a_millisecond()
    {
        // A coarse clock (Windows' GetThreadTimes moves in 15.6 ms steps) reads a few milliseconds of work as 0 or as
        // one whole step, and a ratio of two such readings means nothing. Four times the work must read as about four times.
        // The work itself must cost the same in every sample, or the ratio measures the machine instead of the clock
        // (D-964): Work is compiled fully optimised from its first call, so tiered compilation can't make early samples
        // slower than later ones; the small and large samples alternate, so a change of CPU speed or a busy moment hits
        // both sizes alike; and each size keeps its best of nine.
        Work(200_000);   // warm up
        double small = double.MaxValue, large = double.MaxValue;
        for (int r = 0; r < 9; r++)
        {
            small = Math.Min(small, Time(500_000));
            large = Math.Min(large, Time(2_000_000));
        }
        Assert.True(small > 0, $"{small} ms for the small run");
        double ratio = large / small;
        Assert.True(ratio is > 2 and < 8, $"small {small:0.000} ms, 4x {large:0.000} ms: ratio {ratio:0.00}, not about 4 (best of 9 each)");

        static double Time(int n)
        {
            var cpu = CpuWatch.StartNew();
            GC.KeepAlive(Work(n));
            return cpu.Elapsed.TotalMilliseconds;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization | MethodImplOptions.NoInlining)]
    private static double Work(int n)
    {
        double sink = 0;
        for (int i = 0; i < n; i++) sink += Math.Sqrt(sink + i);
        return sink;
    }

    [Fact]
    public void The_cpu_clock_does_not_count_waiting()
    {
        // Waiting is what a loaded machine adds to a wall clock; the CPU clock must not see it.
        var cpu = CpuWatch.StartNew();
        Thread.Sleep(400);
        cpu.Stop();
        Assert.True(cpu.Elapsed < TimeSpan.FromMilliseconds(100), $"CPU {cpu.Elapsed} over a 400 ms sleep (wall {cpu.Wall})");
        Assert.True(cpu.Wall >= TimeSpan.FromMilliseconds(350));
    }

    [Fact]
    public void The_cpu_clock_must_be_read_on_its_own_thread()
    {
        var cpu = CpuWatch.StartNew();
        Exception? error = null;
        var t = new Thread(() => error = Record.Exception(() => _ = cpu.Elapsed));
        t.Start();
        t.Join();
        Assert.IsType<InvalidOperationException>(error);
    }

    private static string RepositoryRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Chuvadi.slnx"))) return d.FullName;
        }
        throw new InvalidOperationException("Chuvadi.slnx not found above " + AppContext.BaseDirectory);
    }
}

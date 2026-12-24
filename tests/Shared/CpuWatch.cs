// Test-only. Linked into every *.Tests and *.ManualTests project by the root Directory.Build.props; never shipped.

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

/// <summary>
/// The clock for speed checks in tests: it counts only the CPU time the current thread itself spends, as the operating
/// system reports it (QueryThreadCycleTime on Windows, calibrated once against GetThreadTimes; clock_gettime(CLOCK_THREAD_CPUTIME_ID) on
/// Linux, Android and macOS), to well under a millisecond.
/// A wall clock (<see cref="Stopwatch"/>) also counts the time the thread waits while other work runs: other test
/// projects in a full <c>dotnet test</c> run, other test classes in the same project, a busy CI runner. A budget such as
/// "lays out in under 3 s" then fails on a loaded machine though the code is as fast as ever. CPU time doesn't grow with
/// the load, so the budget checks only what it means to check: the work itself.
/// <para>Same shape as <see cref="Stopwatch"/>: <c>var sw = CpuWatch.StartNew(); ... Assert.True(sw.Elapsed &lt; limit)</c>.
/// Start and read it on the same thread, around synchronous work (it throws otherwise). Work the code under test hands to
/// other threads is not counted. A check that is truly about waiting (a timeout, a network wait, a fuzz time budget)
/// keeps a <see cref="Stopwatch"/> with a <c>// wall-clock:</c> comment saying why; the guard test
/// <c>TimingChecksUseCpuTime</c> in Chuvadi.Internal.Tests fails on any other wall-clock comparison.</para>
/// </summary>
[DebuggerDisplay("{Elapsed}")]
internal sealed class CpuWatch
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly Stopwatch _wall = new();
    private long _startTicks;
    private long _stoppedTicks = -1;

    private CpuWatch()
    {
    }

    /// <summary>Starts counting the current thread's CPU time.</summary>
    public static CpuWatch StartNew()
    {
        var w = new CpuWatch();
        w.Restart();
        return w;
    }

    /// <summary>The CPU time this thread has spent since the start (frozen by <see cref="Stop"/>).</summary>
    public TimeSpan Elapsed => TimeSpan.FromTicks((_stoppedTicks >= 0 ? _stoppedTicks : Now()) - _startTicks);

    /// <summary><see cref="Elapsed"/> in whole milliseconds.</summary>
    public long ElapsedMilliseconds => (long)Elapsed.TotalMilliseconds;

    /// <summary>Wall-clock time since the start, for messages only (never for a pass or fail).</summary>
    public TimeSpan Wall => _wall.Elapsed;

    /// <summary>Starts again from zero.</summary>
    public void Restart()
    {
        _stoppedTicks = -1;
        _startTicks = Now();
        _wall.Restart();
    }

    /// <summary>Freezes <see cref="Elapsed"/>.</summary>
    public void Stop()
    {
        if (_stoppedTicks < 0) _stoppedTicks = Now();
        _wall.Stop();
    }

    /// <inheritdoc />
    public override string ToString() => Elapsed.ToString();

    private long Now()
    {
        if (Environment.CurrentManagedThreadId != _thread)
            throw new InvalidOperationException("A CpuWatch counts one thread's CPU time: start and read it on the same thread, around synchronous work.");
        return ThreadCpuTicks();
    }

    /// <summary>The current thread's CPU time (user + kernel) in 100 ns ticks.</summary>
    internal static long ThreadCpuTicks()
    {
        if (OperatingSystem.IsWindows())
        {
            // GetThreadTimes moves only on the scheduler's tick (about 15.6 ms), too coarse for a millisecond's work.
            // QueryThreadCycleTime counts the thread's own cycles at the processor's constant reference rate; one
            // calibration against GetThreadTimes per process turns cycles into time.
            if (!QueryThreadCycleTime(GetCurrentThread(), out ulong cycles))
                throw new InvalidOperationException("QueryThreadCycleTime failed: " + Marshal.GetLastPInvokeError());
            return (long)(cycles * WindowsTicksPerCycle.Value);
        }

        int clock = OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() ? 16 : 3;   // CLOCK_THREAD_CPUTIME_ID
        if (clock_gettime(clock, out Timespec t) != 0)
            throw new InvalidOperationException("clock_gettime(CLOCK_THREAD_CPUTIME_ID) failed: " + Marshal.GetLastPInvokeError());
        return (long)t.Seconds * TimeSpan.TicksPerSecond + (long)t.Nanoseconds / 100;
    }

    // Ticks (100 ns) per thread cycle on this machine: both clocks read across a stretch of busy work that starts and
    // ends on a GetThreadTimes tick, so the tick's coarseness doesn't enter the ratio. About 0.2 s, once per process.
    private static readonly Lazy<double> WindowsTicksPerCycle = new(() =>
    {
        long Times()
        {
            if (!GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user))
                throw new InvalidOperationException("GetThreadTimes failed: " + Marshal.GetLastPInvokeError());
            return kernel + user;
        }
        ulong Cycles() => QueryThreadCycleTime(GetCurrentThread(), out ulong c) ? c : throw new InvalidOperationException("QueryThreadCycleTime failed");
        long t = Times();
        while (Times() == t) { }                       // to the start of a tick
        long t0 = Times();
        ulong c0 = Cycles();
        long t1;
        do { t1 = Times(); } while (t1 - t0 < 1_500_000);   // at least 150 ms of the thread's own time, ending on a tick
        ulong c1 = Cycles();
        return (double)(t1 - t0) / (c1 - c0);
    }, LazyThreadSafetyMode.ExecutionAndPublication);

    [StructLayout(LayoutKind.Sequential)]
    private struct Timespec
    {
        public nint Seconds;
        public nint Nanoseconds;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit, out long kernel, out long user);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);

    [DllImport("libc", SetLastError = true)]
    private static extern int clock_gettime(int clock, out Timespec time);
}

using System;
using System.Diagnostics;
using System.Threading;

namespace Chuvadi.Print.Ipp
{
    /// <summary>
    /// Waits, for a bounded time, for a printer that is not accepting jobs to accept them again (D-456). Many printers
    /// report <c>printer-is-accepting-jobs</c> false, or answer a Print-Job with <c>server-error-not-accepting-jobs</c>
    /// or <c>server-error-busy</c>, while they finish the previous job; that passes. A printer whose
    /// <c>printer-state-reasons</c> say it needs someone (<see cref="IppPrinterCapabilities.RequiresOperator"/>) is not
    /// waited for. Each wait lasts at most the timeout; <see cref="TimeSpan.Zero"/> means do not wait.
    /// </summary>
    internal static class IppAcceptWait
    {
        /// <summary>The default wait: 5 minutes (Arun, D-456).</summary>
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

        public static void Validate(TimeSpan timeout, string name)
        {
            if (timeout < TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan) throw new ArgumentOutOfRangeException(name);
        }

        /// <summary>
        /// Returns <paramref name="capabilities"/> when the printer accepts jobs, otherwise polls
        /// <paramref name="query"/> until it does and returns those capabilities. Throws <see cref="IppException"/> at
        /// once when the printer needs an operator or <paramref name="timeout"/> is zero, and when the timeout passes.
        /// </summary>
        public static IppPrinterCapabilities UntilAccepting(IppPrinterCapabilities capabilities, Func<CancellationToken, IppPrinterCapabilities> query,
                                                            TimeSpan timeout, TimeSpan pollInterval, CancellationToken cancellationToken)
        {
            if (capabilities.IsAcceptingJobs) return capabilities;
            Stopwatch elapsed = Stopwatch.StartNew();
            while (true)
            {
                if (capabilities.RequiresOperator || timeout == TimeSpan.Zero)
                    throw new IppException(NotAccepting(capabilities), (short)IppStatusCode.ServerErrorNotAcceptingJobs);
                if (!Pause(elapsed, timeout, pollInterval, cancellationToken))
                    throw new IppException("The printer did not accept jobs within " + Describe(timeout) + Reasons(capabilities) + ".",
                                           (short)IppStatusCode.ServerErrorNotAcceptingJobs);
                capabilities = query(cancellationToken);
                if (capabilities.IsAcceptingJobs) return capabilities;
            }
        }

        /// <summary>
        /// Runs <paramref name="send"/> (one Print-Job). When the printer answers that it is busy or not accepting jobs,
        /// waits as <see cref="UntilAccepting"/> does, calls <paramref name="rewind"/> and sends again, within
        /// <paramref name="timeout"/>. With a zero timeout the printer's answer is thrown as it came.
        /// </summary>
        public static int Send(Func<int> send, Action rewind, Func<CancellationToken, IppPrinterCapabilities> query,
                               TimeSpan timeout, TimeSpan pollInterval, CancellationToken cancellationToken)
        {
            Stopwatch elapsed = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    return send();
                }
                catch (IppException ex) when (IsBusy(ex.StatusCode) && timeout != TimeSpan.Zero)
                {
                    if (!Pause(elapsed, timeout, pollInterval, cancellationToken))
                        throw new IppException("The printer stayed busy for " + Describe(timeout) + ": " + ex.Message, ex.StatusCode, ex.Response, ex);
                    IppPrinterCapabilities capabilities = query(cancellationToken);
                    if (!capabilities.IsAcceptingJobs)
                    {
                        if (capabilities.RequiresOperator)
                            throw new IppException(NotAccepting(capabilities), ex.StatusCode, ex.Response, ex);
                        TimeSpan left = timeout == Timeout.InfiniteTimeSpan ? timeout : timeout - elapsed.Elapsed;
                        if (left <= TimeSpan.Zero)
                            throw new IppException("The printer stayed busy for " + Describe(timeout) + ": " + ex.Message, ex.StatusCode, ex.Response, ex);
                        UntilAccepting(capabilities, query, left, pollInterval, cancellationToken);
                    }
                    rewind();
                }
            }
        }

        internal static bool IsBusy(short status)
            => status == (short)IppStatusCode.ServerErrorNotAcceptingJobs || status == (short)IppStatusCode.ServerErrorBusy;

        /// <summary>"The printer is not accepting jobs" with its state reasons, as the fail-at-once message.</summary>
        internal static string NotAccepting(IppPrinterCapabilities capabilities)
            => "The printer is not accepting jobs" + Reasons(capabilities) + ".";

        private static string Reasons(IppPrinterCapabilities capabilities)
        {
            var reasons = new System.Collections.Generic.List<string>();
            foreach (string r in capabilities.StateReasons) if (!string.Equals(r, "none", StringComparison.OrdinalIgnoreCase)) reasons.Add(r);
            return reasons.Count == 0 ? string.Empty : " (printer-state-reasons: " + string.Join(", ", reasons) + ")";
        }

        /// <summary>Sleeps one poll interval, or less near the end; false when the timeout has already passed.</summary>
        private static bool Pause(Stopwatch elapsed, TimeSpan timeout, TimeSpan pollInterval, CancellationToken cancellationToken)
        {
            TimeSpan wait = pollInterval > TimeSpan.Zero ? pollInterval : TimeSpan.FromMilliseconds(1);
            if (timeout != Timeout.InfiniteTimeSpan)
            {
                TimeSpan left = timeout - elapsed.Elapsed;
                if (left <= TimeSpan.Zero) return false;
                if (left < wait) wait = left;
            }
            if (cancellationToken.WaitHandle.WaitOne(wait)) cancellationToken.ThrowIfCancellationRequested();
            return true;
        }

        private static string Describe(TimeSpan timeout)
            => timeout == Timeout.InfiniteTimeSpan ? "ever" : timeout.TotalSeconds >= 60 && timeout.TotalSeconds % 60 == 0
                ? (timeout.TotalMinutes + " minute" + (timeout.TotalMinutes == 1 ? "" : "s"))
                : (timeout.TotalSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " seconds");
    }
}

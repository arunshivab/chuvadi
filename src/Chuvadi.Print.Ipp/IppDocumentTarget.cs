using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Chuvadi.Print.Ipp
{
    /// <summary>
    /// Sends the original PDF to an IPP printer that accepts it (driverless printing, any OS), with the
    /// print settings as IPP job attributes; the printer rasterises and lays out the pages. Use with
    /// <see cref="PrintJob.SubmitTo"/>. Settings IPP cannot express (alignment, custom margins, custom
    /// scale) are left to the printer and listed in <see cref="LastApproximations"/>.
    /// </summary>
    public sealed class IppDocumentTarget : IDocumentTarget, IDisposable
    {
        private readonly IppClient _client;
        private readonly bool _ownsClient;
        private readonly List<string> _approximations = new();

        public IppDocumentTarget(string printerUri, IppClientOptions? clientOptions = null)
        {
            _client = new IppClient(printerUri, clientOptions);
            _ownsClient = true;
        }

        public IppDocumentTarget(IppClient client)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
        }

        public IppClient Client => _client;

        /// <inheritdoc />
        public string Name => _client.PrinterUri;

        /// <summary>Tray, media type, quality, strictness and extra attributes.</summary>
        public IppJobOptions JobOptions { get; set; } = new();

        /// <summary>
        /// When set, <see cref="Submit"/> waits up to this long for the printer to finish the job and fails if
        /// the printer cancels or aborts it. Null (default) returns once the printer has accepted the job.
        /// </summary>
        public TimeSpan? WaitForCompletion { get; set; }

        /// <summary>How often job state, and a busy printer's state, is polled while waiting. Default 2 seconds.</summary>
        public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

        private TimeSpan _acceptJobsTimeout = IppAcceptWait.DefaultTimeout;

        /// <summary>
        /// How long to wait for a printer that is not accepting jobs, for example while it finishes the previous job
        /// (D-456): before the job, and again if the printer answers the Print-Job with "busy" or "not accepting jobs".
        /// Each wait polls every <see cref="PollInterval"/> and honours the cancellation token. A printer whose state
        /// reasons say it is paused, shut down or deactivated fails at once. Default 5 minutes; <see cref="TimeSpan.Zero"/>
        /// fails at once, as before 1.0.0-rc.8; <see cref="Timeout.InfiniteTimeSpan"/> waits until cancelled.
        /// </summary>
        public TimeSpan AcceptJobsTimeout
        {
            get => _acceptJobsTimeout;
            set
            {
                IppAcceptWait.Validate(value, nameof(AcceptJobsTimeout));
                _acceptJobsTimeout = value;
            }
        }

        /// <summary>Printer job id of the most recent job (0 before the first).</summary>
        public int LastJobId { get; private set; }

        /// <summary>Settings that could not be expressed exactly in the most recent job.</summary>
        public IReadOnlyList<string> LastApproximations => _approximations;

        /// <summary>Printer capabilities read for the most recent job.</summary>
        public IppPrinterCapabilities? LastCapabilities { get; private set; }

        public IppDocumentTarget WithJobOptions(Action<IppJobOptions> configure)
        {
            (configure ?? throw new ArgumentNullException(nameof(configure)))(JobOptions);
            return this;
        }

        public IppDocumentTarget WithWaitForCompletion(TimeSpan? timeout) { WaitForCompletion = timeout; return this; }
        public IppDocumentTarget WithAcceptJobsTimeout(TimeSpan timeout) { AcceptJobsTimeout = timeout; return this; }

        /// <summary>Reads the printer's capabilities.</summary>
        public IppPrinterCapabilities QueryCapabilities(CancellationToken cancellationToken = default)
            => new(_client.GetPrinterAttributes(null, cancellationToken).Group(IppTag.PrinterAttributes)
                   ?? throw new IppException("The printer returned no printer attributes."));

        /// <inheritdoc />
        public void Submit(DocumentSubmission submission, CancellationToken cancellationToken)
        {
            if (submission is null) throw new ArgumentNullException(nameof(submission));
            // The document goes as it is, so a job that leaves annotations or form fields out is refused (N1).
            submission.RequireAllContent("The IPP document target");
            _approximations.Clear();
            IppPrinterCapabilities caps = QueryCapabilities(cancellationToken);
            LastCapabilities = caps;
            caps = IppAcceptWait.UntilAccepting(caps, QueryCapabilities, AcceptJobsTimeout, PollInterval, cancellationToken);
            LastCapabilities = caps;
            string format = submission.ContentType;
            if (caps.DocumentFormats.Count > 0 && !caps.SupportsFormat(format))
            {
                if (caps.SupportsFormat("application/octet-stream")) format = "application/octet-stream";
                else throw new NotSupportedException("The printer does not accept " + submission.ContentType
                                                     + "; print rendered pages with IppPrinterTarget instead.");
            }

            IppAttributeGroup ticket = IppJobTicket.Build(submission.Settings, caps, JobOptions, documentMode: true,
                                                          printerMakesCopies: true, submission.PageCount, null, _approximations);
            // The approximations reach the job's result and audit (1.0.0, D-516), not only LastApproximations.
            foreach (PrintWarning warning in IppApproximations.ToWarnings(_approximations)) submission.ReportWarning(warning);
            using Stream document = AsStream(submission.Document);
            IppJobReply? reply = null;
            LastJobId = IppAcceptWait.Send(
                () => (reply = _client.PrintJobWithReply(document, format, ticket, submission.DocumentTitle ?? "Chuvadi.Print job",
                                                         submission.UserName, submission.Settings.Private, cancellationToken)).JobId,
                () => document.Position = 0, QueryCapabilities, AcceptJobsTimeout, PollInterval, cancellationToken);
            // What the printer says it ignored or substituted is reported too (D-520, IPP-01).
            foreach (string note in reply!.Notes())
            {
                _approximations.Add(note);
                submission.ReportWarning(IppApproximations.ToWarning(note));
            }
            if (WaitForCompletion.HasValue) IppJobWaiter.Wait(_client, LastJobId, submission.UserName, submission.Settings.Private, WaitForCompletion.Value, PollInterval, cancellationToken);
            submission.ReportPrinted(SentPages(submission, caps), null, null);
        }

        /// <summary>
        /// The pages the printer was asked for (D-451): the selected pages when the page count is known and the printer
        /// honours page-ranges (or every page is wanted); otherwise null. Impressions and sheets are laid out by the
        /// printer and are not known.
        /// </summary>
        internal static int? SentPages(DocumentSubmission submission, IppPrinterCapabilities caps)
        {
            if (submission.PageCount is not int count) return null;
            if (submission.Settings.Pages.ToCanonicalString() == "all") return count;
            return caps.PageRangesSupported ? submission.SelectedPageCount : null;
        }

        public void Dispose()
        {
            if (_ownsClient) _client.Dispose();
        }

        private static Stream AsStream(ReadOnlyMemory<byte> memory)
            => MemoryMarshal.TryGetArray(memory, out ArraySegment<byte> segment) && segment.Array is not null
                ? new MemoryStream(segment.Array, segment.Offset, segment.Count, writable: false)
                : new MemoryStream(memory.ToArray(), writable: false);
    }

    internal static class IppJobWaiter
    {
        /// <summary>
        /// Polls the job until it ends, as <paramref name="userName"/> (the job's user, which the job was printed under;
        /// null: the client's), so a printer that shows a job only to its owner answers (1.0.0, D-527).
        /// </summary>
        /// <remarks>A private job (<paramref name="anonymous"/>) is polled with no user, as it was printed (D-529).</remarks>
        public static void Wait(IppClient client, int jobId, string? userName, bool anonymous, TimeSpan timeout, TimeSpan pollInterval,
                                CancellationToken cancellationToken)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                IppJobState state = client.GetJobState(jobId, userName, anonymous, cancellationToken);
                switch (state)
                {
                    case IppJobState.Completed:
                        return;
                    case IppJobState.Canceled:
                    case IppJobState.Aborted:
                        throw new IppException("The printer " + (state == IppJobState.Canceled ? "cancelled" : "aborted") + " job " + jobId + ".");
                }
                if (DateTime.UtcNow >= deadline)
                    throw new TimeoutException("Job " + jobId + " did not finish within " + timeout + " (state " + state + ").");
                if (cancellationToken.WaitHandle.WaitOne(pollInterval)) cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }
}

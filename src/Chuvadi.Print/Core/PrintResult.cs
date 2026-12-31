using System;
using System.Collections.Generic;

namespace Chuvadi.Print
{
    /// <summary>The outcome of a print or submit operation.</summary>
    public sealed class PrintResult
    {
        public Guid JobId { get; init; } = Guid.NewGuid();
        public PrintJobStatus Status { get; init; } = PrintJobStatus.Created;

        /// <summary>
        /// Distinct document pages sent to the target, or <c>null</c> when that is not known (D-451). Never a guess:
        /// 0 means nothing was sent. The raster routes always know it; a document target (XPS, IPP as-is, raw) reports
        /// what it knows through <see cref="DocumentSubmission.ReportPrinted"/>.
        /// </summary>
        public int? PagesPrinted { get; init; }

        /// <summary>
        /// Sides carrying a document page sent to the target, counting software copies (excludes inserted blanks), or
        /// <c>null</c> when not known (for example a printer that lays the document out itself).
        /// </summary>
        public int? ImpressionsPrinted { get; init; }

        /// <summary>
        /// Physical sheets sent to the target (copies made by the target itself are not counted), or <c>null</c> when not
        /// known.
        /// </summary>
        public int? SheetsPrinted { get; init; }

        public string? Error { get; init; }

        /// <summary>
        /// What the caller should know although the job did what it could: for example "Pages 4, 7 are past the last
        /// page (3) and were not printed." (Audit B P-10). Empty when there is nothing to report. Page numbers only,
        /// never document text, so it is safe for private jobs.
        /// </summary>
        public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

        /// <summary>
        /// The same warnings with a stable <see cref="PrintWarning.Code"/>, a severity and the pages each concerns (1.0.0,
        /// D-514), in the same order as <see cref="Warnings"/>, whose entries are their messages.
        /// </summary>
        public IReadOnlyList<PrintWarning> WarningDetails { get; init; } = Array.Empty<PrintWarning>();

        /// <summary>
        /// Returns this result when the job printed, and throws otherwise, for callers who want a failure as an
        /// exception (Audit B P-05): <see cref="PrintFailedException"/> when <see cref="Status"/> is
        /// <see cref="PrintJobStatus.Failed"/> (or the job never reached the printer), and
        /// <see cref="OperationCanceledException"/> when it is <see cref="PrintJobStatus.Cancelled"/>.
        /// Setting <see cref="PrintJobOptions.ThrowOnFailure"/> instead throws the original exception.
        /// </summary>
        /// <exception cref="PrintFailedException">The job failed; <see cref="PrintFailedException.Result"/> is this result.</exception>
        /// <exception cref="OperationCanceledException">The job was cancelled.</exception>
        public PrintResult EnsureSuccess()
        {
            switch (Status)
            {
                case PrintJobStatus.Printed:
                    return this;
                case PrintJobStatus.Cancelled:
                    throw new OperationCanceledException("The print job " + JobId + " was cancelled.");
                default:
                    throw new PrintFailedException(this);
            }
        }

        /// <summary>A printed result with <paramref name="pagesPrinted"/> pages; impressions and sheets not known.</summary>
        public static PrintResult Printed(Guid jobId, int pagesPrinted)
            => new() { JobId = jobId, Status = PrintJobStatus.Printed, PagesPrinted = pagesPrinted };

        /// <summary>A failed result; the counts are not known.</summary>
        public static PrintResult Failed(Guid jobId, string error)
            => new() { JobId = jobId, Status = PrintJobStatus.Failed, Error = error };

        /// <summary>A cancelled result; the counts are not known.</summary>
        public static PrintResult Cancelled(Guid jobId)
            => new() { JobId = jobId, Status = PrintJobStatus.Cancelled };
    }
}

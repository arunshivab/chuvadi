using System;
using System.Collections.Generic;
using System.Threading;

namespace Chuvadi.Print
{
    /// <summary>
    /// A destination that takes the document itself (PDF) plus its settings and lays it out on its own:
    /// an IPP printer that accepts PDF (IppDocumentTarget in Chuvadi.Print.Ipp), a print agent, an archive.
    /// Used with <see cref="PrintJob.SubmitTo"/>; nothing is rasterised.
    /// </summary>
    public interface IDocumentTarget
    {
        /// <summary>Display name of the destination. Recorded in the audit trail.</summary>
        string Name { get; }

        /// <summary>Delivers the document. Throws on failure; honours cancellation where it can.</summary>
        /// <remarks>A target that knows what it sent reports it with <see cref="DocumentSubmission.ReportPrinted"/> (D-451).</remarks>
        void Submit(DocumentSubmission submission, CancellationToken cancellationToken);
    }

    /// <summary>What <see cref="PrintJob.SubmitTo"/> hands to an <see cref="IDocumentTarget"/>.</summary>
    public sealed class DocumentSubmission
    {
        internal DocumentSubmission(Guid jobId, string? documentTitle, string? userName, string? tenantId,
                                    PrintSettings settings, ReadOnlyMemory<byte> document, string contentType, int? pageCount,
                                    bool includeAnnotations = true, bool includeFormFields = true)
        {
            IncludeAnnotations = includeAnnotations;
            IncludeFormFields = includeFormFields;
            JobId = jobId;
            DocumentTitle = documentTitle;
            UserName = userName;
            TenantId = tenantId;
            Settings = settings;
            Document = document;
            ContentType = contentType;
            PageCount = pageCount;
        }

        public Guid JobId { get; }
        public string? DocumentTitle { get; }
        public string? UserName { get; }
        public string? TenantId { get; }

        /// <summary>A snapshot of the job's settings. Targets must not modify it.</summary>
        public PrintSettings Settings { get; }

        /// <summary>The document bytes.</summary>
        public ReadOnlyMemory<byte> Document { get; }

        /// <summary>
        /// The media type of <see cref="Document"/>: the job's <see cref="PrintJob.MediaType"/> (1.0.0, G1), so
        /// <c>application/pdf</c> unless the job was made with <see cref="PrintJob.FromDocument(byte[], string)"/>.
        /// </summary>
        public string ContentType { get; }

        /// <summary>
        /// Whether the job prints annotations (comments, stamps and the like), from <see cref="PrintJob.WithAnnotations"/>
        /// (1.0.0, N1). A target that cannot leave them out must refuse a job where this is false: see
        /// <see cref="RequireAllContent"/>.
        /// </summary>
        public bool IncludeAnnotations { get; }

        /// <summary>Whether the job prints form-field appearances, from <see cref="PrintJob.WithFormFields"/> (1.0.0, N1).</summary>
        public bool IncludeFormFields { get; }

        /// <summary>The options a vector page source opens this document with: its media type and the two switches.</summary>
        public VectorOpenOptions VectorOpenOptions => new()
        {
            MediaType = ContentType,
            IncludeAnnotations = IncludeAnnotations,
            IncludeFormFields = IncludeFormFields
        };

        /// <summary>
        /// For a target that sends the document as it is and so cannot leave annotations or form fields out: throws
        /// <see cref="NotSupportedException"/> when the job turned either off (N1), rather than printing what the job
        /// asked to leave out.
        /// </summary>
        /// <param name="targetName">The target, for the message.</param>
        public void RequireAllContent(string targetName)
        {
            if (IncludeAnnotations && IncludeFormFields) return;
            throw new NotSupportedException(targetName + " sends the document as it is, so it cannot leave out "
                + (IncludeAnnotations ? "form fields" : IncludeFormFields ? "annotations" : "annotations and form fields")
                + "; print the job through a raster or vector route instead.");
        }

        /// <summary>Page count when a rasteriser was configured to count pages; otherwise null.</summary>
        public int? PageCount { get; }

        /// <summary>
        /// Called by the target, once it has delivered the document (or as far as it got), with what it sent: the distinct
        /// document pages, the sides carrying a page (software copies included, blanks not), and the physical sheets
        /// (copies the printer makes itself not counted), each <c>null</c> when the target does not know it. They become
        /// <see cref="PrintResult.PagesPrinted"/>, <see cref="PrintResult.ImpressionsPrinted"/>,
        /// <see cref="PrintResult.SheetsPrinted"/> and the audit event's page count (D-451). A target that never calls it
        /// leaves the pages to the job: the selected pages when the job counted them (a rasteriser is set), otherwise
        /// unknown. The last call wins.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">A count is negative.</exception>
        public void ReportPrinted(int? pages, int? impressions, int? sheets)
        {
            if (pages < 0) throw new ArgumentOutOfRangeException(nameof(pages));
            if (impressions < 0) throw new ArgumentOutOfRangeException(nameof(impressions));
            if (sheets < 0) throw new ArgumentOutOfRangeException(nameof(sheets));
            Reported = true;
            ReportedPages = pages;
            ReportedImpressions = impressions;
            ReportedSheets = sheets;
        }

        private readonly List<PrintWarning> _warnings = new();

        /// <summary>
        /// Tells the job something it should report (1.0.0, D-514): for example pages cut off by the printable area, or
        /// two-sided printing done one-sided. The job puts these, after its own, in <see cref="PrintResult.WarningDetails"/>,
        /// <see cref="PrintResult.Warnings"/> and the audit event, in the order reported.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="warning"/> is null.</exception>
        public void ReportWarning(PrintWarning warning)
        {
            if (warning is null) throw new ArgumentNullException(nameof(warning));
            lock (_warnings) _warnings.Add(warning);
        }

        /// <summary>The warnings the target reported, in order.</summary>
        public IReadOnlyList<PrintWarning> ReportedWarnings
        {
            get { lock (_warnings) return _warnings.ToArray(); }
        }

        /// <summary>True once the target has called <see cref="ReportPrinted"/>.</summary>
        public bool Reported { get; private set; }

        /// <summary>The pages the target reported, or null (not known, or not reported).</summary>
        public int? ReportedPages { get; private set; }

        /// <summary>The impressions the target reported, or null.</summary>
        public int? ReportedImpressions { get; private set; }

        /// <summary>The sheets the target reported, or null.</summary>
        public int? ReportedSheets { get; private set; }

        /// <summary>
        /// The number of pages <see cref="Settings"/> selects from a <see cref="PageCount"/>-page document, or null when
        /// the page count is not known: what a target that honours the page selection sends.
        /// </summary>
        public int? SelectedPageCount => PageCount is int n ? Settings.Pages.Resolve(n).Count : null;
    }
}

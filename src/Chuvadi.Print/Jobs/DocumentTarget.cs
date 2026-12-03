using System;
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
                                    PrintSettings settings, ReadOnlyMemory<byte> document, string contentType, int? pageCount)
        {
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

        /// <summary>MIME type of <see cref="Document"/>. Default "application/pdf".</summary>
        public string ContentType { get; }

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

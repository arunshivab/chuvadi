using System;
using System.Collections.Generic;
using System.Threading;

namespace Chuvadi.Print
{
    /// <summary>
    /// Turns document bytes (PDF, or any media type the rasteriser accepts through <see cref="CanOpen"/>) into page rasters. Chuvadi.Print never rasterises by itself;
    /// an implementation is supplied by an adapter package (Chuvadi.Print.Pdf.Raster) or by the host.
    /// </summary>
    public interface IPageRasterizer
    {
        /// <summary>
        /// Opens a document for rendering. The returned document may keep a reference to
        /// <paramref name="document"/> until it is disposed.
        /// </summary>
        IRasterDocument Open(ReadOnlyMemory<byte> document);

        /// <summary>
        /// True when this rasteriser can open documents of <paramref name="mediaType"/> (1.0.0, G1). The default is true
        /// only for <c>application/pdf</c>; a rasteriser for other formats overrides it. A job whose rasteriser cannot open
        /// its document fails before anything is printed, and routes pass such a job on.
        /// </summary>
        bool CanOpen(string mediaType) => MediaTypes.IsPdf(mediaType);

        /// <summary>
        /// Opens a document of <paramref name="mediaType"/> for rendering (1.0.0, D-508): what a job calls, so a rasteriser
        /// that opens several formats knows which one it was given. The default calls <see cref="Open(ReadOnlyMemory{byte})"/>
        /// when <see cref="CanOpen"/> accepts the media type; a rasteriser for several formats overrides it. The job's
        /// annotation and form-field switches reach the rasteriser per page, on <see cref="RasterRequest"/>.
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="mediaType"/> is not of the form type/subtype.</exception>
        /// <exception cref="NotSupportedException"><see cref="CanOpen"/> does not accept <paramref name="mediaType"/>.</exception>
        IRasterDocument Open(ReadOnlyMemory<byte> document, string mediaType)
        {
            MediaTypes.Require(mediaType, nameof(mediaType));
            if (!CanOpen(mediaType)) throw new NotSupportedException("This rasteriser cannot open " + mediaType + " documents.");
            return Open(document);
        }
    }

    /// <summary>An opened document that renders one page at a time.</summary>
    public interface IRasterDocument : IDisposable
    {
        /// <summary>Number of pages in the document.</summary>
        int PageCount { get; }

        /// <summary>Natural size of a page (1-based), with any intrinsic page rotation applied.</summary>
        PageDimensions GetPageSize(int pageNumber);

        /// <summary>
        /// Renders one page (1-based). The caller owns the returned page and disposes it.
        /// Implementations should render into <see cref="RasterPage.Rent"/> buffers so memory stays bounded.
        /// </summary>
        RasterPage Render(int pageNumber, RasterRequest request, CancellationToken cancellationToken);

        /// <summary>
        /// What the document drew differently, or left out, on a page it has rendered (1.0.0, D-514): for example an image
        /// it could not decode (<see cref="PrintWarningCode.ContentLeftOut"/>). The job asks after rendering each page and
        /// puts the notes, folded by page, in <see cref="PrintResult.WarningDetails"/> and the audit. The default reports
        /// nothing. A note's <see cref="PrintWarning.Pages"/> is ignored; its message should not repeat the page number.
        /// </summary>
        IReadOnlyList<PrintWarning> GetPageWarnings(int pageNumber) => Array.Empty<PrintWarning>();
    }
}

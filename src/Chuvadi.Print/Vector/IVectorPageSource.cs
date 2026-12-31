using System;
using System.Collections.Generic;
using System.Threading;

namespace Chuvadi.Print
{
    /// <summary>
    /// Turns a document into <see cref="VectorPage"/>s, for routes that print vectors (the Windows queue through XPS;
    /// PostScript and PCL XL later). The vector counterpart of <see cref="IPageRasterizer"/>: supplied by a PDF package
    /// (the display-list converter in Chuvadi.Print.Pdf.Vector), or by an application that draws its own pages.
    /// </summary>
    public interface IVectorPageSource
    {
        /// <summary>
        /// Opens a document. The returned document may keep a reference to <paramref name="document"/> until it is disposed.
        /// </summary>
        IVectorDocument Open(ReadOnlyMemory<byte> document);

        /// <summary>
        /// True when this source can open documents of <paramref name="mediaType"/> (1.0.0, G1). The default is true only
        /// for <c>application/pdf</c>; a source for other formats overrides it.
        /// </summary>
        bool CanOpen(string mediaType) => MediaTypes.IsPdf(mediaType);

        /// <summary>
        /// True when this source honours <see cref="VectorOpenOptions.IncludeAnnotations"/> and
        /// <see cref="VectorOpenOptions.IncludeFormFields"/> (1.0.0, N1). The default is false: such a source is never
        /// given a job that leaves content out, so it never prints what a job asked to leave out.
        /// </summary>
        bool SupportsContentOptions => false;

        /// <summary>
        /// Opens a document with a job's options (1.0.0, N1). The default opens it with <see cref="Open(ReadOnlyMemory{byte})"/>
        /// when the options leave nothing out, and throws <see cref="NotSupportedException"/> when they do; a source that
        /// sets <see cref="SupportsContentOptions"/> overrides it.
        /// </summary>
        IVectorDocument Open(ReadOnlyMemory<byte> document, VectorOpenOptions options)
        {
            if (options is null) throw new ArgumentNullException(nameof(options));
            if (options.LeavesContentOut)
                throw new NotSupportedException("This vector page source cannot leave out annotations or form fields.");
            return Open(document);
        }
    }

    /// <summary>An opened document that gives one vector page at a time.</summary>
    public interface IVectorDocument : IDisposable
    {
        /// <summary>Number of pages in the document.</summary>
        int PageCount { get; }

        /// <summary>Natural size of a page (1-based), with any intrinsic page rotation applied: the size of the page <see cref="GetPage"/> returns.</summary>
        PageDimensions GetPageSize(int pageNumber);

        /// <summary>
        /// The content of one page (1-based), in points with the origin at the top-left corner. The caller may keep the
        /// page; implementations should not change it afterwards.
        /// </summary>
        VectorPage GetPage(int pageNumber, CancellationToken cancellationToken);

        /// <summary>
        /// What the document drew differently, or left out, on a page it has converted (1.0.0, D-514): for example
        /// "CMYK colours converted to sRGB" (<see cref="PrintWarningCode.ContentApproximated"/>) or an image left out
        /// (<see cref="PrintWarningCode.ContentLeftOut"/>). The Windows queue route asks after converting each page and puts
        /// the notes, folded by page, in <see cref="PrintResult.WarningDetails"/> and the audit. The default reports
        /// nothing. A note's <see cref="PrintWarning.Pages"/> is ignored; its message should not repeat the page number.
        /// </summary>
        IReadOnlyList<PrintWarning> GetPageWarnings(int pageNumber) => Array.Empty<PrintWarning>();
    }
}

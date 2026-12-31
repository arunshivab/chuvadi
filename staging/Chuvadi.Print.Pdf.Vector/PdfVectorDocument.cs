using System;
using System.Collections.Generic;
using System.Threading;
using Chuvadi.Pdf.Documents;
using Chuvadi.Pdf.Rendering.DisplayList;

namespace Chuvadi.Print.Pdf.Vector
{
    /// <summary>
    /// What happened to one page: what was approximated, or why it could not be done in vectors (V-20). Never holds
    /// document text, so it is safe to log for private jobs.
    /// </summary>
    public sealed class PdfVectorPageReport
    {
        internal PdfVectorPageReport(int pageNumber, IReadOnlyList<string> approximations, string? notVectorReason)
        {
            PageNumber = pageNumber;
            Approximations = approximations;
            NotVectorReason = notVectorReason;
        }

        /// <summary>The page number (1-based).</summary>
        public int PageNumber { get; }

        /// <summary>
        /// What the vector page shows differently from the PDF, once each, in the order first met; for example
        /// "CMYK colours converted to sRGB" or "glyphs drawn as outlines". Empty when the page is exact.
        /// </summary>
        public IReadOnlyList<string> Approximations { get; }

        /// <summary>Why the page could not be done in vectors (the job goes to raster), or null when it was converted.</summary>
        public string? NotVectorReason { get; }

        /// <summary>True when the page was converted.</summary>
        public bool IsVector => NotVectorReason is null;
    }

    /// <summary>
    /// A PDF opened by <see cref="PdfVectorPageSource"/>: gives one <see cref="VectorPage"/> at a time. Fonts and images
    /// used on several pages are made once and shared. Not thread-safe: convert on one thread at a time.
    /// </summary>
    public sealed class PdfVectorDocument : IVectorDocument
    {
        private readonly PdfSource _source;
        private readonly ConversionSettings _settings;
        private readonly SharedResources _shared = new SharedResources();
        private readonly Dictionary<int, PdfVectorPageReport> _reports = new Dictionary<int, PdfVectorPageReport>();
        private bool _disposed;

        internal PdfVectorDocument(PdfSource source, ConversionSettings settings)
        {
            _source = source;
            _settings = settings;
        }

        /// <inheritdoc />
        public int PageCount
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _source.PageCount;
            }
        }

        /// <inheritdoc />
        /// <exception cref="ArgumentOutOfRangeException">The page number is outside 1..<see cref="PageCount"/>.</exception>
        public PageDimensions GetPageSize(int pageNumber)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return PageGeometry.Upright(PageGeometry.PageOf(_source.Original, pageNumber), _settings.PageBox);
        }

        /// <inheritdoc />
        /// <exception cref="ArgumentOutOfRangeException">The page number is outside 1..<see cref="PageCount"/>.</exception>
        /// <exception cref="NotSupportedException">The page cannot be expressed exactly in vectors ("page N: why."); print it on the raster route.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public VectorPage GetPage(int pageNumber, CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            PdfDocument original = _source.Original;
            PageGeometry.PageOf(original, pageNumber);

            PdfDocument doc = _source.For(_settings.IncludeAnnotations, _settings.IncludeFormFields);
            PdfPage page = PageGeometry.PageOf(doc, pageNumber);
            OptionalContentVisibility visibility = _settings.IgnoreOptionalContent
                ? OptionalContentVisibility.AllVisible
                : page.OptionalContent.WithOverrides(_settings.LayerVisibility);
            PageDisplayList list = DisplayListBuilder.Build(doc, pageNumber - 1, visibility, AnnotationMode.None, flattenTransforms: false);
            cancellationToken.ThrowIfCancellationRequested();

            var converter = new PageConverter(_settings, _shared, pageNumber, cancellationToken);
            VectorPage result;
            try
            {
                result = converter.Convert(list, page);
            }
            catch (NotVectorException ex)
            {
                Report(new PdfVectorPageReport(pageNumber, converter.Approximations, ex.Message));
                throw new NotSupportedException("page " + pageNumber + ": " + ex.Message + ".");
            }

            Report(new PdfVectorPageReport(pageNumber, converter.Approximations, null));
            return result;
        }

        /// <summary>
        /// The page's approximations as print warnings (D-514), so the queue route puts them in the job's result and
        /// audit: images and characters left out are <see cref="PrintWarningCode.ContentLeftOut"/>, every other note
        /// <see cref="PrintWarningCode.ContentApproximated"/>. Empty before the page is converted.
        /// </summary>
        public IReadOnlyList<PrintWarning> GetPageWarnings(int pageNumber)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_reports.TryGetValue(pageNumber, out PdfVectorPageReport? report) || report.Approximations.Count == 0)
                return Array.Empty<PrintWarning>();
            var warnings = new PrintWarning[report.Approximations.Count];
            for (int i = 0; i < warnings.Length; i++)
            {
                string note = report.Approximations[i];
                bool leftOut = note is PageConverter.ImageLeftOutNote or PageConverter.GlyphLeftOutNote;
                warnings[i] = new PrintWarning(leftOut ? PrintWarningCode.ContentLeftOut : PrintWarningCode.ContentApproximated, note);
            }
            return warnings;
        }

        /// <summary>The report of the last conversion of a page, or null when the page has not been converted yet.</summary>
        public PdfVectorPageReport? GetReport(int pageNumber)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _reports.TryGetValue(pageNumber, out PdfVectorPageReport? report) ? report : null;
        }

        private void Report(PdfVectorPageReport report)
        {
            _reports[report.PageNumber] = report;
            _settings.PageReported?.Invoke(report);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _source.Dispose();
        }
    }

    /// <summary>A page cannot be done in vectors; the message is the reason (no page number, no full stop).</summary>
    internal sealed class NotVectorException : Exception
    {
        public NotVectorException(string reason) : base(reason)
        {
        }
    }
}

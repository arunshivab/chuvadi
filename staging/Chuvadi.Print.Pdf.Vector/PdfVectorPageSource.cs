using System;
using System.Collections.Generic;

namespace Chuvadi.Print.Pdf.Vector
{
    /// <summary>Which of a PDF page's boxes is printed (ISO 32000-1 §14.11.2). The same names and values as Chuvadi.Print.Pdf.Raster's.</summary>
    public enum PdfPageBox
    {
        /// <summary>The visible region of the page, as viewers show it and as ISO 32000 says to print it. The default.</summary>
        CropBox = 0,

        /// <summary>The whole physical medium the page was laid out on, including anything outside the crop box.</summary>
        MediaBox = 1,

        /// <summary>The bleed box (production printing). Defaults to the crop box when the page has none.</summary>
        BleedBox = 2,

        /// <summary>The trim box (the finished page). Defaults to the crop box when the page has none.</summary>
        TrimBox = 3,

        /// <summary>The art box (the meaningful content). Defaults to the crop box when the page has none.</summary>
        ArtBox = 4
    }

    /// <summary>
    /// The <see cref="IVectorPageSource"/> for PDF documents, backed by the Chuvadi PDF display list
    /// (Chuvadi.Pdf.Rendering.DisplayList). Give it to <c>WindowsXpsPrinterTarget</c> so the Windows queue route prints
    /// PDFs as vectors and text through XPS.
    /// </summary>
    /// <remarks>
    /// <para>Each page becomes one <see cref="VectorPage"/> in points, origin top left: the page's own <c>/Rotate</c> is
    /// applied, and the printed area is <see cref="PageBox"/> (the crop box by default) clipped to the media box, exactly
    /// as Chuvadi.Print.Pdf.Raster prints it, so both routes give the same page size.</para>
    /// <para>What is converted: paths (fills, strokes, dashes, caps, joins), clips, colour (Gray, RGB and CMYK to sRGB),
    /// text (complete embedded TrueType fonts as glyph runs, so the text stays selectable; every other font as glyph
    /// outlines, fonts that are not embedded with the same stand-in the raster route draws them with), Type 3 glyphs,
    /// images (the raster route's own decoder; plain JPEGs pass through unchanged), axial and radial shadings, tiling
    /// patterns, transparency groups, soft masks and constant opacity. Annotations and form fields are flattened into
    /// the page as Chuvadi.Print.Pdf.Raster does.</para>
    /// <para>A page that cannot be expressed exactly (stroked text, function-based and mesh shadings, a character the
    /// stand-in font has no outline for, too many elements, and so on) makes <see cref="IVectorDocument.GetPage"/>
    /// throw <see cref="NotSupportedException"/> with the reason ("page N: why."). The print router then takes the next
    /// route, normally the raster route. Content the XPS writer itself refuses (blend modes other than Normal,
    /// knockout groups, luminosity soft masks) is kept, and the writer's check gives the reason.</para>
    /// <para>What was approximated on each page is listed in its <see cref="PdfVectorPageReport"/>. Reports never hold
    /// document text.</para>
    /// <para>The settings are read when <see cref="Open(ReadOnlyMemory{byte})"/> is called; later changes do not affect documents already
    /// open. An opened document converts on one thread at a time.</para>
    /// </remarks>
    public sealed class PdfVectorPageSource : IVectorPageSource
    {
        /// <summary>The default <see cref="HairlineWidth"/>: 0.12 pt, one dot at 600 dpi.</summary>
        public const double DefaultHairlineWidth = 0.12;

        /// <summary>The default <see cref="MaxElements"/>: 1,000,000.</summary>
        public const int DefaultMaxElements = 1_000_000;

        /// <summary>The default <see cref="MaxNestingDepth"/>: 256.</summary>
        public const int DefaultMaxNestingDepth = 256;

        /// <summary>The largest <see cref="MaxNestingDepth"/> allowed: 1,024.</summary>
        public const int MaxNestingDepthLimit = 1024;

        /// <summary>Password for encrypted documents (user or owner password). Default none.</summary>
        public string? Password { get; set; }

        /// <summary>Draw every layer whatever its state. Default false (the document's default layer visibility).</summary>
        public bool IgnoreOptionalContent { get; set; }

        /// <summary>Per-layer visibility overrides (layer name to visible). Default none.</summary>
        public IReadOnlyDictionary<string, bool>? LayerVisibility { get; set; }

        /// <summary>
        /// Which page box is printed, clipped to the media box. Default <see cref="PdfPageBox.CropBox"/>: the page as a
        /// viewer shows it.
        /// </summary>
        public PdfPageBox PageBox { get; set; } = PdfPageBox.CropBox;

        /// <summary>Print annotations (comments, stamps, highlights) by flattening them into the page. Default true.</summary>
        public bool IncludeAnnotations { get; set; } = true;

        /// <summary>Print form-field appearances by flattening them into the page. Default true.</summary>
        public bool IncludeFormFields { get; set; } = true;

        /// <summary>
        /// The width, in points on the page, that lines of zero width (PDF <c>0 w</c>, "the thinnest line the device can
        /// draw") are drawn at. XPS has no device-thinnest line, and this source does not know the printer's resolution.
        /// Default <see cref="DefaultHairlineWidth"/> (0.12 pt). Listed in the page report when used.
        /// </summary>
        public double HairlineWidth { get; set; } = DefaultHairlineWidth;

        /// <summary>
        /// The most elements one page may become. A page with more is refused (the job goes to raster), so a huge page
        /// cannot exhaust memory. Default <see cref="DefaultMaxElements"/>.
        /// </summary>
        public int MaxElements { get; set; } = DefaultMaxElements;

        /// <summary>
        /// The deepest nesting of groups (clips, transparency groups, soft masks, patterns, Type 3 glyphs) one page may
        /// have. A page nested deeper is refused (the job goes to raster), so a hostile PDF cannot overflow the XPS
        /// writer's stack. Default <see cref="DefaultMaxNestingDepth"/>; 1 to <see cref="MaxNestingDepthLimit"/>.
        /// </summary>
        public int MaxNestingDepth { get; set; } = DefaultMaxNestingDepth;

        /// <summary>
        /// Called after each page is converted, or refused, with its report. Lets an application that prints through a
        /// router see what was approximated. Called on the converting thread; keep it short.
        /// </summary>
        public Action<PdfVectorPageReport>? PageReported { get; set; }

        /// <summary>Opens a PDF. Throws when the PDF cannot be read (or the password is wrong), with Chuvadi.Pdf's error.</summary>
        /// <exception cref="ArgumentException">The document is empty.</exception>
        /// <exception cref="InvalidOperationException">A setting is out of range.</exception>
        public PdfVectorDocument Open(ReadOnlyMemory<byte> document) => Open(document, includeAnnotations: true, includeFormFields: true);

        /// <summary>
        /// Opens a PDF with a print job's options (0.2.0, Chuvadi.Print N1): annotations and form fields are drawn only when
        /// both this source's <see cref="IncludeAnnotations"/> / <see cref="IncludeFormFields"/> and the job allow them, so
        /// the source's properties act as site defaults and a job can only leave more out.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
        /// <exception cref="NotSupportedException">The options' media type is not <c>application/pdf</c>.</exception>
        public PdfVectorDocument Open(ReadOnlyMemory<byte> document, VectorOpenOptions options)
        {
            if (options is null) throw new ArgumentNullException(nameof(options));
            if (!MediaTypes.IsPdf(options.MediaType))
                throw new NotSupportedException("PdfVectorPageSource opens PDFs only, not " + options.MediaType + ".");
            return Open(document, options.IncludeAnnotations, options.IncludeFormFields);
        }

        private PdfVectorDocument Open(ReadOnlyMemory<byte> document, bool includeAnnotations, bool includeFormFields)
        {
            if (!Enum.IsDefined(PageBox)) throw new InvalidOperationException("PageBox is not a PdfPageBox value.");
            if (!(HairlineWidth > 0) || double.IsInfinity(HairlineWidth))
                throw new InvalidOperationException("HairlineWidth must be a positive number of points.");
            if (MaxElements < 1) throw new InvalidOperationException("MaxElements must be at least 1.");
            if (MaxNestingDepth < 1 || MaxNestingDepth > MaxNestingDepthLimit)
                throw new InvalidOperationException("MaxNestingDepth must be 1.." + MaxNestingDepthLimit + ".");

            var settings = new ConversionSettings(
                PageBox, IgnoreOptionalContent, LayerVisibility, IncludeAnnotations && includeAnnotations,
                IncludeFormFields && includeFormFields,
                HairlineWidth, MaxElements, MaxNestingDepth, PageReported);
            return new PdfVectorDocument(new PdfSource(document, Password), settings);
        }

        IVectorDocument IVectorPageSource.Open(ReadOnlyMemory<byte> document) => Open(document);

        /// <summary>True: this source honours a job's annotation and form-field switches (0.2.0).</summary>
        public bool SupportsContentOptions => true;

        IVectorDocument IVectorPageSource.Open(ReadOnlyMemory<byte> document, VectorOpenOptions options) => Open(document, options);
    }

    /// <summary>The settings a document was opened with (a snapshot of the source's properties).</summary>
    internal sealed record ConversionSettings(
        PdfPageBox PageBox,
        bool IgnoreOptionalContent,
        IReadOnlyDictionary<string, bool>? LayerVisibility,
        bool IncludeAnnotations,
        bool IncludeFormFields,
        double HairlineWidth,
        int MaxElements,
        int MaxNestingDepth,
        Action<PdfVectorPageReport>? PageReported);
}

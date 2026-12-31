using System;
using System.Collections.Generic;
using System.Threading;

namespace Chuvadi.Print.Windows
{
    /// <summary>
    /// Lays out a vector document on sheets for the XPS route, with the same plan and placement as the raster routes:
    /// <see cref="PrintPlan"/> selects the pages, expands software copies and pairs duplex sides (inserting blank backs),
    /// and <see cref="PageLayout"/> places each page. Pure: runs on any OS.
    /// </summary>
    internal static class XpsSheetBuilder
    {
        /// <param name="document">The pages.</param>
        /// <param name="settings">What to print.</param>
        /// <param name="capabilities">The queue's capabilities (hard margins).</param>
        /// <param name="marginReference">How requested margins combine with the hard margins.</param>
        /// <param name="targetMakesCopies">True when the copies go in the PrintTicket; false to repeat the sheets.</param>
        /// <param name="skipBlankSides">True when duplex was asked for but the queue prints one side: blank backs are left out.</param>
        /// <param name="cancellationToken">Checked before each page.</param>
        /// <param name="warnings">When given, receives each page's placement (cut-off pages) and the source's notes (D-514).</param>
        /// <returns>One sheet-sized page per side to print, in order.</returns>
        public static IReadOnlyList<VectorPage> Build(IVectorDocument document, PrintSettings settings, PrintTargetCapabilities capabilities,
                                                      MarginReference marginReference, bool targetMakesCopies, bool skipBlankSides,
                                                      CancellationToken cancellationToken, PrintWarningCollector? warnings = null)
            => BuildCounted(document, settings, capabilities, marginReference, targetMakesCopies, skipBlankSides, cancellationToken, warnings).Sheets;

        /// <summary>
        /// <see cref="Build"/>, with what the job sends counted the way the raster routes count it (D-451): distinct
        /// pages, sides carrying a page (software copies included, blanks not) and physical sheets (copies the queue makes
        /// not counted; on a queue that prints one side, every side is a sheet).
        /// </summary>
        public static XpsSheetSet BuildCounted(IVectorDocument document, PrintSettings settings, PrintTargetCapabilities capabilities,
                                               MarginReference marginReference, bool targetMakesCopies, bool skipBlankSides,
                                               CancellationToken cancellationToken, PrintWarningCollector? warnings = null)
        {
            if (document is null) throw new ArgumentNullException(nameof(document));
            if (settings is null) throw new ArgumentNullException(nameof(settings));
            if (capabilities is null) throw new ArgumentNullException(nameof(capabilities));

            // Pages the selection names past the end are reported, as on the raster route (1.0.0, D-525).
            warnings?.AddMissingPages(settings.Pages, document.PageCount);
            PrintPlan plan = PrintPlan.Create(document.PageCount, settings, targetMakesCopies);
            PageDimensions sheetSize = PageLayout.SheetFor(settings.Paper, settings.Orientation);
            var placed = new Dictionary<int, VectorPage>();
            VectorPage? blank = null;
            var sheets = new List<VectorPage>(plan.Impressions.Count);
            foreach (PlannedImpression impression in plan.Impressions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (impression.IsBlank)
                {
                    if (skipBlankSides) continue;
                    sheets.Add(blank ??= new VectorPage(sheetSize.WidthPoints, sheetSize.HeightPoints));
                    continue;
                }
                if (!placed.TryGetValue(impression.SourcePageNumber, out VectorPage? sheet))
                {
                    VectorPage page = document.GetPage(impression.SourcePageNumber, cancellationToken)
                        ?? throw new InvalidOperationException("The vector source returned no page " + impression.SourcePageNumber + ".");
                    PagePlacement placement = PageLayout.Compute(new PageDimensions(page.Width, page.Height), settings, capabilities, marginReference);
                    sheet = VectorLayout.Place(page, placement);
                    if (warnings is not null)
                    {
                        warnings.AddPlacement(impression.SourcePageNumber, placement);
                        foreach (PrintWarning note in document.GetPageWarnings(impression.SourcePageNumber) ?? Array.Empty<PrintWarning>())
                            if (note is not null) warnings.AddPageNote(impression.SourcePageNumber, note);
                        // Text the XPS leaves out is reported, never dropped without a word (1.0.0, D-697).
                        if (TextLeftOutNote(page) is PrintWarning left) warnings.AddPageNote(impression.SourcePageNumber, left);
                    }
                    placed.Add(impression.SourcePageNumber, sheet);
                }
                sheets.Add(sheet);
            }
            if (sheets.Count == 0) throw new InvalidOperationException("The job has no pages to print.");
            // Sides paired two to a sheet only when the queue prints both sides; otherwise each side is its own sheet.
            int physicalSheets = skipBlankSides || !plan.IsDuplex ? sheets.Count : plan.SheetCount;
            return new XpsSheetSet(sheets, plan.SelectedPages.Count, plan.PageImpressionCount, physicalSheets);
        }

        /// <summary>
        /// The page's note when the XPS leaves out some of its glyph runs' text (1.0.0, D-697): "the searchable text of glyph
        /// runs 3, 7 is left out of the XPS …", naming the runs, never their text. Null when nothing is left out.
        /// </summary>
        internal static PrintWarning? TextLeftOutNote(VectorPage page)
        {
            List<(int Run, string Why)> runs = XpsWriter.TextLeftOutRuns(page);
            if (runs.Count == 0) return null;
            var names = new System.Text.StringBuilder();
            foreach ((int run, _) in runs)
            {
                if (names.Length > 0) names.Append(", ");
                names.Append(run.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            return new PrintWarning(PrintWarningCode.ContentApproximated,
                "the searchable text of glyph run" + (runs.Count == 1 ? " " : "s ") + names
                + " is left out of the XPS (a character XPS can't carry, or a glyph without text; XpsWriter.TextLeftOut says which), "
                + "so it can't be found or copied; the glyphs print");
        }
    }

    /// <summary>The sides of an XPS job and what they amount to.</summary>
    internal sealed class XpsSheetSet
    {
        public XpsSheetSet(IReadOnlyList<VectorPage> sheets, int pages, int impressions, int physicalSheets)
        {
            Sheets = sheets;
            Pages = pages;
            Impressions = impressions;
            PhysicalSheets = physicalSheets;
        }

        /// <summary>One sheet-sized page per side, in order.</summary>
        public IReadOnlyList<VectorPage> Sheets { get; }

        /// <summary>Distinct document pages.</summary>
        public int Pages { get; }

        /// <summary>Sides carrying a document page, software copies included.</summary>
        public int Impressions { get; }

        /// <summary>Physical sheets the job emits (copies the queue makes not counted).</summary>
        public int PhysicalSheets { get; }
    }

    /// <summary>A vector document over pages already in memory.</summary>
    internal sealed class VectorPageList : IVectorDocument
    {
        private readonly IReadOnlyList<VectorPage> _pages;

        public VectorPageList(IReadOnlyList<VectorPage> pages)
        {
            _pages = pages ?? throw new ArgumentNullException(nameof(pages));
            for (int i = 0; i < pages.Count; i++)
                if (pages[i] is null) throw new ArgumentException("Page " + (i + 1) + " is null.", nameof(pages));
        }

        public int PageCount => _pages.Count;

        public PageDimensions GetPageSize(int pageNumber)
        {
            VectorPage page = Page(pageNumber);
            return new PageDimensions(page.Width, page.Height);
        }

        public VectorPage GetPage(int pageNumber, CancellationToken cancellationToken) => Page(pageNumber);

        private VectorPage Page(int pageNumber)
            => pageNumber >= 1 && pageNumber <= _pages.Count ? _pages[pageNumber - 1] : throw new ArgumentOutOfRangeException(nameof(pageNumber));

        public void Dispose() { }
    }
}

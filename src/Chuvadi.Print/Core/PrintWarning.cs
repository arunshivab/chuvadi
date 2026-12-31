using System;
using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Print
{
    /// <summary>
    /// What a <see cref="PrintWarning"/> is about (1.0.0, D-514). Names are never renamed and values are only added at the
    /// end, so code can switch on them.
    /// </summary>
    public enum PrintWarningCode
    {
        /// <summary>Selected pages are past the document's last page and were not printed.</summary>
        PagesMissing,

        /// <summary>Part of a page falls outside the printable area (the margins or the printer's hard margins) and is cut off.</summary>
        PageClipped,

        /// <summary>Two-sided printing was asked of a target that prints one side only: the job was printed one-sided.</summary>
        DuplexNotSupported,

        /// <summary>Colour was asked of a target that prints grey only: the job was printed in grey.</summary>
        ColorNotSupported,

        /// <summary>
        /// The page source drew something differently from the document (a colour conversion, a stand-in font, …), or the
        /// target printed it with something approximated (searchable text an XPS can't carry left out while the glyphs print,
        /// 1.0.0, D-697).
        /// </summary>
        ContentApproximated,

        /// <summary>The page source left something out of a page (an image it cannot decode, …).</summary>
        ContentLeftOut,

        /// <summary>
        /// A setting the printer cannot take as asked, so the nearest one was used (1.0.0, D-516): for example a scaling mode, a
        /// collation choice or a paper size an IPP printer doesn't list.
        /// </summary>
        SettingApproximated,

        /// <summary>
        /// <see cref="PrintRouter"/> sent the job to a later route because earlier ones couldn't print it (1.0.0, D-719):
        /// for example the Raster route after the Windows queue's XPS check refused a page. The message names the route
        /// used and each route passed over with its reason; for a private job, the route names only. The same text, with
        /// the reasons, is in <see cref="PrintAuditEvent.Route"/> and <see cref="PrintRouteResult.Decision"/>. The message
        /// begins "Sent to the … route", which stays true when that route then fails (D-749).
        /// <para>It isn't rare (D-749): with <c>IppRoutes.CreateRouter</c> the PDF route is passed over whenever the printer
        /// lists PWG Raster but not application/pdf (as many IPP Everywhere and AirPrint printers do), the fonts aren't
        /// known to be embedded, or the document isn't a PDF, so on such a printer every job carries it. It is true each
        /// time, information only (it never fails a job, strict or not), and filterable by its code. A printer that lists
        /// only URF gets no warning but a failed job: Print has no URF route, so both IPP routes are passed over and the
        /// job fails naming both reasons (D-778).</para>
        /// <para>Edge cases, which Print's own routes never hit (D-749): a route that runs a router of its own reports the
        /// inner fallback, not the outer one; and a route whose own result already holds a <c>RouteFallback</c> warning
        /// keeps it, and the router doesn't add another.</para>
        /// </summary>
        RouteFallback
    }

    /// <summary>How much a <see cref="PrintWarning"/> matters for what is on paper.</summary>
    public enum PrintWarningSeverity
    {
        /// <summary>Something asked for, or something in the document, is missing from the output.</summary>
        ContentLoss,

        /// <summary>Everything is there, but printed differently from what was asked or what the document says.</summary>
        Approximation
    }

    /// <summary>
    /// One thing the caller should know about a job that otherwise did what it could (1.0.0, D-514): a stable
    /// <see cref="Code"/>, a sentence, and the document pages it concerns. <see cref="PrintResult.WarningDetails"/> and
    /// <see cref="PrintAuditEvent.WarningDetails"/> hold them; <see cref="PrintResult.Warnings"/> holds their
    /// <see cref="Message"/>s in the same order. Messages carry page numbers and settings only, never document text, so they
    /// are safe for private jobs.
    /// </summary>
    public sealed class PrintWarning
    {
        /// <param name="code">What the warning is about.</param>
        /// <param name="message">One sentence for a person, without document text.</param>
        /// <param name="pages">The document pages it concerns (1-based), or null when it is about the whole job.</param>
        /// <exception cref="ArgumentNullException"><paramref name="message"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="message"/> is empty, <paramref name="code"/> is not defined, or a page is below 1.</exception>
        public PrintWarning(PrintWarningCode code, string message, IReadOnlyList<int>? pages = null)
        {
            if (message is null) throw new ArgumentNullException(nameof(message));
            if (message.Length == 0) throw new ArgumentException("A warning needs a message.", nameof(message));
            if (!Enum.IsDefined(code)) throw new ArgumentException("Unknown warning code " + (int)code + ".", nameof(code));
            var copy = new List<int>();
            if (pages is not null)
            {
                foreach (int page in pages)
                {
                    if (page < 1) throw new ArgumentException("Page numbers start at 1.", nameof(pages));
                    copy.Add(page);
                }
            }
            Code = code;
            Message = message;
            Pages = copy.ToArray();
        }

        /// <summary>What the warning is about.</summary>
        public PrintWarningCode Code { get; }

        /// <summary>Content loss or approximation; fixed by <see cref="Code"/>.</summary>
        public PrintWarningSeverity Severity => SeverityOf(Code);

        /// <summary>One sentence for a person.</summary>
        public string Message { get; }

        /// <summary>The document pages it concerns, ascending; empty when it is about the whole job.</summary>
        public IReadOnlyList<int> Pages { get; }

        /// <summary>The severity each code has.</summary>
        public static PrintWarningSeverity SeverityOf(PrintWarningCode code) => code switch
        {
            PrintWarningCode.PageClipped or PrintWarningCode.ContentLeftOut => PrintWarningSeverity.ContentLoss,
            _ => PrintWarningSeverity.Approximation
        };

        /// <summary>The <see cref="Message"/>.</summary>
        public override string ToString() => Message;

        /// <summary>
        /// <see cref="PrintWarningCode.DuplexNotSupported"/>, in the words every Chuvadi.Print route uses: two-sided printing
        /// (<paramref name="asked"/>) was asked of a printer that prints one side only, so the job was printed one-sided.
        /// </summary>
        public static PrintWarning DuplexNotSupported(Duplex asked)
            => new(PrintWarningCode.DuplexNotSupported,
                   "Two-sided printing (" + asked + ") was asked for, but the printer prints one side only, so the job was printed one-sided.");

        /// <summary>
        /// <see cref="PrintWarningCode.ColorNotSupported"/>, in the words every Chuvadi.Print route uses: colour was asked of a
        /// printer that prints grey only, so the job was printed in grey.
        /// </summary>
        public static PrintWarning ColorNotSupported()
            => new(PrintWarningCode.ColorNotSupported,
                   "Colour was asked for, but the printer prints grey only, so the job was printed in grey.");

        /// <summary>"page 3", "pages 1, 2 and 5", "pages 1, 2, … and 40 more" (at most 20 listed).</summary>
        internal static string DescribePages(IReadOnlyList<int> pages)
        {
            var sb = new StringBuilder(pages.Count == 1 ? "page " : "pages ");
            int shown = Math.Min(pages.Count, 20);
            for (int i = 0; i < shown; i++)
            {
                if (i > 0) sb.Append(i == pages.Count - 1 ? " and " : ", ");
                sb.Append(pages[i]);
            }
            if (pages.Count > shown) sb.Append(" and ").Append(pages.Count - shown).Append(" more");
            return sb.ToString();
        }
    }

    /// <summary>
    /// Collects a job's warnings the way Chuvadi.Print's own routes do (1.0.0, D-514), for a target or route that reports
    /// through <see cref="DocumentSubmission.ReportWarning"/>: job-level warnings are kept as given, in order; cut-off pages
    /// become one <see cref="PrintWarningCode.PageClipped"/> warning; a page source's notes are folded into one warning per
    /// (code, note), naming the pages. <see cref="ToArray"/> gives them in that order. Not thread-safe.
    /// </summary>
    public sealed class PrintWarningCollector
    {
        private readonly List<PrintWarning> _direct = new();
        private readonly List<(PrintWarningCode Code, string Note, SortedSet<int> Pages)> _folded = new();
        private readonly SortedDictionary<int, double> _clipped = new();

        /// <summary>
        /// A warning a target reported (1.0.0, D-516): kept like <see cref="Add"/>, unless a job-level warning already holds the
        /// same code, so a one-sided or grey job is not reported twice.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="warning"/> is null.</exception>
        /// <remarks>
        /// <see cref="PrintWarningCode.SettingApproximated"/> is the exception (1.0.0, D-525): each one names a different
        /// setting, so a reported one is dropped only when the same message is already held.
        /// </remarks>
        public void AddReported(PrintWarning warning)
        {
            if (warning is null) throw new ArgumentNullException(nameof(warning));
            if (warning.Code == PrintWarningCode.SettingApproximated)
            {
                foreach (PrintWarning held in _direct)
                    if (held.Code == warning.Code && string.Equals(held.Message, warning.Message, StringComparison.Ordinal)) return;
                _direct.Add(warning);
                return;
            }
            if (_jobCodes.Contains(warning.Code)) return;
            _direct.Add(warning);
        }

        /// <summary>
        /// Adds a <see cref="PrintWarningCode.PagesMissing"/> warning when <paramref name="pages"/> names pages past the
        /// end of a document of <paramref name="pageCount"/> pages ("Pages 4, 7 are past the last page (3)"), and returns
        /// whether it did (1.0.0, D-525). For a target that counts the document's pages itself.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="pages"/> is null.</exception>
        public bool AddMissingPages(PageSelection pages, int pageCount)
        {
            if (pages is null) throw new ArgumentNullException(nameof(pages));
            if (pages.DescribeMissing(pageCount) is not string missing) return false;
            Add(new PrintWarning(PrintWarningCode.PagesMissing, missing));
            return true;
        }

        /// <summary>A job-level warning, kept as given.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="warning"/> is null.</exception>
        public void Add(PrintWarning warning)
        {
            _direct.Add(warning ?? throw new ArgumentNullException(nameof(warning)));
            _jobCodes.Add(warning.Code);
        }

        private readonly HashSet<PrintWarningCode> _jobCodes = new();

        /// <summary>A page source's note for one document page (<see cref="IVectorDocument.GetPageWarnings"/>,
        /// <see cref="IRasterDocument.GetPageWarnings"/>); the note's own pages are ignored.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="note"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> is below 1.</exception>
        public void AddPageNote(int page, PrintWarning note)
        {
            if (note is null) throw new ArgumentNullException(nameof(note));
            if (page < 1) throw new ArgumentOutOfRangeException(nameof(page));
            foreach (var f in _folded)
            {
                if (f.Code == note.Code && f.Note == note.Message)
                {
                    f.Pages.Add(page);
                    return;
                }
            }
            _folded.Add((note.Code, note.Message, new SortedSet<int> { page }));
        }

        /// <summary>
        /// The least overflow reported as cut off: 0.05 pt, under one pixel at 1200 dpi, so a page that is only rounded
        /// larger than its paper (an A4 PDF page of 595.28 × 841.89 pt on 595.2756 × 841.8898 pt paper) is not reported.
        /// </summary>
        public const double ReportableOverflowPoints = 0.05;

        /// <summary>
        /// A document page's placement; counted when <see cref="PagePlacement.IsClipped"/> and the content passes the
        /// printable area by at least <see cref="ReportableOverflowPoints"/> on some edge.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="placement"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> is below 1.</exception>
        public void AddPlacement(int page, PagePlacement placement)
        {
            if (placement is null) throw new ArgumentNullException(nameof(placement));
            if (page < 1) throw new ArgumentOutOfRangeException(nameof(page));
            if (!placement.IsClipped) return;
            RectanglePoints a = placement.PrintableArea, b = placement.ContentBounds;
            double over = Math.Max(Math.Max(a.Left - b.Left, b.Right - a.Right), Math.Max(a.Top - b.Top, b.Bottom - a.Bottom));
            if (!(over >= ReportableOverflowPoints)) return;
            _clipped[page] = _clipped.TryGetValue(page, out double known) ? Math.Max(known, over) : over;
        }

        /// <summary>The warnings collected so far: job-level ones, then cut-off pages, then folded page notes.</summary>
        public PrintWarning[] ToArray()
        {
            var all = new List<PrintWarning>(_direct);
            if (_clipped.Count > 0)
            {
                var pages = new List<int>(_clipped.Keys);
                double most = 0;
                foreach (double v in _clipped.Values) most = Math.Max(most, v);
                string what = PrintWarning.DescribePages(pages);
                all.Add(new PrintWarning(PrintWarningCode.PageClipped,
                    char.ToUpperInvariant(what[0]) + what.Substring(1) + (pages.Count == 1 ? " extends" : " extend")
                    + " past the printable area and " + (pages.Count == 1 ? "is" : "are") + " cut off, by up to "
                    + most.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                    + " pt at an edge; choose a scale that fits (ShrinkToFit or FitToPage) or smaller margins.", pages));
            }
            foreach (var f in _folded)
            {
                var pages = new List<int>(f.Pages);
                string what = PrintWarning.DescribePages(pages);
                all.Add(new PrintWarning(f.Code, char.ToUpperInvariant(what[0]) + what.Substring(1) + ": " + f.Note, pages));
            }
            return all.ToArray();
        }

        internal static string[] Messages(PrintWarning[] warnings)
        {
            var m = new string[warnings.Length];
            for (int i = 0; i < m.Length; i++) m[i] = warnings[i].Message;
            return m;
        }
    }
}

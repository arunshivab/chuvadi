using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace Chuvadi.Print
{
    /// <summary>
    /// A document (PDF bytes) plus everything needed to print it. Create one from a PDF or from a
    /// spool envelope, adjust it with property setters or the fluent <c>With*</c> methods, then
    /// either print it with <see cref="PrintTo"/> or hand it to another machine with <see cref="SaveSpoolTo(string)"/>.
    /// </summary>
    /// <example>
    /// <code>
    /// var result = new PrintJob("report.pdf")
    ///     .WithPages(PageSelection.Range("1-4"))
    ///     .WithCopies(2)
    ///     .WithDuplex(Duplex.Vertical)
    ///     .WithRasterizer(rasterizer)
    ///     .PrintTo(new ImageFileTarget("preview"));
    /// </code>
    /// </example>
    /// <remarks>
    /// Printing renders one page at a time and releases it before the next, so memory does not grow with
    /// document length. Exactly one audit event is recorded per <see cref="PrintTo"/> call.
    /// </remarks>
    public sealed class PrintJob
    {
        private readonly byte[] _pdf;
        private readonly string _mediaType = MediaTypes.Pdf;
        private PrintSettings _settings;
        private PrintJobOptions _options = new();

        // ----------------------------------------------------------------- construction

        /// <summary>Creates a job for PDF bytes with default settings. The array is used as-is, not copied.</summary>
        public PrintJob(byte[] pdfBytes) : this(pdfBytes, new PrintSettings())
        {
        }

        /// <summary>Creates a job for PDF bytes with the given settings. Neither argument is copied.</summary>
        public PrintJob(byte[] pdfBytes, PrintSettings settings)
        {
            _pdf = pdfBytes ?? throw new ArgumentNullException(nameof(pdfBytes));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        /// <summary>Creates a job from a PDF file. <see cref="DocumentTitle"/> defaults to the file name.</summary>
        public PrintJob(string pdfPath)
            : this(File.ReadAllBytes(pdfPath ?? throw new ArgumentNullException(nameof(pdfPath))))
        {
            DocumentTitle = Path.GetFileName(pdfPath);
        }

        /// <summary>Creates a job by reading a PDF stream to its end. The stream is not closed.</summary>
        public PrintJob(Stream pdf) : this(ReadAll(pdf))
        {
        }

        private PrintJob(byte[] document, string mediaType, PrintSettings settings) : this(document, settings)
            => _mediaType = MediaTypes.Require(mediaType, nameof(mediaType));

        /// <summary>
        /// Creates a job for a document of any media type (1.0.0, G1), for example <c>text/html</c> for a rasteriser or
        /// vector source that opens HTML. The media type is kept as given and decides which routes can print the job: the
        /// as-is PDF routes take only PDFs, and the raster and vector routes need a rasteriser or source whose
        /// <c>CanOpen</c> accepts it. The array is used as-is, not copied.
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="mediaType"/> is not of the form type/subtype.</exception>
        public static PrintJob FromDocument(byte[] document, string mediaType)
            => FromDocument(document, mediaType, new PrintSettings());

        /// <summary>As <see cref="FromDocument(byte[], string)"/>, with settings. Neither is copied.</summary>
        public static PrintJob FromDocument(byte[] document, string mediaType, PrintSettings settings)
            => new(document ?? throw new ArgumentNullException(nameof(document)), mediaType, settings ?? throw new ArgumentNullException(nameof(settings)));

        /// <summary>As <see cref="FromDocument(byte[], string)"/>, reading the stream to its end. The stream is not closed.</summary>
        public static PrintJob FromDocument(Stream document, string mediaType) => FromDocument(ReadAll(document), mediaType);

        /// <summary>As <see cref="FromDocument(byte[], string)"/>, from a file. <see cref="DocumentTitle"/> defaults to the file name.</summary>
        public static PrintJob FromDocument(string path, string mediaType)
        {
            PrintJob job = FromDocument(File.ReadAllBytes(path ?? throw new ArgumentNullException(nameof(path))), mediaType);
            job.DocumentTitle = Path.GetFileName(path);
            return job;
        }

        /// <summary>Recreates a job from a spool file written by <see cref="SaveSpoolTo(string)"/>.</summary>
        public static PrintJob LoadSpool(string path)
        {
            if (path is null) throw new ArgumentNullException(nameof(path));
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return FromEnvelope(SpoolEnvelope.Deserialize(stream));
        }

        /// <summary>Recreates a job from a spool stream. The stream is not closed.</summary>
        public static PrintJob LoadSpool(Stream input) => FromEnvelope(SpoolEnvelope.Deserialize(input));

        /// <summary>Recreates a job from spool bytes.</summary>
        public static PrintJob LoadSpool(byte[] data) => FromEnvelope(SpoolEnvelope.FromArray(data));

        /// <summary>Creates a job from an envelope: its PDF, settings and metadata.</summary>
        public static PrintJob FromEnvelope(SpoolEnvelope envelope)
        {
            if (envelope is null) throw new ArgumentNullException(nameof(envelope));
            var job = new PrintJob(envelope.PdfBytes, envelope.MediaType, envelope.Settings.Clone())
            {
                DocumentTitle = envelope.DocumentTitle,
                UserName = envelope.UserName,
                TenantId = envelope.TenantId
            };
            if (envelope.JobId.HasValue) job.JobId = envelope.JobId.Value;
            job._options.IncludeAnnotations = envelope.IncludeAnnotations;
            job._options.IncludeFormFields = envelope.IncludeFormFields;
            // The page-changing options travel too (D-514); the host-only ones stay with whoever prints.
            job._options.MarginReference = envelope.MarginReference;
            job._options.RenderDpiX = envelope.RenderDpiX;
            job._options.RenderDpiY = envelope.RenderDpiY;
            job._options.Monochrome = envelope.Monochrome;
            job._options.MonochromeThreshold = envelope.MonochromeThreshold;
            job._options.AntiAlias = envelope.AntiAlias;
            job._options.CopyHandling = envelope.CopyHandling;
            job._options.DocumentFonts = envelope.DocumentFonts;
            return job;
        }

        // ----------------------------------------------------------------- state

        /// <summary>Identifies the job in results, audit events and spool envelopes. Defaults to a new GUID.</summary>
        public Guid JobId { get; set; } = Guid.NewGuid();

        /// <summary>Set by <see cref="PrintRouter"/> for the duration of one routed print; replaces the default audit route.</summary>
        internal string? RouteLabel { get; set; }

        /// <summary>Set by <see cref="PrintRouter"/> with <see cref="RouteLabel"/> when it falls back (D-719): the job's first warning.</summary>
        internal PrintWarning? RouteWarning { get; set; }

        /// <summary>
        /// The document bytes: the same array as <see cref="DocumentBytes"/>. Despite the name (kept for 1.x), it holds
        /// whatever <see cref="MediaType"/> says the document is.
        /// </summary>
        public byte[] PdfBytes => _pdf;

        /// <summary>The document bytes, as given (not copied).</summary>
        public byte[] DocumentBytes => _pdf;

        /// <summary>
        /// The document's media type, as given to <see cref="FromDocument(byte[], string)"/>; <c>application/pdf</c> for
        /// a job built from PDF bytes (1.0.0, G1).
        /// </summary>
        public string MediaType => _mediaType;

        /// <summary>True when <see cref="MediaType"/> is <c>application/pdf</c>.</summary>
        public bool IsPdf => MediaTypes.IsPdf(_mediaType);

        /// <summary>What to print. Never null.</summary>
        public PrintSettings Settings
        {
            get => _settings;
            set => _settings = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>How to print on this machine. Never null.</summary>
        public PrintJobOptions Options
        {
            get => _options;
            set => _options = value ?? throw new ArgumentNullException(nameof(value));
        }

        public string? DocumentTitle { get; set; }

        /// <summary>
        /// Who the job is printed for (1.0.0, D-525). Recorded in every audit event (<see cref="PrintAuditEvent.UserName"/>)
        /// and carried in the spool envelope to a print hub and its agents, for a <see cref="PrintSettings.Private"/> job
        /// too; a private job's user is never sent to the printer (D-529).
        /// </summary>
        /// <remarks>
        /// <para>It reaches the printer where the protocol has a place for it: the IPP targets send it as
        /// <c>requesting-user-name</c>, in place of <c>IppClientOptions.UserName</c> (which, by default, is the operating
        /// system's user). When it is null, the IPP client's own user name is sent, as before; to send none, leave this
        /// null and set <c>IppClientOptions.UserName</c> to null. For a private job no user name is sent at all.</para>
        /// <para>The Windows spooler records the account that runs the process as the job's owner, and a raw socket has no
        /// user at all; on those targets it is recorded in the audit only.</para>
        /// </remarks>
        public string? UserName { get; set; }
        public string? TenantId { get; set; }

        // ----------------------------------------------------------------- fluent: settings

        public PrintJob WithSettings(PrintSettings settings) { Settings = settings; return this; }

        public PrintJob Configure(Action<PrintSettings> configure)
        {
            if (configure is null) throw new ArgumentNullException(nameof(configure));
            configure(_settings);
            return this;
        }

        public PrintJob WithPages(PageSelection pages)
        {
            _settings.Pages = pages ?? throw new ArgumentNullException(nameof(pages));
            return this;
        }

        public PrintJob WithCopies(int copies)
        {
            if (copies < 1) throw new ArgumentOutOfRangeException(nameof(copies), "At least one copy is required.");
            _settings.Copies = copies;
            return this;
        }

        public PrintJob WithCopies(int copies, bool collate)
        {
            WithCopies(copies);
            _settings.Collate = collate;
            return this;
        }

        public PrintJob WithCollate(bool collate = true) { _settings.Collate = collate; return this; }
        public PrintJob WithDuplex(Duplex duplex) { _settings.Duplex = duplex; return this; }
        public PrintJob WithColor(ColorMode color) { _settings.Color = color; return this; }
        public PrintJob WithPaper(PaperSize paper) { _settings.Paper = paper; return this; }
        public PrintJob WithOrientation(PageOrientation orientation) { _settings.Orientation = orientation; return this; }
        public PrintJob WithScale(ScaleMode scale) { _settings.Scale = scale; return this; }

        /// <summary>Sets <see cref="ScaleMode.Custom"/> with the given percentage.</summary>
        public PrintJob WithCustomScale(double percent)
        {
            if (!(percent > 0) || double.IsInfinity(percent))
                throw new ArgumentOutOfRangeException(nameof(percent), "Scale must be a positive finite percentage.");
            _settings.Scale = ScaleMode.Custom;
            _settings.CustomScalePercent = percent;
            return this;
        }

        public PrintJob WithAlignment(ContentAlignment alignment) { _settings.Alignment = alignment; return this; }
        public PrintJob WithMargins(Margins margins) { _settings.Margins = margins; return this; }
        public PrintJob WithAutoRotate(bool autoRotate = true) { _settings.AutoRotate = autoRotate; return this; }
        public PrintJob WithSilent(bool silent = true) { _settings.Silent = silent; return this; }

        /// <summary>Leaves these settings to the printer's own defaults (see <see cref="PrintSettings.PrinterDefaults"/>).</summary>
        public PrintJob WithPrinterDefaults(PrinterDefault defaults) { _settings.PrinterDefaults = defaults; return this; }

        /// <summary>Keeps the title out of job names, audit events and spool envelopes (see <see cref="PrintSettings.Private"/>).</summary>
        public PrintJob WithPrivate(bool isPrivate = true) { _settings.Private = isPrivate; return this; }

        /// <summary>
        /// Refuses a job whose page selection picks none of the document's pages (1.0.0, D-525, PR-D): nothing would be
        /// printed, so the job fails before anything is sent rather than reporting Printed for nothing. The
        /// <see cref="PrintWarningCode.PagesMissing"/> warning says which pages were missing.
        /// </summary>
        /// <remarks>With no page count (null), only a selection that picks nothing on any document (<see cref="PageSelection.None"/>)
        /// is refused (D-527).</remarks>
        private static void RequireSomePage(PrintSettings settings, int? count)
        {
            if (count is not int pageCount)
            {
                if (settings.Pages.SelectsNothing)
                    throw new InvalidOperationException("The page selection picks no page (PageSelection.None), so there is nothing to print.");
                return;
            }
            if (settings.Pages.Resolve(pageCount).Count > 0) return;
            throw new InvalidOperationException("The page selection picks no page of the document ("
                + pageCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + (pageCount == 1 ? " page" : " pages") + "), so there is nothing to print.");
        }

        /// <summary>
        /// The rendering options a document target can't apply, each as a <see cref="PrintWarningCode.SettingApproximated"/>
        /// warning (1.0.0, D-525, PR-C). A document target gets the document itself, never rendered pages, so the
        /// resolution, anti-aliasing and black-and-white conversion are the printer's or its driver's. Only options moved
        /// off their defaults are reported; the monochrome ones only for a <see cref="ColorMode.Monochrome"/> job, the only
        /// kind they affect.
        /// </summary>
        internal static IEnumerable<PrintWarning> RenderingOptionsNotApplied(PrintJobOptions options, PrintSettings settings)
        {
            const string Why = " is not applied: the document goes to the target as it is, so the printer or its driver renders it.";
            if (options.RenderDpiX.HasValue || options.RenderDpiY.HasValue)
                yield return new PrintWarning(PrintWarningCode.SettingApproximated, "The render resolution (RenderDpiX, RenderDpiY)" + Why);
            if (!options.AntiAlias)
                yield return new PrintWarning(PrintWarningCode.SettingApproximated, "Turning anti-aliasing off (AntiAlias)" + Why);
            if (settings.Color == ColorMode.Monochrome)
            {
                if (options.Monochrome != MonochromeConversion.Threshold)
                    yield return new PrintWarning(PrintWarningCode.SettingApproximated,
                        "The black-and-white conversion " + options.Monochrome + " (Monochrome)" + Why);
                else if (options.MonochromeThreshold != 128)
                    yield return new PrintWarning(PrintWarningCode.SettingApproximated,
                        "The black-and-white threshold " + options.MonochromeThreshold.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " (MonochromeThreshold)" + Why);
            }
        }

        /// <summary>The name targets give the job: <see cref="PrintSettings.PrivateJobName"/> for a private job, else the title.</summary>
        private string? JobName(PrintSettings settings) => settings.Private ? PrintSettings.PrivateJobName : DocumentTitle;

        /// <summary>The title an audit event records: none for a private job.</summary>
        private string? AuditTitle(PrintSettings settings) => settings.Private ? null : DocumentTitle;

        // ----------------------------------------------------------------- fluent: metadata

        public PrintJob WithJobId(Guid jobId) { JobId = jobId; return this; }
        public PrintJob WithTitle(string? title) { DocumentTitle = title; return this; }
        public PrintJob WithUser(string? userName) { UserName = userName; return this; }
        public PrintJob WithTenant(string? tenantId) { TenantId = tenantId; return this; }

        // ----------------------------------------------------------------- fluent: options

        public PrintJob WithOptions(PrintJobOptions options) { Options = options; return this; }

        public PrintJob WithOptions(Action<PrintJobOptions> configure)
        {
            if (configure is null) throw new ArgumentNullException(nameof(configure));
            configure(_options);
            return this;
        }

        public PrintJob WithRasterizer(IPageRasterizer rasterizer)
        {
            _options.Rasterizer = rasterizer ?? throw new ArgumentNullException(nameof(rasterizer));
            return this;
        }

        public PrintJob WithAuditSink(IPrintAuditSink sink)
        {
            _options.AuditSink = sink ?? throw new ArgumentNullException(nameof(sink));
            return this;
        }

        /// <summary>Renders at <paramref name="dpi"/> on both axes instead of the target's resolution.</summary>
        public PrintJob WithRenderDpi(double dpi) => WithRenderDpi(dpi, dpi);

        public PrintJob WithRenderDpi(double dpiX, double dpiY)
        {
            _options.RenderDpiX = dpiX;
            _options.RenderDpiY = dpiY;
            return this;
        }

        public PrintJob WithCopyHandling(CopyHandling handling) { _options.CopyHandling = handling; return this; }

        public PrintJob WithMonochrome(MonochromeConversion conversion)
        {
            _options.Monochrome = conversion;
            return this;
        }

        public PrintJob WithMonochromeThreshold(byte threshold)
        {
            _options.Monochrome = MonochromeConversion.Threshold;
            _options.MonochromeThreshold = threshold;
            return this;
        }

        public PrintJob WithMarginReference(MarginReference reference) { _options.MarginReference = reference; return this; }
        public PrintJob WithAnnotations(bool include = true) { _options.IncludeAnnotations = include; return this; }
        public PrintJob WithFormFields(bool include = true) { _options.IncludeFormFields = include; return this; }
        public PrintJob WithAntiAlias(bool antiAlias = true) { _options.AntiAlias = antiAlias; return this; }
        public PrintJob WithThrowOnFailure(bool throwOnFailure = true) { _options.ThrowOnFailure = throwOnFailure; return this; }
        public PrintJob WithProgress(IProgress<PrintProgress>? progress) { _options.Progress = progress; return this; }

        /// <summary>
        /// Marks the PDF as having every font embedded (or not), for <see cref="PrintRouter"/>: see
        /// <see cref="PrintJobOptions.DocumentFonts"/>. Use only for PDFs whose fonts the application controls.
        /// </summary>
        public PrintJob WithFontsEmbedded(bool allEmbedded = true)
        {
            _options.DocumentFonts = allEmbedded ? FontEmbedding.AllEmbedded : FontEmbedding.NotAllEmbedded;
            return this;
        }

        // ----------------------------------------------------------------- planning

        /// <summary>
        /// Works out what will be printed without rendering anything. Opens the document with the
        /// configured rasteriser to learn its page count.
        /// </summary>
        /// <param name="capabilities">
        /// The device to plan for (decides who makes copies, and supplies the defaults for
        /// <see cref="PrintSettings.PrinterDefaults"/>). Default: <see cref="PrintTargetCapabilities.Default"/>.
        /// </param>
        public PrintPlan Plan(PrintTargetCapabilities? capabilities = null)
        {
            IPageRasterizer rasterizer = RequireRasterizer(_options);
            RequireCanOpen(rasterizer);
            int pageCount;
            using (IRasterDocument document = rasterizer.Open(_pdf, _mediaType))
                pageCount = document.PageCount;
            bool known = capabilities is not null;
            capabilities ??= PrintTargetCapabilities.Default;
            PrintSettings settings = _settings.ResolvePrinterDefaults(capabilities);
            // With real capabilities, two-sided printing on a one-sided device is planned one-sided, as PrintTo prints it (D-514).
            PrintSettings planned = known ? SidesFor(settings, capabilities, null) : settings;
            return PrintPlan.Create(pageCount, planned, TargetMakesCopies(settings, capabilities, _options.CopyHandling));
        }

        /// <summary>
        /// The settings to plan with (D-514): two-sided printing asked of a device that prints one side only is planned
        /// one-sided (no blank backs, true sheet counts), with a <see cref="PrintWarningCode.DuplexNotSupported"/> warning.
        /// </summary>
        private static PrintSettings SidesFor(PrintSettings settings, PrintTargetCapabilities capabilities, PrintWarningCollector? warnings)
        {
            if (settings.Duplex == Duplex.Simplex || capabilities.SupportsDuplex) return settings;
            warnings?.Add(PrintWarning.DuplexNotSupported(settings.Duplex));
            PrintSettings simplex = settings.Clone();
            simplex.Duplex = Duplex.Simplex;
            return simplex;
        }


        /// <summary>
        /// Colour asked of a device that prints grey only (D-514): <see cref="PrintWarningCode.ColorNotSupported"/>, as the IPP
        /// route notes it. A job that leaves the colour to the printer (<see cref="PrinterDefault.Color"/>) resolves to the
        /// printer's own mode first, so it is not warned.
        /// </summary>
        internal static PrintWarning? ColorWarning(PrintSettings settings, PrintTargetCapabilities capabilities)
            => settings.Color == ColorMode.Color && !capabilities.SupportsColor ? PrintWarning.ColorNotSupported() : null;

        /// <summary>Throws when the rasteriser cannot open this job's media type (G1).</summary>
        private void RequireCanOpen(IPageRasterizer rasterizer)
        {
            if (!rasterizer.CanOpen(_mediaType))
                throw new NotSupportedException("The rasteriser cannot open " + _mediaType + " documents.");
        }

        /// <summary>Decides whether the device, rather than the job, should make the copies.</summary>
        public static bool TargetMakesCopies(PrintSettings settings, PrintTargetCapabilities capabilities, CopyHandling handling)
        {
            if (settings is null) throw new ArgumentNullException(nameof(settings));
            if (capabilities is null) throw new ArgumentNullException(nameof(capabilities));
            if (settings.Copies <= 1) return false;
            return handling switch
            {
                CopyHandling.Target => true,
                CopyHandling.Software => false,
                CopyHandling.Auto => capabilities.SupportsCopies && (!settings.Collate || capabilities.SupportsCollate),
                _ => throw new ArgumentOutOfRangeException(nameof(handling))
            };
        }

        /// <summary>The pixel format pages are delivered in, for these settings and this device.</summary>
        public static RasterPixelFormat OutputPixelFormatFor(PrintSettings settings, PrintTargetCapabilities capabilities)
        {
            if (settings is null) throw new ArgumentNullException(nameof(settings));
            if (capabilities is null) throw new ArgumentNullException(nameof(capabilities));
            return settings.Color switch
            {
                ColorMode.Monochrome => RasterPixelFormat.BlackWhite1,
                ColorMode.Grayscale => RasterPixelFormat.Gray8,
                _ when !capabilities.SupportsColor => RasterPixelFormat.Gray8,
                _ => capabilities.PreferredPixelFormat == RasterPixelFormat.Rgb24 ? RasterPixelFormat.Rgb24 : RasterPixelFormat.Bgra32
            };
        }

        // ----------------------------------------------------------------- printing

        /// <summary>
        /// Prints the job to <paramref name="target"/>: plans it, renders each needed page once at a time,
        /// converts pixels to the output format, and sends every impression in order. Records exactly one
        /// audit event.
        /// </summary>
        /// <returns>
        /// The outcome. Failures and cancellation are reported here (status Failed / Cancelled) unless
        /// <see cref="PrintJobOptions.ThrowOnFailure"/> is set, in which case the exception is rethrown
        /// after the job is aborted and audited.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="target"/> is null.</exception>
        /// <exception cref="InvalidOperationException">No rasteriser is configured.</exception>
        public PrintResult PrintTo(IPrintTarget target, CancellationToken cancellationToken = default)
        {
            if (target is null) throw new ArgumentNullException(nameof(target));
            PrintJobOptions options = _options.Clone();
            IPageRasterizer rasterizer = RequireRasterizer(options);
            PrintSettings settings = _settings.Clone();
            Guid jobId = JobId;

            DateTimeOffset startedAt = DateTimeOffset.UtcNow;
            PrintPlan? plan = null;
            bool jobStarted = false;
            int impressionsPrinted = 0;
            int sheetsPrinted = 0;
            var pagesPrinted = new HashSet<int>();
            PrintJobStatus status;
            Exception? failure = null;

            IRasterDocument? document = null;
            PrintJobContext? context = null;
            var defaultNotes = new List<string>();
            var warnings = new PrintWarningCollector();
            // A router fallback is reported first (1.0.0, D-719): the job went to a later route, never silently.
            if (RouteWarning is PrintWarning routeWarning) warnings.Add(routeWarning);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                PrintTargetCapabilities capabilities = target.GetCapabilities(settings)
                    ?? throw new InvalidOperationException("The print target returned no capabilities.");
                settings = settings.ResolvePrinterDefaults(capabilities, defaultNotes);

                RequireCanOpen(rasterizer);
                document = rasterizer.Open(_pdf, _mediaType)
                    ?? throw new InvalidOperationException("The rasteriser returned no document.");
                warnings.AddMissingPages(settings.Pages, document.PageCount);
                RequireSomePage(settings, document.PageCount);
                plan = PrintPlan.Create(document.PageCount, SidesFor(settings, capabilities, warnings),
                    TargetMakesCopies(settings, capabilities, options.CopyHandling));
                if (ColorWarning(settings, capabilities) is PrintWarning grey) warnings.Add(grey);
                RasterPixelFormat outputFormat = OutputPixelFormatFor(settings, capabilities);
                context = new PrintJobContext(jobId, JobName(settings), settings, plan, capabilities, outputFormat, cancellationToken)
                {
                    UserName = UserName
                };

                target.StartJob(context);
                jobStarted = true;

                RasterPage? current = null;
                PagePlacement? currentPlacement = null;
                int currentPage = 0;
                try
                {
                    IReadOnlyList<PlannedImpression> impressions = plan.Impressions;
                    for (int i = 0; i < impressions.Count; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        PlannedImpression impression = impressions[i];

                        if (impression.IsBlank)
                        {
                            target.PrintPage(new PrintedPage(impression, i, null, null));
                        }
                        else
                        {
                            if (current is null || currentPage != impression.SourcePageNumber)
                            {
                                current?.Dispose();
                                current = null;
                                currentPage = impression.SourcePageNumber;
                                currentPlacement = PageLayout.Compute(document.GetPageSize(currentPage), settings,
                                                                      capabilities, options.MarginReference);
                                current = RenderPage(document, currentPage, currentPlacement, capabilities,
                                                     outputFormat, options, cancellationToken);
                                warnings.AddPlacement(currentPage, currentPlacement);
                                foreach (PrintWarning note in document.GetPageWarnings(currentPage) ?? Array.Empty<PrintWarning>())
                                    if (note is not null) warnings.AddPageNote(currentPage, note);
                            }
                            target.PrintPage(new PrintedPage(impression, i, currentPlacement, current));
                            impressionsPrinted++;
                            pagesPrinted.Add(impression.SourcePageNumber);
                        }

                        sheetsPrinted = impression.SheetIndex + 1;
                        options.Progress?.Report(new PrintProgress(i + 1, impressions.Count, impression.SourcePageNumber));
                    }
                }
                finally
                {
                    current?.Dispose();
                }

                target.EndJob();
                status = PrintJobStatus.Printed;
            }
            catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
            {
                status = PrintJobStatus.Cancelled;
                failure = ex;
                if (jobStarted) TryAbort(target, null);
            }
            catch (Exception ex)
            {
                status = PrintJobStatus.Failed;
                failure = ex;
                if (jobStarted) TryAbort(target, ex);
            }
            finally
            {
                document?.Dispose();
            }

            // What the target reported (1.0.0, D-516) follows the job's own warnings.
            if (context is not null)
                foreach (PrintWarning reported in context.ReportedWarnings) warnings.AddReported(reported);
            PrintWarning[] built = warnings.ToArray();
            string? error = status == PrintJobStatus.Failed ? failure!.Message : null;
            // A private job's audit keeps only the error's type and code (D-375); the result keeps the message.
            string? auditError = status == PrintJobStatus.Failed && settings.Private ? PrintAuditEvent.ErrorCode(failure!) : error;
            options.AuditSink.Record(new PrintAuditEvent
            {
                JobId = jobId,
                DocumentTitle = AuditTitle(settings),
                // The pages actually sent, as in the result (D-451): equals the selection when the job prints in full.
                PageCount = pagesPrinted.Count,
                Copies = settings.Copies,
                PrinterName = SafeName(target),
                MachineName = Environment.MachineName,
                UserName = UserName,
                Status = status,
                StartedAt = startedAt,
                CompletedAt = DateTimeOffset.UtcNow,
                TenantId = TenantId,
                Error = auditError,
                Route = RouteLabel ?? AuditRoutes.Raster,
                PrinterDefaults = defaultNotes.Count == 0 ? null : string.Join("; ", defaultNotes),
                Warnings = PrintWarningCollector.Messages(built),
                WarningDetails = built
            });

            if (failure is not null && options.ThrowOnFailure)
                ExceptionDispatchInfo.Capture(failure).Throw();

            return new PrintResult
            {
                JobId = jobId,
                Status = status,
                PagesPrinted = pagesPrinted.Count,
                ImpressionsPrinted = impressionsPrinted,
                SheetsPrinted = sheetsPrinted,
                Error = error,
                Warnings = PrintWarningCollector.Messages(built),
                WarningDetails = built
            };
        }

        // ----------------------------------------------------------------- document submission

        /// <summary>
        /// Hands the document itself (not rendered pages) with its settings to a target that lays it out on
        /// its own, such as an IPP printer that accepts PDF. No rasteriser is needed; when one is configured
        /// it is used only to count pages (for page-range mapping and the audit trail). Records exactly one
        /// audit event.
        /// </summary>
        /// <returns>
        /// The outcome. The counts are what the target reported through <see cref="DocumentSubmission.ReportPrinted"/>
        /// (the XPS target reports all three exactly). A target that does not report leaves
        /// <see cref="PrintResult.PagesPrinted"/> at the number of selected pages when a rasteriser counted them, and
        /// <c>null</c> (not known) otherwise; impressions and sheets are then <c>null</c>. A job that fails or is cancelled
        /// before reaching the target reports 0 (nothing sent); one that fails inside the target keeps what the target
        /// reported, else <c>null</c> (D-451). The audit event's page count is the same as the result's pages.
        /// Failures and cancellation are reported here unless <see cref="PrintJobOptions.ThrowOnFailure"/> is set.
        /// </returns>
        public PrintResult SubmitTo(IDocumentTarget target, CancellationToken cancellationToken = default)
        {
            if (target is null) throw new ArgumentNullException(nameof(target));
            PrintJobOptions options = _options.Clone();
            PrintSettings settings = _settings.Clone();
            Guid jobId = JobId;
            DateTimeOffset startedAt = DateTimeOffset.UtcNow;
            int? pageCount = null;
            int? selected = null;
            DocumentSubmission? submission = null;
            PrintJobStatus status;
            Exception? failure = null;
            var defaultNotes = new List<string>();
            var warnings = new PrintWarningCollector();
            // A router fallback is reported first (1.0.0, D-719): the job went to a later route, never silently.
            if (RouteWarning is PrintWarning routeWarning) warnings.Add(routeWarning);
            PrintSettings.DescribeDocumentDefaults(settings.PrinterDefaults, defaultNotes);

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (settings.Copies < 1) throw new InvalidOperationException("PrintSettings.Copies must be at least 1.");
                // A selection that picks nothing on any document is refused without a page count too (D-527, N-2).
                RequireSomePage(settings, null);
                // The rasteriser counts pages only when it can open the document (G1); otherwise the count is not known.
                if (options.Rasterizer is not null && options.Rasterizer.CanOpen(_mediaType))
                {
                    using IRasterDocument document = options.Rasterizer.Open(_pdf, _mediaType)
                        ?? throw new InvalidOperationException("The rasteriser returned no document.");
                    pageCount = document.PageCount;
                    selected = settings.Pages.Resolve(pageCount.Value).Count;
                    warnings.AddMissingPages(settings.Pages, pageCount.Value);
                    RequireSomePage(settings, pageCount.Value);
                }
                // The target gets the document, not rendered pages, so the rendering options can't reach it (D-525, PR-C).
                foreach (PrintWarning unused in RenderingOptionsNotApplied(options, settings)) warnings.Add(unused);
                submission = new DocumentSubmission(jobId, JobName(settings), UserName, TenantId, settings, _pdf,
                                                    _mediaType, pageCount, options.IncludeAnnotations, options.IncludeFormFields);
                target.Submit(submission, cancellationToken);
                status = PrintJobStatus.Printed;
            }
            catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
            {
                status = PrintJobStatus.Cancelled;
                failure = ex;
            }
            catch (Exception ex)
            {
                status = PrintJobStatus.Failed;
                failure = ex;
            }

            // What the target reported (D-514) follows the job's own warnings.
            if (submission is not null)
                foreach (PrintWarning reported in submission.ReportedWarnings) warnings.AddReported(reported);

            // What was sent (D-451): the target's own report wins; a target that stays silent leaves the selected pages
            // when they were counted; nothing reached the target = a known 0; anything else is not known.
            int? pages, impressions, sheets;
            if (submission is null)
            {
                pages = 0;
                impressions = 0;
                sheets = 0;
            }
            else if (submission.Reported)
            {
                pages = submission.ReportedPages;
                impressions = submission.ReportedImpressions;
                sheets = submission.ReportedSheets;
            }
            else
            {
                pages = status == PrintJobStatus.Printed ? selected : null;
                impressions = null;
                sheets = null;
            }

            PrintWarning[] built = warnings.ToArray();
            string? error = status == PrintJobStatus.Failed ? failure!.Message : null;
            // A private job's audit keeps only the error's type and code (D-375); the result keeps the message.
            string? auditError = status == PrintJobStatus.Failed && settings.Private ? PrintAuditEvent.ErrorCode(failure!) : error;
            options.AuditSink.Record(new PrintAuditEvent
            {
                JobId = jobId,
                DocumentTitle = AuditTitle(settings),
                PageCount = pages,
                Copies = (settings.PrinterDefaults & PrinterDefault.Copies) != 0 ? 1 : settings.Copies,
                PrinterName = SafeName(target),
                MachineName = Environment.MachineName,
                UserName = UserName,
                Status = status,
                StartedAt = startedAt,
                CompletedAt = DateTimeOffset.UtcNow,
                TenantId = TenantId,
                Error = auditError,
                Route = RouteLabel ?? AuditRoutes.Document,
                PrinterDefaults = defaultNotes.Count == 0 ? null : string.Join("; ", defaultNotes),
                Warnings = PrintWarningCollector.Messages(built),
                WarningDetails = built
            });

            if (failure is not null && options.ThrowOnFailure)
                ExceptionDispatchInfo.Capture(failure).Throw();

            return new PrintResult
            {
                JobId = jobId,
                Status = status,
                PagesPrinted = pages,
                ImpressionsPrinted = impressions,
                SheetsPrinted = sheets,
                Error = error,
                Warnings = PrintWarningCollector.Messages(built),
                WarningDetails = built
            };
        }

        // ----------------------------------------------------------------- spool

        /// <summary>
        /// The spool envelope for this job: PDF, a snapshot of the settings, and the metadata. A
        /// <see cref="PrintSettings.Private"/> job's envelope carries no title.
        /// </summary>
        public SpoolEnvelope ToEnvelope() => new(_pdf, _settings.Clone())
        {
            JobId = JobId,
            DocumentTitle = AuditTitle(_settings),
            UserName = UserName,
            TenantId = TenantId,
            MediaType = _mediaType,
            IncludeAnnotations = _options.IncludeAnnotations,
            IncludeFormFields = _options.IncludeFormFields,
            MarginReference = _options.MarginReference,
            RenderDpiX = _options.RenderDpiX,
            RenderDpiY = _options.RenderDpiY,
            Monochrome = _options.Monochrome,
            MonochromeThreshold = _options.MonochromeThreshold,
            AntiAlias = _options.AntiAlias,
            CopyHandling = _options.CopyHandling,
            DocumentFonts = _options.DocumentFonts
        };

        public void SaveSpoolTo(string path)
        {
            if (path is null) throw new ArgumentNullException(nameof(path));
            using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            ToEnvelope().Serialize(stream);
        }

        /// <summary>Writes the spool envelope to a stream. The stream is not closed.</summary>
        public void SaveSpoolTo(Stream output) => ToEnvelope().Serialize(output);

        public byte[] ToSpoolArray() => ToEnvelope().ToArray();

        // ----------------------------------------------------------------- helpers

        private static RasterPage RenderPage(IRasterDocument document, int pageNumber, PagePlacement placement,
                                             PrintTargetCapabilities capabilities, RasterPixelFormat outputFormat,
                                             PrintJobOptions options, CancellationToken cancellationToken)
        {
            double deviceDpiX = options.RenderDpiX ?? capabilities.DpiX;
            double deviceDpiY = options.RenderDpiY ?? capabilities.DpiY;
            var request = new RasterRequest
            {
                DpiX = deviceDpiX * placement.ScaleFactor,
                DpiY = deviceDpiY * placement.ScaleFactor,
                PixelFormat = outputFormat == RasterPixelFormat.BlackWhite1 ? RasterPixelFormat.Gray8 : outputFormat,
                Rotation = placement.Rotation,
                IncludeAnnotations = options.IncludeAnnotations,
                IncludeFormFields = options.IncludeFormFields,
                AntiAlias = options.AntiAlias
            };

            RasterPage raw = document.Render(pageNumber, request, cancellationToken)
                ?? throw new InvalidOperationException("The rasteriser returned no page for page " + pageNumber + ".");
            if (raw.PixelFormat == outputFormat) return raw;
            try
            {
                return PixelConverter.Convert(raw, outputFormat, options.Monochrome, options.MonochromeThreshold);
            }
            finally
            {
                raw.Dispose();
            }
        }

        private static IPageRasterizer RequireRasterizer(PrintJobOptions options)
            => options.Rasterizer ?? throw new InvalidOperationException(
                "No rasteriser is configured. Set PrintJob.Options.Rasterizer or call WithRasterizer(...) " +
                "(for PDF documents, use the Chuvadi.Print.Pdf.Raster adapter).");

        private static void TryAbort(IPrintTarget target, Exception? reason)
        {
            try
            {
                target.AbortJob(reason);
            }
            catch
            {
                // The original failure is what matters; an abort failure must not mask it.
            }
        }

        private static string SafeName(IPrintTarget target) => SafeName(() => target.Name);

        private static string SafeName(IDocumentTarget target) => SafeName(() => target.Name);

        private static string SafeName(Func<string> name)
        {
            try
            {
                return name() ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static byte[] ReadAll(Stream stream)
        {
            if (stream is null) throw new ArgumentNullException(nameof(stream));
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }
    }
}

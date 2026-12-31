using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Chuvadi.Print.Ipp
{
    /// <summary>
    /// Prints rendered pages to an IPP Everywhere printer as PWG Raster (driverless, any OS). Each sheet is
    /// composed at its planned position, turned to the printer's portrait feed orientation, transformed for
    /// duplex back sides as the printer requests, and spooled to a temporary file (one sheet in memory at a
    /// time) before a single Print-Job. Use with <see cref="PrintJob.PrintTo"/>.
    /// </summary>
    public sealed class IppPrinterTarget : IPrintTarget, IDisposable
    {
        public const string PwgRasterFormat = "image/pwg-raster";

        /// <summary>The default for <see cref="MemorySpoolLimit"/>: 256 MB.</summary>
        public const long DefaultMemorySpoolLimit = 256L * 1024 * 1024;

        private readonly IppClient _client;
        private readonly bool _ownsClient;
        private readonly List<string> _approximations = new();
        private double? _maxRasterDpi = 300;

        private IppPrinterCapabilities? _caps;
        private PrintJobContext? _context;
        private Stream? _spool;
        private IppSpoolMode _spoolMode = IppSpoolMode.TemporaryFile;
        private long _memorySpoolLimit = DefaultMemorySpoolLimit;
        private PwgRasterWriter? _writer;
        private IppAttributeGroup? _ticket;
        private bool _sentDuplex, _sentTumble;
        private int _sentQuality;
        private string _sentMediaType = string.Empty;
        private PwgColorSpace _colorSpace;
        private IppResolution _resolution;
        private PwgSheetBack _sheetBack;
        private string _mediaName = string.Empty;
        private TimeSpan _acceptJobsTimeout = IppAcceptWait.DefaultTimeout;

        public IppPrinterTarget(string printerUri, IppClientOptions? clientOptions = null)
        {
            _client = new IppClient(printerUri, clientOptions);
            _ownsClient = true;
        }

        public IppPrinterTarget(IppClient client)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
        }

        public IppClient Client => _client;

        /// <inheritdoc />
        public string Name => _client.PrinterUri;

        /// <summary>Tray, media type, quality, strictness and extra attributes.</summary>
        public IppJobOptions JobOptions { get; set; } = new();

        /// <summary>
        /// Highest raster resolution to use; the printer's best supported PWG resolution at or below it is chosen
        /// (or its lowest, if all are higher). Null = the printer's highest. Default 300.
        /// </summary>
        public double? MaxRasterDpi
        {
            get => _maxRasterDpi;
            set
            {
                if (value.HasValue && (!(value.Value > 0) || double.IsInfinity(value.Value)))
                    throw new ArgumentOutOfRangeException(nameof(MaxRasterDpi));
                _maxRasterDpi = value;
            }
        }

        /// <summary>Overrides the printer's pwg-raster-document-sheet-back. Null (default) = use the printer's value.</summary>
        public PwgSheetBack? SheetBackOverride { get; set; }

        /// <summary>Folder for the temporary spool file (<see cref="IppSpoolMode.TemporaryFile"/>). Null = the system temp folder.</summary>
        public string? TemporaryFolder { get; set; }

        /// <summary>
        /// Where the PWG Raster job is held until it is sent as one Print-Job. Default
        /// <see cref="IppSpoolMode.TemporaryFile"/> (a file in <see cref="TemporaryFolder"/>, deleted when the job ends).
        /// <see cref="IppSpoolMode.Memory"/> keeps it in memory, for machines without a writable temp folder, up to
        /// <see cref="MemorySpoolLimit"/>.
        /// </summary>
        public IppSpoolMode Spool
        {
            get => _spoolMode;
            set
            {
                if (value != IppSpoolMode.TemporaryFile && value != IppSpoolMode.Memory) throw new ArgumentOutOfRangeException(nameof(Spool));
                _spoolMode = value;
            }
        }

        /// <summary>
        /// The most a memory spool may hold, in bytes (1 byte to <see cref="Array.MaxLength"/>). A job that grows past
        /// it fails before anything is sent to the printer, with an <see cref="IppException"/>; it does not switch to a
        /// file. The memory is released as soon as the job is sent or fails. Default <see cref="DefaultMemorySpoolLimit"/>
        /// (256 MB). About 25 MB per A4 colour page at 300 dpi before compression; PWG Raster's run-length coding
        /// usually makes it far smaller. Not used with <see cref="IppSpoolMode.TemporaryFile"/>.
        /// </summary>
        public long MemorySpoolLimit
        {
            get => _memorySpoolLimit;
            set
            {
                if (value < 1 || value > Array.MaxLength) throw new ArgumentOutOfRangeException(nameof(MemorySpoolLimit));
                _memorySpoolLimit = value;
            }
        }

        /// <summary>When set, waits up to this long for the printer to finish the job (see <see cref="IppDocumentTarget.WaitForCompletion"/>).</summary>
        public TimeSpan? WaitForCompletion { get; set; }

        /// <summary>How often job state, and a busy printer's state, is polled while waiting. Default 2 seconds.</summary>
        public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>
        /// How long to wait for a printer that is not accepting jobs, for example while it finishes the previous job
        /// (D-456): before the job, and again if the printer answers the Print-Job with "busy" or "not accepting jobs".
        /// Each wait polls every <see cref="PollInterval"/> and honours the job's cancellation token. A printer whose
        /// state reasons say it is paused, shut down or deactivated fails at once. Default 5 minutes;
        /// <see cref="TimeSpan.Zero"/> fails at once, as before 1.0.0-rc.8; <see cref="Timeout.InfiniteTimeSpan"/> waits
        /// until cancelled.
        /// </summary>
        public TimeSpan AcceptJobsTimeout
        {
            get => _acceptJobsTimeout;
            set
            {
                IppAcceptWait.Validate(value, nameof(AcceptJobsTimeout));
                _acceptJobsTimeout = value;
            }
        }

        /// <summary>Printer job id of the most recent job (0 before the first).</summary>
        public int LastJobId { get; private set; }

        /// <summary>
        /// The margins the most recent job was laid out with and asked the printer for (D-456), or null before the first
        /// <see cref="GetCapabilities"/>. See <see cref="IppJobTicket.LayoutMargins"/>.
        /// </summary>
        public IppMarginChoice? LastMargins { get; private set; }

        /// <summary>Settings that could not be expressed exactly in the most recent job.</summary>
        public IReadOnlyList<string> LastApproximations => _approximations;

        /// <summary>Printer capabilities read for the most recent job.</summary>
        public IppPrinterCapabilities? LastCapabilities => _caps;

        public IppPrinterTarget WithJobOptions(Action<IppJobOptions> configure)
        {
            (configure ?? throw new ArgumentNullException(nameof(configure)))(JobOptions);
            return this;
        }

        public IppPrinterTarget WithMaxRasterDpi(double? dpi) { MaxRasterDpi = dpi; return this; }
        public IppPrinterTarget WithAcceptJobsTimeout(TimeSpan timeout) { AcceptJobsTimeout = timeout; return this; }
        public IppPrinterTarget WithSheetBack(PwgSheetBack? sheetBack) { SheetBackOverride = sheetBack; return this; }
        public IppPrinterTarget WithSpool(IppSpoolMode mode, long? memoryLimit = null)
        {
            Spool = mode;
            if (memoryLimit.HasValue) MemorySpoolLimit = memoryLimit.Value;
            return this;
        }
        public IppPrinterTarget WithWaitForCompletion(TimeSpan? timeout) { WaitForCompletion = timeout; return this; }

        // ------------------------------------------------------------------ IPrintTarget

        /// <inheritdoc />
        public PrintTargetCapabilities GetCapabilities(PrintSettings settings)
        {
            if (settings is null) throw new ArgumentNullException(nameof(settings));
            IppPrinterCapabilities caps = Query(CancellationToken.None);
            _caps = caps;
            IppMarginChoice margins = IppJobTicket.LayoutMargins(settings, caps, JobOptions);
            LastMargins = margins;
            if (!caps.SupportsFormat(PwgRasterFormat))
                throw new NotSupportedException("The printer does not accept PWG Raster (" + PwgRasterFormat
                                                + "). Send the PDF with IppDocumentTarget and PrintJob.SubmitTo instead.");
            IppResolution resolution = ChooseResolution(caps.PwgRasterResolutions, MaxRasterDpi);
            bool color = caps.SupportsColor && IppPrinterCapabilities.Contains(caps.PwgRasterTypes, "srgb_8");
            return new PrintTargetCapabilities
            {
                DpiX = resolution.CrossFeedDpi,
                DpiY = resolution.FeedDpi,
                HardMargins = margins.Margins,
                SupportsCopies = caps.MaxCopies > 1,
                SupportsCollate = caps.SupportsCollatedCopies,
                SupportsDuplex = TwoSidedAsAsked(settings, caps),
                SupportsColor = color,
                PreferredPixelFormat = RasterPixelFormat.Rgb24,
                DefaultPaper = caps.DefaultPaper,
                DefaultDuplex = caps.DefaultDuplex,
                DefaultColor = caps.DefaultColor,
                DefaultCopies = caps.DefaultCopies
            };
        }

        /// <inheritdoc />
        public void StartJob(PrintJobContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            IppPrinterCapabilities caps = _caps ?? throw new InvalidOperationException("GetCapabilities was not called.");
            caps = IppAcceptWait.UntilAccepting(caps, Query, AcceptJobsTimeout, PollInterval, context.CancellationToken);
            _caps = caps;

            _approximations.Clear();
            _resolution = ChooseResolution(caps.PwgRasterResolutions, MaxRasterDpi);
            _colorSpace = context.OutputPixelFormat switch
            {
                RasterPixelFormat.BlackWhite1 when IppPrinterCapabilities.Contains(caps.PwgRasterTypes, "black_1") => PwgColorSpace.Black1,
                RasterPixelFormat.Bgra32 or RasterPixelFormat.Rgb24 when IppPrinterCapabilities.Contains(caps.PwgRasterTypes, "srgb_8") => PwgColorSpace.SRgb8,
                _ => PwgColorSpace.SGray8
            };
            if (caps.PwgRasterTypes.Count > 0 && !IppPrinterCapabilities.Contains(caps.PwgRasterTypes, TypeName(_colorSpace)))
                throw new NotSupportedException("The printer supports none of the PWG Raster types this job can produce.");
            _sheetBack = SheetBackOverride ?? caps.PwgRasterSheetBack;
            _mediaName = PwgMediaNames.NameFor(context.Settings.Paper, caps.Media);
            _ticket = IppJobTicket.Build(context.Settings, caps, JobOptions, documentMode: false,
                                         printerMakesCopies: context.TargetHandlesCopies, null, _resolution, _approximations);
            // The pages follow what the ticket sends, not the job's settings (D-520, IPP-04): sides that fell back to
            // one-sided mean no back sides and Duplex 0; quality and media type left out mean none in the headers.
            (_sentDuplex, _sentTumble) = SentSides(_ticket, context.Settings);
            _sentQuality = IppJobTicket.Sent(_ticket, "print-quality") is IppValue q ? q.AsInteger() : 0;
            _sentMediaType = IppJobTicket.Sent(_ticket, "media-type") is IppValue t ? t.AsString() : string.Empty;
            // The approximations reach the job's result and audit (1.0.0, D-516), not only LastApproximations.
            foreach (PrintWarning warning in IppApproximations.ToWarnings(_approximations)) context.ReportWarning(warning);

            if (_spoolMode == IppSpoolMode.Memory)
            {
                _spool = new BoundedMemorySpool(_memorySpoolLimit);
            }
            else
            {
                string folder = TemporaryFolder ?? Path.GetTempPath();
                _spool = new FileStream(Path.Combine(folder, "chuvadi-ipp-" + Guid.NewGuid().ToString("N") + ".pwg"),
                                        FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
            }
            _writer = new PwgRasterWriter(_spool);
        }

        /// <inheritdoc />
        public void PrintPage(PrintedPage page)
        {
            if (page is null) throw new ArgumentNullException(nameof(page));
            PrintJobContext context = _context ?? throw new InvalidOperationException("StartJob was not called.");
            PwgRasterWriter writer = _writer ?? throw new InvalidOperationException("StartJob was not called.");

            PageDimensions sheet = page.Placement?.SheetSize ?? PageLayout.SheetFor(context.Settings.Paper, context.Settings.Orientation);
            bool landscape = sheet.IsLandscape;
            double dpiX = _resolution.CrossFeedDpi, dpiY = _resolution.FeedDpi;

            // The composed sheet, in the orientation it was laid out (landscape sheets are wider than tall).
            int sheetW = Math.Max(1, (int)Math.Round(sheet.WidthPoints / 72.0 * (landscape ? dpiY : dpiX)));
            int sheetH = Math.Max(1, (int)Math.Round(sheet.HeightPoints / 72.0 * (landscape ? dpiX : dpiY)));
            int channels = _colorSpace == PwgColorSpace.SRgb8 ? 3 : 1;
            long canvasSize = (long)sheetW * sheetH * channels;
            if (canvasSize > Array.MaxLength) throw new InvalidOperationException("Sheet too large at this resolution.");
            byte[] canvas = ArrayPool<byte>.Shared.Rent((int)canvasSize);
            try
            {
                canvas.AsSpan(0, (int)canvasSize).Fill(255);
                if (page.Raster is not null && page.Placement is not null)
                    Paste(canvas, sheetW, sheetH, channels, page.Raster, page.Placement.ContentBounds,
                          landscape ? dpiY : dpiX, landscape ? dpiX : dpiY);

                // Media is fed portrait: a landscape sheet is turned 90 degrees counter-clockwise.
                int mediaW = landscape ? sheetH : sheetW;
                int mediaH = landscape ? sheetW : sheetH;
                (int crossFeed, int feed) = page.IsBackSide && _sentDuplex
                    ? BackTransform(_sentTumble ? Duplex.Horizontal : Duplex.Vertical, _sheetBack)
                    : (1, 1);

                var header = new PwgPageHeader
                {
                    ColorSpace = _colorSpace,
                    Width = mediaW,
                    Height = mediaH,
                    DpiX = (int)Math.Round(dpiX),
                    DpiY = (int)Math.Round(dpiY),
                    PageWidthPoints = (int)Math.Round(Math.Min(sheet.WidthPoints, sheet.HeightPoints)),
                    PageHeightPoints = (int)Math.Round(Math.Max(sheet.WidthPoints, sheet.HeightPoints)),
                    PageSizeName = _mediaName,
                    Duplex = _sentDuplex,
                    Tumble = _sentDuplex && _sentTumble,
                    TotalPageCount = context.Plan.Impressions.Count,
                    CrossFeedTransform = crossFeed,
                    FeedTransform = feed,
                    PrintQuality = _sentQuality,
                    MediaType = _sentMediaType
                };

                writer.BeginPage(header);
                byte[] line = ArrayPool<byte>.Shared.Rent(header.BytesPerLine);
                try
                {
                    Span<byte> lineSpan = line.AsSpan(0, header.BytesPerLine);
                    for (int y = 0; y < mediaH; y++)
                    {
                        int my = feed < 0 ? mediaH - 1 - y : y;
                        FillMediaLine(canvas, sheetW, sheetH, channels, landscape, mediaW, my, crossFeed < 0, lineSpan);
                        writer.WriteLine(lineSpan);
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(line);
                }
                writer.EndPage();
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(canvas);
            }
        }

        /// <inheritdoc />
        public void EndJob()
        {
            Stream spool = _spool ?? throw new InvalidOperationException("StartJob was not called.");
            try
            {
                spool.Flush();
                spool.Position = 0;
                CancellationToken cancellationToken = _context?.CancellationToken ?? CancellationToken.None;
                IppJobReply? reply = null;
                LastJobId = IppAcceptWait.Send(
                    () => (reply = _client.PrintJobWithReply(spool, PwgRasterFormat, _ticket, _context?.DocumentTitle ?? "Chuvadi.Print job",
                                                             _context?.UserName, _context?.Settings.Private ?? false, cancellationToken)).JobId,
                    () => spool.Position = 0, Query, AcceptJobsTimeout, PollInterval, cancellationToken);
                // What the printer says it ignored or substituted is reported too (D-520, IPP-01).
                foreach (string note in reply!.Notes())
                {
                    _approximations.Add(note);
                    _context?.ReportWarning(IppApproximations.ToWarning(note));
                }
                if (WaitForCompletion.HasValue)
                    IppJobWaiter.Wait(_client, LastJobId, _context?.UserName, _context?.Settings.Private ?? false, WaitForCompletion.Value, PollInterval, cancellationToken);
            }
            finally
            {
                Reset();
            }
        }

        /// <inheritdoc />
        public void AbortJob(Exception? reason) => Reset();

        public void Dispose()
        {
            Reset();
            if (_ownsClient) _client.Dispose();
        }

        // ------------------------------------------------------------------ helpers

        private IppPrinterCapabilities Query(CancellationToken cancellationToken)
            => new(_client.GetPrinterAttributes(null, cancellationToken).Group(IppTag.PrinterAttributes)
                   ?? throw new IppException("The printer returned no printer attributes."));

        /// <summary>
        /// Back-side transform for PWG Raster: the CrossFeedTransform and FeedTransform header values
        /// (1 = as is, -1 = reversed) for a back side, taken from PWG 5102.4-2012 section 4.3.2.8, Table 9
        /// "Transform Values for Backside Images". <see cref="Duplex.Vertical"/> is two-sided-long-edge and
        /// <see cref="Duplex.Horizontal"/> is two-sided-short-edge (IppJobTicket's sides mapping). The sheet-back
        /// values are defined in PWG 5102.4 section 5.1.1 and reported by the printer as
        /// pwg-raster-document-sheet-back (PWG 5100.14).
        /// </summary>
        /// <summary>
        /// Whether the printer prints two-sided the way <paramref name="settings"/> asks, decided as the ticket decides it
        /// (D-520, IPP-04): the asked sides keyword when the printer lists sides-supported, and what's asked when it lists
        /// nothing (the ticket then sends it unchanged). So the job plans one-sided exactly when the ticket falls back to
        /// one-sided, and the pages never disagree with the ticket. With <see cref="PrinterDefault.Duplex"/>, the printer's
        /// own report, as before.
        /// </summary>
        internal static bool TwoSidedAsAsked(PrintSettings settings, IppPrinterCapabilities caps)
        {
            if ((settings.PrinterDefaults & PrinterDefault.Duplex) != 0 || settings.Duplex == Duplex.Simplex) return caps.SupportsDuplex;
            if (caps.Sides.Count == 0) return true;
            return IppPrinterCapabilities.Contains(caps.Sides, settings.Duplex == Duplex.Horizontal ? "two-sided-short-edge" : "two-sided-long-edge");
        }

        /// <summary>
        /// Two-sided and tumble as the ticket sends them ("sides"); when the ticket leaves sides to the printer
        /// (<see cref="PrinterDefault.Duplex"/>), the job's resolved setting, as before.
        /// </summary>
        internal static (bool Duplex, bool Tumble) SentSides(IppAttributeGroup ticket, PrintSettings settings)
        {
            if (IppJobTicket.Sent(ticket, "sides") is IppValue sides)
            {
                string keyword = sides.AsString();
                return (keyword.StartsWith("two-sided", StringComparison.Ordinal), keyword == "two-sided-short-edge");
            }
            return (settings.Duplex != Duplex.Simplex, settings.Duplex == Duplex.Horizontal);
        }

        internal static (int CrossFeed, int Feed) BackTransform(Duplex duplex, PwgSheetBack sheetBack)
        {
            if (duplex == Duplex.Simplex) return (1, 1);              // OneSided, any sheet-back
            bool longEdge = duplex == Duplex.Vertical;
            return (longEdge, sheetBack) switch
            {
                (true, PwgSheetBack.Flipped) => (1, -1),
                (true, PwgSheetBack.ManualTumble) => (1, 1),
                (true, PwgSheetBack.Normal) => (1, 1),
                (true, PwgSheetBack.Rotated) => (-1, -1),
                (false, PwgSheetBack.Flipped) => (-1, 1),
                (false, PwgSheetBack.ManualTumble) => (-1, -1),
                (false, PwgSheetBack.Normal) => (1, 1),
                (false, PwgSheetBack.Rotated) => (1, 1),
                _ => (1, 1)
            };
        }

        internal static IppResolution ChooseResolution(IReadOnlyList<IppResolution> supported, double? maxDpi)
        {
            if (supported.Count == 0) return new IppResolution(300, 300);
            IppResolution? best = null, lowest = null, highest = null;
            foreach (IppResolution r in supported)
            {
                double dpi = Math.Max(r.CrossFeedDpi, r.FeedDpi);
                if (lowest is null || dpi < Math.Max(lowest.Value.CrossFeedDpi, lowest.Value.FeedDpi)) lowest = r;
                if (highest is null || dpi > Math.Max(highest.Value.CrossFeedDpi, highest.Value.FeedDpi)) highest = r;
                if (maxDpi.HasValue && dpi <= maxDpi.Value
                    && (best is null || dpi > Math.Max(best.Value.CrossFeedDpi, best.Value.FeedDpi)))
                    best = r;
            }
            return maxDpi.HasValue ? best ?? lowest!.Value : highest!.Value;
        }

        internal static string TypeName(PwgColorSpace space) => space switch
        {
            PwgColorSpace.Black1 => "black_1",
            PwgColorSpace.SGray8 => "sgray_8",
            _ => "srgb_8"
        };

        /// <summary>Nearest-neighbour paste of the raster into the sheet canvas (gray or RGB, white paper).</summary>
        private static void Paste(byte[] canvas, int width, int height, int channels, RasterPage raster,
                                  RectanglePoints bounds, double dpiX, double dpiY)
        {
            double left = bounds.X / 72.0 * dpiX, top = bounds.Y / 72.0 * dpiY;
            double w = bounds.Width / 72.0 * dpiX, h = bounds.Height / 72.0 * dpiY;
            if (w <= 0 || h <= 0) return;
            int x0 = Math.Max(0, (int)Math.Floor(left)), y0 = Math.Max(0, (int)Math.Floor(top));
            int x1 = Math.Min(width, (int)Math.Ceiling(left + w)), y1 = Math.Min(height, (int)Math.Ceiling(top + h));
            double sx = raster.PixelWidth / w, sy = raster.PixelHeight / h;
            for (int cy = y0; cy < y1; cy++)
            {
                int ry = (int)((cy + 0.5 - top) * sy);
                if (ry < 0 || ry >= raster.PixelHeight) continue;
                ReadOnlySpan<byte> src = raster.GetRow(ry);
                int rowBase = cy * width * channels;
                for (int cx = x0; cx < x1; cx++)
                {
                    int rx = (int)((cx + 0.5 - left) * sx);
                    if (rx < 0 || rx >= raster.PixelWidth) continue;
                    byte r, g, b;
                    switch (raster.PixelFormat)
                    {
                        case RasterPixelFormat.Bgra32:
                        {
                            int i = rx * 4, a = src[i + 3];
                            b = Over(src[i], a); g = Over(src[i + 1], a); r = Over(src[i + 2], a);
                            break;
                        }
                        case RasterPixelFormat.Rgb24:
                            r = src[rx * 3]; g = src[rx * 3 + 1]; b = src[rx * 3 + 2];
                            break;
                        case RasterPixelFormat.Gray8:
                            r = g = b = src[rx];
                            break;
                        default:
                            r = g = b = (src[rx >> 3] & (0x80 >> (rx & 7))) != 0 ? (byte)0 : (byte)255;
                            break;
                    }
                    int o = rowBase + cx * channels;
                    if (channels == 3) { canvas[o] = r; canvas[o + 1] = g; canvas[o + 2] = b; }
                    else canvas[o] = (byte)((r * 299 + g * 587 + b * 114 + 500) / 1000);
                }
            }
        }

        /// <summary>Produces one media line (portrait feed orientation) from the sheet canvas.</summary>
        private void FillMediaLine(byte[] canvas, int sheetW, int sheetH, int channels, bool landscape,
                                   int mediaW, int mediaY, bool mirrorX, Span<byte> line)
        {
            if (_colorSpace == PwgColorSpace.Black1) line.Clear();
            for (int mx = 0; mx < mediaW; mx++)
            {
                int x = mirrorX ? mediaW - 1 - mx : mx;
                // Portrait media (x, y) <- landscape sheet rotated 90 degrees counter-clockwise:
                // media column x is sheet row x, media row y is sheet column (sheetW - 1 - y).
                int sx = landscape ? sheetW - 1 - mediaY : x;
                int sy = landscape ? x : mediaY;
                int o = (sy * sheetW + sx) * channels;
                switch (_colorSpace)
                {
                    case PwgColorSpace.SRgb8:
                        line[mx * 3] = canvas[o]; line[mx * 3 + 1] = canvas[o + 1]; line[mx * 3 + 2] = canvas[o + 2];
                        break;
                    case PwgColorSpace.SGray8:
                        line[mx] = canvas[o];
                        break;
                    default:
                        if (canvas[o] < 128) line[mx >> 3] |= (byte)(0x80 >> (mx & 7));
                        break;
                }
            }
        }

        private static byte Over(int channel, int alpha) => (byte)((channel * alpha + 255 * (255 - alpha) + 127) / 255);

        private void Reset()
        {
            _writer = null;
            _ticket = null;
            _context = null;
            Stream? spool = _spool;
            _spool = null;
            spool?.Dispose();
        }
    }
}

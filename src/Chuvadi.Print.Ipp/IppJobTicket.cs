using System;
using System.Collections.Generic;
using System.Linq;

namespace Chuvadi.Print.Ipp
{
    /// <summary>Printer-specific choices that are not part of the device-independent <see cref="PrintSettings"/>.</summary>
    public sealed class IppJobOptions
    {
        /// <summary>media-source keyword (tray), e.g. "tray-1", "manual". Null = printer default.</summary>
        public string? MediaSource { get; set; }

        /// <summary>media-type keyword, e.g. "stationery", "labels", "photographic-glossy". Null = printer default.</summary>
        public string? MediaType { get; set; }

        /// <summary>
        /// Print borderless (full-bleed, D-456): ask the printer for 0 margins and lay pages out to the sheet edge. Used only
        /// when the printer offers borderless media for the paper, tray and media type and accepts margins in a job;
        /// otherwise the job prints with the printer's edge and the reason is listed in the target's LastApproximations
        /// (refused when <see cref="Strict"/>). Default false: pages stay inside the edge the printer reports for the
        /// paper.
        /// </summary>
        public bool Borderless { get; set; }

        /// <summary>print-quality. Null = printer default.</summary>
        public IppPrintQuality? Quality { get; set; }

        /// <summary>
        /// When true, settings the printer's capabilities say it cannot honour fail the job before anything is sent. When
        /// false (default) the closest supported value is used, or the printer's default when the printer doesn't list the
        /// value (D-520), and the substitution is listed in the target's LastApproximations and the job's warnings. What a
        /// printer answers it ignored or substituted after taking the job (status 0x0001) is reported the same way; it
        /// can't be refused, because the job has already been accepted.
        /// </summary>
        public bool Strict { get; set; }

        /// <summary>Extra job template attributes, added after the mapped ones (e.g. vendor extensions).</summary>
        public IList<IppAttribute> AdditionalJobAttributes { get; } = new List<IppAttribute>();
    }

    /// <summary>Maps device-independent <see cref="PrintSettings"/> to IPP job template attributes.</summary>
    public static class IppJobTicket
    {
        /// <summary>The <c>orientation-requested</c> value "none" (RFC 8011 section 5.2.10): the printer chooses.</summary>
        private const int OrientationNone = 7;

        /// <summary>
        /// Builds the job attribute group.
        /// </summary>
        /// <param name="settings">What to print.</param>
        /// <param name="capabilities">What the printer supports.</param>
        /// <param name="options">Tray, media type, quality, strictness.</param>
        /// <param name="documentMode">
        /// True when the printer receives the original document and lays it out itself (orientation, page
        /// ranges and scaling are requested); false when it receives finished sheet images (raster).
        /// </param>
        /// <param name="printerMakesCopies">Whether copies and collation are requested from the printer.</param>
        /// <param name="pageCount">Document page count, needed to express some page selections as page-ranges.</param>
        /// <param name="rasterResolution">printer-resolution to request in raster mode.</param>
        /// <param name="approximations">Receives a description of every setting that could not be expressed exactly.</param>
        public static IppAttributeGroup Build(PrintSettings settings, IppPrinterCapabilities capabilities, IppJobOptions? options,
                                              bool documentMode, bool printerMakesCopies, int? pageCount,
                                              IppResolution? rasterResolution, IList<string> approximations)
        {
            if (settings is null) throw new ArgumentNullException(nameof(settings));
            if (capabilities is null) throw new ArgumentNullException(nameof(capabilities));
            if (approximations is null) throw new ArgumentNullException(nameof(approximations));
            options ??= new IppJobOptions();
            var job = new IppAttributeGroup(IppTag.JobAttributes);

            PrinterDefault keep = settings.PrinterDefaults;

            // Tray, media type and quality (D-520, IPP-02): checked against the printer's -supported lists when it gives
            // them. One it doesn't list is left out, so the printer's default applies, and noted (refused with Strict).
            string? mediaSource = Listed(options.MediaSource, capabilities.MediaSources, "media-source", approximations);
            string? mediaType = Listed(options.MediaType, capabilities.MediaTypes, "media-type", approximations);
            IppPrintQuality? quality = options.Quality;
            if (quality.HasValue && capabilities.PrintQualities.Count > 0 && !capabilities.PrintQualities.Contains((int)quality.Value))
            {
                approximations.Add("print-quality " + quality.Value.ToString().ToLowerInvariant() + " (" + (int)quality.Value
                                   + ") is not listed by the printer; its default is used");
                quality = null;
            }

            // copies + collation
            if ((keep & PrinterDefault.Copies) == 0 && printerMakesCopies && settings.Copies > 1)
            {
                int copies = settings.Copies;
                if (copies > capabilities.MaxCopies)
                {
                    approximations.Add("copies " + settings.Copies + " exceeds the printer maximum " + capabilities.MaxCopies);
                    copies = capabilities.MaxCopies;
                }
                job.Add("copies", IppValue.Integer(copies));
                string handling = settings.Collate ? "separate-documents-collated-copies" : "separate-documents-uncollated-copies";
                if (IppPrinterCapabilities.Contains(capabilities.MultipleDocumentHandling, handling))
                    job.Add("multiple-document-handling", IppValue.Keyword(handling));
                else
                    approximations.Add("printer cannot choose collation (" + handling + " not supported)");
            }

            // sides (left out with PrinterDefault.Duplex: the printer's sides-default applies)
            if ((keep & PrinterDefault.Duplex) == 0)
            {
                string sides = settings.Duplex switch
                {
                    Duplex.Vertical => "two-sided-long-edge",
                    Duplex.Horizontal => "two-sided-short-edge",
                    _ => "one-sided"
                };
                if (capabilities.Sides.Count > 0 && !IppPrinterCapabilities.Contains(capabilities.Sides, sides))
                {
                    approximations.Add(IppApproximations.SidesNote + sides + " not supported; printing one-sided");
                    sides = "one-sided";
                }
                job.Add("sides", IppValue.Keyword(sides));
            }

            // media / media-col (with PrinterDefault.Paper no size is sent; a tray or media type still is)
            bool keepPaper = (keep & PrinterDefault.Paper) != 0;
            string? media = null;
            if (!keepPaper)
            {
                media = PwgMediaNames.NameFor(settings.Paper, capabilities.Media);
                if (capabilities.Media.Count > 0 && !IppPrinterCapabilities.Contains(capabilities.Media, media)
                    && !media.StartsWith("custom_", StringComparison.Ordinal))
                    approximations.Add("media " + media + " is not listed by the printer");
            }
            // margins (D-456): a raster job asks for the margins its pages were laid out with, so the printer prints exactly
            // that area; a document job asks only for borderless, when wanted (otherwise the printer lays it out itself).
            IppMarginChoice? margins = SentMargins(settings, capabilities, options, documentMode, approximations);
            if (options.MediaSource is not null || options.MediaType is not null || margins is not null)
            {
                var col = new IppCollection();
                if (media is not null)
                {
                    var size = new IppCollection()
                        .Add("x-dimension", IppValue.Integer(HundredthsMm(Math.Min(settings.Paper.WidthPoints, settings.Paper.HeightPoints))))
                        .Add("y-dimension", IppValue.Integer(HundredthsMm(Math.Max(settings.Paper.WidthPoints, settings.Paper.HeightPoints))));
                    col.Add("media-size", IppValue.Collection(size)).Add("media-size-name", IppValue.Keyword(media));
                }
                if (mediaSource is not null) col.Add("media-source", IppValue.Keyword(mediaSource));
                if (mediaType is not null) col.Add("media-type", IppValue.Keyword(mediaType));
                if (margins is not null)
                {
                    col.Add("media-left-margin", IppValue.Integer(margins.Left));
                    col.Add("media-right-margin", IppValue.Integer(margins.Right));
                    col.Add("media-top-margin", IppValue.Integer(margins.Top));
                    col.Add("media-bottom-margin", IppValue.Integer(margins.Bottom));
                }
                job.Add("media-col", IppValue.Collection(col));
            }
            else if (media is not null)
            {
                job.Add("media", IppValue.Keyword(media));
            }

            // colour (left out with PrinterDefault.Color: the printer's print-color-mode-default applies)
            if ((keep & PrinterDefault.Color) == 0) AddColorMode(settings, capabilities, job, approximations);

            if (quality.HasValue) job.Add("print-quality", IppValue.Enum((int)quality.Value));
            if (!documentMode && rasterResolution.HasValue) job.Add("printer-resolution", IppValue.Resolution(rasterResolution.Value));

            if (documentMode) AddDocumentLayout(settings, capabilities, job, pageCount, approximations);

            foreach (IppAttribute extra in options.AdditionalJobAttributes) job.Add(extra);

            if (options.Strict && approximations.Count > 0)
                throw new NotSupportedException("The printer cannot honour the print settings: " + string.Join("; ", approximations));
            return job;
        }

        /// <summary>The keyword when the printer lists it (or lists nothing); otherwise null, with a note.</summary>
        private static string? Listed(string? value, IReadOnlyList<string> supported, string name, IList<string> approximations)
        {
            if (value is null || supported.Count == 0 || IppPrinterCapabilities.Contains(supported, value)) return value;
            approximations.Add(name + " " + value + " is not listed by the printer; its default is used");
            return null;
        }

        /// <summary>What a built ticket sends for an attribute, or null: <c>sides</c>, <c>print-quality</c>, or a media-col member.</summary>
        internal static IppValue? Sent(IppAttributeGroup ticket, string name)
        {
            if (ticket[name] is IppAttribute direct && direct.Values.Count > 0) return direct.Values[0];
            if (ticket["media-col"] is IppAttribute col && col.Values.Count > 0 && col.Values[0].AsCollection()[name] is IppAttribute member
                && member.Values.Count > 0)
                return member.Values[0];
            return null;
        }

        private static void AddColorMode(PrintSettings settings, IppPrinterCapabilities capabilities, IppAttributeGroup job,
                                         IList<string> approximations)
        {
            string colorMode = settings.Color switch
            {
                ColorMode.Color => "color",
                ColorMode.Monochrome when IppPrinterCapabilities.Contains(capabilities.ColorModes, "bi-level") => "bi-level",
                _ => "monochrome"
            };
            if (capabilities.ColorModes.Count > 0 && !IppPrinterCapabilities.Contains(capabilities.ColorModes, colorMode))
            {
                approximations.Add(IppApproximations.ColorNote + colorMode + " not supported; using monochrome");
                colorMode = "monochrome";
            }
            job.Add("print-color-mode", IppValue.Keyword(colorMode));
        }

        private static void AddDocumentLayout(PrintSettings settings, IppPrinterCapabilities capabilities, IppAttributeGroup job,
                                              int? pageCount, IList<string> approximations)
        {
            if (settings.AutoRotate && settings.Orientation == PageOrientation.Portrait)
            {
                // Forcing portrait (3) stops the printer or CUPS turning landscape pages, so with AutoRotate the
                // orientation is left to the printer: "none" (7) when it lists it, otherwise no attribute at all.
                if (capabilities.Orientations.Contains(OrientationNone))
                    job.Add("orientation-requested", IppValue.Enum(OrientationNone));
            }
            else
            {
                job.Add("orientation-requested", IppValue.Enum(settings.Orientation switch
                {
                    PageOrientation.Landscape => 4,
                    PageOrientation.ReverseLandscape => 5,
                    PageOrientation.ReversePortrait => 6,
                    _ => 3
                }));
            }

            string canonical = settings.Pages.ToCanonicalString();
            if (canonical != "all")
            {
                IReadOnlyList<int>? pages = ResolvePages(settings.Pages, canonical, pageCount);
                if (pages is null)
                {
                    approximations.Add("page selection '" + canonical + "' needs the page count; all pages sent");
                }
                else if (pages.Count == 0)
                {
                    throw new InvalidOperationException("The page selection selects no pages.");
                }
                else
                {
                    var ranges = new List<IppValue>();
                    int start = pages[0], previous = pages[0];
                    for (int i = 1; i <= pages.Count; i++)
                    {
                        if (i < pages.Count && pages[i] == previous + 1)
                        {
                            previous = pages[i];
                            continue;
                        }
                        ranges.Add(IppValue.Range(start, previous));
                        if (i < pages.Count) start = previous = pages[i];
                    }
                    if (!capabilities.PageRangesSupported) approximations.Add("printer does not report page-ranges support");
                    job.Add(new IppAttribute("page-ranges", ranges));
                }
            }

            string? scaling = settings.Scale switch
            {
                ScaleMode.ActualSize => "none",
                ScaleMode.FitToPage => "fit",
                ScaleMode.ShrinkToFit => "auto-fit",
                _ => null
            };
            if (scaling is null)
            {
                approximations.Add("scale " + settings.Scale + " has no IPP equivalent; using fit");
                scaling = "fit";
            }
            if (capabilities.PrintScaling.Count > 0 && !IppPrinterCapabilities.Contains(capabilities.PrintScaling, scaling))
                approximations.Add("print-scaling " + scaling + " not supported by the printer");
            else
                job.Add("print-scaling", IppValue.Keyword(scaling));

            if (settings.Alignment != ContentAlignment.Center) approximations.Add("alignment " + settings.Alignment + " is chosen by the printer");
            // The printer lays out a document sent as it is, with its own margins: that is the default (Margins.None),
            // so only margins asked for explicitly are an approximation. AutoRotate is not one: the orientation is left
            // to the printer above, so it turns landscape pages itself, which is what AutoRotate asks for (D-436).
            if (settings.Margins != Margins.None) approximations.Add("margins are chosen by the printer");
        }

        /// <summary>
        /// The margins a raster job's pages are laid out with on this printer (D-456): <see cref="IppPrinterCapabilities.MarginsFor"/>
        /// for the paper, tray and media type, borderless only when <see cref="IppJobOptions.Borderless"/> is set and the
        /// printer can be asked for it. <see cref="IppPrinterTarget"/> uses this as the hard margins, and
        /// <see cref="Build"/> sends the same values, so the printer and the layout agree.
        /// </summary>
        public static IppMarginChoice LayoutMargins(PrintSettings settings, IppPrinterCapabilities capabilities, IppJobOptions? options)
        {
            if (settings is null) throw new ArgumentNullException(nameof(settings));
            if (capabilities is null) throw new ArgumentNullException(nameof(capabilities));
            options ??= new IppJobOptions();
            IppMarginChoice choice = capabilities.MarginsFor(settings.Paper, options.MediaSource, options.MediaType, options.Borderless);
            if (choice.IsBorderless && options.Borderless && !capabilities.SupportsMediaColMargins)
            {
                // The printer offers borderless media but a job cannot ask for it: lay out inside its edge.
                IppMarginChoice bordered = capabilities.MarginsFor(settings.Paper, options.MediaSource, options.MediaType);
                return new IppMarginChoice(bordered.Left, bordered.Top, bordered.Right, bordered.Bottom, bordered.Origin,
                                           "borderless printing cannot be requested from this printer (media-col margins not supported)");
            }
            return choice;
        }

        private static IppMarginChoice? SentMargins(PrintSettings settings, IppPrinterCapabilities capabilities, IppJobOptions options,
                                                    bool documentMode, IList<string> approximations)
        {
            IppMarginChoice choice = LayoutMargins(settings, capabilities, options);
            if (documentMode)
            {
                if (!options.Borderless) return null;
                if (choice.Note is not null) approximations.Add(choice.Note);
                return choice.IsBorderless ? choice : null;
            }
            if (choice.Note is not null) approximations.Add(choice.Note);
            return capabilities.SupportsMediaColMargins && choice.Origin != IppMarginOrigin.NotReported ? choice : null;
        }

        private static IReadOnlyList<int>? ResolvePages(PageSelection selection, string canonical, int? pageCount)
        {
            if (pageCount.HasValue) return selection.Resolve(pageCount.Value);
            // None picks nothing, with or without a page count (D-527): refused below, never sent as "all pages".
            if (canonical == "none") return Array.Empty<int>();
            // Without a page count only selections with explicit page numbers can be expressed.
            if (canonical.StartsWith("range:", StringComparison.Ordinal) || canonical.StartsWith("list:", StringComparison.Ordinal)
                || canonical.StartsWith("current:", StringComparison.Ordinal) || canonical.StartsWith("first:", StringComparison.Ordinal))
            {
                int max = 1;
                foreach (int p in selection.Resolve(MaxExplicitPage(canonical))) max = Math.Max(max, p);
                return selection.Resolve(max);
            }
            return null;
        }

        private static int MaxExplicitPage(string canonical)
        {
            int max = 1, number = 0;
            foreach (char c in canonical)
            {
                if (c >= '0' && c <= '9')
                {
                    number = Math.Min(1_000_000, number * 10 + (c - '0'));
                    max = Math.Max(max, number);
                }
                else
                {
                    number = 0;
                }
            }
            return max;
        }

        private static int HundredthsMm(double points) => (int)Math.Round(points / 72.0 * 2540.0);
    }
}

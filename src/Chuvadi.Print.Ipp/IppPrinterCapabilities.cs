using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Chuvadi.Print.Ipp
{
    /// <summary>How a printer expects the back side of a duplex sheet in PWG Raster (pwg-raster-document-sheet-back).</summary>
    public enum PwgSheetBack
    {
        Normal,
        Flipped,
        Rotated,
        ManualTumble
    }

    /// <summary>PWG 5101.1 self-describing media names ("iso_a4_210x297mm", "na_letter_8.5x11in").</summary>
    public static class PwgMediaNames
    {
        private static readonly (string Name, double WidthMm, double HeightMm)[] Known =
        {
            ("iso_a0_841x1189mm", 841, 1189), ("iso_a1_594x841mm", 594, 841), ("iso_a2_420x594mm", 420, 594),
            ("iso_a3_297x420mm", 297, 420), ("iso_a4_210x297mm", 210, 297), ("iso_a5_148x210mm", 148, 210),
            ("iso_a6_105x148mm", 105, 148), ("iso_b4_250x353mm", 250, 353), ("iso_b5_176x250mm", 176, 250),
            ("na_letter_8.5x11in", 215.9, 279.4), ("na_legal_8.5x14in", 215.9, 355.6), ("na_ledger_11x17in", 279.4, 431.8),
            ("na_executive_7.25x10.5in", 184.15, 266.7), ("na_invoice_5.5x8.5in", 139.7, 215.9)
        };

        /// <summary>Media tolerance for matching sizes: 1 mm.</summary>
        private const double ToleranceMm = 1.0;

        /// <summary>
        /// The media name for <paramref name="paper"/>: a name from <paramref name="supported"/> with the same size
        /// when there is one, else the standard PWG name, else a custom name "custom_WxHmm_WxHmm".
        /// </summary>
        public static string NameFor(PaperSize paper, IEnumerable<string>? supported = null)
        {
            double w = Math.Min(paper.WidthMillimetres, paper.HeightMillimetres);
            double h = Math.Max(paper.WidthMillimetres, paper.HeightMillimetres);
            if (supported is not null)
            {
                foreach (string name in supported)
                {
                    if (TryParseSize(name, out double sw, out double sh) && Same(w, h, sw, sh)) return name;
                }
            }
            foreach (var known in Known)
                if (Same(w, h, known.WidthMm, known.HeightMm)) return known.Name;
            string size = Mm(w) + "x" + Mm(h) + "mm";
            return "custom_" + size + "_" + size;
        }

        /// <summary>Reads the dimensions (portrait, millimetres) from a self-describing media name.</summary>
        public static bool TryParseSize(string name, out double widthMm, out double heightMm)
        {
            widthMm = heightMm = 0;
            if (string.IsNullOrEmpty(name) || name.StartsWith("custom_min", StringComparison.Ordinal)
                || name.StartsWith("custom_max", StringComparison.Ordinal))
                return false;
            int underscore = name.LastIndexOf('_');
            if (underscore < 0) return false;
            string dims = name.Substring(underscore + 1);
            double factor;
            if (dims.EndsWith("mm", StringComparison.Ordinal)) factor = 1.0;
            else if (dims.EndsWith("in", StringComparison.Ordinal)) factor = 25.4;
            else return false;
            string[] parts = dims.Substring(0, dims.Length - 2).Split('x');
            if (parts.Length != 2
                || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double a)
                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double b)
                || a <= 0 || b <= 0)
                return false;
            widthMm = Math.Min(a, b) * factor;
            heightMm = Math.Max(a, b) * factor;
            return true;
        }

        private static bool Same(double w1, double h1, double w2, double h2)
            => Math.Abs(w1 - w2) <= ToleranceMm && Math.Abs(h1 - h2) <= ToleranceMm;

        private static string Mm(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>What an IPP printer reports about itself (parsed from Get-Printer-Attributes).</summary>
    public sealed class IppPrinterCapabilities
    {
        public IppPrinterCapabilities(IppAttributeGroup printerAttributes)
        {
            Attributes = printerAttributes ?? throw new ArgumentNullException(nameof(printerAttributes));
            InvalidTextAttributes = printerAttributes.InvalidTextAttributes();
            MalformedAttributes = printerAttributes.MalformedAttributes();
            PrinterName = Text("printer-name");
            MakeAndModel = Text("printer-make-and-model");
            Info = Text("printer-info");
            Location = Text("printer-location");
            State = Int("printer-state") is int s ? (IppPrinterState)s : null;
            StateReasons = Strings("printer-state-reasons");
            IsAcceptingJobs = Attributes["printer-is-accepting-jobs"]?.Value.Value is bool b ? b : true;
            DocumentFormats = Strings("document-format-supported");
            Sides = Strings("sides-supported");
            Media = Strings("media-supported");
            MediaReady = Strings("media-ready");
            MediaSources = Strings("media-source-supported");
            MediaTypes = Strings("media-type-supported");
            ColorModes = Strings("print-color-mode-supported");
            MultipleDocumentHandling = Strings("multiple-document-handling-supported");
            PrintScaling = Strings("print-scaling-supported");
            PwgRasterTypes = Strings("pwg-raster-document-type-supported");
            PwgRasterSheetBack = ParseSheetBack(Text("pwg-raster-document-sheet-back"));
            PrintQualities = Ints("print-quality-supported");
            Orientations = Ints("orientation-requested-supported");
            OperationsSupported = Ints("operations-supported");
            PrinterResolutions = Resolutions("printer-resolution-supported");
            PwgRasterResolutions = Resolutions("pwg-raster-document-resolution-supported");
            MarginsLeft = Ints("media-left-margin-supported");
            MarginsRight = Ints("media-right-margin-supported");
            MarginsTop = Ints("media-top-margin-supported");
            MarginsBottom = Ints("media-bottom-margin-supported");
            PageRangesSupported = Attributes["page-ranges-supported"]?.Value.Value is true;
            MediaColMembers = Strings("media-col-supported");
            MediaColDatabase = MediaCols("media-col-database");
            MediaColReady = MediaCols("media-col-ready");
            MediaColDefault = Attributes["media-col-default"]?.Value.Value is IppCollection defaultCol ? new IppMediaColEntry(defaultCol) : null;

            IppAttribute? copies = Attributes["copies-supported"];
            MaxCopies = copies?.Value.Value is IppRange range ? Math.Max(1, range.Upper) : 1;

            DefaultMedia = Text("media-default");
            DefaultMediaSize = MediaColDefaultSize();
            DefaultSides = Text("sides-default");
            DefaultColorMode = Text("print-color-mode-default");
            DefaultCopies = Int("copies-default") is int dc && dc >= 1 ? dc : null;
        }

        /// <summary>Every printer attribute as received, for anything not surfaced below.</summary>
        public IppAttributeGroup Attributes { get; }

        /// <summary>
        /// The printer attributes holding a value whose bytes aren't valid text (collection members as
        /// "attribute.member"), as <see cref="IppAttributeGroup.InvalidTextAttributes"/> (1.0.0, D-625). Those values are
        /// left out of the string properties and lists here, never replaced; their exact bytes stay in
        /// <see cref="Attributes"/>.
        /// </summary>
        public IReadOnlyList<string> InvalidTextAttributes { get; }

        /// <summary>
        /// The printer's attributes holding a value that isn't a valid encoding of its type (invalid text, a boolean other
        /// than 0 or 1, a dateTime out of range), as <see cref="IppAttributeGroup.MalformedAttributes"/> (1.0.0, D-663).
        /// Those values are left out of the typed properties here, as if the printer had not sent them.
        /// </summary>
        public IReadOnlyList<string> MalformedAttributes { get; }

        public string? PrinterName { get; }
        public string? MakeAndModel { get; }
        public string? Info { get; }
        public string? Location { get; }
        public IppPrinterState? State { get; }
        public IReadOnlyList<string> StateReasons { get; }
        public bool IsAcceptingJobs { get; }
        public IReadOnlyList<string> DocumentFormats { get; }
        public IReadOnlyList<string> Sides { get; }
        public IReadOnlyList<string> Media { get; }
        public IReadOnlyList<string> MediaReady { get; }
        public IReadOnlyList<string> MediaSources { get; }
        public IReadOnlyList<string> MediaTypes { get; }
        public IReadOnlyList<string> ColorModes { get; }
        public IReadOnlyList<string> MultipleDocumentHandling { get; }
        public IReadOnlyList<string> PrintScaling { get; }
        public IReadOnlyList<string> PwgRasterTypes { get; }
        public PwgSheetBack PwgRasterSheetBack { get; }
        public IReadOnlyList<int> PrintQualities { get; }
        public IReadOnlyList<int> Orientations { get; }
        public IReadOnlyList<int> OperationsSupported { get; }
        public IReadOnlyList<IppResolution> PrinterResolutions { get; }
        public IReadOnlyList<IppResolution> PwgRasterResolutions { get; }

        /// <summary>Supported margins in hundredths of a millimetre.</summary>
        public IReadOnlyList<int> MarginsLeft { get; }
        public IReadOnlyList<int> MarginsRight { get; }
        public IReadOnlyList<int> MarginsTop { get; }
        public IReadOnlyList<int> MarginsBottom { get; }

        public bool PageRangesSupported { get; }
        public int MaxCopies { get; }

        /// <summary>The printer's default media name (<c>media-default</c>), e.g. "iso_a4_210x297mm"; null when not reported.</summary>
        public string? DefaultMedia { get; }

        /// <summary>
        /// The default media size from <c>media-col-default</c> (its <c>media-size</c>), portrait; null when not reported.
        /// </summary>
        public PaperSize? DefaultMediaSize { get; }

        /// <summary>The printer's default <c>sides</c> (<c>sides-default</c>), e.g. "one-sided"; null when not reported.</summary>
        public string? DefaultSides { get; }

        /// <summary>The printer's default <c>print-color-mode</c> (<c>print-color-mode-default</c>); null when not reported.</summary>
        public string? DefaultColorMode { get; }

        /// <summary>The printer's default number of copies (<c>copies-default</c>); null when not reported.</summary>
        public int? DefaultCopies { get; }

        /// <summary>
        /// The default paper size: the size in <see cref="DefaultMedia"/> when it names one, otherwise
        /// <see cref="DefaultMediaSize"/>; null when the printer reports neither.
        /// </summary>
        public PaperSize? DefaultPaper
        {
            get
            {
                if (DefaultMedia is not null && PwgMediaNames.TryParseSize(DefaultMedia, out double w, out double h))
                    return PaperSize.FromMillimetres(w, h, DefaultMedia);
                return DefaultMediaSize;
            }
        }

        /// <summary>The default one- or two-sided printing (<see cref="DefaultSides"/>); null when not reported or unknown.</summary>
        public Duplex? DefaultDuplex => DefaultSides switch
        {
            "one-sided" => Duplex.Simplex,
            "two-sided-long-edge" => Duplex.Vertical,
            "two-sided-short-edge" => Duplex.Horizontal,
            _ => null
        };

        /// <summary>
        /// The default colour mode (<see cref="DefaultColorMode"/>): "color" is colour, "monochrome" grey and "bi-level"
        /// black and white. Null when not reported, or for "auto" and other values, which say nothing about the pages.
        /// </summary>
        public ColorMode? DefaultColor => DefaultColorMode switch
        {
            "color" => ColorMode.Color,
            "monochrome" => ColorMode.Grayscale,
            "bi-level" => ColorMode.Monochrome,
            _ => null
        };

        public bool SupportsFormat(string mimeType) => Contains(DocumentFormats, mimeType);
        public bool SupportsDuplex => Contains(Sides, "two-sided-long-edge") || Contains(Sides, "two-sided-short-edge");
        public bool SupportsColor => Contains(ColorModes, "color");
        public bool SupportsCollatedCopies => Contains(MultipleDocumentHandling, "separate-documents-collated-copies");
        public bool SupportsUncollatedCopies => Contains(MultipleDocumentHandling, "separate-documents-uncollated-copies");

        /// <summary>
        /// The smallest value of each <c>media-*-margin-supported</c> list, in points. A printer that can print borderless
        /// lists 0, so this is 0 on such a printer even though ordinary jobs print with an unprintable edge: it is not the
        /// edge to lay pages out with. Chuvadi lays out with <see cref="MarginsFor"/> (D-456).
        /// </summary>
        public Margins MinimumMargins => new(Min(MarginsLeft), Min(MarginsTop), Min(MarginsRight), Min(MarginsBottom));

        /// <summary>The <c>media-col</c> members the printer accepts in a job (<c>media-col-supported</c>).</summary>
        public IReadOnlyList<string> MediaColMembers { get; }

        /// <summary>
        /// True when a job can ask for its margins: <see cref="MediaColMembers"/> lists all four <c>media-*-margin</c>
        /// members.
        /// </summary>
        public bool SupportsMediaColMargins => Contains(MediaColMembers, "media-left-margin") && Contains(MediaColMembers, "media-right-margin")
                                               && Contains(MediaColMembers, "media-top-margin") && Contains(MediaColMembers, "media-bottom-margin");

        /// <summary>Every media the printer supports, with its margins (<c>media-col-database</c>); empty when not reported.</summary>
        public IReadOnlyList<IppMediaColEntry> MediaColDatabase { get; }

        /// <summary>The media loaded now, with its margins (<c>media-col-ready</c>); empty when not reported.</summary>
        public IReadOnlyList<IppMediaColEntry> MediaColReady { get; }

        /// <summary>The media a job gets when it does not say (<c>media-col-default</c>); null when not reported.</summary>
        public IppMediaColEntry? MediaColDefault { get; }

        /// <summary>
        /// True when <see cref="StateReasons"/> say the printer stays out of service until someone acts on it:
        /// "paused", "moving-to-paused", "shutdown" or "deactivated" (with or without a "-report", "-warning" or "-error"
        /// suffix). A printer that is not accepting jobs for any other reason, for example while it finishes a job, is
        /// worth waiting for (D-456).
        /// </summary>
        public bool RequiresOperator
        {
            get
            {
                foreach (string reason in StateReasons)
                {
                    string r = reason;
                    foreach (string suffix in new[] { "-report", "-warning", "-error" })
                        if (r.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) { r = r.Substring(0, r.Length - suffix.Length); break; }
                    if (r.Equals("paused", StringComparison.OrdinalIgnoreCase) || r.Equals("moving-to-paused", StringComparison.OrdinalIgnoreCase)
                        || r.Equals("shutdown", StringComparison.OrdinalIgnoreCase) || r.Equals("deactivated", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
        }

        /// <summary>
        /// The margins to print <paramref name="paper"/> with (D-456), from what the printer reports, in this order:
        /// <list type="number">
        /// <item>the <see cref="MediaColReady"/> entries, then the <see cref="MediaColDatabase"/> entries, for the paper
        /// (within 1 mm) and for <paramref name="source"/> and <paramref name="type"/> when given. Bordered entries are
        /// used, taking the largest value of each edge among them, so no matching media clips;</item>
        /// <item>the margins of <see cref="MediaColDefault"/>, when it reports bordered margins;</item>
        /// <item>the smallest non-zero value of each <c>media-*-margin-supported</c> list (0 when a list holds only 0;
        /// then <see cref="IppMarginChoice.Note"/> says the edges may be clipped);</item>
        /// <item>0 on every edge when the printer reports no margins at all.</item>
        /// </list>
        /// With <paramref name="borderless"/> the choice is 0 on every edge when a matching entry is borderless (or, when
        /// the printer reports no media entries, when every <c>media-*-margin-supported</c> list holds 0); otherwise it is
        /// the bordered choice above, with a note that borderless printing is not offered.
        /// </summary>
        public IppMarginChoice MarginsFor(PaperSize paper, string? source = null, string? type = null, bool borderless = false)
        {
            double w = Math.Min(paper.WidthMillimetres, paper.HeightMillimetres);
            double h = Math.Max(paper.WidthMillimetres, paper.HeightMillimetres);
            List<IppMediaColEntry> ready = Matching(MediaColReady, w, h, source, type);
            List<IppMediaColEntry> database = Matching(MediaColDatabase, w, h, source, type);

            if (borderless)
            {
                if (ready.Exists(e => e.IsBorderless)) return new IppMarginChoice(0, 0, 0, 0, IppMarginOrigin.MediaReady, null);
                if (database.Exists(e => e.IsBorderless)) return new IppMarginChoice(0, 0, 0, 0, IppMarginOrigin.MediaDatabase, null);
                if (ready.Count == 0 && database.Count == 0 && ListsZero(MarginsLeft) && ListsZero(MarginsTop)
                    && ListsZero(MarginsRight) && ListsZero(MarginsBottom))
                    return new IppMarginChoice(0, 0, 0, 0, IppMarginOrigin.SupportedValues, null);
                IppMarginChoice bordered = Bordered(ready, database);
                return new IppMarginChoice(bordered.Left, bordered.Top, bordered.Right, bordered.Bottom, bordered.Origin,
                                           "borderless printing is not offered for this media; printing with the printer's edge");
            }
            return Bordered(ready, database);
        }

        private IppMarginChoice Bordered(List<IppMediaColEntry> ready, List<IppMediaColEntry> database)
        {
            if (Widest(ready, IppMarginOrigin.MediaReady) is IppMarginChoice fromReady) return fromReady;
            if (Widest(database, IppMarginOrigin.MediaDatabase) is IppMarginChoice fromDatabase) return fromDatabase;
            if (MediaColDefault is { HasMargins: true, IsBorderless: false } d)
                return new IppMarginChoice(d.LeftMargin!.Value, d.TopMargin!.Value, d.RightMargin!.Value, d.BottomMargin!.Value,
                                           IppMarginOrigin.MediaDefault, null);
            if (MarginsLeft.Count == 0 && MarginsTop.Count == 0 && MarginsRight.Count == 0 && MarginsBottom.Count == 0)
                return new IppMarginChoice(0, 0, 0, 0, IppMarginOrigin.NotReported, null);
            int left = SmallestNonZero(MarginsLeft), top = SmallestNonZero(MarginsTop);
            int right = SmallestNonZero(MarginsRight), bottom = SmallestNonZero(MarginsBottom);
            string? note = left == 0 && top == 0 && right == 0 && bottom == 0
                ? "the printer reports no bordered margins; the page may be clipped at its edges"
                : null;
            return new IppMarginChoice(left, top, right, bottom, IppMarginOrigin.SupportedValues, note);
        }

        private static IppMarginChoice? Widest(List<IppMediaColEntry> entries, IppMarginOrigin origin)
        {
            int left = 0, top = 0, right = 0, bottom = 0;
            bool any = false;
            foreach (IppMediaColEntry e in entries)
            {
                if (e.IsBorderless) continue;
                any = true;
                left = Math.Max(left, e.LeftMargin!.Value);
                top = Math.Max(top, e.TopMargin!.Value);
                right = Math.Max(right, e.RightMargin!.Value);
                bottom = Math.Max(bottom, e.BottomMargin!.Value);
            }
            return any ? new IppMarginChoice(left, top, right, bottom, origin, null) : null;
        }

        private static List<IppMediaColEntry> Matching(IReadOnlyList<IppMediaColEntry> entries, double w, double h, string? source, string? type)
        {
            var list = new List<IppMediaColEntry>();
            foreach (IppMediaColEntry e in entries)
                if (e.HasMargins && e.Matches(w, h, source, type)) list.Add(e);
            return list;
        }

        private static bool ListsZero(IReadOnlyList<int> values) => values.Contains(0);

        private static int SmallestNonZero(IReadOnlyList<int> hundredthsMm)
        {
            int min = int.MaxValue;
            foreach (int v in hundredthsMm) if (v > 0 && v < min) min = v;
            return min == int.MaxValue ? 0 : min;
        }

        private IReadOnlyList<IppMediaColEntry> MediaCols(string name)
        {
            var list = new List<IppMediaColEntry>();
            IppAttribute? a = Attributes[name];
            if (a is null) return list;
            foreach (IppValue v in a.Values) if (v.Value is IppCollection c) list.Add(new IppMediaColEntry(c));
            return list;
        }

        internal static bool Contains(IReadOnlyList<string> list, string value)
        {
            foreach (string s in list) if (string.Equals(s, value, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static double Min(IReadOnlyList<int> hundredthsMm)
        {
            if (hundredthsMm.Count == 0) return 0;
            int min = int.MaxValue;
            foreach (int v in hundredthsMm) if (v >= 0 && v < min) min = v;
            return min == int.MaxValue ? 0 : min / 100.0 / 25.4 * 72.0;
        }

        private static PwgSheetBack ParseSheetBack(string? value) => value switch
        {
            "flipped" => PwgSheetBack.Flipped,
            "rotated" => PwgSheetBack.Rotated,
            "manual-tumble" => PwgSheetBack.ManualTumble,
            _ => PwgSheetBack.Normal
        };

        private string? Text(string name)
        {
            IppValue? v = Attributes[name]?.Value;
            return v is null || v.IsOutOfBand ? null : v.Value is string or IppStringWithLanguage ? v.AsString() : null;
        }

        private int? Int(string name) => Attributes[name]?.Value.Value is int i ? i : null;

        private PaperSize? MediaColDefaultSize()
        {
            if (Attributes["media-col-default"]?.Value.Value is not IppCollection col) return null;
            if (col["media-size"]?.Value.Value is not IppCollection size) return null;
            if (size["x-dimension"]?.Value.Value is not int x || size["y-dimension"]?.Value.Value is not int y || x <= 0 || y <= 0)
                return null;
            return PaperSize.FromMillimetres(Math.Min(x, y) / 100.0, Math.Max(x, y) / 100.0);
        }

        private IReadOnlyList<string> Strings(string name)
        {
            var list = new List<string>();
            IppAttribute? a = Attributes[name];
            if (a is null) return list;
            foreach (IppValue v in a.Values)
                if (v.Value is string or IppStringWithLanguage) list.Add(v.AsString());
            return list;
        }

        private IReadOnlyList<int> Ints(string name)
        {
            var list = new List<int>();
            IppAttribute? a = Attributes[name];
            if (a is null) return list;
            foreach (IppValue v in a.Values) if (v.Value is int i) list.Add(i);
            return list;
        }

        private IReadOnlyList<IppResolution> Resolutions(string name)
        {
            var list = new List<IppResolution>();
            IppAttribute? a = Attributes[name];
            if (a is null) return list;
            foreach (IppValue v in a.Values) if (v.Value is IppResolution r) list.Add(r);
            return list;
        }
    }
}

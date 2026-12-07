using System;
using System.Collections.Generic;
using System.Globalization;

namespace Chuvadi.Print.Ipp
{
    /// <summary>
    /// One <c>media-col</c> value a printer reports: an entry of <c>media-col-database</c> or <c>media-col-ready</c>, or
    /// <c>media-col-default</c> (PWG 5100.7). Sizes and margins are in hundredths of a millimetre, as IPP sends them.
    /// </summary>
    public sealed class IppMediaColEntry
    {
        internal IppMediaColEntry(IppCollection collection)
        {
            Collection = collection ?? throw new ArgumentNullException(nameof(collection));
            if (collection["media-size"]?.Value.Value is IppCollection size
                && size["x-dimension"]?.Value.Value is int x && size["y-dimension"]?.Value.Value is int y && x > 0 && y > 0)
            {
                WidthMillimetres = Math.Min(x, y) / 100.0;
                HeightMillimetres = Math.Max(x, y) / 100.0;
            }
            HasSize = collection["media-size"] is not null;
            SizeName = Keyword(collection, "media-size-name");
            Source = Keyword(collection, "media-source");
            Type = Keyword(collection, "media-type");
            LeftMargin = Margin(collection, "media-left-margin");
            RightMargin = Margin(collection, "media-right-margin");
            TopMargin = Margin(collection, "media-top-margin");
            BottomMargin = Margin(collection, "media-bottom-margin");
        }

        /// <summary>The collection as received, for members not surfaced here.</summary>
        public IppCollection Collection { get; }

        /// <summary>The width (the shorter side) in millimetres; null when the entry has no single size (a custom range).</summary>
        public double? WidthMillimetres { get; }

        /// <summary>The height (the longer side) in millimetres; null when the entry has no single size.</summary>
        public double? HeightMillimetres { get; }

        /// <summary><c>media-size-name</c>, e.g. "iso_a4_210x297mm"; null when not reported.</summary>
        public string? SizeName { get; }

        /// <summary><c>media-source</c> (tray), e.g. "main", "manual"; null when not reported (any tray).</summary>
        public string? Source { get; }

        /// <summary><c>media-type</c>, e.g. "stationery", "photographic-glossy"; null when not reported (any type).</summary>
        public string? Type { get; }

        /// <summary><c>media-left-margin</c> in hundredths of a millimetre; null when not reported.</summary>
        public int? LeftMargin { get; }

        /// <summary><c>media-right-margin</c> in hundredths of a millimetre; null when not reported.</summary>
        public int? RightMargin { get; }

        /// <summary><c>media-top-margin</c> in hundredths of a millimetre; null when not reported.</summary>
        public int? TopMargin { get; }

        /// <summary><c>media-bottom-margin</c> in hundredths of a millimetre; null when not reported.</summary>
        public int? BottomMargin { get; }

        /// <summary>True when all four margins are reported.</summary>
        public bool HasMargins => LeftMargin.HasValue && RightMargin.HasValue && TopMargin.HasValue && BottomMargin.HasValue;

        /// <summary>True when all four margins are reported and all are 0: this entry is borderless (full-bleed) media.</summary>
        public bool IsBorderless => HasMargins && LeftMargin == 0 && RightMargin == 0 && TopMargin == 0 && BottomMargin == 0;

        internal bool HasSize { get; }

        /// <summary>
        /// True when this entry is for paper of <paramref name="widthMm"/> by <paramref name="heightMm"/> (portrait, within
        /// 1 mm), and for the tray and media type asked for. An entry that names no size, tray or type matches any.
        /// </summary>
        internal bool Matches(double widthMm, double heightMm, string? source, string? type)
        {
            if (WidthMillimetres is double w && HeightMillimetres is double h)
            {
                if (Math.Abs(w - widthMm) > 1.0 || Math.Abs(h - heightMm) > 1.0) return false;
            }
            else if (SizeName is not null && PwgMediaNames.TryParseSize(SizeName, out double nw, out double nh))
            {
                if (Math.Abs(nw - widthMm) > 1.0 || Math.Abs(nh - heightMm) > 1.0) return false;
            }
            else if (HasSize)
            {
                return false; // a size range (custom media) is not a margin entry for a fixed paper
            }
            if (source is not null && Source is not null && !string.Equals(source, Source, StringComparison.OrdinalIgnoreCase)) return false;
            if (type is not null && Type is not null && !string.Equals(type, Type, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        public override string ToString()
        {
            var parts = new List<string>();
            if (SizeName is not null) parts.Add(SizeName);
            else if (WidthMillimetres is double w && HeightMillimetres is double h)
                parts.Add(w.ToString("0.##", CultureInfo.InvariantCulture) + "x" + h.ToString("0.##", CultureInfo.InvariantCulture) + "mm");
            if (Source is not null) parts.Add("source " + Source);
            if (Type is not null) parts.Add("type " + Type);
            parts.Add(HasMargins
                ? "margins " + IppMarginChoice.Describe(LeftMargin!.Value, TopMargin!.Value, RightMargin!.Value, BottomMargin!.Value)
                : "no margins");
            return string.Join(", ", parts);
        }

        private static string? Keyword(IppCollection collection, string name)
        {
            IppValue? v = collection[name]?.Value;
            return v is null || v.IsOutOfBand ? null : v.Value is string or IppStringWithLanguage ? v.AsString() : null;
        }

        private static int? Margin(IppCollection collection, string name)
            => collection[name]?.Value.Value is int i && i >= 0 ? i : null;
    }

    /// <summary>Where the margins in an <see cref="IppMarginChoice"/> came from.</summary>
    public enum IppMarginOrigin
    {
        /// <summary>The printer reports no margins at all: 0 on every edge.</summary>
        NotReported,

        /// <summary>The <c>media-*-margin-supported</c> lists (the smallest non-zero value of each, or 0 when only 0 is listed).</summary>
        SupportedValues,

        /// <summary>The margins of <c>media-col-default</c>, the media the printer uses when a job does not say.</summary>
        MediaDefault,

        /// <summary>The <c>media-col-database</c> entries for the paper (and tray and media type, when set).</summary>
        MediaDatabase,

        /// <summary>The <c>media-col-ready</c> entries (loaded media) for the paper (and tray and media type, when set).</summary>
        MediaReady
    }

    /// <summary>
    /// The margins (the printer's unprintable edge) for one paper, tray and media type, chosen from what the printer
    /// reports (D-456): see <see cref="IppPrinterCapabilities.MarginsFor"/>. Values are in hundredths of a millimetre, as
    /// IPP sends them; <see cref="Margins"/> gives them in points.
    /// </summary>
    public sealed class IppMarginChoice
    {
        internal IppMarginChoice(int left, int top, int right, int bottom, IppMarginOrigin origin, string? note)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
            Origin = origin;
            Note = note;
        }

        public int Left { get; }
        public int Top { get; }
        public int Right { get; }
        public int Bottom { get; }

        /// <summary>Where the values came from.</summary>
        public IppMarginOrigin Origin { get; }

        /// <summary>True when all four margins are 0 (borderless).</summary>
        public bool IsBorderless => Left == 0 && Top == 0 && Right == 0 && Bottom == 0;

        /// <summary>
        /// Why the choice is not what was asked for, or why the edges may be clipped; null when there is nothing to say.
        /// Printing lists it as an approximation (and refuses it when <see cref="IppJobOptions.Strict"/> is set).
        /// </summary>
        public string? Note { get; }

        /// <summary>The margins in points (left, top, right, bottom of the portrait sheet).</summary>
        public Margins Margins => new(Points(Left), Points(Top), Points(Right), Points(Bottom));

        public override string ToString() => Describe(Left, Top, Right, Bottom) + " (" + Origin + ")";

        internal static string Describe(int left, int top, int right, int bottom)
            => "left " + Mm(left) + ", top " + Mm(top) + ", right " + Mm(right) + ", bottom " + Mm(bottom) + " mm";

        private static string Mm(int hundredths) => (hundredths / 100.0).ToString("0.##", CultureInfo.InvariantCulture);

        private static double Points(int hundredthsMm) => hundredthsMm / 100.0 / 25.4 * 72.0;
    }
}

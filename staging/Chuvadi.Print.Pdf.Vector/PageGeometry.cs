using System;
using Chuvadi.Pdf.Documents;

namespace Chuvadi.Print.Pdf.Vector
{
    /// <summary>
    /// Page size and placement, by Chuvadi.Print.Pdf.Raster's rules (its <c>PrintedArea</c>, <c>Upright</c> and
    /// <c>PageRotate</c>), so both routes print the same area at the same size (V-3, V-5, V-6).
    /// </summary>
    internal static class PageGeometry
    {
        public static PdfPage PageOf(PdfDocument document, int pageNumber)
        {
            if (pageNumber < 1 || pageNumber > document.PageCount)
            {
                throw new ArgumentOutOfRangeException(nameof(pageNumber), pageNumber,
                    "Page " + pageNumber + " is outside 1.." + document.PageCount + ".");
            }

            return document.Pages[pageNumber - 1];
        }

        /// <summary>The printed area of a page in PDF user space: <paramref name="box"/> clipped to the media box.</summary>
        public static (double X1, double Y1, double X2, double Y2) PrintedArea(PdfPage page, PdfPageBox box)
        {
            (double mx1, double my1, double mx2, double my2) = Normal(page.MediaBox);
            if (!(mx2 - mx1 > 0) || !(my2 - my1 > 0))
            {
                throw new InvalidOperationException("Page " + page.PageNumber + " has an empty media box.");
            }

            if (box == PdfPageBox.MediaBox)
            {
                return (mx1, my1, mx2, my2);
            }

            PdfRectangle chosen = box switch
            {
                PdfPageBox.BleedBox => page.BleedBox,
                PdfPageBox.TrimBox => page.TrimBox,
                PdfPageBox.ArtBox => page.ArtBox,
                _ => page.CropBox
            };
            (double cx1, double cy1, double cx2, double cy2) = Normal(chosen);
            double x1 = Math.Max(mx1, cx1), y1 = Math.Max(my1, cy1), x2 = Math.Min(mx2, cx2), y2 = Math.Min(my2, cy2);

            // A box that does not overlap the media box (malformed) falls back to the media box, as viewers do.
            return x2 - x1 > 0 && y2 - y1 > 0 ? (x1, y1, x2, y2) : (mx1, my1, mx2, my2);
        }

        public static PageDimensions Upright(PdfPage page, PdfPageBox box)
        {
            (double x1, double y1, double x2, double y2) = PrintedArea(page, box);
            double width = x2 - x1;
            double height = y2 - y1;
            int rotate = PageRotate(page);
            return rotate is 90 or 270 ? new PageDimensions(height, width) : new PageDimensions(width, height);
        }

        /// <summary>The page's <c>/Rotate</c> as the raster route applies it: the nearest lower multiple of 90, in 0..270.</summary>
        public static int PageRotate(PdfPage page)
        {
            int rotate = page.Rotate - (page.Rotate % 90);
            return ((rotate % 360) + 360) % 360;
        }

        /// <summary>
        /// PDF user space to vector page space (V-6): the printed area's top-left corner to the origin, y down, then the
        /// page turned clockwise by its <c>/Rotate</c>, in the same matrix form as <see cref="VectorLayout.PageToSheet"/>.
        /// Nothing is rounded.
        /// </summary>
        public static VectorMatrix PageMatrix(PdfPage page, PdfPageBox box)
        {
            (double x1, double y1, double x2, double y2) = PrintedArea(page, box);
            double w = x2 - x1, h = y2 - y1;
            var flip = new VectorMatrix(1, 0, 0, -1, -x1, y2);
            VectorMatrix turn = PageRotate(page) switch
            {
                90 => new VectorMatrix(0, 1, -1, 0, h, 0),     // (x, y) -> (H - y, x)
                180 => new VectorMatrix(-1, 0, 0, -1, w, h),   // (x, y) -> (W - x, H - y)
                270 => new VectorMatrix(0, -1, 1, 0, 0, w),    // (x, y) -> (y, W - x)
                _ => VectorMatrix.Identity
            };
            return VectorMatrix.Multiply(flip, turn);
        }

        private static (double X1, double Y1, double X2, double Y2) Normal(PdfRectangle r)
            => (Math.Min(r.X1, r.X2), Math.Min(r.Y1, r.Y2), Math.Max(r.X1, r.X2), Math.Max(r.Y1, r.Y2));
    }
}

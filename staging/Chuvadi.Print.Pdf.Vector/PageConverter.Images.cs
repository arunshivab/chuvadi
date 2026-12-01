using System;
using System.Collections.Generic;
using System.IO;
using Chuvadi.Pdf.Rendering;
using Chuvadi.Pdf.Rendering.DisplayList;

namespace Chuvadi.Print.Pdf.Vector
{
    /// <summary>
    /// Images (V-13, D-391, D-419 2(iii)): the pixels come from Chuvadi.Pdf's <see cref="ImageDecoding.Decode"/>, the
    /// decoder the raster route paints with, so both routes print the same pixels.
    /// </summary>
    internal sealed partial class PageConverter
    {
        // The vector image's top row is at y = 0 of its unit square; a PDF image's first row is at y = 1.
        private static readonly VectorMatrix ImageFlip = new VectorMatrix(1, 0, 0, -1, 0, 1);

        private void ImageElement(ImageOp op, Look look, List<VectorElement> made)
        {
            AffineMatrix t = op.Transform;
            double det = (t.A * t.D) - (t.B * t.C);
            if (det == 0 || !double.IsFinite(det)) return; // a singular placement paints nothing

            if (op.IccProfileStream is not null) Note(IccNote);
            // A stencil mask paints its fill colour, so the same XObject can give different pixels: not shared.
            object? key = op.IsStencilMask ? null : op.Source;
            if (key is null || !_shared.Images.TryGetValue(key, out VectorImage? image))
            {
                DecodedImage decoded = ImageDecoding.Decode(op);
                if (decoded.Pixels is null)
                {
                    // The raster route leaves it out too, so both routes print the same page (D-419 2(iii)).
                    Note(ImageLeftOutNote);
                    return;
                }
                image = Encode(op, decoded);
                if (key is not null) _shared.Images[key] = image;
            }

            made.Add(new VectorImageElement(image)
            {
                Transform = VectorMatrix.Multiply(ImageFlip, Matrix(t)),
                Opacity = Unit(look.Fill),
            });
        }

        /// <summary>A plain JPEG passes through unchanged; everything else becomes a PNG in the smallest layout that holds it.</summary>
        internal static VectorImage Encode(ImageOp op, DecodedImage decoded)
        {
            if (decoded.CanPassThroughJpeg)
            {
                try
                {
                    return VectorImage.FromJpeg(op.PixelData);
                }
                catch (InvalidDataException)
                {
                    // Not a JPEG the vector model can read: fall back to the decoded pixels.
                }
            }

            byte[] rgba = decoded.Pixels!;
            int pixels = decoded.Width * decoded.Height;
            bool gray = true;
            for (int i = 0; i < pixels && gray; i++)
            {
                int o = i * 4;
                gray = rgba[o] == rgba[o + 1] && rgba[o] == rgba[o + 2];
            }
            bool alpha = decoded.HasAlpha;

            VectorPixelFormat format = (gray, alpha) switch
            {
                (true, false) => VectorPixelFormat.Gray8,
                (true, true) => VectorPixelFormat.GrayAlpha16,
                (false, false) => VectorPixelFormat.Rgb24,
                _ => VectorPixelFormat.Rgba32
            };
            int channels = format switch { VectorPixelFormat.Gray8 => 1, VectorPixelFormat.GrayAlpha16 => 2, VectorPixelFormat.Rgb24 => 3, _ => 4 };
            byte[] packed = channels == 4 ? rgba : new byte[(long)pixels * channels];
            if (channels != 4)
            {
                for (int i = 0; i < pixels; i++)
                {
                    int o = i * 4, p = i * channels;
                    switch (format)
                    {
                        case VectorPixelFormat.Gray8:
                            packed[p] = rgba[o];
                            break;
                        case VectorPixelFormat.GrayAlpha16:
                            packed[p] = rgba[o];
                            packed[p + 1] = rgba[o + 3];
                            break;
                        default:
                            packed[p] = rgba[o];
                            packed[p + 1] = rgba[o + 1];
                            packed[p + 2] = rgba[o + 2];
                            break;
                    }
                }
            }
            return VectorImage.FromPixels(decoded.Width, decoded.Height, format, packed);
        }
    }
}

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using static Chuvadi.Print.Pdf.Vector.Tests.TestPdf;

namespace Chuvadi.Print.Pdf.Vector.Tests;

/// <summary>
/// Writes a <see cref="VectorPage"/> back out as a PDF (test only), so a converted page can be rendered by the same
/// raster renderer as the original and the two compared pixel by pixel. Groups that need compositing become
/// transparency-group forms, soft masks become /SMask, gradients become shadings painted with sh, glyph runs use the
/// embedded font with Identity-H, and images become image XObjects.
/// </summary>
public sealed class VectorPdf
{
    private const string Box = "[-100000 -100000 100000 100000]";
    private readonly TestPdf _pdf = new();
    private readonly int _resources;
    private readonly Dictionary<string, string> _xobjects = new();
    private readonly Dictionary<string, string> _states = new();
    private readonly Dictionary<string, string> _shadings = new();
    private readonly Dictionary<string, string> _fonts = new();
    private readonly Dictionary<VectorFont, string> _fontNames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<VectorImage, string> _imageNames = new(ReferenceEqualityComparer.Instance);
    private int _next;

    private VectorPdf()
    {
        _resources = _pdf.Reserve();
    }

    public static byte[] Write(VectorPage page)
    {
        var w = new VectorPdf();
        var s = new StringBuilder();
        s.Append("1 0 0 -1 0 ").Append(N(page.Height)).Append(" cm\n");
        foreach (VectorElement e in page.Elements) w.Element(e, s);
        int content = w._pdf.Stream("", s.ToString());
        int pageId = w._pdf.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + N(page.Width) + " " + N(page.Height) + "] /Resources " +
                                w._resources + " 0 R /Contents " + content + " 0 R >>");
        w._pdf.Set(w._resources, "<< " + Dict("XObject", w._xobjects) + Dict("ExtGState", w._states) + Dict("Shading", w._shadings) +
                                 Dict("Font", w._fonts) + " >>");
        w._pdf.AddPageObject(pageId);
        return w._pdf.ToArray();
    }

    private static string Dict(string key, Dictionary<string, string> d)
        => d.Count == 0 ? "" : "/" + key + " << " + string.Join(" ", d.Select(kv => "/" + kv.Key + " " + kv.Value)) + " >> ";

    private string Name(string prefix) => prefix + (++_next);

    private string State(double fill, double stroke, string? softMask = null)
    {
        string name = Name("G");
        _states[name] = "<< /ca " + N(fill) + " /CA " + N(stroke) + (softMask is null ? "" : " /SMask " + softMask) + " >>";
        return name;
    }

    private void Element(VectorElement e, StringBuilder s)
    {
        s.Append("q\n");
        if (!e.Transform.IsIdentity) s.Append(Matrix(e.Transform)).Append(" cm\n");
        if (e.Clip is VectorGeometry clip)
        {
            Path(clip, s);
            s.Append(clip.FillRule == VectorFillRule.EvenOdd ? "W* n\n" : "W n\n");
        }

        bool form = e.Opacity < 1 || e is VectorGroup { SoftMask: not null } or VectorGroup { Isolated: true } or VectorGroup { Knockout: true };
        if (form)
        {
            var inner = new StringBuilder();
            Body(e, inner);
            var group = e as VectorGroup;
            string groupDict = "/Group << /S /Transparency /CS /DeviceRGB" + (group?.Isolated == true ? " /I true" : "") +
                               (group?.Knockout == true ? " /K true" : "") + " >>";
            int id = _pdf.Stream("/Type /XObject /Subtype /Form /BBox " + Box + " /Resources " + _resources + " 0 R " + groupDict, inner.ToString());
            string x = Name("X");
            _xobjects[x] = id + " 0 R";
            string? mask = group?.SoftMask is VectorSoftMask m ? SoftMask(m) : null;
            s.Append('/').Append(State(e.Opacity, e.Opacity, mask)).Append(" gs /").Append(x).Append(" Do\n");
        }
        else
        {
            Body(e, s);
        }
        s.Append("Q\n");
    }

    private string SoftMask(VectorSoftMask mask)
    {
        var inner = new StringBuilder();
        Element(mask.Content, inner);
        int id = _pdf.Stream("/Type /XObject /Subtype /Form /BBox " + Box + " /Resources " + _resources +
                             " 0 R /Group << /S /Transparency /CS /DeviceRGB >>", inner.ToString());
        string kind = mask.Kind == VectorSoftMaskKind.Alpha ? "/Alpha" : "/Luminosity";
        string bc = mask.Kind == VectorSoftMaskKind.Luminosity ? " /BC [" + N(mask.Backdrop.R / 255.0) + " " + N(mask.Backdrop.G / 255.0) + " " + N(mask.Backdrop.B / 255.0) + "]" : "";
        return "<< /Type /Mask /S " + kind + " /G " + id + " 0 R" + bc + " >>";
    }

    private void Body(VectorElement e, StringBuilder s)
    {
        switch (e)
        {
            case VectorGroup g:
                foreach (VectorElement c in g.Children) Element(c, s);
                break;
            case VectorPath p:
                PathBody(p, s);
                break;
            case VectorGlyphRun r:
                GlyphRun(r, s);
                break;
            case VectorImageElement i:
                s.Append("q 1 0 0 -1 0 1 cm /").Append(Image(i.Image)).Append(" Do Q\n");
                break;
        }
    }

    private void PathBody(VectorPath p, StringBuilder s)
    {
        if (p.Fill is VectorGradientBrush gradient)
        {
            s.Append("q\n");
            Path(p.Geometry, s);
            s.Append(p.Geometry.FillRule == VectorFillRule.EvenOdd ? "W* n\n" : "W n\n");
            s.Append('/').Append(State(gradient.Opacity, 1)).Append(" gs ");
            if (!gradient.Transform.IsIdentity) s.Append(Matrix(gradient.Transform)).Append(" cm ");
            s.Append('/').Append(Shading(gradient)).Append(" sh\nQ\n");
            if (p.Stroke is not null) StrokeOnly(p, s);
            return;
        }

        var fill = p.Fill as VectorSolidBrush;
        var stroke = p.Stroke?.Brush as VectorSolidBrush;
        if (fill is null && stroke is null) return;
        s.Append("q /").Append(State(fill?.Opacity ?? 1, stroke?.Opacity ?? 1)).Append(" gs\n");
        if (fill is not null) s.Append(Rgb(fill.Color)).Append(" rg\n");
        if (stroke is not null) StrokeState(p.Stroke!, stroke, s);
        Path(p.Geometry, s);
        bool eo = p.Geometry.FillRule == VectorFillRule.EvenOdd;
        s.Append(fill is not null && stroke is not null ? (eo ? "B*" : "B") : fill is not null ? (eo ? "f*" : "f") : "S").Append("\nQ\n");
    }

    private void StrokeOnly(VectorPath p, StringBuilder s)
    {
        var stroke = (VectorSolidBrush)p.Stroke!.Brush;
        s.Append("q /").Append(State(1, stroke.Opacity)).Append(" gs\n");
        StrokeState(p.Stroke, stroke, s);
        Path(p.Geometry, s);
        s.Append("S\nQ\n");
    }

    private static void StrokeState(VectorStroke st, VectorSolidBrush brush, StringBuilder s)
    {
        s.Append(Rgb(brush.Color)).Append(" RG ").Append(N(st.Width)).Append(" w ")
         .Append((int)st.LineCap).Append(" J ").Append((int)st.LineJoin).Append(" j ").Append(N(st.MiterLimit)).Append(" M ");
        if (st.DashArray.Count > 0) s.Append('[').Append(string.Join(" ", st.DashArray.Select(N))).Append("] ").Append(N(st.DashOffset)).Append(" d");
        s.Append('\n');
    }

    private string Shading(VectorGradientBrush g)
    {
        var stops = g.Stops.ToList();
        if (stops[0].Offset > 0) stops.Insert(0, new VectorGradientStop(0, stops[0].Color));
        if (stops[^1].Offset < 1) stops.Add(new VectorGradientStop(1, stops[^1].Color));
        string function;
        if (stops.Count == 1) function = Exp(stops[0].Color, stops[0].Color);
        else
        {
            var fns = new List<string>();
            for (int i = 0; i + 1 < stops.Count; i++) fns.Add(Exp(stops[i].Color, stops[i + 1].Color));
            string bounds = string.Join(" ", stops.Skip(1).Take(stops.Count - 2).Select(t => N(t.Offset)));
            function = "<< /FunctionType 3 /Domain [0 1] /Functions [" + string.Join(" ", fns) + "] /Bounds [" + bounds + "] /Encode [" +
                       string.Join(" ", fns.Select(_ => "0 1")) + "] >>";
        }
        string coords = g switch
        {
            VectorLinearGradientBrush l => "/ShadingType 2 /Coords [" + N(l.Start.X) + " " + N(l.Start.Y) + " " + N(l.End.X) + " " + N(l.End.Y) + "]",
            VectorRadialGradientBrush r => "/ShadingType 3 /Coords [" + N(r.StartCenter.X) + " " + N(r.StartCenter.Y) + " " + N(r.StartRadius) + " " +
                                           N(r.EndCenter.X) + " " + N(r.EndCenter.Y) + " " + N(r.EndRadius) + "]",
            _ => throw new NotSupportedException()
        };
        int id = _pdf.Add("<< " + coords + " /ColorSpace /DeviceRGB /Function " + function + " /Extend [" +
                          (g.ExtendStart ? "true" : "false") + " " + (g.ExtendEnd ? "true" : "false") + "] >>");
        string name = Name("S");
        _shadings[name] = id + " 0 R";
        return name;
    }

    private static string Exp(VectorColor a, VectorColor b)
        => "<< /FunctionType 2 /Domain [0 1] /N 1 /C0 [" + Unit(a) + "] /C1 [" + Unit(b) + "] >>";

    private static string Unit(VectorColor c) => N(c.R / 255.0) + " " + N(c.G / 255.0) + " " + N(c.B / 255.0);

    private void GlyphRun(VectorGlyphRun r, StringBuilder s)
    {
        if (!_fontNames.TryGetValue(r.Font, out string? font))
        {
            font = Name("F");
            _fonts[font] = _pdf.Type0Embedded(r.Font.Data, "ABCDEF+Run" + _next) + " 0 R";
            _fontNames[r.Font] = font;
        }
        var brush = (VectorSolidBrush)r.Fill;
        s.Append("q /").Append(State(brush.Opacity, 1)).Append(" gs ").Append(Rgb(brush.Color)).Append(" rg BT /").Append(font)
         .Append(' ').Append(N(r.EmSize)).Append(" Tf\n");
        foreach (VectorGlyph g in r.Glyphs)
            s.Append("1 0 0 -1 ").Append(N(g.X)).Append(' ').Append(N(g.Y)).Append(" Tm <").Append(g.GlyphId.ToString("X4")).Append("> Tj\n");
        s.Append("ET Q\n");
    }

    private string Image(VectorImage image)
    {
        if (_imageNames.TryGetValue(image, out string? known)) return known;
        int id;
        if (image.Format == VectorImageFormat.Jpeg)
        {
            id = _pdf.Stream("/Type /XObject /Subtype /Image /Width " + image.PixelWidth + " /Height " + image.PixelHeight +
                             " /ColorSpace /" + (image.Components == 1 ? "DeviceGray" : "DeviceRGB") + " /BitsPerComponent 8 /Filter /DCTDecode", image.Data);
        }
        else
        {
            (int w, int h, int channels, byte[] data) = Png.Decode(image.Data);
            int colour = channels is 1 or 2 ? 1 : 3;
            bool alpha = channels is 2 or 4;
            var samples = new byte[w * h * colour];
            var mask = alpha ? new byte[w * h] : null;
            for (int i = 0; i < w * h; i++)
            {
                for (int c = 0; c < colour; c++) samples[i * colour + c] = data[i * channels + c];
                if (mask is not null) mask[i] = data[i * channels + channels - 1];
            }
            string smask = "";
            if (mask is not null)
            {
                int m = _pdf.Stream("/Type /XObject /Subtype /Image /Width " + w + " /Height " + h + " /ColorSpace /DeviceGray /BitsPerComponent 8", mask, deflate: true);
                smask = " /SMask " + m + " 0 R";
            }
            id = _pdf.Stream("/Type /XObject /Subtype /Image /Width " + w + " /Height " + h + " /ColorSpace /" +
                             (colour == 1 ? "DeviceGray" : "DeviceRGB") + " /BitsPerComponent 8" + smask, samples, deflate: true);
        }
        string name = Name("I");
        _xobjects[name] = id + " 0 R";
        _imageNames[image] = name;
        return name;
    }

    private static void Path(VectorGeometry g, StringBuilder s)
    {
        foreach (VectorSegment seg in g.Segments)
        {
            switch (seg.Kind)
            {
                case VectorSegmentKind.MoveTo: s.Append(N(seg.Point3.X)).Append(' ').Append(N(seg.Point3.Y)).Append(" m\n"); break;
                case VectorSegmentKind.LineTo: s.Append(N(seg.Point3.X)).Append(' ').Append(N(seg.Point3.Y)).Append(" l\n"); break;
                case VectorSegmentKind.CubicTo:
                    s.Append(N(seg.Point1.X)).Append(' ').Append(N(seg.Point1.Y)).Append(' ').Append(N(seg.Point2.X)).Append(' ')
                     .Append(N(seg.Point2.Y)).Append(' ').Append(N(seg.Point3.X)).Append(' ').Append(N(seg.Point3.Y)).Append(" c\n");
                    break;
                case VectorSegmentKind.Close: s.Append("h\n"); break;
            }
        }
    }

    private static string Matrix(VectorMatrix m)
        => N(m.M11) + " " + N(m.M12) + " " + N(m.M21) + " " + N(m.M22) + " " + N(m.OffsetX) + " " + N(m.OffsetY);

    private static string Rgb(VectorColor c) => Unit(c);
}

/// <summary>A PNG reader for 8-bit grey, grey+alpha, RGB and RGBA (all five filters), for the test writer.</summary>
public static class Png
{
    public static (int Width, int Height, int Channels, byte[] Data) Decode(byte[] png)
    {
        int pos = 8, width = 0, height = 0, channels = 0;
        using var idat = new MemoryStream();
        while (pos < png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
            string type = Encoding.ASCII.GetString(png, pos + 4, 4);
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos + 8));
                height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos + 12));
                if (png[pos + 16] != 8) throw new NotSupportedException("bit depth");
                channels = png[pos + 17] switch { 0 => 1, 4 => 2, 2 => 3, 6 => 4, _ => throw new NotSupportedException("colour type") };
            }
            else if (type == "IDAT") idat.Write(png, pos + 8, length);
            else if (type == "IEND") break;
            pos += 12 + length;
        }
        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        byte[] f = raw.ToArray();
        int stride = width * channels;
        var data = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            int filter = f[y * (stride + 1)];
            for (int x = 0; x < stride; x++)
            {
                int v = f[y * (stride + 1) + 1 + x];
                int a = x >= channels ? data[y * stride + x - channels] : 0;
                int b = y > 0 ? data[(y - 1) * stride + x] : 0;
                int c = x >= channels && y > 0 ? data[(y - 1) * stride + x - channels] : 0;
                int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                int pred = filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => pa <= pb && pa <= pc ? a : pb <= pc ? b : c,
                    _ => throw new NotSupportedException("filter")
                };
                data[y * stride + x] = (byte)(v + pred);
            }
        }
        return (width, height, channels, data);
    }
}

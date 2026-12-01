using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Chuvadi.Print.Pdf.Vector.Tests;

/// <summary>
/// Writes test PDFs by hand (no PDF library), so the converter is tested against known input. Object 1 is the
/// catalog and object 2 the page tree; everything else is added in order.
/// </summary>
public sealed class TestPdf
{
    private readonly List<byte[]?> _objects = new() { null, null };
    private readonly List<int> _pages = new();
    private string _catalogExtra = "";
    private string? _trailerExtra;

    public static string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>Reserves an object number to fill later with <see cref="Set(int, string)"/>.</summary>
    public int Reserve()
    {
        _objects.Add(null);
        return _objects.Count;
    }

    public int Add(string body)
    {
        int id = Reserve();
        Set(id, body);
        return id;
    }

    public void Set(int id, string body) => _objects[id - 1] = Encoding.Latin1.GetBytes(body);

    /// <summary>A stream object; <paramref name="dictionary"/> is the dictionary's inside, without Length.</summary>
    public int Stream(string dictionary, byte[] data, bool deflate = false)
    {
        int id = Reserve();
        SetStream(id, dictionary, data, deflate);
        return id;
    }

    public int Stream(string dictionary, string data) => Stream(dictionary, Encoding.Latin1.GetBytes(data));

    public void SetStream(int id, string dictionary, byte[] data, bool deflate = false)
    {
        if (deflate)
        {
            using var ms = new MemoryStream();
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(data);
            data = ms.ToArray();
            dictionary += " /Filter /FlateDecode";
        }
        byte[] head = Encoding.Latin1.GetBytes("<< " + dictionary + " /Length " + data.Length + " >>\nstream\n");
        byte[] tail = Encoding.Latin1.GetBytes("\nendstream");
        _objects[id - 1] = head.Concat(data).Concat(tail).ToArray();
    }

    /// <summary>Adds a page with the given content and resources (the inside of the resource dictionary).</summary>
    public int Page(double width, double height, string content, string resources = "", string extra = "")
    {
        int contentId = Stream("", content);
        int pageId = Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + N(width) + " " + N(height) + "] /Resources << " +
                         resources + " >> /Contents " + contentId + " 0 R " + extra + " >>");
        _pages.Add(pageId);
        return pageId;
    }

    /// <summary>Adds a page object written by the caller (it must have /Parent 2 0 R).</summary>
    public void AddPageObject(int pageId) => _pages.Add(pageId);

    public void CatalogExtra(string entries) => _catalogExtra = entries;

    public void TrailerExtra(string entries) => _trailerExtra = entries;

    public byte[] ToArray()
    {
        _objects[0] = Encoding.Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R " + _catalogExtra + " >>");
        _objects[1] = Encoding.Latin1.GetBytes("<< /Type /Pages /Kids [" + string.Join(" ", _pages.Select(p => p + " 0 R")) +
                                               "] /Count " + _pages.Count + " >>");
        using var output = new MemoryStream();
        void Write(string s) => output.Write(Encoding.Latin1.GetBytes(s));
        Write("%PDF-1.7\n%âãÏÓ\n");
        var offsets = new long[_objects.Count + 1];
        for (int i = 0; i < _objects.Count; i++)
        {
            byte[] body = _objects[i] ?? throw new InvalidOperationException("Object " + (i + 1) + " was reserved but never set.");
            offsets[i + 1] = output.Position;
            Write((i + 1) + " 0 obj\n");
            output.Write(body);
            Write("\nendobj\n");
        }
        long xref = output.Position;
        Write("xref\n0 " + (_objects.Count + 1) + "\n0000000000 65535 f \n");
        for (int i = 1; i <= _objects.Count; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write("trailer\n<< /Size " + (_objects.Count + 1) + " /Root 1 0 R " + (_trailerExtra ?? "") + " >>\nstartxref\n" + xref + "\n%%EOF\n");
        return output.ToArray();
    }

    /// <summary>One page of the given size with the given content: the common case.</summary>
    public static byte[] OnePage(double width, double height, string content, Action<TestPdf, StringBuilder>? resources = null, string extra = "")
    {
        var pdf = new TestPdf();
        var res = new StringBuilder();
        resources?.Invoke(pdf, res);
        pdf.Page(width, height, content, res.ToString(), extra);
        return pdf.ToArray();
    }

    // ------------------------------------------------------------------ fonts

    /// <summary>An embedded TrueType simple font (WinAnsi) from a program; returns the font object.</summary>
    public int TrueTypeFont(byte[] program, string baseFont = "ABCDEF+TestSans", byte[]? metrics = null)
    {
        int file = Stream("/Length1 " + program.Length, program, deflate: true);
        int descriptor = Add("<< /Type /FontDescriptor /FontName /" + baseFont + " /Flags 32 /FontBBox [-200 -300 1200 1000] /ItalicAngle 0 " +
                             "/Ascent 900 /Descent -200 /CapHeight 700 /StemV 80 /FontFile2 " + file + " 0 R >>");
        return Add("<< /Type /Font /Subtype /TrueType /BaseFont /" + baseFont + " /FirstChar 32 /LastChar 126 /Widths [" +
                   string.Join(" ", Enumerable.Range(32, 95).Select(c => WidthOf(metrics ?? program, c))) + "] /Encoding /WinAnsiEncoding " +
                   "/FontDescriptor " + descriptor + " 0 R >>");
    }

    /// <summary>An embedded OpenType (CFF) simple font; returns the font object.</summary>
    public int OpenTypeCffFont(byte[] program, string baseFont = "ABCDEF+TestCff")
    {
        int file = Stream("/Subtype /OpenType", program, deflate: true);
        int descriptor = Add("<< /Type /FontDescriptor /FontName /" + baseFont + " /Flags 32 /FontBBox [0 -200 1000 900] /ItalicAngle 0 " +
                             "/Ascent 800 /Descent -200 /CapHeight 700 /StemV 80 /FontFile3 " + file + " 0 R >>");
        return Add("<< /Type /Font /Subtype /Type1 /BaseFont /" + baseFont + " /FirstChar 32 /LastChar 126 /Widths [" +
                   string.Join(" ", Enumerable.Range(32, 95).Select(_ => "600")) + "] /Encoding /WinAnsiEncoding " +
                   "/FontDescriptor " + descriptor + " 0 R >>");
    }

    /// <summary>A font that is not embedded.</summary>
    public int StandardFont(string baseFont, string subtype = "Type1", int flags = 32)
    {
        if (subtype == "Type1" && baseFont is "Helvetica" or "Times-Roman" or "Courier" or "Helvetica-Bold")
            return Add("<< /Type /Font /Subtype /Type1 /BaseFont /" + baseFont + " /Encoding /WinAnsiEncoding >>");
        int descriptor = Add("<< /Type /FontDescriptor /FontName /" + baseFont + " /Flags " + flags +
                             " /FontBBox [-200 -300 1200 1000] /ItalicAngle 0 /Ascent 900 /Descent -200 /CapHeight 700 /StemV 80 >>");
        return Add("<< /Type /Font /Subtype /" + subtype + " /BaseFont /" + baseFont + " /FirstChar 32 /LastChar 126 /Widths [" +
                   string.Join(" ", Enumerable.Range(32, 95).Select(_ => "556")) + "] /Encoding /WinAnsiEncoding /FontDescriptor " +
                   descriptor + " 0 R >>");
    }

    /// <summary>A Type 0 font with Identity-H that is not embedded, with a ToUnicode CMap mapping CID n to <paramref name="map"/>[n].</summary>
    public int Type0NotEmbedded(string baseFont, IReadOnlyDictionary<int, int> map)
    {
        var cmap = new StringBuilder();
        cmap.Append("/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def " +
                    "/CMapName /Adobe-Identity-UCS def /CMapType 2 def 1 begincodespacerange <0000> <FFFF> endcodespacerange ");
        cmap.Append(map.Count).Append(" beginbfchar ");
        foreach ((int cid, int u) in map) cmap.Append('<').Append(cid.ToString("X4")).Append("> <").Append(u.ToString("X4")).Append("> ");
        cmap.Append("endbfchar endcmap CMapName currentdict /CMap defineresource pop end end");
        int toUnicode = Stream("", cmap.ToString());
        int descriptor = Add("<< /Type /FontDescriptor /FontName /" + baseFont + " /Flags 32 /FontBBox [-200 -300 1200 1000] /ItalicAngle 0 " +
                             "/Ascent 900 /Descent -200 /CapHeight 700 /StemV 80 >>");
        int cidFont = Add("<< /Type /Font /Subtype /CIDFontType2 /BaseFont /" + baseFont +
                          " /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor " + descriptor + " 0 R /DW 600 >>");
        return Add("<< /Type /Font /Subtype /Type0 /BaseFont /" + baseFont + " /Encoding /Identity-H /DescendantFonts [" + cidFont +
                   " 0 R] /ToUnicode " + toUnicode + " 0 R >>");
    }

    /// <summary>A Type 0 / CIDFontType2 font embedding <paramref name="program"/> with Identity CID-to-GID (codes are glyph ids).</summary>
    public int Type0Embedded(byte[] program, string baseFont, IReadOnlyDictionary<int, double>? widths = null)
    {
        string w = widths is null ? "" : " /W [" + string.Join(" ", widths.Select(kv => kv.Key + " [" + N(kv.Value) + "]")) + "]";
        int file = Stream("/Length1 " + program.Length, program, deflate: true);
        int descriptor = Add("<< /Type /FontDescriptor /FontName /" + baseFont + " /Flags 4 /FontBBox [-1000 -1000 2000 2000] /ItalicAngle 0 " +
                             "/Ascent 900 /Descent -200 /CapHeight 700 /StemV 80 /FontFile2 " + file + " 0 R >>");
        int cidFont = Add("<< /Type /Font /Subtype /CIDFontType2 /BaseFont /" + baseFont +
                          " /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor " + descriptor +
                          " 0 R /CIDToGIDMap /Identity /DW 1000" + w + " >>");
        return Add("<< /Type /Font /Subtype /Type0 /BaseFont /" + baseFont + " /Encoding /Identity-H /DescendantFonts [" + cidFont + " 0 R] >>");
    }

    private static string WidthOf(byte[] program, int code)
    {
        (int gid, int advance, int upm) = Sfnt.Glyph(program, code);
        return gid == 0 ? "0" : N(advance * 1000.0 / upm);
    }
}

using System;
using System.Collections.Generic;
using Chuvadi.Docs.Model;
using Chuvadi.Internal.OfficeArt;

namespace Chuvadi.Docs.Legacy.Internal;

internal sealed partial class DocBuilder
{
    private int _picturesSkipped;

    private OfficeArtLimits ArtLimits => new() { MaxBlipBytes = _o.MaxPictureBytes, MaxDecompressedBytes = _o.MaxPictureBytes };

    /// <summary>
    /// An inline picture: the PICF at <paramref name="fcPic"/> in the Data stream (MS-DOC 2.9.192), its OfficeArt shape and
    /// BLIP after it. Sized by the PICF's goal size and scale. Null (counted) when it cannot be shown.
    /// </summary>
    private ImageSpec? InlinePicture(int fcPic)
    {
        var data = _f.Data;
        try
        {
            if (data is null || fcPic < 0 || fcPic + 68 > data.Length) { _picturesSkipped++; return null; }
            int lcb = Le.I32(data, fcPic, "PICF");
            int cbHeader = Le.U16(data, fcPic + 4, "PICF");
            int mm = Le.I16(data, fcPic + 6, "PICF");
            if (lcb < cbHeader || cbHeader < 68 || fcPic + (long)lcb > data.Length) { _picturesSkipped++; return null; }
            int dxaGoal = Le.I16(data, fcPic + 28, "PICMID"), dyaGoal = Le.I16(data, fcPic + 30, "PICMID");
            int mx = Le.U16(data, fcPic + 32, "PICMID"), my = Le.U16(data, fcPic + 34, "PICMID");
            int pos = fcPic + cbHeader;
            int end = fcPic + lcb;
            if (mm == 0x66) pos += 1 + data[pos]; // a linked picture's name
            if (mm is not (0x64 or 0x66)) { _picturesSkipped++; return null; } // a Word 6-style metafile picture
            OfficeArtBlip? blip = null;
            while (pos + 8 <= end && blip is null)
            {
                int ver = data[pos] & 0xF;
                int type = data[pos + 2] | (data[pos + 3] << 8);
                int len = Le.I32(data, pos + 4, "OfficeArt record");
                if (len < 0 || pos + 8L + len > end) break;
                if (type == 0xF007 && len >= 36)
                {
                    int cbName = data[pos + 8 + 33];
                    int at = pos + 8 + 36 + cbName;
                    if (at + 8 <= pos + 8 + len) blip = OfficeArtBlipReader.ReadBlip(data, at, ArtLimits);
                }
                else if (type is >= 0xF018 and <= 0xF117) blip = OfficeArtBlipReader.ReadBlip(data, pos, ArtLimits);
                pos += 8 + len;
                _ = ver;
            }
            if (blip is null) { _picturesSkipped++; return null; }
            double w = dxaGoal * (mx > 0 ? mx : 1000) / 1000.0 / 20.0, h = dyaGoal * (my > 0 ? my : 1000) / 1000.0 / 20.0;
            return Spec(blip, w, h, null);
        }
        catch (Exception ex) when (ex is DocFormatException or OfficeArtFormatException)
        {
            _picturesSkipped++;
            return null;
        }
    }

    /// <summary>A BLIP as a Docs picture of the given size (points; 0 takes the picture's own); null for a format Word cannot show.</summary>
    private ImageSpec? Spec(OfficeArtBlip blip, double w, double h, FloatingPosition? position)
    {
        byte[] bytes;
        string ct;
        switch (blip.Kind)
        {
            case OfficeArtBlipType.Png: ct = "image/png"; bytes = blip.GetPictureBytes(ArtLimits, _ct); break;
            case OfficeArtBlipType.Jpeg: case OfficeArtBlipType.CmykJpeg: ct = "image/jpeg"; bytes = blip.GetPictureBytes(ArtLimits, _ct); break;
            case OfficeArtBlipType.Tiff: ct = "image/tiff"; bytes = blip.GetPictureBytes(ArtLimits, _ct); break;
            case OfficeArtBlipType.Dib: ct = "image/bmp"; bytes = OfficeArtBlip.CreateBmpFile(blip.GetPictureBytes(ArtLimits, _ct).AsSpan()); break;
            case OfficeArtBlipType.Emf: ct = "image/x-emf"; bytes = blip.GetPictureBytes(ArtLimits, _ct); break;
            case OfficeArtBlipType.Wmf: ct = "image/x-wmf"; bytes = Placeable(blip, blip.GetPictureBytes(ArtLimits, _ct)); break;
            default: _picturesSkipped++; return null; // PICT and unknown kinds
        }
        if (bytes.Length == 0) { _picturesSkipped++; return null; }
        if (!(w > 0) || !(h > 0))
        {
            w = blip.SizeXEmu > 0 ? blip.SizeXEmu / 12700.0 : 72;
            h = blip.SizeYEmu > 0 ? blip.SizeYEmu / 12700.0 : 72;
        }
        w = Math.Clamp(w, 0.05, 1584);
        h = Math.Clamp(h, 0.05, 1584);
        return position is null ? ImageSpec.Inline(bytes, ct, w, h) : ImageSpec.Float(bytes, ct, w, h, position);
    }

    /// <summary>
    /// A WMF BLIP holds the metafile without its placeable header (MS-ODRAW 2.2.28): one is added, with the BLIP's bounds
    /// and its size in EMUs giving the units per inch, so the file is a standard .wmf.
    /// </summary>
    private static byte[] Placeable(OfficeArtBlip blip, byte[] wmf)
    {
        int left = blip.BoundsLeft, top = blip.BoundsTop, right = blip.BoundsRight, bottom = blip.BoundsBottom;
        int width = right - left, height = bottom - top;
        if (width <= 0 || height <= 0 || width > short.MaxValue || height > short.MaxValue) { width = 1000; height = 1000; left = top = 0; }
        double inches = blip.SizeXEmu > 0 ? blip.SizeXEmu / 914400.0 : width / 1440.0;
        int inch = (int)Math.Clamp(Math.Round(width / Math.Max(inches, 1e-6)), 1, ushort.MaxValue);
        var h = new byte[22 + wmf.Length];
        void W16(int at, int v) { h[at] = (byte)v; h[at + 1] = (byte)(v >> 8); }
        W16(0, 0xCDD7); W16(2, 0x9AC6); // key 0x9AC6CDD7
        W16(6, 0); W16(8, 0); W16(10, width); W16(12, height); // bbox, from the origin
        W16(14, inch);
        int sum = 0;
        for (int i = 0; i < 20; i += 2) sum ^= h[i] | (h[i + 1] << 8);
        W16(20, sum);
        wmf.CopyTo(h, 22);
        return h;
    }

    // ---- Floating shapes: FSPA anchors and the OfficeArt drawing --------------------------------------

    private sealed class ShapeInfo { public int Pib; public int Txid; public int Type; }
    private Dictionary<int, ShapeInfo>? _shapes;
    private IReadOnlyList<OfficeArtFbse>? _bstore;
    private Plc? _spaMom, _spaHdr, _txbx, _hdrTxbx;

    private void ReadDrawing()
    {
        _shapes = new Dictionary<int, ShapeInfo>();
        _spaMom = Plc.Read(_f.Table, _f.Fib.Get(FcLcb.PlcSpaMom), 26, "PlcSpaMom");
        _spaHdr = Plc.Read(_f.Table, _f.Fib.Get(FcLcb.PlcSpaHdr), 26, "PlcSpaHdr");
        _txbx = Plc.Read(_f.Table, _f.Fib.Get(FcLcb.PlcftxbxTxt), 22, "PlcftxbxTxt");
        _hdrTxbx = Plc.Read(_f.Table, _f.Fib.Get(FcLcb.PlcfHdrtxbxTxt), 22, "PlcfHdrtxbxTxt");
        var (fc, lcb) = _f.Fib.Get(FcLcb.DggInfo);
        if (lcb == 0 || fc + (long)lcb > _f.Table.Length) return;
        var t = _f.Table.AsMemory((int)fc, (int)lcb);
        var s = t.Span;
        // OfficeArtContent: the DggContainer (0xF000, with the BStore 0xF001 inside), then the drawings (dgglbl + 0xF002).
        int pos = 0;
        if (s.Length >= 8 && (s[2] | (s[3] << 8)) == 0xF000)
        {
            int len = Le.I32(s, 4, "DggContainer");
            int end = (int)Math.Min(s.Length, 8L + Math.Max(0, len));
            for (int p = 8; p + 8 <= end;)
            {
                int type = s[p + 2] | (s[p + 3] << 8);
                int rl = Le.I32(s, p + 4, "OfficeArt record");
                if (rl < 0 || p + 8L + rl > end) break;
                if (type == 0xF001) _bstore = OfficeArtBlipReader.ReadBStoreContainer(t, p, ArtLimits, _ct);
                p += 8 + rl;
            }
            pos = end;
        }
        while (pos + 9 <= s.Length)
        {
            pos++; // dgglbl
            int type = s[pos + 2] | (s[pos + 3] << 8);
            int len = Le.I32(s, pos + 4, "DgContainer");
            if (type != 0xF002 || len < 0 || pos + 8L + len > s.Length) break;
            Walk(s, pos + 8, pos + 8 + len, 0);
            pos += 8 + len;
        }
    }

    /// <summary>Collects every shape container (0xF004) below a container: its spid, picture (pib) and text box id.</summary>
    private void Walk(ReadOnlySpan<byte> s, int pos, int end, int depth)
    {
        if (depth > 32) return;
        while (pos + 8 <= end)
        {
            int ver = s[pos] & 0xF;
            int inst = (s[pos] | (s[pos + 1] << 8)) >> 4;
            int type = s[pos + 2] | (s[pos + 3] << 8);
            int len = Le.I32(s, pos + 4, "OfficeArt record");
            if (len < 0 || pos + 8L + len > end) return;
            if (type == 0xF004) Shape(s, pos + 8, pos + 8 + len);
            else if (ver == 0xF) Walk(s, pos + 8, pos + 8 + len, depth + 1);
            pos += 8 + len;
            _ = inst;
        }
    }

    private void Shape(ReadOnlySpan<byte> s, int pos, int end)
    {
        var info = new ShapeInfo();
        int spid = -1;
        while (pos + 8 <= end)
        {
            int ver = s[pos] & 0xF;
            int inst = (s[pos] | (s[pos + 1] << 8)) >> 4;
            int type = s[pos + 2] | (s[pos + 3] << 8);
            int len = Le.I32(s, pos + 4, "OfficeArt record");
            if (len < 0 || pos + 8L + len > end) return;
            if (type == 0xF00A && len >= 8) { spid = Le.I32(s, pos + 8, "FSP"); info.Type = inst; }
            else if (type == 0xF00B || type == 0xF121 || type == 0xF122)
            {
                for (int i = 0; i < inst && pos + 8 + i * 6 + 6 <= pos + 8 + len; i++)
                {
                    int at = pos + 8 + i * 6;
                    int opid = (s[at] | (s[at + 1] << 8)) & 0x3FFF;
                    int value = Le.I32(s, at + 2, "OPT");
                    if (opid == 0x0104) info.Pib = value;
                    else if (opid == 0x0080) info.Txid = value;
                }
            }
            else if (ver == 0xF && type == 0xF003) Walk(s, pos + 8, pos + 8 + len, 1);
            pos += 8 + len;
        }
        if (spid >= 0) _shapes!.TryAdd(spid, info);
    }

    /// <summary>A floating shape anchored at <paramref name="cp"/> (the 0x08 character): a picture, or a text box with its story.</summary>
    private void FloatingShape(Paragraph p, int cp)
    {
        try
        {
            if (_shapes is null) ReadDrawing();
            int hdrBase = _f.Fib.CcpText + _f.Fib.CcpFtn;
            bool header = cp >= hdrBase && cp < hdrBase + _f.Fib.CcpHdd;
            var plc = header ? _spaHdr : _spaMom;
            if (plc is null) { _picturesSkipped++; return; }
            int local = header ? cp - hdrBase : cp;
            int i = Array.BinarySearch(plc.Cps, 0, plc.Count, local);
            if (i < 0) { _picturesSkipped++; return; }
            var e = plc.Element(i);
            int spid = Le.I32(e, 0, "FSPA");
            int xa = Le.I32(e, 4, "FSPA"), ya = Le.I32(e, 8, "FSPA"), xb = Le.I32(e, 12, "FSPA"), yb = Le.I32(e, 16, "FSPA");
            int flags = Le.U16(e, 20, "FSPA");
            var pos = new FloatingPosition
            {
                HorizontalAnchor = ((flags >> 1) & 3) switch { 0 => HorizontalAnchor.Margin, 1 => HorizontalAnchor.Page, _ => HorizontalAnchor.Column },
                VerticalAnchor = ((flags >> 3) & 3) switch { 0 => VerticalAnchor.Margin, 1 => VerticalAnchor.Page, _ => VerticalAnchor.Paragraph },
                HorizontalOffsetPt = Tw(xa),
                VerticalOffsetPt = Tw(ya),
                BehindText = (flags & 0x4000) != 0,
            };
            int wr = (flags >> 5) & 0xF, wrk = (flags >> 9) & 0xF;
            pos.Wrap = wr switch { 1 => TextWrap.TopAndBottom, 3 => TextWrap.None, 4 => TextWrap.Tight, 5 => TextWrap.Through, _ => TextWrap.Square };
            pos.WrapSide = wrk switch { 1 => WrapSide.Left, 2 => WrapSide.Right, 3 => WrapSide.Largest, _ => WrapSide.BothSides };
            double w = Math.Clamp((xb - xa) / 20.0, 0.05, 1584), h = Math.Clamp((yb - ya) / 20.0, 0.05, 1584);
            if (_shapes!.TryGetValue(spid, out var info))
            {
                if (info.Pib > 0 && _bstore is not null && info.Pib <= _bstore.Count)
                {
                    var fbse = _bstore[info.Pib - 1];
                    var blip = fbse.EmbeddedBlip ?? (fbse.DelayOffset != 0xFFFFFFFF && fbse.RefCount > 0 ? OfficeArtBlipReader.ReadBlip(_f.Word, fbse.DelayOffset, ArtLimits) : null);
                    if (blip is not null && Spec(blip, w, h, pos) is { } img) { p.Image(img); return; }
                }
                if (info.Txid != 0 && TextBoxStory(info.Txid, header) is { } range)
                {
                    var box = new TextBox { WidthPt = w, HeightPt = h, Placement = ImagePlacement.Floating, Position = pos };
                    var (fields, last, body) = (_fields, _lastParagraph, _emittingBody);
                    _fields = new List<FieldState>();
                    _emittingBody = false;
                    try
                    {
                        var paras = _reader.Read(range.Start, range.End);
                        if (paras.Count > 1 && paras[^1].Runs.Count == 0) paras.RemoveAt(paras.Count - 1);
                        EmitStory(paras, new TextBoxSink(box), body: false);
                    }
                    finally { (_fields, _lastParagraph, _emittingBody) = (fields, last, body); }
                    p.TextBox(box);
                    return;
                }
            }
            _picturesSkipped++;
        }
        catch (Exception ex) when (ex is DocFormatException or OfficeArtFormatException)
        {
            _picturesSkipped++;
        }
    }

    /// <summary>A text box's story range: lTxid's high word is the 1-based entry of PlcftxbxTxt (or the header one).</summary>
    private (int Start, int End)? TextBoxStory(int txid, bool header)
    {
        var plc = header ? _hdrTxbx : _txbx;
        if (plc is null) return null;
        int i = (txid >> 16) - 1;
        if (i < 0 || i + 1 >= plc.Cps.Length) return null;
        var fib = _f.Fib;
        int baseCp = fib.CcpText + fib.CcpFtn + fib.CcpHdd + fib.CcpMcr + fib.CcpAtn + fib.CcpEdn + (header ? fib.CcpTxbx : 0);
        int start = baseCp + plc.Cps[i], end = baseCp + plc.Cps[i + 1];
        int limit = baseCp + (header ? fib.CcpHdrTxbx : fib.CcpTxbx);
        end = Math.Min(end, limit);
        return end > start ? (start, end) : null;
    }
}

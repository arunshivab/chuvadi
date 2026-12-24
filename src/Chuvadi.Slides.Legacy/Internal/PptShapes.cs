using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Chuvadi.Slides.Internal;
using Chuvadi.Slides.Internal.Geometry;
using Chuvadi.Slides.Internal.Pptx;

namespace Chuvadi.Slides.Legacy.Internal;

/// <summary>
/// OfficeArt shapes of a slide, master or notes page ([MS-ODRAW] §2.2.13–2.2.16, [MS-PPT] client data and text): the
/// shape tree, anchors, group coordinate systems, fill, line and text-box properties, placeholders (with their
/// master's properties underneath), text with its formatting, fields and hyperlinks, and tables (groups that carry
/// table properties). Shape types map to the ECMA-376 preset outlines of the same name; FORMAT-NOTES lists the mapping.
/// </summary>
internal sealed class PptShapes
{
    private const string Stream = "PowerPoint Document";
    private readonly PptContext _pc;
    private readonly RecordReader _r;
    private readonly ReadContext _ctx;
    private readonly int? _slide;
    private readonly List<TextBlock> _texts;
    private readonly SlideColor[] _scheme;
    private readonly MasterData? _master;
    private readonly ShapeOrigin _origin;
    private readonly Func<int> _count;

    public PptShapes(PptContext pc, int? slide, List<TextBlock> texts, SlideColor[] scheme, MasterData? master, ShapeOrigin origin, Func<int> count)
    {
        _pc = pc;
        _r = pc.Doc;
        _ctx = pc.Ctx;
        _slide = slide;
        _texts = texts;
        _scheme = scheme;
        _master = master;
        _origin = origin;
        _count = count;
    }

    // ---- Tree ---------------------------------------------------------------------------------------------

    /// <summary>[MS-ODRAW] §2.2.16: a group holds only shape and group containers. Anything else is reported (D-505).</summary>
    private SlideShape? UnknownMember(Rec k)
    {
        _ctx.WarnOnce(SlidesWarningFeatures.UnknownContent, SlidesWarningCode.DamagedContent,
            "A record a shape group cannot hold (type 0x" + k.Type.ToString("X4", CultureInfo.InvariantCulture) + ") was skipped.",
            _slide, Stream, k.Type.ToString(CultureInfo.InvariantCulture));
        return null;
    }

    /// <summary>The members of an OfficeArtSpgrContainer; its first SpContainer is the group itself.</summary>
    public List<SlideShape> Group(Rec spgr, Placement placement, int depth)
    {
        var list = new List<SlideShape>();
        List<Rec> kids = _r.Children(spgr, depth);
        for (int i = 0; i < kids.Count; i++)
        {
            _ctx.ThrowIfCancelled();
            Rec k = kids[i];
            if (i == 0 && k.Type == RT.SpContainer) continue;
            SlideShape? s = k.Type switch
            {
                RT.SpContainer => Shape(k, placement, depth + 1),
                RT.SpgrContainer => Nested(k, placement, depth + 1),
                _ => UnknownMember(k),
            };
            if (s is not null) list.Add(s);
        }
        return list;
    }

    private SlideShape? Nested(Rec spgr, Placement placement, int depth)
    {
        _ctx.EnterGroup(Stream);
        try
        {
            List<Rec> kids = _r.Children(spgr, depth);
            if (kids.Count == 0 || kids[0].Type != RT.SpContainer) return null;
            ShapeInfo info = Info(kids[0], depth + 1);
            if (info.Deleted) return null;
            Placement inner = placement.Child(info.Box, info.GroupX, info.GroupY, info.GroupW, info.GroupH);
            List<SlideShape> children = Group(spgr, inner, depth);
            Placed box = placement.ToSlide(info.Box);
            if (info.Props.ContainsKey(0x03A0) && Table(children) is SlideTable table)
                return new TableShape(Common(info, box), table);
            return new GroupShape(Common(info, box), children);
        }
        finally
        {
            _ctx.ExitGroup();
        }
    }

    private sealed class ShapeInfo
    {
        public int Type;
        public uint Id;
        public uint Flags;
        public Placed Box;
        public double GroupX, GroupY, GroupW = 1, GroupH = 1;
        public Dictionary<int, uint> Props = new();
        public readonly Dictionary<int, byte[]> Complex = new();
        public int Placeholder;
        /// <summary>The bounds came from a slide-level OfficeArtClientAnchor (not a group's child anchor).</summary>
        public bool ClientAnchored;
        /// <summary>The box as stored, when the swap rule changed <see cref="Box"/> (r3, Checker F-3).</summary>
        public Placed? StoredBox;
        /// <summary><see cref="StoredBox"/> placed on the slide like <see cref="Box"/>.</summary>
        public Placed? StoredSlideBox;
        public TextBlock? Text;
        public Rec? Style9;
        public Rec? ClickInfo;

        public bool Deleted => (Flags & 0x8) != 0;
        public bool FlipH => (Flags & 0x40) != 0;
        public bool FlipV => (Flags & 0x80) != 0;
        public bool Connector => (Flags & 0x100) != 0;
    }

    private ShapeInfo Info(Rec sp, int depth)
    {
        var info = new ShapeInfo();
        foreach (Rec k in _r.Children(sp, depth))
        {
            switch (k.Type)
            {
                case RT.FSP:
                    info.Type = k.Instance;
                    info.Id = _r.U32(k, 0);
                    info.Flags = _r.U32(k, 4);
                    break;
                case RT.FSPGR:
                    info.GroupX = _r.I32(k, 0);
                    info.GroupY = _r.I32(k, 4);
                    info.GroupW = (double)_r.I32(k, 8) - info.GroupX;
                    info.GroupH = (double)_r.I32(k, 12) - info.GroupY;
                    break;
                case RT.ClientAnchor:
                {
                    // [MS-PPT] §2.12.6/2.12.7: SmallRectStruct (8 bytes) or RectStruct (16): top, left, right, bottom, master units.
                    double t, l, rr, b;
                    if (k.Length >= 16) { t = _r.I32(k, 0); l = _r.I32(k, 4); rr = _r.I32(k, 8); b = _r.I32(k, 12); }
                    else { t = _r.I16(k, 0); l = _r.I16(k, 2); rr = _r.I16(k, 4); b = _r.I16(k, 6); }
                    double f = PptReader.EmuPerMasterUnit;
                    info.Box = new Placed(l * f, t * f, Math.Max(0, (rr - l) * f), Math.Max(0, (b - t) * f), 0, false, false);
                    info.ClientAnchored = true;
                    break;
                }
                case RT.ChildAnchor:
                {
                    double x1 = _r.I32(k, 0), y1 = _r.I32(k, 4), x2 = _r.I32(k, 8), y2 = _r.I32(k, 12);
                    info.Box = new Placed(x1, y1, Math.Max(0, x2 - x1), Math.Max(0, y2 - y1), 0, false, false);
                    break;
                }
                case RT.FOPT:
                case RT.TertiaryFOPT:
                    Properties(_r, _ctx, _slide, k, info.Props, info.Complex);
                    break;
                case RT.ClientData:
                    foreach (Rec c in _r.Children(k, depth + 1))
                    {
                        if (c.Type == RT.OEPlaceholderAtom && c.Length >= 8) info.Placeholder = _r.Body(c)[4];
                        else if (c.Type == RT.Interactive && c.Instance == 0) info.ClickInfo = c;
                        else if (c.Type == RT.ProgTags && PptDeck.TagBlob(_r, c, "___PPT9", depth + 2) is Rec blob)
                            info.Style9 = _r.Child(blob, RT.StyleTextProp9Atom, depth + 4);
                        else if (c.Type == RT.AnimationInfo)
                            _ctx.WarnOnce(SlidesWarningFeatures.Animation, SlidesWarningCode.ContentNotDrawn,
                                "Animations are not part of the model; each slide is shown as it is before any animation runs.", null, null);
                    }
                    break;
                case RT.ClientTextbox:
                    info.Text = Text(k, depth + 1);
                    break;
            }
        }
        // A shape's own "___PPT9" tag applies to the text of its own TextHeaderAtom ([MS-PPT] §2.9.67), not to slide
        // text it references.
        if (info.Style9 is Rec s9 && info.Text is { IsOutline: false } own) own.Style9 = s9;
        double rot = info.Props.TryGetValue(0x0004, out uint rv) ? (int)rv / 65536.0 : 0;
        rot = ((rot % 360) + 360) % 360;
        info.Box = info.Box with { Rot = rot, FlipH = info.FlipH, FlipV = info.FlipV };
        // D-540 (S-1): a slide-level shape turned by [45, 135) or [225, 315) degrees stores the bounds it has once turned,
        // so its own frame is that box with width and height swapped about the same centre. Neither [MS-PPT] §2.7.1 nor
        // [MS-ODRAW] §2.3.18.5 states this; it is what real files show (a 270-degree title stored as a wide strip at the
        // top of the slide, which unswapped would stand mostly above the slide). Group shapes and shapes inside groups
        // keep their bounds as stored: no file seen shows the rule there (FORMAT-NOTES).
        if (info.ClientAnchored && (info.Flags & 0x1) == 0 && (rot >= 45 && rot < 135 || rot >= 225 && rot < 315))
        {
            Placed b = info.Box;
            info.StoredBox = b;
            double cx = b.X + b.W / 2, cy = b.Y + b.H / 2;
            info.Box = b with { X = cx - b.H / 2, Y = cy - b.W / 2, W = b.H, H = b.W };
        }
        return info;
    }

    /// <summary>[MS-ODRAW] §2.2.9 OfficeArtFOPT: <c>count</c> 6-byte entries (opid, op), then the complex data in order.</summary>
    private static void Properties(RecordReader r, ReadContext ctx, int? slide, Rec fopt, Dictionary<int, uint> props, Dictionary<int, byte[]>? complexOut)
    {
        int n = fopt.Instance;
        int complexAt = n * 6;
        if (complexAt > fopt.Length)
        {
            ctx.Warn(SlidesWarningCode.DamagedContent, "A shape's property table is truncated.", slide, Stream);
            return;
        }
        ReadOnlySpan<byte> body = r.Body(fopt);
        for (int i = 0, p = 0; i < n; i++, p += 6)
        {
            ushort opid = (ushort)(body[p] | body[p + 1] << 8);
            uint op = (uint)(body[p + 2] | body[p + 3] << 8 | body[p + 4] << 16 | body[p + 5] << 24);
            int pid = opid & 0x3FFF;
            props[pid] = op;
            if ((opid & 0x8000) != 0)
            {
                if (op > (uint)(fopt.Length - complexAt)) break;
                complexOut?.TryAdd(pid, body.Slice(complexAt, (int)op).ToArray());
                complexAt += (int)op;
            }
        }
    }

    /// <summary>The properties of each placeholder kind on a master, so a slide's placeholder inherits them.</summary>
    public static void CollectPlaceholderProps(RecordReader r, ReadContext ctx, Rec tree, Dictionary<int, Dictionary<int, uint>> into)
    {
        foreach (Rec sp in r.Children(tree, 4))
        {
            if (sp.Type != RT.SpContainer) continue;
            int placeholder = 0;
            var props = new Dictionary<int, uint>();
            foreach (Rec k in r.Children(sp, 5))
            {
                if (k.Type == RT.FOPT) Properties(r, ctx, -1, k, props, null);
                if (k.Type == RT.ClientData)
                    foreach (Rec c in r.Children(k, 6))
                        if (c.Type == RT.OEPlaceholderAtom && c.Length >= 8) placeholder = r.Body(c)[4];
            }
            if (placeholder != 0) into.TryAdd(placeholder, props);
        }
    }

    private TextBlock? Text(Rec box, int depth)
    {
        TextBlock? block = null;
        foreach (Rec k in _r.Children(box, depth))
        {
            if (k.Type == RT.TextHeaderAtom) block = new TextBlock((int)_r.U32(k, 0));
            else if (k.Type == RT.OutlineTextRefAtom)
            {
                int idx = _r.I32(k, 0);
                if (idx >= 0 && idx < _texts.Count) block = _texts[idx];
                else _ctx.Warn(SlidesWarningCode.DamagedContent, "A shape refers to slide text that does not exist.", _slide, Stream);
            }
            else block?.Add(k, _r);
        }
        if (block?.Text is string t) _ctx.CountText(t.Length, Stream);
        return block?.Text is null ? null : block;
    }

    // ---- Shapes -------------------------------------------------------------------------------------------

    private SlideShape? Shape(Rec sp, Placement placement, int depth)
    {
        int n = _count();
        if (_ctx.Options.MaxShapesPerSlide is int max && n > max) throw _ctx.Limit(SlidesLimit.ShapesPerSlide, n, max, Stream);
        ShapeInfo info = Info(sp, depth);
        if (info.Deleted) return null;
        if ((info.Flags & 0x400) != 0) return null;   // a background shape
        if (_origin == ShapeOrigin.Master && info.Placeholder != 0) return null;   // master placeholders are templates
        if (info.Placeholder != 0 && _master?.PlaceholderProps.TryGetValue(MasterPlaceholder(info.Placeholder), out Dictionary<int, uint>? mp) == true)
        {
            var merged = new Dictionary<int, uint>(mp!);
            foreach (var kv in info.Props) merged[kv.Key] = kv.Value;
            info.Props = merged;
        }
        Placed box = placement.ToSlide(info.Box);
        info.StoredSlideBox = info.StoredBox is Placed stored ? placement.ToSlide(stored) : null;
        TextBody? text = info.Text is null ? null : Body(info.Text, info.Props, info.Placeholder);
        // An empty placeholder is not drawn. D-540 (S-4): a placeholder holding an embedded object (fOleShape) or a
        // picture (pib) is not empty, even with no text: before 1.2.0 such charts were dropped with no warning.
        bool holdsObject = (info.Flags & 0x10) != 0 || info.Props.ContainsKey(0x0104);
        if (info.Placeholder != 0 && !holdsObject && (text is null || text.IsEmpty)) return null;

        long w = (long)Math.Round(box.W), h = (long)Math.Round(box.H);
        // A picture frame (type 75) is a picture unless it is an embedded object with no stored picture: that one is
        // reported as an embedded object below (D-540).
        if (info.Props.ContainsKey(0x0104) || info.Type == 75 && (info.Flags & 0x10) == 0)
        {
            // pib ([MS-ODRAW] §2.3.23.1): the 1-based BStore entry; pictureTransparency is not alpha, so alpha stays 100.
            // pibName with pibFlags File or URL ([MS-ODRAW] §2.3.23.7 to §2.3.23.9, §2.4.8): a linked picture. The target is
            // reported and never fetched; a stored copy, when there is one, is still shown.
            string? linked = null;
            uint pibFlags = info.Props.TryGetValue(0x0106, out uint pf) ? pf : 0;
            if ((pibFlags & 3) is 1 or 2 && info.Complex.TryGetValue(0x0105, out byte[]? nameBytes) && WString(nameBytes) is { Length: > 0 } target)
            {
                linked = target;
                _pc.External.Add(new ExternalReference(ExternalReferenceKind.LinkedImage, target, Stream));
            }
            SlideImage? image = info.Props.TryGetValue(0x0104, out uint pib) ? Picture((int)pib, linked) : null;
            if ((info.Flags & 0x10) != 0)
                _ctx.Warn(SlidesWarningCode.ContentNotDrawn, "An embedded object is shown by its stored picture; the object itself (a chart, for example) is not opened.",
                    _slide, Stream, SlidesWarningFeatures.UnsupportedShape);
            if (image is null && linked is not null) image = new SlideImage(null, null, ImageType.Unknown, 0, linked);
            if (image is null && !info.Props.ContainsKey(0x0104))
                _ctx.Warn(SlidesWarningCode.MissingPart, "A picture shape names no picture; it is kept without an image.", _slide, Stream);
            return new PictureShape(Common(info, box), image, Crop(info), Geometry("rect", info, w, h), NoFill.Instance, Line(info), 100)
            {
                Adjustments = PictureAdjustments(info.Props),
            };
        }
        if ((info.Flags & 0x10) != 0)
        {
            _ctx.Warn(SlidesWarningCode.ContentNotDrawn, "An embedded object is not opened.", _slide, Stream, SlidesWarningFeatures.UnsupportedShape);
            return new UnsupportedShape(Common(info, box), UnsupportedKind.EmbeddedObject, null, null);
        }
        if (GeometryText(info) is TextBody art)
        {
            // r3 (Checker F-1): the shape's own text box, when it has one, is kept after the WordArt lines. Before r3 it
            // was dropped with no warning.
            if (text is not null && !text.IsEmpty)
            {
                var all = new List<TextParagraph>(art.Paragraphs);
                all.AddRange(text.Paragraphs);
                art = new TextBody(art.Properties, all);
                _ctx.Warn(SlidesWarningCode.ContentNotDrawn,
                    "A WordArt shape also has its own text box; both texts are kept in the shape's text (the WordArt lines first), laid out with the WordArt's settings.",
                    _slide, Stream, SlidesWarningFeatures.TextEffect);
            }
            // D-540 (S-2): WordArt. The shape's fill and line paint the letters, so the box itself has neither.
            ShapeGeometry frame = GeometryBuilder.FromPreset("rect", new List<GuideDef>(), w, h, _ctx, Stream, _slide);
            return new AutoShape(Common(info, box), frame, NoFill.Instance, LineStyle.None, art, false);
        }
        string preset = Preset(info.Type, out bool line);
        ShapeGeometry geo = Geometry(preset, info, w, h);
        if (line || info.Connector) return new ConnectorShape(Common(info, box), geo, Line(info));
        return new AutoShape(Common(info, box), geo, Fill(info.Props), Line(info), text, info.Type == 202);
    }

    /// <summary>A picture from the document's store, or null (the store has warned) when it cannot be shown.</summary>
    private SlideImage? Picture(int pib, string? linked = null)
    {
        if (_pc.Pictures is PptImageStore store) return store.Image(pib, _ctx, _slide, linked);
        _ctx.Warn(SlidesWarningCode.MissingPart, "The presentation has no picture list; the picture is kept without its image.", _slide, Stream);
        return null;
    }

    /// <summary>The master placeholder a slide placeholder inherits from ([MS-PPT] §2.13.21 PlaceholderEnum).</summary>
    private static int MasterPlaceholder(int p) => p switch
    {
        0x0D or 0x11 => 0x01,
        0x0F => 0x03,
        0x10 => 0x04,
        0x0C => 0x06,
        0x0B => 0x05,
        _ => p <= 0x0A ? p : 0x02,
    };

    private ShapeGeometry Geometry(string preset, ShapeInfo info, long w, long h)
    {
        var adjust = new List<GuideDef>();
        if (preset is "wedgeRectCallout" or "wedgeRoundRectCallout" or "wedgeEllipseCallout")
        {
            // D-540 (S-3): adjustValue and adjust2Value are the pointer's tip, x and y, in the shape's 21,600-unit space
            // (seen in real files, checked against where the tip is drawn); the ECMA-376 presets take the tip as an offset
            // from the centre in 1/100,000 of the width and height. Neither stored: the preset's default (FORMAT-NOTES).
            if (info.Props.TryGetValue(0x0147, out uint ax))
                adjust.Add(new GuideDef("adj1", "val " + ((long)Math.Round(((int)ax - 10800) / 21600.0 * 100000)).ToString(CultureInfo.InvariantCulture)));
            if (info.Props.TryGetValue(0x0148, out uint ay))
                adjust.Add(new GuideDef("adj2", "val " + ((long)Math.Round(((int)ay - 10800) / 21600.0 * 100000)).ToString(CultureInfo.InvariantCulture)));
            return GeometryBuilder.FromPreset(preset, adjust, w, h, _ctx, Stream, _slide);
        }
        if (SingleAdjust.Contains(preset) && info.Props.TryGetValue(0x0147, out uint adj))
        {
            long v = (long)Math.Round((int)adj / 21600.0 * 100000);
            adjust.Add(new GuideDef("adj", "val " + v.ToString(CultureInfo.InvariantCulture)));
        }
        return GeometryBuilder.FromPreset(preset, adjust, w, h, _ctx, Stream, _slide);
    }

    /// <summary>Presets whose single .ppt adjust value maps linearly (value / 21,600 → adj / 100,000). Others keep the
    /// preset's default (FORMAT-NOTES).</summary>
    private static readonly HashSet<string> SingleAdjust = new(StringComparer.Ordinal)
    {
        "roundRect", "triangle", "parallelogram", "octagon", "plus", "can", "cube", "donut", "chevron", "homePlate", "plaque", "sun", "moon",
    };

    private static CropRect Crop(ShapeInfo info)
    {
        double F(int pid) => info.Props.TryGetValue(pid, out uint v) ? (int)v / 65536.0 : 0;
        return new CropRect(F(0x0102), F(0x0100), F(0x0103), F(0x0101));
    }

    private ShapeCommon Common(ShapeInfo info, Placed box)
    {
        string? name = info.Complex.TryGetValue(0x0380, out byte[]? nb) ? WString(nb) : null;
        string? descr = info.Complex.TryGetValue(0x0381, out byte[]? db) ? WString(db) : null;
        bool hidden = info.Props.TryGetValue(0x03BF, out uint g) && (g & 0x00020000) != 0 && (g & 0x2) != 0;
        // D-505: Shadow Style Boolean Properties ([MS-ODRAW] §2.3.13.23, 0x023F): fShadow (bit 1) when fUsefShadow (bit 17)
        // is set. Shadows are not in the model, so they are reported once per slide.
        if (info.Props.TryGetValue(0x023F, out uint sh) && (sh & 0x00020000) != 0 && (sh & 0x2) != 0)
            _ctx.WarnOnce(SlidesWarningFeatures.ShapeEffect, SlidesWarningCode.ContentNotDrawn,
                "Shape shadows are not in the model; the shapes are drawn without them.", _slide, Stream);
        return new ShapeCommon
        {
            Id = info.Id.ToString(CultureInfo.InvariantCulture),
            Name = name,
            AltText = descr,
            Hidden = hidden,
            Bounds = box.Rect,
            StoredBounds = info.StoredSlideBox?.Rect,
            Rotation = box.Rot,
            FlipH = box.FlipH,
            FlipV = box.FlipV,
            Origin = _origin,
            Placeholder = info.Placeholder != 0 ? new PlaceholderInfo(PlaceholderType(info.Placeholder), null) : null,
            Hyperlink = info.ClickInfo is Rec ci ? Link(ci) : null,
        };
    }

    private static string WString(byte[] b)
    {
        string s = Encoding.Unicode.GetString(b, 0, b.Length & ~1);
        int z = s.IndexOf('\0');
        return z >= 0 ? s[..z] : s;
    }

    /// <summary>[MS-PPT] §2.13.21 PlaceholderEnum → the model's placeholder type names.</summary>
    private static string PlaceholderType(int p) => p switch
    {
        0x01 or 0x0D or 0x11 => "title",
        0x03 or 0x0F => "ctrTitle",
        0x04 or 0x10 => "subTitle",
        0x02 or 0x0E or 0x12 => "body",
        0x06 or 0x0C => "body",
        0x05 or 0x0B => "sldImg",
        0x07 => "dt",
        0x08 => "sldNum",
        0x09 => "ftr",
        0x0A => "hdr",
        0x13 or 0x19 => "obj",
        0x14 => "chart",
        0x15 => "tbl",
        0x16 => "clipArt",
        0x17 => "dgm",
        0x18 => "media",
        0x1A => "pic",
        _ => "obj",
    };

    /// <summary>MSOSPT shape types ([MS-ODRAW] §2.4.24) to ECMA-376 preset names. Unlisted types draw as a rectangle with a warning.</summary>
    /// <summary>
    /// D-540 (S-2): a shape's geometry text (WordArt), [MS-ODRAW] §2.3.22, as a text body, or null when it has none.
    /// Geometry text is on when the Geometry Text Boolean Properties (§2.3.22.10, 0x00FF; the first-listed field is the
    /// most significant bit, as in every boolean property set) have fUsefGtext (bit 30) and fGtext (bit 14) set and
    /// gtextUNICODE (§2.3.22.1/.2, 0x00C0) is stored. The text is kept exactly; each CR LF, CR or LF starts a
    /// paragraph. gtextFont (§2.3.22.6/.7, 0x00C5) is the typeface, gtextSize (§2.3.22.4, 0x00C3; default 36 pt) the
    /// size, gtextAlign (§2.3.22.3, 0x00C2; default centre) the alignment, and the bold, italic, underline, small-caps,
    /// shadow and strikethrough bits apply when their fUse bit is set. The shape's fill and line paint the letters. A
    /// plain text shape (type 136, msosptTextPlainText, §2.4.24) carries the "textPlain" warp, as a .pptx WordArt
    /// does; the shaping, stretching and letter spacing of WordArt are not applied, and a warning says so.
    /// </summary>
    private TextBody? GeometryText(ShapeInfo info)
    {
        if (!info.Props.TryGetValue(0x00FF, out uint gb) || (gb & (1u << 30)) == 0 || (gb & (1u << 14)) == 0) return null;
        if (!info.Complex.TryGetValue(0x00C0, out byte[]? tb)) return null;
        string all = WString(tb);
        _ctx.CountText(all.Length, Stream);
        bool Flag(int use, int value) => (gb & (1u << use)) != 0 && (gb & (1u << value)) != 0;
        string? face = info.Complex.TryGetValue(0x00C5, out byte[]? fb) && WString(fb) is { Length: > 0 } fn ? fn : null;
        double size = info.Props.TryGetValue(0x00C3, out uint gs) ? (int)gs / 65536.0 : 36;
        size = _ctx.InRange(size, 1, 4000, "A WordArt font size", _slide, Stream);
        TextAlignment align = (info.Props.TryGetValue(0x00C2, out uint ga) ? ga : 1) switch
        {
            0 or 4 or 5 => TextAlignment.Justify,
            2 => TextAlignment.Left,
            3 => TextAlignment.Right,
            _ => TextAlignment.Center,
        };
        LineStyle line = Line(info);
        var font = new TextFont(face, null, null, null, size, Flag(21, 5), Flag(20, 4), Flag(19, 3) ? "sng" : "none",
            Flag(16, 0) ? TextStrike.Single : TextStrike.None, 0, Flag(17, 1) ? TextCaps.Small : TextCaps.None, 0, Fill(info.Props), null, null)
        {
            Outline = line.Fill is NoFill ? null : line,
            Shadow = Flag(18, 2),
        };
        var paragraphs = new List<TextParagraph>();
        foreach (string lineText in all.Replace("\r\n", "\n").Split('\r', '\n'))
        {
            var runs = new List<TextRun>();
            if (lineText.Length > 0) runs.Add(new TextRun(TextRunKind.Text, lineText, font, null, null));
            paragraphs.Add(new TextParagraph(0, align, false, 0, 0, 0, TextSpacing.Pct(100), TextSpacing.Pt(0), TextSpacing.Pt(0),
                TextBullet.None, Array.Empty<TabStop>(), runs, font));
        }
        bool vertical = Flag(2, 18);
        var props = new TextBodyProperties(new EmuInsets(0, 0, 0, 0), TextAnchor.Middle, false, false,
            vertical ? TextDirection.Vertical : TextDirection.Horizontal, 0, 1, 0, TextAutoFit.None, 1, 0, false)
        {
            Warp = info.Type == 136 ? new TextWarp("textPlain", new Dictionary<string, long>()) : null,
        };
        _ctx.WarnOnce(SlidesWarningFeatures.TextEffect, SlidesWarningCode.ContentNotDrawn,
            "WordArt is laid out as plain text: its shape, stretching and letter spacing are not applied.", _slide, Stream);
        return new TextBody(props, paragraphs);
    }

    private string Preset(int type, out bool line)
    {
        line = type is 20 or 32 or 33 or 34 or 35 or 36 or 37 or 38 or 39 or 40;
        string? p = PresetName(type);
        if (p is null)
        {
            _ctx.Warn(SlidesWarningCode.GeometryFallback, $"The .ppt shape type {type} has no outline here; its bounding box is drawn.", _slide, Stream);
            return "rect";
        }
        return p;
    }

    /// <summary>The ECMA-376 preset name for an MSOSPT shape type, or null when there is none.</summary>
    internal static string? PresetName(int type)
    {
        return type switch
        {
            0 or 1 or 75 or 202 => "rect",
            2 => "roundRect",
            3 => "ellipse",
            4 => "diamond",
            5 => "triangle",
            6 => "rtTriangle",
            7 => "parallelogram",
            8 => "trapezoid",
            9 => "hexagon",
            10 => "octagon",
            11 => "plus",
            12 => "star5",
            13 => "rightArrow",
            15 => "homePlate",
            16 => "cube",
            20 => "line",
            21 => "plaque",
            22 => "can",
            23 => "donut",
            32 => "straightConnector1",
            33 => "bentConnector2",
            34 => "bentConnector3",
            35 => "bentConnector4",
            36 => "bentConnector5",
            37 => "curvedConnector2",
            38 => "curvedConnector3",
            39 => "curvedConnector4",
            40 => "curvedConnector5",
            55 => "chevron",
            56 => "pentagon",
            61 => "wedgeRectCallout",
            62 => "wedgeRoundRectCallout",
            63 => "wedgeEllipseCallout",
            66 => "leftArrow",
            67 => "downArrow",
            68 => "upArrow",
            69 => "leftRightArrow",
            70 => "upDownArrow",
            73 => "lightningBolt",
            74 => "heart",
            183 => "sun",
            184 => "moon",
            _ => null,
        };
    }

    // ---- Paint --------------------------------------------------------------------------------------------

    /// <summary>[MS-ODRAW] §2.2.2 OfficeArtCOLORREF: RGB, or (fSchemeIndex) an index into the slide's colour scheme;
    /// a system colour is reported as stored with black and a warning.</summary>
    /// <summary>
    /// An OfficeArtCOLORREF ([MS-ODRAW] §2.2.2) of a shape whose properties are <paramref name="props"/>: an RGB value,
    /// a scheme index (fSchemeIndex), or a system index (fSysIndex). A system index of 0x00F0 to 0x00F7 names another
    /// colour of the same shape (fill, line, shadow, the two background colours), and its high byte may add one of the
    /// modifications of §2.2.2 (darken, lighten, add, subtract or reverse-subtract grey, threshold) with the blue byte
    /// as its parameter, then invert or toggle the high bit, after an optional conversion to grey. Indices below
    /// 0x00F0 name a colour of the viewer's operating-system theme, which the file does not store: such a colour is
    /// shown as black with a warning, its stored value kept (build-notes point 11).
    /// </summary>
    private SlideColor ColorRef(uint v, Dictionary<int, uint>? props, int depth = 0)
    {
        string stored = v.ToString("X8", CultureInfo.InvariantCulture);
        byte flags = (byte)(v >> 24);
        if ((flags & 0x08) != 0)
        {
            int i = (int)(v & 0xFF);
            if (i < _scheme.Length) return _scheme[i];
        }
        if ((flags & 0x10) != 0)
        {
            int index = (int)(v & 0xFFFF);
            int baseIndex = index & 0x00FF, mods = index & 0xFF00;
            byte param = (byte)(v >> 16);
            SlideColor? src = props is not null && depth < 2 && baseIndex >= 0xF0 ? ShapeColor(baseIndex, props, depth + 1) : null;
            if (src is null)
            {
                _ctx.Warn(SlidesWarningCode.UnresolvedReference, "A system colour of the viewer's theme is shown as black.", _slide, Stream);
                return new SlideColor(0, 0, 0, 255, ColorSource.System, null, stored, SlideColor.NoTransforms);
            }
            return Modify(src, mods, param, stored);
        }
        if ((flags & 0x01) != 0)
        {
            _ctx.Warn(SlidesWarningCode.UnresolvedReference, "A palette colour is shown as black.", _slide, Stream);
            return new SlideColor(0, 0, 0, 255, ColorSource.System, null, stored, SlideColor.NoTransforms);
        }
        return SlideColor.FromRgb((byte)v, (byte)(v >> 8), (byte)(v >> 16), ((byte)v).ToString("X2", CultureInfo.InvariantCulture)
            + ((byte)(v >> 8)).ToString("X2", CultureInfo.InvariantCulture) + ((byte)(v >> 16)).ToString("X2", CultureInfo.InvariantCulture));
    }

    /// <summary>The shape colour a special system index names ([MS-ODRAW] §2.2.2), with each property's default
    /// (§2.3.7.2, §2.3.7.4, §2.3.8.1, §2.3.8.3, §2.3.13.2). Null for 0x00F4 (the editor's last-used colour, not stored).</summary>
    private SlideColor? ShapeColor(int index, Dictionary<int, uint> props, int depth)
    {
        bool hasFill = !(props.TryGetValue(0x01BF, out uint fb) && (fb & 0x00100000) != 0 && (fb & 0x10) == 0);
        bool hasLine = !(props.TryGetValue(0x01FF, out uint lb) && (lb & 0x00080000) != 0 && (lb & 0x8) == 0);
        SlideColor Prop(int pid, uint dflt) => ColorRef(props.TryGetValue(pid, out uint c) ? c : dflt, props, depth);
        return index switch
        {
            0xF0 => Prop(0x0181, 0x00FFFFFF),
            0xF1 => hasLine ? Prop(0x01C0, 0x00000000) : Prop(0x0181, 0x00FFFFFF),
            0xF2 => Prop(0x01C0, 0x00000000),
            0xF3 => Prop(0x0201, 0x00808080),
            0xF5 => Prop(0x0183, 0x00FFFFFF),
            0xF6 => Prop(0x01C2, 0x00FFFFFF),
            0xF7 => hasFill ? Prop(0x0181, 0x00FFFFFF) : Prop(0x01C0, 0x00000000),
            _ => null,
        };
    }

    /// <summary>
    /// The modifications of [MS-ODRAW] §2.2.2 on a resolved colour, channel by channel on its 0-255 values, recorded as
    /// transforms on the result. Darken scales towards black by p/255 and lighten towards white (0xFF leaves the colour
    /// unchanged); add, subtract and reverse-subtract clamp to 0-255; threshold sets each channel to 0 below p, else
    /// 255. Grey conversion (0x8000, applied first) uses the Rec. 601 luma weights, which the specification does not
    /// name (FORMAT-NOTES, to be checked against real decks).
    /// </summary>
    private static SlideColor Modify(SlideColor c, int mods, byte p, string stored)
    {
        int r = c.R, g = c.G, b = c.B;
        var t = new List<ColorTransform>(c.Transforms);
        if ((mods & 0x8000) != 0)
        {
            r = g = b = (int)Math.Round(0.299 * r + 0.587 * g + 0.114 * b, MidpointRounding.AwayFromZero);
            t.Add(new ColorTransform("ppt-gray", 0));
        }
        int op = mods & 0x0F00;
        static int Clamp(int x) => Math.Clamp(x, 0, 255);
        int Apply(int ch) => op switch
        {
            0x0100 => (int)Math.Round(ch * p / 255.0, MidpointRounding.AwayFromZero),
            0x0200 => 255 - (int)Math.Round((255 - ch) * p / 255.0, MidpointRounding.AwayFromZero),
            0x0300 => Clamp(ch + p),
            0x0400 => Clamp(ch - p),
            0x0500 => Clamp(p - ch),
            0x0600 => ch < p ? 0 : 255,
            _ => ch,
        };
        string? name = op switch
        {
            0x0100 => "ppt-darken", 0x0200 => "ppt-lighten", 0x0300 => "ppt-add", 0x0400 => "ppt-subtract",
            0x0500 => "ppt-reverse-subtract", 0x0600 => "ppt-threshold", _ => null,
        };
        if (name is not null)
        {
            r = Apply(r); g = Apply(g); b = Apply(b);
            t.Add(new ColorTransform(name, p));
        }
        if ((mods & 0x2000) != 0) { r = 255 - r; g = 255 - g; b = 255 - b; t.Add(new ColorTransform("ppt-invert", 0)); }
        if ((mods & 0x4000) != 0) { r ^= 0x80; g ^= 0x80; b ^= 0x80; t.Add(new ColorTransform("ppt-invert-high-bit", 0)); }
        return new SlideColor((byte)r, (byte)g, (byte)b, c.A, c.Source, c.SchemeName, stored, t);
    }

    private SlideColor TextColor(PptColor c)
        => c.SchemeIndex >= 0 && c.SchemeIndex < _scheme.Length ? _scheme[c.SchemeIndex] : SlideColor.FromRgb(c.R, c.G, c.B, $"{c.R:X2}{c.G:X2}{c.B:X2}");

    /// <summary>The fill ([MS-ODRAW] §2.3.7): solid, pattern, gradients (shade types) and picture or texture fills.</summary>
    private SlideFill Fill(Dictionary<int, uint> props)
    {
        bool filled = true;
        if (props.TryGetValue(0x01BF, out uint fb) && (fb & 0x00100000) != 0) filled = (fb & 0x10) != 0;
        if (!filled) return NoFill.Instance;
        uint type = props.TryGetValue(0x0180, out uint ft) ? ft : 0;
        SlideColor c = ColorRef(props.TryGetValue(0x0181, out uint fc) ? fc : 0x00FFFFFF, props);
        if (props.TryGetValue(0x0182, out uint op)) c = c with { A = (byte)Math.Round(_ctx.InRange(op, 0, 65536, "A fill opacity (fillOpacity)", _slide, "PowerPoint Document") / 65536.0 * 255) };
        SlideColor back = ColorRef(props.TryGetValue(0x0183, out uint bc) ? bc : 0x00FFFFFF, props);
        switch (type)
        {
            case 0:
                return new SolidFill(c);
            case 1:
                // The pattern bitmap is the fill's BLIP (fillBlip), as for texture and picture fills (D-505: kept).
                return new PatternFill("ppt-pattern", c, back) { Image = props.TryGetValue(0x0186, out uint pbl) ? Picture((int)pbl) : null };
            case 2:
            case 3:
            {
                // fillBlip ([MS-ODRAW] §2.3.7.14): the BStore entry of a texture (2, tiled) or picture (3, stretched) fill.
                SlideImage? image = props.TryGetValue(0x0186, out uint fbl) ? Picture((int)fbl) : null;
                return new PictureFill(image, type == 2, CropRect.None, null, c.A * 100 / 255);
            }
            case 9:
                // msofillBackground ([MS-ODRAW] §2.4.11): "a fill that matches the background fill". D-505: it was drawn as
                // a gradient. The slide's own background for slide shapes, the master's for master shapes; none when
                // there is none (the background then shows through, which is the same picture).
                return ShapeBackground ?? NoFill.Instance;
            default:
            {
                double angle = props.TryGetValue(0x018B, out uint fa) ? (int)fa / 65536.0 : 0;
                int focus = props.TryGetValue(0x018C, out uint ff) ? (int)ff : 0;
                var stops = focus switch
                {
                    100 or -100 => new List<GradientStop> { new(0, back), new(1, c) },
                    50 or -50 => new List<GradientStop> { new(0, back), new(0.5, c), new(1, back) },
                    _ => new List<GradientStop> { new(0, c), new(1, back) },
                };
                GradientKind kind = type is 5 or 6 or 7 ? GradientKind.Rectangle : GradientKind.Linear;
                return new GradientFill(stops, kind, ((90 - angle) % 360 + 360) % 360, false, 0.5, 0.5, 0.5, 0.5, true);
            }
        }
    }

    /// <summary>The background a shape with a background fill (fill type 9) shows: set before the shapes are built.</summary>
    public SlideFill? ShapeBackground { get; set; }

    /// <summary>
    /// A picture shape's adjustments from the Blip property set, as stored (D-505; [MS-ODRAW] §2.3.23):
    /// pictureTransparent (0x0107, an OfficeArtCOLORREF), pictureContrast (0x0108, default 0x10000 = no change),
    /// pictureBrightness (0x0109, default 0 = no change), and the greyscale and black-and-white bits of the Blip Boolean
    /// Properties (0x013F; value bits 2 and 1, each used only when its fUse bit, 18 and 17, is set).
    /// </summary>
    private IReadOnlyList<PictureAdjustment> PictureAdjustments(Dictionary<int, uint> props)
    {
        var list = new List<PictureAdjustment>();
        static Dictionary<string, string> One(string v) => new(StringComparer.Ordinal) { ["value"] = v };
        if (props.TryGetValue(0x0107, out uint tr))
            list.Add(new PictureAdjustment("ppt:pictureTransparent", One(tr.ToString("X8", CultureInfo.InvariantCulture)), new[] { ColorRef(tr, props) }));
        if (props.TryGetValue(0x0108, out uint ct))
            list.Add(new PictureAdjustment("ppt:pictureContrast", One(((int)ct).ToString(CultureInfo.InvariantCulture)), Array.Empty<SlideColor>()));
        if (props.TryGetValue(0x0109, out uint br))
            list.Add(new PictureAdjustment("ppt:pictureBrightness", One(((int)br).ToString(CultureInfo.InvariantCulture)), Array.Empty<SlideColor>()));
        if (props.TryGetValue(0x013F, out uint bb))
        {
            var none = new Dictionary<string, string>(StringComparer.Ordinal);
            if ((bb & (1u << 18)) != 0 && (bb & (1u << 2)) != 0) list.Add(new PictureAdjustment("ppt:pictureGray", none, Array.Empty<SlideColor>()));
            if ((bb & (1u << 17)) != 0 && (bb & (1u << 1)) != 0) list.Add(new PictureAdjustment("ppt:pictureBiLevel", none, Array.Empty<SlideColor>()));
        }
        return list.Count == 0 ? Array.Empty<PictureAdjustment>() : list;
    }

    public SlideFill? BackgroundFill(Rec sp)
    {
        var props = new Dictionary<int, uint>();
        foreach (Rec k in _r.Children(sp, 4))
            if (k.Type == RT.FOPT) Properties(_r, _ctx, _slide, k, props, null);
        return props.Count == 0 ? null : Fill(props);
    }

    private LineStyle Line(ShapeInfo info)
    {
        bool on = true;
        if (info.Props.TryGetValue(0x01FF, out uint lb) && (lb & 0x00080000) != 0) on = (lb & 0x8) != 0;
        if (!on) return LineStyle.None;
        SlideColor c = ColorRef(info.Props.TryGetValue(0x01C0, out uint lc) ? lc : 0, info.Props);
        long width = info.Props.TryGetValue(0x01CB, out uint lw) ? lw : 9525;
        string dash = (info.Props.TryGetValue(0x01CE, out uint ld) ? ld : 0) switch
        {
            1 => "sysDash", 2 => "sysDot", 3 => "sysDashDot", 4 => "sysDashDotDot", 5 => "dot", 6 => "dash",
            7 => "lgDash", 8 => "dashDot", 9 => "lgDashDot", 10 => "lgDashDotDot", _ => "solid",
        };
        LineEnd? End(int typePid, int widthPid, int lengthPid)
        {
            uint t = info.Props.TryGetValue(typePid, out uint v) ? v : 0;
            string? type = t switch { 1 => "triangle", 2 => "stealth", 3 => "diamond", 4 => "oval", 5 => "arrow", _ => null };
            if (type is null) return null;
            string Size(int pid) => (info.Props.TryGetValue(pid, out uint s) ? s : 1) switch { 0 => "sm", 2 => "lg", _ => "med" };
            return new LineEnd(type, Size(widthPid), Size(lengthPid));
        }
        LineCap cap = (info.Props.TryGetValue(0x01D7, out uint lcap) ? lcap : 2) switch { 0 => LineCap.Round, 1 => LineCap.Square, _ => LineCap.Flat };
        LineJoin join = (info.Props.TryGetValue(0x01D6, out uint lj) ? lj : 2) switch { 0 => LineJoin.Bevel, 1 => LineJoin.Miter, _ => LineJoin.Round };
        return new LineStyle(width, new SolidFill(c), dash, null, cap, join, 8, "sng",
            End(0x01D0, 0x01D2, 0x01D3), End(0x01D1, 0x01D4, 0x01D5));
    }

    // ---- Links --------------------------------------------------------------------------------------------

    /// <summary>[MS-PPT] §2.7.1 InteractiveInfoAtom inside an InteractiveInfo container: the action and the hyperlink.</summary>
    private SlideHyperlink? Link(Rec container)
    {
        Rec? atom = _r.Child(container, RT.InteractiveInfoAtom, 6);
        if (atom is not Rec a || a.Length < 16) return null;
        uint linkId = _r.U32(a, 4);
        int action = _r.Body(a)[8];
        int jump = _r.Body(a)[10];
        if (action == 3)
        {
            string target = jump switch { 1 => "nextslide", 2 => "previousslide", 3 => "firstslide", 4 => "lastslide", 5 => "lastslideviewed", 6 => "endshow", _ => "none" };
            return new SlideHyperlink(HyperlinkKind.Action, null, null, "ppaction://hlinkshowjump?jump=" + target, null);
        }
        if (action != 4 || !_pc.Links.TryGetValue(linkId, out var link)) return action == 0 ? null : new SlideHyperlink(HyperlinkKind.Action, null, null, "ppt-action:" + action, null);
        if (link.Target is not null) return new SlideHyperlink(HyperlinkKind.External, link.Target, null, null, null);
        if (link.Location is string loc)
        {
            // A jump to a slide is stored as "slideId,slideNumber,title".
            int comma = loc.IndexOf(',');
            if (comma > 0 && uint.TryParse(loc.AsSpan(0, comma), NumberStyles.None, CultureInfo.InvariantCulture, out uint sid)
                && _pc.SlideIndexById.TryGetValue(sid, out int idx))
                return new SlideHyperlink(HyperlinkKind.Slide, null, idx, null, null);
            return new SlideHyperlink(HyperlinkKind.Action, null, null, loc, null);
        }
        return null;
    }

    // ---- Text ---------------------------------------------------------------------------------------------

    /// <summary>The master text style chain for a text type and level: the level, the lower levels, the text type
    /// this type is based on (centred body → body, centred title → title, half and quarter body → body), and the
    /// document's defaults.</summary>
    private (Pf Pf, Cf Cf) MasterLevel(int textType, int level)
    {
        Pf pf = new();
        Cf cf = new();
        void Apply(Dictionary<int, List<(Pf Pf, Cf Cf)>>? styles, int type)
        {
            if (styles is null || !styles.TryGetValue(type, out var levels)) return;
            for (int i = Math.Min(level, levels.Count - 1); i >= 0; i--)
            {
                pf = pf.Over(levels[i].Pf);
                cf = cf.Over(levels[i].Cf);
            }
        }
        Apply(_master?.Styles, textType);
        int basis = textType switch { 5 or 7 or 8 => 1, 6 => 0, _ => -1 };
        if (basis >= 0) Apply(_master?.Styles, basis);
        Apply(_pc.DefaultStyles, textType);
        if (basis >= 0) Apply(_pc.DefaultStyles, basis);
        Apply(_pc.DefaultStyles, 4);
        if (_pc.DefaultPf is Pf dp) pf = pf.Over(dp);
        if (_pc.DefaultCf is Cf dc) cf = cf.Over(dc);
        return (pf, cf);
    }

    private TextFont Font(Cf cf)
    {
        string? Face(int? i) => i is int k && k >= 0 && k < _pc.Fonts.Count ? _pc.Fonts[k] : null;
        SlideColor color = cf.Color is PptColor c ? TextColor(c) : _scheme.Length > 1 ? _scheme[1] : SlideColor.FromRgb(0, 0, 0, null);
        // With no font set at any level, the first font of the collection is the default (font reference 0).
        return new TextFont(Face(cf.Font ?? 0), Face(cf.EastAsianFont), Face(cf.ComplexFont), Face(cf.SymbolFont),
            _ctx.InRange(cf.Size ?? 18, 1, 4000, "A font size", _slide, "PowerPoint Document"), cf.Bold ?? false, cf.Italic ?? false, cf.Underline == true ? "sng" : "none",
            TextStrike.None, cf.Position ?? 0, TextCaps.None, 0, new SolidFill(color), null, null)
            {
                // D-505: read from the character style ([MS-PPT] §2.9.16) and, before, thrown away.
                Shadow = cf.Shadow ?? false,
                Emboss = cf.Emboss ?? false,
            };
    }

    private TextBody Body(TextBlock block, Dictionary<int, uint> props, int placeholder)
    {
        string text = block.Text ?? "";
        List<(int Count, int Level, Pf Pf)> pfRuns;
        List<(int Count, Cf Cf)> cfRuns;
        if (block.Style is Rec st)
            (pfRuns, cfRuns) = PptFormat.ReadStyleTextProp(_r.Data, st.Offset, st.End, text.Length);
        else
            (pfRuns, cfRuns) = (new(), new());
        int textType = block.Type;
        if (placeholder is 0x0D or 0x01 or 0x11) textType = textType == 6 ? 6 : 0;

        // Automatic numbering ([MS-PPT] §2.9.67): consecutive character runs with the same fontStyle.pp9rt form a
        // sequence; each sequence takes the next StyleTextProp9 item whose index modulo 16 is that pp9rt, items in
        // between being ignored. Text with no character runs is one sequence with pp9rt 0.
        List<Pf9>? items = block.Style9 is Rec s9 ? PptFormat.ReadStyleTextProp9(_r.Data, s9.Offset, s9.End) : null;
        var runPf9 = new Pf9?[cfRuns.Count];
        Pf9? noRunsPf9 = null;
        if (items is { Count: > 0 })
        {
            int item = 0;
            for (int k = 0; k < cfRuns.Count;)
            {
                int rt = cfRuns[k].Cf.Pp9rt, j = k;
                while (j < cfRuns.Count && cfRuns[j].Cf.Pp9rt == rt) j++;
                while (item < items.Count && item % 16 != rt) item++;
                if (item < items.Count) { for (int x = k; x < j; x++) runPf9[x] = items[item]; item++; }
                k = j;
            }
            if (cfRuns.Count == 0) noRunsPf9 = items[0];
        }
        var numbering = new AutoNumberCounter();

        // Per-character run indexes, fields and links.
        int[] cfAt = Index(cfRuns.ConvertAll(r => r.Count), text.Length);
        int[] linkAt = new int[text.Length];
        for (int i = 0; i < block.Links.Count; i++)
        {
            (int b, int e, _) = block.Links[i];
            for (int k = Math.Max(0, b); k < Math.Min(e, text.Length); k++) linkAt[k] = i + 1;
        }
        var fieldAt = new Dictionary<int, string>();
        foreach ((int pos, string kind) in block.Fields) if (pos >= 0 && pos < text.Length) fieldAt.TryAdd(pos, kind);
        var links = new SlideHyperlink?[block.Links.Count + 1];
        for (int i = 0; i < block.Links.Count; i++) links[i + 1] = Link(block.Links[i].Info);

        var paragraphs = new List<TextParagraph>();
        int start = 0, pfIndex = 0, pfUsed = 0;
        while (start <= text.Length)
        {
            int end = text.IndexOf('\r', start);
            if (end < 0) end = text.Length;
            // The paragraph's formatting run is the one covering its first character.
            while (pfIndex < pfRuns.Count && pfUsed + pfRuns[pfIndex].Count <= start) { pfUsed += pfRuns[pfIndex].Count; pfIndex++; }
            int level = pfIndex < pfRuns.Count ? pfRuns[pfIndex].Level : 0;
            Pf own = pfIndex < pfRuns.Count ? pfRuns[pfIndex].Pf : new Pf();
            (Pf mpf, Cf mcf) = MasterLevel(textType, level);
            Pf pf = own.Over(mpf);

            var runs = new List<TextRun>();
            int i = start;
            while (i < end)
            {
                char ch = text[i];
                Cf cf = (cfAt[i] >= 0 ? cfRuns[cfAt[i]].Cf : new Cf()).Over(mcf);
                TextFont font = Font(cf);
                if (ch == '\v' || ch == '\u000B')
                {
                    runs.Add(new TextRun(TextRunKind.LineBreak, "\v", font, null, null));
                    i++;
                    continue;
                }
                if (fieldAt.TryGetValue(i, out string? kind))
                {
                    runs.Add(new TextRun(TextRunKind.Field, ch.ToString(), font, links[linkAt[i]], kind));
                    i++;
                    continue;
                }
                int j = i + 1;
                while (j < end && cfAt[j] == cfAt[i] && linkAt[j] == linkAt[i] && text[j] != '\v' && !fieldAt.ContainsKey(j)) j++;
                runs.Add(new TextRun(TextRunKind.Text, text[i..j], font, links[linkAt[i]], null));
                i = j;
            }
            Cf endCf = (end < text.Length && cfAt[end] >= 0 ? cfRuns[cfAt[end]].Cf : new Cf()).Over(mcf);
            TextFont endFont = Font(endCf);
            int firstRun = start < text.Length ? cfAt[start] : text.Length > 0 ? cfAt[text.Length - 1] : -1;
            Pf9? pf9 = firstRun >= 0 ? runPf9[firstRun] : noRunsPf9;
            // Placeholder text inherits what its items do not say from the master's TextMasterStyle9Atom for its text
            // type and level, and that from the document's ([MS-PPT] §2.9.37, §2.9.67).
            if (placeholder != 0)
            {
                int l9 = Math.Min(level, 4);
                Pf9? m9 = _master is not null && _master.Styles9.TryGetValue(textType, out Pf9?[]? ml) ? ml[l9] : null;
                Pf9? d9 = _pc.DocStyles9.TryGetValue(textType, out Pf9?[]? dl) ? dl[l9] : null;
                if (m9 is not null || d9 is not null) pf9 = (pf9 ?? new Pf9()).Over((m9 ?? new Pf9()).Over(d9));
            }
            paragraphs.Add(Paragraph(pf, pf9, level, runs, runs.Count > 0 ? runs[0].Font : endFont, endFont, numbering));
            if (end >= text.Length) break;
            start = end + 1;
        }

        long Inset(int pid, long d) => props.TryGetValue(pid, out uint v) ? v : d;
        TextAnchor anchor = (props.TryGetValue(0x0087, out uint an) ? an : 0) switch
        {
            1 or 4 => TextAnchor.Middle,
            2 or 5 or 7 or 9 => TextAnchor.Bottom,
            _ => TextAnchor.Top,
        };
        bool anchorCtr = props.TryGetValue(0x0087, out uint an2) && an2 is 3 or 4 or 5 or 8 or 9;
        TextDirection dir = (props.TryGetValue(0x0088, out uint tf) ? tf : 0) switch
        {
            1 or 3 => TextDirection.Vertical,
            2 => TextDirection.Vertical270,
            5 => TextDirection.EastAsianVertical,
            _ => TextDirection.Horizontal,
        };
        bool wrap = !(props.TryGetValue(0x0085, out uint wr) && wr == 2);
        var bodyProps = new TextBodyProperties(new EmuInsets(Inset(0x0081, 91440), Inset(0x0082, 45720), Inset(0x0083, 91440), Inset(0x0084, 45720)),
            anchor, anchorCtr, wrap, dir, 0, 1, 0, TextAutoFit.None, 1, 0, false);
        return new TextBody(bodyProps, paragraphs);
    }

    /// <summary>Per character, the index of the run that covers it (or -1 past the runs).</summary>
    private static int[] Index(List<int> counts, int length)
    {
        int[] at = new int[length + 1];
        Array.Fill(at, -1);
        int p = 0;
        for (int r = 0; r < counts.Count && p <= length; r++)
            for (int k = 0; k < counts[r] && p <= length; k++) at[p++] = r;
        return at;
    }

    /// <summary>
    /// One paragraph. A bulleted paragraph whose TextPFException9 says it is automatically numbered gets a numbered
    /// bullet (same font, colour and size) in the stored scheme from the stored start; with no stored scheme, the
    /// TextAutoNumberScheme default is not given by [MS-PPT], so "arabicPeriod" from 1 is used (FORMAT-NOTES). The
    /// label is worked out by the shared counter, as for .pptx.
    /// </summary>
    private TextParagraph Paragraph(Pf pf, Pf9? pf9, int level, List<TextRun> runs, TextFont first, TextFont end, AutoNumberCounter numbering)
    {
        const double F = PptReader.EmuPerMasterUnit;
        TextAlignment align = pf.Align switch
        {
            1 => TextAlignment.Center, 2 => TextAlignment.Right, 3 => TextAlignment.Justify, 4 => TextAlignment.Distributed,
            5 => TextAlignment.ThaiDistributed, 6 => TextAlignment.JustifyLow, _ => TextAlignment.Left,
        };
        // Spacing: 0 and above is a percentage of the line; below 0 is a size in master units (eighths of a point).
        TextSpacing Sp(int? v, TextSpacing d) => v is int x ? (x >= 0 ? TextSpacing.Pct(x) : TextSpacing.Pt(-x / 8.0)) : d;
        long margin = (long)Math.Round((pf.LeftMargin ?? 0) * F);
        long indent = (long)Math.Round(((pf.Indent ?? 0) - (pf.LeftMargin ?? 0)) * F);
        TextBullet bullet = TextBullet.None;
        if (pf.HasBullet == true)
        {
            string? face = pf.BulletHasFont == true && pf.BulletFont is int bf && bf >= 0 && bf < _pc.Fonts.Count ? _pc.Fonts[bf] : first.Latin;
            SlideColor? color = pf.BulletHasColor == true && pf.BulletColor is PptColor bc ? TextColor(bc) : (first.Fill as SolidFill)?.Color;
            double? pct = null, pts = null;
            if (pf.BulletHasSize == true && pf.BulletSize is int bs) { if (bs > 0) pct = bs; else pts = -bs; }
            char ch = pf.BulletChar is char c && c != '\0' ? c : '•';
            bullet = new TextBullet(BulletKind.Character, ch.ToString(), face, color, pct, pts, null, null, 1);
            if (pf9?.HasAutoNumber == true)
            {
                string scheme = (pf9.Scheme is int sc ? Pf9.SchemeName(sc) : null) ?? "arabicPeriod";
                bullet = new TextBullet(BulletKind.AutoNumber, "", face, color, pct, pts, null, scheme, (int)_ctx.InRange(pf9.StartAt ?? 1, 1, 32767, "A numbering start", _slide, "PowerPoint Document"));
            }
            else if (pf9?.BulletBlip is int bb && bb != 0xFFFF)
            {
                // bulletBlipRef ([MS-PPT] §2.2.1): a picture bullet from the document's BlipCollection9Container. A
                // reference the collection does not have, or a damaged picture, keeps the bullet character.
                SlideImage? img = _pc.BulletBlips.TryGetValue(bb, out var at) && _pc.Pictures is PptImageStore store
                    ? store.Bullet(bb, at.Offset, at.End, _ctx, _slide) : null;
                if (img is not null) bullet = new TextBullet(BulletKind.Picture, "", face, color, pct, pts, img, null, 1);
            }
        }
        bool hasText = false;
        foreach (TextRun run in runs) if (run.Text.Length > 0) { hasText = true; break; }
        bullet = numbering.Next(bullet, level, hasText);
        var tabs = new List<TabStop>();
        foreach ((int pos, int type) in pf.Tabs ?? new List<(int, int)>())
            tabs.Add(new TabStop((long)Math.Round(pos * F), type switch { 1 => "ctr", 2 => "r", 3 => "dec", _ => "l" }));
        return new TextParagraph(level, align, pf.TextDirection == 1, margin, 0, indent, Sp(pf.LineSpacing, TextSpacing.Pct(100)),
            Sp(pf.SpaceBefore, TextSpacing.Pt(0)), Sp(pf.SpaceAfter, TextSpacing.Pt(0)), bullet, tabs, runs, end) { FontAlignment = pf.FontAlign?.ToString(System.Globalization.CultureInfo.InvariantCulture) };
    }

    /// <summary>The notes body's text (the placeholder of kind NotesBody), or null.</summary>
    public TextBody? NotesText(Rec tree)
    {
        foreach (Rec sp in _r.Children(tree, 4))
        {
            if (sp.Type != RT.SpContainer) continue;
            ShapeInfo info = Info(sp, 5);
            if (info.Placeholder != 0x0C || info.Text is null) continue;
            TextBody body = Body(info.Text, info.Props, 0);
            return body.IsEmpty ? null : body;
        }
        return null;
    }

    // ---- Tables -------------------------------------------------------------------------------------------

    /// <summary>
    /// A PowerPoint 2003 table is a group (with table properties) of rectangle cells and border lines. The grid comes
    /// from the cells' edges; each border line is given to the cell edges it lies on. Null when the group does not
    /// form a grid (it is then kept as a group).
    /// </summary>
    private SlideTable? Table(List<SlideShape> children)
    {
        var cells = new List<AutoShape>();
        var lines = new List<ConnectorShape>();
        foreach (SlideShape s in children)
        {
            if (s is AutoShape a) cells.Add(a);
            else if (s is ConnectorShape c) lines.Add(c);
        }
        if (cells.Count == 0) return null;
        var xs = new SortedSet<long>();
        var ys = new SortedSet<long>();
        foreach (AutoShape c in cells)
        {
            xs.Add(c.Bounds.X); xs.Add(c.Bounds.Right);
            ys.Add(c.Bounds.Y); ys.Add(c.Bounds.Bottom);
        }
        var xl = new List<long>(xs);
        var yl = new List<long>(ys);
        int cols = xl.Count - 1, rows = yl.Count - 1;
        if (cols <= 0 || rows <= 0) return null;
        if (_ctx.Options.MaxTableCells is int max && (long)cols * rows > max) throw _ctx.Limit(SlidesLimit.TableCells, (long)cols * rows, max, Stream);
        var grid = new TableCell?[rows, cols];
        var covered = new bool[rows, cols];
        foreach (AutoShape c in cells)
        {
            int c0 = xl.IndexOf(c.Bounds.X), c1 = xl.IndexOf(c.Bounds.Right), r0 = yl.IndexOf(c.Bounds.Y), r1 = yl.IndexOf(c.Bounds.Bottom);
            if (c0 < 0 || r0 < 0 || c1 <= c0 || r1 <= r0 || grid[r0, c0] is not null || covered[r0, c0]) return null;
            for (int r = r0; r < r1; r++) for (int k = c0; k < c1; k++) if (r != r0 || k != c0) covered[r, k] = true;
            LineStyle? Edge(bool horizontal, long at, long from, long to)
            {
                foreach (ConnectorShape l in lines)
                {
                    bool h = l.Bounds.Height == 0, v = l.Bounds.Width == 0;
                    if (horizontal && h && l.Bounds.Y == at && l.Bounds.X <= from && l.Bounds.Right >= to) return l.Line.IsVisible ? l.Line : null;
                    if (!horizontal && v && l.Bounds.X == at && l.Bounds.Y <= from && l.Bounds.Bottom >= to) return l.Line.IsVisible ? l.Line : null;
                }
                return null;
            }
            var borders = new CellBorders(Edge(false, c.Bounds.X, c.Bounds.Y, c.Bounds.Bottom), Edge(true, c.Bounds.Y, c.Bounds.X, c.Bounds.Right),
                Edge(false, c.Bounds.Right, c.Bounds.Y, c.Bounds.Bottom), Edge(true, c.Bounds.Bottom, c.Bounds.X, c.Bounds.Right), null, null);
            TextBody text = c.Text ?? new TextBody(TextReader.DefaultBody, Array.Empty<TextParagraph>());
            grid[r0, c0] = new TableCell(text, c.Fill, borders, r1 - r0, c1 - c0, false);
        }
        var widths = new List<long>();
        for (int k = 0; k < cols; k++) widths.Add(xl[k + 1] - xl[k]);
        var rowList = new List<TableRow>();
        for (int r = 0; r < rows; r++)
        {
            var rc = new List<TableCell>(cols);
            for (int k = 0; k < cols; k++)
                rc.Add(grid[r, k] ?? new TableCell(new TextBody(TextReader.DefaultBody, Array.Empty<TextParagraph>()), NoFill.Instance,
                    new CellBorders(null, null, null, null, null, null), 1, 1, true));
            rowList.Add(new TableRow(yl[r + 1] - yl[r], rc));
        }
        return new SlideTable(widths, rowList, null, null, new TableOptions(false, false, false, false, false, false, false));
    }
}

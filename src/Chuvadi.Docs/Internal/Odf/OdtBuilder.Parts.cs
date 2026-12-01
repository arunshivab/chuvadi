using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Internal.Odf;

internal sealed partial class OdtBuilder
{
    // ---- Tracked changes (D-429 Q11b) -------------------------------------------------------------

    /// <summary>A text:changed-region: its kind, author and date, and for a deletion the deleted content.</summary>
    private sealed class ChangeRegion
    {
        public required RevisionType Type;
        public required RevisionMark Mark;
        public XElement? Deleted;
        public bool Used;
    }

    private readonly Dictionary<string, ChangeRegion> _changes = new(StringComparer.Ordinal);
    private readonly List<ChangeRegion> _activeIns = new(), _activeFmt = new(), _activeDel = new();

    private void ReadTrackedChangeRegions()
    {
        var tc = OdfPackage.BodyText(_pkg.Content!)?.Element(OdfNs.Text + "tracked-changes");
        if (tc is null) return;
        foreach (var region in tc.Elements(OdfNs.Text + "changed-region"))
        {
            var id = (string?)region.Attribute(OdfNs.Xml + "id") ?? (string?)region.Attribute(OdfNs.Text + "id");
            if (id is null) continue;
            var change = region.Elements().FirstOrDefault(c => c.Name.Namespace == OdfNs.Text);
            if (change is null) continue;
            RevisionType? type = change.Name.LocalName switch
            {
                "insertion" => RevisionType.Insert,
                "deletion" => RevisionType.Delete,
                "format-change" => RevisionType.FormatChange,
                _ => null,
            };
            if (type is not RevisionType t) continue;
            var info = change.Element(OdfNs.Office + "change-info");
            var author = info?.Element(OdfNs.Dc + "creator")?.Value;
            var date = Date(info?.Element(OdfNs.Dc + "date")?.Value);
            _changes.TryAdd(id, new ChangeRegion
            {
                Type = t,
                Mark = RevisionMark.Loaded(t, author, date),
                Deleted = t == RevisionType.Delete ? change : null,
            });
        }
    }

    private ChangeRegion? Region(XElement mark)
        => (string?)mark.Attribute(OdfNs.Text + "change-id") is { } id && _changes.TryGetValue(id, out var r) ? r : null;

    private void StartChange(XElement e, ParaCtx? pc)
    {
        if (Region(e) is not { } r) return;
        if (pc is not null) Flush(pc);
        if (r.Type == RevisionType.Insert && !_activeIns.Contains(r)) _activeIns.Add(r);
        else if (r.Type == RevisionType.FormatChange && !_activeFmt.Contains(r)) _activeFmt.Add(r);
        // A deletion marked as a range (LibreOffice 7.6 and later keep the deleted text in place): the text between is deleted.
        else if (r.Type == RevisionType.Delete && !_activeDel.Contains(r)) { _activeDel.Add(r); r.Used = true; }
    }

    private void EndChange(XElement e, ParaCtx? pc)
    {
        if (Region(e) is not { } r) return;
        if (pc is not null) Flush(pc);
        _activeIns.Remove(r);
        _activeFmt.Remove(r);
        _activeDel.Remove(r);
    }

    /// <summary>
    /// A deletion point (text:change): the deleted content is put back as deleted runs and paragraphs. Inside a
    /// paragraph, one deleted paragraph's runs join it; several split it: the first deleted paragraph's runs end
    /// this paragraph (its mark deleted), the middle ones follow whole, and the last one's runs start the rest.
    /// </summary>
    private void InsertDeletion(XElement e, Story st, ParaCtx? pc)
    {
        if (Region(e) is not { Type: RevisionType.Delete, Deleted: { } content } r || r.Used || st.Deletion is not null) return;
        r.Used = true;
        if (pc is not null) Flush(pc);
        var buffer = new BufferSink();
        var inner = st.Derive(buffer);
        inner.Deletion = r.Mark;
        Enter("text:deletion");
        try { ReadBlocks(content, inner, null); }
        finally { _nest.Exit(); }
        var blocks = buffer.Blocks;
        if (blocks.Count == 0) return;
        if (pc is null)
        {
            foreach (var b in blocks) AddBlock(st.Sink, b);
            return;
        }
        if (blocks.Count == 1 && blocks[0] is Paragraph only)
        {
            foreach (var run in only.Runs) pc.P.AddRun(run);
            return;
        }
        int i = 0;
        if (blocks[0] is Paragraph first) { foreach (var run in first.Runs) pc.P.AddRun(run); i = 1; }
        pc.P.MarkRevision = r.Mark;
        st.Sink.Add(pc.P);
        var last = blocks[^1] as Paragraph;
        int end = last is not null && blocks.Count - 1 >= i ? blocks.Count - 1 : blocks.Count;
        for (int j = i; j < end; j++) AddBlock(st.Sink, blocks[j]);
        pc.P = pc.Shell();
        if (last is not null && end == blocks.Count - 1) foreach (var run in last.Runs) pc.P.AddRun(run);
    }

    private static void AddBlock(ISink sink, object block)
    {
        if (block is Paragraph p) sink.Add(p);
        else if (block is DocTable t) sink.AddBuilt(t);
    }

    // ---- Notes ------------------------------------------------------------------------------------

    private void ReadNote(XElement e, ParaCtx pc, Inline inl)
    {
        if (pc.Story.InNote || pc.Story.InComment) return; // ODF allows no note inside a note or comment
        var kind = (string?)e.Attribute(OdfNs.Text + "note-class") == "endnote" ? NoteKind.Endnote : NoteKind.Footnote;
        var note = kind == NoteKind.Footnote ? _doc.Footnotes.AddEmpty() : _doc.Endnotes.AddEmpty();
        var refStyle = kind == NoteKind.Footnote ? FootnoteRef : EndnoteRef;
        var label = (string?)e.Element(OdfNs.Text + "note-citation")?.Attribute(OdfNs.Text + "label");
        if (string.IsNullOrEmpty(label)) label = null;
        var fmt = FormatOf(inl);
        EmitRun(pc, Run.NoteReferenceRun(note, fmt, refStyle, customMarkFollows: label is not null));
        if (label is not null) EmitRun(pc, new Run(label, fmt) { CharacterStyleId = refStyle });
        pc.SkipSpace = false;

        if (e.Element(OdfNs.Text + "note-body") is { } body)
        {
            var story = pc.Story.Derive(new NoteSink(note));
            story.IsBody = false;
            story.InNote = true;
            story.NoteKind = kind;
            Enter("text:note");
            try { ReadBlocks(body, story, null); FlushPendingFrames(story); }
            finally { _nest.Exit(); }
        }
        if (note.Paragraphs.Count == 0) note.Paragraphs.Add(new Paragraph { StyleId = kind == NoteKind.Footnote ? "FootnoteText" : "EndnoteText" });
        // Word shows the note's number through a mark at the start of its text (the custom label, when it has one).
        var mark = label is null ? Run.NoteMarkRun(refStyle) : new Run(label, TextFormat.None) { CharacterStyleId = refStyle };
        note.Paragraphs[0].PrependRuns(new[] { mark });
    }

    // ---- Comments ---------------------------------------------------------------------------------

    private void ReadAnnotation(XElement e, ParaCtx pc)
    {
        if (pc.Story.InComment) return;
        var author = e.Element(OdfNs.Dc + "creator")?.Value ?? "";
        var c = new Comment(author)
        {
            Date = Date(e.Element(OdfNs.Dc + "date")?.Value),
            Initials = e.Element(OdfNs.Meta + "creator-initials")?.Value ?? (string?)e.Attribute(OdfNs.LoExt + "sender-initials"),
        };
        _doc.EnsureCommentStyles();
        _doc.Comments.AddLoaded(c);
        var story = new Story(new CommentSink(c), pc.Story.Scope) { InComment = true, InNote = true };
        Enter("office:annotation");
        try { ReadBlocks(e, story, null); FlushPendingFrames(story); }
        finally { _nest.Exit(); }
        if (c.Paragraphs.Count == 0) c.Paragraphs.Add(new Paragraph());
        foreach (var p in c.Paragraphs) if (p.StyleId is null or "Normal") p.StyleId = "CommentText";
        c.Paragraphs[0].PrependRuns(new[] { Run.AnnotationMarkRun() });

        var name = (string?)e.Attribute(OdfNs.Office + "name");
        AddMarker(pc, Run.CommentRangeRun(c, true));
        if (!string.IsNullOrEmpty(name) && !_openComments.ContainsKey(name)) { _openComments[name] = c; return; }
        AddMarker(pc, Run.CommentRangeRun(c, false));
        AddMarker(pc, Run.CommentReferenceRun(c));
    }

    private void EndAnnotation(XElement e, ParaCtx pc)
    {
        var name = (string?)e.Attribute(OdfNs.Office + "name");
        if (name is null || !_openComments.Remove(name, out var c)) return;
        AddMarker(pc, Run.CommentRangeRun(c, false));
        AddMarker(pc, Run.CommentReferenceRun(c));
    }

    // ---- Bookmarks --------------------------------------------------------------------------------

    private void Bookmark(XElement e, ParaCtx pc, bool start, bool end)
    {
        var name = (string?)e.Attribute(OdfNs.Text + "name");
        if (string.IsNullOrEmpty(name)) return;
        if (start && end)
        {
            var b = Model.Bookmark.Loaded(name);
            AddMarker(pc, Run.BookmarkRun(b, true));
            AddMarker(pc, Run.BookmarkRun(b, false));
        }
        else if (start)
        {
            if (_openBookmarks.ContainsKey(name)) return;
            var b = Model.Bookmark.Loaded(name);
            _openBookmarks[name] = b;
            AddMarker(pc, Run.BookmarkRun(b, true));
        }
        else if (_openBookmarks.Remove(name, out var b)) AddMarker(pc, Run.BookmarkRun(b, false));
    }

    // ---- Frames: pictures and text boxes ----------------------------------------------------------

    private void ReadDrawing(XElement e, ParaCtx pc, Inline inl, string? link)
    {
        switch (e.Name.LocalName)
        {
            case "frame":
                ReadFrame(e, pc, link);
                break;
            case "a":
                var url = (string?)e.Attribute(OdfNs.XLink + "href");
                foreach (var c in e.Elements()) if (c.Name.Namespace == OdfNs.Draw) ReadDrawing(c, pc, inl, url);
                break;
            case "g":
                Enter("draw:g");
                try { foreach (var c in e.Elements()) if (c.Name.Namespace == OdfNs.Draw) ReadDrawing(c, pc, inl, link); }
                finally { _nest.Exit(); }
                break;
            default:
                // A shape (rectangle, custom shape, …) keeps its text as a text box; a shape without text is not read.
                if (e.Elements().Any(c => c.Name == OdfNs.Text + "p" || c.Name == OdfNs.Text + "h" || c.Name == OdfNs.Text + "list" || c.Name == OdfNs.LoExt + "table"))
                    ReadShapeText(e, pc);
                break;
        }
    }

    private void ReadFrame(XElement f, ParaCtx pc, string? link)
    {
        var anchor = (string?)f.Attribute(OdfNs.Text + "anchor-type") ?? "paragraph";
        double? w = Size(f, OdfNs.Svg + "width"), h = Size(f, OdfNs.Svg + "height");
        var graphic = Graphic(f, pc.Story.Scope);
        var position = anchor == "as-char" ? null : Position(f, graphic, anchor);
        var name = (string?)f.Attribute(OdfNs.Draw + "name");
        var title = f.Element(OdfNs.Svg + "title")?.Value;
        var desc = f.Element(OdfNs.Svg + "desc")?.Value;

        foreach (var img in f.Elements(OdfNs.Draw + "image"))
        {
            var spec = Picture(img, w, h);
            if (spec is null) continue;
            spec.Name = name;
            spec.Title = title;
            spec.AltText = desc;
            if (link is not null) spec.LinkUrl = link;
            if (position is not null) { spec.Placement = ImagePlacement.Floating; spec.Position = position; }
            EmitRun(pc, new Run(string.Empty, TextFormat.None) { Image = spec });
            return;
        }
        if (f.Element(OdfNs.Draw + "text-box") is { } tb)
        {
            var minH = Size(tb, OdfNs.Fo + "min-height");
            var box = NewTextBox(w ?? Size(tb, OdfNs.Fo + "min-width") ?? 144, h ?? minH ?? 72, position, graphic);
            box.Name = name;
            box.AltText = desc;
            if (h is null && minH is not null) box.AutoFit = true;
            FillTextBox(box, tb, pc);
            EmitRun(pc, new Run(string.Empty, TextFormat.None) { TextBox = box });
            return;
        }
        // An embedded object (chart, formula) shows its replacement picture: a draw:image beside it, read above. Without one it is not read.
    }

    private void ReadShapeText(XElement shape, ParaCtx pc)
    {
        var anchor = (string?)shape.Attribute(OdfNs.Text + "anchor-type") ?? "paragraph";
        var graphic = Graphic(shape, pc.Story.Scope);
        var box = NewTextBox(Size(shape, OdfNs.Svg + "width") ?? 144, Size(shape, OdfNs.Svg + "height") ?? 72,
            anchor == "as-char" ? null : Position(shape, graphic, anchor), graphic);
        box.Name = (string?)shape.Attribute(OdfNs.Draw + "name");
        FillTextBox(box, shape, pc);
        EmitRun(pc, new Run(string.Empty, TextFormat.None) { TextBox = box });
    }

    private void FillTextBox(TextBox box, XElement content, ParaCtx pc)
    {
        var story = pc.Story.Derive(new TextBoxSink(box));
        story.IsBody = false;
        _nest.Enter("draw:text-box", NestingGuard.TextBoxWeight);
        try { ReadBlocks(content, story, null); FlushPendingFrames(story); }
        finally { _nest.Exit(NestingGuard.TextBoxWeight); }
    }

    private static double? Size(XElement e, XName attr)
        => OdfValues.Length((string?)e.Attribute(attr)) is double v && v > 0 ? Math.Clamp(v, 0.05, OdfValues.MaxPt) : null;

    private Dictionary<string, string>? Graphic(XElement shape, OdfScope scope)
    {
        var gs = _st.Get("graphic", (string?)shape.Attribute(OdfNs.Draw + "style-name"), scope);
        return gs is null ? null : _st.Resolve(gs).GetValueOrDefault(OdfStyleSheet.GraphicGroup);
    }

    private static TextBox NewTextBox(double w, double h, FloatingPosition? position, Dictionary<string, string>? g)
    {
        using var fileValues = ValueChecks.FromFile(); // colours from the file (or already in the model) are kept as they are (D-03)
        var box = new TextBox
        {
            WidthPt = w,
            HeightPt = h,
            Placement = position is null ? ImagePlacement.Inline : ImagePlacement.Floating,
            Position = position,
        };
        if (g is not null)
        {
            string? fill = g.GetValueOrDefault("draw:fill");
            if (OdfValues.Color(g.GetValueOrDefault("fo:background-color")) is { } bg) box.FillHex = bg;
            else if (fill == "solid" && OdfValues.Color(g.GetValueOrDefault("draw:fill-color")) is { } fc) box.FillHex = fc;
            var border = g.GetValueOrDefault("fo:border");
            if (border is not null)
            {
                var spec = OdfStyleSheet.Border(border);
                if (spec is null || spec.Style == BorderStyle.None) box.LineHex = null;
                else { box.LineHex = spec.ColorHex ?? "000000"; box.LineWidthPt = spec.WidthPt; }
            }
            else if (g.GetValueOrDefault("draw:stroke") is { } stroke)
            {
                if (stroke == "none") box.LineHex = null;
                else
                {
                    box.LineHex = OdfValues.Color(g.GetValueOrDefault("svg:stroke-color")) ?? "000000";
                    if (OdfValues.Length(g.GetValueOrDefault("svg:stroke-width")) is double sw && sw > 0) box.LineWidthPt = sw;
                }
            }
            else box.LineHex = null; // a frame without a border draws none
        }
        else box.LineHex = null;
        return box;
    }

    /// <summary>A picture: its bytes and type, sized by the frame or else by the image itself. Null when it cannot be shown.</summary>
    private ImageSpec? Picture(XElement img, double? w, double? h)
    {
        var bytes = _pkg.Picture(img);
        if (bytes is null || bytes.Length == 0) return null;
        ImageMetadata.Info info;
        try { info = ImageMetadata.Inspect(bytes); }
        catch (Exception ex) when (!DocxErrors.IsContract(ex)) { return null; } // not a picture format Word shows (SVG, a damaged file): the next draw:image is tried
        var ct = info.ContentType;
        if (string.IsNullOrEmpty(ct) || ct == "application/octet-stream") return null; // an unknown or vector format Word cannot show: the next draw:image is tried
        double width, height;
        if (w is double fw && h is double fh) { width = fw; height = fh; }
        else if (info.PixelWidth > 0 && info.PixelHeight > 0 && double.IsFinite(info.WidthPt) && double.IsFinite(info.HeightPt) && info.WidthPt > 0 && info.HeightPt > 0)
        {
            width = w ?? info.WidthPt * (h is double hh ? hh / info.HeightPt : 1);
            height = h ?? info.HeightPt * (w is double ww ? ww / info.WidthPt : 1);
        }
        else return null;
        return ImageSpec.Inline(bytes, ct, Math.Clamp(width, 0.05, OdfValues.MaxPt), Math.Clamp(height, 0.05, OdfValues.MaxPt));
    }

    /// <summary>A frame's floating position from its anchor, svg:x/y and graphic style (alignment, relation, wrap, distances).</summary>
    private static FloatingPosition Position(XElement f, Dictionary<string, string>? g, string anchor)
    {
        g ??= new Dictionary<string, string>();
        bool page = anchor == "page";
        var pos = new FloatingPosition
        {
            HorizontalAnchor = g.GetValueOrDefault("style:horizontal-rel") switch
            {
                "page" => HorizontalAnchor.Page,
                "page-content" => HorizontalAnchor.Margin,
                "page-start-margin" => HorizontalAnchor.LeftMargin,
                "page-end-margin" => HorizontalAnchor.RightMargin,
                "char" => HorizontalAnchor.Character,
                _ => page ? HorizontalAnchor.Page : HorizontalAnchor.Column,
            },
            VerticalAnchor = g.GetValueOrDefault("style:vertical-rel") switch
            {
                "page" => VerticalAnchor.Page,
                "page-content" => VerticalAnchor.Margin,
                "char" or "line" or "baseline" or "text" => VerticalAnchor.Line,
                _ => page ? VerticalAnchor.Page : VerticalAnchor.Paragraph,
            },
            HorizontalOffsetPt = OdfValues.Length((string?)f.Attribute(OdfNs.Svg + "x")) ?? 0,
            VerticalOffsetPt = OdfValues.Length((string?)f.Attribute(OdfNs.Svg + "y")) ?? 0,
        };
        pos.HAlign = g.GetValueOrDefault("style:horizontal-pos") switch
        {
            "left" => HorizontalAlignment.Left,
            "center" => HorizontalAlignment.Center,
            "right" => HorizontalAlignment.Right,
            "inside" => HorizontalAlignment.Inside,
            "outside" => HorizontalAlignment.Outside,
            _ => null,
        };
        pos.VAlign = g.GetValueOrDefault("style:vertical-pos") switch
        {
            "top" => VerticalAlignment.Top,
            "middle" => VerticalAlignment.Center,
            "bottom" => VerticalAlignment.Bottom,
            _ => null,
        };
        switch (g.GetValueOrDefault("style:wrap"))
        {
            case "none": pos.Wrap = TextWrap.TopAndBottom; break;
            case "left": pos.Wrap = TextWrap.Square; pos.WrapSide = WrapSide.Left; break;
            case "right": pos.Wrap = TextWrap.Square; pos.WrapSide = WrapSide.Right; break;
            case "dynamic": case "biggest": pos.Wrap = TextWrap.Square; pos.WrapSide = WrapSide.Largest; break;
            case "run-through":
                pos.Wrap = TextWrap.None;
                pos.BehindText = g.GetValueOrDefault("style:run-through") == "background";
                break;
            case "parallel": pos.Wrap = TextWrap.Square; break;
        }
        if (g.GetValueOrDefault("style:wrap-contour") == "true" && pos.Wrap == TextWrap.Square) pos.Wrap = TextWrap.Tight;
        pos.DistanceLeftPt = Dist(g, "fo:margin-left");
        pos.DistanceRightPt = Dist(g, "fo:margin-right");
        pos.DistanceTopPt = Dist(g, "fo:margin-top");
        pos.DistanceBottomPt = Dist(g, "fo:margin-bottom");
        return pos;
    }

    private static double? Dist(Dictionary<string, string> g, string key)
        => OdfValues.Length(g.GetValueOrDefault(key)) is double d ? Math.Clamp(d, 0, OdfValues.MaxPt) : null;
}

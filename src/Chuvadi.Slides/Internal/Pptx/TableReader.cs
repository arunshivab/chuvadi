using System;
using System.Collections.Generic;
using System.Xml.Linq;

namespace Chuvadi.Slides.Internal.Pptx;

/// <summary>
/// Reads a:tbl (ECMA-376 §21.1.3) with its table style (ppt/tableStyles.xml, §20.1.4.2.27) applied. Style parts are
/// applied in the standard's order: the whole table, banded rows and columns, first and last column, first and last
/// row, then the corner cells; the cell's own a:tcPr overrides them. Inside borders (insideH, insideV) apply between
/// cells only. Spans are counted against <see cref="SlidesReadOptions.MaxTableCells"/>.
/// </summary>
internal sealed class TableReader
{
    private readonly PptxDeck _deck;
    private readonly ShapeReader _shapes;
    private readonly PaintScope _paint;
    private readonly string _part;
    private readonly int? _slide;
    private readonly ReadContext _ctx;

    public TableReader(PptxDeck deck, ShapeReader shapes, PaintScope paint, string part, int? slide)
    {
        _deck = deck;
        _shapes = shapes;
        _paint = paint;
        _part = part;
        _slide = slide;
        _ctx = deck.Ctx;
    }

    public SlideTable Read(XElement tbl, double frameWidth)
    {
        XElement? tblPr = X.Kid(tbl, "tblPr");
        var opts = new TableOptions(X.Bool(tblPr, "firstRow") ?? false, X.Bool(tblPr, "lastRow") ?? false,
            X.Bool(tblPr, "firstCol") ?? false, X.Bool(tblPr, "lastCol") ?? false, X.Bool(tblPr, "bandRow") ?? false,
            X.Bool(tblPr, "bandCol") ?? false, X.Bool(tblPr, "rtl") ?? false);
        string? styleId = X.Kid(tblPr, "tableStyleId")?.Value.Trim();
        XElement? style = null;
        if (styleId is not null)
        {
            style = _deck.TableStyle(styleId);
            if (style is null)
                _ctx.Warn(SlidesWarningCode.MissingTableStyle, $"The table style {styleId} is not in the file; the table is shown without it.", _slide, _part);
        }
        else if (X.Kid(tblPr, "tableStyle") is XElement inline)
        {
            style = inline;
        }

        var widths = new List<long>();
        foreach (XElement gc in X.KidsNamed(X.Kid(tbl, "tblGrid"), "gridCol")) widths.Add(Math.Max(0, X.Emu(gc, "w") ?? 0));
        _ = frameWidth;
        int cols = widths.Count;

        var rowElems = new List<XElement>(X.KidsNamed(tbl, "tr"));
        long cells = (long)rowElems.Count * Math.Max(1, cols);
        if (_ctx.Options.MaxTableCells is int max && cells > max) throw _ctx.Limit(SlidesLimit.TableCells, cells, max, _part);

        var rows = new List<TableRow>(rowElems.Count);
        for (int r = 0; r < rowElems.Count; r++)
        {
            _ctx.ThrowIfCancelled();
            XElement tr = rowElems[r];
            var tcs = new List<XElement>(X.KidsNamed(tr, "tc"));
            var rowCells = new List<TableCell>(cols);
            for (int c = 0; c < cols; c++)
            {
                XElement? tc = c < tcs.Count ? tcs[c] : null;
                rowCells.Add(Cell(tc, style, opts, r, c, rowElems.Count, cols));
            }
            rows.Add(new TableRow(Math.Max(0, X.Emu(tr, "h") ?? 0), rowCells));
        }
        // D-560: the table style's background (a:tblBg) is the fill behind the whole table. Its effect is not in the model.
        SlideFill background = NoFill.Instance;
        if (X.Kid(style, "tblBg") is XElement bg)
        {
            background = Paint.FillIn(bg, _paint) ?? _shapes.StyleFill(X.Kid(bg, "fillRef"), _paint) ?? NoFill.Instance;
            // r3 (Checker N-3): a child that is neither a fill this reader knows, a fill reference nor an effect is
            // reported. (a:grpFill gives NoFill: a table sits in no group whose fill it could take; FORMAT-NOTES.)
            foreach (XElement k in bg.Elements())
                if (k.Name.LocalName is not ("noFill" or "solidFill" or "gradFill" or "blipFill" or "pattFill" or "grpFill" or "fillRef" or "effectLst" or "effectDag" or "effectRef" or "extLst"))
                    _ctx.Warn(SlidesWarningCode.ContentNotDrawn, $"A table background holds '{k.Name.LocalName}', which this reader does not know; it is not drawn.", _slide, _part);
            if (X.Kid(bg, "effectLst") is not null || X.Kid(bg, "effectDag") is not null || X.Kid(bg, "effectRef") is not null)
                _ctx.WarnOnce(SlidesWarningFeatures.ShapeEffect, SlidesWarningCode.ContentNotDrawn,
                    "A table background's effect is not in the model; the background is drawn without it.", _slide, _part);
        }
        return new SlideTable(widths, rows, styleId, style is null ? null : X.A(style, "styleName"), opts) { Background = background };
    }

    private TableCell Cell(XElement? tc, XElement? style, TableOptions o, int r, int c, int rows, int cols)
    {
        // The style parts that apply to this cell, lowest priority first.
        var parts = new List<XElement>();
        void Add(string name) { if (X.Kid(style, name) is XElement p) parts.Add(p); }
        Add("wholeTbl");
        int br = o.FirstRow ? r - 1 : r, bc = o.FirstColumn ? c - 1 : c;
        if (o.BandedColumns && bc >= 0 && !(o.LastColumn && c == cols - 1)) Add(bc % 2 == 0 ? "band1V" : "band2V");
        if (o.BandedRows && br >= 0 && !(o.LastRow && r == rows - 1)) Add(br % 2 == 0 ? "band1H" : "band2H");
        if (o.LastColumn && c == cols - 1) Add("lastCol");
        if (o.FirstColumn && c == 0) Add("firstCol");
        if (o.LastRow && r == rows - 1) Add("lastRow");
        if (o.FirstRow && r == 0) Add("firstRow");
        if (o.LastRow && r == rows - 1 && o.LastColumn && c == cols - 1) Add("seCell");
        if (o.LastRow && r == rows - 1 && o.FirstColumn && c == 0) Add("swCell");
        if (o.FirstRow && r == 0 && o.LastColumn && c == cols - 1) Add("neCell");
        if (o.FirstRow && r == 0 && o.FirstColumn && c == 0) Add("nwCell");

        XElement? tcPr = X.Kid(tc, "tcPr");
        int rowSpan = (int)_paint.Ctx.InRange(X.Int(tc, "rowSpan") ?? 1, 1, rows - r, "A cell's row span (rowSpan)", _paint.SlideIndex, _part);
        int colSpan = (int)_paint.Ctx.InRange(X.Int(tc, "gridSpan") ?? 1, 1, cols - c, "A cell's column span (gridSpan)", _paint.SlideIndex, _part);
        bool covered = (X.Bool(tc, "hMerge") ?? false) || (X.Bool(tc, "vMerge") ?? false);

        // Fill: the cell's own, else the last style part that sets one.
        SlideFill fill = (tcPr is null ? null : Paint.FillIn(tcPr, _paint)) ?? NoFill.Instance;
        if (tcPr is null || Paint.FillIn(tcPr, _paint) is null)
        {
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                XElement? ts = X.Kid(parts[i], "tcStyle");
                SlideFill? f = Paint.FillIn(X.Kid(ts, "fill"), _paint) ?? _shapes.StyleFill(X.Kid(ts, "fillRef"), _paint);
                if (f is not null) { fill = f; break; }
            }
        }

        LineStyle? Border(string own, string side, string? inside, bool outer)
        {
            if (X.Kid(tcPr, own) is XElement ln) return Visible(Paint.Line(new List<XElement?> { ln }, _paint));
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                XElement? bdr = X.Path(parts[i], "tcStyle", "tcBdr");
                XElement? b = X.Kid(bdr, outer || inside is null ? side : inside);
                if (b is null) continue;
                if (X.Kid(b, "ln") is XElement l) return Visible(Paint.Line(new List<XElement?> { l }, _paint));
                if (X.Kid(b, "lnRef") is XElement lr)
                {
                    long idx = X.Long(lr, "idx") ?? 0;
                    if (idx >= 1 && idx <= _paint.Theme.LineStyles.Count)
                        return Visible(Paint.Line(new List<XElement?> { _paint.Theme.LineStyles[(int)idx - 1] }, _paint,
                            _paint.With(ph: Paint.ColorIn(lr, _paint))));
                }
            }
            return null;
        }

        var borders = new CellBorders(
            Border("lnL", "left", "insideV", c == 0),
            Border("lnT", "top", "insideH", r == 0),
            Border("lnR", "right", "insideV", c + colSpan >= cols),
            Border("lnB", "bottom", "insideH", r + rowSpan >= rows),
            Border("lnTlToBr", "tl2br", null, true),
            Border("lnBlToTr", "tr2bl", null, true));

        // Text: the style parts' text formatting as a list style below the cell's own, then the presentation default.
        var src = new TextSources();
        XElement? styleText = TextStyle(parts);
        if (styleText is not null) src.ListStyles.Add(styleText);
        src.ListStyles.Add(_deck.DefaultTextStyle);
        var props = new TextBodyProperties(
            new EmuInsets(Math.Max(0, X.Emu(tcPr, "marL") ?? 91440), Math.Max(0, X.Emu(tcPr, "marT") ?? 45720),
                Math.Max(0, X.Emu(tcPr, "marR") ?? 91440), Math.Max(0, X.Emu(tcPr, "marB") ?? 45720)),
            X.A(tcPr, "anchor") switch { "ctr" => TextAnchor.Middle, "b" => TextAnchor.Bottom, "just" => TextAnchor.Justified, "dist" => TextAnchor.Distributed, _ => TextAnchor.Top },
            X.Bool(tcPr, "anchorCtr") ?? false, true,
            X.A(tcPr, "vert") switch { "vert" => TextDirection.Vertical, "vert270" => TextDirection.Vertical270, "eaVert" => TextDirection.EastAsianVertical, "wordArtVert" => TextDirection.WordArtVertical, _ => TextDirection.Horizontal },
            0, 1, 0, TextAutoFit.None, 1, 0, false);
        var reader = new TextReader(_paint, link => _deck.Hyperlink(link, _part));
        TextBody text = reader.Read(X.Kid(tc, "txBody"), src, props);
        // The cell's own insets and anchor (tcPr), not the txBody's bodyPr, decide its box.
        text = new TextBody(props, text.Paragraphs);
        return new TableCell(text, fill, borders, rowSpan, colSpan, covered);
    }

    private static LineStyle? Visible(LineStyle l) => l.IsVisible ? l : null;

    /// <summary>The style parts' tcTxStyle (bold, italic, font, colour) as a synthetic a:lstStyle for all nine levels.</summary>
    private XElement? TextStyle(List<XElement> parts)
    {
        string? b = null, i = null;
        XElement? color = null;
        string? face = null;
        foreach (XElement p in parts)
        {
            XElement? tx = X.Kid(p, "tcTxStyle");
            if (tx is null) continue;
            if (X.A(tx, "b") is string bv) b = bv == "on" ? "1" : bv == "off" ? "0" : null;
            if (X.A(tx, "i") is string iv) i = iv == "on" ? "1" : iv == "off" ? "0" : null;
            foreach (XElement c in X.Kids(tx))
            {
                if (c.Name.LocalName is "srgbClr" or "schemeClr" or "sysClr" or "prstClr" or "hslClr" or "scrgbClr") color = c;
                if (c.Name.LocalName == "fontRef")
                {
                    face = X.A(c, "idx") switch { "major" => "+mj-lt", "minor" => "+mn-lt", _ => face };
                    foreach (XElement fc in X.Kids(c)) color = fc;
                }
                if (c.Name.LocalName == "font" && X.Kid(c, "latin") is XElement lat) face = X.A(lat, "typeface") ?? face;
            }
        }
        if (b is null && i is null && color is null && face is null) return null;
        var list = new XElement("lstStyle");
        for (int lvl = 1; lvl <= 9; lvl++)
        {
            var def = new XElement("defRPr");
            if (b is not null) def.SetAttributeValue("b", b);
            if (i is not null) def.SetAttributeValue("i", i);
            if (color is not null) def.Add(new XElement("solidFill", new XElement(color)));
            if (face is not null) def.Add(new XElement("latin", new XAttribute("typeface", face)));
            list.Add(new XElement("lvl" + lvl + "pPr", def));
        }
        return list;
    }
}

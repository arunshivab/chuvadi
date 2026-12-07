using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Internal.Odf;

internal sealed partial class OdtBuilder
{
    /// <summary>Repeated columns, rows and cells beyond this are not expanded one by one (their count still is).</summary>
    private const int MaxGridColumns = 1024;

    private void ReadTable(XElement t, Story st)
    {
        Enter("table:table");
        try { ReadTableCore(t, st); }
        finally { _nest.Exit(); }
    }

    private void ReadTableCore(XElement t, Story st)
    {
        using var fileValues = ValueChecks.FromFile(); // colours from the file (or already in the model) are kept as they are (D-03)
        var columns = new List<OdfStyle?>();
        CollectColumns(t, columns, st.Scope);
        var rows = new List<(XElement Row, bool Header)>();
        CollectRows(t, rows, header: false);

        // The grid: the widest row (every row lists all its grid cells, spanned ones as covered cells), or the columns.
        int grid = columns.Count;
        foreach (var (row, _) in rows)
        {
            long n = 0;
            foreach (var c in row.Elements())
                if (Is(c, "table-cell") || Is(c, "covered-table-cell")) n += Repeat(c, OdfNs.Table + "number-columns-repeated");
            grid = (int)Math.Max(grid, Math.Min(n, MaxGridColumns));
        }
        grid = Math.Max(grid, 1);
        int cols = Math.Min(grid, TableXml.MaxColumns);
        var table = st.Sink.AddTable(cols);
        table.Borders = false; // ODF tables have the borders their cell styles give, nothing else

        var ts = _st.Get("table", (string?)t.Attribute(OdfNs.Table + "style-name"), st.Scope);
        var tp = ts is null ? null : _st.Resolve(ts).GetValueOrDefault(OdfStyleSheet.TableGroup);
        if (tp is not null)
        {
            if (OdfValues.Length(tp.GetValueOrDefault("style:width")) is double tw && tw > 0) table.Format.Width = TableWidth.Points(tw);
            else if (OdfValues.Percent(tp.GetValueOrDefault("style:rel-width")) is double rw && rw > 0) table.Format.Width = TableWidth.Percent(Math.Min(rw * 100, 100));
            switch (tp.GetValueOrDefault("table:align"))
            {
                case "center": table.Format.Alignment = TableAlignment.Center; break;
                case "right": table.Format.Alignment = TableAlignment.Right; break;
                case "left": table.Format.Alignment = TableAlignment.Left; break;
                case "margins":
                case null:
                    if (OdfValues.Length(tp.GetValueOrDefault("fo:margin-left")) is double ml && ml != 0) table.Format.IndentPt = ml;
                    break;
            }
            if (OdfValues.Color(tp.GetValueOrDefault("fo:background-color")) is { } bg) table.Format.Shading = new Shading { FillHex = bg };
            if (tp.GetValueOrDefault("style:writing-mode") is "rl-tb" or "rl") table.Format.RightToLeft = true;
        }
        var widths = new double[cols];
        bool allWidths = cols > 0;
        for (int i = 0; i < cols; i++)
        {
            var cp = i < columns.Count && columns[i] is { } cs ? _st.Resolve(cs).GetValueOrDefault(OdfStyleSheet.ColumnGroup) : null;
            if (OdfValues.Length(cp?.GetValueOrDefault("style:column-width")) is double w && w > 0) widths[i] = w;
            else { allWidths = false; break; }
        }
        if (allWidths) table.ColumnWidthsPt = widths;

        var remain = new int[grid];   // rows still covered below a row-spanning cell, per grid column
        var span = new int[grid];     // that cell's column span
        foreach (var (rowEl, header) in rows)
        {
            _ct.ThrowIfCancellationRequested();
            var tr = table.AddRow();
            if (header) tr.IsHeader = true;
            if (st.Deletion is { } del) tr.Revision = del;
            else if (ActiveDel is { } d) tr.Revision = d.Mark;
            else if (ActiveIns is { } i) tr.Revision = i.Mark;
            var rs = _st.Get("table-row", (string?)rowEl.Attribute(OdfNs.Table + "style-name"), st.Scope);
            var rp = rs is null ? null : _st.Resolve(rs).GetValueOrDefault(OdfStyleSheet.RowGroup);
            if (rp is not null)
            {
                if (OdfValues.Length(rp.GetValueOrDefault("style:row-height")) is double rh && rh > 0) { tr.HeightPt = rh; tr.HeightRule = RowHeightRule.Exact; }
                else if (OdfValues.Length(rp.GetValueOrDefault("style:min-row-height")) is double mh && mh > 0) { tr.HeightPt = mh; tr.HeightRule = RowHeightRule.AtLeast; }
                if (rp.GetValueOrDefault("fo:keep-together") == "always") tr.CantSplit = true;
            }
            int col = 0, coveredUntil = 0;
            CellSink? lastSink = null;
            foreach (var c in rowEl.Elements())
            {
                bool covered = Is(c, "covered-table-cell");
                if (!covered && !Is(c, "table-cell")) continue;
                long rep = Repeat(c, OdfNs.Table + "number-columns-repeated");
                bool content = c.HasElements;
                for (long k = 0; k < rep; k++)
                {
                    if (col >= grid) break;
                    if (!content && covered && col >= cols) { col = (int)Math.Min(grid, col + (rep - k)); break; }
                    if (k > 0) _o.OperationBudget?.Add("content.xml"); // repeated cells count as elements
                    if (covered)
                    {
                        if (col < coveredUntil)
                        {
                            // Covered by a span in this row; content of a covered cell (hidden in ODF) is kept in the cell covering it.
                            if (content && lastSink is not null) ReadBlocks(c, st.Derive(lastSink), null);
                            col++;
                            continue;
                        }
                        if (remain[col] > 0 && col < cols)
                        {
                            var below = tr.Cells[col];
                            below.VerticalMerge = VerticalMerge.Continue;
                            below.ColumnSpan = Math.Min(span[col], cols - col);
                            remain[col]--;
                            coveredUntil = col + span[col];
                            lastSink = new CellSink(below);
                            if (content) ReadBlocks(c, st.Derive(lastSink), null);
                            col++;
                            continue;
                        }
                        if (content && lastSink is not null) ReadBlocks(c, st.Derive(lastSink), null);
                        col++;
                        continue;
                    }
                    // Each grid column has its own element: a spanning cell, then covered cells for the columns it spans.
                    // A file that leaves the covered cells out puts the next cell after the span.
                    if (col < coveredUntil) col = coveredUntil;
                    if (col >= grid) break;
                    int cspan = (int)Math.Clamp(Repeat(c, OdfNs.Table + "number-columns-spanned"), 1, grid);
                    int rspan = (int)Math.Clamp(Repeat(c, OdfNs.Table + "number-rows-spanned"), 1, 1_000_000);
                    if (col < cols)
                    {
                        var cell = tr.Cells[col];
                        int s = Math.Min(cspan, cols - col);
                        cell.ColumnSpan = s;
                        if (rspan > 1) { cell.VerticalMerge = VerticalMerge.Restart; remain[col] = rspan - 1; span[col] = s; }
                        var cellText = ApplyCellStyle(cell, c, st.Scope);
                        lastSink = new CellSink(cell);
                        var cellStory = st.Derive(lastSink);
                        if (cellText is not null) cellStory.CellText = cellStory.CellText is null ? cellText : Overlay(cellStory.CellText, cellText);
                        ReadBlocks(c, cellStory, null);
                    }
                    else if (content && lastSink is not null)
                        ReadBlocks(c, st.Derive(lastSink), null); // beyond Word's 63 columns: kept in the row's last cell
                    coveredUntil = col + cspan;
                    col++;
                }
            }
        }
    }

    /// <summary>A table element: table:x, or loext:x (LibreOffice's tables inside shapes).</summary>
    private static bool Is(XElement e, string local) => e.Name.LocalName == local && (e.Name.Namespace == OdfNs.Table || e.Name.Namespace == OdfNs.LoExt);

    private static long Repeat(XElement e, XName attr) => Math.Max(1, (long)(OdfValues.Int((string?)e.Attribute(attr)) ?? 1));

    private void CollectColumns(XElement e, List<OdfStyle?> into, OdfScope scope)
    {
        foreach (var c in e.Elements())
        {
            if (Is(c, "table-column"))
            {
                var style = _st.Get("table-column", (string?)c.Attribute(OdfNs.Table + "style-name"), scope);
                long rep = Repeat(c, OdfNs.Table + "number-columns-repeated");
                for (long i = 0; i < rep && into.Count < MaxGridColumns; i++) into.Add(style);
            }
            else if (Is(c, "table-columns") || Is(c, "table-header-columns") || Is(c, "table-column-group"))
                CollectColumns(c, into, scope);
        }
    }

    private void CollectRows(XElement e, List<(XElement, bool)> into, bool header)
    {
        foreach (var c in e.Elements())
        {
            if (Is(c, "table-row"))
            {
                long rep = Repeat(c, OdfNs.Table + "number-rows-repeated");
                for (long i = 0; i < rep; i++)
                {
                    if (i > 0) _o.OperationBudget?.Add("content.xml"); // a repeated row counts as an element each time
                    into.Add((c, header));
                    if (i > 0 && _o.OperationBudget is null && into.Count >= 1_000_000) break; // no element limit: still not unbounded
                }
            }
            else if (Is(c, "table-header-rows")) CollectRows(c, into, header: true);
            else if (Is(c, "table-rows") || Is(c, "table-row-group")) CollectRows(c, into, header);
        }
    }

    /// <summary>Applies a cell style's cell properties; returns its text properties (for the cell's paragraphs), if any.</summary>
    private Dictionary<string, string>? ApplyCellStyle(TableCell cell, XElement c, OdfScope scope)
    {
        using var fileValues = ValueChecks.FromFile(); // colours from the file (or already in the model) are kept as they are (D-03)
        var cs = _st.Get("table-cell", (string?)c.Attribute(OdfNs.Table + "style-name"), scope);
        if (cs is null) return null;
        var resolved = _st.Resolve(cs);
        var text = resolved.GetValueOrDefault(OdfStyleSheet.TextGroup) is { Count: > 0 } t ? t : null;
        var p = resolved.GetValueOrDefault(OdfStyleSheet.CellGroup);
        if (p is null) return text;
        if (OdfValues.Color(p.GetValueOrDefault("fo:background-color")) is { } bg) cell.ShadeHex = bg;
        var (top, bottom, left, right) = OdfStyleSheet.Borders(p);
        if (top is not null || bottom is not null || left is not null || right is not null)
            cell.Borders = new CellBorders { Top = top, Bottom = bottom, Left = left, Right = right };
        double? all = OdfValues.Length(p.GetValueOrDefault("fo:padding"));
        double? pt = OdfValues.Length(p.GetValueOrDefault("fo:padding-top")) ?? all, pb = OdfValues.Length(p.GetValueOrDefault("fo:padding-bottom")) ?? all,
            pl = OdfValues.Length(p.GetValueOrDefault("fo:padding-left")) ?? all, pr = OdfValues.Length(p.GetValueOrDefault("fo:padding-right")) ?? all;
        if (pt is not null || pb is not null || pl is not null || pr is not null)
            cell.Margins = new CellMargins { TopPt = Pad(pt), BottomPt = Pad(pb), LeftPt = Pad(pl), RightPt = Pad(pr) };
        cell.VerticalAlignment = p.GetValueOrDefault("style:vertical-align") switch
        {
            "top" => CellVerticalAlignment.Top,
            "middle" => CellVerticalAlignment.Center,
            "bottom" => CellVerticalAlignment.Bottom,
            _ => cell.VerticalAlignment,
        };
        return text;
    }

    private static double? Pad(double? v) => v is double d ? Math.Clamp(d, 0, OdfValues.MaxPt) : null;
}

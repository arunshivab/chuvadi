using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy.Internal;

internal sealed partial class DocBuilder
{
    // ---- Sinks: where a story's paragraphs and tables go --------------------------------------------

    private interface ISink
    {
        void Add(Paragraph p);
        DocTable AddTable(int columns);
    }

    private sealed class BodySink : ISink
    {
        private readonly Document _d;
        public BodySink(Document d) => _d = d;
        public void Add(Paragraph p) => _d.AddParagraph(p);
        public DocTable AddTable(int columns) => _d.AddTable(columns);
    }

    private sealed class HeaderFooterSink : ISink
    {
        private readonly HeaderFooterContent _c;
        public HeaderFooterSink(HeaderFooterContent c) => _c = c;
        public void Add(Paragraph p) => _c.Add(p);
        public DocTable AddTable(int columns) => _c.AddTable(columns);
    }

    private sealed class NoteSink : ISink
    {
        private readonly Note _n;
        public NoteSink(Note n) => _n = n;
        public void Add(Paragraph p) => _n.Paragraphs.Add(p);
        public DocTable AddTable(int columns) => _n.AddTable(columns);
    }

    private sealed class CommentSink : ISink
    {
        private readonly Comment _c;
        public CommentSink(Comment c) => _c = c;
        public void Add(Paragraph p) => _c.Paragraphs.Add(p);
        public DocTable AddTable(int columns) => _c.AddTable(columns);
    }

    private sealed class TextBoxSink : ISink
    {
        private readonly TextBox _b;
        public TextBoxSink(TextBox b) => _b = b;
        public void Add(Paragraph p) => _b.Paragraphs.Add(p);
        public DocTable AddTable(int columns) => _b.AddTable(columns);
    }

    private sealed class CellSink : ISink
    {
        private readonly TableCell _c;
        private bool _started;
        public CellSink(TableCell c) => _c = c;
        private void Start() { if (!_started) { _c.Paragraphs.Clear(); _started = true; } }
        public void Add(Paragraph p) { Start(); _c.Paragraphs.Add(p); }
        public DocTable AddTable(int columns) { Start(); return _c.AddTable(columns); }
    }

    // ---- Tables: rows and cells collected by nesting level, built when the level closes -------------

    private sealed class Cell { public readonly List<object> Blocks = new(); } // IrPara or Level
    private sealed class Row { public required List<Cell> Cells; public required Tap Tap; }
    private sealed class Level
    {
        public readonly List<Row> Rows = new();
        public List<Cell> RowCells = new();
        public Cell Current = new();
    }

    private void EmitStory(List<IrPara> paras, ISink sink, bool body)
    {
        var levels = new List<Level>();
        foreach (var p in paras)
        {
            _ct.ThrowIfCancellationRequested();
            var pap = p.Pap;
            int depth = pap.InTable ? Math.Max(1, pap.Itap) : 0;
            if (_o.MaxTableNesting is int maxNest && depth > maxNest + 1)
                throw LegacyErrors.Limit("MaxTableNesting", maxNest, depth - 1, "tables nested inside table cells");
            bool rowEnd = depth == 1 ? pap.Ttp && p.EndChar == '\u0007' : depth > 1 && pap.InnerTtp;
            while (levels.Count > depth) Close(levels, sink);
            while (levels.Count < depth) levels.Add(new Level());
            if (depth == 0)
            {
                EmitParagraph(p, sink);
                if (body && _sectionEnds.Contains(p.CpEnd) && p.CpEnd < _f.Fib.CcpText) EndSection(last: false);
                continue;
            }
            var lv = levels[depth - 1];
            if (rowEnd)
            {
                if (lv.Current.Blocks.Count > 0) { lv.RowCells.Add(lv.Current); lv.Current = new Cell(); }
                if (lv.RowCells.Count > 0) lv.Rows.Add(new Row { Cells = lv.RowCells, Tap = Tap.From(pap.TableSprms) });
                lv.RowCells = new List<Cell>();
                continue;
            }
            lv.Current.Blocks.Add(p);
            bool cellEnd = depth == 1 ? p.EndChar == '\u0007' : pap.InnerCell;
            if (cellEnd) { lv.RowCells.Add(lv.Current); lv.Current = new Cell(); }
        }
        while (levels.Count > 0) Close(levels, sink);
    }

    /// <summary>Closes the deepest open level: the table goes into the cell above it, or to the story.</summary>
    private void Close(List<Level> levels, ISink sink)
    {
        var lv = levels[^1];
        levels.RemoveAt(levels.Count - 1);
        if (lv.Current.Blocks.Count > 0) { lv.RowCells.Add(lv.Current); lv.Current = new Cell(); }
        if (lv.RowCells.Count > 0)
        {
            // Cells after the last row mark (a damaged file, or a story cut inside a table): a row of their own.
            lv.Rows.Add(new Row { Cells = lv.RowCells, Tap = lv.Rows.Count > 0 ? lv.Rows[^1].Tap : new Tap() });
            lv.RowCells = new List<Cell>();
        }
        if (lv.Rows.Count == 0) return;
        if (levels.Count == 0) Build(lv, sink.AddTable);
        else levels[^1].Current.Blocks.Add(lv);
    }

    private void Build(Level lv, Func<int, DocTable> add)
    {
        // The grid: every row's cell edges (rgdxaCenter), in twips.
        var edges = new SortedSet<int>();
        var rowEdges = new List<int[]>();
        foreach (var row in lv.Rows)
        {
            int n = row.Cells.Count;
            var e = new int[n + 1];
            var c = row.Tap.Centers;
            for (int i = 0; i <= n; i++)
            {
                int x = i < c.Length ? c[i] : (i > 0 ? e[i - 1] + 1440 : 0);
                if (i > 0 && x <= e[i - 1]) x = e[i - 1] + 1;
                e[i] = Math.Clamp(x, -31680, 31680 * 2);
            }
            rowEdges.Add(e);
            foreach (var x in e) edges.Add(x);
        }
        var grid = edges.ToList();
        int columns = grid.Count - 1;
        bool uniform = columns < 1 || columns > 63;
        if (uniform) columns = Math.Clamp(lv.Rows.Max(r => r.Cells.Count), 1, 63);
        var table = add(columns);
        table.Borders = false; // borders come from the cells' own (TC) borders, as Word stores them
        if (!uniform)
        {
            var widths = new double[columns];
            for (int i = 0; i < columns; i++) widths[i] = Math.Clamp((grid[i + 1] - grid[i]) / 20.0, 0.05, 1584);
            table.ColumnWidthsPt = widths;
        }
        var first = lv.Rows[0].Tap;
        if (first.Jc is int jc) table.Format.Alignment = jc switch { 1 => TableAlignment.Center, 2 => TableAlignment.Right, _ => TableAlignment.Left };
        if (first.WidthFts == 3 && first.Width is int tw && tw > 0) table.Format.Width = TableWidth.Points(TwPos(tw));
        else if (first.WidthFts == 2 && first.Width is int pw && pw > 0) table.Format.Width = TableWidth.Percent(Math.Min(pw / 50.0, 100));
        if (first.TTop is not null || first.TBottom is not null || first.TLeft is not null || first.TRight is not null || first.TInsideH is not null || first.TInsideV is not null)
            table.Format.Borders = new TableBorders { Top = Border(first.TTop), Bottom = Border(first.TBottom), Left = Border(first.TLeft), Right = Border(first.TRight), InsideHorizontal = Border(first.TInsideH), InsideVertical = Border(first.TInsideV) };

        for (int r = 0; r < lv.Rows.Count; r++)
        {
            var row = lv.Rows[r];
            var tap = row.Tap;
            var tr = table.AddRow();
            if (tap.Header) tr.IsHeader = true;
            if (tap.CantSplit) tr.CantSplit = true;
            if (tap.DyaRowHeight is int rh && rh != 0) { tr.HeightPt = TwPos(Math.Abs(rh)); tr.HeightRule = rh > 0 ? RowHeightRule.AtLeast : RowHeightRule.Exact; }
            var e = rowEdges[r];
            int lastEnd = 0;
            TableCell? merging = null;
            for (int c = 0; c < row.Cells.Count; c++)
            {
                var tc = c < tap.Cells.Count ? tap.Cells[c] : null;
                int start, span;
                if (uniform) { start = c; span = 1; }
                else { start = grid.BinarySearch(e[c]); span = Math.Max(1, grid.BinarySearch(e[c + 1]) - start); }
                if (start < lastEnd) start = lastEnd;
                if (start >= columns)
                {
                    // Beyond Word's 63 columns: the cell's content stays in the row's last cell.
                    if (merging is not null) EmitBlocks(row.Cells[c].Blocks, SinkFor(merging), append: true);
                    continue;
                }
                span = Math.Min(span, columns - start);
                if (tc is { Merged: true } && merging is not null)
                {
                    // A horizontally merged cell (fMerged after fFirstMerged): its span joins the first one, its content too.
                    merging.ColumnSpan += span;
                    lastEnd = start + span;
                    EmitBlocks(row.Cells[c].Blocks, SinkFor(merging), append: true);
                    continue;
                }
                if (c == 0 && start > 0) tr.GridBefore = start;
                var cell = tr.Cells[start];
                cell.ColumnSpan = span;
                lastEnd = start + span;
                merging = cell;
                if (tc is not null)
                {
                    if (tc.VertRestart) cell.VerticalMerge = VerticalMerge.Restart;
                    else if (tc.VertMerge) cell.VerticalMerge = VerticalMerge.Continue;
                    if (tc.VertAlign is 1 or 2) cell.VerticalAlignment = tc.VertAlign == 1 ? CellVerticalAlignment.Center : CellVerticalAlignment.Bottom;
                    if (tc.Shade is uint sh && Word.Hex(sh) is { } hex) cell.ShadeHex = hex;
                    if (tc.Top is not null || tc.Bottom is not null || tc.Left is not null || tc.Right is not null)
                        cell.Borders = new CellBorders { Top = Border(tc.Top), Bottom = Border(tc.Bottom), Left = Border(tc.Left), Right = Border(tc.Right) };
                }
                EmitBlocks(row.Cells[c].Blocks, SinkFor(cell));
            }
            if (lastEnd < columns) tr.GridAfter = columns - lastEnd;
        }
    }

    private readonly Dictionary<TableCell, CellSink> _cellSinks = new(ReferenceEqualityComparer.Instance);

    private CellSink SinkFor(TableCell cell)
    {
        if (!_cellSinks.TryGetValue(cell, out var s)) _cellSinks[cell] = s = new CellSink(cell);
        return s;
    }

    private void EmitBlocks(List<object> blocks, CellSink sink, bool append = false)
    {
        foreach (var b in blocks)
        {
            if (b is IrPara p)
            {
                if (append && p.Runs.Count == 0) continue; // an empty merged cell adds nothing
                EmitParagraph(p, sink);
            }
            else if (b is Level nested) Build(nested, sink.AddTable);
        }
    }
}

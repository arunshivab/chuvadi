using System.Collections.Generic;

namespace Chuvadi.Slides;

/// <summary>
/// A table, with its table style already applied to every cell. Cells covered by another cell's span are kept, with
/// <see cref="TableCell.IsCovered"/> true, so <see cref="Rows"/> is a full grid.
/// </summary>
public sealed class SlideTable
{
    internal SlideTable(IReadOnlyList<long> columnWidths, IReadOnlyList<TableRow> rows, string? styleId, string? styleName,
        TableOptions options)
    {
        ColumnWidths = columnWidths;
        Rows = rows;
        StyleId = styleId;
        StyleName = styleName;
        Options = options;
    }

    /// <summary>Column widths in EMU.</summary>
    public IReadOnlyList<long> ColumnWidths { get; }
    /// <summary>The rows.</summary>
    public IReadOnlyList<TableRow> Rows { get; }
    /// <summary>The table style's id as stored, or null.</summary>
    public string? StyleId { get; }
    /// <summary>The table style's name, when the file has its definition.</summary>
    public string? StyleName { get; }
    /// <summary>Which parts of the table style are on, as stored.</summary>
    public TableOptions Options { get; }

    /// <summary>
    /// 1.2.0 r2 (D-560): the fill behind the whole table, under the cells' own fills, or <see cref="NoFill"/> when there
    /// is none. .pptx: the table style's <c>a:tblBg</c> fill or fill reference. .odp: the fill of the
    /// <c>draw:frame</c> that holds the table. Draw it over the table's bounds before the cells; a cell with no fill
    /// of its own shows it.
    /// </summary>
    public SlideFill Background { get; internal init; } = NoFill.Instance;
}

/// <summary>The table-style switches as stored.</summary>
public readonly record struct TableOptions(bool FirstRow, bool LastRow, bool FirstColumn, bool LastColumn,
    bool BandedRows, bool BandedColumns, bool RightToLeft);

/// <summary>A table row.</summary>
public sealed class TableRow
{
    internal TableRow(long height, IReadOnlyList<TableCell> cells)
    {
        Height = height;
        Cells = cells;
    }

    /// <summary>The row height in EMU as stored (the minimum; text may make it taller).</summary>
    public long Height { get; }
    /// <summary>One cell per column.</summary>
    public IReadOnlyList<TableCell> Cells { get; }
}

/// <summary>The four sides and two diagonals of a cell's border. A null side is not drawn.</summary>
public sealed record CellBorders(LineStyle? Left, LineStyle? Top, LineStyle? Right, LineStyle? Bottom,
    LineStyle? DiagonalDown, LineStyle? DiagonalUp);

/// <summary>A table cell.</summary>
public sealed class TableCell
{
    internal TableCell(TextBody text, SlideFill fill, CellBorders borders, int rowSpan, int columnSpan, bool isCovered)
    {
        Text = text;
        Fill = fill;
        Borders = borders;
        RowSpan = rowSpan;
        ColumnSpan = columnSpan;
        IsCovered = isCovered;
    }

    /// <summary>The cell's text (its insets and anchor are in <see cref="TextBody.Properties"/>).</summary>
    public TextBody Text { get; }
    /// <summary>The cell's paint.</summary>
    public SlideFill Fill { get; }
    /// <summary>The cell's borders.</summary>
    public CellBorders Borders { get; }
    /// <summary>Rows this cell spans (1 or more).</summary>
    public int RowSpan { get; }
    /// <summary>Columns this cell spans (1 or more).</summary>
    public int ColumnSpan { get; }
    /// <summary>True when another cell's span covers this one; it is not drawn.</summary>
    public bool IsCovered { get; }
}

using System;
using System.IO;
using System.Xml;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.Internal;

/// <summary>
/// 2.3.0 (SEC-01, Audit B D-408, D-436): counts the cells <c>Workbook.Load</c> would keep, with a forward-only pass and
/// flat memory, before anything is loaded, so a workbook over <see cref="XlsxReaderOptions.MaxCells"/> is refused
/// before it costs memory (2.2.1 counted while keeping, so a 6-million-cell file used about 700 MB before it was
/// refused). The count only takes cells that certainly load (a non-empty value or inline string, a formula with
/// text, a styled empty cell when opted in), within the grid, once per position; so for well-formed cells it is never
/// higher than what Load keeps, and it never refuses a file Load would accept.
/// </summary>
internal static class CellPreCount
{
    /// <summary>The fewest bytes of sheet XML one kept cell takes: a styled empty cell, <c>&lt;c s="1"/&gt;</c>.</summary>
    internal const int MinBytesPerCell = 10;

    private const int GridRows = 1_048_576, GridColumns = 16_384;

    public static void CheckXlsx(XlsxReader reader, long maxCells)
    {
        // Skip the pass when the sheet parts can't hold more than maxCells cells. The zip's declared sizes bound what
        // reading gives (.NET never returns more than an entry declares), so a lying size can only make the count run.
        long declared = 0;
        foreach (var si in reader.Sheets)
        {
            long len = reader.SheetPartDeclaredLength(si);
            if (len > 0) declared += len;
        }
        if (declared / MinBytesPerCell <= maxCells) return;

        var ct = reader.Options.CancellationToken;
        bool styledEmpty = reader.Options.IncludeStyledEmptyCells;
        var budget = new ReadBudget(reader.Options.MaxTotalUncompressedBytes);
        long count = 0;
        foreach (var si in reader.Sheets)
        {
            using var s = reader.OpenSheetPartForCount(si, budget);
            using var xr = XmlTreeBudget.Open(s, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true,
                IgnoreProcessingInstructions = true, IgnoreWhitespace = true, CloseInput = false,
            }, si.PartUri, reader.TreeBudget);
            long lastRow = 0;
            int lastCol = 0;
            long row = 0;
            while (xr.Read())
            {
                if (xr.NodeType != XmlNodeType.Element) continue;
                if (xr.LocalName == "row")
                {
                    row = ParseLong(xr.GetAttribute("r")) is long r && r > 0 ? r : row + 1;
                    lastCol = 0;
                    continue;
                }
                if (xr.LocalName != "c") continue;
                int col = ColumnOf(xr.GetAttribute("r")) is int c && c > 0 ? c : lastCol + 1;
                bool newPosition = row > lastRow || (row == lastRow && col > lastCol);
                bool inGrid = row >= 1 && row <= GridRows && col <= GridColumns;
                bool styled = styledEmpty && ParseLong(xr.GetAttribute("s")) is long st && st > 0;
                bool kept = CellKeeps(xr) || styled;
                if (newPosition) { lastRow = row; lastCol = col; }
                if (!(kept && newPosition && inGrid)) continue;
                if (++count > maxCells)
                    throw new XlsxLimitExceededException("MaxCells", maxCells, count,
                        $"the workbook has more cells than allowed in memory (counted before loading; sheet '{si.Name}', "
                        + $"cell {CellAddress.ToA1((int)row, col)}). Read it with the streaming XlsxReader, which keeps constant memory");
                if ((count & 0xFFF) == 0) ct.ThrowIfCancellationRequested();
            }
        }
    }

    /// <summary>Reads to the end of a &lt;c&gt; element: true when it has a non-empty &lt;v&gt;, an inline string
    /// with text, or a formula with text that is not a data table.</summary>
    private static bool CellKeeps(XmlReader xr)
    {
        if (xr.IsEmptyElement) return false;
        bool keeps = false;
        int depth = xr.Depth;
        bool inValue = false;   // inside <v>, a formula with text that counts, or an inline string's <t>
        while (xr.Read())
        {
            var type = xr.NodeType;
            if (type == XmlNodeType.EndElement)
            {
                if (xr.Depth == depth) break;   // </c>
                inValue = false;
                continue;
            }
            if (keeps) continue;
            if (type == XmlNodeType.Element)
            {
                int d = xr.Depth - depth;
                inValue = !xr.IsEmptyElement && xr.LocalName switch
                {
                    "v" => d == 1,
                    "f" => d == 1 && xr.GetAttribute("t") != "dataTable",
                    "t" => d >= 2,   // is/t or is/r/t
                    _ => false,
                };
            }
            else if (inValue && type is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace)
            {
                keeps = true;   // a text node is never empty
            }
        }
        return keeps;
    }

    private static long? ParseLong(string? s)
        => s is not null && long.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;

    /// <summary>The column of an A1 reference ("BC12" gives 55), or null.</summary>
    private static int? ColumnOf(string? a1)
    {
        if (string.IsNullOrEmpty(a1)) return null;
        long col = 0;
        int i = 0;
        for (; i < a1.Length && char.IsAsciiLetter(a1[i]); i++)
        {
            col = col * 26 + (char.ToUpperInvariant(a1[i]) - 'A' + 1);
            if (col > int.MaxValue / 26) return int.MaxValue;
        }
        return i == 0 ? null : (int)col;
    }
}

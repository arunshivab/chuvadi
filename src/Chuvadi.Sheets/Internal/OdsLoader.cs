using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.Internal;

/// <summary>
/// Reads an OpenDocument spreadsheet (.ods, .ots) into a <see cref="Workbook"/> (2.3.0, R5). Values only: a cell's
/// formula is never read and nothing is evaluated; the cell holds the result the file stores. Also read: sheet
/// names and visibility, the text each cell shows, merges, column widths, custom row heights, hidden rows and
/// columns, comments (annotations) and hyperlinks (stored, never followed). Repeat counts are checked against the
/// limits before anything is expanded, and empty repeats are never expanded.
/// </summary>
internal sealed class OdsLoader
{
    private const string NsOffice = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string NsTable = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    private const string NsText = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private const string NsStyle = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private const string NsFo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private const string NsDc = "http://purl.org/dc/elements/1.1/";
    private const string NsXlink = "http://www.w3.org/1999/xlink";
    private const string NsCalcExt = "urn:org:documentfoundation:names:experimental:calc:xmlns:calcext:1.0";
    private const string NsManifest = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    private const int GridRows = 1_048_576;
    private const int GridColumns = 16_384;
    private static readonly DateTime TimeBase = new(1899, 12, 30);

    private readonly XlsxReaderOptions _o;
    private readonly ReadBudget _budget;
    private readonly Workbook _wb = new();

    // Styles from content.xml's automatic styles (the ones tables, columns and rows use).
    private readonly Dictionary<string, double> _columnWidthPx = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _customRowHeightPt = new(StringComparer.Ordinal);
    private readonly HashSet<string> _hiddenTableStyles = new(StringComparer.Ordinal);

    private long _cells;

    /// <summary>2.3.0 (SEC-01): a first pass over content.xml that only counts the cells the load would keep (repeat
    /// counts included, inside the grid), so a workbook over MaxCells is refused before any cell is kept. Repeat
    /// counts let a small content.xml stand for millions of cells, so for .ods the count runs whenever MaxCells is
    /// set; it keeps nothing but the current row.</summary>
    private readonly bool _countOnly;

    private OdsLoader(XlsxReaderOptions o, bool countOnly = false)
    {
        _o = o;
        _countOnly = countOnly;
        _budget = new ReadBudget(o.MaxTotalUncompressedBytes);
    }

    public static Workbook Load(Stream input, XlsxReaderOptions options)
    {
        try
        {
            return new OdsLoader(options).Run(input);
        }
        catch (OdsFormatException) { throw; }
        catch (OdsLimitExceededException) { throw; }
        catch (XlsxLimitExceededException ex)
        {
            throw new OdsLimitExceededException(ex.LimitName, ex.Limit, ex.Actual, ex.Detail, ex);
        }
        catch (Exception ex) when (MalformedInput.Is(ex) || ex is XlsxFormatException)
        {
            throw new OdsFormatException("The file is not a valid OpenDocument spreadsheet: " + ex.Message, ex);
        }
    }

    private Workbook Run(Stream input)
    {
        var ct = _o.CancellationToken;
        var s = PackageGuard.Check(input, _o, _budget);
        using var zip = new ZipArchive(s, ZipArchiveMode.Read, leaveOpen: true);

        CheckMimeType(zip);
        CheckNotEncrypted(zip);
        foreach (var e in zip.Entries)
            if (e.FullName.StartsWith("Basic/", StringComparison.Ordinal) || e.FullName.StartsWith("Scripts/", StringComparison.Ordinal))
            { _wb.HasMacros = true; break; }

        var content = zip.GetEntry("content.xml")
            ?? throw new OdsFormatException("The package has no content.xml, so it is not an OpenDocument spreadsheet.");
        if (_o.MaxCells is not null)
        {
            var counter = new OdsLoader(_o, countOnly: true);   // its own budget: the count doesn't use up the load's
            using var ces = content.Open();
            using var cbs = counter._budget.Wrap(ces, "content.xml", _o.MaxPartBytes);
            using var cxr = Xml(cbs, "content.xml");
            counter.ReadContent(cxr);
        }
        using (var es = content.Open())
        using (var bs = _budget.Wrap(es, "content.xml", _o.MaxPartBytes))
        using (var xr = Xml(bs, "content.xml"))
            ReadContent(xr);

        if (_wb.Sheets.Count == 0)
            throw new OdsFormatException("The file has no sheets: it is an OpenDocument file, but not a spreadsheet.");
        ct.ThrowIfCancellationRequested();
        return _wb;
    }

    // 2.3.0: content.xml is read in one pass, so only the per-tag attribute cap applies (not the tree budget).
    private XmlReader Xml(Stream s, string part) => new DepthLimitedXmlReader(new XmlTreeBudget(_o, countTrees: false).Open(s, new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = false,
        CloseInput = false,
    }, part), part);

    private void CheckMimeType(ZipArchive zip)
    {
        string? media = null;
        var mt = zip.GetEntry("mimetype");
        if (mt is not null)
        {
            using var es = mt.Open();
            using var bs = _budget.Wrap(es, "mimetype", 1024);
            using var r = new StreamReader(bs, Encoding.ASCII);
            media = r.ReadToEnd().Trim();
        }
        else
        {
            media = ManifestRootMediaType(zip);
        }
        if (media is null)
        {
            var hint = zip.GetEntry("[Content_Types].xml") is not null ? " It looks like an Office Open XML file (.xlsx): use Workbook.Load." : "";
            throw new OdsFormatException("The package has no OpenDocument media type, so it is not an .ods file." + hint);
        }
        if (media != "application/vnd.oasis.opendocument.spreadsheet" && media != "application/vnd.oasis.opendocument.spreadsheet-template")
            throw new OdsFormatException($"The file is an OpenDocument '{media}', not a spreadsheet.");
    }

    private string? ManifestRootMediaType(ZipArchive zip)
    {
        var m = zip.GetEntry("META-INF/manifest.xml");
        if (m is null) return null;
        using var es = m.Open();
        using var bs = _budget.Wrap(es, "META-INF/manifest.xml", _o.MaxPartBytes);
        using var xr = Xml(bs, "META-INF/manifest.xml");
        while (xr.Read())
            if (xr.NodeType == XmlNodeType.Element && xr.LocalName == "file-entry" && xr.NamespaceURI == NsManifest
                && xr.GetAttribute("full-path", NsManifest) == "/")
                return xr.GetAttribute("media-type", NsManifest);
        return null;
    }

    private void CheckNotEncrypted(ZipArchive zip)
    {
        var m = zip.GetEntry("META-INF/manifest.xml");
        if (m is null) return;
        using var es = m.Open();
        using var bs = _budget.Wrap(es, "META-INF/manifest.xml", _o.MaxPartBytes);
        using var xr = Xml(bs, "META-INF/manifest.xml");
        while (xr.Read())
            if (xr.NodeType == XmlNodeType.Element && xr.LocalName == "encryption-data" && xr.NamespaceURI == NsManifest)
                throw new OdsFormatException("The .ods file is password-protected (encrypted). Reading encrypted .ods files is not supported: save it without a password first.");
    }

    // ---- content.xml -----------------------------------------------------------------------------------------------

    private void ReadContent(XmlReader xr)
    {
        while (xr.Read())
        {
            if (xr.NodeType != XmlNodeType.Element) continue;
            if (xr.NamespaceURI == NsOffice && xr.LocalName == "automatic-styles") ReadAutomaticStyles(xr);
            else if (xr.NamespaceURI == NsTable && xr.LocalName == "table") ReadTable(xr);
        }
    }

    private void ReadAutomaticStyles(XmlReader xr)
    {
        if (xr.IsEmptyElement) return;
        int depth = xr.Depth;
        string? name = null, family = null;
        while (xr.Read() && !(xr.NodeType == XmlNodeType.EndElement && xr.Depth == depth))
        {
            if (xr.NodeType != XmlNodeType.Element) continue;
            if (xr.NamespaceURI == NsStyle && xr.LocalName == "style")
            {
                name = xr.GetAttribute("name", NsStyle);
                family = xr.GetAttribute("family", NsStyle);
            }
            else if (name is not null && xr.NamespaceURI == NsStyle)
            {
                switch (xr.LocalName)
                {
                    case "table-column-properties" when family == "table-column":
                        if (Length(xr.GetAttribute("column-width", NsStyle)) is double px) _columnWidthPx[name] = px;
                        break;
                    case "table-row-properties" when family == "table-row":
                        if (xr.GetAttribute("use-optimal-row-height", NsStyle) != "true"
                            && Length(xr.GetAttribute("row-height", NsStyle)) is double rpx)
                            _customRowHeightPt[name] = Math.Round(rpx * 72.0 / 96.0, 2);
                        break;
                    case "table-properties" when family == "table":
                        if (xr.GetAttribute("display", NsTable) == "false") _hiddenTableStyles.Add(name);
                        break;
                }
            }
        }
    }

    private void ReadTable(XmlReader xr)
    {
        var name = xr.GetAttribute("name", NsTable);
        if (string.IsNullOrEmpty(name)) throw new OdsFormatException("A sheet (table:table) has no name.");
        // 2.3.0 (NEW-E): Excel's sheet-name rules, so a workbook that loads can be saved as xlsx. (LibreOffice refuses
        // these characters too.)
        if (XlsxWriter.SheetNameProblem(name) is string problem)
            throw new OdsFormatException($"The sheet '{name}' has a name a worksheet can't have. {problem}");
        Sheet sheet;
        try { sheet = _wb.AddSheet(name); }
        catch (InvalidOperationException) { throw new OdsFormatException($"Two sheets are named '{name}'."); }
        var style = xr.GetAttribute("style-name", NsTable);
        if (style is not null && _hiddenTableStyles.Contains(style)) sheet.Visibility = SheetVisibility.Hidden;
        if (xr.IsEmptyElement) return;

        var t = new TableState(sheet);
        int depth = xr.Depth;
        while (xr.Read() && !(xr.NodeType == XmlNodeType.EndElement && xr.Depth == depth))
        {
            if (xr.NodeType != XmlNodeType.Element || xr.NamespaceURI != NsTable) continue;
            switch (xr.LocalName)
            {
                case "table-column": ReadColumn(xr, t); break;
                case "table-row": ReadRow(xr, t); break;
                case "table": Skip(xr); break;   // a nested table is not a sheet
                // table-row-group, table-header-rows, table-rows, table-column-group, ... are read through.
            }
        }

        if (t.OutsideGrid > 0)
            _wb.AddLoadWarning(new LoadWarning(LoadWarningKind.CellsOutsideGrid, sheet.Name, t.OutsideGrid, null,
                $"{t.OutsideGrid:N0} cell(s) beyond row {GridRows:N0} or column {GridColumns:N0} were left out: a worksheet can't hold them."));
    }

    private sealed class TableState
    {
        public TableState(Sheet sheet) { Sheet = sheet; }
        public Sheet Sheet { get; }
        public int NextColumn = 1;
        public int NextRow = 1;
        public long RowsWithContent;
        public long OutsideGrid;
    }

    private void ReadColumn(XmlReader xr, TableState t)
    {
        int repeat = Count(xr.GetAttribute("number-columns-repeated", NsTable));
        int first = t.NextColumn;
        long lastLong = (long)first + repeat - 1;
        t.NextColumn = (int)Math.Min(lastLong + 1, int.MaxValue);
        if (first > GridColumns) return;
        int last = (int)Math.Min(lastLong, GridColumns);
        var style = xr.GetAttribute("style-name", NsTable);
        bool hidden = xr.GetAttribute("visibility", NsTable) is "collapse" or "filter";
        double width = style is not null && _columnWidthPx.TryGetValue(style, out var px) ? WidthFromPixels(px) : 0;
        if (width <= 0 && !hidden) return;
        var range = new ColumnRange(first, last) { Width = width, CustomWidth = width > 0, Hidden = hidden };
        t.Sheet.AddColumnRange(range);
    }

    private void ReadRow(XmlReader xr, TableState t)
    {
        _o.CancellationToken.ThrowIfCancellationRequested();
        int repeat = Count(xr.GetAttribute("number-rows-repeated", NsTable));
        var style = xr.GetAttribute("style-name", NsTable);
        bool hidden = xr.GetAttribute("visibility", NsTable) is "collapse" or "filter";
        double? height = style is not null && _customRowHeightPt.TryGetValue(style, out var pt) ? pt : null;
        int row = t.NextRow;

        // Read the cells of one row (a repeated row repeats the same cells).
        var cells = new List<OdsCell>();
        int col = 1;
        if (!xr.IsEmptyElement)
        {
            int depth = xr.Depth;
            while (xr.Read() && !(xr.NodeType == XmlNodeType.EndElement && xr.Depth == depth))
            {
                if (xr.NodeType != XmlNodeType.Element || xr.NamespaceURI != NsTable) continue;
                if (xr.LocalName is "table-cell" or "covered-table-cell")
                {
                    var c = ReadCell(xr, col);
                    long next = (long)col + c.Repeat;
                    if (c.HasContent || c.ColSpan > 1 || c.RowSpan > 1) cells.Add(c);
                    col = (int)Math.Min(next, int.MaxValue);
                }
            }
        }

        long lastRowLong = (long)row + repeat - 1;
        t.NextRow = (int)Math.Min(lastRowLong + 1, int.MaxValue);

        bool hasContent = cells.Exists(c => c.HasContent);
        if (!hasContent && repeat > 1 && (height is null && !hidden || repeat > 1024))
            return;   // empty filler rows (LibreOffice writes ~a million of them): nothing to keep

        // Check the limits before expanding anything.
        if (hasContent)
        {
            long contentRows = repeat;
            if (_o.MaxRowsPerSheet is int maxRows && t.RowsWithContent + contentRows > maxRows)
                throw new OdsLimitExceededException(nameof(XlsxReaderOptions.MaxRowsPerSheet), maxRows, t.RowsWithContent + contentRows,
                    $"sheet '{t.Sheet.Name}' has more rows with content (a repeated row counts once per repeat).");
            long perRow = 0;
            foreach (var c in cells) if (c.HasContent) perRow += c.Repeat;
            long adding = perRow * repeat;
            if (_o.MaxCells is long maxCells && _cells + adding > maxCells)
                throw new OdsLimitExceededException(nameof(XlsxReaderOptions.MaxCells), maxCells, _cells + adding,
                    $"sheet '{t.Sheet.Name}' holds more cells (repeat counts included) than allowed"
                    + (_countOnly ? " (counted before loading)" : ""));
            t.RowsWithContent += contentRows;
        }

        if (_countOnly)
        {
            // What Place would keep: the content cells inside the grid, once per row inside the grid.
            long rowsInGrid = Math.Max(0, Math.Min(lastRowLong, GridRows) - row + 1);
            long perRowInGrid = 0;
            foreach (var c in cells)
                if (c.HasContent) perRowInGrid += Math.Max(0, Math.Min((long)c.Column + c.Repeat - 1, GridColumns) - c.Column + 1);
            _cells += perRowInGrid * rowsInGrid;
            return;
        }

        long lastInGrid = Math.Min(lastRowLong, GridRows);
        if (hasContent && lastRowLong > lastInGrid)
        {
            long rowsOutside = lastRowLong - Math.Max(lastInGrid, row - 1L);
            foreach (var c in cells) if (c.HasContent) t.OutsideGrid += c.Repeat * rowsOutside;
        }
        for (long r = row; r <= lastInGrid; r++)
        {
            int ri = (int)r;
            if (height is double h) { var rr = t.Sheet.Rows[ri]; rr.Height = h; rr.CustomHeight = true; }
            if (hidden) t.Sheet.Rows[ri].Hidden = true;
            foreach (var c in cells) Place(t, ri, c);
        }
    }

    private void Place(TableState t, int row, OdsCell c)
    {
        long times = c.HasContent ? c.Repeat : 1;   // an empty cell matters only for a merge starting at it
        for (long k = 0; k < times; k++)
        {
            long colL = c.Column + k;
            if (colL > GridColumns)
            {
                if (c.HasContent) t.OutsideGrid += times - k;
                break;
            }
            int col = (int)colL;
            if (c.HasContent)
            {
                _cells++;
                var cell = t.Sheet.Cell(row, col);
                if (c.Value is not null) cell.Value = c.Value;
                if (c.Display is not null && !(c.Value is string sv && sv == c.Display)) cell.StoredDisplayText = c.Display;
                if (k == 0)
                {
                    var a1 = CellAddress.ToA1(row, col);
                    if (c.CommentText is not null) t.Sheet.AddComment(a1, c.CommentAuthor ?? "", c.CommentText);
                    if (c.LinkHref is { Length: > 0 } href)
                    {
                        if (href[0] == '#') t.Sheet.AddHyperlink(a1, null, href.Substring(1), null, c.Display);
                        else t.Sheet.AddHyperlink(a1, href, null, null, c.Display);
                    }
                }
            }
            if (k == 0 && (c.ColSpan > 1 || c.RowSpan > 1) && !c.Covered)
            {
                int lastCol = (int)Math.Min((long)col + c.ColSpan - 1, GridColumns);
                int lastRow = (int)Math.Min((long)row + c.RowSpan - 1, GridRows);
                if (lastCol > col || lastRow > row)
                    t.Sheet.MergeCells(CellAddress.ToA1(row, col) + ":" + CellAddress.ToA1(lastRow, lastCol));
            }
        }
    }

    private sealed class OdsCell
    {
        public int Column;
        public int Repeat = 1;
        public int ColSpan = 1, RowSpan = 1;
        public bool Covered;
        public bool HasContent;
        public object? Value;
        public string? Display;
        public string? CommentAuthor, CommentText, LinkHref;
    }

    private OdsCell ReadCell(XmlReader xr, int column)
    {
        var c = new OdsCell
        {
            Column = column,
            Repeat = Count(xr.GetAttribute("number-columns-repeated", NsTable)),
            Covered = xr.LocalName == "covered-table-cell",
            ColSpan = Count(xr.GetAttribute("number-columns-spanned", NsTable)),
            RowSpan = Count(xr.GetAttribute("number-rows-spanned", NsTable)),
        };
        var type = xr.GetAttribute("value-type", NsOffice);
        var calcType = xr.GetAttribute("value-type", NsCalcExt);
        string? value = xr.GetAttribute("value", NsOffice);
        string? dateValue = xr.GetAttribute("date-value", NsOffice);
        string? timeValue = xr.GetAttribute("time-value", NsOffice);
        string? boolValue = xr.GetAttribute("boolean-value", NsOffice);
        string? stringValue = xr.GetAttribute("string-value", NsOffice);
        // table:formula is deliberately not read: values only (D-424).

        var paragraphs = new List<string>();
        if (!xr.IsEmptyElement)
        {
            int depth = xr.Depth;
            while (xr.Read() && !(xr.NodeType == XmlNodeType.EndElement && xr.Depth == depth))
            {
                if (xr.NodeType != XmlNodeType.Element) continue;
                if (xr.NamespaceURI == NsOffice && xr.LocalName == "annotation") { ReadAnnotation(xr, c); continue; }
                if (xr.NamespaceURI == NsText && xr.LocalName is "p" or "h") paragraphs.Add(ReadParagraph(xr, c));
                else if (xr.NamespaceURI == NsTable && xr.LocalName == "table") Skip(xr);
            }
        }
        string? text = paragraphs.Count == 0 ? null : string.Join("\n", paragraphs);
        c.Display = text;

        if (calcType == "error")
            c.Value = text ?? stringValue;
        else switch (type)
        {
            case "float":
            case "percentage":
            case "currency":
                c.Value = value is not null && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : (object?)(text ?? value);
                break;
            case "date":
                c.Value = ParseDate(dateValue) ?? (object?)(text ?? dateValue);
                break;
            case "time":
                c.Value = ParseDuration(timeValue) is TimeSpan ts ? (ts >= TimeSpan.Zero ? TimeBase + ts : ts) : (object?)(text ?? timeValue);
                break;
            case "boolean":
                c.Value = boolValue is "true" or "1" ? true : boolValue is "false" or "0" ? false : (object?)(text ?? boolValue);
                break;
            case "string":
                c.Value = stringValue ?? text ?? "";
                break;
            default:
                c.Value = text;   // no type: the text, if any
                break;
        }
        // An empty string is no content; a cell with only a comment still keeps its comment.
        if (c.Value is string { Length: 0 }) c.Value = null;
        c.HasContent = c.Value is not null || c.CommentText is not null;
        return c;
    }

    private void ReadAnnotation(XmlReader xr, OdsCell c)
    {
        var paras = new List<string>();
        string? author = null;
        if (!xr.IsEmptyElement)
        {
            int depth = xr.Depth;
            var ignore = new OdsCell();
            while (xr.Read() && !(xr.NodeType == XmlNodeType.EndElement && xr.Depth == depth))
            {
                if (xr.NodeType != XmlNodeType.Element) continue;
                if (xr.NamespaceURI == NsDc && xr.LocalName == "creator") author = InnerText(xr);
                else if (xr.NamespaceURI == NsText && xr.LocalName is "p" or "h") paras.Add(ReadParagraph(xr, ignore));
            }
        }
        c.CommentAuthor = author;
        c.CommentText = string.Join("\n", paras);
    }

    /// <summary>
    /// A paragraph's text by ODF's white-space rule (ODF 1.2 part 1, 6.1.2): runs of space, TAB, CR and LF in the text
    /// count as one space, and those at the start and end are dropped; text:s, text:tab and text:line-break are kept
    /// exactly. This is how LibreOffice and Excel write leading and repeated spaces, so they read back unchanged.
    /// </summary>
    private static string ReadParagraph(XmlReader xr, OdsCell c)
    {
        var sb = new StringBuilder();
        if (xr.IsEmptyElement) return "";
        int depth = xr.Depth;
        bool pendingSpace = false;   // a collapsible space seen and not yet written
        bool any = false;            // something written
        while (xr.Read() && !(xr.NodeType == XmlNodeType.EndElement && xr.Depth == depth))
        {
            switch (xr.NodeType)
            {
                case XmlNodeType.Text:
                case XmlNodeType.SignificantWhitespace:
                case XmlNodeType.Whitespace:
                case XmlNodeType.CDATA:
                    foreach (var ch in xr.Value)
                    {
                        if (ch is ' ' or '\t' or '\r' or '\n') { pendingSpace = any; continue; }
                        if (pendingSpace) { sb.Append(' '); pendingSpace = false; }
                        sb.Append(ch);
                        any = true;
                    }
                    break;
                case XmlNodeType.Element when xr.NamespaceURI == NsText:
                    switch (xr.LocalName)
                    {
                        case "s":
                            if (pendingSpace) { sb.Append(' '); pendingSpace = false; }
                            sb.Append(' ', Math.Min(Count(xr.GetAttribute("c", NsText)), 32_767));
                            any = true;
                            break;
                        case "tab":
                            if (pendingSpace) { sb.Append(' '); pendingSpace = false; }
                            sb.Append('\t'); any = true;
                            break;
                        case "line-break":
                            if (pendingSpace) { sb.Append(' '); pendingSpace = false; }
                            sb.Append('\n'); any = true;
                            break;
                        case "a":
                            c.LinkHref ??= xr.GetAttribute("href", NsXlink);
                            break;
                        case "note":
                            Skip(xr);   // a footnote's text is not the cell's text
                            break;
                    }
                    break;
                case XmlNodeType.Element when xr.NamespaceURI == NsOffice && xr.LocalName == "annotation":
                    Skip(xr);
                    break;
            }
            if (sb.Length > 32_767 * 4) break;   // far beyond a cell's 32,767 characters: stop reading this paragraph
        }
        while (!(xr.NodeType == XmlNodeType.EndElement && xr.Depth == depth) && xr.Read()) { }
        return sb.ToString();
    }

    /// <summary>The text inside an element; leaves the reader on its end tag (so the caller's loop goes on normally).</summary>
    private static string InnerText(XmlReader xr)
    {
        if (xr.IsEmptyElement) return "";
        var sb = new StringBuilder();
        int depth = xr.Depth;
        while (xr.Read() && !(xr.NodeType == XmlNodeType.EndElement && xr.Depth == depth))
            if (xr.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace)
                sb.Append(xr.Value);
        return sb.ToString();
    }

    private static void Skip(XmlReader xr)
    {
        if (xr.IsEmptyElement) return;
        int depth = xr.Depth;
        while (xr.Read() && !(xr.NodeType == XmlNodeType.EndElement && xr.Depth == depth)) { }
    }

    // ---- Values and units ------------------------------------------------------------------------------------------

    private static int Count(string? s)
        => s is not null && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 1;

    private static DateTime? ParseDate(string? s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        string[] formats = { "yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFFFFFF", "yyyy-MM-ddTHH:mm" };
        if (DateTime.TryParseExact(s, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
        return null;
    }

    /// <summary>An xs:duration such as PT18H00M00S, P1DT2H or -PT0.5S.</summary>
    internal static TimeSpan? ParseDuration(string? s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        int i = 0;
        bool neg = false;
        if (s[i] == '-') { neg = true; i++; }
        if (i >= s.Length || s[i] != 'P') return null;
        i++;
        bool inTime = false;
        double days = 0, hours = 0, minutes = 0, seconds = 0;
        while (i < s.Length)
        {
            if (s[i] == 'T') { inTime = true; i++; continue; }
            int start = i;
            while (i < s.Length && (char.IsAsciiDigit(s[i]) || s[i] == '.')) i++;
            if (i == start || i >= s.Length) return null;
            if (!double.TryParse(s.AsSpan(start, i - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)) return null;
            char unit = s[i++];
            switch (unit)
            {
                case 'D' when !inTime: days = n; break;
                case 'H' when inTime: hours = n; break;
                case 'M' when inTime: minutes = n; break;
                case 'S' when inTime: seconds = n; break;
                default: return null;   // years and months have no fixed length
            }
        }
        double total = ((days * 24 + hours) * 60 + minutes) * 60 + seconds;
        if (total > TimeSpan.MaxValue.TotalSeconds / 2) return null;
        var ts = TimeSpan.FromTicks((long)Math.Round(total * TimeSpan.TicksPerSecond));
        return neg ? -ts : ts;
    }

    /// <summary>An ODF length (in, cm, mm, pt, pc, px) in pixels at 96 dpi.</summary>
    internal static double? Length(string? s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        int u = s.Length;
        while (u > 0 && char.IsAsciiLetter(s[u - 1])) u--;
        if (!double.TryParse(s.AsSpan(0, u), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || n < 0 || double.IsInfinity(n)) return null;
        return s.Substring(u) switch
        {
            "in" => n * 96,
            "cm" => n * 96 / 2.54,
            "mm" => n * 96 / 25.4,
            "pt" => n * 96 / 72,
            "pc" => n * 16,
            "px" => n,
            _ => null,
        };
    }

    /// <summary>Pixels to Excel's column width in characters (ECMA-376 18.3.1.13, the inverse used by Excel: Calibri 11,
    /// a 7-pixel digit and 5 pixels of padding), to 1/100 character.</summary>
    internal static double WidthFromPixels(double px)
    {
        if (px <= 5) return 0;
        return Math.Min(255, Math.Truncate((px - 5) / 7 * 100 + 0.5) / 100);
    }
}

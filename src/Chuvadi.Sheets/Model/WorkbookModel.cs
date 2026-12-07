using System;
using System.Collections.Generic;
using System.Globalization;
using Chuvadi.Sheets.Internal;

namespace Chuvadi.Sheets.Model;

/// <summary>
/// Random-access in-memory workbook model. Use this when you want to build a workbook by
/// setting individual cells (rather than streaming row-by-row), or when you need to compose
/// a workbook in arbitrary order.
///
/// <code>
/// var wb = new Workbook();
/// var sheet = wb.AddSheet("Data");
/// sheet.Cell("A1").Value = "Hello";
/// sheet.Cell("B1").Formula = "SUM(C:C)";
/// sheet.Range("A1:D1").Merge();
/// sheet.Columns[1].Width = 20;
/// sheet.FreezeRows(1);
/// wb.SaveTo("file.xlsx");
/// </code>
///
/// Memory cost is proportional to populated cells (plus sheet metadata). For very large
/// datasets (10K+ rows), prefer the streaming <see cref="XlsxWriter"/> API directly.
///
/// Supports both building workbooks from scratch and load → edit → save round-trips via
/// <see cref="Load(string)"/>.
///
/// PERFORMANCE NOTE: when saving, row gaps are filled with empty row elements — a sheet
/// with cells only at A1 and A100000 still emits 100,000 row elements. The model API is
/// intended for ordinary dense sheets; for huge or very sparse data, use the streaming
/// <see cref="XlsxWriter"/> instead.
/// </summary>
public sealed partial class Workbook
{
    private readonly List<Sheet> _sheets = new();

    /// <summary>The sheets in the workbook, in tab order.</summary>
    public IReadOnlyList<Sheet> Sheets => _sheets;

    /// <summary>Defined names (named ranges, constants and formulas), workbook-level or sheet-scoped. Loaded and saved.</summary>
    public DefinedNameCollection DefinedNames { get; } = new();

    /// <summary>
    /// The complete style table of a loaded workbook (styles.xml plus theme), exactly as stored:
    /// fonts, fills, borders, number formats, cell and named-style formats, named styles,
    /// differential formats, the indexed palette and the theme. A cell's style index (the s=
    /// attribute) indexes <see cref="CellStyleTable.CellFormats"/>.
    /// <see cref="CellStyleTable.Empty"/> for a workbook built in memory (the writer builds its
    /// own table at save time). Read-only: changes are made through <see cref="Cell.Style"/>.
    /// </summary>
    public CellStyleTable StyleTable { get; internal set; } = CellStyleTable.Empty;

    /// <summary>
    /// True if a loaded workbook uses the 1904 date system. Dates are converted correctly on
    /// load; the writer always saves in the 1900 system (date values are unaffected).
    /// </summary>
    public bool Date1904 { get; internal set; }

    /// <summary>
    /// True if the loaded file contains macros (a VBA project or Excel 4.0 macro sheets).
    /// Detection only: macros are never run, and saving writes a macro-free .xlsx.
    /// </summary>
    // Set by the readers. internal set: also used by Chuvadi.Sheets.Legacy through InternalsVisibleTo (D-431); keep the
    // name and shape, or release Sheets.Legacy with the change.
    public bool HasMacros { get; internal set; }

    private readonly List<LoadWarning> _loadWarnings = new();

    /// <summary>
    /// What <see cref="Load(string)"/> left out because the model cannot hold it (since 1.7.0:
    /// cells outside the worksheet grid). Empty for a new workbook or a clean file. Loaded data
    /// is never altered; this only reports skipped content.
    /// </summary>
    public IReadOnlyList<LoadWarning> LoadWarnings => _loadWarnings;

    /// <summary>
    /// The chart sheets of a loaded workbook (tabs holding one chart), in tab order, since
    /// 1.7.0. Read-only: <see cref="SaveTo(string)"/> writes worksheets only, so chart sheets are
    /// not carried to the saved file. Empty for a new workbook.
    /// </summary>
    public IReadOnlyList<ChartSheet> ChartSheets { get; internal set; } = Array.Empty<ChartSheet>();

    // Also used by Chuvadi.Sheets.Legacy through InternalsVisibleTo (D-431); keep the name and shape, or release
    // Sheets.Legacy with the change.
    internal void AddLoadWarning(LoadWarning warning) => _loadWarnings.Add(warning ?? throw new ArgumentNullException(nameof(warning)));

    /// <summary>
    /// True when the file was an ISO/IEC 29500 Strict workbook (http://purl.oclc.org/ooxml/...
    /// namespaces; since 1.7.0 read like a Transitional one). Saving writes Transitional, as
    /// Excel's "Excel Workbook" format does.
    /// </summary>
    public bool IsStrict { get; internal set; }

    /// <summary>
    /// The defined names of a loaded file, exactly as stored (including _xlnm.Print_Area and
    /// _xlnm.Print_Titles, and names the model cannot keep). Read-only; what is saved is
    /// <see cref="DefinedNames"/> plus each sheet's <see cref="Sheet.PageSetup"/>.
    /// </summary>
    public IReadOnlyList<DefinedNameInfo> LoadedDefinedNames { get; internal set; } = Array.Empty<DefinedNameInfo>();

    /// <summary>
    /// Culture for <see cref="Cell.DisplayText"/>: decimal/group separators, group sizes,
    /// date separators, month and day names. Defaults to the loading options'
    /// <see cref="XlsxReaderOptions.DisplayCulture"/>, else invariant (Excel en-US).
    /// </summary>
    public System.Globalization.CultureInfo DisplayCulture { get; set; } = System.Globalization.CultureInfo.InvariantCulture;

    internal NumberFormatOptions DisplayOptions => new() { Culture = DisplayCulture, Date1904 = Date1904 };

    /// <summary>Loaded names the model could not keep; formulas using them are saved as their cached values.</summary>
    internal HashSet<string> UnkeptNames { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 2.3.0 (D-437): the password to modify and "read-only recommended" setting (Excel's &lt;fileSharing&gt;). A
    /// loaded workbook keeps it exactly as the file had it, and saving writes it back; null when there is none. Set it
    /// with <see cref="SetWriteProtection(string?, bool, string?)"/> and remove it with
    /// <see cref="RemoveWriteProtection"/> (D-440: the same names as Chuvadi.Docs' <c>Document</c>). It is not
    /// encryption: Excel asks for the password before it allows changes, and anyone can read the content (use
    /// <see cref="SaveTo(string, EncryptionOptions)"/> for that).
    /// </summary>
    public WriteProtection? WriteProtection { get; private set; }

    /// <summary>
    /// Sets a password to modify, hashed the way Office does (SHA-512, a random 16-byte salt, 100,000 iterations), as
    /// Excel's General Options do. It replaces any the workbook has. The first two parameters are Chuvadi.Docs'
    /// <c>Document.SetWriteProtection</c>'s (D-440).
    /// </summary>
    /// <param name="password">1 to 255 characters. Null with <paramref name="readOnlyRecommended"/> sets "read-only
    /// recommended" alone, with no password.</param>
    /// <param name="readOnlyRecommended">Excel also suggests opening the file read-only.</param>
    /// <param name="userName">Excel only: the name Excel shows when it asks for the password ("reserved by"); at most
    /// 54 characters. Null for none.</param>
    /// <exception cref="ArgumentException">The password is empty or over 255 characters; or it is null and
    /// <paramref name="readOnlyRecommended"/> is false (nothing to set: use <see cref="RemoveWriteProtection"/>).</exception>
    public Workbook SetWriteProtection(string? password, bool readOnlyRecommended = false, string? userName = null)
    {
        if (password is null)
        {
            if (!readOnlyRecommended)
                throw new ArgumentException("Give a password, or readOnlyRecommended: true for the read-only suggestion alone. To remove the protection, call RemoveWriteProtection().", nameof(password));
            WriteProtection = WriteProtection.ReadOnlyRecommendedOnly(userName);
        }
        else
        {
            WriteProtection = WriteProtection.Create(password, readOnlyRecommended, userName);
        }
        return this;
    }

    /// <summary>
    /// Sets a prepared password-to-modify setting: one made with <see cref="WriteProtection.Create"/> (another spin
    /// count, say) or taken from another workbook, which is then written exactly as it is.
    /// </summary>
    public Workbook SetWriteProtection(WriteProtection protection)
    {
        WriteProtection = protection ?? throw new ArgumentNullException(nameof(protection));
        return this;
    }

    /// <summary>Removes the password to modify and "read-only recommended", so the next save writes none. Nothing
    /// happens when there is none.</summary>
    public Workbook RemoveWriteProtection()
    {
        WriteProtection = null;
        return this;
    }

    /// <summary>
    /// True when <paramref name="password"/> is this workbook's password to modify (false when none is set). The same
    /// shape as Chuvadi.Docs' <c>Document.CheckWriteProtection</c> (D-449). See <see cref="WriteProtection.Matches"/>.
    /// </summary>
    /// <param name="password">The password to check.</param>
    /// <param name="maxSpinCount">The highest spin count that is hashed, 500,000 by default; a file that declares
    /// more throws <see cref="SpreadsheetLimitExceededException"/> ("MaxSpinCount") before any hashing. Null for no
    /// bound.</param>
    public bool CheckWriteProtection(string password, int? maxSpinCount = WriteProtection.DefaultCheckMaxSpinCount)
    {
        if (password is null) throw new ArgumentNullException(nameof(password));
        if (maxSpinCount is < 0)
            throw new ArgumentOutOfRangeException(nameof(maxSpinCount), maxSpinCount, "maxSpinCount can't be negative; pass null for no bound.");
        return WriteProtection?.Matches(password, maxSpinCount) ?? false;
    }

    internal bool IsStructureProtected { get; private set; }
    internal string? StructureProtectionPassword { get; private set; }
    internal bool LockStructure { get; private set; }
    internal bool LockWindows { get; private set; }

    /// <summary>
    /// Protects the workbook structure (sheet add/remove/rename/reorder) and/or window
    /// arrangement. Hashes the password at save time. Independent of per-sheet protection
    /// — use <see cref="Sheet.Protect(string, SheetProtectionOptions?)"/> to lock cells too.
    /// </summary>
    public Workbook Protect(string password, bool lockStructure = true, bool lockWindows = false)
    {
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("Password required.", nameof(password));
        IsStructureProtected = true;
        StructureProtectionPassword = password;
        LockStructure = lockStructure;
        LockWindows = lockWindows;
        return this;
    }

    private Sheet? _activeSheet;

    /// <summary>
    /// The sheet Excel opens on (workbook.xml &lt;workbookView activeTab&gt;). Defaults to the first
    /// sheet. Must be a sheet of this workbook and visible when saving.
    /// </summary>
    public Sheet? ActiveSheet
    {
        get => _activeSheet is not null && _sheets.Contains(_activeSheet) ? _activeSheet : _sheets.Count > 0 ? _sheets[0] : null;
        set
        {
            if (value is not null && !_sheets.Contains(value)) throw new ArgumentException("The sheet does not belong to this workbook.", nameof(value));
            _activeSheet = value;
        }
    }

    /// <summary>Adds a new sheet at the end of the tab order.</summary>
    public Sheet AddSheet(string name)
    {
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("Sheet name required.", nameof(name));
        foreach (var existing in _sheets)
            if (string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"A sheet named '{name}' already exists.");
        var sheet = new Sheet(name) { Owner = this };
        _sheets.Add(sheet);
        return sheet;
    }

    /// <summary>Looks up a sheet by name (case-insensitive). Throws if not found.</summary>
    public Sheet this[string name]
    {
        get
        {
            foreach (var s in _sheets)
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                    return s;
            throw new KeyNotFoundException($"No sheet named '{name}'.");
        }
    }

    /// <summary>
    /// Saves the workbook to the given xlsx file path. The file is replaced only when the save
    /// succeeds (it is written to a temporary file beside it first), so a failed save keeps an
    /// existing file (since 2.0.1).
    /// </summary>
    public void SaveTo(string path)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        if (_sheets.Count == 0) throw new InvalidOperationException("Workbook has no sheets.");

        using var writer = XlsxWriter.Create(path);
        WorkbookSerializer.WriteWorkbook(writer, this);
        writer.Save();
    }

    /// <summary>
    /// Saves the workbook to the given stream, from its current position. The stream is flushed
    /// and not closed (since 2.0.1; earlier versions closed it despite this documentation).
    /// </summary>
    public void SaveTo(System.IO.Stream output)
    {
        if (output is null) throw new ArgumentNullException(nameof(output));
        if (_sheets.Count == 0) throw new InvalidOperationException("Workbook has no sheets.");

        using var writer = XlsxWriter.Create(output);
        WorkbookSerializer.WriteWorkbook(writer, this);
        writer.Save();
    }

    /// <summary>
    /// Saves the workbook to an ENCRYPTED xlsx file. The file requires the password to open
    /// in Excel. Uses OOXML Agile Encryption (AES-256-CBC, PBKDF2-SHA512, HMAC-SHA512).
    /// Since 2.0.1 no plaintext reaches the disk (the temporary files are encrypted with a
    /// one-time key held only in memory, owner-only and deleted on close), and the file is
    /// replaced only when the save succeeds, so a failed save keeps an existing file.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="encryption"/> or its password is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty, or the password is empty (since 2.2.1).</exception>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]   // SaveTo(path, null) binds here, as before 2.1.0
    public void SaveTo(string path, EncryptionOptions encryption)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        if (encryption is null) throw new ArgumentNullException(nameof(encryption));
        // 2.2.1 (S-15): an empty password used to write a file no one could open. A null one keeps its
        // ArgumentNullException, as before, now thrown before anything is written.
        if (encryption.Password is null) throw new ArgumentNullException(nameof(encryption), "Encryption password cannot be null.");
        if (encryption.Password.Length == 0)
            throw new ArgumentException("Encryption password cannot be empty.", nameof(encryption));
        if (_sheets.Count == 0) throw new InvalidOperationException("Workbook has no sheets.");

        // Since 2.0.1 (D-183): the plaintext package and the row spools go to encrypted,
        // owner-only temporary files that are deleted on close, and the encrypted file is written
        // beside the target and replaces it only on success, so a failed save keeps the old file.
        // Since 2.2.1 the password is checked above, before anything is written.
        using var writer = XlsxWriter.CreateForPath(path, new XlsxWriterOptions { Encryption = encryption }, checkPassword: false);
        WorkbookSerializer.WriteWorkbook(writer, this);
        writer.Save();
    }

    /// <summary>
    /// Saves the workbook as an ENCRYPTED xlsx to the given stream, from its current position (since 2.1.0).
    /// The same file as <see cref="SaveTo(string, EncryptionOptions)"/> writes; the stream is flushed and not
    /// closed, and need not be seekable. No plaintext reaches the disk (see <see cref="XlsxWriterOptions.Encryption"/>).
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="output"/>, <paramref name="encryption"/> or its password is null.</exception>
    /// <exception cref="ArgumentException">The password is empty (since 2.2.1).</exception>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]   // SaveTo(stream, null) binds here
    public void SaveTo(System.IO.Stream output, EncryptionOptions encryption)
    {
        if (output is null) throw new ArgumentNullException(nameof(output));
        if (encryption is null) throw new ArgumentNullException(nameof(encryption));
        // 2.2.1 (S-15): an empty password used to write a file no one could open. A null one keeps its
        // ArgumentNullException, as before, now thrown before anything is written.
        if (encryption.Password is null) throw new ArgumentNullException(nameof(encryption), "Encryption password cannot be null.");
        if (encryption.Password.Length == 0)
            throw new ArgumentException("Encryption password cannot be empty.", nameof(encryption));
        if (_sheets.Count == 0) throw new InvalidOperationException("Workbook has no sheets.");

        using var writer = XlsxWriter.CreateForStream(output, new XlsxWriterOptions { Encryption = encryption }, checkPassword: false);
        WorkbookSerializer.WriteWorkbook(writer, this);
        writer.Save();
    }

    /// <summary>
    /// Saves the workbook to the given xlsx file path with every writer option (since 2.1.0):
    /// <see cref="XlsxWriterOptions.Encryption"/>, <see cref="XlsxWriterOptions.TempDirectory"/>,
    /// <see cref="XlsxWriterOptions.TempStorage"/>, <see cref="XlsxWriterOptions.UseInlineStrings"/> and
    /// <see cref="XlsxWriterOptions.FullCalculationOnLoad"/>, and the <c>Default…Format</c> options, which format a
    /// cell holding a date, time or <see cref="TimeSpan"/> that has no style, as <see cref="XlsxWriter"/> does. Null
    /// options are the defaults, the same save as <see cref="SaveTo(string)"/>. The file is replaced only when the
    /// save succeeds.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty, or an encryption password is empty.</exception>
    public void SaveTo(string path, XlsxWriterOptions? options)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        if (_sheets.Count == 0) throw new InvalidOperationException("Workbook has no sheets.");

        using var writer = XlsxWriter.Create(path, options);
        WorkbookSerializer.WriteWorkbook(writer, this);
        writer.Save();
    }

    /// <summary>
    /// Saves the workbook to the given stream, from its current position, with every writer option (since
    /// 2.1.0; see <see cref="SaveTo(string, XlsxWriterOptions)"/>). The stream is flushed and not closed.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is null.</exception>
    /// <exception cref="ArgumentException">An encryption password is empty.</exception>
    public void SaveTo(System.IO.Stream output, XlsxWriterOptions? options)
    {
        if (output is null) throw new ArgumentNullException(nameof(output));
        if (_sheets.Count == 0) throw new InvalidOperationException("Workbook has no sheets.");

        using var writer = XlsxWriter.Create(output, options);
        WorkbookSerializer.WriteWorkbook(writer, this);
        writer.Save();
    }

    /// <summary>
    /// Loads an existing xlsx file into a Workbook: cell values (strings, numbers, dates,
    /// booleans), formulas with their cached results (since 1.5.0), defined names, page setup,
    /// and, since 1.2.0, the read-side
    /// style data: <see cref="StyleTable"/>, each cell's <see cref="Cell.StyleIndex"/> and
    /// resolved <see cref="Cell.Style"/>, merged ranges, column spans, row attributes and the
    /// sheet format defaults.
    ///
    /// Round-trip (load → save) keeps values, formulas with their cached results, defined names,
    /// page setup (print area and titles, margins, header/footer, breaks), merges, and (since
    /// 1.6.0) row heights/visibility/grouping/styles, column widths/visibility/grouping/styles,
    /// the sheet format defaults, the sheet view (frozen and split panes, zoom, gridlines,
    /// selection), tab colour, sheet visibility, the active sheet, conditional formats (including
    /// Excel 2010 extension rules) and data validation, plus the style properties the writer
    /// supports. Formulas that refer to other workbooks, to tables or to defined names the model
    /// could not keep, and data-table (TABLE()) cells, are saved as their cached values, since
    /// those targets are not saved. It does NOT keep: tables, charts, pivots, drawings (read into
    /// <see cref="Sheet.Drawings"/> but not written), comments, or named cell styles
    /// (<see cref="CellStyle.StyleName"/>). Since 2.3.0 the extended <see cref="CellStyle"/> properties added in 1.2.0
    /// are saved too.
    ///
    /// For read-only access to large files, prefer <see cref="XlsxReader"/> directly.
    /// </summary>
    public static Workbook Load(string path)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        return Load(path, password: null, options: null);
    }

    /// <summary>
    /// Loads a possibly-encrypted xlsx. If the file is encrypted, the password is required;
    /// if not encrypted, the password is ignored.
    /// </summary>
    public static Workbook Load(string path, string? password)
        => Load(path, password, options: null);

    /// <summary>
    /// Loads a possibly-encrypted xlsx with reader options (e.g.
    /// <see cref="XlsxReaderOptions.IncludeStyledEmptyCells"/>, <see cref="XlsxReaderOptions.MaxPartBytes"/>).
    /// Pass null for <paramref name="password"/> when the file is not encrypted.
    /// <see cref="XlsxReaderOptions.TreatFirstRowAsHeaders"/> is ignored: the model always loads row 1 as data.
    /// </summary>
    public static Workbook Load(string path, string? password, XlsxReaderOptions? options)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        var opts = ModelOptions(options);

        using var fileStream = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read);
        using var reader = XlsxReader.Open(fileStream, password, opts);   // decrypts when needed
        return Internal.MalformedInput.Run(() => WorkbookLoader.Load(reader));
    }

    /// <summary>Loads a workbook from an open stream. The stream is not closed.</summary>
    public static Workbook Load(System.IO.Stream input) => Load(input, options: null);

    /// <summary>Loads a workbook from an open stream with reader options. The stream is not closed.</summary>
    public static Workbook Load(System.IO.Stream input, XlsxReaderOptions? options)
        => Load(input, null, options);

    /// <summary>
    /// Loads a possibly encrypted workbook from an open stream (the password is ignored when
    /// the stream is not encrypted). The stream is not closed.
    /// </summary>
    public static Workbook Load(System.IO.Stream input, string? password, XlsxReaderOptions? options)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        using var reader = XlsxReader.Open(input, password, ModelOptions(options));
        return Internal.MalformedInput.Run(() => WorkbookLoader.Load(reader));
    }

    /// <summary>The caller's options (copied, never mutated) with headers off for the model loader.</summary>
    private static XlsxReaderOptions ModelOptions(XlsxReaderOptions? options)
    {
        var o = options?.Clone() ?? new XlsxReaderOptions();
        o.TreatFirstRowAsHeaders = false;
        return o;
    }
}

/// <summary>
/// One sheet in a <see cref="Workbook"/>. Cells are stored in a sparse dictionary keyed by
/// (row, column) — empty cells consume no memory.
/// </summary>
public sealed class Sheet
{
    private readonly Dictionary<(int Row, int Col), Cell> _cells = new();
    private readonly Dictionary<int, double> _columnWidths = new();      // 1-based column → width set via Columns[n].Width
    private readonly List<ColumnRange> _columnRanges = new();            // <col> spans as loaded from a file
    private readonly Dictionary<int, RowData> _rows = new();             // 1-based row → stored <row> attributes
    private readonly List<string> _mergeRanges = new();
    private readonly List<(string Range, DataValidation Validation)> _validations = new();
    private readonly List<ConditionalFormatting> _conditionalFormats = new();
    private readonly Dictionary<int, ColumnOverride> _columnOverrides = new();   // per-column settings set in code
    private List<DrawingObject> _drawings = new();

    internal Sheet(string name) { Name = name; }

    /// <summary>The workbook this sheet belongs to (for style-table lookups).</summary>
    internal Workbook? Owner { get; init; }

    internal CellStyleTable StyleTable => Owner?.StyleTable ?? CellStyleTable.Empty;

    public string Name { get; }

    /// <summary>Rows frozen at the top (from <see cref="View"/>; 0 when not frozen).</summary>
    public int FreezeRowCount => View.FrozenRows;

    /// <summary>Columns frozen at the left (from <see cref="View"/>; 0 when not frozen).</summary>
    public int FreezeColumnCount => View.FrozenColumns;
    public string? AutoFilterRange { get; private set; }

    internal bool IsProtected { get; private set; }
    internal string? ProtectionPassword { get; private set; }
    internal SheetProtectionOptions? ProtectionOptions { get; private set; }

    /// <summary>
    /// Protects the sheet against editing. See <see cref="SheetProtectionOptions"/> for
    /// per-action flags. The password is hashed at save time.
    /// </summary>
    public Sheet Protect(string password, SheetProtectionOptions? options = null)
    {
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("Password required.", nameof(password));
        IsProtected = true;
        ProtectionPassword = password;
        ProtectionOptions = options ?? new SheetProtectionOptions();
        return this;
    }

    /// <summary>Per-column accessor: <c>sheet.Columns[3].Width = 20</c>.</summary>
    public ColumnIndexer Columns => new(this);

    /// <summary>
    /// Per-row accessor: <c>sheet.Rows[5].Height = 30</c>, <c>.Hidden</c>, <c>.OutlineLevel</c>,
    /// <c>.Style</c>. Reports a loaded file's row attributes; settable and saved since 1.6.0.
    /// </summary>
    public RowIndexer Rows => new(this);

    /// <summary>
    /// Sheet-wide row and column defaults (&lt;sheetFormatPr&gt;). For a loaded file these are the
    /// file's values; for a sheet built in memory they hold Excel's defaults.
    /// </summary>
    public SheetFormat Format { get; } = new();

    /// <summary>
    /// Print settings: paper, orientation, scale or fit-to, margins, header/footer, gridlines
    /// and headings, centring, page breaks, print area and print titles. A loaded file's
    /// settings; Excel's defaults for a sheet built in memory. Saved with the workbook (values
    /// left at their defaults are not written).
    /// </summary>
    public PageSetup PageSetup { get; private set; } = new();

    /// <summary>
    /// Visible, hidden or very hidden (workbook.xml). Settable since 1.6.0; saving needs at
    /// least one visible sheet, and the <see cref="Workbook.ActiveSheet"/> must be visible.
    /// </summary>
    public SheetVisibility Visibility { get; set; }

    /// <summary>
    /// How the sheet shows in Excel's window: gridlines, headings, zeros, zoom, view mode,
    /// frozen or split panes, selection. Loaded and saved.
    /// </summary>
    public SheetView View { get; private set; } = new();

    /// <summary>Whether gridlines show on screen (<c>View.ShowGridLines</c>). Default true. Printing uses <see cref="PageSetup.PrintGridlines"/>.</summary>
    public bool ShowGridLines { get => View.ShowGridLines; set => View.ShowGridLines = value; }

    /// <summary>True if the sheet is laid out right-to-left, column A on the right (<c>View.RightToLeft</c>).</summary>
    public bool RightToLeft { get => View.RightToLeft; set => View.RightToLeft = value; }

    /// <summary>Excel view mode stored for the sheet (<c>View.ViewMode</c>).</summary>
    public SheetViewMode ViewMode { get => View.ViewMode; set => View.ViewMode = value; }

    /// <summary>Zoom percentage of the sheet view, 10–400 (<c>View.ZoomScale</c>). Default 100.</summary>
    public int ZoomScale { get => View.ZoomScale; set => View.ZoomScale = value; }

    private string? _tabColor;

    /// <summary>
    /// The sheet tab colour, "RRGGBB" (a leading '#' or an alpha byte is accepted when setting),
    /// or null for none. A loaded theme or indexed colour is resolved to RGB.
    /// </summary>
    public string? TabColor
    {
        get => _tabColor;
        set => _tabColor = value is null ? null : CellStyleBuilder.NormalizeHex(value)
            ?? throw new ArgumentException($"'{value}' is not an RGB colour (\"RRGGBB\").", nameof(value));
    }

    /// <summary>
    /// Pictures, shapes, connectors, groups and charts anchored on the sheet, from its drawing
    /// part, in file order. Read-only and not written on save in this release.
    /// </summary>
    public IReadOnlyList<DrawingObject> Drawings => _drawings;

    internal void SetLoadedDrawings(List<DrawingObject> drawings) => _drawings = drawings;

    private readonly List<Hyperlink> _hyperlinks = new();

    /// <summary>
    /// The sheet's cell and range hyperlinks, in file order (since 1.7.0). Loaded with targets
    /// resolved; saved on <see cref="Workbook.SaveTo(string)"/>. Add, remove or replace entries
    /// freely; the linked cells' values and styles are separate (a linked cell is usually blue
    /// and underlined through its own style).
    /// </summary>
    public IList<Hyperlink> Hyperlinks => _hyperlinks;

    /// <summary>Adds a hyperlink over a cell or range. See <see cref="Hyperlink(string, string?, string?, string?, string?)"/>.</summary>
    public Sheet AddHyperlink(string reference, string? target = null, string? location = null, string? tooltip = null, string? display = null)
    {
        _hyperlinks.Add(new Hyperlink(reference, target, location, tooltip, display));
        return this;
    }

    private readonly List<CellComment> _comments = new();

    /// <summary>
    /// The sheet's cell comments (notes), in file order (since 1.7.0): loaded with author,
    /// text runs, box anchor and visibility; saved on <see cref="Workbook.SaveTo(string)"/>.
    /// Add, remove or replace entries freely.
    /// </summary>
    public IList<CellComment> Comments => _comments;

    /// <summary>Adds a comment (note) to a cell.</summary>
    public Sheet AddComment(string reference, string author, string text)
    {
        _comments.Add(new CellComment(reference, author, text));
        return this;
    }

    private IReadOnlyList<HeaderFooterPicture> _hfPictures = Array.Empty<HeaderFooterPicture>();

    /// <summary>The pictures in the headers and footers (&amp;G), as loaded. Read-only; not written on save. Since 1.7.0.</summary>
    public IReadOnlyList<HeaderFooterPicture> HeaderFooterPictures => _hfPictures;

    internal void SetLoadedHeaderFooterPictures(List<HeaderFooterPicture> pictures) => _hfPictures = pictures;

    /// <summary>The first hyperlink covering the 1-based cell, or null.</summary>
    public Hyperlink? FindHyperlink(int row, int column)
    {
        foreach (var h in _hyperlinks) if (h.Contains(row, column)) return h;
        return null;
    }

    internal void SetLoaded(PageSetup page, SheetView view, string? tabColor,
                            List<ConditionalFormatting> conditionalFormats, List<(string Range, DataValidation Validation)> validations)
    {
        PageSetup = page;
        View = view;
        _tabColor = tabColor;
        _conditionalFormats.AddRange(conditionalFormats);
        _validations.AddRange(validations);
    }

    /// <summary>
    /// The &lt;col&gt; spans of a loaded file, in file order, exactly as stored (not expanded per
    /// column). Empty for a sheet built in memory. Use <see cref="Columns"/> for per-column lookup.
    /// </summary>
    public IReadOnlyList<ColumnRange> ColumnRanges => _columnRanges;

    /// <summary>Rows for which the file stored attributes (height, hidden, style, ...), in row order.</summary>
    public IEnumerable<Row> DefinedRows
    {
        get
        {
            var keys = new List<int>(_rows.Keys);
            keys.Sort();
            foreach (var k in keys) yield return new Row(k, _rows[k], StyleTable, this);
        }
    }

    /// <summary>Iteration over only the populated cells.</summary>
    public IEnumerable<Cell> PopulatedCells => _cells.Values;

    internal IReadOnlyDictionary<(int Row, int Col), Cell> CellMap => _cells;
    /// <summary>
    /// Merged cell ranges as A1 range strings (e.g. "A1:C2"), in the order they were added or,
    /// for a loaded workbook, in file order. The top-left cell of each range holds the value.
    /// Populated by <see cref="Workbook.Load(string)"/>; add ranges with <see cref="MergeCells"/>.
    /// </summary>
    public IReadOnlyList<string> MergeRanges => _mergeRanges;
    /// <summary>Data validation rules with their ranges (sqref, e.g. "B2:B100 D2"): loaded ones, then added ones. Saved.</summary>
    public IReadOnlyList<(string Range, DataValidation Validation)> DataValidations => _validations;

    /// <summary>Conditional formatting blocks: loaded ones (including Excel 2010 extension rules), then added ones. Saved.</summary>
    public IReadOnlyList<ConditionalFormatting> ConditionalFormats => _conditionalFormats;

    /// <summary>
    /// An evaluator that tells, per cell, what the sheet's conditional formats change (fill,
    /// font, number format, borders) and the data bar or icon to draw, as Excel shows them, from
    /// the cells' values (cached results for formulas). See <see cref="ConditionalFormatEvaluator"/>.
    /// Build it after the sheet's values are final.
    /// </summary>
    public ConditionalFormatEvaluator EvaluateConditionalFormats(ConditionalFormatOptions? options = null)
        => new(_conditionalFormats, StyleTable, new SheetValueSource(this), options);

    /// <summary>Removes every conditional format and data validation (loaded or added).</summary>
    public Sheet ClearConditionalFormatsAndValidations()
    {
        _conditionalFormats.Clear();
        _validations.Clear();
        return this;
    }

    /// <summary>The cell at the 1-based row and column, or null when the sheet holds none. Does not create cells.</summary>
    public Cell? FindCell(int row, int column) => _cells.TryGetValue((row, column), out var c) ? c : null;

    /// <summary>The cell at the A1 address, or null when the sheet holds none. Does not create cells.</summary>
    public Cell? FindCell(string address)
    {
        var (row, col) = CellAddress.ParseA1(address);
        return FindCell(row, col);
    }

    /// <summary>Gets or creates a cell at the given A1 address.</summary>
    public Cell Cell(string address)
    {
        var (row, col) = CellAddress.ParseA1(address);
        return Cell(row, col);
    }

    /// <summary>Gets or creates a cell at the given (1-based row, 1-based column).</summary>
    public Cell Cell(int row, int column)
    {
        // One hash lookup for both the find and the insert.
        ref var slot = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_cells, (row, column), out _);
        return slot ??= new Cell(row, column) { Owner = this };
    }

    /// <summary>2.2.1 (P5): the number of cells the sheet holds, for the loader's MaxCells count.</summary>
    internal int CellCount => _cells.Count;

    /// <summary>Returns a range descriptor for the given A1 range.</summary>
    public Range Range(string range)
    {
        if (string.IsNullOrEmpty(range)) throw new ArgumentException("Range required.", nameof(range));
        return new Range(this, range);
    }

    /// <summary>Merges a range of cells. The merged value comes from the top-left cell.</summary>
    public Sheet MergeCells(string range)
    {
        if (string.IsNullOrEmpty(range)) throw new ArgumentException("Range required.", nameof(range));
        _mergeRanges.Add(range);
        return this;
    }

    /// <summary>Adds an autofilter over the given range.</summary>
    public Sheet AutoFilter(string range)
    {
        AutoFilterRange = range ?? throw new ArgumentNullException(nameof(range));
        return this;
    }

    /// <summary>Freezes the first <paramref name="rows"/> rows (keeps frozen columns). Same as <c>View.Freeze</c>.</summary>
    public Sheet FreezeRows(int rows)
    {
        if (rows < 0) throw new ArgumentOutOfRangeException(nameof(rows));
        View.Freeze(rows, FreezeColumnCount);
        return this;
    }

    /// <summary>Freezes the first <paramref name="cols"/> columns (keeps frozen rows). Same as <c>View.Freeze</c>.</summary>
    public Sheet FreezeColumns(int cols)
    {
        if (cols < 0) throw new ArgumentOutOfRangeException(nameof(cols));
        View.Freeze(FreezeRowCount, cols);
        return this;
    }

    /// <summary>The page header shown when printing (Excel header/footer codes). Null = none. Same as <c>PageSetup.HeaderFooter.OddHeader</c>.</summary>
    public string? PageHeader => PageSetup.HeaderFooter.OddHeader;

    /// <summary>The page footer shown when printing (Excel header/footer codes). Null = none. Same as <c>PageSetup.HeaderFooter.OddFooter</c>.</summary>
    public string? PageFooter => PageSetup.HeaderFooter.OddFooter;

    /// <summary>
    /// Sets the page header and/or footer for printing and Page Layout view. Text uses Excel's
    /// header/footer codes (&amp;L/&amp;C/&amp;R sections, &amp;P page number, &amp;N page count,
    /// &amp;D date, &amp;F file name, &amp;A sheet name); plain text is centered.
    /// Pass null to leave a part unset.
    /// </summary>
    public Sheet SetHeaderFooter(string? header, string? footer)
    {
        PageSetup.HeaderFooter.OddHeader = header;
        PageSetup.HeaderFooter.OddFooter = footer;
        return this;
    }

    /// <summary>
    /// The style Excel renders a cell with, without creating the cell: a cell that exists uses
    /// its own <see cref="Cell.Style"/> (null = workbook default); a cell the sheet does not hold
    /// uses the row style (when the row has customFormat), else the column style, else null.
    /// </summary>
    public CellStyle? GetEffectiveStyle(int row, int column)
    {
        if (_cells.TryGetValue((row, column), out var cell)) return cell.Style;
        if (_rows.TryGetValue(row, out var rd) && rd.CustomFormat && rd.StyleIndex > 0)
            return StyleTable.ResolveCellFormat(rd.StyleIndex);
        var span = FindColumnRange(column);
        return span is not null && span.StyleIndex > 0 ? StyleTable.ResolveCellFormat(span.StyleIndex) : null;
    }

    /// <summary>Adds a data validation rule over the given range.</summary>
    public Sheet AddDataValidation(string range, DataValidation validation)
    {
        if (string.IsNullOrEmpty(range)) throw new ArgumentException("Range required.", nameof(range));
        if (validation is null) throw new ArgumentNullException(nameof(validation));
        _validations.Add((range, validation));
        return this;
    }

    /// <summary>Adds a conditional formatting rule over the given range (or space-separated ranges).</summary>
    public Sheet AddConditionalFormat(string range, ConditionalFormatRule rule)
    {
        if (string.IsNullOrEmpty(range)) throw new ArgumentException("Range required.", nameof(range));
        if (rule is null) throw new ArgumentNullException(nameof(rule));
        _conditionalFormats.Add(new ConditionalFormatting(SheetExtrasParser.SplitRanges(range), new[] { (ConditionalRule)rule }));
        return this;
    }

    /// <summary>Adds a conditional formatting block (several ranges and rules).</summary>
    public Sheet AddConditionalFormatting(ConditionalFormatting formatting)
    {
        _conditionalFormats.Add(formatting ?? throw new ArgumentNullException(nameof(formatting)));
        return this;
    }

    // ---- Auto-fit ----------------------------------------------------------------------

    private AutoFitOptions? _autoFitAll;
    private AutoFitOptions? _autoFitColumnsOptions;
    private readonly SortedSet<int> _autoFitColumns = new();

    /// <summary>
    /// Sizes every column that has data to its content when the workbook is saved (cells as
    /// displayed: number format, font, size, bold). Widths set with <c>Columns[n].Width</c>
    /// win. Wrapped, merged and rotated cells are not measured; formula cells are measured by
    /// their cached result when they have one. Computed at save, so
    /// cells added after this call count. See <see cref="AutoFitOptions"/>.
    /// </summary>
    public Sheet AutoFitColumns(AutoFitOptions? options = null)
    {
        _autoFitAll = options ?? AutoFitOptions.Default;
        return this;
    }

    /// <summary>Turns off auto-fit set by <see cref="AutoFitColumns"/> or <see cref="Column.AutoFit"/>.</summary>
    public Sheet ClearAutoFit()
    {
        _autoFitAll = null;
        _autoFitColumns.Clear();
        return this;
    }

    internal void AddAutoFitColumn(int column, AutoFitOptions? options)
    {
        _autoFitColumns.Add(column);
        if (options is not null) _autoFitColumnsOptions = options;
    }

    internal bool IsAutoFitColumn(int column)
        => _autoFitAll is { } all ? (all.Columns is null || ContainsColumn(all.Columns, column))
                                  : _autoFitColumns.Contains(column);

    private static bool ContainsColumn(IReadOnlyCollection<int> cols, int c)
    {
        foreach (var x in cols) if (x == c) return true;
        return false;
    }

    /// <summary>The options the writer should auto-fit with, or null when auto-fit is off.</summary>
    internal AutoFitOptions? EffectiveAutoFit()
    {
        if (_autoFitAll is not null) return _autoFitAll;
        if (_autoFitColumns.Count == 0) return null;
        var o = _autoFitColumnsOptions ?? AutoFitOptions.Default;
        return new AutoFitOptions
        {
            MaxWidth = o.MaxWidth, MinWidth = o.MinWidth, MaxRowsToMeasure = o.MaxRowsToMeasure,
            ExtraWidth = o.ExtraWidth, AllowForFilterButton = o.AllowForFilterButton, Format = o.Format,
            Columns = new List<int>(_autoFitColumns),
        };
    }

    /// <summary>Width set through <c>Columns[n].Width</c> wins; otherwise the loaded span's width; otherwise 0.</summary>
    internal double GetColumnWidth(int column)
    {
        if (_columnWidths.TryGetValue(column, out var w)) return w;
        return FindColumnRange(column)?.Width ?? 0;
    }

    internal bool HasColumnWidthOverride(int column) => _columnWidths.ContainsKey(column);

    internal void SetColumnWidthInternal(int column, double width) =>
        _columnWidths[column] = width;

    /// <summary>The loaded span covering <paramref name="column"/>; the last one wins if a malformed file overlaps spans.</summary>
    internal ColumnRange? FindColumnRange(int column)
    {
        for (int i = _columnRanges.Count - 1; i >= 0; i--)
        {
            var r = _columnRanges[i];
            if (column >= r.Min && column <= r.Max) return r;
        }
        return null;
    }

    internal void AddColumnRange(ColumnRange range) => _columnRanges.Add(range);

    internal void SetRowData(int row, RowData data) => _rows[row] = data;

    internal Row GetRow(int row) => new(row, _rows.TryGetValue(row, out var d) ? d : null, StyleTable, this);

    internal RowData GetOrCreateRowData(int row)
    {
        if (!_rows.TryGetValue(row, out var d)) _rows[row] = d = new RowData();
        return d;
    }

    internal IReadOnlyDictionary<int, RowData> RowDataMap => _rows;

    internal ColumnOverride? GetColumnOverride(int column) => _columnOverrides.TryGetValue(column, out var o) ? o : null;

    internal ColumnOverride EditColumn(int column)
    {
        if (!_columnOverrides.TryGetValue(column, out var o)) _columnOverrides[column] = o = new ColumnOverride();
        return o;
    }

    /// <summary>
    /// The &lt;col&gt; spans the writer should emit: loaded spans that carry anything (width,
    /// hidden, outline, style), split around columns set in code (width or any setting), plus
    /// those columns individually — sorted and non-overlapping, as Excel requires. A sheet built
    /// in memory yields exactly its set columns, as before.
    /// </summary>
    internal List<ColumnSpec> GetColumnsForWrite()
    {
        var result = new List<ColumnSpec>();
        var set = new SortedSet<int>(_columnWidths.Keys);
        foreach (var k in _columnOverrides.Keys) set.Add(k);

        // Auto-fitted columns that have data drop their loaded span width (auto-fit decides);
        // a width set through Columns[n].Width still wins. Spans are split around both.
        var cut = new SortedSet<int>(set);
        var widthCut = new SortedSet<int>();
        if (_autoFitAll is not null || _autoFitColumns.Count > 0)
            foreach (var key in _cells.Keys)
                if (IsAutoFitColumn(key.Col) && !_columnWidths.ContainsKey(key.Col)) { cut.Add(key.Col); widthCut.Add(key.Col); }

        foreach (var span in _columnRanges)
        {
            bool carries = span.Width > 0 || span.Hidden || span.OutlineLevel > 0 || span.Collapsed || span.StyleIndex > 0;
            if (!carries) continue;
            int start = span.Min;
            foreach (var o in cut)
            {
                if (o < start || o > span.Max) continue;
                if (o > start) result.Add(SpecFromSpan(span, start, o - 1));
                start = o + 1;
            }
            if (start <= span.Max) result.Add(SpecFromSpan(span, start, span.Max));
        }
        // Columns set in code, and auto-fitted columns that had loaded attributes besides width.
        var individual = new SortedSet<int>(set);
        foreach (var c in widthCut)
            if (FindColumnRange(c) is { } r && (r.Hidden || r.OutlineLevel > 0 || r.Collapsed || r.StyleIndex > 0)) individual.Add(c);
        foreach (var c in individual)
        {
            var span = FindColumnRange(c);
            var o = GetColumnOverride(c);
            double width = _columnWidths.TryGetValue(c, out var w) ? w : widthCut.Contains(c) ? 0 : span?.Width ?? 0;
            var spec = new ColumnSpec(c, c, width)
            {
                Hidden = o?.Hidden ?? span?.Hidden ?? false,
                OutlineLevel = o?.OutlineLevel ?? span?.OutlineLevel ?? 0,
                Collapsed = o?.Collapsed ?? span?.Collapsed ?? false,
                BestFit = o?.BestFit ?? span?.BestFit ?? false,
                Style = o is { StyleSet: true } ? o.Style : span is { StyleIndex: > 0 } ? StyleTable.ResolveCellFormat(span.StyleIndex) : null,
            };
            if (spec.Width > 0 || spec.Hidden || spec.OutlineLevel > 0 || spec.Collapsed || spec.Style is not null)
                result.Add(spec);
        }

        result.Sort((a, b) => a.Min.CompareTo(b.Min));
        return result;
    }

    private ColumnSpec SpecFromSpan(ColumnRange span, int min, int max) => new(min, max, span.Width)
    {
        Hidden = span.Hidden,
        OutlineLevel = span.OutlineLevel,
        Collapsed = span.Collapsed,
        BestFit = span.BestFit,
        Style = span.StyleIndex > 0 ? StyleTable.ResolveCellFormat(span.StyleIndex) : null,
    };
}

/// <summary>Column settings made in code (null = not set; the loaded span's value applies).</summary>
internal sealed class ColumnOverride
{
    public bool? Hidden;
    public int? OutlineLevel;
    public bool? Collapsed;
    public bool? BestFit;
    public CellStyle? Style;
    public bool StyleSet;
}

/// <summary>One &lt;col&gt; span to write.</summary>
internal sealed class ColumnSpec
{
    public ColumnSpec(int min, int max, double width) { Min = min; Max = max; Width = width; }
    public int Min { get; }
    public int Max { get; }
    public double Width { get; }
    public bool Hidden { get; init; }
    public int OutlineLevel { get; init; }
    public bool Collapsed { get; init; }
    public bool BestFit { get; init; }
    public CellStyle? Style { get; init; }
}

/// <summary>
/// Indexer for <c>sheet.Columns[N]</c>. Returns a settable column accessor.
/// </summary>
public readonly struct ColumnIndexer
{
    private readonly Sheet _sheet;
    internal ColumnIndexer(Sheet sheet) { _sheet = sheet; }
    public Column this[int column1Based] => new(_sheet, column1Based);
}

/// <summary>
/// Per-column settings accessor. Class (not struct) so property setters work via the indexer.
/// Properties report what a loaded file stores for the &lt;col&gt; span covering this column;
/// since 1.6.0 width, hidden, outline level, collapsed, best-fit and style are settable and saved.
/// </summary>
public sealed class Column
{
    private readonly Sheet _sheet;
    private readonly int _column;
    internal Column(Sheet sheet, int column) { _sheet = sheet; _column = column; }

    /// <summary>The 1-based column number.</summary>
    public int Number => _column;

    /// <summary>
    /// The column width in Excel character units. 0 means default width (see
    /// <see cref="SheetFormat.DefaultColumnWidth"/>). A width set here overrides a loaded value.
    /// </summary>
    public double Width
    {
        get => _sheet.GetColumnWidth(_column);
        set
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            _sheet.SetColumnWidthInternal(_column, value);
        }
    }

    /// <summary>
    /// The width the column renders at, in &lt;col width&gt; units: <see cref="Width"/> when set,
    /// else the sheet's default (<see cref="SheetFormat.DefaultWidth"/>). Hidden columns report
    /// their width too; check <see cref="Hidden"/>.
    /// </summary>
    public double EffectiveWidth { get { var w = Width; return w > 0 ? w : _sheet.Format.DefaultWidth(); } }

    /// <summary>
    /// <see cref="EffectiveWidth"/> in screen pixels at 96 dpi (since 2.1.0), by ECMA-376 §18.3.1.13:
    /// Truncate(((256 × width + Truncate(128 / MDW)) / 256) × MDW), the formula Chuvadi.Layout uses.
    /// <paramref name="maxDigitWidth"/> is the widest digit of the workbook's default font in pixels (MDW): 7 for
    /// Calibri 11, Excel's default. These are screen units, not printed width: Excel prints a character slightly
    /// wider than it draws it. Hidden columns report their width too; check <see cref="Hidden"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDigitWidth"/> is not a positive finite number.</exception>
    public int WidthInPixels(double maxDigitWidth = 7) => SheetFormat.WidthToPixels(EffectiveWidth, maxDigitWidth);

    /// <summary><see cref="WidthInPixels"/> in points (pixels × 72 / 96), since 2.1.0.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDigitWidth"/> is not a positive finite number.</exception>
    public double WidthInPoints(double maxDigitWidth = 7) => WidthInPixels(maxDigitWidth) * 0.75;

    /// <summary>The loaded &lt;col&gt; span covering this column, or null if the file defines none.</summary>
    public ColumnRange? Range => _sheet.FindColumnRange(_column);

    /// <summary>True if the width is user-set: set through <see cref="Width"/>, or customWidth in the file.</summary>
    public bool CustomWidth => _sheet.HasColumnWidthOverride(_column) || (Range?.CustomWidth ?? false);

    private ColumnOverride? Override => _sheet.GetColumnOverride(_column);

    /// <summary>True if the width is marked best-fit (auto-fit). Settable.</summary>
    public bool BestFit
    {
        get => Override?.BestFit ?? Range?.BestFit ?? false;
        set => _sheet.EditColumn(_column).BestFit = value;
    }

    /// <summary>True if the column is hidden. Settable.</summary>
    public bool Hidden
    {
        get => Override?.Hidden ?? Range?.Hidden ?? false;
        set => _sheet.EditColumn(_column).Hidden = value;
    }

    /// <summary>True if phonetic (furigana) information is shown for the column.</summary>
    public bool Phonetic => Range?.Phonetic ?? false;

    /// <summary>Outline (grouping) level, 0..7. 0 = not grouped. Settable.</summary>
    public int OutlineLevel
    {
        get => Override?.OutlineLevel ?? Range?.OutlineLevel ?? 0;
        set
        {
            if (value is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(value), value, "Outline levels are 0 to 7.");
            _sheet.EditColumn(_column).OutlineLevel = value;
        }
    }

    /// <summary>True if the outline group this column belongs to is collapsed. Settable.</summary>
    public bool Collapsed
    {
        get => Override?.Collapsed ?? Range?.Collapsed ?? false;
        set => _sheet.EditColumn(_column).Collapsed = value;
    }

    /// <summary>Default cell-format (xf) index for the column's empty cells as loaded, or -1 when none (or once <see cref="Style"/> is set in code).</summary>
    public int StyleIndex => Override is { StyleSet: true } ? -1 : Range?.StyleIndex ?? -1;

    /// <summary>
    /// Sizes this column to its content when the workbook is saved. A width set through
    /// <see cref="Width"/> wins. Options (caps, culture) apply to all individually auto-fitted
    /// columns of the sheet; the last options passed are used.
    /// </summary>
    public Column AutoFit(AutoFitOptions? options = null)
    {
        _sheet.AddAutoFitColumn(_column, options);
        return this;
    }

    /// <summary>True if this column will be auto-fitted on save.</summary>
    public bool IsAutoFit => _sheet.IsAutoFitColumn(_column);

    /// <summary>
    /// The default style for the column's empty cells (resolved from <see cref="StyleIndex"/>
    /// for a loaded file), or null when the column has none. Settable; null removes it.
    /// </summary>
    public CellStyle? Style
    {
        get
        {
            if (Override is { StyleSet: true } o) return o.Style;
            return StyleIndex < 0 ? null : _sheet.StyleTable.ResolveCellFormat(StyleIndex);
        }
        set { var o = _sheet.EditColumn(_column); o.Style = value; o.StyleSet = true; }
    }
}

/// <summary>
/// One cell in a sheet. Created lazily by <see cref="Sheet.Cell(string)"/> — accessing a
/// cell that hasn't been touched materializes an empty one and stores it in the sheet.
/// </summary>
public sealed class Cell
{
    public int Row { get; }
    public int Column { get; }
    public string Address => CellAddress.ToA1(Row, Column);

    /// <summary>
    /// The cell's value. For a formula cell this is the formula's cached result
    /// (<see cref="CachedValue"/>), so code that reads loaded values sees results as before.
    /// Setting a value makes the cell a constant: it clears <see cref="Formula"/>.
    /// </summary>
    public object? Value
    {
        get => _value;
        set
        {
            if (value is RichText rt) { RichText = rt; return; }
            _value = value; _formula = null; _arrayRange = null; _rich = null; StoredDisplayText = null;
        }
    }

    /// <summary>
    /// The cell's rich text (runs with their own fonts), or null for a plain value. Loaded from
    /// shared and inline strings with runs; <see cref="Value"/> then holds the plain text (the
    /// runs joined), unchanged from earlier versions. Setting it makes the cell a constant
    /// string (Value = its text) saved with its runs; setting <see cref="Value"/> (other than to
    /// a RichText) or <see cref="Formula"/> clears it. Since 1.7.0.
    /// </summary>
    public RichText? RichText
    {
        get => _rich;
        set
        {
            _rich = value;
            _value = value?.Text; StoredDisplayText = null;
            _formula = null; _arrayRange = null;
        }
    }

    /// <summary>
    /// The cell's formula as written in Excel, without the leading '=' (e.g. "SUM(B2:B9)"), or
    /// null for a constant. Loaded from the file (a shared formula's cells each get their own,
    /// shifted text). Setting a formula clears the value and the cached result; setting null
    /// makes the cell empty.
    /// </summary>
    public string? Formula
    {
        get => _formula;
        set { _formula = value; _value = null; _arrayRange = null; _rich = null; StoredDisplayText = null; }
    }

    /// <summary>
    /// The formula's last computed result as stored in the file, or null when the file has none
    /// (tools that do not calculate often write formulas without results). Saved with the
    /// formula, so readers that do not calculate show it. Settable only on a formula cell.
    /// Always null for a constant.
    /// </summary>
    public object? CachedValue
    {
        get => _formula is null ? null : _value;
        set
        {
            if (_formula is null) throw new InvalidOperationException("CachedValue can only be set on a formula cell; set Formula first.");
            _value = value;
            StoredDisplayText = null;
        }
    }

    /// <summary>True if the cell has a formula and a cached result.</summary>
    public bool HasCachedValue => _formula is not null && _value is not null;

    /// <summary>
    /// For the top-left cell of an array (Ctrl+Shift+Enter) formula, the range it fills (e.g.
    /// "C2:C10"); otherwise null. Settable only on a formula cell. The other cells of the range
    /// hold the results as values.
    /// </summary>
    public string? ArrayFormulaRange
    {
        get => _arrayRange;
        set
        {
            if (value is not null && _formula is null) throw new InvalidOperationException("ArrayFormulaRange can only be set on a formula cell; set Formula first.");
            _arrayRange = value;
        }
    }

    /// <summary>Load path: formula, cached result and array range together.</summary>
    internal void SetLoadedFormula(string formula, object? cached, string? arrayRange)
    {
        _formula = formula; _value = cached; _arrayRange = arrayRange;
    }

    /// <summary>
    /// Per-cell style. Null means "use default". For a loaded workbook this is the effective,
    /// fully resolved style of the cell's format (font, fill, border, number format, alignment,
    /// protection; theme and tint colours as RGB). It is null for cells whose format is the
    /// workbook default (no s= or s="0"): see <see cref="CellStyleTable.DefaultCellStyle"/>.
    /// Setting it marks the cell's style as set in code (<see cref="StyleIndex"/> becomes -1).
    /// </summary>
    public CellStyle? Style
    {
        get => _style?.Value;
        set { _style = value is CellStyle st ? new CellStyleBox(st) : null; StyleIndex = -1; StoredDisplayText = null; }
    }

    /// <summary>
    /// The raw style index read from the file (the cell's s= attribute), indexing
    /// <see cref="Workbook.StyleTable"/>'s <see cref="CellStyleTable.CellFormats"/>.
    /// -1 when the file gave none, or once <see cref="Style"/> has been set in code.
    /// </summary>
    public int StyleIndex { get; private set; } = -1;

    /// <summary>
    /// Load path: record the file's style index and its resolved style together. Cells with the
    /// same index share one <see cref="CellStyleBox"/>; it is immutable and never handed out, so
    /// sharing is invisible to callers (<see cref="Style"/> returns a copy of the value).
    /// </summary>
    internal void SetLoadedStyle(int styleIndex, CellStyleBox? style)
    {
        _style = style;
        StyleIndex = styleIndex;
    }

    // The style is held by reference (8 bytes per cell) instead of inline (264 bytes per cell).
    private CellStyleBox? _style;
    private object? _value;
    private string? _formula;
    private string? _arrayRange;
    private RichText? _rich;

    internal Cell(int row, int column) { Row = row; Column = column; }

    /// <summary>The sheet that owns this cell (for display formatting).</summary>
    internal Sheet? Owner { get; init; }

    /// <summary>
    /// The cell's text as Excel displays it: <see cref="Value"/> rendered with the cell's
    /// number format (<see cref="NumberFormatter"/>), using the workbook's
    /// <see cref="Workbook.DisplayCulture"/> and date system. Empty for an empty cell; a formula
    /// cell shows its loaded cached result (empty if none). Cells without a style use General,
    /// except DateTime/TimeSpan values, which use the writer's default date/time formats
    /// (yyyy-mm-dd, yyyy-mm-dd hh:mm:ss, [h]:mm:ss). Locale-dependent built-in formats
    /// (currency/accounting ids 5-8, 41-44) render as Excel en-US does.
    /// </summary>
    public string DisplayText => GetDisplayText(null);

    /// <summary>
    /// The text the file itself shows for the cell, when its format can't carry it (2.3.0: an .ods cell's own text).
    /// <see cref="GetDisplayText"/> returns it as is; setting the value, formula, cached value or style clears it.
    /// </summary>
    internal string? StoredDisplayText { get; set; }

    /// <summary>As <see cref="DisplayText"/>, with explicit culture and date-system options.</summary>
    public string GetDisplayText(NumberFormatOptions? options)
    {
        if (StoredDisplayText is not null) return StoredDisplayText;
        var v = _value;
        if (v is null) return string.Empty;
        var wb = Owner?.Owner;
        var o = options ?? wb?.DisplayOptions ?? NumberFormatOptions.Default;
        return NumberFormatter.Format(v, DisplayFormatCode(wb, o.Culture), o);
    }

    private string? DisplayFormatCode(Workbook? wb, System.Globalization.CultureInfo culture)
    {
        if (_style?.Value is CellStyle st)
        {
            // 2.1.0 (SH-9 C2): built-in 14 and 22 follow the culture, even where the resolved style also
            // carries their ECMA code.
            if (st.NumberFormatId is int rid && wb is not null && SerialDate.IsRegionalDateId(rid)
                && !wb.StyleTable.CustomNumberFormats.ContainsKey(rid))
                return SerialDate.RegionalDateCode(rid, culture);
            if (st.NumberFormat is not null) return st.NumberFormat;
            if (st.NumberFormatId is int id && wb is not null) return SerialDate.DisplayCode(wb.StyleTable, id, culture);
            if (_value is DateTime or DateTimeOffset or DateOnly or TimeSpan) return DefaultCodeFor(_value);
            return null;
        }
        if (StyleIndex >= 0 && wb is not null && StyleIndex < wb.StyleTable.CellFormats.Count)
            return SerialDate.DisplayCode(wb.StyleTable, wb.StyleTable.CellFormats[StyleIndex].NumberFormatId, culture);
        return DefaultCodeFor(_value);
    }

    /// <summary>The writer's default formats for unstyled date/time values (XlsxWriterOptions defaults).</summary>
    private static string? DefaultCodeFor(object? v) => v switch
    {
        DateTime dt => dt.TimeOfDay == TimeSpan.Zero ? "yyyy-mm-dd" : "yyyy-mm-dd hh:mm:ss",
        DateTimeOffset dto => dto.TimeOfDay == TimeSpan.Zero ? "yyyy-mm-dd" : "yyyy-mm-dd hh:mm:ss",
        DateOnly => "yyyy-mm-dd",
        TimeSpan => "[h]:mm:ss",
        _ => null,
    };

    internal bool IsFormula => _formula is not null;
    internal bool IsEmpty => _value is null && _formula is null;
    internal string? ArrayRangeInternal => _arrayRange;
}

/// <summary>
/// An immutable holder for one resolved <see cref="CellStyle"/>, so cells can refer to a style
/// instead of each carrying a 264-byte copy. Internal; never exposed.
/// </summary>
internal sealed class CellStyleBox
{
    public readonly CellStyle Value;
    public CellStyleBox(CellStyle value) { Value = value; }
}

/// <summary>
/// A rectangular range descriptor returned by <see cref="Sheet.Range(string)"/>. Supports
/// merging the range as one operation.
/// </summary>
public readonly struct Range
{
    private readonly Sheet _sheet;
    public string Address { get; }

    internal Range(Sheet sheet, string address)
    {
        _sheet = sheet;
        Address = address;
    }

    /// <summary>Merges the range. The displayed value comes from the top-left cell.</summary>
    public Range Merge()
    {
        _sheet.MergeCells(Address);
        return this;
    }
}

/// <summary>
/// A defined name: a named range, constant or formula, at workbook level or scoped to one sheet.
/// </summary>
public sealed class DefinedName
{
    internal DefinedName(string name, string formula, string? scope, bool hidden, string? comment)
    {
        Name = name; Formula = formula; Scope = scope; Hidden = hidden; Comment = comment;
    }

    /// <summary>The name, e.g. "TaxRate".</summary>
    public string Name { get; }

    /// <summary>The reference or formula without '=', e.g. "Data!$A$1:$A$100" or "0.18".</summary>
    public string Formula { get; }

    /// <summary>The sheet the name is scoped to, or null for a workbook-level name.</summary>
    public string? Scope { get; }

    /// <summary>True if the name is hidden from Excel's Name Manager.</summary>
    public bool Hidden { get; }

    /// <summary>The name's comment, or null.</summary>
    public string? Comment { get; }
}

/// <summary>
/// The workbook's defined names — named ranges, constants and formulas, at workbook level or
/// scoped to a sheet. Example: after <c>wb.DefinedNames.Add("TaxRate", "0.18")</c>, a formula
/// <c>"Subtotal * TaxRate"</c> resolves when Excel opens the file. A loaded workbook's names are
/// filled in and saved back, except the print area and print titles, which live in
/// <see cref="Sheet.PageSetup"/>, and names that refer to other workbooks or to tables, which the
/// model cannot keep (they stay visible in <see cref="Workbook.LoadedDefinedNames"/>).
/// </summary>
public sealed class DefinedNameCollection
{
    private readonly List<DefinedName> _names = new();

    /// <summary>Workbook-level names as name → formula pairs (sheet-scoped names are in <see cref="Entries"/>).</summary>
    public IEnumerable<KeyValuePair<string, string>> All
    {
        get
        {
            foreach (var n in _names)
                if (n.Scope is null) yield return new KeyValuePair<string, string>(n.Name, n.Formula);
        }
    }

    /// <summary>Every name, workbook-level and sheet-scoped, in the order added (or loaded).</summary>
    public IReadOnlyList<DefinedName> Entries => _names;

    /// <summary>Number of names, of all scopes.</summary>
    public int Count => _names.Count;

    /// <summary>Adds or replaces a workbook-level defined name.</summary>
    public void Add(string name, string formulaOrReference) => Add(name, formulaOrReference, null);

    /// <summary>
    /// Adds or replaces a defined name. <paramref name="scopeSheetName"/> null = workbook level;
    /// otherwise the name belongs to that sheet (which must exist when the workbook is saved).
    /// _xlnm.Print_Area and _xlnm.Print_Titles cannot be added: use <see cref="Sheet.PageSetup"/>.
    /// </summary>
    public DefinedName Add(string name, string formulaOrReference, string? scopeSheetName, bool hidden = false, string? comment = null)
    {
        DefinedNameRules.Validate(name, formulaOrReference);
        Remove(name, scopeSheetName);
        var dn = new DefinedName(name, formulaOrReference, scopeSheetName, hidden, comment);
        _names.Add(dn);
        return dn;
    }

    /// <summary>Removes a workbook-level name.</summary>
    public bool Remove(string name) => Remove(name, null);

    /// <summary>Removes a name with the given scope (null = workbook level).</summary>
    public bool Remove(string name, string? scopeSheetName)
        => _names.RemoveAll(n => Matches(n, name, scopeSheetName)) > 0;

    /// <summary>Looks up a workbook-level name's formula.</summary>
    public bool TryGet(string name, out string value)
    {
        var n = Find(name, null);
        value = n?.Formula!;
        return n is not null;
    }

    /// <summary>The name with the given scope (null = workbook level), or null.</summary>
    public DefinedName? Find(string name, string? scopeSheetName = null)
    {
        foreach (var n in _names) if (Matches(n, name, scopeSheetName)) return n;
        return null;
    }

    private static bool Matches(DefinedName n, string name, string? scope)
        => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase)
        && string.Equals(n.Scope, scope, StringComparison.OrdinalIgnoreCase);

    /// <summary>Load path: adds without the print-name check (callers filter those).</summary>
    internal void AddLoaded(string name, string formula, string? scope, bool hidden, string? comment)
    {
        Remove(name, scope);
        _names.Add(new DefinedName(name, formula, scope, hidden, comment));
    }
}

/// <summary>Validation shared by the model's and the streaming writer's defined names.</summary>
internal static class DefinedNameRules
{
    public static void Validate(string name, string formula)
    {
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("Name required.", nameof(name));
        if (string.IsNullOrEmpty(formula)) throw new ArgumentException("Reference required.", nameof(formula));
        if (PrintNames.IsPrintName(name))
            throw new ArgumentException($"'{name}' is written from the sheet's PageSetup (SetPrintArea, PrintTitleRows/PrintTitleColumns); set it there.", nameof(name));
        // Excel name rules (simplified): must start with letter or underscore; no spaces; reserved names disallowed.
        if (!IsValidName(name))
            throw new ArgumentException($"'{name}' is not a valid defined name. Names must start with a letter or '_' and contain no spaces or special characters.", nameof(name));
    }

    private static bool IsValidName(string n)
    {
        if (n.Length == 0) return false;
        if (n[0] != '_' && n[0] != '\\' && !char.IsLetter(n[0])) return false;
        foreach (var c in n)
            if (c != '_' && c != '.' && c != '\\' && !char.IsLetterOrDigit(c)) return false;
        return true;
    }
}

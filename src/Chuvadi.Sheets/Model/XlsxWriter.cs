using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Chuvadi.Sheets.Internal;
using Chuvadi.Internal;

namespace Chuvadi.Sheets.Model;

/// <summary>
/// Streaming xlsx writer. Construct with <see cref="Create(string, XlsxWriterOptions?)"/>,
/// add one or more sheets via <see cref="AddSheet"/>, write rows through each sheet, then
/// call <see cref="Save"/> (or <see cref="SaveAsync"/>) to assemble the package.
///
/// Cell content streams to per-sheet temp files during writing — memory stays flat regardless
/// of row count. At save time, the temp files are streamed into the final zip package with
/// shared-string placeholders replaced by their final indices in a single byte-level pass.
///
/// Dispose always cleans up temp files. Calling Save is REQUIRED to produce a valid output
/// file; Dispose alone will not finalize the package. A writer disposed without Save writes nothing: a path
/// target is left untouched, and a stream target gets no bytes at all. This is deliberate, so a workbook whose
/// writing failed half-way is never saved as if it were complete. Check <see cref="IsSaved"/> (since 2.2.1)
/// when you need to know.
/// </summary>
public sealed class XlsxWriter : IDisposable, IAsyncDisposable
{
    // ---- OOXML constants -----------------------------------------------------------

    private const string SsNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string RelOfficeDocument =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string RelWorksheet =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet";
    private const string RelStyles =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles";
    private const string RelSharedStrings =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings";
    private const string RelHyperlink =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string RelTable =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/table";
    private const string RelComments =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/comments";
    private const string RelVmlDrawing =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/vmlDrawing";
    private const string RelTheme =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme";
    private const string RelCoreProps =
        "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string RelExtendedProps =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties";

    private const string CtWorkbook =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private const string CtWorksheet =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";
    private const string CtStyles =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";
    private const string CtSharedStrings =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml";
    private const string CtTable =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml";
    private const string CtComments =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.comments+xml";
    private const string CtVmlDrawing =
        "application/vnd.openxmlformats-officedocument.vmlDrawing";
    private const string CtTheme =
        "application/vnd.openxmlformats-officedocument.theme+xml";
    private const string CtCoreProps =
        "application/vnd.openxmlformats-package.core-properties+xml";
    private const string CtExtendedProps =
        "application/vnd.openxmlformats-officedocument.extended-properties+xml";

    // ---- State ---------------------------------------------------------------------

    private readonly Stream _outputStream;
    private readonly bool _ownsOutputStream;
    private readonly XlsxWriterOptions _options;
    private readonly WorkbookWriteState _state;
    private readonly List<SheetWriter> _sheets = new();
    private readonly string _tempDir;
    private readonly bool _inMemory;

    /// <summary>
    /// A working copy: a temporary file (TempStorage.File, encrypted when the workbook is), or, with
    /// TempStorage.Memory (2.1.0), a MemoryStream, which is not encrypted and leaves no file anywhere.
    /// </summary>
    private Stream CreateSpool(string fileNamePrefix, bool encrypted)
        => _inMemory ? new MemoryStream() : TempFiles.CreateSpool(_tempDir, fileNamePrefix, encrypted);
    private bool _saved;
    private bool _disposed;

    // ---- Construction --------------------------------------------------------------

    // Encryption mode: the package is assembled into _outputStream (an EncryptedSpool, so the
    // plaintext never reaches the disk) and then encrypted into _finalOutputStream during Save.
    // Null when no encryption is requested.
    private readonly Stream? _finalOutputStream;
    private readonly bool _ownsFinalOutputStream;

    // Path saves (Sheets 2.0.1): the output goes to a temporary file beside the target, which
    // replaces the target only when Save succeeds. Null for stream saves.
    private readonly string? _targetPath;
    private readonly string? _targetTempPath;
    private bool _committed;

    private XlsxWriter(Stream outputStream, bool ownsStream, XlsxWriterOptions options,
        string? targetPath = null, string? targetTempPath = null, bool checkPassword = true)
    {
        _options = options;
        _state = new WorkbookWriteState(new SharedStringTable(), new StyleRegistry(), options);
        _inMemory = options.TempStorage == TempStorage.Memory;
        _tempDir = _inMemory ? "" : options.TempDirectory ?? Path.GetTempPath();
        _targetPath = targetPath;
        _targetTempPath = targetTempPath;

        if (options.Encryption is not null)
        {
            if (checkPassword && string.IsNullOrEmpty(options.Encryption.Password))
                throw new ArgumentException("Encryption password cannot be null or empty.", nameof(options));

            // Assemble the plaintext package into an encrypted, owner-only spool that is deleted
            // on close; encrypt it into the real output at Save time.
            _finalOutputStream = outputStream;
            _ownsFinalOutputStream = ownsStream;
            _outputStream = CreateSpool("chuvadi_sheets_pkg_", encrypted: true);
            _ownsOutputStream = true;
        }
        else
        {
            _outputStream = outputStream;
            _ownsOutputStream = ownsStream;
        }
    }

    /// <summary>
    /// Creates a writer that saves to the given file path. The file is created or overwritten when
    /// <see cref="Save"/> succeeds: until then the output goes to a temporary file beside it
    /// (".&lt;name&gt;.&lt;8 hex&gt;.tmp"), so a failed save, or a writer disposed without Save,
    /// leaves an existing file untouched. (Before 2.0.1 the file was truncated here, at Create.)
    /// </summary>
    public static XlsxWriter Create(string path, XlsxWriterOptions? options = null)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        options ??= new XlsxWriterOptions();
        if (options.Encryption is not null && string.IsNullOrEmpty(options.Encryption.Password))
            throw new ArgumentException("Encryption password cannot be null or empty.", nameof(options));
        return CreateForPath(path, options, checkPassword: true);
    }

    /// <summary>
    /// A path writer. <paramref name="checkPassword"/> false keeps Workbook.SaveTo(path,
    /// EncryptionOptions) exactly as before 2.0.1, which never checked the password itself.
    /// </summary>
    internal static XlsxWriter CreateForPath(string path, XlsxWriterOptions options, bool checkPassword)
    {
        var target = TempFiles.ResolveTarget(Path.GetFullPath(path));
        TempFiles.ProbeWritable(target);
        var temp = TempFiles.BesideTarget(target);
        var stream = new FileStream(
            temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            bufferSize: 64 * 1024,
            options: FileOptions.Asynchronous);
        try
        {
            return new XlsxWriter(stream, ownsStream: true, options, target, temp, checkPassword);
        }
        catch
        {
            stream.Dispose();
            TempFiles.TryDelete(temp);
            throw;
        }
    }

    /// <summary>
    /// Creates a writer that streams to the given stream. The stream is NOT closed by the writer:
    /// Save writes the file from the stream's current position, flushes it and leaves it open
    /// (since 2.0.1; earlier versions closed it after an unencrypted save). The stream need not be
    /// seekable.
    /// </summary>
    public static XlsxWriter Create(Stream output, XlsxWriterOptions? options = null)
    {
        if (output is null) throw new ArgumentNullException(nameof(output));
        return new XlsxWriter(output, ownsStream: false, options ?? new XlsxWriterOptions());
    }

    /// <summary>
    /// A stream writer. <paramref name="checkPassword"/> false matches Workbook.SaveTo(path, EncryptionOptions),
    /// which leaves the password check to the encryption itself (Workbook.SaveTo(Stream, EncryptionOptions), 2.1.0).
    /// </summary>
    internal static XlsxWriter CreateForStream(Stream output, XlsxWriterOptions options, bool checkPassword)
        => new(output, ownsStream: false, options, checkPassword: checkPassword);

    // ---- Sheet management ----------------------------------------------------------

    /// <summary>
    /// Adds a new sheet and returns a writer for it. The sheet's content streams to a temp file
    /// until <see cref="Save"/> is called. Sheets must be disposed (use <c>using</c>) before Save.
    /// </summary>
    public SheetWriter AddSheet(string name)
    {
        EnsureNotDisposed();
        EnsureNotSaved();
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("Sheet name required.", nameof(name));
        ValidateSheetName(name);

        foreach (var existing in _sheets)
            if (string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"A sheet named '{name}' already exists.");

        var sheetIndex = _sheets.Count + 1;
        // The row spool: owner-only and deleted on close; encrypted when the workbook is (D-187).
        var spool = CreateSpool("chuvadi_sheets_", encrypted: _options.Encryption is not null);

        SheetWriter sheet;
        try { sheet = new SheetWriter(_state, name, sheetIndex, spool); }
        catch { spool.Dispose(); throw; }
        _sheets.Add(sheet);
        return sheet;
    }

    /// <summary>Number of sheets added so far.</summary>
    public int SheetCount => _sheets.Count;

    /// <summary>
    /// 0-based index of the sheet Excel opens on (&lt;workbookView activeTab&gt;). Default 0. The
    /// active sheet must be visible; save throws otherwise, or when every sheet is hidden.
    /// </summary>
    public int ActiveSheetIndex { get; set; }

    private Dictionary<string, string>? _definedNames;
    private readonly List<(string Name, string Formula, string? Scope, bool Hidden, string? Comment)> _scopedNames = new();

    /// <summary>
    /// 2.3.0 (D-437): the password to modify and "read-only recommended" setting written as &lt;fileSharing&gt; (Excel's
    /// File &gt; Save As &gt; Tools &gt; General Options). Make one with <see cref="Model.WriteProtection.Create"/>; a
    /// loaded workbook's is written back exactly as the file had it. Null (the default) writes none. Set before
    /// <see cref="Save"/>. Not encryption: use <see cref="XlsxWriterOptions.Encryption"/> to keep the content private.
    /// </summary>
    public WriteProtection? WriteProtection
    {
        get => _writeProtection;
        set
        {
            EnsureNotDisposed();
            EnsureNotSaved();
            _writeProtection = value;
        }
    }
    private WriteProtection? _writeProtection;

    private string? _workbookProtectionHashB64;
    private string? _workbookProtectionSaltB64;
    private int _workbookProtectionSpinCount;
    private bool _lockStructure;
    private bool _lockWindows;

    /// <summary>
    /// Registers workbook structure protection. Hashes the password and emits
    /// &lt;workbookProtection&gt; in workbook.xml. Locks sheet add/remove/rename if
    /// <paramref name="lockStructure"/> is true.
    /// </summary>
    public void ProtectWorkbook(string password, bool lockStructure, bool lockWindows)
    {
        EnsureNotDisposed();
        EnsureNotSaved();
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("Password required.", nameof(password));

        var salt = Chuvadi.Internal.Crypto.PasswordHasher.GenerateSalt();
        _workbookProtectionHashB64 = Chuvadi.Internal.Crypto.PasswordHasher.ComputeHashBase64(
            password, salt, Chuvadi.Internal.Crypto.PasswordHasher.DefaultSpinCount);
        _workbookProtectionSaltB64 = Convert.ToBase64String(salt);
        _workbookProtectionSpinCount = Chuvadi.Internal.Crypto.PasswordHasher.DefaultSpinCount;
        _lockStructure = lockStructure;
        _lockWindows = lockWindows;
    }

    /// <summary>
    /// Registers workbook-level defined names that will be emitted into <c>workbook.xml</c>.
    /// Names are workbook-scoped. Call before <see cref="Save"/>.
    /// </summary>
    public void SetDefinedNames(IEnumerable<KeyValuePair<string, string>> names)
    {
        EnsureNotDisposed();
        EnsureNotSaved();
        if (names is null) throw new ArgumentNullException(nameof(names));
        _definedNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in names)
            _definedNames[kv.Key] = kv.Value;
    }

    /// <summary>
    /// Adds a defined name to workbook.xml. <paramref name="scopeSheetName"/> null makes it a
    /// workbook-level name; a sheet name scopes it to that sheet (the sheet must have been
    /// added by save time). <paramref name="formula"/> is the reference or formula without '='
    /// (e.g. "Data!$A$1:$A$100", "0.18", "Rates!$B$2*12"). Print areas and print titles are
    /// written from each sheet's <see cref="SheetWriter.PageSetup"/>; adding _xlnm.Print_Area or
    /// _xlnm.Print_Titles here throws. A name added twice with the same scope replaces the first.
    /// </summary>
    public XlsxWriter AddDefinedName(string name, string formula, string? scopeSheetName = null, bool hidden = false, string? comment = null)
    {
        EnsureNotDisposed();
        EnsureNotSaved();
        DefinedNameRules.Validate(name, formula);
        _scopedNames.RemoveAll(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase)
                                    && string.Equals(n.Scope, scopeSheetName, StringComparison.OrdinalIgnoreCase));
        if (scopeSheetName is null) _definedNames?.Remove(name);
        _scopedNames.Add((name, formula, scopeSheetName, hidden, comment));
        return this;
    }

    // ---- Save (sync) ---------------------------------------------------------------

    /// <summary>
    /// 2.2.1 (S-01): true once <see cref="Save"/> or <see cref="SaveAsync"/> has completed and the workbook was written.
    /// A writer disposed while this is false wrote nothing (no bytes to a stream, the target path untouched).
    /// </summary>
    public bool IsSaved => _saved;

    /// <summary>
    /// Finalizes all sheets, assembles the xlsx package, and writes everything to the output
    /// stream. After Save returns, the writer is closed for further mutation.
    /// </summary>
    public void Save()
    {
        BeginSave();
        AssemblePackage(useAsyncCopy: false, cancellation: CancellationToken.None)
            .GetAwaiter().GetResult();
        FinishSave();
        _saved = true;
    }

    /// <summary>Async equivalent of <see cref="Save"/>.</summary>
    public Task SaveAsync(CancellationToken cancellationToken = default)
    {
        BeginSave();
        return SaveAsyncImpl(cancellationToken);
    }

    private async Task SaveAsyncImpl(CancellationToken ct)
    {
        await AssemblePackage(useAsyncCopy: true, cancellation: ct).ConfigureAwait(false);
        FinishSave(ct);
        _saved = true;
    }

    /// <summary>
    /// After assembly: in encryption mode, encrypt the package from its spool into the real output
    /// (written from that stream's current position) and delete the spool. Then flush the output;
    /// close it when the writer owns it; and for a path save, replace the target with the finished
    /// temporary file. A caller's stream is left open.
    /// </summary>
    private void FinishSave(CancellationToken cancellation = default)
    {
        if (_options.Encryption is { } enc)
        {
            _outputStream.Flush();
            _outputStream.Position = 0;
            Chuvadi.Internal.Crypto.EncryptedPackageWriter.WriteEncrypted(
                _finalOutputStream!, _outputStream, _outputStream.Length, enc.Password, enc.SpinCount, cancellation);
            _finalOutputStream!.Flush();
            _outputStream.Dispose();                                // the spool is deleted on close
            if (_ownsFinalOutputStream) _finalOutputStream.Dispose();
        }
        else
        {
            _outputStream.Flush();
            if (_ownsOutputStream) _outputStream.Dispose();
        }

        if (_targetPath is not null)
        {
            TempFiles.Commit(_targetTempPath!, _targetPath);
            _committed = true;
        }
    }

    private void BeginSave()
    {
        EnsureNotDisposed();
        EnsureNotSaved();
        if (_sheets.Count == 0)
            throw new InvalidOperationException("Cannot save a workbook with zero sheets.");
        if (ActiveSheetIndex < 0 || ActiveSheetIndex >= _sheets.Count)
            throw new InvalidOperationException($"ActiveSheetIndex {ActiveSheetIndex} is outside the {_sheets.Count} sheet(s).");
        if (_sheets.TrueForAll(sh => sh.Visibility != SheetVisibility.Visible))
            throw new InvalidOperationException("At least one sheet must be visible.");
        if (_sheets[ActiveSheetIndex].Visibility != SheetVisibility.Visible)
            throw new InvalidOperationException($"The active sheet '{_sheets[ActiveSheetIndex].Name}' is hidden; make it visible or choose another ActiveSheetIndex.");
        foreach (var sheet in _sheets) sheet.FinalizeSheet();
    }

    // ---- Save (assembly) -----------------------------------------------------------

    /// <summary>
    /// The actual package-assembly work. Used by both sync and async Save paths. Async-ness is
    /// confined to the placeholder-replacement copy from temp files into the zip — that's where
    /// I/O dominates.
    /// </summary>
    private async Task AssemblePackage(bool useAsyncCopy, CancellationToken cancellation)
    {
        // The package writer closes the stream it is given; the writer decides when ours close.
        using var pkg = OoxmlPackage.Create(new LeaveOpenStream(_outputStream));

        WriteWorkbookPart(pkg);

        // Per-sheet IDs we'll need for tables / comments.
        int nextTableGlobalId = 1;
        int commentPartCounter = 1;

        // Write each sheet + its sheet-level parts (tables, comments, VML).
        foreach (var sheet in _sheets)
        {
            // Sheet XML body (with placeholder replacement).
            using (var dest = pkg.CreatePart(sheet.PartUri, CtWorksheet))
            {
                var src = sheet.Spool;
                src.Position = 0;
                // The prologue (sheetPr, sheetViews, sheetFormatPr, cols), built at finalization,
                // goes right after the <worksheet> start tag; it has no string placeholders.
                // Then the normal copy continues.
                if (sheet.PrologueXml is { Length: > 0 } prologue && sheet.PrologueInsertOffset >= 0)
                {
                    CopyExactly(src, dest, sheet.PrologueInsertOffset);
                    if (useAsyncCopy) await dest.WriteAsync(prologue, cancellation).ConfigureAwait(false);
                    else dest.Write(prologue, 0, prologue.Length);
                }

                if (_options.UseInlineStrings)
                {
                    if (useAsyncCopy)
                        await src.CopyToAsync(dest, cancellation).ConfigureAwait(false);
                    else
                        src.CopyTo(dest);
                }
                else
                {
                    if (useAsyncCopy)
                        await CopyWithPlaceholderReplacementAsync(src, dest, cancellation).ConfigureAwait(false);
                    else
                        CopyWithPlaceholderReplacement(src, dest);
                }
            }
            sheet.ReleaseSpool();   // copied: the spool file is deleted now

            // Sheet-level relationships are collected here as we go.
            int sheetRelCounter = 0;

            // Hyperlinks (external).
            int hlIdx = 1;
            foreach (var hl in sheet.Hyperlinks)
            {
                if (hl.Url is null) continue;   // a link within the workbook: no relationship
                pkg.AddExternalRelationship(sheet.PartUri, hl.Url, RelHyperlink, $"rIdHL{hlIdx}");
                hlIdx++;
                sheetRelCounter++;
            }

            // Tables.
            int tblIdx = 1;
            foreach (var table in sheet.Tables)
            {
                var tableUri = $"/xl/tables/table{nextTableGlobalId}.xml";
                using (var tableStream = pkg.CreatePart(tableUri, CtTable))
                    FeaturePartWriters.WriteTable(tableStream, nextTableGlobalId, table);
                pkg.AddRelationship(sheet.PartUri, tableUri, RelTable, $"rIdTbl{tblIdx}");
                nextTableGlobalId++;
                tblIdx++;
                sheetRelCounter++;
            }

            // Comments.
            if (sheet.Comments.Count > 0)
            {
                var commentsUri = $"/xl/comments{commentPartCounter}.xml";
                using (var cs = pkg.CreatePart(commentsUri, CtComments))
                    FeaturePartWriters.WriteComments(cs, sheet.Comments);
                pkg.AddRelationship(sheet.PartUri, commentsUri, RelComments, "rIdComments");

                // VML drawing for the comment shapes.
                var vmlUri = $"/xl/drawings/vmlDrawing{commentPartCounter}.vml";
                using (var vs = pkg.CreatePart(vmlUri, CtVmlDrawing))
                    FeaturePartWriters.WriteVmlDrawing(vs, sheet.Comments);
                pkg.AddRelationship(sheet.PartUri, vmlUri, RelVmlDrawing, "rIdVml");

                commentPartCounter++;
            }
        }

        // Workbook-shared parts.
        using (var s = pkg.CreatePart("/xl/styles.xml", CtStyles))
            _state.Styles.WriteTo(s);

        if (!_options.UseInlineStrings && _state.SharedStrings.Count > 0)
        {
            using var s = pkg.CreatePart("/xl/sharedStrings.xml", CtSharedStrings);
            _state.SharedStrings.WriteTo(s);
        }

        // Theme (xl/theme/theme1.xml). Excel expects this part to exist in any production xlsx,
        // and validates its presence strictly when content arrives via encryption.
        using (var s = pkg.CreatePart("/xl/theme/theme1.xml", CtTheme))
            WriteMinimalThemeXml(s);

        // docProps/core.xml — Dublin Core metadata. Excel's strict post-decryption validation
        // requires this; without it, Excel reports "file is corrupt" even when the xlsx is otherwise valid.
        using (var s = pkg.CreatePart("/docProps/core.xml", CtCoreProps))
            WriteCorePropsXml(s);

        // docProps/app.xml — application metadata.
        using (var s = pkg.CreatePart("/docProps/app.xml", CtExtendedProps))
            WriteAppPropsXml(s, _sheets.Count, _sheets.Select(sh => sh.Name).ToList());

        // Workbook-level relationships.
        pkg.AddRelationship("/", "/xl/workbook.xml", RelOfficeDocument, "rId1");
        pkg.AddRelationship("/", "/docProps/core.xml", RelCoreProps, "rId2");
        pkg.AddRelationship("/", "/docProps/app.xml", RelExtendedProps, "rId3");

        int relId = 1;
        foreach (var sheet in _sheets)
            pkg.AddRelationship("/xl/workbook.xml", sheet.PartUri, RelWorksheet, $"rId{relId++}");

        pkg.AddRelationship("/xl/workbook.xml", "/xl/styles.xml", RelStyles, $"rId{relId++}");

        if (!_options.UseInlineStrings && _state.SharedStrings.Count > 0)
            pkg.AddRelationship("/xl/workbook.xml", "/xl/sharedStrings.xml", RelSharedStrings, $"rId{relId++}");

        // Theme relationship from the workbook.
        pkg.AddRelationship("/xl/workbook.xml", "/xl/theme/theme1.xml", RelTheme, $"rId{relId++}");

        pkg.Close();
    }

    // ---- Workbook part -------------------------------------------------------------

    private void WriteWorkbookPart(OoxmlPackage pkg)
    {
        using var s = pkg.CreatePart("/xl/workbook.xml", CtWorkbook);
        using var w = XmlWriter.Create(s, MakeSettings());

        w.WriteStartDocument(standalone: true);
        w.WriteStartElement("workbook", SsNs);
        w.WriteAttributeString("xmlns", "r", null, RelNs);

        // fileSharing (2.3.0, D-437): first child after fileVersion (CT_Workbook order), attributes in schema order,
        // each as loaded.
        if (_writeProtection is { } wp)
        {
            w.WriteStartElement("fileSharing", SsNs);
            var ro = wp.RawReadOnlyRecommended ?? (wp.ReadOnlyRecommended ? "1" : null);
            if (ro is not null) w.WriteAttributeString("readOnlyRecommended", ro);
            if (wp.UserName is not null) w.WriteAttributeString("userName", wp.UserName);
            if (wp.ReservationPassword is not null) w.WriteAttributeString("reservationPassword", wp.ReservationPassword);
            if (wp.AlgorithmName is not null) w.WriteAttributeString("algorithmName", wp.AlgorithmName);
            if (wp.HashValue is not null) w.WriteAttributeString("hashValue", wp.HashValue);
            if (wp.SaltValue is not null) w.WriteAttributeString("saltValue", wp.SaltValue);
            var spin = wp.RawSpinCount ?? wp.SpinCount?.ToString(CultureInfo.InvariantCulture);
            if (spin is not null) w.WriteAttributeString("spinCount", spin);
            w.WriteEndElement();
        }

        // workbookProtection (must come before <sheets>).
        if (_workbookProtectionHashB64 is not null)
        {
            w.WriteStartElement("workbookProtection", SsNs);
            w.WriteAttributeString("workbookAlgorithmName", "SHA-512");
            w.WriteAttributeString("workbookHashValue", _workbookProtectionHashB64);
            w.WriteAttributeString("workbookSaltValue", _workbookProtectionSaltB64);
            w.WriteAttributeString("workbookSpinCount",
                _workbookProtectionSpinCount.ToString(CultureInfo.InvariantCulture));
            if (_lockStructure) w.WriteAttributeString("lockStructure", "1");
            if (_lockWindows) w.WriteAttributeString("lockWindows", "1");
            w.WriteEndElement();
        }

        // bookViews: only when the active tab is not the first sheet.
        if (ActiveSheetIndex > 0)
        {
            w.WriteStartElement("bookViews", SsNs);
            w.WriteStartElement("workbookView", SsNs);
            w.WriteAttributeString("activeTab", ActiveSheetIndex.ToString(CultureInfo.InvariantCulture));
            w.WriteEndElement();
            w.WriteEndElement();
        }

        w.WriteStartElement("sheets", SsNs);
        for (int i = 0; i < _sheets.Count; i++)
        {
            var sheet = _sheets[i];
            w.WriteStartElement("sheet", SsNs);
            w.WriteAttributeString("name", sheet.Name);
            w.WriteAttributeString("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture));
            if (sheet.StateAttribute is string state) w.WriteAttributeString("state", state);
            w.WriteAttributeString("id", RelNs, $"rId{i + 1}");
            w.WriteEndElement();
        }
        w.WriteEndElement();

        // <definedNames> — names set through SetDefinedNames (workbook scope), names added with
        // AddDefinedName, then each sheet's print area and print titles (sheet scope).
        var names = new List<(string Name, string Formula, int? Local, bool Hidden, string? Comment)>();
        if (_definedNames is not null)
            foreach (var kv in _definedNames)
                names.Add((kv.Key, kv.Value, null, false, null));
        foreach (var n in _scopedNames)
        {
            int? local = null;
            if (n.Scope is not null)
            {
                int idx = _sheets.FindIndex(sh => string.Equals(sh.Name, n.Scope, StringComparison.OrdinalIgnoreCase));
                if (idx < 0) throw new InvalidOperationException($"Defined name '{n.Name}' is scoped to sheet '{n.Scope}', which was not added.");
                local = idx;
            }
            names.Add((n.Name, n.Formula, local, n.Hidden, n.Comment));
        }
        for (int i = 0; i < _sheets.Count; i++)
        {
            var page = _sheets[i].PageSetup;
            var area = page.PrintAreas.Count > 0 ? PrintNames.AreaFormula(_sheets[i].Name, page.PrintAreas) : page.PrintAreaFormula;
            if (area is not null) names.Add(("_xlnm.Print_Area", area, i, false, null));
            var titles = PrintNames.TitlesFormula(_sheets[i].Name, page.PrintTitleRows, page.PrintTitleColumns) ?? page.PrintTitlesFormula;
            if (titles is not null) names.Add(("_xlnm.Print_Titles", titles, i, false, null));
        }
        if (names.Count > 0)
        {
            w.WriteStartElement("definedNames", SsNs);
            foreach (var n in names)
            {
                w.WriteStartElement("definedName", SsNs);
                w.WriteAttributeString("name", n.Name);
                if (n.Comment is not null) w.WriteAttributeString("comment", n.Comment);
                if (n.Local is int l) w.WriteAttributeString("localSheetId", l.ToString(CultureInfo.InvariantCulture));
                if (n.Hidden) w.WriteAttributeString("hidden", "1");
                w.WriteString(n.Formula);
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }

        if (_options.FullCalculationOnLoad)
        {
            w.WriteStartElement("calcPr", SsNs);
            w.WriteAttributeString("fullCalcOnLoad", "1");
            w.WriteEndElement();
        }

        w.WriteEndElement(); // </workbook>
        w.WriteEndDocument();
    }

    // ---- Required-by-Excel package parts (theme, docProps) ------------------------

    /// <summary>
    /// Writes a minimal but spec-valid Office theme. Excel demands this part exists in the
    /// package; when content arrives via decryption, Excel's stricter validator will reject
    /// the file as corrupt if theme1.xml is missing. The actual theme contents don't matter
    /// much for our purposes — any valid theme XML will satisfy Excel.
    /// </summary>
    /// <summary>The XML declaration of the parts written from fixed text (theme, core properties).</summary>
    private const string XmlDeclaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";

    private static void WriteMinimalThemeXml(Stream output)
    {
        // The smallest workable Office theme. Contains the minimum required scheme elements
        // (clrScheme, fontScheme, fmtScheme) with default Office values. Generated to satisfy
        // Excel's structural validator; users producing styled output should rely on cell-level
        // formatting since theme references aren't part of our public API.
        // 2.3.0 (D-459): the line break after the declaration is an explicit "\n". A verbatim literal spanning lines
        // takes the source file's own line ending, so a CRLF checkout (GitHub's Windows runner) wrote a CR byte into
        // the part; now the bytes are the same whatever the checkout (R1).
        const string xml = XmlDeclaration + "\n" +
@"<a:theme xmlns:a=""http://schemas.openxmlformats.org/drawingml/2006/main"" name=""Office Theme""><a:themeElements><a:clrScheme name=""Office""><a:dk1><a:sysClr val=""windowText"" lastClr=""000000""/></a:dk1><a:lt1><a:sysClr val=""window"" lastClr=""FFFFFF""/></a:lt1><a:dk2><a:srgbClr val=""44546A""/></a:dk2><a:lt2><a:srgbClr val=""E7E6E6""/></a:lt2><a:accent1><a:srgbClr val=""4472C4""/></a:accent1><a:accent2><a:srgbClr val=""ED7D31""/></a:accent2><a:accent3><a:srgbClr val=""A5A5A5""/></a:accent3><a:accent4><a:srgbClr val=""FFC000""/></a:accent4><a:accent5><a:srgbClr val=""5B9BD5""/></a:accent5><a:accent6><a:srgbClr val=""70AD47""/></a:accent6><a:hlink><a:srgbClr val=""0563C1""/></a:hlink><a:folHlink><a:srgbClr val=""954F72""/></a:folHlink></a:clrScheme><a:fontScheme name=""Office""><a:majorFont><a:latin typeface=""Calibri Light""/><a:ea typeface=""""/><a:cs typeface=""""/></a:majorFont><a:minorFont><a:latin typeface=""Calibri""/><a:ea typeface=""""/><a:cs typeface=""""/></a:minorFont></a:fontScheme><a:fmtScheme name=""Office""><a:fillStyleLst><a:solidFill><a:schemeClr val=""phClr""/></a:solidFill><a:gradFill rotWithShape=""1""><a:gsLst><a:gs pos=""0""><a:schemeClr val=""phClr""><a:lumMod val=""110000""/><a:satMod val=""105000""/><a:tint val=""67000""/></a:schemeClr></a:gs><a:gs pos=""50000""><a:schemeClr val=""phClr""><a:lumMod val=""105000""/><a:satMod val=""103000""/><a:tint val=""73000""/></a:schemeClr></a:gs><a:gs pos=""100000""><a:schemeClr val=""phClr""><a:lumMod val=""105000""/><a:satMod val=""109000""/><a:tint val=""81000""/></a:schemeClr></a:gs></a:gsLst><a:lin ang=""5400000"" scaled=""0""/></a:gradFill><a:gradFill rotWithShape=""1""><a:gsLst><a:gs pos=""0""><a:schemeClr val=""phClr""><a:satMod val=""103000""/><a:lumMod val=""102000""/><a:tint val=""94000""/></a:schemeClr></a:gs><a:gs pos=""50000""><a:schemeClr val=""phClr""><a:satMod val=""110000""/><a:lumMod val=""100000""/><a:shade val=""100000""/></a:schemeClr></a:gs><a:gs pos=""100000""><a:schemeClr val=""phClr""><a:lumMod val=""99000""/><a:satMod val=""120000""/><a:shade val=""78000""/></a:schemeClr></a:gs></a:gsLst><a:lin ang=""5400000"" scaled=""0""/></a:gradFill></a:fillStyleLst><a:lnStyleLst><a:ln w=""6350"" cap=""flat"" cmpd=""sng"" algn=""ctr""><a:solidFill><a:schemeClr val=""phClr""/></a:solidFill><a:prstDash val=""solid""/><a:miter lim=""800000""/></a:ln><a:ln w=""12700"" cap=""flat"" cmpd=""sng"" algn=""ctr""><a:solidFill><a:schemeClr val=""phClr""/></a:solidFill><a:prstDash val=""solid""/><a:miter lim=""800000""/></a:ln><a:ln w=""19050"" cap=""flat"" cmpd=""sng"" algn=""ctr""><a:solidFill><a:schemeClr val=""phClr""/></a:solidFill><a:prstDash val=""solid""/><a:miter lim=""800000""/></a:ln></a:lnStyleLst><a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst><a:outerShdw blurRad=""57150"" dist=""19050"" dir=""5400000"" algn=""ctr"" rotWithShape=""0""><a:srgbClr val=""000000""><a:alpha val=""63000""/></a:srgbClr></a:outerShdw></a:effectLst></a:effectStyle></a:effectStyleLst><a:bgFillStyleLst><a:solidFill><a:schemeClr val=""phClr""/></a:solidFill><a:solidFill><a:schemeClr val=""phClr""><a:tint val=""95000""/><a:satMod val=""170000""/></a:schemeClr></a:solidFill><a:gradFill rotWithShape=""1""><a:gsLst><a:gs pos=""0""><a:schemeClr val=""phClr""><a:tint val=""93000""/><a:satMod val=""150000""/><a:shade val=""98000""/><a:lumMod val=""102000""/></a:schemeClr></a:gs><a:gs pos=""50000""><a:schemeClr val=""phClr""><a:tint val=""98000""/><a:satMod val=""130000""/><a:shade val=""90000""/><a:lumMod val=""103000""/></a:schemeClr></a:gs><a:gs pos=""100000""><a:schemeClr val=""phClr""><a:shade val=""63000""/><a:satMod val=""120000""/></a:schemeClr></a:gs></a:gsLst><a:lin ang=""5400000"" scaled=""0""/></a:gradFill></a:bgFillStyleLst></a:fmtScheme></a:themeElements><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>";
        var bytes = System.Text.Encoding.UTF8.GetBytes(xml);
        output.Write(bytes, 0, bytes.Length);
    }

    /// <summary>
    /// Writes the Dublin Core metadata part (core.xml). Excel reads creator, lastModifiedBy,
    /// created, and modified for the file properties dialog. We use sensible defaults.
    /// </summary>
    private static void WriteCorePropsXml(Stream output)
    {
        var nowIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        // 2.3.0 (D-459): an explicit "\n" after the declaration, as in the theme (see WriteMinimalThemeXml).
        var xml = XmlDeclaration + "\n" +
$@"<cp:coreProperties xmlns:cp=""http://schemas.openxmlformats.org/package/2006/metadata/core-properties"" xmlns:dc=""http://purl.org/dc/elements/1.1/"" xmlns:dcterms=""http://purl.org/dc/terms/"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance""><dc:creator>Chuvadi.Sheets</dc:creator><cp:lastModifiedBy>Chuvadi.Sheets</cp:lastModifiedBy><dcterms:created xsi:type=""dcterms:W3CDTF"">{nowIso}</dcterms:created><dcterms:modified xsi:type=""dcterms:W3CDTF"">{nowIso}</dcterms:modified></cp:coreProperties>";
        var bytes = System.Text.Encoding.UTF8.GetBytes(xml);
        output.Write(bytes, 0, bytes.Length);
    }

    /// <summary>
    /// Writes the extended (application) properties part (app.xml). Contains the application
    /// name, document type, and the list of sheet names. Excel uses this for its "Properties"
    /// dialog and demands the part exist when reading decrypted content.
    /// </summary>
    private static void WriteAppPropsXml(Stream output, int sheetCount, System.Collections.Generic.List<string> sheetNames)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>");
        sb.Append(@"<Properties xmlns=""http://schemas.openxmlformats.org/officeDocument/2006/extended-properties"" xmlns:vt=""http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes"">");
        sb.Append("<Application>Chuvadi.Sheets</Application>");
        sb.Append("<DocSecurity>0</DocSecurity>");
        sb.Append("<ScaleCrop>false</ScaleCrop>");
        sb.Append("<HeadingPairs><vt:vector size=\"2\" baseType=\"variant\">");
        sb.Append("<vt:variant><vt:lpstr>Worksheets</vt:lpstr></vt:variant>");
        sb.Append($"<vt:variant><vt:i4>{sheetCount}</vt:i4></vt:variant>");
        sb.Append("</vt:vector></HeadingPairs>");
        sb.Append($"<TitlesOfParts><vt:vector size=\"{sheetCount}\" baseType=\"lpstr\">");
        foreach (var name in sheetNames)
        {
            sb.Append("<vt:lpstr>");
            // XML-escape the sheet name.
            sb.Append(System.Security.SecurityElement.Escape(name));
            sb.Append("</vt:lpstr>");
        }
        sb.Append("</vt:vector></TitlesOfParts>");
        sb.Append("<LinksUpToDate>false</LinksUpToDate>");
        sb.Append("<SharedDoc>false</SharedDoc>");
        sb.Append("<HyperlinksChanged>false</HyperlinksChanged>");
        sb.Append("<AppVersion>16.0300</AppVersion>");
        sb.Append("</Properties>");
        var bytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
        output.Write(bytes, 0, bytes.Length);
    }

    /// <summary>Copies exactly <paramref name="count"/> bytes (the small sheet prologue).</summary>
    private static void CopyExactly(Stream src, Stream dest, long count)
    {
        var buffer = new byte[(int)Math.Min(count, 64 * 1024)];
        long left = count;
        while (left > 0)
        {
            int read = src.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
            if (read <= 0) throw new InvalidOperationException("Sheet temp file ended before the <cols> insertion point.");
            dest.Write(buffer, 0, read);
            left -= read;
        }
    }

    // ---- Placeholder replacement (sync and async) ----------------------------------

    private static void CopyWithPlaceholderReplacement(Stream src, Stream dest)
    {
        var buffer = new byte[64 * 1024];
        var carry = new byte[128];
        int carryLen = 0;

        while (true)
        {
            if (carryLen > 0) Array.Copy(carry, 0, buffer, 0, carryLen);
            // CA2022 suppression: partial reads are handled by the surrounding loop.
            // We treat read==0 as EOF and any positive count as "process and continue".
#pragma warning disable CA2022
            int read = src.Read(buffer, carryLen, buffer.Length - carryLen);
#pragma warning restore CA2022
            int total = carryLen + read;
            if (total == 0) break;

            int i = ScanAndWrite(buffer, total, dest);

            if (read == 0)
            {
                // EOF: anything still pending (between i and total) is real content, not a
                // partial placeholder. Flush it and stop.
                if (i < total) dest.Write(buffer, i, total - i);
                break;
            }

            // Mid-stream: bytes from i onward might be the start of a placeholder we haven't
            // seen the end of yet. Carry them into the next read.
            carryLen = total - i;
            if (carryLen > carry.Length)
                throw new InvalidOperationException($"Placeholder carry exceeded {carry.Length} bytes.");
            if (carryLen > 0) Array.Copy(buffer, i, carry, 0, carryLen);
        }
    }

    private static async Task CopyWithPlaceholderReplacementAsync(Stream src, Stream dest, CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        var carry = new byte[128];
        int carryLen = 0;

        while (true)
        {
            if (carryLen > 0) Array.Copy(carry, 0, buffer, 0, carryLen);
            // CA2022 suppression: partial reads handled by the loop (see sync version above).
#pragma warning disable CA2022
            int read = await src.ReadAsync(buffer.AsMemory(carryLen, buffer.Length - carryLen), ct).ConfigureAwait(false);
#pragma warning restore CA2022
            int total = carryLen + read;
            if (total == 0) break;

            int i = await ScanAndWriteAsync(buffer, total, dest, ct).ConfigureAwait(false);

            if (read == 0)
            {
                if (i < total)
                    await dest.WriteAsync(buffer.AsMemory(i, total - i), ct).ConfigureAwait(false);
                break;
            }

            carryLen = total - i;
            if (carryLen > carry.Length)
                throw new InvalidOperationException($"Placeholder carry exceeded {carry.Length} bytes.");
            if (carryLen > 0) Array.Copy(buffer, i, carry, 0, carryLen);
        }
    }

    /// <summary>
    /// Synchronously scans the buffer for placeholders, writing safe bytes and replacements
    /// to <paramref name="dest"/>. Returns the index of the first unexamined byte (the boundary
    /// to carry into the next read).
    /// </summary>
    private static int ScanAndWrite(byte[] buffer, int total, Stream dest)
    {
        int safeEnd = 0;
        foreach (var seg in FindPlaceholderSegments(buffer, total))
        {
            if (seg.LiteralLen > 0) dest.Write(buffer, seg.LiteralFrom, seg.LiteralLen);
            if (seg.IdLen > 0)      dest.Write(buffer, seg.IdFrom, seg.IdLen);
            safeEnd = seg.NextI;
        }
        return safeEnd;
    }

    private static async Task<int> ScanAndWriteAsync(byte[] buffer, int total, Stream dest, CancellationToken ct)
    {
        int safeEnd = 0;
        foreach (var seg in FindPlaceholderSegments(buffer, total))
        {
            if (seg.LiteralLen > 0)
                await dest.WriteAsync(buffer.AsMemory(seg.LiteralFrom, seg.LiteralLen), ct).ConfigureAwait(false);
            if (seg.IdLen > 0)
                await dest.WriteAsync(buffer.AsMemory(seg.IdFrom, seg.IdLen), ct).ConfigureAwait(false);
            safeEnd = seg.NextI;
        }
        return safeEnd;
    }

    /// <summary>
    /// One write batch produced by the scanner: a literal run (bytes to pass through verbatim)
    /// followed by an id run (the digit bytes inside a resolved placeholder). Either run may be
    /// empty. NextI is the byte index immediately after this segment — the value to return as
    /// "safeEnd" for the carry-over calculation.
    /// </summary>
    private readonly record struct ScanSegment(int LiteralFrom, int LiteralLen, int IdFrom, int IdLen, int NextI);

    /// <summary>
    /// Single placeholder-scan implementation shared by sync and async copy paths. Yields a
    /// segment for each placeholder found, plus a final tail segment with any trailing literal
    /// bytes. The caller decides whether to write sync or async; this method does no I/O.
    /// The prefix/suffix byte arrays are static-init so no per-call allocation occurs (this
    /// was a real bug in the prior async path — it called Encoding.ASCII.GetBytes per call).
    /// </summary>
    private static readonly byte[] PlaceholderPrefixBytes = "__CHUVADI_SS_"u8.ToArray();
    private static readonly byte[] PlaceholderSuffixBytes = "_END__"u8.ToArray();

    private static IEnumerable<ScanSegment> FindPlaceholderSegments(byte[] buffer, int total)
    {
        int prefixLen = PlaceholderPrefixBytes.Length;
        int suffixLen = PlaceholderSuffixBytes.Length;

        int i = 0;
        int writeFrom = 0;

        while (i <= total - prefixLen)
        {
            var prefix = PlaceholderPrefixBytes.AsSpan();
            if (buffer[i] != prefix[0] || !buffer.AsSpan(i, prefixLen).SequenceEqual(prefix))
            {
                i++;
                continue;
            }

            int idStart = i + prefixLen;
            int idEnd = idStart;
            while (idEnd < total && buffer[idEnd] >= (byte)'0' && buffer[idEnd] <= (byte)'9')
                idEnd++;

            if (idEnd == total || idEnd + suffixLen > total)
                break;  // Insufficient bytes; carry to next read.

            if (idEnd == idStart)
            {
                i++;
                continue;  // Malformed (no digits).
            }

            if (!buffer.AsSpan(idEnd, suffixLen).SequenceEqual(PlaceholderSuffixBytes.AsSpan()))
            {
                i++;
                continue;
            }

            int placeholderEnd = idEnd + suffixLen;
            yield return new ScanSegment(
                LiteralFrom: writeFrom,
                LiteralLen:  i - writeFrom,
                IdFrom:      idStart,
                IdLen:       idEnd - idStart,
                NextI:       placeholderEnd);

            writeFrom = placeholderEnd;
            i = placeholderEnd;
        }

        // Final tail — flush remaining literal between writeFrom and the safe boundary.
        int safeEnd = i;
        if (safeEnd > writeFrom)
            yield return new ScanSegment(writeFrom, safeEnd - writeFrom, 0, 0, safeEnd);
        else if (safeEnd == 0 && writeFrom == 0)
            yield return new ScanSegment(0, 0, 0, 0, 0);  // Empty input — caller still expects a return value.
    }

    // ---- Helpers -------------------------------------------------------------------

    private static XmlWriterSettings MakeSettings() => new()
    {
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        Indent = false,
        // 2.3.0: a \r in a text node is written as &#xD; (kept on read) and \n as \n on every OS.
        NewLineHandling = NewLineHandling.Entitize,
        NewLineChars = "\n",
        CloseOutput = false,
    };

    private static void ValidateSheetName(string name)
    {
        if (SheetNameProblem(name) is string problem) throw new ArgumentException(problem, nameof(name));
    }

    /// <summary>Why a worksheet can't have this name (Excel's rules), or null when it can. The loaders use it too
    /// (2.3.0, NEW-E), so a workbook that loads can always be saved.</summary>
    internal static string? SheetNameProblem(string name)
    {
        if (name.Length == 0 || name.Length > 31)
            return $"Sheet name must be 1-31 characters (got {name.Length}).";
        if (name[0] == '\'' || name[name.Length - 1] == '\'')
            return "Sheet name cannot begin or end with a single quote.";
        foreach (var c in name)
            if (c is ':' or '\\' or '/' or '?' or '*' or '[' or ']')
                return $"Sheet name cannot contain '{c}'.";
        return null;
    }

    private void EnsureNotDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
    private void EnsureNotSaved()
    {
        if (_saved) throw new InvalidOperationException("Writer has already been saved; no further mutations are permitted.");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        foreach (var sheet in _sheets)
        {
            try { sheet.Dispose(); } catch { }
            sheet.ReleaseSpool();                                   // deleted on close
        }

        if (_ownsOutputStream)
        {
            try { _outputStream.Dispose(); } catch { }
        }
        if (_ownsFinalOutputStream && _finalOutputStream is not null)
        {
            try { _finalOutputStream.Dispose(); } catch { }
        }
        // A path save that did not complete leaves the target untouched; remove its temp file.
        if (!_committed) TempFiles.TryDelete(_targetTempPath);
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}

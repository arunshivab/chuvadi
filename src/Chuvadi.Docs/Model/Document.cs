using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Chuvadi.Docs.Internal;

namespace Chuvadi.Docs.Model;

/// <summary>
/// An in-memory Word document: an ordered list of blocks (paragraphs and tables) plus page
/// setup, header/footer, optional restrict-editing protection, and optional encryption at
/// save time.
///
/// <code>
/// var doc = new Document();
/// doc.AddParagraph("Quarterly Report", ParagraphStyle.Title);
/// doc.AddParagraph("Revenue grew 18% year over year.");
/// var t = doc.AddTable(2);
/// t.HeaderRow("Metric", "Value");
/// t.AddRow("Revenue", "₹1.2 Cr");
/// doc.Footer.Add(new Paragraph().PageNumber(includeTotal: true));
/// doc.SaveTo("report.docx");
/// // or password-protected:
/// doc.SaveTo("report.docx", new EncryptionOptions { Password = "secret" });
/// </code>
///
/// LOADING: <see cref="Load(string)"/> reads text content — paragraphs with basic run
/// formatting (bold/italic/underline/strike, font, size, color) and paragraph style/
/// alignment, plus tables as text cells. Images, fields, comments, tracked changes, content
/// controls, and section variations beyond the first are NOT preserved through a
/// load → save round-trip. For filling a designed template while preserving everything in
/// it, use <see cref="DocxTemplate"/> instead.
/// </summary>
public sealed partial class Document
{
    private readonly List<object> _blocks = new();  // Paragraph | DocTable

    /// <summary>
    /// Creates an empty document with the built-in styles, Calibri 11pt, Word's new-document paragraph
    /// spacing and Word's Header and Footer styles (<see cref="DocumentPreset.Word"/>: 8 pt after, 1.08 lines;
    /// header and footer paragraphs with no space after and single lines).
    /// </summary>
    public Document() : this(DocumentPreset.Word) { }

    /// <summary>
    /// Creates an empty document with the defaults of <paramref name="preset"/>: <see cref="DocumentPreset.Word"/>
    /// (Word's new-document paragraph spacing, and Word's Header and Footer styles for header and footer paragraphs)
    /// or <see cref="DocumentPreset.Minimal"/> (no default paragraph spacing and no Header or Footer style, the
    /// output before 2.3.0). Both have the other built-in styles and Calibri 11pt.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is not a defined value.</exception>
    public Document(DocumentPreset preset)
    {
        if (preset is not (DocumentPreset.Word or DocumentPreset.Minimal))
            throw new ArgumentOutOfRangeException(nameof(preset), preset, "Not a defined DocumentPreset value.");
        if (preset == DocumentPreset.Minimal) Defaults.ParagraphFormat = new ParagraphFormat();
        StylesXml.AddBuiltIns(Styles);
        if (preset == DocumentPreset.Word)
        {
            // D-374: Word's Header and Footer styles, used by header and footer paragraphs without a style (D-387).
            StylesXml.AddHeaderFooterStyles(Styles);
            Defaults.HeaderParagraphStyleId = "Header";
            Defaults.FooterParagraphStyleId = "Footer";
        }
        Numbering = new NumberingCollection(this);
        Footnotes = new NoteCollection(this, NoteKind.Footnote);
        Endnotes = new NoteCollection(this, NoteKind.Endnote);
    }

    /// <summary>
    /// The document's styles (paragraph, character, table, numbering). Starts with the
    /// built-in set; <see cref="Load(string)"/> replaces it with the file's styles.
    /// </summary>
    public StyleCollection Styles { get; } = new();

    /// <summary>Document-wide default run and paragraph formatting (w:docDefaults).</summary>
    public DocumentDefaults Defaults { get; } = new();

    /// <summary>
    /// The document's DrawingML theme part (word/theme/theme1.xml) as raw bytes: the theme
    /// fonts and colours that <see cref="ThemeFont"/> / <see cref="ThemeColor"/> references
    /// resolve against. Carried through unchanged from a loaded document so theme-based
    /// formatting survives load → save; null for new documents (none is written).
    /// <para>Bytes you set must be well-formed XML whose root is <c>a:theme</c> in the DrawingML namespace
    /// (<c>http://schemas.openxmlformats.org/drawingml/2006/main</c>); anything else throws
    /// <see cref="ArgumentException"/> at the setter, so no file Word refuses is written (2.5.0, D-13). Null is allowed.
    /// A loaded document's theme is kept exactly as the file has it and is not checked.</para>
    /// </summary>
    public byte[]? ThemeXml
    {
        get => _themeXml;
        set
        {
            if (value is not null) Internal.ValueChecks.ThemePart(value, nameof(ThemeXml));
            _themeXml = value;
            _theme = null;
        }
    }

    /// <summary>Sets the theme from a file, unchecked: a loaded document keeps its theme exactly (data integrity, D-13).</summary>
    internal void SetThemeXmlFromFile(byte[]? value)
    {
        _themeXml = value;
        _theme = null;
    }

    private byte[]? _themeXml;

    /// <summary>
    /// The document's lists (numbering.xml): definitions and the list instances paragraphs use.
    /// <see cref="Load(string)"/> fills it from the file. Paragraphs added with
    /// <see cref="AddBullet"/> / <see cref="AddNumbered"/> use two built-in default lists that
    /// are written automatically and do not appear here.
    /// </summary>
    public NumberingCollection Numbering { get; }

    /// <summary>
    /// The built-in default lists behind <see cref="ListKind"/> (not in <see cref="Numbering"/>;
    /// ids -1 and -2, real numIds are assigned at save). Created eagerly so concurrent readers
    /// share one pair; the saved numbering is built from these definitions.
    /// </summary>
    internal (ListInstance Bullets, ListInstance Numbers) LegacyDefaults { get; } = (
        new ListInstance(-1, LegacyDefinition(NumberingDefinition.Bulleted())),
        new ListInstance(-2, LegacyDefinition(NumberingDefinition.Numbered())));

    private static NumberingDefinition LegacyDefinition(NumberingDefinition d)
    {
        d.MultiLevelType = null; // the pre-1.4 output has no multiLevelType element
        return d;
    }

    /// <summary>
    /// The label Word shows for every numbered or bulleted paragraph — body (tables and nested
    /// tables included) and each header/footer, each story counted separately — e.g. "1.",
    /// "2.3.", "iv)", "•". Counting follows Word: instances of one definition continue each
    /// other unless restarted with a start override, deeper levels restart after a shallower
    /// item (or as <see cref="NumberingLevel.RestartAfterLevel"/> says), legal numbering shows
    /// decimals, and numbering applied through paragraph styles (and numStyleLink) is included.
    /// Paragraphs that are not list items are absent.
    /// </summary>
    public IReadOnlyDictionary<Paragraph, ListLabel> GetListLabels() => ListNumbering.Compute(this);

    /// <summary>The label of one paragraph (see <see cref="GetListLabels"/>), or null when it is not a list item. Computes the whole story; call <see cref="GetListLabels"/> once for many paragraphs.</summary>
    public ListLabel? GetListLabel(Paragraph paragraph)
    {
        if (paragraph is null) throw new ArgumentNullException(nameof(paragraph));
        return ListNumbering.Compute(this).TryGetValue(paragraph, out var l) ? l : null;
    }

    /// <summary>
    /// Every picture in the model, in document order — body (tables and nested tables included),
    /// then each header and footer — with its paragraph, run, story, section and table cell. For
    /// a floating picture the paragraph is its anchor; read its effective formatting with
    /// <see cref="GetEffectiveParagraphFormat(Paragraph)"/> and its geometry from
    /// <see cref="ImageSpec.Position"/>.
    /// </summary>
    public IReadOnlyList<PlacedImage> GetImagePlacements()
    {
        var result = new List<PlacedImage>();
        var sections = Sections;
        int sectionIndex = 0;
        var seenBoxes = new HashSet<TextBox>(ReferenceEqualityComparer.Instance);
        void FromParagraph(Paragraph p, ImageHost host, Section section, HeaderFooterContent? hf, TableCellRef? cell)
            => FromParagraphIn(p, host, section, hf, cell, null, 0);
        void FromParagraphIn(Paragraph p, ImageHost host, Section section, HeaderFooterContent? hf, TableCellRef? cell, TextBox? box, int depth)
        {
            for (int i = 0; i < p.Runs.Count; i++)
            {
                if (p.Runs[i].Image is { } img) result.Add(new PlacedImage(img, p, p.Runs[i], i, host, section, hf, cell) { TextBox = box });
                // Pictures inside a text box: same story, with the box they sit in.
                if (p.Runs[i].TextBox is { } inner && depth < 8 && seenBoxes.Add(inner))
                    foreach (var b in inner.Blocks)
                        if (b is Paragraph bp) FromParagraphIn(bp, host, section, hf, null, inner, depth + 1);
            }
        }
        void FromTable(DocTable t, ImageHost host, Section section, HeaderFooterContent? hf, int depth)
        {
            if (depth > 512) return;
            for (int r = 0; r < t.Rows.Count; r++)
                for (int c = 0; c < t.Rows[r].Cells.Count; c++)
                    foreach (var b in t.Rows[r].Cells[c].Blocks)
                    {
                        if (b is Paragraph cp) FromParagraph(cp, host, section, hf, new TableCellRef(t, r, c));
                        else if (b is DocTable nested) FromTable(nested, host, section, hf, depth + 1);
                    }
        }
        foreach (var b in _blocks)
        {
            var section = sections[Math.Min(sectionIndex, sections.Count - 1)];
            if (b is Paragraph p)
            {
                FromParagraph(p, ImageHost.Body, section, null, null);
                if (p.SectionProperties is not null) sectionIndex++;
            }
            else if (b is DocTable t) FromTable(t, ImageHost.Body, section, null, 0);
        }
        var seen = new HashSet<HeaderFooterContent>(ReferenceEqualityComparer.Instance);
        foreach (var section in sections)
            foreach (var (content, isHeader, _) in section.Slots())
            {
                if (!seen.Add(content)) continue;
                var host = isHeader ? ImageHost.Header : ImageHost.Footer;
                foreach (var b in content.Blocks)
                {
                    if (b is Paragraph hp) FromParagraph(hp, host, section, content, null);
                    else if (b is DocTable ht) FromTable(ht, host, section, content, 0);
                }
            }
        // Notes: the section of the note's (first) reference.
        var noteSection = new Dictionary<Note, Section>(ReferenceEqualityComparer.Instance);
        foreach (var info in GetNoteReferences()) noteSection.TryAdd(info.Note, info.Section);
        foreach (var notes in new[] { Footnotes, Endnotes })
            foreach (var note in notes)
            {
                var host = note.Kind == NoteKind.Footnote ? ImageHost.Footnote : ImageHost.Endnote;
                var section = noteSection.TryGetValue(note, out var ns) ? ns : Section;
                int start = result.Count;
                foreach (var b in note.Blocks)
                {
                    if (b is Paragraph np) FromParagraph(np, host, section, null, null);
                    else if (b is DocTable nt) FromTable(nt, host, section, null, 0);
                }
                for (int i = start; i < result.Count; i++) result[i] = result[i] with { Note = note };
            }
        return result;
    }

    /// <summary>Adds a paragraph that is an item of <paramref name="list"/> at <paramref name="level"/> (List Paragraph style).</summary>
    public Paragraph AddListItem(string text, ListInstance list, int level = 0)
    {
        if (list is null) throw new ArgumentNullException(nameof(list));
        if (!Numbering.Contains(list))
            throw new ArgumentException("The list is not in this document's Numbering (another document's list, a removed list, or a built-in default list).", nameof(list));
        var p = new Paragraph(text) { Style = ParagraphStyle.ListParagraph }.SetList(list, level);
        _blocks.Add(p);
        return p;
    }

    /// <summary>
    /// The EFFECTIVE formatting of <paramref name="run"/> in <paramref name="paragraph"/>:
    /// document defaults, then the paragraph style chain, then the character style chain, then
    /// the run's direct formatting — with toggle properties (bold, italic, caps…) set by both
    /// the paragraph and character styles combining by exclusive-or, as Word does. The result
    /// states complex-script properties explicitly (<see cref="TextFormat.MirrorToComplexScript"/>
    /// is false). Use it to render or measure text exactly as Word would style it.
    /// </summary>
    public TextFormat GetEffectiveRunFormat(Paragraph paragraph, Run run)
    {
        if (paragraph is null) throw new ArgumentNullException(nameof(paragraph));
        if (run is null) throw new ArgumentNullException(nameof(run));
        return FormatResolver.ResolveRun(this, paragraph, run);
    }

    /// <summary>
    /// As <see cref="GetEffectiveRunFormat(Paragraph, Run)"/> for a run inside a table cell:
    /// the table style's run formatting — whole table, then the conditional regions that apply
    /// to <paramref name="cell"/> (header row, banding, first column…) — forms the lowest style
    /// level, below the paragraph and character styles, and takes part in the toggle rule.
    /// </summary>
    public TextFormat GetEffectiveRunFormat(Paragraph paragraph, Run run, TableCellRef cell)
    {
        if (paragraph is null) throw new ArgumentNullException(nameof(paragraph));
        if (run is null) throw new ArgumentNullException(nameof(run));
        if (cell.Table is null) throw new ArgumentNullException(nameof(cell));
        return FormatResolver.ResolveRun(this, paragraph, run, cell);
    }

    /// <summary>As <see cref="GetEffectiveParagraphFormat(Paragraph)"/> for a paragraph inside a table cell (table style level included).</summary>
    public ParagraphFormat GetEffectiveParagraphFormat(Paragraph paragraph, TableCellRef cell)
    {
        if (paragraph is null) throw new ArgumentNullException(nameof(paragraph));
        if (cell.Table is null) throw new ArgumentNullException(nameof(cell));
        return FormatResolver.ResolveParagraph(this, paragraph, cell);
    }

    /// <summary>
    /// The EFFECTIVE table format: the table style chain, then the table's direct formatting
    /// (borders and default cell margins merge per side). The legacy default grid
    /// (<see cref="DocTable.Borders"/>) counts as direct borders.
    /// </summary>
    public TableFormat GetEffectiveTableFormat(DocTable table)
    {
        if (table is null) throw new ArgumentNullException(nameof(table));
        return FormatResolver.ResolveTable(this, table);
    }

    /// <summary>
    /// The EFFECTIVE formatting of one cell — shading, margins, vertical alignment, text
    /// direction — with all four edges resolved: table borders mapped onto the cell (outer edge
    /// or inside line), then the table style's cell format and each applicable conditional
    /// region (header row, last row, banding, first/last column, corner cells, in Word's order),
    /// then the cell's direct formatting. A null edge means no border.
    /// </summary>
    public TableCellFormat GetEffectiveCellFormat(TableCellRef cell)
    {
        if (cell.Table is null) throw new ArgumentNullException(nameof(cell));
        return FormatResolver.ResolveCell(this, cell);
    }

    /// <summary>
    /// The EFFECTIVE paragraph formatting: document defaults, then the paragraph style chain,
    /// then the paragraph's direct formatting — with a list item's level formatting (indents,
    /// number tab) below the style when the numbering comes from the style, and above it when
    /// the numbering is applied to the paragraph directly, as Word renders it. Tab stops accumulate (a Clear stop removes an
    /// inherited one) and borders merge per side. Returns a new, independent object.
    /// </summary>
    public ParagraphFormat GetEffectiveParagraphFormat(Paragraph paragraph)
    {
        if (paragraph is null) throw new ArgumentNullException(nameof(paragraph));
        return FormatResolver.ResolveParagraph(this, paragraph);
    }

    /// <summary>
    /// The last (or only) section: page setup, headers/footers, columns, numbering… for the
    /// content after the last <see cref="AddSectionBreak"/>. <see cref="Page"/>, <see cref="Header"/>,
    /// <see cref="Footer"/>, <see cref="FirstPageHeader"/> and <see cref="FirstPageFooter"/> are
    /// shortcuts into it.
    /// </summary>
    public Section Section { get; private set; } = new();

    /// <summary>Loader: media bytes by part, shared by every part read during one load (then dropped).</summary>
    internal Dictionary<string, (byte[] Bytes, string ContentType)?>? LoadedMediaCache { get; set; }

    /// <summary>Loader: the final section read from the body's w:sectPr.</summary>
    internal void SetFinalSection(Section section) => Section = section;

    /// <summary>All sections in order: those ended by paragraphs (<see cref="Paragraph.SectionProperties"/>), then <see cref="Section"/>.</summary>
    public IReadOnlyList<Section> Sections
    {
        get
        {
            var list = new List<Section>();
            foreach (var b in _blocks)
                if (b is Paragraph p && p.SectionProperties is { } s) list.Add(s);
            list.Add(Section);
            return list;
        }
    }

    // D-374: the sections, cached for the header/footer style lookup, which the format resolver makes for every
    // paragraph and run. Valid while no block was added or removed, no paragraph's SectionProperties was set and
    // the last section is the same object.
    private List<Section>? _sectionCache;
    private (int Count, int SectionVersion, int RevisionVersion, Section Last) _sectionCacheKey;
    private int _revisionVersion;

    /// <summary>Called when tracked changes are resolved (blocks may be removed).</summary>
    internal void BlocksRemoved() => _revisionVersion++;

    private List<Section> CachedSections()
    {
        var key = (_blocks.Count, Paragraph.SectionVersion, _revisionVersion, Section);
        if (_sectionCache is null || _sectionCacheKey != key)
        {
            _sectionCache = (List<Section>)Sections;
            _sectionCacheKey = key;
        }
        return _sectionCache;
    }

    /// <summary>
    /// The style a header or footer paragraph without a style of its own uses (<see cref="DocumentDefaults.HeaderParagraphStyleId"/>,
    /// <see cref="DocumentDefaults.FooterParagraphStyleId"/>), or null: the paragraph's style is set (<see cref="Paragraph.IsStyleSet"/>), it is not in a
    /// header or footer (table cells included), or the id is null or names no paragraph style of this document.
    /// </summary>
    internal string? HeaderFooterStyleOf(Paragraph p)
    {
        string? header = Defaults.HeaderParagraphStyleId, footer = Defaults.FooterParagraphStyleId;
        if (header is null && footer is null) return null;
        if (p.IsStyleSet) return null; // an explicit style, Normal included, is honoured (D-387)
        foreach (var section in CachedSections())
            foreach (var (content, isHeader, _) in section.Slots())
            {
                var id = isHeader ? header : footer;
                if (id is null || !content.HasContent) continue;
                foreach (var q in DocumentSerializer.AllParagraphsOf(content))
                    if (ReferenceEquals(q, p)) return UsableHeaderFooterStyle(id);
            }
        return null;
    }

    /// <summary>The header (or footer) style id to write for this document's Normal paragraphs in headers (footers), or null.</summary>
    internal string? HeaderFooterStyleFor(bool isHeader)
        => (isHeader ? Defaults.HeaderParagraphStyleId : Defaults.FooterParagraphStyleId) is { } id ? UsableHeaderFooterStyle(id) : null;

    private string? UsableHeaderFooterStyle(string id)
        => Styles.TryGet(id, out var s) && s.Type == StyleType.Paragraph ? id : null;

    /// <summary>
    /// Ends the current section and starts a new one, as Word's Insert › Break › Section
    /// break. The current <see cref="Section"/> object — with its layout, headers, footers and
    /// watermark — becomes the ended section, held by the last paragraph (an empty paragraph is
    /// added when the document does not end with one). A new section becomes
    /// <see cref="Section"/> and is returned: its layout is a copy of the previous one (a
    /// page-number restart is not copied; a different first page is kept), its headers and
    /// footers are empty and linked to the previous section's, and <paramref name="start"/> says
    /// where it begins.
    /// </summary>
    public Section AddSectionBreak(SectionStart start = SectionStart.NextPage)
    {
        if (!Enum.IsDefined(start)) throw new ArgumentOutOfRangeException(nameof(start));
        var ended = Section;
        var next = ended.CloneLayout();
        next.Start = start;
        next.PageNumbering.Start = null;
        next.TitlePage = ended.DifferentFirstPage ? true : ended.TitlePage;
        Paragraph holder;
        if (_blocks.Count > 0 && _blocks[^1] is Paragraph last && last.SectionProperties is null) holder = last;
        else { holder = new Paragraph(); _blocks.Add(holder); }
        holder.SectionProperties = ended;
        Section = next;
        return next;
    }

    /// <summary>Page size, orientation, margins of the last section (<see cref="Section"/>.Page).</summary>
    public PageSetup Page => Section.Page;

    /// <summary>Default page header of the last section (all pages, or pages 2+ when <see cref="DifferentFirstPage"/>).</summary>
    public HeaderFooterContent Header => Section.Header;

    /// <summary>Default page footer of the last section.</summary>
    public HeaderFooterContent Footer => Section.Footer;

    /// <summary>Header used on the section's first page only. Setting content here enables the title-page flag.</summary>
    public HeaderFooterContent FirstPageHeader => Section.FirstPageHeader;

    /// <summary>Footer used on the section's first page only.</summary>
    public HeaderFooterContent FirstPageFooter => Section.FirstPageFooter;

    /// <summary>True when the last section's first-page header/footer differ from the rest.</summary>
    public bool DifferentFirstPage => Section.DifferentFirstPage;

    /// <summary>
    /// Different headers/footers on even and odd pages (settings w:evenAndOddHeaders), for the
    /// whole document. Null = automatic: on when any section has even-page header/footer content.
    /// </summary>
    public bool? DifferentOddAndEvenPages { get; set; }

    /// <summary>Mirror margins for facing pages (settings w:mirrorMargins): left/right become inside/outside.</summary>
    public bool MirrorMargins { get; set; }

    /// <summary>Put the gutter at the top of the page instead of the side (settings w:gutterAtTop).</summary>
    public bool GutterAtTop { get; set; }

    private double? _defaultTabStop;

    /// <summary>
    /// Spacing of the automatic tab stops beyond the last set one (settings w:defaultTabStop), in
    /// points. Null = not stated (Word uses 36pt, half an inch); see <see cref="EffectiveDefaultTabStopPt"/>.
    /// </summary>
    public double? DefaultTabStopPt
    {
        get => _defaultTabStop;
        set
        {
            if (value is double d && (!(d > 0) || d > 1584))
                throw new ArgumentOutOfRangeException(nameof(value), d, "The default tab stop must be between 0 and 1584pt.");
            _defaultTabStop = value;
        }
    }

    /// <summary>The default tab stop spacing a paginator should use: <see cref="DefaultTabStopPt"/>, else 36pt.</summary>
    public double EffectiveDefaultTabStopPt => _defaultTabStop ?? 36;

    // ---- Settings (settings.xml), D-296 ------------------------------------------------

    /// <summary>
    /// Compatibility settings (<c>w:compat</c>): the compatibility mode, the legacy layout flags and other
    /// <c>w:compatSetting</c> entries. A new document starts in mode 15; a loaded one keeps the file's settings.
    /// </summary>
    public CompatibilityOptions Compatibility { get; private set; } = new() { Mode = 15 };

    /// <summary>The languages that pick the theme's script-specific fonts (<c>w:themeFontLang</c>); see <see cref="GetThemeFontName(ThemeFont)"/>.</summary>
    public ThemeFontLanguages ThemeFontLanguages { get; } = new();

    /// <summary>Hyphenate the document automatically (<c>w:autoHyphenation</c>).</summary>
    public bool AutoHyphenation { get; set; }

    private int? _consecutiveHyphenLimit;

    /// <summary>The most consecutive lines that may end with a hyphen (<c>w:consecutiveHyphenLimit</c>); 0 = no limit. Null = not stated.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int? ConsecutiveHyphenLimit
    {
        get => _consecutiveHyphenLimit;
        set
        {
            if (value is int v && v < 0) throw new ArgumentOutOfRangeException(nameof(value), v, "The hyphen limit cannot be negative.");
            _consecutiveHyphenLimit = value;
        }
    }

    private double? _hyphenationZone;

    /// <summary>The hyphenation zone in points (<c>w:hyphenationZone</c>): how far from the right margin a word may end before Word hyphenates it. Null = not stated (Word uses 18pt).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not between 0 and 1584pt.</exception>
    public double? HyphenationZonePt
    {
        get => _hyphenationZone;
        set
        {
            if (value is double d && (!(d >= 0) || d > 1584))
                throw new ArgumentOutOfRangeException(nameof(value), d, "The hyphenation zone must be between 0 and 1584pt.");
            _hyphenationZone = value;
        }
    }

    /// <summary>Do not hyphenate words in capital letters (<c>w:doNotHyphenateCaps</c>).</summary>
    public bool DoNotHyphenateCaps { get; set; }

    /// <summary>Character compression for East Asian text (<c>w:characterSpacingControl</c>). Null = not stated (Word uses <see cref="Model.CharacterSpacingControl.DoNotCompress"/>).</summary>
    public CharacterSpacingControl? CharacterSpacingControl { get; set; }

    /// <summary>Do not kern punctuation in East Asian text (<c>w:noPunctuationKerning</c>).</summary>
    public bool NoPunctuationKerning { get; set; }

    /// <summary>Print the document as a folded booklet (<c>w:bookFoldPrinting</c>).</summary>
    public bool BookFoldPrinting { get; set; }

    /// <summary>Print the booklet in reverse order, for right-to-left reading (<c>w:bookFoldRevPrinting</c>).</summary>
    public bool BookFoldReversePrinting { get; set; }

    private int? _bookFoldPrintingSheets;

    /// <summary>Pages per booklet (<c>w:bookFoldPrintingSheets</c>); 0 = all pages in one booklet. Null = not stated.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int? BookFoldPrintingSheets
    {
        get => _bookFoldPrintingSheets;
        set
        {
            if (value is int v && v < 0) throw new ArgumentOutOfRangeException(nameof(value), v, "The booklet size cannot be negative.");
            _bookFoldPrintingSheets = value;
        }
    }

    /// <summary>Show the document's background colour or fill in the print layout (<c>w:displayBackgroundShape</c>).</summary>
    public bool DisplayBackgroundShape { get; set; }

    /// <summary>Which colour-scheme slot each logical theme colour uses (<c>w:clrSchemeMapping</c>); used by <see cref="GetThemeColorHex(ThemeColor, byte?, byte?)"/>.</summary>
    public ColorSchemeMapping ColorSchemeMapping { get; } = new();

    private string? _decimalSymbolV;
    /// <summary>The decimal symbol fields use to compute and format numbers (<c>w:decimalSymbol</c>). Null = not stated.</summary>
    public string? DecimalSymbol { get => _decimalSymbolV; set => _decimalSymbolV = Internal.ValueChecks.Text(value, nameof(DecimalSymbol)); }

    private string? _listSeparatorV;
    /// <summary>The list separator fields use between arguments (<c>w:listSeparator</c>). Null = not stated.</summary>
    public string? ListSeparator { get => _listSeparatorV; set => _listSeparatorV = Internal.ValueChecks.Text(value, nameof(ListSeparator)); }

    /// <summary>
    /// The optional parts <see cref="Load(Stream, string?)"/> could not use and left out (D-310, Layout's B11): a header,
    /// footer, picture, theme, styles, numbering, settings, font table or embedded font, footnotes, endnotes, comments
    /// or a document-properties part that the package refers to but that is missing (<see cref="DocxSkippedPartReason.Missing"/>),
    /// cannot be opened (<see cref="DocxSkippedPartReason.Unreadable"/>) or is not well-formed XML
    /// (<see cref="DocxSkippedPartReason.NotWellFormed"/>; a header or footer then loads blank, a settings part leaves
    /// the defaults). Each part is listed once, in the order Load met it. The same <see cref="DocxSkippedPart"/> type as
    /// <see cref="DocxReader.SkippedParts"/>.
    /// <para>It describes the load: it is empty for a new document, edits do not change it, and saving does not use it.
    /// The main document part is never listed; a problem there is a <see cref="DocxFormatException"/>.</para>
    /// </summary>
    public IReadOnlyList<DocxSkippedPart> SkippedParts => _skippedView ??= SkippedPartsList.AsReadOnly();

    internal List<DocxSkippedPart> SkippedPartsList { get; } = new();

    private System.Collections.ObjectModel.ReadOnlyCollection<DocxSkippedPart>? _skippedView;

    /// <summary>For Load: a loaded document starts with no compatibility settings, then takes the file's.</summary>
    internal void ClearCompatibilityForLoad() => Compatibility = new CompatibilityOptions();

    internal bool EffectiveOddAndEven
    {
        get
        {
            if (DifferentOddAndEvenPages is bool b) return b;
            foreach (var s in Sections) if (s.EvenPageHeader.HasContent || s.EvenPageFooter.HasContent) return true;
            return false;
        }
    }


    /// <summary>Document blocks in order. Items are <see cref="Paragraph"/> or <see cref="DocTable"/>.</summary>
    public IReadOnlyList<object> Blocks => _blocks;

    private readonly List<ImageInfo> _images = new();

    /// <summary>
    /// Images discovered when the document was loaded (body, headers, and footers), with
    /// their bytes, display size, placement, and table location. Empty for documents built
    /// in memory — images you add via <see cref="AddImage"/> are stored on their paragraphs,
    /// not here. This list is for inspecting LOADED documents (e.g. for the PDF pipeline).
    /// </summary>
    public IReadOnlyList<ImageInfo> Images => _images;

    internal void AddLoadedImage(ImageInfo image) => _images.Add(image);

    // ---- Building -------------------------------------------------------------------

    /// <summary>Adds an empty paragraph and returns it for fluent run building.</summary>
    public Paragraph AddParagraph()
    {
        var p = new Paragraph();
        _blocks.Add(p);
        return p;
    }

    /// <summary>Adds a paragraph of plain text with an optional style.</summary>
    public Paragraph AddParagraph(string text, ParagraphStyle style = ParagraphStyle.Normal, TextFormat? format = null)
    {
        var p = new Paragraph(text, format);
        if (style != ParagraphStyle.Normal) p.Style = style; // a plain AddParagraph(text) leaves the style not set (D-387)
        _blocks.Add(p);
        return p;
    }

    /// <summary>Adds an existing paragraph object.</summary>
    public Paragraph AddParagraph(Paragraph paragraph)
    {
        _blocks.Add(paragraph ?? throw new ArgumentNullException(nameof(paragraph)));
        return paragraph;
    }

    /// <summary>Adds a heading (level 1–9, Word's built-in Heading 1 … Heading 9 styles).</summary>
    public Paragraph AddHeading(string text, int level = 1)
    {
        var style = level switch
        {
            1 => ParagraphStyle.Heading1,
            2 => ParagraphStyle.Heading2,
            3 => ParagraphStyle.Heading3,
            4 => ParagraphStyle.Heading4,
            5 => ParagraphStyle.Heading5,
            6 => ParagraphStyle.Heading6,
            7 => ParagraphStyle.Heading7,
            8 => ParagraphStyle.Heading8,
            9 => ParagraphStyle.Heading9,
            _ => throw new ArgumentOutOfRangeException(nameof(level), "Heading level must be 1–9."),
        };
        return AddParagraph(text, style);
    }

    /// <summary>Adds one bulleted list item. Call repeatedly for multiple items.</summary>
    public Paragraph AddBullet(string text, int level = 0)
    {
        var p = new Paragraph(text) { Style = ParagraphStyle.ListParagraph, List = ListKind.Bullet, ListLevel = level };
        _blocks.Add(p);
        return p;
    }

    /// <summary>Adds one numbered list item. Call repeatedly for multiple items.</summary>
    public Paragraph AddNumbered(string text, int level = 0)
    {
        var p = new Paragraph(text) { Style = ParagraphStyle.ListParagraph, List = ListKind.Number, ListLevel = level };
        _blocks.Add(p);
        return p;
    }

    /// <summary>Adds a table with the given number of columns.</summary>
    public DocTable AddTable(int columns)
    {
        var t = new DocTable(columns);
        _blocks.Add(t);
        return t;
    }

    /// <summary>Inserts a page break (an empty paragraph that starts a new page).</summary>
    public void AddPageBreak()
        => _blocks.Add(new Paragraph { PageBreakBefore = true });

    /// <summary>Adds a new paragraph containing the image (inline or floating).</summary>
    public Paragraph AddImage(ImageSpec image)
    {
        if (image is null) throw new ArgumentNullException(nameof(image));
        var p = new Paragraph().Image(image);
        _blocks.Add(p);
        return p;
    }

    /// <summary>
    /// Applies Word's "restrict editing" protection. COOPERATIVE locking only: content stays readable, and
    /// Chuvadi.Docs does not enforce it; use <see cref="EncryptionOptions"/> for confidentiality. The password is stored
    /// as Word stores it (2.5.0, D-441): Word's legacy password key, bytes reversed, as hex, then iterated SHA-512
    /// (100,000 rounds) with a random 16-byte salt (ECMA-376 Part 1, §17.15.1.29). Before 2.5.0 the plain password was
    /// hashed, which Word does not accept. Replaces any protection the document had.
    /// </summary>
    public Document Protect(string password, DocumentProtectionMode mode = DocumentProtectionMode.ReadOnly)
    {
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("Password required.", nameof(password));
        Internal.ValueChecks.Text(password, nameof(password));
        DocumentProtection = Model.DocumentProtection.Create(password, mode, Chuvadi.Internal.Crypto.PasswordHasher.DefaultSpinCount);
        return this;
    }

    /// <summary>
    /// Word's "restrict editing" (2.5.0, D-441), or null when the document has none. A loaded document keeps it exactly
    /// as the file has it; see <see cref="Model.DocumentProtection"/>.
    /// </summary>
    public DocumentProtection? DocumentProtection { get; private set; }

    /// <summary>
    /// True when <paramref name="password"/> lifts the document's "restrict editing" (2.5.0, D-441), checked as Word checks
    /// it (through Word's legacy password key). A password Chuvadi.Docs 2.4 or earlier set is accepted too. The hash's
    /// iteration count is bounded by <paramref name="maxSpinCount"/> (null: no bound), since a file chooses it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The document has no restrict-editing password.</exception>
    /// <exception cref="NotSupportedException">The stored hash uses an algorithm .NET does not provide (MD2, MD4, RIPEMD).</exception>
    /// <exception cref="DocxSecurityLimitException">The stored iteration count is above <paramref name="maxSpinCount"/>.</exception>
    public bool CheckDocumentProtection(string password, int? maxSpinCount = DocxReaderOptions.DefaultMaxSpinCount)
    {
        if (password is null) throw new ArgumentNullException(nameof(password));
        if (DocumentProtection is not { } dp) throw new InvalidOperationException("The document has no restrict-editing password.");
        return dp.Check(password, maxSpinCount);
    }

    /// <summary>Removes "restrict editing" (2.5.0, D-441).</summary>
    public Document RemoveDocumentProtection()
    {
        DocumentProtection = null;
        return this;
    }

    /// <summary>The element exactly as a file has it (the loader).</summary>
    internal void SetDocumentProtectionFromFile(DocumentProtection? value) => DocumentProtection = value;

    /// <summary>
    /// Word's "password to modify" and "read-only recommended" (2.5.0, D-437), or null when the document has neither.
    /// A loaded document keeps it exactly as the file has it; see <see cref="Model.WriteProtection"/>.
    /// </summary>
    public WriteProtection? WriteProtection { get; private set; }

    /// <summary>
    /// Sets Word's "password to modify" (Word asks for it before allowing edits, and otherwise opens the document
    /// read-only) and, with <paramref name="readOnlyRecommended"/>, "read-only recommended" (2.5.0, D-437; names as in
    /// Chuvadi.Sheets, D-440). The password is stored as Word stores it: iterated SHA-512 (100,000 rounds) of the password
    /// with a random 16-byte salt, never in plain text. A null <paramref name="password"/> with
    /// <paramref name="readOnlyRecommended"/> sets "read-only recommended" alone.
    /// <para>This is cooperative, like <see cref="Protect"/>: anyone can read the file. Use <see cref="EncryptionOptions"/>
    /// for a password to open.</para>
    /// </summary>
    /// <exception cref="ArgumentException">The password is empty, or it is null and <paramref name="readOnlyRecommended"/> is false
    /// (use <see cref="RemoveWriteProtection"/>).</exception>
    public Document SetWriteProtection(string? password, bool readOnlyRecommended = false)
    {
        if (password is not null && password.Length == 0) throw new ArgumentException("The password to modify is empty; pass null for none.", nameof(password));
        if (password is null && !readOnlyRecommended)
            throw new ArgumentException("Neither a password nor read-only recommended: call RemoveWriteProtection to remove it.", nameof(password));
        if (password is not null) Internal.ValueChecks.Text(password, nameof(password));
        WriteProtection = Model.WriteProtection.Create(password, readOnlyRecommended, Chuvadi.Internal.Crypto.PasswordHasher.DefaultSpinCount);
        return this;
    }

    /// <summary>Removes the password to modify and read-only recommended (2.5.0, D-437).</summary>
    public Document RemoveWriteProtection()
    {
        WriteProtection = null;
        return this;
    }

    /// <summary>
    /// True when <paramref name="password"/> is the document's password to modify (2.5.0, D-437; named as in
    /// Chuvadi.Sheets, D-440), checked against the stored hash as Word checks it; works for documents Word saved and for
    /// <see cref="SetWriteProtection"/>. The hash's iteration count is bounded by <paramref name="maxSpinCount"/>
    /// (null: no bound), since a file chooses it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The document has no password to modify.</exception>
    /// <exception cref="NotSupportedException">The stored hash uses an algorithm .NET does not provide (MD2, MD4, RIPEMD).</exception>
    /// <exception cref="DocxSecurityLimitException">The stored iteration count is above <paramref name="maxSpinCount"/>.</exception>
    public bool CheckWriteProtection(string password, int? maxSpinCount = DocxReaderOptions.DefaultMaxSpinCount)
    {
        if (password is null) throw new ArgumentNullException(nameof(password));
        if (WriteProtection is not { } wp) throw new InvalidOperationException("The document has no password to modify.");
        return wp.Check(password, maxSpinCount);
    }

    /// <summary>The element exactly as a file has it (the loader).</summary>
    internal void SetWriteProtectionFromFile(WriteProtection? value) => WriteProtection = value;

    // ---- Saving ---------------------------------------------------------------------

    /// <summary>
    /// Saves to a .docx file path (created or overwritten). The file is written beside the target and
    /// replaces it only when the save succeeded; an existing target keeps its permissions (Unix) or
    /// attributes and security settings (Windows), and a symbolic link is kept (the file it points to
    /// is written). A target that cannot be written and a missing folder fail before anything is written.
    /// </summary>
    public void SaveTo(string path)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        PathSave.Write(path, SaveTo);
    }

    /// <summary>Saves the docx package to a stream, which is flushed and left OPEN (the caller disposes it).</summary>
    public void SaveTo(Stream output)
    {
        if (output is null) throw new ArgumentNullException(nameof(output));
        // The caller owns the stream: it is flushed but left open (before 1.2 it was disposed).
        DocumentSerializer.Write(new NonClosingStream(output), this);
    }

    /// <summary>
    /// Saves to an ENCRYPTED .docx file (created or overwritten) requiring
    /// <see cref="EncryptionOptions.Password"/> to open in Word. The file is written beside the
    /// target and replaces it only when the save succeeded, so a failing save leaves an existing
    /// file untouched. See <see cref="SaveTo(Stream, EncryptionOptions)"/> for how the plaintext
    /// package is kept off the disk.
    /// </summary>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)] // SaveTo(null, encryption) binds here (ArgumentException), not ambiguous
    public void SaveTo(string path, EncryptionOptions encryption)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        ValidateEncryption(encryption);
        PathSave.Write(path, stream => SaveEncrypted(stream, encryption));
    }

    /// <summary>
    /// Saves an ENCRYPTED .docx package (OOXML Agile Encryption) to a stream, which is flushed and
    /// left OPEN (the caller disposes it). The plaintext package is never held fully in memory:
    /// it is spooled to a temporary file that is encrypted with a one-time AES key held only in
    /// memory, created readable by the current user only, and deleted when the save ends. The
    /// temporary file goes to <see cref="EncryptionOptions.TempDirectory"/>, or to
    /// <see cref="Path.GetTempPath"/> when that is null. If it cannot be created, the save throws
    /// before anything is written to <paramref name="output"/>.
    /// </summary>
    public void SaveTo(Stream output, EncryptionOptions encryption)
    {
        if (output is null) throw new ArgumentNullException(nameof(output));
        ValidateEncryption(encryption);
        SaveEncrypted(output, encryption);
    }

    private static void ValidateEncryption(EncryptionOptions encryption)
    {
        if (encryption is null) throw new ArgumentNullException(nameof(encryption));
        if (string.IsNullOrEmpty(encryption.Password))
            throw new ArgumentException("Encryption password cannot be empty.", nameof(encryption));
    }

    private void SaveEncrypted(Stream output, EncryptionOptions encryption)
    {
        // The shared spool (D-47, D-155; shared since Chuvadi.Sheets 2.0.1): AES-256-CTR under a
        // one-time key held only in memory, owner-only, deleted on close. The shared writer writes
        // the encrypted file sequentially from the stream's current position, so any writable
        // stream works, seekable or not.
        // The spool goes to EncryptionOptions.TempDirectory, or the system temp folder when null (D-217),
        // or stays in memory with TempStorage.Memory (D-296).
        using Stream spool = encryption.TempStorage == TempStorage.Memory
            ? new MemoryStream()
            : new Chuvadi.Internal.Crypto.EncryptedSpool(directory: encryption.TempDirectory, fileNamePrefix: "chuvadi_docs_");
        SaveTo(spool);
        spool.Position = 0;
        Chuvadi.Internal.Crypto.EncryptedPackageWriter.WriteEncrypted(
            output, spool, spool.Length, encryption.Password, encryption.SpinCount);
        output.Flush();
    }

    // ---- Loading --------------------------------------------------------------------

    /// <summary>Loads an unencrypted .docx (see class docs for what is preserved).</summary>
    public static Document Load(string path) => Load(path, password: null);

    /// <summary>
    /// Loads a possibly-encrypted .docx. If the file is encrypted, the password is required;
    /// if not encrypted, the password is ignored. Throws
    /// <see cref="DocxPasswordRequiredException"/> on a missing or wrong password.
    /// </summary>
    public static Document Load(string path, string? password)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Load(fs, password);
    }

    /// <summary>Loads from an open stream (not closed). Password as in <see cref="Load(string, string?)"/>.</summary>
    public static Document Load(Stream input, string? password = null)
        => Load(input, password, options: null, CancellationToken.None);

    /// <summary>
    /// Loads a possibly-encrypted .docx with explicit read options (resource limits for
    /// untrusted input) and cancellation. Limit breaches throw
    /// <see cref="DocxSecurityLimitException"/>; cancellation throws
    /// <see cref="OperationCanceledException"/>.
    /// </summary>
    public static Document Load(string path, string? password, DocxReaderOptions? options,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Load(fs, password, options, cancellationToken);
    }

    /// <summary>
    /// Loads from an open stream (not closed) with explicit read options and cancellation.
    /// See <see cref="Load(string, string?, DocxReaderOptions?, CancellationToken)"/>.
    /// </summary>
    public static Document Load(Stream input, string? password, DocxReaderOptions? options,
        CancellationToken cancellationToken = default)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        options ??= new DocxReaderOptions();
        cancellationToken.ThrowIfCancellationRequested();

        // Every failure while reading the package is reported as DocxFormatException (Docs 2.0);
        // the contract exceptions (limits, password, cancellation) pass through unchanged.
        try
        {
            var source = PackageGuard.EnsureSeekable(input, options, cancellationToken, out var buffered);
            using var _ = buffered;

            if (Chuvadi.Internal.Crypto.EncryptedPackageReader.IsEncryptedPackage(source))
            {
                byte[] plaintext = PackageGuard.Decrypt(source, password, options, cancellationToken);
                using var ms = new MemoryStream(plaintext);
                return DocumentLoader.Load(ms, options, cancellationToken);
            }
            return DocumentLoader.Load(source, options, cancellationToken);
        }
        catch (Exception ex) when (!DocxErrors.IsContract(ex))
        {
            throw DocxErrors.Wrap(ex, DocxErrors.ReadMessage);
        }
    }

    /// <summary>All document text: paragraphs and table cells, newline-separated.</summary>
    public string GetText()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var block in _blocks)
        {
            if (block is Paragraph p) sb.AppendLine(p.GetText());
            else if (block is DocTable t)
                foreach (var row in t.Rows)
                    foreach (var cell in row.Cells)
                        sb.AppendLine(cell.GetText());
        }
        return sb.ToString();
    }

    internal void AddBlock(object block) => _blocks.Add(block);
}

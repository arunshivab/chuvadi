using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Internal.Odf;

/// <summary>
/// Builds a Docs <see cref="Document"/> from an opened OpenDocument text file: styles, page layouts and master pages
/// (sections, headers and footers), paragraphs, headings and spans, lists and outline numbering, tables, frames
/// (pictures and text boxes), notes, comments, bookmarks, links, fields (their shown text; page number and count as
/// fields), and tracked changes as Docs revisions (D-429 Q11b).
/// </summary>
internal sealed partial class OdtBuilder
{
    private const string FootnoteRef = "FootnoteReference", EndnoteRef = "EndnoteReference";

    private readonly Document _doc;
    private readonly OdfPackage _pkg;
    private readonly OdfStyleSheet _st;
    private readonly DocxReaderOptions _o;
    private readonly CancellationToken _ct;
    private readonly NestingGuard _nest;
    private readonly bool _tabsRelative = true;

    public OdtBuilder(OdfPackage pkg, DocxReaderOptions o, CancellationToken ct)
    {
        _pkg = pkg;
        _o = o;
        _ct = ct;
        _nest = new NestingGuard(o.MaxNestingDepth);
        _doc = new Document(DocumentPreset.Minimal);
        _doc.ClearCompatibilityForLoad();
        _st = new OdfStyleSheet(pkg.Styles, pkg.Content!);
        if (pkg.Settings is not null && ConfigItem(pkg.Settings, "TabsRelativeToIndent") is { } tri) _tabsRelative = tri != "false";
    }

    public Document Build()
    {
        ReadProperties();
        CreateStyles();
        ReadTrackedChangeRegions();
        var texts = OdfPackage.BodyTexts(_pkg.Content!);
        var text = texts.Count > 0 ? texts[0] : null;
        _firstMaster = FirstMasterPage(text);
        ApplyMasterPage(_doc.Section, _firstMaster);
        _currentMaster = _firstMaster;
        if (text is not null)
        {
            if (text.Element(OdfNs.Text + "tracked-changes") is { } tc && (string?)tc.Attribute(OdfNs.Text + "track-changes") == "true")
                _doc.TrackRevisions = true;
            var body = new Story(new BodySink(_doc), OdfScope.Content) { IsBody = true };
            foreach (var t in texts) ReadBlocks(t, body, null); // more than one office:text is not valid ODF, but each is read, as LibreOffice does
            FlushPendingFrames(body);
        }
        foreach (var s in _pkg.Skipped) _doc.SkippedPartsList.Add(s);
        return _doc;
    }

    private static string? ConfigItem(XElement root, string name)
    {
        foreach (var item in root.Descendants(OdfNs.Config + "config-item"))
            if ((string?)item.Attribute(OdfNs.Config + "name") == name) return item.Value.Trim();
        return null;
    }

    // ---- Document properties ----------------------------------------------------------------------

    private void ReadProperties()
    {
        var meta = _pkg.Meta?.Element(OdfNs.Office + "meta");
        if (meta is null) return;
        var p = _doc.Properties;
        p.Title = Str(meta.Element(OdfNs.Dc + "title"));
        p.Subject = Str(meta.Element(OdfNs.Dc + "subject"));
        p.Description = Str(meta.Element(OdfNs.Dc + "description"));
        p.Author = Str(meta.Element(OdfNs.Meta + "initial-creator"));
        p.LastModifiedBy = Str(meta.Element(OdfNs.Dc + "creator"));
        p.Language = Str(meta.Element(OdfNs.Dc + "language"));
        var keywords = meta.Elements(OdfNs.Meta + "keyword").Select(k => k.Value).Where(k => k.Length > 0).ToList();
        if (keywords.Count > 0) p.Keywords = string.Join(", ", keywords);
        p.Created = Date(Str(meta.Element(OdfNs.Meta + "creation-date")));
        p.Modified = Date(Str(meta.Element(OdfNs.Dc + "date")));
        p.LastPrinted = Date(Str(meta.Element(OdfNs.Meta + "print-date")));
        p.Revision = Str(meta.Element(OdfNs.Meta + "editing-cycles"));
    }

    private static string? Str(XElement? e) => e is null || e.Value.Length == 0 ? null : e.Value;

    internal static DateTime? Date(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)) return d;
        return null;
    }

    // ---- Stories and sinks ------------------------------------------------------------------------

    private interface ISink
    {
        void Add(Paragraph p);
        DocTable AddTable(int columns);
        /// <summary>A finished table built elsewhere (deleted content), added as a block.</summary>
        void AddBuilt(DocTable t);
    }

    private sealed class BodySink : ISink
    {
        private readonly Document _d;
        public BodySink(Document d) => _d = d;
        public void Add(Paragraph p) => _d.AddParagraph(p);
        public DocTable AddTable(int columns) => _d.AddTable(columns);
        public void AddBuilt(DocTable t) => _d.AddBlock(t);
    }

    private sealed class HeaderFooterSink : ISink
    {
        private readonly HeaderFooterContent _c;
        public HeaderFooterSink(HeaderFooterContent c) => _c = c;
        public void Add(Paragraph p) => _c.Add(p);
        public DocTable AddTable(int columns) => _c.AddTable(columns);
        public void AddBuilt(DocTable t) => _c.AppendTable(t);
    }

    private sealed class NoteSink : ISink
    {
        private readonly Note _n;
        public NoteSink(Note n) => _n = n;
        public void Add(Paragraph p) => _n.Paragraphs.Add(p);
        public DocTable AddTable(int columns) => _n.AddTable(columns);
        public void AddBuilt(DocTable t) => _n.AppendTable(t);
    }

    private sealed class TextBoxSink : ISink
    {
        private readonly TextBox _b;
        public TextBoxSink(TextBox b) => _b = b;
        public void Add(Paragraph p) => _b.Paragraphs.Add(p);
        public DocTable AddTable(int columns) => _b.AddTable(columns);
        public void AddBuilt(DocTable t) => _b.AppendTable(t);
    }

    private sealed class CommentSink : ISink
    {
        private readonly Comment _c;
        public CommentSink(Comment c) => _c = c;
        public void Add(Paragraph p) => _c.Paragraphs.Add(p);
        public DocTable AddTable(int columns) => _c.AddTable(columns);
        public void AddBuilt(DocTable t) => _c.AppendTable(t);
    }

    private sealed class CellSink : ISink
    {
        private readonly TableCell _cell;
        private bool _started;
        public CellSink(TableCell cell) => _cell = cell;
        private void Start() { if (!_started) { _cell.Paragraphs.Clear(); _started = true; } }
        public void Add(Paragraph p) { Start(); _cell.Paragraphs.Add(p); }
        public DocTable AddTable(int columns) { Start(); return _cell.AddTable(columns); }
        public void AddBuilt(DocTable t) { Start(); _cell.AddTable(t); }
        public bool Started => _started;
    }

    /// <summary>Collects blocks (deleted content) to be placed afterwards.</summary>
    private sealed class BufferSink : ISink
    {
        public readonly List<object> Blocks = new();
        public void Add(Paragraph p) => Blocks.Add(p);
        public DocTable AddTable(int columns) { var t = new DocTable(columns); Blocks.Add(t); return t; }
        public void AddBuilt(DocTable t) => Blocks.Add(t);
    }

    private sealed class Story
    {
        public Story(ISink sink, OdfScope scope) { Sink = sink; Scope = scope; }
        public ISink Sink;
        public readonly OdfScope Scope;
        public bool IsBody;
        public bool InNote;        // no notes inside notes
        public bool InComment;     // no comments inside comments
        public RevisionMark? Deletion;  // content of a deletion: every run and paragraph mark is deleted
        public NoteKind? NoteKind;
        public readonly List<XElement> PendingFrames = new();
        /// <summary>A table cell style's text properties: under every paragraph's own in the cell.</summary>
        public Dictionary<string, string>? CellText;

        public Story Derive(ISink sink) => new(sink, Scope) { InNote = InNote, InComment = InComment, Deletion = Deletion, NoteKind = NoteKind, CellText = CellText };
    }
}

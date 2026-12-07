using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Chuvadi.Docs.Model;
using Chuvadi.Internal.Rtf;

namespace Chuvadi.Docs.Conversion.Internal;

/// <summary>
/// Interprets RTF tokens (from the shared <see cref="RtfTokenizer"/>) into a Chuvadi.Docs document. One pass, no
/// recursion: the RTF group stack is an explicit list of states, and each story (body, note, header, footer) keeps its
/// own open paragraph and table levels. Tables are built when they end, from the cell boundaries of all their rows.
/// </summary>
internal sealed class RtfDocumentReader
{
    // ---- Group state -------------------------------------------------------------------------------

    private enum Dest
    {
        Content,        // text goes to the current story
        Skip,           // ignored (tokens still read, for \bin and depth)
        FontTable,
        ColorTable,
        StyleSheet,
        Info,
        InfoText,       // \title, \author ... inside \info
        Picture,
        FieldInstruction,
        RowProps,       // \*\nesttableprops: row definitions for a nested table
        DefaultChar,    // \*\defchp
        DefaultPara,    // \*\defpap
        ListTable,      // \listtable, \list, \listlevel
        LevelText,      // \leveltext
        ListOverrideTable,
        Shape,          // \shp, \shpinst: shape properties; only its text box and picture are read
        ShapePropName,  // \sn
        ShapePicture,   // \sv of the pib property: a \pict inside is the shape's picture
    }

    /// <summary>Character properties (group-scoped). A value type, so a run's format is cached by equality.</summary>
    private record struct CharProps(
        int Font, int AssocFont, int SizeHalf, bool Bold, bool Italic, UnderlineStyle? Underline, bool Strike, bool DoubleStrike,
        int Color, int Highlight, int Back, VerticalTextPosition? Position, int UpDownHalf, bool Hidden, bool Caps, bool SmallCaps,
        bool Outline, bool Shadow, bool Emboss, bool Imprint, int SpacingTwips, int Scale, int CharStyle, bool Rtl)
    {
        public static CharProps Default(int font) => new(font, -1, 24, false, false, null, false, false, -1, -1, -1, null, 0, false,
            false, false, false, false, false, false, 0, 100, -1, false);
    }

    private sealed class ParaProps
    {
        public ParagraphAlignment? Alignment;
        public int LeftTw, RightTw, FirstTw, BeforeTw, AfterTw, LineTw;
        public bool LineMultiple, Keep, KeepNext, PageBreakBefore, Rtl;
        public bool? Widow;
        public int Style = -1;
        public int List = -1;     // \lsN
        public int ListLevel;     // \ilvlN
        public bool InTable;
        public int Itap = 1;
        public List<TabStop> Tabs = new();
        public TabAlignment PendingTabAlign = TabAlignment.Left;
        public TabLeader PendingTabLeader = TabLeader.None;

        public ParaProps Clone()
        {
            var c = (ParaProps)MemberwiseClone();
            c.Tabs = new List<TabStop>(Tabs);
            return c;
        }

        public int Level => InTable ? Math.Max(1, Itap) : 0;
    }

    private sealed class State
    {
        public Dest Dest = Dest.Content;
        public CharProps Char;
        public ParaProps Para = new();
        public int Uc = 1;
        public string? LinkUrl, LinkAnchor;
        public Action? OnEnd;           // runs when this group closes (destination finished)
        public State Clone() => new()
        {
            Dest = Dest, Char = Char, Para = Para.Clone(), Uc = Uc, LinkUrl = LinkUrl, LinkAnchor = LinkAnchor,
        };
    }

    // ---- Stories, tables -------------------------------------------------------------------------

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

    private sealed class ListSink : ISink
    {
        private readonly HeaderFooterContent _c;
        public ListSink(HeaderFooterContent c) => _c = c;
        public void Add(Paragraph p) => _c.Add(p);
        public DocTable AddTable(int columns) => _c.AddTable(columns);
    }

    private sealed class TextBoxSink : ISink
    {
        private readonly TextBox _b;
        public TextBoxSink(TextBox b) => _b = b;
        public void Add(Paragraph p) => _b.Paragraphs.Add(p);
        public DocTable AddTable(int columns) => _b.AddTable(columns);
    }

    /// <summary>A shape being read (\shp): its frame, text box and picture.</summary>
    private sealed class ShapeFrame
    {
        public int Left, Top, Right, Bottom;
        public HorizontalAnchor HAnchor = HorizontalAnchor.Column;
        public VerticalAnchor VAnchor = VerticalAnchor.Paragraph;
        public int Wrap = 2;
        public bool Behind;
        public bool Nested;
        public TextBox? TextBox;
        public ImageSpec? Picture;
        public string? PropName;
        public Story? Owner;    // the story the shape is anchored in
    }

    private sealed class NoteSink : ISink
    {
        private readonly Note _n;
        public NoteSink(Note n) => _n = n;
        public void Add(Paragraph p) => _n.Paragraphs.Add(p);
        public DocTable AddTable(int columns) => _n.AddTable(columns);
    }

    private sealed class CellDef
    {
        public int RightTw;
        public HorizontalMerge? HMerge;
        public VerticalMerge? VMerge;
        public CellVerticalAlignment? VAlign;
        public int Shade = -1;
    }

    private sealed class RowDefs
    {
        public List<CellDef> Cells = new();
        public CellDef Pending = new();
        public int LeftTw;
        public int HeightTw;
        public bool Header;
        public bool CantSplit;
        public TableAlignment? Alignment;
    }

    private sealed class CellData
    {
        public readonly List<object> Blocks = new(); // Paragraph or TableLevel
        public bool HasContent => Blocks.Count > 0;
    }

    private sealed class RowData
    {
        public List<CellData> Cells = new();
        public RowDefs? Defs;
    }

    private sealed class TableLevel
    {
        public readonly List<RowData> Rows = new();
        public List<CellData> RowCells = new();
        public CellData Current = new();
        public RowDefs? Defs;
    }

    private sealed class Story
    {
        public ISink? Sink;
        public Paragraph? Para;
        public readonly List<TableLevel> Levels = new();
        public NoteKind? NoteKind;      // a footnote or endnote story
        public bool NoteMarkPending;    // the note's own mark (\chftn) has not been written yet
        public TextFormat? ReferenceFormat;
    }

    private sealed class FieldFrame
    {
        public readonly StringBuilder Instruction = new();
        public int InstructionDepth = -1;
    }

    private sealed class FontEntry
    {
        public string Name = "";
        public int Charset = -1;
        public int CodePage = -1; // \cpgN
    }

    private sealed class StyleEntry
    {
        public string Name = "";
        public bool IsCharacter;
        public CharProps Char;
        public ParaProps Para = new();
        public string? DocsId;
    }

    // ---- Fields -----------------------------------------------------------------------------------

    private readonly byte[] _input;
    private readonly Document _doc;
    private readonly RtfImportOptions _o;
    private readonly CancellationToken _ct;
    private readonly bool _isTarget;
    private RtfTokenizer _t = null!;

    public readonly List<string> Warnings = new();
    public readonly List<string> Blocked = new();
    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);

    private readonly List<State> _stack = new();
    private State _s = new();
    private Story _story = null!;
    private readonly Stack<Story> _stories = new();
    private readonly List<FieldFrame> _fields = new();
    private readonly List<ShapeFrame> _shapes = new();

    // Lists: \listtable definitions by \listid, \listoverridetable entries by \ls.
    private sealed class RtfList
    {
        public readonly List<NumberingLevel> Levels = new();
        public int Id;
        public NumberingDefinition? Definition;
    }
    private readonly Dictionary<int, RtfList> _lists = new();
    private readonly Dictionary<int, int> _overrides = new();       // ls -> listid
    private readonly Dictionary<int, ListInstance?> _instances = new();
    private RtfList? _listBuilding;
    private NumberingLevel? _levelBuilding;
    private readonly List<int> _levelText = new();                  // units: >= 0 a placeholder level, < 0 a literal char (-1 - c)
    private int _overrideList = -1, _overrideLs = -1;
    // A \listtext label waits until the paragraph shows whether it has a real list (then the label is Word's own).
    private List<Action<Paragraph>>? _capture, _pendingLabel;

    private readonly Dictionary<int, FontEntry> _fonts = new();
    private readonly List<string?> _colors = new();
    private int _red = -1, _green = -1, _blue = -1;
    private readonly Dictionary<int, StyleEntry> _paraStyles = new();
    private readonly Dictionary<int, StyleEntry> _charStyles = new();
    private bool _styleEntryOpen;
    private FontEntry? _fontBuilding;
    private int _fontBuildingId = -1;
    private int _styleBuildingId = -1;
    private readonly StringBuilder _nameText = new();

    private int _defaultFont;
    private int _ansiCodePage;
    private CharProps _defaultChar;
    private ParaProps _defaultPara = new();

    // Pending text: bytes (in a code page) and decoded characters (in one format).
    private readonly List<byte> _bytes = new();
    private int _bytesCodePage;
    private readonly StringBuilder _chars = new();
    private CharProps _charsFormat;
    private string? _charsLink, _charsAnchor;
    private int _skipUnits;
    private bool _groupStart;
    private bool _starred;

    // Pictures.
    private readonly List<byte> _pict = new();
    private int _pictNibble = -1;
    private bool _pictTooLarge;
    private string? _pictType;
    private int _picW, _picH, _picWGoal, _picHGoal, _picScaleX = 100, _picScaleY = 100;

    // Row definitions being read (\trowd ... \cellx), and the level they are for.
    private RowDefs? _defs;

    private readonly Dictionary<(CharProps, string?), TextFormat> _formatCache = new();
    private readonly Dictionary<int, Encoding?> _encodings = new();
    private long _paragraphs, _runs, _cells;
    private bool _cellsCapped;
    private readonly StringBuilder _info = new();

    public RtfDocumentReader(byte[] input, Document doc, RtfImportOptions options, CancellationToken ct, bool isTarget)
    {
        _input = input;
        _doc = doc;
        _o = options;
        _ct = ct;
        _isTarget = isTarget;
        _ansiCodePage = options.DefaultCodePage;
    }

    // ---- Main loop ----------------------------------------------------------------------------------

    public void Read()
    {
        int start = 0;
        while (start < _input.Length && _input[start] is (byte)' ' or (byte)'\r' or (byte)'\n' or (byte)'\t') start++;
        if (!RtfTokenizer.IsRtf(_input.AsSpan(start)))
            throw new RtfFormatException(RtfError.UnbalancedGroupEnd, "the input does not start with {\\rtf", 0);

        _t = new RtfTokenizer(_input.AsMemory(start), new RtfLimits
        {
            MaxInputBytes = null,
            MaxGroupDepth = _o.MaxGroupDepth,
            MaxTokens = _o.MaxTokens,
            MaxBinaryBytes = _o.MaxImageBytes,
        }, _ct);

        _defaultChar = CharProps.Default(0);
        _s.Char = _defaultChar;
        _story = new Story { Sink = new BodySink(_doc) };

        while (_t.Read())
        {
            switch (_t.Kind)
            {
                case RtfTokenKind.GroupStart:
                    DecodeBytes();
                    _stack.Add(_s);
                    _s = _s.Clone();
                    _groupStart = true;
                    _starred = false;
                    continue;
                case RtfTokenKind.GroupEnd:
                    DecodeBytes();
                    EndGroup();
                    break;
                case RtfTokenKind.ControlWord:
                    ControlWord();
                    break;
                case RtfTokenKind.ControlSymbol:
                    if (_t.Symbol == '*' && _groupStart) { _starred = true; continue; }
                    ControlSymbol();
                    break;
                case RtfTokenKind.HexByte:
                    if (Skipping()) break;
                    if (_s.Dest == Dest.LevelText) { _levelText.Add(_t.HexValue < 10 ? _t.HexValue : LevelByte(_t.HexValue)); break; }
                    Byte(_t.HexValue);
                    break;
                case RtfTokenKind.Text:
                    Text(_t.Data.Span);
                    break;
                case RtfTokenKind.Binary:
                    if (_skipUnits > 0) { _skipUnits--; break; }
                    if (_s.Dest == Dest.Picture) AddPictureBytes(_t.Data.Span);
                    break;
            }
            _groupStart = false;
            _starred = false;
        }

        DecodeBytes();
        // Groups left open (Word reads such files): close them in order.
        while (_stack.Count > 0) EndGroup();
        FlushRun();
        // The body's last paragraph and any open tables.
        EndStory(_story, finalParagraph: true);
        if (_t.EndedInsideGroup) Warn("The RTF ended before all its groups closed; the content read so far is kept.");
    }

    private void EndGroup()
    {
        var ending = _s;
        // Pending text keeps its own format, so a plain group end needs no flush (adjacent groups with the same
        // format make one run); a destination ending, or a story change, does.
        if (ending.OnEnd is not null || _stack.Count <= 1 || _stack[^1].Dest != ending.Dest) FlushRun();
        ending.OnEnd?.Invoke();
        // The document group closes: its last paragraph (often with no \par) ends with the formatting in force.
        if (_stack.Count == 1 && _stories.Count == 0) EndStory(_story, finalParagraph: true);
        if (_stack.Count == 0) return;
        _s = _stack[^1];
        _stack.RemoveAt(_stack.Count - 1);
        _skipUnits = 0;
    }

    private bool Skipping()
    {
        if (_skipUnits > 0) { _skipUnits--; return true; }
        return false;
    }

    // ---- Text ---------------------------------------------------------------------------------------

    private void Text(ReadOnlySpan<byte> data)
    {
        foreach (byte b in data)
        {
            if (_skipUnits > 0) { _skipUnits--; continue; }
            Byte(b);
        }
    }

    private void Byte(byte b)
    {
        switch (_s.Dest)
        {
            case Dest.Content:
                if (b == 0x09) { DecodeBytes(); Tab(); return; }
                int cp = CurrentCodePage(out bool symbol);
                if (symbol) { DecodeBytes(); Symbol(b); return; }
                if (cp != _bytesCodePage && _bytes.Count > 0) DecodeBytes();
                _bytesCodePage = cp;
                _bytes.Add(b);
                return;
            case Dest.ShapePropName:
                _nameText.Append((char)b);
                return;
            case Dest.LevelText:
                _levelText.Add(LevelByte(b));
                return;
            case Dest.FontTable:
            case Dest.StyleSheet:
            case Dest.InfoText:
                if (b == (byte)';' && _s.Dest != Dest.InfoText) { EndTableEntryName(); return; }
                _bytes.Add(b);
                _bytesCodePage = _s.Dest == Dest.FontTable && _fontBuilding is { } f ? FontCodePage(f) : _ansiCodePage;
                return;
            case Dest.ColorTable:
                if (b == (byte)';') EndColor();
                return;
            case Dest.Picture:
                PictureHex(b);
                return;
            case Dest.FieldInstruction:
                if (_fields.Count > 0) _fields[^1].Instruction.Append((char)b);
                return;
            default:
                return;
        }
    }

    /// <summary>Decodes the pending bytes into characters, in the code page they were written in.</summary>
    private void DecodeBytes()
    {
        if (_bytes.Count == 0) return;
        var enc = EncodingFor(_bytesCodePage);
        var arr = _bytes.ToArray();
        _bytes.Clear();
        string text = enc.GetString(arr);
        switch (_s.Dest)
        {
            case Dest.Content: AppendChars(text); break;
            case Dest.FontTable:
            case Dest.StyleSheet:
            case Dest.InfoText: _nameText.Append(text); break;
        }
    }

    private void AppendChars(string text)
    {
        if (text.Length == 0) return;
        if (_chars.Length > 0 && (_charsFormat != _s.Char || _charsLink != _s.LinkUrl || _charsAnchor != _s.LinkAnchor)) FlushRun();
        if (_chars.Length == 0)
        {
            _charsFormat = _s.Char;
            _charsLink = _s.LinkUrl;
            _charsAnchor = _s.LinkAnchor;
        }
        _chars.Append(text);
    }

    private void AppendChar(char c)
    {
        DecodeBytes();
        if (_s.Dest == Dest.Content) AppendChars(c.ToString());
        else if (_s.Dest is Dest.FontTable or Dest.StyleSheet or Dest.InfoText) _nameText.Append(c);
        else if (_s.Dest == Dest.FieldInstruction && _fields.Count > 0) _fields[^1].Instruction.Append(c);
    }

    private int CurrentCodePage(out bool symbol)
    {
        symbol = false;
        if (_fonts.TryGetValue(_s.Char.Font, out var f))
        {
            if (f.Charset == 2) { symbol = true; return _ansiCodePage; }
            return FontCodePage(f);
        }
        return _ansiCodePage;
    }

    private int FontCodePage(FontEntry f)
    {
        if (f.CodePage > 0) return f.CodePage;
        // ANSI_CHARSET (0) means the system's ANSI code page, which \ansicpg declares (1252 only on Western systems).
        if (f.Charset is 0 or 1) return _ansiCodePage;
        if (f.Charset >= 0 && RtfCharsets.ToCodePage(f.Charset) is int cp) return cp;
        return _ansiCodePage;
    }

    private Encoding EncodingFor(int codePage)
    {
        if (!_encodings.TryGetValue(codePage, out var enc))
        {
            enc = codePage switch
            {
                65001 => new UTF8Encoding(false),
                1200 => Encoding.Unicode,
                20127 => Encoding.ASCII,
                28591 => Encoding.Latin1,
                _ => CodePagesEncodingProvider.Instance.GetEncoding(codePage),
            };
            if (enc is null)
            {
                Warn("Code page " + codePage.ToString(CultureInfo.InvariantCulture) + " is not available; its text was read as code page " + _o.DefaultCodePage.ToString(CultureInfo.InvariantCulture) + ".");
                enc = CodePagesEncodingProvider.Instance.GetEncoding(_o.DefaultCodePage) ?? Encoding.Latin1;
            }
            _encodings[codePage] = enc;
        }
        return enc!;
    }

    // ---- Runs and paragraphs ----------------------------------------------------------------------

    private Paragraph Para()
    {
        if (_story.Para is { } p) return p;
        EnsureNote(_story);
        CountParagraph();
        p = new Paragraph();
        _story.Para = p;
        if (_pendingLabel is { } label)
        {
            _pendingLabel = null;
            // A real list (\ls) numbers the paragraph itself; otherwise the label is kept as text.
            if (ListFor(_s.Para) is null)
                foreach (var write in label)
                {
                    CountRun();
                    write(p);
                }
        }
        return p;
    }

    private void CountParagraph()
    {
        if (++_paragraphs > _o.MaxParagraphs)
            throw new DocxLimitExceededException(nameof(RtfImportOptions.MaxParagraphs), _o.MaxParagraphs.Value, _paragraphs, "the RTF makes more paragraphs than allowed.");
    }

    private void CountRun()
    {
        if (++_runs > _o.MaxRuns)
            throw new DocxLimitExceededException(nameof(RtfImportOptions.MaxRuns), _o.MaxRuns.Value, _runs, "the RTF makes more runs than allowed.");
    }

    private void FlushRun()
    {
        DecodeBytesIfContent();
        if (_chars.Length == 0) return;
        string raw = _chars.ToString();
        _chars.Clear();
        string text = TextSanitize.ValidXml(raw);
        if (text.Length != raw.Length) Warn("Characters a Word document cannot hold (control characters, unpaired surrogates) were left out of the text.");
        if (text.Length == 0) return;
        if (_capture is not null) { var cf = Format(_charsFormat); _capture.Add(q => q.Text(text, cf)); return; }
        var p = Para();
        CountRun();
        var fmt = Format(_charsFormat);
        if (_charsLink is { } url) p.Hyperlink(text, url, fmt);
        else if (_charsAnchor is { } anchor) p.InternalLink(text, anchor, fmt);
        else if (CharStyleId(_charsFormat) is { } cs) p.StyledText(text, cs, fmt);
        else p.Text(text, fmt);
    }

    private void DecodeBytesIfContent()
    {
        if (_bytes.Count > 0 && _s.Dest == Dest.Content) DecodeBytes();
    }

    private string? CharStyleId(CharProps c) =>
        c.CharStyle >= 0 && _charStyles.TryGetValue(c.CharStyle, out var st) ? st.DocsId : null;

    private TextFormat Format(CharProps c)
    {
        string? fontName = _fonts.TryGetValue(c.Font, out var f) && f.Name.Length > 0 ? f.Name : null;
        if (_formatCache.TryGetValue((c, fontName), out var cached)) return cached;
        string? csFont = c.AssocFont >= 0 && _fonts.TryGetValue(c.AssocFont, out var af) && af.Name.Length > 0 ? af.Name : fontName;
        string? highlight = null, shade = null;
        if (c.Highlight > 0 && Color(c.Highlight) is { } hc) { highlight = HighlightName(hc); if (highlight is null) shade = hc; }
        if (c.Back > 0 && Color(c.Back) is { } bc) shade = bc;
        var fmt = new TextFormat
        {
            Bold = c.Bold,
            Italic = c.Italic,
            Underline = c.Underline == UnderlineStyle.Single,
            UnderlineStyle = c.Underline is { } u && u != UnderlineStyle.Single ? u : null,
            Strikethrough = c.Strike,
            DoubleStrikethrough = c.DoubleStrike ? true : null,
            SizePt = c.SizeHalf / 2.0,
            AsciiFont = fontName,
            HighAnsiFont = fontName,
            EastAsiaFont = fontName,
            ComplexScriptFont = csFont,
            ColorHex = c.Color > 0 ? Color(c.Color) : null,
            Highlight = highlight,
            ShadingHex = shade,
            VerticalPosition = c.Position,
            BaselineShiftPt = c.UpDownHalf != 0 ? c.UpDownHalf / 2.0 : null,
            Hidden = c.Hidden ? true : null,
            Caps = c.Caps ? true : null,
            SmallCaps = c.SmallCaps ? true : null,
            Outline = c.Outline ? true : null,
            Shadow = c.Shadow ? true : null,
            Emboss = c.Emboss ? true : null,
            Imprint = c.Imprint ? true : null,
            CharacterSpacingPt = c.SpacingTwips != 0 ? c.SpacingTwips / 20.0 : null,
            HorizontalScalePercent = c.Scale != 100 ? c.Scale : null,
            RightToLeft = c.Rtl ? true : null,
        };
        _formatCache[(c, fontName)] = fmt;
        return fmt;
    }

    private string? Color(int index) => index >= 0 && index < _colors.Count ? _colors[index] : null;

    private static string? HighlightName(string hex) => hex.ToUpperInvariant() switch
    {
        "FFFF00" => "yellow",
        "00FF00" => "green",
        "00FFFF" => "cyan",
        "FF00FF" => "magenta",
        "0000FF" => "blue",
        "FF0000" => "red",
        "000080" => "darkBlue",
        "008080" => "darkCyan",
        "008000" => "darkGreen",
        "800080" => "darkMagenta",
        "800000" => "darkRed",
        "808000" => "darkYellow",
        "808080" => "darkGray",
        "C0C0C0" => "lightGray",
        "000000" => "black",
        "FFFFFF" => "white",
        _ => null,
    };

    private void Tab()
    {
        if (_s.Dest != Dest.Content) return;
        FlushRun();
        if (_capture is not null) { var tf = Format(_s.Char); _capture.Add(q => q.Tab(tf)); return; }
        CountRun();
        Para().Tab(Format(_s.Char));
    }

    private void Break(BreakType type)
    {
        if (_s.Dest != Dest.Content) return;
        FlushRun();
        CountRun();
        Para().Break(type, Format(_s.Char));
    }

    private void Symbol(byte b)
    {
        FlushRun();
        string font = _fonts.TryGetValue(_s.Char.Font, out var f) && f.Name.Length > 0 ? f.Name : "Symbol";
        var sf = Format(_s.Char);
        if (_capture is not null) { _capture.Add(q => q.Symbol(font, (char)(0xF000 + b), sf)); return; }
        CountRun();
        Para().Symbol(font, (char)(0xF000 + b), sf);
    }

    /// <summary>Ends the paragraph (\par, \cell's paragraph, or a story's last): applies the paragraph properties and routes it.</summary>
    private void EndParagraph(bool force)
    {
        FlushRun();
        if (_story.Para is null && !force) return;
        var p = Para();
        _story.Para = null;
        ApplyParagraphFormat(p, _s.Para);
        Route(p, _s.Para.Level);
    }

    private void ApplyParagraphFormat(Paragraph p, ParaProps pp, bool styles = true)
    {
        if (!styles) { }
        else if (pp.Style >= 0 && _paraStyles.TryGetValue(pp.Style, out var st) && st.DocsId is { } id)
        {
            if (BuiltIn(id) is { } builtIn) p.Style = builtIn;
            else p.StyleId = id;
        }
        else if (_story.NoteKind is { } nk) p.StyleId = nk == NoteKind.Footnote ? "FootnoteText" : "EndnoteText";

        var f = p.Format;
        f.Alignment = pp.Alignment;
        f.IndentLeftPt = pp.LeftTw != 0 ? pp.LeftTw / 20.0 : null;
        f.IndentRightPt = pp.RightTw != 0 ? pp.RightTw / 20.0 : null;
        if (pp.FirstTw > 0) f.FirstLineIndentPt = pp.FirstTw / 20.0;
        else if (pp.FirstTw < 0) f.HangingIndentPt = -pp.FirstTw / 20.0;
        // RTF's defaults are 0 pt before and after and single lines: written explicitly, so the paragraph looks the
        // same whatever the document's own defaults are.
        f.SpaceBeforePt = pp.BeforeTw / 20.0;
        f.SpaceAfterPt = pp.AfterTw / 20.0;
        if (pp.LineTw == 0) f.LineSpacing = LineSpacing.Single;
        else if (pp.LineMultiple) f.LineSpacing = LineSpacing.Multiple(Math.Abs(pp.LineTw) / 240.0);
        else if (pp.LineTw > 0) f.LineSpacing = LineSpacing.AtLeast(pp.LineTw / 20.0);
        else f.LineSpacing = LineSpacing.Exactly(-pp.LineTw / 20.0);
        if (pp.Keep) f.KeepLinesTogether = true;
        if (pp.KeepNext) f.KeepWithNext = true;
        if (pp.PageBreakBefore) f.StartOnNewPage = true;
        if (pp.Widow is bool w) f.WidowControl = w;
        if (pp.Rtl) f.RightToLeft = true;
        foreach (var tab in pp.Tabs) f.TabStops.Add(tab);
        if (styles && ListFor(pp) is { } list) p.SetList(list, pp.ListLevel);
    }

    private static ParagraphStyle? BuiltIn(string id) => id switch
    {
        "Normal" => ParagraphStyle.Normal,
        "Title" => ParagraphStyle.Title,
        "Heading1" => ParagraphStyle.Heading1,
        "Heading2" => ParagraphStyle.Heading2,
        "Heading3" => ParagraphStyle.Heading3,
        "Heading4" => ParagraphStyle.Heading4,
        "Heading5" => ParagraphStyle.Heading5,
        "Heading6" => ParagraphStyle.Heading6,
        "Heading7" => ParagraphStyle.Heading7,
        "Heading8" => ParagraphStyle.Heading8,
        "Heading9" => ParagraphStyle.Heading9,
        "Quote" => ParagraphStyle.Quote,
        "ListParagraph" => ParagraphStyle.ListParagraph,
        _ => null,
    };

    // ---- Tables -------------------------------------------------------------------------------------

    private int EffectiveLevel(int level)
    {
        if (level > _o.MaxTableNesting)
        {
            Warn("Tables nested deeper than " + _o.MaxTableNesting.ToString(CultureInfo.InvariantCulture) + " levels were kept as paragraphs of the table above.");
            return _o.MaxTableNesting;
        }
        return level;
    }

    /// <summary>Puts a finished paragraph where its table level says: the story, or the open cell of that level.</summary>
    private void Route(Paragraph p, int level)
    {
        level = EffectiveLevel(level);
        SetDepth(level);
        if (level == 0) { EnsureNote(_story); _story.Sink!.Add(p); }
        else _story.Levels[level - 1].Current.Blocks.Add(p);
    }

    /// <summary>Opens or closes table levels so exactly <paramref name="level"/> are open.</summary>
    private void SetDepth(int level)
    {
        while (_story.Levels.Count > level) CloseLevel();
        while (_story.Levels.Count < level) _story.Levels.Add(new TableLevel());
    }

    private void Cell(bool nested)
    {
        if (_s.Dest != Dest.Content) return;
        FlushRun();
        int level = nested ? EffectiveLevel(Math.Max(2, _s.Para.Level)) : 1;
        if (nested && level < 2)
        {
            // Nesting cut by MaxTableNesting: the nested cell's paragraph stays a paragraph of the cell above.
            EndParagraph(force: false);
            return;
        }
        // The cell's last paragraph is ended by \cell.
        if (_story.Para is not null)
        {
            var p = _story.Para;
            _story.Para = null;
            ApplyParagraphFormat(p, _s.Para);
            SetDepth(level);
            _story.Levels[level - 1].Current.Blocks.Add(p);
        }
        else SetDepth(level);
        var t = _story.Levels[level - 1];
        t.RowCells.Add(t.Current);
        t.Current = new CellData();
    }

    private void Row(bool nested)
    {
        if (_s.Dest is not (Dest.Content or Dest.RowProps)) return;
        FlushRun();
        int level;
        if (nested)
        {
            level = _story.Levels.Count;
            if (level < 2) return; // nesting cut, or a stray \nestrow
        }
        else level = 1;
        if (_story.Levels.Count < level) SetDepth(level);
        while (_story.Levels.Count > level) CloseLevel();
        var t = _story.Levels[level - 1];
        if (t.Current.HasContent) { t.RowCells.Add(t.Current); t.Current = new CellData(); }
        var defs = nested ? t.Defs : _topDefs;
        if (t.RowCells.Count == 0) return;
        if (!ReserveCells(t.RowCells.Count)) { t.RowCells = new List<CellData>(); return; }
        t.Rows.Add(new RowData { Cells = t.RowCells, Defs = defs });
        t.RowCells = new List<CellData>();
    }

    private bool ReserveCells(int n)
    {
        if (_cells + n > _o.MaxTableCells)
        {
            if (!_cellsCapped) Warn("The import reached " + _o.MaxTableCells.ToString(CultureInfo.InvariantCulture) + " table cells (MaxTableCells); further rows were left out.");
            _cellsCapped = true;
            return false;
        }
        _cells += n;
        return true;
    }

    /// <summary>Closes the deepest open table level: builds its table into the level above (a cell) or the story.</summary>
    private void CloseLevel()
    {
        var level = _story.Levels[^1];
        _story.Levels.RemoveAt(_story.Levels.Count - 1);
        // Content after the last \row (no \row at all, or a cell left open) still forms a row.
        if (level.Current.HasContent) { level.RowCells.Add(level.Current); level.Current = new CellData(); }
        if (level.RowCells.Count > 0 && ReserveCells(level.RowCells.Count))
            level.Rows.Add(new RowData { Cells = level.RowCells, Defs = _story.Levels.Count == 0 ? _topDefs : level.Defs });
        if (level.Rows.Count == 0) return;
        if (_story.Levels.Count == 0) { EnsureNote(_story); BuildTable(level, _story.Sink!.AddTable); }
        else _story.Levels[^1].Current.Blocks.Add(level);
    }

    private void BuildTable(TableLevel level, Func<int, DocTable> add)
    {
        // The grid: every row's cell edges, in twips from the row's left edge.
        var edges = new SortedSet<int>();
        var rowEdges = new List<int[]>(level.Rows.Count);
        foreach (var row in level.Rows)
        {
            var defs = row.Defs;
            int n = row.Cells.Count;
            var e = new int[n + 1];
            e[0] = defs?.LeftTw ?? 0;
            for (int i = 0; i < n; i++)
            {
                int right = defs is not null && i < defs.Cells.Count ? defs.Cells[i].RightTw : 0;
                if (right <= e[i]) right = e[i] + (i > 0 ? Math.Max(1, e[i] - e[i - 1]) : 1440);
                e[i + 1] = right;
            }
            rowEdges.Add(e);
            foreach (var x in e) edges.Add(x);
        }
        var grid = new List<int>(edges);
        int columns = grid.Count - 1;
        bool uniform = columns < 1 || columns > DocBuilder.MaxColumns;
        if (uniform)
        {
            columns = 1;
            foreach (var row in level.Rows) columns = Math.Max(columns, row.Cells.Count);
            if (columns > DocBuilder.MaxColumns)
            {
                Warn("A table has " + columns.ToString(CultureInfo.InvariantCulture) + " columns, more than Word's " + DocBuilder.MaxColumns.ToString(CultureInfo.InvariantCulture) + "; the cells after column " + DocBuilder.MaxColumns.ToString(CultureInfo.InvariantCulture) + " were left out.");
                columns = DocBuilder.MaxColumns;
            }
        }
        var table = add(columns);
        if (!uniform)
        {
            var widths = new double[columns];
            for (int i = 0; i < columns; i++) widths[i] = (grid[i + 1] - grid[i]) / 20.0;
            table.ColumnWidthsPt = widths;
        }

        for (int r = 0; r < level.Rows.Count; r++)
        {
            var row = level.Rows[r];
            var defs = row.Defs;
            var tr = table.AddRow();
            if (defs is not null)
            {
                tr.IsHeader = defs.Header;
                if (defs.HeightTw != 0)
                {
                    tr.HeightPt = Math.Abs(defs.HeightTw) / 20.0;
                    tr.HeightRule = defs.HeightTw > 0 ? RowHeightRule.AtLeast : RowHeightRule.Exact;
                }
                if (defs.CantSplit) tr.CantSplit = true;
                if (defs.Alignment is { } ta) tr.Alignment = ta;
            }
            var e = rowEdges[r];
            int lastEnd = 0;
            for (int c = 0; c < row.Cells.Count; c++)
            {
                int start, span;
                if (uniform) { start = c; span = 1; if (start >= columns) break; }
                else
                {
                    start = grid.BinarySearch(e[c]);
                    int end = grid.BinarySearch(e[c + 1]);
                    span = Math.Max(1, end - start);
                }
                if (start < lastEnd) start = lastEnd; // overlapping edges: keep the cells in order
                if (start >= columns) break;
                span = Math.Min(span, columns - start);
                if (c == 0 && start > 0) tr.GridBefore = start;
                var cell = tr.Cells[start];
                cell.ColumnSpan = span;
                lastEnd = start + span;
                if (defs is not null && c < defs.Cells.Count)
                {
                    var cd = defs.Cells[c];
                    cell.HorizontalMerge = cd.HMerge;
                    cell.VerticalMerge = cd.VMerge;
                    cell.VerticalAlignment = cd.VAlign;
                    if (cd.Shade > 0 && Color(cd.Shade) is { } hex) cell.ShadeHex = hex;
                }
                if (row.Cells[c].Blocks.Count > 0) cell.Paragraphs.Clear(); // a new row's cells start with an empty paragraph
                foreach (var block in row.Cells[c].Blocks)
                {
                    if (block is Paragraph p) cell.Paragraphs.Add(p);
                    else if (block is TableLevel nested) BuildTable(nested, cols => cell.AddTable(cols));
                }
            }
            if (lastEnd < columns) tr.GridAfter = columns - lastEnd;
        }
    }

    /// <summary>Ends a story: its open paragraph and all its open table levels.</summary>
    private void EndStory(Story story, bool finalParagraph)
    {
        var saved = _story;
        _story = story;
        FlushRun();
        if (story.Para is not null) EndParagraph(force: true);
        while (story.Levels.Count > 0) CloseLevel();
        _story = saved;
    }

    // ---- Control words --------------------------------------------------------------------------

    private void ControlSymbol()
    {
        char c = _t.Symbol;
        if (_s.Dest == Dest.Skip) return;
        _skipUnits = 0;
        switch (c)
        {
            case '{': case '}': case '\\': AppendCharOrByte((byte)c); break;
            case '~': AppendChar(' '); break;
            case '-': AppendChar('\u00AD'); break;
            case '_': AppendChar('\u2011'); break;
            case '\n': if (_s.Dest == Dest.Content) EndParagraph(force: true); break;
            case '\t': Tab(); break;
            default: break; // \: \| and others: no text
        }
    }

    private void AppendCharOrByte(byte b)
    {
        if (_s.Dest is Dest.Content or Dest.FontTable or Dest.StyleSheet or Dest.InfoText) Byte(b);
        else if (_s.Dest == Dest.FieldInstruction && _fields.Count > 0) _fields[^1].Instruction.Append((char)b);
    }

    private void ControlWord()
    {
        string w = _t.Name;
        int n = _t.Parameter;
        bool has = _t.HasParameter;
        bool first = _groupStart;

        if (_s.Dest == Dest.Skip) return;

        // A destination: the first word of a group.
        if (first && Destination(w, n, has)) return;
        if (first && _starred)
        {
            // An unknown optional destination: skip it whole.
            SkipCurrentGroup();
            return;
        }

        // A \u fallback is the next bytes only (text or \'hh); a control word ends it.
        _skipUnits = 0;
        if (w != "u") DecodeBytes();

        switch (_s.Dest)
        {
            case Dest.Shape: ShapeWord(w, n); return;
            case Dest.ListTable: ListWord(w, n, has); return;
            case Dest.ListOverrideTable: OverrideWord(w, n); return;
            case Dest.LevelText:
                if (w == "u") { int c = UnicodeChar(n); _levelText.Add(c < 10 ? c : LevelChar((char)c)); _skipUnits = _s.Uc; }
                return;
            case Dest.ShapePropName: case Dest.ShapePicture: return;
            case Dest.FontTable: FontWord(w, n, has); return;
            case Dest.ColorTable: ColorWord(w, n); return;
            case Dest.Picture: PictureWord(w, n, has); return;
            case Dest.FieldInstruction:
                if (w == "u") { _fields[^1].Instruction.Append(UnicodeChar(n)); _skipUnits = _s.Uc; }
                return;
            case Dest.Info: return;
            case Dest.InfoText:
                if (w == "u") { _nameText.Append(UnicodeChar(n)); _skipUnits = _s.Uc; }
                return;
        }

        if (CharWord(w, n, has)) return;
        if (ParaWord(w, n, has)) return;
        if (TableWord(w, n, has)) return;
        if (_s.Dest == Dest.StyleSheet)
        {
            if (w == "u") { _nameText.Append(UnicodeChar(n)); _skipUnits = _s.Uc; }
            return;
        }
        if (_s.Dest is Dest.DefaultChar or Dest.DefaultPara or Dest.RowProps) return;

        switch (w)
        {
            case "par": EndParagraph(force: true); return;
            case "line": Break(BreakType.Line); return;
            case "page": Break(BreakType.Page); return;
            case "column": Break(BreakType.Column); return;
            case "tab": Tab(); return;
            case "u": AppendChar(UnicodeChar(n)); _skipUnits = _s.Uc; return;
            case "uc": _s.Uc = Range(n, 0, int.MaxValue, "bytes"); return;
            case "emdash": AppendChar('—'); return;
            case "endash": AppendChar('–'); return;
            case "emspace": AppendChar(' '); return;
            case "enspace": AppendChar(' '); return;
            case "qmspace": AppendChar(' '); return;
            case "bullet": AppendChar('•'); return;
            case "lquote": AppendChar('‘'); return;
            case "rquote": AppendChar('’'); return;
            case "ldblquote": AppendChar('“'); return;
            case "rdblquote": AppendChar('”'); return;
            case "zwj": AppendChar('‍'); return;
            case "zwnj": AppendChar('‌'); return;
            case "zwbo": AppendChar('\u200B'); return;
            case "ltrmark": AppendChar('‎'); return;
            case "rtlmark": AppendChar('‏'); return;
            case "chftn":
                if (_story.NoteKind is { } kind && _story.NoteMarkPending)
                {
                    FlushRun();
                    CountRun();
                    Para().NoteMark(kind);
                    _story.NoteMarkPending = false;
                }
                return;
            case "sect": SectionBreak(); return;
            case "sectd": return;
            case "ftnalt": if (_story.NoteKind is not null && _story.Sink is null) _story.NoteKind = NoteKind.Endnote; return;
            case "sbknone": SectionStartIs(SectionStart.Continuous); return;
            case "sbkcol": SectionStartIs(SectionStart.NextColumn); return;
            case "sbkpage": SectionStartIs(SectionStart.NextPage); return;
            case "sbkeven": SectionStartIs(SectionStart.EvenPage); return;
            case "sbkodd": SectionStartIs(SectionStart.OddPage); return;
            case "ansi": case "mac": case "pc": case "pca":
                if (RtfCharsets.FromCharacterSetWord(w) is int cp && !_ansiExplicit) _ansiCodePage = cp;
                return;
            case "ansicpg": if (n > 0) { _ansiCodePage = n; _ansiExplicit = true; } return;
            case "deff": _defaultFont = n; _defaultChar = _defaultChar with { Font = n }; if (_stack.Count <= 1) _s.Char = _s.Char with { Font = n }; return;
            case "paperw": PageWidth(Range(n, 1, MaxTwips, "twips; Word's pages go up to 22 inches"), document: true); return;
            case "paperh": PageHeight(Range(n, 1, MaxTwips, "twips; Word's pages go up to 22 inches"), document: true); return;
            case "pgwsxn": PageWidth(Range(n, 1, MaxTwips, "twips; Word's pages go up to 22 inches"), document: false); return;
            case "pghsxn": PageHeight(Range(n, 1, MaxTwips, "twips; Word's pages go up to 22 inches"), document: false); return;
            case "margl": case "marglsxn": { double v = TwPos(n) / 20.0; Margin(m => m.LeftMarginPt = v); }; return;
            case "margr": case "margrsxn": { double v = TwPos(n) / 20.0; Margin(m => m.RightMarginPt = v); }; return;
            case "margt": case "margtsxn": { double v = Tw(n) / 20.0; Margin(m => m.TopMarginPt = v); }; return;
            case "margb": case "margbsxn": { double v = Tw(n) / 20.0; Margin(m => m.BottomMarginPt = v); }; return;
            case "headery": { double v = TwPos(n) / 20.0; Margin(m => m.HeaderDistancePt = v); }; return;
            case "footery": { double v = TwPos(n) / 20.0; Margin(m => m.FooterDistancePt = v); }; return;
            case "landscape": case "lndscpsxn":
                if (_o.ImportPageSetup && !_isTarget) _doc.Section.Page.Orientation = PageOrientation.Landscape;
                return;
            case "titlepg": if (!_isTarget) _doc.Section.TitlePage = true; return;
        }
    }

    private bool _ansiExplicit;

    private static char UnicodeChar(int n) => (char)(n < 0 ? n + 65536 : n);

    /// <summary>
    /// A measurement in twips within Word's range, 22 inches (31,680 twips) either way. A number outside it is refused
    /// (D-434 Q-RTF1): nothing is clamped, so the document never holds a value the file didn't say.
    /// </summary>
    private int Tw(int n) => Range(n, -MaxTwips, MaxTwips, "twips; Word's measurements go up to 22 inches either way");

    /// <summary>As <see cref="Tw"/>, for measurements that can't be negative.</summary>
    private int TwPos(int n) => Range(n, 0, MaxTwips, "twips; Word's measurements go up to 22 inches");

    private const int MaxTwips = 31680;

    /// <summary>
    /// The current control word's parameter, refused with <see cref="RtfError.InvalidParameter"/> (a
    /// <c>DocxFormatException</c> at the public API, naming the word, the number, the range and the byte offset) when it is
    /// outside [<paramref name="min"/>, <paramref name="max"/>].
    /// </summary>
    private int Range(int n, int min, int max, string unit)
    {
        if (n < min || n > max)
            throw new RtfFormatException(RtfError.InvalidParameter,
                "\\" + _t.Name + n.ToString(CultureInfo.InvariantCulture) + " is out of range (" + min.ToString(CultureInfo.InvariantCulture)
                + " to " + max.ToString(CultureInfo.InvariantCulture) + " " + unit + ")", _t.Offset);
        return n;
    }

    private void SkipCurrentGroup()
    {
        // Our own state for the group is dropped; the tokenizer skips to its end.
        _t.SkipGroup();
        _s = _stack[^1];
        _stack.RemoveAt(_stack.Count - 1);
    }

    /// <summary>Starts a destination when <paramref name="w"/> names one. True when the word was handled.</summary>
    private bool Destination(string w, int n, bool has)
    {
        switch (w)
        {
            case "fonttbl": _s.Dest = Dest.FontTable; return true;
            case "cs" when _s.Dest == Dest.StyleSheet: StartStyleEntry(n, character: true); return true;
            case "s" when _s.Dest == Dest.StyleSheet: StartStyleEntry(n, character: false); return true;
            case "ds" when _s.Dest == Dest.StyleSheet: SkipCurrentGroup(); return true;
            case "ts" when _s.Dest == Dest.StyleSheet: SkipCurrentGroup(); return true;
            case "tsrowd" when _s.Dest == Dest.StyleSheet: SkipCurrentGroup(); return true;
            case "colortbl": _s.Dest = Dest.ColorTable; _red = _green = _blue = -1; return true;
            case "stylesheet": _s.Dest = Dest.StyleSheet; _s.OnEnd = CreateStyles; return true;
            case "info": _s.Dest = _o.ImportDocumentProperties ? Dest.Info : Dest.Skip; return true;
            case "title": case "subject": case "author": case "keywords": case "doccomm": case "category": case "operator":
                if (_s.Dest != Dest.Info) return false;
                StartInfo(w);
                return true;
            case "defchp": _s.Dest = Dest.DefaultChar; _s.Char = CharProps.Default(_defaultFont); _s.OnEnd = EndDefaultChar; return true;
            case "defpap": _s.Dest = Dest.DefaultPara; _s.Para = new ParaProps(); _s.OnEnd = EndDefaultPara; return true;
            case "pict":
                if (_s.Dest is not (Dest.Content or Dest.ShapePicture)) { SkipCurrentGroup(); return true; }
                StartPicture();
                return true;
            case "shppict": return true; // a picture inside: read it
            case "nonshppict": SkipCurrentGroup(); return true; // the older fallback of a \shppict
            case "shp": case "shpgrp":
                if (_s.Dest is not (Dest.Content or Dest.Shape)) { SkipCurrentGroup(); return true; }
                StartShape();
                return true;
            case "shpinst" when _s.Dest == Dest.Shape: return true;
            case "sp" when _s.Dest == Dest.Shape: return true;
            case "sn" when _s.Dest == Dest.Shape:
                _s.Dest = Dest.ShapePropName;
                _nameText.Clear();
                _s.OnEnd = () => { if (_shapes.Count > 0) _shapes[^1].PropName = _nameText.ToString().Trim(); _nameText.Clear(); };
                return true;
            case "sv" when _s.Dest == Dest.Shape:
                if (_shapes.Count > 0 && _shapes[^1].PropName == "pib") _s.Dest = Dest.ShapePicture;
                else SkipCurrentGroup();
                return true;
            case "shptxt" when _s.Dest == Dest.Shape: StartShapeText(); return true;
            case "shprslt": SkipCurrentGroup(); return true; // the shape's fallback drawing: the shape itself is read
            case "shpinst": case "sp": case "sn": case "sv": case "shptxt": SkipCurrentGroup(); return true;
            case "object":
                Warn("An embedded OLE object was not imported; its displayed picture or text is kept.");
                return true;
            case "objdata": case "objclass": case "objname": case "objalias": case "objsect": case "objitem": case "objtopic":
                SkipCurrentGroup();
                return true;
            case "result": return true; // an object's displayed result: content
            case "field": StartField(); return true;
            case "fldinst":
                if (_fields.Count == 0) { SkipCurrentGroup(); return true; }
                _s.Dest = Dest.FieldInstruction;
                return true;
            case "fldrslt":
                StartFieldResult();
                return true;
            case "footnote": StartFootnote(); return true;
            case "header": case "headerr": StartHeaderFooter(_doc.Section.Header); return true;
            case "headerl": StartHeaderFooter(_doc.Section.EvenPageHeader); return true;
            case "headerf": StartHeaderFooter(_doc.Section.FirstPageHeader); return true;
            case "footer": case "footerr": StartHeaderFooter(_doc.Section.Footer); return true;
            case "footerl": StartHeaderFooter(_doc.Section.EvenPageFooter); return true;
            case "footerf": StartHeaderFooter(_doc.Section.FirstPageFooter); return true;
            case "listtext": case "pntext":
                if (_s.Dest != Dest.Content) { SkipCurrentGroup(); return true; }
                FlushRun();
                _capture = new List<Action<Paragraph>>();
                _s.OnEnd = () => { FlushRun(); _pendingLabel = _capture; _capture = null; };
                return true;
            case "listtable": _s.Dest = Dest.ListTable; return true;
            case "list" when _s.Dest == Dest.ListTable:
                _listBuilding = new RtfList();
                _s.OnEnd = () => { if (_listBuilding is { } l) _lists[l.Id] = l; _listBuilding = null; };
                return true;
            case "listlevel" when _s.Dest == Dest.ListTable:
                _levelBuilding = new NumberingLevel();
                _s.Char = _defaultChar;
                _s.Para = new ParaProps();
                _s.OnEnd = EndListLevel;
                return true;
            case "leveltext" when _s.Dest == Dest.ListTable:
                _s.Dest = Dest.LevelText;
                _levelText.Clear();
                _s.OnEnd = EndLevelText;
                return true;
            case "levelnumbers": case "listname": case "liststyleid": SkipCurrentGroup(); return true;
            case "listoverridetable": _s.Dest = Dest.ListOverrideTable; return true;
            case "listoverride" when _s.Dest == Dest.ListOverrideTable:
                _overrideList = _overrideLs = -1;
                _s.OnEnd = () => { if (_overrideList >= 0 && _overrideLs >= 0) _overrides[_overrideLs] = _overrideList; };
                return true;
            case "lfolevel": SkipCurrentGroup(); return true;
            case "nesttableprops": _s.Dest = Dest.RowProps; return true;
            case "nonesttables": SkipCurrentGroup(); return true; // text for readers without nested tables
            case "pn": case "pnseclvl": case "revtbl": case "rsidtbl":
            case "generator": case "xmlnstbl": case "themedata": case "colorschememapping": case "latentstyles":
            case "datastore": case "mmathPr": case "bkmkstart": case "bkmkend": case "xe": case "tc": case "tcn":
            case "template": case "userprops": case "docvar": case "filetbl": case "pgdsctbl": case "do": case "atnid":
            case "atnauthor": case "annotation": case "atrfstart": case "atrfend": case "atnref": case "atndate":
            case "pgptbl": case "protusertbl": case "wgrffmtfilter": case "fchars": case "lchars": case "aftnsep":
            case "aftnsepc": case "aftncn": case "ftnsep": case "ftnsepc": case "ftncn": case "private": case "panose":
            case "falt": case "fname": case "htmltag": case "mhtmltag": case "listpicture": case "background":
            case "pxe": case "ud": case "upr": case "formfield": case "datafield": case "ffname": case "ffdeftext":
            case "ffformat": case "ffhelptext": case "ffstattext": case "ffentrymcr": case "ffexitmcr": case "ffl":
            case "comment": case "doccomm_unused":
                SkipCurrentGroup();
                return true;
        }
        return false;
    }

    // ---- Character properties -------------------------------------------------------------------

    private bool CharWord(string w, int n, bool has)
    {
        ref var c = ref _s.Char;
        bool on = !has || n != 0;
        switch (w)
        {
            case "plain": c = _defaultChar; return true;
            case "b": c.Bold = on; return true;
            case "i": c.Italic = on; return true;
            case "ul": c.Underline = on ? UnderlineStyle.Single : null; return true;
            case "ulnone": c.Underline = null; return true;
            case "uld": c.Underline = on ? UnderlineStyle.Dotted : null; return true;
            case "uldash": c.Underline = on ? UnderlineStyle.Dash : null; return true;
            case "uldashd": c.Underline = on ? UnderlineStyle.DotDash : null; return true;
            case "uldashdd": c.Underline = on ? UnderlineStyle.DotDotDash : null; return true;
            case "uldb": c.Underline = on ? UnderlineStyle.Double : null; return true;
            case "ulhwave": c.Underline = on ? UnderlineStyle.WavyHeavy : null; return true;
            case "ulldash": c.Underline = on ? UnderlineStyle.DashLong : null; return true;
            case "ulth": c.Underline = on ? UnderlineStyle.Thick : null; return true;
            case "ulthd": c.Underline = on ? UnderlineStyle.DottedHeavy : null; return true;
            case "ulthdash": c.Underline = on ? UnderlineStyle.DashedHeavy : null; return true;
            case "ulthdashd": c.Underline = on ? UnderlineStyle.DashDotHeavy : null; return true;
            case "ulthdashdd": c.Underline = on ? UnderlineStyle.DashDotDotHeavy : null; return true;
            case "ulthldash": c.Underline = on ? UnderlineStyle.DashLongHeavy : null; return true;
            case "ululdbwave": c.Underline = on ? UnderlineStyle.WavyDouble : null; return true;
            case "ulw": c.Underline = on ? UnderlineStyle.Words : null; return true;
            case "ulwave": c.Underline = on ? UnderlineStyle.Wave : null; return true;
            case "strike": c.Strike = on; return true;
            case "striked": c.DoubleStrike = on; return true;
            case "fs": c.SizeHalf = has ? Range(n, 1, 3276, "half-points; Word's sizes go up to 1,638 pt") : 24; return true;
            case "f": c.Font = n; return true;
            case "af": c.AssocFont = n; return true;
            case "cf": c.Color = n; return true;
            case "highlight": c.Highlight = n; return true;
            case "cb": case "chcbpat": c.Back = n; return true;
            case "super": c.Position = VerticalTextPosition.Superscript; return true;
            case "sub": c.Position = VerticalTextPosition.Subscript; return true;
            case "nosupersub": c.Position = null; return true;
            case "up": c.UpDownHalf = has ? Range(n, -3168, 3168, "half-points") : 6; return true;
            case "dn": c.UpDownHalf = -(has ? Range(n, -3168, 3168, "half-points") : 6); return true;
            case "v": c.Hidden = on; return true;
            case "caps": c.Caps = on; return true;
            case "scaps": c.SmallCaps = on; return true;
            case "outl": c.Outline = on; return true;
            case "shad": c.Shadow = on; return true;
            case "embo": c.Emboss = on; return true;
            case "impr": c.Imprint = on; return true;
            case "expnd": c.SpacingTwips = Range(n, -MaxTwips / 5, MaxTwips / 5, "quarter-points") * 5; return true;
            case "expndtw": c.SpacingTwips = Tw(n); return true;
            case "charscalex": c.Scale = has ? Range(n, 1, 600, "percent") : 100; return true;
            case "cs": c.CharStyle = n; return true;
            case "rtlch": c.Rtl = true; return true;
            case "ltrch": c.Rtl = false; return true;
        }
        return false;
    }

    // ---- Paragraph properties -------------------------------------------------------------------

    private bool ParaWord(string w, int n, bool has)
    {
        var p = _s.Para;
        switch (w)
        {
            case "pard":
                _s.Para = _defaultPara.Clone();
                return true;
            case "s": p.Style = n; return true;
            case "ql": p.Alignment = ParagraphAlignment.Left; return true;
            case "qc": p.Alignment = ParagraphAlignment.Center; return true;
            case "qr": p.Alignment = ParagraphAlignment.Right; return true;
            case "qj": p.Alignment = ParagraphAlignment.Justify; return true;
            case "qd": p.Alignment = ParagraphAlignment.Distribute; return true;
            case "li": case "lin": p.LeftTw = Tw(n); return true;
            case "ri": case "rin": p.RightTw = Tw(n); return true;
            case "fi": p.FirstTw = Tw(n); return true;
            case "sb": p.BeforeTw = TwPos(n); return true;
            case "sa": p.AfterTw = TwPos(n); return true;
            case "sl": p.LineTw = n == 1000 ? 0 : Tw(n); return true; // \sl1000 is Word's "auto"
            case "slmult": p.LineMultiple = n != 0; return true;
            case "keep": p.Keep = true; return true;
            case "keepn": p.KeepNext = true; return true;
            case "pagebb": p.PageBreakBefore = true; return true;
            case "widctlpar": p.Widow = true; return true;
            case "nowidctlpar": p.Widow = false; return true;
            case "rtlpar": p.Rtl = true; return true;
            case "ltrpar": p.Rtl = false; return true;
            case "intbl": p.InTable = true; return true;
            case "ls": p.List = n; return true;
            case "ilvl": p.ListLevel = Range(n, 0, 8, "list levels"); return true;
            case "itap": p.Itap = n; p.InTable = n > 0; return true;
            case "tqr": p.PendingTabAlign = TabAlignment.Right; return true;
            case "tqc": p.PendingTabAlign = TabAlignment.Center; return true;
            case "tqdec": p.PendingTabAlign = TabAlignment.Decimal; return true;
            case "tldot": p.PendingTabLeader = TabLeader.Dot; return true;
            case "tlhyph": p.PendingTabLeader = TabLeader.Hyphen; return true;
            case "tlul": p.PendingTabLeader = TabLeader.Underscore; return true;
            case "tlth": p.PendingTabLeader = TabLeader.Heavy; return true;
            case "tlmdot": p.PendingTabLeader = TabLeader.MiddleDot; return true;
            case "tx":
                p.Tabs.Add(new TabStop(Tw(n) / 20.0, p.PendingTabAlign, p.PendingTabLeader)); // signed in Word (relative to a negative indent)
                p.PendingTabAlign = TabAlignment.Left;
                p.PendingTabLeader = TabLeader.None;
                return true;
            case "tb":
                p.Tabs.Add(new TabStop(Tw(n) / 20.0, TabAlignment.Bar));
                return true;
        }
        return false;
    }

    // ---- Table words ------------------------------------------------------------------------------

    private bool TableWord(string w, int n, bool has)
    {
        switch (w)
        {
            case "cell": Cell(nested: false); return true;
            case "nestcell": Cell(nested: true); return true;
            case "row": Row(nested: false); return true;
            case "nestrow": Row(nested: true); return true;
            case "trowd":
            {
                _defs = new RowDefs();
                if (_s.Dest == Dest.RowProps)
                {
                    // \*\nesttableprops: the definitions of the nested row just read, at the deepest open level.
                    if (_story.Levels.Count >= 2) _story.Levels[^1].Defs = _defs;
                }
                else _topDefs = _defs; // a top-level row's: they come before its cells
                return true;
            }
        }
        if (_defs is null) return false;
        var d = _defs;
        switch (w)
        {
            case "cellx": d.Pending.RightTw = Tw(n); d.Cells.Add(d.Pending); d.Pending = new CellDef(); return true;
            case "clmgf": d.Pending.HMerge = HorizontalMerge.Restart; return true;
            case "clmrg": d.Pending.HMerge = HorizontalMerge.Continue; return true;
            case "clvmgf": d.Pending.VMerge = VerticalMerge.Restart; return true;
            case "clvmrg": d.Pending.VMerge = VerticalMerge.Continue; return true;
            case "clvertalt": d.Pending.VAlign = CellVerticalAlignment.Top; return true;
            case "clvertalc": d.Pending.VAlign = CellVerticalAlignment.Center; return true;
            case "clvertalb": d.Pending.VAlign = CellVerticalAlignment.Bottom; return true;
            case "clcbpat": d.Pending.Shade = n; return true;
            case "trleft": d.LeftTw = Tw(n); return true;
            case "trrh": d.HeightTw = Tw(n); return true;
            case "trhdr": d.Header = true; return true;
            case "trkeep": d.CantSplit = true; return true;
            case "trql": d.Alignment = TableAlignment.Left; return true;
            case "trqc": d.Alignment = TableAlignment.Center; return true;
            case "trqr": d.Alignment = TableAlignment.Right; return true;
        }
        return false;
    }

    private RowDefs? _topDefs;

    // ---- Font, colour and style tables, info ------------------------------------------------------

    private void FontWord(string w, int n, bool has)
    {
        switch (w)
        {
            case "f":
                _fontBuilding = new FontEntry();
                _fontBuildingId = n;
                _nameText.Clear();
                _s.OnEnd = EndFontEntry;
                return;
            case "fcharset": if (_fontBuilding is { } f) f.Charset = n; return;
            case "cpg": if (_fontBuilding is { } g) g.CodePage = n; return;
            case "u": _nameText.Append(UnicodeChar(n)); _skipUnits = _s.Uc; return;
        }
    }

    private void EndTableEntryName()
    {
        DecodeBytes();
        if (_s.Dest == Dest.FontTable) EndFontEntry();
        else if (_s.Dest == Dest.StyleSheet) EndStyleEntry();
    }

    private void EndFontEntry()
    {
        DecodeBytes();
        if (_fontBuilding is null) return;
        _fontBuilding.Name = TextSanitize.ValidXml(_nameText.ToString()).Trim();
        _fonts[_fontBuildingId] = _fontBuilding;
        _fontBuilding = null;
        _nameText.Clear();
    }

    private void ColorWord(string w, int n)
    {
        switch (w)
        {
            case "red": _red = Range(n, 0, 255, "colour component"); return;
            case "green": _green = Range(n, 0, 255, "colour component"); return;
            case "blue": _blue = Range(n, 0, 255, "colour component"); return;
        }
    }

    private void EndColor()
    {
        if (_red < 0 && _green < 0 && _blue < 0) _colors.Add(null);
        else _colors.Add(((Math.Max(_red, 0) << 16) | (Math.Max(_green, 0) << 8) | Math.Max(_blue, 0)).ToString("X6", CultureInfo.InvariantCulture)); // a component not given is 0
        _red = _green = _blue = -1;
    }

    /// <summary>A style sheet entry's group: <c>{\sN ... name;}</c>, <c>{\*\csN ... name;}</c>, or one with no number (Normal).</summary>
    private void StartStyleEntry(int number, bool character)
    {
        _styleBuildingId = number;
        _styleIsChar = character;
        _styleEntryOpen = true;
        _nameText.Clear();
        _s.Char = _defaultChar;
        _s.Para = new ParaProps();
        _s.OnEnd = EndStyleEntry;
    }

    private void EndStyleEntry()
    {
        DecodeBytes();
        if (!_styleEntryOpen) return;
        _styleEntryOpen = false;
        string name = _nameText.ToString().Trim();
        _nameText.Clear();
        var e = new StyleEntry { Name = name, IsCharacter = _styleIsChar, Char = _s.Char, Para = _s.Para.Clone() };
        (_styleIsChar ? _charStyles : _paraStyles)[_styleBuildingId] = e;
    }

    private bool _styleIsChar;

    /// <summary>After the style sheet: each style maps to a Word built-in (by name) or a custom Docs style.</summary>
    private void CreateStyles()
    {
        foreach (var (_, e) in _paraStyles)
        {
            var id = BuiltInStyleId(e.Name);
            if (id is not null) { e.DocsId = id; continue; }
            id = CustomStyleId(e.Name);
            if (id is null) continue;
            e.DocsId = id;
            if (_doc.Styles.Contains(id)) continue;
            var def = _doc.Styles.AddParagraphStyle(id, TextSanitize.ValidXml(e.Name));
            def.RunFormat = Format(e.Char);
            var scratch = new Paragraph();
            ApplyParagraphFormat(scratch, e.Para, styles: false);
            CopyParagraphFormat(scratch.Format, def.ParagraphFormat);
        }
        foreach (var (_, e) in _charStyles)
        {
            var id = BuiltInCharStyleId(e.Name) ?? CustomStyleId(e.Name);
            if (id is null) continue;
            e.DocsId = id;
            if (_doc.Styles.Contains(id)) continue;
            var def = _doc.Styles.AddCharacterStyle(id, TextSanitize.ValidXml(e.Name));
            def.RunFormat = Format(e.Char);
        }
    }

    private static void CopyParagraphFormat(ParagraphFormat from, ParagraphFormat to)
    {
        to.Alignment = from.Alignment;
        to.IndentLeftPt = from.IndentLeftPt;
        to.IndentRightPt = from.IndentRightPt;
        to.FirstLineIndentPt = from.FirstLineIndentPt;
        to.HangingIndentPt = from.HangingIndentPt;
        to.SpaceBeforePt = from.SpaceBeforePt;
        to.SpaceAfterPt = from.SpaceAfterPt;
        to.LineSpacing = from.LineSpacing;
        to.KeepLinesTogether = from.KeepLinesTogether;
        to.KeepWithNext = from.KeepWithNext;
        to.StartOnNewPage = from.StartOnNewPage;
        to.WidowControl = from.WidowControl;
        to.RightToLeft = from.RightToLeft;
        foreach (var t in from.TabStops) to.TabStops.Add(t);
    }

    /// <summary>Word's built-in paragraph styles, by their RTF (English) names.</summary>
    internal static string? BuiltInStyleId(string name)
    {
        var n = name.Trim().ToLowerInvariant();
        if (n == "normal") return "Normal";
        if (n == "title") return "Title";
        if (n == "quote") return "Quote";
        if (n == "list paragraph") return "ListParagraph";
        if (n.Length == 9 && n.StartsWith("heading ", StringComparison.Ordinal) && n[8] is >= '1' and <= '9') return "Heading" + n[8];
        return null;
    }

    private static string? BuiltInCharStyleId(string name) =>
        name.Trim().ToLowerInvariant() switch
        {
            "hyperlink" => "Hyperlink",
            _ => null,
        };

    /// <summary>A Docs style id for a custom style name: its letters and digits (other characters dropped).</summary>
    internal static string? CustomStyleId(string name)
    {
        if (string.Equals(name.Trim(), "default paragraph font", StringComparison.OrdinalIgnoreCase)) return null; // Word's base character style
        var sb = new StringBuilder();
        foreach (char c in name) if (char.IsLetterOrDigit(c) && c < 0x80) sb.Append(c);
        if (sb.Length == 0) return null;
        if (char.IsDigit(sb[0])) sb.Insert(0, "Style");
        return sb.Length > 200 ? sb.ToString(0, 200) : sb.ToString();
    }

    private void StartInfo(string w)
    {
        _s.Dest = Dest.InfoText;
        _nameText.Clear();
        _s.OnEnd = () =>
        {
            DecodeBytes();
            string v = _nameText.ToString().Trim();
            _nameText.Clear();
            if (v.Length == 0) return;
            var props = _doc.Properties;
            v = TextSanitize.ValidXml(v);
            switch (w)
            {
                case "title": props.Title ??= v; break;
                case "subject": props.Subject ??= v; break;
                case "author": props.Author ??= v; break;
                case "keywords": props.Keywords ??= v; break;
                case "doccomm": props.Description ??= v; break;
                case "category": props.Category ??= v; break;
                case "operator": props.LastModifiedBy ??= v; break;
            }
        };
    }

    private void EndDefaultChar()
    {
        _defaultChar = _s.Char;
        // Text before any \plain uses the new defaults too.
        foreach (var st in _stack) if (st.Dest == Dest.Content) st.Char = _defaultChar;
    }

    private void EndDefaultPara()
    {
        _defaultPara = _s.Para.Clone();
        _defaultPara.InTable = false;
        _defaultPara.Itap = 1;
        foreach (var st in _stack) if (st.Dest == Dest.Content) st.Para = _defaultPara.Clone();
    }

    // ---- Pictures ---------------------------------------------------------------------------------

    private void StartPicture()
    {
        FlushRun();
        _s.Dest = Dest.Picture;
        _pict.Clear();
        _pictNibble = -1;
        _pictTooLarge = false;
        _pictType = null;
        _picW = _picH = _picWGoal = _picHGoal = 0;
        _picScaleX = _picScaleY = 100;
        _s.OnEnd = EndPicture;
    }

    private void PictureWord(string w, int n, bool has)
    {
        switch (w)
        {
            case "pngblip": _pictType = "image/png"; return;
            case "jpegblip": _pictType = "image/jpeg"; return;
            case "emfblip": _pictType = "image/x-emf"; return;
            case "wmetafile": _pictType = "image/x-wmf"; return;
            case "dibitmap": _pictType = "dib"; return;
            case "wbitmap": _pictType = "wbitmap"; return;
            case "macpict": _pictType = "pict"; return;
            case "picw": _picW = n; return; // any value: a metafile's negative extents give only an aspect ratio (METAFILEPICT), read as "no size"
            case "pich": _picH = n; return; // any value: a metafile's negative extents give only an aspect ratio (METAFILEPICT), read as "no size"
            case "picwgoal": _picWGoal = TwPos(n); return;
            case "pichgoal": _picHGoal = TwPos(n); return;
            case "picscalex": _picScaleX = Range(n, 1, int.MaxValue, "percent"); return;
            case "picscaley": _picScaleY = Range(n, 1, int.MaxValue, "percent"); return;
        }
    }

    private void PictureHex(byte b)
    {
        int v = b switch
        {
            >= (byte)'0' and <= (byte)'9' => b - '0',
            >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
            >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
            _ => -1,
        };
        if (v < 0 || _pictTooLarge) return;
        if (_pictNibble < 0) { _pictNibble = v; return; }
        AddPictureByte((byte)((_pictNibble << 4) | v));
        _pictNibble = -1;
    }

    private void AddPictureBytes(ReadOnlySpan<byte> data)
    {
        foreach (byte b in data) { if (_pictTooLarge) return; AddPictureByte(b); }
    }

    private void AddPictureByte(byte b)
    {
        if (_pict.Count >= _o.MaxImageBytes)
        {
            _pictTooLarge = true;
            _pict.Clear();
            return;
        }
        _pict.Add(b);
    }

    private void EndPicture()
    {
        if (_pictTooLarge) { Warn("A picture larger than MaxImageBytes was left out."); return; }
        if (_pict.Count == 0) return;
        if (_pictType is null or "dib" or "wbitmap" or "pict")
        {
            Warn("A picture in a format that is not imported (" + (_pictType ?? "unknown") + ") was left out.");
            return;
        }
        if (!_o.AllowedImageTypes.Contains(_pictType))
        {
            Warn("A picture of type " + _pictType + " was left out (not in AllowedImageTypes).");
            return;
        }
        var bytes = _pict.ToArray();
        _pict.Clear();
        double w = 0, h = 0;
        if (_picWGoal > 0 && _picHGoal > 0)
        {
            w = _picWGoal / 20.0 * _picScaleX / 100.0;
            h = _picHGoal / 20.0 * _picScaleY / 100.0;
        }
        ImageSpec? image = null;
        if (_pictType is "image/png" or "image/jpeg")
        {
            try { image = ImageSpec.FromBytes(bytes, _pictType); }
            catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException or InsufficientExecutionStackException))
            {
                Warn("A " + _pictType + " picture could not be read and was left out.");
                return;
            }
            if (w > 0 && h > 0) { image.WidthPt = w; image.HeightPt = h; }
            else if (_picScaleX != 100 || _picScaleY != 100)
            {
                image.WidthPt *= _picScaleX / 100.0;
                image.HeightPt *= _picScaleY / 100.0;
            }
        }
        else
        {
            if (w <= 0 || h <= 0)
            {
                // Metafiles: \picw and \pich are in hundredths of a millimetre.
                w = _picW > 0 ? _picW / 100.0 / 25.4 * 72 * _picScaleX / 100.0 : 72;
                h = _picH > 0 ? _picH / 100.0 / 25.4 * 72 * _picScaleY / 100.0 : 72;
            }
            image = ImageSpec.Inline(bytes, _pictType, w, h);
        }
        FitPicture(image);
        if (_o.MaxImageWidthPt is double maxW && image.WidthPt > maxW && image.WidthPt > 0)
        {
            double k = maxW / image.WidthPt;
            image.WidthPt = maxW;
            image.HeightPt *= k;
        }
        // The picture belongs to the content around the \pict group, or to the shape whose picture it is.
        var outer = _stack.Count > 0 ? _stack[^1] : _s;
        if (outer.Dest == Dest.ShapePicture && _shapes.Count > 0) { _shapes[^1].Picture = image; return; }
        if (outer.Dest != Dest.Content) return;
        CountRun();
        Para().Image(image);
    }

    // ---- Fields -----------------------------------------------------------------------------------

    private void StartField()
    {
        FlushRun();
        var frame = new FieldFrame();
        _fields.Add(frame);
        int runsBefore = (int)_runs;
        _s.OnEnd = () =>
        {
            FlushRun();
            _fields.Remove(frame);
            // SYMBOL n \f "font": Word shows the character; the result is often left empty.
            if (_runs == runsBefore && _s.Dest == Dest.Content) SymbolField(frame.Instruction.ToString());
        };
    }

    private void SymbolField(string inst)
    {
        inst = inst.Trim();
        if (!inst.StartsWith("SYMBOL", StringComparison.OrdinalIgnoreCase)) return;
        var parts = inst.Substring(6).Trim();
        int i = 0;
        while (i < parts.Length && char.IsDigit(parts[i])) i++;
        if (i == 0 || !int.TryParse(parts.AsSpan(0, i), NumberStyles.Integer, CultureInfo.InvariantCulture, out int code) || code <= 0 || code > 0xFFFF) return;
        string? font = null;
        int fi = parts.IndexOf("\\f", StringComparison.Ordinal);
        if (fi >= 0) { int k = fi + 2; font = ReadArg(parts, ref k); }
        if (string.IsNullOrWhiteSpace(font))
        {
            AppendChar((char)code);
            FlushRun();
            return;
        }
        CountRun();
        Para().Symbol(TextSanitize.ValidXml(font), (char)(code < 0x100 ? 0xF000 + code : code), Format(_s.Char));
    }

    private void StartFieldResult()
    {
        FlushRun();
        if (_fields.Count == 0) return;
        string inst = _fields[^1].Instruction.ToString().Trim();
        if (!inst.StartsWith("HYPERLINK", StringComparison.OrdinalIgnoreCase)) return;
        var (url, anchor) = ParseHyperlink(inst.Substring(9));
        if (anchor is not null && url is null) { _s.LinkAnchor = BookmarkName(anchor); return; }
        if (url is null) return;
        if (anchor is not null) url += "#" + anchor;
        if (!Urls.IsSafeLink(url, _o.AllowedLinkSchemes, _o.AllowRelativeLinks) || TextSanitize.ValidXml(url).Length != url.Length || url.Contains('\v'))
        {
            if (!Blocked.Contains(url)) Blocked.Add(url);
            return;
        }
        _s.LinkUrl = url;
    }

    private static string BookmarkName(string anchor)
    {
        var s = TextSanitize.ValidXml(anchor).Replace("\v", "");
        return s.Length > 40 ? s.Substring(0, 40) : s;
    }

    /// <summary>The URL and the <c>\l</c> bookmark of a HYPERLINK field instruction.</summary>
    internal static (string? Url, string? Anchor) ParseHyperlink(string args)
    {
        string? url = null, anchor = null;
        int i = 0;
        while (i < args.Length)
        {
            while (i < args.Length && char.IsWhiteSpace(args[i])) i++;
            if (i >= args.Length) break;
            if (args[i] == '\\' && i + 1 < args.Length)
            {
                char sw = args[i + 1];
                i += 2;
                if (sw is 'l' or 'o' or 't' or 'm' or 'n')
                {
                    string value = ReadArg(args, ref i);
                    if (sw == 'l') anchor = value;
                }
                continue;
            }
            string a = ReadArg(args, ref i);
            url ??= a;
        }
        return (string.IsNullOrEmpty(url) ? null : url, string.IsNullOrEmpty(anchor) ? null : anchor);
    }

    private static string ReadArg(string s, ref int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        if (i >= s.Length) return "";
        if (s[i] == '"')
        {
            int end = s.IndexOf('"', i + 1);
            if (end < 0) end = s.Length;
            string v = s.Substring(i + 1, end - i - 1);
            i = Math.Min(s.Length, end + 1);
            return v;
        }
        int start = i;
        while (i < s.Length && !char.IsWhiteSpace(s[i])) i++;
        return s.Substring(start, i - start);
    }

    // ---- Notes, headers and footers ----------------------------------------------------------------

    private void StartFootnote()
    {
        if (_s.Dest != Dest.Content || _story.NoteKind is not null)
        {
            SkipCurrentGroup(); // notes inside notes are not allowed
            return;
        }
        FlushRun();
        // The note is created on its first content, so \ftnalt (endnote), which Word writes right after \footnote,
        // decides the kind first. Its reference run goes into the paragraph around the group.
        var story = new Story { NoteKind = NoteKind.Footnote, NoteMarkPending = true, ReferenceFormat = Format(_s.Char) };
        _stories.Push(_story);
        _story = story;
        _s.Char = _defaultChar;
        _s.Para = _defaultPara.Clone();
        _s.OnEnd = () =>
        {
            EnsureNote(story);
            EndStory(story, finalParagraph: false);
            _story = _stories.Pop();
        };
    }

    /// <summary>Creates a note story's note (and its reference in the parent story) the first time it is needed.</summary>
    private void EnsureNote(Story story)
    {
        if (story.NoteKind is not { } kind || story.Sink is not null) return;
        var note = kind == NoteKind.Footnote ? _doc.Footnotes.AddEmpty() : _doc.Endnotes.AddEmpty();
        story.Sink = new NoteSink(note);
        var parent = _stories.Peek();
        var saved = _story;
        _story = parent;
        CountRun();
        Para().NoteReference(note, story.ReferenceFormat);
        _story = saved;
    }

    private void StartHeaderFooter(HeaderFooterContent content)
    {
        if (_s.Dest != Dest.Content || _stories.Count > 0)
        {
            SkipCurrentGroup();
            return;
        }
        FlushRun();
        if (_isTarget && content.Count > 0)
        {
            Warn("A header or footer was left out: the target document's own is kept.");
            SkipCurrentGroup();
            return;
        }
        var story = new Story { Sink = new ListSink(content) };
        _stories.Push(_story);
        _story = story;
        _s.Char = _defaultChar;
        _s.Para = _defaultPara.Clone();
        _s.OnEnd = () =>
        {
            EndStory(story, finalParagraph: false);
            _story = _stories.Pop();
        };
    }

    // ---- Lists --------------------------------------------------------------------------------------

    private void ListWord(string w, int n, bool has)
    {
        if (w == "listid" && _listBuilding is { } l && _levelBuilding is null) { l.Id = n; return; }
        if (_levelBuilding is not { } lv) return;
        switch (w)
        {
            case "levelnfc": case "levelnfcn": lv.Format = NumberFormatFor(n); return;
            case "levelstartat": lv.Start = n; return;
            case "leveljc": case "leveljcn":
                lv.Alignment = n switch { 1 => ListLabelAlignment.Center, 2 => ListLabelAlignment.Right, _ => ListLabelAlignment.Left };
                return;
            case "levelfollow": lv.Suffix = n switch { 1 => ListSuffix.Space, 2 => ListSuffix.Nothing, _ => ListSuffix.Tab }; return;
            case "levellegal": lv.IsLegal = n != 0 || !has; return;
        }
        CharWord(w, n, has);
        ParaWord(w, n, has);
    }

    private void OverrideWord(string w, int n)
    {
        if (w == "listid") _overrideList = n;
        else if (w == "ls") _overrideLs = n;
    }

    // Level text units: 0..9 a placeholder or length; 0x100..0x1FF a raw byte (decoded later, in the level's font);
    // 0x10000 + c a character given as \uN.
    private static int LevelByte(byte b) => 0x100 + b;
    private static int LevelChar(char c) => 0x10000 + c;

    private void EndLevelText()
    {
        _levelRaw = new List<int>(_levelText);
    }

    private List<int>? _levelRaw;

    /// <summary>The level's label text: units after the length up to ';', placeholders (0 to 8) as %1 to %9, bytes in the level font's code page.</summary>
    private string LevelTextString(List<int> units)
    {
        var sb = new StringBuilder();
        var bytes = new List<byte>();
        int cp = _fonts.TryGetValue(_s.Char.Font, out var f) ? FontCodePage(f) : _ansiCodePage;
        bool symbol = f is { Charset: 2 };
        void Flush()
        {
            if (bytes.Count == 0) return;
            if (symbol) foreach (var b in bytes) sb.Append((char)(0xF000 + b));
            else sb.Append(EncodingFor(cp).GetString(bytes.ToArray()));
            bytes.Clear();
        }
        for (int i = 1; i < units.Count; i++)
        {
            int u = units[i];
            if (u < 0x100)
            {
                Flush();
                if (u < 9) sb.Append('%').Append((char)('1' + u));
            }
            else if (u < 0x200)
            {
                if (u == 0x100 + ';') break;
                bytes.Add((byte)(u - 0x100));
            }
            else
            {
                Flush();
                char c = (char)(u - 0x10000);
                if (c == ';') break;
                sb.Append(c == '%' ? "%%" : c.ToString());
            }
        }
        Flush();
        return TextSanitize.ValidXml(sb.ToString());
    }

    private void EndListLevel()
    {
        if (_listBuilding is null || _levelBuilding is not { } lv) { _levelBuilding = null; return; }
        if (_levelRaw is { } raw) { lv.Text = LevelTextString(raw); _levelRaw = null; }
        var pp = _s.Para;
        if (pp.LeftTw != 0) lv.ParagraphFormat.IndentLeftPt = pp.LeftTw / 20.0;
        if (pp.FirstTw < 0) lv.ParagraphFormat.HangingIndentPt = -pp.FirstTw / 20.0;
        else if (pp.FirstTw > 0) lv.ParagraphFormat.FirstLineIndentPt = pp.FirstTw / 20.0;
        if (_s.Char.Font != _defaultChar.Font && _fonts.TryGetValue(_s.Char.Font, out var f) && f.Name.Length > 0)
            lv.RunFormat = new TextFormat { FontForAllScripts = f.Name };
        _listBuilding.Levels.Add(lv);
        _levelBuilding = null;
    }

    /// <summary>The Docs list for a paragraph's \ls, created on first use from the list table; null when there is none.</summary>
    private ListInstance? ListFor(ParaProps pp)
    {
        if (pp.List <= 0) return null;
        if (_instances.TryGetValue(pp.List, out var known)) return known;
        ListInstance? inst = null;
        if (_overrides.TryGetValue(pp.List, out int listId) && _lists.TryGetValue(listId, out var list) && list.Levels.Count > 0)
        {
            if (list.Definition is null)
            {
                var def = new NumberingDefinition { MultiLevelType = list.Levels.Count > 1 ? ListMultiLevelType.Multilevel : ListMultiLevelType.SingleLevel };
                for (int i = 0; i < Math.Min(9, list.Levels.Count); i++)
                {
                    var src = list.Levels[i];
                    var dst = def.Level(i);
                    dst.Format = src.Format;
                    dst.Start = src.Start;
                    dst.Text = src.Text;
                    dst.Alignment = src.Alignment;
                    dst.Suffix = src.Suffix;
                    dst.IsLegal = src.IsLegal;
                    dst.RunFormat = src.RunFormat;
                    dst.ParagraphFormat.IndentLeftPt = src.ParagraphFormat.IndentLeftPt;
                    dst.ParagraphFormat.HangingIndentPt = src.ParagraphFormat.HangingIndentPt;
                    dst.ParagraphFormat.FirstLineIndentPt = src.ParagraphFormat.FirstLineIndentPt;
                }
                list.Definition = def;
                _doc.Numbering.Add(def);
            }
            inst = _doc.Numbering.AddList(list.Definition);
        }
        _instances[pp.List] = inst;
        return inst;
    }

    /// <summary>RTF's \levelnfc (Word's number format codes) to the Docs number format.</summary>
    private static NumberFormat NumberFormatFor(int nfc) => nfc switch
    {
        0 => NumberFormat.Decimal,
        1 => NumberFormat.UpperRoman,
        2 => NumberFormat.LowerRoman,
        3 => NumberFormat.UpperLetter,
        4 => NumberFormat.LowerLetter,
        5 => NumberFormat.Ordinal,
        6 => NumberFormat.CardinalText,
        7 => NumberFormat.OrdinalText,
        14 => NumberFormat.DecimalFullWidth,
        18 => NumberFormat.DecimalEnclosedCircle,
        22 => NumberFormat.DecimalZero,
        23 => NumberFormat.Bullet,
        255 => NumberFormat.None,
        _ => NumberFormat.Decimal,
    };

    // ---- Shapes -------------------------------------------------------------------------------------

    private void StartShape()
    {
        FlushRun();
        var frame = new ShapeFrame { Nested = _shapes.Count > 0, Owner = _story };
        _shapes.Add(frame);
        _s.Dest = Dest.Shape;
        _s.OnEnd = () => EndShape(frame);
    }

    private void ShapeWord(string w, int n)
    {
        if (_shapes.Count == 0) return;
        var f = _shapes[^1];
        switch (w)
        {
            case "shpleft": f.Left = Tw(n); return;
            case "shptop": f.Top = Tw(n); return;
            case "shpright": f.Right = Tw(n); return;
            case "shpbottom": f.Bottom = Tw(n); return;
            case "shpbxpage": f.HAnchor = HorizontalAnchor.Page; return;
            case "shpbxmargin": f.HAnchor = HorizontalAnchor.Margin; return;
            case "shpbxcolumn": f.HAnchor = HorizontalAnchor.Column; return;
            case "shpbypage": f.VAnchor = VerticalAnchor.Page; return;
            case "shpbymargin": f.VAnchor = VerticalAnchor.Margin; return;
            case "shpbypara": f.VAnchor = VerticalAnchor.Paragraph; return;
            case "shpwr": f.Wrap = n; return;
            case "shpfblwtxt": f.Behind = n != 0; return;
        }
    }

    private void StartShapeText()
    {
        if (_shapes.Count == 0) { SkipCurrentGroup(); return; }
        var frame = _shapes[^1];
        frame.TextBox ??= new TextBox();
        var story = new Story { Sink = new TextBoxSink(frame.TextBox) };
        _stories.Push(_story);
        _story = story;
        _s.Dest = Dest.Content;
        _s.Char = _defaultChar;
        _s.Para = _defaultPara.Clone();
        _s.OnEnd = () =>
        {
            EndStory(story, finalParagraph: false);
            _story = _stories.Pop();
        };
    }

    /// <summary>
    /// A picture's shown size comes from in-range numbers multiplied together (goal × scale, or the image's own pixels), so
    /// it can still be larger than Word's 22 inches (1,584 pt) or smaller than 0.05 pt. Word shrinks or grows such a picture
    /// to fit when it opens the file; this does the same, keeping the aspect ratio, and says so in a warning (D-434).
    /// </summary>
    private void FitPicture(ImageSpec image)
    {
        double w = image.WidthPt, h = image.HeightPt;
        if (!double.IsFinite(w) || !double.IsFinite(h) || w <= 0 || h <= 0) { image.WidthPt = image.HeightPt = 72; return; }
        double k = 1;
        if (w > 1584 || h > 1584) k = 1584 / Math.Max(w, h);
        else if (w < 0.05 || h < 0.05) k = 0.05 / Math.Min(w, h);
        if (k == 1) return;
        image.WidthPt = Math.Clamp(w * k, 0.05, 1584);
        image.HeightPt = Math.Clamp(h * k, 0.05, 1584);
        Warn(FormattableString.Invariant($"A picture's size ({w:0.##} × {h:0.##} pt) is outside Word's range (0.05 to 1,584 pt); it was scaled to {image.WidthPt:0.##} × {image.HeightPt:0.##} pt, keeping its aspect ratio."));
    }

    private void EndShape(ShapeFrame f)
    {
        _shapes.Remove(f);
        int sw = f.Right - f.Left, sh = f.Bottom - f.Top;
        if (sw > MaxTwips || sh > MaxTwips)
            Warn(FormattableString.Invariant($"A shape's size ({sw / 20.0:0.##} × {sh / 20.0:0.##} pt) is larger than Word's 22 inches; it was made {Math.Min(sw, MaxTwips) / 20.0:0.##} × {Math.Min(sh, MaxTwips) / 20.0:0.##} pt."));
        double w = Math.Clamp(sw, 1, MaxTwips) / 20.0, h = Math.Clamp(sh, 1, MaxTwips) / 20.0;
        bool hasBounds = f.Right > f.Left && f.Bottom > f.Top;
        FloatingPosition? Position() => f.Nested ? null : new FloatingPosition
        {
            HorizontalAnchor = f.HAnchor,
            VerticalAnchor = f.VAnchor,
            HorizontalOffsetPt = f.Left / 20.0,
            VerticalOffsetPt = f.Top / 20.0,
            Wrap = f.Wrap switch { 1 => TextWrap.TopAndBottom, 3 => TextWrap.None, 4 => TextWrap.Tight, 5 => TextWrap.Through, _ => TextWrap.Square },
            BehindText = f.Behind,
        };
        var saved = _story;
        _story = f.Owner ?? _story;
        if (f.Picture is { } pic)
        {
            if (hasBounds) { pic.WidthPt = w; pic.HeightPt = h; }
            if (Position() is { } pos) pic = ImageSpec.Float(pic.Bytes, pic.ContentType, pic.WidthPt, pic.HeightPt, pos);
            CountRun();
            Para().Image(pic);
        }
        if (f.TextBox is { } box && box.Blocks.Count > 0)
        {
            if (hasBounds) { box.WidthPt = w; box.HeightPt = h; }
            if (Position() is { } pos) { box.Placement = ImagePlacement.Floating; box.Position = pos; }
            else box.Placement = ImagePlacement.Inline;
            CountRun();
            Para().TextBox(box);
        }
        _story = saved;
    }

    // ---- Sections and page setup ------------------------------------------------------------------

    private void SectionBreak()
    {
        if (_story.Sink is not BodySink) return;
        EndParagraph(force: false);
        while (_story.Levels.Count > 0) CloseLevel();
        _doc.AddSectionBreak();
    }

    private void SectionStartIs(SectionStart start)
    {
        if (_isTarget || _story.Sink is not BodySink) return;
        _doc.Section.Start = start;
    }

    private void PageWidth(int twips, bool document)
    {
        if (!_o.ImportPageSetup || _isTarget) return;
        var page = _doc.Section.Page;
        page.SetCustomSize(twips / 20.0, page.CustomHeightPt ?? page.HeightPt);
    }

    private void PageHeight(int twips, bool document)
    {
        if (!_o.ImportPageSetup || _isTarget) return;
        var page = _doc.Section.Page;
        page.SetCustomSize(page.CustomWidthPt ?? page.WidthPt, twips / 20.0);
    }

    private void Margin(Action<PageSetup> set)
    {
        if (!_o.ImportPageSetup || _isTarget) return;
        set(_doc.Section.Page);
    }

    // ---- Warnings ---------------------------------------------------------------------------------

    private void Warn(string message)
    {
        if (_warned.Add(message)) Warnings.Add(message);
    }
}

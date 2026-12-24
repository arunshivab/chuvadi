using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Chuvadi.Internal.Rtf;

namespace Chuvadi.Mail.Mapi.Internal;

/// <summary>What an RTF body was produced from ([MS-OXRTFEX] 2.2.3.1).</summary>
internal enum RtfEncapsulation
{
    /// <summary>A normal RTF document: nothing is encapsulated.</summary>
    None,
    /// <summary><c>\fromhtml1</c>: HTML is encapsulated.</summary>
    Html,
    /// <summary><c>\fromtext</c>: the RTF was produced from plain text.</summary>
    Text,
}

/// <summary>
/// Takes the original HTML or plain text back out of an RTF body ([MS-OXRTFEX] 2.2.3), over the shared RTF tokenizer.
/// <list type="bullet">
/// <item>Text runs and <c>\'hh</c> bytes are decoded in the current font's code page (<c>\fcharset</c> or <c>\cpg</c> in the font
/// table), or in the document's default code page (<c>\ansicpg</c>, else the character set word); inside
/// <c>\*\htmltag</c> always in the default code page.</item>
/// <item><c>\uN</c> gives the Unicode character and skips the <c>\ucN</c> fallback that follows it.</item>
/// <item><c>\htmlrtf</c> suppression is saved and restored per group; the current font is tracked even while suppressed.</item>
/// <item>Ignorable (<c>\*</c>) destinations other than <c>\htmltag</c> (so <c>\mhtmltag</c> too) and standard destinations
/// with no visible text are skipped.</item>
/// <item><c>\par</c> and <c>\line</c> become CRLF, <c>\tab</c> a TAB; other control words are ignored.</item>
/// </list>
/// Nothing is cleaned or normalised: every character the RTF gives is kept. Bytes that don't decode become U+FFFD.
/// </summary>
internal static class RtfDeencapsulator
{
    // Standard destinations that produce no visible text ([MS-OXRTFEX] 2.2.3.2 "such as \colortbl"; RTF 1.9.1).
    private static readonly HashSet<string> SkippedDestinations = new(StringComparer.Ordinal)
    {
        "colortbl", "stylesheet", "info", "pict", "object", "objdata", "objclass", "objname", "themedata",
        "colorschememapping", "datastore", "latentstyles", "listtable", "listoverridetable", "rsidtbl", "generator",
        "xmlnstbl", "filetbl", "revtbl", "fldinst", "datafield", "bkmkstart", "bkmkend", "nonshppict", "shppict",
        "shpinst", "sp", "sn", "sv", "header", "headerl", "headerr", "headerf", "footer", "footerl", "footerr", "footerf",
        "mmathPr", "pgdsctbl", "listtext", "pntext", "pntxta", "pntxtb", "userprops", "docvar", "template", "falt",
        "panose", "fname", "keycode", "xe", "tc", "atnid", "atnauthor", "annotation", "atrfstart", "atrfend",
    };

    // D-505: skipped destinations whose content a reader would see, reported as warnings when they are not under
    // \htmlrtf (under \htmlrtf they are RTF-only formatting, [MS-OXRTFEX] 2.2.3.2).
    private static readonly HashSet<string> PictureDestinations = new(StringComparer.Ordinal) { "pict", "shppict", "nonshppict" };
    private static readonly HashSet<string> ObjectDestinations = new(StringComparer.Ordinal) { "object", "objdata" };
    private static readonly HashSet<string> TextDestinations = new(StringComparer.Ordinal)
    {
        "annotation", "atnauthor", "atnid", "header", "headerl", "headerr", "headerf", "footer", "footerl", "footerr",
        "footerf", "xe", "tc", "listtext", "pntext", "pntxta", "pntxtb",
    };
    private static readonly HashSet<string> StructureWords = new(StringComparer.Ordinal) { "page", "sect", "column", "cell", "row" };

    // D-523 (N-1): ignorable destinations known to hold formatting or metadata only (RTF 1.9.1). Any other \*
    // destination the reader skips, as RTF says it must, is reported when it holds text.
    private static readonly HashSet<string> KnownMetadataDestinations = new(StringComparer.Ordinal)
    {
        "expandedcolortbl", "defchp", "defpap", "wgrffmtfilter", "pn", "pnseclvl", "fchars", "lchars", "nonesttables",
        "nesttableprops", "ftnsep", "ftnsepc", "aftnsep", "aftnsepc", "listpicture", "passwordhash", "password",
        "protusertbl", "blipuid", "shpinst", "picprop", "htmltag", "mhtmltag", "fldinst",
        "formatConverter", // the writer's note, like \generator ("converted from html;" in Exchange's RTF bodies)
    };

    // D-523 (N-2): RTF 1.9.1 "special characters" that stand for a value worked out when a document is shown.
    private static readonly HashSet<string> DynamicWords = new(StringComparer.Ordinal)
    {
        "chdate", "chdpl", "chdpa", "chtime", "chpgn", "sectnum", "chftn", "chatn", "chftnsep", "chftnsepc",
    };

    private sealed class UnknownDestination
    {
        public required string Name;
        public required long Offset;
        public bool HasText;
    }

    private enum Mode
    {
        Normal,
        FieldInstruction,
        HtmlTag,
        FontTable,
        Skip,
    }

    private sealed class GroupState
    {
        public Mode Mode;
        public bool HtmlRtf;
        public int? Font;
        public int UcSkip = 1;
        public bool FirstToken = true;
        public bool StarSeen;
        public UnknownDestination? Unknown; // D-523: the unknown \* destination this group is inside, if any

        public GroupState Copy() => new() { Mode = Mode, HtmlRtf = HtmlRtf, Font = Font, UcSkip = UcSkip, Unknown = Unknown };
    }

    public static RtfLimits Limits(MapiReaderOptions o) => new()
    {
        MaxInputBytes = o.MaxRtfDecompressedBytes,
        MaxGroupDepth = o.MaxRtfGroupDepth,
        MaxTokens = o.MaxRtfTokens,
        MaxBinaryBytes = o.MaxRtfDecompressedBytes,
    };

    /// <summary>[MS-OXRTFEX] 2.2.3.1: the document must start "{\rtf1", and only the first 10 tokens are inspected; any token
    /// among them other than a group start or a control word means a normal RTF document.</summary>
    public static RtfEncapsulation Detect(ReadOnlyMemory<byte> rtf, MapiReaderOptions o, string? path, CancellationToken ct)
    {
        if (!rtf.Span.StartsWith("{\\rtf1"u8))
            return RtfEncapsulation.None;
        return Map(() =>
        {
            var t = new RtfTokenizer(rtf, Limits(o), ct);
            for (int i = 0; i < 10 && t.Read(); i++)
            {
                if (t.Kind == RtfTokenKind.GroupStart)
                    continue;
                if (t.Kind != RtfTokenKind.ControlWord)
                    return RtfEncapsulation.None;
                if (t.Is("fromhtml") && t.HasParameter && t.Parameter == 1)
                    return RtfEncapsulation.Html;
                if (t.Is("fromtext") && !t.HasParameter)
                    return RtfEncapsulation.Text;
            }
            return RtfEncapsulation.None;
        }, path);
    }

    /// <summary>The encapsulated content: the HTML (when <paramref name="html"/>) or the original plain text.</summary>
    public static string Extract(ReadOnlyMemory<byte> rtf, bool html, MapiReaderOptions o, string? path, CancellationToken ct,
        List<MapiWarning>? warnings = null) =>
        Map(() => new Reader(rtf, html, o, path, warnings, ct).Run(), path);

    private static T Map<T>(Func<T> f, string? path)
    {
        try
        {
            return f();
        }
        catch (RtfLimitExceededException ex)
        {
            MapiLimit limit = ex.Limit switch
            {
                RtfLimit.GroupDepth => MapiLimit.RtfGroupDepth,
                RtfLimit.Tokens => MapiLimit.RtfTokens,
                _ => MapiLimit.RtfDecompressedBytes,
            };
            throw new MapiLimitExceededException(limit, ex.Maximum, ex.Actual,
                $"The RTF body is over a limit ({ex.Limit}) at byte {ex.Offset}.", path);
        }
        catch (RtfFormatException ex)
        {
            throw new MapiFormatException($"The RTF body is malformed at byte {ex.Offset}: {ex.Message}", path, ex);
        }
    }

    private sealed class Reader
    {
        private readonly RtfTokenizer _t;
        private readonly bool _html;
        private readonly StringBuilder _out = new();
        private readonly List<GroupState> _stack = new();
        private readonly Dictionary<int, int> _fontCodePages = new();
        private readonly HashSet<int> _fontsWithCpg = new();
        private int? _defaultFont;
        private readonly List<byte> _pending = new();
        private int _pendingCodePage = -1;
        private int _defaultCodePage = 1252;
        private bool _ansiCpgSeen;
        private int _fallbackToSkip;
        private int? _fontBeingDefined;

        // D-505 warnings: a count and the first offset per code; per destination name for text destinations.
        private readonly string? _path;
        private readonly List<MapiWarning>? _warnings;
        private readonly Dictionary<MapiWarningCode, (int Count, long Offset)> _counts = new();
        private readonly SortedDictionary<string, (int Count, long Offset)> _textDestinations = new(StringComparer.Ordinal);
        private readonly List<(string Text, long Offset)> _fieldInstructions = new();
        private readonly List<byte> _fieldBytes = new();
        private readonly StringBuilder _fieldText = new();
        private long _fieldOffset;
        private readonly Dictionary<int, int> _fontCharsetsWithoutCodePage = new();   // font -> \fcharset
        private readonly SortedDictionary<int, (int Charset, long Offset)> _charsetFontsUsed = new();
        private readonly List<UnknownDestination> _unknownDestinations = new();
        private readonly SortedDictionary<string, (int Count, long Offset)> _dynamicWords = new(StringComparer.Ordinal);

        public Reader(ReadOnlyMemory<byte> rtf, bool html, MapiReaderOptions o, string? path, List<MapiWarning>? warnings, CancellationToken ct)
        {
            _t = new RtfTokenizer(rtf, Limits(o), ct);
            _html = html;
            _path = path;
            _warnings = warnings;
            _stack.Add(new GroupState());
        }

        private void Count(MapiWarningCode code) =>
            _counts[code] = _counts.TryGetValue(code, out var c) ? (c.Count + 1, c.Offset) : (1, _t.Offset);

        private GroupState S => _stack[^1];

        public string Run()
        {
            while (_t.Read())
            {
                switch (_t.Kind)
                {
                    case RtfTokenKind.GroupStart:
                        Flush();
                        _fallbackToSkip = 0;
                        _stack.Add(S.Copy());
                        if (S.Mode == Mode.FontTable)
                            _fontBeingDefined = null;
                        break;

                    case RtfTokenKind.GroupEnd:
                        Flush();
                        _fallbackToSkip = 0;
                        if (_stack.Count > 1)
                        {
                            bool wasField = S.Mode == Mode.FieldInstruction;
                            _stack.RemoveAt(_stack.Count - 1);
                            if (wasField && S.Mode != Mode.FieldInstruction)
                                EndFieldInstruction();
                        }
                        break;

                    case RtfTokenKind.ControlWord:
                        ControlWord();
                        S.FirstToken = false;
                        break;

                    case RtfTokenKind.ControlSymbol:
                        ControlSymbol();
                        if (_t.Symbol != '*')
                            S.FirstToken = false;
                        break;

                    case RtfTokenKind.HexByte:
                        S.FirstToken = false;
                        if (S.Mode == Mode.FieldInstruction) { _fieldBytes.Add(_t.HexValue); break; }
                        MarkUnknownText();
                        if (Skipping) break;
                        if (ConsumeFallback()) break;
                        AddByte(_t.HexValue);
                        break;

                    case RtfTokenKind.Text:
                        S.FirstToken = false;
                        if (S.Mode == Mode.FieldInstruction) { foreach (byte b in _t.Data.Span) _fieldBytes.Add(b); break; }
                        foreach (byte b in _t.Data.Span)
                            if (b is not ((byte)' ' or (byte)'\r' or (byte)'\n' or (byte)'\t')) { MarkUnknownText(); break; }
                        if (Skipping) break;
                        foreach (byte b in _t.Data.Span)
                        {
                            if (ConsumeFallback()) continue;
                            AddByte(b);
                        }
                        break;

                    case RtfTokenKind.Binary:
                        S.FirstToken = false; // \bin data is never text
                        if (!Skipping) Count(MapiWarningCode.BinaryOmitted);
                        break;
                }
            }
            Flush();
            if (S.Mode == Mode.FieldInstruction)
                EndFieldInstruction();
            if (_warnings is not null)
                Report();
            return _out.ToString();
        }

        /// <summary>D-523 (N-1): text met inside an unknown \* destination that is being skipped.</summary>
        private void MarkUnknownText()
        {
            if (S.Mode == Mode.Skip && S.Unknown is { } u) u.HasText = true;
        }

        private void CountOmittedDestination(string name)
        {
            if (PictureDestinations.Contains(name)) Count(MapiWarningCode.PictureOmitted);
            else if (ObjectDestinations.Contains(name)) Count(MapiWarningCode.ObjectOmitted);
            else if (TextDestinations.Contains(name))
                _textDestinations[name] = _textDestinations.TryGetValue(name, out var c) ? (c.Count + 1, c.Offset) : (1, _t.Offset);
        }

        private void StartFieldInstruction(GroupState s)
        {
            s.Mode = Mode.FieldInstruction;
            _fieldOffset = _t.Offset;
        }

        private void EndFieldInstruction()
        {
            FlushField();
            _fieldInstructions.Add((_fieldText.ToString(), _fieldOffset));
            _fieldText.Clear();
        }

        private void FlushField()
        {
            if (_fieldBytes.Count == 0) return;
            Encoding e = CodePages.TryGet(_defaultCodePage) ?? CodePages.TryGet(1252)!;
            _fieldText.Append(e.GetString(_fieldBytes.ToArray()));
            _fieldBytes.Clear();
        }

        private void Report()
        {
            void Add(MapiWarningCode code, string what)
            {
                if (_counts.TryGetValue(code, out var c))
                    _warnings!.Add(new MapiWarning(code, _path, c.Offset, $"{c.Count} {what}"));
            }
            Add(MapiWarningCode.PictureOmitted, "picture group(s) outside \\htmlrtf are not in the output.");
            Add(MapiWarningCode.ObjectOmitted, "embedded object group(s) outside \\htmlrtf are not in the output.");
            Add(MapiWarningCode.BinaryOmitted, "\\bin data block(s) outside \\htmlrtf are not in the output.");
            foreach (var (text, offset) in _fieldInstructions)
                _warnings!.Add(new MapiWarning(MapiWarningCode.FieldInstructionOmitted, _path, offset,
                    "A field instruction is not in the output (its result is). The instruction as stored: " + text));
            foreach (var kv in _textDestinations)
                _warnings!.Add(new MapiWarning(MapiWarningCode.TextDestinationOmitted, _path, kv.Value.Offset,
                    $"{kv.Value.Count} \\{kv.Key} destination(s) holding readable text are not in the output."));
            foreach (var g in _unknownDestinations.Where(u => u.HasText).GroupBy(u => u.Name, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
                _warnings!.Add(new MapiWarning(MapiWarningCode.TextDestinationOmitted, _path, g.First().Offset,
                    g.Key == "ud"
                        ? $"{g.Count()} \\*\\ud destination(s), the Unicode copy of \\upr text, are not in the output; the ANSI copy before each is."
                        : $"{g.Count()} \\*\\{g.Key} destination(s) holding text are not in the output: the reader doesn't know them, and RTF says a reader skips such a destination."));
            Add(MapiWarningCode.StructureOmitted, "page, section, column, cell or row break(s) have no counterpart in the output.");
            if (_dynamicWords.Count > 0)
                _warnings!.Add(new MapiWarning(MapiWarningCode.DynamicValueOmitted, _path, _dynamicWords.Values.Min(v => v.Offset),
                    string.Join(", ", _dynamicWords.Select(kv => $"\\{kv.Key} x{kv.Value.Count}"))
                    + ": these stand for a value worked out when a document is shown (a date, a time, a page or note number). The RTF stores no value, so nothing is in the output."));
            Add(MapiWarningCode.MhtmlTagSkipped, "\\*\\mhtmltag group(s) skipped, as [MS-OXRTFEX] 2.1.3.1.5 says a reader should.");
            Add(MapiWarningCode.InvalidBytesReplaced, "run(s) of text held bytes the code page cannot decode; they became U+FFFD.");
            foreach (var kv in _charsetFontsUsed)
                _warnings!.Add(new MapiWarning(MapiWarningCode.RtfCharsetWithoutCodePage, _path, kv.Value.Offset,
                    $"Text in font {kv.Key}, whose \\fcharset {kv.Value.Charset} names no code page, was decoded with the default code page {_defaultCodePage}."));
            if (_t.EndedInsideGroup)
                _warnings!.Add(new MapiWarning(MapiWarningCode.RtfTruncated, _path, null, "The RTF ends inside a group; what was read is returned."));
            if (_t.HasTrailingBytes)
                _warnings!.Add(new MapiWarning(MapiWarningCode.RtfTrailingBytes, _path, null, "Bytes follow the RTF's outermost group; they are not read."));
        }

        /// <summary>True when content in the current state is not copied.</summary>
        private bool Skipping => S.Mode is Mode.Skip or Mode.FontTable or Mode.FieldInstruction || (S.Mode == Mode.Normal && _html && S.HtmlRtf);

        private void ControlWord()
        {
            GroupState s = S;
            string name = _t.Name;

            // Destination keywords: only as the first control word of a group (after an optional \*).
            if (s.FirstToken && s.Mode != Mode.Skip)
            {
                if (s.StarSeen)
                {
                    if (_html && name == "htmltag" && s.Mode != Mode.HtmlTag)
                    {
                        Flush();
                        s.Mode = Mode.HtmlTag;
                        return;
                    }
                    if (!(s.Mode == Mode.HtmlTag && name == "htmltag"))
                    {
                        if (_html && name == "mhtmltag" && !Skipping)
                            Count(MapiWarningCode.MhtmlTagSkipped);
                        if (name == "fldinst" && !Skipping)
                        {
                            StartFieldInstruction(s);
                            return;
                        }
                        if (!Skipping)
                        {
                            CountOmittedDestination(name); // a known destination written with \* (e.g. \*\shppict)
                            if (!SkippedDestinations.Contains(name) && !KnownMetadataDestinations.Contains(name)
                                && !PictureDestinations.Contains(name) && !ObjectDestinations.Contains(name)
                                && !TextDestinations.Contains(name))
                            {
                                // D-523 (N-1): unknown, so skipped as RTF says; reported at the end if it held text.
                                var u = new UnknownDestination { Name = name, Offset = _t.Offset };
                                _unknownDestinations.Add(u);
                                s.Unknown = u;
                            }
                        }
                        s.Mode = Mode.Skip; // ignorable destinations, \*\mhtmltag included ([MS-OXRTFEX] 2.1.3.1.5)
                        return;
                    }
                }
                if (name == "fonttbl")
                {
                    s.Mode = Mode.FontTable;
                    _fontBeingDefined = null;
                    return;
                }
                if (SkippedDestinations.Contains(name) && s.Mode != Mode.FontTable)
                {
                    if (!Skipping)
                    {
                        if (name == "fldinst")
                        {
                            StartFieldInstruction(s);
                            return;
                        }
                        CountOmittedDestination(name);
                    }
                    s.Mode = Mode.Skip;
                    return;
                }
            }
            if (s.Mode == Mode.Skip)
            {
                if (name == "u" && _t.HasParameter) MarkUnknownText();
                return;
            }
            if (s.Mode == Mode.FieldInstruction)
            {
                if (name == "u" && _t.HasParameter)
                {
                    FlushField();
                    _fieldText.Append((char)((_t.Parameter < 0 ? _t.Parameter + 65536 : _t.Parameter) & 0xFFFF));
                }
                return;
            }

            // State that applies everywhere (also while \htmlrtf suppresses output).
            switch (name)
            {
                case "ansicpg" when _t.HasParameter:
                    if (CodePages.TryGet(_t.Parameter) is not null) { _defaultCodePage = _t.Parameter; _ansiCpgSeen = true; }
                    return;
                case "ansi" or "mac" or "pc" or "pca" when !_ansiCpgSeen:
                    if (RtfCharsets.FromCharacterSetWord(name) is int cs) _defaultCodePage = cs;
                    return;
                case "uc" when _t.HasParameter:
                    s.UcSkip = Math.Max(0, _t.Parameter);
                    return;
            }

            if (s.Mode == Mode.FontTable)
            {
                switch (name)
                {
                    case "f" when _t.HasParameter: _fontBeingDefined = _t.Parameter; break;
                    case "fcharset" when _t.HasParameter && _fontBeingDefined is int fc:
                        if (RtfCharsets.ToCodePage(_t.Parameter) is int cp && !_fontsWithCpg.Contains(fc))
                            _fontCodePages[fc] = cp;
                        else if (RtfCharsets.ToCodePage(_t.Parameter) is null && _t.Parameter != 1) // 1 is DEFAULT_CHARSET
                            _fontCharsetsWithoutCodePage[fc] = _t.Parameter;
                        break;
                    case "cpg" when _t.HasParameter && _fontBeingDefined is int fp:
                        // \cpg names the code page directly and wins over \fcharset (RTF 1.9.1).
                        if (CodePages.TryGet(_t.Parameter) is not null) { _fontCodePages[fp] = _t.Parameter; _fontsWithCpg.Add(fp); }
                        break;
                }
                return;
            }

            if (name == "f" && _t.HasParameter)
            {
                s.Font = _t.Parameter; // tracked even inside \htmlrtf ([MS-OXRTFEX] 2.2.3.2)
                return;
            }
            if (name == "deff" && _t.HasParameter)
            {
                _defaultFont = _t.Parameter;
                s.Font ??= _t.Parameter;
                return;
            }
            if (name == "plain")
            {
                s.Font = _defaultFont; // \plain resets character formatting, the font to the default font
                return;
            }

            if (_html && s.Mode == Mode.Normal && name == "htmlrtf")
            {
                s.HtmlRtf = !_t.HasParameter || _t.Parameter != 0;
                return;
            }
            if (Skipping)
                return;

            if (StructureWords.Contains(name))
            {
                Count(MapiWarningCode.StructureOmitted);
                return;
            }
            if (DynamicWords.Contains(name))
            {
                _dynamicWords[name] = _dynamicWords.TryGetValue(name, out var d) ? (d.Count + 1, d.Offset) : (1, _t.Offset);
                return;
            }

            if (name == "u" && _t.HasParameter)
            {
                int code = _t.Parameter < 0 ? _t.Parameter + 65536 : _t.Parameter;
                Emit((char)(code & 0xFFFF));
                _fallbackToSkip = s.UcSkip;
                return;
            }

            string? text = name switch
            {
                "par" or "line" => "\r\n",
                "tab" => "\t",
                "lquote" => "‘",
                "rquote" => "’",
                "ldblquote" => "“",
                "rdblquote" => "”",
                "bullet" => "•",
                "endash" => "–",
                "emdash" => "—",
                "enspace" => " ",
                "emspace" => " ",
                "qmspace" => " ",
                // D-505 (D4): RTF 1.9.1's character control words, rendered as their characters.
                "zwj" => "\u200D",
                "zwnj" => "\u200C",
                "zwbo" => "\u200B",
                "zwnbo" => "\uFEFF",
                "ltrmark" => "\u200E",
                "rtlmark" => "\u200F",
                _ => null,
            };
            if (text is not null)
            {
                if (ConsumeFallback()) return;
                Emit(text);
            }
        }

        private void ControlSymbol()
        {
            char c = _t.Symbol;
            if (c == '*')
            {
                S.StarSeen = S.FirstToken;
                return;
            }
            if (S.Mode == Mode.FieldInstruction)
            {
                if (c is '{' or '}' or '\\') _fieldBytes.Add((byte)c);
                return;
            }
            if (Skipping)
                return;
            string? text = c switch
            {
                '{' => "{",
                '}' => "}",
                '\\' => "\\",
                '\n' => "\r\n",           // a backslash before CR or LF is \par
                '~' => " ",          // non-breaking space
                // [MS-OXRTFEX] 2.1.3.1.4.2 maps \_ to "&shy;" in HTML; in plain text RTF 1.9.1's non-breaking hyphen.
                '_' => _html ? "­" : "‑",
                '-' => "­",          // optional hyphen
                _ => null,                // \: \| and others have no text
            };
            if (text is null)
                return;
            if (ConsumeFallback()) return;
            if (c is '{' or '}' or '\\')
                AddByte((byte)c);
            else
                Emit(text);
        }

        /// <summary>Skips one character of a <c>\uN</c> fallback; true if this character was part of it.</summary>
        private bool ConsumeFallback()
        {
            if (_fallbackToSkip <= 0) return false;
            _fallbackToSkip--;
            return true;
        }

        private int CurrentCodePage()
        {
            if (S.Mode == Mode.HtmlTag)
                return _defaultCodePage; // [MS-OXRTFEX] 2.2.3.2: HTMLTAG content uses the default RTF code page
            if (S.Font is int f && _fontCodePages.TryGetValue(f, out int cp))
                return cp;
            return _defaultCodePage;
        }

        private void AddByte(byte b)
        {
            if (S.Mode != Mode.HtmlTag && S.Font is int font && !_fontCodePages.ContainsKey(font)
                && _fontCharsetsWithoutCodePage.TryGetValue(font, out int charset) && !_charsetFontsUsed.ContainsKey(font))
                _charsetFontsUsed[font] = (charset, _t.Offset);
            int cp = CurrentCodePage();
            if (cp != _pendingCodePage)
            {
                Flush();
                _pendingCodePage = cp;
            }
            _pending.Add(b);
        }

        private void Emit(string s)
        {
            Flush();
            _out.Append(s);
        }

        private void Emit(char c)
        {
            Flush();
            _out.Append(c);
        }

        private void Flush()
        {
            if (_pending.Count == 0) return;
            // Every code page here was checked when the RTF named it (\ansicpg, \cpg) or comes from RtfCharsets' table,
            // all of which decode; 1252 is the RTF default.
            Encoding e = CodePages.TryGet(_pendingCodePage) ?? CodePages.TryGet(1252)!;
            byte[] bytes = _pending.ToArray();
            var strict = (Encoding)e.Clone();
            strict.DecoderFallback = DecoderFallback.ExceptionFallback;
            try
            {
                _out.Append(strict.GetString(bytes));
            }
            catch (DecoderFallbackException)
            {
                Count(MapiWarningCode.InvalidBytesReplaced);
                _out.Append(e.GetString(bytes)); // CodePages' encodings replace with U+FFFD
            }
            _pending.Clear();
        }
    }
}

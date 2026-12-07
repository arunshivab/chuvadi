using System;
using System.Collections.Generic;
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

    private enum Mode
    {
        Normal,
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

        public GroupState Copy() => new() { Mode = Mode, HtmlRtf = HtmlRtf, Font = Font, UcSkip = UcSkip };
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
    public static string Extract(ReadOnlyMemory<byte> rtf, bool html, MapiReaderOptions o, string? path, CancellationToken ct) =>
        Map(() => new Reader(rtf, html, o, ct).Run(), path);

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

        public Reader(ReadOnlyMemory<byte> rtf, bool html, MapiReaderOptions o, CancellationToken ct)
        {
            _t = new RtfTokenizer(rtf, Limits(o), ct);
            _html = html;
            _stack.Add(new GroupState());
        }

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
                            _stack.RemoveAt(_stack.Count - 1);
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
                        if (Skipping) break;
                        if (ConsumeFallback()) break;
                        AddByte(_t.HexValue);
                        break;

                    case RtfTokenKind.Text:
                        S.FirstToken = false;
                        if (Skipping) break;
                        foreach (byte b in _t.Data.Span)
                        {
                            if (ConsumeFallback()) continue;
                            AddByte(b);
                        }
                        break;

                    case RtfTokenKind.Binary:
                        S.FirstToken = false; // \bin data is never text
                        break;
                }
            }
            Flush();
            return _out.ToString();
        }

        /// <summary>True when content in the current state is not copied.</summary>
        private bool Skipping => S.Mode is Mode.Skip or Mode.FontTable || (S.Mode == Mode.Normal && _html && S.HtmlRtf);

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
                    s.Mode = Mode.Skip;
                    return;
                }
            }
            if (s.Mode == Mode.Skip)
                return;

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
            Encoding e = CodePages.TryGet(_pendingCodePage) ?? CodePages.TryGet(1252)!;
            _out.Append(e.GetString(_pending.ToArray()));
            _pending.Clear();
        }
    }
}

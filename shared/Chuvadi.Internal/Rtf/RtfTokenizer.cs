using System;
using System.Text;
using System.Threading;

namespace Chuvadi.Internal.Rtf;

/// <summary>The kind of the current <see cref="RtfTokenizer"/> token.</summary>
internal enum RtfTokenKind
{
    /// <summary>Before the first <see cref="RtfTokenizer.Read"/>.</summary>
    None = 0,
    /// <summary><c>{</c>. <see cref="RtfTokenizer.Depth"/> is the depth inside the new group.</summary>
    GroupStart,
    /// <summary><c>}</c>. <see cref="RtfTokenizer.Depth"/> is the depth after the group closed.</summary>
    GroupEnd,
    /// <summary><c>\word</c> or <c>\wordN</c>: <see cref="RtfTokenizer.Name"/>, <see cref="RtfTokenizer.HasParameter"/>, <see cref="RtfTokenizer.Parameter"/>.</summary>
    ControlWord,
    /// <summary><c>\</c> and one non-letter: <see cref="RtfTokenizer.Symbol"/> (<c>\{</c>, <c>\}</c> and <c>\\</c> are literal characters; <c>\</c> before CR or LF gives '\n', which RTF reads as \par).</summary>
    ControlSymbol,
    /// <summary><c>\'hh</c>: <see cref="RtfTokenizer.HexValue"/>, a byte in the current code page.</summary>
    HexByte,
    /// <summary>A run of plain bytes, CR and LF excluded (RTF ignores them): <see cref="RtfTokenizer.Data"/>, undecoded.</summary>
    Text,
    /// <summary><c>\binN</c> and its N bytes: <see cref="RtfTokenizer.Data"/> (<see cref="RtfTokenizer.Parameter"/> is N).</summary>
    Binary,
    /// <summary>The input ended, or the outermost group closed (see <see cref="RtfTokenizer.StopAfterOutermostGroup"/>).</summary>
    EndOfInput,
}

/// <summary>
/// A pull-style, non-recursive RTF lexer (RTF 1.9.1 §"RTF syntax"), shared by Docs.Conversion (RTF import) and Mail.Msg
/// (MS-OXRTFEX de-encapsulation). It returns tokens over the input bytes in place; it does no code-page decoding and
/// knows no destinations: consumers do both. Text, hex bytes and binary data are returned exactly as stored.
///
/// <para>Checked: group depth, token count, input size, each <c>\binN</c> against both its limit and the bytes left,
/// control-word length (32) and parameters (at most 10 digits, 32-bit range), <c>\'</c> escapes, and a <c>}</c> with no
/// open group. A <see cref="CancellationToken"/> is checked every 4,096 tokens.</para>
///
/// <para>Errors: <see cref="RtfFormatException"/> (reason code and byte offset), <see cref="RtfLimitExceededException"/>,
/// <see cref="OperationCanceledException"/>. Nothing else escapes for any input. Not thread-safe: one tokenizer per reader.</para>
/// </summary>
internal sealed class RtfTokenizer
{
    private const int MaxControlWordLength = 32;
    private const int CancelEvery = 4096;

    private readonly ReadOnlyMemory<byte> _input;
    private readonly RtfLimits _limits;
    private readonly CancellationToken _ct;
    private int _pos;
    private int _nameStart, _nameLength;
    private string? _name;
    private bool _ended;

    public RtfTokenizer(ReadOnlyMemory<byte> input, RtfLimits? limits = null, CancellationToken cancellationToken = default)
    {
        _limits = limits ?? new RtfLimits();
        _limits.Validate();
        if (_limits.MaxInputBytes is long max && input.Length > max)
            throw new RtfLimitExceededException(RtfLimit.InputBytes, max, input.Length, 0);
        _input = input;
        _ct = cancellationToken;
        _ct.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// When true (the default), the tokenizer ends once the outermost group closes, as Word does, and ignores what follows
    /// (often NULs or a second copy). When false, it reads on to the end of the input.
    /// </summary>
    public bool StopAfterOutermostGroup { get; init; } = true;

    public RtfTokenKind Kind { get; private set; }

    /// <summary>Groups open after the current token.</summary>
    public int Depth { get; private set; }

    /// <summary>The byte offset where the current token starts.</summary>
    public int Offset { get; private set; }

    /// <summary>Tokens returned so far.</summary>
    public long TokenCount { get; private set; }

    /// <summary>True when the input ended with groups still open (Word reads such files; consumers decide).</summary>
    public bool EndedInsideGroup { get; private set; }

    /// <summary>True when bytes followed the outermost group's end and were ignored.</summary>
    public bool HasTrailingBytes { get; private set; }

    /// <summary>The control word's letters, exactly as written (case kept).</summary>
    public string Name => _name ??= Kind == RtfTokenKind.ControlWord || Kind == RtfTokenKind.Binary
        ? Encoding.ASCII.GetString(_input.Span.Slice(_nameStart, _nameLength))
        : "";

    /// <summary>True when the control word had a numeric parameter.</summary>
    public bool HasParameter { get; private set; }

    /// <summary>The control word's parameter (0 when none).</summary>
    public int Parameter { get; private set; }

    /// <summary>The control symbol's character.</summary>
    public char Symbol { get; private set; }

    /// <summary>The <c>\'hh</c> byte.</summary>
    public byte HexValue { get; private set; }

    /// <summary>A text run's bytes or a <c>\bin</c> block, in place.</summary>
    public ReadOnlyMemory<byte> Data { get; private set; }

    /// <summary>True when the current control word's name equals <paramref name="word"/> (ordinal, as RTF is case-sensitive).</summary>
    public bool Is(string word)
    {
        if (Kind != RtfTokenKind.ControlWord || word.Length != _nameLength) return false;
        var s = _input.Span.Slice(_nameStart, _nameLength);
        for (int i = 0; i < s.Length; i++) if (s[i] != word[i]) return false;
        return true;
    }

    /// <summary>True when <paramref name="header"/> starts with <c>{\rtf</c>. A sniff only.</summary>
    public static bool IsRtf(ReadOnlySpan<byte> header) =>
        header.Length >= 5 && header[0] == '{' && header[1] == '\\' && header[2] == 'r' && header[3] == 't' && header[4] == 'f';

    /// <summary>Moves to the next token; false at the end (then <see cref="Kind"/> is <see cref="RtfTokenKind.EndOfInput"/>).</summary>
    public bool Read()
    {
        _name = null;
        HasParameter = false;
        Parameter = 0;
        Data = default;
        if (_ended) { Kind = RtfTokenKind.EndOfInput; return false; }

        var span = _input.Span;
        // CR and LF between tokens are ignored.
        while (_pos < span.Length && (span[_pos] == '\r' || span[_pos] == '\n')) _pos++;
        if (_pos >= span.Length)
        {
            End(insideGroup: Depth > 0);
            return false;
        }

        Count();
        Offset = _pos;
        byte b = span[_pos];
        switch (b)
        {
            case (byte)'{':
                _pos++;
                Depth++;
                if (_limits.MaxGroupDepth is int md && Depth > md)
                    throw new RtfLimitExceededException(RtfLimit.GroupDepth, md, Depth, Offset);
                Kind = RtfTokenKind.GroupStart;
                return true;

            case (byte)'}':
                if (Depth == 0) throw new RtfFormatException(RtfError.UnbalancedGroupEnd, "A '}' closes no group.", _pos);
                _pos++;
                Depth--;
                Kind = RtfTokenKind.GroupEnd;
                if (Depth == 0 && StopAfterOutermostGroup)
                {
                    _ended = true;
                    for (int i = _pos; i < span.Length; i++)
                        if (span[i] is not ((byte)'\r' or (byte)'\n' or 0 or (byte)' ')) { HasTrailingBytes = true; break; }
                }
                return true;

            case (byte)'\\':
                ReadControl(span);
                return true;

            default:
            {
                int start = _pos;
                while (_pos < span.Length && span[_pos] is not ((byte)'\\' or (byte)'{' or (byte)'}' or (byte)'\r' or (byte)'\n')) _pos++;
                Data = _input.Slice(start, _pos - start);
                Kind = RtfTokenKind.Text;
                return true;
            }
        }
    }

    /// <summary>
    /// Skips the rest of the group the tokenizer is in (for a destination the consumer ignores, such as <c>\*</c> or
    /// <c>\pict</c>) and stops on its <see cref="RtfTokenKind.GroupEnd"/>. Skipped tokens still count against
    /// <see cref="RtfLimits.MaxTokens"/>, and <c>\bin</c> blocks are stepped over by length, so braces inside them
    /// are not misread.
    /// </summary>
    public void SkipGroup()
    {
        int target = Depth - 1;
        if (target < 0) throw new InvalidOperationException("Not inside a group.");
        while (Read())
            if (Kind == RtfTokenKind.GroupEnd && Depth == target) return;
    }

    private void End(bool insideGroup)
    {
        _ended = true;
        EndedInsideGroup = insideGroup;
        Kind = RtfTokenKind.EndOfInput;
        Offset = _pos;
    }

    private void Count()
    {
        TokenCount++;
        if (_limits.MaxTokens is long mt && TokenCount > mt)
            throw new RtfLimitExceededException(RtfLimit.Tokens, mt, TokenCount, _pos);
        if (TokenCount % CancelEvery == 0) _ct.ThrowIfCancellationRequested();
    }

    private void ReadControl(ReadOnlySpan<byte> span)
    {
        int start = _pos;
        _pos++; // the backslash
        if (_pos >= span.Length)
        {
            // A lone backslash at the very end of the input: a control symbol whose character is NUL.
            Kind = RtfTokenKind.ControlSymbol;
            Symbol = '\0';
            return;
        }
        byte c = span[_pos];
        if (IsLetter(c))
        {
            int nameStart = _pos;
            while (_pos < span.Length && IsLetter(span[_pos]))
            {
                _pos++;
                if (_pos - nameStart > MaxControlWordLength)
                    throw new RtfFormatException(RtfError.ControlWordTooLong, "A control word is longer than 32 letters.", start);
            }
            _nameStart = nameStart;
            _nameLength = _pos - nameStart;

            bool negative = false;
            int digitsStart;
            if (_pos < span.Length && span[_pos] == '-' && _pos + 1 < span.Length && IsDigit(span[_pos + 1]))
            {
                negative = true;
                _pos++;
            }
            digitsStart = _pos;
            long value = 0;
            while (_pos < span.Length && IsDigit(span[_pos]))
            {
                if (_pos - digitsStart >= 10)
                    throw new RtfFormatException(RtfError.InvalidParameter, "A control word's parameter has more than 10 digits.", start);
                value = value * 10 + (span[_pos] - '0');
                _pos++;
            }
            if (_pos > digitsStart)
            {
                if (negative) value = -value;
                if (value < int.MinValue || value > int.MaxValue)
                    throw new RtfFormatException(RtfError.InvalidParameter, "A control word's parameter is outside the 32-bit range.", start);
                HasParameter = true;
                Parameter = (int)value;
            }
            // A space delimiter belongs to the control word.
            if (_pos < span.Length && span[_pos] == ' ') _pos++;

            if (_nameLength == 3 && span[nameStart] == 'b' && span[nameStart + 1] == 'i' && span[nameStart + 2] == 'n')
            {
                long n = HasParameter ? Parameter : 0;
                if (n < 0)
                    throw new RtfFormatException(RtfError.InvalidBinary, "\\bin has a negative length.", start);
                if (_limits.MaxBinaryBytes is long mb && n > mb)
                    throw new RtfLimitExceededException(RtfLimit.BinaryBytes, mb, n, start);
                if (n > span.Length - _pos)
                    throw new RtfFormatException(RtfError.InvalidBinary, "\\bin" + n + " runs past the end of the input.", start);
                Data = _input.Slice(_pos, (int)n);
                _pos += (int)n;
                Kind = RtfTokenKind.Binary;
                return;
            }
            Kind = RtfTokenKind.ControlWord;
            return;
        }

        if (c == '\'')
        {
            if (_pos + 2 >= span.Length)
                throw new RtfFormatException(RtfError.InvalidHexEscape, "A \\' escape is cut off by the end of the input.", start);
            int hi = Hex(span[_pos + 1]), lo = Hex(span[_pos + 2]);
            if (hi < 0 || lo < 0)
                throw new RtfFormatException(RtfError.InvalidHexEscape, "A \\' escape is not followed by two hex digits.", start);
            _pos += 3;
            HexValue = (byte)(hi * 16 + lo);
            Kind = RtfTokenKind.HexByte;
            return;
        }

        _pos++;
        Kind = RtfTokenKind.ControlSymbol;
        Symbol = c is (byte)'\r' or (byte)'\n' ? '\n' : (char)c;
    }

    private static bool IsLetter(byte b) => (uint)((b | 0x20) - 'a') <= 'z' - 'a';
    private static bool IsDigit(byte b) => (uint)(b - '0') <= 9;

    private static int Hex(byte b) => b switch
    {
        >= (byte)'0' and <= (byte)'9' => b - '0',
        >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
        >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
        _ => -1,
    };
}

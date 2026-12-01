using System;
using System.Text;
using System.Text.Unicode;

namespace Chuvadi.Internal.Text;

/// <summary>How <see cref="TextEncodingDetector.Detect"/> chose the encoding.</summary>
internal enum EncodingSource
{
    /// <summary>A byte order mark at the start of the bytes.</summary>
    Bom,

    /// <summary>The caller's encoding (for example a MIME charset or a user's choice).</summary>
    Caller,

    /// <summary>The encoding the file format's specification requires (for example UTF-8 for vCard 4.0).</summary>
    Specification,

    /// <summary>The bytes are valid UTF-8 (strict check), so UTF-8 was used.</summary>
    Utf8Check,

    /// <summary>None of the above applied; the fallback encoding was used.</summary>
    Fallback,
}

/// <summary>The result of <see cref="TextEncodingDetector.Detect"/>.</summary>
/// <param name="Encoding">The encoding to decode with.</param>
/// <param name="Source">How it was chosen.</param>
/// <param name="BomLength">The number of byte order mark bytes at the start (0 unless <paramref name="Source"/> is <see cref="EncodingSource.Bom"/>).
/// They are not part of the text: pass this value to <see cref="TextEncodingDetector.Decode"/>.</param>
internal readonly record struct EncodingDetection(Encoding Encoding, EncodingSource Source, int BomLength);

/// <summary>
/// Character-encoding detection and decoding for text from files and mail (D-424, D-429).
/// Pure BCL, no state, thread-safe; nothing is registered with <see cref="Encoding.RegisterProvider"/>.
/// </summary>
/// <remarks>
/// <para>Owner: the Markup chat (D-429). Users: Pim, Markup's plain-text reader, Layout's text import, Docs.</para>
/// <para>HTML does not use <see cref="Detect"/>: the HTML standard's order is BOM (UTF-8 and UTF-16 only), the caller's
/// encoding, the <c>&lt;meta&gt;</c> prescan and then windows-1252, with no UTF-8 check. Markup's HTML parser keeps
/// that order and uses <see cref="TryGetBom"/> with <c>includeUtf32: false</c>.</para>
/// </remarks>
internal static class TextEncodingDetector
{
    /// <summary>
    /// Chooses the encoding for <paramref name="bytes"/>, in this order:
    /// <list type="number">
    /// <item>a byte order mark: UTF-8 <c>EF BB BF</c>, UTF-32LE <c>FF FE 00 00</c> (checked before UTF-16LE),
    /// UTF-32BE <c>00 00 FE FF</c>, UTF-16LE <c>FF FE</c>, UTF-16BE <c>FE FF</c>;</item>
    /// <item><paramref name="caller"/>, when not null;</item>
    /// <item><paramref name="specification"/>, when not null;</item>
    /// <item>UTF-8, when the bytes are valid UTF-8 (<see cref="IsValidUtf8"/>);</item>
    /// <item><paramref name="fallback"/>.</item>
    /// </list>
    /// A byte order mark wins over the caller's encoding. A partial byte order mark (for example <c>EF BB</c> alone)
    /// is not one. Encodings this method creates (BOM and UTF-8 check) decode bad bytes to U+FFFD; the caller's,
    /// specification's and fallback encodings are returned as given, and <see cref="Decode"/> never throws whichever
    /// encoding it is handed.
    /// </summary>
    /// <param name="bytes">The whole input, or at least all of it that the caller will decode.</param>
    /// <param name="caller">The caller's encoding, or null to detect.</param>
    /// <param name="fallback">The encoding to use when nothing else applies; normally <see cref="Windows1252"/>.</param>
    /// <param name="specification">The encoding the format's specification requires, or null when it requires none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fallback"/> is null.</exception>
    internal static EncodingDetection Detect(ReadOnlySpan<byte> bytes, Encoding? caller, Encoding fallback, Encoding? specification = null)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        if (TryGetBom(bytes, includeUtf32: true, out Encoding? bomEncoding, out int bomLength))
        {
            return new EncodingDetection(bomEncoding, EncodingSource.Bom, bomLength);
        }
        if (caller is not null)
        {
            return new EncodingDetection(caller, EncodingSource.Caller, 0);
        }
        if (specification is not null)
        {
            return new EncodingDetection(specification, EncodingSource.Specification, 0);
        }
        if (IsValidUtf8(bytes))
        {
            return new EncodingDetection(new UTF8Encoding(false, false), EncodingSource.Utf8Check, 0);
        }
        return new EncodingDetection(fallback, EncodingSource.Fallback, 0);
    }

    /// <summary>
    /// Recognises a byte order mark at the start of <paramref name="bytes"/>. With <paramref name="includeUtf32"/> false
    /// only the UTF-8 and UTF-16 marks count (the HTML standard's set), so <c>FF FE 00 00</c> is UTF-16LE followed by U+0000.
    /// The encoding returned decodes bad bytes to U+FFFD and has no preamble of its own.
    /// </summary>
    internal static bool TryGetBom(ReadOnlySpan<byte> bytes, bool includeUtf32, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Encoding? encoding, out int bomLength)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            encoding = new UTF8Encoding(false, false);
            bomLength = 3;
            return true;
        }
        if (includeUtf32 && bytes.Length >= 4)
        {
            if (bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
            {
                encoding = new UTF32Encoding(false, false, false);
                bomLength = 4;
                return true;
            }
            if (bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF)
            {
                encoding = new UTF32Encoding(true, false, false);
                bomLength = 4;
                return true;
            }
        }
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encoding = new UnicodeEncoding(false, false, false);
            bomLength = 2;
            return true;
        }
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encoding = new UnicodeEncoding(true, false, false);
            bomLength = 2;
            return true;
        }
        encoding = null;
        bomLength = 0;
        return false;
    }

    /// <summary>
    /// True when <paramref name="bytes"/> is well-formed UTF-8: no overlong forms, no encoded surrogates
    /// (<c>ED A0 80</c> to <c>ED BF BF</c>), nothing above U+10FFFF, no stray continuation bytes, and no sequence cut off at
    /// the end. Empty input is valid.
    /// </summary>
    internal static bool IsValidUtf8(ReadOnlySpan<byte> bytes) => Utf8.IsValid(bytes);

    /// <summary>
    /// Maps a WHATWG encoding label (for example a MIME <c>charset</c>) to an encoding with replacement fallbacks, or null
    /// when the label is unknown. See <see cref="WhatwgEncodings.GetEncoding"/>.
    /// </summary>
    internal static Encoding? GetEncoding(string label) => WhatwgEncodings.GetEncoding(label);

    /// <summary>windows-1252, the usual fallback; the real code page 1252 from the BCL.</summary>
    internal static Encoding Windows1252 => WhatwgEncodings.Windows1252;

    /// <summary>
    /// Decodes <paramref name="bytes"/> after skipping <paramref name="bomLength"/> bytes. Bad byte sequences become U+FFFD
    /// whatever fallback <paramref name="encoding"/> carries (it is cloned for the call, never changed), and
    /// <paramref name="replacementCount"/> is the number of bad sequences replaced. U+FFFD characters that were already
    /// in the text are not counted.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="encoding"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bomLength"/> is negative or longer than the input.</exception>
    internal static string Decode(ReadOnlySpan<byte> bytes, Encoding encoding, int bomLength, out int replacementCount)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        ArgumentOutOfRangeException.ThrowIfNegative(bomLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bomLength, bytes.Length);
        ReadOnlySpan<byte> body = bytes.Slice(bomLength);
        if (encoding is WhatwgEncodings.ReplacementEncoding)
        {
            // The WHATWG replacement encoding: any non-empty input is one error.
            replacementCount = body.IsEmpty ? 0 : 1;
            return body.IsEmpty ? string.Empty : "�";
        }
        if (body.IsEmpty)
        {
            replacementCount = 0;
            return string.Empty;
        }
        var counter = new CountingDecoderFallback();
        var e = (Encoding)encoding.Clone();
        e.DecoderFallback = counter;
        // Counting pass, then the decoding pass with the counter reset: some decoders consult the fallback while
        // counting as well as while decoding, so counting only the second pass keeps the number exact.
        int length = e.GetCharCount(body);
        counter.Count = 0;
        char[] chars = GC.AllocateUninitializedArray<char>(length);
        int written = e.GetChars(body, chars);
        replacementCount = counter.Count;
        return new string(chars, 0, written);
    }

    /// <summary>A per-call decoder fallback that writes U+FFFD for each bad sequence and counts them.</summary>
    private sealed class CountingDecoderFallback : DecoderFallback
    {
        internal int Count;

        public override int MaxCharCount => 1;

        public override DecoderFallbackBuffer CreateFallbackBuffer() => new Buffer(this);

        private sealed class Buffer : DecoderFallbackBuffer
        {
            private readonly CountingDecoderFallback _owner;
            private bool _pending;

            internal Buffer(CountingDecoderFallback owner) => _owner = owner;

            public override int Remaining => _pending ? 1 : 0;

            public override bool Fallback(byte[] bytesUnknown, int index)
            {
                _owner.Count++;
                _pending = true;
                return true;
            }

            public override char GetNextChar()
            {
                if (!_pending) return '\0';
                _pending = false;
                return '�';
            }

            public override bool MovePrevious() => false;

            public override void Reset() => _pending = false;
        }
    }
}

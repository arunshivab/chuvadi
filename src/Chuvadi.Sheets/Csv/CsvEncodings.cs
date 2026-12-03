using System;
using System.Text;
using System.Threading;

namespace Chuvadi.Sheets.Csv;

/// <summary>Encoding helpers for the CSV reader and writer. Code pages come from .NET's own CodePagesEncodingProvider,
/// used directly (never registered globally, so the host app's encodings are not changed).</summary>
internal static class CsvEncodings
{
    private static Encoding? _w1252;

    public static Encoding Windows1252 => _w1252 ??= CodePagesEncodingProvider.Instance.GetEncoding(1252)
        ?? throw new InvalidOperationException("Windows-1252 is not available on this platform.");

    public static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    /// <summary>The encoding a byte-order mark at the start names, and the mark's length; null when there is none.</summary>
    public static (Encoding? Encoding, int Length) DetectBom(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xFE && b[2] == 0 && b[3] == 0) return (new UTF32Encoding(false, false), 4);
        if (b.Length >= 4 && b[0] == 0 && b[1] == 0 && b[2] == 0xFE && b[3] == 0xFF) return (new UTF32Encoding(true, false), 4);
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return (Utf8NoBom, 3);
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return (new UnicodeEncoding(false, false), 2);
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return (new UnicodeEncoding(true, false), 2);
        return (null, 0);
    }

    /// <summary>True when the bytes are valid UTF-8; a sequence cut off at the very end counts as valid unless
    /// <paramref name="complete"/> (the bytes are the whole input).</summary>
    public static bool IsValidUtf8(ReadOnlySpan<byte> b, bool complete)
    {
        int i = 0;
        while (i < b.Length)
        {
            byte c = b[i];
            if (c < 0x80) { i++; continue; }
            int need; int min;
            if (c >= 0xC2 && c <= 0xDF) { need = 1; min = 0x80; }
            else if (c >= 0xE0 && c <= 0xEF) { need = 2; min = 0x800; }
            else if (c >= 0xF0 && c <= 0xF4) { need = 3; min = 0x10000; }
            else return false;
            if (i + need >= b.Length)
            {
                // The sequence is cut off by the end of the bytes.
                if (complete) return false;
                for (int k = i + 1; k < b.Length; k++) if ((b[k] & 0xC0) != 0x80) return false;
                return true;
            }
            int cp = c & (0x3F >> need);
            for (int k = 1; k <= need; k++)
            {
                byte d = b[i + k];
                if ((d & 0xC0) != 0x80) return false;
                cp = (cp << 6) | (d & 0x3F);
            }
            if (cp < min || cp > 0x10FFFF || (cp >= 0xD800 && cp <= 0xDFFF)) return false;
            i += need + 1;
        }
        return true;
    }

    /// <summary>A copy of <paramref name="encoding"/> that replaces bad bytes with U+FFFD and counts them.</summary>
    public static Encoding Counting(Encoding encoding, CountingDecoderFallback fallback)
    {
        var e = (Encoding)encoding.Clone();
        e.DecoderFallback = fallback;
        return e;
    }
}

/// <summary>Replaces each undecodable byte sequence with U+FFFD and counts the bytes.</summary>
internal sealed class CountingDecoderFallback : DecoderFallback
{
    private long _count;
    public long Count => Interlocked.Read(ref _count);
    public override int MaxCharCount => 1;
    public override DecoderFallbackBuffer CreateFallbackBuffer() => new Buffer(this);

    private sealed class Buffer : DecoderFallbackBuffer
    {
        private readonly CountingDecoderFallback _owner;
        private bool _pending;
        public Buffer(CountingDecoderFallback owner) => _owner = owner;
        public override int Remaining => _pending ? 1 : 0;
        public override bool Fallback(byte[] bytesUnknown, int index)
        {
            Interlocked.Add(ref _owner._count, bytesUnknown.Length);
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

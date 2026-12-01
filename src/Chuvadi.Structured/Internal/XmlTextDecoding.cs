using System;
using System.Text;

namespace Chuvadi.Structured.Internal;

/// <summary>
/// Decodes XML bytes to text ourselves, so that XmlReader is given a TextReader and no process-wide encoding
/// provider is ever registered. Order (XML 1.0 appendix F): byte-order mark, then the byte pattern of "&lt;?xml" in
/// UTF-16/UTF-32, then the encoding declaration, then UTF-8. Every decoder is strict: an invalid byte is a
/// <see cref="StructuredFormatException"/> (D-427 Q19), never U+FFFD.
/// </summary>
internal static class XmlTextDecoding
{
    internal static string Decode(byte[] data)
    {
        ReadOnlySpan<byte> b = data;
        Encoding? bomEncoding = null;
        int skip = 0;
        if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xFE && b[2] == 0 && b[3] == 0) { bomEncoding = new UTF32Encoding(false, false, true); skip = 4; }
        else if (b.Length >= 4 && b[0] == 0 && b[1] == 0 && b[2] == 0xFE && b[3] == 0xFF) { bomEncoding = new UTF32Encoding(true, false, true); skip = 4; }
        else if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) { bomEncoding = Utf8Strict; skip = 3; }
        else if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) { bomEncoding = new UnicodeEncoding(false, false, true); skip = 2; }
        else if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) { bomEncoding = new UnicodeEncoding(true, false, true); skip = 2; }

        Encoding encoding;
        if (bomEncoding is not null)
        {
            encoding = bomEncoding;
            string text = DecodeStrict(encoding, data, skip);
            string? declared = ReadDeclaredEncoding(text);
            if (declared is not null && !IsCompatible(declared, encoding))
                throw new StructuredFormatException(
                    $"The byte-order mark says {Describe(encoding)} but the XML declaration says encoding=\"{declared}\".");
            return text;
        }

        // No byte-order mark: UTF-16 or UTF-32 can still be recognised from "<?" (XML 1.0 appendix F).
        if (b.Length >= 4)
        {
            if (b[0] == 0x3C && b[1] == 0 && b[2] == 0 && b[3] == 0) return Checked(new UTF32Encoding(false, false, true), data);
            if (b[0] == 0 && b[1] == 0 && b[2] == 0 && b[3] == 0x3C) return Checked(new UTF32Encoding(true, false, true), data);
            if (b[0] == 0x3C && b[1] == 0 && b[2] == 0x3F && b[3] == 0) return Checked(new UnicodeEncoding(false, false, true), data);
            if (b[0] == 0 && b[1] == 0x3C && b[2] == 0 && b[3] == 0x3F) return Checked(new UnicodeEncoding(true, false, true), data);
        }

        // ASCII-compatible bytes: the declaration (if any) names the encoding; without one it is UTF-8.
        string? label = ReadDeclaredEncodingFromBytes(b);
        if (label is null || IsUtf8Label(label))
            return DecodeStrict(Utf8Strict, data, 0);
        if (IsUtf16Label(label) || IsUtf32Label(label))
            throw new StructuredFormatException(
                $"The XML declaration says encoding=\"{label}\", but the bytes are not UTF-16 or UTF-32 (no byte-order mark).");
        Encoding? legacy = ResolveLegacyLabel(label);
        if (legacy is null)
            throw new StructuredFormatException($"The XML declaration names an encoding that is not supported: \"{label}\".");
        return DecodeStrict(legacy, data, 0);
    }

    /// <summary>
    /// A non-Unicode label (windows-1252, iso-8859-*, shift_jis …) through the WHATWG label table of the shared encoding
    /// detector (owner: the Markup chat, D-429), made strict: a byte the encoding does not define is refused (Q19).
    /// The WHATWG "replacement" encoding (labels such as iso-2022-kr) decodes nothing, so it is refused too.
    /// </summary>
    private static Encoding? ResolveLegacyLabel(string label)
    {
        Encoding? e = Chuvadi.Internal.Text.TextEncodingDetector.GetEncoding(label);
        if (e is null || e is Chuvadi.Internal.Text.WhatwgEncodings.ReplacementEncoding) return null;
        var strict = (Encoding)e.Clone();
        strict.DecoderFallback = DecoderFallback.ExceptionFallback;
        return strict;
    }

    private static readonly UTF8Encoding Utf8Strict = new(false, true);

    private static string Checked(Encoding encoding, byte[] data)
    {
        string text = DecodeStrict(encoding, data, 0);
        string? declared = ReadDeclaredEncoding(text);
        if (declared is not null && !IsCompatible(declared, encoding))
            throw new StructuredFormatException(
                $"The bytes are {Describe(encoding)} but the XML declaration says encoding=\"{declared}\".");
        return text;
    }

    private static string DecodeStrict(Encoding encoding, byte[] data, int skip)
    {
        try
        {
            return encoding.GetString(data, skip, data.Length - skip);
        }
        catch (DecoderFallbackException ex)
        {
            string where = ex.Index >= 0 ? $" at byte offset {skip + ex.Index}" : string.Empty;
            throw new StructuredFormatException($"The input has a byte sequence that is invalid in {Describe(encoding)}{where}.", ex);
        }
    }

    private static string Describe(Encoding e) => e switch
    {
        UTF8Encoding => "UTF-8",
        UnicodeEncoding u => u.GetPreamble().Length > 0 && u.GetPreamble()[0] == 0xFE ? "UTF-16BE" : "UTF-16",
        UTF32Encoding => "UTF-32",
        _ => e.WebName,
    };

    private static bool IsCompatible(string declared, Encoding actual) => actual switch
    {
        UTF8Encoding => IsUtf8Label(declared),
        UnicodeEncoding => IsUtf16Label(declared),
        UTF32Encoding => IsUtf32Label(declared),
        _ => false,
    };

    private static bool IsUtf8Label(string s) => Eq(s, "utf-8") || Eq(s, "utf8") || Eq(s, "unicode-1-1-utf-8");
    private static bool IsUtf16Label(string s) => Eq(s, "utf-16") || Eq(s, "utf-16le") || Eq(s, "utf-16be") || Eq(s, "ucs-2") || Eq(s, "unicode");
    private static bool IsUtf32Label(string s) => Eq(s, "utf-32") || Eq(s, "utf-32le") || Eq(s, "utf-32be") || Eq(s, "ucs-4");
    private static bool Eq(string a, string b) => string.Equals(a.Trim(), b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The encoding pseudo-attribute of the XML declaration at the very start of decoded text, or null.</summary>
    private static string? ReadDeclaredEncoding(string text)
    {
        if (!text.StartsWith("<?xml", StringComparison.Ordinal)) return null;
        int end = text.IndexOf("?>", StringComparison.Ordinal);
        if (end < 0 || end > 1024) return null;
        return FindEncodingValue(text.AsSpan(5, end - 5));
    }

    private static string? ReadDeclaredEncodingFromBytes(ReadOnlySpan<byte> b)
    {
        if (b.Length < 6 || !b.StartsWith("<?xml"u8)) return null;
        int limit = Math.Min(b.Length, 1024);
        int end = b[..limit].IndexOf("?>"u8);
        if (end < 0) return null;
        var chars = new char[end - 5];
        for (int i = 0; i < chars.Length; i++)
        {
            byte c = b[5 + i];
            if (c >= 0x80) return null; // not ASCII: the declaration cannot be read; XmlReader reports the problem
            chars[i] = (char)c;
        }
        return FindEncodingValue(chars);
    }

    private static string? FindEncodingValue(ReadOnlySpan<char> decl)
    {
        int i = decl.IndexOf("encoding", StringComparison.Ordinal);
        if (i < 0) return null;
        i += "encoding".Length;
        while (i < decl.Length && IsXmlSpace(decl[i])) i++;
        if (i >= decl.Length || decl[i] != '=') return null;
        i++;
        while (i < decl.Length && IsXmlSpace(decl[i])) i++;
        if (i >= decl.Length || (decl[i] != '"' && decl[i] != '\'')) return null;
        char q = decl[i++];
        int close = decl[i..].IndexOf(q);
        if (close < 0) return null;
        return decl.Slice(i, close).ToString();
    }

    private static bool IsXmlSpace(char c) => c == ' ' || c == '\t' || c == '\r' || c == '\n';
}

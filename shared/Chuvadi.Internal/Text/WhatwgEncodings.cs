using System;
using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Internal.Text;

/// <summary>
/// The WHATWG Encoding Standard's label table, mapped to .NET encodings. Legacy encodings come from the BCL's
/// built-in code page provider (<see cref="CodePagesEncodingProvider.Instance"/>) and are never registered globally,
/// so a library that uses this does not change <see cref="Encoding.GetEncoding(int)"/> for the rest of the process.
/// Every encoding returned decodes invalid bytes to U+FFFD and never throws.
/// </summary>
/// <remarks>Owner: the Markup chat (D-429). Moved unchanged from Chuvadi.Markup 1.2.0's <c>HtmlEncoding</c>.</remarks>
internal static class WhatwgEncodings
{
    /// <summary>Pseudo code page for the WHATWG "replacement" encoding.</summary>
    internal const int ReplacementCodePage = -1;

    /// <summary>Pseudo code page for the WHATWG "x-user-defined" encoding.</summary>
    internal const int UserDefinedCodePage = -2;

    private const int Replacement = ReplacementCodePage;
    private const int UserDefined = UserDefinedCodePage;

    private static readonly Dictionary<string, int> s_labels = Build();

    private static Dictionary<string, int> Build()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        void Add(int cp, params string[] labels)
        {
            foreach (var l in labels) d[l] = cp;
        }
        Add(65001, "unicode-1-1-utf-8", "unicode11utf8", "unicode20utf8", "utf-8", "utf8", "x-unicode20utf8");
        Add(866, "866", "cp866", "csibm866", "ibm866");
        Add(28592, "csisolatin2", "iso-8859-2", "iso-ir-101", "iso8859-2", "iso88592", "iso_8859-2", "iso_8859-2:1987", "l2", "latin2");
        Add(28593, "csisolatin3", "iso-8859-3", "iso-ir-109", "iso8859-3", "iso88593", "iso_8859-3", "iso_8859-3:1988", "l3", "latin3");
        Add(28594, "csisolatin4", "iso-8859-4", "iso-ir-110", "iso8859-4", "iso88594", "iso_8859-4", "iso_8859-4:1988", "l4", "latin4");
        Add(28595, "csisolatincyrillic", "cyrillic", "iso-8859-5", "iso-ir-144", "iso8859-5", "iso88595", "iso_8859-5", "iso_8859-5:1988");
        Add(28596, "arabic", "asmo-708", "csiso88596e", "csiso88596i", "csisolatinarabic", "ecma-114", "iso-8859-6", "iso-8859-6-e", "iso-8859-6-i", "iso-ir-127", "iso8859-6", "iso88596", "iso_8859-6", "iso_8859-6:1987");
        Add(28597, "csisolatingreek", "ecma-118", "elot_928", "greek", "greek8", "iso-8859-7", "iso-ir-126", "iso8859-7", "iso88597", "iso_8859-7", "iso_8859-7:1987", "sun_eu_greek");
        Add(28598, "csiso88598e", "csisolatinhebrew", "hebrew", "iso-8859-8", "iso-8859-8-e", "iso-ir-138", "iso8859-8", "iso88598", "iso_8859-8", "iso_8859-8:1988", "visual");
        Add(38598, "csiso88598i", "iso-8859-8-i", "logical");
        Add(28603, "iso-8859-13", "iso8859-13", "iso885913");
        Add(28605, "csisolatin9", "iso-8859-15", "iso8859-15", "iso885915", "iso_8859-15", "l9");
        Add(20866, "cskoi8r", "koi", "koi8", "koi8-r", "koi8_r");
        Add(21866, "koi8-ru", "koi8-u");
        Add(10000, "csmacintosh", "mac", "macintosh", "x-mac-roman");
        Add(874, "dos-874", "iso-8859-11", "iso8859-11", "iso885911", "tis-620", "windows-874");
        Add(1250, "cp1250", "windows-1250", "x-cp1250");
        Add(1251, "cp1251", "windows-1251", "x-cp1251");
        Add(1252, "ansi_x3.4-1968", "ascii", "cp1252", "cp819", "csisolatin1", "ibm819", "iso-8859-1", "iso-ir-100", "iso8859-1", "iso88591", "iso_8859-1", "iso_8859-1:1987", "l1", "latin1", "us-ascii", "windows-1252", "x-cp1252");
        Add(1253, "cp1253", "windows-1253", "x-cp1253");
        Add(1254, "cp1254", "csisolatin5", "iso-8859-9", "iso-ir-148", "iso8859-9", "iso88599", "iso_8859-9", "iso_8859-9:1989", "l5", "latin5", "windows-1254", "x-cp1254");
        Add(1255, "cp1255", "windows-1255", "x-cp1255");
        Add(1256, "cp1256", "windows-1256", "x-cp1256");
        Add(1257, "cp1257", "windows-1257", "x-cp1257");
        Add(1258, "cp1258", "windows-1258", "x-cp1258");
        Add(10007, "x-mac-cyrillic", "x-mac-ukrainian");
        Add(936, "chinese", "csgb2312", "csiso58gb231280", "gb2312", "gb_2312", "gb_2312-80", "gbk", "iso-ir-58", "x-gbk");
        Add(54936, "gb18030");
        Add(950, "big5", "big5-hkscs", "cn-big5", "csbig5", "x-x-big5");
        Add(51932, "cseucpkdfmtjapanese", "euc-jp", "x-euc-jp");
        Add(50220, "csiso2022jp", "iso-2022-jp");
        Add(932, "csshiftjis", "ms932", "ms_kanji", "shift-jis", "shift_jis", "sjis", "windows-31j", "x-sjis");
        Add(949, "cseuckr", "csksc56011987", "euc-kr", "iso-ir-149", "korean", "ks_c_5601-1987", "ks_c_5601-1989", "ksc5601", "ksc_5601", "windows-949");
        Add(Replacement, "csiso2022kr", "hz-gb-2312", "iso-2022-cn", "iso-2022-cn-ext", "iso-2022-kr", "replacement");
        Add(1201, "unicodefffe", "utf-16be");
        Add(1200, "csunicode", "iso-10646-ucs-2", "ucs-2", "unicode", "unicodefeff", "utf-16", "utf-16le");
        Add(UserDefined, "x-user-defined");
        return d;
    }

    /// <summary>The number of labels in the table (for tests).</summary>
    internal static int LabelCount => s_labels.Count;

    /// <summary>Every label in the table with its code page (for tests).</summary>
    internal static IEnumerable<KeyValuePair<string, int>> Labels => s_labels;

    /// <summary>
    /// Maps a WHATWG encoding label (ASCII case-insensitive; leading and trailing tab, LF, FF, CR and space ignored)
    /// to an encoding, or null if the label is unknown or the encoding is unavailable.
    /// </summary>
    internal static Encoding? GetEncoding(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return TryGetCodePage(label, out int cp) ? FromCodePage(cp) : null;
    }

    /// <summary>Looks a label up (same trimming as <see cref="GetEncoding"/>) and returns its code page.</summary>
    internal static bool TryGetCodePage(string label, out int codePage)
    {
        ArgumentNullException.ThrowIfNull(label);
        return s_labels.TryGetValue(label.Trim('\t', '\n', '\f', '\r', ' '), out codePage);
    }

    /// <summary>
    /// The encoding for a code page (or <see cref="ReplacementCodePage"/> / <see cref="UserDefinedCodePage"/>), with
    /// replacement fallbacks; null if the BCL does not have it. Nothing is registered.
    /// </summary>
    internal static Encoding? FromCodePage(int codePage)
    {
        switch (codePage)
        {
            case 65001: return new UTF8Encoding(false, false);
            case 1200: return new UnicodeEncoding(false, false, false);
            case 1201: return new UnicodeEncoding(true, false, false);
            case Replacement: return ReplacementEncoding.Instance;
            case UserDefined: return UserDefinedEncoding.Instance;
        }
        try
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(codePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback)
                ?? Encoding.GetEncoding(codePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>windows-1252, the real code page 1252 from the BCL, with replacement fallbacks.</summary>
    internal static Encoding Windows1252 => FromCodePage(1252) ?? Encoding.Latin1;

    /// <summary>The WHATWG "replacement" encoding: any input decodes to a single U+FFFD.</summary>
    internal sealed class ReplacementEncoding : Encoding
    {
        public static readonly ReplacementEncoding Instance = new ReplacementEncoding();
        public override string WebName => "replacement";
        public override int GetByteCount(char[] chars, int index, int count) => 0;
        public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex) => 0;
        public override int GetCharCount(byte[] bytes, int index, int count) => count > 0 ? 1 : 0;
        public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex)
        {
            if (byteCount == 0) return 0;
            chars[charIndex] = '\uFFFD';
            return 1;
        }
        public override int GetMaxByteCount(int charCount) => 0;
        public override int GetMaxCharCount(int byteCount) => 1;
    }

    /// <summary>The WHATWG x-user-defined encoding: 0x80-0xFF map to U+F780-U+F7FF.</summary>
    internal sealed class UserDefinedEncoding : Encoding
    {
        public static readonly UserDefinedEncoding Instance = new UserDefinedEncoding();
        public override string WebName => "x-user-defined";
        public override int GetByteCount(char[] chars, int index, int count) => count;
        public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex)
        {
            for (int i = 0; i < charCount; i++)
            {
                char c = chars[charIndex + i];
                bytes[byteIndex + i] = c < 0x80 ? (byte)c : c >= 0xF780 && c <= 0xF7FF ? (byte)(c - 0xF780 + 0x80) : (byte)'?';
            }
            return charCount;
        }
        public override int GetCharCount(byte[] bytes, int index, int count) => count;
        public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex)
        {
            for (int i = 0; i < byteCount; i++)
            {
                byte b = bytes[byteIndex + i];
                chars[charIndex + i] = b < 0x80 ? (char)b : (char)(0xF780 + b - 0x80);
            }
            return byteCount;
        }
        public override int GetMaxByteCount(int charCount) => charCount;
        public override int GetMaxCharCount(int byteCount) => byteCount;
    }
}

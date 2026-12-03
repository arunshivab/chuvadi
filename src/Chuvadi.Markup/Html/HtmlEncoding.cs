using System;
using System.Collections.Generic;
using System.Text;
using Chuvadi.Internal.Text;

namespace Chuvadi.Markup.Html
{
    /// <summary>
    /// WHATWG encoding labels and the HTML encoding sniffing algorithm (BOM, caller encoding, meta prescan,
    /// fallback). Legacy encodings come from the BCL's built-in code page provider; nothing is registered
    /// globally. The label table is the shared one (shared/Chuvadi.Internal/Text, D-429).
    /// </summary>
    public static class HtmlEncoding
    {
        /// <summary>
        /// Maps a WHATWG encoding label (case-insensitive, surrounding whitespace ignored) to an encoding,
        /// or null if the label is unknown or the encoding is unavailable. Decoders replace invalid bytes with U+FFFD.
        /// </summary>
        public static Encoding? GetEncoding(string label)
        {
            ArgumentNullException.ThrowIfNull(label);
            return WhatwgEncodings.GetEncoding(label);
        }

        /// <summary>The default fallback encoding (windows-1252).</summary>
        public static Encoding Windows1252 => WhatwgEncodings.Windows1252;

        internal static (Encoding encoding, HtmlEncodingSource source, int skip) Determine(ReadOnlySpan<byte> bytes, HtmlParserOptions options)
        {
            // The HTML standard's byte order marks: UTF-8 and UTF-16 only (no UTF-32).
            if (TextEncodingDetector.TryGetBom(bytes, includeUtf32: false, out Encoding? bomEncoding, out int bomLength))
                return (bomEncoding, HtmlEncodingSource.ByteOrderMark, bomLength);
            if (options.Encoding is not null)
                return (options.Encoding, HtmlEncodingSource.Caller, 0);
            if (options.PrescanMeta)
            {
                var found = Prescan(bytes);
                if (found is not null) return (found, HtmlEncodingSource.MetaPrescan, 0);
            }
            return (options.FallbackEncoding ?? Windows1252, HtmlEncodingSource.Fallback, 0);
        }

        /// <summary>The WHATWG "prescan a byte stream to determine its encoding" algorithm over the first 1024 bytes.</summary>
        public static Encoding? Prescan(ReadOnlySpan<byte> input)
        {
            var b = input.Length > 1024 ? input.Slice(0, 1024) : input;
            int pos = 0;
            while (pos < b.Length)
            {
                if (StartsWith(b, pos, "<!--"))
                {
                    int end = IndexOf(b, pos + 2, "-->");
                    if (end < 0) return null;
                    pos = end + 3;
                    continue;
                }
                if (StartsWithIgnoreCase(b, pos, "<meta") && pos + 5 < b.Length && (IsWs(b[pos + 5]) || b[pos + 5] == '/'))
                {
                    pos += 6;
                    var names = new HashSet<string>(StringComparer.Ordinal);
                    bool gotPragma = false;
                    int needPragma = 0; // 0 null, 1 true, 2 false
                    string? charset = null;
                    while (GetAttribute(b, ref pos, out var name, out var value))
                    {
                        if (!names.Add(name)) continue;
                        if (name == "http-equiv")
                        {
                            if (value.Equals("content-type", StringComparison.OrdinalIgnoreCase)) gotPragma = true;
                        }
                        else if (name == "content")
                        {
                            if (charset is null)
                            {
                                var extracted = ExtractCharsetFromContent(value);
                                if (extracted is not null)
                                {
                                    charset = extracted;
                                    needPragma = 1;
                                }
                            }
                        }
                        else if (name == "charset")
                        {
                            charset = value;
                            needPragma = 2;
                        }
                    }
                    if (needPragma == 0 || (needPragma == 1 && !gotPragma) || charset is null) continue;
                    var enc = WhatwgEncodings.TryGetCodePage(charset, out int cp) ? cp : (int?)null;
                    if (enc is null) continue;
                    int code = enc.Value;
                    if (code == 1200 || code == 1201) code = 65001;
                    if (code == WhatwgEncodings.UserDefinedCodePage) code = 1252;
                    var e = WhatwgEncodings.FromCodePage(code);
                    if (e is not null) return e;
                    continue;
                }
                if (b[pos] == '<' && pos + 1 < b.Length && (IsAlpha(b[pos + 1]) || (b[pos + 1] == '/' && pos + 2 < b.Length && IsAlpha(b[pos + 2]))))
                {
                    while (pos < b.Length && !IsWs(b[pos]) && b[pos] != '>') pos++;
                    while (GetAttribute(b, ref pos, out _, out _)) { }
                    continue;
                }
                if (b[pos] == '<' && pos + 1 < b.Length && (b[pos + 1] == '!' || b[pos + 1] == '/' || b[pos + 1] == '?'))
                {
                    int gt = b.Slice(pos).IndexOf((byte)'>');
                    if (gt < 0) return null;
                    pos += gt + 1;
                    continue;
                }
                pos++;
            }
            return null;
        }

        private static bool GetAttribute(ReadOnlySpan<byte> b, ref int pos, out string name, out string value)
        {
            name = value = string.Empty;
            while (pos < b.Length && (IsWs(b[pos]) || b[pos] == '/')) pos++;
            if (pos >= b.Length || b[pos] == '>') return false;
            var n = new StringBuilder();
            var v = new StringBuilder();
            while (true)
            {
                if (pos >= b.Length) return false;
                byte c = b[pos];
                if (c == '=' && n.Length > 0)
                {
                    pos++;
                    goto value;
                }
                if (IsWs(c)) break;
                if (c == '/' || c == '>')
                {
                    name = n.ToString();
                    return true;
                }
                n.Append((char)(c >= 'A' && c <= 'Z' ? c + 0x20 : c));
                pos++;
            }
            while (pos < b.Length && IsWs(b[pos])) pos++;
            if (pos >= b.Length) return false;
            if (b[pos] != '=')
            {
                name = n.ToString();
                return true;
            }
            pos++;
        value:
            while (pos < b.Length && IsWs(b[pos])) pos++;
            if (pos >= b.Length) return false;
            byte q = b[pos];
            if (q == '"' || q == '\'')
            {
                pos++;
                while (true)
                {
                    if (pos >= b.Length) return false;
                    byte c = b[pos++];
                    if (c == q) break;
                    v.Append((char)(c >= 'A' && c <= 'Z' ? c + 0x20 : c));
                }
                name = n.ToString();
                value = v.ToString();
                return true;
            }
            if (q == '>')
            {
                name = n.ToString();
                return true;
            }
            v.Append((char)(q >= 'A' && q <= 'Z' ? q + 0x20 : q));
            pos++;
            while (true)
            {
                if (pos >= b.Length) return false;
                byte c = b[pos];
                if (IsWs(c) || c == '>') break;
                v.Append((char)(c >= 'A' && c <= 'Z' ? c + 0x20 : c));
                pos++;
            }
            name = n.ToString();
            value = v.ToString();
            return true;
        }

        /// <summary>The WHATWG "extracting a character encoding from a meta element" algorithm (content attribute).</summary>
        public static string? ExtractCharsetFromContent(string s)
        {
            int pos = 0;
            while (true)
            {
                int i = s.IndexOf("charset", pos, StringComparison.OrdinalIgnoreCase);
                if (i < 0) return null;
                pos = i + 7;
                while (pos < s.Length && IsWs((byte)s[pos])) pos++;
                if (pos >= s.Length || s[pos] != '=') continue;
                pos++;
                while (pos < s.Length && IsWs((byte)s[pos])) pos++;
                if (pos >= s.Length) return null;
                char q = s[pos];
                if (q == '"' || q == '\'')
                {
                    int end = s.IndexOf(q, pos + 1);
                    if (end < 0) return null;
                    return s.Substring(pos + 1, end - pos - 1);
                }
                int st = pos;
                while (pos < s.Length && !IsWs((byte)s[pos]) && s[pos] != ';') pos++;
                return s.Substring(st, pos - st);
            }
        }

        private static bool IsWs(byte c) => c == 0x09 || c == 0x0A || c == 0x0C || c == 0x0D || c == 0x20;

        private static bool IsAlpha(byte c) => (c | 0x20) >= 'a' && (c | 0x20) <= 'z';

        private static bool StartsWith(ReadOnlySpan<byte> b, int pos, string s)
        {
            if (pos + s.Length > b.Length) return false;
            for (int i = 0; i < s.Length; i++)
                if (b[pos + i] != s[i]) return false;
            return true;
        }

        private static bool StartsWithIgnoreCase(ReadOnlySpan<byte> b, int pos, string s)
        {
            if (pos + s.Length > b.Length) return false;
            for (int i = 0; i < s.Length; i++)
            {
                byte c = b[pos + i];
                if (c >= 'A' && c <= 'Z') c = (byte)(c + 0x20);
                if (c != s[i]) return false;
            }
            return true;
        }

        private static int IndexOf(ReadOnlySpan<byte> b, int from, string s)
        {
            for (int i = from; i + s.Length <= b.Length; i++)
                if (StartsWith(b, i, s)) return i;
            return -1;
        }
    }
}

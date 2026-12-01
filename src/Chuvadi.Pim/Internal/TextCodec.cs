using System;
using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Pim.Internal;

/// <summary>Escaping rules differ by format and version.</summary>
internal enum Dialect
{
    /// <summary>vCard 2.1: only "\;" is an escape (versit 2.1 §2.1.3); RFC 6868 does not apply.</summary>
    VCard21,
    /// <summary>vCard 3.0 (RFC 2426 §4): \\ \, \; \n \N; RFC 6868 does not apply.</summary>
    VCard30,
    /// <summary>vCard 4.0 (RFC 6350 §3.4): \\ \, \; \n \N; RFC 6868 applies to parameter values.</summary>
    VCard40,
    /// <summary>iCalendar (RFC 5545 §3.3.11): \\ \, \; \n \N; RFC 6868 applies.</summary>
    ICalendar,
}

/// <summary>Value and parameter text codecs: escapes, structured splits, RFC 6868, quoted-printable, base64.</summary>
internal static class TextCodec
{
    internal static bool UsesCaretEncoding(Dialect d) => d is Dialect.VCard40 or Dialect.ICalendar;

    /// <summary>
    /// Removes escapes. 3.0, 4.0 and iCalendar: \\ \, \; \n \N; also "\:", which Google and others write in URLs
    /// although no RFC defines it. 2.1: "\;" only. An unknown escape is kept as written (both characters).
    /// A newline escape becomes "\n" (LF).
    /// </summary>
    internal static string Unescape(string s, Dialect d)
    {
        int bs = s.IndexOf('\\');
        if (bs < 0) return s;
        var sb = new StringBuilder(s.Length);
        sb.Append(s, 0, bs);
        for (int i = bs; i < s.Length; i++)
        {
            char c = s[i];
            if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
            char e = s[i + 1];
            if (d == Dialect.VCard21)
            {
                if (e == ';') { sb.Append(';'); i++; }
                else sb.Append(c);
                continue;
            }
            switch (e)
            {
                case '\\': sb.Append('\\'); i++; break;
                case ',': sb.Append(','); i++; break;
                case ';': sb.Append(';'); i++; break;
                case ':': sb.Append(':'); i++; break;
                case 'n':
                case 'N': sb.Append('\n'); i++; break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    /// <summary>Escapes text for writing (3.0, 4.0, iCalendar): \ , ; and line breaks (CRLF, LF or CR become \n).</summary>
    internal static string Escape(string s, Dialect d)
    {
        var sb = new StringBuilder(s.Length + 8);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            switch (c)
            {
                case '\\': sb.Append(d == Dialect.VCard21 ? "\\" : "\\\\"); break;
                case ';': sb.Append("\\;"); break;
                case ',': sb.Append(d == Dialect.VCard21 ? "," : "\\,"); break;
                case '\r':
                    if (i + 1 < s.Length && s[i + 1] == '\n') i++;
                    sb.Append("\\n");
                    break;
                case '\n': sb.Append("\\n"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Splits an escaped value into components on unescaped ';', and each component into values on unescaped ','
    /// (',' is not a separator in 2.1), then unescapes every piece.
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<string>> Split(string escaped, Dialect d)
    {
        var components = new List<IReadOnlyList<string>>();
        var values = new List<string>();
        var current = new StringBuilder();
        for (int i = 0; i < escaped.Length; i++)
        {
            char c = escaped[i];
            if (c == '\\' && i + 1 < escaped.Length)
            {
                current.Append(c).Append(escaped[i + 1]);
                i++;
                continue;
            }
            if (c == ';')
            {
                values.Add(Unescape(current.ToString(), d));
                current.Clear();
                components.Add(values.ToArray());
                values.Clear();
                continue;
            }
            if (c == ',' && d != Dialect.VCard21)
            {
                values.Add(Unescape(current.ToString(), d));
                current.Clear();
                continue;
            }
            current.Append(c);
        }
        values.Add(Unescape(current.ToString(), d));
        components.Add(values.ToArray());
        return components;
    }

    /// <summary>Splits an escaped value on unescaped ',' only (iCalendar lists), then unescapes every piece.</summary>
    internal static IReadOnlyList<string> SplitList(string escaped, Dialect d)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        for (int i = 0; i < escaped.Length; i++)
        {
            char c = escaped[i];
            if (c == '\\' && i + 1 < escaped.Length) { current.Append(c).Append(escaped[i + 1]); i++; continue; }
            if (c == ',') { values.Add(Unescape(current.ToString(), d)); current.Clear(); continue; }
            current.Append(c);
        }
        values.Add(Unescape(current.ToString(), d));
        return values;
    }

    /// <summary>Joins components and values back into escaped text.</summary>
    internal static string Join(IEnumerable<IEnumerable<string>> components, Dialect d)
    {
        var sb = new StringBuilder();
        bool firstComponent = true;
        foreach (IEnumerable<string> component in components)
        {
            if (!firstComponent) sb.Append(';');
            firstComponent = false;
            bool firstValue = true;
            foreach (string v in component)
            {
                if (!firstValue) sb.Append(',');
                firstValue = false;
                sb.Append(Escape(v, d));
            }
        }
        return sb.ToString();
    }

    /// <summary>RFC 6868 decoding: ^n newline, ^^ caret, ^' double quote; any other ^ is kept.</summary>
    internal static string CaretDecode(string s)
    {
        int c0 = s.IndexOf('^');
        if (c0 < 0) return s;
        var sb = new StringBuilder(s.Length);
        sb.Append(s, 0, c0);
        for (int i = c0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '^' && i + 1 < s.Length)
            {
                char e = s[i + 1];
                if (e == 'n') { sb.Append('\n'); i++; continue; }
                if (e == '^') { sb.Append('^'); i++; continue; }
                if (e == '\'') { sb.Append('"'); i++; continue; }
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>RFC 6868 encoding (writing 4.0 and iCalendar parameters).</summary>
    internal static string CaretEncode(string s)
    {
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            switch (c)
            {
                case '^': sb.Append("^^"); break;
                case '"': sb.Append("^'"); break;
                case '\r':
                    if (i + 1 < s.Length && s[i + 1] == '\n') i++;
                    sb.Append("^n");
                    break;
                case '\n': sb.Append("^n"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Quoted-printable decoding (RFC 2045 §6.7): "=XX" is a byte, "=" before a line break is a soft break, a final
    /// "=" is dropped. A bad "=" sequence is kept as written and reported. Whitespace is kept as written.
    /// </summary>
    internal static byte[] QuotedPrintableDecode(ReadOnlySpan<byte> s, out bool bad)
    {
        bad = false;
        var output = new byte[s.Length];
        int o = 0;
        for (int i = 0; i < s.Length; i++)
        {
            byte b = s[i];
            if (b != '=') { output[o++] = b; continue; }
            if (i + 1 >= s.Length) break; // trailing soft break
            if (s[i + 1] == '\r' || s[i + 1] == '\n')
            {
                i++;
                if (s[i] == '\r' && i + 1 < s.Length && s[i + 1] == '\n') i++;
                continue;
            }
            if (i + 2 < s.Length && Hex(s[i + 1]) is int h && Hex(s[i + 2]) is int l)
            {
                output[o++] = (byte)(h * 16 + l);
                i += 2;
                continue;
            }
            bad = true;
            output[o++] = b;
        }
        return output.AsSpan(0, o).ToArray();
    }

    private static int? Hex(byte b) => b switch
    {
        >= (byte)'0' and <= (byte)'9' => b - '0',
        >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
        >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
        _ => null,
    };

    /// <summary>Number of bytes base64 text decodes to (whitespace ignored), without decoding it.</summary>
    internal static long Base64DecodedLength(ReadOnlySpan<char> s)
    {
        long chars = 0;
        int pad = 0;
        foreach (char c in s)
        {
            if (c is ' ' or '\t' or '\r' or '\n') continue;
            chars++;
            if (c == '=') pad++;
        }
        return Math.Max(0, chars / 4 * 3 - Math.Min(pad, 2));
    }

    internal static byte[]? Base64Decode(string s)
    {
        try { return Convert.FromBase64String(s); }
        catch (FormatException) { return null; }
    }
}

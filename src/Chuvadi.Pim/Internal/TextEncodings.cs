using System;
using System.Text;
using Chuvadi.Internal.Text;

namespace Chuvadi.Pim.Internal;

/// <summary>
/// Encodings for vCard and iCalendar, through the shared encoding detector (shared/Chuvadi.Internal/Text, owner: the
/// Markup chat, D-427 Q4, D-429). Nothing here duplicates it.
/// </summary>
internal static class TextEncodings
{
    /// <summary>UTF-8 that turns invalid bytes into U+FFFD (used for string input, which is UTF-8 by construction).</summary>
    internal static readonly UTF8Encoding Utf8 = new(false, false);

    /// <summary>A CHARSET label through the WHATWG label table (so "ISO-8859-1" reads as windows-1252, as browsers do), or null.</summary>
    internal static Encoding? FromLabel(string label) => TextEncodingDetector.GetEncoding(label.Trim().Trim('"'));

    /// <summary>
    /// File-level detection: BOM; the caller's encoding; UTF-8 when the format requires it; a strict UTF-8 check;
    /// the fallback (Windows-1252 unless the caller gives another, D-427 Q5).
    /// </summary>
    internal static (Encoding Encoding, EncodingSource Source, int BomLength) DetectFile(
        ReadOnlySpan<byte> data, Encoding? callerEncoding, Encoding? fallback, bool utf8BySpecification)
    {
        EncodingDetection d = TextEncodingDetector.Detect(data, callerEncoding, fallback ?? TextEncodingDetector.Windows1252,
            utf8BySpecification ? Utf8 : null);
        EncodingSource source = d.Source switch
        {
            Chuvadi.Internal.Text.EncodingSource.Bom => EncodingSource.ByteOrderMark,
            Chuvadi.Internal.Text.EncodingSource.Caller => EncodingSource.Caller,
            Chuvadi.Internal.Text.EncodingSource.Specification => EncodingSource.Specification,
            Chuvadi.Internal.Text.EncodingSource.Utf8Check => EncodingSource.Utf8Check,
            _ => EncodingSource.Fallback,
        };
        return (d.Encoding, source, d.BomLength);
    }

    /// <summary>
    /// True when the first card declares VERSION:4.0 (RFC 6350 §3.1: vCard 4.0 is always UTF-8). The bytes are read as
    /// ASCII, which is safe for every ASCII-compatible encoding; UTF-16/UTF-32 files carry a BOM and never get here.
    /// Only the first 64 KiB are looked at.
    /// </summary>
    internal static bool DeclaresVCard40(ReadOnlySpan<byte> data) => FirstVersion(data) is "4.0";

    /// <summary>The value of the first VERSION line in the first 64 KiB, read as ASCII, or null.</summary>
    internal static string? FirstVersion(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> head = data.Length > 65536 ? data[..65536] : data;
        int lineStart = 0;
        for (int i = 0; i <= head.Length; i++)
        {
            if (i < head.Length && head[i] != (byte)'\r' && head[i] != (byte)'\n') continue;
            ReadOnlySpan<byte> line = head[lineStart..i];
            int colon = line.IndexOf((byte)':');
            if (colon > 0)
            {
                ReadOnlySpan<byte> name = line[..colon];
                int dot = name.LastIndexOf((byte)'.');
                if (dot >= 0) name = name[(dot + 1)..];
                if (Ascii.EqualsIgnoreCase(name[Ascii.Trim(name)], "VERSION"u8))
                {
                    ReadOnlySpan<byte> v = line[(colon + 1)..];
                    v = v[Ascii.Trim(v)];
                    foreach (byte b in v) if (b >= 0x80) return null;
                    return Encoding.ASCII.GetString(v);
                }
            }
            lineStart = i + 1;
        }
        return null;
    }
}

/// <summary>Decodes value bytes through the shared detector, adding up the bad sequences replaced. One per read call.</summary>
internal sealed class Decoding
{
    public long Replacements { get; private set; }

    public string Decode(Encoding encoding, ReadOnlySpan<byte> bytes, out int replaced)
    {
        string s = TextEncodingDetector.Decode(bytes, encoding, 0, out replaced);
        Replacements += replaced;
        return s;
    }
}

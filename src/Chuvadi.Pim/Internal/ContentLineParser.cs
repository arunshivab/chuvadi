using System;
using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Pim.Internal;

internal enum TransferEncoding { None, QuotedPrintable, Base64 }

/// <summary>What the line reader needs to know about a line before its value is complete.</summary>
internal struct HeaderInfo
{
    public int ValueStart;
    public TransferEncoding Transfer;
}

/// <summary>A parameter as written: name (or a 2.1 bare token) and its values, decoded as text, RFC 6868 not yet applied.</summary>
internal sealed class RawParameter
{
    public RawParameter(string name, List<string> values, bool bare)
    {
        Name = name;
        Values = values;
        Bare = bare;
    }

    public string Name { get; }
    public List<string> Values { get; }
    public bool Bare { get; }
    /// <summary>Where the parameter is in the unfolded line: from its name to just before the next ';' or ':'.</summary>
    public int Start { get; set; }
    public int End { get; set; }
}

/// <summary>A parsed content line: <c>[group.]name *(;param) : value</c>.</summary>
internal sealed class ContentLine
{
    public string? Group;
    public string Name = string.Empty;
    public List<RawParameter> Parameters = new();
    /// <summary>The value's bytes, after unfolding (soft breaks of quoted-printable still in).</summary>
    public byte[] ValueBytes = Array.Empty<byte>();
    public int LineNumber;
    /// <summary>True when the line has no colon (or an unterminated quote). <see cref="WholeLine"/> holds it.</summary>
    public bool Malformed;
    public byte[] WholeLine = Array.Empty<byte>();
    /// <summary>The unfolded line as read, and where its value starts (just after the colon).</summary>
    public byte[] Line = Array.Empty<byte>();
    public int ValueStart;

    /// <summary>Names are kept exactly as written (D-431 H6); matching ignores surrounding spaces and case.</summary>
    public bool NameIs(string name) => NameMatch(Name, name);

    internal static bool NameMatch(string written, string name) => string.Equals(written.Trim(), name, StringComparison.OrdinalIgnoreCase);

    public RawParameter? Find(string name)
    {
        foreach (RawParameter p in Parameters)
            if (!p.Bare && NameMatch(p.Name, name)) return p;
        return null;
    }

    public TransferEncoding Transfer
    {
        get
        {
            foreach (RawParameter p in Parameters)
            {
                if (p.Bare) { TransferEncoding t = FromToken(p.Name); if (t != TransferEncoding.None) return t; }
                else if (NameMatch(p.Name, "ENCODING") && p.Values.Count > 0)
                {
                    TransferEncoding t = FromToken(p.Values[0]);
                    if (t != TransferEncoding.None) return t;
                }
            }
            return TransferEncoding.None;
        }
    }

    internal static TransferEncoding FromToken(string s)
    {
        s = s.Trim();
        if (s.Equals("QUOTED-PRINTABLE", StringComparison.OrdinalIgnoreCase)) return TransferEncoding.QuotedPrintable;
        if (s.Equals("BASE64", StringComparison.OrdinalIgnoreCase) || s.Equals("B", StringComparison.OrdinalIgnoreCase)) return TransferEncoding.Base64;
        return TransferEncoding.None;
    }
}

/// <summary>Limits the parser enforces on one line.</summary>
internal readonly struct LineLimits
{
    public LineLimits(int? maxParameters, int? maxParameterValues)
    {
        MaxParameters = maxParameters;
        MaxParameterValues = maxParameterValues;
    }

    public int? MaxParameters { get; }
    public int? MaxParameterValues { get; }
}

/// <summary>
/// Parses content lines (RFC 6350 §3.3, RFC 5545 §3.1, RFC 2425 §5.8.1, vCard 2.1 §2.1). Lenient: 2.1 bare
/// parameters (<c>TEL;WORK;VOICE:</c>), spaces around parameter names, quoted values with any character except
/// DQUOTE. A line with no colon outside quotes is malformed and kept whole.
/// </summary>
internal static class ContentLineParser
{
    /// <summary>Finds the value start and the transfer encoding, for the line reader. False when there is no colon yet.</summary>
    internal static bool ScanHeader(ReadOnlySpan<byte> line, out HeaderInfo info)
    {
        info = default;
        bool inQuote = false;
        int segStart = 0;
        bool firstSegment = true;
        for (int i = 0; i < line.Length; i++)
        {
            byte b = line[i];
            if (b == '"') { inQuote = !inQuote; continue; }
            if (inQuote) continue;
            if (b == ';' || b == ':')
            {
                if (!firstSegment) CheckTransfer(line[segStart..i], ref info);
                firstSegment = false;
                segStart = i + 1;
                if (b == ':')
                {
                    info.ValueStart = i + 1;
                    return true;
                }
            }
        }
        return false;
    }

    private static void CheckTransfer(ReadOnlySpan<byte> param, ref HeaderInfo info)
    {
        int eq = param.IndexOf((byte)'=');
        ReadOnlySpan<byte> token = eq < 0 ? param : param[(eq + 1)..];
        ReadOnlySpan<byte> name = eq < 0 ? ReadOnlySpan<byte>.Empty : param[..eq];
        if (eq >= 0 && !Ascii.EqualsIgnoreCase(name[Ascii.Trim(name)], "ENCODING"u8)) return;
        token = token[Ascii.Trim(token)];
        if (token.Length >= 2 && token[0] == '"' && token[^1] == '"') token = token[1..^1];
        if (Ascii.EqualsIgnoreCase(token, "QUOTED-PRINTABLE"u8)) info.Transfer = TransferEncoding.QuotedPrintable;
        else if (Ascii.EqualsIgnoreCase(token, "BASE64"u8) || (eq >= 0 && Ascii.EqualsIgnoreCase(token, "B"u8))) info.Transfer = TransferEncoding.Base64;
    }

    internal static ContentLine Parse(in LogicalLine logical, Encoding headerEncoding, LineLimits limits)
    {
        byte[] line = logical.Bytes;
        var result = new ContentLine { LineNumber = logical.LineNumber, Line = line };
        int i = 0;
        int n = line.Length;

        // name, with an optional group before the first '.'
        int nameStart = 0;
        while (i < n && line[i] != ';' && line[i] != ':')
        {
            if (line[i] == '.' && result.Group is null)
            {
                result.Group = headerEncoding.GetString(line, nameStart, i - nameStart);
                nameStart = i + 1;
            }
            i++;
        }
        result.Name = headerEncoding.GetString(line, nameStart, i - nameStart); // exactly as written (D-431 H6)

        while (i < n && line[i] == ';')
        {
            i++;
            if (limits.MaxParameters is int mp && result.Parameters.Count >= mp)
                throw new PimLimitExceededException("MaxParametersPerProperty", mp, result.Parameters.Count + 1, logical.LineNumber);
            int pStart = i;
            while (i < n && line[i] != '=' && line[i] != ';' && line[i] != ':' && line[i] != '"') i++;
            string pName = headerEncoding.GetString(line, pStart, i - pStart); // exactly as written (D-431 H6)
            if (i < n && line[i] == '=')
            {
                i++;
                var values = new List<string>();
                while (true)
                {
                    if (limits.MaxParameterValues is int mv && values.Count >= mv)
                        throw new PimLimitExceededException("MaxParameterValues", mv, values.Count + 1, logical.LineNumber);
                    if (i < n && line[i] == '"')
                    {
                        int close = Array.IndexOf(line, (byte)'"', i + 1);
                        if (close < 0) return Malformed(result, line);
                        values.Add(headerEncoding.GetString(line, i + 1, close - i - 1));
                        i = close + 1;
                        // Text after a closing quote up to the next separator is kept with the value (lenient).
                        int extra = i;
                        while (i < n && line[i] != ',' && line[i] != ';' && line[i] != ':') i++;
                        if (i > extra) values[^1] += headerEncoding.GetString(line, extra, i - extra);
                    }
                    else
                    {
                        int vStart = i;
                        while (i < n && line[i] != ',' && line[i] != ';' && line[i] != ':') i++;
                        values.Add(headerEncoding.GetString(line, vStart, i - vStart));
                    }
                    if (i < n && line[i] == ',') { i++; continue; }
                    break;
                }
                result.Parameters.Add(new RawParameter(pName, values, bare: false) { Start = pStart, End = i });
            }
            else if (i < n && line[i] == '"')
            {
                return Malformed(result, line);
            }
            else
            {
                result.Parameters.Add(new RawParameter(pName, new List<string>(), bare: true) { Start = pStart, End = i });
            }
        }

        if (i >= n || line[i] != ':') return Malformed(result, line);
        result.ValueStart = i + 1;
        result.ValueBytes = line.AsSpan(i + 1).ToArray();
        return result;
    }

    private static ContentLine Malformed(ContentLine result, byte[] line)
    {
        result.Malformed = true;
        result.WholeLine = line;
        result.Parameters.Clear();
        result.ValueBytes = Array.Empty<byte>();
        return result;
    }
}

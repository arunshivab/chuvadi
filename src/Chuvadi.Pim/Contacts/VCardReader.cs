using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Contacts;

/// <summary>
/// Reads vCard 2.1, 3.0 and 4.0 files (RFC 6350, RFC 2426, versit vCard 2.1), with the variants Outlook, Google, Apple
/// and phones write: 2.1-style CHARSET and QUOTED-PRINTABLE in "3.0" files, bare parameters, multi-line base64
/// photos, "\:" in URLs, Apple groups. Every property is kept as written; problems are warnings, never silent.
/// No network, no disk.
/// </summary>
public static class VCardReader
{
    /// <summary>Reads vCard bytes (encoding detected as described on <see cref="VCardReaderOptions.Encoding"/>).</summary>
    public static VCardReadResult Read(ReadOnlySpan<byte> data, VCardReaderOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new VCardReaderOptions();
        CheckInput(data.Length, options);
        cancellationToken.ThrowIfCancellationRequested();
        var (encoding, source, bom) = TextEncodings.DetectFile(data, options.Encoding, options.FallbackEncoding,
            utf8BySpecification: TextEncodings.DeclaresVCard40(data));
        byte[] bytes = PrepareBytes(data[bom..], encoding, out Encoding headerEncoding);
        return ReadCore(bytes, headerEncoding, encoding, source, fromString: false, options, cancellationToken);
    }

    /// <summary>Reads a vCard stream to its end (under MaxInputBytes). The stream is left open.</summary>
    public static VCardReadResult Read(Stream input, VCardReaderOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new VCardReaderOptions();
        byte[] data = StreamInput.ReadAll(input, options.MaxInputBytes, cancellationToken);
        return Read(data, options, cancellationToken);
    }

    /// <summary>
    /// Reads vCard text the caller has already decoded. CHARSET parameters do not apply to plain values (the text is
    /// already characters); they still apply to the bytes of QUOTED-PRINTABLE values.
    /// </summary>
    public static VCardReadResult Read(string text, VCardReaderOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        options ??= new VCardReaderOptions();
        if (options.MaxInputBytes is long max)
        {
            long n = TextEncodings.Utf8.GetByteCount(text);
            if (n > max) throw new PimLimitExceededException(nameof(VCardReaderOptions.MaxInputBytes), max, n);
        }
        cancellationToken.ThrowIfCancellationRequested();
        string body = text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
        return ReadCore(TextEncodings.Utf8.GetBytes(body), TextEncodings.Utf8, null, EncodingSource.Text, fromString: true, options, cancellationToken);
    }

    private static void CheckInput(long length, VCardReaderOptions o)
    {
        if (o.MaxInputBytes is long max && length > max)
            throw new PimLimitExceededException(nameof(VCardReaderOptions.MaxInputBytes), max, length);
    }

    /// <summary>UTF-16 and UTF-32 files are converted to UTF-8 bytes so the byte-level parser sees ASCII delimiters.</summary>
    internal static byte[] PrepareBytes(ReadOnlySpan<byte> data, Encoding encoding, out Encoding headerEncoding)
    {
        if (encoding is UnicodeEncoding or UTF32Encoding)
        {
            headerEncoding = TextEncodings.Utf8;
            return TextEncodings.Utf8.GetBytes(encoding.GetString(data));
        }
        headerEncoding = encoding;
        return data.ToArray();
    }

    internal static VCardReadResult ReadCore(byte[] bytes, Encoding fileEncoding, Encoding? reportedEncoding, EncodingSource source,
        bool fromString, VCardReaderOptions o, CancellationToken ct)
    {
        var ctx = new ReadContext(o, fileEncoding, fromString);
        var reader = new LineReader(bytes, o.MaxUnfoldedLineBytes, ct);
        var lineLimits = new LineLimits(o.MaxParametersPerProperty, o.MaxParameterValues);
        var stack = new List<Frame>();
        var cards = new List<VCard>();
        var orphans = new List<VCard>(); // nested cards with no host property, placed after their top-level card (D-431 H7)
        var outside = new List<string>();
        bool sawBegin = false;
        int totalCards = 0;

        while (reader.Read(out LogicalLine logical))
        {
            if (IsBlank(logical.Bytes)) continue;
            ContentLine line = ContentLineParser.Parse(logical, fileEncoding, lineLimits);

            if (!line.Malformed && line.NameIs("BEGIN") && IsVCard(line, fileEncoding))
            {
                sawBegin = true;
                totalCards++;
                if (o.MaxCards is int mc && totalCards > mc)
                    throw new PimLimitExceededException(nameof(VCardReaderOptions.MaxCards), mc, totalCards, line.LineNumber);
                if (o.MaxNestingDepth is int md && stack.Count + 1 > md)
                    throw new PimLimitExceededException(nameof(VCardReaderOptions.MaxNestingDepth), md, stack.Count + 1, line.LineNumber);
                stack.Add(new Frame(line.LineNumber, lineLimits));
                continue;
            }
            if (!line.Malformed && line.NameIs("END") && IsVCard(line, fileEncoding))
            {
                if (stack.Count == 0)
                {
                    ctx.Warn(PimWarningCode.UnmatchedEnd, line.LineNumber, "END:VCARD without BEGIN:VCARD.");
                    outside.Add(fileEncoding.GetString(logical.Bytes));
                    continue;
                }
                Close(stack, cards, orphans, ctx);
                continue;
            }
            if (stack.Count == 0)
            {
                ctx.Warn(PimWarningCode.LineOutsideComponent, line.LineNumber, "Text outside BEGIN:VCARD … END:VCARD.");
                outside.Add(fileEncoding.GetString(logical.Bytes));
                continue;
            }
            Frame top = stack[^1];
            if (o.MaxPropertiesPerCard is int mp && top.Lines.Count + 1 > mp)
                throw new PimLimitExceededException(nameof(VCardReaderOptions.MaxPropertiesPerCard), mp, top.Lines.Count + 1, line.LineNumber);
            top.Lines.Add(line);
            top.Folds.Add(logical.Folds);
        }

        while (stack.Count > 0)
        {
            ctx.Warn(PimWarningCode.MissingEnd, stack[^1].BeginLine, "BEGIN:VCARD is not closed before the end of the input.");
            Close(stack, cards, orphans, ctx);
        }

        if (!sawBegin) throw new PimFormatException("Not a vCard: there is no BEGIN:VCARD.");
        return new VCardReadResult(cards, ctx.Warnings, ctx.NotRecorded, outside, reportedEncoding, source, ctx.Decoding.Replacements);
    }

    private static bool IsVCard(ContentLine line, Encoding e)
        => string.Equals(e.GetString(line.ValueBytes).Trim(), "VCARD", StringComparison.OrdinalIgnoreCase);

    private static bool IsBlank(byte[] b)
    {
        foreach (byte x in b) if (x != ' ' && x != '\t') return false;
        return true;
    }

    private sealed class Frame
    {
        public Frame(int beginLine, LineLimits limits) { BeginLine = beginLine; Limits = limits; }
        public LineLimits Limits { get; }
        public int BeginLine { get; }
        public List<ContentLine> Lines { get; } = new();
        /// <summary>The folds removed from each line's value, by index (null when none).</summary>
        public List<List<FoldPoint>?> Folds { get; } = new();
        /// <summary>Nested cards, with the number of this card's lines read before each one began, and its BEGIN line.</summary>
        public List<(int AfterLines, VCard Card, int BeginLine)> Nested { get; } = new();
    }

    private static void Close(List<Frame> stack, List<VCard> cards, List<VCard> orphans, ReadContext ctx)
    {
        Frame frame = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        VCard card = Build(frame, orphans, ctx);
        if (stack.Count == 0)
        {
            cards.Add(card);
            cards.AddRange(orphans);
            orphans.Clear();
        }
        else stack[^1].Nested.Add((stack[^1].Lines.Count, card, frame.BeginLine));
    }

    private static VCard Build(Frame frame, List<VCard> orphans, ReadContext ctx)
    {
        string? version = null;
        foreach (ContentLine l in frame.Lines)
            if (!l.Malformed && l.NameIs("VERSION"))
            {
                if (version is null) version = ctx.FileEncoding.GetString(l.ValueBytes).Trim();
                else ctx.Warn(PimWarningCode.DuplicateProperty, l.LineNumber,
                    $"VERSION is given more than once in the card that begins on line {frame.BeginLine}; the first ({version}) is used. Both are kept.");
            }
        Dialect dialect = VCard.DialectOf(version);
        Refold(frame, dialect, ctx);
        var card = new VCard();
        foreach (ContentLine l in frame.Lines) card.Properties.Add(BuildProperty(l, dialect, ctx));

        foreach (var (after, nested, beginLine) in frame.Nested)
        {
            VCardProperty? host = after > 0 ? card.Properties[after - 1] : null;
            if (host is not null && !host.IsMalformed && host.EmbeddedCard is null && host.EscapedValue.Trim().Length == 0)
                host.EmbeddedCard = nested;
            else
            {
                // D-431 H7: nothing is added to the outer card; the nested card is read as a card of its own.
                string outerName = card.FormattedName is string fn ? $" (FN \"{fn}\")" : "";
                string innerName = nested.FormattedName is string nfn ? $" (FN \"{nfn}\")" : "";
                ctx.Warn(PimWarningCode.MalformedLine, beginLine,
                    $"The card that begins on line {beginLine}{innerName} is inside the card that begins on line {frame.BeginLine}{outerName}, but does not follow an empty property such as AGENT:; it is read as a top-level card, after that card.");
                orphans.Add(nested);
            }
        }
        return card;
    }

    /// <summary>
    /// D-507 (PV-01, PV-02). vCard 2.1 folds long lines "using the RFC 822 folding technique" (vCard 2.1 §2.1.3), and
    /// RFC 822 §3.1.1 unfolds by treating CRLF plus the whitespace as that whitespace: the space stays in the value.
    /// For 2.1 cards the folds the line reader removed from values are put back. A fold right after a quoted-printable
    /// "=" is put back as the soft break it is (RFC 2045), so the decoder removes "=" and the break and keeps the space:
    /// "Ward=" / " 41" reads "Ward 41", not "WardA". In 3.0 and 4.0, RFC 2425 / RFC 6350 unfolding (removing the
    /// space) is right; a fold right after a quoted-printable "=" there is warned, because RFC 2045 would read it
    /// differently.
    /// </summary>
    private static void Refold(Frame frame, Dialect dialect, ReadContext ctx)
    {
        for (int i = 0; i < frame.Lines.Count; i++)
        {
            if (frame.Folds[i] is not List<FoldPoint> folds) continue;
            ContentLine line = frame.Lines[i];
            if (line.Malformed) continue;
            if (dialect != Dialect.VCard21)
            {
                foreach (FoldPoint f in folds)
                    if (f.AfterQuotedPrintableEquals)
                    {
                        ctx.Warn(PimWarningCode.QuotedPrintableFolded, f.LineNumber,
                            "A quoted-printable soft break (\"=\") is followed by a folded line. It is unfolded as this card's version says (RFC 2425 / RFC 6350: the space is removed and \"=\" joins the next characters); quoted-printable (RFC 2045) alone would keep the space as text.");
                        break;
                    }
                continue;
            }
            byte[] old = line.Line;
            // D-514: the space is kept (never altered); it is warned when it looks added by the producer rather than
            // part of the text: next to other whitespace (a double space), or at the very start of the value.
            if (Rfc822Fold.Unusual(old, line.ValueStart, folds) is FoldPoint u)
                ctx.Warn(PimWarningCode.FoldWhitespaceKept, u.LineNumber, Rfc822Fold.UnusualMessage(old, line.ValueStart, u, "vCard 2.1"));
            long size = Rfc822Fold.RestoredLength(old, folds);
            if (ctx.Options?.MaxUnfoldedLineBytes is long max && size > max)
                throw new PimLimitExceededException(nameof(VCardReaderOptions.MaxUnfoldedLineBytes), max, size, line.LineNumber);
            byte[] bytes = Rfc822Fold.Restore(old, folds);
            frame.Lines[i] = ContentLineParser.Parse(new LogicalLine(bytes, line.LineNumber), ctx.FileEncoding, frame.Limits);
        }
    }

    internal static VCardProperty BuildProperty(ContentLine line, Dialect dialect, ReadContext ctx)
    {
        Encoding fileEnc = ctx.FileEncoding;
        var p = new VCardProperty(line.Name, dialect) { Group = line.Group, LineNumber = line.LineNumber };
        if (line.Malformed)
        {
            p.IsMalformed = true;
            p.RawValue = fileEnc.GetString(line.WholeLine);
            ctx.Warn(PimWarningCode.MalformedLine, line.LineNumber, "The line has no colon; it is kept as a malformed property.");
            return p;
        }

        bool caret = TextCodec.UsesCaretEncoding(dialect);
        foreach (RawParameter rp in line.Parameters)
        {
            var values = new List<string>(rp.Values.Count);
            foreach (string v in rp.Values) values.Add(caret ? TextCodec.CaretDecode(v) : v);
            p.Parameters.Add(new VCardParameter(rp.Name, values, rp.Bare));
        }

        p.RawValue = fileEnc.GetString(line.ValueBytes);
        TransferEncoding transfer = line.Transfer;

        Encoding valueEnc = fileEnc;
        RawParameter? cs = line.Find("CHARSET");
        if (cs is not null && cs.Values.Count > 0)
        {
            Encoding? e = TextEncodings.FromLabel(cs.Values[0]);
            if (e is null)
                ctx.Warn(PimWarningCode.UnknownCharset, line.LineNumber, $"CHARSET=\"{cs.Values[0]}\" is not known; the file's encoding is used.");
            else valueEnc = e;
        }

        int replaced;
        switch (transfer)
        {
            case TransferEncoding.QuotedPrintable:
            {
                byte[] decoded = TextCodec.QuotedPrintableDecode(line.ValueBytes, out bool bad);
                if (bad) ctx.Warn(PimWarningCode.InvalidQuotedPrintable, line.LineNumber, "A bad \"=\" sequence in a quoted-printable value is kept as written.");
                p.EscapedValue = ctx.Decoding.Decode(valueEnc, decoded, out replaced);
                break;
            }
            case TransferEncoding.Base64:
            {
                p.EscapedValue = ctx.Decoding.Decode(fileEnc, line.ValueBytes, out replaced);
                byte[]? data = DecodeBinary(p.EscapedValue, line.LineNumber, ctx, out bool omitted);
                p.SetBinary(data, p.GetParameter("TYPE"), BinaryForm.EncodingParameter);
                p.DataOmitted = omitted;
                break;
            }
            default:
            {
                p.EscapedValue = ctx.Decoding.Decode(ctx.FromString ? fileEnc : valueEnc, line.ValueBytes, out replaced);
                if (IsBinaryName(p.Name) && p.EscapedValue.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                    ReadDataUri(p, line.LineNumber, ctx);
                break;
            }
        }
        if (replaced > 0)
            ctx.Warn(PimWarningCode.ReplacementCharacters, line.LineNumber, $"{replaced} invalid byte(s) were read as U+FFFD.");
        return p;
    }

    internal static bool IsBinaryName(string name)
        => name.Equals("PHOTO", StringComparison.OrdinalIgnoreCase) || name.Equals("LOGO", StringComparison.OrdinalIgnoreCase)
        || name.Equals("SOUND", StringComparison.OrdinalIgnoreCase) || name.Equals("KEY", StringComparison.OrdinalIgnoreCase);

    private static void ReadDataUri(VCardProperty p, int lineNumber, ReadContext ctx)
    {
        string v = p.EscapedValue;
        int comma = v.IndexOf(',');
        if (comma < 0) return;
        string meta = v[5..comma];
        if (!meta.EndsWith(";base64", StringComparison.OrdinalIgnoreCase)) return; // a percent-encoded data: URI stays a URI
        string mediaType = meta[..^7];
        byte[]? data = DecodeBinary(v[(comma + 1)..], lineNumber, ctx, out bool omitted);
        p.SetBinary(data, mediaType.Length > 0 ? mediaType : null, BinaryForm.DataUri);
        p.DataOmitted = omitted;
    }

    private static byte[]? DecodeBinary(string base64, int lineNumber, ReadContext ctx, out bool omitted)
    {
        omitted = false;
        long size = TextCodec.Base64DecodedLength(base64);
        if (ctx.Options.MaxBinaryBytes is long max && size > max)
        {
            omitted = true;
            ctx.Warn(PimWarningCode.BinaryOmitted, lineNumber, $"Inline data of about {size} bytes is larger than MaxBinaryBytes ({max}); it was not decoded.");
            return null;
        }
        byte[]? data = TextCodec.Base64Decode(base64);
        if (data is null) ctx.Warn(PimWarningCode.InvalidBase64, lineNumber, "The base64 value cannot be decoded; its text is kept.");
        return data;
    }
}

/// <summary>State of one read call.</summary>
internal sealed class ReadContext
{
    private readonly List<PimWarning> _warnings = new();

    public ReadContext(VCardReaderOptions o, Encoding fileEncoding, bool fromString)
        : this(o.Strict, o.MaxWarnings, fileEncoding, fromString)
    {
        Options = o;
    }

    public ReadContext(bool strict, int? maxWarnings, Encoding fileEncoding, bool fromString)
    {
        Strict = strict;
        MaxWarnings = maxWarnings;
        FileEncoding = fileEncoding;
        FromString = fromString;
        Options = null!;
    }

    public VCardReaderOptions Options { get; }
    public bool Strict { get; }
    public int? MaxWarnings { get; }
    public Encoding FileEncoding { get; }
    public bool FromString { get; }
    public Decoding Decoding { get; } = new();
    public IReadOnlyList<PimWarning> Warnings => _warnings;
    public long NotRecorded { get; private set; }

    public void Warn(PimWarningCode code, int? line, string message)
    {
        if (Strict) throw new PimFormatException(code + ": " + message, line);
        if (MaxWarnings is int max && _warnings.Count >= max) { NotRecorded++; return; }
        _warnings.Add(new PimWarning(code, line, message));
    }
}

/// <summary>Reads a stream to its end under a size cap.</summary>
internal static class StreamInput
{
    internal static byte[] ReadAll(Stream input, long? max, CancellationToken ct)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (!input.CanRead) throw new ArgumentException("The stream cannot be read.", nameof(input));
        if (max is long m && input.CanSeek && input.Length - input.Position > m)
            throw new PimLimitExceededException("MaxInputBytes", m, input.Length - input.Position);
        using var ms = new MemoryStream();
        var buf = new byte[81920];
        int n;
        while ((n = input.Read(buf, 0, buf.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            if (max is long cap && ms.Length + n > cap) throw new PimLimitExceededException("MaxInputBytes", cap, ms.Length + n);
            ms.Write(buf, 0, n);
        }
        return ms.ToArray();
    }
}

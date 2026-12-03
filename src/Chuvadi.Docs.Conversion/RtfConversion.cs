using System;
using System.IO;
using System.Text;
using System.Threading;
using Chuvadi.Docs.Conversion.Internal;
using Chuvadi.Docs.Model;
using Chuvadi.Internal.Rtf;

namespace Chuvadi.Docs.Conversion;

/// <summary>
/// Rich Text Format import (2.5.0, D-424): an .rtf file, as Word, WordPad and mail clients write it, into a
/// Chuvadi.Docs <see cref="Document"/>.
///
/// <para><b>Read:</b> character formatting (bold, italic, every underline style, strike and double strike, size,
/// fonts with their character sets, colour, highlight and shading, super- and subscript, raised and lowered text,
/// hidden, caps, small caps, outline, shadow, emboss, engrave, spacing and scale); paragraphs (alignment, indents,
/// spacing, line spacing, keep and page-break options, tab stops, styles from the style sheet); tables (cell widths,
/// horizontal and vertical merges, nested tables by <c>\itap</c>, row height and header rows, cell shading and
/// vertical alignment); list labels as text; fields as their result, with <c>HYPERLINK</c> as a link that is never
/// followed; PNG, JPEG, EMF and WMF pictures; headers, footers, footnotes and endnotes; page breaks, sections,
/// page size and margins; document properties. Text is decoded with <c>\ansicpg</c>, the font's <c>\fcharset</c>
/// and <c>\uN</c> (with <c>\ucN</c> fallback skipping); a Symbol-font character becomes a symbol run.</para>
///
/// <para><b>Not read:</b> OLE objects (<c>\object</c>: their displayed picture or text is kept, with a warning),
/// drawing objects and floating shapes (their fallback result is kept), bookmarks, revisions, comments and
/// embedded fonts. Encapsulated HTML (<c>\fromhtml</c>, from mail) is read as the RTF it also is; extracting the
/// HTML is Chuvadi.Mail's job.</para>
///
/// <para><b>Untrusted input:</b> limits are on by default (<see cref="RtfImportOptions"/>); the reader is iterative
/// (no recursion) and checks the token, group, paragraph, run, picture and table limits as it reads. A breach throws
/// <see cref="DocxLimitExceededException"/>; malformed RTF throws <see cref="DocxFormatException"/>; nothing else
/// escapes but <see cref="OperationCanceledException"/> and argument errors. No partial result is ever returned.</para>
/// </summary>
public static class RtfConversion
{
    /// <summary>Builds a new document from RTF bytes.</summary>
    public static Document Import(byte[] rtf, RtfImportOptions? options = null, CancellationToken cancellationToken = default)
        => ImportDetailed(rtf, null, options, cancellationToken).Document;

    /// <summary>Builds a new document from an RTF stream (read to its end, within <see cref="RtfImportOptions.MaxInputBytes"/>).</summary>
    public static Document Import(Stream rtf, RtfImportOptions? options = null, CancellationToken cancellationToken = default)
        => ImportDetailed(rtf, null, options, cancellationToken).Document;

    /// <summary>
    /// Builds a new document from RTF held in a string. Characters up to U+00FF are taken as the bytes they stand for
    /// (RTF is a byte format); any character above becomes a <c>{\uc0\uN }</c> escape, so nothing is lost.
    /// </summary>
    public static Document Import(string rtf, RtfImportOptions? options = null, CancellationToken cancellationToken = default)
        => ImportDetailed(rtf, null, options, cancellationToken).Document;

    /// <summary>Appends RTF to <paramref name="target"/> (its body, notes and section headers). The target is unchanged when the call throws.</summary>
    public static void Import(byte[] rtf, Document target, RtfImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        ImportDetailed(rtf, target, options, cancellationToken);
    }

    /// <summary>Imports RTF bytes (into <paramref name="target"/>, or a new document when null) with the warnings and blocked links.</summary>
    public static ConversionResult ImportDetailed(byte[] rtf, Document? target = null, RtfImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (rtf is null) throw new ArgumentNullException(nameof(rtf));
        var o = options ?? new RtfImportOptions();
        o.Validate();
        if (o.MaxInputBytes is long max && rtf.Length > max)
            throw new DocxLimitExceededException(nameof(RtfImportOptions.MaxInputBytes), max, rtf.Length, "the RTF input is larger than allowed.");
        cancellationToken.ThrowIfCancellationRequested();

        if (target is not null)
        {
            // A dry run into a scratch document first, so a limit or format error leaves the target untouched.
            Run(rtf, new Document(), o, cancellationToken, isTarget: true);
            return Run(rtf, target, o, cancellationToken, isTarget: true);
        }
        return Run(rtf, new Document(), o, cancellationToken, isTarget: false);
    }

    /// <summary>As <see cref="ImportDetailed(byte[], Document?, RtfImportOptions?, CancellationToken)"/>, from a stream read to its end.</summary>
    public static ConversionResult ImportDetailed(Stream rtf, Document? target = null, RtfImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (rtf is null) throw new ArgumentNullException(nameof(rtf));
        var o = options ?? new RtfImportOptions();
        o.Validate();
        long max = o.MaxInputBytes ?? Array.MaxLength;
        var ms = new MemoryStream();
        var buf = new byte[81920];
        int n;
        while ((n = rtf.Read(buf, 0, buf.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ms.Length + n > max)
                throw new DocxLimitExceededException(nameof(RtfImportOptions.MaxInputBytes), max, ms.Length + n, "the RTF input is larger than allowed.");
            ms.Write(buf, 0, n);
        }
        return ImportDetailed(ms.ToArray(), target, o, cancellationToken);
    }

    /// <summary>As <see cref="ImportDetailed(byte[], Document?, RtfImportOptions?, CancellationToken)"/>, from a string (see <see cref="Import(string, RtfImportOptions?, CancellationToken)"/>).</summary>
    public static ConversionResult ImportDetailed(string rtf, Document? target = null, RtfImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (rtf is null) throw new ArgumentNullException(nameof(rtf));
        return ImportDetailed(StringToBytes(rtf), target, options, cancellationToken);
    }

    /// <summary>True when <paramref name="data"/> starts with <c>{\rtf</c> (after optional spaces, CR and LF). A sniff only.</summary>
    public static bool IsRtf(ReadOnlySpan<byte> data)
    {
        int i = 0;
        while (i < data.Length && data[i] is (byte)' ' or (byte)'\r' or (byte)'\n' or (byte)'\t') i++;
        return RtfTokenizer.IsRtf(data.Slice(i));
    }

    private static ConversionResult Run(byte[] rtf, Document doc, RtfImportOptions o, CancellationToken ct, bool isTarget)
    {
        var reader = new RtfDocumentReader(rtf, doc, o, ct, isTarget);
        try
        {
            reader.Read();
        }
        catch (RtfLimitExceededException ex)
        {
            string name = ex.Limit switch
            {
                RtfLimit.GroupDepth => nameof(RtfImportOptions.MaxGroupDepth),
                RtfLimit.Tokens => nameof(RtfImportOptions.MaxTokens),
                RtfLimit.BinaryBytes => nameof(RtfImportOptions.MaxImageBytes),
                _ => nameof(RtfImportOptions.MaxInputBytes),
            };
            throw new DocxLimitExceededException(name, ex.Maximum, ex.Actual, "the RTF exceeds a limit (at byte " + ex.Offset + ").", ex);
        }
        catch (RtfFormatException ex)
        {
            throw new DocxFormatException("Not a valid RTF document: " + ex.Message, ex);
        }
        return new ConversionResult(doc, reader.Warnings, reader.Blocked);
    }

    private static byte[] StringToBytes(string s)
    {
        bool wide = false;
        foreach (char c in s) if (c > 0xFF) { wide = true; break; }
        if (!wide) return Encoding.Latin1.GetBytes(s);
        var sb = new StringBuilder(s.Length + 16);
        foreach (char c in s)
        {
            if (c <= 0xFF) sb.Append(c);
            else sb.Append("{\\uc0\\u").Append(((short)c).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(" }");
        }
        return Encoding.Latin1.GetBytes(sb.ToString());
    }
}

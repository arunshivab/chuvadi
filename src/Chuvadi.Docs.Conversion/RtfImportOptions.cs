using System;
using System.Collections.Generic;

namespace Chuvadi.Docs.Conversion;

/// <summary>
/// Options for <see cref="RtfConversion"/> (2.5.0, D-424). <c>new RtfImportOptions()</c> is safe for untrusted
/// input; <see cref="ForTrustedInput"/> is the explicit opt-out. Every limit is a nullable property where null turns
/// that one check off. A breach throws <see cref="Chuvadi.Docs.Model.DocxLimitExceededException"/> naming the limit,
/// and the call produces no partial result (an import into a <c>target</c> document leaves it as it was).
/// </summary>
public sealed class RtfImportOptions : ImportOptions
{
    /// <summary>Creates the safe defaults. EMF and WMF pictures are imported too (Word shows them), on top of the base types.</summary>
    public RtfImportOptions()
    {
        AllowedImageTypes.Add("image/x-emf");
        AllowedImageTypes.Add("image/x-wmf");
    }

    /// <summary>The input's size in bytes. Default 64 MiB.</summary>
    public long? MaxInputBytes { get; set; } = 64L * 1024 * 1024;

    /// <summary>Open groups (<c>{</c>) at any point. Default 256. The reader never recurses; this bounds the state it keeps per group.</summary>
    public int? MaxGroupDepth { get; set; } = 256;

    /// <summary>Tokens read (text runs, control words, groups, hex bytes). Default 16 Mi. Bounds the work.</summary>
    public long? MaxTokens { get; set; } = 16L * 1024 * 1024;

    /// <summary>Paragraphs created, in every story (body, tables, notes, headers, footers). Default 1,000,000.</summary>
    public int? MaxParagraphs { get; set; } = 1_000_000;

    /// <summary>Runs created (text, tabs, breaks, pictures, symbols, note marks). Default 2,000,000.</summary>
    public int? MaxRuns { get; set; } = 2_000_000;

    /// <summary>
    /// The code page for text when the document names none (<c>\ansicpg</c>) and the font's character set gives none.
    /// Default 1252 (Windows Western, RTF's own default for <c>\ansi</c>).
    /// </summary>
    public int DefaultCodePage { get; set; } = 1252;

    /// <summary>Link schemes kept for <c>HYPERLINK</c> fields; other links become plain text and are listed in <see cref="ConversionResult.BlockedResources"/>. Default http, https, mailto, tel, ftp.</summary>
    public HashSet<string> AllowedLinkSchemes { get; } = new(StringComparer.OrdinalIgnoreCase) { "http", "https", "mailto", "tel", "ftp" };

    /// <summary>Relative links (no scheme) are kept. Default true. A link is never followed.</summary>
    public bool AllowRelativeLinks { get; set; } = true;

    /// <summary>Read the document information group (title, subject, author, keywords, comments) into <see cref="Chuvadi.Docs.Model.Document.Properties"/>; a target's properties already set are kept. Default true.</summary>
    public bool ImportDocumentProperties { get; set; } = true;

    /// <summary>Read the page size and margins (<c>\paperw</c>, <c>\margl</c> and the section forms). Default true. Ignored for an import into a target document.</summary>
    public bool ImportPageSetup { get; set; } = true;

    /// <summary>Limits for input the caller trusts: no input, token, paragraph or run caps; group depth 1,024; pictures up to 256 MiB.</summary>
    public static RtfImportOptions ForTrustedInput()
    {
        var o = new RtfImportOptions
        {
            MaxInputBytes = null,
            MaxGroupDepth = 1024,
            MaxTokens = null,
            MaxParagraphs = null,
            MaxRuns = null,
            MaxImageBytes = 256L * 1024 * 1024,
            MaxTableCells = int.MaxValue,
        };
        return o;
    }

    internal void Validate()
    {
        if (MaxInputBytes < 0) throw new ArgumentOutOfRangeException(nameof(MaxInputBytes));
        if (MaxGroupDepth < 1) throw new ArgumentOutOfRangeException(nameof(MaxGroupDepth));
        if (MaxTokens < 1) throw new ArgumentOutOfRangeException(nameof(MaxTokens));
        if (MaxParagraphs < 0) throw new ArgumentOutOfRangeException(nameof(MaxParagraphs));
        if (MaxRuns < 0) throw new ArgumentOutOfRangeException(nameof(MaxRuns));
        if (MaxImageBytes < 0) throw new ArgumentOutOfRangeException(nameof(MaxImageBytes));
        if (MaxTableNesting < 1) throw new ArgumentOutOfRangeException(nameof(MaxTableNesting));
        if (MaxTableCells < 0) throw new ArgumentOutOfRangeException(nameof(MaxTableCells));
    }
}

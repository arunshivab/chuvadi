using System;

namespace Chuvadi.Docs.Legacy;

/// <summary>
/// Limits and choices for reading a legacy .doc with <see cref="LegacyDocument"/>. The defaults are safe for untrusted
/// input (mail attachments, uploads); <see cref="ForTrustedInput"/> raises them for very large documents from a trusted
/// source. Null turns one check off. A breach throws <see cref="Model.DocxLimitExceededException"/> naming the limit.
/// </summary>
public sealed class LegacyDocReaderOptions
{
    /// <summary>The whole file: 256 MiB.</summary>
    public long? MaxInputBytes { get; set; } = 256L * 1024 * 1024;

    /// <summary>Characters of document text (all stories together): 32 Mi.</summary>
    public long? MaxCharacters { get; set; } = 32L * 1024 * 1024;

    /// <summary>Paragraphs (all stories): 1,000,000, as Docs' text and RTF imports.</summary>
    public int? MaxParagraphs { get; set; } = 1_000_000;

    /// <summary>Runs (formatting changes, fields, pictures, marks): 2,000,000.</summary>
    public int? MaxRuns { get; set; } = 2_000_000;

    /// <summary>Pieces in the piece table: 1,000,000.</summary>
    public int? MaxPieces { get; set; } = 1_000_000;

    /// <summary>Tables nested inside table cells: 64, as Chuvadi.Docs' MaxNestingDepth. Deeper tables are refused.</summary>
    public int? MaxTableNesting { get; set; } = 64;

    /// <summary>Bytes of one picture: 64 MiB. A larger picture is left out and listed.</summary>
    public long? MaxPictureBytes { get; set; } = 64L * 1024 * 1024;

    /// <summary>Directory entries of the compound file: 65,536.</summary>
    public int? MaxDirectoryEntries { get; set; } = 65_536;

    /// <summary>Read the pictures (inline and floating). Default true.</summary>
    public bool ReadPictures { get; set; } = true;

    /// <summary>Read the tracked changes as revisions; false shows the document with every change accepted. Default true.</summary>
    public bool ReadRevisions { get; set; } = true;

    /// <summary>Limits for very large documents from a trusted source: no limit on bytes, characters, paragraphs, runs, pieces or pictures; table nesting stays 64 so the process stays safe from stack overflow.</summary>
    public static LegacyDocReaderOptions ForTrustedInput() => new()
    {
        MaxInputBytes = null,
        MaxCharacters = null,
        MaxParagraphs = null,
        MaxRuns = null,
        MaxPieces = null,
        MaxTableNesting = 64,
        MaxPictureBytes = null,
        MaxDirectoryEntries = 1_048_576,
    };

    internal void Validate()
    {
        static void Pos(long? v, string name) { if (v is long n && n < 1) throw new ArgumentOutOfRangeException(name, n, "A limit must be at least 1, or null for none."); }
        Pos(MaxInputBytes, nameof(MaxInputBytes));
        Pos(MaxCharacters, nameof(MaxCharacters));
        Pos(MaxParagraphs, nameof(MaxParagraphs));
        Pos(MaxRuns, nameof(MaxRuns));
        Pos(MaxPieces, nameof(MaxPieces));
        Pos(MaxTableNesting, nameof(MaxTableNesting));
        Pos(MaxPictureBytes, nameof(MaxPictureBytes));
        Pos(MaxDirectoryEntries, nameof(MaxDirectoryEntries));
    }
}

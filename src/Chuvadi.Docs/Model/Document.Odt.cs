using System;
using System.IO;
using System.Threading;
using Chuvadi.Docs.Internal;
using Chuvadi.Docs.Internal.Odf;

namespace Chuvadi.Docs.Model;

public sealed partial class Document
{
    /// <summary>
    /// Loads an OpenDocument text file (.odt, .ott template, flat .fodt) as an editable document (2.5.0). Read-only
    /// support: the document can be edited and saved as .docx; .odt is not written.
    /// </summary>
    /// <remarks>
    /// <para><b>Read:</b> paragraph and character styles with their inheritance (the default style becomes
    /// <see cref="Defaults"/>, "Default Paragraph Style" becomes Normal, "Heading 1"…"9" become Word's heading styles),
    /// automatic styles as direct formatting, spans, links (kept as written, never followed), bookmarks, lists and their
    /// labels (bullets, numbers, prefix and suffix, levels shown, restarts and continued lists), outline numbering of
    /// headings, tables (column widths, row heights, header rows, column and row spans, cell shading, borders and
    /// padding, nested tables), pictures (in the package or embedded in flat XML) and text boxes, as character or
    /// floating, headers and footers (left, right and first page), page size, margins and columns per master page
    /// (a paragraph naming another master page starts a section), footnotes and endnotes (custom labels kept),
    /// comments and their ranges, document properties, and tracked changes as revisions: insertions and deletions of
    /// text and paragraph breaks, and format changes (ODF does not record the earlier formatting, so a format change's
    /// old format is the current one: rejecting it changes nothing). Fields show their current text; page number and
    /// page count become PAGE and NUMPAGES fields.</para>
    /// <para><b>Not read:</b> drawing shapes without text, embedded objects without a replacement picture, linked
    /// (external) pictures, SVG pictures without a raster alternative, forms, index and change-tracking settings, text
    /// transformations Word has no equivalent for (lowercase, capitalize). A table wider than Word's 63 columns keeps the
    /// extra cells' content in the row's last cell. Missing or unreadable pictures and optional parts are listed in
    /// <see cref="SkippedParts"/>.</para>
    /// <para><b>Limits:</b> every limit of <paramref name="options"/> applies as to .docx (package and part bytes, zip
    /// entries and compression ratio, XML depth, elements, nesting depth), plus cancellation. A password-protected file
    /// needs the overload with a password; without one it is <see cref="DocxPasswordRequiredException"/>.</para>
    /// </remarks>
    /// <exception cref="DocxFormatException">Not an OpenDocument text file, or damaged.</exception>
    /// <exception cref="DocxPasswordRequiredException">The file is password-protected.</exception>
    /// <exception cref="DocxSecurityLimitException">A limit of <paramref name="options"/> was exceeded.</exception>
    public static Document LoadOdt(Stream input, DocxReaderOptions? options = null, CancellationToken cancellationToken = default)
        => LoadOdt(input, password: null, options, cancellationToken);

    /// <summary>Loads a password-protected (or plain) OpenDocument text file. See <see cref="LoadOdt(Stream, string?, DocxReaderOptions?, CancellationToken)"/>.</summary>
    public static Document LoadOdt(Stream input, string? password)
        => LoadOdt(input, password, null, CancellationToken.None);

    /// <summary>
    /// Loads an OpenDocument text file that may be password-protected (2.5.0, Q-ODT1), as
    /// <see cref="LoadOdt(Stream, DocxReaderOptions?, CancellationToken)"/> loads a plain one. A plain file ignores the password.
    /// </summary>
    /// <remarks>
    /// <para><b>Encryptions read:</b> the three kinds OpenDocument files use.</para>
    /// <list type="bullet">
    /// <item>AES-CBC with PBKDF2 and a SHA-256 start key: ODF 1.2 and later, what LibreOffice 3.5 and later write
    /// by default. AES-256 is what is written; AES-128 and AES-192 are read too.</item>
    /// <item>Blowfish CFB with PBKDF2 and a SHA-1 start key: ODF 1.0 and 1.1, as OpenOffice.org and LibreOffice write
    /// when saving in ODF 1.1. Passwords StarOffice encoded as Windows-1252, and the faulty SHA-1 of LibreOffice before
    /// 6.1, are tried as LibreOffice tries them.</item>
    /// <item>"Wholesome" AES-GCM with Argon2id: LibreOffice 24.2 and later, experimental. The whole package is
    /// encrypted as one entry. AES-GCM on single entries is read too.</item>
    /// </list>
    /// <para><b>Errors:</b>
    /// <list type="bullet">
    /// <item>A missing or wrong password is <see cref="DocxPasswordRequiredException"/>, "This file is encrypted; supply
    /// a password to read it." or "Incorrect password.".</item>
    /// <item>Encryption outside these kinds is <see cref="DocxPasswordRequiredException"/>, "The document's encryption
    /// is not supported: …".</item>
    /// <item>A file damaged after the password checked out is <see cref="DocxFormatException"/>.</item>
    /// </list></para>
    /// <para><b>Limits:</b> the key derivation's cost is checked before it starts. The PBKDF2 iterations are bounded by
    /// <see cref="DocxReaderOptions.MaxSpinCount"/>, and Argon2id's memory and passes by
    /// <see cref="DocxReaderOptions.MaxArgon2MemoryKib"/> and <see cref="DocxReaderOptions.MaxArgon2Iterations"/>. Every
    /// decrypted part is inflated within <see cref="DocxReaderOptions.MaxPartBytes"/>,
    /// <see cref="DocxReaderOptions.MaxCompressionRatio"/>, <see cref="DocxReaderOptions.MaxTotalUncompressedBytes"/>
    /// and its declared size.</para>
    /// </remarks>
    public static Document LoadOdt(Stream input, string? password, DocxReaderOptions? options, CancellationToken cancellationToken = default)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        options ??= new DocxReaderOptions();
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            byte[] bytes;
            using (var ms = PackageGuard.CopyBounded(input, options, cancellationToken)) bytes = ms.ToArray();
            var o = options.ForOperation();
            var pkg = OdfPackage.Open(bytes, o, cancellationToken, password);
            return new OdtBuilder(pkg, o, cancellationToken).Build();
        }
        catch (Exception ex) when (!DocxErrors.IsContract(ex))
        {
            throw DocxErrors.Wrap(ex, OdtReadMessage);
        }
    }

    /// <summary>Loads an OpenDocument text file from a path. See <see cref="LoadOdt(Stream, DocxReaderOptions?, CancellationToken)"/>.</summary>
    public static Document LoadOdt(string path, DocxReaderOptions? options = null, CancellationToken cancellationToken = default)
        => LoadOdt(path, password: null, options, cancellationToken);

    /// <summary>Loads a password-protected (or plain) OpenDocument text file from a path.</summary>
    public static Document LoadOdt(string path, string? password)
        => LoadOdt(path, password, null, CancellationToken.None);

    /// <summary>Loads a password-protected (or plain) OpenDocument text file from a path. See <see cref="LoadOdt(Stream, string?, DocxReaderOptions?, CancellationToken)"/>.</summary>
    public static Document LoadOdt(string path, string? password, DocxReaderOptions? options, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return LoadOdt(fs, password, options, cancellationToken);
    }

    internal const string OdtReadMessage = "Not a valid OpenDocument text file:";
}

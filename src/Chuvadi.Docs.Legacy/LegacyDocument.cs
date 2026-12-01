using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Chuvadi.Docs.Legacy.Internal;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy;

/// <summary>The result of reading a .doc: the document, and what could not be carried over.</summary>
public sealed class LegacyLoadResult
{
    internal LegacyLoadResult(Document document, IReadOnlyList<string> warnings) { Document = document; Warnings = warnings; }

    /// <summary>The document, editable and savable as .docx.</summary>
    public Document Document { get; }

    /// <summary>What was left out or changed in reading, in plain words (an empty list when nothing was).</summary>
    public IReadOnlyList<string> Warnings { get; }
}

/// <summary>
/// Reads Word 97–2003 documents (.doc and .dot, the binary format) into a Chuvadi.Docs <see cref="Document"/>.
/// Read-only: the document is saved as .docx. Encrypted files (RC4 and RC4 CryptoAPI) are read with their password.
/// </summary>
public static class LegacyDocument
{
    /// <summary>Loads a .doc. See <see cref="LoadDetailed(Stream, string?, LegacyDocReaderOptions?, CancellationToken)"/>.</summary>
    public static Document Load(Stream input, string? password = null, LegacyDocReaderOptions? options = null, CancellationToken cancellationToken = default)
        => LoadDetailed(input, password, options, cancellationToken).Document;

    /// <summary>Loads a .doc from a path.</summary>
    public static Document Load(string path, string? password = null, LegacyDocReaderOptions? options = null, CancellationToken cancellationToken = default)
        => LoadDetailed(path, password, options, cancellationToken).Document;

    /// <summary>Loads a .doc from a path, with the warnings.</summary>
    public static LegacyLoadResult LoadDetailed(string path, string? password = null, LegacyDocReaderOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path required.", nameof(path));
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return LoadDetailed(fs, password, options, cancellationToken);
    }

    /// <summary>
    /// Loads a .doc (the stream is read to its end and not closed), with the list of what could not be carried over.
    /// </summary>
    /// <exception cref="DocxFormatException">Not a Word 97–2003 document (another format, Word 6/95, damaged).</exception>
    /// <exception cref="DocxPasswordRequiredException">Encrypted, and the password is missing or wrong, or the encryption is not supported (XOR obfuscation).</exception>
    /// <exception cref="DocxLimitExceededException">A limit of <paramref name="options"/> was exceeded.</exception>
    public static LegacyLoadResult LoadDetailed(Stream input, string? password = null, LegacyDocReaderOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        options ??= new LegacyDocReaderOptions();
        options.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var bytes = ReadAll(input, options.MaxInputBytes, cancellationToken);
            var file = DocFile.Open(bytes, password, options, cancellationToken);
            var builder = new DocBuilder(file, options, cancellationToken);
            var doc = builder.Build();
            return new LegacyLoadResult(doc, builder.Warnings.AsReadOnly());
        }
        catch (DocFormatException ex)
        {
            throw new DocxFormatException(LegacyErrors.ReadMessage + " " + ex.Message, ex);
        }
        catch (Exception ex) when (ex is not (DocxFormatException or DocxPasswordRequiredException or DocxLimitExceededException or OperationCanceledException
            or OutOfMemoryException or InsufficientExecutionStackException or ArgumentException or IOException and not EndOfStreamException))
        {
            throw new DocxFormatException(LegacyErrors.ReadMessage + " " + ex.Message, ex);
        }
    }

    /// <summary>True when the bytes start with the compound-file signature that .doc (and .xls, .ppt, .msg) use: a sniff only.</summary>
    public static bool IsLegacyDocument(ReadOnlySpan<byte> header)
        => header.Length >= 8 && header[0] == 0xD0 && header[1] == 0xCF && header[2] == 0x11 && header[3] == 0xE0
           && header[4] == 0xA1 && header[5] == 0xB1 && header[6] == 0x1A && header[7] == 0xE1;

    private static byte[] ReadAll(Stream input, long? max, CancellationToken ct)
    {
        if (input.CanSeek && max is long m && input.Length - input.Position > m)
            throw LegacyErrors.Limit("MaxInputBytes", m, input.Length - input.Position, "bytes of input");
        var ms = new MemoryStream();
        var buf = new byte[81920];
        int n;
        while ((n = input.Read(buf, 0, buf.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            ms.Write(buf, 0, n);
            if (max is long mm && ms.Length > mm) throw LegacyErrors.Limit("MaxInputBytes", mm, ms.Length, "bytes of input");
        }
        return ms.ToArray();
    }
}

using System;
using System.IO;
using System.Threading;
using Chuvadi.Layout.Docs;
using Chuvadi.Layout.Import;
using Chuvadi.Layout.Markup;
using Chuvadi.Layout.Sheets;

namespace Chuvadi.Layout.Documents
{
    /// <summary>
    /// One entry point for a file of unknown kind: the format is detected and the file goes to Chuvadi.Layout.Docs
    /// (.docx), Chuvadi.Layout.Sheets (.xlsx), Chuvadi.Layout.Markup (HTML, and Markdown named by
    /// <see cref="AutoDetectOptions.FileName"/>; since 0.3.2) or the engine (plain text). With <see cref="LayoutOptions.Password"/> an
    /// encrypted Office file is decrypted and laid out as whichever it is; without it, or with a wrong one,
    /// <see cref="LayoutPasswordRequiredException"/> is thrown. This is what the engine's
    /// <see cref="DocumentLayout.Open(Stream, LayoutSourceFormat, LayoutOptions?, CancellationToken)"/> did before the
    /// importers became their own packages (D-115). Works in memory; writes nothing to disk; never touches the network.
    /// </summary>
    public static class AutoDetectLayout
    {
        /// <summary>
        /// Lays out a document from a stream (read to its end, at most <see cref="LayoutLimits.MaxSourceBytes"/>, and
        /// left open). With <see cref="LayoutSourceFormat.Auto"/> the format is sniffed (<see cref="DocumentLayout.Sniff"/>):
        /// .docx documents go to <see cref="DocsLayout"/>, .xlsx workbooks to <see cref="SheetsLayout"/> (encrypted ones
        /// too, when <see cref="LayoutOptions.Password"/> is set), HTML to <see cref="HtmlLayout"/> (sanitized, since 0.3.2),
        /// anything else is read as plain text. <see cref="LayoutSourceFormat.Markdown"/> and <see cref="LayoutSourceFormat.Html"/>
        /// given as the format go to Chuvadi.Layout.Markup. To name the file (Markdown) or set the text encoding, use
        /// <see cref="Open(Stream, AutoDetectOptions?, LayoutOptions?, CancellationToken)"/>.
        /// </summary>
        /// <exception cref="LayoutPasswordRequiredException">An encrypted file and the password is missing (<see cref="LayoutPasswordRequiredException.PasswordGiven"/> false) or wrong (true).</exception>
        /// <exception cref="LayoutFormatException">Not readable (a legacy .doc or .xls too: "The file could not be read: …", naming the old format).</exception>
        /// <exception cref="LayoutLimitExceededException">The input exceeds a <see cref="LayoutLimits"/> limit.</exception>
        public static LaidOutDocument Open(Stream source, LayoutSourceFormat format = LayoutSourceFormat.Auto, LayoutOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(source);
            options ??= new LayoutOptions();
            byte[] bytes = Shared.ReadAll(source, options.Limits.MaxSourceBytes, cancellationToken);
            return Open(bytes, format, options, cancellationToken);
        }

        /// <summary>Lays out a document held in memory (the array is read, never modified). As <see cref="Open(Stream, LayoutSourceFormat, LayoutOptions?, CancellationToken)"/>.</summary>
        /// <exception cref="LayoutPasswordRequiredException">An encrypted file and the password is missing or wrong.</exception>
        /// <exception cref="LayoutFormatException">Not readable (a legacy .doc or .xls too).</exception>
        /// <exception cref="LayoutLimitExceededException">The input exceeds a <see cref="LayoutLimits"/> limit.</exception>
        public static LaidOutDocument Open(byte[] source, LayoutSourceFormat format = LayoutSourceFormat.Auto, LayoutOptions? options = null,
            CancellationToken cancellationToken = default) => Open(source, format, null, options, cancellationToken);

        /// <summary>
        /// Lays out a file of unknown kind from a stream (read to its end, at most <see cref="LayoutLimits.MaxSourceBytes"/>,
        /// and left open), with <paramref name="detect"/> naming the file and setting how text, HTML and Markdown are read.
        /// Since 0.3.2.
        /// </summary>
        /// <exception cref="LayoutPasswordRequiredException">An encrypted file and the password is missing or wrong.</exception>
        /// <exception cref="LayoutFormatException">Not readable (a legacy .doc or .xls too).</exception>
        /// <exception cref="LayoutLimitExceededException">The input exceeds a <see cref="LayoutLimits"/> limit.</exception>
        public static LaidOutDocument Open(Stream source, AutoDetectOptions? detect, LayoutOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(source);
            options ??= new LayoutOptions();
            byte[] bytes = Shared.ReadAll(source, options.Limits.MaxSourceBytes, cancellationToken);
            return Open(bytes, LayoutSourceFormat.Auto, detect, options, cancellationToken);
        }

        /// <summary>As <see cref="Open(Stream, AutoDetectOptions?, LayoutOptions?, CancellationToken)"/>, for a file held in memory (the array is read, never modified). Since 0.3.2.</summary>
        /// <exception cref="LayoutPasswordRequiredException">An encrypted file and the password is missing or wrong.</exception>
        /// <exception cref="LayoutFormatException">Not readable (a legacy .doc or .xls too).</exception>
        /// <exception cref="LayoutLimitExceededException">The input exceeds a <see cref="LayoutLimits"/> limit.</exception>
        public static LaidOutDocument Open(byte[] source, AutoDetectOptions? detect, LayoutOptions? options = null,
            CancellationToken cancellationToken = default) => Open(source, LayoutSourceFormat.Auto, detect, options, cancellationToken);

        private static LaidOutDocument Open(byte[] source, LayoutSourceFormat format, AutoDetectOptions? detect, LayoutOptions? options,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            options ??= new LayoutOptions();
            Shared.Check(nameof(LayoutLimits.MaxSourceBytes), options.Limits.MaxSourceBytes, source.LongLength);
            if (format == LayoutSourceFormat.Auto)
            {
                if (IsOleCompound(source))
                {
                    // An encrypted Office file: what is inside is known only after decryption. A missing or wrong password
                    // is LayoutPasswordRequiredException (D-253). A legacy .doc or .xls is a format error naming the
                    // old format (D-293), never a password prompt.
                    return OpenEncrypted(source, options, cancellationToken);
                }
                format = DocumentLayout.Sniff(source);
                if (format is not (LayoutSourceFormat.Docx or LayoutSourceFormat.Xlsx))
                {
                    // Bytes decide for packages; for the rest the file name, when given, settles text, HTML or Markdown.
                    format = FromFileName(detect?.FileName) ?? format;
                }
            }
            TextImportOptions? text = detect?.Text;
            switch (format)
            {
                case LayoutSourceFormat.Docx:
                    return DocsLayout.Open(source, null, options, cancellationToken);
                case LayoutSourceFormat.Xlsx:
                    return SheetsLayout.Open(source, null, options, cancellationToken);
                case LayoutSourceFormat.Html:
                {
                    HtmlImportOptions? html = detect?.Html;
                    if (text?.Encoding is not null && html?.Encoding is null)
                    {
                        html = html is null ? new HtmlImportOptions { Encoding = text.Encoding } : html with { Encoding = text.Encoding };
                    }
                    return HtmlLayout.Open(source, html, options, cancellationToken);
                }
                case LayoutSourceFormat.Markdown:
                    using (MemoryStream ms = new MemoryStream(source, writable: false))
                    {
                        return MarkdownLayout.Open(ms, detect?.Markdown, options, text?.Encoding, cancellationToken);
                    }
                case LayoutSourceFormat.Text:
                    using (MemoryStream ms = new MemoryStream(source, writable: false))
                    {
                        return DocumentLayout.OpenText(ms, text, options, cancellationToken);
                    }
                default:
                    // The engine's own message for anything unsupported.
                    using (MemoryStream ms = new MemoryStream(source, writable: false))
                    {
                        return DocumentLayout.Open(ms, format, options, cancellationToken);
                    }
            }
        }

        private static LayoutSourceFormat? FromFileName(string? fileName)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                return null;
            }
            string ext = Path.GetExtension(fileName).ToLowerInvariant();
            return ext switch
            {
                ".md" or ".markdown" => LayoutSourceFormat.Markdown,
                ".html" or ".htm" => LayoutSourceFormat.Html,
                ".txt" or ".text" or ".log" or ".csv" or ".tsv" => LayoutSourceFormat.Text,
                _ => null,
            };
        }

        /// <summary>
        /// An encrypted package is a document when Chuvadi.Docs reads it (since Docs 1.5.0, a package whose main part is
        /// not a Word document is rejected), else a workbook.
        /// </summary>
        private static LaidOutDocument OpenEncrypted(byte[] bytes, LayoutOptions options, CancellationToken ct)
        {
            try
            {
                return DocsLayout.Open(bytes, null, options, ct);
            }
            catch (LayoutFormatException ex) when (ex.InnerException is Chuvadi.Docs.Model.DocxFormatException)
            {
                // Not a Word document: a workbook, or nothing readable (Chuvadi.Sheets says which).
            }
            try
            {
                return SheetsLayout.Open(bytes, null, options, ct);
            }
            catch (LayoutFormatException ex) when (ex.InnerException is Chuvadi.Sheets.Model.XlsxFormatException sheets)
            {
                // Neither a document nor a workbook. Since D-293 this is how a legacy .doc or .xls arrives (the Sheets
                // message names the old format), so the message says "file", not "workbook" (D-301).
                throw new LayoutFormatException("The file could not be read: " + sheets.Message, sheets);
            }
        }

        private static bool IsOleCompound(ReadOnlySpan<byte> b) => b.Length >= 8 && b[0] == 0xD0 && b[1] == 0xCF && b[2] == 0x11 && b[3] == 0xE0;
    }
}

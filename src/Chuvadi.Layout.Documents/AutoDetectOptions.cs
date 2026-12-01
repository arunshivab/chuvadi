using Chuvadi.Layout.Import;
using Chuvadi.Layout.Markup;

namespace Chuvadi.Layout.Documents
{
    /// <summary>
    /// How <see cref="AutoDetectLayout"/> treats a file whose kind it must detect (since 0.3.2). Every property is
    /// optional; a null options object or null properties behave as the defaults.
    /// </summary>
    public sealed class AutoDetectOptions
    {
        /// <summary>
        /// The file's name or path, when known (only its extension is read). A .docx or .xlsx package and an encrypted
        /// Office file are always recognised by their bytes, whatever the name says. Otherwise the extension decides:
        /// <c>.md</c> or <c>.markdown</c> is Markdown, <c>.html</c> or <c>.htm</c> is HTML, and <c>.txt</c>, <c>.text</c>,
        /// <c>.log</c>, <c>.csv</c> or <c>.tsv</c> is plain text even when it starts like HTML. With no name, or another
        /// extension, HTML is recognised by its first bytes (<see cref="DocumentLayout.Sniff"/>) and anything else is
        /// plain text; Markdown cannot be recognised from its bytes.
        /// </summary>
        public string? FileName { get; set; }

        /// <summary>
        /// How plain text is decoded and laid out: the encoding (for example a MIME charset, see
        /// <see cref="TextImporter.GetEncoding"/>), the fallback encoding, the font and the page. Its
        /// <see cref="TextImportOptions.Encoding"/> is also the encoding of Markdown without a byte-order mark, and of
        /// HTML when <see cref="Html"/> gives none.
        /// </summary>
        public TextImportOptions? Text { get; set; }

        /// <summary>
        /// How HTML is sanitized and laid out (Chuvadi.Layout.Markup's <see cref="HtmlImportOptions"/>; null = its
        /// defaults: the default sanitizer policy and Strict limits).
        /// </summary>
        public HtmlImportOptions? Html { get; set; }

        /// <summary>How Markdown is laid out (Chuvadi.Layout.Markup's <see cref="MarkdownImportOptions"/>; null = its defaults).</summary>
        public MarkdownImportOptions? Markdown { get; set; }
    }
}

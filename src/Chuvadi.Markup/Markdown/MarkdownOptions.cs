using System;

namespace Chuvadi.Markup.Markdown
{
    /// <summary>How raw HTML in Markdown source is treated.</summary>
    public enum RawHtmlMode
    {
        /// <summary>Raw HTML is parsed into <see cref="HtmlBlock"/>/<see cref="HtmlInline"/> nodes and rendered as escaped text (shows the tags literally). Default.</summary>
        Escape,
        /// <summary>Raw HTML is parsed but omitted from rendered output.</summary>
        Strip,
        /// <summary>Raw HTML is rendered unchanged. Only use when the output is passed through the sanitizer.</summary>
        Passthrough,
    }

    /// <summary>Options for <see cref="MarkdownParser"/>.</summary>
    public sealed class MarkdownOptions
    {
        /// <summary>GFM pipe tables. Default true.</summary>
        public bool Tables { get; set; } = true;

        /// <summary>GFM task list items (<c>- [ ]</c>, <c>- [x]</c>). Default true.</summary>
        public bool TaskLists { get; set; } = true;

        /// <summary>GFM strikethrough (<c>~a~</c>, <c>~~a~~</c>). Default true.</summary>
        public bool Strikethrough { get; set; } = true;

        /// <summary>GFM extended autolinks (bare <c>www.</c>, <c>http(s)://</c>, <c>ftp://</c> and email addresses). Default true.</summary>
        public bool Autolinks { get; set; } = true;

        /// <summary>
        /// GFM footnotes (<c>[^label]</c> references and <c>[^label]:</c> definitions). Default true. When off, a
        /// <c>[^label]:</c> line is an ordinary link reference definition (CommonMark) and the document reports
        /// <see cref="MarkupWarningCode.FootnoteNotSupported"/>.
        /// </summary>
        public bool Footnotes { get; set; } = true;

        /// <summary>
        /// YAML-style front matter: when the text starts with a line <c>---</c>, everything up to the next line that is
        /// <c>---</c> or <c>...</c> is kept byte for byte in <see cref="MarkdownDocument.FrontMatter"/> and not parsed as
        /// Markdown. Not part of CommonMark or GFM. Default false.
        /// </summary>
        public bool FrontMatter { get; set; }

        /// <summary>Resource limits. Default <see cref="MarkupLimits.Strict"/>, safe for untrusted input (D-429); set <c>new MarkupLimits()</c> for the larger trusted-input limits.</summary>
        public MarkupLimits Limits { get; set; } = MarkupLimits.Strict();

        /// <summary>Strict CommonMark 0.31.2: all GFM extensions off.</summary>
        public static MarkdownOptions CommonMark() => new MarkdownOptions
        {
            Tables = false,
            TaskLists = false,
            Strikethrough = false,
            Autolinks = false,
            Footnotes = false,
        };

        /// <summary>CommonMark plus the GFM extensions (tables, task lists, strikethrough, autolinks, footnotes). Same as <c>new MarkdownOptions()</c>.</summary>
        public static MarkdownOptions Gfm() => new MarkdownOptions();

        /// <summary>Returns a copy (limits are cloned too).</summary>
        public MarkdownOptions Clone()
        {
            var c = (MarkdownOptions)MemberwiseClone();
            c.Limits = Limits.Clone();
            return c;
        }
    }
}

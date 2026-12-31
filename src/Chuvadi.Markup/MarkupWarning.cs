using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Chuvadi.Markup
{
    /// <summary>How serious a <see cref="MarkupWarning"/> is.</summary>
    public enum MarkupWarningSeverity
    {
        /// <summary>Content of the input is missing from the result (for example a removed URL or table cell).</summary>
        ContentLoss,
        /// <summary>The content is all there, but its form is approximated (for example a structure past a limit).</summary>
        Approximation,
    }

    /// <summary>
    /// What a <see cref="MarkupWarning"/> reports. New values are only ever appended. The severity of each code is
    /// fixed and documented on the value.
    /// </summary>
    public enum MarkupWarningCode
    {
        /// <summary>Approximation. The writer had a hard line break where Markdown can't write one (a table cell, or an ATX heading).</summary>
        HardBreakFlattened,
        /// <summary>Approximation. The writer found a list child that is not a list item and wrote it after the list.</summary>
        ListChildMoved,
        /// <summary>ContentLoss. A link reference definition whose label was already defined; the first definition wins, so this one is not used.</summary>
        DuplicateLinkDefinition,
        /// <summary>Approximation. The writer had raw HTML with a line break inside a table cell, where Markdown can't keep the line break.</summary>
        RawHtmlNewlineFlattened,
        /// <summary>ContentLoss. A table row had more cells than the header row; the extra cells are not part of the table (GFM).</summary>
        TableCellsDiscarded,
        /// <summary>ContentLoss. The renderer removed a dangerous URL (<see cref="Markdown.UnsafeUrlPolicy.Remove"/>).</summary>
        UnsafeUrlRemoved,
        /// <summary>ContentLoss. The renderer left out raw HTML (<see cref="Markdown.RawHtmlMode.Strip"/>).</summary>
        RawHtmlStripped,
        /// <summary>Approximation. The renderer used only the first word of a code block's info string.</summary>
        CodeInfoTruncated,
        /// <summary>ContentLoss. The CSS parser dropped a declaration that is not valid.</summary>
        InvalidCssDeclaration,
        /// <summary>ContentLoss. The CSS parser read a malformed <c>url(</c> token; its contents are not kept.</summary>
        CssBadUrl,
        /// <summary>Approximation. Content was nested deeper than <see cref="MarkupLimits.MaxNestingDepth"/>; it is kept, flatter than written.</summary>
        NestingLimitReached,
        /// <summary>Approximation. A table passed <see cref="MarkupLimits.MaxTableColumns"/> or <see cref="MarkupLimits.MaxTableCells"/>; its text is kept as a paragraph.</summary>
        TableLimitReached,
        /// <summary>Approximation. Definitions passed <see cref="MarkupLimits.MaxLinkReferenceDefinitions"/>; the rest are kept as paragraph text.</summary>
        LinkDefinitionLimitReached,
        /// <summary>
        /// ContentLoss. A serializer found content it can't write so that it reads back the same. The HTML serializer:
        /// content it had to change or leave out, or (found by reading its own output back) a tree HTML has no markup for.
        /// The CSS serializer's detailed forms (D-627): what reads back is not what was given (a '&lt;' written as its
        /// escape reads back as a name; a lone backslash at the end of input gains a newline; a bad url() reads back empty).
        /// </summary>
        ContentNotSerializable,
        /// <summary>ContentLoss. A <c>[^label]:</c> line was read as a link reference definition because footnotes are off, so its text is not shown.</summary>
        FootnoteNotSupported,
        /// <summary>ContentLoss. A footnote definition whose label was already defined; the first definition wins, so this one is not used.</summary>
        DuplicateFootnoteDefinition,
        /// <summary>ContentLoss. A footnote definition that no reference uses; GFM does not render it.</summary>
        UnusedFootnoteDefinition,
        /// <summary>ContentLoss. The writer had a task item whose first block is not a paragraph; Markdown can't write its checkbox, so the state is kept as the text <c>[x]</c> or <c>[ ]</c>.</summary>
        TaskStateNotExpressible,
        /// <summary>Approximation. Text with no byte order mark looks like UTF-16 (many zero bytes in a regular pattern) but was decoded as UTF-8.</summary>
        LikelyUtf16,
        /// <summary>Approximation. A CSS escape that is not valid (a backslash at the very end of the input); the backslash is kept as written.</summary>
        InvalidEscape,
        /// <summary>ContentLoss. A U+0000 (NUL) character was replaced by U+FFFD: CommonMark requires it, and HTML can't carry it.</summary>
        NullCharacterReplaced,
        /// <summary>
        /// Approximation. The writer had text that GFM reads back as a link (an email address: GFM recognises it in text after
        /// escapes are processed, so no escape prevents it). The text is written exactly; with autolinks on, a reader shows it
        /// as a link.
        /// </summary>
        TextReadsAsLink,

        /// <summary>
        /// CSS nested past <see cref="MarkupLimits.MaxNestingDepth"/> was dropped (the CSS reader skips it whole, where the
        /// HTML and Markdown readers keep deep content flatter and say <see cref="NestingLimitReached"/>).
        /// </summary>
        CssNestingLimitReached,

        /// <summary>
        /// Formatting the Markdown writer can't express where it stands, with its text kept: emphasis, strong emphasis or
        /// strikethrough whose delimiters can't open or close there (CommonMark's flanking rules, with either delimiter
        /// character; written as before, it reads back as literal delimiters around the same text), a strikethrough at
        /// the edge of another (written without the second level), a code span right after another (written as
        /// escaped text), or two block quotes side by side in a tight container (written as one quote).
        /// </summary>
        FormattingNotExpressible,

        /// <summary>
        /// ContentLoss. The Markdown writer wrote a table body row whose cells are all empty: a line of pipes ends a table
        /// on reading, so that row and every row after it fall out of the table and read back as a paragraph of pipes and
        /// text (the text is kept; the table loses those rows). D-627, Audit B; whatever Arun rules on the parser (M-02).
        /// </summary>
        TableRowsLeaveTable,

        /// <summary>
        /// ContentLoss. A style rule's selector list is not valid (an unknown pseudo-class, a misplaced pseudo-element, an
        /// undeclared namespace prefix, ...); a browser drops such a rule, so its declarations never apply. (G-CSS, 2.2.0)
        /// </summary>
        CssSelectorInvalid,

        /// <summary>
        /// Approximation. A valid selector that a browser engine may match but this library never does: an unknown
        /// vendor pseudo-element (<c>::-webkit-scrollbar</c>), which Chrome keeps (D-580). The rule is kept; it just never
        /// applies here. (G-CSS, 2.2.0)
        /// </summary>
        CssSelectorUnsupported,

        /// <summary>
        /// ContentLoss. <see cref="Text.PlainText.Read(System.ReadOnlySpan{byte}, Text.PlainTextReadOptions?, System.Threading.CancellationToken)"/>
        /// decoded bad byte sequences as U+FFFD (under a byte order mark, the caller's encoding or UTF-16 detection); the
        /// entry's count is the number of sequences, as <see cref="Text.PlainTextDocument.ReplacementCount"/>. (2.3.0, D-943)
        /// </summary>
        InvalidBytesReplaced,

        /// <summary>
        /// ContentLoss. <see cref="Text.PlainText.Read(System.ReadOnlySpan{byte}, Text.PlainTextReadOptions?, System.Threading.CancellationToken)"/>
        /// with <see cref="Text.PlainTextLimitAction.Truncate"/> returned only the first part of the text: see
        /// <see cref="Text.PlainTextDocument.Truncation"/> for which limit ended it and how much was read. (2.3.0, D-943)
        /// </summary>
        TextTruncated,
    }

    /// <summary>
    /// Something a reader or writer could not carry through exactly. Repeats of one code are folded into one warning:
    /// <see cref="Count"/> says how many times it happened and <see cref="Span"/> is the first place.
    /// </summary>
    public sealed class MarkupWarning
    {
        internal MarkupWarning(MarkupWarningCode code, SourceSpan? span, int count)
        {
            Code = code;
            Span = span;
            Count = count;
        }

        /// <summary>What happened.</summary>
        public MarkupWarningCode Code { get; }

        /// <summary>The severity, fixed per code.</summary>
        public MarkupWarningSeverity Severity => MarkupWarningCollector.SeverityOf(Code);

        /// <summary>The first place in the source where it happened, when there is a source; otherwise null.</summary>
        public SourceSpan? Span { get; internal set; }

        /// <summary>How many times it happened (one or more).</summary>
        public int Count { get; }

        /// <summary>A one-line English description, for logs.</summary>
        public string Message => MarkupWarningCollector.MessageOf(Code, Count);

        /// <inheritdoc />
        public override string ToString() => Code + " x" + Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Text produced by a writer or renderer, with the warnings for it.</summary>
    public sealed class MarkupTextResult
    {
        internal MarkupTextResult(string text, IReadOnlyList<MarkupWarning> warnings)
        {
            Text = text;
            Warnings = warnings;
        }

        /// <summary>The output.</summary>
        public string Text { get; }

        /// <summary>What could not be carried through exactly; empty when everything was.</summary>
        public IReadOnlyList<MarkupWarning> Warnings { get; }
    }

    /// <summary>
    /// Collects warnings, one entry per code (the first span, and a count). There are few codes, so the list is small
    /// whatever the input. Not thread-safe; one collector per call.
    /// </summary>
    internal sealed class MarkupWarningCollector
    {
        private static readonly IReadOnlyList<MarkupWarning> s_none = Array.Empty<MarkupWarning>();
        private int[]? _counts;
        private SourceSpan?[]? _spans;
        private List<MarkupWarningCode>? _order;

        /// <summary>Records <paramref name="count"/> occurrences at once (nothing when it is zero or less).</summary>
        public void Report(MarkupWarningCode code, SourceSpan? span, int count)
        {
            if (count <= 0) return;
            Report(code, span);
            int i = (int)code;
            _counts![i] = (int)Math.Min(int.MaxValue, (long)_counts[i] + count - 1);
        }

        /// <summary>Records one occurrence. The span of the first occurrence of each code is kept.</summary>
        public void Report(MarkupWarningCode code, SourceSpan? span = null)
        {
            int n = s_codeCount;
            _counts ??= new int[n];
            _spans ??= new SourceSpan?[n];
            _order ??= new List<MarkupWarningCode>(4);
            int i = (int)code;
            if ((uint)i >= (uint)n) throw new ArgumentOutOfRangeException(nameof(code));
            if (_counts[i] == 0)
            {
                _spans[i] = span;
                _order.Add(code);
            }
            if (_counts[i] < int.MaxValue) _counts[i]++;
        }

        /// <summary>True when nothing was recorded.</summary>
        public bool IsEmpty => _order is null || _order.Count == 0;

        /// <summary>True when <paramref name="code"/> was recorded at least once.</summary>
        public bool Has(MarkupWarningCode code) => _counts is not null && (uint)code < (uint)_counts.Length && _counts[(int)code] > 0;

        /// <summary>Moves every kept span by <paramref name="offset"/> (used when the parsed text started later in the source).</summary>
        public void Shift(int offset)
        {
            if (_spans is null) return;
            for (int i = 0; i < _spans.Length; i++)
                if (_spans[i] is SourceSpan s) _spans[i] = new SourceSpan(s.Start + offset, s.Length);
        }

        /// <summary>The warnings in the order their codes first occurred.</summary>
        public IReadOnlyList<MarkupWarning> ToList()
        {
            if (IsEmpty) return s_none;
            var list = new MarkupWarning[_order!.Count];
            for (int k = 0; k < list.Length; k++)
            {
                int i = (int)_order[k];
                list[k] = new MarkupWarning(_order[k], _spans![i], _counts![i]);
            }
            return new ReadOnlyCollection<MarkupWarning>(list);
        }

        private static readonly int s_codeCount = Enum.GetValues<MarkupWarningCode>().Length;

        internal static MarkupWarningSeverity SeverityOf(MarkupWarningCode code) => code switch
        {
            MarkupWarningCode.HardBreakFlattened => MarkupWarningSeverity.Approximation,
            MarkupWarningCode.ListChildMoved => MarkupWarningSeverity.Approximation,
            MarkupWarningCode.RawHtmlNewlineFlattened => MarkupWarningSeverity.Approximation,
            MarkupWarningCode.NestingLimitReached => MarkupWarningSeverity.Approximation,
            MarkupWarningCode.TableLimitReached => MarkupWarningSeverity.Approximation,
            MarkupWarningCode.LinkDefinitionLimitReached => MarkupWarningSeverity.Approximation,
            MarkupWarningCode.LikelyUtf16 => MarkupWarningSeverity.Approximation,
            MarkupWarningCode.InvalidEscape => MarkupWarningSeverity.Approximation,
            MarkupWarningCode.TextReadsAsLink => MarkupWarningSeverity.Approximation,
            MarkupWarningCode.FormattingNotExpressible => MarkupWarningSeverity.Approximation,
            MarkupWarningCode.CssSelectorUnsupported => MarkupWarningSeverity.Approximation,
            _ => MarkupWarningSeverity.ContentLoss,
        };

        internal static string MessageOf(MarkupWarningCode code, int count)
        {
            string what = code switch
            {
                MarkupWarningCode.HardBreakFlattened => "a hard line break where Markdown can't write one",
                MarkupWarningCode.ListChildMoved => "a list child that is not a list item was written after the list",
                MarkupWarningCode.DuplicateLinkDefinition => "a duplicate link reference definition is not used",
                MarkupWarningCode.RawHtmlNewlineFlattened => "a line break inside raw HTML in a table cell",
                MarkupWarningCode.TableCellsDiscarded => "table cells past the header's column count were discarded",
                MarkupWarningCode.UnsafeUrlRemoved => "a dangerous URL was removed",
                MarkupWarningCode.RawHtmlStripped => "raw HTML was left out",
                MarkupWarningCode.CodeInfoTruncated => "only the first word of a code block's info string was used",
                MarkupWarningCode.InvalidCssDeclaration => "invalid CSS (a declaration, or a rule with no block or where none is allowed) was dropped",
                MarkupWarningCode.CssBadUrl => "a malformed CSS url() lost its contents",
                MarkupWarningCode.NestingLimitReached => "content nested past the depth limit is kept flatter",
                MarkupWarningCode.TableLimitReached => "a table past the size limit is kept as a paragraph",
                MarkupWarningCode.LinkDefinitionLimitReached => "definitions past the limit are kept as text",
                MarkupWarningCode.ContentNotSerializable => "content that can't be serialized so that it reads back the same",
                MarkupWarningCode.FootnoteNotSupported => "a footnote definition was read as a link definition (footnotes are off)",
                MarkupWarningCode.DuplicateFootnoteDefinition => "a duplicate footnote definition is not used",
                MarkupWarningCode.UnusedFootnoteDefinition => "a footnote definition no reference uses is not rendered",
                MarkupWarningCode.TaskStateNotExpressible => "a task item's checkbox can't be written; it is kept as text",
                MarkupWarningCode.LikelyUtf16 => "the text looks like UTF-16 without a byte order mark",
                MarkupWarningCode.InvalidEscape => "a CSS escape that is not valid was kept as written",
                MarkupWarningCode.NullCharacterReplaced => "a NUL character was replaced by U+FFFD",
                MarkupWarningCode.TextReadsAsLink => "text that GFM reads back as a link (an email address) was written as it is",
                MarkupWarningCode.CssNestingLimitReached => "CSS nested past the depth limit was dropped",
                MarkupWarningCode.FormattingNotExpressible => "formatting Markdown can't express where it stands was written with its text but without the formatting",
                MarkupWarningCode.TableRowsLeaveTable => "a table row whose cells are all empty ends the table when read back: that row and every row after it fall out of the table and read as a paragraph (their text is kept)",
                MarkupWarningCode.CssSelectorInvalid => "a style rule's selector is not valid, so the rule does not apply",
                MarkupWarningCode.CssSelectorUnsupported => "a selector only a browser engine matches (an unknown -webkit- pseudo-element) never matches here",
                MarkupWarningCode.InvalidBytesReplaced => "bad byte sequences were decoded as U+FFFD (the replacement character)",
                MarkupWarningCode.TextTruncated => "the text is only the first part of the input: a limit was reached (see Truncation)",
                _ => code.ToString(),
            };
            return count == 1 ? what : what + " (" + count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " times)";
        }
    }
}

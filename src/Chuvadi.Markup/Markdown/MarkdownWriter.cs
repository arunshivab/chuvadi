using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Chuvadi.Markup.Internal;

namespace Chuvadi.Markup.Markdown
{
    /// <summary>Options for <see cref="MarkdownWriter"/>.</summary>
    public sealed class MarkdownWriterOptions
    {
        /// <summary>Bullet list marker ('-', '*' or '+'). Default '-'.</summary>
        public char BulletChar { get; set; } = '-';

        /// <summary>Emphasis delimiter ('*' or '_'). Default '*'.</summary>
        public char EmphasisChar { get; set; } = '*';

        /// <summary>Strong emphasis delimiter ('*' or '_', doubled). Default '*'.</summary>
        public char StrongChar { get; set; } = '*';

        /// <summary>Ordered list delimiter ('.' or ')'). Default '.'.</summary>
        public char OrderedDelimiter { get; set; } = '.';

        /// <summary>Fence character for code blocks ('`' or '~'). Default '`'.</summary>
        public char FenceChar { get; set; } = '`';

        /// <summary>Write indented code blocks (no info string) as indented rather than fenced. Default false.</summary>
        public bool PreserveIndentedCode { get; set; }

        /// <summary>Thematic break text. Default <c>---</c>.</summary>
        public string ThematicBreak { get; set; } = "---";

        /// <summary>Write hard breaks as a backslash (true) or two trailing spaces (false). Default true.</summary>
        public bool BackslashHardBreaks { get; set; } = true;

        /// <summary>Use setext (underlined) headings for levels 1 and 2. Default false (ATX <c>#</c>).</summary>
        public bool SetextHeadings { get; set; }

        /// <summary>Keep the original node styles where the AST records them (bullet, emphasis char, fences, setext, hard break kind). Default true.</summary>
        public bool PreserveSourceStyle { get; set; } = true;

        /// <summary>Pad table cells so columns line up. Default true.</summary>
        public bool AlignTableColumns { get; set; } = true;

        /// <summary>Write link reference definitions (from <see cref="MarkdownDocument.LinkDefinitions"/>) for reference-style links and keep the reference style. Default false: all links become inline links.</summary>
        public bool PreserveReferenceLinks { get; set; }

        /// <summary>Output limits. Default <see cref="MarkupLimits.Strict"/> (D-431); set <c>new MarkupLimits()</c> for the larger trusted-input limits.</summary>
        public MarkupLimits Limits { get; set; } = MarkupLimits.Strict();
    }

    /// <summary>
    /// Writes a Markdown AST back to CommonMark/GFM text. Text is escaped so that re-parsing the output
    /// yields the same structure (verified against the CommonMark and GFM spec corpora).
    /// </summary>
    public static class MarkdownWriter
    {
        /// <summary>Writes a document (or any block or inline subtree) to Markdown text.</summary>
        /// <exception cref="MarkupLimitExceededException">The text would be longer than <see cref="MarkupLimits.MaxOutputChars"/>.</exception>
        public static string Write(MarkdownNode node, MarkdownWriterOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(node);
            options ??= new MarkdownWriterOptions();
            string text = new Impl(options, cancellationToken).Run(node);
            if (text.Length > options.Limits.MaxOutputChars)
                throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxOutputChars), options.Limits.MaxOutputChars, options.Limits.MaxOutputChars + 1);
            return text;
        }

        /// <summary>
        /// Writes a document (or any subtree) to Markdown text, and says what Markdown could not express exactly:
        /// <see cref="MarkupWarningCode.HardBreakFlattened"/>, <see cref="MarkupWarningCode.ListChildMoved"/>,
        /// <see cref="MarkupWarningCode.RawHtmlNewlineFlattened"/>, <see cref="MarkupWarningCode.TaskStateNotExpressible"/> and
        /// <see cref="MarkupWarningCode.TextReadsAsLink"/>. The text is exactly what
        /// <see cref="Write(MarkdownNode, MarkdownWriterOptions?, CancellationToken)"/> returns.
        /// </summary>
        /// <exception cref="MarkupLimitExceededException">The text would be longer than <see cref="MarkupLimits.MaxOutputChars"/>.</exception>
        public static MarkupTextResult WriteDetailed(MarkdownNode node, MarkdownWriterOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(node);
            options ??= new MarkdownWriterOptions();
            var impl = new Impl(options, cancellationToken);
            string text = impl.Run(node);
            if (text.Length > options.Limits.MaxOutputChars)
                throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxOutputChars), options.Limits.MaxOutputChars, options.Limits.MaxOutputChars + 1);
            return new MarkupTextResult(text, impl.Warnings.ToList());
        }

        /// <summary>
        /// Writes Markdown text to a writer, and returns the warnings described on
        /// <see cref="WriteDetailed(MarkdownNode, MarkdownWriterOptions?, CancellationToken)"/>. The writer receives exactly
        /// what <see cref="Write(MarkdownNode, TextWriter, MarkdownWriterOptions?, CancellationToken)"/> writes.
        /// </summary>
        /// <exception cref="MarkupLimitExceededException">
        /// The text would be longer than <see cref="MarkupLimits.MaxOutputChars"/>; exactly that many characters
        /// have then been written.
        /// </exception>
        public static IReadOnlyList<MarkupWarning> WriteDetailed(MarkdownNode node, TextWriter writer, MarkdownWriterOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentNullException.ThrowIfNull(node);
            options ??= new MarkdownWriterOptions();
            var impl = new Impl(options, cancellationToken);
            string text = impl.Run(node);
            long max = options.Limits.MaxOutputChars;
            if (text.Length > max)
            {
                writer.Write(text.AsSpan(0, (int)max));
                throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxOutputChars), max, max + 1);
            }
            writer.Write(text);
            return impl.Warnings.ToList();
        }

        /// <summary>Writes Markdown text to a writer.</summary>
        /// <exception cref="MarkupLimitExceededException">
        /// The text would be longer than <see cref="MarkupLimits.MaxOutputChars"/>; exactly that many characters
        /// have then been written.
        /// </exception>
        public static void Write(MarkdownNode node, TextWriter writer, MarkdownWriterOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentNullException.ThrowIfNull(node);
            options ??= new MarkdownWriterOptions();
            string text = new Impl(options, cancellationToken).Run(node);
            long max = options.Limits.MaxOutputChars;
            if (text.Length > max)
            {
                writer.Write(text.AsSpan(0, (int)max));
                throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxOutputChars), max, max + 1);
            }
            writer.Write(text);
        }

        private sealed class Impl
        {
            private readonly MarkdownWriterOptions _o;
            private CancellationPoll _poll;
            private MarkdownDocument? _doc;
            private readonly List<LinkReferenceDefinition> _usedDefs = new();
            private readonly HashSet<string> _usedLabels = new(StringComparer.Ordinal);
            private int _depth;
            private char _lastBullet, _lastDelim;
            private bool _forceFence;
            private bool _inTableCell;
            // D-509 (G2, G9): a table cell or an ATX heading must stay on one line
            private bool _singleLine;
            public readonly MarkupWarningCollector Warnings = new();

            public Impl(MarkdownWriterOptions o, CancellationToken ct)
            {
                _o = o;
                _poll = new CancellationPoll(ct);
            }

            public string Run(MarkdownNode node)
            {
                for (var p = node; p is not null; p = p.Parent)
                    if (p is MarkdownDocument d) _doc = d;
                if (!node.IsBlock)
                    return Inlines(new[] { node }, false);
                var lines = new List<string>();
                if (node is MarkdownDocument or BlockQuote or ListItem or ListBlock or Table)
                {
                    if (node is MarkdownDocument) BlockSequence(node.Children, lines, false);
                    else Block(node, lines);
                }
                else Block(node, lines);
                if (_o.PreserveReferenceLinks && node is MarkdownDocument wholeDoc)
                {
                    // D-509 (G8): definitions no link uses are content too; keep them, after the used ones, in source order
                    var unused = new List<LinkReferenceDefinition>();
                    foreach (var d in wholeDoc.LinkDefinitions)
                        if (!_usedLabels.Contains(d.Key)) unused.Add(d.Value);
                    unused.Sort((x, y) => x.Span.Start.CompareTo(y.Span.Start));
                    _usedDefs.AddRange(unused);
                }
                if (_o.PreserveReferenceLinks && _usedDefs.Count > 0)
                {
                    var defLines = new List<string>();
                    foreach (var def in _usedDefs)
                    {
                        string line = "[" + EscapeLabel(def.Label) + "]: " + Destination(def.Destination);
                        if (def.Title is not null) line += " " + Title(def.Title);
                        defLines.Add(line);
                    }
                    // D-509 (R1, G8): raw HTML at the end of a document can run to the end of the text, and would swallow
                    // definitions written after it; then they go first, where a definition is always read as one
                    bool endsInHtml = node is MarkdownDocument { Children.Count: > 0 } endDoc && endDoc.Children[endDoc.Children.Count - 1] is HtmlBlock;
                    if (endsInHtml)
                    {
                        defLines.Add(string.Empty);
                        lines.InsertRange(0, defLines);
                    }
                    else
                    {
                        if (lines.Count > 0) lines.Add(string.Empty);
                        lines.AddRange(defLines);
                    }
                }
                var sb = new StringBuilder();
                // D-509 (G14): front matter is written back exactly as it was read, between --- lines
                if (node is MarkdownDocument { FrontMatter: string fm })
                    sb.Append("---\n").Append(fm).Append("---\n");
                foreach (var l in lines) sb.Append(l).Append('\n');
                return sb.ToString();
            }

            // ---------------- blocks ----------------

            private void BlockSequence(IReadOnlyList<MarkdownNode> blocks, List<string> lines, bool tight)
            {
                bool fenceFirst = _fenceFirst;
                _fenceFirst = false;
                MarkdownNode? prev = null;
                foreach (var b in blocks)
                {
                    _poll.Tick();
                    if (prev is not null)
                    {
                        bool needBlank = !tight || prev is HtmlBlock || (prev is ListBlock && b is ListBlock) || (prev is CodeBlock { IsFenced: false } && b is CodeBlock { IsFenced: false });
                        if (needBlank) lines.Add(string.Empty);
                        else if (prev is BlockQuote && b is BlockQuote)
                        {
                            // D-544 guard: in a tight container two quotes side by side can't be kept apart (no blank line
                            // may come between, and consecutive '>' lines are one quote): they are written as one quote,
                            // with an empty quote line between their contents so every block of both reads back as
                            // itself, and the join is reported (seed 792517 lost the second quote's code)
                            lines.Add(">");
                            Warnings.Report(MarkupWarningCode.FormattingNotExpressible, b.Span.Length > 0 ? b.Span : null);
                        }
                        else if (prev is ListBlock && b is not ListBlock && b is not Paragraph) { }
                    }
                    // D-516 guard: in a tight container no blank line may separate blocks, and an indented code block
                    // right after a paragraph would read as more of the paragraph; a fenced one reads back the same
                    // (after a block quote too: its last paragraph would take the indented lines as lazy continuation)
                    _forceFence = prev is ListBlock || (prev is null && fenceFirst) || (tight && prev is Paragraph or BlockQuote && b is CodeBlock);
                    _listAfterParagraph = tight && prev is Paragraph && b is ListBlock;
                    if (b is ListBlock list && prev is ListBlock prevList && prevList.ListKind == list.ListKind)
                        Block(b, lines, alternate: true);
                    else
                        Block(b, lines);
                    _forceFence = false;
                    prev = b;
                }
            }

            private void Block(MarkdownNode b, List<string> lines, bool alternate = false)
            {
                if (++_depth > 10_000) throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxNestingDepth), 10_000, _depth);
                try
                {
                    switch (b)
                    {
                        case FootnoteDefinition fd:
                            WriteFootnoteDefinition(fd, lines);
                            break;
                        case Paragraph p:
                        {
                            string text = Inlines(p.Children, true);
                            // D-509 guard: raw HTML that starts an HTML block at the paragraph's first line reads back as
                            // an HTML block, not a paragraph; Markdown has no way to stop that, so it is reported
                            if (_startsHtmlBlock) Warnings.Report(MarkupWarningCode.ContentNotSerializable, p.Span.Length > 0 ? p.Span : null);
                            foreach (var l in SplitLines(text)) lines.Add(l);
                            break;
                        }
                        case Heading h:
                            WriteHeading(h, lines);
                            break;
                        case ThematicBreak tb:
                            lines.Add(_o.PreserveSourceStyle && tb.Marker != '-' ? new string(tb.Marker, 3) : _o.ThematicBreak);
                            break;
                        case CodeBlock code:
                            WriteCode(code, lines);
                            break;
                        case HtmlBlock html:
                            foreach (var l in SplitLines(html.Html.TrimEnd('\n'))) lines.Add(l);
                            break;
                        case BlockQuote bq:
                        {
                            var inner = new List<string>();
                            BlockSequence(bq.Children, inner, false);
                            if (inner.Count == 0) lines.Add(">");
                            foreach (var l in inner) lines.Add(l.Length == 0 ? ">" : "> " + l);
                            break;
                        }
                        case ListBlock list:
                            WriteList(list, lines, alternate);
                            break;
                        case ListItem item:
                            WriteItem(item, "- ", lines, true);
                            break;
                        case Table table:
                            WriteTable(table, lines);
                            break;
                        case MarkdownDocument doc:
                            BlockSequence(doc.Children, lines, false);
                            break;
                        default:
                            foreach (var l in SplitLines(Inlines(b.Children, true))) lines.Add(l);
                            break;
                    }
                }
                finally
                {
                    _depth--;
                }
            }

            /// <summary>A GFM footnote definition: <c>[^label]: </c>, then its blocks, continuation lines indented four spaces.</summary>
            private void WriteFootnoteDefinition(FootnoteDefinition fd, List<string> lines)
            {
                var inner = new List<string>();
                BlockSequence(fd.Children, inner, false);
                string head = "[^" + fd.Label + "]:";
                if (inner.Count == 0) { lines.Add(head); return; }
                // a first line that is itself indented code needs the definition to start empty
                if (inner[0].StartsWith("    ", StringComparison.Ordinal)) lines.Add(head);
                else { lines.Add(head + " " + inner[0]); inner.RemoveAt(0); }
                foreach (var l in inner) lines.Add(l.Length == 0 ? string.Empty : "    " + l);
            }

            private void WriteHeading(Heading h, List<string> lines)
            {
                string text = Inlines(h.Children, true);
                bool multiLine = text.IndexOf('\n') >= 0;
                bool setext = h.Level <= 2 && (multiLine || (_o.PreserveSourceStyle ? h.IsSetext : _o.SetextHeadings));
                // D-509 guard: a setext heading whose first line starts an HTML block reads back as that block; the
                // ATX form keeps it a heading (a heading on several lines has no ATX form, so that is reported)
                if (setext && _startsHtmlBlock)
                {
                    if (multiLine) Warnings.Report(MarkupWarningCode.ContentNotSerializable, h.Span.Length > 0 ? h.Span : null);
                    else setext = false;
                }
                if (!setext && multiLine)
                {
                    // D-513 (G2): an ATX heading is one line. Write it again with hard breaks as <br> (reported) and
                    // soft breaks as spaces, so no character is lost.
                    bool was = _singleLine;
                    _singleLine = true;
                    try { text = Inlines(h.Children, true); }
                    finally { _singleLine = was; }
                }
                if (setext && text.Trim().Length > 0)
                {
                    var tl = SplitLines(text);
                    lines.AddRange(tl);
                    int w = 3;
                    foreach (var l in tl) w = Math.Max(w, Math.Min(l.Length, 80));
                    lines.Add(new string(h.Level == 1 ? '=' : '-', w));
                    return;
                }
                text = text.Replace('\n', ' ');
                string prefix = new string('#', h.Level);
                if (text.Length == 0) { lines.Add(prefix); return; }
                // D-519 guard: trailing spaces and tabs would be stripped (and let a '#' before them close the heading), so
                // they are written as references, which read back as themselves
                int keep = text.Length;
                while (keep > 0 && (text[keep - 1] == ' ' || text[keep - 1] == '\t')) keep--;
                if (keep < text.Length)
                {
                    var tail = new StringBuilder();
                    for (int k = keep; k < text.Length; k++) tail.Append(text[k] == ' ' ? "&#32;" : "&#9;");
                    text = text.Substring(0, keep) + tail;
                }
                // a trailing run of #'s would be taken as a closing sequence
                else if (text.EndsWith('#')) text = text.Substring(0, text.Length - 1) + "\\#";
                lines.Add(prefix + " " + text);
            }

            private void WriteCode(CodeBlock code, List<string> lines)
            {
                string body = code.Code;
                if (body.Length > 0 && !body.EndsWith('\n')) body += "\n";
                bool indented = !_forceFence && !code.IsFenced && (_o.PreserveIndentedCode || (_o.PreserveSourceStyle && !code.IsFenced)) && code.Info.Length == 0
                    && body.Length > 0 && body.Trim('\n', ' ').Length > 0 && !StartsWithBlankLine(body);
                if (indented)
                {
                    foreach (var l in SplitLines(body.Substring(0, body.Length - 1))) lines.Add(l.Length == 0 ? string.Empty : "    " + l);
                    return;
                }
                char fc = _o.PreserveSourceStyle && code.IsFenced ? code.FenceChar : _o.FenceChar;
                if (fc == '`' && code.Info.IndexOf('`') >= 0) fc = '~';
                int longest = LongestLineStartRun(body, fc);
                int len = Math.Max(Math.Max(3, longest + 1), _o.PreserveSourceStyle && code.IsFenced && code.FenceChar == fc ? code.FenceLength : 3);
                string fence = new string(fc, len);
                string info = EscapeInfo(code.Info);
                // D-580 (Auditor-2 M-01): an info string that starts with the fence character would join the opening fence
                // (and make it longer than the closing one); one space between them is stripped on reading (CommonMark 4.5)
                if (info.Length > 0 && info[0] == fc) info = " " + info;
                lines.Add(fence + info);
                if (body.Length > 0)
                    foreach (var l in SplitLines(body.Substring(0, body.Length - 1))) lines.Add(l);
                lines.Add(fence);
            }

            private static bool StartsWithBlankLine(string body)
            {
                int nl = body.IndexOf('\n');
                return nl >= 0 && body.Substring(0, nl).Trim(' ', '\t').Length == 0;
            }

            private static string EscapeInfo(string info)
            {
                if (info.Length == 0) return info;
                var sb = new StringBuilder();
                foreach (char c in info)
                {
                    if (c == '\\' || c == '&' || c == '`') sb.Append('\\');
                    sb.Append(c);
                }
                return sb.ToString();
            }

            private static int LongestLineStartRun(string body, char fc)
            {
                int longest = 0;
                foreach (var raw in body.Split('\n'))
                {
                    string l = raw.TrimStart(' ');
                    int n = 0;
                    while (n < l.Length && l[n] == fc) n++;
                    longest = Math.Max(longest, n);
                }
                return longest;
            }

            private void WriteList(ListBlock list, List<string> lines, bool alternate)
            {
                int number = list.Start;
                char bullet = _o.PreserveSourceStyle ? list.BulletChar : _o.BulletChar;
                char delim = _o.PreserveSourceStyle ? list.Delimiter : _o.OrderedDelimiter;
                if (alternate)
                {
                    if (list.ListKind == ListKind.Bullet && bullet == _lastBullet) bullet = bullet == '-' ? '*' : '-';
                    else if (list.ListKind == ListKind.Ordered && delim == _lastDelim) delim = delim == '.' ? ')' : '.';
                }
                if (list.ListKind == ListKind.Bullet) _lastBullet = bullet; else _lastDelim = delim;
                bool first = true;
                bool afterParagraph = _listAfterParagraph;
                _listAfterParagraph = false;
                List<MarkdownNode>? moved = null;
                foreach (var child in list.Children)
                {
                    if (child is not ListItem item)
                    {
                        // D-509 (G7): a list can only hold items; write any other child after the list, and say so
                        (moved ??= new List<MarkdownNode>()).Add(child);
                        Warnings.Report(MarkupWarningCode.ListChildMoved, child.Span);
                        continue;
                    }
                    if (!first && !list.IsTight) lines.Add(string.Empty);
                    string marker = list.ListKind == ListKind.Bullet
                        ? bullet + " "
                        : number.ToString(CultureInfo.InvariantCulture) + delim + " ";
                    WriteItem(item, marker, lines, list.IsTight, afterParagraph && first);
                    number++;
                    first = false;
                }
                if (moved is not null)
                {
                    lines.Add(string.Empty);
                    BlockSequence(moved, lines, false);
                }
            }

            /// <summary>D-516 guard: the next <see cref="BlockSequence"/> writes its first code block fenced.</summary>
            private bool _fenceFirst;

            /// <summary>D-516 guard: the list about to be written follows a paragraph line with no blank line between.</summary>
            private bool _listAfterParagraph;

            private void WriteItem(ListItem item, string marker, List<string> lines, bool tight, bool afterParagraph = false)
            {
                var inner = new List<string>();
                BlockSequence(item.Children, inner, tight);
                if (afterParagraph && inner.Count > 0 && inner[0].StartsWith("    ", StringComparison.Ordinal) && item.Children.Count > 0 && item.Children[0] is CodeBlock)
                {
                    // D-516 guard: an item that starts with indented code must start with an empty line, and such an item
                    // can't interrupt a paragraph (its bare marker would even read as a setext underline); written with the
                    // code fenced, it starts on the marker line and reads back the same
                    _fenceFirst = true;
                    inner = new List<string>();
                    BlockSequence(item.Children, inner, tight);
                }
                if (item.TaskState != TaskState.None)
                {
                    string box = item.TaskState == TaskState.Checked ? "[x] " : "[ ] ";
                    if (inner.Count == 0 || item.Children.Count == 0 || item.Children[0] is not Paragraph)
                    {
                        // D-509 (MK-11): GFM has no checkbox for an item that does not start with a paragraph; the state
                        // is kept as the text [x] or [ ], and reported
                        inner.Insert(0, box.TrimEnd());
                        Warnings.Report(MarkupWarningCode.TaskStateNotExpressible, item.Span);
                    }
                    else inner[0] = box + inner[0];
                }
                string pad = new string(' ', marker.Length);
                if (inner.Count == 0)
                {
                    lines.Add(marker.TrimEnd());
                    return;
                }
                // a first line that is itself indented code needs the item to start empty
                if (inner[0].StartsWith("    ", StringComparison.Ordinal))
                {
                    lines.Add(marker.TrimEnd());
                    foreach (var l in inner) lines.Add(l.Length == 0 ? string.Empty : pad + l);
                    return;
                }
                if (item.Children.Count > 0 && item.Children[0] is ThematicBreak && inner[0].Length > 0 && inner[0].Trim().Trim(marker[0]).Length == 0)
                    inner[0] = marker[0] == '_' ? "***" : "___"; // "- ---" would read as one thematic break
                for (int i = 0; i < inner.Count; i++)
                {
                    string l = inner[i];
                    if (i == 0) lines.Add(marker + l);
                    else lines.Add(l.Length == 0 ? string.Empty : pad + l);
                }
            }

            private void WriteTable(Table table, List<string> lines)
            {
                var rows = new List<List<string>>();
                int cols = table.Alignments.Count;
                foreach (var r in table.Children)
                {
                    var cells = new List<string>();
                    foreach (var c in r.Children)
                    {
                        _inTableCell = true;
                        bool was = _singleLine;
                        _singleLine = true;
                        string t;
                        try { t = Inlines(c.Children, false).Replace("\n", " "); }
                        finally { _inTableCell = false; _singleLine = was; }
                        cells.Add(t.Length == 0 ? string.Empty : t);
                    }
                    cols = Math.Max(cols, cells.Count);
                    rows.Add(cells);
                }
                if (cols == 0) cols = 1;
                var widths = new int[cols];
                for (int i = 0; i < cols; i++) widths[i] = 3;
                if (_o.AlignTableColumns)
                    foreach (var r in rows)
                        for (int i = 0; i < r.Count; i++) widths[i] = Math.Max(widths[i], r[i].Length);
                string Row(List<string> cells)
                {
                    var sb = new StringBuilder("|");
                    for (int i = 0; i < cols; i++)
                    {
                        string c = i < cells.Count ? cells[i] : string.Empty;
                        sb.Append(' ').Append(_o.AlignTableColumns ? c.PadRight(widths[i]) : c).Append(" |");
                    }
                    return sb.ToString();
                }
                if (rows.Count == 0) rows.Add(new List<string>());
                lines.Add(Row(rows[0]));
                var d = new StringBuilder("|");
                for (int i = 0; i < cols; i++)
                {
                    var a = i < table.Alignments.Count ? table.Alignments[i] : TableAlignment.None;
                    int w = _o.AlignTableColumns ? widths[i] : 3;
                    string dash = new string('-', Math.Max(1, w - (a == TableAlignment.Center ? 2 : a == TableAlignment.None ? 0 : 1)));
                    d.Append(' ').Append(a switch
                    {
                        TableAlignment.Left => ":" + dash,
                        TableAlignment.Right => dash + ":",
                        TableAlignment.Center => ":" + dash + ":",
                        _ => dash,
                    }).Append(" |");
                }
                lines.Add(d.ToString());
                for (int i = 1; i < rows.Count; i++)
                {
                    string line = Row(rows[i]);
                    // D-609/D-627 (Audit B, M-02): a body row of only pipes and spaces doesn't read back as a row (the table
                    // ends, and this row and the ones after it read as a paragraph), so it is reported with its own code;
                    // the text is kept
                    if (line.Trim(' ', '\t', '|').Length == 0)
                    {
                        var rowNode = table.Children[i];
                        Warnings.Report(MarkupWarningCode.TableRowsLeaveTable, rowNode.Span.Length > 0 ? rowNode.Span : null);
                    }
                    lines.Add(line);
                }
            }

            private static List<string> SplitLines(string s)
            {
                var list = new List<string>(s.Split('\n'));
                return list;
            }

            // ---------------- inlines ----------------

            private string Inlines(IReadOnlyList<MarkdownNode> nodes, bool block)
            {
                var sb = new StringBuilder();
                bool atLineStart = true;
                _startsHtmlBlock = false;
                InlineList(nodes, sb, ref atLineStart);
                return sb.ToString();
            }

            /// <summary>Set by <see cref="Inlines"/> when the first line it wrote starts with raw HTML that begins an HTML block.</summary>
            private bool _startsHtmlBlock;

            /// <summary>
            /// D-509 guard: raw HTML at the start of a line. On a later line of a paragraph, HTML that would start a block
            /// of types 1 to 6 (which may interrupt a paragraph) is indented by four spaces: such a line can only continue
            /// the paragraph, and the parser drops the indent, so the same inlines read back. On the first line, any of
            /// types 1 to 7 starts a block whatever is done, so the caller is told (<see cref="_startsHtmlBlock"/>).
            /// </summary>
            private void HtmlAtLineStart(string html, MarkdownNode? next, StringBuilder sb)
            {
                // only HTML really at the start of a line (whitespace written as references before it is not)
                if (sb.Length > 0 && sb[sb.Length - 1] != '\n') return;
                bool firstLine = sb.Length == 0;
                // type 7 needs nothing but whitespace after the tag on its line
                bool restOfLineEmpty = next is null or SoftBreak or HardBreak || (next is TextInline nt && nt.Text.Length > 0 && nt.Text[0] == '\n');
                string probe = restOfLineEmpty ? html : html + "x";
                int nl = probe.IndexOf('\n');
                int end = nl < 0 ? probe.Length : nl;
                int type = Parsing.HtmlSyntax.BlockStart(probe, 0, end, mayBeType7: firstLine);
                if (type == 0) return;
                if (firstLine) _startsHtmlBlock = true;
                else sb.Append("    ");
            }

            private void InlineList(IReadOnlyList<MarkdownNode> nodes, StringBuilder sb, ref bool atLineStart)
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    _poll.Tick();
                    var n = nodes[i];
                    var next = i + 1 < nodes.Count ? nodes[i + 1] : null;
                    Inline(n, next, sb, ref atLineStart);
                }
            }

            private void Inline(MarkdownNode n, MarkdownNode? next, StringBuilder sb, ref bool atLineStart)
            {
                if (++_depth > 10_000) throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxNestingDepth), 10_000, _depth);
                try
                {
                    switch (n)
                    {
                        case TextInline t:
                            EscapeText(t.Text, sb, ref atLineStart, next ?? FollowingAcrossFallback(t), t.Span);
                            break;
                        case SoftBreak when _singleLine:
                            sb.Append(' ');
                            atLineStart = false;
                            break;
                        case SoftBreak:
                            TrimTrailingSpaces(sb);
                            if (sb.Length == 0 || sb[sb.Length - 1] == '\n')
                            {
                                // D-516 guard: a line break at the start of a line would leave an empty line, which ends
                                // the block; the same newline is written as a reference
                                sb.Append("&#10;");
                                atLineStart = false;
                                break;
                            }
                            sb.Append('\n');
                            atLineStart = true;
                            break;
                        case HardBreak hbl when _singleLine:
                            // D-513 (G2): the line break is kept as an HTML line break, which GFM renderers show
                            TrimTrailingSpaces(sb);
                            sb.Append("<br>");
                            Warnings.Report(MarkupWarningCode.HardBreakFlattened, hbl.Span);
                            atLineStart = false;
                            break;
                        case FootnoteReference fr:
                            sb.Append("[^").Append(fr.Label).Append(']');
                            atLineStart = false;
                            break;
                        case HardBreak hb:
                            TrimTrailingSpaces(sb);
                            bool backslash = _o.PreserveSourceStyle ? hb.IsBackslash || _o.BackslashHardBreaks : _o.BackslashHardBreaks;
                            // D-516 guard: at the start of a line two spaces would make an empty line, which ends the block
                            if (sb.Length == 0 || sb[sb.Length - 1] == '\n') backslash = true;
                            sb.Append(backslash ? "\\\n" : "  \n");
                            atLineStart = true;
                            break;
                        case CodeSpan cs:
                            // (right after a code span written here its closing run is a run, even after a backslash,
                            // which is literal inside code: D-544, seed 1671706)
                            if (EndsWithBacktickRun(sb) || (ReferenceEquals(_codeSpanEndSb, sb) && _codeSpanEndLength == sb.Length))
                            {
                                // D-516 guard: the opening backticks would join the run just written (another code span's
                                // closing run) into one; the code is kept as escaped text without the code formatting,
                                // and reported
                                Warnings.Report(MarkupWarningCode.FormattingNotExpressible, cs.Span.Length > 0 ? cs.Span : null);
                                EscapeText(cs.Code, sb, ref atLineStart, next, cs.Span);
                                atLineStart = false;
                                break;
                            }
                            sb.Append(_inTableCell ? CodeSpanText(cs.Code).Replace("|", "\\|") : CodeSpanText(cs.Code));
                            _codeSpanEndSb = sb;
                            _codeSpanEndLength = sb.Length;
                            atLineStart = false;
                            break;
                        case HtmlInline hi:
                            {
                                string html = _singleLine ? OneLineHtml(hi) : hi.Html;
                                if (atLineStart && !_inTableCell && !_singleLine) HtmlAtLineStart(html, next, sb);
                                sb.Append(_inTableCell ? html.Replace("|", "\\|") : html);
                                atLineStart = html.EndsWith('\n');
                            }
                            break;
                        case Emphasis em:
                        {
                            char pref = _o.PreserveSourceStyle ? em.Delimiter : _o.EmphasisChar;
                            char ch = EmphasisChar(em, pref);
                            Delimited(em.Children, new string(ch, 1), sb, ref atLineStart, next, mayswitch: ch == pref, em.Span);
                            break;
                        }
                        case Strong st:
                        {
                            char pref = _o.PreserveSourceStyle ? st.Delimiter : _o.StrongChar;
                            char ch = EmphasisChar(st, pref);
                            Delimited(st.Children, new string(ch, 2), sb, ref atLineStart, next, mayswitch: ch == pref, st.Span);
                            break;
                        }
                        case Strikethrough s:
                            // D-516 guard: a strikethrough at the very edge of another one can't be written (its tildes join
                            // the outer run: "~~~~" is no delimiter, and at a line start opens a code fence). Its text is
                            // written inside the outer strikethrough without a second level, and reported.
                            if (s.Parent is Strikethrough outer && outer.Children.Count > 0
                                && (ReferenceEquals(outer.Children[0], s) || ReferenceEquals(outer.Children[outer.Children.Count - 1], s)))
                            {
                                Warnings.Report(MarkupWarningCode.FormattingNotExpressible, s.Span.Length > 0 ? s.Span : null);
                                InlineList(s.Children, sb, ref atLineStart);
                                break;
                            }
                            // D-519 guard: right after a sibling strikethrough the two "~~" runs would join into "~~~~", and
                            // GFM has no other delimiter; the two are merged into one (the same text, struck through) and reported
                            if (PreviousSibling(s) is Strikethrough ps && !WrittenWithoutDelimiters(ps) && sb.Length >= 2
                                && sb[sb.Length - 1] == '~' && sb[sb.Length - 2] == '~' && !EscapedAt(sb, sb.Length - 2))
                            {
                                Warnings.Report(MarkupWarningCode.FormattingNotExpressible, s.Span.Length > 0 ? s.Span : null);
                                sb.Length -= 2;
                                atLineStart = false;
                                InlineList(s.Children, sb, ref atLineStart);
                                sb.Append("~~");
                                atLineStart = false;
                                break;
                            }
                            Delimited(s.Children, "~~", sb, ref atLineStart, next, mayswitch: false, s.Span);
                            break;
                        case Link link:
                            WriteLink(link, sb, ref atLineStart);
                            break;
                        case Image img:
                        {
                            bool imgBareSafe = BareSafeHere(sb, atLineStart);
                            sb.Append("![");
                            bool a2 = false;
                            var alt = new StringBuilder();
                            InlineList(img.Children, alt, ref a2);
                            sb.Append(alt);
                            sb.Append(']');
                            WriteTarget(img, sb, imgBareSafe && !LastRunStartsUrl(alt));
                            atLineStart = false;
                            break;
                        }
                        default:
                            InlineList(n.Children, sb, ref atLineStart);
                            break;
                    }
                }
                finally
                {
                    _depth--;
                }
            }

            private readonly Stack<char> _emphasisChars = new();

            /// <summary>
            /// An emphasis at the very start or end of an enclosing emphasis that uses the same character
            /// would merge with it (*(*a*)* reads as **a**); such a node switches to the other character,
            /// which is always flanking-safe there because the enclosing delimiters are punctuation.
            /// </summary>
            private char EmphasisChar(MarkdownNode node, char wanted)
            {
                // only a single-delimiter emphasis merges: *(**a**)* and **(**a**)** re-read correctly
                if (node is not Emphasis || _emphasisChars.Count == 0 || node.Parent is null) return wanted;
                char enclosing = _emphasisChars.Peek();
                if (enclosing != wanted) return wanted;
                var siblings = node.Parent.Children;
                bool atEdge = siblings.Count > 0 && (ReferenceEquals(siblings[0], node) || ReferenceEquals(siblings[siblings.Count - 1], node));
                if (!atEdge) return wanted;
                return wanted == '*' ? '_' : '*';
            }

            private void Delimited(IReadOnlyList<MarkdownNode> children, string delim, StringBuilder sb, ref bool atLineStart,
                MarkdownNode? next, bool mayswitch, SourceSpan span)
            {
                if (delim[0] == '*' || delim[0] == '_') _emphasisChars.Push(delim[0]);
                try
                {
                    DelimitedCore(children, delim, sb, ref atLineStart, next, mayswitch, span);
                }
                finally
                {
                    if (delim[0] == '*' || delim[0] == '_') _emphasisChars.Pop();
                }
            }

            private void DelimitedCore(IReadOnlyList<MarkdownNode> children, string delim, StringBuilder sb, ref bool atLineStart,
                MarkdownNode? next, bool mayswitch, SourceSpan span)
            {
                var inner = new StringBuilder();
                bool a = false;
                InlineList(children, inner, ref a);
                string s = inner.ToString();
                if (s.Length == 0) return;
                // whitespace at the edges (any Unicode whitespace) would stop the delimiters from flanking: it is written
                // inside them as character references, which read back as the same characters in the same place
                // (D-509 MK-06, "write it as &#160; there"; the D-509 guard found that moving it outside the delimiters
                // changed which text is emphasised)
                int lead = 0;
                while (lead < s.Length && IsUnicodeWhitespace(s[lead])) lead++;
                if (lead == s.Length)
                {
                    // whitespace only: no delimiters can hold it; written as references, without the emphasis, and reported
                    for (int k = 0; k < s.Length; k++) sb.Append("&#").Append(((int)s[k]).ToString(CultureInfo.InvariantCulture)).Append(';');
                    Warnings.Report(MarkupWarningCode.FormattingNotExpressible, span.Length > 0 ? span : null);
                    atLineStart = false;
                    return;
                }
                int trail = 0;
                while (trail < s.Length - lead && IsUnicodeWhitespace(s[s.Length - 1 - trail])) trail++;
                var coreSb = new StringBuilder(s.Length + 8 * (lead + trail));
                for (int k = 0; k < lead; k++) coreSb.Append("&#").Append(((int)s[k]).ToString(CultureInfo.InvariantCulture)).Append(';');
                coreSb.Append(s, lead, s.Length - lead - trail);
                for (int k = s.Length - trail; k < s.Length; k++) coreSb.Append("&#").Append(((int)s[k]).ToString(CultureInfo.InvariantCulture)).Append(';');
                string core = coreSb.ToString();
                delim = FlankingDelimiter(delim, sb, atLineStart, core, AfterChar(next), mayswitch, span);
                sb.Append(delim).Append(core).Append(delim);
                atLineStart = false;
            }

            /// <summary>
            /// D-509 guard: a delimiter run opens only when left-flanking and closes only when right-flanking (CommonMark
            /// 6.2; '_' also not inside a word). The run is checked against the characters really around it; when the
            /// wanted character can't open and close there, the other one is used if it can (and can't merge with a child's
            /// run at the edge); when neither can, the run is written as before and reported as
            /// <see cref="MarkupWarningCode.FormattingNotExpressible"/>.
            /// </summary>
            private string FlankingDelimiter(string delim, StringBuilder sb, bool lineStart, string core, char after, bool mayswitch, SourceSpan span)
            {
                char before = lineStart || sb.Length == 0 ? (lineStart ? ' ' : '*') : sb[sb.Length - 1];
                char first = core[0], last = core[core.Length - 1];
                if (Works(delim[0])) return delim;
                if (mayswitch && delim[0] is '*' or '_')
                {
                    char other = delim[0] == '*' ? '_' : '*';
                    if (first != other && last != other && Works(other)) return new string(other, delim.Length);
                }
                Warnings.Report(MarkupWarningCode.FormattingNotExpressible, span.Length > 0 ? span : null);
                return delim;

                bool Works(char c)
                {
                    // D-519 guard: an opening run right after the same character would join the run before it
                    // (an escaped character is text, not part of a run)
                    if (!lineStart && sb.Length > 0 && sb[sb.Length - 1] == c && !EscapedAt(sb, sb.Length - 1)) return false;
                    bool openL = LeftFlanking(before, first), openR = RightFlanking(before, first);
                    bool closeL = LeftFlanking(last, after), closeR = RightFlanking(last, after);
                    bool canOpen = c == '_' ? openL && (!openR || IsPunctuation(before)) : openL;
                    bool canClose = c == '_' ? closeR && (!closeL || IsPunctuation(after)) : closeR;
                    return canOpen && canClose;
                }
            }

            private static bool LeftFlanking(char before, char after) =>
                !IsUnicodeWhitespace(after) && (!IsPunctuation(after) || IsUnicodeWhitespace(before) || IsPunctuation(before));

            private static bool RightFlanking(char before, char after) =>
                !IsUnicodeWhitespace(before) && (!IsPunctuation(before) || IsUnicodeWhitespace(after) || IsPunctuation(after));

            /// <summary>CommonMark 0.31 Unicode punctuation: general categories P and S.</summary>
            private static bool IsPunctuation(char c)
            {
                switch (CharUnicodeInfo.GetUnicodeCategory(c))
                {
                    case UnicodeCategory.ConnectorPunctuation:
                    case UnicodeCategory.DashPunctuation:
                    case UnicodeCategory.OpenPunctuation:
                    case UnicodeCategory.ClosePunctuation:
                    case UnicodeCategory.InitialQuotePunctuation:
                    case UnicodeCategory.FinalQuotePunctuation:
                    case UnicodeCategory.OtherPunctuation:
                    case UnicodeCategory.MathSymbol:
                    case UnicodeCategory.CurrencySymbol:
                    case UnicodeCategory.ModifierSymbol:
                    case UnicodeCategory.OtherSymbol:
                        return true;
                    default:
                        return false;
                }
            }

            /// <summary>
            /// The first character written after a delimited run: from the next sibling when it is known (the end of the
            /// parent, a closing delimiter or a line end, counts as punctuation, which lets a run close).
            /// </summary>
            private static char AfterChar(MarkdownNode? next) => next switch
            {
                null => '*',
                TextInline t when t.Text.Length > 0 => t.Text[0] is '\n' or '\r' ? '&' : t.Text[0], // written as &#10; / &#13;
                TextInline => '*',
                SoftBreak or HardBreak => ' ',
                CodeSpan => '`',
                Emphasis or Strong => '*',
                Strikethrough => '~',
                Image => '!',
                LinkBase => '[',
                HtmlInline => '<',
                FootnoteReference => '[',
                _ => '*',
            };

            /// <summary>CommonMark's Unicode whitespace: Zs characters, tab, line feed, form feed and carriage return.</summary>
            private static bool IsUnicodeWhitespace(char c) =>
                c == '\t' || c == '\n' || c == '\f' || c == '\r' || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator;

            /// <summary>
            /// D-509 (G9): raw HTML in a table cell or an ATX heading must stay on one line. A line break inside a quoted
            /// attribute value becomes <c>&amp;#10;</c> (the same value); elsewhere inside a tag it becomes a space (the same
            /// whitespace). In a comment, processing instruction, declaration or CDATA section neither is the same, so it
            /// becomes a space and is reported.
            /// </summary>
            private string OneLineHtml(HtmlInline hi)
            {
                string html = hi.Html;
                if (html.IndexOf('\n') < 0 && html.IndexOf('\r') < 0) return html;
                bool tag = html.Length > 1 && html[0] == '<' && (IsAsciiLetter(html[1]) || html[1] == '/');
                var sb = new StringBuilder(html.Length + 8);
                char quote = '\0';
                bool lossy = false;
                for (int i = 0; i < html.Length; i++)
                {
                    char c = html[i];
                    if (c != '\n' && c != '\r')
                    {
                        if (tag && quote == '\0' && (c == '"' || c == '\'')) quote = c;
                        else if (tag && c == quote) quote = '\0';
                        sb.Append(c);
                        continue;
                    }
                    bool crlf = c == '\r' && i + 1 < html.Length && html[i + 1] == '\n';
                    if (crlf) i++;
                    if (tag && quote != '\0') sb.Append(crlf ? "&#13;&#10;" : c == '\r' ? "&#13;" : "&#10;");
                    else
                    {
                        sb.Append(' ');
                        if (!tag) lossy = true;
                    }
                }
                if (lossy) Warnings.Report(MarkupWarningCode.RawHtmlNewlineFlattened, hi.Span);
                return sb.ToString();
            }

            private void WriteLink(Link link, StringBuilder sb, ref bool atLineStart)
            {
                string text = link.ToPlainText();
                if (link.Style == LinkStyle.Autolink && link.Children.Count == 1 && link.Children[0] is TextInline t)
                {
                    string expect = link.IsEmail ? "mailto:" + t.Text : t.Text;
                    // D-509 guard: the body must still read as an autolink (a control character, for one, stops it)
                    if (expect == link.Destination && t.Text.IndexOfAny(new[] { '<', '>', ' ', '\n' }) < 0
                        && (link.IsEmail || Parsing.MarkdownSyntax.IsUriAutolinkBody(t.Text)))
                    {
                        sb.Append('<').Append(AutolinkBody(t.Text)).Append('>');
                        atLineStart = false;
                        return;
                    }
                }
                if (link.Style == LinkStyle.ExtendedAutolink && link.Children.Count == 1 && link.Children[0] is TextInline et)
                {
                    string d = link.Destination;
                    if (d == et.Text && IsAutolinkSafe(d))
                    {
                        sb.Append('<').Append(AutolinkBody(d)).Append('>');
                        atLineStart = false;
                        return;
                    }
                }
                // D-516 guard: Markdown has no bracket link inside a link (the outer one would read back as text; an
                // autolink, written above, is fine); the inner link's text is kept in the outer link, and the loss of its
                // destination and title is reported
                for (var p = link.Parent; p is not null; p = p.Parent)
                {
                    if (p is Link)
                    {
                        Warnings.Report(MarkupWarningCode.ContentNotSerializable, link.Span.Length > 0 ? link.Span : null);
                        InlineList(link.Children, sb, ref atLineStart);
                        return;
                    }
                }
                bool bareSafe = BareSafeHere(sb, atLineStart);
                sb.Append('[');
                bool a = false;
                var inner = new StringBuilder();
                InlineList(link.Children, inner, ref a);
                sb.Append(inner);
                sb.Append(']');
                WriteTarget(link, sb, bareSafe && !LastRunStartsUrl(inner));
                atLineStart = false;
            }

            /// <summary>
            /// A bare destination has no '&lt;' to end an extended autolink (GFM) that starts in the text just before the
            /// link, so the bare form is used only when the text before the link on this line is known and its last run
            /// without whitespace has no ':', '@' or "www." (Audit B M-04, D-431). Inside an emphasis or a link the text
            /// before is not known here, so the pointy-bracket form is kept.
            /// </summary>
            private const int MaxRunLookBack = 256;

            private static bool BareSafeHere(StringBuilder sb, bool atLineStart)
            {
                if (atLineStart) return true;
                int end = sb.Length;
                if (end == 0) return false;
                int start = end;
                // Bounded look-back keeps the writer linear: a run longer than this keeps the pointy-bracket form.
                int stop = Math.Max(0, end - MaxRunLookBack);
                while (start > stop && sb[start - 1] != ' ' && sb[start - 1] != '\t' && sb[start - 1] != '\n') start--;
                if (start == 0 || start == stop) return false; // the run may continue before this builder, or is too long to check
                for (int i = start; i < end; i++)
                {
                    char c = sb[i];
                    if (c == ':' || c == '@') return false;
                    if ((c == 'w' || c == 'W') && i + 3 < end && (sb[i + 1] | 0x20) == 'w' && (sb[i + 2] | 0x20) == 'w' && sb[i + 3] == '.') return false;
                }
                return true;
            }

            /// <summary>True when the link text's last run without whitespace could start a GFM extended URL autolink.</summary>
            private static bool LastRunStartsUrl(StringBuilder label)
            {
                int end = label.Length;
                int start = end;
                int stop = Math.Max(0, end - MaxRunLookBack);
                while (start > stop && label[start - 1] != ' ' && label[start - 1] != '\t' && label[start - 1] != '\n') start--;
                if (start == stop && stop > 0) return true; // too long to check: keep the pointy-bracket form
                for (int i = start; i < end; i++)
                {
                    char c = label[i];
                    if (c == ':' && i + 2 < end && label[i + 1] == '/' && label[i + 2] == '/') return true;
                    if ((c == 'w' || c == 'W') && i + 3 < end && (label[i + 1] | 0x20) == 'w' && (label[i + 2] | 0x20) == 'w' && label[i + 3] == '.') return true;
                }
                return false;
            }

            private void WriteTarget(LinkBase link, StringBuilder sb, bool bareSafe)
            {
                if (_o.PreserveReferenceLinks && link.Label is not null && _doc is not null
                    && _doc.LinkDefinitions.TryGetValue(LinkReferenceDefinition.NormalizeLabel(link.Label), out var def)
                    && def.Destination == link.Destination && def.Title == link.Title)
                {
                    if (_usedLabels.Add(LinkReferenceDefinition.NormalizeLabel(def.Label))) _usedDefs.Add(def);
                    sb.Append('[').Append(EscapeLabel(link.Label)).Append(']');
                    return;
                }
                sb.Append('(').Append(Destination(link.Destination, bareSafe));
                if (link.Title is not null) sb.Append(' ').Append(Title(link.Title));
                sb.Append(')');
            }

            /// <summary>
            /// Inside <c>&lt;…&gt;</c> character references are decoded and backslash escapes are not, so a '&amp;' that
            /// starts something shaped like a reference is written as <c>&amp;amp;</c> to read back as itself (found by the
            /// D-509 guard: a bare GFM autolink holding <c>&amp;#35;</c> came back as <c>#</c>).
            /// </summary>
            private static string AutolinkBody(string s)
            {
                if (s.IndexOf('&') < 0) return s;
                var sb = new StringBuilder(s.Length + 8);
                for (int i = 0; i < s.Length; i++)
                {
                    if (s[i] == '&' && StartsCharacterReference(s, i)) sb.Append("&amp;");
                    else sb.Append(s[i]);
                }
                return sb.ToString();
            }

            private static bool IsAutolinkSafe(string d)
                => d.IndexOfAny(new[] { '<', '>', ' ', '\n', '\r', '\t' }) < 0 && Parsing.MarkdownSyntax.IsUriAutolinkBody(d);

            private static string EscapeLabel(string label)
            {
                var sb = new StringBuilder();
                foreach (char c in label)
                {
                    if (c == '[' || c == ']' || c == '\\') sb.Append('\\');
                    sb.Append(c);
                }
                return sb.ToString();
            }

            // Audit B M-04 (D-431): the bare form when the destination allows it (not empty, no '<' or '>', no space or
            // ASCII control character, parentheses balanced and nested at most three deep); the pointy-bracket form
            // otherwise. '&' is escaped only where it would start a character reference; '\\' always is.
            private static string Destination(string dest, bool bareSafe = true)
            {
                bool bare = bareSafe && CanBeBare(dest);
                var sb = new StringBuilder(dest.Length + 2);
                if (!bare) sb.Append('<');
                for (int i = 0; i < dest.Length; i++)
                {
                    char c = dest[i];
                    if (c == '\\') sb.Append("\\\\");
                    else if (!bare && (c == '<' || c == '>')) sb.Append('\\').Append(c);
                    else if (c == '\n') sb.Append("%0A");
                    else if (c == '\r') sb.Append("%0D");
                    else if (c == '&' && StartsCharacterReference(dest, i)) sb.Append("\\&");
                    else sb.Append(c);
                }
                if (!bare) sb.Append('>');
                return sb.ToString();
            }

            private static bool CanBeBare(string dest)
            {
                if (dest.Length == 0) return false;
                int depth = 0;
                foreach (char c in dest)
                {
                    if (c <= ' ' || c == '\u007F' || c == '<' || c == '>') return false;
                    if (c == '(')
                    {
                        if (++depth > 3) return false;
                    }
                    else if (c == ')')
                    {
                        if (--depth < 0) return false;
                    }
                }
                return depth == 0;
            }

            /// <summary>True when the '&amp;' at <paramref name="i"/> begins something shaped like an entity or numeric
            /// character reference (<c>&amp;name;</c>, <c>&amp;#123;</c>, <c>&amp;#x1F;</c>), so it must be escaped to stay literal.</summary>
            private static bool StartsCharacterReference(string s, int i)
            {
                int j = i + 1;
                if (j >= s.Length) return false;
                if (s[j] == '#')
                {
                    j++;
                    bool hex = j < s.Length && (s[j] == 'x' || s[j] == 'X');
                    if (hex) j++;
                    int start = j;
                    while (j < s.Length && (hex ? char.IsAsciiHexDigit(s[j]) : char.IsAsciiDigit(s[j]))) j++;
                    int n = j - start;
                    return n >= 1 && n <= (hex ? 6 : 7) && j < s.Length && s[j] == ';';
                }
                if (!char.IsAsciiLetter(s[j])) return false;
                int k = j;
                while (k < s.Length && char.IsAsciiLetterOrDigit(s[k]) && k - j < 32) k++;
                return k < s.Length && s[k] == ';';
            }

            private static string Title(string title)
            {
                var sb = new StringBuilder("\"");
                foreach (char c in title)
                {
                    if (c == '"' || c == '\\' || c == '&') sb.Append('\\');
                    sb.Append(c);
                }
                return sb.Append('"').ToString();
            }

            private static string CodeSpanText(string code)
            {
                int longest = 0, run = 0;
                foreach (char c in code)
                {
                    run = c == '`' ? run + 1 : 0;
                    longest = Math.Max(longest, run);
                }
                // choose a fence length not used inside the code
                int n = 1;
                while (ContainsRunOf(code, n)) n++;
                string fence = new string('`', n);
                bool pad = code.Length > 0 && (code[0] == '`' || code[code.Length - 1] == '`'
                    || (code[0] == ' ' && code[code.Length - 1] == ' ' && code.Trim(' ').Length > 0));
                if (code.Length == 0) return fence + " " + fence; // cannot be written exactly; nearest form
                return pad ? fence + " " + code + " " + fence : fence + code + fence;
            }

            private static bool ContainsRunOf(string s, int n)
            {
                int run = 0;
                for (int i = 0; i <= s.Length; i++)
                {
                    if (i < s.Length && s[i] == '`') { run++; continue; }
                    if (run == n) return true;
                    run = 0;
                }
                return false;
            }

            /// <summary>Where the last code span written with backticks ended (its builder and length), D-544 guard.</summary>
            private StringBuilder? _codeSpanEndSb;
            private int _codeSpanEndLength;

            /// <summary>True when the output ends with a backtick that is not backslash-escaped (part of a backtick run).</summary>
            private static bool EndsWithBacktickRun(StringBuilder sb)
            {
                int n = sb.Length;
                if (n == 0 || sb[n - 1] != '`') return false;
                int i = n - 1;
                while (i > 0 && sb[i - 1] == '`') i--;
                int slashes = 0;
                for (int k = i - 1; k >= 0 && sb[k] == '\\'; k--) slashes++;
                // an odd number of backslashes escapes the run's first backtick; the rest of the run still joins
                return slashes % 2 == 0 || n - i > 1;
            }

            private static void TrimTrailingSpaces(StringBuilder sb)
            {
                // trailing spaces before a soft break would turn it into a hard break
                int n = sb.Length;
                while (n > 0 && (sb[n - 1] == ' ' || sb[n - 1] == '\t')) n--;
                if (n < sb.Length)
                {
                    string spaces = sb.ToString(n, sb.Length - n);
                    sb.Length = n;
                    foreach (char c in spaces) sb.Append(c == ' ' ? "&#32;" : "&#9;");
                }
            }

            private const string AlwaysEscape = "\\`*_[]<>|~";

            private void EscapeText(string text, StringBuilder sb, ref bool atLineStart, MarkdownNode? next, SourceSpan? span = null)
            {
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (atLineStart)
                    {
                        if (c == ' ' || c == '\t')
                        {
                            sb.Append(c == ' ' ? "&#32;" : "&#9;");
                            continue;
                        }
                        // D-509 guard: a GFM table delimiter row may start after a vertical tab or form feed, so these are
                        // written as references too (the same characters read back)
                        if (c == '\v' || c == '\f')
                        {
                            sb.Append(c == '\v' ? "&#11;" : "&#12;");
                            continue;
                        }
                        // D-509 guard: ':' joins '-' and '|' as a character that can start a GFM table delimiter row (":-"),
                        // which would turn the paragraph above into a table and drop the line
                        if (c == '#' || c == '-' || c == '+' || c == '=' || c == '>' || c == ':')
                        {
                            sb.Append('\\').Append(c);
                            atLineStart = false;
                            continue;
                        }
                        if (CharUtil.IsAsciiDigit(c))
                        {
                            int j = i;
                            while (j < text.Length && CharUtil.IsAsciiDigit(text[j]) && j - i < 10) j++;
                            if (j < text.Length && (text[j] == '.' || text[j] == ')'))
                            {
                                sb.Append(text, i, j - i).Append('\\').Append(text[j]);
                                i = j;
                                atLineStart = false;
                                continue;
                            }
                        }
                        atLineStart = false;
                    }
                    if (c == '\n')
                    {
                        sb.Append("&#10;");
                        continue;
                    }
                    if (c == '\r')
                    {
                        sb.Append("&#13;");
                        continue;
                    }
                    if (AlwaysEscape.IndexOf(c) >= 0)
                    {
                        sb.Append('\\').Append(c);
                        continue;
                    }
                    if (c == '!' && ((i + 1 < text.Length && text[i + 1] == '[') || (i + 1 == text.Length && WritesBracketFirst(next))))
                    {
                        sb.Append("\\!");
                        continue;
                    }
                    if (c == '&')
                    {
                        sb.Append("&amp;");
                        continue;
                    }
                    // D-509 (MK-05): with GFM autolinks on, the parser turns a URL, a www. host or an email address in text
                    // into a link. Escape the character that would start one, so text stays text. A backslash escape reads
                    // back as the same character, so no value changes.
                    if ((c == ':' && SchemeBefore(sb)) || (c == '.' && WwwBefore(sb)))
                    {
                        sb.Append('\\').Append(c);
                        continue;
                    }
                    if (c == '@' && EmailLocalBefore(sb))
                    {
                        // GFM finds an email address in text after escapes are processed, so no escape stops that link: the
                        // '@' is written as it is (an escape would only clutter the address, D-519) and the link is reported
                        sb.Append(c);
                        if (i + 1 < text.Length && IsAsciiLetterOrDigit(text[i + 1]))
                            Warnings.Report(MarkupWarningCode.TextReadsAsLink, span);
                        continue;
                    }
                    sb.Append(c);
                }
            }

            /// <summary>True when the character at <paramref name="i"/> is backslash-escaped (an odd run of backslashes before it).</summary>
            private static bool EscapedAt(StringBuilder sb, int i)
            {
                int n = 0;
                for (int k = i - 1; k >= 0 && sb[k] == '\\'; k--) n++;
                return n % 2 == 1;
            }

            /// <summary>True for a strikethrough the writer merges into the strikethrough before it (written with no "~~" between).</summary>
            private static bool MergesWithPrevious(Strikethrough s) =>
                PreviousSibling(s) is Strikethrough ps && !WrittenWithoutDelimiters(ps) && ps.Children.Count > 0;

            private static MarkdownNode? NextSibling(MarkdownNode n)
            {
                var siblings = n.Parent?.Children;
                if (siblings is null) return null;
                for (int k = 0; k < siblings.Count - 1; k++) if (ReferenceEquals(siblings[k], n)) return siblings[k + 1];
                return null;
            }

            private static MarkdownNode? PreviousSibling(MarkdownNode n)
            {
                var siblings = n.Parent?.Children;
                if (siblings is null) return null;
                for (int k = 1; k < siblings.Count; k++) if (ReferenceEquals(siblings[k], n)) return siblings[k - 1];
                return null;
            }

            /// <summary>True for a node the writer writes as its children alone, without delimiters (D-516 guard fallbacks).</summary>
            private static bool WrittenWithoutDelimiters(MarkdownNode n)
            {
                if (n is Strikethrough s && s.Parent is Strikethrough o && o.Children.Count > 0
                    && (ReferenceEquals(o.Children[0], s) || ReferenceEquals(o.Children[o.Children.Count - 1], s)))
                    return true;
                if (n is Link l && l.Style is not (LinkStyle.Autolink or LinkStyle.ExtendedAutolink))
                    for (var p = l.Parent; p is not null; p = p.Parent) if (p is Link) return true;
                return false;
            }

            /// <summary>
            /// D-519 guard: what is written right after the last child of a node written without delimiters is that node's
            /// next sibling (or, up the chain, the next sibling of the first ancestor that has one).
            /// </summary>
            private static MarkdownNode? FollowingAcrossFallback(MarkdownNode n)
            {
                // a strikethrough merged with the one after it (D-520) has no closing "~~": what follows its last child
                // is that next strikethrough's content (D-544, seed 1244269)
                if (n.Parent is Strikethrough sp && NextSibling(sp) is Strikethrough ns && MergesWithPrevious(ns)) return ns;
                for (var p = n.Parent; p is not null && WrittenWithoutDelimiters(p); p = p.Parent)
                {
                    var siblings = p.Parent?.Children;
                    if (siblings is null) return null;
                    int i = -1;
                    for (int k = 0; k < siblings.Count; k++) if (ReferenceEquals(siblings[k], p)) { i = k; break; }
                    if (i + 1 < siblings.Count) return siblings[i + 1];
                }
                return null;
            }

            /// <summary>
            /// True when <paramref name="n"/> is written starting with '[' (so a '!' just before it would make an image):
            /// a link, or a node written without its own delimiters whose first child is (D-516 guard: a link inside a
            /// link, a strikethrough at the edge of another).
            /// </summary>
            private static bool WritesBracketFirst(MarkdownNode? n)
            {
                for (int guard = 0; n is not null && guard < 1000; guard++)
                {
                    if (n is Link l)
                    {
                        bool inner = false;
                        for (var p = l.Parent; p is not null; p = p.Parent) if (p is Link) { inner = true; break; }
                        // an autolink inside a link is written as <...>; any other link there is written as its text
                        if (!inner || l.Style is LinkStyle.Autolink or LinkStyle.ExtendedAutolink) return !inner;
                    }
                    else if (!(n is Strikethrough s && (MergesWithPrevious(s) || (s.Parent is Strikethrough o && o.Children.Count > 0
                        && (ReferenceEquals(o.Children[0], s) || ReferenceEquals(o.Children[o.Children.Count - 1], s))))))
                        return false;
                    n = n.Children.Count > 0 ? n.Children[0] : null;
                }
                return false;
            }

            private static bool IsAsciiLetter(char c) => (uint)((c | 0x20) - 'a') <= 'z' - 'a';

            private static bool IsAsciiLetterOrDigit(char c) => IsAsciiLetter(c) || CharUtil.IsAsciiDigit(c);

            /// <summary>The output ends with a scheme an extended autolink can start with (http, https, ftp, mailto, xmpp; any case).</summary>
            private static bool SchemeBefore(StringBuilder sb)
            {
                int end = sb.Length, i = end;
                while (i > 0 && end - i <= 6 && IsAsciiLetter(sb[i - 1])) i--;
                int n = end - i;
                if (n < 3 || n > 6 || (i > 0 && IsAsciiLetter(sb[i - 1]))) return false;
                Span<char> word = stackalloc char[6];
                for (int k = 0; k < n; k++) word[k] = (char)(sb[i + k] | 0x20);
                var w = word.Slice(0, n);
                return w.SequenceEqual("http") || w.SequenceEqual("https") || w.SequenceEqual("ftp")
                    || w.SequenceEqual("mailto") || w.SequenceEqual("xmpp");
            }

            /// <summary>The output ends with a character an email address's local part can end with.</summary>
            private static bool EmailLocalBefore(StringBuilder sb)
            {
                if (sb.Length == 0) return false;
                char p = sb[sb.Length - 1];
                return IsAsciiLetterOrDigit(p) || p == '.' || p == '+' || p == '-' || p == '_';
            }

            /// <summary>The output ends with "www" (any case) that is not part of a longer word.</summary>
            private static bool WwwBefore(StringBuilder sb)
            {
                int n = sb.Length;
                if (n < 3) return false;
                for (int k = 1; k <= 3; k++) if ((sb[n - k] | 0x20) != 'w') return false;
                return n == 3 || !IsAsciiLetterOrDigit(sb[n - 4]);
            }
        }
    }
}

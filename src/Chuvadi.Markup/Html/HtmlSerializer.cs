using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Chuvadi.Markup.Internal;

namespace Chuvadi.Markup.Html
{
    /// <summary>Options for <see cref="HtmlSerializer"/>.</summary>
    public sealed class HtmlSerializerOptions
    {
        /// <summary>
        /// Escape <c>&lt;</c> and <c>&gt;</c> inside attribute values (current WHATWG serialization; closes the
        /// attribute-based mutation XSS class). Default true.
        /// </summary>
        public bool EscapeLessThanInAttributes { get; set; } = true;

        /// <summary>Serialize <c>noscript</c> text literally (as a browser with scripting enabled does). Default true.</summary>
        public bool Scripting { get; set; } = true;

        /// <summary>Emit a newline after <c>&lt;pre&gt;</c>, <c>&lt;textarea&gt;</c> and <c>&lt;listing&gt;</c> when the content starts with one, so re-parsing keeps it. Default true.</summary>
        public bool PreserveLeadingNewline { get; set; } = true;

        /// <summary>Output limits. Default <see cref="MarkupLimits.Strict"/> (D-431); set <c>new MarkupLimits()</c> for the larger trusted-input limits.</summary>
        public MarkupLimits Limits { get; set; } = MarkupLimits.Strict();
    }

    /// <summary>
    /// The WHATWG HTML fragment serialization algorithm (iterative). Text is escaped (&amp;, U+00A0,
    /// &lt;, &gt;) except inside raw-text elements; attribute values additionally escape quotes.
    /// It writes exactly what the tree holds, scripts and event attributes included: it does not sanitize. For untrusted
    /// input use <see cref="Sanitization.HtmlSanitizer"/>.
    /// </summary>
    public static class HtmlSerializer
    {
        private static readonly HashSet<string> s_void = new HashSet<string>(StringComparer.Ordinal)
        {
            "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr",
            "basefont", "bgsound", "frame", "keygen", "param",
        };

        private static readonly HashSet<string> s_rawText = new HashSet<string>(StringComparer.Ordinal)
        {
            "style", "script", "xmp", "iframe", "noembed", "noframes", "plaintext",
        };

        /// <summary>True if the HTML element serializes as void (no end tag, no children). Internal since 2.0.0 (Audit B M-06, D-431).</summary>
        internal static bool IsVoidElement(string localName) => s_void.Contains(localName);

        /// <summary>Serializes a node itself and its subtree (outerHTML; a document or fragment serializes its children).</summary>
        public static string Serialize(HtmlNode node, HtmlSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(node);
            options ??= new HtmlSerializerOptions();
            var sink = new OutputSink(options.Limits.MaxOutputChars, 1024);
            if (node is HtmlDocument or HtmlDocumentFragment) WriteChildren(sink, node, options, cancellationToken);
            else WriteNode(sink, node, options, cancellationToken);
            return sink.ToString();
        }

        /// <summary>
        /// Serializes a node itself and its subtree, as <see cref="Serialize(HtmlNode, HtmlSerializerOptions?, CancellationToken)"/>
        /// does (the same text), and reports <see cref="MarkupWarningCode.ContentNotSerializable"/> for content of a tree built
        /// in code that HTML can't carry as it is: comment data that would end the comment early (a space is inserted before
        /// its <c>&gt;</c>), raw text holding its element's end tag (written <c>&lt;\/script</c>), and children of a void
        /// element (left out). A parsed tree never has these.
        /// <para>
        /// It then reads its own output back (D-555): the text is parsed as HTML (a document as a document; anything else as
        /// a fragment in the context of the node's parent element, or of <c>body</c> when it has none), and when the tree
        /// read back is not the same as <paramref name="node"/>'s, it also reports
        /// <see cref="MarkupWarningCode.ContentNotSerializable"/>. This finds trees only the parser's error recovery builds
        /// (misnested formatting, foster-parented table content and the like) and built trees HTML can't carry (a block
        /// element in a paragraph, a link in a link). Adjacent and empty text nodes don't count as a difference, since HTML
        /// has no markup for them and no text is lost. The read-back uses large limits, so the tree's own size doesn't
        /// cause a warning; if the output still can't be read back within them, that is reported too. When the code is
        /// already reported, the read-back is skipped. <see cref="Serialize(HtmlNode, HtmlSerializerOptions?, CancellationToken)"/>
        /// does no read-back and costs what it did.
        /// </para>
        /// <para>
        /// A table part built with no parent (<c>tr</c>, <c>td</c>, <c>th</c>, <c>thead</c>, <c>tbody</c>, <c>tfoot</c>,
        /// <c>caption</c>, <c>col</c>, <c>colgroup</c>) is read back in <c>body</c>, where the parser ignores its tag, so it is
        /// reported: serialize it once it is in its table (or serialize the table). The same holds for any element that
        /// HTML only allows in a particular parent (D-609, Auditor-2's O-1).
        /// </para>
        /// </summary>
        public static MarkupTextResult SerializeDetailed(HtmlNode node, HtmlSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(node);
            options ??= new HtmlSerializerOptions();
            var sink = new OutputSink(options.Limits.MaxOutputChars, 1024);
            var warnings = new MarkupWarningCollector();
            if (node is HtmlDocument or HtmlDocumentFragment) WriteChildren(sink, node, options, cancellationToken, warnings);
            else WriteNode(sink, node, options, cancellationToken, warnings);
            string text = sink.ToString();
            CheckReadsBack(node, false, text, options, warnings, cancellationToken);
            return new MarkupTextResult(text, warnings.ToList());
        }

        /// <summary>
        /// Serializes a node (outerHTML) to a writer, and returns the warnings described on
        /// <see cref="SerializeDetailed(HtmlNode, HtmlSerializerOptions?, CancellationToken)"/>. To read its output back, it keeps
        /// a copy of what it writes until it returns, so it uses as much memory as the string form.
        /// </summary>
        public static IReadOnlyList<MarkupWarning> SerializeDetailed(HtmlNode node, TextWriter writer, HtmlSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(node);
            ArgumentNullException.ThrowIfNull(writer);
            options ??= new HtmlSerializerOptions();
            var copy = new StringBuilder();
            var sink = new OutputSink(new TeeWriter(writer, copy), options.Limits.MaxOutputChars);
            var warnings = new MarkupWarningCollector();
            if (node is HtmlDocument or HtmlDocumentFragment) WriteChildren(sink, node, options, cancellationToken, warnings);
            else WriteNode(sink, node, options, cancellationToken, warnings);
            CheckReadsBack(node, false, copy.ToString(), options, warnings, cancellationToken);
            return warnings.ToList();
        }

        /// <summary>
        /// Serializes a node's children (innerHTML), with the warnings described on
        /// <see cref="SerializeDetailed(HtmlNode, HtmlSerializerOptions?, CancellationToken)"/>; the read-back parses the text
        /// in the context of <paramref name="node"/> itself.
        /// </summary>
        public static MarkupTextResult SerializeChildrenDetailed(HtmlNode node, HtmlSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(node);
            options ??= new HtmlSerializerOptions();
            var sink = new OutputSink(options.Limits.MaxOutputChars, 1024);
            var warnings = new MarkupWarningCollector();
            WriteChildren(sink, node, options, cancellationToken, warnings);
            string text = sink.ToString();
            CheckReadsBack(node, true, text, options, warnings, cancellationToken);
            return new MarkupTextResult(text, warnings.ToList());
        }

        // ------------------------------------------------------------------ D-555 (Q3): the read-back

        private static void CheckReadsBack(HtmlNode node, bool children, string text, HtmlSerializerOptions opt, MarkupWarningCollector w, CancellationToken ct)
        {
            if (w.Has(MarkupWarningCode.ContentNotSerializable)) return;
            bool same;
            try { same = ReadsBack(node, children, text, opt, ct); }
            catch (MarkupLimitExceededException) { same = false; }
            if (!same) w.Report(MarkupWarningCode.ContentNotSerializable);
        }

        private static bool ReadsBack(HtmlNode node, bool children, string text, HtmlSerializerOptions opt, CancellationToken ct)
        {
            var po = new HtmlParserOptions { Scripting = opt.Scripting, CollectErrors = false, Limits = ReadBackLimits(text.Length) };
            if (node is HtmlDocument)
                return HtmlTreeComparer.SameChildren(node, HtmlParser.Parse(text, po, ct));
            if (node is HtmlDocumentFragment)
                return HtmlTreeComparer.SameChildren(node, HtmlParser.ParseFragment(text, "body", HtmlNamespace.Html, po, ct));
            if (children)
            {
                if (node is not HtmlElement e) return text.Length == 0;
                // a void element writes no children (reported by the walk when it has some)
                if (e.Namespace == HtmlNamespace.Html && s_void.Contains(e.LocalName)) return true;
                return HtmlTreeComparer.SameChildren(e.Content ?? (HtmlNode)e, HtmlParser.ParseFragment(text, e, po, ct));
            }
            var self = new List<HtmlNode> { node };
            switch (node.Parent)
            {
                case HtmlElement pe:
                    return HtmlTreeComparer.SameLists(self, HtmlTreeComparer.Children(HtmlParser.ParseFragment(text, pe, po, ct)));
                case HtmlDocument:
                {
                    // a child of a document reads back as the first child of a document
                    var back = HtmlParser.Parse(text, po, ct);
                    var first = new List<HtmlNode>();
                    if (back.FirstChild is not null) first.Add(back.FirstChild);
                    return HtmlTreeComparer.SameLists(self, first);
                }
                default:
                    return HtmlTreeComparer.SameLists(self, HtmlTreeComparer.Children(HtmlParser.ParseFragment(text, "body", HtmlNamespace.Html, po, ct)));
            }
        }

        /// <summary>Limits for the read-back: as large as the parser allows, so only the parser's work limit can stop it.</summary>
        private static MarkupLimits ReadBackLimits(int length) => new MarkupLimits
        {
            MaxInputChars = Math.Max(new MarkupLimits().MaxInputChars, length + 1),
            MaxNodes = int.MaxValue,
            MaxNestingDepth = int.MaxValue,
            MaxAttributesPerElement = int.MaxValue,
            MaxAttributeValueChars = int.MaxValue,
            MaxRecordedErrors = 0,
        };

        /// <summary>Writes to the caller's writer and keeps a copy for the read-back.</summary>
        private sealed class TeeWriter : TextWriter
        {
            private readonly TextWriter _inner;
            private readonly StringBuilder _copy;

            public TeeWriter(TextWriter inner, StringBuilder copy) : base(inner.FormatProvider)
            {
                _inner = inner;
                _copy = copy;
            }

            public override Encoding Encoding => _inner.Encoding;
            public override void Write(char value) { _inner.Write(value); _copy.Append(value); }
            public override void Write(string? value) { _inner.Write(value); _copy.Append(value); }
            public override void Write(char[] buffer, int index, int count) { _inner.Write(buffer, index, count); _copy.Append(buffer, index, count); }
            public override void Write(ReadOnlySpan<char> buffer) { _inner.Write(buffer); _copy.Append(buffer); }
            public override void Flush() => _inner.Flush();
        }

        /// <summary>Serializes a node's children (innerHTML).</summary>
        public static string SerializeChildren(HtmlNode node, HtmlSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(node);
            options ??= new HtmlSerializerOptions();
            var sink = new OutputSink(options.Limits.MaxOutputChars, 1024);
            WriteChildren(sink, node, options, cancellationToken);
            return sink.ToString();
        }

        /// <summary>Serializes a node (outerHTML) to a writer.</summary>
        public static void Serialize(HtmlNode node, TextWriter writer, HtmlSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(node);
            ArgumentNullException.ThrowIfNull(writer);
            options ??= new HtmlSerializerOptions();
            var sink = new OutputSink(writer, options.Limits.MaxOutputChars);
            if (node is HtmlDocument or HtmlDocumentFragment) WriteChildren(sink, node, options, cancellationToken);
            else WriteNode(sink, node, options, cancellationToken);
        }

        private static void WriteNode(OutputSink o, HtmlNode node, HtmlSerializerOptions opt, CancellationToken ct, MarkupWarningCollector? w = null)
        {
            // serialize node via a temporary fragment-like walk: emit open, children, close
            var poll = new CancellationPoll(ct);
            var stack = new Stack<(HtmlNode node, bool close)>();
            stack.Push((node, false));
            Walk(o, stack, opt, ref poll, w);
        }

        private static void WriteChildren(OutputSink o, HtmlNode node, HtmlSerializerOptions opt, CancellationToken ct, MarkupWarningCollector? w = null)
        {
            var poll = new CancellationPoll(ct);
            if (node is HtmlElement el && el.Namespace == HtmlNamespace.Html && s_void.Contains(el.LocalName))
            {
                if (el.FirstChild is not null) w?.Report(MarkupWarningCode.ContentNotSerializable);
                return;
            }
            var parent = node is HtmlElement { Content: not null } tpl ? tpl.Content : node;
            var stack = new Stack<(HtmlNode node, bool close)>();
            if (node is HtmlElement pe && pe.Namespace == HtmlNamespace.Html && opt.PreserveLeadingNewline
                && pe.LocalName is "pre" or "textarea" or "listing" && parent.FirstChild is HtmlText ft && ft.Data.Length > 0 && ft.Data[0] == '\n')
                o.Write('\n');
            for (var c = parent.LastChild; c is not null; c = c.PreviousSibling) stack.Push((c, false));
            Walk(o, stack, opt, ref poll, w);
        }

        private static void Walk(OutputSink o, Stack<(HtmlNode node, bool close)> stack, HtmlSerializerOptions opt, ref CancellationPoll poll, MarkupWarningCollector? w)
        {
            while (stack.Count > 0)
            {
                poll.Tick();
                var (n, close) = stack.Pop();
                if (close)
                {
                    var e = (HtmlElement)n;
                    o.Write("</");
                    o.Write(e.LocalName);
                    o.Write('>');
                    continue;
                }
                switch (n)
                {
                    case HtmlElement e:
                    {
                        o.Write('<');
                        o.Write(e.LocalName);
                        foreach (var a in e.Attributes)
                        {
                            o.Write(' ');
                            o.Write(a.Name);
                            o.Write("=\"");
                            EscapeAttribute(o, a.Value, opt.EscapeLessThanInAttributes);
                            o.Write('"');
                        }
                        o.Write('>');
                        // D-516 guard: nothing ends a plaintext element, so its end tag (and all that follows) reads back
                        // as its text
                        if (e.Namespace == HtmlNamespace.Html && e.LocalName == "plaintext") w?.Report(MarkupWarningCode.ContentNotSerializable);
                        if (e.Namespace == HtmlNamespace.Html && s_void.Contains(e.LocalName))
                        {
                            // D-509 (G19): a void element has no end tag, so children (only possible in a built tree) can't be written
                            if (e.FirstChild is not null) w?.Report(MarkupWarningCode.ContentNotSerializable);
                            break;
                        }
                        stack.Push((e, true));
                        HtmlNode container = e.Content ?? (HtmlNode)e;
                        if (e.Namespace == HtmlNamespace.Html && opt.PreserveLeadingNewline && e.LocalName is "pre" or "textarea" or "listing"
                            && container.FirstChild is HtmlText ft && ft.Data.Length > 0 && ft.Data[0] == '\n')
                            o.Write('\n');
                        for (var c = container.LastChild; c is not null; c = c.PreviousSibling) stack.Push((c, false));
                        break;
                    }
                    case HtmlText t:
                    {
                        if (t.Parent is HtmlElement p && p.Namespace == HtmlNamespace.Html
                            && (s_rawText.Contains(p.LocalName) || (p.LocalName == "noscript" && opt.Scripting)))
                            WriteRawText(o, t.Data, p.LocalName, w);
                        else
                            EscapeText(o, t.Data);
                        break;
                    }
                    case HtmlComment c:
                        o.Write("<!--");
                        WriteCommentData(o, c.Data, w);
                        o.Write("-->");
                        break;
                    case HtmlDocumentType d:
                        // D-509 (G4): the public and system identifiers decide the quirks mode of the document read back
                        o.Write("<!DOCTYPE ");
                        o.Write(d.Name);
                        if (d.PublicId.Length > 0)
                        {
                            o.Write(" PUBLIC ");
                            WriteQuoted(o, d.PublicId, w);
                            if (d.SystemId.Length > 0) { o.Write(' '); WriteQuoted(o, d.SystemId, w); }
                        }
                        else if (d.SystemId.Length > 0)
                        {
                            o.Write(" SYSTEM ");
                            WriteQuoted(o, d.SystemId, w);
                        }
                        o.Write('>');
                        break;
                    case HtmlDocument or HtmlDocumentFragment:
                        for (var c = n.LastChild; c is not null; c = c.PreviousSibling) stack.Push((c, false));
                        break;
                }
            }
        }

        /// <summary>A DOCTYPE identifier in double quotes, or in single quotes when it holds a double quote.</summary>
        private static void WriteQuoted(OutputSink o, string value, MarkupWarningCollector? w)
        {
            char q = value.IndexOf('"') < 0 ? '"' : '\'';
            if (q == '\'' && value.IndexOf('\'') >= 0)
            {
                // both quote kinds: the identifier can't be written as it is; it is cut at the first double quote, as a parser would read it
                w?.Report(MarkupWarningCode.ContentNotSerializable);
                q = '"';
                value = value.Substring(0, value.IndexOf('"'));
            }
            o.Write(q);
            o.Write(value);
            o.Write(q);
        }

        /// <summary>
        /// D-513 (G19): comment data that would end the comment early (<c>--&gt;</c>, <c>--!&gt;</c>, or a leading <c>&gt;</c> or
        /// <c>-&gt;</c>) gets one space inserted before that <c>&gt;</c>, so nothing after it becomes markup; reported.
        /// </summary>
        private static void WriteCommentData(OutputSink o, string data, MarkupWarningCollector? w)
        {
            bool changed = false;
            var sb = new System.Text.StringBuilder(data.Length + 4);
            for (int i = 0; i < data.Length; i++)
            {
                char c = data[i];
                if (c == '>')
                {
                    bool early = i == 0
                        || (i == 1 && data[0] == '-')
                        || (i >= 2 && data[i - 1] == '-' && data[i - 2] == '-')
                        || (i >= 3 && data[i - 1] == '!' && data[i - 2] == '-' && data[i - 3] == '-');
                    if (early) { sb.Append(' '); changed = true; }
                }
                sb.Append(c);
            }
            if (changed) w?.Report(MarkupWarningCode.ContentNotSerializable);
            o.Write(changed ? sb.ToString() : data);
        }

        /// <summary>
        /// D-513 (G19): raw text (script, style, ...) that holds its own element's end tag would end the element early; the
        /// <c>/</c> of each such <c>&lt;/name</c> is written as <c>\/</c>, and it is reported. Other text is written as it is.
        /// </summary>
        private static void WriteRawText(OutputSink o, string data, string localName, MarkupWarningCollector? w)
        {
            // D-516 guard: a carriage return can't be escaped in raw text, and reads back as a line feed
            if (data.IndexOf('\r') >= 0) w?.Report(MarkupWarningCode.ContentNotSerializable);
            // D-516 guard: in a script, "<!--" can put the tokenizer in an escaped state where the script's end tag does
            // not end it, so the rest of the document would read back as script; checked with this library's own parser,
            // and if so each "<!--" is written as "<\!--" (in a JavaScript string the same text) and reported
            if (localName == "script" && data.Contains("<!--", StringComparison.Ordinal) && !ScriptEndsWhereItShould(data))
            {
                data = data.Replace("<!--", "<\\!--", StringComparison.Ordinal);
                w?.Report(MarkupWarningCode.ContentNotSerializable);
            }
            if (localName == "plaintext" || data.IndexOf("</", StringComparison.Ordinal) < 0) { o.Write(data); return; }
            int start = 0;
            bool changed = false;
            for (int i = data.IndexOf("</", StringComparison.Ordinal); i >= 0; i = data.IndexOf("</", i + 2, StringComparison.Ordinal))
            {
                int end = i + 2 + localName.Length;
                if (end > data.Length || string.Compare(data, i + 2, localName, 0, localName.Length, StringComparison.OrdinalIgnoreCase) != 0) continue;
                if (end < data.Length && data[end] is not ('\t' or '\n' or '\f' or '\r' or ' ' or '/' or '>')) continue;
                o.Write(data.AsSpan(start, i + 1 - start));
                o.Write('\\');
                start = i + 1;
                changed = true;
            }
            o.Write(data.AsSpan(start));
            if (changed) w?.Report(MarkupWarningCode.ContentNotSerializable);
        }

        /// <summary>True when a script holding <paramref name="data"/>, followed by its end tag, ends there.</summary>
        private static bool ScriptEndsWhereItShould(string data)
        {
            var frag = HtmlParser.ParseFragment("<script>" + data + "</script><i></i>", "body");
            return frag.ChildNodes.Count == 2 && frag.ChildNodes[0] is HtmlElement { LocalName: "script" } sc && sc.TextContent == data
                && frag.ChildNodes[1] is HtmlElement { LocalName: "i" };
        }

        /// <summary>Escapes text content (&amp;, U+00A0, &lt;, &gt;; a carriage return as a character reference, so it
        /// reads back as itself and not as a line feed).</summary>
        public static string EscapeText(string text)
        {
            var o = new OutputSink(long.MaxValue, text.Length + 16);
            EscapeText(o, text);
            return o.ToString();
        }

        /// <summary>Escapes an attribute value (&amp;, U+00A0, ", &lt;, &gt;; a carriage return as a character reference).</summary>
        public static string EscapeAttribute(string value)
        {
            var o = new OutputSink(long.MaxValue, value.Length + 16);
            EscapeAttribute(o, value, true);
            return o.ToString();
        }

        internal static void EscapeText(OutputSink o, string s)
        {
            int start = 0;
            for (int i = 0; i < s.Length; i++)
            {
                string? rep = s[i] switch
                {
                    '&' => "&amp;",
                    ' ' => "&nbsp;",
                    '<' => "&lt;",
                    '>' => "&gt;",
                    '\r' => "&#13;", // D-516 guard: read back, a raw CR becomes LF
                    _ => null,
                };
                if (rep is null) continue;
                if (i > start) o.Write(s.AsSpan(start, i - start));
                o.Write(rep);
                start = i + 1;
            }
            if (start < s.Length) o.Write(s.AsSpan(start));
        }

        internal static void EscapeAttribute(OutputSink o, string s, bool ltgt)
        {
            int start = 0;
            for (int i = 0; i < s.Length; i++)
            {
                string? rep = s[i] switch
                {
                    '&' => "&amp;",
                    ' ' => "&nbsp;",
                    '"' => "&quot;",
                    '<' when ltgt => "&lt;",
                    '>' when ltgt => "&gt;",
                    '\r' => "&#13;", // D-516 guard: read back, a raw CR becomes LF
                    _ => null,
                };
                if (rep is null) continue;
                if (i > start) o.Write(s.AsSpan(start, i - start));
                o.Write(rep);
                start = i + 1;
            }
            if (start < s.Length) o.Write(s.AsSpan(start));
        }
    }
}

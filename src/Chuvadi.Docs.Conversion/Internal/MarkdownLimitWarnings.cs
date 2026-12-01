using System;
using System.Collections.Generic;
using System.Globalization;
using Chuvadi.Markup;
using Md = Chuvadi.Markup.Markdown;

namespace Chuvadi.Docs.Conversion.Internal;

/// <summary>
/// Chuvadi.Markup's parser keeps going at four limits instead of throwing: a table wider than
/// <see cref="MarkupLimits.MaxTableColumns"/>, or past <see cref="MarkupLimits.MaxTableCells"/>, is read as text; link
/// reference definitions past <see cref="MarkupLimits.MaxLinkReferenceDefinitions"/> are read as text; and nesting
/// past <see cref="MarkupLimits.MaxNestingDepth"/> reads the deeper markers as text (and drops deeper emphasis). The
/// text is kept in every case, but the structure changes and Markup reports nothing. These checks find each case in
/// the parsed tree and its source, so the import says so in <see cref="ConversionResult.Warnings"/> (Q-M1: nothing
/// changes silently). Each check is linear in the input.
/// </summary>
internal static class MarkdownLimitWarnings
{
    public static void Add(Md.MarkdownDocument ast, string source, MarkupLimits limits, List<string> warnings)
    {
        long tableCells = 0;
        int maxDepth = 0;
        var tables = new List<Md.Table>();
        var paragraphs = new List<Md.Paragraph>();
        var stack = new Stack<(Md.MarkdownNode Node, int Depth)>();
        stack.Push((ast, 0));
        while (stack.Count > 0)
        {
            var (n, depth) = stack.Pop();
            if (depth > maxDepth) maxDepth = depth;
            if (n is Md.Table t)
            {
                tables.Add(t);
                foreach (var row in t.Children) tableCells += row.Children.Count;
                continue; // a table's cells hold no blocks
            }
            if (n is Md.Paragraph p) paragraphs.Add(p);
            var children = n.Children;
            for (int i = children.Count - 1; i >= 0; i--) stack.Push((children[i], depth + 1));
        }

        int widest = 0;
        bool cellLimit = false;
        foreach (var p in paragraphs)
        {
            int cells = WidestDelimiterRow(source, p.Span);
            if (cells == 0) continue;
            if (cells > limits.MaxTableColumns) widest = Math.Max(widest, cells);
            else if (tableCells + cells > limits.MaxTableCells) cellLimit = true;
        }
        // Body rows past the cell limit end the table and continue as a paragraph right after it.
        if (!cellLimit)
            foreach (var t in tables)
            {
                int columns = t.Children.Count > 0 ? t.Children[0].Children.Count : 0;
                if (tableCells + columns <= limits.MaxTableCells) continue;
                if (NextSibling(t) is Md.Paragraph next && FirstLine(source, next.Span).Contains('|')) { cellLimit = true; break; }
            }

        var inv = CultureInfo.InvariantCulture;
        if (widest > 0)
            warnings.Add($"A Markdown table has {widest.ToString(inv)} columns, more than the parser's MaxTableColumns ({limits.MaxTableColumns.ToString(inv)}); it was read as text. To read it as a table, raise MarkdownImportOptions.Parser.Limits.MaxTableColumns.");
        if (cellLimit)
            warnings.Add($"The Markdown's tables reach the parser's MaxTableCells ({limits.MaxTableCells.ToString(inv)}); further table rows were read as text. To read them as rows, raise MarkdownImportOptions.Parser.Limits.MaxTableCells.");
        if (ast.LinkDefinitions.Count >= limits.MaxLinkReferenceDefinitions)
            warnings.Add($"The Markdown has the parser's maximum of {limits.MaxLinkReferenceDefinitions.ToString(inv)} link reference definitions (MaxLinkReferenceDefinitions); any further definitions were read as text, and links that use them are text.");
        if (maxDepth >= limits.MaxNestingDepth)
            warnings.Add($"The Markdown nests blocks or emphasis to the parser's MaxNestingDepth ({limits.MaxNestingDepth.ToString(inv)}); markers nested deeper were read as text, and emphasis nested deeper lost its formatting.");
    }

    private static Md.MarkdownNode? NextSibling(Md.MarkdownNode n)
    {
        if (n.Parent is not { } parent) return null;
        var c = parent.Children;
        for (int i = 0; i < c.Count - 1; i++)
            if (ReferenceEquals(c[i], n)) return c[i + 1];
        return null;
    }

    private static string FirstLine(string source, SourceSpan span)
    {
        if (span.Start >= source.Length) return "";
        int end = Math.Min(source.Length, span.Start + span.Length);
        int nl = source.IndexOfAny(new[] { '\n', '\r' }, span.Start, end - span.Start);
        return source.Substring(span.Start, (nl < 0 ? end : nl) - span.Start);
    }

    /// <summary>
    /// The cell count of the widest GFM delimiter row (<c>| --- | :-: |</c>) on a paragraph's second or later line, or 0.
    /// Container markers (<c>&gt;</c>) and indentation at the start of a line are skipped.
    /// </summary>
    private static int WidestDelimiterRow(string source, SourceSpan span)
    {
        int start = Math.Min(span.Start, source.Length), end = Math.Min(source.Length, span.Start + span.Length);
        int widest = 0;
        bool first = true;
        int i = start;
        while (i < end)
        {
            int lineEnd = i;
            while (lineEnd < end && source[lineEnd] is not ('\n' or '\r')) lineEnd++;
            if (!first) widest = Math.Max(widest, DelimiterCells(source, i, lineEnd));
            first = false;
            i = lineEnd;
            if (i < end && source[i] == '\r') i++;
            if (i < end && source[i] == '\n') i++;
        }
        return widest;
    }

    private static int DelimiterCells(string s, int i, int end)
    {
        while (i < end && (s[i] is ' ' or '\t' or '>')) i++;
        while (end > i && s[end - 1] is ' ' or '\t') end--;
        if (i >= end) return 0;
        if (s[i] == '|') i++;
        if (end > i && s[end - 1] == '|') end--;
        int cells = 0;
        while (i <= end)
        {
            int cellEnd = i;
            while (cellEnd < end && s[cellEnd] != '|') cellEnd++;
            int a = i, b = cellEnd;
            while (a < b && s[a] is ' ' or '\t') a++;
            while (b > a && s[b - 1] is ' ' or '\t') b--;
            if (a < b && s[a] == ':') a++;
            if (b > a && s[b - 1] == ':') b--;
            if (a >= b) return 0;
            for (int k = a; k < b; k++) if (s[k] != '-') return 0;
            cells++;
            if (cellEnd >= end) break;
            i = cellEnd + 1;
        }
        return cells;
    }
}

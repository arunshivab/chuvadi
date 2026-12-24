using System;
using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Markup.Html
{
    /// <summary>
    /// D-555 (Q3): compares two HTML trees as a parser would see them, for <see cref="HtmlSerializer"/>'s re-read check.
    /// Elements compare by namespace, local name and attributes (in order: namespace, prefix, local name and value);
    /// template elements also by their content; text by its data, with adjacent text nodes taken together and empty ones
    /// left out (HTML has no markup for either, and nothing is lost); comments by data; DOCTYPEs by name and identifiers.
    /// Iterative, so a deep tree can't overflow the stack.
    /// </summary>
    internal static class HtmlTreeComparer
    {
        /// <summary>True when the children of <paramref name="a"/> and <paramref name="b"/> are the same trees.</summary>
        public static bool SameChildren(HtmlNode a, HtmlNode b) => SameLists(Children(a), Children(b));

        /// <summary>True when the two node lists are the same trees.</summary>
        public static bool SameLists(List<HtmlNode> a, List<HtmlNode> b)
        {
            var stack = new Stack<(List<HtmlNode> A, List<HtmlNode> B)>();
            stack.Push((a, b));
            while (stack.Count > 0)
            {
                var (la, lb) = stack.Pop();
                var na = Normalize(la);
                var nb = Normalize(lb);
                if (na.Count != nb.Count) return false;
                for (int i = 0; i < na.Count; i++)
                {
                    var (x, xt) = na[i];
                    var (y, yt) = nb[i];
                    if (xt is not null || yt is not null)
                    {
                        if (xt is null || yt is null || !string.Equals(xt, yt, StringComparison.Ordinal)) return false;
                        continue;
                    }
                    switch (x)
                    {
                        case HtmlElement ex:
                        {
                            if (y is not HtmlElement ey) return false;
                            if (ex.Namespace != ey.Namespace || !string.Equals(ex.LocalName, ey.LocalName, StringComparison.Ordinal)) return false;
                            if (!SameAttributes(ex.Attributes, ey.Attributes)) return false;
                            if ((ex.Content is null) != (ey.Content is null)) return false;
                            if (ex.Content is not null) stack.Push((Children(ex.Content), Children(ey.Content!)));
                            stack.Push((Children(ex), Children(ey)));
                            break;
                        }
                        case HtmlComment cx:
                            if (y is not HtmlComment cy || !string.Equals(cx.Data, cy.Data, StringComparison.Ordinal)) return false;
                            break;
                        case HtmlDocumentType dx:
                            if (y is not HtmlDocumentType dy
                                || !string.Equals(dx.Name, dy.Name, StringComparison.Ordinal)
                                || !string.Equals(dx.PublicId, dy.PublicId, StringComparison.Ordinal)
                                || !string.Equals(dx.SystemId, dy.SystemId, StringComparison.Ordinal)) return false;
                            break;
                        default:
                            // a document or fragment inside a tree (only a tree built in code): compare by kind and children
                            if (x is null || y is null || x.GetType() != y.GetType()) return false;
                            stack.Push((Children(x), Children(y)));
                            break;
                    }
                }
            }
            return true;
        }

        private static bool SameAttributes(HtmlAttributeList a, HtmlAttributeList b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                var p = a[i];
                var q = b[i];
                if (p.Namespace != q.Namespace
                    || !string.Equals(p.Prefix, q.Prefix, StringComparison.Ordinal)
                    || !string.Equals(p.LocalName, q.LocalName, StringComparison.Ordinal)
                    || !string.Equals(p.Value, q.Value, StringComparison.Ordinal)) return false;
            }
            return true;
        }

        /// <summary>The children of a node, in order.</summary>
        public static List<HtmlNode> Children(HtmlNode n)
        {
            var list = new List<HtmlNode>();
            for (var c = n.FirstChild; c is not null; c = c.NextSibling) list.Add(c);
            return list;
        }

        /// <summary>Each entry is a node with null text, or a run of adjacent text nodes (non-empty) with its text.</summary>
        private static List<(HtmlNode? Node, string? Text)> Normalize(List<HtmlNode> list)
        {
            var result = new List<(HtmlNode?, string?)>(list.Count);
            StringBuilder? run = null;
            foreach (var n in list)
            {
                if (n is HtmlText t)
                {
                    run ??= new StringBuilder();
                    run.Append(t.Data);
                    continue;
                }
                if (run is not null)
                {
                    if (run.Length > 0) result.Add((null, run.ToString()));
                    run = null;
                }
                result.Add((n, null));
            }
            if (run is not null && run.Length > 0) result.Add((null, run.ToString()));
            return result;
        }
    }
}

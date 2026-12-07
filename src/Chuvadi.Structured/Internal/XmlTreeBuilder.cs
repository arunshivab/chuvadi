using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace Chuvadi.Structured.Internal;

/// <summary>
/// Builds an <see cref="XDocument"/> from a hardened <see cref="XmlReader"/> with an explicit stack (no recursion),
/// counting depth, nodes and string lengths as it goes. Everything in the document is kept as written: whitespace
/// text, comments, processing instructions, CDATA sections and namespace declarations.
/// <para>An element is attached to its parent only when it ends. <c>XContainer.Add</c> walks the parent chain of the
/// container (a cycle check), so attaching while the parent is itself still detached keeps each add O(1); attaching
/// on the way down made a deep document quadratic (100,000 levels: about a minute). Children keep document order
/// because a child is complete, and attached, before any later sibling is read.</para>
/// </summary>
internal static class XmlTreeBuilder
{
    internal static XmlReaderSettings CreateSettings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        // No DTD is ever processed, so no entity can be declared; this is a second guard only. (0 would mean "no limit".)
        MaxCharactersFromEntities = 1024,
        IgnoreWhitespace = false,
        IgnoreComments = false,
        IgnoreProcessingInstructions = false,
        CheckCharacters = true,
        ConformanceLevel = ConformanceLevel.Document,
        CloseInput = true,
    };

    internal static XDocument Build(string text, StructuredReadLimits limits, CancellationToken ct)
    {
        int? maxDepth = limits.MaxDepth;
        int? maxNodes = limits.MaxNodes;
        int? maxString = limits.MaxStringChars;
        long nodes = 0;

        var doc = new XDocument();
        XContainer current = doc;
        var stack = new Stack<XContainer>();

        using var reader = XmlReader.Create(new StringReader(text), CreateSettings());
        try
        {
            while (reader.Read())
            {
                if ((nodes & 0xFFF) == 0) ct.ThrowIfCancellationRequested();
                switch (reader.NodeType)
                {
                    case XmlNodeType.XmlDeclaration:
                        doc.Declaration = new XDeclaration(
                            reader.GetAttribute("version"), reader.GetAttribute("encoding"), reader.GetAttribute("standalone"));
                        break;

                    case XmlNodeType.Element:
                    {
                        int depth = reader.Depth + 1;
                        if (maxDepth is int md && depth > md)
                            throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxDepth), md, depth);
                        Count(ref nodes, maxNodes);
                        CheckString(reader.LocalName, maxString);
                        var element = new XElement(XName.Get(reader.LocalName, reader.NamespaceURI));
                        bool empty = reader.IsEmptyElement;
                        if (reader.MoveToFirstAttribute())
                        {
                            do
                            {
                                Count(ref nodes, maxNodes);
                                CheckString(reader.LocalName, maxString);
                                CheckString(reader.Value, maxString);
                                XName name = reader.NamespaceURI == XNamespace.Xmlns.NamespaceName
                                    ? (reader.Prefix.Length == 0 ? XName.Get("xmlns") : XNamespace.Xmlns + reader.LocalName)
                                    : XName.Get(reader.LocalName, reader.NamespaceURI);
                                element.Add(new XAttribute(name, reader.Value));
                            }
                            while (reader.MoveToNextAttribute());
                            reader.MoveToElement();
                        }
                        if (empty)
                        {
                            current.Add(element);
                        }
                        else
                        {
                            stack.Push(current);
                            current = element;
                        }
                        break;
                    }

                    case XmlNodeType.EndElement:
                    {
                        XContainer finished = current;
                        current = stack.Pop();
                        current.Add(finished);
                        break;
                    }

                    case XmlNodeType.Text:
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                        Count(ref nodes, maxNodes);
                        CheckString(reader.Value, maxString);
                        current.Add(new XText(reader.Value));
                        break;

                    case XmlNodeType.CDATA:
                        Count(ref nodes, maxNodes);
                        CheckString(reader.Value, maxString);
                        current.Add(new XCData(reader.Value));
                        break;

                    case XmlNodeType.Comment:
                        Count(ref nodes, maxNodes);
                        CheckString(reader.Value, maxString);
                        current.Add(new XComment(reader.Value));
                        break;

                    case XmlNodeType.ProcessingInstruction:
                        Count(ref nodes, maxNodes);
                        CheckString(reader.Name, maxString);
                        CheckString(reader.Value, maxString);
                        current.Add(new XProcessingInstruction(reader.Name, reader.Value));
                        break;

                    case XmlNodeType.DocumentType:
                    case XmlNodeType.EntityReference:
                        // Unreachable with DtdProcessing.Prohibit; refused if it ever happened.
                        throw new StructuredFormatException("The XML has a document type declaration, which is not allowed.");
                }
            }
        }
        catch (XmlException ex)
        {
            int? line = ex.LineNumber > 0 ? ex.LineNumber : null;
            int? pos = ex.LinePosition > 0 ? ex.LinePosition : null;
            string message = ex.Message.Contains("DTD", StringComparison.Ordinal)
                ? "The XML has a document type declaration (DTD), which is not allowed."
                : "The XML is not well-formed: " + ex.Message;
            throw new StructuredFormatException(message, line, pos, ex);
        }
        return doc;
    }

    private static void Count(ref long nodes, int? max)
    {
        nodes++;
        if (max is int m && nodes > m)
            throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxNodes), m, nodes);
    }

    private static void CheckString(string s, int? max)
    {
        if (max is int m && s.Length > m)
            throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxStringChars), m, s.Length);
    }
}

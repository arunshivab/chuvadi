using System.IO;
using System.Threading;
using System.Xml;
using Chuvadi.Internal;
using Chuvadi.Sheets.Model;

namespace Chuvadi.Sheets.Internal;

/// <summary>
/// 2.3.0 (F2, the Sheets side of the Slides review's S4; D-436): counts the elements and attributes of every XML part
/// one load builds into an XLinq tree (styles, theme, drawings, charts, and the sheet extras kept as elements), against
/// <see cref="XlsxReaderOptions.MaxElements"/> and <see cref="XlsxReaderOptions.MaxAttributes"/>. A tree element costs
/// about 64 bytes and an attribute about 80, and the part-size limit alone let a 66 MB styles.xml take 878 MB (one part
/// could reach about 3.4 GB). Parts read in one pass (sheet data, shared strings, comments) keep nothing per element and
/// are not counted. One budget per load (per <see cref="XlsxReader"/>), as the family's MaxElements and MaxAttributes are.
/// </summary>
internal sealed class XmlTreeBudget
{
    private readonly long? _maxElements, _maxAttributes;
    private long _elements, _attributes;

    /// <summary>2.3.0 (D-436, train-base 5 layer 1e): the most attributes on one start tag, counted by the shared
    /// <see cref="BoundedXml"/> scanner on the part's raw text before the XML reader holds the tag. Null: not counted.</summary>
    public int? MaxAttributesPerElement { get; }

    private readonly CancellationToken _ct;

    public XmlTreeBudget(XlsxReaderOptions o, bool countTrees = true)
    {
        _maxElements = countTrees ? o.MaxElements : null;
        _maxAttributes = countTrees ? o.MaxAttributes : null;
        MaxAttributesPerElement = o.MaxAttributesPerElement;
        _ct = o.CancellationToken;
    }

    /// <summary>
    /// Opens an XML reader over a part with Sheets' <paramref name="settings"/>. With
    /// <see cref="MaxAttributesPerElement"/> set (the default), the text first goes through the shared
    /// <see cref="BoundedXml"/> reader, which counts each start tag's attributes on the raw bytes and refuses a part
    /// whose declared encoding is not UTF-8 or UTF-16 (OPC requires one of them); Sheets' settings are applied on top.
    /// The result translates the shared limit error into <see cref="XlsxLimitExceededException"/>.
    /// </summary>
    public XmlReader Open(Stream s, XmlReaderSettings settings, string part)
    {
        XmlReader r;
        if (MaxAttributesPerElement is int perTag)
        {
            // The shared reader prohibits DTDs and skips comments and processing instructions, and keeps whitespace;
            // Sheets' settings only need a wrapping reader on top when they drop whitespace too (each layer costs time
            // per node on the hot row path).
            var bounded = BoundedXml.Create(s, part, null, null, null, perTag, _ct);
            r = settings.IgnoreWhitespace ? XmlReader.Create(bounded, settings) : bounded;
        }
        else
        {
            r = XmlReader.Create(s, settings);
        }
        return new DepthLimitedXmlReader(r, part, null, checkDepth: false);
    }

    /// <summary>As the instance Open, for callers that may have no a load's budget (the option's per-tag cap only).</summary>
    public static XmlReader Open(Stream s, XmlReaderSettings settings, string part, XmlTreeBudget? budget)
        => budget is null ? XmlReader.Create(s, settings) : budget.Open(s, settings, part);

    public void Element(int attributes, string part)
    {
        long e = Interlocked.Increment(ref _elements);
        if (_maxElements is long me && e > me)
            throw new XlsxLimitExceededException(nameof(XlsxReaderOptions.MaxElements), me, e,
                $"the XML parts loaded as trees (styles, theme, drawings, charts, sheet extras) hold more elements; reached in part '{part}'");
        if (attributes == 0) return;
        long a = Interlocked.Add(ref _attributes, attributes);
        if (_maxAttributes is long ma && a > ma)
            throw new XlsxLimitExceededException(nameof(XlsxReaderOptions.MaxAttributes), ma, a,
                $"the XML parts loaded as trees (styles, theme, drawings, charts, sheet extras) hold more attributes; reached in part '{part}'");
    }
}

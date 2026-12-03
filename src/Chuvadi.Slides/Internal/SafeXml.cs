using System;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using Chuvadi.Internal;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// Loads one XML part into an <see cref="XDocument"/> through the shared hardened reader (<see cref="BoundedXml"/>):
/// DTDs prohibited, no resolver, only UTF-8 and UTF-16 accepted, element nesting capped by
/// <see cref="SlidesReadOptions.MaxXmlDepth"/>, every element counted against <see cref="SlidesReadOptions.MaxElements"/>
/// in the load's one budget (shared with the package's manifests), every attribute counted against
/// <see cref="SlidesReadOptions.MaxAttributes"/> in the load's one attribute budget, each start tag's attributes capped
/// by <see cref="SlidesReadOptions.MaxAttributesPerElement"/> on the raw text before the runtime reader holds the tag
/// (both by the shared reader), the part's bytes capped by
/// <see cref="SlidesReadOptions.MaxPartBytes"/>, and cancellation observed on every node. Whitespace is preserved, so
/// text made only of spaces is kept exactly. One part is in memory at a time; the document is dropped once its content
/// is in the model.
/// </summary>
internal static class SafeXml
{
    /// <summary>Loads <paramref name="name"/> from the package; null when the part is missing.</summary>
    public static XDocument? Load(PackageFiles files, string name, ReadContext ctx)
    {
        Stream? s = files.OpenEntry(name, ctx.Options.MaxPartBytes, SlidesLimit.PartBytes);
        if (s is null) return null;
        return Load(s, PackageFiles.Normalize(name), ctx);
    }

    /// <summary>Loads a part from a stream (already bounded by the caller), which it closes.</summary>
    public static XDocument Load(Stream s, string partName, ReadContext ctx)
    {
        try
        {
            using XmlReader reader = BoundedXml.Create(s, partName, ctx.Options.MaxXmlDepth, ctx.Elements, ctx.Attributes,
                ctx.Options.MaxAttributesPerElement, ctx.Cancellation);
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException ex)
        {
            throw ctx.Malformed("Malformed XML in '" + partName + "': " + ex.Message, partName, ex);
        }
        catch (InvalidDataException ex)
        {
            throw ctx.Malformed(ex.Message, partName, ex);
        }
        catch (PackageReadLimitException ex)
        {
            throw SharedPackage.Translate(ex, ctx, SlidesLimit.PartBytes)!;
        }
    }
}

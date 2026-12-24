using System.IO.Compression;
using System.Xml.Linq;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// D-505 (F18): the element census. Earlier tests checked what was read, never what was skipped, which is how content
/// was dropped silently. Here every element in the slide, layout and master parts of the test decks must be on one of
/// two lists:
/// <list type="bullet">
/// <item><see cref="Read"/>: the reader puts it in the model (or it is structure that holds nothing to show);</item>
/// <item><see cref="Reported"/>: the model does not carry it, and loading a deck that has it gives a warning with that
/// <see cref="SlidesWarning.Feature"/>. Its descendants are part of it and are not listed.</item>
/// </list>
/// A deck added to the tests with an element on neither list fails here: decide whether it is read or reported first.
/// </summary>
public class ElementCensusTests
{
    // Structure and content the .pptx reader carries. Names are namespace-prefixed as the decks write them.
    private static readonly HashSet<string> Read = new(StringComparer.Ordinal)
    {
        // PresentationML structure
        "p:sld", "p:sldLayout", "p:sldMaster", "p:cSld", "p:spTree", "p:sp", "p:pic", "p:grpSp", "p:cxnSp", "p:graphicFrame",
        "p:nvSpPr", "p:nvPicPr", "p:nvGrpSpPr", "p:nvCxnSpPr", "p:nvGraphicFramePr", "p:cNvPr", "p:cNvSpPr", "p:cNvPicPr",
        "p:cNvGrpSpPr", "p:cNvCxnSpPr", "p:cNvGraphicFramePr", "p:nvPr", "p:ph", "p:spPr", "p:grpSpPr", "p:txBody",
        "p:blipFill", "p:style", "p:xfrm", "p:bg", "p:bgPr", "p:bgRef", "p:clrMap", "p:clrMapOvr", "p:sldLayoutIdLst",
        "p:sldLayoutId", "p:txStyles", "p:titleStyle", "p:bodyStyle", "p:otherStyle",
        // DrawingML geometry, paint and text
        "a:xfrm", "a:off", "a:ext", "a:chOff", "a:chExt", "a:prstGeom", "a:custGeom", "a:avLst", "a:gd", "a:noFill",
        "a:solidFill", "a:gradFill", "a:pattFill", "a:blipFill", "a:grpFill", "a:srgbClr", "a:schemeClr", "a:sysClr",
        "a:prstClr", "a:scrgbClr", "a:hslClr", "a:alpha", "a:lumMod", "a:lumOff", "a:tint", "a:shade", "a:satMod",
        "a:ln", "a:prstDash", "a:round", "a:bevel", "a:miter", "a:headEnd", "a:tailEnd", "a:blip", "a:srcRect",
        "a:stretch", "a:fillRect", "a:tile", "a:lnRef", "a:fillRef", "a:effectRef", "a:fontRef", "a:masterClrMapping",
        "a:overrideClrMapping", "a:bodyPr", "a:lstStyle", "a:p", "a:pPr", "a:r", "a:rPr", "a:t", "a:br", "a:fld",
        "a:endParaRPr", "a:latin", "a:ea", "a:cs", "a:sym", "a:defRPr", "a:lvl1pPr", "a:lvl2pPr", "a:lvl3pPr",
        "a:buChar", "a:buFont", "a:buAutoNum", "a:buNone", "a:normAutofit", "a:spAutoFit", "a:noAutofit",
        // Picture adjustments (F1): carried in PictureShape.Adjustments, with their colours
        "a:lum", "a:grayscl", "a:biLevel", "a:duotone", "a:clrChange", "a:clrFrom", "a:clrTo", "a:clrRepl",
        // ODF
        "office:document-content", "office:body", "office:presentation", "draw:page", "draw:frame", "draw:text-box",
        "draw:image", "draw:custom-shape", "draw:enhanced-geometry", "text:p", "text:span", "text:s", "text:tab",
        "text:line-break", "office:annotation",
    };

    // Content the model does not carry, and the warning feature that loading it must give.
    private static readonly Dictionary<string, string> Reported = new(StringComparer.Ordinal)
    {
        ["a:effectLst"] = SlidesWarningFeatures.ShapeEffect,
        ["a:effectDag"] = SlidesWarningFeatures.ShapeEffect,
        ["a:scene3d"] = SlidesWarningFeatures.ThreeD,
        ["a:sp3d"] = SlidesWarningFeatures.ThreeD,
        ["p:timing"] = SlidesWarningFeatures.Animation,
        ["p:transition"] = SlidesWarningFeatures.Transition,
        ["dr3d:scene"] = SlidesWarningFeatures.ThreeD,
        ["draw:floating-frame"] = "",   // an UnsupportedShape with a ContentNotDrawn warning (no feature key)
        ["draw:applet"] = "",
        ["text:note"] = SlidesWarningFeatures.Footnote,
    };

    public static IEnumerable<object[]> Decks()
    {
        foreach (string f in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Probes", "D505")).Order(StringComparer.Ordinal))
            if (f.EndsWith(".pptx", StringComparison.Ordinal) || f.EndsWith(".odp", StringComparison.Ordinal))
                yield return new object[] { Path.GetFileName(f) };
        yield return new object[] { "(DeckBuilder default deck)" };
    }

    [Theory]
    [MemberData(nameof(Decks))]
    public void Every_element_is_read_or_reported(string deck)
    {
        byte[] bytes = deck.StartsWith('(')
            ? new DeckBuilder().Slide(DeckBuilder.TextBox(2, DeckBuilder.Para("x"))).Build()
            : File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Probes", "D505", deck));
        var unknown = new SortedSet<string>(StringComparer.Ordinal);
        var reported = new HashSet<string>(StringComparer.Ordinal);
        using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
        {
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                bool slidePart = e.FullName.StartsWith("ppt/slides/", StringComparison.Ordinal) || e.FullName.StartsWith("ppt/slideLayouts/", StringComparison.Ordinal)
                    || e.FullName.StartsWith("ppt/slideMasters/", StringComparison.Ordinal) || e.FullName == "content.xml";
                if (!slidePart || !e.FullName.EndsWith(".xml", StringComparison.Ordinal)) continue;
                using Stream s = e.Open();
                Walk(XDocument.Load(s).Root!, unknown, reported);
            }
        }
        Assert.True(unknown.Count == 0, $"{deck}: elements neither read nor reported: {string.Join(", ", unknown)}");

        using Presentation p = Presentation.Load(new MemoryStream(bytes));
        foreach (string name in reported)
        {
            string feature = Reported[name];
            if (feature.Length == 0)
                Assert.Contains(p.Warnings, w => w.Code == SlidesWarningCode.ContentNotDrawn);
            else if (name != "a:effectLst" || HasEffects(bytes))   // an empty effect list holds nothing to report
                Assert.True(p.Warnings.Any(w => w.Feature == feature), $"{deck}: {name} is present but no '{feature}' warning was given.");
        }
    }

    private static void Walk(XElement e, SortedSet<string> unknown, HashSet<string> reported)
    {
        string name = (e.GetPrefixOfNamespace(e.Name.Namespace) ?? "") + ":" + e.Name.LocalName;
        if (Reported.ContainsKey(name))
        {
            reported.Add(name);
            return;
        }
        if (!Read.Contains(name)) unknown.Add(name);
        foreach (XElement c in e.Elements()) Walk(c, unknown, reported);
    }

    private static bool HasEffects(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry e in zip.Entries)
        {
            if (!e.FullName.StartsWith("ppt/slides/", StringComparison.Ordinal) || !e.FullName.EndsWith(".xml", StringComparison.Ordinal)) continue;
            using Stream s = e.Open();
            if (XDocument.Load(s).Descendants().Any(x => x.Name.LocalName == "effectLst" && x.HasElements)) return true;
        }
        return false;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace Chuvadi.Slides.Internal.Odp;

/// <summary>
/// Reads an OpenDocument presentation (ODF 1.3; 1.0–1.2 files read the same) into the slide model: the package and
/// its manifest (Part 2), content.xml, styles.xml and meta.xml (Part 3). Password-protected files (manifest
/// encryption data) are refused with <see cref="SlidesUnsupportedException"/>.
/// </summary>
internal static class OdpReader
{
    public static Presentation Read(byte[] package, ReadContext ctx)
    {
        ctx.Format = SlidesFormat.Odp;
        var ms = new MemoryStream(package, writable: false);
        ZipFiles zip = ZipFiles.Open(ms, ctx);
        var images = new ZipImageStore(package, ctx.Options);
        try
        {
            return new OdpDeck(zip, ctx, images).Read();
        }
        catch
        {
            images.Dispose();
            throw;
        }
        finally
        {
            zip.Dispose();
        }
    }
}

/// <summary>The state of one .odp load.</summary>
internal sealed class OdpDeck
{
    public ReadContext Ctx { get; }
    public PackageFiles Zip { get; }
    public OdfStyles Styles { get; }
    public ZipImageStore Images { get; }
    public Dictionary<string, int> PageIndex { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> FooterDecls { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> HeaderDecls { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> DateDecls { get; } = new(StringComparer.Ordinal);
    public List<ExternalReference> External { get; } = new();
    public int EmbeddedObjects { get; set; }
    private int _inline;

    public OdpDeck(PackageFiles zip, ReadContext ctx, ZipImageStore images)
    {
        Zip = zip;
        Ctx = ctx;
        Images = images;
        Styles = new OdfStyles(ctx);
    }

    public Presentation Read()
    {
        CheckManifest();
        XDocument content = SafeXml.Load(Zip, "content.xml", Ctx) ?? throw Ctx.Malformed("The package has no content.xml.", "content.xml");
        XDocument? styles = SafeXml.Load(Zip, "styles.xml", Ctx);
        Styles.AddStylesDocument(styles?.Root);
        Styles.AddContentDocument(content.Root);

        XElement? pres = content.Root?.Element(Odf.Office + "body")?.Element(Odf.Office + "presentation")
            ?? throw new SlidesUnsupportedException("The OpenDocument file has no presentation body.", SlidesFormat.Odp);
        foreach (XElement d in pres.Elements(Odf.Presentation + "footer-decl"))
            if (Odf.A(d, Odf.Presentation, "name") is string n) FooterDecls.TryAdd(n, d.Value);
        foreach (XElement d in pres.Elements(Odf.Presentation + "header-decl"))
            if (Odf.A(d, Odf.Presentation, "name") is string n) HeaderDecls.TryAdd(n, d.Value);
        foreach (XElement d in pres.Elements(Odf.Presentation + "date-time-decl"))
            if (Odf.A(d, Odf.Presentation, "name") is string n) DateDecls.TryAdd(n, d.Value);

        var pages = new List<XElement>(pres.Elements(Odf.Draw + "page"));
        if (Ctx.Options.MaxSlides is int max && pages.Count > max) throw Ctx.Limit(SlidesLimit.Slides, pages.Count, max, "content.xml");
        for (int i = 0; i < pages.Count; i++)
            if (Odf.A(pages[i], Odf.Draw, "name") is string n) PageIndex.TryAdd(n, i);

        SlideSize size = Size(pages);
        var slides = new List<Slide>(pages.Count);
        for (int i = 0; i < pages.Count; i++)
        {
            Ctx.ThrowIfCancelled();
            try
            {
                slides.Add(ReadPage(pages[i], i));
            }
            catch (SlidesFormatException ex) when (ex is not SlidesSecurityLimitException and not SlidesUnsupportedException)
            {
                Ctx.Warn(SlidesWarningCode.DamagedSlide, "The slide is damaged and is kept empty: " + ex.Message, i, "content.xml");
                slides.Add(new Slide(i, i + 1, false, null, null, null, Array.Empty<SlideShape>(), null, Array.Empty<SlideComment>(), "content.xml"));
            }
            catch (Geometry.GeometryException ex)
            {
                Ctx.Warn(SlidesWarningCode.DamagedSlide, "The slide is damaged and is kept empty: " + ex.Message, i, "content.xml");
                slides.Add(new Slide(i, i + 1, false, null, null, null, Array.Empty<SlideShape>(), null, Array.Empty<SlideComment>(), "content.xml"));
            }
        }

        return new Presentation(SlidesFormat.Odp, size, 1, slides, Properties(), ActiveContent(), Ctx.Warnings, Images, false);
    }

    /// <summary>ODF 1.3 Part 2 §4.8: a file entry with manifest:encryption-data is encrypted; such files are refused.</summary>
    private void CheckManifest()
    {
        XDocument? man = SafeXml.Load(Zip, "META-INF/manifest.xml", Ctx);
        if (man?.Root is null) return;
        foreach (XElement fe in man.Root.Elements(Odf.Manifest + "file-entry"))
        {
            if (fe.Element(Odf.Manifest + "encryption-data") is not null)
                throw new SlidesUnsupportedException("This OpenDocument presentation is password-protected; password-protected "
                    + "OpenDocument files are not read. Save it without a password to view it.", SlidesFormat.Odp);
        }
    }

    private SlideSize Size(List<XElement> pages)
    {
        string? masterName = pages.Count > 0 ? Odf.A(pages[0], Odf.Draw, "master-page-name") : null;
        XElement? master = null;
        if (masterName is not null) Styles.MasterPages.TryGetValue(masterName, out master);
        if (master is null) foreach (XElement m in Styles.MasterPages.Values) { master = m; break; }
        string? layoutName = Odf.A(master, Odf.Style, "page-layout-name");
        if (layoutName is not null && Styles.PageLayouts.TryGetValue(layoutName, out XElement? pl))
        {
            XElement? props = pl.Element(Odf.Style + "page-layout-properties");
            long w = Odf.Length(props, Odf.Fo, "page-width") ?? 10080000, h = Odf.Length(props, Odf.Fo, "page-height") ?? 7560000;
            return new SlideSize(Math.Max(0, w), Math.Max(0, h), Odf.A(props, Odf.Style, "print-orientation"));
        }
        return new SlideSize(10080000, 7560000, null);   // 28 cm × 21 cm, LibreOffice's default
    }

    private readonly HashSet<XElement> _mastersRead = new();
    private readonly Dictionary<XElement, long> _masterElements = new();

    private long MasterElements(XElement master)
    {
        if (_masterElements.TryGetValue(master, out long n)) return n;
        n = 0;
        foreach (XElement _ in master.DescendantsAndSelf()) n++;
        _masterElements[master] = n;
        return n;
    }

    private Slide ReadPage(XElement page, int index)
    {
        string? masterName = Odf.A(page, Odf.Draw, "master-page-name");
        XElement? master = null;
        if (masterName is not null && !Styles.MasterPages.TryGetValue(masterName, out master))
            Ctx.Warn(SlidesWarningCode.MissingPart, $"The master page '{masterName}' is not defined.", index, "styles.xml");

        List<XElement> pageStyle = Styles.Chain(StyleScope.Content, "drawing-page", Odf.A(page, Odf.Draw, "style-name"));
        List<XElement> masterStyle = Styles.Chain(StyleScope.Styles, "drawing-page", Odf.A(master, Odf.Draw, "style-name"));
        var chains = new[] { pageStyle, masterStyle };
        bool hidden = OdfStyles.Prop(chains, "drawing-page-properties", Odf.Presentation, "visibility") == "hidden"
            || Odf.A(page, Odf.Presentation, "visibility") == "hidden";

        int shapeCount = 0;
        int Count() => ++shapeCount;
        var ctx = new PageContext(index, page, chains);
        var shapes = new List<SlideShape>();
        if (master is not null)
        {
            // A master page's shapes are read for every page that uses it (its page-number fields show each page's
            // number). After the first, each reading walks the master's elements again, so they count again against
            // MaxElements: a file cannot make thousands of pages re-read one large master without limit.
            if (!_mastersRead.Add(master)) Ctx.CountElements(MasterElements(master), "styles.xml");
            var mr = new OdpShapeReader(this, StyleScope.Styles, ShapeOrigin.Master, ctx, Count);
            shapes.AddRange(mr.ReadChildren(master, masterPage: true));
        }
        var sr = new OdpShapeReader(this, StyleScope.Content, ShapeOrigin.Slide, ctx, Count);
        shapes.AddRange(sr.ReadChildren(page, masterPage: false));

        SlideFill? bg = sr.PageFill(pageStyle, StyleScope.Content) ?? sr.PageFill(masterStyle, StyleScope.Styles);

        TextBody? notes = null;
        XElement? notesEl = page.Element(Odf.Presentation + "notes");
        if (notesEl is not null)
        {
            foreach (XElement f in notesEl.Elements(Odf.Draw + "frame"))
            {
                if (Odf.A(f, Odf.Presentation, "class") != "notes") continue;
                TextBody body = sr.FrameText(f);
                if (!body.IsEmpty) notes = body;
                break;
            }
        }

        var comments = new List<SlideComment>();
        foreach (XElement a in page.Elements(Odf.Office + "annotation"))
        {
            var text = new System.Text.StringBuilder();
            foreach (XElement p in a.Elements(Odf.Text + "p"))
            {
                if (text.Length > 0) text.Append('\n');
                text.Append(sr.PlainText(p));
            }
            Ctx.CountText(text.Length, "content.xml");
            string? date = a.Element(Odf.Dc + "date")?.Value;
            DateTimeOffset? created = date is not null && DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset d) ? d : null;
            long? x = Odf.Length(a, Odf.Svg, "x"), y = Odf.Length(a, Odf.Svg, "y");
            comments.Add(new SlideComment(a.Element(Odf.Dc + "creator")?.Value, null, created, text.ToString(),
                x is long xv && y is long yv ? new EmuPoint(xv, yv) : null, false, Array.Empty<SlideComment>()));
        }

        return new Slide(index, index + 1, hidden, Odf.A(page, Odf.Draw, "name"), masterName, bg, shapes, notes, comments, "content.xml");
    }

    /// <summary>A picture by its package path (xlink:href), or a linked picture for an external address.</summary>
    public SlideImage? Image(string? href)
    {
        if (href is null || href.Length == 0) return null;
        if (href.Contains("://", StringComparison.Ordinal) || href.StartsWith("/", StringComparison.Ordinal) || href.StartsWith("..", StringComparison.Ordinal))
        {
            External.Add(new ExternalReference(ExternalReferenceKind.LinkedImage, href, "content.xml"));
            return new SlideImage(null, null, ImageType.Unknown, 0, href);
        }
        string part = href.StartsWith("./", StringComparison.Ordinal) ? href[2..] : href;
        part = Pptx.Opc.Unescape(part);
        if (!Zip.Contains(part)) return null;
        return Images.Get(Zip, part, Ctx);
    }

    /// <summary>A picture stored inline as base64 (office:binary-data), decoded within the picture limit.</summary>
    public SlideImage? InlineImage(string base64)
    {
        long approx = base64.Length * 3L / 4;
        if (Ctx.Options.MaxImageBytes is long max && approx > max) throw Ctx.Limit(SlidesLimit.ImageBytes, approx, max, "content.xml");
        try
        {
            byte[] bytes = Convert.FromBase64String(base64);
            return Images.AddInline("inline:" + (++_inline).ToString(CultureInfo.InvariantCulture), bytes);
        }
        catch (FormatException)
        {
            Ctx.Warn(SlidesWarningCode.DamagedContent, "An inline picture is not valid base64 and was skipped.", null, "content.xml");
            return null;
        }
    }

    private PresentationProperties Properties()
    {
        XDocument? meta;
        try
        {
            meta = SafeXml.Load(Zip, "meta.xml", Ctx);
        }
        catch (SlidesFormatException ex) when (ex is not SlidesSecurityLimitException)
        {
            Ctx.Warn(SlidesWarningCode.PropertySkipped, "The document properties are damaged and were skipped: " + ex.Message, null, "meta.xml");
            return PresentationProperties.Empty;
        }
        XElement? m = meta?.Root?.Element(Odf.Office + "meta");
        if (m is null) return PresentationProperties.Empty;
        string? T(XName n) => m.Element(n)?.Value;
        DateTimeOffset? D(XName n) => T(n) is string s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset d) ? d : null;
        var keywords = new List<string>();
        foreach (XElement k in m.Elements(Odf.Meta + "keyword")) keywords.Add(k.Value);
        return new PresentationProperties(T(Odf.Dc + "title"), T(Odf.Dc + "subject"), T(Odf.Meta + "initial-creator") ?? T(Odf.Dc + "creator"),
            keywords.Count == 0 ? null : string.Join(", ", keywords), T(Odf.Dc + "description"), T(Odf.Dc + "creator"),
            D(Odf.Meta + "creation-date"), D(Odf.Dc + "date"));
    }

    private ActiveContentReport ActiveContent()
    {
        bool macros = false;
        foreach (string n in Zip.Names)
            if (n.StartsWith("Basic/", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Scripts/", StringComparison.OrdinalIgnoreCase)) macros = true;
        return new ActiveContentReport(macros, false, EmbeddedObjects, External);
    }
}

/// <summary>What a page's shapes need from the page: its index, element (for footer and date declarations) and style chains.</summary>
internal sealed record PageContext(int Index, XElement Page, List<XElement>[] StyleChains);

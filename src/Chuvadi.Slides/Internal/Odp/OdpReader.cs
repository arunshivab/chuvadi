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

        IReadOnlyList<CustomShow> shows = Shows(pres);
        var fonts = new List<EmbeddedFont>();
        Fonts(styles?.Root, fonts);
        Fonts(content.Root, fonts);

        return new Presentation(SlidesFormat.Odp, size, 1, slides, Properties(), ActiveContent(), Ctx.Warnings, Images, false) { EmbeddedFonts = fonts, CustomShows = shows };
    }

    private readonly HashSet<string> _fontParts = new(StringComparer.Ordinal);

    /// <summary>Fonts stored in the package: style:font-face with svg:font-face-src/svg:font-face-uri pointing into it
    /// (an address outside the package is reported, never fetched).</summary>
    private void Fonts(XElement? root, List<EmbeddedFont> into)
    {
        XElement? decls = root?.Element(Odf.Office + "font-face-decls");
        if (decls is null) return;
        foreach (XElement f in decls.Elements(Odf.Style + "font-face"))
        {
            string family = (Odf.A(f, Odf.Svg, "font-family") ?? Odf.A(f, Odf.Style, "name") ?? "").Trim('\'', '"');
            bool bold = Odf.A(f, Odf.Svg, "font-weight") is "bold" or "600" or "700" or "800" or "900";
            bool italic = Odf.A(f, Odf.Svg, "font-style") is "italic" or "oblique";
            EmbeddedFontStyle style = bold ? (italic ? EmbeddedFontStyle.BoldItalic : EmbeddedFontStyle.Bold) : italic ? EmbeddedFontStyle.Italic : EmbeddedFontStyle.Regular;
            foreach (XElement uri in f.Elements(Odf.Svg + "font-face-src").Elements(Odf.Svg + "font-face-uri"))
            {
                string? href = Odf.A(uri, Odf.XLink, "href");
                if (href is null || href.Length == 0) continue;
                if (href.Contains(':', StringComparison.Ordinal) || href.StartsWith('/'))
                {
                    External.Add(new ExternalReference(ExternalReferenceKind.Other, href, "content.xml"));
                    continue;
                }
                string part = href.StartsWith("./", StringComparison.Ordinal) ? href[2..] : href;
                if (!Zip.Contains(part))
                {
                    Ctx.Warn(SlidesWarningCode.MissingPart, "An embedded font's file is missing from the package.", null, part);
                    continue;
                }
                if (!_fontParts.Add(part)) continue;
                string? format = uri.Element(Odf.Svg + "font-face-format") is XElement ff ? Odf.A(ff, Odf.Svg, "string") : null;
                into.Add(new EmbeddedFont(Images, part, family, style, format, Math.Max(0, Zip.LengthOf(part))));
            }
        }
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
        // D-505: a transition or an automatic timing on the page is not in the model.
        if (OdfStyles.Prop(chains, "drawing-page-properties", Odf.Presentation, "transition-type") is not null
            || OdfStyles.Prop(chains, "drawing-page-properties", Odf.Presentation, "transition-style") is string ts && ts != "none"
            || OdfStyles.Prop(chains, "drawing-page-properties", Odf.Smil, "type") is not null
            || OdfStyles.Prop(chains, "drawing-page-properties", Odf.Presentation, "duration") is not null)
            Ctx.WarnOnce(SlidesWarningFeatures.Transition, SlidesWarningCode.ContentNotDrawn,
                "Slide transitions and timings are not part of the model.", null, null);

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
            mr.FlushMissingFills();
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
        // ODF's office:annotation, and LibreOffice's officeooo:annotation (http://openoffice.org/2009/office), which it
        // writes for slide comments with the same children (dc:creator, dc:date, text:p; svg:x, svg:y): rev3, audit F-1.
        foreach (XElement a in page.Elements())
            if (a.Name == Odf.Office + "annotation" || a.Name == Odf.OfficeOoo + "annotation")
                comments.Add(sr.Comment(a));
        comments.AddRange(sr.InlineComments);
        sr.FlushMissingFills();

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
        // 1.2.0: ODF 1.3 Part 3 §4.3.2 and §4.3.3, as stored. ODF has no category, company or manager.
        var custom = new List<CustomProperty>();
        foreach (XElement u in m.Elements(Odf.Meta + "user-defined"))
        {
            if (!CustomProps.Room(custom, Ctx, "meta.xml")) break;
            custom.Add(CustomProps.FromOdf(u, Odf.Meta, Ctx, "meta.xml"));
        }
        return new PresentationProperties(T(Odf.Dc + "title"), T(Odf.Dc + "subject"), T(Odf.Meta + "initial-creator") ?? T(Odf.Dc + "creator"),
            keywords.Count == 0 ? null : string.Join(", ", keywords), T(Odf.Dc + "description"), T(Odf.Dc + "creator"),
            D(Odf.Meta + "creation-date"), D(Odf.Dc + "date"))
        {
            Language = T(Odf.Dc + "language"),
            LastPrinted = D(Odf.Meta + "print-date"),
            Revision = T(Odf.Meta + "editing-cycles"),
            Application = T(Odf.Meta + "generator"),
            Template = (string?)m.Element(Odf.Meta + "template")?.Attribute(Odf.XLink + "href"),
            Custom = custom,
        };
    }

    /// <summary>
    /// 1.2.0: custom shows (ODF 1.3 Part 3 §10.9.3.8 presentation:show; §19.408 presentation:pages is a
    /// list of draw:name values separated by U+002C, played in that order, repeats allowed). A name that is not a page is
    /// reported and left out. ODF 1.3 has no sections.
    /// </summary>
    private IReadOnlyList<CustomShow> Shows(XElement pres)
    {
        var shows = new List<CustomShow>();
        foreach (XElement settings in pres.Elements(Odf.Presentation + "settings"))
            foreach (XElement show in settings.Elements(Odf.Presentation + "show"))
            {
                if (Ctx.Options.MaxCustomShows is int max && shows.Count >= max)
                {
                    Ctx.WarnOnce(SlidesWarningFeatures.CustomShow, SlidesWarningCode.ContentNotDrawn,
                        $"More than {max} {Plural.Noun(max, "custom show", "custom shows")}; the rest are not kept (SlidesReadOptions.MaxCustomShows).", null, "content.xml", "limit");
                    return shows;
                }
                var idx = new List<int>();
                string pages = Odf.A(show, Odf.Presentation, "pages") ?? "";
                if (pages.Length > 0)
                    foreach (string name in pages.Split(','))
                    {
                        if (PageIndex.TryGetValue(name, out int i)) idx.Add(i);
                        else Ctx.WarnOnce(SlidesWarningFeatures.CustomShow, SlidesWarningCode.UnresolvedReference,
                            "A custom show names a page that is not in the presentation; it is left out of the show.", null, "content.xml", name);
                    }
                shows.Add(new CustomShow(Odf.A(show, Odf.Presentation, "name") ?? "", null, idx));
            }
        return shows;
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

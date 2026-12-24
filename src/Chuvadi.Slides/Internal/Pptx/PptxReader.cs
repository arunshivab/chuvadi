using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace Chuvadi.Slides.Internal.Pptx;

/// <summary>Reads a .pptx package (ECMA-376 Part 1 §19, PresentationML) into a <see cref="Presentation"/>.</summary>
internal static class PptxReader
{
    public static Presentation Read(byte[] package, ReadContext ctx, bool wasEncrypted)
    {
        ctx.Format = SlidesFormat.Pptx;
        var ms = new MemoryStream(package, writable: false);
        OpcFiles zip = OpcFiles.Open(ms, ctx);
        var images = new ZipImageStore(package, ctx.Options);
        try
        {
            var deck = new PptxDeck(new Opc(zip, ctx), ctx, images);
            Presentation p = deck.Read(wasEncrypted);
            return p;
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

/// <summary>The state of one .pptx load: the package, the masters and layouts read so far, and the deck-wide
/// collections (slide index by part, table styles, external references).</summary>
internal sealed class PptxDeck
{
    public ReadContext Ctx { get; }
    public Opc Opc { get; }
    public XElement? DefaultTextStyle { get; private set; }

    private readonly ZipImageStore _images;
    private readonly Dictionary<string, MasterInfo> _masters = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, LayoutInfo> _layouts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _slideIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Theme> _themes = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The master's and layout's shapes, built once per layout and colour map and shared by the slides that
    /// use them (key: layout part and colour map). See <see cref="Inherited"/>.</summary>
    private readonly Dictionary<string, (IReadOnlyList<SlideShape> Shapes, int Count)> _inherited = new(StringComparer.Ordinal);
    /// <summary>The layouts whose shapes have been built at least once (for the re-read budget).</summary>
    private readonly HashSet<string> _layoutsBuilt = new(StringComparer.Ordinal);
    /// <summary>The number of XML elements in a part's shape tree, counted once.</summary>
    private readonly Dictionary<XElement, long> _treeElements = new();
    private Dictionary<string, XElement>? _tableStyles;
    private string _presPart = "ppt/presentation.xml";
    private int _embedded;
    private Dictionary<string, (string? Name, string? Initials)>? _legacyAuthors, _modernAuthors;

    public PptxDeck(Opc opc, ReadContext ctx, ZipImageStore images)
    {
        Opc = opc;
        Ctx = ctx;
        _images = images;
    }

    public Presentation Read(bool wasEncrypted)
    {
        Rel? main = Opc.RelOfKind("", "officeDocument");
        if (main?.Part is not null) _presPart = main.Part;
        XDocument pres = SafeXml.Load(Opc.Zip, _presPart, Ctx)
            ?? throw Ctx.Malformed("The package has no presentation part (" + _presPart + ").", _presPart);
        XElement root = pres.Root ?? throw Ctx.Malformed("The presentation part is empty.", _presPart);
        if (root.Name.LocalName != "presentation")
            throw new SlidesUnsupportedException("The package's main part is not a presentation.", SlidesFormat.Pptx);

        XElement? sz = X.Kid(root, "sldSz");
        var size = new SlideSize(Math.Max(0, X.Emu(sz, "cx") ?? 9144000), Math.Max(0, X.Emu(sz, "cy") ?? 6858000), X.A(sz, "type"));
        int first = (int)Ctx.InRange(X.Int(root, "firstSlideNum") ?? 1, 0, 9999, "The first slide number (firstSlideNum)", null, "ppt/presentation.xml");
        DefaultTextStyle = X.Kid(root, "defaultTextStyle");
        DeckLevel(root);
        List<EmbeddedFont> fonts = EmbeddedFonts(root);

        var slideParts = new List<(string Part, bool Ok)>();
        foreach (XElement id in X.KidsNamed(X.Kid(root, "sldIdLst"), "sldId"))
        {
            Rel? r = Opc.Rel(_presPart, X.R(id, "id"));
            slideParts.Add(r?.Part is string part && Opc.Zip.Contains(part) ? (part, true) : (r?.Part ?? "(missing)", false));
            if (Ctx.Options.MaxSlides is int max && slideParts.Count > max)
                throw Ctx.Limit(SlidesLimit.Slides, slideParts.Count, max, _presPart);
        }
        for (int i = 0; i < slideParts.Count; i++) _slideIndex.TryAdd(slideParts[i].Part, i);
        var slideIds = new Dictionary<string, int>(StringComparer.Ordinal);
        int n = 0;
        foreach (XElement id in X.KidsNamed(X.Kid(root, "sldIdLst"), "sldId"))
            if (X.A(id, "id") is string sid) slideIds.TryAdd(sid, n++); else n++;
        (IReadOnlyList<SlideSection> sections, IReadOnlyList<CustomShow> shows) = SectionsAndShows(root, slideIds);

        var slides = new List<Slide>(slideParts.Count);
        for (int i = 0; i < slideParts.Count; i++)
        {
            Ctx.ThrowIfCancelled();
            (string part, bool ok) = slideParts[i];
            if (!ok)
            {
                Ctx.Warn(SlidesWarningCode.MissingPart, "A slide's part is missing; an empty slide is kept in its place.", i, part);
                slides.Add(EmptySlide(i, first, part));
                continue;
            }
            try
            {
                slides.Add(ReadSlide(part, i, first));
            }
            catch (SlidesFormatException ex) when (ex is not SlidesSecurityLimitException and not SlidesPasswordRequiredException
                and not SlidesUnsupportedException)
            {
                Ctx.Warn(SlidesWarningCode.DamagedSlide, "The slide is damaged and is kept empty: " + ex.Message, i, part);
                slides.Add(EmptySlide(i, first, part));
            }
        }

        return new Presentation(SlidesFormat.Pptx, size, first, slides, Properties(), ActiveContent(), Ctx.Warnings, _images, wasEncrypted)
        {
            EmbeddedFonts = fonts,
            Sections = sections,
            CustomShows = shows,
        };
    }

    /// <summary>
    /// 1.2.0: sections ([MS-PPTX] §2.2.5: the presentation's ext with uri
    /// {521415D9-36F7-43E2-AB2F-B90AF26B5E84} holds p14:sectionLst, §2.3.1.25; a section's p14:sldIdLst lists slide ids)
    /// and custom shows (ECMA-376 §19.2.1.6 custShow: name, id, and p:sldLst of slide relationships). References that do
    /// not resolve to a slide are reported and left out; the rest keep their stored order, repeats included.
    /// </summary>
    private (IReadOnlyList<SlideSection>, IReadOnlyList<CustomShow>) SectionsAndShows(XElement root, Dictionary<string, int> slideIds)
    {
        var sections = new List<SlideSection>();
        foreach (XElement ext in X.KidsNamed(X.Kid(root, "extLst"), "ext"))
        {
            if (!string.Equals(X.A(ext, "uri"), "{521415D9-36F7-43E2-AB2F-B90AF26B5E84}", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (XElement list in ext.Elements())
            {
                if (list.Name.LocalName != "sectionLst") continue;
                foreach (XElement sec in list.Elements())
                {
                    if (sec.Name.LocalName != "section") continue;
                    if (Ctx.Options.MaxSections is int max && sections.Count >= max)
                    {
                        Ctx.WarnOnce(SlidesWarningFeatures.Section, SlidesWarningCode.ContentNotDrawn,
                            $"More than {max} {Plural.Noun(max, "section", "sections")}; the rest are not kept (SlidesReadOptions.MaxSections).", null, _presPart, "limit");
                        break;
                    }
                    var idx = new List<int>();
                    foreach (XElement l in sec.Elements())
                        if (l.Name.LocalName == "sldIdLst")
                            foreach (XElement sid in l.Elements())
                            {
                                if (sid.Name.LocalName != "sldId") continue;
                                if (X.A(sid, "id") is string v && slideIds.TryGetValue(v, out int i)) idx.Add(i);
                                else Ctx.WarnOnce(SlidesWarningFeatures.Section, SlidesWarningCode.UnresolvedReference,
                                    "A section lists a slide that is not in the presentation; it is left out of the section.", null, _presPart, X.A(sid, "id"));
                            }
                    sections.Add(new SlideSection(X.A(sec, "name") ?? "", X.A(sec, "id"), idx));
                }
            }
        }
        var shows = new List<CustomShow>();
        foreach (XElement show in X.KidsNamed(X.Kid(root, "custShowLst"), "custShow"))
        {
            if (Ctx.Options.MaxCustomShows is int max && shows.Count >= max)
            {
                Ctx.WarnOnce(SlidesWarningFeatures.CustomShow, SlidesWarningCode.ContentNotDrawn,
                    $"More than {max} {Plural.Noun(max, "custom show", "custom shows")}; the rest are not kept (SlidesReadOptions.MaxCustomShows).", null, _presPart, "limit");
                break;
            }
            var idx = new List<int>();
            foreach (XElement sld in X.KidsNamed(X.Kid(show, "sldLst"), "sld"))
            {
                if (Opc.Rel(_presPart, X.R(sld, "id"))?.Part is string part && _slideIndex.TryGetValue(part, out int i)) idx.Add(i);
                else Ctx.WarnOnce(SlidesWarningFeatures.CustomShow, SlidesWarningCode.UnresolvedReference,
                    "A custom show lists a slide that is not in the presentation; it is left out of the show.", null, _presPart, X.R(sld, "id"));
            }
            shows.Add(new CustomShow(X.A(show, "name") ?? "", X.A(show, "id"), idx));
        }
        return (sections, shows);
    }

    private static Slide EmptySlide(int i, int first, string part)
        => new(i, first + i, false, null, null, null, Array.Empty<SlideShape>(), null, Array.Empty<SlideComment>(), part);

    // ---- Masters, layouts, themes ------------------------------------------------------------------------------

    private static readonly MasterInfo NoMaster = new()
    {
        Part = "",
        Theme = Theme.Empty,
        ColorMap = PaintScope.DefaultColorMap,
    };

    private MasterInfo Master(string? part)
    {
        if (part is null) return NoMaster;
        if (_masters.TryGetValue(part, out MasterInfo? m)) return m;
        XDocument? doc = SafeXml.Load(Opc.Zip, part, Ctx);
        if (doc?.Root is null)
        {
            Ctx.Warn(SlidesWarningCode.MissingPart, "A slide master is missing.", null, part);
            _masters[part] = NoMaster;
            return NoMaster;
        }
        XElement root = doc.Root;
        XElement? cSld = X.Kid(root, "cSld");
        XElement? tx = X.Kid(root, "txStyles");
        m = new MasterInfo
        {
            Part = part,
            Theme = ThemeOf(part),
            ColorMap = PaintScope.ReadColorMap(X.Kid(root, "clrMap"), PaintScope.DefaultColorMap),
            TitleStyle = X.Kid(tx, "titleStyle"),
            BodyStyle = X.Kid(tx, "bodyStyle"),
            OtherStyle = X.Kid(tx, "otherStyle"),
            Background = X.Kid(cSld, "bg"),
            ShapeTree = X.Kid(cSld, "spTree"),
        };
        m.Placeholders.AddRange(LayoutInfo.ReadPlaceholders(m.ShapeTree));
        _masters[part] = m;
        return m;
    }

    private Theme ThemeOf(string part)
    {
        Rel? r = Opc.RelOfKind(part, "theme");
        if (r?.Part is null) return Theme.Empty;
        if (_themes.TryGetValue(r.Part, out Theme? t)) return t;
        t = Theme.Read(SafeXml.Load(Opc.Zip, r.Part, Ctx));
        _themes[r.Part] = t;
        return t;
    }

    private LayoutInfo? Layout(string? part, int slide)
    {
        if (part is null) return null;
        if (_layouts.TryGetValue(part, out LayoutInfo? l)) return l;
        XDocument? doc = SafeXml.Load(Opc.Zip, part, Ctx);
        if (doc?.Root is null)
        {
            Ctx.Warn(SlidesWarningCode.MissingPart, "A slide layout is missing.", slide, part);
            return null;
        }
        XElement root = doc.Root;
        XElement? cSld = X.Kid(root, "cSld");
        Rel? mr = Opc.RelOfKind(part, "slideMaster");
        l = new LayoutInfo
        {
            Part = part,
            Master = Master(mr?.Part),
            Name = X.A(cSld, "name"),
            ColorMapOverride = X.Kid(X.Kid(root, "clrMapOvr"), "overrideClrMapping"),
            Background = X.Kid(cSld, "bg"),
            ShapeTree = X.Kid(cSld, "spTree"),
            ShowMasterShapes = X.Bool(root, "showMasterSp") ?? true,
        };
        l.Placeholders.AddRange(LayoutInfo.ReadPlaceholders(l.ShapeTree));
        _layouts[part] = l;
        return l;
    }

    /// <summary>The paint scope for a part: the theme and colour map of the slide being read, with the part's own
    /// relationships for pictures.</summary>
    public PaintScope Scope(string part, PaintScope basis) => new()
    {
        Theme = basis.Theme,
        ColorMap = basis.ColorMap,
        Ctx = Ctx,
        Part = part,
        SlideIndex = basis.SlideIndex,
        Image = (id, linked) => Image(part, id, linked),
    };

    private SlideImage? Image(string part, string? relId, bool linked)
    {
        Rel? r = Opc.Rel(part, relId);
        if (r is null) return null;
        if (r.External || linked)
            return new SlideImage(null, null, ImageType.Unknown, 0, r.Target);
        if (r.Part is null || !Opc.Zip.Contains(r.Part)) return null;
        return _images.Get(Opc.Zip, r.Part, Ctx);
    }

    // ---- Slides -----------------------------------------------------------------------------------------------

    /// <summary>D-505: presentation-level content the model does not carry is reported once: sections (the PowerPoint
    /// 2010 extension p14:sectionLst), custom shows and the handout master.</summary>
    private void DeckLevel(XElement root)
    {
        if (X.Kid(root, "handoutMasterIdLst") is XElement hm && hm.HasElements)
            Ctx.WarnOnce(SlidesWarningFeatures.HandoutOrNotesPage, SlidesWarningCode.ContentNotDrawn,
                "The handout master is not part of the model.", null, _presPart);
    }

    /// <summary>p:embeddedFontLst (ECMA-376 Part 1 §19.2.1.9 and §19.2.1.10): each family's regular, bold, italic and bold
    /// italic faces, by relationship, with the content type the package declares. D-505: they were not read.</summary>
    private List<EmbeddedFont> EmbeddedFonts(XElement root)
    {
        var list = new List<EmbeddedFont>();
        foreach (XElement ef in X.KidsNamed(X.Kid(root, "embeddedFontLst"), "embeddedFont"))
        {
            string typeface = X.A(X.Kid(ef, "font"), "typeface") ?? "";
            foreach ((string name, EmbeddedFontStyle style) in new[] { ("regular", EmbeddedFontStyle.Regular), ("bold", EmbeddedFontStyle.Bold),
                ("italic", EmbeddedFontStyle.Italic), ("boldItalic", EmbeddedFontStyle.BoldItalic) })
            {
                if (X.Kid(ef, name) is not XElement face) continue;
                Rel? r = Opc.Rel(_presPart, X.R(face, "id"));
                if (r?.Part is not string fp || !Opc.Zip.Contains(fp))
                {
                    Ctx.Warn(SlidesWarningCode.MissingPart, "An embedded font's part is missing.", null, r?.Part ?? _presPart);
                    continue;
                }
                list.Add(new EmbeddedFont(_images, PackageFiles.Normalize(fp), typeface, style, Opc.ContentType(fp), Math.Max(0, Opc.Zip.LengthOf(fp))));
            }
        }
        return list;
    }

    private Slide ReadSlide(string part, int index, int first)
    {
        XDocument doc = SafeXml.Load(Opc.Zip, part, Ctx) ?? throw Ctx.Malformed("The slide part is missing.", part);
        XElement root = doc.Root ?? throw Ctx.Malformed("The slide part is empty.", part);
        // D-505: transitions, timings and animations are not in the model; reported once per load.
        if (X.Kid(root, "transition") is not null)
            Ctx.WarnOnce(SlidesWarningFeatures.Transition, SlidesWarningCode.ContentNotDrawn, "Slide transitions and timings are not part of the model.", null, null);
        if (X.Kid(root, "timing") is XElement timing && timing.HasElements)
            Ctx.WarnOnce(SlidesWarningFeatures.Animation, SlidesWarningCode.ContentNotDrawn,
                "Animations are not part of the model; each slide is shown as it is before any animation runs.", null, null);
        XElement? cSld = X.Kid(root, "cSld");
        LayoutInfo? layout = Layout(Opc.RelOfKind(part, "slideLayout")?.Part, index);
        if (layout is null && Opc.RelOfKind(part, "slideLayout") is null)
            Ctx.Warn(SlidesWarningCode.MissingPart, "The slide has no layout; it is shown without inherited formatting.", index, part);
        MasterInfo master = layout?.Master ?? NoMaster;

        IReadOnlyDictionary<string, string> map = PaintScope.ReadColorMap(layout?.ColorMapOverride, master.ColorMap);
        map = PaintScope.ReadColorMap(X.Kid(X.Kid(root, "clrMapOvr"), "overrideClrMapping"), map);
        var basis = new PaintScope { Theme = master.Theme, ColorMap = map, Ctx = Ctx, Part = part, SlideIndex = index, Image = (_, _) => null };

        int shapeCount = 0;
        int Count() => ++shapeCount;
        var shapes = new List<SlideShape>();
        bool showMaster = X.Bool(root, "showMasterSp") ?? true;
        if (showMaster && layout is not null)
        {
            (IReadOnlyList<SlideShape> inherited, int inheritedCount) = Inherited(layout, master, map);
            shapeCount = inheritedCount;
            if (Ctx.Options.MaxShapesPerSlide is int maxShapes && shapeCount > maxShapes)
                throw Ctx.Limit(SlidesLimit.ShapesPerSlide, shapeCount, maxShapes, part);
            shapes.AddRange(inherited);
        }
        PaintScope slideScope = Scope(part, basis);
        var sr = new ShapeReader(this, part, index, ShapeOrigin.Slide, layout, master, slideScope, Count);
        shapes.AddRange(sr.ReadTree(X.Kid(cSld, "spTree"), skipPlaceholders: false, Placement.Slide, null));

        SlideFill? bg = Background(X.Kid(cSld, "bg"), slideScope, sr)
            ?? (layout is null ? null : Background(layout.Background, Scope(layout.Part, basis), sr))
            ?? Background(master.Background, Scope(master.Part, basis), sr);

        TextBody? notes = Notes(part, index, basis);
        IReadOnlyList<SlideComment> comments = Comments(part, index, basis);
        string? name = X.A(cSld, "name");
        return new Slide(index, first + index, (X.Bool(root, "show") ?? true) == false, string.IsNullOrEmpty(name) ? null : name,
            layout?.Name, bg, shapes, notes, comments, part);
    }

    /// <summary>
    /// The master's shapes (when the layout shows them) and the layout's own, not placeholders, for a colour map. They
    /// are the same for every slide with this layout and colour map, so they are built once and the slides share the
    /// (read-only) shapes: a deck of many slides does not rebuild them, or hold them, once per slide. Warnings from
    /// building them name the master or layout part and no slide. Each slide still counts them against
    /// <see cref="SlidesReadOptions.MaxShapesPerSlide"/>. Building them again for another colour map (a slide's own
    /// clrMapOvr) re-reads the two trees, so it counts their elements again against
    /// <see cref="SlidesReadOptions.MaxElements"/>: a file cannot make every slide rebuild them without limit.
    /// </summary>
    private (IReadOnlyList<SlideShape> Shapes, int Count) Inherited(LayoutInfo layout, MasterInfo master, IReadOnlyDictionary<string, string> map)
    {
        var key = new StringBuilder(layout.Part);
        foreach (KeyValuePair<string, string> kv in map.OrderBy(k => k.Key, StringComparer.Ordinal))
            key.Append('\n').Append(kv.Key).Append('=').Append(kv.Value);
        string k = key.ToString();
        if (_inherited.TryGetValue(k, out var hit)) return hit;

        bool masterShown = layout.ShowMasterShapes && master.ShapeTree is not null;
        if (!_layoutsBuilt.Add(layout.Part))
        {
            long again = TreeElements(layout.ShapeTree) + (masterShown ? TreeElements(master.ShapeTree) : 0);
            Ctx.CountElements(again, layout.Part);
        }
        var basis = new PaintScope { Theme = master.Theme, ColorMap = map, Ctx = Ctx, Part = layout.Part, SlideIndex = null, Image = (_, _) => null };
        int n = 0;
        int Count() => ++n;
        var list = new List<SlideShape>();
        if (masterShown)
        {
            var mr = new ShapeReader(this, master.Part, null, ShapeOrigin.Master, layout, master, Scope(master.Part, basis), Count);
            list.AddRange(mr.ReadTree(master.ShapeTree, skipPlaceholders: true, Placement.Slide, null));
        }
        var lr = new ShapeReader(this, layout.Part, null, ShapeOrigin.Layout, layout, master, Scope(layout.Part, basis), Count);
        list.AddRange(lr.ReadTree(layout.ShapeTree, skipPlaceholders: true, Placement.Slide, null));
        var built = ((IReadOnlyList<SlideShape>)list.AsReadOnly(), n);
        _inherited[k] = built;
        return built;
    }

    private long TreeElements(XElement? tree)
    {
        if (tree is null) return 0;
        if (_treeElements.TryGetValue(tree, out long n)) return n;
        n = 0;
        foreach (XElement _ in tree.DescendantsAndSelf()) n++;
        _treeElements[tree] = n;
        return n;
    }

    private static SlideFill? Background(XElement? bg, PaintScope scope, ShapeReader sr)
    {
        if (bg is null) return null;
        if (X.Kid(bg, "bgPr") is XElement pr) return Paint.FillIn(pr, scope);
        if (X.Kid(bg, "bgRef") is XElement r) return sr.StyleFill(r, scope);
        return null;
    }

    private TextBody? Notes(string slidePart, int index, PaintScope basis)
    {
        Rel? r = Opc.RelOfKind(slidePart, "notesSlide");
        if (r?.Part is null || !Opc.Zip.Contains(r.Part)) return null;
        XDocument? doc;
        try
        {
            doc = SafeXml.Load(Opc.Zip, r.Part, Ctx);
        }
        catch (SlidesFormatException ex) when (ex is not SlidesSecurityLimitException)
        {
            Ctx.Warn(SlidesWarningCode.DamagedContent, "The notes page is damaged and was skipped: " + ex.Message, index, r.Part);
            return null;
        }
        XElement? tree = X.Path(doc?.Root, "cSld", "spTree");
        foreach (XElement sp in X.KidsNamed(tree, "sp"))
        {
            XElement? ph = LayoutInfo.PlaceholderOf(sp);
            if (ph is null || X.A(ph, "type") != "body") continue;
            var reader = new TextReader(Scope(r.Part, basis), link => Hyperlink(link, r.Part));
            var src = new TextSources();
            src.ListStyles.Add(DefaultTextStyle);
            TextBody body = reader.Read(X.Kid(sp, "txBody"), src);
            return body.IsEmpty ? null : body;
        }
        return null;
    }

    // ---- Comments ---------------------------------------------------------------------------------------------

    private IReadOnlyList<SlideComment> Comments(string slidePart, int index, PaintScope basis)
    {
        var list = new List<SlideComment>();
        foreach (Rel r in Opc.RelsOf(slidePart))
        {
            if (!string.Equals(r.Kind, "comments", StringComparison.OrdinalIgnoreCase) || r.Part is null) continue;
            XDocument? doc;
            try
            {
                doc = SafeXml.Load(Opc.Zip, r.Part, Ctx);
            }
            catch (SlidesFormatException ex) when (ex is not SlidesSecurityLimitException)
            {
                Ctx.Warn(SlidesWarningCode.DamagedContent, "A comments part is damaged and was skipped: " + ex.Message, index, r.Part);
                continue;
            }
            if (doc?.Root is null) continue;
            foreach (XElement cm in X.KidsNamed(doc.Root, "cm"))
            {
                SlideComment? c = X.Kid(cm, "txBody") is not null ? Modern(cm, r.Part, basis) : Legacy(cm);
                if (c is not null) list.Add(c);
            }
        }
        return list;
    }

    private SlideComment Legacy(XElement cm)
    {
        _legacyAuthors ??= Authors("commentAuthors", "cmAuthor");
        string? aid = X.A(cm, "authorId");
        (string? name, string? initials) = aid is not null && _legacyAuthors.TryGetValue(aid, out var a) ? a : (null, null);
        string text = X.Kid(cm, "text")?.Value ?? "";
        Ctx.CountText(text.Length, null);
        XElement? pos = X.Kid(cm, "pos");
        EmuPoint? at = pos is null ? null : new EmuPoint(X.Emu(pos, "x") ?? 0, X.Emu(pos, "y") ?? 0);
        return new SlideComment(name, initials, Date(X.A(cm, "dt")), text, at, false, Array.Empty<SlideComment>());
    }

    private SlideComment Modern(XElement cm, string part, PaintScope basis)
    {
        _modernAuthors ??= Authors("authors", "author");
        string? aid = X.A(cm, "authorId");
        (string? name, string? initials) = aid is not null && _modernAuthors.TryGetValue(aid, out var a) ? a : (null, null);
        var reader = new TextReader(Scope(part, basis), _ => null);
        string text = reader.Read(X.Kid(cm, "txBody"), new TextSources()).Text;
        var replies = new List<SlideComment>();
        foreach (XElement rp in X.KidsNamed(X.Kid(cm, "replyLst"), "reply"))
        {
            string? rid = X.A(rp, "authorId");
            (string? rn, string? ri) = rid is not null && _modernAuthors.TryGetValue(rid, out var ra) ? ra : (null, null);
            string rt = reader.Read(X.Kid(rp, "txBody"), new TextSources()).Text;
            replies.Add(new SlideComment(rn, ri, Date(X.A(rp, "created")), rt, null, false, Array.Empty<SlideComment>()));
        }
        XElement? pos = X.Kid(cm, "pos");
        EmuPoint? at = pos is null ? null : new EmuPoint(X.Emu(pos, "x") ?? 0, X.Emu(pos, "y") ?? 0);
        string? status = X.A(cm, "status");
        return new SlideComment(name, initials, Date(X.A(cm, "created")), text, at, status is "resolved" or "closed", replies);
    }

    private Dictionary<string, (string?, string?)> Authors(string kind, string element)
    {
        var d = new Dictionary<string, (string?, string?)>(StringComparer.Ordinal);
        Rel? r = Opc.RelOfKind(_presPart, kind);
        if (r?.Part is null) return d;
        XDocument? doc = SafeXml.Load(Opc.Zip, r.Part, Ctx);
        foreach (XElement a in X.KidsNamed(doc?.Root, element))
            if (X.A(a, "id") is string id) d.TryAdd(id, (X.A(a, "name"), X.A(a, "initials")));
        return d;
    }

    private static DateTimeOffset? Date(string? s)
        => s is not null && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset d) ? d : null;

    // ---- Links, tables, diagrams, media -----------------------------------------------------------------------

    /// <summary>An a:hlinkClick as stored; null when there is none.</summary>
    public SlideHyperlink? Hyperlink(XElement? h, string part)
    {
        if (h is null) return null;
        string? action = X.A(h, "action");
        string? tooltip = X.A(h, "tooltip");
        Rel? r = Opc.Rel(part, X.R(h, "id"));
        if (r is not null && r.External) return new SlideHyperlink(HyperlinkKind.External, r.Target, null, action, tooltip);
        if (r?.Part is not null && _slideIndex.TryGetValue(r.Part, out int idx))
            return new SlideHyperlink(HyperlinkKind.Slide, null, idx, action, tooltip);
        if (action is not null) return new SlideHyperlink(HyperlinkKind.Action, null, null, action, tooltip);
        return r is null ? null : new SlideHyperlink(HyperlinkKind.External, r.Target, null, null, tooltip);
    }

    /// <summary>A table style from ppt/tableStyles.xml by id, or null.</summary>
    public XElement? TableStyle(string id)
    {
        if (_tableStyles is null)
        {
            _tableStyles = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
            Rel? r = Opc.RelOfKind(_presPart, "tableStyles");
            if (r?.Part is not null)
            {
                XDocument? doc = SafeXml.Load(Opc.Zip, r.Part, Ctx);
                foreach (XElement s in X.KidsNamed(doc?.Root, "tblStyle"))
                    if (X.A(s, "styleId") is string sid) _tableStyles.TryAdd(sid.Trim(), s);
            }
        }
        return _tableStyles.TryGetValue(id, out XElement? st) ? st : null;
    }

    /// <summary>
    /// The drawing PowerPoint stores beside a SmartArt diagram ([MS-ODRAWXML]): the data part named by dgm:relIds
    /// r:dm carries dsp:dataModelExt/@relId, the id of the slide's relationship to the drawing part.
    /// </summary>
    public (string Part, XElement Tree)? DiagramDrawing(XElement? relIds, string part)
    {
        Rel? dm = Opc.Rel(part, X.R(relIds, "dm"));
        if (dm?.Part is null) return null;
        XDocument? data = SafeXml.Load(Opc.Zip, dm.Part, Ctx);
        string? drawingId = null;
        if (data?.Root is not null)
            foreach (XElement d in data.Root.Descendants())
                if (d.Name.LocalName == "dataModelExt") { drawingId = X.A(d, "relId"); break; }
        Rel? dr = Opc.Rel(part, drawingId);
        if (dr?.Part is null) return null;
        XDocument? drawing = SafeXml.Load(Opc.Zip, dr.Part, Ctx);
        XElement? tree = X.Kid(drawing?.Root, "spTree");
        return tree is null ? null : (dr.Part, tree);
    }

    public void NoteEmbeddedObject() => _embedded++;

    public void NoteMedia(XElement? nvPr, string part) => _ = (nvPr, part);

    // ---- Properties and active content ------------------------------------------------------------------------

    private PresentationProperties Properties()
    {
        Rel? r = Opc.RelOfKind("", "core-properties");
        string corePart = r?.Part ?? "docProps/core.xml";
        XDocument? doc;
        try
        {
            doc = SafeXml.Load(Opc.Zip, corePart, Ctx);
        }
        catch (SlidesFormatException ex) when (ex is not SlidesSecurityLimitException)
        {
            Ctx.Warn(SlidesWarningCode.PropertySkipped, "The document properties are damaged and were skipped: " + ex.Message, null, corePart);
            return PresentationProperties.Empty;
        }
        if (doc?.Root is null) return PresentationProperties.Empty;
        string? T(string local)
        {
            foreach (XElement e in doc.Root.Elements()) if (e.Name.LocalName == local) return e.Value;
            return null;
        }
        // 1.2.0: the other core properties are carried as stored (ECMA-376 Part 2 core properties).
        PresentationProperties core = new PresentationProperties(T("title"), T("subject"), T("creator"), T("keywords"), T("description"),
            T("lastModifiedBy"), Date(T("created")), Date(T("modified")))
        {
            Category = T("category"),
            ContentStatus = T("contentStatus"),
            Identifier = T("identifier"),
            Version = T("version"),
            Language = T("language"),
            LastPrinted = Date(T("lastPrinted")),
            Revision = T("revision"),
        };
        return OtherProperties(core);
    }

    /// <summary>1.2.0: app.xml's company, manager, hyperlink base, application and template, and the custom
    /// properties (docProps/custom.xml, ECMA-376 Part 1 §22.3), as stored.</summary>
    private PresentationProperties OtherProperties(PresentationProperties core)
    {
        try
        {
            if (Opc.RelOfKind("", "extended-properties")?.Part is string ap && SafeXml.Load(Opc.Zip, ap, Ctx)?.Root is XElement app)
            {
                string? A(string local)
                {
                    foreach (XElement e in app.Elements()) if (e.Name.LocalName == local) return e.Value;
                    return null;
                }
                core = core with { Company = A("Company"), Manager = A("Manager"), HyperlinkBase = A("HyperlinkBase"), Application = A("Application"), Template = A("Template") };
            }
            if (Opc.RelOfKind("", "custom-properties")?.Part is string cp && SafeXml.Load(Opc.Zip, cp, Ctx)?.Root is XElement custom)
            {
                var list = new List<CustomProperty>();
                foreach (XElement e in custom.Elements())
                {
                    if (e.Name.LocalName != "property") continue;
                    if (!CustomProps.Room(list, Ctx, cp)) break;
                    list.Add(CustomProps.FromPptx(e, Ctx, cp));
                }
                core = core with { Custom = list };
            }
        }
        catch (SlidesFormatException ex) when (ex is not SlidesSecurityLimitException)
        {
            Ctx.Warn(SlidesWarningCode.PropertySkipped, "Extended or custom document properties are damaged and were skipped: " + ex.Message, null, null);
        }
        return core;
    }

    private ActiveContentReport ActiveContent()
    {
        bool macros = false, activeX = false;
        int embedded = 0;
        foreach (string n in Opc.Zip.Names)
        {
            if (n.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)) macros = true;
            if (n.StartsWith("ppt/activeX/", StringComparison.OrdinalIgnoreCase)) activeX = true;
            if (n.StartsWith("ppt/embeddings/", StringComparison.OrdinalIgnoreCase)) embedded++;
        }
        var refs = new List<ExternalReference>();
        foreach (string source in Opc.AllRelsSources())
        {
            foreach (Rel r in Opc.RelsOf(source))
            {
                if (!r.External) continue;
                ExternalReferenceKind kind = r.Kind.ToLowerInvariant() switch
                {
                    "hyperlink" => ExternalReferenceKind.Hyperlink,
                    "image" => ExternalReferenceKind.LinkedImage,
                    "oleobject" or "video" or "audio" or "media" or "package" or "externallinkpath" => ExternalReferenceKind.LinkedObject,
                    _ => ExternalReferenceKind.Other,
                };
                refs.Add(new ExternalReference(kind, r.Target, source.Length == 0 ? null : source));
            }
        }
        return new ActiveContentReport(macros, activeX, Math.Max(embedded, _embedded), refs);
    }
}

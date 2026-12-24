using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Chuvadi.Internal.Cfb;
using Chuvadi.Slides.Internal;
using Chuvadi.Slides.Internal.Pptx;

namespace Chuvadi.Slides.Legacy.Internal;

/// <summary>
/// Reads a PowerPoint 97–2003 binary file ([MS-PPT]) into the slide model, through the shared hardened compound-file
/// reader. The current version is found from the Current User stream and the chain of saved edits (UserEditAtom), each
/// with its persist directory; newer edits win. Every offset is checked before use, the edit chain must not loop, and
/// every count has its limit.
/// </summary>
internal static class PptReader
{
    /// <summary>EMU per PowerPoint master unit (576 per inch).</summary>
    public const double EmuPerMasterUnit = 914400.0 / 576;

    public static Presentation Read(byte[] file, string? password, ReadContext ctx)
    {
        ctx.Format = SlidesFormat.Ppt;
        SlidesReadOptions o = ctx.Options;
        var limits = new CfbLimits
        {
            MaxInputBytes = o.MaxInputBytes,
            MaxStreamBytes = o.MaxInputBytes,
            MaxDirectoryEntries = o.MaxRecords is int r ? Math.Max(1, Math.Min(r, 1_048_576)) : null,
            MaxStorageDepth = o.MaxRecordDepth,
        };
        CfbReader cfb;
        try
        {
            cfb = CfbReader.Open(file, limits, ctx.Cancellation);
        }
        catch (CfbFormatException ex)
        {
            throw Map(ex, ctx);
        }
        using (cfb)
        {
            try
            {
                return new PptDeck(cfb, ctx, password).Read();
            }
            catch (CfbFormatException ex)
            {
                throw Map(ex, ctx);
            }
        }
    }

    /// <summary>Compound-file errors at the package boundary (see <see cref="CfbErrors"/>).</summary>
    internal static SlidesFormatException Map(CfbFormatException ex, ReadContext ctx) => CfbErrors.Map(ex, ctx);
}

/// <summary>One entry of a SlideListWithText: its persist atom and the outline texts that follow it.</summary>
internal sealed record SlwtEntry(uint PersistRef, uint SlideId, List<TextBlock> Texts);

/// <summary>A main master: its colour scheme, text styles, shapes, background and placeholders' properties.</summary>
internal sealed class MasterData
{
    public required SlideColor[] Scheme { get; init; }
    public Dictionary<int, List<(Pf Pf, Cf Cf)>> Styles { get; } = new();
    /// <summary>The master's TextMasterStyle9Atom levels by text type (automatic numbering, [MS-PPT] §2.9.37).</summary>
    public Dictionary<int, Pf9?[]> Styles9 { get; } = new();
    public Rec? ShapeTree { get; init; }
    public Rec? Background { get; init; }
    public List<TextBlock> Texts { get; init; } = new();
    public Dictionary<int, Dictionary<int, uint>> PlaceholderProps { get; } = new();
}

/// <summary>What every slide's reading shares: the document stream, fonts, hyperlinks, default styles, slide ids.</summary>
internal sealed class PptContext
{
    public required RecordReader Doc { get; init; }
    public required ReadContext Ctx { get; init; }
    public List<string> Fonts { get; } = new();
    public Dictionary<uint, (string? Target, string? Location)> Links { get; } = new();
    public Dictionary<uint, int> SlideIndexById { get; } = new();
    public Dictionary<int, List<(Pf Pf, Cf Cf)>> DefaultStyles { get; } = new();
    /// <summary>The document's TextMasterStyle9Atom levels by text type, which every master's inherit from.</summary>
    public Dictionary<int, Pf9?[]> DocStyles9 { get; } = new();
    public Pf? DefaultPf { get; set; }
    /// <summary>The pictures (BStore entries, the Pictures stream), set once the document is read.</summary>
    public PptImageStore? Pictures { get; set; }
    /// <summary>Picture bullets ([MS-PPT] §2.9.72 BlipCollection9Container): the zero-based index and the offset of each
    /// BlipEntityAtom's BLIP record in the document stream.</summary>
    public Dictionary<int, (int Offset, int End)> BulletBlips { get; } = new();
    public Cf? DefaultCf { get; set; }
    public List<ExternalReference> External { get; } = new();

    public static readonly SlideColor[] DefaultScheme =
    {
        SlideColor.FromRgb(255, 255, 255, null), SlideColor.FromRgb(0, 0, 0, null), SlideColor.FromRgb(128, 128, 128, null),
        SlideColor.FromRgb(0, 0, 0, null), SlideColor.FromRgb(0, 204, 153, null), SlideColor.FromRgb(51, 51, 204, null),
        SlideColor.FromRgb(204, 204, 255, null), SlideColor.FromRgb(178, 178, 178, null),
    };

    public static readonly string[] SchemeNames =
    {
        "background", "text", "shadow", "titleText", "fill", "accent", "accentHyperlink", "accentFollowedHyperlink",
    };
}

internal sealed class PptDeck
{
    private readonly CfbReader _cfb;
    private readonly ReadContext _ctx;
    private PptContext _pc = null!;
    private RecordReader _doc = null!;
    private readonly Dictionary<uint, int> _persist = new();
    private readonly Dictionary<uint, SlwtEntry> _masterEntries = new();
    private readonly Dictionary<uint, SlwtEntry> _notesEntries = new();
    private readonly Dictionary<uint, MasterData?> _masters = new();
    private int _embedded;
    private bool _macros;
    private readonly string? _password;
    private uint _cryptRef;
    private PptCrypto? _crypto;
    private PptImageStore? _pictures;

    public PptDeck(CfbReader cfb, ReadContext ctx, string? password)
    {
        _cfb = cfb;
        _ctx = ctx;
        _password = password;
    }

    public Presentation Read()
    {
        SlidesReadOptions o = _ctx.Options;
        CfbEntry? docEntry = _cfb.Find("PowerPoint Document");
        if (docEntry is null || !docEntry.IsStream) throw new SlidesUnsupportedException("The compound file has no PowerPoint Document stream.", SlidesFormat.Ppt);
        _doc = new RecordReader(_cfb.ReadAll(docEntry, o.MaxPartBytes, _ctx.Cancellation), _ctx, "PowerPoint Document");
        _pc = new PptContext { Doc = _doc, Ctx = _ctx };

        uint editOffset = CurrentEdit();
        uint docRef = ReadEditChain(editOffset);
        try
        {
            if (_cryptRef != 0) Decrypt();
            return ReadDecrypted(docRef);
        }
        finally
        {
            _crypto?.Dispose();
        }
    }

    /// <summary>
    /// A password-protected file ([MS-PPT] §2.3.7): the CryptSession10Container (in the clear) gives the EncryptionHeader;
    /// the password is checked; every other persist object is decrypted in place.
    /// </summary>
    private void Decrypt()
    {
        if (!_persist.TryGetValue(_cryptRef, out int at))
            throw _ctx.Malformed("The encryption record of a password-protected file is missing.", "PowerPoint Document");
        Rec? r = _doc.At(at, _doc.Data.Length);
        if (r is not Rec cs || cs.Type != RT.CryptSession10Container)
            throw _ctx.Malformed("The encryption record of a password-protected file is damaged.", "PowerPoint Document");
        _crypto = PptCrypto.Open(_doc.Body(cs), _password, _ctx);
        _crypto.DecryptDocument(_doc.Data, _persist, _cryptRef, _ctx);
    }

    private Presentation ReadDecrypted(uint docRef)
    {
        SlidesReadOptions o = _ctx.Options;
        Rec document = Persisted(docRef, RT.Document) ?? throw _ctx.Malformed("The document record is missing.", "PowerPoint Document");

        Rec? atom = _doc.Child(document, RT.DocumentAtom, 1);
        long w = atom is Rec a ? (long)Math.Round(_doc.I32(a, 0) * PptReader.EmuPerMasterUnit) : 9144000;
        long h = atom is Rec a2 ? (long)Math.Round(_doc.I32(a2, 4) * PptReader.EmuPerMasterUnit) : 6858000;
        int first = atom is Rec a3 ? (int)_ctx.InRange(_doc.U16(a3, 32), 0, 9999, "The first slide number", null, "PowerPoint Document") : 1;
        if (first == 0) first = 1;
        Environment(document);
        FontCollection10(document);
        Objects(document);
        _pictures = PictureStore(document);
        _pc.Pictures = _pictures;

        var slides = new List<SlwtEntry>();
        foreach (Rec slwt in _doc.Children(document, 1))
        {
            if (slwt.Type != RT.SlideListWithText) continue;
            List<SlwtEntry> list = Slwt(slwt);
            if (slwt.Instance == 0) slides.AddRange(list);
            else if (slwt.Instance == 1) foreach (SlwtEntry e in list) _masterEntries.TryAdd(e.SlideId, e);
            else if (slwt.Instance == 2) foreach (SlwtEntry e in list) _notesEntries.TryAdd(e.SlideId, e);
        }
        if (o.MaxSlides is int max && slides.Count > max) throw _ctx.Limit(SlidesLimit.Slides, slides.Count, max, "PowerPoint Document");
        OutlineNumbering(document, slides);
        for (int i = 0; i < slides.Count; i++) _pc.SlideIndexById.TryAdd(slides[i].SlideId, i);

        var result = new List<Slide>(slides.Count);
        for (int i = 0; i < slides.Count; i++)
        {
            _ctx.ThrowIfCancelled();
            try
            {
                result.Add(ReadSlide(slides[i], i, first));
            }
            catch (SlidesFormatException ex) when (ex is not SlidesSecurityLimitException and not SlidesUnsupportedException)
            {
                _ctx.Warn(SlidesWarningCode.DamagedSlide, "The slide is damaged and is kept empty: " + ex.Message, i, "PowerPoint Document");
                result.Add(new Slide(i, first + i, false, null, null, null, Array.Empty<SlideShape>(), null, Array.Empty<SlideComment>(), "PowerPoint Document"));
            }
        }

        PresentationProperties props = PresentationProperties.Empty;
        if (_crypto is not null && !_crypto.Info.DocumentPropertiesInClear)
        {
            // [MS-PPT] §2.1.6: the properties are in the Encrypted Summary Info stream, whose layout MS-OFFCRYPTO
            // §2.3.5.4 leaves open in places (build-notes point 15).
            if (_cfb.Find("EncryptedSummary") is not null)
                _ctx.Warn(SlidesWarningCode.ContentNotDrawn, "The document properties of a password-protected file are encrypted and are not read.", null, "EncryptedSummary");
        }
        else if (_cfb.Find("\u0005SummaryInformation") is CfbEntry si && si.IsStream)
            props = PropertySet.Read(_cfb.ReadAll(si, 4L << 20, _ctx.Cancellation), _ctx);
        if ((_crypto is null || _crypto.Info.DocumentPropertiesInClear) && _cfb.Find("\u0005DocumentSummaryInformation") is CfbEntry dsi && dsi.IsStream)
        {
            try
            {
                props = PropertySet.ReadDocumentSummary(_cfb.ReadAll(dsi, 4L << 20, _ctx.Cancellation), _ctx, props);
            }
            catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or OverflowException or DecoderFallbackException)
            {
                _ctx.Warn(SlidesWarningCode.PropertySkipped, "The document summary properties are damaged and were skipped.", null, "\u0005DocumentSummaryInformation");
            }
        }
        bool macros = _macros || _cfb.Find("_VBA_PROJECT_CUR") is not null;
        return new Presentation(SlidesFormat.Ppt, new SlideSize(Math.Max(0, w), Math.Max(0, h), null), first, result, props,
            new ActiveContentReport(macros, false, _embedded, _pc.External), _ctx.Warnings, _pictures, _crypto is not null)
        {
            EmbeddedFonts = _fontBlobs.Select(f => new EmbeddedFont(_pictures, "PowerPoint Document", f.Typeface, f.Style, null, f.Length,
                "font:" + f.Offset.ToString(CultureInfo.InvariantCulture) + ":" + f.Length.ToString(CultureInfo.InvariantCulture)) { IsSubset = f.Subset }).ToArray(),
            CustomShows = NamedShows(document),
        };
    }

    /// <summary>
    /// 1.2.0: named shows ([MS-PPT] §2.6.2 NamedShowsContainer, RT 0x0410 → NamedShowContainer 0x0411 →
    /// §2.6.4 NamedShowNameAtom (RT_CString, PrintableUnicodeString) and §2.6.5 NamedShowSlidesAtom (0x0412: SlideIdRef
    /// values in play order)). A slide id that is not in the presentation is reported and left out; .ppt has no Id.
    /// </summary>
    private IReadOnlyList<CustomShow> NamedShows(Rec document)
    {
        var shows = new List<CustomShow>();
        if (_doc.Child(document, RT.NamedShows, 1) is not Rec all) return shows;
        foreach (Rec ns in _doc.Children(all, 2))
        {
            if (ns.Type != RT.NamedShow) continue;
            if (_ctx.Options.MaxCustomShows is int max && shows.Count >= max)
            {
                _ctx.WarnOnce(SlidesWarningFeatures.CustomShow, SlidesWarningCode.ContentNotDrawn,
                    $"More than {max} {Chuvadi.Slides.Internal.Plural.Noun(max, "custom show", "custom shows")}; the rest are not kept (SlidesReadOptions.MaxCustomShows).", null, "PowerPoint Document", "limit");
                break;
            }
            string name = "";
            var idx = new List<int>();
            foreach (Rec c in _doc.Children(ns, 3))
            {
                if (c.Type == RT.CString)
                {
                    ReadOnlySpan<byte> body = _doc.Body(c);
                    name = Encoding.Unicode.GetString(body[..(body.Length & ~1)]);
                }
                else if (c.Type == RT.NamedShowSlidesAtom)
                    for (int at = 0; at + 4 <= c.Length; at += 4)
                    {
                        uint id = _doc.U32(c, at);
                        if (_pc.SlideIndexById.TryGetValue(id, out int i)) idx.Add(i);
                        else _ctx.WarnOnce(SlidesWarningFeatures.CustomShow, SlidesWarningCode.UnresolvedReference,
                            "A custom show lists a slide that is not in the presentation; it is left out of the show.", null, "PowerPoint Document", id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }
            }
            shows.Add(new CustomShow(name, null, idx));
        }
        return shows;
    }

    // ---- Structure ----------------------------------------------------------------------------------------

    /// <summary>[MS-PPT] §2.3.2 CurrentUserAtom: the offset of the newest UserEditAtom.</summary>
    private uint CurrentEdit()
    {
        CfbEntry? cu = _cfb.Find("Current User");
        if (cu is null) throw _ctx.Malformed("The Current User stream is missing.", "Current User");
        byte[] b = _cfb.ReadAll(cu, 64 * 1024, _ctx.Cancellation);
        var rr = new RecordReader(b, _ctx, "Current User");
        Rec? r = rr.At(0, b.Length);
        if (r is not Rec atom || atom.Type != RT.CurrentUserAtom || atom.Length < 16) throw _ctx.Malformed("The Current User record is damaged.", "Current User");
        uint token = rr.U32(atom, 4);
        // 0xF3D1C4DF marks a password-protected file (§2.3.2); the UserEditAtom's encryptSessionPersistIdRef decides.
        if (token != 0xE391C05F && token != 0xF3D1C4DF) _ctx.Warn(SlidesWarningCode.DamagedContent, "The Current User record has an unexpected header token.", null, "Current User");
        return rr.U32(atom, 8);
    }

    /// <summary>Walks the saved edits from the newest; each persist directory adds the objects not yet known.
    /// Returns the document's persist id. A loop or an over-long chain is refused.</summary>
    private uint ReadEditChain(uint offset)
    {
        var seen = new HashSet<uint>();
        uint docRef = 0;
        bool firstEdit = true;
        int length = 0;
        while (true)
        {
            if (!seen.Add(offset)) throw _ctx.Malformed("The chain of saved edits loops.", "PowerPoint Document");
            if (_ctx.Options.MaxEditChain is int max && ++length > max) throw _ctx.Limit(SlidesLimit.EditChain, length, max, "PowerPoint Document");
            Rec? r = offset <= int.MaxValue ? _doc.At((int)offset, _doc.Data.Length) : null;
            if (r is not Rec ue || ue.Type != RT.UserEditAtom || ue.Length < 28)
                throw _ctx.Malformed("A saved-edit record is missing or damaged.", "PowerPoint Document");
            if (firstEdit)
            {
                docRef = _doc.U32(ue, 16);
                if (ue.Length >= 32) _cryptRef = _doc.U32(ue, 28);   // encryptSessionPersistIdRef (§2.3.3)
                firstEdit = false;
            }
            PersistDirectory(_doc.U32(ue, 12));
            uint last = _doc.U32(ue, 8);
            if (last == 0) break;
            offset = last;
        }
        return docRef;
    }

    /// <summary>[MS-PPT] §2.3.4 PersistDirectoryAtom: runs of (persist id, count) and their offsets.</summary>
    private void PersistDirectory(uint offset)
    {
        Rec? r = offset <= int.MaxValue ? _doc.At((int)offset, _doc.Data.Length) : null;
        if (r is not Rec pd || pd.Type != RT.PersistDirectoryAtom) throw _ctx.Malformed("A persist directory is missing or damaged.", "PowerPoint Document");
        int p = 0;
        while (p + 4 <= pd.Length)
        {
            uint head = _doc.U32(pd, p);
            p += 4;
            uint id = head & 0xFFFFF;
            int count = (int)(head >> 20);
            for (int i = 0; i < count && p + 4 <= pd.Length; i++, p += 4)
            {
                if (_ctx.Options.MaxPersistObjects is int max && _persist.Count >= max && !_persist.ContainsKey(id + (uint)i))
                    throw _ctx.Limit(SlidesLimit.PersistObjects, _persist.Count + 1, max, "PowerPoint Document");
                uint at = _doc.U32(pd, p);
                if (at <= int.MaxValue) _persist.TryAdd(id + (uint)i, (int)at);
            }
        }
    }

    private Rec? Persisted(uint id, params int[] types)
    {
        if (!_persist.TryGetValue(id, out int at)) return null;
        Rec? r = _doc.At(at, _doc.Data.Length);
        if (r is not Rec x) return null;
        foreach (int t in types) if (x.Type == t) return x;
        return null;
    }

    /// <summary>
    /// The picture store: the BStore container in the document's DrawingGroupContainer ([MS-PPT] §2.4.3;
    /// OfficeArtDggContainer, [MS-ODRAW] §2.2.12) and the Pictures stream, decrypted first in a password-protected file.
    /// </summary>
    private PptImageStore PictureStore(Rec document)
    {
        Rec? bstore = null;
        if (_doc.Child(document, RT.PPDrawingGroup, 1) is Rec dg && _doc.Child(dg, RT.DggContainer, 2) is Rec dgg)
            bstore = _doc.Child(dgg, RT.BStoreContainer, 3);
        byte[] pictures = Array.Empty<byte>();
        if (_cfb.Find("Pictures") is CfbEntry pe && pe.IsStream)
        {
            pictures = _cfb.ReadAll(pe, _ctx.Options.MaxPartBytes, _ctx.Cancellation);
            _crypto?.DecryptPictures(pictures, _ctx);
        }
        return PptImageStore.Create(_ctx.Options, _doc.Data, bstore, pictures, _ctx);
    }

    /// <summary>Fonts and the default text styles ([MS-PPT] §2.4.3 DocumentTextInfoContainer).</summary>
    private void Environment(Rec document)
    {
        Rec? env = _doc.Child(document, RT.Environment, 1);
        if (env is null) return;
        foreach (Rec c in _doc.Children(env.Value, 2))
        {
            switch (c.Type)
            {
                case RT.FontCollection:
                    foreach (Rec f in _doc.Children(c, 3))
                    {
                        if (f.Type != RT.FontEntityAtom || f.Length < 64) continue;
                        _pc.Fonts.Add(FaceName(f));
                    }
                    CollectFonts(c, 3);
                    break;
                case 0x0FA4:   // TextCFExceptionAtom
                {
                    int p = c.Offset;
                    _pc.DefaultCf = PptFormat.ReadCf(_doc.Data, ref p, c.End);
                    break;
                }
                case 0x0FA5:   // TextPFExceptionAtom: reserved u16, then TextPFException
                {
                    int p = c.Offset + 2;
                    if (p <= c.End) _pc.DefaultPf = PptFormat.ReadPf(_doc.Data, ref p, c.End);
                    break;
                }
                case RT.TextMasterStyleAtom:
                    _pc.DefaultStyles[c.Instance] = PptFormat.ReadMasterStyle(_doc.Data, c.Offset, c.End, c.Instance);
                    break;
            }
        }
    }

    /// <summary>Hyperlinks, embedded objects and macros ([MS-PPT] §2.10 ExObjListContainer, §2.4.10 VBAInfoContainer).</summary>
    private void Objects(Rec document)
    {
        foreach (Rec c in _doc.Children(document, 1))
        {
            if (c.Type == 0x03FF) _macros = true;
            if (c.Type != RT.ExObjList) continue;
            foreach (Rec o in _doc.Children(c, 2))
            {
                if (o.Type is 0x0FCC or 0x0FCE or 0x0FD1) _embedded++;   // ExOleEmbed, ExOleLink, ExMCIMovie... containers
                if (o.Type != RT.ExHyperlink) continue;
                uint id = 0;
                string? target = null, location = null;
                foreach (Rec k in _doc.Children(o, 3))
                {
                    if (k.Type == RT.ExHyperlinkAtom) id = _doc.U32(k, 0);
                    else if (k.Type == RT.CString)
                    {
                        string s = Encoding.Unicode.GetString(_doc.Body(k)[..(k.Length & ~1)]);
                        if (k.Instance == 1) target = s;
                        else if (k.Instance == 3) location = s;
                    }
                }
                _pc.Links.TryAdd(id, (string.IsNullOrEmpty(target) ? null : target, string.IsNullOrEmpty(location) ? null : location));
                if (!string.IsNullOrEmpty(target))
                    _pc.External.Add(new ExternalReference(ExternalReferenceKind.Hyperlink, target, "PowerPoint Document"));
            }
        }
    }

    /// <summary>A SlideListWithText: each SlidePersistAtom and the outline text blocks after it.</summary>
    private List<SlwtEntry> Slwt(Rec slwt)
    {
        var list = new List<SlwtEntry>();
        SlwtEntry? cur = null;
        foreach (Rec r in _doc.Children(slwt, 2))
        {
            if (r.Type == RT.SlidePersistAtom)
            {
                cur = new SlwtEntry(_doc.U32(r, 0), _doc.U32(r, 12), new List<TextBlock>());
                list.Add(cur);
                if (_ctx.Options.MaxSlides is int max && list.Count > max * 3) throw _ctx.Limit(SlidesLimit.Slides, list.Count, max, "PowerPoint Document");
            }
            else if (r.Type == RT.TextHeaderAtom && cur is not null)
            {
                cur.Texts.Add(new TextBlock((int)_doc.U32(r, 0)) { IsOutline = true });
            }
            else if (cur is not null && cur.Texts.Count > 0)
            {
                cur.Texts[^1].Add(r, _doc);
            }
        }
        return list;
    }

    // ---- Masters ----------------------------------------------------------------------------------------------

    /// <summary>
    /// A master by id, built once and cached. A title master (a SlideContainer used as a master) follows the master its
    /// SlideAtom's masterIdRef names, a main master or another title master ([MS-PPT] §2.5.10), and inherits its text
    /// styles. The chain is walked without recursion: its ids are collected first (a loop ends it, and each step counts
    /// against <see cref="SlidesReadOptions.MaxStyleChainDepth"/>), then the masters are built from the farthest one in,
    /// so each one's master is already built when it is.
    /// </summary>
    private MasterData? Master(uint masterId)
    {
        if (_masters.TryGetValue(masterId, out MasterData? cached)) return cached;
        var chain = new List<uint>();
        var seen = new HashSet<uint>();
        uint id = masterId;
        while (!_masters.ContainsKey(id) && seen.Add(id) && MasterContainer(id) is Rec mc)
        {
            if (chain.Count > 0 && _ctx.Options.MaxStyleChainDepth is int max && chain.Count > max)
                throw _ctx.Limit(SlidesLimit.StyleChainDepth, chain.Count, max, "PowerPoint Document");
            chain.Add(id);
            _ctx.ThrowIfCancelled();
            if (mc.Type != RT.Slide || _doc.Child(mc, RT.SlideAtom, 1) is not Rec sa) break;
            uint parent = _doc.U32(sa, 12);
            if (parent == 0) break;
            id = parent;
        }
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            uint parentId = i + 1 < chain.Count ? chain[i + 1] : id;
            MasterData? parent = parentId != chain[i] && _masters.TryGetValue(parentId, out MasterData? pm) ? pm : null;
            _masters[chain[i]] = Build(chain[i], parent);
        }
        return _masters.TryGetValue(masterId, out MasterData? m) ? m : null;
    }

    /// <summary>The MainMasterContainer or SlideContainer of a master id, or null.</summary>
    private Rec? MasterContainer(uint masterId) =>
        _masterEntries.TryGetValue(masterId, out SlwtEntry? e) ? Persisted(e.PersistRef, RT.MainMaster, RT.Slide) : null;

    /// <summary>Builds one master; <paramref name="parent"/> is the master it follows, already built, or null.</summary>
    private MasterData? Build(uint masterId, MasterData? parent)
    {
        if (!_masterEntries.TryGetValue(masterId, out SlwtEntry? e) || MasterContainer(masterId) is not Rec mc) return null;
        SlideColor[]? scheme = null;
        var styles = new Dictionary<int, List<(Pf, Cf)>>();
        var styles9 = new Dictionary<int, Pf9?[]>();
        foreach (Rec k in _doc.Children(mc, 1))
        {
            if (k.Type == RT.ColorSchemeAtom && k.Instance == 1 && scheme is null) scheme = Scheme(k);
            else if (k.Type == RT.TextMasterStyleAtom) styles[k.Instance] = PptFormat.ReadMasterStyle(_doc.Data, k.Offset, k.End, k.Instance);
            else if (k.Type == RT.ProgTags && TagBlob(_doc, k, "___PPT9", 2) is Rec blob)
                foreach (Rec s9 in _doc.Children(blob, 4))
                    if (s9.Type == RT.TextMasterStyle9Atom) styles9.TryAdd(s9.Instance, PptFormat.ReadMasterStyle9(_doc.Data, s9.Offset, s9.End));
        }
        (Rec? tree, Rec? bg) = Drawing(mc);
        var m = new MasterData { Scheme = scheme ?? PptContext.DefaultScheme, ShapeTree = tree, Background = bg, Texts = e.Texts };
        foreach (var kv in styles) m.Styles[kv.Key] = kv.Value;
        foreach (var kv in styles9) m.Styles9[kv.Key] = kv.Value;
        // A title master inherits the text styles of the master it follows (which has already inherited its own).
        if (mc.Type == RT.Slide && parent is not null)
        {
            foreach (var kv in parent.Styles) m.Styles.TryAdd(kv.Key, kv.Value);
            foreach (var kv in parent.Styles9) m.Styles9.TryAdd(kv.Key, kv.Value);
        }
        if (tree is Rec t) PptShapes.CollectPlaceholderProps(_doc, _ctx, t, m.PlaceholderProps);
        return m;
    }

    /// <summary>[MS-PPT] §2.12.3 ColorSchemeAtom: eight colours (r, g, b, unused).</summary>
    private SlideColor[] Scheme(Rec k)
    {
        var s = new SlideColor[8];
        for (int i = 0; i < 8; i++)
        {
            int at = i * 4;
            if (at + 3 >= k.Length) { s[i] = PptContext.DefaultScheme[i]; continue; }
            ReadOnlySpan<byte> b = _doc.Body(k).Slice(at, 4);
            s[i] = new SlideColor(b[0], b[1], b[2], 255, ColorSource.Scheme, PptContext.SchemeNames[i], $"{b[0]:X2}{b[1]:X2}{b[2]:X2}", SlideColor.NoTransforms);
        }
        return s;
    }

    /// <summary>The shape tree and the background shape of a slide-like container's PPDrawing.</summary>
    private (Rec? Tree, Rec? Background) Drawing(Rec container)
    {
        Rec? drawing = _doc.Child(container, RT.PPDrawing, 1);
        if (drawing is not Rec d || _doc.Child(d, RT.DgContainer, 2) is not Rec dg) return (null, null);
        Rec? tree = null, bg = null;
        foreach (Rec k in _doc.Children(dg, 3))
        {
            if (k.Type == RT.SpgrContainer && tree is null) tree = k;
            else if (k.Type == RT.SpContainer) bg = k;   // the background shape (fBackground) sits beside the tree
        }
        return (tree, bg);
    }

    // ---- Slides -----------------------------------------------------------------------------------------------

    private Slide ReadSlide(SlwtEntry entry, int index, int first)
    {
        Rec slide = Persisted(entry.PersistRef, RT.Slide) ?? throw _ctx.Malformed("The slide's record is missing.", "PowerPoint Document");
        Rec? atom = _doc.Child(slide, RT.SlideAtom, 1);
        uint masterId = atom is Rec a ? _doc.U32(a, 12) : 0;
        uint notesId = atom is Rec a2 ? _doc.U32(a2, 16) : 0;
        int flags = atom is Rec a3 ? _doc.U16(a3, 20) : 0x7;
        bool followMasterObjects = (flags & 0x1) != 0, followMasterScheme = (flags & 0x2) != 0, followMasterBackground = (flags & 0x4) != 0;
        MasterData? master = masterId != 0 ? Master(masterId) : null;
        if (masterId != 0 && master is null)
            _ctx.Warn(SlidesWarningCode.MissingPart, "The slide's master is missing; it is shown without inherited formatting.", index, "PowerPoint Document");

        SlideColor[] scheme = master?.Scheme ?? PptContext.DefaultScheme;
        bool hidden = false;
        IReadOnlyList<SlideComment> comments = Array.Empty<SlideComment>();
        foreach (Rec k in _doc.Children(slide, 1))
        {
            if (k.Type == RT.ColorSchemeAtom && k.Instance == 1 && !followMasterScheme) scheme = Scheme(k);
            if (k.Type == RT.SlideShowSlideInfoAtom && k.Length >= 12)
            {
                hidden = (_doc.U16(k, 10) & 0x4) != 0;
                // [MS-PPT] §2.6.6: effectType (offset 9) 0 is a cut, which shows nothing unless effectDirection (offset 8)
                // is 1, "through black"; fAutoAdvance (flag bit 10) is an automatic timing. D-505: neither is in the
                // model, so they are reported once.
                ReadOnlySpan<byte> body = _doc.Body(k);
                if (body[9] != 0 || body[8] == 1 || (_doc.U16(k, 10) & 0x400) != 0)
                    _ctx.WarnOnce(SlidesWarningFeatures.Transition, SlidesWarningCode.ContentNotDrawn,
                        "Slide transitions and timings are not part of the model.", null, null);
            }
            if (k.Type == RT.RoundTripAnimationAtom12)
                _ctx.WarnOnce(SlidesWarningFeatures.Animation, SlidesWarningCode.ContentNotDrawn,
                    "Animations are not part of the model; each slide is shown as it is before any animation runs.", null, null);
            if (k.Type == RT.ProgTags) comments = Comments(k);
        }

        int count = 0;
        int Count() => ++count;
        var shapes = new List<SlideShape>();
        if (followMasterObjects && master?.ShapeTree is Rec mt)
        {
            (IReadOnlyList<SlideShape> inherited, int inheritedCount) = MasterShapes(masterId, master, mt, scheme);
            count = inheritedCount;
            if (_ctx.Options.MaxShapesPerSlide is int maxShapes && count > maxShapes)
                throw _ctx.Limit(SlidesLimit.ShapesPerSlide, count, maxShapes, "PowerPoint Document");
            shapes.AddRange(inherited);
        }
        (Rec? tree, Rec? bgShape) = Drawing(slide);
        var sr = new PptShapes(_pc, index, entry.Texts, scheme, master, ShapeOrigin.Slide, Count);

        // The background first: a shape whose fill is "the background" (fill type 9) shows it.
        SlideFill? bg = null;
        if (!followMasterBackground && bgShape is Rec bs) bg = sr.BackgroundFill(bs);
        if (bg is null && master?.Background is Rec mb) bg = new PptShapes(_pc, index, master.Texts, scheme, master, ShapeOrigin.Master, Count).BackgroundFill(mb);
        sr.ShapeBackground = bg;
        if (tree is Rec t) shapes.AddRange(sr.Group(t, Placement.Slide, 4));

        TextBody? notes = notesId != 0 ? Notes(notesId, index, scheme) : null;
        return new Slide(index, first + index, hidden, null, null, bg, shapes, notes, comments, "PowerPoint Document");
    }

    /// <summary>
    /// A master's shapes for a colour scheme. They are the same for every slide with this master and scheme, so they are
    /// built once and the slides share the (read-only) shapes; warnings from building them name no slide. Each slide
    /// still counts them against <see cref="SlidesReadOptions.MaxShapesPerSlide"/>. Building them again for a slide's own
    /// scheme walks the master's records again, and every record walked counts against
    /// <see cref="SlidesReadOptions.MaxRecords"/>.
    /// </summary>
    private (IReadOnlyList<SlideShape> Shapes, int Count) MasterShapes(uint masterId, MasterData master, Rec tree, SlideColor[] scheme)
    {
        var key = new StringBuilder(masterId.ToString("X8", CultureInfo.InvariantCulture));
        foreach (SlideColor c in scheme) key.Append(' ').Append(c.R.ToString("X2", CultureInfo.InvariantCulture))
            .Append(c.G.ToString("X2", CultureInfo.InvariantCulture)).Append(c.B.ToString("X2", CultureInfo.InvariantCulture));
        string k = key.ToString();
        if (_masterShapes.TryGetValue(k, out var hit)) return hit;
        int n = 0;
        int Count() => ++n;
        var mr = new PptShapes(_pc, null, master.Texts, scheme, master, ShapeOrigin.Master, Count);
        if (master.Background is Rec mbg) mr.ShapeBackground = mr.BackgroundFill(mbg);
        var built = ((IReadOnlyList<SlideShape>)mr.Group(tree, Placement.Slide, 4).AsReadOnly(), n);
        _masterShapes[k] = built;
        return built;
    }

    private readonly Dictionary<string, (IReadOnlyList<SlideShape> Shapes, int Count)> _masterShapes = new(StringComparer.Ordinal);

    /// <summary>The BinaryTagDataBlob of a programmable tag named <paramref name="name"/> in a ProgTags container
    /// ([MS-PPT] §2.4.22 DocProgTagsContainer, §2.5.19, §2.7.14), or null.</summary>
    internal static Rec? TagBlob(RecordReader r, Rec progTags, string name, int depth)
    {
        foreach (Rec tag in r.Children(progTags, depth))
        {
            if (tag.Type != RT.ProgBinaryTag) continue;
            List<Rec> pair = r.Children(tag, depth + 1);
            for (int i = 0; i + 1 < pair.Count; i++)
            {
                if (pair[i].Type != RT.CString || pair[i + 1].Type != RT.BinaryTagDataBlob) continue;
                ReadOnlySpan<byte> b = r.Body(pair[i]);
                if (Encoding.Unicode.GetString(b[..(b.Length & ~1)]) == name) return pair[i + 1];
            }
        }
        return null;
    }

    /// <summary>
    /// The BinaryTagDataBlob of the document-level programmable tag <paramref name="name"/>, with the depth to read its
    /// children at. [MS-PPT] §2.4.4 and §3.6.1 place the DocProgTagsContainer inside the DocInfoListContainer
    /// (RT_List); that is looked at first. A ProgTags record directly under the DocumentContainer (where 1.0.0 and
    /// 1.1.0 rev1 looked) is still read when the DocInfoList has no such tag.
    /// </summary>
    private (Rec Blob, int Depth)? DocTagBlob(Rec document, string name)
    {
        if (_doc.Child(document, RT.List, 1) is Rec list && _doc.Child(list, RT.ProgTags, 2) is Rec t1 && TagBlob(_doc, t1, name, 3) is Rec b1)
            return (b1, 5);
        if (_doc.Child(document, RT.ProgTags, 1) is Rec t2 && TagBlob(_doc, t2, name, 2) is Rec b2)
            return (b2, 4);
        return null;
    }

    /// <summary>
    /// The second font collection ([MS-PPT] §2.9.11 FontCollection10Container, the optional first record of the
    /// "___PPT10" tag, §2.4.23.6). Its FontEmbedDataBlob records (§2.11.5) are fonts embedded in the file; like the
    /// Environment's, they are reported, not exposed. Its font names do not join the font list: run font indexes
    /// refer to the Environment's collection (§2.9.8).
    /// </summary>
    private void FontCollection10(Rec document)
    {
        if (DocTagBlob(document, "___PPT10") is not (Rec blob, int bd)) return;
        foreach (Rec c in _doc.Children(blob, bd))
            if (c.Type == RT.FontCollection10) CollectFonts(c, bd + 1);
    }

    private readonly List<(string Typeface, EmbeddedFontStyle Style, int Offset, int Length, bool Subset)> _fontBlobs = new();

    private string FaceName(Rec entity)
    {
        string name = Encoding.Unicode.GetString(_doc.Body(entity)[..64]);
        int z = name.IndexOf('\0');
        return z >= 0 ? name[..z] : name;
    }

    /// <summary>
    /// 1.2.0 (N4): the fonts embedded in a font collection ([MS-PPT] §2.9.9 FontCollectionEntry: a FontEntityAtom, then
    /// up to four FontEmbedDataBlob records, §2.11.5, whose recInstance 0..3 is regular, bold, italic, bold-italic).
    /// Each is listed with the entity's face name and fEmbedSubsetted (§2.9.10: bit 0 of the byte after lfCharSet); the
    /// bytes stay in the stream and are read on request. A blob before any entity or with another recInstance is
    /// reported and not listed.
    /// </summary>
    private void CollectFonts(Rec collection, int depth)
    {
        string? face = null;
        bool subset = false;
        foreach (Rec f in _doc.Children(collection, depth))
        {
            if (f.Type == RT.FontEntityAtom)
            {
                face = f.Length >= 64 ? FaceName(f) : null;
                subset = f.Length >= 66 && (_doc.Body(f)[65] & 1) != 0;
                continue;
            }
            if (f.Type != RT.FontEmbedDataBlob) continue;
            if (face is null)
                _ctx.WarnOnce(SlidesWarningFeatures.EmbeddedFont, SlidesWarningCode.DamagedContent,
                    "A font's data comes before any font name; it is not listed.", null, "PowerPoint Document", "font:no-entity");
            else if (f.Instance > 3)
                _ctx.WarnOnce(SlidesWarningFeatures.EmbeddedFont, SlidesWarningCode.DamagedContent,
                    $"A font's data names a style this reader does not know (recInstance {f.Instance}); it is not listed.", null, "PowerPoint Document", "font:style");
            else
                _fontBlobs.Add((face, (EmbeddedFontStyle)f.Instance, f.Offset, f.Length, subset));
        }
    }

    /// <summary>
    /// Automatic numbering from the document's "___PPT9" tag: its TextMasterStyle9Atom records (the defaults every
    /// master's inherit from, §2.9.37), and for outline (placeholder) text an OutlineTextProps9Container
    /// ([MS-PPT] §2.9.60) of pairs: an OutlineTextPropsHeaderExAtom (§2.9.62: the slide by id, and in rh.recInstance the
    /// index of the text among those that follow the slide's persist atom) and the StyleTextProp9Atom for that text.
    /// A pair naming a slide or text that does not exist is ignored, as §2.9.62 requires.
    /// </summary>
    private void OutlineNumbering(Rec document, List<SlwtEntry> slides)
    {
        if (DocTagBlob(document, "___PPT9") is not (Rec blob, int bd)) return;
        foreach (Rec s9 in _doc.Children(blob, bd))
        {
            if (s9.Type == RT.TextMasterStyle9Atom) _pc.DocStyles9.TryAdd(s9.Instance, PptFormat.ReadMasterStyle9(_doc.Data, s9.Offset, s9.End));
            else if (s9.Type == RT.BlipCollection9)
                foreach (Rec be in _doc.Children(s9, bd + 1))
                    if (be.Type == RT.BlipEntity9Atom && be.Length > 2 + 8) _pc.BulletBlips.TryAdd(be.Instance, (be.Offset + 2, be.End));   // after winBlipType, unused
        }
        var byId = new Dictionary<uint, SlwtEntry>();
        foreach (SlwtEntry e in slides) byId.TryAdd(e.SlideId, e);
        foreach (Rec otp in _doc.Children(blob, bd))
        {
            if (otp.Type != RT.OutlineTextProps9) continue;
            List<Rec> kids = _doc.Children(otp, bd + 1);
            for (int i = 0; i + 1 < kids.Count; i++)
            {
                if (kids[i].Type != RT.OutlineTextPropsHeader9Atom || kids[i].Length < 8 || kids[i + 1].Type != RT.StyleTextProp9Atom) continue;
                int index = kids[i].Instance;
                if (byId.TryGetValue(_doc.U32(kids[i], 0), out SlwtEntry? e) && index < e.Texts.Count) e.Texts[index].Style9 = kids[i + 1];
            }
        }
    }

    /// <summary>
    /// The slide's comments ([MS-PPT] §2.5.19 to §2.5.29): SlideProgTagsContainer → SlideProgBinaryTagContainer whose
    /// tag name is "___PPT10" → its BinaryTagDataBlob → Comment10Container records. Author (CString instance 0), text
    /// (instance 1) and initials (instance 2) are kept exactly as stored; Comment10Atom gives the creation time
    /// (a SYSTEMTIME, UTC, [MS-DTYP] §2.3.13) and the label's position in master units.
    /// </summary>
    private IReadOnlyList<SlideComment> Comments(Rec progTags)
    {
        var list = new List<SlideComment>();
        if (TagBlob(_doc, progTags, "___PPT10", 2) is Rec blob)
            foreach (Rec c in _doc.Children(blob, 4))
                if (c.Type == RT.Comment10) list.Add(Comment(c));
        return list;
    }

    private SlideComment Comment(Rec container)
    {
        string? author = null, initials = null, text = null;
        DateTimeOffset? created = null;
        EmuPoint? position = null;
        foreach (Rec a in _doc.Children(container, 5))
        {
            if (a.Type == RT.CString)
            {
                string s = UnicodeOf(a);
                _ctx.CountText(s.Length, "PowerPoint Document");
                if (a.Instance == 0) author = s;
                else if (a.Instance == 1) text = s;
                else if (a.Instance == 2) initials = s;
            }
            else if (a.Type == RT.Comment10Atom && a.Length >= 28)
            {
                created = SystemTime(a, 4);
                position = new EmuPoint((long)Math.Round(_doc.I32(a, 20) * PptReader.EmuPerMasterUnit),
                    (long)Math.Round(_doc.I32(a, 24) * PptReader.EmuPerMasterUnit));
            }
        }
        return new SlideComment(author, initials, created, text ?? "", position, false, Array.Empty<SlideComment>());
    }

    private string UnicodeOf(Rec r)
    {
        ReadOnlySpan<byte> b = _doc.Body(r);
        return System.Text.Encoding.Unicode.GetString(b[..(b.Length & ~1)]);
    }

    /// <summary>A SYSTEMTIME (year, month, day of week, day, hour, minute, second, milliseconds; UTC), or null when
    /// it is not a valid date.</summary>
    private DateTimeOffset? SystemTime(Rec r, int at)
    {
        int y = _doc.U16(r, at), mo = _doc.U16(r, at + 2), d = _doc.U16(r, at + 6), h = _doc.U16(r, at + 8),
            mi = _doc.U16(r, at + 10), s = _doc.U16(r, at + 12), ms = _doc.U16(r, at + 14);
        if (y < 1 || y > 9999 || mo < 1 || mo > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo) || h > 23 || mi > 59 || s > 59 || ms > 999)
            return null;
        return new DateTimeOffset(y, mo, d, h, mi, s, ms, TimeSpan.Zero);
    }

    private TextBody? Notes(uint notesId, int index, SlideColor[] scheme)
    {
        if (!_notesEntries.TryGetValue(notesId, out SlwtEntry? e)) return null;
        Rec? notes = Persisted(e.PersistRef, RT.Notes);
        if (notes is null) return null;
        (Rec? tree, _) = Drawing(notes.Value);
        if (tree is not Rec t) return null;
        int count = 0;
        var reader = new PptShapes(_pc, index, e.Texts, scheme, null, ShapeOrigin.Slide, () => ++count);
        return reader.NotesText(t);
    }
}

/// <summary>The text of one TextHeaderAtom and the atoms after it ([MS-PPT] §2.9): the characters, the style runs,
/// field characters (slide number, date, header, footer) and hyperlink ranges.</summary>
internal sealed class TextBlock
{
    public int Type { get; }
    public string? Text { get; private set; }
    public Rec? Style { get; private set; }
    /// <summary>The StyleTextProp9Atom for this text (automatic numbering, [MS-PPT] §2.9.67), when one applies.</summary>
    public Rec? Style9 { get; set; }
    /// <summary>True for text kept in the slide list (outline text, which shapes reference), false for a shape's own.</summary>
    public bool IsOutline { get; init; }
    public List<(int Position, string Kind)> Fields { get; } = new();
    public List<(int Begin, int End, Rec Info)> Links { get; } = new();
    private Rec? _pendingInfo;

    public TextBlock(int type) => Type = type;

    public void Add(Rec r, RecordReader rr)
    {
        switch (r.Type)
        {
            case RT.TextCharsAtom: Text = Encoding.Unicode.GetString(rr.Body(r)[..(r.Length & ~1)]); break;
            case RT.TextBytesAtom: Text = Encoding.Latin1.GetString(rr.Body(r)); break;
            case RT.StyleTextPropAtom: Style = r; break;
            case 0x0FD8: Fields.Add((rr.I32(r, 0), "slidenum")); break;
            case 0x0FF7: Fields.Add((rr.I32(r, 0), "datetime")); break;
            case 0x0FF8: Fields.Add((rr.I32(r, 0), "datetime")); break;
            case 0x0FF9: Fields.Add((rr.I32(r, 0), "header")); break;
            case 0x0FFA: Fields.Add((rr.I32(r, 0), "footer")); break;
            case 0x1015: Fields.Add((rr.I32(r, 0), "datetime")); break;
            case RT.Interactive: _pendingInfo = r; break;
            case RT.TxInteractiveInfoAtom:
                if (_pendingInfo is Rec info) Links.Add((rr.I32(r, 0), rr.I32(r, 4), info));
                _pendingInfo = null;
                break;
        }
    }
}

using System.Text;
using Chuvadi.Internal.Crypto;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>
/// Builds small PowerPoint 97–2003 files record by record ([MS-PPT], [MS-ODRAW]) inside a compound file written by the
/// shared writer, so every test's input is visible. Content is fictional.
/// </summary>
internal sealed class PptBuilder
{
    public static byte[] Rec(int type, int instance, byte[] body, int version = 0)
    {
        var b = new byte[8 + body.Length];
        ushort vi = (ushort)((version & 0xF) | (instance << 4));
        BitConverter.GetBytes(vi).CopyTo(b, 0);
        BitConverter.GetBytes((ushort)type).CopyTo(b, 2);
        BitConverter.GetBytes((uint)body.Length).CopyTo(b, 4);
        body.CopyTo(b, 8);
        return b;
    }

    public static byte[] Container(int type, int instance, params byte[][] children) => Rec(type, instance, Concat(children), 0xF);

    public static byte[] Concat(params byte[][] parts)
    {
        var ms = new MemoryStream();
        foreach (byte[] p in parts) ms.Write(p);
        return ms.ToArray();
    }

    public static byte[] U32(params uint[] v) => Concat(v.Select(BitConverter.GetBytes).ToArray());
    public static byte[] I16(params short[] v) => Concat(v.Select(BitConverter.GetBytes).ToArray());

    public static byte[] TextChars(string s) => Rec(0x0FA0, 0, Encoding.Unicode.GetBytes(s));
    public static byte[] TextBytes(string s) => Rec(0x0FA8, 0, Encoding.Latin1.GetBytes(s));
    public static byte[] TextHeader(uint type) => Rec(0x0F9F, 0, U32(type));

    /// <summary>An OfficeArtSpContainer: FSP (type, id, flags), optional FOPT, anchor, client data and text box.</summary>
    public static byte[] Shape(int sptype, uint id, uint flags, byte[]? anchor, byte[]? fopt = null, byte[]? clientData = null, byte[]? textbox = null)
    {
        var parts = new List<byte[]> { Rec(0xF00A, sptype, U32(id, flags), 2) };
        if (fopt is not null) parts.Add(fopt);
        if (anchor is not null) parts.Add(anchor);
        if (clientData is not null) parts.Add(clientData);
        if (textbox is not null) parts.Add(textbox);
        return Container(0xF004, 0, parts.ToArray());
    }

    public static byte[] SmallAnchor(short top, short left, short right, short bottom) => Rec(0xF010, 0, I16(top, left, right, bottom));
    public static byte[] ChildAnchor(int l, int t, int r, int b) => Rec(0xF00F, 0, U32((uint)l, (uint)t, (uint)r, (uint)b));
    public static byte[] Textbox(params byte[][] atoms) => Container(0xF00D, 0, atoms);

    public static byte[] Fopt(params (ushort Pid, uint Value)[] props)
    {
        var ms = new MemoryStream();
        foreach (var (pid, v) in props)
        {
            ms.Write(BitConverter.GetBytes(pid));
            ms.Write(BitConverter.GetBytes(v));
        }
        return Rec(0xF00B, props.Length, ms.ToArray(), 3);
    }

    /// <summary>An FOPT with simple properties and complex ones (opid fComplex set, op = the data's length, the data
    /// after the property table in order; [MS-ODRAW] §2.2.9).</summary>
    public static byte[] FoptWith((ushort Pid, uint Value)[] simple, params (ushort Pid, byte[] Data)[] complex)
    {
        var ms = new MemoryStream();
        foreach (var (pid, v) in simple)
        {
            ms.Write(BitConverter.GetBytes(pid));
            ms.Write(BitConverter.GetBytes(v));
        }
        foreach (var (pid, data) in complex)
        {
            ms.Write(BitConverter.GetBytes((ushort)(pid | 0x8000)));
            ms.Write(BitConverter.GetBytes((uint)data.Length));
        }
        foreach (var (_, data) in complex) ms.Write(data);
        return Rec(0xF00B, simple.Length + complex.Length, ms.ToArray(), 3);
    }

    public static byte[] Placeholder(byte placement) => Container(0xF011, 0, Rec(0x0BC3, 0, new byte[] { 0, 0, 0, 0, placement, 0, 0, 0 }));

    /// <summary>
    /// A whole file. <paramref name="slides"/> are (spTree shapes, outline texts) per slide. Options:
    /// <paramref name="encrypted"/> sets the encrypted header token; <paramref name="loopEdits"/> makes the edit chain loop.
    /// </summary>
    public static byte[] Build(IReadOnlyList<(byte[][] Shapes, string[] OutlineTexts)> slides, bool encrypted = false, bool loopEdits = false,
        byte[]? extraDocChild = null)
    {
        var doc = new MemoryStream();
        var offsets = new Dictionary<uint, uint>();

        // Slides first (persist ids 2…), then the document (persist id 1), then the persist directory and edit atom.
        var slwtParts = new List<byte[]>();
        for (int i = 0; i < slides.Count; i++)
        {
            uint pid = (uint)(2 + i);
            byte[] patriarch = Shape(0, 1024, 0x5, null);
            byte[] spgr = Container(0xF003, 0, new[] { patriarch }.Concat(slides[i].Shapes).ToArray());
            byte[] drawing = Container(0x040C, 0, Container(0xF002, 0, Rec(0xF008, 0, U32(2, 1025)), spgr));
            byte[] slideAtom = Rec(0x03EF, 0, new byte[24], 2);
            byte[] slide = Container(0x03EE, 0, slideAtom, drawing);
            offsets[pid] = (uint)doc.Length;
            doc.Write(slide);
            slwtParts.Add(Rec(0x03F3, 0, U32(pid, 0, (uint)slides[i].OutlineTexts.Length, 0, (uint)(256 + i))));
            foreach (string t in slides[i].OutlineTexts)
            {
                slwtParts.Add(TextHeader(0));
                slwtParts.Add(TextChars(t));
            }
        }
        byte[] docAtom = Rec(0x03E9, 0, Concat(U32(5760, 4320, 4320, 5760, 1, 2, 0, 0), new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 }), 1);
        byte[] font = Rec(0x0FB7, 0, Concat(Encoding.Unicode.GetBytes("Example Sans".PadRight(32, '\0')), new byte[4]));
        byte[] env = Container(0x03F2, 0, Container(0x07D5, 0, font));
        byte[] slwt = Container(0x0FF0, 0, slwtParts.ToArray());
        byte[] document = extraDocChild is null ? Container(0x03E8, 0, docAtom, env, slwt) : Container(0x03E8, 0, docAtom, env, slwt, extraDocChild);
        offsets[1] = (uint)doc.Length;
        doc.Write(document);

        uint pdOffset = (uint)doc.Length;
        var pd = new MemoryStream();
        uint n = (uint)offsets.Count;
        pd.Write(BitConverter.GetBytes(1u | (n << 20)));
        for (uint id = 1; id <= n; id++) pd.Write(BitConverter.GetBytes(offsets[id]));
        doc.Write(Rec(0x1772, 0, pd.ToArray()));

        uint editOffset = (uint)doc.Length;
        uint last = loopEdits ? editOffset : 0;
        doc.Write(Rec(0x0FF5, 0, U32(256, 0x03000000 | 0, last, pdOffset, 1, n + 1, 1)));

        byte[] cu = Rec(0x0FF6, 0, Concat(U32(20, encrypted ? 0xF3D1C4DFu : 0xE391C05Fu, editOffset), BitConverter.GetBytes((ushort)0),
            BitConverter.GetBytes((ushort)0x03F4), new byte[] { 3, 0 }, BitConverter.GetBytes((ushort)0), U32(8)));

        var root = new List<CfbContainer.Node>
        {
            new() { Name = "Current User", Type = CfbContainer.TypeStream, Data = Pad(cu) },
            new() { Name = "PowerPoint Document", Type = CfbContainer.TypeStream, Data = Pad(doc.ToArray()) },
        };
        using var ms = new MemoryStream();
        CfbContainer.Write(ms, root);
        return ms.ToArray();
    }

    // The shared writer keeps small streams in the mini stream; pad to the cutoff so tests exercise both.
    private static byte[] Pad(byte[] b) => b;

    public static Presentation Load(byte[] b, SlidesReadOptions? o = null) => LegacySlides.Load(new MemoryStream(b), o);

    // ---- A fuller deck: a master, notes, document extras and summary information ------------------------------

    public sealed class SlideSpec
    {
        public byte[][] Shapes = Array.Empty<byte[]>();
        public string[] OutlineTexts = Array.Empty<string>();
        public byte[][] OutlineAtoms = Array.Empty<byte[]>();   // extra atoms after the first outline text (style runs...)
        public ushort Flags = 0x7;                                 // follow master objects, scheme and background
        public byte[][] Extra = Array.Empty<byte[]>();            // extra children of the slide container
        public byte[]? Background;
        public byte[][]? NotesShapes;
    }

    public sealed class MasterSpec
    {
        public byte[][] Shapes = Array.Empty<byte[]>();
        public byte[]? ColorScheme;
        public byte[][] TextStyles = Array.Empty<byte[]>();
        public byte[]? Background;
    }

    public const uint MasterId = 0x80000000;

    public static byte[] Scheme(params uint[] rgb)
    {
        var b = new byte[32];
        for (int i = 0; i < 8 && i < rgb.Length; i++)
        {
            b[i * 4] = (byte)(rgb[i] >> 16);
            b[i * 4 + 1] = (byte)(rgb[i] >> 8);
            b[i * 4 + 2] = (byte)rgb[i];
        }
        return Rec(0x07F0, 1, b);
    }

    private static byte[] Drawing(byte[][] shapes, byte[]? background)
    {
        byte[] patriarch = Shape(0, 1024, 0x5, null);
        byte[] spgr = Container(0xF003, 0, new[] { patriarch }.Concat(shapes).ToArray());
        var dg = new List<byte[]> { Rec(0xF008, 0, U32(2, 1025)), spgr };
        if (background is not null) dg.Add(background);
        return Container(0x040C, 0, Container(0xF002, 0, dg.ToArray()));
    }

    public static byte[] BuildFull(IReadOnlyList<SlideSpec> slides, MasterSpec? master = null, byte[][]? docExtras = null, byte[]? summary = null,
        byte[]? pictures = null, PptTestEncryption? encrypt = null, byte[]? fontCollection = null, byte[]? docSummary = null)
    {
        var doc = new MemoryStream();
        var offsets = new SortedDictionary<uint, uint>();
        uint next = 2;
        var slwt = new List<byte[]>();
        var masterSlwt = new List<byte[]>();
        var notesSlwt = new List<byte[]>();

        if (master is not null)
        {
            uint pid = next++;
            var kids = new List<byte[]> { Rec(0x03EF, 0, new byte[24], 2) };
            if (master.ColorScheme is not null) kids.Add(master.ColorScheme);
            kids.AddRange(master.TextStyles);
            kids.Add(Drawing(master.Shapes, master.Background));
            offsets[pid] = (uint)doc.Length;
            doc.Write(Container(0x03F8, 0, kids.ToArray()));
            masterSlwt.Add(Rec(0x03F3, 0, U32(pid, 0, 0, MasterId, 0)));
        }
        for (int i = 0; i < slides.Count; i++)
        {
            SlideSpec s = slides[i];
            uint pid = next++;
            uint notesId = 0;
            if (s.NotesShapes is not null)
            {
                uint npid = next++;
                notesId = (uint)(0x100 + i);
                offsets[npid] = (uint)doc.Length;
                doc.Write(Container(0x03F0, 0, Rec(0x03F1, 0, U32(256u + (uint)i, 0), 1), Drawing(s.NotesShapes, null)));
                notesSlwt.Add(Rec(0x03F3, 0, U32(npid, 0, 0, notesId, 0)));
            }
            byte[] atom = Rec(0x03EF, 0, Concat(new byte[12], U32(master is null ? 0 : MasterId, notesId), BitConverter.GetBytes(s.Flags), new byte[2]), 2);
            offsets[pid] = (uint)doc.Length;
            doc.Write(Container(0x03EE, 0, new[] { atom }.Concat(s.Extra).Append(Drawing(s.Shapes, s.Background)).ToArray()));
            slwt.Add(Rec(0x03F3, 0, U32(pid, 0, (uint)s.OutlineTexts.Length, 256u + (uint)i, 0)));
            for (int t = 0; t < s.OutlineTexts.Length; t++)
            {
                slwt.Add(TextHeader(0));
                slwt.Add(TextChars(s.OutlineTexts[t]));
                if (t == 0) slwt.AddRange(s.OutlineAtoms);
            }
        }
        byte[] docAtom = Rec(0x03E9, 0, Concat(U32(5760, 4320, 4320, 5760, 1, 2, 0, 0), new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 }), 1);
        byte[] fonts = fontCollection ?? Container(0x07D5, 0,
            Rec(0x0FB7, 0, Concat(Encoding.Unicode.GetBytes("Example Sans".PadRight(32, '\0')), new byte[4])),
            Rec(0x0FB7, 1, Concat(Encoding.Unicode.GetBytes("Example Serif".PadRight(32, '\0')), new byte[4])));
        var docKids = new List<byte[]> { docAtom, Container(0x03F2, 0, fonts) };
        if (masterSlwt.Count > 0) docKids.Add(Container(0x0FF0, 1, masterSlwt.ToArray()));
        docKids.Add(Container(0x0FF0, 0, slwt.ToArray()));
        if (notesSlwt.Count > 0) docKids.Add(Container(0x0FF0, 2, notesSlwt.ToArray()));
        if (docExtras is not null) docKids.AddRange(docExtras);
        offsets[1] = (uint)doc.Length;
        doc.Write(Container(0x03E8, 0, docKids.ToArray()));
        uint cryptId = 0;
        if (encrypt is not null)
        {
            // [MS-PPT] §2.3.7: a persist object holding the CryptSession10Container (recVer 0xF), data = EncryptionHeader.
            cryptId = next++;
            offsets[cryptId] = (uint)doc.Length;
            doc.Write(Rec(0x2F14, 0, encrypt.Header(), 0xF));
        }

        uint pdOffset = (uint)doc.Length;
        var pd = new MemoryStream();
        pd.Write(BitConverter.GetBytes(1u | ((uint)offsets.Count << 20)));
        foreach (var kv in offsets) pd.Write(BitConverter.GetBytes(kv.Value));
        doc.Write(Rec(0x1772, 0, pd.ToArray()));
        uint editOffset = (uint)doc.Length;
        doc.Write(Rec(0x0FF5, 0, encrypt is null ? U32(256, 0x03000000, 0, pdOffset, 1, next, 1) : U32(256, 0x03000000, 0, pdOffset, 1, next, 1, cryptId)));
        byte[] docBytes = doc.ToArray();
        if (encrypt is not null)
        {
            foreach (var (pid, off) in offsets)
                if (pid != cryptId) encrypt.EncryptPersistObject(docBytes, (int)off, pid);
            if (pictures is not null) pictures = encrypt.EncryptPictures(pictures);
        }

        byte[] cu = Rec(0x0FF6, 0, Concat(U32(20, encrypt is null ? 0xE391C05Fu : 0xF3D1C4DFu, editOffset), BitConverter.GetBytes((ushort)0),
            BitConverter.GetBytes((ushort)0x03F4), new byte[] { 3, 0 }, BitConverter.GetBytes((ushort)0), U32(8)));
        var root = new List<CfbContainer.Node>
        {
            new() { Name = "Current User", Type = CfbContainer.TypeStream, Data = cu },
            new() { Name = "PowerPoint Document", Type = CfbContainer.TypeStream, Data = docBytes },
        };
        if (pictures is not null) root.Add(new() { Name = "Pictures", Type = CfbContainer.TypeStream, Data = pictures });
        if (summary is not null) root.Add(new() { Name = "\u0005SummaryInformation", Type = CfbContainer.TypeStream, Data = summary });
        if (docSummary is not null) root.Add(new() { Name = "\u0005DocumentSummaryInformation", Type = CfbContainer.TypeStream, Data = docSummary });
        using var ms = new MemoryStream();
        CfbContainer.Write(ms, root);
        return ms.ToArray();
    }

    /// <summary>StyleTextPropAtom with one paragraph run and the given character runs (count, CFException bytes).</summary>
    public static byte[] StyleRuns(int textLength, byte[] pfException, params (int Count, byte[] Cf)[] chars)
    {
        var ms = new MemoryStream();
        ms.Write(BitConverter.GetBytes((uint)(textLength + 1)));
        ms.Write(BitConverter.GetBytes((ushort)0));
        ms.Write(pfException);
        foreach (var (count, cf) in chars)
        {
            ms.Write(BitConverter.GetBytes((uint)count));
            ms.Write(cf);
        }
        return Rec(0x0FA1, 0, ms.ToArray());
    }

    /// <summary>A minimal SummaryInformation stream with a code page and the title and author as 8-bit strings.</summary>
    /// <summary>1.2.0 tests: a PropertySetStream ([MS-OLEPS] §2.21) with one or two sections, each a list of
    /// (property id, TypedPropertyValue bytes) in order.</summary>
    public static byte[] PropertySetStream(params (Guid Fmtid, (uint Pid, byte[] Value)[] Props)[] sections)
    {
        var built = new List<byte[]>();
        foreach (var (_, props) in sections)
        {
            int headerLen = 8 + props.Length * 8;
            var body = new MemoryStream();
            var index = new List<(uint, uint)>();
            foreach (var (pid, v) in props) { index.Add((pid, (uint)(headerLen + body.Length))); body.Write(v); }
            var section = new MemoryStream();
            section.Write(U32((uint)(headerLen + body.Length), (uint)props.Length));
            foreach (var (pid, off) in index) section.Write(U32(pid, off));
            section.Write(body.ToArray());
            built.Add(section.ToArray());
        }
        var ms = new MemoryStream();
        ms.Write(BitConverter.GetBytes((ushort)0xFFFE));
        ms.Write(BitConverter.GetBytes((ushort)0));
        ms.Write(U32(0x00020006));
        ms.Write(new byte[16]);
        ms.Write(U32((uint)sections.Length));
        uint offset = (uint)(28 + 20 * sections.Length);
        for (int i = 0; i < sections.Length; i++)
        {
            ms.Write(sections[i].Fmtid.ToByteArray());
            ms.Write(U32(offset));
            offset += (uint)built[i].Length;
        }
        foreach (byte[] s in built) ms.Write(s);
        return ms.ToArray();
    }

    public static byte[] Summary(int codePage, byte[] title, byte[] author)
    {
        var props = new List<(uint Pid, byte[] Value)>
        {
            (1, Concat(U32(2), BitConverter.GetBytes((ushort)codePage), new byte[2])),
            (2, Concat(U32(0x1E, (uint)title.Length + 1), title, new byte[] { 0 }, new byte[(4 - (title.Length + 1) % 4) % 4])),
            (4, Concat(U32(0x1E, (uint)author.Length + 1), author, new byte[] { 0 }, new byte[(4 - (author.Length + 1) % 4) % 4])),
        };
        int headerLen = 8 + props.Count * 8;
        var section = new MemoryStream();
        var body = new MemoryStream();
        var index = new List<(uint, uint)>();
        foreach (var (pid, v) in props) { index.Add((pid, (uint)(headerLen + body.Length))); body.Write(v); }
        section.Write(U32((uint)(headerLen + body.Length), (uint)props.Count));
        foreach (var (pid, off) in index) section.Write(U32(pid, off));
        section.Write(body.ToArray());
        var ms = new MemoryStream();
        ms.Write(BitConverter.GetBytes((ushort)0xFFFE));
        ms.Write(BitConverter.GetBytes((ushort)0));
        ms.Write(U32(0x00020006));
        ms.Write(new byte[16]);
        ms.Write(U32(1));
        ms.Write(new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9").ToByteArray());
        ms.Write(U32(48));
        ms.Write(section.ToArray());
        return ms.ToArray();
    }
}

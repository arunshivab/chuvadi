using System.Buffers.Binary;
using System.Diagnostics;
using Chuvadi.Internal.Crypto;
using static Chuvadi.Slides.Legacy.Tests.PptBuilder;

namespace Chuvadi.Slides.Legacy.Tests;

/// <summary>
/// Regression tests for the .ppt findings of the independent security review (27 Nov 2026). Each builds the input the
/// review demonstrated (two of them crashed the process with a stack overflow) and checks the bounded result, on a
/// 256 KB thread where the review used one.
/// </summary>
public class PptSecurityReviewTests
{
    private static void OnSmallStack(Action a)
    {
        Exception? err = null;
        var t = new Thread(() => { try { a(); } catch (Exception ex) { err = ex; } }, 256 * 1024);
        t.Start();
        t.Join();
        if (err is not null) throw err;
    }

    // ---- Title masters that follow each other ---------------------------------------------------------------------

    /// <summary>A deck whose one slide follows title master 0, which follows title master 1, and so on to n-1, which
    /// names a master that does not exist (or, with <paramref name="loop"/>, master 0 again).</summary>
    private static byte[] MasterChain(int n, bool loop = false)
    {
        var doc = new MemoryStream();
        var offsets = new SortedDictionary<uint, uint>();
        var masterSlwt = new List<byte[]>();
        for (int i = 0; i < n; i++)
        {
            uint pid = (uint)(10 + i);
            uint parent = loop && i == n - 1 ? MasterId : (uint)(MasterId + i + 1);
            byte[] atom = Rec(0x03EF, 0, Concat(new byte[12], U32(parent, 0), BitConverter.GetBytes((ushort)7), new byte[2]), 2);
            offsets[pid] = (uint)doc.Length;
            doc.Write(Container(0x03EE, 0, atom));
            masterSlwt.Add(Rec(0x03F3, 0, U32(pid, 0, 0, (uint)(MasterId + i), 0)));
        }
        uint spid = 2;
        byte[] satom = Rec(0x03EF, 0, Concat(new byte[12], U32(MasterId, 0), BitConverter.GetBytes((ushort)7), new byte[2]), 2);
        offsets[spid] = (uint)doc.Length;
        doc.Write(Container(0x03EE, 0, satom));
        byte[] docAtom = Rec(0x03E9, 0, Concat(U32(5760, 4320, 4320, 5760, 1, 2, 0, 0), new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 }), 1);
        byte[] document = Container(0x03E8, 0, docAtom, Container(0x0FF0, 1, masterSlwt.ToArray()),
            Container(0x0FF0, 0, Rec(0x03F3, 0, U32(spid, 0, 0, 256, 0))));
        offsets[1] = (uint)doc.Length;
        doc.Write(document);
        uint pdOffset = (uint)doc.Length;
        var pd = new MemoryStream();
        pd.Write(BitConverter.GetBytes(1u | (2u << 20)));
        pd.Write(BitConverter.GetBytes(offsets[1]));
        pd.Write(BitConverter.GetBytes(offsets[2]));
        for (int k = 0; k < n;)
        {
            int run = Math.Min(4095, n - k);
            pd.Write(BitConverter.GetBytes((uint)(10 + k) | ((uint)run << 20)));
            for (int j = 0; j < run; j++) pd.Write(BitConverter.GetBytes(offsets[(uint)(10 + k + j)]));
            k += run;
        }
        doc.Write(Rec(0x1772, 0, pd.ToArray()));
        uint editOffset = (uint)doc.Length;
        doc.Write(Rec(0x0FF5, 0, U32(256, 0x03000000, 0, pdOffset, 1, (uint)(10 + n), 1)));
        byte[] cu = Rec(0x0FF6, 0, Concat(U32(20, 0xE391C05Fu, editOffset), BitConverter.GetBytes((ushort)0),
            BitConverter.GetBytes((ushort)0x03F4), new byte[] { 3, 0 }, BitConverter.GetBytes((ushort)0), U32(8)));
        var ms = new MemoryStream();
        CfbContainer.Write(ms, new List<CfbContainer.Node>
        {
            new() { Name = "Current User", Type = CfbContainer.TypeStream, Data = cu },
            new() { Name = "PowerPoint Document", Type = CfbContainer.TypeStream, Data = doc.ToArray() },
        });
        return ms.ToArray();
    }

    [Fact]
    public void A_long_chain_of_title_masters_is_refused_at_the_style_chain_limit_without_recursing()
    {
        byte[] file = MasterChain(250);
        OnSmallStack(() =>
        {
            var ex = Assert.Throws<SlidesSecurityLimitException>(() => LegacySlides.Load(new MemoryStream(file)));
            Assert.Equal(SlidesLimit.StyleChainDepth, ex.Limit);
        });
        // With no limit at all, the walk is a loop, not recursion: still no stack overflow.
        OnSmallStack(() =>
        {
            using Presentation p = LegacySlides.Load(new MemoryStream(file), null, new SlidesReadOptions { MaxStyleChainDepth = null });
            Assert.Single(p.Slides);
        });
    }

    [Fact]
    public void A_short_chain_of_title_masters_and_a_loop_of_them_both_load()
    {
        using (Presentation p = LegacySlides.Load(new MemoryStream(MasterChain(5)))) Assert.Single(p.Slides);
        using (Presentation p = LegacySlides.Load(new MemoryStream(MasterChain(5, loop: true)))) Assert.Single(p.Slides);
    }

    // ---- Password-protected .ppt: nested FBSE records in the Pictures stream ---------------------------------------

    private static byte[] NestedFbse(int depth)
    {
        var e = new PptTestEncryption("pw");
        byte[] key0 = e.Key(0);
        int levelSize = 8 + 36;
        int total = levelSize * depth + 8 + 17;
        var plain = new byte[total];
        var fields = new List<(int At, int Len)>();
        int p = 0;
        for (int i = 0; i < depth; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(plain.AsSpan(p), 0x0002);
            BinaryPrimitives.WriteUInt16LittleEndian(plain.AsSpan(p + 2), 0xF007);
            BinaryPrimitives.WriteUInt32LittleEndian(plain.AsSpan(p + 4), (uint)(total - p - 8));
            fields.Add((p, 8));
            int q = p + 8;
            foreach (int f in new[] { 1, 1, 16, 2, 4, 4, 4, 1, 1, 1, 1 }) { fields.Add((q, f)); q += f; }
            p = q;
        }
        BinaryPrimitives.WriteUInt16LittleEndian(plain.AsSpan(p), (ushort)(0x6E0 << 4));
        BinaryPrimitives.WriteUInt16LittleEndian(plain.AsSpan(p + 2), 0xF01E);
        BinaryPrimitives.WriteUInt32LittleEndian(plain.AsSpan(p + 4), 17);
        fields.Add((p, 8));
        fields.Add((p + 8, 16));
        fields.Add((p + 24, 1));
        foreach (var (at, len) in fields) PptTestEncryption.Rc4(key0, plain.AsSpan(at, len));

        byte[] deck = BuildFull(new[] { new SlideSpec() }, encrypt: e);
        Dictionary<string, byte[]> streams = CfbContainer.Read(new MemoryStream(deck));
        var ms = new MemoryStream();
        CfbContainer.Write(ms, new List<CfbContainer.Node>
        {
            new() { Name = "Current User", Type = CfbContainer.TypeStream, Data = streams["Current User"] },
            new() { Name = "PowerPoint Document", Type = CfbContainer.TypeStream, Data = streams["PowerPoint Document"] },
            new() { Name = "Pictures", Type = CfbContainer.TypeStream, Data = plain },
        });
        return ms.ToArray();
    }

    [Fact]
    public void Nested_FBSE_records_in_an_encrypted_Pictures_stream_do_not_recurse()
    {
        byte[] file = NestedFbse(5_000);
        OnSmallStack(() =>
        {
            using Presentation p = LegacySlides.Load(new MemoryStream(file), "pw");
            Assert.Single(p.Slides);
        });
    }

    // ---- Password-protected .ppt: overlapping persist objects are refused before their bodies are decrypted --------

    [Fact]
    public void Overlapping_persist_objects_are_refused_before_the_work_grows_with_their_number()
    {
        // Objects 2..n+1 at offsets 0, 8, 16, ...: each claims to run to the document record, so all overlap. Their
        // headers are crafted so that each decrypts to that length when read in offset order.
        const int n = 2_000;
        var e = new PptTestEncryption("pw");
        var doc = new MemoryStream();
        doc.Write(new byte[8 * n + (1 << 20)]);
        uint docOff = (uint)doc.Length;
        byte[] docAtom = Rec(0x03E9, 0, Concat(U32(5760, 4320, 4320, 5760, 1, 2, 0, 0), new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 }), 1);
        doc.Write(Container(0x03E8, 0, docAtom));
        uint cryptId = n + 2;
        uint cryptOff = (uint)doc.Length;
        doc.Write(Rec(0x2F14, 0, e.Header(), 0xF));
        uint pdOffset = (uint)doc.Length;
        var pd = new MemoryStream();
        pd.Write(BitConverter.GetBytes(1u | (1u << 20)));
        pd.Write(BitConverter.GetBytes(docOff));
        pd.Write(BitConverter.GetBytes(2u | ((uint)n << 20)));
        for (int j = 0; j < n; j++) pd.Write(BitConverter.GetBytes((uint)(8 * j)));
        pd.Write(BitConverter.GetBytes(cryptId | (1u << 20)));
        pd.Write(BitConverter.GetBytes(cryptOff));
        doc.Write(Rec(0x1772, 0, pd.ToArray()));
        uint editOffset = (uint)doc.Length;
        doc.Write(Rec(0x0FF5, 0, U32(256, 0x03000000, 0, pdOffset, 1, cryptId + 1, 1, cryptId)));
        byte[] d = doc.ToArray();
        e.EncryptPersistObject(d, (int)docOff, 1);
        // Each header must decrypt to its length at its turn, after the bodies of the objects before it (which cover it)
        // were decrypted in place: keep the keystream those bodies apply to the header region, and fold it in.
        int headers = 8 * n;
        var mask = new byte[headers];
        for (int i = 0; i < n; i++)
        {
            int off = 8 * i;
            uint bodyLen = (uint)(docOff - off - 8);
            var desired = new byte[8];
            BinaryPrimitives.WriteUInt16LittleEndian(desired, 0x000F);
            BinaryPrimitives.WriteUInt16LittleEndian(desired.AsSpan(2), 0x1000);
            BinaryPrimitives.WriteUInt32LittleEndian(desired.AsSpan(4), bodyLen);
            var ks = new byte[8 + Math.Max(0, headers - off - 8)];
            PptTestEncryption.Rc4(e.Key((uint)(2 + i)), ks);   // RC4 over zeros: the keystream
            for (int b = 0; b < 8; b++) d[off + b] = (byte)(desired[b] ^ ks[b] ^ mask[off + b]);
            for (int b = 8; b < ks.Length; b++) mask[off + b] ^= ks[b];
        }
        byte[] cu = Rec(0x0FF6, 0, Concat(U32(20, 0xF3D1C4DFu, editOffset), BitConverter.GetBytes((ushort)0),
            BitConverter.GetBytes((ushort)0x03F4), new byte[] { 3, 0 }, BitConverter.GetBytes((ushort)0), U32(8)));
        var ms = new MemoryStream();
        CfbContainer.Write(ms, new List<CfbContainer.Node>
        {
            new() { Name = "Current User", Type = CfbContainer.TypeStream, Data = cu },
            new() { Name = "PowerPoint Document", Type = CfbContainer.TypeStream, Data = d },
        });
        var sw = Stopwatch.StartNew();
        var ex = Assert.Throws<SlidesFormatException>(() => LegacySlides.Load(new MemoryStream(ms.ToArray()), "pw"));
        Assert.Contains("overlap", ex.Message);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), "took " + sw.Elapsed);
    }

    // ---- A master's shapes are built once per colour scheme and shared ----------------------------------------------

    [Fact]
    public void A_masters_shapes_are_shared_by_slides_with_the_same_scheme_and_rebuilt_for_a_slide_with_its_own()
    {
        byte[] logo = Shape(1, 2050, 0xA00, SmallAnchor(500, 0, 100, 576), Fopt((0x0181, 0x08000004)));
        var master = new MasterSpec
        {
            ColorScheme = Scheme(0xFFFFFF, 0x000000, 0x808080, 0x1F2A44, 0x336699, 0xCC6633, 0x0000EE, 0x551A8B),
            Shapes = new[] { logo },
        };
        byte[] own = Scheme(0xFFFFFF, 0x000000, 0x808080, 0x1F2A44, 0x00FF00, 0xCC6633, 0x0000EE, 0x551A8B);
        using Presentation p = Load(BuildFull(new[]
        {
            new SlideSpec(),
            new SlideSpec(),
            new SlideSpec { Flags = 0x5, Extra = new[] { own } },   // follows the master's objects, not its scheme
        }, master));
        Assert.Same(p.Slides[0].Shapes[0], p.Slides[1].Shapes[0]);
        Assert.NotSame(p.Slides[0].Shapes[0], p.Slides[2].Shapes[0]);
        Assert.Equal("#336699", ((SolidFill)((AutoShape)p.Slides[0].Shapes[0]).Fill).Color.ToHex());
        Assert.Equal("#00FF00", ((SolidFill)((AutoShape)p.Slides[2].Shapes[0]).Fill).Color.ToHex());
    }
}

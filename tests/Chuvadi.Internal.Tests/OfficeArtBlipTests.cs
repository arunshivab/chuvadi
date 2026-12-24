using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Chuvadi.Internal.OfficeArt;

namespace Chuvadi.Internal.Tests;

public class OfficeArtBlipTests
{
    private static byte[] Rec(int ver, int inst, ushort type, byte[] body)
    {
        var b = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)(ver | (inst << 4)));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), (uint)body.Length);
        body.CopyTo(b, 8);
        return b;
    }

    private static byte[] Uid(int seed) => Enumerable.Range(0, 16).Select(i => (byte)(seed + i)).ToArray();

    internal static byte[] RasterBlip(ushort type, int inst, byte[] data, bool twoUids = false, byte tag = 0xFF) =>
        Rec(0, inst + (twoUids ? 1 : 0), type, Uid(1).Concat(twoUids ? Uid(50) : Array.Empty<byte>()).Append(tag).Concat(data).ToArray());

    internal static byte[] MetaBlip(ushort type, int inst, byte[] metafile, bool compress, bool twoUids = false, uint? declaredSize = null)
    {
        byte[] stored = metafile;
        if (compress)
        {
            var ms = new MemoryStream();
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(metafile);
            stored = ms.ToArray();
        }
        var h = new byte[34];
        BinaryPrimitives.WriteUInt32LittleEndian(h, declaredSize ?? (uint)metafile.Length);
        BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(4), -1);
        BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(8), 2);
        BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(12), 300);
        BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(16), 400);
        BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(20), 914400);
        BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(24), 457200);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(28), (uint)stored.Length);
        h[32] = compress ? (byte)0x00 : (byte)0xFE;
        h[33] = 0xFE;
        return Rec(0, inst + (twoUids ? 1 : 0), type, Uid(1).Concat(twoUids ? Uid(50) : Array.Empty<byte>()).Concat(h).Concat(stored).ToArray());
    }

    internal static byte[] Fbse(byte bt, byte[]? embedded, uint delay = 0xFFFFFFFF, string name = "", uint refs = 1)
    {
        var nameBytes = name.Length == 0 ? Array.Empty<byte>() : Encoding.Unicode.GetBytes(name + "\0");
        var body = new byte[36 + nameBytes.Length + (embedded?.Length ?? 0)];
        body[0] = bt; body[1] = bt;
        Uid(9).CopyTo(body, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(18), 0xFF);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(20), (uint)(embedded?.Length ?? 1234));
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(24), refs);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(28), delay);
        body[33] = (byte)nameBytes.Length;
        nameBytes.CopyTo(body, 36);
        embedded?.CopyTo(body, 36 + nameBytes.Length);
        return Rec(2, bt, 0xF007, body);
    }

    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };
    private static readonly byte[] Emf = Enumerable.Range(0, 5000).Select(i => (byte)(i % 7)).ToArray();

    [Fact]
    public void EveryBlipType()
    {
        var cases = new (byte[] rec, OfficeArtBlipType kind, string ct, bool two)[]
        {
            (RasterBlip(0xF01E, 0x6E0, Png), OfficeArtBlipType.Png, "image/png", false),
            (RasterBlip(0xF01E, 0x6E0, Png, twoUids: true), OfficeArtBlipType.Png, "image/png", true),
            (RasterBlip(0xF01D, 0x46A, Png), OfficeArtBlipType.Jpeg, "image/jpeg", false),
            (RasterBlip(0xF01D, 0x46A, Png, true), OfficeArtBlipType.Jpeg, "image/jpeg", true),
            (RasterBlip(0xF01D, 0x6E2, Png), OfficeArtBlipType.CmykJpeg, "image/jpeg", false),
            (RasterBlip(0xF01D, 0x6E2, Png, true), OfficeArtBlipType.CmykJpeg, "image/jpeg", true),
            (RasterBlip(0xF01F, 0x7A8, Png), OfficeArtBlipType.Dib, "image/bmp", false),
            (RasterBlip(0xF029, 0x6E4, Png, true), OfficeArtBlipType.Tiff, "image/tiff", true),
        };
        foreach (var (rec, kind, ct, two) in cases)
        {
            var b = OfficeArtBlipReader.ReadBlip(rec, 0);
            Assert.Equal(kind, b.Kind);
            Assert.Equal(ct, b.ContentType);
            Assert.False(b.IsMetafile);
            Assert.Equal(0xFF, b.Tag);
            Assert.Equal(Uid(1), b.Uid1);
            Assert.Equal(two ? Uid(50) : Array.Empty<byte>(), b.Uid2);
            Assert.Equal(Png, b.StoredData.ToArray());
            Assert.Equal(Png, b.GetPictureBytes());
            Assert.Equal(rec.Length, b.RecordLength);
        }
    }

    [Theory]
    [InlineData(0xF01A, 0x3D4, true)]
    [InlineData(0xF01A, 0x3D4, false)]
    [InlineData(0xF01B, 0x216, true)]
    [InlineData(0xF01C, 0x542, false)]
    public void Metafiles(int type, int inst, bool compress)
    {
        foreach (bool two in new[] { false, true })
        {
            var rec = MetaBlip((ushort)type, inst, Emf, compress, two);
            var b = OfficeArtBlipReader.ReadBlip(rec, 0);
            Assert.True(b.IsMetafile);
            Assert.Equal(compress, b.IsCompressed);
            Assert.Equal((uint)Emf.Length, b.MetafileSize);
            Assert.Equal(-1, b.BoundsLeft);
            Assert.Equal(2, b.BoundsTop);
            Assert.Equal(300, b.BoundsRight);
            Assert.Equal(400, b.BoundsBottom);
            Assert.Equal(914400, b.SizeXEmu);
            Assert.Equal(457200, b.SizeYEmu);
            Assert.Equal(0xFE, b.Filter);
            Assert.Equal((uint)b.StoredData.Length, b.CompressedSize);
            Assert.Equal(Emf, b.GetPictureBytes());
        }
    }

    [Fact]
    public void CompressionErrorsAndLimits()
    {
        var bigger = OfficeArtBlipReader.ReadBlip(MetaBlip(0xF01A, 0x3D4, Emf, true, declaredSize: 4000), 0);
        Assert.Equal(OfficeArtError.InvalidCompression, Assert.Throws<OfficeArtFormatException>(() => bigger.GetPictureBytes()).Error);
        var smaller = OfficeArtBlipReader.ReadBlip(MetaBlip(0xF01A, 0x3D4, Emf, true, declaredSize: 6000), 0);
        Assert.Equal(OfficeArtError.InvalidCompression, Assert.Throws<OfficeArtFormatException>(() => smaller.GetPictureBytes()).Error);
        var rec = MetaBlip(0xF01A, 0x3D4, Emf, true);
        rec[8 + 16 + 34 + 3] ^= 0xFF; // damage the deflate data
        var damaged = OfficeArtBlipReader.ReadBlip(rec, 0);
        Assert.Equal(OfficeArtError.InvalidCompression, Assert.Throws<OfficeArtFormatException>(() => damaged.GetPictureBytes()).Error);

        // Fuzz regression: some damage surfaces from zlib as ZLibException (an IOException), not InvalidDataException.
        var clean = MetaBlip(0xF01A, 0x3D4, Emf, true);
        for (int i = 8 + 16 + 34; i < clean.Length; i++)
            for (int bit = 0; bit < 8; bit += 3)
            {
                var m = (byte[])clean.Clone();
                m[i] ^= (byte)(1 << bit);
                var blip = OfficeArtBlipReader.ReadBlip(m, 0);
                try { blip.GetPictureBytes(); } catch (OfficeArtFormatException) { }
            }

        // A 100 MB bomb is refused from its declared size, before any inflating.
        var bomb = OfficeArtBlipReader.ReadBlip(MetaBlip(0xF01A, 0x3D4, Emf, true, declaredSize: 100_000_000), 0);
        var ex = Assert.Throws<OfficeArtLimitExceededException>(() => bomb.GetPictureBytes());
        Assert.Equal(OfficeArtLimit.DecompressedBytes, ex.Limit);
        var ok = OfficeArtBlipReader.ReadBlip(MetaBlip(0xF01A, 0x3D4, Emf, true), 0);
        Assert.Throws<OfficeArtLimitExceededException>(() => ok.GetPictureBytes(new OfficeArtLimits { MaxDecompressedBytes = 4999 }));
        Assert.Equal(Emf, ok.GetPictureBytes(new OfficeArtLimits { MaxDecompressedBytes = 5000 }));
        var c = new CancellationTokenSource(); c.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => ok.GetPictureBytes(null, c.Token));

        var big = RasterBlip(0xF01E, 0x6E0, new byte[1000]);
        Assert.Equal(OfficeArtLimit.BlipBytes, Assert.Throws<OfficeArtLimitExceededException>(() => OfficeArtBlipReader.ReadBlip(big, 0, new OfficeArtLimits { MaxBlipBytes = 999 })).Limit);
    }

    [Fact]
    public void BadBlipRecords()
    {
        OfficeArtError Err(byte[] b, long off = 0) => Assert.ThrowsAny<OfficeArtFormatException>(() => OfficeArtBlipReader.ReadBlip(b, off)).Error;
        var png = RasterBlip(0xF01E, 0x6E0, Png);
        Assert.Equal(OfficeArtError.Truncated, Err(png.AsSpan(0, png.Length - 1).ToArray()));
        Assert.Equal(OfficeArtError.Truncated, Err(png.AsSpan(0, 7).ToArray()));
        Assert.Equal(OfficeArtError.Truncated, Err(png, png.Length));
        Assert.Equal(OfficeArtError.Truncated, Err(png, -1));
        var b = (byte[])png.Clone(); b[0] |= 1; // recVer 1
        Assert.Equal(OfficeArtError.InvalidRecord, Err(b));
        Assert.Equal(OfficeArtError.InvalidRecord, Err(RasterBlip(0xF01E, 0x46A, Png)));   // PNG with a JPEG instance
        Assert.Equal(OfficeArtError.InvalidRecord, Err(RasterBlip(0xF01D, 0x6E0, Png)));   // JPEG with a PNG instance
        Assert.Equal(OfficeArtError.InvalidRecord, Err(RasterBlip(0xF020, 0x6E4, Png)));   // not a BLIP type
        Assert.Equal(OfficeArtError.InvalidRecord, Err(Rec(0, 0x6E1, 0xF01E, new byte[20]))); // two UIDs need 33 bytes
        Assert.Equal(OfficeArtError.InvalidRecord, Err(Rec(0, 0x3D4, 0xF01A, new byte[49]))); // a metafile needs 50
        var huge = (byte[])png.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(huge.AsSpan(4), 0xFFFFFFF0);
        Assert.Equal(OfficeArtError.LimitExceeded, Err(huge));
        Assert.Equal(OfficeArtError.Truncated, Assert.ThrowsAny<OfficeArtFormatException>(() => OfficeArtBlipReader.ReadBlip(huge, 0, OfficeArtLimits.ForTrustedInput())).Error);
    }

    [Fact]
    public void BStoreContainerWithEmbeddedAndDelayedBlips()
    {
        var emb = RasterBlip(0xF01E, 0x6E0, Png);
        var entries = Fbse(6, emb, name: "pic1").Concat(Fbse(2, null, delay: 4096)).Concat(Fbse(0, null, refs: 0)).ToArray();
        var container = Rec(0xF, 3, 0xF001, entries);
        var data = new byte[10].Concat(container).ToArray();
        var list = OfficeArtBlipReader.ReadBStoreContainer(data, 10);
        Assert.Equal(3, list.Count);
        Assert.Equal(1, list[0].Index);
        Assert.Equal(OfficeArtBlipType.Png, list[0].BlipTypeWin32);
        Assert.Equal("pic1", list[0].Name);
        Assert.Equal(Png, list[0].EmbeddedBlip!.GetPictureBytes());
        Assert.Equal(0xFFFFFFFFu, list[0].DelayOffset);
        Assert.Equal(Uid(9), list[0].Uid);
        Assert.Null(list[1].EmbeddedBlip);
        Assert.Equal(4096u, list[1].DelayOffset);
        Assert.Equal(OfficeArtBlipType.Emf, list[1].RecInstanceType);
        Assert.Equal(0u, list[2].RefCount);
        Assert.Equal(10 + 8, list[0].Offset);

        Assert.Equal(OfficeArtLimit.Entries, Assert.Throws<OfficeArtLimitExceededException>(() => OfficeArtBlipReader.ReadBStoreContainer(container, 0, new OfficeArtLimits { MaxEntries = 2 })).Limit);
        var c = new CancellationTokenSource(); c.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => OfficeArtBlipReader.ReadBStoreContainer(container, 0, null, c.Token));
    }

    [Fact]
    public void BadBStoreRecords()
    {
        OfficeArtError Err(byte[] b) => Assert.ThrowsAny<OfficeArtFormatException>(() => OfficeArtBlipReader.ReadBStoreContainer(b)).Error;
        Assert.Equal(OfficeArtError.InvalidRecord, Err(Rec(0x0, 0, 0xF001, Array.Empty<byte>())));
        Assert.Equal(OfficeArtError.InvalidRecord, Err(Rec(0xF, 0, 0xF000, Array.Empty<byte>())));
        var good = Rec(0xF, 1, 0xF001, Fbse(6, null));
        Assert.Equal(OfficeArtError.Truncated, Err(good.AsSpan(0, good.Length - 1).ToArray()));
        var f = Fbse(6, null);
        f[0] = 0x3; // FBSE recVer 3
        Assert.Equal(OfficeArtError.InvalidRecord, Err(Rec(0xF, 1, 0xF001, f)));
        f = Fbse(6, null, name: "ab");
        f[8 + 33] = 7; // odd name length
        Assert.Equal(OfficeArtError.InvalidRecord, Err(Rec(0xF, 1, 0xF001, f)));
        f = Fbse(6, null);
        f[8 + 33] = 200; // longer than the record
        Assert.Equal(OfficeArtError.InvalidRecord, Err(Rec(0xF, 1, 0xF001, f)));
        Assert.Equal(OfficeArtError.InvalidRecord, Err(Rec(0xF, 1, 0xF001, Rec(2, 6, 0xF007, new byte[35]))));
        Assert.Equal(OfficeArtError.InvalidRecord, Err(Rec(0xF, 1, 0xF001, RasterBlip(0xF01E, 0x6E0, Png))));
        // An embedded BLIP that leaves bytes over.
        f = Fbse(6, RasterBlip(0xF01E, 0x6E0, Png).Concat(new byte[3]).ToArray());
        Assert.Equal(OfficeArtError.InvalidRecord, Err(Rec(0xF, 1, 0xF001, f)));
    }

    [Fact]
    public void DelayStream()
    {
        var s = RasterBlip(0xF01E, 0x6E0, Png).Concat(MetaBlip(0xF01B, 0x216, Emf, true)).Concat(Fbse(5, null)).Concat(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 1 }).ToArray();
        var blocks = OfficeArtBlipReader.ReadBStoreDelay(s, out int trailing);
        Assert.Equal(3, blocks.Count);
        Assert.Equal(OfficeArtBlipType.Png, blocks[0].Blip!.Kind);
        Assert.Equal(0, blocks[0].Offset);
        Assert.Equal(Emf, blocks[1].Blip!.GetPictureBytes());
        Assert.NotNull(blocks[2].Fbse);
        Assert.Equal(s.Length - 9, trailing);
        // ReadBlip at an FBSE's delay offset.
        Assert.Equal(OfficeArtBlipType.Wmf, OfficeArtBlipReader.ReadBlip(s, blocks[1].Offset).Kind);
        Assert.Throws<OfficeArtLimitExceededException>(() => OfficeArtBlipReader.ReadBStoreDelay(s, out _, new OfficeArtLimits { MaxEntries = 1 }));
    }

    [Fact]
    public void BmpFiles()
    {
        // 24-bit BITMAPINFOHEADER: pixels right after the 40-byte header.
        var dib = new byte[40 + 12];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, 40);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14), 24);
        var bmp = OfficeArtBlip.CreateBmpFile(dib);
        Assert.Equal((byte)'B', bmp[0]);
        Assert.Equal((byte)'M', bmp[1]);
        Assert.Equal((uint)bmp.Length, BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(2)));
        Assert.Equal(54u, BinaryPrimitives.ReadUInt32LittleEndian(bmp.AsSpan(10)));
        Assert.Equal(dib, bmp.AsSpan(14).ToArray());
        // 8-bit with a full palette.
        dib = new byte[40 + 1024 + 4];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, 40);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14), 8);
        Assert.Equal(54u + 1024, BinaryPrimitives.ReadUInt32LittleEndian(OfficeArtBlip.CreateBmpFile(dib).AsSpan(10)));
        // 8-bit, 16 colours used.
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(32), 16);
        Assert.Equal(54u + 64, BinaryPrimitives.ReadUInt32LittleEndian(OfficeArtBlip.CreateBmpFile(dib).AsSpan(10)));
        // 32-bit BI_BITFIELDS: three masks after the header.
        dib = new byte[40 + 12 + 4];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, 40);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(16), 3);
        Assert.Equal(66u, BinaryPrimitives.ReadUInt32LittleEndian(OfficeArtBlip.CreateBmpFile(dib).AsSpan(10)));
        // BITMAPCOREHEADER, 1-bit: two 3-byte palette entries.
        dib = new byte[12 + 6 + 4];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, 12);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(10), 1);
        Assert.Equal(14u + 12 + 6, BinaryPrimitives.ReadUInt32LittleEndian(OfficeArtBlip.CreateBmpFile(dib).AsSpan(10)));
        // Bad headers.
        Assert.Throws<OfficeArtFormatException>(() => OfficeArtBlip.CreateBmpFile(new byte[5]));
        var bad = new byte[40]; BinaryPrimitives.WriteUInt32LittleEndian(bad, 20);
        Assert.Throws<OfficeArtFormatException>(() => OfficeArtBlip.CreateBmpFile(bad));
        bad = new byte[44]; BinaryPrimitives.WriteUInt32LittleEndian(bad, 40); BinaryPrimitives.WriteUInt16LittleEndian(bad.AsSpan(14), 8);
        Assert.Throws<OfficeArtFormatException>(() => OfficeArtBlip.CreateBmpFile(bad)); // palette missing
        bad = new byte[44]; BinaryPrimitives.WriteUInt32LittleEndian(bad, 40); BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(32), 0xFFFFFFFF);
        Assert.Throws<OfficeArtFormatException>(() => OfficeArtBlip.CreateBmpFile(bad));
    }

    [Fact]
    public void Fuzz_OnlyItsOwnExceptions()
    {
        var corpus = new[]
        {
            Rec(0xF, 3, 0xF001, Fbse(6, RasterBlip(0xF01E, 0x6E0, Png), name: "n").Concat(Fbse(2, MetaBlip(0xF01A, 0x3D4, Emf, true))).Concat(Fbse(5, null, 100)).ToArray()),
            RasterBlip(0xF01E, 0x6E0, Png).Concat(MetaBlip(0xF01B, 0x216, Emf, true, true)).Concat(RasterBlip(0xF01F, 0x7A8, new byte[60])).ToArray(),
        };
        int seconds = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_FUZZ_SECONDS"), out var s) ? Math.Max(1, s / 4) : 5;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int start = Environment.TickCount;
        long cases = 0;
        // wall-clock: fuzz time budget
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            int seed = start + (int)cases++;
            var rnd = new Random(seed);
            var b = (byte[])corpus[rnd.Next(corpus.Length)].Clone();
            for (int k = rnd.Next(1, 6); k > 0; k--)
            {
                int at = rnd.Next(b.Length);
                if (rnd.Next(3) == 0 && at + 4 <= b.Length) BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), (uint)rnd.Next(-2, 70000));
                else b[at] = (byte)rnd.Next(256);
            }
            if (rnd.Next(5) == 0) b = b.AsSpan(0, rnd.Next(b.Length)).ToArray();
            try
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                try
                {
                    foreach (var f in OfficeArtBlipReader.ReadBStoreContainer(b))
                        f.EmbeddedBlip?.GetPictureBytes();
                }
                catch (OfficeArtFormatException) { }
                foreach (var blk in OfficeArtBlipReader.ReadBStoreDelay(b, out _))
                {
                    try { blk.Blip?.GetPictureBytes(); } catch (OfficeArtFormatException) { }
                    if (blk.Blip?.Kind == OfficeArtBlipType.Dib)
                        try { OfficeArtBlip.CreateBmpFile(blk.Blip.StoredData.Span); } catch (OfficeArtFormatException) { }
                }
                Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < (4L << 20) + 64 * b.Length, "seed " + seed);
            }
            catch (OfficeArtFormatException) { }
            catch (Exception ex) { Assert.Fail("Seed " + seed + ": " + ex); }
        }
        Assert.True(cases > 1000);
    }
}

/// <summary>
/// Real Office files from Apache POI's test-data (Apache-2.0; not committed here), when CHUVADI_POI_TEST_DATA names a
/// folder holding slideshow/pictures.ppt and document/testPictures.doc, two_images.doc, vector_image.doc.
/// </summary>
public class OfficeArtBlipRealFileTests
{
    private static string? Root => Environment.GetEnvironmentVariable("CHUVADI_POI_TEST_DATA");

    private static void CheckSignature(OfficeArtBlip b, byte[] pic)
    {
        switch (b.Kind)
        {
            case OfficeArtBlipType.Png: Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, pic[..4]); break;
            case OfficeArtBlipType.Jpeg: case OfficeArtBlipType.CmykJpeg: Assert.Equal(new byte[] { 0xFF, 0xD8 }, pic[..2]); break;
            case OfficeArtBlipType.Emf:
                Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(pic));
                Assert.Equal(" EMF"u8.ToArray(), pic[40..44]);
                break;
            case OfficeArtBlipType.Wmf:
                Assert.True(pic[..4].SequenceEqual(new byte[] { 0xD7, 0xCD, 0xC6, 0x9A }) || pic[..2].SequenceEqual(new byte[] { 1, 0 }) || pic[..2].SequenceEqual(new byte[] { 2, 0 }));
                break;
            case OfficeArtBlipType.Dib: Assert.Equal((byte)'B', OfficeArt.OfficeArtBlip.CreateBmpFile(pic)[0]); break;
        }
    }

    [Fact]
    public void PptPicturesStream()
    {
        if (Root is null) return;
        using var r = Cfb.CfbReader.Open(File.ReadAllBytes(Path.Combine(Root, "slideshow", "pictures.ppt")));
        var pictures = r.ReadAll(r.Find("Pictures")!);
        var blocks = OfficeArtBlipReader.ReadBStoreDelay(pictures, out int trailing);
        Assert.NotEmpty(blocks);
        Assert.Equal(pictures.Length, trailing);
        var kinds = new HashSet<OfficeArtBlipType>();
        foreach (var blk in blocks)
        {
            var b = blk.Blip!;
            kinds.Add(b.Kind);
            CheckSignature(b, b.GetPictureBytes());
        }
        // POI's pictures.ppt holds one picture of each kind.
        Assert.Superset(new HashSet<OfficeArtBlipType> { OfficeArtBlipType.Png, OfficeArtBlipType.Jpeg, OfficeArtBlipType.Emf, OfficeArtBlipType.Wmf }, kinds);
    }

    [Theory]
    [InlineData("testPictures.doc")]
    [InlineData("two_images.doc")]
    [InlineData("vector_image.doc")]
    public void DocDataStreamPictures(string file)
    {
        if (Root is null) return;
        using var r = Cfb.CfbReader.Open(File.ReadAllBytes(Path.Combine(Root, "document", file)));
        var data = r.ReadAll(r.Find("Data")!);
        int found = 0;
        for (int i = 0; i + 8 <= data.Length; i++)
        {
            if (BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i + 2)) != 0xF007 || (data[i] & 0xF) != 2) continue;
            OfficeArtFbse f;
            try { f = OfficeArtBlipReader.ReadBStoreDelay(data.AsMemory(i), out _)[0].Fbse!; }
            catch (OfficeArtFormatException) { continue; }
            if (f.EmbeddedBlip is null) continue;
            CheckSignature(f.EmbeddedBlip, f.EmbeddedBlip.GetPictureBytes());
            found++;
            i += 7;
        }
        Assert.True(found > 0, file + ": no embedded BLIPs found");
    }
}

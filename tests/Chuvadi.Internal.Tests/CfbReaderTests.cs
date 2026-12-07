using System.Security.Cryptography;
using Chuvadi.Internal.Cfb;
using Chuvadi.Internal.Crypto;

namespace Chuvadi.Internal.Tests;

public class CfbReaderTests
{
    private static readonly int[] Sizes = { 0, 1, 63, 64, 65, 511, 512, 513, 4095, 4096, 4097, 100_000 };

    private static CfbTestBuilder Sample(int version, bool reverse = false)
    {
        var b = new CfbTestBuilder { Version = version, ReverseStreamSectors = reverse };
        for (int i = 0; i < Sizes.Length; i++) b.Stream("s" + Sizes[i], CfbTestBuilder.Pattern(Sizes[i], i));
        b.Stream("\u0005SummaryInformation", CfbTestBuilder.Pattern(300, 99));
        b.Stream("_VBA_PROJECT_CUR/VBA/dir", CfbTestBuilder.Pattern(5000, 7));
        b.Stream("_VBA_PROJECT_CUR/VBA/Module1", CfbTestBuilder.Pattern(10, 8));
        b.Stream("_VBA_PROJECT_CUR/PROJECT", CfbTestBuilder.Pattern(700, 9));
        b.Stream("a/b/c/deep", CfbTestBuilder.Pattern(4500, 10));
        b.Stream("other/dir", CfbTestBuilder.Pattern(20, 11)); // same name as in _VBA_PROJECT_CUR/VBA: kept apart
        return b;
    }

    private static void AssertMatches(CfbTestBuilder b, CfbReader r)
    {
        var expected = new Dictionary<string, byte[]>();
        void Walk(CfbTestBuilder.Node n, string path)
        {
            foreach (var c in n.Children)
            {
                string p = path.Length == 0 ? c.Name : path + "/" + c.Name;
                if (c.IsStorage) Walk(c, p); else expected[p] = c.Data;
            }
        }
        Walk(b.Root, "");
        var streams = r.Entries.Where(e => e.IsStream).ToList();
        Assert.Equal(expected.Count, streams.Count);
        foreach (var (path, data) in expected)
        {
            var e = r.Find(path);
            Assert.NotNull(e);
            Assert.True(e!.IsStream);
            Assert.Equal(data.Length, e.Size);
            Assert.Equal(data, r.ReadAll(e));
            using var s = r.OpenStream(e);
            var ms = new MemoryStream();
            s.CopyTo(ms, 333);
            Assert.Equal(data, ms.ToArray());
        }
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void ReadsEveryStreamExactly_FromMemoryAndStream(int version, bool reverse)
    {
        var b = Sample(version, reverse);
        var built = b.Build();
        using (var r = CfbReader.Open(built.Bytes))
        {
            Assert.Equal(version, r.MajorVersion);
            Assert.Equal(version == 3 ? 512 : 4096, r.SectorSize);
            AssertMatches(b, r);
            Assert.False(r.HasDuplicateNames);
        }
        using (var r = CfbReader.Open(new MemoryStream(built.Bytes)))
            AssertMatches(b, r);
    }

    [Fact]
    public void TreeHasPathsParentsAndDepths()
    {
        using var r = CfbReader.Open(Sample(3).Build().Bytes);
        Assert.Equal("", r.Root.Path);
        Assert.Equal(CfbEntryType.Root, r.Root.Type);
        Assert.Same(r.Root, r.Entries[0]);
        var deep = r.Find("a/b/c/deep")!;
        Assert.Equal(4, deep.Depth);
        Assert.Equal("a/b/c", deep.Parent!.Path);
        Assert.Equal(CfbEntryType.Storage, deep.Parent.Type);
        Assert.Same(deep.Parent, r.Find("A/B/C")); // case-insensitive, as MS-CFB compares
        Assert.Same(r.Root, r.Find(""));
        Assert.Null(r.Find("a/nothing"));
        Assert.Null(r.Find("s1/child"));
        var vbaDir = r.Find("_VBA_PROJECT_CUR/VBA/dir")!;
        var otherDir = r.Find("other/dir")!;
        Assert.NotSame(vbaDir, otherDir);
        Assert.Equal(5000, vbaDir.Size);
        Assert.Equal(20, otherDir.Size);
        Assert.NotNull(r.Find("\u0005SummaryInformation"));
        Assert.Same(r.Find("a"), r.Root.GetChild("A"));
    }

    [Fact]
    public void FindBySegments_HandlesSlashInAName()
    {
        var b = new CfbTestBuilder();
        b.Root.Children.Add(new CfbTestBuilder.Node { Name = "x/y", Data = new byte[] { 1, 2, 3 } });
        using var r = CfbReader.Open(b.Build().Bytes);
        Assert.Null(r.Find("x/y"));
        var e = r.Find(new[] { "x/y" })!;
        Assert.Equal(new byte[] { 1, 2, 3 }, r.ReadAll(e));
    }

    [Fact]
    public void DuplicateNamesAreFlagged_FirstWins()
    {
        var b = new CfbTestBuilder();
        b.Stream("Book", new byte[] { 1 });
        b.Stream("book", new byte[] { 2 });
        using var r = CfbReader.Open(b.Build().Bytes);
        Assert.True(r.HasDuplicateNames);
        Assert.Equal(new byte[] { 1 }, r.ReadAll(r.Find("BOOK")!));
        Assert.Equal(2, r.Root.Children.Count);
    }

    [Fact]
    public void EntryMetadataIsRaw()
    {
        var b = new CfbTestBuilder();
        var clsid = Guid.NewGuid();
        var n = b.Storage("st");
        n.Clsid = clsid; n.State = 0xDEADBEEF;
        n.Created = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc).ToFileTimeUtc();
        n.Modified = long.MaxValue; // out of range for DateTime: raw value kept, Utc null
        using var r = CfbReader.Open(b.Build().Bytes);
        var e = r.Find("st")!;
        Assert.Equal(clsid, e.Clsid);
        Assert.Equal(0xDEADBEEFu, e.StateBits);
        Assert.Equal(new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc), e.CreatedUtc);
        Assert.Equal(long.MaxValue, e.ModifiedFileTime);
        Assert.Null(e.ModifiedUtc);
        Assert.Null(r.Root.CreatedUtc);
    }

    [Fact]
    public void StreamSeeksAndReadsPartially()
    {
        var b = new CfbTestBuilder { ReverseStreamSectors = true };
        var big = CfbTestBuilder.Pattern(20_000, 1);
        var small = CfbTestBuilder.Pattern(1000, 2);
        b.Stream("big", big);
        b.Stream("small", small);
        // Random access re-reads bytes, so the default 4x total-read cap would stop it (tested in CfbHardeningTests).
        using var r = CfbReader.Open(new MemoryStream(b.Build().Bytes), CfbLimits.ForTrustedInput());
        foreach (var (name, data) in new[] { ("big", big), ("small", small) })
        {
            using var s = r.OpenStream(r.Find(name)!);
            Assert.True(s.CanRead && s.CanSeek && !s.CanWrite);
            Assert.Equal(data.Length, s.Length);
            var rnd = new Random(5);
            for (int i = 0; i < 200; i++)
            {
                int pos = rnd.Next(data.Length);
                int len = rnd.Next(1, 3000);
                s.Seek(pos, SeekOrigin.Begin);
                var buf = new byte[len];
                int got = s.ReadAtLeast(buf, len, throwOnEndOfStream: false);
                Assert.Equal(Math.Min(len, data.Length - pos), got);
                Assert.True(buf.AsSpan(0, got).SequenceEqual(data.AsSpan(pos, got)));
            }
            s.Seek(-1, SeekOrigin.End);
            Assert.Equal(data[^1], s.ReadByte());
            Assert.Equal(-1, s.ReadByte());
            s.Position = data.Length + 10;
            Assert.Equal(0, s.Read(new byte[5]));
            Assert.Throws<IOException>(() => s.Seek(-1, SeekOrigin.Begin));
            Assert.Throws<NotSupportedException>(() => s.Write(new byte[1], 0, 1));
        }
    }

    [Fact]
    public void ZeroLengthStreamsAndEmptyStorages()
    {
        var b = new CfbTestBuilder();
        b.Stream("empty", Array.Empty<byte>());
        b.Storage("nothing");
        using var r = CfbReader.Open(b.Build().Bytes);
        Assert.Empty(r.ReadAll(r.Find("empty")!));
        Assert.Empty(r.Find("nothing")!.Children);
        Assert.Throws<ArgumentException>(() => r.OpenStream(r.Find("nothing")!));
    }

    [Fact]
    public void ReadsTheSharedWritersOutput_SameAsTheOldReader()
    {
        var nodes = new List<CfbContainer.Node>
        {
            new() { Name = "EncryptionInfo", Type = CfbContainer.TypeStream, Data = CfbTestBuilder.Pattern(1000, 1) },
            new() { Name = "EncryptedPackage", Type = CfbContainer.TypeStream, Data = CfbTestBuilder.Pattern(50_000, 2) },
            new()
            {
                Name = "\u0006DataSpaces", Type = CfbContainer.TypeStorage,
                Children =
                {
                    new() { Name = "Version", Type = CfbContainer.TypeStream, Data = CfbTestBuilder.Pattern(76, 3) },
                    new() { Name = "DataSpaceMap", Type = CfbContainer.TypeStream, Data = CfbTestBuilder.Pattern(112, 4) },
                },
            },
        };
        var ms = new MemoryStream();
        CfbContainer.Write(ms, nodes);
        var bytes = ms.ToArray();
        var old = CfbContainer.Read(new MemoryStream(bytes));
        using var r = CfbReader.Open(bytes);
        foreach (var e in r.Entries.Where(e => e.IsStream))
            Assert.Equal(old[e.Name], r.ReadAll(e));
        Assert.Equal(old.Count, r.Entries.Count(e => e.IsStream));
        Assert.NotNull(r.Find("\u0006DataSpaces/DataSpaceMap"));
    }

    [Fact]
    public void ReadsTheSharedWritersOutput_WithDifat()
    {
        // Over 7 MB forces the shared writer to chain DIFAT sectors (more than 109 FAT sectors).
        var big = CfbTestBuilder.Pattern(9 * 1024 * 1024, 5);
        var ms = new MemoryStream();
        CfbContainer.Write(ms, new List<CfbContainer.Node> { new() { Name = "Big", Type = CfbContainer.TypeStream, Data = big } });
        using var r = CfbReader.Open(ms.ToArray());
        Assert.Equal(SHA256.HashData(big), SHA256.HashData(r.ReadAll(r.Find("Big")!)));
    }

    [Fact]
    public void ReadsAnEncryptedPackageFromTheSharedWriter()
    {
        var plain = CfbTestBuilder.Pattern(30_000, 6);
        var ms = new MemoryStream();
        EncryptedPackageWriter.WriteEncrypted(ms, plain, "pw", spinCount: 10);
        using var r = CfbReader.Open(ms.ToArray());
        Assert.NotNull(r.Find("EncryptionInfo"));
        var pkg = r.Find("EncryptedPackage")!;
        Assert.True(pkg.Size >= plain.Length);
        Assert.Equal(pkg.Size, r.ReadAll(pkg).Length);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void DifatSectorsAreFollowed(int version)
    {
        // v3: a 9 MB stream needs over 109 FAT sectors. v4: extra FAT sectors force a DIFAT sector at a small size.
        var b = version == 3 ? new CfbTestBuilder { Version = 3 } : new CfbTestBuilder { Version = 4, MinFatSectors = 112 };
        var data = CfbTestBuilder.Pattern(version == 3 ? 9 * 1024 * 1024 : 50_000, 3);
        b.Stream("x", data);
        b.Stream("y", CfbTestBuilder.Pattern(100, 4));
        var built = b.Build();
        Assert.NotEmpty(built.DifatSectors);
        using var r = CfbReader.Open(built.Bytes);
        Assert.Equal(SHA256.HashData(data), SHA256.HashData(r.ReadAll(r.Find("x")!)));
        Assert.Equal(b.Root.Children[1].Data, r.ReadAll(r.Find("y")!));
    }

    [Fact]
    public void Version3IgnoresTheHighSizeBits()
    {
        var b = new CfbTestBuilder();
        var data = CfbTestBuilder.Pattern(5000, 1);
        b.Stream("x", data);
        var built = b.Build();
        built.SetDir64("x", 120, 0x12345678_00000000UL | 5000);
        using var r = CfbReader.Open(built.Bytes);
        Assert.Equal(data, r.ReadAll(r.Find("x")!));
    }

    [Fact]
    public void SniffsTheSignature()
    {
        var bytes = Sample(3).Build().Bytes;
        Assert.True(CfbReader.IsCompoundFile(bytes));
        Assert.False(CfbReader.IsCompoundFile(new byte[] { 0x50, 0x4B, 3, 4, 0, 0, 0, 0 }));
        Assert.False(CfbReader.IsCompoundFile(bytes.AsSpan(0, 7)));
        var s = new MemoryStream(bytes) { Position = 3 };
        s.Position = 0;
        Assert.True(CfbReader.IsCompoundFile(s));
        Assert.Equal(0, s.Position);
    }

    [Fact]
    public void LeaveOpenAndDispose()
    {
        var bytes = Sample(3).Build().Bytes;
        var s1 = new MemoryStream(bytes);
        CfbReader.Open(s1, leaveOpen: true).Dispose();
        Assert.True(s1.CanRead);
        var s2 = new MemoryStream(bytes);
        var r = CfbReader.Open(s2);
        var e = r.Find("s100000")!;
        var view = r.OpenStream(e);
        r.Dispose();
        Assert.False(s2.CanRead);
        Assert.Throws<ObjectDisposedException>(() => r.ReadAll(e));
        Assert.Throws<ObjectDisposedException>(() => view.ReadByte());
        r.Dispose(); // twice is fine

        // A failed open disposes the stream unless leaveOpen.
        var bad = new MemoryStream(new byte[600]);
        Assert.Throws<CfbFormatException>(() => CfbReader.Open(bad));
        Assert.False(bad.CanRead);
    }

    [Fact]
    public void RejectsBadArguments()
    {
        var bytes = Sample(3).Build().Bytes;
        using var r = CfbReader.Open(bytes);
        using var other = CfbReader.Open(bytes);
        Assert.Throws<ArgumentException>(() => r.ReadAll(other.Find("s1")!));
        Assert.Throws<ArgumentNullException>(() => r.OpenStream(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.ReadAll(r.Find("s1")!, -1));
        Assert.Throws<ArgumentException>(() => CfbReader.Open(new NonSeekable(bytes)));
        Assert.Throws<ArgumentOutOfRangeException>(() => CfbReader.Open(bytes, new CfbLimits { MaxStorageDepth = -1 }));
    }

    [Fact]
    public void ParallelReadsFromOneStreamInputAreExact()
    {
        var b = Sample(3, reverse: true);
        var built = b.Build();
        using var r = CfbReader.Open(new MemoryStream(built.Bytes), CfbLimits.ForTrustedInput());
        var streams = r.Entries.Where(e => e.IsStream).ToArray();
        var expected = streams.ToDictionary(e => e.Path, e => Convert.ToHexString(SHA256.HashData(r.ReadAll(e))));
        Parallel.For(0, 64, i =>
        {
            var e = streams[i % streams.Length];
            using var s = r.OpenStream(e);
            var ms = new MemoryStream();
            s.CopyTo(ms, 97 + i);
            Assert.Equal(expected[e.Path], Convert.ToHexString(SHA256.HashData(ms.ToArray())));
        });
    }

    private sealed class NonSeekable : MemoryStream
    {
        public NonSeekable(byte[] b) : base(b) { }
        public override bool CanSeek => false;
    }
}

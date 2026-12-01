using Chuvadi.Internal.Cfb;

namespace Chuvadi.Internal.Tests;

/// <summary>Hostile files: each is refused at open with the right reason, before any stream data is read.</summary>
public class CfbHardeningTests
{
    private static CfbTestBuilder.Built Basic(int version = 3)
    {
        var b = new CfbTestBuilder { Version = version };
        b.Stream("A", CfbTestBuilder.Pattern(10_000, 1));
        b.Stream("B", CfbTestBuilder.Pattern(9_000, 2));
        b.Stream("m1", CfbTestBuilder.Pattern(300, 3));
        b.Stream("m2", CfbTestBuilder.Pattern(200, 4));
        b.Stream("st/inner", CfbTestBuilder.Pattern(100, 5));
        return b.Build();
    }

    private static CfbError Refused(byte[] bytes, CfbLimits? limits = null)
    {
        var ex = Assert.ThrowsAny<CfbFormatException>(() => CfbReader.Open(bytes, limits).Dispose());
        // The same through a stream input.
        var ex2 = Assert.ThrowsAny<CfbFormatException>(() => CfbReader.Open(new MemoryStream(bytes), limits).Dispose());
        Assert.Equal(ex.Error, ex2.Error);
        return ex.Error;
    }

    [Fact]
    public void Basic_IsValid()
    {
        foreach (var v in new[] { 3, 4 })
            using (var r = CfbReader.Open(Basic(v).Bytes)) Assert.Equal(7, r.Entries.Count);
    }

    [Fact]
    public void NotACompoundFile()
    {
        Assert.Equal(CfbError.NotCompoundFile, Refused(new byte[1000]));
        Assert.Equal(CfbError.NotCompoundFile, Refused(new byte[3]));
        Assert.Equal(CfbError.NotCompoundFile, Refused(Array.Empty<byte>()));
        Assert.Equal(CfbError.Truncated, Refused(Basic().Bytes.AsSpan(0, 100).ToArray()));
        Assert.Equal(CfbError.Truncated, Refused(Basic(4).Bytes.AsSpan(0, 2000).ToArray()));
    }

    [Theory]
    [InlineData(26, (ushort)5, (int)CfbError.UnsupportedVersion)]
    [InlineData(26, (ushort)2, (int)CfbError.UnsupportedVersion)]
    [InlineData(28, (ushort)0xFEFF, (int)CfbError.InvalidHeader)]
    [InlineData(30, (ushort)12, (int)CfbError.InvalidHeader)]
    [InlineData(30, (ushort)40, (int)CfbError.InvalidHeader)]
    [InlineData(32, (ushort)7, (int)CfbError.InvalidHeader)]
    public void BadHeaderFields(int offset, ushort value, int expected)
    {
        var b = Basic();
        b.SetHeader16(offset, value);
        Assert.Equal((CfbError)expected, Refused(b.Bytes));
    }

    [Fact]
    public void BadCutoffAndFatCount()
    {
        var b = Basic();
        b.SetHeader32(56, 8192);
        Assert.Equal(CfbError.InvalidHeader, Refused(b.Bytes));
        b = Basic();
        b.SetHeader32(44, 0x7FFFFFFF); // far more FAT sectors than the file has: refused before any allocation
        Assert.Equal(CfbError.InvalidHeader, Refused(b.Bytes));
        b = Basic();
        b.SetHeader32(48, CfbTestBuilder.EndOfChain);
        Assert.Equal(CfbError.InvalidHeader, Refused(b.Bytes));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void StreamChainCycle(int v)
    {
        var b = Basic(v);
        var a = b.StreamSectors["A"];
        b.SetFat(a[^1], a[0]);
        Assert.Equal(CfbError.ChainCycle, Refused(b.Bytes));
    }

    [Fact]
    public void SelfLoopInDirectoryChain()
    {
        var b = Basic();
        b.SetFat(b.DirSectors[0], b.DirSectors[0]);
        Assert.Equal(CfbError.ChainCycle, Refused(b.Bytes));
    }

    [Fact]
    public void TwoStreamsShareSectors()
    {
        var b = Basic();
        b.SetDir32("B", 116, b.StreamSectors["A"][0]);
        Assert.Equal(CfbError.SectorAliased, Refused(b.Bytes));
    }

    [Fact]
    public void StreamRunsIntoTheFatOrDirectory()
    {
        var b = Basic();
        b.SetFat(b.StreamSectors["A"][^1], b.FatSectors[0]);
        Assert.Equal(CfbError.SectorAliased, Refused(b.Bytes));
        b = Basic();
        b.SetDir32("A", 116, b.DirSectors[0]);
        Assert.Equal(CfbError.SectorAliased, Refused(b.Bytes));
    }

    [Fact]
    public void ChainOutOfRangeOrSpecialValue()
    {
        var b = Basic();
        b.SetFat(b.StreamSectors["A"][0], 1_000_000);
        Assert.Equal(CfbError.SectorOutOfRange, Refused(b.Bytes));
        b = Basic();
        b.SetFat(b.StreamSectors["A"][0], CfbTestBuilder.Free);
        Assert.Equal(CfbError.InvalidChain, Refused(b.Bytes));
        b = Basic();
        b.SetFat(b.StreamSectors["A"][0], 0xFFFFFFFB);
        Assert.Equal(CfbError.InvalidChain, Refused(b.Bytes));
        b = Basic();
        b.SetDir32("A", 116, 999_999);
        Assert.Equal(CfbError.SectorOutOfRange, Refused(b.Bytes));
    }

    [Fact]
    public void SizeLargerThanChain()
    {
        var b = Basic();
        b.SetDir64("A", 120, 20_000);
        Assert.Equal(CfbError.StreamExceedsChain, Refused(b.Bytes));
        b = Basic();
        b.SetDir64("m1", 120, 400); // mini: chain of 5 mini sectors holds 320
        Assert.Equal(CfbError.StreamExceedsChain, Refused(b.Bytes));
        b = Basic();
        b.SetDir64("", 120, 100_000); // mini stream size past its chain
        Assert.Equal(CfbError.StreamExceedsChain, Refused(b.Bytes));
    }

    [Fact]
    public void TruncatedFile()
    {
        var b = Basic();
        // B (9,000 bytes) ends 216 bytes before its last sector does: cutting only padding is fine, cutting data is not.
        using (CfbReader.Open(b.Bytes.AsSpan(0, b.Bytes.Length - 100).ToArray())) { }
        Assert.Equal(CfbError.Truncated, Refused(b.Bytes.AsSpan(0, b.Bytes.Length - 300).ToArray()));
        // Cut inside a structural sector (keep the header, lose the rest).
        Assert.Equal(CfbError.Truncated, Refused(b.Bytes.AsSpan(0, 700).ToArray()));
    }

    [Fact]
    public void PartialSectorInsideAChain_FuzzRegression()
    {
        // Found by the fuzzer: a partial last file sector, or partial last mini sector, used before a chain's end.
        var b = new CfbTestBuilder { ReverseStreamSectors = true };
        b.Stream("z", CfbTestBuilder.Pattern(1000, 1)); // 2 sectors; the chain starts at the file's last sector
        b.Stream("z2", CfbTestBuilder.Pattern(5000, 2));
        var built = b.Build();
        using (var r = CfbReader.Open(built.Bytes)) Assert.Equal(b.Root.Children[0].Data, r.ReadAll(r.Find("z")!));
        Assert.Equal(CfbError.Truncated, Refused(built.Bytes.AsSpan(0, built.Bytes.Length - 100).ToArray()));

        var m = new CfbTestBuilder();
        m.Stream("m", CfbTestBuilder.Pattern(200, 3)); // mini sectors 0..3
        var mb = m.Build();
        mb.SetMiniFat(3, 2); mb.SetMiniFat(2, 1); mb.SetMiniFat(1, 0); mb.SetMiniFat(0, CfbTestBuilder.EndOfChain);
        mb.SetDir32("m", 116, 3);
        using (var r = CfbReader.Open(mb.Bytes)) Assert.Equal(200, r.ReadAll(r.Find("m")!).Length);
        mb.SetDir64("", 120, 250); // mini sector 3 is now partial, and it is not the chain's last
        Assert.Equal(CfbError.StreamExceedsChain, Refused(mb.Bytes));
    }

    [Fact]
    public void DirectoryLoops()
    {
        var b = Basic();
        b.SetDir32("A", 72, (uint)b.EntryIndex["A"]); // right sibling is itself
        Assert.Equal(CfbError.DirectoryLoop, Refused(b.Bytes));
        b = Basic();
        b.SetDir32("st/inner", 76, (uint)b.EntryIndex["st"]); // a stream's child pointer is ignored (no loop)
        using (CfbReader.Open(b.Bytes)) { }
        b = Basic();
        b.SetDir32("st/inner", 72, (uint)b.EntryIndex["st"]); // sibling points up to its own storage
        Assert.Equal(CfbError.DirectoryLoop, Refused(b.Bytes));
        b = Basic();
        b.SetDir32("st/inner", 68, 0); // left sibling is the root
        Assert.Equal(CfbError.DirectoryLoop, Refused(b.Bytes));
    }

    [Fact]
    public void BadDirectoryEntries()
    {
        var b = Basic();
        b.SetDir32("A", 72, 5000);
        Assert.Equal(CfbError.InvalidDirectoryEntry, Refused(b.Bytes));
        b = Basic();
        b.SetDir16("A", 64, 66);
        Assert.Equal(CfbError.InvalidDirectoryEntry, Refused(b.Bytes));
        b = Basic();
        b.SetDir16("A", 64, 3);
        Assert.Equal(CfbError.InvalidDirectoryEntry, Refused(b.Bytes));
        b = Basic();
        b.SetDir16("A", 64, 0);
        Assert.Equal(CfbError.InvalidDirectoryEntry, Refused(b.Bytes));
        b = Basic();
        b.SetDir8("A", 66, 0);
        Assert.Equal(CfbError.InvalidDirectoryEntry, Refused(b.Bytes));
        b = Basic();
        b.SetDir8("A", 66, 5);
        Assert.Equal(CfbError.InvalidDirectoryEntry, Refused(b.Bytes));
        b = Basic();
        b.SetDir8("", 66, 1);
        Assert.Equal(CfbError.InvalidDirectoryEntry, Refused(b.Bytes));
    }

    [Fact]
    public void MiniChainCycleAliasingAndRange()
    {
        var b = Basic();
        var m1 = b.StreamSectors["m1"];
        b.SetMiniFat(m1[^2], m1[0]);
        Assert.Equal(CfbError.ChainCycle, Refused(b.Bytes));
        b = Basic();
        b.SetDir32("m2", 116, m1[0]);
        Assert.Equal(CfbError.SectorAliased, Refused(b.Bytes));
        b = Basic();
        b.SetMiniFat(m1[0], 100_000);
        Assert.Equal(CfbError.SectorOutOfRange, Refused(b.Bytes));
        b = Basic();
        b.SetMiniFat(m1[0], CfbTestBuilder.Free);
        Assert.Equal(CfbError.InvalidChain, Refused(b.Bytes));
        b = Basic();
        b.SetHeader32(60, CfbTestBuilder.EndOfChain); // no mini FAT, yet mini streams
        Assert.Equal(CfbError.InvalidChain, Refused(b.Bytes));
    }

    [Fact]
    public void DifatCycleAndEarlyEnd()
    {
        // 16 MB in v3 needs about 260 FAT sectors: 109 in the header and two chained DIFAT sectors.
        var b = new CfbTestBuilder();
        b.Stream("x", new byte[16 * 1024 * 1024]);
        var built = b.Build();
        Assert.Equal(2, built.DifatSectors.Count);
        using (CfbReader.Open(built.Bytes)) { }
        int nextField = (int)built.SectorOffset(built.DifatSectors[0]) + 512 - 4;

        var bytes = (byte[])built.Bytes.Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(nextField), built.DifatSectors[0]);
        Assert.Equal(CfbError.ChainCycle, Refused(bytes));

        bytes = (byte[])built.Bytes.Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(nextField), CfbTestBuilder.EndOfChain);
        Assert.Equal(CfbError.InvalidChain, Refused(bytes));

        bytes = (byte[])built.Bytes.Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(nextField), built.FatSectors[3]);
        Assert.Equal(CfbError.SectorAliased, Refused(bytes));
    }

    [Fact]
    public void DifatPointsAtAStream()
    {
        var b = new CfbTestBuilder { Version = 4, MinFatSectors = 112 };
        b.Stream("x", CfbTestBuilder.Pattern(9000, 1));
        var built = b.Build();
        // Header DIFAT slot 108 (a FAT sector covering entries past the file's end) names the stream's first sector.
        built.SetHeader32(76 + 108 * 4, built.StreamSectors["x"][0]);
        Assert.Equal(CfbError.SectorAliased, Refused(built.Bytes));
    }

    // ---- Limits -----------------------------------------------------------------------------

    [Fact]
    public void InputBytesLimit()
    {
        var bytes = Basic().Bytes;
        var ex = Assert.Throws<CfbLimitExceededException>(() => CfbReader.Open(bytes, new CfbLimits { MaxInputBytes = 1000 }));
        Assert.Equal(CfbLimit.InputBytes, ex.Limit);
        Assert.Equal(1000, ex.Maximum);
        Assert.Equal(bytes.Length, ex.Actual);
        Assert.Equal(CfbError.LimitExceeded, ex.Error);
        using (CfbReader.Open(bytes, new CfbLimits { MaxInputBytes = null })) { }
    }

    [Fact]
    public void DirectoryEntriesLimit()
    {
        var b = new CfbTestBuilder();
        for (int i = 0; i < 100; i++) b.Stream("s" + i, new byte[] { (byte)i });
        var bytes = b.Build().Bytes;
        var ex = Assert.Throws<CfbLimitExceededException>(() => CfbReader.Open(bytes, new CfbLimits { MaxDirectoryEntries = 16 }));
        Assert.Equal(CfbLimit.DirectoryEntries, ex.Limit);
        using (CfbReader.Open(bytes, new CfbLimits { MaxDirectoryEntries = 104 })) { }
        using (CfbReader.Open(bytes, new CfbLimits { MaxDirectoryEntries = null })) { }
    }

    [Fact]
    public void StorageDepthLimit()
    {
        var b = new CfbTestBuilder();
        b.Stream("a/b/c/d/e/s", new byte[] { 1 });
        var bytes = b.Build().Bytes;
        var ex = Assert.Throws<CfbLimitExceededException>(() => CfbReader.Open(bytes, new CfbLimits { MaxStorageDepth = 3 }));
        Assert.Equal(CfbLimit.StorageDepth, ex.Limit);
        Assert.Equal("a/b/c/d", ex.Path);
        using (CfbReader.Open(bytes, new CfbLimits { MaxStorageDepth = 5 })) { }
    }

    [Fact]
    public void DeepDirectoryNeedsNoRecursion()
    {
        var b = new CfbTestBuilder();
        b.Stream(string.Join("/", Enumerable.Range(0, 5000).Select(i => "d" + i)) + "/leaf", new byte[] { 9 });
        var bytes = b.Build().Bytes;
        Assert.Throws<CfbLimitExceededException>(() => CfbReader.Open(bytes));
        // On a 256 KB stack, with no depth cap: iterative, so no stack overflow.
        Exception? caught = null;
        var t = new Thread(() =>
        {
            try { using var r = CfbReader.Open(bytes, new CfbLimits { MaxStorageDepth = null }); Assert.Equal(new byte[] { 9 }, r.ReadAll(r.Entries[^1])); }
            catch (Exception ex) { caught = ex; }
        }, 256 * 1024);
        t.Start();
        t.Join();
        Assert.Null(caught);
    }

    [Fact]
    public void WideSiblingTreeNeedsNoRecursion()
    {
        // 20,000 siblings chained on the left: an in-order walk that recursed would go 20,000 deep.
        var b = new CfbTestBuilder();
        for (int i = 0; i < 20_000; i++) b.Stream("s" + i, Array.Empty<byte>());
        var built = b.Build();
        var bytes = built.Bytes;
        Exception? caught = null;
        var t = new Thread(() =>
        {
            try { using var r = CfbReader.Open(bytes, CfbLimits.ForTrustedInput()); Assert.Equal(20_000, r.Root.Children.Count); }
            catch (Exception ex) { caught = ex; }
        }, 256 * 1024);
        t.Start();
        t.Join();
        Assert.Null(caught);
    }

    [Fact]
    public void StreamBytesLimit()
    {
        var bytes = Basic().Bytes;
        using var r = CfbReader.Open(bytes, new CfbLimits { MaxStreamBytes = 9_500 });
        var ex = Assert.Throws<CfbLimitExceededException>(() => r.OpenStream(r.Find("A")!));
        Assert.Equal(CfbLimit.StreamBytes, ex.Limit);
        Assert.Equal("A", ex.Path);
        Assert.Throws<CfbLimitExceededException>(() => r.ReadAll(r.Find("A")!));
        Assert.Equal(9_000, r.ReadAll(r.Find("B")!).Length);
        Assert.Throws<CfbLimitExceededException>(() => r.ReadAll(r.Find("B")!, maxBytes: 8_999));
    }

    [Fact]
    public void TotalBytesReadLimit()
    {
        var bytes = Basic().Bytes;
        using (var r = CfbReader.Open(bytes, new CfbLimits { MaxTotalBytesReadPerInputByte = 1 }))
        {
            r.ReadAll(r.Find("A")!);
            var ex = Assert.Throws<CfbLimitExceededException>(() => { for (int i = 0; i < 10; i++) r.ReadAll(r.Find("A")!); });
            Assert.Equal(CfbLimit.TotalBytesRead, ex.Limit);
            Assert.Equal(bytes.Length, ex.Maximum);
        }
        using (var r = CfbReader.Open(bytes, new CfbLimits { MaxTotalBytesReadPerInputByte = null, MaxTotalBytesRead = 5_000 }))
            Assert.Throws<CfbLimitExceededException>(() => r.ReadAll(r.Find("A")!));
        using (var r = CfbReader.Open(bytes, CfbLimits.ForTrustedInput()))
            for (int i = 0; i < 50; i++) r.ReadAll(r.Find("A")!);
        // Default: 4x the input; one pass over everything is about 1x.
        using (var r = CfbReader.Open(bytes))
        {
            foreach (var e in r.Entries.Where(e => e.IsStream)) r.ReadAll(e);
            Assert.True(r.TotalBytesRead <= bytes.Length, r.TotalBytesRead + " > " + bytes.Length);
        }
    }

    [Fact]
    public void DefaultsAndTrustedPreset()
    {
        var d = new CfbLimits();
        Assert.Equal(256L * 1024 * 1024, d.MaxInputBytes);
        Assert.Equal(65_536, d.MaxDirectoryEntries);
        Assert.Equal(32, d.MaxStorageDepth);
        Assert.Equal(256L * 1024 * 1024, d.MaxStreamBytes);
        Assert.Null(d.MaxTotalBytesRead);
        Assert.Equal(4, d.MaxTotalBytesReadPerInputByte);
        var t = CfbLimits.ForTrustedInput();
        Assert.Null(t.MaxInputBytes);
        Assert.Equal(1_048_576, t.MaxDirectoryEntries);
        Assert.Equal(128, t.MaxStorageDepth);
        Assert.Null(t.MaxStreamBytes);
        Assert.Null(t.MaxTotalBytesReadPerInputByte);
        foreach (var bad in new[]
        {
            new CfbLimits { MaxInputBytes = -1 }, new CfbLimits { MaxDirectoryEntries = 0 }, new CfbLimits { MaxStreamBytes = -1 },
            new CfbLimits { MaxTotalBytesRead = -1 }, new CfbLimits { MaxTotalBytesReadPerInputByte = 0 },
        })
            Assert.Throws<ArgumentOutOfRangeException>(() => CfbReader.Open(Basic().Bytes, bad));
    }

    // ---- Cancellation -----------------------------------------------------------------------

    [Fact]
    public void CancelledBeforeOpen()
    {
        var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => CfbReader.Open(Basic().Bytes, null, cts.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => CfbReader.Open(new MemoryStream(Basic().Bytes), null, false, cts.Token));
    }

    [Fact]
    public void CancelledDuringAStreamRead()
    {
        var b = new CfbTestBuilder();
        b.Stream("big", CfbTestBuilder.Pattern(500_000, 1));
        using var r = CfbReader.Open(b.Build().Bytes);
        var cts = new CancellationTokenSource();
        using var s = r.OpenStream(r.Find("big")!, cts.Token);
        var buf = new byte[1000];
        s.ReadExactly(buf);
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => { while (s.Read(buf) > 0) { } });
        Assert.ThrowsAny<OperationCanceledException>(() => r.ReadAll(r.Find("big")!, null, cts.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => r.OpenStream(r.Find("big")!, cts.Token));
    }

    [Fact]
    public void CancelledDuringOpenOfALargeFile()
    {
        var b = new CfbTestBuilder();
        b.Stream("big", CfbTestBuilder.Pattern(30 * 1024 * 1024, 1));
        var bytes = b.Build().Bytes;
        var cts = new CancellationTokenSource();
        int reads = 0;
        var slow = new CallbackStream(bytes, () => { if (++reads == 50) cts.Cancel(); });
        Assert.ThrowsAny<OperationCanceledException>(() => CfbReader.Open(slow, null, false, cts.Token));
    }

    private sealed class CallbackStream : MemoryStream
    {
        private readonly Action _onRead;
        public CallbackStream(byte[] b, Action onRead) : base(b) => _onRead = onRead;
        public override int Read(Span<byte> buffer) { _onRead(); return base.Read(buffer); }
        public override int Read(byte[] buffer, int offset, int count) { _onRead(); return base.Read(buffer, offset, count); }
    }
}
